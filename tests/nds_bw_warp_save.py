"""Create native NPC caches by walking through the corresponding exit in JP Black."""
import hashlib, sys, tempfile, time
from pathlib import Path
from nds_bw_gift import (LAB, ROOT, FIXTURES, Image, Game, stage, find_rom, similar, require)
import struct, binascii
from nds_haku import bw_haku
def battery():
 source=(ROOT/'work/pansage/before-gift.sav.bak').read_bytes()
 require(hashlib.sha256(source).hexdigest()=='663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c','Wrong battery')
 b=bytearray(bw_haku(source))
 for base in (0,0x24000):
  p=base+0x19500
  t=base+0x23f00
  if zone in (277,377):
   event=base+0x20100
   def event_crc():
    return binascii.crc_hqx(b[event:event+0x3ec],65535).to_bytes(2,'little')
   require(event_crc()==b[event+0x3ee:event+0x3f0]==b[t+90:t+92],'Unexpected event data')
   # Script 556, variable 40B6. After the summoning, before the first battle.
   # Script 752, variable 40CE = 3 after the shrine scene, before battling.
   var,value,flags=(0xb6,4,((617,True),(660,False),(661,False))) if zone==277 else (0xce,3,((749,True),(750,False)))
   if summon:value,flags=2,((749,True),(750,True))
   struct.pack_into('<H',b,event+2*var,value)
   for flag,hidden in flags:
    address=event+0x27c+flag//8
    mask=1<<(flag%8)
    b[address]=(b[address]&~mask)|(mask if hidden else 0)
   b[event+0x3ee:event+0x3f0]=b[t+90:t+92]=event_crc()
  for off,val in zip((128,134,142),(zone,x,y)):struct.pack_into('<H',b,p+off,val)
  for ptr in [p+158,t+56]:struct.pack_into('<H',b,ptr,binascii.crc_hqx(b[p:p+156],65535))
  struct.pack_into('<H',b,t+154,binascii.crc_hqx(b[t:t+140],65535))
 if zone==383:
  from nds_bw_shrine import summon_battery
  return summon_battery('Raikou',b)
 return b
code=sys.argv[2] if len(sys.argv)>2 else 'IRBJ'
zone=int(sys.argv[1])
summon=zone==377 and sys.argv[3:]==['summon']
require(code=='IRBJ' or code=='IRAJ' and zone in (212,277),'Unexpected fixture')
x,y,destination,path={
 383:(483,417,385,[87,87,85,83,83,83,74,74,74]),
 377:(4,8,376,[83,83,83,85,83,83,83,74,74,74]),
 212:(8,24,213,[68,68,85,83,83,83,74,74,74]),
 277:(24,9,278,[87,87,85,83,83,83,74,74,74]),
 132:(4,2,355,[87]*6+[85,83,83,83,74,74,74]),
 336:(5,8,331,[83]*3+[85,83,83,83,74,74,74]),
 159:(4,2,158,[87,87,87,85,83,83,83,74,74,74]),
 155:(107,28,156,[87,87,85,83,83,83,74,74,74]),
 226:(5,12,229,[87,87,85,83,83,83,74,74,74]),
 334:(17,13,335,[87,87,85,83,83,83,74,74,74]),
 233:(62,22,234,[87,85,83,83,83,74,74,74]),
 152:(53,12,153,[65,65,85,83,83,83,74,74,74]),
 236:(8,2,237,[87,87,85,83,83,83,74,74,74]),
 181:(6,2,182,[87,87,85,83,83,83,74,74,74]),
 384:(20,4,263,[87,87,85,83,83,83,74,74,74]),
}[zone]
with tempfile.TemporaryDirectory(prefix='bw2-fungus-',dir=LAB) as td:
 d=Path(td)
 b=battery()
 stage(d,find_rom(code,ROOT/'roms'),b,code,link_runtime=False)
 config=d/'melonDS.toml'
 config.write_text(config.read_text(encoding='utf8').replace('A = 74','X = 85\nA = 74'),encoding='utf8')
 g=Game(d,code,58,friday=zone==152)
 try:
  g.connect()
  gear=Image.open(FIXTURES/('gear.png' if code.startswith('IRB') else 'gear-white.png')).convert('RGB')
  g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
  time.sleep(1);g.press(75);time.sleep(.8);g.press()
  time.sleep(4)
  for i,key in enumerate([0]+path):
   if key:g.press(key)
   time.sleep(3 if i<=3 else 1.4)
   g.shot().save(LAB/f'warp-{zone}-{i}.png')
  time.sleep(10)
  data=(d/f'{code}.sav').read_bytes()
  require(data!=b and len(data)==524288,'No new in-game save')
  for base in (0,0x24000):
   require(struct.unpack_from('<H',data,base+0x19580)[0]==destination,'Wrong exit')
   require(binascii.crc_hqx(data[base+0x1e200:base+0x1f600],65535)==struct.unpack_from('<H',data,base+0x1f602)[0],'Bad map block')
  print(len(data),data[0x19580:0x19590].hex())
  suffix='-white' if code=='IRAJ' else ''
  if zone==277:suffix+='-before'
  if summon:suffix+='-summon'
  (ROOT/f'build/map{zone}{suffix}.sav').write_bytes(data)
 finally:g.close();time.sleep(1)
