-- Run the real mGBA callback against synthetic party data. No game or bridge files.
local script="scripts/emerald_native.lua"
local layouts={
 AXVE={0x3004360,0x3004350,0x30045c0,0x2024a80},
 AXPJ={0x3004290,0x3004280,0x30044f0,0x20247e0},
 BPEJ={0x2024190,0x202418d,0x20243e8,0x2023d28},
 BPRE={0x2024284,0x2024029,0x202402c,0x2023be4,0x300500c},
 BPGJ={0x20241e4,0x2023f89,0x2023f8c,0x2023b44,0x300504c},
}
local orders={
 "GAEM","GAME","GEAM","GEMA","GMAE","GMEA","AGEM","AGME","AEGM","AEMG","AMGE","AMEG",
 "EGAM","EGMA","EAGM","EAMG","EMGA","EMAG","MGAE","MGEA","MAGE","MAEG","MEGA","MEAG",
}
local function fill(ram,addr,index,header,isEgg,species,level,hp,maxhp)
 local pid,ot=2400+index,0x91234567
 local order=orders[index%24+1]
 local mask=pid~ot
 ram[addr],ram[addr+4],ram[addr+19]=pid,ot,header
 ram[addr+84],ram[addr+86],ram[addr+88]=level or 5,hp or 10,maxhp or 20
 for offset=32,76,4 do ram[addr+offset]=mask end
 ram[addr+32+(order:find("G")-1)*12]=(species or 25)~mask
 ram[addr+36+(order:find("M")-1)*12]=(0x81234567|(isEgg and 0x40000000 or 0))~mask
end
local function snapshot(code,count,setup,mode,tracking,pause)
 local party,size,enemy,mons,block2=table.unpack(layouts[code])
 local ram={[0x080000ac]=string.unpack("<I4",code),[size]=count}
 if block2 then ram[block2]=0x02003000 end
 if mode then
  ram[mons-24],ram[mons],ram[mons+88],ram[mons-0x1098]=2,25,104,mode
  ram[mons+88+42],ram[mons+88+40],ram[mons+88+44]=30,10,20
  fill(ram,enemy,12,2,false,104,30)
 end
 setup(ram,party,enemy,mons)
 local frame,lines,reads=nil,{},{}
 local peek=function(_,addr)return ram[addr] or 0 end
 local close=function()end
 local mock=setmetatable({
  pilotDir="mock/",os={remove=function(path)assert(path=="mock/read-pause" and pause.pending) pause.pending=false return true end,clock=function()return 1 end},
  emu={pilotPause=function()assert(#lines>0 and not pause.pending) pause.hit=true end,currentFrame=function()return 100 end,getKeys=function()return 0 end,
   read8=peek,read16=peek,read32=function(_,addr)
    reads[addr]=(reads[addr] or 0)+1
    return ram[addr] or 0
   end},
  callbacks={add=function(_,name,callback)if name=="frame" then frame=callback end end},
  io={open=function(path)
   if path=="mock/read-pause" and pause and pause.pending then return {close=close} end
   if path=="mock/team" and tracking~=false or path=="mock/battle" then return {close=close} end
   if path=="mock/frame" then return {close=close,write=function(_,s)lines[#lines+1]=s end} end
  end}
 },{__index=_G})
 assert(loadfile(script,"t",mock))()
 assert(frame)()
 local report=table.concat(lines)
 local rows={}
 for line in report:gmatch("[^\n]+") do rows[#rows+1]=line end
 return report,rows,reads
end
local function first(ram,party)fill(ram,party,1,2,false)end
for code in pairs(layouts) do
 local pause={pending=true}
 snapshot(code,1,first,nil,true,pause)
 assert(pause.hit and not pause.pending)
 for offset=0,18,6 do
  local report,rows,reads=snapshot(code,6,function(ram,party)
   -- Either egg flag is sufficient. A bad egg or a missing species is not.
   for i,header in ipairs{2,6,2,7,4,6} do
    fill(ram,party+(i-1)*100,offset+i-1,header,i~=1 and i~=2)
   end
  end)
  assert(report:find("\negg-slots 38\n",1,true),code)
  for i=0,5 do
   local misc=orders[offset+i+1]:find("M")-1
   -- The sixth member is also read separately for the RNG header.
   assert(reads[layouts[code][1]+i*100+36+misc*12]==(i==5 and 2 or 1))
   local prefix="25 "..(2400+offset+i).." 5 19088743 20 0 0 0 0 0"
   assert(rows[i+3]:sub(1,#prefix+5)==prefix.." 10 1",rows[i+3])
   if i==5 then assert(rows[2]==prefix.."|-",rows[2]) end
  end
 end
 local invalid=snapshot(code,6,function(ram,party)
  fill(ram,party,1,6,true,0)
  fill(ram,party+100,2,6,true,252)
  fill(ram,party+200,3,6,true,412)
  fill(ram,party+300,4,6,true,1,0)
  fill(ram,party+400,5,6,true,1,5,0,0)
  fill(ram,party+500,6,6,true,1,5,21,20)
 end)
 assert(invalid:find("\negg-slots 0\n",1,true))
 for _,count in ipairs{0,7} do
  local report,rows=snapshot(code,count,function(ram,party)fill(ram,party,1,6,true)end)
  assert(report:find("\negg-slots 0\n",1,true))
  for i=3,8 do assert(rows[i]=="-")end
 end
 local hidden,raw=snapshot(code,1,first,0x8000)
 local visible=snapshot(code,1,first,0xa000)
 local frlg=layouts[code][5]~=nil
 assert((hidden:find("\nghost-foe 30\n",1,true)~=nil)==frlg,code)
 assert(not visible:find("ghost-foe",1,true))
 assert(raw[9]:match("^104 2412 30 19088743 "),raw[9])
 if frlg then
  assert(hidden:gsub("ghost%-foe 30\n","")==visible)
  local off=snapshot(code,1,first,0x8000,false)
  assert(not off:find("egg-slots",1,true) and not off:find("ghost-foe",1,true))
  assert(off:match("\nbattle ([^\n]+)")==hidden:match("\nbattle ([^\n]+)"))
  assert(off:find("\nbattle 2412 104 10 20 30 ",1,true))
  local ended=snapshot(code,1,function(ram,party,enemy,mons)
   first(ram,party)
   ram[mons+0x2a6]=1
  end,0x8000)
  assert(not ended:find("ghost-foe",1,true))
  for _,level in ipairs{0,1,100,101} do
   local report=snapshot(code,1,function(ram,party,enemy)
    first(ram,party)
    ram[enemy+84]=level
   end,0x8000)
   assert((report:find("\nghost-foe "..level.."\n",1,true)~=nil)==(level>=1 and level<=100))
  end
 end
end
print("GBA tracker egg slots, ghosts and original RNG reports OK")
