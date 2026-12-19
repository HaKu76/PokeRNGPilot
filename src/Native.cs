using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Drawing;
using System.Text;

public partial class Pilot {
 // mGBA GBASavedataRTCWrite appends a 16-byte clock record to Flash1M.
 const int EmeraldFlashSize=128*1024;
 const int EmeraldRtcSize=EmeraldFlashSize+16;
 static bool EmeraldSaveSize(long size){return size==EmeraldFlashSize||size==EmeraldRtcSize;}
 internal Process native;
 internal bool NativeRunning{get{return native!=null&&!native.HasExited;}}
 string bridgeDir;
 readonly Timer bridgeTimer=new Timer{Interval=75};
 readonly Label telemetry=new Label{AutoSize=false};
 uint nativeFrame;
 bool waitingReply,nativeJapanese;
 DateTime lastReport;
 internal void NativeGame(string path,int mode){
  if(!NativeRunning){
   using(var stream=File.OpenRead(path)){stream.Position=175;nativeJapanese=stream.ReadByte()==74;}
   string exe=Resource(@"mGBA\mGBA.exe");
   if(!File.Exists(exe))throw new FileNotFoundException("请使用包含 mGBA 的完整发布目录。",exe);
   var batteryPath=Path.ChangeExtension(path,".sav");
   if(File.Exists(batteryPath)){
    long length=new FileInfo(batteryPath).Length;
    if(!EmeraldSaveSize(length))throw new InvalidDataException("存档大小为 "+length+" 字节。绿宝石支持 128 KiB 或附带 16 字节 RTC 的存档。\n"+batteryPath);
    string backups=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","Backups");
    Directory.CreateDirectory(backups);
    File.Copy(batteryPath,Path.Combine(backups,Path.GetFileNameWithoutExtension(path)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".sav"));
   }
   bridgeDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","sessions",Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(bridgeDir);
   var script="local pilotDir=[["+bridgeDir.Replace('\\','/')+"/]]\n"+File.ReadAllText(Resource(@"scripts\emerald_native.lua"));
   File.WriteAllText(Path.Combine(bridgeDir,"Pilot.lua"),script,new UTF8Encoding(false));
   var launch=new ProcessStartInfo(exe,"\""+path+"\""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false};
   launch.EnvironmentVariables["PRP_SESSION"]=bridgeDir;
   if(nativeJapanese)launch.EnvironmentVariables["PRP_ID_ENABLED"]="1";
   ApplyKeyboard(Path.Combine(Path.GetDirectoryName(exe),"config.ini"),false);
   native=Process.Start(launch);
   gameWindow=IntPtr.Zero;
   lastReport=DateTime.MinValue;waitingReply=false;
   loaded=busy=confirmedZero=false;Array.Clear(data,0,4);
   lastGameTid=null;
   bridgeTimer.Tick-=BridgeTick;bridgeTimer.Tick+=BridgeTick;bridgeTimer.Start();
   telemetry.Text="正在连接 mGBA…";
   automation.Controls.Add(telemetry);
   telemetry.Font=new Font(Font.FontFamily,9);
   automation.MinimumSize=new Size(348,692);
   telemetry.SetBounds(16,509,automation.ClientSize.Width-32,48);
   telemetry.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   searchFast.Visible=false;
   luaButton.Text="脚本目录";modeLabel.Text="正在连接…";
   nameHint.Text="光标停在「おわる」，先别按 A。";
   dialogHint.Text="では また あとで あおう！\nけんきゅうじょで まって いるぞ！ ▼";
   progress.Text="正在启动绿宝石";
   status.Text="连接后将自动显示游戏帧和种子。";
   RefreshButtons();
  }
  if(mode==4)OpenStarter();else if(mode!=0)OpenPair();
 }
 void LocateBridge(){
  Process.Start("explorer.exe","/select,\""+Path.Combine(bridgeDir,"Pilot.lua")+"\"");
 }
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool GetWindowRect(IntPtr hwnd,out Rectangle rect);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool IsIconic(IntPtr hwnd);
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool IsZoomed(IntPtr hwnd);
 IntPtr gameWindow;
 bool draggingNative;

 void OpenPair(){if(!nativeJapanese){OpenStarter();return;}ShowCalc();ShowTools();calculator.Activate();}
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
   int tools=0;
   foreach(var tool in group)tools+=(int)Math.Round((tool==automation?348:424)*scale);
   int width=Math.Min(area.Width-tools,Math.Max(a.Width,(int)(700*scale)));
   if(width<260)return;
   int height=Math.Min(area.Height,Math.Max(a.Height,(int)Math.Ceiling(692*scale)));
   int x=Math.Max(area.Left,Math.Min(a.Left,area.Right-width-tools));
   int y=Math.Max(area.Top,Math.Min(a.Top,area.Bottom-height));
   FitVisible(h,new Rectangle(x,y,width,height));
   a=BoundsOf(h,true);
   x=a.Right;
   foreach(var tool in group){
    int w=(int)Math.Round((tool==automation?348:424)*scale);
    FitVisible(tool.Handle,new Rectangle(x,a.Top,w,a.Height));
    x=BoundsOf(tool.Handle,true).Right;
   }
  }finally{SetThreadDpiAwarenessContext(dpi);}
 }
 void NativeEvents(){
  string file=Path.Combine(bridgeDir,"window");
  long handle;
  if(gameWindow==IntPtr.Zero&&File.Exists(file)&&long.TryParse(File.ReadAllText(file),out handle))gameWindow=new IntPtr(handle);
  file=Path.Combine(bridgeDir,"static");
  if(File.Exists(file)){File.Delete(file);OpenStarter();}
  file=Path.Combine(bridgeDir,"calculator");
  if(File.Exists(file)){File.Delete(file);OpenPair();}
  file=Path.Combine(bridgeDir,"error");
  if(File.Exists(file)){File.Delete(file);progress.Text="脚本加载失败";telemetry.Text="请检查脚本目录";}
 }
 void BridgeTick(object sender,EventArgs args){
  if(!NativeRunning){
   if(starterWindow!=null)starterWindow.Dispose();
   bridgeTimer.Stop();loaded=busy=false;RefreshButtons();
   telemetry.Text="mGBA 已退出";native=null;Home.EndNative();return;
  }
  try{NativeEvents();AlignNative();}catch(IOException){}
  string file=Path.Combine(bridgeDir,"frame");
  try{
   var time=File.GetLastWriteTimeUtc(file);
   if(time==lastReport||!File.Exists(file))return;
   var fields=File.ReadAllText(file).Trim().Split(' ');
   if(fields.Length!=8)return;
   var x=Array.ConvertAll(fields,long.Parse);
   lastReport=time;
   nativeFrame=(uint)x[0];data[0]=(uint)x[2];data[3]=(uint)x[3];data[1]=(uint)x[4];
   telemetry.Text=String.Format("模拟帧 {0:N0}    RNG 推进 {1:N0}\n当前种子  {2:X8}",nativeFrame,x[1],data[0]);
   if(!loaded){loaded=true;progress.Text="已连接 mGBA";status.Text="在取名界面生成表 ID。";RefreshButtons();}
   if(waitingReply&&(File.Exists(Path.Combine(bridgeDir,"request"))||(starterActive&&x[5]==0)))return;
   waitingReply=false;
   int stage=(int)x[5];
   if(starterActive){
    StarterProgress(stage,x[7]);
    return;
   }
   if(busy){
    if(stage==1||stage==5)progress.Text="已尝试 "+x[6]+" 次";
    else if(stage==3||stage==6)progress.Text="里 ID 剩余 "+x[7]+" 帧";
    else if(stage!=0){
     busy=false;RefreshButtons();
     if(stage==2){confirmedZero=data[3]==0;t.Value=data[3];SelectPage(true);}
     progress.Text=stage==2?"表 ID 已生成 "+data[3].ToString("D5"):stage==4?"两项 ID 已验证":stage==-3?"即时状态操作失败":"已回退";
     status.Text=stage==2?"继续对话，在博士最后一句停下。":stage==4?"可以继续游戏。":"请检查当前画面和目标推进。";
     lastGameTid=null;
    }
   }
   if(!busy&&HasTid&&lastGameTid!=actualTid){
    lastGameTid=actualTid;
    if(calculator!=null&&!calculator.IsDisposed&&calculator.Visible)calculator.ReadGame();
   }
   modeLabel.Text="mGBA    TID "+(HasTid?actualTid.ToString("D5"):"—")+"    SID "+(data[1]==0?"—":(data[1]>>16).ToString("D5"));
  }catch(IOException){}catch(FormatException){}catch(OverflowException){}
 }
 void NativeSearch(int kind){
  if(!NativeRunning||!loaded||starterActive)return;
  uint target=kind==1&&any.Checked?65536:(uint)t.Value;
  uint advance=0;
  if(kind==3){
   if(!HasTid||data[1]!=0){status.Text="需要已生成表 ID、尚未写入里 ID 的游戏。";return;}
   target=actualTid;
   uint start=idDistance(target,data[0]);
   if(start>10000000){status.Text="请检查博士对话位置。";return;}
   if(selectedFrame.HasValue)advance=selectedFrame.Value;
   else{
    uint[] rows=new uint[300000];
    for(uint i=0;i<1000000;i+=100000){
     if(idRows(target,start+sidDelay()+i+20,100000,(int)s.Value,-1,rows)>0){advance=rows[0];break;}
    }
   }
   if(advance<start+sidDelay()){status.Text="推进已过，请重新选择。";return;}
  }
  try{
   var file=Path.Combine(bridgeDir,"request");
   File.WriteAllText(file+".tmp",kind+" "+target+" "+s.Value+" "+advance+" "+sidDelay(),Encoding.ASCII);
   if(File.Exists(file))File.Delete(file);File.Move(file+".tmp",file);
   waitingReply=busy=true;status.Text="等待 mGBA 响应，搜索时自动快进。";RefreshButtons();
  }catch(IOException ex){status.Text=ex.Message;}
 }
}
internal sealed class EmulatorBar:Form {
 readonly Process emulator;
 readonly Timer follow=new Timer{Interval=60};
 sealed class OwnerWindow:IWin32Window{public IntPtr Handle{get;set;}}
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out Rectangle r);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
 IntPtr window;
 internal EmulatorBar(Process process,string left,Action first,string right,Action second){
  emulator=process;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.FromArgb(232,240,243);
  Height=37;
  var a=Make(left,first);var b=Make(right,second);
  Resize+=(o,e)=>{a.SetBounds(1,1,Width/2-1,35);b.SetBounds(Width/2+1,1,Width-Width/2-2,35);};
  Width=320;
  follow.Tick+=(o,e)=>Sync();follow.Start();
  FormClosed+=(o,e)=>follow.Dispose();
 }
 Button Make(string title,Action click){
  var b=new Button{Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=Color.FromArgb(0,106,100),TabStop=false};
  b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>click();Controls.Add(b);return b;
 }
 void Sync(){
  if(emulator.HasExited){follow.Dispose();Dispose();return;}
  if(window==IntPtr.Zero){emulator.Refresh();window=emulator.MainWindowHandle;}
  Rectangle r;
  if(window==IntPtr.Zero||!GetWindowRect(window,out r)){window=IntPtr.Zero;Hide();return;}
  if(IsIconic(window)||IsZoomed(window)){Hide();return;}
  int edge=SystemInformation.FrameBorderSize.Width+3;
  int w=r.Width-r.X-edge*2;
  if(w<170)return;
  var area=Screen.FromHandle(window).WorkingArea;
  int y=r.Height-edge;
  if(y+Height>area.Bottom)y=r.Y-Height;
  if(y<area.Top){Hide();return;}
  var rect=new Rectangle(r.X+edge,y,w,37);
  if(Bounds!=rect)Bounds=rect;
  if(!Visible){StartPosition=FormStartPosition.Manual;Show(new OwnerWindow{Handle=window});}
 }
 protected override bool ShowWithoutActivation{get{return true;}}
}
