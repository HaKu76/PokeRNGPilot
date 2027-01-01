-- ROM-free replay of the bag confirmation, including a missed PID.
local bytes={}
local roam=0x02010000+0x31dc
local seed,button,frame,count,pid,callback,request,report
local function nextSeed(x) return (x*0x41c64e6d+0x6073)%4294967296 end
pilotDir="mock/"
local keysRead,manual,logged
callbacks={add=function(_,event,fn) if event=="frame" then callback=fn else keysRead=fn end end}
emu={
 read32=function(_,addr)
  if addr==0x080000ac then return 0x4a455042 end
  if addr==0x03005aec then return 0x02010000 end
  if addr==0x03005af0 then return 0x02000000 end
  if addr==0x03005ae0 then return seed end
  if addr==0x02024190 then return pid end
  if addr==0x02024194 then return 123 end
  return bytes[addr] or 0
 end,
 read16=function(_,a) return a==0x0200000a and 123 or bytes[a] or 0 end,
 read8=function(_,a) return a==0x0202418d and count or bytes[a] or 0 end,
 saveStateBuffer=function() return seed end,
 loadStateBuffer=function(_,value) seed,count,bytes=value,0,{} return true end,
 getKeys=function()return manual end,
 setKeys=function(_,b) button=b end,
 currentFrame=function() return frame end
}
local original=io.open
io.open=function(path,mode)
 if path=="mock/request" and request then return {read=function()return table.unpack(request) end,close=function()end} end
 if path=="mock/offsets.tsv" then return {write=function(_,v) logged=v end,close=function()end} end
 if path=="mock/frame" then
  -- The first write is the eight-field status header. Later writes are payloads.
  local header=true
  return {write=function(_,s)
   if not header then return end
   header=false
   local fields={}
   for word in s:gmatch("%S+") do fields[#fields+1]=assert(tonumber(word),s) end
   assert(#fields==8,s)
   report=fields[6]
  end,close=function()end}
 end
 if not path:match("^mock/") then return original(path,mode) end
end
os.remove=function()request=nil return true end
for _,case in ipairs({{277,11001},{406,24064},{407,31001}}) do
for _,result in ipairs({11,-30,-31,-2,12,111}) do
 local pausedAt
 emu.pilotPause=function()
  assert(not pausedAt and button==0)
  pausedAt=frame
 end
 local probe=result==111
 local expected=probe and 11 or result
 bytes={}
 seed,button,count,frame,report=12345,0,0,0,nil
 local target=seed
 for i=1,100 do target=nextSeed(target) end
 manual,logged=0,nil
 request={expected==12 and 8 or 7,target,123,case[1],case[2],probe and -1 or 2}
 dofile("scripts/emerald_native.lua")
 local attempts=0
 for i=1,130 do
  frame=i
  callback()
  if report==expected then break end
  if expected==12 then
   assert(button==0)
   manual=i==6 and case[2]%1000 or 0
   keysRead()
  end
  if button==case[2]%1000 or manual~=0 then
   attempts=attempts+1
   local a=nextSeed(nextSeed(nextSeed(seed)))
   pid=math.floor(a/65536)+math.floor(nextSeed(a)/65536)*65536
   if attempts==1 and expected==-30 then pid=pid+1 end
   local order=pid%24
   local growth=order<6 and 0 or ({1,1,2,3,2,3})[order%6+1]
   local misc=order>=18 and 0 or ({3,2,3,2,1,1})[order%6+1]
   local x=nextSeed(nextSeed(a))
   local y=nextSeed(x)
   if case[2]==24064 then y=nextSeed(y) end
   local iv=(x>>16)%32768+(y>>16)%32768*32768
   if expected==-31 then iv=iv ~ 1 end
   if case[1]==407 then
    bytes[roam],bytes[roam+4],bytes[roam+8],bytes[roam+19]=iv,pid,407,1
   else
    local addr=case[1]==406 and 0x020243e8 or 0x02024190
    bytes[addr],bytes[addr+4]=pid,123
    bytes[addr+32+growth*12]=case[1] ~ pid ~ 123
    bytes[addr+36+misc*12]=iv ~ pid ~ 123
   end
   count=1
  end
  if i==5 and expected==-2 then request={9,0,0,0,0} end
  seed=nextSeed(seed)
 end
 assert(report==expected,tostring(report))
 assert(pausedAt==(expected==11 and frame or nil),"pause only on the verified frame")
 if pausedAt then frame=frame+1 callback() end
 if expected==12 then assert(logged and logged:match("\t2\n$") and count==1) end
 if probe then assert(attempts==2 and logged and logged:match("\t2\n$"),"calibration and replay")
 elseif expected==11 then assert(attempts==1,"automation must not probe") end
 assert(button==0 and (expected==12 or expected==11 or (seed==12345 and count==0)))
end
end
