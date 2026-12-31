-- Replay measured GC6J Snag Ball traces without emulation.
local f=assert(io.open("scripts/dolphin.lua","r"))
local source=f:read("*a")
f:close()
local fn=assert(source:match("(local function catchBreakout.-\nend)\nlocal function catchTick"))
local breakout=assert(load(fn.."\nreturn catchBreakout"))()
local cases={
 {9843,1640,15140},{9887,1800,15118},{9889,2000,10462},
 {9882,1640,15088},{9864,1640,15159},{9871,1640,15046},
 {9856,1640,15024},{9854,1640,15029},{9842,1640,15121},
 {9854,1680,15702},{9842,1680,15659},{9863,1640,15057},{9802,1640,15111},{9874,1800,15145}
}
for i,r in ipairs(cases) do
 local c={fast=true}
 assert(not breakout(c,1440,r[1]))
 assert(breakout(c,r[2],r[3])==(i~=3))
 assert(not breakout(c,1600,10043))
 assert(not breakout(c,2000,10462))
 assert(not breakout(c,2000,10505))
 assert(not breakout(c,1600,0xffffffff))
 assert(not breakout({fast=false},r[2],r[3]))
 assert(not breakout({fast=true},r[2],r[3]))
end
print("GC6J capture breakout OK")

-- Issue #1. Exercise the production sampler, battle copy and timeout paths
-- in the same lexical scope as the script. The memory image is synthetic.
local file=assert(io.open("scripts/dolphin.lua"))
local program=file:read("*a")
file:close()
local test=[=[
local sp=0x400000
local owner,pid=0x12345678,12345
local function setup(region)
 code,map,stride,party=region,maps[region],0x138,0x300000
 local m=catchScripts[region]
 local slot,ef=m[1],m[2]
 local mem={[ef-8]=16,[ef-3]=0x120040ef,[ef+1]=0xf0,
  [slot+0x1c]=0x80000138+sp,[sp]=0x80000060+sp,[sp+4]=m[3],
  [sp-0x40]=0x80000000+sp,[sp-0x14]=4,[sp+16]=0x43300000,
  [sp+24]=0x43300000,[sp+20]=66049,[sp+28]=257}
 ReadValue32=function(a)return mem[a] or 0 end
 ReadValue16,ReadValue8=ReadValue32,ReadValue32
 return mem,slot,ef
end
do
 local mem,slot,ef=setup("GC6E")
 mem[sp+4],mem[sp-64],mem[sp-52]=0x802142e0,0x80000000+sp-32,4
 mem[sp-28],mem[sp-32]=0x801fbb38,0x80000000+sp
 mem[sp+20],mem[sp+28],mem[sp-20]=0x44000,527,0x80473b54
 local function probe()
  local c={seed=0x3ac1cf64}
  mem[slot]=0x80000000+ef-3
  sampleThrow(c,c.seed,1)
  mem[slot]=0x80000000+ef
  sampleThrow(c,0x77594245,2)
  return c
 end
 local c=probe()
 assert(c.offset==3340 and c.k==4 and c.keep)
 mem[sp-52]=3
 assert(not probe().keep)
end
for _,v in ipairs({{"GC6J",0x5742774e,0x0f805e83,2763,0x6602e784},
 {"GC6E",0x5f6d044f,0x18db72f6,3361,0x09c38363},{"GC6E",0x3ec04247,0x18db72f6,3465,0x09c38363}}) do
 local mem,slot,ef=setup(v[1])
 local function sample(c,prior)
  if prior then mem[slot]=0x80000000+ef-3 sampleThrow(c,prior,1) end
  mem[slot]=0x80000000+ef
  return sampleThrow(c,v[5],2)
 end
 local c={seed=v[2]}
 assert(distance(c.seed,v[3])==v[4])
 assert(sample(c,v[2]) and c.offset==v[4] and c.keep)
 assert(not sample({seed=v[2]}))
 assert(not sample({seed=v[2]},v[3]))
 mem[sp-20]=0
 assert(not sample({seed=v[2]},v[2]))
 mem[sp-20]=4
 mem[slot+28]=1
 assert(not sample({seed=v[2]},v[2]))
 mem[slot+28]=0x80000138+sp
 for _,x in ipairs({{-36,1},{-4,17}}) do
  mem[sp+x[1]]=x[2]
  c={seed=v[2]}
  assert(not sample(c,v[2]) and c.keep and not c.offset)
  mem[sp+x[1]]=0
 end
end
local mem=setup("GC6E")
local a=0x46e1e4
local copy=map[3]-0x38-0x5230+0xb1c
local c={owner=owner,dex=159,pid=pid,keep=true,seed=1,seen={}}
mem[a],mem[a+4],mem[a+0x60],mem[a+0x8c],mem[a+0x14]=159,pid,30,90,owner
assert(caughtInBattle(c,true) and not caughtInBattle(c))
mem[copy],mem[copy+4],mem[copy+8]=0x80000000+a,159,pid
assert(caughtInBattle(c) and not catchStored(c))
mem[a+0x14]=1
assert(not caughtInBattle(c))
local state,paused
catchReport=function(x)state=x end
PauseEmulation=function()paused=true end
ReleaseButton=function()end
LoadState=function()error("unexpected rollback")end
capture,phase,steps,active=c,3,4400,true
catchTick(1,owner)
assert(state==-4 and paused and not active)
mem[a+0x14]=owner
capture,phase,steps,active=c,3,2000,true
catchTick(1,owner)
assert(state==3 and phase==11 and not active)

-- Real request parser and state callbacks, synthetic US battle.
local slot,ef
mem,slot,ef=setup("GC6E")
local loads,saves,request=0,0,true
dir,tick="abcd",1
io={open=function(_,mode)
 if mode=="r" and request then return {
  read=function()return 31,777,pid,0,owner,1,0,159 end,close=function()end} end
end}
os={remove=function() request=false return true end}
SaveState=function()saves=saves+1 end
LoadState=function()loads=loads+1 end
PressButton=function()end
catchPresent=function()return true end
local seed=1
while nextSeed(seed)>>16<50000 do seed=seed+1 end
control(seed,owner)
assert(active and phase==1 and saves==1 and capture.token==777)
onStateSaved()
mem[slot]=0x80000000+ef-3
control(seed,owner)
mem[slot]=0x80000000+ef
mem[sp-20],mem[sp+20],mem[sp+28]=0,0xff0000,math.floor(math.sqrt(0xff0000))
control(nextSeed(seed),owner)
assert(loads==1 and phase==7 and capture.k==0 and capture.offset==1)
onStateLoaded()
assert(state==-1 and not active and not capture)
]=]
assert(load(program..test,"issue1","t",setmetatable({},{__index=_G})))()
print("GC6J / GC6E throw samples OK")
