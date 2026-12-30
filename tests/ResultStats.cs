using System;
using System.Drawing;
using System.Windows.Forms;
public partial class Pilot {
 [STAThread] public static void TestResultStats(){
  if(ResultStat(252,5,0,0,31)!=20||ResultStat(252,5,3,1,31)!=12||
     ResultStat(252,5,3,3,31)!=11||ResultStat(292,50,0,0,31)!=1||
     ResultStat(386,30,0,1,31,"BPRJ")!=122||ResultStat(386,30,0,2,31,"BPGJ")!=110||
     ResultStat(386,30,0,5,31,"BPEJ")!=122)throw new Exception("stats");
  using(var view=new ListView{View=View.Details}){
   for(int i=0;i<6;i++)view.Columns.Add("stat");
   var hit=view.Items.Add(new ListViewItem(new[]{"31","20","18","31","1","0"}){Tag=123});
   hit.Selected=true;
   BindStats(hit,0,252,5,3,false);
   ShowListStats(view,0,true);
   if(hit.Text!="20")throw new Exception("HP");
   ShowListStats(view,0,false);
   if(hit.Text!="31"||hit.SubItems[3].Text!="31"||!hit.Selected||(int)hit.Tag!=123)throw new Exception("roundtrip");
  }
  using(var f=new Form{Font=new Font("Microsoft YaHei UI",10)}){
   var box=new CheckBox();
   var b=IVFields(f,16,0,null,box);
   foreach(string name in new[]{"显示能力值","Show Stats"}){
    box.Text=name;
    if(box.PreferredSize.Width>box.Width||box.Right>b[0,0].Left)throw new Exception(name+" "+box.PreferredSize);
   }
  }
  Console.WriteLine("Stats OK");
 }
}
class StatsTest { [STAThread] public static void Main(){Pilot.TestResultStats();} }
