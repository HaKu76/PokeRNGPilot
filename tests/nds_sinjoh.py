"""Cross-check Mystri Stage choices against the post-cinematic gift and rollback."""
import argparse
import hashlib
import json

from PIL import Image, ImageChops
from nds_acceptance import LAB, ROOT, ROUTES, SCENES, parse_route


def check(version, dex):
    code, rev = version.split('-')
    slot = {483: 30, 484: 31, 487: 32}[dex]
    key = f'{code}/static-{rev}-5-{slot}-{dex}'
    folder = LAB / f'story-{dex}-{version}' / 'test-profile'
    log = max(folder.glob('*.log'), key=lambda p: p.stat().st_mtime_ns)
    result = parse_route(log)
    if not result or result[0] != key:
        raise ValueError('Missing Sinjoh run for '+key)
    route = result[1]
    if route['overrun_advances'] != 4 or route['target_frame'] != 0:
        raise ValueError('Unexpected Sinjoh frame for '+key)
    guide = ROOT / 'assets/guides' / (key+'.png')
    with Image.open(guide) as ref, Image.open(folder/'step-301.png') as prev, Image.open(folder/'step-302.png') as final:
        if any(im.size != (256,192) for im in (ref, prev, final)):
            raise ValueError('Expected upper screen only for '+key)
        def changed(im):
            return ImageChops.difference(ref.convert('RGB'), im.convert('RGB')).crop((16,153,232,184)).getbbox()
        if changed(final) or not changed(prev):
            raise ValueError('Wrong page for '+key)
    scene = {name:route[name] for name in ('tid','sid','pid','seed_at_input','party_ivs')}
    scene.update(button='A', offset=0, level=1, screenshot_sha256=hashlib.sha256(guide.read_bytes()).hexdigest())
    return key, (scene, route)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--import-results', action='store_true')
    parser.add_argument('--dex', type=int, choices=(483,484,487))
    parser.add_argument('versions', nargs='*')
    args = parser.parse_args()
    versions = args.versions or ['IP'+g+v for g in 'KG' for v in ('J-0','E-0','E-10','F-0','D-0','I-0','S-0')]
    results = dict(check(v,d) for v in versions for d in ([args.dex] if args.dex else (483,484,487)))
    for i,path in enumerate((SCENES,ROUTES)):
        data = json.loads(path.read_text('utf8'))
        for key,pair in results.items():
            if not args.import_results and data.get(key) != pair[i]:
                raise ValueError('Stale Sinjoh record for '+key)
            data[key] = pair[i]
        if args.import_results:
            path.write_text(json.dumps(dict(sorted(data.items())),indent=2)+'\n', encoding='utf8')
    print(len(results),'Sinjoh runs checked')
