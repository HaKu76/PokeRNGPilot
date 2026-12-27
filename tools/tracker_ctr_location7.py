"""Gen VII zone -> world -> event data -> field trainer associations."""
from collections import defaultdict
from mmap import mmap, ACCESS_READ
from struct import iter_unpack, unpack_from

from tracker_ctr_rom import garc, lz11, read


def area_zones(stream, idx):
    # Each world holds an ordered table of (zone, area) pairs. Its order
    # within each area is also the subfile order for that area's events.
    headers, lookup = garc(read(stream, idx, "a/0/7/7"))
    worlds = unpack_from(f"<{len(lookup)//2}H", lookup)
    assert len(lz11(headers)) == 84 * len(worlds)
    result = defaultdict(list)
    seen = set()
    for world, packed in enumerate(garc(read(stream, idx, "a/0/9/1"))):
        wd = lz11(packed)
        assert wd[:4] == b"WD\x02\0"
        base, end, limit = unpack_from("<III", wd, 4)
        start = base + unpack_from("<I", wd, base+8)[0]
        assert 16 == base <= start <= end <= limit <= len(wd)
        for zone, area in iter_unpack("<HH", wd[start:end]):
            assert zone not in seen and worlds[zone] == world
            seen.add(zone)
            result[area].append(zone)
    assert seen == set(range(len(worlds)))
    return dict(result)


def sections(data, tag):
    assert data[:2] == tag
    count = unpack_from("<H", data, 2)[0]
    bounds = unpack_from(f"<{count+1}I", data, 4)
    assert bounds[0] >= 8 + count*4 and bounds[-1] <= len(data)
    assert list(bounds) == sorted(bounds)
    return [data[a:b] for a, b in zip(bounds, bounds[1:])]


def area_data(code, stream, idx, slot=0):
    # Read only the requested member of each 11-file area. Its neighbors
    # include large unrelated models, so avoid copying the whole archive.
    path = "a/0/8/2" if code in ("BND", "A2A") else "a/0/8/3"
    pos, size = idx[path]
    with mmap(stream.fileno(), 0, access=ACCESS_READ) as image:
        with memoryview(image)[pos:pos+size] as data:
            picked = [bytes(entry) for i, entry in enumerate(garc(data)) if i % 11 == slot]
    return picked


def locations(code, stream, idx):
    areas = area_zones(stream, idx)
    events = area_data(code, stream, idx)
    ultra = code.startswith("A2")
    assert len(events) == (336 if ultra else 251)
    assert set(areas) == set(range(len(events)))
    result = {}
    for area, packed in enumerate(events):
        if not ultra and area >= 240:
            # SM reserves the last eleven areas; their event archives are empty.
            assert packed == b"\x11" + bytes(7)
            continue
        event = sections(lz11(packed), b"ED")
        # Slot 9 also has the tag ET but contains different objects.
        groups = sections(event[7], b"ET")
        for zone, group in zip(areas[area], groups, strict=True):
            if not group:
                continue
            count = unpack_from("<I", group)[0]
            if count:
                assert unpack_from("<I", group, 64)[0] == 4 + 84*count <= len(group)
            for i in range(count):
                start = 4 + 84*i
                assert unpack_from("<I", group, start)[0] == 7
                # Actor id and graphics id precede the trainer script id.
                trainer = unpack_from("<I", group, start+52)[0] - 1000
                assert 0 < trainer <= (652 if ultra else 484) and trainer not in result
                result[trainer] = {zone}
    assert len(result) == (239 if ultra else 180)
    return result
