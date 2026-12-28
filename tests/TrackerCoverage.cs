using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Exercise both CoverageCalcScreen layouts through the panel's real mouse handlers.
static class TrackerCoverage {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Control p;
 static Type type;
 static string prefix;
 static object Get(string name){return type.GetField(name,I).GetValue(p);}
 static object Call(string name,params object[] values){return type.GetMethod(name,I).Invoke(p,values);}
 static int Hit(int x,int y){return (int)Call("Hit",x,y);}
 static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static List<int>[] Groups{get{return (List<int>[])Get("coverageGroups");}}
 static List<int> Types{get{return (List<int>)Get("customTypes");}}
 static int Start{get{return (int)Get("coverageStart");}}
 static void Click(int x,int y,int id){
  Check(Hit(x,y)==id,"expected hit "+id+" at "+x+","+y+", got "+Hit(x,y));
  Call("OnMouseMove",new MouseEventArgs(MouseButtons.None,0,x,y,0));
  Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
 }
 static void Draw(string name){
  using(var image=new Bitmap(p.Width,p.Height)){
   p.DrawToBitmap(image,p.ClientRectangle);
   if(prefix!=null)image.Save(prefix+name+".png");
  }
 }
 static void Wheel(int delta){Call("OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,103,175,delta));}
 static void Test(int w,bool gba,bool nds){
  p.Size=new Size(w,234);
  p.CreateControl();
  long[] player={1,42,5,0,20,10,10,10,10,10,20,0,85,10,52,10,85,10,45,10};
  ((long[][])Get("slots"))[0]=player;
  Click(w-40,14,15);
  Click(w-70,86,23);
  Check(Types.SequenceEqual(new[]{12,9}),"attack order, status or duplicate");
  int count=Groups.Sum(items=>items.Count);
  Check(count>300&&Groups[4].Contains(292),"Fire vs Shedinja");
  bool final=(bool)Get("finalOnly");
  if(final)throw new Exception("unexpected saved filter");
  if(gba){
   Draw("overview");
   Click(23,106,112);
   Check(Types.SequenceEqual(new[]{9}),"remove without reordering");
   Click(50,68,138);
   Draw("picker");
   Check(Hit(25,154)==-1,"repeated type enabled");
   Click(w-20,42,16);
   Check(Get("coverageView").ToString()=="Summary"&&Types.Count==1,"back from picker");
   Click(w-24,105,138);
   Click(25,73,100);
   Check(Get("coverageView").ToString()=="Summary"&&Types.SequenceEqual(new[]{9,0}),"return after adding");
   for(int i=1;i<=4;i++){
    Click(50,68,138);Click(22+i%3*(w-8)/3,73+i/3*28,100+i);
   }
   Check(Types.Count==6&&Hit(50,68)==-1,"6-type overview");
   Click(w-40,68,133);
   Check(Types.Count==0&&Groups.Sum(items=>items.Count)==0&&Hit(24,160)==-1,"clear groups");
   Click(w/2,68,131);
   Check(Types.SequenceEqual(new[]{12,9}),"restore move types");
   Click(w-60,215,139);Draw("chart");
   Click(w-20,42,16);
   Check(Get("coverageView").ToString()=="Summary","back from chart");
   Click(50,215,132);
   Check(Groups.Sum(items=>items.Count)<count&&!Groups.Any(rows=>rows.Contains(1)),"final only");
   Click(50,215,132);
   Click(10+3*(w-8)/6,160,123);
   Check((bool)Get("coverageList")&&(int)Get("coverageGroup")==3,"open matching multiplier");
   int last=(Groups[3].Count-1)/12*12;
   Check(last>0,"expected multiple pages");
   Click(10,219,134);Check(Start==last,"previous wraps");
   Click(w-18,219,135);Check(Start==0,"next wraps");
   Wheel(120);Check(Start==last,"wheel wraps");
   Wheel(-120);Check(Start==0,"wheel forward");
   Click(w-20,42,16);
   Check(!(bool)Get("coverageList"),"back from matchups");
  }
  if(!(bool)Get("coverageList"))Click(12,42,130);
  Click(10+3*(w-8)/6,121,123);
  Draw("matchups");
  Wheel(-120);
  Check(Start==(nds?1:12),"wheel step");
  player[10]=18;
  Call("SyncCoverage",false);
  Check(Start==(nds?1:12),"HP changed scroll");
  if(nds){
   Click(w/2,220,136);Draw("expanded");
   Check((bool)Get("expandedRows"),"expand");
   Click(16,42,136);
  }
  Click(20,67,100);
  Check(Types.Contains(0)&&(bool)Get("manualCoverage")&&Start==0,"quick selection");
  player[12]=1;
  Call("SyncCoverage",false);
  Check(Types.Contains(12),"manual choice overwritten");
  Click(90,42,131);
  Check(Types.SequenceEqual(new[]{0,9,12}),"restore after move change");
  player[12]=85;player[14]=45;
  Call("SyncCoverage",false);
  Check(Types.SequenceEqual(new[]{12})&&Groups[0].Contains(74)&&Groups[5].Contains(130),"electric");
  player[14]=52;
  Call("SyncCoverage",false);
  Check(Types.SequenceEqual(new[]{12,9})&&!Groups[0].Contains(74),"added move");
  Click(w-20,42,16);
  if(gba)Click(w-20,42,16);
  Check(Get("page").ToString()=="Menu","menu return");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(args.Length>1?args[1]:"build/Nds","PokeRNGPilot.exe")));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-coverage-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,temp.FullName);
   foreach(string code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ",
     "IRBJ","IRAJ","IREJ","IRDJ","GC6J","GXXJ","EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"})
   foreach(int width in new[]{300,328,355}){
    using(p=(Control)Activator.CreateInstance(type,new object[]{code})){
     type.GetField("recordRoot",I).SetValue(p,Path.Combine(temp.FullName,code));
     prefix=args.Length>2&&(code=="BPEJ"||code=="IRBJ")?Path.Combine(args[2],code+args[0]+width):null;
     try{Test(width,(bool)type.GetProperty("GbaTracker",I).GetValue(p,null),(bool)type.GetProperty("NdsRows",I).GetValue(p,null));}
     catch(Exception ex){Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());return 1;}
    }
   }
  }finally{temp.Delete(true);}
  return 0;
 }
}
