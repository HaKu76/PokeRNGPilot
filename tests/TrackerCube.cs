using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Exercise both the optional Dolphin sections and the older roster-only wire format.
static class TrackerCube {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type type;
 static MethodInfo frame;
 static Control panel;
 static string code,preview;
 static bool xd,english;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static object Prop(string name){return type.GetProperty(name,Instance).GetValue(panel,null);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool value,string why){if(!value)throw new Exception(code+" "+panel.Width+" "+why);}
 static long[] Slot(int i){return ((long[][])Get("slots"))[i];}
 static string Member(int id,int pid,int hp=80,int status=0){
  var row=new int[status==0?32:36];
  row[0]=id;row[1]=pid;row[2]=30;row[4]=100;row[10]=hp;
  for(int i=5;i<10;i++)row[i]=40;
  row[12]=id==132?144:85;row[13]=10;row[29]=76543;
  if(status!=0){row[32]=55;row[33]=1;row[34]=900;row[35]=status;}
  return String.Join(" ",row);
 }
 static bool Valid(string[] rows){return (bool)frame.Invoke(null,new object[]{rows});}
 static void Update(string[] rows){
  Check(Valid(rows),"wire format");
  Call("UpdateTeam",rows,null);
 }
 static void Draw(string key){
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   if(preview!=null&&key!=null&&code.EndsWith("J")&&panel.Width==300)image.Save(preview+code+key+".png");
  }
 }
 static void Test(){
  Set("followEnemy",false);Set("allowPin",true);Set("showRoute",true);
  string[] rows={"","12",Member(25,101),Member(132,102),"-","-","-","-",Member(25,201),"-1 -1 1 13 4 20",
   xd?"stats 123 9999999 3500 100":"stats 123 9999999 200 3500 100","stones 1","care 25 10 12 810",
   xd?"location 90":"location 25","cube-roster "+Member(7,202,0)+"|-|"+Member(25,204)+"|-|-","cube-field "};
  string ally="1;"+Member(132,102,31)+";15 2 0 76 406 121 122 123 124 125 85 5 45 5 0 0 0 0|0;"+rows[2]+";12 12 0 13|";
  string left="3;"+Member(25,204,32,64)+";10 10 0 7";
  string right="0;"+Member(25,201,40,16)+";11 11 0 9";
  Check(!Valid(rows),"truncated field");
  rows[15]="cube-field "+ally+left+"|"+right;
  string raw=String.Join("\n",rows);
  Update(rows);
  Check(raw==String.Join("\n",rows),"raw snapshot was mutated");
  Check((int)Get("lead")==1&&(int)Get("partner")==0&&(int)Prop("FoeColumns")==2,"formation");
  Check(Slot(6)[1]==204&&Slot(7)[1]==201&&Slot(6)[10]==32&&(int)Get("cubeFainted")==2,"roster to lane");
  Check((int)Call("Status",Slot(6))==1&&(int)Call("Status",Slot(7))==4,"status");
  Check(((string)Call("ShadowHint",Slot(6))).Contains("Shadow EXP 900"),"shadow and status");
  Check((int)Call("EffectiveAbility",Slot(6))==7&&(int)Call("EffectiveAbility",Slot(1))==76,"live ability");
  Check(((int[])Call("MemberData",Slot(1)))[0]==384&&Slot(1)[5]==121&&Slot(1)[12]==85,"Transform");
  Check(((long[])Call("HistoryMember",Slot(1)))[12]==144,"Transform in history");
  Call("SelectBattler",1,true);Call("FocusFoe",7);
  Check((int)Call("TargetSlot",0)==7&&(int)Call("TargetSlot",1)==-1,"focus right");
  Call("SelectBattler",6,true);
  Check((int)Prop("cubeOrdinal")==3&&(bool)Prop("PinVisible"),"left index");
  Draw("double");
  Call("CycleCubeEnemy",-1);
  Check(((long[])Prop("ViewedMember"))[1]==202&&Slot(6)[1]==204&&Slot(7)[1]==201&&!(bool)Prop("PinVisible"),"bench browsing");
  Call("TogglePin",6);
  Check(Get("pinnedFoe")==null,"bench pinned active foe");
  rows[15]="cube-field "+ally+right+"|"+left;
  Update(rows);
  Check(Slot(6)[1]==201&&Slot(7)[1]==204&&((long[])Prop("ViewedMember"))[1]==202,"swap with preview");
  Call("CycleCubeEnemy",1);
  Check((int)Get("pick")==7&&Get("cubePreview")==null,"return to live right");
  Call("TogglePin",7);Draw("pin");
  rows[15]="cube-field "+ally+left+"|"+right;
  Update(rows);
  Check(((long[])Prop("ViewedMember"))[1]==204&&Slot(7)[1]==201,"pin across swap");
  Call("TogglePin",6);
  rows[15]="cube-field "+ally+left.Replace("25 204 ","25 222 ")+"|"+right;
  Update(rows);
  Check(Slot(6)==null&&Slot(7)[1]==201,"stale left lane");
  rows[15]="cube-field -|-|"+left+"|"+left;
  Update(rows);
  Check(Slot(6)[1]==204&&Slot(7)==null&&Slot(1)[12]==144,"duplicate lane, Transform end");
  Array.Resize(ref rows,15);
  Update(rows);
  Call("SelectBattler",6,true);
  Check(Slot(7)==null&&(int)Call("Status",Slot(6))==0,"legacy roster");
  Call("CycleCubeEnemy",1);
  long tracked=Slot(6)[1];
  rows[14]="cube-roster "+Member(25,204)+"|-|"+Member(7,202,0)+"|-|-";
  Update(rows);
  Check(Slot(6)[1]==tracked,"same individual after reordering");
  rows[8]="-";Array.Resize(ref rows,14);
  Update(rows);Call("SelectBattler",0,true);
  Check(Slot(6)==null&&Slot(7)==null&&Get("cubePreview")==null&&(int)Get("cubeCount")==0,"clear opponents");
  Check((bool)Prop("RouteView")&&((string)Prop("CurrentRouteTitle")).Contains(xd?(english?"Rock":"岩石"):"Pyrite Bldg"),"map footer");
  Draw("location");
  if(!xd){
   rows[13]="location 15";Update(rows);
   string title=(string)Prop("CurrentRouteTitle");
   Check(title.Contains("Pyrite Town")&&title.Contains("Pyrite Cave")&&((List<int>)Get("sharedRoom")).Count==3,"ambiguous room");
   string hints="";
   for(int i=0;i<12;i++)hints+=(string)Call("RouteHint",1);
   Check(hints.Contains("Outside")&&hints.Contains("Duel Square")&&hints.Contains("Entrance"),"room cards");
   Draw("exits");
  }
  rows[13]="location 65535";Update(rows);
  Check((int)Get("currentRoute")==0&&Get("sharedRoom")==null&&!(bool)Prop("RouteView"),"unknown room");
  int wallet=xd?2:3;
  var values=(long[])Get("gameCounters");
  Check(values.Length==wallet+2&&values[1]==9999999&&values[wallet]==3500&&values[wallet+1]==100,"counters");
  Call("ShowCounters");Draw("stats");
  rows[10]=xd?"stats 0 10000000 -1 387":"stats 0 10000000 5 -1 387";Update(rows);
  values=(long[])Get("gameCounters");
  Check(values[0]==0&&values[1]==-1&&values[wallet]==-1&&values[wallet+1]==-1,"partial counters");
  Draw(null);((Control)Get("counterPanel")).Dispose();
  Array.Resize(ref rows,10);Update(rows);
  Check(Get("gameCounters")==null&&(int)Get("stoneMask")==0,"stale wallet");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");frame=app.GetType("PartyReader").GetMethod("CubeFrame",Static);
  english=args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  if(args.Length>1)preview=args[1]+args[0];
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-cube-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string game in new[]{"GC6J","GC6E","GXXJ","GXXE"}){
    code=game;xd=game.StartsWith("GXX");
    foreach(int width in new[]{300,355})using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
     Set("recordRoot",Path.Combine(scratch.FullName,code+width));
     Set("iconSet",0);panel.Size=new Size(width,234);
     Test();
    }
   }
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
