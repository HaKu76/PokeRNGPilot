from nds_lab_storage import lab_runtime
import sys, tempfile, time
from pathlib import Path
from nds_bw_gift import (LAB, ROOT, FIXTURES, Image, Game, stage, find_rom, similar, measure)
from nds_bw_mushrooms import positioned, ACTORS
from nds_bw_route import require,CODES
import os,subprocess,json
code=sys.argv[1]
require(code in CODES and code[:3] in ('IRA','IRB'),'Expected Black or White')
castle=sys.argv[3]=='RouteCastle'
summon=sys.argv[3]=='RouteShrine' and len(sys.argv)>4
require(castle or sys.argv[3] in ('RouteField','RouteFungus','RouteWait','RouteAdvance','RouteInspect','RouteSite','RouteCryBW','RouteCave','RouteIsland','RouteTower','RouteShrine','RouteForest','RouteDesert','RouteSand'), 'Unknown lab binary')
wait=sys.argv[3] in ('RouteWait','RouteAdvance','RouteInspect','RouteSite')
index=int(sys.argv[2])
version=5 if code.startswith('IRB') else 6
cry=castle or sys.argv[3] in ('RouteCryBW','RouteCave','RouteIsland','RouteTower','RouteShrine','RouteForest','RouteDesert','RouteSand')
desert=sys.argv[3] in ('RouteDesert','RouteSand')
if desert:wait=sys.argv[3]=='RouteSand'
if cry:
 from nds_bw_encounters import positioned as at_actor
 dex=555 if desert else index
 category,template,source={571:(5,1,383),645:(4,5,377),643:(4,3,212),644:(4,4,212),555:(3,4,159),518:(3,0,152),494:(5,0,236),646:(4,6,233),637:(3,5,181),638:(4,0,334),639:(4,1,226),640:(4,2,155)}[dex]
 if dex in (643,644):
  require(dex==638+version,'Wrong dragon for version')
  if dex==644:source='212-white'
 if castle:
  require(dex in (643,644),'Wrong castle encounter')
  source='277-before' if dex==643 else '277-white-before'
 b=at_actor((ROOT/f'build/map{source}.sav').read_bytes(),dex,index if desert else None,castle=castle)
 if summon:
  require(dex==645,'Unexpected summon target')
  from nds_bw_shrine import summon_battery
  team=sys.argv[4]
  require(team in ('Foreign','Black' if version==5 else 'White'),'Wrong shrine pair')
  b=summon_battery(team)
else:
 category=3
 require(0<=index<len(ACTORS),'Unknown actor')
 actor=ACTORS[index]
 template=index//2+1
 dex=591 if template==3 else 590
 b=positioned((ROOT/('build/map336.sav' if template==1 else 'build/map132.sav')).read_bytes(),actor)
planned=os.environ.get('PRP_BW_FIELD_PLAN')=='1'
with tempfile.TemporaryDirectory(prefix='bw2-fungus-',dir=LAB) as td:
 d=Path(td)

 stage(d,find_rom(code,ROOT/'roms'),b,code,link_runtime=False)
 if planned:
  from nds_bw2_boot import plan
  from nds_acceptance import ROUTES,check_launch5,field_record
  require((cry or index in (0,2,4)) and not (castle or summon or wait) and (not desert or index==0),'Expected ordinary BW dialogue')
  scene=f'static-0-{category}-{template}-{dex}'
  routes=json.loads(ROUTES.read_text('utf8'))
  original=routes[code+'/'+scene]
  hw=next(v['launch']['hardware'] for k,v in routes.items() if k.startswith(code+'/') and 'launch' in v)
  plan(d,code,category,template,dex,day='2026-01-02' if dex==518 else '2026-01-01',item=dict(original,pid_advances=original["pid_advances"]+original["offset"]),hardware=hw)
 drive=planned and dex==518 and os.getenv('PRP_DREAM_DRIVE')=='1'
 fungus=planned and not cry
 runner='RouteFungusPlan.exe' if fungus else 'RouteDream.exe' if drive else 'RouteBwFieldPlan.exe'
 g=Game(d,code,58,friday=dex==518,launcher=LAB/runner if planned else None)
 try:
  g.connect()
  gear=Image.open(FIXTURES/('gear.png' if code.startswith('IRB') else 'gear-white.png')).convert('RGB')
  g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
  time.sleep(1);g.press(75);time.sleep(.8);g.press()
  timed=planned and dex in (518,571,643,644,645)
  if planned and desert:
   from nds_bw_museum_steps import MuseumSteps
   with MuseumSteps(g) as controls:
    controls.target()
    controls.step(360)
    ref=Image.open(ROOT/f'assets/guides/{code}/{scene}.png')
    def mask(im):
     return im.crop((10,150,236,184)).convert('RGB').getchannel('B').point(lambda v:255 if v>200 else 0).tobytes()
    expected=mask(ref)
    goal=original['input_frame']
    controls.send(4)
    trials=[]
    # Waiting alone repeats the same sand sequence. Turn in place before
    # speaking to vary the calls while keeping the original PID and IVs.
    for turns in range(4):
     if turns:
      controls.send(6)
      for _ in range(turns):
       controls.tap(16,16)
       controls.tap(64,16)
     for _ in range(7):
      controls.tap(1,100)
      if sum(a!=b for a,b in zip(expected,mask(controls.shot())))<=10:break
     else:raise RuntimeError('Last statue dialogue not reached')
     for _ in range(200):
      current=controls.pid_frame()
      if current>=goal:break
      controls.step(1 if goal-current<=24 else min(60,(goal-current)//5))
     trials.append(current)
     if current==goal:break
    require(current==goal,f'Sand skipped {goal}, observed {trials}')
    candidate=controls.shot()
    require(sum(a!=b for a,b in zip(expected,mask(candidate)))<=10,'Statue dialogue changed')
    controls.stay_paused=True
   timed=True
  elif fungus:
   from nds_bw_museum_steps import MuseumSteps
   with MuseumSteps(g) as controls:
    controls.target()
    controls.step(360)
    # NPCs can consume multiple calls on one tick. Vary the turn, never the chosen PID.
    crop=(123,76,133,89)
    back=Image.open(ROOT/f'assets/guides/{code}/{scene}.png').convert('RGB').crop(crop)
    def facing():
     return similar(controls.shot().crop(crop),back)
    if template==1:
     controls.send(4)
     goal=original['input_frame']
     for turn in (100,110,125,140,150,160,175,190,210,240):
      if turn!=100:controls.send(6)
      controls.step(turn)
      controls.tap(64,28)
      if not facing():continue
      for _ in range(600):
       frame=controls.pid_frame()
       if frame>=goal:break
       controls.step(1 if goal-frame<=3 else 6)
      if frame==goal:break
     else:raise RuntimeError(f'Could not face target at {goal}')
    else:
     for _ in range(100):
      if facing():break
      controls.step(3)
     else:raise RuntimeError('Season overlay or wrong facing')
     # The season fade may still lock input for several ticks after HAKU appears.
     if code=='IRBD' and template==2:
      controls.step(24)
      require(facing(),'Unexpected movement during season transition')
    candidate=controls.shot()
    controls.stay_paused=True
   timed=True
  elif timed:
   from nds_bw_museum_steps import MuseumSteps
   with MuseumSteps(g) as controls:
    controls.target()
    goal=original['input_frame']
    controls.step(140)
    if dex!=518:
     # Let the season transition finish before moving up one tile.
     controls.step(340)
     controls.step(12,64)
     controls.step(360 if dex==571 else 36)
    ref_image=Image.open(ROOT/f'assets/guides/{code}/{scene}.png').convert('RGB')
    trials=[]
    current=controls.pid_frame()
    if drive:
     # The seasonal title can already expose the field map and PID stream.
     area=(10,8,246,128)
     ref=Image.open(ROOT/f'assets/guides/{code}/{scene}.png').convert('RGB').crop(area)
     for _ in range(80):
      if similar(controls.shot().crop(area),ref):break
      controls.step(6)
     else:raise RuntimeError('Field obscured by season or menu')
     floor=max(goal-original['pid_advances'],goal-6)
     for _ in range(350):
      if controls.pid_frame()>=floor:break
      controls.step(6)
     candidate=controls.shot()
     controls.stay_paused=True
    for _ in range(0 if drive else 300):
     current=controls.pid_frame()
     if current>goal:break
     if current>=goal-4 and (not trials or trials[-1][0]!=current or dex==645 and len(trials)<24):
      if not trials:controls.send(4)
      controls.send(5)
      controls.tap(1,140)
      seen=controls.pid_frame()
      trials.append((current,seen))
      candidate=controls.shot()
      box=(10,150,236,184)
      def text_mask(image):
       return image.crop(box).getchannel('B').point(lambda value:255 if value>200 else 0).tobytes()
      prompt=(sum(x!=y for x,y in zip(text_mask(candidate),text_mask(ref_image)))<=10
              if dex==571 else similar(candidate.crop(box),ref_image.crop(box)))
      if seen==goal and prompt:
       controls.stay_paused=True
       break
      controls.send(7)
     controls.step(6)
    if not getattr(controls,'stay_paused',False):
     controls.shot().save(LAB/f'{code}-{dex}-approach.png')
     if trials:candidate.save(LAB/f'{code}-{dex}-dialogue.png')
    require(getattr(controls,'stay_paused',False),f'No exact cry frame {goal}, last {current}, trials {trials}')
  else:
   time.sleep(4)
  if dex==571 and os.getenv('PRP_FOREST_PROBE'):
   for i,key in enumerate((0,87,0,0,74,0,74,74)):
    if key:g.press(key)
    time.sleep(2)
    g.shot().save(LAB/f'{code}-forest-{i}.png')
   sys.exit(0)
  if not timed and dex in (643,644,645):
   g.press(87);time.sleep(1.5)
  if summon:
   for i in range(9):
    if i:g.press()
    time.sleep(1.8)
    g.shot().save(LAB/f'{code}-shrine-{team}-{i}.png')
   if team=='Foreign':sys.exit(0)
   g.press(87);time.sleep(1)
  if dex in (643,644) and os.getenv("PRP_TOWER_PROBE")=="1":
   for i,key in enumerate((0,87,74,74,74)):
    if key:g.press(key)
    time.sleep(2)
    g.shot().save(LAB/f'{code}-tower-{i}.png')
   sys.exit(0)
  if desert and not timed:
   ref=ROOT/f'assets/guides/{code}/static-0-3-4-555.png'
   def letters(im):
    return im.crop((10,150,236,184)).convert('RGB').getchannel('B').point(lambda v:255 if v>200 else 0).tobytes()
   expected=letters(Image.open(ref)) if ref.exists() else None
   for i in range(7 if expected else int(os.getenv('PRP_DESERT_PAGES','4'))):
    g.press()
    time.sleep(1.8)
    top=g.shot().crop((0,0,256,192))
    if expected and sum(a!=b for a,b in zip(expected,letters(top)))<=10:break
    if not expected:top.save(LAB/f'{code}-desert-{i}.png')
   else:require(not expected,'Last statue dialogue not reached')
  elif dex==571 and not timed:
   g.press(87);time.sleep(4)
   g.press();time.sleep(4)
  elif cry and not timed:
   top=6 if dex in (637,646) else 150
   def at_prompt():
    hist=g.shot().crop((8,top,233,top+31)).convert('L').histogram()
    return sum(hist[220:])>=5400 and sum(hist[:150])>=20
   for _ in range(5):
    if at_prompt():break
    g.press()
    time.sleep(3 if dex in (643,644) else 1.8)
   require(at_prompt(),'No cry text')
   time.sleep(.6)
  elif template==1 and not timed:
   # On Route 6 the native house exit leaves HAKU facing down.
   # Wait for the turn to register even when multiple lab games are running.
   crop=(123,76,133,89)
   suffix='-alternate' if index==1 else ''
   back=Image.open(ROOT/f'assets/guides/IRBJ/static-0-3-1-590{suffix}.png').convert('RGB').crop(crop)
   for _ in range(12):
    g.press(87)
    time.sleep(.75)
    if similar(g.shot().crop(crop),back):break
   else:raise RuntimeError('HAKU did not turn towards the target')
  image=candidate if timed else g.shot().crop((0,0,256,192))
  if not timed:g.press(80);time.sleep(.3)
  before=g.snapshot(7)
  require(before['party']=='-' and before==g.snapshot(7),'Not paused on field')
  step,dll=measure(g,before,version,template,dex,d/'expected.seed',category)
  if planned:
   extra=original['input_frame']-before['frame'] if drive or fungus else 0
   if drive or fungus:
    require(0<=extra<100 and before['trainer']==original['tid']+(original['sid']<<16) and step+extra==original['pid_advances'],'Unexpected field start')
    os.environ['PRP_DREAM_WAIT']=str(extra)
   else:require(before['frame']==original['input_frame'] and before['seed']==original['seed_at_input']
           and before['trainer']==original['tid']+(original['sid']<<16) and step==original['pid_advances'],
           f"Wrong field start {before}, expected {original['input_frame']}")
   launch=dict(hardware=(d/'test.boot').read_text().splitlines(),
               selection=(d/'test-profile/boot.txt').read_text('utf-8-sig').splitlines()[-1])
   check_launch5(dll,code,version,dict(original,launch=launch,input_frame=original["target_frame"]))
  probe=os.getenv('PRP_DESERT_PROBE')=='1'
  if fungus:guide=ROOT/f'assets/guides/{code}/{scene}.png'
  if cry and not probe:
   suffix='-alternate' if castle else ''
   guide=ROOT/f'assets/guides/{code}/static-0-{category}-{template}-{dex}{suffix}.png'
   if not guide.exists():image.save(guide)
  try:
   subprocess.run([LAB/(runner if planned else sys.argv[3]+'.exe'),d.name,str(g.game_pid),str(template),str(step),'--starter5'],
     cwd=ROOT,env={**os.environ,'PATH':str(lab_runtime())+os.pathsep+os.environ['PATH'],
                   'PRP_FIELD_CATEGORY':str(category),'PRP_FIELD_SITE':str(2 if castle else 1 if cry else index%2+1),'PRP_FIELD_WAIT':str(int(wait))},
     creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS,timeout=55,check=True)
  except subprocess.SubprocessError:
   failure=LAB/'field-failures'/code
   failure.mkdir(parents=True,exist_ok=True)
   image.save(failure/f'{index}-{wait}.png')
   log=next((d/'test-profile').glob('*.log'),None)
   if log:(failure/f'{index}-{wait}.log').write_bytes(log.read_bytes())
   raise
  finally:
   diagnostics=d/'test-profile'/'battle.txt'
   if diagnostics.exists():
    diag=LAB/'field-diagnostics'/code
    diag.mkdir(parents=True,exist_ok=True)
    (diag/f'{index}-{before["frame"]}.txt').write_bytes(diagnostics.read_bytes())
   trace=next((d/'test-profile').glob('*.log')).read_text('utf-8-sig').splitlines()
   print(code,index,trace,flush=True)
  if probe:
   output=LAB/'desert-probe'/code
   output.mkdir(exist_ok=True,parents=True)
   (output/f'{index}.json').write_text(json.dumps(dict(before=before,trace=trace,step=step),indent=2),encoding='utf8')
   sys.exit(0)
  after=g.snapshot(7)
  if planned:
   raw=dict(before=before,after=after,trace=trace,step=step)
   observation=field_record(scene,raw,guide.read_bytes(),extra)
   require(all(observation[k]==original[k] for k in ('pid','party_ivs','input_frame','initial_seed','seed_at_input')),
           'Planned BW field result mismatch')
   output=LAB/('dream-drive' if drive else 'planned-bw-field')/code
   output.mkdir(parents=True,exist_ok=True)
   image.save(output/(scene+'.png'))
   (output/(scene+'.json')).write_text(json.dumps(dict(launch,observation=raw),indent=2))
   sys.exit(0)
  output=LAB/('summon' if summon else 'castle' if castle else 'desert-wait' if desert and wait else 'desert' if desert else 'cry' if cry else 'field-wait' if wait else 'field')/code
  output.mkdir(exist_ok=True,parents=True)
  if desert and not wait and index==0:image.save(guide)
  if dex in (571,643,644):image.save(guide)
  image.save(output/f'{index}.png')
  (output/f'{index}.json').write_text(json.dumps(dict(before=before,after=after,trace=trace,step=step),indent=2),encoding='utf8')
 finally:g.close()
