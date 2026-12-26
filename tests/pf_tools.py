import ctypes as c,json
from pathlib import Path
dll=c.CDLL(str(Path("dist/pilot_pf3.dll").resolve()))
def cases(path):
 return json.load(open('work/pf-latest/Test/'+path+'.json'))
def arr(*args):return (c.c_uint*46)(*args)
out=(c.c_uint*8192)()
x=cases("Gen4/chainedsid")["addentry"][0]
a=arr(130);a[9]=255
dll.chainCandidates(0,a,1,out)
ab=out[:2]
r=[]
for i,v in enumerate(x["ivs"]):r.extend([130,*v,ab[x["ability"][i]],0,x["nature"][i]])
assert dll.chainCandidates(12345,arr(*r),3,out)==1 and out[0]==54320
q=arr(7);q[7]=12345+54321*65536
def run(mode):return dll.bwExtras(mode,c.c_uint64(0),q,out,500)
loc=out[:run(1)].index(45)
for mode,test in [(2,cases('Gen5/dreamradar')['generate']),(3,cases('Gen5/hiddengrotto')['slot']),(4,cases('Gen5/hiddengrotto')['pokemon'])]:
 for case in test:
  q[2]=99 if mode==3 else 9
  q[3]=0 if mode==2 else loc
  q[4]=0
  if mode==2:
   q[4]=len(case['pokemon'])
   for i,m in enumerate(case['pokemon']):q[10+i]=m;q[16+i]=case['gender'][i]
  elif mode==3:q[4]=0 if case['grottoPower']=='None' else 4
  else:q[8]=case['gender'];q[22]=int(case['lead']!='None')
  rows=[x for x in case['results'] if x.get('valid',True)]
  n=run(mode)
  assert n==len(rows),(case['name'],n,len(rows))
  for i,x in enumerate(rows):
   v=out[i*11:i*11+11]
   if mode==3:expected=[x['advances'],x['group'],x['data'],x['item'],x['slot'],0,x['needle'],x['chatot'],0,x['gender'],0]
   else:expected=[x['advances'],x['pid'],v[2],x['level'],x['needle'],sum(z<<(5*j) for j,z in enumerate(x['ivs'])),0,x['abilityIndex'],x['shiny'],x['gender'],x['nature']]
   assert v==expected,(case['name'],v,expected)
  print(case['name'],n)
x=cases('Gen3/jirachipattern')['calculateActions'][0]
a=(c.c_ubyte*1000)()
# Menu input whose computed target is the reference 3637864987.
n=dll.channelRoute(x['seed'],2438723583,1000,a,1000)
assert n==5 and a[:n]==x['results']
assert dll.channelRoute(x['seed'],2438723583,1,a,1000)==-1
print("Channel OK")
