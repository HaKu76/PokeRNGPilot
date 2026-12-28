-- Loaded in the native mGBA scripting window. The launcher supplies pilotDir.
local dir = assert(pilotDir)
local function read(a) return emu:read32(a) % 4294967296 end
-- Address sets from Real96/PokeLua, Gen 3/mGBA. Check the ROM before reading RAM.
local code=read(0x080000ac)
local prefix=code&0xffffff
local jp,en=code>>24==74,code>>24==69
local rs=prefix==0x565841 or prefix==0x505841
local frlg=prefix==0x525042 or prefix==0x475042
if not rs and not frlg and prefix~=0x455042 then return end
local party,countAddress,enemy,rngAddress,block1,block2,roamer
if rs then
 party=jp and 0x3004290 or en and 0x3004360 or 0x3004370
 countAddress,enemy,rngAddress=party-16,party+0x260,party+0x4b8
 block1,block2,roamer=jp and 0x2025494 or 0x2025734,jp and 0x2024c04 or 0x2024ea4,0x3144
elseif frlg then
 party=jp and 0x20241e4 or 0x2024284
 countAddress,enemy=party-0x25b,party-600
 rngAddress=jp and (emu:read8(0x080000bc)==1 and 0x3004fa0 or 0x3005040) or en and 0x3005000 or 0x3004f50
 block1,block2,roamer=rngAddress+8,rngAddress+12,0x30d0
else
 party=jp and 0x02024190 or 0x020244ec
 countAddress,enemy=party-3,party+600
 rngAddress=jp and 0x03005ae0 or 0x03005d80
 block1,block2,roamer=rngAddress+12,rngAddress+16,0x31dc
end
-- Real96 PokeLua roamer positions and RSE Feebas Tiles Checker.
-- Ironmon Constants.GAME_STATS, in display order. Fishing counts encounters.
local counters={0,5,7,8,9,11,12,15,16,19,27,38}
local function repelSteps(save)
 local n=emu:read8(save+(rs and 0x1382 or frlg and 0x1040 or 0x13de))
 return n and n>0 and n<=250 and n or nil
end
local function gameStats(save,badges)
 local mask,sb=0,block2
 if not rs then
  sb=read(block2)
  if sb<0x02000000 or sb>0x0203f000 then return end
  mask=read(sb+(frlg and 0xf20 or 0xac))
 end
 local addr=save+(rs and 0x1540 or frlg and 0x1200 or 0x159c)
 local values,raw={"stats"},{}
 for index=0,rs and 49 or 51 do
  raw[index+1]=(read(addr+4*index)~mask)&0xffffffff
 end
 for i,index in ipairs(counters) do
  local value=raw[index+1]
  if value>0xffffff then return end
  values[i+1]=value
 end
 local report=table.concat(values," ")
 if badges then
  report="counts3 "..table.concat(raw," ").."\n"..report
  local minutes,seconds=emu:read8(sb+16),emu:read8(sb+17)
  local money=(read(save+(frlg and 0x290 or 0x490))~mask)&0xffffffff
  if minutes<60 and seconds<60 and money<=999999 then
   local function bits(n)
    local count=0
    while n~=0 do n=n&(n-1);count=count+1 end
    return count
   end
   -- SAV3 Small: Pokedex + 0x10 / 0x44, 386 national species.
   local function dex(offset)
    local count=bits(read(sb+offset+48)&3)
    for i=0,44,4 do count=count+bits(read(sb+offset+i)) end
    return count
   end
   local time=emu:read16(sb+14)*3600+minutes*60+seconds
   report=table.concat({"trainer3",time,money,bits(badges),dex(0x5c),dex(0x28),values[9]+values[10]}," ").."\n"..report
  end
 end
 return report,values[8],values[11]
end
-- SaveBlock1: RS keeps both BoxPokemon together, then mail and EXP.
local function daycare3(save)
 local base=save+(rs and 0x2f9c or frlg and 0x2f80 or 0x3030)
 local function slot(addr)
  local flags=emu:read8(addr+19)
  if flags&1~=0 then return nil end
  if flags&2==0 then return 0 end
  local pid=read(addr)
  local mask=pid~read(addr+4)
  local order=pid%24
  local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
  local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
  local sum,id,item,iv=0,0,0,0
  for i=0,11 do
   local word=(read(addr+32+i*4)~mask)&0xffffffff
   sum=sum+(word&65535)+(word>>16)
   if i==growth*3 then id,item=word&65535,word>>16 end
   if i==misc*3+1 then iv=word&0x3fffffff end
  end
  if sum&65535~=emu:read16(addr+28) or id<1 or id>411 or (id>251 and id<277) then return nil end
  return id,table.concat({id,pid,read(addr+4),item,iv}," "),iv
 end
 local a,pa,iva=slot(base)
 local b,pb,ivb=slot(base+(rs and 80 or 140))
 if not a or not b then return end
 local flags=save+(rs and 0x1220 or frlg and 0xee0 or 0x1270)
 local egg=frlg and 0x266 or 0x86
 return table.concat({"care",a>0 and 1 or 0,a>0 and read(base+(rs and 272 or 136)) or 0,
  b>0 and 1 or 0,b>0 and read(base+276) or 0,(emu:read8(flags+egg//8)>>(egg%8))&1,a,b}," "),
  pa and pb and ("parents "..pa.." "..pb) or nil,iva,ivb
end
local function trainerFlags(save)
 local first=save+(rs and 0x1220 or frlg and 0xee0 or 0x1270)+0x500//8
 local bytes={}
 for i=1,(rs and 87 or frlg and 96 or 108) do
  bytes[i]=string.format("%02X",emu:read8(first+i-1))
 end
 return "trainers "..table.concat(bytes)
end
local function overworld()
 local base=rs and block1 or read(block1)
 if base<0x02000000 or base>0x0203c000 then return end
 local addr=base+roamer
 local active=emu:read8(addr+0x13)==1
 local map=rs and (jp and 0x2038ffa or 0x2039302) or frlg and (jp and 0x203f322 or 0x203f3ae) or (jp and 0x203b952 or 0x203bc86)
 local fish,x,y=-1,-1,-1
 if not frlg then
  fish=emu:read16(base+(rs and 0x2dd6 or 0x2e6a))
  local loc=rs and (jp and 0x2029a84 or 0x2029d24) or (jp and 0x20324b4 or 0x2032814)
  if emu:read8(loc)==0x16 then
   local pos=rs and (jp and 0x30047e4 or en and 0x30048b4 or 0x30048c4) or (jp and 0x2037004 or 0x2037360)
   x,y=emu:read8(pos),emu:read8(pos+((rs or jp) and -2 or 2))
  end
 end
 return string.format("map %d %d %d %d %d %d %d %d",active and emu:read16(addr+8) or 0,
  emu:read16(map),emu:read16(base+4),emu:read8(addr+12),emu:read16(addr+10),fish,x,y),emu:read16(base+0x32),emu:read16(base),emu:read16(base+2),emu:read8(base+0x30)
end
local function seed() return read(rngAddress) end
local function tid() return rs and 0 or emu:read16(0x02020000) end
-- FR/LG also writes the title-screen seed to gTrainerId. Only publish
-- a naming result after the timer stops and the RNG is reseeded with it.
local function ids()
 local a=rs and block2 or read(block2)
 if a>=0x02000000 and a<0x0203fff2 then return emu:read16(a+10)+65536*emu:read16(a+12) end
 return 0
end
-- A new game can retain the Continue pair until the professor finishes.
local namedTid,namingTimer,namedPair
local function confirmName()
 namedTid,namedPair=tid(),ids()
end
local function watchNaming(searching)
 if rs then return end
 local running=(emu:read16(0x04000106)&0x80)~=0
 if running then namedTid=nil
 elseif namingTimer and not searching and seed()==tid() then confirmName()
 elseif namedTid~=nil and namedTid~=tid() then namedTid=nil end
 namingTimer=running
end
-- RS initializes trainer IDs before assigning the starting money and warping
-- to InsideOfTruck (group 25, map 41). See pret/pokeruby, NewGameInitData.
-- Read the current save blocks every time, including after a state restore.
local function rsInTruck()
 return rs and emu:read16(block1+4)==0x2919 and read(block1+0x490)==3000
end
local function trainerReady(pair)
 if pair~=0 then return true end
 if not rs then return false end
 if rsInTruck() then return true end
 -- A loaded double-zero save can be anywhere in Hoenn.
 return emu:read16(block1+0x32)~=0 and
  (emu:read16(block2+14)~=0 or emu:read16(block2+16)~=0 or emu:read8(block2+18)~=0)
end
local function distance(x,y)
 local n,p,m,b=0,1,0x41c64e6d,0x6073
 for _=1,32 do
  if x==y then break end
  if ((x~y)&p)~=0 then
   x=(x*m+b)&0xffffffff
   n=n+p
  end
  b=(b*(m+1))&0xffffffff
  m=(m*m)&0xffffffff
  p=p*2
 end
 return n
end
local initial=0
local firstRsFrame=true
-- Loading an mGBA state restores RAM but not Lua's timer edge or initial Seed.
-- Only infer an Emerald naming result at a discontinuity, never from the
-- FRLG title seed. The timer word and RNG must agree at the naming frame.
local lastNamingFrame
local function restoreNaming(searching)
 if rs or frlg then return end
 local frame=emu:currentFrame()
 local jumped=not lastNamingFrame or frame~=lastNamingFrame+1
 lastNamingFrame=frame
 if not jumped or searching then return end
 -- A post-intro state has a complete trainer pair. Restore only the RNG
 -- origin, never the temporary naming flag (which hides that pair).
 local current,pair=seed(),ids()
 local trainer=pair&65535
 local limit=math.min(frame*2+120,10000000)
 local fromZero=distance(0,current)
 if fromZero<=limit then
  initial=0
 elseif pair~=0 and trainer~=0 and distance(trainer,current)<=limit then
  initial=trainer
  namedTid,namedPair=nil,nil
  return
 end
 if namingTimer then return end
 local v=tid()
 if read(0x02020000)~=v then return end
 local gap=distance(v,seed())
 local intro=jp and emu:read8(0x080000bc)==0 and read(0x03002364)==0x080313b9
 if (intro and gap<=frame and gap<=10000000) or
    (v~=0 and frame>2 and gap<=1) then
  confirmName()
  initial=v
 elseif namedTid~=nil and gap>frame then
  namedTid,namedPair=nil,nil
 end
end
-- Emerald mGBA getRngInfo: latch only on a reseed, not every timer tick.
local function trackEmeraldSeed()
 local current=seed()
 local video=read(jp and 0x0203ad74 or 0x0203b0a8)
 local painting=emu:read16(jp and 0x03002384 or 0x030022e4)
 if (current==video and video==read(jp and 0x0203b9f8 or 0x0203bd2c)) or
    current==painting or current==emu:read16(0x02020000) then
  initial=current
 end
end
-- RS writes the RTC seed for one frame, often between two bridge reports.
local function trackSeed()
 if frlg then initial=tid()
 elseif rs then
  local v=seed()
  local timer=emu:read16(jp and 0x3001700 or 0x3001790)
  -- At high speed the scripting window can attach after the RTC write.
  -- During early boot the timer counts exactly one advance per tick.
  if firstRsFrame and timer>0 and timer<=120 then
   local candidate=v
   for _=1,timer do candidate=((candidate-0x6073)*0xeeb9eb65)&0xffffffff end
   if candidate<=65535 then initial=candidate end
  end
  firstRsFrame=false
  if v==timer or (timer==0 and v<=65535) then initial=v end
 else trackEmeraldSeed() end
end
local function advances()
 if not (rs or frlg) then return read(jp and 0x02024664 or 0x020249c0) end
 return distance(initial,seed())
end
local stage,n,trial,start,attempt,old,t,s,left,miss,clock=0,0,nil,nil,0,0,0,0,0,0,0
local infection,virusGoal,sidRun,autoProbe,staticOffset
-- One optional in-memory replay point per run. Never replace start: Stop
-- and final failure must still restore the original prompt.
local nearby,pickupTrial,heldTrial
local function rememberPrompt()
 if nearby or left<16 or left>256 then return end
 local state=emu:saveStateBuffer(0)
 nearby=state and {state=state,seed=seed()} or {}
end
local function replayPrompt(aim)
 if nearby and nearby.state and nearby.seed~=aim and distance(nearby.seed,aim)<=1000000 then
  if emu:loadStateBuffer(nearby.state,0) and seed()==nearby.seed then return true end
 end
 -- A corrected input can precede the snapshot. Allow a new point on the way.
 nearby=nil
 return emu:loadStateBuffer(start,0)
end
local seedBot
local function finish(r)
 nearby,pickupTrial,heldTrial=nil,nil,nil
 emu:setKeys(0)
 if r<0 and start and not emu:loadStateBuffer(start,0) then r=-3 end
 if r==2 then confirmName() elseif r==4 then namedTid,namedPair=nil,nil end
 autoProbe=nil
 stage,start,trial,infection,sidRun,seedBot=r,nil,nil,nil,nil,nil
 -- Pause on this frame callback, before another emulation loop can run.
 if (r==2 or r==4 or r==11 or r==18 or r==24 or r==29) and emu.pilotPause then
  emu:pilotPause()
  if pilotAlerts then
   local f=io.open(dir.."hit","w")
   if f then f:write(tostring(r)) f:close() end
  end
 end
end
-- The monitor observes one manual trigger. It never injects keys or restores state.
local origin,target,owner,press,rsOffset
local function nextSeed(v) return (v*0x41c64e6d+0x6073)%4294967296 end
local function personality(v)
 local a=nextSeed(v)
 return math.floor(a/65536)+math.floor(nextSeed(a)/65536)*65536
end
-- Gen III party substructures, in PID order (PokeLua).
local source,speciesId,method,key,slot,previousPid
local function encounter(anySpecies)
 if source==3 then
  local base=(rs and block1 or read(block1))
  if base<0x02000000 or base>0x0203ce00 then return end
  local addr=base+roamer
  if emu:read8(addr+0x13)~=1 or emu:read16(addr+8)~=speciesId then return end
  return read(addr+4),read(addr)&0x3fffffff
 end
 if source==1 and emu:read8(countAddress)~=slot+1 then return end
 local addr=source==1 and party+100*slot or enemy
 local pid=read(addr)
 if previousPid==pid then return end
 local order=pid%24
 local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
 local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local mask=pid ~ read(addr+4)
 local species=(read(addr+32+growth*12) ~ mask)&65535
 if not anySpecies and speciesId~=0 and species~=speciesId then return end
 return pid,(read(addr+36+misc*12) ~ mask)&0x3fffffff,species
end
local function expectedIV(v)
 local x=nextSeed(nextSeed(nextSeed(v)))
 local y=nextSeed(x)
 -- The saved roamer retains all IVs. RS/FRLG truncate only on encounter.
 if method==4 then y=nextSeed(y) end
 return ((x>>16)&32767) | (((y>>16)&32767)<<15)
end
local released,pressFrame
callbacks:add("keysRead",function()
 if stage~=13 then return end
 if (emu:getKeys()&key)==0 then released=true
 elseif released then
  -- Same boundary as the frame callback that injects an automated input.
  stage,n,pressFrame=14,0,emu:currentFrame()
 end
end)
local function measureStatic(base,pid,iv)
 local v=base
 for offset=0,1024 do
  if personality(v)==pid and expectedIV(v)==iv then
   local log=io.open(dir.."offsets.tsv","a")
   if log then
    log:write(string.format("%08X\t%d\t%d\t%d\t%d\t%d\t%d\t%08X\t%08X\t%d\n",
     read(0x080000ac),emu:read8(0x080000bc),speciesId,source,method,key,pressFrame,base,pid,offset))
    log:close()
   end
   return offset,log~=nil
  end
  v=nextSeed(v)
 end
end
local function observe()
 if stage==13 then origin=seed() return end
 n=n+1
 local pid,iv=encounter()
 if pid then
  local offset,logged=measureStatic(origin,pid,iv)
  if offset then stage,left=logged and 12 or -6,offset return end
 end
 if n>600 then stage=-5 end
end
-- Real96/PokeLua Gen 3, getDayCareInfo(). Do not follow uninitialized pointers.
local function daycare()
 local base=rs and block1 or read(block1)
 local a=rs and base+0x30b4 or frlg and read(jp and 0x20397e0 or 0x2039894)+0x2ce0
         or read(jp and 0x203b944 or 0x203bc78)+0x988
 if base<0x02000000 or base>0x0203ce00 or a<0x02000004 or a>0x0203fffc then return end
 local ready=emu:read8(base+(rs and 0x1230 or frlg and 0xf2c or 0x1280))&64~=0
 return ready,255-emu:read8(a-4),(rs or frlg) and emu:read16(a) or read(a)
end
local fieldKind,goalPid,goalIV,wildTrial
-- Walk between the daycare counter and the tile immediately below it.
-- Coordinates change before the step counter, so release on movement.
local eggWalk
local function beginEggWalk(trainer)
 local base=rs and block1 or read(block1)
 local ready,steps=daycare()
 if ready~=false or steps==1 or not trainerReady(trainer) or ids()~=trainer or not select(2,daycare3(base)) then stage=-4 return end
 start=emu:saveStateBuffer(0)
 if not start then stage=-3 return end
 eggWalk={base=base,map=emu:read16(base+4),x=emu:read16(base),y=emu:read16(base+2),down=true,trainer=trainer}
 stage,left,n=25,steps,0
end
local function walkDaycare()
 local w=eggWalk
 local ready,steps=daycare()
 local b=w.base
 emu:setKeys(0)
 if ready~=false or ids()~=w.trainer or (not rs and read(block1)~=b) or
    emu:read16(b+4)~=w.map or emu:read16(b)~=w.x then finish(-4) return end
 local y=emu:read16(b+2)
 if y~=w.y and y~=w.y+1 then finish(-4) return end
 if steps~=left then
  if steps~=((left-1)&255) or y~=w.y+(w.down and 1 or 0) then finish(-4) return end
  left,n,w.down=steps,0,not w.down
 end
 n=n+1
 local button=w.down and 128 or 64
 if left==1 then
  -- Face the free tile before timing the last step.
  if n==3 then emu:setKeys(button)
  elseif n>=28 then
   w.checkpoint=emu:saveStateBuffer(0)
   w.button=button
   left=button finish(w.checkpoint and 26 or -3)
  end
 elseif n>90 then finish(-4)
 elseif n>=3 and y==w.y+(w.down and 0 or 1) then emu:setKeys(button) end
end
local function eggMatches(pid)
 return pid==((rs or frlg) and goalPid&65535 or goalPid)
end
-- Emerald Start menu task and Pokédex CB2, verified against the six ROM layouts.
local dexRun
local function beginRedraws(count)
 if not count or count==0 then return end
 if rs or frlg or count<1 or count>255 then finish(-4) return end
 local lang=code>>24
 local menu=jp and 0x809f30d or en and 0x809fa35 or lang==68 and 0x809fa51 or 0x809fa49
 local dex=jp and 0x80baeb1 or en and 0x80bb775 or lang==68 and 0x80bb7a5 or 0x80bb79d
 dexRun={menu=menu,dex=dex,remaining=count,mode="start",ticks=0}
 stage,left=27,count
end
local function redrawStep()
 local d=dexRun
 emu:setKeys(0)
 d.ticks=d.ticks+1
 if d.ticks>300 or ids()~=owner then finish(-12) return end
 local cb=read(jp and 0x3002364 or 0x30022c4)
 local cursor=jp and 0x20372ae or 0x203760e
 local menu=false
 for i=0,15 do
  local task=(jp and 0x3005b60 or 0x3005e00)+40*i
  if emu:read8(task+4)==1 and read(task)==d.menu then menu=true break end
 end
 if d.mode=="start" then
  if not menu then emu:setKeys(8) end
  d.mode,d.ticks="menu",0
 elseif d.mode=="menu" and menu and d.ticks>=32 then
  local i=emu:read8(cursor)
  if i>=emu:read8(cursor+1) or emu:read8(cursor+2+i)~=0 then finish(-13) return end
  d.seed,d.timer=seed(),read(jp and 0x3002384 or 0x30022e4)
  emu:setKeys(1)
  d.mode,d.ticks="dex",0
 elseif d.mode=="dex" and cb==d.dex and d.ticks>=82 then
  emu:setKeys(2)
  d.mode,d.ticks="return",0
 elseif d.mode=="return" and menu and d.ticks>=82 then
  local elapsed=(read(jp and 0x3002384 or 0x30022e4)-d.timer)&0xffffffff
  if distance(d.seed,seed())~=elapsed+3 then finish(-12) return end
  d.remaining=d.remaining-1
  left=d.remaining
  d.ticks=0
  if left>0 then d.mode="menu"
  else emu:setKeys(2) d.mode="close" end
 elseif d.mode=="close" and not menu and d.ticks>=16 then
  left=distance(seed(),press)
  if left>1000000 then finish(-4) return end
  stage,n=8,0
 end
end
-- A private state, separate from numbered slots and the battery save.
function PilotEggState(restore,buffer)
 local path=pilotEggPath or (dir.."egg-before.state")
 if restore then
  local f=io.open(path,"rb")
  if not f then return false end
  local data=f:read("*a")
  f:close()
  return data and #data>0 and emu:loadStateBuffer(data,0)
 end
 local f=io.open(path..".tmp","wb")
 if not f then return false end
 local ok=f:write(buffer)
 if not f:close() or not ok then return false end
 local old=path..".prev"
 os.remove(old)
 local moved=os.rename(path,old)
 if os.rename(path..".tmp",path) then return true end
 if moved then os.rename(old,path) end
 return false
end
local function fieldStart(kind,goal,pid,iv,trainer,offset,button,specie,redraws)
 fieldKind,goalPid,goalIV=kind,pid,iv
 heldTrial=nil
 wildTrial=kind==18 and {base=offset,value=offset,index=0} or nil
 local ready,steps,held=daycare()
 slot=emu:read8(countAddress)
 if kind==19 then
  if slot>=6 then stage=-16 return end
  if not ready or not eggMatches(held) then stage=-17 return end
 end
 if not offset or offset<0 or offset>10000 or not button or not specie or specie<1 or specie>411 or
    not trainerReady(trainer) or ids()~=trainer or slot>6 or
    (kind==20 and (ready~=false or steps~=1 or button==1)) then stage=-4 return end
 origin,target,owner,n=seed(),goal,trainer,0
 source,key,speciesId=kind==18 and 2 or 1,button,specie
 previousPid=kind==18 and read(enemy) or nil
 -- RS/FRLG final step. Only keep a delay after matching the held low PID.
 if kind==20 and (rs or frlg) and offset==0 then
  heldTrial={17,19}
  offset=18
 end
 press=goal
 for i=1,offset do press=((press-0x6073)*0xeeb9eb65)&0xffffffff end
 left=distance(origin,press)
 if kind==19 then
  local gap=distance(origin,goal)
  if gap>0x7fffffff or gap<2 then stage=-14 return end
  if gap>1000000 then stage=-18 return end
  local _,_,a,b=daycare3(rs and block1 or read(block1))
  if not a or not b then stage=-17 return end
  pickupTrial={parents={a,b},probe=offset==0 or left<2 or left>1000000,value=offset,seen={},index=0}
  attempt=pickupTrial.probe and -1 or 0
  if pickupTrial.probe then left=gap end
 elseif kind==18 and left>distance(origin,goal) or kind~=18 and left>1000000 then stage=-4 return end
 start=emu:saveStateBuffer(0)
 if not start then finish(-3) return end
 stage=8
 if kind==19 and not PilotEggState(false,start) then finish(-22) return end
 if start and kind==20 then beginRedraws(redraws) end
end
-- Battle layout from Ironmon and PokeLua. The Japanese RS and Emerald
-- addresses use the language-specific displacement of gBattleMons.
local mons=rs and (jp and 0x20247e0 or 0x2024a80) or party-(frlg and 0x6a0 or 0x468)
local outcome=mons+((rs or frlg) and 0x2a6 or 0x2b6)
local flagsAddr=mons-(rs and 0x1088 or 0x1098)
local selection=rs and (jp and 0x203825c or 0x203855e) or frlg and (jp and 0x203aca8 or 0x203ad30) or (jp and 0x203cb48 or 0x203ce7c)
local turns=rs and party-0x6d or frlg and (jp and 0x3004f43 or en and 0x3004fa3 or 0x3004ef3) or rngAddress-0x5d
local function virusMask()
 local count=emu:read8(countAddress)
 local active,infected=0,0
 if count>6 then return 0,0 end
 for i=0,count-1 do
  local a=party+100*i
  local pid=read(a)
  local order=pid%24
  local off=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
  local mask=pid ~ read(a+4)
  local base=a+32+off*12
  if (read(base+4)~mask)&0x40000000==0 then
   active=active|(1<<i)
   if (read(base)~mask)&255~=0 then infected=infected|(1<<i) end
  end
 end
 return active,infected
end
-- A frame may interrupt GetMonData while the party data is decrypted.
-- Validate all four substructures before using the status byte.
local function checkedVirus(i)
 local count=emu:read8(countAddress)
 if i<0 or i>=count or count>6 then return end
 local a=party+100*i
 local pid,ot=read(a),read(a+4)
 local mask,sum=pid~ot,0
 for j=32,76,4 do
  local v=read(a+j)~mask
  sum=sum+(v&65535)+(v>>16)
 end
 if (sum&65535)~=emu:read16(a+28) then return end
 local order=pid%24
 local off=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local base=a+32+12*off
 if ((read(base+4)~mask)&0x40000000)~=0 then return end
 return (read(base)~mask)&255,pid,ot
end
local function battleValid()
 return emu:read8(mons-24)==2 and emu:read8(outcome)==0 and read(flagsAddr)&0xb==0
end
local function battleText()
 if not battleValid() then return "battle -" end
 local active,infected=virusMask()
 local foe=mons+88
 local factor=0
 if read(flagsAddr)&128~=0 then
  local ptr=rs and 0x2016089 or read(mons+(frlg and 0x404 or 0x418))+0x7c
  if ptr>=0x2000000 and ptr<0x2040000 then factor=emu:read8(ptr) end
  if factor==0 then return "battle -" end
 end
 local underwater=not frlg and emu:read8(rs and (jp and 0x30041d0 or en and 0x300428c or 0x300429c) or (jp and 0x2036fcf or 0x203732f))==5
 local base=rs and block2 or read(block2)
 local owned={}
 if base<0x02000000 or base>=0x0203ff00 then return "battle -" end
 for i=0,48 do owned[#owned+1]=string.format("%02X",emu:read8(base+0x28+i)) end
 return "battle "..table.concat({read(enemy),emu:read16(foe),emu:read16(foe+40),emu:read16(foe+44),
  emu:read8(foe+42),read(foe+76)&255,emu:read8(foe+33),emu:read8(foe+34),emu:read8(turns),
  emu:read16(selection),underwater and 1 or 0,factor,active,infected,table.concat(owned)}," ")
end
local battleSlot,battleHp,battleStatus,prevRoll,sampleDelay,capture
-- BtlController_EmitBallThrowAnim writes [13, shakes] before any catch
-- dialogue. Verified against the literal loaded by the throw command
-- emitter, including Japanese builds where the relative layout differs.
local throwBuffer=rs and (jp and 0x03003fb0 or en and 0x03004040 or 0x03004050)
 or frlg and (jp and 0x020227e4 or 0x02022874)
 or (jp and 0x020229c4 or 0x02022d10)
local function throwCommand()
 return throwBuffer and emu:read16(throwBuffer) or -1
end
local shakeFlag=rs and 0x02017810 or frlg and 0x020054c4 or 0x0200558c
local function virusLog(event)
 if not pilotDebug or not infection then return end
 local f=io.open(dir.."pokerus.tsv","a")
 if not f then return end
 if f:seek("end")==0 then
  f:write("job\tevent\tframe\tseed\tpress\ttarget\tadvances\toffset\tslot\tpid\toutcome\n")
 end
 f:write(string.format("%d\t%s\t%d\t%08X\t%08X\t%08X\t%d\t%d\t%d\t%08X\t%d\n",
  attempt,event,emu:currentFrame(),seed(),press,infection.goal,distance(press,seed()),
  infection.offset,battleSlot+1,infection.pid,emu:read8(outcome)))
 f:close()
end
local function beforeRoll(goal,offset)
 for i=1,offset do goal=((goal-0x6073)*0xeeb9eb65)&0xffffffff end
 return goal
end
-- PokéFinder's FRLGE advance is the state just before Random() supplies
-- the upper half of the trainer ID. Measure in RNG calls, not video frames.
local function advanceSeed(v,steps)
 local mul,add=0x41c64e6d,0x6073
 while steps>0 do
  if steps&1~=0 then v=(v*mul+add)&0xffffffff end
  add=((mul+1)*add)&0xffffffff
  mul=(mul*mul)&0xffffffff
  steps=steps>>1
 end
 return v
end
local function startingMoney()
 local a=read(block1)
 return a>=0x02000000 and a<0x0203fb70 and read(a+(frlg and 0x290 or 0x490))==3000
end
local function pressSid()
 emu:setKeys(1)
 stage,n=6,0
end
local function beginSid(frame,delay)
 local remaining=frame-distance(t,seed())
 local prior=ids()
 if t~=tid() or (prior~=0 and (namedTid~=t or prior~=namedPair)) then finish(-8) return end
 if delay<0 or delay>10000 or remaining<delay or remaining-delay>1000000 then finish(-9) return end
 local goal=advanceSeed(seed(),remaining)
 if nextSeed(goal)>>16~=s then finish(-10) return end
 sidRun={goal=goal,frame=frame,delay=delay,retries=0,prior=prior,money=startingMoney()}
 -- Probe at the current prompt when unknown. Never wait for the target twice.
 press=delay==0 and seed() or beforeRoll(goal,delay)
 stage,n,left=3,0,distance(seed(),press)
end
local function checkSid()
 local r=sidRun
 local pair=ids()
 local generated=(pair~=0 and pair~=r.prior) or (not r.money and startingMoney() and pair&65535==t)
 if not generated and n<600 then return end
 local actual=pair>>16
 local elapsed=distance(press,seed())
 local measured
 if generated and pair&65535==t then
  local v=press
  -- The first frame showing the IDs bounds the possible roll. Reject
  -- ambiguous matches instead of saving a guessed offset.
  for i=0,math.min(10000,elapsed-1) do
   v=nextSeed(v)
   if v>>16==actual then
    if measured then measured=nil break end
    measured=i
   end
  end
 end
 local hit=measured and actual==s and advanceSeed(press,measured)==r.goal
 if pilotDebug then
  local f=io.open(dir.."sid.tsv","a+")
  if f then
   if f:seek("end")==0 then f:write("TID	TargetSID	Advance	Retry	PressSeed	Offset	ReadTID	ReadSID	Elapsed	Measured	Hit\n") end
   f:write(string.format("%05d\t%05d\t%d\t%d\t%08X\t%d\t%d\t%d\t%d\t%d\t%d\n",
    t,s,r.frame,r.retries,press,r.delay,generated and pair&65535 or -1,generated and actual or -1,elapsed,measured or -1,hit and 1 or 0))
   f:close()
  end
 end
 if not generated then finish(-7) return end
 if pair&65535~=t then finish(-8) return end
 if not measured then finish(-10) return end
 -- Field 7 is the attempt counter for TID. For SID use the high word
 -- for replays and the low word for offset + 1 (zero means unmeasured).
 attempt=(r.retries<<16)|(measured+1)
 if hit then finish(4) return end
 if r.retries>=3 then finish(-11) return end
 press=beforeRoll(r.goal,measured)
 if not replayPrompt(press) then finish(-3) return end
 left=distance(seed(),press)
 if left>1000000 then finish(-9) return end
 r.delay,r.retries=measured,r.retries+1
 attempt=(r.retries<<16)|(measured+1)
 if left==0 then pressSid() else stage,n=3,0 end
end
local function battleStart(kind,goal,pid,hp,trainer,offset,param,status,job,alternate)
 capture=nil
 virusGoal=kind==22 and goal or nil
 attempt=job or 0
 infection=nil
 if not battleValid() or not trainerReady(trainer) or ids()~=trainer or read(enemy)~=pid or not status or not offset or
    offset<0 or offset>10000 or emu:read16(mons+128)~=hp or read(mons+164)&255~=status then stage=-4 return end
 if kind==22 then
  local active,infected=virusMask()
  if frlg or hp~=0 or param>5 or param<0 or (active&~infected)&(1<<param)==0 then stage=-4 return end
  local value,personality,ot=checkedVirus(param)
  local roll=nextSeed(goal)>>16
  if value~=0 or (roll~=0x4000 and roll~=0x8000 and roll~=0xc000) then stage=-4 return end
  infection={goal=goal,pid=personality,ot=ot,offset=offset,probe=offset==0,
   candidates={},seen={},alternate=alternate,scanning=true}
 elseif hp==0 or param<1 or param>12 or (param~=5 and emu:read16(selection)~=param) then stage=-4 return end
 fieldKind,battleSlot,goalPid,battleHp,battleStatus=kind,param,pid,hp,status
 if kind==21 then capture={goal=goal,offset=offset,used={[offset]=true},tries=0,
  first=seed(),threshold=alternate,targets=1} end
 sampleDelay,left,prevRoll=nil,0,nil
 owner,press,n,key=trainer,goal,0,1
 press=beforeRoll(goal,offset)
 left=distance(seed(),press)
 if kind==21 and offset==0 and left<=1000000 then
  -- Throw immediately to measure. Preserve a successful probe.
  capture.probe=true
 end
 if left>1000000 then stage=-4 return end
 start=emu:saveStateBuffer(0)
 stage=start and 8 or -3
end
-- ReturnFromBattleToOverworld calls RandomlyGivePartyPokerus and then
-- PartySpreadPokerus (pret/pokeemerald). A burst is a candidate, not proof.
-- Probe once near the target, then replay the same prompt at candidate offsets.
local function recordBurst(v,now)
 local delta=distance(v.previous,now)
 local first=distance(press,v.previous)
 v.previous=now
 -- Two ordinary VBlank advances per battle frame in Emerald. The
 -- infection and spread calls add two more before returning to the map.
 if not v.scanning or delta<3 or delta>32 or first>10000 then return end
 local last=math.min(first+delta-2,10000)
 virusLog("candidate "..first.."-"..last)
 for i=first,last do
  if i>0 and i<=v.lead and not v.seen[i] and i~=v.offset then
   v.seen[i]=true
   table.insert(v.candidates,{delay=i,rank=math.abs(delta-4)})
  end
 end
end
local function retryVirus(v)
 if v.scanning then
  table.sort(v.candidates,function(a,b)
   if a.rank~=b.rank then return a.rank<b.rank end
   return a.delay<b.delay
  end)
  v.scanning,v.probe=false,false
  v.best=v.candidates[1] and v.candidates[1].delay or 0
 end
 v.index=(v.index or 0)+1
 local entry=v.candidates[v.index]
 if not entry or v.index>12 then
  -- Some frames advance twice, so a particular seed can be unreachable.
  -- Only move to an opposite-parity roll for the same recipient.
  if v.alternate and v.best>0 then
   local remaining=distance(v.base,v.alternate)
   if remaining>v.best and remaining<=1000000 then
    v.goal,v.alternate,v.index=v.alternate,nil,1
    entry=v.candidates[1]
    v.rebase=true
   else entry=nil end
  else entry=nil end
 end
 if not entry then
  left=v.best
  virusLog("unverified")
  finish(v.best==0 and -9 or -1)
  return
 end
 if not emu:loadStateBuffer(v.checkpoint,0) then finish(-3) return end
 virusGoal=v.goal
 v.offset=entry.delay
 press=beforeRoll(v.goal,v.offset)
 left,n,stage=distance(seed(),press),0,8
 virusLog("retry")
end
local function virusStep()
 local v=infection
 local now=seed()
 if emu:read8(outcome)==1 then
  v.won=v.won or n
  recordBurst(v,now)
  local value,pid,ot=checkedVirus(battleSlot)
  if value and pid==v.pid and ot==v.ot and value>=16 and (value&15)>=1 and (value&15)<=4 then
   v.stable=(value==v.value and v.stable or 0)+1
   v.value=value
   if v.stable>=8 then
    left=v.probe and 0 or v.offset
    virusLog(v.probe and "infected-during-probe" or "infected")
    finish(11)
    return
   end
  else v.stable=0 end
  if n-v.won>=90 and v.stable==0 then
   retryVirus(v)
   return
  end
 else v.previous=now end
 if n>600 then virusLog("timeout") finish(-8) end
end
local function captureLog(event)
 if not pilotDebug or not capture then return end
 local f=io.open(dir.."capture.tsv","a+")
 if f then
  if f:seek("end")==0 then f:write("Event\tGoal\tPress\tBall\tRetry\tOffset\tObserved\tFrame\tElapsed\tCommand\tShakes\tOutcome\tJob\n") end
  f:write(string.format("%s\t%08X\t%08X\t%d\t%d\t%d\t%d\t%d\t%d\t%d\t%d\t%d\t%d\n",event,capture.goal,press,battleSlot,capture.tries,capture.offset,sampleDelay or -1,
   emu:currentFrame(),distance(press,seed()),throwCommand(),capture.shakes or -1,emu:read8(outcome),attempt))
  f:close()
 end
end
local function retryCapture(reason)
 local c=capture
 captureLog(reason)
 c.probe=false
 c.measured=sampleDelay or c.measured
 if not c.measured then left=0 finish(-9) return end
 -- The VBA guides recommend both neighboring timings. A frame may
 -- skip the target entirely, so also try later four-shake windows.
 while c.tries<20 do
  for _,delta in ipairs({0,-1,1,-2,2}) do
   local value=c.measured+delta
   if value>0 and value<=10000 and not c.used[value] then
    c.used[value]=true
    press=beforeRoll(c.goal,value)
    if not replayPrompt(press) then finish(-3) return end
    left=distance(seed(),press)
    if left>0 and left<=1000000 then
     c.offset,c.tries,c.shakes=value,c.tries+1,nil
     sampleDelay,prevRoll,n,stage=nil,nil,0,8
     captureLog("retry")
     return
    end
   end
  end
  if c.targets>=4 or not c.threshold or c.threshold<1 or c.threshold>65536 then break end
  local found=false
  local candidate=advanceSeed(c.goal,7)
  for i=distance(c.first,c.goal)+8,1000000 do
   candidate=nextSeed(candidate)
   local r=nextSeed(candidate)
   if r>>16<c.threshold then
    local hits=1
    for k=2,4 do
     r=nextSeed(r)
     if r>>16>=c.threshold then break end
     hits=hits+1
    end
    if hits==4 then
     c.goal,c.used,c.targets=candidate,{},c.targets+1
     found=true
     break
    end
   end
  end
  if not found then break end
 end
 left=c.measured
 finish(-1)
end
local function wildLog(event)
 if not pilotDebug or not wildTrial then return end
 local f=io.open(dir.."wild.tsv","a+")
 if not f then return end
 if f:seek("end")==0 then f:write("Event\tFrame\tSeed\tGoal\tPress\tOffset\tKey\tExpectedPID\tEnemyPID\tExpectedSpecies\tEnemySpecies\tExpectedIV\tEnemyIV\tMethod\tRod\tTile\n") end
 local pid,iv,actual=encounter(true)
 f:write(string.format("%s\t%d\t%08X\t%08X\t%08X\t%d\t%d\t%08X\t%08X\t%d\t%d\t%08X\t%08X\t%d\t%d\t%d\n",event,emu:currentFrame(),seed(),target,press,wildTrial.value,key,goalPid,read(enemy),speciesId,actual or 0,goalIV,iv or 0,wildTrial.method or -1,wildTrial.terrain or -1,wildTrial.tile or 0))
 f:close()
end
local function observeWild(pid,iv,species)
 if not pid or not species or species<1 or species>411 then return end
 local w=wildTrial
 local lead=read(party)
 local order=lead%24
 local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
 local leadId=(read(party+32+growth*12) ~ lead ~ read(party+4))&65535
 w.observed=(w.observed or "")..string.format("wild-observed %u %u %u %u %u %u %u\n",press,pid,iv,species,lead,leadId,w.value)
end
local function keepWild()
 local w=wildTrial
 if w.saved then
  if not emu:loadStateBuffer(w.saved,0) then start=nil finish(-3) return end
  w.result=w.savedResult
  w.saved=nil
  wildLog("shiny-restored")
  finish(18)
 else finish(-1) end
end
local function retryWild()
 local w=wildTrial
 wildLog("miss")
 while w.index<4 do
  w.index=w.index+1
  local v=w.base+({1,-1,2,-2})[w.index]
  if v>=0 and v<=10000 then
   local nextPress=beforeRoll(target,v)
   local remaining=distance(origin,nextPress)
   if remaining>0 and remaining<=distance(origin,target) then
    if not replayPrompt(nextPress) then
     if w.saved then keepWild() else start=nil finish(-3) end
     return
    end
    emu:setKeys(0)
    w.value,press,left,n,stage=v,nextPress,distance(seed(),nextPress),0,8
    wildLog("retry")
    return
   end
  end
 end
 wildLog("restore")
 keepWild()
end
local function battleStep()
 if fieldKind==21 then
  -- The VBA capture guide counts to the first shake value. Our offset
  -- counts to the seed immediately BEFORE that first call.
  local now=seed()
  local cmd=throwCommand()
  local thrown=cmd>=0 and (cmd&255)==13 and cmd~=capture.previous and (cmd>>8)<=4
  capture.previous=cmd
  if thrown then capture.shakes=cmd>>8 end
  if prevRoll and not sampleDelay and n<=200 and (thrown or emu:read8(shakeFlag)==0x40) then
   local delta=distance(prevRoll,now)
   local elapsed=distance(press,now)
   if delta>=2 and delta<=6 and elapsed>(battleSlot==5 and 40 or 120) and elapsed<10000 then
    sampleDelay=elapsed+2-delta
    left=sampleDelay
    captureLog("measured")
   end
  end
  prevRoll=now
  if emu:read8(outcome)==7 or capture.shakes==4 then
   captureLog("caught-keep")
   left=sampleDelay or capture.offset or 0
   finish(11)
  elseif thrown and capture.shakes<4 and n<=200 and sampleDelay then
   retryCapture("breakout-restore")
  elseif emu:read8(outcome)~=0 or n>=300 then
   -- Never roll back an unconfirmed result. The game can wait indefinitely
   -- for text input before setting B_OUTCOME_CAUGHT.
   captureLog("unknown-keep")
   finish(17)
  end
 else
  virusStep()
 end
end
-- PF EggGenerator3 pickup calls, in party IV order (Speed fourth).
-- Infer Delay only from a unique matching roll between input and party write.
local function pickupDelay(v,pid,iv)
 local other=rs or frlg
 local span=distance(press,seed())
 if span>10000 or (other and (pid&65535)~=(goalPid&65535) or not other and pid~=goalPid) then return end
 local r,x={},press
 for i=1,span do x=nextSeed(x) r[i]=x>>16 end
 local found,kind
 for d=0,span-9 do
  if not other or r[d+1]==pid>>16 then
   for m=0,other and 3 or 2 do
    local first=d+1+(other and ((m==0 or m==2) and 2 or 1) or 0)
    local second=first+(m==1 and 2 or 1)
    local stat=second+(m>=2 and 3 or 2)
    if stat+5<=span then
     local value=(r[first]&32767)|((r[second]&32767)<<15)
     local available={0,1,2,3,4,5}
     for j=0,2 do
      local index=available[1+r[stat+j]%(6-j)]
      local shift=index*5
      local mask=31<<shift
      value=(value&~mask)|(v.parents[1+r[stat+j+3]%2]&mask)
      -- Emerald drops HP then Defense. RS/FRLG remove by stat value.
      local remove=other and index or j
      for k=remove+1,5-j do available[k]=available[k+1] end
     end
     if value==iv then
      if found and found~=d then return end
      kind=found and -1 or m
      found=d
     end
    end
   end
  end
 end
 return found,kind
end
local function retryPickup()
 local v=pickupTrial
 local gap=distance(origin,target)
 while v.index<=32 do
  local i=v.index
  v.index=i+1
  local value=v.base+(i%2==0 and i//2 or -((i+1)//2))
  if value>=0 and value<=10000 and value<gap and not v.seen[value] then
   v.seen[value]=true
   press=advanceSeed(origin,gap-value)
   if not replayPrompt(press) then finish(-3) return end
   v.value,v.probe=value,false
   n,left,stage,attempt=0,distance(seed(),press),8,v.measured and (v.measured+1)*10+v.method+1 or 0
   return
  end
 end
 left=-1
 finish(v.base>=gap and -14 or -15)
end
local function retryHeld()
 if not heldTrial or #heldTrial==0 then finish(-1) return end
 press=advanceSeed(target,0x100000000-table.remove(heldTrial,1))
 if not replayPrompt(press) then finish(-3) return end
 left=distance(seed(),press)
 n,stage=0,8
end
local function staticStep()
 n=n+1
 emu:setKeys(0)
 if stage==8 then
  if pickupTrial and pickupTrial.probe then press=seed() end
  if autoProbe or fieldKind==21 and capture.probe or wildTrial and wildTrial.probe then press=seed() end
  local previous=left
  left=distance(seed(),press)
  if heldTrial and fieldKind==20 then
   if left>1000000 then retryHeld() return end
   rememberPrompt()
  end
  if pickupTrial and not pickupTrial.probe then
   if left>1000000 then
    pickupTrial.base=pickupTrial.base or pickupTrial.value
    pickupTrial.seen[pickupTrial.value]=true
    retryPickup() return
   end
   rememberPrompt()
  end
  -- A skipped input wraps the remaining distance upward. No timeout
  -- based on elapsed frames: a valid long wait can cross the old cap.
  if left>previous and (not fieldKind or fieldKind==18) then
   if wildTrial then retryWild() else finish(-1) end
   return
  end
  if (wildTrial and not wildTrial.probe) or (fieldKind==21 and not capture.probe) then
   rememberPrompt()
  end
  if fieldKind==21 and left>1000000 then
   if capture.offset>0 then
    capture.measured=capture.measured or capture.offset
    retryCapture("skipped-before-press")
   else finish(-4) end
   return
  end
  if fieldKind==22 then
   local v=infection
   if left>1000000 then
    if not v.checkpoint then finish(-4)
    elseif not v.scanning then retryVirus(v)
    elseif not emu:loadStateBuffer(v.checkpoint,0) then finish(-3)
    else
     v.offset,v.probe,v.checkpoint=0,true,nil
     press,n,left=v.goal,0,v.lead
    end
    return
   end
   if (not v.checkpoint or v.rebase) and left<=512 then
    v.lead,v.base,v.rebase=distance(seed(),v.goal),seed(),false
    v.checkpoint=emu:saveStateBuffer(0)
    if not v.checkpoint then finish(-3) return end
    if v.probe then press,left=seed(),0 end
   end
  end
  if left==0 then
   if (fieldKind==21 or fieldKind==22) and (ids()~=owner or not battleValid() or read(enemy)~=goalPid or
      emu:read16(mons+128)~=battleHp or read(mons+164)&255~=battleStatus or
      (fieldKind==21 and battleSlot~=5 and emu:read16(selection)~=battleSlot)) then finish(-1) return end
   if wildTrial then
    if ids()~=owner or emu:read8(countAddress)~=slot then finish(-4) return end
    wildLog("press")
   end
   if fieldKind==21 then capture.previous=throwCommand() prevRoll=seed() captureLog(capture.probe and "probe" or "press") end
   if fieldKind==22 then
    local v=infection
    local value,pid,ot=checkedVirus(battleSlot)
    if value~=0 or pid~=v.pid or ot~=v.ot then finish(-4) return end
    v.previous,v.won,v.stable,v.value=press,nil,0,nil
    left=v.offset
    virusLog(v.probe and "probe" or "press")
   end
   if pickupTrial then
    local ready,_,pid=daycare()
    if not ready or not eggMatches(pid) or ids()~=owner or emu:read8(countAddress)~=slot then finish(-17) return end
   end
   if not fieldKind then pressFrame=emu:currentFrame() end
   emu:setKeys(key) stage,n=fieldKind==21 and 16 or 10,0
  elseif fieldKind and fieldKind~=18 and (left>1000000 or n>1001000) then finish(-1) end
 else
  if fieldKind==21 or fieldKind==22 then battleStep() return end
  if fieldKind==20 then
   local ready,steps,pid=daycare()
   if ready then
    if not eggMatches(pid) then retryHeld() return end
    left=distance(press,target)
    finish(11)
   elseif n>120 then retryHeld() end
   return
  end
  local pid,iv,actualSpecies=encounter(wildTrial~=nil)
  if pickupTrial then
   local v=pickupTrial
   if pid and emu:read8(party+slot*100+19)&7==6 then
    local measured,kind=pickupDelay(v,pid,iv)
    if pilotDebug then
     local log=io.open(dir.."pickup.tsv","a")
     if log then
      log:write(string.format("%08X\t%08X\t%08X\t%08X\t%08X\t%d\t%d\n",target,press,seed(),pid,iv,measured or -1,kind or -1))
      log:close()
     end
    end
    local eligible=kind and kind>=0 and measured==v.value and v.accepted and v.accepted[kind]==iv
    if pid==goalPid and (iv==goalIV or eligible) and not v.probe and attempt>=0 then
     attempt,left=(kind or -1)+1,measured or v.value
     finish(11)
    else
     if attempt>=0 then v.seen[v.value]=true end
     if measured then
      if not v.measured or measured~=v.measured then v.index=0 end
      v.base,v.measured,v.method=measured,measured,kind
      if attempt>=0 and measured==v.value then
       -- The PF roll itself was reached. Moving A to a different roll
       -- cannot repair a different inheritance call sequence.
       attempt,left=measured*10+kind+1,iv
       finish(-21)
       return
      end
     end
     if not v.base then
      -- Ambiguous sample: change the probe time without changing the target.
      v.samples=(v.samples or 0)+1
      if v.samples>5 then finish(-20) return end
      if not emu:loadStateBuffer(start,0) then finish(-3) return end
      v.probe=false
      v.value=distance(origin,target)-v.samples*3
      if v.value<=0 then finish(-14) return end
      press=advanceSeed(origin,v.samples*3)
      n,left,stage,attempt=0,v.samples*3,8,-1
     else retryPickup() end
    end
   elseif n>600 then finish(-19) end
   return
  end
  if wildTrial and wildTrial.probe then
   if pid and actualSpecies>0 and actualSpecies<=411 and battleValid() then
    local xor=pid~read(enemy+4)
    if ((xor~(xor>>16))&65535)<8 then observeWild(pid,iv,actualSpecies) wildLog("shiny-keep") finish(18) return end
    if n>60 and wildTrial.last==pid and wildTrial.iv==iv then
     wildTrial.sample=string.format("wild-sample %u %u %u %d",press,pid,iv,actualSpecies)
     observeWild(pid,iv,actualSpecies)
     wildLog("sample")
     finish(-10)
    else wildTrial.last,wildTrial.iv=pid,iv end
   elseif n>600 then finish(-1) end
   return
  end
  if wildTrial then
   if pid==goalPid and iv==goalIV and actualSpecies==speciesId then
    left=wildTrial.value
    observeWild(pid,iv,actualSpecies)
    wildLog("hit")
    finish(11)
   elseif n>600 then
    local actual=read(enemy)
    if battleValid() then observeWild(pid,iv,actualSpecies) end
    local xor=actual~read(enemy+4)
    if actual~=previousPid and battleValid() and ((xor~(xor>>16))&65535)<8 then
     local w=wildTrial
     w.result=string.format("wild-result %d %u %u %d",actualSpecies or 0,actual,iv or 0,w.value)
     if w.saved and w.index>=4 then keepWild() return end
     if w.retryShiny and w.index<4 and pid and actualSpecies>0 and actualSpecies<=411 then
      if not w.saved then
       w.saved=emu:saveStateBuffer(0)
       w.savedResult=w.result
      end
      if w.saved then wildLog("shiny-backup") retryWild() return end
     end
     wildLog("shiny-keep")
     finish(18)
    else retryWild() end
   end
  elseif pid and fieldKind then
   if pid==goalPid and iv==goalIV then finish(11)
   elseif n>600 then finish(-1) end
  elseif autoProbe then
   local delay
   if pid then delay=measureStatic(press,pid,iv) end
   if delay then
    autoProbe=nil
    if not emu:loadStateBuffer(start,0) then finish(-3) return end
    if ids()~=owner or seed()~=origin or distance(origin,target)<=delay then finish(-4) return end
    staticOffset,press=delay,target
    for _=1,delay do press=((press-0x6073)*0xeeb9eb65)&0xffffffff end
    n,left,stage=0,distance(origin,press),8
   elseif n>600 then finish(-5) end
  elseif pid then
   if not fieldKind then
    left=staticOffset
    if pilotDebug then
     local log=io.open(dir.."static-run.tsv","a")
     if log then
      log:write(string.format("%08X\t%d\t%d\t%08X\t%08X\t%d\t%d\t%08X\t%d\t%08X\t%08X\n",
       code,emu:read8(0x080000bc),speciesId,initial,target,distance(initial,target),pressFrame,press,staticOffset,pid,iv))
      log:close()
     end
    end
   end
   finish(pid==personality(target) and iv==expectedIV(target) and 11 or -1)
  elseif n>600 then finish(-1) end
 end
end
local function begin()
 trial=emu:saveStateBuffer(0)
 if not trial then finish(-1) return end
 old=seed()
 emu:setKeys(1)
 n,attempt=0,attempt+1
end
-- Read only the displayed party or enemy slot, at the existing UI reporting rate.
local function pokemon(addr)
 local pid=read(addr)
 local order=pid%24
 local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
 local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local mask=pid ~ read(addr+4)
 local species=(read(addr+32+growth*12) ~ mask)&65535
 local level=emu:read8(addr+84)
 if species<1 or species>411 or level<1 or level>100 then return "-" end
 local flags=read(addr+36+misc*12) ~ mask
 local function stat(offset) return emu:read16(addr+offset) end
 local maxhp=stat(88)
 return string.format("%d %d %d %d %d %d %d %d %d %d",species,pid,level,flags&0x3fffffff,
  maxhp,stat(90),stat(92),stat(96),stat(98),stat(94)),flags,species,maxhp
end
-- Opponent A. Japanese builds differ from the international RAM layout.
-- The tracker cross-checks all party slots against the vanilla roster.
local attacks={1,1,2,3,2,3,0,0,0,0,0,0,2,3,1,1,3,2,2,3,1,1,3,2}
local function partyGear(addr,order,mask,growth)
 local base=addr+32+attacks[order+1]*12
 local a,b,pp=read(base)~mask,read(base+4)~mask,read(base+8)~mask
 local item=((read(addr+32+growth*12)~mask)>>16)&65535
 return a,b,pp,item
end
local function trainerParty()
 local mode=read(flagsAddr)
 if mode&0x4a~=8 then return "" end -- exclude link and multi battles
 local address=rs and (jp and 0x202fc7a or 0x202ff5e)
  or frlg and (jp and 0x20385e2 or 0x20386ae)
  or (jp and 0x203886a or 0x2038bca)
 local id=emu:read16(address)
 if id==0 or id>1023 then return "" end
 local slots,values,gear={},{},{}
 local fainted=0
 for i=0,5 do
  local addr=enemy+100*i
  local maxhp=emu:read16(addr+88)
  if maxhp==0 then break end
  local hp=emu:read16(addr+86)
  local species,level=pokemon(addr):match("^(%d+) %d+ (%d+)")
  if not species or hp>maxhp then return "" end
  slots[#slots+1]=species.." "..level
  local pid=read(addr)
  local order=pid%24
  local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
  local a,b,pp,item=partyGear(addr,order,pid~read(addr+4),growth)
  gear[#gear+1]=table.concat({a&65535,pp&255,(a>>16)&65535,(pp>>8)&255,
   b&65535,(pp>>16)&255,(b>>16)&65535,(pp>>24)&255,item}," ")
  for _,offset in ipairs({88,90,92,96,98,94}) do
   values[#values+1]=emu:read16(addr+offset)
  end
  if hp==0 then fainted=fainted|(1<<i) end
 end
 if #slots==0 then return "" end
 return "trainer-party "..id.." "..fainted.." "..table.concat(slots," ").."\ntrainer-stats "..id.." "..table.concat(values," ").."\ntrainer-gear "..id.." "..table.concat(gear," ").."\n"
end
-- Append tracker snapshots only while the panel is open.
-- BattlePokemon.statStages, reordered to match the tracker stat columns.
local function battleStages(battle)
 if emu:read8(battle+0x18)~=6 then return "" end
 local values={}
 for i,offset in ipairs{1,2,4,5,3,6,7} do
  local stage=emu:read8(battle+0x18+offset)
  if stage>12 then return "" end
  values[i]=stage
 end
 return " "..table.concat(values," ")
end
-- BattlePokemon types use the Gen III mystery slot between Steel and Fire.
local function battleTypes(battle,slot,addr)
 local a,b=emu:read8(battle+0x21),emu:read8(battle+0x22)
 if a==9 or b==9 or a>17 or b>17 then return "" end
 local ability=emu:read8(battle+0x20)
 -- Gen III reserves 76 for Cacophony. The shared ability list skips it.
 if ability==77 then ability=76 elseif ability>=76 then ability=0 end
 local pid=read(battle+0x48)
 local status2=read(battle+0x50)
 local line=string.format("active3 %d %d %d %d %d %d",slot,pid,a>9 and a-1 or a,b>9 and b-1 or b,(status2>>24)&1,ability)
 if addr and status2&0x200000~=0 then
  if read(addr)~=pid or read(battle+0x54)~=read(addr+4) or emu:read16(battle+0x2c)~=emu:read16(addr+88)
   or emu:read8(battle+0x2a)~=emu:read8(addr+84) then return "" end
  local data={emu:read16(battle)}
  for _,offset in ipairs({2,4,8,10,6}) do data[#data+1]=emu:read16(battle+offset) end
  for i=0,3 do
   data[#data+1]=emu:read16(battle+12+2*i)
   data[#data+1]=emu:read8(battle+0x24+i)
  end
  line=line.." "..table.concat(data," ")
 end
 return line.."\n"
end
local function rivalName(save)
 local name=jp and "J" or "L"
 for i=0,(jp and 4 or 6) do
  local byte=emu:read8(save+0x3a4c+i)
  if byte==255 then break end
  name=name..string.format("%04X",byte)
 end
 return name
end
local function partyNames(count)
 local names={"names"}
 for i=0,5 do
  local word="-"
  if count<=6 and i<count then
   local addr=party+100*i
   word=emu:read8(addr+18)==1 and "J" or "L"
   for j=8,17 do
    local byte=emu:read8(addr+j)
    if byte==255 then break end
    word=word..string.format("%04X",byte)
   end
  end
  names[#names+1]=word
 end
 return table.concat(names," ")
end
local function member(addr,battle)
 local row,flags,species,maxhp=pokemon(addr)
 if row=="-" then return row end
 local pid=read(addr)
 local mask=pid ~ read(addr+4)
 local order=pid%24
 local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local header=emu:read8(addr+19)
 local egg=header&3==2 and (header&4~=0 or flags&0x40000000~=0)
 if flags&0x40000000~=0 then battle=nil end
 local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
 local a,b,pp,item=partyGear(addr,order,mask,growth)
 local virus=(read(addr+32+misc*12)~mask)&255
 -- EVs use the remaining substructure. Present Speed last like the stats.
 local ev=addr+32+(6-growth-attacks[order+1]-misc)*12
 local physical,special=read(ev)~mask,read(ev+4)~mask
 local hp=emu:read16(addr+86)
 egg=egg and (species<=251 or species>=277) and maxhp>0 and hp<=maxhp
 local stages=""
 local condition=emu:read8(addr+0x50)
 local transformed=battle and read(battle+0x50)&0x200000~=0
 if battle and read(battle+0x48)==pid and (transformed and read(battle+0x54)==read(addr+4)
  and emu:read16(battle+0x2c)==emu:read16(addr+88) and emu:read8(battle+0x2a)==emu:read8(addr+84)
  or not transformed and emu:read16(battle)==tonumber(row:match("^%d+"))) then
  condition=emu:read8(battle+0x4c)
  stages=battleStages(battle)
  hp=emu:read16(battle+0x28)
  item=emu:read16(battle+0x2e)
  if not transformed then a,b,pp=read(battle+12),read(battle+16),read(battle+0x24) end
 end
 return row..string.format(" %d %d %d %d %d %d %d %d %d %d",hp,
  (flags>>31)&1,a&65535,pp&255,(a>>16)&65535,(pp>>8)&255,
  b&65535,(pp>>16)&255,(b>>16)&65535,(pp>>24)&255).." "..item.." "..virus..
  string.format(" %d %d %d %d %d %d %d",pid%25,physical&255,(physical>>8)&255,
   (physical>>16)&255,special&255,(special>>8)&255,(physical>>24)&255)..' '..read(addr+4)..' '..(((read(addr+40+growth*12)~mask)>>8)&255).." "..(read(addr+36+growth*12)~mask)..stages.." "..condition,egg
end
-- Ironmon Tracker, MiscData.HealingItems. Negative values are eighths of max HP.
local heals={[14]=0,[15]=0,[16]=0,[17]=0,[18]=0,[23]=0,[32]=0,[34]=0,[35]=0,[36]=0,[37]=0,[38]=0,
 [133]=0,[134]=0,[135]=0,[136]=0,[137]=0,[138]=0,[140]=0,[141]=0,[13]=20,[19]=-8,[20]=-8,[21]=200,[22]=50,[26]=50,[27]=60,[28]=80,
 [29]=100,[30]=50,[31]=200,[44]=20,[139]=10,[142]=30,[143]=-1,[144]=-1,[145]=-1,[146]=-1,[147]=-1}
local function inventory(save)
 local key=0
 if not rs then
  local sb=read(block2)
  if sb<0x02000000 or sb>=0x0203f000 then return "" end
  key=emu:read16(sb+(frlg and 0xf20 or 0xac))
 end
 local items,contents={},{}
 local stones=0
 local function pocket(at,count)
  for i=0,count-1 do
   local value=read(save+at+i*4)
   local id,qty=value&65535,((value>>16)~key)&65535
   if id>0 and id<=376 and qty>0 and qty<1000 then contents[#contents+1]=id.." "..qty end
   if id>=93 and id<=98 and qty>0 and qty<1000 then stones=stones|(1<<(id-93)) end
   if heals[id] and qty>0 and qty<1000 then items[#items+1]=id.." "..qty.." "..heals[id] end
  end
 end
 pocket(frlg and 0x310 or 0x560,rs and 20 or frlg and 42 or 30)
 pocket(rs and 0x740 or frlg and 0x54c or 0x790,frlg and 43 or 46)
 local balls={}
 for i=1,12 do balls[i]=0 end
 local offset=rs and 0x600 or frlg and 0x430 or 0x650
 for i=0,(frlg and 12 or 15) do
  local value=read(save+offset+i*4)
  local id,qty=value&65535,((value>>16)~key)&65535
  if id>=1 and id<=12 and qty<1000 then balls[id]=balls[id]+qty end
 end
 return " "..#items..(#items>0 and " "..table.concat(items," ") or ""),"balls "..table.concat(balls," "),stones,table.concat(contents," ")
end
local tracking,check,showBattle=false,0,false
-- Limit host I/O in fast-forward. Never skip an active search frame.
local nextPoll,nextCommand=0,0
local hint,replay,resume,tidCandidate
-- Log the live confirmation separately from the worker's speculative samples.
local function monitorTid(actual)
 if not tidCandidate and attempt>3 and actual~=t and t~=65536 and actual>=0 and attempt%1024~=0 then return end
 local f=io.open(dir.."tid-live.tsv","a")
 if not f then return end
 if f:seek("end")==0 then f:write("ROM\tRev\tTarget\tAttempt\tCandidateWait\tLatency\tActual\tResult\n") end
 local result=actual<0 and "timeout" or (actual==t or t==65536) and "hit" or "miss"
 f:write(string.format("%c%c%c%c\t%d\t%d\t%d\t%d\t%d\t%d\t%s\n",code&255,(code>>8)&255,(code>>16)&255,code>>24,
  emu:read8(0x080000bc),t,attempt,tidCandidate or -1,n,actual,result))
 f:close()
end
-- Ironmon Battle.update: only reveal damage after the turn changes.
local function delayedSummary(n)
 local base=mons+((rs or frlg) and 0x33c or 0x34c)
 local values={}
 for i=0,n-1 do
  local slot=emu:read16(mons-22+i*2)
  local knocked=emu:read8(base+0x29+i%2)
  values[#values+1]=emu:read8(base+i)
  values[#values+1]=emu:read8(base+4+i)
  values[#values+1]=emu:read16(base+0x18+i*2)
  values[#values+1]=emu:read8(base+0x20+i)
  values[#values+1]=emu:read8(base+0x24+i)
  values[#values+1]=slot<6 and ((knocked>>slot)&1) or 0
 end
 return "delayed "..table.concat(values," ")
end
local function volatileSummary(n)
 local base=mons+((rs or frlg) and 0x218 or 0x228)
 local fields={}
 local loafing=0
 for i=0,n-1 do
  local d=base+16+i*28
  fields[#fields+1]=read(base+4*i)&0xffffffff
  fields[#fields+1]=emu:read16(d+4)
  fields[#fields+1]=emu:read16(d+6)
  fields[#fields+1]=emu:read8(d+8)
  fields[#fields+1]=emu:read8(d+9)
  fields[#fields+1]=emu:read8(d+15)&15
  fields[#fields+1]=emu:read8(d+16)
  fields[#fields+1]=emu:read8(d+17)&15
  fields[#fields+1]=emu:read16(base-0x44+2*i)
  fields[#fields+1]=emu:read8(d+19)&15
  fields[#fields+1]=emu:read8(d+21)
  -- DisableStruct.truantCounter shares the byte with truantSwitchInHack.
  if emu:read8(d+0x18)&1~=0 then loafing=loafing|(1<<i) end
 end
 if loafing~=0 then fields[#fields+1]=loafing end
 return "volatile "..table.concat(fields," ")
end
local function sideSummary()
 local base=mons+((rs or frlg) and 0x200 or 0x210)
 local values={}
 for side=0,1 do
  local flags=emu:read16(base-6+2*side)
  local timers=base+12*side
  for _,effect in ipairs{{1,0},{2,2},{16,10},{32,6},{256,4}} do
   values[#values+1]=(flags&effect[1])~=0 and emu:read8(timers+effect[2]) or 0
  end
 end
 return "side-status "..table.concat(values," ")
end
local function fieldSummary(n,terrainAddress)
 local weather=mons+((rs or frlg) and 0x338 or 0x348)
 local sky=emu:read8(weather)
 -- Permanent weather can leave the previous gWishFutureKnock timer intact.
 -- Ignore mixed weather groups without discarding unrelated field effects.
 local remaining=0
 if sky==1 or sky==8 or sky==32 or sky==128 then
  remaining=emu:read8(weather+0x2c)
  if remaining>5 then remaining=0 end
 elseif sky>7 and sky~=16 and sky~=24 and sky~=64 and sky~=96 then
  sky=0
 end
 local values={sky,remaining}
 for i=0,n-1 do values[#values+1]=read(mons+88*i+0x50)&0xffffffff end
 local report="field-status "..table.concat(values," ")
 -- Ironmon BattleDetailsScreen: wrappedBy is a battler index, not a party slot.
 for i=0,n-1 do
  if values[3+i]&0xe000~=0 then
   local base=rs and 0x02000000 or read(mons+(frlg and 0x404 or 0x418))
   if base>=0x02000000 and base<=0x0203ffe8 then
    local sources={}
    for j=0,n-1 do sources[j+1]=emu:read8(base+0x14+j) end
    report=report.."\nwrapped-by "..table.concat(sources," ")
   end
   break
  end
 end
 -- DisableStruct.battlerPreventingEscape is independent of wrappedBy.
 for i=0,n-1 do
  if values[3+i]&0x04000000~=0 then
   local first=mons+((rs or frlg) and 0x218 or 0x228)+16
   local sources={}
   for j=0,n-1 do sources[j+1]=emu:read8(first+j*28+0x14) end
   report=report.."\nescape-by "..table.concat(sources," ")
   break
  end
 end
 if terrainAddress then
  local terrain=emu:read8(terrainAddress)
  if terrain<=19 then report=report.."\nbattle-terrain "..terrain end
 end
 return report
end
local attack={}
local function sampleAttack()
 local n=emu:read8(mons-24)
 if (n~=2 and n~=4) or emu:read8(outcome)~=0 or emu:read16(mons)==0 then
  if attack.turn then attack={} end
  return
 end
 local counter=rs and turns or rngAddress-0x5d
 local turn,total=emu:read8(counter),emu:read16(mons+0x174)
 -- Ironmon Battle.lua: gBattleResults + 0x24 is shared by both foes.
 -- Seed the comparison on entry: this word can survive the last battle.
 local lastMove=emu:read16(counter+0x11)
 if attack.turn and attack.count==n and turn>=attack.turn and turn<=attack.turn+1 and lastMove~=attack.lastMove then
  local who=emu:read8(mons+0x187)
  if who<n and who%2==1 and lastMove>0 and lastMove<=354 and lastMove~=165 then
   local base=mons+88*who
   for i=0,3 do
    if emu:read16(base+12+i*2)==lastMove then
     attack.used=string.format("used3 %d %d %d",6+(who>>1),read(base+0x48),lastMove)
     break
    end
   end
  end
 end
 if not attack.turn or turn<attack.turn or turn>attack.turn+1 or attack.count~=n then
  attack={turn=turn,total=total,count=n}
 elseif turn~=attack.turn then
  attack.turn,attack.total=turn,total
  if attack.damage then
   attack.line=string.format("attack %d %d",n==4 and 0 or attack.move,attack.damage)
   attack.damage=nil
  end
 elseif total~=attack.total then
  local delta=total-attack.total
  attack.total=total
  local attacker=emu:read8(mons+0x187)
  if delta>0 and attacker<n and attacker%2==1 then
   local move=emu:read16(counter+0x11)
   if move>0 and move<=354 then
    attack.damage=(attack.damage or 0)+delta
    attack.move,attack.line=move,nil
   end
  end
 end
 attack.lastMove=lastMove
end
-- Retain changes across skipped reports. A discontinuity starts a new timeline.
-- GAME_STAT_FISHING_CAPTURES increments on hooking an encounter. The
-- special item variable is reused by bag actions, so latch only on that edge.
local fishing={}
function fishing:sample(frame,owner,count,item,pid)
 if not count or not self.frame or frame<self.frame or frame-self.frame>60 or
    owner~=self.owner or not self.count or count<self.count or count>self.count+1 then
  self.rod=nil
 elseif count==self.count+1 then
  self.rod=item>=262 and item<=264 and item or nil
  self.start,self.pid=frame,nil
 elseif self.rod and ((self.pid and self.pid~=pid) or (not self.pid and frame-self.start>300)) then
  self.rod=nil
 end
 self.frame,self.owner,self.count=frame,owner,count
 if self.rod and pid then
  self.pid=pid
  return "fishing-rod "..self.rod
 end
end
-- Verified against the ROM's special variable table and terrain readers.
-- Restrict both addresses to the region/revision pairs checked offline.
local rockResult,terrainAddr,safariBallAddr
do
 local lang=code>>24
 local eu=lang==68 or lang==70 or lang==73 or lang==83 -- D, F, I, S
 local revision=emu:read8(0x080000bc)
 if ((jp or eu) and revision==0) or (en and revision<=(rs and 2 or frlg and 1 or 0)) then
  rockResult=rs and (jp and 0x202e630 or 0x202e8dc)
   or frlg and (jp and 0x2037004 or 0x20370d0)
   or (jp and 0x2037290 or 0x20375f0)
  terrainAddr=rs and (jp and 0x30041d0 or en and 0x300428c or 0x300429c) or flagsAddr+4
  -- The Safari Zone gives 30 balls on entry. Throwing item 5 decrements
  -- this byte, not the encrypted quantity in the ordinary bag.
  safariBallAddr=rs and (jp and 0x2038504 or 0x2038808)
   or frlg and (jp and 0x203990c or 0x2039994)
   or (jp and 0x2039d18 or 0x203a04c)
 end
end
local function safariStock()
 if not safariBallAddr or read(flagsAddr)&128==0 then return end
 local count=emu:read8(safariBallAddr)
 if count<=30 then return "safari-balls "..count end
end
function fishing:area(frame,owner,hooks,rocks,item,pid)
 local edge=rocks and self.rocks and rocks==self.rocks+1 and self.owner==owner and
  frame>=self.frame and frame-self.frame<=60
 if not rocks or not self.rocks or self.rocks~=rocks or owner~=self.owner or
    frame<self.frame or frame-self.frame>60 or (self.rockPid and self.rockPid~=pid) then
  self.rockStart,self.rockPid=nil,nil
 end
 self.rocks=rocks
 if edge and rockResult then self.rockStart=frame end
 local rod=self:sample(frame,owner,hooks,item,pid)
 if rod then self.rockStart=nil;return rod end
 if not pid or not terrainAddr then return end
 if self.rockStart and (self.rockPid or frame-self.rockStart<=300) then
  if self.rockPid or emu:read16(rockResult)==1 then
   self.rockPid=pid
   return "wild-area RockSmash"
  end
  self.rockStart=nil
 end
 local flags=read(flagsAddr)
 if flags>4 and flags&128==0 then
  if flags>>10~=0 or (not frlg and flags&16~=0) then return "wild-area Static" end
 else
  local terrain=emu:read8(terrainAddr)
  if terrain==3 then return "wild-area Underwater" end
  if terrain==4 or terrain==5 then return "wild-area Surfing" end
  if terrain>19 then return end
 end
 return "wild-area Walking"
end
local inputLog={changes={}}
function inputLog:sample(frame,keys)
 if self.frame and frame~=self.frame+1 then
  self.changes={}
  self.keys=nil
 end
 self.frame=frame
 local list=self.changes
 if self.keys~=keys then
  self.keys=keys
  list[#list+1]={frame,keys}
 end
 if #list>3601 then table.remove(list,1) end
end
function inputLog:report(frame,keys)
 if frame~=self.frame then self:sample(frame,keys) end
 local list=self.changes
 local first=#list
 while first>1 and list[first][1]>frame-3600 do first=first-1 end
 local parts={"pal-history",frame}
 local retained={}
 for i=first,#list do
  local change=list[i]
  retained[#retained+1]=change
  parts[#parts+1]=change[1]
  parts[#parts+1]=change[2]
 end
 self.changes=retained
 return table.concat(parts," ").."\n"
end
-- FRLG Continue -> B -> title -> A twice. Sweep 128 second-A inputs per
-- menu delay, sharing the transition; native lanes return only an input index.
local function seedMenu(b,menu)
 -- Keep the original screen for cancellation; workers and replay always
 -- start at the same Continue menu, even when launched from the title.
 if not menu or not emu:loadStateBuffer(menu,0) then finish(-3) return end
 b.base,b.menu,b.step=menu,menu,0
 local out=io.open(b.file..".tmp","wb")
 if out then out:write(menu) out:close() os.rename(b.file..".tmp",b.file) end
 emu:setKeys(2)
end
local function beginSeedBot(job)
 local file=dir.."seed-"..job
 local m=io.open(file..".mask","rb")
 local mask=m and m:read("*a")
 if m then m:close() os.remove(file..".mask") end
 if not mask or #mask~=65536 or not trainerReady(ids()) then stage=-4 return end
 start=emu:saveStateBuffer(0)
 if not start then finish(-3) return end
 seedBot={file=file,mask=mask,index=0,step=0,owner=ids()}
 stage,attempt,left=23,0,0
 if namingTimer then emu:setKeys(1) else seedMenu(seedBot,start) end
end
local function seedBotFrame()
 local b=seedBot
 b.step=b.step+1
 if not b.base then
  emu:setKeys(0)
  if namingTimer then
   if b.step>=360 then finish(-4)
   elseif b.step%30==0 then emu:setKeys(1) end
  elseif not b.settle then
   if b.mask:byte(tid()+1)==1 and distance(tid(),seed())<32 then left=tid() finish(24) return end
   b.settle=b.step+120
  elseif b.step>=b.settle then
   if ids()~=b.owner then finish(-4) else seedMenu(b,emu:saveStateBuffer(0)) end
  end
  return
 end
 if b.step<0 then emu:setKeys(0) return end
 if b.step==0 then
  b.menu=emu:saveStateBuffer(0)
  if not b.menu then finish(-3) return end
 end
 if b.step<39 then
  emu:setKeys(b.step<34 and 2 or b.step==34 and 1 or 0)
  return
 end
 if b.step==39 then
  if not namingTimer then finish(-4) return end
  if b.skip and b.skip>0 then b.skip=b.skip-1 b.step=38 emu:setKeys(0) return end
  trial=emu:saveStateBuffer(0)
  if not trial then finish(-3) return end
  emu:setKeys(1)
  return
 end
 emu:setKeys(0)
 -- Some title frames ignore A. Match the native lanes: skip this input
 -- after 200 frames without comparing the previous menu seed to the mask.
 if namingTimer and b.step<239 then return end
 attempt=attempt+1
 if not namingTimer then left=tid() end
 local hit=not namingTimer and b.mask:byte(left+1)==1 and distance(left,seed())<32
 if namingTimer or attempt<=3 or attempt%256==0 or b.resume or hit then
  local log=io.open(dir.."seed-live.tsv","a")
  if log then
   log:write(string.format("%08X\t%d\t%d\t%d\t%s\t%d\t%s\n",code,attempt,b.index//128,b.index%128,namingTimer and "----" or string.format("%04X",left),b.step-39,namingTimer and "timeout" or hit and "hit" or b.resume and "candidate-miss" or "miss"))
   log:close()
  end
 end
 if hit then finish(24) return end
 if b.resume then
  b.index,trial,b.menu=b.resume.index,b.resume.trial,b.resume.menu
  b.resume=nil
 elseif not b.checked then
  local f=io.open(b.file..".hit","r")
  if f then
   local candidate=f:read("*n") f:close() os.remove(b.file..".hit") b.checked=true
   if candidate and candidate>b.index and candidate<300000 then
    b.resume={index=b.index,trial=trial,menu=b.menu}
    b.index,b.skip,b.step=candidate,candidate%128,-(candidate//128)
    if not emu:loadStateBuffer(b.base,0) then finish(-3) return end
    if b.step==0 then emu:setKeys(2) end
    return
   end
  end
 end
 b.index=b.index+1
 if b.index>=300000 then finish(-1) return end
 local nextMenu=b.index%128==0
 if not emu:loadStateBuffer(nextMenu and b.menu or trial,0) then finish(-3) return end
 b.step=nextMenu and -1 or 38
end
local function update()
 if tracking then inputLog:sample(emu:currentFrame(),emu:getKeys()&1023) end
 trackSeed()
 watchNaming(start~=nil)
 restoreNaming(start~=nil)
 if tracking then sampleAttack() elseif attack.turn then attack={} end
 clock=clock+1
 local now=os.clock()
 local poll=clock%4==1
 if not poll and not start and stage~=13 and stage~=14 then return end
 if read(0x080000ac)~=code then return end
 local prior=stage
 if poll and (not start or (stage~=1 and stage~=5 and stage~=23) or now>=nextCommand) then
  nextCommand=now+0.02
  if hint and stage==1 then
   local candidate=io.open(hint..".hit","r")
   if candidate then
    local wait=candidate:read("*n")
    candidate:close()
    os.remove(hint..".hit")
    hint=nil
    -- Worker lanes count from frame zero. trial is our own pre-A snapshot
    -- for attempt - 1. Only replay the gap, keeping it for a failed prediction.
    if wait and wait>=attempt and wait<300000 and trial and emu:loadStateBuffer(trial,0) then
     replay,resume,tidCandidate=wait-(attempt-1),trial,wait
     emu:setKeys(0)
    end
   end
  end
  local f=io.open(dir.."request","r")
  if f then
   local k,a,b,c,d,offset,button,specie,job,alternate=f:read("*n","*n","*n","*n","*n","*n","*n","*n","*n","*n")
   local accepted
   local submitted=k==18 and f:read("*n")
   if k==19 and job then accepted={[0]=job,alternate,f:read("*n"),f:read("*n")} end
   f:close()
   if d and os.remove(dir.."request") then
    if not start and k~=9 then wildTrial=nil end
    if stage==13 or stage==14 then
     if k==9 then stage=-2 end
    elseif k==9 then
     if job then attempt=job end
     if stage==16 then captureLog("stop-keep") finish(17)
     elseif start and wildTrial and wildTrial.saved then keepWild()
     elseif start then finish(-2) else stage=-2 end
    elseif frlg and not start and k==23 then beginSeedBot(a)
    elseif rs and not start and k==16 then
     local one=nextSeed(c)
     if trainerReady(ids()) or (one>>16)~=b or (nextSeed(one)>>16)~=a or d<0 or d>10000 then stage=-4
     else
      t,s,press,n,rsOffset=a,b,c,0,d
      for i=1,d do press=((press-0x6073)*0xeeb9eb65)&0xffffffff end
      left=distance(seed(),press)
      if left>1000000 then stage=-4
      else
       start=emu:saveStateBuffer(0)
       stage=start and 3 or -3
      end
     end
    elseif not start and (k==21 or k==22) then
     battleStart(k,a,b,c,d,offset,button,specie,job,alternate)
    elseif not start and k==28 then
     if PilotEggState(true) then finish(29) else stage=-23 end
    elseif not start and k==25 then beginEggWalk(d)
    elseif not start and k==26 then
     local w=eggWalk
     eggWalk=nil
     local ready,steps=daycare()
     if stage~=26 or not w or not w.checkpoint or ready~=false or steps~=1 or
        d~=w.trainer or ids()~=d or button~=w.button or emu:read16(w.base+4)~=w.map then stage=-4
     elseif not emu:loadStateBuffer(w.checkpoint,0) then stage=-3
     else fieldStart(20,a,b,c,d,offset,button,specie,job) end
    elseif not start and k==24 then
     fieldStart(18,seed(),0,0,d,0,button,1)
     if stage==8 then wildTrial.probe=true speciesId=0 end
    elseif not start and (k==18 or k==19 or k==20) then
     if submitted and distance(seed(),a)>submitted then stage=-4
     else fieldStart(k,a,b,c,d,offset,button,specie,job) end
     if k==19 and pickupTrial then pickupTrial.accepted=accepted end
     if wildTrial then
      wildTrial.retryShiny=job==1
      wildTrial.method=(alternate or 0)%10
      wildTrial.terrain=((alternate or 0)//10)%10
      wildTrial.tile=(alternate or 0)//100
     end
    elseif not start and (k==7 or k==8) then
     fieldKind=nil
     origin,target,owner,n=seed(),a,b,0
     source,method,key,speciesId=math.floor(d/10000),math.floor(d/1000)%10,d%1000,c
     slot=emu:read8(countAddress)
     previousPid=nil
     if source==2 then previousPid=read(enemy) end
     if ids()~=owner or not trainerReady(owner) or (k==7 and (not offset or offset< -1 or offset>1024 or (button and distance(origin,target)>button) or distance(origin,target)<=offset)) or
        source<1 or source>3 or (method~=1 and method~=4) or
        (source==1 and slot>=6) or (source==3 and encounter()) then stage=-4
     elseif k==8 then
      stage,released=13,(emu:getKeys()&key)==0
     else
      autoProbe,staticOffset=offset==-1,offset
      press=target
      for i=1,offset do press=((press-0x6073)*0xeeb9eb65)%4294967296 end
      left=distance(origin,press)
      start=emu:saveStateBuffer(0)
      if start then stage=8 else finish(-3) end
     end
    elseif not rs and not start and (k==1 or k==3) then
     start=emu:saveStateBuffer(0)
     t,s,attempt,miss,left=a,b,0,0,0
     hint,replay,resume,tidCandidate=nil,nil,nil,nil
     if start and k==1 and offset and offset>0 then
      local file=dir.."tid-"..offset
      local out=io.open(file..".tmp","wb")
      if out then
       out:write(start)
       out:close()
       if os.rename(file..".tmp",file) then hint=file end
      end
     end
     if not start then stage=-3
     elseif k==1 then
      -- FR/LG Timer 1 can differ after the first state restore. Match the
      -- worker's starting state once, then replay only the remaining gap.
      if frlg and hint and not emu:loadStateBuffer(start,0) then finish(-3)
      else stage=1 begin() end
     else
      beginSid(c,d)
     end
    end
   end
  end
 end
 if stage==13 or stage==14 then observe()
 elseif stage==25 and prior==25 then walkDaycare()
 elseif stage==27 and prior==27 then redrawStep()
 elseif stage==23 and prior==23 then seedBotFrame()
 elseif (stage==8 or stage==10 or stage==16) and stage==prior then staticStep()
 elseif stage==1 and replay then
  left=replay
  if replay==0 then replay=nil begin() else replay=replay-1 end
 elseif stage==1 and prior==1 then
  n=n+1
  emu:setKeys(0)
  local v=seed()
  local seen=v==tid() and old~=v
  old=v
  if seen or n>=48 then monitorTid(seen and v or -1) tidCandidate=nil end
  if seen and (v==t or t==65536) then finish(2)
  elseif seen or n>=48 then
   if resume then trial,resume=resume,nil end
   miss=seen and 0 or miss+1
   if miss>=3 or attempt>=300000 or not emu:loadStateBuffer(trial,0) then finish(-1)
   else stage=5 end
  end
 elseif stage==5 and prior==5 then stage=1 begin()
 elseif stage==3 then
  n=n+1
  left=distance(seed(),press)
  if sidRun or (rs and rsOffset==0) then rememberPrompt() end
  if left==0 then pressSid()
  elseif left>1000000 or n>1001000 then finish(sidRun and -9 or -1) end
 elseif stage==6 and prior==6 then
  emu:setKeys(0)
  n=n+1
  if sidRun then checkSid()
  elseif rs and (ids()~=0 or rsInTruck() or n>=301) then
   local actual=ids()
   left=0
   local generated=actual~=0 or rsInTruck()
   if generated and actual~=t+s*65536 then
    local v=press
    for i=0,10000 do
     local first=nextSeed(v)
     if ((first&0xffff0000)|(nextSeed(first)>>16))==actual then left=i break end
     v=first
    end
   end
   if generated and actual~=t+s*65536 and rsOffset==0 and left>0 then
    -- A zero offset probes the delay once. Replay from the nearest usable prompt.
    rsOffset=left
    local calibrated=press
    for i=1,rsOffset do calibrated=((calibrated-0x6073)*0xeeb9eb65)&0xffffffff end
    if not replayPrompt(calibrated) then finish(-3)
    elseif distance(seed(),calibrated)>1000000 then finish(-1)
    else press,n,left,stage=calibrated,0,distance(seed(),calibrated),3 end
   else
    if generated and actual==t+s*65536 then left=rsOffset end
    finish(generated and actual==t+s*65536 and 4 or (not generated and -7 or -1))
   end
  end
 end
 if (poll and now>=nextPoll) or (stage~=prior and (not start or stage>=7 or stage==6 or prior==6 or prior==0 or prior==2 or prior==4 or prior<0)) then
  nextPoll=now+0.06
  local f=io.open(dir.."frame","w")
  if f then
   -- Keep the eight-field mGBA header. RS has no separate temporary TID.
   local pair=ids()
   if namedTid~=nil and pair==namedPair then pair=0 end
   if stage==23 or (stage==24 and advances()<16) then pair=0 end
   -- Reserve 65536 for a confirmed TID 00000. Zero means not generated.
   if stage<0 and frlg then trackSeed() end
   local preliminary=rs and (trainerReady(pair) and 1 or 0) or (namedTid==0 and 65536 or namedTid or 0)
   f:write(string.format("%d %d %d %d %d %d %d %d\n",emu:currentFrame(),advances(),seed(),preliminary,pair,stage,attempt,left))
   if stage==1 or stage==5 or stage==23 then f:close() return end
   local count=emu:read8(countAddress)
   local ours=count>0 and count<=6 and pokemon(party+100*(count-1)) or "-"
   f:write(ours.."|"..pokemon(enemy).."\n")
   local home=rs and block1 or read(block1)
   if home>=0x02000000 and home<0x0203ce00 then
    local addr=home+roamer
    if emu:read8(addr+19)==1 then
     local iv=read(addr)&((rs or frlg) and 255 or 0x3fffffff)
     f:write(string.format("roamer %d %d %d %d 0 0 0 0 0 0\n",emu:read16(addr+8),read(addr+4),emu:read8(addr+12),iv))
    end
   end
   if now>=check then
    check=now+0.3
    local flag=io.open(dir.."team","r")
    tracking=flag~=nil
    if flag then flag:close() end
    flag=io.open(dir.."battle","r")
    showBattle=flag~=nil
    if flag then flag:close() end
   end
   local eggs=0
   if tracking then
    local battlers=mons>0 and emu:read8(mons-24) or 0
    local battleResult=emu:read8(outcome)
    local own,foe=-1,-1
    if (battlers==2 or battlers==4) and battleResult==0 and emu:read16(mons)>0 then
     own,foe=emu:read16(mons-22),emu:read16(mons-20)
    elseif battlers==2 and battleResult==0 and read(flagsAddr)&0x8b==0x80
     and emu:read16(mons-20)==0 and emu:read16(mons+88)>0 and read(mons+88+0x48)==read(enemy) then
     -- The Safari trainer can face a wild Pokémon without sending out a lead.
     foe=0
    end
    local partner,right=-1,-1
    if battlers==4 and own>=0 then
     partner,right=emu:read16(mons-18),emu:read16(mons-16)
     if partner==own or partner>=count or emu:read16(mons+176)==0 then partner=-1 end
     if right==foe or right>=6 or emu:read16(mons+264)==0 then right=-1 end
    end
    for i=0,5 do
     local row,egg="-"
     if count<=6 and i<count then row,egg=member(party+i*100,i==own and mons or i==partner and mons+176) end
     if egg then eggs=eggs|(1<<i) end
     f:write(row.."\n")
    end
    local opponent=foe>=0 and foe<6 and emu:read16(mons+88)>0 and member(enemy+100*foe,mons+88) or "-"
    local save=(rs and block1 or read(block1))
    local contents
    local badges,bag,stats,balls,stones,hooks,rocks=-1,"",nil,nil,nil
    if save>=0x02000000 and save<0x0203ca00 then
     badges=frlg and emu:read8(save+0xfe4) or (emu:read16(save+(rs and 0x1320 or 0x137c))>>7)&255
     bag,balls,stones,contents=inventory(save)
     stats,hooks,rocks=gameStats(save,badges)
    end
    f:write(opponent.."\n"..own.." "..badges..bag.."\n")
    -- Ironmon Battle.updateTrackedInfo: until the Silph Scope reveals a
    -- Pokémon Tower ghost, only the tracker masks it. RNG tools need the raw row.
    if frlg and opponent~="-" and read(flagsAddr)&0xa000==0x8000 then
     local level=emu:read8(enemy+100*foe+84)
     if level>=1 and level<=100 then f:write("ghost-foe "..level.."\n") end
    end
    if frlg and save>=0x02000000 and save<=0x0203c5ac then f:write("rival-name "..rivalName(save).."\n") end
    f:write("battle-result "..battleResult.."\n")
    f:write("foe-slots "..foe.." "..right.."\n")
    local second="-"
    if battlers==4 and own>=0 then
     second=right>=0 and member(enemy+100*right,mons+264) or "-"
     f:write("double "..partner.." "..second.."\n")
    end
    if opponent~="-" or second~="-" then
     -- Ironmon Battle.beginCurrentBattle uses the trainer flag, including
     -- battles where no catch data or named trainer roster is available.
     f:write(read(flagsAddr)&8==0 and "encounter3 W\n" or "encounter3 T\n")
     if own>=0 and own<count then f:write(battleTypes(mons,own,party+100*own)) end
     if opponent~="-" then f:write(battleTypes(mons+88,6,enemy+100*foe)) end
     if partner>=0 then f:write(battleTypes(mons+176,partner,party+100*partner)) end
     if second~="-" then f:write(battleTypes(mons+264,7,enemy+100*right)) end
     f:write(fieldSummary(battlers,terrainAddr).."\n"..sideSummary().."\n"..volatileSummary(battlers).."\n"..delayedSummary(battlers).."\n") end
    if own>=0 and attack.turn then f:write("battle-turn "..(attack.turn+1).."\n") end
    if own>=0 and attack.used then f:write(attack.used.."\n") end
    if own>=0 and attack.line then f:write(attack.line.."\n") end
    f:write("pal-keys "..(emu:getKeys()&1023).."\n")
    f:write(inputLog:report(emu:currentFrame(),emu:getKeys()&1023))
    f:write(partyNames(count).."\n")
    if contents and #contents>0 then f:write("bag "..contents.."\n") end
    if stones then f:write("stones "..stones.."\n") end
    if balls then f:write(balls.."\n") end
    local remaining=badges>=0 and repelSteps(save)
    if remaining then f:write("repel "..remaining.."\n") end
    if stats then local care=daycare3(save);if care then f:write(care.."\n") end end
    local item=emu:read16(selection)
    if frlg and jp and (item<262 or item>264) then item=emu:read16(0x203ac90) end
    local area=fishing:area(emu:currentFrame(),pair,hooks,rocks,item,opponent~="-" and battleValid() and read(enemy) or nil)
    if area then f:write(area.."\n") end
    if stats then f:write(stats.."\n") end
    if opponent~="-" or second~="-" then f:write(trainerParty()) end
    if badges>=0 then f:write(trainerFlags(save).."\n") end
   end
   if tracking or not frlg then
    local info,layout,px,py,flash=overworld()
    if info then f:write(info.."\nlayout "..layout.."\nplayer-tile "..px.." "..py.." "..flash.."\n") end
   end
   if not (rs or frlg) then
    f:write(string.format("emerald-seed %d %d\n",namedTid or initial,emu:read16(jp and 0x03002384 or 0x030022e4)))
   end
   if showBattle or tracking then
    local snapshot=battleText()
    f:write(snapshot.."\n")
    if tracking and snapshot~="battle -" then
     local remaining=safariStock()
     if remaining then f:write(remaining.."\n") end
    end
   end
   if showBattle then
    if fieldKind==21 and capture then
     f:write(string.format("capture-offset %d %d %08X\n",sampleDelay or capture.offset,capture.tries,capture.goal))
    end
    if virusGoal and fieldKind==22 then
     f:write(string.format("virus-goal %d %d %d\n",virusGoal,infection and infection.offset or 0,
      infection and infection.index or 0))
    end
    if fieldKind==22 and stage==11 then
     local value,pid=checkedVirus(battleSlot)
     if value then
      local active=value>=16 and (value&15)>=1 and (value&15)<=4
      f:write("pkrs "..battleSlot.." "..(active and pid or -1).."\n")
     elseif emu:read8(countAddress)<=battleSlot then f:write("pkrs "..battleSlot.." -1\n") end
    end
   end
   if wildTrial and stage==18 and wildTrial.result then f:write(wildTrial.result.."\n") end
   if wildTrial and not start and wildTrial.observed then f:write(wildTrial.observed) end
   if wildTrial and stage==-10 and wildTrial.sample then f:write(wildTrial.sample.."\n") end
   if wildTrial and not start then f:write("wild-end "..(wildTrial.value or 0).."\n") end
   if tracking then f:write("egg-slots "..eggs.."\n") end
   local ready,steps,pid=daycare()
   if ready~=nil then
    local _,parents=daycare3(rs and block1 or read(block1))
    if parents then f:write(parents.."\n") end
    if rs or frlg then
     f:write(string.format("egg %d %d %04X\n",ready and 1 or 0,steps,pid))
    else
     local timer=read(jp and 0x03002384 or 0x030022e4)
     f:write(string.format("egg %d %d %08X %d\n",ready and 1 or 0,steps,pid,timer))
    end
   end
   f:close()
  end
 end
end
callbacks:add("frame",update)
