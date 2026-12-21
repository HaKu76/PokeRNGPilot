"""Build the Gen III TrackerAPI reference from Ironmon and vanilla GBA data."""
import gzip
from pathlib import Path

from lupa import LuaRuntime, lua_type

source = Path("work/iron/ironmon_tracker")
assets = Path("assets/ironmon")


def encode(value):
    # A tab-delimited, typed tree. No Lua code is evaluated by the panel.
    if lua_type(value) == "table":
        keys = sorted(value.keys(), key=str)
        yield "t"+str(len(keys))
        for key in keys:
            yield from encode(key)
            yield from encode(value[key])
    elif isinstance(value, bool):
        yield "b1" if value else "b0"
    elif isinstance(value, (int, float)):
        yield "n"+str(value)
    else:
        assert isinstance(value, str) and "\0" not in value, value
        yield "s"+value.replace("\r", "").replace("\n", " ").replace("\t", " ")


def personal():
    tables = {}
    for path in Path("roms").glob("*.gba"):
        data = path.read_bytes()
        code = data[172:176].decode("ascii", errors="ignore")
        if code not in ("AXVJ", "AXPJ", "BPEJ", "BPRJ", "BPGJ"):
            continue
        base = data.index(bytes([45,49,49,45,65,65,12,3,45,64]))-28
        tables[code] = [tuple(data[base+28*i+j] for j in (6,7,8,9,18,22,23)) for i in range(412)]
    assert len(tables)==5 and all(t==tables["BPEJ"] for t in tables.values())
    return tables["BPEJ"]


def export():
    lua = LuaRuntime()
    lua.execute("""
        Constants={BLANKLINE="---"}
        GameSettings={game=2}
        function ScreenResources(t) end
        function GameResources(t) Resources={Game=t} end
    """)
    for module in ("data/PokemonData", "data/MoveData", "data/AbilityData", "Languages/English"):
        lua.execute((source/(module+".lua")).read_text(encoding="utf-8-sig"))
    env = lua.globals()
    env.MoveData.updateResources()
    env.AbilityData.updateResources()
    pokemon = env.PokemonData.Pokemon
    types = env.PokemonData.TypeIndexMap
    data = personal()
    for i in range(1,412):
        p = pokemon[i]
        first, second, p.catchRate, p.expYield, p.friendshipBase, a, b = data[i]
        p.pokemonID = i
        p.types = lua.table_from([types[first], types[second] if first!=second else ""])
        p.abilities = lua.table_from([a,b])
    rows = []
    for key, table, count in (("P",pokemon,411),("M",env.MoveData.Moves,354),("A",env.AbilityData.Abilities,77)):
        assert len(table)==count
        for i in range(1,count+1):
            rows.append(key+str(i)+" "+"\t".join(encode(table[i]))+"\n")
    (assets/"api3.gz").write_bytes(gzip.compress("".join(rows).encode(),mtime=0))


if __name__ == "__main__":
    export()
