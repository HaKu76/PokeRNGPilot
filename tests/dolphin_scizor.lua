-- GC6J e-Reader: zero TID/SID, locked spread, menu exit and fourth enemy.
for _,row in ipairs({
 {212,50,0x572862dd,10000000,1593202525,0x9dc09dc3},
 {175,20,0x4160cc5e,1926843,3714161539,0xe605e607},
 {179,37,0xb7050f7e,1914225,3395770361,0xa428a42b},
}) do
local species,level,start,advance,goal,pid=table.unpack(row)
local rng,enemy=0x464360,0x45e750+3*0x138
local seed=start
local mem={[0x75e088]=0x80400000,[rng-0x178]=128}
local function read(addr) return addr==rng and seed or mem[addr] or 0 end
local request,saves,buttons,header=true,0,{},nil
local env=setmetatable({
 os={getenv=function(k)return k=="PRP_CODE" and "GC6J" or "abcd" end,remove=function()request=false return true end},
 io={open=function(path,mode)
  if mode=="r" and not request then return end
  return {read=function()if request~=true then return end request=2 return 30,goal,pid,0,0,0,1,species end,
   write=function(_,line)if line:find("GC6J") then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return "GC6J01" end,GetFrameCount=function()return 50 end,
 SetMainStickY=function(y)buttons.y=y end,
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
local function jump(count)
 for i=1,count do seed=(seed*214013+2531011)&0xffffffff end
 env.onScriptUpdate()
end
if species==175 then
 -- Fast Snag List: save before the long B animation, then enter Summary.
 jump(advance-19000)
 jump(420)
 assert(saves==2)
 env.onStateSaved()
 for i=1,7 do jump(400) end
 assert(buttons.B)
 for i=1,100 do jump(148) end
 mem[rng-0x178]=0xffffffff
 env.onScriptUpdate()
 for i=1,1100 do
  if i==500 then mem[rng-0x178]=911 end
  env.onScriptUpdate()
 end
 assert(buttons.y==255)
 for i=1,558 do
  for k=1,3 do env.onScriptUpdate() end
  jump(1)
 end
 env.onScriptUpdate()
 assert(buttons.B)
else
 jump(advance-1203)
 assert(saves==1)
 for i=1,60 do jump(5) end
 assert(saves==1)
 jump(5)
 assert(saves==2)
 env.onStateSaved()
 jump(355)
 assert(buttons.B)
end
local confirmAt=species==179 and 720 or 600
for i=1,1000 do
 if i==280 then mem[rng-0x178]=0xffffffff end
 if i==980 then mem[rng-0x178]=14 end
 env.onScriptUpdate()
 if i<confirmAt then assert(not buttons.A) end
 if i==confirmAt then assert(buttons.A and not buttons.B) end
end
mem[enemy-4]=species
mem[enemy]=pid
mem[enemy-4+0x60]=level
mem[enemy-4+0x8c]=130
env.onScriptUpdate()
assert(header:find("GC6J 11 "),header)
end
print("GC6J Scizor, Mareep and Togepi OK")
