using System.Runtime.InteropServices;
using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;

public sealed partial class Library {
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
 static void RecycleBattery(string save,long ticks,long size,IntPtr owner){
  using(new SaveLease(save,true)){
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
    using(File.Open(Path.Combine(HistoryDirectory(save),"skip-import"),FileMode.OpenOrCreate)){}
    op.PerformOperations();
    bool aborted;op.GetAnyOperationsAborted(out aborted);
    if(!aborted&&File.Exists(save))throw new IOException(UI.T("未能移到回收站。","Could not move the save to the Recycle Bin."));
   }finally{
    if(item!=IntPtr.Zero)Marshal.Release(item);
    Marshal.FinalReleaseComObject(op);
   }
  }
 }
 Button manageSaves;
 static void ImportBattery(string source,string save){
  if(!String.Equals(Path.GetExtension(source),".sav",StringComparison.OrdinalIgnoreCase)||new FileInfo(source).Length==0)
   throw new IOException(UI.T("请选择非空的 .sav 文件。","Select a non-empty .sav file."));
  using(new SaveLease(save,true)){
   if(File.Exists(save))throw new IOException(UI.T("已有同名存档，请先在存档管理中删除旧档。","Delete the existing save in the manager first."));
   CopyNew(source,save);
  }
 }
 static string ChooseImport(Form owner,string root,string[] known,Func<string,string> label,string preset){
  using(var picker=new OpenFileDialog{Title=UI.T("导入游戏内存档","Import in-game save"),Filter="*.sav|*.sav",CheckFileExists=true}){
   if(picker.ShowDialog(owner)!=DialogResult.OK)return null;
   string source=picker.FileName;
   using(var d=new Form{Font=owner.Font,Icon=owner.Icon,Text=picker.Title,BackColor=Color.White,StartPosition=FormStartPosition.CenterParent,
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
    string[] options=null;
    string dest=null;
    game.SelectedIndexChanged+=(s,e)=>{
     int idx=game.SelectedIndex;
     if(idx<0)return;
     dest=idx==0?Path.Combine(root,platform.Text,Path.GetFileName(source)):options[idx-1];
     target.Text=dest;ok.Enabled=true;
    };
    platform.SelectedIndexChanged+=(s,e)=>{
     game.Items.Clear();
     game.Items.Add(UI.T("保留原文件名","Keep original filename"));
     options=known.Where(f=>Path.GetFileName(Path.GetDirectoryName(f))==platform.Text).ToArray();
     foreach(string f in options)game.Items.Add(label(f));
     game.SelectedIndex=0;
    };
    platform.SelectedItem=preset;
    ok.Click+=(s,e)=>{
     try{ImportBattery(source,dest);d.DialogResult=DialogResult.OK;}
     catch(Exception ex){MessageBox.Show(d,ex.Message,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    };
    return d.ShowDialog(owner)==DialogResult.OK?dest:null;
   }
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
  using(var dlg=SaveLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"saves"),known.Keys.ToArray(),label,Font,Icon))
   dlg.ShowDialog(this);
 }
 static Form SaveLibrary(string root,string[] known,Func<string,string> label,Font font,Icon icon){
  var dlg=new Form{Text=UI.T("存档管理","Manage saves"),Font=font,Icon=icon,BackColor=Color.White,
   StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(760,460)};
  dlg.MinimumSize=dlg.Size;
  var filter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  filter.Items.AddRange(new[]{"GBA + NDS","GBA","NDS"});filter.SelectedIndex=0;
  filter.SetBounds(18,18,142,32);
  var find=new Label{Text=UI.T("搜索","Search"),TextAlign=ContentAlignment.MiddleRight};
  find.SetBounds(164,18,72,26);
  var query=new TextBox{Name="SearchSaves",Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};
  query.SetBounds(244,18,374,28);
  var refresh=new Button{Text=UI.T("刷新","Refresh"),Anchor=AnchorStyles.Top|AnchorStyles.Right};
  refresh.SetBounds(632,14,110,34);
  var rows=new ListView{Name="AllSaves",View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
   ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle,
   Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
  rows.SetBounds(18,62,724,328);
  rows.Columns.Add(UI.T("平台","System"),80);
  rows.Columns.Add(UI.T("游戏与版本","Game / version"),209);
  rows.Columns.Add(UI.T("存档文件","Save file"),244);
  rows.Columns.Add(UI.T("修改时间","Modified"),162);
  rows.Resize+=(s,e)=>rows.Columns[2].Width=Math.Max(150,rows.ClientSize.Width-rows.Columns[0].Width-rows.Columns[1].Width-rows.Columns[3].Width-SystemInformation.VerticalScrollBarWidth-3);
  var summary=new Label{Anchor=AnchorStyles.Left|AnchorStyles.Bottom,TextAlign=ContentAlignment.MiddleLeft};
  summary.SetBounds(18,405,235,36);
  var import=new Button{Name="ImportSave",Text=UI.T("导入存档…","Import save…"),Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  import.SetBounds(456,405,160,38);
  var close=new Button{Text=UI.T("关闭","Close"),DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  close.SetBounds(632,405,110,38);
  dlg.Controls.AddRange(new Control[]{filter,find,query,refresh,rows,summary,import,close});
  dlg.CancelButton=close;
  var entries=new System.Collections.Generic.List<ListViewItem>();
  Func<string> selected=()=>rows.SelectedItems.Count==0?null:(string)rows.SelectedItems[0].Tag;
  Action render=()=>{
   string prior=selected(),term=query.Text.Trim();
   rows.BeginUpdate();rows.Items.Clear();
   foreach(var item in entries){
    if(filter.SelectedIndex>0&&item.Text!=filter.Text)continue;
    if((item.SubItems[1].Text+" "+item.SubItems[2].Text).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
    rows.Items.Add(item);item.Selected=(string)item.Tag==prior;
   }
   rows.EndUpdate();
   if(rows.Items.Count>0&&selected()==null)rows.Items[0].Selected=true;
   if(selected()!=null)rows.SelectedItems[0].EnsureVisible();

   summary.Text=rows.Items.Count==0?UI.T("未找到游戏内存档","No in-game saves found"):rows.Items.Count+UI.T(" 项   ·   仅游戏内存档"," items   ·   In-game saves only");
  };
  Action load=()=>{
   entries.Clear();
   try{
    foreach(string file in ScanBatteries(root)){
     string source=file;
     bool exists=File.Exists(source);
     if(!exists)continue;
     string platform=Path.GetFileName(Path.GetDirectoryName(file));
     entries.Add(new ListViewItem(new[]{platform,label(file),Path.GetFileName(file),File.GetLastWriteTime(source).ToString("yyyy-MM-dd HH:mm")}){Tag=file,ToolTipText=source});
    }
    render();
   }catch(Exception ex){render();MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  import.Click+=(s,e)=>{
   string dest=ChooseImport(dlg,root,known,label,filter.Text);
   if(dest==null)return;
   query.Clear();load();
   foreach(ListViewItem row in rows.Items)if(String.Equals((string)row.Tag,dest,StringComparison.OrdinalIgnoreCase)){
    row.Selected=true;row.EnsureVisible();break;
   }
  };
  var menu=new ContextMenuStrip();
  var reveal=menu.Items.Add(UI.T("打开存档所在位置","Show in folder"));
  var delete=menu.Items.Add(UI.T("删除存档文件","Delete save file"));
  rows.ContextMenuStrip=menu;
  dlg.Disposed+=(s,e)=>menu.Dispose();
  rows.MouseDown+=(s,e)=>{
   if(e.Button!=MouseButtons.Right)return;
   var row=rows.GetItemAt(e.X,e.Y);
   rows.SelectedItems.Clear();
   if(row!=null){row.Selected=true;row.Focused=true;}
  };
  string target=null;
  menu.Opening+=(s,e)=>{target=selected();e.Cancel=target==null;};
  Action<string> show=file=>{
   if(file==null)return;
   try{if(File.Exists(file))Process.Start("explorer.exe","/select,\""+file+"\"");else load();}
   catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  reveal.Click+=(s,e)=>show(target);
  rows.ItemActivate+=(s,e)=>show(selected());
  delete.Click+=(s,e)=>{
   string file=target;
   if(file==null)return;
   try{
    try{using(new SaveLease(file,true)){}}
    catch(IOException){MessageBox.Show(dlg,UI.T("请先关闭使用此存档的游戏。","Close the game using this save first."),dlg.Text);return;}
    var info=new FileInfo(file);long ticks=info.LastWriteTimeUtc.Ticks,size=info.Length;
    if(MessageBox.Show(dlg,UI.T("将此存档移到回收站？","Move this save to the Recycle Bin?")+"\n\n"+label(file)+"\n"+file,
     dlg.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK)
     RecycleBattery(file,ticks,size,dlg.Handle);
   }catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   load();
  };
  query.TextChanged+=(s,e)=>render();filter.SelectedIndexChanged+=(s,e)=>render();
  refresh.Click+=(s,e)=>load();dlg.Shown+=(s,e)=>load();
  return dlg;
 }
 }
