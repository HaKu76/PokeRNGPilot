using System;
using System.IO;
using System.Windows.Forms;
internal static class UI {
 internal static void FitList(ComboBox box){
  box.DropDown-=FitListOnOpen;
  box.DropDown+=FitListOnOpen;
 }
 static void FitListOnOpen(object sender,EventArgs args){
  var box=(ComboBox)sender;
  int width=box.Width,limit=Screen.FromControl(box).WorkingArea.Width;
  int padding=8+(box.Items.Count>box.MaxDropDownItems?SystemInformation.VerticalScrollBarWidth:0);
  foreach(object item in box.Items){
   int measured=TextRenderer.MeasureText(box.GetItemText(item),box.Font).Width;
   width=Math.Max(width,measured+padding);
  }
  box.DropDownWidth=Math.Min(limit,width);
 }
 internal static string SeedTimeName {get{return T("Seed查询时间","Seed to Time");}}
 internal static readonly System.Drawing.Color Primary=System.Drawing.Color.FromArgb(33,37,44);
 internal static int CaptionWidth(Control field){
  int text=TextRenderer.MeasureText(field.Text,field.Font,System.Drawing.Size.Empty,
   TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width;
  return Math.Max(text,field.GetPreferredSize(System.Drawing.Size.Empty).Width)+8;
 }
 internal static void PrimaryButton(Button b){
  b.FlatStyle=FlatStyle.Flat;
  b.EnabledChanged-=PaintPrimary;
  b.EnabledChanged+=PaintPrimary;
  PaintPrimary(b,EventArgs.Empty);
 }
 static void PaintPrimary(object sender,EventArgs args){
  var b=(Button)sender;
  b.BackColor=b.Enabled?Primary:System.Drawing.Color.FromArgb(232,237,244);
  b.ForeColor=b.Enabled?System.Drawing.Color.White:System.Drawing.Color.FromArgb(79,91,108);
  b.FlatAppearance.BorderColor=b.BackColor;
 }
 internal static readonly System.Drawing.Color Highlight=System.Drawing.Color.FromArgb(73,67,177);
 static readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","language.txt");
 internal static bool SavedEnglish{get{return File.Exists(file)&&File.ReadAllText(file).Trim()=="en";}}
 internal static readonly bool English=SavedEnglish;
 internal static void SelectLanguage(bool english){
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  File.WriteAllText(file,english?"en":"zh");
 }
 internal static string T(string zh,string en){return English?en:zh;}
}

// Sort displayed rows, retaining each row's bound seed or trainer plan.
internal sealed class ResultOrder:System.Collections.IComparer {
 int column=-1,direction=1,pid,seed;
 bool hex;
 public static void Enable(ListView grid,int firstIV,int pid,int seed){
  var order=new ResultOrder{pid=pid,seed=seed};
  grid.HeaderStyle=ColumnHeaderStyle.Clickable;
  for(int i=firstIV;i>=0&&i<firstIV+6;i++)grid.Columns[i].TextAlign=HorizontalAlignment.Center;
  grid.ColumnClick+=(o,e)=>{
   if(grid.Items.Count<1)return;
   if(order.column>=0){
    var prev=grid.Columns[order.column];
    prev.Text=prev.Text.TrimEnd('▲','▼');
   }
   order.direction=order.column==e.Column?-order.direction:1;
   order.column=e.Column;
   var header=grid.Columns[e.Column];
   order.hex=e.Column==order.pid||e.Column==order.seed&&header.Text==UI.T("Seed","Seed");
   header.Text+=order.direction==1?"▲":"▼";
   header.Width=Math.Max(header.Width,TextRenderer.MeasureText(header.Text,grid.Font).Width+12);
   // WinForms ignores reassigning the same comparer after its key changes.
   if(grid.ListViewItemSorter==order)grid.Sort();
   else grid.ListViewItemSorter=order;
   grid.EnsureVisible(0);
  };
 }
 public static void Reset(ListView grid){
  var prev=grid.ListViewItemSorter as ResultOrder;
  if(prev==null||prev.column<0)return;
  var header=grid.Columns[prev.column];
  header.Text=header.Text.TrimEnd('▲','▼');
  grid.ListViewItemSorter=null;prev.column=-1;
 }
 public int Compare(object first,object second){
  var a=((ListViewItem)first).SubItems[column].Text;
  var b=((ListViewItem)second).SubItems[column].Text;
  ulong x,y;
  var style=hex?System.Globalization.NumberStyles.HexNumber:System.Globalization.NumberStyles.AllowThousands;
  if(ulong.TryParse(a,style,null,out x)&&ulong.TryParse(b,style,null,out y))return direction*x.CompareTo(y);
  return direction*String.Compare(a,b,StringComparison.CurrentCulture);
 }
}

internal static class ResultExport {
 internal static void Attach(Control view,ContextMenuStrip menu=null){
  if(menu==null)menu=view.ContextMenuStrip;
  if(menu==null){
   menu=new ContextMenuStrip();
   view.ContextMenuStrip=menu;
   view.Disposed+=(s,e)=>menu.Dispose();
  }
  var csv=menu.Items.Add(UI.T("导出结果至CSV","Output Results to CSV"),null,(s,e)=>Save(view,true));
  var txt=menu.Items.Add(UI.T("导出结果至TXT","Output Results to TXT"),null,(s,e)=>Save(view,false));
  menu.Opening+=(s,e)=>csv.Enabled=txt.Enabled=Count(view)>0;
 }
 static int Count(Control view){
  var grid=view as DataGridView;
  if(grid!=null)return grid.RowCount-(grid.NewRowIndex<0?0:1);
  var list=(ListView)view;
  return list.VirtualMode?list.VirtualListSize:list.Items.Count;
 }
 static void Save(Control view,bool csv){
  using(var dialog=new SaveFileDialog{Filter=csv?"CSV|*.csv":"TXT|*.txt",DefaultExt=csv?"csv":"txt",RestoreDirectory=true}){
   if(dialog.ShowDialog(view)!=DialogResult.OK||view.IsDisposed||Count(view)==0)return;
   string path=dialog.FileName,temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    using(var writer=new StreamWriter(temp,false,new System.Text.UTF8Encoding(true)))Write(view,writer,csv);
    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
   }catch(Exception ex){
    try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}
    MessageBox.Show(view,ex.Message,"PokeRNGPilot",MessageBoxButtons.OK,MessageBoxIcon.Warning);
   }
  }
 }
 internal static void Write(Control view,TextWriter output,bool csv){
  var grid=view as DataGridView;var list=view as ListView;
  var columns=new System.Collections.Generic.SortedDictionary<int,int>();
  if(grid!=null){
   foreach(DataGridViewColumn c in grid.Columns)if(c.Visible)columns.Add(c.DisplayIndex,c.Index);
  }else foreach(ColumnHeader c in list.Columns)if(c.Width>0)columns.Add(c.DisplayIndex,c.Index);
  int count=Count(view);
  for(int r=-1;r<count;r++){
   var item=list!=null&&r>=0?list.Items[r]:null;
   var row=grid!=null&&r>=0?grid.Rows.SharedRow(r):null;
   bool first=true;
   foreach(int c in columns.Values){
    if(!first)output.Write(csv?',':'\t');
    first=false;
    string value;
    if(grid!=null)value=r<0?grid.Columns[c].HeaderText:Convert.ToString(row.Cells[c].GetEditedFormattedValue(r,DataGridViewDataErrorContexts.Formatting));
    else value=r<0?list.Columns[c].Text:c<item.SubItems.Count?item.SubItems[c].Text:"";
    if(csv)output.Write("\""+value.Replace("\"","\"\"")+"\"");
    else output.Write(value.Replace("\r\n"," ").Replace('\r',' ').Replace('\n',' ').Replace('\t',' '));
   }
   output.WriteLine();
  }
 }
}
