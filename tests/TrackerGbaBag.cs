using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// TrackerScreen.SettingsGear / HealsInBagScreen / TrackerScreen.buildCarousel.
// Run with zh and en separately. All panel settings use a throwaway profile.
static class TrackerGbaBag {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static bool english;
 static object Field(object obj,string key){return obj.GetType().GetField(key,Instance).GetValue(obj);}
 static void Set(object obj,string key,object value){obj.GetType().GetField(key,Instance).SetValue(obj,value);}
 static object Call(object obj,string key,params object[] args){return obj.GetType().GetMethod(key,Instance).Invoke(obj,args);}
 static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
 static void Paint(Control panel){using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);}
 static int Hit(Control panel,int x,int y){return (int)Call(panel,"Hit",x,y);}
 static void Tap(Control panel,int x,int y,int expected){
  int hit=Hit(panel,x,y);
  Require(hit==expected,x+","+y+" expected "+expected+" got "+hit);
  Call(panel,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));
 }
 static void Page(Control panel,string name){Require(Field(panel,"page").ToString()==name,"Expected "+name);}
 static void Click(Control control){
  Require(control.Visible&&control.Enabled,"Control unavailable "+control.Text);
  typeof(Control).GetMethod("OnClick",Instance).Invoke(control,new object[]{EventArgs.Empty});
 }
 static void Extra(Control panel,int index){
  var r=(Rectangle)Call(panel,"ExtraBounds",index);
  int expected=index==11?16:200+index;
  Require(Hit(panel,r.Left,r.Top)==expected&&Hit(panel,r.Right-1,r.Bottom-1)==expected,"Extra region "+index);
  Tap(panel,r.Left+r.Width/2,r.Top+r.Height/2,expected);
 }
 static ComboBox Selector(Control area,string label){
  var title=area.Controls.OfType<Label>().Single(l=>l.Text==label);
  return area.Controls.OfType<ComboBox>().Single(b=>b.Top==title.Top);
 }
 static void Options(Control panel,int tab,bool save){
  Extra(panel,tab*2);
  var overlay=(Panel)Field(panel,"optionsPanel");
  var area=overlay.Controls.OfType<Panel>().Single(c=>c.AutoScroll);
  var tabs=overlay.Controls.OfType<Button>().Where(b=>b.Top==0).OrderBy(b=>b.Left).ToArray();
  Require(tabs.Length==4&&tabs[tab].ForeColor==Color.Gold,"Settings tab "+tab);
  for(int i=0;i<4;i++){
   if(tab!=0&&i!=tab)continue;
   Click(tabs[i]);
   Paint(panel);
   Require(!area.HorizontalScroll.Visible,"Horizontal overflow "+i);
   foreach(Control c in area.Controls){
    Require(c.Left>=0&&c.Right<=area.ClientSize.Width,"Clipped option "+c.Text);
    foreach(Control other in area.Controls)
     if(c!=other&&c.Visible&&other.Visible)
      Require(!c.Bounds.IntersectsWith(other.Bounds),"Overlap "+c.Text+" / "+other.Text);
    var check=c as CheckBox;
    if(check!=null){
     var size=TextRenderer.MeasureText(check.Text,check.Font,new Size(c.Width-19,0),
      TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak);
     Require(size.Height+2<=c.Height,"Clipped checkbox "+check.Text+" "+size.Height+"/"+c.Height);
    }
   }
  }
  if(tab==0){
   Click(tabs[0]);
   Selector(area,english?"Badges":"徽章").SelectedIndex=1;
   Selector(area,english?"Position":"徽章位置").SelectedIndex=3;
  }
  string exit=save?(english?"Save":"保存"):(english?"Cancel":"取消");
  Click(overlay.Controls.OfType<Button>().Single(b=>b.Text==exit));
  Require(Field(panel,"optionsPanel")==null,"Settings not closed");
  Page(panel,"Extras");
 }
 static int BodyX(Rectangle bounds,int width,int x){return bounds.Left+x*bounds.Width/width;}
 static int BodyY(Rectangle bounds,int y){return bounds.Top+(y-33)*bounds.Height/181;}
 static void Badges(Control panel,int layout){
  // Only the strip should change here. Test all eight ownership flags, in all
  // four orientations, with either dimmed or entirely hidden unearned icons.
  bool vertical=layout>=2;
  int span=vertical?201:panel.Width;
  int gap=Math.Min(29,span/8);
  using(var empty=new Bitmap(panel.Width,panel.Height))
  using(var full=new Bitmap(panel.Width,panel.Height)){
   Set(panel,"mask",0);
   panel.DrawToBitmap(empty,panel.ClientRectangle);
   Set(panel,"mask",255);
   panel.DrawToBitmap(full,panel.ClientRectangle);
   for(int n=0;n<8;n++){
    int mid=(span-gap*8)/2+n*gap+gap/2;
    int x=vertical?(layout==2?9:panel.Width-9):mid;
    int y=vertical?33+mid:layout==0?224:43;
    bool changed=false;
    for(int dx=-7;dx<=7;dx++)for(int dy=-7;dy<=7;dy++)
     if(empty.GetPixel(x+dx,y+dy)!=full.GetPixel(x+dx,y+dy))changed=true;
    Require(changed,"Badge state "+layout+" / "+n);
    Require(Hit(panel,x,y)==-1,"Badge click passthrough "+layout+" / "+n);
   }
   Set(panel,"mask",7);
  }
 }
 static void Check(Control panel,int width){
  panel.Size=new Size(width,234);
  Set(panel,"badgeStyle",0);Set(panel,"badgeLayout",0);
  Tap(panel,width-40,15,44);
  Page(panel,"Extras");
  for(int i=0;i<4;i++)Options(panel,i,false);
  Require((int)Field(panel,"badgeStyle")==0&&(int)Field(panel,"badgeLayout")==0,"Cancel changed badge settings");
  Extra(panel,11);
  Page(panel,"Home");
  var sample=new[]{"","","1 123 5 0 20 10 10 10 10 10 20 0 1 10 45 10 52 10 242 10","-","-","-","-","-","-",
    "0 7 4 34 1 0 13 2 20 14 1 0 19 1 -8","bag 79 1 39 2 73 1 79 2 41 0 40 1000 93 1"};
  Call(panel,"UpdateTeam",sample,null);
  Set(panel,"showBag",true);
  Set(panel,"mask",7);
  Set(panel,"footerPage",1);
  for(int layout=0;layout<4;layout++){
   Set(panel,"badgeLayout",layout);
   var r=(Rectangle)Call(panel,"BadgeBody",new object[]{null});
   Require(layout==0?r.Bottom==214:layout==1?r.Top==53:layout==2?r.Left==18:r.Right==width-18,"Badge strip "+layout);
   Badges(panel,layout);
   Tap(panel,BodyX(r,width,width-132),BodyY(r,42),18);
   Page(panel,"Menu");
   Tap(panel,width-32,212,44);
   Page(panel,"Extras");
   if(layout==0)Options(panel,0,true);
   Extra(panel,11);
   Page(panel,"Menu");
   Tap(panel,width-40,15,15);
   Page(panel,"Home");
   if(layout==0){
    Require((int)Field(panel,"badgeStyle")==1&&(int)Field(panel,"badgeLayout")==3,"Badge settings save");
    Set(panel,"badgeLayout",0);
   }
   Tap(panel,BodyX(r,width,18),BodyY(r,118),7);
   Require((bool)Field(panel,"bagOpen"),"Bag entry "+layout);
   Tap(panel,width-32,207,86);
   Require(!(bool)Field(panel,"bagOpen"),"Bag back "+layout);
  }
  Set(panel,"badgeStyle",2);
  var plain=(Rectangle)Call(panel,"BadgeBody",new object[]{null});
  Require(plain==new Rectangle(0,33,width,181),"Badge hidden");
  Tap(panel,18,118,7);
  var tabs=new[]{"19,13,14,34,39,73,79","19,13","34","19,14","39,73,79"};
  var hits=new[]{80,81,83,82,89};
  var items=(long[])Field(panel,"bag");
  var rows=(List<int>)Field(panel,"bagRows");
  var probe=new long[40];
  probe[4]=60;probe[10]=46;
  Func<int,bool> helpful=at=>(bool)Call(panel,"HelpfulBagItem",at,probe);
  for(int i=0;i<tabs.Length;i++){
   int left=6+i*(width-12)/5,right=6+(i+1)*(width-12)/5;
   Require(Hit(panel,left,37)==hits[i]&&Hit(panel,right-1,59)==hits[i],"Tab edges "+i);
   Tap(panel,(left+right)/2,48,hits[i]);
   Require(string.Join(",",rows.Select(row=>items[row]))==tabs[i],"Tab order "+i);
   if(i==1){
    Require(helpful(6)&&!helpful(12),"Healing threshold");
    probe[10]=47;
    Require(!helpful(6),"Overhealing");
   }
   if(i==2){
    probe[12]=166;probe[13]=1;
    Require(!helpful(3),"Sketch");
    probe[12]=33;
    Require(helpful(3),"Last PP");
   }
   if(i==3){
    probe[39]=128;
    Require(helpful(9)&&helpful(12),"Toxic");
    probe[39]=16;
    Require(!helpful(9)&&helpful(12),"Burn");
   }
   Paint(panel);
   if(i>0)Require(Hit(panel,20,207)==-1&&Hit(panel,140,207)==-1,"Single page");
  }
  Tap(panel,20,48,80);
  Tap(panel,20,207,84);
  Require((int)Field(panel,"bagPage")==1,"First to last");
  Tap(panel,140,207,85);
  Require((int)Field(panel,"bagPage")==0,"Last to first");
  Call(panel,"OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,20,85,120));
  Require((int)Field(panel,"bagPage")==1,"Wheel first to last");
  Call(panel,"OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,20,85,-120));
  Require((int)Field(panel,"bagPage")==0,"Wheel last to first");
  Tap(panel,140,207,85);
  Tap(panel,width-30,48,89);
  Require((int)Field(panel,"bagPage")==0,"Filter did not reset page");
  sample[9]="0 -1 0";sample[10]="bag 75 1";
  Call(panel,"UpdateTeam",sample,null);
  Require(rows.Count==1&&(bool)Field(panel,"bagOpen"),"Battle items alone");
  Call(panel,"UpdateTeam",sample.Take(10).ToArray(),null);
  Require(!(bool)Field(panel,"bagOpen"),"Stale bag");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var type=app.GetType("Pilot+TeamPanel");
  english=args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-bag-"+Guid.NewGuid()));
  try{
   foreach(string code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ"})foreach(int width in new[]{300,355}){
    app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.CreateSubdirectory(code+width).FullName);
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
