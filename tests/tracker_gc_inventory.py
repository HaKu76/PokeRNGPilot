"""Read-only checks of the runtime bag, counters and progress in retail GC DOLs.

Run python -B tests/tracker_gc_inventory.py [paths to the original J/E ISOs].
Use actual executable accessors, not the serialized XD save directory. Neither
an emulator nor a user save nor a separately extracted DOL is needed.
"""
from pathlib import Path
from struct import iter_unpack, pack, unpack_from
import sys


class Dol:
    def __init__(self, image):
        self.image = image
        image.seek(0x420)
        self.offset, = unpack_from(">I", image.read(4))
        image.seek(self.offset)
        h = unpack_from(">54I", image.read(216))
        self.sections = list(zip(h[:18], h[18:36], h[36:]))
        _, self.base, length = max(self.sections[:7], key=lambda section: section[2])
        self.code = self.read(self.base, length)

    def read(self, address, length):
        for pos, start, size in self.sections:
            if start <= address and address + length <= start + size:
                self.image.seek(self.offset + pos + address - start)
                data = self.image.read(length)
                assert len(data) == length
                return data
        raise ValueError(hex(address))

    def word(self, i):
        return unpack_from(">I", self.code, i)[0]

    def immediate(self, i):
        return unpack_from(">h", self.code, i + 2)[0]

    def call(self, i):
        w = self.word(i)
        assert w & 0xFC000003 == 0x48000001
        return i + ((w & 0x03FFFFFC) ^ 0x02000000) - 0x02000000

    def find(self, *words):
        pattern = pack(f">{len(words)}I", *words)
        i = self.code.index(pattern)
        assert i % 4 == 0 and self.code.count(pattern) == 1
        return i


def inventory(dol, xd):
    # Indexed getters: cmplwi slot,count; ...; multiply by 4; add pouch offset.
    # Coordinates are relative to Trainer1, while Lua starts at its ID32.
    base = 0x4C8 if xd else 0x780
    p = dol.find(0x548313BA, 0x38630000 + base, 0x7C651A14, 0x4E800020) + 4
    assert dol.word(p + 0x50) == 0x8063002C  # lwz r3,0x2c(r3)
    assert dol.word(p + 0x20) == 0x28000006
    assert dol.word(p + 0x30) == 0x1C600000 + (0xC4 if xd else 0x138)
    assert dol.word(p + 0x34) == 0x38630030
    cursor = base
    for j, count in enumerate((30 if xd else 20, 43, 16, 64, 46, 3)):
        at = p - 0x34 * j
        assert dol.word(at - 0x14) == 0x28000000 + count
        assert dol.word(at - 4) == 0x548313BA  # rlwinm r3,r4,2,14,29
        assert dol.word(at) == 0x38630000 + cursor
        assert dol.word(at + 4) == 0x7C651A14
        cursor += count * 4
    # Money, coupons, and the adjacent third counter. PKHeX identifies that
    # last counter as CouponsTotal in Colosseum only.
    wallet = 0x8E4 if xd else 0xA84
    for j in range(3):
        slot = p - 0x398 - 0x48 * j
        field = wallet + 4 * j
        assert dol.word(slot) == 0x80630000 + field
        assert dol.word(slot + 0x30) == 0x90830000 + field
        assert dol.word(slot + 0x1C) >> 16 == 0x3CA0
        assert dol.word(slot + 0x20) >> 16 == 0x3805
        assert dol.immediate(slot + 0x1C) * 65536 + dol.immediate(slot + 0x20) == 9999999
    return base - 0x2C, wallet - 0x2C


def xd_layout(dol, jp):
    # Follow the game's live-data selector through its table and individual
    # functions. For a large offset, addis contributes the signed high half.
    switch = dol.find(0x2800001C, 0x41810104)
    assert dol.word(switch + 8) >> 16 == 0x3C80
    assert dol.word(switch + 16) >> 16 == 0x3884
    table = ((dol.word(switch + 8) << 16) + dol.immediate(switch + 16)) & 0xFFFFFFFF
    slots = unpack_from(">29I", dol.read(table, 29 * 4))
    def getter(index):
        pos = dol.call(slots[index] - dol.base) + 16
        upper = 0
        if dol.word(pos) >> 16 == 0x3C63:
            upper = dol.immediate(pos) << 16
            pos += 4
        assert dol.word(pos) >> 16 == 0x3863 and dol.word(pos + 4) == 0x4E800020
        return upper + dol.immediate(pos)
    result = tuple(map(getter, (1, 2, 11, 12, 15)))
    assert result == ((0xA0, 0x130, 0xC740, 0xC820, 0xE2B0) if jp else
                      (0xA0, 0x140, 0xC790, 0xC870, 0xE380))
    # ShadowInfo[shadowID] requests block 15 and rejects indices >=128.
    shadow = dol.find(0x281F0080, 0x40800010, 0x1C1F0000 + (60 if jp else 72), 0x7C630214)
    assert dol.word(shadow - 0x18) == 0x3880000F
    assert dol.call(shadow - 4) == switch - 0x48
    assert dol.word(shadow - 0x2C) == 0x90030024  # purification value
    # Import clamps the direct copies to the true sizes; padding between
    # runtime blocks is not part of the daycare slot or memo.
    for index, slot, size in ((11, 4, 8 + 0xC4), (12, 5, 4 + 500 * 12),
                              (15, 7, 128 * (60 if jp else 72))):
        op = dol.find(0xA0BF0018 + 2 * slot, 0x28050000 + size,
                      0x40810008, 0x38A00000 + size)
        assert dol.word(op - 12) == 0x38800000 + index
        assert dol.call(op - 4) == switch - 0x48
    return result


def colo_layout(dol):
    # Colosseum's live-data base is the configuration block (slot+8).
    memo = dol.find(0x3C630001, 0x386382A8, 0x4E800020)
    assert dol.word(memo + 0x1C) == 0x3C630001
    assert dol.word(memo + 0x20) == 0x38638168
    assert dol.word(memo + 0xBC) == 0x38630070
    return 0, 0x70, 0x8168, 0x82A8


def memo_records(dol):
    # Count as a halfword at offset zero; compare the low 14 bits of
    # the halfword at 4+12*i, not the complete-entry flag.
    at = dol.find(0xA0DF0000, 0x5464043E, 0x38E00000, 0x48000024, 0x54E0043E,
                  0x1CA0000C, 0x38050004, 0x7C1F022E, 0x540004BE)
    assert dol.word(at + 0x40) == 0x60658000  # new records can have bit 15 set
    assert dol.word(at + 0x4C) == 0xB0A40004
    assert dol.word(at + 0x7C) == 0xA07F0000
    assert dol.word(at + 0x80) == 0x38030001
    assert dol.word(at + 0x84) == 0xB01F0000
    init = [w for w, in iter_unpack(">I", dol.code[at + 0x90:at + 0x120])]
    assert any(w & 0xFFE0FFFF == 0x2C0001F4 for w in init)
    assert 0x3BFF000C in init


def clock(dol, code):
    # The config getter returns the nested data at +8. The ticking routine
    # reads that data's +0x18 float, or +0x28 double on US XD.
    wide = code == "GXXE"
    offset = 0x28 if wide else 0x18
    load = (0xC8230000 if wide else 0xC0230000) + offset
    at = dol.code.index(pack(">II", load, 0x4E800020))
    child = at + {"GC6J": 0xC8, "GC6E": 0xC8, "GXXJ": 0x118, "GXXE": 0x110}[code]
    assert dol.word(child) == 0x38630008 and dol.word(child + 4) == 0x4E800020
    # Resolve r2-relative clock limit in seconds from the retail small data.
    upper, lower = unpack_from(">II", dol.read(0x8000332C, 8))
    assert upper >> 16 == 0x3C40 and lower >> 16 == 0x6042
    r2 = ((upper & 65535) << 16) + (lower & 65535)
    tick = {"GC6J": 0x80005E78, "GC6E": 0x80005F1C,
            "GXXJ": 0x8005A8E8, "GXXE": 0x8005C164}[code] - dol.base
    assert dol.call(tick) == at - 8
    op = next(i for i in range(tick, tick + 80, 4)
              if dol.word(i) >> 16 == (0xC802 if wide else 0xC002))
    seconds, = unpack_from(">d" if wide else ">f", dol.read(r2 + dol.immediate(op), 8))
    assert seconds == {"GC6J": 360000, "GXXE": 3599940}.get(code, 359940)
    return 8 + offset, int(seconds)


def verify(path):
    with path.open("rb") as image:
        code = image.read(4).decode("ascii", "replace")
        if code not in ("GC6J", "GC6E", "GXXJ", "GXXE"):
            return None
        dol = Dol(image)
        xd = code.startswith("GXX")
        bag, wallet = inventory(dol, xd)
        config, trainer, care, memo, *_ = xd_layout(dol, code.endswith("J")) if xd else colo_layout(dol)
        memo_records(dol)
        clock_at, seconds = clock(dol, code)
        tid = trainer + 0x2C
        print(f"{code} relative to ID32: bag {bag:#x}, wallet {wallet:#x}, "
              f"clock {config + clock_at - tid:#x} ({seconds}s), daycare {care-tid:#x}, "
              f"memo {memo-tid:#x} (500 x 12)")
        return code


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.iso")
    seen = {verify(path) for path in paths} - {None}
    if not seen:
        raise SystemExit("No Japanese or US Colosseum or XD images")
