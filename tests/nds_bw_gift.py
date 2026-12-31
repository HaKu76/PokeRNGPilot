"""BW Dreamyard gift. Run nds-static-route.ps1 -BuildOnly -RunnerName RouteMonkey first."""
import argparse
import binascii
import ctypes as ct
import hashlib
import json
import os
import subprocess
import tempfile
import time
from pathlib import Path

from PIL import Image, ImageChops, ImageStat
from nds_bw_route import CODES, DIST, FIXTURES, LAB, ROOT, Game, find_rom, require, stage
from nds_bw_checkpoint import rollback, private_slot
from nds_haku import bw_haku
from nds_acceptance import check_gift5, verify_generation


def prepare_plan(directory, code, dex, expected=None):
    slot=(dex-511)//2
    key=f'{code}/static-0-2-{slot}-{dex}'
    row=json.loads((ROOT/'tests/nds-routes.json').read_text('utf8'))[key]
    seed=int(row['initial_seed'],16)
    require(expected in (None,seed),'Wrong fixture Seed')
    timer,hardware={
        'IRBJ':(2889,394582),'IRBS':(2845,394581),'IRAJ':(3074,394588),
        'IRAO':(3005,394586),'IRAS':(3011,394586)
    }.get(code,(3027 if code.startswith('IRB') else 3004,394586))
    dll=ct.CDLL(str(DIST/'pilot_pf3.dll'))
    seeds=(ct.c_uint64*60)()
    n=dll.dsBootKeys(0,5 if code.startswith('IRB') else 6,'OFDIJKS'.index(code[3]),
                     ct.c_uint64(0x0009bf112233),timer,hardware,2461042,35940,60,seeds)
    require(n==60 and seed in seeds,'Boot profile does not reproduce '+key)
    second=list(seeds).index(seed)
    (directory/'expected.seed').write_text(row['initial_seed'])
    (directory/'expected.slot').write_text(str(slot))
    (directory/'expected.clock').write_text(f'2026-01-01T09:59:{second:02}')
    (directory/'expected.plan').write_text('\n'.join(map(str,(
        timer,hardware,row['pid_advances'],row['party_ivs'],row['pid']))))
    return second


def starter(raw, dex):
    # BW EventWork 0x4030. Keep both copies and their checksum tables consistent.
    data = bytearray(raw)
    def crc(pos, length):
        return binascii.crc_hqx(data[pos:pos+length], 65535).to_bytes(2, 'little')
    for base in (0, 0x24000):
        block, table = base + 0x20100, base + 0x23f00
        require(crc(block, 0x3ec) == data[block+0x3ee:block+0x3f0] == data[table+90:table+92],
                'Bad event block')
        data[block+0x60] = {511:1, 513:2, 515:0}[dex]
        data[table+90:table+92] = data[block+0x3ee:block+0x3f0] = crc(block, 0x3ec)
        data[table+0x9a:table+0x9c] = crc(table, 0x8c)
    return bytes(data)


def similar(image, reference):
    return sum(ImageStat.Stat(ImageChops.difference(image, reference)).mean) < 4


def engage(game, dex):
    game.press()
    # Engage before the wandering NPC moves away.
    for i in range(65):
        game.press()
        if i>=12 and i%2==0:
            im=game.shot()
            if sum(im.getpixel((x,152))[0]>230 for x in range(11,232,10))>=18:
                break
    suffix = f'-{dex}' if game.code.endswith('S') and dex != 511 else ''
    prompt = Image.open(FIXTURES/('offer-'+game.code[3]+suffix+'.png')).convert('RGB').crop((10,9,230,37))
    def previous(im):
        return similar(im.crop((10,153,230,181)), prompt)
    for _ in range(23):
        time.sleep(.65)
        if previous(game.shot()):
            break
        game.press()
    else:
        raise RuntimeError("Missed the offer")
    before = game.snapshot(6)
    require(before['party']=='-', 'Expected a free sixth slot')
    return before, previous


def measure(game, before, version, template, dex, plan, category=2):
    d=game.directory
    seed = int(plan.read_text() if plan.exists() else before['initial'],16)
    require(seed == int(before['initial'],16), 'Unexpected boot Seed '+before['initial'])
    q = (ct.c_uint*47)()
    q[0],q[2],q[3],q[4],q[42] = version,category,template,seed,seed>>32
    q[6],q[41],q[7] = 1,1,before['trainer']
    q[20:26] = [31]*6
    dll = ct.CDLL(str(DIST/'pilot_pf3.dll'))
    out = (ct.c_uint*11)()
    require(dll.dsGenerate(q,47,out,1)==1 and out[2]==dex, 'Unexpected gift')
    step = before['frame']-out[0]
    if plan.exists():
        fixture=(d/'expected.plan').read_text().splitlines()
        require((d/'test.boot').read_text().splitlines()[1:]==fixture[:2],'Unexpected hardware')
    require(step>=0, 'Before initial PID frame')
    return step, dll


def attempt(game, dex, version, template):
    d = game.directory
    game.connect()
    gear = Image.open(FIXTURES/('gear.png' if game.code.startswith('IRB') else 'gear-white.png')).convert('RGB')
    # Only the border is invariant across language versions.
    game.wait(lambda im: similar(im.crop((4,211,5,367)), gear.crop((4,19,5,175))), 140, skip=True)
    time.sleep(1)
    game.press(75)
    time.sleep(.8)
    plan = d/'expected.seed'
    attempts=[]
    if plan.exists():
        slot, request = private_slot(game)
        request("save8")
    for trial in range(6 if plan.exists() else 1):
        if trial:
            request("load8")
            time.sleep(.25)
        before, previous = engage(game, dex)
        step, dll = measure(game, before, version, template, dex, plan)
        attempts.append(step)
        if not plan.exists():
            break
        fixture=plan.with_name('expected.plan').read_text().splitlines()
        if step == int(fixture[2]):
            slot.rename(d/'before-entry.ml8.saved')
            break
        print(game.code, 'NPC', step, 'planned', fixture[2], 'attempt', trial+1, flush=True)
    else:
        raise RuntimeError('NPC missed planned frame after six attempts')
    confirm_gift(game, before, previous, dex, version, template, step, dll, attempts)


def confirm_gift(game, before, previous, dex, version, template, step, dll, attempts, category=2):
    d=game.directory
    plan=d/'expected.seed'
    if plan.exists():
        fixture=(d/'expected.plan').read_text().splitlines()
    checkpoints = dict(before=before)
    def manual():
        game.press(83 if dex==570 else 74)
        time.sleep(3 if category==1 else .8)
        game.shot().crop((0,0,256,192)).save(d/'waiting.png')
        game.press()
        time.sleep(5 if dex==570 else 1)
    rollback(game,previous,checkpoints,pickup=manual,party_slot=6)
    if category==1:
        member=list(map(int,checkpoints['cancelled']['party'].split()))
        require(member[0]==dex and member[2]==25 and checkpoints['cancelled']['frame']==before['frame']+2,
                'Wrong fossil or input frame')
        reference=ROOT/'assets/guides'/game.code/f'static-0-1-{template}-{dex}.png'
        if not reference.exists():
            reference.write_bytes((d/'waiting.png').read_bytes())
    if dex==570:
        reference=ROOT/'assets/guides'/game.code/'static-0-2-10-570.png'
        require(checkpoints['cancelled']['party'].startswith('570 '),'Wrong event')
        if not reference.exists():
            reference.write_bytes((d/'waiting.png').read_bytes())
    runner='RouteCastelia.exe' if dex==570 else 'RouteMuseum.exe' if category==1 else 'RouteMonkey.exe'
    subprocess.run([LAB/runner,d.name,str(game.game_pid),str(template),str(step),'--gift5'],
                   cwd=ROOT,env={**os.environ,'PATH':str(DIST)+os.pathsep+os.environ['PATH']},
                   creationflags=subprocess.CREATE_NO_WINDOW,timeout=45,check=True)
    checkpoints['after'] = game.snapshot(6)
    trace = next((d/'test-profile').glob('*.log')).read_text('utf-8-sig').splitlines()
    member = list(map(int,checkpoints['after']['party'].split()))
    if plan.exists():
        require(member[1]==int(fixture[4],16) and member[3]==int(fixture[3]),'Planned pickup mismatch')
    frame = before['frame']
    route = dict(tid=before['trainer']&65535,sid=before['trainer']>>16,initial_seed=before['initial'],
                 seed_at_input=before['seed'],pid_advances=step,pid=f"{member[1]:08X}",party_ivs=member[3],
                 button='A',level=member[2],offset=0,iv_frame=0,memory_link=0,shiny_charm=0,confirm_frame=frame,
                 checkpoints=checkpoints,trace=trace,log_sha256=hashlib.sha256(('\n'.join(trace)+'\n').encode()).hexdigest(),
                 paused_tick=int(trace[-1].split()[-1]),input_frame=frame,target_frame=frame,cancel_retry=False,
                 restores={'pickup':checkpoints['slot8_sha256']})
    key = f'{game.code}/static-0-{category}-{template}-{dex}'
    if category==1:
        route['before_arrow']=int((d/'early-receipt').read_text())
    check_gift5(key,route)
    verify_generation(dll,version,(0,0,category,template,dex,25 if category==1 else 10,0,0),route)
    guide=ROOT/'assets/guides'/(key+'.png')
    with Image.open(guide) as ref, Image.open(d/'waiting.png') as got:
        region=(0,0,256,192) if dex==570 else (12,153,232,184)
        require(similar(got.crop(region),ref.crop(region)), 'Wrong final dialogue')
    route['party_frame']=checkpoints['after']['frame']
    route['screenshot_sha256']=hashlib.sha256(guide.read_bytes()).hexdigest()
    result=LAB/('castelia' if dex==570 else 'museum' if category==1 else 'dreamyard')/game.code
    if plan.exists():
        launch=(d/'test-profile'/'boot.txt').read_text('utf-8-sig').strip().splitlines()[-1]
        clock=(d/'expected.clock').read_text()
        require(launch.split()==[game.code,clock,'0',route['initial_seed'],str(frame),route['pid'],str(member[3])],
                'Launch selection differs from pickup: '+launch)
        route['launch']={'selection':launch,'hardware':(d/'test.boot').read_text().splitlines(),
                         'attempts':attempts}
        result=LAB/'planned-dreamyard'/game.code
    result.mkdir(parents=True,exist_ok=True)
    (result/f'{dex}.json').write_text(json.dumps(route,indent=2),encoding='utf8')
    print(key,route['pid'],frame,'->',checkpoints['after']['frame'],result,flush=True)


if __name__=='__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--save',type=Path,required=True)
    parser.add_argument('--dex',type=int,choices=(511,513,515),default=511)
    parser.add_argument('--second',type=int,choices=range(60),default=57)
    parser.add_argument('--expected-seed',type=lambda s:int(s,16))
    parser.add_argument('--planned',action='store_true')
    parser.add_argument('codes',nargs='*')
    args = parser.parse_args()
    raw = args.save.read_bytes()
    require(hashlib.sha256(raw).hexdigest()=='663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c',
            'Expected the Dreamyard test battery')
    failed=[]
    for code in args.codes or ['IRBJ']:
        require(code in CODES,'Not a supported BW revision')
        with tempfile.TemporaryDirectory(prefix='bw2-dreamyard-',dir=LAB) as temp:
            directory=Path(temp)
            planned=args.planned or args.expected_seed is not None
            second=prepare_plan(directory,code,args.dex,args.expected_seed) if planned else args.second
            stage(directory,find_rom(code,ROOT/'roms'),starter(bw_haku(raw),args.dex),code)
            game=None
            try:
                game=Game(directory,code,second,launcher=LAB/'RouteMonkey.exe' if planned else None)
                attempt(game,args.dex,5 if code.startswith('IRB') else 6,(args.dex-511)//2)
            except Exception as exc:
                print(code,exc,flush=True)
                for log in (directory/'test-profile').glob('*.log'):
                    print(log.read_text('utf-8-sig')[-550:],flush=True)
                failed.append(code)
            finally:
                if game is not None:
                    game.close()
    require(not failed,'Failed: '+str(failed))
