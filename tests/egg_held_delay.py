"""Exercise final-step input and rollback with a synthetic mGBA clock."""
from pathlib import Path
from lupa.lua54 import LuaRuntime

source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
def part(start, end):
    i = source.index(start)
    return source[i:source.index(end, i)]

lua = LuaRuntime()
lua.compile(source)
lua.execute(
    part("local function distance(", "local initial=") +
    part("local nearby,", "local seedBot") +
    part("local function eggMatches(", "-- Emerald Start") +
    part("local function fieldStart(", "-- Battle layout") +
    part("local function advanceSeed(", "local function startingMoney") +
    part("local function retryHeld()", "\nend\nlocal function begin()") + """
end
function seed() return current end
function ids() return 123 end
function trainerReady() return true end
function beginRedraws() end
function finish(result) stage=result end
function daycare() return ready,1,actual end
emu={
 read8=function() return 2 end,
 saveStateBuffer=function() return current end,
 loadStateBuffer=function(_,v) current,ready=v,false return true end,
 setKeys=function(_,v) if v~=0 then
   assert(v==64)
   ready=true
   actual=distance(current,target)==delay and 0xc227 or 1
   attempts=attempts+1
 end end
}
for _,game in ipairs({0,1,3,4}) do
 rs,frlg=game<2,game>2
 for _,case in ipairs({{18,0,1},{17,0,2},{19,0,3},{21,21,1},{20,0,3},{18,17,1}}) do
  delay,attempts,current,ready,nearby=case[1],0,0x05a0,false,nil
  fieldStart(20,advanceSeed(current,400),0xdeafc227,0,123,case[2],64,1)
  for i=1,1500 do
   if stage~=8 and stage~=10 then break end
   current=advanceSeed(current,1)
   staticStep()
  end
  assert(attempts==case[3])
  if delay==20 or case[2]==17 then assert(stage==-1)
  else assert(stage==11 and left==delay) end
 end
end
""")
print("24 held delay cases OK")
