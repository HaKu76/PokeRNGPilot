-- GC6J staircase encounters, from the field through the party check.
for _,row in ipairs({
 {207,0x304d20cd,487370,0xe6f750c6,1775825815,379133644,1,58,4},
 {234,2887340518,60959,0xfd984bac,1839046207,788525075,3,0xffffffff,8},
 {215,881057407,70090,3083731449,1158089241,747548171,0,0xffffffff,8},
 {221,1227583820,42676,0xc18177b3,1159644160,1039018202,0,0xffffffff,8},
}) do
local species,start,advance,pid,goal,iv,slot,scene,gap=table.unpack(row)
local level=43
local function jump(n)
 local v=start
 for i=1,n do v=(v*214013+2531011)&0xffffffff end
 return v
end
local rng,enemy=0x464360,0x45e750+slot*0x138
local seed=start
local mem={[0x3e42e0]=1237909503,[0x75e088]=0x80400000,[rng-0x178]=scene}
local function read(addr) return addr==rng and seed or mem[addr] or 0 end
local down=0
local request,saves,buttons,header=true,0,{},nil
local env=setmetatable({
 os={getenv=function(k)return k=="PRP_CODE" and "GC6J" or "abcd" end,remove=function()request=false return true end},
 io={open=function(path,mode)
  if mode=="r" and not request then return end
  return {read=function()if request~=true then return end request=2 return 30,goal,pid,iv,1237909503,0,1,species end,
   write=function(_,line)if line:find("GC6J") then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return "GC6J01" end,GetFrameCount=function()return 50 end,
 SetMainStickY=function(y) assert(y==(species==215 and 255 or 1)) down=down+1 end,
 PressButton=function(k) buttons[k]=true end,ReleaseButton=function(k) buttons[k]=nil end,
 LoadState=function()error("Unexpected rollback") end,SaveState=function()saves=saves+1 end
},{__index=_G})
assert(loadfile("scripts/dolphin.lua","t",env))()
env.onScriptStart()
env.onScriptUpdate()
assert(saves==1)
env.onStateSaved()
for i=1,1202 do
 if i==600 then mem[rng-0x178]=914 end
 env.onScriptUpdate()
end
seed=jump(advance-(gap==4 and 14532 or 14546))
env.onScriptUpdate()
assert(saves==2)
env.onStateSaved()
env.onScriptUpdate()
assert(buttons.B)
seed=jump(advance-gap)
for i=1,1300 do
 if i==280 then mem[rng-0x178]=0xffffffff end
 if i==1250 then mem[rng-0x178]=213 seed=goal end
 env.onScriptUpdate()
 if i==1140 then assert(buttons.A) end
end
assert(down==192)
mem[enemy-4]=species
mem[enemy]=pid
mem[enemy-4+0x60]=level
mem[enemy-4+0x8c]=114
for i,shift in ipairs({0,5,10,20,25,15}) do
 mem[enemy-4+0xa5+2*(i-1)]=(iv>>shift)&31
end
env.onScriptUpdate()
assert(header:find("GC6J 11 "),header)
assert(jump(advance)==goal)
end
print("GC6J Gligar, Stantler, Sneasel and Piloswine OK")
