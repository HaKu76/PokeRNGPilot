do
 local file=assert(io.open("scripts/dolphin.lua"))
 local block=assert(file:read("*a"):match("(local heals=.-)local phase"))
 file:close()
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
  assert(select(2,supplies(id))=="")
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
