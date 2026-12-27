using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Compile with .NET Framework csc. Run once per locale from the repository root.
static class TrackerEncounterNavigation {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static object Field(object obj,string key){return obj.GetType().GetField(key,Instance).GetValue(obj);}
 static object Call(object obj,string key,params object[] args){
  return obj.GetType().GetMethod(key,Instance).Invoke(obj,args);
 }
 static void Click(Control button){
  typeof(Control).GetMethod("OnClick",Instance).Invoke(button,new object[]{EventArgs.Empty});
 }
 static void Check(Control panel,bool mixed,int width){
  panel.Size=new Size(width,234);
  Call(panel,"ReadRoutes");
  if((string)Field(panel,"gameGroup")=="BPE"){
   var fish=(List<KeyValuePair<int,string[]>>)Call(panel,"EncountersFor",349);
   var location=((IList)Field(panel,"routes"))[fish[0].Key-1];
   string fishName=((string[])Field(panel,"species"))[348];
   string queryRod=fishName+" "+Call(panel,"EncounterName","Good Rod");
   var hit=(string[])Call(panel,"MatchingEncounter",location,queryRod);
   if(hit==null||hit[3]!="349"||hit[2]!="Good Rod · Feebas Tile"||
      (bool)Call(panel,"RouteMatches",location,fishName+" "+Call(panel,"EncounterName","Surfing")))
    throw new Exception("Feebas method mismatch");
  }
  string[] wanted=null;
  int max=0;
  foreach(object route in (IEnumerable)Field(panel,"routes")){
   var counts=new Dictionary<string,int>();
   foreach(string[] entry in (IEnumerable)Field(route,"entries")){
    if(entry[0]!="W" || mixed&&(entry[2]!="Horde"||entry.Length!=9))continue;
    int count;
    counts.TryGetValue(entry[2],out count);
    counts[entry[2]]=++count;
    if(count>max){max=count;wanted=entry;}
   }
  }
  if(wanted==null)throw new Exception("Missing encounter data");
  int dex=int.Parse(wanted[3]);
  Call(panel,"OpenDex","W",dex);
  var host=(Control)Field(panel,"dexPanel");
  var matches=(List<KeyValuePair<int,string[]>>)Call(panel,"EncountersFor",dex);
  int index=matches.FindIndex(pair=>pair.Value==wanted);
  var selected=host.Controls.Find("EncounterDestination",true)[index];
  var body=(Panel)selected.Parent;
  body.ScrollControlIntoView(selected);
  int position=body.AutoScrollPosition.Y;
  Click(selected);
  using(var image=new Bitmap(width,234))panel.DrawToBitmap(image,panel.ClientRectangle);
  var marked=body.Controls.Cast<Control>().Single(c=>c.Tag==wanted);
  if(!body.ClientRectangle.Contains(marked.Bounds))throw new Exception("Clipped encounter "+marked.Bounds+" area "+body.DisplayRectangle+" viewport "+body.ClientRectangle+" previous "+position);
  if(mixed&&!marked.Name.StartsWith("HordeMember"))throw new Exception("Wrong horde");
  var highlight=marked.BackColor;
  Click(marked);
  ((Action)Field(panel,"dexBack"))();
  if(body.Controls.Cast<Control>().Single(c=>c.Tag==wanted).BackColor!=highlight)throw new Exception("Lost route selection");
  ((Action)Field(panel,"dexBack"))();
  var results=host.Controls.Find("EncounterDestination",true);
  if(results.Length!=matches.Count||results[index].BackColor!=highlight||
     results.Count(c=>c.BackColor==highlight)!=1||body.AutoScrollPosition.Y!=position)
   throw new Exception("Lost encounter selection or scroll position");
  host.Dispose();
  Call(panel,"OpenDex","R",0);
  host=(Control)Field(panel,"dexPanel");
  var list=(ListBox)host.Controls.Find("DexIndex",true)[0];
  var field=list.Parent.Controls.OfType<TextBox>().Single();
  body=(Panel)list.Parent;
  string query=((string[])Field(panel,"species"))[dex-1]+" "+Call(panel,"EncounterName",wanted[2]);
  field.Text=query;
  int routeId=matches[index].Key;
  list.SelectedIndex=((List<int>)list.Tag).IndexOf(routeId);
  if(list.SelectedIndex<0)throw new Exception("Missing search result "+query);
  typeof(Control).GetMethod("OnKeyDown",Instance).Invoke(list,new object[]{new KeyEventArgs(Keys.Enter)});
  var chosen=body.Controls.Cast<Control>().Single(c=>c.Tag is string[] && ((string[])c.Tag)[0]=="W");
  if(((string[])chosen.Tag)[3]!=wanted[3]||!body.ClientRectangle.Contains(chosen.Bounds))
   throw new Exception("Search target "+query);
  ((Action)Field(panel,"dexBack"))();
  list=(ListBox)host.Controls.Find("DexIndex",true)[0];
  if(list.Parent.Controls.OfType<TextBox>().Single().Text!=query||((List<int>)list.Tag)[list.SelectedIndex]!=routeId)
   throw new Exception("Search reset "+query);
  host.Dispose();
  if(new[]{4,5}.Contains((int)Field(panel,"generation")))CheckTrainerIcons(panel);
  if(mixed || (int)Field(panel,"generation")>5)return;
  panel.GetType().GetField("currentRoute",Instance).SetValue(panel,routeId);
  int level=int.Parse(wanted[4]);
  var entries=((IEnumerable)Field(((IList)Field(panel,"routes"))[routeId-1],"entries")).Cast<string[]>();
  foreach(string method in new string[]{null,wanted[2]}){
   var possible=entries.Where(a=>a[0]=="W"&&a[3]==wanted[3]&&(method==null||method==a[2])&&
     int.Parse(a[4])<=level&&level<=int.Parse(a[5])).ToArray();
   Call(panel,"OpenWildRoute",dex,level,method);
   host=(Control)Field(panel,"dexPanel");
   using(var image=new Bitmap(width,234))panel.DrawToBitmap(image,panel.ClientRectangle);
   var focus=host.Controls.OfType<Panel>().SelectMany(b=>b.Controls.Cast<Control>()).Where(c=>c.Tag is string[]&&c.BackColor==highlight).ToArray();
   if(possible.Length==1 ? focus.Length!=1||focus[0].Tag!=wanted||!focus[0].Parent.ClientRectangle.Contains(focus[0].Bounds) : focus.Length!=0)
    throw new Exception("Wild route selection "+possible.Length+" / "+focus.Length);
   host.Dispose();
  }
 }
 static void CheckTrainerIcons(Control panel){
  var teams=(IDictionary)Field(panel,"trainerTeams");
  Call(panel,"OpenDex","M",33);
  var host=(Control)Field(panel,"dexPanel");
  var hits=(ListBox)host.Controls.Find("TrainerMatches",true).Single();
  for(int i=0;i<hits.Items.Count;i++){
   string title=hits.Items[i].ToString();
   int id=int.Parse(title.Substring(title.LastIndexOf('#')+1).Split(' ')[0]);
   var team=(List<int[]>)teams[id];
   int last=team.FindLastIndex(m=>Array.IndexOf(m,33,5)>=0);
   if(last<=team.FindIndex(m=>Array.IndexOf(m,33,5)>=0))continue;
   hits.SelectedIndex=i;
   hits.TopIndex=i;
   var rect=hits.GetItemRectangle(i);
   typeof(Control).GetMethod("OnMouseClick",Instance).Invoke(hits,new object[]{
    new MouseEventArgs(MouseButtons.Left,1,rect.Right-4,rect.Top+12,0)});
   var member=host.Controls.Find("Member"+last,true).Single();
   if(member.BackColor.ToArgb()!=Color.FromArgb(63,66,78).ToArgb())throw new Exception("Wrong trainer member");
   ((Action)Field(panel,"dexBack"))();
   hits=(ListBox)host.Controls.Find("TrainerMatches",true).Single();
   if(hits.SelectedIndex!=i)throw new Exception("Lost trainer selection");
   host.Dispose();
   return;
  }
  throw new Exception("No multi-member trainer");
 }
 [STAThread] static void Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-routes-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ",
                               "IRBJ","IRAJ","IREJ","IRDJ","GC6J","GXXJ","EK2J","EKJJ","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    foreach(int width in new[]{300,355})
     foreach(bool mixed in new[]{false,true}){
      if(mixed&&!code.StartsWith("E"))continue;
      try{
       using(var panel=(Control)Activator.CreateInstance(type,new object[]{code}))Check(panel,mixed,width);
      }catch(Exception ex){
       Console.Error.WriteLine(code+" "+width+" "+mixed+" "+ex.GetBaseException().Message);
       Environment.ExitCode=1;return;
      }
     }
    Console.WriteLine(args[0]+" "+code+" OK");
    GC.Collect();GC.WaitForPendingFinalizers();
   }
  }finally{scratch.Delete(true);}
 }
}
