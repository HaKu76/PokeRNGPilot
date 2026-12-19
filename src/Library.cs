using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public sealed partial class Library:Form {
 readonly Color ink=Color.FromArgb(33,37,44),muted=Color.FromArgb(93,100,111);
 readonly Color paper=Color.White;
 Color gameAccent {get{return sessions||Current==null?ink:Platinum?Color.FromArgb(66,78,99):Color.FromArgb(0,123,116);}}
 readonly Dictionary<string,Image> covers=new Dictionary<string,Image>();

 Image Cover(){
  if(Current==null)return null;
  string id=codes[Current];
  Image image;
  if(covers.TryGetValue(id,out image))return image;
  string path=Path.GetFullPath(Path.Combine(Pilot.Resource(@"assets\covers"),(id.StartsWith("BPE")?"BPEJ":"CPUJ")+".jpg"));
  if(File.Exists(path)){
   try{using(var original=Image.FromFile(path))image=new Bitmap(original);}
   catch(Exception ex){Debug.WriteLine(ex);}
  }
  covers[id]=image;
  return image;
 }
 void Hero(Graphics g,Rectangle r){
  var cover=Cover();
  using(var brush=new SolidBrush(Platinum?Color.FromArgb(234,236,240):Color.FromArgb(232,244,236)))g.FillRectangle(brush,r);
  if(cover==null)return;
  double scale=Math.Min(363.0/cover.Width,232.0/cover.Height);
  int w=(int)Math.Round(cover.Width*scale),h=(int)Math.Round(cover.Height*scale);
  var dest=new Rectangle(r.Right-18-w,r.Y+(r.Height-h)/2,w,h);
  Fill(g,Color.FromArgb(48,0,0,0),new Rectangle(dest.X-3,dest.Y+3,w+6,h+3),6);
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  g.PixelOffsetMode=PixelOffsetMode.HighQuality;
  g.DrawImage(cover,dest);
 }
 readonly Dictionary<string,string> codes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly List<string> games=new List<string>();
 const int playWidth=165;
 readonly ComboBox version=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
 readonly List<string> variants=new List<string>();
 readonly Dictionary<string,string> chosen=new Dictionary<string,string>();
 string activeCode;
 readonly ListBox list=new ListBox();
 readonly ToolTip tip=new ToolTip();
 readonly string index=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","library.txt");
 readonly Pilot pilot;
 Button starter,remove,empty,play,ids,pf,capture,saves;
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
 string Current{get{return sessions||version.SelectedIndex<0?null:variants[version.SelectedIndex];}}
 string GroupOf(string path){return codes[path].Substring(0,3);}
 void SelectGroup(){
  version.Items.Clear();variants.Clear();
  if(sessions||list.SelectedIndex<0){UpdateState();return;}
  string group=(string)list.SelectedItem;
  variants.AddRange(games.FindAll(path=>GroupOf(path)==group));
  foreach(string path in variants){
   string id=codes[path];
   string suffix=variants.FindAll(x=>codes[x]==id).Count>1?"    "+Path.GetFileName(path):"";
   version.Items.Add(Lang(id)+"    "+id+suffix);
  }
  string previous;
  chosen.TryGetValue(group,out previous);
  version.SelectedIndex=Math.Max(0,variants.IndexOf(previous));
 }
 void SelectRom(string path){
  if(path==null||!codes.ContainsKey(path))return;
  list.SelectedItem=GroupOf(path);
  version.SelectedIndex=variants.FindIndex(x=>String.Equals(x,path,StringComparison.OrdinalIgnoreCase));
 }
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
   bool tab=label==UI.T("运行实例","Sessions")||label==UI.T("游戏库","Library");
   bool activeTab=tab&&(sessions==(label==UI.T("运行实例","Sessions")));
   bool primary=b==play||b==empty;
   var tint=Color.FromArgb(243,245,247);
   g.Clear(primary?(hover?ControlPaint.Light(ink,.16f):ink):hover?tint:paper);
   if(activeTab)g.FillRectangle(Brushes.Black,15,height-3,width-30,3);
   if(detail=="")Draw(g,b.Text,0,0,width,height-2,10.5f,primary?Color.White:b==remove?muted:ink,activeTab||primary,true);
   else{
    g.DrawLine(Pens.Gainsboro,0,0,width,0);
    Draw(g,b.Text,4,0,185,height,11,ink,true);

    using(var pen=new Pen(hover?ink:muted,1.5f)){
     int end=width-16,mid=height/2;
     g.DrawLines(pen,new[]{new Point(end-5,mid-5),new Point(end,mid),new Point(end-5,mid+5)});
    }
   }
   if(b.Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(3,3,width-6,height-6));
  };
  b.Click+=(o,e)=>click();Controls.Add(b);return b;
 }
 static string Code(string path){
  if(String.IsNullOrEmpty(path))return null;
  try{
   using(var s=File.OpenRead(path)){
    if(Path.GetExtension(path).Equals(".nds",StringComparison.OrdinalIgnoreCase)){
     byte[] header=new byte[16];
     if(s.Length!=134217728||s.Read(header,0,16)!=16)return null;
     string code=Encoding.ASCII.GetString(header,12,4);
     return code.StartsWith("CPU")&&"JEPDFISK".Contains(code[3].ToString())?code:null;
    }
    if(s.Length!=16777216&&s.Length!=33554432)return null;
    s.Position=172;byte[] data=new byte[4];s.Read(data,0,4);
    string id=Encoding.ASCII.GetString(data);
    return id.StartsWith("BPE")&&"JEDFIS".Contains(id.Substring(3))?id:null;
   }
  }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 static string Lang(string id){return id==null?"":new[]{UI.T("日版","Japanese"),UI.T("英文版","English"),UI.T("德版","German"),UI.T("法版","French"),UI.T("意版","Italian"),UI.T("西班牙版","Spanish"),UI.T("韩版","Korean"),UI.T("英文版","English")}["JEDFISKP".IndexOf(id[3])];}
 void Register(string path){
  path=Path.GetFullPath(path);
  string code=Code(path);if(code!=null&&!codes.ContainsKey(path)){codes.Add(path,code);games.Add(path);}
 }
 void ChangeLibrary(string path,bool add){
  var entries=File.Exists(index)?new List<string>(File.ReadAllLines(index)):new List<string>();
  entries.RemoveAll(f=>String.Equals(f,path,StringComparison.OrdinalIgnoreCase));
  if(add)entries.Add(path);
  Pilot.Atomic(index,new UTF8Encoding(false).GetBytes(string.Join(Environment.NewLine,entries)));
  string group=add?null:GroupOf(path);
  if(add)Register(path);
  else{list.SelectedIndex=-1;games.Remove(path);codes.Remove(path);}
  Populate(false);
  if(add)SelectRom(path);else if(list.Items.Contains(group))list.SelectedItem=group;
 }
 void RemoveGame(){
  string path=Current;
  if(path==null)return;
  if(MessageBox.Show(this,UI.T("从游戏库移除以下游戏？\n","Remove this game from the library?\n")+path+UI.T("\n\nROM 和存档都会保留，正在运行的游戏不受影响。","\n\nROMs, saves and running games will be kept."),UI.T("移除游戏","Remove game"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  try{ChangeLibrary(path,false);}catch(Exception ex){MessageBox.Show(this,ex.Message);}
 }
 void About(){
  using(var dialog=new Form{Text=UI.T("关于 PokeRNGPilot","About PokeRNGPilot"),Icon=Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(510,396),Font=Font,BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
   Action<string,string,int,int> link=(name,url,x,y)=>{
    var item=new LinkLabel{Text=name,AutoSize=true,LinkColor=ink,LinkBehavior=LinkBehavior.HoverUnderline,Location=new Point(x,y)};
    item.LinkClicked+=(o,e)=>{try{Process.Start(url);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};
    dialog.Controls.Add(item);
   };
   string github="https://github.com/";
   link("PokeRNGPilot",github+"HaKu76/PokeRNGPilot",22,19);
   int row=61;
   Action<string,string,string> credit=(title,name,repo)=>{
    dialog.Controls.Add(new Label{Text=title,ForeColor=muted,AutoSize=true,Location=new Point(22,row)});
    link(name,repo.StartsWith("https:")?repo:github+repo,155,row);row+=32;
   };
   credit(UI.T("乱数计算","RNG calculations"),"PokéFinder","Admiral-Fish/PokeFinder");
   credit(UI.T("ID 与图标","IDs and icon"),"PokeRNGKit","HaKu76/PokeRNGKit");
   credit(UI.T("模拟器","Emulators"),"mGBA","mgba-emu/mgba");link("melonDS",github+"melonDS-emu/melonDS",270,row-32);
   credit(UI.T("脚本","Scripts"),"PokeLua","Real96/PokeLua");link("LuaScripts",github+"DevonStudios/LuaScripts",270,row-32);
   credit(UI.T("教程","Guides"),"Pokémon RNG Guides","zaksabeast/PokemonRNGGuides");link(UI.T("中文版","Chinese"),github+"HaKu76/PokemonRNGGuides_CHN",365,row-32);
   credit(UI.T("游戏资料","Game data"),"pokeplatinum","pret/pokeplatinum");link("pokeheartgold",github+"pret/pokeheartgold",310,row-32);
   credit(UI.T("运行库","Libraries"),"Lua","https://www.lua.org/");link("SDL",github+"libsdl-org/SDL",222,row-32);link("Qt","https://www.qt.io/",288,row-32);link("libepoxy",github+"anholt/libepoxy",350,row-32);
   link(UI.T("全部引用与鸣谢","Full credits"),Pilot.Resource("CREDITS.md"),22,338);
   link(UI.T("开源许可","Licenses"),Pilot.Resource("licenses"),209,338);
   dialog.ShowDialog(this);
  }
 }
 void AddGame(){
  using(var dialog=new OpenFileDialog{Filter=UI.T("绿宝石 / 白金|*.gba;*.nds","Emerald / Platinum|*.gba;*.nds"),RestoreDirectory=true}){
   var romDir=Directory.Exists(Pilot.Resource("roms"))?Pilot.Resource("roms"):Path.GetFullPath(@"..\roms");
   if(Directory.Exists(romDir))dialog.InitialDirectory=romDir;
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   if(Code(dialog.FileName)==null){MessageBox.Show(this,UI.T("目前支持 GBA 绿宝石的日、英、德、法、意、西班牙语版本，以及 NDS 白金的日、英、德、法、意、西、韩版。","Choose an Emerald or Platinum ROM."));return;}
   try{ChangeLibrary(dialog.FileName,true);}
   catch(Exception e){MessageBox.Show(this,e.Message);return;}

  }
 }
 void Populate(bool running){
  list.SelectedIndex=-1;sessions=running;list.Items.Clear();windows.Clear();
  if(!running){foreach(string p in games)if(!list.Items.Contains(GroupOf(p)))list.Items.Add(GroupOf(p));}
  else{
   EnumWindows((h,z)=>{
    var title=new StringBuilder(260);GetWindowText(h,title,title.Capacity);
    if(IsWindowVisible(h)&&title.ToString().EndsWith(" (PokeRNGPilot)")){
     uint id;GetWindowThreadProcessId(h,out id);
     try{using(var proc=Process.GetProcessById((int)id))if(proc.ProcessName=="PokeRNGPilot"||id==Process.GetCurrentProcess().Id){
      windows.Add(h);list.Items.Add(title.ToString().Replace(" (PokeRNGPilot)",""));}}
     catch(ArgumentException){}
    }
    return true;
   },IntPtr.Zero);
  }
  if(running&&pilot.NativeRunning){pilot.native.Refresh();windows.Add(pilot.native.MainWindowHandle);list.Items.Add(UI.T("绿宝石 ","Emerald ")+activeCode+"  #"+pilot.native.Id);}
  if(running&&RunningPt){nds.Refresh();if(nds.MainWindowHandle!=IntPtr.Zero){windows.Add(nds.MainWindowHandle);list.Items.Add(UI.T("白金 ","Platinum ")+ptCode+"  #"+nds.Id);}}
  if(list.Items.Count>0)list.SelectedIndex=0;
  if(!running)SelectRom(active);
  UpdateState();
 }
 void UpdateState(){
  if(play==null||empty==null)return;
  bool blank=!sessions&&games.Count==0;
  empty.Visible=blank;
  list.Visible=!blank&&list.Items.Count>0;
  version.Visible=!blank&&Current!=null&&variants.Count>1;
  if(blank)play.Visible=remove.Visible=ids.Visible=starter.Visible=pf.Visible=capture.Visible=saves.Visible=false;
  AcceptButton=blank?empty:play;
  if(blank){Invalidate(true);return;}

  foreach(Control c in Controls)if(c is Button)c.Invalidate();
  play.Text=sessions?UI.T("切换到游戏","Switch to game"):Current==null?UI.T("添加 ROM","Add ROM"):Current==active?UI.T("继续游戏","Continue"):UI.T("启动游戏","Start game");
  play.Visible=play.Enabled=!sessions||windows.Count>0;
  play.Location=sessions?new Point(775,94):new Point(314,278);
  list.SetBounds(16,sessions?162:138,sessions?936:234,400);

  list.Invalidate();
  ids.Visible=starter.Visible=pf.Visible=Current!=null&&!Platinum;
  saves.Visible=Platinum;
  capture.Visible=Platinum&&codes[Current]=="CPUJ";
  remove.Visible=!sessions;
  if(Platinum&&RunningPt&&Current==ptGame)play.Text=UI.T("继续游戏","Continue");
  tip.SetToolTip(version,Current??"");Invalidate();play.Invalidate();
 }
 internal void LaunchStaticGame(string path){
  if(path==null||Current!=path){Show();Activate();return;}
  Launch(0);
 }
 void Launch(int mode){
  if(sessions){
   if(list.SelectedIndex<0)return;
   var h=windows[list.SelectedIndex];if(!IsWindowVisible(h)){Populate(true);return;}if(h==pilot.Handle)Hide();ShowWindow(h,9);SetForegroundWindow(h);return;
  }
  if(Current==null){AddGame();if(Current==null)return;}
  if(active!=null&&Current!=active){MessageBox.Show(this,UI.T("当前实例已有运行中的游戏。请选择新建实例。","Use a new instance to run another game."));return;}
  if(Code(Current)==null){MessageBox.Show(this,UI.T("找不到游戏，请重新添加 ROM。","ROM missing. Add the game again."));return;}
  if(Platinum){OpenPlatinum(mode==1);return;}
  if(mode==4&&!pilot.NativeRunning){pilot.SetStaticRom(Current);pilot.OpenStarter();return;}
  if(mode==1&&codes[Current]!="BPEJ"&&pilot.NativeRunning){
   MessageBox.Show(this,UI.T("当前版本的 ID 乱数需要单独启动。请先保存游戏并关闭 mGBA，再从游戏库打开表里 ID 乱数。","Save and close mGBA before opening Trainer IDs for this version."),UI.T("表里 ID 乱数","Trainer IDs"));
   return;
  }
  if(codes[Current]=="BPEJ"||mode!=1){
   try{
    pilot.NativeGame(Current,mode);
    if(pilot.NativeRunning){active=Current;activeCode=codes[Current];UpdateState();if(mode==0){ShowWindow(pilot.native.MainWindowHandle,9);SetForegroundWindow(pilot.native.MainWindowHandle);}}
   }catch(Exception ex){MessageBox.Show(this,ex.Message);}
   return;
  }
  active=Current;Hide();pilot.EnterGame(active,mode);
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  g.DrawIcon(Icon,new Rectangle(28,23,32,32));
  Draw(g,"PokeRNGPilot",68,15,219,48,17,ink,true);
  g.DrawLine(Pens.Gainsboro,0,72,968,72);
  if(!sessions&&games.Count==0)return;
  if(sessions){
   Draw(g,UI.T("运行实例   ","Sessions   ")+windows.Count,24,96,410,45,15,ink,true);
   if(windows.Count==0)Draw(g,UI.T("尚无运行中的游戏","No games running"),24,225,920,50,12,muted,false,true);
   return;
  }
  g.DrawLine(Pens.Gainsboro,266,73,266,624);
  Draw(g,UI.T("本地游戏   ","Games   ")+list.Items.Count,22,92,222,34,10,muted,true);
  if(Current==null)return;
  var area=new Rectangle(290,98,654,268);
  Hero(g,area);
  Draw(g,Platinum?"Nintendo DS":"Game Boy Advance",311,125,242,26,10,gameAccent,true);
  Draw(g,Platinum?UI.T("白金","Platinum"):UI.T("绿宝石","Emerald"),306,154,242,62,28,ink,true);
  if(variants.Count==1)Draw(g,version.Text,311,224,playWidth,30,10,muted);

  Draw(g,UI.T("工具","Tools"),290,380,245,40,11,muted,true);
  if(Platinum&&!capture.Visible)Draw(g,UI.T("捕捉计算器仅支持日版白金","Japanese Platinum only"),294,427,630,55,10,muted);
 }
 public Library(){
  Text="PokeRNGPilot";StartPosition=FormStartPosition.CenterScreen;
  Font=new Font("Microsoft YaHei UI",10);BackColor=paper;ClientSize=new Size(968,624);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;DoubleBuffered=true;
  pilot=new Pilot();Icon=pilot.Icon;pilot.Home=this;
  if(File.Exists(index))foreach(var f in File.ReadAllLines(index))if(File.Exists(f))Register(f);
  Action(UI.T("关于","About"),898,18,70,44,Color.White,ink,About);
  Action(UI.T("游戏库","Library"),243,18,75,44,Color.White,ink,()=>Populate(false));
  Action(UI.T("运行实例","Sessions"),318,18,85,44,Color.White,ink,()=>Populate(true));
  Action(UI.T("键盘设置","Keyboard"),403,18,90,44,Color.White,ink,pilot.Keyboard);
  Action(UI.T("＋ 添加 ROM","+ Add ROM"),493,18,100,44,Color.White,ink,AddGame);
  Action(UI.T("新建实例","New instance"),690,18,116,44,ink,Color.White,()=>pilot.Spawn());
  Action(UI.T("ROM 校验","Verify ROM"),593,18,97,44,Color.White,ink,VerifyRoms);
  var language=Action(UI.T("语言","Language"),806,18,92,44,Color.White,ink,()=>{});
  language.Click+=(o,e)=>{
   var menu=new ContextMenuStrip();
   foreach(string name in new[]{"简体中文","English"}){
    bool english=name=="English";
    var item=new ToolStripMenuItem(name){Checked=UI.English==english};
    item.Click+=(sender,args)=>{
     if(UI.English==english)return;
     UI.SelectLanguage(english);
     if(pilot.NativeRunning||RunningPt||pilot.Visible){MessageBox.Show(this,UI.T("下次启动生效","Applied on next launch"));return;}
     Application.Restart();
    };
    menu.Items.Add(item);
   }
   menu.Closed+=(sender,args)=>BeginInvoke(new MethodInvoker(menu.Dispose));
   menu.Show(language,0,language.Height);
  };
  list.SelectionMode=SelectionMode.One;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=72;
  list.BackColor=paper;list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;
  list.MouseUp+=(o,e)=>{
   if(sessions||e.Button!=MouseButtons.Right)return;
   int row=list.IndexFromPoint(e.Location);
   if(row<0)return;
   list.SelectedIndex=row;
   var menu=new ContextMenuStrip();
   menu.Items.Add(UI.T("从游戏库移除    Del","Remove from library    Del"),null,(sender,args)=>RemoveGame());
   menu.Closed+=(sender,args)=>BeginInvoke(new MethodInvoker(menu.Dispose));
   menu.Show(list,e.Location);
  };
  list.KeyDown+=(o,e)=>{if(!sessions&&e.KeyCode==Keys.Delete){e.SuppressKeyPress=true;RemoveGame();}};
  list.DrawItem+=(o,e)=>{
   if(e.Index<0)return;
   var g=e.Graphics;bool selected=(e.State&DrawItemState.Selected)!=0;
   var a=e.Bounds;
   g.FillRectangle(Brushes.White,a);
   a.Inflate(0,-2);
   if(selected)using(var brush=new SolidBrush(ink))g.FillRectangle(brush,a);
   string name=list.Items[e.Index].ToString();
   string code=sessions?"":name;
   Draw(g,sessions?name:code.StartsWith("CPU")?UI.T("白金","Platinum"):UI.T("绿宝石","Emerald"),a.X+11,a.Y+6,a.Width-22,29,11,selected?Color.White:ink,true);
   Draw(g,sessions?UI.T("切换到游戏","Switch to game"):(code=="CPU"?"NDS":"GBA"),a.X+11,a.Y+34,a.Width-22,25,9,selected?Color.Gainsboro:muted);
  };
  version.SetBounds(314,224,playWidth,32);
  version.SelectedIndexChanged+=(o,e)=>{
   if(Current!=null)chosen[GroupOf(Current)]=Current;
   UpdateState();
  };
  Controls.Add(version);
  list.SelectedIndexChanged+=(o,e)=>SelectGroup();list.DoubleClick+=(o,e)=>Launch(0);Controls.Add(list);
  play=Action(UI.T("启动游戏","Start game"),282,272,playWidth,53,Color.FromArgb(255,205,72),ink,()=>Launch(0));
  starter=Action(UI.T("定点乱数","Static Encounters"),290,478,654,45,Color.White,ink,()=>Launch(4),"starter");
  ids=Action(UI.T("表里 ID 乱数","Trainer IDs"),290,433,654,45,Color.White,ink,()=>Launch(1),UI.T("生成 TID 与 SID","Generate TID and SID"));
  pf=Action("PokéFinder",290,523,654,45,Color.White,ink,()=>pilot.Offline(),UI.T("离线检索 ID 和推进数","Find IDs and advances"));
  capture=Action(UI.T("捕捉计算器","Capture"),290,433,654,45,Color.White,ink,()=>Launch(1),UI.T("野生单打  各球种捕获预测","Wild singles"));
  saves=Action(UI.T("电池存档","Battery saves"),290,478,654,45,Color.White,ink,OpenSaves,UI.T("打开 melonDS 存档目录  .sav","Open saves"));
  remove=Action(UI.T("移除当前版本","Remove version"),16,554,234,44,Color.White,ink,RemoveGame);
  empty=Action(UI.T("请添加游戏 ROM","Add a game ROM"),374,324,220,48,Color.White,gameAccent,AddGame);
  Populate(false);ActiveControl=games.Count==0?empty:play;
  FormClosing+=(o,e)=>{if(active!=null&&pilot.Visible&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();pilot.Activate();}};
  FormClosed+=(o,e)=>{foreach(var cover in covers.Values)if(cover!=null)cover.Dispose();tip.Dispose();pilot.Dispose();};
 }
 public void Return(){Populate(false);Show();Activate();}
 public void EndNative(){active=null;UpdateState();}
 public void End(){active=null;Close();}
}


