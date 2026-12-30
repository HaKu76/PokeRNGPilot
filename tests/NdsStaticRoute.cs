// Build only with -define:NDS_LAB and -main:Pilot. Use a private copy under build/nds-lab.
#if NDS_LAB
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

public partial class Pilot {
 [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint flags);
 [STAThread] public static int Main(string[] args){
  try{
   SetErrorMode(0x8003); // suppress Windows critical-error and crash dialogs in the lab process tree
   bool starter5=args.Length==5&&args[4]=="--starter5";
   bool gift4=args.Length==5&&args[4]=="--gift4";
   bool shinyJohto=args.Length==5&&args[4]=="--shiny-johto";
   if(args.Length<4||args.Length>5||args.Length==5&&!starter5&&!gift4&&!shinyJohto&&args[4]!="--panel-only")
    throw new ArgumentException("Expected fixture, Delay, slot and frame");
   Control.CheckForIllegalCrossThreadCalls=true;
   Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
   string lab=Path.GetFullPath(@"build\nds-lab"),dir=Path.Combine(lab,args[0]);
   if(Path.GetDirectoryName(Path.GetFullPath(dir))!=lab)throw new ArgumentException("Bad fixture path");
   root=Path.Combine(dir,"test-profile");
   Directory.CreateDirectory(root);
   var trace=new StreamWriter(Path.Combine(root,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".log")){AutoFlush=true};
   Console.SetOut(trace);
   File.WriteAllText(AlertFile,"00000");
   var files=Directory.GetFiles(dir,"*.nds");
   if(files.Length!=1)throw new InvalidDataException("One copied ROM required");
   var rom=files[0];byte[] header=new byte[32];
   using(var f=File.OpenRead(rom))if(f.Read(header,0,32)!=32)throw new InvalidDataException();
   var code=Encoding.ASCII.GetString(header,12,4);
   var sav=Path.ChangeExtension(rom,".sav");
   string version=code+"-"+header[30];
   bool panelOnly=args.Length==5&&!starter5&&!gift4&&!shinyJohto;
   if(!File.Exists(sav)||new FileInfo(sav).Length!=524288||
      (starter5?!args[0].StartsWith("bw2-")||!code.StartsWith("IR"):
       gift4?args[0]!=GiftFolder(int.Parse(args[2]),version)||!version.StartsWith("CPU")&&!version.StartsWith("APA")&&!version.StartsWith("ADA")&&!version.StartsWith("IP"):
       panelOnly?args[0]!="panel-"+version:args[0]!=version&&args[0]!="route-"+version))
    throw new InvalidDataException("Wrong game/save");
   string cfg=Path.Combine(dir,"melonDS.toml");
   string config=File.ReadAllText(cfg).Replace('\\','/');
   var audio=System.Text.RegularExpressions.Regex.Match(config,@"(?ms)^\[Instance0\.Audio\]\s*$\r?\n(.*?)(?=^\[|\z)");
   if(!audio.Success||!System.Text.RegularExpressions.Regex.IsMatch(audio.Groups[1].Value,@"(?m)^Volume\s*=\s*0\s*$"))
    throw new InvalidDataException("The lab emulator must be muted");
   foreach(var k in new[]{"SaveFilePath","SavestatePath"})
    if(!config.Contains(k+" = \""+dir.Replace('\\','/')+"\""))throw new InvalidDataException("Save path not isolated");
   if(!starter5)ApplyKeyboard(cfg,true);
   var session=new DsSession(null,code,rom,0);
   using(var p=new Pilot()){
    p.Home=(Library)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Library));
    p.Home.DsChannel=Path.Combine(dir,starter5?"test":"lab-"+Guid.NewGuid().ToString("N"));
    using(var w=new FieldWindow(p,false,null,session)){
     // Keep a WinForms message loop alive through the asynchronous screen
     // reads. Calling DoEvents alone can uninstall its synchronization context.
     Exception failure=null;
     EventHandler runOnce=null;
     runOnce=(sender,e)=>{
      Application.Idle-=runOnce;
      try{w.LabRun(dir,uint.Parse(args[1]),int.Parse(args[2]),uint.Parse(args[3]),panelOnly,starter5,shinyJohto,gift4);}
      catch(Exception error){failure=error;Console.WriteLine(error.Message);Console.WriteLine(error.StackTrace);}
      finally{Application.ExitThread();}
     };
     Application.Idle+=runOnce;
     Application.Run();
     if(failure!=null)return 1;
    }
   }
   return 0;
  }catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message);Console.Error.WriteLine(ex.Message);Console.Error.WriteLine(ex.StackTrace);return 1;}
 }
 sealed partial class FieldWindow {
  // A forced stop of the harness must not leave a headless emulator running.
  // The anonymous job contains only the Process we just started.
  [StructLayout(LayoutKind.Sequential)]
  struct JobLimits {
   public long processTime,jobTime;
   public uint flags;
   public UIntPtr minWorkingSet,maxWorkingSet;
   public uint processCount;
   public UIntPtr affinity;
   public uint priority,scheduling;
   public ulong reads,writes,others,readBytes,writeBytes,otherBytes;
   public UIntPtr processMemory,jobMemory,peakProcessMemory,peakJobMemory;
  }
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern SafeFileHandle CreateJobObject(IntPtr attributes,string name);
  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool SetInformationJobObject(SafeFileHandle job,int infoClass,ref JobLimits limits,int size);
  [DllImport("kernel32.dll",SetLastError=true)]
  static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr child);
  static SafeFileHandle LabJob(){
   var job=CreateJobObject(IntPtr.Zero,null);
   var limits=new JobLimits{flags=0x2000}; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
   if(job.IsInvalid||!SetInformationJobObject(job,9,ref limits,Marshal.SizeOf(typeof(JobLimits)))){
    var error=Marshal.GetLastWin32Error();
    job.Dispose();
    throw new System.ComponentModel.Win32Exception(error);
   }
   return job;
  }
  protected override void SetVisibleCore(bool value){
   if(value)throw new InvalidOperationException("The route harness cannot show a window");
   base.SetVisibleCore(false);
  }
  delegate bool Visit(IntPtr hwnd,IntPtr state);
  [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit,IntPtr state);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int n);
  internal static IntPtr LabWindow(Process child){
   if(child==null||child.HasExited)return IntPtr.Zero;
   var result=IntPtr.Zero;
   bool visible=false;
   EnumWindows((hwnd,x)=>{
    uint owner;GetWindowThreadProcessId(hwnd,out owner);
    if(owner==child.Id){
     if(IsWindowVisible(hwnd)){visible=true;return false;}
     var name=new StringBuilder(128);GetWindowText(hwnd,name,name.Capacity);
     if(name.ToString().Contains("melonDS 1.1"))result=hwnd;
    }
    return true;
   },IntPtr.Zero);
   if(visible)throw new IOException("Unexpected visible emulator window");
   return child.HasExited?IntPtr.Zero:result;
  }
  static void Pump(int ms){
   var t=Stopwatch.StartNew();
   do{Application.DoEvents();Thread.Sleep(1);}while(t.ElapsedMilliseconds<ms);
  }
  int[] ScreenNow(){
   var task=ReadUpper(ds.Child);
   while(!task.IsCompleted)Pump(5);
   if(task.Result==null)throw new IOException("No upper screen");
   return task.Result;
  }
  void Snapshot(int[] screen,int step){
   using(var bmp=new Bitmap(256,192,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
    var bytes=bmp.LockBits(new Rectangle(0,0,256,192),System.Drawing.Imaging.ImageLockMode.WriteOnly,bmp.PixelFormat);
    Marshal.Copy(screen,0,bytes.Scan0,screen.Length);bmp.UnlockBits(bytes);
    bmp.Save(Path.Combine(root,"step-"+step+".png"));
   }
  }
  System.IO.MemoryMappedFiles.MemoryMappedViewAccessor ticks;
  bool fastLab;
  void Turbo(bool on){
   ulong header=ticks.ReadUInt64(8);
   if(header>>48!=0x4454||ticks.ReadUInt64(8194*8)!=0x49444634)throw new IOException("Invalid fast forward channel");
   ticks.Write(8195*8,on?((header>>32&65535)<<48)|((header&65535)<<32)|uint.MaxValue:0UL);
   fastLab=on;
  }
  void Frames(int count){
   uint start=(uint)ticks.ReadUInt64(8);
   var watch=Stopwatch.StartNew();
   while(unchecked((uint)ticks.ReadUInt64(8)-start)<count){
    if(watch.ElapsedMilliseconds>count*40+1500)throw new TimeoutException("Emulator stalled");
    if(fastLab)Turbo(true);
    Pump(1);
   }
  }
  void TapLab(int index){
   var hwnd=ds.Window;
   if(hwnd==IntPtr.Zero)throw new Exception("No game window");
   var key=ds.Keys[index];
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   SendLabKey(hwnd,256,key,scan);
   try{Frames(4);}
   finally{SendLabKey(hwnd,257,key,unchecked(scan|(int)0xc0000000));}
   Frames(5);
  }
  void SendLabKey(IntPtr hwnd,int message,Keys key,int scan){
   uint owner;
   if(ds.Child==null||ds.Child.HasExited||GetWindowThreadProcessId(hwnd,out owner)==0||
      owner!=ds.Child.Id||IsWindowVisible(hwnd)||!PostMessage(hwnd,message,(IntPtr)key,(IntPtr)scan))
    throw new IOException("Lost hidden emulator window, input cancelled");
  }
  void Rejected(string why){
   if(!ds.Read())throw new Exception("Read failed");
   RefreshDs();
   var before=ds.Seed;
   SubmitDs();
   for(int i=0;checkingChoice&&i<120;i++)Pump(10);
   if(checkingChoice||Working||!ds.Read()||before!=ds.Seed||!status.Text.Contains(UI.T("未按 A","No input sent")))throw new Exception("Should reject "+why+": "+status.Text);
   Console.WriteLine("Correctly rejected "+why);
  }
  void Lake(int slot){
   int[] field,box,choice;
   using(var image=Image.FromFile(@"tests\fixtures\lake\field.png"))field=TopPixels(image);
   using(var image=Image.FromFile(@"tests\fixtures\lake\box.png"))box=TopPixels(image);
   using(var image=Image.FromFile(@"tests\fixtures\lake\"+(code.EndsWith("E")?"choice-en":"choice")+".png"))choice=TopPixels(image);
   if(!SameRegion(ScreenNow(),field,39,50,160,124,1100))throw new Exception("Not at lake entrance");
   if(!DpChoice4||starterPicture.Image==null)throw new Exception("Not a calibrated starter");
   Rejected("overworld");
   Turbo(true);
   var speed=Stopwatch.StartNew();
   uint start=(uint)ticks.ReadUInt64(8);
   Frames(150);
   for(int i=0;i<10;i++)TapLab(6);
   bool arrived=false;
   for(int i=0;i<460;i++){
    if(i%4!=0){TapLab(0);continue;}
    var image=ScreenNow();
    if(i%80==0)Snapshot(image,i);
    if(SameRegion(image,box,48,50,164,92,1250)){arrived=true;break;}
    TapLab(0);
   }
   Turbo(false);
   Console.WriteLine("Travel {0:F1} fps",((uint)ticks.ReadUInt64(8)-start)/speed.Elapsed.TotalSeconds);
   if(!arrived)throw new Exception("No briefcase");
   Frames(78);
   for(int i=0;i<6;i++){
    if(SameRegion(ScreenNow(),choice,21,147,214,43,65))break;
    TapLab(0);Pump(950);
   }
   if(!SameRegion(ScreenNow(),choice,21,147,214,43,65))throw new Exception("No choice text");
   // The US text finishes printing before the hand accepts the next key.
   Frames(38);
   RollbackWrongStarter(slot,choice);
   for(int i=0;i<slot;i++){TapLab(4);Frames(18);}
   TapLab(0);Frames(65);
   var wanted=TopPixels(starterPicture.Image);
   var actual=ScreenNow();
   Snapshot(actual,300);
   if(!IsDpChoice(actual,wanted))throw new Exception("Unexpected prompt "+actual[80*256+128].ToString("X8"));
   TapLab(1);Frames(65);
   if(!SameRegion(ScreenNow(),choice,21,147,214,43,65))throw new Exception("B did not return to the box");
   Rejected("cancelled choice");
   TapLab(0);Frames(65);
   if(!IsDpChoice(ScreenNow(),wanted))throw new Exception("Selection was lost on retry");
   Console.WriteLine("Reopened the same choice after B");
   TapLab(7);Pump(280);Rejected("No cursor");
   TapLab(6);Pump(300);
   if(!IsDpChoice(ScreenNow(),wanted))throw new Exception("Cursor not restored");
   RollbackPastFrame(wanted);
   ds.Read();RefreshDs();
   Console.WriteLine("Prompt: {0} {1:X8}, {2}",StaticSceneKey(),ds.Seed,live.Text);
   if(!run.Enabled)throw new Exception("Auto Confirm unavailable "+status.Text);
   SubmitDs();
   for(int i=0;i<180&&(checkingChoice||Working);i++){
    Pump(65);PollDs();
    if(i%10==0||!Working)Console.WriteLine("i={0} checking={1} working={2} status={3} seed={4:X}",i,checkingChoice,Working,status.Text,ds.Seed);
   }
   Console.WriteLine("Pickup: {0} {1}",status.Text,ds.Members[2]);
   if(!status.Text.Contains(UI.T("PID 和个体值已核对","PID and IVs verified.")))throw new Exception("No hit");
   Pump(320);PollDs();Pump(155);PollDs();
   if(status.Text!=VerifiedText||!guide.Text.Contains(data[Selected+1].ToString("X8"))||run.Enabled||
      live.Text.Contains(UI.T("读回","Reload")))throw new Exception("Result lost during refresh");
   using(var map=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+ds.Child.Id))
   using(var view=map.CreateViewAccessor()){
    var cursor=view.ReadUInt64(8);Pump(550);
    if(view.ReadUInt64(8)!=cursor||File.Exists(pilot.Home.DsChannel+".pause"))throw new Exception("Not paused");
    Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
   }
  }
  // The Python controller owns this hidden child and drives the story up to Yes.
  // From there exercise the real generator, screen checks and party verification.
  void StarterTest5(string dir,int childId,int slot,uint advances){
   using(var child=Process.GetProcessById(childId)){
    if(!String.Equals(child.MainModule.FileName,Path.Combine(dir,"melonDS.exe"),StringComparison.OrdinalIgnoreCase)||
       LabWindow(child)==IntPtr.Zero||ds.Keys[0]!=Keys.J||!Five||slot<0||slot>2)throw new IOException("Wrong lab instance");
    BindSession(child);
    try{
     ulong initial;int frame;
     if(!ds.Read()||ds.Members[2]!="-"||!ds.Reader.InitialSeed(ds.Bytes,out initial,out frame))
      throw new IOException("Missing starter save");
     species.SelectedIndex=slot;first.Value=advances;count.Value=1;
     pickup.Value=0;pickupCount.Value=1;seed.Text=initial.ToString("X16");
     GenerateDs();
     if(Selected<0&&table.RowCount==1){table.CurrentCell=table[0,0];SelectTarget();}
     RefreshDs();
     if(Selected<0||!BwChoice||!run.Enabled||data[Selected]!=frame||Distance(DsGoal())!=0)
      throw new IOException("No live target: "+summary.Text+" "+live.Text+" "+guide.Text+" "+status.Text);
     Console.WriteLine("Target {0} {1:X16} {2} {3:X8}",StaticSceneKey(),initial,frame,data[Selected+1]);
     using(var memory=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+child.Id))
     using(ticks=memory.CreateViewAccessor()){
      TapLab(7);Frames(25);Rejected("No cursor");
      TapLab(6);Frames(25);
      if(!ds.Read()||Distance(DsGoal())!=0)throw new IOException("PID frame changed");
      SubmitDs();
      for(int i=0;checkingChoice&&i<150;i++)Pump(10);
      if(!Working)throw new IOException("No confirmation: "+status.Text);
      File.WriteAllText(Path.Combine(dir,"confirmed"),"A");
      var timer=Stopwatch.StartNew();
      while(Working&&timer.ElapsedMilliseconds<30000){Pump(45);PollDs();}
      if(Working||status.Text!=VerifiedText)throw new IOException("No verified pickup: "+status.Text);
      Pump(320);PollDs();var cursor=ticks.ReadUInt64(8);Pump(550);PollDs();
      if(status.Text!=VerifiedText||run.Enabled||ticks.ReadUInt64(8)!=cursor||File.Exists(pilot.Home.DsChannel+".pause"))
       throw new IOException("Verification or pause did not persist");
      Console.WriteLine("Pickup: {0} {1}",status.Text,ds.Members[2]);
      Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
     }
    }finally{ds.Child=null;}
   }
  }
  internal void LabRun(string dir,uint delay,int slot,uint advances,bool panelOnly,bool starter5,bool shinyJohto,bool gift4){
   dsTimer.Stop();dsFollow.Checked=false;
   ShowInTaskbar=Steps.ShowInTaskbar=false;
   // Create the native controls for the message loop without showing either form.
   // PerformClick skips controls whose parent is hidden.
   if(Handle==IntPtr.Zero||Steps.Handle==IntPtr.Zero||table.Handle==IntPtr.Zero)
    throw new InvalidOperationException("Could not initialize hidden controls");
   foreach(Control c in Controls)if(c.Text==UI.T("生成器","Generator")&&c is Button)
    typeof(Button).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,new object[]{EventArgs.Empty});
   if(reverse)throw new Exception("Generator not active");
   if(starter5){StarterTest5(dir,checked((int)delay),slot,advances);return;}
   DateTime targetTime=new DateTime(2026,1,1,10,0,6);
   if(shinyJohto){
    if(code!="IPGJ"||ds.Revision!=0||slot<0||slot>2||advances!=slot*4)throw new IOException("Wrong shiny fixture");
    delay=new uint[]{2323,1809,1783}[slot];
    targetTime=new DateTime(2026,1,1,10,0,new[]{12,54,24}[slot]);
    Console.WriteLine("Shiny fixture IPGJ {0:yyyy-MM-dd HH:mm:ss}",targetTime);
   }
   bool eggPid=gift4&&slot==490&&Environment.GetEnvironmentVariable("PRP_MANAPHY_EGG")=="1";
   if(eggPid){
    targetTime=new DateTime(2026,1,1,10,0,ds.Version>=3?(delay%2==0?32:38):ds.Version==2?5:code.EndsWith("J")?38:4);
    Console.WriteLine("Egg fixture {0:yyyy-MM-dd HH:mm:ss}",targetTime);
   }
   if(gift4&&slot==479)targetTime=targetTime.AddHours(11);
   if(gift4&&slot==425)targetTime=targetTime.AddDays(1);
   uint targetSeed=DsTrainer.Seed(targetTime,delay);
   if(gift4){
    plannedTrainer=ds.Version>=3?1005140965u:ds.Version==2?2828964919u:(15168u<<16)|59476u;
    terrain.SelectedIndex=categories.IndexOf(Environment.GetEnvironmentVariable("PRP_CELADON")=="1"||slot==63||slot==23||slot==27||slot==147?3u:slot==490?6u:SinnohRoamer4(7,(uint)slot)?7u:EventCry4(6,(uint)slot)?6u:LegendCry4((uint)slot)?5u:slot==425||slot==479||slot==442?4u:ds.Version>=3||slot==175||slot==133||slot==440||slot==447||slot==137?2u:1u);
   }
   species.SelectedIndex=eggPid?templates.IndexOf(1u):gift4&&slot==487?templates.IndexOf(Environment.GetEnvironmentVariable("PRP_ORIGIN")=="1"?15u:ds.Version==2?14u:13u):gift4?dex.IndexOf((uint)slot):ds.Version>=3?dex.IndexOf((uint)(152+slot*3)):slot;
   if(species.SelectedIndex<0)throw new Exception("Missing starter for this game");
   seed.Text=targetSeed.ToString("X8");first.Value=advances;count.Value=1;
   GenerateDs();
   if(Selected<0&&table.RowCount==1){table.CurrentCell=table[0,0];SelectTarget();}
   if(Selected<0)throw new Exception("No target "+summary.Text);
   if(eggPid&&ShinyType(data[Selected+1],plannedTrainer.Value)==0)throw new IOException("Expected shiny egg PID");
   if(shinyJohto&&ShinyType(data[Selected+1],3050217609u)==0)throw new IOException("Expected a shiny starter");
   PlanContinue4(targetSeed,targetTime,delay);
   if(IsWindowVisible(Handle)||IsWindowVisible(Steps.Handle)||ShowInTaskbar||Steps.ShowInTaskbar||Alerts()!="00000")
    throw new InvalidOperationException("Unexpected visible panel or enabled alerts");
   string channel=pilot.Home.DsChannel;
   if(panelOnly){
    if(Machine4){
     labChangeMode(true);
     if(first.Enabled||count.Enabled||first.Value!=slot*4||count.Value!=1||
        johtoMode4.Bounds.IntersectsWith(count.Bounds)||johtoMode4.Bounds.IntersectsWith(generate.Bounds))
      throw new IOException("Johto direct range or layout");
     johtoMode4.SelectedIndex=1;
     if(!first.Enabled||!count.Enabled||first.Value!=slot*4+1||count.Value!=1000)
      throw new IOException("Johto NPC range");
     count.Value=88;
     labChangeMode(false);
     if(!first.Enabled||!count.Enabled||count.Value!=1||first.Value!=advances)
      throw new IOException("Generator range lost");
     labChangeMode(true);
     if(count.Value!=88)throw new IOException("NPC range lost");
     johtoMode4.SelectedIndex=0;
     if(first.Value!=slot*4||count.Value!=1)throw new IOException("Direct range lost");
     labChangeMode(false);
     Console.WriteLine("Verified both Johto search modes and generator restore.");
    }
    // Check the signal separately from a real hit. No route log is certified here.
    fieldSound.Hit(this,code,channel);
    if(File.ReadAllText(channel+".pause")!="1")throw new IOException("Missing pause request");
    File.Delete(channel+".pause");
    Console.WriteLine("Hidden generator and pause signal ready. No emulator started.");
    return;
   }
   var start=new ProcessStartInfo(Path.Combine(dir,"melonDS.exe"),"\""+ds.Path+"\""){
    WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
    RedirectStandardOutput=true,RedirectStandardError=true
   };
   foreach(string name in new System.Collections.ArrayList(start.EnvironmentVariables.Keys))
    if(name.StartsWith("PRP_",StringComparison.OrdinalIgnoreCase))start.EnvironmentVariables.Remove(name);
   start.EnvironmentVariables["SDL_AUDIODRIVER"]="dummy";
   start.EnvironmentVariables["SDL_AUDIO_DRIVER"]="dummy";
   start.EnvironmentVariables["PRP_NDS_LAB"]="1";
   start.EnvironmentVariables["PRP_DS_SESSION"]=channel;
   start.EnvironmentVariables["PRP_SHOT_PATH"]=channel;
   start.EnvironmentVariables["PRP_SHOT"]="F12";
   start.EnvironmentVariables["PRP_BOOT_CLOCK"]=dsClock.Value.ToString("yyyy-MM-ddTHH:mm:ss");
   start.EnvironmentVariables["PRP_ID_DELAY"]=DsTrainer.DelayAddress(ds.Reader,code,false).ToString();
   if(code=="APAJ"||code=="ADAJ")start.EnvironmentVariables["PRP_ID_DELAY_ORIGINAL"]=DsTrainer.DelayAddress(ds.Reader,code,true).ToString();
   Console.WriteLine("{0} {1} Delay {2} desired PID {3:X8} frame {4}",code,seed.Text,delay,data[Selected+1],advances);
   using(var job=LabJob())
   using(var child=Process.Start(start)){
    try{
     if(!AssignProcessToJobObject(job,child.Handle))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
     child.PriorityClass=ProcessPriorityClass.BelowNormal;
     child.BeginOutputReadLine();child.BeginErrorReadLine();
     BindSession(child);
     continue4.Boot();LockDs(true);
     var watch=Stopwatch.StartNew();string last="";
     uint lastSnapshot=0;
     while(Working&&watch.Elapsed.TotalSeconds<70){
      PollDs();
      if(ds.Version==2&&continue4.Booting&&continue4.Current>=lastSnapshot+100&&continue4.Current+100<delay){
       lastSnapshot=continue4.Current;
       var lower=new byte[UpperPixels*4];
       var task=ReadUpper(ds.Child,lower);
       while(!task.IsCompleted)Pump(2);
       if(task.Result!=null){
        Snapshot(task.Result,(int)lastSnapshot);
        var pixels=new int[UpperPixels];Buffer.BlockCopy(lower,0,pixels,0,lower.Length);
        Snapshot(pixels,100000+(int)lastSnapshot);
       }
      }
      if(status.Text!=last){
       last=status.Text;Console.WriteLine("{0} {1} phase={2} {3}",watch.ElapsedMilliseconds,continue4.Current,continue4.Phase,last);
       if(continue4.Current>540&&(!Working||continue4.Current+300<delay))Snapshot(ScreenNow(),(int)continue4.Current);
      }
      Pump(dsTimer.Interval);
     }
     Console.WriteLine("Boot: {0} {1} {2:X8}",continue4.Result,continue4.Current,ds.Seed);
     if(!continue4.Matched)throw new Exception("Not matched");
     using(var memory=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+ds.Child.Id))
     using(ticks=memory.CreateViewAccessor()){
      try{
       Turbo(true);Frames(240);Turbo(false);Frames(8);
       ds.Read();RefreshDs();
       Console.WriteLine("Field seed {0:X8} remaining {1} {2}",ds.Seed,Distance(DsGoal()),live.Text);
       if(gift4&&(slot==425||slot==479||slot==442||SinnohRoamer4(7,(uint)slot)||EventCry4(6,(uint)slot)||LegendCry4((uint)slot)))CheckCryBattle4();
       else if(gift4)CheckGift4(slot);
       else if(ds.Version>=3)Johto(slot);
       else if(ds.Version==2)Platinum(slot);
       else Lake(slot);
      }finally{if(fastLab)Turbo(false);}
     }
    }finally{
     try{if(continue4!=null)continue4.Dispose();}
     finally{
      ds.Child=null;
      if(!child.HasExited){
       child.Kill();
       if(!child.WaitForExit(5000))throw new TimeoutException("Lab emulator still running");
      }
     }
    }
   }
  }
 }
}
#endif
