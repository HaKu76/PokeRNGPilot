"""Check the Gen IV statistics reader against the games' own record APIs.

Run python -B tests/tracker_records4.py [--assembly dist/PokeRNGPilot.exe] [roms]
with ndspy and unicorn. Inspect the .nds header, ARM9 and battle/trade
overlays. Call only size and record functions on a scratch buffer, never the
game entry point. This covers layout and event counters, not playthroughs.
"""
from pathlib import Path
from struct import pack, pack_into, unpack_from
from tempfile import TemporaryDirectory
import argparse
import os
import shutil
import subprocess

from ndspy.codeCompression import decompress
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB
from unicorn.arm_const import UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_R0, UC_ARM_REG_SP


from tracker_field4 import OVERLAY, read_overlay


BASE = 0x02000000
BLOCK = BASE + 0x180000
END = BASE + 0x1ff000

# Wire order, independently indexed against pret/pokediamond, pokeplatinum
# generated/game_records.txt and pokeheartgold include/constants/game_stats.h.
DP = [0, 5, 3, 7, 8, 10, 12, 20, 21, 22, 25, 26, 27, 46, 63, 64, 65, 66, 23, 28, 67, 19, 24]
PT = [1, 0, 4, 7, 8, 9, 10, 11, 19, 21, 22, 29, 24, 26, 27, 35, 40, 45, 58, 68, 69, 12, 15, 60,
      41, 47, 48, 49, 52, 53, 54, 56, 57, 61, 62, 63, 64, 65, 70, 73, 76, 78, 79,
      *range(90, 101), 114, 115, 116, 117, 20, 25, 23, 28]
HG = [2, 0, 1, 8, 9, 10, 11, 12, 20, 22, 23, 30, 25, 27, 28, 36, 41, 46, 59, 69, 70, 5, 21, 26,
      24, 29, 42, 50, 51, 74, 77, 79, 80, *range(91, 102), 115, 116, 120]


def locations(data, marker):
    i = data.find(marker)
    while i >= 0:
        yield i
        i = data.find(marker, i + 1)


def branch_target(data, pos):
    hi, lo = unpack_from("<HH", data, pos)
    if hi >> 11 != 30 or lo >> 11 != 31:
        return None
    disp = ((hi & 0x7ff) << 12) | ((lo & 0x7ff) << 1)
    return pos + 4 + (disp if disp < 0x400000 else disp - 0x800000)


def verify_calls(data, ids, increment):
    # Match movs r1, #record; bl GameStats_Inc in the original ARM9.
    # DP/Pt: league clear, contest wins and ribbons. HGSS: league clear.
    events = [46, 65, 66, 67] if ids is DP else [73, 92, 93, 94] if ids is PT else [74]
    for event in events:
        assert any(pos % 2 == 0 and branch_target(data, pos + 2) == increment
                   for pos in locations(data, bytes([event, 0x21]))), event
    if ids is HG:
        # Total steps are incremented before the movement-type branch.
        # Only the second counter is conditional on biking.
        site, = [pos for pos in locations(data, b"\x01\x21")
                 if pos % 2 == 0 and branch_target(data, pos + 2) == increment]
        assert data[site-20:site-16] == bytes.fromhex("00 21 04 1c")
        assert branch_target(data, site-16) == increment
        assert data[site-6:site] == bytes.fromhex("01 28 03 d1 20 1c")
    return events


def link_events(path, header, data, ids, increment, getter):
    # The HGSS record table inserts cycling after steps. Identify the same
    # events from their actual call sites, not from neighboring field values.
    shift = int(ids is HG)
    local, wifi = (71, 80) if ids is DP else (88, 94) if ids is PT else (65, 70)
    with path.open("rb") as rom:
        battle, trade, network = [read_overlay(rom, header, i)
                                  for i in (OVERLAY[header[12:15]], local, wifi)]

    def calls(code, target):
        # movs r1, #record; [optional load]; bl GameStats_Inc/GetCapped
        return sorted((pos, i) for i in range(19, 29)
                      for pos in locations(code, bytes([i + shift, 0x21]))
                      if pos % 2 == 0 and pos + 8 <= len(code)
                      and any(branch_target(code, pos + d) == target for d in (2, 4)))

    def writes(overlay):
        return calls(overlay.data, BASE + increment - overlay.ramAddress)

    # Diamond/Pearl sub_02064E90 populates the trainer card with combined
    # wins, losses and trades. The same getter sequence occurs in Pt/HGSS.
    paired = [i for _, i in calls(data, getter)]
    assert paired[-10:] == [25, 20, 24, 19, 21, 26, 22, 27, 19, 24], paired
    assert {i for _, i in writes(trade)} == {19}
    assert {i for _, i in writes(network)} == {24}
    sites = writes(battle)
    assert sorted(i for _, i in sites) == [20, 21, 22, 23, 25, 26, 27, 28], sites
    results = [(p, i) for p, i in sites if i not in (20, 25)]
    assert [i for _, i in results] == [21, 26, 22, 27, 23, 28]
    # ov11_0222D5C0_3: cases 3 (draw) and 5 (forfeit) share the last
    # pair of increments. Japanese DP uses a shorter load sequence.
    short = ids is DP and header[15:16] == b"J"
    jump = results[0][0] - (24 if short else 26)
    offsets = unpack_from("<6H", battle.data, jump)
    assert offsets[0] == offsets[4] and offsets[3] == offsets[5]
    for case, (site, _) in enumerate(results[::2], 1):
        assert jump + 2 + offsets[case] + (12 if short else 14) == site
    return [i + shift for i in range(19, 29)]


class Records:
    def __init__(self, data):
        self.cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
        self.cpu.mem_map(BASE, 0x200000)
        self.cpu.mem_write(BASE, data)
        # Fixed clock source for native record initialization.
        self.cpu.mem_map(0x027ff000, 0x1000)
        self.cpu.mem_write(0x027ffc3c, pack("<I", 7112))

    def call(self, offset, *values):
        cpu = self.cpu
        for i, value in enumerate(values):
            cpu.reg_write(UC_ARM_REG_R0 + i, value)
        cpu.reg_write(UC_ARM_REG_SP, END - 16)
        cpu.reg_write(UC_ARM_REG_LR, END | 1)
        cpu.emu_start((BASE + offset) | 1, END, count=100000)
        assert cpu.reg_read(UC_ARM_REG_PC) == END, hex(offset)
        return cpu.reg_read(UC_ARM_REG_R0)

    def layout(self, data, ids):
        # SaveData directory: id, box, size function, init function. Determine
        # each block's position from the original size functions, including
        # the extra Platinum footer, then compare to PKHeX SAV4DP/Pt/HGSS.
        table, = [i for i in locations(data, bytes(8)) if i % 4 == 0 and
                  all(data[i + 16*j:i + 16*j + 8] == pack("<II", j, 0) for j in (1, 2, 3))]
        hg = ids is HG
        record_id = 16 if hg else 20
        offsets = []
        total = 0
        for i in range(record_id + 4):
            index, box, size, init = unpack_from("<4I", data, table + i*16)
            assert index == i and not box and BASE < size < BASE + len(data)
            length = self.call(size - BASE)
            offsets.append(total)
            if i == record_id:
                assert length == (448 if hg else 444 if ids is PT else 332)
                self.length = length
                self.call(init - BASE, BLOCK)
            total += ((length + 3) & ~3) + (8 if ids is PT else 4)
        assert offsets[record_id] == (0x4b3c if hg else 0x61b0 if ids is PT else 0x5f08)
        # Slot 1 starts with preferences, slot 2 with party capacity/count.
        self.team = offsets[2] + 8
        trainer = offsets[1] + 4
        dex = offsets[6 if hg else 7] + 4
        bp = offsets[-1] + (0x3c if ids is DP else 0x954)
        assert bp == (0x5bb8 if hg else 0x7234 if ids is PT else 0x65f8)
        self.start = offsets[record_id]
        self.payload = bytearray(total)
        # Known nonzero trainer fixture including #493 and out-of-range
        # Pokédex bits. The badges in Kanto only count on HGSS.
        pack_into("<I", self.payload, trainer + 20, 876543)
        pack_into("<HBB", self.payload, trainer + 34, 702, 41, 36)
        self.payload[trainer + 26] = 255
        self.payload[trainer + 31] = 255
        self.payload[dex + 61] = 0xf0
        self.payload[dex + 64 + 61] = 0xff
        pack_into("<H", self.payload, bp, 731)
        self.trainer = [702*3600 + 41*60 + 36, 876543, 16 if hg else 8, 5, 1, 731]

    def snapshot(self):
        self.payload[self.start:self.start + self.length] = self.cpu.mem_read(BLOCK, self.length)
        return self.payload


def report(folder, native, ids, trainer=False):
    path = folder / "buffer.bin"
    path.write_bytes(native.snapshot())
    method = "Trainer4" if trainer else "RecordsDP" if ids is DP else "Records4"
    args = [folder / "probe.exe", method, path, str(native.team), str(ids is HG), str(ids is PT)]
    output = subprocess.check_output(args, cwd=folder, text=True).strip().split()
    return list(map(int, output[1:]))


def verify(path, folder):
    with path.open("rb") as rom:
        header = rom.read(0x58)
        if header[12:15] not in (b"ADA", b"APA", b"CPU", b"IPK", b"IPG"):
            return
        code = header[12:16].decode("ascii")
        offset, _, address, size = unpack_from("<4I", header, 0x20)
        assert address == BASE and 0 < size < BLOCK - BASE
        rom.seek(offset)
        data = decompress(rom.read(size))
    ids = DP if code.startswith("A") else PT if code.startswith("CPU") else HG
    native = Records(data)
    native.layout(data, ids)
    assert report(folder, native, ids, True) == native.trainer

    # Locate the maximum-value literal pool shared by the native API.
    anchor, = locations(data, pack("<II", 999999999, 999999))
    if ids is DP and code.endswith("J"):
        functions = (-0x44, -0x7c, -0xf4, -0x150, -0x198)
    elif ids is DP:
        functions = (-0x38, 0x1c, 0x88, 0xf0, 0x110)
    else:
        functions = (-0x38, 0x1c, 0xb4, 0x144, 0x178)
    maximum, setter, increment, getter, special = [anchor + pos for pos in functions]
    events = verify_calls(data, ids, increment)
    events += link_events(path, header, data, ids, increment, getter)
    width = 44 if ids is DP else 71 if ids is PT else 72
    limits = [native.call(maximum, i) for i in range(width + 77)]
    narrow = [2, 9, 10, 11, 41, 42, 43] if ids is DP else [
        i + (ids is HG) for i in (3, 9, 10, 11, *range(41, 57), 70)]
    assert [i for i in range(width) if limits[i] == 999999] == narrow
    assert [i for i in range(77) if limits[width + i] == 65535] == [0, 1, 3, 4, 23, 41]

    # Generate distinct nonzero values in wire order. Late-game fields use
    # the same increment function as the event sites, including saturation.
    for i in ids:
        value = limits[i] - i - 1
        assert native.call(setter, BLOCK, i, value) == value
    for event in events:
        assert native.call(increment, BLOCK, event) == limits[event] - event
    for i in range(ids[0]):
        assert native.call(setter, BLOCK, i, 999999998) == 999999998
        assert native.call(increment, BLOCK, i) == 999999999
        assert native.call(increment, BLOCK, i) == 999999999
        # Preserve distinct values so swapping walking and cycling is caught.
        native.call(setter, BLOCK, i, 999999999 - i)
    native.call(setter, BLOCK, ids[0], 99999999)
    assert native.call(special, BLOCK, 0) == 99999999
    expected = [native.call(getter, BLOCK, i) for i in ids]
    if ids is DP:
        expected[7:7] = native.trainer[:5]
    actual = report(folder, native, ids)
    assert actual == expected, (code, actual, expected)
    if ids is DP:
        # An invalid trade count must preserve the earlier 26 fields.
        for i in (19, 24):
            at = BLOCK + 4*i
            backup = bytes(native.cpu.mem_read(at, 4))
            native.cpu.mem_write(at, pack("<I", limits[i] + 1))
            assert report(folder, native, ids) == expected[:26], (code, i)
            native.cpu.mem_write(at, backup)
    else:
        # Test the reader's bounds independently of the block checksum. Invoke
        # the native update helpers on this synthetic buffer with an impossible
        # count. A bad extra should leave all 24 primary fields available.
        begin, put, finish = [branch_target(data, setter + off) for off in (0x14, 0x22, 0x38)]
        assert begin and put and finish and put == branch_target(data, setter + 0x2e)
        faults = [events[0], 42 if ids is HG else 41, 10 if ids is HG else 9]
        if ids is PT:
            faults += [20, 25, 23, 28]
        for i in faults:
            native.call(begin, BLOCK, i)
            assert native.call(put, BLOCK, i, limits[i] + 1) == limits[i] + 1
            native.call(finish, BLOCK, i)
            keep = 58 if ids is PT and ids.index(i) >= 58 else 24 if ids.index(i) >= 24 else 0
            assert report(folder, native, ids) == expected[:keep], (code, i)
            native.call(setter, BLOCK, i, expected[ids.index(i)])
        # Trainer score's event-specific limit is lower than the generic one.
        native.call(setter, BLOCK, ids[0], 100000000)
        assert report(folder, native, ids) == [], (code, "score")
    print(f"{code} rev {header[30]}: {len(actual)} counters + 6 trainer fields, events {events}")
    return code


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assembly", type=Path, default=Path("build/Nds/PokeRNGPilot.exe"))
    parser.add_argument("files", type=Path, nargs="*", default=[Path("roms")])
    args = parser.parse_args()
    paths = [path for item in args.files for path in (item.rglob("*.nds") if item.is_dir() else [item])]
    with TemporaryDirectory(prefix="prp-records4-") as temp:
        folder = Path(temp)
        (folder / "dist").mkdir()
        shutil.copyfile(args.assembly, folder / "dist/PokeRNGPilot.exe")
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        source = Path(__file__).resolve().with_name("TrackerReader.cs")
        subprocess.run([compiler, "/nologo", "/out:probe.exe", source], cwd=folder, check=True)
        checked = list(filter(None, (verify(path, folder) for path in paths)))
    if not checked:
        raise SystemExit("No Gen IV ROMs found")
    print(f"Verified {len(checked)} Gen IV ROMs including {sum(c.startswith('IPG') for c in checked)} SoulSilver")


if __name__ == "__main__":
    main()
