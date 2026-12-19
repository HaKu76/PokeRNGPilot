-- Benchmark adapter only. No GUI, watchpoints, state slots or interactive keys.
local noop = function() end
console = {createBuffer = function()
  return {print=noop, clear=noop, setSize=noop}
end}
input = {isKeyActive=function() return false end}
callbacks = {add=function(_, name, fn) callbacks[name]=fn end}
emu = {reset=noop, setWatchpoint=noop, getKeys=function() return 0 end}
function tick(full)
  if full then callbacks.frame() end
  local _, seed = getRngInfo()
  return seed
end
