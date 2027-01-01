import os,sys,subprocess as sp,time,shutil,tempfile
from pathlib import Path
if __name__ != "__main__" or not __debug__:
 raise SystemExit("Run directly with python -B tests/ctr_control.py, assertions required")
root=Path.cwd()
lab=root/'work/tf-lab/Azahar'
sys.path.insert(0,str(lab/'scripting'))
from AzaharRPC import AzaharRPC
assert 'azahar.exe' not in sp.check_output(['tasklist','/FI','IMAGENAME eq azahar.exe']).decode(errors='ignore').lower()
assert not list((lab/'user/states').glob('*.cst'))
ini=(lab/'user/config/qt-config.ini').read_text(encoding='utf-8-sig').replace(chr(92)*2,'/')
for key in ('sdmc','nand'):
 assert f'{key}_directory={lab.as_posix()}/user/{key}/' in ini
plugin=lab/'plugins/generic/prppilot.dll'
assert not plugin.exists()
shutil.copyfile('work/menu-build/Release/generic/prppilot.dll',plugin)
try:
 for title,addr in [('00055e00',0x8c52848),('00164800',0x33195b88+2496)]:
  rom,=(root/'dist/saves/3DS/Azahar/user/sdmc/Nintendo 3DS').glob(f'*/*/title/00040000/{title}/content/00000000.app')
  with tempfile.TemporaryDirectory(dir=root/'work') as session:
   d=Path(session)
   proc=sp.Popen([lab/'azahar.exe',rom],cwd=lab,env=dict(os.environ,PRP_SESSION=session,PRP_AZAHAR='1',QT_QPA_GENERIC_PLUGINS='prppilot'),creationflags=sp.CREATE_NO_WINDOW,startupinfo=sp.STARTUPINFO(dwFlags=1,wShowWindow=0))
   try:
    time.sleep(6)
    rpc=AzaharRPC(timeout=.4,retries=1)
    def index():return int.from_bytes(rpc.read_memory(addr,4),'little')
    def send(op):
     key=str(time.monotonic_ns())
     (d/'tmp').write_text(key+' '+op)
     (d/'tmp').rename(d/'frame.request')
     for _ in range(100):
      time.sleep(.02)
      if (d/'frame.reply').exists():
       reply=(d/'frame.reply').read_text().split()
       if reply[0]==key:
        assert reply[1]!='rejected',op
        return
     raise TimeoutError(op)
    print(title,index(),flush=True)
    rpc.timeout=3
    assert rpc.save_screenshot(root/f'work/{title}-before.png',1)
    send('pause');time.sleep(.3)
    a=index();time.sleep(.3);assert index()==a
    print('paused',a,flush=True)
    rpc.set_input(buttons=('DOWN',))
    for i in range(4):send('step');time.sleep(.07);print('step',index(),flush=True)
    rpc.set_input()
    send('resume');time.sleep(.5);print('resume',index(),flush=True)
    assert rpc.save_screenshot(root/f'work/{title}-after.png',1)
    assert rpc.save_state(0);time.sleep(2)
    assert rpc.load_state(0);time.sleep(1)
    print('reconnected',index(),flush=True)
   finally:
    proc.terminate();proc.wait()
    state=lab/'user/states'/f'00040000{title.upper()}.00.cst'
    if state.is_file():state.unlink()
finally:plugin.unlink()
