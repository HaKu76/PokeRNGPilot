"""Export original ndstracker move, ability and item descriptions without executing Lua."""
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


def export_items(source):
    text = source.read_text(encoding="utf8")
    for gen, limit, count in ((4, 536, 514), (5, 625, 606)):
        block = text.split(f"ItemData.GEN_{gen}_ITEMS = ", 1)[1].split("\n}", 1)[0]
        rows = [""] * limit
        for key, value in re.findall(r"^    \[(\d+)\] = \{.*?description = (.*?)\n    \}", block, re.M | re.S):
            ident = int(key)
            if not ident:
                continue
            # ndstracker's Gen 4 Blue and Yellow Apricorn keys are transposed.
            if gen == 4 and ident in (486, 487):
                ident = 973 - ident
            value = re.sub(r'"\s*\.\.\s*Chars\.accentedE\s*\.\.\s*"', "é", value)
            value = re.sub(r'"\s*\.\.\s*"', "", value)
            note = json.loads(value)
            assert not rows[ident-1] and len(note.splitlines()) == 1, (gen, ident)
            rows[ident-1] = note
        assert sum(map(bool, rows)) == count
        target = Path(f"assets/ironmon/item_notes{gen}.gz")
        target.write_bytes(gzip.compress("\n".join(rows).encode(), mtime=0))
        print(target, count)


if __name__ == "__main__":
    moves = Path(sys.argv[1] if len(sys.argv)>1 else "work/ndstracker/ironmon_tracker/constants/MoveData.lua")
    export_items(moves.with_name("ItemData.lua"))
    export(moves, "move", [467, 559], 5)
    export(moves.with_name("AbilityData.lua"), "ability", [123, 164], 2)
