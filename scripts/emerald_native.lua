-- Loaded in the native mGBA scripting window. The launcher supplies pilotDir.
local dir = assert(pilotDir)
local function read(a) return emu:read32(a) % 4294967296 end
local jp=read(0x080000ac)==0x4a455042
local party=jp and 0x02024190 or 0x020244ec
local function seed() return read(jp and 0x03005AE0 or 0x03005D80) end
local function tid() return emu:read16(0x02020000) end
local function ids()
 local a=read(jp and 0x03005AF0 or 0x03005D90)
 if a>=0x02000000 and a<0x0203fff2 then return emu:read16(a+10)+65536*emu:read16(a+12) end
 return 0
end
local function distance(x,y)
 local n,p,m,b=0,1,0x41c64e6d,0x6073
 for _=1,32 do
  if x==y then break end
  if math.floor(x/p)%2~=math.floor(y/p)%2 then
   x=(x*m+b)%4294967296
   n=n+p
  end
  b=(b*(m+1))%4294967296
  m=(m*m)%4294967296
  p=p*2
 end
 return n
end
local stage,n,trial,start,attempt,old,t,s,left,miss,clock=0,0,nil,nil,0,0,0,0,0,0,0
local function finish(r)
 emu:setKeys(0)
 if r<0 and start and not emu:loadStateBuffer(start,0) then r=-3 end
 stage,start,trial=r,nil,nil
end
-- The monitor observes one manual trigger. It never injects keys or restores state.
local origin,target,owner,press
local function nextSeed(v) return (v*0x41c64e6d+0x6073)%4294967296 end
local function personality(v)
 local a=nextSeed(v)
 return math.floor(a/65536)+math.floor(nextSeed(a)/65536)*65536
end
-- Gen III party substructures, in PID order (PokeLua).
local source,speciesId,method,key,slot,previousPid
local function encounter()
 if source==3 then
  local base=read(jp and 0x03005aec or 0x03005d8c)
  if base<0x02000000 or base>0x0203ce00 then return end
  local addr=base+0x31dc
  if emu:read8(addr+0x13)~=1 or emu:read16(addr+8)~=speciesId then return end
  return read(addr+4),read(addr)&0x3fffffff
 end
 if source==1 and emu:read8(party-3)~=slot+1 then return end
 local addr=source==1 and party+100*slot or (jp and 0x020243e8 or 0x02024744)
 local pid=read(addr)
 if previousPid==pid then return end
 local order=pid%24
 local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
 local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local mask=pid ~ read(addr+4)
 local species=(read(addr+32+growth*12) ~ mask)&65535
 if species~=speciesId then return end
 return pid,(read(addr+36+misc*12) ~ mask)&0x3fffffff
end
local function expectedIV(v)
 local x=nextSeed(nextSeed(nextSeed(v)))
 local y=nextSeed(x)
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
local function observe()
 if stage==13 then origin=seed() return end
 n=n+1
 local pid,iv=encounter()
 if pid then
  local v=origin
  for offset=0,1024 do
   if personality(v)==pid and expectedIV(v)==iv then
    local log=io.open(dir.."offsets.tsv","a")
    if not log then stage=-6 return end
    log:write(string.format("%08X\t%d\t%d\t%d\t%d\t%d\t%d\t%08X\t%08X\t%d\n",
     read(0x080000ac),emu:read8(0x080000bc),speciesId,source,method,key,pressFrame,origin,pid,offset))
    log:close()
    stage,left=12,offset
    return
   end
   v=nextSeed(v)
  end
 end
 if n>600 then stage=-5 end
end
local function staticStep()
 n=n+1
 emu:setKeys(0)
 if stage==8 then
  left=distance(seed(),press)
  if left==0 then emu:setKeys(key) stage,n=10,0
  elseif left>1000000 or n>1001000 then finish(-1) end
 else
  local pid,iv=encounter()
  if pid then finish(pid==personality(target) and iv==expectedIV(target) and 11 or -1)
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
 local iv=(read(addr+36+misc*12) ~ mask)&0x3fffffff
 local function stat(offset) return emu:read16(addr+offset) end
 return string.format("%d %d %d %d %d %d %d %d %d %d",species,pid,level,iv,
  stat(88),stat(90),stat(92),stat(96),stat(98),stat(94))
end
-- Append tracker snapshots only while the panel is open.
local attacks={1,1,2,3,2,3,0,0,0,0,0,0,2,3,1,1,3,2,2,3,1,1,3,2}
local function member(addr,battle)
 local row=pokemon(addr)
 if row=="-" then return row end
 local pid=read(addr)
 local mask=pid ~ read(addr+4)
 local order=pid%24
 local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
 local flags=read(addr+36+misc*12) ~ mask
 if flags&0x40000000~=0 then return "-" end
 local base=addr+32+attacks[order+1]*12
 local a,b,pp=read(base)~mask,read(base+4)~mask,read(base+8)~mask
 local hp=emu:read16(addr+86)
 if battle and emu:read16(battle)==tonumber(row:match("^%d+")) then
  hp=emu:read16(battle+0x28)
  a,b,pp=read(battle+12),read(battle+16),read(battle+0x24)
 end
 return row..string.format(" %d %d %d %d %d %d %d %d %d %d",hp,
  (flags>>31)&1,a&65535,pp&255,(a>>16)&65535,(pp>>8)&255,
  b&65535,(pp>>16)&255,(b>>16)&65535,(pp>>24)&255)
end
local tracking,check=false,0
-- Limit host I/O in fast-forward. Never skip an active search frame.
local nextPoll,nextCommand=0,0
local hint,replay,resume
local function update()
 clock=clock+1
 local now=os.clock()
 local poll=clock%4==1
 if not poll and not start and stage~=13 and stage~=14 then return end
 if read(0x080000ac)%16777216~=0x455042 then return end
 local prior=stage
 if poll and (not start or (stage~=1 and stage~=5) or now>=nextCommand) then
  nextCommand=now+0.02
  if hint and stage==1 then
   local candidate=io.open(hint..".hit","r")
   if candidate then
    local wait=candidate:read("*n")
    candidate:close()
    os.remove(hint..".hit")
    hint=nil
    if wait and wait>=attempt and wait<300000 and emu:loadStateBuffer(start,0) then
     replay,resume=wait,trial
     emu:setKeys(0)
    end
   end
  end
  local f=io.open(dir.."request","r")
  if f then
   local k,a,b,c,d,offset=f:read("*n","*n","*n","*n","*n","*n")
   f:close()
   if d and os.remove(dir.."request") then
    if stage==13 or stage==14 then
     if k==9 then stage=-2 end
    elseif k==9 then if start then finish(-2) else stage=-2 end
    elseif not start and (k==7 or k==8) then
     origin,target,owner,n=seed(),a,b,0
     source,method,key,speciesId=math.floor(d/10000),math.floor(d/1000)%10,d%1000,c
     slot=emu:read8(party-3)
     previousPid=nil
     if source==2 then previousPid=read(jp and 0x020243e8 or 0x02024744) end
     if ids()~=owner or owner==0 or (k==7 and (not offset or offset<0 or offset>1024 or distance(origin,target)>1000000 or distance(origin,target)<=offset)) or
        source<1 or source>3 or (method~=1 and method~=4) or
        (source==1 and slot>=6) or (source==3 and encounter()) then stage=-4
     elseif k==8 then
      stage,released=13,(emu:getKeys()&key)==0
     else
      press=target
      for i=1,offset do press=((press-0x6073)*0xeeb9eb65)%4294967296 end
      left=distance(origin,press)
      start=emu:saveStateBuffer(0)
      if start then stage=8 else stage=-3 end
     end
    elseif jp and not start and (k==1 or k==3) then
     start=emu:saveStateBuffer(0)
     t,s,attempt,miss=a,b,0,0
     hint,replay,resume=nil,nil,nil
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
     elseif k==1 then stage=1 begin()
     else
      left=c-distance(t,seed())-d
      if t~=tid() or ids()~=0 or left<0 or left>1000000 then finish(-1)
      else stage=3 end
     end
    end
   end
  end
 end
 if stage==13 or stage==14 then observe()
 elseif (stage==8 or stage==10) and stage==prior then staticStep()
 elseif stage==1 and replay then
  if replay==0 then replay=nil begin() else replay=replay-1 end
 elseif stage==1 and prior==1 then
  n=n+1
  emu:setKeys(0)
  local v=seed()
  local seen=v==tid() and old~=v
  old=v
  if seen and (v==t or t==65536) then finish(2)
  elseif seen or n>=48 then
   if resume then trial,resume=resume,nil end
   miss=seen and 0 or miss+1
   if miss>=3 or attempt>=300000 or not emu:loadStateBuffer(trial,0) then finish(-1)
   else stage=5 end
  end
 elseif stage==5 and prior==5 then stage=1 begin()
 elseif stage==3 then
  if left==0 then emu:setKeys(1) stage,n=6,0 else left=left-1 end
 elseif stage==6 and prior==6 then
  emu:setKeys(0)
  n=n+1
  if n>=301 then finish(ids()==t+s*65536 and ids()~=0 and 4 or -1) end
 end
 if (poll and now>=nextPoll) or (stage~=prior and (not start or stage>=7 or stage==6 or prior==0 or prior==2 or prior==4 or prior<0)) then
  nextPoll=now+0.06
  local f=io.open(dir.."frame","w")
  if f then
   f:write(string.format("%d %d %d %d %d %d %d %d\n",emu:currentFrame(),read(jp and 0x02024664 or 0x020249c0),seed(),tid(),ids(),stage,attempt,left))
   if stage==1 or stage==5 then f:close() return end
   local count=emu:read8(party-3)
   local ours=count>0 and count<=6 and pokemon(party+100*(count-1)) or "-"
   f:write(ours.."|"..pokemon(jp and 0x020243e8 or 0x02024744).."\n")
   if now>=check then
    check=now+0.3
    local flag=io.open(dir.."team","r")
    tracking=flag~=nil
    if flag then flag:close() end
   end
   if tracking then
    -- Ironmon Tracker Emerald map. Japanese EWRAM battle block starts 0x35c earlier.
    local mons=party-0x468
    local battlers=emu:read8(mons-24)
    local own,foe=-1,-1
    if (battlers==2 or battlers==4) and emu:read8(party-0x1b2)==0 and emu:read16(mons)>0 then
     own,foe=emu:read16(mons-22),emu:read16(mons-20)
    end
    for i=0,5 do f:write((count<=6 and i<count and member(party+i*100,i==own and mons) or "-").."\n") end
    local enemy=party+600
    local opponent=foe>=0 and foe<6 and emu:read16(mons+88)>0 and member(enemy+100*foe,mons+88) or "-"
    local save=read(jp and 0x03005aec or 0x03005d8c)
    local badges=save>=0x02000000 and save<0x0203ec80 and (emu:read16(save+0x137c)>>7)&255 or 0
    f:write(opponent.."\n"..own.." "..badges.."\n")
   end
   f:close()
  end
 end
end
callbacks:add("frame",update)
