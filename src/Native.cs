using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

public partial class Pilot {
 // mGBA GBASavedataRTCWrite appends a 16-byte clock record to Flash1M.
 const int EmeraldFlashSize=128*1024;
 const int EmeraldRtcSize=EmeraldFlashSize+16;
 // Mirror mGBA GBASavedataRTCRead and _rtcUpdateClock: the cartridge
 // subtracts lastLatch - local RTC time even when a fake epoch is set.
 internal static long RsLaunchMillis(DateTime clock,string path){
  long epoch=new DateTimeOffset(clock).ToUnixTimeMilliseconds();
  if(!File.Exists(path))return epoch;
  using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){
   if(file.Length!=EmeraldRtcSize)return epoch;
   file.Position=EmeraldFlashSize;
   var record=new BinaryReader(file).ReadBytes(16);
   if(record.Length!=16)return epoch;
   Func<int,int> bcd=i=>10*(record[i]>>4)+(record[i]&15);
   long latch=BitConverter.ToInt64(record,8);
   if(latch<=0||latch>253402300799L)return epoch;
   try{
    var saved=new DateTime(2000+bcd(0),bcd(1),bcd(2),bcd(4),bcd(5),bcd(6),DateTimeKind.Local);
    return epoch+1000L*(latch-new DateTimeOffset(saved).ToUnixTimeSeconds());
   }catch(ArgumentOutOfRangeException){return epoch;}
  }
 }
 internal static bool EmeraldSaveSize(long size){return size==EmeraldFlashSize||size==EmeraldRtcSize;}
 internal Process native;
 internal bool NativeRunning{get{return native!=null&&!native.HasExited;}}
 internal string bridgeDir;
 readonly Timer bridgeTimer=new Timer{Interval=75};
 readonly Label telemetry=new Label{AutoSize=false};
 uint nativeFrame,nativeAdvances,emeraldOrigin;
 ushort? paintingTimer;
 uint GbaOrigin{get{return EmeraldGenerator?emeraldOrigin:AdvanceSeed(data[0],unchecked(0u-nativeAdvances));}}
 uint GbaAdvances{get{return EmeraldGenerator?idDistance(emeraldOrigin,data[0]):nativeAdvances;}}
 bool EmeraldGenerator{get{return romCode!=null&&romCode.StartsWith("BPE");}}
 void ReadEmeraldOrigin(string[] report){
  paintingTimer=null;
  if(!EmeraldGenerator)return;
  string line=Array.Find(report,s=>s.StartsWith("emerald-seed "));
  if(line==null)return;
  string[] parts=line.Split(' ');
  uint origin;ushort timer;
  if(parts.Length==3&&uint.TryParse(parts[1],out origin)&&ushort.TryParse(parts[2],out timer)){
   emeraldOrigin=origin;paintingTimer=timer;
  }
 }
 bool waitingReply,nativeJapanese;
 DateTime lastReport;
 // mGBA publishes no new frames while paused. A newly opened egg window
 // still needs the current snapshot, without replaying automation events.
 string[] latestGbaReport;
 void SyncNursery(FieldWindow field){
  if(!field.Eggs||latestGbaReport==null)return;
  var report=latestGbaReport;
  field.NurseryPid=null;field.NurseryTimer=null;
  field.NurseryParents=Array.Find(report,line=>line.StartsWith("parents "));
  field.NurserySteps=-1;
  string egg=Array.Find(report,line=>line.StartsWith("egg "));
  if(egg!=null){
   string[] parts=egg.Split();
   uint timer;
   if(parts.Length==5&&uint.TryParse(parts[4],out timer))field.NurseryTimer=timer;
   int steps;
   if(parts.Length>=4&&int.TryParse(parts[2],out steps))field.NurserySteps=steps;
   if(parts.Length>=4&&parts[1]=="1")field.NurseryPid=parts[3];
  }
 }
 internal void NativeGame(string path,int mode){
  if(!NativeRunning){
   SetStaticRom(path);
   emeraldOrigin=0;paintingTimer=null;
   LoadIdGuide(romCode,romRevision);
   using(var stream=File.OpenRead(path)){stream.Position=175;nativeJapanese=stream.ReadByte()==74;}
   string exe=Resource(@"mGBA\mGBA.exe");
   if(!File.Exists(exe))throw new FileNotFoundException(UI.T("请使用包含 mGBA 的完整发布目录。","mGBA is missing."),exe);
   var batteryPath=Library.Battery(path,romCode);
   using(var saveLease=new Library.SaveLease(batteryPath,false)){
   var states=Library.PrepareStorage(path,romCode);
   if(File.Exists(batteryPath)){
    long length=new FileInfo(batteryPath).Length;
    if(!EmeraldSaveSize(length)&&!(RubySapphire&&length==131072))throw new InvalidDataException(UI.T("存档大小为 ","Save size ")+length+UI.T(" 字节。支持 128 KiB 或附带 16 字节 RTC 的存档。\n"," bytes. Expected 128 KiB with optional 16-byte RTC.\n")+batteryPath);
    string backups=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","Backups");
    Directory.CreateDirectory(backups);
    File.Copy(batteryPath,Path.Combine(backups,Path.GetFileNameWithoutExtension(path)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".sav"));
   }
   bridgeDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","sessions",Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(bridgeDir);
   eggCheckpoint=Path.Combine(states,romCode+"-"+romRevision+"-egg-before.state");
   SyncAutoSound();
   var seedCache=Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(bridgeDir)),romCode+"-"+romRevision+"-seed-times.tsv");
   var script="local pilotSeedCache=[["+seedCache.Replace('\\','/')+"]]\nlocal pilotAlerts=true\nlocal pilotEggPath=[["+eggCheckpoint.Replace('\\','/')+"]]\n"+(Program.DebugMode?"local pilotDebug=true\n":"")+"local pilotDir=[["+bridgeDir.Replace('\\','/')+"/]]\n"+File.ReadAllText(Resource(@"scripts\emerald_native.lua"));
   File.WriteAllText(Path.Combine(bridgeDir,"Pilot.lua"),script,new UTF8Encoding(false));
   var launch=new ProcessStartInfo(exe,"\""+path+"\""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false};
   launch.Arguments="-C \"savegamePath="+Path.GetDirectoryName(batteryPath)+"\" -C \"screenshotPath="+Library.ShotFolder(romCode)+"\" -C \"savestatePath="+states+"\" "+launch.Arguments;
   launch.EnvironmentVariables["PRP_SESSION"]=bridgeDir;
   ConfigureShortcuts(launch);
   if(UI.English)launch.EnvironmentVariables["PRP_EN"]="1";
   launch.EnvironmentVariables["PRP_ID_ENABLED"]="1";
   if(!Frlg)launch.EnvironmentVariables["PRP_PKRS"]="1";
   if(RubySapphire&&LaunchClock.HasValue)
    launch.EnvironmentVariables["PRP_RTC_MS"]=RsLaunchMillis(LaunchClock.Value,batteryPath).ToString();
   ApplyKeyboard(Path.Combine(Path.GetDirectoryName(exe),"config.ini"),false);
   native=Process.Start(launch);
   saveLease.Track(native);
   }
   gameWindow=IntPtr.Zero;
   lastReport=DateTime.MinValue;latestGbaReport=null;showTidPause=tidWasPaused=waitingReply=false;
   loaded=busy=rsIdsReady=confirmedZero=false;Array.Clear(data,0,4);
   lastGameTid=null;
   bridgeTimer.Tick-=BridgeTick;bridgeTimer.Tick+=BridgeTick;bridgeTimer.Start();
   telemetry.Text=UI.T("正在连接 mGBA…","Connecting…");
   automation.Controls.Add(telemetry);
   telemetry.Font=new Font(Font.FontFamily,9);
   automation.MinimumSize=new Size(348,692);
   layoutIds();
   searchFast.Visible=false;
   modeLabel.Text=UI.T("正在连接…","Connecting…");
   string doneKey=nativeJapanese?"おわる":romCode.EndsWith("I")?"FINE":romCode.EndsWith("S")?"FIN":"OK";
   nameHint.Text=String.Format(UI.T("输入名字，光标停在 {0}\n然后点击生成 TID","Enter a name and highlight {0}.\nClick Generate TID."),doneKey);
   dialogHint.Text=UI.T("请停在博士的最后一句\n然后点击生成 SID","Stop at the last prompt.\nClick Generate SID.");
   if(sidGuide.Image!=null)dialogHint.Text=UI.T("对照图示停在这句，勿按 A\n点击生成 SID","Stop as shown. Do not press A.\nClick Generate SID.");
   else if(Frlg)dialogHint.Text=UI.T("停在大木博士的最后一句\n然后点击生成 SID","Stop at Oak’s last prompt.\nClick Generate SID.");
   progress.Text=UI.T("正在启动","Starting ")+Library.GameName(romCode.Substring(0,3));
   status.Text=UI.T("连接后将自动显示游戏帧和 Seed。","Waiting for game");
   RefreshButtons();
  }
  if(mode==21||mode==22)OpenBattle(mode==22);
  else if(mode==1)OpenPair();else if(mode==4)OpenStarter();
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool GetWindowRect(IntPtr hwnd,out Rectangle rect);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool IsIconic(IntPtr hwnd);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool IsZoomed(IntPtr hwnd);
 IntPtr gameWindow;
 bool draggingNative;

 void OpenPair(){if(seedSearch!=null||FieldBusy||PairBusy)return;HideField();if(RubySapphire){Home.RubyPairs(staticPath);return;}if(starterActive){OpenStarter();return;}if(starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Hide();if(staticTools!=null&&!staticTools.IsDisposed)staticTools.Hide();ShowCalc();ShowTools();calculator.Activate();}
 static Rectangle BoundsOf(IntPtr h,bool visible){
  Edges r;
  if(visible?DwmGetWindowAttribute(h,9,out r,16)!=0:!GetWindowRect(h,out r))return Rectangle.Empty;
  return Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
 }
 static void FitVisible(IntPtr h,Rectangle goal){
  var a=BoundsOf(h,true);var b=BoundsOf(h,false);
  if(a.IsEmpty||b.IsEmpty||a==goal)return;
  SetWindowPos(h,IntPtr.Zero,b.Left+goal.Left-a.Left,b.Top+goal.Top-a.Top,
    b.Width+goal.Width-a.Width,b.Height+goal.Height-a.Height,0x14);
 }
 static void MoveVisible(IntPtr h,int x,int y){
  var frame=BoundsOf(h,true);if(frame.IsEmpty||(frame.X==x&&frame.Y==y))return;
  var outer=BoundsOf(h,false);
  SetWindowPos(h,IntPtr.Zero,outer.X+x-frame.X,outer.Y+y-frame.Y,0,0,0x15);
 }
 void AlignNative(){
  if(!linked.Checked||draggingNative||arranging)return;
  var group=Group();var h=gameWindow;
  if(h==IntPtr.Zero||group.Length==0||IsIconic(h)||IsZoomed(h))return;
  var dpi=SetThreadDpiAwarenessContext(new IntPtr(-4));
  try{
   var a=BoundsOf(h,true);if(a.Width<150)return;
   var f=group[0];
   double scale=Math.Round((double)BoundsOf(f.Handle,false).Width/f.Width,2);
   if(scale<0.8||scale>4)return;
   var area=Screen.FromHandle(h).WorkingArea;
   int tools=0,height=a.Height;
   foreach(var tool in group){
    var bounds=BoundsOf(tool.Handle,true);
    tools+=bounds.Width;height=Math.Max(height,bounds.Height);
   }
   if(tools+a.Width>area.Width&&Array.IndexOf(group,starterWindow)>=0){
    int before=BoundsOf(starterWindow.Handle,true).Width;
    var cut=(int)Math.Ceiling((tools+a.Width-area.Width)/scale);
    var physical=SetThreadDpiAwarenessContext(dpi);
    try{
     if(starterWindow.Width>starterWindow.MinimumSize.Width)
      starterWindow.Width=Math.Max(starterWindow.MinimumSize.Width,starterWindow.Width-cut);
    }finally{SetThreadDpiAwarenessContext(physical);}
    tools+=BoundsOf(starterWindow.Handle,true).Width-before;
   }
   int x=Math.Max(area.Left,Math.Min(a.Left,area.Right-a.Width-tools));
   int y=Math.Max(area.Top,Math.Min(a.Top,area.Bottom-height));
   MoveVisible(h,x,y);
   x+=a.Width;
   foreach(var tool in group){
    var bounds=BoundsOf(tool.Handle,true);
    MoveVisible(tool.Handle,x,y);
    x+=bounds.Width;
   }
  }finally{SetThreadDpiAwarenessContext(dpi);}
 }
 [DllImport("user32.dll",EntryPoint="GetForegroundWindow")]
 static extern IntPtr ActiveGameWindow();
 [DllImport("user32.dll",EntryPoint="ShowWindowAsync")]
 static extern bool RevealTool(IntPtr hwnd,int mode);
 // A visible tool can join an already active group or recreate its HWND
 // when ShowInTaskbar changes. Track the actual windows, not just activation.
 sealed class FocusGroup {
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint command);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
  long nextCheck;
  // Fast Alt+Tab round trips can happen entirely between two bridge ticks.
  bool Covered(IntPtr game){
   long now=System.Diagnostics.Stopwatch.GetTimestamp();
   if(now<nextCheck)return false;
   nextCheck=now+System.Diagnostics.Stopwatch.Frequency/3;
   foreach(var tool in handles){
    if(tool==IntPtr.Zero)continue;
    var above=tool;
    bool blocked=false;
    for(int i=0;i<64;i++){
     above=GetWindow(above,3); // GW_HWNDPREV
     if(above==game&&blocked)return true;
     if(above==game||above==IntPtr.Zero)break;
     if(Array.IndexOf(handles,above)>=0||!IsWindowVisible(above)||IsIconic(above))continue;
     if(GetWindow(above,4)==IntPtr.Zero)blocked=true; // skip owned popups
    }
   }
   return false;
  }
  IntPtr gameHandle,foreground;
  IntPtr[] last=new IntPtr[0],handles=new IntPtr[0];
  internal void Reset(){foreground=IntPtr.Zero;}
  internal bool NeedsSync(IntPtr game,IntPtr current,IntPtr[] windows){
   if(game==IntPtr.Zero||current==IntPtr.Zero||
      current!=game&&Array.IndexOf(windows,current)<0){Reset();return false;}
   if(gameHandle==game&&foreground==current&&last.Length==windows.Length){
    int i=0;
    while(i<last.Length&&last[i]==windows[i])i++;
    if(i==last.Length)return false;
   }
   gameHandle=game;foreground=current;
   if(last.Length!=windows.Length)last=new IntPtr[windows.Length];
   Array.Copy(windows,last,windows.Length);
   return true;
  }
  internal void Sync(IntPtr game,params Form[] tools){
   if(handles.Length!=tools.Length)handles=new IntPtr[tools.Length];
   for(int i=0;i<tools.Length;i++){
    var tool=tools[i];
    handles[i]=tool!=null&&!tool.IsDisposed&&tool.Visible&&tool.IsHandleCreated?tool.Handle:IntPtr.Zero;
   }
   var current=ActiveGameWindow();
   if(!NeedsSync(game,current,handles)&&(game==IntPtr.Zero||current!=game||!Covered(game)))return;
   // Keep keyboard focus and the active window in front. Never use TOPMOST.
   for(int i=-1;i<handles.Length;i++){
    var window=i<0?game:handles[i];
    if(window==IntPtr.Zero||window==current)continue;
    if(IsIconic(window))RevealTool(window,4);
    if(ActiveGameWindow()!=current||!SetWindowPos(window,current,0,0,0,0,0x13)){Reset();break;}
   }
  }
 }
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]
 static extern int WindowStyle(IntPtr window,int index);
 // Process.MainWindowHandle can temporarily resolve to a Qt menu.
 internal static bool DockableWindow(IntPtr window){
  const int caption=0x00c00000,toolWindow=0x80,noActivate=0x08000000;
  return window!=IntPtr.Zero&&(WindowStyle(window,-16)&caption)==caption&&
   (WindowStyle(window,-20)&(toolWindow|noActivate))==0;
 }
 internal sealed class ToolGroup {
  readonly FocusGroup focus=new FocusGroup();
  bool minimized;
  Rectangle gameRect,calcRect,toolRect;
  public void Plan(Form calc,Form tools,bool linked){
   if(calc.Visible&&!calc.ShowInTaskbar)Update(IntPtr.Zero,calc,tools,false);
   if(!linked||!calc.Visible||!tools.Visible||calc.WindowState!=FormWindowState.Normal||tools.WindowState!=FormWindowState.Normal)return;
   var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
   try{
    var b=BoundsOf(calc.Handle,true);var c=BoundsOf(tools.Handle,true);
    if(b.IsEmpty||c.IsEmpty||b==calcRect&&c==toolRect)return;
    var area=Screen.FromHandle(calc.Handle).WorkingArea;
    int left=b.Left,top=b.Top;
    if(b==calcRect&&!toolRect.IsEmpty){left=c.Left-b.Width;top=c.Top;}
    left=Math.Max(area.Left,Math.Min(left,area.Right-b.Width-c.Width));
    top=Math.Max(area.Top,Math.Min(top,area.Bottom-Math.Max(b.Height,c.Height)));
    MoveVisible(calc.Handle,left,top);MoveVisible(tools.Handle,left+b.Width,top);
    calcRect=BoundsOf(calc.Handle,true);toolRect=BoundsOf(tools.Handle,true);
   }finally{SetThreadDpiAwarenessContext(old);}
  }
  public void Update(IntPtr h,Form calc,Form tools,bool linked,bool arrange=true){
   if(!calc.Visible){focus.Reset();return;}
   if(linked&&h!=IntPtr.Zero&&!DockableWindow(h))return;
   bool standalone=!linked||h==IntPtr.Zero;
   if(calc.ShowInTaskbar!=standalone){
    calc.ShowInTaskbar=standalone;
    calc.MinimizeBox=standalone;
   }
   if(tools!=null&&!tools.IsDisposed&&tools.ShowInTaskbar)tools.ShowInTaskbar=false;
   if(standalone){gameRect=Rectangle.Empty;focus.Reset();return;}
   if(IsIconic(h)){
    if(minimized&&(calc.ContainsFocus||tools!=null&&tools.ContainsFocus)){
     RevealTool(h,4);minimized=false;return;
    }
    if(!minimized){RevealTool(calc.Handle,6);minimized=true;}
    focus.Reset();return;
   }
   if(minimized){RevealTool(calc.Handle,4);minimized=false;}
   focus.Sync(h,calc,tools);
   if(!arrange||IsZoomed(h)||calc.WindowState!=FormWindowState.Normal)return;
   var old=SetThreadDpiAwarenessContext(new IntPtr(-4));
   try{
    var a=BoundsOf(h,true);var b=BoundsOf(calc.Handle,true);
    var c=tools==null||!tools.Visible?Rectangle.Empty:BoundsOf(tools.Handle,true);
    if(a.IsEmpty||b.IsEmpty||a==gameRect&&b==calcRect&&c==toolRect)return;
    var area=Screen.FromHandle(h).WorkingArea;
    int x=a.Left,y=a.Top;
    if(a==gameRect&&b.Size==calcRect.Size&&c.Size==toolRect.Size){
     var now=b!=calcRect?b:c;var before=b!=calcRect?calcRect:toolRect;
     x+=now.Left-before.Left;y+=now.Top-before.Top;
    }
    int available=area.Width-b.Width-c.Width;
    // Keep both tool panes usable when the emulator can fit beside them.
    // Read back the actual frame because Qt enforces its own minimum size.
    if(a.Width>available&&available>=320&&(WindowStyle(h,-16)&0x40000)!=0){
     FitVisible(h,new Rectangle(a.Left,a.Top,available,a.Height));
     var resized=BoundsOf(h,true);
     if(resized.IsEmpty)return;
     a=resized;
    }
    int width=a.Width+b.Width+c.Width;
    int height=Math.Max(a.Height,Math.Max(b.Height,c.Height));
    bool wrap=width>area.Width&&a.Height+Math.Max(b.Height,c.Height)<=area.Height;
    if(wrap){width=Math.Max(a.Width,b.Width+c.Width);height=a.Height+Math.Max(b.Height,c.Height);}
    if(width<=area.Width)x=Math.Max(area.Left,Math.Min(x,area.Right-width));
    else if(gameRect.IsEmpty)x=area.Left;
    y=Math.Max(area.Top,Math.Min(y,area.Bottom-height));
    MoveVisible(h,x,y);
    var anchor=BoundsOf(h,true);
    int top=wrap?anchor.Bottom:anchor.Top;
    MoveVisible(calc.Handle,wrap?anchor.Left:anchor.Right,top);
    if(!c.IsEmpty)MoveVisible(tools.Handle,BoundsOf(calc.Handle,true).Right,top);
    gameRect=anchor;calcRect=BoundsOf(calc.Handle,true);
    toolRect=c.IsEmpty?c:BoundsOf(tools.Handle,true);
   }finally{SetThreadDpiAwarenessContext(old);}
  }
 }
 readonly FocusGroup frontGame=new FocusGroup();
 internal static void JoinEdges(IntPtr h,Form first,Form next){
  if(!DockableWindow(h))return;
  var dpi=SetThreadDpiAwarenessContext(new IntPtr(-4));
  try{
   var frame=BoundsOf(h,true);if(frame.IsEmpty)return;
   MoveVisible(first.Handle,frame.Right,frame.Top);
   if(next!=null)MoveVisible(next.Handle,BoundsOf(first.Handle,true).Right,frame.Top);
  }finally{SetThreadDpiAwarenessContext(dpi);}
 }
 // Qt serializes WId as qulonglong. A sign-extended HWND can exceed Int64.MaxValue.
 static IntPtr ParseGameWindow(string value){
  ulong bits;
  long signed;
  if(!ulong.TryParse(value,out bits)){
   if(!long.TryParse(value,out signed))return IntPtr.Zero;
   bits=unchecked((ulong)signed);
  }
  return IntPtr.Size==8?new IntPtr(unchecked((long)bits)):new IntPtr(unchecked((int)bits));
 }
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint processId);
 bool IsGameWindow(IntPtr handle){
  uint pid;
  return handle!=IntPtr.Zero&&GetWindowThreadProcessId(handle,out pid)!=0&&pid==native.Id;
 }
 void LocateGameWindow(){
  if(!NativeRunning||IsGameWindow(gameWindow))return;
  gameWindow=IntPtr.Zero;
  string file=Path.Combine(bridgeDir,"window");
  if(File.Exists(file)){
   var reported=ParseGameWindow(File.ReadAllText(file));
   if(IsGameWindow(reported)){gameWindow=reported;return;}
  }
  native.Refresh();
  var main=native.MainWindowHandle;
  if(IsGameWindow(main)&&DockableWindow(main))gameWindow=main;
 }
 void NativeEvents(){
  LocateGameWindow();
  string file;
  linked.Checked=!File.Exists(Path.Combine(bridgeDir,"detached"));
  if(!linked.Checked)frontGame.Reset();
  else frontGame.Sync(gameWindow,this,calculator,automation,starterWindow,staticTools,pairs,pairs==null?null:pairs.Steps,field,field==null?null:field.Steps,battle,battle==null?null:battle.Steps,trackerHost);
  file=Path.Combine(bridgeDir,"tracker");
  if(File.Exists(file)){
   File.Delete(file);
   ShowTracker();
  }
  foreach(var name in new[]{"capture","pokerus"}){
   file=Path.Combine(bridgeDir,name);
   if(File.Exists(file)){File.Delete(file);OpenBattle(name=="pokerus");}
  }
  foreach(var name in new[]{"wild","egg"}){
   file=Path.Combine(bridgeDir,name);
   if(File.Exists(file)){File.Delete(file);OpenField(name=="egg");}
  }
  file=Path.Combine(bridgeDir,"static");
  if(File.Exists(file)){File.Delete(file);OpenStarter();}
  file=Path.Combine(bridgeDir,"calculator");
  if(File.Exists(file)){File.Delete(file);OpenPair();}
  file=Path.Combine(bridgeDir,"error");
  if(File.Exists(file)){File.Delete(file);progress.Text=UI.T("脚本加载失败","Script failed");telemetry.Text=UI.T("请检查脚本目录","Check script folder");}
 }
 delegate int StopLane();
 delegate void TidTrace(int frame,ulong cycles,int timer,int pcm,int sample,int actual,int latency);
 [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int tidSearchLane(byte[] rom,int length,byte[] initial,int size,int target,int lane,int stride,int limit,StopLane stop,[MarshalAs(UnmanagedType.I1)] bool predict,TidTrace trace);
 [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int frlgSeedLane(byte[] rom,int length,byte[] initial,int size,byte[] mask,int maskSize,int lane,int stride,int limit,StopLane stop);
 [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int frlgPredictSeedLane(byte[] rom,int length,byte[] initial,int size,byte[] mask,int maskSize,int lane,int stride,int limit,StopLane stop);
 RsStep seedSearch;
 string seedNotice;
 System.Threading.CancellationTokenSource tidStop;
 int tidJob;
 void StopWorkers(){
  if(tidStop!=null){tidStop.Cancel();tidStop=null;}
 }
 async void StartWorkers(int job,int target,string romPath,string dir,byte[] origins=null){
  StopWorkers();
  var cancel=tidStop=new System.Threading.CancellationTokenSource();
  string file=Path.Combine(dir,(origins==null?"tid-":"seed-")+job);
  try{
   for(int i=0;(origins!=null||i<250)&&!File.Exists(file);i++)await Task.Delay(20,cancel.Token);
   if(!File.Exists(file)||cancel.IsCancellationRequested)return;
   byte[] state=File.ReadAllBytes(file);File.Delete(file);
   byte[] rom=await Task.Run(()=>File.ReadAllBytes(romPath),cancel.Token);
   int workers=Math.Min(6,Math.Max(1,Environment.ProcessorCount/2-1));
   int winner=-1;
   StopLane stop=()=>cancel.IsCancellationRequested||System.Threading.Volatile.Read(ref winner)>=0?1:0;
   // The extra worker can skip unlikely frames. All original lanes still
   // cover their complete ranges, even if the timer is unavailable.
   int predictors=origins==null?0:Math.Max(1,workers-2);
   workers=Math.Max(1,workers-predictors);
   var tasks=new Task[origins==null?workers+1:workers+predictors];
   for(int i=0;i<predictors;i++){
    int index=i;
    tasks[workers+i]=Task.Run(()=>{
     try{
      int frame=frlgPredictSeedLane(rom,rom.Length,state,state.Length,origins,origins.Length,index,predictors,300000,stop);
      if(frame>=0)System.Threading.Interlocked.CompareExchange(ref winner,frame,-1);
     }catch(EntryPointNotFoundException){}
    },cancel.Token);
   }
   if(origins==null)tasks[workers]=Task.Run(()=>{
    StreamWriter log=null;
    TidTrace trace=null;
    bool failed=false;
    if(Program.DebugMode){
     try{
      log=new StreamWriter(file+".tsv",false,Encoding.ASCII);
      log.WriteLine("WaitFrames\tCycles\tTimer1\tPCM\tSample\tTID\tOffset\tLatency\tTarget");
      trace=(wait,cycles,timer,pcm,sample,actual,latency)=>{
       if(failed)return;
       try{
        log.WriteLine("{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8}",wait,cycles,timer,pcm,sample,actual,(actual-timer)&65535,latency,target);
        if(sample!=0||actual==target)log.Flush();
       }catch(IOException){failed=true;}
      };
     }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    try{
     int frame=tidSearchLane(rom,rom.Length,state,state.Length,target,0,1,300000,stop,true,trace);
     if(frame>=0)System.Threading.Interlocked.CompareExchange(ref winner,frame,-1);
    }finally{if(log!=null)try{log.Dispose();}catch(IOException){}}
   },cancel.Token);
   for(int i=0;i<workers;i++){
    int index=i;
    tasks[i]=Task.Run(()=>{
     int frame=origins==null?tidSearchLane(rom,rom.Length,state,state.Length,target,index,workers,300000,stop,false,null):
      frlgSeedLane(rom,rom.Length,state,state.Length,origins,origins.Length,index,workers,300000,stop);
     if(frame>=0)System.Threading.Interlocked.CompareExchange(ref winner,frame,-1);
    },cancel.Token);
   }
   await Task.WhenAll(tasks);
   if(winner>=0&&!cancel.IsCancellationRequested)Atomic(file+".hit",Encoding.ASCII.GetBytes(winner.ToString()));
  }catch(OperationCanceledException){}catch(IOException){}catch(UnauthorizedAccessException){}
  catch(EntryPointNotFoundException){} // Older builds still run the foreground sweep.
 }
 void ClearNativeReadings(){
  seedNotice=null;
  if(seedSearch!=null)seedSearch.EndSeed(-3,0);
  if(battle!=null&&!battle.IsDisposed)battle.Dispose();
  CloseTracker();
  plan=null;
  StopWorkers();loaded=busy=rsIdsReady=confirmedZero=waitingReply=false;
  showTidPause=false;lastGameTid=null;selectedFrame=null;nativeFrame=0;lastReport=DateTime.MinValue;latestGbaReport=null;
  Array.Clear(data,0,data.Length);savedTrainer=null;
  if(!NativeRunning&&!String.IsNullOrEmpty(staticPath))LoadBattery();
  if(field!=null&&!field.IsDisposed)field.RefreshGame();
  if(calculator!=null&&!calculator.IsDisposed)calculator.Disconnect();
  progress.Text=modeLabel.Text=UI.T("未加载游戏","No game loaded");
  status.Text=telemetry.Text="";RefreshButtons();
 }
 // mGBA publishes this flag only after its audio callback has been silenced.
 string ResumeHint{get{return String.Format(UI.T("游戏已暂停，按 {0} 解除暂停，继续游戏","Paused. Press {0} to resume."),BindForm.DisplayKey(keys[11]));}}
 string DolphinWaitHint{get{return String.Format(UI.T("若游戏已暂停，请在 Dolphin 窗口按 {0} 解除暂停，自动操作将继续。","If paused, press {0} in Dolphin to resume automation."),BindForm.DisplayKey(keys[11]));}}
 string eggCheckpoint;
 string WaitForGame{get{return bridgeDir!=null&&File.Exists(Path.Combine(bridgeDir,"frame.paused"))?ResumeHint:UI.T("等待游戏响应","Waiting for game");}}
 Label pauseTarget;
 string beforePause;
 void ShowPauseState(){
  Label active=busy?status:starterActive?starterStatus:PairBusy?pairs.RunStatus:
   battle!=null&&!battle.IsDisposed&&battle.Working?battle.RunStatus:
   field!=null&&!field.IsDisposed&&field.Working?field.RunStatus:null;
  if(active!=null&&File.Exists(Path.Combine(bridgeDir,"frame.paused")))waitEstimate.Reset();
  if(active==null||!File.Exists(Path.Combine(bridgeDir,"frame.paused"))){
   if(pauseTarget!=null&&!pauseTarget.IsDisposed&&pauseTarget.Text==ResumeHint)pauseTarget.Text=beforePause;
   pauseTarget=null;return;
  }
  if(active!=pauseTarget||active.Text!=ResumeHint)beforePause=active.Text==ResumeHint?UI.T("运行中","Running"):active.Text;
  pauseTarget=active;active.Text=ResumeHint;
 }
 internal void SyncAutoSound(){
  if(bridgeDir==null||!Directory.Exists(bridgeDir))return;
  var file=Path.Combine(bridgeDir,"audible");
  if(Alerts().StartsWith("1"))File.Delete(file);else File.WriteAllText(file,"1");
 }
 int nativeAudio,requestedId,sidRetries;
 bool showTidPause,tidWasPaused;
 void ReadSidCalibration(long report,bool verified){
  if(report<=0||(report&65535)==0)return;
  uint offset=(uint)((report&65535)-1);
  long delta=(long)offset-sidDelay();
  if(offset>10000||(delta!=0&&setSidDelay(offset)==0))return;
  sidRetries=(int)(report>>16);
  if(delta!=0){
   loadingOffset=true;
   try{sidOffset.Value=offset;}finally{loadingOffset=false;}
   if(calculator!=null&&!calculator.IsDisposed)calculator.AdjustTiming(delta);
  }
  if(!verified||sidSetting==null)return;
  try{Atomic(sidSetting,Encoding.ASCII.GetBytes(offset.ToString()));}
  catch(IOException ex){status.Text=ex.Message;}
  catch(UnauthorizedAccessException ex){status.Text=ex.Message;}
 }
 string SidFailure(int stage){
  switch(stage){
   case -7:return UI.T("未读到 SID，请停在图中最后一句","No SID. Stop on the last prompt.");
   case -8:return UI.T("TID 不符，请重新读取游戏","TID changed. Read the game again.");
   case -9:return UI.T("已错过按键帧，请选更晚的目标","Too late. Choose a later frame.");
   case -10:return UI.T("无法确定偏移值，请核对目标帧","Cannot identify offset. Check the target.");
   case -11:return UI.T("重试 3 次未命中，请核对等待画面","Missed after 3 retries. Check the prompt.");
   case -2:return UI.T("已停止","Stopped");
   case -3:return UI.T("请检查模拟器状态","Check emulator state.");
   default:return UI.T("请核对等待画面和目标帧","Check the prompt and target frame.");
  }
 }
 long lastTries;
 string rateText="";
 readonly Stopwatch tryTimer=new Stopwatch();
 sealed class WaitEstimate {
  long previous=-1,at;
  double rate;
  public void Reset(){previous=-1;rate=0;}
  public string Sample(long left,long ms){
   long elapsed=ms-at;
   if(left>previous||elapsed>3000||elapsed<0){
    Reset();previous=left;at=ms;
   }else if(elapsed>=750){
    double current=(previous-left)*1000.0/elapsed;
    rate=rate==0?current:rate*0.75+current*0.25;
    if(previous==left)rate=0;
    previous=left;at=ms;
   }
   if(left==0)return "00:00";
   if(rate<=0)return "—";
   long seconds=(long)Math.Ceiling(left/rate);
   return (seconds>=3600?(seconds/3600).ToString()+":":"")+(seconds/60%60).ToString("D2")+":"+(seconds%60).ToString("D2");
  }
 }
 readonly WaitEstimate waitEstimate=new WaitEstimate();
 string TimedWait(long left){
  if(nativeAudio==2){waitEstimate.Reset();return NativeWait(left);}
  string eta=waitEstimate.Sample(left,(long)(System.Diagnostics.Stopwatch.GetTimestamp()*(1000.0/System.Diagnostics.Stopwatch.Frequency)));
  return UI.T("剩余 ","Remaining ")+left.ToString("N0")+UI.T(" 帧"," advances")+"\n"+
   UI.T("预计等待 ","Est. wait ")+eta+(nativeAudio==1?UI.T("    已静音","    Muted"):"");
 }
 string NativeWait(long left){
  if(nativeAudio==2)return UI.T("已暂停","Paused");
  return (nativeAudio==1?UI.T("已静音运行    ","Muted    "):"")+UI.T("剩余 ","Remaining ")+left.ToString("N0")+UI.T(" 帧"," advances");
 }
 void UpdateIdRunStatus(){
  if(!busy)return;
  if(nativeAudio==2){
   status.Text=UI.T("已暂停","Paused");tryTimer.Reset();rateText="";return;
  }
  if(lastReport!=DateTime.MinValue&&(DateTime.UtcNow-lastReport).TotalSeconds>2)
   status.Text=UI.T("等待游戏更新帧数","Waiting for frames");
  else if(!waitingReply){
   status.Text=nativeAudio==1?UI.T("已静音运行","Running muted"):UI.T("运行中","Running");
   if(requestedId==3&&sidRetries>0)
    status.Text+=String.Format(UI.T("    重试 {0}/3","    Retry {0}/3"),sidRetries);
  }
 }
 void ShowAttempts(long tries){
  if(!tryTimer.IsRunning||tries<lastTries){
   lastTries=tries;tryTimer.Restart();rateText="";
  }else if(tryTimer.ElapsedMilliseconds>=750){
   rateText=String.Format(UI.T("    {0:N0} 次/秒","    {0:N0}/s"),(tries-lastTries)/tryTimer.Elapsed.TotalSeconds);
   lastTries=tries;tryTimer.Restart();
  }
  progress.Text=String.Format(UI.T("已尝试 {0:N0} 次","{0:N0} attempts"),tries)+rateText;
 }
 void BridgeTick(object sender,EventArgs args){
  if(resumeRtc!=null&&DateTime.UtcNow>restartDeadline)resumeRtc=null;
  if(!NativeRunning){
   var restart=resumeRtc;resumeRtc=null;
   CloseTracker();
   if(restart==null)HideStaticSession();
   bridgeTimer.Stop();ClearNativeReadings();
   telemetry.Text=UI.T("mGBA 已退出","mGBA closed");native=null;Home.EndNative();if(restart!=null)restart();return;
  }
  if(File.Exists(Path.Combine(bridgeDir,"closed"))){
   if(loaded||busy){
    ClearNativeReadings();if(resumeRtc==null)HideStaticSession();
   }
   return;
  }
  try{NativeEvents();AlignNative();}catch(IOException){}
  string file=Path.Combine(bridgeDir,"frame");
  try{
   string hit=Path.Combine(bridgeDir,"hit");
   if(File.Exists(hit)){
    string reason=File.ReadAllText(hit);
    if(reason.Length!=0){
     File.Delete(hit);
     Library.NotifyHit(this,Library.GameName(romCode.Substring(0,3)),reason=="18");
    }
   }
   if(seedSearch!=null)seedSearch.PauseHint();
   if(showTidPause||busy||starterActive||FieldBusy||PairBusy){
    var signal=Path.Combine(bridgeDir,"muted");
    nativeAudio=File.Exists(signal)?(File.ReadAllText(signal)=="2"?2:1):0;
    if(showTidPause&&!busy){
     bool pausedNow=File.Exists(Path.Combine(bridgeDir,"frame.paused"));
     if(pausedNow&&!tidWasPaused){
      tidWasPaused=true;RefreshButtons();
      status.Text=ResumeHint;
     }else if(tidWasPaused&&!pausedNow){
      showTidPause=tidWasPaused=false;RefreshButtons();status.Text=requestedId==3?UI.T("可以继续游戏","Ready"):UI.T("请停在博士的最后一句","Stop at the final prompt.");
     }
    }
    UpdateIdRunStatus();
   }else nativeAudio=0;
   ShowPauseState();
   var time=File.GetLastWriteTimeUtc(file);
   if(time==lastReport||!File.Exists(file))return;
   var report=File.ReadAllLines(file);
   if(report.Length==0)return;
   var fields=report[0].Trim().Split(' ');
   if(fields.Length!=8)return;
   var x=Array.ConvertAll(fields,long.Parse);
   lastReport=time;
   nativeFrame=(uint)x[0];nativeAdvances=(uint)x[1];data[0]=(uint)x[2];
   // Title transitions temporarily overwrite the trainer block. Keep the
   // Continue identity for the selected encounter until the save reloads.
   if(seedSearch==null&&!(Frlg&&x[5]==24&&nativeAdvances<16))data[1]=(uint)x[4];
   if(seedSearch!=null){
    int phase=(int)x[5];
    if(phase==23){seedSearch.ProgressSeed(x[6],(uint)x[7]);return;}
    if(File.Exists(Path.Combine(bridgeDir,"tid-pending"))||File.Exists(Path.Combine(bridgeDir,"request")))return;
    if(phase!=24&&phase!=32&&phase>=0)return;
    if(EmeraldGenerator&&(phase==24||phase==32)&&x[7]>=0&&x[7]<=65535&&(data[0]==(uint)x[7]||phase==32&&idDistance((uint)x[7],data[0])<65536)){
     emeraldOrigin=(uint)x[7];paintingTimer=(ushort)x[7];
     if(x[6]>0&&x[6]<=240)try{
      Atomic(Path.Combine(root,"offsets",romCode+"-"+romRevision+"-painting.txt"),Encoding.ASCII.GetBytes(x[6].ToString()));
     }catch(IOException ex){status.Text=ex.Message;}catch(UnauthorizedAccessException ex){status.Text=ex.Message;}
    }
    seedSearch.EndSeed(phase,(uint)x[7]);
    if(phase==24)UpdateStaticLive(GbaAdvances,"");
    return;
   }
   if(seedNotice!=null&&(x[5]!=24||GbaAdvances>2)&&!(x[5]==32&&File.Exists(Path.Combine(bridgeDir,"frame.paused")))){
    if(starterStatus!=null&&starterStatus.Text==seedNotice)starterStatus.Text="";
    if(field!=null&&!field.IsDisposed&&field.RunStatus.Text==seedNotice)field.RunStatus.Text="";
    seedNotice=null;
   }
   if(paintingTrip&&towerSegment==0&&!starterActive&&guidePage==1&&Array.Exists(report,line=>line.StartsWith("player-tile "))&&!Array.Exists(report,line=>line.StartsWith("player-tile 23 2 "))){
    paintingTrip=false;guideStep(1);
   }
   latestGbaReport=report;
   if(weatherMap!=null&&!weatherMap.IsDisposed)weatherMap.Sync();
   if((towerSegment==2||WeatherTarget||IslandHandoff)&&!starterActive&&guidePage==1&&refreshTower!=null)refreshTower();
   if(staticRtc!=null&&!staticRtc.IsDisposed)staticRtc.RefreshTravel();
   ReadEmeraldOrigin(report);
   if(staticRtc!=null&&!staticRtc.IsDisposed)staticRtc.Check();
   if(field!=null&&!field.IsDisposed&&field.rtc!=null)field.rtc.Check();
   // RS reuses the temporary TID field for the trainer initialization flag.
   rsIdsReady=RubySapphire&&x[3]==1;
   confirmedZero=!RubySapphire&&x[3]==65536;
   data[3]=RubySapphire||confirmedZero?0u:(uint)x[3];
   telemetry.Text=String.Format(UI.T("模拟帧 {0:N0}    RNG 帧数 {1:N0}\n当前 Seed  {2:X8}","Frame {0:N0}    RNG {1:N0}\nSeed  {2:X8}"),nativeFrame,GbaAdvances,data[0]);
   if(field!=null&&!field.IsDisposed)field.UpdateRiver(report);
   if(team!=null&&!team.IsDisposed&&report.Length>=10){
    // Older mGBA sessions inserted the roamer before the first party slot.
    var rows=report[2].StartsWith("roamer ")?Array.FindAll(report,line=>!line.StartsWith("roamer ")):report;
    team.UpdateTeam(rows,(uint)x[4]);
   }
   string roaming=Array.Find(report,line=>line.StartsWith("roamer "));
   UpdateStaticLive(GbaAdvances,report.Length>1?report[1]+(roaming==null?"":"|"+roaming.Substring(7)):"");
   if(!loaded){loaded=true;if(calculator!=null&&!calculator.IsDisposed)calculator.SetConnected(true);progress.Text=UI.T("已连接 mGBA","Connected");status.Text=UI.T("在取名界面生成 TID。","Generate TID at the name screen.");RefreshButtons();}
   if(battle!=null&&!battle.IsDisposed&&battle.Visible)battle.Report(x,report);
   if(field!=null&&!field.IsDisposed&&field.Visible){
    SyncNursery(field);
    if(field.Working)field.ObserveWild(report);
    if(field.Working&&x[5]==8&&x[6]==-10){x=(long[])x.Clone();x[5]=10;x[6]=0;}
    field.Report(x,null,Array.Find(report,line=>line.StartsWith("wild-sample ")||line.StartsWith("wild-result ")));
   }
   if(FieldBusy)return;
   if(waitingReply&&(File.Exists(Path.Combine(bridgeDir,"tid-pending"))||File.Exists(Path.Combine(bridgeDir,"request"))||(starterActive&&(x[5]==0||x[5]==32))))return;
   waitingReply=false;
   int stage=(int)x[5];
   if(starterActive&&stage==8&&(x[6]==-31||x[6]==-10))stage=-(int)x[6];
   if(stage!=8)waitEstimate.Reset();
   if(PairBusy)return;
   if(starterActive){
    StarterProgress(stage,x[7]);
    return;
   }
   if(busy){
    if(requestedId==3&&stage==2)return;
    if(requestedId==3&&(stage==3||stage==6||stage==-9||stage==-11))
     ReadSidCalibration(x[6],false);
    UpdateIdRunStatus();
    if(stage==1&&x[7]>0)progress.Text=String.Format(UI.T("验证候选帧    剩余 {0:N0} 帧","Checking candidate    {0:N0} left"),x[7]);
    else if(stage==1||stage==5)ShowAttempts(x[6]);
    else if(stage==3)progress.Text=UI.T("SID 剩余 ","SID in ")+x[7].ToString("N0")+UI.T(" 帧"," frames");
    else if(stage==6)progress.Text=sidDelay()==0?UI.T("正在测量偏移值","Measuring offset"):UI.T("正在核对 SID","Checking SID");
    else if(stage!=0){
     StopWorkers();
     busy=false;RefreshButtons();
     if(stage==2||stage==4){
      if(pauseTarget==status)pauseTarget=null;
      showTidPause=true;tidWasPaused=File.Exists(Path.Combine(bridgeDir,"frame.paused"));
      if(stage==2){t.Value=data[3];SelectPage(true);}
      RefreshButtons();
     }
     progress.Text=stage==2?UI.T("TID 已生成 ","TID ")+data[3].ToString("D5"):stage==4?UI.T("两项 ID 已验证","Both IDs verified"):stage==-3?UI.T("即时状态操作失败","State error"):UI.T("已回退","Restored");
     status.Text=stage==2?UI.T("请停在博士的最后一句","Stop at the final prompt."):stage==4?UI.T("可以继续游戏","Ready"):SidFailure(stage);
     if(showTidPause&&tidWasPaused)status.Text=ResumeHint;
     if(stage==4&&requestedId==3)ReadSidCalibration(x[6],true);
     if(stage==2)lastGameTid=null;
     else if(HasTid)lastGameTid=actualTid;

    }
   }
   if(!busy&&HasTrainerIds&&plan!=null&&plan.Trainer==data[1]&&automation.Visible)
    ContinueStarterPlan();
   if(!busy&&!HasTid&&lastGameTid!=null){
    lastGameTid=null;
    if(calculator!=null&&!calculator.IsDisposed&&calculator.Visible)calculator.SyncTrainer();
   }
   if(!busy&&HasTid&&lastGameTid!=actualTid){
    lastGameTid=actualTid;
    if(calculator!=null&&!calculator.IsDisposed&&calculator.Visible)calculator.SyncTrainer();
   }
   UpdateIdNavigation();
   modeLabel.Text="mGBA    TID "+(HasTid?actualTid.ToString("D5"):"—")+"    SID "+(!HasTrainerIds?"—":(data[1]>>16).ToString("D5"));
  }catch(IOException){}catch(FormatException){}catch(OverflowException){}
 }
 void NativeSearch(int kind){
  if(!NativeRunning||!loaded||starterActive||FieldBusy||PairBusy)return;
  if(seedSearch!=null)return;
  if(kind!=9&&showTidPause&&tidWasPaused)return;
  uint target=kind==1&&any.Checked?65536:(uint)t.Value;
  uint advance=0;
  if(kind==3){
   if(!HasTid||data[1]!=0){status.Text=UI.T("需要已生成 TID、尚未写入 SID 的游戏。","Generate TID before SID.");return;}
   target=actualTid;
   uint start=idDistance(target,data[0]);
   if(start>10000000){status.Text=UI.T("请检查博士对话位置。","Check the dialogue.");return;}
   if(plan!=null&&plan.Tid==target&&plan.Sid==s.Value)advance=plan.Advance;
   else if(selectedFrame.HasValue)advance=selectedFrame.Value;
   else{
    uint[] rows=new uint[300000];
    for(uint i=0;i<1000000;i+=100000){
     if(idRows(target,start+sidDelay()+i+20,100000,(int)s.Value,-1,rows)>0){advance=rows[0];break;}
    }
   }
   if(advance<start+sidDelay()){status.Text=UI.T("帧已过，请重新选择。","Advance passed.");return;}
  }
  try{
   int job=kind==1&&target<65536&&Environment.ProcessorCount>=4?++tidJob:0;
   var file=Path.Combine(bridgeDir,kind==1?"tid-pending":"request");
   if(kind==9){StopWorkers();File.Delete(Path.Combine(bridgeDir,"tid-pending"));}
   File.WriteAllText(file+".tmp",kind+" "+target+" "+s.Value+" "+advance+" "+sidDelay()+" "+job,Encoding.ASCII);
   if(File.Exists(file))File.Delete(file);File.Move(file+".tmp",file);
   if(job!=0)StartWorkers(job,(int)target,staticPath,bridgeDir);
   showTidPause=false;sidRetries=0;requestedId=kind;tryTimer.Reset();rateText="";
   waitingReply=busy=true;progress.Text=kind==9?UI.T("正在回退","Restoring"):UI.T("正在准备","Starting");
   status.Text="";RefreshButtons();
  }catch(IOException ex){status.Text=ex.Message;}
 }
}
