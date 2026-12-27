using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Synthetic Gen V party and BattleMon rows. See BattleHandlerGen5._readBattleStats,
// Program.checkForAlternateForm and tracker_forms5.py for the form representations.
static class TrackerForms5 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 const int RamBase=0x02000000;
 static Control panel;
 static Type panelType,readerType;
 static object reader;
 static byte[] ram;
 static string code,stage;
 static object Read(string name){return panelType.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){panelType.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] values){return panelType.GetMethod(name,Instance).Invoke(panel,values);}
 static void Check(bool ok,string label){if(!ok)throw new Exception(code+" "+stage+" "+label);}
 static void Word(int at,int value){BitConverter.GetBytes(value).CopyTo(ram,at);}
 static int Live(int index){return 0x300000+512*index;}
 static void Member(int index,int source,int table,int dex,int form,int ability){
  byte[] raw=new byte[220];
  uint pid=(uint)(21+index);
  raw[0]=(byte)pid;BitConverter.GetBytes((ushort)dex).CopyTo(raw,8);
  raw[21]=(byte)ability;raw[64]=(byte)(form<<3);
  raw[140]=5;raw[142]=12;raw[144]=20;
  ushort checksum=0;
  for(int i=8;i<136;i+=2)checksum+=BitConverter.ToUInt16(raw,i);
  BitConverter.GetBytes(checksum).CopyTo(raw,6);
  var words=readerType.GetMethod("Words",Static);
  words.Invoke(null,new object[]{raw,8,128,(uint)checksum});
  words.Invoke(null,new object[]{raw,136,20,pid});
  raw.CopyTo(ram,source);
  int live=Live(index);
  Word(table+28*index,RamBase+live);Word(live,RamBase+source);
  BitConverter.GetBytes((ushort)dex).CopyTo(ram,live+12);
  ram[live+14]=20;ram[live+16]=9;ram[live+24]=5;ram[live+0x13e]=69;
  for(int i=0;i<7;i++)ram[live+0xfc+i]=6;
 }
 static void Change(int index,byte form,byte first,byte second,byte ability){
  int live=Live(index);
  ram[live+0x141]=form;ram[live+0xf8]=first;ram[live+0xf9]=second;ram[live+0x13c]=ability;
 }
 static void Frame(string step){
  stage=step;
  var rows=(string[])readerType.GetMethod("NdsPanel",Instance).Invoke(reader,new object[]{ram,null});
  Call("UpdateNdsTeam",rows,null);
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static void Expect(int slot,int dex,int form,int first,int second,int ability,int storedForm,bool live=true){
  var mon=((long[][])Read("slots"))[slot];
  Check(mon!=null&&mon[0]==dex,"missing "+dex);
  Check(mon[mon.Length-1]==form,"incorrect form "+String.Join(" ",mon));
  Check((Call("LiveData",mon)!=null)==live,"live "+slot);
  Check((int)Call("EffectiveAbility",mon)==ability,"ability "+slot);
  var info=(int[])Call("MemberData",mon);
  Check(info[2]==first&&info[3]==second,"types "+String.Join(" ",info));
  int key=form==0?0:dex*32+form;
  Check((int)Call("FormKey",mon)==(dex==421?0:key)&&(int)Call("PortraitKey",mon)==key,"form lookup "+slot);
  var suffix=(string)Call("MemberSuffix",mon);
  Check(suffix==(string)Call("RecordSuffix",dex,form)&&(suffix.Length!=0)==(form!=0||dex==421),"label "+slot);
  var saved=(long[])Call("HistoryMember",mon);
  Check(saved[saved.Length-1]==storedForm,"leaked form "+slot);
  if(slot==6&&live){
   int last;
   ((Dictionary<int,int>)Read("encounterForms")).TryGetValue(dex,out last);
   Check(last==form,"species view lost the observed form "+dex);
  }
  var records=(Dictionary<string,long[]>)Read("records");
  Check((int)Call("RecordForm",records[(string)Call("Identity",saved)])==storedForm,"logged temporary form "+slot);
 }
 static void Inspect(int[] profile){
  bool bw=code[2]=='A'||code[2]=='B';
  int team=profile[1]-RamBase,enemy=profile[2]-RamBase;
  int own=team+(bw?0x26a794-0x2349b4:0x53610-0x19728);
  int table=team+(bw?0x269838-0x2349b4:0x526a8-0x19728);
  ram=new byte[4194304];
  ram[team-4]=1;
  Member(0,own,table,555,0,161);Member(1,enemy,table,648,0,32);
  Array.Copy(ram,own,ram,team,220);
  Change(0,0,9,9,161);Change(1,0,0,13,32);
  Frame("base");
  Expect(0,555,0,9,9,161,0);Expect(6,648,0,0,13,32,0);
  Change(0,1,9,13,161);Change(1,1,0,1,32);
  // ChangeForm also calls PokeParty_ChangeForme on the battle copy.
  Member(0,own,table,555,1,161);Member(1,enemy,table,648,1,32);
  Frame("Zen and Pirouette");
  Expect(0,555,1,9,13,161,0);Expect(6,648,1,0,1,32,0);
  Member(0,own,table,555,0,161);
  Change(0,0,9,9,161);
  Frame("Zen reverted");
  Expect(0,555,0,9,9,161,0);Expect(6,648,1,0,1,32,0);
  Member(1,enemy,table,648,0,32);Change(1,0,0,13,32);
  Frame("Aria restored");
  Expect(6,648,0,0,13,32,0);
  Change(0,1,9,13,161);Change(1,1,0,1,32);
  Frame("live before party copy");
  Expect(0,555,1,9,13,161,0);Expect(6,648,1,0,1,32,0);
  Member(0,own,table,555,1,161);Member(1,enemy,table,648,1,32);
  ram[Live(0)+0xf8]=255;ram[Live(1)+0xf8]=255;
  Frame("party copy before battle data");
  Expect(0,555,0,9,9,161,0,false);Expect(6,648,0,0,13,32,0,false);
  Change(0,1,9,13,161);Change(1,1,0,1,32);
  ram[Live(1)+12]^=1;
  Frame("partial switch");
  Expect(6,648,0,0,13,32,0,false);
  ram[Live(1)+12]^=1;
  Frame("switch completed");
  Expect(6,648,1,0,1,32,0);
  ram[own]^=1;
  Frame("battle ended");
  Expect(0,555,0,9,9,161,0,false);
  var foe=((long[][])Read("slots"))[6];
  if(foe!=null)Expect(6,648,0,0,13,32,0,false);
  Member(0,own,table,351,0,59);
  Array.Copy(ram,own,ram,team,220);
  foreach(byte form in new byte[]{1,2,3,0}){
   byte type=new byte[]{0,9,10,14}[form];
   byte sunshine=(byte)(form==1?1:0);
   Member(0,own,table,351,form,59);Member(1,enemy,table,421,sunshine,122);
   Change(0,form,type,type,59);Change(1,sunshine,11,11,122);
   Frame("Forecast and Flower Gift "+form);
   Expect(0,351,form,type,type,59,0);Expect(6,421,sunshine,11,11,122,0);
  }
  Member(0,own,table,479,2,26);
  Array.Copy(ram,own,ram,team,220);
  Change(0,2,12,10,26);
  Frame("stored Wash");
  Expect(0,479,2,12,10,26,2);
  ram[own]^=1;
  Frame("recover stored form");
  Expect(0,479,2,12,10,26,2,false);
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  panelType=app.GetType("Pilot+TeamPanel");readerType=app.GetType("PartyReader");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-forms5-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   var sample=Activator.CreateInstance(readerType,Instance,null,new object[]{"IRBJ"},null);
   var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(sample);
   int westernAndJP=0,korean=0;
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
    if(code[3]=='K')korean++;else westernAndJP++;
   }
   Check(westernAndJP==24&&korean==4,"missing profiles");
   Console.WriteLine(args[0]+" form UI OK (300/355): "+westernAndJP+" + "+korean+" Korean profiles (synthetic RAM)");
  }catch(Exception error){
   Console.Error.WriteLine(code+" "+stage+" "+error.GetBaseException());return 1;
  }finally{scratch.Delete(true);}
  return 0;
 }
}
