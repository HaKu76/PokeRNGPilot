using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public partial class Pilot {
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int dsChoices(uint[] q,int size,[Out]uint[] output,int capacity);
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int dsGenerate(uint[] q,int size,[Out]uint[] output,int capacity);
 FieldWindow dsField;
 internal bool CloseDsField(){
  if(dsField==null||dsField.IsDisposed)return true;
  if(dsField.Working){dsField.Reveal();return false;}
  dsField.Close();return true;
 }
 internal void OpenDsField(Process process,string code,string path,int mode){
  int kind=mode==4?0:mode==18?1:2;
  if(dsField!=null&&!dsField.IsDisposed&&dsField.GamePath==path&&dsField.DsMode==kind&&!dsField.DsExited){
   dsField.Reveal();return;
  }
  if(!CloseDsField())return;
  var session=new DsSession(process,code,path,kind);
  dsField=new FieldWindow(this,kind==2,null,session);
  dsField.Reveal();
 }
 sealed class DsSession {
  internal readonly Process Child;
  internal readonly string Path,Code;
  internal readonly uint Version;
  internal readonly int Mode,Revision;
  internal readonly Keys[] Keys;
  internal readonly PartyReader Reader;
  internal readonly PlatinumRam Ram;
  internal readonly byte[] Bytes=new byte[0x400000];
  internal string[] Members=PartyReader.Empty();
  internal ulong Seed;
  internal uint Id;
  internal bool Ready;
  internal DsSession(Process process,string code,string path,int mode){
   Child=process;Code=code;Path=path;Mode=mode;
   Version=(uint)Array.IndexOf("ADA APA CPU IPK IPG IRB IRA IRE IRD".Split(),code.Substring(0,3));
   using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){f.Position=30;Revision=f.ReadByte();}
   Keys=SharedMap();Ram=new PlatinumRam(process,code);Reader=new PartyReader(code);
  }
  internal bool SampleSeed(){
   int address=Reader.SeedAddress((Code=="ADAJ"||Code=="APAJ")&&(Bytes[0x3ffe6c]&15)==12);
   if(address<0||!Ram.Ready()||!Ram.Read(address,probe))return false;
   Seed=Version<5?BitConverter.ToUInt32(probe,0):BitConverter.ToUInt64(probe,0);
   return true;
  }
  readonly byte[] probe=new byte[8];
  internal bool Read(){
   Ready=false;
   if(!Ram.Snapshot(Bytes))return false;
   Members=Reader.Nds(Bytes);
   Ready=ulong.TryParse(Members[0],NumberStyles.HexNumber,null,out Seed)&&uint.TryParse(Members[1],out Id)&&Id!=0;
   return Ready;
  }
  internal string[] Slots(){return Mode==2?Reader.Nds(Bytes,true):Members;}
 }
 sealed partial class FieldWindow {
  readonly DsSession ds;
  bool DS{get{return ds!=null;}}
  bool DsStatic{get{return DS&&ds.Mode==0;}}
  bool Five{get{return DS&&version>=5;}}
  internal int DsMode{get{return ds.Mode;}}
  internal bool DsExited{get{return ds.Child.HasExited;}}
  readonly Timer dsTimer=new Timer{Interval=150};
  readonly CheckBox dsFollow=new CheckBox{Text=UI.T("跟随窗口","Follow"),Checked=true};
  readonly CheckBox swarm=new CheckBox{Text=UI.T("大量出现","Swarm")};
  readonly CheckBox memory=new CheckBox{Text=UI.T("回忆连接","Memory Link")};
  readonly CheckBox charm=new CheckBox{Text=UI.T("闪耀护符","Shiny Charm")};
  readonly CheckBox international=new CheckBox{Text=UI.T("异国孵蛋","Masuda")};
  readonly ComboBox period=Combo();
  readonly HashSet<string> oldMembers=new HashSet<string>();
  DateTime verifyBy;
  bool dsReady;
  void DsInputs(){
   if(!Five){
    var seedMenu=new ContextMenuStrip();
    seedMenu.Items.Add("Seed to Time",null,(o,e)=>{
     uint value;
     if(uint.TryParse(seed.Text,NumberStyles.HexNumber,null,out value))new SeedTimeWindow(value).Show(this);
     else new SeedTimeWindow().Show(this);
    });
    seedMenu.Items.Add(UI.T("复制","Copy"),null,(o,e)=>{seed.SelectAll();seed.Copy();});
    seedMenu.Items.Add(UI.T("粘贴","Paste"),null,(o,e)=>seed.Paste());
    seed.ContextMenuStrip=seedMenu;
   }
   if(Five){seed.MaxLength=16;seed.Text="";count.Value=1000;}
   else if(Eggs){seed.Text="";count.Value=100;}
   first.Maximum=pickup.Maximum=1000000;pickupCount.Value=Eggs&&!Five?100:1;
   if(!Eggs){
    Input(terrain,DsStatic?UI.T("类型","Category"):UI.T("遇敌方式","Encounter"),16,8,167);
    if(DsStatic){
     string labels=Five?UI.T("御三家|化石|赠送|定点|传说|活动|游走|阿铁|琉璃","Starters|Fossils|Gifts|Static|Legends|Events|Roamers|Curtis|Yancy"):
      UI.T("御三家|化石|赠送|游戏城|定点|传说|活动|游走","Starters|Fossils|Gifts|Game Corner|Static|Legends|Events|Roamers");
     var cats=labels.Split('|');
     for(int i=0;i<cats.Length;i++){
      var q=new uint[47];q[0]=version;q[2]=(uint)i;
      if(dsChoices(q,47,areas,512)>0){categories.Add((uint)i);terrain.Items.Add(cats[i]);}
     }
     Input(species,UI.T("宝可梦","Pokémon"),194,8,280);
     Input(lead,UI.T("队首特性","Lead"),484,8,198);
     species.SelectedIndexChanged+=(o,e)=>{if(direction.SelectedIndex>=0)LoadOffset();};
    }else{
     Input(place,UI.T("地点","Location"),193,8,230);
     Input(species,UI.T("宝可梦","Pokémon"),433,8,249);
     foreach(var line in LoadText(version<3?"dppt":version<5?"hgss":version<7?"bw":"bw2")){
      var v=line.Split(new[]{','},2);uint n;if(v.Length==2&&uint.TryParse(v[0],out n))places[n]=v[1];
     }
     string types=Five?UI.T("草丛|深色草丛|摇动草丛|冲浪|水纹冲浪|钓鱼|水纹钓鱼","Grass|Dark grass|Rustling grass|Surf|Ripple surf|Fishing|Ripple fishing"):
      UI.T("草丛|冲浪|破旧钓竿|好钓竿|厉害钓竿","Grass|Surf|Old Rod|Good Rod|Super Rod");
     if(!Five&&version>=3)types+=UI.T("|碎岩|捕虫大赛|头锤|头锤 2|特殊头锤","|Rock Smash|Bug Contest|Headbutt|Headbutt 2|Special tree");
     terrain.Items.AddRange(types.Split('|'));
     Input(lead,UI.T("队首特性","Lead"),16,72,161);
     Input(period,Five?UI.T("季节","Season"):UI.T("时段","Time"),187,72,112);
     period.Items.AddRange((Five?UI.T("春|夏|秋|冬","Spring|Summer|Fall|Winter"):UI.T("早晨|白天|夜晚","Morning|Day|Night")).Split('|'));
     period.SelectedIndex=Five?0:1;
     period.SelectedIndexChanged+=(o,e)=>DsChoices();
     place.SelectedIndexChanged+=(o,e)=>Species();
     Put(this,swarm,307,96,109,27);swarm.CheckedChanged+=(o,e)=>DsChoices();
     if(version<3){Put(this,feebas,425,96,134,27);feebas.CheckedChanged+=(o,e)=>DsChoices();}
    }
    SetupLead();
    terrain.SelectedIndexChanged+=(o,e)=>DsChoices();
    if(terrain.Items.Count>0)terrain.SelectedIndex=0;
    if(Five){
     int x=DsStatic?16:424;
     Input(pickup,UI.T("个体起始帧","IV start"),x,72,119);
     Input(pickupCount,UI.T("个体帧数量","IV count"),x+129,72,129);
    }
   }else{
    Input(species,UI.T("子代","Offspring"),16,8,200);
    for(uint i=1;i<=(Five?649:493);i++){species.Items.Add(names[i-1]);dex.Add(i);}
    species.SelectedIndex=0;
    Put(this,international,234,32,140,28);
    if(!Five){
     Input(pickupSeed,UI.T("领蛋种子","Pickup seed"),16,72,200);
     Input(pickup,UI.T("领蛋起始帧","Pickup start"),226,72,155);Input(pickupCount,UI.T("领蛋数量","Pickup count"),391,72,155);
    }else{
     Input(stone,UI.T("母方不变之石","Mother's Everstone"),16,72,202);
     stone.Items.Add(UI.T("不携带","None"));stone.Items.AddRange(natures);stone.SelectedIndex=0;
     Input(method,UI.T("母方特性","Mother's ability"),232,72,157);
     method.Items.AddRange(UI.T("特性 1|特性 2|隐藏特性","Ability 1|Ability 2|Hidden").Split('|'));method.SelectedIndex=0;
    }
   }
   if(version>=7){
    Put(this,memory,DsStatic?317:408,Eggs||DsStatic?96:367,140,27);
    Put(this,charm,DsStatic?476:548,Eggs||DsStatic?96:367,133,27);
   }
   foreach(CheckBox c in new[]{memory,charm,international,swarm})c.CheckedChanged+=InvalidateRows;
  }
  readonly List<uint> categories=new List<uint>();
  uint[] DsQuery(){
   var q=new uint[47];q[0]=version;q[1]=(uint)ds.Mode;
   if(!Eggs)q[2]=DsStatic?categories[terrain.SelectedIndex]:(uint)terrain.SelectedIndex;
   q[11]=(uint)Math.Max(0,period.SelectedIndex);q[13]=(swarm.Checked?1u:0)|(feebas.Checked?2u:0);
   q[45]=(memory.Checked?1u:0)|(charm.Checked?2u:0);return q;
  }
  void DsChoices(){
   if(terrain.SelectedIndex<0)return;
   var q=DsQuery();Array.Clear(areas,0,areas.Length);
   int n=dsChoices(q,q.Length,areas,512);
   if(DsStatic){
    templates.Clear();dex.Clear();species.Items.Clear();
    for(int i=0;i<n;i++){
     uint id=areas[3*i+1];templates.Add(areas[3*i]);dex.Add(id);
     species.Items.Add(names[id-1]+"   Lv."+areas[3*i+2]);
    }
    if(n>0)species.SelectedIndex=0;
   }else{
    place.Items.Clear();
    for(int i=0;i<n;i++){
     uint id=areas[14*i];string name;place.Items.Add(places.TryGetValue(id,out name)?name:"#"+id);
    }
    if(n>0)place.SelectedIndex=0;else Species();
   }
  }
  void ReadDsSeed(){
   if(!ds.Read())return;
   if(Five||Eggs){
    ulong start;int frame;
    if(!Five)pickupSeed.Text=ds.Seed.ToString("X8");
    if(!ds.Reader.InitialSeed(ds.Bytes,out start,out frame)){
     InvalidateRows(null,null);
     summary.Text=UI.T("未识别初始种子，请手动输入后生成。","Enter the initial seed, then generate.");return;
    }
    seed.Text=start.ToString(Five?"X16":"X8");
   }else{seed.Text=ds.Seed.ToString("X8");first.Value=0;}
   GenerateDs();
  }
  async void GenerateDs(){
   InvalidateRows(null,null);
   if(species.SelectedIndex<0||!Eggs&&!DsStatic&&place.SelectedIndex<0){summary.Text=UI.T("没有可用目标","No target");return;}
   var q=query=DsQuery();ulong initial=0;
   if(!reverse&&!ulong.TryParse(seed.Text,NumberStyles.HexNumber,null,out initial)||
      !uint.TryParse(pickupSeed.Text,NumberStyles.HexNumber,null,out q[43])){
    summary.Text=UI.T("请输入初始种子","Enter the initial seed.");return;
   }
   q[3]=DsStatic?templates[species.SelectedIndex]:(uint)Math.Max(0,place.SelectedIndex);
   q[4]=(uint)initial;q[42]=(uint)(initial>>32);
   q[5]=(uint)first.Value;q[6]=(uint)count.Value;
   identity=ds.Read()?(uint?)ds.Id:null;
   if(!identity.HasValue&&shiny.SelectedIndex!=0){summary.Text=UI.T("需要先读取训练家 ID","Read trainer IDs first.");return;}
   q[7]=identity.GetValueOrDefault();q[8]=(uint)nature.Mask;q[9]=(uint)power.Mask;q[10]=(uint)shiny.SelectedIndex%4;
   q[12]=dex[species.SelectedIndex];
   for(int i=0;i<12;i++){
    q[14+i]=(uint)bounds[i/6,i%6].Value;
    if(Eggs)q[26+i]=(uint)parents[i/6,i%6].Value;
   }
   q[38]=(uint)leadValue;q[39]=(uint)Math.Max(0,stone.SelectedIndex);
   q[40]=(uint)pickup.Value;q[41]=(uint)pickupCount.Value;
   q[44]=international.Checked?1u:0;q[46]=(uint)Math.Max(0,method.SelectedIndex);
   if(q[6]>100000/q[41]){summary.Text=UI.T("两项搜索数量相乘不能超过 100,000","Combined search limit is 100,000.");return;}
   if(reverse){if(!CheckWildRange(q))return;q[45]|=4;q[43]=(uint)delayMin.Value;q[40]=(uint)delayMax.Value;}
   int capacity=reverse?100000:(int)(q[6]*q[41]);data=new uint[capacity*11];
   int total=reverse?await SearchWild(q,data,capacity):dsGenerate(q,q.Length,data,capacity);
   if(IsDisposed)return;
   if(total==-2){summary.Text=UI.T("结果过多，请缩小范围","Too many results");return;}
   if(total<0){summary.Text=UI.T("请检查个体值和帧范围","Check IVs and frames.");return;}
   var matches=new List<int>(total);
   for(int i=0;i<total*11;i+=11){
    if(shiny.SelectedIndex==4&&data[i+8]!=0)continue;
    if(perfect.SelectedIndex>0&&!EnoughPerfect(Values(data[i+5]),perfect.SelectedIndex))continue;
    matches.Add(i);
   }
   order=matches.ToArray();table.RowCount=order.Length;
   summary.Text=order.Length.ToString("N0")+UI.T(" 条"," results");SelectTarget();
  }
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr key,IntPtr data);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
  void SetupDs(){
   cubeParty=new TeamPanel(code){Dock=DockStyle.Bottom};
   cubeParty.ClosePanel=()=>{cubeParty.Hide();LayoutSteps();};Steps.Controls.Add(cubeParty);
   game.Click+=(o,e)=>{cubeParty.Visible=!cubeParty.Visible;LayoutSteps();};
   Put(Steps,dsFollow,16,166,220,30);
   dsFollow.CheckedChanged+=(o,e)=>previous=Rectangle.Empty;

   guide.Text=Eggs?UI.T("请停在领蛋确认前\n队伍中至少留一个空位","Wait before receiving the egg.\nKeep a party slot free."):
    DsStatic?UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm."):
    UI.T("请停在触发遇敌前\n选择按键后点击自动确认","Wait before the encounter.\nChoose the trigger and confirm.");
   direction.SelectedIndex=0;direction.Enabled=!Eggs;
   offset.ValueChanged+=(o,e)=>RefreshDs();
   dsTimer.Tick+=(o,e)=>PollDs();
   Disposed+=(o,e)=>dsTimer.Dispose();dsTimer.Start();dsReady=true;
  }
  static ulong JumpDs(ulong seed,uint frames,bool fifth){
   unchecked{
    ulong m=fifth?0x5d588b656c078965UL:0x41c64e6dUL,b=fifth?0x269ec3UL:0x6073UL;
    for(;frames>0;frames>>=1){
     if((frames&1)!=0)seed=seed*m+b;
     b*=m+1;m*=m;
    }
    return fifth?seed:(uint)seed;
   }
  }
  // Only the active PID stream (pickup stream for DPPt/HGSS eggs) can be
  // checked before input. The resulting party/foe record verifies both streams.
  ulong DsGoal(){
   if(!Five&&Eggs)return JumpDs(query[43],data[Selected+6],false);
   return JumpDs(((ulong)query[42]<<32)|query[4],data[Selected],Five);
  }
  uint Distance(ulong goal){
   unchecked{
    ulong m=Five?0x5d588b656c078965UL:0x41c64e6dUL,b=Five?0x269ec3UL:0x6073UL;
    ulong state=JumpDs(ds.Seed,(uint)offset.Value,Five);
    uint steps=0;
    for(int i=0;i<31;i++){
     if(((goal^state)&(1UL<<i))!=0){state=state*m+b;steps|=1u<<i;}
     b*=m+1;m*=m;
    }
    return (Five?state:(uint)state)==goal?steps:uint.MaxValue;
   }
  }
  void RefreshDs(){
   if(!dsReady)return;
   game.Text=cubeParty.Visible?UI.T("收起队伍","Hide party"):UI.T("显示队伍","Show party");
   read.Enabled=ds.Ready&&!Working;
   run.Text=Working?UI.T("停止","Stop"):UI.T("自动确认","Auto confirm");
   run.Enabled=Working;live.Text=UI.T("等待训练家数据","Waiting for trainer data");
   if(!ds.Ready)return;
   live.Text=String.Format("TID {0:D5}    SID {1:D5}\nSeed  ",ds.Id&65535,ds.Id>>16)+ds.Seed.ToString(Five?"X16":"X8");
   if(reverse||Selected<0||Working)return;
   if(identity!=ds.Id){live.Text+="\n"+UI.T("请重新生成","Regenerate results.");return;}
   uint left=Distance(DsGoal());
   run.Enabled=left<=1000000;
   live.Text+="\n"+(left==0?UI.T("可以确认","Ready"):left>1000000?UI.T("请检查种子和帧数","Check seed and frame"):UI.T("还需推进  ","Advance by  ")+left);
  }
  void LockDs(bool busy){
   Working=busy;
   if(!busy){dsTimer.Interval=150;waiting=false;}
   foreach(Control c in Controls)c.Enabled=!busy;
   direction.Enabled=!Eggs&&!busy;offset.Enabled=!busy;
   RefreshDs();
  }
  static string DsRecord(string member){
   var parts=member.Split();
   if(parts.Length<4)return null;
   return parts[0]+" "+parts[1]+" "+parts[3];
  }
  bool waiting;
  IntPtr dsWindow;
  uint previousLeft;
  void SubmitDs(){
   if(Working){LockDs(false);status.Text=UI.T("已停止","Stopped.");return;}
   if(Selected<0||ds.Child.HasExited)return;
   ds.Child.Refresh();var window=ds.Child.MainWindowHandle;
   if(window==IntPtr.Zero||IsIconic(window)||!SetForegroundWindow(window)||!ds.Read()||
      ds.Id!=identity||Distance(DsGoal())>1000000||GetForegroundWindow()!=window){
    status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");RefreshDs();return;
   }
   dsWindow=window;waiting=true;previousLeft=Distance(DsGoal());LockDs(true);
   WaitDs();
  }
  void WaitDs(){
   if(GetForegroundWindow()!=dsWindow||ds.Child.MainWindowHandle!=dsWindow||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("窗口或训练家变化，已停止","Focus or trainer changed.");return;
   }
   uint left=Distance(DsGoal());
   if(left>previousLeft){LockDs(false);status.Text=UI.T("错过目标，未按键","Target passed. No input sent.");return;}
   previousLeft=left;
   if(left>0){
    int interval=left<16?1:left<128?30:100;
    if(dsTimer.Interval!=interval)dsTimer.Interval=interval;
    status.Text=UI.T("还需推进  ","Advance by  ")+left;
    live.Text=String.Format("TID {0:D5}    SID {1:D5}\nSeed  ",ds.Id&65535,ds.Id>>16)+ds.Seed.ToString(Five?"X16":"X8");return;
   }
   if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=0){
    LockDs(false);status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");return;
   }
   waiting=false;dsTimer.Interval=150;PressDs(dsWindow);
  }
  async void PressDs(IntPtr window){
   var slots=ds.Slots();oldMembers.Clear();
   for(int i=2;i<=8;i++)oldMembers.Add(DsRecord(slots[i]));
   Keys key=ds.Keys[new[]{0,6,7,5,4}[direction.SelectedIndex]];
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(ds.Child.HasExited||ds.Child.MainWindowHandle!=window||GetForegroundWindow()!=window||
      !PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan)){
    LockDs(false);status.Text=UI.T("未能按键","Input failed.");return;
   }
   try{
    verifyBy=DateTime.UtcNow.AddSeconds(60);
    status.Text=UI.T("已按键，等待结果","Waiting for the outcome.");rail.Index=2;
    await System.Threading.Tasks.Task.Delay(52);
   }finally{
    if(!ds.Child.HasExited)PostMessage(window,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  void PollDs(){
   if(ds.Child.HasExited){Working=false;Close();return;}
   if(!Visible)return;
   if(dsFollow.Checked&&!Working&&WindowState==FormWindowState.Normal)Place(ds.Child,dsFollow,Steps);
   if(Working&&waiting){
    if(!ds.SampleSeed()){LockDs(false);status.Text=UI.T("游戏状态已变，未按键","Game changed. No input sent.");return;}
    WaitDs();return;
   }
   bool ready=ds.Read();
   cubeParty.UpdateTeam(ready?ds.Members:PartyReader.Empty());RefreshDs();
   if(!Working)return;
   if(!ready||DateTime.UtcNow>verifyBy||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("未能核对结果","Could not verify.");return;
   }
   var slots=ds.Slots();
   for(int i=DsStatic||Eggs?2:8;i<=(Eggs?7:8);i++){
    string record=DsRecord(slots[i]);
    if(record==null||oldMembers.Contains(record))continue;
    int j=Selected;if(j<0)break;
    uint dexId=data[j+2],pid=data[j+1];
    int[] iv=Values(data[j+5]);
    int packed=iv[0]|iv[1]<<5|iv[2]<<10|iv[5]<<15|iv[3]<<20|iv[4]<<25;
    if(record!=dexId+" "+pid+" "+packed)continue;
    LockDs(false);status.Text=UI.T("PID 和个体值已核对","PID and IVs verified.");return;
   }
  }
 }
}
