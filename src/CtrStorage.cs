using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Text;
using System.Collections.Generic;

// Keep the emulator's title layout intact. Only main is a battery save.
internal static class CtrStorage {
 internal static readonly string[] Games={"EKJ","EK2","ECR","ECL","BND","BNE","A2A","A2B"};
 static readonly string[] Titles={"00055d00","00055e00","0011c400","0011c500","00164800","00175e00","001b5000","001b5100"};
 static readonly int[] Sizes={0x65600,0x76000,0x6be00,0x6cc00};
 internal static string Home{get{return AppDomain.CurrentDomain.GetData("PokeRNGPilot.Home") as string??AppDomain.CurrentDomain.BaseDirectory;}}
 internal static string Root{get{return Path.Combine(Home,"saves","3DS");}}
 internal static bool Portable{get{return File.Exists(Path.Combine(Root,"portable.flag"));}}
 internal static string Runtime{get{return Path.Combine(Root,"Azahar");}}
 internal static string Ini(string user){return Path.Combine(user,"config","qt-config.ini");}
 static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
 static string[] Lines(string file){return File.Exists(file)?File.ReadAllLines(file,Utf8):new string[0];}
 static string Value(string[] lines,string section,string name){
  bool inside=false;
  foreach(string raw in lines){
   string line=raw.Trim();
   if(line.StartsWith("["))inside=line=="["+section+"]";
   if(inside&&line.StartsWith(name+"=",StringComparison.Ordinal))return line.Substring(name.Length+1);
  }
  return null;
 }
 internal static string Sd(string user){
  string[] lines=Lines(Ini(user));
  Func<string,string> get=key=>Value(lines,"Data%20Storage",key);
  if(get(@"use_custom_storage\default")!="true"&&get("use_custom_storage")=="true"&&get(@"sdmc_directory\default")!="true"){
   string dir=(get("sdmc_directory")??"").Trim('"').Replace(@"\\",@"\");
   if(!Path.IsPathRooted(dir))throw new InvalidDataException("Azahar SDMC");
   return Path.GetFullPath(dir);
  }
  return Path.Combine(user,"sdmc");
 }
 internal static IEnumerable<string> Accounts(string sd){
  string root=Path.Combine(sd,"Nintendo 3DS");
  if(!Directory.Exists(root))yield break;
  foreach(string id in Directory.GetDirectories(root))
   foreach(string account in Directory.GetDirectories(id))
    if(Directory.Exists(Path.Combine(account,"title","00040000")))yield return account;
 }
 internal static string MainFile(string account,string game){
  return Path.Combine(account,"title","00040000",Titles[Array.IndexOf(Games,game)],"data","00000001","main");
 }
 internal static void RequireClosed(){
  var processes=Process.GetProcessesByName("azahar");
  foreach(var p in processes)p.Dispose();
  if(processes.Length>0)throw new IOException(UI.T("请先关闭 Azahar。","Close Azahar first."));
 }
 // A private executable directory makes Azahar select its own user/ without
 // moving, renaming or redirecting a user's standalone installation.
 internal static void Prepare(string source,string target){
  if(!File.Exists(Path.Combine(source,"azahar.exe")))throw new FileNotFoundException(source);
  if(Path.GetFullPath(source).Equals(Path.GetFullPath(target),StringComparison.OrdinalIgnoreCase))throw new IOException(target);
  Directory.CreateDirectory(Path.Combine(target,"user"));
  var files=Directory.GetFiles(source).Where(f=>Path.GetExtension(f).ToLowerInvariant()==".dll"||
   new[]{"azahar.exe","qt.conf","release.txt","GPL-3.0.txt"}.Contains(Path.GetFileName(f),StringComparer.OrdinalIgnoreCase));
  foreach(string sub in new[]{"plugins","scripting"}){
   string dir=Path.Combine(source,sub);
   if(Directory.Exists(dir))files=files.Concat(Directory.GetFiles(dir,"*",SearchOption.AllDirectories));
  }
  foreach(string file in files){
   string dest=Path.Combine(target,file.Substring(source.TrimEnd('\\').Length+1));
   var src=new FileInfo(file);var old=new FileInfo(dest);
   if(old.Exists&&old.Length==src.Length&&old.LastWriteTimeUtc==src.LastWriteTimeUtc)continue;
   Pilot.Atomic(dest,File.ReadAllBytes(file));File.SetLastWriteTimeUtc(dest,src.LastWriteTimeUtc);
  }
 }
 internal static string Backups(string root,string game){
  return Path.Combine(root,"Backups","3DS",game);
 }
 internal static byte[] Load(string file,string game){
  if(new FileInfo(file).Length!=Sizes[Array.IndexOf(Games,game)/2])
   throw new InvalidDataException(UI.T("存档大小与游戏版本不符。","Save size does not match the game."));
  return File.ReadAllBytes(file);
 }
 internal static string Backup(string root,string game,string save){
  string file=Path.Combine(Backups(root,game),DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff")+".main");
  Pilot.Atomic(file,Load(save,game));return file;
 }
 internal static void Restore(string root,string game,string file,string save){
  RequireClosed();
  byte[] bytes=Load(file,game);
  if(File.Exists(save))Backup(root,game,save);
  Pilot.Atomic(save,bytes);
 }
 // Azahar fixed time is a Unix timestamp relative to local 2000-01-01
 // standard time. Preserve unrelated settings, including changes made on exit.
 internal static long Clock(DateTime time){
  return (time.Ticks-new DateTime(1970,1,1).Ticks-TimeZoneInfo.Local.BaseUtcOffset.Ticks)/TimeSpan.TicksPerSecond;
 }
 // The first four entries also define the original RTC-only recovery file.
 static readonly string[] ClockKeys={
  @"init_clock\default","init_clock",@"init_time\default","init_time",
  @"init_ticks_type\default","init_ticks_type",@"init_ticks_override\default","init_ticks_override",
  @"deterministic_async_operations\default","deterministic_async_operations"
 };
 static string ClockSection(int i){return i<8?"System":"Debugging";}
 static void WriteClock(string ini,string[] values){
  var lines=Lines(ini).ToList();
  for(int i=0;i<values.Length;i++){
   string header="["+ClockSection(i)+"]",prefix=ClockKeys[i]+"=";
   int start=lines.FindIndex(s=>s.Trim()==header);
   if(start<0){
    if(values[i]==null)continue;
    start=lines.Count;lines.Add(header);
   }
   int end=start+1;
   while(end<lines.Count&&!lines[end].TrimStart().StartsWith("[")){
    if(lines[end].TrimStart().StartsWith(prefix,StringComparison.Ordinal))lines.RemoveAt(end);
    else end++;
   }
   if(values[i]!=null)lines.Insert(end,prefix+values[i]);
  }
  Pilot.Atomic(ini,Utf8.GetBytes(string.Join(Environment.NewLine,lines)+Environment.NewLine));
 }
 internal static void SetClock(string user,DateTime time){
  string ini=Ini(user),journal=ini+".pilot-rtc";
  if(File.Exists(journal))throw new IOException(journal);
  var lines=Lines(ini);
  string[] old=ClockKeys.Select((k,i)=>Value(lines,ClockSection(i),k)??"-").ToArray();
  Pilot.Atomic(journal,Utf8.GetBytes(string.Join("\n",old)));
  // Azahar 2127.1.1 randomizes base ticks by default. Fixed ticks alone
  // still leave host filesystem timing in the game's startup sequence.
  WriteClock(ini,new[]{"false","1","false",Clock(time).ToString(),
   "false","1","false","0","false","true"});
 }
 internal static void ResetClock(string user){
  string ini=Ini(user),journal=ini+".pilot-rtc";
  if(!File.Exists(journal))return;
  RequireClosed();
  var values=Lines(journal);
  if(values.Length!=4&&values.Length!=ClockKeys.Length)throw new InvalidDataException(journal);
  WriteClock(ini,values.Select(x=>x=="-"?null:x).ToArray());
  File.Delete(journal);
 }
}

public sealed partial class Library {
 string CtrUser(){return Pilot.AzaharUser(Path.GetDirectoryName(AzaharExe()));}
 void ChangeCtrStorage(bool portable){
  if(installingCia||active!=null)throw new IOException(UI.T("请先停止游戏或等待安装完成。","Stop the game or wait for installation."));
  CtrStorage.RequireClosed();
  CtrStorage.ResetClock(CtrUser());
  string flag=Path.Combine(CtrStorage.Root,"portable.flag");
  if(portable){
   CtrStorage.Prepare(Path.GetDirectoryName(DefaultAzaharExe()),CtrStorage.Runtime);
   Pilot.Atomic(flag,new byte[0]);
  }else if(File.Exists(flag))File.Delete(flag);
  list.SelectedIndex=-1;
  foreach(string f in games.Where(Installed3ds).ToArray()){
   games.Remove(f);codes.Remove(f);revisions.Remove(f);
  }
  nextInstalledScan=DateTime.MinValue;
  ScanRoms();Populate(false);
 }
 void OpenCtrFinder(string rom){
  string game=GroupOf(rom),user=CtrUser();
  new TimeFinderWindow(game,time=>{
   if(!String.Equals(user,CtrUser(),StringComparison.OrdinalIgnoreCase))
    throw new IOException(UI.T("存储位置已切换，请重新打开 3DSTimeFinder。","Storage changed. Reopen 3DSTimeFinder."));
   StartCtrTime(rom,time);
  }).Show(this);
 }
 void StartCtrTime(string path,DateTime time){
  if(installingCia||active!=null||external!=null)throw new IOException(UI.T("请先停止游戏或等待安装完成。","Stop the game or wait for installation."));
  if(!codes.ContainsKey(path)||!File.Exists(path))throw new FileNotFoundException(path);
  CtrStorage.RequireClosed();
  LaunchExternal(0,null,0,path,time);
 }
 void CtrManager(IWin32Window owner,string selected){
  using(var d=new Form{Text="3DS · "+UI.T("存档管理","Manage saves"),Font=Font,Icon=Icon,BackColor=Color.White,
   ClientSize=new Size(805,475),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
   d.MinimumSize=new Size(710,490);
   var top=new Panel{Dock=DockStyle.Top,Height=103};
   var mode=new Label{AutoSize=true,Location=new Point(14,16)};
   var change=new Button{AutoSize=true,Location=new Point(230,9),MinimumSize=new Size(150,32)};
   var account=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top};
   account.SetBounds(14,57,775,32);
   top.Resize+=(s,e)=>account.Width=Math.Max(150,top.ClientSize.Width-28);
   account.DropDownWidth=Math.Min(1150,Screen.FromControl(d).WorkingArea.Width-40);
   top.Controls.AddRange(new Control[]{mode,change,account});
   var rows=new ListView{Dock=DockStyle.Fill,View=View.Details,MultiSelect=false,FullRowSelect=true,HideSelection=false,ShowItemToolTips=true};
   rows.Columns.Add(UI.T("游戏","Game"),210);rows.Columns.Add(UI.T("存档文件","Save file"),130);
   rows.Columns.Add(UI.T("修改时间","Modified"),190);rows.Columns.Add(UI.T("备份","Backups"),86);
   var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(7)};
   var path=new TextBox{Dock=DockStyle.Bottom,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,Multiline=true,Height=72,ScrollBars=ScrollBars.Vertical};
   d.Controls.Add(rows);d.Controls.Add(path);d.Controls.Add(bar);d.Controls.Add(top);
   string root=Path.Combine(CtrStorage.Home,"saves");
   Func<string> game=()=>rows.SelectedItems.Count==0?null:(string)rows.SelectedItems[0].Tag;
   Func<string> save=()=>!account.Enabled||game()==null||account.SelectedIndex<0?null:CtrStorage.MainFile(account.Text,game());
   Action refresh=()=>{
    string pick=game()??selected;
    rows.Items.Clear();
    foreach(string id in CtrStorage.Games){
     string file=!account.Enabled||account.SelectedIndex<0?null:CtrStorage.MainFile(account.Text,id);
     string folder=CtrStorage.Backups(root,id);
     bool exists=File.Exists(file);
     var row=new ListViewItem(new[]{GameName(id),exists?"main":"—",exists?File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss"):"—",
      Directory.Exists(folder)?Directory.GetFiles(folder,"*.main").Length.ToString():"0"}){Tag=id,ToolTipText=file??""};
     rows.Items.Add(row);if(id==pick)row.Selected=true;
    }
    if(rows.SelectedItems.Count==0)rows.Items[0].Selected=true;
   };
   Action reload=()=>{
    mode.Text=CtrStorage.Portable?UI.T("3DS · 便携模式","3DS · Portable"):UI.T("3DS · 沿用 Azahar","3DS · Azahar default");
    change.Text=CtrStorage.Portable?UI.T("切回 Azahar","Use Azahar default"):UI.T("启用便携模式","Use portable storage");
    account.Items.Clear();
    string sd=CtrStorage.Sd(CtrUser());
    foreach(string location in CtrStorage.Accounts(sd))account.Items.Add(location);
    account.Enabled=account.Items.Count>0;
    if(!account.Enabled)account.Items.Add(sd);
    account.Visible=account.Items.Count>1;
    top.Height=account.Visible?103:54;
    account.SelectedIndex=0;
    refresh();
   };
   Action<System.Action> run=action=>{
    try{action();}catch(Exception ex){MessageBox.Show(d,ex.Message,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   };
   change.Click+=(s,e)=>run(()=>{
    if(MessageBox.Show(d,UI.T("切换后只显示对应目录的已安装游戏。不会复制或移动游戏、更新或存档。便携模式会复制模拟器程序。继续吗？",
     "Only installed titles in the selected storage will appear. Games, updates and saves stay in place. Portable mode copies the emulator. Continue?"),
     d.Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    d.UseWaitCursor=true;
    try{ChangeCtrStorage(!CtrStorage.Portable);reload();}finally{d.UseWaitCursor=false;}
   });
   Func<string,System.Action,Button> add=(text,action)=>{
    var button=new Button{Text=text,AutoSize=true,MinimumSize=new Size(78,33)};
    button.Click+=(s,e)=>run(action);bar.Controls.Add(button);return button;
   };
   Action<string> open=folder=>{Directory.CreateDirectory(folder);Process.Start("explorer.exe","\""+folder+"\"");};
   var show=add(UI.T("打开存档位置","Save folder"),()=>open(Path.GetDirectoryName(save())));
   var backup=add(UI.T("备份","Back up"),()=>{CtrStorage.RequireClosed();CtrStorage.Backup(root,game(),save());refresh();});
   Action<bool> restore=fromBackup=>{
    string file=save(),id=game();
    using(var pick=new OpenFileDialog{RestoreDirectory=true,Filter=fromBackup?"3DS|*.main":"main|main;*.main;*.sav|All|*.*"}){
     if(fromBackup)pick.InitialDirectory=CtrStorage.Backups(root,id);
     if(pick.ShowDialog(d)!=DialogResult.OK)return;
     if(MessageBox.Show(d,GameName(id)+"\n"+pick.FileName+"\n→ "+file+"\n"+UI.T("请核对版本。覆盖前会自动备份当前存档。继续吗？","Check the version. The current save will be backed up before replacement. Continue?"),d.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
     CtrStorage.Restore(root,id,pick.FileName,file);refresh();
    }
   };
   var restoreButton=add(UI.T("恢复…","Restore…"),()=>restore(true));
   var import=add(UI.T("导入…","Import…"),()=>restore(false));
   var export=add(UI.T("导出…","Export…"),()=>{
    CtrStorage.RequireClosed();
    using(var pick=new SaveFileDialog{FileName=game()+".main",Filter="3DS|*.main",RestoreDirectory=true}){
     if(pick.ShowDialog(d)==DialogResult.OK){
      if(File.Exists(pick.FileName))throw new IOException(UI.T("请使用新文件名。","Choose a new file name."));
      File.Copy(save(),pick.FileName,false);
     }
    }
   });
   add(UI.T("即时存档目录","State folder"),()=>open(Path.Combine(CtrUser(),"states")));
   add("SDMC",()=>open(CtrStorage.Sd(CtrUser())));
   Action update=()=>{
    string file=account.Enabled?save():null;
    path.Text=file??(CtrStorage.Sd(CtrUser())+Environment.NewLine+UI.T("请先在游戏中保存一次。","Save in game first."));
    show.Enabled=backup.Enabled=export.Enabled=File.Exists(file);
    import.Enabled=file!=null&&Directory.Exists(Path.GetDirectoryName(file));
    restoreButton.Enabled=import.Enabled&&Directory.Exists(CtrStorage.Backups(root,game()));
   };
   rows.SelectedIndexChanged+=(s,e)=>update();
   account.SelectedIndexChanged+=(s,e)=>{refresh();update();};
   d.Shown+=(s,e)=>run(()=>{reload();update();});
   d.ShowDialog(owner);
  }
 }
}
