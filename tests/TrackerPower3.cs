using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Ironmon MoveData.lua, DataHelper.lua and Utils.lua. Exercise the panel against
// synthetic rows only. The optional source check needs the upstream checkout.
static class TrackerPower3 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static readonly int[] fixedMoves={12,32,49,68,69,82,90,101,117,149,162,243,283,329};
 static readonly int[] ohko={12,32,90,329};
 static readonly Dictionary<int,string> markers=new Dictionary<int,string>{
  {67,"WT"},{175,"<HP"},{179,"<HP"},{216,">FR"},{217,"RNG"},{218,"<FR"},
  {222,"RNG"},{237,"VAR"},{255,"100x"},{284,">HP"},{323,">HP"}
 };
 static Type type;
 static Control panel;
 static string code;
 static string[] info;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool ok,string why){if(!ok)throw new Exception(code+" "+panel.Width+" "+why);}
 static long[] Slot(int index){return ((long[][])Get("slots"))[index];}
 static string Base(int id){return info[id-1].Split()[1];}
 static string Power(int id,long[] user){return (string)Call("MovePower",id,user,0,Base(id));}
 static void Expect(int id,long[] user,string expected){
  var got=Power(id,user);
  Check(got==expected,"move "+id+" expected "+expected+", got "+got);
 }
 static void Accuracy(long[] user,string expected){
  foreach(int id in ohko){
   var got=(string)Call("MoveAccuracy",id,user,info[id-1].Split()[3]);
   Check(got==expected,"accuracy "+id+" expected "+expected+", got "+got);
  }
 }
 static long[] Member(int species,int pid){
  var m=new long[40];
  m[0]=species;m[1]=pid;m[2]=30;m[4]=100;m[10]=75;m[30]=255;
  for(int i=5;i<10;i++)m[i]=40;
  m[12]=67;m[14]=237;m[16]=12;m[18]=311;
  for(int i=13;i<20;i+=2)m[i]=5;
  for(int i=32;i<39;i++)m[i]=6;
  return m;
 }
 static void Update(long[] user,long[] foe,params string[] extras){
  var rows=new List<string>{"","",String.Join(" ",user),"-","-","-","-","-",
   foe==null?"-":String.Join(" ",foe),foe==null?"-1 0":"0 0"};
  rows.AddRange(extras);
  Call("UpdateTeam",rows.ToArray(),null);
  Set("pick",0);
 }
 static void Draw(){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static void Source(string[] args){
  string path=args.Length>1?args[1]:"work/iron/ironmon_tracker/data/MoveData.lua";
  if(args.Length<2&&!File.Exists(path)){
   Console.WriteLine("Ironmon source unavailable, using the embedded move table");
   return;
  }
  var seen=new HashSet<int>();
  foreach(Match m in Regex.Matches(File.ReadAllText(path),@"(?s)\{\s*id = ""(\d+)"",[^{}]*?\bpower = ""([^""]+)"",[^{}]*?variablepower = true")){
   int id=int.Parse(m.Groups[1].Value);
   string power=m.Groups[2].Value;
   if(!seen.Add(id)||(power=="0"?Array.IndexOf(fixedMoves,id)<0:!markers.ContainsKey(id)||markers[id]!=power))
    throw new Exception("upstream variablepower "+id+" "+power);
  }
  if(seen.Count!=markers.Count+fixedMoves.Length)throw new Exception("upstream count "+seen.Count);
  Console.WriteLine("Ironmon variablepower "+seen.Count+" OK");
 }
 static void Markers(){
  Update(Member(19,123),null);
  var m=Slot(0);
  foreach(bool enabled in new[]{false,true}){
   Set("variablePower",enabled);
   foreach(int id in fixedMoves){
    Check(Base(id)=="0"&&(string)Call("ListedBasePower",id,Base(id))=="\u2014","fixed "+id);
    Check(!(bool)Call("UsesTypeMultiplier",id),"fixed damage multiplier "+id);
    Expect(id,m,"-");
   }
   foreach(var p in markers){
    Check(Base(p.Key)==p.Value&&(string)Call("ListedBasePower",p.Key,Base(p.Key))==p.Value,"marker "+p.Key);
    if(!enabled||p.Key==67||p.Key==217||p.Key==222||p.Key==255)Expect(p.Key,m,p.Value);
   }
   Accuracy(m,"30");Expect(311,m,"50");Expect(33,m,Base(33));
   Draw();
  }
 }
 static void Vitals(){
  var m=Member(19,123);
  foreach(int max in new[]{48,100,317}){
   m[4]=max;
   for(int hp=1;hp<=max;hp++){
    m[10]=hp;
    int f=(int)Math.Floor(48.0*hp/max);
    string low=f<=1?"200":f<=4?"150":f<=9?"100":f<=16?"80":f<=32?"40":"20";
    string high=Math.Floor(Math.Max(1,150.0*hp/max)+0.5).ToString();
    Expect(175,m,low);Expect(179,m,low);Expect(284,m,high);Expect(323,m,high);
   }
  }
  foreach(var bad in new[]{new[]{0,1},new[]{48,-1},new[]{48,0},new[]{48,49}}){
   m[4]=bad[0];m[10]=bad[1];
   foreach(int id in new[]{175,179,284,323})Expect(id,m,"\u2014");
  }
  m=Member(19,123);
  foreach(int id in new[]{216,218}){
   foreach(bool limited in new[]{false,true}){
    Set("nearMaxFriendshipPower",limited);
    for(int i=0;i<256;i++){
     m[30]=id==216?i:255-i;
     int value=(int)Math.Max(1,i/2.5);
     Expect(id,m,limited&&value<100?markers[id]:value.ToString());
    }
   }
   Set("friendshipReadiness",false);Expect(id,m,markers[id]);Set("friendshipReadiness",true);
   m[30]=-1;Expect(id,m,"\u2014");m[30]=256;Expect(id,m,"\u2014");
   Expect(id,new long[20],"\u2014");
  }
  Update(Member(19,123),Member(7,456));
  Set("pick",6);
  foreach(int id in new[]{175,179,284,323,216,218})Expect(id,Slot(6),markers[id]);
  Set("enemyVitalsPower",true);
  Expect(175,Slot(6),"20");Expect(284,Slot(6),"113");Expect(216,Slot(6),"102");
  Set("enemyVitalsPower",false);Set("pick",0);
 }
 static void Battle(){
  var user=Member(19,123);
  var foe=Member(7,456);
  var weight=type.GetMethod("WeightPower",Static);
  foreach(int w in new[]{1,99,100,249,250,499,500,999,1000,1999,2000}){
   string expected=w<100?"20":w<250?"40":w<500?"60":w<1000?"80":w<2000?"100":"120";
   Check((string)weight.Invoke(null,new object[]{67,0,w})==expected,"weight "+w);
  }
  if(code=="BPRJ"||code=="BPGJ"){
   Update(user,foe,"ghost-foe 31");Expect(67,Slot(0),"0");
   Set("variablePower",false);Expect(67,Slot(0),"WT");Set("variablePower",true);
  }
  foreach(var entry in new[]{new[]{1,10},new[]{5,10},new[]{8,5},new[]{24,5},new[]{32,9},new[]{96,9},new[]{128,14}}){
   Update(user,foe,"field-status "+entry[0]+" 4 0 0");
   foreach(bool enabled in new[]{false,true}){
    Set("variablePower",enabled);
    Expect(311,Slot(0),enabled?"100":"50");
    Check((int)Call("MoveType",311,Slot(0))==(enabled?entry[1]:0),"weather "+entry[0]);
   }
  }
  Update(user,foe);
  var m=Slot(0);
  Expect(311,m,"50");Expect(67,m,"20");
  Accuracy(m,"30");m[2]=29;Accuracy(m,"\u00d7");m[2]=31;Accuracy(m,"31");
  Slot(6)[2]=1;m[2]=100;Accuracy(m,"100");
  Set("variablePower",false);Accuracy(m,"30");Set("variablePower",true);
  var right=Member(143,789);right[2]=21;
  Update(user,foe,"double 1 "+String.Join(" ",right));
  Expect(67,Slot(0),"20/120");Accuracy(Slot(0),"30/39");Draw();
  Set("variablePower",false);Expect(67,Slot(0),"WT");Accuracy(Slot(0),"30");Draw();
  Set("variablePower",true);
 }
 // Existing panel extensions to Ironmon's set of adjustment functions.
 static void Conditions(){
  var user=Member(19,123);
  var foe=Member(7,456);
  foreach(int status in new[]{0,1,8,16,32,64,128}){
   user[39]=foe[39]=status;
   Update(user,foe);
   bool boosted=status==8||status==16||status==64||status==128;
   Expect(263,Slot(0),boosted?"140":"70");Expect(265,Slot(0),status==64?"120":"60");
   Set("variablePower",false);Expect(263,Slot(0),"70");Expect(265,Slot(0),"60");
   Set("variablePower",true);
  }
  foe[39]=64;
  foreach(int sub in new[]{0,1,0}){
   Update(user,foe,"active3 6 456 10 10 "+sub+" 5");
   Expect(265,Slot(0),sub==0?"120":"60");
   Set("includeAbility",true);Accuracy(Slot(0),"\u00d7");
   Set("includeAbility",false);Accuracy(Slot(0),"30");
  }
 }
 static void Settings(){
  string[] keys={"variablePower","friendshipReadiness","nearMaxFriendshipPower","enemyVitalsPower"};
  foreach(int flag in new[]{0,1}){
   var values=Array.ConvertAll(keys,key=>key+"="+flag);
   Call("LoadOptions",(object)values);
   var saved=(string[])Call("ExportOptions");
   foreach(string key in keys){
    Check(Array.IndexOf(saved,key+"="+flag)>=0,"export "+key);
    Set(key,flag==0);
   }
   Call("LoadOptions",(object)saved);
   foreach(string key in keys)Check((bool)Get(key)==(flag==1),"restore "+key);
  }
  Call("LoadOptions",(object)new string[0]);
  foreach(string key in keys)Check((bool)Get(key)==(key!="enemyVitalsPower"),"default "+key);
 }
 static void Hidden(){
  var m=Member(19,123);
  var foe=Member(7,456);
  Update(m,foe);
  Set("pick",6);Set("trackedFoeMoves",true);
  Expect(237,Slot(6),"VAR");Check((int)Call("MoveType",237,Slot(6))==-1,"tracked Hidden Power");
  Set("trackedFoeMoves",false);Set("hideValues",true);Expect(237,Slot(6),"\u2014");
  Check((int)Call("MoveType",237,Slot(6))==-1,"private Hidden Power");
  Set("hideValues",false);Set("pick",0);
  for(int i=0;i<64;i++){
   long iv=0;
   for(int n=0;n<6;n++)iv|=(long)(((i>>n)&1)*3)<<(5*n);
   m[3]=iv;Expect(237,m,(30+i*40/63).ToString());
   Check((int)Call("MoveType",237,m)==1+i*15/63,"Hidden Power type "+i);
  }
  foreach(long iv in new[]{-1L,0x40000000L}){
   m[3]=iv;Update(m,foe);var active=Slot(0);
   Expect(237,active,"VAR");
   Check((int)Call("MoveElement",237,active,"NORMAL")==-1,"invalid IV element");
   Check((int)Call("MoveType",237,active)==-1&&!(bool)Call("PreviewingHidden",active),"invalid IV type");
   Draw();
  }
  m[3]=0;Update(m,foe);Expect(237,Slot(0),"30");Draw();
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-power3-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   Source(args);
   foreach(string game in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ"}){
    code=game;
    foreach(int width in new[]{300,355}){
     using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
      Set("recordRoot",Path.Combine(scratch.FullName,code+width));
      Set("iconSet",0);Set("followEnemy",false);
      panel.Size=new Size(width,234);info=(string[])Get("info");
      Markers();Vitals();Battle();Conditions();Hidden();Settings();
     }
    }
   }
   Console.WriteLine("Power3 "+args[0]+" 10 configurations OK");
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
