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
  assert(stats==(xd and "stats 321 99\n" or "stats 321 99 500\n"))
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
end
