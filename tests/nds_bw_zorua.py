import sys, tempfile, time
from pathlib import Path
from nds_bw_gift import (LAB, ROOT, FIXTURES, Image, extra_game, stage, find_rom, similar, measure, confirm_gift)
from nds_bw_castelia import battery
def approach(game):
 from nds_bw_museum_steps import MuseumSteps
 with MuseumSteps(game) as controls:
  goal=controls.target()
  controls.step(470)
  controls.send(4)
  # Calibrate the route from the street to the lobby before committing to a dialogue.
  start=controls.pid_frame()
  delay=0
  attempts=[]
  for trial in range(10):
   if trial:
    controls.send(6)
   for offset in range(0,delay,600):
    controls.step(min(delay-offset,600))
   street=controls.pid_frame()
   for i,mask in enumerate((16,16,64,64,64,64,64,32,32,32,64,64)):
    controls.step(8,mask)
    controls.step(215 if i==0 else 22)
   lobby=controls.pid_frame()
   controls.tap(1,120)
   seen=controls.pid_frame()
   attempts.append((delay,street,lobby,seen))
   print(game.code,'Castelia',goal,attempts[-1],flush=True)
   if seen==goal:
    return
   if not trial:
    controls.shot().save(LAB/f'{game.code}-castelia-arrival.png')
   rate=(street-start)/delay if delay and street>start else .45
   delay=max(0,delay+round((goal-seen)/rate))
   if delay in {t[0] for t in attempts}:
    delay+=trial+1
  raise RuntimeError(f'Castelia missed {goal}: {attempts}')


code=sys.argv[1]
with tempfile.TemporaryDirectory(prefix='bw2-castelia-',dir=LAB) as td:
 d=Path(td)
 b=battery()
 stage(d,find_rom(code,ROOT/'roms'),b,code,link_runtime=False)
 g=extra_game(d,code,570,10)
 try:
  g.connect()
  gear=Image.open(FIXTURES/('gear.png' if code.startswith('IRB') else 'gear-white.png')).convert('RGB')
  g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
  time.sleep(1);g.press(75);time.sleep(.8);g.press()
  timed=(d/'expected.plan').exists()
  if timed:approach(g)
  else:time.sleep(4)
  ref=Image.open(FIXTURES/'castelia-bag.png').convert('RGB')
  for i,key in enumerate(([] if timed else [68,68,87,87,87,87,87,65,65,65,87,87])+[74]*25):
   g.press(key)
   time.sleep(3 if i==0 else .9)
   if i>=(0 if timed else 15) and similar(g.shot().crop((0,192,40,260)),ref.crop((0,192,40,260))):break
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
