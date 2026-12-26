"""GC6J Shadow search and forward verification using the bundled PF library."""
import ctypes as c
from pathlib import Path

dll = c.CDLL(str(Path(__file__).resolve().parents[1] / "dist" / "pilot_pf3.dll"))
rows = (c.c_uint * 1000000)()
for packed, pid in [(857710014, 0x0624E602), (914761850, 0x638583A0)]:
    iv = [(packed >> (5*i)) & 31 for i in range(6)]
    query = (c.c_uint * 45)(5, 4, 1, 0, 0, 0, 1, 142010452, 0, 0, 3, 0, 296, 0, *iv, *iv)
    count = dll.encounters(query, 45, rows, 100000)
    assert count > 0
    seeds = [rows[i+4] for i in range(0, count*10, 10) if rows[i+1] == pid]
    assert seeds
    for seed in seeds:
        query[1], query[4] = 0, seed
        assert dll.encounters(query, 45, rows, 1) == 1
        assert rows[1] == pid and rows[5] == packed and rows[8] != 0
    query[1] = 4
    query[8] = 1 << ((pid % 25 + 1) % 25)
    assert dll.encounters(query, 45, rows, 100000) == 0
# Temporary title-screen IDs and the loaded save must not share a shiny result.
query = (c.c_uint * 45)(5, 4, 1, 0, 0, 0, 1, 247666615, 0, 0, 3, 0, 296, 0,
                         30, 30, 30, 0, 30, 0, *([31] * 6))
assert dll.encounters(query, 45, rows, 100000) == 1
assert (rows[4], rows[1], rows[8]) == (0xA29A5090, 0x3D9624E0, 1)
query[7] = 142010452
assert dll.encounters(query, 45, rows, 100000) == 0
query[1], query[4], query[10] = 0, 0xA29A5090, 0
assert dll.encounters(query, 45, rows, 1) == 1
assert (rows[1], rows[8]) == (0x3D9624E0, 0)
print("GC6J Searcher and Generator OK")

for version in (5, 6):
    assert dll.cubeList(version, 2, rows, 512) == 1
    assert rows[:3] == [0, 385, 5]
    query = (c.c_uint * 45)(version, 0, 2, 0, 1234, 0, 1, 0, 0, 0, 0, 0, 385, 0,
                             *([0] * 6 + [31] * 6))
    assert dll.encounters(query, 45, rows, 1) == 1
    assert (rows[1], rows[5]) == (2584532483, 777780799)
    query[1] = 4
    for i in range(6):
        query[14+i] = query[20+i] = (rows[5] >> (5*i)) & 31
    count = dll.encounters(query, 45, rows, 100000)
    assert any(rows[i+1] == 2584532483 for i in range(0, count*10, 10))
print("Channel Searcher and Generator OK")
# Compare each gender filter to the unfiltered results, including Channel.
for version, category, slot, species in [(5, 0, 25, 333), (5, 1, 0, 296), (6, 2, 0, 385)]:
    query = (c.c_uint * 45)(version, 0, category, slot, 1234, 0, 2000, 0, 0, 0, 0, 0, species, 0,
                             *([0] * 6 + [31] * 6))
    def generate_gender(value):
        query[42] = value
        size = dll.encounters(query, 45, rows, 100000)
        assert size >= 0
        return [tuple(rows[i:i+10]) for i in range(0, size*10, 10)]
    all_rows = generate_gender(0)
    assert all_rows
    for value in (1, 2, 3):
        assert generate_gender(value) == [r for r in all_rows if r[9] == value-1]
    print(species, [sum(r[9] == g for r in all_rows) for g in range(3)])
    if species == 333:
        query[1] = 4
        for i in range(6):
            query[14+i] = query[20+i] = (all_rows[0][5] >> (5*i)) & 31
        hits = generate_gender(0)
        assert hits
        for value in (1, 2, 3):
            assert sorted(generate_gender(value)) == sorted(r for r in hits if r[9] == value-1)
