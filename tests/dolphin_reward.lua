-- GC6J reward message. Cross the input seed by one call, then verify slot 3.
local enemy=0x45e750-4
local id=0x3e42e0
local seed=0xf179ed0f
local function advance(x,n)
 for i=1,n do x=(x*214013+2531011)&0xffffffff end
 return x
end
local mem={[0x75e088]=0x80400000,[id]=142010452,[0x4641e8]=204,[enemy]=370,[enemy+0x138]=295}
local function read(a) if a==0x464360 then return seed end return mem[a] or 0 end
local request,header,held=true,nil,false
local states={}
local env=setmetatable({
 os={getenv=function(k)return k=="PRP_CODE" and "GC6J" or "test123" end,remove=function()request=false return true end},
 io={open=function(path,mode)
  if mode=="r" and not request then return end
  return {read=function()return 24,advance(0xf179ed0f,1199684),0x638583a0,281913466,142010452,106,1,335 end,
    write=function(_,line)if line:find("GC6J") then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return "GC6J01" end,GetFrameCount=function()return 50 end,
 PressButton=function()held=true end,ReleaseButton=function()held=false end,
 SaveState=function(_,file)states[#states+1]=file end
},{__index=_G})
assert(loadfile("scripts/dolphin.lua","t",env))()
env.onScriptStart()
env.onScriptUpdate()
assert(#states==1)
env.onStateSaved()
for i=1,6 do env.onScriptUpdate() end
assert(header:find("GC6J 3 1199578 ",1,true),header)
local goal=advance(seed,1199578)
seed=advance(seed,1199378)
env.onScriptUpdate()
assert(#states==2 and states[2]==states[1]..".near.sav")
env.onStateSaved()
env.onScriptUpdate()
seed=advance(goal,1)
env.onScriptUpdate()
assert(held)
for i=1,40 do env.onScriptUpdate() end
assert(not held)
mem[0x4641e8]=0xffffffff
seed=advance(goal,102)
for i=1,60 do env.onScriptUpdate() end
assert(held)
mem[0x4641e8]=204
local a=enemy+2*0x138
mem[a],mem[a+4],mem[a+0x60],mem[a+0x8c]=335,0x638583a0,30,90
for i,shift in ipairs{0,5,10,20,25,15} do mem[a+0xa5+2*(i-1)]=(281913466>>shift)&31 end
env.onScriptUpdate()
assert(not held and header:find("GC6J 11 ",1,true),header)
print("GC6J Makuhita checkpoint, seed crossing and verification OK")
