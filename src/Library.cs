using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public sealed class Library:Form {
 readonly Color ink=Color.FromArgb(22,48,65),muted=Color.FromArgb(80,106,122),teal=Color.FromArgb(0,123,116);
 readonly Color paper=Color.FromArgb(243,248,249);
 readonly Bitmap art=Coast.Draw();
 readonly Dictionary<string,Image> covers=new Dictionary<string,Image>();
 static readonly Color ocean=Color.FromArgb(10,63,58);
 Image Cover(){
  if(Current==null)return null;
  string id=codes[Current];
  Image image;
  if(covers.TryGetValue(id,out image))return image;
  string path=Path.GetFullPath(Path.Combine(Pilot.Resource(@"assets\covers"),id+".jpg"));
  if(File.Exists(path)){
   try{using(var original=Image.FromFile(path))image=new Bitmap(original);}
   catch(Exception ex){Debug.WriteLine(ex);}
  }
  covers[id]=image;
  return image;
 }
 void Hero(Graphics g,Rectangle r){
  var cover=Cover();
  if(cover==null){
   g.InterpolationMode=InterpolationMode.NearestNeighbor;
   g.PixelOffsetMode=PixelOffsetMode.Half;
   g.DrawImage(art,r);return;
  }
  using(var bg=new LinearGradientBrush(r,ocean,Color.FromArgb(23,121,91),18f))g.FillRectangle(bg,r);
  using(var pen=new Pen(Color.FromArgb(26,190,255,211),1.5f))
   for(int i=0;i<16;i++)g.DrawEllipse(pen,r.X+161+i*8,r.Y-93+i*8,442-16*i,442-16*i);
  double scale=Math.Min(363.0/cover.Width,232.0/cover.Height);
  int w=(int)Math.Round(cover.Width*scale),h=(int)Math.Round(cover.Height*scale);
  var dest=new Rectangle(r.Right-18-w,r.Y+(r.Height-h)/2,w,h);
  Fill(g,Color.FromArgb(48,0,24,25),new Rectangle(dest.X-3,dest.Y+3,w+6,h+3),6);
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  g.PixelOffsetMode=PixelOffsetMode.HighQuality;
  g.DrawImage(cover,dest);
 }
 readonly Dictionary<string,string> codes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly List<string> games=new List<string>();
 readonly ListBox list=new ListBox();
 readonly ToolTip tip=new ToolTip();
 readonly string index=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","library.txt");
 readonly Pilot pilot;
 Button play,ids,lua;
 bool sessions;
 string active;
 List<IntPtr> windows=new List<IntPtr>();
 delegate bool WindowVisitor(IntPtr hwnd,IntPtr arg);
 [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor f,IntPtr arg);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
 [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h,StringBuilder title,int len);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 string Current{get{return list.SelectedIndex<0||sessions?null:games[list.SelectedIndex];}}
 static GraphicsPath Round(Rectangle r,int radius){
  var p=new GraphicsPath();int d=radius*2;
  p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
  p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 static void Fill(Graphics g,Color c,Rectangle rect,int radius){
  using(var path=Round(rect,radius))using(var br=new SolidBrush(c))g.FillPath(br,path);
 }
 static void Draw(Graphics g,string text,int x,int y,int w,int h,float size,Color c,bool bold=false,bool center=false){
  using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular))
  TextRenderer.DrawText(g,text,f,new Rectangle(x,y,w,h),c,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|(center?TextFormatFlags.HorizontalCenter:0));
 }
 Button Action(string label,int x,int y,int width,int height,Color bg,Color fg,System.Action click,string detail=""){
  var b=new Button{Text=label,AccessibleName=label,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=paper};
  b.SetBounds(x,y,width,height);b.FlatAppearance.BorderSize=0;
  b.Paint+=(o,e)=>{
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   bool hover=b.ClientRectangle.Contains(b.PointToClient(Cursor.Position))&&b.Enabled;
   g.Clear(paper);if(b==play){var state=g.Save();Hero(g,new Rectangle(256-x,90-y,684,268));g.Restore(state);}
   var r=new Rectangle(1,1,width-2,height-3);
   Fill(g,hover?ControlPaint.Light(bg,.12f):bg,r,12);
   if(b.Focused||hover||b.BackColor==teal){using(var path=Round(r,12))using(var pen=new Pen(teal,2))g.DrawPath(pen,path);}
   if(detail=="")Draw(g,b.Text,0,0,width,height-3,11,b.Enabled?fg:muted,true,true);
   else{
    Color accent=label.Contains("Lua")?Color.FromArgb(94,83,178):label.Contains("PF")?Color.FromArgb(26,105,171):teal;
    Fill(g,Color.FromArgb(235,243,248),new Rectangle(16,17,44,40),10);
    Draw(g,label.Contains("Lua")?"{ }":label.Contains("PF")?"PF":"ID",16,17,44,40,13,accent,true,true);
    Draw(g,label,13,68,width-28,28,12,ink,true);
    Draw(g,detail,13,99,width-21,26,9,muted);
    using(var pen=new Pen(accent,1.8f)){
     int x1=width-24;
     g.DrawLine(pen,x1-10,35,x1,25);g.DrawLine(pen,x1-10,25,x1,25);g.DrawLine(pen,x1,25,x1,35);
    }
   }
  };
  b.Click+=(o,e)=>click();Controls.Add(b);return b;
 }
 static string Code(string path){
  if(String.IsNullOrEmpty(path))return null;
  try{
   using(var s=File.OpenRead(path)){
    if(s.Length!=16777216&&s.Length!=33554432)return null;
    s.Position=172;byte[] data=new byte[4];s.Read(data,0,4);
    string id=Encoding.ASCII.GetString(data);
    return id.StartsWith("BPE")&&"JEDFIS".Contains(id.Substring(3))?id:null;
   }
  }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 static string Lang(string id){return id==null?"":new[]{"日版","英文版","德版","法版","意版","西班牙版"}["JEDFIS".IndexOf(id[3])];}
 void Register(string path){
  path=Path.GetFullPath(path);
  string code=Code(path);if(code!=null&&!codes.ContainsKey(path)){codes.Add(path,code);games.Add(path);}
 }
 void AddGame(){
  using(var dialog=new OpenFileDialog{Filter="绿宝石 ROM|*.gba",RestoreDirectory=true}){
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   if(Code(dialog.FileName)==null){MessageBox.Show(this,"目前支持 GBA 绿宝石的日、英、德、法、意、西班牙语版本。");return;}
   Register(dialog.FileName);
   try{Directory.CreateDirectory(Path.GetDirectoryName(index));File.WriteAllLines(index,games);}
   catch(Exception e){MessageBox.Show(this,e.Message);}
   Populate(false);list.SelectedIndex=games.FindIndex(x=>String.Equals(x,dialog.FileName,StringComparison.OrdinalIgnoreCase));
  }
 }
 void Populate(bool running){
  sessions=running;list.Items.Clear();windows.Clear();
  if(!running){foreach(string p in games)list.Items.Add(p);}
  else{
   EnumWindows((h,z)=>{
    var title=new StringBuilder(260);GetWindowText(h,title,title.Capacity);
    if(IsWindowVisible(h)&&title.ToString().EndsWith(" /  PokeRNGPilot")){
     uint id;GetWindowThreadProcessId(h,out id);
     try{using(var proc=Process.GetProcessById((int)id))if(proc.ProcessName=="PokeRNGPilot"||id==Process.GetCurrentProcess().Id){
      windows.Add(h);list.Items.Add(title.ToString().Split('/')[0]);}}
     catch(ArgumentException){}
    }
    return true;
   },IntPtr.Zero);
  }
  if(list.Items.Count>0)list.SelectedIndex=0;
  if(!running&&active!=null&&games.Contains(active))list.SelectedIndex=games.IndexOf(active);
  UpdateState();
 }
 void UpdateState(){
  if(play==null)return;
  foreach(Control c in Controls)if(c is Button&&(c.Text=="运行实例"||c.Text=="游戏库")){c.BackColor=(c.Text=="运行实例")==sessions?teal:paper;c.Invalidate();}
  play.Text=sessions?"切换到游戏":Current==null?"添加 ROM":Current==active?"继续游戏":"启动游戏";
  play.Enabled=!sessions||windows.Count>0;
  ids.Visible=lua.Visible=!sessions;
  tip.SetToolTip(list,Current??"");Invalidate();play.Invalidate();
 }
 void Launch(int mode){
  if(sessions){
   if(list.SelectedIndex<0)return;
   var h=windows[list.SelectedIndex];if(!IsWindowVisible(h)){Populate(true);return;}if(h==pilot.Handle)Hide();ShowWindow(h,9);SetForegroundWindow(h);return;
  }
  if(Current==null){AddGame();if(Current==null)return;}
  if(active!=null&&Current!=active){MessageBox.Show(this,"当前实例已有运行中的游戏。请选择新建实例。");return;}
  if(Code(Current)==null){MessageBox.Show(this,"找不到游戏，请重新添加 ROM。");return;}
  active=Current;Hide();pilot.EnterGame(active,mode);
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  g.DrawIcon(Icon,new Rectangle(28,23,32,32));
  Draw(g,"PokeRNGPilot",68,15,219,48,17,ink,true);
  Draw(g,sessions?"运行实例":"游戏库",28,92,194,34,16,ink,true);
  Draw(g,sessions?"已打开的模拟器":"第三世代    /    GBA",28,137,214,26,10,muted,true);
  if(list.Items.Count==0)Draw(g,sessions?"尚无运行中的游戏":"添加绿宝石 ROM 开始",26,180,211,45,10,muted);
  var area=new Rectangle(256,90,684,268);
  using(var clip=Round(area,20)){
   var state=g.Save();g.SetClip(clip);g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
   Hero(g,area);g.Restore(state);
  }
  string id=Current==null?null:codes[Current];
  Draw(g,sessions?"SESSION   /   "+windows.Count:"GEN  III     /     "+(id??"GBA"),282,116,310,28,10,Color.FromArgb(217,255,226),true);
  Draw(g,sessions?"运行中的游戏":"绿宝石",277,152,345,62,30,Color.White,true);
  Draw(g,sessions?"选择左侧窗口，回到游戏":id==null?"添加游戏或使用离线计算器":Lang(id)+"    ·    Pokémon Emerald",282,220,264,27,10,Color.White);
  Draw(g,sessions?"会话管理":"乱数工具",257,378,450,40,15,ink,true);
  if(sessions)Draw(g,"每个实例独立运行。当前版本尚未接通交换联机。",257,432,670,35,11,muted);
  Draw(g,"PokeRNGPilot     /     Gen III",26,582,315,28,9,muted);
  Draw(g,"本地游戏库     ·     ROM 保留在原位置",643,582,311,28,9,muted);
 }
 public Library(){
  Text="PokeRNGPilot   /   游戏库";StartPosition=FormStartPosition.CenterScreen;
  Font=new Font("Microsoft YaHei UI",10);BackColor=paper;ClientSize=new Size(968,624);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;DoubleBuffered=true;
  pilot=new Pilot();Icon=pilot.Icon;pilot.Home=this;
  string dir=Pilot.Resource(@"roms");
  if(Directory.Exists(dir))foreach(var f in Directory.GetFiles(dir,"*.gba"))Register(f);
  if(File.Exists(index))foreach(var f in File.ReadAllLines(index))if(File.Exists(f))Register(f);
  Action("游戏库",275,18,104,44,Color.White,ink,()=>Populate(false));
  Action("运行实例",390,18,118,44,Color.White,ink,()=>Populate(true));
  Action("＋ 添加 ROM",664,18,133,44,Color.White,ink,AddGame);
  Action("新建实例",809,18,131,44,ink,Color.White,()=>pilot.Spawn());
  list.SetBounds(24,175,210,384);list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=72;
  list.BackColor=paper;list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;
  list.DrawItem+=(o,e)=>{
   if(e.Index<0)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;bool selected=list.SelectedIndex==e.Index;
   var a=e.Bounds;a.Inflate(-1,-3);Fill(g,selected?Color.FromArgb(205,241,230):Color.White,a,12);
   if(selected)Fill(g,teal,new Rectangle(a.X+1,a.Y+15,4,36),2);
   string name=list.Items[e.Index].ToString();
   Draw(g,sessions?name:"绿宝石    "+Lang(codes[name]),a.X+13,a.Y+6,a.Width-21,28,11,selected?teal:ink,true);
   Draw(g,sessions?"切换到游戏":Path.GetFileName(name),a.X+13,a.Y+33,a.Width-21,25,9,muted);
  };
  list.SelectedIndexChanged+=(o,e)=>UpdateState();list.DoubleClick+=(o,e)=>Launch(0);Controls.Add(list);
  play=Action("启动游戏",282,272,165,53,Color.FromArgb(255,205,72),ink,()=>Launch(0));
  ids=Action("表里 ID 乱数",256,427,220,135,Color.White,ink,()=>Launch(1),"生成 TID 与 SID");
  Action("PF 计算器",488,427,220,135,Color.White,ink,()=>pilot.Offline(),"离线检索 ID 和推进数");
  lua=Action("Lua 脚本",720,427,220,135,Color.White,ink,()=>Launch(2),"随游戏打开脚本编辑器");
  AcceptButton=play;Populate(false);ActiveControl=play;
  FormClosing+=(o,e)=>{if(active!=null&&pilot.Visible&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();pilot.Activate();}};
  FormClosed+=(o,e)=>{foreach(var cover in covers.Values)if(cover!=null)cover.Dispose();art.Dispose();tip.Dispose();pilot.Dispose();};
 }
 public void Return(){Populate(false);Show();Activate();}
 public void End(){active=null;Close();}
}


