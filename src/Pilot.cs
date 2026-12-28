using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public partial class Pilot:Form {
 internal static string Resource(string name){
  var root=Environment.CurrentDirectory;
  if(!System.IO.File.Exists(System.IO.Path.Combine(root,@"assets\PokeRNGPilot.ico")))
   root=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,@"..\.."));
  return System.IO.Path.Combine(root,name);
 }
 [DllImport("pilot_desktop.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int openGame(string path);
 [DllImport("pilot_desktop.dll")] static extern int run(int k,int n,IntPtr b,[Out]uint[] info);
 [DllImport("pilot_desktop.dll")] static extern int startSearch(int kind,int t,int s);
 [DllImport("pilot_desktop.dll")] static extern void cancelSearch();
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 Bitmap image=new Bitmap(240,160,PixelFormat.Format32bppRgb);
 Timer timer=new Timer();
 uint[] data=new uint[4];
 bool loaded,paused,busy;
 uint? lastGameTid;
 bool confirmedZero;
 bool rsIdsReady;
 bool HasTrainerIds {get{return data[1]!=0||rsIdsReady;}}
 bool HasTid {get{return HasTrainerIds||data[3]!=0||confirmedZero;}}
 readonly string sessionTag="";
 [DllImport("pilot_desktop.dll")] static extern uint candidate();
 [DllImport("pilot_desktop.dll")] static extern uint advances();
 CheckBox any;
 Label nameHint,dialogHint;
 Label live,progress,clockLabel,values,modeLabel;
 DateTime started;
 Color ink=Color.FromArgb(29,42,58), muted=Color.FromArgb(91,105,122),blue=UI.Primary;
 Label TextAt(string text,int x,int y,int w,int size,bool bold){
  var l=Put(new Label(),x,y,w,30,text);l.Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);
  l.ForeColor=bold?ink:muted;return l;
 }
 void Primary(Button b){UI.PrimaryButton(b);}
 Button pause,open,tid,sid,stop;
 NumericUpDown t,s;
 Label status,stats;
 T Put<T>(T c,int x,int y,int w,int h,string caption) where T:Control {
  c.SetBounds(x,y,w,h);c.Text=caption;Controls.Add(c);return c;
 }
 Button Btn(int x,int y,int w,string label,Action act){
  Button b=Put(new Button(),x,y,w,38,label);b.FlatStyle=FlatStyle.Flat;
  b.BackColor=Color.White;b.ForeColor=ink;b.FlatAppearance.BorderColor=Color.FromArgb(205,213,223);
  b.TabStop=false;b.Click+=(o,e)=>{act();ActiveControl=null;};return b;
 }
 void RefreshButtons(){
  slotButton.Enabled=saveButton.Enabled=loadButton.Enabled=loaded&&!busy;config.Enabled=!busy;open.Enabled=!loaded;pause.Enabled=loaded&&!busy;
  tid.Enabled=sid.Enabled=loaded&&!busy&&!(showTidPause&&tidWasPaused);stop.Enabled=busy;
  sidOffset.Enabled=any.Enabled=s.Enabled=!busy;foreach(var b in new[]{tid,sid,open}){
   if(b.Enabled)Primary(b);else{b.BackColor=Color.FromArgb(232,237,244);b.FlatAppearance.BorderColor=b.BackColor;}
  }
  UpdateIdNavigation();
  t.Enabled=!busy&&!any.Checked;stop.Visible=busy;pause.Text=paused?UI.T("继续","Resume"):UI.T("暂停","Pause");
 }
 internal Library Home;
 System.IO.FileStream slotLease;
 int instanceIndex;
 void AssignSlots(){
  string basis=slotDir;
  for(int i=1;;i++){
   string folder=i==1?basis:System.IO.Path.Combine(basis,"instance-"+i);
   System.IO.Directory.CreateDirectory(folder);
   try{
    slotLease=new System.IO.FileStream(System.IO.Path.Combine(folder,"session.lock"),System.IO.FileMode.OpenOrCreate,System.IO.FileAccess.ReadWrite,System.IO.FileShare.None);
    instanceIndex=i;slotDir=folder;return;
   }catch(System.IO.IOException e){if((e.HResult&65535)!=32)throw;}
  }
 }

 internal void Offline(){
  if(FieldBusy)return;
  HideField();
  if(Visible){ShowCalc();return;}
  if(calculator==null||calculator.IsDisposed){calculator=new Calculator(this);Attach(calculator);}
  if(!calculator.Visible)calculator.Show();
  calculator.MinimumSize=new Size(390,335);
  calculator.Activate();
 }
 internal void Spawn(){NewWindow();}
 void GameOnly(){
  if(busy){automation.Activate();return;}
  automation.Hide();
  if(calculator!=null&&!calculator.IsDisposed)calculator.Hide();
  if(editor!=null&&!editor.IsDisposed)editor.Hide();
  paused=false;RefreshButtons();Activate();
 }
 internal void EnterGame(string path,int mode){
  if(!Visible)Show();
  WindowState=FormWindowState.Normal;Activate();
  if(!loaded){LoadPath(path,mode);return;}
  EnterMode(mode);
 }
 void EnterMode(int mode){
  if(mode==1)ShowCalc();
  else if(mode==2)OpenEditor();
  else GameOnly();
 }
 void LoadRom(){
  if(loading)return;
  using(var d=new OpenFileDialog()){
   d.Filter="GBA ROM|*.gba";d.InitialDirectory=Pilot.Resource(@"roms");d.RestoreDirectory=true;
   if(d.ShowDialog()!=DialogResult.OK)return;
   LoadPath(d.FileName,0);
  }
 }
 async void LoadPath(string path,int mode){
   loading=true;open.Enabled=false;Invalidate();
   int lang;
   try{
    lang=await System.Threading.Tasks.Task.Run(()=>{
     using(var sha=System.Security.Cryptography.SHA256.Create())
     using(var stream=System.IO.File.OpenRead(path))
      slotDir=System.IO.Path.Combine(root,"states",BitConverter.ToString(sha.ComputeHash(stream)).Replace("-",""));
     AssignSlots();
     return openGame(path);
    });
   }catch(Exception ex){status.Text=ex.Message;return;}
   finally{loading=false;open.Enabled=true;Invalidate();}
   if(IsDisposed)return;
   if(lang==0){if(slotLease!=null)slotLease.Dispose();status.Text=UI.T("请选择日、英、法、德、意或西班牙语版绿宝石。","Choose an Emerald ROM.");return;}
   using(var rom=System.IO.File.OpenRead(path)){rom.Position=188;LoadIdGuide("BPE"+(char)lang,rom.ReadByte());}
   if(lang==74){
    nameHint.Text=UI.T("输入名字，光标停在 おわる\n然后点击生成 TID","Highlight おわる.\nClick Generate TID.");
    dialogHint.Text=UI.T("请停在博士的最后一句\n然后点击生成 SID","Stop at the last prompt.\nClick Generate SID.");
   }
   paused=false;loaded=true;progress.Text=UI.T("已加载游戏","Game loaded");
   Text=UI.T("绿宝石 BPE","Emerald BPE")+(char)lang+sessionTag+"    存档组 "+instanceIndex+"  (PokeRNGPilot)";open.Text=UI.T("已载入","Loaded");
   status.Text=(lang==74?"":UI.T("欧美版 ID 时机待验证。","ID timing unverified."))+UI.T("选新游戏，输入名字后将光标移到结束键，先别按 A。","Highlight Done after entering a name.");
   RefreshButtons();Activate();ActiveControl=null;timer.Start();EnterMode(mode);
 }
 void Search(int kind){
  if(NativeRunning){NativeSearch(kind);return;}
  if(luaStatus()!=0){status.Text=UI.T("请先在 Lua 脚本窗口停止脚本，避免按键冲突。","Stop the Lua script first.");return;}
  if(kind==3&&!HasTid){status.Text=UI.T("尚未确认 TID，请先在取名界面生成。","Generate TID first.");return;}
  if(kind==3&&any.Checked)t.Value=actualTid;
  started=DateTime.Now;
  if(kind==3&&loaded&&(uint)t.Value!=actualTid){
   t.Value=actualTid;status.Text=UI.T("已填入当前游戏的 TID，请核对后再点生成 SID。","Check TID before generating SID.");return;
  }
  if(kind==3&&selectedFrame.HasValue){
   if(exactSid((uint)t.Value,(uint)s.Value,selectedFrame.Value)==0){status.Text=UI.T("选中帧已过或超出范围，请读取游戏后重新生成。","Read the game and regenerate.");return;}
  }else if(startSearch(kind,kind==1&&any.Checked?65536:(int)t.Value,(int)s.Value)==0){status.Text=UI.T("请核对 TID 和当前对话位置。","Check ID and dialogue.");return;}
  ClearHistory();busy=true;RefreshButtons();
 }
 void Tick(object o,EventArgs e){
  // Focus routes input only. File dialogs and tool windows must not halt the emulated clock.
  int k=0;bool gameInput=ContainsFocus && !Editing && !menu.Visible && !bar.ContainsFocus;
  if(gameInput)for(int i=0;i<10;i++)if(GetAsyncKeyState((int)keys[i])<0)k|=1<<i;
  var bits=image.LockBits(new Rectangle(0,0,240,160),ImageLockMode.ReadWrite,PixelFormat.Format32bppRgb);
  bool held=GetAsyncKeyState((int)keys[10])<0;
  bool fast=turbo||(gameInput&&held);
  bool boost=busy&&(searchFast.Checked||fast||(automation.ContainsFocus&&held));
  int frames=advance?1:paused?0:fast?multiplier:1;

  if(busy)frames=boost?-1:0;
  advance=false;
  int r=0;
  if(record&&!busy&&frames>0){
   for(int j=0;j<frames;j++){Remember();r=run(k,1,bits.Scan0,data);}
  }else r=run(k,frames,bits.Scan0,data);
  image.UnlockBits(bits);
  if(busy){
   if(r==1){
    double seconds=Math.Max(0.01,(DateTime.Now-started).TotalSeconds);
    progress.Text=String.Format(UI.T("{0}  {1:N0} 次   {2:F0} 次/秒","{0}  {1:N0} tries   {2:F0}/s"),boost?UI.T("加速","Fast forward"):UI.T("检索","Search"),data[2],data[2]/seconds);
    status.Text=String.Format(UI.T("目标 {0:D5}    最近一次 {1:D5}\n已用 {2:mm\\:ss}   {3}","Target {0:D5}   Last {1:D5}\n{2:mm\\:ss}   {3}"),(int)t.Value,candidate(),DateTime.Now-started,boost?UI.T("加速中","Fast forward"):UI.T("按住 Tab 加速","Hold Tab"));
   }else if(r==3){
    progress.Text=UI.T("正在等待生成 SID","Advancing SID");status.Text=UI.T("剩余 ","Remaining ")+data[2].ToString("N0")+UI.T(" 帧"," frames");
   }else{
    busy=false;paused=true;
    if(r==4)lastGameTid=null;
    if(r==2){confirmedZero=data[3]==0;t.Value=data[3];lastGameTid=null;SelectPage(true);}
    RefreshButtons();
    progress.Text=r==2?UI.T("TID 已生成   ","TID ")+data[3].ToString("D5"):r==4?UI.T("两项 ID 已验证","Both IDs verified"):UI.T("已回退","Restored");
    status.Text=r==2?UI.T("按 P 继续对话，在博士最后一句停下。","Press P to resume."):r==4?UI.T("游戏内读数与目标一致。按 P 继续。","IDs verified. Press P."):r==-2?UI.T("未检测到 TID 生成。请把光标放在取名界面的确定键上。","Highlight Done first."):UI.T("本次未命中，请检查目标和对话位置。","Target missed");
   }
  }
  if(!busy&&actualTid!=0)confirmedZero=false;
  UpdateIdNavigation();
  uint? current=HasTid?(uint?)actualTid:null;
  if(!busy&&lastGameTid!=current){
   lastGameTid=current;
   if(current.HasValue&&any.Checked)t.Value=actualTid;
   if(calculator!=null&&!calculator.IsDisposed&&calculator.Visible)calculator.ReadGame();
  }
  live.Text=frameNumber().ToString("N0");
  values.Text=advances().ToString("N0");
  stats.Text=data[0].ToString("X8");
  clockLabel.Text=epoch.AddSeconds(gameTime()).ToLocalTime().ToString("MM-dd HH:mm:ss");
  modeLabel.Text=String.Format("{0}     TID  {1}    SID  {2}",busy?(boost?UI.T("加速中","Fast forward"):UI.T("搜索中","Searching")):paused?UI.T("已暂停","Paused"):fast?UI.T("加速 ×","Speed ×")+multiplier:UI.T("运行中","Running"),HasTid?actualTid.ToString("D5"):"—",data[1]==0?"—":(data[1]>>16).ToString("D5"));
  if(luaStatus()!=0&&++refresh%6==0)UpdateConsole();
  if(r!=1)Invalidate(video);
 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  using(var brush=new SolidBrush(Color.FromArgb(25,32,43)))e.Graphics.FillRectangle(brush,video);
  if(!loaded||frameNumber()<16){
   string msg=loading||loaded?UI.T("正在启动绿宝石…","Starting Emerald…"):UI.T("请先打开《绿宝石》ROM","Open Emerald");
   TextRenderer.DrawText(e.Graphics,msg,Font,video,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);return;
  }
  e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
  e.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
  e.Graphics.DrawImage(image,video);
 }
 public Pilot(){
  Icon=new Icon(Pilot.Resource(@"assets\PokeRNGPilot.ico"));
  Text=UI.T("模拟器","Emulators")+sessionTag+"  (PokeRNGPilot)";ClientSize=new Size(1050,642);StartPosition=FormStartPosition.CenterScreen;
  FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;DoubleBuffered=true;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
  BackColor=Color.FromArgb(240,243,247);ForeColor=ink;
  open=Btn(20,38,151,UI.T("打开 ROM…","Open ROM…"),LoadRom);Primary(open);
  pause=Btn(179,38,108,UI.T("暂停","Pause"),()=>{paused=!paused;RefreshButtons();});
  modeLabel=TextAt(UI.T("未加载游戏","No game"),621,48,310,10,false);modeLabel.BackColor=Color.White;
  headings[0]=TextAt(UI.T("模拟帧","Frame"),20,584,150,9,false);
  headings[1]=TextAt(UI.T("RNG 帧数","Advances"),180,584,145,9,false);
  headings[2]=TextAt(UI.T("当前 Seed","Current Seed"),340,584,148,9,false);
  headings[3]=TextAt(UI.T("模拟时钟","RTC"),514,584,220,9,false);
  live=Put(new Label(),20,606,154,32,"—");
  values=Put(new Label(),180,606,155,32,"—");
  stats=Put(new Label(),340,606,155,32,"—");
  clockLabel=Put(new Label(),514,606,226,32,"—");
  foreach(var l in new[]{live,values,stats,clockLabel})l.Font=new Font("Consolas",15,FontStyle.Bold);
  t=Put(new NumericUpDown(),784,191,142,36,"");s=Put(new NumericUpDown(),944,191,142,36,"");
  t.Font=s.Font=new Font("Consolas",16);t.Text=s.Text="0";t.TabStop=s.TabStop=false;t.Maximum=s.Maximum=65535;
  any=Put(new CheckBox(),784,236,300,30,UI.T("接受任意 TID，只指定 SID","Any TID"));
  any.Checked=true;any.TabStop=false;any.CheckedChanged+=(o,e)=>{RefreshButtons();ActiveControl=null;};
  tid=Btn(932,295,154,UI.T("生成 TID","Generate TID"),()=>Search(1));Primary(tid);
  nameHint=new StepHint{Text=UI.T("输入名字，光标停在确定键上\n然后点击生成 TID","Highlight Done.\nClick Generate TID.")};
  sid=Btn(932,400,154,UI.T("生成 SID","Generate SID"),()=>Search(3));Primary(sid);
  dialogHint=new StepHint{Text=UI.T("停在博士邀请你去研究所的最后一句。","Stop at the final prompt.")};
  progress=TextAt(UI.T("等待游戏","Waiting"),784,513,306,11,true);
  status=Put(new Label(),784,545,306,56,UI.T("打开绿宝石 ROM，选择新游戏。","Choose New Game."));
  status.ForeColor=muted;
  stop=new Button{Text=UI.T("停止并回退","Stop and restore"),TabStop=false,FlatStyle=FlatStyle.Flat,BackColor=Color.White};
  stop.Click+=(o,e)=>{if(NativeRunning){NativeSearch(9);return;}cancelSearch();busy=false;paused=true;progress.Text=UI.T("搜索已停止","Stopped");status.Text=UI.T("已恢复搜索前的状态。","Restored");RefreshButtons();};
  foreach(Control c in Controls)if(c.Left>=760&&!(c is Button))c.BackColor=Color.White;
  ControlsInit();
  InitMenu();SplitWindows();
  Disposed+=(o,e)=>{if(slotLease!=null)slotLease.Dispose();};
  MouseDown+=(o,e)=>ActiveControl=null;
  timer.Interval=16;timer.Tick+=Tick;RefreshButtons();
 }
}
internal static class GuideImages {
 static readonly System.Reflection.Assembly assembly=typeof(GuideImages).Assembly;
 static readonly System.Collections.Generic.Dictionary<string,string> names=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 static GuideImages(){
  foreach(string name in assembly.GetManifestResourceNames())
   if(name.StartsWith("guides/",StringComparison.Ordinal))names[name.Substring(7)]=name;
 }
 static string Embedded(string path){
  if(String.IsNullOrEmpty(path))return null;
  string key=System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path))+"/"+System.IO.Path.GetFileName(path),name;
  return names.TryGetValue(key,out name)?name:null;
 }
 internal static bool Exists(string path){
  if(Embedded(path)!=null)return true;
  if(!System.IO.File.Exists(path))return false;
  using(var external=Load(path))return external!=null;
 }
 internal static Bitmap Load(string path){
  if(System.IO.File.Exists(path)){
   try{using(var image=Image.FromFile(path))return new Bitmap(image);}
   catch(System.IO.IOException){}
   catch(UnauthorizedAccessException){}
   catch(ArgumentException){}
   catch(OutOfMemoryException){} // GDI+ returns this for invalid image data.
  }
  string key=Embedded(path);
  if(key==null)return null;
  using(var stream=assembly.GetManifestResourceStream(key))
  using(var image=Image.FromStream(stream))return new Bitmap(image);
 }
 internal static string[] Entries(string folder,bool directories){
  var paths=new System.Collections.Generic.SortedSet<string>(StringComparer.OrdinalIgnoreCase);
  if(System.IO.Directory.Exists(folder))paths.UnionWith(directories?System.IO.Directory.GetDirectories(folder):System.IO.Directory.GetFiles(folder,"*.png"));
  foreach(string key in names.Keys){
   string[] parts=key.Split('/');
   if(directories||String.Equals(parts[0],System.IO.Path.GetFileName(folder),StringComparison.OrdinalIgnoreCase))
    paths.Add(System.IO.Path.Combine(folder,parts[directories?0:1]));
  }
  string[] entries=new string[paths.Count];paths.CopyTo(entries);return entries;
 }
}
