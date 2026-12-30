using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading.Tasks;

public partial class Pilot {
 sealed partial class FieldWindow {
  [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
  static extern int channelRoute(uint start,uint goal,uint limit,[Out]byte[] actions,int cap);
  [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
  static extern int chainCandidates(uint id,uint[] records,int count,[Out]uint[] output);
  [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
  static extern int bwExtras(int mode,ulong start,uint[] args,[Out]uint[] output,int cap);

  Button chainButton;
  void SetupPfTools(){
   if(Cube&&!Spot){
    var menu=table.ContextMenuStrip;
    var route=new ToolStripMenuItem(UI.T("基拉祈帧数查询","Jirachi Advancer"));
    menu.Items.Insert(menu.Items.Count-2,route);
    table.CellMouseDown+=(o,e)=>{if(IsChannel&&!Working&&e.Button==MouseButtons.Right&&e.RowIndex>=0&&e.ColumnIndex>=0)table.CurrentCell=table[e.ColumnIndex,e.RowIndex];};
    menu.Opening+=(o,e)=>{route.Visible=IsChannel;route.Enabled=!Working&&Selected>=0;};
    route.Click+=(o,e)=>{if(IsChannel&&Selected>=0&&!Working)Jirachi(data[Selected+4]);};
   }
   if(!DS||Eggs||DsStatic)return;
   if(version<3){
    chainButton=new Button();
    ButtonAt(this,chainButton,UI.T("连锁异色查询SID","Chained Shiny to SID"),351,5,175,ChainSid);

   }
   if(version>=7){
    summary.Width=191;
    ButtonAt(this,new Button(),UI.T("AR搜寻器乱数","Dream Radar"),211,summary.Top,151,()=>BwTool(true));
    ButtonAt(this,new Button(),UI.T("隐藏洞穴","Hidden Grotto"),370,summary.Top,150,()=>BwTool(false));
   }
  }

  sealed class PfDialog:Form {
   public readonly ListView result=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,GridLines=true};
   public readonly FlowLayoutPanel bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(0,0,0,8)};
   public PfDialog(Form owner,string title){
    Text=title;Font=owner.Font;Icon=owner.Icon;StartPosition=FormStartPosition.CenterParent;
    MinimizeBox=false;ShowInTaskbar=false;Padding=new Padding(14);
    MinimumSize=new Size(650,480);ClientSize=new Size(820,570);
    Controls.Add(result);Controls.Add(bar);ResultExport.Attach(result);
   }
   public T Add<T>(string title,T control,int width) where T:Control{
    var box=new Panel{Size=new Size(width,59),Margin=new Padding(3)};
    box.Controls.Add(new Label{Text=title,Dock=DockStyle.Top,Height=24,AutoEllipsis=true});
    control.AccessibleName=title;control.SetBounds(0,25,width,32);box.Controls.Add(control);bar.Controls.Add(box);return control;
   }
   public NumericUpDown Num(string title,int max,int value=0,int width=104){
    return Add(title,new NumericUpDown{Maximum=max,Value=value},width);
   }
   public ComboBox Pick(string title,int w,params string[] values){
    var c=Add(title,new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=14},w);
    c.Items.AddRange(values);if(values.Length>0)c.SelectedIndex=0;return c;
   }
   public Button ActionButton(string title){
    return Add("",new Button{Text=title,UseVisualStyleBackColor=true},110);
   }
   public void Columns(params string[] titles){
    result.Items.Clear();result.Columns.Clear();
    foreach(string t in titles)result.Columns.Add(t,Math.Max(78,TextRenderer.MeasureText(t,Font).Width+26));
   }
  }
  void Jirachi(uint targetSeed){
   using(var d=new PfDialog(this,UI.T("基拉祈帧数查询","Jirachi Advancer"))){
    var start=d.Add(UI.T("起始Seed","Starting Seed"),new TextBox{MaxLength=8},148);
    var goal=d.Add(UI.T("目标Seed","Target Seed"),new TextBox{Text=targetSeed.ToString("X8"),MaxLength=8},148);
    var limit=d.Num(UI.T("最大帧数","Max Advances"),1000000,100000,137);
    var go=d.ActionButton(UI.T("生成","Generate"));
    d.Columns("#","Pokémon Channel");d.result.Columns[1].Width=360;
    go.Click+=async(o,e)=>{
     uint a,b;
     if(!uint.TryParse(start.Text,NumberStyles.HexNumber,null,out a)||!uint.TryParse(goal.Text,NumberStyles.HexNumber,null,out b)){MessageBox.Show(d,"Pokémon Channel · Seed (Hex)");return;}
     var actions=new byte[(int)limit.Value+2];var max=(uint)limit.Value;
     d.bar.Enabled=false;d.result.Items.Clear();
     int n=await Task.Run(()=>channelRoute(a,b,max,actions,actions.Length));
     if(d.IsDisposed)return;
     d.bar.Enabled=true;
     if(n<=0){MessageBox.Show(d,n<0?UI.T("无效帧数","Invalid advance"):UI.T("无效目标","Invalid target"));return;}
     string[] text={"Reload menu","Reject Jirachi","Special Cutscene","Accept Jirachi"};
     d.result.BeginUpdate();
     for(int i=0;i<n;i++)d.result.Items.Add(new ListViewItem(new[]{(i+1).ToString(),text[actions[i]]}));
     d.result.EndUpdate();
    };
    d.ShowDialog(this);
   }
  }
  void ChainSid(){
   using(var d=new PfDialog(this,UI.T("连锁异色查询SID","Chained Shiny to SID"))){
    var tid=d.Num("TID",65535,(int)((identity??ds.Id)&65535));
    var mon=d.Pick(UI.T("宝可梦","Pokemon"),160,new List<string>(names).GetRange(0,493).ToArray());
    var ab=d.Pick(UI.T("特性","Ability"),155);
    var sex=d.Pick(UI.T("性别","Gender"),100);
    var nat=d.Pick(UI.T("性格","Nature"),138,natures);
    var iv=new NumericUpDown[6];
    for(int i=0;i<6;i++)iv[i]=d.Num(IVNames[i],31,0,90);
    var calc=d.ActionButton(UI.T("推算","Calculate"));
    var clear=d.ActionButton(UI.T("清空","Clear"));
    var info=d.Add("SID",new TextBox{ReadOnly=true},520);
    var records=new List<uint>();var ids=new uint[8192];var meta=new uint[3];
    Action refresh=()=>{
     var rec=new uint[10];rec[0]=(uint)mon.SelectedIndex+1;rec[9]=255;
     chainCandidates(0,rec,1,meta);
     ab.Items.Clear();sex.Items.Clear();
     for(int i=0;i<2;i++)if(i==0||meta[i]!=meta[0])ab.Items.Add(meta[i]>0&&meta[i]<=abilities.Length?abilities[meta[i]-1]:"—");
     sex.Items.AddRange(meta[2]==255?new[]{"—"}:meta[2]==254?new[]{"♀"}:meta[2]==0?new[]{"♂"}:new[]{"♂","♀"});
     ab.SelectedIndex=sex.SelectedIndex=0;
    };
    refresh();mon.SelectedIndexChanged+=(o,e)=>refresh();
    d.Columns(mon.AccessibleName,ab.AccessibleName,sex.AccessibleName,nat.AccessibleName,"IVs","SID");
    d.result.Columns[4].Width=196;d.result.Columns[5].Width=170;
    clear.Click+=(o,e)=>{records.Clear();d.result.Items.Clear();info.Clear();tid.Enabled=true;};
    calc.Click+=(o,e)=>{
     records.Add((uint)mon.SelectedIndex+1);
     foreach(var v in iv)records.Add((uint)v.Value);
     records.Add(meta[ab.SelectedIndex]);records.Add(sex.Text=="—"?2u:sex.Text=="♀"?1u:0u);records.Add((uint)nat.SelectedIndex);
     int n=chainCandidates((uint)tid.Value,records.ToArray(),records.Count/10,ids);
     info.Text=n==1?ids[0].ToString("D5")+" – "+(ids[0]+7).ToString("D5"):UI.T("可能的结果","Possible Results")+"  "+n;
     tid.Enabled=false;
     d.result.Items.Add(new ListViewItem(new[]{mon.Text,ab.Text,sex.Text,nat.Text,string.Join("/",Array.ConvertAll(iv,x=>x.Value.ToString())),info.Text})).EnsureVisible();
    };
    d.ShowDialog(this);
   }
  }
  void BwTool(bool radar){
   using(var d=new PfDialog(this,radar?UI.T("AR搜寻器乱数","Dream Radar"):UI.T("隐藏洞穴","Hidden Grotto"))){
    var q=new uint[46];q[0]=version;q[7]=identity??plannedTrainer??ds.Id;q[45]=(memory.Checked?1u:0)|(charm.Checked?2u:0);
    var raw=d.Add("Seed",new TextBox{Text=seed.Text,MaxLength=16},212);
    var begin=d.Num(UI.T("初始帧","Initial Advances"),int.MaxValue,0,142);
    var maximum=d.Num(UI.T("最大帧数","Max Advances"),100000,100,143);
    var options=new uint[1024];int size=bwExtras(radar?0:1,0,q,options,256);
    if(size<=0)return;
    var slots=new ComboBox[6];var genders=new ComboBox[6];
    ComboBox area=null,sync=null;
    NumericUpDown badges=null,powerLevel=null,ivStart=null;
    if(radar){
     badges=d.Num(UI.T("徽章","Badges"),8);
     d.bar.SetFlowBreak(badges,true);
     for(int i=0;i<6;i++){
      int k=i;
      var mon=slots[i]=d.Pick("Slot "+(i+1),157);
      if(i>0)mon.Items.Add(UI.T("无","None"));
      for(int j=0;j<size;j++)mon.Items.Add(names[options[3*j]-1]);
      var sex=genders[i]=d.Pick(UI.T("性别","Gender"),81);
      mon.SelectedIndexChanged+=(o,e)=>{
       int index=mon.SelectedIndex-(k>0?1:0);
       sex.Items.Clear();
       if(index>=0){
        uint ratio=options[index*3+2];
        sex.Items.AddRange(ratio==255?new[]{"—"}:ratio==254?new[]{"♀"}:ratio==0?new[]{"♂"}:new[]{"♂","♀"});
        sex.SelectedIndex=0;
       }
       sex.Enabled=sex.Items.Count>1;
       if(k<5&&slots[k+1]!=null){
        slots[k+1].Enabled=index>=0;
        if(index<0)slots[k+1].SelectedIndex=0;
       }
      };
      mon.Enabled=i<2;mon.SelectedIndex=0;
      if(i%3==2)d.bar.SetFlowBreak(sex,true);
     }
    }else{
     d.bar.SetFlowBreak(maximum,true);
     area=d.Pick(UI.T("地点","Location"),244);
     for(int j=0;j<size;j++)area.Items.Add(places.ContainsKey(options[j])?places[options[j]]:options[j].ToString());
     area.SelectedIndex=0;
     powerLevel=d.Num(UI.T("释出之力等级","Grotto Power"),4,0,154);
     ivStart=d.Num("Initial IV Advances",int.MaxValue,0,185);
     sync=d.Pick(UI.T("同步","Synchronize"),150,UI.T("无","None"));
     sync.Items.AddRange(natures);d.bar.SetFlowBreak(sync,true);
    }
    var go=d.ActionButton(UI.T("生成","Generate"));
    var stats=d.Add("",new CheckBox{Text=StatsTitle},130);
    stats.AccessibleName=StatsTitle;
    var hint=d.Add("",new Label{TextAlign=ContentAlignment.MiddleLeft},325);
    stats.CheckedChanged+=(o,e)=>{
     if(d.result.Columns.Count!=9)return;
     d.result.BeginUpdate();
     d.result.Columns[6].Text=stats.Checked?UI.T("能力值","Stats"):"IVs";
     foreach(ListViewItem row in d.result.Items)row.SubItems[6].Text=((string[])row.SubItems[6].Tag)[stats.Checked?1:0];
     d.result.EndUpdate();
    };
    var outRows=new uint[0];ulong initial=0;
    Action<int> show=mode=>{
     var output=new uint[(q[2]+1)*11];
     int count=bwExtras(mode,initial,q,output,output.Length/11);
     if(count<0){MessageBox.Show(d,"Invalid range");return;}
     string frames=UI.T("帧数","Advances"),pokemon=UI.T("宝可梦","Pokemon"),gender=UI.T("性别","Gender");
     if(mode==3){
      outRows=output;
      d.Columns(frames,"Group","Slot",pokemon+" / "+UI.T("道具","Items"),gender,"Needle","Chatot");
      d.result.Columns[3].Width=180;
     }else d.Columns(frames,pokemon,"PID",UI.T("性格","Nature"),gender,UI.T("等级","Level"),"IVs","Needle",UI.T("特性","Ability"));
     stats.Enabled=mode!=3;
     if(mode!=3){if(stats.Checked)d.result.Columns[6].Text=UI.T("能力值","Stats");d.result.Columns[6].Width=182;d.result.Columns[2].Width=108;}
     hint.Text=count.ToString("N0")+(mode==3?UI.T("    双击宝可梦生成个体值","    Double-click a Pokémon to generate IVs"):"");
     d.result.BeginUpdate();
     for(int i=0;i<count;i++){
      int r=i*11;uint id=output[r+2],ab=output[r+7];
      bool item=mode==3&&output[r+3]!=0;
      string name=item?UI.T("道具","Item")+" "+id:id>0&&id<=names.Length?names[id-1]:"—";
      string g=item?"—":output[r+9]==0?"♂":output[r+9]==1?"♀":"—";
      string[] values;
      if(mode==3)values=new[]{output[r].ToString(),output[r+1].ToString(),output[r+4].ToString(),name,g,output[r+6].ToString(),ab.ToString()};
      else{
       var iv=new string[6];for(int j=0;j<6;j++)iv[j]=((output[r+5]>>(j*5))&31).ToString();
       values=new[]{output[r].ToString(),name,output[r+1].ToString("X8"),natures[output[r+10]],g,output[r+3].ToString(),string.Join("/",iv),output[r+4].ToString(),ab>0&&ab<=abilities.Length?abilities[ab-1]:"—"};
      }
      var hit=d.result.Items.Add(new ListViewItem(values));
      if(mode!=3){
       var computed=new string[6];
       for(int j=0;j<6;j++)computed[j]=ResultStat(id,output[r+3],output[r+10],j,(output[r+5]>>(5*j))&31).ToString();
       var pair=new[]{values[6],string.Join("/",computed)};
       hit.SubItems[6].Tag=pair;
       if(stats.Checked)hit.SubItems[6].Text=pair[1];
      }
     }
     d.result.EndUpdate();
    };
    go.Click+=(o,e)=>{
     ulong parsed;
     if(!ulong.TryParse(raw.Text,NumberStyles.HexNumber,null,out parsed)){raw.Focus();hint.Text="Seed (Hex)";return;}
     initial=parsed;q[1]=(uint)begin.Value;q[2]=(uint)maximum.Value;
     if(radar){
      q[3]=(uint)badges.Value;q[4]=0;
      for(int i=0;i<6;i++){
       var index=slots[i].SelectedIndex-(i>0?1:0);if(index<0)break;
       q[4]++;q[10+i]=(uint)index;q[16+i]=genders[i].Text=="—"?2u:genders[i].Text=="♀"?1u:0u;
      }
      show(2);
     }else{
      q[3]=(uint)area.SelectedIndex;q[4]=(uint)powerLevel.Value;show(3);
     }
    };
    if(!radar)d.result.DoubleClick+=(o,e)=>{
     if(d.result.SelectedIndices.Count==0||d.result.Columns.Count!=7)return;
     int r=d.result.SelectedIndices[0]*11;if(outRows[r+3]!=0)return;
     q[5]=outRows[r+1];q[6]=outRows[r+4];q[8]=outRows[r+9];q[9]=(uint)ivStart.Value;q[22]=(uint)sync.SelectedIndex;
     q[1]=(uint)begin.Value;q[2]=(uint)maximum.Value;
     show(4);
    };
    d.ShowDialog(this);
   }
  }
 }
}
