using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Replays the GBA battle and bag snapshot in a disposable panel.
static class TrackerCatch3 {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Control p;
 static Type type;
 static string prefix;
 static object Get(string name){return type.GetField(name,I).GetValue(p);}
 static object Call(string name,params object[] values){return type.GetMethod(name,I).Invoke(p,values);}
 static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
 static uint Preview{get{return ((uint[])Call("CatchPreview"))[2];}}
 static void Draw(string name){
  using(var image=new Bitmap(p.Width,p.Height)){
   p.DrawToBitmap(image,p.ClientRectangle);
   if(prefix!=null)image.Save(prefix+name+".png");
  }
 }
 static void Click(int x,int y,int hit){
  Check((int)Call("Hit",x,y)==hit,"hit "+hit);
  Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
 }
 static void Frame(int hp,int max,int status,int count,int turn=4,int safari=0,string remaining=null,int pid=123){
  string mon="1 123 100 0 "+max+" 10 10 10 10 10 "+hp+" 0 1 10 0 0 0 0 0 0 0 0 5 0 0 0 0 0 0 123 255 210 12 0 5 7 4 6 11";
  string data="battle 123 1 "+hp+" "+max+" 100 "+status+" 12 3 "+turn+" 4 0 "+safari+" 1 0 01"+new string('0',96);
  data=data.Replace("battle 123 ","battle "+pid+" ");
  Call("UpdateTeam",new[]{"","42",mon,"-","-","-","-","-",mon.Replace("1 123 ","1 "+pid+" "),safari>0?"-1 0":"0 0",
   "balls 1 999 5 "+count+" 23 4 0 0 0 12 0 1",data,remaining==null?"":"safari-balls "+remaining},null);
 }
 static void Test(int w){
  p.Size=new Size(w,234);
  p.CreateControl();
  Frame(300,300,128,30);
  Click(w-115,219,70);
  Draw("live");
  Click(w-140,60,71);
  Check(Preview==270,"-10% of maximum");
  Draw("preview");
  Frame(300,300,128,29);
  Check(Preview==270,"stock update reset preview");
  Click(w-22,60,240);
  Check(Preview==1,"1 HP");
  Draw("one");
  Click(w-62,60,73);
  Check(Preview==31,"+10% from 1 HP got "+Preview);
  Frame(300,300,128,28);
  Check(Preview==31,"stock update reset anchor");
  Click(w-140,60,71);
  Check(Preview==1,"return to 1 HP");
  Click(w-104,60,72);
  Check(Preview==300,"live");
  for(int i=0;i<12;i++)Click(w-140,60,71);
  Check(Preview==1,"minimum HP");
  for(int i=0;i<12;i++)Click(w-62,60,73);
  Check(Preview==300&&((uint[])Get("catchState"))[2]==300,"maximum HP");
  Frame(20,25,2,29);
  Check(Preview==20,"reset on HP or status change");
  Click(w-140,60,71);
  Check(Preview==17,"round from original HP");
  Click(w-62,60,73);
  Check(Preview==20,"no cumulative rounding");
  Click(w-22,60,240);Frame(20,25,2,29,5);
  Check(Preview==20,"new turn");
  Click(w-22,60,240);Frame(20,25,8,29,5);
  Check(Preview==20,"status changed");
  Frame(1,1,0,12,6,3,"30");
  Click(w-62,60,73);
  Check(Preview==1,"one HP maximum");
  Check(Get("stock")==null&&(int)Get("safariBalls")==30,"Safari counter replaced by bag");
  Draw("safari");
  foreach(string value in new[]{"29","1","0","31","-1","bad",null}){
   Frame(1,1,0,12,6,3,value);
   int expected=value=="29"?29:value=="1"?1:value=="0"?0:-1;
   Check((int)Get("safariBalls")==expected,"Safari remaining "+value);
  }
  Frame(20,25,0,12,7,3,"14");
  Click(w-140,60,71);
  Frame(20,25,0,12,7,4,"14");
  Check(Preview==20,"Safari factor changed");
  Click(w-140,60,71);
  Frame(20,25,0,12,7,0,"14");
  Check(Preview==20,"Safari estimate leaked");
  Click(w-140,60,71);
  Frame(20,25,0,12,7,0,null,124);
  Check(Preview==20,"different foe with identical HP");
  Check((int)Get("safariBalls")==-1&&Get("stock")!=null,"Safari state leaked into ordinary battle");
  Click(w-18,42,74);
  Check(Get("page").ToString()=="Home","back");
  Click(w-115,219,70);
  Frame(20,25,0,12,8,3,"12");
  Call("UpdateTeam",new[]{"","42","-","-","-","-","-","-","-","-1 0","battle -"},null);
  Check(Get("page").ToString()=="Home"&&Get("catchState")==null&&(int)Get("safariBalls")==-1,"battle ended");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath(Path.Combine(args.Length>1?args[1]:"build/Nds","PokeRNGPilot.exe")));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var status=type.GetMethod("CatchStatus",S);
  Check((string)status.Invoke(null,new object[]{128u})==(args[0]=="en"?"TOX":"剧毒"),"toxic");
  Check((string)status.Invoke(null,new object[]{8u})==(args[0]=="en"?"PSN":"中毒"),"poison");
  var temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-catch3-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,temp.FullName);
   foreach(string code in new[]{"BPEJ","AXVJ","AXPJ","BPRJ","BPGJ"})
   foreach(int width in new[]{300,328,355}){
    using(p=(Control)Activator.CreateInstance(type,new object[]{code})){
     type.GetField("recordRoot",I).SetValue(p,Path.Combine(temp.FullName,code+width));
     prefix=args.Length>2&&code=="BPEJ"?Path.Combine(args[2],"catch"+args[0]+width):null;
     try{Test(width);}
     catch(Exception ex){Console.Error.WriteLine(code+" "+width+" "+ex.GetBaseException());return 1;}
    }
   }
  }finally{temp.Delete(true);}
  return 0;
 }
}
