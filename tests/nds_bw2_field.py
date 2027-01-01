"""Run a muted Route 4 or Relic Castle trial with a private B2/W2 battery.

Default: Route 4. For Volcarona use --slot 14 (35) or --slot 15 (65).
For Jellicent run IREJ --slot 10 and IRDJ --slot 11 with --keys DDXDDDAAA
first, then --surf on both to save after using Surf. Build RouteBay for
the --mode probe and --mode confirm tests.
First run IREJ or IRDJ with --slot N --keys UUXDDDAAA to enter and save.
Then use --slot N --mode probe or --mode confirm with RouteRelic.exe.
Build RouteRelicPlan with nds-static-route.ps1 before --planned --slot N
--mode confirm to select a registered target and record a planned-relic run.
Use --slot 18 through 23 for the three road legends after preparing the
entrance saves with nds_bw2_sword_entry.py. Build RouteSwordPlan for those runs.
For mushroom sites pass the level as --slot. Enter with DDXDDDAAA except
level 47 (RRXDDDAAA), then use RouteFungus2 and --mode confirm.
For Crustle enter with --slot 16 --keys UUXDDDAAA and build RouteCave.
For Haxorus enter the airport with --slot 117 --keys UUXDDDAAA. Then run
--slot 17 --keys UAAAAAAAAXDDDAAA on IREJ (first Permit) or UAADAAAXDDDAAA
on IRDJ (return flight menu). Build RoutePreserve before testing slot 17.
Lake guardians: enter maps 1480, 1481 and 1482 with DDXDDDAAA, stairsXDDDAAA
and DDXDDDAAA respectively. Then use slots 480, 481, 482 with UUAAXDDDAAA,
DDAAXDDDAAA and LLAAXDDDAAA. Build RouteLakesConfirm for the final cry.
"""
from nds_lab_storage import lab_runtime
import argparse
import ctypes as ct
import hashlib
import json
import os
import shutil
import subprocess
from pathlib import Path
import tempfile
import time

from nds_bw_route import ROOT, LAB, Game, stage, match, load, require
from nds_bw2_route import CODES, rom_for
from nds_bw2_birds import BIRDS, gate, boot_date, positioned, shiny_charm
import nds_bw2_jelly as relic
import nds_bw2_mushrooms as mushrooms
import nds_bw2_lakes as lakes
import nds_bw2_chambers as chambers
import struct
import nds_bw2_swords as swords
from nds_bw2_sword_entry import field_battery as sword_battery, player


FIELD_LEGENDS = {**lakes.FACING, **chambers.FACING, 485: None, 488: (0,130,0,33), 380: (3,47,4,12), 381: (3,47,4,12), 643:(0,16,0,12), 644:(0,16,0,12), 646:(0,14,0,15)}


def encounter(code, slot):
    if slot in (643,644,646):
        require(slot==646 or slot==(644 if code.startswith("IRE") else 643),"Wrong tower version")
        return 4,26 if slot==646 else slot-619,slot,70
    if slot in (380,381):
        require(slot==(381 if code.startswith('IRE') else 380),'Wrong chase species')
        return 4,slot-370,slot,68
    if slot==488:
        return 4,17,488,68
    if slot==485:
        return 4,15,485,68
    if slot==486:
        return 4,16,486,68
    if slot in chambers.ROOMS:
        return 4, chambers.ROOMS[slot][2], slot, 65
    if slot in FIELD_LEGENDS:
        return 4,slot-468,slot,65
    if slot == 17:
        return 3,17,612,60
    if slot == 16:
        return 3,16,558,42
    if slot in mushrooms.GATES:
        return 3,mushrooms.TEMPLATES[slot],590 if slot<=36 else 591,slot
    if slot == (10 if code.startswith('IRE') else 11):
        return 3, slot, 593, 40
    if slot is None or slot == BIRDS[code[:3]][7]:
        dex, index = BIRDS[code[:3]][6:8]
        return 3, index, dex, 25
    if slot in (14,15):
        return 3, slot, 637, 35 if slot == 14 else 65
    return 4, slot, swords.route(code, slot).dex, 65 if slot % 2 else 45


def prepare(code, slot=None):
    name = 'POKEMON_B2_IREJ01_01.sav' if code.startswith('IRE') else 'POKEMON_W2_IRDJ01_00.sav'
    raw = (ROOT/'dist/saves/NDS'/name).read_bytes()
    return gate(code, raw) if slot is None else relic.gate(code, raw, slot)


def field_directory(code, slot):
    if slot in swords_slots:
        return LAB/'swords'/code/str(slot)
    return LAB/'route4'/code if slot is None else LAB/'relic'/code/str(slot)


def field_battery(code, slot):
    if slot in (643,644):
        return field_battery(code,1643)
    if slot in swords_slots:
        return sword_battery(code,slot)
    if slot in (380,381):
        return field_battery(code,1380)
    source = field_directory(code[:3]+'J', slot)
    if slot==486:
        return chambers.team(code,source.parent)
    if slot is None:
        return positioned(code, (source/'road.sav').read_bytes())
    if slot in (10,11):
        return relic.surfing(code,(source/'surf.sav').read_bytes(),slot)
    return relic.positioned(code, (source/'room.sav').read_bytes(), slot)


swords_slots = range(18,24)


def require_facing(snapshot, code, slot):
    area, tile = 182, (0,16,0,6)
    if slot==485:
        area,tile=chambers.heatran(code)
    elif slot in FIELD_LEGENDS:
        area = 604 if slot==646 else 213 if slot in (643,644) else 152 if slot in (380,381) else 263 if slot==488 else 509 if slot==486 else chambers.ROOMS[slot][0] if slot in chambers.ROOMS else lakes.SITES[slot][1]
        tile = FIELD_LEGENDS[slot]
    if slot == 17:
        area, tile = 584, (0,41,0,36)
    if slot == 16:
        area, tile = 515, (0,29,3,11)
    if slot in mushrooms.GATES:
        area,_,_,_,x,z,y=mushrooms.target(slot)
        tile=0,x,z,y+1
    if slot==4:
        area, tile = 494, (0,4,0,10)
    if slot==5:
        area, tile = 332, (0,5,0,2)
    if slot in (6,7):
        area, tile = 440, (0,8,0,4)
    if slot==8:
        area, tile = 27, (0,6,0,8)
    if slot==9:
        area, tile = 263, (0,38,0,32)
    if slot in (10,11):
        area, tile = 240, (0,777,65531,309)
    if slot == 13 and code.startswith('IRE'):
        area, tile = 326, (0,414,0,570)
    if slot == 12 and code.startswith('IRD'):
        area, tile = 551, (1,431,65533,544)
    if slot in swords_slots:
        info = swords.route(code,slot)
        x,z,y = info.actor[3:]
        area, tile = info.road[0], (0,x,z,y+1)
    require(snapshot['map']==area and player(snapshot,code)==tile,
            f"Expected the player below the encounter, facing up: {snapshot}")


def plan_field(d, code, slot, day, output):
    from nds_bw2_boot import plan
    from nds_acceptance import verify_scene
    category, slot, dex, level = encounter(code,slot)
    expected = plan(d, code, category, slot, dex, day=day.isoformat())
    scene = f"static-{int(code.endswith('J'))}-{category}-{slot}-{dex}"
    require(expected['level'] == level and expected['shiny_charm'] == shiny_charm(code)
            and expected['offset'] == expected['memory_link'] == expected['iv_frame'] == 0
            and expected['button'] == 'A' and expected['input_frame'] == expected['target_frame'],
            "Unsupported preselected battle parameters")
    row = (code, int(code.endswith('J')), category, slot, dex, level, 0, 0)
    verify_scene(ct.CDLL(str(lab_runtime() / "pilot_pf3.dll")), 7+int(code[2]=='D'), row, expected,
                 ROOT/'assets/guides'/code/(scene+'.png'))
    for name in ('expected.seed', 'expected.clock', 'expected.slot', 'expected.plan'):
        shutil.copyfile(d/name, output/name)
    selected = {k:expected[k] for k in (
        'initial_seed', 'seed_at_input', 'tid', 'sid', 'pid', 'party_ivs', 'pid_advances', 'iv_frame',
        'button', 'offset', 'level', 'shiny_charm', 'memory_link', 'input_frame', 'target_frame')}
    selected.update(scene=scene, clock=(d/'expected.clock').read_text(), slot=slot, code=code)
    (output/'expected.json').write_text(json.dumps(selected, indent=2), encoding='utf8')
    return selected


def check_field_boot(game, output, selected):
    from nds_acceptance import check_launch5
    d = game.directory
    hardware = (d/'test.boot').read_text().splitlines()
    selection = (d/'test-profile/boot.txt').read_text('utf-8-sig').splitlines()[-1]
    launch = dict(selection=selection, hardware=hardware, plan=selected)
    require(selection.split()[1] == selected['clock'] and
            hardware[1:] == (d/'expected.plan').read_text().splitlines()[:2],
            "Launcher clock, Timer0 or hardware differs from plan")
    check_launch5(ct.CDLL(str(lab_runtime() / "pilot_pf3.dll")), game.code, 7+int(game.code[2]=='D'),
                  dict(selected, launch=launch))
    (output/'launch.json').write_text(json.dumps(launch, indent=2), encoding='utf8')
    return launch


def record_field(game, output, launch, raw, dll):
    from nds_acceptance import bird_record, check_launch5, relic_record, sword_record, verify_generation
    selected = launch['plan']
    code, scene = game.code, selected['scene']
    guide = ROOT/'assets/guides'/code/(scene+'.png')
    key=int(scene.split('-')[-1])
    category, slot, dex, level = encounter(code,key if key in FIELD_LEGENDS else selected['level'] if selected['slot'] in mushrooms.TEMPLATES.values() else selected['slot'])
    observe = relic_record if dex in FIELD_LEGENDS else sword_record if category==4 else bird_record if slot in (12,13) else relic_record
    _, record = observe(code, scene, raw, guide.read_bytes())
    for key in selected.keys() - {'scene', 'slot', 'clock', 'code'}:
        require(record[key] == selected[key], f"{key} differs from the preselected target")
    version = 7 + int(code[2]=='D')
    row = (code, int(code.endswith('J')), category, slot, dex, level, 0, 0)
    verify_generation(dll, version, row, record)
    # These are actual transitions observed by melonDS, including the
    # deliberately missed press, restored checkpoint and successful retry.
    frames = (game.directory/'frames.tsv').read_bytes()
    events, previous = [], ''
    for line in frames.decode('ascii').splitlines()[1:]:
        tick, seed, _, buttons = line.split('\t')
        if buttons and buttons != previous:
            events.append([int(tick),seed.upper(),buttons])
        previous = buttons
    from nds_acceptance import battle_keys
    battle_keys(events, record, dex, launch.get('talk_trials',[]))
    launch.update(keys=events, frames_sha256=hashlib.sha256(frames).hexdigest(),
                  waiting_sha256=hashlib.sha256((output/'waiting.png').read_bytes()).hexdigest())
    record['launch'] = launch
    check_launch5(dll, code, version, record)
    (output/'launch.json').write_text(json.dumps(launch, indent=2), encoding='utf8')
    (output.parent/(output.name+'.json')).write_text(json.dumps(record, indent=2), encoding='utf8')


def drive(game, output, probe, target, slot=None, launch=None):
    d, code = game.directory, game.code
    source_slot = slot
    category, slot, dex, level = encounter(code, slot)
    if source_slot in FIELD_LEGENDS:
        runner = {
            643: "RouteDragon.exe", 644: "RouteDragon.exe", 646: "RouteDragon.exe",
            380: 'RouteChase.exe', 381: 'RouteChase.exe',
            485: 'RouteHeatran.exe', 486: 'RouteGigas.exe', 488: 'RouteCresselia.exe',
        }.get(source_slot, 'RouteChambers.exe' if source_slot in chambers.ROOMS else 'RouteLakesConfirm.exe')
    elif source_slot == 17:
        runner='RoutePreserve.exe'
    elif source_slot == 16:
        runner='RouteCave.exe'
    elif source_slot in mushrooms.GATES:
        runner='RouteFungusPlan.exe' if launch else 'RouteFungus2.exe'
    elif source_slot is None:
        runner = 'RouteBirdPlan.exe' if launch else 'RouteBirdProbe.exe' if probe else 'RouteBird.exe'
    elif slot in (10,11):
        runner = 'RouteBay.exe'
    elif slot in swords_slots:
        runner = 'RouteSwordProbe.exe' if probe else 'RouteSwordPlan.exe'
    else:
        runner = 'RouteRelicPlan.exe' if launch else 'RouteRelic.exe'
    if source_slot not in FIELD_LEGENDS and source_slot not in mushrooms.GATES and slot not in (16,17) and not (launch and slot==12):
        game.press(80)
    time.sleep(.3)
    before = game.snapshot(7)
    require(before["party"]=="-" and before==game.snapshot(7), "Unstable pre-battle state")
    if source_slot is not None:
        require_facing(before,code,source_slot)
    waiting = game.shot().crop((0,0,256,192))
    if slot in swords_slots and not launch:
        # Don't publish an overworld screenshot if a dialogue input was lost.
        box = waiting.crop((8,6,233,37)).convert('L').histogram()
        arrow = waiting.crop((240,32,248,40)).convert('L').histogram()
        require(sum(box[225:])>5500 and sum(box[:160])>40 and sum(arrow[:175])>=18,
                'Expected the upper cry dialogue and its arrow before recording')
    waiting.save(output/'waiting.png')
    if not probe and not launch and os.environ.get('PRP_CHAMBER_TEAM')!='1':
        guide=ROOT/'assets/guides'/code/f"static-{int(code.endswith('J'))}-{category}-{slot}-{dex}.png"
        if not guide.exists():
            with guide.open('xb') as f:
                f.write((output/'waiting.png').read_bytes())
    (output/'before.json').write_text(json.dumps(before,indent=2))
    q = (ct.c_uint32*47)()
    initial = int(before['initial'],16)
    q[0],q[2],q[3],q[4],q[42] = 7+int(code[2]=='D'),category,slot & 0xffff,initial,initial>>32
    q[6],q[41],q[7],q[45] = 8192,1,before['trainer'],2*shiny_charm(code)
    q[20:26] = [31]*6
    dll=ct.CDLL(str(lab_runtime() / "pilot_pf3.dll"))
    out=(ct.c_uint32*(11*8192))()
    count=dll.dsGenerate(q,47,out,8192)
    step=before['frame']-out[0]
    require(0<=step<count and out[2]==dex and out[3]==(29 if source_slot==36 else level), "Wrong initial frame, species or level")
    if launch:
        selected = launch['plan']
        wait = selected['input_frame']-before['frame'] if slot==12 and category==3 else 0
        require(0<=wait<=200 and step+wait<count, "Outside the planned battle window")
        seed=int(before['seed'],16)
        for _ in range(wait):
            seed=(seed*0x5D588B656C078965+0x269EC3)&0xffffffffffffffff
        require(before['initial'] == selected['initial_seed'] and seed == int(selected['seed_at_input'],16)
                and before['trainer'] == (selected['tid'] | (selected['sid'] << 16))
                and before['frame']+wait == selected['input_frame'] and step+wait == selected['pid_advances']
                and out[(step+wait)*11+1] == int(selected['pid'],16), "Missed preselected target, no battle input")
        if slot==12 and category==3:
            target=selected['input_frame']
    if target is not None:
        require(code.startswith('IRD') and before['frame'] < target < before['frame'] + 1000,
                'Expected a future White 2 target')
    env=dict(os.environ,PATH=str(lab_runtime())+os.pathsep+os.environ['PATH'],PRP_FIELD_CATEGORY=str(category),
             PRP_DESERT_PROBE=str(int(probe)),PRP_FIELD_SITE='1',PRP_FIELD_WAIT='0',
             PRP_ROAD_TARGET=str(target or 0))
    try:
        subprocess.run([LAB/runner,d.name,str(game.game_pid),
                        str(slot),str(step),'--starter5'],cwd=ROOT,env=env,
                       creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS,timeout=80,check=True)
    finally:
        log = next((d/'test-profile').glob('*.log')).read_text('utf-8-sig')
        (output/('probe.log' if probe else 'battle.log')).write_text(log,encoding='utf8')
        print(code,before,log,flush=True)
        if (d/'test-profile/battle.txt').exists():
            detail = (d/'test-profile/battle.txt').read_text('utf8')
            (output/'details.log').write_text(detail,encoding='utf8')
            print(detail[-600:])
    require((d/(code+'.sav')).read_bytes()==field_battery(code,source_slot), 'Battery changed during battle')
    if probe:
        observed = 0
        for line in log.splitlines():
            if line.startswith('Start '):
                frame=int(line.split()[1])
            if line.startswith('End '):
                require(int(line.split()[2]) == dex, "Wrong probe opponent")
                pid=int(line.split()[3])
                hits=[(out[i],out[i]-frame) for i in range(0,count*11,11) if out[i+1]==pid]
                print(code,'frame and offset',hits,flush=True)
                observed += 1
        require(observed > 0, "No probe encounter observed")
        return
    after=game.snapshot(7)
    if source_slot in chambers.ROOMS and os.environ.get('PRP_CHAMBER_TEAM')=='1':
        shutil.copyfile(d/'opponent.pk5.bin',output/'opponent.pk5.bin')
    opponent = after['party'].split()
    require(len(opponent) >= 4 and int(opponent[0]) == dex and int(opponent[2]) == level,
            "Wrong species or level after confirmation")
    raw = dict(before=before,after=after,trace=log.splitlines(),step=step)
    (output/'hit.json').write_text(json.dumps(raw,indent=2))
    if launch:
        record_field(game,output,launch,raw,dll)


def find_field_dialogue(controls, output, goal, sand, launch):
    # Keep the original clock and selected PID. Only vary when we talk.
    # Point 0 precedes the conversation. Point 1 freezes the cry while
    # checking whether sand will actually visit the exact PID frame.
    if not sand:
        lead=2 if launch['plan']['slot'] in (10,11) else 10
        for _ in range(900):
            if controls.pid_frame()>=goal-lead:
                break
            controls.step(4)
    start=controls.pid_frame()
    controls.send(4)
    trials=launch['talk_trials']=[]
    for n in range(48):
        if n:
            controls.send(6)
        # NPCs can leave sand on the same sequence for dozens of ticks.
        delay=n*15 if sand else 1+n*6
        if delay:
            controls.step(delay)
        talk=start if not delay else controls.pid_frame()
        if talk>goal:
            break
        controls.tap(1,100)
        seen=controls.pid_frame()
        if sand:
            for _ in range(1200):
                remaining=goal-controls.pid_frame()
                if remaining<=55:
                    break
                # Batch only distant sand ticks. Preserve the four-tick
                # sampling phase near the checkpoint for a repeatable replay.
                controls.step(32 if remaining>256 else 4)
            seen=controls.pid_frame()
            if not 0<goal-seen<=60:
                raise RuntimeError('Sand missed the confirmation window')
            controls.send(5)
            for _ in range(180):
                if controls.pid_frame()>=goal:
                    break
                controls.step(1)
        result=controls.pid_frame()
        trials.append([delay,talk,seen,result])
        (output/'talk.json').write_text(json.dumps(trials),encoding='utf8')
        if result==goal:
            if sand:
                controls.send(7)
                controls.stay_paused=True
            controls.shot().save(output/'cry.png')
            return
    raise RuntimeError(f'No dialogue timing reached PID frame {goal}')


def enter_cry(game, output, launch):
    """Confirm both prompts, then wait for NPCs only until the selected frame."""
    from nds_bw_museum import disable_gear
    from nds_bw_museum_steps import MuseumSteps
    selected=launch['plan']
    with MuseumSteps(game) as controls:
        goal = controls.target()
        require(goal == selected['input_frame'], "Wrong PID frame from launcher")
        disable_gear(controls, ROOT/'assets/guides'/game.code)
        controls.shot().save(output/'cgear.png')
        controls.tap(1, 550)
        sand = selected['slot']==12
        controls.tap(128 if sand else 64, 30)
        facing = game.snapshot(7)
        (output/'facing.json').write_text(json.dumps(facing, indent=2))
        require_facing(facing,game.code,selected['slot'])
        require(facing['initial']==selected['initial_seed'], "Initial Seed changed")
        controls.shot().save(output/'standing.png')
        frame = controls.pid_frame()
        require(frame == facing['frame'] and frame <= goal, f"Skipped target at entry: {frame}/{goal}")
        if selected['slot'] in (10,11,12,13):
            return find_field_dialogue(controls,output,goal,sand,launch)
        talk = goal
        waited = 0
        while frame<talk and waited<3600:
            ticks = 1 if talk-frame<=3 else 6
            controls.step(ticks)
            waited += ticks
            frame = controls.pid_frame()
        require(frame==talk, f"NPCs reached {frame}, expected {talk}, no input sent")
        controls.tap(1, 100)
        settled = controls.pid_frame()
        controls.shot().save(output/'cry.png')
        print(game.code, 'facing', facing['frame'], 'wait', waited, 'cry', settled, 'goal', goal, flush=True)
        require(settled==goal, f"NPC advanced during dialogue: {settled}/{goal}")


def confirm_trade(game,output,data):
    d,code=game.directory,game.code
    before=game.snapshot(1)
    require(before==game.snapshot(1) and before['map']==64, 'Unstable Ferris wheel dialogue')
    category=8-data[0x19421]
    offer=struct.unpack_from('<H',data,0x20212)[0]
    (d/'trade.category').write_text(str(category))
    (d/'revival.iv').write_text('0')

    q=(ct.c_uint32*47)()
    initial=int(before['initial'],16)
    q[0],q[2],q[3],q[4],q[42]=7+int(code[2]=='D'),category,offer,initial,initial>>32
    q[6],q[41],q[7],q[45]=1,1,before['trainer'],2*shiny_charm(code)
    q[20:26]=[31]*6
    out=(ct.c_uint32*11)()
    require(ct.CDLL(str(lab_runtime() / "pilot_pf3.dll")).dsGenerate(q,47,out,1)==1,'Missing trade template')
    step=before['frame']-out[0]

    (d/'revival.scene').write_text(f'{code}/static-{int(code.endswith("J"))}-{category}-{offer}-{out[2]}')
    try:
        subprocess.run([LAB/('RouteFerrisAlt.exe' if os.environ.get('PRP_FERRIS_ALT')=='1' else 'RouteFerris.exe'),d.name,str(game.game_pid),str(offer),str(step),'--gift5'],
                       cwd=ROOT,env=dict(os.environ,PATH=str(lab_runtime())+os.pathsep+os.environ['PATH']),
                       creationflags=subprocess.CREATE_NO_WINDOW | subprocess.BELOW_NORMAL_PRIORITY_CLASS,timeout=80,check=True)
    finally:
        log=next((d/'test-profile').glob('*.log')).read_text('utf-8-sig')
        (output/'exchange.log').write_text(log,encoding='utf8')
        print(log[-500:])
    return


def trial(code, keys, bird=False, mode=None, target=None, slot=None, planned=False, surf=False,trade=None):
    if trade:
        require(slot==1064 and keys=='ride' and bird,'Expected positioned Ferris wheel route')
    bay = slot == (10 if code.startswith("IRE") else 11)
    require(slot in (None,14,15,16,17,*FIELD_LEGENDS,*mushrooms.GATES) or slot in swords_slots and mode or bay or slot in (4,5,6,7,8,9,117,1064,1377,1380,1643,643,644,646,380,381,485,488,1485,1486,*chambers.FACING,*lakes.GATES,*lakes.SITES) and not mode, "Use the dedicated entry test to prepare a route")
    bird = bool(bird or mode)
    output = field_directory(code,slot)
    if slot==1064 and keys=='ride':
        import nds_bw2_ferris as ferris
        require(bird and not mode, 'Use a positioned Ferris wheel battery')
        output=output/'exchange'
        if trade:
            output=output/f'{trade[0]}-{trade[1]}'
        if planned:
            output=output/'planned'
    elif planned:
        require(mode == "confirm" and target is None,
                "Expected a supported planned encounter")
        folder = 'planned-route4' if slot is None else 'planned-swords' if slot in swords_slots else 'planned-relic'
        output = LAB/folder/code/str(slot if slot in mushrooms.GATES or slot in FIELD_LEGENDS else encounter(code,slot)[1])
        require(not output.with_suffix('.json').exists(), "Planned evidence already exists")
    elif target is not None:
        require(slot is None and mode == "confirm" and code.startswith("IRD") and 0 < target <= 1000000,
                "Use --target with a White 2 confirmation")
        output = output/f"target-{target}"
    elif mode == "probe":
        output = output/"probe"
    elif os.environ.get('PRP_CHAMBER_TEAM')=='1':
        require(mode=='confirm' and slot in chambers.ROOMS, 'Expected chamber battle')
        output = output/'team'
    elif slot in swords_slots:
        require(not (output/'hit.json').exists(), 'Field evidence already exists')
    output.mkdir(parents=True,exist_ok=True)
    if surf:
        require(bay and not mode and not bird and not planned and not (output/'surf.sav').exists(), "Invalid Surf test")
        bird = True
        data = relic.shoreline(code,(output/'room.sav').read_bytes(),slot,
                               (field_directory('IREJ',10)/'room.sav').read_bytes())
        keys = 'AAA--XDDDAAA'
    elif slot==488 and not bird:
        data=bytearray(field_battery(code,9))
        for base in (0,0x26000):
            require(struct.unpack_from('<H',data,base+0x1ffe6)[0]==1 and relic.flag(data,base,897)
                    and not relic.flag(data,base,379), 'Unexpected bridge event')
            struct.pack_into('<H',data,base+0x19586,127)
            relic.refresh(data,base,(28,))
        relic.validate(data,code)
        data=bytes(data)
    elif slot==486 and not bird:
        raise ValueError("Use --positioned with the chamber team")
    elif slot in chambers.ROOMS and not bird and not mode:
        data=chambers.door(code,(field_directory(code,1377)/'room.sav').read_bytes(),slot)
    elif slot in lakes.SITES and not bird:
        data=field_battery(code,slot+1000)
    elif slot==17 and not bird:
        data=field_battery(code,117)
    else:
        data = field_battery(code,slot) if bird else prepare(code,slot)
    if trade:
        data=relic.ferris_trade(code,data,*trade)
    with tempfile.TemporaryDirectory(prefix="bw2-road-",dir=LAB) as td:
        d = Path(td)
        use_jit=not (slot==1064 and os.environ.get('PRP_FERRIS_INTERPRETER')=='1')
        stage(d,rom_for(code,int(code.endswith('J'))),data,code,jit=use_jit,
              link_runtime=os.environ.get('PRP_LAB_LINK_RUNTIME')=='1')
        (d/'position-probe').touch()
        config = d/'melonDS.toml'
        config.write_text(config.read_text('utf8').replace('A = 74','X = 85\nA = 74'),encoding='utf8')
        date = (boot_date(code) if slot is None else swords.boot_date(code,slot)
                if slot in swords_slots else relic.boot_date(code,slot))
        if planned and slot==1064:
            selected=ferris.select(d,code,output,data,8-data[0x19421],struct.unpack_from('<H',data,0x20212)[0])
        else:
            selected = plan_field(d,code,slot,date,output) if planned else None
        game = None
        launch = None
        try:
            runner = 'RouteBirdPlan.exe' if slot is None else 'RouteSwordPlan.exe' if slot in swords_slots else 'RouteRelicPlan.exe'
            if slot==1064:
                runner=('RouteFerrisAlt.exe' if os.environ.get('PRP_FERRIS_ALT')=='1' else 'RouteFerris.exe')
            if bay:
                runner = 'RouteBay.exe'
            if slot in mushrooms.GATES:
                runner = 'RouteFungusPlan.exe' if planned else 'RouteFungus2.exe'
            game = Game(d,code,58,day=date,launcher=LAB/runner if planned else None)
            game.connect()
            guide_dir = ROOT/'assets/guides'/code
            ref = load(guide_dir/'communication.png')
            for n in range(95):
                pic = game.shot()
                if match(pic,ref,(9,147,250,151),15):
                    if match(pic,ref,(248,103,252,136),15):
                        break
                else:
                    game.press()
                time.sleep(.15)
                if n%5==0:
                    pic.save(output/f'skip-{n}.png')
            else:
                pic.save(output/'failure.png')
                raise RuntimeError("Communication prompt not recognized")
            time.sleep(.55)
            first = game.shot()
            first.save(output/'communication.png')
            require(match(first,ref,(10,153,242,185),15), "Wrong communication prompt")
            if slot == 1064 and bird and keys == "ride":
                if planned:
                    launch=check_field_boot(game,output,selected)
                reached=ferris.ride(game,guide_dir,output)
                if planned:
                    require(reached['initial']==selected['initial_seed'] and reached['frame']==selected['input_frame']
                            and reached['seed']==selected['seed_at_input'],'Missed preselected exchange')
                checks=ferris.retry(game,output,reached)
                if not planned:
                    (output/'checkpoints.json').write_text(json.dumps(checks,indent=2))
                    ferris.measure(game,output,checks,data)
                    return
                confirm_trade(game,output,data)
                checks['after']=game.snapshot(1)
                require(checks['after']['party']==checks['cancelled']['party'] and
                        checks['after']['frame']==reached['frame']+2,'Exchange replay mismatch')
                # A collector may be running while the next trade finishes.
                staging=output/'checkpoints.json.tmp'
                staging.write_text(json.dumps(checks,indent=2))
                staging.replace(output/'checkpoints.json')
                return
            if (slot in mushrooms.GATES or slot in FIELD_LEGENDS or slot in (16,17)) and mode:
                from nds_bw_museum import disable_gear
                from nds_bw_museum_steps import MuseumSteps
                if planned:
                    launch=check_field_boot(game,output,selected)
                with MuseumSteps(game) as controls:
                    disable_gear(controls,guide_dir)
                    controls.tap(1,550)
                    if slot in (380,381):
                        controls.tap(16,30)
                        controls.tap(16,160)
                        controls.shot().save(output/'arrival.png')
                    else:
                        controls.tap({481:128,482:32}.get(slot,64),30)
                    if slot in (16,17) or slot in FIELD_LEGENDS:
                        require_facing(game.snapshot(7),code,slot)
                        if slot in (16,486) or slot in chambers.ROOMS:
                            controls.tap(1,120)
                            controls.shot().save(output/'machine.png')
                        if slot==486:
                            controls.tap(1,180)
                            controls.shot().save(output/'dots.png')
                        controls.tap(1,360)
                        controls.shot().save(output/'cry.png')
                    controls.stay_paused=True
                return drive(game,output,mode=='probe',None,slot,launch)
            if planned:
                launch = check_field_boot(game,output,selected)
                if slot in swords_slots or slot is None or bay:
                    enter_cry(game,output,launch)
                    return drive(game,output,False,None,slot,launch)
            game.press(75)
            time.sleep(1)
            second = game.shot()
            second.save(output/'cgear.png')
            require(match(second,load(guide_dir/'cgear.png'),(10,153,242,185),15),
                    "Wrong C-Gear prompt")
            game.press()
            if bird or slot is not None:
                time.sleep(4)
            for _ in range(40):
                time.sleep(.4)
                picture = game.shot()
                if slot is not None:
                    # The cave has no white gate sign. Check the live map.
                    area = swords.route(code,slot).road[0] if slot in swords_slots else 182 if bird else 181
                    if bay:
                        area = 240 if bird else 515
                    if slot==16:
                        area = 515 if bird else 516
                    if slot in chambers.ROOMS:
                        area = chambers.ROOMS[slot][0] if bird else 565
                    if slot==1064:
                        area=64 if bird else 62
                    if slot==1643:
                        area=213 if bird else 212
                    if slot==646:
                        area=604 if bird else 234
                    if slot==1380:
                        area=152
                    if slot==488:
                        area=263
                    if slot==485:
                        area = (533 if code.startswith('IRE') else 539) + int(bird)
                    if slot==1485:
                        area=461
                    if slot in (1486,486):
                        area = 509 if bird else 203
                    if slot==1377:
                        area = 565 if bird else 508
                    if slot in lakes.GATES:
                        gate,zone,*_=lakes.SITES[lakes.GATES[slot]]
                        area=zone if bird else gate[0]
                    if slot in lakes.SITES:
                        area=lakes.SITES[slot][1]
                    if slot==117:
                        area = 111 if bird else 107
                    if slot==17:
                        area = 584 if bird else 111
                    if slot==4:
                        area = 494 if bird else 56
                    if slot==5:
                        area = 332 if bird else 331
                    if slot in (6,7):
                        area = 440 if bird else 439
                    if slot==8:
                        area = 27 if bird else 321
                    if slot==9:
                        area = 263 if bird else 384
                    if slot in mushrooms.GATES:
                        area = mushrooms.target(slot)[0] if bird else mushrooms.GATES[slot][0]
                    if (picture.crop((48,28,190,134)).convert('L').getextrema()[1] > 60
                            and game.snapshot(7)['map'] == area):
                        break
                    continue
                if bird and picture.crop((48,28,190,134)).convert('L').getextrema()[1] > 140:
                    break
                if picture.crop((100,12,164,66)).convert('L').getextrema()[0] > 200:
                    break
            else:
                picture.save(output/'entry-error.png')
                raise RuntimeError(f"Gate not reached: {game.snapshot(7)}")
            time.sleep(1)
            if mode:
                game.press(83 if slot is None and code.startswith("IRD") else 87)
                time.sleep(1)
                if slot is not None:
                    facing = game.snapshot(7)
                    require_facing(facing,code,slot)
                    if planned:
                        (output/'facing.json').write_text(json.dumps(facing,indent=2))
                        require(facing['initial'] == selected['initial_seed'], "Wrong live Seed")
                game.press()
                time.sleep(.85 if target else 1.5)
                return drive(game,output,mode=='probe',target,slot,launch)
            prefix = ('bird' if slot is None else 'shrine') if bird else 'gate'
            if slot==1481 and not bird and keys.startswith('stairs'):
                from nds_bw_museum_steps import MuseumSteps
                with MuseumSteps(game) as controls:
                    for tick in range(12):
                        controls.shot().save(output/f'stairs-{tick}.png')
                        controls.step(30,16)
                    # Wait for the season splash before opening the menu.
                    controls.step(550)
                    arrival=game.snapshot(7)
                    controls.shot().save(output/'roof.png')
                    require(arrival['map']==342, f'Not on the roof: {arrival}')
                keys=keys[6:]
            for i,key in enumerate('-'+keys):
                if slot in lakes.SITES and not bird and i in (2,3):
                    # A repeated Down moves the cursor to No if the first
                    # press crossed the tile instead of only turning.
                    screen=game.shot().convert('L')
                    top,bottom=[sum(screen.crop((191,y,200,y+9)).histogram()[225:])
                                for y in (85,97)]
                    yes=18<=top<=34 and bottom<5
                    if i==2 and yes:
                        key='-'
                    if i==3:
                        require(yes and key=='A','Expected Yes at the lake prompt')
                if slot==17 and not bird and key=='X':
                    for _ in range(12):
                        time.sleep(1)
                        if game.snapshot(7)['map']==584:
                            break
                    else:
                        raise RuntimeError('Flight did not reach Nature Preserve')
                    time.sleep(4)
                if key=='!' and slot==1064:break
                if key!='-':
                    game.press(dict(A=74,B=75,U=87,D=83,L=65,R=68,X=85)[key])
                    time.sleep(5 if i==2 else 1.5)
                game.shot().save(output/f'{prefix}-{i}.png')
                if bird and not surf:
                    print(code,i,game.snapshot(1 if slot == 1064 else 7),flush=True)
            if slot==1064 and bird and keys.endswith('!'):
                return confirm_trade(game,output,data)
            print(code, (d/'test.boot').read_text(),game.snapshot(7), flush=True)
            if (not bird or surf) and keys.endswith('AAA'):
                time.sleep(9)
                game.shot().save(output/'saved.png')
                raw = (d/(code+'.sav')).read_bytes()
                require(data!=raw,'Game did not save')
                if slot is None:
                    (output/'road.sav').write_bytes(raw)
                    positioned(code,raw)
                else:
                    relic.positioned(code,raw,slot)
                    room = output/('surf.sav' if surf else 'room.sav')
                    if not room.exists():
                        with room.open('xb') as stream:
                            stream.write(raw)
                    require(room.read_bytes() == raw, "Existing shrine battery differs, not overwritten")
        finally:
            if game is not None:
                game.close()
            if planned:
                for path in (d/'test-profile/boot.txt', d/'test.boot', d/'frames.tsv'):
                    if path.exists():
                        shutil.copyfile(path,output/path.name)


if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('code',choices=CODES)
    parser.add_argument('--keys',default='UUX')
    parser.add_argument('--trade',nargs=2,type=int,metavar=('CATEGORY','INDEX'))
    parser.add_argument('--bird','--positioned',action='store_true')
    parser.add_argument('--surf',action='store_true')
    parser.add_argument('--slot',type=int,choices=[4,5,6,7,8,9,10,11,14,15,16,17,117,1064,1377,1380,1643,643,644,646,380,381,485,488,1485,1486,*chambers.FACING,*swords_slots,*mushrooms.GATES,*lakes.GATES,*lakes.SITES])
    parser.add_argument('--mode',choices=['probe','confirm'])
    parser.add_argument('--target',type=int)
    parser.add_argument('--planned',action='store_true',help="Use the preselected field launch plan")
    args=parser.parse_args()
    if args.planned and (args.mode != "confirm" or args.target is not None) and not (args.slot==1064 and args.keys=='ride'):
        parser.error('--planned requires --mode confirm and no --target')
    trial(args.code,args.keys,args.bird,args.mode,args.target,args.slot,args.planned,args.surf,args.trade)
