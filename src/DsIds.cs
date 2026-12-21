using System;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// PokéFinder IDGenerator4, IDGenerator5 and Utilities5. Offsets follow PokeLua Pandora.
internal static class DsTrainer {
 internal static uint Seed(DateTime at,uint delay){
  return unchecked(((uint)((at.Month*at.Day+at.Minute+at.Second)&255)<<24)+((uint)at.Hour<<16)+delay+(uint)(at.Year-2000));
 }
 internal static uint Pair4(uint seed){
  // MT19937 output #2 only needs words 1, 2 and 398 of the untwisted state.
  unchecked {
   uint a=1812433253u*(seed^(seed>>30))+1,b=1812433253u*(a^(a>>30))+2,c=b;
   for(uint i=3;i<=398;i++)c=1812433253u*(c^(c>>30))+i;
   uint y=(a&0x80000000u)|(b&0x7fffffffu);
   uint x=c^(y>>1)^((y&1)==0?0u:0x9908b0dfu);
   x^=x>>11;x^=(x<<7)&0x9d2c5680u;x^=(x<<15)&0xefc60000u;
   return x^(x>>18);
  }
 }
 internal static ulong Next(ulong s){return unchecked(0x5d588b656c078965UL*s+0x269ec3UL);}
 internal static int Frame5(ulong origin,ulong current,int limit){
  for(int i=0;i<=limit;i++,origin=Next(origin))if(origin==current)return i;
  return -1;
 }
 internal static uint Pair5(ulong s){return (uint)(((Next(s)>>32)*0xffffffffUL)>>32);}
 static uint Roll(ref ulong s,ref int n){
  n++;s=Next(s);return (uint)(((s>>32)*101)>>32);
 }
 internal static int Intro(ulong s,bool sequel){
  int n=sequel?10:2;
  for(int i=0;i<3;i++){
   Roll(ref s,ref n);
   if(Roll(ref s,ref n)>50)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>30)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>25&&Roll(ref s,ref n)>30)Roll(ref s,ref n);
   if(Roll(ref s,ref n)>20&&Roll(ref s,ref n)>25&&Roll(ref s,ref n)>33)Roll(ref s,ref n);
   if(sequel&&i<2)for(int j=0;j<(i==0?2:4);j++)s=Next(s);
  }
  return n;
 }
 static int Bcd(int b){
  if((b&15)>9||(b>>4)>9)throw new ArgumentOutOfRangeException();
  return (b>>4)*10+(b&15);
 }
 internal static bool Clock(byte[] b,out DateTime at){
  try{at=new DateTime(2000+Bcd(b[0]),Bcd(b[1]),Bcd(b[2]),Bcd(b[4]&63),Bcd(b[5]),Bcd(b[6]));return true;}
  catch(ArgumentOutOfRangeException){at=DateTime.MinValue;return false;}
 }
}

public partial class Pilot {
 internal sealed class DsIds:DsTool {
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr key,IntPtr data);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
  sealed class Plan {
   internal uint Id;
   internal ulong Seed,Input;
   internal int PressFrame;
   internal DateTime When;
  }
  readonly CheckBox planning=new CheckBox{Text=UI.T("先选 ID","Plan IDs"),Checked=true};
  readonly NumericUpDown minDelay=Number(65535),maxDelay=Number(65535),planYear=Number(2099);
  readonly Button times=new Button();
  volatile bool cancelPlan;
  bool searching;
  Process game;
  readonly string code;
  readonly Keys key;
  readonly bool five,sequel;
  PlatinumRam ram;
  readonly PartyReader reader;
  readonly StepRail steps;
  readonly Timer timer=new Timer{Interval=100};
  readonly byte[] full=new byte[0x400000],value=new byte[8],clock=new byte[7],rev=new byte[1];
  readonly Form tools;
  readonly TeamPanel tracker;
  readonly Label now=new Label(),actual=new Label(),hint=new Label();
  readonly Button search=new Button(),go=new Button();
  readonly NumericUpDown tid=Number(65535),sid=Number(65535),offset=Number(999),count=Number(100000);
  readonly CheckBox follow=new CheckBox{Text=UI.T("跟随窗口","Follow"),Checked=true};
  readonly CheckBox ft=new CheckBox{Text="TID"},fs=new CheckBox{Text="SID"},initial=new CheckBox();
  readonly TextBox seed=new TextBox{MaxLength=16,CharacterCasing=CharacterCasing.Upper};
  readonly ListView grid=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false};
  readonly Label liveRng=new Label{TextAlign=ContentAlignment.MiddleLeft};
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr dsLuaOpen(byte[] src,int length,byte[] ram);
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern int dsLuaSample(IntPtr vm,byte[] ram,ulong origin,int frame,int block,[Out]uint[] output);
  [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)] static extern void dsLuaClose(IntPtr vm);
  IntPtr luaVm;
  readonly uint[] rngOutput=new uint[6];
  ulong liveOrigin,livePosition;
  int liveFrame=-1;
  DateTime nextSync;
  void ResetLua(){
   if(luaVm!=IntPtr.Zero)dsLuaClose(luaVm);
   luaVm=IntPtr.Zero;liveFrame=-1;liveRng.Text="";
  }
  void ReadRng(){
   if(!ram.Snapshot(full)){ResetLua();return;}
   int address=reader.SeedAddress(false);
   if(address<0||BitConverter.ToUInt32(full,0x3ffe0c)!=BitConverter.ToUInt32(System.Text.Encoding.ASCII.GetBytes(code),0)){
    ResetLua();return;
   }
   ulong current=BitConverter.ToUInt64(full,address);
   int sync=-1,block=0;
   if(liveFrame<0||DsTrainer.Frame5(livePosition,current,999)<0){
    if(liveFrame<0&&DateTime.UtcNow<nextSync)return;
    nextSync=DateTime.UtcNow.AddSeconds(1);
    if(!reader.InitialSeed(full,out liveOrigin,out sync)){
     ResetLua();liveRng.Text=UI.T("正在同步初始种子","Syncing initial seed");return;
    }
    if(!sequel&&BitConverter.ToUInt32(full,address-0xed0)!=(uint)(liveOrigin>>32))block=1;
   }
   if(luaVm==IntPtr.Zero){
    try{
     byte[] src=System.IO.File.ReadAllBytes(Resource(@"scripts\real96\"+(sequel?"B2W2":"BW")+"_RNG_DeSmuMe.lua"));
     luaVm=dsLuaOpen(src,src.Length,full);
    }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}
   }
   if(luaVm==IntPtr.Zero||dsLuaSample(luaVm,full,liveOrigin,sync,block,rngOutput)==0||
      (((ulong)rngOutput[0]<<32)|rngOutput[1])!=current){
    ResetLua();liveRng.Text=UI.T("无法读取 Real96 Lua 数据","Real96 Lua unavailable");return;
   }
   livePosition=current;liveOrigin=((ulong)rngOutput[2]<<32)|rngOutput[3];
   liveFrame=(int)rngOutput[4];int mt=(int)rngOutput[5];
   liveRng.Text=UI.T("初始种子  ","Initial seed  ")+liveOrigin.ToString("X16")+
    UI.T("    PID 帧  ","    PID  ")+liveFrame+UI.T("    MT 帧  ","    MT  ")+(mt<0?"—":mt.ToString());
  }
  ulong? plannedBoot;
  ulong position,frameOrigin,lastPosition;
  int currentFrame=-1;
  bool hasOrigin;
  readonly Label frameInfo=new Label{TextAlign=ContentAlignment.MiddleLeft};
  void TrackFrame(){
   if(!hasOrigin)return;
   if(initial.Checked&&liveFrame>=0&&liveOrigin==frameOrigin&&livePosition==position){
    currentFrame=liveFrame;lastPosition=position;return;
   }
   if(currentFrame>=0&&lastPosition==position)return;
   int jump=currentFrame>=0?DsTrainer.Frame5(lastPosition,position,64):-1;
   currentFrame=jump>=0?currentFrame+jump:DsTrainer.Frame5(frameOrigin,position,200000);
   lastPosition=position;
  }
  // IRBJ consumes the ID roll when leaving the name editor, before the Yes/No prompt.
  int NameAdvance { get { return code=="IRBJ"?1:0; } }
  string IdOutcome(Plan plan,uint id,int through){
   int target=plan.PressFrame-NameAdvance+(int)offset.Value;
   ulong s=frameOrigin;
   for(int i=0;i<=Math.Min(through,Math.Min(target+1024,200000));i++,s=DsTrainer.Next(s)){
    if(DsTrainer.Pair5(s)!=id)continue;
    int delta=i-target;
    return (delta==0?UI.T("已命中","Matched"):UI.T("实际生成帧 ","Generated at ")+i+
     (delta<0?UI.T("，早了 "," • early by "):UI.T("，晚了 "," • late by "))+Math.Abs(delta)+UI.T(" 帧"," frames"))+
     "\n"+Pair(id)+(delta==0?"":UI.T("\n请读回确认名字前的即时存档","\nReload a state before name confirmation."));
   }
   return null;
  }
  void ShowProgress(){
   if(!five||armed!=null)return;
   TrackFrame();
   if(!hasOrigin){frameInfo.Text=UI.T("当前帧  ","Frame  ")+(liveFrame<0?"—":liveFrame.ToString());return;}
   string frame=currentFrame<0?"—":currentFrame.ToString();
   frameInfo.Text=(initial.Checked?UI.T("当前帧  ","Frame  "):UI.T("相对帧  ","Relative  "))+frame;
   if(grid.SelectedItems.Count!=1||steps.Index==2)return;
   var plan=(Plan)grid.SelectedItems[0].Tag;
   frameInfo.Text+=UI.T("    生成帧 ","    ID ")+(plan.PressFrame-NameAdvance+(int)offset.Value);
   if(NameAdvance!=0||offset.Value!=0)frameInfo.Text+=UI.T("    确认帧 ","    Confirm ")+plan.PressFrame;
   if(plannedBoot.HasValue&&(liveFrame<0||plannedBoot.Value!=liveOrigin)){
    go.Enabled=false;
    hint.Text=liveFrame<0?UI.T("正在核对初始种子","Checking initial seed"):UI.T("初始种子不符，请重新启动","Seed mismatch. Restart.");
    return;
   }
   go.Enabled=currentFrame==plan.PressFrame&&position==plan.Input;
   if(currentFrame<0){
    hint.Text=UI.T("当前种子与目标不符\n请核对启动时间和初始种子","Seed not aligned. Check boot time and initial seed.");return;
   }
   int left=plan.PressFrame-currentFrame;
   uint written;
   if(initial.Checked&&liveOrigin==frameOrigin&&currentFrame>0&&uint.TryParse(lastId,out written)&&written!=0){
    string outcome=IdOutcome(plan,written,currentFrame-1);
    if(outcome!=null&&currentFrame>plan.PressFrame){go.Enabled=false;hint.Text=outcome;return;}
   }
   if(left<0){
    hint.Text=UI.T("已错过 ","Passed by ")+(-left)+UI.T(" 帧\n请读取更早的即时存档，或用原 PID 重新检索表里 ID"," frames. Load an earlier state or replan IDs for this PID.");return;
   }
   string no=code.EndsWith("J")?"いいえ":UI.T("否","No");
   string yes=code.EndsWith("J")?"はい":UI.T("是","Yes");
   hint.Text=left==0?UI.T("确认主角名字时，光标停在 ","At name confirmation, highlight ")+yes+UI.T("\n然后点击自动确认","\nThen click Confirm"):
    UI.T("还差 ","Remaining  ")+left+UI.T(" 帧\n确认主角名字时选 "," frames\nAt name confirmation choose ")+no+UI.T("，重新提交名字，每次推进 1 帧"," and resubmit. Each repeat advances 1 frame.");
  }
  DateTime rtc,lastClock,deadline,nextRead;
  uint boundary;
  string lastId,before;
  Plan armed;
  IntPtr handle;
  bool sent,connected;
  static NumericUpDown Number(int max){return new NumericUpDown{Maximum=max,TextAlign=HorizontalAlignment.Center};}
  static string Pair(uint id){return "TID "+(id&65535).ToString("D5")+"     SID "+(id>>16).ToString("D5");}
  void Add(Control c,int x,int y,int w,int h){Controls.Add(c);c.SetBounds(x,y,w,h);}
  void Caption(string s,int x,int y,int w){Add(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},x,y,w,23);}
  void Style(Button b,string s){
   b.Text=s;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;
   UI.PrimaryButton(b);
  }
  internal DsIds(Process child,string id,Icon icon,Func<DateTime?,Process> launch=null){
   game=child;code=id;key=SharedMap()[0];five=id.StartsWith("IR");sequel=id.StartsWith("IRD")||id.StartsWith("IRE");
   ram=new PlatinumRam(child,id);reader=new PartyReader(id);
   Text=Library.GameName(id.Substring(0,3))+UI.T("表里 ID 乱数"," Trainer IDs");Icon=icon;
   Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;ForeColor=Color.FromArgb(29,41,55);
   AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(540,584);MinimumSize=Size;StartPosition=FormStartPosition.CenterScreen;
   tools=new Form{Text=UI.T("脚本与自动化","Automation"),Icon=icon,Font=Font,BackColor=Color.White,
    ClientSize=new Size(328,515),ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false};
   string guide=Pilot.Resource(@"assets\guides\"+code+@"\tid.png");
   int extra=five&&System.IO.File.Exists(guide)?140:0;
   if(extra>0){
    tools.ClientSize=new Size(328,515+extra);
    var picture=Pilot.StepPicture(tools,()=>UI.T("确认主角名字","Confirm your name"));
    picture.SetBounds(16,50,296,extra);picture.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
    using(var source=new Bitmap(guide)){
     // Native DS screenshots stack both 256 x 192 screens vertically.
     picture.Image=source.Clone(new Rectangle(0,0,source.Width,source.Width==256&&source.Height==384?192:source.Height),source.PixelFormat);
    }
    picture.Disposed+=(o,e)=>picture.Image.Dispose();
   }
   tools.MinimumSize=tools.Size;
   tracker=new TeamPanel(id){Dock=DockStyle.Bottom};
   tools.Controls.Add(tracker);
   var reopen=new Button{Text=UI.T("队伍面板","Party"),Dock=DockStyle.Bottom,Height=34,Visible=false};
   tools.Controls.Add(reopen);tracker.ClosePanel=()=>{tracker.Hide();reopen.Show();};
   reopen.Click+=(o,e)=>{reopen.Hide();tracker.Show();};
   Session=()=>game;Link=follow;Team=tracker;
   SetTeam=visible=>{tracker.Visible=visible;reopen.Visible=!visible;};
   Disposed+=(o,e)=>ResetLua();
   Shown+=(o,e)=>tools.Show(this);
   tools.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;BeginInvoke(new Action(Close));}};
   steps=new StepRail(tools,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   steps.SetBounds(12,10,304,34);Add(now,16,12,380,24);Add(follow,410,10,115,27);
   follow.CheckedChanged+=(o,e)=>previous=Rectangle.Empty;Add(actual,16,40,508,25);
   int y=72;
   if(five){
    Add(liveRng,16,y,508,25);y+=31;
    initial.Text=UI.T("用初始种子","Initial seed");Add(initial,16,y,147,27);Add(seed,166,y,225,28);
    seed.Enabled=false;initial.CheckedChanged+=(o,e)=>seed.Enabled=initial.Checked;
    var read=new Button{Text=UI.T("读取游戏","Read game"),FlatStyle=FlatStyle.Flat};
    Add(read,402,y-2,122,32);read.Click+=(o,e)=>{
     if(armed!=null)return;
     ulong start;int frame;
     if(game==null||!ram.Snapshot(full)||!reader.InitialSeed(full,out start,out frame)){
      initial.Checked=true;ClearRows();hint.Text=UI.T("未识别初始种子，请手动输入。","Enter the initial seed.");return;
     }
     initial.Checked=true;seed.Text=start.ToString("X16");FindIds();
    };
    y+=37;
   }
   Add(ft,16,y,96,25);Add(fs,120,y,96,25);
   Caption(UI.T("偏移值","Offset"),224,y,87);Caption(UI.T("搜索数量","Count"),320,y,100);
   Add(tid,16,y+28,96,28);Add(sid,120,y+28,96,28);Add(offset,224,y+28,86,28);Add(count,320,y+28,96,28);
   offset.Value=five?0:id.StartsWith("IP")?181:43;count.Minimum=1;count.Value=five?500:30000;
   tid.Enabled=sid.Enabled=false;ft.CheckedChanged+=(o,e)=>tid.Enabled=ft.Checked;fs.CheckedChanged+=(o,e)=>sid.Enabled=fs.Checked;
   Style(search,UI.T("搜索","Search"));Add(search,426,y+22,98,36);
   if(!five){
    Add(planning,16,y+72,105,29);planYear.Minimum=2000;planYear.Value=DateTime.Now.Year;
    minDelay.Value=5000;maxDelay.Value=5500;
    Caption(UI.T("年份","Year"),128,y+72,50);Add(planYear,180,y+72,87,27);
    Caption(UI.T("延迟","Delay"),275,y+72,52);Add(minDelay,328,y+72,85,27);
    Caption("–",417,y+72,16);Add(maxDelay,435,y+72,89,27);
    y+=43;
    count.Enabled=false;
    planning.CheckedChanged+=(o,e)=>{
     minDelay.Enabled=maxDelay.Enabled=planYear.Enabled=planning.Checked;
     count.Enabled=!planning.Checked;ClearRows();
    };
    foreach(var box in new[]{minDelay,maxDelay,planYear})box.ValueChanged+=(o,e)=>ClearRows();
    Style(times,"Seed to Time");Add(times,348,529,176,37);times.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
    times.Click+=(o,e)=>ChooseTime();
    grid.DoubleClick+=(o,e)=>ChooseTime();
   }
   search.Click+=(o,e)=>{if(searching)cancelPlan=true;else if(!five&&planning.Checked)PlanIds();else FindIds();};
   grid.Columns.Add(five?UI.T("帧数","Frame"):UI.T("延迟","Delay"),83);
   if(!five)grid.Columns.Add(UI.T("时间","Time"),84);
   grid.Columns.Add("TID",72);grid.Columns.Add("SID",72);grid.Columns.Add("TSV",66);
   grid.Columns.Add(UI.T("种子","Seed"),five?183:110);
   ResultOrder.Enable(grid,-1,-1,grid.Columns.Count-1);
   Add(grid,16,y+71,508,491-y-71);grid.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   if(!five){
    var menu=new ContextMenuStrip();
    menu.Items.Add("Seed to Time",null,(s,e)=>ChooseTime());
    grid.ContextMenuStrip=menu;
   }
   grid.SelectedIndexChanged+=(o,e)=>{if(armed==null)Selected();};
   foreach(Control c in new Control[]{ft,fs,tid,sid,offset,count,initial,seed}){
    var n=c as NumericUpDown;var box=c as CheckBox;
    if(n!=null)n.ValueChanged+=(o,e)=>ClearRows();
    else if(box!=null)box.CheckedChanged+=(o,e)=>ClearRows();
    else c.TextChanged+=(o,e)=>ClearRows();
   }
   if(five){tools.Controls.Add(frameInfo);steps.ParametersAt(146+extra);frameInfo.SetBounds(16,153+extra,296,30);frameInfo.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;}
   tools.Controls.Add(hint);hint.SetBounds(16,five?54+extra:64,296,five?89:106);if(!five)steps.ParametersAt(180);hint.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   grid.Height=ClientSize.Height-grid.Top-(five?14:66);
   MinimumSize=new Size(Width,425);
   Style(go,UI.T("自动确认","Confirm"));tools.Controls.Add(go);go.SetBounds(16,191+extra,296,42);go.Enabled=false;
   go.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;steps.PinActions(go);
   if(game==null&&five)initial.Checked=true;
   go.Click+=(o,e)=>{
    if(game!=null){Arm();return;}
    DateTime? clock=null;
    if(!five&&planning.Checked&&grid.SelectedItems.Count>0){
     var plan=(Plan)grid.SelectedItems[0].Tag;
     clock=plan.When.AddSeconds(-((double)plan.Input+(double)offset.Value)/59.8261);
    }
    if(launch!=null)game=launch(clock);
    if(game!=null){ram=new PlatinumRam(game,code);go.Text=UI.T("自动确认","Confirm");Selected();}
   };
   timer.Tick+=(o,e)=>TickGame();FormClosed+=(o,e)=>{cancelPlan=true;timer.Dispose();};timer.Start();
   Selected();
  }
  internal void SetStarterPlan(uint pid,uint pair,ulong boot,DateTime date,string buttons){
   plannedBoot=boot;
   initial.Checked=true;seed.Text=boot.ToString("X16");
   ft.Checked=fs.Checked=true;tid.Value=pair&65535;sid.Value=pair>>16;
   FindIds();
   if(grid.Items.Count>0)grid.Items[0].Selected=true;
   Text+="   PID "+pid.ToString("X8");
   hint.Text=Pair(pair)+"\n"+date.ToString("yyyy-MM-dd HH:mm:ss")+UI.T("\n启动按键  ","\nBoot buttons  ")+buttons;
  }
  void ClearRows(){if(armed==null){hasOrigin=false;currentFrame=-1;frameInfo.Text="";grid.Items.Clear();Selected();}}
  void Selected(){
   bool selected=grid.SelectedItems.Count>0;
   times.Enabled=selected&&!searching;
   if(!five&&planning.Checked){
    var p=selected?(Plan)grid.SelectedItems[0].Tag:null;
    bool ready=p!=null&&p.When!=DateTime.MinValue;
    go.Enabled=ready;steps.Index=ready?1:0;
    hint.Text=ready?Pair(p.Id)+"\n"+UI.T("目标时间  ","Target  ")+p.When.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+UI.T("预计启动  ","Start ≈ ")+p.When.AddSeconds(-((double)p.Input+(double)offset.Value)/59.8261).ToString("yyyy-MM-dd HH:mm:ss")+"\n"+UI.T("请停在博士最后一句，然后点击自动确认","Wait at the last line and click Confirm"):
     selected?UI.T("点击 Seed to Time\n选择目标日期和时间","Open Seed to Time and choose a date and time"):UI.T("搜索并选择一组表里 ID","Find and select a pair");
    return;
   }
   go.Enabled=selected;steps.Index=selected?1:0;
   hint.Text=selected?(five?UI.T("请停在确认主角名字的画面。","Advance to the target at name confirmation."):UI.T("请停在博士最后一句，先即时存档。\n然后点击自动确认。","Wait at the last line and click Confirm.")):
    UI.T("搜索并选择一组表里 ID。","Search and select a pair.");
  }
  bool Sample(){
   if(game==null||game.HasExited)return false;
   if(!ram.Ready()||!ram.Read(0x3ffe6c,rev))return false;
   int addr=reader.SeedAddress((code=="ADAJ"||code=="APAJ")&&(rev[0]&15)==12);
   if(addr<0)return false;
   if(five){
    if(!ram.Read(addr,value))return false;
    position=BitConverter.ToUInt64(value,0);return position!=0;
   }
   int delta=code.StartsWith("IP")?0x470:code.StartsWith("CPU")?0x46c:0x464;
   if(!ram.Read(addr-delta,value)||!ram.Read(0x3ffde8,clock)||!DsTrainer.Clock(clock,out rtc))return false;
   uint delay=BitConverter.ToUInt32(value,0);
   if(delay==0||delay>int.MaxValue)return false;
   if(delay<position||rtc<lastClock||rtc>lastClock.AddSeconds(1))boundary=0;
   else if(rtc!=lastClock)boundary=delay;
   position=delay;lastClock=rtc;return true;
  }
  DateTime At(ulong delay){
   return rtc.AddSeconds(Math.Floor((delay-(double)boundary)/59.8261));
  }
  void ChooseTime(){
   if(five||armed!=null||searching||grid.SelectedItems.Count!=1)return;
   var row=grid.SelectedItems[0];var plan=(Plan)row.Tag;
   if(!planning.Checked){new SeedTimeWindow((uint)plan.Seed,plan.When.Year).Show(this);return;}
   using(var win=new SeedTimeWindow((uint)plan.Seed,(int)planYear.Value,(at,delay)=>{
    plan.When=at;plan.Input=delay-(uint)offset.Value;
    row.Text=delay.ToString();row.SubItems[1].Text=at.ToString("HH:mm:ss");Selected();
   }))win.ShowDialog(this);
  }
  async void PlanIds(){
   int lo=(int)minDelay.Value,hi=(int)maxDelay.Value,year=(int)planYear.Value;
   if(lo>hi||lo<=offset.Value||hi+year-2000>65535){hint.Text=UI.T("请检查延迟范围和偏移值","Check delays and offset");return;}
   int t=ft.Checked?(int)tid.Value:-1,u=fs.Checked?(int)sid.Value:-1;
   ClearRows();ResultOrder.Reset(grid);searching=true;cancelPlan=false;
   Lock(true);search.Enabled=true;search.Text=UI.T("停止","Stop");go.Enabled=false;go.Text=UI.T("自动确认","Confirm");
   var matches=new System.Collections.Generic.List<ListViewItem>();
   hint.Text=UI.T("正在搜索表里 ID","Searching for IDs");
   await System.Threading.Tasks.Task.Run(()=>{
    for(int d=lo;d<=hi;d++)for(uint ab=0;ab<256;ab++){
     if(cancelPlan)return;
     for(uint hour=0;hour<24;hour++){
      uint start=(ab<<24)|(hour<<16)|(uint)(d+year-2000);
      uint pair=DsTrainer.Pair4(start);
      if(t>=0&&(pair&65535)!=t||u>=0&&(pair>>16)!=u)continue;
      matches.Add(new ListViewItem(new[]{d.ToString(),"—",(pair&65535).ToString("D5"),(pair>>16).ToString("D5"),(((pair&65535)^(pair>>16))>>3).ToString("D4"),start.ToString("X8")}){Tag=new Plan{Id=pair,Seed=start}});
      if(matches.Count==1500)return;
     }
    }
   });
   if(IsDisposed)return;
   searching=false;Lock(false);search.Text=UI.T("搜索","Search");
   grid.Items.AddRange(matches.ToArray());Selected();
   if(cancelPlan)hint.Text=UI.T("搜索已停止","Search stopped");
   else if(matches.Count==0)hint.Text=UI.T("没有匹配结果，请扩大延迟范围","No matches. Widen the delay range.");
   else if(matches.Count==1500)hint.Text=UI.T("显示前 1500 条，请选择一组表里 ID","First 1,500 matches. Select a pair.");
  }
  void FindIds(){
   ClearRows();ResultOrder.Reset(grid);
   ulong state=0;
   int first=0;
   if(five&&initial.Checked){
    if(!ulong.TryParse(seed.Text.Trim(),NumberStyles.HexNumber,null,out state)){hint.Text=UI.T("请输入十六进制种子。","Enter a hex seed.");return;}
    frameOrigin=state;
    first=DsTrainer.Intro(state,sequel);
    for(int i=0;i<first;i++)state=DsTrainer.Next(state);
   }else{
    if(!Sample()||!five&&boundary==0){hint.Text=UI.T("等待游戏时钟同步后再搜索。","Wait for clock sync.");return;}
    state=position;
   }
   if(five){if(!initial.Checked)frameOrigin=state;hasOrigin=true;currentFrame=-1;}
   int skip=(int)offset.Value;
   ulong input=state;
   if(five)for(int i=0;i<skip;i++)state=DsTrainer.Next(state);
   int total=0;
   grid.BeginUpdate();
   try{
    for(int i=0;i<(int)count.Value;i++){
     ulong target=five?input:position+300+(uint)i;
     uint index=five?(uint)(first+skip+i):(uint)target+(uint)skip;
     DateTime at=five?DateTime.MinValue:At(index);
     ulong origin=five?state:DsTrainer.Seed(at,index);
     uint id=five?DsTrainer.Pair5(origin):DsTrainer.Pair4((uint)origin);
     if(five){input=DsTrainer.Next(input);state=DsTrainer.Next(state);}
     if(ft.Checked&&(id&65535)!=tid.Value||fs.Checked&&(id>>16)!=sid.Value)continue;
     if(++total>1500)break;
     var row=new ListViewItem(index.ToString());
     if(!five)row.SubItems.Add(at.ToString("HH:mm:ss"));
     row.SubItems.Add((id&65535).ToString("D5"));row.SubItems.Add((id>>16).ToString("D5"));
     row.SubItems.Add((((id&65535)^(id>>16))>>3).ToString("D4"));
     row.SubItems.Add(origin.ToString(five?"X16":"X8"));
     row.Tag=new Plan{Id=id,Seed=origin,Input=NameAdvance==0?target:DsTrainer.Next(target),PressFrame=first+i+NameAdvance,When=at};grid.Items.Add(row);
    }
   }finally{grid.EndUpdate();}
   hint.Text=total==0?UI.T("没有符合条件的结果。","No matches."):total>1500?UI.T("显示前 1500 条，请选择目标。","First 1,500 matches. Select a pair."):UI.T("请选择目标。","Select a pair.");
  }
  void Lock(bool busy){
   foreach(Control c in new Control[]{grid,search,ft,fs,count,offset,initial})c.Enabled=!busy;
   planning.Enabled=!busy;times.Enabled=!busy&&grid.SelectedItems.Count==1;
   if(!five){count.Enabled=!busy&&!planning.Checked;minDelay.Enabled=maxDelay.Enabled=planYear.Enabled=!busy&&planning.Checked;}
   tid.Enabled=ft.Checked&&!busy;sid.Enabled=fs.Checked&&!busy;seed.Enabled=initial.Checked&&!busy;
   go.Text=busy?UI.T("停止","Stop"):UI.T("自动确认","Confirm");
  }
  void Stop(string text){
   armed=null;sent=false;timer.Interval=100;Lock(false);hint.Text=text;steps.Index=2;
  }
  void Arm(){
   if(armed!=null){Stop(UI.T("已停止。","Stopped."));return;}
   if(grid.SelectedItems.Count!=1)return;
   if(!Sample()){hint.Text=UI.T("等待游戏数据","Waiting for game data");return;}
   var plan=(Plan)grid.SelectedItems[0].Tag;
   if(five&&plannedBoot.HasValue&&(liveFrame<0||liveOrigin!=plannedBoot.Value)){ShowProgress();return;}
   if(five&&position!=plan.Input){
    ShowProgress();return;
   }
   if(!five&&planning.Checked&&boundary!=0&&At(plan.Input+(uint)offset.Value)!=plan.When){
    hint.Text=UI.T("游戏时钟与目标时间不符\n请调整模拟器时间后重试","Clock mismatch. Adjust the emulator clock.");return;
   }
   if(!five&&(position>plan.Input||boundary==0)){
    hint.Text=UI.T("目标已过或时钟变化，请重新搜索。","Refresh the search.");return;
   }
   if(!ReadIds())return;
   game.Refresh();handle=game.MainWindowHandle;
   if(handle==IntPtr.Zero||!SetForegroundWindow(handle)||GetForegroundWindow()!=handle){
    hint.Text=UI.T("请先切回 melonDS。","Activate melonDS.");return;
   }
   before=lastId;armed=plan;Lock(true);steps.Index=1;
   deadline=DateTime.UtcNow.AddSeconds(five?3:(plan.Input-position)/55.0+30);
   TickGame();
  }
  bool ReadIds(){
   if(!ram.Snapshot(full))return false;
   var members=reader.Nds(full);tracker.UpdateNdsTeam(reader.NdsPanel(full,members),game);lastId=members[1];
   uint id;
   actual.Text=uint.TryParse(lastId,out id)&&id!=0?Pair(id):"TID —     SID —";
   return true;
  }
  async void Press(){
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(game.HasExited||GetForegroundWindow()!=handle||game.MainWindowHandle!=handle||
      !PostMessage(handle,0x100,(IntPtr)key,(IntPtr)scan)){
    Stop(UI.T("按键未发送。","Input cancelled."));return;
   }
   sent=true;steps.Index=2;timer.Interval=100;deadline=DateTime.UtcNow.AddSeconds(60);
   hint.Text=UI.T("已按 A，等待游戏写入 ID。","A pressed. Waiting for IDs.");
   try{await System.Threading.Tasks.Task.Delay(52);}
   finally{
    if(!game.HasExited)PostMessage(handle,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  void VerifyPair(uint id){
   if(id==armed.Id){Stop(UI.T("已命中   ","Matched   ")+Pair(id));return;}
   if(five){Stop((initial.Checked?IdOutcome(armed,id,200000):null)??(UI.T("未命中   ","Missed   ")+Pair(id)));return;}
   // Preserve the target seed and delay. Only adjust the time of the A press.
   int delta=0,seconds=0,hits=0;
   long target=(long)armed.Input+(int)offset.Value;
   for(int t=-1;t<=1;t++){
    var when=armed.When.AddSeconds(t);
    for(int d=-300;d<=300;d++){
     if(target+d<0||DsTrainer.Pair4(DsTrainer.Seed(when,(uint)(target+d)))!=id)continue;
     hits++;delta=d;seconds=t;
    }
   }
   int corrected=(int)offset.Value+delta;
   if(hits!=1||seconds!=0||corrected<0||corrected>offset.Maximum||corrected>target){
    Stop(hits==1&&seconds!=0?UI.T("命中时间相差 ","Time difference ")+seconds+UI.T(" 秒，请核对启动时间。"," s. Check the startup time."):
     UI.T("无法确定偏移值，已保留目标。","Offset uncertain. Target retained."));return;
   }
   foreach(ListViewItem row in grid.Items){
    var plan=(Plan)row.Tag;
    plan.Input=(ulong)((long)plan.Input-delta);
   }
   offset.Value=corrected;
   Stop(UI.T("偏移值已更新为 ","Offset updated to ")+corrected+UI.T("。请读取即时存档，再点击自动确认。",". Load the state and confirm again."));
  }
  void TickGame(){
   if(game==null){
    group.Plan(this,tools,follow.Checked);
    go.Text=UI.T("启动游戏","Start game");now.Text=UI.T("游戏未启动","Game not started");
    go.Enabled=!searching&&(!planning.Checked||five||grid.SelectedItems.Count>0&&((Plan)grid.SelectedItems[0].Tag).When!=DateTime.MinValue);
    return;
   }
   if(game.HasExited){Close();return;}
   if(armed==null)Place(game,follow,tools);
   if(!Sample()){
    if(!five)boundary=0;
    if(armed!=null)Stop(UI.T("游戏状态已变。","Game state changed."));
    if(connected&&!(five&&initial.Checked)&&(five||!planning.Checked))ClearRows();
    if(five){frameInfo.Text="";ResetLua();go.Enabled=false;}
    connected=false;now.Text=UI.T("等待游戏数据","Waiting for game data");actual.Text="";return;
   }
   connected=true;
   now.Text=five?UI.T("当前种子  ","Current seed  ")+position.ToString("X16"):
    rtc.ToString("yyyy-MM-dd  HH:mm:ss")+UI.T("     延迟  ","     Delay  ")+position;
   if(armed==null){
    if(five){ReadRng();ShowProgress();}
    if(DateTime.UtcNow>=nextRead){ReadIds();nextRead=DateTime.UtcNow.AddMilliseconds(500);}
    return;
   }
   if(DateTime.UtcNow>deadline){Stop(UI.T("等待超时，未能核对。","Timed out."));return;}
   if(sent){
    uint id;
    if(ReadIds()&&uint.TryParse(lastId,out id)&&id!=0&&(before!=lastId||NameAdvance!=0&&id==armed.Id))
     VerifyPair(id);
    return;
   }
   if(GetForegroundWindow()!=handle||(!five&&boundary==0)){
    Stop(UI.T("窗口或时钟变化，已停止。","Focus or clock changed."));return;
   }
   if(!five&&position<armed.Input){
    var left=armed.Input-position;
    int interval=left<24?1:left<120?33:100;
    if(timer.Interval!=interval)timer.Interval=interval;
    hint.Text=Pair(armed.Id)+UI.T("\n剩余帧数  ","\nFrames left  ")+left;return;
   }
   if(position!=armed.Input||!five&&(At(armed.Input+(uint)offset.Value)!=armed.When||DsTrainer.Seed(armed.When,(uint)armed.Input+(uint)offset.Value)!=armed.Seed)){
    Stop(UI.T("已错过目标，未发送按键。","Target passed. No input sent."));return;
   }
   Press();
  }
 }
}

// PokéFinder Core/Gen4/Tools/SeedToTimeCalculator4.cpp
internal sealed class SeedTimeWindow:Form {
 readonly TextBox seed=new TextBox{MaxLength=8,CharacterCasing=CharacterCasing.Upper};
 readonly NumericUpDown year=new NumericUpDown{Minimum=2000,Maximum=2099};
 readonly NumericUpDown second=new NumericUpDown{Maximum=59,Enabled=false};
 readonly CheckBox limit=new CheckBox{Text=UI.T("固定秒数","Second")};
 readonly ListView rows=new ListView{View=View.Details,FullRowSelect=true,HideSelection=false};
 readonly Label count=new Label();
 void Put(Control c,int x,int y,int width,int height){
  c.SetBounds(x,y,width,height);Controls.Add(c);
 }
 internal SeedTimeWindow(uint? value=null,int y=0,Action<DateTime,uint> choose=null){
  Text="Seed to Time";StartPosition=FormStartPosition.CenterParent;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
  ClientSize=new Size(484,488);MinimumSize=Size;
  Put(new Label{Text="Seed"},16,12,118,24);
  Put(new Label{Text=UI.T("年份","Year")},148,12,88,24);
  Put(limit,250,9,106,26);
  year.Value=y>=2000&&y<=2099?y:DateTime.Now.Year;
  Put(seed,16,39,120,30);Put(year,148,39,90,30);Put(second,250,39,88,30);
  var go=new Button{Text=UI.T("反查时间","Search")};UI.PrimaryButton(go);
  Put(go,350,35,118,34);AcceptButton=go;
  rows.Columns.Add(UI.T("日期","Date"),155);rows.Columns.Add(UI.T("时间","Time"),144);
  rows.Columns.Add(UI.T("延迟","Delay"),116);
  Put(rows,16,84,452,354);rows.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
  Put(count,16,450,452,28);count.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
  if(choose!=null){
   seed.ReadOnly=true;year.Enabled=false;rows.MultiSelect=false;count.Width=280;
   var use=new Button{Text=UI.T("使用此时间","Use time")};UI.PrimaryButton(use);
   Put(use,310,446,158,34);use.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;
   Action apply=()=>{if(rows.SelectedItems.Count!=1)return;var row=rows.SelectedItems[0];
    choose((DateTime)row.Tag,uint.Parse(row.SubItems[2].Text));Close();};
   use.Click+=(o,e)=>apply();rows.DoubleClick+=(o,e)=>apply();
  }
  EventHandler clear=(o,e)=>{rows.Items.Clear();count.Text="";};
  seed.TextChanged+=clear;year.ValueChanged+=clear;second.ValueChanged+=clear;
  limit.CheckedChanged+=(o,e)=>{second.Enabled=limit.Checked;clear(o,e);};
  go.Click+=(o,e)=>SearchTimes();
  if(value.HasValue){seed.Text=value.Value.ToString("X8");SearchTimes();}
 }
 void SearchTimes(){
  uint target;
  rows.Items.Clear();
  if(!uint.TryParse(seed.Text.Trim(),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out target)){
   count.Text=UI.T("请输入十六进制 Seed","Enter a hexadecimal seed.");return;
  }
  int y=(int)year.Value,cd=(int)(target>>16)&255,h=Math.Min(cd,23);
  long delay=(target&65535)+(long)(cd-h)*65536+2000-y;
  if(delay<0){count.Text=UI.T("延迟为负，请调低年份","Negative delay. Choose an earlier year.");return;}
  rows.BeginUpdate();
  try{
   for(var day=new DateTime(y,1,1);day.Year==y;day=day.AddDays(1)){
    for(int minute=0;minute<60;minute++){
     int sec=((int)(target>>24)-day.Month*day.Day-minute)&255;
     if(sec>59||limit.Checked&&sec!=second.Value)continue;
     var at=day.AddSeconds(h*3600+minute*60+sec);
     if(DsTrainer.Seed(at,(uint)delay)!=target)continue;
     rows.Items.Add(new ListViewItem(new[]{at.ToString("yyyy-MM-dd"),at.ToString("HH:mm:ss"),delay.ToString()}){Tag=at});
    }
   }
  }finally{rows.EndUpdate();}
  count.Text=rows.Items.Count.ToString("N0")+UI.T(" 条"," matches");
 }
}
