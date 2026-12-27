"""Compare the Gen V panel against isolated ARM9 record functions, offline.

Run python -B tests/tracker_records5.py [--assembly dist/PokeRNGPilot.exe] [roms]
Requires ndspy and unicorn. Reads only .nds code and overlays, never user data.
No ROM entrypoint or emulator is started. Each case uses new dummy RAM.
"""
import argparse
import os
from pathlib import Path
import shutil
from struct import iter_unpack, unpack_from
import subprocess
from tempfile import TemporaryDirectory

from ndspy.codeCompression import decompress
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB
from unicorn.arm_const import (UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_R0,
                               UC_ARM_REG_R1, UC_ARM_REG_R2, UC_ARM_REG_SP)

# Native IDs in *wire order*, not PKHeX RecordList_5 row numbers. Separation
# points are independently checked using game call sites and the new-day table.
MAIN = (1, 0, *range(4, 20), 21, 22, 24, 28, 33, 34)
MORE = (2, 3, 23, 25, 26, 27, 29, 30, 31, 32, *range(36, 40), *range(42, 53),
        *range(71, 83), *range(85, 91), *range(112, 122), *range(123, 132))
SEQUEL_ONLY = {*range(49, 53), *range(127, 132)}
# SWAN IRDO symbols relative to GetRecordCounter (02009464).
GETTER = bytes.fromhex("472902da890040587047a72906da47394900411847208000085a704700207047")
PREPARE, LIMIT, SET, ADD, PLUS_ONE, READ, NEW_DAY = -0x50, 0x44, 0x68, 0xf8, 0x13c, 0x148, 0x17c
PAIRS = (26, 27, 81, 82, 83, 84, 85, 86, 87, 88)
BLOCK, END = 0x02300000, 0x02310000


def overlays(rom, wanted):
    rom.seek(0x48)
    fat, length, table, size = unpack_from("<4I", rom.read(16))
    rom.seek(fat)
    files = rom.read(length)
    rom.seek(table)
    for key, base, _, _, _, _, fid, flags in iter_unpack("<8I", rom.read(size)):
        if key not in wanted:
            continue
        start, end = unpack_from("<II", files, fid * 8)
        rom.seek(start)
        data = rom.read(end - start)
        yield key, (base, decompress(data) if flags & 0x1000000 else data)


def has_call(overlay, signature, target):
    """Check the literal record argument *and* the destination of Thumb BL."""
    base, data = overlay
    needle = bytes.fromhex(signature)
    at = data.find(needle)
    while at != -1:
        offset = at + len(needle)
        hi, lo = unpack_from("<HH", data, offset)
        if not (at & 1) and hi & 0xf800 == 0xf000 and lo & 0xf800 == 0xf800:
            displacement = (hi - (0xf800 if hi >= 0xf400 else 0xf000)) * 4096
            if base + offset + 4 + displacement + 2 * (lo & 2047) == target:
                return True
        at = data.find(needle, at + 1)
    return False


def events(rom, api, sequel):
    # Scripts are in different overlays depending on the version.
    field, enc, battle, evolve, clear = (12, 36, 167, 284, 295) if sequel else (10, 21, 93, 195, 205)
    transfer = 181 if sequel else 107
    ids = [field, enc, battle, evolve, clear, transfer]
    if sequel:
        ids.append(62)
    table = dict(overlays(rom, ids))
    # Steps, saves, trainer battles and the corresponding daily tally;
    # disturbed tiles use 112, musical participation starts at 114.
    for key, pattern in [(enc, "00210024" if sequel else "0021"), (field, "0121"),
                         (field, "0621"), (field, "5621"), (enc, "7021"),
                         (field, "7221"), (field, "73210ae07421"),
                         (evolve, "0a21"), (evolve, "5821")]:
        assert has_call(table[key], pattern, api + PLUS_ONE), (key, pattern)
    assert has_call(table[field], "7621", api + ADD)  # Musical Fame Score
    # The Hall of Fame code stores hours * 10000 + minutes * 100 + seconds
    # as record 2. Its literal pool is immediately after the epilogue.
    time = "054a031c6243642474431219381c02219a18"
    assert has_call(table[clear], time, api + SET)
    at = table[clear][1].index(bytes.fromhex(time))
    assert unpack_from("<I", table[clear][1], at + 24)[0] == 10000
    assert has_call(table[clear], "47210122", api + ADD)
    # Caught totals and today's count are both updated by Poké Transfer.
    assert has_call(table[transfer], "0721041c", api + ADD)
    assert has_call(table[transfer], "201c5421", api + ADD)
    # In battle, check the guarded wrapper around RecordAddOne, then its
    # callers for Splash (150), Struggle (165), total and daily KOs.
    start, stream = table[battle]
    guard = "08b50268101c233000780028" + ("03d184321068" if sequel else "02d1d06e")
    assert has_call(table[battle], guard, api + PLUS_ONE)
    wrapper = start + stream.index(bytes.fromhex(guard))
    for argument in ("962c04d168684921", "a52c03d168684a21", "60681921", "60685221"):
        assert has_call(table[battle], argument, wrapper)
    if sequel:
        assert has_call(table[62], "8321", api + PLUS_ONE)  # filming (131)


class RecordAPI:
    def __init__(self, base, data):
        assert data.count(GETTER) == 1
        offset = data.index(GETTER)
        self.start = base + offset
        # Daily records: EXP, Pokémon defeated, caught, trainers and evolutions.
        pairs = unpack_from("<I", data, offset + 0x1b0)[0] - base
        assert unpack_from("<10H", data, pairs) == PAIRS
        self.vm = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
        self.vm.mem_map(0x02000000, 0x400000)
        self.vm.mem_write(base, data)
        self.call(PREPARE, BLOCK, 1)

    def call(self, offset, *args):
        regs = (UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2)
        for reg, value in zip(regs, args):
            self.vm.reg_write(reg, value)
        self.vm.reg_write(UC_ARM_REG_LR, END | 1)
        self.vm.reg_write(UC_ARM_REG_SP, END - 128)
        self.vm.emu_start((self.start + offset) | 1, END, count=450000)
        assert self.vm.reg_read(UC_ARM_REG_PC) == END
        return self.vm.reg_read(UC_ARM_REG_R0)

    def read(self, key):
        return self.call(READ, BLOCK, key)


def compare(folder, native, sequel, code):
    # Stats5 expects a party-relative offset. Fill only block 38, with the
    # exact bytes produced by RecordAdd; the adjacent summary is all zeroes.
    ram = bytearray(0x24000)
    ram[0x1da00:0x1dbe0] = native.vm.mem_read(BLOCK, 0x1e0)
    sample = folder / "fixture.bin"
    sample.write_bytes(ram)
    args = [folder / "probe.exe", "Stats5", sample, str(0x18e08), str(sequel)]
    report = subprocess.check_output(args, cwd=folder, text=True).strip().split()
    assert report[:29] == ["stats"] + ["0"] * 28
    values = [int(item) for item in report[29:]]
    assert len(values) == len(MAIN + MORE) == 86
    for key, value in zip(MAIN + MORE, values):
        expected = native.read(key) if sequel or key not in SEQUEL_ONLY else 0
        assert value == expected, (code, key, value, expected)


def verify(path, folder):
    if path.suffix.lower() != ".nds":
        return None
    with path.open("rb") as rom:
        header = rom.read(0x30)
        if header[12:15] not in (b"IRB", b"IRA", b"IRE", b"IRD"):
            return None
        code = header[12:16].decode("ascii")
        sequel = code[2] in "ED"
        offset, _, base, length = unpack_from("<4I", header, 0x20)
        rom.seek(offset)
        native = RecordAPI(base, decompress(rom.read(length)))
        events(rom, native.start, sequel)
    # Fill unused counters too so reading the wrong neighbour cannot pass as zero.
    for key in range(167):
        before = 100000 + key if key < 71 else 100 + key
        assert native.call(ADD, BLOCK, key, before) == min(native.call(LIMIT, key), before)
    # Exercise a real clock format and rank. Keep neighbours distinct so
    # the first pass also detects misaligned reads between saturated fields.
    assert native.call(SET, BLOCK, 2, 123456) == 123456
    assert native.read(123) == 6
    compare(folder, native, sequel, code)
    for key in (0, 71, 124, 125):
        assert native.call(ADD, BLOCK, key, 999999999) == native.call(LIMIT, key)
    # Transfer today's records to personal bests and clear all daily values.
    # For one pair, ensure a previously higher best survives instead.
    native.call(ADD, BLOCK, 81, 500)
    high = {i: max(native.read(i), native.read(j)) for i, j in zip(PAIRS[::2], PAIRS[1::2])}
    native.call(NEW_DAY, BLOCK)
    for best, current in zip(PAIRS[::2], PAIRS[1::2]):
        assert (native.read(best), native.read(current)) == (high[best], 0)
    compare(folder, native, sequel, code)
    print(f"{code} rev {header[30]}: {native.start:08X} 86 counters before and after daily reset")
    return code


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assembly", type=Path, default=Path("build/Nds/PokeRNGPilot.exe"))
    parser.add_argument("files", type=Path, nargs="*", default=[Path("roms")])
    args = parser.parse_args()
    paths = [path for item in args.files for path in (item.rglob("*.nds") if item.is_dir() else [item])]
    with TemporaryDirectory(prefix="prp-records5-") as temp:
        folder = Path(temp)
        (folder / "dist").mkdir()
        shutil.copyfile(args.assembly, folder / "dist/PokeRNGPilot.exe")
        compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        subprocess.run([compiler, "/nologo", "/out:" + str(folder / "probe.exe"),
                        Path(__file__).with_name("TrackerReader.cs")], check=True)
        verified = [code for path in paths if (code := verify(path, folder))]
        if not verified:
            raise SystemExit("No Gen V .nds files found")
        print(len(verified), "Gen V ROMs,", len(verified) * 2 * 86, "counters checked")


if __name__ == "__main__":
    main()
