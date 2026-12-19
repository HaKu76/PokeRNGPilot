using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern int startLua(byte[] src,UIntPtr n);
 [DllImport("pilot_desktop.dll")] static extern void stopLua();
 [DllImport("pilot_desktop.dll")] static extern IntPtr luaText();
 [DllImport("pilot_desktop.dll")] static extern int luaStatus();
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int a,out Edges r,int n);
 [DllImport("user32.dll")] static extern bool PhysicalToLogicalPointForPerMonitorDPI(IntPtr h,ref Point p);
 struct Edges{public int l,t,r,b;}
 static Rectangle VisibleFrame(Form f){
  Edges z;if(!f.Visible||DwmGetWindowAttribute(f.Handle,9,out z,16)!=0)return f.Bounds;
  Point p=new Point(z.l,z.t),q=new Point(z.r,z.b);
  PhysicalToLogicalPointForPerMonitorDPI(f.Handle,ref p);PhysicalToLogicalPointForPerMonitorDPI(f.Handle,ref q);
  return Rectangle.FromLTRB(p.X,p.Y,q.X,q.Y);
 }
 static void Align(Form f,int x,int y){
  var a=VisibleFrame(f);f.Location=new Point(f.Left+x-a.Left,f.Top+y-a.Top);
 }
 [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out Edges r);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr handle,IntPtr z,int x,int y,int w,int h,uint flags);
 static Rectangle PhysicalFrame(Form f){
  Edges r;
  if(DwmGetWindowAttribute(f.Handle,9,out r,16)!=0)throw new InvalidOperationException("DWM frame unavailable");
  return Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
 }
 // DWM coordinates are physical pixels. Do not round the seam through WinForms DPI scaling.
 static void FlushEdge(Form moving,Form anchor,int horizontal,int vertical,bool alignTop){
  var a=PhysicalFrame(moving);var b=PhysicalFrame(anchor);
  int dx=horizontal==1?b.Right-a.Left:horizontal==-1?b.Left-a.Right:0;
  int dy=vertical==1?b.Bottom-a.Top:vertical==-1?b.Top-a.Bottom:alignTop?b.Top-a.Top:0;
  if(dx==0&&dy==0)return;
  IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
  try{
   Edges outer;
   if(GetWindowRect(moving.Handle,out outer))
    SetWindowPos(moving.Handle,IntPtr.Zero,outer.l+dx,outer.t+dy,0,0,0x15);
  }finally{if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);}
  // At fractional DPI a logical position can straddle two physical pixels.
  // Prefer sharing the one-pixel non-client border to exposing the desktop.
  var actual=PhysicalFrame(moving);
  if(horizontal==1&&actual.Left>b.Right)moving.Left--;
  if(horizontal==-1&&actual.Right<b.Left)moving.Left++;
  if(vertical==1&&actual.Top>b.Bottom)moving.Top--;
  if(vertical==-1&&actual.Bottom<b.Top)moving.Top++;
 }
 readonly ToolStripMenuItem linked=new ToolStripMenuItem(UI.T("自动吸附与整组移动","Snap windows")){Checked=true,CheckOnClick=true};
 Form[] Group(){
  var group=new System.Collections.Generic.List<Form>();
  foreach(Form f in new Form[]{this,calculator,automation,starterWindow})
   if(f!=null&&!f.IsDisposed&&f.Visible&&f.WindowState==FormWindowState.Normal)group.Add(f);
  return group.ToArray();
 }
 void Attach(Form f){
  Point origin=Point.Empty,gameOrigin=Point.Empty;
  Size original=Size.Empty;
  bool moving=false,resizing=false;
  var anchors=new System.Collections.Generic.Dictionary<Form,Point>();
  f.ResizeBegin+=(o,e)=>{
   if(!linked.Checked||arranging)return;
   anchors.Clear();origin=f.Location;original=f.Size;resizing=false;
   foreach(Form other in Group())if(other!=f)anchors.Add(other,other.Location);
   if(NativeRunning&&gameWindow!=IntPtr.Zero){draggingNative=true;gameOrigin=BoundsOf(gameWindow,false).Location;}
   moving=true;
  };
  f.SizeChanged+=(o,e)=>{if(moving&&original!=f.Size)resizing=true;};
  f.LocationChanged+=(o,e)=>{
   if(!moving||resizing||arranging||!linked.Checked||original!=f.Size||f.WindowState!=FormWindowState.Normal)return;
   int dx=f.Left-origin.X,dy=f.Top-origin.Y;
   if(draggingNative)SetWindowPos(gameWindow,IntPtr.Zero,gameOrigin.X+dx,gameOrigin.Y+dy,0,0,0x15);
   foreach(var entry in anchors){
    var other=entry.Key;
    if(!other.IsDisposed&&other.Visible&&other.WindowState==FormWindowState.Normal)
     other.Location=new Point(entry.Value.X+dx,entry.Value.Y+dy);
   }
  };
  f.ResizeEnd+=(o,e)=>{
   moving=false;anchors.Clear();if(draggingNative){draggingNative=false;AlignNative();return;}
   if(linked.Checked&&!arranging&&f.WindowState==FormWindowState.Normal)DockVisible(!resizing,f);
  };
 }
 void DockVisible(bool keepPosition=false,Form leader=null){
  if(NativeRunning){AlignNative();return;}
  if(arranging||!linked.Checked)return;
  var group=Group();
  if(group.Length<2)return;
  arranging=true;
  try{
   Rectangle area=Screen.FromControl(group[0]).WorkingArea;
   int shared=(leader??group[0]).Height;
   foreach(var f in group)shared=Math.Max(shared,f.MinimumSize.Height);
   foreach(var f in group)f.Height=Math.Min(shared,area.Height);
   int width=0;
   foreach(var f in group)width+=VisibleFrame(f).Width;
   for(int i=group.Length-1;i>=0&&width>area.Width;i--){
    var f=group[i];int cut=Math.Min(width-area.Width,Math.Max(0,f.Width-f.MinimumSize.Width));
    f.Width-=cut;width-=cut;
   }
   if(!keepPosition){
    var a=VisibleFrame(group[0]);
    int x=Math.Max(area.Left,Math.Min(a.Left,area.Right-width));
    int height=0;foreach(var f in group)height=Math.Max(height,VisibleFrame(f).Height);
    int y=Math.Max(area.Top,Math.Min(a.Top,area.Bottom-height));
    Align(group[0],x,y);
   }
   for(int i=1;i<group.Length;i++)DockRight(group[i-1],group[i]);
  }finally{arranging=false;}
 }
 static void DockRight(Form left,Form right){
  int original=left.Width;
  foreach(int offset in new int[]{0,-1,1,-2,2,0}){
   if(original+offset<left.MinimumSize.Width)continue;
   left.Width=original+offset;
   FlushEdge(right,left,1,0,true);
   if(PhysicalFrame(right).Left==PhysicalFrame(left).Right)break;
  }
 }
 void ArrangeModules(){
  arranging=true;ShowTools();ShowCalc();
  var a=Screen.FromControl(this).WorkingArea;
  WindowState=automation.WindowState=calculator.WindowState=FormWindowState.Normal;
  int height=Math.Min(a.Height,693);
  Size=new Size(Math.Max(500,Math.Min(776,a.Width-746)),height);
  automation.Size=new Size(356,height);
  calculator.Compact(Math.Max(390,Math.Min(810,a.Width-VisibleFrame(this).Width-VisibleFrame(automation).Width)),height);
  int w=VisibleFrame(this).Width+VisibleFrame(automation).Width+VisibleFrame(calculator).Width;
  int y=a.Top+Math.Max(0,(a.Height-height)/2);
  Align(this,a.Left+Math.Max(0,(a.Width-w)/2),y);
  Align(calculator,VisibleFrame(this).Right,y);
  Align(automation,VisibleFrame(calculator).Right,y);
  DockRight(this,calculator);
  DockRight(calculator,automation);
  arranging=false;
 }
 bool loading;
 Rectangle video;
 int zoom;
 double DisplayScale(){
  if(!Visible||WindowState==FormWindowState.Minimized)return 1;
  return Math.Max(1,Math.Round((double)PhysicalFrame(this).Width/Math.Max(1,VisibleFrame(this).Width),2));
 }
 void SetZoom(int value){
  zoom=value;
  if(value>0){
   WindowState=FormWindowState.Normal;
   int unit=(int)Math.Round(80*value/DisplayScale());
   var area=Screen.FromControl(this).WorkingArea;
   Size=new Size(Math.Min(area.Width,3*unit+26+Width-ClientSize.Width),
                 Math.Min(area.Height,2*unit+166+Height-ClientSize.Height));
   if(linked.Checked&&Group().Length>1)DockVisible();
   else Align(this,Math.Max(area.Left,Math.Min(VisibleFrame(this).Left,area.Right-VisibleFrame(this).Width)),
                   Math.Max(area.Top,Math.Min(VisibleFrame(this).Top,area.Bottom-VisibleFrame(this).Height)));
  }
  ResizeGame();Invalidate();
 }
 void ZoomMenu(ToolStripMenuItem menu){
  var scale=new ToolStripMenuItem(UI.T("画面倍率","Scale"));
  menu.DropDownItems.Add(scale);
  for(int i=0;i<=6;i++){
   int n=i;
   var item=new ToolStripMenuItem(n==0?UI.T("自适应","Fit"):n+"×    "+240*n+" × "+160*n);
   item.Click+=(o,e)=>SetZoom(n);
   scale.DropDownItems.Add(item);
  }
  menu.DropDownOpening+=(o,e)=>{
   scale.Text=String.Format(UI.T("画面倍率    当前约 {0:0.##}×","Scale   {0:0.##}×"),video.Width*DisplayScale()/240);
   for(int i=0;i<scale.DropDownItems.Count;i++)
    ((ToolStripMenuItem)scale.DropDownItems[i]).Checked=i==zoom;
  };
 }
 void ResizeGame(){
  int w=ClientSize.Width,h=ClientSize.Height;
  int unit=Math.Min((w-24)/3,(h-166)/2);
  if(zoom>0)unit=Math.Min(unit,(int)Math.Round(80*zoom/DisplayScale()));
  video=new Rectangle((w-3*unit)/2,85+(h-166-2*unit)/2,3*unit,2*unit);
  int col=(w-24)/6;
  Button[] buttons={open,pause,slotButton,saveButton,loadButton,config};
  for(int i=0;i<6;i++)buttons[i].SetBounds(14+i*col,37,col-5,36);
  open.Text=loaded?UI.T("已载入","Loaded"):UI.T("打开 ROM","Open ROM");
  saveButton.Text=w<620?UI.T("存档","Save"):UI.T("即时存档","Save state");loadButton.Text=w<620?UI.T("读档","Load"):UI.T("即时读档","Load state");config.Text=w<620?UI.T("按键","Keys"):UI.T("键盘设置","Keyboard");
  int cw=(w-24)/5;
  Label[] labs={live,values,stats,clockLabel};
  for(int i=0;i<4;i++){
   int width=i==3?cw*2:cw;
   headings[i].SetBounds(12+i*cw,h-69,width,21);
   labs[i].SetBounds(12+i*cw,h-45,width,32);
   labs[i].Font=w<660?smallNums:largeNums;
  }
  Invalidate();
 }
 Label[] headings=new Label[4];
 Font smallNums=new Font("Consolas",11,FontStyle.Bold),largeNums=new Font("Consolas",14,FontStyle.Bold);
 Panel card=new Panel(),page1=new Panel(),page2=new Panel();
 Button first,second,prev,next,luaButton;
 Label stepTitle;
 Form editor;TextBox code,log;
 Button ActionBtn(Control owner,string label,Action act){
  var b=new Button{Text=label,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,TabStop=false};
  b.FlatAppearance.BorderColor=Color.FromArgb(205,214,226);
  b.Click+=(o,e)=>act();owner.Controls.Add(b);return b;
 }
 void SelectPage(bool two){
  if(busy)return;
  page1.Visible=!two;page2.Visible=two;
  prev.Enabled=two;next.Enabled=!two;
  foreach(Button b in new[]{first,second}){
   bool chosen=(b==second)==two;
   b.BackColor=chosen?blue:Color.White;b.ForeColor=chosen?Color.White:ink;
  }
  stepTitle.Text=two?UI.T("博士的最后一句","Final dialogue"):UI.T("给主角取名","Name entry");
 }
 readonly CheckBox searchFast=new CheckBox{Text=UI.T("加速搜索","Fast search"),AutoSize=false,TabStop=false};
 void BuildSteps(){
  automation.BackColor=BackColor;automation.MinimumSize=new Size(334,573);
  automation.Controls.Add(searchFast);
  searchFast.CheckedChanged+=(o,e)=>{
   searchFast.ForeColor=searchFast.Checked?blue:ink;
   searchFast.Text=searchFast.Checked?UI.T("加速搜索已开启","Fast search on"):UI.T("加速搜索","Fast search");
  };
  searchFast.Checked=true;
  automation.Controls.Add(stop);
  stop.ForeColor=Color.FromArgb(161,48,40);
  stop.FlatAppearance.BorderColor=Color.FromArgb(210,152,144);
  automation.Controls.Add(card);card.BackColor=Color.White;
  card.Controls.Add(page1);card.Controls.Add(page2);
  first=ActionBtn(automation,UI.T("1   表 ID","1   TID"),()=>SelectPage(false));
  second=ActionBtn(automation,UI.T("2   里 ID","2   SID"),()=>SelectPage(true));
  prev=ActionBtn(automation,UI.T("上一步","Back"),()=>SelectPage(false));
  next=ActionBtn(automation,UI.T("下一步","Next"),()=>SelectPage(true));
  luaButton=ActionBtn(automation,UI.T("Lua 脚本","Lua scripts"),()=>{if(NativeRunning)LocateBridge();else OpenEditor();});
  var pf=ActionBtn(automation,"PokéFinder",ShowCalc);
  stepTitle=new Label{Font=new Font(Font.FontFamily,14,FontStyle.Bold),ForeColor=ink};
  card.Controls.Add(stepTitle);
  foreach(Control c in new Control[]{nameHint,t,any,tid})page1.Controls.Add(c);
  foreach(Control c in new Control[]{dialogHint,s,sid})page2.Controls.Add(c);
  var tl=new Label{Text=UI.T("目标表 ID   TID","Target TID"),ForeColor=muted};page1.Controls.Add(tl);
  var sl=new Label{Text=UI.T("目标里 ID   SID","Target SID"),ForeColor=muted};page2.Controls.Add(sl);
  foreach(Control c in new Control[]{progress,status,modeLabel}){automation.Controls.Add(c);c.BackColor=BackColor;}
  any.Text=UI.T("接受任意表 ID","Any TID");
  tid.Text=UI.T("在取名界面生成表 ID","Generate TID");sid.Text=UI.T("在博士对话生成里 ID","Generate SID");
  automation.KeyPreview=true;
  automation.KeyDown+=(o,e)=>{if(busy&&e.KeyCode==Keys.Tab)e.SuppressKeyPress=true;};
  automation.Resize+=(o,e)=>{
   if(automation.WindowState==FormWindowState.Minimized)return;
   int w=automation.ClientSize.Width,h=automation.ClientSize.Height,d=(w-40)/2;
   first.SetBounds(16,16,d,39);second.SetBounds(24+d,16,d,39);
   card.SetBounds(16,68,w-32,263);stepTitle.SetBounds(15,14,w-61,34);
   foreach(var p in new[]{page1,page2})p.SetBounds(16,53,w-64,201);
   int inner=w-64;
   foreach(var l in new[]{nameHint,dialogHint})l.SetBounds(0,0,inner,56);
   tl.SetBounds(0,66,inner,25);sl.SetBounds(0,66,inner,25);
   t.SetBounds(0,95,112,34);s.SetBounds(0,95,inner,34);any.SetBounds(120,94,inner-120,36);
   tid.SetBounds(0,149,inner,42);sid.SetBounds(0,149,inner,42);
   prev.SetBounds(16,342,d,34);next.SetBounds(24+d,342,d,34);
   searchFast.SetBounds(16,384,w-32,32);
   progress.SetBounds(16,425,w-32,27);status.SetBounds(16,454,w-32,54);
   stop.SetBounds(16,342,w-32,35);stop.BringToFront();
   modeLabel.SetBounds(16,h-83,w-32,26);luaButton.SetBounds(16,h-51,d,37);pf.SetBounds(24+d,h-51,d,37);
  };
  automation.MinimumSize=new Size(348,645);
  automation.Height+=1;SelectPage(false);
 }
 [DllImport("pilot_desktop.dll")] static extern uint sidDelay();
 [DllImport("pilot_desktop.dll")] static extern int configureID(byte[] text,UIntPtr size);
 void ReloadTiming(){
  if(busy)return;
  try{
   byte[] b=Encoding.UTF8.GetBytes(File.ReadAllText(Pilot.Resource(@"scripts\emerald_id.lua")));
   if(configureID(b,(UIntPtr)b.Length)==0){status.Text=UI.T("参数无效，保留上次设置。","Invalid parameters");return;}
   selectedFrame=null;
   if(calculator!=null&&!calculator.IsDisposed){calculator.ReadGame();status.Text=UI.T("已重载参数，里 ID 延迟 ","SID delay ")+sidDelay()+UI.T(" 推进。"," advances.");}
  }catch(Exception e){status.Text=e.Message;}
 }
 void OpenEditor(){
  if(editor!=null&&!editor.IsDisposed){editor.Show();editor.Activate();return;}
  editor=new Form{Text=UI.T("Lua 脚本   /   mGBA","Lua scripts / mGBA"),Font=Font,Icon=Icon,ClientSize=new Size(620,485),MinimumSize=new Size(530,390)};
  var toolbar=new Panel{Dock=DockStyle.Top,Height=53};
  code=new TextBox{Multiline=true,AcceptsTab=true,ScrollBars=ScrollBars.Both,WordWrap=false,Dock=DockStyle.Fill,Font=new Font("Consolas",11)};
  log=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Bottom,Height=125};
  editor.Controls.Add(code);editor.Controls.Add(log);editor.Controls.Add(toolbar);
  code.Text=File.ReadAllText(Pilot.Resource(@"scripts\monitor.lua"));
  ActionBtn(toolbar,UI.T("打开…","Open…"),()=>{using(var d=new OpenFileDialog{Filter="Lua|*.lua",RestoreDirectory=true})if(d.ShowDialog(editor)==DialogResult.OK)code.Text=File.ReadAllText(d.FileName);}).SetBounds(10,8,87,36);
  ActionBtn(toolbar,UI.T("另存为…","Save as…"),()=>{using(var d=new SaveFileDialog{Filter="Lua|*.lua",RestoreDirectory=true})if(d.ShowDialog(editor)==DialogResult.OK)File.WriteAllText(d.FileName,code.Text,new UTF8Encoding(false));}).SetBounds(104,8,92,36);
  ActionBtn(toolbar,UI.T("运行 / 重载","Run / Reload"),()=>{
   if(!loaded||busy){log.Text=UI.T("请先加载 ROM 并停止 ID 搜索。","Load a ROM and stop ID search.");return;}
   byte[] b=Encoding.UTF8.GetBytes(code.Text);
   startLua(b,(UIntPtr)b.Length);UpdateConsole();
   if(luaStatus()!=0)Activate();
  }).SetBounds(203,8,118,36);
  ActionBtn(toolbar,UI.T("停止","Stop"),()=>{stopLua();log.Text=UI.T("已停止","Stopped");}).SetBounds(328,8,75,36);
  ActionBtn(toolbar,UI.T("重载 ID 参数","Reload ID settings"),ReloadTiming).SetBounds(412,8,108,36);
  log.Text=UI.T("仅运行可信的 mGBA Lua 脚本。点击运行后焦点回到模拟器。","Only run trusted scripts.");
  editor.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;editor.Hide();}};
  editor.Show();
 }
 int refresh;
 void UpdateConsole(){
  if(editor==null||!editor.Visible)return;
  var ptr=luaText();int n=0;while(n<16384&&Marshal.ReadByte(ptr,n)!=0)n++;
  var b=new byte[n];Marshal.Copy(ptr,b,0,n);
  log.Text=(luaStatus()==0?UI.T("停止","Stop"):UI.T("运行中","Running"))+"    mGBA Lua 5.4\r\n"+Encoding.UTF8.GetString(b);log.SelectionStart=log.TextLength;log.ScrollToCaret();
 }
}
