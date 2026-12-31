"""Isolated B2/W2 starter trials using the HAKU save on the Aspertia overlook.

python -B tests/nds_bw2_route.py --save <battery copy> IRDJ
Stage only, until verified. The per-run evidence stays under build/nds-lab.
"""
import argparse
import ctypes as ct
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from nds_bw_route import Game, ROOT, DIST, load, match, require, stage
from nds_bw_checkpoint import rollback
from nds_acceptance import U, verify_scene

FIXTURES = Path(__file__).with_name("nds_bw2")
LAB = ROOT / "build/nds-lab"
BATTERY = "826074ffb81c6d8abc2bfb1cf30ce3d407edd73c212118cdc27de5f07abb50f9"
CODES = ["IR"+v+lang for v in "ED" for lang in "JODFIS"]


def rom_for(code, rev):
    for path in (ROOT / "roms").rglob("*.nds"):
        with path.open("rb") as stream:
            head = stream.read(32)
        if len(head) == 32 and head[12:16] == code.encode() and head[30] == rev:
            return path
    raise FileNotFoundError(code)


def starter_query(dll, version, index, before):
    trainer = before["trainer"]
    require(trainer == 6633 + 34444 * 65536 and before["party"] == "-", "Wrong fixture")
    seed = int(before["initial"], 16)
    q = (U * 47)()
    q[0], q[3], q[4], q[42], q[7] = version, index, seed & 0xffffffff, seed >> 32, trainer
    q[6] = q[41] = 1
    q[20:26] = [31] * 6
    result = (U * 11)()
    require(dll.dsGenerate(q, 47, result, 1) == 1, "Initial PID frame unavailable")
    relative = before["frame"] - result[0]
    require(relative >= 0, "Precedes calculated initial frame")
    q[5] = relative
    return q


def observe(dll, version, index, before, after, image):
    q = starter_query(dll, version, index, before)
    trainer = before["trainer"]
    require(after["trainer"] == trainer and after["initial"] == before["initial"], "Session changed")
    mon = list(map(int, after["party"].split()))
    species = 495 + index * 3
    require(len(mon) >= 30 and mon[0] == species and mon[2] == 5 and mon[29] == trainer, "Wrong starter")
    result = (U * 11)()
    hits = []
    for iv in range(32):
        q[40] = iv
        if dll.dsGenerate(q, 47, result, 1) != 1 or result[1] != mon[1]:
            continue
        if all(((result[5] >> (5*i)) & 31) == ((mon[3] >> (5*j)) & 31)
               for i, j in enumerate((0, 1, 2, 4, 5, 3))):
            hits.append(iv)
    require(len(hits) == 1, f"Unexpected IV frame hits {hits} at {before['frame']}")
    entry = dict(button="A", offset=0, initial_seed=before["initial"], seed_at_input=before["seed"],
                 tid=trainer & 65535, sid=trainer >> 16, level=5, party_ivs=mon[3], pid=f"{mon[1]:08X}",
                 pid_advances=q[5], iv_frame=hits[0], memory_link=0, shiny_charm=0,
                 screenshot_sha256=hashlib.sha256(image.read_bytes()).hexdigest())
    verify_scene(dll, version, (0, 0, 0, index, species, 5, 0, 0), entry, image)
    return entry


def start_pilot(directory, game, index, before, dll):
    relative = starter_query(dll, 7 if game.code[2]=="E" else 8, index, before)[5]
    (directory/"confirmed").unlink(missing_ok=True)
    return subprocess.Popen([LAB/"RouteBW2.exe", directory.name, str(game.process.pid), str(index), str(relative), "--starter5"],
                            cwd=ROOT, env={**os.environ, "PATH": str(DIST)+os.pathsep+os.environ["PATH"]},
                            creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS)


def trial(dll, directory, code, index, output, rev, pilot, jit):
    runner = None
    game = Game(directory, code, 50 + index)
    checkpoints = {}
    def capture(label):
        screen = game.shot()
        last = max(directory.glob("shot-*.png"), key=lambda p: p.stat().st_mtime_ns)
        shutil.copyfile(last, output / (label + ".png"))
        return screen
    try:
        game.connect()
        overlook, balls, focus, receipt = [load(FIXTURES / f"{k}.png") for k in ("overlook","balls","focus","receipt")]
        for _ in range(140):
            screen = game.shot()
            if match(screen, overlook, (53, 125, 203, 186), 36):
                break
            game.press()
        else:
            raise RuntimeError("Overlook not reached")
        capture("overlook")
        checkpoints["field"] = game.snapshot()
        for n in range(450):
            screen = game.shot()
            if match(screen, balls, (0, 202, 256, 226), 38):
                break
            # Bianca can stop with the case still closed. The upper screen is
            # black here, well before any of the three balls can be selected.
            closed = (screen.getpixel((125, 120))[:3] == (0, 0, 0)
                      and screen.getpixel((126, 244))[0] > 160)
            if closed or match(screen, overlook, (10, 215, 249, 374), 16):
                game.press()
        else:
            raise RuntimeError("Starter screen not reached")
        time.sleep(.4)
        screen = capture("selection")
        for _ in range(10):
            if not match(screen, balls, (0, 0, 256, 132), 40):
                break
            game.press()
            time.sleep(.65)
            screen = game.shot()
        game.wait(lambda frame: match(frame, focus, (72, 12, 168, 128), 45), 65)
        screen = capture("middle")
        require(match(screen, focus, (72, 12, 168, 128), 45), "Middle starter not focused")
        if index != 1:
            game.press(65 if index == 0 else 68)
            time.sleep(.8)
        game.press()
        def confirmation(frame):
            # Test the fills, avoiding the animated glow and localized labels.
            return all(frame.getpixel((x, 292))[0] < 30 and frame.getpixel((x, 292))[2] > 115
                       and frame.getpixel((x, 316))[2] < 101 for x in (228, 232, 236))
        game.wait(confirmation, 110)
        time.sleep(.17)
        screen = capture("yes")
        require(confirmation(screen), "No confirmation prompt")
        checkpoints["before"] = game.snapshot()
        if pilot:
            rollback(game, confirmation, checkpoints)
            runner = start_pilot(directory, game, index, checkpoints["before"], dll)
            for _ in range(240):
                require(runner.poll() is None, "Pilot failed before A")
                if (directory/"confirmed").exists():
                    break
                time.sleep(.05)
            else:
                raise TimeoutError("Timed out waiting for Pilot confirmation")
        else:
            game.press()
        def received(frame):
            return (match(frame, receipt, (51, 128, 203, 184), 36)
                    and frame.getpixel((3, 4))[0] > 135 and frame.getpixel((10, 36))[0] < 125)
        game.wait(received, 420)
        checkpoints["receipt"] = game.snapshot()
        require(checkpoints["receipt"] == checkpoints["before"], "Unexpected change at receipt")
        for _ in range(12):
            if not received(game.shot()):
                break
            game.press()
            time.sleep(.23)
        if runner:
            require(runner.wait(timeout=32)==0, "Pilot verification failed")
        checkpoints["after"] = game.snapshot()
        name = f"static-{rev}-0-{index}-{495+index*3}"
        result = observe(dll, 7 if code[2]=="E" else 8, index, checkpoints["before"], checkpoints["after"], output/"yes.png")
        result.update(jit=jit, overlook_frame=checkpoints["field"]["frame"],
                      confirm_frame=checkpoints["before"]["frame"], party_frame=checkpoints["after"]["frame"])
        require(result["party_frame"] == result["confirm_frame"] + 2, "Unexpected party frame")
        if runner:
            result["rollback"] = "slot8"
        if not runner:
            game.press(80)
        print(code, index, result["pid"], "PID", checkpoints["before"]["frame"], "IV", result["iv_frame"], flush=True)
        return code+"/"+name, result
    except Exception as exc:
        if game.window and game.owns(game.window):
            try:
                capture("failure")
            except Exception as screenshot_error:
                print("Could not capture failure:", screenshot_error, flush=True)
        (output/"error.txt").write_text(str(exc), encoding="utf8")
        raise
    finally:
        game.close()
        if runner:
            if runner.poll() is None:
                runner.terminate()
                runner.wait(timeout=5)
            logs = list((directory/"test-profile").glob("*.log"))
            if logs:
                log = max(logs, key=lambda p:p.stat().st_mtime_ns)
                shutil.copyfile(log, output/"pilot.log")
                print(log.read_text("utf-8-sig")[-480:], flush=True)
        (output / "checkpoints.json").write_text(json.dumps(checkpoints, indent=2), encoding="utf8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--save", required=True, type=Path)
    parser.add_argument("--slot", type=int, choices=[0,1,2], action="append")
    parser.add_argument("--resume", action="store_true", help="Skip verified trials in the lab directory.")
    parser.add_argument("--pilot", action="store_true", help="Use tests/nds-static-route.ps1 -BuildOnly -RunnerName RouteBW2 first.")
    parser.add_argument("--jit", action="store_true", help="Enable JIT. This may change the initial Seed.")
    parser.add_argument("codes", choices=CODES, nargs="+")
    args = parser.parse_args()
    battery = args.save.read_bytes()
    require(hashlib.sha256(battery).hexdigest()==BATTERY, "Wrong HAKU save")
    for base in (0, 0x26000):
        require(battery[base+0x19404:base+0x1940e] == "ＨＡＫＵ".encode("utf-16-le") + bytes((255, 255)),
                "Expected HAKU in both trainer blocks")
    dll = ct.CDLL(str(DIST / "pilot_pf3.dll"))
    LAB.mkdir(parents=True, exist_ok=True)
    for code in args.codes:
        rev = int(code.endswith("J"))
        output = LAB / (code+("-pilot5" if args.pilot else "-overlook"))
        output.mkdir(exist_ok=True)
        results = output / "scenes.json"
        verified = json.loads(results.read_text("utf8")) if results.exists() else {}
        with tempfile.TemporaryDirectory(prefix="bw2-", dir=LAB) as tmp:
            directory = Path(tmp)
            stage(directory, rom_for(code, rev), battery, code, jit=args.jit)
            for i in args.slot or range(3):
                target = output / str(i)
                target.mkdir(exist_ok=True)
                old = verified.get(f"{code}/static-{rev}-0-{i}-{495+3*i}")
                if (args.resume and old and old.get("jit")==args.jit and (target / "yes.png").exists()
                        and hashlib.sha256((target / "yes.png").read_bytes()).hexdigest()==old["screenshot_sha256"]
                        and (not args.pilot or (old.get("rollback")=="slot8" and (target/"pilot.log").is_file()
                             and "Passed. Paused at tick " in (target/"pilot.log").read_text("utf-8-sig")))):
                    verify_scene(dll, 7 if code[2]=="E" else 8, (0,0,0,i,495+3*i,5,0,0), old, target / "yes.png")
                    continue
                key, record = trial(dll, directory, code, i, target, rev, args.pilot, args.jit)
                require((directory / f"{code}.sav").read_bytes()==battery, "Save changed")
                verified[key] = record
                results.write_text(json.dumps(verified,indent=2), encoding="utf8")

if __name__ == "__main__":
    main()
