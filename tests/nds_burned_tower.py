"""Verify the Burned Tower approach, release records and rollback."""
import argparse
import hashlib
import json

from PIL import Image, ImageChops
from nds_acceptance import LAB, ROOT, ROUTES, SCENES, parse_route


def check(version, dex):
    code, rev = version.split('-')
    slot = dex - 238
    key = f'{code}/static-{rev}-7-{slot}-{dex}'
    folder = LAB / f'story-{dex}-{version}' / 'test-profile'
    log = max(folder.glob('*.log'), key=lambda p: p.stat().st_mtime_ns)
    result = parse_route(log)
    if not result or result[0] != key:
        raise ValueError('Missing Burned Tower run for '+key)
    route = result[1]
    offset = (dex - 243) * 5
    if route['input_frame'] != 0 or route['target_frame'] != offset or route['blocked'] != ['wrong facing']:
        raise ValueError('Unexpected trigger for '+key)
    guide = ROOT / 'assets/guides' / (key+'.png')
    with Image.open(guide) as ref, Image.open(folder/'step-302.png') as final:
        if ref.size != (256,192) or final.size != ref.size:
            raise ValueError('Expected upper screen only for '+key)
        diff = ImageChops.difference(ref.convert('RGB'), final.convert('RGB')).convert('L')
        if sum(diff.histogram()[32:]) > 256*192//10:
            raise ValueError('Unexpected room for '+key)
    scene = {name:route[name] for name in ('tid','sid','pid','seed_at_input','party_ivs')}
    scene.update(button='Left', offset=offset, level=40, screenshot_sha256=hashlib.sha256(guide.read_bytes()).hexdigest())
    return key, (scene, route)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--import-results', action='store_true')
    parser.add_argument('--dex', type=int, choices=(243,244))
    parser.add_argument('versions', nargs='*')
    args = parser.parse_args()
    versions = args.versions or ['IP'+g+v for g in 'KG' for v in ('J-0','E-0','E-10','F-0','D-0','I-0','S-0')]
    results = dict(check(v,d) for v in versions for d in ([args.dex] if args.dex else (243,244)))
    for i,path in enumerate((SCENES,ROUTES)):
        data = json.loads(path.read_text('utf8'))
        for key,pair in results.items():
            if not args.import_results and data.get(key) != pair[i]:
                raise ValueError('Stale Burned Tower record for '+key)
            data[key] = pair[i]
        if args.import_results:
            path.write_text(json.dumps(dict(sorted(data.items())),indent=2)+'\n', encoding='utf8')
    print(len(results),'Burned Tower runs checked')
