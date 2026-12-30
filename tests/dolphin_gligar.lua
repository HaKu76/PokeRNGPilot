-- GC6J directional encounters, from the field through the party check.
for _,row in ipairs({
 {156,606464750,35238,2591501382,2893787580,1071835933,0,132,6,true},
 {156,606464750,35238,2591501382,2893787580,1071835933,0,132,6},
 {217,606464750,35238,2591501382,2893787580,1071835933,3,132,6},
 {235,606464750,35238,2591501382,2893787580,1071835933,3,132,6},
 {192,2287028691,36506,4282468726,3564148509,478556239,1,109,4},
 {225,2287028691,36506,4282468726,3564148509,478556239,0,109,4},
 {214,3634797179,35000,1368599424,2523177107,1071620549,2,0xffffffff,4},
 {227,1749360279,35000,2445379550,340085551,36900060,4,117,4},
 {241,4079929617,51101,1424024274,622052780,180068976,0,0xffffffff,8},
 {190,2771295015,58849,1080751706,1393457966,92164413,0,67,4},
 {198,3052134294,203567,3131116690,2397915647,45867772,3,0xffffffff,4},
 {205,3762639716,41404,1920123968,3208007776,857448701,0,0xffffffff,4},
 {207,0x304d20cd,487370,0xe6f750c6,1775825815,379133644,1,58,4},
 {234,2887340518,60959,0xfd984bac,1839046207,788525075,3,0xffffffff,8},
 {215,881057407,70090,3083731449,1158089241,747548171,0,0xffffffff,8},
 {221,1227583820,42676,0xc18177b3,1159644160,1039018202,0,0xffffffff,8},
}) do
local species,start,advance,pid,goal,iv,slot,scene,gap=table.unpack(row)
local walk=species==217 or species==235
local hideout=walk or species==156
local talk=hideout or species==192 or species==225
local level=species==156 and 30 or species==241 and 48 or species==227 and 47 or (talk or species==214) and 45 or 43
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
  return {read=function()if request~=true then return end request=2 return 30,goal,pid,iv,1237909503,0,hideout and 2 or 1,species end,
   write=function(_,line)if line:find("GC6J") then header=line end end,close=function()end}
 end},
 ReadValue8=read,ReadValue16=read,ReadValue32=read,
 GetGameID=function()return "GC6J01" end,GetFrameCount=function()return 50 end,
 SetMainStickX=function(x) assert((species==227 and x==255) or ((species==190 or species==205) and x==1)) down=down+1 end,
 SetMainStickY=function(y) if row[10] then assert(y==255) return end assert(species~=190 and species~=205 and y==((species==241 or species==214 or species==215) and 255 or 1)) down=down+1 end,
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
if row[10] then
 -- A stable summary should close directly without a calibration reload.
 mem[rng-0x178]=0xffffffff
 seed=jump(advance-62)
 for t=0,1261 do
  if t==500 then mem[rng-0x178]=911 end
  if t>=1104 and t%4==0 then seed=(seed*214013+2531011)&0xffffffff end
  env.onScriptUpdate()
 end
 assert(buttons.B,"expected predicted summary exit")
 mem[rng-0x178]=914
end
seed=jump(advance-gap)
for i=1,(species==241 and 6850 or 1300) do
 if i==280 then mem[rng-0x178]=0xffffffff end
 if hideout then
  if i==280 then seed=jump(advance-12) end
  if i==303 then seed=jump(advance-(species==235 and 10 or 6)) end
  if walk and i==700 then seed=jump(advance-(species==235 and 8 or 4)) end
  if i==950 then mem[rng-0x178]=201 seed=jump(advance-(species==217 and 0 or 4)) end
 elseif species==241 then
  if i==1454 then mem[rng-0x178]=123 end
  if i==2036 then mem[rng-0x178]=118 end
  if i==6800 then mem[rng-0x178]=227 seed=goal end
 elseif i==1250 then mem[rng-0x178]=species==227 and 222 or (talk or species==214) and 221 or (species==190 or species==198 or species==205) and 215 or 213 seed=goal end
 env.onScriptUpdate()
 if species==241 then
  if i==2160 or i==6480 then assert(buttons.A) end
  if i>=6800 then assert(not buttons.A) end
 elseif hideout then
  if i<303 or i>=950 then assert(not buttons.A) end
  if walk and i>=303 and i<393 then assert(not buttons.A) end
  if i==(walk and 393 or 303) then assert(buttons.A and not buttons.B) end
  if walk and i>=540 and i<700 then assert(not buttons.A) end
  if walk and i==700 then assert(buttons.A) end
  if i>=303 then assert(not buttons.B) end
 elseif i==1140 then assert(buttons.A) end
end
assert(down==(walk and 90 or talk and 0 or 192))
mem[enemy-4]=species
mem[enemy]=pid
mem[enemy-4+0x60]=level
mem[enemy-4+0x8c]=114
for i,shift in ipairs({0,5,10,20,25,15}) do
 mem[enemy-4+0xa5+2*(i-1)]=(iv>>shift)&31
end
if species==235 then
 env.onScriptUpdate()
 assert(not header:find("GC6J 11 "))
 mem[enemy-4+0xd8]=55
end
env.onScriptUpdate()
assert(header:find("GC6J 11 "),header)
assert(jump(advance)==goal)
end
print("GC6J Quilava field, Sunflora, Delibird, Heracross, Skarmory, Miltank, Aipom, Murkrow, Forretress, Gligar, Stantler, Sneasel and Piloswine OK")
