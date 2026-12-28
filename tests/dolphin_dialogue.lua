-- Replay a pre-battle dialogue with a target in each opponent slot.
local dialogueSpecies={195,164,188,180,218,200,162}
for trial=0,15+3*#dialogueSpecies do
local ledian=trial==15+3*#dialogueSpecies
local meditite=trial==14
local square=trial>=15 and dialogueSpecies[1+(trial-15)//3]
local qwil=({11,19,27})[square and (trial-15)%3+1 or trial-10]
local mantine=trial==10
local slot=trial%6
local gap=({554,587,594,626})[trial-5]
local us=not qwil and not mantine and not gap and slot>=3
local code=us and "GC6E" or "GC6J"
local rng=us and 0x478c90 or 0x464360
local dex=ledian and 166 or meditite and 356 or square or qwil and 211 or mantine and 226 or 153+3*(slot%3)
local enemy=(us and 0x473070 or 0x45e750)-4+slot*0x138
local id=0x3e42e0
local seed=0xf179ed0f
local function advance(x,n)
 for i=1,n do x=(x*214013+2531011)&0xffffffff end
 return x
end
local mem={[us and 0x7efdcc or 0x75e088]=0x80400000,[id]=142010452,[rng-0x178]=ledian and 47 or meditite and 31 or qwil and 15 or mantine and 0xffffffff or gap and 3 or 204,[enemy]=370,[enemy+0x138]=295}
local function read(a) if a==rng then return seed end return mem[a] or 0 end
local request,header,held=true,nil,false
local states={}
local env=setmetatable({
 os={getenv=function(k)return k=="PRP_CODE" and code or "test123" end,remove=function()request=false return true end},
 io={open=function(path,mode)
  if mode=="r" and not request then return end
  return {read=function()if request==true then request=2 return 27,advance(seed,ledian and 88 or qwil and 504+qwil or mantine and 604 or gap and 800+gap or 80),12345,0,142010452,0,1,dex end end,
    write=function(_,line)if line:find(code) then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return code.."01" end,GetFrameCount=function()return 50 end,
 PressButton=function()held=true end,ReleaseButton=function()held=false end,
 LoadState=function()end,SaveState=function(_,file)states[#states+1]=file end
},{__index=_G})
assert(loadfile("scripts/dolphin.lua","t",env))()
env.onScriptStart()
env.onScriptUpdate()

assert(#states==1)
env.onStateSaved()
env.onScriptUpdate()
assert(#states==2)
env.onStateSaved()
local start=seed
for i=1,(qwil and 36 or mantine and 300 or gap and 32 or 36) do
 seed=advance(start,qwil and i*14 or gap and (i//4)*100 or i*2)
 env.onScriptUpdate()
end
assert(header:find(code.." 8 "),header)
seed=start
env.onStateLoaded()
for i=1,(mantine and 40 or 20) do
 seed=advance(start,qwil and i*14 or gap and (i//4)*100 or i*2)
 env.onScriptUpdate()
 if held then assert(not ledian or i==10) assert(not qwil or i==13) assert(not mantine or i==39) assert(not gap or i==11) break end
end
assert(held)
if mantine then
 for i=1,870 do env.onScriptUpdate() end
 mem[rng-0x178]=207
 env.onScriptUpdate()
 assert(not held)
end
if ledian or qwil or meditite then
 mem[rng-0x178]=ledian and 211 or meditite and 206 or 205
 for i=1,135 do env.onScriptUpdate() end
 assert(not held)
end
mem[enemy]=dex
mem[enemy+4]=12345
mem[enemy+0x60]=30
mem[enemy+0x8c]=90
env.onScriptUpdate()
assert(header:find(code.." 11 "),header)
end
print("Dialogue slots, Mantine chain Qwilfish, Quagsire, Flaaffy, Furret, Misdreavus, Slugma, Skiploom, Noctowl, Ledian and Meditite OK")
