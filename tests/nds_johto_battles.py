"""Validate Johto stationary battle captures against preselected targets before importing a batch."""
import hashlib
import json
from PIL import Image, ImageChops
from nds_acceptance import LAB, ROOT, ROUTES, SCENES, collect_tower, parse_route

def collect(dex, template, level, frame, category=4, editions=None):
    rows = {}
    games = editions or {380: 'G', 381: 'K', 382: 'K', 383: 'G'}.get(dex, 'KG')
    for version in ('IP'+game+language for game in games
                    for language in ('J-0','E-0','E-10','D-0','F-0','I-0','S-0')):
        folder = LAB / f"story-{dex}-{version}" / 'test-profile'
        logs = sorted(folder.glob('*.log'))
        if not logs:
            raise ValueError('Missing run for '+version)
        result = parse_route(logs[-1])
        if not result:
            raise ValueError('No completed preselected run for '+version)
        key, route = result
        code, rev = version.split('-')
        expected_frame = frame[route['delay']] if isinstance(frame, dict) else frame
        if key != f'{code}/static-{rev}-{category}-{template}-{dex}' or route['target_frame'] != expected_frame:
            raise ValueError('Wrong fixture for '+version)
        guide = ROOT / 'assets/guides' / (key+'.png')
        with Image.open(guide) as a, Image.open(folder/'step-302.png') as b:
            if a.size != (256,192) or b.size != a.size:
                raise ValueError('Expected only the upper screen')
            # Do not compare NPC positions or the animated text cursor.
            delta = ImageChops.difference(a.convert('RGB'), b.convert('RGB'))
            text_prompt = dex in (143, 185, 249, 250, 380, 381, 382, 383, 384)
            if text_prompt and delta.crop((14,152,232,184)).getbbox():
                raise ValueError('Waiting text mismatch for '+version)
            if dex == 143:
                with Image.open(folder/'step-301.png') as previous:
                    if not ImageChops.difference(previous.convert('RGB'), b.convert('RGB')).crop((14,152,232,184)).getbbox():
                        raise ValueError('Snorlax wake-up page unchanged for '+key)
            elif dex == 131:
                if delta.getbbox() or route['pid'] != '70E922B2' or route['party_ivs'] != 1014252192:
                    raise ValueError('Unexpected Union Cave result for '+version)
            elif dex == 130:
                # Rain and water animate. Require the per-run reference and
                # check for the red sprite above the avatar.
                colors = b.convert('RGB').crop((110,52,146,81)).getcolors(36 * 29)
                red = sum(count for count,(r,g,b) in colors if r > 120 and g < 85 and b < 85)
                if delta.getbbox() or red < 12 or route['pid'] != 'E50CE506' or route['party_ivs'] != 589195347:
                    raise ValueError('Unexpected Lake of Rage result for '+version)
            elif dex == 144:
                # The water around the island and the wings animate independently.
                if any(delta.crop(area).getbbox() for area in ((60,56,110,152), (145,56,200,152), (111,104,144,152))):
                    raise ValueError('Wrong Seafoam island for '+key)
                for image in (a,b):
                    colors = image.convert('RGB').crop((110,58,145,75)).getcolors(35*17)
                    if sum(n for n,(r,g,blue) in colors if r<135 and blue>180 and g>130)<60:
                        raise ValueError('Missing Articuno for '+key)
            elif dex == 145:
                # The river, grass and wings animate. Verify the cliff, power plant and Zapdos.
                if any(delta.crop(area).getbbox() for area in ((0,0,100,170), (147,10,222,80))):
                    raise ValueError('Wrong Power Plant position for '+key)
                for image in (a,b):
                    colors = image.convert('RGB').crop((110,58,146,83)).getcolors(36*25)
                    if sum(n for n,(r,g,blue) in colors if r>200 and g>160 and blue<90)<20:
                        raise ValueError('Missing Zapdos for '+key)
            elif dex == 245:
                # Route 25 water, NPCs and Suicune's ribbons animate.
                if delta.crop((0,0,110,160)).getbbox():
                    raise ValueError('Wrong Route 25 position for '+key)
                for image in (a,b):
                    colors = image.convert('RGB').crop((110,55,146,79)).getcolors(36*24)
                    if sum(n for n,(r,g,blue) in colors if blue>r>g+40 and blue>150)<20:
                        raise ValueError('Missing Suicune for '+key)
            elif dex == 150:
                changed = delta.getbbox()
                if changed and (changed[0]<110 or changed[1]<56 or changed[2]>146 or changed[3]>102):
                    raise ValueError('Wrong Cerulean Cave position for '+key)
                for image in (a,b):
                    colors = image.convert('RGB').crop((114,60,142,75)).getcolors(28*15)
                    if sum(n for n,(r,g,blue) in colors if min(r,g,blue)>110)<20:
                        raise ValueError('Missing Mewtwo for '+key)
            elif dex == 146:
                # Exclude the animated wings and the turn animation after the rejection test.
                changed = delta.getbbox()
                if changed and (changed[0]<113 or changed[1]<59 or changed[2]>142 or changed[3]>101):
                    raise ValueError('Wrong Moltres position for '+key)
                for image in (a,b):
                    colors = image.convert('RGB').crop((108,55,148,88)).getcolors(40*33)
                    if sum(n for n,(r,g,blue) in colors if r>190 and blue<85 and g<170)<10:
                        raise ValueError('Missing Moltres for '+key)
            elif not text_prompt and delta.crop((82,62,175,138)).getbbox():
                raise ValueError('Wrong trap position for '+key)
        scene = dict(screenshot_sha256=hashlib.sha256(guide.read_bytes()).hexdigest(),
                     tid=route['tid'], sid=route['sid'], button='Up' if dex in (74, 100, 109) else 'A', offset=0,
                     seed_at_input=route['seed_at_input'], level=level, pid=route['pid'],
                     party_ivs=route['party_ivs'])
        if dex == 101:
            route['other_electrodes'] = {}
            for z in (14,16):
                other = LAB / f"story-101-z{z}-{version}" / 'test-profile'
                record = parse_route(sorted(other.glob('*.log'))[-1])
                if not record or record[0] != key or record[1]['electrode_z'] != z:
                    raise ValueError(f'Invalid Electrode record for {version} Z={z}')
                # The left wall identifies the row even while the generators animate.
                with Image.open(ROOT / f'docs/nds-johto-electrode-{z}.png') as ref, Image.open(other/'step-302.png') as shot:
                    if shot.size != (256,192) or ImageChops.difference(
                            ref.convert('RGB'), shot.convert('RGB')).crop((0,0,80,192)).getbbox():
                        raise ValueError(f'Wrong Electrode row for {version} Z={z}')
                route['other_electrodes'][str(z)] = record[1]
        rows[key] = scene, route
    return rows


if __name__ == '__main__':
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument('--import-results', action='store_true')
    args = parser.parse_args()
    results = {}
    for case in ((143,11,50,{1700:8,1701:10}), (185,12,20,6), (100,5,23,0), (74,6,21,0), (109,7,21,0), (101,10,23,0),
                 (130,8,30,48), (131,9,20,5), (144,16,50,0,5), (145,17,50,0,5),
                 (146,18,50,0,5), (150,19,70,0,5), (382,27,50,0,5), (383,28,50,0,5),
                 (249,21,70,0,5,'K'), (249,22,45,0,5,'G'), (250,23,45,0,5,'K'), (250,24,70,0,5,'G'),
                 (384,29,50,0,5), (245,20,40,0,5), (380,26,40,5,5), (381,25,40,8,5)):
        results.update(collect(*case))
    # Keep the Route 25 encounter and Burned Tower rematch independently
    # reproducible. Both use the same generator template.
    collect_tower({key:pair[1] for key,pair in results.items()})
    for index, path in enumerate((SCENES, ROUTES)):
        data = json.loads(path.read_text('utf8'))
        for key, pair in results.items():
            if not args.import_results and data.get(key) != pair[index]:
                raise ValueError('Stale evidence for '+key)
            data[key] = pair[index]
        if args.import_results:
            path.write_text(json.dumps(dict(sorted(data.items())), indent=2)+'\n', encoding='utf8')
    print(len(results), 'Johto battle runs checked')
