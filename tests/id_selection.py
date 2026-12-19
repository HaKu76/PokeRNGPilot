import ctypes as c, glob, pathlib
import os
p=c.CDLL(os.environ.get('PILOT_DLL','build/Release/pilot_desktop.dll'))
rom=next(f for f in glob.glob('roms/*.gba') if pathlib.Path(f).read_bytes()[172:176]==b'BPEJ')
assert p.openGame(rom)==74
b=(c.c_uint*38400)();info=(c.c_uint*4)()
def run(k=0,n=1):return p.run(k,n,b,info)
for i in range(1,2750):run(i%10==0)
before=(p.frameNumber(),info[0],bytes(b))
assert p.startSearch(1,65535,42933)
assert run(0,-1)==1
p.cancelSearch()
run(0,0)
assert before==(p.frameNumber(),info[0],bytes(b))
slice_frames=-1 if os.environ.get("PILOT_BOOST")=="1" else 1
assert p.startSearch(1,44583,42933)
while run(0,slice_frames)==1:pass
for i in range(2775,4101):run(i<=3720 and i%10==0)
base=p.idDistance(44583,info[0])+78
assert base==1404
rows=(c.c_uint*300000)()
assert p.idRows(44583,base,100000,-1,-1,rows)==100000
assert rows[1]>>16==42933 and rows[4]>>16==20932
assert p.idRows(44583,base,100000,20932,(44583^20932)>>3,rows)>0
assert rows[0]==1405
assert not p.exactSid(44583,20932,1404)
assert p.exactSid(44583,20932,1405)
while (r:=run(0,slice_frames))==3:pass
print(base,r,info[1]&65535,info[1]>>16)
assert r==4 and info[1]==(20932<<16)|44583

