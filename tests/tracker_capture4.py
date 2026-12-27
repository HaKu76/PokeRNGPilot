"""Replay Gen IV throws against the cartridge and scripts/capture/capture.lua.

Run python -B tests/tracker_capture4.py [roms or .nds paths] with ndspy,
unicorn and lupa. Only run the catch routine and its helpers in scratch RAM.
No game entry point, emulator, save files or external process. Skip values
are inputs: this checks the draws made by the throw, not the whole turn.
"""
from math import isqrt
from pathlib import Path
from struct import pack, unpack_from
import sys

from lupa.lua53 import LuaRuntime
from ndspy import fnt, narc
from ndspy.codeCompression import decompress
from unicorn import Uc, UC_ARCH_ARM, UC_MODE_THUMB, UC_HOOK_CODE, UC_HOOK_MEM_WRITE
from unicorn.arm_const import UC_ARM_REG_LR, UC_ARM_REG_PC, UC_ARM_REG_R0, UC_ARM_REG_R1, UC_ARM_REG_SP

from tracker_field4 import OVERLAY, literal, read_overlay
from tracker_records4 import branch_target, locations


BS = 0x02380000
CTX = 0x02390000
END = 0x023ff000
MON = CTX + 0x2D40 + 0xC0  # BattleMon in the first enemy slot
BALLS = {"Master": 1, "Ultra": 2, "Great": 3, "Poke": 4, "Safari": 5, "Net": 6,
         "DiveLand": 7, "DiveWater": 7, "Nest": 8, "Repeat": 9, "Timer": 10, "Luxury": 11,
         "Premier": 12, "DuskNight": 13, "DuskDay": 13, "Heal": 14, "Quick": 15,
         "Fast": 492, "Fast100": 492, "Level": 493, "LevelHigher": 493,
         "LevelDouble": 493, "LevelQuad": 493, "Lure": 494, "LureFishing": 494,
         "Heavy": 495, "Love": 496, "LovePair": 496, "Friend": 497, "Moon": 498, "MoonStone": 498}


def archive(rom, header, path):
    # Read only the named NARC through the original filename and FAT.
    offset, size, fat = unpack_from("<3I", header, 0x40)
    rom.seek(offset)
    index = fnt.load(rom.read(size))
    rom.seek(fat + 8 * index.idOf(path))
    start, stop = unpack_from("<II", rom.read(8))
    rom.seek(start)
    return narc.NARC(rom.read(stop - start)).files


class Capture:
    def __init__(self, rom, header):
        code = header[12:15]
        self.dp = code in (b"ADA", b"APA")
        self.hg = code in (b"IPK", b"IPG")
        path = {b"ADA": "poketool/personal/personal.narc",
                b"APA": "poketool/personal_pearl/personal.narc",
                b"CPU": "poketool/personal/pl_personal.narc"}.get(code, "a/0/0/2")
        self.profiles = archive(rom, header, path)
        battle = read_overlay(rom, header, OVERLAY[code])
        offset, _, base, size = unpack_from("<4I", header, 0x20)
        rom.seek(offset)
        arm = decompress(rom.read(size))
        data, addr = battle.data, battle.ramAddress

        # pokediamond/arm9/overlays/11/asm/ov11_02232264.s:
        # CalcBallShakesOnMonCatch. Identify the compare after LCRandom
        # or BattleSystem_Random, then the nearby 1048560 divisor.
        marker = bytes.fromhex("42 02 d2 6d 1c 04 2d")
        compare, = [i - 1 for i in locations(data, marker)
                    if pack("<I", 1048560) in data[i:i + 240]]
        assert data[compare] in (0xb0, 0xb8)  # cmp r0, r6 or r7
        threshold_reg = UC_ARM_REG_R0 + ((data[compare] >> 3) & 7)
        random = branch_target(data, compare - 4)
        if self.dp:
            self.state = literal(arm, addr + random - base)
        else:
            self.state = BS + literal(data, random + 2)
            assert self.state == BS + 0x2448
        start = next(i for i in range(compare - 6, compare - 1200, -2)
                     if data[i + 1] == 0xb5 and data[i] in (0xf0, 0xf8))
        self.start = addr + start
        # The ordinary and Safari paths use the same GetMonBaseStat.
        calls = [branch_target(data, i + 2) for i in range(start, start + 100, 2)
                 if data[i:i + 2] == bytes.fromhex("08 21")]
        assert len(calls) == 2 and calls[0] == calls[1]
        stat = addr + calls[0]

        self.cpu = cpu = Uc(UC_ARCH_ARM, UC_MODE_THUMB)
        cpu.mem_map(0x02000000, 0x400000)
        cpu.mem_map(0x04000000, 0x1000)
        cpu.mem_write(base, bytes(arm))
        cpu.mem_write(addr, bytes(data))
        self.rolls = []
        self.states = []

        # Supply the game file lookup and hardware square root. All integer
        # division, ball/status modifiers and RNG calls run native code.
        def get_stat(uc, *_):
            field = uc.reg_read(UC_ARM_REG_R1)
            assert field in (3, 8)  # base Speed (Fast Ball), catch rate
            species = uc.reg_read(UC_ARM_REG_R0)
            uc.reg_write(UC_ARM_REG_R0, self.profiles[species][field])
            uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

        def sqrt(uc, access, pos, length, value, _):
            assert length == 4
            self.put(0x040002b4, isqrt(value))

        def draw(uc, *_):
            self.rolls.append((uc.reg_read(UC_ARM_REG_R0), uc.reg_read(threshold_reg)))

        def update(uc, access, pos, length, value, _):
            assert length == 4
            self.states.append(value)

        cpu.hook_add(UC_HOOK_CODE, get_stat, begin=stat, end=stat)
        cpu.hook_add(UC_HOOK_MEM_WRITE, sqrt, begin=0x040002b8, end=0x040002b8)
        cpu.hook_add(UC_HOOK_CODE, draw, begin=addr + compare, end=addr + compare)
        cpu.hook_add(UC_HOOK_MEM_WRITE, update, begin=self.state, end=self.state)
        if self.hg:
            # HGSS weight helper loads archive 74, member 1. Provide the
            # species lookup from that same archive without starting NitroFS.
            weights = archive(rom, header, "a/0/7/4")[1]
            signature = bytes.fromhex("18 b5 81 b0 04 1c 01 21 4a 20 00 22 03 23 00 91")
            weight = addr + data.index(signature, compare, compare + 160)

            def get_weight(uc, *_):
                value, = unpack_from("<I", weights, 4 * uc.reg_read(UC_ARM_REG_R0))
                uc.reg_write(UC_ARM_REG_R0, value)
                uc.reg_write(UC_ARM_REG_PC, uc.reg_read(UC_ARM_REG_LR))

            cpu.hook_add(UC_HOOK_CODE, get_weight, begin=weight, end=weight)

    def put(self, pos, value):
        self.cpu.mem_write(pos, pack("<I", value))

    def throw(self, m, ball, initial, terrain, hour_group, lead, fishing, pair):
        cpu = self.cpu
        self.states.clear()
        self.rolls.clear()
        self.put(self.state, initial)
        scene = BS + (0x23fc if self.dp else 0x2400)
        self.put(scene, terrain)
        self.put(scene + 0x10, hour_group)
        if ball == "Repeat":
            dex = 0x023a0000  # scratch Pokedex, seen and optionally caught
            self.put(BS + 0x60, dex)
            self.put(dex, 0xbeefcafe)
            word, bit = divmod(m.species - 1, 32)
            self.put(dex + 4 + 4 * word, (1 << bit) if m.caught else 0)
            self.put(dex + 68 + 4 * word, 1 << bit)
        if self.hg:
            self.put(BS + 0x2478, 8 if fishing else 0)
            self.put(MON - 0xc0, m.species)
            self.put(MON - 0xc0 + 0x34, lead)
            self.put(MON - 0xc0 + 0x7e, int(pair))
        self.put(CTX + 0x6c, 1)
        self.put(CTX + 0x128, BALLS[ball])
        self.put(CTX + 0x150, m.turns)
        self.put(CTX + 0x311c, m.stage)
        self.put(MON, m.species)
        cpu.mem_write(MON + 0x24, bytes((m.type1, m.type2)))
        self.put(MON + 0x34, m.level)
        self.put(MON + 0x4c, m.hp)
        self.put(MON + 0x50, m.maxhp)
        self.put(MON + 0x6c, (0, 0x40, 1)[m.status])
        cpu.reg_write(UC_ARM_REG_SP, END - 16)
        cpu.reg_write(UC_ARM_REG_LR, END | 1)
        cpu.reg_write(UC_ARM_REG_R0, BS)
        cpu.reg_write(UC_ARM_REG_R1, CTX)
        cpu.emu_start(self.start | 1, END, count=100000)
        assert cpu.reg_read(UC_ARM_REG_PC) == END
        assert len(self.states) == len(self.rolls)
        assert cpu.mem_read(self.state, 4) == pack("<I", self.states[-1] if self.states else initial)
        return cpu.reg_read(UC_ARM_REG_R0)


def future_hits(game, lua, rng):
    # Fixed synthetic skip to exercise the bit order and the turn-dependent
    # multipliers. Additional draws here do not represent a player action.
    m = lua.table_from(dict(gen=4, dp=game.dp, hg=game.hg, hi=3, baseSkip=4, species=7, level=10,
                            type1=11, type2=11, hp=32, maxhp=32, turns=0, status=0, stage=6))
    rows, _, skip = rng.predict(m, 0, 0)
    steps = list(range(1, 65)) + [1021, 1022, 1023, 1024]
    seeds = [m.hi]
    for _ in range(skip + 1024):
        seeds.append(rng.step4(seeds[-1]))
    for index, first in ((4, 6), (5, 31)):
        row = rows[index]
        m.turns = 0
        assert not row.hit and rng.nextAdvance(m, row, skip) == first
        bits = rng.hitMap(m, index, 0, skip)
        assert len(bits) == 4 * 256
        for turn in range(4):
            m.turns = turn
            hits = []
            for step in steps:
                result = game.throw(m, row.name, seeds[skip + step], 0, 0, 10, False, False)
                digit, bit = divmod(step - 1, 4)
                predicted = int(bits[256 * turn + digit], 16) & (1 << bit)
                assert bool(predicted) == (result == 4), (row.name, turn, step)
                if result == 4:
                    hits.append(step)
            if turn == 0:
                assert hits[0] == first
    return 2 * 4 * len(steps)


def replay(game, lua, rng):
    for species in range(1, 494):
        assert game.profiles[species][8] == rng.rates[species], species
    if game.dp:
        assert rng.predict(lua.table_from(dict(gen=4, dp=True)), 0, 0)[0] is None
    count = 0

    def check(seed, ball="Poke", expected=None, species=69, level=10, hp=32, total=32,
              status=0, turns=0, skip=0, terrain=0, hour_group=0, stage=6, extra=0,
              caught=False, lead=10, fishing=False, pair=False):
        nonlocal count
        types = game.profiles[species][6:8]
        m = lua.table_from(dict(gen=4, dp=game.dp, hg=game.hg, hi=seed, species=species,
                                type1=types[0], type2=types[1], level=level, hp=hp, maxhp=total,
                                status=status, turns=turns, safari=ball == "Safari", stage=stage, caught=caught))
        if game.dp or skip != 4:
            m.baseSkip = skip
        rows, rolls, used = rng.predict(m, extra, 0)
        assert used == skip + extra
        row, = [r for r in rows.values() if r.name == ball]
        initial = seed
        for _ in range(used):
            initial = rng.step4(initial)
        result = game.throw(m, ball, initial, terrain, hour_group, lead, fishing, pair)
        where = (ball, species, hex(initial), result, game.rolls)
        assert row.calls == len(game.states), (where, row.calls)
        assert row.hit == (result == 4) and not row.critical, where
        if not row.hit:
            assert result == row.shakes, where
        if expected is not None:
            assert (row.threshold, rng.resultText(row)) == expected, where

        # The Master Ball override comes *after* the checks. Its visible
        # AUTO is not evidence that the RNG was untouched.
        threshold = 16643 if ball == "Master" else row.threshold
        calls = 0 if threshold == 65536 else 4
        for i in range(calls):
            if rolls[used + 1 + i] >= threshold:
                calls = i + 1
                break
        assert game.rolls == [(rolls[used + i + 1], threshold) for i in range(calls)], where
        for state in game.states:
            initial = rng.step4(initial)
            assert state == initial, where
        count += 1
        return len(game.states)

    # Explicit X0..X3, HIT and both sides of the strict comparison.
    for i, seed in enumerate((3, 0, 1, 6, 2)):
        expected = "X" + str(i) if i < 4 else "HIT"
        assert check(seed, expected=(49931, expected)) == min(i + 1, 4)
    for seed, first in ((0x2b2761a1, 49930), (0x168c61a1, 49931), (0x01f161a1, 49932)):
        calls = check(seed)
        assert game.rolls[0][0] == first and (calls == 1) == (first >= 49931)
    for calls, seed in enumerate((1, 0, 12, 133), 1):
        assert check(seed, "Master", (65536, "AUTO")) == calls
    assert check(1, "Master", (65536, "AUTO"), species=10, hp=1, status=2) == 1
    assert check(1, "Quick", (65536, "AUTO")) == 0
    assert check(1, "Quick", (49931, "X2"), turns=1) == 3

    # G4G5_Capture_RNG tests: measured Use-screen skips for DP and
    # command-menu snapshots for Pt/HGSS. These are not universal skips.
    if game.dp:
        check(0xb06fc34f, "Ultra", (58253, "HIT"), 434, 24, 65, 65, skip=81)
        check(0x5dbad967, "Poke", (49931, "X0"), 396, 4, 17, 17, skip=95)
        check(0x5dbad967, "Poke", (49931, "HIT"), 396, 4, 17, 17, skip=95, extra=1)
    elif game.hg:
        check(0x2ac413be, "Poke", (16643, "X0"), 244, 40, 145, 145, skip=4)
        check(0xacb63175, "Poke", (16643, "X0"), 383, 50, 165, 165, skip=4)
        for ball, threshold, outcome in (("Poke", 49931, "X0"), ("Great", 55187, "HIT"),
                                         ("Ultra", 61680, "HIT"), ("Quick", 65536, "AUTO")):
            check(0xafe9da84, ball, (threshold, outcome), skip=4)
    else:
        check(0x304d86b4, "DiveLand", (23301, "X0"), 487, 47, 26, 201, 2, 47, 4)

    for stage in range(13):
        check(1, "Safari", species=7, stage=stage)
    for turns in (0, 1, 12, 29, 30, 31):
        check(1, "Timer", species=25, turns=turns)
    for level in (1, 29, 30, 31, 40):
        check(1, "Nest", species=25, level=level)
    for ball in ("Net", "Great", "Ultra", "Luxury", "Premier", "Heal"):
        for species in (7, 10, 25):
            check(1, ball, species=species)
    check(1, "DiveWater", species=7, terrain=7)
    check(1, "DiveLand", species=7)
    check(1, "DuskDay", species=7)
    check(1, "DuskNight", species=7, terrain=5)
    check(1, "DuskNight", species=7, hour_group=3)
    for caught in (True, False):
        check(1, "Repeat", species=7, caught=caught)
    if game.hg:
        # Levels use strict comparisons after integer division. Test the
        # boundaries and a high catch rate where the 255 cap matters.
        for level, ball in ((10, "Level"), (11, "LevelHigher"), (21, "LevelHigher"),
                            (22, "LevelDouble"), (43, "LevelDouble"), (44, "LevelQuad")):
            for species in (25, 147):
                check(1, ball, species=species, lead=level)
        check(1, "Lure", species=25)
        check(1, "LureFishing", species=25, fishing=True)
        check(1, "Love", species=25)
        check(1, "LovePair", species=25, pair=True)
        check(1, "Friend", (32767, "X1"), species=7)
        for species in (25, 100, 129, 244):
            check(1, "Fast100" if game.profiles[species][3] >= 100 else "Fast", species=species)
        check(1, "Moon", species=25)
        for species in (29, 30, 31, 32, 33, 34, 173, 35, 36, 174, 39, 40, 300, 301):
            check(1, "MoonStone", species=species)
    for species in range(1, 494):
        check(species * 0x12345, species=species, status=species % 3, hp=species % 32 + 1)
        if game.hg:
            check(species * 0x12345, "Heavy", species=species)
    return count + future_hits(game, lua, rng)


def main(inputs):
    lua = LuaRuntime(unpack_returned_tuples=True)
    rng = lua.execute((Path(__file__).resolve().parents[1] / "scripts/capture/capture.lua").read_text("utf8"))
    total = games = 0
    for root in map(Path, inputs or ["roms"]):
        for path in sorted(root.rglob("*.nds")) if root.is_dir() else [root]:
            if path.suffix.lower() != ".nds":
                continue
            with path.open("rb") as rom:
                header = rom.read(0x58)
                if header[12:15] not in OVERLAY:
                    continue
                game = Capture(rom, header)
            count = replay(game, lua, rng)
            print(f"{header[12:16].decode()} rev {header[30]} {game.start:08X}: {count} throws")
            games += 1
            total += count
    if not games:
        raise SystemExit("No supported Gen IV .nds files")
    print(f"{games} ROMs, {total} throws; X0/X1/X2/X3/HIT = 1/2/3/4/4 draws, "
          "guaranteed value = 0, Master override = 1-4 in fixtures")


if __name__ == "__main__":
    main(sys.argv[1:])
