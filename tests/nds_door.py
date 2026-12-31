"""Verify HGSS lab-door runs. Use --collect after nds-static-route.ps1 -Door."""
import argparse
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / 'tests/nds-door.json'
VERSIONS = {f'IP{game}{lang}' for game in 'KG' for lang in ('J-0','E-0','F-0','D-0','I-0','S-0','E-10')}


def verify(version, row):
    assert version in VERSIONS
    assert re.fullmatch(r'[0-9a-f]{64}', row['sha256'])
    assert Path(row['log']).name == row['log']
    log = ROOT / 'build/nds-lab' / ('door-'+version) / 'test-profile' / row['log']
    if log.is_file():
        assert hashlib.sha256(log.read_bytes()).hexdigest() == row['sha256']
    seed = int(row['seed'], 16)
    assert seed == 0x070A0000 + 26 + row['delay']
    slot = row['slot']
    assert slot in range(3)
    frame = row['frame'] - 4 * slot
    assert 0 < frame <= 1000000
    assert 1 <= len(row['tries']) <= 12
    assert row['tries'][0][0] == 0
    assert row['tries'][-1][2] == row['entry']
    assert all(left != 0 for _, left, _ in row['tries'][:-1])
    assert row['tries'][-1][1] == 0
    assert len(row['preview']) == 3
    for _, left, observed in row['tries']:
        position = (frame - left) & 0xffffffff
        assert position <= 1000000
        current = seed
        for _ in range(position):
            current = (current * 0x41C64E6D + 0x6073) & 0xffffffff
        assert current == int(observed, 16)
    for _ in range(frame):
        seed = (seed * 0x41C64E6D + 0x6073) & 0xffffffff
    assert seed == int(row['entry'], 16)
    for i, mon in enumerate(row['preview']):
        vals = []
        for _ in range(4):
            seed = (seed * 0x41C64E6D + 0x6073) & 0xffffffff
            vals.append(seed >> 16)
        pid = vals[0] | (vals[1] << 16)
        iv = (vals[2] & 32767) | ((vals[3] & 32767) << 15)
        assert mon == [152 + 3*i, f'{pid:08X}', iv]
    assert row['preview'][slot][1] == row['pid']


def collect(version, path, prediction=False):
    raw = path.read_bytes()
    text = raw.decode('utf-8-sig')
    game, seed, delay, pid, frame = re.match(
        r'(IP\w\w) (\w+) Delay (\d+) desired PID (\w+) frame (\d+)', text).groups()
    assert game == version[:4]
    assert 'Boot: 已命中 '+seed in text
    tries = re.findall(r'Lab entry wait (\d+), Seed (\w+), left (\d+)', text)
    preview = []
    prefix = 'Entry prediction ' if prediction else 'Door success '
    assert text.splitlines()[-1].startswith(prefix)
    for item in text.splitlines()[-1].removeprefix(prefix).split(' / '):
        member = list(map(int, item.split()))
        assert member[2] == 5
        if not prediction:
            assert member[29] == (42146 << 16 | 47293)
        preview.append([member[0], f'{member[1]:08X}', member[3]])
    row = dict(seed=seed, delay=int(delay), frame=int(frame), pid=pid,
               slot=[m[1] for m in preview].index(pid), entry=tries[-1][1],
               tries=[[int(w), int(left), value] for w, value, left in tries], preview=preview,
               log=path.name, sha256=hashlib.sha256(raw).hexdigest())
    if prediction:
        shot = path.with_name('step-401.png')
        assert shot.read_bytes() == (ROOT / 'docs/nds-ipkj-entry.png').read_bytes(), version
        row['screen'] = hashlib.sha256(shot.read_bytes()).hexdigest()
    verify(version, row)
    return row


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--collect', action='store_true')
    args = parser.parse_args()
    rows = json.loads(DATA.read_text('utf8')) if DATA.exists() else {}
    if args.collect:
        for version in sorted(VERSIONS):
            folder = ROOT / 'build/nds-lab' / ('door-'+version) / 'test-profile'
            for path in sorted(folder.glob('*.log'), reverse=True):
                if b'Door success ' in path.read_bytes():
                    rows[version] = collect(version, path)
                    break
            for path in sorted(folder.glob('*.log'), reverse=True):
                if b'Entry prediction ' in path.read_bytes() and version in rows:
                    prediction = collect(version, path, True)
                    if prediction['entry'] == rows[version]['entry']:
                        assert prediction['preview'] == rows[version]['preview']
                        rows[version]['prediction'] = prediction
                        break
    for version, row in rows.items():
        verify(version, row)
        if 'prediction' in row:
            verify(version, row['prediction'])
            assert row['prediction']['screen'] == hashlib.sha256(
                (ROOT / 'docs/nds-ipkj-entry.png').read_bytes()).hexdigest()
            assert row['prediction']['seed'] == row['seed']
            assert row['prediction']['log'] != row['log']
            assert row['prediction']['entry'] == row['entry']
            assert row['prediction']['preview'] == row['preview']
    print('Entry predictions verified against preview:', sum('prediction' in r for r in rows.values()))
    if args.collect:
        DATA.write_text(json.dumps(rows, sort_keys=True, indent=2)+'\n', encoding='utf8')
    print(f'{len(rows)}/14 door routes. Missing: {sorted(VERSIONS-set(rows))}')
    missing = sorted(v for v in VERSIONS if 'prediction' not in rows.get(v, {}))
    if missing:
        print('Missing entry predictions:', missing)
    if not args.collect and missing:
        raise SystemExit(1)
