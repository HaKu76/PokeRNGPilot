"""Check party-status conversion against unmodified GameCube DOLs, read-only.

No emulator or memory card is used. Check the GameCube-to-GBA conversion
and the game's field accessors. This does not sample live battle timing.
"""
from pathlib import Path
import struct
import sys


class Dol:
    def __init__(self, stream):
        stream.seek(0x420)
        start, = struct.unpack(">I", stream.read(4))
        stream.seek(start)
        table = struct.unpack(">54I", stream.read(216))
        self.sections = [(p, a, n) for p, a, n in zip(table, table[18:], table[36:]) if n]
        size = max(p + n for p, a, n in self.sections)
        assert 0 < size < 0x1800000
        stream.seek(start)
        self.data = stream.read(size)
        assert len(self.data) == size

    def offset(self, addr):
        for p, a, n in self.sections:
            if a <= addr < a + n:
                return p + addr - a
        raise ValueError(hex(addr))

    def find(self, signature):
        data = bytes.fromhex(signature)
        assert self.data.count(data) == 1, signature
        index = self.data.index(data)
        return next(a + index - p for p, a, n in self.sections if p <= index < p + n)

    def word(self, addr):
        return struct.unpack_from(">I", self.data, self.offset(addr))[0]

    def branch(self, addr):
        op = self.word(addr)
        assert op & 0xFC000003 == 0x48000001, hex(addr)  # relative bl
        return addr + (((op & 0x03FFFFFC) ^ 0x02000000) - 0x02000000)

    def pointer(self, start, delta):
        high, low = self.word(start), self.word(start + delta)
        assert high >> 26 == 15 and low >> 26 == 14  # lis / addi
        return ((high & 65535) << 16) + ((low & 65535) ^ 32768) - 32768


def check_colosseum(d, status, sleep, toxic):
    # Follow the status dispatcher to its common table (group 5, field 0x7C).
    get = d.branch(status + 0x54)
    table = d.pointer(d.branch(get + 0x50) + 0x1C, 4)
    group = d.pointer(d.branch(get + 0x68) + 0x18, 8)
    accessor = d.branch(d.word(group + 4 * 5) + 0x10)
    fields = d.pointer(accessor + 0x7C, 8)
    slot = d.branch(d.word(fields + 4 * 0x7C) + 8)
    assert d.word(slot + 0x28) == 0x38630064  # addi r3,r3,0x64
    # Status number (big endian), sleep turns, toxic counter.
    for block, site, op in ((get, 0xA4, 0xA0630000), (d.branch(sleep + 0x54), 0x168, 0x88630004),
                            (d.branch(toxic + 0x54), 0x168, 0x88630006)):
        assert d.word(d.branch(block + site) + 0x10) == op
    # Separate invalid, ability, egg byte getters in CK3.
    flag = d.find("886300cd4e800020")
    assert d.word(flag + 0x74) == 0x886300CC and d.word(flag + 0x8C) == 0x886300CB
    return table


def check_xd(d, status, sleep, toxic):
    get = d.branch(status + 0x28)
    assert d.word(get + 0x20) == 0xA0630008
    table = d.pointer(d.branch(get + 0x0C) + 0x1C, 4)
    # XK3 uses adjacent bytes for status, toxic counter and sleep turns.
    for block, site, off in ((status, 0x80, 0x16), (toxic, 0x38, 0x17), (sleep, 0x38, 0x18)):
        assert d.word(d.branch(block + site)) == 0x88630000 + off
    # Read bit 5 from the flags at 0x1D, followed by friendship and item getters.
    d.find("8803001d5403dffe3003ffff7c0019105403063e4e800020886300144e800020a06300064e800020a0630002")
    return table


def check_types(d, xd):
    # In the same branch both games test Flying, Levitate, then Steel.
    # Follow the two getters rather than guessing types from species data.
    signature = bytes.fromhex("5460043e2800001a")
    sites = []
    for p, addr, length in d.sections:
        at = d.data.find(signature, p, p + length)
        while at >= 0:
            a = addr + at - p
            if d.word(a - 28) == 0x38800002 and d.word(a + 20) == 0x38800008:
                sites.append(a)
            at = d.data.find(signature, at + 1, p + length)
    site, = sites
    has_type = d.branch(site - 24)
    assert d.branch(site + 24) == has_type
    ability = d.branch(site - 4)
    if xd:
        getter = d.branch(has_type + 0x1C)
        assert d.branch(has_type + 0x38) == getter
        types = d.branch(getter + 12)
        ability = d.branch(ability + 12)
    else:
        getter = d.branch(has_type + 0x24)
        assert d.branch(has_type + 0x48) == d.branch(ability + 0x18) == getter
        assert d.word(has_type + 8) == 0x38A000FF and d.word(ability + 12) == 0x38A00100
        table = d.pointer(getter + 0x7C, 8)
        types = d.branch(d.word(table + 4 * 0xFF) + 8)
        ability = d.branch(d.word(table + 4 * 0x100) + 4)
    assert d.word(types + 0x14) == 0x28000002  # two halfwords
    assert d.word(types + 0x2C) == (0xA0630808 if xd else 0xA063065C)
    assert d.word(ability + 0x10) == (0xA063080C if xd else 0xA0630660)


def check_field(d, code):
    """Walk the two sides, trainers, six roster entries and two field positions."""
    xd = code[:3] == b"GXX"
    # The game uses different strides for the roster, its battle copy and the
    # two active positions. The side accessor sits just before the global getter.
    active = d.find("1c60089438631b7c" if xd else "1c6006e038631314")
    roster = active + 0x34
    party = d.find("1c6000c438630030" if xd else "1c60013838630030")
    side = d.find("1c606ef0386300147c651a144e800020" if xd else "1c605230386300147c651a144e800020")
    root = d.pointer(side + 0x70, 4)
    assert d.word(side + 0x78) == 0x4E800020
    assert d.word(roster) == (0x1C600300 if xd else 0x1C600154)
    assert d.word(roster + 4) == (0x3863097C if xd else 0x38630B1C)
    assert d.word(active + 0x6C) == 0x38630004  # trainer data starts four bytes in
    for accessor, count in ((side, 2), (active, 2), (roster, 6), (party, 6)):
        assert d.word(accessor - 0x10) == 0x28000000 + count
    # XD has two copies of the trainer accessor.
    trainer = "1c603744" if xd else "1c6028e4"
    select = bytes.fromhex("280000024180000c386000004e800020" + trainer + "386300647c651a144e800020")
    assert d.data.count(select) == (2 if xd else 1)
    owner = root + 0x14 + (d.word(side) & 65535) + 0x64
    # Cross-check the independently derived trainer root with PokeLua's
    # opponent PID address, then check what the tracker script actually uses.
    enemy = owner + 4 + 0x30 + (0x28 if xd else 4)
    script = Path("scripts/dolphin.lua").read_text(encoding="utf8")
    row = script.split(code.decode() + "={", 1)[1].split("}", 1)[0].split(",")
    assert int(row[2], 0) == enemy - 0x80000000

    # The original and current pointers are initialized together, then both
    # cleared. The game tests current == address of the embedded copy (+8).
    cmp = d.find("7c1f18507c0000345403de3ebbc10008")
    if xd:
        assert d.word(d.branch(cmp - 0x10) + 16) == 0x80630004
        assert d.word(d.branch(cmp - 4) + 16) == 0x38630008
        gate = d.find("5460043e280000014082000c38600000480000707fe3fb78") - 4
        for pos, store in ((0, 0x90830000), (12, 0x90830004)):
            write = d.branch(gate - 0xB4 + pos)
            assert d.word(write + 8) == store
            assert d.branch(gate + 0x178 + pos) == write
            assert d.word(gate + 0x174 + pos) == 0x38800000
        for pos, getter in ((-0x240, 0x88630860), (-0x1C4, 0x886300DD),
                            (0x1C, 0x80630000), (0x74, 0xA86300D8)):
            assert d.word(d.branch(gate + pos) + 16) == getter
        assert d.word(d.branch(d.branch(gate + 0x48) + 0x1C) + 16) == 0x38630004
    else:
        getter = d.branch(cmp - 4)
        assert d.branch(cmp - 0x1C) == getter
        assert d.word(cmp - 0x24) == 0x38A000D6 and d.word(cmp - 12) == 0x38A000D7
        fields = d.pointer(getter + 0x7C, 8)
        for key, expected in ((0xCB, 0x80630000), (0xCC, 0x38630004), (0xCE, 0xA863014C),
                              (0xD2, 0x88630151), (0xD5, 0x80630000), (0xD6, 0x80630004),
                              (0xD7, 0x38630008), (0x120, 0x886306AC)):
            site = d.word(fields + key * 4)
            assert d.word(d.branch(site + 4) + 16) == expected
        gate = cmp + 0x7918
        for i, key in enumerate((0xD5, 0xD6)):
            init = gate + 0x2F4 + 24 * i
            clear = gate + 0x67C + 24 * i
            assert d.word(init) == d.word(clear) == 0x38A00000 + key
            assert d.word(clear + 8) == 0x38E00000
            assert d.branch(init + 8) == d.branch(clear + 12)

    # A halfword in the small-data area rejects the inactive state (1).
    sda = ((d.word(0x80003334) & 65535) << 16) + (d.word(0x80003338) & 65535)
    mode = d.word(d.branch(gate))
    assert mode >> 16 == 0xA06D and d.word(gate + 8) == 0x28000001
    state = sda + ((mode & 65535) ^ 32768) - 32768
    print(code.decode(), f"root={root:08X} trainer={owner:08X} mode={state:08X} "
          f"roster={owner + (d.word(roster + 4) & 65535):08X} "
          f"field={owner + (d.word(active + 4) & 65535):08X}")


def check(path):
    with path.open("rb") as stream:
        code = stream.read(4)
        if code[:3] not in (b"GC6", b"GXX"):
            return False
        d = Dol(stream)
    # Unique toxic conversion: shift its counter by 8, OR the GBA toxic bit.
    start = d.find("5400402e60000080541f043e") - 0x24
    status = d.branch(start + 4)
    for pos, number, flag in ((0, 4, 128), (0x38, 5, 64), (0x5C, 7, 32),
                              (0x80, 6, 16), (0xA4, 3, 8), (0xC8, 8, 0)):
        assert d.word(start + pos) == 0x38800000 + number  # li r4,number
        assert d.branch(start + pos + 4) == status
        if flag and number != 4:
            assert d.word(start + pos + 0x14) == 0x63E00000 + flag
    sleep = d.branch(start + 0xE4)
    toxic = d.branch(start + 0x1C)
    check_layout = check_xd if code[:3] == b"GXX" else check_colosseum
    table = check_layout(d, status, sleep, toxic)
    for number in range(3, 9):
        record = table + number * 20
        assert d.word(record) >> 16 == 0x0500 and d.word(record + 8) >> 16 == 0x7C
    assert d.word(table + 4 * 20) & 255 == 15  # toxic cap
    assert d.word(table + 8 * 20 + 4) >> 24 == 7  # sleep cap
    print(code.decode(), f"0x{start:08X} six party statuses and invalid flag OK")
    check_field(d, code)
    check_types(d, code[:3] == b"GXX")
    return True


if __name__ == "__main__":
    images = [Path(name) for name in sys.argv[1:]] or Path("roms").rglob("*.iso")
    if not sum(check(image) for image in images):
        raise SystemExit("No supported GameCube images")
