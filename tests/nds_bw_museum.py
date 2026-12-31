import argparse
import struct
from nds_acceptance import FOSSILS5
from pathlib import Path

from nds_bw_gift import (ROOT, LAB, FIXTURES, Image, Game, stage, find_rom, bw_haku, similar,
                         measure, confirm_gift, require, time, tempfile, binascii, hashlib)
ITEMS=(101,102,103,99,100,105,104,572,573)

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
def run(code,raw,dex):
 template=FOSSILS5.index(dex)
 version=5 if code.startswith('IRB') else 6
 with tempfile.TemporaryDirectory(prefix='bw2-museum-',dir=LAB) as td:
  d=Path(td)
  b=museum(bw_haku(raw),16,644,582,ITEMS[template])
  stage(d,find_rom(code,ROOT/'roms'),b,code)
  g=Game(d,code,58)
  try:
   g.connect()
   gear=Image.open(FIXTURES/('gear.png' if version==5 else 'gear-white.png')).convert('RGB')
   g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
   time.sleep(1);g.press(75);time.sleep(.8);g.press()
   time.sleep(4)
   for i,key in enumerate([87,87,87,87,68,68,68]+[74]*6):
    g.press(key)
    time.sleep(3 if i==0 else .8)
   ref=Image.open(FIXTURES/f'museum-{code[3]}-564.png').convert('RGB')
   def previous(im):
    region=im.crop((12,153,232,184))
    if code[3]=='F':return similar(region,ref)
    if code[3]=='I':
     def suffix(pic):
      text=pic.convert('L').point(lambda x:255 if x<170 else 0).getbbox()
      return pic.crop((text[2]-63,0,text[2],16)) if text and text[2]>=63 else None
     actual=suffix(region)
     return actual is not None and similar(actual,suffix(ref))
    return similar(region.crop((0,16,220,31)),ref.crop((0,16,220,31)))
   pages=[]
   for _ in range(15):
    im=g.shot()
    pages.append(im.crop((0,0,256,192)))
    if previous(im):break
    g.press()
    time.sleep(.9)

   if not previous(im):
    sheet=Image.new('RGB',(768,960))
    for n,page in enumerate(pages):
     sheet.paste(page,(256*(n%3),192*(n//3)))
    sheet.save(LAB/f'{code}-{dex}-museum-pages.png')
   require(previous(im),'wrong page')
   before=g.snapshot(6)
   step,dll=measure(g,before,version,template,dex,d/'expected.seed',1)
   confirm_gift(g,before,previous,dex,version,template,step,dll,[],1)
  except Exception:
   for log in (d/'test-profile').glob('*.log'):print(log.read_text('utf-8-sig')[-700:])
   raise
  finally:g.close()


if __name__ == '__main__':
 parser=argparse.ArgumentParser()
 parser.add_argument('dex',nargs='+',type=int,choices=FOSSILS5)
 parser.add_argument('--code',choices=['IR'+v+l for v in 'BA' for l in 'JODFIS'],default='IRBJ')
 args=parser.parse_args()
 raw=(ROOT/'work/pansage/before-gift.sav.bak').read_bytes()
 require(hashlib.sha256(raw).hexdigest()=='663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c','Wrong test save')
 failed=[]
 for dex in args.dex:
  try:run(args.code,raw,dex)
  except Exception as ex:
   print(args.code,dex,ex,flush=True)
   failed.append(dex)
 require(not failed,str(failed))
