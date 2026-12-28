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
