local file=assert(io.open("scripts/emerald_native.lua"))
local source=file:read("*a")
file:close()
assert(load(source))
local body=assert(source:match("(local counters=.-)local function overworld"))
for _,case in ipairs{{true,false,0x1540,0},{false,true,0x1200,0xf20},{false,false,0x159c,0xac}} do
 local save,sb=0x02001000,0x02000000
 local mask=case[1] and 0 or 0x97812345
 local ram={[0x03000010]=sb,[sb+case[4]]=mask}
 for i=0,38 do ram[save+case[3]+4*i]=i~mask end
 local env=setmetatable({rs=case[1],frlg=case[2],block2=0x03000010,read=function(a)return assert(ram[a])end},{__index=_G})
 local readStats=assert(load(body.."return gameStats","stats","t",env))()
 assert(readStats(save)=="stats 0 5 7 8 9 11 12 15 16 19 27 38")
 ram[save+case[3]]=0xffffffff~mask
 assert(readStats(save)==nil)
end
print("GBA counters OK")
