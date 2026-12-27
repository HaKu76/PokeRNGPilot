-- Offline integration test for the PRP "cube-field" snapshot. The mock
-- implements Dolphin's big-endian reads, never opens a ROM or a memory card.
-- Absolute battle addresses below come from tests/tracker_gc_opponent.py.
local games={
 GC6J={0x75e088,0x466c78,0x45e718,0x45f234,0x45fa2c,0x464360},
 GC6E={0x7efdcc,0x47b5d8,0x473038,0x473b54,0x47434c,0x478c90},
 GXXJ={0x4c8be8,0x4c8dee,0x485bb8,0x486534,0x487734,0x4c5b28},
 GXXE={0x4eb6f8,0x4eb90e,0x4a8698,0x4a9014,0x4aa214,0x4e8610},
}
local function numbers(s)
 local t={}
 for n in s:gmatch("%d+") do t[#t+1]=tonumber(n) end
 return t
end
for _,code in ipairs{"GC6J","GC6E","GXXJ","GXXE"} do
 local pointer,mode,trainer,roster,field,seed=table.unpack(games[code])
 local xd=code:sub(1,3)=="GXX"
 local offset=xd and 0x6ef0 or 0x5230
 local stride,copySize,laneSize=xd and 0xc4 or 0x138,xd and 0x300 or 0x154,xd and 0x894 or 0x6e0
 local pid,hp,stats,moves=xd and 0x28 or 4,xd and 4 or 0x8a,xd and 0x90 or 0x8c,xd and 0x80 or 0x78
 local status,turns,attrs=xd and 0x16 or 0x64,xd and 0x18 or 0x68,xd and 0x808 or 0x65c
 local invalid=xd and 0x1d or 0xcd
 local bank=0x80000000
 local id=xd and (code=="GXXJ" and 0x40015c or 0x40016c) or 0x3e42e0
 local memory,out,frame={},nil,0
 local function put(a,v,n)
  for i=(n or 2)-1,0,-1 do memory[a+i]=v&255 v=v>>8 end
 end
 local function int(a,v)put(a,v,4)end
 local function byte(a,v)put(a,v,1)end
 local function read(n)
  return function(a)
   assert(a>=0x1000 and a+n<=0x1800000,code.." out-of-range read "..a)
   local v=0
   for i=0,n-1 do v=(v<<8)|(memory[a+i] or 0) end
   return v
  end
 end
 local env=setmetatable({
  ReadValue8=read(1),ReadValue16=read(2),ReadValue32=read(4),
  GetGameID=function()return code end,GetFrameCount=function()return frame end,
  os={getenv=function(k)return ({PRP_CODE=code,PRP_SESSION="fixture"})[k] end},
  io={open=function(path,how)
   if how~="w" then return nil end
   assert(path=="fixture/frame" and not out)
   out=""
   return {write=function(_,s)out=out..s end,close=function()end}
  end},
 },{__index=_G})
 local function sample()
  out=nil
  for _=1,6 do frame=frame+1 env.onScriptUpdate() end
  assert(out and out:find(code,1,true),code)
  local line=out:match("\ncube%-field ([^\n]+)\n")
  if not line then return {} end
  local lanes={}
  for s in line:gmatch("[^|]+") do
   if s=="-" then lanes[#lanes+1]=false
   else
    local slot,body,parts=s:match("^(%d);([%d ]+);([%d ]+)$")
    assert(slot and parts,code.." "..s)
    lanes[#lanes+1]={slot=tonumber(slot),row=numbers(body),extra=numbers(parts)}
   end
  end
  assert(#lanes==4,line)
  return lanes
 end
 local function fill(a,species,personality,value)
  put(a,species)
  int(a+pid,personality)
  byte(a+(xd and 0x11 or 0x60),40)
  put(a+hp,value)
  for i=0,5 do put(a+stats+i*2,100+i) end
  put(a+moves,33)
  byte(a+moves+2,24)
  int(a+(xd and 0x24 or 0x14),0x12345678)
  int(a+(xd and 0x20 or 0x5c),64000)
 end
 local function battler(ally,index,slot,copy,species,personality)
  local delta=ally and offset or 0
  local a=trainer-delta+0x34+slot*stride
  local w=roster-delta+copy*copySize
  local l=field-delta+index*laneSize
  fill(a,species,personality,100)
  if ally then fill(id+4+slot*stride,species,personality,100) end
  int(w,bank+a)
  fill(w+4,species,personality,55+slot)
  put(w+(xd and 0xd8 or 0x14c),123+slot)
  int(l,bank+w)
  int(l+4,bank+w)
  put(l+attrs,10)
  put(l+attrs+2,17)
  put(l+attrs+4,26)
  return l,w,a
 end
 int(pointer,bank+0x400000)
 int(id,0x12345678)
 int(seed-0x178,12)
 put(mode,2)
 -- The active copy index is deliberately different from the party slot.
 local home,hw=battler(true,0,3,5,25,101)
 battler(true,1,1,2,6,102)
 local left,lw,source=battler(false,0,5,0,132,201)
 local right,rw=battler(false,1,0,3,132,202)
 assert(loadfile("scripts/dolphin.lua","t",env))()
 env.onScriptStart()
 local function check(index,slot,personality)
  local row=assert(sample()[index],code.." missing lane "..index)
  assert(row.slot==slot and row.row[2]==personality and row.row[11]==55+slot,code)
  return row
 end
 check(1,3,101)
 check(2,1,102)
 check(3,5,201)
 local clean=check(4,0,202)
 assert(table.concat(clean.extra,",")=="9,16,0,26")
 assert(out:find("\n132 202 40 ",1,true) and out:find("cube-roster -|-|-|-|132 201 ",1,true))
 -- Check the current and copied battle IDs against the relocated table.
 local symbols=({GC6J=0x464634,GC6E=0x478f54,GXXJ=0x4c5e9c,GXXE=0x4e8984})[code]
 local mirror=({GC6J=0x459482,GC6E=0x46dda2,GXXJ=0x47ec62,GXXE=0x4a1742})[code]
 local count,battle=xd and 442 or 566,xd and 288 or 132
 local number=mode+(xd and 2 or -2)
 local row=0x10000+battle*(xd and 60 or 56)
 local function report(expected)
  sample()
  assert(out:match("\ncube%-battle ([^\n]+)\n")==expected,code..out)
 end
 put(mirror,battle) put(number,battle)
 int(symbols-4,bank+0x9000) int(0x9000,count) int(symbols,bank+0x10000)
 if xd then put(row+36,1) put(row+38,86) else put(row+32,130) end
 local expected=xd and "288 1 86" or "132 0 130"
 report(expected)
 put(row+(xd and 38 or 32),0) report(nil) put(row+(xd and 38 or 32),xd and 86 or 130)
 put(mirror,battle-1) report(nil) put(mirror,battle)
 int(0x9000,count+1) report(nil) int(0x9000,count)
 int(symbols,bank+0x17ffffc) report(nil) int(symbols,bank+0x10000)
 put(number,count) put(mirror,count) report(nil) put(number,battle) put(mirror,battle)
 put(mode,1) report(nil) put(mode,2)
 if xd then
  put(row+36,8) report(nil) put(row+36,1)
  put(row+38,233) report(nil) put(row+38,86)
  put(row+8,1) report(nil)
  int(symbols+0x4c,bank+0x9004) int(0x9004,68) int(symbols+0x50,bank+0x20000)
  put(0x20000+60+14,4) report("288 4 4 1")
  put(row+8,32) put(0x20000+60*32+14,72) report("288 4 72 32")
  put(row+8,68) report(nil) put(row+8,0) report(expected)
  local jp=code=="GXXJ"
  local root=jp and 0x4c8640 or 0x4eb150
  int(root,bank+0x2000) int(0x2004,bank+0x3000) int(0x3000,bank+0x4000)
  for index=0,3 do
   int(0x3004,index) int(0x4004+0x224*index,90+index) int(0x4000+0x224*index,0x5001+90+index)
   sample()
   assert(out:find("\nlocation "..(90+math.max(index-1,0)).."\n",1,true))
   put(mode,1)
   sample()
   assert(out:find("\nlocation "..(90+index).."\n",1,true))
   put(mode,2)
  end
  int(0x3004,4) sample() assert(not out:find("location ",1,true))
  int(0x3004,0) int(root,bank+0x2001) sample() assert(not out:find("location ",1,true))
  int(root,0)
  local entry=0x400000+(jp and 0xe2b0+60*15 or 0xe380+72*15)
  put(hw+4+0xba,15)
  byte(entry,0x40) int(entry+4,900<<12) put(entry+0x1a,25) int(entry+0x1c,101)
  local shadow=check(1,3,101).row
  assert(shadow[33]==15 and shadow[34]==1 and shadow[35]==900)
  byte(entry,0x80) assert(check(1,3,101).row[34]==2)
  int(entry+0x1c,102) assert(check(1,3,101).row[34]==0)
  int(entry+0x1c,101) put(entry+0x1a,132) assert(check(1,3,101).row[34]==0)
  put(hw+4+0xba,0)
 else
  put(row+32,820) report(nil) put(row+32,130)
  local root=code=="GC6J" and 0x466380 or 0x47acc8
  int(root-4,1) int(root,bank+0x5014)
  int(0x5000,bank+0x6000) int(0x5004,0x5001+12) int(0x600c,12)
  int(0x5014,bank+0x7000) int(0x5018,0x5001+29) int(0x700c,29)
  int(seed-0x178,15) report(expected)
  assert(out:find("\nlocation 12\n",1,true))
  int(0x5004,0x5001+33) sample() assert(not out:find("location ",1,true))
  put(mode,1) sample() assert(out:find("\nlocation 29\n",1,true)) put(mode,2)
  int(root-4,4) sample() assert(not out:find("location ",1,true))
 end
 -- Simulate a switch without moving a single byte of the original party.
 int(left,bank+rw) int(left+4,bank+rw)
 int(right,bank+lw) int(right+4,bank+lw)
 check(3,0,202)
 check(4,5,201)
 int(left,bank+lw) int(left+4,bank+lw)
 int(right,bank+rw) int(right+4,bank+rw)
 -- A reserve replaces only the left battler. The party order stays intact.
 battler(false,0,2,4,197,203)
 check(3,2,203)
 check(4,0,202)
 int(left,bank+lw) int(left+4,bank+lw)
 check(3,5,201)
 -- Six nonvolatile conditions. A clear or invalid sleep duration must
 -- immediately drop the condition, including after a previous infection.
 local function condition(n,remaining)
  put(lw+4+status,n,xd and 1 or 2)
  byte(lw+4+turns,remaining or 0)
  return check(3,5,201).row
 end
 for i,v in ipairs{8,128,64,16,32,5} do
  local row=condition(i+2,5)
  assert(#row==36 and row[33]==0 and row[36]==v)
 end
 for _,n in ipairs{0,8,255} do assert(#condition(8,n)==32) end
 assert(#condition(9)==32)
 local shadow=lw+4+(xd and 0xba or 0xd8)
 put(shadow,15)
 assert(condition(4)[33]==15 and condition(4)[36]==128)
 put(shadow,0)
 -- Transformation takes its species, non-HP stats and moves from the
 -- embedded copy. Original PID, health, status, experience and ID survive.
 condition(5)
 int(left+4,bank+left+8)
 fill(left+12,150,999,1)
 for i=1,5 do put(left+12+stats+2*i,200+i) end
 for i=0,3 do
  put(left+12+moves+4*i,120+i)
  byte(left+12+moves+4*i+2,5-i)
 end
 put(left+attrs,2)
 put(left+attrs+2,8)
 put(left+attrs+4,77)
 local changed=check(3,5,201)
 assert(table.concat(changed.extra,",")=="2,8,0,76,150,201,202,203,204,205,120,5,121,4,122,3,123,2")
 assert(changed.row[1]==132 and changed.row[30]==0x12345678 and changed.row[32]==64000 and changed.row[36]==64)
 int(left+4,bank+lw)
 assert(#check(3,5,201).extra==4)
 assert(#condition(0)==32)
 -- Reject only the damaged position and recover on the next valid sample.
 local function reject(a,bad,n)
  n=n or 2
  local old=read(n)(a)
  put(a,bad,n)
  local lanes=sample()
  assert(not lanes[3] and lanes[4] and lanes[4].row[2]==202,string.format("%s %x=%x",code,a,bad))
  put(a,old,n)
  check(3,5,201)
 end
 for _,bad in ipairs{0,0xffffffff,bank+hw,bank+lw+1,bank+roster+6*copySize} do reject(left,bad,4) end
 for _,bad in ipairs{0,bank+left+9,bank+rw} do reject(left+4,bad,4) end
 for _,bad in ipairs{0,0xffffffff,bank+source+1,bank+source+stride,bank+source-offset} do reject(lw,bad,4) end
 reject(left+(xd and 0x860 or 0x6ac),1,1)
 reject(lw+(xd and 0xdd or 0x151),1,1)
 reject(lw+(xd and 0xd8 or 0x14c),0xffff)
 reject(lw+4+pid,202,4)
 reject(lw+4,150)
 reject(lw+4+hp,0)
 reject(lw+4+hp,101)
 reject(lw+4+invalid,xd and 32 or 1,1)
 reject(source+invalid,xd and 32 or 1,1)
 reject(source+(xd and 0x1d or 0xcb),xd and 128 or 1,1)
 reject(lw+4+(xd and 0x1d or 0xcb),xd and 128 or 1,1)
 reject(left+attrs,9)
 reject(left+attrs+2,18)
 for _,bad in ipairs{0,76,78} do reject(left+attrs+4,bad) end
 int(home,0)
 assert(not sample()[1] and sample()[2].row[2]==102)
 int(right,0)
 assert(sample()[3] and not sample()[4])
 int(left,0)
 assert(#sample()==0)
 int(left,bank+lw)
 put(mode,1)
 assert(#sample()==0)
 put(mode,2)
 check(3,5,201)
 int(pointer,0)
 assert(#sample()==0)
 print(code.." active field, switching, transformation, status, invalidation OK")
end
