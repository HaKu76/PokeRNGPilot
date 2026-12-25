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
 static void ImportBattery(string source,string save){
  if(!String.Equals(Path.GetExtension(source),".sav",StringComparison.OrdinalIgnoreCase)||new FileInfo(source).Length==0)
   throw new IOException(UI.T("请选择非空的 .sav 文件。","Select a non-empty .sav file."));
  using(new SaveLease(save,true)){
   if(File.Exists(save))throw new IOException(UI.T("已有同名存档，请先在存档管理中删除旧档。","Delete the existing save in the manager first."));
   CopyNew(source,save);
  }
 }
 static string ChooseImport(Form owner,string root,string[] known,Func<string,string> label,string preset,string home){
  using(var picker=new OpenFileDialog{Title=UI.T("导入游戏内存档","Import in-game save"),Filter=preset=="NGC"?CubeFilter:home!=null&&preset!="GBA"&&preset!="NDS"?"GBA / NDS / NGC|*.sav;*.gci;*.gcs;*.raw;*.gcp":"*.sav|*.sav",CheckFileExists=true}){
   if(picker.ShowDialog(owner)!=DialogResult.OK)return null;
   string source=picker.FileName;
   if(preset=="NGC"||!Path.GetExtension(source).Equals(".sav",StringComparison.OrdinalIgnoreCase)||CubeSav(source))
    return ImportCard(owner,home,source);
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
  using(var dlg=SaveLibraryWithCards(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"saves"),known.Keys.ToArray(),label,Font,Icon,Path.GetDirectoryName(index)))
   dlg.ShowDialog(this);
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
 static string ImportCard(Form owner,string home,string source){
  RequireCardClosed();
  byte[] bytes=SelectCubeSave(owner,source);
  if(bytes==null)return null;
  string code=System.Text.Encoding.ASCII.GetString(bytes,0,4);
  if(bytes.Length!=(code.StartsWith("GC6")?0x60040:0x56040))
   throw new InvalidDataException(UI.T("无效的 NGC 存档","Invalid NGC save"));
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
  if(owner!=null&&MessageBox.Show(owner,GameName(code.Substring(0,3))+"  "+code+"  ·  Card A\n\n"+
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
 static Form SaveLibraryWithCards(string root,string[] known,Func<string,string> label,Font font,Icon icon,string home){
  var dlg=new Form{Text=UI.T("存档管理","Manage saves"),Font=font,Icon=icon,BackColor=Color.White,
   StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(760,460)};
  dlg.MinimumSize=dlg.Size;
  var filter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  filter.Items.AddRange(new[]{UI.T("全部平台","All systems"),"GBA","NDS","NGC"});filter.SelectedIndex=0;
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
  var card=new Button{Name="CardAction",Text=UI.T("备份","Back up"),Enabled=false,Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  card.SetBounds(268,405,172,38);
  var close=new Button{Text=UI.T("关闭","Close"),DialogResult=DialogResult.Cancel,Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  close.SetBounds(632,405,110,38);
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
  dlg.CancelButton=close;
  var entries=new System.Collections.Generic.List<ListViewItem>();
  Func<string> selected=()=>rows.SelectedItems.Count==0?null:(string)rows.SelectedItems[0].Tag;
  var cards=new System.Collections.Generic.Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  Func<string,bool> isCard=f=>f!=null&&cards.ContainsKey(f);
  Action updateCard=()=>{
   import.Text=filter.Text=="NGC"?UI.T("导入为 GCI…","Import as GCI…"):UI.T("导入存档…","Import save…");
   string f=selected();
   card.Enabled=isCard(f);
   card.Text=isCard(f)&&cards[f]!=f?UI.T("恢复备份…","Restore backup…"):UI.T("备份记忆卡存档","Back up GCI");
   import.Enabled=true;
  };
  rows.SelectedIndexChanged+=(s,e)=>updateCard();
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
     entries.Add(new ListViewItem(new[]{"NGC",title,backup?Path.GetFileName(f):UI.T("当前存档  ·  Card A","Current  ·  Card A"),File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm")}){Tag=f,ToolTipText=f,ForeColor=backup?SystemColors.WindowText:Color.FromArgb(24,101,145)});
    };
    foreach(string f in files)add(f,false);
    if(Directory.Exists(folder))foreach(string f in Directory.GetFiles(folder,"*.gci").OrderByDescending(File.GetLastWriteTimeUtc))add(f,true);
   }
  };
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

   updateCard();
   summary.Text=home!=null?rows.Items.Count+UI.T(" 项"," items"):rows.Items.Count==0?UI.T("未找到游戏内存档","No in-game saves found"):rows.Items.Count+UI.T(" 项   ·   仅游戏内存档"," items   ·   In-game saves only");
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
    loadCards();
    render();
   }catch(Exception ex){render();MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  card.Click+=(s,e)=>{
   string file=selected();
   if(!isCard(file))return;
   string current=cards[file];
   try{
    if(file!=current){
     if(CardCode(file)!=Path.GetFileName(Path.GetDirectoryName(file)))throw new InvalidDataException();
     string restored=ImportCard(dlg,home,file);
     if(restored!=null){query.Clear();load();foreach(ListViewItem item in rows.Items)if((string)item.Tag==restored)item.Selected=true;}
     return;
    }
    string code=CardCode(current);
    if(code==null)throw new InvalidDataException();
    string dest=ChangeCard(Path.Combine(home,"Backups",code),current,null);
    query.Clear();load();
    foreach(ListViewItem item in rows.Items)if((string)item.Tag==dest){item.Selected=true;item.EnsureVisible();break;}
   }catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  };
  import.Click+=(s,e)=>{
   string dest;
   try{dest=ChooseImport(dlg,root,known,label,filter.Text,home);}
   catch(Exception error){MessageBox.Show(dlg,error.Message,dlg.Text);return;}
   if(dest==null)return;
   query.Clear();load();
   foreach(ListViewItem row in rows.Items)if(String.Equals((string)row.Tag,dest,StringComparison.OrdinalIgnoreCase)){
    row.Selected=true;row.EnsureVisible();break;
   }
  };
  var menu=new ContextMenuStrip();
  var reveal=menu.Items.Add(UI.T("打开存档所在位置","Show in folder"));
  var delete=menu.Items.Add(UI.T("删除存档文件","Delete save file"));
  ToolStripItem export=null;
  if(home!=null)export=menu.Items.Add(UI.T("导出存档…","Export save…"));
  rows.ContextMenuStrip=menu;
  dlg.Disposed+=(s,e)=>menu.Dispose();
  rows.MouseDown+=(s,e)=>{
   if(e.Button!=MouseButtons.Right)return;
   var row=rows.GetItemAt(e.X,e.Y);
   rows.SelectedItems.Clear();
   if(row!=null){row.Selected=true;row.Focused=true;}
  };
  string target=null;
  menu.Opening+=(s,e)=>{target=selected();e.Cancel=target==null;if(export!=null)export.Visible=isCard(target);};
  Action<string> show=file=>{
   if(file==null)return;
   try{if(File.Exists(file))Process.Start("explorer.exe","/select,\""+file+"\"");else load();}
   catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  if(export!=null)export.Click+=(s,e)=>{
   try{ExportCube(dlg,target);}catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text);}
  };
  reveal.Click+=(s,e)=>show(target);
  rows.ItemActivate+=(s,e)=>show(selected());
  delete.Click+=(s,e)=>{
   string file=target;
   if(file==null)return;
   try{
    bool gci=isCard(file);
    if(gci&&cards[file]==file)RequireCardClosed();
    if(!gci)try{using(new SaveLease(file,true)){}}
    catch(IOException){MessageBox.Show(dlg,UI.T("请先关闭使用此存档的游戏。","Close the game using this save first."),dlg.Text);return;}
    var info=new FileInfo(file);long ticks=info.LastWriteTimeUtc.Ticks,size=info.Length;
    if(MessageBox.Show(dlg,UI.T("将此存档移到回收站？","Move this save to the Recycle Bin?")+"\n\n"+label(file)+"\n"+file,
     dlg.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.OK){
     if(gci){
      if(cards[file]==file)RequireCardClosed();
      RecycleFile(file,ticks,size,dlg.Handle,false);
     }else RecycleBattery(file,ticks,size,dlg.Handle);
    }
   }catch(Exception ex){MessageBox.Show(dlg,ex.Message,dlg.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   load();
  };
  query.TextChanged+=(s,e)=>render();filter.SelectedIndexChanged+=(s,e)=>render();
  refresh.Click+=(s,e)=>load();dlg.Shown+=(s,e)=>load();
  return dlg;
 }
 }
