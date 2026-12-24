"""Verify PF held/pickup offsets against equivalent shifted starting frames."""
import ctypes as c
from pathlib import Path

api = c.CDLL(str(Path('build/Nds/pilot_pf3.dll').resolve())).encounters
def results(q):
    out = (c.c_uint32 * 50000)()
    n = api((c.c_uint32 * len(q))(*q), len(q), out, 5000)
    assert 0 < n <= 5000, (q, n)
    return [out[i:i+10] for i in range(0, n*10, 10)]

checks = 0
for game in range(5):
    for method in (range(3) if game == 2 else range(3, 7)):
        q = [0]*45
        q[0:2] = game, 1
        q[5:7] = 200, 32
        q[11:13] = method, 1
        q[20:38] = [31]*18
        q[38:43] = 70, 0, 800, 8, 18 if game == 2 else 0
        assert results(q) == results(q+[0,0])
        for held, pickup in [(7,0),(0,9),(7,9)]:
            shifted = q.copy()
            shifted[5] += held
            shifted[40] += pickup
            expected = results(shifted)
            for row in expected:
                row[0] -= held
                row[6] -= pickup
            assert results(q+[held,pickup]) == expected, (game, method, held, pickup)
            checks += 1
print(checks, 'offset cases and 19 legacy comparisons OK')
