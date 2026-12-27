-- Adapted from G4G5_Capture_RNG_DeSmuME.lua. No emulator-specific drawing callbacks.
local M = {}
local floor, sqrt, min, max = math.floor, math.sqrt, math.min, math.max
local fmt = string.format
local U16, U32 = 65536, 4294967296
local function round(n) return floor(n + 0.5) end
local function flag(n, mask) return floor(n / mask) % 2 == 1 end

-- Base catch rates by National Dex ID, shared by these unmodified games.
local rates = {
   45, 45, 45, 45, 45, 45, 45, 45, 45,255,120, 45,255,120, 45,255,120, 45,255,127,255, 90,255, 90,190,
   75,255, 90,235,120, 45,235,120, 45,150, 25,190, 75,170, 50,255, 90,255,120, 45,190, 75,190, 75,255,
   50,255, 90,190, 75,190, 75,190, 75,255,120, 45,200,100, 50,180, 90, 45,255,120, 45,190, 60,255,120,
   45,190, 60,190, 75,190, 60, 45,190, 45,190, 75,190, 75,190, 60,190, 90, 45, 45,190, 75,225, 60,190,
   60, 90, 45,190, 75, 45, 45, 45,190, 60,120, 60, 30, 45, 45,225, 75,225, 60,225, 60, 45, 45, 45, 45,
   45, 45, 45,255, 45, 45, 35, 45, 45, 45, 45, 45, 45, 45, 45, 45, 45, 25,  3,  3,  3, 45, 45, 45,  3,
   45, 45, 45, 45, 45, 45, 45, 45, 45, 45,255, 90,255, 90,255, 90,255, 90, 90,190, 75,190,150,170,190,
   75,190, 75,235,120, 45, 45,190, 75, 65, 45,255,120, 45, 45,235,120, 75,255, 90, 45, 45, 30, 70, 45,
  225, 45, 60,190, 75,190, 60, 25,190, 75, 45, 25,190, 45, 60,120, 60,190, 75,225, 75, 60,190, 75, 45,
   25, 25,120, 45, 45,120, 60, 45, 45, 45, 75, 45, 45, 45, 45, 45, 30,  3,  3,  3, 45, 45, 45,  3,  3,
   45, 45, 45, 45, 45, 45, 45, 45, 45, 45,255,127,255, 90,255,120, 45,120, 45,255,120, 45,255,120, 45,
  200, 45,190, 45,235,120, 45,200, 75,255, 90,255,120, 45,255,120, 45,190,120, 45,180,200,150,255,255,
   60, 45, 45,180, 90, 45,180, 90,120, 45,200,200,150,150,150,225, 75,225, 60,125, 60,255,150, 90,255,
   60,255,255,120, 45,190, 60,255, 45, 90, 90, 45, 45,190, 75,205,155,255, 90, 45, 45, 45, 45,255, 60,
   45,200,225, 45,190, 90,200, 45, 30,125,190, 75,255,120, 45,255, 60, 60, 25,225, 45, 45, 45,  3,  3,
    3,  3,  3,  3,  3,  3,  5,  5,  3,  3,  3, 45, 45, 45, 45, 45, 45, 45, 45, 45,255,120, 45,255,127,
  255, 45,235,120, 45,255, 75, 45, 45, 45, 45,120, 45, 45,120, 45,200,190, 75,190, 75,190, 75, 45,125,
   60,190, 60, 45, 30,190, 75,120,225, 60,255, 90,255,145,130, 30,100, 45, 45, 45, 50, 75, 45,140, 60,
  120, 45,140, 75,200,190, 75, 25,120, 60, 45, 30, 30, 30, 30, 30, 30, 30, 30, 45, 45, 30, 50, 30, 45,
   60, 45, 75, 45,  3,  3,  3, 30, 30,  3,  3,  3,  3, 30,  3,  3, 45,  3,  3, 45, 45, 45, 45, 45, 45,
   45, 45, 45,255,255,255,120, 45,255, 90,190, 75,190, 75,190, 75,190, 75,255,120, 45,190, 75,255,120,
   45,190, 45,120, 60,255,180, 90, 45,255,120, 45, 45, 45,255,120, 45,255,120, 45,190, 75,190, 75, 25,
  180, 90, 45,120, 60,255,190, 75,180, 90, 45,190, 90, 45, 45, 45, 45,190, 60, 75, 45,255, 60,200,100,
   50,200,100, 50,190, 45,255,120, 45,190, 75,200,200, 75,190, 75,190, 60, 75,190, 75,255, 90,130, 60,
   30,190, 60, 30,255, 90,190, 90, 45, 75, 60, 45,120, 60, 25,200, 75, 75,180, 45, 45,190, 90,120, 45,
   45,190, 60,190, 60, 90, 90, 45, 45, 45, 45, 15,  3,  3,  3,  3,  3, 45, 45,  3,  3,  3,  3,  3,
}
M.rates = rates

-- Lua 5.1 uses doubles. Keep all partial products below 2^53.
local function step4(s)
  local lo, hi = s % U16, floor(s / U16)
  return (lo * 0x4E6D + (lo * 0x41C6 + hi * 0x4E6D) % U16 * U16 + 0x6073) % U32
end

-- State is kept as two unsigned 32-bit words, high first.
local function step5(hi, lo)
  local a, b, c, d = lo % U16, floor(lo / U16), hi % U16, floor(hi / U16)
  local v0 = 0x8965 * a + 0x269EC3
  local v1 = 0x8965 * b + 0x6C07 * a + floor(v0 / U16)
  local v2 = 0x8965 * c + 0x6C07 * b + 0x8B65 * a + floor(v1 / U16)
  local v3 = 0x8965 * d + 0x6C07 * c + 0x8B65 * b + 0x5D58 * a + floor(v2 / U16)
  return v3 % U16 * U16 + v2 % U16, v1 % U16 * U16 + v0 % U16
end
M.step4, M.step5 = step4, step5

-- The table uses the number of species registered as caught.
local function dexTier(n)
  if n > 600 then return 5 end
  if n > 450 then return 4 end
  if n > 300 then return 3 end
  if n > 150 then return 2 end
  if n > 30 then return 1 end
  return 0
end
local grass = {1229, 2048, 2867, 3277, 3686, 4096}

-- Ball multipliers are in tenths on G4, in units of 1/4096 on G5.
local heavy = {[76]=20,[95]=20,[130]=20,[131]=20,[143]=40,[149]=20,[208]=30,[226]=20,[249]=20,[297]=20,[306]=30,[321]=30,[323]=20,[362]=20,[376]=40,[377]=20,[379]=20,[382]=30,[383]=40,[384]=20,[389]=30,[450]=20,[464]=20,[473]=20,[476]=30,[483]=40,[484]=30,[485]=40,[486]=40,[487]=40,[493]=30}
local function balls(m)
  if m.safari then return {{"Safari", 15}} end
  local g4, t = m.gen == 4, m.turns
  local one = g4 and 10 or 4096
  local water = g4 and 11 or 10
  local net = m.type1 == water or m.type2 == water or m.type1 == 6 or m.type2 == 6
  local nest = g4 and max(10,40-m.level) or (m.level>=30 and one or floor((41-m.level)*one/10))
  local list = {
    {"Poke", one}, {"Great", one * 1.5}, {"Ultra", one * 2},
    {"Quick", t == 0 and one * (g4 and 4 or 5) or one},
    {"Timer", min(4 * one, one + t * (g4 and 1 or 1229))},
    {"Net", net and 3 * one or one}, {"Nest", nest},
    {"Repeat", m.caught and 3 * one or one},
    {"DuskNight", one * 3.5}, {"DiveWater", one * 3.5},
    {"DuskDay",one}, {"DiveLand",one}, {"Luxury",one}, {"Premier",one},
    {"Heal",one}, {"Master",one,true},
  }
  if m.hg then
    local function add(name, multiplier)
      list[#list+1]={name,one*multiplier,false,nil,true}
    end
    add("Friend",1)
    add("Fast",1); add("Fast100",4)
    add("Level",1); add("LevelHigher",2); add("LevelDouble",4); add("LevelQuad",8)
    add("Lure",1); add("LureFishing",3)
    list[#list+1]={"Heavy",one,false,heavy[m.species] or -20}
    add("Love",1); add("LovePair",8)
    add("Moon",1); add("MoonStone",4)
  end
  return list
end
M.balls = balls

local function threshold4(m, bonus, adjustment, apricorn)
  local rate = max(1,min(255,rates[m.species]+(adjustment or 0)))
  if apricorn then
    rate = min(255, floor(rate * bonus / 10))
    bonus = 10
  end
  if m.safari then
    local stage = m.stage - 6
    rate = floor(rate * (2 + max(0, stage)) / (2 - min(0, stage)))
  end
  local full = 3 * m.maxhp
  local a = floor(floor(rate * bonus / 10) * (full - 2 * m.hp) / full)
  if m.status == 2 then a = a * 2 elseif m.status == 1 then a = floor(a * 1.5) end
  if a >= 255 then return U16 end
  local root = floor(sqrt(floor(sqrt(floor(16711680 / max(1, a))))))
  return floor(1048560 / root)
end
M.threshold4 = threshold4

local function threshold5(m, bonus, power)
  local tier = dexTier(m.dex)
  local full = m.maxhp * 3
  local terrain = m.dark and grass[tier + 1] or 4096
  local numerator = round((full - 2 * m.hp) * terrain * rates[m.species] * bonus / 4096)
  local x = floor(numerator / full)
  x = round(x * (m.status == 2 and 2.5 or m.status == 1 and 1.5 or 1))
  x = floor(x * (100 + 10 * (power or 0)) / 100)
  local cc = floor(min(x, 255 * 4096) * tier / (12 * 4096))
  if x >= 255 * 4096 then return U16, cc end
  if x == 0 then return 0, cc end
  -- Rounding both square roots matters, e.g. X = 65 gives 46562.
  local ratio = round(255 * 4096 * 4096 / x)
  local root = round(sqrt(round(sqrt(ratio * 4096)) * 4096))
  return floor(U16 * 4096 / root), cc
end
M.threshold5 = threshold5

local function generate(m, count)
  local hi, lo, values = m.hi, m.lo, {}
  for i = 1, count do
    if m.gen == 4 then hi = step4(hi) else hi, lo = step5(hi, lo) end
    values[i] = floor(hi / U16)
  end
  return values
end
M.generate = generate

-- Index starts at the first RNG call available for the capture procedure.
-- With <=30 caught species the G5 game skips the critical capture roll.
local function evaluate(gen, rolls, first, threshold, cc)
  local start = first
  local critical = false
  if gen == 5 and cc ~= nil then
    critical = floor(rolls[first] / 256) < cc
    first = first + 1
  end
  if threshold >= U16 then return true, critical, 0, first - start end
  local checks = gen == 4 and 4 or critical and 1 or 3
  for i = 0, checks - 1 do
    if rolls[first + i] >= threshold then
      if critical then return false, true, 1, first - start + 1 end
      return false, false, (gen == 5 and i == 2) and 3 or i, first - start + i + 1
    end
  end
  return true, critical, critical and 1 or 3, first - start + checks
end
M.evaluate = evaluate

function M.predict(m, extra, power)
  if m.dp and not m.baseSkip then return nil, "DP needs calibration" end
  local skip = max(0, (m.baseSkip or (m.gen == 4 and 4 or 0)) + (extra or 0))
  local rolls = generate(m, skip + 4)
  local results = {}
  for i, ball in ipairs(balls(m)) do
    local threshold, cc
    if ball[3] then threshold = U16
    elseif m.gen == 4 then
      threshold = threshold4(m, ball[2],ball[4],ball[5])
    else
      threshold, cc = threshold5(m, ball[2], power)
      if m.dex <= 30 then cc = nil end
    end
    local hit, critical, shakes, calls = evaluate(m.gen, rolls, skip + 1, threshold, cc)
    -- Gen IV forces success only after the shake loop with multiplier 0
    -- (minimum threshold 16643). Gen V skips the procedure for Master Balls.
    if ball[3] and m.gen == 4 then
      local _, _, _, used = evaluate(4, rolls, skip + 1, threshold4(m, 0))
      calls = used
    end
    results[i] = {name=ball[1], threshold=threshold, cc=cc, hit=hit,
                  critical=critical, shakes=shakes, bonus=ball[2], calls=calls}
  end
  return results, rolls, skip
end

-- Search alternative G4 battle entry seeds with the observed call distance.
-- The RNG is affine, so one extra entry unit shifts every roll by a fixed amount.
local function entryTarget(m, threshold, skip)
  if m.turns ~= 0 then return nil end
  local s, shifted, n = m.entry, (m.entry + 1) % U32, 0
  while s ~= m.hi and n < 128 do
    s, shifted, n = step4(s), step4(shifted), n + 1
  end
  if s ~= m.hi then return nil end
  local states, slopes = {}, {}
  for i = 1, skip + 4 do
    s, shifted = step4(s), step4(shifted)
    if i > skip then
      states[i-skip], slopes[i-skip] = s, (shifted - s) % U32
    end
  end
  local function passes(delta)
    for i = 1, 4 do
      if (states[i] + slopes[i] * delta) % U32 >= threshold * U16 then return false end
    end
    return true
  end
  for radius = 0, 9999 do
    if passes(-radius) then return (m.entry-radius) % U32, -radius, n end
    if radius > 0 and passes(radius) then return (m.entry+radius) % U32, radius, n end
  end
end
M.entryTarget = entryTarget

-- Future positions are RNG calls, never a prediction of elapsed frames or turns.
function M.nextAdvance(m, result, skip, shared)
  if result.hit then return 0 end
  local rolls = shared or generate(m, skip + 1024 + 4)
  for delta = 1, 1024 do
    if evaluate(m.gen, rolls, skip+delta+1, result.threshold, result.cc) then return delta end
  end
end

-- Game identifiers and delay addresses follow the Real96 DeSmuME maps.
-- Check all four code bytes; unsupported revisions must not fall back to JP.
local games = {ADA="D", APA="P", CPU="Pt", IPK="HG", IPG="SS",
               IRB="B", IRA="W", IRE="B2", IRD="W2"}
local delay4 = {
  DP={J=0x21C6284, E=0x21C48E4, D=0x21C4A24, F=0x21C4A64, I=0x21C49C4, K=0x21C1EE4, S=0x21C4A84},
  Pt={J=0x21BEAA8, E=0x21BF6A8, D=0x21BF848, F=0x21BF888, I=0x21BF808, K=0x21C05A8, S=0x21BF8A8},
  HGSS={J=0x21D0678, E=0x21D1138, D=0x21D1118, F=0x21D1158, I=0x21D10D8, K=0x21D1B38, S=0x21D1158}
}
local function identify(b)
  local code = string.char(b(0x02FFFE0C), b(0x02FFFE0D), b(0x02FFFE0E), b(0x02FFFE0F))
  local name, lang = games[code:sub(1,3)], code:sub(4)
  if not name then return nil end
  local g = {code=code, name=name}
  if code:sub(1,2) == "IR" then
    if not ("JODFIKS"):find(lang, 1, true) then return nil end
    g.gen, g.sequel = 5, name == "B2" or name == "W2"
    g.rng = g.sequel and 0x021DD20C or 0x021F6188
    if name == "W" or name == "W2" then g.rng = g.rng + 0x20 end
    g.localized = lang ~= "J"
  else
    g.gen, g.dp = 4, name == "D" or name == "P"
    local family = g.dp and "DP" or name == "Pt" and "Pt" or "HGSS"
    local delay = delay4[family][lang]
    if not delay then return nil end
    if g.dp and lang == "J" and b(0x02FFFE6C) % 16 == 12 then delay = 0x021C6144 end
    if name == "SS" and lang == "S" then delay = delay + 0x20 end
    g.pointer = delay - 0x28
    g.rng = g.dp and delay + 0x464 or nil
  end
  return g
end
M.identify = identify

local function ram(p)
  return p >= 0x02000000 and p < 0x02400000 and p % 4 == 0
end
-- Gen IV battle bag task callbacks by cartridge code and ROM revision.
-- tests/tracker_capture_menu4.py derives these from the bag overlay.
local bagTasks4 = {
  ADAE={[5]=0x0221878d}, APAE={[5]=0x0221878d},
  ADAJ={[0]=0x0221ab9d}, APAJ={[6]=0x0221ad0d},
  CPUJ={[0]=0x0222595d}, CPUE={[0]=0x02226591},
  IPKJ={[0]=0x02221b8d}, IPGJ={[0]=0x02221b8d},
  IPKD={[0]=0x02222651}, IPGD={[0]=0x02222651},
  IPKI={[0]=0x02222611}, IPGI={[0]=0x02222611},
  IPKE={[0]=0x02222671,[10]=0x02222671}, IPGE={[0]=0x02222671,[10]=0x02222671},
  IPKF={[0]=0x02222691}, IPGF={[0]=0x02222691},
  IPKS={[0]=0x02222691}, IPGS={[0]=0x022226b1}
}
local function fits4(p,len) return p and ram(p) and p<=0x02400000-len end
local function space4(bs,hg,r)
  local party=r(bs+0x68)
  if not fits4(party,8) then return false end
  local count=r(party+4)
  if count~=6 then return count>=1 and count<6 end
  -- With a full party, only trust a canonical empty boxed record. Its
  -- header is zero and the encrypted zero payload starts with 0000 E97E.
  local pc=r(bs+0x64)
  if not fits4(pc,0x12004) or r(pc+(hg and 0x12000 or 0))>=18 then return false end
  local base,stride=hg and pc or pc+4,hg and 0x1000 or 0xff0
  for box=0,17 do
    for slot=0,29 do
      local p=base+stride*box+136*slot
      if r(p)==0 and r(p+4)==0 and r(p+8)==0xe97e0000 then return true end
    end
  end
  return false
end
function M.menu4(g,r,w,b)
  local versions=bagTasks4[g.code]
  local callback=versions and versions[b(0x02fffe1e)]
  if not callback then return nil end
  local signature=(g.code=="ADAJ" or g.code=="APAJ") and 0x1c0cb510 or 0x4a3db510
  if r(callback-1)~=signature then return 0 end
  local bs,mgr=r(g.pointer),r(g.pointer+0x14)
  if not fits4(bs,0x6c) or r(bs+0x44)~=2 then return 0 end
  local kind,ctx=r(bs+0x2c),r(bs+0x30)
  if (kind~=0 and kind~=256) or not fits4(ctx,12) or r(ctx+8)~=5 or (g.dp and b(ctx)~=7) then return 0 end
  if not fits4(mgr,0x34+160*32) or w(mgr)~=160 or r(mgr+0x20)~=mgr+0x34 then return 0 end
  local count,first=w(mgr+2),r(mgr+0x24)
  if count<1 or count>160 or first~=mgr+0x34+160*4 then return 0 end
  local prev,task,ui=mgr+4,r(mgr+0x0c)
  for _=1,count do
    if task<first or task>=first+160*0x1c or (task-first)%0x1c~=0 or
       r(task)~=mgr or r(task+4)~=prev then return 0 end
    if r(task+0x14)==callback then
      if ui or r(task+0x0c)~=100 or r(task+0x18)~=0 then return 0 end
      ui=r(task+0x10)
    end
    prev,task=task,r(task+8)
  end
  if task~=mgr+4 or not fits4(ui,0x115c) or b(ui+0x114a)~=3 or b(ui+0x114d)~=2 then return 0 end
  local args,cursor=r(ui),r(ui+0x34)
  if not fits4(args,0x31) or r(args)~=bs or r(args+0x10)~=0 or b(args+0x26)~=0 then return 0 end
  if b(args+0x22)~=0 or b(args+0x23)~=0 or b(args+0x24)~=0 then return 0 end
  if not fits4(cursor,10) or b(cursor+8)~=1 or b(cursor+9)~=0 then return 0 end
  -- The result and last-used item in args are stale until confirmation.
  local col,page,size=b(args+0x29),b(args+0x2e),b(ui+0x1151)
  local index=col+page*6
  if size>36 or col>=6 or index>=size or b(ui+0x1156)~=floor((size-1)/6) then return 0 end
  local slot=ui+0x15c+4*index
  local item,quantity=w(slot),w(slot+2)
  local hg=g.name=="HG" or g.name=="SS"
  if quantity<1 or quantity>999 or not ((item>=1 and item<=16) or (hg and item>=492 and item<=499)) then return 0 end
  return space4(bs,hg,r) and item or 0
end

-- Gen V battle bag tasks, verified by tests/tracker_capture_menu5.py.
-- The last item used is written after confirmation. Only trust an active
-- two-choice prompt with Use selected, a live stack and no restrictions.
local bagTasks = {
  IRB={F=0x220aea0,D=0x220ae60,I=0x220ae20,S=0x220aee0,O=0x220af20,J=0x220ad20},
  IRA={F=0x220aec0,D=0x220ae80,I=0x220ae40,S=0x220aee0,O=0x220af40,J=0x220ad40},
  IRE={F=0x21f4260,D=0x21f4180,I=0x21f4140,S=0x21f4200,O=0x21f4240,J=0x21f3bc0},
  IRD={F=0x21f4280,D=0x21f41a0,I=0x21f4180,S=0x21f4220,O=0x21f4280,J=0x21f3be0}
}
function M.menu5(g,r,w,b)
  local game,lang=g.code:sub(1,3),g.code:sub(4)
  local address=bagTasks[game] and bagTasks[game][lang]
  if not address then return nil end
  local function fits(p,len) return p and ram(p) and p<=0x02400000-len end
  local ptr=r(address)
  if not fits(ptr,4) then return 0 end
  local mgr=r(ptr)
  if not fits(mgr,0xb8+32*0x1c) or r(mgr)~=32 or r(mgr+0x28)~=mgr+0xb8 then return 0 end
  local count=r(mgr+4)
  if count<1 or count>32 then return 0 end
  local callback=address+((game=="IRB" or game=="IRA") and 0x19f5 or 0x1a05)-(lang=="J" and 4 or 0)
  local task=r(mgr+0x10)
  for _=1,count do
    if not task or task<mgr+0xb8 or task>=mgr+0xb8+32*0x1c or
       (task-mgr-0xb8)%0x1c~=0 or r(task)~=mgr then return 0 end
    if r(task+0x14)==callback and r(task+0x0c)==100 then
      local ui=r(task+0x10)
      if not fits(ui,0x53c) or b(ui+0x530)~=6 or b(ui+0x533)~=2 or r(task+0x18)~=0 then return 0 end
      local args,cursor=r(ui),r(ui+0x144)
      if not fits(args,0x3e) or not fits(cursor,14) or b(cursor+13)~=0 then return 0 end
      if b(args+0x28)~=0 or r(args+0x20)~=0 or r(args+0x24)~=0 then return 0 end
      local col,page=w(args+0x34),w(args+0x3c)
      local size=b(ui+0x537)
      if size>36 or col>=6 or col+6*page>=size or b(ui+0x53b)~=floor((size-1)/6) then return 0 end
      local slot=ui+0x270+4*(col+6*page)
      local item,quantity=w(slot),w(slot+2)
      if not ((item>=1 and item<=16) or (item>=492 and item<=500) or item==576) or
         quantity<1 or quantity>999 then return 0 end
      return item
    end
    task=r(task+8)
  end
  return 0
end
local function validMon(m)
  return m.species >= 1 and m.species <= (m.gen == 4 and 493 or 649)
     and m.level >= 1 and m.level <= 100 and m.maxhp <= 999
     and m.hp > 0 and m.hp <= m.maxhp and m.turns < 10000
end
local function owned(b, bitmap, id)
  return flag(b(bitmap + floor((id-1)/8)), 2^((id-1)%8))
end

local function read4(g, r, w, b)
  local bs = r(g.pointer)
  if not ram(bs) or bs > 0x023FDB00 or r(bs+0x44) ~= 2 then return nil end
  local ctx, dex, kind = r(bs+0x30), r(bs+0x60), r(bs+0x2C)
  if not ram(ctx) or ctx > 0x023FCE00 or not ram(dex) or r(dex) ~= 0xBEEFCAFE then return nil end
  if kind ~= 0 and kind ~= 32 and kind ~= 256 then return nil, "Wild singles only" end
  local p = ctx + 0x2E00
  local m = {gen=4, hg=g.name=="HG" or g.name=="SS", species=w(p), level=b(p+0x34), type1=b(p+0x24), type2=b(p+0x25),
             hp=r(p+0x4C), maxhp=r(p+0x50), turns=r(ctx+0x150),
             stage=b(ctx+0x311C), safari=kind == 32, dp=g.dp}
  if not validMon(m) or (m.safari and m.stage > 12) then return nil end
  m.busy = r(ctx+8) ~= 5
  if g.dp then
    m.inBag = b(ctx) == 7
    m.baseSkip = g.manual or g.measured
  end
  local status = b(p+0x6C)
  m.status = (status % 8 > 0 or flag(status,32)) and 2 or status > 0 and 1 or 0
  m.caught = owned(b, dex+4, m.species)
  m.hi = r(g.rng or bs+0x2448)
  if not g.dp then m.entry = r(bs+0x244C) end
  return m
end

local function rngSignature(r, a)
  return r(a-8) == 0x12 and r(a+8) == 0x6C078965 and r(a+12) == 0x5D588B65
     and r(a+16) == 0x269EC3 and r(a+20) == 0
end

-- Other languages may shift the whole data segment. Scan a small portion
-- per frame until a battle context is present. Never use the field PID RNG.
local function read5(g, r, w, b)
  local a = g.rng
  if not rngSignature(r, a) then
    if not g.localized then return nil end
    local center = g.sequel and 0x021DD20C or 0x021F6188
    for i = 1, 64 do
      g.cursor = ((g.cursor or -1) + 1) % 4096
      local probe = center - 8192 + g.cursor * 4
      if rngSignature(r, probe) then g.rng = probe break end
    end
    return nil
  end
  local base = r(a-4)
  if not ram(base) or base < 0x02000640 or base > 0x023FA000 then return nil end
  local setup = r(base - (g.sequel and 0x640 or 0x634))
  if not ram(setup) or setup > 0x023FFF00 then return nil end
  if r(setup) ~= 0 or r(setup+4) ~= 0 then return nil, "Wild singles only" end
  local count = r(base+0x490)
  if count < 1 or count > 6 or r(base+0xF50) ~= 1 then return nil end
  local dex = r(setup + (g.sequel and 0x80 or 0x68))
  if not ram(dex) or dex > 0x023FFF80 or r(dex) ~= 0xBEEFCAFE then return nil end
  -- BattleMon objects are allocated after the player's party. The lower
  -- copy in memory is the live server, the second copy is the display.
  local p = base + 0x3910 + count * 0x224
  if b(p+13) ~= 12 or not flag(b(p+15),128) or not ram(r(p-12)) then return nil end
  -- BW stores a halfword at +0x82 next to the badge count. B2W2 has
  -- a full word at +0x9C, including the additional no-balls flag.
  local flags = g.sequel and r(setup+0x9C) or w(setup+0x82)
  if flag(flags,64) or flag(flags,65536) then return nil, "Throw disabled" end
  local m = {gen=5, hi=r(a+4), lo=r(a), species=w(p), maxhp=w(p+2), hp=w(p+4),
             level=b(p+12), type1=b(p+0xEC), type2=b(p+0xED), turns=w(p+0x13A),
             status=0, dark=flag(flags,32), dex=0}
  if not validMon(m) then return nil end
  local controller = r(a+32)
  if not ram(controller) then return nil end
  m.busy = b(controller+15) ~= 3
  for id = 1, 5 do
    if b(p+16+4*id) % 8 ~= 0 then
      m.status = (id == 2 or id == 3) and 2 or 1
      break
    end
  end
  for i = 0, 80 do
    local mask = b(dex + 8 + i)
    while mask > 0 do
      m.dex = m.dex + mask % 2
      mask = floor(mask / 2)
    end
  end
  m.dex = m.dex + b(dex+89) % 2
  m.caught = owned(b, dex+8, m.species)
  return m
end

function M.read(g, memory)
  local reader = g.gen == 4 and read4 or read5
  return reader(g, memory.readdwordunsigned, memory.readwordunsigned, memory.readbyte)
end

local function resultText(result)
  if result.threshold == U16 then return "AUTO" end
  local tag = result.critical and "C-" or ""
  return tag .. (result.hit and "HIT" or ("X"..result.shakes))
end
M.resultText = resultText

local function seedText(m)
  return m.lo and fmt("%08X%08X", m.hi, m.lo) or fmt("%08X", m.hi)
end

-- This also provides a plain-text view for regression runs on saved states.
function M.panel(m, selected, extra, power)
  local rows, rolls, skip = M.predict(m, extra, power)
  if not rows then return nil, rolls end
  -- Compare balls against one snapshot. Equal thresholds can share a search
  -- only when their critical capture checks are also identical.
  local shared, cache = nil, {}
  for _, candidate in ipairs(rows) do
    local key = candidate.threshold .. "/" .. tostring(candidate.cc)
    if not cache[key] then
      if not candidate.hit and not shared then shared = generate(m, skip+1028) end
      cache[key] = M.nextAdvance(m, candidate, skip, shared) or 1025
    end
    candidate.advance = cache[key]
  end
  local row = rows[selected] or rows[1]
  local first = skip + 1
  local detail = {}
  if row.threshold == U16 then
    detail[1] = "Guaranteed by catch value"
  elseif row.cc then
    detail[#detail+1] = fmt("CC %d/%d", floor(rolls[first]/256), row.cc)
    first = first + 1
  end
  local count = row.threshold == U16 and 0 or m.gen == 4 and 4 or row.critical and 1 or 3
  for i = first, first+count-1 do detail[#detail+1] = tostring(rolls[i]) end
  local target
  if m.entry and not row.hit then
    local seed, delta, used = entryTarget(m, row.threshold, skip)
    if seed then target = fmt("Entry %08X +%d > %08X (%+d)", m.entry, used, seed, delta) end
  end
  if not target and row.hit then
    target = m.dp and "Hit on Use at this offset" or "Hit from this command menu"
  elseif not target then
    local advance = row.advance <= 1024 and row.advance
    target = fmt("Next hit: %s RNG calls", advance and ("+"..advance) or ">1024")
  end
  return {rows=rows, chosen=row, seed=seedText(m), skip=skip, target=target,
          rolls=table.concat(detail," ")}
end

-- One immutable RAM snapshot per call. Retain the localized battle pointer
-- search cursor across snapshots, discarding it when the cartridge changes.
local current
-- Bit d is a hit after d additional calls, with unchanged HP and status.
-- Account for the loss of the Quick Ball bonus and the Timer Ball turn count.
function M.hitMap(m, selected, power, skip)
  local future = {}
  for k,v in pairs(m) do future[k]=v end
  local rolls=generate(m,skip+1028)
  local maps={}
  for turns=0,3 do
    future.turns=m.turns+turns
    local ball=balls(future)[selected]
    if not ball then return "" end
    local threshold,cc
    if m.gen==4 then threshold=threshold4(m,ball[2],ball[4],ball[5])
    else
      threshold,cc=threshold5(m,ball[2],power)
      if m.dex<=30 then cc=nil end
    end
    local bits={}
    for start=1,1024,4 do
      local value=0
      for bit=0,3 do
        if evaluate(m.gen,rolls,skip+start+bit+1,threshold,cc) then value=value+2^bit end
      end
      bits[#bits+1]=fmt("%X",value)
    end
    maps[#maps+1]=table.concat(bits)
    if selected~=4 and selected~=5 then break end
  end
  return table.concat(maps)
end

function M.capture(read8,read16,read32,selected,offset,power,dpSkip)
  local game = M.identify(read8)
  if not game then current=nil return "rom" end
  if not current or current.code~=game.code or current.pointer~=game.pointer then current=game end
  local g=current
  if g.dp then g.manual=dpSkip end
  local m,reason = M.read(g,{readbyte=read8,readwordunsigned=read16,readdwordunsigned=read32})
  if not m then return reason and "unsupported" or "waiting" end
  if m.busy then return "busy" end
  if g.dp and not m.inBag and not m.safari then return "bag" end
  local p = M.panel(m,m.safari and 1 or selected,offset,power)
  if not p then return "calibrate" end
  local lines = {fmt("#%03d    Lv.%d    HP %d / %d    T%d",m.species,m.level,m.hp,m.maxhp,m.turns+1),
                 p.seed.."    +"..p.skip,p.target,p.rolls}
  local check = g.gen == 5 and M.menu5 or M.menu4
  local menu = check(g,read32,read16,read8) or -1
  for i,row in ipairs(p.rows) do
    local map = i == selected and not row.hit and not m.safari and M.hitMap(m,selected,power,p.skip) or ""
    local fields={row.name,M.resultText(row),row.threshold,row.advance,map,row.calls,menu}
    lines[#lines+1] = table.concat(fields,"|")
  end
  return table.concat(lines,"\n")
end

-- Keep the original five-argument adapter for existing scripts.
function M.platinum(read8,read16,read32,selected,offset)
  return M.capture(read8,read16,read32,selected,offset,0,nil)
end
return M
