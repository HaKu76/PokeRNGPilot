// Offline NDS checks against LogViewerScreen.formatTrainerGroups, RivalOverviewScreen
// and SearchScreen.findTrainersWithMatch. Compile with Framework csc and run once
// for each locale, zh and en. All identities and records use a temporary folder.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class TrackerTrainerBranches {
 const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static object Field(object obj,string name){return obj.GetType().GetField(name,Fields).GetValue(obj);}
 static object Call(object obj,string name,params object[] args){return obj.GetType().GetMethod(name,Fields).Invoke(obj,args);}
 static void Check(bool pass,string msg){if(!pass)throw new Exception(msg);}
 static Control Host(Control panel){return (Control)Field(panel,"dexPanel");}
 static Control Find(Control panel,string name){
  var controls=Host(panel).Controls.Find(name,true);
  Check(controls.Length==1,name+" count "+controls.Length);
  var control=controls[0];
  Check(control.Left>=0&&control.Right<=control.Parent.ClientSize.Width,name+" clipped "+control.Bounds);
  return control;
 }
 static void Click(Control button){
  var parent=button.Parent as ScrollableControl;
  if(parent!=null)parent.ScrollControlIntoView(button);
  typeof(Control).GetMethod("OnClick",Fields).Invoke(button,new object[]{EventArgs.Empty});
 }
 static void Back(Control panel){((Action)Field(panel,"dexBack"))();}
 static int[] Ids(ListBox matches){
  return matches.Items.Cast<string>().Select(item=>int.Parse(item.Substring(item.LastIndexOf('#')+1).Split(' ')[0])).ToArray();
 }
 static void Update(Control panel,uint id,string hint){
  var data=new[]{"","","-","-","-","-","-","-","-","-1 -1",hint};
  Call(panel,"UpdateTeam",data,id);
 }
 static void CheckTrainer(Control panel,int trainer,int slot){
  Check(Find(panel,"TrainerName").Text.EndsWith("#"+trainer),"Wrong trainer "+trainer);
  Check(Find(panel,"Member"+slot).BackColor.ToArgb()==Color.FromArgb(63,66,78).ToArgb(),"Wrong member "+slot);
 }
 static void Lookup(Control panel,string kind,int key,int trainer,int other){
  Call(panel,"OpenDex",kind,key);
  var matches=(ListBox)Find(panel,"TrainerMatches");
  Check(Ids(matches).Contains(trainer),kind+" missing automatic branch");
  Check(!Ids(matches).Contains(other),kind+" included other branch");
  var body=(Panel)matches.Parent;
  body.ScrollControlIntoView(matches);
  int top=body.AutoScrollPosition.Y;
  // Invoke the button without scrolling the body to simulate keyboard activation.
  typeof(Control).GetMethod("OnClick",Fields).Invoke(Find(panel,"AllBranches"),new object[]{EventArgs.Empty});
  matches=(ListBox)Find(panel,"TrainerMatches");
  Check(body.AutoScrollPosition.Y==top,"Lost scroll on branch switch");
  matches.SelectedIndex=Array.IndexOf(Ids(matches),trainer);
  Check(matches.SelectedIndex>=0,"Missing selected rival");
  int row=matches.SelectedIndex;
  var enter=new KeyEventArgs(Keys.Enter);
  typeof(Control).GetMethod("OnKeyDown",Fields).Invoke(matches,new object[]{enter});
  Check(enter.SuppressKeyPress,"Unconsumed Enter");
  CheckTrainer(panel,trainer,0);
  Back(panel);
  matches=(ListBox)Find(panel,"TrainerMatches");
  Check(matches.SelectedIndex==row&&Ids(matches)[row]==trainer&&body.AutoScrollPosition.Y==top,"Lost lookup selection");
  Host(panel).Dispose();
 }
 static void CheckMultiple(Control panel,IDictionary teams){
  Call(panel,"OpenDex","M",33);
  var hits=(ListBox)Find(panel,"TrainerMatches");
  var ids=Ids(hits);
  var body=(Panel)hits.Parent;
  body.ScrollControlIntoView(hits);
  for(int row=0;row<ids.Length;row++){
   int trainer=ids[row];
   var team=(List<int[]>)teams[trainer];
   var slots=Enumerable.Range(0,team.Count).Where(slot=>Array.IndexOf(team[slot],33,5)>=0).ToArray();
   if(slots.Length<2)continue;
   hits.TopIndex=row;
   int top=hits.TopIndex;
   for(int icon=-1;icon<slots.Length;icon++){
    hits.SelectedIndex=row;
    var rect=hits.GetItemRectangle(row);
    int step=Math.Min(28,(rect.Width-108)/slots.Length);
    int x=icon<0?rect.Left+5:rect.Right-step*(slots.Length-icon)+step/2;
    var click=new MouseEventArgs(MouseButtons.Left,1,x,rect.Top+12,0);
    typeof(Control).GetMethod("OnMouseClick",Fields).Invoke(hits,new object[]{click});
    CheckTrainer(panel,trainer,slots[Math.Max(icon,0)]);
    Back(panel);
    hits=(ListBox)Find(panel,"TrainerMatches");
    Check(hits.SelectedIndex==row&&hits.TopIndex==top,"Lost multi-member result");
   }
   Host(panel).Dispose();
   return;
  }
  throw new Exception("No team with multiple matching members");
 }
 static void Run(Control panel,string code,string folder,int width){
  panel.GetType().GetField("recordRoot",Fields).SetValue(panel,folder);
  panel.Size=new Size(width,234);
  panel.CreateControl();
  Call(panel,"ReadRoutes");
  var teams=(IDictionary)Field(panel,"trainerTeams");
  var pages=(IList)Field(panel,"routes");
  int route=0;
  List<string[]> branches=null;
  foreach(var page in pages){
   route++;
   var rows=(List<string[]>)Field(page,"entries");
   if(rows.Count>0&&rows[0][0]=="D"&&rows[0][3]==""&&rows[0][11]=="1"){branches=rows;break;}
  }
  Check(branches!=null,"Missing rival route");
  int[] rivals=branches.Where(row=>row[11]=="2").Select(row=>int.Parse(row[2])).ToArray();
  int trainer=rivals[0],other=int.Parse(branches[0][2]);
  var roster=(List<int[]>)teams[trainer];
  var hint="trainer-party "+trainer+" 0"+String.Concat(roster.Select(unit=>" "+unit[1]+" "+unit[2]));
  Update(panel,123,hint+" 1 1");
  Check(Field(panel,"observedBranch")==null,"Invalid roster selected branch");
  Update(panel,123,hint);
  Check((string)Field(panel,"observedBranch")=="2","Missed branch");
  Call(panel,"OpenDex","R",route);
  Func<int[]> cards=()=>Host(panel).Controls.Find("RivalTeam",true).Select(card=>(int)card.Tag).ToArray();
  Check(cards().SequenceEqual(rivals),"Wrong automatic roster");
  Click(Find(panel,"AllBranches"));
  Check(cards().SequenceEqual(branches.Select(row=>int.Parse(row[2]))),"All branches incomplete");
  Click(Find(panel,"DetectedBranch"));
  Check(cards().SequenceEqual(rivals),"Automatic roster not restored");
  Click(Host(panel).Controls.Find("RivalTeam",true)[0]);
  CheckTrainer(panel,trainer,0);
  if(rivals.Length>1){
   Click(Find(panel,"PrevTrainer"));CheckTrainer(panel,rivals.Last(),0);
   Click(Find(panel,"NextTrainer"));CheckTrainer(panel,trainer,0);
  }
  Back(panel);
  Check(cards().SequenceEqual(rivals),"Lost branch on return");
  Update(panel,123,"");
  Update(panel,456,"");
  Check(Field(panel,"observedBranch")==null&&!Host(panel).Controls.Find("DetectedBranch",true).Any(),"Branch leaked");
  Update(panel,123,"");
  Check((string)Field(panel,"observedBranch")=="2"&&cards().SequenceEqual(rivals),"Failed to reload branch");
  Host(panel).Dispose();
  if(code=="IRBJ"||code=="IRAJ"){
   Call(panel,"OpenDex","M",0);
   Click(Find(panel,"GymRewards"));
   Find(panel,"GymLeader13");
   Check(!Host(panel).Controls.Find("GymLeader11",true).Any(),"Wrong BW gym");
   Click(Find(panel,"AllBranches"));
   Find(panel,"GymLeader11");
   Host(panel).Dispose();
  }
  var pokemon=(Dictionary<int,string[]>)Field(Field(panel,"book"),"pokemon");
  Lookup(panel,"M",roster[0][5],trainer,other);
  Lookup(panel,"A",int.Parse(pokemon[roster[0][1]][6].Split(',')[0]),trainer,other);
  CheckMultiple(panel,teams);
 }
 [STAThread] static void Main(string[] args){
  if(args.Length!=1||args[0]!="en"&&args[0]!="zh")throw new ArgumentException("zh or en");
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-rivals-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(var panel=(Control)Activator.CreateInstance(type,new object[]{code}))
       Run(panel,code,Path.Combine(scratch.FullName,code+width),width);
     }catch(Exception ex){
      Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());Environment.ExitCode=1;return;
     }
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
 }
}
