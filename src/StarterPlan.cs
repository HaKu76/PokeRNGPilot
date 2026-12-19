using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class Pilot {
 internal sealed class StarterPlan {
  internal uint Pid,Seed,Tid,Sid,Advance,Distance;
  internal int Starter,Kind;
  internal string IV;
  internal uint Trainer{get{return Tid|(Sid<<16);}}
 }
 internal bool CanPlan{get{return !busy&&!starterActive;}}
 StarterPlan plan;
 Action<StarterPlan> selectStarter;
 // Emerald seeds the generator with the TID after confirming a new name.
 // Leave room for the opening sequence, then continue to the bag without resetting.
 internal static List<StarterPlan> StarterPlans(int relaxed){
  int[] lo={31,31,31,31,31,31},hi=(int[])lo.Clone();
  if(relaxed==1||relaxed==3)lo[relaxed]=0;
  var plans=new List<StarterPlan>();
  foreach(uint seed in StaticSeeds(lo,hi,false,relaxed==0?6:5)){
   string iv;
   uint pid=MethodOne(seed,out iv);
   uint v=seed;
   int found=0;
   for(uint distance=1;distance<=1000000&&found<2;distance++){
    v=PrevSeed(v);
    if(v>65535||distance<64001)continue;
    uint x=v;
    uint limit=Math.Min(100000u,distance-60000);
    for(uint i=0;i<limit;i++){
     x=NextSeed(x);
     if(i<4000)continue;
     int kind=ShinyType(pid,v|(x&0xffff0000));
     if(kind==0)continue;
     plans.Add(new StarterPlan{Tid=v,Sid=x>>16,Advance=i,Distance=distance,Seed=seed,Pid=pid,Kind=kind,IV=iv});
     found++;
     break;
    }
   }
  }
  plans.Sort((x,y)=>x.Distance.CompareTo(y.Distance));
  return plans;
 }
 internal StarterPlan ChooseStarter(IWin32Window owner){
  using(var f=new Form{Font=Font,Text=UI.T("新档异色御三家","Shiny starter"),StartPosition=FormStartPosition.CenterParent,
    Icon=Icon,BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(704,452)}){
   var mon=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
   var spread=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
   var results=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.FixedSingle};
   var statusLabel=new Label{ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft};
   f.Controls.AddRange(new Control[]{mon,spread,results,statusLabel});
   mon.SetBounds(20,47,224,32);spread.SetBounds(256,47,224,32);
   for(int i=3;i<6;i++)mon.Items.Add(encounters[i]);
   spread.Items.AddRange(new[]{UI.T("6V","6 IVs"),UI.T("5V  攻击不限","5 IVs, any Atk"),UI.T("5V  特攻不限","5 IVs, any SpA")});
   mon.SelectedIndex=spread.SelectedIndex=0;
   foreach(var c in new[]{mon,spread}){
    var caption=new Label{Text=c==mon?UI.T("御三家","Starter"):UI.T("个体值","IVs")};
    caption.SetBounds(c.Left,18,c.Width,24);f.Controls.Add(caption);
   }
   results.SetBounds(20,96,664,268);
   string[] titles={UI.T("性格","Nature"),UI.T("闪光","Shiny"),UI.T("个体值","IVs"),"PID","TID","SID",UI.T("目标帧","Advances")};
   int[] widths={80,75,146,90,65,65,105};
   for(int i=0;i<titles.Length;i++)results.Columns.Add(titles[i],widths[i]);
   statusLabel.SetBounds(20,380,450,52);
   var apply=ActionBtn(f,UI.T("使用此方案","Use plan"),()=>{if(results.SelectedItems.Count==1)f.DialogResult=DialogResult.OK;});
   apply.SetBounds(500,383,184,44);Primary(apply);apply.Enabled=false;
   results.SelectedIndexChanged+=(o,e)=>apply.Enabled=results.SelectedItems.Count==1;
   results.DoubleClick+=(o,e)=>apply.PerformClick();
   var find=ActionBtn(f,UI.T("搜索","Search"),()=>{});
   find.SetBounds(500,42,184,36);
   spread.SelectedIndexChanged+=(o,e)=>{results.Items.Clear();apply.Enabled=false;statusLabel.Text="";};
   find.Click+=async(o,e)=>{
    int relaxed=new[]{0,1,3}[spread.SelectedIndex];
    find.Enabled=spread.Enabled=apply.Enabled=false;results.Items.Clear();
    statusLabel.Text=UI.T("正在搜索表里 ID…","Searching for trainer IDs…");
    var plans=await Task.Run(()=>StarterPlans(relaxed));
    if(f.IsDisposed||!f.Visible)return;
    find.Enabled=spread.Enabled=true;
    results.BeginUpdate();
    foreach(var item in plans){
     results.Items.Add(new ListViewItem(new[]{natures[item.Pid%25],item.Kind==2?UI.T("方块闪","Square"):UI.T("星星闪","Star"),
       item.IV,item.Pid.ToString("X8"),item.Tid.ToString("D5"),item.Sid.ToString("D5"),item.Distance.ToString("N0")}){Tag=item});
    }
    results.EndUpdate();
    if(results.Items.Count>0)results.Items[0].Selected=true;
    statusLabel.Text=UI.T("生成表里 ID 后，直接前往 101 号道路。中途不要重启游戏。","After generating IDs, go to Route 101 without resetting.");
   };
   f.Shown+=(o,e)=>find.PerformClick();
   if(f.ShowDialog(owner)!=DialogResult.OK)return null;
   var chosen=(StarterPlan)results.SelectedItems[0].Tag;
   chosen.Starter=mon.SelectedIndex;
   return chosen;
  }
 }
 internal void ApplyStarterPlan(StarterPlan item){
  if(!NativeRunning||romCode!="BPEJ"||busy||starterActive)return;
  uint[] test=new uint[3];
  if(idRows(item.Tid,item.Advance,1,(int)item.Sid,-1,test)!=1||test[0]!=item.Advance){
   MessageBox.Show(Home,UI.T("里 ID 校验失败。","Could not verify the SID."));return;
  }
  OpenPair();
  any.Checked=false;t.Value=item.Tid;s.Value=item.Sid;
  plan=item;
  calculator.PlanIds(item);
  SelectPage(false);
  progress.Text=UI.T("新档异色御三家","Shiny starter");
  status.Text=UI.T("选择新游戏，输入名字。","Start a new game and enter your name.");
 }
 void ContinueStarterPlan(){
  var item=plan;
  if(item==null||item.Trainer!=data[1]||item.Tid!=t.Value||item.Sid!=s.Value)return;
  plan=null;
  OpenStarter();
  selectStarter(item);
 }
}
