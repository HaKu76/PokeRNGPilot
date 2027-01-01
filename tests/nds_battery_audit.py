"""Read-only checks for the Japanese NDS handoff after running the exporters."""
import binascii
import json
import struct
from collections import Counter
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1] / "work/NDS-acceptance"
EXPECTED = dict(ADAJ=24, APAJ=24, CPUJ=32, IPKJ=48, IPGJ=48,
                IRBJ=40, IRAJ=40, IREJ=68, IRDJ=68)


def check(data, code):
    def crc(start, size):
        return binascii.crc_hqx(data[start:start+size], 0xffff).to_bytes(2, "little")

    if code.startswith("IR"):
        size, table, length, end = ((0xb0, 0x25f00, 0x94, 0xa2) if code[2] in "DE"
                                    else (0x68, 0x23f00, 0x8c, 0x9a))
        for base in (0, table + 256):
            t, u = base + 0x19400, base + table
            if not (crc(t, size) == data[t+size+2:t+size+4] == data[u+54:u+56]
                    and crc(u, length) == data[u+end:u+end+2]
                    and data[t+4:t+14] == "ＨＡＫＵ".encode("utf-16-le") + b"\xff\xff"):
                raise ValueError(f"Invalid trainer or table at {base:#x}")
    else:
        # Fresh Johto batteries can have just one initialized general block.
        offset, size, end = ((104, 0xcf18, 0xcf2a) if code == "CPUJ" else
                             (100, 0xf618, 0xf626) if code.startswith("IP") else
                             (100, 0xc0ec, 0xc0fe))
        valid = [i for i in (0, 0x40000) if crc(i, size) == data[i+end:i+end+2]]
        if not valid or any(data[i+offset:i+offset+10].hex() != "b300ac00b600c000ffff" for i in valid):
            raise ValueError("Missing valid general block or unexpected name")


def exchange_targets():
    project = ROOT.parents[1]
    names = (project/'assets/gen3/species_zh.txt').read_text('utf-8-sig').splitlines()
    targets = {}
    for key, route in json.loads((project/'tests/nds-routes.json').read_text('utf8')).items():
        if not key.startswith(('IREJ/static-1-', 'IRDJ/static-1-')):
            continue
        code, scene = key.split('/')
        _, _, category, index, dex = scene.split('-')
        if category not in ('7','8'):
            continue
        label = ('阿铁' if category=='7' else '琉璃')+'-'+names[int(dex)-1]
        targets[code,label] = (int(category=='7'), int(index), route['tid'], route['sid'])
    for code in ('IREJ','IRDJ'):
        if {(g,i) for (rom,_),(g,i,_,_) in targets.items() if rom==code} != {
                (g,i) for g in (0,1) for i in range(12)}:
            raise ValueError(f'Missing exchange targets for {code}')
    return targets


def check_exchange(data, target):
    gender, index, tid, sid = target
    for base in (0,0x26000):
        def word(offset):
            return struct.unpack_from('<H',data,base+offset)[0]
        if (data[base+0x19421]!=gender or word(0x20212)!=index or word(0x1e218)!=10510
                or word(0x1ff40)!=290-gender or word(0x1e212)!=290-gender
                or (word(0x19414),word(0x19416))!=(tid,sid)):
            raise ValueError(f'Wrong exchange or trainer at {base:#x}')


def audit():
    counts = Counter()
    exchanges = exchange_targets()
    for path in ROOT.rglob("*"):
        if path.resolve() != path:
            raise ValueError(f"Linked path: {path}")
        if path.is_dir():
            continue
        code = path.relative_to(ROOT).parts[0]
        info = path.stat()
        if (code not in EXPECTED or path.suffix != ".sav" or info.st_nlink != 1
                or info.st_size != 0x80000 or code not in path.name):
            raise ValueError(f"Unexpected handoff file: {path}")
        try:
            data = path.read_bytes()
            check(data, code)
            target = exchanges.pop((code,path.parent.name),None)
            if target is not None:
                check_exchange(data,target)
        except ValueError as exc:
            raise ValueError(f"{path}: {exc}") from exc
        counts[code] += 1
    if exchanges:
        raise ValueError(f'Missing exchange batteries: {list(exchanges)}')
    if counts != EXPECTED:
        raise ValueError(f"Unexpected battery counts: {counts}")
    print(f"{sum(counts.values())} HAKU batteries verified: {dict(counts)}")


if __name__ == "__main__":
    audit()
