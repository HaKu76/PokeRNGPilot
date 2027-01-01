"""BW Rev 0 starter regression. Default mode uses no ROM, save or emulator.

python -B tests/nds_bw_route.py
python -B tests/nds_bw_route.py --live --save early.sav --code IRBJ --dex 495
.\\tests\\nds-static-route.ps1 -BuildOnly -RunnerName RouteBW
python -B tests/nds_bw_route.py --live --pilot --save early.sav --code IRAJ

Live mode needs Windows, Pillow, dist, local ROMs and the documented early save.
Add --pilot to test the real confirmation control, Slot 8 rollback and hit pause
on the same hidden emulator. Keep all run evidence under build/nds-lab.
"""
from nds_lab_storage import lab_runtime
import argparse
import ctypes as ct
from ctypes import wintypes as win
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from PIL import Image, ImageChops, ImageStat

from nds_acceptance import LAB, ROOT, SCENES, unique_items, verify_scene


FIXTURES = Path(__file__).with_name("nds_bw")
DIST = ROOT / "dist"
CODES = tuple("IR" + game + lang for lang in "JODFIS" for game in "BA")
STARTERS = {495: (0, 51), 498: (1, 50), 501: (2, 52)}
SAVE_SHA256 = "2ed77130f474eb6942bfcd24124f2881d91346676a65ad8da6c362ad0c7958fb"


def require(ok, reason):
    if not ok:
        raise RuntimeError(reason)


def advanced(seed, count):
    require(0 <= count <= 1000, "Unexpected starter PID frame")
    value = int(seed, 16)
    for _ in range(count):
        value = (value * 0x5D588B656C078965 + 0x269EC3) & 0xffffffffffffffff
    return f"{value:016X}"


def load(path):
    with Image.open(path) as image:
        require(image.size == (256, 384), f"Expected both DS screens in {path}")
        return image.convert("RGB")


def match(screen, reference, box, limit):
    diff = ImageChops.difference(screen.crop(box), reference.crop(box))
    return sum(ImageStat.Stat(diff).mean) < limit


class Screens:
    """Compare invariant room and ball graphics, then the exact localized prompt."""
    def __init__(self, guide):
        self.guide = load(guide)
        self.room = load(FIXTURES / "room.png")
        self.balls = load(FIXTURES / "balls.png")
        self.hand = load(FIXTURES / "hand.png")

    def in_room(self, screen):
        return match(screen, self.room, (37, 7, 220, 115), 25)

    def focused(self, screen):
        # A few pixels around the ball pulse even before the hand descends.
        # The starter art under the spotlight is unambiguous in every language.
        return match(screen, self.hand, (72, 45, 177, 132), 45)

    def choosing(self, screen):
        return match(screen, self.balls, (20, 228, 237, 324), 25) or self.focused(screen)

    def yes(self, screen):
        # As in IsBwChoice, use the button interiors. Including their pulsing
        # border or the moving ball behind the text can reject an idle Yes.
        return (match(screen, self.guide, (67, 16, 174, 132), 29)
                and match(screen, self.guide, (72, 138, 184, 182), 35)
                and match(screen, self.guide, (194, 286, 242, 298), 35)
                and match(screen, self.guide, (194, 308, 242, 320), 35))

    def receipt(self, screen):
        return (self.in_room(screen) and screen.getpixel((7, 146))[0] > 140
                and screen.getpixel((10, 165))[0] < 50)


def check_offline(dll, code, dex, expected, guide, screens):
    template = STARTERS[dex][0]
    row = (code, 0, 0, template, dex, 5, 0, 0)
    version = 5 if code.startswith("IRB") else 6
    require(expected["button"] == "A" and expected["offset"] == 0
            and expected["iv_frame"] == 0 and expected["pid_advances"] == 1,
            f"{code} {dex} unexpected starter timing")
    verify_scene(dll, version, row, expected, guide)
    for field in ("pid", "party_ivs", "seed_at_input"):
        bad = expected.copy()
        value = bad[field]
        bad[field] = value ^ 1 if isinstance(value, int) else f"{int(value, 16) ^ 1:0{len(value)}X}"
        try:
            verify_scene(dll, version, row, bad, guide)
        except ValueError:
            continue
        raise RuntimeError(f"{code} {dex} accepted corrupt {field}")
    require(screens.receipt(load(FIXTURES / "receipt.png")) and not screens.receipt(screens.room),
            "Receipt and room must be distinguishable")
    require(not any(screens.yes(im) for im in (screens.room, screens.hand, screens.balls)),
            "Confirmation detected before choosing a starter")
    for other, (index, _) in STARTERS.items():
        reference = load(guide.with_name(f"static-0-0-{index}-{other}.png"))
        require(screens.yes(reference) == (other == dex), f"{code} wrong choice matched {dex}")


def find_rom(code, folder):
    for path in sorted(folder.rglob("*.nds")):
        with path.open("rb") as f:
            header = f.read(32)
        if len(header) == 32 and header[12:16] == code.encode() and header[30] == 0:
            return path
    raise FileNotFoundError(f"Missing {code} Rev 0 in {folder}")


def stage(directory, rom, battery, code, *, jit=False, link_runtime=False):
    # Never copy a live profile, config, savestate, or previous session channel.
    source = DIST / "melonDS"
    emulator = next((p for p in (ROOT / "work/ds-build/melonDS.exe", source / "melonDS.exe")
                     if p.is_file() and b"PilotShot: emulator inactive" in p.read_bytes()), None)
    require(emulator is not None, "Use a patched melonDS build with hidden test window support")
    # Count private files before copying. Allow another 128 MiB for Slot 8,
    # its restore copy, screenshots and logs. Only a cold cache needs ROM space.
    libraries = list(source.rglob("*.dll"))
    trial_bytes = emulator.stat().st_size + len(battery) + 128 * 1024**2
    trial_bytes += sum(item.stat().st_size for item in libraries
                       if not link_runtime or item.parent != source)
    from nds_lab_storage import stage_rom
    stage_rom(rom, directory / f"{code}.nds", trial_bytes=trial_bytes)
    shutil.copyfile(emulator, directory / "melonDS.exe")
    for item in libraries:
        target = directory / item.relative_to(source)
        target.parent.mkdir(parents=True, exist_ok=True)
        # Windows locks the same plugin image across simultaneous Qt runs.
        if link_runtime and item.parent == source:
            target.hardlink_to(lab_runtime(True) / item.name)
        else:
            shutil.copyfile(item, target)
    (directory / f"{code}.sav").write_bytes(battery)
    config = f"""PauseLostFocus = false
AudioSync = false
LimitFPS = false
TargetFPS = 60.0
FastForwardFPS = 1000.0
[Emu]
DirectBoot = true
ExternalBIOSEnable = false
[JIT]
Enable = {"true" if jit else "false"}
[Instance0]
SaveFilePath = {json.dumps(directory.as_posix())}
SavestatePath = {json.dumps(directory.as_posix())}
EnableCheats = false
[Instance0.Keyboard]
A = 74
B = 75
Up = 87
Down = 83
Left = 65
Right = 68
HK_FrameLimitToggle = 76
HK_FastForward = 32
HK_Pause = 80
[Instance0.Audio]
Volume = 0
[Savestate]
RelocSRAM = false
"""
    (directory / "melonDS.toml").write_text(config, encoding="utf-8")


class JobLimits(ct.Structure):
    # JOBOBJECT_EXTENDED_LIMIT_INFORMATION, as in NdsStaticRoute.cs.
    _fields_ = [
        ("time", ct.c_int64 * 2), ("flags", win.DWORD),
        ("working_set", ct.c_size_t * 2), ("processes", win.DWORD),
        ("affinity", ct.c_size_t), ("priority", win.DWORD), ("scheduling", win.DWORD),
        ("io", ct.c_uint64 * 6), ("memory", ct.c_size_t * 4),
    ]


def own_test_process(process):
    # The job is anonymous and contains only this newly spawned child.
    # Closing the controller, even abruptly, also ends the hidden emulator.
    kernel = ct.WinDLL("kernel32", use_last_error=True)
    kernel.CreateJobObjectW.restype = win.HANDLE
    handle = kernel.CreateJobObjectW(None, None)
    if not handle:
        raise ct.WinError(ct.get_last_error())
    job = win.HANDLE(handle)
    limits = JobLimits(flags=0x2000)  # JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    if not (kernel.SetInformationJobObject(job, 9, ct.byref(limits), ct.sizeof(limits))
            and kernel.AssignProcessToJobObject(job, win.HANDLE(int(process._handle)))):
        error = ct.get_last_error()
        kernel.CloseHandle(job)
        raise ct.WinError(error)
    return job


class Game:
    def __init__(self, directory, code, second, *, launcher=None, friday=False, day=None):
        self.directory, self.code = directory, code
        fields = (ROOT / "assets/ironmon/nds.txt").read_text().splitlines()
        address = int(next(line for line in fields if line.startswith(code + " ")).split()[-1])
        env = {k: v for k, v in os.environ.items() if not k.upper().startswith("PRP_")}
        day = day or f"2026-01-{2 if friday else 1:02}"
        env.update(SDL_AUDIODRIVER="dummy", SDL_AUDIO_DRIVER="dummy", PRP_NDS_LAB="1",
                   PRP_DS_SESSION=str(directory / "test"), PRP_SHOT_PATH=str(directory / "shot"),
                   PRP_BOOT_CLOCK=f"{day}T09:59:{second:02}", PRP_BOOT_KEYS="0",
                   PRP_DS5="1", PRP_SEED_ADDR=str(address - 0x2000000), PRP_DS_MAC="0009bf112233")
        command=[directory / "melonDS.exe", directory / f"{code}.nds"]
        if launcher:
            for key in list(env):
                if key.startswith("PRP_") and key != "PRP_NDS_LAB":
                    del env[key]
            (directory/'mac.txt').write_text('0009bf112233')
            env['PATH']=str(lab_runtime())+os.pathsep+env['PATH']
            command=[launcher,directory.name,'0','0','0','--launch5']
        hidden = subprocess.STARTUPINFO()
        hidden.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        hidden.wShowWindow = 0
        self.user = ct.windll.user32
        self.window = None
        self.job = None
        previous = ct.windll.kernel32.SetErrorMode(0x8003)
        try:
            self.process = subprocess.Popen(command,
                                            cwd=ROOT if launcher else directory, env=env, startupinfo=hidden,
                                            creationflags=subprocess.CREATE_NO_WINDOW | (
                                                subprocess.BELOW_NORMAL_PRIORITY_CLASS))
        finally:
            ct.windll.kernel32.SetErrorMode(previous)
        try:
            self.job = own_test_process(self.process)
            self.game_pid=self.process.pid
            if launcher:
                (directory/'test.owned').touch()
                deadline=time.monotonic()+45
                while time.monotonic()<deadline:
                    path=directory/'test.pid'
                    if path.exists() and path.stat().st_size:
                        self.game_pid=int(path.read_text())
                        break
                    if self.process.poll() is not None:
                        log=directory/'test-profile'/'boot.txt'
                        raise RuntimeError(log.read_text('utf-8-sig')[:550] if log.exists() else 'Launcher exited')
                    time.sleep(.02)
                else:
                    boot=directory/'test-profile'/'boot.txt'
                    details=boot.read_text('utf-8-sig')[-500:] if boot.exists() else 'no boot log'
                    raise RuntimeError(f'Launcher timeout ({self.process.pid}): {details}')
        except BaseException:
            self.close()
            raise

    def owns(self, hwnd):
        pid = win.DWORD()
        self.user.GetWindowThreadProcessId(hwnd, ct.byref(pid))
        # The older Johto driver starts melonDS directly. Only the launcher
        # path has a separate emulator PID.
        return pid.value == getattr(self, "game_pid", self.process.pid) and self.process.poll() is None

    def connect(self):
        @ct.WINFUNCTYPE(win.BOOL, win.HWND, win.LPARAM)
        def locate(handle, _):
            hwnd = win.HWND(handle)
            if self.owns(hwnd):
                title = ct.create_unicode_buffer(256)
                self.user.GetWindowTextW(hwnd, title, len(title))
                if "melonDS" in title.value:
                    self.window = hwnd
                    return False
            return True

        deadline=time.monotonic()+40
        while time.monotonic()<deadline:
            if self.process.poll() is not None:
                raise RuntimeError(f'Isolated launcher exited with {self.process.returncode}')
            time.sleep(.1)
            self.user.EnumWindows(locate, 0)
            if self.window:
                require(not self.user.IsWindowVisible(self.window), "Test window must stay hidden")
                return
        raise TimeoutError("Isolated melonDS window missing")

    def press(self, key=74):
        scan = 1 | (self.user.MapVirtualKeyW(key, 0) << 16)
        for message, bits in ((0x100, scan), (0x101, scan | 0xc0000000)):
            require(self.owns(self.window) and not self.user.IsWindowVisible(self.window),
                    "Lost hidden test process, input cancelled")
            require(self.user.PostMessageW(self.window, message, key, bits), "Input failed")
            time.sleep(.04)

    def shot(self):
        old = set(self.directory.glob("shot-*.png"))
        # Qt saves the PNG atomically. No keyboard shortcut or focus changes.
        request = self.directory / "test.shot"
        error = self.directory / "test.error"
        require(self.owns(self.window) and not self.user.IsWindowVisible(self.window),
                "Lost hidden test process")
        request.touch(exist_ok=False)
        # Under concurrent lab boots the first frame can take several seconds.
        deadline = time.monotonic() + 10
        while time.monotonic() < deadline:
            status = self.process.poll()
            if status is not None:
                detail = error.read_text("utf8", errors="replace").strip() if error.is_file() else ""
                raise RuntimeError(f"Test process exited during screenshot (0x{status & 0xffffffff:08X}) {detail}".rstrip())
            if error.exists():
                message = error.read_text("utf8")
                if message.strip() in ("PilotShot: emulator inactive", "PilotShot: no frame", "PilotShot: no console"):
                    error.unlink()
                    time.sleep(.08)
                    request.touch(exist_ok=False)
                    continue
                raise RuntimeError(message)
            if not request.exists():
                fresh = set(self.directory.glob("shot-*.png")) - old
                if fresh:
                    try:
                        return load(max(fresh, key=lambda p: p.stat().st_mtime_ns))
                    except OSError:
                        # melonDS can still have the PNG open for writing.
                        if time.monotonic() >= deadline:
                            raise
            time.sleep(.02)
        raise TimeoutError("No native screenshot")

    def wait(self, predicate, attempts=32, skip=False):
        for _ in range(attempts):
            image = self.shot()
            if predicate(image):
                return image
            if skip:
                self.press()
        raise TimeoutError(f"Missing screen: {predicate.__name__}")

    def snapshot(self, party_slot=1):
        require(self.owns(self.window), "Lost test process")
        output = subprocess.check_output([
            "powershell.exe", "-NoProfile", "-File", FIXTURES / "snapshot.ps1",
            "-GameId", str(self.game_pid), "-Code", self.code,
            "-RunDirectory", self.directory,"-PartySlot",str(party_slot)], cwd=ROOT, timeout=15,
            creationflags=subprocess.CREATE_NO_WINDOW)
        return json.loads(output)

    def close(self):
        kernel=ct.WinDLL("kernel32",use_last_error=True)
        kernel.OpenProcess.restype=win.HANDLE
        child=None
        if getattr(self,'game_pid',self.process.pid)!=self.process.pid:
            child=kernel.OpenProcess(0x100000,False,self.game_pid)
        if self.job:
            ct.windll.kernel32.CloseHandle(self.job)
            self.job = None
        elif self.process.poll() is None:
            self.process.terminate()
        self.process.wait(timeout=10)
        if child:
            try:
                require(kernel.WaitForSingleObject(win.HANDLE(child),10000)==0,'Emulator exit timeout')
            finally:
                kernel.CloseHandle(win.HANDLE(child))


def prepare(game, dex, expected, screens, checkpoints):
    game.connect()
    game.wait(screens.in_room, 230, skip=True)
    room = game.snapshot()
    checkpoints["field"] = room
    trainer = expected["tid"] | (expected["sid"] << 16)
    require(room["trainer"] == trainer and room["party"] == "-", "Wrong save or occupied party")
    require(room["initial"] == expected["initial_seed"]
            and room["seed"] == expected["seed_at_input"] == advanced(room["initial"], room["frame"]),
            f"Unexpected room Seed: {room}")
    game.wait(screens.choosing, 140, skip=True)
    # The open box is already visible during the unskippable slide. Only
    # repeat an ignored A while the upper screen still shows three silhouettes.
    for i in range(90):
        screen = game.shot()
        if screens.focused(screen):
            break
        if i % 10 == 0 and match(screen, screens.balls, (72, 45, 177, 132), 25):
            game.press()
    else:
        raise TimeoutError("Middle starter never highlighted")
    time.sleep(.45)
    if dex != 498:
        game.press(65 if dex == 495 else 68)
    time.sleep(.65)
    game.press()
    game.wait(screens.yes, 90)
    checkpoints["before"] = game.snapshot()
    require(checkpoints["before"] == room and screens.yes(game.shot()), "Wrong frame or Yes prompt")


def pickup(game, dex, expected, screens, checkpoints, runner):
    room = checkpoints["field"]
    trainer = room["trainer"]
    if runner:
        for _ in range(240):
            require(runner.poll() is None, "Pilot failed before A")
            if (game.directory / "confirmed").exists():
                break
            time.sleep(.05)
        else:
            raise TimeoutError("Timed out waiting for Pilot confirmation")
    else:
        game.press()
    game.wait(screens.receipt, 200)
    checkpoints["receipt"] = game.snapshot()
    require(checkpoints["receipt"] == room, "Expected unchanged Seed and empty party at receipt")
    # The fanfare can swallow A. Retry only as long as the receipt is still visible.
    for _ in range(14):
        if not screens.receipt(game.shot()):
            break
        game.press()
        time.sleep(.25)
    if runner:
        require(runner.wait(timeout=32) == 0, "Pilot verification failed")
    after = checkpoints["after"] = game.snapshot()
    require(after["initial"] == room["initial"] and after["trainer"] == trainer
            and after["frame"] == room["frame"] + 2 and after["seed"] == advanced(room["seed"], 2),
            f"Unexpected party frame: {after}")
    require(after["party"] != "-", "Starter never joined")
    member = list(map(int, after["party"].split()))
    require(len(member) > 29 and member[29] == trainer and
            member[:4] == [dex, int(expected["pid"], 16), 5, expected["party_ivs"]],
            f"Party PID, IVs or trainer mismatch: {after}")
    if not runner:
        game.press(80)
    print(f"{game.code} {dex} PID {member[1]:08X} advances {room['frame']} -> {after['frame']}", flush=True)


def run_live(game, dex, expected, screens, output=None):
    checkpoints = {}
    runner = None
    try:
        prepare(game, dex, expected, screens, checkpoints)
        if output:
            from nds_bw_checkpoint import rollback
            rollback(game, screens.yes, checkpoints)
            require(screens.yes(game.shot()), "Wrong choice after restoring Slot 8")
            latest = max(game.directory.glob("shot-*.png"), key=lambda p: p.stat().st_mtime_ns)
            shutil.copyfile(latest, output / "yes.png")
            require(game.owns(game.window) and not game.user.IsWindowVisible(game.window), "Lost lab process")
            runner = subprocess.Popen([
                LAB / ("RoutePlan5.exe" if (game.directory/"expected.seed").exists() else "RouteBW.exe"),
                game.directory.name, str(game.game_pid),
                str(STARTERS[dex][0]), str(expected["pid_advances"]), "--starter5"
            ], cwd=ROOT, env={**os.environ, "PATH": str(lab_runtime()) + os.pathsep + os.environ["PATH"]},
                creationflags=subprocess.CREATE_NO_WINDOW | (
                                                subprocess.BELOW_NORMAL_PRIORITY_CLASS))
        pickup(game, dex, expected, screens, checkpoints, runner)
    finally:
        if runner:
            if runner.poll() is None:
                runner.terminate()
                runner.wait(timeout=5)
            log = max((game.directory / "test-profile").glob("*.log"), default=None)
            if log:
                shutil.copyfile(log, output / "pilot.log")
                print(log.read_text("utf-8-sig")[-480:], flush=True)
        if output:
            (output / "checkpoints.json").write_text(json.dumps(checkpoints, indent=2), encoding="utf8")


def pilot_record(output, expected, screens):
    checkpoints = json.loads((output / "checkpoints.json").read_text("utf8"))
    before = checkpoints["before"]
    after = checkpoints["after"]
    require(checkpoints["field"] == before == checkpoints["receipt"] == checkpoints["restored"]
            and checkpoints["cancelled"]["party"] == "-" and len(checkpoints["slot8_sha256"]) == 64
            and before["initial"] == expected["initial_seed"] and before["seed"] == expected["seed_at_input"]
            and after["frame"] == before["frame"] + 2, "Wrong confirmation or receipt frame")
    require(screens.yes(load(output / "yes.png")), "Wrong starter in the recorded confirmation")
    trace = (output / "pilot.log").read_text("utf-8-sig")
    # The driver logs live Seeds with the unpadded X format.
    for event in ("Correctly rejected No cursor", f"Sent A at {int(before['seed'], 16):X} ",
                  "Pickup: ", after["party"], "Passed. Paused at tick "):
        require(event in trace, "Missing Pilot evidence: " + event)
    return dict(expected, rollback="slot8", jit=False, room_frame=before["frame"],
                confirm_frame=before["frame"], party_frame=after["frame"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--live", action="store_true")
    parser.add_argument("--pilot", action="store_true")
    parser.add_argument("--planned", action="store_true")
    parser.add_argument("--resume", action="store_true", help="Skip recorded Pilot trials with valid evidence.")
    parser.add_argument("--save", type=Path)
    parser.add_argument("--rom-dir", type=Path, default=ROOT / "roms")
    parser.add_argument("--code", action="append", choices=CODES)
    parser.add_argument("--dex", action="append", type=int, choices=STARTERS)
    args = parser.parse_args()
    if args.planned and not args.pilot:
        parser.error("--planned requires --pilot")
    if args.resume and not args.pilot:
        parser.error("--resume requires --pilot")
    if args.pilot:
        if not args.live:
            parser.error("--pilot requires --live")
        runner = LAB / ("RoutePlan5.exe" if args.planned else "RouteBW.exe")
        require(runner.is_file(), f"Build {runner.name} first")
        emulator = ROOT / "work/ds-build/melonDS.exe"
        require(emulator.is_file(), "Build the lab emulator first")
    if args.live:
        if os.name != "nt" or not args.save:
            parser.error("--live requires Windows and --save")
        battery = args.save.read_bytes()
        require(hashlib.sha256(battery).hexdigest() == SAVE_SHA256, "Wrong early BW save")
        from nds_haku import bw_haku
        battery = bw_haku(battery)
    elif args.save:
        parser.error("--save requires --live")
    scenes = json.loads(SCENES.read_text(encoding="utf-8"), object_pairs_hook=unique_items)
    dll = ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    count = 0
    for code in args.code or CODES:
        if args.live:
            rom = find_rom(code, args.rom_dir)
        for dex in args.dex or STARTERS:
            template, second = STARTERS[dex]
            name = f"{code}/static-0-0-{template}-{dex}"
            expected = scenes[name]
            guide = ROOT / "assets/guides" / (name + ".png")
            screens = Screens(guide)
            check_offline(dll, code, dex, expected, guide, screens)
            if args.live:
                # Only this unique temporary tree can be cleaned on success or failure.
                LAB.mkdir(parents=True, exist_ok=True)
                output = LAB / (code + ("-plan5" if args.planned else "-pilot5")) / str(template) if args.pilot else None
                if output:
                    output.mkdir(exist_ok=True, parents=True)
                    results = output.parent / "scenes.json"
                    verified = json.loads(results.read_text("utf8")) if results.exists() else {}
                    if args.resume and verified.get(name, {}).get("rollback") == "slot8":
                        if pilot_record(output, expected, screens) == verified[name] and (
                                not args.planned or (output/"launch.json").is_file()):
                            print(f"{code} {dex} already verified", flush=True)
                            count += 1
                            continue
                # The shared --starter5 driver accepts only its own bw2- lab prefix.
                prefix = "bw2-" if args.pilot else "bw-"
                with tempfile.TemporaryDirectory(prefix=f"{prefix}{code}-{dex}-", dir=LAB) as path:
                    directory = Path(path)
                    stage(directory, rom, battery, code)
                    if output:
                        require((directory / "melonDS.exe").read_bytes() == emulator.read_bytes(),
                                "Pilot mode requires work/ds-build/melonDS.exe")
                    if args.planned:
                        from nds_bw_gift import prepare_plan
                        second = prepare_plan(directory, code, dex, int(expected["initial_seed"],16),
                                              category=0, slot=template)
                    game = Game(directory, code, second, launcher=runner if args.planned else None)
                    try:
                        run_live(game, dex, expected, screens, directory if output else None)
                    except Exception:
                        latest = max(directory.glob("shot-*.png"), key=lambda p:p.stat().st_mtime_ns, default=None)
                        if latest:
                            shutil.copyfile(latest, ROOT / "build" / f"bw-{code}-{dex}-failure.png")
                        raise
                    finally:
                        game.close()
                    require((directory / f"{code}.sav").read_bytes() == battery, "Battery copy changed")
                    if output:
                        verified[name] = pilot_record(directory, expected, screens)
                        if args.planned:
                            from nds_acceptance import check_launch5
                            record = verified[name]
                            launch = dict(selection=(directory/"test-profile/boot.txt").read_text("utf-8-sig").splitlines()[-1],
                                          hardware=(directory/"test.boot").read_text().splitlines())
                            check_launch5(dll,code,5 if code.startswith("IRB") else 6,
                                          dict(record,launch=launch,input_frame=record["confirm_frame"]))
                            (output/"launch.json").write_text(json.dumps(launch,indent=2),encoding="utf8")
                        for filename in ("yes.png", "pilot.log", "checkpoints.json"):
                            shutil.copyfile(directory / filename, output / filename)
                        results.write_text(json.dumps(verified, indent=2), encoding="utf8")
            count += 1
    print(f"BW starters: {count} passed ({'live' if args.live else 'offline'})")


if __name__ == "__main__":
    main()
