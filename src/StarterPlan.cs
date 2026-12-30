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
 // A fixed TID is also the initial seed. Index reachable SIDs once, then
 // scan the starter frames directly so filters run before the display cap.
 static List<StarterPlan> PlansForTid(uint tid,int sid,int[] lo,int[] hi,int natureMask,int shiny,Cancel stop,int required){
  var result=new List<StarterPlan>();
  var firstSid=new uint[65536];
  uint state=AdvanceSeed(tid,4000);
  for(uint i=4000;i<100000;i++){
   state=NextSeed(state);
   uint value=state>>16;
   if(firstSid[value]==0)firstSid[value]=i;
  }
  if(sid>=0&&firstSid[sid]==0)return result;
  var iv=new int[6];
  uint seed=AdvanceSeed(tid,64001);
  for(uint d=64001;d<=1000000;d++,seed=NextSeed(seed)){
   if((d&4095)==0)stop.ThrowIfCancellationRequested();
   uint a=NextSeed(seed),b=NextSeed(a),pid=(a>>16)|(b&0xffff0000);
   if(natureMask!=0&&(natureMask&(1<<(int)(pid%25)))==0)continue;
   ReadIVs(b,false,iv);
   if(!MatchIVs(iv,lo,hi)||!EnoughPerfect(iv,required))continue;
   for(uint xor=0;xor<8;xor++){
    uint value=tid^(pid&65535)^(pid>>16)^xor;
    if(sid>=0&&sid!=value)continue;
    uint advance=firstSid[value];
    int kind=xor==0?2:1;
    if(advance==0||advance>=d-60000||shiny!=0&&kind!=shiny)continue;
    result.Add(new StarterPlan{Tid=tid,Sid=value,Advance=advance,Distance=d,Seed=seed,Pid=pid,Kind=kind,IV=String.Join("/",iv)});
    if(result.Count==1000)return result;
   }
  }
  return result;
 }
 internal static List<StarterPlan> SearchStarterPlans(int[] lo,int[] hi,int natureMask,int shiny,Cancel stop,int tid=-1,int sid=-1,int required=0){
  if(tid>=0)return PlansForTid((uint)tid,sid,lo,hi,natureMask,shiny,stop,required);
  var plans=new List<StarterPlan>();
  foreach(uint seed in StaticSeeds(lo,hi,false,required)){
   stop.ThrowIfCancellationRequested();
   uint first=NextSeed(seed),second=NextSeed(first);
   uint pid=(first>>16)|(second&0xffff0000);
   if(natureMask!=0&&(natureMask&(1<<(int)(pid%25)))==0)continue;
   int[] values=new int[6];ReadIVs(second,false,values);
   string iv=String.Join("/",values);
   if(sid>=0){
    // With SID fixed, each shiny XOR implies exactly one possible TID.
    for(uint xor=0;xor<8;xor++){
     int kind=xor==0?2:1;
     if(shiny!=0&&kind!=shiny)continue;
     uint candidate=(uint)sid^(pid&65535)^(pid>>16)^xor;
     uint d=idDistance(candidate,seed);
     if(d<64001||d>1000000)continue;
     uint x=AdvanceSeed(candidate,4000);
     for(uint i=4000;i<Math.Min(100000u,d-60000);i++){
      x=NextSeed(x);
      if((x>>16)!=sid)continue;
      plans.Add(new StarterPlan{Tid=candidate,Sid=(uint)sid,Advance=i,Distance=d,Seed=seed,Pid=pid,Kind=kind,IV=iv});
      break;
     }
     if(plans.Count>=1000)break;
    }
    if(plans.Count>=1000)break;
    continue;
   }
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
   var level=new TextBox{ReadOnly=true,TabStop=false,Text="5",TextAlign=HorizontalAlignment.Center,BackColor=Color.WhiteSmoke};
   Control[] fields={mon,level,spread,nature,shiny};
   string[] labels={UI.T("御三家","Starter"),UI.T("等级","Level"),IVPresetTitle,UI.T("性格","Nature"),UI.T("异色","Shiny")};
   CalcSection(f,0).SetBounds(20,8,185,22);
   CalcSection(f,1).SetBounds(218,8,468,22);
   int[] edges={20,155,218,402,551,698};
   for(int i=0;i<fields.Length;i++){
    var caption=new Label{Text=labels[i]};
    caption.SetBounds(edges[i],34,edges[i+1]-edges[i]-12,24);f.Controls.Add(caption);
    fields[i].SetBounds(edges[i],59,caption.Width,28);f.Controls.Add(fields[i]);
   }
   for(int i=3;i<6;i++)mon.Items.Add(encounters[i]);
   shiny.Items.AddRange(new[]{UI.T("星星/方块","Any shiny"),UI.T("星星","Star"),UI.T("方块","Square")});
   mon.SelectedIndex=shiny.SelectedIndex=0;
   var useTid=new CheckBox{Text=UI.T("TID","TID")};
   var useSid=new CheckBox{Text=UI.T("SID","SID")};
   var tidInput=new NumericUpDown{Maximum=65535,Enabled=false,AccessibleName="TID"};
   var sidInput=new NumericUpDown{Maximum=65535,Enabled=false,AccessibleName="SID"};
   useTid.SetBounds(20,207,75,30);tidInput.SetBounds(98,207,128,30);
   useSid.SetBounds(247,207,75,30);sidInput.SetBounds(325,207,128,30);
   f.Controls.AddRange(new Control[]{useTid,tidInput,useSid,sidInput});
   var useCurrent=ActionBtn(f,UI.T("读取游戏 ID","Read game IDs"),()=>{
    if(!loaded||romCode!="BPEJ"||!HasTid)return;
    tidInput.Value=actualTid;useTid.Checked=true;
    sidInput.Value=data[1]>>16;useSid.Checked=HasTrainerIds;
   });
   useCurrent.SetBounds(531,204,155,34);
   useCurrent.Enabled=loaded&&romCode=="BPEJ"&&HasTid;
   results.SetBounds(20,249,666,239);results.Font=new Font(f.Font.FontFamily,9);
   string[] titles={UI.T("性格","Nature"),UI.T("异色","Shiny"),IVNames[0],IVNames[1],IVNames[2],IVNames[3],IVNames[4],IVNames[5],"PID","TID","SID",UI.T("帧数","Advances")};
   int[] widths={66,61,36,41,41,41,41,41,83,58,58,76};
   for(int i=0;i<titles.Length;i++)results.Columns.Add(titles[i],widths[i]);
   ResultOrder.Enable(results,2,8,-1);
   ResultExport.Attach(results);
   statusLabel.SetBounds(20,500,458,54);
   var apply=ActionBtn(f,UI.T("使用此方案","Use plan"),()=>{if(results.SelectedItems.Count==1)f.DialogResult=DialogResult.OK;});
   apply.SetBounds(502,506,184,42);Primary(apply);apply.Enabled=false;
   results.SelectedIndexChanged+=(o,e)=>apply.Enabled=results.SelectedItems.Count==1;
   results.DoubleClick+=(o,e)=>apply.PerformClick();
   System.Threading.CancellationTokenSource pending=null;

   EventHandler refresh=(o,e)=>{

    if(pending!=null)pending.Cancel();
    debounce.Stop();ResultOrder.Reset(results);results.Items.Clear();apply.Enabled=false;
    statusLabel.Text=UI.T("正在搜索 TID/SID…","Searching for trainer IDs…");debounce.Start();
   };
   var showStats=new CheckBox();
   showStats.CheckedChanged+=(o,e)=>ShowListStats(results,2,showStats.Checked);
   var bounds=IVFields(f,20,97,refresh,showStats);
   SetupIVPresets(spread,bounds);
   spread.SelectedIndexChanged+=refresh;
   shiny.SelectedIndexChanged+=refresh;nature.Changed+=refresh;
   useTid.CheckedChanged+=(o,e)=>{tidInput.Enabled=useTid.Checked;refresh(o,e);};
   useSid.CheckedChanged+=(o,e)=>{sidInput.Enabled=useSid.Checked;refresh(o,e);};
   tidInput.ValueChanged+=refresh;sidInput.ValueChanged+=refresh;
   f.FormClosing+=(o,e)=>{debounce.Stop();if(pending!=null)pending.Cancel();};
   debounce.Tick+=async(o,e)=>{
    debounce.Stop();
    int[] low=new int[6],high=new int[6];
    for(int i=0;i<6;i++){
     low[i]=(int)bounds[0,i].Value;high[i]=(int)bounds[1,i].Value;
     if(low[i]>high[i]){statusLabel.Text=UI.T("最低个体值不能超过最高值","Minimum exceeds maximum");return;}
    }
    int mask=nature.Mask,kind=shiny.SelectedIndex,required=IVRequirement(spread);
    int tid=useTid.Checked?(int)tidInput.Value:-1,sid=useSid.Checked?(int)sidInput.Value:-1;
    using(var task=pending=new System.Threading.CancellationTokenSource()){
     try{
      var plans=await Task.Run(()=>SearchStarterPlans(low,high,mask,kind,task.Token,tid,sid,required));
      if(task.IsCancellationRequested||f.IsDisposed||!f.Visible)return;
      results.BeginUpdate();
      foreach(var item in plans){
       var iv=item.IV.Split('/');
       var hit=results.Items.Add(new ListViewItem(new[]{natures[item.Pid%25],item.Kind==2?UI.T("方块","Square"):UI.T("星星","Star"),
        iv[0],iv[1],iv[2],iv[3],iv[4],iv[5],item.Pid.ToString("X8"),item.Tid.ToString("D5"),item.Sid.ToString("D5"),item.Distance.ToString("N0")}){Tag=item});
       BindStats(hit,2,(uint)(252+3*mon.SelectedIndex),5,item.Pid,showStats.Checked);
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
   f.Shown+=(o,e)=>spread.SelectedIndex=6;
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
   MessageBox.Show(Home,UI.T("SID 校验失败。","Could not verify the SID."));return;
  }
  OpenPair();
  any.Checked=false;t.Value=item.Tid;s.Value=item.Sid;
  plan=item;
  calculator.PlanIds(item);
  if(loaded&&HasTrainerIds&&item.Trainer==data[1]){
   ContinueStarterPlan();return;
  }
  SelectPage(loaded&&HasTid&&!HasTrainerIds&&actualTid==item.Tid);
  progress.Text=UI.T("新档异色御三家","Shiny starter");
  status.Text=idSteps.Index==1?UI.T("请停在博士的最后一句","Wait at the final prompt"):UI.T("选择新游戏，输入名字。","Start a new game and enter your name.");
 }
 void ContinueStarterPlan(){
  var item=plan;
  if(item==null||item.Trainer!=data[1]||item.Tid!=t.Value||item.Sid!=s.Value)return;
  plan=null;
  OpenStarter();
  selectStarter(item);
 }
}
