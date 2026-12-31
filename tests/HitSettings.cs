using System;
using System.IO;
using System.Windows.Forms;
public partial class Pilot{
 [STAThread] public static void CheckHitSettings(){
  root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try{
   using(var main=new Form())
   using(var popup=new ContextMenuStrip())
   using(var floating=new Form{FormBorderStyle=FormBorderStyle.None}){
    if(!DockableWindow(main.Handle)||DockableWindow(popup.Handle)||DockableWindow(floating.Handle))
     throw new Exception("Only the emulator frame can anchor the panels");
   }
   using(var list=new TestList()){
    UI.FitList(list);
    list.Width=172;list.Items.Add("Gen 3 (Emerald)");list.OpenList();
    if(list.DropDownWidth!=list.Width)throw new Exception("Unexpected expansion");
    list.Items.Add(new string('W',40));list.OpenList();
    if(list.DropDownWidth<=list.Width)throw new Exception("Long label clipped");
    list.Items.RemoveAt(1);list.Width=147;list.OpenList();
    if(list.DropDownWidth!=list.Width)throw new Exception("Stale width");
   }
   string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sounds");
   if(GenerationSound(Path.Combine(folder,"White Version 2.wav"))!=Path.Combine(folder,"Black Version 2.wav")||
      GenerationSound(Path.Combine(folder,"Diamond.wav"))!=Path.Combine(folder,"Platinum.wav")||
      GenerationSound(Path.Combine(folder,"Fire Red.wav"))!=HitWave)throw new Exception("Sound migration");
   foreach(bool english in new[]{false,true}){
    typeof(UI).GetField("English",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,english);
    foreach(string flags in new[]{"110","11011","110110","110101"}){
     File.WriteAllText(AlertFile,flags);
     using(var d=new BindForm(SharedMap(),true)){
      if(d.Tone=="!")throw new Exception("Legacy sound");
      if(d.pauseHit.Checked!=(!flags.EndsWith("0")||flags.Length<6)||d.pauseRead.Checked!=(flags.Length<5||flags[4]=='1'))throw new Exception(flags);
      var box=d.pauseHit.Parent;
      foreach(Control c in box.Controls){
       if(!box.ClientRectangle.Contains(c.Bounds))throw new Exception(c.Text);
       foreach(Control b in box.Controls)if(b!=c&&b.Bounds.IntersectsWith(c.Bounds))throw new Exception(c.Text+" / "+b.Text);
      }
     }
    }
   }
   Console.WriteLine("Settings OK");
  }finally{File.Delete(AlertFile);Directory.Delete(root);}
 }
}
class TestList:ComboBox{public void OpenList(){OnDropDown(EventArgs.Empty);}}
class HitTest{[STAThread]public static void Main(){Pilot.CheckHitSettings();}}
