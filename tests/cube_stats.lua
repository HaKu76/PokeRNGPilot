do
 local file=assert(io.open("scripts/dolphin.lua"))
 local source=file:read("*a")
 local block=assert(source:match("(local heals=.-)local phase"))
 local roster=assert(source:match("(local function enemyRows%(visible%).-)local pausedShadow"))
 for _,step in ipairs{0xc4,0x138} do
  local data={[100]="25",[100+5*step]="197"}
  local sample=assert(load("local member,map,stride=... "..roster.." return enemyRows"))(
   function(a)return data[a] or "-" end,{0,0,100},step)
  local first,tail=sample(true)
  assert(first=="25" and tail=="cube-roster -|-|-|-|197"..string.char(10))
  assert(select(2,sample(false))=="")
  data[100+5*step]=nil
  assert(select(2,sample(true))=="")
 end
 file:close()
 for _,code in ipairs{"GC6J","GC6E","GC6P","GXXJ","GXXE","GXXP"} do
  local xd=code:sub(1,3)=="GXX"
  local wide=xd and code~="GXXJ"
  local base=0x2000
  local id=base+(xd and (wide and 0x16c or 0x15c) or 0xa4)
  local config=base+(xd and (code=="GXXP" and 0xa8 or 0xa0) or 8)
  local wallet=id+(xd and 0x8b8 or 0xa58)
  local data={[config]=0x01010101,[wallet]=321,[wallet+4]=99,[wallet+8]=500}
  local function read(a)return data[a] or 0 end
  local care=assert(load("local xd,u32,ReadValue16,ReadValue8,map,code=... "..block.." return cubeCare"))(xd,read,read,read,{0,0,0,wide and 16 or 0},code)
  local at=base+(({GXXJ=0xc740,GXXE=0xc790,GXXP=0xc760})[code] or 0x8170)
  assert(care(id)=="care 0 0 0 0\n")
  local function fill(start)
   data[start],data[start+1],data[start+4]=1,10,1200
   data[start+8],data[start+8+(xd and 0x11 or 0x60)],data[start+8+(xd and 0x20 or 0x5c)]=25,12,2010
  end
  fill(at)
  assert(care(id)=="care 25 10 12 810\n",code)
  data[at+1]=13
  assert(care(id)=="")
  data[at+1],data[at+4]=10,2020
  assert(care(id)=="")
  if code=="GXXP" then
   data[base+0x44],data[base+0x50],data[base+0x28]=0x80,0xc6b0,0xcc
   fill(at+16)
   assert(care(id)=="care 25 10 12 810\n")
   data[base+0x28]=0
   assert(care(id)=="")
  end
  local readStats=assert(load("local xd,u32,ReadValue16,code=... "..block.." return supplies"))(xd,read,read,code)
  local prefix=xd and "stats 321 99" or "stats 321 99 500"
  local function check(seconds,suffix)
   if wide then
    data[config+0x30],data[config+0x34]=string.unpack(">I4I4",string.pack(">d",seconds))
   else
    data[config+0x20]=string.unpack(">I4",string.pack(">f",seconds))
   end
   local _,summary=readStats(id)
   assert(summary==prefix..suffix.."\nstones 0\n",code..summary)
  end
  check(3723.75," 3723")
  check(0," 0")
  check(1/60," 0")
  check(1e-25,"")
  check(-1,"")
  check(0/0,"")
  check(math.huge,"")
  check(65536*3600,"")
  if code=="GXXP" then
   data[config+8]=data[config]
   check(3723,"")
   data[config]=0
   config=config+8
   check(3723," 3723")
  end
  data[config]=0
  check(3600,"")
  if code~="GXXP" then
   local memo=base+(({GXXJ=0xc820,GXXE=0xc870})[code] or 0x82b0)
   data[memo],data[memo+4],data[memo+16]=2,0x80c5,0x40c4
   check(3600," -1 2")
   data[config]=0x01010101
   local limit=({GC6J=360000,GXXJ=359940,GXXE=3599940,GC6E=359940})[code]
   if limit then
    check(limit," "..limit.." 2")
    check(limit+1," -1 2")
   end
   for _,bad in ipairs{0,197,252,276,412,0xffff} do
    data[memo+16]=bad
    check(3723," 3723")
   end
   data[memo]=501
   check(3723," 3723")
  end
 end
 for _,xd in ipairs{false,true} do
  local id=0x2000
  local wallet=id+(xd and 0x8b8 or 0xa58)
  local bag=id+(xd and 0x49c or 0x754)
  local berry=bag+(xd and 0x264 or 0x23c)+45*4
  local data={[wallet]=321,[wallet+4]=99,[wallet+8]=500,[bag]=13,[bag+2]=4,[berry]=139,[berry+2]=11}
  local function read(a) return data[a] or 0 end
  local supplies=assert(load("local xd,u32,ReadValue16=... "..block.." return supplies"))(xd,read,read)
  local items,stats=supplies(id)
  assert(items==" 2 13 4 20 139 11 10")
  assert(stats==(xd and "stats 321 99\n" or "stats 321 99 500\n").."stones 0\n")
  local last=bag+(xd and 29 or 19)*4
  data[last],data[last+2]=98,1
  if xd then
   local key=bag+0x78+42*4
   data[key],data[key+2]=516,1
   assert(select(2,supplies(id)):find("stones 96\n",1,true))
   data[key]=517
   assert(select(2,supplies(id)):find("stones 160\n",1,true))
   data[key+2]=2
  end
  assert(select(2,supplies(id)):find("stones 32\n",1,true))
  data[bag+2]=1000
  assert(supplies(id)=="")
  data[wallet]=0xffffffff
  assert(select(2,supplies(id)):find("stats -1 99",1,true))
  assert(select(2,supplies(id)):find("stones 32\n",1,true))
  data[bag+2]=4
  assert(supplies(id)==items)
  data[wallet],data[wallet+4],data[wallet+8]=9999999,10000000,10000000
  assert(select(2,supplies(id)):find("stats 9999999 -1"..(xd and "" or " -1").."\n",1,true))
 end
end

for _,xd in ipairs{false,true} do
 local code=xd and "GXXJ" or "GC6J"
 local id=xd and 0x40015c or 0x3e42e0
 local slot=id+4
 local bag=id+(xd and 0x49c or 0x754)
 local wallet=id+(xd and 0x8b8 or 0xa58)
 local data={[xd and 0x4c8be8 or 0x75e088]=0x80400000,[id]=99,[slot]=1,
  [slot+(xd and 0x11 or 0x60)]=5,[slot+(xd and 0x90 or 0x8c)]=20,
  [bag]=13,[bag+2]=4,[wallet]=123,[wallet+4]=456,[wallet+8]=789}
 local function read(a)return data[a] or 0 end
 local out=""
 local env=setmetatable({ReadValue32=read,ReadValue16=read,ReadValue8=read,
  GetGameID=function() return code end,GetFrameCount=function() return 1 end,
  os={getenv=function(k)return k=="PRP_CODE" and code or "fixture" end},
  io={open=function(_,mode)if mode=="w" then return {write=function(_,s)out=out..s end,close=function()end} end end}},
  {__index=_G})
 assert(loadfile("scripts/dolphin.lua","t",env))()
 env.onScriptStart()
 env.onScriptUpdate()
 assert(out:find("-1 -1 1 13 4 20\nstats 123 456"..(xd and "" or " 789").."\n",1,true),out)
 local care=xd and id+0xc5e4 or id+0x80cc
 data[care],data[care+1],data[care+4]=1,10,1200
 data[care+8],data[care+8+(xd and 0x11 or 0x60)],data[care+8+(xd and 0x20 or 0x5c)]=25,12,2010
 data[wallet]=10000000
 out=""
 for i=1,6 do env.onScriptUpdate() end
 assert(out:find("care 25 10 12 810\n",1,true) and out:find("-1 -1 1 13 4 20\nstats -1 456",1,true),out)
 data[wallet]=123
 -- Rewind from gameplay to a temporary team and back without restarting.
 local field=false
 for _,scene in ipairs{0xffffffff,922,900,924,929,912,928,1,32,0xffffffff,912} do
  data[(xd and 0x4c5b28 or 0x464360)-0x178]=scene
  out=""
  for i=1,6 do env.onScriptUpdate() end
  if xd or scene==928 or scene==1 or scene==32 or scene==0xffffffff and field then
   assert(out:find("stats 123 456",1,true),out)
  else
   assert(out:match("\n99\n(.*)")==string.rep("-\n",7).."-1 -1\n",out)
  end
  field=scene==32
 end
end
