"""BW Nacrene fossils.

Build RouteMuseum and RouteMuseumPlan with nds-static-route.ps1 -BuildOnly
before running python -B tests/nds_bw_museum.py --planned --code IRBJ 140.
Planned runs must match the original PID frame, PID and IVs in nds-routes.json.
For B2/W2 build RouteFossil2 for observations, then RouteFossil2Plan after
registering the measured offsets. Keep the two runners separate during collection.
"""
import argparse
import struct
from pathlib import Path
from nds_acceptance import FOSSILS5
from nds_bw_route import match, load
from nds_bw_checkpoint import save_checkpoint

from nds_bw_gift import (ROOT, LAB, FIXTURES, Image, Game, stage, find_rom, bw_haku, similar,
                         measure, prepare_plan, confirm_gift, require, time, tempfile, binascii, hashlib)
from nds_bw_museum_steps import MuseumSteps
ITEMS=(101,102,103,99,100,105,104,572,573)

def gear_page(screen, reference):
 # The two prompts have identical borders. Require the localized question
 # and the Yes/No box before sending either key.
 return (match(screen,reference,(9,147,250,151),15)
         and match(screen,reference,(248,103,252,136),15)
         and match(screen,reference,(9,153,232,183),12))

def disable_gear(controls, guide):
 communication=load(guide/'communication.png')
 off=load(guide/'cgear.png')
 for attempt in range(3):
  page=controls.shot()
  require(gear_page(page,communication),"Expected first communication question")
  controls.tap(2,36)  # B chooses No. Do not send A until the question changes.
  for _ in range(12):
   page=controls.shot()
   if gear_page(page,off):
    # The glyphs are visible a few ticks before the question accepts A.
    # Confirm while the same localized prompt is still open.
    controls.step(36)
    require(gear_page(controls.shot(),off),"Lost C-Gear off question")
    return
   controls.step(4)
 raise RuntimeError("C-Gear off question did not appear")

def scientist_arrow(image):
 # Dark, bobbing arrow on the scientist's white text box. The later receipt
 # uses a white arrow on black, even while the player is in the same place.
 return (min(image.getpixel((9,159)))>230 and
         any(sum(image.crop((240,y,248,y+5)).convert('L').histogram()[:135])>=24
             for y in range(173,182)))

def museum(raw,m,x,y,item):
 b=bytearray(raw)
 def crc(pos,n):return binascii.crc_hqx(b[pos:pos+n],65535)
 for base in [0,0x24000]:
  p=base+0x19500
  t=base+0x23f00
  assert crc(p,156)==struct.unpack_from('<H',b,p+158)[0]
  inv=base+0x18400
  assert not any(b[inv+72:inv+76])
  struct.pack_into('<HH',b,inv+72,item,1)
  for pos in [inv+0x9c2,t+50]:struct.pack_into('<H',b,pos,crc(inv,0x9c0))
  for offset,value in [(128,m),(134,x),(142,y)]:
   struct.pack_into('<H',b,p+offset,value)
  for pos in [p+158,t+56]:struct.pack_into('<H',b,pos,crc(p,156))
  struct.pack_into('<H',b,t+154,crc(t,140))
 return bytes(b)
def run(code,raw,dex,planned=False):
 template=FOSSILS5.index(dex)
 version={"IRB":5,"IRA":6,"IRE":7,"IRD":8}[code[:3]]
 sequel=version>=7
 party_slot={7:5,8:4}.get(version,6)
 with tempfile.TemporaryDirectory(prefix='bw2-museum-',dir=LAB) as td:
  d=Path(td)
  if sequel:
   from nds_bw2_museum import prepare,rom_for
   b=prepare(code,dex)
   stage(d,rom_for(code,int(code.endswith("J"))),b,code,jit=True)
  else:
   b=museum(bw_haku(raw),16,644,582,ITEMS[template])
   stage(d,find_rom(code,ROOT/'roms'),b,code)
  if planned:
   if sequel:
    from nds_bw2_boot import plan
    plan(d,code,1,template,dex)
   else:
    prepare_plan(d,code,dex,category=1,slot=template)
  from nds_bw_gift import fossil_runner
  launcher=fossil_runner(planned) if sequel else 'RouteMuseumPlan.exe'
  g=Game(d,code,58,launcher=LAB/launcher if planned else None)
  try:
   g.connect()
   guide=ROOT/'assets/guides'/code
   for name in (('communication',) if sequel else ('communication','cgear')):
    # Japanese saves may use kanji or kana. Wait for the prompt AND the
    # button border. Never skip with A once the first box is visible.
    ref=load(guide/(name+'.png'))
    for _ in range(140):
     pic=g.shot()
     if match(pic,ref,(9,147,250,151),15):
      if (gear_page(pic,ref) if sequel else match(pic,ref,(248,103,252,136),15)):break
     elif name=='communication':
      g.press()
    else:raise TimeoutError(name)
    if name=='communication' and not sequel:
     g.press(75)
     time.sleep(.45)
   ref=Image.open(FIXTURES/f'museum-{code[3]}-564.png').convert('RGB')
   def offer(im):
    region=im.crop((12,153,232,184))
    if code[3]=='F':return similar(region,ref)
    if code[3]=='I':
     def suffix(pic):
      text=pic.convert('L').point(lambda x:255 if x<170 else 0).getbbox()
      return pic.crop((text[2]-63,0,text[2],16)) if text and text[2]>=63 else None
     actual=suffix(region)
     return actual is not None and similar(actual,suffix(ref))
    return similar(region.crop((0,16,220,31)),ref.crop((0,16,220,31)))
   def previous(im):
    return offer(im) and (not sequel or scientist_arrow(im))
   pages=[]
   saved=None
   with MuseumSteps(g) as controls:
    if sequel:disable_gear(controls,guide)
    controls.approach(planned)
    for _ in range(24):
     im=controls.shot()
     pages.append(im)
     if offer(im):
      controls.step(20)
      im=controls.shot()
      break
     controls.tap(1,60)
    if sequel and offer(im):
     for _ in range(12):
      if previous(im):break
      controls.step(4)
      im=controls.shot()
     require(previous(im),'Scientist dialogue not ready')
     # Leaving this context resumes uncapped emulation. Keep the party
     # snapshot and Slot 8 save on the same paused tick, before that happens.
     before=g.snapshot(party_slot)
     require(before['party']=='-', 'Expected an empty fossil party slot')
     saved=save_checkpoint(g,previous)

   if not previous(im):
    sheet=Image.new('RGB',(768,1536))
    for n,page in enumerate(pages):
     sheet.paste(page,(256*(n%3),192*(n//3)))
    sheet.save(LAB/f'{code}-{dex}-museum-pages.png')
   require(previous(im),'wrong page')
   if not sequel:before=g.snapshot(party_slot)
   else:require(saved is not None,"Missing paused museum checkpoint")
   step,dll=measure(g,before,version,template,dex,d/'expected.seed',1)
   if planned:
    require(step==int((d/'expected.plan').read_text().splitlines()[2]),'Planned PID frame missed')
   require((d/f'{code}.sav').read_bytes()==b,'Unexpected battery change')
   confirm_gift(g,before,previous,dex,version,template,step,dll,[],1,party_slot,saved=saved)
   require((d/f'{code}.sav').read_bytes()==b,'Unexpected battery change after pickup')
  except Exception:
   for log in (d/'test-profile').glob('*.log'):print(log.read_text('utf-8-sig')[-700:])
   raise
  finally:g.close()


if __name__ == '__main__':
 parser=argparse.ArgumentParser()
 parser.add_argument('--planned',action='store_true')
 parser.add_argument('dex',nargs='+',type=int,choices=FOSSILS5)
 parser.add_argument('--code',choices=['IR'+v+l for v in 'BAED' for l in 'JODFIS'],default='IRBJ')
 args=parser.parse_args()
 raw=None
 if args.code[2] in 'AB':
  raw=(ROOT/'work/pansage/before-gift.sav.bak').read_bytes()
  require(hashlib.sha256(raw).hexdigest()=='663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c','Wrong test save')
 failed=[]
 for dex in args.dex:
  import shutil
  require(shutil.disk_usage(LAB).free>8.5*1024**3,'Not enough free space')
  try:run(args.code,raw,dex,args.planned)
  except Exception as ex:
   print(args.code,dex,ex,flush=True)
   failed.append(dex)
 require(not failed,str(failed))
