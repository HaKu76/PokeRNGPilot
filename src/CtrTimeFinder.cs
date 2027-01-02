using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;

// Frame zero is the first MT (Gen 6) or SFMT64 (Gen 7) output. See docs/timefinder.md.
internal sealed class CtrTimeFinder {
 readonly uint[] words=new uint[624];
 static readonly uint[] masks={0xdfffffef,0xddfecb7f,0xbffaffff,0xbffffff6};
 int cursor=624;
 readonly bool gen6;
 internal static bool Supports(string game){
  return Array.IndexOf(CtrStorage.Games,game)>=0;
 }
 internal CtrTimeFinder(uint seed,bool gen6=false){
  this.gen6=gen6;
  words[0]=seed;
  for(uint i=1;i<624;i++){
   seed=unchecked(1812433253u*(seed^(seed>>30))+i);
   words[i]=seed;
  }
  if(gen6)return;
  uint parity=(words[0]&1)^(words[3]&0x13c9e684);
  for(int shift=16;shift>0;shift/=2)parity^=parity>>shift;
  words[0]^=1^(parity&1);
 }
 uint RawMT(){
  if(cursor==624){
   for(int i=0;i<624;i++){
    uint pair=(words[i]&0x80000000)|(words[(i+1)%624]&0x7fffffff);
    words[i]=words[(i+397)%624]^(pair>>1)^((pair&1)==0?0u:0x9908b0dfu);
   }
   cursor=0;
  }
  return words[cursor++];
 }
 internal ulong Next(){
  if(gen6){
   uint x=RawMT();
   x^=x>>11;
   x^=(x<<7)&0x9d2c5680;
   x^=(x<<15)&0xefc60000;
   return x^(x>>18);
  }
  if(cursor==624){
   for(int a=0;a<624;a+=4){
    int b=(a+488)%624,c=(a+616)%624,d=(a+620)%624;
    for(int j=3;j>=0;j--){
     uint left=words[a+j]<<8, right=words[c+j]>>8;
     if(j>0)left|=words[a+j-1]>>24;
     if(j<3)right|=words[c+j+1]<<24;
     words[a+j]^=left^right^((words[b+j]>>11)&masks[j])^(words[d+j]<<18);
    }
   }
   cursor=0;
  }
  cursor+=2;
  return words[cursor-2]|((ulong)words[cursor-1]<<32);
 }
 internal static uint Seed6(DateTime time,uint save,uint variable){
  long elapsed=(time.Ticks-new DateTime(2000,1,1).Ticks)/10000;
  return unchecked((uint)elapsed+save+variable);
 }
 internal static uint Seed(SHA256 sha,DateTime time,uint tick,uint offset){
  long ms=(time.Ticks-new DateTime(2000,1,1).Ticks)/10000+offset;
  var data=new byte[16];
  BitConverter.GetBytes(tick).CopyTo(data,0);
  BitConverter.GetBytes(ms).CopyTo(data,8);
  return BitConverter.ToUInt32(sha.ComputeHash(data),0);
 }
 // Keep overlapping candidates in a rolling window. Duplicate perfect IV rolls
 // can consume arbitrarily many outputs, so the window grows on demand.
 readonly List<ulong> window=new List<ulong>();
 int head;
 ulong At(int position){
  while(head+position>=window.Count)window.Add(Next());
  return window[head+position];
 }
 internal IEnumerable<object[]> Search(DateTime time,uint seed,int first,int last,int guaranteed,int minPerfect,CancellationToken stop,int[] minimum=null,int[] maximum=null,int[] fixedIV=null,bool ivBeforeEC=false){
  if(guaranteed<0||guaranteed>6||
     fixedIV!=null&&(fixedIV.Length!=6||Array.Exists(fixedIV,v=>v < -1||v>31)||
     Array.FindAll(fixedIV,v=>v<0||v==31).Length<guaranteed))
   throw new ArgumentOutOfRangeException();
  for(int i=0;i<first;i++)Next();
  int[] iv=new int[6];
  for(int frame=first;frame<=last;frame++){
   if((frame&1023)==0)stop.ThrowIfCancellationRequested();
   for(int i=0;i<6;i++)iv[i]=-1;
   // Alola NPC trades roll the non-fixed IVs before EC and PID.
   int pos=ivBeforeEC?0:2,perfect=0;
   if(fixedIV!=null)for(int i=0;i<6;i++){iv[i]=fixedIV[i];if(iv[i]==31)perfect++;}
   while(perfect<guaranteed){
    ulong roll=At(pos++);
    int slot=(int)(gen6?(roll*6)>>32:roll%6);
    if(iv[slot]<0){iv[slot]=31;perfect++;}
   }
   for(int i=0;i<6;i++){
    if(iv[i]>=0)continue;
    ulong roll=At(pos++);
    iv[i]=(int)(gen6?roll>>27:roll&31);
    if(iv[i]==31)perfect++;
   }
   bool pass=perfect>=minPerfect;
   for(int j=0;pass&&j<6;j++)
    pass=(minimum==null||iv[j]>=minimum[j])&&(maximum==null||iv[j]<=maximum[j]);
   int ecIndex=ivBeforeEC?pos:0;
   if(pass)yield return new object[]{time.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),seed.ToString("X8"),frame,
    ((uint)At(ecIndex)).ToString("X8"),((uint)At(ecIndex+1)).ToString("X8"),string.Join("/",iv)};
   if(++head>=4096){window.RemoveRange(0,head);head=0;}
  }
 }
 internal static int Locate(uint seed,ulong state,int index){
  var rng=new CtrTimeFinder(seed);
  for(int i=0;i<=1000000;i++){
   ulong next=rng.Next();
   if(next==state && i%312==(index%624)/2)return i;
  }
  return -1;
 }
 internal static List<uint[]> Calibrate(DateTime time,uint seed,uint tick,uint offset,CancellationToken stop,int radius=4096,int ms=10,Action<int> progress=null){
  var matches=new List<uint[]>();
  long lo=Math.Max(0L,(long)tick-radius),hi=Math.Min(uint.MaxValue,(long)tick+radius);
  long done=0;
  var options=new ParallelOptions{CancellationToken=stop,MaxDegreeOfParallelism=Math.Max(1,Environment.ProcessorCount/2)};
  Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(lo,hi+1,2048),options,range=>{
   using(var sha=SHA256.Create()){
    for(long t=range.Item1;t<range.Item2;t++){
     stop.ThrowIfCancellationRequested();
     for(long o=Math.Max(0L,(long)offset-ms);o<=Math.Min(uint.MaxValue,(long)offset+ms);o++)
      if(Seed(sha,time,(uint)t,(uint)o)==seed)lock(matches)matches.Add(new[]{(uint)t,(uint)o});
    }
   }
   long count=Interlocked.Add(ref done,range.Item2-range.Item1);
   if(progress!=null)progress((int)(100*count/(hi-lo+1)));
  });
  return matches;
 }
 // Gen 6 twists one word per call. Rotate the live ring so RawMT
 // twists the next unconsumed word first, including at index 623.
 internal static CtrTimeFinder FromLive6(byte[] snapshot){
  if(snapshot==null||snapshot.Length!=2504)throw new InvalidDataException();
  int index=BitConverter.ToInt32(snapshot,4);
  if(index<0||index>624)throw new InvalidDataException();
  var rng=new CtrTimeFinder(0,true);
  uint any=0;
  for(int i=0;i<624;i++){
   rng.words[i]=BitConverter.ToUInt32(snapshot,8+4*((index+i)%624));
   any|=rng.words[i];
  }
  if(any==0)throw new InvalidDataException();
  return rng;
 }
 // SFMT refreshes the entire block. The cursor counts 32-bit words,
 // while each Gen 7 result consumes a pair.
 internal static CtrTimeFinder FromLive7(byte[] snapshot){
  if(snapshot==null||snapshot.Length!=2500)throw new InvalidDataException();
  int index=BitConverter.ToInt32(snapshot,2496);
  if(index<0||index>624||(index&1)!=0)throw new InvalidDataException();
  var rng=new CtrTimeFinder(0);
  Buffer.BlockCopy(snapshot,0,rng.words,0,2496);
  if(!rng.words.Any(word=>word!=0))throw new InvalidDataException();
  rng.cursor=index;
  return rng;
 }
 internal static byte[] Snapshot(string game,PartyReader.AzaharReader reader){
  if(!Supports(game))throw new ArgumentException("game");
  bool six=game.StartsWith("E");
  int addr=six?(game.StartsWith("EK")?0x8c52844:0x8c59e40):(game.StartsWith("A2")?0x330d35d8:0x33195b88);
  int pos=six?4:2496;
  var snapshot=new byte[six?2504:2500];
  for(int attempt=0;attempt<4;attempt++){
   var before=reader.Read(addr+pos,4);
   Buffer.BlockCopy(reader.Read(addr,snapshot.Length),16,snapshot,0,snapshot.Length);
   int index=BitConverter.ToInt32(snapshot,pos);
   if(index==BitConverter.ToInt32(before,16)&&index==BitConverter.ToInt32(reader.Read(addr+pos,4),16))return snapshot;
  }
  throw new InvalidDataException(six?"MT":"SFMT");
 }
 internal static int Locate6(uint seed,uint state,int index){
  var rng=new CtrTimeFinder(seed,true);
  for(int i=0;i<=1000000;i++){
   uint next=rng.RawMT();
   if(i%624==index%624&&next==state)return i;
  }
  return -1;
 }
 internal static Tuple<uint,int,uint> Live(string game,int port=45987,uint? expected=null){
  bool ultra=game.StartsWith("A2"),gen6=game.StartsWith("E"),xy=game.StartsWith("EK");
  int addr=ultra?0x32663bf0:0x325a3878, table=ultra?0x330d35d8:0x33195b88;
  if(gen6){addr=xy?0x8c52844:0x8c59e40;table=addr+8;}
  int indexAddr=gen6?addr+4:table+2496;
  using(var client=new UdpClient()){
   client.Connect("127.0.0.1",port);
   client.Client.ReceiveTimeout=500;
   var reader=new PartyReader.AzaharReader(client);
   Func<int,uint> read=a=>BitConverter.ToUInt32(reader.Read(a,4),16);
   for(int retry=0;retry<4;retry++){
    uint seed=read(addr);
    int index=(int)read(indexAddr);
    if(index<0||index>624||(!gen6&&index%2!=0))continue;
    uint save=gen6?read(xy?0x8c6a6a4:0x8c71db8):0;
    // At 624 SFMT has consumed the block but has not refreshed it yet.
    // Reading word zero here reports the start of the *previous* block.
    // Match the last emitted pair and advance past it. MT uses a ring.
    bool exhausted=!gen6&&index==624;
    int cursor=exhausted?622:index;
    ulong state=gen6?read(table+4*(cursor%624)):BitConverter.ToUInt64(reader.Read(table+4*cursor,8),16);
    if(index!=read(indexAddr)||seed!=read(addr))continue;
    int frame=gen6?Locate6(seed,(uint)state,index):Locate(seed,state,cursor);
    if(frame>=0)return Tuple.Create(seed,frame+(exhausted?1:0),save);
    // An unpatched Gen 6 game need not expose the initial seed. Only
    // accept a supplied candidate after verifying its actual MT state.
    if(gen6&&expected.HasValue&&expected.Value!=seed){
     frame=Locate6(expected.Value,(uint)state,index);
     if(frame>=0)return Tuple.Create(expected.Value,frame,save);
    }
    if(gen6&&seed==0)
     throw new InvalidOperationException(UI.T("未匹配初始 Seed，请检查补丁或输入 Seed 后重试。","No initial Seed match. Check the patch or enter a Seed and retry.")+
      "  MT "+state.ToString("X8")+"  Index "+index+"  Save Variable "+save.ToString("X8"));
   }
   throw new InvalidOperationException(UI.T("无法匹配 RNG 状态，请检查版本并暂停游戏后重试。","RNG mismatch. Check version and retry while paused."));
  }
 }
}

public sealed class TimeFinderWindow:Form {
 public static TimeFinderWindow Open(string version){
  switch(version.ToUpperInvariant()){
   case "XY":return new TimeFinderWindow("EKJ");
   case "ORAS":return new TimeFinderWindow("ECR");
   case "SM":return new TimeFinderWindow("BND");
   case "USUM":return new TimeFinderWindow("A2A");
   default:throw new ArgumentException("XY / ORAS / SM / USUM");
  }
 }
 readonly FlowLayoutPanel fields=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(6)};
 readonly DateTimePicker start=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd HH:mm:ss",Width=185,MinDate=new DateTime(2000,1,1),MaxDate=new DateTime(2099,12,31)};
 readonly DataGridView grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
 readonly Label status=new Label{Dock=DockStyle.Bottom,Height=42,Padding=new Padding(6)};
 readonly Button search=new Button{Text=UI.T("检索","Search"),AutoSize=true};
 readonly Button live=new Button{Text="Azahar RPC",AutoSize=true};
 readonly TextBox observed=new TextBox{MaxLength=8,Width=110};
 readonly CheckBox useSeed=new CheckBox{Text=UI.T("按 Seed 检索","Use Seed"),AutoSize=true,Location=new Point(12,73)};
 readonly Button calibrate=new Button{Text=UI.T("校准","Calibrate"),AutoSize=true};
 readonly NumericUpDown seconds,tick,offset,first,last,guaranteed,min,radius,ms;
 CancellationTokenSource running;
 readonly GroupBox info=new GroupBox{Text=UI.T("乱数信息","RNG Info")};
 readonly GroupBox settings=new GroupBox{Text=UI.T("设置","Settings")};
 readonly GroupBox filters=new GroupBox{Text=UI.T("筛选项","Filters")};
 readonly FlowLayoutPanel actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(6),FlowDirection=FlowDirection.RightToLeft};
 readonly NumericUpDown[] low=new NumericUpDown[6],high=new NumericUpDown[6];
 readonly Button launch=new Button{AutoSize=true,Text=UI.T("按所选时间启动","Launch at selected time")};
 static NumericUpDown Number(long value,long max){
  return new NumericUpDown{Maximum=max,Value=value,TextAlign=HorizontalAlignment.Right};
 }
 static void Field(GroupBox parent,string text,Control input,int x,int y,int width){
  parent.Controls.Add(new Label{Text=text,Location=new Point(x,y),Size=new Size(width,19)});
  input.SetBounds(x,y+20,width,26);parent.Controls.Add(input);
 }
 internal static string ProfilePath(string root,string game){
  if(!CtrTimeFinder.Supports(game))throw new ArgumentException("Game");
  return Path.Combine(root,"profiles","3DS",game+".txt");
 }
 void SaveProfile(){
  Pilot.Atomic(profile,System.Text.Encoding.UTF8.GetBytes(tick.Value+" "+offset.Value));
 }
 readonly string profile;
 readonly bool gen6;
 readonly string game;
 internal TimeFinderWindow(string game,Action<DateTime> boot=null,string root=null){
  this.game=game;
  gen6=game.StartsWith("E");
  bool ultra=game.StartsWith("A2");
  Text="3DSTimeFinder   /   "+(boot==null?(gen6?(game.StartsWith("EK")?"XY":"ORAS"):(ultra?"USUM":"SM")):Library.GameName(game));
  Font=SystemFonts.MessageBoxFont;BackColor=Color.White;
  MinimumSize=new Size(640,610);ClientSize=new Size(960,584);
  StartPosition=FormStartPosition.CenterParent;
  profile=ProfilePath(root??CtrStorage.Home,game);
  fields.Controls.AddRange(new Control[]{info,settings,filters});
  SizeChanged+=(s,e)=>Arrange();
  tick=Number(gen6?0:ultra?0x43b1cf3:0x36ec43b,uint.MaxValue);tick.Hexadecimal=true;
  offset=Number(gen6?0:ultra?56:55,uint.MaxValue);offset.Hexadecimal=gen6;
  try{
   if(File.Exists(profile)){
    var parts=File.ReadAllText(profile).Split(' ');
    uint t,o;
    if(parts.Length==2&&uint.TryParse(parts[0],out t)&&uint.TryParse(parts[1],out o)){tick.Value=t;offset.Value=o;}
   }
  }catch(IOException ex){status.Text=ex.Message;}
  Field(info,gen6?"Save Variable (HEX)":"Tick (HEX)",tick,12,23,130);
  Field(info,gen6?"Time Variable (HEX)":UI.T("偏移值 (ms)","Offset (ms)"),offset,152,23,134);
  observed.SetBounds(12,95,130,26);
  observed.AccessibleName="Seed (HEX)";
  info.Controls.AddRange(new Control[]{useSeed,observed});
  if(!gen6){
   radius=Number(4096,50000000);ms=Number(10,1000);
   Field(info,"Tick ±",radius,12,127,130);
   Field(info,UI.T("偏移值 ± (ms)","Offset ± (ms)"),ms,152,127,134);
  }
  var save=new Button{Text=UI.T("保存参数","Save profile"),AutoSize=true};
  save.SetBounds(152,94,134,27);info.Controls.Add(save);
  save.Click+=(s,e)=>{try{SaveProfile();status.Text=UI.T("已保存参数","Profile saved");}catch(Exception ex){status.Text=ex.Message;}};
  seconds=Number(60,86400);seconds.Minimum=1;
  useSeed.CheckedChanged+=(s,e)=>{
   bool timed=!useSeed.Checked;
   tick.Enabled=offset.Enabled=seconds.Enabled=save.Enabled=calibrate.Enabled=timed;
   if(!gen6)radius.Enabled=ms.Enabled=timed;
   grid.Rows.Clear();
   status.Text=timed?UI.T("请使用已校准的参数。","Use a calibrated profile."):
    UI.T("只检索输入的 Seed。启动时间须与该 Seed 对应，请在重启后核对。","Search only this Seed. Use its recorded start time and verify after relaunch.");
  };
  first=Number(0,1000000);last=Number(10000,1000000);guaranteed=Number(3,6);min=Number(6,6);
  Field(settings,UI.T("启动时间","Start time"),start,12,23,188);
  Field(settings,UI.T("秒数","Seconds"),seconds,206,23,76);
  Field(settings,UI.T("初始帧","Initial Advances"),first,12,75,126);
  Field(settings,UI.T("最大帧数","Max Advances"),last,148,75,134);
  Field(settings,UI.T("保底 31 个数","Guaranteed 31s"),guaranteed,12,127,126);
  Field(filters,UI.T("至少 31 个数","Minimum 31s"),min,12,23,125);
  string[] stats={"HP",UI.T("攻击","Atk"),UI.T("防御","Def"),UI.T("特攻","SpA"),UI.T("特防","SpD"),UI.T("速度","Spe")};
  for(int i=0;i<6;i++){
   low[i]=Number(0,31);high[i]=Number(31,31);
   Field(filters,stats[i],low[i],12+i*47,75,45);
   high[i].SetBounds(12+i*47,126,45,26);filters.Controls.Add(high[i]);
  }
  filters.Controls.Add(new Label{Text=UI.T("上排最小值，下排最大值","Minimum / maximum"),AutoSize=true,Location=new Point(12,155)});
  var initial=new Button{Text=UI.T("按启动时间启动","Launch at start time"),Visible=boot!=null};
  initial.SetBounds(148,144,134,29);settings.Controls.Add(initial);
  initial.Click+=(s,e)=>{
   try{var when=start.Value;boot(when.AddTicks(-(when.Ticks%TimeSpan.TicksPerSecond)));}
   catch(Exception ex){status.Text=ex.Message;}
  };
  actions.Controls.AddRange(new Control[]{search,launch,calibrate,live});
  foreach(Button button in actions.Controls){button.MinimumSize=new Size(96,34);button.FlatStyle=FlatStyle.System;}
  launch.Visible=boot!=null;launch.Enabled=false;
  grid.CurrentCellChanged+=(s,e)=>launch.Enabled=grid.CurrentRow!=null&&running==null;
  launch.Click+=(s,e)=>{
   if(grid.CurrentRow==null||boot==null)return;
   try{
    var time=DateTime.ParseExact((string)grid.CurrentRow.Cells[0].Value,"yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
    boot(time);start.Value=time;status.Text=UI.T("已启动，进入游戏后点击 Azahar RPC 核对 Seed。","Launched. Click Azahar RPC in game to check the Seed.");
   }catch(Exception ex){status.Text=ex.Message;}
  };
  grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;
  grid.BackgroundColor=Color.White;grid.BorderStyle=BorderStyle.FixedSingle;
  grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(246,248,252);
  grid.DefaultCellStyle.SelectionBackColor=UI.Highlight;
  grid.RowTemplate.Height=26;grid.ColumnHeadersHeight=29;
  UI.PrimaryButton(search);Arrange();
  grid.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.False;
  foreach(string name in new[]{UI.T("启动时间","Start time"),"Seed","EC  "+UI.T("帧数","Advances"),"EC","PID","IV"}){
   int col=grid.Columns.Add(name,name);
   grid.Columns[col].MinimumWidth=col==0?145:col==5?120:col==2?104:79;
  }
  grid.Columns[0].FillWeight=170;grid.Columns[5].FillWeight=150;
  var note=new Label{Dock=DockStyle.Top,Height=48,Padding=new Padding(10,5,5,0),Text=UI.T(
   "定点乱数  PID 生成 1 次，未处理闪光锁。EC 所在的 RNG 帧数不等于按 A 的时机。跨秒检索需校准 Tick 和偏移值。",
   "Static  One PID roll, no shiny lock. EC advances do not indicate when to press A. Calibrate Tick and Offset for time searches.")};
  if(gen6)note.Text=UI.T("定点乱数  PID 生成 1 次，未处理闪光锁。EC 帧数不等于按 A 的时机。无补丁时可核对所选 Seed。",
   "Static  One PID roll, no shiny lock. EC advances do not indicate when to press A. Without a patch, verify a selected Seed.");
  Controls.Add(grid);Controls.Add(status);Controls.Add(actions);Controls.Add(fields);Controls.Add(note);
  FormClosed+=(s,e)=>{if(running!=null)running.Cancel();};
  search.Click+=(s,e)=>Run(false);
  live.Click+=(s,e)=>Run(true);
  calibrate.Click+=(s,e)=>Run(false,true);
 }
 void Arrange(){
  int width=ClientSize.Width-12;
  if(width<602)return;
  int part=width>=906?width/3:width/2;
  fields.SuspendLayout();
  info.Size=settings.Size=new Size(part-6,184);
  filters.Size=new Size((width>=906?width-2*part:width)-6,184);
  bool wide=width<906;
  if(filters.Controls.Count<21){fields.ResumeLayout();return;}
  filters.Height=wide?109:184;
  for(int i=0;i<6;i++){
   int x=(wide?260:12)+i*47,y=wide?18:75;
   filters.Controls[i*3+2].Location=new Point(x,y);
   low[i].Location=new Point(x,y+20);high[i].Location=new Point(x,y+50);
  }
  filters.Controls[20].Location=new Point(12,wide?74:155);
  fields.ResumeLayout();
 }
 async void Run(bool read,bool calibration=false){
  if(running!=null){running.Cancel();return;}
  int a=(int)first.Value,b=(int)last.Value,n=(int)seconds.Value,g=(int)guaranteed.Value,m=(int)min.Value;
  uint t=(uint)tick.Value,o=(uint)offset.Value;
  DateTime time=start.Value;
  time=time.AddTicks(-(time.Ticks%TimeSpan.TicksPerSecond));
  bool direct=useSeed.Checked&&!read&&!calibration;
  uint supplied=0;
  if(direct){
   n=1;
   if(!uint.TryParse(observed.Text,System.Globalization.NumberStyles.HexNumber,null,out supplied)){
    status.Text=UI.T("请先输入或读取 Seed。","Enter or read a Seed first.");return;
   }
  }
  if(!read&&!calibration&&time.AddSeconds(n-1)>start.MaxDate){status.Text=UI.T("超出日期范围。","Date out of range.");return;}
  if(!read&&!calibration&&a>b){status.Text=UI.T("初始帧不能超过最大帧数。","Initial Advances exceeds Max Advances.");return;}
  var minimum=low.Select(x=>(int)x.Value).ToArray();
  var maximum=high.Select(x=>(int)x.Value).ToArray();
  if(!read&&!calibration&&minimum.Where((v,i)=>v>maximum[i]).Any()){
   status.Text=UI.T("个体值最小值不能超过最大值。","Minimum IV exceeds maximum.");return;
  }
  running=new CancellationTokenSource();
  var token=running.Token;
  launch.Enabled=calibrate.Enabled=live.Enabled=false;search.Text=UI.T("取消","Cancel");status.Text="…";
  foreach(Control box in fields.Controls)if(!box.Contains(search))box.Enabled=false;
  try{
   if(read){
    uint manual;
    uint? expected=grid.CurrentRow!=null?Convert.ToUInt32((string)grid.CurrentRow.Cells[1].Value,16):
     uint.TryParse(observed.Text,System.Globalization.NumberStyles.HexNumber,null,out manual)?(uint?)manual:null;
    var snapshot=await Task.Run(()=>CtrTimeFinder.Live(game,45987,expected));
    if(IsDisposed)return;
    token.ThrowIfCancellationRequested();
    if(gen6&&tick.Value!=snapshot.Item3){tick.Value=snapshot.Item3;grid.Rows.Clear();}
    observed.Text=snapshot.Item1.ToString("X8");
    status.Text="Seed "+observed.Text+"    RNG "+UI.T("帧数","Advances")+" "+snapshot.Item2;
    if(grid.CurrentRow!=null){
     var cells=grid.CurrentRow.Cells;
     status.Text+=observed.Text.Equals(cells[1].Value)?
      UI.T("    距 EC 帧数 ","    Advances to EC ")+((int)cells[2].Value-snapshot.Item2):
      UI.T("    与所选 Seed 不符","    Selected Seed differs");
    }
    return;
   }
   if(calibration){
    uint seed;
    if(!uint.TryParse(observed.Text,System.Globalization.NumberStyles.HexNumber,null,out seed)){
     status.Text=UI.T("请先输入或读取 Seed。","Enter or read a Seed first.");return;
    }
    if(gen6){
     offset.Value=unchecked(seed-CtrTimeFinder.Seed6(time,t,0));grid.Rows.Clear();
     status.Text=UI.T("已更新 Time Variable，请用另一次启动验证。","Time Variable updated. Verify with a second launch.");
     return;
    }
    int range=(int)radius.Value,delta=(int)ms.Value;
    IProgress<int> report=new Progress<int>(percent=>{
     if(!IsDisposed&&running!=null&&running.Token==token)status.Text=percent+"%";
    });
    var matches=await Task.Run(()=>CtrTimeFinder.Calibrate(time,seed,t,o,token,range,delta,report.Report));
    if(IsDisposed)return;
    if(matches.Count==1){
     tick.Value=matches[0][0];offset.Value=matches[0][1];grid.Rows.Clear();
     status.Text=UI.T("已更新 Tick 和偏移值，请用另一次启动验证。","Tick and Offset updated. Verify with a second launch.");
    }else status.Text=UI.T("匹配数 ","Matches ")+matches.Count+UI.T("，参数未更新。","  parameters unchanged.");
    return;
   }
   grid.Rows.Clear();
   IProgress<int> progress=new Progress<int>(percent=>{
    if(!IsDisposed&&running!=null&&running.Token==token)status.Text=percent+"%";
   });
   var rows=await Task.Run(()=>{
    var hits=new List<object[]>();
    using(var sha=SHA256.Create()){
     for(int i=0;i<n;i++){
      token.ThrowIfCancellationRequested();
      if(i*100/n!=(i-1)*100/n)progress.Report(i*100/n);
      var when=time.AddSeconds(i);
      uint seed=direct?supplied:gen6?CtrTimeFinder.Seed6(when,t,o):CtrTimeFinder.Seed(sha,when,t,o);
      foreach(var row in new CtrTimeFinder(seed,gen6).Search(when,seed,a,b,g,m,token,minimum,maximum)){
       hits.Add(row);
       if(hits.Count==500)return hits;
      }
     }
    }
    return hits;
   });
   if(IsDisposed)return;
   foreach(var row in rows)grid.Rows.Add(row);
   if(rows.Count>0)grid.CurrentCell=grid.Rows[0].Cells[0];
   status.Text=rows.Count==500?UI.T("仅显示前 500 条。","Stopped at 500 results."):UI.T("结果数 ","Results ")+rows.Count;
  }catch(System.Net.Sockets.SocketException){if(!IsDisposed)status.Text=UI.T("请检查游戏版本，并在 Azahar 中启用 RPC。","Check your game version and enable RPC in Azahar.");}
  catch(OperationCanceledException){if(!IsDisposed)status.Text=UI.T("已取消","Cancelled");}
  catch(Exception ex){if(!IsDisposed)status.Text=ex.Message;}
  finally{
   running.Dispose();running=null;
   if(!IsDisposed){
    foreach(Control box in fields.Controls)box.Enabled=true;
    launch.Enabled=grid.CurrentRow!=null;calibrate.Enabled=!useSeed.Checked;live.Enabled=true;search.Text=UI.T("检索","Search");
   }
  }
 }
}
