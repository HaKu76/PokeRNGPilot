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
  -- A fast boot can reach the intro before the bridge attaches. The timer
  -- trails mGBA by four frames at boot. The intro adds one extra RNG call.
  if firstRsFrame and timer>0 and (timer<=120 or emu:currentFrame()==timer+4) then
   local candidate=v
   for _=1,timer do candidate=((candidate-0x6073)*0xeeb9eb65)&0xffffffff end
   if candidate>65535 and emu:currentFrame()==timer+4 then
    candidate=((candidate-0x6073)*0xeeb9eb65)&0xffffffff
   end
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
local function staticTimedOut()
 -- The orb cutscene in Ruby and Sapphire lasts longer than 600 frames.
 return n>((rs and (speciesId==404 or speciesId==405)) and 1300 or 600)
end
local function observe()
 if stage==13 then origin=seed() return end
 n=n+1
 local pid,iv=encounter()
 if pid then
  local offset,logged=measureStatic(origin,pid,iv)
  if offset then stage,left=logged and 12 or -6,offset return end
 end
 if staticTimedOut() then stage=-5 end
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
-- Emerald Start menu task and Pok茅dex CB2, verified against the six ROM layouts.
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
-- Pok茅Finder's FRLGE advance is the state just before Random() supplies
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
   elseif staticTimedOut() then finish(-5) end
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
  elseif staticTimedOut() then finish(-1) end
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
local function fossilReady(save,species)
 if species~=388 and species~=390 then return true end
 if save<0x02000000 or save>0x0203c000 then return false end
 local state=emu:read16(save+0x139c+2*0xc4)
 local kind=emu:read16(save+0x139c+2*0xc5)
 return (state==1 or state==2) and kind==(species==388 and 1 or 2)
  and emu:read8(save+0x1270+0x90//8)&1~=0
end
local hallExit={
  {0,80},{2,1},{0,99},
  {32,105,20,2},{128,105,20,10},{32,105,15,10},{128,105,15,11},
  {128,20},{0,200}
}
local function beginSeedBot(job,chain,species)
 local file=dir.."seed-"..job
 local m=io.open(file..".mask","rb")
 local mask=m and m:read("*a")
 if m then m:close() os.remove(file..".mask") end
 if not mask or #mask~=65536 or not trainerReady(ids()) then stage=-4 return end
 if chain and not fossilReady(read(block1),species) then stage=-24 return end
 start=emu:saveStateBuffer(0)
 if not start then finish(-3) return end
 seedBot={tower=chain and species==406,chain=chain,file=file,mask=mask,index=0,step=0,owner=ids()}
 stage,attempt,left=23,0,0
 if not frlg then
  local b=seedBot
  b.origin=initial
  b.timer=emu:read16(jp and 0x03002384 or 0x030022e4)
  b.press=b.timer
  emu:setKeys(1)
 elseif namingTimer then emu:setKeys(1) else seedMenu(seedBot,start) end
end
local function seedBotFrame()
 local b=seedBot
 if b.exit then
  local _,l,x,y=overworld()
  local step=hallExit[b.exit]
  if not step then
   if l~=6 or x~=23 or y~=25 then initial=b.origin finish(-25) return end
   left=b.target
   finish(32)
   if emu.pilotPause then emu:pilotPause() end
   return
  end
  if step[3] and (l~=105 or b.tick>200) then initial=b.origin finish(-25) return end
  if step[3] and x==step[3] and y==step[4] or not step[3] and b.tick>=step[2] then
   b.tick=0 b.exit=b.exit+1
   return seedBotFrame()
  end
  b.tick=b.tick+1
  emu:setKeys(step[1])
  return
 end
 if not frlg then
  local t=emu:read16(jp and 0x03002384 or 0x030022e4)
  emu:setKeys(0)
  if b.wait then
   left=(b.press-t)&65535
   if left==0 then b.wait=false b.step=0 emu:setKeys(1) end
   return
  end
  b.step=b.step+1
  if seed()==t and b.step>1 then
   if b.target and t==b.target then initial=t left=t attempt=(t-b.press)&65535 if b.tower then b.exit,b.tick=1,0 left=-1 else finish(b.chain and 32 or 24) end
    return end
   attempt=attempt+1
   local delay=(t-b.press)&65535
   if attempt>3 or delay>240 then initial=b.origin finish(-4) return end
   if not b.target then
    for i=1,65536 do
     local candidate=(b.timer+delay+i)&65535
     if b.mask:byte(candidate+1)==1 then b.target=candidate break end
    end
   end
   initial=b.origin
   if not b.target or not emu:loadStateBuffer(start,0) then finish(-3) return end
   b.press=(b.target-delay)&65535
   b.wait=true
   left=(b.press-b.timer)&65535
  elseif b.step>=240 then initial=b.origin finish(-4) end
  return
 end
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
-- BPEJ rev 0. The map cursor accepts two directions; walking never does.
local delivery
-- Reserve a step to avoid the repel expiry dialog.
local function voltorbReady(save,site)
 local steps=({177,184,210})[site]
 if not steps then return false end
 if prefix~=0x455042 or emu:read8(0x080000bc)~=0 or (repelSteps(save) or 0)<=steps then return false end
 local function flag(id) return emu:read8(save+0x1270+(id>>3))&(1<<(id&7))~=0 end
 if not flag(0x878) or not flag(0x86b) or not flag(0x86c) or flag(0x1c0+site) or emu:read16(save+0x1510)==0 then return false end
 if emu:read8(countAddress)==0 or emu:read8(party+84)<=35 or emu:read16(party+86)==0 then return false end
 local pid=read(party)
 local a,b=partyGear(party,pid%24,pid~read(party+4),0)
 local fly,surf=false,false
 for _,move in ipairs({a&65535,a>>16,b&65535,b>>16}) do
  if move==19 then fly=true
  elseif move==57 then surf=fly
  elseif move==15 or move==70 or move==148 or move==249 or move==127 or move==291 then return false end
 end
 return fly and surf
end
-- Emerald Rev 0. Routes begin outside the Contest Hall, or in the Fly menu.
-- Route id = internal species * 10 + location number. Stop one input before generation.
local fieldRoutes={
 [4061]={layout=331,x=14,y=7,frames=4200,mode="climb",path={
    {0,20},{64,322,6,12},{32,322,1,12},{64,322,1,10},{16,322,2,10},
    {64,322,2,9},{16,322,3,9},{64,322,3,5},{32,322,2,5},{64,322,2,2},{16,322,6,2},
    {128,322,6,3},{16,322,7,3},{128,322,7,4},{16,322,10,4},{64,322,10,1},{0,170},
    {16,323,12,2},{128,323,12,13},{32,323,1,13},{64,323,1,7},{16,323,3,7},{64,323,3,1},
    {0,170},{32,324,2,2},{128,324,2,5},{32,324,1,5},{128,324,1,9},{16,324,3,9},
    {128,324,3,11},{16,324,4,11},{128,324,4,12},{16,324,12,12},{64,324,12,9},{32,324,11,9},
    {64,324,11,1},{0,170},{128,325,11,10},{16,325,13,10},{64,325,13,9},{32,325,11,9},
    {16,325,13,9},{128,325,13,10},{128,325,13,12},
    {32,325,3,12},{64,325,3,4},
    {16,325,7,4},{64,8},{0,235},{64,324,7,1},{0,170},{32,325,3,2},
    {64,325,3,1},{0,230},{32,330,1,2},{128,330,1,4},{16,330,2,4},{128,330,2,7},
    {32,330,1,7},{128,330,1,10},{16,330,2,10},{128,330,2,12},{16,330,8,12},{128,330,8,13},
    {16,330,13,13},{64,330,13,8},{32,330,12,8},{64,330,12,3},{32,330,10,3},{64,330,10,1},
    {0,215},{32,331,12,15},{64,331,12,11},{16,331,14,11},{64,331,14,7},{0,30}
 }},
 [4011]={layout=131,x=8,y=8,steps=146,frames=5300,mode="fly",path={
    {32,65},{0,35},{1,1},{0,559},{18,13,19,7},{130,13,19,11},
    {16,24},{0,20},{16,28,9,51},{16,28,19,51},{16,28,30,51},{16,28,39,51},
    {16,24},{0,20},{18,27,10,71},{66,27,10,70},{18,27,14,70},{66,27,14,60},
    {18,27,24,60},{130,27,24,71},{130,27,24,82},{130,27,24,84},{18,27,26,84},{130,27,26,88},
    {18,27,29,88},{64,25},{0,170},{64,131,8,21},{64,30},{0,165},
    {64,131,8,8},{0,32}
 }},
 [4021]={layout=280,x=8,y=8,steps=187,frames=5500,mode="fly",path={
    {160,55},{32,25},{0,35},{1,1},{0,559},{18,12,6,11},
    {66,12,6,5},{18,12,8,5},{66,12,8,0},{64,23},{0,21},{66,22,68,15},
    {0,23},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{64,22,68,9},{32,22,57,9},{32,22,46,9},{32,22,35,9},{32,22,24,9},
    {32,22,20,9},{64,22,20,0},{64,23},{0,26},{64,21,20,67},{64,21,20,59},
    {32,21,16,59},{128,21,16,62},{32,21,12,62},{64,21,12,61},{32,21,9,61},{64,21,9,50},
    {64,21,9,39},{64,21,9,28},{64,21,9,21},{64,25},{0,170},{64,280,8,21},
    {64,30},{0,165},{64,280,8,8},{0,32}
 }},
 [4031]={layout=281,x=8,y=8,steps=241,frames=5000,mode="walk",path={
    {18,6,30,25},{66,6,30,18},{34,6,19,18},{66,6,19,15},{34,6,8,15},{130,6,8,17},
    {34,6,0,17},{32,30},{0,25},{34,37,74,7},{130,37,74,10},{34,37,63,10},
    {34,37,62,10},{66,37,62,6},{34,37,57,6},{130,37,57,12},{34,37,46,12},{34,37,35,12},
    {34,37,30,12},{66,37,30,8},{34,37,19,8},{34,37,8,8},{34,37,0,8},{130,37,0,9},
    {32,30},{0,25},{34,36,27,89},{34,36,16,89},{34,36,12,89},{66,36,12,78},
    {66,36,12,67},{66,36,12,64},{34,36,7,64},{66,36,7,56},{64,25},{0,170},
    {64,281,8,21},{64,30},{0,165},{64,281,8,8},{0,32}
 }},
 [4071]={layout=291,x=13,y=12,steps=0,frames=4800,mode="walk",ticket=275,arrival={290,13,22},path={
    {18,290,16,22},{66,290,16,17},{18,290,19,17},{66,290,19,16},{18,290,24,16},{66,290,24,9},
    {34,290,23,9},{66,290,23,8},{34,290,19,8},{130,290,19,9},{34,290,14,9},{66,290,14,5},
    {64,25},{0,180},{64,291,13,12},{0,22}
 }},
 [4101]={layout=404,x=15,y=11,steps=0,frames=6200,mode="walk",ticket=371,arrival={405,8,4},path={
    {64,60},{0,170},{64,404,15,13},{0,24},{64,2},{0,18},
    {1,1},{0,100},{32,404,12,13},{128,404,12,14},{0,20},{32,2},
    {0,16},{1,1},{0,100},{16,404,15,14},{64,404,15,9},{0,20},
    {64,2},{0,16},{1,1},{0,100},{16,404,19,9},{128,404,19,13},
    {0,20},{128,2},{0,16},{1,1},{0,100},{32,404,13,13},
    {64,404,13,11},{0,20},{32,2},{0,16},{1,1},{0,100},
    {16,404,17,11},{0,20},{16,2},{0,16},{1,1},{0,100},
    {32,404,16,11},{128,404,16,14},{0,20},{32,2},{0,16},{1,1},
    {0,100},{32,404,12,14},{0,20},{32,2},{0,16},{1,1},
    {0,100},{16,404,18,14},{0,20},{16,2},{0,16},{1,1},
    {0,100},{32,404,15,14},{0,20},{128,2},{0,16},{1,1},
    {0,100},{64,404,15,11},{0,20},{64,2},{0,16}
 }},
 [2491]={layout=424,x=11,y=14,steps=0,frames=9000,mode="walk",ticket=370,arrival={405,8,4},path={
    {64,60},{0,170},{64,421,10,11},{64,30},{0,200},{66,422,10,15},
    {66,422,10,5},{0,140},{18,427,15,3},{18,427,18,3},{130,427,18,9},{0,140},
    {18,428,13,79},{66,428,13,68},{66,428,13,57},{66,428,13,46},{66,428,13,35},{66,428,13,24},
    {66,428,13,13},{66,428,13,9},{18,428,14,9},{66,428,14,8},{18,428,22,8},{66,428,22,6},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,426,3,5},{64,426,3,3},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,426,3,5},{64,426,3,3},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,426,3,5},{64,426,3,3},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,426,3,5},{64,426,3,3},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,426,3,5},{64,426,3,3},
    {0,140},{16,425,5,3},{128,425,5,5},{0,140},{32,424,11,19},{64,424,11,14},
    {0,24}
 }},
 [2501]={layout=423,x=12,y=11,steps=0,frames=7500,mode="walk",ticket=370,arrival={405,8,4},path={
    {64,60},{0,170},{64,421,10,11},{64,30},{0,200},{66,422,10,15},
    {66,422,10,5},{0,140},{18,427,15,3},{18,427,18,3},{130,427,18,9},{0,140},
    {18,428,13,79},{66,428,13,68},{66,428,13,57},{66,428,13,46},{66,428,13,35},{66,428,13,24},
    {66,428,13,13},{66,428,13,9},{34,428,12,9},{66,428,12,8},{34,428,4,8},{66,428,4,6},
    {0,140},{32,425,3,5},{64,425,3,3},{0,140},{16,426,4,3},{128,426,4,5},
    {16,426,5,5},{0,140},{32,425,3,5},{64,425,3,3},{0,140},{16,426,4,3},
    {128,426,4,5},{16,426,5,5},{0,140},{32,423,12,20},{64,423,12,11},{0,24}
 }},
 [1511]={ticket=376,arrival={402,13,38},layout=403,x=17,y=7,steps=0,frames=5500,mode="walk",path={
    {18,402,16,38},{66,402,16,33},{18,402,17,33},{66,402,17,22},{66,402,17,20},{34,402,15,20},
    {130,402,15,23},{34,402,14,23},{130,402,14,26},{34,402,13,26},{130,402,13,29},{34,402,11,29},
    {66,402,11,27},{34,402,10,27},{66,402,10,18},{34,402,9,18},{66,402,9,15},{18,402,14,15},
    {66,402,14,14},{18,402,15,14},{66,402,15,12},{34,402,11,12},{66,402,11,11},{34,402,9,11},
    {66,402,9,9},{18,402,10,9},{66,402,10,8},{18,402,11,8},{66,402,11,7},{18,402,15,7},
    {130,402,15,8},{18,402,16,8},{130,402,16,9},{18,402,23,9},{66,402,23,7},{64,24},
    {0,290},{64,403,13,14},{16,403,14,14},{64,403,14,11},{16,403,15,11},{64,403,15,8},
    {16,403,17,8},{64,403,17,7},{0,22},{16,2},{0,20}
 }},
 [1851]={layout=345,x=55,y=62,steps=0,frames=4300,mode="fly",path={
    {144,20},{128,25},{0,35},{1,1},{0,559},{16,345,14,52},
    {16,345,25,52},{16,345,30,52},{64,345,30,50},{16,345,31,50},{64,345,31,48},{16,345,32,48},
    {64,345,32,47},{16,345,33,47},{64,345,33,45},{16,345,34,45},{64,345,34,44},{16,345,45,44},
    {16,345,56,44},{16,345,57,44},{128,345,57,55},{128,345,57,61},{32,345,56,61},{128,345,56,62},
    {32,345,55,62},{0,25},{4,1},{0,399},{1,1},{0,480}
 }},
 [1011]={layout=144,x=17,y=9,steps=204,frames=7000,mode="walk",path={
    {16,6,31,25},{64,6,31,19},{16,6,32,19},{64,6,32,10},{16,6,33,10},{64,6,33,9},
    {16,6,44,9},{16,6,46,9},{64,6,46,8},{16,6,48,8},{128,6,48,12},{16,6,52,12},
    {128,6,52,16},{16,6,55,16},{128,6,55,22},{16,6,62,22},{64,6,62,14},{0,22},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {64,6,62,12},{16,6,70,12},{64,95},{0,180},{64,143,13,16},{64,143,13,10},
    {16,143,22,10},{64,145},{0,170},{32,144,27,2},{128,144,27,4},{0,169},
    {0,25},{16,144,14,15},{16,144,16,15},{64,144,16,14},{16,144,19,14},{128,144,19,17},
    {32,144,16,17},{128,144,16,20},{32,144,5,20},{32,144,3,20},{0,165},{32,144,43,3},
    {128,144,43,4},{32,144,42,4},{128,144,42,5},{0,165},{32,144,45,9},{0,165},
    {32,144,42,13},{0,165},{128,144,48,18},{32,144,42,18},{64,144,42,17},{0,165},
    {32,144,17,10},{64,144,17,9},{0,20},{32,2},{0,18}
 }},
 [1012]={layout=144,x=17,y=10,steps=203,frames=7000,mode="walk",path={
    {16,6,31,25},{64,6,31,19},{16,6,32,19},{64,6,32,10},{16,6,33,10},{64,6,33,9},
    {16,6,44,9},{16,6,46,9},{64,6,46,8},{16,6,48,8},{128,6,48,12},{16,6,52,12},
    {128,6,52,16},{16,6,55,16},{128,6,55,22},{16,6,62,22},{64,6,62,14},{0,22},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {64,6,62,12},{16,6,70,12},{64,95},{0,180},{64,143,13,16},{64,143,13,10},
    {16,143,22,10},{64,145},{0,170},{32,144,27,2},{128,144,27,4},{0,169},
    {0,25},{16,144,14,15},{16,144,16,15},{64,144,16,14},{16,144,19,14},{128,144,19,17},
    {32,144,16,17},{128,144,16,20},{32,144,5,20},{32,144,3,20},{0,165},{32,144,43,3},
    {128,144,43,4},{32,144,42,4},{128,144,42,5},{0,165},{32,144,45,9},{0,165},
    {32,144,42,13},{0,165},{128,144,48,18},{32,144,42,18},{64,144,42,17},{0,165},
    {32,144,17,10},{0,20},{32,2},{0,18}
 }},
 [1521]={layout=432,x=10,y=5,steps=0,frames=3500,mode="fly",path={
    {160,40},{32,30},{0,35},{1,1},{0,559},{18,10,10,9},
    {130,10,10,17},{34,10,7,17},{64,25},{0,170},{64,432,6,6},{16,432,9,6},
    {64,432,9,5},{16,432,10,5},{0,20},{64,2},{0,25},{1,1},
    {0,259},{1,1},{0,190}
 }},
 [1551]={layout=432,x=8,y=5,steps=0,frames=3500,mode="fly",path={
    {160,40},{32,30},{0,35},{1,1},{0,559},{18,10,10,9},
    {130,10,10,17},{34,10,7,17},{64,25},{0,170},{64,432,6,6},{16,432,8,6},
    {64,432,8,5},{0,25},{1,1},{0,259},{1,1},{0,190}
 }},
 [1581]={layout=432,x=9,y=5,steps=0,frames=3500,mode="fly",path={
    {160,40},{32,30},{0,35},{1,1},{0,559},{18,10,10,9},
    {130,10,10,17},{34,10,7,17},{64,25},{0,170},{64,432,6,6},{16,432,9,6},
    {64,432,9,5},{0,25},{1,1},{0,259},{1,1},{0,190}
 }},
 [3171]={layout=35,x=31,y=7,steps=0,frames=3000,mode="fly",path={
    {96,21},{32,5},{0,44},{1,1},{0,559},{34,120,5,5,7},
    {0,28},{64,2},{0,18},{1,1,35,31,7},{0,119},{1,1},
    {0,119},{1,1},{0,119},{1,1},{0,119},{1,1},
    {0,119}
 }},
 [3172]={layout=35,x=26,y=15,steps=44,frames=3000,mode="fly",path={
    {96,21},{32,5},{0,44},{1,1},{0,559},{34,95},
    {0,25},{32,35,29,7},{128,35,29,15},{32,35,26,15},{0,24},{32,2},
    {0,18},{1,1},{0,119},{1,1},{0,119},{1,1},
    {0,119},{1,1},{0,119},{1,1},{0,119}
 }},
 [3173]={layout=36,x=20,y=10,steps=85,frames=6000,mode="fly",path={
    {96,21},{32,5},{0,44},{1,1},{0,559},{16,5,7,7},
    {128,5,7,8},{16,5,10,8},{64,5,10,4},{16,5,21,4},{16,5,32,4},{128,5,32,8},
    {16,5,39,8},{64,5,39,7},{16,34},{0,23},{16,36,12,7},{16,36,20,7},
    {128,36,20,10},{0,24},{128,2},{0,18},{1,1},{0,119},
    {1,1},{0,119},{1,1},{0,119},{1,1},{0,119},
    {1,1},{0,119}
 }},
 [3174]={layout=36,x=28,y=2,steps=95,frames=6000,mode="fly",path={
    {96,21},{32,5},{0,44},{1,1},{0,559},{16,5,7,7},
    {128,5,7,8},{16,5,10,8},{64,5,10,4},{16,5,21,4},{16,5,32,4},{128,5,32,8},
    {16,5,39,8},{64,5,39,7},{16,34},{0,23},{16,36,12,7},{16,36,23,7},
    {16,36,28,7},{64,36,28,2},{0,24},{32,2},{0,18},{1,1},
    {0,119},{1,1},{0,119},{1,1},{0,119},{1,1},
    {0,119},{1,1},{0,119}
 }},
 [3175]={layout=36,x=4,y=78,steps=211,frames=6000,mode="walk",path={
    {16,6,30,25},{64,6,30,18},{32,6,19,18},{64,6,19,15},{32,6,8,15},{128,6,8,17},
    {32,6,0,17},{32,30},{0,25},{32,37,74,7},{128,37,74,10},{32,37,63,10},
    {32,37,62,10},{64,37,62,6},{32,37,57,6},{128,37,57,12},{32,37,46,12},{32,37,35,12},
    {32,37,30,12},{64,37,30,8},{32,37,19,8},{32,37,8,8},{32,37,0,8},{128,37,0,9},
    {32,30},{0,25},{32,36,27,89},{32,36,16,89},{32,36,12,89},{64,36,12,85},
    {32,36,11,85},{64,36,11,81},{32,36,9,81},{64,36,9,79},{32,36,8,79},{64,36,8,78},
    {32,36,4,78},{0,24},{64,2},{0,18},{1,1},{0,119},
    {1,1},{0,119},{1,1},{0,119},{1,1},{0,119},
    {1,1},{0,119}
 }},
 [3176]={layout=36,x=19,y=49,steps=165,frames=6000,mode="fly",path={
    {96,21},{32,5},{0,44},{1,1},{0,559},{16,5,7,7},
    {128,5,7,8},{16,5,10,8},{64,5,10,4},{16,5,21,4},{16,5,32,4},{128,5,32,8},
    {16,5,39,8},{64,5,39,7},{16,34},{0,23},{16,36,12,7},{16,36,23,7},
    {16,36,28,7},{128,36,28,15},{32,36,17,15},{32,36,7,15},{128,36,7,25},{16,36,8,25},
    {128,36,8,26},{16,36,9,26},{128,36,9,27},{16,36,11,27},{128,36,11,28},{16,36,12,28},
    {128,36,12,33},{16,36,13,33},{128,36,13,37},{16,36,15,37},{128,36,15,38},{16,36,16,38},
    {128,36,16,39},{16,36,17,39},{128,36,17,42},{16,36,18,42},{128,36,18,49},{16,36,19,49},
    {0,24},{64,2},{0,18},{1,1},{0,119},{1,1},
    {0,119},{1,1},{0,119},{1,1},{0,119},{1,1},
    {0,119}
 }},
 [3177]={layout=36,x=8,y=51,steps=234,frames=6000,mode="walk",path={
    {16,6,30,25},{64,6,30,18},{32,6,19,18},{64,6,19,15},{32,6,8,15},{128,6,8,17},
    {32,6,0,17},{32,30},{0,25},{32,37,74,7},{128,37,74,10},{32,37,63,10},
    {32,37,62,10},{64,37,62,6},{32,37,57,6},{128,37,57,12},{32,37,46,12},{32,37,35,12},
    {32,37,30,12},{64,37,30,8},{32,37,19,8},{32,37,8,8},{32,37,0,8},{128,37,0,9},
    {32,30},{0,25},{32,36,27,89},{32,36,16,89},{32,36,12,89},{64,36,12,78},
    {64,36,12,67},{64,36,12,57},{32,36,10,57},{64,36,10,52},{32,36,9,52},{64,36,9,51},
    {32,36,8,51},{0,24},{32,2},{0,18},{1,1},{0,119},
    {1,1},{0,119},{1,1},{0,119},{1,1},{0,119},
    {1,1},{0,119}
 }},
}
fieldRoutes[4081]=fieldRoutes[4071]
-- Each active abnormal-weather location has its own approach, followed by
-- the common cave interior. Coordinates are read from the game after each leg.
local weatherRoutes={
 [1]={town=0x873,steps=134,path={
    {96,15},{32,60},{0,35},{1,1},{0,559},{130,14,14,10},
    {34,14,4,10},{34,14,0,10},{34,8},{34,30,30,10},{34,30,20,10},{34,30,18,10},
    {130,30,18,11},{34,30,16,11},{130,30,16,13},{34,30,13,13},{0,20},{32,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{32,30,9,13},{0,25},{64,2},{0,20},{1,1},
    {0,155},{1,1},{0,230},{1,1},{0,440},{64,30,9,9},
    {34,30,8,9},{66,30,8,5},{34,30,7,5}
 }},
 [2]={town=0x873,steps=177,path={
    {96,15},{32,60},{0,35},{1,1},{0,559},{130,14,14,10},
    {34,14,4,10},{34,14,0,10},{34,8},{34,30,30,10},{34,30,21,10},{130,30,21,20},
    {130,30,21,30},{130,30,21,40},{130,30,21,42},{34,30,18,42},{130,30,18,50},{34,30,14,50},
    {66,30,14,48},{34,30,9,48},{130,30,9,50},{34,30,6,50},{66,30,6,47}
 }},
 [3]={town=0x879,steps=237,path={
    {160,10},{32,80},{0,35},{1,1},{0,559},{18,4,21,39},
    {66,4,21,29},{66,4,21,19},{66,4,21,15},{18,4,22,15},{66,4,22,5},{66,4,22,0},
    {66,8},{66,31,22,70},{34,31,16,70},{66,31,16,67},{34,31,10,67},{130,31,10,71},
    {34,31,7,71},{66,31,7,62},{34,31,6,62},{0,20},{32,2},{0,17},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {32,31,5,62},{64,31,5,52},{64,31,5,42},{64,31,5,35},{16,31,9,35},{18,31,12,35},
    {66,31,12,32},{18,31,13,32},{66,31,13,24},{18,31,15,24},{66,31,15,22},{18,31,16,22},
    {66,31,16,20},{18,31,17,20},{66,31,17,15},{18,31,18,15},{66,31,18,11},{18,31,21,11},
    {66,31,21,7}
 }},
 [4]={town=0x879,steps=264,path={
    {160,10},{32,80},{0,35},{1,1},{0,559},{18,4,21,39},
    {66,4,21,29},{66,4,21,19},{66,4,21,15},{18,4,22,15},{66,4,22,5},{66,4,22,0},
    {66,8},{66,31,22,70},{34,31,16,70},{66,31,16,67},{34,31,10,67},{130,31,10,71},
    {34,31,7,71},{66,31,7,62},{34,31,6,62},{0,20},{32,2},{0,17},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {32,31,5,62},{64,31,5,52},{64,31,5,42},{64,31,5,35},{16,31,9,35},{18,31,12,35},
    {66,31,12,32},{18,31,13,32},{66,31,13,24},{18,31,15,24},{66,31,15,22},{18,31,16,22},
    {66,31,16,20},{18,31,17,20},{66,31,17,15},{18,31,18,15},{66,31,18,11},{18,31,28,11},
    {130,31,28,16},{0,22},{4,1},{0,50},{64,31,28,7},{0,40},
    {4,1},{0,40},{18,31,32,7},{130,31,32,11},{18,31,36,11}
 }},
 [5]={town=0x879,steps=204,path={
    {160,10},{32,80},{0,35},{1,1},{0,559},{18,4,21,39},
    {66,4,21,29},{66,4,21,19},{66,4,21,12},{18,4,31,12},{18,4,39,12},{18,8},
    {18,32,5,12},{130,32,5,16},{18,32,15,16},{18,32,21,16},{66,32,21,15},{18,32,31,15},
    {18,32,41,15},{66,32,41,12},{18,32,51,12},{18,32,52,12},{66,32,52,10},{18,32,55,10},
    {130,32,55,14},{18,32,59,14}
 }},
 [6]={town=0x874,steps=129,path={
    {160,15},{32,55},{0,35},{1,1},{0,559},{130,15,16,5},
    {34,15,8,5},{66,15,8,2},{64,25},{0,180},{66,129,29,15},{34,129,21,15},
    {130,129,21,16},{34,129,18,16},{130,129,18,19},{128,25},{0,180},{130,32,65,12},
    {18,32,72,12},{66,32,72,7},{18,32,79,7}
 }},
 [7]={town=0x878,steps=183,path={
    {160,15},{32,35},{0,35},{1,1},{0,559},{130,3,22,7},
    {18,3,32,7},{18,3,39,7},{18,8},{18,34,6,7},{130,34,6,9},{18,34,16,9},
    {18,34,17,9},{0,20},{16,2},{0,17},{1,1},{0,130},
    {1,1},{0,260},{1,1},{0,210},{16,34,27,9},{18,34,34,9},
    {130,34,34,13},{18,34,44,13},{18,34,45,13},{66,34,45,11},{18,34,55,11},{18,34,57,11},
    {66,34,57,6},{34,34,47,6},{34,34,46,6},{130,34,46,7},{34,34,42,7}
 }},
 [8]={town=0x878,steps=110,path={
    {160,15},{32,35},{0,35},{1,1},{0,559},{130,3,22,8},
    {18,3,32,8},{18,3,39,8},{18,8},{18,34,9,8},{66,34,9,7}
 }},
 [9]={town=0x876,steps=278,path={
    {160,30},{32,55},{0,35},{1,1},{0,559},{34,1,13,17},
    {66,1,13,13},{34,1,3,13},{34,1,0,13},{34,8},{34,20,30,63},{34,20,28,63},
    {130,20,28,71},{34,20,20,71},{130,20,20,74},{0,20},{128,2},{0,17},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {128,20,20,79},{128,8},{128,21,20,9},{128,21,20,19},{128,21,20,29},{128,21,20,39},
    {128,21,20,49},{128,21,20,59},{32,21,16,59},{128,21,16,62},{32,21,12,62},{64,21,12,61},
    {32,21,9,61},{64,21,9,51},{64,21,9,41},{64,21,9,31},{64,21,9,29},{16,21,11,29},
    {0,20},{1,1},{0,160},{1,1},{0,280},{1,1},
    {0,400},{32,410,8,29},{64,410,8,19},{64,410,8,12},{16,410,12,12},{64,410,12,5},
    {16,410,13,5}
 }},
 [10]={town=0x871,steps=204,path={
    {160,55},{32,25},{0,35},{1,1},{0,559},{18,12,6,11},
    {66,12,6,1},{66,12,6,0},{66,8},{66,22,66,16},{34,22,56,16},{34,22,52,16},
    {66,22,52,11},{34,22,42,11},{34,22,41,11},{0,20},{32,2},{0,17},
    {1,1},{0,130},{1,1},{0,260},{1,1},{0,210},
    {32,22,31,11},{32,22,21,11},{64,22,21,1},{64,22,21,0},{64,8},{64,21,21,70},
    {64,21,21,60},{64,21,21,54},{0,20},{1,1},{0,160},{1,1},
    {0,280},{1,1},{0,400},{16,410,23,54},{128,410,23,62},{32,410,21,62},
    {128,410,21,67},{32,410,17,67}
 }},
 [11]={town=0x87c,steps=207,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{34,7,25,17},
    {130,7,25,26},{34,7,15,26},{34,7,12,26},{66,7,12,19},{34,7,11,19},{66,7,11,9},
    {66,7,11,6},{18,7,14,6},{66,7,14,4},{18,7,23,4},{0,20},{64,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{64,7,23,0},{64,8},{64,41,23,35},{32,41,13,35},{32,41,6,35},
    {64,41,6,33},{32,41,4,33},{64,41,4,23},{64,41,4,17},{16,41,9,17},{0,20},
    {1,1},{0,160},{1,1},{0,280},{1,1},{0,400},
    {16,411,19,17},{16,411,21,17},{64,411,21,11},{16,411,22,11}
 }},
 [12]={town=0x87c,steps=214,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{34,7,25,17},
    {130,7,25,26},{34,7,15,26},{34,7,12,26},{66,7,12,19},{34,7,11,19},{66,7,11,9},
    {66,7,11,6},{18,7,14,6},{66,7,14,4},{18,7,24,4},{18,7,25,4},{0,20},
    {16,2},{0,17},{1,1},{0,130},{1,1},{0,260},
    {1,1},{0,210},{16,7,29,4},{64,7,29,2},{16,7,39,2},{16,7,49,2},
    {16,7,50,2},{64,7,50,0},{64,8},{64,41,50,30},{64,41,50,20},{64,41,50,19},
    {16,41,54,19},{0,20},{1,1},{0,160},{1,1},{0,280},
    {1,1},{0,400},{128,411,54,29},{128,411,54,31},{32,411,45,31}
 }},
 [13]={town=0x87c,steps=187,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{18,7,32,17},
    {130,7,32,27},{130,7,32,30},{34,7,30,30},{130,7,30,31},{0,20},{128,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{128,7,30,39},{128,8},{128,43,30,9},{128,43,30,19},{128,43,30,29},
    {16,43,40,29},{64,43,40,28},{16,43,41,28},{64,43,41,18},{64,43,41,15},{16,43,45,15},
    {64,43,45,12},{16,43,55,12},{16,43,58,12},{64,43,58,10},{0,20},{1,1},
    {0,160},{1,1},{0,280},{1,1},{0,400},{64,52,58,6},
    {32,52,57,6}
 }},
 [14]={town=0x87c,steps=262,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{18,7,32,17},
    {130,7,32,27},{130,7,32,30},{34,7,30,30},{130,7,30,31},{0,20},{128,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{128,7,30,39},{128,8},{128,43,30,9},{128,43,30,19},{128,43,30,29},
    {128,43,30,39},{128,43,30,49},{128,43,30,59},{16,43,40,59},{16,43,50,59},{16,43,55,59},
    {64,43,55,57},{16,43,65,57},{16,43,68,57},{64,43,68,55},{0,22},{1,1},
    {0,160},{1,1},{0,280},{1,1},{0,400},{16,52,72,55},
    {64,52,72,49},{0,25},{2,1},{0,155},{1,1},{0,240},
    {1,1},{0,400},{32,43,62,49},{32,43,60,49},{64,43,60,39},{64,43,60,31},
    {16,43,62,31},{0,20},{1,1},{0,160},{1,1},{0,280},
    {1,1},{0,400},{16,52,63,31},{128,52,63,39},{16,52,67,39}
 }},
 [15]={town=0x87c,steps=284,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{18,7,32,17},
    {130,7,32,27},{130,7,32,30},{34,7,30,30},{130,7,30,31},{0,20},{128,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{128,7,30,39},{128,8},{128,43,30,9},{128,43,30,17},{16,43,31,17},
    {128,43,31,27},{128,43,31,37},{128,43,31,47},{128,43,31,57},{128,43,31,67},{128,43,31,77},
    {128,43,31,79},{128,8},{128,44,31,9},{128,44,31,19},{128,44,31,21},{16,44,32,21},
    {128,44,32,22},{16,44,33,22},{128,44,33,32},{128,44,33,34},{16,44,35,34},{128,44,35,39},
    {128,8},{128,45,35,7},{32,45,33,7},{128,45,33,15},{32,45,23,15},{32,45,17,15},
    {0,20},{1,1},{0,160},{1,1},{0,280},{1,1},
    {0,400},{16,412,19,15},{64,412,19,11},{16,412,21,11},{64,412,21,9},{16,412,23,9},
    {64,412,23,4},{16,412,26,4}
 }},
 [16]={town=0x87c,steps=272,path={
    {144,10},{16,20},{0,35},{1,1},{0,559},{18,7,32,17},
    {130,7,32,27},{130,7,32,30},{34,7,30,30},{130,7,30,31},{0,20},{128,2},
    {0,17},{1,1},{0,130},{1,1},{0,260},{1,1},
    {0,210},{128,7,30,39},{128,8},{128,43,30,9},{128,43,30,17},{16,43,31,17},
    {128,43,31,27},{128,43,31,37},{128,43,31,47},{128,43,31,57},{128,43,31,67},{128,43,31,77},
    {128,43,31,79},{128,8},{128,44,31,9},{128,44,31,19},{128,44,31,21},{16,44,32,21},
    {128,44,32,24},{16,44,42,24},{16,44,43,24},{128,44,43,34},{128,44,43,39},{128,8},
    {128,45,43,9},{128,45,43,19},{128,45,43,20},{0,20},{1,1},{0,160},
    {1,1},{0,280},{1,1},{0,400},{128,412,43,22},{32,412,33,22},
    {32,412,32,22}
 }},
}
fieldRoutes[4051]={layout=409,x=17,y=27,mode="fly",steps=0,frames=6000,weather=true,path={
    {0,20},{64,25},{0,190},{66,408,8,16},{18,408,15,16},{66,408,15,6},
    {66,408,15,2},{34,408,14,2},{64,27},{0,190},{18,409,9,4},{130,409,9,12},
    {34,409,7,12},{130,409,7,22},{130,409,7,26},{18,409,16,26},{130,409,16,27},{18,409,17,27},
    {0,22},{64,2},{0,20}
 }}
fieldRoutes[4041]={layout=413,x=9,y=27,mode="fly",steps=0,frames=9500,weather=true,path={
    {0,20},{64,25},{0,190},{64,406,9,7},{0,24},{2,1},
    {0,155},{1,1},{0,240},{1,1},{0,400},{64,407,10,8},
    {66,407,10,6},{18,407,14,6},{66,407,14,2},{64,27},{0,190},{34,413,14,4},
    {130,413,14,14},{18,413,18,14},{130,413,18,24},{130,413,18,27},{34,413,9,27},{0,22},
    {64,2},{0,20}
 }}
-- The ordinary ferry menu starts on Exit. All seven entries use a scrolling list starting at Slateport.
local function ferryMenu(save,flag,destination)
 if not flag(0x864) or flag(0x38c) then return end
 local items={}
 for j=0,29 do items[emu:read16(save+0x5d8+j*4)]=true end
 local n,index=flag(0x1d0) and 2 or 1,nil
 for _,ticket in ipairs({{275,0x8b3,0x1ae},{370,0x8e0,0x1db},{371,0x8d5,0x1af},{376,0x8d6,0x1b0}}) do
  if items[ticket[1]] and flag(ticket[2]) then
   if not flag(ticket[3]) then return end
   if destination==ticket[1] then index=n end
   n=n+1
  end
 end
 if index then return n==6 and 128 or 64,n==6 and index or n-index end
end
local function hasKeyItem(save,item)
 for j=0,29 do
  if emu:read16(save+0x5d8+j*4)==item then return true end
 end
 return false
end
-- Fly has to be the first field move on the lead. Surf and other HMs
-- used from terrain prompts can follow it without changing the menu index.
local function leadTravelMoves(surf,extra)
 if emu:read8(countAddress)==0 or emu:read16(party+86)==0 then return false end
 local pid=read(party)
 local a,b=partyGear(party,pid%24,pid~read(party+4),0)
 local fly=false
 for _,move in ipairs({a&65535,a>>16,b&65535,b>>16}) do
  if move==19 then fly=true
  elseif move==57 or move==15 or move==70 or move==148 or move==249 or move==127 or move==291 then
   if not fly then return false end
   if move==57 then surf=false end
   if move==extra then extra=nil end
  end
 end
 return fly and not surf and not extra
end
local function routeReady(id,save,flag)
 local r=fieldRoutes[id]
 if id==4061 then return false end
 if not r or not flag(0x8c0) or (r.mode~="walk" and not flag(0x86c)) then return false end
 if r.steps>0 and ((repelSteps(save) or 0)<=r.steps or emu:read8(party+84)<=35) then return false end
 if r.weather then
  local loc=emu:read16(save+0x140a)
  local w=weatherRoutes[loc]
  if not w or (loc<=8)~=(id==4051) or not flag(0x864) or not flag(w.town) then return false end
  if flag(id==4051 and 0x1bf or 0x1be) or emu:read16(save+0x140e)~=0
    or emu:read16(save+0x140c)+w.steps>=999 then return false end
  if (repelSteps(save) or 0)<=math.min(w.steps,249) or emu:read8(party+84)<=35 then return false end
  if loc==4 and emu:read16(save+0x496)~=259 then return false end
  if loc==5 and not flag(0x3e9) then return false end
  if loc==7 and (not flag(0x3c6) or emu:read16(save+0x147e)==0) then return false end
  if loc==9 and emu:read16(save+0x152e)==0 then return false end
  local surf=loc==1 or loc==3 or loc==4 or loc==7 or loc>=9
  if (surf and not flag(0x86b)) or (loc==1 and not flag(0x86e)) or (loc>=9 and not flag(0x86d)) then return false end
  return leadTravelMoves(surf,loc==1 and 127 or loc>=9 and 291 or nil)
 end
 if id>=4011 and id<=4031 then
  local i=(id-4011)//10
  if not flag(0xe4) or not flag(0x8b0+i) or flag(0x3a7+i) or flag(0x1bb+i) then return false end
  if i==0 then return flag(0x872) and hasKeyItem(save,279) and leadTravelMoves() end
  if i==1 then return flag(0x871) and flag(0x86b) and leadTravelMoves(true) end
  return true
 end
 if r.ticket then
  if not ferryMenu(save,flag,r.ticket) then return false end
  if id==1511 then return not flag(0x1c7) and not flag(0x1ca) end
  if id==2491 then return not flag(0x91) and not flag(0x1dd) end
  if id==2501 then return not flag(0x92) and not flag(0x1dc) end
  if id==4101 then return not flag(0x1ac) and not flag(0x1ad) and not flag(0x8d4) and emu:read16(save+0x1406)==0 end
  return not flag(0x1c8) and not flag(0x1c9) and (emu:read16(save+0x1546)~=0)==(id==4071)
 end
 if id==1851 then
  return flag(0x8a8) and not flag(0x1c6) and not flag(0x34a) and emu:read16(save+0x496)==268
 end
 if id==1011 or id==1012 then
  return flag(0x86b) and flag(0x335) and flag(0x336) and flag(0x39c)
    and not flag(0x1c4+id-1011) and not flag(0x3d1+id-1011)
 end
 if id>=3171 and id<=3177 then
  local hidden=({0x3dd,0x3de,0x3d6,0x3d9,0x3da,0x3db,0x3dc})[id-3170]
  if not flag(0x11d) or flag(hidden) then return false end
  if r.mode=="walk" then return emu:read16(save+0x1484)>0 end
  return flag(0x87a)
 end
 if id==1521 or id==1551 or id==1581 then
  return flag(0x86f) and emu:read16(save+0x1542)==5 and emu:read8(countAddress)<6
 end
 return false
end
local function towerEntry()
 local _,layout,x,y=overworld()
 if layout~=322 or x~=6 or y~=13 then return 1 end
 if emu:read8(jp and 0x2037230 or 0x2037590)&2==0 then return 2 end
 if (repelSteps(read(block1)) or 0)<177 then return 3 end
 if emu:read8(party+84)<40 then return 4 end
 return 0
end
local function paintingRoute(site,segment)
 local climb=speciesId==406 and site==1 and segment==2
 local _,layout,x,y=overworld()
 if prefix~=0x455042 or emu:read8(0x080000bc)~=0 or (not climb and (layout~=105 or x~=23 or y~=2)) or slot<1 then return end
 local save=read(block1)
 local function flag(id) return emu:read8(save+0x1270+(id>>3))&(1<<(id&7))~=0 end
 local id=speciesId*10+site
 local r=fieldRoutes[id]
 if not r and (not flag(0x8c0) or not flag(0x86c)) then return end
 local voltorb=speciesId==100
 local wynaut=speciesId==360
 local fossil=speciesId==388 or speciesId==390
 if r then
  if climb then
   if towerEntry()~=0 then return end
  elseif not routeReady(id,save,flag) or left<r.frames then return end
 elseif fossil then
  if not flag(0x879) or not fossilReady(save,speciesId) then return end
 elseif voltorb then
  if not voltorbReady(save,site) then return end

 elseif wynaut then
  if not flag(0x872) or flag(0x10a) then return end
 elseif speciesId~=398 or not flag(0x87c) or flag(0x3c8) or flag(0x12a) then return end
 if not climb and (not r or r.mode~="walk") then
  if not leadTravelMoves() or pokemon(party)=="-" then return end
 end
 local path={}
 if not climb then for _,p in ipairs(hallExit) do path[#path+1]=p end end
 if not climb and (not r or r.mode~="walk") then
  for _,p in ipairs({{8,1,6,23,25},{0,29},{1,1},{0,79},{1,1},{0,29},{128,1},{0,9},{1,1},{0,119}}) do path[#path+1]=p end
 end
 local route=r and r.path or voltorb and {
  -- Mauville, Surf under Cycling Road, unlocked door, blue then green.
  {160,15},{32,35},{0,35},{1,1},{0,559},
  {130,3,22,9},{18,3,27,9},{130,3,27,16},{34,3,16,16},{130,72},
  {0,20},{34,26,12,4},{130,26,12,19},{0,20},{1,1},
  {0,130},{1,1},{0,260},{1,1},{0,210},
  {128,26,12,22},{16,26,23,22},{128,26,23,25},{16,26,31,25},{16,26,35,25},
  {0,25},{64,28},{0,180},{64,110},{0,180},
  {32,185,30,34},{128,185,30,38},{0,64},{64,185,30,36},{32,185,18,36},
  {0,64},{128,185,18,37},{32,185,12,37},{32,185,4,37},{64,185,4,29},
  {16,185,5,29},{64,185,5,27},{16,185,12,27},{64,185,12,26},{16,185,15,26},
  {64,185,15,24}
 } or wynaut and {
  -- Lavaridge. Walk around the NPC west of the landing tile.
  {32,64},{0,11},{1,1},{0,559},
  {130,13,9,8},{34,13,6,8},{66,13,6,7},{34,13,5,7},{0,20},
  {1,1},{0,129},{1,1},{0,129},{1,1},{0,129},
  {1,1},{0,139},{1,1},{0,129},{1,1},{0,119}
 } or fossil and {
  -- Lilycove to Rustboro. Enter the east door, closest to the stairs.
  {160,10},{32,80},{1,1},{0,559},
  {18,4,20,39},{66,4,20,22},{34,4,12,22},{66,4,12,16},{64,25},{0,170},
  {64,92,6,6},{16,92,14,6},{64,92,14,2},{64,24},{0,170},
  {32,93,13,2},{128,93,13,8},{0,20},{16,2},{0,18},
  {1,1},{0,149},{1,1},{0,149}
 } or {
  {144,10},{16,20},{1,1},{0,559},
  {34,7,21,17},{66,7,21,11},{34,7,19,11},{64,25},{0,170},
  {64,327,3,3},{0,20},{16,2},{0,18},{1,1},{0,119},{1,1},{0,119},{1,1},{0,119}
 }
 local function append(steps)
  for _,step in ipairs(steps) do path[#path+1]=step end
 end
 if r and r.ticket then
  local direction,presses=ferryMenu(save,flag,r.ticket)
  if not direction then return end
  append({
    {32,6,12,25},{32,6,8,25},{128,6,8,33},{16,6,12,33},{64,28},{0,175},
    {64,88,11,11},{32,88,8,11},{0,22},{64,2},{0,17},{1,1},
    {0,125},{1,1},{0,280},{1,1},{0,125},{1,1},
    {0,175}
  })
  for j=1,presses do append({{direction,1},{0,15}}) end
  append({{1,1},{0,145},{1,1},{0,560},{0,1,r.arrival[1],r.arrival[2],r.arrival[3]}})
 end
 if r and r.weather then append(weatherRoutes[emu:read16(save+0x140a)].path) end
 append(route)
 if not jp and (wynaut or fossil) then
  local lang=code>>24
  local more=fossil and 1 or lang==70 and 3 or (lang==83 or lang==73) and 1 or 2
  for j=1,more do append({{1,1},{0,156}}) end
 end
 if not jp and (id==1551 or id==1521 or id==1581) then append({{1,1},{0,230}}) end
 local vx,vy
 if voltorb then
  if site==1 then
   vx,vy=25,19
   append({{32,185,13,24},{64,185,13,19},{16,185,25,19},{0,25},{64,2},{0,18}})
  else
   append({{16,185,16,24},{64,185,16,23},{0,24},{64,2},{0,20}})
   -- Escape Rope covers the second blue switch until collected.
   if not flag(0x434) then
    append({{1,1},{0,280},{1,1},{0,150},{1,1},{0,150}})
   end
   append({{64,185,16,22},{0,64},{32,185,12,22},{64,185,12,19},
           {32,185,11,19},{64,185,11,18},{32,185,4,18}})
   if site==2 then
    vx,vy=6,12
    append({{64,185,4,12},{16,185,6,12},{0,24},{64,2},{0,20}})
   else
    vx,vy=13,9
    append({{64,185,4,9},{64,185,4,3},{16,185,9,3},{64,185,9,2},
            {16,185,14,2},{128,185,14,9},{32,185,13,9},{0,24},{128,2},{0,20}})
   end
  end
 end
 local i,t=1,0
 local function routeFailure(reason)
  left=reason
  finish(-22)
  if stage==-22 and emu.pilotPause then emu:pilotPause() end
 end
 local expiry=r and r.weather and -1 or nil
 return function()
  local _,l,u,v=overworld()
  -- During the Sky Pillar floor transition the save block is relocated.
  -- Only a scheduled neutral frame may pass without valid map data.
  if id==4061 and l==255 and path[i] and path[i][1]==0 and t<path[i][2] then
   emu:setKeys(0) t=t+1 return
  end
  if id==4011 and l==392 then l=27 end -- Route 111 with or without Mirage Tower
  local remaining=distance(seed(),target)
  if remaining>left or remaining<3 then routeFailure(10001) return end
  if ids()~=owner then routeFailure(10002) return end
  left=remaining
  -- Some long approaches exhaust Max Repel in the final, encounter-free room.
  -- Acknowledge only the observed expiry, never send an extra key on the way.
  if expiry and l==r.layout and (expiry>=0 or (path[i] and path[i][2]==l and not repelSteps(read(block1)))) then
   expiry=expiry+1
   emu:setKeys(expiry==115 and 2 or 0)
   if expiry>=155 then expiry=nil end
   return
  end
  while path[i] do
   local p=path[i]
   if p[4] and p[5]==nil then
    if l~=p[2] or t>200 then routeFailure(id==4061 and p[2]==16 and l~=16 and 10005 or i) return end
    if u~=p[3] or v~=p[4] then
     if (p[1]&32~=0 and (v~=p[4] or u<p[3])) or (p[1]&192~=0 and u~=p[3]) then routeFailure(i) return end
     emu:setKeys(p[1]) t=t+1 return
    end
   elseif t<p[2] then
    if p[5] and t==0 and (l~=p[3] or u~=p[4] or v~=p[5]) then routeFailure(i) return end
    emu:setKeys(p[1]) t=t+1 return
   end
   i,t=i+1,0
  end
  emu:setKeys(0)
  if l~=(voltorb and 185 or r and r.layout or wynaut and 13 or fossil and 93 or 327) or u~=(voltorb and vx or r and r.x or wynaut and 5 or fossil and 13 or 3) or v~=(voltorb and vy or r and r.y or wynaut and 7 or fossil and 8 or 3) or emu:read8(countAddress)~=slot then routeFailure(i) return end
  if id==1511 then
   -- Never confirm in empty grass if the chase diverged.
   local mew=jp and 0x02037014 or 0x02037374
   if emu:read8(mew+8)~=1 or emu:read8(mew+9)~=57 or emu:read8(mew+10)~=26
     or emu:read16(mew+16)~=25 or emu:read16(mew+18)~=14 then routeFailure(i) return end
  end
  delivery=nil
  start=emu:saveStateBuffer(0)
  if not start then finish(-3) return end
  origin=seed()
  stage=8
 end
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
    elseif not rs and not start and k==23 then beginSeedBot(a,b==1 and not frlg,c)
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
    elseif not start and (k==7 or k==8 or k==31) then
     fieldKind=nil
     origin,target,owner,n=seed(),a,b,0
     source,method,key,speciesId=math.floor(d/10000),math.floor(d/1000)%10,d%1000,c
     slot=emu:read8(countAddress)
     previousPid=nil
     if source==2 then previousPid=read(enemy) end
     if ids()~=owner or not trainerReady(owner) or (k~=8 and (not offset or offset< -1 or offset>1024 or (button and distance(origin,target)>button) or distance(origin,target)<=offset)) or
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
      if not start then finish(-3)
      elseif k==31 then
       local r=fieldRoutes[speciesId*10+(specie or 1)]
       local minimum=r and r.frames or speciesId==100 and (specie==3 and 7500 or specie==2 and 7000 or 6000) or speciesId==360 and 2600 or speciesId==398 and 3000 or 4500
       delivery=(source==1 or source==2 and (r or speciesId==100)) and key==((speciesId==250 or speciesId==404 or speciesId==405) and 64 or 1) and left>=minimum and paintingRoute(specie or 1,job)
       if delivery then left=distance(origin,target) stage=31 else finish(speciesId==406 and -26 or -21) end
      else stage=8 end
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
 elseif stage==31 and prior==31 then delivery()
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
   if frlg and (stage==23 or (stage==24 and advances()<16)) then pair=0 end
   -- Reserve 65536 for a confirmed TID 00000. Zero means not generated.
   if stage<0 and frlg then trackSeed() end
   local preliminary=rs and (trainerReady(pair) and 1 or 0) or (namedTid==0 and 65536 or namedTid or 0)
   -- Existing mGBA binaries boost phase 8. Reserve -31 in the attempt
   -- field so the desktop can distinguish travel from waiting for input.
   f:write(string.format("%d %d %d %d %d %d %d %d\n",emu:currentFrame(),advances(),seed(),preliminary,pair,stage==31 and 8 or stage,stage==31 and -31 or attempt,left))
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
     -- The Safari trainer can face a wild Pok茅mon without sending out a lead.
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
    -- Pok茅mon Tower ghost, only the tracker masks it. RNG tools need the raw row.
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
    local sb=read(block1)
    if sb>=0x02000000 and sb<0x0203ce00 then
     local function flag(i) return (emu:read8(sb+0x1270+(i>>3))>>(i&7))&1 end
     if prefix==0x455042 and emu:read8(0x080000bc)==0 then f:write("tower-entry "..towerEntry().."\n") end
     if prefix==0x455042 then f:write("painting-repel "..(repelSteps(sb) or 0).."\n") end
     if prefix==0x455042 and emu:read8(0x080000bc)==0 then
      for site=1,3 do
       if flag(0x1c0+site)==1 then f:write("voltorb-gone "..site.."\n")
       elseif voltorbReady(sb,site) then f:write("voltorb-ready "..site.."\n") end
      end
     end
     if prefix==0x455042 and emu:read8(0x080000bc)==0 then
      local function has(i) return flag(i)==1 end
      local loc=emu:read16(sb+0x140a)
      if weatherRoutes[loc] then f:write("weather-route "..loc.." "..emu:read16(sb+0x140c).."\n") end
      for id,r in pairs(fieldRoutes) do
       if routeReady(id,sb,has) then f:write("travel "..id.."\n") end
      end
     end
     f:write("emerald-progress "..flag(0x87b).." "..flag(0x11d).."\n")
    end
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
   if not start and emu.pilotPause then
    local path=dir.."read-pause"
    local request=io.open(path,"r")
    if request then
     request:close()
     if os.remove(path) then emu:pilotPause() end
    end
   end
  end
 end
end
callbacks:add("frame",update)
