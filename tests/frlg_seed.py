"""Windows smoke test with a temporary copy of an FR/LG ROM and a Continue save."""
import ctypes as c
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

# Determine a target using normal inputs, then hand the original menu state
# to the real search routine. A second run exercises cancellation.
driver = r"""
local before
local tick,menu,target,phase=0,nil,nil,0
callbacks:add("frame",function()
 tick=tick+1
 if tick<600 then emu:setKeys(tick<350 and tick%10==0 and 1 or 0) return end
 if tick==600 then
  before=seed()
  menu=assert(emu:saveStateBuffer(0))
  assert(emu:loadStateBuffer(menu,0))
 end
 if phase==0 then
  local n=tick-600
  emu:setKeys(n<34 and 2 or (n==34 or n==SECOND_A) and 1 or 0)
  if n<=SECOND_A or namingTimer then return end
  target=tid()
  local f=assert(io.open(dir.."target.tmp","w"))
  f:write(target) f:close()
  assert(os.rename(dir.."target.tmp",dir.."target"))
  phase=1
 elseif phase==1 then
  local f=io.open(dir.."go","r")
  if not f then return end
  f:close()
  assert(emu:loadStateBuffer(menu,0))
  assert(os.rename(dir.."command",dir.."request"))
  clock=0
  update()
  phase=2
 elseif stage==-2 then
  assert(seed()==before and emu:getKeys()==0)
  io.open(dir.."restored","w"):close()
 end
end)
"""


def check(rom, save, cancel, skipped_input=False, extended=False):
    binary = rom.read_bytes()
    assert binary[172:175] in (b"BPR",b"BPG")
    with tempfile.TemporaryDirectory() as tmp:
        base = Path(tmp)
        shutil.copytree("dist/mGBA",base,dirs_exist_ok=True)
        shutil.copyfile(rom,base/"test.gba")
        shutil.copyfile(save,base/"test.sav")
        script = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
        # BPRJ's second A at delay 52 can be ignored. Force foreground
        # execution past that input before allowing a success at delay 53.
        probe = driver.replace("SECOND_A", "92" if skipped_input else "198" if extended else "70")
        (base/"Pilot.lua").write_text(f"local pilotDir=[[{base.as_posix()}/]]\n"+script+probe,encoding="utf8")
        info = subprocess.STARTUPINFO(dwFlags=subprocess.STARTF_USESHOWWINDOW,wShowWindow=0)
        proc = subprocess.Popen([str(base/"mGBA.exe"),"-C","fpsTarget=1800","-C","audioSync=0",
                                 "-C","videoSync=0","test.gba"],cwd=tmp,startupinfo=info,
                                env=dict(os.environ,PRP_SESSION=tmp,SDL_AUDIODRIVER="dummy"))
        def wait(name):
            end = time.monotonic()+(60 if extended else 15)
            while not (base/name).exists():
                assert proc.poll() is None and time.monotonic()<end,(rom,name)
                time.sleep(.01)
            return base/name
        try:
            target = int(wait("target").read_text())
            mask = bytearray(65536)
            mask[target] = 1
            (base/"seed-1.mask").write_bytes(mask)
            (base/"command").write_text("23 1 0 0 0")
            (base/"go").touch()
            state = wait("seed-1").read_bytes()
            if cancel:
                (base/"stop").write_text("9 0 0 0 0")
                (base/"stop").rename(base/"request")
                wait("restored")
                print(rom.name,"restore OK")
                return
            if skipped_input:
                wait("frame.paused")
                rows = (base/"seed-live.tsv").read_text().splitlines()
                assert any(row.split()[3]=="52" and row.endswith("timeout") for row in rows),rows
                assert rows[-1].split()[3:5]==["53",f"{target:04X}"] and rows[-1].endswith("hit"),rows
                print(rom.name,"skipped ignored A and confirmed next seed")
                return
            dll = c.CDLL(str(Path("dist/pilot_desktop.dll").resolve()))
            stop = c.CFUNCTYPE(c.c_int)(lambda: 0)
            if extended:
                # A at 39 + 159 lies outside the foreground's 128-frame window.
                index = 300000 + 159
                predicted = dll.frlgPredictSeedLane(binary,len(binary),state,len(state),bytes(mask),65536,15,16,160,stop)
            else:
                index = dll.frlgSeedLane(binary,len(binary),state,len(state),bytes(mask),65536,1,6,32,stop)
                assert index==31,(rom,index,target)
                predicted = dll.frlgPredictSeedLane(binary,len(binary),state,len(state),bytes(mask),65536,1,6,32,stop)
            assert predicted == index,(rom,predicted,index)
            (base/"hit").write_text(str(predicted))
            (base/"hit").rename(base/"seed-1.hit")
            wait("frame.paused")
            header = (base/"frame").read_text().splitlines()[0].split()
            assert int(header[5])==24 and int(header[7])==target,header
            assert int(header[6])<(159 if extended else 32),header
            print(rom.name,hex(target),"candidate",index,"confirmed in",header[6],"foreground attempts")
        finally:
            proc.terminate()
            proc.wait()


if __name__=="__main__":
    check(Path(sys.argv[1]),Path(sys.argv[2]),False,extended=True)
    for cancel in (False,True):
        check(Path(sys.argv[1]),Path(sys.argv[2]),cancel)
    if Path(sys.argv[1]).read_bytes()[172:176]==b"BPRJ":
        check(Path(sys.argv[1]),Path(sys.argv[2]),False,True)
