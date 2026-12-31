using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Windows.Forms;
using System.Drawing;

// melonDS 1.1 Windows x64, ARMJIT_Memory.h and MemConstants.h.
// Only the main RAM mirror of the melonDS instance launched by this library.
internal sealed class PlatinumRam {
 [StructLayout(LayoutKind.Sequential)]
 struct Region {
  public IntPtr Start,Allocation;
  public uint Initial,Partition;
  public long Size;
  public uint State,Access,Type;
 }
 [DllImport("kernel32.dll")] static extern UIntPtr VirtualQueryEx(IntPtr handle,IntPtr at,out Region info,UIntPtr size);
 [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr handle,IntPtr at,[Out]byte[] bytes,UIntPtr length,out UIntPtr count);
 readonly Process child;
 IntPtr ram;
 readonly byte[] header=new byte[16];
 readonly string code;
 internal PlatinumRam(Process child,string code="CPUJ"){this.child=child;this.code=code;}
 internal bool Read(int offset,byte[] bytes){
  if(offset<0||offset>0x400000-bytes.Length||ram==IntPtr.Zero||child.HasExited)return false;
  UIntPtr count;
  return ReadProcessMemory(child.Handle,IntPtr.Add(ram,offset),bytes,(UIntPtr)bytes.Length,out count)&&count.ToUInt64()==(ulong)bytes.Length;
 }
 bool HasGame(){
  return Read(0x3ffe00,header)&&System.Text.Encoding.ASCII.GetString(header,12,4)==code;
 }
 internal bool Ready(){
  if(child.HasExited)return false;
  if(ram!=IntPtr.Zero&&HasGame())return true;
  long pos=0;
  Region r;
  while(VirtualQueryEx(child.Handle,new IntPtr(pos),out r,(UIntPtr)Marshal.SizeOf(typeof(Region)))!=UIntPtr.Zero){
   long next=r.Start.ToInt64()+r.Size;
   if(next<=pos)break;
   pos=next;
   if(r.Type!=0x40000||r.State!=0x1000||r.Size!=0x10dc000||r.Access!=4)continue;
   ram=r.Start;
   if(HasGame())return true;
  }
  ram=IntPtr.Zero;return false;
 }
 internal bool Snapshot(byte[] dst){
  return dst.Length==0x400000&&Ready()&&Read(0,dst)&&HasGame();
 }
}
internal abstract class DsTool:Form {
 internal Func<Process> Session;
 internal CheckBox Link;
 internal Pilot.TeamPanel Team;
 internal Action<bool> SetTeam;
 protected Rectangle previous;
 protected readonly Pilot.ToolGroup group=new Pilot.ToolGroup();
 [DllImport("user32.dll")]protected static extern bool IsIconic(IntPtr h);
 protected void Place(Process game,CheckBox follow,Form companion=null,bool arrange=true){
  if(game==null||game.HasExited)return;
  game.Refresh();
  group.Update(game.MainWindowHandle,this,companion,follow.Checked,arrange);
 }
}

// Compare stable command snapshots only. Never treat elapsed time as RNG calls.
internal sealed class CaptureStability {
 string candidate;
 int turn;
 ulong seed;
 public bool Ready(string id,int current,ulong state){
  bool ready=id!=null&&candidate==id&&turn==current&&seed==state;
  candidate=id;turn=current;seed=state;
  return ready;
 }
 public void Interrupt(){candidate=null;}
}

internal sealed class CaptureAdvances {
 string foe;
 int turn,delta=-1;
 ulong state;
 public void Reset(){foe=null;delta=-1;}
 public int Observe(string identity,int current,ulong seed,bool fifth){
  if(identity==null||foe!=identity||current<turn||current-turn>1)delta=-1;
  else if(current!=turn||seed!=state){
   ulong s=state;
   int n=0;
   while(s!=seed&&n<65536){
    s=fifth?DsTrainer.Next(s):Pilot.NextSeed((uint)s);
    n++;
   }
   delta=s==seed?n:-1;
  }
  state=seed;turn=current;foe=identity;
  return delta;
 }
}

internal sealed class CaptureHistory {
 string[] before;
 string foe;
 int turn;
 ulong seed;
 public void Reset(){before=null;}
 public string Compare(string identity,int current,ulong state,int delta,string[] rows,Func<int,string> name,Func<long,string> item){
  var old=before;
  if(old!=null&&foe==identity&&turn==current&&seed==state)return null;
  bool same=old!=null&&foe==identity&&identity!=null&&current>=turn&&current-turn<=1&&delta>=0;
  before=(string[])rows.Clone();foe=identity;turn=current;seed=state;
  if(!same)return "";
  var events=new System.Collections.Generic.List<string>();
  int a,b;
  if(int.TryParse(old[9].Split()[0],out a)&&int.TryParse(rows[9].Split()[0],out b)&&a>=0&&b>=0&&a!=b)
   events.Add(UI.T("换人 ","Switch ")+(a+1)+"→"+(b+1));
  var priorBag=old[9].Split();var nowBag=rows[9].Split();
  if(priorBag.Length>=3&&nowBag.Length>=3){
   for(int i=3;i+2<priorBag.Length;i+=3){
    int after=0;
    for(int j=3;j+2<nowBag.Length;j+=3)if(nowBag[j]==priorBag[i]){after=int.Parse(nowBag[j+1]);break;}
    int used=int.Parse(priorBag[i+1])-after;
    if(used>0)events.Add(item(int.Parse(priorBag[i]))+" −"+used);
   }
  }
  for(int i=2;i<=8;i++){
   var prev=old[i].Split();var next=rows[i].Split();
   if(prev.Length<20||next.Length<20||prev[1]!=next[1]||prev[0]!=next[0])continue;
   string who=i==8?UI.T("对手 ","Foe "):UI.T("队","P")+(i-1)+" ";
   for(int j=12;j<20;j+=2)
    if(prev[j]==next[j]&&next[j]!="0"&&int.Parse(prev[j+1])>int.Parse(next[j+1]))
     events.Add(who+name(int.Parse(next[j]))+" PP−"+(int.Parse(prev[j+1])-int.Parse(next[j+1])));
   int hp=int.Parse(next[10])-int.Parse(prev[10]);
   if(hp!=0)events.Add(who+"HP"+hp.ToString("+0;-0"));
  }
  return events.Count>0?String.Join(" – ",events):UI.T("未检测到换人或 PP、HP 变化","No switch, PP or HP change");
 }
}

// In Diamond and Pearl the bag can keep advancing the RNG. After pausing,
// require the exact next emulator tick and check the remaining RNG distance.
// A frame step never carries a key. Only the separate confirmation requests A.
internal sealed class CaptureSteps {
 public enum Result { Wait,Step,Hit,Stop }
 public readonly string Target;
 public int Remaining{get;private set;}
 ulong previous;
 uint seed;
 int idle,frames;
 DateTime deadline=DateTime.UtcNow.AddSeconds(2);
 public CaptureSteps(string target){Target=target;}
 public Result Poll(string target,ulong frame,uint state,int needed,bool hit){
  if(target==null||Target!=target||DateTime.UtcNow>deadline||needed<0||needed>1024||hit!=(needed==0))return Result.Stop;
  if(frame==0||frame==previous)return Result.Wait;
  if(frame>>48!=0x4454||++frames>4096)return Result.Stop;
  if(previous!=0){
   if(frame>>32!=previous>>32||(uint)frame!=unchecked((uint)previous+1)||needed>Remaining)return Result.Stop;
   if(needed==Remaining){if(++idle>24)return Result.Stop;}
   else idle=0;
   for(int n=needed;n<Remaining;n++)seed=Pilot.NextSeed(seed);
   if(seed!=state)return Result.Stop;
  }
  deadline=DateTime.UtcNow.AddSeconds(1);
  previous=frame;seed=state;Remaining=needed;
  return hit?Result.Hit:Result.Step;
 }
 public static ulong Cursor(MemoryMappedViewAccessor view){
  if(view==null||view.Capacity<8203*8||view.ReadUInt64(8200*8)!=0x43545031)return 0;
  ulong frame=view.ReadUInt64(8201*8);
  return frame>>48==0x4454&&frame==view.ReadUInt64(8)?frame:0;
 }
 public static bool Send(MemoryMappedViewAccessor view,ulong frame,bool confirm){
  if(frame==0||frame!=Cursor(view)||view.ReadUInt64(8202*8)!=0)return false;
  ulong ms=(ulong)(DateTime.UtcNow.Ticks/TimeSpan.TicksPerMillisecond-62135596800000L);
  view.Write(8202*8,((ms&0x7fffffffu)<<32)|(uint)frame|(confirm?1UL<<63:0));
  return true;
 }
}

internal sealed class CapturePanel:DsTool {
 readonly CaptureStability stable=new CaptureStability();
 readonly CaptureHistory history=new CaptureHistory();
 readonly Label route=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(38,64,100)};
 readonly ListView changes=new ListView{View=View.Details,FullRowSelect=true,ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Nonclickable,HideSelection=false};
 readonly Label changeTitle=new Label{Text=UI.T("本场 RNG 记录","Battle RNG log"),TextAlign=ContentAlignment.MiddleLeft};
 readonly Button finishSample=new Button{Text=UI.T("结束测量","Finish"),FlatStyle=FlatStyle.Flat,Enabled=false};
 bool manualSample;
 string sentBall;
 readonly ComboBox actionTag=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
 string previousSeed,captureLog,logError,lastSample,lastGap;
 int loggedChanges;
 void LogTitle(bool match){
  if(!Program.DebugMode){changeTitle.Text=match?UI.T("黄色 – 调用次数相同","Gold – Match"):UI.T("本场 RNG 记录","Battle RNG log");return;}
  changeTitle.Text=logError!=null?UI.T("日志写入失败","Log failed"):
   match?UI.T("黄色 – 调用次数相同","Gold – Match"):
   UI.T("RNG 记录 – ","RNG log – ")+loggedChanges;
  changeTitle.ForeColor=logError==null?Color.FromArgb(38,64,100):Color.Firebrick;
 }
 internal static void AppendCapture(string path,string[] fields){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string header=File.Exists(path)?"":"time\tevent\tfoe\tturn\tbefore\tafter\tadvances\taction\tball\tprediction\tneeded\toffset\toption\tbattle\tballs\r\n";
  string line=String.Join("\t",Array.ConvertAll(fields,v=>(v??"").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ')));
  File.AppendAllText(path,header+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+"\t"+line+"\r\n",new System.Text.UTF8Encoding(true));
 }
 void LogCapture(string kind,string identity,int turn,string state,string action,string[] snapshot){
  if(!Program.DebugMode)return;
  if(captureLog==null)captureLog=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",code,"capture-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+game.Id+".tsv");
  var ball=snapshot!=null&&snapshot.Length>4+selection?snapshot[4+selection].Split('|'):new string[0];
  var predictions=new System.Collections.Generic.List<string>();
  if(snapshot!=null)for(int i=4;i<snapshot.Length;i++){
   string[] fields=snapshot[i].Split('|');
   if(fields.Length>=4)predictions.Add(fields[0]+":"+fields[1]+":"+fields[3]);
  }
  try{
   AppendCapture(captureLog,new[]{kind,identity,turn>0?turn.ToString():"",kind=="change"?previousSeed:"",state,
    kind=="change"?measured.ToString():"",action,ball.Length>0?ball[0]:"",ball.Length>1?ball[1]:"",ball.Length>3?ball[3]:"",
    offset.Value.ToString(),option.Text,snapshot==null?"":snapshot[0],String.Join(",",predictions)});
   logError=null;
   if(kind=="change")loggedChanges++;
  }catch(IOException ex){logError=ex.Message;}
   catch(UnauthorizedAccessException ex){logError=ex.Message;}
  changeTitle.AccessibleDescription=logError??captureLog;
  LogTitle(false);
 }
 void Gap(string reason){
  stable.Interrupt();
  if(!Program.DebugMode||reason==lastGap)return;
  lastGap=reason;
  LogCapture("gap","",0,previousSeed,reason,null);
 }
 bool RecordChange(string identity,int turn,ulong state,string[] rows,string[] snapshot){
  lastGap=null;
  bool ready=stable.Ready(identity,turn,state);
  if(!ready&&!manualSample){
   if(!Program.DebugMode)return false;
   string signature=identity+" "+turn+" "+state;
   if(signature!=lastSample){
    LogCapture("sample",identity,turn,state.ToString(gen5?"X16":"X8"),"",snapshot);
    lastSample=signature;
   }
   return false;
  }
  measured=advances.Observe(identity,turn,state,gen5);
  var text=history.Compare(identity,turn,state,measured,rows,tracker.CaptureMove,tracker.Item);
  if(text==null&&manualSample){
   measured=0;text=UI.T("读数未变","Unchanged");
  }
  manualSample=false;
  if(text==null)return ready;
  string seedHex=state.ToString(gen5?"X16":"X8");
  if(text==""){
   lastTurn=turn;LogCapture("start",identity,turn,seedHex,"",snapshot);previousSeed=seedHex;
   changes.Items.Clear();actionTag.SelectedIndex=0;sentBall=null;return ready;
  }
  if(sentBall!=null){
   text=UI.T("投球按键 – ","Throw input – ")+sentBall+" – "+text;
   sentBall=null;
  }else if(actionTag.SelectedIndex>0)text=actionTag.Text+" – "+text;
  actionTag.SelectedIndex=0;
  LogCapture("change",identity,turn,seedHex,text,snapshot);previousSeed=seedHex;
  var item=new ListViewItem(new[]{"T"+turn,"+"+measured,text}){ToolTipText=text,Tag=measured};
  item.Name=turn==lastTurn?"0":"1";
  lastTurn=turn;
  changes.Items.Insert(0,item);
  if(changes.Items.Count>128)changes.Items.RemoveAt(128);
  changes.EnsureVisible(0);
  return ready;
 }
 int lastTurn;
 internal static string Plan(string map,ListView.ListViewItemCollection samples){
  if(map.Length!=256&&map.Length!=1024)return null;
  var paths=new System.Collections.Generic.Dictionary<int,string>();
  paths[0]="";
  for(int step=1;step<=3;step++){
   var next=new System.Collections.Generic.Dictionary<int,string>();
   foreach(var prior in paths)foreach(ListViewItem sample in samples){
    int delta=(int)sample.Tag;
    int total=(prior.Key%1025)+delta;
    if(delta<1||total>1024)continue;
    string action=sample.SubItems[2].Text.Replace(" \u00b7 "," – ");
    if(action.Contains("对手 HP-")||action.StartsWith("对手 ")||action.StartsWith("Foe ")||action.Contains("Foe HP-")||action.StartsWith("未检测")||action.StartsWith("No switch"))continue;
    if(action.Contains("HP-")&&!action.Contains("PP−")||action.Split('–')[0].Contains("HP-"))continue;
    int turns=prior.Key/1025+(sample.Name=="1"?1:0);
    int key=turns*1025+total;
    if(next.ContainsKey(key))continue;
    string path=prior.Value+(step==1?"":" → ")+action.Replace("投球按键 – ","投 ").Replace("Throw input – ","Throw ").Replace("标记 – ","").Replace("Tag – ","").Split('–')[0].Trim()+" +"+delta;
    next[key]=path;
    int index=(map.Length==256?0:turns*256)+(total-1)/4;
    int hits="0123456789ABCDEF".IndexOf(map[index]);
    if(hits>=0&&(hits&(1<<((total-1)%4)))!=0)return path;
   }
   paths=next;
  }
  return null;
 }
 void MarkDistance(int distance){
  bool matched=false;
  foreach(ListViewItem item in changes.Items){
   bool same=distance>0&&distance<=1024&&(int)item.Tag==distance;
   if(same)matched=true;
   item.BackColor=same?Color.FromArgb(255,238,191):Color.White;
  }
  LogTitle(matched);
 }
 readonly CaptureAdvances advances=new CaptureAdvances();
 readonly Label readings=new Label{TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(54,72,94)};
 int measured=-1;
 [DllImport("pilot_desktop.dll")] static extern int loadCapture(byte[] src,int size);
 [DllImport("pilot_desktop.dll")] static extern IntPtr predictCapture(byte[] bytes,int len,int ball,int offset,int power,int dpSkip);
 [DllImport("pilot_desktop.dll")] static extern void endCapture();
 readonly Timer tick=new Timer{Interval=150};
 readonly byte[] ram=new byte[4194304];
 readonly Label title=new Label(),seed=new Label(),detail=new Label();
 readonly NumericUpDown offset=new NumericUpDown{Minimum=-4,Maximum=255};
 readonly DataGridView table=new DataGridView();
 readonly PlatinumRam reader;
 readonly PartyReader party;
 readonly Pilot.TeamPanel tracker;
 readonly string code;
 readonly bool dp,gen5;
 readonly ComboBox option=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
 readonly Label mode=new Label(),trainer=new Label();
 readonly Button confirm=new Button{Text=UI.T("确认投球","Confirm throw"),FlatStyle=FlatStyle.Flat,Enabled=false,Cursor=Cursors.Hand};
 readonly string settings;
 bool safari,writing;
 string[] members;
 string expected;
 DateTime sent;
 int previousCount;
 readonly Keys keyA;
 bool pending;
 string verified;
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int msg,IntPtr key,IntPtr flags);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code,uint type);
 readonly Form tools;
 readonly Pilot.StepRail steps;
 readonly Button showTeam=new Button{Text=UI.T("队伍","Party"),FlatStyle=FlatStyle.Flat};
 internal void ToggleTeam(bool visible){
  tracker.Visible=visible;showTeam.Visible=!visible;
  MinimumSize=new Size(444,440);
  Reflow();previous=Rectangle.Empty;
 }
 readonly Process game;
 string last,lastFoe;
 bool sampled;
 int commandTurn,throwTurn;
 bool docking=true;
 readonly Label caption=new Label{Text=UI.T("偏移值","Offset")};
 readonly string[] names={UI.T("精灵球","Poké Ball"),UI.T("超级球","Great Ball"),UI.T("高级球","Ultra Ball"),UI.T("先机球","Quick Ball"),UI.T("计时球","Timer Ball"),UI.T("捕网球","Net Ball"),UI.T("巢穴球","Nest Ball"),UI.T("重复球","Repeat Ball"),UI.T("黑暗球 – 夜间或洞穴","Dusk – night/cave"),UI.T("潜水球 – 水上或钓鱼","Dive – water"),
  UI.T("黑暗球 – 其他","Dusk – other"),UI.T("潜水球 – 其他","Dive – other"),UI.T("豪华球","Luxury"),UI.T("纪念球","Premier"),UI.T("治愈球","Heal"),UI.T("大师球","Master"),
  UI.T("友友球","Friend"),UI.T("速度球 – 种速<100","Fast – base <100"),UI.T("速度球 – 种速≥100","Fast – base ≥100"),
  UI.T("等级球 – ×1","Level – ×1"),UI.T("等级球 – ×2","Level – ×2"),UI.T("等级球 – ×4","Level – ×4"),UI.T("等级球 – ×8","Level – ×8"),
  UI.T("诱饵球 – 非钓鱼","Lure – other"),UI.T("诱饵球 – 钓鱼","Lure – fishing"),UI.T("沉重球","Heavy"),UI.T("甜蜜球 – 其他","Love – other"),UI.T("甜蜜球 – 同种异性","Love – pair"),UI.T("月亮球 – 其他","Moon – other"),UI.T("月亮球 – 月之石家族","Moon – family")};
 int selection;
 // The two Dusk and Dive rows share item IDs but retain separate field conditions.
 static readonly int[] ballItems={4,3,2,15,10,6,8,9,13,7,13,7,11,12,14,1,
  497,492,492,493,493,493,493,494,494,495,496,496,498,498};
 internal string Channel;
 readonly Button advance=new Button{Text=UI.T("自动过帧","Advance"),FlatStyle=FlatStyle.Flat,Enabled=false};
 readonly Library.AutoSound sound=new Library.AutoSound();
 MemoryMappedViewAccessor frames;
 CaptureSteps aim;
 string target;
 int needed;
 uint menuSeed;
 bool advanceHit;
 readonly CheckBox follow=new CheckBox{Text=UI.T("跟随窗口","Follow window"),Checked=true,AutoSize=true};
 internal CapturePanel(Process game,Icon icon,string id){
  this.game=game;keyA=Pilot.SharedMap()[0];code=id;reader=new PlatinumRam(game,id);
  party=new PartyReader(id);tracker=new Pilot.TeamPanel(id);
  dp=id.StartsWith("ADA")||id.StartsWith("APA");gen5=id.StartsWith("IR");
  settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","offsets",code+"-catch.txt");
  if(dp)option.Items.AddRange(new object[]{81,95});
  if(gen5)option.Items.AddRange(new object[]{0,1,2,3});
  if(dp||gen5)option.SelectedIndex=0;
  mode.Text=dp?UI.T("基础偏移值","Base skip"):UI.T("捕获之力","Capture Power");
  mode.Visible=option.Visible=dp||gen5;
  offset.Minimum=dp?-81:gen5?0:-4;
  if(File.Exists(settings)){
   var v=File.ReadAllText(settings).Split(',');
   int n;
   if(v.Length==2&&int.TryParse(v[0],out n)&&n>=0&&n<option.Items.Count)option.SelectedIndex=n;
   if(dp)offset.Minimum=-(int)option.SelectedItem;
   if(v.Length==2&&int.TryParse(v[1],out n)&&n>=offset.Minimum&&n<=offset.Maximum)offset.Value=n;
  }
  option.SelectedIndexChanged+=(o,e)=>{if(dp)offset.Minimum=-(int)option.SelectedItem;SaveSettings();};
  offset.ValueChanged+=(o,e)=>SaveSettings();
  confirm.Click+=(o,e)=>ConfirmThrow();
  var src=File.ReadAllBytes(Pilot.Resource(@"scripts\capture\capture.lua"));
  if(loadCapture(src,src.Length)==0)throw new InvalidDataException(UI.T("捕捉脚本加载失败。","Capture script failed"));
  Text=Library.GameName(code.Substring(0,3))+UI.T("捕捉乱数"," Capture RNG");Icon=icon;
  Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
  ForeColor=Color.FromArgb(22,48,65);ClientSize=new Size(442,709);
  MinimumSize=new Size(444,340);
  follow.SetBounds(298,15,100,26);
  follow.CheckedChanged+=(o,e)=>{docking=follow.Checked;previous=Rectangle.Empty;};
  Controls.Add(follow);
  title.Font=new Font(Font.FontFamily,10,FontStyle.Bold);
  title.Text=UI.T("正在连接 melonDS","Connecting to melonDS");title.SetBounds(16,15,280,32);
  seed.SetBounds(16,53,240,26);seed.Text=code;
  caption.SetBounds(264,53,48,25);
  offset.SetBounds(312,49,76,30);
  table.SetBounds(15,91,375,337);
  table.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom;
  table.AllowUserToAddRows=table.AllowUserToDeleteRows=table.AllowUserToResizeRows=false;
  table.ReadOnly=true;table.RowHeadersVisible=false;table.MultiSelect=false;
  table.BackgroundColor=Color.White;table.BorderStyle=BorderStyle.None;
  table.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
  table.GridColor=Color.FromArgb(228,235,238);
  table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
  table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
  table.DefaultCellStyle.SelectionBackColor=UI.Primary;
  table.EnableHeadersVisualStyles=false;
  table.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(240,243,246);
  table.ColumnHeadersDefaultCellStyle.SelectionBackColor=table.ColumnHeadersDefaultCellStyle.BackColor;
  table.DefaultCellStyle.SelectionForeColor=Color.White;
  table.ColumnHeadersHeight=32;table.RowTemplate.Height=30;
  table.Resize+=(o,e)=>{
   int size=Math.Max(Font.Height+10,Math.Min(36,(table.Height-32)/10));
   foreach(DataGridViewRow row in table.Rows)row.Height=size;
  };
  foreach(string s in new[]{UI.T("精灵球","Poké Ball"),UI.T("当前预测","Now"),UI.T("RNG 调用次数","RNG calls"),UI.T("判定阈值","Threshold")})table.Columns.Add(s,s);
  foreach(DataGridViewColumn c in table.Columns)c.SortMode=DataGridViewColumnSortMode.Programmatic;
  table.Columns[2].DefaultCellStyle.NullValue="—";
  table.Columns[2].HeaderCell.ToolTipText=UI.T("假设 HP、状态和球效果不变。单位为 RNG 调用次数，不能按等待帧数操作。","RNG calls, not elapsed frames. Assumes unchanged HP, status and ball effects.");
  table.CellFormatting+=(o,e)=>{
   if(e.ColumnIndex!=2||!(e.Value is int))return;
   int stepsNeeded=(int)e.Value;
   e.Value=stepsNeeded>1024?">1024":stepsNeeded==0?UI.T("当前","Now"):"+"+stepsNeeded;
   e.FormattingApplied=true;
  };
  table.ColumnHeaderMouseClick+=(o,e)=>SortResults(e.ColumnIndex);
  table.Columns[0].HeaderCell.ToolTipText=UI.T("请选择符合场景的球种。狩猎球限狩猎区，竞赛球限捕虫大赛，公园球限伙伴公园，贵重球和梦境球不用于普通野生单打。","Choose the applicable condition. Safari, Sport, Park, Cherish and Dream Balls are outside normal wild singles.");
  table.Columns[0].FillWeight=190;
  table.Columns[0].MinimumWidth=155;
  table.Columns[1].MinimumWidth=76;
  table.Columns[2].MinimumWidth=74;
  table.Columns[3].MinimumWidth=76;
  for(int i=0;i<(code.StartsWith("IP")?names.Length:16);i++){
   int n=i;
   table.Rows.Add(names[i],"—","—","—");table.Rows[i].Tag=i;
  }
  table.SelectionChanged+=(o,e)=>{if(!writing&&table.CurrentCell!=null&&table.CurrentRow!=null&&table.CurrentRow.Tag!=null){selection=(int)table.CurrentRow.Tag;last=null;confirm.Enabled=false;}};
  changes.Columns.Add(UI.T("回合","Turn"),52);
  changes.Columns.Add("RNG",65);
  changes.Columns.Add(UI.T("观测变化（含对手行动）","Changes incl. foe"),240);
  actionTag.Items.AddRange(UI.T("下次操作 – 自动记录|标记 – 手动投球|标记 – 攻击|标记 – 变化招式|标记 – 使用回复道具|标记 – 打开背包|标记 – 切换菜单|标记 – 等待","Next action – Auto|Tag – Manual throw|Tag – Attack|Tag – Status move|Tag – Healing item|Tag – Bag|Tag – Menu|Tag – Wait").Split('|'));
  actionTag.SelectedIndex=0;
  actionTag.SelectedIndexChanged+=(o,e)=>finishSample.Enabled=actionTag.SelectedIndex>0&&!pending;
  finishSample.Click+=(o,e)=>{
   if(actionTag.SelectedIndex<=0||pending)return;
   manualSample=true;last=null;RefreshBattle();manualSample=false;
  };
  Controls.AddRange(new Control[]{title,seed,caption,offset,table,option,mode,trainer,changeTitle,changes,actionTag,finishSample,route});
  ResultExport.Attach(table);
  tools=new Form{Text=UI.T("脚本与自动化","Automation"),Icon=Icon,Font=Font,BackColor=Color.White,ShowInTaskbar=false,ClientSize=new Size(328,500)};
  tools.MinimumSize=tools.Size;
  steps=new Pilot.StepRail(tools,code,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
  steps.SetStepBounds(14,300);
  steps.Describe(()=>title.Text,()=>steps.Index==1?detail.Text:UI.T("在野生战斗中选好球，等待投球指令。","Select a ball in the wild battle and wait for the throw prompt."),()=>steps.Index==2?detail.Text:UI.T("投球后核对队伍和捕捉结果。","Check the party and capture result after the throw."));
  tools.Controls.AddRange(new Control[]{detail,confirm,tracker,showTeam});
  detail.SetBounds(16,61,296,113);detail.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
  tools.Controls.Add(readings);readings.SetBounds(16,129,296,52);readings.Anchor=detail.Anchor;
  detail.Height=61;
  offset.ValueChanged+=(o,e)=>UpdateReadings();UpdateReadings();
  steps.ParametersAt(124);
  confirm.SetBounds(16,190,296,42);confirm.Anchor=detail.Anchor;
  tracker.Dock=DockStyle.Bottom;tracker.Height=234;
  showTeam.SetBounds(16,196,120,32);
  if(dp){
   tools.Controls.Add(advance);
   advance.Click+=(o,e)=>ToggleAdvance();
   steps.PinActions(confirm,advance,showTeam);
  }else steps.PinActions(confirm);
  Shown+=(o,e)=>tools.Show(this);
  tools.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;BeginInvoke(new Action(Close));}};
  showTeam.Click+=(o,e)=>ToggleTeam(true);tracker.ClosePanel=()=>ToggleTeam(false);
  Resize+=(o,e)=>Reflow();
  Session=()=>game;Team=tracker;Link=follow;SetTeam=ToggleTeam;
  Shown+=(o,e)=>ToggleTeam(true);
  if(Program.DebugMode){
   changeTitle.Cursor=Cursors.Hand;
  changeTitle.Font=new Font(changeTitle.Font,FontStyle.Underline);
  changeTitle.Click+=(o,e)=>{
   if(logError!=null){MessageBox.Show(this,logError);return;}
   if(File.Exists(captureLog))Process.Start("explorer.exe","/select,\""+captureLog+"\"");
  };
   LogCapture("open","",0,"","",null);
  }
  tick.Tick+=(o,e)=>RefreshBattle();tick.Start();
  FormClosed+=(o,e)=>{tick.Dispose();endCapture();};
  Disposed+=(o,e)=>{CancelStep();sound.Dispose();if(frames!=null)frames.Dispose();};
 }
 bool ConnectFrames(){
  if(frames==null&&game!=null&&!game.HasExited){
   try{
    using(var map=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+game.Id,MemoryMappedFileRights.ReadWrite))
     frames=map.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite);
   }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }
  return frames!=null&&frames.Capacity>=8203*8&&frames.ReadUInt64(8200*8)==0x43545031;
 }
 void CancelStep(){
  if(aim!=null&&frames!=null)frames.Write(8202*8,0UL);
  aim=null;
 }
 void EndAdvance(bool hit){
  CancelStep();
  table.Enabled=offset.Enabled=option.Enabled=true;
  advance.Text=UI.T("自动过帧","Advance");
  advance.Enabled=false;tick.Interval=125;last=null;
  if(hit){
   sound.Hit(this,code,null);
   detail.Text=UI.T("已暂停，请核对球种后确认投球。","Paused. Check the ball before confirming.");
  }else{
   sound.Dispose();
   detail.Text=UI.T("过帧已停止，请核对投球画面。","Stopped. Check the throw prompt.");
  }
 }
 void ToggleAdvance(){
  if(aim!=null){EndAdvance(false);return;}
  if(!dp||pending||last==null||target==null||needed<1||needed>1024)return;
  if(!ConnectFrames()||String.IsNullOrEmpty(Channel)){
   detail.Text=UI.T("请更新 melonDS","Update melonDS.");return;
  }
  try{
   if(CaptureSteps.Cursor(frames)==0)File.WriteAllText(Channel+".pause","1");
  }catch(IOException){return;}catch(UnauthorizedAccessException){return;}
  aim=new CaptureSteps(target);
  advance.Text=UI.T("停止","Stop");
  table.Enabled=offset.Enabled=option.Enabled=actionTag.Enabled=finishSample.Enabled=confirm.Enabled=false;
  tick.Interval=20;
  sound.Start(this,game);
 }
 void ContinueAdvance(ulong frame){
  if(aim==null)return;
  var result=aim.Poll(target,frame,menuSeed,needed,advanceHit);
  if(result==CaptureSteps.Result.Step){
   detail.Text=UI.T("距离目标还需 ","Remaining RNG calls  ")+needed+UI.T(" 次 RNG 调用","");
   if(!CaptureSteps.Send(frames,frame,false))EndAdvance(false);
  }else if(result!=CaptureSteps.Result.Wait)EndAdvance(result==CaptureSteps.Result.Hit);
 }
 void SaveSettings(){
  last=null;confirm.Enabled=false;
  try{Directory.CreateDirectory(Path.GetDirectoryName(settings));File.WriteAllText(settings,option.SelectedIndex+","+offset.Value);}
  catch(IOException e){detail.Text=e.Message;}
 }
 void SortResults(int c){
  if(c<0||safari||pending)return;
  var head=table.Columns[c].HeaderCell;
  bool asc=head.SortGlyphDirection!=SortOrder.Ascending;
  foreach(DataGridViewColumn col in table.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
  int n=selection;writing=true;
  try{
   table.Sort(table.Columns[c],asc?System.ComponentModel.ListSortDirection.Ascending:System.ComponentModel.ListSortDirection.Descending);
   foreach(DataGridViewRow r in table.Rows)if((int)r.Tag==n)table.CurrentCell=r.Cells[0];
  }finally{writing=false;}
 }
 void Reflow(){
  int w=ClientSize.Width,h=ClientSize.Height;

  follow.Location=new Point(w-122,11);title.AutoEllipsis=true;title.SetBounds(14,10,w-139,26);
  seed.SetBounds(14,40,w-157,24);
  caption.SetBounds(w-139,40,56,24);offset.SetBounds(w-82,37,69,27);
  int y=70;
  if(dp||gen5){
   mode.SetBounds(14,y+2,119,24);option.SetBounds(134,y,74,27);trainer.SetBounds(217,y+2,w-225,24);
  }else trainer.SetBounds(14,y+2,w-25,24);
  int logHeight=Math.Max(94,Math.Min(200,h-480));
  int logTop=h-logHeight-14;
  table.SetBounds(14,106,w-28,logTop-188);
  route.SetBounds(14,logTop-79,w-28,40);
  changeTitle.SetBounds(14,logTop-36,w-284,30);
  actionTag.SetBounds(w-270,logTop-34,166,28);
  finishSample.SetBounds(w-98,logTop-36,84,30);
  changes.SetBounds(14,logTop,w-28,logHeight);
  changes.Columns[2].Width=Math.Max(120,changes.ClientSize.Width-140);
  last=null;
 }
 string Predict(){
  return Marshal.PtrToStringAnsi(predictCapture(ram,ram.Length,selection+1,(int)offset.Value,gen5?option.SelectedIndex:0,dp?(int)option.SelectedItem:0));
 }
 static string Person(string line){
  var fields=line.Split();
  return fields.Length<2?null:fields[0]+" "+fields[1];
 }
 int PartyCount(){
  int n=0;for(int i=2;i<=7;i++)if(Person(members[i])!=null)n++;
  return n;
 }
 async void ConfirmThrow(){
  if(!confirm.Enabled||pending||aim!=null||game.HasExited||last==null)return;
  confirm.Enabled=false;
  ulong paused=ConnectFrames()?CaptureSteps.Cursor(frames):0;
  game.Refresh();
  var h=game.MainWindowHandle;
  if(h==IntPtr.Zero||IsIconic(h)||!SetForegroundWindow(h)||GetForegroundWindow()!=h||
     !reader.Snapshot(ram)||Predict()!=last){
   last=null;detail.Text=UI.T("战斗状态已变，请重新选择。","Battle state changed.");return;
  }
  members=party.Nds(ram);previousCount=PartyCount();expected=Person(members[8]);
  if((!dp&&!sampled)||expected==null||expected!=lastFoe||commandTurn<1){
   last=null;detail.Text=UI.T("对手已变，请重新核对。","Check the new opponent.");return;
  }
  int scan=1|((int)MapVirtualKey((uint)keyA,0)<<16);
  if(game.HasExited||game.MainWindowHandle!=h||GetForegroundWindow()!=h||
     (paused!=0?!CaptureSteps.Send(frames,paused,true):!PostMessage(h,0x100,(IntPtr)keyA,(IntPtr)scan))){
   detail.Text=UI.T("按键发送失败","Key unavailable");last=null;return;
  }
  sentBall=safari?UI.T("狩猎球","Safari Ball"):names[selection];
  pending=true;verified=null;sent=DateTime.UtcNow;throwTurn=commandTurn;
  string[] throwSnapshot=last.Split('\n');
  if(paused!=0){
   LogCapture("input",expected,0,throwSnapshot[1].Split(' ')[0],"A",throwSnapshot);
   return;
  }
  try{await System.Threading.Tasks.Task.Delay(52);}
  finally{
   if(!game.HasExited)PostMessage(h,0x101,(IntPtr)keyA,new IntPtr(unchecked(scan|(int)0xc0000000)));
   if(!IsDisposed)LogCapture("input",expected,0,throwSnapshot[1].Split(' ')[0],"A",throwSnapshot);
  }
 }
 static bool Hit(string value){return value=="HIT"||value=="AUTO"||value=="C-HIT";}
 static string Result(string value){
  if(value=="—")return value;
  if(value=="C-HIT")return UI.T("会心捕获","Critical catch");
  if(value=="C-X1")return UI.T("会心挣脱","Critical miss");
  if(value=="AUTO")return UI.T("必定捕获","Certain");
  if(Hit(value))return UI.T("可捕获","Catch");
  return UI.T("挣脱 ","Miss ")+value.Substring(1);
 }
 static string Explain(string line){
  if(UI.English)return line;
  return line.Replace("Next hit: ","下次命中 ").Replace(" RNG calls"," 次 RNG 调用")
    .Replace("Hit from this command menu","此回合可捕获").Replace("Hit on Use at this offset","此偏移值可捕获")
    .Replace("Guaranteed by catch value","必定捕获").Replace("Entry ","重新进场 ");
 }
 void UpdateReadings(){
  readings.Text=seed.Text+"\n"+UI.T("偏移值  ","Offset  ")+offset.Value+
   UI.T("     RNG 调用次数  ","     RNG calls  ")+(measured<0?"—":"+"+measured);
 }
 void RefreshBattle(){
  if(game.HasExited){Close();return;}
  Place(game,follow,tools,docking);
  ulong frame=CaptureSteps.Cursor(frames);
  string[] battleRows=null;
  string result="connecting";
  if(reader.Snapshot(ram)){
   tick.Interval=aim==null?125:20;
   members=party.Nds(ram);
   battleRows=party.NdsPanel(ram,members);
   if(tracker.Visible)tracker.UpdateNdsTeam(battleRows,game);
   uint ids;
   trainer.Text=uint.TryParse(members[1],out ids)&&ids!=0?String.Format("TID {0:D5}   SID {1:D5}",ids&65535,ids>>16):code;
   result=Predict();
  }else{
   tick.Interval=900;tracker.UpdateNdsTeam(PartyReader.Empty(),game);trainer.Text=code;
  }
  if(aim!=null&&frame!=0&&CaptureSteps.Cursor(frames)!=frame){EndAdvance(false);return;}
  ApplyPrediction(result,battleRows);
  ContinueAdvance(frame);
 }
 void VerifyThrow(bool connected){
  bool found=false;
  if(connected&&expected!=null&&previousCount>0&&PartyCount()>previousCount)
   for(int j=2;j<=7;j++)if(Person(members[j])==expected)found=true;
  if(!found&&connected&&CaptureSteps.Cursor(frames)!=0){sent=DateTime.UtcNow;return;}
  if(!found&&DateTime.UtcNow-sent<=TimeSpan.FromSeconds(35))return;
  LogCapture(found?"caught":"unverified",expected,0,"","",null);
  pending=false;last=null;
  verified=found?UI.T("捕捉成功，已核对队伍 PID","Party PID verified"):UI.T("未能核对队伍，请检查游戏结果","Check the outcome in game");
 }
 // HGSS compares floor(ally / 2) and floor(ally / 4) strictly against the foe.
 int LevelRows(string header){
  int start=header.IndexOf("Lv."),level;
  if(start<0||!int.TryParse(header.Substring(start+3).Split(' ')[0],out level)||level<1||level>100)return -1;
  int[] bounds={1,level+1,2*(level+1),4*(level+1),101};
  int lastPossible=19;
  for(int i=0;i<4;i++){
   int lo=bounds[i],hi=Math.Min(100,bounds[i+1]-1);
   if(lo<=100)lastPossible=19+i;
   names[19+i]=UI.T("等级球 – 我方 ","Level – Ally ")+(lo>100?"—":lo==hi?lo.ToString():lo+"–"+hi);
  }
  return lastPossible;
 }
 void ApplyPrediction(string result,string[] battleRows){
  if(pending)VerifyThrow(battleRows!=null);
  // A repeated command snapshot is the confirmation sample. Coalesce paints
  // only after recording it. Identical Lua predictions can belong to different PIDs.
  string foe=battleRows==null?null:Person(members[8]);
  if(foe!=null&&battleRows[8]!="-"&&Person(battleRows[8])!=foe)foe=null;
  if(last==result&&lastFoe==foe&&sampled&&!pending&&!manualSample)return;
  last=result;lastFoe=foe;
  string[] lines=result.Split('\n');
  bool valid=lines.Length==table.Rows.Count+4||lines.Length==5&&lines[4].StartsWith("Safari|");
  safari=valid&&lines.Length==5;
  if(safari)selection=0;
  int lastLevel=valid&&!safari&&code.StartsWith("IP")?LevelRows(lines[0]):22;
  bool identityOk=valid&&foe!=null&&lines[0].StartsWith("#"+int.Parse(foe.Split()[0]).ToString("D3")+" ");
  sampled=false;
  if(identityOk){
   ulong state;
   if(int.TryParse(lines[0].Substring(lines[0].LastIndexOf('T')+1),out commandTurn)&&
      ulong.TryParse(lines[1].Split(' ')[0],System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out state)){
    sampled=RecordChange(foe,commandTurn,state,battleRows,lines);
    if(pending&&(sampled||dp)&&foe==expected&&commandTurn>throwTurn){
     LogCapture("still-wild",expected,commandTurn,lines[1].Split(' ')[0],"",lines);
     pending=false;
    }
   }else{identityOk=false;Gap("parse");}
  }else{
   // Interrupt the pair, keeping the last stable baseline across menu changes.
   Gap(valid?"identity":result.StartsWith("#")?"invalid rows "+lines.Length:result);
   if(result!="busy"&&result!="bag")measured=-1;
   sampled=!valid;
  }
  // In Diamond/Pearl the menu itself advances the RNG. Recheck at input
  // time rather than requiring an idle state that only occurs while paused.
  bool ready=identityOk&&(sampled||dp);
  finishSample.Enabled=identityOk&&!pending&&aim==null&&actionTag.SelectedIndex>0;
  actionTag.Enabled=identityOk&&!pending&&aim==null;
  title.Text=valid?lines[0]:result=="waiting"?UI.T("等待野生宝可梦出现","Waiting for wild encounter"):result=="busy"?UI.T("等待战斗指令","Waiting for command"):
   result=="bag"?UI.T("请在背包中选择精灵球","Select a ball in the bag"):
   result=="unsupported"?UI.T("当前战斗无法投球","Unsupported battle"):result=="connecting"?UI.T("等待游戏启动","Waiting for game"):UI.T("无法计算","Unavailable");
  seed.Text=valid?"Seed  "+lines[1]:result=="connecting"||members==null||members[0]==""?code:"Seed  "+members[0];
  UpdateReadings();
  if(valid&&!pending)verified=null;
  steps.Index=pending||verified!=null?2:valid?1:0;
  detail.Text=pending?(CaptureSteps.Cursor(frames)!=0?UI.T("已按 A，解除暂停后核对结果","A pressed. Resume to check the result."):UI.T("已按 A，等待核对队伍","A pressed. Checking party")):verified??(valid&&!identityOk?UI.T("等待核对野生宝可梦","Waiting for the wild Pokémon"):valid?Explain(lines[2])+"\n"+Explain(lines[3]):
   result.StartsWith("Lua:")?result:result=="bag"?UI.T("停在使用精灵球前","Wait at Use"):UI.T("进入战斗后，在背包中选好精灵球","Choose a ball in the Bag."));
  confirm.Enabled=false;
  route.Text="";route.AccessibleDescription="";
  target=null;
  bool menuMatches=false;
  if(ready&&!pending){
   string[] selected=lines[selection+4].Split('|');
   if(safari)detail.Text=UI.T("请在游戏中确认狩猎球。","Confirm the Safari Ball in game.");
   else if(selection>=19&&selection<=22&&selection>lastLevel)
    detail.Text=UI.T("请按我方等级选择等级球。","Select the Level Ball row for your Pokémon's level.");
   else{
    int item;
    if(selected.Length<7||!int.TryParse(selected[6],out item)||item<0)
     detail.Text=UI.T("此版本还不能核对球种，请在游戏中确认。","Confirm in game. Ball check unavailable.");
    else if(item==0)
     detail.Text=UI.T("请选好精灵球，把光标停在「使用」。","Choose a ball and highlight Use.");
    else if(item!=ballItems[selection])
     detail.Text=UI.T("游戏中选的是","")+tracker.Item(item)+UI.T("，请核对球种。"," is selected in game. Check the ball.");
    else menuMatches=true;
   }
   if(dp&&!safari&&menuMatches&&int.TryParse(selected[3],out needed)&&
      uint.TryParse(lines[1].Split(' ')[0],System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture,out menuSeed)){
    target=foe+"|"+lines[0]+"|"+selected[0]+"|"+selected[2]+"|"+lines[1].Substring(8);
    advanceHit=Hit(selected[1]);
   }
   string plan=selected.Length>4?Plan(selected[4],changes.Items):null;
   string usage=selected.Length>5?UI.T(" – 捕捉判定消耗 "," – Catch check uses ")+selected[5]+UI.T(" 次 RNG"," RNG calls"):"";
   route.Text=(safari?UI.T("狩猎球","Safari"):names[selection])+usage+"\n"+
    (Hit(selected[1])?UI.T("当前预测命中，请核对球种和条件","Hit now. Check ball and conditions"):
     plan!=null?UI.T("试行，每步复核 ","Trial, recheck each step ")+plan+" → "+names[selection]:
     UI.T("暂无匹配路线，先记录操作","No matching route. Measure actions first."));
   route.AccessibleDescription=route.Text;
  }
  advance.Enabled=aim!=null||target!=null&&needed>0&&needed<=1024;
  writing=true;
  try{
   foreach(DataGridViewRow row in table.Rows){
    int i=(int)row.Tag;
    bool show=valid&&(!safari||i==0);
    var parts=show?lines[i+4].Split('|'):null;
    string pred=show?parts[1]:"—";
    bool hit=Hit(pred);
    if(selection==i&&hit&&ready&&menuMatches&&aim==null&&!pending&&parts.Length>3&&parts[3]=="0"){
     confirm.Enabled=true;
     confirm.Text=UI.T("确认投球","Confirm throw");
    }
    row.Cells[0].Value=safari?(i==0?UI.T("狩猎球","Safari Ball"):""):names[i];
    row.Cells[1].Value=Result(pred);
    int delta;
    row.Cells[2].Value=show&&parts.Length>3&&int.TryParse(parts[3],out delta)?(object)delta:null;
    if(i==selection)MarkDistance(row.Cells[2].Value is int?(int)row.Cells[2].Value:-1);
    row.Cells[3].Value=show?(object)int.Parse(parts[2]):"—";
    row.DefaultCellStyle.BackColor=hit?Color.FromArgb(210,248,231):Color.White;
    if(safari&&i==0&&table.CurrentRow!=row)table.CurrentCell=row.Cells[0];
   }
  }finally{writing=false;}
 }

}
public sealed partial class Library {
 Process nds;
 CapturePanel panel;
 Pilot.DsIds dsIds;
 internal string DsChannel;
 void WatchDsMenu(Process game,string channel,string folder,string rom,FileStream guard){
  var watch=new System.Windows.Forms.Timer{Interval=120};
  bool? show=null,snap=null;
  string lastFlags=null;
  DsTool current=null;
  Form floating=null;
  var standalone=new Pilot.ToolGroup();
  var memory=new PlatinumRam(game,codes[rom]);
  var party=new PartyReader(codes[rom]);
  var buffer=new byte[0x400000];
  Pilot.TeamPanel team=null;
  DateTime refresh=DateTime.MinValue;
  watch.Tick+=(o,e)=>{
   if(game.HasExited||game!=nds||IsDisposed){
    watch.Dispose();guard.Dispose();if(DsChannel==channel)DsChannel=null;
    if(floating!=null)floating.Dispose();
    try{foreach(string ext in new[]{".prefs",".sample",".screen",".pause"})File.Delete(channel+ext);}catch(IOException){}
    try{File.Delete(channel);File.Delete(channel+".mac");File.Delete(channel+".boot");}catch(IOException){}
    return;
   }
   DsTool visible=null;
   foreach(Form window in Application.OpenForms){
    var tool=window as DsTool;
    if(tool!=null&&tool.Visible&&tool.Session!=null&&tool.Session()==game){visible=tool;break;}
   }
   if(visible!=current){
    current=visible;
    if(current!=null){
     if(floating!=null)floating.Hide();
     if(show.HasValue)current.SetTeam(show.Value);
     if(snap.HasValue)current.Link.Checked=snap.Value;
    }
   }
   if(current!=null){
    show=current.Team.Visible;snap=current.Link.Checked;
   }else if(floating!=null&&floating.Visible){
    standalone.Update(game.MainWindowHandle,floating,null,snap??true);
    if(DateTime.UtcNow>=refresh){
     refresh=DateTime.UtcNow.AddMilliseconds(450);
     team.UpdateNdsTeam(memory.Snapshot(buffer)?party.NdsPanel(buffer):PartyReader.Empty(),game);
    }
   }
   string flags=((current!=null?current.Team.Visible:floating!=null&&floating.Visible)?"1":"0")+((snap??true)?"1":"0");
   if(lastFlags!=flags)try{File.WriteAllText(channel+".prefs",flags,System.Text.Encoding.ASCII);lastFlags=flags;}catch(IOException){}
   if(!File.Exists(channel))return;
   string action;
   try{action=File.ReadAllText(channel);File.Delete(channel);}catch(IOException){return;}
   switch(action){
    case "dock0":case "dock1":
     snap=action=="dock1";if(current!=null)current.Link.Checked=snap.Value;
     break;
    case "party0":case "party1":
     show=action=="party1";
     if(current!=null)current.SetTeam(show.Value);
     else if(!show.Value){if(floating!=null)floating.Hide();}
     else{
      if(floating==null||floating.IsDisposed){
       floating=new Form{Text=UI.T("战斗面板","Battle panel"),Icon=Icon,ClientSize=new Size(328,234)};
       team=new Pilot.TeamPanel(codes[rom]){Dock=DockStyle.Fill};
       floating.Controls.Add(team);
       team.ClosePanel=()=>{show=false;floating.Hide();};
       floating.FormClosed+=(sender,args)=>show=false;
      }
      floating.Show();
     }
     break;
    case "ids":ShowDsIds();break;
    case "static":ShowDsField(4);break;
    case "wild":ShowDsField(18);break;
    case "egg":ShowDsField(19);break;
    case "capture":ShowDsPanel();break;
    case "time":if(!ptCode.StartsWith("IR"))new SeedTimeWindow().Show(this);break;
    case "save":
     var sav=Path.Combine(folder,Path.GetFileNameWithoutExtension(rom)+".sav");
     Process.Start("explorer.exe",File.Exists(sav)?"/select,\""+sav+"\"":"\""+folder+"\"");break;
   }
  };
  watch.Start();
 }
 void DsToolsMenu(){
  if(!RunningPt)return;
  var menu=new ContextMenuStrip{Font=Font,ShowImageMargin=false};
  menu.Items.Add(UI.T("TID/SID 乱数","TID/SID"),null,(o,e)=>ShowDsIds());
  menu.Items.Add(UI.T("定点乱数","Static encounters"),null,(o,e)=>ShowDsField(4));
  menu.Items.Add(UI.T("野生乱数","Wild encounters"),null,(o,e)=>ShowDsField(18));
  menu.Items.Add(UI.T("孵蛋乱数","Eggs"),null,(o,e)=>ShowDsField(19));
  menu.Items.Add(UI.T("捕捉乱数","Capture RNG"),null,(o,e)=>ShowDsPanel());
  if(!ptCode.StartsWith("IR"))menu.Items.Add(UI.SeedTimeName,null,(o,e)=>new SeedTimeWindow().Show(this));
  menu.Closed+=(o,e)=>BeginInvoke(new Action(menu.Dispose));
  menu.Show(Cursor.Position);
 }
 void ShowDsField(int mode){
  if(!RunningPt)return;
  if(panel!=null&&!panel.IsDisposed)panel.Close();
  if(dsIds!=null&&!dsIds.IsDisposed)dsIds.Close();
  pilot.OpenDsField(nds,ptCode,ptGame,mode);
 }
 internal Pilot.DsIds CreateDsIds(Process child,string path,string code){
  return new Pilot.DsIds(child,code,Icon,at=>StartPlannedDs(path,at),
   (time,buttons)=>StartPlannedDs(path,time,buttons),()=>DsChannel);
 }
 void ShowDsIds(){
  if(!RunningPt||!pilot.CloseDsField())return;
  if(panel!=null&&!panel.IsDisposed)panel.Close();
  if(dsIds==null||dsIds.IsDisposed){var path=ptGame;dsIds=CreateDsIds(nds,path,ptCode);}
  if(!dsIds.Visible)dsIds.Show();
  dsIds.WindowState=FormWindowState.Normal;dsIds.Activate();
 }
 string ptGame,ptCode;
 bool DsGame{get{return Current!=null&&Platform(GroupOf(Current))=="NDS";}}
 bool RunningPt{get{return nds!=null&&!nds.HasExited;}}
 string PtSaveDir{get{return GameFolder("saves",codes[Current]);}}
 void OpenSaves(){
  Directory.CreateDirectory(PtSaveDir);
  var sav=ExistingSave(Current,codes[Current]);
  Process.Start("explorer.exe",File.Exists(sav)?"/select,\""+sav+"\"":"\""+PtSaveDir+"\"");
 }
 void ShowDsPanel(){
  if(!RunningPt||!pilot.CloseDsField())return;
  if(dsIds!=null&&!dsIds.IsDisposed)dsIds.Close();
  ShowCapture();if(panel!=null&&!panel.IsDisposed)panel.ToggleTeam(true);
 }
 void ShowCapture(){
  if(!RunningPt)return;
  try{
   if(panel==null||panel.IsDisposed){panel=new CapturePanel(nds,Icon,ptCode){Channel=DsChannel};panel.Show();}
   else{panel.WindowState=FormWindowState.Normal;panel.Activate();}
  }catch(Exception ex){MessageBox.Show(this,ex.Message);}
 }
 internal bool DsRunning {get{return RunningPt;}}
 bool DsPlanAvailable(string path){
  return path!=null&&codes.ContainsKey(path)&&Platform(GroupOf(path))=="NDS"&&File.Exists(path);
 }
 internal bool CanRestartDs(Process child,string path){
  // The session owns the ROM. A selection in the library may be a
  // different variant, or null when the Sessions tab is open.
  return child==nds&&RunningPt&&ptGame==path&&DsPlanAvailable(path)&&codes[path]==ptCode;
 }
 internal Process GetRunningDs(string path){
  return CanRestartDs(nds,path)?nds:null;
 }
 internal bool DsClosing {get{return DsChannel!=null&&!RunningPt;}}
 internal static void ConfigureDsBoot(ProcessStartInfo start,string gameCode,string channel,DateTime? clock,int keys,string folder){
  start.EnvironmentVariables.Remove("PRP_FRAME_LOG");
  start.EnvironmentVariables.Remove("PRP_BOOT_KEYS");
  if(gameCode.StartsWith("IR")){
   start.EnvironmentVariables["PRP_DS5"]="1";
   start.EnvironmentVariables["PRP_SEED_ADDR"]=new PartyReader(gameCode).SeedAddress(false).ToString();
   start.EnvironmentVariables["PRP_BOOT_KEYS"]=keys.ToString();
   if(Program.DebugMode)start.EnvironmentVariables["PRP_FRAME_LOG"]=channel+".frames.tsv";
  }
  if(!gameCode.StartsWith("IR")){
   var idCode=gameCode;
   var profile=new PartyReader(idCode);
   start.EnvironmentVariables["PRP_ID_DELAY"]=DsTrainer.DelayAddress(profile,idCode,false).ToString();
   if(idCode=="ADAJ"||idCode=="APAJ")
    start.EnvironmentVariables["PRP_ID_DELAY_ORIGINAL"]=DsTrainer.DelayAddress(profile,idCode,true).ToString();
  }
  if(clock.HasValue)start.EnvironmentVariables["PRP_BOOT_CLOCK"]=clock.Value.ToString("yyyy-MM-ddTHH:mm:ss",System.Globalization.CultureInfo.InvariantCulture);
  start.EnvironmentVariables.Remove("PRP_DS_MAC");
  var macFile=Path.Combine(folder,"mac.txt");
  if(gameCode.StartsWith("IR")&&File.Exists(macFile))
   start.EnvironmentVariables["PRP_DS_MAC"]=File.ReadAllText(macFile).Trim();
 }
#if NDS_LAB
 internal Func<string,DateTime?,int,Process> LabStartDs;
#endif
 internal Process StartPlannedDs(string path,DateTime? clock,int keys=0){
  if(RunningPt)return clock.HasValue?null:GetRunningDs(path);
#if NDS_LAB
  if(LabStartDs!=null)return LabStartDs(path,clock,keys);
#endif
  if(!DsPlanAvailable(path)||active!=null&&active!=path)return null;
  OpenPlatinum(6,clock,keys,path);
  return GetRunningDs(path);
 }
 void OpenPlatinum(int mode,DateTime? clock=null,int keys=0,string plannedRom=null){
  try{
   string rom=plannedRom??Current;
   if(RunningPt&&ptGame!=rom){MessageBox.Show(this,UI.T("请新建实例启动另一款游戏。","Start a new instance."));return;}
   if(!RunningPt&&mode==0){
    var menu=new ContextMenuStrip{Font=Font,ShowImageMargin=false};
    string[] names=UI.T("TID/SID 乱数|定点乱数|野生乱数|孵化乱数|捕捉乱数","TID/SID|Static encounters|Wild encounters|Eggs|Capture RNG").Split('|');
    for(int i=0;i<names.Length;i++){
     int selected=new[]{1,4,18,19,5}[i];
     menu.Items.Add(names[i],null,(o,e)=>OpenPlatinum(selected));
    }
    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(UI.T("直接启动游戏","Play without tools"),null,(o,e)=>OpenPlatinum(6));
    menu.Closed+=(o,e)=>BeginInvoke(new Action(menu.Dispose));menu.Show(Cursor.Position);return;
   }
   if(!RunningPt&&(mode==1||mode==4||mode==18||mode==19)){
    if(dsIds!=null&&!dsIds.IsDisposed)dsIds.Close();
    if(mode==1){
     if(!pilot.CloseDsField())return;
     dsIds=CreateDsIds(null,rom,codes[rom]);dsIds.Show();
    }else pilot.OpenDsField(null,codes[rom],rom,mode);
    return;
   }
   if(!RunningPt){
    if(panel!=null&&!panel.IsDisposed)panel.Close();
    string gameCode=codes[rom];
    string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",gameCode);
    string saves=GameFolder("saves",gameCode);
    Directory.CreateDirectory(folder);
    Directory.CreateDirectory(saves);
    string exe=Path.Combine(folder,"melonDS.exe");
    string config=Path.Combine(folder,"melonDS.toml");
    var guard=new FileStream(Path.Combine(folder,"launch.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    try{
     foreach(var proc in Process.GetProcessesByName("melonDS"))using(proc){
      if(!proc.HasExited&&String.Equals(proc.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))
       throw new IOException(UI.T("该游戏正在另一个窗口运行，请先关闭该窗口，避免共用电池存档。","Another instance is using this save."));
     }
     string bundled=Path.Combine(Pilot.Resource("melonDS"),"melonDS.exe");
     if(!File.Exists(bundled))throw new IOException(UI.T("请先构建随包版 melonDS","Build the bundled melonDS first."));
     exe=bundled;
     using(var saveLease=new SaveLease(Battery(rom,gameCode),false)){
     var states=PrepareStorage(rom,gameCode);
     string content=File.Exists(config)?File.ReadAllText(config):"[Instance0]\n\n[Instance0.Window0]\nScreenLayout = 0\n";
     var section=System.Text.RegularExpressions.Regex.Match(content,@"(?ms)^\[Instance0\][ \t]*\r?\n(?<body>.*?)(?=^\[|\z)");
     if(!section.Success)throw new IOException(UI.T("无法读取 melonDS 配置","Invalid melonDS configuration"));
     var body=section.Groups["body"];
     string rest=System.Text.RegularExpressions.Regex.Replace(body.Value,@"(?m)^[ \t]*(SaveFilePath|SavestatePath)[ \t]*=.*(\n|\z)","");
     string paths="SaveFilePath = \""+saves.Replace('\\','/')+"\"\nSavestatePath = \""+states.Replace('\\','/')+"\"\n";
     string updated=content.Remove(body.Index,body.Length).Insert(body.Index,paths+rest);
     if(updated!=content)Pilot.Atomic(config,new System.Text.UTF8Encoding(false).GetBytes(updated));
     string sav=Battery(rom,gameCode);
     if(File.Exists(sav)){
      if(new FileInfo(sav).Length!=524288)throw new InvalidDataException(UI.T("电池存档不是 512 KiB，已取消启动。请核对 ","Expected a 512 KiB save: ")+sav);
      string dir=Path.Combine(folder,"Backups");Directory.CreateDirectory(dir);
      File.Copy(sav,Path.Combine(dir,Path.GetFileNameWithoutExtension(sav)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".sav"),false);
     }
     Pilot.ApplyKeyboard(config,true);
     var start=new ProcessStartInfo(exe,"\""+rom+"\""){WorkingDirectory=folder,UseShellExecute=false};
     var channel=Path.Combine(folder,"menu-"+Guid.NewGuid().ToString("N"));
     start.EnvironmentVariables["PRP_DS_SESSION"]=channel;
     start.EnvironmentVariables["PRP_SHOT"]=Pilot.ShotKey();
     start.EnvironmentVariables["PRP_SHOT_PATH"]=Path.Combine(ShotFolder(gameCode),Path.GetFileNameWithoutExtension(rom));
     if(UI.English)start.EnvironmentVariables["PRP_EN"]="1";
     ConfigureDsBoot(start,gameCode,channel,clock,keys,folder);
     nds=Process.Start(start);
     saveLease.Track(nds);
     DsChannel=channel;
     WatchDsMenu(nds,channel,saves,rom,guard);
     }
    }catch{guard.Dispose();throw;}
    active=ptGame=rom;ptCode=gameCode;
    nds.SynchronizingObject=this;
    nds.Exited+=(o,e)=>{if(!IsDisposed&&o==nds){active=ptGame=null;if(sessions)Populate(true);else UpdateState();}};
    nds.EnableRaisingEvents=true;
    if(sessions)Populate(true);else UpdateState();
   }else{
    if(nds.MainWindowHandle!=IntPtr.Zero){ShowWindow(nds.MainWindowHandle,9);SetForegroundWindow(nds.MainWindowHandle);}
   }
   if(mode==1)ShowDsIds();else if(mode==5)ShowDsPanel();else if(mode==4||mode==18||mode==19)ShowDsField(mode);
  }catch(Exception ex){MessageBox.Show(this,ex.Message,"melonDS");}
 }
}
