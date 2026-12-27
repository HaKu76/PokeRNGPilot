using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Exercise the actual polling path with command snapshots. No emulator,
// foreground-window calls, timer loop, input, or persistent player data.
static class TrackerCapture {
 const BindingFlags I=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
 const BindingFlags S=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string folder);
 static Type type;
 static Form panel;
 static string code;
 static object Get(string name){return type.GetField(name,I).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,I).SetValue(panel,value);}
 static void Check(bool pass,string why){if(!pass)throw new Exception(code+" "+why);}
 static string[] members={"","","1 21 5 0 20 0 0 0 0 0 10 0 33 20 0 0 0 0 0 0","-","-","-","-","-","-","0 0 1 17 2 20"};
 static string Command(int turn,string seed,bool hit){
  int count=((DataGridView)Get("table")).Rows.Count;
  string row=hit?"\nPoke|HIT|50000|0||4":"\nPoke|X0|50000|2||1";
  row+="|4";
  return "#002    Lv.5    HP 20 / 20    T"+turn+"\n"+seed+"    +0\nTarget\nRolls"+
   String.Concat(Enumerable.Repeat(row,count));
 }
 static void Poll(string result){
  type.GetMethod("ApplyPrediction",I).Invoke(panel,new object[]{result,(string[])members.Clone()});
 }
 static void Steps(string folder){
  const ulong frame=0x4454000300000100UL;
  const uint seed=0xfc11235c,after=0x413a769f;
  var steps=type.Assembly.GetType("CaptureSteps");
  Func<object> start=()=>Activator.CreateInstance(steps,new object[]{"target"});
  var session=start();
  Func<string,ulong,uint,int,bool,string> poll=(id,cursor,state,left,hit)=>
   steps.GetMethod("Poll",I).Invoke(session,new object[]{id,cursor,state,left,hit}).ToString();
  Check(poll("target",0,seed,1,false)=="Wait","no step while running");
  Check(poll("target",frame,seed,1,false)=="Step","first step");
  Check(poll("target",frame,seed,1,false)=="Wait","wait for acknowledgement");
  Check(poll("target",frame+1,seed,1,false)=="Step","one frame with no RNG call");
  Check(poll("target",frame+2,after,0,true)=="Hit","stop on exact draw");
  foreach(string error in new[]{"identity","reload","skip","distance","seed","stalled","miss"}){
   session=start();
   poll("target",frame,seed,1,false);
   string action=poll(error=="identity"?"other":"target",
    error=="reload"?frame+(1UL<<32)+1:error=="skip"?frame+2:frame+1,
    error=="seed"||error=="stalled"?seed:after,error=="distance"?2:error=="stalled"?1:0,
    error!="miss"&&error!="distance"&&error!="stalled");
   if(error=="stalled")
    for(ulong i=2;i<=25;i++)action=poll("target",frame+i,seed,1,false);
   Check(action=="Stop","no step after "+error);
  }
  using(var map=MemoryMappedFile.CreateNew(null,8203*8))
  using(var view=map.CreateViewAccessor()){
   Func<bool,bool> send=key=>(bool)steps.GetMethod("Send",S).Invoke(null,new object[]{view,frame,key});
   view.Write(8,frame);view.Write(8201*8,frame);
   Check(!send(false),"incompatible build");
   view.Write(8200*8,0x43545031UL);
   Check(send(false)&&view.ReadUInt64(8202*8)>>63==0&&!send(true),"neutral request is exclusive");
   view.Write(8202*8,0UL);
   Check(send(true)&&view.ReadUInt64(8202*8)>>63==1,"explicit A");
   view.Write(8202*8,0UL);view.Write(8,frame+1);
   Check(!send(true),"frame already changed");
   view.Write(8,frame);
   Set("frames",view);Set("Channel",Path.Combine(folder,code));
   members[8]="2 23 5";
   Poll(Command(3,"FC11235C",false));
   Check(((Button)Get("advance")).Enabled,"advance unavailable");
   type.GetMethod("ToggleAdvance",I).Invoke(panel,null);
   type.GetMethod("ContinueAdvance",I).Invoke(panel,new object[]{frame});
   Check((uint)view.ReadUInt64(8202*8)==(uint)(frame&0xffffffff)&&view.ReadUInt64(8202*8)>>63==0,"neutral advance");
   Poll("bag");
   type.GetMethod("ContinueAdvance",I).Invoke(panel,new object[]{frame});
   Check(view.ReadUInt64(8202*8)==0&&Get("aim")==null&&!((Button)Get("confirm")).Enabled,"cancel on menu exit");
   Set("pending",true);Set("sent",DateTime.UtcNow.AddMinutes(-5));
   Poll("busy");
   Check((bool)Get("pending"),"pause must not time out a throw");
   Set("pending",false);
   Set("frames",null);
  }
 }
 static void Replay(string file){
  bool dp=code.StartsWith("AD")||code.StartsWith("AP"),five=code.StartsWith("IR");
  var changes=(ListView)Get("changes");
  var confirm=(Button)Get("confirm");
  Set("members",members);
  Set("captureLog",file);
  members[8]="2 22 5 0 20 0 0 0 0 0 20 0 44 30 0 0 0 0 0 0";
  string first=Command(1,five?"BB004D4B698851DC":"FC11235C",true);
  string next=Command(2,five?"0DD1A8AB1F98DC2E":"413A769F",true);
  Poll(first);
  Check(confirm.Enabled==dp,"premature or missing manual confirmation");
  Poll(first);Poll(first);
  Check(confirm.Enabled&&changes.Items.Count==0,"baseline");
  Check(((Label)Get("route")).Text.Contains("4"),"catch check calls");
  if(code.StartsWith("IP")){
   Poll(first.Replace("Lv.5","Lv.10"));
   var names=(string[])Get("names");
   Check(names[20].EndsWith("11–21")&&names[21].EndsWith("22–43")&&names[22].EndsWith("44–100"),"Level Ball boundaries");
   Poll(first.Replace("Lv.5","Lv.50"));
   Check(names[20].EndsWith("51–100")&&names[21].EndsWith("—")&&names[22].EndsWith("—"),"unreachable Level Ball bonus");
  }
  if(!five){
   string safari=first.Substring(0,first.IndexOf("\nPoke"))+"\nSafari|HIT|50000|0||4|0";
   Poll(safari);Poll(safari);
   Check(!confirm.Enabled&&!((Button)Get("advance")).Enabled,"unverified Safari command");
  }
  {
   foreach(string suffix in new[]{"|0","|3","|-1",""}){
    Poll(first.Replace("||4|4","||4"+suffix));
    Check(!confirm.Enabled,"wrong menu "+suffix);
   }
   Poll(first);
   Check(confirm.Enabled,"matching menu");
  }
  Set("pending",true);Set("expected","2 22");Set("throwTurn",1);Set("sentBall","Poke");Set("sent",DateTime.UtcNow);
  Poll("busy");
  Check(!confirm.Enabled&&(bool)Get("pending"),"transition");
  members[2]=members[2].Replace("33 20","33 19");
  members[9]="1 0 1 17 1 20";
  Poll(next);
  Check(changes.Items.Count==0,"unstable sample");
  Poll("busy");Poll(next);
  Check(changes.Items.Count==0,"gap must interrupt the sample pair");
  Poll(next);Poll(next);
  Check(!(bool)Get("pending")&&confirm.Enabled,"retry after unsuccessful throw");
  Check(changes.Items.Count==1&&(int)changes.Items[0].Tag==(five?2:1),"lost or repeated RNG delta");
  string action=changes.Items[0].SubItems[2].Text;
  Check(action.Contains("Poke")&&action.Contains("PP")&&action.Contains("1→2")&&action.Contains("−1"),action);
  Set("last",null);Poll(next);Poll(next);
  Check(changes.Items.Count==1,"repaint duplicate");
  Set("manualSample",true);Poll(next);
  Check(changes.Items.Count==2&&(int)changes.Items[0].Tag==0,"unchanged manual sample");
  members[8]=members[8].Replace("2 22 ","2 23 ");
  Poll(next);Poll(next);
  Check(changes.Items.Count==0&&(int)Get("measured")==-1,"same prediction, new PID");
  members[8]="-";Poll(next);
  Check(!confirm.Enabled,"missing opponent");
  members[8]="3 23 5";Poll(next);
  Check(!confirm.Enabled,"wrong species");
  Check(File.ReadAllLines(file).Count(s=>s.Contains("\tchange\t"))==2,"debug log");
  Set("pending",true);Set("expected","2 23");Set("previousCount",1);Set("sent",DateTime.UtcNow);
  type.GetMethod("ApplyPrediction",I).Invoke(panel,new object[]{"connecting",null});
  Check((bool)Get("pending")&&!confirm.Enabled,"lost pending after missed snapshot");
  members[3]="2 23 5";
  Poll("waiting");Poll("waiting");
  Check(!(bool)Get("pending")&&Get("verified")!=null&&!confirm.Enabled,"caught");
  Check(File.ReadAllLines(file).Count(s=>s.Contains("\tcaught\t"))==1,"caught logged once");
  members[3]="-";
  if(dp)Steps(Path.GetDirectoryName(file));
  if(code=="CPUJ"){
   members[8]="2 22 5";
   foreach(string pair in new[]{"4 914A71B0","4 914A71B0","gap","4 914A71B0","4 914A71B0",
    "5 510962C0","5 7D95EC33","5 7D95EC33","gap","6 222EB7D0","6 C4C60403","6 C4C60403",
    "7 369E1B3C","7 BA0640FF","7 BA0640FF"}){
    var fields=pair.Split();
    Poll(pair=="gap"?"busy":Command(int.Parse(fields[0]),fields[1],false));
   }
   Check(changes.Items.Cast<ListViewItem>().Select(x=>(int)x.Tag).SequenceEqual(new[]{12,16,17}),"Platinum replay");
   Check(!confirm.Enabled,"incorrect prediction");
  }
 }
 [STAThread] static int Main(string[] args){
  string folder=Path.GetFullPath(args.Length>1?args[1]:"build/Nds");
  var app=Assembly.LoadFrom(Path.Combine(folder,"PokeRNGPilot.exe"));
  if(!SetDllDirectory(folder))throw new Exception("DLL folder");
  type=app.GetType("CapturePanel");
  var debug=app.GetType("Program").GetField("DebugMode",S);
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-capture-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,temp.FullName);
   foreach(var game in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    code=game;
    members[2]=members[2].Replace("33 19","33 20");members[9]="0 0 1 17 2 20";
    debug.SetValue(null,false);
    using(panel=(Form)Activator.CreateInstance(type,I,null,new object[]{null,null,code},null)){
     ((Timer)Get("tick")).Stop();
     debug.SetValue(null,true);
     try{Replay(Path.Combine(temp.FullName,code+".tsv"));}
     finally{
      ((Timer)Get("tick")).Dispose();
      ((Form)Get("tools")).Dispose();
      type.GetMethod("endCapture",S).Invoke(null,null);
     }
    }
   }
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(code+" "+ex.GetBaseException());return 1;}
  finally{temp.Delete(true);}
 }
}
