"""Castelia B2/W2. Prepare Japanese room.sav files with nds_bw2_field.py
--slot 4 --keys UADA--XDDDAAA, then build RouteOffice with nds-static-route.ps1.
Route 6 uses --slot 5 --keys UUXDDDAAA and --slot 5 here.
Happiny uses --slot 8 --keys LLXDDDAAA, Magikarp --slot 9 --keys UUXDDDAAA.
Benga uses --slot 6 (Black 2) or 7 (White 2) --keys UUXDDDAAA.
Use --probe to remeasure the last dialogue before the gift.
"""
import argparse
import json
import tempfile
from pathlib import Path

from nds_bw_route import LAB, ROOT, Game, stage, require, load, match
from nds_bw2_route import CODES, rom_for
from nds_bw2_field import field_battery, require_facing
from nds_bw_museum import disable_gear, gear_page
from nds_bw_museum_steps import MuseumSteps
from nds_bw_checkpoint import save_checkpoint
from nds_bw_gift import confirm_gift, measure, similar
from nds_bw2_boot import plan


def offer(page, dex, yes=True):
    if dex==129:
        return (sum(page.crop((190,80,250,114)).convert('L').histogram()[:80])>1100
                and min(page.getpixel((172,3)))>180
                and max(page.getpixel((237,113)))<80)
    # The option text varies by language, but the box and Yes cursor do not.
    def cursor(y):
        return sum(page.crop((193,y,201,y+10)).convert('L').histogram()[:150])
    return (sum(page.crop((190,80,250,114)).convert('L').histogram()[220:])>1100
            and cursor(85 if yes else 101)>=15 and cursor(101 if yes else 85)<10)


def run(code, probe, planned, slot=4):
    dex={4:133,5:585,6:443,7:147,8:440,9:129}[slot]
    version=7+int(code.startswith('IRD'))
    member=5 if version==7 else 4
    lab=LAB/'office-probe'/code/str(dex)
    lab.mkdir(parents=True,exist_ok=True)
    benga=slot in (6,7)
    if benga:
        # Measured on both versions. Stop one page before the target to test
        # rejection, then compare the next page with the shipped reference.
        checkpoint={'J':7,'O':7,'F':7,'I':6,'S':6,'D':5}[code[-1]]
    battery=field_battery(code,slot)
    with tempfile.TemporaryDirectory(prefix='bw2-office-',dir=LAB) as td:
        d=Path(td)
        stage(d,rom_for(code,int(code.endswith('J'))),battery,code,jit=True)
        if dex==440:
            (d/'egg-probe').touch()
        if planned:
            plan(d,code,2,slot,dex)
        g=Game(d,code,58,launcher=LAB/'RouteOffice.exe' if planned else None)
        try:
            g.connect()
            guide=ROOT/'assets/guides'/code
            ref=load(guide/'communication.png')
            for _ in range(140):
                page=g.shot()
                if gear_page(page,ref):
                    break
                if not match(page,ref,(9,147,250,151),15):
                    g.press()
            else:
                raise RuntimeError('Communication prompt missing')
            with MuseumSteps(g) as controls:
                disable_gear(controls,guide)
                controls.tap(1,550)
                controls.tap(64,30)
                (d/'position-probe').touch()
                require_facing(g.snapshot(7),code,slot)
                (d/'position-probe').unlink()
                for n in range(1,11):
                    controls.tap(1,125)
                    page=controls.shot()
                    page.save(lab/f'{n}.png')
                    if probe:
                        state=g.snapshot(member)
                        print(code,n,state,flush=True)
                        (lab/f'{n}.json').write_text(json.dumps(state))
                        if state['party']!='-':
                            return
                    elif (n==checkpoint if benga else offer(page,dex)):
                        break
                else:
                    raise RuntimeError('No gift offer or party change')
                if dex==440:
                    controls.tap(128,30)
                    page=controls.shot()
                    require(offer(page,dex,False),'Expected No before testing Egg confirmation')
                def previous(image):
                    box=(10,152,230,184) if dex==129 else (8,5,228,40)
                    return similar(image.crop(box),page.crop(box)) and (benga or offer(image,dex,dex!=440))
                before=g.snapshot(member)
                require(before['party']=='-', 'Gift already received')
                saved=save_checkpoint(g,previous)
            step,dll=measure(g,before,version,slot,dex,d/'expected.seed')
            confirm_gift(g,before,previous,dex,version,slot,step,dll,[],2,member,saved=saved)
            require((d/(code+'.sav')).read_bytes()==battery,'Battery changed')
        except Exception:
            for log in (d/'test-profile').glob('*.log'):
                print(log.read_text('utf-8-sig')[-1000:],flush=True)
            raise
        finally:
            g.close()


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('code',choices=CODES)
    parser.add_argument('--slot',type=int,choices=range(4,10),default=4)
    mode=parser.add_mutually_exclusive_group()
    mode.add_argument('--probe',action='store_true')
    mode.add_argument('--planned',action='store_true')
    args=parser.parse_args()
    run(args.code,args.probe,args.planned,args.slot)
