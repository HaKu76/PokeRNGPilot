using System;
using System.Windows.Forms;

class ResultOrderTest : ListView {
 [STAThread] static int Main(){
  using(var grid=new ResultOrderTest{View=View.Details,Width=450,Height=200}){
   foreach(var title in new[]{"Seed","PID","HP","Atk","Def","SpA","SpD","Spe"})grid.Columns.Add(title);
   ResultOrder.Enable(grid,2,1,0);
   var handle=grid.Handle;
   for(int i=0;i<128;i++)
    grid.Items.Add(new ListViewItem(new[]{(255-i).ToString("X8"),i.ToString("X8"),"0","0","0","0",(i%32).ToString(),"0"}){Tag=i});
   grid.Items[0].Selected=true;
   foreach(int col in new[]{6,6,0,0,1,1,6}){
    grid.OnColumnClick(new ColumnClickEventArgs(col));
    bool asc=grid.Columns[col].Text.EndsWith("▲");
    for(int i=1;i<grid.Items.Count;i++){
     int a=Convert.ToInt32(grid.Items[i-1].SubItems[col].Text,col==6?10:16);
     int b=Convert.ToInt32(grid.Items[i].SubItems[col].Text,col==6?10:16);
     if(asc?a>b:a<b){Console.WriteLine("Wrong order "+grid.Columns[col].Text);return 1;}
    }
    if(grid.SelectedItems.Count!=1||(int)grid.SelectedItems[0].Tag!=0)return 2;
    if(grid.TopItem.Index!=0){Console.WriteLine("Wrong top "+grid.TopItem.Index);return 3;}
   }
   ResultOrder.Reset(grid);
   if(grid.Columns[6].Text!="SpD"||grid.ListViewItemSorter!=null)return 4;
   Console.WriteLine("Sort, viewport, selection and reset passed");
   return 0;
  }
 }
}
