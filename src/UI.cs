using System;
using System.IO;
using System.Windows.Forms;
internal static class UI {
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
 internal static readonly bool English=File.Exists(file)&&File.ReadAllText(file).Trim()=="en";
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
   var row=grid.SelectedItems.Count>0?grid.SelectedItems[0]:null;
   grid.ListViewItemSorter=order;
   if(row!=null)row.EnsureVisible();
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
