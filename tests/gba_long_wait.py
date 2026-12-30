"""Exercise real stage 8 at long distances and across the input frame."""
from pathlib import Path
from lupa.lua54 import LuaRuntime

s = Path('scripts/emerald_native.lua').read_text(encoding='utf8')
def part(start, end):
    i = s.index(start)
    return s[i:s.index(end, i)]

lua = LuaRuntime()
lua.compile(s)
lua.execute(part('local function distance(', 'local initial=') +
            part('local function advanceSeed(', 'local function startingMoney') +
            part('local function staticStep()', 'local function begin()') + """
function seed() return current end
function finish(result) stage=result end
function rememberPrompt() end
function retryWild() stage=-2 end
emu={setKeys=function(_,v) pressed=v end,currentFrame=function() return n end}
for _,kind in ipairs({false,18}) do
 fieldKind=kind or nil
 wildTrial=kind and {} or nil
 for _,gap in ipairs({7993037,10000001,3000000000,4294967295}) do
  stage,n,left,key=8,10001001,gap,1
  current=0x71de0b87
  press=advanceSeed(current,gap)
  staticStep()
  assert(stage==8 and left==gap and pressed==0)
  current=advanceSeed(press,0xffffffff)
  staticStep()
  assert(stage==8 and left==1)
  current=advanceSeed(press,1)
  staticStep()
  assert(stage==(kind and -2 or -1) and pressed==0)
  if not kind then
   stage,current,left=8,press,1
   staticStep()
   assert(stage==10 and pressed==1)
  end
 end
end
""")
print("Long waits, missed inputs and exact A OK")

lua.execute("""
function emu:currentFrame() return 1 end
function advances() return 2 end
current,preliminary,pair,attempt,left=3,4,5,6,0
f={write=function(_,line) result=line end}
for _,v in ipairs({{8,false,8,6},{31,false,8,-31},{10,false,8,-10},{10,18,10,6},{11,false,11,6},{-1,false,-1,6}}) do
 stage,fieldKind=v[1],v[2] or nil
""" + part("   local boosted=stage==31", "   if stage==1 or stage==5") + """
 assert(result==string.format("1 2 3 4 5 %d %d 0\\n",v[3],v[4]))
end
""")
