-- Emerald: mGBA native scripting API
local addr = emu:read8(0x080000AF) == 0x4A and 0x03005AE0 or 0x03005D80
local function report()
    console:log(string.format("Frame %d   Seed %08X", emu:currentFrame(), emu:read32(addr)))
end
report()
callbacks:add("frame", function()
    if emu:currentFrame() % 15 == 0 then report() end
end)
