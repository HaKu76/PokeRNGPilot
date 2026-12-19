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
 return table.concat(row," ")
end
function onScriptUpdate()
 if not map then return end
 tick=tick+1
 if tick%6~=1 then return end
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
 local path=dir.."/frame"
 local file=io.open(path,"w")
 if not file then return end
 file:write(string.format("%08X %d %d %s\\n%d\\n",seed,GetFrameCount(),rolls,code,trainer))
 for i=0,5 do file:write((party and member(party+i*stride) or "-").."\\n") end
 file:write((party and member(map[3]) or "-").."\\n-1 -1\\n")
 file:close()
end
