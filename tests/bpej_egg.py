"""Optional BPEJ integration fixture: Blaziken and Ditto at the daycare counter."""
from pathlib import Path
import shutil, subprocess, os, tempfile
with tempfile.TemporaryDirectory(dir='work') as tmp:
 d=Path(tmp).resolve()
 shutil.copytree('dist/mGBA',d,dirs_exist_ok=True)
 for src,t in [('roms/Pokemon Emerald Version(JP).gba','test.gba'),('dist/states/GBA/Pokemon Emerald Version(JP).ss1','state')]:shutil.copyfile(src,d/t)
 lua=Path('scripts/emerald_native.lua').read_text(encoding='utf8')
 driver="""
local tick=0
callbacks:add("frame",function()
 tick=tick+1
 if tick==3 then assert(emu:loadStateFile(dir.."state",0)) end
end)
"""
 (d/'Pilot.lua').write_text(f'local pilotDir=[[{d.as_posix()}/]]\n'+lua+driver,encoding='utf8')
 info=subprocess.STARTUPINFO(dwFlags=subprocess.STARTF_USESHOWWINDOW,wShowWindow=0)
 p=subprocess.Popen([str(d/'mGBA.exe'),'-C','fpsTarget=1800','-C','audioSync=0','-C','videoSync=0','test.gba'],cwd=d,startupinfo=info,env=dict(os.environ,PRP_SESSION=str(d),SDL_AUDIODRIVER='dummy'))
 try:
  subprocess.run(['powershell.exe','-NoProfile','-File','tests/bpej-egg.ps1',str(d)],check=True)
 finally:p.kill();p.wait()
