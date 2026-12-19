import ctypes as c,glob
p=c.CDLL('build/Release/pilot_desktop.dll')
def japanese(path):
 with open(path,'rb') as f:
  f.seek(172)
  return f.read(4)==b'BPEJ'
assert p.openGame(next(path for path in glob.glob('roms/*.gba') if japanese(path)))==ord('J')
b=(c.c_uint*38400)();info=(c.c_uint*4)()
def frame(n):
 p.run(0,n,b,info)
 return bytes(b),tuple(info)
a=frame(320)
n=p.snapshotSize()
buf=c.create_string_buffer(n)
assert p.snapshot(buf,n,0)
z=frame(100)
assert a!=z
assert p.snapshot(buf,n,1)
assert a==frame(0)
assert z==frame(100)
print('state and replay OK',n)

