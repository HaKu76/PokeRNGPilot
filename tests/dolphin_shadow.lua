-- A partially initialized enemy must be logged before it is displayable.
local records,messages={},{}
local a=0x45e750+2*0x138-4
local mem={[a]=335,[a+4]=0x12345678,[a+0x60]=30,[a+0xd8]=1}
local function read(addr) return mem[addr] or 0 end
local pending=false
local env=setmetatable({
 os={remove=function(path)assert(pending and path:match("/read%-pause$")) pending=false return true end,getenv=function(k) return k=="PRP_CODE" and "GC6J" or "test" end},
 io={open=function(path)
  if path:match("/read%-pause$") and not pending then return end
  if path:find("request") then return end
  return {write=function(_,...)
   if path:find("shadow.csv",1,true) then records[#records+1]=table.concat({...}) end
  end,flush=function()end,close=function()end}
 end},ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return "GC6J01" end,GetFrameCount=function()return 19 end,
 GetInputFrameCount=function()return 1 end,SetScreenText=function(s)messages[#messages+1]=s end
},{__index=_G})
assert(loadfile("scripts/dolphin.lua","t",env))()
env.onScriptStart()
env.onScriptUpdate()
assert(#messages==1)
mem[a+0x8c]=90
env.onScriptUpdate()
assert(messages[2]:find("Slot 3  PID 12345678",1,true))
env.onStateSaved()
env.onScriptUpdate()
env.onStateLoaded()
env.onScriptUpdate()
local log=table.concat(records)
for _,v in ipairs{"start,3,335,12345678,30,,1","change,3,335,12345678,30,0,1","save,3,335","load,3,335"} do
 assert(log:find(v,1,true),log)
end
print("GC6J Shadow monitor OK")
local pauses=0
env.PauseEmulation=function() pauses=pauses+1 end
env.onScriptUpdate()
assert(pauses==0)
mem[a+4]=0x98765432
mem[a+0x8c]=0
env.onScriptUpdate()
assert(pauses==1 and records[#records]:find("pause,3,335,98765432",1,true))
mem[a+0x8c]=90
env.onScriptUpdate()
assert(pauses==1)
pending=true
for i=1,15 do env.onScriptUpdate() end
assert(not pending and pauses==2)
