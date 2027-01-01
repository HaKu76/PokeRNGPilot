"""Replay a measured Ferris wheel approach using the isolated BW2 lab."""
from nds_lab_storage import lab_runtime
import ctypes as ct
import hashlib
import json
import time
from nds_bw_checkpoint import rollback
from nds_bw_route import ROOT, require
from nds_bw2_boot import plan
from nds_bw2_birds import shiny_charm
from nds_acceptance import verify_scene
from nds_bw_museum import disable_gear
from nds_bw_museum_steps import MuseumSteps
import struct


def measure(game,output,checks,data):
    from nds_acceptance import verify_generation
    before,received=checks['before'],checks['cancelled']
    category=8-data[0x19421]
    index=struct.unpack_from('<H',data,0x20212)[0]
    fields=list(map(int,received['party'].split()))
    require(fields[29]==(54118 if category==7 else 10303) and fields[2]==50
            and received['frame']==before['frame']+2,'Unexpected trade partner or frame')
    code=game.code
    version=7+int(code[2]=='D')
    dll=ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    q=(ct.c_uint32*47)()
    initial=int(before['initial'],16)
    q[0],q[2],q[3],q[4],q[42]=version,category,index,initial,initial>>32
    q[6],q[41],q[7],q[45]=1,1,before['trainer'],2*shiny_charm(code)
    q[20:26]=[31]*6
    out=(ct.c_uint32*11)()
    require(dll.dsGenerate(q,47,out,1)==1,'Missing trade template')
    rev=int(code.endswith('J'))
    item=dict(initial_seed=before['initial'],seed_at_input=before['seed'],tid=q[7]&65535,sid=q[7]>>16,
              level=fields[2],pid=f'{fields[1]:08X}',party_ivs=fields[3],confirm_frame=before['frame'],
              pid_advances=before['frame']-out[0],offset=0,button='A',iv_frame=0,
              memory_link=0,shiny_charm=q[45]//2)
    verify_generation(dll,version,(code,rev,category,index,fields[0],50,0,0),item)
    key=f'{code}/static-{rev}-{category}-{index}-{fields[0]}'
    profile=(game.directory/'test.boot').read_text().splitlines()
    (output/'measured.json').write_text(json.dumps(dict(item,key=key,hardware=profile),indent=2))
    print(key,item['pid'],before['frame'])


def select(directory, code, output, data, category, offer):
    measured=json.loads((output.parent/'approach.json').read_text())
    require(measured['trainer']==int.from_bytes(data[0x19414:0x19418],'little')
            and measured['map']==64, 'Wrong location or trainer')
    version=7+int(code[2]=='D')
    seed=int(measured['initial'],16)
    q=(ct.c_uint32*47)()
    q[0],q[2],q[3],q[4],q[42]=version,category,offer,seed,seed>>32
    q[6],q[41],q[7],q[45]=1,1,measured['trainer'],2*shiny_charm(code)
    q[20:26]=[31]*6
    out=(ct.c_uint32*11)()
    dll=ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    require(dll.dsGenerate(q,47,out,1)==1,'No Ferris wheel template')
    frame=measured['frame']
    require(frame>=out[0], 'Impossible initial frame')
    q[5]=frame-out[0]
    require(dll.dsGenerate(q,47,out,1)==1 and out[0]==frame,'No target')
    rev=int(code.endswith('J'))
    scene=f'static-{rev}-{category}-{offer}-{out[2]}'
    image=ROOT/'assets/guides'/code/(scene+'.png')
    word=sum(((out[5]>>(5*i))&31)<<(5*j) for i,j in enumerate((0,1,2,4,5,3)))
    item=dict(initial_seed=measured['initial'],seed_at_input=measured['seed'],
              tid=q[7]&65535,sid=q[7]>>16,level=out[3],pid=f'{out[1]:08X}',
              party_ivs=word,input_frame=frame,target_frame=frame,pid_advances=q[5],
              offset=0,button='A',iv_frame=0,memory_link=0,shiny_charm=q[45]//2,
              screenshot_sha256=hashlib.sha256(image.read_bytes()).hexdigest())
    verify_scene(dll,version,(code,rev,category,offer,out[2],out[3],0,0),item,image)
    record=output.parent/'measured.json'
    profile=json.loads(record.read_text()).get('hardware') if record.exists() else None
    if not profile:
        # Older measurements omitted test.boot. Only reuse a unique profile
        # observed on this ROM with the same initial seed.
        profiles=set()
        for path in output.parent.parent.glob('*/measured.json'):
            other=json.loads(path.read_text())
            if other.get('initial_seed')==item['initial_seed'] and other.get('hardware'):
                profiles.add(tuple(other['hardware']))
        if len(profiles)==1:
            profile=list(profiles.pop())
    plan(directory,code,category,offer,out[2],item=item,hardware=profile)
    item.update(scene=scene,clock=(directory/'expected.clock').read_text(),slot=offer,code=code)
    (output/'expected.json').write_text(json.dumps(item,indent=2))
    return item


def ride(game, guide_dir, output):
    with MuseumSteps(game) as controls:
        disable_gear(controls,guide_dir)
        controls.tap(1,550)
        if output.name=='planned':
            # The NPC advances twice around tick 24 after Up. Start watching
            # before that boundary and enter dialogue on the selected state.
            goal=controls.target()
            controls.tap(64,21)
            for _ in range(12):
                if controls.pid_frame()>=goal:
                    break
                controls.step(1)
            frame=controls.pid_frame()
            require(frame==goal,f'Missed Ferris dialogue at {frame}, expected {goal}')
        else:
            controls.tap(64,25)
        party=False
        for i in range(60):
            controls.tap(1,100)
            if i<27:
                continue
            pic=controls.shot()
            if max(pic.convert('L').getextrema())<85 and pic.getpixel((0,0))!=(0,0,0):
                party=True
            if party and all(min(pic.getpixel(xy))>224 for xy in
                             ((186,74),(186,100),(253,100),(186,115),(190,74),(8,146))):
                controls.step(100)
                break
        else:
            pic.save(output/'failed.png')
            raise RuntimeError('No exchange prompt after party selection')
        controls.shot().save(output/'offer.png')
        before=game.snapshot(1)
        require(before['map']==64 and before['party']!='-', 'Missing outgoing member')
        (output/'approach.json').write_text(json.dumps(before,indent=2))
        return before


def retry(game, output, before):
    prompt=game.shot().crop((12,153,221,180)).tobytes()
    def confirm(pic):
        return pic.crop((12,153,221,180)).tobytes()==prompt
    def pickup():
        with MuseumSteps(game) as controls:
            controls.tap(1,120)
            page=controls.shot()
            for extra in range(3):
                require(game.snapshot(1)==before,'Exchange advanced before the final page')
                page.save(output/'waiting.png')
                (game.directory/'exchange.pages').write_text(str(extra))
                controls.tap(1,240)
                next_page=controls.shot()
                if (game.snapshot(1)!=before or
                    sum(next_page.crop((12,6,220,36)).convert('L').histogram()[225:])<=4200 or
                    next_page.crop((12,6,220,36)).tobytes()==page.crop((12,6,220,36)).tobytes()):
                    break
                page.save(output/f'previous-{extra}.png')
                page=next_page
        deadline=time.monotonic()+30
        while time.monotonic()<deadline:
            candidate=game.snapshot(1)
            if candidate['party']!='-' and candidate['party']!=before['party']:
                return
        game.shot().save(output/'timeout.png')
        (output/'timeout.json').write_text(json.dumps(candidate,indent=2))
        raise RuntimeError('Exchange did not replace first member')
    checkpoints=dict(before=before)
    rollback(game,confirm,checkpoints,pickup=pickup)
    checkpoints['earlier_pages']=int((game.directory/'exchange.pages').read_text())
    return checkpoints
