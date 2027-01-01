using System;
using System.Collections.Generic;

// 3DSRNGTool: PKM7, ModelStatus.NextState, RNGPool.StationaryDelay7.
// SM uses DelayType 5. USUM holds the starter above the player and does
// not reset any of the timers. Offsets count SFMT64 calls.
internal sealed class CtrTimeline {
 const int SunMoonModels=6;
 const int UltraUpdates=13; // Generation on Step 25 or 26, A held for three.
 internal const int UltraMax=2*UltraUpdates;
 readonly int Models;
 const int Delay=40;
 const int BeforeReset=Delay/2;
 const int AfterReset=2;
 const int MaxCalls=(BeforeReset+1+AfterReset)*SunMoonModels;
 const int Block=312;

 byte[] snapshot;
 int[] known;
 bool full;
 int idle;

 internal CtrTimeline(byte[] snapshot,bool ultra=false){
  Models=ultra?2:SunMoonModels;
  Reset(snapshot);
 }
 void Reset(byte[] value){
  CtrTimeFinder.FromLive7(value); // validate block and cursor
  snapshot=(byte[])value.Clone();
  known=null;
  full=false;
  idle=0;
 }

 // Only observations during the same unchanged waiting dialogue can establish
 // synchronization. A single saved SFMT block contains no NPC cooldown timers.
 internal bool Synchronized {get{return known!=null;}}

 static int Tick(int[] timers,ulong[] rolls,int pos){
  for(int i=0;i<timers.Length;i++){
   int left=timers[i];
   if(left>1||left< -1){
    timers[i]=left>1?left-1:left+1;
   }else{
    ulong value=rolls[pos++];
    if(left== -1)timers[i]=value%3==0?36:30;
    else timers[i]=(value&127)==0?-5:0;
   }
  }
  return pos;
 }
 static int Trigger(int[] state,ulong[] rolls,int updates){
  int[] timers=(int[])state.Clone();
  int pos=0;
  for(int i=0;i<updates;i++)pos=Tick(timers,rolls,pos);
  if(timers.Length==2)return pos;
  // Only the player and model 2 keep their cooldowns for the last two updates.
  timers[1]=timers[3]=timers[4]=timers[5]=0;
  for(int i=0;i<AfterReset;i++)pos=Tick(timers,rolls,pos);
  return pos;
 }
 static int Index(byte[] value){return BitConverter.ToInt32(value,2496)/2;}
 static ulong[] Future(byte[] value,int length){
  var rng=CtrTimeFinder.FromLive7(value);
  var rolls=new ulong[length];
  for(int i=0;i<length;i++)rolls[i]=rng.Next();
  return rolls;
 }

 // For a cold start, try each possible boundary of the first complete model
 // update in the visible block. The earliest timers are unknown, so these are
 // hypotheses only. Prefer longer histories and reject paths skipping the cursor.
 IEnumerable<int[]> States(){
  if(known!=null){yield return known;yield break;}
  int end=Index(snapshot);
  var past=new ulong[end+Models];
  for(int i=0;i<end;i++)past[i]=BitConverter.ToUInt64(snapshot,8*i);
  for(int first=0;first<=end;first+=Models){
   bool found=false;
   for(int start=first;start<=end&&start<first+Models;start++){
    var state=new int[Models];
    int pos=start;
    while(pos<end)pos=Tick(state,past,pos);
    if(pos!=end)continue;
    found=true;
    yield return state;
   }
   if(found)yield break;
  }
 }

 // Check the whole block too: loading another state can preserve the index
 // while replacing all its data. All comparisons span less than one block.
 static int Delta(byte[] a,byte[] b,int maximum){
  int from=Index(a),to=Index(b);
  if(to>=from){
   if(to-from>maximum)return -1;
   for(int i=0;i<2496;i++)if(a[i]!=b[i])return -1;
   return to-from;
  }
  int delta=Block-from+to;
  if(delta==0||delta>maximum)return -1;
  var rng=CtrTimeFinder.FromLive7(a);
  for(int i=from;i<Block;i++)rng.Next();
  for(int i=0;i<Block;i++)if(rng.Next()!=BitConverter.ToUInt64(b,i*8))return -1;
  return delta;
 }

 // Azahar 2127.1.1, Sun 1.2, A held for the first three Step commands.
 // The three archived traces all place EC directly after step 45. A pair
 // of snapshots alone cannot tell whether the input actually registered.
 internal const int PreGenerationStep=45;
 internal static bool TryObservedOffset(byte[] before,byte[] after45,out int offset){
  offset=-1;
  try{
   CtrTimeFinder.FromLive7(before);
   CtrTimeFinder.FromLive7(after45);
  }catch(System.IO.InvalidDataException){return false;}
  int count=Delta(before,after45,MaxCalls);
  if(count<4)return false; // at least the four reset models
  offset=count;
  return true;
 }

 // indices[0] is the pre-input 32-bit word cursor. The generation burst
 // consumes 11 extra SFMT64 calls (EC, PID, six IVs, ability, nature, gender).
 // Reject a missing burst, a different phase or a gap in the step sequence.
 internal static bool TryTraceOffset(int[] indices,out int offset){
  offset=-1;
  if(indices==null||indices.Length<=PreGenerationStep+2)return false;
  int total=0;
  bool burst=false;
  for(int i=0;i<=PreGenerationStep+2;i++){
   if(indices[i]<0||indices[i]>624||(indices[i]&1)!=0)return false;
   if(i==0)continue;
   int calls=((indices[i]-indices[i-1]+624)%624)/2;
   if(i<=PreGenerationStep){
    if(calls>SunMoonModels)return false;
    total+=calls;
   }else if(calls>=11&&calls<=11+SunMoonModels&&!burst){
    burst=true;
   }else if(calls!=0)return false;
  }
  if(!burst||total<4||total>MaxCalls)return false;
  offset=total;
  return true;
 }

 // On USUM the last model update and the eleven generation calls occur
 // within the same emulator step. The first update can be on either half.
 internal static bool TryUltraTraceOffset(int[] indices,out int offset){
  offset=-1;
  if(indices==null||indices.Length<=2*UltraUpdates)return false;
  int total=0;
  bool burst=false;
  for(int i=0;i<=2*UltraUpdates;i++){
   if(indices[i]<0||indices[i]>624||(indices[i]&1)!=0)return false;
   if(i==0)continue;
   int calls=((indices[i]-indices[i-1]+624)%624)/2;
   if(i>=2*UltraUpdates-1&&calls>=11&&!burst){burst=true;calls-=11;}
   else if(burst&&calls!=0)return false;
   if(calls>2)return false;
   total+=calls;
  }
  if(!burst||total>UltraMax)return false;
  offset=total;
  return true;
 }

 // Call after EVERY emulator Step, including the 60 Hz steps with no update.
 // False invalidates a pending plan. Always start over after a load or input.
 internal bool Observe(byte[] next){
  CtrTimeFinder.FromLive7(next);
  int consumed=Delta(snapshot,next,Models);
  if(consumed<0){Reset(next);return false;}
  if(consumed==0){
   // A long pause in RNG activity is ambiguous: a whole model update may
   // have consumed nothing. Do not carry a precise phase through it.
   if(++idle>1){
    bool lost=Synchronized;
    Reset(next);
    return !lost;
   }
   return true;
  }
  // Two consecutive full model updates mean no model could have started
  // a blink or selected a cooldown on the first. All were ready before
  // the second. Replaying it recovers even a blink on its last call.
  if(known==null&&full&&consumed==Models)known=new int[Models];
  if(known!=null&&Tick(known,Future(snapshot,Models),0)!=consumed){
   Reset(next);
   return false;
  }
  full=consumed==Models;
  idle=0;
  snapshot=(byte[])next.Clone();
  return true;
 }

 static void Add(List<int> list,int offset){
  if(!list.Contains(offset))list.Add(offset);
 }
 internal int[] ModeledOffsets(){return Candidates(false);}
 internal int[] Offsets(){return Candidates(true);}
 internal static int[] Offsets(byte[] snapshot){return new CtrTimeline(snapshot).Offsets();}

 // Start with the standard delay and the next model update if the key is
 // sampled late. The surrounding one-update window is for trial ordering
 // ONLY. On Sun 1.2 the observed EC sometimes lies between model boundaries.
 // Never declare a hit from this list; check the actual party's EC/PID/IVs.
 int[] Candidates(bool trials){
  var rolls=Future(snapshot,Models==2?UltraMax:MaxCalls);
  var values=new List<int>();
  var adjacent=new List<int>();
  foreach(var state in States()){
   if(Models==2){
    Add(values,Trigger(state,rolls,UltraUpdates));
    continue;
   }
   int nominal=Trigger(state,rolls,BeforeReset);
   int later=Trigger(state,rolls,BeforeReset+1);
   Add(values,nominal);
   Add(values,later);
   if(!trials)continue;
   int earlier=Trigger(state,rolls,BeforeReset-1);
   int lo=Math.Min(earlier,Math.Min(nominal,later));
   int hi=Math.Max(earlier,Math.Max(nominal,later));
   for(int d=1;nominal-d>=lo||nominal+d<=hi;d++){
    if(nominal-d>=lo)Add(adjacent,nominal-d);
    if(nominal+d<=hi)Add(adjacent,nominal+d);
   }
  }
  foreach(int value in adjacent)Add(values,value);
  return values.ToArray();
 }
}
