-- Real96 Dolphin (Lua 5.3). Install as Sys/Scripts/_Pilot.lua in the bundled build.
-- PokeLua GC addresses are relative to the personality word. CK3/XK3 offsets
-- below are relative to the start of each record.
local maps={
 GC6J={0x464360,0x75e088,0x45e750}, GC6E={0x478c90,0x7efdcc,0x473070},
 GC6P={0x4c6130,0x90c300,0x4c0508},
 GXXJ={0x4c5b28,0x4c8be8,0x485c14,0}, GXXE={0x4e8610,0x4eb6f8,0x4a86f4,16},
 GXXP={0x522bf0,0x525ce0,0x4e2cd4,16}
}
local dir=os.getenv("PRP_SESSION")
local code,map,xd,tick,stride,party,past,rolls
local rtcOrigin
local trace,traceEvent,traceSlots,traceCount
local watchSpecies,watchLevel,watchName=335,30,"Makuhita"
local function u32(a) return ReadValue32(a)&0xffffffff end
local function nextSeed(a) return (a*0x343fd+0x269ec3)&0xffffffff end
local function distance(a,b)
 local mul,add,n=0x343fd,0x269ec3,0
 for i=0,31 do
  if a==b then break end
  if ((a~b)&(1<<i))~=0 then
   a=(a*mul+add)&0xffffffff
   n=n+(1<<i)
  end
  add=(add*(mul+1))&0xffffffff
  mul=(mul*mul)&0xffffffff
 end
 return n
end
function onScriptStart()
 if not dir then return end
 code=GetGameID():sub(1,4)
 map=maps[code]
 if not map or code~=os.getenv("PRP_CODE") then map=nil return end
 xd=map[4]~=nil
 stride=xd and 0xc4 or 0x138
 tick,past,rolls=0,u32(map[1]),0
 if (code=="GC6J" or code=="GC6E") and SetScreenText then
  rtcOrigin=tonumber(os.getenv("PRP_RTC_ORIGIN") or "",16)
 end
 if code=="GC6J" and GetInputFrameCount and SetScreenText then
  local flag=io.open(dir.."/../shadow-monitor.enabled","r")
  if flag then
   if flag.read and flag:read("*l")=="Swablu" then watchSpecies,watchLevel,watchName=358,33,"Swablu" end
   flag:close()
   trace=io.open(dir.."/shadow.csv","a")
   if trace then
    traceEvent,traceSlots,traceCount="start",{},0
    trace:write("poll,frame,input,seed,scene,event,slot,species_internal,pid,level,ivs,shadow\n")
    SetScreenText("GC6J  Shadow monitor ON  "..watchName)
   end
  end
 end
end
local function invalidSlot(addr)
 -- Eggs and invalidated slots can retain a complete member after a switch.
 if xd then return ReadValue8(addr+0x1d)&0xa0~=0 end
 return ReadValue8(addr+0xcb)~=0 or ReadValue8(addr+0xcd)~=0 or ReadValue8(addr+0xcc)>1
end
local function member(pidAddress,owner)
 local addr=(pidAddress-(xd and 0x28 or 4))&0x1ffffff
 if addr<0x1000 or addr>0x17ffe00 then return "-" end
 local function word(off) return ReadValue16(addr+off) end
 local function byte(off) return ReadValue8(addr+off) end
 local species,level=word(0),byte(xd and 0x11 or 0x60)
 if species<1 or species>411 or (species>251 and species<277) or level==0 or level>100 then return "-" end
 if invalidSlot(addr) then return "-" end
 local stats=xd and 0x90 or 0x8c
 local hp=word(xd and 4 or 0x8a)
 if word(stats)<1 or hp>word(stats) then return "-" end
 local iv=0
 for i,shift in ipairs({0,5,10,20,25,15}) do
  local v=byte(xd and 0xa8+i-1 or 0xa5+2*(i-1))
  if v>31 then return "-" end
  iv=iv|(v<<shift)
 end
 local row={species,u32(pidAddress),level,iv}
 for i=0,5 do row[#row+1]=word(stats+2*i) end
 row[11],row[12]=hp,xd and ((byte(0x1d)>>6)&1) or byte(0xcc)
 for i=0,3 do
  local off=(xd and 0x80 or 0x78)+i*4
  row[#row+1]=word(off)
  row[#row+1]=byte(off+2)
 end
 row[21]=word(xd and 2 or 0x88)
 -- CK3/XK3 store strain and signed days separately (0xff means cured).
 local strain=byte(xd and 0x13 or 0xca)&15
 local days=byte(xd and 0x15 or 0xd0)
 row[22]=strain==0 and 0 or (strain<<4)|(days<=15 and days or 0)
 row[23]=row[2]%25
 for i=0,5 do row[24+i]=math.min(255,word((xd and 0x9c or 0x98)+2*i)) end
 row[30]=u32(addr+(xd and 0x24 or 0x14))
 row[31]=math.min(255,word(xd and 0x06 or 0xb0))
 -- PKHeX XK3 / CK3 EXP. Separate shadow EXP is not yet applied.
 row[32]=u32(addr+(xd and 0x20 or 0x5c))
 -- CK3 purification -100 marks completion. In XD, resolve a party member
 -- only against its own ShadowInfo entry, never the opponent's or a stale ID.
 local shadow=word(xd and 0xba or 0xd8)
 if shadow>0 then
  row[33]=shadow
  row[34]=xd and 0 or (u32(addr+0xdc)==0xffffff9c and 2 or 1)
  row[35]=row[34]==1 and u32(addr+0xc0) or 0
  if xd and owner and shadow<128 and (code=="GXXJ" or code=="GXXE") then
   local entry=owner+(code=="GXXJ" and 0xe2b0-0x15c+shadow*60 or 0xe380-0x16c+shadow*72)
   if entry>=0x1000 and entry<0x17fffb8 and ReadValue16(entry+0x1a)==species and u32(entry+0x1c)==row[2] then
    local flags=ReadValue8(entry)
    if flags&0x80~=0 then row[34]=2
    elseif flags&0x40~=0 then row[34],row[35]=1,u32(entry+4)>>12 end
   end
  end
 end
 -- The games' GC-to-GBA converters use status IDs, not GBA bit flags.
 -- Keep the shadow fields in place when adding a temporary condition.
 local condition=xd and byte(0x16) or word(0x64)
 local status=({[3]=8,[4]=128,[5]=64,[6]=16,[7]=32})[condition]
 if condition==8 then
  local turns=byte(xd and 0x18 or 0x68)
  if turns>=1 and turns<=7 then status=turns end
 end
 if status then
  if shadow==0 then row[33],row[34],row[35]=0,0,0 end
  row[36]=status
 end
 return table.concat(row," ")
end
-- Sample before UI throttling. Retain the raw PID even while CK3 is incomplete.
local function enemyRows(visible)
 local rows={}
 for i=0,5 do rows[i+1]=visible and member(map[3]+stride*i) or "-" end
 local tail=table.concat(rows,"|",2,6)
 return rows[1],tail=="-|-|-|-|-" and "" or "cube-roster "..tail.."\n"
end
local pausedShadow,lastEnemyPid=false,{}
local function monitorShadow(automating)
 local seed,frame=u32(map[1]),GetFrameCount()
 local head=string.format("%d,%d,%d,%08X,%d,",tick,frame,GetInputFrameCount(),seed,u32(map[1]-0x178))
 local event=traceEvent
 traceEvent=nil
 if event=="save" or event=="load" or tick==1800 then
  SetScreenText(string.format("GC6J  Shadow monitor ON  %s  %s  Frame %d",watchName,event or "",frame))
 end
 local changed,pauseRow=false,nil
 if event=="load" or event=="start" then pausedShadow=false end
 for i=0,5 do
  local a=map[3]+i*stride
  local species,pid=ReadValue16(a-4),u32(a)
  local level,iv,shadow=0,"",0
  if species>0 and species<=411 then
   level=ReadValue8(a-4+0x60)
   shadow=ReadValue16(a-4+0xd8)
   iv=member(a):match("^%d+ %d+ %d+ (%d+)") or ""
  end
  local row=string.format("%d,%d,%08X,%d,%s,%d",i+1,species,pid,level,iv,shadow)
  -- A reused slot can still contain the previous opponent's PID.
  if not automating and not pausedShadow and event~="start" and event~="load"
    and species==watchSpecies and pid~=0 and pid~=0xffffffff and pid~=lastEnemyPid[i]
    and PauseEmulation then
   pauseRow=row
   pausedShadow=true
  end
  lastEnemyPid[i]=pid
  if traceSlots[i]~=row or event then
   traceSlots[i]=row
   trace:write(head,event or "change",",",row,"\n")
   changed=true
   if species==watchSpecies and level==watchLevel and iv~="" then
    SetScreenText(string.format(watchName.."  Slot %d  PID %08X  Frame %d",i+1,pid,frame))
   end
  end
 end
 if not changed then trace:write(head,"seed,,,,,,\n") end
 if pauseRow then
  trace:write(head,"pause,",pauseRow,"\n")
  trace:flush()
  SetScreenText(string.format(watchName.."  PID %s  Frame %d  [P]",pauseRow:match("^%d+,%d+,([^,]+)"),frame))
  PauseEmulation()
 end
 if changed or tick%120==0 then trace:flush() end
 traceCount=traceCount+1
 if traceCount>=1500000 then trace:close() trace=nil SetScreenText("Shadow monitor OFF") end
end
-- PlayerBag3Colosseum / PlayerBag3XD, relative to trainer ID, not PID.
local heals={[14]=0,[15]=0,[16]=0,[17]=0,[18]=0,[23]=0,[32]=0,[34]=0,[35]=0,[36]=0,[37]=0,[38]=0,
 [133]=0,[134]=0,[135]=0,[136]=0,[137]=0,[138]=0,[140]=0,[141]=0,[13]=20,[19]=-8,[20]=-8,[21]=200,[22]=50,[26]=50,[27]=60,[28]=80,
 [29]=100,[30]=50,[31]=200,[44]=20,[139]=10,[142]=30,[143]=-1,[144]=-1,[145]=-1,[146]=-1,[147]=-1}
-- Retail XD dispatches its live blocks independently of the card directory.
-- Trainer1 is at +0x130 (JP) or +0x140 (US), followed by ID at +0x2c.
local function xdBase(id)
 if code=="GXXJ" then return id-0x15c end
 if code=="GXXE" then return id-0x16c end
end
local clockLimit={GC6J=360000,GC6E=359940,GXXJ=359940,GXXE=3599940}
local function playClock(id)
 if not code or not string.unpack or not string.pack then return "" end
 local wide=xd and code~="GXXJ"
 local base=xdBase(id)
 local config=base and base+0xa0 or id-(xd and (wide and 0xbc or 0xac) or 0x9c)
 local function valid(at)
  local header=u32(at)
  local region,origin,language=(header>>16)&255,(header>>8)&255,header&255
  return region>=1 and region<=3 and origin>=1 and origin<=3 and language>=1 and language<=7
 end
 -- XD save data begins at 0xA8, or 0xB0 when aligned to 16 bytes.
 if xd and not base and valid(config-8) then
  if valid(config) then return "" end
  config=config-8
 elseif not valid(config) then return "" end
 local seconds
 if wide then
  seconds=string.unpack(">d",string.pack(">I4I4",u32(config+0x30),u32(config+0x34)))
 else
  seconds=string.unpack(">f",string.pack(">I4",u32(config+0x20)))
 end
 if not ((seconds==0 or seconds>=1/120) and seconds<65536*3600 and
   (not clockLimit[code] or seconds<=clockLimit[code])) then return "" end
 return " "..math.floor(seconds)
end
-- Count distinct Strategy Memo entries. The top two bits are flags and
-- have different meanings across titles. Neither is a capture counter.
local function memoCount(id)
 local at
 if not xd then at=id-0xa4+0x82b0
 elseif code=="GXXJ" then at=xdBase(id)+0xc820
 elseif code=="GXXE" then at=xdBase(id)+0xc870
 else return end
 if at<0x1000 or at+4+500*12>0x1800000 then return end
 local n=ReadValue16(at)
 if n==0 or n>500 then return end
 local known={}
 for i=0,n-1 do
  local mon=ReadValue16(at+4+i*12)&0x3fff
  if mon<1 or mon>411 or (mon>251 and mon<277) or known[mon] then return end
  known[mon]=true
 end
 return n
end
-- PKHeX SAV3Colosseum/SAV3XD: one daycare slot, followed by CK3/XK3.
local function cubeCare(id)
 if not id then return "" end
 local at=id+0x8170-0xa4
 local live=xdBase(id)
 if live then
  at=live+(code=="GXXJ" and 0xc740 or 0xc790)
 elseif xd then
  -- Trainer1 is sub-block 1, daycare is sub-block 4. The saved directory
  -- stores each offset as two big-endian halfwords, low half first.
  local base=id-0x15c-map[4]
  local function offset(i)
   local ptr=base+0x40+4*i
   return ReadValue16(ptr)+ReadValue16(ptr+2)*65536
  end
  local trainer,care=offset(1),offset(4)
  if trainer==0 and care==0 then
   at=id-0x2c+0xc6b0-0x90
  elseif trainer<=0x100 and care>=0xc000 and care<=0xc800 and ReadValue16(base+0x28)==0xcc then
   at=id-0x2c+care-trainer
  else return "" end
 end
 if at<0x1000 or at>0x17ffe00 then return "" end
 local occupied=ReadValue8(at)
 if occupied==0 then return "care 0 0 0 0\n" end
 if occupied~=1 then return "" end
 local deposited=ReadValue8(at+1)
 local initial=u32(at+4)
 local mon=at+8
 local species=ReadValue16(mon)
 local level=ReadValue8(mon+(xd and 0x11 or 0x60))
 local exp=u32(mon+(xd and 0x20 or 0x5c))
 if deposited<1 or deposited>level or level>100 or exp<initial or exp>1640000 or
    species<1 or species>411 or (species>251 and species<277) then return "" end
 return string.format("care %d %d %d %d\n",species,deposited,level,exp-initial)
end
local function supplies(id)
 if not id then return "","" end
 local pouch=id+(xd and 0x49c or 0x754)
 local wallet=id+(xd and 0x8b8 or 0xa58)
 local money,coupons=u32(wallet),u32(wallet+4)
 local total=not xd and u32(wallet+8) or 0
 -- Keep a bad field local. A missing balance is distinct from zero.
 if money>9999999 then money=-1 end
 if coupons>9999999 then coupons=-1 end
 if total>9999999 then total=-1 end
 local clock,memo=playClock(id),memoCount(id)
 if memo then clock=(clock=="" and " -1" or clock).." "..memo end
 local stats="stats "..money.." "..coupons..(xd and "" or " "..total)..clock.."\n"
 local items,seen={},{}
 local stones,validBag=0,true
 local function scan(start,count,limit)
  for slot=0,count-1 do
   local at=start+4*slot
   local item,qty=ReadValue16(at),ReadValue16(at+2)
   if start==pouch and item>=93 and item<=98 and qty>0 and qty<=limit then
    stones=stones|(1<<(item-93))
   end
   if heals[item] and qty>0 then
    if seen[item] or qty>limit then validBag=false end
    seen[item]=true
    items[#items+1]=item.." "..qty.." "..heals[item]
   end
  end
 end
 scan(pouch,xd and 30 or 20,xd and 999 or 99)
 scan(pouch+(xd and 0x264 or 0x23c),46,999)
 if xd then
  -- XD key items: Sun Shard and Moon Shard are in the Bag, not held.
  for slot=0,42 do
   local at=pouch+0x78+4*slot
   local item=ReadValue16(at)
   if (item==516 or item==517) and ReadValue16(at+2)==1 then
    stones=stones|(1<<(item-510))
   end
  end
 end
 local bag=validBag and " "..#items..(#items>0 and " "..table.concat(items," ") or "") or ""
 return bag,stats.."stones "..stones.."\n"
end
-- Field scenes in Colosseum and XD have different owners. In XD the
-- current room belongs to one of four scene stack entries.
local roomRoots={GC6J=0x466380,GC6E=0x47acc8,GXXJ=0x4c8640,GXXE=0x4eb150}
local function ptr(at,bytes)
 local p=u32(at)-0x80000000
 if p>=0x1000 and p+bytes<=0x1800000 and p%4==0 then return p end
end
local function currentRoom(inBattle)
 local root=roomRoots[code]
 if not root then return nil end
 local index,entry
 if not xd then
  -- The transition request at seed-0x178 may still contain the last
  -- requested scene after returning. Follow the actual room definition.
  index=u32(root-4)
  entry=ptr(root,0x14)
  if not entry or index>=4 then return nil end
  if inBattle and index>0 then entry=entry-0x14 end
  if entry<0x1000 then return nil end
 else
  local scene=ptr(root,8)
  local stack=scene and ptr(scene+4,8)
  local rows=stack and ptr(stack,4*0x224)
  if not rows then return nil end
  index=u32(stack+4)
  if index>=4 then return nil end
  if inBattle and index>0 then index=index-1 end
  entry=rows+index*0x224
 end
 local record=not xd and ptr(entry,16)
 local room=xd and u32(entry+4) or record and u32(record+12)
 if not room or u32(entry+(xd and 0 or 4))~=room+0x5001 then return nil end
 return room>0 and room<900 and room or nil
end
local function cubeLocation(owner,inBattle)
 local room=owner and currentRoom(inBattle)
 return room and "location "..room.."\n" or ""
end
-- The order of T's party, battle copies and active positions is independent.
-- Follow position -> copy -> party, checking both pointers against T's own
-- arrays. Never decode an arbitrary pointer during a switch or a load.
local battleMode={GC6J=0x466c78,GC6E=0x47b5d8,GXXJ=0x4c8dee,GXXE=0x4eb90e}
local function fieldMember(t,side,owner)
 local lane=t+(xd and 0x1b7c+side*0x894 or 0x1314+side*0x6e0)
 local copy=u32(lane)-0x80000000
 local start=t+(xd and 0x97c or 0xb1c)
 local size=xd and 0x300 or 0x154
 if copy<start or copy>=start+6*size or (copy-start)%size~=0 then return "-" end
 local current=u32(lane+4)-0x80000000
 if current~=copy and current~=lane+8 then return "-" end
 if ReadValue8(lane+(xd and 0x860 or 0x6ac))==1 or ReadValue8(copy+(xd and 0xdd or 0x151))==1
   or ReadValue16(copy+(xd and 0xd8 or 0x14c))>=0x8000 then return "-" end
 local source=u32(copy)-0x80000000
 local offset=source-t-0x34
 if offset<0 or offset>=6*stride or offset%stride~=0 then return "-" end
 local slot=offset//stride
 local pid=xd and 0x28 or 4
 local mon=copy+4
 if invalidSlot(source) or u32(mon+pid)~=u32(source+pid) or ReadValue16(mon)~=ReadValue16(source) then return "-" end
 local row=member(mon+pid,owner)
 if row=="-" or ReadValue16(mon+(xd and 4 or 0x8a))==0 then return "-" end
 local attrs=lane+(xd and 0x808 or 0x65c)
 local a,b,ability=ReadValue16(attrs),ReadValue16(attrs+2),ReadValue16(attrs+4)
 if a>17 or b>17 or a==9 or b==9 or ability==0 or ability==76 or ability>77 then return "-" end
 local details={a>9 and a-1 or a,b>9 and b-1 or b,0,ability==77 and 76 or ability}
 if current~=copy then
  -- The embedded copy supplies appearance, stats and moves only. Preserve
  -- the user's HP, PID, IVs, trainer, experience and status above.
  local temp=current+4
  details[5]=ReadValue16(temp)
  local stats=temp+(xd and 0x90 or 0x8c)
  for i=1,5 do details[5+i]=ReadValue16(stats+2*i) end
  for i=0,3 do
   local move=temp+(xd and 0x80 or 0x78)+i*4
   details[11+2*i],details[12+2*i]=ReadValue16(move),ReadValue8(move+2)
  end
 end
 return slot..";"..row..";"..table.concat(details," ")
end
-- battleMode is adjacent to the current battle ID. During scene loads
-- the field can still refer to the previous battle. Both copies must
-- agree before indexing the game's relocated common_rel tables.
local battleTables={
 GC6J={0x459482,0x464634}, GC6E={0x46dda2,0x478f54},
 GXXJ={0x47ec62,0x4c5e9c}, GXXE={0x4a1742,0x4e8984}
}
local deckLengths={233,101,41,127,2,69,8}
local function battleRow(slot,index,count,stride)
 if index<1 or index>=count then return end
 local length,base=u32(slot-4)-0x80000000,u32(slot)-0x80000000
 if length<0x1000 or length>0x17ffffc or length%4~=0 or u32(length)~=count or
    base<0x1000 or base+stride*count>0x1800000 or base%4~=0 then return end
 return base+stride*index
end
local function cubeBattle(mode)
 local tableInfo=battleTables[code]
 if not tableInfo then return "" end
 local battle=ReadValue16(mode+(xd and 2 or -2))
 if battle~=ReadValue16(tableInfo[1]) then return "" end
 local row=battleRow(tableInfo[2],battle,xd and 442 or 566,xd and 60 or 56)
 if not row then return "" end
 local deck,trainer=0,ReadValue16(row+32)
 local suffix=""
 if xd then
  local override=ReadValue16(row+8)
  if override~=0 then
   row=battleRow(tableInfo[2]+0x50,override,68,60)
   if not row then return "" end
   deck,trainer=4,ReadValue16(row+14)
   suffix=" "..override
  else
   deck,trainer=ReadValue16(row+36),ReadValue16(row+38)
  end
  if not deckLengths[deck] or trainer>=deckLengths[deck] then return "" end
 elseif trainer>=820 then return "" end
 if trainer==0 then return "" end
 return "cube-battle "..battle.." "..deck.." "..trainer..suffix.."\n"
end
local function cubeField(owner)
 local mode=battleMode[code]
 if not owner or not mode or ReadValue16(mode)==1 then return "" end
 local foe=map[3]-(xd and 0x28 or 4)-0x34
 local ally=foe-(xd and 0x6ef0 or 0x5230)
 local left,right=fieldMember(foe,0),fieldMember(foe,1)
 if left=="-" and right=="-" then return "" end
 local first,second=fieldMember(ally,0,owner),fieldMember(ally,1,owner)
 return "cube-field "..table.concat({first,second,left,right},"|").."\n"..cubeBattle(mode)
end
local phase,remaining,goal,press,steps,rollback,active=0,0,nil,nil,0,nil,false
local reward,tgtReward,dialogue,pressSeed,stalled
local kind,desiredPid,desiredIvs,desiredSpecies
local bird,fieldTrainer
local function birdTarget(b)
 local row=b.rows[b.index]
 b.tried,b.replayGap,b.summaryFire,b.summaryTimes=nil,nil,nil,nil
 b.fieldGap,b.fieldRetries=nil,nil
 press,desiredPid,desiredIvs=row[1],row[2],row[3]
 b.last,b.edge,b.fire,b.corrected=nil,nil,nil,nil
 b.readerRetry,b.readerLead,b.lastExit,b.readerFine=nil,nil,nil,nil
 b.summaryTried,b.summaryRetry=nil,nil
end
local function checkTeam(base)
 if not base then return false end
 for i=0,5 do
  local a=base+i*stride
  if u32(a)==desiredPid then
   local species,pid,level,iv=member(a):match("^(%d+) (%d+) (%d+) (%d+)")
   if tonumber(species)==desiredSpecies and tonumber(iv)==desiredIvs then return true end
  end
 end
 return false
end
local beforePid
local probe,before,origin,tries,retry,measured,skipped
local attempted,previous,errorRolls
-- The original state is reserved for cancellation. Replay the last few
-- hundred advances from a separate state, counting input polls, not VIs.
local near,saving,stopAfterSave,stopAfterLoad
local poll,fire,early,late,nearTries
-- TID-only requests may advance beyond the displayed search page. Keep
-- a single horizon relative to the initial prompt, not one per retry.
local fallback,baseSeed,candidate,requestedDelay,switching
-- Colosseum name confirmation. Each visible seed change combines two naming
-- steps. The confirmed ID seed is 79 (J) or 73 (E) naming steps plus 1000 calls ahead.
-- Keep two cursors a fixed number of steps apart; the affine jump is nextSeed^1000.
local model,planned,planSteps
local function namingStep(v)
 v=nextSeed(v)
 if v>>16>=0x199a then return v,1 end
 return nextSeed(nextSeed(nextSeed(nextSeed(v)))),5
end
local function planNaming(after)
 local input,v,calls=baseSeed,baseSeed,1000
 for i=1,(code=="GC6E" and 73 or 79) do
  local cost
  v,cost=namingStep(v)
  calls=calls+cost
 end
 local targetAt=distance(baseSeed,origin)
 if targetAt>1000000 then return false end
 local index=0
 while calls<=1000000 do
  if calls>=targetAt and (not after or calls>targetAt) then
   local idSeed=(v*0xdd867b21+0xd252c5a8)&0xffffffff
   local first=nextSeed(idSeed)
   if idSeed==origin or (fallback and first>>16==goal&65535) then
    local ids=(first>>16)|(nextSeed(first)&0xffff0000)
    if index>0 then
     if idSeed~=origin then candidate=candidate+1 end
     origin,goal,press,planned,planSteps=idSeed,ids,input,input,index
     probe=false
     return true
    end
   end
   if not fallback then return false end
  end
  for i=1,2 do
   local cost
   input=namingStep(input)
   v,cost=namingStep(v)
   calls=calls+cost
  end
  index=index+2
 end
 return false
end
local function nextCandidate()
 if not fallback then return false end
 if model then
  if not planNaming(true) then return false end
  attempted,previous,errorRolls,tries={},nil,nil,0
  poll,fire,early,late,nearTries=0,nil,nil,nil,0
  skipped,switching=false,true
  return true
 end
 local at=distance(baseSeed,origin)
 if at>1000000 then return false end
 local delay=measured or requestedDelay
 local v=origin
 for i=at+1,1000000 do
  v=nextSeed(v)
  local first=nextSeed(v)
  if i>delay and first>>16==goal&65535 then
   local pair=(first>>16)|(nextSeed(first)&0xffff0000)
    candidate,origin,goal=candidate+1,v,pair
    press=v
    for j=1,delay do press=((press-0x269ec3)*0xb9b33155)&0xffffffff end
    attempted,previous,errorRolls,tries={},nil,nil,0
    poll,fire,early,late,nearTries=0,nil,nil,nil,0
    probe,skipped,switching=false,false,true
    return true
  end
 end
 return false
end
local function nextPoll(err)
 if err>0 then late=poll else early=poll end
 if early and late then
  if late-early<=1 then return nil end
  return (early+late)//2
 end
 local shift=math.max(1,math.floor(math.abs(err)*1.3))
 return err>0 and math.max(1,poll-shift) or poll+shift
end
local function measure(trainer)
 local a,found=nextSeed(press),nil
 for i=0,10000 do
  local b=nextSeed(a)
  if a>>16==trainer&0xffff and b>>16==trainer>>16 then
   if found then return nil end
   found=i
  end
  a=b
 end
 return found
end
local readerSpecies={[175]=true,[179]=true,[212]=true}
local function coloRoute(dex) return code=="GC6J" or (code=="GC6E" and not readerSpecies[dex]) end
local readerLimit=10000000
local stairs={[241]=true,[227]=true,[214]=true,[198]=true,[205]=true,[207]=true,[215]=true,[221]=true,[234]=true}
local function walkDuration(polls) return (polls*6+2)//5 end
local talkInPlace={[156]=true,[192]=true,[225]=true,[245]=true}
local menuScene={[192]=109,[225]=109,[190]=67,[185]=30,[237]=39,[244]=76,[245]=55}
local menuBattle={[217]=201,[235]=201,[156]=201,[192]=221,[225]=221,[190]=215,[185]=206,[206]=206,[237]=209,[244]=217,[245]=212}
for dex in pairs(stairs) do menuScene[dex],menuBattle[dex]=58,213 end
menuScene[241],menuBattle[241]=117,227
menuScene[227],menuBattle[227]=117,222
menuScene[214],menuBattle[214]=111,221
menuScene[198],menuBattle[198]=67,215
menuScene[205],menuBattle[205]=67,215
for dex in pairs(readerSpecies) do menuScene[dex],menuBattle[dex]=128,14 end
local function menuStart(dex,scene)
 if (stairs[dex] or dex==190) and scene==0xffffffff then return true end
 if dex==206 then return scene==0xffffffff or (scene>0 and scene<200) end
 return menuScene[dex] and scene==menuScene[dex]
end
local function restore(again)
 if bird and (desiredSpecies==206 or bird.still or menuScene[desiredSpecies]) then ReleaseButton("X") ReleaseButton("D-Down") end
 if bird and (desiredSpecies==206 or bird.still or menuScene[desiredSpecies]) then ReleaseButton("B") end
 retry=again
 ReleaseButton("A")
 phase,steps=7,0
 LoadState(false,again and (kind==16 or reward or bird) and near or rollback)
end
local capture
local catchScripts={
 GC6J={0x466ca8,0x3625c0,0x8020faf8},
 GC6E={0x47b610,0x375e50,0x802142f8}
}
local function caughtInBattle(c,baseline)
 local ally=map[3]-0x38-0x5230
 for i=0,5 do
  local a=ally+0x34+i*0x138
  if u32(a+4)==c.pid and ReadValue16(a)==c.dex and member(a+4)~="-" then
   if baseline then return true end
   if u32(a+0x14)==c.owner then
    for j=0,5 do
     local copy=ally+0xb1c+j*0x154
     if u32(copy)==0x80000000+a and ReadValue16(copy+4)==c.dex and u32(copy+8)==c.pid then return true end
    end
   end
  end
 end
 return false
end
-- Only trust a fresh 12 -> EF edge, with the animation frame and the
-- RNG draws independently agreeing. Never use an earlier throw's offset.
local function sampleThrow(c,seed,t)
 local m=catchScripts[code]
 local slot,ef=m[1],m[2]
 local pc=u32(slot)-0x80000000
 if c.done then return end
 if not c.ef then
  if pc==ef-3 then c.last12=seed return end
  if pc~=ef or not c.last12 then c.last12=nil return end
  if ReadValue8(ef-8)~=16 or u32(ef-3)~=0x120040ef or ReadValue8(ef+1)~=0xf0 then c.done=true return end
  c.ef,c.at=seed,t
 end
 if t-c.at>120 or pc~=ef then c.done=true return end
 local sp=u32(slot+0x1c)-0x80000138
 if sp<0x1040 or sp>0x17fffa0 or sp%4~=0 then return end
 if u32(sp)~=0x80000060+sp then return end
 -- GC6E Croconaw: alternate helper frame observed on four successful rolls.
 -- Only accept this layout for four rolls, never for speculative early rollback.
 local alt=code=="GC6E" and u32(sp+4)==0x802142e0 and u32(sp-0x40)==0x80000000+sp-0x20
 if alt then
  if u32(sp-0x34)~=4 or u32(sp-0x1c)~=0x801fbb38 or u32(sp-0x20)~=0x80000000+sp then return end
 elseif u32(sp+4)~=m[3] or u32(sp-0x40)~=0x80000000+sp then return end
 if u32(sp-0x24)==1 or u32(sp-4)==0x11 then c.done,c.keep=true,true return end
 local k,q,r=alt and 4 or u32(sp-0x14),u32(sp+0x14),u32(sp+0x1c)
 if k>4 or u32(sp+0x10)~=0x43300000 or u32(sp+0x18)~=0x43300000 or q<0xff0000//254 or q>0xff0000 or r~=math.floor(math.sqrt(q)) then return end
 c.done=true
 local n=math.min(k+1,4)
 local span,total=distance(c.last12,c.ef),distance(c.seed,c.ef)
 if span<n or span>total or total>1000000 then return end
 local threshold=0xffff0//math.floor(math.sqrt(r))
 local v=c.ef
 for i=n,1,-1 do
  if ((v>>16)<threshold)~=(i<=k) then return end
  v=((v-0x269ec3)*0xb9b33155)&0xffffffff
 end
 c.k,c.offset,c.keep=k,total-n+1,k==4
 return true
end
local function catchReport(state)
 local out=io.open(dir.."/capture","w")
 if out then
  out:write(string.format("%d %d %d %d %08X %d %d\n",capture.token,state,capture.attempt,capture.pid,capture.seed or 0,capture.offset or -1,capture.k or -1))
  out:close()
 end
end
local function catchStored(c)
 if not party or party+0x8200>=0x1800000 then return false end
 local function match(a)
  return u32(a+4)==c.pid and ReadValue16(a)==c.dex and ReadValue8(a+15)>0 and ReadValue8(a+15)<=12
 end
 for i=0,5 do if match(party-4+i*stride) then return true end end
 for box=0,2 do
  local at=party-8-0xa4+0xba4+box*0x24a4
  for i=0,29 do if match(at+i*stride) then return true end end
 end
 return false
end
local function catchPresent(c)
 if not party or ReadValue16(battleMode[code])==1 then return false end
 for i=0,1 do
  local row=fieldMember(map[3]-0x38,i)
  local slot,dex,pid=row:match("^(%d+);(%d+) (%d+) ")
  if tonumber(pid)==c.pid and tonumber(dex)==c.dex then
   local words={}
   for v in row:match(";(.-);"):gmatch("%d+") do words[#words+1]=tonumber(v) end
   if words[11] and words[11]>0 and (words[33] or 0)>0 then return true end
  end
 end
 return false
end
-- Measured on GC6J battle 462 only. Require the pre-breakout plateau
-- as well as a second burst; a high total by itself can be unrelated.
local function catchBreakout(c,t,calls)
 if not c.fast then return false end
 if t==1440 then c.plateau=calls>=9500 and calls<=10200 and calls or nil end
 return t>=1600 and t<=2360 and c.plateau~=nil and calls>=15000
    and calls<=17500 and calls-c.plateau>=5000
end
local function catchTick(seed,trainer)
 local c=capture
 if phase==1 or phase==7 then return end
 if trainer~=c.owner then
  if c.k==4 then
   ReleaseButton("A")
   active,phase=false,-31
   catchReport(-4)
   capture=nil
   PauseEmulation()
  else c.reason=-3 restore() end
  return
 end
 local t=steps-(c.wait or 0)
 if t==1 and c.seen[seed] then
  if steps>640 then c.reason=-3 restore() return end
  c.wait=steps
  return
 end
 if t==1 then
  if not catchPresent(c) then c.reason=-3 restore() return end
  c.seed,c.seen[seed],c.plateau=seed,true,nil
  c.fast=c.dex==235 and ReadValue16(battleMode[code]-2)==462 and ReadValue16(0x459482)==462
  catchReport(2)
 end
 if t>=1 and t<=12 then PressButton("A") else ReleaseButton("A") end
 if t<1 then return end
 local fresh=sampleThrow(c,seed,t)
 if fresh then catchReport(2) end
 local early=fresh and c.k<4 and catchPresent(c)
 if not early and (t<1200 or t%40~=0) then return end
 local calls=distance(c.seed,seed)
 if catchStored(c) or (not catchPresent(c) and caughtInBattle(c)) then
  ReleaseButton("A")
  active,phase=false,11
  catchReport(3)
  capture=nil
 elseif c.keep then
  if t>=4400 then
   active,phase=false,-31
   catchReport(-4)
   capture=nil
   PauseEmulation()
  end
 elseif early or t>=4000 or (catchBreakout(c,t,calls) and catchPresent(c)) then
  if c.attempt>=c.limit or not catchPresent(c) or (not early and calls<6000) then
   c.reason=c.attempt>=c.limit and -1 or -3
   restore()
  else
   c.wait=(c.wait or 0)+4
   c.attempt=c.attempt+1
   c.done,c.keep,c.last12,c.ef,c.at,c.k,c.offset,c.seed=nil,nil,nil,nil,nil,nil,nil,nil
   catchReport(1)
   restore(true)
  end
 end
end
function onStateSaved()
 if trace then traceEvent="save" end
 if phase~=1 then return end
 if capture then steps=0 if stopAfterSave then stopAfterSave=false restore() return end end
 if saving then
  if bird then bird.listSeed=nil end
  near,saving,poll,nearTries=saving,nil,0,0
  if stopAfterSave then stopAfterSave=false restore() return end
 end
 phase=3
end
function onStateLoaded()
 if trace then traceEvent="load" end
 if capture and phase~=7 then
  ReleaseButton("A")
  catchReport(-3)
  capture,active,phase=nil,false,-2
  os.remove(dir.."/advancing")
  return
 end
 if phase==7 then
  previous=nil
  if capture then
   steps=0
   if not retry or stopAfterLoad then catchReport(capture.reason or -2) capture=nil end
  end
  if bird and bird.refill and not stopAfterLoad then
   phase,steps,retry,bird.refill,near=13,0,false,nil,nil
   return
  end
  if stopAfterLoad then
   if bird then bird.refill=nil end
   stopAfterLoad=false
   if retry and near then restore() return end
   retry=false
  end
  if switching then near,switching=nil,false end
  if near then poll=0 end
  if bird and bird.next then near,bird.next=nil,nil end
  if retry then phase,steps,retry=3,0,false
  else
   phase,active=bird and bird.sceneFailed and -15 or skipped and -8 or -1,false
   os.remove(dir.."/advancing")
   if kind==16 then remaining=measured or 0 end
  end
 end
end
local function finishBird(b)
 if not b.rolling then restore() return end
 if near then b.refill=true restore(true)
 else phase,steps=13,0 end
end
-- Observe the actual field RNG jumps, then replay from the nearby state.
-- On GC6J the last dialogue input precedes the transition by 21 input polls.
local pyriteDialogue={[162]=true,[164]=true,[180]=true,[188]=true,[195]=true,[200]=true,[211]=true,[218]=true}
local snagExit={}
for _,gap in ipairs({13845,14061,14066,14067,14229,14231,14283,14288,14324,14325,14360,14504,14546}) do snagExit[gap]=true end
-- Pyrite Cave: calibrate against the frozen field before walking forward.
local treeExit={}
for _,gap in ipairs({13888,14068,14289,14532,14753,14881,14878,15176,14936,14883,14815,14799,14875}) do treeExit[gap]=true end
for gap in pairs(snagExit) do treeExit[gap-4]=true end
-- Internal species IDs. The room record identifies the field; the request
-- still owns menu navigation and the exact instant a battle begins.
local dialogueRooms={[176]=1,[217]=132,[235]=132,[153]=3,[156]=3,[159]=3,[193]=15,[223]=15,[356]=31,[358]=32,
 [166]=47,[333]=68,[168]=69,[210]=69,[243]=69}
for dex in pairs(pyriteDialogue) do dialogueRooms[dex]=15 end
local function fieldScene(dex,raw)
 if not coloRoute(dex) then return raw end
 -- Both an idle request and a retained arena request occur on victory.
 if dex==213 and raw==64 and currentRoom(false)==64 then return 0xffffffff end
 if menuScene[dex] and (raw==0xffffffff or raw<200) then
  local room=currentRoom(false)
  -- Keep an idle request when the menu cursor logic needs that signal.
  if room and room==menuScene[dex] and not menuStart(dex,raw) then return room end
  return raw
 end
 if not dialogueRooms[dex] then return raw end
 if raw~=0xffffffff and raw>=200 then return raw end
 local room=currentRoom(false)
 if room then return room end
 -- Older states can lack a valid room pointer. Keep observed fallbacks.
 if raw==0xffffffff and (pyriteDialogue[dex] or dex==210 or dex==333) then return dialogueRooms[dex] end
 return raw
end
-- Internal species IDs. Lead is measured in input polls, gap in RNG calls.
local prizeChain={
 [213]={battle=64,limit=1700,variable=true},
 [226]={lead=261,gap=4,battle=207,limit=2100},
 [376]={lead=136,gap=8,battle=227,limit=3400},
 -- Evice cutscene advances 15434 calls before the usual four.
 [248]={lead=136,gap=15434+4,battle=227,limit=5000},
 [400]={lead=136,gap=4,battle=227,limit=4600},
 [369]={lead=136,gap=4,battle=227,limit=3400},
 [229]={lead=136,gap=4,battle=227,limit=3400}
}
local function validStart(dex,scene)
 if not coloRoute(dex) then return false end
 if code=="GC6E" and scene==204 and (dex==153 or dex==156 or dex==159) then return true end
 if (dex==156 and scene==132) or (dex==159 and scene==69) then return true end
 if dialogueRooms[dex] then return scene==dialogueRooms[dex] end
 if dex==206 or menuScene[dex] then
  if scene==914 then return true end
  local room=currentRoom(false)
  if room and menuScene[dex] and room~=menuScene[dex] then return false end
  return menuStart(dex,scene)
 end
 if dex==213 and currentRoom(false)~=64 then return false end
 if prizeChain[dex] then return scene==0xffffffff end
 return scene>0 and scene<900
end
local function birdRange(b,dex)
 if b and b.still and (dex==217 or dex==235) then return 10000000 end
 return 1000000
end
local function advanceBird(seed,trainer)
 local b=bird
 if phase==3 and coloRoute(desiredSpecies) and (menuStart(desiredSpecies,b.scene) or (b.still and b.scene==132)) then
  local scene=u32(map[1]-0x178)
  local key=(steps-1)//240
  if trainer==b.owner and key>=2 and scene==911 and not b.menuRetry then
   -- Wrong cursor: restore the field once, then try the other menu position.
   b.menuRetry,b.next,near=true,true,rollback
   restore(true) return
  end
  if trainer~=b.owner or (scene~=0xffffffff and scene~=914 and fieldScene(desiredSpecies,scene)~=b.scene)
     or (key>=3 and scene~=914) then b.sceneFailed=true restore() return end
  if key<5 then
   -- Returning from the Snag List leaves the PDA highlighted.
   local skipDown=b.scene==0xffffffff and not stairs[desiredSpecies] and
      (desiredSpecies==206 or talkInPlace[desiredSpecies] or readerSpecies[desiredSpecies])
   if key==1 and ((skipDown==true)~=(b.menuRetry==true)) then return end
   local input=key==0 and "X" or key==1 and "D-Down" or "A"
   if (steps-1)%240<12 then PressButton(input) else ReleaseButton(input) end
  else
   b.scene,steps=914,0
  end
  return
 end
 local ereader=code=="GC6J" and readerSpecies[desiredSpecies] and b.scene==914
 local tree=coloRoute(desiredSpecies) and (b.still or menuScene[desiredSpecies]) and b.scene==914
 local miltank=tree and desiredSpecies==241
 local exitGap=b.still and 6 or (tree and not miltank and desiredSpecies~=215 and desiredSpecies~=221 and desiredSpecies~=234) and 4 or 8
 local dun=tree or (coloRoute(desiredSpecies) and desiredSpecies==206 and b.scene==914)
 local ariados=coloRoute(desiredSpecies) and desiredSpecies==168 and b.scene==69
 local granbull=coloRoute(desiredSpecies) and desiredSpecies==210 and b.scene==69
 local vibrava=coloRoute(desiredSpecies) and desiredSpecies==333 and b.scene==68
 local raikou=coloRoute(desiredSpecies) and desiredSpecies==243 and b.scene==69
 local croconaw=coloRoute(desiredSpecies) and desiredSpecies==159 and b.scene==69
 local togetic=coloRoute(desiredSpecies) and desiredSpecies==176 and b.scene==1
 local transition=togetic and 200 or (croconaw or raikou or ariados or granbull or vibrava) and 215 or (coloRoute(desiredSpecies) and desiredSpecies==166 and b.scene==47 and 211)
 local meditite=coloRoute(desiredSpecies) and desiredSpecies==356 and b.scene==31
 local pyrite=coloRoute(desiredSpecies) and pyriteDialogue[desiredSpecies] and b.scene==15
 local rematch=coloRoute(desiredSpecies) and b.scene==132 and (desiredSpecies==156 or desiredSpecies==217 or desiredSpecies==235)
 local chain=coloRoute(desiredSpecies) and b.scene==0xffffffff and prizeChain[desiredSpecies]
 local fish=coloRoute(desiredSpecies) and desiredSpecies==223 and b.scene==15
 local yan=coloRoute(desiredSpecies) and desiredSpecies==193 and b.scene==15
 if phase==3 then
  remaining=distance(seed,press)
  local scene=fieldScene(desiredSpecies,u32(map[1]-0x178))
  if trainer~=b.owner or scene~=b.scene or (not rematch and not ereader and steps>2000000) then restore() return end
  b.idle=b.idleSeed==seed and (b.idle or 0)+1 or 0
  b.idleSeed=seed
  if b.idle>(dun and 240 or 1200) then
   if dun then b.sceneFailed=true end
   restore() return
  end
  if b.empty then
   if remaining<=1000 or remaining>birdRange(b,desiredSpecies) then phase,steps=13,0 end
   return
  end
  if ereader then
   -- Setup varies with the room animation. Re-use the measured delay
   -- from B to the enemy trainer ID. Measure the active list cadence.
   if b.listSeed and seed~=b.listSeed then
    local delta=distance(b.listSeed,seed)
    if delta>0 and delta<=1024 then
     b.readerStep=delta
     b.readerPeak=math.max(b.readerPeak or 0,delta)
    end
   end
   b.listSeed=seed
   local burst=(b.readerPeak or 0)>32 and b.readerPeak or 0
   local tail=burst>0 and (b.readerTail or 14750) or 0
   local lead=b.readerLead or b.readerDelay or (tail>0 and tail+300 or 531)
   while remaining<lead or remaining>readerLimit do
    if not b.rows[b.index+1] then near=nil finishBird(b) return end
    b.index=b.index+1
    birdTarget(b)
    b.noFine=nil
    remaining=distance(seed,press)
   end
   -- Keep the checkpoint ahead of the largest exit lead, but avoid
   -- replaying another 900 calls on every calibration attempt.
   if remaining>tail+900+8*burst then near=nil return end
   if not near then
    saving=rollback..".near.sav"
    phase,steps=1,0
    SaveState(false,saving)
    return
   end
   -- Leave enough for Summary entry without spending hundreds of
   -- extra calls at its much slower cadence.
   -- Start with the lead Summary while the checkpoint still has room.
   local fine=not b.summaryTried and not b.noFine and remaining>=lead+60
   if fine and remaining>lead+105+2*burst then return end
   if not fine then b.menu,b.closeAt,b.readerGap=nil,nil,nil end
   if not fine and remaining>=lead+(b.readerStep or 5) and (b.readerLead or b.readerDelay or remaining~=543) then return end
   b.readerFine=fine
   if fine then
    b.menu,b.slowSeed,b.cadence,b.summaryFire,b.closeAt=nil,nil,nil,nil,nil
    b.summaryTried=true
    b.readerExit=seed
    -- The shared Summary routine presses B twelve calls before its target.
    local initialExit=burst>0 and desiredSpecies==175 and 422 or 423
    b.readerGap=(b.summaryDelay or initialExit)-12
   end
   -- Adjacent lock frames often map to the same PID. Do not repeat the
   -- same B input after restoring the near checkpoint.
   if b.lastExit and (seed==b.lastExit or distance(seed,b.lastExit)<1800) then return end
   if not fine then b.lastExit=seed end
   b.prior={}
   for i=0,5 do b.prior[i]=u32(map[3]+i*stride) end
   PressButton("B")
   phase,steps=6,0
   return
  end
  if dun then
   -- GC6J animated Snag List, measured from B to the encounter seed.
   -- Use the lead summary only while it advances one call at a time.
   while remaining<13800 or remaining>birdRange(b,desiredSpecies) do
    if not b.rows[b.index+1] then near=nil finishBird(b) return end
    b.index=b.index+1
    birdTarget(b)
    remaining=distance(seed,press)
    if near and remaining<=16500 then restore(true) return end
    near=nil
   end
   -- Reserve room for one more animated Snag List update while saving.
   if b.lastList and b.lastList~=seed then
    local jump=distance(b.lastList,seed)
    if jump<4096 then b.listJump=math.max(b.listJump or 0,jump) end
   end
   b.lastList=seed
   if remaining>math.max(16500,15150+(b.listJump or 0)*2) then near=nil return end
   if not near then
    saving=rollback..".near.sav"
    phase,steps=1,0
    SaveState(false,saving)
    return
   end
   local plausible=(not b.noFine and remaining>=14800 and remaining<=15150) or (exitGap==4 and treeExit or snagExit)[remaining] or (b.exits and b.exits[remaining])
   if b.replayGap and remaining>b.replayGap then return end
   if remaining==b.replayGap then
    b.replayGap=nil
   else
    b.replayGap,b.summaryFire,b.summaryTimes=nil,nil,nil
    if not plausible or (b.tried and remaining>=b.tried) then return end
   end
   b.fine,b.menu,b.closeAt,b.slowSeed=nil,nil,nil,nil
   b.checkedEntry,b.backSeed,b.talkAt,b.confirmAt=nil,nil,nil,nil
   b.cadence,b.predictedExit=nil,nil
   b.exitSeed=seed
   b.tried=remaining
   b.prior={}
   for i=0,5 do b.prior[i]=u32(map[3]+i*stride) end
   PressButton("B")
   phase,steps=6,0
   return
  end
  local johto=code=="GC6J" and b.scene==3 and (desiredSpecies==153 or desiredSpecies==156 or desiredSpecies==159)
  if chain and chain.variable and not near then
   if not b.sampleSeed then b.sampleSeed,b.sampleAt=seed,steps end
   if steps-b.sampleAt>=400 then
    b.waitRate=distance(b.sampleSeed,seed)/(steps-b.sampleAt)
    b.sampleSeed,b.sampleAt=seed,steps
   end
   b.estimate=b.exitLead or (b.waitRate and math.max(100,math.min(480,math.floor(440*b.waitRate+4.5)))) or 175
  end
  local window=chain and chain.variable and (b.estimate+60) or rematch and 12 or croconaw and 3500 or togetic and 185 or chain and (chain.gap+1400) or meditite and 680 or yan and 8500 or johto and 3000 or 1400
  if not near and remaining<=window then
   saving=rollback..".near.sav"
   phase,steps=1,0
   SaveState(false,saving)
   return
  end
  poll=poll+1
  -- The hideout dialogue advances in small, widely spaced bursts.
  -- Press on the live seed rather than replaying the Phenac transition.
  if rematch then
   local gap=desiredSpecies==235 and 8 or 4
   if remaining>gap and remaining<=1000000 then return end
   if remaining==gap then b.fire=poll
   else
    if not b.rows[b.index+1] then finishBird(b) return end
    b.index=b.index+1
    birdTarget(b)
    near=nil
    return
   end
  end
  if chain and chain.variable and not b.fire then
   if remaining>b.estimate and remaining<=1000000 then return end
   b.before,b.after=nil,nil
   b.fire,b.lo,b.hi,b.probes=poll,1,nil,0
  end
  if togetic and not b.fire then
   if remaining>112 and remaining<=1000000 then return end
   b.fire,b.lo,b.hi,b.probes=poll,1,nil,0
  end
  if b.fire then
   if poll>=b.fire then
    if fish then
     b.entered=nil
     SetMainStickY(255)
    else PressButton("A") end
    if chain and chain.variable then b.inputSeed=seed end
    b.frozen,b.probe=nil,nil
    b.prior={}
    for i=0,5 do b.prior[i]=u32(map[3]+i*stride) end
    phase,steps=6,0
   end
   return
  end
  -- Phenac: a partial field update (38/78 calls) then 516/548 calls
  -- before generation. Only replay on a compatible field boundary.
  local boundary=johto and b.last and distance(b.last,seed)>=70
  local match=false
  if boundary then
   -- NPC calls may occur between the full and partial updates.
   local function fits(delay)
    local gap=remaining-delay
    return (gap>=38 and gap<=41) or (gap>=78 and gap<=81)
   end
   match=fits(516) or fits(548) or (b.delay and fits(b.delay))
   -- Periodically sample a real battle even if timing has drifted.
   if not b.rolling or (b.skips or 0)>=15 then
    match=match or (remaining>=536 and remaining<=652)
   end
  end
  -- Pyrite Square (Quagsire, Flaaffy, Furret, Misdreavus, Slugma, Skiploom, Noctowl) and Qwilfish: the update 23 polls after A is followed by
  -- 11, 19 or 27 more calls to the target, depending on the field cycle.
  local qEdge=pyrite and b.last~=seed and (remaining==11 or remaining==19 or remaining==27)
  local minimum=croconaw and 8 or transition and 4 or chain and chain.gap+1 or fish and 9 or yan and 8 or johto and math.min(554,(b.delay or 516)+38) or 9
  local transitionEdge=transition and b.last~=seed and (not croconaw or remaining==8) and remaining<=(raikou and 12 or vibrava and 24 or (ariados or granbull) and 13 or 20)
  if transitionEdge or qEdge or match or remaining<minimum or remaining>1000000 then
   -- The field advances twice per input window. In fallback mode avoid
   -- loading a battle when the measured midpoint is far from the target.
   local jump=b.last and distance(b.last,seed) or 0
   local gap=b.last and distance(b.last,press) or 0
   -- GC6J Meditite: estimate the half-update from the observed jump.
   -- Keep single-target attempts unconditional. Widen if a replay drifts.
   local tolerance=meditite and (b.tolerance or 2) or 4
   local unlikely=b.rows[b.index+1] and math.abs(gap-8-jump/2)>tolerance
   if meditite then b.midpoint=jump/2+8 end
   local edge=b.edge
   if johto then
    edge=poll
    unlikely=not match
    b.skips=match and 0 or (b.skips or 0)+1
   end
   -- Yanma: waiting and advancing the dialogue consume the same calls
   -- until the interior freezes four calls before the generation seed.
   local lead=yan and 1309 or 21
   -- Remoraid: room 28 freezes 68 polls after entry, eight calls before the target.
   if fish then
    b.expectedWalk=b.walk or 5
    lead=68+b.expectedWalk
    edge=poll
    unlikely=remaining~=8
   end
   if pyrite then
    edge=poll
    lead=23
    unlikely=not qEdge
   end
   if transition then
    -- The transition freezes on a partial field update, four calls before generation.
    edge=poll
    lead=croconaw and 137 or raikou and 184 or granbull and 21 or 24
    unlikely=not transitionEdge or (b.rows[b.index+1] and remaining<((ariados or granbull) and 8 or 6))
   end
   if chain then lead=chain.lead edge=poll unlikely=remaining~=chain.gap end
   if yan then edge=poll unlikely=remaining>7 end
   if near and edge and edge>lead and not unlikely then
    b.fire=edge-lead
    nearTries=nearTries+1
    restore(true)
   else
    b.index=b.index+1
    if not b.rows[b.index] then b.index=b.index-1 finishBird(b) return end
    birdTarget(b)
    if remaining>1000000 then remaining=distance(seed,press) end
    -- GC6J Croconaw has not received A yet. The live field is already
    -- the replay of the checkpoint. Keep its poll counter for close rows.
    if croconaw and near and distance(seed,press)<=window then return end
    if (yan or fish or chain or pyrite or transition) and near and distance(seed,press)<=window then
     b.next=true
     restore(true)
    elseif distance(seed,press)>window then near=nil end
   end
   return
  end
  if b.last~=seed then b.edge,b.last=poll,seed end
 elseif phase==6 then
  if dun then
   local scene=u32(map[1]-0x178)
   local entryGap=desiredSpecies==235 and 8 or 4
   if b.still and scene==132 then scene=0xffffffff end
   if (not ereader or b.readerFine) and trainer==b.owner and not b.noFine and not b.closeAt then
    remaining=distance(seed,press)
    if ereader and not b.menu and scene==0xffffffff then
     local tail=distance(b.readerExit,seed)
     if tail>1000 and tail<50000 then b.readerTail=tail end
     if remaining<60 or remaining>5000 then restore(true) return end
    end
    if not b.menu and scene==0xffffffff and remaining>=60 and remaining<=(ereader and 5000 or 1600) then b.menu=steps end
    if b.menu then
     local t=steps-b.menu
     ReleaseButton("B")
     if (scene~=0xffffffff and scene~=911) or (t>=660 and scene~=911) or t>13000 then
      b.noFine=true restore(true) return
     end
     if t>=220 and t<232 then SetMainStickY(255) end
     if t>=440 and t<1100 and t%220<12 then PressButton("A") else ReleaseButton("A") end
     if t<1100 then return end
     if not b.slowSeed then b.slowSeed,b.slowAt=seed,t end
     if seed~=b.slowSeed then
      if distance(b.slowSeed,seed)>1 then b.noFine=true restore(true) return end
      b.cadence=t-b.slowAt==4 and (b.cadence or 0)+1 or 0
      b.slowSeed,b.slowAt=seed,t
     elseif t-b.slowAt>240 then b.noFine=true restore(true) return end
     -- Reuse observed summary timings only on the same checkpoint and exit.
     if b.still and remaining<=48 and t==b.slowAt then
      b.summaryTimes=b.summaryTimes or {}
      b.summaryTimes[remaining]=t
     end
     -- Eight consecutive four-poll intervals predict the final call
     -- 48 polls ahead. Exit one poll later. Verify again before battle.
     if not b.summaryFire and not b.exactOnly and (b.cadence or 0)>=8
        and t==b.slowAt and remaining==(b.still and (b.fieldGap or (entryGap+6)) or (b.readerGap or exitGap))+12 then
      b.summaryFire,b.predictedExit=t+1,true
     end
     -- Blinks interrupt the slow summary. Observe the actual final call,
     -- then replay the same exit and press B 47 polls before the freeze.
     if ereader and not b.summaryFire and remaining<=b.readerGap+12 then b.noFine=true restore(true) return end
     if not b.summaryFire then
      local targetGap=b.still and (b.fieldGap or (entryGap+6)) or (b.readerGap or exitGap)
      if remaining>(ereader and 5000 or 1600) or remaining<targetGap then restore(true) return end
      if remaining==targetGap then
       b.summaryFire,b.replayGap=t-47,b.tried
       restore(true)
      end
      return
     end
     if t<b.summaryFire then return end
     b.summaryFire=nil
     b.closeAt=true
     if ereader then b.lastExit=seed end
     steps=0
    end
   end
  end
  if ereader then
   local scene=u32(map[1]-0x178)
   if trainer~=b.owner or (scene~=914 and scene~=0xffffffff and scene~=14 and not (b.closeAt and scene==911))
      or (scene==914 and steps>600) or steps>1800 then
    b.sceneFailed=true restore() return
   end
   -- Idle scene also covers the PDA transition. A at 480 can reopen
   -- the list. Mareep needed fewer retries with the longer exit.
   local slow=desiredSpecies==179
   local releaseAt,confirmAt=slow and 704 or 576,slow and 720 or 600
   if steps<releaseAt and steps%64<12 then PressButton("B") else ReleaseButton("B") end
   if scene==0xffffffff and steps>=confirmAt and steps%60<12 then PressButton("A") else ReleaseButton("A") end
  elseif dun then
   local scene=u32(map[1]-0x178)
   local entryGap=desiredSpecies==235 and 8 or 4
   local walking=b.still and (desiredSpecies==217 or desiredSpecies==235)
   if b.still and scene==132 then scene=0xffffffff end
   -- Miltank: elevator, rooftop cutscene, battle. Inputs stop on battle entry.
   local rooftop=miltank and steps>=900 and (scene==123 or scene==118)
   if trainer~=b.owner or (not rooftop and scene~=914 and scene~=0xffffffff and scene~=menuBattle[desiredSpecies] and not (scene==911 and b.closeAt))
      or (scene==914 and steps>600) or steps>(miltank and 9500 or desiredSpecies==227 and 5400 or tree and 4200 or 1600) then
    b.sceneFailed=true restore() return
   end
   -- Gligar uses a team seed (+4); Stantler and Piloswine use the individual seed (+8). Retry an adjacent
   -- input if the exit differed from the measured animation phase.
   remaining=distance(seed,press)
   if remaining>1000000 then remaining=0 end
   -- A list animation can overshoot before the field even appears.
   -- Leave the next candidate on the same checkpoint, without walking.
   local overshot=walking and not b.closeAt and not b.talkAt and remaining==0 and scene~=201
   -- Hold the last dialogue page. The transition consumes four calls
   -- before scene 201. Only Smeargle needs another four after entry.

   local waiting=walking and b.talkAt and not b.confirmAt and scene==0xffffffff
      and steps-b.talkAt>=(desiredSpecies==217 and 230 or 165)
   if waiting then
    ReleaseButton("A")
    local lead=distance(seed,press)
    if lead<entryGap or lead>1000000 then
     -- Several adjacent team seeds can generate the same locked target.
     for j=b.index+1,#b.rows do
      local row=b.rows[j]
      local ahead=distance(seed,row[1])
      if ahead<=1000000 and ahead>entryGap+16 then break end
      if ahead>=entryGap and ahead<=entryGap+16 then
       b.index,press,desiredPid,desiredIvs=j,row[1],row[2],row[3]
       lead=ahead
       break
      end
     end
    end
    if lead==entryGap then b.confirmAt=steps
    elseif lead>entryGap and lead<=entryGap+32 and steps-b.talkAt<2600 then return end
   end
   if b.still and (overshot or (scene==201 and not b.checkedEntry) or (waiting and not b.confirmAt)) then
    b.checkedEntry=true
    local diff=distance(seed,press)-entryGap+(walking and scene==201 and 4 or 0)
    if diff>0x7fffffff then diff=diff-0x100000000 end
    if diff~=0 and b.predictedExit and not walking then
     b.exactOnly,b.replayGap=true,b.tried
     restore(true) return
    end
    if diff~=0 and b.closeAt and math.abs(diff)<=32 and (b.fieldRetries or 0)<3 then
     b.fieldGap=math.max(entryGap,(b.fieldGap or (entryGap+6))-diff+(waiting and 2 or 0))
     if desiredSpecies~=156 then
      local observed=b.summaryTimes and b.summaryTimes[b.fieldGap]
      if observed and observed>=1147 then b.summaryFire=observed-47 end
      b.exactOnly=b.predictedExit or b.exactOnly
     end
     b.fieldRetries=(b.fieldRetries or 0)+1
     b.replayGap=b.tried
     restore(true) return
    end
    if walking and diff~=0 then
     if not b.rows[b.index+1] then finishBird(b) return end
     b.index=b.index+1
     birdTarget(b)
     b.next=true
     restore(true) return
    end
   end
   if not b.still and scene==0xffffffff and steps>=360 and remaining~=exitGap then
    if not b.closeAt and b.exitSeed then
     local gap=distance(b.exitSeed,seed)+exitGap
     if gap>=13800 and gap<16500 then
      b.exits=b.exits or {}
      b.exits[gap]=true
     end
    end
    local actual=seed
    for i=1,exitGap do actual=nextSeed(actual) end
    local matched=false
    for i=b.index+1,#b.rows do
     if b.rows[i][1]==actual then
      b.index=i
      birdTarget(b)
      matched=true
      break
     end
    end
    if not matched then
     if b.predictedExit then b.exactOnly,b.replayGap=true,b.tried end
     restore(true) return
    end
   end
   if b.still then
    -- The field request also appears inside the party menu. The first
    -- overworld RNG update after backing out marks the return to play.
    if scene==0xffffffff then
     b.backSeed=b.backSeed or seed
     if seed~=b.backSeed and not b.talkAt then b.talkAt=steps end
    end
    if b.talkAt or scene==201 then
     ReleaseButton("B")
     if scene~=201 and walking and steps-b.talkAt<walkDuration(75) then
      ReleaseButton("A")
      SetMainStickY(1)
     elseif scene~=201 and (steps-(b.confirmAt or b.talkAt))%8<4 then PressButton("A") else ReleaseButton("A") end
    else
     ReleaseButton("A")
     if steps%32<8 then PressButton("B") else ReleaseButton("B") end
    end
    if scene~=201 then return end
   end
   if steps<704 and not b.still and steps%64<12 then PressButton("B") else ReleaseButton("B") end
   if tree and not b.still and not talkInPlace[desiredSpecies] and steps>=900 then
    if desiredSpecies==190 or desiredSpecies==205 or desiredSpecies==227 then
     if steps<900+walkDuration(160) then SetMainStickX(desiredSpecies==227 and 255 or 1) end
    elseif stairs[desiredSpecies] then
     if steps<900+walkDuration(160) then SetMainStickY((miltank or desiredSpecies==214 or desiredSpecies==215) and 255 or 1) end
    elseif steps<900+walkDuration(48) then SetMainStickY(255) end
   end
   if (scene==0xffffffff or rooftop) and steps>=(tree and 1100 or 900) and steps%(miltank and 36 or tree and 60 or 40)<(miltank and 10 or 12) then PressButton("A") else ReleaseButton("A") end
  elseif rematch or pyrite or meditite or transition then
   local battle=rematch and 201 or transition or meditite and 206 or 205
   local scene=fieldScene(desiredSpecies,u32(map[1]-0x178))
   if trainer~=b.owner or (scene~=b.scene and scene~=battle) or (scene==b.scene and steps>((togetic or raikou or croconaw) and 260 or 100)) or steps>480 then
    b.sceneFailed=true restore() return
   end
   if steps<12 then PressButton("A") elseif steps==12 then ReleaseButton("A") end
  elseif chain then
   local scene=u32(map[1]-0x178)
   if trainer~=b.owner or (scene~=0xffffffff and scene~=chain.battle) or steps>chain.limit then
    b.sceneFailed=true restore() return
   end
   -- Shuckle: the victory text and the outgoing animation consume different
   -- amounts. Measure the frozen seed before the next team is generated.
   if chain.variable and steps==470 then
    local cost=distance(b.inputSeed,seed)+4
    if cost<650 then b.exitLead=b.exitLead and (2*b.exitLead+cost)//3 or cost end
    local delta=distance(seed,press)-4
    if delta>0x7fffffff then delta=delta-0x100000000 end
    if delta~=0 then
     if delta>0 then b.lo,b.before=b.fire+1,delta else b.hi,b.after=b.fire-1,-delta end
     b.probes=b.probes+1
     if b.probes>=(b.rolling and 4 or 9) or (b.hi and b.lo>b.hi) then
      if not b.rows[b.index+1] then finishBird(b) return end
      b.index=b.index+1
      birdTarget(b)
      b.next=true
     else
      local shift=math.min(500,math.max(4,math.floor(math.abs(delta)/math.max(0.1,b.waitRate or 1/3)+0.5)))
      local predicted=b.fire+(delta>0 and shift or -shift)
      if b.before and b.after then
       predicted=math.floor(b.lo-1+(b.hi-b.lo+2)*b.before/(b.before+b.after)+0.5)
       predicted=math.max(b.lo,math.min(b.hi,predicted))
      elseif b.hi then predicted=math.min(b.hi,predicted) end
      b.fire=math.max(b.lo,predicted)
     end
     restore(true) return
    end
   end
   if (scene==0xffffffff or (chain.variable and steps<420)) and steps%32<12 then PressButton("A") else ReleaseButton("A") end
  elseif yan or fish then
   local scene=u32(map[1]-0x178)
   -- The RNG intentionally stalls during dialogue. Use scene deadlines instead.
   local room=fish and 28 or 25
   if trainer~=b.owner or (scene~=15 and scene~=room and scene~=207)
      or (scene==15 and (b.entered or steps>(fish and walkDuration(60) or 1750))) or (scene==room and steps>3650) or steps>4200 then
    b.sceneFailed=true
    restore()
    return
   end
   if fish then
    if scene==15 then SetMainStickY(255) return end
    if not b.entered then
     if scene~=room then b.sceneFailed=true restore() return end
     b.entered=steps
     b.walk=steps
    end
    -- Correct for distance to the threshold before starting dialogue.
    if steps==b.entered+140 and distance(seed,press)~=8 and not b.corrected then
     local earlier=b.fire+b.expectedWalk-b.walk
     if earlier>0 and earlier~=b.fire then
      b.corrected=true
      b.fire=earlier
      restore(true)
      return
     end
    end
    if steps<b.entered+215 then return end
   end
   if scene~=207 and steps%32<12 then PressButton("A") else ReleaseButton("A") end
  elseif steps<10 then PressButton("A") elseif steps==10 then ReleaseButton("A") end
  -- Outskirt Stand: read the frozen transition before the enemy team loads.
  if togetic and steps==170 and u32(map[1]-0x178)==200 then
   local delta=distance(seed,press)-4
   if delta>0x7fffffff then delta=delta-0x100000000 end
   if delta~=0 then
    if delta>0 then b.lo=b.fire+1 else b.hi=b.fire-1 end
    b.probes=b.probes+1
    if b.probes>=5 or (b.hi and b.lo>b.hi) then
     if not b.rows[b.index+1] then finishBird(b) return end
     b.index=b.index+1
     birdTarget(b)
     b.next=true
    else
     local predicted=b.fire+(delta>0 and 1 or -1)*math.max(4,math.floor(math.abs(delta)*1.4+0.5))
     if b.hi and (predicted<b.lo or predicted>b.hi) then predicted=(b.lo+b.hi)//2 end
     b.fire=math.max(b.lo,predicted)
    end
    restore(true) return
   end
  end
  if (meditite or transition) and steps==(raikou and 208 or 36) then b.probe=seed end
  if (meditite or transition) and steps==(raikou and 220 or 48) and seed==b.probe and u32(map[1]-0x178)==(transition or 206) then
   local goal=nextSeed(nextSeed(nextSeed(nextSeed(seed))))
   if meditite then
    local drift=math.abs(distance(b.last,goal)-b.midpoint)
    if drift>2 then b.tolerance=math.min(4,math.ceil(drift)) end
   end
   -- A stable transition seed rules out a miss before battle animation.
   -- Only short-circuit non-shinies, and always verify possible hits in RAM.
   if b.rolling and goal~=press and b.rows[b.index+1] then
    local a=nextSeed(nextSeed(nextSeed(nextSeed(goal))))
    if ((a>>16 ~ nextSeed(a)>>16 ~ b.owner ~ (b.owner>>16))&65535)>=8 then
     b.index=b.index+1
     birdTarget(b)
     b.next=true
     restore(true)
     return
    end
   end
  end
  if steps==60 then b.frozen=seed end
  local pid
  for i=0,5 do
   local a=map[3]+i*stride
   local current=u32(a)
   -- Three ordinary Smeargle share the opposing team with Shadow 55.
   local targetSlot=not (rematch or b.still) or desiredSpecies~=235 or ReadValue16(a-4+0xd8)==55
   if targetSlot and ReadValue16(a-4)==desiredSpecies and current~=b.prior[i] and current~=0xffffffff then
    local iv=member(a):match("^%d+ %d+ %d+ (%d+)")
    if iv then
     if current==desiredPid and tonumber(iv)==desiredIvs then
      ReleaseButton("A") phase,active=11,false return
     end
     if ereader and b.lastExit then
      local owner=u32(a+0x10)
      local x=b.lastExit
      for calls=1,750 do
       x=nextSeed(x)
       if ((nextSeed(x)&0xffff0000)|(x>>16))==owner then
        if b.readerFine then
         b.summaryDelay=math.max(380,math.min(500,calls-1))
        else
         b.readerDelay=math.max(400,math.min(550,calls-(b.readerStep or 5)))
        end
        break
       end
      end
     end
     if current~=0 then pid=current end
    end
   end
  end
  if pid then
   ReleaseButton("A")
   if b.frozen and b.scene==3 and coloRoute(desiredSpecies) then
    local a=nextSeed(nextSeed(nextSeed(nextSeed(b.frozen))))
    for delta=0,1500 do
     local z=nextSeed(a)
     if ((a&0xffff0000)|(z>>16))==pid then b.delay=delta break end
     a=z
    end
   end
   if ((pid~(pid>>16)~b.owner~(b.owner>>16))&65535)<8 then
    phase,active=12,false return
   end
   if ereader and b.readerFine and near then
    b.readerFine,b.lastExit,b.closeAt,b.menu=false,nil,nil,nil
    if b.summaryDelay and not b.summaryRetry then
     b.summaryRetry,b.summaryTried=true,nil
     if b.summaryDelay==b.readerGap+12 then b.summaryDelay=b.summaryDelay+1 end
    end
    restore(true)
    return
   end
   if ereader and near and not b.readerTail and b.readerDelay and (b.readerRetry or 0)<3 then
    -- The Togepi locked PID can cover hundreds of alternating frames.
    -- Move one Snag List update first to switch parity, then use calibration.
    local gap=distance(b.lastExit,press)
    if gap>=410 and gap<=600 then
     b.readerRetry=(b.readerRetry or 0)+1
     b.readerLead=gap-(b.readerStep or 5)
     if b.readerRetry==2 then b.readerLead=math.min(b.readerLead,b.readerDelay) end
     restore(true)
     return
    end
   end
   if b.rows[b.index+1] then
    b.index=b.index+1
    birdTarget(b)
    if ereader then b.noFine=nil end
    b.next=true
    restore(true)
   else finishBird(b) end
  elseif not dun and not chain and not fish and not yan and steps>480 then restore() end
 end
end
-- The settings flag is checked only on requests and phase changes.
local logRequest
local function logAutomation(event,seed)
 local path=os.getenv("PRP_NGC_LOG")
 if not path or path=="" then return end
 local enabled=io.open(dir.."/../ngc-auto.enabled","r")
 if not enabled then return end
 enabled:close()
 local f=io.open(path,"a")
 if not f then
  path=dir.."/../../logs/ngc-auto.log"
  f=io.open(path,"a")
  if not f then return end
 end
 if (f:seek("end") or 0)>262144 then
  f:close()
  f=io.open(path,"w")
  if not f then return end
 end
 f:write(string.format("%s %s %s frame=%d seed=%08X scene=%08X room=%d party=%d species_internal=%d target=%08X pid=%08X phase=%d candidate=%d\n",
  os.date("%Y-%m-%d %H:%M:%S"),code,event,GetFrameCount(),seed,u32(map[1]-0x178),currentRoom(false) or -1,party and 1 or 0,
  desiredSpecies or 0,logRequest or press or 0,desiredPid or 0,phase,bird and bird.index or 0))
 f:close()
end
local function control(seed,trainer)
 if tick%6==1 or (active and not capture and not (bird and phase==3)) then
  local path=dir.."/request"
  local f=io.open(path,"r")
  if f then
   local k,t,s,target,offset,adjust,button,dex=f:read("*n","*n","*n","*n","*n","*n","*n","*n")
   local candidates
   if k==27 or k==28 or k==30 then
    candidates={{t,s,target}}
    for i=1,511 do
     local a,b,c=f:read("*n","*n","*n")
     if not c then break end
     candidates[#candidates+1]={a,b,c}
    end
   end
   f:close()
   if offset and os.remove(path) then
    if k==32 and capture and capture.token==t then k=9 end
    if k==31 and catchScripts[code] and not active and dex and adjust and adjust>=1 and adjust<=100 then
     capture={token=t,pid=s,dex=dex,owner=offset,attempt=1,limit=adjust,seen={}}
     if trainer~=offset or not catchPresent(capture) or catchStored(capture) or caughtInBattle(capture,true) then
      catchReport(-3) capture=nil
     else
      kind,bird,reward,near,saving,fallback,switching=31,nil,nil,nil,nil,nil,false
      stopAfterLoad,stopAfterSave,retry,skipped=false,false,false,false
      phase,active,steps,remaining=1,true,0,0
      rollback="Pilot-"..dir:match("(%x+)$")..".sav"
      catchReport(1)
      SaveState(false,rollback)
     end
    elseif k==9 and capture and phase==1 then stopAfterSave=true
    elseif k==9 and not active then phase=-2
    elseif k==9 and active and phase==7 then stopAfterLoad=true
    elseif k==9 and active and saving then stopAfterSave=true
    elseif k==9 and active then
     if phase==1 then phase,active=-2,false else restore() end
    elseif (k==28 or k==29) and active and phase==13 and bird and bird.rolling then
     if dex~=desiredSpecies or trainer~=bird.owner or trainer~=offset or fieldScene(dex,u32(map[1]-0x178))~=bird.scene then restore()
     else
      bird={scene=bird.scene,still=bird.still,noFine=bird.noFine,exits=bird.exits,tolerance=bird.tolerance,walk=bird.walk,delay=bird.delay,skips=bird.skips,rows=candidates,index=1,owner=trainer,rolling=true,empty=k==29}
      phase,steps,near,poll,nearTries=3,0,nil,0,0
      press=t
      if k==28 then birdTarget(bird) end
      remaining=distance(seed,press)
     end
    elseif (k==23 or k==24 or k==27 or k==30) and not active then
     bird=(k==27 or k==30) and {rows=candidates,index=1,owner=trainer,rolling=k==30} or nil
     -- Same request order as mGBA: seed, PID, packed IVs, trainer, offset, key, species.
     near,saving,stopAfterSave,stopAfterLoad=nil,nil,false,false
     poll,fire,early,late,nearTries=0,nil,nil,nil,0
     skipped=false
     model,planned=false,nil
     fallback,switching=false,false
     kind,desiredPid,desiredIvs,desiredSpecies=23,s,target,dex
     reward,dialogue,stalled,tgtReward=k==24,nil,0,t
     previous,tries,measured,errorRolls=nil,0,nil,0
     local invalidReward=reward and (not coloRoute(dex) or dex~=335 or u32(map[1]-0x178)~=204
       or ReadValue16(map[3]-4)~=370 or ReadValue16(map[3]+stride-4)~=295)
     if bird then bird.scene=fieldScene(dex,u32(map[1]-0x178)) logRequest=t end
     if bird then bird.still=button==2 and coloRoute(dex) and (dex==156 or dex==217 or dex==235) end
     if bird and (not party or (bird.still and bird.scene~=132) or not validStart(dex,bird.scene)) then phase=-9 remaining=bird.scene
     elseif invalidReward or not dex or dex<1 or dex>411 or offset~=trainer or (button~=1 and not (bird and bird.still)) or adjust<0 or adjust>10000
        or checkTeam(party) or checkTeam(map[3]) then phase=-4
     else
      press=t
      for i=1,adjust do press=((press-0x269ec3)*0xb9b33155)&0xffffffff end
      remaining=distance(seed,press)
      -- A running Snag List may already have passed the first row in transit.
      local rollingList=bird and bird.rolling and coloRoute(dex) and (dex==206 or menuScene[dex]) and bird.scene==914
      if remaining>(reward and 10000000 or code=="GC6J" and readerSpecies[dex] and readerLimit or birdRange(bird,dex)) and not (rollingList and remaining>0x80000000) then phase=-4
      else
       phase,active,steps=1,true,0
       rollback="Pilot-"..dir:match("(%x+)$")..".sav"
       SaveState(false,rollback)
      end
     end
    elseif k==16 and not active then
     bird=nil
     reward=false
     model,planned,planSteps=(code=="GC6J" and button==79 or code=="GC6E" and button==73),nil,nil
     fallback,baseSeed,candidate,requestedDelay,switching=not xd and adjust==1,seed,1,offset,false
     kind,origin,tries,measured,skipped=k,target,0,nil,false
     attempted,previous,errorRolls={},nil,nil
     near,saving,stopAfterSave,stopAfterLoad=nil,nil,false,false
     poll,fire,early,late,nearTries=0,nil,nil,nil,0
     local one=nextSeed(target)
     goal=t|(s<<16)
     press=target
     if offset<0 or offset>10000 or (one>>16)~=t or (nextSeed(one)>>16)~=s then
      phase=-4
     else
      probe=offset==0 and not xd and not model
      if probe then press=seed end
      for i=1,offset do press=((press-0x269ec3)*0xb9b33155)&0xffffffff end
      local validPlan=not model or planNaming(false)
      remaining=distance(seed,press)
      if not validPlan then phase=-12
      elseif remaining>(reward and 10000000 or 1000000) then phase=-4
      else
       phase,active,steps=1,true,0
       rollback="Pilot-"..dir:match("(%x+)$")..".sav"
       SaveState(false,rollback)
      end
     end
    end
   end
  end
 end
 if not active then return end
 steps=steps+1
 if capture then catchTick(seed,trainer) return end
 if bird and phase==13 then if steps>1800 then restore() end return end
 if bird and (phase==3 or phase==6) then advanceBird(seed,trainer) return end
 if phase==3 then
  if kind==16 and probe then press,probe=seed,false end
  remaining=distance(seed,press)
  -- GC6 Makuhita uses internal slot 335. Preserve the initial rollback
  -- even when the player wants to replay just the final approach.
  if (kind==16 or reward) and not xd and not near and remaining>=(reward and 24 or 128) and remaining<=300 then
   saving=rollback..".near.sav"
   phase,steps=1,0
   SaveState(false,saving)
   return
  end
  if near then
   poll=poll+1
   if fire then
    if poll<fire then return end
    press,remaining=seed,0
   end
  end
  -- A video frame can consume multiple RNG calls. Sample the first
  -- reachable point after a small crossing, then bracket it on replay.
  if kind==16 and not xd and previous and distance(press,seed)<=64 and not attempted[seed] then
   press,remaining=seed,0
  end
  if reward then
   stalled=previous==seed and stalled+1 or 0
   if stalled>1200 or u32(map[1]-0x178)~=204 then restore() return end
   if previous and distance(press,seed)<=32 then remaining=0 end
  end
  if remaining==0 then
   if reward then pressSeed,dialogue=seed,nil end
   if kind==16 then attempted[press]=true end
   beforePid=party and u32(party)
   before=trainer
   PressButton("A") phase,steps=6,0
  elseif remaining>(reward and 10000000 or 1000000) or steps>(reward and 50000000 or model and 2001000 or 1001000) then
   skipped=kind==16
   restore(skipped and remaining>1000000 and nextCandidate())
  else previous=seed end
 elseif phase==6 then
  -- Dolphin can poll twice per video frame. Keep A down through a game input cycle.
  if reward then
   -- At the prize message the battle is still consuming RNG calls.
   -- The following dialogue freezes it, four calls before team generation.
   local scene=u32(map[1]-0x178)
   if scene==0xffffffff and steps>30 and not dialogue then
    dialogue=seed
    for j=1,4 do dialogue=nextSeed(dialogue) end
    measured=distance(pressSeed,dialogue)
   end
   if steps<8 or (dialogue and scene==0xffffffff and steps%100<8) then PressButton("A")
   else ReleaseButton("A") end
   local a=map[3]+2*stride
   if ReadValue16(a-4)==335 and member(a)~="-" then
    ReleaseButton("A")
    if checkTeam(map[3]) then phase,active=11,false return end
    if not dialogue or not near or nearTries>=10 then restore() return end
    errorRolls=distance(tgtReward,dialogue)
    if errorRolls>=0x80000000 then errorRolls=errorRolls-0x100000000 end
    if errorRolls==0 or math.abs(errorRolls)>200 then restore() return end
    nearTries=nearTries+1
    fire=nextPoll(errorRolls)
    if fire and fire~=poll and fire<3000 then restore(true) else restore() end
   elseif steps>1800 then restore() end
   return
  end
  if kind==16 and not xd and steps<4 then PressButton("A")
  elseif steps==(kind==16 and not xd and 4 or 1) then ReleaseButton("A") end
  if kind==23 and (checkTeam(party) or checkTeam(map[3])) then phase,active=11,false
  elseif kind==16 and party and ((trainer~=0 and trainer~=before) or
    (trainer==0 and goal==0 and beforePid and
     u32(party)~=beforePid and
     u32(party+(xd and -4 or 0x10))==0 and
     member(party)~="-")) then
   if trainer==goal then
    if not xd and steps<4 then ReleaseButton("A") end
    errorRolls=0
    measured=measure(trainer)
    remaining,phase,active=measured or 0,4,false
   elseif not xd then
    local delta=measure(trainer)
    if delta then
     measured=delta
     local aim=origin
     for i=1,delta do aim=((aim-0x269ec3)*0xb9b33155)&0xffffffff end
     tries=tries+1
     errorRolls=distance(aim,press)
     if errorRolls>=0x80000000 then errorRolls=errorRolls-0x100000000 end
     if errorRolls>0 and previous and distance(previous,aim)<=64 and not attempted[previous] then aim=previous end
     local again=tries<=5 and not attempted[aim]
     if near then
      nearTries=nearTries+1
      fire=nextPoll(errorRolls)
      again=nearTries<12 and fire~=nil and fire~=poll and fire<3000
     end
     skipped=not again
     press=aim
     restore(again or nextCandidate())
    elseif steps>600 then restore() end
   elseif steps>600 then restore() end
  elseif steps>600 then restore() end
 elseif (phase==1 or phase==7) and steps>1200 then phase,active=-3,false end
end
function onScriptCancel()
 if dir then os.remove(dir.."/advancing") end
 if trace then trace:close() trace=nil end
 if map then
  if active then ReleaseButton("A") if bird and (desiredSpecies==206 or bird.still or menuScene[desiredSpecies]) then ReleaseButton("B") end end
  os.remove(dir.."/frame")
 end
end
local sampleFrame,sampleRolls,rate
function onScriptUpdate()
 if not map then return end
 tick=tick+1
 if rtcOrigin then
  local initial=u32(map[1])
  if (initial~=1 and initial~=0) or tick>=600 then
   local match=initial==rtcOrigin
   SetScreenText(string.format("RTC  %08X  %s",initial,match and "OK" or "Seed mismatch"))
   local file=io.open(dir.."/rtc.txt","w")
   if file then file:write(string.format("%08X %08X\n",rtcOrigin,initial)) file:close() end
   rtcOrigin=nil
  end
 end
 if trace then monitorShadow(active) end
 if tick%6~=1 and not active then return end
 local ptr,seed=u32(map[2]),u32(map[1])
 local step=distance(past,seed)
 rolls=step>1000000 and 0 or rolls+step
 past=seed
 local frame=GetFrameCount()
 if not sampleFrame or frame<sampleFrame or step>1000000 then
  sampleFrame,sampleRolls,rate=frame,rolls,nil
 elseif frame-sampleFrame>=60 then
  rate=(rolls-sampleRolls)/(frame-sampleFrame)
  sampleFrame,sampleRolls=frame,rolls
 end
 local trainer=0
 party=nil
 if ptr>=0x80000000 and ptr<0x81800000 then
  local addr=(ptr+(xd and (0x15c+map[4]) or 0x7ffe42e0))&0x1ffffff
  if addr>0x1000 and addr<0x17ff000 then
   trainer=u32(addr)
   party=addr+(xd and 0x2c or 8)
  end
 end
 local old,wasActive=phase,active
 control(seed,trainer)
 if logRequest or (bird and old~=phase) then
  if os.date then pcall(logAutomation,logRequest and "request" or "phase",seed) end
  logRequest=nil
 end
 if active and not wasActive then
  local flag=io.open(dir.."/advancing","w")
  if flag then flag:close() end
 end
 if wasActive and not active and (phase==4 or phase==11 or phase==12) then
  local settings=io.open(dir.."/../../automation-alerts.txt","r")
  local pause=not settings or (settings:read(6) or ""):sub(6,6)~="0"
  if settings then settings:close() end
  if PauseEmulation and (pause or phase==12) then PauseEmulation() end
  os.remove(dir.."/advancing")
  local flag=io.open(dir.."/hit","w")
  if flag then flag:write(tostring(phase)) flag:close() end
 elseif wasActive and not active then
  os.remove(dir.."/advancing")
 end
 if old==phase and wasActive==active and tick%(capture and 24 or bird and active and phase==3 and 24 or 6)~=1 then return end
 local path=dir.."/frame"
 local file=io.open(path,"w")
 if not file then return end
 local predicted=0
 if phase==3 and rate and rate>0 and remaining<=(bird and readerSpecies[desiredSpecies] and readerLimit or birdRange(bird,desiredSpecies)) then
  predicted=frame+math.ceil(remaining/rate)
 end
 local shown=capture and active and 10 or phase
 local stage=""
 if active and bird and bird.still then
  if phase==3 then stage=bird.scene==132 and " 1" or " 2"
  elseif phase==6 and not bird.talkAt then stage=bird.menu and not bird.closeAt and " 3" or " 4" end
 end
 -- GC6J: both progress words gained bit 31 after the final battle
 -- in the sampled saves. This is a guide hint only, never an input gate.
 if code=="GC6J" and party and party+0x1bf00<0x1800000 and member(party)~="-" then
  local base=party-8-0xa4
  local a,b=u32(base+0x1bee8)>>31,u32(base+0x1bf00)>>31
  if a==b then stage=(stage=="" and " 0" or stage).." "..a end
 end
 local pending=remaining
 if near and phase==3 and fire then
  local left=math.max(0,fire-poll)
  predicted=frame+math.ceil(left/2)
  pending=rate and math.ceil(left*rate/2) or 0
 end
 if kind==23 and active and phase~=13 then shown=phase==6 and 10 or phase==3 and 3 or 8 end
 file:write(string.format("%08X %d %d %s %d %d %d %d %d %d %d %d %d %d %d %d%s\n%d\n",seed,frame,rolls,code,shown,pending,measured or 0,tries or 0,errorRolls or 0,predicted,near and nearTries or -1,bird and bird.index or fallback and candidate or 0,bird and press or fallback and origin or 0,fallback and goal or 0,planned or 0,planSteps or 0,stage,trainer))
 -- Colosseum initializes a complete temporary party before the name prompt.
 -- Filter only tracker output. ID automation above needs the raw trainer.
 local visible=party
 if visible and not xd then
  local scene=u32(map[1]-0x178)
  if scene==922 or scene==900 or scene==912 or scene==924 or scene==929 then
   visible,fieldTrainer=nil,nil
  elseif scene==0xffffffff then
   if trainer~=fieldTrainer then
    -- A state loaded directly at the second command lacks field history.
    if catchScripts[code] and cubeBattle(battleMode[code])~="" and cubeField(visible-8)~="" then fieldTrainer=trainer
    else visible=nil end
   end
  elseif scene>0 and scene<900 and (trainer~=0 or scene==128) and member(party)~="-" then
   fieldTrainer=trainer
  end
 end
 local hasTeam=false
 local owner=visible and visible-(xd and 0x2c or 8) or nil
 for i=0,5 do
  local row=visible and member(visible+i*stride,owner) or "-"
  if row~="-" then hasTeam=true end
  file:write(row.."\n")
 end
 if not hasTeam then owner=nil end
 local bag,stats=supplies(owner)
 local field=cubeField(owner)
 stats=stats..cubeCare(owner)..cubeLocation(owner,field~="")
 local enemy,roster=enemyRows(visible)
 file:write(enemy.."\n-1 -1"..bag.."\n"..stats..roster..field)
 file:close()
 if not active and PauseEmulation then
  local request=dir.."/read-pause"
  local flag=io.open(request,"r")
  if flag then
   flag:close()
   if os.remove(request) then PauseEmulation() end
  end
 end

end
