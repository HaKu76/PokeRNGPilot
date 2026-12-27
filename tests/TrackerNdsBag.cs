using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// NDS MainScreen.onItemBagInfoHover, badge layout and Program.HGSS_checkLeagueDefeated.
static class TrackerNdsBag {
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
 static bool en;
 static readonly string mon="1 124 5 0 20 10 10 10 10 10 20 0 1 15 0 0 0 0 0 0";
 static void Update(string[] data){Call("UpdateTeam",data,null);}
 static void Mouse(int x,int y,bool click=false,int wheel=0){
  if(y>=33&&(bool)Property("BadgeView")){
   var body=(Rectangle)Call("BadgeBody",(object)null);
   x=body.Left+(x*body.Width+panel.Width-1)/panel.Width;
   y=body.Top+((y-33)*body.Height+180)/181;
  }
  Call(click?"OnMouseDown":wheel==0?"OnMouseMove":"OnMouseWheel",
   new MouseEventArgs(click?MouseButtons.Left:MouseButtons.None,click?1:0,x,y,wheel));
 }
 static void Preview(int x,int filter,string expected){
  Mouse(x,118);
  Assert((bool)Read("bagGridActive")&&(int)Read("previewFilter")==filter,
   "bag hover "+filter+" hit "+Read("hover")+" layout "+Read("badgeLayout")+" filter "+Read("previewFilter"));
  Assert(String.Join(",",(List<int>)Read("previewBagRows"))==expected,"category "+filter);
  var popup=(ToolTip)Read("bagGrid");
  Assert(popup.OwnerDraw&&popup.GetToolTip(panel).Contains((string)Call("BagTab",filter)),"hover label");
 }
 static void CheckBag(int width){
  var data=new[]{"","125",mon,"-","-","-","-","-","-","-1 -1 7 38 999 0 17 2 20 18 1 0 158 2 -2 23 3 -8 27 1 0 41 2 0"};
  Update(data);Draw();
  foreach(var sample in new[]{new[]{10,75,550},new[]{21,114,540},new[]{30,145,483},new[]{0,0,0}}){
   Assert((long)Call("NdsHealingTotal",(long)sample[0],true)==sample[1],"HP healing");
   Assert((long)Call("NdsHealingTotal",(long)sample[0],false)==sample[2],"percent healing");
  }
  string[] rows={"15,12,6,18,9,3,21","15,12,6","15,18,9","3,21"};
  string[] titles=en?new[]{"All","HP","Status","PP"}:new[]{"全部","HP","状态","PP"};
  Preview(45,1,rows[1]);Preview(width-145,2,rows[2]);Preview(15,0,rows[0]);
  Set("previewCapacity",6);
  var size=(Size)Call("BagGridSize");
  Assert(size.Width<=width&&size.Height==158,"hover size");
  using(var image=new Bitmap(size.Width,size.Height))
  using(var g=Graphics.FromImage(image))Call("DrawBagGrid",g);
  Mouse(15,118,false,-120);
  Assert(((Size)Call("BagGridSize")).Height==53&&((ToolTip)Read("bagGrid")).GetToolTip(panel).StartsWith("2 / 2"),"preview scroll");
  Mouse(15,118,true);
  Assert((bool)Read("bagOpen")&&!(bool)Read("bagGridActive")&&(int)Read("bagPage")==1,"transfer page");Draw();
  Assert((int)Call("Hit",40,75)==700&&(int)Call("Hit",40,96)<0,"last row hit");
  Mouse(40,75);
  Assert(((ToolTip)Read("tip")).GetToolTip(panel).Contains("PP"),"item hover");
  Mouse(32,209,true);Assert((int)Read("bagPage")==0,"previous");
  Mouse(146,209,true);Assert((int)Read("bagPage")==1,"next");
  foreach(int i in new[]{1,2,3,0}){
   Mouse(6+(width-12)*(2*i+1)/8,47,true);
   Assert((int)Read("bagFilter")==i&&(int)Read("bagPage")==0,"tab "+i);
   Assert(String.Join(",",(List<int>)Read("bagRows"))==rows[i]&&(string)Call("BagTab",i)==titles[i],"tab rows "+i);
   Draw();
  }
  Mouse(146,209,true);
  data[9]="-1 -1 1 17 1 20";Update(data);
  Assert((int)Read("bagPage")==0&&(int)Property("BagPages")==1,"inventory shrink");
  Mouse(width-34,209,true);Assert(!(bool)Read("bagOpen"),"back");
  data[2]=mon+" 0 17";
  data[9]="-1 -1 2 17 1 20 18 2 0";
  Update(data);Draw();
  Assert((string)Call("PokerusText",Property("ViewedMember"))!="","infection label");
  Preview(15,0,"3,6");Mouse(15,118,true);
  Assert((bool)Read("bagOpen"),"bag with infection");
  Mouse(6+(width-12)*5/8,47,true);
  Assert((int)Read("bagFilter")==2&&String.Join(",",(List<int>)Read("bagRows"))=="6","status with infection");
  Mouse(width-34,209,true);
  Assert(!(bool)Read("bagOpen"),"back with infection");
  data[2]=mon;data[9]="-1 -1 0";Update(data);
  Assert((bool)Property("HasBagSummary"),"empty bag");
  Preview(15,0,"");
  data[9]="-1 -1";Update(data);
  Assert(!(bool)Property("HasBagSummary")&&!(bool)Read("bagGridActive"),"unavailable bag");
 }
 static int Ink(){
  // Only earned badges are drawn. Sample both sides in the split layout.
  using(var image=new Bitmap(panel.Width,panel.Height))
  using(var g=Graphics.FromImage(image)){
   Call("BadgeBody",g);
   int sides=0;
   for(int y=33;y<panel.Height;y++)for(int x=0;x<18;x++){
    if(image.GetPixel(x,y).A>0)sides|=1;
    if(image.GetPixel(panel.Width-1-x,y).A>0)sides|=2;
   }
   return sides;
  }
 }
 static void CheckBadgeLayouts(int width,bool both){
  Set("badgeStyle",0);
  for(int region=0;region<(both?5:1);region++){
   Set("badgeRegion",region);
   int sets=both&&region<2?2:1;
   for(int layout=0;layout<(both?6:4);layout++){
    Set("badgeLayout",layout);Set("badgeSpacer",true);
    Assert((bool)Property("BadgeView"),"badge view layout "+layout);
    var spaced=(Rectangle)Call("BadgeBody",(object)null);
    Set("badgeSpacer",false);
    var compact=(Rectangle)Call("BadgeBody",(object)null);
    bool side=layout>=2&&layout<=4;
    Assert(compact.Width-spaced.Width==(side?sets*5:0)&&compact.Height-spaced.Height==(side?0:sets*5),"badge spacing "+layout);
    Set("badgeSpacer",true);Draw();
    Preview(15,0,"6,9,3");Preview(45,1,"6,9");Preview(width-145,2,"6");
    Mouse(width-145,118,true);
    Assert((bool)Read("bagOpen")&&(int)Read("bagFilter")==2&&!(bool)Property("BadgeView"),"open from badge layout");
    Mouse(width-34,209,true);
    Assert(!(bool)Read("bagOpen")&&(bool)Property("BadgeView"),"return badges");
   }
  }
  Set("badgeStyle",2);
  Assert(!(bool)Property("BadgeView"),"hidden badges");
 }
 static void Check(string code,int width){
  panel.Size=new Size(width,234);
  Set("showBag",true);
  CheckBag(width);
  var readerType=type.Assembly.GetType("PartyReader",true);
  var reader=Activator.CreateInstance(readerType,Instance,null,new object[]{code},null);
  var read=readerType.GetMethod("NdsPanel",Instance);
  var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(reader);
  var profile=profiles[code];
  var ram=new byte[4194304];
  bool four=!code.StartsWith("IR"),hg=code.StartsWith("IP"),pt=code.StartsWith("CPU");
  if(four)BitConverter.GetBytes(0x2010000).CopyTo(ram,profile[0]-0x2000000);
  int team=four?0x10000+profile[1]:profile[1]-0x2000000;
  ram[team-4]=1;
  int badge=team+(four?(pt?-30:-26):code.StartsWith("IRB")||code.StartsWith("IRA")?0x83fc:0x82fc);
  ram[badge]=1;
  int medicine=team+(four?(hg?0xacc:pt?0xaac:0xaa8):-0x230);
  new byte[]{38,0,1,0,23,0,2,0}.CopyTo(ram,medicine);
  new byte[]{158,0,2,0}.CopyTo(ram,medicine+(four?40:48)*4);
  int league=team+0x1000-0xa8;
  ram[league]=2;
  Func<string[]> snapshot=delegate{
   var data=(string[])readerType.GetMethod("Nds",Instance).Invoke(reader,new object[]{ram,false});
   Assert(data[9]=="-1 "+(ram[badge]+(hg?ram[team-21]*256:0)),"RNG badge bits");
   data[2]=mon+" 0 0 0 0 0 0 0 0 0 0 0 0"; // Keep the status fields appended by NdsPanel at 32 and 33.
   var rows=(string[])read.Invoke(reader,new object[]{ram,data});
   Assert(rows[9]==data[9]+" 3 38 1 0 23 2 -8 158 2 -2","panel pockets "+rows[9]);
   Assert(Array.Find(rows,s=>s.StartsWith("league4 "))==(hg?"league4 "+ram[league]:null),"league marker");
   return rows;
  };
  Update(snapshot());
  CheckBadgeLayouts(width,hg);
  if(!hg)return;
  Set("badgeStyle",1);Set("badgeLayout",4);
  foreach(int region in new[]{0,1,2,3,4}){
   Set("badgeRegion",region);
   Assert(Ink()==new[]{1,2,1,0,1}[region],"Johto badge in region "+region);
  }
  Assert(!(bool)Read("kantoUnlocked"),"pre-league");
  string old=(string)Read("last");
  ram[league]=3;
  var after=snapshot();Update(after);Draw();
  Assert((bool)Read("kantoUnlocked")&&(string)Read("last")!=old&&Ink()==0,"league-only refresh");
  ram[badge]=0;ram[team-21]=1;
  Update(snapshot());
  foreach(int region in new[]{0,1,2,3,4}){
   Set("badgeRegion",region);
   Assert(Ink()==new[]{2,1,0,1,1}[region],"Kanto badge in region "+region);
  }
  Update(Array.FindAll(after,s=>!s.StartsWith("league4 ")));
  Assert(!(bool)Read("kantoUnlocked")&&Ink()==1,"missing league fallback");
 }
 [STAThread] static int Main(string[] args){
  en=args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-nds-bag-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(var code in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
       Set("recordRoot",Path.Combine(scratch.FullName,code+width));
       Check(code,width);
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
