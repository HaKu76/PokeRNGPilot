-- GC6J e-Reader: zero TID/SID, locked spread, menu exit and fourth enemy.
for _,row in ipairs({
 {212,50,0x886abbf2,349745,1593202525,0x9dc09dc3},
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
for i=1,advance-543 do seed=(seed*214013+2531011)&0xffffffff end
env.onScriptUpdate()
assert(saves==2)
env.onStateSaved()
env.onScriptUpdate()
assert(buttons.B)
for i=1,1000 do
 if i==280 then mem[rng-0x178]=0xffffffff end
 if i==980 then mem[rng-0x178]=14 end
 env.onScriptUpdate()
 if i==900 then assert(buttons.A) end
end
mem[enemy-4]=species
mem[enemy]=pid
mem[enemy-4+0x60]=level
mem[enemy-4+0x8c]=130
env.onScriptUpdate()
assert(header:find("GC6J 11 "),header)
end
print("GC6J Scizor, Mareep and Togepi OK")
