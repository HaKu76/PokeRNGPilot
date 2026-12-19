import ctypes as c,os,glob,pathlib
p=c.CDLL(os.environ.get("PILOT_DLL","build/Release/pilot_desktop.dll"))
rom=next(f for f in glob.glob('roms/*.gba') if pathlib.Path(f).read_bytes()[172:176]==b'BPEJ')
assert p.openGame(rom)==74
p.luaText.restype=c.c_char_p
buf=(c.c_uint*38400)()
info=(c.c_uint*4)()
for source,expected in [(b"sid_delay=80;tid_window=45",80),(b"sid_delay=-1;tid_window=0",80),(pathlib.Path("scripts/emerald_id.lua").read_bytes(),78)]:
 p.configureID(source,len(source))
 assert p.sidDelay()==expected
src=pathlib.Path("scripts/monitor.lua").read_bytes()
for n in range(3):
 assert p.startLua(src,len(src))
 p.run(0,30,buf,info)
 assert ("Frame %d   Seed %08X"%(p.frameNumber(),info[0])).encode() in p.luaText()
 print(p.luaText())
 p.stopLua()
 assert p.luaStatus()==0
assert not p.startLua(b"bad(",4)
print(p.luaText())
