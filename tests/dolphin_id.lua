-- Replay the GC6J name prompt without opening Dolphin or touching saves.
local seed,trainer=0x6fdbc534,57913|(56561<<16)
local pauses=0
function PauseEmulation() pauses=pauses+1 end
local saves,loads,presses=0,0,0
local request=true
local header
function os.getenv(k) return k=="PRP_CODE" and "GC6J" or "test123" end
function GetGameID() return "GC6J01" end
function GetFrameCount() return 10509 end
function ReadValue32(a)
 if a==0x464360 then return seed end
 if a==0x75e088 then return 0x80400000 end
 return trainer
end
function ReadValue16() return 0 end
function ReadValue8() return 0 end
local saved,loaded
function SaveState(_,name) saves=saves+1 saved=name end
function LoadState(_,name) loads=loads+1 loaded=name end
local held,polls=false,0
function PressButton()
 if not held then presses=presses+1 end
 held,polls=true,polls+1
end
function ReleaseButton() held=false end
function os.remove() request=nil return true end
function io.open(path,mode)
 if mode=="r" and not request then return end
 return {close=function() end,read=function() if request==9 then return 9,0,0,0,0 end return 16,59476,60005,0x0566e17f,request==2 and 1125 or 0 end,
 write=function(_,line) if line:find("GC6J") then header=line end end}
end
local function advance(a,n)
 for i=1,n do a=(214013*a+2531011)&0xffffffff end
 return a
end
dofile("scripts/dolphin.lua")
onScriptStart()
onScriptUpdate()
assert(saves==1)
onStateSaved()
onScriptUpdate()
assert(presses==1)
for i=1,3 do onScriptUpdate() end
assert(held and polls==4)
onScriptUpdate()
assert(not held)
trainer=(advance(seed,1126)>>16)|(advance(seed,1127)&0xffff0000)
onScriptUpdate()
assert(loads==1 and header:find("GC6J 7 0 1125 1 "),header)
trainer=57913|(56561<<16)
onStateLoaded()
for i=1,6 do onScriptUpdate() end
assert(header:find("GC6J 3 1300"),header)
seed=advance(seed,1300)
onScriptUpdate()
assert(presses==2)
trainer=59476|(60005<<16)
onScriptUpdate()
assert(header:find("GC6J 4 1125") and loads==1,header)
print("GC6J calibration OK")
seed,trainer,request=0x6fdbc534,57913|(56561<<16),2
for i=1,6 do onScriptUpdate() end
assert(saves==2)
onStateSaved()
seed=advance(seed,1301)
onScriptUpdate()
assert(loads==2 and presses==2)
onStateLoaded()
for i=1,6 do onScriptUpdate() end
assert(header:find("GC6J %-8 0 0 0 "),header)
print("GC6J skipped target OK")

-- The reachable positions straddle 1300. The later one generates +1,
-- while the earlier one consumes one more advance after confirmation.
seed,request=0x6fdbc534,2
for i=1,6 do onScriptUpdate() end
onStateSaved()
onScriptUpdate()
seed=advance(seed,1299)
onScriptUpdate()
seed=advance(seed,2)
onScriptUpdate()
assert(presses==3)
trainer=(advance(seed,1126)>>16)|(advance(seed,1127)&0xffff0000)
onScriptUpdate()
assert(loads==3 and header:find("GC6J 7 0 1125 1 1"),header)
seed,trainer=0x6fdbc534,57913|(56561<<16)
onStateLoaded()
onScriptUpdate()
seed=advance(seed,1299)
onScriptUpdate()
assert(presses==4)
trainer=59476|(60005<<16)
onScriptUpdate()
assert(header:find("GC6J 4 1126"),header)
print("GC6J adjacent input OK")

-- Checkpoint replay must not overwrite the initial state used by Stop.
local initial=0x6fdbc534
local oldId=57913|(56561<<16)
local function checkpoint()
 seed,trainer,request=initial,oldId,2
 for i=1,6 do onScriptUpdate() end
 local start=saved
 onStateSaved()
 seed=advance(initial,1000)
 onScriptUpdate()
 assert(saved~=start and saved:match("near%.sav$"))
 return start
end
local start=checkpoint()
onStateSaved()
local function replay(count)
 for i=1,count do
  seed=advance(initial,1000+i)
  onScriptUpdate()
 end
 assert(held)
end
local function miss(delta)
 trainer=(advance(seed,delta+1)>>16)|(advance(seed,delta+2)&0xffff0000)
 onScriptUpdate()
 assert(loaded==saved and loaded~=start)
 trainer=oldId
 onStateLoaded()
end
replay(300)
miss(1129) -- four calls late, move five polls earlier
replay(295)
miss(1128) -- two calls early, bisect [295,300]
replay(297)
trainer=59476|(60005<<16)
onScriptUpdate()
assert(header:find("GC6J 4 1128"),header)
start=checkpoint()
request=9
onScriptUpdate()
onStateSaved()
assert(loaded==start and not held)
onStateLoaded()
print("GC6J checkpoint, bracket and cancel OK")

-- Same-TID fallback is opt-in. First candidate missed at the initial poll.
for _,enabled in ipairs({0,1}) do
 seed,trainer,request=0x6646a26f,oldId,true
 local open=io.open
 io.open=function(path,mode)
  local f=open(path,mode)
  if mode=="r" and f then
   f.read=function()return 16,31463,59025,0x6a3c3db1,1107,enabled end
  end
  return f
 end
 for i=1,6 do onScriptUpdate() end
 onStateSaved()
 seed=advance(seed,320)
 onScriptUpdate()
 onStateLoaded()
 seed=0x6646a26f
 for i=1,6 do onScriptUpdate() end
 if enabled==0 then
  assert(header:find("GC6J %-8 "),header)
 else
  assert(header:find("GC6J 3 766 ") and header:find(" 2 2647073990 2046851815"),header)
  seed=advance(seed,766)
  onScriptUpdate()
  trainer=31463|(31232<<16)
  onScriptUpdate()
  assert(header:find("GC6J 4 1107"),header)
 end
 io.open=open
end
print("GC6J TID fallback and exact SID lock OK")

-- GC6J, original name confirmation state. 54204 exists in the raw LCG
-- stream but no two-step input opportunity can reach it on this path.
for _,allowNext in ipairs({0,1}) do
 local open=io.open
 seed,trainer,request=0xced55fd9,2211812824,true
 io.open=function(path,mode)
  local f=open(path,mode)
  if mode=="r" and f then
   f.read=function()return 16,59476,54204,0xdd864746,0,allowNext,79 end
  end
  return f
 end
 local prior=saves
 for i=1,6 do onScriptUpdate() end
 if allowNext==0 then
  assert(saves==prior and header:find("GC6J %-12 "),header)
 else
  assert(saves==prior+1 and header:find(" 2 1520625230 2923030612 1197430009 2792"),header)
  onStateSaved()
  seed=0x475f54f9
  onScriptUpdate()
  assert(held)
  trainer=59476|(44601<<16)
  onScriptUpdate()
  assert(header:find("GC6J 4 1119 1119 0 "),header)
 end
 io.open=open
end
print("GC6J prediction, unreachable SID and first press OK")
-- Zero-filled trainer memory must not count until a new valid starter exists.
do
 local addr=0x3e42e0
 local mon=addr+4
 local pid=0
 seed,trainer,request=0xc9c502ce,0,true
 function ReadValue32(a)
  if a==0x464360 then return seed end
  if a==0x75e088 then return 0x80400000 end
  if a==mon+4 then return pid end
  return 0
 end
 function ReadValue16(a)
  if a==mon then return 197 end
  if a==mon+0x8c then return 90 end
  return 0
 end
 function ReadValue8(a) return a==mon+0x60 and 26 or 0 end
 local open=io.open
 function io.open(path,mode)
  local f=open(path,mode)
  if f and mode=="r" then f.read=function() return 16,0,0,seed,0 end end
  return f
 end
 dofile("scripts/dolphin.lua")
 onScriptStart()
 onScriptUpdate()
 onStateSaved()
 for i=1,8 do onScriptUpdate() end
 assert(header:find("GC6J 6 "),header)
 local previous=pauses
 pid=1234
 onScriptUpdate()
 assert(header:find("GC6J 4 "),header)
 assert(pauses==previous+1)
 for i=1,8 do onScriptUpdate() end
 assert(pauses==previous+1)
end
