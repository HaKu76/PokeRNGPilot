"""Gen VI original zone headers, wild encounter tables and NPC trainer scripts."""
from collections import defaultdict
from struct import unpack_from

from tracker_ctr_rom import garc, lz11, read


def zones(code, stream, idx):
    # The final file is a copy of every header. ORAS also has a second
    # aggregate file. Check every individual field against its own header.
    xy = code in ("EKJ", "EK2")
    count = 360 if xy else 536
    data = list(garc(read(stream, idx, "a/0/1/2" if xy else "a/0/1/3")))
    assert len(data) == count + (1 if xy else 2)
    assert len(data[count]) == count * 56
    for field, blob in enumerate(data[:count]):
        raw = lz11(blob)
        parts = 4 if xy else 5
        assert raw[:2] == b"ZO" and unpack_from("<H", raw, 2)[0] == parts
        bounds = unpack_from(f"<{parts+1}I", raw, 4)
        assert list(bounds) == sorted(bounds) and bounds[-1] <= len(raw)
        header, objects, _, wild, *_ = [raw[a:b] for a, b in zip(bounds, bounds[1:])]
        assert header == data[count][56*field:56*(field+1)], (code, field)
        assert len(wild) in (0, 392 if xy else 260)
        yield unpack_from("<H", header, 28)[0] & 1023, objects, wild


def locations(code, stream, idx):
    by_trainer = defaultdict(set)
    partners = {}
    for field, (_, objects, _) in enumerate(zones(code, stream, idx)):
        # Furniture, then 0x30-byte NPC records. Script 3000+n identifies
        # the trainer. A 5000+n partner is part of the same double battle.
        end, furniture, count = unpack_from("<IBB", objects)
        start = 12 + furniture * 20
        assert start + 48 * count <= 4 + end <= len(objects)
        for slot in range(count):
            script = unpack_from("<H", objects, start + 48*slot + 10)[0]
            if 3000 < script < 4000:
                by_trainer[script-3000].add(field)
            elif 5000 < script < 6000:
                assert script-5000 not in partners
                partners[script-5000] = field
    for key, field in partners.items():
        assert by_trainer[key] == {field}
    assert (len(by_trainer), len(partners)) == ((231, 14) if code.startswith("EK") else (389, 21))
    return dict(by_trainer)
