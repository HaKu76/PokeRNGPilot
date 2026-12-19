using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Drawing;

// melonDS 1.1 Windows x64, ARMJIT_Memory.h and MemConstants.h.
// Only the main RAM mirror of the melonDS instance launched by this library.
internal sealed class PlatinumRam {
 [StructLayout(LayoutKind.Sequential)]
 struct Region {
  public IntPtr Start,Allocation;
  public uint Initial,Partition;
  public long Size;
  public uint State,Access,Type;
 }
 [DllImport("kernel32.dll")] static extern UIntPtr VirtualQueryEx(IntPtr handle,IntPtr at,out Region info,UIntPtr size);
 [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr handle,IntPtr at,[Out]byte[] bytes,UIntPtr length,out UIntPtr count);
 readonly Process child;
 IntPtr ram;
 readonly byte[] header=new byte[16];
 readonly string code;
 internal PlatinumRam(Process child,string code="CPUJ"){this.child=child;this.code=code;}
 bool Read(int offset,byte[] bytes){
  UIntPtr count;
  return ReadProcessMemory(child.Handle,IntPtr.Add(ram,offset),bytes,(UIntPtr)bytes.Length,out count)&&count.ToUInt64()==(ulong)bytes.Length;
 }
 bool HasGame(){
  return Read(0x3ffe00,header)&&System.Text.Encoding.ASCII.GetString(header,12,4)==code;
 }
 internal bool Ready(){
  if(child.HasExited)return false;
  if(ram!=IntPtr.Zero&&HasGame())return true;
  long pos=0;
  Region r;
  while(VirtualQueryEx(child.Handle,new IntPtr(pos),out r,(UIntPtr)Marshal.SizeOf(typeof(Region)))!=UIntPtr.Zero){
   long next=r.Start.ToInt64()+r.Size;
   if(next<=pos)break;
   pos=next;
   if(r.Type!=0x40000||r.State!=0x1000||r.Size!=0x10dc000||r.Access!=4)continue;
   ram=r.Start;
   if(HasGame())return true;
  }
  ram=IntPtr.Zero;return false;
 }
 internal bool Snapshot(byte[] dst){
  return dst.Length==0x400000&&Ready()&&Read(0,dst)&&HasGame();
 }
}
internal sealed class CapturePanel:Form {
 [DllImport("pilot_desktop.dll")] static extern int loadCapture(byte[] src,int size);
 [DllImport("pilot_desktop.dll")] static extern IntPtr predictPlatinum(byte[] bytes,int len,int ball,int offset);
 [DllImport("pilot_desktop.dll")] static extern void endCapture();
 readonly Timer tick=new Timer{Interval=150};
 readonly byte[] ram=new byte[4194304];
 readonly Label title=new Label(),seed=new Label(),detail=new Label();
 readonly NumericUpDown offset=new NumericUpDown{Minimum=-4,Maximum=255};
 readonly DataGridView table=new DataGridView();
 readonly PlatinumRam reader;
 readonly PartyReader party=new PartyReader("CPUJ");
 readonly Pilot.TeamPanel tracker=new Pilot.TeamPanel("CPUJ");
 readonly Button showTeam=new Button{Text=UI.T("队伍","Party"),FlatStyle=FlatStyle.Flat};
 internal void ToggleTeam(bool visible){
  tracker.Visible=visible;showTeam.Visible=!visible;
  MinimumSize=new Size(416,visible?493:245);
  Reflow();previous=Rectangle.Empty;
 }
 readonly Process game;
 string last;
 Rectangle previous;
 bool docking=true,compact;
 readonly Label caption=new Label{Text=UI.T("偏移","Offset")};
 readonly Button[] balls=new Button[10];
 readonly string[] names={UI.T("精灵球","Poké Ball"),UI.T("超级球","Great Ball"),UI.T("高级球","Ultra Ball"),UI.T("先机球","Quick Ball"),UI.T("计时球","Timer Ball"),UI.T("捕网球","Net Ball"),UI.T("巢穴球","Nest Ball"),UI.T("重复球","Repeat Ball"),UI.T("条件 3.5×","Bonus 3.5×"),UI.T("条件 3×","Bonus 3×")};
 int selection;
 int settle=4;
 readonly CheckBox follow=new CheckBox{Text=UI.T("跟随窗口","Follow window"),Checked=true,AutoSize=true};
 internal CapturePanel(Process game,Icon icon){
  this.game=game;reader=new PlatinumRam(game);
  var src=File.ReadAllBytes(Pilot.Resource(@"scripts\capture\capture.lua"));
  if(loadCapture(src,src.Length)==0)throw new InvalidDataException(UI.T("捕捉脚本加载失败。","Capture script failed"));
  Text=UI.T("白金捕捉计算器  #","Platinum Capture #")+game.Id;Icon=icon;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
  ForeColor=Color.FromArgb(22,48,65);ClientSize=new Size(405,524);
  MinimumSize=new Size(416,245);
  follow.SetBounds(298,15,100,26);
  follow.CheckedChanged+=(o,e)=>{docking=follow.Checked;previous=Rectangle.Empty;};
  Controls.Add(follow);
  title.Font=new Font(Font.FontFamily,10,FontStyle.Bold);
  title.Text=UI.T("正在连接 melonDS","Connecting to melonDS");title.SetBounds(16,15,280,32);
  seed.SetBounds(16,53,240,26);seed.Text="CPUJ";
  caption.SetBounds(264,53,48,25);
  offset.SetBounds(312,49,76,30);
  table.SetBounds(15,91,375,337);
  table.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom;
  table.AllowUserToAddRows=table.AllowUserToDeleteRows=table.AllowUserToResizeRows=false;
  table.ReadOnly=true;table.RowHeadersVisible=false;table.MultiSelect=false;
  table.BackgroundColor=Color.White;table.BorderStyle=BorderStyle.None;
  table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
  table.GridColor=Color.FromArgb(228,235,238);
  table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
  table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
  table.DefaultCellStyle.SelectionBackColor=Color.FromArgb(0,117,112);
  table.ColumnHeadersHeight=30;table.RowTemplate.Height=30;
  table.Resize+=(o,e)=>{
   int size=Math.Max(19,Math.Min(36,(table.Height-32)/10));
   foreach(DataGridViewRow row in table.Rows)row.Height=size;
  };
  foreach(string s in new[]{UI.T("精灵球","Poké Ball"),UI.T("预测","Prediction"),UI.T("判定阈值","Threshold")})table.Columns.Add(s,s);
  foreach(DataGridViewColumn c in table.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
  for(int i=0;i<10;i++){
   int n=i;
   table.Rows.Add(names[i],"—","—");
   var ball=new Button{FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font.FontFamily,9)};
   ball.FlatAppearance.BorderSize=0;
   ball.Click+=(o,e)=>{selection=n;table.CurrentCell=table.Rows[n].Cells[0];last=null;};
   balls[i]=ball;Controls.Add(ball);
  }
  table.SelectionChanged+=(o,e)=>{if(table.CurrentCell!=null)selection=table.CurrentCell.RowIndex;};
  detail.SetBounds(16,439,377,80);detail.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  Controls.AddRange(new Control[]{title,seed,caption,offset,table,detail});
  Controls.Add(tracker);Controls.Add(showTeam);
  showTeam.SetBounds(207,10,76,30);
  showTeam.Click+=(o,e)=>ToggleTeam(true);tracker.ClosePanel=()=>ToggleTeam(false);
  Resize+=(o,e)=>Reflow();
  Shown+=(o,e)=>ToggleTeam(true);
  tick.Tick+=(o,e)=>RefreshBattle();tick.Start();
  FormClosed+=(o,e)=>{tick.Dispose();endCapture();};
 }
 void Reflow(){
  int w=ClientSize.Width,h=ClientSize.Height;
  if(tracker.Visible){h-=234;tracker.SetBounds(0,h,w,234);}
  title.Width=showTeam.Visible?185:275;showTeam.Top=h<425?1:10;
  compact=h<425;
  table.Visible=!compact;
  title.Top=compact?5:15;follow.Top=title.Top;
  seed.Top=caption.Top=compact?32:53;
  offset.Top=seed.Top-3;
  int footer=h>=285?70:0;
  detail.Visible=footer>0;
  if(compact){
   detail.SetBounds(16,h-footer,w-22,footer);
   int cell=(w-32)/2,row=(h-62-footer)/5;
   for(int i=0;i<10;i++)balls[i].SetBounds(12+i/5*(cell+8),59+i%5*row,cell,row-1);
  }else{
   detail.SetBounds(16,h-77,w-22,76);
   table.SetBounds(15,86,w-30,h-171);
  }
  foreach(var button in balls)button.Visible=compact;
  last=null;
 }
 [StructLayout(LayoutKind.Sequential)]struct Rect{public int l,t,r,b;}
 [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out Rect r,int n);
 [DllImport("user32.dll")]static extern bool PhysicalToLogicalPointForPerMonitorDPI(IntPtr h,ref Point p);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")]static extern bool IsZoomed(IntPtr h);
 [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Rect r);
 static Rectangle Frame(IntPtr h){
  Rect r;
  if(!GetWindowRect(h,out r))return Rectangle.Empty;
  int edge=SystemInformation.FrameBorderSize.Width+3;
  return Rectangle.FromLTRB(r.l+edge,r.t,r.r-edge,r.b-edge);
 }
 void Place(){
  game.Refresh();var h=game.MainWindowHandle;
  if(h==IntPtr.Zero||IsIconic(h)||IsZoomed(h))return;
  var a=Frame(h);var b=Frame(Handle);Rect r;
  if(a.IsEmpty||b.IsEmpty||!GetWindowRect(h,out r)||(a==previous&&settle<=0))return;
  if(a!=previous)settle=3;else settle--;

  var area=Screen.FromRectangle(a).WorkingArea;
  int edgeX=Left-b.Left,edgeY=Top-b.Top;
  int dw=Width-b.Width,dh=Height-b.Height;
  int top=Math.Max(area.Top,Math.Min(a.Top,area.Bottom-Math.Max(a.Height,MinimumSize.Height-dh)));
  int rightWidth=Math.Max(MinimumSize.Width-dw,Math.Min(407,area.Width-a.Width));
  if(a.Width+rightWidth<=area.Width){
   int x=Math.Max(area.Left,Math.Min(a.Left,area.Right-rightWidth-a.Width));
   if(x!=a.Left||top!=a.Top)SetWindowPos(h,IntPtr.Zero,r.l+x-a.Left,r.t+top-a.Top,0,0,0x15);
   a=Frame(h);
   SetBounds(a.Right+edgeX,a.Top+edgeY,rightWidth+dw,a.Height+dh);
  }else if(a.Height+MinimumSize.Height-dh<=area.Height){
   // Wide dual screens leave more room below than beside them.
   int y=Math.Min(top,area.Bottom-a.Height-MinimumSize.Height+dh);
   if(y!=a.Top)SetWindowPos(h,IntPtr.Zero,r.l,r.t+y-a.Top,0,0,0x15);
   a=Frame(h);
   SetBounds(a.Left+edgeX,a.Bottom+edgeY,a.Width+dw,Math.Min(560,area.Bottom-a.Bottom+dh));
  }else{
   // No usable strip on this display. Keep the game unobstructed.
   follow.Checked=false;
   SendToBack();
  }
  previous=a;
 }
 void RefreshBattle(){
  if(game.HasExited){Close();return;}
  if(docking&&WindowState==FormWindowState.Normal)Place();
  string result="connecting";
  if(reader.Snapshot(ram)){
   tick.Interval=125;
   if(tracker.Visible)tracker.UpdateTeam(party.Nds(ram));
   result=Marshal.PtrToStringAnsi(predictPlatinum(ram,ram.Length,1+selection,(int)offset.Value));
  }else{tick.Interval=900;tracker.UpdateTeam(PartyReader.Empty());}
  if(last==result)return;
  last=result;
  string[] lines=result.Split('\n');
  bool valid=lines.Length==14;
  title.Text=valid?lines[0]:result=="waiting"?UI.T("等待野生单打","Waiting for battle"):result=="busy"?UI.T("等待战斗指令","Waiting for command"):result=="unsupported"?UI.T("当前战斗不支持预测","Unsupported battle"):result=="connecting"?UI.T("等待日版白金启动","Waiting for Platinum"):UI.T("无法计算","Unavailable");
  seed.Text=valid?UI.T("种子  ","Seed  ")+lines[1]:UI.T("白金    CPUJ","Platinum CPUJ");
  detail.Text=valid?lines[2]+"\n"+lines[3]+UI.T("\n条件倍率仅在对应效果生效时适用。","\nBonus applies when active."):
    result.StartsWith("Lua:")?result:UI.T("进入野生单打，在战斗指令界面查看预测。\n选中球种查看详情，投球需在游戏中操作。","Waiting for battle commands.");
  for(int i=0;i<10;i++){
   var row=table.Rows[i];var parts=valid?lines[i+4].Split('|'):null;
   string pred=valid?parts[1]:"—";
   bool hit=pred=="HIT"||pred=="AUTO";
   row.Cells[1].Value=hit?UI.T("可捕获","Caught"):pred.StartsWith("X")?UI.T("挣脱 ","Broke free ")+pred.Substring(1):pred;
   balls[i].Text=names[i]+"    "+row.Cells[1].Value;
   balls[i].BackColor=hit?Color.FromArgb(210,248,231):i==selection?Color.FromArgb(212,233,244):Color.FromArgb(242,246,248);
   row.Cells[2].Value=valid?parts[2]:"—";
   row.DefaultCellStyle.BackColor=hit?Color.FromArgb(210,248,231):Color.White;
  }
 }
}
public sealed partial class Library {
 Process nds;
 CapturePanel panel;
 string ptGame,ptCode;
 bool DsGame{get{return Current!=null&&Platform(GroupOf(Current))=="NDS";}}
 bool Platinum{get{return Current!=null&&codes[Current].StartsWith("CPU");}}
 bool RunningPt{get{return nds!=null&&!nds.HasExited;}}
 string PtDir{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",codes[Current]);}}
 string PtSaveDir{get{return Path.Combine(PtDir,"Battery");}}
 void OpenSaves(){
  Directory.CreateDirectory(PtSaveDir);
  Process.Start("explorer.exe","\""+PtSaveDir+"\"");
 }
 void ShowDsPanel(){
  if(!RunningPt)return;
  if(ptCode=="CPUJ"){ShowCapture();if(panel!=null&&!panel.IsDisposed)panel.ToggleTeam(true);return;}
  OpenMonitor(nds,ptCode,"NDS",null);
 }
 void ShowCapture(){
  if(!RunningPt||ptCode!="CPUJ")return;
  try{
   if(panel==null||panel.IsDisposed){panel=new CapturePanel(nds,Icon);panel.Show();}
   else{panel.WindowState=FormWindowState.Normal;panel.Activate();}
  }catch(Exception ex){MessageBox.Show(this,ex.Message);}
 }
 void OpenPlatinum(int mode){
  try{
   if(RunningPt&&ptGame!=Current){MessageBox.Show(this,UI.T("请新建实例启动另一款游戏。","Start a new instance."));return;}
   if(!RunningPt){
    if(panel!=null&&!panel.IsDisposed)panel.Close();
    Directory.CreateDirectory(PtSaveDir);
    string exe=Path.Combine(PtDir,"melonDS.exe");
    string config=Path.Combine(PtDir,"melonDS.toml");
    using(var guard=new FileStream(Path.Combine(PtDir,"launch.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
     foreach(var proc in Process.GetProcessesByName("melonDS"))using(proc){
      if(!proc.HasExited&&String.Equals(proc.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))
       throw new IOException(UI.T("该游戏正在另一个窗口运行，请先关闭该窗口，避免共用电池存档。","Another instance is using this save."));
     }
     if(!File.Exists(exe)){
      string shared=Path.Combine(Path.GetDirectoryName(PtDir),"CPUJ","melonDS.exe");
      if(File.Exists(shared))File.Copy(shared,exe,false);
     }
     if(!File.Exists(exe)){
      using(var dialog=new OpenFileDialog{Title=UI.T("选择 melonDS 1.1 Windows x64 便携版","Select portable melonDS 1.1 x64"),Filter="melonDS|melonDS.exe",RestoreDirectory=true}){
       if(dialog.ShowDialog(this)!=DialogResult.OK)return;
       File.Copy(dialog.FileName,exe,false);
      }
     }
     string location="SaveFilePath = \""+PtSaveDir.Replace('\\','/')+"\"";
     if(!File.Exists(config))File.WriteAllText(config,"[Instance0]\n"+location+"\n\n[Instance0.Window0]\nScreenLayout = 0\n",new System.Text.UTF8Encoding(false));
     string content=File.ReadAllText(config);
     var section=System.Text.RegularExpressions.Regex.Match(content,@"(?ms)^\[Instance0\]\s*([^\[]*)");
     if(!section.Success||Array.IndexOf(section.Groups[1].Value.Replace("\r","").Split('\n'),location)<0)
      throw new IOException(UI.T("melonDS 的存档路径已改变，请在路径设置中核对 ","Check the save directory ")+PtSaveDir);
     string sav=Path.Combine(PtSaveDir,Path.GetFileNameWithoutExtension(Current)+".sav");
     if(File.Exists(sav)){
      if(new FileInfo(sav).Length!=524288)throw new InvalidDataException(UI.T("电池存档不是 512 KiB，已取消启动。请核对 ","Expected a 512 KiB save: ")+sav);
      string dir=Path.Combine(PtDir,"Backups");Directory.CreateDirectory(dir);
      File.Copy(sav,Path.Combine(dir,Path.GetFileNameWithoutExtension(sav)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".sav"),false);
     }
     Pilot.ApplyKeyboard(config,true);
     nds=Process.Start(new ProcessStartInfo(exe,"\""+Current+"\""){WorkingDirectory=PtDir,UseShellExecute=false});
    }
    active=ptGame=Current;ptCode=codes[Current];
    string battery=PtSaveDir;
    new EmulatorBar(nds,ptCode=="CPUJ"?UI.T("捕捉与队伍","Capture & party"):UI.T("队伍面板","Party"),ShowDsPanel,UI.T("电池存档","Battery saves"),()=>Process.Start("explorer.exe",battery));
    nds.SynchronizingObject=this;
    nds.Exited+=(o,e)=>{if(!IsDisposed&&o==nds){active=ptGame=null;if(sessions)Populate(true);else UpdateState();}};
    nds.EnableRaisingEvents=true;
    UpdateState();
   }else{
    if(nds.MainWindowHandle!=IntPtr.Zero){ShowWindow(nds.MainWindowHandle,9);SetForegroundWindow(nds.MainWindowHandle);}
   }
   if(mode==1||mode==5)ShowDsPanel();
  }catch(Exception ex){MessageBox.Show(this,ex.Message,"melonDS");}
 }
}
