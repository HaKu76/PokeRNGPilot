"""Build the Gen III TrackerAPI reference from Ironmon and vanilla GBA data."""
import gzip
import re
import shutil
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
        tables[code] = [tuple(data[base+28*i+j] for j in (6,7,8,9,18,22,23,16)) for i in range(412)]
    assert len(tables)==5 and all(t==tables["BPEJ"] for t in tables.values())
    return tables["BPEJ"]


def export_routes():
    versions = (("AXV","Ruby",1,"RubySapphire"), ("AXP","Sapphire",1,"RubySapphire"),
                ("BPE","Emerald",2,"Emerald"), ("BPR","FireRed",3,"FRLG"), ("BPG","LeafGreen",3,"FRLG"))
    maps = assets/"maps"
    maps.mkdir(exist_ok=True)
    for code, color, game, group in versions:
        lua = LuaRuntime()
        lua.execute("""
            Constants={BLANKLINE="---"}
            Utils={formatSpecialCharacters=function(s) return s end,
                   inlineIf=function(a,b,c) if a then return b else return c end end}
            GameSettings={}
        """)
        env = lua.globals()
        env.GameSettings.game = game
        env.GameSettings.versioncolor = color
        for module in ("RouteData", "TrainerData"):
            lua.execute((source/"data"/(module+".lua")).read_text(encoding="utf-8-sig"))
        env.RouteData.initialize()
        env.TrainerData["setupTrainersAs"+group]()
        # FRLG 666 is class 73, overlapping Beauty and BirdKeeper in the upstream ranges.
        if game == 3:
            env.TrainerData.Trainers[666]["class"] = env.TrainerData.Classes.Beauty
        # Restore the shared icon method in the panel after decoding data.
        for icon in env.RouteData.Icons.values():
            icon.getIconPath = None
            shutil.copyfile(source/"images/maps"/(icon.filename+".png"), maps/(icon.filename+".png"))
        rows = []
        for key, table in (("R", env.RouteData.Info), ("T", env.TrainerData.Trainers)):
            for i, row in sorted(table.items()):
                assert isinstance(i,int) and i>0
                rows.append(key+str(i)+" "+"\t".join(encode(row))+"\n")
        (assets/f"api{code}.gz").write_bytes(gzip.compress("".join(rows).encode(),mtime=0))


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
        first, second, p.catchRate, p.expYield, p.friendshipBase, a, b, _ = data[i]
        p.pokemonID = i
        p.types = lua.table_from([types[first], types[second] if first!=second else ""])
        p.abilities = lua.table_from([a,b])
    # Keep the panel independent of extension startup and Lua availability.
    classes = {"STATUS":0, "PHYSICAL":1, "SPECIAL":2}
    gba = bytes(classes[env.MoveData.Moves[i].category.upper()] for i in range(1,355))
    (assets/"categories3.bin").write_bytes(gba)
    flags = bytearray()
    for i in range(1,355):
        move = env.MoveData.Moves[i]
        priority = int((move.priority or "0").replace(" ", "").replace("--", "-"))
        assert -7 <= priority <= 5
        flags.append((priority+8)*2+int(bool(move.iscontact)))
    (assets/"moveflags3.bin").write_bytes(flags)
    (assets/"gender3.bin").write_bytes(bytes(row[-1] for row in data[1:]))
    move_data = Path("work/ndstracker/ironmon_tracker/constants/MoveData.lua").read_text(encoding="utf8")
    nds = bytes(classes[c] for c in re.findall(r"category = MoveData\.MOVE_CATEGORIES\.(PHYSICAL|SPECIAL|STATUS),", move_data))
    assert len(nds)==559
    for gen, game, stride, offset, count, moves in [(4,"pt",44,16,493,467),(5,"b2w2",76,18,649,559)]:
        raw = Path(f"work/pf-latest/Core/Resources/Personal/Gen{gen}/personal_{game}.bin").read_bytes()
        ratios = bytes(raw[n*stride+offset] for n in range(1,count+1))
        assert [ratios[i-1] for i in (1,25,29,32,81)]==[31,127,254,0,255]
        (assets/f"gender{gen}.bin").write_bytes(ratios)
        (assets/f"categories{gen}.bin").write_bytes(nds[:moves])
    rows = []
    for key, table, count in (("P",pokemon,411),("M",env.MoveData.Moves,354),("A",env.AbilityData.Abilities,77)):
        assert len(table)==count
        for i in range(1,count+1):
            rows.append(key+str(i)+" "+"\t".join(encode(table[i]))+"\n")
    (assets/"api3.gz").write_bytes(gzip.compress("".join(rows).encode(),mtime=0))


def export_nds_themes():
    root=Path("work/ndstracker/ironmon_tracker/constants")
    groups=(root/"PokemonData.lua").read_text(encoding="utf8").split("baseIndex = ")
    graphics=(root/"Graphics.lua").read_text(encoding="utf8")
    accents=dict(re.findall(r"((?:LIGHT|DARK)_(?:POSITIVE|NEGATIVE)) = 0xFF([0-9A-F]{6})",graphics))
    rows={}
    for index,group in enumerate(groups):
        base=int(group.split(",")[0]) if index else 0
        themes=re.findall(r'theme = "([^"]*)"',group)
        assert index or len(themes)==649
        for number,theme in enumerate(themes,1):
            key=base*32+number if index else number*32
            colors=theme.upper().split()[:11]
            # Scrafty and Cubchoo have a repeated seventh digit upstream.
            colors=[c[:6] if c in ("FFFFFFF","0000000") else c for c in colors]
            assert key not in rows and len(colors)==11 and all(re.fullmatch("[0-9A-F]{6}",c) for c in colors)
            # PokemonThemeManager.formatPokemonTheme chooses contrast by upper text.
            if colors[0] in ("FFFFFF","000000"):
                tone="LIGHT" if colors[0]=="FFFFFF" else "DARK"
                colors[2:4]=[accents[tone+"_POSITIVE"],accents[tone+"_NEGATIVE"]]
            rows[key]=" ".join(colors)
    assert len(rows)==687
    (assets/"nds-themes.txt").write_bytes("".join(f"{k} {v}\n" for k,v in sorted(rows.items())).encode())


def export_themes():
    text=(source/"Constants.lua").read_text(encoding="utf-8-sig")
    colors=dict(re.findall(r'\["([^"]+)"\] = "((?:[0-9A-F]{6} ){11}[01] [01])"',text))
    def ordered(key):
        body=text.split(key+" = {",1)[1].split("}",1)[0]
        return re.findall(r'"([ A-Za-z0-9]+)"',body)
    names=ordered("PRELOADED_THEMES")
    keys=ordered("THEMECOLORS")
    assert len(keys)==11 and len(names)==14
    (assets/"themes.txt").write_bytes("".join(f"{name}|{colors[name]}\n" for name in names).encode())
    rows=['// Generated by tools/tracker_api.py from Ironmon Constants.lua.', 'R"lua(',
          'Constants.OrderedLists={THEMECOLORS={"'+'","'.join(keys)+'"},',
          ' PRELOADED_THEMES={"'+'","'.join(names)+'"}}','Constants.PreloadedThemes={']
    rows.extend(f' ["{name}"]="{colors[name]}",' for name in names)
    Path("src/TrackerThemes.inc").write_bytes(("\n".join(rows)+'\n}\n)lua"\n').encode())


def export_pixels():
    text=(source/"Constants.lua").read_text(encoding="utf-8-sig")
    table=text.split("Constants.PixelImages = {",1)[1].split("\n}",1)[0]
    table=re.sub(r"--[^\n]*","",table)
    names=re.findall(r"^\s*([A-Z_]+)\s*=",table,re.M)
    assert len(set(names))==len(names)==48
    drawing=(source/"Drawing.lua").read_text(encoding="utf-8-sig")
    rows=['// Generated by tools/tracker_api.py. Ironmon Tracker, assets/ironmon/LICENSE.txt.', 'R"lua(']
    for name in ("Colors","ColorEffects"):
        colors=drawing.split(name+" = {",1)[1].split("}",1)[0]
        rows.append("Drawing."+name+"={"+colors.strip()+"}")
    rows.append("Constants.PixelImages={")
    for line in table.splitlines():
        line=line.strip()
        if line:
            if sum(map(len,rows))>12000 and ')lua"' not in rows:
                rows.extend([')lua"', 'R"lua('])
            rows.append(line)
    rows.extend(["}",')lua"',""])
    Path("src/TrackerPixels.inc").write_bytes("\n".join(rows).encode("ascii"))


def export_languages():
    """Package data, never executable Lua. Load one resource section on demand."""
    rows = []
    for path in sorted((source / "Languages").glob("*.lua")):
        vm = LuaRuntime()
        vm.execute("function ScreenResources(t) S=t end function GameResources(t) G=t end")
        vm.execute(path.read_text(encoding="utf-8-sig"))
        for group, table in (("Game.", vm.globals().G), ("", vm.globals().S)):
            for name in sorted(table.keys()):
                if name.startswith(("Gacha", "Stream")):
                    continue
                if group:
                    for index in sorted(table[name].keys(), key=str):
                        entry = "\t".join(encode(table[name][index]))
                        rows.append(f"{path.stem.upper()}.{group}{name}.{index} {entry}\n")
                row = "\t".join(encode(table[name]))
                assert len(row.encode()) < 65536, name
                rows.append(path.stem.upper()+"."+group+name+" "+row+"\n")
    def names(key):
        return Path(f"assets/gen3/{key}_zh.txt").read_text(encoding="utf-8-sig").splitlines()

    dex = names("species")
    species = [int(row.split()[0]) for row in (assets/"species.txt").read_text().splitlines()]
    zh = {
        "Game.PokemonNames": [dex[i-1] if i else "none" for i in species[:411]],
        "Game.MoveNames": names("moves")[1:355],
        "Game.AbilityNames": names("abilities")[:77],
        "Game.ItemNames": (assets/"items3_zh.txt").read_text(encoding="utf-8-sig").splitlines()[1:377],
    }
    for name, values in zh.items():
        for index, value in enumerate(values, 1):
            rows.append(f"CHINESE.{name}.{index} s{value}\n")
        rows.append("CHINESE."+name+" "+"\t".join(encode(vm.table_from(values)))+"\n")
    (assets/"languages.gz").write_bytes(gzip.compress("".join(rows).encode(), mtime=0))


if __name__ == "__main__":
    export_languages()
    export_pixels()
    export_themes()
    export_nds_themes()
    export()
    export_routes()
