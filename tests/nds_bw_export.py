"""Export only verified BW battery fixtures, never player saves or emulator states."""
import argparse
import binascii
import csv
import hashlib
import json
import struct

from nds_acceptance import FOSSILS5
from nds_bw_route import CODES, ROOT, STARTERS, SAVE_SHA256, find_rom, require
from nds_bw_castelia import battery as castelia
from nds_bw_encounters import positioned
from nds_bw_gift import starter
from nds_bw_museum import ITEMS, museum
from nds_bw_mushrooms import positioned as mushroom, ACTORS
from nds_bw_extra_gift import battery
from nds_haku import bw_haku


ZONES = {645: 377, 518: 152, 494: 236, 646: 233, 637: 181, 638: 334, 639: 226, 640: 155}


def source(path, expected):
    raw = (ROOT / path).read_bytes()
    require(hashlib.sha256(raw).hexdigest() == expected, f'Wrong test battery: {path}')
    return bw_haku(raw)


def check_battery(key, data, sample, level):
    require(bw_haku(data) == data and sample['level'] == level
            and sample['paused_tick'] > 0 and sample['restores'], f'Unverified fixture {key}')
    # Both saves must remain usable, including the box, inventory, party, position,
    # saved NPCs and event flags used by these routes. bw_haku checks trainer and table CRCs.
    blocks = ((1, 0x400, 0xff0), (25, 0x18400, 0x9c0), (26, 0x18e00, 0x534),
              (28, 0x19500, 156), (41, 0x1e200, 0x1400), (45, 0x20100, 0x3ec))
    for base in (0, 0x24000):
        require(struct.unpack_from('<HH', data, base+0x19414) == (sample['tid'], sample['sid']),
                f'Unexpected TID/SID for {key}')
        for index, pos, size in blocks:
            start, tag = base+pos, base+0x23f00+2*index
            end = start+size
            crc = binascii.crc_hqx(data[start:end], 0xffff).to_bytes(2, 'little')
            require(crc == data[end+2:end+4] == data[tag:tag+2], f'Invalid block {index} for {key}')


def fixtures(code, dex, template, route, early, gift):
    """Use precisely the same starting positions and event flags as the live runs."""
    if dex in STARTERS:
        yield '', early, route
    elif dex in FOSSILS5:
        require(FOSSILS5[template] == dex, 'Wrong museum template')
        yield '', museum(gift, 16, 644, 582, ITEMS[template]), route
    elif dex in (511, 513, 515):
        yield '', starter(gift, dex), route
    elif dex == 570:
        yield '', castelia(), route
    elif dex in (641, 642):
        from nds_roam.evidence import battery as roam_battery
        yield '', roam_battery(), route
    elif dex == 571:
        yield '-模拟配信条件', positioned((ROOT/'build/map383.sav').read_bytes(), dex), route
    elif dex in (643, 644):
        suffix = '' if dex == 643 else '-white'
        yield '', positioned((ROOT/f'build/map212{suffix}.sav').read_bytes(), dex), route
        raw = (ROOT/f'build/map277{suffix}-before.sav').read_bytes()
        yield '-N 的城堡', positioned(raw, dex, castle=True), route['castle']
    elif dex == 555:
        desert = (ROOT/'build/map159.sav').read_bytes()
        yield '', positioned(desert, dex, 0), route
        for site in range(1, 5):
            yield f'-{site+1}', positioned(desert, dex, site), route['statues'][str(site)]
    elif dex in ZONES:
        yield '', positioned((ROOT/f'build/map{ZONES[dex]}.sav').read_bytes(), dex), route
        if dex == 645:
            from nds_bw_shrine import summon_battery
            version = 'Black' if code.startswith('IRB') else 'White'
            yield '-召唤前', summon_battery(version), route['summon']
    elif dex in (590, 591):
        raw = (ROOT/('build/map336.sav' if template == 1 else 'build/map132.sav')).read_bytes()
        for i, sample in enumerate((route, route['alternate'])):
            actor = ACTORS[(template - 1) * 2 + i]
            require(actor[3] == sample['level'], 'Wrong mushroom level')
            yield f'-Lv{actor[3]}-{i+1}', mushroom(raw, actor), sample
    elif dex in (129, 636):
        yield '', battery(dex == 636), route
    else:
        raise ValueError(f'No battery fixture for {code} #{dex}')


def export(code):
    routes = json.loads((ROOT/'tests/nds-routes.json').read_text('utf8'))
    with (ROOT/'build/nds-acceptance.csv').open(encoding='utf-8-sig', newline='') as stream:
        rows = [r for r in csv.reader(stream) if r[1] == code and r[2] == '0']
    verified = {k for k in routes if k.startswith(f'{code}/static-0-')}
    require(len(rows) == len(verified) == 33 and {r[9] for r in rows} == verified,
            f'Incomplete Rev 0 report for {code}')
    early = source('build/nds-lab/IRBJ-run/POKEMON_B_IRBJ01_00.sav', SAVE_SHA256)
    gift = source('work/pansage/before-gift.sav.bak',
                  '663f5ea4d71eb3d5c98bccccf3c27138b730a672cb999668ac1cff68443df98c')
    filename = find_rom(code, ROOT/'roms').with_suffix('.sav').name
    root = ROOT/'work/NDS-acceptance'/code
    saves = {}
    for row in rows:
        dex, template, key = int(row[6]), int(row[5]), row[9]
        label = row[4] if dex in STARTERS else f'{dex}-{row[7]}'
        for suffix, data, sample in fixtures(code, dex, template, routes[key], early, gift):
            check_battery(key, data, sample, int(row[8]))
            require(saves.setdefault(label + suffix, data) == data, f'Conflicting fixtures {key}')
    # Three starters share a save. Include 3 extra mushrooms, 4 statues, castle and shrine.
    require(len(saves) == len(set(saves.values())) == 40, f'Incomplete battery set for {code}')
    for folder, data in saves.items():
        path = root/folder/filename
        require(path.resolve().is_relative_to(root), 'Unexpected destination')
        path.parent.mkdir(exist_ok=True, parents=True)
        if not path.exists():
            with path.open('xb') as out:
                out.write(data)
        require(path.stat().st_nlink == 1 and path.read_bytes() == data,
                f'Existing battery differs, not overwritten: {path}')
    print(f'{code} Rev 0: {len(rows)} targets, {len(saves)} HAKU batteries, {filename}')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('code',choices=CODES)
    export(parser.parse_args().code)
