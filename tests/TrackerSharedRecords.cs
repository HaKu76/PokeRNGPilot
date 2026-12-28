using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Two independently opened panels use the same scratch trainer, like the
// capture tool and the calculator. No emulator, save file, or real log.
static class TrackerSharedRecords {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type type;
 static string code,root;
 static object Get(Control p,string key){return type.GetField(key,I).GetValue(p);}
 static object Call(Control p,string key,params object[] args){return type.GetMethod(key,I).Invoke(p,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(code+" "+message);}
 static Control Panel(){
  var p=(Control)Activator.CreateInstance(type,new object[]{code});
  type.GetField("recordRoot",I).SetValue(p,root);
  Call(p,"SwitchLog","0000007B");
  return p;
 }
 static long[] Member(int pid,int level){
  bool slot=new[]{"AXV","AXP","BPE","BPR","BPG","GC6","GXX"}.Contains(code.Substring(0,3));
  return new long[]{1,pid,level,0,20,10,10,10,10,10,20,slot?0:65,33,20,0,0,0,0,0,0};
 }
 static long[][] Entries(Control p){
  return ((IDictionary)Get(p,"records")).Values.Cast<long[]>().ToArray();
 }
 static void Browser(Control p,int level=32){
  string ability=((string[])Get(p,"abilities"))[64];
  using(var browser=(Form)Call(p,"RecordBrowser")){
   var search=browser.Controls.Find("RecordSearch",true).Single();
   var list=(ListView)browser.Controls.Find("RecordRows",true).Single();
   var load=browser.Controls.Find("ImportLog",true).Single();
   var save=browser.Controls.Find("ExportLog",true).Single();
   foreach(int width in new[]{708,920}){
    browser.ClientSize=new System.Drawing.Size(width,405);browser.PerformLayout();
    Check(search.Right<=browser.Controls.OfType<FlowLayoutPanel>().Single().Left&&
     list.Right<=width&&list.Bottom<=save.Top&&load.Right<save.Left&&save.Right<=width,"overlapping record controls");
   }
   search.Text=ability;
   Check(list.Items.Count==3&&list.Items.Cast<ListViewItem>().All(x=>x.SubItems[4].Text==ability),"search ability");
   search.Text="00000065";
   Check(list.Items.Count==1&&list.Items[0].SubItems[1].Text==level.ToString(),"latest level");
   search.Text="00000066";
   Check(list.Items.Count==1&&list.Items[0].SubItems[1].Text=="11","second encounter");
  }
 }
 static void Run(){
  string file=Path.Combine(root,"0000007B.tsv");
  string export=Path.Combine(root,"out.tsv");
  using(var a=Panel())using(var b=Panel()){
   Call(a,"Observe",Member(101,10),true);
   Call(a,"ToggleBookmark",1);
   Call(a,"ChangeMark",1,0);
   Call(b,"Observe",Member(102,11),true);
   Call(b,"ToggleBookmark",2);
   Call(b,"ChangeMark",1,2);
   using(var check=Panel()){
    Check(Entries(check).Length==2,"one window overwrote the other encounter");
    Check(((HashSet<int>)Get(check,"bookmarks")).SetEquals(new[]{1,2}),"favorite lost");
    var flags=((Dictionary<int,char[]>)Get(check,"marks"))[1];
    Check(flags[0]=='+'&&flags[2]=='+',"different marks on one species");
   }
   Call(a,"ToggleBookmark",1);
   Call(a,"ChangeMark",1,0);
   Call(b,"ChangeMark",1,4);
   Call(a,"ExportRecords",export);
   var rows=File.ReadAllLines(export);
   Check(rows.Contains("M\t1\t-.+.+.")&&rows.Contains("B\t2")&&!rows.Contains("B\t1"),"stale marks or resurrected favorite");
   Check(rows.Count(r=>r.StartsWith("1\t"))==2,"incomplete export");
   Call(b,"Observe",Member(103,12),true);
   Call(a,"ReadRecords",export,true);
   Check(File.ReadAllLines(file).Count(r=>r.StartsWith("1\t"))==3,"import truncated a parallel observation");
   Call(a,"Observe",Member(101,32),true);
   Call(a,"ReadRecords",export,true);
   Check(Entries(a).Single(m=>m[1]==101)[2]==32,"duplicate import rolled back the level");
   Browser(a);
   // The first writer sees its own newest row before it learns about the
   // other window's intervening row. Disk order must win on compaction.
   Call(b,"Observe",Member(101,33),true);
   Call(a,"Observe",Member(101,34),true);
   Call(a,"ChangeMark",1,1);
   Check(Entries(a).Single(m=>m[1]==101)[2]==34,"out-of-order history on save");
   Call(a,"ExportRecords",export);
   Call(b,"ToggleBookmark",4);
   using(var browser=(Form)Call(a,"RecordBrowser"))
    Check(((HashSet<int>)Get(a,"bookmarks")).Contains(4),"opening the log left stale favorites");
   Call(b,"ToggleBookmark",4);
   // Clearing the last mark removes the row. A stale writer must respect that
   // removal, even when changing a different species.
   Call(b,"ChangeMark",2,0);
   Call(a,"ExportRecords",export);
   for(int step=0;step<3;step++)Call(b,"ChangeMark",2,0);
   Call(a,"ChangeMark",1,3);
   Check(!File.ReadAllLines(file).Any(row=>row.StartsWith("M\t2\t")),"cleared mark returned");
   var before=File.ReadAllBytes(file);
   using(File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
    Call(a,"ToggleBookmark",3);
    Check(!String.IsNullOrEmpty((string)Get(a,"logError")),"no lock warning");
   }
   Check(before.SequenceEqual(File.ReadAllBytes(file)),"overwrote locked record");
   Call(a,"WriteMarks");
   using(var check=Panel()){
    Check(((HashSet<int>)Get(check,"bookmarks")).SetEquals(new[]{2,3}),"pending change lost after file unlocked");
    Check(Entries(check).Length==3&&Entries(check).Single(m=>m[1]==101)[2]==34,"reopen");
    Browser(check,34);
    var legacy=Member(106,7);legacy[4]=legacy[10]=legacy[11]=0;
    string older=Path.Combine(root,"legacy.tsv");
    File.WriteAllText(older,"1\t"+String.Join(" ",legacy));
    Call(check,"ReadRecords",older,true);
    using(var browser=(Form)Call(check,"RecordBrowser")){
     browser.Controls.Find("RecordSearch",true).Single().Text="0000006A";
     var list=(ListView)browser.Controls.Find("RecordRows",true).Single();
     Check(list.Items.Count==1&&list.Items[0].SubItems[4].Text=="—","legacy ability guessed");
    }
   }
   before=File.ReadAllBytes(file);
   Call(a,"UpdateTeam",new[]{"","","-","-","-","-","-","-","-","-1 -1"},null);
   Call(a,"UpdateTeam",new[]{"","",String.Join(" ",Member(107,12)),"-","-","-","-","-","-","-1 -1"},null);
   Check(Get(a,"recordFile")==null&&before.SequenceEqual(File.ReadAllBytes(file)),"unidentified team polluted prior trainer");
  }
  File.WriteAllText(file,"B\t1");
  using(var writer=Panel())Call(writer,"Observe",Member(108,15),true);
  using(var check=Panel()){
   Check(((HashSet<int>)Get(check,"bookmarks")).Contains(1)&&Entries(check).Single()[1]==108,
    "append joined the last row of a TSV without a final newline");
  }
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(args.Length>1?args[1]:"build/Nds","PokeRNGPilot.exe")));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-two-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,temp.FullName);
   foreach(var game in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ",
      "IRBJ","IRAJ","IREJ","IRDJ","GC6J","GXXJ","EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    code=game;root=Path.Combine(temp.FullName,game);Run();
   }
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(code+" "+ex.GetBaseException());return 1;}
  finally{temp.Delete(true);}
 }
}
