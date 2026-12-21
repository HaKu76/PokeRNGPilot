-- Replay the GC6J name prompt without opening Dolphin or touching saves.
local seed,trainer=0x6fdbc534,57913|(56561<<16)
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
function SaveState() saves=saves+1 end
function LoadState() loads=loads+1 end
function PressButton() presses=presses+1 end
function ReleaseButton() end
function os.remove() request=nil return true end
function io.open(path,mode)
 if mode=="r" and not request then return end
 return {close=function() end,read=function() return 16,59476,60005,0x0566e17f,request==2 and 1125 or 0 end,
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
trainer=(advance(seed,1126)>>16)|(advance(seed,1127)&0xffff0000)
onScriptUpdate()
assert(loads==1)
trainer=57913|(56561<<16)
onStateLoaded()
for i=1,4 do onScriptUpdate() end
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
assert(header:find("GC6J %-8 "),header)
print("GC6J skipped target OK")
