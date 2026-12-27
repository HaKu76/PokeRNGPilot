using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// NDS MainScreen.initMoveListeners, setUpMoveEffectiveness and checkForVariableMoves.
// Check the same attack in list, hover, expanded rows and linked dex, once per locale.
static class TrackerNdsMoves {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Control panel;
 static Type type;
 static object Read(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Property(string name){return type.GetProperty(name,Instance).GetValue(panel,null);}
 static object Call(string name,params object[] values){return type.GetMethod(name,Instance).Invoke(panel,values);}
 static void Assert(bool ok,string label){if(!ok)throw new Exception(label);}
 static void Draw(){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static string Field(object line,string field){
  return (string)line.GetType().GetField(field,Instance).GetValue(line);
 }
 static System.Collections.IList Rows(int move,int slot){
  return (System.Collections.IList)Call("MoveTargets",move,slot);
 }
 static void CheckRow(object row,string position,string power,string effect,string notice){
  Assert(Field(row,"position")==position,"position");
  Assert(Field(row,"power")==power&&Field(row,"effect")==effect&&Field(row,"notice")==notice,
   "row "+position+" got "+Field(row,"power")+" "+Field(row,"effect")+" "+Field(row,"notice"));
  if(power!=null)Assert(Field(row,"accuracy")=="100","accuracy");
  else Assert(Field(row,"accuracy")==null,"stale accuracy");
 }
 static void DexReturn(int pick,int detail){
  var dex=(Control)Read("dexPanel");
  Assert(dex!=null,"dex open");
  ((Action)Read("dexBack"))();
  Assert(dex.IsDisposed&&(int)Read("pick")==pick&&(int)Read("detail")==detail,"dex return");
  Draw();
 }
 static void Mouse(int x,int y,MouseButtons button,int wheel=0){
  if(y>=33&&(bool)Property("BadgeView")){
   var rect=(Rectangle)Call("BadgeBody",(object)null);
   x=rect.Left+(x*rect.Width+panel.Width-1)/panel.Width;
   y=rect.Top+((y-33)*rect.Height+180)/181;
  }
  Call(wheel==0?"OnMouseDown":"OnMouseWheel",new MouseEventArgs(button,1,x,y,wheel));
 }
 static int Tab(int slot){return ((int)Call("TabEdge",slot)+(int)Call("TabEdge",slot+1))/2;}
 static void Pick(int slot){Mouse(Tab(slot),12,MouseButtons.Left);}
 static void Pad(int mask){Call("HandlePad",0);Call("HandlePad",mask);Call("HandlePad",mask);Call("HandlePad",0);}
 static bool en;
 static string Mon(int species,int pid,int hp){
  return species+" "+pid+" 23 0 100 50 50 50 50 50 "+hp+" 0 362 6 237 9 311 7 87 8";
 }
 static void Update(string[] data){Call("UpdateTeam",data,null);}
 static void Hover(int x,int y){
  Call("OnMouseMove",new MouseEventArgs(MouseButtons.None,0,x,y,0));
 }
 static void Grid(int id,string pp,string power){
  Assert((int)Read("gridMove")==id&&(string)Read("gridPP")==pp&&(string)Read("gridPower")==power,
    "hover "+Read("gridMove")+" PP "+Read("gridPP")+" power "+Read("gridPower"));
  Assert(!String.IsNullOrEmpty((string)Read("gridDescription")),"missing description");
  var size=(Size)Call("MoveGridLayout",(object)null);
  Assert(size.Width<=panel.Width&&size.Height>=40,"move hover bounds");
  using(var image=new Bitmap(size.Width,size.Height))
  using(var g=Graphics.FromImage(image))Assert((Size)Call("MoveGridLayout",g)==size,"move hover clipping");
 }
 static void Check(int width){
  Set("followEnemy",false);Set("showFirstFight",true);Set("ndsPad",true);Set("showEffect",true);
  Set("actualPP",true);Set("trackedFoeMoves",false);Set("variablePower",true);
  panel.Size=new Size(width,234);
  var single=new[]{"","125",Mon(4,101,100),Mon(7,102,50),Mon(1,103,80),"-","-","-",Mon(4,201,30),"1 -1"};
  string ally=en?"Ally":"我方",foe=en?"Foe":"对手",left=en?"Left":"左",right=en?"Right":"右";
  Update(single);Pick(1);
  Hover(76,157);Grid(362,"6","130");
  Assert(((string)Read("gridDescription")).Contains(en?"STAB":"本系"),"same type bonus");
  Mouse(76,157,MouseButtons.Left);
  Assert((int)Read("detail")==0&&(int)Read("gridMove")==0,"open detail");
  var lines=Rows(362,0);
  Assert(lines.Count==1,"single row");CheckRow(lines[0],foe,"130","×2",null);
  Mouse(24,155,MouseButtons.Left);DexReturn(1,0);
  Mouse(35,171,MouseButtons.Left);DexReturn(1,0);
  Mouse(width-24,155,MouseButtons.Left);Assert((int)Read("detail")==-1,"single return");
  Pick(6);
  Mouse(76,157,MouseButtons.Left);
  Assert((int)Read("detail")==0,"enemy detail");
  CheckRow(Rows(362,0)[0],ally,"130","×0.5",null);
  Mouse(76,157,MouseButtons.Right);Assert((int)Read("detail")==-1,"enemy back");
  var pair=new string[12];
  single.CopyTo(pair,0);
  pair[10]="double 0 "+Mon(7,202,85);pair[11]="formation"+Read("generation")+" double";
  Update(pair);Pick(1);
  Hover(76,157);Grid(362,"6","130/65");
  var hover=(string)Read("gridDescription");
  Assert(hover.Contains((string)Call("TargetHint",362,0)),"hover rows");
  Mouse(76,157,MouseButtons.Left);
  lines=Rows(362,0);
  Assert(lines.Count==2,"double rows");
  CheckRow(lines[0],left,"130","×2",null);CheckRow(lines[1],right,"65","×0.5",null);
  Set("showEffect",false);Set("variablePower",false);
  lines=Rows(362,0);
  CheckRow(lines[0],left,"65",null,null);CheckRow(lines[1],right,"65",null,null);
  Draw();
  Set("showEffect",true);Set("variablePower",true);
  Hover(66,169);Assert((int)Read("hover")==166,"left hover");
  Pad(512);Assert((int)Read("hover")==167,"stationary focus");
  lines=Rows(362,0);
  Assert(lines.Count==1,"single focus");CheckRow(lines[0],right,"65","×0.5",null);
  Mouse(48,169,MouseButtons.Left);DexReturn(1,0);
  Mouse(48,169,MouseButtons.Middle);Assert((int)Read("focusedFoe")==-1,"release focus");
  Mouse(48,187,MouseButtons.Middle);Assert((int)Read("focusedFoe")==7,"middle click focus");
  Pad(768);Assert((int)Read("focusedFoe")==-1,"release pad");
  pair[10]="double 0 "+Mon(7,202,0);Update(pair);
  lines=Rows(362,0);CheckRow(lines[1],right,null,null,en?"Fainted":"濒死");
  pair[10]="double 0 -";Update(pair);
  lines=Rows(362,0);CheckRow(lines[1],right,null,null,en?"Empty":"空位");
  Assert((int)Call("Hit",48,187)==-1,"vacant row");
  pair[10]="double 0 "+Mon(7,203,45);Update(pair);
  CheckRow(Rows(362,0)[1],right,"130","×0.5",null);
  Mouse(width-22,156,MouseButtons.Left);
  Hover(76,173);Grid(237,"9","30");
  Mouse(30,173,MouseButtons.Left);Assert((int)Read("hiddenPreview")!=0,"preview type");
  Mouse(30,173,MouseButtons.Right);Assert((int)Read("hiddenPreview")==0,"reset type");
  Hover(76,189);Grid(311,"7","50");
  Hover(76,205);Grid(87,"8","120");
  Mouse(76,205,MouseButtons.Left);
  Assert((int)Read("detail")==3,"fourth move");Draw();
  pair[3]=pair[3].Replace("87 8","33 8");Update(pair);
  Assert((int)Read("detail")==-1,"changed move");
  if((int)Read("generation")==5){
   var triple=new string[13];pair.CopyTo(triple,0);
   triple[11]="formation5 triple";triple[12]="triple 2 "+Mon(1,204,90);
   Update(triple);Pick(1);
   Mouse(76,157,MouseButtons.Left);Draw();
   lines=Rows(362,0);
   Assert(lines.Count==3,"triple rows");
   CheckRow(lines[0],left,null,null,en?"Too far":"超出射程");
   CheckRow(lines[1],en?"Center":"中","130","×0.5",null);
   CheckRow(lines[2],right,"65","×0.5",null);
   Hover(60,200);Assert((int)Read("hover")==168,"triple right");
   Mouse(60,200,MouseButtons.Left);DexReturn(1,0);
   Mouse(60,200,MouseButtons.Middle);
   Assert((int)Read("focusedFoe")==8,"right focus");
   CheckRow(Rows(362,0)[0],right,"65","×0.5",null);
   Pad(768);
   Mouse(60,200,MouseButtons.Right);Assert((int)Read("detail")==-1,"triple return");
  }
 }
 [STAThread] static int Main(string[] args){
  en=args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-nds-moves-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(var code in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
       Set("recordRoot",Path.Combine(scratch.FullName,code+width));
       Check(width);
      }
     }catch(Exception error){
      Console.Error.WriteLine(code+" "+width+" "+error.GetBaseException());return 1;
     }
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
  return 0;
 }
}
