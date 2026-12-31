import sys, tempfile, time
from pathlib import Path
from nds_bw_gift import (LAB, ROOT, FIXTURES, Image, Game, stage, find_rom, similar, measure)
from nds_bw_mushrooms import positioned, ACTORS
from nds_bw_route import DIST,require,CODES
import os,subprocess,json
code=sys.argv[1]
require(code in CODES and code[:3] in ('IRA','IRB'),'Expected Black or White')
require(sys.argv[3] in ('RouteField','RouteFungus','RouteWait','RouteAdvance'), 'Unknown lab binary')
wait=sys.argv[3] in ('RouteWait','RouteAdvance')
index=int(sys.argv[2])
require(0<=index<len(ACTORS),'Unknown actor')
actor=ACTORS[index]
template=index//2+1
dex=591 if template==3 else 590
version=5 if code.startswith('IRB') else 6
b=positioned((ROOT/('build/map336.sav' if template==1 else 'build/map132.sav')).read_bytes(),actor)
with tempfile.TemporaryDirectory(prefix='bw2-fungus-',dir=LAB) as td:
 d=Path(td)

 stage(d,find_rom(code,ROOT/'roms'),b,code,link_runtime=False)
 g=Game(d,code,58)
 try:
  g.connect()
  gear=Image.open(FIXTURES/('gear.png' if code.startswith('IRB') else 'gear-white.png')).convert('RGB')
  g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
  time.sleep(1);g.press(75);time.sleep(.8);g.press()
  time.sleep(4)
  if template==1:
   # On Route 6 the native house exit leaves HAKU facing down.
   # Wait for the turn to register even when multiple lab games are running.
   crop=(123,76,133,89)
   back=Image.open(ROOT/'assets/guides/IRBJ/static-0-3-1-590.png').convert('RGB').crop(crop)
   for _ in range(12):
    g.press(87)
    time.sleep(.75)
    if similar(g.shot().crop(crop),back):break
   else:raise RuntimeError('HAKU did not turn towards the target')
  image=g.shot().crop((0,0,256,192))
  g.press(80);time.sleep(.3)
  before=g.snapshot(7)
  require(before['party']=='-' and before==g.snapshot(7),'Not paused on field')
  step,dll=measure(g,before,version,template,dex,d/'expected.seed',3)
  try:
   subprocess.run([LAB/(sys.argv[3]+'.exe'),d.name,str(g.game_pid),str(template),str(step),'--starter5'],
     cwd=ROOT,env={**os.environ,'PATH':str(DIST)+os.pathsep+os.environ['PATH'],'PRP_FIELD_WAIT':str(int(wait))},
     creationflags=subprocess.CREATE_NO_WINDOW,timeout=55,check=True)
  except subprocess.SubprocessError:
   failure=LAB/'field-failures'/code
   failure.mkdir(parents=True,exist_ok=True)
   image.save(failure/f'{index}-{wait}.png')
   log=next((d/'test-profile').glob('*.log'),None)
   if log:(failure/f'{index}-{wait}.log').write_bytes(log.read_bytes())
   raise
  finally:
   trace=next((d/'test-profile').glob('*.log')).read_text('utf-8-sig').splitlines()
   print(code,index,trace,flush=True)
  after=g.snapshot(7)
  output=LAB/('field-wait' if wait else 'field')/code
  output.mkdir(exist_ok=True,parents=True)
  image.save(output/f'{index}.png')
  (output/f'{index}.json').write_text(json.dumps(dict(before=before,after=after,trace=trace,step=step),indent=2),encoding='utf8')
 finally:g.close()
