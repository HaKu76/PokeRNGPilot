using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Navigate the CTR tracker with offline snapshots and isolated local history.
static class TrackerCtrRoutes {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type type;
 static Control panel;
 static string preview,code;
 static bool english;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Property(string name){return type.GetProperty(name,Instance).GetValue(panel,null);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(code+" "+panel.Width+" "+message);}
 static void Update(int zone){
  string ally="25 101 15 0 40 17 18 19 20 21 35 9 33 31 45 10 52 10 242 10 0 0 0 0 0 0 0 0 0 0 0 0 0 0";
  string[] rows={"","125",ally,"-","-","-","-","-","-","-1 -1","genders 0 0 0 0 0 0 255","location "+zone};
  if(zone<0)Array.Resize(ref rows,11);
  Call("UpdateTeam",rows,null);
 }
 static void Draw(string key){
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   if(preview!=null)image.Save(preview+key+".png");
  }
 }
 static Control Find(string name){
  var links=((Control)Get("dexPanel")).Controls.Find(name,true);
  Check(links.Length==1,"missing or duplicate "+name+" ("+links.Length+")");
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
 static void Footer(){
  Check((bool)Property("RouteView"),"route footer hidden");
  Check((int)Call("Hit",35,222)==56,"route hit target");
  Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,35,222,0));
 }
 static void Test(){
  bool xy=code.StartsWith("EK"),ao=code.StartsWith("EC"),sm=code.StartsWith("BN");
  int zone=xy?270:ao?25:sm?6:10,id=xy?1:ao?12:35;
  int boss=xy?6:ao?561:23;
  string name=xy?"Viola":ao?"Roxanne":"Hala";
  Set("showRoute",true);Set("pedometer",false);
  Update(zone);
  var teams=(Dictionary<int,List<int[]>>)Get("trainerTeams");
  Check(teams.Count==(xy?784:ao?949:sm?484:652),"incomplete trainer list: "+teams.Count);
  var maps=(Dictionary<int,int>)Get("mapRoutes");
  Check(maps.Count==(xy?360:ao?536:sm?295:380),"incomplete field index: "+maps.Count);
  Check((int)Get("currentRoute")==maps[zone],"wrong route");
  string title=(string)Property("CurrentRouteTitle");
  Check(title.Contains(xy?"12":ao?"103":english?"Melemele":"美乐美乐"),"unexpected route "+title);
  Draw("footer");
  Footer();Draw("route");
  Click("LocalTrainers");Draw("local");
  Click("LocalTrainer"+id);Draw("team");
  Check(Find("TrainerName").Text.Contains("#"+id),"wrong trainer");
  Check(Find("TeamStatsSource").Text==(english?"Base stats":"种族值"),"unobserved stats");
  string second=Find("Member1").AccessibleName;
  Click("Member1");
  Check(Find("TeamSpecies").Text.Contains(second),"wrong party member");
  Click("TeamSpecies");Find("SpeciesTrainers");Back();
  Check(Find("TeamSpecies").Text.Contains(second),"lost party member");
  Back();Find("LocalTrainer"+id);
  CloseDex();
  Call("OpenDex","R",0);
  Click("TrainerLookup");Find("TrainerQuery").Text="#"+id;Draw("index");
  Click("TrainerCard"+id);Click("TrainerName");
  Find("LocalTrainer"+id);Back();Find("TrainerName");Back();
  Check(Find("TrainerQuery").Text=="#"+id,"lost trainer query");
  Find("TrainerQuery").Text="#"+boss;
  Click("TrainerCard"+boss);Draw("boss");
  Check(Find("TrainerName").Text.Contains(name),"wrong boss");
  Click("TeamMove0");Back();Find("TrainerName");CloseDex();
  if(!xy&&!ao){
   Update(0);
   Check((int)Get("currentRoute")==maps[0],"zone zero dropped");
   Footer();Click("LocalTrainers");Find("LocalTrainer1");CloseDex();
  }
  Update(xy?343:ao?71:sm?1:3);
  Footer();
  var sections=(ComboBox)Find("FieldSections");
  Check(sections.Items.Count>=3&&sections.SelectedIndex==0,"combined zone choices");
  Draw("sections");
  sections.SelectedIndex=2;
  typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",Instance).Invoke(sections,new object[]{EventArgs.Empty});
  Check(((Control)Get("dexPanel")).Controls.Find("FieldSections",true).Length==0,"section link did not open");
  Back();Find("FieldSections");CloseDex();
  Update(65535);
  Check((int)Get("currentRoute")==0&&!(bool)Property("RouteView"),"stale unknown zone");
  Update(zone);Update(-1);
  Check((int)Get("currentRoute")==0&&!(bool)Property("RouteView"),"stale disconnected zone");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  english=args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-ctr-routes-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string game in new[]{"EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    code=game;
    foreach(int width in new[]{300,355}){
     try{
      using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
       Set("recordRoot",Path.Combine(scratch.FullName,code+width));
       if(args.Length>1)preview=args[1]+args[0]+code+width;
       panel.Size=new Size(width,234);panel.CreateControl();
       Test();
      }
     }catch(Exception error){Console.Error.WriteLine(code+" "+width+" "+error.GetBaseException());return 1;}
    }
    Console.WriteLine(code+" OK");
   }
   return 0;
  }finally{scratch.Delete(true);}
 }
}
