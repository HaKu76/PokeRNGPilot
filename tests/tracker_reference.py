"""Exercise the panel's Lua reference decoder over every exported row."""
import gzip
from pathlib import Path

from lupa import LuaRuntime

source = Path("src/capture.cpp").read_text(encoding="utf8")
decoder = source[source.index("local reference={}"):source.index("local directory,wins=")]
lua = LuaRuntime()
lua.execute("TrackerAPI={}\n"+decoder)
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
print("TrackerAPI reference OK")
