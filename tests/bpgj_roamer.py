"""Optional BPGJ Celio ss2 regression. Use -1 for probe or 2 for measured offset."""
from pathlib import Path
import shutil,subprocess,os,time,tempfile,sys
with tempfile.TemporaryDirectory(dir='work') as tmp:
 d=Path(tmp).resolve()
 shutil.copytree('dist/mGBA',d,dirs_exist_ok=True)
 for src,t in [('roms/Pokemon Leaf Green Version(JP).gba','test.gba'),('dist/states/GBA/Pokemon Leaf Green Version(JP).ss2','state'),('dist/saves/GBA/Pokemon Leaf Green Version(JP).sav','test.sav')]:shutil.copyfile(src,d/t)
 lua=Path('scripts/emerald_native.lua').read_text(encoding='utf8')
 driver="""
local tick=0
callbacks:add("frame",function()
 tick=tick+1
 if tick==3 then assert(emu:loadStateFile(dir.."state",0)) end
 if tick==10 then
  local goal=advanceSeed(seed(),240)
  local f=assert(io.open(dir.."request","w"))
  f:write("7 ",goal," ",ids()," 245 31001 ",DELAY," 240")
  f:close()
 end
 if tick>10 and (stage==11 or stage<0 or tick>1200) then
  local f=assert(io.open(dir.."trace","w"))
  f:write(stage," ",left," ",tick," ",read(read(block1)+roamer+4))
  f:close()
  tick=-9999999
  local done=io.open(dir.."done","w") done:close()
 end
end)
"""
 (d/'Pilot.lua').write_text(f'local pilotDir=[[{d.as_posix()}/]]\n'+lua+driver.replace("DELAY",sys.argv[1]),encoding='utf8')
 info=subprocess.STARTUPINFO(dwFlags=subprocess.STARTF_USESHOWWINDOW,wShowWindow=0)
 p=subprocess.Popen([str(d/'mGBA.exe'),'-C','fpsTarget=1800','-C','audioSync=0','-C','videoSync=0','test.gba'],cwd=d,startupinfo=info,env=dict(os.environ,PRP_SESSION=str(d),SDL_AUDIODRIVER='dummy'))
 try:
  for i in range(200):
   if (d/'done').exists():break
   time.sleep(.05)
  output=(d/'trace').read_text()
  print(output)
  assert output.startswith("11 2 ")
  assert "roamer 245 " in (d/'frame').read_text()
 finally:p.kill();p.wait()
