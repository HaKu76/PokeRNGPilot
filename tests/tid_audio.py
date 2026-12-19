"""Optional Windows regression test. Requires the portable build and a BPEJ in roms/."""
import ctypes
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time


def naming_state(rom):
    pilot = ctypes.CDLL(str(Path("dist/pilot_desktop.dll").resolve()))
    assert pilot.openGame(str(rom)) == 74
    pixels = (ctypes.c_uint * (240 * 160))()
    data = (ctypes.c_uint * 4)()
    for frame in range(1, 2750):
        pilot.run(int(frame % 10 == 0), 1, pixels, data)
    state = ctypes.create_string_buffer(pilot.snapshotSize())
    assert pilot.snapshot(state, len(state), 0)
    return state.raw[:-ctypes.sizeof(pixels)]


def check(folder):
    base = Path(folder).resolve()
    shutil.copytree("dist/mGBA", base, dirs_exist_ok=True)
    rom = next(p for p in Path("roms").glob("*.gba") if p.read_bytes()[172:176] == b"BPEJ")
    copy = base / "test.gba"
    shutil.copyfile(rom, copy)
    (base / "base").write_bytes(naming_state(copy))
    script = "local pilotDir=[[" + base.as_posix() + "/]]\n"
    script += Path("dist/scripts/emerald_native.lua").read_text(encoding="utf8")
    script += """
local loaded=false
callbacks:add("frame",function()
 if not loaded and emu:currentFrame()>10 then
  local f=assert(io.open(pilotDir.."base","rb"))
  loaded=assert(emu:loadStateBuffer(f:read("*a"),0))
  f:close()
  io.open(pilotDir.."ready","w"):close()
 end
end)
"""
    (base / "Pilot.lua").write_text(script, encoding="utf8")
    audio = base / "raw.pcm"
    env = dict(os.environ, PRP_SESSION=str(base), SDL_AUDIODRIVER="disk", SDL_DISKAUDIOFILE=str(audio))
    proc = subprocess.Popen([str(base / "mGBA.exe"), str(copy)], cwd=base, env=env)
    intervals = []

    def wait(name):
        deadline = time.monotonic() + 8
        while not (base / name).exists():
            assert time.monotonic() < deadline and proc.poll() is None, name
            time.sleep(.01)

    def record(phases):
        time.sleep(.25)
        start = audio.stat().st_size
        time.sleep(.65)
        end = audio.stat().st_size
        assert end > start
        fields = (base / "frame").read_text().split()
        assert int(fields[5]) in phases, fields
        intervals.append((start, end))

    try:
        wait("ready")
        record([0])
        for job in (1, 2):
            (base / "tid-pending").write_text(f"1 43200 0 0 78 {job}")
            wait(f"tid-{job}")
            record([1, 5])
            (base / "request").write_text("9 0 0 0 0")
            record([-2])
        (base / "tid-pending").write_text("1 65536 0 0 78 0")
        record([2])
    finally:
        proc.terminate()
        proc.wait()
    pcm = audio.read_bytes()
    audible = [any(pcm[a:b]) for a, b in intervals]
    assert audible == [True, False, True, False, True, True], audible
    print("SDL output before, search, cancel, search, cancel, hit:", audible)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        check(tmp)
