"""Compare the Lua capture address with each local ROM's ball animation emitter."""
from pathlib import Path
from lupa.lua54 import LuaRuntime

lua = LuaRuntime()
script = Path('scripts/emerald_native.lua').read_text(encoding='utf8')
address = lua.execute("""
return function(code, rev)
 local pilotDir = ""
 local emu = {read32=function() return code end, read8=function() return rev end}
 local callbacks = {add=function() end}
""" + script.split('local function throwCommand()')[0] + """
 return throwBuffer
end
""")
# Thumb: ldr r1, [pc,#16]; movs r2,#13; strb r2,[r1]; strb r3,[r1,#1]; movs r2,#2
pattern = bytes.fromhex('04490d220a704b700222')
versions = set()
total = 0
for path in Path('roms').glob('*.gba'):
    rom = path.read_bytes()
    if rom[172:175] not in (b'AXV', b'AXP', b'BPE', b'BPR', b'BPG'):
        continue
    code = rom[172:176]
    pos = rom.find(pattern)
    assert pos >= 0 and rom.count(pattern) == 1, path
    literal = ((pos + 4) & ~3) + 16
    expected = int.from_bytes(rom[literal:literal+4], 'little')
    actual = address(int.from_bytes(code,'little'), rom[188])
    assert actual == expected, (path, hex(actual), hex(expected))
    versions.add((code, rom[188]))
    total += 1
assert total
print(total, "ROMs,", len(versions), "code/revision pairs OK")
