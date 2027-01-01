#if NDS_LAB
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class Pilot {
 [STAThread] public static int Main(string[] args){
  try{
   var trace=new StreamWriter(Path.Combine(@"build\nds-lab\black-roam","evidence-"+Path.GetFileName(args[3]),"driver.log")){AutoFlush=true};
   Console.SetOut(trace);Console.SetError(trace);
   Control.CheckForIllegalCrossThreadCalls=true;
   Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
   string dir=Path.GetFullPath(args[3]),code=args[2];
   if(!dir.StartsWith(Path.GetFullPath(@"build\nds-lab\black-roam\"),StringComparison.OrdinalIgnoreCase)||
     !File.Exists(Path.Combine(dir,"ready.json")))throw new IOException("Missing isolated fixture");
   root=Path.Combine(dir,"test-profile");Directory.CreateDirectory(root);
   File.WriteAllText(AlertFile,"00000");
   var child=Process.GetProcessById(int.Parse(args[0]));
   FieldWindow.labHandle=new IntPtr(long.Parse(args[1]));
   if(FieldWindow.LabWindow(child)==IntPtr.Zero||child.MainModule.FileName!=Path.Combine(dir,"melonDS.exe"))
    throw new IOException("Unexpected lab process");
   var session=new DsSession(child,code,Path.Combine(dir,code+".nds"),0);
   using(var p=new Pilot()){
    p.Home=(Library)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Library));
    p.Home.DsChannel=Path.Combine(dir,"test");
    using(var w=new FieldWindow(p,false,null,session)){
     Exception error=null;
     EventHandler start=null;
     start=async (o,e)=>{
      Application.Idle-=start;
      try{await w.TestRoam();}
      catch(Exception ex){error=ex;}
      finally{Application.ExitThread();}
     };
     Application.Idle+=start;Application.Run();
     if(error!=null)throw error;
    }
   }
   return 0;
  }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
 sealed partial class FieldWindow {
  internal static IntPtr labHandle;
  void RoamTrace(int phase,int[] pixels){
   Console.WriteLine("Missing phase {0}",phase);
   using(var b=new System.Drawing.Bitmap(256,192)){
    for(int i=0;i<pixels.Length;i++)b.SetPixel(i%256,i/256,System.Drawing.Color.FromArgb(pixels[i]|unchecked((int)0xff000000)));
    b.Save(Path.Combine(@"build\nds-lab\black-roam","evidence-"+new DirectoryInfo(root).Parent.Name,"phase-"+phase+".png"));
   }
  }
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
  internal static IntPtr LabWindow(Process child){
   uint owner;GetWindowThreadProcessId(labHandle,out owner);
   if(child==null||child.HasExited||child.Id!=owner||IsWindowVisible(labHandle))throw new IOException("Lost hidden emulator");
   return labHandle;
  }
  protected override void SetVisibleCore(bool value){
   if(value)throw new InvalidOperationException("Unexpected visible window");
   base.SetVisibleCore(false);
  }
  internal async Task TestRoam(){
   dsTimer.Stop();dsFollow.Checked=false;
   terrain.SelectedIndex=categories.IndexOf(6);
   if(!Roam5||first.Value!=0||count.Value!=2000||pickup.Value!=0||pickupCount.Value!=1)
    throw new IOException("Unexpected default range");
   if(Environment.GetEnvironmentVariable("TEST_SHINY")=="1")shiny.SelectedIndex=3;
   if(Environment.GetEnvironmentVariable("TEST_SHINY")=="4")shiny.SelectedIndex=4;
   if(roamAuto.Checked)throw new IOException("Automatic rollover must be opt-in");
   string autoNext=Environment.GetEnvironmentVariable("TEST_AUTO");
   roamAuto.Checked=autoNext!=null;
   var goals=(Environment.GetEnvironmentVariable("TEST_GOALS")??"1100").Split(',');
   foreach(var item in goals)count.Value=Math.Max(count.Value,int.Parse(item.Split('/')[0]));
   ReadDsSeed();
   Console.WriteLine("seed={0} rows={1} status={2}",seed.Text,order==null?0:order.Length,summary.Text);
   if(order==null||order.Length<1)throw new IOException("Missing results");
   bool replay=Environment.GetEnvironmentVariable("TEST_REPLAY")=="1";
   var targets=new System.Collections.Generic.Queue<string>(goals);
   while(targets.Count>0){
    string item=targets.Dequeue();
    ulong entry=ds.Seed;
    int goal=int.Parse(item.Split('/')[0]);
    roamTries.Value=item.Contains("/")?int.Parse(item.Split('/')[1]):10;
    int row=Array.FindIndex(order,i=>data[i]==goal);
    table.CurrentCell=table[0,row];SelectTarget();PollDs();
    var originalIv=data[Selected+5];var originalSeed=RoamOrigin;
    int filter=shiny.SelectedIndex;decimal size=count.Value;
    Console.WriteLine("start goal={0} idx={1} live={2} guide={3} run={4}",goal,Selected,live.Text,guide.Text,run.Enabled);
    if(!run.Enabled)throw new IOException("Action disabled");
    if(Environment.GetEnvironmentVariable("TEST_STOP")=="1"){
     var original=ds.Seed;
     Submit();
     await Task.Delay(350);
     if(!roamBusy)throw new IOException("Did not start");
     Submit();
     while(roamBusy)await Task.Delay(20);
     if(!ds.Read()||ds.Seed!=original||!ds.Reader.Route7(ds.Bytes).Pending)
      throw new IOException("Stop failed to restore the paused scene");
     Console.WriteLine("PASS stop and restore");
    }
    typeof(Button).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
     .Invoke(run,new object[]{EventArgs.Empty});
    if(!roamBusy)throw new IOException("First click did not start the drive");
    while(roamBusy)await Task.Delay(20);
    PollDs();
    var r=ds.Reader.Route7(ds.Bytes);
    if(autoNext!=null){
     if(data[Selected]!=int.Parse(autoNext)||data[Selected+8]==0||data[Selected+5]!=originalIv||RoamOrigin!=originalSeed||
        shiny.SelectedIndex!=filter||count.Value!=size||
        Array.FindIndex(order,k=>data[k]==goal)<0||!target.Text.Contains(autoNext)||!roamAuto.Enabled)
      throw new IOException("Automatic rollover changed the filters, lost the original or selected the wrong target");
     Console.WriteLine("PASS auto next={0} original={1}",autoNext,goal);
    }
    Console.WriteLine("end goal={0} map={1} event={2} PID={3:X8} status={4}",goal,r.Player,r.Event,r.Pid,status.Text);
    if(r.Valid&&r.Pid==data[Selected+1]&&r.Nature==data[Selected+10]&&r.Ivs==data[Selected+5]){
     using(var s=new RoamStates(ds)){
      await s.Begin();bool paused=s.Paused;await s.Finish(false);
      if(!paused)throw new IOException("Not paused after a hit");
     }
     if(replay)throw new IOException("Expected a deliberate miss first");
     using(var map=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+ds.Child.Id))
     using(var ticks=map.CreateViewAccessor()){
      ulong tick=ticks.ReadUInt64(8);
      await Task.Delay(400);
      if(ticks.ReadUInt64(8)!=tick)throw new IOException("Hit did not remain paused");
      Console.WriteLine("paused tick={0}",(uint)tick);
     }
     Console.WriteLine("PASS matched and paused");return;
    }
    if(!r.Pending)throw new IOException("Restore failed");
    if(replay){
     if(roamActual<0||roamActual==goal||rail.Index!=2||!status.Text.Contains("未命中")||
        !run.Enabled||r.Player!=344||ds.Seed!=entry)throw new IOException("Miss or restore not verified");
     Console.WriteLine("PASS restored {0:X16} measured={1}",entry,roamActual);
     int retry=roamActual;
     string boot=Path.Combine(root,"boot.txt");
     if(File.Exists(boot)){
      using(var stream=new FileStream(boot,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
      using(var reader=new StreamReader(stream)){
       string line,last=null;
       while((line=reader.ReadLine())!=null)last=line;
       if(last==null)throw new IOException("Missing planned frame");
       retry=int.Parse(last.Split(' ')[4]);
      }
      if(retry!=roamActual)throw new IOException("Missed planned frame "+retry+", measured "+roamActual);
     }
     targets.Enqueue(retry+"/1");
     replay=false;
     continue;
    }
    string miss=Environment.GetEnvironmentVariable("TEST_MISS");
    if(miss!=null||autoNext!=null&&Environment.GetEnvironmentVariable("TEST_NEXT")!=null){
     if(roamActual<0||miss!=null&&roamActual!=int.Parse(miss)||rail.Index!=2||
        !status.Text.Contains("未命中")||!run.Enabled||r.Player!=roamStartMap)
      throw new IOException("Miss not reported after rollback");
     Console.WriteLine("PASS miss and rollback");
     if(Environment.GetEnvironmentVariable("TEST_NEXT")!=null){
      int next=int.Parse(Environment.GetEnvironmentVariable("TEST_NEXT"));
      var old=ds.Seed;var origin=RoamOrigin;var iv=data[Selected+5];
      if(roamNext!=next)throw new IOException("Not the next eligible frame");
      typeof(Button).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
       .Invoke(roamSearch,new object[]{EventArgs.Empty});
      bool resume=Environment.GetEnvironmentVariable("TEST_RESUME")=="1";
      if(resume){
       for(int t=0;t<250&&roamBusy&&!labResumed;t++)await Task.Delay(20);
       if(!labResumed){Submit();while(roamBusy)await Task.Delay(20);throw new IOException("Outdoor checkpoint not reused");}
      }else await Task.Delay(350);
      if(!roamBusy||RoamOrigin!=origin||data[Selected]!=next||data[Selected+5]!=iv||data[Selected+8]==0||
         Array.FindIndex(order,k=>data[k]==goal)<0)throw new IOException("Next target did not start or changed original filters");
      Submit();
      while(roamBusy)await Task.Delay(20);
      if(!ds.Read()||ds.Seed!=old||!ds.Reader.Route7(ds.Bytes).Pending)throw new IOException("Failed to stop next attempt");
      Console.WriteLine("PASS next={0} PID={1:X8} and original preserved",next,data[Selected+1]);
     }
     return;
    }
   }
   throw new IOException("Target not hit");
  }
 }
}
#endif
