-- Exercise the actual mGBA frame callback with deterministic RNG advances.
local function nextSeed(x) return (x*0x41c64e6d+0x6073)&0xffffffff end
local rng={[0]=1234}
for i=1,3000 do rng[i]=nextSeed(rng[i-1]) end
local function run(game,mode)
 local rs=game=="AXVE" or game=="AXPE"
 local fr=game=="BPRE" or game=="BPGE"
 local ball,wild=mode=="ball",mode=="wild"
 local address=rs and 0x3004818 or fr and 0x3005000 or 0x3005d80
 local block=rs and 0x2024ea4 or 0x02000000
 local mons=0x20244ec-0x468
 local rom=string.unpack("<I4",game)
 local pos,key,pair,frame,stage=0,0,(ball or wild) and 123 or 0,0,0
 local saves,loads,inputs={},{},{}
 local callback
 local request=rs and {16,rng[1002]>>16,rng[1001]>>16,rng[1000],0}
  or wild and {18,rng[1000],456,10,123,75,1,1,1,0,1000}
  or ball and {21,rng[1000],5678,10,123,75,5,0,1}
  or {3,1234,rng[1001]>>16,1000,70}
 pilotDir="mock/"
 callbacks={add=function(_,event,fn) if event=="frame" then callback=fn end end}
 local pausedAt
 emu={
  pilotPause=function() assert(not pausedAt) pausedAt=frame end,
  currentFrame=function() return frame end,getKeys=function() return key end,
  setKeys=function(_,k) key=k end,
  read32=function(_,a)
   if a==0x080000ac then return rom end
   if a==address then return rng[pos] end
   if a==address+(fr and 12 or 16) then return block end
   if wild and a==0x20244ec+600 and pos>925 then return 1 end
   if ball and a==0x20244ec+600 then return 5678 end
   return 0
  end,
  read16=function(_,a)
   if a==0x02020000 then return 1234 end
   if a==block+10 then return pair&65535 end
   if a==block+12 then return pair>>16 end
   if ball and a==mons+128 then return 10 end
   return 0
  end,
  read8=function(_,a) return (ball or wild) and a==mons-24 and 2 or 0 end,
  saveStateBuffer=function()
   saves[#saves+1]=pos
   if mode=="saveFail" and pos>0 then return nil end
   return pos
  end,
  loadStateBuffer=function(_,v)
   loads[#loads+1]=v
   if mode=="loadFail" and v>0 then return false end
   pos,pair=v,(ball or wild) and 123 or 0
   return true
  end
 }
 io.open=function(path)
  if path=="mock/request" and request then
   local cursor=1
   return {read=function(_,...)
    local first=cursor
    cursor=cursor+select("#",...)
    return table.unpack(request,first,cursor-1)
   end,close=function()end}
  elseif path=="mock/frame" then
   return {write=function(_,s)
    local v=s:match("^%d+ %d+ %d+ %d+ %d+ (%-?%d+) ")
    if v then stage=tonumber(v) end
   end,close=function()end}
  end
 end
 os.remove=function()request=nil return true end
 dofile("scripts/emerald_native.lua")
 for i=1,4000 do
  frame=i
  if wild and #loads==1 then request={9,0,0,0,0} end
  if mode=="cancel" and pos==800 then request={9,0,0,0,0} end
  callback()
  if stage==4 or stage==18 or stage<0 or ball and #loads>0 then break end
  if key==1 and not wild then
   inputs[#inputs+1]=pos
   local delay=mode=="earlier" and 350 or 75
   pair=(rng[pos+delay+1]&0xffff0000)|(rs and rng[pos+delay+2]>>16 or 1234)
   pos=pos+delay
  end
  pos=pos+(ball and pos==924 and 2 or 1)
 end
 assert(pausedAt==((stage==4 or stage==18) and frame or nil),game.." "..mode.." pause")
 assert(saves[1]==0 and saves[2]>600,game.." "..mode.." stage "..stage)
 if mode=="cancel" then assert(stage==-2 and pos==0)
 elseif ball then assert(loads[1]==saves[2])
 elseif wild then
  assert(stage==18 and loads[1]==saves[2] and loads[2]==saves[3] and pos>925)
 else
  assert(stage==4 and #inputs==2,game.." "..mode.." stage "..stage)
  assert(loads[#loads]==(mode=="near" and saves[2] or 0))
  assert(inputs[2]==(mode=="earlier" and 650 or 925))
 end
end
for _,game in ipairs({"BPEE","BPRE","BPGE","AXVE","AXPE"}) do
 for _,mode in ipairs({"near","cancel","earlier","saveFail","loadFail"}) do run(game,mode) end
end
run("BPEE","ball")
run("BPEE","wild")
print("GBA ID, capture and shiny backup checkpoint replays OK")
