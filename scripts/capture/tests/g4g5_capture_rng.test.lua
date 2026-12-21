-- Run from the project root with Lua 5.4: lua tests/g4g5_capture_rng.test.lua
-- Only the observed fields are reproduced. No ROM or saved game is needed.
local rng = dofile("capture.lua")
local cases = 0
local function eq(a, b, label)
  assert(a == b, (label or "value").." expected "..tostring(b)..", got "..tostring(a))
  cases = cases + 1
end
local function highLow(hi, lo, nextHi, nextLo)
  local h, l = rng.step5(hi, lo)
  eq(h, nextHi, "high")
  eq(l, nextLo, "low")
end
eq(#rng.rates, 649)
eq(rng.step4(0xFC11235C), 0x413A769F)
highLow(0xBB004D4B, 0x698851DC, 0x94EBFF49, 0xA3C1A68F)
highLow(0x94EBFF49, 0xA3C1A68F, 0x0DD1A8AB, 0x1F98DC2E)
highLow(0xFFFFFFFF, 0xFFFFFFFF, 0xA2A7749A, 0x941F155E)
local function check(m, i, limit, outcome, rolls)
  local panel = rng.panel(m, i, 0, 0)
  for _,ball in ipairs(panel.rows) do
    eq(ball.advance, rng.nextAdvance(m,ball,panel.skip) or 1025,ball.name.." advance")
    eq(ball.advance==0,ball.hit,"current only")
  end
  eq(panel.chosen.threshold, limit, panel.chosen.name)
  eq(rng.resultText(panel.chosen), outcome, panel.chosen.name)
  if rolls then eq(panel.rolls, rolls, "RNG draws") end
  return panel
end

-- SoulSilver: the first check is just 31 below the Great Ball threshold.
local sprout = {gen=4,hi=0xAFE9DA84,entry=0x000A13BF,species=69,level=10,
                hp=32,maxhp=32,status=0,turns=0}
local p = check(sprout, 1, 49931, "X0", "55156 3061 6787 10829")
eq(p.skip, 4)
eq(check(sprout, 2, 55187, "HIT").target, "Hit from this command menu")
check(sprout, 3, 61680, "HIT")
check(sprout, 4, 65536, "AUTO", "Guaranteed by catch value")
local seed, delta, used = rng.entryTarget(sprout, p.chosen.threshold, p.skip)
eq(seed, 0x000A13C0)
eq(delta, 1)
eq(used, 7)
local groudon = {gen=4,hi=0xACB63175,entry=0x511623BC,species=383,level=50,
                 hp=165,maxhp=165,status=0,turns=0}
check(groudon, 1, 16643, "X0", "29994 47709 13718 44398")
-- HeartGold: roaming Entei consumed ten calls before the command menu.
local entei = {gen=4,hi=0x2AC413BE,entry=0x090C03AC,species=244,level=40,
               hp=145,maxhp=145,status=0,turns=0}
local roam = check(entei, 1, 16643, "X0", "47366 44929 14422 25946")
eq(roam.target, "Entry 090C03AC +10 > 090C02D4 (-216)")
-- Platinum: Dive Ball outside water. Sleep doubles the integer catch value.
local giratina = {gen=4,hi=0x304D86B4,entry=0x010B5535,species=487,level=47,
                  hp=26,maxhp=201,status=2,turns=47}
check(giratina, 1, 23301, "X0", "53714 21931 41785 65428")
eq(rng.entryTarget(giratina, 23301, 4), nil)
-- Diamond and Pearl: independently measured on the final Use screen.
local dp = {gen=4,dp=true,hi=0x5DBAD967,species=396,level=4,hp=17,maxhp=17,status=0,turns=0}
eq(rng.predict(dp), nil)
dp.baseSkip = 95
local miss = check(dp, 1, 49931, "X0", "59254 45249 16088 6915")
eq(rng.nextAdvance(dp,miss.chosen,miss.skip),1)
dp.hi = rng.step4(dp.hi)
check(dp, 1, 49931, "HIT", "45249 16088 6915 37699")
dp.hi, dp.baseSkip, dp.species, dp.hp, dp.maxhp, dp.level = 0xB06FC34F,81,434,65,65,24
check(dp, 3, 58253, "HIT", "37632 38175 13810 21418")

-- B2: no CC roll at five owned species. W2 and Black consume one,
-- including when the integer CC threshold rounds down to zero.
local riolu = {gen=5,hi=0xBB004D4B,lo=0x698851DC,species=447,hp=4,maxhp=20,
               level=5,status=0,dex=5,turns=4}
eq(check(riolu,1,46562,"HIT","38123 3537 20905").chosen.cc,nil)
local landorus = {gen=5,hi=0x0AB511E0,lo=0xCA88ADB2,species=645,hp=216,maxhp=216,
                  level=70,status=0,dex=649,turns=0}
eq(check(landorus,1,16400,"X0","CC 240/0 63562 10560 19709").chosen.cc,0)
local eagle = {gen=5,hi=0xAA580C30,lo=0xB6FBC17B,species=628,hp=88,maxhp=88,
               level=25,status=0,dex=46,turns=0}
check(eagle,1,34681,"X0","CC 74/1 55567 17990 54991")
check(eagle,3,41240,"X0")
check(eagle,4,51861,"X0")
check(eagle,9,47435,"X0")
eagle.hi, eagle.lo = 0xDBEF8C84, 0x1767A25E
check(eagle,1,34681,"C-HIT","CC 0/1 7892")
-- Boundary comparisons and the unusual three-shake failure in G5.
local hit, critical, shakes = rng.evaluate(5, {256, 0, 1, 123}, 1, 123, 1)
eq(hit,false) eq(critical,false) eq(shakes,3)
hit,critical,shakes = rng.evaluate(5, {255,123}, 1, 123, 1)
eq(hit,false) eq(critical,true) eq(shakes,1)
eq(rng.evaluate(4, {0,1,2,65535}, 1, 65535),false)
eq(rng.evaluate(4, {65535}, 1, 65536),true)
local function identify(code)
  return rng.identify(function(a) return code:byte(a-0x02FFFE0C+1) or 0 end)
end
for _,code in ipairs({"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"}) do
  local g = identify(code)
  eq(g.code,code)
  local zero = function() return 0 end
  eq(rng.read(g,{readbyte=zero,readwordunsigned=zero,readdwordunsigned=zero}),nil)
end
eq(identify("TEST"),nil)
eq(identify("IRBZ"),nil)

-- White, Route 1. Keep the two adjacent fields together to catch a
-- misaligned read: the badge byte at +80 is not the dark-grass flag.
local bytes = {}
local function put(a, value, size)
  for i = 0, (size or 4)-1 do
    bytes[a+i], value = value%256, math.floor(value/256)
  end
end
local function b(a) return bytes[a] or 0 end
local function w(a) return b(a)+b(a+1)*256 end
local function r(a) return w(a)+w(a+2)*65536 end
local mem = {readbyte=b,readwordunsigned=w,readdwordunsigned=r}
local white = identify("IRAJ")
local a, base, setup, dex, mon = 0x021F61A8,0x02269C20,0x022595DC,0x0223D02C,0x0226E208
put(a-8,0x12) put(a-4,base) put(a,0xC86BDE5F) put(a+4,0x1FF0A4DA)
put(a+8,0x6C078965) put(a+12,0x5D588B65) put(a+16,0x269EC3)
put(a+32,0x022724D0) put(0x022724DF,3,1)
put(base-0x634,setup) put(base+0x490,6) put(base+0xF50,1)
put(setup+0x68,dex) put(setup+0x80,0x00200008)
put(dex,0xBEEFCAFE) put(dex+8,0xFFFF)
put(mon-12,0x0226AB74) put(mon,505,2) put(mon+2,84,2)
put(mon+4,84,2) put(mon+12,0x80550C20)
local watchog = assert(rng.read(white,mem))
eq(watchog.dark,true) eq(watchog.dex,16) eq(watchog.busy,false)
check(watchog,1,36852,"X0","51367 8136 14888")
check(watchog,2,40789,"X0")
check(watchog,4,55108,"HIT")
put(setup+0x80,8)
eq(rng.read(white,mem).dark,false)
put(setup+0x82,64,2)
local invalid, reason = rng.read(white,mem)
eq(invalid,nil) eq(reason,"Throw disabled")
put(setup+4,1)
invalid, reason = rng.read(white,mem)
eq(invalid,nil) eq(reason,"Wild singles only")
eq(#rng.balls(sprout),16)
eq(#rng.balls(eagle),16)
eq(rng.panel(sprout,16,0,0).chosen.hit,true)
eq(rng.balls(sprout)[10][2],35)
eq(rng.balls(sprout)[11][2],10)
groudon.hg=true
eq(#rng.balls(groudon),30)
eq(rng.balls(groudon)[26][4],40)
eq(rng.balls(groudon)[30][1],"MoonStone")
for _,sample in ipairs({sprout,eagle}) do
 for _,id in ipairs({1,4,5}) do
  local start=sample.turns
  local _,_,skip=rng.predict(sample,0,0)
  local map=rng.hitMap(sample,id,0,skip)
  eq(#map,id==1 and 256 or 1024)
  for t=0,(id==1 and 0 or 3) do
   sample.turns=start+t
   local predictions=rng.predict(sample,0,0)
   local row=predictions[id]
   local rolls=rng.generate(sample,skip+1028)
   for _,n in ipairs({1,4,5,32,513,1024}) do
    local pos=256*t+math.floor((n-1)/4)+1
    local bit=math.floor(tonumber(map:sub(pos,pos),16)/2^((n-1)%4))%2
    eq(bit==1,rng.evaluate(sample.gen,rolls,n+skip+1,row.threshold,row.cc),"route map")
   end
  end
  sample.turns=start
 end
end
print("G4/G5 capture RNG: "..cases.." checks passed")
