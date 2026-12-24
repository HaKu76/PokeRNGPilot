"""Exercise the panel's Lua reference decoder over every exported row."""
import gzip
from pathlib import Path

from lupa import LuaRuntime

source = Path("src/capture.cpp").read_text(encoding="utf8")
decoder = source[source.index("local reference={}"):source.index("local directory,wins=")]
# C++ concatenates adjacent raw literals before passing the script to Lua.
decoder = decoder.replace(')lua" R"lua(', '')
lua = LuaRuntime()
lua.execute("TrackerAPI={getExtensionSetting=function() return nil end}\n"+decoder)
lua.globals().PilotLanguage("ENGLISH")
data = gzip.decompress(Path("assets/ironmon/api3.gz").read_bytes())
assert data == gzip.decompress(Path("dist/assets/ironmon/api3.gz").read_bytes())
lua.globals().PilotReference(data.decode())
lua.execute("""
local api=TrackerAPI
for id=1,411 do
 local p=assert(api.getPokemonInfo(id))
 assert(p.pokemonID==id and #p.types==2 and #p.abilities==2 and #p.movelvls==2)
 if id<252 or id>276 then
  assert(p.bst>0 and p.weight>0 and p.catchRate>0 and p.expYield>0, id)
 end
 for _,levels in ipairs(p.movelvls) do
  for _,level in ipairs(levels) do assert(level>=1 and level<=100) end
 end
end
for id=1,354 do
 local m=assert(api.getMoveInfo(id))
 assert(tonumber(m.id)==id and m.name and m.category and m.type and m.summary,id)
end
for id=1,77 do
 local a=assert(api.getAbilityInfo(id))
 assert(a.id==id and a.name and a.description,id)
end
""")
counts = {"AXV":(167,692), "AXP":(167,692), "BPE":(195,855), "BPR":(192,654), "BPG":(192,654)}
for code, expected in counts.items():
    path = Path("assets/ironmon/api"+code+".gz")
    assert path.read_bytes()==(Path("dist")/path).read_bytes()
    records = gzip.decompress(path.read_bytes()).decode()
    lua.globals().PilotReference(data.decode()+records)
    api = lua.globals().TrackerAPI
    seen = {"R":set(), "T":set()}
    for row in records.splitlines():
        tag, ident = row[0], int(row[1:].split(" ",1)[0])
        assert ident not in seen[tag]
        seen[tag].add(ident)
        if tag=="T":
            info = api.getTrainerInfo(ident)
            assert info["class"].filename, (code,ident)
            info["class"].filename = "changed"
            assert api.getTrainerInfo(ident)["class"].filename!="changed"
        else:
            route = api.getRouteInfo(ident)
            assert route is not None
            if route.icon:
                icon = Path("assets/ironmon/maps")/(route.icon.filename+".png")
                assert icon.read_bytes()==(Path("dist")/icon).read_bytes()
                assert route.icon.getIconPath(route.icon)=="ironmon_tracker/images/maps/"+icon.name
            if route.area:
                assert ident in list(route.area.values()), (code,ident)
    assert (len(seen["R"]),len(seen["T"]))==expected
    if code in ("BPR","BPG"):
        assert api.getTrainerInfo(666)["class"].filename=="beauty"
        assert api.getRouteInfo(89).Walking[1].pokemonID==16
    else:
        first = api.getRouteInfo(17).Walking[1]
        assert [first.pokemonID[i] for i in range(1,4)]==[263,263,261]
        first.pokemonID[3]=0
        assert api.getRouteInfo(17).Walking[1].pokemonID[3]==261
    print(code, *expected)
print("TrackerAPI reference OK")
