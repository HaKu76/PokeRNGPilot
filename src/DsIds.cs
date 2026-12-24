using System.Collections.Generic;
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// PokéFinder IDGenerator4, IDGenerator5 and Utilities5.
internal static class DsTrainer {
  internal static DateTime? EmulatorTime(MemoryMappedViewAccessor history,uint cursor,ulong target){
   if(history==null||history.Capacity<8199*8)return null;
   ulong edge=history.ReadUInt64(8198*8);
   long slot=(cursor&4095)*8L;
   ulong input=history.ReadUInt64(16+slot),sample=history.ReadUInt64(4098*8+slot);
   if(edge==0||(input>>48)!=(cursor&65535)||(sample>>48)!=(cursor&65535))return null;
   long frames=(long)(uint)input-(uint)edge;
   if(frames<0||frames>61)return null;
   long left=(long)target-(uint)sample;
   return new DateTime(2000,1,1).AddSeconds((edge>>32)+Math.Floor((frames+left)/59.8261));
  }

 internal static int DelayAddress(PartyReader reader,string code,bool original){
  return reader.SeedAddress(original)-(code.StartsWith("IP")?0x470:code.StartsWith("CPU")?0x46c:0x464);
 }
 internal static uint Seed(DateTime at,uint delay){
  return unchecked(((uint)((at.Month*at.Day+at.Minute+at.Second)&255)<<24)+((uint)at.Hour<<16)+delay+(uint)(at.Year-2000));
 }
 internal static uint Pair4(uint seed){
  // MT19937 output #2 only needs words 1, 2 and 398 of the untwisted state.
  unchecked {
   uint a=1812433253u*(seed^(seed>>30))+1,b=1812433253u*(a^(a>>30))+2,c=b;
   for(uint i=3;i<=398;i++)c=1812433253u*(c^(c>>30))+i;
   uint y=(a&0x80000000u)|(b&0x7fffffffu);
   uint x=c^(y>>1)^((y&1)==0?0u:0x9908b0dfu);
   x^=x>>11;x^=(x<<7)&0x9d2c5680u;x^=(x<<15)&0xefc60000u;
   return x^(x>>18);
  }
 }
 internal static ulong Next(ulong s){return unchecked(0x5d588b656c078965UL*s+0x269ec3UL);}
 internal static int Frame5(ulong origin,ulong current,int limit){
  for(int i=0;i<=limit;i++,origin=Next(origin))if(origin==current)return i;
  return -1;
 }
 internal static uint Pair5(ulong s){return (uint)(((Next(s)>>32)*0xffffffffUL)>>32);}
 static uint Roll(ref ulong s,ref int n){
  n++;s=Next(s);return (uint)(((s>>32)*101)>>32);
 }
 internal static int Intro(ulong s,bool sequel){
  int n=sequel?10:2;
  for(int i=0;i<3;i++){
   Roll(ref s,ref n);
   if(Roll(ref s,ref n)>50)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>30)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>25&&Roll(ref s,ref n)>30)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>20&&Roll(ref s,ref n)>25&&Roll(ref s,ref n)>33)Roll(ref s,ref n);
   if(sequel&&i<2)for(int j=0;j<(i==0?2:4);j++)s=Next(s);
  }
  return n;
 }
 static int Bcd(int b){
  if((b&15)>9||(b>>4)>9)throw new ArgumentOutOfRangeException();
  return (b>>4)*10+(b&15);
 }
 internal static bool Clock(byte[] b,out DateTime at){
  try{at=new DateTime(2000+Bcd(b[0]),Bcd(b[1]),Bcd(b[2]),Bcd(b[4]&63),Bcd(b[5]),Bcd(b[6]));return true;}
  catch(ArgumentOutOfRangeException){at=DateTime.MinValue;return false;}
 }
}

// The two VBlanks of an input cycle have different Delay values.
// Require uninterrupted alternating samples before reporting the cycle phase.
internal sealed class DelayPhase4 {
 uint previous;
 int candidate=-1,run;
 internal int Stable {get{return run>=12?candidate:-1;}}
 internal void Reset(){previous=0;run=0;candidate=-1;}
 internal void Push(uint delay,int counter){
  if(delay==0||counter>1){Reset();return;}
  int bit=(int)(delay&1)^counter;
  run=previous+1==delay&&candidate==bit?Math.Min(12,run+1):1;
  candidate=bit;previous=delay;
 }
}

public partial class Pilot {
 internal sealed class DsIds:DsTool {
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr key,IntPtr data);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
  sealed class Plan {
   internal uint Id;
   internal ulong Seed,Input;
   internal int PressFrame;
   internal int Lead=-1;
   internal DateTime When;
  }
  readonly CheckBox planning=new CheckBox{Text=UI.T("先选 ID","Plan IDs"),Checked=true};
  readonly NumericUpDown minDelay=Number(9999999),maxDelay=Number(9999999),planYear=Number(2099);
  readonly Button times=new Button();
  readonly CheckBox infinite4=new CheckBox{Text=UI.T("无限搜索","Infinite Search")};
  readonly CheckBox allPids4=new CheckBox();
  volatile int found4,limit4;
  readonly System.Collections.Concurrent.ConcurrentQueue<ListViewItem> pending4=new System.Collections.Concurrent.ConcurrentQueue<ListViewItem>();
  void FlushHits4(){
   if(pending4.IsEmpty)return;
   var rows=new List<ListViewItem>();
   ListViewItem item;
   while(pending4.TryDequeue(out item)){
    LabelPid4(item,((Plan)item.Tag).Id);
    rows.Add(item);
   }
   grid.Items.AddRange(rows.ToArray());
  }
  volatile bool cancelPlan;
  volatile int scannedDelay;
  bool searching;
  Process game;
  readonly string code;
  readonly Keys key;
  readonly bool five,sequel;
  PlatinumRam ram;
  readonly PartyReader reader;
  readonly StepRail steps;
  readonly Timer timer=new Timer{Interval=100};
  readonly byte[] full=new byte[0x400000],value=new byte[8],clock=new byte[7],rev=new byte[1];
  readonly Form tools;
  readonly TeamPanel tracker;
  readonly Label now=new Label(),actual=new Label(),hint=new Label();
  readonly Button search=new Button(),go=new Button();
  readonly NumericUpDown tid=Number(65535),sid=Number(65535),offset=Number(999),count=Number(100000);
  readonly CheckBox follow=new CheckBox{Text=UI.T("跟随窗口","Follow"),Checked=true};
  readonly CheckBox ft=new CheckBox{Text="TID"},fs=new CheckBox{Text="SID"},initial=new CheckBox();
  readonly TextBox seed=new TextBox{MaxLength=16,CharacterCasing=CharacterCasing.Upper};
  readonly ListView grid=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false};
  Button readSeed5;
  readonly Label liveRng=new Label{TextAlign=ContentAlignment.MiddleLeft};
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr dsLuaOpen(byte[] src,int length,byte[] ram);
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern int dsLuaSample(IntPtr vm,byte[] ram,ulong origin,int frame,int block,[Out]uint[] output);
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern void dsLuaClose(IntPtr vm);
  IntPtr luaVm;
  readonly uint[] rngOutput=new uint[6];
  ulong liveOrigin,livePosition;
  int liveFrame=-1;
  DateTime nextSync;
  void ResetLua(){
   if(luaVm!=IntPtr.Zero)dsLuaClose(luaVm);
   luaVm=IntPtr.Zero;liveFrame=-1;liveRng.Text="";
  }
  void ReadRng(){
   if(!ram.Snapshot(full)){ResetLua();return;}
   int address=reader.SeedAddress(false);
   if(address<0||BitConverter.ToUInt32(full,0x3ffe0c)!=BitConverter.ToUInt32(System.Text.Encoding.ASCII.GetBytes(code),0)){
    ResetLua();return;
   }
   ulong current=BitConverter.ToUInt64(full,address);
   int sync=-1,block=0;
   if(liveFrame<0||DsTrainer.Frame5(livePosition,current,999)<0){
    if(liveFrame<0&&DateTime.UtcNow<nextSync)return;
    nextSync=DateTime.UtcNow.AddSeconds(1);
    if(!reader.InitialSeed(full,out liveOrigin,out sync)){
     ResetLua();liveRng.Text=UI.T("正在同步初始 Seed","Syncing initial seed");return;
    }
    if(!sequel&&BitConverter.ToUInt32(full,address-0xed0)!=(uint)(liveOrigin>>32))block=1;
   }
   if(luaVm==IntPtr.Zero){
    try{
     byte[] src=System.IO.File.ReadAllBytes(Resource(@"scripts\real96\"+(sequel?"B2W2":"BW")+"_RNG_DeSmuMe.lua"));
     luaVm=dsLuaOpen(src,src.Length,full);
    }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
   }
   if(luaVm==IntPtr.Zero||dsLuaSample(luaVm,full,liveOrigin,sync,block,rngOutput)==0||
      (((ulong)rngOutput[0]<<32)|rngOutput[1])!=current){
    ResetLua();liveRng.Text=UI.T("无法读取 Real96 Lua 数据","Real96 Lua unavailable");return;
   }
   livePosition=current;liveOrigin=((ulong)rngOutput[2]<<32)|rngOutput[3];
   liveFrame=(int)rngOutput[4];int mt=(int)rngOutput[5];
   liveRng.Text=UI.T("初始 Seed  ","Initial seed  ")+liveOrigin.ToString("X16")+
    UI.T("    PID 帧  ","    PID  ")+liveFrame+UI.T("    MT 帧  ","    MT  ")+(mt<0?"—":mt.ToString());
  }
  ulong? plannedBoot;
  ulong position,frameOrigin,lastPosition;
  int currentFrame=-1;
  bool hasOrigin;
  readonly Label frameInfo=new Label{TextAlign=ContentAlignment.MiddleLeft};
  void TrackFrame(){
   if(!hasOrigin)return;
   if(initial.Checked&&liveFrame>=0&&liveOrigin==frameOrigin&&livePosition==position){
    currentFrame=liveFrame;lastPosition=position;return;
   }
   if(currentFrame>=0&&lastPosition==position)return;
   int jump=currentFrame>=0?DsTrainer.Frame5(lastPosition,position,64):-1;
   currentFrame=jump>=0?currentFrame+jump:DsTrainer.Frame5(frameOrigin,position,200000);
   lastPosition=position;
  }
  // IRBJ consumes the ID roll when leaving the name editor, before the Yes/No prompt.
  int NameAdvance { get { return code=="IRBJ"?1:0; } }
  string IdOutcome(Plan plan,uint id,int through){
   int target=plan.PressFrame-NameAdvance+(int)offset.Value;
   ulong s=frameOrigin;
   for(int i=0;i<=Math.Min(through,Math.Min(target+1024,200000));i++,s=DsTrainer.Next(s)){
    if(DsTrainer.Pair5(s)!=id)continue;
    int delta=i-target;
    return (delta==0?UI.T("已命中","Matched"):UI.T("实际生成帧 ","Generated at ")+i+
     (delta<0?UI.T("，早了 "," • early by "):UI.T("，晚了 "," • late by "))+Math.Abs(delta)+UI.T(" 帧"," frames"))+
     "\n"+Pair(id)+(delta==0?"":UI.T("\n请读回确认名字前的即时存档","\nReload a state before name confirmation."));
   }
   return null;
  }
  void ShowProgress(){
   if(!five||armed!=null)return;
   TrackFrame();
   if(!hasOrigin){frameInfo.Text=UI.T("当前帧  ","Frame  ")+(liveFrame<0?"—":liveFrame.ToString());return;}
   string frame=currentFrame<0?"—":currentFrame.ToString();
   frameInfo.Text=(initial.Checked?UI.T("当前帧  ","Frame  "):UI.T("相对帧  ","Relative  "))+frame;
   if(grid.SelectedItems.Count!=1||steps.Index==2)return;
   var plan=(Plan)grid.SelectedItems[0].Tag;
   frameInfo.Text+=UI.T("    生成帧 ","    ID ")+(plan.PressFrame-NameAdvance+(int)offset.Value);
   if(NameAdvance!=0||offset.Value!=0)frameInfo.Text+=UI.T("    确认帧 ","    Confirm ")+plan.PressFrame;
   if(plannedBoot.HasValue&&(liveFrame<0||plannedBoot.Value!=liveOrigin)){
    go.Enabled=false;
    hint.Text=liveFrame<0?UI.T("正在核对初始 Seed","Checking initial seed"):UI.T("初始 Seed 不符，请重新启动","Seed mismatch. Restart.");
    return;
   }
   go.Enabled=currentFrame==plan.PressFrame&&position==plan.Input;
   if(currentFrame<0){
    hint.Text=UI.T("当前 Seed 与目标不符\n请核对启动时间和初始 Seed","Seed not aligned. Check boot time and initial seed.");return;
   }
   int left=plan.PressFrame-currentFrame;
   uint written;
   if(initial.Checked&&liveOrigin==frameOrigin&&currentFrame>0&&uint.TryParse(lastId,out written)&&written!=0){
    string outcome=IdOutcome(plan,written,currentFrame-1);
    if(outcome!=null&&currentFrame>plan.PressFrame){go.Enabled=false;hint.Text=outcome;return;}
   }
   if(left<0){
    hint.Text=UI.T("已错过 ","Passed by ")+(-left)+UI.T(" 帧\n请读取更早的即时存档，或用原 PID 重新检索 TID/SID"," frames. Load an earlier state or replan IDs for this PID.");return;
   }
   string no=code.EndsWith("J")?"いいえ":UI.T("否","No");
   string yes=code.EndsWith("J")?"はい":UI.T("是","Yes");
   hint.Text=left==0?UI.T("确认主角名字时，光标停在 ","At name confirmation, highlight ")+yes+UI.T("\n然后点击自动确认","\nThen click Confirm"):
    UI.T("还差 ","Remaining  ")+left+UI.T(" 帧\n确认主角名字时选 "," frames\nAt name confirmation choose ")+no+UI.T("，重新提交名字，每次前进 1 帧"," and resubmit. Each repeat advances 1 frame.");
  }
  DateTime rtc,lastClock,deadline,nextRead;
  uint boundary,loggedBoundary;
  readonly Queue<double> rtcEdges4=new Queue<double>();
  // The game publishes RTC seconds in bursts. Keep the observed spread across recent seconds.
  bool PossibleSecond4(ulong delay,DateTime target){
   if(rtcEdges4.Count<3||target<rtc||Math.Abs((target-At(delay)).TotalSeconds)!=1)return false;
   foreach(double edge in rtcEdges4)
    if(rtc.AddSeconds(Math.Floor((delay-edge)/59.8261))==target)return true;
   return false;
  }
  string idLog;
  readonly Label monitor=new Label{TextAlign=ContentAlignment.MiddleRight};
  readonly DelayPhase4 phase=new DelayPhase4();
  readonly Label parityInfo=new Label{TextAlign=ContentAlignment.MiddleLeft};
  MemoryMappedViewAccessor history;
  uint cursor,lastKeys;
  int epoch=-1,relation=-1,pressedPhase=-1,prior=-1;
  string change="";
  static string Parity(int n){return n<0?"—":n==0?UI.T("偶","Even"):UI.T("奇","Odd");}
  bool accelerating;
  int armedEpoch;
  string waitReview="";
  string ReviewId(int index){
   if(index==1)return waitReview;
   var p=armed??(grid.SelectedItems.Count==1?(Plan)grid.SelectedItems[0].Tag:null);
   if(p==null)return UI.T("未选择目标","No target selected");
   string info=Pair(p.Id)+"\nSeed "+p.Seed.ToString(five?"X16":"X8");
   if(five)return info+"\n"+UI.T("帧数 ","Advances ")+p.PressFrame;
   return info+"    Delay "+(p.Input+(uint)offset.Value)+"\n"+
    UI.T("目标生成  ","Target  ")+p.When.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+
    (planning.Checked?UI.T("模拟启动  ","Launch  ")+StartTime(p).ToString("yyyy-MM-dd HH:mm:ss"):"");
  }
  void Speed4(bool on){
   if(five||history==null||history.Capacity<8196*8||history.ReadUInt64(8194*8)!=0x49444634)return;
   if(!on&&!accelerating)return;
   // The emulator checks Delay every frame. Renew only while this attempt is alive.
   ulong command=on?((ulong)(ushort)armedEpoch<<48)|((ulong)(ushort)cursor<<32)|(uint)(armed.Input-120):0;
   history.Write(8195*8,command);
   if(on!=accelerating){accelerating=on;Trace4(on?"fast":"normal",armed);}
  }
  void CloseHistory(){
   Speed4(false);if(history!=null)history.Dispose();
   history=null;cursor=lastKeys=0;epoch=prior=pressedPhase=-1;
   phase.Reset();change="";parityInfo.Text="";
  }
  int Predicted {get{return phase.Stable<0||relation<0?-1:phase.Stable^relation;}}
  bool ParityConflict4(ulong target){
   int prediction=Predicted;
   return !five&&prediction>=0&&prediction!=(int)(target&1);
  }
  static readonly string[] DsKeys4={"A","B","Select","Start","Right","Left","Up","Down","R","L","X","Y","Touch"};
  static string KeyNames4(uint keys){
   string names="";
   for(int i=0;i<DsKeys4.Length;i++)if((keys&(1u<<i))!=0)names+=(names.Length==0?"":"+")+DsKeys4[i];
   return names==""?"none":names;
  }
  void Monitor4(Plan plan){
   try{
    if(history==null){
     using(var map=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+game.Id,MemoryMappedFileRights.ReadWrite))
      history=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite);
    }
    if(history.Capacity<8194*8){parityInfo.Text=UI.T("请重启 melonDS 以监控 Delay","Restart melonDS for Delay monitoring");return;}
    ulong header=history.ReadUInt64(8);
    if(header>>48!=0x4454){phase.Reset();return;}
    uint end=(uint)header;
    int generation=(int)(header>>32)&65535;
    uint count=unchecked(end-cursor);
    if(epoch!=generation||count>4096){
     phase.Reset();prior=-1;change="";lastKeys=0;
     Trace4("reset",plan,"epoch="+generation+" tick="+end);
     epoch=generation;cursor=end;count=0;
    }
    for(uint i=0;i<count;i++){
     uint tick=unchecked(++cursor);
     long slot=(tick&4095)*8L;
     ulong sample=history.ReadUInt64(4098*8+slot),input=history.ReadUInt64(16+slot);
     if((sample>>48)!=(tick&65535)||(input>>48)!=(tick&65535)){phase.Reset();continue;}
     uint delay=(uint)sample,keys=(uint)(input>>32)&8191;
     int counter=(int)(sample>>32)&65535;
     phase.Push(delay,counter);
     int stable=phase.Stable;
     bool transition=stable>=0&&stable!=prior;
     if(keys!=lastKeys||transition){
      Trace4(transition?"phase":"keys",plan,"frame="+(uint)input+" delay="+delay+" keys="+KeyNames4(keys)+" counter="+counter+" phase="+stable+" parity="+Predicted);
      lastKeys=keys;
     }
     if(transition){
      if(!sent&&prior>=0){
       int mapping=relation<0?0:relation;
       change=Parity(prior^mapping)+" → "+Parity(stable^mapping)+"   Delay "+(delay-11);
      }
      prior=stable;
     }
    }
   }catch(IOException){CloseHistory();return;}catch(UnauthorizedAccessException){CloseHistory();return;}
   if(sent)return;
   int prediction=Predicted;
   int target=plan==null?-1:(int)((plan.Input+(uint)offset.Value)&1);
   bool conflict=target>=0&&ParityConflict4((ulong)target);
   parityInfo.ForeColor=conflict?Color.Firebrick:ForeColor;
   // Before a measured hit, only the parity at counter zero is observable.
   parityInfo.Text=(relation<0?
    UI.T("计数器为 0 时 Delay ","Delay at counter 0 ")+Parity(phase.Stable)+UI.T("   命中待校准","   Hit unverified"):
    UI.T("预计命中 Delay  ","Expected Delay  ")+Parity(prediction))+
    (target<0?"":UI.T("     目标  ","     Target  ")+Parity(target))+
    (conflict?UI.T("   奇偶不符","   Mismatch"):"")+"     "+change;
  }
  void Observe4(long delay){
   if(pressedPhase<0)return;
   int measured=(int)(delay&1);
   Trace4("parity",armed,"phase="+pressedPhase+" measured="+measured+" delay="+delay);
   relation=pressedPhase^measured;
   change=UI.T("上次命中 ","Last ")+delay+" ("+Parity(measured)+")";
  }
  readonly Button restart=new Button();
  DateTime? launchedAt;
  readonly NumericUpDown leadSeconds=Number(500000);
  bool alignClock4;
  ulong settleUntil4;
  bool ClockBridge4(){
   return history!=null&&history.Capacity>=8199*8&&history.ReadUInt64(8196*8)==0x52544334;
  }
  DateTime? EmulatorTime4(ulong target){
   if(!ClockBridge4()||epoch<0)return null;
   return DsTrainer.EmulatorTime(history,cursor,target);
  }
  void AlignClock4(){
   alignClock4=false;
   ulong target=armed.Input+(uint)offset.Value;
   var exact=EmulatorTime4(target);
   if(!exact.HasValue){alignClock4=true;return;}
   var predicted=exact.Value;
   Trace4("rtc-timer",armed,"timer="+predicted.ToString("HH:mm:ss"));
   double seconds=(armed.When-predicted).TotalSeconds;
   if(seconds==0||Math.Abs(seconds)>5||!ClockBridge4())return;
   ulong request=((ulong)(ushort)armedEpoch<<48)|((ulong)(ushort)cursor<<32)|unchecked((uint)(int)seconds);
   history.Write(8197*8,request);
   settleUntil4=position+150;
   Trace4("rtc-adjust",armed,"seconds="+seconds);
  }
  int EstimateLead(Plan p){
   // Emulator frames not counted in Delay at the final prompt.
   int startup=code=="IPKJ"?278:code=="ADAJ"||code=="APAJ"?185:0;
   return (int)Math.Floor((p.Input+(double)offset.Value+startup)/59.8261);
  }
  bool syncingLead;
  DateTime StartTime(Plan p){return p.When.AddSeconds(-(p.Lead<0?EstimateLead(p):p.Lead));}
  async void StartIds(Func<DateTime?,Process> launch){
   if(!Enabled||launch==null||armed!=null||searching)return;
   Plan p=!five&&planning.Checked&&grid.SelectedItems.Count==1?(Plan)grid.SelectedItems[0].Tag:null;
   if(!five&&planning.Checked&&(p==null||p.When==DateTime.MinValue))return;
   timer.Stop();Enabled=false;go.Enabled=false;
   try{
    if(game!=null&&!game.HasExited){
     game.Refresh();
     if(!game.CloseMainWindow()){hint.Text=UI.T("请先关闭当前游戏","Close the current game first.");return;}
     for(int n=0;n<100&&!game.HasExited;n++)await System.Threading.Tasks.Task.Delay(50);
     if(IsDisposed||!game.HasExited)return;
     // Allow the menu watcher to release the per-ROM launch lock.
     await System.Threading.Tasks.Task.Delay(250);
     if(IsDisposed)return;
    }
    CloseHistory();game=null;connected=false;boundary=loggedBoundary=0;position=0;lastClock=DateTime.MinValue;
    rtcEdges4.Clear();rtc=DateTime.MinValue;idLog=null;monitor.Text=actual.Text="";
    launchedAt=p==null?(DateTime?)null:StartTime(p);
    game=launch(launchedAt);
    if(game==null){hint.Text=UI.T("启动失败，请检查游戏是否仍在运行","Check for another running game.");return;}
    ram=new PlatinumRam(game,code);go.Text=UI.T("自动确认","Confirm");Selected();
    Trace4("launch",p,launchedAt.HasValue?launchedAt.Value.ToString("s"):"");
   }catch(IOException ex){hint.Text=ex.Message;}
    catch(UnauthorizedAccessException ex){hint.Text=ex.Message;}
   finally{
    if(!IsDisposed){Enabled=true;timer.Start();}
   }
  }
  void Trace4(string action,Plan p,string detail=""){
   if(five||!Program.DebugMode)return;
   try{
    if(idLog==null){
     string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",code);
     Directory.CreateDirectory(dir);
     idLog=Path.Combine(dir,"tid-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+game.Id+".tsv");
     File.WriteAllText(idLog,"local\tevent\trtc\tdelay\tboundary\tlead\tpress\ttarget\tseed\tpredicted\tdetail\n");
    }
    File.AppendAllText(idLog,String.Join("\t",DateTime.Now.ToString("HH:mm:ss.fff"),action,rtc.ToString("yyyy-MM-dd HH:mm:ss"),position.ToString(),boundary.ToString(),offset.Value.ToString(),
     p==null?"":p.Input.ToString(),p==null?"":p.When.ToString("yyyy-MM-dd HH:mm:ss"),p==null?"":p.Seed.ToString("X8"),
     p==null||boundary==0?"":(EmulatorTime4(p.Input+(uint)offset.Value)??At(p.Input+(uint)offset.Value)).ToString("yyyy-MM-dd HH:mm:ss"),detail.Replace("\n"," "))+"\n");
   }catch(IOException ex){monitor.AccessibleDescription=ex.Message;}
    catch(UnauthorizedAccessException ex){monitor.AccessibleDescription=ex.Message;}
  }
  string lastId,before;
  Plan armed,checkStopped4;
  IntPtr handle;
  bool sent,connected;
  static NumericUpDown Number(int max){return new NumericUpDown{Maximum=max,TextAlign=HorizontalAlignment.Center};}
  static string Pair(uint id){return "TID "+(id&65535).ToString("D5")+"     SID "+(id>>16).ToString("D5");}
  void Add(Control c,int x,int y,int w,int h){Controls.Add(c);c.SetBounds(x,y,w,h);}
  void Caption(string s,int x,int y,int w){Add(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},x,y,w,23);}
  void Style(Button b,string s){
   b.Text=s;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
   UI.PrimaryButton(b);
  }
  internal DsIds(Process child,string id,Icon icon,Func<DateTime?,Process> launch=null){
   game=child;code=id;relation=id=="IPKJ"?1:-1;key=SharedMap()[0];five=id.StartsWith("IR");sequel=id.StartsWith("IRD")||id.StartsWith("IRE");
   ram=new PlatinumRam(child,id);reader=new PartyReader(id);
   Text=Library.GameName(id.Substring(0,3))+UI.T(" TID/SID 乱数"," TID/SID");Icon=icon;
   Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;ForeColor=Color.FromArgb(29,41,55);
   AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,584);MinimumSize=Size;StartPosition=FormStartPosition.CenterScreen;
   tools=new Form{Text=UI.T("脚本与自动化","Automation"),Icon=icon,Font=Font,BackColor=Color.White,
    ClientSize=new Size(328,515),ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false};
   string guide=Pilot.Resource(@"assets\guides\"+code+@"\tid.png");
   if(code=="IPGJ"&&!System.IO.File.Exists(guide))guide=Pilot.Resource(@"assets\guides\IPKJ\tid.png");
   int extra=System.IO.File.Exists(guide)?140:0;
   if(extra>0){
    tools.ClientSize=new Size(328,515+extra);
    var picture=Pilot.StepPicture(tools,()=>five?UI.T("确认主角名字","Confirm your name"):UI.T("等待画面","Final dialogue"));
    picture.SetBounds(16,50,296,extra);picture.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
    using(var source=new Bitmap(guide)){
     // Native DS screenshots stack both 256 x 192 screens vertically.
     picture.Image=source.Clone(new Rectangle(0,0,source.Width,source.Width==256&&source.Height==384?192:source.Height),source.PixelFormat);
    }
    picture.Disposed+=(o,e)=>picture.Image.Dispose();
   }
   tools.MinimumSize=tools.Size;
   tracker=new TeamPanel(id){Dock=DockStyle.Bottom};
   tools.Controls.Add(tracker);
   var reopen=new Button{Text=UI.T("队伍面板","Party"),Dock=DockStyle.Bottom,Height=34,Visible=false};
   tools.Controls.Add(reopen);tracker.ClosePanel=()=>{tracker.Hide();reopen.Show();};
   reopen.Click+=(o,e)=>{reopen.Hide();tracker.Show();};
   Session=()=>game;Link=follow;Team=tracker;
   SetTeam=visible=>{tracker.Visible=visible;reopen.Visible=!visible;};
   Disposed+=(o,e)=>ResetLua();
   Shown+=(o,e)=>tools.Show(this);
   tools.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;BeginInvoke(new Action(Close));}};
   steps=new StepRail(tools,code,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   steps.Review=ReviewId;
   steps.SetStepBounds(12,304);Add(now,16,12,380,24);Add(follow,410,10,115,27);
   follow.CheckedChanged+=(o,e)=>previous=Rectangle.Empty;Add(actual,16,40,five?508:215,25);if(!five)Add(monitor,233,40,291,25);
   int y=72;
   if(five){
    Add(liveRng,16,y,508,25);y+=31;
    initial.Text=UI.T("用初始 Seed","Initial seed");Add(initial,16,y,147,27);Add(seed,166,y,225,28);
    seed.Enabled=false;initial.CheckedChanged+=(o,e)=>seed.Enabled=initial.Checked;
    var read=new Button{Text=UI.T("读取游戏","Read game"),FlatStyle=FlatStyle.Flat};
    readSeed5=read;read.Enabled=game!=null;
    Add(read,402,y-2,122,32);read.Click+=(o,e)=>{
     if(armed!=null)return;
     ulong start;int frame;
     if(game==null||!ram.Snapshot(full)||!reader.InitialSeed(full,out start,out frame)){
      initial.Checked=true;ClearRows();hint.Text=UI.T("未识别初始 Seed，请手动输入。","Enter the initial seed.");return;
     }
     initial.Checked=true;seed.Text=start.ToString("X16");FindIds();
    };
    y+=37;
   }
   Add(ft,16,y,96,25);Add(fs,120,y,96,25);
   bool measured=code=="IPKJ";
   if(!measured){
    Caption(UI.T("偏移值",five?"Offset":"Offset (Delay)"),224,y,96);
    if(!five){
     var help=new ToolTip();
     help.SetToolTip(offset,UI.T("按 A 的 Delay = 目标 Delay − 偏移值。单位为 Delay，默认值未经实测，不影响先选 ID 检索。","Press A at target Delay minus Offset. The default is unverified. ID planning ignores Offset."));
     Disposed+=(o,e)=>help.Dispose();
    }
   }
   var countTitle=new Label{Text=UI.T("检索数量","Count"),TextAlign=ContentAlignment.MiddleLeft};
   Add(countTitle,measured?224:320,y,100,23);
   Add(tid,16,y+28,96,28);Add(sid,120,y+28,96,28);
   if(!measured)Add(offset,224,y+28,86,28);else Disposed+=(o,e)=>offset.Dispose();
   Add(count,measured?224:320,y+28,measured?192:96,28);
   offset.Value=five?0:id.StartsWith("IP")?181:43;count.Minimum=1;count.Value=five?500:30000;
   tid.Enabled=sid.Enabled=false;ft.CheckedChanged+=(o,e)=>tid.Enabled=ft.Checked;fs.CheckedChanged+=(o,e)=>sid.Enabled=fs.Checked;
   Style(search,UI.T("检索","Search"));Add(search,426,y+22,98,36);
   if(!five){
    Add(planning,16,y+72,105,29);planYear.Minimum=2000;planYear.Value=DateTime.Now.Year;
    minDelay.Value=5000;maxDelay.Value=5500;
    Caption(UI.T("年份","Year"),128,y+72,50);Add(planYear,180,y+72,87,27);
    Caption("Delay",275,y+72,52);Add(minDelay,328,y+72,85,27);
    Caption("–",417,y+72,16);Add(maxDelay,435,y+72,89,27);
    SetupCharm4(y+109);y+=101;
    Add(infinite4,measured?224:318,y-79,measured?192:107,36);
    EventHandler changeRange=(o,e)=>{
     count.Visible=countTitle.Visible=count.Enabled=!planning.Checked;
     infinite4.Visible=minDelay.Enabled=planYear.Enabled=planning.Checked;
     maxDelay.Enabled=planning.Checked&&!infinite4.Checked;
     if(o!=null)ClearRows();
    };
    planning.CheckedChanged+=changeRange;infinite4.CheckedChanged+=changeRange;
    changeRange(null,EventArgs.Empty);
    foreach(var box in new[]{minDelay,maxDelay,planYear})box.ValueChanged+=(o,e)=>ClearRows();
    Style(times,"Seed to Time");Add(times,348,529,176,37);times.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
    var leadLabel=new Label{Text=UI.T("启动提前(秒)","Lead (sec)"),TextAlign=ContentAlignment.MiddleLeft};
    Add(leadLabel,16,529,102,37);Add(leadSeconds,118,533,70,29);
    leadLabel.Anchor=leadSeconds.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
    leadSeconds.ValueChanged+=(o,e)=>{
     if(syncingLead||grid.SelectedItems.Count!=1)return;
     var target=(Plan)grid.SelectedItems[0].Tag;
     if(target.When==DateTime.MinValue)return;
     target.Lead=(int)leadSeconds.Value;Selected();
    };
    Style(restart,UI.T("按计划重启","Restart"));Add(restart,198,529,140,37);
    restart.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
    restart.Click+=(o,e)=>StartIds(launch);
    times.Click+=(o,e)=>ChooseTime();
    grid.DoubleClick+=(o,e)=>ChooseTime();
   }
   search.Click+=(o,e)=>{if(searching)cancelPlan=true;else if(!five&&planning.Checked)PlanIds();else FindIds();};
   grid.Columns.Add(five?UI.T("帧数","Frame"):"Delay",83);
   if(!five)grid.Columns.Add(UI.T("时间","Time"),84);
   grid.Columns.Add("TID",72);grid.Columns.Add("SID",72);grid.Columns.Add("TSV",66);
   grid.Columns.Add("Seed",five?183:110);
   ResultOrder.Enable(grid,-1,five?-1:6,grid.Columns.Count-1);
   Add(grid,16,y+71,508,491-y-71);grid.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   if(!five){
    var menu=new ContextMenuStrip();
    menu.Items.Add("Seed to Time",null,(s,e)=>ChooseTime());
    grid.ContextMenuStrip=menu;
   }
   grid.SelectedIndexChanged+=(o,e)=>{if(armed==null)Selected();};
   foreach(Control c in new Control[]{ft,fs,tid,sid,offset,count,initial,seed}){
    var n=c as NumericUpDown;var box=c as CheckBox;
    if(n!=null)n.ValueChanged+=(o,e)=>ClearRows();
    else if(box!=null)box.CheckedChanged+=(o,e)=>ClearRows();
    else c.TextChanged+=(o,e)=>ClearRows();
   }
   if(five){tools.Controls.Add(frameInfo);steps.ParametersAt(146+extra);frameInfo.SetBounds(16,153+extra,296,30);frameInfo.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;}
   tools.Controls.Add(hint);hint.SetBounds(16,(five?54:64)+extra,296,five?89:106);if(!five)steps.ParametersAt(180+extra);hint.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   if(!five){
    CloseHistory();Disposed+=(o,e)=>CloseHistory();
    Add(parityInfo,16,grid.Top,508,28);grid.Top+=30;
   }
   grid.Height=ClientSize.Height-grid.Top-(five?14:66);
   MinimumSize=new Size(Width,five?425:490);
   if(!five)Shown+=(o,e)=>LayoutCharm4();
   Style(go,UI.T("自动确认","Confirm"));tools.Controls.Add(go);go.SetBounds(16,191+extra,296,42);go.Enabled=false;
   go.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;steps.PinActions(go);
   if(game==null&&five)initial.Checked=true;
   go.Click+=(o,e)=>{if(game!=null)Arm();else StartIds(launch);};
   timer.Tick+=(o,e)=>TickGame();FormClosed+=(o,e)=>{cancelPlan=true;timer.Dispose();};timer.Start();
   Selected();
  }
  readonly CheckBox cute4=new CheckBox{Text=UI.T("迷人身躯","Cute Charm")};
  readonly ComboBox lead4=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  readonly ComboBox nature4=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  readonly Label groups4=new Label{TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
  static readonly int[] charmBase={0,50,75,150,200};
  int charmStart=-1,charmNature=-1;
  // Cute Charm forces PID = gender buffer + nature. One TSV covers eight consecutive PIDs.
  internal static bool CharmMatch(uint pair,int start,int nature){
   if(start<0)return true;
   int first=(int)(((pair>>16)^pair)&0xfff8);
   if(nature<0)return first<=start+24&&first+7>=start;
   return (start+nature)/8==first/8;
  }
  void LayoutCharm4(){
   if(five)return;
   int bottom=grid.Bottom;
   parityInfo.Top=(shinyPid4.HasValue||cute4.Checked?groups4.Bottom:lead4.Bottom)+5;
   grid.SetBounds(grid.Left,parityInfo.Bottom+2,grid.Width,Math.Max(60,bottom-parityInfo.Bottom-2));
  }
  void CharmSelection(){
   if(five||!cute4.Checked)return;
   if(grid.SelectedItems.Count==0){
    groups4.Text=UI.T("仅适用于可触发迷人身躯的双性别宝可梦，不适用于御三家。","Mixed-gender encounters only. Does not apply to starters.");return;
   }
   var plan=(Plan)grid.SelectedItems[0].Tag;
   int first=(int)(((plan.Id>>16)^plan.Id)&0xfff8);
   int lo=Math.Max(charmStart,first),hi=Math.Min(charmStart+24,first+7);
   groups4.Text="PID "+lo.ToString("X2")+"–"+hi.ToString("X2")+"    "+String.Join(" / ",natures,lo-charmStart,hi-lo+1);
   groups4.AccessibleDescription=groups4.Text;
  }
  void SetupCharm4(int y){
   Add(cute4,16,y,108,29);Add(lead4,128,y,250,29);Add(nature4,386,y,138,29);
   lead4.Items.Add(UI.T("雄性队首 → 雌性（任意性别比）","Male lead → Female (any ratio)"));
   foreach(string ratio in new[]{"87.5%","75%","50%","25%"})
    lead4.Items.Add(UI.T("雌性队首 → 雄性（♂ ","Female lead → Male (♂ ")+ratio+")");
   nature4.Items.Add(UI.T("性格 · 任意","Nature · Any"));nature4.Items.AddRange(natures);
   lead4.SelectedIndex=nature4.SelectedIndex=0;
   lead4.Enabled=nature4.Enabled=false;
   Add(groups4,16,y+30,508,26);groups4.Visible=false;groups4.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   EventHandler update=(o,e)=>{
    lead4.Enabled=nature4.Enabled=groups4.Visible=cute4.Checked;
    charmStart=cute4.Checked?charmBase[lead4.SelectedIndex]:-1;
    charmNature=nature4.SelectedIndex-1;
    ClearRows();LayoutCharm4();CharmSelection();
   };
   cute4.CheckedChanged+=update;lead4.SelectedIndexChanged+=update;nature4.SelectedIndexChanged+=update;
  }
  uint? shinyPid4;
  int shinyKind4;
  bool multiplePids4;
  Action<uint,uint> accept4;
  // Index by TID xor SID. Every PID has one square and seven star values.
  List<uint>[] pidMatches4;
  static int Xor4(uint value){return (int)((value^(value>>16))&65535);}
  void IndexPid4(uint pid){
   for(int i=0;i<8;i++){
    if(!MatchesShiny(shinyKind4,i==0?2:1))continue;
    int key=Xor4(pid)^i;
    if(pidMatches4[key]==null)pidMatches4[key]=new List<uint>();
    pidMatches4[key].Add(pid);
   }
  }
  uint MatchedPid4(uint pair){return pidMatches4[Xor4(pair)][0];}
  void LabelPid4(ListViewItem item,uint pair){
   if(!shinyPid4.HasValue)return;
   var list=pidMatches4[Xor4(pair)];
   item.SubItems.Add(list[0].ToString("X8")+(list.Count>1?" +"+(list.Count-1):""));
   item.ToolTipText=String.Join("  ",list.ConvertAll(v=>v.ToString("X8")).ToArray());
  }
  internal void PlanPid4(uint pid,int kind,HashSet<uint> candidates,uint? trainer,Action<uint,uint> accept){
   shinyPid4=pid;shinyKind4=kind;accept4=accept;pidMatches4=new List<uint>[65536];
   cute4.Visible=lead4.Visible=nature4.Visible=false;
   groups4.SetBounds(16,cute4.Top,230,29);groups4.Visible=true;LayoutCharm4();
   groups4.Text=UI.T("所选 PID ","Selected PID ")+pid.ToString("X8");
   allPids4.Text=UI.T("全部 PID","All PIDs")+" ("+candidates.Count+")";
   Add(allPids4,252,cute4.Top,272,29);
   allPids4.Checked=allPids4.Enabled=multiplePids4=candidates.Count>1;
   grid.ShowItemToolTips=true;
   grid.Columns.Add("PID",110);
   int[] widths={78,74,58,58,48,89,95};
   for(int i=0;i<widths.Length;i++)grid.Columns[i].Width=widths[i];
   EventHandler rebuild=(o,e)=>{
    ClearRows();Array.Clear(pidMatches4,0,pidMatches4.Length);
    IndexPid4(pid);
    if(allPids4.Checked)foreach(uint other in candidates)if(other!=pid)IndexPid4(other);
   };
   allPids4.CheckedChanged+=rebuild;rebuild(null,EventArgs.Empty);
   fs.Checked=false;ft.Checked=trainer.HasValue;
   if(trainer.HasValue)tid.Value=trainer.Value&65535;
   Text+="    "+UI.T("任意|星星|方块|星星/方块","Any|Star|Square|Star/Square").Split('|')[kind];
   if(candidates.Count==1)PlanIds();
   else hint.Text=UI.T("勾选 TID 可固定编号。点击检索，一次匹配全部 PID。","Check TID to fix it, then search all PIDs.");
  }
  bool MatchPid4(uint pair){
   return CharmMatch(pair,charmStart,charmNature)&&(!shinyPid4.HasValue||pidMatches4[Xor4(pair)]!=null);
  }
  internal void SetStarterPlan(uint pid,uint pair,ulong boot,DateTime date,string buttons){
   plannedBoot=boot;
   initial.Checked=true;seed.Text=boot.ToString("X16");
   ft.Checked=fs.Checked=true;tid.Value=pair&65535;sid.Value=pair>>16;
   FindIds();
   if(grid.Items.Count>0)grid.Items[0].Selected=true;
   Text+="   PID "+pid.ToString("X8");
   hint.Text=Pair(pair)+"\n"+date.ToString("yyyy-MM-dd HH:mm:ss")+UI.T("\n启动按键  ","\nBoot buttons  ")+buttons;
  }
  void ClearRows(){if(armed==null){hasOrigin=false;currentFrame=-1;frameInfo.Text="";grid.Items.Clear();Selected();}}
  string IdPrompt(){
   if(grid.Items.Count>0)return UI.T("请选择一组 TID/SID","Select a TID/SID pair");
   if(!five&&!planning.Checked&&game==null)return UI.T("请先启动游戏，再按当前 Delay 检索 TID/SID","Start the game to search from the current Delay");
   return UI.T("请检索并选择一组 TID/SID","Search for and select a TID/SID pair");
  }
  void UpdateLaunch(){
   go.Text=UI.T("启动游戏","Start game");
   now.Text=UI.T("游戏未启动","Game not started");
   if(five){
    actual.Text="TID —     SID —";
    liveRng.Text=UI.T("初始 Seed  —    PID 帧  —    MT 帧  —","Initial seed  —    PID  —    MT  —");
   }
   go.Enabled=!searching&&(five||!planning.Checked||grid.SelectedItems.Count==1&&((Plan)grid.SelectedItems[0].Tag).When!=DateTime.MinValue);
  }
  void Selected(){
   CharmSelection();
   if(!five&&armed==null&&!searching)search.Enabled=planning.Checked||game!=null;
   bool selected=grid.SelectedItems.Count>0;
   times.Enabled=selected&&!searching;
   leadSeconds.Enabled=planning.Checked&&!searching;
   restart.Visible=!five&&game!=null&&planning.Checked;
   restart.Enabled=false;
   if(!five&&planning.Checked){
    var p=selected?(Plan)grid.SelectedItems[0].Tag:null;
    bool ready=p!=null&&p.When!=DateTime.MinValue;
    syncingLead=true;
    try{leadSeconds.Value=ready?(p.Lead<0?EstimateLead(p):p.Lead):0;}
    finally{syncingLead=false;}
    leadSeconds.Enabled=ready&&!searching;
    restart.Enabled=ready&&!searching;go.Enabled=ready;steps.Index=ready?1:0;
    hint.Text=ready?Pair(p.Id)+"\n"+UI.T("目标生成  ","Target  ")+p.When.ToString("yyyy-MM-dd HH:mm:ss")+
     UI.T("\n模拟启动  ","Launch  ")+StartTime(p).ToString("yyyy-MM-dd HH:mm:ss")+"\n"+
     (game==null?UI.T("启动后请停在等待画面","Wait at the final prompt."):
     launchedAt!=StartTime(p)?UI.T("点击「按计划重启」应用启动时间","Restart to apply launch time."):
     UI.T("在等待画面点击自动确认","Confirm at the final prompt.")):
     selected?(shinyPid4.HasValue?Pair(p.Id)+"    "+(ShinyType(MatchedPid4(p.Id),p.Id)==2?UI.T("方块","Square"):UI.T("星星","Star"))+"\n":"")+UI.T("点击 Seed to Time\n选择目标日期和时间","Open Seed to Time and choose a date and time"):IdPrompt();
    if(game==null)UpdateLaunch();
    return;
   }
   go.Enabled=selected;steps.Index=selected?1:0;
   hint.Text=selected?(five?UI.T("请停在确认主角名字的画面。","Advance to the target at name confirmation."):UI.T("请停在等待画面，先即时存档。\n然后点击自动确认。","Wait at the last line and click Confirm.")):
    IdPrompt();
   if(game==null)UpdateLaunch();
  }
  bool Sample(){
   if(game==null||game.HasExited)return false;
   if(!ram.Ready()||!ram.Read(0x3ffe6c,rev))return false;
   int addr=reader.SeedAddress((code=="ADAJ"||code=="APAJ")&&(rev[0]&15)==12);
   if(addr<0)return false;
   if(five){
    if(!ram.Read(addr,value))return false;
    position=BitConverter.ToUInt64(value,0);return position!=0;
   }
   int delayAddress=DsTrainer.DelayAddress(reader,code,(code=="ADAJ"||code=="APAJ")&&(rev[0]&15)==12);
   if(!ram.Read(delayAddress,value)||!ram.Read(0x3ffde8,clock)||!DsTrainer.Clock(clock,out rtc))return false;
   uint delay=BitConverter.ToUInt32(value,0);
   if(delay==0||delay>int.MaxValue)return false;
   if(delay<position||rtc<lastClock||rtc>lastClock.AddSeconds(1)){boundary=0;rtcEdges4.Clear();}
   else if(rtc!=lastClock){
    // RTC updates arrive in bursts. Smooth successive second boundaries, never across loads.
    if(boundary==0)rtcEdges4.Clear();
    int samples=rtcEdges4.Count;
    for(int i=0;i<samples;i++)rtcEdges4.Enqueue(rtcEdges4.Dequeue()+59.8261);
    rtcEdges4.Enqueue(delay);
    if(rtcEdges4.Count>12)rtcEdges4.Dequeue();
    long expected=(long)boundary+60;
    boundary=boundary!=0&&Math.Abs((long)delay-expected)<=20?
     (uint)Math.Min(delay,(expected*2+delay+1)/3):delay;
   }
   position=delay;lastClock=rtc;return true;
  }
  DateTime At(ulong delay){
   return rtc.AddSeconds(Math.Floor((delay-(double)boundary)/59.8261));
  }
  void ChooseTime(){
   if(five||armed!=null||searching||grid.SelectedItems.Count!=1)return;
   var row=grid.SelectedItems[0];var plan=(Plan)row.Tag;
   if(!planning.Checked){new SeedTimeWindow((uint)plan.Seed,plan.When.Year).Show(this);return;}
   using(var win=new SeedTimeWindow((uint)plan.Seed,(int)planYear.Value,(at,delay)=>{
    if(delay<=offset.Value){hint.Text=UI.T("Delay 必须大于偏移值","Delay must exceed offset.");return;}if(plan.When!=at||plan.Input!=delay-(uint)offset.Value)plan.Lead=-1;
    plan.When=at;plan.Input=delay-(uint)offset.Value;
    row.Text=delay.ToString();row.SubItems[1].Text=at.ToString("HH:mm:ss");Selected();if(accept4!=null)accept4(plan.Id,MatchedPid4(plan.Id));
   },uint.Parse(row.Text)))win.ShowDialog(this);
  }
  async void PlanIds(){
   int lo=(int)minDelay.Value,hi=(int)maxDelay.Value,year=(int)planYear.Value;
   // After 233 blocks the 24 possible hours have covered every Seed.
   hi=Math.Min(infinite4.Checked?int.MaxValue:hi,lo+233*65536-1);
   limit4=hi;found4=0;
   if(lo>hi){hint.Text=UI.T("最小 Delay 不能大于最大 Delay","Minimum Delay exceeds maximum Delay");return;}
   int t=ft.Checked?(int)tid.Value:-1,u=fs.Checked?(int)sid.Value:-1;
   if(t>=0&&u>=0&&shinyPid4.HasValue&&!MatchPid4((uint)t|((uint)u<<16))){
    ClearRows();
    hint.Text=UI.T("这组 TID/SID 无法让所选范围内的 PID 异色。取消勾选 SID 后再检索。","These IDs cannot make any candidate shiny. Uncheck SID and search again.");
    return;
   }
   ClearRows();ResultOrder.Reset(grid);searching=true;cancelPlan=false;scannedDelay=lo;
   Lock(true);search.Enabled=true;search.Text=UI.T("停止","Stop");go.Enabled=false;
   go.Text=game==null?UI.T("启动游戏","Start game"):UI.T("自动确认","Confirm");
   const int resultLimit=1500;
   hint.Text=UI.T("正在检索 TID/SID","Searching for IDs");
   await System.Threading.Tasks.Task.Run(()=>{
    var options=new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=Math.Min(12,Environment.ProcessorCount)};
    int batch=t<0&&u<0&&!shinyPid4.HasValue&&charmStart<0?1:64;
    for(int first=lo;first<=hi&&!cancelPlan;first+=batch){
     int n=Math.Min(batch,hi-first+1);
     var hits=new System.Collections.Generic.List<ListViewItem>[n];
     System.Threading.Tasks.Parallel.For(0,n,options,k=>{
      int d=first+k;
      // Hour h at d duplicates hour h+1 at d-65536, except for h=23.
      uint firstHour=d-lo>=65536?23u:0u;
      for(uint ab=0;ab<256&&!cancelPlan;ab++){
       for(uint hour=firstHour;hour<24;hour++){
        uint start=unchecked((ab<<24)+(hour<<16)+(uint)(d+year-2000));
        uint pair=DsTrainer.Pair4(start);
        if(t>=0&&(pair&65535)!=t||u>=0&&(pair>>16)!=u||!MatchPid4(pair))continue;
        if(hits[k]==null)hits[k]=new System.Collections.Generic.List<ListViewItem>();
        hits[k].Add(new ListViewItem(new[]{d.ToString(),"—",(pair&65535).ToString("D5"),(pair>>16).ToString("D5"),(((pair&65535)^(pair>>16))>>3).ToString("D4"),start.ToString("X8")}){Tag=new Plan{Id=pair,Seed=start}});
        if(hits[k].Count==resultLimit)return;
       }
      }
     });
     scannedDelay=first+n-1;
     foreach(var group in hits)if(group!=null)foreach(var hit in group){
      pending4.Enqueue(hit);found4++;
      if(found4==resultLimit)return;
     }
    }
   });
   if(IsDisposed)return;
   FlushHits4();searching=false;Lock(false);search.Text=UI.T("检索","Search");Selected();
   if(cancelPlan)hint.Text=UI.T("检索已停止，已保留 ","Stopped. Matches retained ")+found4+UI.T(" 条结果","");
   else if(found4==0)hint.Text=charmStart>=0&&(t>=0||u>=0)?
    UI.T("没有同时符合指定 ID 和迷人身躯的结果\n请放宽 TID/SID 条件或扩大 Delay 范围","No IDs match both filters. Relax TID/SID or widen the Delay range"):
    UI.T("未找到匹配结果","No matches")+"   Delay "+lo+"–"+hi+(shinyPid4.HasValue&&t>=0&&u<0?
     "\n"+(allPids4.Checked?allPids4.Text:"PID "+shinyPid4.Value.ToString("X8"))+"   TID "+t.ToString("D5")+UI.T("，可取消勾选 TID",", try unchecking TID"):"");
   else if(found4==1)grid.Items[0].Selected=true;
   else if(found4==resultLimit)hint.Text=UI.T("显示前 1500 条，请选择一组 TID/SID","First 1,500 matches. Select a pair.");
  }
  void FindIds(){
   ClearRows();ResultOrder.Reset(grid);
   ulong state=0;
   int first=0;
   if(five&&initial.Checked){
    if(!ulong.TryParse(seed.Text.Trim(),NumberStyles.HexNumber,null,out state)){hint.Text=UI.T("请输入十六进制 Seed。","Enter a hex seed.");return;}
    frameOrigin=state;
    first=DsTrainer.Intro(state,sequel);
    for(int i=0;i<first;i++)state=DsTrainer.Next(state);
   }else{
    if(!Sample()||!five&&boundary==0){hint.Text=UI.T("等待游戏时钟同步后再检索","Wait for clock sync.");return;}
    state=position;
   }
   if(five){if(!initial.Checked)frameOrigin=state;hasOrigin=true;currentFrame=-1;}
   int skip=(int)offset.Value;
   ulong input=state;
   if(five)for(int i=0;i<skip;i++)state=DsTrainer.Next(state);
   int total=0;
   grid.BeginUpdate();
   try{
    for(int i=0;i<(int)count.Value;i++){
     ulong target=five?input:position+300+(uint)i;
     uint index=five?(uint)(first+skip+i):(uint)target+(uint)skip;
     DateTime at=five?DateTime.MinValue:At(index);
     ulong origin=five?state:DsTrainer.Seed(at,index);
     uint id=five?DsTrainer.Pair5(origin):DsTrainer.Pair4((uint)origin);
     if(five){input=DsTrainer.Next(input);state=DsTrainer.Next(state);}
     if(ft.Checked&&(id&65535)!=tid.Value||fs.Checked&&(id>>16)!=sid.Value||!MatchPid4(id))continue;
     if(++total>1500)break;
     var row=new ListViewItem(index.ToString());
     if(!five)row.SubItems.Add(at.ToString("HH:mm:ss"));
     row.SubItems.Add((id&65535).ToString("D5"));row.SubItems.Add((id>>16).ToString("D5"));
     row.SubItems.Add((((id&65535)^(id>>16))>>3).ToString("D4"));
     row.SubItems.Add(origin.ToString(five?"X16":"X8"));
     LabelPid4(row,id);
     row.Tag=new Plan{Id=id,Seed=origin,Input=NameAdvance==0?target:DsTrainer.Next(target),PressFrame=first+i+NameAdvance,When=at};grid.Items.Add(row);
    }
   }finally{grid.EndUpdate();}
   hint.Text=total==0?UI.T("没有匹配结果，请调整检索条件","No matches. Adjust the filters"):total>1500?UI.T("显示前 1500 条，请选择一组 TID/SID","First 1,500 matches. Select a pair."):IdPrompt();
  }
  void Lock(bool busy){
   if(!five){cute4.Enabled=!busy;lead4.Enabled=nature4.Enabled=!busy&&cute4.Checked;}
   foreach(Control c in new Control[]{grid,search,ft,fs,count,offset,initial})c.Enabled=!busy;
   restart.Enabled=!busy&&grid.SelectedItems.Count==1&&((Plan)grid.SelectedItems[0].Tag).When!=DateTime.MinValue;
   leadSeconds.Enabled=!busy&&planning.Checked;
   infinite4.Enabled=!busy;allPids4.Enabled=!busy&&multiplePids4;
   planning.Enabled=!busy;times.Enabled=!busy&&grid.SelectedItems.Count==1;
   if(!five){count.Enabled=!busy&&!planning.Checked;minDelay.Enabled=planYear.Enabled=!busy&&planning.Checked;maxDelay.Enabled=minDelay.Enabled&&!infinite4.Checked;}
   tid.Enabled=ft.Checked&&!busy;sid.Enabled=fs.Checked&&!busy;seed.Enabled=initial.Checked&&!busy;
   go.Text=busy?UI.T("停止","Stop"):UI.T("自动确认","Confirm");
  }
  void Stop(string text){
   Speed4(false);Trace4("stop",armed,text);armed=null;sent=false;timer.Interval=100;Lock(false);hint.Text=text;steps.Index=2;
  }
  bool AlreadyMatched4(Plan plan){
   uint id;
   if(five||!uint.TryParse(lastId,out id)||id==0||id!=plan.Id)return false;
   if(accept4!=null)accept4(id,MatchedPid4(id));
   Trace4("existing-match",plan,Pair(id));
   hint.Text=UI.T("已命中   ","Matched   ")+Pair(id);
   steps.Index=2;monitor.Text="";
   return true;
  }
  void Arm(){
   if(armed!=null){
    if(!five&&sent)checkStopped4=armed;
    Stop(UI.T("已停止。","Stopped."));return;
   }
   if(grid.SelectedItems.Count!=1)return;
   if(!Sample()){hint.Text=UI.T("等待游戏数据","Waiting for game data");return;}
   var plan=(Plan)grid.SelectedItems[0].Tag;
   if(five&&plannedBoot.HasValue&&(liveFrame<0||liveOrigin!=plannedBoot.Value)){ShowProgress();return;}
   if(five&&position!=plan.Input){
    ShowProgress();return;
   }
   if(!five&&ReadIds()&&AlreadyMatched4(plan)){checkStopped4=null;return;}
   Trace4("arm",plan);
   if(!five&&boundary==0){
    hint.Text=UI.T("等待游戏时钟同步，下一秒再点自动确认","Clock syncing. Retry next second.");return;
   }
   if(!five&&position>plan.Input){
    hint.Text=UI.T("已错过按 A 的 Delay ","Missed A at delay ")+plan.Input+UI.T("，当前 ",". Current ")+position+UI.T("\n请读取本次启动后的即时存档","\nLoad a state from this run.");return;
   }
   if(!five){
    Monitor4(plan);
    ulong target=plan.Input+(uint)offset.Value;
    var expected=EmulatorTime4(target)??At(target);
    alignClock4=planning.Checked&&launchedAt==StartTime(plan)&&ClockBridge4()&&plan.Input-position>=240&&Math.Abs((expected-plan.When).TotalSeconds)<=5;
    settleUntil4=0;
    if(!alignClock4&&expected!=plan.When&&!PossibleSecond4(target,plan.When)){
     hint.Text=UI.T("目标生成  ","Target  ")+plan.When.ToString("yyyy-MM-dd HH:mm:ss")+
      UI.T("\n预计生成  ","\nExpected  ")+expected.ToString("yyyy-MM-dd HH:mm:ss")+
      (plan.Input-position<240?UI.T("\n请读取更早的即时存档","\nLoad an earlier state."):
       UI.T("\n请核对启动时间和即时存档日期","\nCheck launch time and state date."));
     Trace4("mismatch",plan,hint.Text);return;
    }
    int parity=(int)((plan.Input+(uint)offset.Value)&1);
    if(ParityConflict4(plan.Input+(uint)offset.Value)){
     hint.Text=UI.T("预计命中 Delay ","Expected Delay ")+Parity(Predicted)+UI.T("，目标 "," / target ")+Parity(parity)+
      UI.T("\n请从较早的存档调整操作，观察奇偶变化。\n到等待画面后再确认。","\nChange inputs from an earlier state.\nRetry at the final prompt.");
     Trace4("parity-mismatch",plan,hint.Text);return;
    }
   }
   if(!ReadIds()||AlreadyMatched4(plan))return;
   game.Refresh();handle=game.MainWindowHandle;
   if(handle==IntPtr.Zero||five&&(!SetForegroundWindow(handle)||GetForegroundWindow()!=handle)){
    hint.Text=UI.T("请先切回 melonDS。","Activate melonDS.");return;
   }
   armedEpoch=epoch;
   waitReview=five?UI.T("确认主角名字","Name confirmation"):
    UI.T("开始等待  ","Started  ")+rtc.ToString("HH:mm:ss")+"    Delay "+position+
    "\nA   Delay "+plan.Input+UI.T("    偏移值 ","    Offset ")+offset.Value+"\n"+parityInfo.Text;
   checkStopped4=null;before=lastId;armed=plan;Lock(true);steps.Index=1;
   deadline=DateTime.UtcNow.AddSeconds(five?3:(plan.Input-position)/55.0+30);
   TickGame();
  }
  bool ReadIds(){
   if(!ram.Snapshot(full))return false;
   var members=reader.Nds(full);tracker.UpdateNdsTeam(reader.NdsPanel(full,members),game);lastId=members[1];
   uint id;
   actual.Text=uint.TryParse(lastId,out id)&&id!=0?Pair(id):"TID —     SID —";
   return true;
  }
  async void Press(){
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(game.HasExited||five&&GetForegroundWindow()!=handle||game.MainWindowHandle!=handle||
      !PostMessage(handle,0x100,(IntPtr)key,(IntPtr)scan)){
    Stop(UI.T("按键未发送。","Input cancelled."));return;
   }
   if(!five)waitReview+=UI.T("\n已发 A  ","\nA sent  ")+rtc.ToString("HH:mm:ss")+"    Delay "+position;
   pressedPhase=phase.Stable;Trace4("A",armed,"phase="+pressedPhase+" parity="+Predicted);sent=true;steps.Index=2;timer.Interval=100;deadline=DateTime.UtcNow.AddSeconds(60);
   hint.Text=UI.T("已按 A，等待游戏写入 ID。","A pressed. Waiting for IDs.");
   try{await System.Threading.Tasks.Task.Delay(52);}
   finally{
    if(!game.HasExited)PostMessage(handle,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  void VerifyPair(uint id){
   Trace4("result",armed,Pair(id));
   if(id==armed.Id){if(accept4!=null)accept4(id,MatchedPid4(id));if(!five)Observe4((long)armed.Input+(int)offset.Value);Trace4("match",armed,Pair(id));Stop(UI.T("已命中   ","Matched   ")+Pair(id));return;}
   if(five){Stop((initial.Checked?IdOutcome(armed,id,200000):null)??(UI.T("未命中   ","Missed   ")+Pair(id)));return;}
   // Preserve the target seed and delay. Only adjust the time of the A press.
   int delta=0,seconds=0,hits=0;
   long target=(long)armed.Input+(int)offset.Value;

   for(int t=-6;t<=6;t++){
    var when=armed.When.AddSeconds(t);
    for(int d=-300;d<=300;d++){
     if(Math.Abs(t-d/59.8261)>1.1)continue;
     if(target+d<0||DsTrainer.Pair4(DsTrainer.Seed(when,(uint)(target+d)))!=id)continue;
     hits++;delta=d;seconds=t;
    }
   }
   if(hits==1){
    Observe4(target+delta);
    Trace4("decoded",armed,String.Format("seed={0:X8} delay={1} delta={2} seconds={3}",DsTrainer.Seed(armed.When.AddSeconds(seconds),(uint)(target+delta)),target+delta,delta,seconds));
    if((delta&1)!=0){
     Stop(Pair(id)+UI.T("\nDelay 奇偶不符，请对照操作记录重试","\nDelay parity differs. Check the input log."));return;
    }
   }
   int corrected=(int)offset.Value+delta;
   if(hits!=1||seconds!=0||corrected<0||corrected>offset.Maximum||corrected>=target){
    Stop(hits==1&&seconds!=0?UI.T("命中时间相差 ","Time difference ")+seconds+UI.T(" 秒，请核对启动时间。"," s. Check the startup time."):
     UI.T("无法确定偏移值，已保留目标。","Offset uncertain. Target retained."));return;
   }
   for(int i=grid.Items.Count-1;i>=0;i--){
    var row=grid.Items[i];var plan=(Plan)row.Tag;
    if(plan.When==DateTime.MinValue)continue;
    if((long)plan.Input<=delta){row.Remove();continue;}
    plan.Input=(ulong)((long)plan.Input-delta);
   }
   offset.Value=corrected;
   Stop(UI.T("偏移值已更新为 ","Offset updated to ")+corrected+UI.T("。请读取即时存档，再点击自动确认。",". Load the state and confirm again."));
  }
  void TickGame(){
   if(five)readSeed5.Enabled=game!=null&&armed==null;
   if(searching)FlushHits4();
   if(searching)hint.Text=UI.T("正在检索 TID/SID","Searching for IDs")+"\nDelay  "+scannedDelay+" / "+limit4+UI.T("\n已找到 ","\nMatches ")+found4;
   if(game==null){
    group.Plan(this,tools,follow.Checked);
    UpdateLaunch();
    return;
   }
   if(game.HasExited){if(five){Close();return;}CloseHistory();game=null;armed=null;sent=false;Lock(false);Selected();return;}
   if(armed==null)Place(game,follow,tools);
   if(!Sample()){
    if(!five){boundary=0;phase.Reset();parityInfo.Text="";}
    if(armed!=null)Stop(UI.T("游戏状态已变。","Game state changed."));
    if(connected&&!(five&&initial.Checked)&&(five||!planning.Checked))ClearRows();
    if(five){frameInfo.Text="";ResetLua();go.Enabled=false;}
    connected=false;now.Text=UI.T("等待游戏数据","Waiting for game data");actual.Text="";return;
   }
   if(!five){
    Plan chosen=armed??(grid.SelectedItems.Count==1?(Plan)grid.SelectedItems[0].Tag:null);
    if(chosen!=null&&chosen.When==DateTime.MinValue)chosen=null;
    Monitor4(chosen);
    if(!connected||loggedBoundary!=boundary){loggedBoundary=boundary;Trace4(boundary==0?"sync":"second",chosen);}
    uint currentId;
    monitor.Text=chosen!=null&&uint.TryParse(lastId,out currentId)&&currentId!=0&&currentId==chosen.Id?"":boundary==0?UI.T("时钟同步中","Syncing"):chosen==null?(Program.DebugMode?"RTC Δ "+(position-boundary):""):
     "A "+chosen.Input+UI.T("   预计生成 ","   Expected ")+(EmulatorTime4(chosen.Input+(uint)offset.Value)??At(chosen.Input+(uint)offset.Value)).ToString("HH:mm:ss");
   }
   connected=true;
   now.Text=five?UI.T("当前 Seed  ","Current seed  ")+position.ToString("X16"):
    rtc.ToString("yyyy-MM-dd  HH:mm:ss")+"     Delay "+position;
   if(armed==null){
    if(five){ReadRng();ShowProgress();}
    if(DateTime.UtcNow>=nextRead){
     bool read=ReadIds();nextRead=DateTime.UtcNow.AddMilliseconds(500);
     if(checkStopped4!=null){
      if(epoch!=armedEpoch||DateTime.UtcNow>deadline||grid.SelectedItems.Count!=1||grid.SelectedItems[0].Tag!=checkStopped4||
         read&&AlreadyMatched4(checkStopped4))checkStopped4=null;
     }
    }
    return;
   }
   if(DateTime.UtcNow>deadline){Stop(UI.T("等待超时，未能核对。","Timed out."));return;}
   if(sent){
    uint id;
    if(ReadIds()&&uint.TryParse(lastId,out id)&&id!=0&&(before!=lastId||NameAdvance!=0&&id==armed.Id))
     VerifyPair(id);
    return;
   }
   if(!five&&epoch!=armedEpoch){Stop(UI.T("已读档或帧序列中断，已停止。","Frame sequence changed. Stopped."));return;}
   if(!five&&settleUntil4>position&&position<armed.Input&&game.MainWindowHandle==handle){
    hint.Text=UI.T("正在核对模拟器时钟","Checking emulator clock");return;
   }
   if(five?GetForegroundWindow()!=handle:boundary==0||game.MainWindowHandle!=handle){
    Stop(UI.T("窗口或时钟变化，已停止。","Focus or clock changed."));return;
   }
   if(!five&&position<armed.Input){
    var left=armed.Input-position;
    if(alignClock4&&left<=420&&left>=220)AlignClock4();
    Speed4(left>(accelerating?120UL:180UL));
    int interval=accelerating?15:left<24?1:left<=180?25:100;
    if(timer.Interval!=interval)timer.Interval=interval;
    hint.Text=Pair(armed.Id)+"\n"+(accelerating?UI.T("加速中  ","Fast-forward  "):"")+UI.T("剩余 Delay  ","Remaining Delay  ")+left;return;
   }
   Speed4(false);
   if(ParityConflict4(armed.Input+(uint)offset.Value)){
    Stop(UI.T("预计命中 Delay ","Expected Delay ")+Parity(Predicted)+UI.T("，与目标奇偶不符，未按 A。"," differs from target. No A sent."));return;
   }
   if(position!=armed.Input){
    Stop(five?UI.T("已错过目标，未发送按键。","Target passed. No input sent."):
     UI.T("已错过按 A 的 Delay ","Missed A at Delay ")+armed.Input+UI.T("，当前 ",". Current ")+position);return;
   }
   if(!five){
    uint targetDelay=(uint)armed.Input+(uint)offset.Value;
    var timerTime=EmulatorTime4(targetDelay);
    var expected=timerTime??At(targetDelay);
    if(!timerTime.HasValue&&expected!=armed.When&&PossibleSecond4(targetDelay,armed.When)){
     Trace4("rtc-edge",armed,"estimated="+expected.ToString("HH:mm:ss"));
    }else if(expected!=armed.When){
     Stop("Delay "+position+UI.T(" 已到，时间不符，未按 A"," reached. Time mismatch. No A sent.")+
      UI.T("\n预计生成 ","\nExpected ")+expected.ToString("HH:mm:ss")+UI.T("   目标 ","   Target ")+armed.When.ToString("HH:mm:ss")+
      UI.T("\n请读档后核对启动提前秒数","\nReload and check the launch lead."));return;
    }
    if(DsTrainer.Seed(armed.When,targetDelay)!=armed.Seed){
     Stop(UI.T("时间与 Delay 对应的 Seed 不符，未按 A","Seed mismatch. No A sent."));return;
    }
   }
   Press();
  }
 }
}

// PokéFinder Core/Gen4/Tools/SeedToTimeCalculator4.cpp
internal sealed class SeedTimeWindow:Form {
 readonly TextBox seed=new TextBox{MaxLength=8,CharacterCasing=CharacterCasing.Upper};
 readonly NumericUpDown year=new NumericUpDown{Minimum=2000,Maximum=2099};
 readonly NumericUpDown second=new NumericUpDown{Maximum=59,Enabled=false};
 readonly CheckBox limit=new CheckBox{Text=UI.T("固定秒数","Second")};
 readonly ListView rows=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false};
 readonly Label count=new Label();
 void Put(Control c,int x,int y,int width,int height){
  c.SetBounds(x,y,width,height);Controls.Add(c);
 }
 readonly uint? plannedDelay;
 internal SeedTimeWindow(uint? value=null,int y=0,Action<DateTime,uint> choose=null,uint? selectedDelay=null){
  plannedDelay=selectedDelay;
  Text="Seed to Time";StartPosition=FormStartPosition.CenterParent;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
  ClientSize=new Size(484,488);MinimumSize=Size;
  Put(new Label{Text="Seed"},16,12,118,24);
  Put(new Label{Text=UI.T("年份","Year")},148,12,88,24);
  Put(limit,250,9,106,26);
  year.Value=y>=2000&&y<=2099?y:DateTime.Now.Year;
  Put(seed,16,39,120,30);Put(year,148,39,90,30);Put(second,250,39,88,30);
  var go=new Button{Text=UI.T("反查时间","Search")};UI.PrimaryButton(go);
  Put(go,350,35,118,34);AcceptButton=go;
  rows.Columns.Add(UI.T("日期","Date"),155);rows.Columns.Add(UI.T("时间","Time"),144);
  rows.Columns.Add("Delay",116);
  Put(rows,16,84,452,354);rows.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
  Put(count,16,450,452,28);count.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
  if(choose!=null){
   seed.ReadOnly=true;year.Enabled=!plannedDelay.HasValue;rows.MultiSelect=false;count.Width=280;
   var use=new Button{Text=UI.T("使用此时间","Use time")};UI.PrimaryButton(use);
   Put(use,310,446,158,34);use.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;
   Action apply=()=>{if(rows.SelectedItems.Count!=1)return;var row=rows.SelectedItems[0];
    choose((DateTime)row.Tag,uint.Parse(row.SubItems[2].Text));Close();};
   use.Click+=(o,e)=>apply();rows.DoubleClick+=(o,e)=>apply();
  }
  EventHandler clear=(o,e)=>{rows.Items.Clear();count.Text="";};
  seed.TextChanged+=clear;year.ValueChanged+=clear;second.ValueChanged+=clear;
  limit.CheckedChanged+=(o,e)=>{second.Enabled=limit.Checked;clear(o,e);};
  go.Click+=(o,e)=>SearchTimes();
  if(value.HasValue){seed.Text=value.Value.ToString("X8");SearchTimes();}
 }
 void SearchTimes(){
  uint target;
  rows.Items.Clear();
  if(!uint.TryParse(seed.Text.Trim(),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out target)){
   count.Text=UI.T("请输入十六进制 Seed","Enter a hexadecimal seed.");return;
  }
  int y=(int)year.Value,cd=(int)(target>>16)&255,h=Math.Min(cd,23);
  if(plannedDelay.HasValue)h=(cd-(int)((plannedDelay.Value+y-2000)>>16))&255;
  long delay=plannedDelay.HasValue?(long)plannedDelay.Value:(target&65535)+(long)(cd-h)*65536+2000-y;
  if(delay<0&&h>0){h--;delay+=65536;}
  if(delay<0){count.Text=UI.T("Delay 为负，请调低年份","Negative delay. Choose an earlier year.");return;}
  rows.BeginUpdate();
  try{
   for(var day=new DateTime(y,1,1);day.Year==y;day=day.AddDays(1)){
    for(int minute=0;minute<60;minute++){
     int sec=((int)(target>>24)-day.Month*day.Day-minute)&255;
     if(sec>59||limit.Checked&&sec!=second.Value)continue;
     var at=day.AddSeconds(h*3600+minute*60+sec);
     if(DsTrainer.Seed(at,(uint)delay)!=target)continue;
     rows.Items.Add(new ListViewItem(new[]{at.ToString("yyyy-MM-dd"),at.ToString("HH:mm:ss"),delay.ToString()}){Tag=at});
    }
   }
  }finally{rows.EndUpdate();}
  count.Text=rows.Items.Count.ToString("N0")+UI.T(" 条"," matches");
 }
}
