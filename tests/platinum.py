import ctypes as c
import os, pathlib, struct
lib=c.CDLL(os.environ.get('PILOT_DLL','build/Release/pilot_desktop.dll'))
script=pathlib.Path('scripts/capture/capture.lua').read_bytes()
assert lib.loadCapture(script,len(script))==1
lib.predictPlatinum.restype=c.c_char_p
ram=bytearray(4194304)
ram[0x3ffe0c:0x3ffe10]=b"CPUJ"
def predict():
    return lib.predictPlatinum((c.c_ubyte*len(ram)).from_buffer(ram),len(ram),1,0).decode()
assert predict()=="waiting"
def put(a,x):
    struct.pack_into('<I',ram,a&0x3fffff,x)
bs,ctx,dex=0x02200000,0x02210000,0x02220000
put(0x21beaa8-0x28,bs)
put(bs+0x44,2)
put(bs+0x30,ctx)
put(bs+0x60,dex)
put(dex,0xbeefcafe)
p=ctx+0x2e00
for off,x in [(0,487),(0x34,47),(0x4c,26),(0x50,201),(0x6c,2)]:put(p+off,x)
put(ctx+0x150,47)
put(bs+0x2448,0x304D86B4)
put(bs+0x244c,0x010B5535)
assert predict()=="busy"
put(ctx+8,5)
s=predict()
assert 'Poke|X0|23301' in s and '53714 21931 41785 65428' in s,s
assert len(s.splitlines())==14
put(bs+0x2c,1)
assert predict()=="unsupported"
lib.endCapture()
print("Platinum capture bridge OK")
