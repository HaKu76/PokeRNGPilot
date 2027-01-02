using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern int snapshotSize();
 [DllImport("pilot_desktop.dll")] static extern int snapshot([In,Out] byte[] bytes,int size,int restore);
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot");
 string slotDir;
 int slot=1;
 Button slotButton,saveButton,loadButton,config;

 static readonly string[] actions={"A","B","Select","Start",UI.T("右","Right"),UI.T("左","Left"),UI.T("上","Up"),UI.T("下","Down"),"R","L",UI.T("快进","Fast fwd"),UI.T("暂停","Pause")};
 static readonly Keys[] defaults={Keys.Z,Keys.X,Keys.Back,Keys.Enter,Keys.Right,Keys.Left,Keys.Up,Keys.Down,Keys.S,Keys.A,Keys.Space,Keys.P};
 Keys[] keys=(Keys[])defaults.Clone();
 string keyFile=Path.Combine(root,"keys.txt");
 bool Editing {get{return t.ContainsFocus||s.ContainsFocus;}}
 internal static void Atomic(string path,byte[] data){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string tmp=path+"."+Guid.NewGuid()+".tmp";
  try{
   File.WriteAllBytes(tmp,data);
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void State(bool load){
  if(!loaded||busy)return;
  try{
   string path=Path.Combine(slotDir,slot+".prp");
   int n=snapshotSize();
   using(var sha=SHA256.Create()){
    if(load){
     if(!File.Exists(path)){status.Text=UI.T("槽 ","Slot ")+slot+UI.T(" 没有即时档。"," is empty.");return;}
     if(new FileInfo(path).Length!=n+32)throw new InvalidDataException();
     byte[] file=File.ReadAllBytes(path),hash=sha.ComputeHash(file,32,n);
     for(int i=0;i<32;i++)if(hash[i]!=file[i])throw new InvalidDataException();
     byte[] b=new byte[n];Buffer.BlockCopy(file,32,b,0,n);
     if(snapshot(b,n,1)==0)throw new InvalidDataException();
     confirmedZero=false;ClearHistory();paused=true;RefreshButtons();
     status.Text=UI.T("已读取槽 ","Loaded slot ")+slot+UI.T("，按 P 继续。",". Press P to resume.");
    }else{
     byte[] b=new byte[n],file=new byte[n+32];
     if(snapshot(b,n,0)==0)throw new InvalidDataException();
     Buffer.BlockCopy(sha.ComputeHash(b),0,file,0,32);
     Buffer.BlockCopy(b,0,file,32,n);Atomic(path,file);
     status.Text=UI.T("即时档已保存到槽 ","Saved slot ")+slot+"   "+DateTime.Now.ToString("HH:mm:ss");
    }
   }
  }catch(Exception ex){status.Text=UI.T("即时档操作失败：","State error: ")+ex.Message;}
 }
 void ChooseSlot(){
  while(menu.Items.Count>0)menu.Items[0].Dispose();
  for(int i=1;i<=10;i++){
   int index=i;
   string path=Path.Combine(slotDir,i+".prp");
   menu.Items.Add(UI.T("槽 ","Slot ")+i+"    "+(File.Exists(path)?File.GetLastWriteTime(path).ToString("MM-dd HH:mm:ss"):UI.T("空","Empty")),null,
    (o,e)=>{slot=index;slotButton.Text=UI.T("槽 ","Slot ")+slot+" ▾";ActiveControl=null;});
  }

  menu.Show(slotButton,0,slotButton.Height);
 }
 static bool Allowed(Keys k){
  return (k>=Keys.A&&k<=Keys.Z)||(k>=Keys.D0&&k<=Keys.D9)||
   (k>=Keys.NumPad0&&k<=Keys.Divide)||(k>=Keys.Left&&k<=Keys.Down)||
   k==Keys.Tab||k==Keys.Space||k==Keys.Enter||k==Keys.Back||k==Keys.ShiftKey||k==Keys.ControlKey||
   (k>=Keys.OemSemicolon&&k<=Keys.OemQuestion)||k==Keys.OemOpenBrackets||k==Keys.OemCloseBrackets;
 }
 static string AlertFile{get{return Path.Combine(root,"automation-alerts.txt");}}
 internal static bool PauseOnHit{get{return Alerts().PadRight(6,'1')[5]!='0';}}
 internal static bool PauseOnRead{get{return Alerts().PadRight(5,'1')[4]!='0';}}
 // Only explicit reads enter here. The emulator consumes the request after
 // publishing its final frame, so refresh before copying calculator inputs.
 static readonly HashSet<string> reading=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 internal static async System.Threading.Tasks.Task<bool> PauseForRead(Form owner,string dir,Action refresh){
  if(!PauseOnRead||String.IsNullOrEmpty(dir)||!Directory.Exists(dir))return true;
  if(!reading.Add(dir))return false;
  string request=Path.Combine(dir,"read-pause");
  try{
   if(File.Exists(Path.Combine(dir,"request"))||File.Exists(Path.Combine(dir,"tid-pending"))||
      File.Exists(Path.Combine(dir,"advancing")))return false;
   if(!File.Exists(Path.Combine(dir,"frame.paused"))){
    var stamp=File.GetLastWriteTimeUtc(Path.Combine(dir,"frame"));
    Atomic(request,new byte[]{49});
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(File.Exists(request)&&timer.ElapsedMilliseconds<1200){
     await System.Threading.Tasks.Task.Delay(16);
     if(owner.IsDisposed||!owner.Visible)return false;
     if(File.Exists(Path.Combine(dir,"frame.paused")))break;
    }
    // A manually paused Dolphin stops publishing frames. Never accept a moving snapshot on timeout.
    if(File.Exists(request)&&!File.Exists(Path.Combine(dir,"frame.paused"))&&
       File.GetLastWriteTimeUtc(Path.Combine(dir,"frame"))!=stamp)return false;
   }
   if(!File.Exists(Path.Combine(dir,"frame"))||owner.IsDisposed)return false;
   refresh();
   return !owner.IsDisposed;
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  finally{
   try{File.Delete(request);}catch(IOException){}catch(UnauthorizedAccessException){}
   reading.Remove(dir);
  }
 }
 internal async System.Threading.Tasks.Task<bool> ReadGbaFrame(Form owner){
  if(!NativeRunning)return true;
  if(busy||starterActive||PairBusy||FieldBusy)return false;
  string session=bridgeDir;
  return await PauseForRead(owner,session,()=>{if(session==bridgeDir&&NativeRunning)BridgeTick(null,EventArgs.Empty);})&&session==bridgeDir&&NativeRunning;
 }
 static readonly string HitWave=Path.Combine(root,"hit.wav");
 static readonly System.Media.SoundPlayer hitPlayer=new System.Media.SoundPlayer();
 static string HitChoiceFile{get{return Path.Combine(root,"hit-sound.txt");}}
 static string HitChoice(){
  try{if(File.Exists(HitChoiceFile)){
   string file=File.ReadAllText(HitChoiceFile).Trim();
   if(file!="!"&&file.Length>0){
    string choice=GenerationSound(file);
    if(File.Exists(choice))return choice;
   }
  }}
  catch(IOException){}catch(UnauthorizedAccessException){}
  if(File.Exists(HitWave))return HitWave;
  var files=SoundFiles();
  return files.Length==0?"":files[0];
 }
 static string GenerationSound(string file){
  string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sounds");
  if(!String.Equals(Path.GetDirectoryName(file),folder,StringComparison.OrdinalIgnoreCase))return file;
  switch(Path.GetFileName(file).ToLowerInvariant()){
   case "fire red.wav":case "leaf green.wav":return HitWave;
   case "diamond.wav":case "pearl.wav":case "heartgold.wav":case "soulsilver.wav":return Path.Combine(folder,"Platinum.wav");
   case "black.wav":case "white.wav":case "white version 2.wav":return Path.Combine(folder,"Black Version 2.wav");
   default:return file;
  }
 }
 static string[] SoundFiles(){
  try{
   var files=Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"sounds"),"*.wav");
   files=Array.FindAll(files,f=>GenerationSound(f)==f);
   Array.Sort(files,StringComparer.OrdinalIgnoreCase);
   return files;
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return new string[0];
 }
 internal static void PlayHit(){PlayHit(HitChoice());}
 static void PlayHit(string file){
  if(File.Exists(file)){
   try{hitPlayer.SoundLocation=file;hitPlayer.Load();hitPlayer.Play();return;}
   catch(IOException){}catch(InvalidOperationException){}catch(TimeoutException){}catch(UnauthorizedAccessException){}
  }
 }
 internal static string Alerts(){
  try{if(File.Exists(AlertFile))return File.ReadAllText(AlertFile).Trim();}catch(IOException){}catch(UnauthorizedAccessException){}
  return "110";
 }
 internal static string NgcLogPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"logs","ngc-auto.log");}}
 static string PrepareLogFolder(){
  string folder=Path.GetDirectoryName(NgcLogPath);
  try{
   Directory.CreateDirectory(folder);
   using(File.Open(NgcLogPath,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)){}
   return folder;
  }catch(UnauthorizedAccessException){}catch(IOException){}
  folder=Path.Combine(root,"logs");Directory.CreateDirectory(folder);return folder;
 }
 static string NgcLogFlag{get{return Path.Combine(root,"sessions","ngc-auto.enabled");}}
 class BindForm:Form {
  public readonly CheckBox ngcLog=new CheckBox();
  public readonly ComboBox language=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  public bool originalLanguage;
  static GroupBox Section(Control page,string title,int y,int height){
   var box=new GroupBox{Text=title};box.SetBounds(14,y,410,height);page.Controls.Add(box);return box;
  }
  public readonly CheckBox quiet=new CheckBox(),sound=new CheckBox(),popup=new CheckBox(),notice=new CheckBox();
  public readonly CheckBox pauseRead=new CheckBox(),pauseHit=new CheckBox();
  readonly ComboBox tones=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  readonly List<string> paths=new List<string>();
  public string Tone{get{return tones.SelectedIndex<0?"":paths[tones.SelectedIndex];}}
  void AddTone(string label,string path){
   if(paths.Contains(path))return;
   paths.Add(path);tones.Items.Add(label);
  }
  public Keys[] map;
  public readonly ComboBox shot=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  Button[] buttons=new Button[14];int pending=-1;
  internal static string DisplayKey(Keys k){
   if(k>=Keys.Left&&k<=Keys.Down)return new[]{"←","↑","→","↓"}[(int)k-(int)Keys.Left];
   return k==Keys.Enter?"Enter":k==Keys.Back?"Backspace":k.ToString();
  }
  void Sync(){for(int i=0;i<map.Length;i++)buttons[i].Text=i==pending?UI.T("按下新键…","Press a key"):DisplayKey(map[i]);}
  protected override bool ProcessCmdKey(ref Message m,Keys data){
   if(pending<0)return base.ProcessCmdKey(ref m,data);
   Keys key=data&Keys.KeyCode;
   if(key==Keys.Escape){pending=-1;Sync();return true;}
   if(!Allowed(key)){buttons[pending].Text=UI.T("请换一个键","Try another key");return true;}
   int old=Array.IndexOf(map,key);if(old>=0)map[old]=map[pending];
   map[pending]=key;pending=-1;Sync();return true;
  }
  public BindForm(Keys[] current,bool shared=false){
   map=(Keys[])current.Clone();Text=UI.T("按键设置","Controls");ClientSize=new Size(440,390);
   StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
   Font=new Font("Microsoft YaHei UI",10);
   for(int i=0;i<map.Length;i++){
    int j=i,x=16+210*(i<12?i/6:i-12),y=12+39*(i<12?i%6:6);
    string action=shared&&i<12?sharedNames[i]:actions[shared?i-2:i];
    if(i>=4&&i<=7)action=new[]{"→","←","↑","↓"}[i-4];
    Label l=new Label(){Text=action};l.SetBounds(x,y+5,65,26);Controls.Add(l);
    var b=buttons[i]=new Button();b.SetBounds(x+66,y,121,34);Controls.Add(b);
    b.Click+=(o,e)=>{pending=j;Sync();};
   }
   if(shared){
    var caption=new Label{Text=UI.T("截图","Screenshot"),Location=new Point(16,292),AutoSize=true};Controls.Add(caption);
    for(int i=1;i<=12;i++)shot.Items.Add("F"+i);
    shot.SelectedItem=ShotKey();shot.SetBounds(UI.English?112:82,288,UI.English?91:121,32);Controls.Add(shot);
   }
   var reset=new Button(){Text=UI.T("恢复默认","Defaults")};reset.SetBounds(16,338,116,36);Controls.Add(reset);
   reset.Text=shared?UI.T("预设1（白老师严选）","Preset 1 (Bai's pick)"):UI.T("恢复默认","Defaults");
   if(shared){reset.Width=180;reset.Click+=(o,e)=>shot.SelectedItem="F12";}
   reset.Click+=(o,e)=>{pending=-1;map=(Keys[])(shared?preset1:defaults).Clone();Sync();};
   if(shared){
    var other=new Button{Text=UI.T("预设2","Preset 2")};other.SetBounds(202,338,90,36);Controls.Add(other);
    other.Click+=(o,e)=>{pending=-1;map=(Keys[])preset2.Clone();Sync();};
   }
   var ok=new Button(){Text=UI.T("保存","Save"),DialogResult=DialogResult.OK};ok.SetBounds(300,338,120,36);Controls.Add(ok);
   if(shared){
    Text=UI.T("设置","Settings");ClientSize=new Size(472,478);
    MaximizeBox=MinimizeBox=false;
    var tabs=new TabControl{ItemSize=new Size(110,34),SizeMode=TabSizeMode.Fixed};
    tabs.SetBounds(12,12,448,402);
    foreach(string title in new[]{UI.T("常规","General"),UI.T("按键设置","Controls"),UI.T("自动化","Automation"),UI.T("日志","Logs")})
     tabs.TabPages.Add(new TabPage(title){BackColor=Color.White});
    var general=tabs.TabPages[0];var keysPage=tabs.TabPages[1];
    var automation=tabs.TabPages[2];var logs=tabs.TabPages[3];
    var inputs=new List<Control>();
    foreach(Control c in Controls)if(c!=ok)inputs.Add(c);
    foreach(Control c in inputs){
     if(c.Top==338){c.Top=324;c.Height=30;}
     keysPage.Controls.Add(c);
    }
    tabs.SelectedIndexChanged+=(o,e)=>{pending=-1;Sync();};
    Controls.Add(tabs);
    ok.SetBounds(340,428,120,36);UI.PrimaryButton(ok);
    var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel};
    cancel.SetBounds(224,428,104,36);Controls.Add(cancel);CancelButton=cancel;
    var display=Section(general,UI.T("语言","Language"),12,124);
    language.Items.AddRange(new[]{"简体中文","English"});
    originalLanguage=UI.SavedEnglish;language.SelectedIndex=originalLanguage?1:0;
    language.SetBounds(16,32,378,32);display.Controls.Add(language);
    var hint=new Label{Text=UI.T("更改语言后将重启应用。游戏运行时，下次启动生效。","Changing language restarts the app. During a game, changes apply on next launch."),ForeColor=Color.DimGray};
    hint.SetBounds(16,70,378,48);display.Controls.Add(hint);
    var nds=Section(general,UI.T("NDS · 第五世代","NDS · Generation 5"),148,182);
    string macRoot=FieldWindow.MacRoot5;
    string savedMac=FieldWindow.GlobalMac5(macRoot);
    var custom=new CheckBox{Name="CustomMac5",Text=UI.T("自定义 MAC","Custom MAC"),Checked=savedMac!=""};
    custom.SetBounds(16,30,146,32);nds.Controls.Add(custom);
    var mac=new TextBox{Name="Mac5",Text=savedMac,Enabled=custom.Checked,CharacterCasing=CharacterCasing.Upper,MaxLength=17};
    mac.SetBounds(164,33,230,30);nds.Controls.Add(mac);
    var info=new Label{ForeColor=Color.DimGray,Text=UI.T("黑、白、黑 2、白 2 共用，下次启动游戏时生效。\n取消勾选可恢复模拟器默认 MAC。","Shared by Black, White, Black 2 and White 2. Applies on next launch. Uncheck to use the emulator default.")};
    info.SetBounds(16,99,378,76);nds.Controls.Add(info);
    var format=new Label{ForeColor=Color.DimGray};
    format.SetBounds(16,67,378,28);nds.Controls.Add(format);
    Action refreshMac=()=>{
     bool invalid=custom.Checked&&mac.Text.Length>0&&!FieldWindow.ValidMac(FieldWindow.CleanMac(mac.Text));
     format.ForeColor=invalid?Color.Firebrick:Color.DimGray;
     format.Text=invalid?UI.T("请输入有效的 12 位 MAC 地址","Enter a valid 12-digit MAC"):
      UI.T("示例  0009BF123456  或  00:09:BF:12:34:56","Example  0009BF123456  or  00:09:BF:12:34:56");
    };
    custom.CheckedChanged+=(o,e)=>{mac.Enabled=custom.Checked;if(mac.Enabled)mac.Focus();refreshMac();};
    mac.TextChanged+=(o,e)=>refreshMac();refreshMac();
    FormClosing+=(o,e)=>{
     if(DialogResult!=DialogResult.OK)return;
     string value=custom.Checked?FieldWindow.CleanMac(mac.Text):"";
     if(custom.Checked&&!FieldWindow.ValidMac(value)){
      e.Cancel=true;tabs.SelectedTab=general;mac.Focus();mac.SelectAll();
      format.ForeColor=Color.Firebrick;format.Text=UI.T("请输入有效的 12 位 MAC 地址","Enter a valid 12-digit MAC");return;
     }
     if(value==savedMac)return;
     try{FieldWindow.SaveGlobalMac5(macRoot,value);}
     catch(Exception ex){e.Cancel=true;MessageBox.Show(this,ex.Message);}
    };
    var reading=Section(automation,"GBA / NGC",12,70);
    pauseRead.Text=UI.T("读取游戏时自动暂停","Pause when reading game data");
    pauseRead.Checked=PauseOnRead;pauseRead.SetBounds(16,26,376,30);reading.Controls.Add(pauseRead);
    var audio=Section(automation,UI.T("自动过帧","Automatic advances"),92,70);
    var hits=Section(automation,UI.T("击中目标后","On hit"),164,188);
    pauseHit.Text=UI.T("自动暂停","Pause automatically");
    pauseHit.Checked=PauseOnHit;pauseHit.SetBounds(16,23,378,28);hits.Controls.Add(pauseHit);
    var ngc=Section(logs,"NGC (Dolphin)",12,202);
    ngcLog.Text=UI.T("记录自动确认日志","Log automatic confirmation");
    ngcLog.Checked=File.Exists(NgcLogFlag);ngcLog.SetBounds(16,28,378,32);ngc.Controls.Add(ngcLog);
    var note=new Label{Text=UI.T("复现问题前开启并保存。关闭后保留已有日志。","Enable and save before reproducing an issue. Disabling keeps the existing log.")+"\nlogs\\ngc-auto.log",ForeColor=Color.DimGray};
    note.SetBounds(16,66,378,80);ngc.Controls.Add(note);
    var open=new Button{Text=UI.T("打开日志目录","Open log folder")};
    open.SetBounds(16,150,168,36);ngc.Controls.Add(open);
    open.Click+=(o,e)=>{
     try{
      string folder=PrepareLogFolder();
      System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});
     }catch(Exception ex){MessageBox.Show(this,ex.Message);}
    };
    var flags=Alerts().PadRight(4,'1');
    int i=0;
    foreach(var check in new[]{quiet,sound,popup,notice}){
     check.Text=new[]{UI.T("静音","Mute"),UI.T("播放提示音","Play a sound"),UI.T("显示 Windows 通知","Show a Windows notification"),UI.T("显示应用提示窗","Show an in-app alert")}[i];
     check.Checked=flags[i]=='1';check.SetBounds(16,i==0?26:53+(i-1)*32,check==sound?135:378,29);
     (i++==0?audio:hits).Controls.Add(check);
    }
    var preview=new Button{Text=UI.T("试听","Preview")};
    if(File.Exists(HitWave))AddTone(UI.T("三代异色（绿宝石）","Gen 3 (Emerald)"),HitWave);
    var sounds=new List<string>(SoundFiles());
    foreach(string title in new[]{"Platinum","Black Version 2"}){
     string file=sounds.Find(f=>String.Equals(Path.GetFileNameWithoutExtension(f),title,StringComparison.OrdinalIgnoreCase));
     if(file==null)continue;
     AddTone(title=="Platinum"?UI.T("四代异色（白金）","Gen 4 (Platinum)"):UI.T("五代异色（黑 2）","Gen 5 (Black 2)"),file);
     sounds.Remove(file);
    }
    foreach(string file in sounds)AddTone(Path.GetFileNameWithoutExtension(file),file);
    string saved=HitChoice();
    if(File.Exists(saved))AddTone(Path.GetFileNameWithoutExtension(saved),saved);
    tones.SelectedIndexChanged+=(s,e)=>preview.Enabled=tones.SelectedIndex>=0;
    preview.Enabled=false;
    if(paths.Count>0)tones.SelectedIndex=Math.Max(0,paths.IndexOf(saved));
    tones.SetBounds(151,53,172,30);hits.Controls.Add(tones);
    preview.SetBounds(330,52,64,30);
    preview.Click+=(s,e)=>PlayHit(Tone);
    var choose=new Button{Text=UI.T("选择 WAV 文件…","Choose WAV file…")};
    choose.SetBounds(16,148,378,30);hits.Controls.Add(choose);
    choose.Click+=(s,e)=>{
     using(var dlg=new OpenFileDialog{Filter="WAV (*.wav)|*.wav",RestoreDirectory=true}){
      if(dlg.ShowDialog(this)!=DialogResult.OK)return;
      AddTone(Path.GetFileNameWithoutExtension(dlg.FileName),dlg.FileName);
      tones.SelectedIndex=paths.IndexOf(dlg.FileName);
     }
    };
    hits.Controls.Add(preview);
   }
   Sync();
  }
 }
 static readonly string[] sharedNames={"A","B","Select","Start","Right","Left","Up","Down","R","L","X","Y"};
 static readonly Keys[] preset1={Keys.J,Keys.K,Keys.Back,Keys.Enter,Keys.D,Keys.A,Keys.W,Keys.S,Keys.E,Keys.Q,Keys.U,Keys.I,Keys.Space,Keys.P};
 static readonly Keys[] preset2={Keys.X,Keys.Z,Keys.Back,Keys.Enter,Keys.Right,Keys.Left,Keys.Up,Keys.Down,Keys.S,Keys.A,Keys.U,Keys.I,Keys.Space,Keys.P};
 static string ShotFile{get{return Path.Combine(root,"screenshot.txt");}}
 internal static string ShotKey(){
  string key=File.Exists(ShotFile)?File.ReadAllText(ShotFile).Trim():"F12";
  return System.Text.RegularExpressions.Regex.IsMatch(key,@"^F([1-9]|1[0-2])$")?key:"F12";
 }
 static string SharedFile{get{return Path.Combine(root,"keyboard.txt");}}
 internal static Keys[] SharedMap(){
  if(!File.Exists(SharedFile))return preset1;
  var map=Array.ConvertAll(File.ReadAllText(SharedFile).Split(','),x=>(Keys)Enum.Parse(typeof(Keys),x));
  if(map.Length==12){Array.Resize(ref map,14);map[12]=Keys.Space;map[13]=Keys.P;}
  if(map.Length!=14||!Array.TrueForAll(map,Allowed)||new System.Collections.Generic.HashSet<Keys>(map).Count!=14)
   throw new InvalidDataException(UI.T("公共按键配置有误。","Invalid key bindings"));
  return map;
 }
 internal void Keyboard(Action languageChanged){
  try{
   using(var dialog=new BindForm(SharedMap(),true)){
    if(dialog.ShowDialog(Home)!=DialogResult.OK)return;
    if(dialog.ngcLog.Checked){
     PrepareLogFolder();
     Atomic(NgcLogFlag,new byte[]{49});
    }else if(File.Exists(NgcLogFlag))File.Delete(NgcLogFlag);
    Atomic(AlertFile,System.Text.Encoding.ASCII.GetBytes((dialog.quiet.Checked?"1":"0")+(dialog.sound.Checked?"1":"0")+(dialog.popup.Checked?"1":"0")+(dialog.notice.Checked?"1":"0")+(dialog.pauseRead.Checked?"1":"0")+(dialog.pauseHit.Checked?"1":"0")));
    Atomic(HitChoiceFile,System.Text.Encoding.UTF8.GetBytes(dialog.Tone));
    Atomic(ShotFile,System.Text.Encoding.ASCII.GetBytes(dialog.shot.Text));
    Atomic(SharedFile,System.Text.Encoding.UTF8.GetBytes(string.Join(",",dialog.map)));
    LoadSharedKeys(dialog.map);
    SyncAutoSound();
    bool english=dialog.language.SelectedIndex==1;
    if(english!=dialog.originalLanguage){UI.SelectLanguage(english);languageChanged();}
   }
  }catch(Exception ex){MessageBox.Show(Home,ex.Message);}
 }
 void LoadSharedKeys(Keys[] map){
  Array.Copy(map,keys,10);keys[10]=map[12];keys[11]=map[13];
 }
 static void ConfigureShortcuts(System.Diagnostics.ProcessStartInfo launch){
  var map=SharedMap();
  launch.EnvironmentVariables["PRP_SHOT"]=ShotKey();
  launch.EnvironmentVariables["PRP_FAST"]=QtKey(map[12]).ToString();
  launch.EnvironmentVariables["PRP_PAUSE"]=QtKey(map[13]).ToString();
 }
 static int QtKey(Keys k){
  if(k>=Keys.Left&&k<=Keys.Down)return 0x1000012+(int)k-(int)Keys.Left;
  if(k>=Keys.NumPad0&&k<=Keys.NumPad9)return 48+(int)k-(int)Keys.NumPad0;
  switch(k){
   case Keys.Tab:return 0x1000001;
   case Keys.Enter:return 0x1000004;
   case Keys.Back:return 0x1000003;
   case Keys.ShiftKey:return 0x1000020;
   case Keys.ControlKey:return 0x1000021;
   case Keys.Multiply:return 42;case Keys.Add:return 43;case Keys.Subtract:return 45;
   case Keys.Decimal:return 46;case Keys.Divide:return 47;
   case Keys.OemSemicolon:return 59;case Keys.Oemplus:return 61;
   case Keys.Oemcomma:return 44;case Keys.OemMinus:return 45;
   case Keys.OemPeriod:return 46;case Keys.OemQuestion:return 47;
   case Keys.OemOpenBrackets:return 91;case Keys.OemCloseBrackets:return 93;
   default:return (int)k;
  }
 }
 // Real96 Dolphin's Windows keyboard names come from DInput/NamedKeys.h.
 static string DolphinKey(Keys key){
  string name;
  switch(key){
   case Keys.Enter:name="RETURN";break;
   case Keys.ShiftKey:name="LSHIFT";break;
   case Keys.ControlKey:name="LCONTROL";break;
   case Keys.OemSemicolon:name="SEMICOLON";break;
   case Keys.Oemplus:name="EQUALS";break;
   case Keys.Oemcomma:name="COMMA";break;
   case Keys.OemMinus:name="MINUS";break;
   case Keys.OemPeriod:name="PERIOD";break;
   case Keys.OemQuestion:name="SLASH";break;
   case Keys.OemOpenBrackets:name="LBRACKET";break;
   case Keys.OemCloseBrackets:name="RBRACKET";break;
   default:name=key>=Keys.D0&&key<=Keys.D9?((int)key-(int)Keys.D0).ToString():key.ToString().ToUpperInvariant();break;
  }
  return "`"+name+"`";
 }
 static void DolphinBindings(string file,string section,Dictionary<string,string> values,Dictionary<string,string> defaults,string screenshot){
  bool exists=File.Exists(file);
  var lines=new List<string>(exists?File.ReadAllLines(file):new string[0]);
  int start=lines.FindIndex(x=>x.Trim()==section);
  bool fresh=start<0;
  if(fresh){start=lines.Count;lines.Add(section);}
  int end=start+1;
  while(end<lines.Count&&!lines[end].TrimStart().StartsWith("["))end++;
  var keys=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
  for(int i=start+1;i<end;i++){
   int eq=lines[i].IndexOf('=');
   if(eq<0)continue;
   string key=lines[i].Substring(0,eq).Trim(),v=lines[i].Substring(eq+1).Trim();
   if(key=="Device"&&v.Length>0&&!v.Contains("Keyboard Mouse"))return;
   keys[key]=i;
   string binding=v.Trim('`');
   if(screenshot!=null&&binding==screenshot&&!values.ContainsKey(key))
    values[key]="@(Ctrl+"+screenshot+")";
   // Dolphin's factory C-stick and D-pad overlap preset 1's face buttons.
   if(values.ContainsValue(v)&&defaults.ContainsKey(key)&&!values.ContainsKey(key))
    values[key]=defaults[key];
  }
  if(!keys.ContainsKey("Device"))values["Device"]="DInput/0/Keyboard Mouse";
  if(fresh)foreach(var kv in defaults)if(!values.ContainsKey(kv.Key))values.Add(kv.Key,kv.Value);
  bool changed=false;
  foreach(var kv in values){
   int row;
   string line=kv.Key+" = "+kv.Value;
   if(keys.TryGetValue(kv.Key,out row)){
    if(lines[row]==line)continue;
    lines[row]=line;
   }else lines.Insert(end++,line);
   changed=true;
  }
  if(!changed)return;
  if(exists&&!File.Exists(file+".before-pilot"))File.Copy(file,file+".before-pilot",false);
  Atomic(file,new System.Text.UTF8Encoding(false).GetBytes(String.Join(Environment.NewLine,lines)+Environment.NewLine));
 }
 internal static string AzaharUser(string dir){
  string portable=Path.Combine(dir,"user");
  string user=Directory.Exists(portable)?portable:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Azahar");
  return user;
 }
 internal static void ApplyAzaharScreenshot(string dir){
  string file=Path.Combine(AzaharUser(dir),"config","qt-config.ini");
  const string key=@"Shortcuts\Main%20Window\Capture%20Screenshot\KeySeq";
  string shot=ShotKey();
  var lines=new List<string>(File.Exists(file)?File.ReadAllLines(file,new System.Text.UTF8Encoding(false,true)):new string[0]);
  int start=lines.FindIndex(x=>x.Trim()=="[UI]");
  if(start<0){start=lines.Count;lines.Add("[UI]");}
  int end=start+1;
  bool changed=false;
  for(;end<lines.Count&&!lines[end].TrimStart().StartsWith("[");end++){
   string line=lines[end].Trim();
   int sep=line.IndexOf('=');
   if(sep<0)continue;
   string name=line.Substring(0,sep).Trim();
   if(name.StartsWith(@"Shortcuts\")&&name.EndsWith(@"\KeySeq")&&name!=key&&
      String.Equals(line.Substring(sep+1).Trim(),shot,StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException(UI.T("Azahar 已占用 ","Azahar already uses ")+shot+UI.T("，请在按键设置中更换截图键。",". Choose another screenshot key."));
  }
  foreach(string name in new[]{key+@"\default",key}){
   string value=name+"="+(name==key?shot:"false");
   int row=lines.FindIndex(start+1,end-start-1,x=>x.TrimStart().StartsWith(name+"="));
   if(row<0)lines.Insert(end++,value);
   else if(lines[row]!=value)lines[row]=value;
   else continue;
   changed=true;
  }
  if(!changed)return;
  if(File.Exists(file)&&!File.Exists(file+".before-pilot"))File.Copy(file,file+".before-pilot");
  Atomic(file,System.Text.Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,lines)+Environment.NewLine));
 }
 internal static void ApplyDolphinKeyboard(string user,bool screenshotOnly=false){
  string config=Path.Combine(user,"Config");
  var keys=SharedMap();
  var control=new Dictionary<string,string>();
  string[] names={"Buttons/A","Buttons/B","Buttons/Z","Buttons/Start","Main Stick/Right","Main Stick/Left","Main Stick/Up","Main Stick/Down","Triggers/R","Triggers/L","Buttons/X","Buttons/Y"};
  for(int i=0;i<names.Length;i++)control[names[i]]=DolphinKey(keys[i]);
  var extra=new Dictionary<string,string>();
  string[] arrows={"Up","Down","Left","Right"};
  var reserved=new HashSet<Keys>(keys);
  for(int i=0;i<4;i++){
   Keys pad=new[]{Keys.Up,Keys.Down,Keys.Left,Keys.Right}[i];
   if(reserved.Contains(pad))pad=new[]{Keys.T,Keys.G,Keys.F,Keys.H}[i];
   var c=new[]{Keys.NumPad8,Keys.NumPad2,Keys.NumPad4,Keys.NumPad6}[i];
   extra["D-Pad/"+arrows[i]]=reserved.Contains(pad)?"":DolphinKey(pad);
   extra["C-Stick/"+arrows[i]]=reserved.Contains(c)?"":DolphinKey(c);
  }
  extra["Main Stick/Modifier"]=reserved.Contains(Keys.ShiftKey)?"":"`Shift`";
  extra["C-Stick/Modifier"]=reserved.Contains(Keys.ControlKey)?"":"`Ctrl`";
  if(!screenshotOnly)DolphinBindings(Path.Combine(config,"GCPadNew.ini"),"[GCPad1]",control,extra,null);
  string shot=ShotKey();
  var shortcuts=new Dictionary<string,string>{
   {"General/Toggle Pause",DolphinKey(keys[13])},
   {"General/Take Screenshot","`"+shot+"`"},
   {"Emulation Speed/Disable Emulation Speed Limit",DolphinKey(keys[12])}
  };
  if(screenshotOnly){shortcuts.Remove("General/Toggle Pause");shortcuts.Remove("Emulation Speed/Disable Emulation Speed Limit");}
  // Creating Hotkeys.ini suppresses Dolphin's implicit defaults. Seed the remaining shortcuts.
  var defaults=new Dictionary<string,string>{
   {"General/Open","@(Ctrl+O)"},{"General/Stop","ESCAPE"},{"General/Toggle Fullscreen","@(Alt+RETURN)"},
   {"General/Open Achievements","@(Alt+A)"},{"Stepping/Step Into","F11"},{"Stepping/Step Over","@(Shift+F10)"},
   {"Stepping/Step Out","@(Shift+F11)"},{"Breakpoint/Toggle Breakpoint","@(Shift+F9)"},
   {"Wii/Connect Balance Board","@(Alt+F9)"},{"Other State Hotkeys/Undo Load State","F12"},
   {"Other State Hotkeys/Undo Save State","@(Shift+F12)"},{"GBA Core/Load ROM","@(Ctrl+Shift+O)"},
   {"GBA Core/Unload ROM","@(Ctrl+Shift+W)"},{"GBA Core/Reset","@(Ctrl+Shift+R)"},
   {"GBA Volume/Volume Down","`SUBTRACT`"},{"GBA Volume/Volume Up","`ADD`"},{"GBA Volume/Volume Toggle Mute","`M`"}
  };
  for(int i=1;i<=8;i++){
   defaults["Load State/Load State Slot "+i]="F"+i;
   defaults["Save State/Save State Slot "+i]="@(Shift+F"+i+")";
   if(i<=4){
    defaults["Wii/Connect Wii Remote "+i]="@(Alt+F"+(i+4)+")";
    defaults["GBA Window Size/"+i+"x"]="`NUMPAD"+i+"`";
   }
  }
  foreach(string k in new List<string>(defaults.Keys))if(defaults[k]==shot)defaults[k]="@(Ctrl+"+shot+")";
  DolphinBindings(Path.Combine(config,"Hotkeys.ini"),"[Hotkeys]",shortcuts,defaults,shot);
 }
 internal static void ApplyKeyboard(string file,bool ds){
  var map=SharedMap();
  string section=ds?"[Instance0.Keyboard]":"[gba.input.QT_K]";
  var lines=new System.Collections.Generic.List<string>();
  if(File.Exists(file))lines.AddRange(File.ReadAllLines(file));
  int start=lines.FindIndex(x=>x.Trim()==section);
  if(start<0){start=lines.Count;lines.Add(section);}
  int end=start+1;
  while(end<lines.Count&&!lines[end].TrimStart().StartsWith("["))end++;
  for(int i=0;i<(ds?14:10);i++){
   string key=i==13?"HK_Pause":i==12?"HK_FastForward":(ds?"":"key")+sharedNames[i];
   string setting=key+(ds?" = ":"=")+QtKey(map[i]);
   int row=lines.FindIndex(start+1,end-start-1,x=>x.Split('=')[0].Trim()==key);
   if(row<0)lines.Insert(end++,setting);else lines[row]=setting;
  }
  if(!ds){
   int qt=lines.FindIndex(x=>x.Trim()=="[ports.qt]");
   if(qt<0){qt=lines.Count;lines.Add("[ports.qt]");}
   // Migrate the old forced window dimensions once. Preserve later manual changes.
   string marker=file+".pilot-scale3";
   if(!File.Exists(marker)){
    int stop=qt+1;
    while(stop<lines.Count&&!lines[stop].StartsWith("["))stop++;
    for(int i=stop-1;i>qt;i--)if(System.Text.RegularExpressions.Regex.IsMatch(lines[i],@"^(height|width|scaleMultiplier)="))lines.RemoveAt(i);
    lines.InsertRange(qt+1,new[]{"width=720","height=480","scaleMultiplier=3"});
   }
   if(!lines.Exists(x=>x.StartsWith("fpsTarget=")))lines.Insert(qt+1,"fpsTarget=59.72750056960583");
  }
  var content=string.Join(Environment.NewLine,lines)+Environment.NewLine;
  if(File.Exists(file)){
   if(File.ReadAllText(file)==content&&(ds||File.Exists(file+".pilot-scale3")))return;
   if(!File.Exists(file+".before-keyboard"))File.Copy(file,file+".before-keyboard");
  }
  Atomic(file,System.Text.Encoding.UTF8.GetBytes(content));
  if(!ds&&!File.Exists(file+".pilot-scale3"))File.WriteAllText(file+".pilot-scale3","3");
 }
 void EditKeys(){
  timer.Stop();
  try{
   using(var d=new BindForm(keys)){
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    Atomic(keyFile,System.Text.Encoding.UTF8.GetBytes(string.Join(",",d.map)));
    keys=d.map;
   }
  }catch(Exception e){status.Text=e.Message;}
  finally{if(loaded)timer.Start();}
 }
 protected override bool ProcessCmdKey(ref Message m,Keys data){
  Keys k=data&Keys.KeyCode;
  if(Editing){
   if(k==Keys.Enter||k==Keys.Escape){ActiveControl=null;return true;}
   return base.ProcessCmdKey(ref m,data);
  }
  if(Shortcut(data,(m.LParam.ToInt64()&0x40000000)!=0))return true;
  if(loaded && (k==Keys.F5||k==Keys.F8||k==keys[11])){
   if(!busy && (m.LParam.ToInt64()&0x40000000)==0){
    if(k==keys[11]){paused=!paused;RefreshButtons();}else State(k==Keys.F8);
   }
   return true;
  }
  if((k>=Keys.Left&&k<=Keys.Down)||k==Keys.Enter||k==Keys.Space||Array.IndexOf(keys,k)>=0)return true;
  return base.ProcessCmdKey(ref m,data);
 }
 void ControlsInit(){
  try{
   var map=Array.ConvertAll(File.ReadAllText(keyFile).Split(','),x=>(Keys)Enum.Parse(typeof(Keys),x));
   if(map.Length==11){Array.Resize(ref map,12);map[11]=Keys.P;}
   if(map.Length==12&&Array.TrueForAll(map,Allowed)&&new System.Collections.Generic.HashSet<Keys>(map).Count==12)keys=map;
  }catch(Exception){}
  try{if(File.Exists(SharedFile))LoadSharedKeys(SharedMap());}catch(Exception){}
  slotButton=Btn(322,38,78,UI.T("槽 1 ▾","Slot 1 ▾"),ChooseSlot);
  saveButton=Btn(406,38,92,UI.T("即时存档","Save state"),()=>State(false));
  loadButton=Btn(504,38,92,UI.T("即时读档","Load state"),()=>State(true));
  config=Btn(938,38,148,UI.T("按键设置","Controls"),EditKeys);
 }
}
