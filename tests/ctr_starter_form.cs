using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

class CtrStarterFormTest {
 const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
 static T Get<T>(Form f,string name){return (T)f.GetType().GetField(name,Fields).GetValue(f);}
 static void Check(Control parent){
  var controls=parent.Controls.Cast<Control>().Where(c=>c.Visible).ToArray();
  for(int i=0;i<controls.Length;i++){
   var c=controls[i];
   if(!parent.ClientRectangle.Contains(c.Bounds))throw new Exception("Outside "+c.Text+" "+c.Bounds);
   for(int j=0;j<i;j++)if(c.Bounds.IntersectsWith(controls[j].Bounds))
    throw new Exception("Overlap "+c.Text+" "+controls[j].Text+" "+c.Bounds+" "+controls[j].Bounds);
   if(c is GroupBox)Check(c);
  }
 }
 static void CheckScene(Form f,bool en,bool wild,bool trade=false,bool gift=false,bool wurmple=false,bool nav=false,bool unlockedEncounter=false){
  bool locked=wild&&!nav&&!unlockedEncounter||trade||gift;
  Check(f);
  var drive=Get<Button>(f,"drive");
  var test=Get<Button>(f,"test");
  var shiny=Get<CheckBox>(f,"shiny");
  if(drive.Enabled||test.Enabled||Get<PictureBox>(f,"guide").Image==null)throw new Exception("Actions");
  if(test.Text!=(trade?(en?"Test trade":"交换并回退"):wild?(en?"Test encounter":"遇敌并回退"):(en?"Test and restore":"试领并回退"))||
     drive.Text!=(trade?(en?"Auto trade":"自动交换"):wild?(en?"Auto encounter":"自动遇敌"):(en?"Auto receive":"自动领取")))throw new Exception("Action captions");
  foreach(var button in new[]{test,drive}){
   var text=TextRenderer.MeasureText(button.Text,button.Font,Size.Empty,TextFormatFlags.SingleLine);
   if(text.Width>button.ClientSize.Width||text.Height>button.ClientSize.Height)throw new Exception("Clipped "+button.Text);
  }
  if(shiny.Enabled==locked||locked&&shiny.Checked)throw new Exception("Shiny filter");
  if(Get<Label>(f,"status").Text.Contains(en?"cannot be Shiny":"不会是异色")!=locked)throw new Exception("Shiny hint");
  if(wild&&!trade&&Get<Label>(f,"prompt").Text.Contains(en?"Catch manually":"自行捕捉")==wurmple)throw new Exception("Catch hint");
  if(wurmple&&!Get<Label>(f,"status").Text.Contains(en?"Hits pause in battle.":"命中后暂停在战斗中。"))throw new Exception("Route 101 pause");
 }
 [STAThread]
 static void Main(string[] args){
  try{Run(args);}catch(Exception error){Console.WriteLine(error.GetType().Name+" "+error.Message+" "+error.StackTrace);Environment.ExitCode=1;}
 }
 static void Run(string[] args){
  Application.EnableVisualStyles();
  Func<CtrStarterScene,CtrStarterScene,bool> acceptsSlot=(a,b)=>!a.SpaceWild||
   a.AcceptsSpaceWild(b.SpaceWildMap,b.SpaceWildMap+77,false,0xfffe^(1<<b.SpaceSlot));
  bool en=args.Contains("en");
  typeof(UI).GetField("English",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,en);
  {
   foreach(string game in CtrStorage.Games.Where(CtrStarterScene.Supports)){
    var scenes=CtrStarterScene.List(game);
    foreach(var a in scenes)foreach(var b in scenes)using(var bmp=GuideImages.Load(b.Guide))
     if((a.Matches(bmp)&&acceptsSlot(a,b)&&a.AcceptsBranch(b.ShaunaChoice)&&a.AcceptsRoamer(b.Species)&&a.AcceptsRing(b.RingMap,b.RingBranch)&&a.AcceptsBirch(b.BirchChoice)&&a.AcceptsFlightParty(b.Storm?(b.Species==645?new[]{641,642}:new[]{351}):b.Rift?(b.Species==487?new[]{483,484}:new[]{480,481,482}):new int[0]))!=(a==b))throw new Exception("Scene "+a.Name+" "+b.Name);
    if(scenes[0].Ultra)
     foreach(var a in scenes)foreach(var b in CtrStarterScene.List(game=="A2A"?"A2B":"A2A"))
      using(var bmp=GuideImages.Load(b.Guide))
       if((a.Matches(bmp)&&acceptsSlot(a,b))!=(a.Species==b.Species&&a.SiteIndex==b.SiteIndex))throw new Exception("Pose "+a.Name+" "+b.Name);
    using(var f=new CtrStarterForm(Process.GetCurrentProcess(),".",game,null)){
     Get<CheckBox>(f,"follow").Checked=false;
     f.Opacity=0;f.ShowInTaskbar=false;f.Show();
     if(!f.Text.Contains(en?"Static encounters":"定点乱数"))throw new Exception("UI language");
     var choice=Get<ComboBox>(f,"choice");
     var shiny=Get<CheckBox>(f,"shiny");
     int pidgey=Array.FindIndex(scenes,s=>s.Species==16);
     if((game=="EK2"||game=="EKJ")&&pidgey<0)throw new Exception("Missing Route 2");
     foreach(var size in new[]{new Size(634,548),new Size(730,620),new Size(930,680)}){
      f.ClientSize=size;
      if(pidgey>=0)foreach(bool wanted in new[]{true,false}){
       choice.SelectedIndex=0;shiny.Checked=wanted;
       choice.SelectedIndex=pidgey;CheckScene(f,en,true);
       choice.SelectedIndex=1;CheckScene(f,en,false);
       if(shiny.Checked!=wanted)throw new Exception("Gift filter not restored");
      }
      for(int i=0;i<choice.Items.Count;i++){
       choice.SelectedIndex=i;
       CheckScene(f,en,scenes[i].Wild,scenes[i].Trade,scenes[i].DexioGift||scenes[i].CellGift||scenes[i].Magearna||scenes[i].Lucario||scenes[i].Cosplay,scenes[i].Wurmple,scenes[i].NavTutorial,scenes[i].SpaceLegend||scenes[i].UltraBeast||scenes[i].EonTicket||scenes[i].Voltorb||scenes[i].Electrode||scenes[i].MirageRing||scenes[i].Soaring||scenes[i].Regigigas||scenes[i].Regi||scenes[i].Spiritomb||scenes[i].Kecleon);
       if(scenes[i].Trade&&!Get<Label>(f,"detail").Text.Contains("TID "+(scenes[i].TradeOwner&65535)+"   SID "+(scenes[i].TradeOwner>>16)))
        throw new Exception("Missing trade partner");
       var prompt=Get<Label>(f,"prompt");
       if(TextRenderer.MeasureText(prompt.Text,prompt.Font,new Size(prompt.Width,1000),TextFormatFlags.WordBreak).Height>prompt.Height)
        throw new Exception("Clipped prompt "+prompt.Text);
      }
      if(args.Length>0&&args[0]!="en")using(var b=new Bitmap(f.Width,f.Height)){
       f.DrawToBitmap(b,new Rectangle(Point.Empty,f.Size));
       b.Save(System.IO.Path.Combine(args[0],"ctr-form-"+game+"-"+en+"-"+size.Width+".png"));
      }
     }
     Console.WriteLine(f.Text+" OK");
    }
   }
  }
 }
}
