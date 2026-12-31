-- Replay a pre-battle dialogue with a target in each opponent slot.
local dialogueSpecies={195,164,188,180,218,200,162}
for trial=-12,20+3*#dialogueSpecies do
local ari=trial==16+3*#dialogueSpecies
local rai=trial==19+3*#dialogueSpecies
local vib=trial==18+3*#dialogueSpecies
local lab=trial==20+3*#dialogueSpecies
local gra=lab or trial==17+3*#dialogueSpecies
local ledian=trial>=15+3*#dialogueSpecies
local meditite=trial==14
local square=trial>=15 and dialogueSpecies[1+(trial-15)//3]
local qwil=({11,19,27})[square and (trial-15)%3+1 or trial-10]
local togetic=trial==-12
local shuckle=trial==-11 or trial==-10
local blue=trial==-7
local rematch=trial==-6 or trial==-8 or trial==-9
local chain=trial==10 or (trial<0 and not blue and not rematch)
local chainLead=trial==10 and 261 or 136
local slot=trial==-4 and 5 or trial%6
local gap=({554,587,594,626})[trial-5]
local us=not blue and not rematch and not lab and not rai and not vib and not qwil and not chain and not gap and slot>=3
local code=us and "GC6E" or "GC6J"
local rng=us and 0x478c90 or 0x464360
-- Use a generic encounter for the simulated slot-only cases, not a Johto starter in a battle room.
local dex=togetic and 176 or shuckle and 213 or trial==-9 and 235 or trial==-8 and 217 or blue and 159 or rematch and 156 or rai and 243 or vib and 333 or gra and 210 or ari and 168 or ledian and 166 or meditite and 356 or square or qwil and 211 or trial==-5 and 248 or trial==-4 and 400 or trial==-3 and 369 or trial==-2 and 376 or trial==-1 and 229 or chain and 226 or (gap or us) and 153+3*(slot%3) or 250
local enemy=(us and 0x473070 or 0x45e750)-4+slot*0x138
local id=0x3e42e0
local seed=0xf179ed0f
local function advance(x,n)
 for i=1,n do x=(x*214013+2531011)&0xffffffff end
 return x
end
local mem={[us and 0x7efdcc or 0x75e088]=0x80400000,[id]=142010452,[rng-0x178]=togetic and 1 or blue and 69 or rematch and 132 or lab and 0x45 or (gra or vib) and 0xffffffff or (rai or ari) and 69 or ledian and 47 or meditite and 31 or qwil and (qwil==19 and 0xffffffff or 15) or chain and 0xffffffff or gap and 3 or 204,[enemy]=370,[enemy+0x138]=295}
local function read(a) if a==rng then return seed end return mem[a] or 0 end
local request,header,held=true,nil,false
local states={}
local env=setmetatable({
 os={getenv=function(k)return k=="PRP_CODE" and code or "test123" end,remove=function()request=false return true end},
 io={open=function(path,mode)
  if mode=="r" and not request then return end
  return {read=function()
   -- First target cannot land on an even update. Keep the original
   -- checkpoint and replay only once for the following reachable target.
   if blue and request==true then request=2 return 30,advance(seed,105),12344,0,142010452,0,1,dex end
   if blue and request==2 then request=3 return advance(seed,308),12345,0 end
   if rematch and request==true then request=2 return 30,advance(seed,dex==235 and 11 or 9),12344,0,142010452,0,1,dex end
   if rematch and request==2 then request=3 return advance(seed,dex==235 and 12 or 10),12345,0 end
   if request==true then request=2 return 27,advance(seed,togetic and 112 or shuckle and 175 or rai and 400 or vib and 92 or gra and 74 or ari and 80 or ledian and 88 or qwil and 504+qwil or trial==-5 and 16038 or trial==-2 and 608 or chain and 604 or gap and 800+gap or 80),12345,0,142010452,0,1,dex end end,
    write=function(_,line)if line:find(code) then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return code.."01" end,GetFrameCount=function()return 50 end,
 PressButton=function()held=true end,ReleaseButton=function()held=false end,
 LoadState=function()end,SaveState=function(_,file)states[#states+1]=file end
},{__index=_G})
assert(loadfile("scripts/dolphin.lua","t",env))()
env.onScriptStart()
-- A valid room record overrides stale field requests, never menus or battle.
local probe=lab or dex==195 and qwil==19
local function room(value)
 mem[0x466380]=0x80003000
 mem[0x3000]=0x80004000
 mem[0x3004]=0x5001+value
 mem[0x400c]=value
end
if shuckle then
 if trial==-11 then
  mem[rng-0x178]=64
  room(32)
  env.onScriptUpdate()
  assert(#states==0 and header:find("GC6J -9 64 ",1,true),header)
  request=true
  for i=1,5 do env.onScriptUpdate() end
 end
 room(64)
end
if probe then
 local expected=lab and 69 or 15
 room(32)
 mem[rng-0x178]=expected
 env.onScriptUpdate()
 assert(#states==0 and header:find("GC6J -9 32 ",1,true),header)
 room(expected)
 request=true
 for i=1,5 do env.onScriptUpdate() end
 mem[rng-0x178]=911
 env.onScriptUpdate()
 assert(#states==0 and header:find("GC6J -9 911 ",1,true),header)
 mem[rng-0x178]=215
 request=true
 for i=1,6 do env.onScriptUpdate() end
 assert(#states==0 and header:find("GC6J -9 215 ",1,true),header)
 mem[rng-0x178]=32
 request=true
 for i=1,5 do env.onScriptUpdate() end
end
env.onScriptUpdate()

assert(#states==1)
env.onStateSaved()
env.onScriptUpdate()
assert(#states==2)
env.onStateSaved()
if togetic then
 local start=seed
 env.onScriptUpdate()
 assert(held)
 for attempt=1,2 do
  for i=1,170 do
   if i==143 then
    mem[rng-0x178]=200
    seed=advance(start,attempt==1 and 106 or 108)
   end
   env.onScriptUpdate()
  end
  if attempt==1 then
   seed,mem[rng-0x178]=start,1
   env.onStateLoaded()
   for i=1,5 do env.onScriptUpdate() end
   assert(held)
  end
 end
elseif shuckle then
 local start=seed
 env.onScriptUpdate()
 assert(held)
 seed=advance(start,169)
 for i=1,470 do env.onScriptUpdate() end
 seed=start
 env.onStateLoaded()
 for i=1,7 do env.onScriptUpdate() end
 assert(held)
 seed=advance(start,171)
 for i=1,570 do env.onScriptUpdate() end
 mem[rng-0x178]=64
 env.onScriptUpdate()
 assert(not held)
elseif rematch then
 for _,jump in ipairs(dex==235 and {2,2} or {1,2,1,2}) do
  for i=1,400 do env.onScriptUpdate() assert(not held) end
  seed=advance(seed,jump)
  env.onScriptUpdate()
 end
 assert(not held)
 env.onScriptUpdate()
 assert(#states==3)
 env.onStateSaved()
 env.onScriptUpdate()
 assert(held)
 if dex==235 then
  local other=enemy-0x138
  mem[other],mem[other+4],mem[other+0x60],mem[other+0x8c]=235,98765,51,110
  mem[enemy+0xd8]=55
 end
 mem[rng-0x178]=201
 for i=1,100 do env.onScriptUpdate() end
 assert(not held)
else
local start=seed
if probe then mem[rng-0x178]=0xffffffff end
for i=1,(blue and 150 or qwil and 36 or chain and 300 or gap and 32 or rai and 194 or 36) do
 seed=advance(start,qwil and i*14 or gap and (i//4)*100 or i*2)
 env.onScriptUpdate()
end
assert(header:find(code.." 8 "),header)
seed=start
env.onStateLoaded()
for i=1,(chain and 300-chainLead or 20) do
 seed=advance(start,qwil and i*14 or gap and (i//4)*100 or i*2)
 env.onScriptUpdate()
 if held then assert(not blue or i==13) assert(not ledian or i==10) assert(not qwil or i==13) assert(not chain or i==300-chainLead) assert(not gap or i==11) break end
end
assert(held)
if lab then mem[rng-0x178]=0x45 env.onScriptUpdate() end
if chain then
 for i=1,(trial<=-4 and 3650 or trial<0 and 2450 or 870) do env.onScriptUpdate() end
 mem[rng-0x178]=trial<0 and 227 or 207
 env.onScriptUpdate()
 assert(not held)
end
if blue then
 for i=1,136 do env.onScriptUpdate() end
 mem[rng-0x178]=215
 env.onScriptUpdate()
 assert(not held)
end
if ledian or qwil or meditite then
 mem[rng-0x178]=(ari or gra or vib or rai) and 215 or ledian and 211 or meditite and 206 or 205
 for i=1,135 do env.onScriptUpdate() end
 assert(not held)
end
end
mem[enemy]=dex
mem[enemy+4]=12345
mem[enemy+0x60]=30
mem[enemy+0x8c]=90
env.onScriptUpdate()
assert(header:find(code.." 11 "),header)
end
print("Shuckle, Smeargle, Ursaring, Croconaw and Quilava rematches, dialogue slots, Mantine, Absol, Houndoom, Tropius, Metagross, Tyranitar, Qwilfish, Quagsire, Flaaffy, Furret, Misdreavus, Slugma, Skiploom, Noctowl, Ledian, Ariados, Granbull, Vibrava, Raikou and Meditite OK")
