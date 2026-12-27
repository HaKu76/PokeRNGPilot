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
 static Control Find(string name){
  var links=((Control)Get("dexPanel")).Controls.Find(name,true);
  Check(links.Length==1,"missing or duplicate "+name);
  return links[0];
 }
 static void Click(string name){
  var link=Find(name);
  var parent=link.Parent as ScrollableControl;
  if(parent!=null&&parent.AutoScroll)parent.ScrollControlIntoView(link);
  Check(link.Enabled&&link.Visible&&link.Parent.ClientRectangle.Contains(link.Bounds),"clipped "+name+" "+link.Bounds);
  typeof(Control).GetMethod("OnClick",Instance).Invoke(link,new object[]{EventArgs.Empty});
 }
 static void Back(){((Action)Get("dexBack"))();}
 static void CloseDex(){((Control)Get("dexPanel")).Dispose();}
 static void Trainers(){
  int id=xd?256:132,room=xd?10:15;
  string title=xd?"NEXIR":"DOKEN";
  Call("OpenDex","R",0);
  var teams=(Dictionary<int,List<int[]>>)Get("trainerTeams");
  var icons=(int[])Get("icons");
  var moves=(string[])Get("moves");
  int total=0;
  Check(teams.Count==(xd?427+62:467),"battles");
  foreach(var pair in teams)foreach(var unit in pair.Value){
   total++;
   Check(icons[unit[1]]>0,"invalid species #"+pair.Key);
   for(int m=5;m<9;m++)Check(unit[m]==0||unit[m]<moves.Length&&!String.IsNullOrEmpty(moves[unit[m]]),"move #"+pair.Key+" "+unit[m]);
  }
  Check(total==(xd?1509+136:1523),"trainer party slots");
  Check(moves[356]==(xd?"Shadow Blitz":"Shadow Rush"),"wrong game's Shadow move");
  Click("TrainerLookup");
  Draw("index");
  Find("TrainerQuery").Text="#"+id;
  Click("TrainerCard"+id);
  Check(Find("TrainerName").Text.Contains(title),"wrong battle title");
  Check(Find("TeamStatsSource").Text==(english?"Base stats":"种族值"),"estimated values presented as actual");
  Click("TrainerName");
  Find("LocalTrainer"+id);Draw("location");Back();
  Click("Member2");Draw("trainer");
  Click("TeamMove0");
  if(xd){
   Check(Find("DexTitle").Text.Contains("Shadow Blitz"),"move 356");
   Click("DexPrevious");Click("DexNext");
   Check(Find("DexTitle").Text.Contains("Shadow Blitz"),"invalid move 355");
  }
  Back();Click("TeamSpecies");Find("SpeciesTrainers");Back();Back();
  Check(Find("TrainerQuery").Text=="#"+id,"lost trainer query");
  CloseDex();
  Call("OpenDex","M",356);Draw("shadow");
  Check(Find("DexTitle").Text.Contains(moves[356]),"shadow move title");
  CloseDex();
  Func<int[],int,string> build=(unit,pid)=>{
   var values=Member(icons[unit[1]],pid).Split(' ');
   values[2]=unit[2].ToString();
   for(int m=0;m<4;m++)values[12+2*m]=unit[5+m].ToString();
   return String.Join(" ",values);
  };
  var members=teams[id].ConvertAll(unit=>build(unit,200+unit[1]));
  string first=members[0],third=members[2],ally=Member(25,101);
  string battle=xd?"cube-battle 256 1 49":"cube-battle 132 0 130";
  string[] rows={"","12",ally,"-","-","-","-","-",first,"-1 -1","location "+room,
   "cube-roster "+members[1]+"|"+third+"|-|-|-",
   "cube-field 0;"+ally+";12 12 0 9|-|0;"+first+";10 10 0 7|2;"+third+";11 11 0 9",battle};
  Update(rows);Call("SelectBattler",6,true);Draw("foe");
  Check((int)Get("opposingTrainer")==id,"battle not recognized");
  Check((int)Call("Hit",panel.Width-75,222)==78,"trainer footer");
  typeof(Control).GetMethod("OnMouseDown",Instance).Invoke(panel,new object[]{new MouseEventArgs(MouseButtons.Left,1,panel.Width-75,222,0)});
  Check(Find("TeamStatsSource").Text==(english?"Stats":"能力值")&&Find("Estimate0").Text.Contains("100"),"missing live stats");
  Draw("live");
  rows[13]="cube-battle "+id+" 4 1";Update(rows);
  Check((int)Get("opposingTrainer")==0&&Find("TeamStatsSource").Text==(english?"Base stats":"种族值"),"stale stats");
  CloseDex();
  rows[13]=battle;rows[11]="cube-roster "+ally+"|"+third+"|-|-|-";Update(rows);
  Check((int)Get("opposingTrainer")==0,"mismatched roster");
  rows[12]=battle;Array.Resize(ref rows,13);
  Check(!Valid(rows),"battle without field");
  Array.Resize(ref rows,11);
  rows[8]="-";rows[10]="location "+(xd?7:11);
  var player=ally.Split(' ');
  player[1]="8998";player[12]="355";player[14]=xd?"374":"357";player[16]="356";
  rows[2]=String.Join(" ",player);
  Update(rows);
  Check(((string)Call("RouteHint",0)).Contains(xd?"CIPHER LAB":"PRE GYM"),"building location");
  Call("OpenDex","R",(int)Get("currentRoute"));
  Check(Find("DexTitle").Text.Contains(xd?"CIPHER LAB":"PRE GYM"),"building page");
  Draw("area");CloseDex();
  var history=(System.Collections.IDictionary)Get("history");
  var learned=(System.Collections.IList)history[Call("Identity",Slot(0))];
  Check(learned.Count==1&&((string)learned[0].GetType().GetProperty("text").GetValue(learned[0],null)).Contains(moves[356]),"invalid move in history");
  Check((int)Call("ListedMove",Slot(0),0,false)==0&&(int)Call("ListedMove",Slot(0),1,false)==0,"invalid move on home");
  Draw("locked");
  Action<int,string> replay=(number,wire)=>{
   var party=teams[number];
   string opponent=build(party[party.Count==1?0:1],601);
   string[] rest={"-","-","-","-","-"};
   for(int i=1;i<party.Count;i++)rest[i-1]=build(party[i==1?0:i],601+i);
   var snapshot=new[]{"","12",ally,"-","-","-","-","-",opponent,"-1 -1",
    "cube-roster "+String.Join("|",rest),"cube-field 0;"+ally+";12 12 0 9|-|0;"+opponent+";10 10 0 7|-","cube-battle "+wire};
   Update(snapshot);
  };
  replay(xd?55:10,xd?"55 6 9":"10 0 10");
  Check((int)Get("opposingTrainer")== (xd?55:10)&&((int[])Get("cubeTeamSlots"))[0]==1,"identical species swapped");
  if(xd){
   replay(439,"439 1 231");
   Check((int)Get("opposingTrainer")==0,"ambiguous copies");
   replay(1001,"288 4 4 1");
   Check((int)Get("opposingTrainer")==1001,"simulation override");
   replay(1001,"288 4 4 51");
   Check((int)Get("opposingTrainer")==0,"empty simulation");
   replay(1001,"288 4 4 32");
   Check((int)Get("opposingTrainer")==0,"simulation trainer mismatch");
  }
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
     Trainers();
    }
   }
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
