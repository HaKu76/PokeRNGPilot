using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using System.Windows.Forms;

class TimeFinderTest {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 static void Rpc(bool gen6,int protocol=2,bool exhausted=false){
  using(var udp=new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback,0))){
   udp.Client.ReceiveTimeout=2000;
   int port=((System.Net.IPEndPoint)udp.Client.LocalEndPoint).Port;
   var memory=new System.Collections.Generic.Dictionary<int,ulong>();
   if(gen6){
    memory[0x8c52844]=protocol==1?0u:5489u;memory[0x8c52848]=0;memory[0x8c5284c]=0x9b0afa27;memory[0x8c6a6a4]=123;
   }else{
    memory[0x32663bf0]=0x3430e321;memory[0x330d3f98]=exhausted?624u:622u;
    memory[0x330d35d8+2488]=0x8c84b432ba3b1039;
    memory[0x330d35d8]=0x616fc246b77096ed;
   }
   var server=System.Threading.Tasks.Task.Run(()=>{
    System.Net.IPEndPoint peer=null;
    if(protocol==1){
     var probe=udp.Receive(ref peer);
     Check(BitConverter.ToInt32(probe,0)==2,"version probe");
     udp.Send(new byte[16],16,peer);
    }
    for(int i=0;i<(gen6?6:5);i++){
     var req=udp.Receive(ref peer);
     int len=BitConverter.ToInt32(req,20);
     Check(req.Length==24&&BitConverter.ToInt32(req,0)==protocol&&BitConverter.ToInt32(req,8)==1,"read only");
     var reply=new byte[16+len];
     Array.Copy(req,reply,12);
     BitConverter.GetBytes(len).CopyTo(reply,12);
     Array.Copy(BitConverter.GetBytes(memory[BitConverter.ToInt32(req,16)]),0,reply,16,len);
     udp.Send(reply,reply.Length,peer);
    }
   });
   var result=CtrTimeFinder.Live(gen6?"EK2":"A2A",port,5489);
   server.Wait();
   Check(result.Item2==(gen6?0:exhausted?312:311)&&result.Item3==(gen6?123:0),"RPC");
  }
 }
 static void UiSearch(){
  DateTime launched=DateTime.MinValue;
  string root=Path.Combine(Path.GetTempPath(),"Pilot-Search-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try{
   using(var form=new TimeFinderWindow("A2A",time=>launched=time,root)){
    form.Opacity=0;form.Show();
    var panels=form.Controls.OfType<FlowLayoutPanel>();
    var groups=panels.Single(x=>x.Dock==DockStyle.Top).Controls;
    var commands=panels.Single(x=>x.Dock==DockStyle.Bottom).Controls;
    var start=new DateTime(2000,1,1);
    groups[1].Controls.OfType<DateTimePicker>().Single().Value=start;
    var settings=groups[1].Controls.OfType<NumericUpDown>().ToArray();
    settings[0].Value=1;settings[2].Value=116452;
    groups[0].Controls.OfType<Button>().Single().PerformClick();
    Check(File.Exists(TimeFinderWindow.ProfilePath(root,"A2A")),"Save profile");
    ((Button)commands[0]).PerformClick();
    var grid=form.Controls.OfType<DataGridView>().Single();
    for(int i=0;i<500&&(grid.Rows.Count==0||!commands[3].Enabled);i++){
     Application.DoEvents();Thread.Sleep(10);
    }
    Check(grid.Rows.Count==1&&(string)grid.Rows[0].Cells[1].Value=="3430E321","UI search");
    ((Button)commands[1]).PerformClick();
    Check(launched==start,"selected RTC");
    // Actual Ultra Sun startup on Azahar 2127.1.1, with independent
    // CitraRNG SFMT output for the first 6V result after the title screen.
    var direct=groups[0].Controls.OfType<CheckBox>().Single();
    direct.Checked=true;
    var sample=new DateTime(2025,1,1,12,34,56);
    groups[1].Controls.OfType<DateTimePicker>().Single().Value=sample;
    groups[0].Controls.OfType<TextBox>().Single().Text="B3A89151";
    settings[1].Value=805;settings[2].Value=7352;
    ((Button)commands[0]).PerformClick();
    for(int i=0;i<500&&(grid.Rows.Count==0||!commands[3].Enabled);i++){Application.DoEvents();Thread.Sleep(10);}
    Check(grid.Rows.Count==1&&!settings[0].Enabled&&!commands[2].Enabled,"direct controls");
    var cells=grid.Rows[0].Cells;
    Check((int)cells[2].Value==7352&&(string)cells[3].Value=="EF5E87FC"&&
     (string)cells[4].Value=="468FB151"&&(string)cells[5].Value=="31/31/31/31/31/31","observed 6V");
    ((Button)commands[1]).PerformClick();
    Check(launched==sample,"observed RTC");
    direct.Checked=false;
    Check(settings[0].Enabled&&commands[2].Enabled&&grid.Rows.Count==0,"return to timed search");
   }
  }finally{Directory.Delete(root,true);}
 }
 static void Storage(){
  string root=Path.Combine(Path.GetTempPath(),"Pilot-CTR-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  try{
   string u=Path.Combine(root,"user"),ini=CtrStorage.Ini(u);
   Directory.CreateDirectory(Path.GetDirectoryName(ini));
   string sd=Path.Combine(root,"custom");
   string cfg="[Data%20Storage]\nuse_custom_storage=false\nsdmc_directory="+sd+"\n[System]\ninit_clock=0\ninit_clock\\default=true\ninit_time=42\n[UI]\nkeep=1\n";
   File.WriteAllText(ini,cfg);
   Check(CtrStorage.Sd(u)==Path.Combine(u,"sdmc"),"disabled SDMC");
   File.WriteAllText(ini,cfg.Replace("storage=false","storage=true"));
   Check(CtrStorage.Sd(u)==sd,"custom SDMC");
   string account=Path.Combine(sd,"Nintendo 3DS","id0","id1");
   string save=CtrStorage.MainFile(account,"EK2");
   Directory.CreateDirectory(Path.GetDirectoryName(save));
   Check(CtrStorage.Accounts(sd).Single()==account,"account");
   Check(save.Contains("00055e00"),"title");
   var bytes=new byte[0x65600];bytes[16]=12;File.WriteAllBytes(save,bytes);
   string input=Path.Combine(root,"in.main");
   bytes[16]=34;File.WriteAllBytes(input,bytes);
   CtrStorage.Restore(root,"EK2",input,save);
   var backup=Directory.GetFiles(CtrStorage.Backups(root,"EK2")).Single();
   Check(File.ReadAllBytes(save)[16]==34&&File.ReadAllBytes(backup)[16]==12,"restore");
   try{CtrStorage.Load(input,"BND");throw new Exception("wrong size");}catch(InvalidDataException){}
   var when=new DateTime(2026,1,1);
   File.AppendAllText(ini,"[Debugging]\ndeterministic_async_operations=false\nenable_rpc_server=false\n");
   CtrStorage.SetClock(u,when);
   var active=File.ReadAllText(ini);
   Check(active.Contains("init_time="+CtrStorage.Clock(when))&&active.Contains("init_ticks_override=0")&&
    active.Contains("init_ticks_type=1")&&active.Contains("deterministic_async_operations=true"),"fixed RTC and timing");
   File.AppendAllText(ini,"after=1\n");
   CtrStorage.ResetClock(u);
   var restored=File.ReadAllText(ini);
   Check(restored.Contains("deterministic_async_operations=false")&&restored.Contains("enable_rpc_server=false")&&
    !restored.Contains("init_ticks_"),"restore async and ticks");
   File.AppendAllText(ini,"[Other]\ninit_ticks_type=9\n");
   File.WriteAllLines(ini+".pilot-rtc",new[]{"true","0","false","123"});
   CtrStorage.ResetClock(u);
   Check(File.ReadAllText(ini).Contains("init_time=123")&&File.ReadAllText(ini).Contains("init_ticks_type=9"),"old RTC journal");
   Check(restored.Contains("init_time=42")&&restored.Contains("after=1")&&!restored.Contains("init_clock=1"),"reset RTC");
   Check(TimeFinderWindow.ProfilePath(root,"EKJ")!=TimeFinderWindow.ProfilePath(root,"EK2"),"profile");
  }finally{Directory.Delete(root,true);}
 }
 [STAThread] static void Main(){try{Test();}catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);Environment.Exit(1);}} static void Test(){
  SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
  Check(CtrTimeFinder.Seed6(new DateTime(2000,1,1,0,0,1),uint.MaxValue,4490)==5489,"time6");
  var hit=new CtrTimeFinder(5489,true).Search(new DateTime(2000,1,1),5489,0,96582,3,6,CancellationToken.None).Single();
  Check((int)hit[2]==96582&&(string)hit[3]=="F2B57DA3"&&(string)hit[4]=="E2F97071","MT 6V");
  // Fixed stats consume no MT output and count towards the perfect-IV filter.
  var trade=new CtrTimeFinder(5489,true).Search(DateTime.MinValue,5489,0,0,0,3,CancellationToken.None,null,null,new[]{-1,31,-1,31,-1,-1}).Single();
  Check((string)trade[5]=="28/31/26/31/4/31","fixed IV draws");
  Check(!new CtrTimeFinder(5489,true).Search(DateTime.MinValue,5489,0,0,0,4,CancellationToken.None,null,null,new[]{-1,31,-1,31,-1,-1}).Any(),"fixed IV count");
  Storage();
  Rpc(false);Rpc(true);Rpc(false,1);Rpc(true,1);
  Rpc(false,2,true);Rpc(false,1,true);
  UiSearch();
  var zero=new DateTime(2000,1,1);
  var stop=CancellationToken.None;
  uint seed=0x3430e321;
  using(var sha=SHA256.Create())Check(CtrTimeFinder.Seed(sha,zero,0x43b1cf3,56)==seed,"time");
  var match=CtrTimeFinder.Calibrate(zero,seed,0x43b1cf4,55,stop).Single();
  Check(match[0]==0x43b1cf3&&match[1]==56,"calibration");
  // Independent reference values from Admiral-Fish/CitraRNG sfmt.py.
  Check(CtrTimeFinder.Locate(seed,0x616fc246b77096ed,0)==0,"first");
  Check(CtrTimeFinder.Locate(seed,0x8c84b432ba3b1039,622)==311,"last");
  Check(CtrTimeFinder.Locate(seed,0x8018eb5f85738000,624)==312,"boundary");
  var row=new CtrTimeFinder(seed).Search(zero,seed,0,116452,3,6,stop).Single();
  Check(string.Join(" ",row)=="2000-01-01 00:00:00 3430E321 116452 17DD3673 74596E50 31/31/31/31/31/31","6V");
  Check(new CtrTimeFinder(seed).Search(zero,seed,116452,116452,3,6,stop).Count()==1,"range");
  Check(!new CtrTimeFinder(seed).Search(zero,seed,116452,116452,3,6,stop,null,new[]{0,31,31,31,31,31}).Any(),"IV maximum");
  foreach(bool en in new[]{false,true}){
   typeof(UI).GetField("English",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).SetValue(null,en);
   foreach(string ultra in new[]{"EK2","ECR","BND","A2A"})
   using(var f=new TimeFinderWindow(ultra,when=>{})){
    f.Opacity=0;f.Show();
    foreach(int width in new[]{935,630,980}){
     f.Width=width;Application.DoEvents();
     var grid=f.Controls.OfType<DataGridView>().Single();
     var fields=f.Controls.OfType<FlowLayoutPanel>().Single(x=>x.Dock==DockStyle.Top);
     Console.WriteLine("{0} {1} {2} grid={3}",en,ultra,width,grid.Bounds);
     Check(grid.Height>90&&fields.Bottom<=grid.Top,"grid");
     foreach(Control box in fields.Controls){
      Check(fields.ClientRectangle.Contains(box.Bounds),"field");
      foreach(Control field in box.Controls)Check(box.ClientRectangle.Contains(field.Bounds),"child "+field.Text);
     }
     var bar=f.Controls.OfType<FlowLayoutPanel>().Single(x=>x.Dock==DockStyle.Bottom);
     Check(grid.Bottom<=bar.Top&&bar.Bottom<=f.ClientSize.Height,"actions");
    }
   }
  }
  Console.WriteLine("TimeFinder OK");
 }
}
