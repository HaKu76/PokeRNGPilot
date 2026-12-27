// Offline checks for NDS MainScreen, PokemonStatScreen and HoverFrameFactory.
// Compile with Framework csc /codepage:65001. Run once for zh and once for en.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class TrackerNdsHover {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static object Read(object source,string name){return source.GetType().GetField(name,Instance).GetValue(source);}
 static void Write(object target,string field,object value){target.GetType().GetField(field,Instance).SetValue(target,value);}
 static object Call(object source,string name,params object[] args){return source.GetType().GetMethod(name,Instance).Invoke(source,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 static Control Host(Control panel){return (Control)Read(panel,"dexPanel");}
 static Control Find(Control panel,string key){
  var controls=Host(panel).Controls.Find(key,true);
  Check(controls.Length==1,"Expected one "+key);
  return controls[0];
 }
 static void Hover(Control panel,int x,int y){
  Call(panel,"OnMouseMove",new MouseEventArgs(MouseButtons.None,0,x,y,0));
 }
 static string Tip(Control panel,string name="tip"){
  var tip=(ToolTip)Read(panel,name);
  return tip==null?"":tip.GetToolTip(panel);
 }
 static string[] Snapshot(int species,int skill,int hp=20){
  string mon=species+" 123 5 0 20 10 10 10 10 10 "+hp+" "+skill+" 1 10 45 10 52 10 242 10";
  return new[]{"10 0 0 0 0 0 0 0","",mon,"-","-","-","-","-","-","-1 -1"};
 }
 static void Update(Control panel,int species,int skill,int hp=20){
  Call(panel,"UpdateTeam",Snapshot(species,skill,hp),null);
 }
 static void CheckDefense(Control panel,int species,double ground){
  string tip=Tip(panel,"defenseGrid");
  var names=(string[])Read(panel,"species");
  Check(tip.StartsWith(names[species-1])&&Tip(panel)==""&&Tip(panel,"moveGrid")=="","Defense popup not exclusive");
  Check(((ToolTip)Read(panel,"defenseGrid")).OwnerDraw,"Missing type badges");
  var mon=((long[][])Read(panel,"slots"))[0];
  var data=(int[])Call(panel,"MemberData",mon);
  var groups=(SortedDictionary<double,List<int>>)Call(panel,"DefenseGroups",mon,data);
  var all=groups.Values.SelectMany(types=>types).OrderBy(i=>i);
  Check(all.SequenceEqual(Enumerable.Range(0,17)),"Type coverage");
  Check(groups[ground].Contains(4),"Wrong ground multiplier");
  if(species==6)Check(groups[4].Contains(5)&&groups[.25].Contains(11),"Charizard defenses");
  var typeNames=(string[])Read(panel,"typeNames");
  int line=1;
  var lines=tip.Split(new[]{Environment.NewLine},StringSplitOptions.None);
  foreach(var pair in groups.Reverse()){
   if(pair.Key==1)continue;
   Check(lines[line].Contains("×"+pair.Key.ToString("0.###"))&&pair.Value.All(i=>lines[line].Contains(typeNames[i])),"Wrong multiplier order");
   line++;
  }
  Check(lines.Length==line+1,"Expected only non-neutral types");
  var size=(Size)Call(panel,"DefenseGridLayout",null,mon);
  Check(size.Width<=panel.Width&&size.Height<=panel.Height&&size.Height>40,"Popup exceeds panel");
  using(var bitmap=new Bitmap(size.Width,size.Height))
  using(var g=Graphics.FromImage(bitmap)){
   Check((Size)Call(panel,"DefenseGridLayout",g,mon)==size,"Defense popup measurement");
  }
 }
 static void CheckAbility(Control panel,int id,string text){
  var abilities=(string[])Read(panel,"abilities");
  Check(text.StartsWith(abilities[id-1])&&text.Contains(Environment.NewLine),"Missing ability description "+id);
  if(id==5){
   var note=(int)Read(panel,"generation")==4?"Prevents OHKO moves":"Prevents being KOed from full HP";
   Check(text.Contains(note),"Wrong generation for Sturdy "+text);
  }
 }
 static void CheckDex(Control panel){
  Call(panel,"OpenDex","P",6);
  var tip=(ToolTip)Read(panel,"tip");
  var names=(string[])Read(panel,"typeNames");
  foreach(var target in new[]{"DexPortrait","DexType0","DexType1"}){
   var control=Find(panel,target);
   string text=tip.GetToolTip(control);
   Check(text.Contains(names[5])&&text.Contains(names[4])&&text.Contains(names[11]),target+" missing type defenses");
  }
  var ability=(Button)Find(panel,"DexAbility66");
  CheckAbility(panel,66,tip.GetToolTip(ability));
  ability.PerformClick();
  ((Action)Read(panel,"dexBack"))();
  CheckAbility(panel,66,tip.GetToolTip(Find(panel,"DexAbility66")));
  ((Button)Find(panel,"DexDefenses")).PerformClick();
  Check((double)Find(panel,"DefenseType5").Tag==4&&(double)Find(panel,"DefenseType4").Tag==0,"Dex defense detail");
  ((Action)Read(panel,"dexBack"))();
  Check(tip.GetToolTip(Find(panel,"DexPortrait")).Contains(names[5]),"Lost portrait hover on return");
  Host(panel).Dispose();
  Call(panel,"OpenDex","P",74);
  CheckAbility(panel,5,tip.GetToolTip(Find(panel,"DexAbility5")));
  Host(panel).Dispose();
  Write(panel,"includeAbility",true);
  Call(panel,"OpenDex","P",92);
  var ghost=tip.GetToolTip(Find(panel,"DexPortrait"));
  Check(ghost.Split('\n').Any(line=>line.Contains("×2")&&line.Contains(names[4])),"Live ability leaked into dex");
  Host(panel).Dispose();
  Call(panel,"OpenDex","P",422);
  foreach(int side in new[]{1,0}){
   var button=(Button)Find(panel,"DexAppearance"+side);
   button.PerformClick();
   var hover=tip.GetToolTip(Find(panel,"DexPortrait"));
   Check(hover.StartsWith(button.AccessibleName)&&hover.Contains(names[11]),"Appearance lost title or defenses");
  }
  Host(panel).Dispose();
  if((int)Read(panel,"generation")==5){
   Call(panel,"OpenDex","P",479);
   var fan=tip.GetToolTip(Find(panel,"FormIcon15332"));
   Check(fan.Split('\n').Any(line=>line.Contains("×0 ")&&line.Contains(names[4])),"Wrong Fan Rotom ground immunity");
   Host(panel).Dispose();
  }
 }
 static void Run(Control panel,string folder,int width){
  Write(panel,"recordRoot",folder);
  panel.Size=new Size(width,234);
  panel.CreateControl();
  Write(panel,"includeAbility",true);
  Update(panel,6,66);
  Hover(panel,15,60);CheckDefense(panel,6,0);
  Hover(panel,15,90);CheckDefense(panel,6,0);
  Update(panel,92,26);CheckDefense(panel,92,0);
  Write(panel,"includeAbility",false);
  Hover(panel,15,60);CheckDefense(panel,92,2);
  Hover(panel,78,99);
  Check(Tip(panel,"defenseGrid")=="","Defense stayed over ability");
  CheckAbility(panel,26,Tip(panel));
  Update(panel,74,5);
  CheckAbility(panel,5,Tip(panel));
  Hover(panel,15,160);
  Check(Tip(panel,"moveGrid")!=""&&Tip(panel)=="","Ability stayed over move");
  Hover(panel,15,60);
  Check(Tip(panel,"moveGrid")==""&&Tip(panel,"defenseGrid")!="","Move stayed over defense");
  Update(panel,74,5,0);
  Hover(panel,35,43);
  Check(Tip(panel,"defenseGrid")==""&&Tip(panel)!="","Status hidden by defense");
  Hover(panel,15,60);
  Call(panel,"OnMouseLeave",EventArgs.Empty);
  Check(Tip(panel,"defenseGrid")==""&&Tip(panel)=="","Popup survived leave");
  Update(panel,74,5);
  Hover(panel,78,99);
  Call(panel,"UpdateTeam",null,null);
  Check(Tip(panel)=="","Ability survived a disconnect");
  CheckDex(panel);
 }
 [STAThread] static void Main(string[] args){
  if(args.Length!=1||args[0]!="zh"&&args[0]!="en")throw new ArgumentException("zh or en");
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-hover-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(var panel=(Control)Activator.CreateInstance(type,new object[]{code}))
       Run(panel,Path.Combine(scratch.FullName,code+width),width);
     }catch(Exception ex){
      Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());Environment.ExitCode=1;return;
     }
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
 }
}
