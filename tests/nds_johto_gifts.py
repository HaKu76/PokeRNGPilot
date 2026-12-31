"""Validate Johto gifts and Pewter Museum runs using the native route logs."""
import hashlib
import json
import sys
from PIL import Image, ImageChops
from nds_acceptance import LAB, ROOT, ROUTES, SCENES, parse_route

FOSSILS = (138, 140, 142, 345, 347, 408, 410)
OAK = (1, 4, 7)
STEVEN = (252, 255, 258)


def verify(version, dex, scenes, routes):
    code, rev = version.split('-')
    shrine = dex == 147
    directory = '147-shrine' if shrine else str(dex)
    template = f'1-{FOSSILS.index(dex)}' if dex in FOSSILS else '2-8' if shrine else '2-9'
    if dex == 72:
        template = '2-6'
    if dex in OAK:
        template = f'0-{3 + OAK.index(dex)}'
    if dex in STEVEN:
        template = f'0-{9 + STEVEN.index(dex)}'
    key = f'{code}/static-{rev}-{template}-{dex}'
    folder = LAB / f'story-{directory}-{version}' / 'test-profile'
    log = max(folder.glob('*.log'), key=lambda p: p.stat().st_mtime_ns)
    result = parse_route(log)
    if not result or result[0] != key or result[1] != routes.get(key):
        raise ValueError('Missing or stale route evidence for ' + key)
    route = result[1]
    text = log.read_text('utf8')
    pages = 4 if code[-1] in ('I' if shrine else 'JDI') else 3
    if dex in OAK:
        pages = 2
        if (f'Oak ball {dex}\n' not in text or
                f'Before Oak preview: {route["input_frame"] - 4}\n' not in text or
                any(f'Dialogue {i}: {route["seed_at_input"]} frame {route["input_frame"]}\n'
                    not in text for i in (1, 2))):
            raise ValueError('Unexpected Oak preview, ball or input frame for ' + key)
    if dex in STEVEN:
        menu, pages = {'S': (9, 10), 'E': (10, 11), 'F': (11, 12),
                       'J': (11, 13), 'D': (11, 13), 'I': (11, 13)}[code[-1]]
        if (f'Steven choice {dex} page {menu}\n' not in text or
                any(f'Rejected stone {other}\n' not in text for other in STEVEN if other != dex)):
            raise ValueError('Missing stone choice or wrong-species rejection for ' + key)
    if dex == 72 or dex in STEVEN:
        if dex == 72:
            pages = {'J': 6, 'S': 6, 'D': 7, 'I': 5, 'F': 5, 'E': 5}[code[-1]]
        if any(f'Dialogue {i}: {route["seed_at_input"]} frame ' not in text for i in range(1, pages + 1)):
            raise ValueError('RNG changed during the offer for ' + key)
    if dex in FOSSILS:
        pages = 2 if code.endswith('F') else 3
        for label in ('Manual gift: ', 'Gift pickup: '):
            record = text.split(label, 1)[1].splitlines()[0].split()
            if (int(record[0]), int(record[2])) != (dex, 20):
                raise ValueError('Wrong museum gift for ' + key)
    if text.count('Dialogue ') != pages or f'Dialogue {pages}: ' not in text:
        raise ValueError('Unexpected dialogue count for ' + key)
    if shrine:
        # The quiz-success fixture must deliver Extreme Speed in move slot 1.
        for label in ('Manual gift: ', 'Gift pickup: '):
            record = text.split(label, 1)[1].splitlines()[0].split()
            if record[12] != '245':
                raise ValueError('Missing Extreme Speed for ' + key)
    image = ROOT / 'assets/guides' / (key + '.png')
    if scenes[key]['screenshot_sha256'] != hashlib.sha256(image.read_bytes()).hexdigest():
        raise ValueError('Unrecorded reference for ' + key)
    with Image.open(image) as guide, Image.open(folder/'step-302.png') as actual, Image.open(folder/'step-301.png') as previous:
        region = (16, 153, 232, 184)
        if guide.size != (256, 192) or guide.convert('RGB').tobytes() != actual.convert('RGB').tobytes():
            raise ValueError('Wrong upper screen for ' + key)
        if not ImageChops.difference(guide.convert('RGB'), previous.convert('RGB')).crop(region).getbbox():
            raise ValueError('Previous dialogue matches final page for ' + key)
    return route['pid']


if __name__ == '__main__':
    scenes, routes = (json.loads(p.read_text('utf8')) for p in (SCENES, ROUTES))
    versions = sys.argv[1:] or ['IP' + game + lang for game in 'KG'
                                for lang in ('J-0', 'E-0', 'E-10', 'D-0', 'F-0', 'I-0', 'S-0')]
    for version in versions:
        for dex in FOSSILS + (72, 147, 236) + OAK + STEVEN:
            verify(version, dex, scenes, routes)
    print(len(versions) * len(FOSSILS), 'museum runs,', len(versions) * 3, 'Johto gift runs and',
          len(versions) * len(OAK), 'Oak gift runs and',
          len(versions) * len(STEVEN), 'Steven gift runs checked')
