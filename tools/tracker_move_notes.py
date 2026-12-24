"""Export original ndstracker move and ability descriptions without executing Lua."""
import gzip
import json
from pathlib import Path
import re
import sys


def export(source, kind, limits, variants):
    text = source.read_text(encoding="utf8")
    if kind == "ability":
        text = text.split("AbilityData.BATTLE_MSGS_MASTER_LIST", 1)[0]
    tables = {4: [], 5: []}
    for block in re.split(r'^(?:\t|    )\{\s*$', text, flags=re.M):
        key = re.search(r'^\s+id = "?(\d+)"?,', block, re.M)
        if not key or int(key[1]) == 0:
            continue
        ident = int(key[1])
        value = re.split(r'\n(?:\t|    )\}', block.split("description = ", 1)[1], 1)[0].strip()
        value = re.sub(r'"\s*\.\.\s*Chars\.accentedE\s*\.\.\s*"', "é", value)
        value = re.sub(r'"\s*\.\.\s*"', "", value)
        if value.startswith("{"):
            entries = json.loads("[" + value[1:-1].rstrip().rstrip(",") + "]")
            assert len(entries) == variants, ident
        else:
            entries = [json.loads(value)] * variants
        for gen, rows in tables.items():
            if ident > limits[gen-4]:
                continue
            entry = entries[variants - 2 + (gen - 4)]
            assert ident == len(rows)+1 and entry and len(entry.splitlines()) == 1, ident
            rows.append(entry)
    assert [len(rows) for rows in tables.values()] == limits
    if kind == "move":
        assert "Halves the target" in tables[4][152] and "Halves the target" not in tables[5][152]
    else:
        assert "full HP" not in tables[4][4] and "full HP" in tables[5][4]
    for gen, rows in tables.items():
        target = Path(f"assets/ironmon/{kind}_notes{gen}.gz")
        target.write_bytes(gzip.compress("\n".join(rows).encode(), mtime=0))
        print(target, len(rows))


if __name__ == "__main__":
    moves = Path(sys.argv[1] if len(sys.argv)>1 else "work/ndstracker/ironmon_tracker/constants/MoveData.lua")
    export(moves, "move", [467, 559], 5)
    export(moves.with_name("AbilityData.lua"), "ability", [123, 164], 2)
