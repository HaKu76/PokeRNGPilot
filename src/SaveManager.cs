using System.Runtime.InteropServices;
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;

public sealed partial class Library {
 sealed class SaveOrder : System.Collections.IComparer {
  public int column=-1;
  public bool descending;
  public int Compare(object x,object y){
   var a=(ListViewItem)x;var b=(ListViewItem)y;
   int result=column==3?DateTime.Compare((DateTime)a.SubItems[3].Tag,(DateTime)b.SubItems[3].Tag):
    StringComparer.CurrentCultureIgnoreCase.Compare(a.SubItems[column].Text,b.SubItems[column].Text);
   if(result==0)return StringComparer.OrdinalIgnoreCase.Compare((string)a.Tag,(string)b.Tag);
   return descending?-result:result;
  }
 }
 // A shared lease spans startup and emulation. Mutations need exclusive access,
 // even if another launcher instance owns the emulator.
 internal sealed class SaveLease : IDisposable {
  FileStream stream;
  internal SaveLease(string save,bool exclusive){
   string folder=HistoryDirectory(save);
   Directory.CreateDirectory(folder);
   stream=new FileStream(Path.Combine(folder,"session.lock"),FileMode.OpenOrCreate,
    FileAccess.ReadWrite,exclusive?FileShare.None:FileShare.ReadWrite);
  }
  internal void Track(Process process){
   var lease=stream;
   process.Exited+=(sender,args)=>lease.Dispose();
   process.EnableRaisingEvents=true;
   stream=null;
   if(process.HasExited)lease.Dispose();
  }
  public void Dispose(){if(stream!=null)stream.Dispose();}
 }
 static string HistoryDirectory(string save){
  if(!String.Equals(Path.GetExtension(save),".sav",StringComparison.OrdinalIgnoreCase))
   throw new ArgumentException("Expected .sav");
  return Path.Combine(Path.GetDirectoryName(save),".deleted",Path.GetFileName(save));
 }
 static bool SkipImport(string save){
  string folder=HistoryDirectory(save);
  return File.Exists(Path.Combine(folder,"skip-import"))||
   (Directory.Exists(folder)&&Directory.GetFiles(folder,"*.bak").Length>0);
 }
 [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface IFileOperation {
  void Advise();void Unadvise();
  void SetOperationFlags(uint flags);
  void SetProgressMessage();void SetProgressDialog();void SetProperties();
  void SetOwnerWindow(IntPtr hwnd);
  void ApplyPropertiesToItem();void ApplyPropertiesToItems();void RenameItem();void RenameItems();
  void MoveItem();void MoveItems();void CopyItem();void CopyItems();
  void DeleteItem(IntPtr item,IntPtr sink);
  void DeleteItems();void NewItem();
  void PerformOperations();
  void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
 }
 [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
 static extern void SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid id,out IntPtr item);
 static ListViewItem[] SaveSelection(ListView rows){
  return rows.CheckedIndices.Count>0?rows.CheckedItems.Cast<ListViewItem>().ToArray():rows.SelectedItems.Cast<ListViewItem>().ToArray();
 }
 static ListViewItem SingleSaveRow(ListView rows){
  if(rows.CheckedIndices.Count>0)return rows.CheckedIndices.Count==1?rows.CheckedItems[0]:null;
  return rows.SelectedItems.Count==1?rows.SelectedItems[0]:null;
 }
 static string SingleSave(ListView rows){
  var row=SingleSaveRow(rows);
  return row==null?null:(string)row.Tag;
 }
 static void RecycleBattery(string save,long ticks,long size,IntPtr owner){
  using(new SaveLease(save,true))RecycleFile(save,ticks,size,owner,true);
 }
 static void RecycleFile(string save,long ticks,long size,IntPtr owner,bool battery){
   var info=new FileInfo(save);
   if(!info.Exists||info.Length!=size||info.LastWriteTimeUtc.Ticks!=ticks||(info.Attributes&FileAttributes.ReparsePoint)!=0)
    throw new IOException(UI.T("存档已更改，请刷新。","Save changed. Refresh and try again."));
   if(new DriveInfo(Path.GetPathRoot(info.FullName)).DriveType!=DriveType.Fixed)
    throw new IOException(UI.T("无法确认此位置支持回收站，已取消删除。","Cannot verify Recycle Bin support on this drive."));
   Guid iid=new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
   IntPtr item=IntPtr.Zero;
   var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
   try{
    SHCreateItemFromParsingName(info.FullName,IntPtr.Zero,ref iid,out item);
    op.SetOwnerWindow(owner);
    // FOFX_RECYCLEONDELETE | FOF_ALLOWUNDO | FOF_WANTNUKEWARNING | FOF_SILENT | FOF_NOCONFIRMATION
    op.SetOperationFlags(0x80000|0x40|0x4000|4|0x10);
    op.DeleteItem(item,IntPtr.Zero);
    if(battery)using(File.Open(Path.Combine(HistoryDirectory(save),"skip-import"),FileMode.OpenOrCreate)){}
    op.PerformOperations();
    bool aborted;op.GetAnyOperationsAborted(out aborted);
    if(!aborted&&File.Exists(save))throw new IOException(UI.T("未能移到回收站。","Could not move the save to the Recycle Bin."));
   }finally{
    if(item!=IntPtr.Zero)Marshal.Release(item);
    Marshal.FinalReleaseComObject(op);
   }
 }
 Button manageSaves;
 static string ImportBattery(string source,string save){
  if(!String.Equals(Path.GetExtension(source),".sav",StringComparison.OrdinalIgnoreCase)||new FileInfo(source).Length==0)
   throw new IOException(UI.T("请选择非空的 .sav 文件。","Select a non-empty .sav file."));
  using(new SaveLease(save,true)){
   if(File.Exists(save))return StoreBatteryBackup(save,source,Path.GetFileName(source));
   CopyNew(source,save);
   return save;
  }
 }
 static string DsTitle(string source){
  string name=System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(source),
   @"^(?:精灵宝可梦|宝可梦|口袋妖怪)|[\s_-]*ver\.?\d+(?:\.\d+)*$|[\s_-]", "",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  foreach(var game in catalog)
   if(game.Value[0]=="NDS"&&game.Value[2].Replace(" ","")==name)return game.Key;
  return null;
 }
 // PKHeX SAV4: DP has no ROMCode. Never infer Diamond vs Pearl from language.
 static string Gen4SaveCode(string source){
  if(new FileInfo(source).Length!=524288)return null;
  byte[] b=File.ReadAllBytes(source);
  uint? ignored;
  int year;
  return Gen4SaveInfo(b,null,out ignored,out year);
 }
 static int TrainerCrc(byte[] b,int start,int length){
  int crc=65535;
  for(int i=start;i<start+length;i++){
   crc^=b[i]<<8;
   for(int bit=0;bit<8;bit++)crc=((crc<<1)^((crc&32768)==0?0:0x1021))&65535;
  }
  return crc;
 }
 internal static uint? BatteryTrainer(string path,string code){
  int year;
  return BatteryTrainer(path,code,out year);
 }
 internal static uint? BatteryTrainer(string path,string code,out int year){
  year=0;
  try{
   if(!File.Exists(path)||new FileInfo(path).Length!=524288)return null;
   var bytes=File.ReadAllBytes(path);
   if(bytes.Length!=524288)return null;
   if(code.StartsWith("IR")){
    bool sequel=code[2]=='D'||code[2]=='E';
    int size=sequel?0xb0:0x68,table=sequel?0x25f00:0x23f00;
    foreach(int start in new[]{0,table+256}){
     int t=start+0x19400,u=start+table,crc=TrainerCrc(bytes,t,size);
     if(crc==BitConverter.ToUInt16(bytes,t+size+2)&&crc==BitConverter.ToUInt16(bytes,u+54)
       &&TrainerCrc(bytes,u,sequel?0x94:0x8c)==BitConverter.ToUInt16(bytes,u+(sequel?0xa2:0x9a)))
      return BitConverter.ToUInt32(bytes,t+20);
    }
    return null;
   }
   uint? id;
   Gen4SaveInfo(bytes,code,out id,out year);
   return id;
  }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 static string Gen4SaveInfo(byte[] b,string code,out uint? id,out int year){
  year=0;
  id=null;
  uint major=0,minor=0;
  string found=null;
  foreach(int start in new[]{0,0x40000})foreach(int size in new[]{0xc100,0xcf2c,0xf628}){
   int end=start+size;
   if(BitConverter.ToInt32(b,end-12)!=size)continue;
   int magic=BitConverter.ToInt32(b,end-8);
   if(magic!=0x20060623&&magic!=0x20070903)continue;
   int crc=TrainerCrc(b,start,size-(size==0xf628?16:20));
   if(crc!=BitConverter.ToUInt16(b,end-2))continue;
   int trainer=start+(size==0xcf2c?0x68:0x64),lang=b[trainer+25],rom=b[trainer+28];
   if(lang<1||lang>8||lang==6)continue;
   string group=size==0xc100?"DPP":size==0xcf2c?"CPU":rom==7?"IPK":rom==8?"IPG":null;
   if(group==null)continue;
   string current=group+"-JEFID-SK"[lang];
   if(code!=null){
    // A shared HG/SS battery can retain the original game's ROM code.
    if(!(group=="DPP"?(code.StartsWith("ADA")||code.StartsWith("APA")):
         group=="CPU"?code.StartsWith("CPU"):code.StartsWith("IP")))continue;
    uint a=size==0xf628?0:BitConverter.ToUInt32(b,end-20),c=BitConverter.ToUInt32(b,end-16);
    if(id.HasValue&&unchecked((int)(a==major?c-minor:a-major))<=0)continue;
    major=a;minor=c;id=BitConverter.ToUInt32(b,trainer+16);
    year=0;
    if(group=="DPP"){
     uint y=BitConverter.ToUInt32(b,start+20),m=BitConverter.ToUInt32(b,start+24),d=BitConverter.ToUInt32(b,start+28);
     if(y<=99&&m>=1&&m<=12&&d>=1&&d<=DateTime.DaysInMonth(2000+(int)y,(int)m))year=2000+(int)y;
    }
    continue;
   }
   if(found!=null&&found!=current)return "????";
   found=current;
  }
  return found;
 }
 static string Gen5SaveCode(string source){
  using(var f=File.OpenRead(source)){
   if(f.Length!=524288)return null;
   var b=new byte[0xb4];f.Position=0x19400;
   if(f.Read(b,0,b.Length)!=b.Length)return null;
   int game=b[31]-20,lang=b[30];
   if(game<0||game>3||lang>8||lang==0||lang==6)return null;
   int length=game<2?0x68:0xb0,crc=65535;
   for(int i=0;i<length;i++){
    crc^=b[i]<<8;
    for(int bit=0;bit<8;bit++)crc=((crc<<1)^((crc&32768)==0?0:0x1021))&65535;
   }
   if(crc!=BitConverter.ToUInt16(b,length+2))return null;
   return new[]{"IRA","IRB","IRD","IRE"}[game]+"-JOFID-SK"[lang];
  }
 }
 static string MatchBattery(string source,string root,string[] known,Func<string,string> identity,out string platform){
  long size=new FileInfo(source).Length;
  platform=Pilot.EmeraldSaveSize(size)?"GBA":size==524288?"NDS":null;
  string name=Path.GetFileName(source);
  string originalName=name;
  name=System.Text.RegularExpressions.Regex.Replace(name,@"-\d{8}-\d{6}-\d{3}(?=\.sav$)","",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  var match=System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(name).ToUpperInvariant(),
   @"(?:^|[^A-Z0-9])([A-Z0-9]{3})([A-Z])([0-9]{2})?(?:\s*[(（][0-9]+[)）])?$");
  string group=match.Groups[1].Value;
  string code=catalog.ContainsKey(group)?group+match.Groups[2].Value:null;
  if(code!=null){
   string system=Platform(group);
   if((system!="GBA"&&system!="NDS")||(platform!=null&&platform!=system)){platform=null;return null;}
   platform=system;
  }
  string detected=platform;
  var candidates=known.Where(f=>detected==null||Path.GetFileName(Path.GetDirectoryName(f))==detected).ToArray();
  string fourth=detected=="NDS"&&identity!=null?Gen4SaveCode(source):null;
  if(fourth!=null){
   candidates=candidates.Where(f=>{
    string id=identity(f);
    return id!=null&&id.Length>=4&&id[3]==fourth[3]&&(fourth.StartsWith("DPP")?
     id.StartsWith("ADA")||id.StartsWith("APA"):id.StartsWith(fourth));
   }).ToArray();
   if(candidates.Length==0)return null;
  }
  var exact=candidates.Where(f=>String.Equals(Path.GetFileName(f),originalName,StringComparison.OrdinalIgnoreCase)).ToArray();
  if(exact.Length==0&&originalName!=name)
   exact=candidates.Where(f=>String.Equals(Path.GetFileName(f),name,StringComparison.OrdinalIgnoreCase)).ToArray();
  if(exact.Length==1){
   platform=Path.GetFileName(Path.GetDirectoryName(exact[0]));
   return exact[0];
  }
  if(code!=null&&identity!=null){
   string key=code+match.Groups[3].Value;
   var linked=candidates.Where(f=>identity(f).StartsWith(key,StringComparison.OrdinalIgnoreCase)).ToArray();
   if(linked.Length==1)return linked[0];
   if(linked.Length>1)return null;
  }
  if(detected!=null&&identity!=null&&code==null){
   if(detected=="NDS"){
    string titleId=DsTitle(name),data=fourth==null?Gen5SaveCode(source):null;
    if(data!=null&&titleId!=null&&!data.StartsWith(titleId))return null;
    string prefix=data??titleId;
    if(prefix!=null){
     var matches=candidates.Where(f=>identity(f).StartsWith(prefix,StringComparison.Ordinal)).ToArray();
     if(matches.Length==1)return matches[0];
    }
   }
   var english=System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(name),
    @"^(?:Pok[eé]mon|Pocket\s+Monsters)\s*(?:-\s*)?(.+?)(?:\s+Version)?\s*\((Japan|USA|France|Germany|Italy|Spain|Korea|Europe)\)(?:\s*\(Rev\s*(\d{1,2})\))?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
   if(english.Success){
    int region=Array.IndexOf(new[]{"JAPAN","USA","FRANCE","GERMANY","ITALY","SPAIN","KOREA","EUROPE"},english.Groups[2].Value.ToUpperInvariant());
    var linked=candidates.Where(f=>{
     string id=identity(f);string[] entry;int rev;
     if(region<0||id==null||id.Length<6||!catalog.TryGetValue(id.Substring(0,3),out entry)||!Int32.TryParse(id.Substring(4),out rev))return false;
     if(!String.Equals(entry[1],english.Groups[1].Value,StringComparison.OrdinalIgnoreCase))return false;
     bool eu=(id.StartsWith("IPG")||id.StartsWith("IPK"))&&id[3]=='E'&&rev==10;
     return "JEFDISKP"[region]==(eu?'P':id[3]=='O'?'E':id[3])&&(!english.Groups[3].Success||rev==Int32.Parse(english.Groups[3].Value));
    }).ToArray();
    if(linked.Length==1)return linked[0];
   }
   var title=System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(name),
    @"^(?:宝可梦\s*)?(.+?)\s*(日|美|德|法|意|西班牙|韩|欧)版(?:\s*(?:1\.|Rev\s*)(\d{1,2}))?(?:\s*[(（]\d+[)）])?$");
   if(title.Success){
    var linked=candidates.Where(f=>{
     string id=identity(f);
     string[] entry;
     if(id==null||id.Length<6||!catalog.TryGetValue(id.Substring(0,3),out entry)||entry[2]!=title.Groups[1].Value.Trim())return false;
     int rev;
     if(!Int32.TryParse(id.Substring(4),out rev))return false;
     int requested;
     if(title.Groups[3].Success&&(!Int32.TryParse(title.Groups[3].Value,out requested)||rev!=requested))return false;
     bool europe=(id.StartsWith("IPG")||id.StartsWith("IPK"))&&id[3]=='E'&&rev==10;
     int region=Array.IndexOf(new[]{"日","美","德","法","意","西班牙","韩","欧"},title.Groups[2].Value);
     return "JEDFISKP"[region]==(europe?'P':id[3]=='O'?'E':id[3]);
    }).ToArray();
    if(linked.Length==1)return linked[0];
   }
   if(fourth!=null&&!fourth.StartsWith("DPP")&&!english.Success&&!title.Success&&DsTitle(name)==null&&candidates.Length==1)return candidates[0];
  }
  return platform!=null&&candidates.Length==0?Path.Combine(root,platform,originalName):null;
 }
 static string ChooseImport(Form owner,string root,string[] known,Func<string,string> label,string preset,string home,Func<string,string> identity){
  using(var picker=new OpenFileDialog{Title=UI.T("导入游戏内存档","Import in-game save"),Filter=preset=="NGC"?CubeFilter:home!=null&&preset!="GBA"&&preset!="NDS"?"GBA / NDS / NGC|*.sav;*.gci;*.gcs;*.raw;*.gcp":"*.sav|*.sav",CheckFileExists=true}){
   picker.Multiselect=preset!="NGC";
   if(picker.ShowDialog(owner)!=DialogResult.OK)return null;
   string last=null;
   var errors=new System.Collections.Generic.List<string>();
   foreach(string source in picker.FileNames){
    try{
     string result=ImportOneSave(owner,root,known,label,preset,home,identity,source,picker.Title);
     if(result!=null)last=result;
    }catch(Exception error){errors.Add(Path.GetFileName(source)+"  "+error.Message);}
   }
   if(errors.Count>0)MessageBox.Show(owner,String.Join(Environment.NewLine,errors),picker.Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
   return last;
  }
 }
 static string ImportOneSave(Form owner,string root,string[] known,Func<string,string> label,string preset,string home,Func<string,string> identity,string source,string title){
   if(preset=="NGC"||!Path.GetExtension(source).Equals(".sav",StringComparison.OrdinalIgnoreCase)||CubeSav(source))
    return ImportCard(owner,home,source);
   string detected;
   string matched=MatchBattery(source,root,known,identity,out detected);
   if(matched!=null)return ImportBattery(source,matched);
   using(var d=new Form{Font=owner.Font,Icon=owner.Icon,Text=title,BackColor=Color.White,StartPosition=FormStartPosition.CenterParent,
    FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ClientSize=new Size(550,226)}){
    var name=new Label{Text=Path.GetFileName(source),AutoEllipsis=true,UseMnemonic=false};
    name.SetBounds(18,16,514,26);
    var platform=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    platform.Items.AddRange(new[]{"GBA","NDS"});platform.SetBounds(18,52,104,30);
    var game=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    game.SetBounds(134,52,398,30);
    var target=new TextBox{ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=Color.White,Multiline=true};
    target.SetBounds(18,98,514,60);
    var ok=new Button{Text=UI.T("复制到存档目录","Copy to saves"),Enabled=false};
    ok.SetBounds(230,172,174,36);
    var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel};
    cancel.SetBounds(416,172,116,36);
    d.Controls.AddRange(new Control[]{name,platform,game,target,ok,cancel});
    d.CancelButton=cancel;
    var titles=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=10,IntegralHeight=true};
    int left=detected==null?134:18;
    titles.SetBounds(left,52,184,30);
    game.SetBounds(left+194,52,532-left-194,30);
    game.MaxDropDownItems=9;
    d.Controls.Add(titles);
    string[] options=null,groups=null,all=null;
    Func<string,string> groupOf=f=>identity==null?"":identity(f).Substring(0,3);
    string dest=null;
    game.SelectedIndexChanged+=(s,e)=>{
     int idx=game.SelectedIndex;
     if(idx<0)return;
     if(idx==0&&titles.SelectedIndex>0){ok.Enabled=false;target.Text="";dest=null;return;}
     dest=idx==0?Path.Combine(root,platform.Text,Path.GetFileName(source)):options[idx-1];
     target.Text=dest;ok.Enabled=true;
     ok.Text=File.Exists(dest)?UI.T("导入为备份","Import as backup"):UI.T("复制到存档目录","Copy to saves");
    };
    titles.SelectedIndexChanged+=(s,e)=>{
     int index=titles.SelectedIndex;
     if(index<0)return;
     game.Items.Clear();
     game.Enabled=index>0;
     options=index==0?new string[0]:all.Where(f=>groupOf(f)==groups[index-1]).OrderBy(f=>identity==null?label(f):identity(f)).ToArray();
     game.Items.Add(index==0?Path.GetFileName(source):UI.T("版本","Version"));
     foreach(string f in options){
      string text=label(f);
      game.Items.Add(text.StartsWith(titles.Text)?text.Substring(titles.Text.Length).Trim():text);
     }
     game.SelectedIndex=0;
    };
    platform.SelectedIndexChanged+=(s,e)=>{
     all=known.Where(f=>Path.GetFileName(Path.GetDirectoryName(f))==platform.Text).ToArray();
     groups=all.Select(groupOf).Distinct().OrderBy(g=>Array.IndexOf(releaseOrder,g)).ToArray();
     titles.Items.Clear();
     titles.Items.Add(UI.T("保留原文件名","Keep original filename"));
     foreach(string g in groups)titles.Items.Add(catalog.ContainsKey(g)?GameName(g):platform.Text);
     string hint=DsTitle(source);
     if(hint==null)hint=groups.FirstOrDefault(g=>catalog.ContainsKey(g)&&System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileNameWithoutExtension(source),
      @"^(?:(?:Pocket\s+Monsters|Pok[eé]mon)\s*-?\s*)?"+System.Text.RegularExpressions.Regex.Escape(catalog[g][1])+@"(?:\s+Version)?\s*\(",System.Text.RegularExpressions.RegexOptions.IgnoreCase));
     titles.SelectedIndex=1+Array.IndexOf(groups,hint);
    };
    platform.SelectedItem=detected??preset;
    if(detected!=null){
     platform.Visible=false;
     name.Text=detected+"  "+name.Text;
     if(detected=="NDS"&&identity!=null){
      string data=Gen4SaveCode(source)??Gen5SaveCode(source),id=DsTitle(source);
      if(data!=null&&!catalog.ContainsKey(data.Substring(0,3)))data=null;
      if(id==null&&titles.SelectedIndex>0)id=groups[titles.SelectedIndex-1];
      if(data!=null&&id==null&&groups.Contains(data.Substring(0,3)))
       titles.SelectedIndex=1+Array.IndexOf(groups,data.Substring(0,3));
      if(data!=null&&id!=null&&!data.StartsWith(id)){
       name.Text=UI.T("文件名为","Filename: ")+GameName(id)+UI.T("，存档记录为"," / Save: ")+GameName(data.Substring(0,3))+" ("+Lang(data)+")"+UI.T("，请确认导入目标。",". Confirm destination.");
       titles.SelectedIndex=0;
      }
     }
    }
    ok.Click+=(s,e)=>{
     try{dest=ImportBattery(source,dest);d.DialogResult=DialogResult.OK;}
     catch(Exception ex){MessageBox.Show(d,ex.Message,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    };
    return d.ShowDialog(owner)==DialogResult.OK?dest:null;
   }
 }
 static string[] ScanBatteries(string root){
  var files=new System.Collections.Generic.List<string>();
  foreach(string platform in new[]{"GBA","NDS"}){
   string dir=Path.Combine(root,platform);
   if(!Directory.Exists(dir))continue;
   files.AddRange(Directory.GetFiles(dir,"*.sav").Where(f=>String.Equals(Path.GetExtension(f),".sav",StringComparison.OrdinalIgnoreCase)));
  }
  return files.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f=>f).ToArray();
 }
 void ManageSaves(){
  var known=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  foreach(string rom in games){
   string platform=Platform(GroupOf(rom));
   if(platform=="GBA"||platform=="NDS")known[Battery(rom,codes[rom])]=rom;
  }
  Func<string,string> label=file=>known.ContainsKey(file)?GameName(GroupOf(known[file]))+"    "+VariantLabel(known[file]):Path.GetFileNameWithoutExtension(file);
  Func<string,string> identity=file=>codes[known[file]]+revisions[known[file]].ToString("D2");
  using(var dlg=SaveLibraryWithCards(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"saves"),known.Keys.ToArray(),label,Font,Icon,Path.GetDirectoryName(index),identity))
  {
   var rows=(ListView)dlg.Controls.Find("AllSaves",true)[0];
   var platforms=dlg.Controls.OfType<ComboBox>().Single();
   platforms.Items.Add("3DS");
   platforms.SelectedIndexChanged+=(s,e)=>{
    if(platforms.Text!="3DS")return;
    platforms.SelectedIndex=0;
    CtrManager(dlg,Current==null?null:GroupOf(Current));
   };
   var menu=rows.ContextMenuStrip;
   var profile=new ToolStripMenuItem(UI.T("存档信息管理","Profile Manager"));
   menu.Items.Insert(0,profile);
   string linked=null;
   menu.Opening+=(s,e)=>{
    linked=null;
    string save=SingleSave(rows);
    profile.Visible=save!=null&&known.TryGetValue(save,out linked);
    profile.Enabled=linked!=null&&File.Exists(linked)&&(active==null||active==linked);
   };
   profile.Click+=(s,e)=>{if(linked!=null)dlg.DialogResult=DialogResult.OK;};
   if(dlg.ShowDialog(this)==DialogResult.OK&&linked!=null){
    Populate(false);SelectRom(linked);
    if(Current!=linked)return;
    Launch(4);
    if(DsGame)pilot.EditLinkedProfile(linked);
   }
  }
 }
 static Form SaveLibrary(string root,string[] known,Func<string,string> label,Font font,Icon icon){
  return SaveLibraryWithCards(root,known,label,font,icon,null);
 }
 static string CardCode(string path){
  using(var stream=File.OpenRead(path)){
   var head=new byte[64];
   if(stream.Read(head,0,64)!=64||stream.Length!=64L+8192L*(head[56]*256+head[57]))return null;
   string id=System.Text.Encoding.ASCII.GetString(head,0,6);
   if(!id.EndsWith("01")||!(id.StartsWith("GC6")||id.StartsWith("GXX"))||"JEP".IndexOf(id[3])<0)return null;
   return id.Substring(0,4);
  }
 }
 static string CardFolder(string home,string code){
  return Path.Combine(home,"Dolphin","User","GC",code[3]=='J'?"JAP":code[3]=='E'?"USA":"EUR","Card A");
 }
 static void RequireCardClosed(){
  if(Process.GetProcessesByName("Dolphin").Length!=0)
   throw new IOException(UI.T("请先关闭 Dolphin 再修改记忆卡。","Close Dolphin before changing the memory card."));
 }
 // A newly initialized Colosseum file reserves all three slots before the first save.
 static bool EmptyColoCard(byte[] data){
  if(data.Length!=0x60040)return false;
  for(int slot=0x6040;slot<data.Length;slot+=0x1e000){
   for(int i=0;i<0x1e000;i++){
    int expected=i<2?1:i==12?254:i==13||i>=8192?255:0;
    if(data[slot+i]!=expected)return false;
   }
  }
  return true;
 }
 static string ImportCard(Form owner,string home,string source){
  RequireCardClosed();
  byte[] bytes=SelectCubeSave(owner,source);
  if(bytes==null)return null;
  string code=System.Text.Encoding.ASCII.GetString(bytes,0,4);
  if(bytes.Length!=(code.StartsWith("GC6")?0x60040:0x56040))
   throw new InvalidDataException(UI.T("无效的 NGC 存档","Invalid NGC save"));
  if(code.StartsWith("GC6")&&EmptyColoCard(bytes))
   throw new InvalidDataException(code+"  "+UI.T("未找到游戏内存档。请先在游戏内保存，再导入记忆卡。","No in-game saves found. Save in the game before importing the memory card."));
  string name=System.Text.Encoding.ASCII.GetString(bytes,8,32).Split((char)0)[0];
  if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[a-zA-Z0-9_-]+$")||
     (code.StartsWith("GC6")&&!Pilot.ValidColoCard(bytes,code)))
   throw new InvalidDataException(UI.T("存档校验失败","Save validation failed"));
  string dir=CardFolder(home,code);
  var existing=Directory.Exists(dir)?Directory.GetFiles(dir,"*-"+code+"-*.gci"):new string[0];
  if(existing.Length>1)throw new IOException(UI.T("存在多个同版本存档","Multiple saves for this version"));
  string dest=existing.Length==1?existing[0]:Path.Combine(dir,"01-"+code+"-"+name+".gci");
  if(String.Equals(source,dest,StringComparison.OrdinalIgnoreCase))throw new IOException(UI.T("已是当前存档","Already the current save"));
  // The first block is a location on the original card, not part of the progress.
  if(existing.Length==1&&new FileInfo(dest).Length==bytes.Length){
   var current=File.ReadAllBytes(dest);
   current[54]=bytes[54];current[55]=bytes[55];
   if(current.SequenceEqual(bytes)){
    if(owner!=null)MessageBox.Show(owner,UI.T("与当前存档相同，已跳过导入和备份。","Identical to the current save. Import and backup skipped."),owner.Text);
    return dest;
   }
  }
  if(owner!=null&&MessageBox.Show(owner,GameName(code.Substring(0,3))+"  "+code+"  Card A\n\n"+
    Path.GetFileName(source)+"  →  GCI\n"+dest+"\n\n"+
    UI.T("只导入这份存档，保留原文件。","Only this save will be imported. The source file stays unchanged.")+"\n"+
    (existing.Length==0?UI.T("导入此存档？","Import this save?"):UI.T("先备份当前存档，再导入此版本？","Back up the current save and import this version?")),
    owner.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return null;
  RequireCardClosed();
  Directory.CreateDirectory(dir);
  string stage=Path.Combine(home,Guid.NewGuid()+".tmp");
  try{
   File.WriteAllBytes(stage,bytes);
   if(existing.Length==0)File.Move(stage,dest);
   else ChangeCard(Path.Combine(home,"Backups",code),dest,stage);
   return dest;
  }finally{if(File.Exists(stage))File.Delete(stage);}
 }
 static string ChangeCard(string folder,string activeCard,string restore){
  if(restore!=null&&Process.GetProcessesByName("Dolphin").Length!=0)
   throw new IOException(UI.T("恢复前请先关闭 Dolphin。","Close Dolphin before restoring."));
  string code=CardCode(activeCard);
  if(code==null||Path.GetFileName(folder)!=code)throw new InvalidDataException();
  Directory.CreateDirectory(folder);
  string copy=Path.Combine(folder,code+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".gci");
  if(restore==null){
   CopyNew(activeCard,copy);
   File.SetLastWriteTime(copy,DateTime.Now);
   return copy;
  }
  string temp=Path.Combine(folder,Guid.NewGuid()+".tmp");
  try{
   File.Copy(restore,temp,false);
   if(CardCode(temp)!=code||new FileInfo(temp).Length!=new FileInfo(activeCard).Length||
      !File.ReadAllBytes(temp).Take(40).Skip(8).SequenceEqual(File.ReadAllBytes(activeCard).Take(40).Skip(8)))
    throw new InvalidDataException(UI.T("存档与当前记忆卡不匹配","Save does not match the memory card"));
   File.Replace(temp,activeCard,copy);
   File.SetLastWriteTime(copy,DateTime.Now);
   return activeCard;
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 static string BatteryBackups(string save){
  var platform=new DirectoryInfo(Path.GetDirectoryName(save));
  if((platform.Name!="GBA"&&platform.Name!="NDS")||!Path.GetExtension(save).Equals(".sav",StringComparison.OrdinalIgnoreCase))
   throw new InvalidDataException(save);
  return Path.Combine(platform.Parent.FullName,"Backups",platform.Name,Path.GetFileName(save));
 }
 static string SnapshotBattery(string save,string note){
  return StoreBatteryBackup(save,save,note);
 }
 static string StoreBatteryBackup(string save,string source,string note){
  string folder=BatteryBackups(save);
  byte[] bytes=File.ReadAllBytes(source);
  if(bytes.Length==0)throw new InvalidDataException(source);
  Directory.CreateDirectory(folder);
  string file=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".sav");
  string tmp=file+".tmp";
  try{
   File.WriteAllBytes(tmp,bytes);
   WriteSaveNote(file+".txt",note);
   File.Move(tmp,file);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
  return file;
 }
 static string RestoreBattery(string save,string backup){
  if(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(backup)),Path.GetFullPath(BatteryBackups(save)),StringComparison.OrdinalIgnoreCase)||
     !Path.GetExtension(backup).Equals(".sav",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(backup);
  using(new SaveLease(save,true)){
   byte[] bytes=File.ReadAllBytes(backup);
   if(bytes.Length==0)throw new InvalidDataException(backup);
   string root=Directory.GetParent(Path.GetDirectoryName(save)).FullName;
   string note=SaveNotePath(root,save,false);
   string restored=File.Exists(backup+".txt")?File.ReadAllText(backup+".txt"):"";
   if(File.Exists(save)){
    string prior=File.Exists(note)?File.ReadAllText(note):"";
    SnapshotBattery(save,UI.T("恢复前自动备份","Before restore")+(prior==""?"":"  "+prior));
   }
   Pilot.Atomic(save,bytes);
   WriteSaveNote(note,restored);
   return save;
  }
 }
 static string SaveNotePath(string root,string file,bool backup){
  string folder=Path.GetFileName(Path.GetDirectoryName(file));
  if(Path.GetExtension(file).Equals(".gci",StringComparison.OrdinalIgnoreCase))
   folder=Path.Combine("NGC",backup?"Backups":"CardA",backup?folder:CardCode(file));
  return Path.Combine(root,"notes",folder,Path.GetFileName(file)+".txt");
 }
 static void WriteSaveNote(string path,string text){
  text=text.Trim();
  if(text.Length==0){if(File.Exists(path))File.Delete(path);}
  else Pilot.Atomic(path,System.Text.Encoding.UTF8.GetBytes(text));
 }
 static bool EditSaveNote(Form owner,string file,string path,Action<string> snapshot=null){
  using(var d=new Form{Text=snapshot==null?UI.T("编辑备注","Edit note"):UI.T("备份存档  备注（可选）","Back up save  Optional note"),Icon=owner.Icon,Font=owner.Font,BackColor=Color.White,
   FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(440,151)}){
   var name=new Label{Text=Path.GetFileName(file),UseMnemonic=false,AutoEllipsis=true};
   name.SetBounds(16,14,408,26);
   var input=new TextBox{Name="SaveNote",MaxLength=160,Text=File.Exists(path)?File.ReadAllText(path):""};
   input.SetBounds(16,46,408,30);
   var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel};
   cancel.SetBounds(206,96,104,36);
   var ok=new Button{Text=snapshot==null?UI.T("保存","Save"):UI.T("备份","Back up")};
   ok.SetBounds(320,96,104,36);
   ok.Click+=(o,e)=>{
    try{
     if(!File.Exists(file))throw new FileNotFoundException(file);
     if(snapshot!=null)snapshot(input.Text);else WriteSaveNote(path,input.Text);
     d.DialogResult=DialogResult.OK;
    }catch(Exception error){MessageBox.Show(d,error.Message,d.Text);}
   };
   d.Controls.AddRange(new Control[]{name,input,cancel,ok});
   d.AcceptButton=ok;d.CancelButton=cancel;d.ActiveControl=input;
   return d.ShowDialog(owner)==DialogResult.OK;
  }
 }
 static Form SaveLibraryWithCards(string root,string[] known,Func<string,string> label,Font font,Icon icon,string home,Func<string,string> identity=null){
  var dlg=new Form{Text=UI.T("存档管理","Manage saves"),Font=font,Icon=icon,BackColor=Color.White,
   StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(910,460)};
  dlg.MinimumSize=new Size(dlg.Width-150,dlg.Height);
  var filter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  filter.Items.AddRange(new[]{UI.T("全部平台","All systems"),"GBA","NDS","NGC"});filter.SelectedIndex=0;
  filter.SetBounds(18,18,142,32);
  var find=new Label{Text=UI.T("搜索","Search"),TextAlign=ContentAlignment.MiddleRight};
  find.SetBounds(164,18,72,26);
  var query=new TextBox{Name="SearchSaves",Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};
  query.SetBounds(244,18,524,28);
  var refresh=new Button{Text=UI.T("刷新","Refresh"),Anchor=AnchorStyles.Top|AnchorStyles.Right};
  refresh.SetBounds(782,14,110,34);
  var rows=new ListView{Name="AllSaves",CheckBoxes=true,View=View.Details,FullRowSelect=true,MultiSelect=true,HideSelection=false,
   ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Clickable,BorderStyle=BorderStyle.FixedSingle,
   Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
  rows.SetBounds(18,62,874,328);
  rows.Columns.Add(UI.T("平台","System"),102);
  rows.Columns.Add(UI.T("游戏与版本","Game / version"),209);
  rows.Columns.Add(UI.T("存档文件","Save file"),244);
  rows.Columns.Add(UI.T("修改时间","Modified"),179);
  rows.Columns.Add(UI.T("备注","Note"),180).DisplayIndex=2;
  var order=new SaveOrder();
  var titles=rows.Columns.Cast<ColumnHeader>().Select(h=>h.Text).ToArray();
  rows.ColumnClick+=(s,e)=>{
   if(order.column>=0)rows.Columns[order.column].Text=titles[order.column];
   order.descending=e.Column==order.column?!order.descending:e.Column==3;
   order.column=e.Column;
   rows.Columns[e.Column].Text=titles[e.Column]+(order.descending?" ▼":" ▲");
   if(rows.ListViewItemSorter==null)rows.ListViewItemSorter=order;
   else rows.Sort();
  };
  Action sizeColumns=()=>{
   int space=rows.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4;
   int flex=Math.Max(280,space-rows.Columns[0].Width-rows.Columns[1].Width-rows.Columns[3].Width);
   rows.Columns[4].Width=flex/2;rows.Columns[2].Width=flex-flex/2;
  };
  rows.Resize+=(s,e)=>sizeColumns();
  var summary=new Label{Anchor=AnchorStyles.Left|AnchorStyles.Bottom,TextAlign=ContentAlignment.MiddleLeft};
  summary.SetBounds(18,405,235,36);
  var import=new Button{Name="ImportSave",Text=UI.T("导入存档…","Import save…"),Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  import.SetBounds(606,405,160,38);
  var card=new Button{Name="CardAction",Text=UI.T("备份","Back up"),Enabled=false,Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  card.SetBounds(418,405,172,38);
  var close=new Button{Text=UI.T("关闭","Close"),DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  close.SetBounds(782,405,110,38);
  dlg.Controls.AddRange(new Control[]{filter,find,query,refresh,rows,summary,import,close,card});
  if(home!=null){
   summary.Width=148;
   var convert=new Button{Text=UI.T("转换…","Convert…"),Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
   convert.SetBounds(170,405,90,38);
   convert.Click+=(s,e)=>{
    try{ExportCube(dlg,null);}catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
   };
   dlg.Controls.Add(convert);
  }

  sizeColumns();
  dlg.CancelButton=close;
  var entries=new System.Collections.Generic.List<ListViewItem>();
  Func<string> selected=()=>SingleSave(rows);
  var cards=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  var backups=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  Func<string,bool> isCard=f=>f!=null&&cards.ContainsKey(f);
  bool syncing=false;
  Action updateCard=()=>{
   if(syncing)return;
   int marked=rows.CheckedIndices.Count;
   int count=marked>0?marked:rows.SelectedIndices.Count;
   if(marked>0||count>1)summary.Text=UI.T("已选 "+count+" / "+rows.Items.Count+" 项",count+" of "+rows.Items.Count+" selected");
   else summary.Text=home!=null?rows.Items.Count+UI.T(" 项"," items"):rows.Items.Count==0?UI.T("未找到游戏内存档","No in-game saves found"):rows.Items.Count+UI.T(" 项  仅游戏内存档"," items  In-game saves only");
   import.Text=filter.Text=="NGC"?UI.T("导入为 GCI…","Import as GCI…"):UI.T("导入存档…","Import save…");
   string f=selected();
   card.Enabled=f!=null;
   if(!isCard(f)){
    card.Text=f!=null&&backups.ContainsKey(f)?UI.T("恢复备份…","Restore backup…"):UI.T("备份存档…","Back up save…");
    return;
   }
   card.Text=isCard(f)&&cards[f]!=f?UI.T("恢复备份…","Restore backup…"):UI.T("备份记忆卡存档","Back up GCI");
   import.Enabled=true;
  };
  rows.SelectedIndexChanged+=(s,e)=>updateCard();
  rows.ItemChecked+=(s,e)=>{
   if(syncing)return;
   syncing=true;
   try{
    foreach(ListViewItem item in rows.Items)if(item.Selected!=item.Checked)item.Selected=item.Checked;
   }finally{syncing=false;}
   updateCard();
  };
  Func<string,string> notePath=f=>backups.ContainsKey(f)?f+".txt":SaveNotePath(root,f,isCard(f)&&cards[f]!=f);
  Action loadCards=()=>{
   cards.Clear();
   if(home==null)return;
   foreach(string code in new[]{"GC6J","GC6E","GC6P","GXXJ","GXXE","GXXP"}){
    string dir=CardFolder(home,code);
    string folder=Path.Combine(home,"Backups",code);
    var files=Directory.Exists(dir)?Directory.GetFiles(dir,"*-"+code+"-*.gci").Where(f=>CardCode(f)==code).ToArray():new string[0];
    string current=files.Length==1?files[0]:null;
    Action<string,bool> add=(f,backup)=>{
     cards[f]=backup?current:f;
     string title=GameName(code.Substring(0,3))+"  "+code;
     entries.Add(new ListViewItem(new[]{"NGC",title,backup?Path.GetFileName(f):UI.T("当前存档  Card A","Current  Card A"),File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm")}){Tag=f,ToolTipText=f,ForeColor=backup?SystemColors.WindowText:Color.FromArgb(24,101,145)});
    };
    foreach(string f in files)add(f,false);
    if(Directory.Exists(folder))foreach(string f in Directory.GetFiles(folder,"*.gci").OrderByDescending(File.GetLastWriteTimeUtc))add(f,true);
   }
  };
  Action render=()=>{
   string prior=selected(),term=query.Text.Trim();
   syncing=true;
   rows.BeginUpdate();rows.Items.Clear();
   foreach(var item in entries)item.Checked=false;
   foreach(var item in entries){
    if(filter.SelectedIndex>0&&item.Text!=filter.Text)continue;
    if((item.SubItems[1].Text+" "+item.SubItems[2].Text+" "+item.SubItems[4].Text).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
    rows.Items.Add(item);item.Selected=(string)item.Tag==prior;
   }
   rows.EndUpdate();
   if(order.column>=0)rows.Sort();
   syncing=false;
   if(rows.Items.Count>0&&selected()==null)rows.Items[0].Selected=true;
   if(selected()!=null)rows.SelectedItems[0].EnsureVisible();

   updateCard();

  };
  Action load=()=>{
   entries.Clear();backups.Clear();
   try{
    foreach(string file in ScanBatteries(root)){
     string source=file;
     bool exists=File.Exists(source);
     if(!exists)continue;
     string platform=Path.GetFileName(Path.GetDirectoryName(file));
     entries.Add(new ListViewItem(new[]{platform,label(file),Path.GetFileName(file),File.GetLastWriteTime(source).ToString("yyyy-MM-dd HH:mm")}){Tag=file,ToolTipText=source});
    }
    foreach(string platform in new[]{"GBA","NDS"}){
     string parent=Path.Combine(root,"Backups",platform);
     if(!Directory.Exists(parent))continue;
     foreach(string dir in Directory.GetDirectories(parent,"*.sav")){
      string save=Path.Combine(root,platform,Path.GetFileName(dir));
      foreach(string file in Directory.GetFiles(dir,"*.sav").OrderByDescending(File.GetLastWriteTimeUtc)){
       backups[file]=save;
       entries.Add(new ListViewItem(new[]{platform,label(save),UI.T("备份  ","Backup  ")+Path.GetFileName(save),File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss")}){Tag=file,ToolTipText=file,ForeColor=Color.FromArgb(24,101,145)});
      }
     }
    }
    loadCards();
    foreach(var item in entries){
     item.SubItems[3].Tag=File.GetLastWriteTimeUtc(item.ToolTipText);
     string text="";
     try{
      string path=notePath((string)item.Tag);
      if(File.Exists(path))text=File.ReadAllText(path);
     }catch(Exception ex){item.ToolTipText+="\n"+ex.Message;}
     item.SubItems.Add(text);
     if(text.Length>0)item.ToolTipText=text+"\n"+item.ToolTipText;
    }
    sizeColumns();render();
   }catch(Exception ex){render();MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  card.Click+=(s,e)=>{
   var chosen=SingleSaveRow(rows);
   if(chosen==null)return;
   string file=(string)chosen.Tag;
   if(!isCard(file)){
    try{
     string focus=null;
     if(backups.ContainsKey(file)){
      string save=backups[file];
      string prompt=UI.T("恢复这份备份？如有当前存档，将先自动备份。","Restore this backup? The current save will be backed up first.");
      if(MessageBox.Show(dlg,prompt+"\n\n"+label(save)+"\n"+chosen.SubItems[3].Text+"\n"+chosen.SubItems[4].Text,
       dlg.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
      focus=RestoreBattery(save,file);
     }else{
      if(!EditSaveNote(dlg,file,notePath(file),text=>focus=SnapshotBattery(file,text)))return;
     }
     query.Clear();load();
     foreach(ListViewItem row in rows.Items)if((string)row.Tag==focus){rows.SelectedItems.Clear();row.Selected=row.Focused=true;row.EnsureVisible();break;}
    }catch(IOException ex){MessageBox.Show(dlg,UI.T("请确认已在游戏内保存并关闭模拟器。","Save in-game and close the emulator.")+"\n"+ex.Message,dlg.Text);}
    catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
    return;
   }
   string current=cards[file];
   try{
    if(file!=current){
     if(CardCode(file)!=Path.GetFileName(Path.GetDirectoryName(file)))throw new InvalidDataException();
     string restored=ImportCard(dlg,home,file);
     if(restored!=null){query.Clear();load();foreach(ListViewItem item in rows.Items)if((string)item.Tag==restored){rows.SelectedItems.Clear();item.Selected=true;break;}}
     return;
    }
    string code=CardCode(current);
    if(code==null)throw new InvalidDataException();
    string dest=ChangeCard(Path.Combine(home,"Backups",code),current,null);
    query.Clear();load();
    foreach(ListViewItem item in rows.Items)if((string)item.Tag==dest){rows.SelectedItems.Clear();item.Selected=true;item.EnsureVisible();break;}
   }catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  };
  import.Click+=(s,e)=>{
   string dest;
   try{dest=ChooseImport(dlg,root,known,label,filter.Text,home,identity);}
   catch(Exception error){MessageBox.Show(dlg,error.Message,dlg.Text);return;}
   if(dest==null)return;
   if(filter.Text=="GBA"||filter.Text=="NDS"){
    var folder=Directory.GetParent(dest);
    filter.SelectedItem=folder.Name.EndsWith(".sav",StringComparison.OrdinalIgnoreCase)?folder.Parent.Name:folder.Name;
   }
   query.Clear();load();
   foreach(ListViewItem row in rows.Items)if(String.Equals((string)row.Tag,dest,StringComparison.OrdinalIgnoreCase)){
    rows.SelectedItems.Clear();row.Selected=true;row.EnsureVisible();break;
   }
  };
  var menu=new ContextMenuStrip();
  Action<string> edit=file=>{
   if(file==null)return;
   try{if(EditSaveNote(dlg,file,notePath(file)))load();}
   catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  var snapshot=menu.Items.Add("",null,(o,e)=>card.PerformClick());
  menu.Opening+=(o,e)=>snapshot.Text=card.Text;
  var note=menu.Items.Add(UI.T("编辑备注…","Edit note…"));
  ((ToolStripMenuItem)note).ShortcutKeyDisplayString="F2";
  rows.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.F2){e.SuppressKeyPress=true;edit(selected());}};
  var reveal=menu.Items.Add(UI.T("打开存档所在位置","Show in folder"));
  var delete=menu.Items.Add(UI.T("删除存档文件","Delete save file"));
  ToolStripItem export=null;
  if(home!=null)export=menu.Items.Add(UI.T("导出存档…","Export save…"));
  rows.ContextMenuStrip=menu;
  dlg.Disposed+=(s,e)=>menu.Dispose();
  rows.MouseUp+=(s,e)=>{
   if(e.Button!=MouseButtons.Left||(Control.ModifierKeys&(Keys.Control|Keys.Shift))==0||
      (rows.HitTest(e.Location).Location&ListViewHitTestLocations.StateImage)!=0)return;
   syncing=true;
   try{foreach(ListViewItem row in rows.Items)row.Checked=row.Selected;}
   finally{syncing=false;updateCard();}
  };
  bool blankContext=false;
  rows.MouseDown+=(s,e)=>{
   blankContext=false;
   if(e.Button!=MouseButtons.Right)return;
   var row=rows.GetItemAt(e.X,e.Y);
   if(row==null){blankContext=true;return;}
   // Right-clicking a checked row keeps the batch. Outside it, switch
   // visibly to the clicked row before building any single-file actions.
   bool marked=rows.CheckedIndices.Count>0;
   if(!marked&&row.Selected)return;
   bool keepBatch=marked&&row.Checked;
   syncing=true;
   try{
    foreach(ListViewItem item in rows.Items){
     if(!keepBatch&&item.Checked)item.Checked=false;
     bool select=keepBatch?item.Checked:item==row;
     if(item.Selected!=select)item.Selected=select;
    }
    row.Focused=true;
   }finally{syncing=false;updateCard();}
  };
  string target=null;
  ListViewItem[] targets=null;
  menu.Opening+=(s,e)=>{
   targets=blankContext?new ListViewItem[0]:SaveSelection(rows);
   blankContext=false;
   target=targets.Length==1?(string)targets[0].Tag:null;
   e.Cancel=targets.Length==0;
   snapshot.Visible=note.Visible=reveal.Visible=target!=null;
   if(export!=null)export.Visible=isCard(target);
   delete.Text=targets.Length>1?UI.T("删除选中的 "+targets.Length+" 份存档…","Delete "+targets.Length+" selected saves…"):UI.T("删除存档文件","Delete save file");
  };
  ((ToolStripMenuItem)delete).ShortcutKeyDisplayString="Del";
  Action<string> show=file=>{
   if(file==null)return;
   try{if(File.Exists(file))Process.Start("explorer.exe","/select,\""+file+"\"");else load();}
   catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  if(export!=null)export.Click+=(s,e)=>{
   try{ExportCube(dlg,target);}catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  note.Click+=(s,e)=>edit(target);
  reveal.Click+=(s,e)=>show(target);
  rows.ItemActivate+=(s,e)=>{if(rows.SelectedItems.Count==1&&selected()==(string)rows.SelectedItems[0].Tag)show(selected());};
  Action<ListViewItem[]> recycleSelection=selection=>{
   if(selection==null||selection.Length==0)return;
   var files=selection.Select(row=>(string)row.Tag).ToArray();
   var stamps=new long[files.Length];
   var sizes=new long[files.Length];
   for(int i=0;i<files.Length;i++){
    string file=files[i];
    try{
     if(isCard(file)){if(cards[file]==file)RequireCardClosed();}
     else if(!backups.ContainsKey(file)){
      try{using(new SaveLease(file,true)){}}
      catch(IOException){throw new IOException(UI.T("请先关闭使用此存档的游戏。","Close the game using this save first."));}
     }
     var info=new FileInfo(file);
     sizes[i]=info.Length;stamps[i]=info.LastWriteTimeUtc.Ticks;
    }catch(Exception ex){
     MessageBox.Show(dlg,file+"\n"+ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
     return;
    }
   }
   string prompt=files.Length==1?UI.T("将此存档移到回收站？","Move this save to the Recycle Bin?")+"\n\n"+label(files[0])+"\n"+files[0]:
    UI.T("将选中的 "+files.Length+" 份存档及其备注移到回收站？","Move "+files.Length+" selected saves and their notes to the Recycle Bin?")+
    "\n\n"+String.Join("\n",selection.Take(8).Select(row=>row.Text+"  "+row.SubItems[1].Text+"  "+Path.GetFileName((string)row.Tag)+"  "+row.SubItems[3].Text))+
    (files.Length>8?UI.T("\n另有 "+(files.Length-8)+" 份存档","\nAnd "+(files.Length-8)+" more saves"):"");
   if(MessageBox.Show(dlg,prompt,dlg.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
   int moved=0;
   for(int i=0;i<files.Length;i++){
    string file=files[i],pending=file;
    try{
     string memo=notePath(file);
     if(isCard(file)||backups.ContainsKey(file)){
      if(isCard(file)&&cards[file]==file)RequireCardClosed();
      RecycleFile(file,stamps[i],sizes[i],dlg.Handle,false);
     }else RecycleBattery(file,stamps[i],sizes[i],dlg.Handle);
     if(File.Exists(file))throw new OperationCanceledException();
     moved++;
     if(File.Exists(memo)){
      pending=memo;
      var meta=new FileInfo(memo);
      RecycleFile(memo,meta.LastWriteTimeUtc.Ticks,meta.Length,dlg.Handle,false);
      if(File.Exists(memo))throw new OperationCanceledException();
     }
    }catch(Exception ex){
     MessageBox.Show(dlg,UI.T("已移到回收站","Moved to Recycle Bin")+" "+moved+" / "+files.Length+"\n\n"+pending+"\n"+ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
     break;
    }
   }
   load();
   rows.SelectedItems.Clear();
  };
  delete.Click+=(s,e)=>recycleSelection(targets);
  rows.PreviewKeyDown+=(s,e)=>{
   blankContext=false;
   if(e.KeyData==Keys.Escape&&rows.CheckedIndices.Count>0)e.IsInputKey=true;
  };
  rows.KeyDown+=(s,e)=>{
   if(e.KeyData==(Keys.Control|Keys.A)){
    e.SuppressKeyPress=true;
    rows.BeginUpdate();
    syncing=true;
    try{foreach(ListViewItem row in rows.Items)row.Checked=row.Selected=true;}
    finally{rows.EndUpdate();syncing=false;updateCard();}
   }else if(e.KeyData==Keys.Escape&&rows.CheckedIndices.Count>0){
    e.SuppressKeyPress=true;
    syncing=true;
    try{foreach(ListViewItem row in rows.Items)row.Checked=row.Selected=false;}
    finally{syncing=false;updateCard();}
   }else if(e.KeyData==Keys.Delete){
    e.SuppressKeyPress=true;
    recycleSelection(SaveSelection(rows));
   }
  };
  query.TextChanged+=(s,e)=>render();filter.SelectedIndexChanged+=(s,e)=>render();
  dlg.Layout+=(s,e)=>{
   int margin=filter.Left,right=dlg.ClientSize.Width-margin,gap=margin*8/9;
   refresh.Left=right-refresh.Width;
   query.Width=Math.Max(1,refresh.Left-gap-query.Left);
   close.Left=right-close.Width;
   import.Left=close.Left-gap-import.Width;
   card.Left=import.Left-gap-card.Width;
   rows.Width=Math.Max(1,right-rows.Left);
  };
  refresh.Click+=(s,e)=>load();dlg.Shown+=(s,e)=>load();
  return dlg;
 }
 }
