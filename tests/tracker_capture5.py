"""Replay the Gen V capture check, with synthetic battle data and no game boot.

python tests/tracker_capture5.py [directory or .nds ...] (ndspy, unicorn, lupa).
Read ARM9 and the two battle overlays from each local cartridge. No ROM
bytes are exported. Tests cover the throw command through its response
packet, excluding the rest of the turn (AI, attacks, end-of-turn events).
"""

import sys
from math import isqrt
from pathlib import Path
from struct import pack, unpack_from

from lupa import LuaRuntime
from ndspy.codeCompression import decompress
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB, UC_HOOK_CODE, UC_HOOK_MEM_READ
from unicorn.arm_const import (UC_ARM_REG_PC, UC_ARM_REG_LR, UC_ARM_REG_SP,
                               UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_R2,
                               UC_ARM_REG_R7)

from tracker_field4 import literal, read_overlay

ROOT = Path(__file__).resolve().parents[1]
LUA = LuaRuntime(unpack_returned_tuples=True)
CAPTURE = LUA.execute((ROOT / "scripts/capture/capture.lua").read_text(encoding="utf-8-sig"))
MULT, INC = 0x5D588B656C078965, 0x269EC3
END, STACK = 0x023F0000, 0x023E0000
SERVER, SETUP, DEX, PARTY = 0x02200000, 0x02210000, 0x02220000, 0x02230000
MON = PARTY + 0x3910 + 0x224
RESULT, QUEUE = STACK + 0x1C, SERVER + 0x2000
# In-game item IDs. The Lua UI lists each of the two conditional bonuses
# separately so the battle can be checked even when the terrain is unknown.
ITEMS = {1: "Master", 2: "Ultra", 3: "Great", 4: "Poke", 6: "Net", 8: "Nest",
         9: "Repeat", 10: "Timer", 11: "Luxury", 12: "Premier", 14: "Heal", 15: "Quick"}


def call(data, pos):
    """Thumb BL destination, offset within the same address space as data."""
    high, low = unpack_from("<HH", data, pos)
    assert high >> 11 == 30 and low >> 11 == 31, hex(pos)
    return pos + 4 + (high - (0xF800 if high & 1024 else 0xF000)) * 4096 + 2 * (low & 2047)


def arithmetic(cpu, access, addr, size, value, user):
    # Emulate only the DS division and square-root I/O registers. Let the
    # SDK's actual ARM/Thumb instructions do their own fixed-point rounding.
    if 0x40002A0 <= addr < 0x40002A8:
        a, b = unpack_from("<QQ", cpu.mem_read(0x4000290, 16))
        cpu.mem_write(0x40002A0, pack("<Q", a // b))
    elif addr == 0x40002B4:
        a, = unpack_from("<Q", cpu.mem_read(0x40002B8, 8))
        cpu.mem_write(addr, pack("<I", isqrt(a)))


class Replay:
    def __init__(self, rom, header, overlay):
        arm_offset, _, arm_addr, size = unpack_from("<4I", header, 32)
        rom.seek(arm_offset)
        arm9 = decompress(rom.read(size))
        assert pack("<QI", MULT, INC) in arm9
        data, base = bytes(overlay.data), overlay.ramAddress

        def marker(sig):
            pattern = bytes.fromhex(sig)
            assert data.count(pattern) == 1
            return data.index(pattern)

        # IRDO rev 0: command 021AF5FC, capture check 021AF6F0,
        # critical check 021AFA64 and BattleRandom 021BD100.
        command = marker("f0b589b0051c002006900592081c0491")
        start = marker("f8b586b00d9d00900293002028700298171c0191")
        rand = marker("38b50c4d041c28696969aa68eb68")
        self.entry = base + command
        self.check = base + start
        assert call(data, command + 0x84) == start
        # Cross-check the RNG's state address with its independent state setter.
        self.rng = literal(data, rand + 2) + 8
        assert self.rng == literal(data, rand - 0x30)
        assert call(data, start + 0x19A) == rand
        critical = call(data, start + 0x140)
        assert call(data, critical + 0x76) == rand
        self.game = CAPTURE.identify(lambda a: header[a - 0x02FFFE00])

        cpu = self.cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
        cpu.mem_map(0x02000000, 0x400000)
        cpu.mem_map(0x04000000, 4096)
        cpu.mem_write(arm_addr, arm9)
        cpu.mem_write(base, data)
        # Dusk Ball checks a terrain lookup in a separate VRAM overlay.
        venues = read_overlay(rom, header, 169 if self.game.sequel else 95)
        cpu.mem_map(0x06898000, 0x8000)
        cpu.mem_write(venues.ramAddress, bytes(venues.data))
        cpu.hook_add(UC_HOOK_MEM_READ, arithmetic, begin=0x40002A0, end=0x40002B4)
        power = base + call(data, start + 0x136)
        self.bonus = literal(arm9, power - arm_addr + 2) + (0x24 if self.game.sequel else 0x36)
        self.flags = SETUP + (0x9C if self.game.sequel else 0x82)
        # Two one-member teams, with the wild opponent in slot 1. Feed
        # exactly this synthetic memory to both the Lua and native routines.
        cpu.mem_write(self.rng - 8, pack("<II", 0x12, PARTY))
        cpu.mem_write(self.rng + 32, pack("<I", SERVER + 0x5000))
        cpu.mem_write(SERVER + 0x500F, b"\x03")
        battle = PARTY - (0x640 if self.game.sequel else 0x634)
        cpu.mem_write(SERVER + 4, pack("<I", battle))
        cpu.mem_write(battle, pack("<I", SETUP))
        cpu.mem_write(SETUP + (0x80 if self.game.sequel else 0x68), pack("<I", DEX))
        cpu.mem_write(PARTY + 0x490, pack("<I", 1))
        cpu.mem_write(PARTY + 0xF50, pack("<I", 1))
        cpu.mem_write(MON - 12, pack("<I", SERVER + 0x3000))
        cpu.mem_write(SERVER + 12, pack("<I", QUEUE))
        cpu.mem_write(SERVER + 8, pack("<I", SERVER + 0x4000))
        roster = pack("<II20xB3xI20xB", battle, MON - 0x224 - 12, 1, MON - 12, 1)
        cpu.mem_write(SERVER + 0x4000, roster)
        cpu.mem_write(battle + 0x428, b"\0\1\xff\xff\xff\xff")
        self.memory = LUA.table(readbyte=lambda a: cpu.mem_read(a, 1)[0],
                                readwordunsigned=lambda a: unpack_from("<H", cpu.mem_read(a, 2))[0],
                                readdwordunsigned=lambda a: unpack_from("<I", cpu.mem_read(a, 4))[0])

        def at(addr, fn):
            cpu.hook_add(UC_HOOK_CODE, fn, begin=addr, end=addr)

        # The only function stub is the ROM file lookup for personal data.
        # HP, types, status, terrain, dex counts and all RNG calls use game code.
        def personal(c, pc, sz, u):
            assert c.reg_read(UC_ARM_REG_R2) == 8
            rate = {1: 45, 129: 255, 150: 3}[c.reg_read(UC_ARM_REG_R0)]
            c.reg_write(UC_ARM_REG_R0, rate)
            c.reg_write(UC_ARM_REG_PC, c.reg_read(UC_ARM_REG_LR))

        at(base + call(data, start + 0xB0), personal)
        at(base + rand, lambda c, *_: self.trace.append(c.reg_read(UC_ARM_REG_R0)))
        at(base + rand + 0x32, lambda c, *_: self.rolls.append(c.reg_read(UC_ARM_REG_R0)))
        at(base + critical + 0x7C, lambda c, *_: self.cc.append(c.reg_read(UC_ARM_REG_R1)))
        at(self.check + 0x18A, lambda c, *_: self.threshold.append(c.reg_read(UC_ARM_REG_R7)))
        at(self.check + 0xC8, lambda c, *_: self.ball.append(c.reg_read(UC_ARM_REG_R0)))

    def throw(self, seed, dex, item=4, species=1, hp=33, level=11, turns=3,
              status=0, dark=False, water=False, power=0, venue=0, hour=12, terrain=0):
        cpu = self.cpu
        cpu.mem_write(self.rng, pack("<QQQ", seed, MULT, INC))
        cpu.mem_write(SERVER + 0x14, b"\0" * 4)
        cpu.mem_write(SERVER + 0x3000, b"\0" * 256)
        cpu.mem_write(self.bonus, pack("<H", 100 + 10 * power))
        cpu.mem_write(SETUP + 8, pack("<II4xB", venue, terrain, hour))
        cpu.mem_write(self.flags, pack("<I" if self.game.sequel else "<H", dark * 32 + water))
        cpu.mem_write(DEX, pack("<II", 0xBEEFCAFE, 0) + ((1 << dex) - 1).to_bytes(82, "little"))
        cpu.mem_write(MON, pack("<HHH6xBBBB", species, 100, hp, level, 12, 0, 128))
        cpu.mem_write(MON + 0xEC, bytes([10 if species == 129 else 11, 0]))
        cpu.mem_write(MON + 0x14, b"\0" * 20)
        if status:
            cpu.mem_write(MON + 0x10 + 4 * status, b"\1")
        cpu.mem_write(MON + 0x13A, pack("<H", turns))
        cpu.mem_write(SERVER + 0x10, pack("<I", turns))
        cpu.mem_write(RESULT, b"\xff\xff")
        cpu.reg_write(UC_ARM_REG_SP, STACK + 0x38)
        cpu.reg_write(UC_ARM_REG_LR, END | 1)
        cpu.reg_write(UC_ARM_REG_R0, SERVER)
        cpu.reg_write(UC_ARM_REG_R1, MON - 0x224 - 12)
        cpu.reg_write(UC_ARM_REG_R2, item)
        cpu.mem_write(QUEUE, b"\0" * 13)
        self.trace, self.rolls, self.threshold, self.cc, self.ball = [], [], [], [], []
        # Localized ROMs use Lua's 64 probes per read for up to 4096 words.
        for _ in range(66):
            m = CAPTURE.read(self.game, self.memory)
            if m is not None:
                break
        assert m and not m.busy and m.dex == dex and self.game.rng == self.rng
        assert ((m.hi << 32) | m.lo) == seed
        rows, rolls, skip = CAPTURE.predict(m, 0, power)
        assert skip == 0
        if item == 7:
            name = "DiveWater" if water or terrain == 6 else "DiveLand"
        elif item == 13:
            night = venue in (4, 5) or (venue in (0, 1, 2, 3, 6, 7, 8, 10) and hour == 23)
            name = "DuskNight" if night else "DuskDay"
        else:
            name = ITEMS[item]
        row = next(row for row in rows.values() if row.name == name)
        case = (self.game.code, name, seed, dex, species, level, hp, status, turns, power)
        cpu.emu_start(self.entry | 1, END, count=150000)
        assert cpu.reg_read(UC_ARM_REG_PC) == END and cpu.reg_read(UC_ARM_REG_R0) == 1, case

        # Command 0x46 packs critical, caught, checks passed and slot. Lua
        # displays shakes, which differ from passed checks on a late failure.
        crit, passed = cpu.mem_read(RESULT, 2)
        kind, flags, ball = unpack_from(">HBH", cpu.mem_read(QUEUE + 8, 5))
        assert self.memory.readdwordunsigned(QUEUE) == 5 and kind == 0x46 and ball == item, case
        assert flags >> 5 == 1 and (flags >> 3) & 3 == passed and flags & 1 == crit, case
        hit = bool(flags & 4)
        assert (hit, bool(crit)) == (row.hit, row.critical), case
        assert self.ball == ([] if item == 1 else [row.bonus]), (case, self.ball, row.bonus)
        assert self.cc == ([] if row.cc is None else [row.cc]), (case, self.cc, row.cc)
        assert self.threshold == ([] if row.threshold == 65536 else [row.threshold]), case
        if hit:
            assert passed == (1 if crit else 3), case
        else:
            assert row.shakes == (1 if crit else 3 if passed == 2 else passed), case

        # A guaranteed catch can still spend a critical roll; Master Ball
        # returns even earlier. Every failed attempt stops at the first miss.
        draws = [256] if dex > 30 and item != 1 else []
        if row.threshold < 65536:
            draws += [65536] * (passed + int(not hit))
        assert self.trace == draws and row.calls == len(draws), (case, self.trace, draws, row.calls)
        assert self.rolls == [rolls[i] // (65536 // n) for i, n in enumerate(draws, 1)], case
        hi, lo = m.hi, m.lo
        for _ in draws:
            hi, lo = CAPTURE.step5(hi, lo)
        assert cpu.mem_read(self.rng, 8) == pack("<II", lo, hi), case
        return hit, bool(crit), len(draws)


def verify(path):
    with path.open("rb") as rom:
        header = rom.read(0x58)
        if header[12:15] not in (b"IRA", b"IRB", b"IRD", b"IRE"):
            return 0
        overlay = 167 if header[12:15] in (b"IRD", b"IRE") else 93
        replay = Replay(rom, header, read_overlay(rom, header, overlay))
    cases = 0

    def check(*args, **kwargs):
        nonlocal cases
        cases += 1
        return replay.throw(*args, **kwargs)

    # Exercise each exit explicitly. Tuples are (caught, critical, total calls).
    for dex, seeds in ((30, (2, 1, 4, 0)), (31, (1, 4, 18, 2))):
        for i, seed in enumerate(seeds):
            assert check(seed, dex) == (i == 3, False, min(i + 1, 3) + int(dex > 30))
    assert check(0, 601) == (True, True, 2)
    assert check(129, 601) == (False, True, 2)
    # The critical threshold can be zero even when that call is required.
    assert check(0, 31, species=150) == (False, False, 2)
    assert replay.cc == [0]
    for dex in (30, 31):
        assert check(1, dex, item=1) == (True, False, 0)
        assert check(1, dex, item=2, species=129) == (True, False, int(dex > 30))
    assert check(0, 601, item=2, species=129) == (True, True, 1)

    # All supported ball types, including both sides of conditional bonuses.
    seed = 0xC407F19B9EB8BC55
    for ball in ITEMS:
        check(seed, 31, item=ball)
    check(seed, 31, item=6, species=129)
    for water, terrain in ((False, 0), (True, 0), (False, 6)):
        check(seed, 31, item=7, water=water, terrain=terrain)
    for level in (1, 3, 28, 29, 30, 31, 100):
        check(seed, 31, item=8, level=level)
    check(seed, 0, item=9)
    for turns in (0, 1, 9, 10, 11):
        check(seed, 31, item=10, turns=turns)
    for venue, hour in ((0, 12), (0, 23), (4, 12), (5, 12), (9, 23), (10, 23)):
        check(seed, 31, item=13, venue=venue, hour=hour)
    check(seed, 31, item=15, turns=0)
    for i, dex in enumerate((0, 30, 31, 150, 151, 300, 301, 450, 451, 600, 601, 649)):
        check(seed, dex, status=i % 6, dark=True, power=i % 4, hp=100 - i)

    print(f"{replay.game.code} rev {header[30]} ov{overlay} command {replay.entry:08X}"
          f" check {replay.check:08X} RNG {replay.rng:08X} throws {cases}")
    return cases


if __name__ == "__main__":
    if not __debug__:
        raise SystemExit("Run without -O to enable verification")
    roots = [Path(arg) for arg in sys.argv[1:]] or [ROOT / "roms"]
    paths = {p for root in roots for p in (root.rglob("*.nds") if root.is_dir() else [root])
             if p.is_file() and p.suffix.lower() == ".nds"}
    counts = [verify(path) for path in sorted(paths)]
    if not any(counts):
        raise SystemExit("No supported local Gen V ROMs found")
    print(f"Gen V capture verified: {sum(map(bool, counts))} ROMs, {sum(counts)} throws")
