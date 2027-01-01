"""Isolated B2/W2 entry and placement checks. No battle input.

python -B tests/nds_bw2_sword_entry.py IREJ --slot 18
python -B tests/nds_bw2_sword_entry.py IREJ --slot 18 --save
python -B tests/nds_bw2_sword_entry.py IREJ --slot 19 --positioned

Default: inspect the native warp without saving. --save uses the in-game menu
on the private copy. --positioned checks the tile below the target, facing up.
"""
import argparse
import hashlib
import json
from pathlib import Path
import tempfile
import time

from nds_bw_route import Game, LAB, ROOT, load, match, require, stage
from nds_bw2_route import CODES, rom_for
from nds_bw2_birds import SOURCES
from nds_bw2_museum import SAVES
from nds_bw2_swords import boot_date, check_rom, gate, positioned, route


KEYS = dict(A=74, B=75, U=87, D=83, L=65, R=68, X=85)
EXIT = {638: "D", 639: "R", 640: "L"}


def room_path(code, slot):
    route(code, slot)
    return LAB / "swords" / code / str(slot) / "room.sav"


def field_battery(code, slot):
    """Use the same native actor cache for both levels, like the field trials."""
    for source in dict.fromkeys((code, code[:3] + "J")):
        for first in dict.fromkeys((slot, slot & ~1)):
            path = room_path(source, first)
            if path.is_file():
                return positioned(code, path.read_bytes(), slot)
    raise FileNotFoundError(f"Run --save first for {code} Slot {slot & ~1}")


def player(snapshot, code):
    require(snapshot["trainer"] == SOURCES[code[:3]][1] and snapshot["party"] == "-",
            "Wrong trainer or unexpected battle")
    # snapshot.ps1 can also see a vacant actor with all coordinates 65535.
    entries = [list(map(int, row.split())) for row in snapshot["actor"]]
    actors = [p[5:] for p in entries if p[1:3] == [255, 0] and p[5] in range(4)]
    require(len(actors) == 1, f"Ambiguous player coordinates: {entries}")
    return tuple(actors[0])  # facing, X, Z, Y


def enter_game(game, output):
    guides = ROOT / "assets/guides" / game.code
    communication = load(guides / "communication.png")
    for _ in range(95):
        screen = game.shot()
        if not match(screen, communication, (9, 147, 250, 151), 15):
            game.press()
        elif match(screen, communication, (248, 103, 252, 136), 15):
            break
        time.sleep(.15)
    else:
        raise RuntimeError("Communication prompt not recognized")
    for name, key in (("communication", "B"), ("cgear", "A")):
        time.sleep(.55 if key == "B" else 1)
        screen = game.shot()
        screen.save(output / (name + ".png"))
        require(match(screen, load(guides / (name + ".png")), (10, 153, 242, 185), 15),
                f"Unexpected {name} prompt")
        game.press(KEYS[key])
    time.sleep(4)


def observe(game, output, label, trace, expected):
    """Record both the image and the live map before issuing another key."""
    for _ in range(16):
        screen = game.shot()
        if screen.crop((48, 28, 190, 134)).convert("L").getextrema()[1] > 60:
            snapshot = game.snapshot(7)
            if snapshot["map"] == expected and snapshot["actor"]:
                break
        time.sleep(.35)
    else:
        snapshot = game.snapshot(7)
    screen.save(output / (label + ".png"))
    trace[label] = snapshot
    print(game.code, label, snapshot, flush=True)
    require(snapshot["map"] == expected, f"Expected map {expected}, got {snapshot['map']}")
    return player(snapshot, game.code)


def enter_route(game, output, trace, target):
    source, sx, sy = target.entrance[:3]
    area, rx, ry, width, height = target.road
    key = EXIT[target.dex]
    # A directional tap may first turn, then step onto the exit mat. The
    # doorway itself can require one more outward input (Route 13 house).
    ex, ey, w, h = target.entrance[4:]
    for n in range(3):
        direction, x, z, y = observe(game, output, f"gate-{n}", trace, source)
        require((x, y) == (sx, sy) or n > 0 and ex <= x < ex+w and ey <= y < ey+h,
                "Moved off the gate tile")
        game.press(KEYS[key])
        time.sleep(2)
        # A tap may only turn the player. Never tap again on the new map.
        if game.snapshot(7)["map"] != source:
            break
    time.sleep(2)
    direction, x, z, y = observe(game, output, "road", trace, area)
    require(rx - 1 <= x <= rx + width and ry - 1 <= y <= ry + height,
            f"Unexpected arrival tile on map {area}: {(x, z, y)}")


def inspect_position(game, output, trace, target):
    area = target.road[0]
    x, z, y = target.actor[3:]
    expected = (x, z, y + 1)
    facing, *tile = observe(game, output, "positioned", trace, area)
    require(tuple(tile) == expected, f"Expected player at {expected}, got {tile}")
    if facing:
        game.press(KEYS["U"])
        time.sleep(1)
    require(observe(game, output, "facing", trace, area) == (0, *expected),
            "Player moved instead of facing the target")


def save_room(game, output, trace, slot, original, room):
    for i, key in enumerate("XDDDAAA"):
        game.press(KEYS[key])
        time.sleep(1.5)
        game.shot().save(output / f"menu-{i}-{key}.png")
    time.sleep(9)
    observe(game, output, "saved", trace, route(game.code, slot).road[0])
    raw = (game.directory / (game.code + ".sav")).read_bytes()
    require(raw != original, "The game did not save")
    positioned(game.code, raw, slot)  # both CRC tables, map, actor, HAKU and flags
    for base in (0, 0x26000):
        require(raw[base+0x18e04] == original[base+0x18e04], "Party size changed")
    trace["battery_sha256"] = hashlib.sha256(raw).hexdigest()
    with room.open("xb") as stream:
        stream.write(raw)
    print("Saved", room, trace["battery_sha256"], flush=True)


def trial(code, slot=18, *, save=False, inspect=False):
    require(not (save and inspect), "Choose either --save or --positioned")
    target = route(code, slot)
    room = room_path(code, slot)
    require(not save or not room.exists(), f"Refusing to overwrite {room}")
    check_rom(code)
    if inspect:
        data = field_battery(code, slot)
    else:
        source = ROOT / "dist/saves/NDS" / SAVES[code[:3]][0]
        data = gate(code, source.read_bytes(), slot)
    mode = "positioned" if inspect else "save" if save else "entry"
    room.parent.mkdir(parents=True, exist_ok=True)
    output = Path(tempfile.mkdtemp(prefix=mode + "-", dir=room.parent))
    print("Diagnostics", output, flush=True)
    trace = dict(code=code, slot=slot, dex=target.dex, mode=mode)
    # snapshot.ps1 requires both the bw2-road- prefix and the position marker.
    with tempfile.TemporaryDirectory(prefix="bw2-road-sword-", dir=LAB) as td:
        directory = Path(td)
        stage(directory, rom_for(code, int(code.endswith("J"))), data, code, jit=True)
        (directory / "position-probe").touch()
        config = directory / "melonDS.toml"
        config.write_text(config.read_text("utf8").replace("A = 74", "X = 85\nA = 74"), encoding="utf8")
        game = Game(directory, code, 58, day=boot_date(code, slot))
        try:
            game.connect()
            enter_game(game, output)
            if inspect:
                inspect_position(game, output, trace, target)
            else:
                enter_route(game, output, trace, target)
            if save:
                save_room(game, output, trace, slot, data, room)
            else:
                require((directory / (code + ".sav")).read_bytes() == data, "Unexpected battery write")
        except Exception as exc:
            trace["error"] = str(exc)
            if game.window and game.process.poll() is None:
                try:
                    game.shot().save(output / "failure.png")
                    trace["failure"] = game.snapshot(7)
                except Exception as diagnostic:
                    trace["diagnostic_error"] = str(diagnostic)
            raise
        finally:
            game.close()
            (output / "trace.json").write_text(json.dumps(trace, indent=2), encoding="utf8")
    return output


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("code", choices=CODES)
    parser.add_argument("--slot", type=int, choices=range(18, 24), default=18)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--save", action="store_true", help="Save in game after validating the native warp")
    mode.add_argument("--positioned", action="store_true", help="Inspect a previously saved field")
    args = parser.parse_args()
    trial(args.code, args.slot, save=args.save, inspect=args.positioned)
