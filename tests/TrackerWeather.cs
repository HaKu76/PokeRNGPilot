using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Exercise the actual tracker controls with synthetic GBA / NDS snapshots.
// GBA ability IDs here are post-conversion, checked in tracker_gba_weather.py.
static class TrackerWeather {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type type;
 static readonly HashSet<string> hoverErrors=new HashSet<string>();
 static Control panel;
 static string code;
 static int gen;
 static bool en;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Prop(string name){return type.GetProperty(name,Instance).GetValue(panel,null);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(code+" "+panel.Width+" "+message);}
 static void CheckHover(bool ok,string message){if(!ok)hoverErrors.Add("Gen "+gen+" "+message);}
 static void Update(string[] rows){Call("UpdateTeam",rows,null);}
 static List<string> Effects{get{return (List<string>)Get("fieldEffects");}}
 static Dictionary<int,int> Links{get{return (Dictionary<int,int>)Get("fieldAbilities");}}
 static string Hint{get{return ((ToolTip)Get("tip")).GetToolTip(panel)??"";}}
 static string Caption{get{return (string)Get("weatherCaption");}}
 static string[] Abilities{get{return (string[])Get("abilities");}}
 static void Draw(){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static void FieldPage(){
  Set("page",Enum.Parse(Get("page").GetType(),"Battle"));
  Set("fieldPage",1);
  Draw();
 }
 static void Hover(int row){
  Call("OnMouseMove",new MouseEventArgs(MouseButtons.None,0,85,75+23*row,0));
 }
 static void AbilityDex(int row,int ability){
  Hover(row);
  Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,85,75+23*row,0));
  var host=(Control)Get("dexPanel");
  Check(host!=null,"ability did not open "+ability);
  var titles=host.Controls.Find("DexTitle",true);
  Check(titles.Length==1&&titles[0].Text.Contains(Abilities[ability-1]),"ability title "+
   (titles.Length==0?"missing":titles[0].Text)+" expected "+Abilities[ability-1]);
  Draw();
  ((Action)Get("dexBack"))();
  Check(host.IsDisposed&&Get("page").ToString()=="Battle"&&(int)Get("fieldPage")==1,"return from ability");
 }
 static string Member(int slot,int ability,int hp){
  var a=new int[gen==3?40:41];
  a[0]=1;a[1]=100+slot;a[2]=30;a[4]=100;
  for(int i=5;i<10;i++)a[i]=40;
  a[10]=hp;a[11]=gen==3?0:ability;
  a[12]=311;a[13]=7;a[14]=87;a[15]=8;
  for(int i=32;i<39;i++)a[i]=6;
  return String.Join(" ",a);
 }
 static string Active(int slot,int ability,int flags){
  string prefix="active"+gen+" "+slot+" "+(100+slot)+" 0 0 ";
  if(gen==3)return prefix+"0 "+ability;
  if(gen==4)return prefix+"69 1 26 311 7 87 8 0 0 0 0 0 "+flags;
  return prefix+"69 "+ability+" 0 0 "+flags;
 }
 static string Weather(int sky,int turns,bool pair=false){
  return gen==3?"field-status "+sky+" "+turns+(pair?" 0 0 0 0":" 0 0"):
    gen==4?"field4 "+sky+" "+turns:"field5 0 0 0 0 "+sky+" "+turns;
 }
 static string Rain(int turns,bool pair=false){return Weather(gen==5?2:1,turns,pair);}
 static string[] Rows(string field,int source=-1,int ability=26,bool pair=false,int hp=90,
                      int flags=0,bool rightOnly=false,bool triple=false){
  Func<int,string> mon=slot=>Member(slot,slot==source?ability:26,slot==source?hp:90);
  var rows=new List<string>{"","",mon(0),mon(1),mon(2),"-","-","-",rightOnly?"-":mon(6),"0 0"};
  if(field!=null)rows.Add(field);
  if(pair){
   rows.Add("double 1 "+mon(7));
   if(gen!=3)rows.Add("formation"+gen+(triple?" triple":" double"));
   if(triple)rows.Add("triple 2 "+mon(8));
  }
  foreach(int slot in triple?new[]{0,6,1,7,2,8}:pair?new[]{0,6,1,7}:new[]{0,6}){
   if(rightOnly&&slot==6)continue;
   rows.Add(Active(slot,source==slot?ability:26,source==slot?flags:0));
  }
  return rows.ToArray();
 }
 static void CheckWeather(int element){
  var mon=((long[][])Get("slots"))[0];
  Check((int)Prop("EffectiveWeatherType")==element,"effective weather "+Caption+" "+Prop("EffectiveWeatherType"));
  Check((int)Call("MoveType",311,mon)==element,"Weather Ball type");
  Check((string)Call("MovePower",311,mon,0,"50")==(element==0?"50":"100"),"Weather Ball power");
  foreach(int move in gen==5?new[]{87,59,542}:new[]{87,59}){
   string expected=move==59?(gen>=4&&element==14?"-":"70"):element==10?"-":element==9?"50":"70";
   Check((string)Call("MoveAccuracy",move,mon,"70")==expected,"accuracy "+move+" "+element);
  }
 }
 static void Timers(){
  int[] ids=gen==3?new[]{1,8,32,128}:gen==4?new[]{1,4,16,64}:new[]{2,4,1,3};
  int[] elements={10,5,9,14};
  for(int i=0;i<4;i++){
   foreach(int left in new[]{5,1}){
    Update(Rows(Weather(ids[i],left)));
    string suffix=" · "+left+(en?(left==1?" turn":" turns"):" 回合");
    Check(Caption!=null&&Caption.EndsWith(suffix),"timer "+Caption+" expected "+suffix);
    CheckWeather(elements[i]);
   }
   if(gen==3&&i==3)continue;
   int permanent=gen==3?new[]{5,24,96}[i]:gen==4?ids[i]*2:ids[i];
   Update(Rows(Weather(permanent,gen==5?255:3)));
   Check(Caption!=null&&!Caption.Contains(" · "),"permanent "+Caption);
   CheckWeather(elements[i]);
  }
  Update(Rows(Weather(0,0),6,13));
  Check(!(bool)Get("hasWeather")&&Links.Count==0,"suppression in clear weather");
  CheckWeather(0);
  if(gen==3){
   Update(Rows(Weather(9,2),6,76));
   Check(!(bool)Get("hasWeather")&&Links.Count==0,"mixed weather masks");
   CheckWeather(0);
   Update(Rows(Weather(8,255)));
   Check(Caption!=null&&!Caption.Contains(" · "),"out-of-range timer");
   CheckWeather(5);
  }
 }
 static void Suppression(){
  foreach(int ability in new[]{13,76}){
   foreach(int slot in new[]{0,6,1,7}){
    bool pair=slot==1||slot==7;
    bool right=slot==7;
    string rain=Rain(4,pair);
    Update(Rows(rain,slot,ability,pair,90,0,right));
    Check((bool)Get("hasWeather")&&(int)Get("weatherElement")==10,"lost visible weather");
    CheckWeather(0);
    Check(Links.Count==1&&Links[0]==ability&&Effects.Count==1&&
      Effects[0].Contains(Abilities[ability-1])&&Effects[0].Contains((en?"Off·":"失效·")+Caption),
      "ability link for "+slot+" "+ability+" "+String.Join("|",Effects));
    int scope=slot==0?0:slot==6?1:slot==1?2:3;
    Check(((Dictionary<int,int>)Get("effectScopes"))[0]==scope,"field position "+slot);
    Check((int)Call("HitBody",85,75)==2100+ability,"ability target");
    if(gen!=3){
     Update(Rows(rain,slot,ability,pair,90,1,right));
     CheckWeather(10);
     Check(Links.Count==0,"suppressed ability");
    }
    Update(Rows(rain,slot,ability,pair,0,0,right));
    CheckWeather(10);
    Check(Links.Count==0,"fainted member");
    Update(Rows(rain,slot,26,pair,90,0,right));
    CheckWeather(10);
    Check(Links.Count==0,"replaced ability");
   }
   Update(Rows(Rain(3),1,ability));
   CheckWeather(10);
   if(gen!=4){
    // Gen III and V supply a temporary ability separately from party data.
    var stale=Rows(Rain(2));
    stale[Array.FindIndex(stale,s=>s.StartsWith("active"+gen+" 6 "))]=
     Active(6,ability,0).Replace(" 106 "," 999 ");
    Update(stale);
    Check(Links.Count==0,"previous opponent ability");
    CheckWeather(10);
   }
   if(gen==5){
    foreach(int slot in new[]{2,8}){
     Update(Rows(Rain(4,true),slot,ability,true,90,0,false,true));
     CheckWeather(0);
     Check(Links.Count==1&&Links[0]==ability&&((Dictionary<int,int>)Get("effectScopes"))[0]==(slot==2?6:7),
      "triple position "+slot);
    }
   }
  }
 }
 static void HoverAndExpiry(){
  Update(Rows(Rain(3,true),7,76,true));
  FieldPage();
  Hover(0);
  Check((int)Get("hover")==2176&&Hint.Contains(Abilities[75]),"hover "+Hint);
  Update(Rows(Rain(2,true),7,76,true));
  CheckHover(Hint.Contains(Caption)&&Hint.Contains(Abilities[75]),"stale countdown "+Hint+" expected "+Caption);
  Update(Rows(Rain(1,true),7,13,true));
  CheckHover(!Hint.Contains(Abilities[75]),"stale ability "+Hint);
  Hover(0);
  Check(Hint.Contains(Abilities[12]),"changed ability hover");
  Update(Rows(Rain(1)));
  CheckHover((int)Get("hover")==-1&&Hint==""&&panel.Cursor==Cursors.Default,"stale hover after switch "+Hint);
  CheckWeather(10);
  Draw();
 }
 static void MultipleSources(){
  var pair=Rows(Rain(4,true),7,76,true);
  pair[2]=Member(0,13,80);
  pair[Array.FindIndex(pair,s=>s.StartsWith("active"+gen+" 0 "))]=Active(0,13,0);
  int start=0;
  if(gen==3){
   Array.Resize(ref pair,pair.Length+1);
   pair[pair.Length-1]="battle-terrain 3";
   start=1;
  }
  Update(pair);FieldPage();
  if(gen==3)Check(Effects[0]=="Terrain: Underwater","terrain row");
  Check(Links.Count==2&&Links[start]==13&&Links[start+1]==76,"two weather sources");
  AbilityDex(start,13);
  AbilityDex(start+1,76);
  Update(Rows(Rain(3,true),7,76,true));
  Check(Links.Count==1&&Links[0]==76,"remaining source");
  CheckWeather(0);
  Update(Rows(Rain(2,true),7,76,true,0));
  CheckWeather(10);
 }
 static void BrokenSnapshots(){
  foreach(string fault in new[]{"missing","short","null row","flags","gone","bad field"}){
   var valid=Rows(Rain(4),6,13);
   Update(valid);FieldPage();Hover(0);
   Check(Hint.Contains(Abilities[12]),"missing pre-interruption hover");
   var broken=(string[])valid.Clone();
   switch(fault){
    case "missing":broken=null;break;
    case "short":broken=new[]{"partial"};break;
    case "null row":broken[4]=null;break;
    case "flags":broken[9]="invalid";break;
    case "gone":broken[8]="-";break;
    case "bad field":broken[10]=Weather(0x80000,5);break;
   }
   Update(broken);
   Check(Caption==null&&Effects.Count==0&&Links.Count==0&&(int)Get("fieldPage")==0&&
    (int)Prop("EffectiveWeatherType")==0,"stale weather after "+fault);
   CheckHover((int)Get("hover")==-1&&Hint=="","stale hint after "+fault+" "+Hint);
   Update(valid);
   Check((bool)Get("hasWeather")&&Links.Count==1,"recovery "+fault);
   CheckWeather(0);
  }
 }
 [STAThread] static int Main(string[] args){
  en=args.Length>0&&args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,en);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-weather-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   int count=0;
   foreach(string game in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"}){
    code=game;
    foreach(int width in new[]{300,355}){
     using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
      Set("recordRoot",Path.Combine(scratch.FullName,code+width));
      Set("variablePower",true);Set("followEnemy",false);Set("showFirstFight",true);
      gen=(int)Get("generation");panel.Size=new Size(width,234);
      Timers();FieldPage();Suppression();MultipleSources();HoverAndExpiry();BrokenSnapshots();
      count++;
     }
    }
   }
   if(hoverErrors.Count!=0)throw new Exception(String.Join(Environment.NewLine,hoverErrors));
   Console.WriteLine("Weather "+(en?"en":"zh")+" "+count+" configurations OK");
   return 0;
  }catch(Exception e){Console.Error.WriteLine(code+" "+e.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
