using System;
using System.IO;
using System.Linq;

internal static class CtrTimelineTest {
 static void Check(bool condition,string what){
  if(!condition)throw new Exception(what);
 }
 static byte[] At(byte[] block,int wordPair){
  var snapshot=(byte[])block.Clone();
  BitConverter.GetBytes(2*wordPair).CopyTo(snapshot,2496);
  return snapshot;
 }
 static byte[] Block(int blink=-1){
  var block=new byte[2500];
  for(int i=0;i<312;i++)block[8*i]=(byte)(i==blink?0:1);
  return block;
 }
 static void Model(){
  var ultra=new CtrTimeline(Block(),true);
  Check(ultra.ModeledOffsets().SequenceEqual(new[]{26}),"USUM awake");
  Check(new CtrTimeline(Block(0),true).ModeledOffsets().SequenceEqual(new[]{15}),"USUM blink");
  Check(ultra.Observe(At(Block(),2))&&ultra.Observe(At(Block(),4))&&ultra.Synchronized,"USUM sync");
  Check(!ultra.Observe(At(Block(),7))&&!ultra.Synchronized,"USUM skipped update");
  Check(new CtrTimeline(Block()).ModeledOffsets().SequenceEqual(new[]{132,138}),"awake");
  // First call starts a blink; after five updates one call selects its duration.
  Check(new CtrTimeline(Block(0)).ModeledOffsets().SequenceEqual(new[]{112,117}),"retained blink");
  Check(new CtrTimeline(Block(1)).ModeledOffsets().SequenceEqual(new[]{114,119}),"reset before last two");
  var b=Block(6);
  var t=new CtrTimeline(b);
  Check(!t.Synchronized&&t.Observe(At(b,6))&&!t.Synchronized,"cold start");
  Check(t.Observe(At(b,6))&&t.Observe(At(b,12))&&t.Synchronized,"two full updates");
  foreach(int i in new[]{17,22,27,32,38,43})
   Check(t.Observe(At(b,i))&&t.Synchronized,"cooldown "+i);
  Check(!t.Observe(At(b,49))&&!t.Synchronized,"unexpected advance");
  Check(!t.Observe(At(b,56)),"dropped updates");
  Check(!t.Observe(At(Block(),56)),"block replaced");
  var blank=new CtrTimeline(Block());
  Check(blank.Observe(At(Block(),6))&&blank.Observe(At(Block(),12))&&blank.Synchronized,"full steps");
  Check(blank.Observe(At(Block(),12))&&!blank.Observe(At(Block(),12))&&!blank.Synchronized,"lost phase");
  try{new CtrTimeline(new byte[2500]);throw new Exception("empty block accepted");}
  catch(InvalidDataException){}
 }
 static void Wrap(){
  var b=Block();
  var source=CtrTimeFinder.FromLive7(At(b,312));
  var next=new byte[2500];
  for(int j=0;j<312;j++)BitConverter.GetBytes(source.Next()).CopyTo(next,8*j);
  var t=new CtrTimeline(At(b,304));
  Check(t.Observe(At(b,310))&&t.Observe(At(next,4))&&t.Synchronized,"wrap");
  next[101]^=1;
  Check(!new CtrTimeline(At(b,310)).Observe(At(next,4)),"unrelated wrap");
 }
 static byte[] Advance(byte[] before,int count){
  int next=BitConverter.ToInt32(before,2496)/2+count;
  if(next<=312)return At(before,next);
  var block=new byte[2500];
  var source=CtrTimeFinder.FromLive7(At(before,312));
  for(int i=0;i<312;i++)BitConverter.GetBytes(source.Next()).CopyTo(block,8*i);
  return At(block,next-312);
 }
 static int[] Trace(int species){
  string[] cells=File.ReadLines("tests/ctr_timeline_indices.csv").Skip(1)
   .Single(s=>s.StartsWith(species+",")).Split(',');
  return cells.Skip(1).Select(int.Parse).ToArray();
 }
 static void CheckTrace(int species,int expected){
  int[] steps=Trace(species);
  int n;
  Check(steps.Length==56&&CtrTimeline.TryTraceOffset(steps,out n)&&n==expected,"trace "+species);
  Check(!CtrTimeline.TryTraceOffset(steps.Take(46).ToArray(),out n),"incomplete");
  int[] broken=(int[])steps.Clone();
  broken[12]++;
  Check(!CtrTimeline.TryTraceOffset(broken,out n),"odd cursor");
  broken[12]=steps[11]+14;
  Check(!CtrTimeline.TryTraceOffset(broken,out n),"dropped draw");
  steps[46]=steps[47]=steps[45];
  Check(!CtrTimeline.TryTraceOffset(steps,out n),"no generation burst");
 }
 static void Capture(string folder,int species,int offset,uint ec,uint pid){
  byte[] snap=File.ReadAllBytes(Path.Combine(folder,"snap"+species+".sfmt"));
  var t=new CtrTimeline(snap);
  int[] candidates=t.Offsets();
  Console.WriteLine("{0}: model {1}, trials {2}",species,string.Join(",",t.ModeledOffsets()),string.Join(",",candidates));
  Check(!t.Synchronized&&candidates.Contains(offset),"missing observed offset "+species);
  Check(candidates.Distinct().Count()==candidates.Length&&candidates.Length<=16,"window "+species);
  Check(candidates.SequenceEqual(CtrTimeline.Offsets(snap)),"static candidates");
  Check(t.ModeledOffsets().Contains(offset)==(species!=722),"distinguish model and trials "+species);
  int[] trace=Trace(species);
  Check(trace[0]==BitConverter.ToInt32(snap,2496),"snapshot starts at trace origin");
  var after=Advance(snap,offset);
  Check(trace[45]==BitConverter.ToInt32(after,2496),"step 45 cursor");
  int n;
  Check(CtrTimeline.TryObservedOffset(snap,after,out n)&&n==offset,"observed offset");
  after[128]^=1;
  Check(!CtrTimeline.TryObservedOffset(snap,after,out n),"unrelated history");
  var rng=CtrTimeFinder.FromLive7(snap);
  for(int i=0;i<offset;i++)rng.Next();
  Check((uint)rng.Next()==ec&&(uint)rng.Next()==pid,"observed EC/PID "+species);
 }
 static void Main(string[] args){
  try{Run(args);}catch(Exception e){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
 }
 static void Run(string[] args){
  Model();
  Wrap();
  CheckTrace(722,115);
  CheckTrace(725,107);
  CheckTrace(728,118);
  if(args.Length>0){
   Capture(args[0],722,115,0x5ccf33a1,0x245c1d27);
   Capture(args[0],725,107,0xc27f0410,0x7c9df63d);
   Capture(args[0],728,118,0x3224b107,0x5390c367);
  }
  if(args.Length>1){
   foreach(var test in new[]{"1","4","3","4+1","4+6","1+32"}){
    string path=Path.Combine(args[1],"A2A-trace-"+test);
    var snap=File.ReadAllBytes(path+".sfmt");
    int[] steps=File.ReadAllText(path+".csv").Trim().Split(',').Select(int.Parse).ToArray();
    int n;
    int expected=test=="1"?11:test=="4"?25:test=="3"?13:test=="1+32"?15:26;
    Check(steps[0]==BitConverter.ToInt32(snap,2496),"US start");
    Check(CtrTimeline.TryUltraTraceOffset(steps,out n)&&n==expected,"US trace "+test);
    Check(!CtrTimeline.TryUltraTraceOffset(steps.Take(26).ToArray(),out n),"US missing step");
    steps[25]=steps[26]=steps[24];
    Check(!CtrTimeline.TryUltraTraceOffset(steps,out n),"US missing burst");
   }
  }
  if(args.Length>2)for(int i=1;i<=3;i++){
   string path=Path.Combine(args[2],"A2B-trace-"+i);
   var snap=File.ReadAllBytes(path+".sfmt");
   int[] steps=File.ReadAllText(path+".csv").Trim().Split(',').Select(int.Parse).ToArray();
   int n;
   Check(steps[0]==BitConverter.ToInt32(snap,2496),"UM start");
   Check(CtrTimeline.TryUltraTraceOffset(steps,out n)&&n==(i==1?24:13),"UM trace "+i);
   Check(new CtrTimeline(snap,true).ModeledOffsets().Contains(n),"UM prediction "+i);
   steps[4]++;
   Check(!CtrTimeline.TryUltraTraceOffset(steps,out n),"UM odd cursor");
  }
  Console.WriteLine("SM and USUM timeline checks passed");
 }
}
