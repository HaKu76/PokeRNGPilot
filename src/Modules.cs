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
  foreach(Form f in new Form[]{this,calculator,automation,starterWindow,staticTools,pairs,pairs==null?null:pairs.Steps,field,field==null?null:field.Steps,battle,battle==null?null:battle.Steps,trackerHost})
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
  saveButton.Text=w<620?UI.T("存档","Save"):UI.T("即时存档","Save state");loadButton.Text=w<620?UI.T("读档","Load"):UI.T("即时读档","Load state");config.Text=w<620?UI.T("按键","Keys"):UI.T("按键设置","Controls");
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
 Button prev,next;
 StepRail idSteps;
 Label stepTitle;
 Form editor;TextBox code,log;
 Button ActionBtn(Control owner,string label,Action act){
  var b=new Button{Text=label,FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=ink,TabStop=false};
  b.FlatAppearance.BorderColor=Color.FromArgb(205,214,226);
  b.Click+=(o,e)=>act();owner.Controls.Add(b);return b;
 }
 void SelectPage(bool two){
  if(busy)return;
  page1.Visible=tid.Visible=!two;page2.Visible=sid.Visible=two;
  idSteps.Index=two?1:0;
  UpdateIdNavigation();
  stepTitle.Text=two?UI.T("博士的最后一句","Final dialogue"):UI.T("给主角取名","Name entry");
 }
 readonly CheckBox searchFast=new CheckBox{Text=UI.T("加速搜索","Fast search"),AutoSize=false,TabStop=false};
 Action layoutIds,layoutStatic;
 internal sealed class StepRail:Control{
  string[] labels;
  readonly string[] fullSteps;
  internal bool HasSeedStep{get{return labels.Length==4;}}
  internal void ShowSeedStep(bool show){
   if(fullSteps.Length!=4||HasSeedStep==show)return;
   if(menu!=null&&menu.Visible)menu.Close();
   reviewing=hot=-1;
   int page=current==0?0:show?current+1:Math.Max(0,current-1);
   labels=show?fullSteps:new[]{fullSteps[0],fullSteps[2],fullSteps[3]};
   AccessibleName=null;Index=page;
  }
  internal void SetStepBounds(int x,int width){
   SetBounds(x,12,width,34);
  }
  // Navigation belongs to the guide. Script commands stay above the docked team.
  internal void GuideNavigation(int x,int width,params Button[] buttons){
   int w=Math.Min(104,Math.Max(78,width/3));
   SetStepBounds(x,width-w-8);
   foreach(var button in buttons){
    button.Anchor=AnchorStyles.Top|AnchorStyles.Left;
    button.SetBounds(x+width-w,Top,w,Height);
   }
  }
  internal static int ScriptBottom(Control host){
   int bottom=host.ClientSize.Height;
   foreach(Control item in host.Controls)
    if(item.Visible&&item.Dock==DockStyle.Bottom)bottom-=item.Height;
   return bottom;
  }
  int current;
  public int Index{get{return current;}set{if(current==value&&AccessibleName!=null)return;current=value;AccessibleName=(value+1)+"/"+labels.Length+" "+labels[value]+"  "+All;Invalidate();if(list!=null)list.Invalidate();}}
  // Center the section break in the gutter, independent of the width of navigation buttons.
  sealed class SectionBreak:Control{
   internal SectionBreak(){
    Name="parameters";TabStop=false;Visible=false;Enabled=false;
    DoubleBuffered=true;ResizeRedraw=true;BackColor=Color.FromArgb(229,235,242);
   }
   protected override void OnPaint(PaintEventArgs e){
    using(var edge=new Pen(Color.FromArgb(174,189,205)))e.Graphics.DrawLine(edge,0,0,Width,0);
    using(var edge=new Pen(Color.FromArgb(202,212,224)))e.Graphics.DrawLine(edge,0,Height-1,Width,Height-1);
   }
  }
  readonly SectionBreak split=new SectionBreak();
  // Action buttons always sit just above the visible party panel, even after reparenting it.
  public void PinActions(Button primary,Button secondary=null,Button middle=null,Button alternate=null){
   var host=Parent;
   bool layingOut=false;
   Action place=()=>{
    if(layingOut||host.IsDisposed||!host.Visible)return;
    layingOut=true;
    try{
     int bottom=ScriptBottom(host);
     const int pad=14,gap=8,height=38;
     int w=host.ClientSize.Width-2*pad,y=bottom-height-10;
     if(secondary!=null){
      // Chatot and the roamer follow-up are mutually exclusive.
      Button extra=alternate!=null&&alternate.Visible?alternate:middle;
      bool three=extra!=null&&extra.Visible;
      bool followUp=three&&extra==alternate&&UI.English;
      int center=followUp?98:106;
      int left=three?(w-2*gap-center)/2:(w-gap)*46/100;
      if(followUp)left+=10;
      if(three){
       extra.SetBounds(pad+left+gap,y,center,height);
       w-=center+gap;
      }
      secondary.SetBounds(pad,y,left,height);
      w-=left+gap;
     }
     primary.SetBounds(host.ClientSize.Width-pad-w,y,w,height);
    }finally{layingOut=false;}
   };
   host.Layout+=(o,e)=>place();
   host.VisibleChanged+=(o,e)=>place();
   place();
  }
  public void HideParameters(){split.Visible=false;}
  public void ParametersAt(int y){
   split.SetBounds(0,y-2,Parent.ClientSize.Width,5);
   if(!split.Visible)split.Visible=true;
   if(Parent.Controls.GetChildIndex(split)!=0)split.BringToFront();
  }
  public StepRail(Control host,string game,params string[] titles){
   SetTheme(game);
   host.Controls.Add(split);split.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
   fullSteps=labels=titles;DoubleBuffered=true;ResizeRedraw=true;TabStop=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.ButtonMenu;
   host.Controls.Add(this);BackColor=Color.White;Index=0;
  }
  Color accent,pale,line,surface,hoverTint,selectedTint;
  static readonly Color ink=UI.Primary,muted=Color.FromArgb(83,94,108);
  Color Tint(int amount){
   int white=255*(100-amount);
   return Color.FromArgb((white+accent.R*amount)/100,(white+accent.G*amount)/100,(white+accent.B*amount)/100);
  }
  internal void SetTheme(string game){
   accent=Library.GameColor(game);
   surface=Tint(5);selectedTint=Tint(9);pale=Tint(16);hoverTint=Tint(22);line=Tint(28);
   Invalidate();if(list!=null)list.Invalidate();
  }
  static string All{get{return UI.T("全部步骤","All steps");}}
  ToolStripDropDown menu;
  Overview list;
  internal Func<int,string> Review;
  int reviewing=-1,hot=-1;
  readonly TextBox detail=new TextBox{Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,ForeColor=ink,Visible=false};
  internal void Describe(Func<string> target,Func<string> wait,Func<string> verify){
   Review=i=>i==0?target():i==labels.Length-1?verify():i==labels.Length-2?wait():null;
  }
  string Description(int i){
   string text=Review==null?null:Review(i);
   if(!String.IsNullOrWhiteSpace(text))return text;
   if(i==0)return UI.T("在结果列表中选择目标，查看对应的参数。","Select a result to see its parameters.");
   if(i==labels.Length-1)return UI.T("操作完成后，在这里核对游戏结果与目标是否一致。","After the action, compare the game result with your target.");
   if(i==labels.Length-2)return UI.T("选好目标后，按提示停在确认前的画面。","Select a target and stop at the indicated screen before confirming.");
   return labels[i]=="RTC"?UI.T("选择目标 Seed 对应的启动时间，再启动游戏。","Choose a start time for the target Seed before launching."):UI.T("选择目标 Seed，启动游戏后核对实际 Seed。","Select the target Seed and check it after launch.");
  }
  int Row(int y){return y<36||y>=36+36*labels.Length?-1:(y-36)/36;}
  void ReviewAt(int y){
   int i=Row(y);
   if(i<0)return;
   reviewing=reviewing==i?-1:i;
   ResizeMenu();
  }
  void ResizeMenu(){
   int w=Math.Max(278,Width),h=42+labels.Length*36;
   detail.Visible=false;
   if(reviewing>=0){
    detail.Text=Description(reviewing).Replace("\r\n","\n").Replace("\n","\r\n");
    detail.AccessibleName=labels[reviewing];
    int needed=TextRenderer.MeasureText(detail.Text,Font,new Size(w-32,10000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+10;
    detail.ScrollBars=needed>154?ScrollBars.Vertical:ScrollBars.None;
    detail.SetBounds(14,h+32,w-28,Math.Min(154,needed));
    h=detail.Bottom+12;
    detail.Visible=true;
   }
   var size=new Size(w,h);
   menu.Size=size;menu.Items[0].Size=size;list.Size=size;list.Invalidate();
  }
  void Hover(int i){
   if(hot==i)return;
   hot=i;list.Cursor=i<0?Cursors.Default:Cursors.Hand;list.Invalidate();
  }
  bool over;
  sealed class Overview:Control{
   readonly StepRail owner;
   internal Overview(StepRail rail){
    owner=rail;DoubleBuffered=true;BackColor=Color.White;Font=rail.Font;
   }
   protected override void OnPaint(PaintEventArgs e){owner.DrawList(e.Graphics,Width);}
  }
  void Toggle(){
   if(menu==null){
    list=new Overview(this);
    list.Controls.Add(detail);
    list.MouseMove+=(s,e)=>Hover(Row(e.Y));
    list.MouseLeave+=(s,e)=>Hover(-1);
    menu=new ToolStripDropDown{Padding=Padding.Empty,AutoSize=false};
    menu.Items.Add(new ToolStripControlHost(list){AutoSize=false,Margin=Padding.Empty,Padding=Padding.Empty});
    // Let the header click close the menu once, without reopening it on mouse-up.
    menu.Closing+=(s,e)=>{
     if(e.CloseReason==ToolStripDropDownCloseReason.AppClicked&&ClientRectangle.Contains(PointToClient(MousePosition)))
      e.Cancel=true;
    };
    menu.Closed+=(s,e)=>Invalidate();
    list.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ReviewAt(e.Y);};
    menu.KeyDown+=(s,e)=>{
     if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){
      Hover(hot<0?current:(hot+labels.Length+(e.KeyCode==Keys.Up?-1:1))%labels.Length);
     }else if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space)ReviewAt(54+36*(hot<0?current:hot));
     else return;
     e.SuppressKeyPress=true;
    };
   }
   if(menu.Visible){menu.Close();return;}
   reviewing=-1;Hover(-1);ResizeMenu();
   menu.Show(this,new Point(0,Height+3));Invalidate();
  }
  protected override void Dispose(bool disposing){
   if(disposing&&menu!=null)menu.Dispose();
   base.Dispose(disposing);
  }
  protected override void OnClick(EventArgs e){base.OnClick(e);Toggle();}
  protected override void OnKeyDown(KeyEventArgs e){
   if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter||e.KeyCode==Keys.Down){
    e.SuppressKeyPress=true;Toggle();
   }else base.OnKeyDown(e);
  }
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);over=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);over=false;Invalidate();}
  static void Pill(Graphics g,Color color,int x,int y,int w,int h){
   using(var path=new System.Drawing.Drawing2D.GraphicsPath())
   using(var brush=new SolidBrush(color)){
    path.AddArc(x,y,h,h,90,180);path.AddArc(x+w-h,y,h,h,270,180);
    path.CloseFigure();g.FillPath(brush,path);
   }
  }
  static void TextAt(Graphics g,string text,Font font,Color color,int x,int y,int w,int h,TextFormatFlags align){
   TextRenderer.DrawText(g,text,font,new Rectangle(x,y,w,h),color,align|TextFormatFlags.NoPadding|
    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
  }
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   bool open=menu!=null&&menu.Visible;
   int h=Height,d=h-8,x=Width-(Width<240?34:Math.Max(90,TextRenderer.MeasureText(All,Font).Width+31));
   Pill(g,Focused||over?accent:line,0,0,Width-1,h-1);
   Pill(g,surface,1,1,Width-3,h-3);
   using(var track=new Pen(line,2))
   using(var arc=new Pen(accent,2.6f))
   using(var small=new Font(Font.FontFamily,d*.37f,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var bold=new Font(Font,FontStyle.Bold)){
    g.DrawEllipse(track,5,4,d,d);
    g.DrawArc(arc,5,4,d,d,-90,360f*(current+1)/labels.Length);
    TextAt(g,(current+1)+"/"+labels.Length,small,ink,5,4,d,d,TextFormatFlags.HorizontalCenter);
    TextAt(g,labels[current],bold,ink,h+8,0,x-h-12,h,TextFormatFlags.Left);
    Pill(g,over||open?hoverTint:pale,x,4,Width-x-5,h-9);
    if(Width>=240)TextAt(g,All,Font,ink,x+4,0,Width-x-25,h,TextFormatFlags.HorizontalCenter);
    int cx=Width-19,cy=h/2,k=open?-2:2;
    using(var pen=new Pen(ink,1.6f))g.DrawLines(pen,new[]{new Point(cx-4,cy-k),new Point(cx,cy+k),new Point(cx+4,cy-k)});
   }
  }
  void DrawList(Graphics g,int width){
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var bold=new Font(Font,FontStyle.Bold))
   using(var track=new Pen(line,2))
   using(var active=new Pen(accent,2)){
    TextAt(g,All,bold,accent,14,0,width/2,36,TextFormatFlags.Left);
    TextAt(g,UI.T("已完成 ","Completed ")+current+"/"+labels.Length,Font,muted,width/2,0,width/2-14,36,TextFormatFlags.Right);
    int y=54+36*current;
    Pill(g,selectedTint,6,y-16,width-12,32);
    g.DrawLine(track,26,54,26,54+36*(labels.Length-1));
    g.DrawLine(active,26,54,26,y);
    for(int i=0;i<labels.Length;i++){
     int cy=54+i*36;
     bool done=i<current,now=i==current;
     if(i==hot||i==reviewing)Pill(g,i==hot?hoverTint:pale,6,cy-16,width-12,32);
     Pill(g,now?accent:done?pale:surface,15,cy-11,22,22);
     if(done)g.DrawLines(active,new[]{new Point(21,cy),new Point(25,cy+4),new Point(31,cy-4)});
     else TextAt(g,(i+1).ToString(),Font,now?Color.White:ink,15,cy-11,22,22,TextFormatFlags.HorizontalCenter);
     TextAt(g,labels[i],now?bold:Font,ink,48,cy-16,width-142,32,TextFormatFlags.Left);
     string state=now?UI.T("当前","Current"):done?UI.T("回看","Review"):UI.T("预览","Preview");
     TextAt(g,state+(i==reviewing?"  ▴":"  ›"),Font,now?accent:muted,width-100,cy-16,84,32,TextFormatFlags.Right);
    }
    int bottom=41+36*labels.Length;
    if(reviewing>=0){
     g.DrawLine(track,12,bottom,width-12,bottom);
     TextAt(g,labels[reviewing],bold,accent,14,bottom+4,width-28,24,TextFormatFlags.Left);
     bottom=list.Height-1;
    }
    using(var border=new Pen(line))g.DrawRectangle(border,0,0,width-1,bottom);
   }
  }
 }
 void UpdateIdNavigation(){
  if(idSteps==null)return;
  bool second=idSteps.Index==1;
  prev.Visible=second&&!busy;next.Visible=!second&&!busy;
  next.Enabled=loaded&&HasTid&&!busy;
  tid.Visible=!second&&!busy;sid.Visible=second&&!busy;
 }
 internal static void ArrangeLesson(PictureBox image,Label text,int x,int y,int width,int height){
  int w=image.Image==null?0:Math.Min(width*42/100,height*3/2);
  image.SetBounds(x,y,w,height);
  int inset=w==0?0:w+10;
  text.SetBounds(x+inset,y,width-inset,height);
 }
 sealed class StepHint:Label {
  readonly string[] accents={"あまいかおり","つかう","自动投球","Auto throw","はい","おわる","自动确认","监控偏移值","生成 TID","生成 SID","Generate SID","Auto confirm","Monitor offset","Generate TID","Yes"};
  public StepHint(){AutoSize=false;ForeColor=Color.FromArgb(38,53,63);BackColor=Color.White;}
  protected override void OnPaint(PaintEventArgs e){
   if(Width<=0||Height<=0)return;
   var lines=new System.Collections.Generic.List<string>();
   foreach(string paragraph in Text.Split('\n')){
    string rest=paragraph;
    while(rest.Length>1&&TextRenderer.MeasureText(e.Graphics,rest,Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width>Width){
     int cut=rest.Length-1;
     while(cut>1&&TextRenderer.MeasureText(e.Graphics,rest.Substring(0,cut),Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width>Width)cut--;
     int space=rest.LastIndexOf(' ',cut);
     if(space>0&&space>=cut/2)cut=space;
     foreach(string word in accents){
      int at=rest.IndexOf(word,StringComparison.Ordinal);
      if(at>0&&at<cut&&at+word.Length>cut)cut=at;
     }
     lines.Add(rest.Substring(0,cut));rest=rest.Substring(cut).TrimStart();
    }
    lines.Add(rest);
   }
   const TextFormatFlags flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
    TextFormatFlags.VerticalCenter|TextFormatFlags.PreserveGraphicsClipping;
   int h=Math.Min(Font.Height+4,Height/Math.Max(lines.Count,1)),y=(Height-h*lines.Count)/2;
   foreach(string line in lines){
    // Keep kana and CJK on the same baseline. Repaint the very same glyph run
    // through a clip so that emphasis never changes weight or positioning.
    var bounds=new Rectangle(0,y,Width,h);
    TextRenderer.DrawText(e.Graphics,line,Font,bounds,ForeColor,flags);
    foreach(string word in accents){
     int at=line.IndexOf(word,StringComparison.Ordinal);
     if(at<0)continue;
     int x=at==0?0:TextRenderer.MeasureText(e.Graphics,line.Substring(0,at),Font,Size.Empty,flags).Width;
     int end=TextRenderer.MeasureText(e.Graphics,line.Substring(0,at+word.Length),Font,Size.Empty,flags).Width;
     var clip=e.Graphics.Save();
     e.Graphics.IntersectClip(new Rectangle(x,y,end-x,h));
     TextRenderer.DrawText(e.Graphics,line,Font,bounds,UI.Highlight,flags);
     e.Graphics.Restore(clip);
    }
    y+=h;
   }
  }
 }
 sealed class WaitingImage:PictureBox {
  bool hover;
  public WaitingImage(){
   ResizeRedraw=true;Cursor=Cursors.Hand;BackColor=Color.White;
   MouseEnter+=(o,e)=>{hover=true;Invalidate();};
   MouseLeave+=(o,e)=>{hover=false;Invalidate();};
  }
  protected override void OnPaint(PaintEventArgs e){
   if(Image==null)return;
   int dw=Math.Min(Width,Height*Image.Width/Image.Height);
   int dh=dw*Image.Height/Image.Width;
   if(dw<1||dh<1)return;
   int x=(Width-dw)/2,y=(Height-dh)/2;
   var g=e.Graphics;
   g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
   g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
   g.DrawImage(Image,new Rectangle(x,y,dw,dh));
   int cx=x+dw-13,cy=y+13;
   g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
   using(var fill=new SolidBrush(Color.FromArgb(hover?245:175,25,31,43)))
   using(var pen=new Pen(Color.White,1.6f)){
    g.FillEllipse(fill,cx-10,cy-10,20,20);
    g.DrawLine(pen,cx-5,cy,cx+5,cy);g.DrawLine(pen,cx,cy-5,cx,cy+5);
   }
  }
  protected override void OnClick(EventArgs e){
   if(Image==null)return;
   var owner=FindForm();
   using(var popup=new Form{Text=AccessibleName??owner.Text,Icon=owner.Icon,ClientSize=new Size(720,480),StartPosition=FormStartPosition.CenterParent,KeyPreview=true}){
    var view=new PictureBox{Image=Image,Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand};
    view.Click+=(o,args)=>popup.Close();
    popup.KeyDown+=(o,args)=>{if(args.KeyCode==Keys.Escape)popup.Close();};
    popup.Controls.Add(view);popup.ShowDialog(owner);
   }
  }
 }
 internal static PictureBox StepPicture(Control parent,Func<string> title){
  var box=new WaitingImage();
  box.MouseDown+=(o,e)=>box.AccessibleName=title();
  parent.Controls.Add(box);return box;
 }
 readonly NumericUpDown sidOffset=new NumericUpDown{Maximum=10000,Font=new Font("Consolas",16)};
 PictureBox tidGuide,sidGuide;
 [DllImport("pilot_desktop.dll")] static extern int setSidDelay(uint value);
 string sidSetting;
 bool loadingOffset;
 void LoadIdGuide(string code,int rev){
  idSteps.SetTheme(code);
  foreach(var box in new[]{tidGuide,sidGuide}){
   string path=Resource(@"assets\guides\"+code+(box==tidGuide?@"\tid.png":@"\sid.png"));
   var old=box.Image;
   box.Image=GuideImages.Exists(path)?GuideImages.Load(path):null;
   if(old!=null)old.Dispose();
  }
  sidSetting=Path.Combine(root,"offsets",code+"-"+rev+"-sid.txt");
  ReloadTiming();
  layoutIds();
 }
 void BuildSteps(){
  automation.BackColor=Color.White;automation.MinimumSize=new Size(334,573);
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
  idSteps=new StepRail(automation,romCode,UI.T("TID","TID"),UI.T("SID","SID"));
  idSteps.Review=i=>i==0?UI.T("给主角取名，确认生成的 TID 后再进入下一步。","Name the player and check the TID before continuing."):UI.T("停在博士的最后一句，选择目标 SID 后再确认。","Stop at the final dialogue and choose the target SID before confirming.");
  prev=ActionBtn(automation,UI.T("上一步","Back"),()=>SelectPage(false));
  next=ActionBtn(automation,UI.T("下一步","Next"),()=>SelectPage(true));
  next.EnabledChanged+=(o,e)=>{next.BackColor=next.Enabled?blue:Color.FromArgb(233,238,243);next.ForeColor=Color.White;};

  stepTitle=new Label{Font=new Font(Font.FontFamily,14,FontStyle.Bold),ForeColor=ink};
  card.Controls.Add(stepTitle);
  foreach(Control c in new Control[]{nameHint,t,any})page1.Controls.Add(c);
  foreach(Control c in new Control[]{dialogHint,s})page2.Controls.Add(c);
  tidGuide=StepPicture(page1,()=>stepTitle.Text);
  sidGuide=StepPicture(page2,()=>stepTitle.Text);
  foreach(var box in new[]{tidGuide,sidGuide})box.Disposed+=(o,e)=>{if(box.Image!=null)box.Image.Dispose();};
  var offsetLabel=new Label{Text=UI.T("偏移值 (0 自动)","Offset (0 auto)"),ForeColor=muted};
  page2.Controls.AddRange(new Control[]{offsetLabel,sidOffset});
  sidOffset.ValueChanged+=(o,e)=>{
   if(loadingOffset||busy||sidSetting==null)return;
   if(setSidDelay((uint)sidOffset.Value)==0)return;
   selectedFrame=null;
   if(calculator!=null&&!calculator.IsDisposed)calculator.OffsetChanged();
   try{Atomic(sidSetting,Encoding.ASCII.GetBytes(sidOffset.Value.ToString()));}
   catch(IOException ex){status.Text=ex.Message;}
   catch(UnauthorizedAccessException ex){status.Text=ex.Message;}
  };
  automation.Controls.AddRange(new Control[]{tid,sid});
  var tl=new Label{Text=UI.T("目标 TID","Target TID"),ForeColor=muted};page1.Controls.Add(tl);
  var sl=new Label{Text=UI.T("目标 SID","Target SID"),ForeColor=muted};page2.Controls.Add(sl);
  foreach(Control c in new Control[]{progress,status,modeLabel}){automation.Controls.Add(c);c.BackColor=BackColor;}
  any.Text=UI.T("接受任意 TID","Any TID");
  tid.Text=UI.T("生成 TID","Generate TID");sid.Text=UI.T("生成 SID","Generate SID");
  automation.KeyPreview=true;
  automation.KeyDown+=(o,e)=>{if(busy&&e.KeyCode==Keys.Tab)e.SuppressKeyPress=true;};
  layoutIds=()=>{
   if(automation.IsDisposed||automation.WindowState==FormWindowState.Minimized)return;
   bool compact=HasTracker(automation);
   int w=automation.ClientSize.Width,h=automation.ClientSize.Height-(compact?TrackerHeight:0),inner=w-24,d=inner/2;
   idSteps.GuideNavigation(12,inner,prev,next);
   int pic=compact?Math.Max(56,Math.Min(100,h-355)):Math.Min(179,h-402);
   card.SetBounds(12,56,inner,pic+99);
   stepTitle.Visible=false;
   foreach(var p in new[]{page1,page2})p.SetBounds(0,0,inner,h-56);
   ArrangeLesson(tidGuide,nameHint,0,0,inner,pic+38);
   ArrangeLesson(sidGuide,dialogHint,0,0,inner,pic+38);
   int line=pic+48;
   idSteps.ParametersAt(card.Top+line-4);
   tl.SetBounds(0,line,inner,21);sl.SetBounds(0,line,d,21);offsetLabel.SetBounds(d+8,line,d-8,21);
   sidOffset.SetBounds(d+8,line+22,d-8,30);
   t.SetBounds(0,line+22,106,30);s.SetBounds(0,line+22,d-8,30);any.SetBounds(113,line+20,inner-113,32);
   int foot=h-50;
   tid.SetBounds(12,foot,inner,38);sid.SetBounds(12,foot,inner,38);
   stop.SetBounds(12,foot,inner,38);stop.BringToFront();
   int y=56+line+57;
   foreach(var l in new[]{progress,status,modeLabel,telemetry}){l.BackColor=Color.White;l.BringToFront();}
   progress.SetBounds(12,y,inner,23);status.SetBounds(12,y+23,inner,compact?40:44);
   modeLabel.SetBounds(12,foot-29,inner,24);
   telemetry.SetBounds(12,foot-75,inner,44);
   searchFast.SetBounds(12,foot-66,inner,32);searchFast.BringToFront();

  };
  automation.Resize+=(o,e)=>layoutIds();
  automation.VisibleChanged+=(o,e)=>{if(automation.Visible)FollowTracker(automation);};
  automation.MinimumSize=new Size(348,679);
  automation.Height+=1;SelectPage(false);
 }
 [DllImport("pilot_desktop.dll")] static extern uint sidDelay();
 [DllImport("pilot_desktop.dll")] static extern int configureID(byte[] text,UIntPtr size);
 void ReloadTiming(){
  if(busy)return;
  try{
   byte[] b=Encoding.UTF8.GetBytes(File.ReadAllText(Pilot.Resource(@"scripts\emerald_id.lua")));
   if(configureID(b,(UIntPtr)b.Length)==0){status.Text=UI.T("参数无效，保留上次设置。","Invalid parameters");return;}
   uint local;
   if(Frlg){
    // Oak's last manual text break varies with the ROM language.
    setSidDelay(0);
    foreach(string line in File.ReadLines(Resource(@"assets\gen3\offsets.txt"))){
     var fields=line.Split('|');
     if(fields.Length==4&&fields[0]==romCode&&fields[2]=="SID"&&uint.TryParse(fields[3],out local)){
      setSidDelay(local);break;
     }
    }
   }
   if(File.Exists(sidSetting)&&uint.TryParse(File.ReadAllText(sidSetting),out local))setSidDelay(local);
   loadingOffset=true;sidOffset.Value=sidDelay();loadingOffset=false;
   selectedFrame=null;
   if(calculator!=null&&!calculator.IsDisposed){calculator.OffsetChanged();status.Text=UI.T("已重载参数，SID Delay ","SID delay ")+sidDelay()+UI.T(" 帧。"," advances.");}
  }catch(Exception e){status.Text=e.Message;}
 }
 void OpenEditor(){
  if(editor!=null&&!editor.IsDisposed){editor.Show();editor.Activate();return;}
  editor=new Form{Text=UI.T("Lua 脚本","Lua Scripts"),Font=Font,Icon=Icon,ClientSize=new Size(620,485),MinimumSize=new Size(530,390)};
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
