"""Run the Route 18 Egg or the bridge purchase on an isolated BW copy."""
import binascii
import os
from pathlib import Path
import struct
import sys
import tempfile
import time

from nds_bw_gift import LAB, ROOT, FIXTURES, Image, Game, stage, find_rom, similar, measure, confirm_gift
from nds_bw_route import require, CODES
from nds_haku import bw_haku


def battery(egg):
    source = ROOT/('work/pansage/before-gift.sav.bak' if egg else 'build/map384.sav')
    data = bytearray(bw_haku(source.read_bytes()))
    def crc(pos, length):
        return binascii.crc_hqx(data[pos:pos+length],65535).to_bytes(2,'little')
    for base in (0,0x24000):
        pos,table = base+0x19500,base+0x23f00
        require(crc(pos,156)==data[pos+158:pos+160]==data[table+56:table+58], 'Bad position block')
        if not egg:
            require(struct.unpack_from('<H',data,pos+128)[0]==263,'Wrong bridge map')
        for offset,value in zip((128,134,142),(387,636,738) if egg else (263,37,31)):
            struct.pack_into('<H',data,pos+offset,value)
        data[pos+158:pos+160]=data[table+56:table+58]=crc(pos,156)
        data[table+154:table+156]=crc(table,140)
    return bytes(data)


def run(code,dex):
    require(code in CODES and dex in (129,636),'Unknown gift')
    egg=dex==636
    os.environ['PRP_LAB_EGG']=str(int(egg))
    template=3 if egg else 9
    version=5 if code.startswith('IRB') else 6
    with tempfile.TemporaryDirectory(prefix='bw2-bridge-',dir=LAB) as td:
        d=Path(td)
        stage(d,find_rom(code,ROOT/'roms'),battery(egg),code,link_runtime=False)
        g=Game(d,code,58)
        try:
            g.connect()
            gear=Image.open(FIXTURES/('gear.png' if version==5 else 'gear-white.png')).convert('RGB')
            g.wait(lambda im:similar(im.crop((4,211,5,367)),gear.crop((4,19,5,175))),140,skip=True)
            time.sleep(1)
            g.press(75)
            time.sleep(.8)
            g.press()
            time.sleep(4)
            keys=[87,87,87,65,65,87,87,87,74] if egg else [68,74]
            for i,key in enumerate(keys):
                g.press(key)
                time.sleep(3 if i==0 else 1.4)
            if egg:
                # The English NPC offers the Egg immediately. Other languages
                # can have an extra text page before the Yes/No menu.
                def cursor():
                    frame=g.shot().convert("L")
                    return sum(frame.getpixel((x,y))>220 for x in range(193,249) for y in range(80,112))>1000
                if not cursor():
                    g.press()
                    time.sleep(1.5)
                require(cursor(),"Missing Egg choice")
                g.press(83)
                time.sleep(.8)
            else:
                # Stop on the price question. The Italian text is shorter.
                for _ in range(5):
                    frame=g.shot().convert("L")
                    if (frame.getpixel((172,3))>180 and frame.getpixel((237,113))<80
                            and frame.getpixel((200,83))<80):
                        break
                    g.press()
                    time.sleep(1.5)
                else:
                    raise RuntimeError('No price question')
            box=(188,78,251,115) if egg else (10,152,230,184)
            previous=g.shot().crop(box)
            before=g.snapshot(6)
            step,dll=measure(g,before,version,template,dex,d/'expected.seed')
            confirm_gift(g,before,lambda im:similar(im.crop(box),previous),dex,version,template,step,dll,[])
        except Exception:
            for log in (d/'test-profile').glob('*.log'):
                print(log.read_text('utf-8-sig')[-650:])
            g.shot().save(LAB/f'{code}-{dex}-failed.png')
            raise
        finally:
            g.close()


if __name__=='__main__':
    run(sys.argv[1],int(sys.argv[2]))
