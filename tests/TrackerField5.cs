using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Paired with tracker_field5.py's checks of the fixed offsets and overlay instructions.
// All battle state is synthetic, including the Korean dynamic-locator fixtures.
static class TrackerField5 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 const int RamBase=0x02000000;
 static Control panel;
 static Type panelType,readerType;
 static object reader;
 static byte[] ram;
 static string code,stage;
 static int field;
 static object Read(string name){return panelType.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){panelType.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] values){return panelType.GetMethod(name,Instance).Invoke(panel,values);}
 static void Check(bool ok,string label){if(!ok)throw new Exception(code+" "+stage+" "+label);}
 static void Word(int at,int value){BitConverter.GetBytes(value).CopyTo(ram,at);}
 static void Weather(int sky,int remaining){Word(field,sky);Word(field+4,remaining);}
 static void Room(int id,int elapsed,int flag=1,int condition=42){
  int slot=field+4*id;
  Word(slot+0x148,flag);Word(slot+0x28,condition);Word(slot+0x48,elapsed);
 }
 static void Dynamic(int at){
  const int getter=0x800;
  Word(getter,0x18410089);Word(getter+4,0x00802052);Word(getter+8,0x47705808);
  Word(at,0x48011c01);Word(at+4,0x47184b01);
  Word(at+8,RamBase+field);Word(at+12,RamBase+getter+1);
  foreach(int call in new[]{-0xbc,-0xac,-0x98,-0x88}){
   int entry=call==-0xbc?0x60:call==-0xac?0x68:call==-0x98?0x78:0x88;
   Word(at+call,RamBase+field);
   Word(at+call+4,RamBase+at+entry+1);
  }
  int[] tick={0x2a006802,0x6841d00b,unchecked((int)0xd00829ff),0x60411e49,
   0x0611d105,0x21000e0a,0x1c106001,0x20004770};
  Buffer.BlockCopy(tick,0,ram,at+0x88,32);
 }
 static void Member(int index,int source,int table){
  byte[] raw=new byte[220];
  uint pid=(uint)(21+index);
  raw[0]=(byte)pid;raw[6]=1;raw[8]=1;raw[140]=5;raw[142]=12;raw[144]=20;
  var words=readerType.GetMethod("Words",Static);
  words.Invoke(null,new object[]{raw,8,128,(uint)1});
  words.Invoke(null,new object[]{raw,136,20,pid});
  raw.CopyTo(ram,source);
  int live=0x300000+512*index;
  Word(table+28*index,RamBase+live);Word(live,RamBase+source);
  ram[live+12]=1;ram[live+14]=20;ram[live+16]=9;ram[live+24]=5;ram[live+0x13e]=69;
  for(int i=0;i<7;i++)ram[live+0xfc+i]=6;
 }
 static void Frame(string step,string expected,int flags=0,int weatherType=0,bool active=true){
  stage=step;
  // Even a matching synthetic overlay must not enable unsupported Korean fields.
  if(code[3]=='K'){expected="";flags=weatherType=0;}
  var rows=(string[])readerType.GetMethod("NdsPanel",Instance).Invoke(reader,new object[]{ram,null});
  var fieldLines=Array.FindAll(rows,s=>s.StartsWith("field5 "));
  Check(String.Join(";",fieldLines)==(expected==""?"":"field5 "+expected),"field data "+String.Join(";",fieldLines));
  if(active){
   Check(rows[9].StartsWith("0 ")&&rows[8].StartsWith("1 22 "),"battle absent");
   foreach(string slot in new[]{"0 21","6 22"})
    Check(Array.IndexOf(rows,"active5 "+slot+" 0 0 69 0 0 0 "+flags)>=0,"effect flags "+slot);
  }
  Call("UpdateNdsTeam",rows,null);
  var effects=(List<string>)Read("fieldEffects");
  var links=(Dictionary<int,int>)Read("fieldMoves");
  string caption=(string)Read("weatherCaption");
  Check((bool)Read("hasWeather")==(weatherType!=0),"weather flag");
  var lead=((long[][])Read("slots"))[0];
  Check((int)Call("MoveType",311,lead)==weatherType,"Weather Ball type");
  Check((string)Call("MovePower",311,lead,0,"50")==(weatherType==0?"50":"100"),"Weather Ball power");
  if(expected==""){
   Check(String.IsNullOrEmpty(caption)&&links.Count==0&&effects.Count==0&&(int)Read("fieldPage")==0,"stale field UI");
  }else{
   int[] values=Array.ConvertAll(expected.Split(),int.Parse);
   int[] moves={433,356,472,478};
   int count=0;
   for(int i=0;i<4;i++)if(values[i]>0){
    Check(links[count]==moves[i]&&effects[count].Contains(" "+values[i]+" "),"room "+moves[i]);
    count++;
   }
   Check(links.Count==count&&effects.Count==count&&!String.IsNullOrEmpty(caption),"field count");
   Check(!caption.Contains("255")&&(values[5]==0||values[5]==255||caption.Contains(" "+values[5]+" ")),"duration "+caption);
   Set("fieldPage",1);
  }
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static void Inspect(int[] profile){
  bool bw=code[2]=='A'||code[2]=='B',jp=code[3]=='J',korean=code[3]=='K';
  int team=profile[1]-RamBase,enemy=profile[2]-RamBase;
  int own=team+(bw?0x26a794-0x2349b4:0x53610-0x19728);
  int table=team+(bw?0x269838-0x2349b4:0x526a8-0x19728);
  int japanese=bw?0x3e600:0x40ae4,western=bw?0x3e5c0:0x40b04;
  ram=new byte[4194304];
  ram[team-4]=1;
  Member(0,own,table);Member(1,enemy,table);
  Array.Copy(ram,own,ram,team,220);
  Set("variablePower",true);
  // Leave a valid weather word in the other region's slot.
  field=team-(jp?western:japanese);
  Weather(3,5);
  if(korean){
   field=team-western;Weather(3,5);
   Frame("no overlay","");
   field=team-0x40000;Dynamic(0x400);
  }else field=team-(jp?japanese:western);
  Frame("clear","");
  Weather(1,8);Frame("sun","0 0 0 0 1 8",0,9);
  Weather(1,0);Frame("expired sun","");
  Weather(3,1);Frame("hail","0 0 0 0 3 1",0,14);
  Weather(4,255);Frame("permanent sand","0 0 0 0 4 255",0,5);
  Weather(4,9);Frame("invalid weather timer","");
  Weather(2,5);
  Room(1,0);Room(2,1);Room(6,3);Room(7,4,1,44);
  Frame("rain + rooms","5 4 2 1 2 5",6,10);
  Room(2,5);Room(7,4,0);
  Frame("gravity expired, magic room removed","5 0 2 0 2 5",0,10);
  Weather(5,8);Room(1,0,2);Room(6,0,1,255);
  Frame("bad sky, flag and condition","");
  Room(7,0);
  Frame("only magic room","0 0 0 5 0 0",2);
  Room(7,0,1,34);Room(2,0);
  Frame("bad duration, gravity only","0 5 0 0 0 0",4);
  Room(2,-1);
  Frame("bad elapsed","");
  Weather(2,4);Frame("weather restored","0 0 0 0 2 4",0,10);
  Word(table+28,0);Frame("opponent removed","",0,0,false);
  Word(table+28,RamBase+0x300200);Frame("opponent restored","0 0 0 0 2 4",0,10);
  ram[own]^=1;Frame("left battle","",0,0,false);ram[own]^=1;
  if(korean){
   Frame("dynamic restored","0 0 0 0 2 4",0,10);
   ram[0x800]=0;Frame("bad getter","");ram[0x800]=0x89;
   Word(0x400,0);field+=0x800;Dynamic(0x600);Weather(1,6);
   Frame("relocated field","0 0 0 0 1 6",0,9);
   Word(0x608,RamBase+field-0x800);
   Frame("valid but stale field pointer","");
   Word(0x608,RamBase+field);Frame("pointer restored","0 0 0 0 1 6",0,9);
   ram[0x600+0x94]^=1;Frame("partial overlay unload","");ram[0x600+0x94]^=1;
   Frame("weather overlay recovered","0 0 0 0 1 6",0,9);
   Word(0x608,RamBase+field+1);Frame("unaligned field","");
  }
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(args.Length>1?args[1]:"build/Nds","PokeRNGPilot.exe")));
  panelType=app.GetType("Pilot+TeamPanel");readerType=app.GetType("PartyReader");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-field5-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   var sample=Activator.CreateInstance(readerType,Instance,null,new object[]{"IRBJ"},null);
   var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(sample);
   int fixedCount=0,korean=0;
   foreach(var pair in profiles){
    code=pair.Key;
    if(!code.StartsWith("IR"))continue;
    reader=Activator.CreateInstance(readerType,Instance,null,new object[]{code},null);
    foreach(int width in new[]{300,355}){
     using(panel=(Control)Activator.CreateInstance(panelType,new object[]{code})){
      Set("recordRoot",Path.Combine(scratch.FullName,code+width));
      panel.Size=new Size(width,234);
      Inspect(pair.Value);
     }
    }
    if(code[3]=='K')korean++;else fixedCount++;
   }
   Check(fixedCount==24&&korean==4,"missing profiles");
   Console.WriteLine(args[0]+" field UI OK (300/355): "+fixedCount+" fixed, "+korean+" unsupported Korean profiles");
  }catch(Exception error){
   Console.Error.WriteLine(code+" "+stage+" "+error.GetBaseException());return 1;
  }finally{scratch.Delete(true);}
  return 0;
 }
}
