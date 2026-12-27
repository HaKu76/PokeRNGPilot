"""Read-only Colosseum and XD common_rel evolution and learnset checks."""
import gzip
from pathlib import Path
from struct import iter_unpack, unpack_from
import sys

from tracker_evolutions import ASSETS, NATIONAL, check_rule


def common_rel(stream):
    stream.seek(0x424)
    offset, size = unpack_from(">II", stream.read(8))
    stream.seek(offset)
    fst = stream.read(size)
    end = 12 * unpack_from(">I", fst, 8)[0]
    for name, start, length in iter_unpack(">III", fst[12:end]):
        if name >> 24 or not fst.startswith(b"common.fsys\0", end + name):
            continue
        stream.seek(start)
        fsys = stream.read(length)
        break
    else:
        raise ValueError("Missing common.fsys")
    assert fsys.startswith(b"FSYS")
    table, names, payload = unpack_from(">III", fsys, 0x40)
    # Japanese XD puts mail before common_rel.
    index = fsys[names:payload].split(b"\0").index(b"common_rel")
    header = unpack_from(">I", fsys, table + 4 * index)[0]
    offset = unpack_from(">I", fsys, header + 4)[0]
    tag, length, packed = unpack_from(">4sII", fsys, offset)
    assert tag == b"LZSS" and 0 < length < 4 * 1024 * 1024
    source = iter(fsys[offset+16:offset+packed])
    window = bytearray(4096)
    cursor = 4096 - 18
    data = bytearray()
    while len(data) < length:
        flags = next(source)
        for bit in range(8):
            if len(data) == length:
                break
            a = next(source)
            if flags & (1 << bit):
                count, ref = 1, None
            else:
                b = next(source)
                count, ref = (b & 15) + 3, a + ((b & 240) << 4)
            for n in range(count):
                value = a if ref is None else window[(ref+n) % 4096]
                data.append(value)
                window[cursor] = value
                cursor = (cursor + 1) % 4096
    assert len(data) == length
    return data


def verify(path):
    with path.open("rb") as stream:
        code = stream.read(4)
        if code[:3] not in (b"GC6", b"GXX"):
            return 0
        data = common_rel(stream)
    version, stride = (12, 284) if code[:3] == b"GC6" else (13, 292)
    start = data.index(bytes.fromhex("040000100002"))
    assert data.startswith(bytes.fromhex("040000200003"), start + stride)
    with gzip.open(ASSETS / f"dex{version}.gz", "rt", encoding="utf8") as file:
        rows = [line.rstrip("\n").split("\t") for line in file]
    party = {int(row[1]): row for row in rows if row[0] == "P"}
    rules = {int(row[1]): row[2:] for row in rows if row[0] == "E"}
    seen, children = set(), set()
    for slot, dex in enumerate(NATIONAL[1:412]):
        if not dex:
            continue
        pos = start + slot * stride
        assert data[pos-(155 if version==12 else 165)] == int(party[dex][2]), (code,dex,"catch rate")
        levels = iter_unpack(">BxH", data[pos+30:pos+110])
        assert ",".join(f"{lv}:{move}" for lv, move in levels if move) == party[dex][5], (code, dex)
        seen.add(dex)
        for method, arg, target in iter_unpack(">BxHH", data[pos:pos+30]):
            if not method:
                continue
            child = NATIONAL[target]
            assert int(party[child][3]) == dex
            children.add(child)
            zh, en = rules[child]
            if method == 16:
                assert version == 13 and {516:196, 517:197}[arg] == child
                shard = {516:"Sun Shard", 517:"Moon Shard"}[arg]
                assert shard in zh and shard in en and "220" in en
            else:
                # Colosseum retains day/night rows but has no usable clock.
                assert check_rule(7 if version == 12 else 5, method + (method >= 7), arg, child, zh, en), (code, dex, child)
    assert seen == set(party) and children == set(rules)
    print(code.decode(), len(seen), "learnsets,", len(children), "evolutions")
    return 1


if __name__ == "__main__":
    paths = [Path(x) for x in sys.argv[1:]] or Path("roms").rglob("*.iso")
    if not sum(verify(path) for path in paths):
        raise SystemExit("No supported GameCube images")
