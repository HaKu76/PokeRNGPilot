"""Regression for naming with an existing Continue pair. No emulator or save required."""
from pathlib import Path
from lupa.lua54 import LuaRuntime

source = Path("scripts/emerald_native.lua").read_text(encoding="utf8")
def part(a, b):
    i = source.index(a)
    return source[i:source.index(b, i)]

lua = LuaRuntime()
lua.compile(source)
lua.execute(
    part("local function distance(", "local initial=") +
    part("local function nextSeed(", "\n") + "\n" +
    part("local namedTid,", "-- RS initializes") +
    part("local function beforeRoll(", "local function startingMoney") +
    part("local function pressSid(", "local function battleStart") +
    """
function ids() return raw end
function seed() return current end
function tid() return t end
function startingMoney() return false end
function finish(v) stage=v end
local function report()
""" + part("   local pair=ids()\n   if namedTid", "   -- Reserve 65536") + """
 return pair
end
for _,game in ipairs({"BPEJ","BPRE","BPGJ"}) do
 frlg=game~="BPEJ"
 for _,value in ipairs({59476,0}) do
  raw=7307<<16
  t=value
  current=t
  namedTid=nil
  stage=0
  assert(report()==raw)
  beginSid(100,3)
  assert(stage==-8)
  confirmName()
  assert(report()==0)
  s=nextSeed(advanceSeed(t,100))>>16
  beginSid(100,3)
  assert(stage==3)
  stage,n,current=6,1,advanceSeed(press,1)
  checkSid()
  assert(stage==6)
  raw,current=t|(s<<16),advanceSeed(press,4)
  checkSid()
  assert(stage==4 and report()==raw)
 end
end
""")
print("Existing save and zero TID checks OK")
