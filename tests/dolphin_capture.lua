-- Replay measured GC6J Snag Ball traces without emulation.
local f=assert(io.open("scripts/dolphin.lua","r"))
local source=f:read("*a")
f:close()
local fn=assert(source:match("(local function catchBreakout.-\nend)\nlocal function catchTick"))
local breakout=assert(load(fn.."\nreturn catchBreakout"))()
local cases={
 {9843,1640,15140},{9887,1800,15118},{9889,2000,10462},
 {9882,1640,15088},{9864,1640,15159},{9871,1640,15046},
 {9856,1640,15024},{9854,1640,15029},{9842,1640,15121},
 {9854,1680,15702},{9842,1680,15659},{9863,1640,15057},{9802,1640,15111},{9874,1800,15145}
}
for i,r in ipairs(cases) do
 local c={fast=true}
 assert(not breakout(c,1440,r[1]))
 assert(breakout(c,r[2],r[3])==(i~=3))
 assert(not breakout(c,1600,10043))
 assert(not breakout(c,2000,10462))
 assert(not breakout(c,2000,10505))
 assert(not breakout(c,1600,0xffffffff))
 assert(not breakout({fast=false},r[2],r[3]))
 assert(not breakout({fast=true},r[2],r[3]))
end
print("GC6J capture breakout OK")
