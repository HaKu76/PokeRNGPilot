using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Offline input and rendering tests. All tracker history goes to an isolated directory.
static class TrackerRouteViews {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static object Get(object o,string key){return o.GetType().GetField(key,I).GetValue(o);}
 static void Set(object o,string key,object v){o.GetType().GetField(key,I).SetValue(o,v);}
 static object Call(object o,string key,params object[] args){return o.GetType().GetMethod(key,I).Invoke(o,args);}
 static void Require(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static void Mouse(Control panel,string action,MouseButtons button=MouseButtons.None,int delta=0,int x=30,int y=122){
  Call(panel,"OnMouse"+action,new MouseEventArgs(button,1,x,y,delta));
 }
 static Control Find(Control host,string key){return host.Controls.Find(key,true).Single();}
 static void Click(Control c){Call(c,"OnClick",EventArgs.Empty);}
 static IEnumerable<string[]> Rows(object route){return ((IEnumerable)Get(route,"entries")).Cast<string[]>().Where(a=>a[0]=="W");}
 static void Draw(Control panel,string key){
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   if(key!=null)image.Save("work/"+key+".png");
  }
 }
 static void Gba(Control panel,string preview){
  var routes=(IList)Get(panel,"routes");
  object route=routes.Cast<object>().First(r=>Rows(r).Where(e=>e[2]=="Walking").Select(e=>e[3]).Distinct().Count()>=4);
  int map=(int)Get(route,"layout"),id=routes.IndexOf(route)+1;
  var pool=Rows(route).Where(e=>e[2]=="Walking").Select(e=>int.Parse(e[3])).Distinct().ToArray();
  Call(panel,"SwitchLog","sample");
  Action<int,int,uint,string> store=(dex,level,pid,method)=>Call(panel,"StoreWild",map,dex,level,pid,0u,false,method);
  // Late resolution of a legacy row must not replace the first resolved entry on export.
  store(pool[0],3,25,null);
  store(pool[1],15,26,"Walking");
  store(pool[0],3,25,"Walking");
  store(pool[0],3,25,"Walking");
  store(pool[1],16,27,"Walking");
  store(pool[2],7,28,"Surfing");
  Call(panel,"WriteMarks");
  Call(panel,"SwitchLog","other");
  Require((string)Call(panel,"MethodProgress",route,"Walking")=="0/"+pool.Length,"Record leak");
  Call(panel,"SwitchLog","sample");
  Require((string)Call(panel,"MethodProgress",route,"Walking")=="2/"+pool.Length,"Method progress");
  Call(panel,"OpenFilteredDex","R",id,"Walking");
  var host=(Control)Get(panel,"dexPanel");
  Func<int,Control> mode=n=>Find(host,"RouteDisplay"+n);
  Click(mode(0));
  var body=(Panel)mode(0).Parent;
  var tiles=body.Controls.Cast<Control>().Where(c=>c.Name.StartsWith("RouteSpecies")).ToArray();
  Require(tiles.Length==2&&tiles[0].Name=="RouteSpecies"+pool[1]&&tiles[1].Name=="RouteSpecies"+pool[0],"Appearance order");
  Require(tiles[0].AccessibleName.EndsWith("Lv.15–16    ×2")&&tiles[1].AccessibleName.EndsWith("Lv.3    ×1"),"Duplicate or wrong level");
  var unknown=host.Controls.Find("RouteUnknown",true);
  Require(unknown.Length==pool.Length-2&&unknown.All(c=>c.Text=="?"&&!c.TabStop&&c.Tag==null),"Hidden species");
  foreach(var tile in tiles.Concat(unknown)){
   Require(tile.Left>=0&&tile.Right<=body.ClientSize.Width,"Grid overflow");
   Require(!body.Controls.Cast<Control>().Any(c=>c!=tile&&tile.Bounds.IntersectsWith(c.Bounds)),"Overlapping tiles");
  }
  body.ScrollControlIntoView(tiles[0]);
  Draw(panel,preview);
  int scroll=body.AutoScrollPosition.Y;
  Click(tiles[0]);
  Find(host,"DexPortrait");
  ((Action)Get(panel,"dexBack"))();
  Require(body.AutoScrollPosition.Y==scroll&&host.Controls.Find("RouteUnknown",true).Length==unknown.Length,"Back from species");
  foreach(int n in new[]{1,2,3}){
   Click(mode(n));
   var texts=body.Controls.OfType<Button>().Where(c=>!c.Name.StartsWith("RouteDisplay")).Select(c=>c.Text);
   Require(texts.Any(t=>t.Contains("Lv."))==(n!=2)&&texts.Any(t=>t.Contains("%"))==(n!=1),"Mode "+n);
   Require(host.Controls.Find("RouteUnknown",true).Length==0,"Stale unknown");
  }
  Click(mode(0));
  int initialMethod=((ComboBox)Find(host,"RouteMethod")).SelectedIndex;
  Click(Find(host,"NextMethod"));
  Click(Find(host,"PreviousMethod"));
  Require(((ComboBox)Find(host,"RouteMethod")).SelectedIndex==initialMethod,"Method navigation");
  host.Dispose();
 }
 static long[] Mon(int dex,int pid){
  var data=new long[41];data[0]=dex;data[1]=pid;data[2]=12;
  for(int i=4;i<=10;i++)data[i]=25;
  for(int i=32;i<=38;i++)data[i]=6;
  return data;
 }
 static void Nds(Control panel,string preview){
  foreach(string option in new[]{"showRoute","showPid","showFirstFight","allowPin"})Set(panel,option,true);
  Set(panel,"pedometer",false);
  var routes=(IList)Get(panel,"routes");
  var maps=(Dictionary<int,int>)Get(panel,"mapRoutes");
  var map=maps.First(pair=>{
   var rows=Rows(routes[pair.Value-1]);
   return rows.Select(e=>e[3]).Distinct().Count()>1&&rows.Count()>rows.Select(e=>e[3]).Distinct().Count();
  });
  var route=routes[map.Value-1];
  var pool=Rows(route).Select(e=>int.Parse(e[3])).Distinct().ToArray();
  int gen=(int)Get(panel,"generation");
  var meta=((string[])Get(panel,"stats"))[pool[0]-1].Split();
  string active="active"+gen+" 6 456 "+meta[2]+" "+meta[3]+" 91"+(gen==5?" "+meta[4]+" 0 0 0":"");
  var foe=Mon(pool[0],456);foe[11]=int.Parse(meta[4]);foe[21]=17;
  var data=new[]{"1","125",string.Join(" ",Mon(25,123)),"-","-","-","-","-",string.Join(" ",foe),"0 -1","location "+map.Key,"wild-encounter",active};
  Call(panel,"UpdateTeam",data,125u);
  Call(panel,"SelectBattler",6,true);
  string ratio="1/"+pool.Length;
  Require((string)Call(panel,"NdsRouteProgress")==ratio,"Missing progress");
  Require((int)Call(panel,"Hit",30,122)==609&&(int)Call(panel,"Hit",75,122)!=609,"Encounter target");
  Mouse(panel,"Move");
  var tip=(ToolTip)Get(panel,"routeGrid");
  string initial=tip.GetToolTip(panel);
  Require(initial.Contains(ratio)&&initial.Contains("?")&&initial.Contains("Lv.12"),"Initial card");
  var cards=(IList)Get(panel,"routeCards");
  Action<string> draw=key=>{
   var size=(Size)Call(panel,"RouteGridSize");
   using(var image=new Bitmap(size.Width,size.Height)){
    using(var g=Graphics.FromImage(image))Call(panel,"DrawRouteGrid",g);
    if(preview!=null)image.Save("work/"+preview+key+".png");
   }
  };
  draw("Observed");
  Mouse(panel,"Down",MouseButtons.Left);
  int page=(int)Get(panel,"previewIndex");
  Require(page>0&&page==(int)Get(panel,"previewObservedPages")&&tip.GetToolTip(panel).Contains("%"),"Table switch");
  draw("Table");
  Mouse(panel,"Wheel",MouseButtons.None,-120);
  Require((int)Get(panel,"previewIndex")==(page+1)%cards.Count&&(int)Get(panel,"pick")==6,"Scroll changed foe");
  Mouse(panel,"Wheel",MouseButtons.None,120);
  Mouse(panel,"Down",MouseButtons.Left);
  Require(tip.GetToolTip(panel)==initial,"Return to records");
  Mouse(panel,"Down",MouseButtons.Left);
  Mouse(panel,"Move",MouseButtons.None,0,84);
  Require(tip.GetToolTip(panel)=="","Stale hover");
  Mouse(panel,"Move");
  Require(tip.GetToolTip(panel)==initial,"Hover reset");
  Mouse(panel,"Down",MouseButtons.Right);
  var host=(Control)Get(panel,"dexPanel");
  Require(host!=null&&tip.GetToolTip(panel)=="","Route shortcut");
  Find(host,"RouteMethod");
  ((Action)Get(panel,"dexBack"))();
  Require(Get(panel,"dexPanel")==null,"Route back");
  Call(panel,"TogglePin",6);
  Require((string)Call(panel,"NdsRouteProgress")=="","Pinned foe");
  Call(panel,"TogglePin",6);
  Require((string)Call(panel,"NdsRouteProgress")==ratio,"Unpin");
  Mouse(panel,"Move");
  Call(panel,"UpdateTeam",data.Concat(new[]{"trainer-party 1 0"}).ToArray(),125u);
  Require((string)Call(panel,"NdsRouteProgress")==""&&tip.GetToolTip(panel)=="","Stale trainer sighting");
  data[10]="location 65535";
  Call(panel,"UpdateTeam",data,125u);
  Require((string)Call(panel,"NdsRouteProgress")=="","Unknown location");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-view-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(var panel=(Control)Activator.CreateInstance(app.GetType("Pilot+TeamPanel"),new object[]{code})){
       panel.Size=new Size(width,234);
       Set(panel,"recordRoot",Path.Combine(scratch.FullName,code+width));
       Call(panel,"ReadRoutes");
       string preview=args.Length>1&&width==300&&(code=="BPEJ"||code=="IRBJ")?code+args[0]:null;
       if((int)Get(panel,"generation")==3)Gba(panel,preview);else Nds(panel,preview);
      }
     }catch(Exception ex){Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());return 1;}
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
  return 0;
 }
}
