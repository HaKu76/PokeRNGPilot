using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Forms;

// Ironmon LogTabTrainers / LogTabTrainerDetails. Run with zh and en separately.
static class TrackerGbaTrainers {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static bool english;
 static object Field(object obj,string key){return obj.GetType().GetField(key,Instance).GetValue(obj);}
 static void Set(object obj,string key,object value){obj.GetType().GetField(key,Instance).SetValue(obj,value);}
 static object Call(object obj,string key,params object[] args){return obj.GetType().GetMethod(key,Instance).Invoke(obj,args);}
 static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
 static Control Find(Control host,string name){
  var found=host.Controls.Find(name,true);
  Require(found.Length==1,name+" count "+found.Length);
  return found[0];
 }
 static void Click(Control link){
  var parent=link.Parent as ScrollableControl;
  if(parent!=null&&parent.AutoScroll)parent.ScrollControlIntoView(link);
  Require(link.Enabled&&link.Visible&&link.Parent.ClientRectangle.Contains(link.Bounds),"Inactive or clipped "+link.Name+" "+link.Bounds);
  typeof(Control).GetMethod("OnClick",Instance).Invoke(link,new object[]{EventArgs.Empty});
 }
 static void Back(Control host){
  Click(host.Controls.OfType<Button>().Single(b=>b.Text==(english?"Back":"返回")));
 }
 static void Paint(Control panel){using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);}
 static Control Open(Control panel,string page,int id){
  Call(panel,"OpenDex",page,id);
  return (Control)Field(panel,"dexPanel");
 }
 static void Group(Control host,int group){((ComboBox)Find(host,"TrainerGroup")).SelectedIndex=group;}
 static void Search(Control host,int filter,string text){
  ((ComboBox)Find(host,"TrainerFilter")).SelectedIndex=filter;
  Find(host,"TrainerQuery").Text=text;
 }
 static int[] Cards(Control host){return Find(host,"TrainerGrid").Controls.Cast<Control>().Select(c=>(int)c.Tag).ToArray();}
 static void CheckMoveMatches(Control host,List<int[]> team,string[] moves,string term){
  int matches=0;
  for(int i=0;i<team.Count;i++){
   bool hit=team[i].Skip(5).Any(m=>m>0&&moves[m].IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0);
   Require((((Button)Find(host,"Member"+i)).FlatAppearance.BorderSize==1)==hit,"Search marker "+i);
   if(hit)matches++;
  }
  Require(matches>1,"Need multiple matches");
  foreach(var action in Find(host,"TeamSpecies").Parent.Controls.OfType<Button>().Where(b=>b.Name.StartsWith("TeamMove"))){
   bool hit=moves[(int)action.Tag].IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
   Require((action.ForeColor.ToArgb()==Color.FromArgb(255,217,96).ToArgb())==hit,"Move highlight "+action.Text);
  }
 }
 static void Check(Control panel,int width){
  panel.Size=new Size(width,234);
  Set(panel,"hideUnbeaten",false);
  var host=Open(panel,"R",0);
  Click(Find(host,"TrainerLookup"));
  var teams=(Dictionary<int,List<int[]>>)Field(panel,"trainerTeams");
  var groups=(Dictionary<int,string>)Field(panel,"trainerGroups");
  var book=Field(panel,"book");
  var pokemon=(Dictionary<int,string[]>)Field(book,"pokemon");
  var slot=(Dictionary<int,int>)Field(book,"slot");
  var names=(string[])Field(panel,"species");
  var moves=(string[])Field(panel,"moves");
  var abilities=(string[])Field(panel,"abilities");
  string[] categories={"","Rival","Gym","Elite4","Boss","Other"};
  for(int group=1;group<categories.Length;group++){
   Group(host,group);
   Require(Cards(host).Length>0&&Cards(host).All(t=>groups[t]==categories[group]),"Category "+group);
  }
  Group(host,0);
  ((ComboBox)Find(host,"TrainerSort")).SelectedIndex=3;
  var first=Cards(host);
  Click(Find(host,"TrainerNext"));
  var second=Cards(host);
  int level=101;
  foreach(int trainer in first.Concat(second)){
   int max=teams[trainer].Max(m=>m[2]);
   Require(level>=max,"Level sort");
   level=max;
  }
  Click(Find(host,"TrainerCard"+second[0]));
  Back(host);
  Require(second.SequenceEqual(Cards(host)),"Lost page");
  Click(Find(host,"TrainerPrevious"));
  Require(first.SequenceEqual(Cards(host)),"Previous page");
  int id=first.Concat(second).First(t=>teams[t].Count==6);
  var team=teams[id];
  Search(host,0,"#"+id);
  Require(Cards(host).SequenceEqual(new[]{id}),"Trainer number");
  Click(Find(host,"TrainerCard"+id));
  foreach(string field in new[]{"TrainerFormat","TrainerLevels","TrainerAverage","TrainerAI","TrainerRoute","RandomTrainer"})Find(host,field);
  Paint(panel);
  for(int i=0;i<team.Count;i++){
   Click(Find(host,"Member"+i));
   var mon=team[i];
   var selected=Find(host,"Member"+i);
   Require(selected.BackColor.ToArgb()==Color.FromArgb(63,66,78).ToArgb(),"Selection "+i);
   Require(Find(host,"TeamSpecies").Text.StartsWith(names[mon[1]-1]),"Species "+i);
   Require(Find(host,"MemberIV").Text=="IV "+mon[4],"IV "+i);
   for(int j=0;j<4&&j+5<mon.Length;j++)
    if(mon[5+j]!=0)Require((int)Find(host,"TeamMove"+j).Tag==mon[5+j],"Move "+j);
  }
  var last=team.Last();
  Click(Find(host,"TeamSpecies"));
  Require(Find(host,"DexTitle").Text.StartsWith("#"+last[1].ToString("000")+" "),"Species link");
  Back(host);
  Click(Find(host,"TeamMove0"));
  Require(Find(host,"DexTitle").Text.StartsWith("#"+last[5].ToString("000")+" "),"Move link");
  Back(host);
  Require(Find(host,"TeamSpecies").Text.StartsWith(names[last[1]-1]),"Move back");
  Back(host);
  Require(Find(host,"TrainerQuery").Text=="#"+id&&Cards(host).Single()==id,"Lost query");
  // Pick a move shared by at least two party members on a visible trainer.
  int repeated=team.SelectMany(mon=>mon.Skip(5)).Where(m=>m>0).GroupBy(m=>m).First(g=>g.Count()>1).Key;
  string term=moves[repeated];
  Search(host,2,term);
  Click(Find(host,"TrainerCard"+id));
  CheckMoveMatches(host,team,moves,term);
  int next=team.FindLastIndex(m=>Array.IndexOf(m,repeated,5)>=0);
  Click(Find(host,"Member"+next));
  CheckMoveMatches(host,team,moves,term);
  Click(Find(host,"TeamMove"+(Array.IndexOf(team[next],repeated,5)-5)));
  Back(host);
  CheckMoveMatches(host,team,moves,term);
  Back(host);
  var target=team[0];
  int ability=int.Parse(pokemon[target[1]][6].Split(',')[0]);
  var terms=new[]{"",names[target[1]-1],moves[target[5]],abilities[ability-1]};
  for(int filter=1;filter<=3;filter++){
   Search(host,filter,terms[filter]);
   Require(Cards(host).Contains(id),"No trainer matches "+filter);
   Click(Find(host,"TrainerCard"+id));
   Require(Find(host,"TeamSpecies").Text.StartsWith(names[target[1]-1]),"Wrong search member");
   Back(host);
   Require(Find(host,"TrainerQuery").Text==terms[filter]&&((ComboBox)Find(host,"TrainerFilter")).SelectedIndex==filter,"Lost search "+filter);
   Set(panel,"hideUnbeaten",true);
   Search(host,filter,"");
   Search(host,filter,terms[filter]);
   Require(Cards(host).Length==0,"Hidden data exposed "+filter);
   Set(panel,"hideUnbeaten",false);
  }
  host.Dispose();
  Set(panel,"hideUnbeaten",true);
  host=Open(panel,"T",id);
  Require(host.Controls.Find("TeamSpecies",true).Length==0,"Missing records revealed team");
  host.Dispose();
  var flags=new byte[256];
  Set(panel,"trainerBits",flags);
  string roster="trainer-party "+id+" 32 "+string.Join(" ",team.Select(m=>slot[m[1]]+" "+m[2]));
  Call(panel,"ReadFallenSlots",roster,null);
  host=Open(panel,"T",id);
  Paint(panel);
  Require(Find(host,"TeamSpecies").Text.StartsWith(names[last[1]-1]),"Fallen slot");
  for(int i=0;i<5;i++){
   var hidden=Find(host,"Member"+i);
   Require(!hidden.TabStop&&hidden.AccessibleName==hidden.Text&&((Button)hidden).Image!=null,"Hidden slot "+i);
   Click(hidden);
   Require(Find(host,"TeamSpecies").Text.StartsWith(names[last[1]-1]),"Switched to hidden slot");
  }
  host.Dispose();
  host=Open(panel,"R",0);
  Click(Find(host,"TrainerLookup"));
  Search(host,1,names[last[1]-1]);
  Require(Cards(host).SequenceEqual(new[]{id}),"Fallen species search");
  Click(Find(host,"TrainerCard"+id));
  Require(Find(host,"Member5").BackColor.ToArgb()==Color.FromArgb(63,66,78).ToArgb(),"Wrong revealed member");
  for(int i=0;i<6;i++)Require(((Button)Find(host,"Member"+i)).FlatAppearance.BorderSize==(i==5?1:0),"Hidden marker "+i);
  Back(host);
  Search(host,1,names[team.First(m=>m[1]!=last[1])[1]-1]);
  Require(Cards(host).Length==0,"Hidden species leak");
  host.Dispose();
  Call(panel,"ReadFallenSlots",roster+" 0",null);
  host=Open(panel,"T",id);
  Require(host.Controls.Find("TeamSpecies",true).Length==0,"Stale slot on malformed roster");
  host.Dispose();
  flags[id/8]|=(byte)(1<<(id%8));
  host=Open(panel,"T",id);
  for(int i=0;i<team.Count;i++)Require(Find(host,"Member"+i).TabStop,"Won trainer still hidden");
  host.Dispose();
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  english=args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-trainer-"+Guid.NewGuid()));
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
