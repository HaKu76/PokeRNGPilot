using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using Cancel=System.Threading.CancellationToken;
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
  return SearchStarterPlans(lo,hi,0,0,Cancel.None);
 }
 internal static List<StarterPlan> SearchStarterPlans(int[] lo,int[] hi,int natureMask,int shiny,Cancel stop){
  var plans=new List<StarterPlan>();
  foreach(uint seed in StaticSeeds(lo,hi,false,0)){
   stop.ThrowIfCancellationRequested();
   uint first=NextSeed(seed),second=NextSeed(first);
   uint pid=(first>>16)|(second&0xffff0000);
   if(natureMask!=0&&(natureMask&(1<<(int)(pid%25)))==0)continue;
   int[] values=new int[6];ReadIVs(second,false,values);
   string iv=String.Join("/",values);
   uint v=seed;
   int found=0;
   for(uint distance=1;distance<=1000000&&found<2;distance++){
    if((distance&8191)==0)stop.ThrowIfCancellationRequested();
    v=PrevSeed(v);
    if(v>65535||distance<64001)continue;
    uint x=v,limit=Math.Min(100000u,distance-60000);
    for(uint i=0;i<limit;i++){
     x=NextSeed(x);
     if(i<4000)continue;
     int kind=ShinyType(pid,v|(x&0xffff0000));
     if(kind==0||(shiny!=0&&kind!=shiny))continue;
     plans.Add(new StarterPlan{Tid=v,Sid=x>>16,Advance=i,Distance=distance,Seed=seed,Pid=pid,Kind=kind,IV=iv});
     found++;
     break;
    }
   }
   if(plans.Count>=1000)break;
  }
  plans.Sort((x,y)=>x.Distance.CompareTo(y.Distance));
  return plans;
 }
 internal StarterPlan ChooseStarter(IWin32Window owner){
  using(var f=new Form{Font=new Font("Microsoft YaHei UI",10),Text=UI.T("新档异色御三家","Shiny starter"),StartPosition=FormStartPosition.CenterParent,
    Icon=Icon,BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(706,568)})
  using(var debounce=new Timer{Interval=180}){
   var mon=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
   var spread=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
   var nature=new MultiFilter(UI.T("性格","Nature"),natures);
   var shiny=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
   var results=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.FixedSingle};
   var statusLabel=new Label{ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft};
   f.Controls.AddRange(new Control[]{results,statusLabel});
   Control[] fields={mon,spread,nature,shiny};
   string[] labels={UI.T("御三家","Starter"),UI.T("个体值预设","IV preset"),UI.T("性格","Nature"),UI.T("闪光","Shiny")};
   int[] edges={20,193,402,551,698};
   for(int i=0;i<fields.Length;i++){
    var caption=new Label{Text=labels[i]};
    caption.SetBounds(edges[i],15,edges[i+1]-edges[i]-12,24);f.Controls.Add(caption);
    fields[i].SetBounds(edges[i],41,caption.Width,28);f.Controls.Add(fields[i]);
   }
   for(int i=3;i<6;i++)mon.Items.Add(encounters[i]);
   spread.Items.AddRange(new[]{"6V","6U",UI.T("全部 30–31","All 30–31"),UI.T("5V  攻击不限","5V, any Atk"),UI.T("5V  特攻不限","5V, any SpA"),UI.T("不限","Any"),UI.T("自定义","Custom")});
   shiny.Items.AddRange(new[]{UI.T("全部异色","Any shiny"),UI.T("星星闪","Star"),UI.T("方块闪","Square")});
   mon.SelectedIndex=shiny.SelectedIndex=0;
   results.SetBounds(20,199,666,289);results.Font=new Font(f.Font.FontFamily,9);
   string[] titles={UI.T("性格","Nature"),UI.T("闪光","Shiny"),IVNames[0],IVNames[1],IVNames[2],IVNames[3],IVNames[4],IVNames[5],"PID","TID","SID",UI.T("目标帧","Advances")};
   int[] widths={66,61,36,41,41,41,41,41,83,58,58,76};
   for(int i=0;i<titles.Length;i++)results.Columns.Add(titles[i],widths[i]);
   ResultOrder.Enable(results,2,8,-1);
   statusLabel.SetBounds(20,500,458,54);
   var apply=ActionBtn(f,UI.T("使用此方案","Use plan"),()=>{if(results.SelectedItems.Count==1)f.DialogResult=DialogResult.OK;});
   apply.SetBounds(502,506,184,42);Primary(apply);apply.Enabled=false;
   results.SelectedIndexChanged+=(o,e)=>apply.Enabled=results.SelectedItems.Count==1;
   results.DoubleClick+=(o,e)=>apply.PerformClick();
   System.Threading.CancellationTokenSource pending=null;
   bool filling=false;
   EventHandler refresh=(o,e)=>{
    if(filling)return;
    if(pending!=null)pending.Cancel();
    debounce.Stop();ResultOrder.Reset(results);results.Items.Clear();apply.Enabled=false;
    statusLabel.Text=UI.T("正在搜索表里 ID…","Searching for trainer IDs…");debounce.Start();
   };
   var bounds=IVFields(f,20,85,(o,e)=>{
    if(filling)return;
    spread.SelectedIndex=6;refresh(null,null);
   });
   spread.SelectedIndexChanged+=(o,e)=>{
    int j=spread.SelectedIndex;
    if(j==6)return;
    filling=true;
    for(int i=0;i<6;i++){
     bool anyStat=j==5||j==3&&i==1||j==4&&i==3;
     bounds[0,i].Value=anyStat?0:j==1||j==2?30:31;
     bounds[1,i].Value=j==1?30:31;
    }
    filling=false;refresh(null,null);
   };
   shiny.SelectedIndexChanged+=refresh;nature.Changed+=refresh;
   f.FormClosing+=(o,e)=>{debounce.Stop();if(pending!=null)pending.Cancel();};
   debounce.Tick+=async(o,e)=>{
    debounce.Stop();
    int[] low=new int[6],high=new int[6];
    for(int i=0;i<6;i++){
     low[i]=(int)bounds[0,i].Value;high[i]=(int)bounds[1,i].Value;
     if(low[i]>high[i]){statusLabel.Text=UI.T("最低个体值不能超过最高值","Minimum exceeds maximum");return;}
    }
    int mask=nature.Mask,kind=shiny.SelectedIndex;
    using(var task=pending=new System.Threading.CancellationTokenSource()){
     try{
      var plans=await Task.Run(()=>SearchStarterPlans(low,high,mask,kind,task.Token));
      if(task.IsCancellationRequested||f.IsDisposed||!f.Visible)return;
      results.BeginUpdate();
      foreach(var item in plans){
       var iv=item.IV.Split('/');
       results.Items.Add(new ListViewItem(new[]{natures[item.Pid%25],item.Kind==2?UI.T("方块闪","Square"):UI.T("星星闪","Star"),
        iv[0],iv[1],iv[2],iv[3],iv[4],iv[5],item.Pid.ToString("X8"),item.Tid.ToString("D5"),item.Sid.ToString("D5"),item.Distance.ToString("N0")}){Tag=item});
      }
      results.EndUpdate();
      if(results.Items.Count>0)results.Items[0].Selected=true;
      statusLabel.Text=plans.Count==0?UI.T("100 万帧内没有匹配方案","No matches within 1,000,000 advances"):
       plans.Count>=1000?UI.T("显示前 1,000 个方案","First 1,000 plans"):
       plans.Count+UI.T(" 个方案"," plans");
     }catch(OperationCanceledException){}
     finally{if(pending==task)pending=null;}
    }
   };
   f.Shown+=(o,e)=>spread.SelectedIndex=0;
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
