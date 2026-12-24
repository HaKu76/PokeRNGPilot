"""Local BPEJ Blaziken Lv.38 fixture, Poke Ball Use prompt. Optional argument: offset."""
from pathlib import Path
import shutil,subprocess,os,time,sys,tempfile
offset=int(sys.argv[1]) if len(sys.argv)>1 else 0
tick=int(sys.argv[2]) if len(sys.argv)>2 else 8
assert 0<=offset<=10000
with tempfile.TemporaryDirectory(dir='work') as tmp:
 d=Path(tmp).resolve()
 shutil.copytree('dist/mGBA',d,dirs_exist_ok=True)
 for src,t in [('roms/Pokemon Emerald Version(JP).gba','test.gba'),('dist/states/GBA/Pokemon Emerald Version(JP).ss1','state')]:shutil.copyfile(src,d/t)
 lua=Path('scripts/emerald_native.lua').read_text(encoding='utf8')
 driver="""
local tick,done=0,false
callbacks:add("frame",function()
 if done then return end
 tick=tick+1
 local f=assert(io.open(dir.."trace","a"))
 if tick==3 then
 f:write(tostring(emu:loadStateFile(dir.."state",0)),string.format(" %x %x %x %x",seed(),mons,throwBuffer,shakeFlag))
 elseif tick==INPUT_TICK then
 local g=advanceSeed(seed(),1200)
 while true do
 local r,i=g,0
 for k=1,4 do r=nextSeed(r) if r>>16>=32768 then break end i=i+1 end
 if i==4 then break end
 g=nextSeed(g)
 end
 local q=assert(io.open(dir.."request","w"))
 q:write(string.format("21 %d %d %d %d %d 4 %d 1 32768",g,read(enemy),emu:read16(mons+128),ids(),OFFSET,read(mons+164)&255)) q:close()
 end
 if stage==11 then emu:setKeys(tick%8==0 and 1 or 0) end
 if tick>INPUT_TICK+2 and (stage==17 or emu:read8(outcome)==7 or stage<0 or tick>6000) then
 f:write(" end "..stage.." outcome "..emu:read8(outcome))
 done=true
 local z=io.open(dir.."done","w") z:close() end
 f:close()
end)
"""
 # Allow the animation to finish in this isolated test only.
 (d/'Pilot.lua').write_text(f'local pilotDir=[[{d.as_posix()}/]] pilotDebug=true\n'+lua.replace("and emu.pilotPause then","and false then")+driver.replace("OFFSET",str(offset)).replace("INPUT_TICK",str(tick)),encoding='utf8')
 info=subprocess.STARTUPINFO(dwFlags=subprocess.STARTF_USESHOWWINDOW,wShowWindow=0)
 p=subprocess.Popen([str(d/'mGBA.exe'),'-C','fpsTarget=1800','-C','audioSync=0','-C','videoSync=0','test.gba'],cwd=d,startupinfo=info,env=dict(os.environ,PRP_SESSION=str(d),SDL_AUDIODRIVER='dummy'))
 try:
  for i in range(180):
   if (d/'done').exists():break
   time.sleep(.05)
  trace=(d/'trace').read_text()
  log=(d/'capture.tsv').read_text()
  print(trace,log)
  assert 'end 11 outcome 7' in trace and 'caught-keep' in log
  if offset==0 and tick in (8,60):
   assert 'breakout-restore' in log and 'retry' in log
 finally:p.kill();p.wait()
