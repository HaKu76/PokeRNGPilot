using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Program.switchPokemonView, BattleHandlerBase._updateSlotIndex and
// MiscConstants.CHANGE_VIEW / LOCK_ENEMY. Run once per locale from the repo root.
static class TrackerNdsBattlers {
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
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   int index=(int)Read("pick");
   int selected=((Color)Call("PanelColor",index<6?"41414A":"613B44")).ToArgb();
   int left=(int)Call("TabEdge",index),right=(int)Call("TabEdge",index+1);
   Assert(left>=0&&right>left&&right<=panel.Width-58,"tab out of bounds");
   int pixels=0;
   for(int y=0;y<32;y++)for(int x=left;x<right;x++)
    if(image.GetPixel(x,y).ToArgb()==selected)pixels++;
   Assert(pixels>(right-left)*2,"missing tab highlight "+index);
  }
 }
 static void Expect(int slot,int pid,string label){
  var member=(long[])Property("ViewedMember");
  Assert((int)Read("pick")==slot&&member!=null&&member[1]==pid,
    label+" expected "+slot+"/"+pid+" got "+Read("pick")+"/"+(member==null?-1:member[1]));
  Assert(Read("page").ToString()=="Home"&&(int)Read("detail")==-1,label+" not on Home");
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
 static string Mon(int species,int pid){
  return species+" "+pid+" 15 0 40 17 18 19 20 21 35 0 33 31 0 0 0 0 0 0";
 }
 static void Update(string[] rows){Call("UpdateTeam",rows,null);}
 static void Check(int width){
  Set("followEnemy",true);Set("allowPin",true);Set("ndsPad",true);
  panel.Size=new Size(width,234);
  var party=new[]{"","125",Mon(1,101),Mon(4,102),Mon(7,103),"-","-","-","-","-1 -1"};
  Update(party);
  Expect(0,101,"outside");
  Pick(2);Expect(2,103,"bench");
  Mouse(75,65,MouseButtons.None,-120);Expect(0,101,"skip blanks");
  Set("doublesMode",true);
  Pad(8);Expect(1,102,"doubles mode second");
  Pad(8);Expect(0,101,"doubles mode first");
  Set("doublesMode",false);
  var battle=(string[])party.Clone();
  battle[8]=Mon(25,201);battle[9]="2 0";
  Update(battle);Expect(6,201,"auto enemy");
  Pad(8);Expect(2,103,"single active");
  Pad(8);Expect(6,201,"single foe");
  var pair=new string[12];
  battle.CopyTo(pair,0);
  pair[10]="double 0 "+Mon(35,202);
  pair[11]="formation"+Read("generation")+" double";
  Update(pair);Expect(7,202,"new opponent");
  // Both slots on each side, in field order, independent of party order.
  Pad(8);Expect(2,103,"double lead");
  Pad(8);Expect(0,101,"double ally");
  Pad(8);Expect(6,201,"double foe left");
  Pad(8);Expect(7,202,"double foe right");
  int edge=(int)Call("TabEdge",7);
  Mouse(edge-1,10,MouseButtons.Left);Expect(6,201,"edge left");
  Mouse(edge,10,MouseButtons.Left);Expect(7,202,"edge right");
  Mouse(75,65,MouseButtons.None,-120);Expect(6,201,"opponent wheel wrap");
  Mouse(75,65,MouseButtons.None,120);Expect(7,202,"opponent wheel back");
  Pick(2);Mouse(75,65,MouseButtons.None,120);Expect(0,101,"ally wheel back");
  Mouse(Tab(7),10,MouseButtons.Middle);
  Assert((int)Read("focusedFoe")==7&&((int)Call("TargetSlot",0))==7,"focus right");
  Mouse(Tab(7),10,MouseButtons.Middle);
  Assert((int)Read("focusedFoe")==-1&&(int)Property("TargetCount")==2,"restore targets");
  Mouse(75,155,MouseButtons.Left);
  Assert((int)Read("detail")==0,"move detail");
  Pad(8);Assert((int)Read("detail")==0&&(int)Read("pick")==0,"block swap in detail");
  Mouse(75,155,MouseButtons.Right);Expect(0,101,"move return");
  Pick(7);
  Mouse(20,55,MouseButtons.Left);
  Assert(Read("page").ToString()=="Profile","foe profile");
  Mouse(75,55,MouseButtons.Right);Expect(7,202,"profile return");
  Mouse(72,40,MouseButtons.Left);
  var dex=(Control)Read("dexPanel");Assert(dex!=null,"foe dex");
  Pad(8);Assert((int)Read("pick")==7,"block swap in dex");
  ((Action)Read("dexBack"))();
  Assert(dex.IsDisposed,"close dex");
  Expect(7,202,"dex return");
  Pad(4);Expect(6,202,"pin right");
  // Lock affects the enemy copy, not the active ally rotation.
  Pad(8);Expect(2,103,"locked lead");
  Pad(8);Expect(0,101,"locked partner");
  Pad(8);Expect(6,202,"locked right only");
  Pad(4);Expect(7,202,"release right");
  Mouse(Tab(7),10,MouseButtons.Right);Expect(6,202,"pin via tab");
  var swapped=(string[])pair.Clone();swapped[10]="double 0 "+Mon(52,203);
  Update(swapped);Expect(6,202,"snapshot isolated");
  Pad(4);Expect(6,201,"release replaced");
  Pick(7);Expect(7,203,"replacement");
  Set("followEnemy",false);
  swapped[8]=Mon(54,204);Update(swapped);Expect(7,203,"hold right when left changes");
  Mouse(Tab(7),10,MouseButtons.Middle);
  Update(battle);Expect(6,201,"double to single");
  Assert((int)Read("focusedFoe")==-1,"clear focus");
  Update(party);Expect(0,101,"exit battle");
  // During a forced switch the first allied position can be empty.
  var partial=(string[])pair.Clone();
  partial[9]="-1 0";
  Update(partial);Pick(7);Pad(4);
  Pad(8);Expect(0,101,"sole partner");
  Pad(8);Expect(6,202,"skip vacant lead");
  Pad(4);
  if((int)Read("generation")==5){
   var triple=new string[13];
   pair.CopyTo(triple,0);
   triple[11]="formation5 triple";
   triple[12]="triple 1 "+Mon(54,204);
   Update(triple);Pick(8);Expect(8,204,"triple right");
   Pad(4);Expect(6,204,"locked triple");
   Pad(8);Expect(2,103,"triple lead");
   Pad(8);Expect(0,101,"triple middle");
   Pad(8);Expect(1,102,"triple ally right");
   Pad(8);Expect(6,204,"triple locked return");
   Pad(4);Expect(8,204,"release triple");
  }
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-nds-battlers-"+Guid.NewGuid()));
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
