import time
exec(open("tests/state.py").read())
p.gameTime.restype=c.c_longlong
def set_time(mode,ms):
 assert p.clockMode(mode,c.c_longlong(ms))
set_time(1,1000000000000)
frame(70)
assert p.gameTime()==1000000000
set_time(2,1000000000000)
old=p.gameTime()
frame(120)
assert p.gameTime()-old in (2,3)
set_time(3,3600000)
assert abs(p.gameTime()-time.time()-3600)<2
set_time(0,0)
assert abs(p.gameTime()-time.time())<2
s=c.create_string_buffer(131072)
assert p.battery(s,len(s),0)
s[100]=b'X'
assert p.battery(s,len(s),1)
p.reboot()
frame(300)
again=c.create_string_buffer(131072)
assert p.battery(again,len(again),0)
print('battery',again.raw==s.raw,again[100])
assert again.raw==s.raw
print('RTC OK')
