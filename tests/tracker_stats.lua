local file=assert(io.open("scripts/emerald_native.lua"))
local source=file:read("*a")
file:close()
assert(load(source))
-- Lilycove: the ordinary list opens on Exit. The seven-entry list opens
-- on Slateport instead. Exercise every combination, including first visits.
do
 local menu=assert(source:match("(local function ferryMenu.-)local function hasKeyItem"))
 local bag,flags={},{}
 local function flag(i)return flags[i] end
 local env=setmetatable({emu={read16=function(_,addr)return bag[addr] or 0 end}},{__index=_G})
 local selectTicket=assert(load(menu.." return ferryMenu","ferry","t",env))()
 local tickets={{275,0x8b3,0x1ae},{370,0x8e0,0x1db},{371,0x8d5,0x1af},{376,0x8d6,0x1b0}}
 for mask=0,31 do
  flags={[0x864]=true,[0x1d0]=mask&16~=0}
  local list={0}
  if flags[0x1d0] then list[#list+1]=1 end
  for i,t in ipairs(tickets) do
   bag[0x5d8+4*(29-i)]=t[1]
   flags[t[2]],flags[t[3]]=mask&(1<<(i-1))~=0,true
   if flags[t[2]] then list[#list+1]=t[1] end
  end
  for _,t in ipairs(tickets) do
   local dir,steps=selectTicket(0,flag,t[1])
   if flags[t[2]] then
    local scrolling=#list==6
    assert(dir==(scrolling and 128 or 64))
    assert(list[scrolling and 1+steps or #list+1-steps]==t[1])
    flags[t[3]]=false
    assert(not selectTicket(0,flag,t[1]))
    flags[t[3]]=true
   else assert(not dir) end
  end
  bag={}
  for _,t in ipairs(tickets) do assert(not selectTicket(0,flag,t[1])) end
 end
end
local turnRow=assert(source:match('if own>=0 and attack.turn then [^\n]+'))
for _,case in ipairs({{0,0,1},{1,2,3},{0,255,256},{-1,2},{0,nil}}) do
 local line
 local ctx={own=case[1],attack={turn=case[2]},f={write=function(_,s)line=s end}}
 assert(load(turnRow,"battle-turn","t",ctx))()
 assert(line==(case[3] and "battle-turn "..case[3].."\n" or nil))
end
local report=assert(source:match('f:write%(read%(flagsAddr%)&8.-%)'))
for _,flags in ipairs{0,1,8,9,0x48,0x2008,0x10001} do
 local seen
 local env={flagsAddr=16,f={write=function(_,s) seen=s end},
  read=function(addr) assert(addr==16) return flags end}
 assert(load(report,"encounter classification","t",env))()
 assert(seen==((flags&8)==0 and "encounter3 W\n" or "encounter3 T\n"))
end
local repelBody=assert(source:match("(local function repelSteps.-)local function gameStats"))
for _,test in ipairs{{true,false,0x1382},{false,false,0x13de},{false,true,0x1040}} do
 local value
 local mock={rs=test[1],frlg=test[2],emu={read8=function(_,address)
  assert(address==0x02001000+test[3])
  return value
 end}}
 local steps=assert(load(repelBody.."return repelSteps","repel","t",mock))()
 for _,n in ipairs{250,200,100,1,0,251,255} do
  value=n
  assert(steps(0x02001000)==(n>=1 and n<=250 and n or nil))
 end
end
local rivalSource=assert(source:match("(local function rivalName.-)local function partyNames"))
assert(source:find('f:write(opponent',1,true)<source:find('f:write("rival-name ',1,true))
for _,jp in ipairs{true,false} do
 local endAt=8
 local env={string=string,jp=jp,emu={read8=function(_,a)
  local index=a-0x02003a4c
  assert(index>=0 and index<(jp and 5 or 7))
  return index==endAt and 255 or 1+index
 end}}
 local name=assert(load(rivalSource.." return rivalName","rival","t",env))()
 assert(name(0x02000000)==(jp and "J00010002000300040005" or "L0001000200030004000500060007"))
 endAt=1
 assert(name(0x02000000)==(jp and "J0001" or "L0001"))
end
local inventorySource=assert(source:match("(local function inventory.-)local tracking,check"))
for _,case in ipairs{{true,false,0x560,0x740,0x600},{false,true,0x310,0x54c,0x430},{false,false,0x560,0x790,0x650}} do
 local key=case[1] and 0 or 0xabcd
 local ram={[1]=0x02001000,[case[3]]=93|((3~key)<<16),[case[4]]=138|((2~key)<<16),[case[5]]=4|((7~key)<<16)}
 local ctx={rs=case[1],frlg=case[2],block2=1,heals={},table=table,
  read=function(a)return ram[a] or 0 end,
  emu={read16=function(_,a)assert(a==0x02001000+(case[2] and 0xf20 or 0xac)) return key end}}
 local inventory=assert(load(inventorySource.." return inventory","bag","t",ctx))()
 local _,balls,stones,contents=inventory(0)
 assert(contents=="93 3 138 2" and stones==1 and balls=="balls 0 0 0 7 0 0 0 0 0 0 0 0")
end
local fishingBody=assert(source:match("(local fishing={}.-)local inputLog="))
local flags,terrain,result=0,0,0
local memory=setmetatable({flagsAddr=100,code=string.unpack("<I4","BPEE"),en=true,emu={read8=function(_,addr)
 if addr==0x080000bc then return 0 end
 assert(addr==104)return terrain
end,read16=function(_,addr)
 assert(addr==0x20375f0)
 return result
end},read=function(addr)assert(addr==100)return flags end},{__index=_G})
local fishing=assert(load(fishingBody.."return fishing","area","t",memory))()
assert(not fishing:area(1,1,0,0,0,nil))
assert(fishing:area(2,1,0,0,0,1)=="wild-area Walking")
terrain=4
assert(fishing:area(3,1,0,0,0,2)=="wild-area Surfing")
terrain=3
assert(fishing:area(4,1,0,0,0,3)=="wild-area Underwater")
flags=1024
assert(fishing:area(5,1,0,0,0,4)=="wild-area Static")
flags,terrain,result=0,0,1
assert(not fishing:area(6,1,0,1,0,nil))
assert(fishing:area(7,1,0,1,0,5)=="wild-area RockSmash")
result=0
assert(fishing:area(8,1,0,1,0,5)=="wild-area RockSmash")
assert(fishing:area(9,1,0,2,0,6)=="wild-area Walking")
assert(fishing:area(10,1,1,2,264,7)=="fishing-rod 264")
for _,rod in ipairs{262,263,264} do
 assert(not fishing:sample(1,99,10,rod,123))
 assert(not fishing:sample(5,99,11,rod,nil))
 assert(fishing:sample(10,99,11,4,123)=="fishing-rod "..rod)
 assert(fishing:sample(20,99,11,2,123)=="fishing-rod "..rod)
 assert(not fishing:sample(30,99,11,rod,124))
 assert(not fishing:sample(40,99,12,4,125))
 assert(not fishing:sample(50,100,13,rod,126))
 assert(not fishing:sample(5,100,14,rod,127))
 assert(fishing:sample(10,100,15,rod,128))
 assert(not fishing:sample(11,100,15,rod,nil))
 assert(not fishing:sample(12,100,15,rod,128))
end
local historySource=assert(source:match("(local inputLog=.-)local function update%(%)"))
local events=assert(load(historySource.." return inputLog"))()
for n=10,15 do events:sample(n,n==12 and 1 or 0) end
assert(events:report(15,0)=="pal-history 15 10 0 12 1 13 0\n")
events:sample(16,0)
assert(events:report(16,0)=="pal-history 16 10 0 12 1 13 0\n")
assert(events:report(5,2)=="pal-history 5 5 2\n")
for n=6,3620 do events:sample(n,n%2) end
assert(#events.changes==3601 and events:report(3620,0):match("^pal%-history 3620 20 0 21 1 "))
do
 local body=assert(source:match('(local second="%-"%s+if battlers==4.-)if own>=0 and attack.line'))
 local trainer=assert(source:match('(if opponent~="%-" or second~="%-" then f:write%(trainerParty%(%)%) end)'))
 local function check(left,right)
  local output={}
  local function blank()return "" end
  local ctx={f={write=function(_,v)output[#output+1]=v end},party=0,enemy=1000,mons=2000,
   read=function()return 8 end,attack={},battlers=4,own=0,count=2,foe=left=="-" and 65535 or 0,partner=1,right=right,opponent=left,
   member=function()return "right" end,trainerParty=function()return "trainer" end,
   battleTypes=function(_,slot)return "slot"..slot end,fieldSummary=blank,sideSummary=blank,
   volatileSummary=blank,delayedSummary=blank}
  assert(load(body..trainer,"double","t",ctx))()
  return table.concat(output," ")
 end
 local right=check("-",1)
 assert(right:find("slot0 slot1 slot7") and right:find("trainer") and not right:find("slot6"))
 assert(check("left",-1):find("slot0 slot6 slot1"))
 assert(not check("-",-1):find("trainer"))
end
local partySource=assert(source:match("(local attacks=.-)%-%- Append tracker snapshots"))
for _,case in ipairs{{true,false,0x202fc7a,0x202ff5e},{false,true,0x20385e2,0x20386ae},{false,false,0x203886a,0x2038bca}} do
 for _,jp in ipairs{true,false} do
  local ram={[jp and case[3] or case[4]]=265,[88]=27,[86]=27,[188]=27,[186]=0,[288]=40,[286]=40}
  local mode=8
  local ctx={rs=case[1],frlg=case[2],jp=jp,enemy=0,table=table,ipairs=ipairs,
   flagsAddr=999,read=function(a)if a==999 then return mode end return ram[a] or 0 end,emu={read16=function(_,a)return ram[a] or 0 end},
   pokemon=function(a)return a==200 and "320 99 15 0" or "74 77 12 0" end}
  local snapshot=assert(load(partySource.." return trainerParty","trainer","t",ctx))()
  ram[32]=25<<16 ram[44]=1|(2<<16) ram[48]=3|(4<<16) ram[52]=0x08070605
  for i=90,98,2 do ram[i]=i end
  local values="trainer-stats 265 27 90 92 96 98 94 27 0 0 0 0 0 40 0 0 0 0 0\ntrainer-gear 265 1 5 2 6 3 7 4 8 25"..string.rep(" 0",18).."\n"
  assert(snapshot()=="trainer-party 265 2 74 12 74 12 320 15\n"..values)
  mode=9 ram[286]=0 assert(snapshot():match("^trainer%-party 265 6 "))
  mode=8 ram[286]=40 ram[186]=27 assert(snapshot()=="trainer-party 265 0 74 12 74 12 320 15\n"..values)
  ram[186]=0
  for _,m in ipairs{0,10,72} do mode=m assert(snapshot()=="") end
 end
end
local latch=assert(source:match("(local initial=.-)local function advances"))
for _,jp in ipairs{false,true} do
 local timer=jp and 0x03002384 or 0x030022e4
 local ram={[timer]=123,[0x02020000]=0}
 local function r(addr)return ram[addr] or 0 end
 local seed=0x8fa59fb6
 local ctx={jp=jp,read=r,emu={read16=function(_,a)return r(a)end},seed=function()return seed end}
 local tick=assert(load(latch.." return function()trackEmeraldSeed() return initial end","origin","t",ctx))()
 assert(tick()==0)
 seed=123 assert(tick()==123)
 ram[timer]=456 seed=0x8fa59fb6 assert(tick()==123)
 seed=0x87654321
 ram[jp and 0x0203ad74 or 0x0203b0a8]=seed
 ram[jp and 0x0203b9f8 or 0x0203bd2c]=seed
 assert(tick()==seed)
 seed=0 assert(tick()==0)
end
-- Replay the AXVJ boot seed between report polls and a changed FRLG timer.
local tracking=assert(source:match("(local function distance.-)local stage,n,trial"))
for _,jp in ipairs{false,true} do
 local timer,v=0,0x766d
 local env={math=math,rs=true,jp=jp,seed=function() return v end,tid=function() return timer end,
  emu={read16=function(_,addr) assert(addr==(jp and 0x3001700 or 0x3001790)) return timer end}}
 local tick,report=assert(load(tracking.." return trackSeed,advances","seed","t",env))()
 -- AXPF Rev 0 captured at fast boot. The first callback is after the
 -- additional intro call, with RTC Seed 002E and the timer at 194.
 env.emu.currentFrame=function()return 198 end
 timer,v=194,531095259
 local late,count=assert(load(tracking.." return trackSeed,advances","seed","t",env))()
 late()
 assert(count()==195,"late RTC attachment during intro")
 env.emu.currentFrame=function()return 65536+198 end
 local wrapped,unknown=assert(load(tracking.." return trackSeed,advances","seed","t",env))()
 wrapped()
 assert(unknown()~=195,"do not infer a boot seed from a wrapped timer")
 timer,v=5,29142039
 tick()
 assert(report()==5,"late RTC attachment")
 timer,v=0,0x766d
 tick()
 for n=1,888 do
  timer=n
  v=(v*0x41c64e6d+0x6073)%4294967296
  tick()
 end
 assert(v==0xf20a6e45 and report()==888)
 env.rs,env.frlg=false,true
 for _,origin in ipairs{0,12345,65535} do
  timer,v=origin,(origin*0x41c64e6d+0x6073)%4294967296
  tick()
  assert(report()==1)
 end
end
local body=assert(source:match("(local counters=.-)local function overworld"))
for _,case in ipairs{{true,false,0x1540,0},{false,true,0x1200,0xf20},{false,false,0x159c,0xac}} do
 local save,sb=0x02001000,0x02000000
 local world=assert(source:match("(local function overworld%(%).-\nend)"))
 local fake={read8=function() return 0 end,read16=function(_,addr) return addr==save+0x32 and 17 or 0 end}
 local ctx=setmetatable({rs=case[1],frlg=case[2],block1=save,read=function()return save end,roamer=0,emu=fake},{__index=_G})
 local info,layout=assert(load(world.." return overworld","map","t",ctx))()()
 assert(layout==17 and info:match("^map "))
 local start=save+(case[1] and 0x12c0 or case[2] and 0xf80 or 0x1310)
 ctx.emu.read8=function(_,addr)return addr==start+1 and 128 or 0 end
 local flags=assert(load(body.."return trainerFlags","flags","t",ctx))()(save)
 assert(flags:sub(1,13)=="trainers 0080" and #flags==9+2*(case[1] and 87 or case[2] and 96 or 108))
 local pocket=case[1] and 0x600 or case[2] and 0x430 or 0x650
 local key=case[1] and 0 or 0x1234
 local function bagRead(a)
  if a==0x03000010 then return sb end
  if a==save+(case[2] and 0x310 or 0x560) then return ((key~1)<<16)|96 end
  if a==save+(case[2] and 0x314 or 0x564) then return ((key~2)<<16)|14 end
  if a==save+(case[2] and 0x318 or 0x568) then return ((key~1)<<16)|34 end
  if a==save+pocket then return ((key~23)<<16)|4 end
  return 0
 end
 ctx.block2=0x03000010
 ctx.read=bagRead
 ctx.emu.read16=function(_,a)assert(a==sb+case[4]) return key end
 local bagBody=assert(source:match("(local heals=.-)local tracking,"))
 local bag=assert(load(bagBody.."return inventory","inventory","t",ctx))()
 local items,balls,stones=bag(save)
 assert(stones==8)
 assert(items==" 2 14 2 0 34 1 0" and balls=="balls 0 0 0 23 0 0 0 0 0 0 0 0")
 local mask=case[1] and 0 or 0x97812345
 local ram={[0x03000010]=sb,[sb+case[4]]=mask}
 local raw={}
 for i=0,case[1] and 49 or 51 do ram[save+case[3]+4*i]=i~mask;raw[i+1]=i end
 local env=setmetatable({rs=case[1],frlg=case[2],block2=0x03000010,read=function(a)return assert(ram[a])end},{__index=_G})
 local readStats=assert(load(body.."return gameStats","stats","t",env))()
 local _,hooks,rocks=readStats(save)
 assert(hooks==12 and rocks==19)
 local basic="stats 0 5 7 8 9 11 12 15 16 19 27 38"
 assert(readStats(save)==basic)
 if case[1] then env.block2=sb end
 env.emu={read8=function(_,a)return a==sb+16 and 34 or 56 end,read16=function(_,a)assert(a==sb+14);return 12 end}
 for i=0,48,4 do ram[sb+0x28+i]=0;ram[sb+0x5c+i]=0 end
 ram[sb+0x28]=1;ram[sb+0x58]=0xfffffffe
 ram[sb+0x5c]=5;ram[sb+0x8c]=0xffffffff
 local wallet=save+(case[2] and 0x290 or 0x490)
 ram[wallet]=123456~mask
 basic="counts3 "..table.concat(raw," ").."\n"..basic
 local report,fish,smash=readStats(save,0x81)
 assert(report=="trainer3 45296 123456 2 4 2 31\n"..basic and fish==12 and smash==19,report)
 ram[wallet]=1000000~mask
 assert(readStats(save,0)==basic)
 ram[save+case[3]]=0xffffffff~mask
 assert(readStats(save)==nil)
end
local stages=assert(source:match("(local function battleStages.-\nend)"))
local bytes={6,12,0,4,5,7,6,11}
local env=setmetatable({emu={read8=function(_,a)return bytes[a-0x18+1]end}},{__index=_G})
local readStages=assert(load(stages.." return battleStages","stages","t",env))()
assert(readStages(0)==" 12 0 5 7 4 6 11")
bytes[3]=13
assert(readStages(0)=="")
bytes[3],bytes[1]=0,0
assert(readStages(0)=="")
local typeBody=assert(source:match("(local function battleTypes.-\nend)"))
local types=assert(load(typeBody.." return battleTypes","types","t",setmetatable({
 emu={read8=function(_,a)return bytes[a]end},read=function(a)if a==0x150 then return 0 end assert(a==0x148)return 4294967295 end
},{__index=_G})))()
bytes[0x120],bytes[0x121],bytes[0x122]=26,8,10
assert(types(256,7)=="active3 7 4294967295 8 9 0 26\n")
bytes[0x121],bytes[0x122]=17,17
assert(types(256,0)=="active3 0 4294967295 16 16 0 26\n")
do
 local mem={[0x100]=2,[0x102]=31,[0x104]=32,[0x106]=35,[0x108]=33,[0x10a]=34,
  [0x10c]=85,[0x124]=5,[0x120]=26,[0x121]=10,[0x122]=11,[0x12a]=5,[0x12c]=20,
  [0x148]=456,[0x150]=0x200000,[0x154]=789,[0x200]=456,[0x204]=789,[0x254]=5,[0x258]=20}
 local function peek(_,a)return mem[a] or 0 end
 local battle=assert(load(typeBody.." return battleTypes","transform","t",setmetatable({
  emu={read8=peek,read16=peek},read=function(a)return peek(nil,a)end
 },{__index=_G})))()
 assert(battle(256,6,512)=="active3 6 456 9 10 0 26 2 31 32 33 34 35 85 5 0 0 0 0 0 0\n")
 for _,addr in ipairs({0x200,0x204,0x254,0x258}) do
  mem[addr]=mem[addr]+1
  assert(battle(256,6,512)=="")
  mem[addr]=mem[addr]-1
 end
 mem[0x150]=0x1000000
 assert(battle(256,6,512)=="active3 6 456 9 10 1 26\n")
 mem[0x150]=0
 assert(battle(256,6,512)=="active3 6 456 9 10 0 26\n")
end
bytes[0x121]=9
assert(types(256,0)=="")
local nameBody=assert(source:match("(local function partyNames.-\nend)"))
local ram={[18]=1,[8]=0x51,[9]=0x52,[10]=255,[118]=2,[108]=0xbb,[109]=255}
local names=assert(load(nameBody.." return partyNames","names","t",setmetatable({party=0,emu={read8=function(_,addr)return assert(ram[addr])end}},{__index=_G})))()
assert(names(2)=="names J00510052 L00BB - - - -")
local delayed=assert(source:match("(local function delayedSummary.-)local function volatileSummary"))
for _,cfg in ipairs{{true,false,0x33c},{false,true,0x33c},{false,false,0x34c}} do
 local b=cfg[3]
 local mem={[-22]=0,[-20]=1,[-18]=2,[-16]=5,[b+0x2a]=32,[b+3]=3,[b+7]=2,[b+30]=353,[b+32]=1,[b+36]=4}
 local function r(_,addr)return mem[addr] or 0 end
 local env={mons=0,rs=cfg[1],frlg=cfg[2],emu={read8=r,read16=r},table=table}
 local summarize=assert(load(delayed.." return delayedSummary","delayed","t",env))()
 assert(summarize(4)=="delayed 0 0 0 1 4 0 "..("0 "):rep(12).."3 2 353 0 0 1")
 mem[-16]=3
 assert(summarize(4):match("3 2 353 0 0 0$"))
end
local volatile=assert(source:match("(local function volatileSummary.-)local function sideSummary"))
for _,cfg in ipairs{{true,false,0x218},{false,true,0x218},{false,false,0x228}} do
 local b=cfg[3]
 local d=b+16+3*28
 local mem={[b+12]=36,[d+15]=0x32,[d+4]=33,[d+17]=0x53,[b-0x44+6]=301,[d+19]=0x12}
 local function r(a)return mem[a] or 0 end
 local function read(_,a)return r(a)end
 local env={mons=0,rs=cfg[1],frlg=cfg[2],emu={read8=read,read16=read},read=r,table=table}
 local summarize=assert(load(volatile.." return volatileSummary","volatile","t",env))()
 assert(summarize(4)=="volatile "..("0 "):rep(33).."36 33 0 0 0 2 0 3 301 2 0")
 assert(summarize(2)=="volatile "..("0 "):rep(21).."0")
 local baseline=summarize(4)
 for flag=0,3 do
  mem[d+0x18]=flag
  assert(summarize(4)==baseline..(flag&1==1 and " 8" or ""))
  assert(summarize(2)=="volatile "..("0 "):rep(21).."0")
 end
 mem[b+16+0x18]=1
 assert(summarize(4)==baseline.." 9")
end
local sides=assert(source:match("(local function sideSummary.-)local function fieldSummary"))
for _,cfg in ipairs{{true,false,512},{false,true,512},{false,false,528}} do
 local b=cfg[3]
 local mem={[b-6]=3,[b-4]=304,[b]=4,[b+2]=2,[b+12+10]=3,[b+12+6]=5,[b+12+4]=1}
 local function read(_,addr)return assert(mem[addr])end
 local env={mons=0,rs=cfg[1],frlg=cfg[2],emu={read8=read,read16=read},table=table,ipairs=ipairs}
 local summarize=assert(load(sides.." return sideSummary","sides","t",env))()
 assert(summarize()=="side-status 4 2 0 0 0 0 0 3 5 1")
 mem[b-6],mem[b-4]=0,0
 assert(summarize()=="side-status 0 0 0 0 0 0 0 0 0 0")
end
local field=assert(source:match("(local function fieldSummary.-)local attack="))
for _,cfg in ipairs{{true,false,0x338},{false,true,0x338},{false,false,0x348}} do
 local data={[cfg[3]]=32,[cfg[3]+44]=4,[80]=1,[168]=0,[256]=0,[344]=0x80000000}
 local function r(addr)return assert(data[addr])end
 local env={mons=0,rs=cfg[1],frlg=cfg[2],read=r,emu={read8=function(_,a)return r(a)end},table=table}
 local summarize=assert(load(field.." return fieldSummary","field","t",env))()
 assert(summarize(2)=="field-status 32 4 1 0")
 local ptr=cfg[2] and 0x404 or 0x418
 data[ptr]=0x02001000
 local base=cfg[1] and 0x02000000 or data[ptr]
 for j=0,3 do data[base+20+j]=3-j end
 data[80]=8192
 assert(summarize(4):find("wrapped-by 3 2 1 0",1,true))
 local first=(cfg[1] or cfg[2]) and 0x228 or 0x238
 for j=0,3 do data[first+j*28+20]=(j+1)%4 end
 data[80]=0x04002000
 assert(summarize(4):find("wrapped-by 3 2 1 0\nescape-by 1 2 3 0",1,true))
 assert(summarize(2):find("escape-by 1 2",1,true))
 data[80]=8192
 data[ptr]=0x40000000
 if not cfg[1] then assert(summarize(2)=="field-status 32 4 8192 0") end
 data[80]=1
 for _,terrain in ipairs{0,1,7,8,19,20,255} do
  data[888]=terrain
  for _,n in ipairs{2,4} do
   assert(summarize(n,888)==summarize(n)..(terrain<20 and "\nbattle-terrain "..terrain or ""))
  end
 end
 assert(summarize(4)=="field-status 32 4 1 0 0 2147483648")
end
local sample=assert(source:match("(local attack={}.-)local fishing={}"))
for _,rs in ipairs{false,true} do
 local counter=rs and 700 or 800
 local mem={[-24]=2,[0]=1,[999]=0,[counter]=1,[0x174]=0,[0x187]=1,[counter+17]=33}
 local function read(_,addr)return assert(mem[addr])end
 local ctx={emu={read8=read,read16=read},rs=rs,mons=0,outcome=999,turns=700,rngAddress=800+0x5d,string=string}
 local tick=assert(load(sample.."return function() sampleAttack() return attack.line,attack.used end","damage","t",ctx))()
 assert(not tick())
 mem[0x174]=5 assert(not tick())
 mem[0x174]=12 assert(not tick())
 mem[counter]=2 assert(tick()=="attack 33 12")
 mem[0x187]=0 mem[0x174]=20 assert(tick()=="attack 33 12")
 mem[-24]=4 assert(not tick())
 mem[0x187]=3 mem[0x174]=26 assert(not tick())
 mem[counter]=3 assert(tick()=="attack 0 6")
 local base=88*3
 ctx.read=function(addr)assert(addr==base+0x48)return 444 end
 mem[base+12]=45
 assert(select(2,tick())==nil)
 mem[counter+17]=45
 assert(select(2,tick())=="used3 7 444 45")
 mem[0x187]=0 mem[counter+17]=33
 assert(select(2,tick())=="used3 7 444 45")
 mem[0x187]=1
 assert(select(2,tick())=="used3 7 444 45")
 mem[999]=1 assert(not tick())
end
print("GBA counters, stages, nicknames and damage OK")

-- Synthetic CK3 and XK3 records, no Dolphin process or session directory.
do
 local f=assert(io.open("scripts/dolphin.lua"))
 local script=f:read("*a")
 f:close()
 local body=assert(script:match("(local function invalidSlot.-)local phase"))
 for _,xd in ipairs{false,true} do
  local base=0x2000
  local data={[0]=1,[xd and 0x11 or 0x60]=5,[xd and 0x90 or 0x8c]=20}
  local function read(a) return data[a-base] or 0 end
  local member=assert(load("local xd,ReadValue16,ReadValue8,u32=... "..body.." return member"))(xd,read,read,read)
  local marker=xd and 0x1d or 0xcb
  data[marker]=xd and 0x80 or 1
  assert(member(base+(xd and 0x28 or 4))=="-", "CK3/XK3 stale party slot")
  data[marker]=0
  for _,case in ipairs{{0,0,0},{0,3,0},{0x83,2,0x32},{3,0xff,0x30},{3,0,0x30},{15,4,0xf4}} do
   data[xd and 0x13 or 0xca],data[xd and 0x15 or 0xd0]=case[1],case[2]
   local fields={}
   for n in member(base+(xd and 0x28 or 4)):gmatch("%d+") do fields[#fields+1]=tonumber(n) end
   assert(fields[22]==case[3], "CK3/XK3 Pokerus")
  end
  for _,value in ipairs{0,127,255,300} do
   data[xd and 6 or 0xb0]=value
   data[xd and 0x20 or 0x5c]=1059860
   data[0xc0]=900
   local result=member(base+(xd and 0x28 or 4))
   local fields={}
   for n in result:gmatch("%d+") do fields[#fields+1]=tonumber(n) end
   assert(#fields==32 and fields[31]==math.min(255,value) and fields[32]==1059860,result)
   local offset=xd and 0xba or 0xd8
   data[offset]=12
   assert(member(base+(xd and 0x28 or 4))==result..(xd and " 12 0 0" or " 12 1 900"))
   data[0xdc]=0xffffff9c
   assert(member(base+(xd and 0x28 or 4))==result..(xd and " 12 0 0" or " 12 2 0"))
   data[offset],data[0xdc]=nil,nil
  end
 end
end

local careSource=assert(source:match("(local function daycare3.-)local function trainerFlags"))
for _,v in ipairs{{true,false,0x2f9c,80,272,0x1230},{false,false,0x3030,140,136,0x1280},{false,true,0x2f80,140,136,0xf2c}} do
 local ram={[v[6]]=64}
 local base=v[3]
 local function at(a)return ram[a] or 0 end
 local env=setmetatable({rs=v[1],frlg=v[2],read=at,emu={read8=function(_,a)return at(a)end,read16=function(_,a)return at(a)end}},{__index=_G})
 local care=assert(load(careSource.."return daycare3","care","t",env))()
 assert(care(0)=="care 0 0 0 0 1 0 0")
 for _,a in ipairs{base,base+v[4]} do
  ram[a],ram[a+19],ram[a+28]=6,2,277
  for i=0,11 do ram[a+32+4*i]=6 end
  ram[a+44]=277~6
 end
 ram[base+v[5]],ram[base+276]=123,456
 assert(care(0)=="care 1 123 1 456 1 277 277")
 ram[base+28]=0
 assert(care(0)==nil)
end
