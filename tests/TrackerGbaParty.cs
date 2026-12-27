using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Offline probes for Battle.togglePokemonViewed, TrackerScreen and TeamViewArea.
// Fixtures never read a running emulator or use the system clipboard.
static class TrackerGbaParty {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Control panel;
 static string preview;
 static Type type;
 static object Read(string name){return type.GetField(name,I).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,I).SetValue(panel,value);}
 static object Call(string name,params object[] values){return type.GetMethod(name,I).Invoke(panel,values);}
 static void Assert(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static void Draw(string sample=null){
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   if(preview!=null&&sample!=null)image.Save("work/"+preview+sample+".png");
  }
 }
 static void Page(string page,int selected){
  Assert(Read("page").ToString()==page&&(int)Read("pick")==selected,
   "expected "+page+"/"+selected+" got "+Read("page")+"/"+Read("pick"));
  Draw();
 }
 static void Press(int action=0){
  int mask=(int)Call("PadMask",action);
  foreach(int keys in new[]{0,mask,mask,0})Call("HandlePad",keys);
 }
 static void Click(int x,int y,MouseButtons button=MouseButtons.Left){
  Call("OnMouseDown",new MouseEventArgs(button,1,x,y,0));
 }
 static void Select(int index){Click(((int)Call("TabEdge",index)+(int)Call("TabEdge",index+1))/2,12);}
 static string Hint(){return ((ToolTip)Read("tip")).GetToolTip(panel);}
 static void Hover(int x,int y,int hit){
  Call("OnMouseMove",new MouseEventArgs(MouseButtons.None,0,x,y,0));
  Assert((int)Read("hover")==hit,"hover expected "+hit+" got "+Read("hover"));
  if(hit>=0)Assert(Hint().Length>0,"empty hover "+hit);
 }
 static void Open(int x,int y,int dex){
  Click(x,y);
  var host=(Control)Read("dexPanel");
  Assert(host!=null,"no dex for "+dex);
  var titles=host.Controls.Find("DexTitle",true);
  Assert(titles.Length==1&&titles[0].Text.StartsWith("#"+dex.ToString("000")),"wrong dex "+dex);
  Draw();
  ((Action)Read("dexBack"))();
  Assert(host.IsDisposed,"return from dex");
 }
 static string Mon(int id,int pid,int item=13){
  return id+" "+pid+" 100 0 232 123 124 125 126 127 113 0 33 31 45 32 22 19 14 10 "+item;
 }
 static void Update(string[] data){Call("UpdateTeam",data,null);}
 static object Property(string name){return type.GetProperty(name,I).GetValue(panel,null);}
 static void Key(Keys key){
  Assert((bool)Call("ProcessCmdKey",new Message(),key),"shortcut "+key);
 }
 static string Roster(int trainer){
  string value="trainer-party "+trainer+" 0";
  var stats=(string[])Read("stats");
  foreach(int[] mon in (System.Collections.IEnumerable)((System.Collections.IDictionary)Read("trainerTeams"))[trainer]){
   int slot=Array.FindIndex(stats,row=>row.StartsWith(mon[1]+" "))+1;
   Assert(slot>0,"species mapping");
   value+=" "+slot+" "+mon[2];
  }
  return value;
 }
 static void FooterAndKeys(string code,string[] party){
  // TrackerScreen carousel and Input.getJoypadInputFormatted edge detection.
  bool fr=code.StartsWith("BPR")||code.StartsWith("BPG");
  var rows=new string[party.Length+4];party.CopyTo(rows,0);
  rows[0]="1000 0";rows[9]="-1 85";
  rows[11]="layout "+(fr?5:3);
  rows[12]="trainers "+new string('0',2*(fr?96:code=="BPEJ"?108:87));
  rows[13]="stats 0 100 0 0 0 0 0 0 0 0 0 0";rows[14]="map 1 1 1 1 1 1 1 1";
  Set("badgeStyle",0);Set("badgeLayout",0);Set("rotation",2);
  Set("pedometer",true);Set("showRoute",true);
  Update(rows);
  Key(Keys.D2);Page("Home",1);Key(Keys.D4);Page("Home",1);
  Key(Keys.D1);Page("Home",0);
  Key(Keys.M);Page("Menu",0);Key(Keys.Escape);Page("Home",0);
  Key(Keys.B);Page("Battle",0);Key(Keys.Escape);Page("Home",0);
  Key(Keys.D);Assert(Read("dexPanel")!=null,"dex shortcut");
  Key(Keys.PageDown);Key(Keys.PageUp);Key(Keys.Escape);Page("Home",0);
  Set("footerPage",0);
  Assert((int)Property("CurrentFooter")==0&&(long)Property("Steps")==100,"steps");
  Hover(20,220,54);
  Click(panel.Width-35,220);Assert((long)Property("Steps")==0,"reset");
  rows[13]=rows[13].Replace(" 100 "," 107 ");Update(rows);
  Assert((long)Property("Steps")==7,"delta");
  Click(panel.Width-35,220);Click(panel.Width-35,220);
  Assert((long)Property("Steps")==107,"restore");
  Set("footerPage",1);Assert((bool)Property("BadgeView"),"badge footer");Draw();
  Set("footerPage",2);Assert((int)Property("CurrentFooter")==2,"route footer");Draw("route");
  Hover(65,220,56);Click(65,220);
  Assert(Read("dexPanel")!=null,"route link");Key(Keys.Escape);
  Press(8);Assert(Read("dexPanel")!=null,"info on map");Key(Keys.Escape);
  var fight=new string[rows.Length+2];rows.CopyTo(fight,0);
  fight[8]=Mon(74,241)+" 0 0 0 0 0 0 0 0 0 0 0 7 5 8 4 9 6 6 0";
  fight[9]="0 85";fight[15]=Roster(fr?414:265);fight[16]="attack 33 12";
  Set("rotateStages",true);Set("rotateDamage",true);Set("showTrainerSummary",true);
  Update(fight);Page("Home",6);
  Key(Keys.D1);Key(Keys.D0);Page("Home",6);
  Press(1);Assert((int)Read("padStat")==0,"stat highlight");
  Press(2);Assert(((System.Collections.IDictionary)Read("marks")).Contains(74),"stat mark");
  Call("AdvanceGbaPad",0,150);Assert((int)Read("padStat")==-1,"stat timeout");
  Press(8);Assert(Read("dexPanel")!=null,"info in battle");Key(Keys.Escape);
  Set("battleStat",-1);
  for(int i=0;i<5;i++){
   Call("AdvanceBattleStat");Assert((int)Property("ActiveBattleStat")==i,"battle stage "+i);Draw();
  }
  Call("AdvanceBattleStat");
  Assert((bool)Property("DamageView"),"last attack");
  Open(18,220,33);
  Update(rows);Assert((int)Property("CurrentFooter")==3,"trainer progress");
  Hover(65,220,607);Click(65,220);Assert(Read("dexPanel")!=null,"trainer link");Key(Keys.Escape);
  rows[0]="1299 0";Update(rows);Assert((int)Property("CurrentFooter")==3,"summary duration");
  rows[0]="1300 0";Update(rows);Assert((int)Property("CurrentFooter")==2,"summary expiry");
  Update(party);Assert((int)Property("CurrentFooter")==-1,"clear footer");
 }
 static void Check(string code,int width){
  panel.Size=new Size(width,234);
  Call("ReadRoutes");
  Set("showItem",true);Set("followEnemy",true);Set("gbaPad",true);Set("showEggData",false);
  Set("badgeStyle",2);
  var party=new[]{"","125",Mon(1,101),Mon(4,102),Mon(7,103),Mon(25,104),Mon(6,105),Mon(35,106),"-","-1 -1","egg-slots 8"};
  Update(party);
  Page("Home",0);
  Press();Page("Home",0);
  Select(2);Page("Home",2);
  Select(3);Page("Home",2);
  var battle=(string[])party.Clone();
  battle[8]=Mon(52,201);battle[9]="2 -1";
  Update(battle);Page("Home",6);
  Press();Page("Home",2);
  Press();Page("Home",6);
  var pair=new string[party.Length+1];
  battle.CopyTo(pair,0);
  pair[pair.Length-1]="double 0 "+Mon(54,202);
  Update(pair);Page("Home",7);
  foreach(int slot in new[]{2,6,0,7}){Press();Page("Home",slot);}
  if(code=="BPEJ")foreach(int trainer in new[]{514,734}){
   if(!((System.Collections.IDictionary)Read("trainerTeams")).Contains(trainer))throw new Exception("missing trainer "+trainer);
   Set("opposingTrainer",trainer);
   foreach(int slot in new[]{2,6,7}){Press();Page("Home",slot);}
  }
  Set("opposingTrainer",0);
  Select(6);Page("Home",6);Select(7);Page("Home",7);
  Update(battle);Page("Home",6);
  Update(party);Page("Home",0);
  Draw("home");
  Hover(70,86,87);
  var item=(string)Call("StatCopyText",87);
  Assert(item.Length>0&&Hint().Contains(item),"wrong item tooltip or copy payload");
  party[2]=Mon(1,101,0);Update(party);
  Assert(Hint()==""&&(int)Read("hover")==-1&&(int)Call("Hit",70,86)!=87,"stale held item");
  Hover(70,101,47);Open(70,101,65);Page("Home",0);
  foreach(int row in new[]{0,1,2,3}){
   Hover(70,155+16*row,10+row);
   Click(70,155+16*row);
   Assert((int)Read("detail")==row,"wrong detail");
   Hover(70,155,48);
   Open(70,155,new[]{33,45,22,14}[row]);
   Assert((int)Read("detail")==row,"lost detail");
   Click(70,155,MouseButtons.Right);
   Assert((int)Read("detail")==-1,"stuck in detail");
  }
  Click(width-40,12);Page("Menu",0);
  Click(45,113);Page("Party",0);Draw("party");
  for(int slot=0;slot<6;slot++){
   var rect=(Rectangle)Call("PartyCard",slot);
   Assert(panel.ClientRectangle.Contains(rect),"overflow "+slot);
   int x=rect.Left+12,y=rect.Top;
   if(slot==3){
    foreach(int dx in new[]{0,34})foreach(int dy in new[]{7,23,73}){
     Hover(x+dx,y+dy,-1);Click(x+dx,y+dy);Page("Party",0);
     Assert(Read("dexPanel")==null,"egg revealed");
    }
    continue;
   }
   Hover(x,y+23,220+slot);
   Open(x,y+23,new[]{1,4,7,25,6,35}[slot]);Page("Party",0);
   Hover(x,y+74,232+slot);
   Open(x,y+74,new[]{65,66,67,9,66,56}[slot]);Page("Party",0);
   Hover(x+32,y+23,226+slot);Click(x+32,y+23);Page("Defense",slot);
   Assert(Hint()=="","stale party tooltip on defense");
   Click(width-22,43);Page("Party",0);
   Hover(x,y+8,30+slot);Click(x,y+8);Page("Home",slot);
   Assert(Hint()=="","stale party tooltip on selection");
   Click(65,156);Click(65,156,MouseButtons.Right);Page("Home",slot);
   Click(65,76,MouseButtons.Right);Page("Party",0);
  }
  Click(width-22,43);Page("Menu",0);
  Click(width-40,12);Page("Home",0);
  FooterAndKeys(code,party);
 }
 [STAThread] static int Main(string[] args){
  Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-gba-party-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,scratch.FullName);
   foreach(var code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ"})foreach(int width in new[]{300,355}){
    try{
     using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
      Set("recordRoot",Path.Combine(scratch.FullName,code+width));
      preview=args.Length>1&&code=="AXVJ"&&width==300?code+args[0]:null;
      Check(code,width);
     }
    }catch(Exception ex){Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());return 1;}
    Console.WriteLine(code+" "+width+" "+args[0]+" OK");
   }
  }finally{scratch.Delete(true);}
  return 0;
 }
}
