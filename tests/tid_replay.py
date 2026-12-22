"""Optional Windows mGBA integration test. Uses fresh temporary ROM copies, no saves."""
import ctypes as c
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time

# Keep the actual pre-confirmation snapshot. A is pressed every ten frames,
# and the observed naming transition takes 25 frames on these builds.
driver = r"""
local tick,prev,history,ready=0,0,{},false
callbacks:add("frame",function()
 if ready then
  local f=io.open(dir.."go","r")
  if not f then return end
  f:close()
  assert(os.rename(dir.."request.tmp",dir.."request"))
  assert(emu:loadStateBuffer(history[3],0))
  ready=false
  clock=0
  update()
  return
 end
 if start or stage~=0 then return end
 tick=tick+1
 local v=seed()
 if tick>1200 and tick%10==0 then
  history={emu:saveStateBuffer(0),history[1],history[2]}
 end
 if history[3] and v~=prev and v==tid() then
  assert(namedTid==v,"manual name confirmation missing")
  local f=assert(io.open(dir.."base.tmp","wb"))
  f:write(history[3]) f:close()
  assert(os.rename(dir.."base.tmp",dir.."base"))
  ready=true
 elseif tick>400 then
  assert(namedTid==nil,"title seed leaked as TID")
 end
 prev=v
 emu:setKeys(tick%10==0 and 1 or 0)
end)
"""
dll = c.CDLL(str(Path("dist/pilot_desktop.dll").resolve()))
stop = c.CFUNCTYPE(c.c_int)(lambda: 0)
trace_type = c.CFUNCTYPE(None,c.c_int,c.c_ulonglong,*([c.c_int]*5))


def check(rom):
    data = rom.read_bytes()
    code = data[172:176].decode()
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        shutil.copytree("dist/mGBA",folder,dirs_exist_ok=True)
        (folder/"test.gba").write_bytes(data)
        script = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
        (folder/"Pilot.lua").write_text(f"local pilotDir=[[{folder.as_posix()}/]]\n"+script+driver,encoding="utf8")
        info = subprocess.STARTUPINFO(dwFlags=subprocess.STARTF_USESHOWWINDOW,wShowWindow=0)
        proc = subprocess.Popen([str(folder/"mGBA.exe"),"-C","fpsTarget=1800","-C","audioSync=0",
                                 "-C","videoSync=0","test.gba"],cwd=tmp,startupinfo=info,
                                env=dict(os.environ,PRP_SESSION=tmp,SDL_AUDIODRIVER="dummy"))
        def wait(name):
            end = time.monotonic()+15
            while not (folder/name).exists():
                assert proc.poll() is None and time.monotonic()<end,(rom,name)
                time.sleep(.02)
        try:
            wait("base")
            state = (folder/"base").read_bytes()
            samples = {}
            trace = trace_type(lambda i,cycles,timer,pcm,sample,actual,latency: samples.update({i:actual}))
            dll.tidSearchLane(data,len(data),state,len(state),65535,0,1,43,stop,True,trace)
            target = samples[42]
            frame = dll.tidSearchLane(data,len(data),state,len(state),target,0,6,43,stop,False,None)
            assert frame==42,(rom,frame)
            (folder/"tid-77.hit").write_text(str(frame))
            (folder/"request.tmp").write_text(f"1 {target} 0 0 0 77")
            # The driver publishes the request only after restoring the input context.
            (folder/"go").write_text("1")
            wait("frame.paused")
            row = (folder/"tid-live.tsv").read_text().splitlines()[-1].split()
            assert row[4:]==["42","25",str(target),"hit"],(rom,row)
            header = (folder/"frame").read_text().splitlines()[0].split()
            assert int(header[3])==(target or 65536) and header[5]=="2",header
            print(code,data[188],target,"OK",file=sys.stderr,flush=True)
        finally:
            proc.terminate()
            proc.wait()


if __name__=="__main__":
    if not sys.argv[1:]:
        sys.exit("Pass one or more Emerald, FireRed or LeafGreen ROM paths.")
    for name in sys.argv[1:]:
        check(Path(name))
