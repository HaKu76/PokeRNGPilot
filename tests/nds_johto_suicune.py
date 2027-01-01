"""Private Japanese SoulSilver Burned Tower rematch fixture.

python -B tests/nds_johto_suicune.py stairs
python -B tests/nds_johto_suicune.py visit
python -B tests/nds_johto_suicune.py front

Only visit starts the muted lab runner. The game must recreate the NPC on
re-entry before front can position the player. No combat results are injected.
"""
import argparse
import binascii
import hashlib
from pathlib import Path
import re
import struct
import sys
import tempfile


ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "work/nds-suicune"
SOURCE = ROOT / "build/johto-next/burnface/IPGJ-0.sav"
EXPECTED = "b3628a994e0213cd029801bb5c6c422998fb0524181d21c3b05b3b793b178021"
HAKU = bytes.fromhex("b300ac00b600c000ffff")
HIDDEN = (0x1c7, 0x1c8, 0x1c9, 0x1ca, 0x1cb, 0x1cc, 0x1de, 0x1df, 0x1e0,
          0x2a1, 0x2a2, 0x2b2)


def check(condition, message):
    if not condition:
        raise ValueError(message)


def block(raw, base):
    s = memoryview(raw)[base:base+0xf628]
    check(len(raw) == 0x80000 and s[0x64:0x6e] == HAKU and
          struct.unpack_from("<I", s, 0x74)[0] == 1005140965 and
          struct.unpack_from("<H", s, 0xf626)[0] == binascii.crc_hqx(s[:0xf618], 65535),
          "Unexpected HAKU trainer or general block checksum")
    return s


def refresh(s):
    struct.pack_into("<H", s, 0xf626, binascii.crc_hqx(s[:0xf618], 65535))


def stairs():
    raw = bytearray(SOURCE.read_bytes())
    check(hashlib.sha256(raw).hexdigest() == EXPECTED, "Unexpected Burned Tower release fixture")
    original = block(raw, 0)
    check(struct.unpack_from("<Iiiii", original, 0x1234) == (217, -1, 23, 17, 1),
          "Missing native stair position")
    for base in (0, 0x40000):
        s = block(raw, base)
        # Use the earlier slot's native location, player and follower at the ladder.
        s[0x1234:0x1248] = original[0x1234:0x1248]
        s[0x2348:0x23e8] = original[0x2348:0x23e8]
        # D18R0102_000 completed. R25 sets VAR_SCENE_ROUTE_25 = 3.
        # T10R0701 _0227 clears 0x30e only when Suicune was not caught.
        for var, value in ((0xa1, 1), (0x76, 1), (0x79, 2), (0x89, 3)):
            struct.pack_into("<H", s, 0xde4+2*var, value)
        for flag in HIDDEN:
            s[0x10c4 + flag//8] |= 1 << (flag % 8)
        for flag in (0xa4, 0x175, 0x30e):
            s[0x10c4 + flag//8] &= ~(1 << (flag % 8))
        refresh(s)
        block(raw, base)
    return bytes(raw)


def publish(path, data):
    check(path.resolve() == path and path.parent == OUT, "Unexpected output location")
    if not path.exists():
        with path.open("xb") as f:
            f.write(data)
    check(path.stat().st_nlink == 1 and path.read_bytes() == data, "Conflicting copy left untouched")
    print(path, hashlib.sha256(data).hexdigest())


def visit(folder, up, down):
    from nds_lab_storage import LAB, stage_rom
    sys.path.insert(0, str(ROOT / "build/johto-next"))
    from burnread import Hidden, skip, sample, close

    check(not folder.exists(), "Use a fresh --run name")
    check(all(re.fullmatch(r"[udlr][0-9]{1,2}(?: (?:[udlr]|\+)[0-9]{1,3})*", seq)
              for seq in (up, down)), "Only movement and wait commands are allowed")
    folder.mkdir()
    with tempfile.TemporaryDirectory(prefix="suicune-", dir=LAB) as tmp:
        rom = Path(tmp) / "IPGJ-0.nds"
        stage_rom(ROOT / "roms/POKEMON_SS_IPGJ01_00.nds", rom)
        game = Hidden(folder, rom, stairs(), True)
        try:
            skip(game)
            for name, key, expected in (("start", "", 217), ("up", up, 7), ("back", down, 217)):
                game.do(f"{key} +250 #{name}")
                state = sample(game, name)
                check(state["Map"] == expected, f"Check stair movement in {name}.png")
            game.do("x +50 d +18 r +18 u +18 a +165 #report a +150 a +770 .9 +220 .9 #saved")
        finally:
            close(game)
    rematch((folder / "IPGJ-0.sav").read_bytes())


def rematch(raw):
    data = bytearray(raw)
    s = block(data, 0)
    check(block(data, 0x40000) == block(stairs(), 0x40000) and
          struct.unpack_from("<I", s, 0xf618)[0] == 8 and
          struct.unpack_from("<I", s, 0x1234)[0] == 217 and
          struct.unpack_from("<H", s, 0xde4+2*0x89)[0] == 3, "Expected one new B1F save")
    for flag in HIDDEN + (0xa4, 0x175, 0x30e):
        check(bool(s[0x10c4 + flag//8] & 1 << (flag % 8)) == (flag in HIDDEN),
              f"Unexpected event flag {flag:#x}")
    actors = [a for a in range(0x2348, 0x3348, 80)
              if s[a] and struct.unpack_from("<5H", s, a+16) == (217, 0x40f, 0, 0x30e, 2)]
    check(len(actors) == 1, "Expected the game's rematch actor on B1F")
    x, height, z, y = struct.unpack_from("<hhhi", s, actors[0]+38)
    check((x, z) == (14, 6) and s[0x2350] == 255, "Unexpected Suicune or player")
    struct.pack_into("<Iiiii", s, 0x1234, 217, -1, x, z+1, 0)
    struct.pack_into("<hhhi", s, 0x236e, x, height, z+1, y)
    s[0x2355:0x2357] = bytes(2)
    refresh(s)
    block(data, 0)
    return bytes(data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("step", choices=("stairs", "visit", "front"))
    parser.add_argument("--run", default="visit")
    parser.add_argument("--up", default="u54")
    parser.add_argument("--down", default="d40")
    args = parser.parse_args()
    folder = OUT / args.run
    check(args.run.isalnum() and folder.resolve() == folder, "Expected a private lab folder")
    OUT.mkdir(exist_ok=True)
    if args.step == "stairs":
        publish(OUT / "stairs.sav", stairs())
    elif args.step == "visit":
        visit(folder, args.up, args.down)
    else:
        saved = folder / "IPGJ-0.sav"
        check(saved.resolve() == saved and saved.stat().st_nlink == 1, "Expected an isolated save")
        publish(OUT / "front.sav", rematch(saved.read_bytes()))
