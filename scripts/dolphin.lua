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
end
local function member(pidAddress)
 local addr=(pidAddress-(xd and 0x28 or 4))&0x1ffffff
 if addr<0x1000 or addr>0x17ffe00 then return "-" end
 local function word(off) return ReadValue16(addr+off) end
 local function byte(off) return ReadValue8(addr+off) end
 local species,level=word(0),byte(xd and 0x11 or 0x60)
 if species<1 or species>411 or level==0 or level>100 then return "-" end
 if xd and byte(0x1d)&128~=0 or not xd and byte(0xcb)~=0 then return "-" end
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
 row[21],row[22]=word(xd and 2 or 0x88),byte(xd and 0x13 or 0xca)&15
 row[23]=row[2]%25
 for i=0,5 do row[24+i]=math.min(255,word((xd and 0x9c or 0x98)+2*i)) end
 row[30]=u32(addr+(xd and 0x24 or 0x14))
 row[31]=math.min(255,word(xd and 0x06 or 0xb0))
 return table.concat(row," ")
end
-- PlayerBag3Colosseum / PlayerBag3XD, relative to trainer ID, not PID.
local heals={[14]=0,[15]=0,[16]=0,[17]=0,[18]=0,[23]=0,[32]=0,[34]=0,[35]=0,[36]=0,[37]=0,[38]=0,
 [133]=0,[134]=0,[135]=0,[136]=0,[137]=0,[138]=0,[140]=0,[141]=0,[13]=20,[19]=-8,[20]=-8,[21]=200,[22]=50,[26]=50,[27]=60,[28]=80,
 [29]=100,[30]=50,[31]=200,[44]=20,[139]=10,[142]=30,[143]=-1,[144]=-1,[145]=-1,[146]=-1,[147]=-1}
local function supplies(id)
 if not id then return "","" end
 local pouch=id+(xd and 0x49c or 0x754)
 local wallet=id+(xd and 0x8b8 or 0xa58)
 local money,coupons=u32(wallet),u32(wallet+4)
 local total=not xd and u32(wallet+8) or 0
 if money>9999999 or coupons>9999999 or total>99999999 then return "","" end
 local stats="stats "..money.." "..coupons..(xd and "" or " "..total).."\n"
 local items,seen={},{}
 local function scan(start,count,limit)
  for slot=0,count-1 do
   local at=start+4*slot
   local item,qty=ReadValue16(at),ReadValue16(at+2)
   if heals[item] and qty>0 then
    if seen[item] or qty>limit then return false end
    seen[item]=true
    items[#items+1]=item.." "..qty.." "..heals[item]
   end
  end
  return true
 end
 if not scan(pouch,xd and 30 or 20,xd and 999 or 99)
  or not scan(pouch+(xd and 0x264 or 0x23c),46,999) then return "",stats end
 return " "..#items..(#items>0 and " "..table.concat(items," ") or ""),stats
end
local phase,remaining,goal,press,steps,rollback,active=0,0,nil,nil,0,nil,false
local kind,desiredPid,desiredIvs,desiredSpecies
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
local probe,before,origin,tries,retry,measured,skipped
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
local function restore(again)
 retry=again
 ReleaseButton("A")
 phase,steps=7,0
 LoadState(false,rollback)
end
function onStateSaved()
 if phase==1 then phase=3 end
end
function onStateLoaded()
 if phase==7 then
  if retry then phase,steps,retry=3,0,false
  else
   phase,active=skipped and -8 or -1,false
   if kind==16 then remaining=measured or 0 end
  end
 end
end
local function control(seed,trainer)
 if tick%6==1 or active then
  local path=dir.."/request"
  local f=io.open(path,"r")
  if f then
   local k,t,s,target,offset,adjust,button,dex=f:read("*n","*n","*n","*n","*n","*n","*n","*n")
   f:close()
   if offset and os.remove(path) then
    if k==9 and not active then phase=-2
    elseif k==9 and active and phase~=7 then
     if phase==1 then phase,active=-2,false else restore() end
    elseif k==23 and not active then
     -- Same request order as mGBA: seed, PID, packed IVs, trainer, offset, key, species.
     skipped=false
     kind,desiredPid,desiredIvs,desiredSpecies=k,s,target,dex
     if not dex or dex<1 or dex>411 or offset~=trainer or button~=1 or adjust<0 or adjust>10000
        or checkTeam(party) or checkTeam(map[3]) then phase=-4
     else
      press=t
      for i=1,adjust do press=((press-0x269ec3)*0xb9b33155)&0xffffffff end
      remaining=distance(seed,press)
      if remaining>1000000 then phase=-4
      else
       phase,active,steps=1,true,0
       rollback="Pilot-"..dir:match("(%x+)$")..".sav"
       SaveState(false,rollback)
      end
     end
    elseif k==16 and not active then
     kind,origin,tries,measured,skipped=k,target,0,nil,false
     local one=nextSeed(target)
     goal=t|(s<<16)
     press=target
     if offset<0 or offset>10000 or goal==0 or (one>>16)~=t or (nextSeed(one)>>16)~=s then
      phase=-4
     else
      probe=offset==0 and not xd
      if probe then press=seed end
      for i=1,offset do press=((press-0x269ec3)*0xb9b33155)&0xffffffff end
      remaining=distance(seed,press)
      if remaining>1000000 then phase=-4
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
 if phase==3 then
  if kind==16 and probe then press,probe=seed,false end
  remaining=distance(seed,press)
  if remaining==0 then
   before=trainer
   PressButton("A") phase,steps=6,0
  elseif remaining>1000000 or steps>1001000 then
   skipped=kind==16
   restore()
  end
 elseif phase==6 then
  if steps==1 then ReleaseButton("A") end
  if kind==23 and (checkTeam(party) or checkTeam(map[3])) then phase,active=11,false
  elseif kind==16 and trainer~=0 and trainer~=before and party then
   if trainer==goal then
    remaining,phase,active=measure(trainer) or 0,4,false
   elseif not xd then
    local delta=measure(trainer)
    if delta then
     measured=delta
     local aim=origin
     for i=1,delta do aim=((aim-0x269ec3)*0xb9b33155)&0xffffffff end
     tries=tries+1
     local again=tries<=3 and aim~=press
     press=aim
     restore(again)
    elseif steps>600 then restore() end
   elseif steps>600 then restore() end
  elseif steps>600 then restore() end
 elseif (phase==1 or phase==7) and steps>1200 then phase,active=-3,false end
end
function onScriptCancel()
 if map then
  if active then ReleaseButton("A") end
  os.remove(dir.."/frame")
 end
end
function onScriptUpdate()
 if not map then return end
 tick=tick+1
 if tick%6~=1 and not active then return end
 local ptr,seed=u32(map[2]),u32(map[1])
 local step=distance(past,seed)
 rolls=step>1000000 and 0 or rolls+step
 past=seed
 local trainer=0
 party=nil
 if ptr>=0x80000000 and ptr<0x81800000 then
  local addr=(ptr+(xd and (0x15c+map[4]) or 0x7ffe42e0))&0x1ffffff
  if addr>0x1000 and addr<0x17ff000 then
   trainer=u32(addr)
   party=addr+(xd and 0x2c or 8)
  end
 end
 local old=phase
 control(seed,trainer)
 if tick%6~=1 and old==phase then return end
 local path=dir.."/frame"
 local file=io.open(path,"w")
 if not file then return end
 local shown=phase
 if kind==23 and active then shown=phase==6 and 10 or 8 end
 file:write(string.format("%08X %d %d %s %d %d\n%d\n",seed,GetFrameCount(),rolls,code,shown,remaining,trainer))
 local hasTeam=false
 for i=0,5 do
  local row=party and member(party+i*stride) or "-"
  if row~="-" then hasTeam=true end
  file:write(row.."\n")
 end
 local bag,stats=supplies(hasTeam and party-(xd and 0x2c or 8) or nil)
 file:write((party and member(map[3]) or "-").."\n-1 -1"..bag.."\n"..stats)
 file:close()
end
