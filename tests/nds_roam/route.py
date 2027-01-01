"""Live-only BW Rev 0 Route 7 check. Use python -B tests/nds_roam/route.py --code IRBJ.

The caller may supply --handoff door|final and optionally --running and --driver EXE.
The hidden driver receives pid hwnd code isolated-directory phase. Without a driver,
the controller prints a ready JSON object and waits for the directory's done file.
"""
import argparse
import ctypes as ct
from datetime import datetime
import json
import mmap
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from nds_bw_route import ROOT, Game, find_rom, load, match, own_test_process, require, stage
from nds_roam.evidence import DEX, SAVE, battery, match_record, party_word, replay

LAB = ROOT / "build/nds-lab/black-roam"
GUIDES = ROOT / "assets/guides"
HIDDEN = subprocess.CREATE_NO_WINDOW | (subprocess.NORMAL_PRIORITY_CLASS if
    os.getenv('PRP_LAB_SERIAL')=='1' else subprocess.BELOW_NORMAL_PRIORITY_CLASS)
DEFAULT_MAC = "0009bf112233"


def clock_value(value):
    if re.fullmatch(r"20[0-9]{2}-[0-9]{2}-[0-9]{2}[T ][0-9]{2}:[0-9]{2}:[0-9]{2}", value):
        try:
            return datetime.fromisoformat(value).isoformat(timespec="seconds")
        except ValueError:
            pass
    raise argparse.ArgumentTypeError("Expected a DS clock in 2000-2099, e.g. 2000-01-01T00:00:18")


def mac_value(value):
    value = value.strip().replace(":", "").replace("-", "").lower()
    if not re.fullmatch(r"[0-9a-f]{12}", value) or not int(value, 16) or int(value[:2], 16) & 1:
        raise argparse.ArgumentTypeError("Expected a nonzero unicast MAC with 12 hexadecimal digits")
    return value


def log(name, data):
    print(name, json.dumps(data), flush=True)


class RouteGame(Game):
    def __init__(self, directory, args):
        # Only the isolated child receives these virtual DS settings.
        self.directory, self.code = directory, args.code
        fields = (ROOT / "assets/ironmon/nds.txt").read_text().splitlines()
        address = int(next(line for line in fields if line.startswith(self.code + " ")).split()[-1])
        self.env = {k: v for k, v in os.environ.items() if not k.upper().startswith("PRP_")}
        self.env.update(SDL_AUDIODRIVER="dummy", SDL_AUDIO_DRIVER="dummy", PRP_NDS_LAB="1",
                        PRP_DS_SESSION=str(directory / "test"), PRP_SHOT_PATH=str(directory / "shot"),
                        PRP_BOOT_CLOCK=getattr(args, "clock", None) or f"2026-02-01T09:59:{args.second:02}",
                        PRP_BOOT_KEYS="0", PRP_DS5="1", PRP_SEED_ADDR=str(address - 0x2000000),
                        PRP_DS_MAC=getattr(args, "mac", DEFAULT_MAC),
                        PRP_FRAME_LOG=str(directory / "frames.tsv"))
        self.hidden = subprocess.STARTUPINFO()
        self.hidden.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        self.hidden.wShowWindow = 0
        if args.planned:
            from nds_bw2_boot import plan
            routes=json.loads((ROOT/'tests/nds-routes.json').read_text('utf8'))
            dex=DEX[self.code]
            key=f'{self.code}/static-0-6-{dex-641}-{dex}'
            item=routes[key]
            if args.calibration:
                folder=LAB/args.calibration
                require(folder.resolve().parent==LAB.resolve() and folder.name.startswith('evidence-'+self.code+'-'),
                        'Expected prior evidence for this ROM')
                raw={name:json.loads((folder/(name+'.json')).read_text()) for name in ('door','caught')}
                raw['trace']=(folder/'driver.log').read_text('utf-8-sig').splitlines()
                _,calibrated=replay(ct.CDLL(str(ROOT/'dist/pilot_pf3.dll')),self.code,raw)
                require(all(calibrated[k]==item[k] for k in ('initial_seed','tid','sid','party_ivs')),
                        'Calibration differs from launch profile')
                item=calibrated
            self.planned_target=(item['target_frame'],item['pid'],item['party_ivs'])
            hardware=next(v['launch']['hardware'] for k,v in routes.items()
                          if k.startswith(self.code+'/') and 'launch' in v)
            plan(directory,self.code,6,dex-641,dex,day='2026-02-01',hardware=hardware,
                 item=dict(item,pid_advances=item['pid_advances']+item['offset']))
            super().__init__(directory,args.code,26,launcher=LAB.parent/'RouteRoamPlan.exe')
            return
        self.user = ct.windll.user32
        self.job = self.window = None
        previous = ct.windll.kernel32.SetErrorMode(0x8003)
        try:
            self.process = subprocess.Popen([directory / "melonDS.exe", directory / f"{self.code}.nds"],
                                            cwd=directory, env=self.env, startupinfo=self.hidden,
                                            creationflags=HIDDEN)
        finally:
            ct.windll.kernel32.SetErrorMode(previous)
        try:
            self.job = own_test_process(self.process)
            self.game_pid = self.process.pid
        except BaseException:
            self.close()
            raise

    def snapshot(self):
        require(self.owns(self.window) and not self.user.IsWindowVisible(self.window), "Lost test process")
        output = subprocess.check_output([
            "powershell.exe", "-NoProfile", "-File", HERE / "snapshot.ps1",
            "-GameId", str(self.game_pid), "-Code", self.code, "-RunDirectory", self.directory],
            cwd=ROOT, timeout=15, creationflags=HIDDEN)
        return json.loads(output)

    def shot(self):
        try:
            return super().shot()
        except PermissionError as error:
            # Windows can hold a just-published PNG open very briefly. Retry only
            # that capture in our temporary profile, never a keyboard action.
            path = Path(error.filename or "")
            if path.parent != self.directory or not path.match("shot-*.png"):
                raise
            for _ in range(12):
                time.sleep(.025)
                try:
                    return load(path)
                except PermissionError:
                    continue
            raise

    def pause(self):
        require(self.owns(self.window) and not self.user.IsWindowVisible(self.window), "Lost test process")
        request = self.directory / "test.pause"
        request.touch(exist_ok=False)
        with mmap.mmap(-1, 8203 * 8, tagname=f"PokeRNGPilot.NDS.{self.game_pid}", access=mmap.ACCESS_READ) as view:
            for _ in range(120):
                time.sleep(.025)
                tick = struct.unpack_from("<Q", view, 8)[0]
                if not request.exists() and tick >> 48 == 0x4454 and tick == struct.unpack_from("<Q", view, 8201*8)[0]:
                    return
        raise TimeoutError("Hidden emulator did not pause")

    def record(self, phase, output):
        pic = self.shot()
        pic.save(output / f"{phase}.png")
        state = self.snapshot()
        log(phase, state)
        (output / f"{phase}.json").write_text(json.dumps(state, indent=2))
        return state

    def boot(self, output):
        # Only the prompt border is common to all locales and both title colours.
        # B declines wireless. A accepts the resulting C-Gear-off confirmation.
        for prompt, skip in (("communication", True), ("cgear", False)):
            ref = load(GUIDES / self.code / f"{prompt}.png")
            for n in range(105):
                pic = self.shot()
                if match(pic, ref, (9, 147, 250, 151), 15):
                    if match(pic, ref, (248, 103, 252, 136), 15):
                        break
                    # The wireless text box can appear before its choice buttons.
                    # Do not press A when the default choice is about to appear.
                    time.sleep(.10)
                    continue
                if skip:
                    self.press()
                    if n > 23:
                        time.sleep(.13)
            else:
                raise TimeoutError(prompt)
            time.sleep(.4)
            self.shot().save(output / f"{prompt}.png")
            if not skip and self.door_ticks:
                from nds_bw_museum_steps import MuseumSteps
                with MuseumSteps(self) as controls:
                    controls.tap(1,self.door_ticks)
                    room=load(GUIDES/self.code/'roam-door.png')
                    shot=controls.shot()
                    shot.save(output/'entry.png')
                    require(match(shot,room,(59,19,178,107),12),'Door not ready after C-Gear')
                    controls.stay_paused=True
                return
            self.press(75 if skip else 74)
            time.sleep(.25)
        room = load(GUIDES / self.code / "roam-door.png")
        self.wait(lambda im: match(im, room, (59, 19, 178, 107), 12), 350)
        time.sleep(.55)

    def dialogue(self, phase):
        path = GUIDES / self.code / f"roam-{phase}.png"
        ref = load(path)

        def prompt(pic):
            return match(pic, ref, (10, 152, 205, 180), 12) and match(pic, ref, (237, 176, 249, 186), 40)
        self.wait(prompt, 500)

    def handoff(self, args, output):
        if not args.running and not self.door_ticks:
            self.pause()
        phase = args.handoff
        state = self.record(phase, output)
        require(state["spot"] == (344 if phase == "door" else 337) and state["event"] == 2
                and state["roam"] == ["roam 0"], "Unexpected starting point")
        ready = dict(pid=self.game_pid, hwnd=self.window.value, code=self.code,
                     directory=str(self.directory), phase=phase, running=args.running)
        if self.door_ticks:
            ready["door_ticks"]=self.door_ticks
        (self.directory / "ready.json").write_text(json.dumps(ready))
        log("READY", ready)
        if args.driver:
            try:
                subprocess.run([args.driver.resolve(), str(ready["pid"]), str(ready["hwnd"]), self.code,
                                self.directory, phase], check=True, env=self.env, cwd=ROOT,
                               creationflags=HIDDEN, startupinfo=self.hidden, timeout=args.timeout)
                if self.env.get('TEST_REPLAY')=='1':
                    result=verify(self.code,self.record("caught",output),output)
                    require(f"PASS restored {state['seed']} measured={result['frame']}" in
                            (output/'driver.log').read_text('utf-8-sig'),'Unexpected replay')
                    if args.planned:
                        iv=party_word(result['ivs'])
                        actual=(result['frame'],result['pid'],iv)
                        require(actual==self.planned_target,
                                f'Planned roamer {self.planned_target}, observed {actual}')
            finally:
                trace = output / "driver.log"
                if trace.exists():
                    for line in trace.read_text(encoding="utf-8-sig").splitlines():
                        if line.startswith(("PASS", "seed=", "scene=", "wait=", "end goal=")):
                            print(line, flush=True)
        else:
            end = time.monotonic() + args.timeout
            while not (self.directory / "done").exists():
                require(self.owns(self.window) and not self.user.IsWindowVisible(self.window), "Lost test process")
                require(time.monotonic() < end, "Driver timeout")
                time.sleep(.15)


def verify(code, state, output):
    """Require the actual slot and a unique PF match, even while the route field is FFFF."""
    start = json.loads((output / "door.json").read_text())
    lib = ct.CDLL(str(ROOT / "dist/pilot_pf3.dll"))
    result, _ = match_record(lib, code, start, state)
    log("verified", result)
    (output / "verified.json").write_text(json.dumps(result, indent=2))
    return result


def run(game, args, output):
    game.connect()
    game.boot(output)
    if args.handoff == "door":
        return game.handoff(args, output)
    if not args.handoff:
        room = game.record("door", output)
        require(room["spot"] == 344 and room["event"] == 2 and room["roam"] == ["roam 0"], "Wrong room")
    game.press(83)
    # The Italian script puts both comments into the same two-line box.
    phases = ("cry", "final") if args.code.endswith("I") else ("cry", "penultimate", "final")
    for phase in phases:
        game.dialogue(phase)
        if phase == args.handoff:
            return game.handoff(args, output)
        if args.handoff:
            game.press()
            continue
        state = game.record(phase, output)
        require(state["spot"] == 337 and state["event"] == 2 and state["roam"] == ["roam 0"], "Already generated")
        game.press()
    time.sleep(5.4)
    for n in range(3):
        post = game.record("generated" if n == 0 else f"settled{n}", output)
        if post["event"] == 3 and (post["roam"] or n == 2):
            game.pause()
            verify(args.code, post, output)
            return
    raise RuntimeError("Roamer event incomplete")


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("--code", required=True, choices=DEX)
    cli.add_argument("--save", type=Path, default=SAVE)
    cli.add_argument("--emulator", type=Path)
    when = cli.add_mutually_exclusive_group()
    when.add_argument("--second", type=int, choices=range(60), default=51)
    when.add_argument("--clock", type=clock_value, help="Local virtual DS clock, YYYY-MM-DDTHH:MM:SS")
    cli.add_argument("--mac", type=mac_value, default=DEFAULT_MAC, help="MAC of the isolated virtual DS")
    cli.add_argument("--handoff", choices=("door", "final"))
    cli.add_argument("--running", action="store_true")
    cli.add_argument("--driver", type=Path)
    cli.add_argument("--timeout", type=int, default=240)
    cli.add_argument('--planned',action='store_true')
    cli.add_argument('--calibration')
    cli.add_argument('--door-ticks',type=int,default=0)
    args = cli.parse_args()
    if args.door_ticks and (not args.planned or not 300<=args.door_ticks<=1200):
        cli.error('Expected 300 to 1200 simulated frames after C-Gear in a planned launch')
    if args.calibration and not args.planned:
        cli.error('Calibration requires planned launch')
    if args.planned and (args.running or args.handoff!='door' or not args.driver or args.clock or
                         args.mac!=DEFAULT_MAC or args.second!=26 or os.getenv('TEST_REPLAY')!='1'):
        cli.error('Planned Route 7 requires a paused door replay with the measured profile')
    if not args.handoff and (args.running or args.driver):
        cli.error("--running and --driver need --handoff")
    data = battery(args.save)
    LAB.mkdir(parents=True, exist_ok=True)
    rom = find_rom(args.code, ROOT / "roms")
    with tempfile.TemporaryDirectory(prefix=args.code + "-", dir=LAB) as tmp:
        d = Path(tmp)
        output = LAB / ("evidence-" + d.name)
        output.mkdir()
        log("evidence", str(output))
        stage(d, rom, data, args.code)
        if args.emulator:
            require(b"PilotShot: emulator inactive" in args.emulator.read_bytes(), "Missing lab support")
            shutil.copyfile(args.emulator, d / "melonDS.exe")
        cfg = d / "melonDS.toml"
        cfg.write_text(cfg.read_text(encoding="utf8").replace("B = 75", "B = 75\nX = 88\nHK_FrameStep = 79"), encoding="utf8")
        game = RouteGame(d, args)
        game.door_ticks=args.door_ticks
        try:
            run(game, args, output)
        finally:
            game.close()
            if args.planned:
                for name in ['test.boot','test-profile/boot.txt','expected.plan']:
                    if (d/name).is_file():
                        shutil.copyfile(d/name,output/Path(name).name)
            for name in ["frames.tsv", "test.error", "ready.json"]:
                if (d / name).is_file():
                    shutil.copyfile(d / name, output / name)
            latest = max(d.glob("shot-*.png"), key=lambda p: p.stat().st_mtime_ns, default=None)
            if latest:
                shutil.copyfile(latest, output / "last.png")
            require((d / f"{args.code}.sav").read_bytes() == data, "Battery copy changed")


if __name__ == "__main__":
    main()
