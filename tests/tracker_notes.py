"""Compare packaged NDS notes with the original Lua tables and generation indices."""
import gzip
from pathlib import Path
import sys

from lupa import LuaRuntime

root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("work/ndstracker/ironmon_tracker/constants")
lua = LuaRuntime()
read_table = lua.eval("""function(text)
    local env = {Chars={accentedE="é"}, Graphics={TEXT={}},
                 MoveData={MOVE_CATEGORIES={}}, PokemonData={POKEMON_TYPES={}}}
    return assert(load("return "..text, "tracker data", "t", env))()
end""")
for kind, source, key, limits in (
    ("move", "MoveData", "MOVES", (467, 559)),
    ("ability", "AbilityData", "ABILITIES", (123, 164)),
):
    raw = (root / (source + ".lua")).read_text(encoding="utf8")
    literal = raw.split(f"{source}.{key}_MASTER_LIST = ", 1)[1].split("\n}", 1)[0]
    table = read_table(literal + "\n}")
    assert len(table) == limits[1] + 1
    for gen, limit in enumerate(limits, 4):
        path = Path(f"assets/ironmon/{kind}_notes{gen}.gz")
        assert path.read_bytes() == (Path("dist") / path).read_bytes()
        notes = gzip.decompress(path.read_bytes()).decode().splitlines()
        assert len(notes) == limit
        for n, note in enumerate(notes, 1):
            row = table[n + 1]
            assert int(row.id) == n
            expected = row.description
            if not isinstance(expected, str):
                expected = expected[gen if kind == "move" else gen - 3]
            assert expected == note, (kind, gen, n, expected, note)
        print(kind, gen, limit, "OK")

raw = (root / "ItemData.lua").read_text(encoding="utf8")
for gen, limit in ((4, 536), (5, 625)):
    literal = raw.split(f"ItemData.GEN_{gen}_ITEMS = ", 1)[1].split("\n}", 1)[0]
    table = read_table(literal + "\n}")
    path = Path(f"assets/ironmon/item_notes{gen}.gz")
    assert path.read_bytes() == (Path("dist") / path).read_bytes()
    notes = gzip.decompress(path.read_bytes()).decode().splitlines()
    assert len(notes) == limit == max(table.keys())
    expected = [""] * limit
    for key, row in table.items():
        if key:
            slot = {"Blue Apricorn": 486, "Yellow Apricorn": 487}.get(row.name, key)
            expected[slot-1] = row.description
    assert notes == expected, gen
    print("item", gen, sum(map(bool, notes)), "OK")
