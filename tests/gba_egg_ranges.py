"""Run after building the Release pilot_pf3 target. No ROM or save required."""
import ctypes as c
from pathlib import Path
fn=c.CDLL(str(Path('build/Nds/pilot_pf3.dll').resolve())).encounters
out=(c.c_uint32*1000000)()
for v in range(5):
 q=(c.c_uint32*45)()
 q[0],q[1],q[2],q[3],q[6],q[7],q[11],q[12],q[38],q[44]=v,1,2,0x9c99,1,12738+(17763<<16),0 if v==2 else 3,27,50,0xba1d
 q[20:26]=[31]*6
 q[26:38]=[15,28,6,6,14,14,3,24,4,31,24,11]
 for start,num in [(1000,9001),(1000000001,100000),(4294967295,1)]:
  q[40],q[41]=start,num
  n=fn(q,45,out,100000)
  assert n==num and out[6]==start and out[(n-1)*10+6]==start+n-1,(v,start,n,out[6])
  if v==0 and start==1000: assert out[1]&65535==0x9c99
 def rows(first,count):
  q[40],q[41]=first,count
  n=fn(q,45,out,100000)
  assert n>=0
  return list(zip(out[6:10*n:10],out[1:10*n:10],out[5:10*n:10]))
 if v==0: assert rows(22107,1)[0][1]==0xe8389c99
 q[14]=29
 base=3000000000
 whole=rows(base,100000)+rows(base+100000,12345)
 assert whole and whole==rows(base,50000)+rows(base+50000,62345)
 q[14]=0
 q[2]=0;q[3]=0;q[5]=3000000000;q[6]=100;q[38]=100
 n=fn(q,45,out,100000)
 assert n>0 and out[0]>=3000000000,(n,out[0])
 print(v,'OK')
