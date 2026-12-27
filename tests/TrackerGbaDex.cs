using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Run from the repository root as TrackerGbaDex.exe zh and TrackerGbaDex.exe en.
// No emulator, external script, writable user profile or save is needed.
static class TrackerGbaDex {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static bool english;
 static object Field(object obj,string key){return obj.GetType().GetField(key,Instance).GetValue(obj);}
 static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
 static Control Find(Control host,string name){
  var matches=host.Controls.Find(name,true);
  Require(matches.Length==1,name+" count "+matches.Length);
  return matches[0];
 }
 static void Click(Control link){
  Require(link.Enabled&&link.Visible,"Inactive "+link.Text);
  typeof(Control).GetMethod("OnClick",Instance).Invoke(link,new object[]{EventArgs.Empty});
 }
 static void Back(Control host){
  Click(host.Controls.OfType<Button>().Single(b=>b.Text==(english?"Back":"返回")));
 }
 static Panel Body(Control host){return host.Controls.OfType<Panel>().Single(c=>c.AutoScroll);}
 static void Detail(Control host,int dex){
  string actual=Find(host,"DexTitle").Text;
  Require(actual.StartsWith("#"+dex.ToString("000")+" "),dex+" title "+actual);
  Find(host,"DexPortrait");
  Find(host,"DexDefenses");
 }
 static void Paint(Control panel){
  using(var bitmap=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(bitmap,panel.ClientRectangle);
 }
 static void Branch(Control host,string[] names,int parent,int child,bool forward){
  var body=Body(host);
  int dex=forward?child:parent;
  string prefix=forward?(english?"To   ":"进化为   "):(english?"From   ":"进化前   ");
  var link=body.Controls.OfType<Button>().SingleOrDefault(b=>b.Text.StartsWith(prefix+names[dex-1]+" "));
  Require(link!=null,"Missing "+prefix+dex);
  body.ScrollControlIntoView(link);
  Require(body.ClientRectangle.Contains(link.Bounds),"Offscreen "+link.Text);
  var condition=body.Controls.OfType<Label>().Where(c=>c.Top>=link.Bottom).OrderBy(c=>c.Top).First();
  Require(condition.Top-link.Bottom<5&&condition.Text.Trim().Length>0,"Missing rule "+link.Text);
  Click(link);
  Detail(host,dex);
 }
 static Control Icon(Control host,int dex){
  var icon=Find(host,"EvolutionIcon"+dex);
  Body(host).ScrollControlIntoView(icon);
  Require(Body(host).ClientRectangle.Contains(icon.Bounds),"Clipped evolution icon "+dex+" "+icon.Bounds);
  return icon;
 }
 static void CheckIcons(Control panel,Control host,int[] branch){
  var root=branch[0];
  var body=Body(host);
  var ids=root==1?new[]{1,2}:branch;
  var icons=ids.Select(d=>Icon(host,d)).ToArray();
  foreach(var icon in icons){
   Require(icon.Width>=32&&icon.Height>=32,"Undersized evolution icon "+icon.Name);
   foreach(var other in body.Controls.Cast<Control>())
    if(other!=icon&&other.Visible)Require(!icon.Bounds.IntersectsWith(other.Bounds),"Overlap "+icon.Name+"/"+other.Name+" "+other.Text);
  }
  Paint(panel);
  foreach(int child in ids.Skip(1)){
   Click(Icon(host,child));
   Detail(host,child);
   Click(Icon(host,root));
   Detail(host,root);
   Back(host);
   Detail(host,child);
   if(root==1){
    Icon(host,3);
    string prefix=english?"From   ":"进化前   ";
    Click(Find(host,"ShowPreEvolutions"));
    Require(host.Controls.Find("EvolutionIcon1",true).Length==0,"Pre-evolution still visible");
    Require(!body.Controls.OfType<Button>().Any(b=>b.Text.StartsWith(prefix)),"Pre-evolution link still visible");
    Icon(host,2);
    Icon(host,3);
    Click(Find(host,"ShowPreEvolutions"));
    Icon(host,1);
    Require(body.Controls.OfType<Button>().Any(b=>b.Text.StartsWith(prefix)),"Pre-evolution link missing");
   }
   Back(host);
   Detail(host,root);
  }
 }
 static void Check(Control panel,int width){
  panel.Size=new Size(width,234);
  panel.GetType().GetMethod("OpenDex",Instance).Invoke(panel,new object[]{"P",0});
  var host=(Control)Field(panel,"dexPanel");
  var names=(string[])Field(panel,"species");
  var filter=(ComboBox)Find(host,"PokemonFilter");
  var grid=Find(host,"PokemonGrid");
  var query=Find(host,"DexQuery");
  query.Text="#001";
  Require(grid.Controls.Count==1&&(int)grid.Controls[0].Tag==1,"Species number filter");
  filter.SelectedIndex=1;
  query.Text=((string[])Field(panel,"abilities"))[64];
  Require((int)grid.Controls[0].Tag==1,"Ability filter");
  filter.SelectedIndex=2;
  query.Text=((string[])Field(panel,"moves"))[33];
  Require((int)grid.Controls[0].Tag==1,"Move filter");
  filter.SelectedIndex=0;
  query.Text="#00";
  var sort=(ComboBox)Find(host,"PokemonSort");
  sort.SelectedIndex=2;
  var ids=grid.Controls.Cast<Control>().Select(c=>(int)c.Tag).ToArray();
  Require(ids.Length>1,"Filtered grid");
  Click(grid.Controls[0]);
  Detail(host,ids[0]);
  Click(Find(host,"DexNext"));
  Detail(host,ids[1]);
  Click(Find(host,"DexPrevious"));
  Detail(host,ids[0]);
  Back(host);
  Require(Find(host,"DexQuery").Text=="#00"&&((ComboBox)Find(host,"PokemonSort")).SelectedIndex==2,"Lost query or sort");
  Require(ids.SequenceEqual(Find(host,"PokemonGrid").Controls.Cast<Control>().Select(c=>(int)c.Tag)),"Lost grid order");
  foreach(var branch in new[]{new[]{1,2,3},new[]{133,134,135,136,196,197},new[]{265,266,268}}){
   int root=branch[0];
   string text="#"+root.ToString("000");
   Find(host,"DexQuery").Text=text;
   grid=Find(host,"PokemonGrid");
   Require(grid.Controls.Count==1,"Single result "+text);
   Click(grid.Controls[0]);
   Detail(host,root);
   Require(!Find(host,"DexPrevious").Enabled&&!Find(host,"DexNext").Enabled,"Singleton detail");
   Paint(panel);
   CheckIcons(panel,host,branch);
   for(int i=1;i<branch.Length;i++){
    int child=branch[i];
    Branch(host,names,root,child,true);
    int position=Body(host).AutoScrollPosition.Y;
    Require(position==0,"Child did not open at top");
    if(root==1){
     Branch(host,names,2,3,true);
     Require(Body(host).Controls.OfType<Label>().Any(l=>l.Text==(english?"Fully evolved":"已是最终进化")),"Final stage");
     Back(host);
     Detail(host,2);
    }
    Branch(host,names,root,child,false);
    Back(host);
    Detail(host,child);
    Back(host);
    Detail(host,root);
    Require(Body(host).AutoScrollPosition.Y<0,"Lost evolution scroll");
    if(root==1)break;
   }
   Back(host);
   Require(Find(host,"DexQuery").Text==text,"Lost chain search "+text);
  }
  Click(host.Controls.OfType<Button>().Single(c=>c.Text=="×"));
  Require(Field(panel,"dexPanel")==null,"Dex still open");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  english=args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-dex-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ"})foreach(int width in new[]{300,355}){
    try{
     using(var panel=(Control)Activator.CreateInstance(type,new object[]{code}))Check(panel,width);
    }catch(Exception ex){
     Console.Error.WriteLine(code+" "+width+" "+args[0]+" "+ex.GetBaseException());
     return 1;
    }
    Console.WriteLine(code+" "+width+" "+args[0]+" OK");
   }
  }finally{scratch.Delete(true);}
  return 0;
 }
}
