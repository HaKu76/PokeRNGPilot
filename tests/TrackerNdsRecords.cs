using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class TrackerNdsRecords {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static string code,folder;
 static Type type;
 static Control panel;
 static bool en;
 static object Get(string key){return type.GetField(key,Instance).GetValue(panel);}
 static object Call(string key,params object[] args){return type.GetMethod(key,Instance).Invoke(panel,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(code+" "+message);}
 static void Click(Control c){typeof(Control).GetMethod("OnClick",Instance).Invoke(c,new object[]{EventArgs.Empty});}
 static Control Find(Control root,string name){return root.Controls.Find(name,true).Single();}
 static void Press(Keys key){Check((bool)Call("ProcessCmdKey",new Message(),key),"key "+key);}
 static void Paint(){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static void Options(){
  int original=(int)Get("badgeStyle");
  Call("ShowOptions",0);
  var area=(Panel)Find(panel,"OptionFields");
  var badges=area.Controls.OfType<ComboBox>().ElementAt(2);
  badges.SelectedIndex=(original+1)%3;
  for(int i=0;i<4;i++){
   foreach(int width in new[]{355,300,355}){
    panel.Width=width;Paint();
    Check(Find(panel,"OptionsTab"+i).ForeColor==Color.Gold,"lost tab "+i);
    foreach(Control c in area.Controls)
     Check(c.Left>=0&&c.Right<=area.ClientSize.Width,"overflow "+width+" tab "+i+" "+c.Text+" "+c.Bounds);
    Check(!area.HorizontalScroll.Visible,"horizontal scroll "+i);
   }
   Press(Keys.Control|Keys.Tab);
  }
  Check(area.Controls.OfType<ComboBox>().ElementAt(2).SelectedIndex==(original+1)%3,"draft lost");
  Press(Keys.Control|Keys.Shift|Keys.Tab);
  Check(Find(panel,"OptionsTab3").ForeColor==Color.Gold,"reverse tab");
  Press(Keys.Escape);
  Check(Get("optionsPanel")==null&&(int)Get("badgeStyle")==original,"cancel");
  Call("ShowOptions",0);
  Find(panel,"OptionFields").Controls.OfType<ComboBox>().ElementAt(2).SelectedIndex=(original+1)%3;
  Click(Find(panel,"SaveOptions"));
  var settings=(string)type.GetProperty("SettingsFile",Instance).GetValue(panel,null);
  Check(settings.StartsWith(folder)&&File.Exists(settings)&&Get("optionsPanel")==null,"settings save");
  type.GetField("badgeStyle",Instance).SetValue(panel,original);
  Call("LoadOptions",(object)File.ReadAllLines(settings));
  Check((int)Get("badgeStyle")==(original+1)%3,"settings reload");
 }
 static int FieldIndex(Array fields,int id){
  var key=fields.GetValue(0).GetType().GetField("id",Instance);
  return Enumerable.Range(0,fields.Length).Single(i=>(int)key.GetValue(fields.GetValue(i))==id);
 }
 static void Limits4(Array fields){
  bool hg=code=="IPKJ"||code=="IPGJ";
  // Pin the main wire positions separately from the version-specific extra IDs.
  var limits=new Dictionary<int,int>{{0,99999999},{1,999999999},{2,999999999},
   {5,999999},{7,999999},{17,999999}};
  limits.Add(24+FieldIndex(fields,hg?24:57),999999999);
  limits.Add(24+FieldIndex(fields,hg?42:41),999999);
  limits.Add(24+FieldIndex(fields,hg?74:73),9999);
  limits.Add(24+FieldIndex(fields,hg?95:94),65535);
  var wire=new long[24+fields.Length];
  foreach(var pair in limits)wire[pair.Key]=pair.Value;
  Action read=()=>Call("ReadCounters","stats "+String.Join(" ",wire));
  foreach(var pair in limits){
   read();
   Check(((long[])Get("gameCounters")).SequenceEqual(wire)&&
    ((long[])Get("details5")).SequenceEqual(wire.Skip(24)),"rejected limit "+pair.Key);
   wire[pair.Key]++;
   read();
   var main=(long[])Get("gameCounters");
   Check(Get("details5")==null&&(pair.Key<24?main==null:main!=null&&main.SequenceEqual(wire.Take(24))),
    "bad group retained or valid group lost "+pair.Key);
   wire[pair.Key]--;
  }
 }
 static void LinkCounters4(Array fields,ListBox list,int baseline){
  if(code=="IPKJ"||code=="IPGJ")return;
  bool dp=baseline==18;
  int legacy=dp?26:58;
  int[] appended=dp?new[]{19,24}:new[]{20,25,23,28};
  string[] labels=dp?(en?new[]{"Local trades","Wi-Fi trades"}:new[]{"本地交换","网络交换"}):
   (en?new[]{"Local battles","Wi-Fi battles"}:new[]{"本地对战","网络对战"});
  var wire=new long[baseline+fields.Length];
  Check(wire.Length==legacy+appended.Length,"link count");
  for(int i=0;i<appended.Length;i++){
   Check(baseline+FieldIndex(fields,appended[i])==legacy+i,"link record id "+appended[i]);
   wire[legacy+i]=999999999-i;
  }
  Action load=()=>Call("ReadCounters","stats "+String.Join(" ",wire));
  load();
  var tip=(ToolTip)Get("tip");
  for(int i=0;i<appended.Length;i++){
   int key=legacy+i-baseline;
   string label=i<2?labels[i]:i==2?"Local Link Battle Draws / Forfeits":"Wi-Fi Battle Draws / Forfeits";
   list.TopIndex=key;
   Paint();
   Check(list.GetItemRectangle(key).Bottom<=list.ClientSize.Height,"last link record clipped");
   Call("RecordHint",key);
   Check(tip.GetToolTip(list)==label+"   "+wire[legacy+i].ToString("N0"),"link tooltip "+label);
   wire[legacy+i]=1000000000;
   load();
   Check(list.Items.Count==legacy-baseline&&((long[])Get("gameCounters")).Length==legacy&&
    String.IsNullOrEmpty(tip.GetToolTip(list)),"stale link record "+appended[i]);
   wire[legacy+i]=999999999-i;
   load();
  }
  Call("ReadCounters","stats "+String.Join(" ",wire.Take(legacy)));
  Check(((long[])Get("gameCounters")).Length==legacy&&list.Items.Count==legacy-baseline,"legacy length");
  load();
  Check(list.Items.Count==fields.Length,"link recovery");
  list.TopIndex=0;
 }
 static void Completion5(Array fields,ListBox list){
  int index=FieldIndex(fields,2);
  Check(list.Items.Contains(index),"missing clear time");
  var wire=new int[24+fields.Length];
  Call("RecordHint",index);
  foreach(int raw in new[]{123456,0,999999,126000,123460,995959,123456}){
   wire[24+index]=raw;
   Call("ReadCounts5","counts5 "+String.Join(" ",wire));
   string expected=raw==123456?"12:34:56":raw==995959?"99:59:59":"—";
   Check((string)Call("RecordValue",index)==expected&&
    ((ToolTip)Get("tip")).GetToolTip(list).EndsWith("   "+expected),"clear time "+raw);
  }
 }
 static void Counters(){
  int gen=(int)Get("generation");
  var fields=(Array)type.GetProperty("StatFields",Instance).GetValue(panel,null);
  int baseline=code=="ADAJ"||code=="APAJ"?18:24;
  string read=gen==4?"ReadCounters":"ReadCounts5";
  if(gen==4&&baseline==24)Limits4(fields);
  Call(read,(gen==4?"stats ":"counts5 ")+String.Join(" ",new int[baseline+fields.Length]));
  Check(Get("details5")!=null,"no counter data");
  Call("ShowCounters");
  if(gen==4)Click(Find(panel,"counter2"));
  var more=Find(panel,"moreStats"+gen);
  var list=(ListBox)Get("recordList5");
  for(int i=0;i<4&&!list.Visible;i++)Click(more);
  Check(list.Visible&&list.Items.Count>5,"counter list "+list.Items.Count);
  if(gen==5)Completion5(fields,list);
  else LinkCounters4(fields,list,baseline);
  foreach(int width in new[]{355,300}){
   panel.Width=width;Paint();Check(list.Bottom<=more.Top&&list.Right<=width,"counter layout "+list.Bounds+" "+more.Bounds+" width "+width);
  }
  var name=fields.GetValue(0).GetType().GetField("name",Instance);
  string target=(string)name.GetValue(fields.GetValue((int)list.Items[5]));
  foreach(char c in target.ToLowerInvariant())
   typeof(Control).GetMethod("OnKeyPress",Instance).Invoke(list,new object[]{new KeyPressEventArgs(c)});
  Check(list.SelectedIndex>=0&&(string)name.GetValue(fields.GetValue((int)list.SelectedItem))==target,"counter prefix "+target);
  var tip=(ToolTip)Get("tip");
  Call("RecordHint",0);
  string previous=tip.GetToolTip(list);
  ((long[])Get("details5"))[0]++;
  Call("RefreshRecordList5");
  Check(previous.Length>0&&previous!=tip.GetToolTip(list),"stale counter");
  Call(read,(object)null);
  Check(String.IsNullOrEmpty(tip.GetToolTip(list)),"stale hover");
  Press(Keys.Escape);Check(Get("counterPanel")==null,"close counters");
 }
 static void Chart(){
  Call("ShowEncounterStats");
  var bars=Find(panel,"EncounterBars");
  var title=Find(panel,"EncounterTitle");
  string start=title.Text;
  foreach(int width in new[]{300,355})
   foreach(int height in new[]{180,310,234}){
    panel.Size=new Size(width,height);Paint();
    foreach(Control c in bars.Controls)Check(bars.ClientRectangle.Contains(c.Bounds),"bar bounds");
   }
  Press(Keys.PageDown);Check(title.Text!=start,"next chart page");
  Press(Keys.PageUp);Check(title.Text==start,"previous chart page");
  for(int i=0;i<5;i++){
   string group=title.Text;
   Check(bars.Controls.Count>0&&bars.Controls[0].AccessibleName.Contains("%"),"stat rows "+i);
   Click(bars.Controls[0]);
   if(i==1||i==4){
    Check(title.Text!=group,"missing breakdown "+i);
    Click(bars.Controls[0]);
   }
   Check(Get("dexPanel")!=null,"missing reference "+i);
   Press(Keys.Escape);
   Check(Get("dexPanel")==null&&Get("optionsPanel")!=null,"chart was closed "+i);
   if(i==1||i==4)Press(Keys.Escape);
   Check(title.Text==group,"chart return "+i);
   Press(Keys.Right);
  }
  Check(title.Text==start,"group cycle");
  Press(Keys.Left);Check(title.Text!=start,"reverse group");
  Click(Find(panel,"EncounterSide"));Check(bars.Controls.Count==1,"party filter");
  Press(Keys.Escape);
  Check(Get("optionsPanel")==null&&Get("optionsCommand")==null,"chart handlers");
 }
 static void Records(){
  string home=code+"-one",second=code+"-two";
  Call("SwitchLog",home);
  for(int i=1;i<=14;i++)
   Call("Observe",new long[]{i,0xABC000+i,12,0,20,10,10,10,10,10,20,65,33,1,45,40,0,0,0,0},i!=14);
  if(code!="ADAJ"&&code!="APAJ"){
   foreach(int form in new[]{1,2,1}){
    long[] rotom=new long[41];
    rotom[0]=479;rotom[1]=123;rotom[2]=40;rotom[11]=26;rotom[40]=form;
    for(int i=4;i<=10;i++)rotom[i]=50;
    Call("Observe",rotom,true);
   }
  }
  var favorites=(HashSet<int>)Get("bookmarks");favorites.Add(1);
  var marks=(Dictionary<int,char[]>)Get("marks");marks[1]=new[]{'+','−','=','\0','\0','\0'};
  Call("WriteMarks");
  string path=Path.Combine(folder,code+"-export.tsv");
  Call("ExportRecords",path);
  Check(File.ReadAllText(path).Contains("M\t1\t+-=..."),"export");
  var count=((IDictionary)Get("records")).Count;
  int entries=((IList)Get("orderedLog")).Count;
  using(var browser=(Form)Call("RecordBrowser")){
   var search=Find(browser,"RecordSearch");
   var list=(ListView)Find(browser,"RecordRows");
   Check(list.Items.Count==count&&Find(browser,"ImportLog").Enabled,"browser");
   search.Text="00abc001";Check(list.Items.Count==1,"PID search");search.Text="";
   Click(Find(browser,"BrowseSpecies"));
   Check(Find(browser,"TrackedSpecies")!=null,"tracked species");
   Call("SwitchLog",second);
   Check(browser.IsDisposed&&Get("refreshSpecies")==null&&Get("logChanging")==null,"trainer changed");
  }
  Check(((IDictionary)Get("records")).Count==0&&marks.Count==0&&favorites.Count==0,"trainer isolation");
  for(int i=0;i<2;i++)Call("ReadRecords",path,true);
  Check(((IDictionary)Get("records")).Count==count&&((IList)Get("orderedLog")).Count==entries,"duplicate import");
  Check(favorites.Contains(1)&&marks[1][1]=='−',"mark import");
  Call("SwitchLog",home);
  Call("SwitchLog",second);
  Check(((IDictionary)Get("records")).Count==count&&favorites.Contains(1)&&marks[1][0]=='+',"reopen");
  if(count>14){
   var rotom=((IDictionary)Get("records")).Values.Cast<long[]>().Single(row=>row[0]==479);
   Check((int)Call("RecordForm",rotom)==1,"last observed form");
   using(var view=(Control)Call("EncounterPage",479,rotom)){
    Check(Find(view,"SpeciesVisits").Text=="PID  0000007B","individual identity");
    string suffix=(string)Call("RecordSuffix",479,1);
    Check(suffix.Length>0&&Find(view,"SpeciesTitle").Text.Contains(suffix),"individual form");
   }
  }
  Chart();
  Call("SwitchLog",(object)null);
  using(var browser=(Form)Call("RecordBrowser"))Check(!Find(browser,"ImportLog").Enabled,"missing trainer");
 }
 [STAThread] static int Main(string[] args){
  en=args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,en);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-records-"+Guid.NewGuid()));
  try{
   folder=scratch.FullName;
   app.GetType("Pilot").GetField("root",Static).SetValue(null,folder);
   foreach(string game in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRBJ","IRAJ","IREJ","IRDJ"}){
    code=game;
    using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
     panel.Size=new Size(355,234);
     type.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(folder,code));
     Options();Counters();Records();
    }
   }
   Console.WriteLine("NDS options, stats and logs OK "+args[0]);
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
  return 0;
 }
}
