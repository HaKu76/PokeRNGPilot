"""Read-only checks for Orre battle IDs, opponent records and room transitions.

Run from the project root with python -B tests/tracker_gc_battle.py [images...].
No emulator, RAM snapshots or memory cards are used.
"""
from pathlib import Path
import struct
import sys

from tracker_evolutions_gc import common_rel
from tracker_gc_opponent import Dol


# DOL call to the battle-table getter, global ID, battle copy, table pointer,
# and pointer to the top scene entry (Colosseum) or manager (XD).
LAYOUT = {
    "GC6J": (0x80208F70, 0x466C76, 0x459482, 0x464634, 0x466380),
    "GC6E": (0x8020D6B0, 0x47B5D6, 0x46DDA2, 0x478F54, 0x47ACC8),
    "GXXJ": (0x80206B5C, 0x4C8DF0, 0x47EC62, 0x4C5E9C, 0x4C8640),
    "GXXE": (0x8020BEB0, 0x4EB910, 0x4A1742, 0x4E8984, 0x4EB150),
}


def u32(data, pos):
    return struct.unpack_from(">I", data, pos)[0]


def symbols(rel):
    """Match each REL init load to its destination in the DOL small data area."""
    def addresses(pos):
        at = 0
        while True:
            delta, kind, section, value = struct.unpack_from(">HBBI", rel, pos)
            pos += 8
            at += delta
            if kind == 203:  # R_DOLPHIN_END
                return
            if kind == 202:  # R_DOLPHIN_SECTION
                at = 0
            if kind == 6:  # R_PPC_ADDR16_HA
                yield at, section, value

    imports = u32(rel, 0x28)
    own, external = addresses(u32(rel, imports + 4)), addresses(u32(rel, imports + 12))
    assert u32(rel, imports) == u32(rel, 0) and u32(rel, imports + 8) == 0
    table = u32(rel, 0x10)
    for (src, section, addend), (dst, _, address) in zip(own, external):
        if src == dst + 4:
            yield address - 0x80000000, u32(rel, table + section * 8) + addend


def check(d, rel, code):
    lookup, battle, copy, slot, scene = LAYOUT[code]
    xd = code.startswith("GXX")
    sy = dict(symbols(rel))
    w, bl = d.word, d.branch
    sda = ((w(0x80003334) & 255) << 16) | (w(0x80003338) & 65535)

    def global_at(addr, opcode):
        assert w(addr) >> 16 == opcode, hex(addr)
        return sda + ((w(addr) & 65535) ^ 32768) - 32768

    # The game loads the ID (not the player's TID), uses it as the index,
    # and passes that same value in r4 to initialize the live battle object.
    get = bl(lookup - 8)
    assert global_at(get, 0xA06D) == global_at(get - 8, 0xB06D) == battle
    assert w(lookup - 4) == 0x7C7D1B78 and w(lookup + 0x20) == 0x7FA4EB78
    table = bl(lookup)
    assert global_at(table, 0x808D) == slot - 4
    assert w(table + 8) == 0x80040000 and w(table + 16) == 0x4180000C
    assert global_at(table + 0x20, 0x806D) == slot
    stride = 60 if xd else 56
    assert w(table + 0x1C) == 0x1C030000 + stride
    assert w(table + 0x24) == 0x7C630214
    assert u32(rel, sy[slot - 4]) == (442 if xd else 566)
    assert bl(table - (0xAA4 if xd else 0x5E4)) == get - 8
    clear = table - (0x914 if xd else 0x3D0)
    assert w(clear - 4) == 0x38600000 and bl(clear) == get - 8

    init = bl(lookup + 0x24)
    if xd:
        setter = bl(init + 0x28)
        root, write = bl(setter + 0x1C), bl(setter + 0x24)
        # Normal deck and DTNR index occupy the high and low halves of
        # one word. An in-memory Battle CD override uses a different table.
        deck, trainer, participant = table - 0x298, table - 0x240, table - 0x198
        assert bl(deck + 0x14) == bl(trainer + 0x18) == participant
        assert w(participant + 0x24) == 0x54831D78 and w(participant + 0x28) == 0x3863001C
        assert w(deck + 0x28) == 0xA01F0008 and w(deck + 0x38) == 0x5403843E
        assert w(trainer + 0x2C) == 0xA01E0008 and w(trainer + 0x3C) == 0x5403043E
        cd = bl(trainer + 0x48)
        assert w(deck + 0x40) == 0x38600004 and w(trainer + 0x84) == 0x8003000C
        assert global_at(cd, 0x808D) == slot + 0x4C and global_at(cd + 32, 0x806D) == slot + 0x50
        assert w(cd + 28) == 0x1C03003C and u32(rel, sy[slot + 0x4C]) == 68
        overrides = [u32(rel, sy[slot + 0x50] + 60*i + 12) & 65535 for i in range(68)]
        assert max(overrides) == 126 and [i for i, n in enumerate(overrides) if not n] == list(range(51, 56))
        jump = d.find("3c601850386334004e8000203c60184e") - 0x24
        ids = [d.pointer(w(d.pointer(jump + 12, 8) + i*4), 4) >> 16 for i in range(1, 8)]
        assert ids == [0x1850, 0x184E, 0x184F, 0x1851, 0x184B, 0x184C, 0x195F]
        for i in range(1, 442):
            p = sy[slot] + stride * i
            assert rel[p+8:p+10] == bytes(2)
            group, enemy = struct.unpack_from(">HH", rel, p + 36)
            assert 1 <= group <= 7 and 0 < enemy < (0, 233, 101, 41, 127, 2, 69, 8)[group]
        # The stack index is changed *before* the room is written.
        push = d.find("7c9e2378808300043804000190030004") + 4
        assert w(push - 0x44) == 0x3804FFFF and bl(push - 0x3C) == bl(push + 12)
        store = bl(push + 0x28)
        assert (w(store), w(store+4), w(store+8)) == (0x90830004, 0x38045001, 0x90030000)
        assert w(bl(bl(push + 12) + 12) + 8) == 0x1C000224
        new_scene = bl(bl(table - 0x978) + 12)
        assert global_at(new_scene + 16, 0x806D) == scene
    else:
        # Colosseum dispatches battle-field writes through key 13.
        assert w(init + 0x228) == 0x38A0000D
        setter = bl(init + 0x230)
        root = bl(setter + 0x84)
        write = bl(w(d.pointer(setter + 0xA4, 8) + 13*4) + 8)
        participant = table - 0x90
        assert w(participant + 0x24) == 0x54841D78 and w(participant + 0x28) == 0x38840018
        assert w(participant + 0x40) == 0xA0640000
        assert all(0 < u32(rel, sy[slot] + stride * i + 32) >> 16 < 820 for i in range(1, 566))
        # The transition global can be -1. The current stack entry points
        # to a 76-byte room definition, while its second word holds room+0x5001.
        setup = d.find("1c67001493e1001c7cdf3378") - 0x14
        allocate = 0x80005894 if code == "GC6J" else 0x80005904
        assert bl(allocate) == setup and w(allocate - 16) == 0x38600004
        push = d.find("1c86001490cd")
        assert global_at(push+4, 0x90CD) == scene - 4 and global_at(push+12, 0x908D) == scene
        assert w(push + 0x34) == 0x8004000C and w(push + 0x48) == 0x3884004C
        assert w(push + 0x5C) == 0x90830000 and w(push + 0x68) == 0x38845001
        assert w(push + 0x538) == 0x1CA70014 and global_at(push + 0x544, 0x90AD) == scene
        current = bl(table - 0x5E0)
        assert global_at(current, 0x806D) == scene
        assert w(current + 4) == 0x80630000 and w(current + 16) == 0x8063000C
        transition = bl(table - 0x4AC)
        request = global_at(transition + 0x3C, 0x93ED)
        assert request == global_at(push + 0x60, 0x808D)
        assert w(transition - 0x30) == 0x3800FFFF
        assert request == global_at(transition - 0x28, 0x900D)
    assert d.pointer(root, 4) + 0x12 == copy + 0x80000000 and w(write + 8) == 0xB0830012
    print(f"{code} battle={battle:06X} live={copy:06X} rows={u32(rel, sy[slot-4])} "
          f"table={slot:06X} scene={scene:06X}")


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.iso")
    seen = set()
    for path in paths:
        with path.open("rb") as stream:
            code = stream.read(4).decode("ascii", "replace")
            if code in LAYOUT:
                check(Dol(stream), common_rel(stream), code)
                seen.add(code)
    if not seen:
        raise SystemExit("No supported GameCube images")
