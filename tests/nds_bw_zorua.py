import sys, tempfile, time
from pathlib import Path
from nds_bw_gift import (LAB, ROOT, FIXTURES, Image, Game, stage, find_rom, similar, measure, confirm_gift)
from nds_bw_castelia import battery
code=sys.argv[1]
with tempfile.TemporaryDirectory(prefix='bw2-castelia-',dir=LAB) as td:
 d=Path(td)
 b=battery()
 stage(d,find_rom(code,ROOT/'roms'),b,code,link_runtime=True)
 g=Game(d,code,58)
 try:
  g.connect()
  gear=Image.open(FIXTURES/('gear.png' if code.startswith('IRB') else 'gear-white.png')).convert('RGB')
  g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
  time.sleep(1);g.press(75);time.sleep(.8);g.press()
  time.sleep(4)
  ref=Image.open(FIXTURES/'castelia-bag.png').convert('RGB')
  for i,key in enumerate([68,68,87,87,87,87,87,65,65,65,87,87]+[74]*25):
   g.press(key)
   time.sleep(3 if i==0 else .9)
   if i>=15 and similar(g.shot().crop((0,192,40,260)),ref.crop((0,192,40,260))):break
  else:raise RuntimeError("bag")
  for _ in range(3):
   g.press(83)
   time.sleep(.8)
  previous=g.shot().crop((40,20,215,93))
  before=g.snapshot(6)
  version=5 if code.startswith('IRB') else 6
  step,dll=measure(g,before,version,10,570,d/'expected.seed')
  confirm_gift(g,before,lambda im:similar(im.crop((40,20,215,93)),previous),570,version,10,step,dll,[])
 except Exception:
  for log in (d/'test-profile').glob('*.log'):print(log.read_text('utf-8-sig')[-1000:])
  raise
 finally:g.close()
