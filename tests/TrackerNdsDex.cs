// Offline checks against PokemonOverviewScreen.lua and UIBaseClasses/SearchKeyboard.lua.
// Compile with Framework csc /codepage:65001, run once per locale (zh, en).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class TrackerNdsDex {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static object Read(object source,string name){return source.GetType().GetField(name,Instance).GetValue(source);}
 static object Call(object source,string name,params object[] args){
  return source.GetType().GetMethod(name,Instance).Invoke(source,args);
 }
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 static Control Host(Control panel){return (Control)Read(panel,"dexPanel");}
 static Control Find(Control panel,string name){
  var hits=Host(panel).Controls.Find(name,true);
  Check(hits.Length==1,name+" count "+hits.Length);
  return hits[0];
 }
 static void Click(Control panel,string name){
  var button=(Button)Find(panel,name);
  Check(button.Enabled,name+" disabled");
  button.PerformClick();
 }
 static void Back(Control panel){((Action)Read(panel,"dexBack"))();}
 static void Press(Control panel,Keys key){
  var e=new KeyEventArgs(key);
  typeof(Control).GetMethod("OnKeyDown",Instance).Invoke(Find(panel,"DexQuery"),new object[]{e});
  Check(e.SuppressKeyPress,"Unhandled "+key);
 }
 static int[] Cards(Control panel){
  return Find(panel,"PokemonGrid").Controls.Cast<Control>().Select(c=>(int)c.Tag).ToArray();
 }
 static void VerifyLayout(Control panel){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
  var grid=Find(panel,"PokemonGrid");
  foreach(var container in new[]{grid,grid.Parent}){
   var controls=container.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
   foreach(var c in controls){
    Check(container.ClientRectangle.Contains(c.Bounds),c.Name+" clipped "+c.Bounds+" "+container.ClientRectangle);
    foreach(var other in controls.Where(o=>o!=c))
     Check(!c.Bounds.IntersectsWith(other.Bounds),c.Name+" overlaps "+other.Name);
   }
  }
 }
 static void SelectSave(Control panel,uint identity){
  Call(panel,"UpdateTeam",new[]{"","","-","-","-","-","-","-","-","-1 -1"},identity);
 }
 static void CheckDetail(Control panel,int dex){
  Check(Find(panel,"DexTitle").Text.StartsWith("#"+dex.ToString("D3")),"Expected species "+dex);
 }
 static void Run(Control panel,string folder,int width,bool english){
  panel.GetType().GetField("recordRoot",Instance).SetValue(panel,folder);
  panel.Size=new Size(width,234);
  panel.CreateControl();
  SelectSave(panel,111);
  Call(panel,"OpenDex","P",0);
  var first=Cards(panel);
  Check(first.Length==4&&((ComboBox)Find(panel,"PokemonSort")).SelectedIndex==1,"Expected four name-sorted cards");
  VerifyLayout(panel);
  Click(panel,"PokemonPrevious");
  int last=Cards(panel).Last();
  Check(last!=first[0],"Previous page did not wrap");
  Click(panel,"PokemonNext");
  Check(first.SequenceEqual(Cards(panel)),"Next page did not wrap");
  Click(panel,"PokemonCard"+first[0]);
  Click(panel,"DexPrevious");CheckDetail(panel,last);
  Click(panel,"DexNext");CheckDetail(panel,first[0]);
  Click(panel,"DexNext");CheckDetail(panel,first[1]);
  Back(panel);
  Check(first.SequenceEqual(Cards(panel)),"Lost first page");
  var query=(TextBox)Find(panel,"DexQuery");
  var failures=new List<string>();
  foreach(char key in "BULBAX")Click(panel,"DexKey"+key);
  Check(!Cards(panel).Any()&&!Find(panel,"PokemonNext").Enabled,"Empty results");
  Click(panel,"DexErase");
  Check(query.Text=="BULBA"&&Cards(panel).SequenceEqual(new[]{1}),"Backspace");
  Click(panel,"DexClear");
  Check(query.Text==""&&first.SequenceEqual(Cards(panel)),"Clear");
  query.Text=new string('A',17);
  query.Select(17,0);
  Click(panel,"DexKey-");Click(panel,"DexKey1");
  Check(query.Text==new string('A',17)+"-","Keyboard length cap or hyphen");
  query.Select(0,17);Click(panel,"DexKey2");
  Check(query.Text=="2-","Replace selected text");
  query.Text="SAUR";
  if(Cards(panel).Contains(1))failures.Add("Name search should match prefixes");
  query.Text=english?"pika":"皮卡丘";
  Check(Cards(panel).SequenceEqual(new[]{25}),"Localized species");
  var sort=(ComboBox)Find(panel,"PokemonSort");
  var filter=(ComboBox)Find(panel,"PokemonFilter");
  sort.SelectedIndex=0;
  filter.SelectedIndex=2;query.Text="Tackle";
  Check(Cards(panel).First()==1,"Move search");
  Click(panel,"DexClear");
  foreach(char key in "QUICK ATTACK")Click(panel,key==' '?"DexSpace":"DexKey"+key);
  Check(query.Text=="QUICK ATTACK"&&Cards(panel).Any(),"Keyboard space and compound move names");
  filter.SelectedIndex=1;query.Text="Overgrow";
  Check(Cards(panel).First()==1,"Ability search");
  Click(panel,"PokemonNext");
  var page=Cards(panel);
  Check(page.Length>=2&&page[0]!=1,"Filtered second page");
  Press(panel,Keys.Enter);CheckDetail(panel,page[0]);
  Click(panel,"DexNext");CheckDetail(panel,page[1]);
  Back(panel);
  Check(Cards(panel).SequenceEqual(page)&&Find(panel,"DexQuery").Text=="Overgrow"&&
   ((ComboBox)Find(panel,"PokemonSort")).SelectedIndex==0&&((ComboBox)Find(panel,"PokemonFilter")).SelectedIndex==1,
   "Filtered page lost on return");
  ((ComboBox)Find(panel,"PokemonFilter")).SelectedIndex=0;
  ((ComboBox)Find(panel,"PokemonSort")).SelectedIndex=2;
  Click(panel,"DexClear");
  VerifyLayout(panel);
  Find(panel,"DexQuery").Text="#025";
  Press(panel,Keys.Enter);CheckDetail(panel,25);
  Click(panel,"DexFavorite");
  Check(Find(panel,"DexFavorite").Text=="♥","Favorite not added");
  SelectSave(panel,222);
  if(Find(panel,"DexFavorite").Text!="♡")failures.Add("Stale detail bookmark after save switch");
  SelectSave(panel,111);
  Check(Find(panel,"DexFavorite").Text=="♥","Detail bookmark not restored");
  Back(panel);
  Find(panel,"DexQuery").Text="#001";
  Click(panel,"DexBookmarks");
  if(Find(panel,"DexQuery").Text!=""){
   failures.Add("Bookmark toggle left the query active");
   Click(panel,"DexClear");
  }
  Check(Cards(panel).SequenceEqual(new[]{25}),"Unexpected favorites");
  SelectSave(panel,222);
  if(Cards(panel).Any())failures.Add("Stale favorites list after save switch");
  SelectSave(panel,111);
  Check(Cards(panel).SequenceEqual(new[]{25}),"Favorites list not restored");
  Click(panel,"PokemonCard25");
  Check(!Find(panel,"DexPrevious").Enabled&&!Find(panel,"DexNext").Enabled,"Singleton detail navigation");
  SelectSave(panel,222);
  Check(!Find(panel,"DexPrevious").Enabled&&!Find(panel,"DexNext").Enabled&&Find(panel,"DexFavorite").Text=="♡",
        "Old favorites detail order remained active");
  SelectSave(panel,111);
  Click(panel,"DexFavorite");
  Back(panel);
  Check(!Cards(panel).Any(),"Removed favorite still visible");
  SelectSave(panel,222);SelectSave(panel,111);
  Check(!Cards(panel).Any(),"Removal did not persist");
  Click(panel,"DexBookmarks");
  Check(Cards(panel).Length==4,"Could not leave favorites");
  Press(panel,Keys.Escape);
  Check(Host(panel)==null,"Escape did not close dex");
  Check(failures.Count==0,String.Join(", ",failures));
 }
 [STAThread] static void Main(string[] args){
  if(args.Length!=1||args[0]!="zh"&&args[0]!="en")throw new ArgumentException("zh or en");
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-dex-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(var panel=(Control)Activator.CreateInstance(type,new object[]{code}))
       Run(panel,Path.Combine(scratch.FullName,code+width),width,args[0]=="en");
     }catch(Exception ex){
      Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());Environment.ExitCode=1;return;
     }
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
 }
}
