using System.Collections.Generic;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern int pairRows(uint gc,uint seed,uint first,uint count,int tid,int sid,[Out]uint[] rows);
 [DllImport("pilot_desktop.dll")] static extern int rsDates(uint tid,uint sid,[Out]uint[] rows);
 [DllImport("pilot_desktop.dll")] static extern int rsPidDates(uint tid,uint pid,[Out]uint[] rows);
 PairWindow pairs;
 static bool MatchesShiny(int desired,int actual){
  return desired==0||desired==3&&actual!=0||desired==actual;
 }
 void PlanGbaIds(uint pid,int type,bool wild){
  if(busy||starterActive||PairBusy||FieldBusy)return;
  if(!RubySapphire){Offline();calculator.UsePid(pid,type);return;}
  Home.RubyPairs(staticPath);
  if(pairs==null||pairs.IsDisposed||pairs.PathName!=staticPath)return;
  HideField();
  if(starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Hide();
  pairs.UsePid(pid,type,wild);
 }
 // PokéFinder IDGenerator3::generateRS consumes SID first, then TID.
 // Search actual RNG states, so every suggested pair has a reproducible boot.
 static int FreeTidPlans(uint pid,int type,uint from,uint[] rows){
  int n=0;
  var seen=new System.Collections.Generic.HashSet<uint>();
  var times=RsTimes.Value;
  for(uint seed=0;seed<times.Length;seed++){
   DateTime date=times[seed];
   if(date==default(DateTime))continue;
   uint state=AdvanceSeed(seed,from);
   for(uint frame=from;frame<from+128;frame++){
    state=NextSeed(state);
    uint pair=(state&0xffff0000u)|(NextSeed(state)>>16);
    int shiny=ShinyType(pid,pair);
    if(shiny==0||!MatchesShiny(type,shiny)||!seen.Add(pair))continue;
    int j=n++*6;
    rows[j]=seed;rows[j+1]=frame;rows[j+2]=pair;rows[j+3]=(uint)shiny<<16;
    rows[j+4]=(uint)(date.Year|(date.Month<<16)|(date.Day<<24));
    rows[j+5]=(uint)(date.Hour|(date.Minute<<8));
    if(n==rows.Length/6)return n;
   }
  }
  return n;
 }
 internal DateTime? LaunchClock;
 internal void ShowPairs(string code,string path,Func<DateTime?,string> launch,Func<Process> process){
  if(busy||starterActive)return;
  if(FieldBusy)return;
  HideField();
  if(pairs!=null&&!pairs.IsDisposed){
   if(pairs.PathName==path){pairs.Reveal();return;}
   if(pairs.Working)return;
   pairs.Close();
  }
  if(starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Hide();
  if(staticTools!=null&&!staticTools.IsDisposed)staticTools.Hide();
  if(calculator!=null&&!calculator.IsDisposed)calculator.Hide();
  automation.Hide();
  pairs=new PairWindow(this,code,path,launch,process);
  Attach(pairs);Attach(pairs.Steps);
  pairs.Reveal();
 }
 internal bool PairBusy{get{return pairs!=null&&!pairs.IsDisposed&&pairs.Working;}}
 internal void HidePairs(){
  if(pairs==null||pairs.IsDisposed||pairs.Working)return;
  pairs.Hide();pairs.Steps.Hide();
 }
 sealed class PairWindow:Form {
  readonly ToolGroup group=new ToolGroup();
  readonly Pilot pilot;
  readonly Func<DateTime?,string> start;
  readonly Func<Process> process;
  readonly bool gc;
  readonly string code;
  internal readonly string PathName;
  internal readonly Form Steps;
  readonly TextBox seed=new TextBox{Text="00000000",MaxLength=8,CharacterCasing=CharacterCasing.Upper};
  readonly NumericUpDown first=new NumericUpDown{Maximum=1000000000},count=new NumericUpDown{Minimum=1,Maximum=100000,Value=100000};
  readonly IdFilterPanel filter=new IdFilterPanel();
  readonly CheckBox predict=new CheckBox{Text=UI.T("仅显示预计可达结果","Reachable only")};
  int NamingSteps{get{return code=="GC6E"?73:79;}}
  bool Predicting{get{return Library.ColoRtc(code)&&predict.Checked;}}
  uint[] inputs;
  readonly NumericUpDown offset=new NumericUpDown{Maximum=10000};

  readonly DataGridView grid=new DataGridView();
  readonly Label summary=new Label(),status=new Label(),target=new Label(),live=new Label();
  readonly Button game=new Button(),run=new Button(),read=new Button(),find=new Button(),dates=new Button();
  readonly Panel pidInputs=new Panel{Visible=false,BackColor=Color.White};
  readonly IdListBox requestedTid=new IdListBox();
  readonly TextBox requestedPid=new TextBox{MaxLength=8,CharacterCasing=CharacterCasing.Upper};
  readonly ComboBox shinyFilter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  readonly NumericUpDown pidStart=new NumericUpDown{Maximum=999873,Value=5000};
  readonly CheckBox fixTid=new CheckBox{Text=UI.T("指定 TID","Fix TID")};
  readonly Button returnTarget=new Button();
  bool pidMode,wildTarget;
  readonly Timer timer=new Timer{Interval=150};
  readonly StepRail rail;
  readonly TeamPanel party;
  DateTime sent;
  DateTime rateStart;
  uint rateFrame;
  string frameRate="";
  readonly string setting;
  readonly bool promptPreview;
  uint[] rows;
  int[] order;
  bool byDate,valid,generated;
  uint current,currentAdvance;
  uint? verifiedTrainer;
  string dir;
  DateTime last;
  internal Label RunStatus{get{return status;}}
  internal bool Working;
  internal PairWindow(Pilot owner,string id,string path,Func<DateTime?,string> launch,Func<Process> child){
   pilot=owner;start=launch;process=child;code=id;PathName=path;gc=id.StartsWith("G");
   setting=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","offsets",id+"-pair.txt");
   Text=Library.GameName(id.Substring(0,3))+UI.T(" TID/SID 乱数"," TID/SID");
   Icon=owner.Icon;Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
   ClientSize=new Size(475,582);MinimumSize=Size;
   AddLabel(this,UI.T("乱数信息","RNG Info"),16,5,200);
   AddLabel(this,UI.T("筛选项","Filters"),245,5,200);
   AddLabel(this,gc?"Seed":UI.T("初始 Seed","Initial seed"),16,36,96);
   AddLabel(this,UI.T("初始帧","Initial Advances"),16,72,96);
   AddLabel(this,UI.T("搜索数量","Count"),16,108,96);
   Controls.AddRange(new Control[]{seed,first,count,filter,grid,summary});
   filter.SetBounds(245,33,214,146);filter.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
   seed.SetBounds(114,33,115,29);first.SetBounds(114,69,115,29);count.SetBounds(114,105,115,29);
   Setup(this,find,UI.T("生成","Generate"),16,143,213,36,()=>Generate(false));owner.Primary(find);
   Setup(this,read,gc?UI.T("读取当前 Seed","Read seed"):UI.T("读取初始 Seed","Read initial seed"),16,187,213,34,async ()=>{
    if(!valid||Working)return;
    string session=dir;
    if(!await PauseForRead(this,session,Poll)||session!=dir||!valid||Working)return;
    if(!gc)first.Maximum=uint.MaxValue;
    seed.Text=AdvanceSeed(current,unchecked(0u-currentAdvance)).ToString("X8");
    first.Value=currentAdvance;Generate(false);
   });
   Setup(this,dates,gc?UI.T("TID/SID 反查 Seed","Find Seed by TID/SID"):UI.T("反查启动日期","Find boot time"),238,187,220,34,()=>{if(gc)FindIdSeeds();else Generate(true);});
   summary.SetBounds(16,229,442,27);
   if(Library.ColoRtc(code)){
    predict.SetBounds(264,228,194,27);predict.Checked=true;
    Controls.Add(predict);summary.Width=246;
    count.Maximum=1000000;
   }
   grid.SetBounds(16,259,442,305);grid.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right;
   grid.AllowUserToAddRows=grid.AllowUserToDeleteRows=grid.AllowUserToResizeRows=false;
   grid.VirtualMode=true;grid.ReadOnly=true;grid.RowHeadersVisible=false;grid.MultiSelect=false;
   grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.BackgroundColor=Color.White;grid.GridColor=Color.Gainsboro;grid.DefaultCellStyle.SelectionBackColor=owner.blue;
   grid.RowTemplate.Height=26;grid.ColumnHeadersHeight=31;
   foreach(var name in new[]{UI.T("帧","Frame"),"TID","SID","TSV","Seed"}){
    int j=grid.Columns.Add(name,name);grid.Columns[j].SortMode=DataGridViewColumnSortMode.Programmatic;
   }
   grid.Columns[4].FillWeight=145;
   if(!gc){
    int column=grid.Columns.Add("bootSeed","Seed");
    grid.Columns[column].Visible=false;
    grid.Columns[column].SortMode=DataGridViewColumnSortMode.Programmatic;
    pidInputs.SetBounds(0,0,475,170);
    Controls.Add(pidInputs);pidInputs.BringToFront();
    fixTid.SetBounds(16,10,95,28);pidInputs.Controls.Add(fixTid);
    AddLabel(pidInputs,"PID",120,14,112);
    AddLabel(pidInputs,UI.T("异色","Shiny"),241,14,111);
    AddLabel(pidInputs,UI.T("初始帧","Start"),361,14,97);
    requestedTid.SetBounds(16,39,95,76);requestedPid.SetBounds(120,39,112,30);
    shinyFilter.SetBounds(241,39,111,30);pidStart.SetBounds(361,39,97,30);pidInputs.Controls.Add(pidStart);
    shinyFilter.Items.AddRange(UI.T("星星/方块|星星|方块","Star/Square|Star|Square").Split('|'));
    pidInputs.Controls.AddRange(new Control[]{requestedTid,requestedPid,shinyFilter});
    var searchPid=new Button();
    Setup(pidInputs,searchPid,UI.T("检索","Search"),310,122,148,38,SearchPid);owner.Primary(searchPid);
    Setup(pidInputs,new Button(),UI.T("返回 TID/SID","Back to TID/SID"),16,122,190,38,()=>{
     ShowPidInputs(false);grid.Columns[0].HeaderText=UI.T("帧","Frame");
     grid.RowCount=0;grid.Columns[5].Visible=false;grid.Columns[4].FillWeight=145;grid.Columns[3].HeaderText="TSV";
     Generate(false);
    });
    Setup(pidInputs,returnTarget,"",214,122,88,38,()=>{
     if(Working)return;
     if(wildTarget)pilot.OpenField(false);else pilot.OpenStarter();
    });
    requestedTid.Enabled=false;
    EventHandler reset=(o,e)=>{if(pidMode&&!Working){grid.RowCount=0;summary.Text="";Selected();}};
    pidStart.ValueChanged+=reset;
    fixTid.CheckedChanged+=(o,e)=>{requestedTid.Enabled=fixTid.Checked;pidStart.Enabled=!fixTid.Checked;reset(o,e);};
    requestedTid.TextChanged+=reset;requestedPid.TextChanged+=reset;shinyFilter.SelectedIndexChanged+=reset;
   }
   grid.CellValueNeeded+=(o,e)=>{
    int j=Index(e.RowIndex);
    uint pair=rows[j+1];
    switch(e.ColumnIndex){
     case 0:e.Value=rows[j];break;
     case 1:e.Value=(pair&65535).ToString("D5");break;
     case 2:e.Value=(pair>>16).ToString("D5");break;
     case 3:e.Value=pidMode?((rows[j+3]>>16)==2?UI.T("方块","Square"):UI.T("星星","Star")):(((pair>>16)^(pair&65535))>>3).ToString("D4");break;
     case 5:e.Value=rows[j+2].ToString("X4");break;
     case 4:e.Value=byDate?DateAt(j).ToString("MM-dd HH:mm"):rows[j+2].ToString("X8");break;
    }
   };
   grid.ColumnHeaderMouseClick+=(o,e)=>SortRows(e.ColumnIndex);
   Steps=new Form{Text=UI.T("脚本与自动化","Automation"),Font=Font,Icon=Icon,ClientSize=new Size(326,582),BackColor=Color.White};
   Steps.MinimumSize=Steps.Size;
   rail=new StepRail(Steps,code,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   rail.SetStepBounds(14,298);
   rail.Describe(()=>target.Text,()=>rail.Index==1?status.Text:UI.T("在确认名字前停下，等待自动确认。","Stop before confirming the name."),()=>rail.Index==2?status.Text:UI.T("核对游戏中的 TID/SID。","Check the in-game TID/SID."));
   var pic=new WaitingImage();
   string image=Resource(@"assets\guides\"+code+(gc?@"\tid.png":@"\birch.png"));
   if(code=="AXPJ"&&!GuideImages.Exists(image))image=Resource(@"assets\guides\AXVJ\birch.png");
   if(GuideImages.Exists(image)){using(var original=GuideImages.Load(image))pic.Image=new Bitmap(original);pic.Disposed+=(o,e)=>pic.Image.Dispose();}
   // Keep only the emulator viewport visible in both the rail and zoom view.
   string prompt=Resource(@"assets\guides\"+code+@"\name-confirmation.png");
   promptPreview=Library.ColoRtc(code)&&pic.Image==null&&GuideImages.Exists(prompt);
   if(promptPreview){
    using(var screen=GuideImages.Load(prompt))pic.Image=new Bitmap(screen);
    pic.AccessibleName=code=="GC6E"?UI.T("取名确认 · 停在 Yes","Name confirmation · Wait on Yes"):UI.T("取名确认 · 停在「はい」","Name confirmation · Wait on Yes");
    pic.Disposed+=(o,e)=>pic.Image.Dispose();
   }
   int y=62;
   if(gc){
    Steps.ClientSize=new Size(326,y+(promptPreview?58:pic.Image==null?0:156)+314+TrackerHeight);Steps.MinimumSize=Steps.Size;
    party=new TeamPanel(code){Dock=DockStyle.Bottom};
    party.ClosePanel=()=>party.Hide();Steps.Controls.Add(party);
   }
   if(promptPreview){pic.SetBounds(14,55,143,112);Steps.Controls.Add(pic);y+=58;}
   else if(pic.Image!=null){pic.SetBounds(14,y,298,145);Steps.Controls.Add(pic);y+=156;}
   else pic.Dispose();
   if(!gc){
    Steps.ClientSize=new Size(326,y+314+TrackerHeight);Steps.MinimumSize=Steps.Size;
    Steps.VisibleChanged+=(o,e)=>{if(Steps.Visible)owner.FollowTracker(Steps);};
   }
   Steps.Controls.AddRange(new Control[]{target,offset,live,status});
   target.SetBounds(14,y,298,52);target.Font=new Font(Font,FontStyle.Bold);
   AddLabel(Steps,UI.T("偏移值","Offset"),14,y+62,117);
   rail.ParametersAt(y+54);
   offset.SetBounds(144,y+60,168,30);
   if(promptPreview){
    target.SetBounds(167,55,145,112);
    rail.ParametersAt(173);
   }
   int value;
   if(!code.StartsWith("GC6")&&File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out value)&&value>=0&&value<=10000)offset.Value=value;
   else if(!gc){
    string defaults=Resource(@"assets\gen3\offsets.txt");
    if(File.Exists(defaults))foreach(string line in File.ReadLines(defaults)){
     var parts=line.Split('|');
     if(parts.Length==4&&parts[0]==code&&parts[2]=="TID/SID"&&int.TryParse(parts[3],out value)&&value>=0&&value<=offset.Maximum){
      offset.Value=value;break;
     }
    }
   }
   offset.ValueChanged+=(o,e)=>{
    if(code.StartsWith("GC6"))return;
    try{Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,offset.Value.ToString());}
    catch(IOException ex){status.Text=ex.Message;}
   };
   live.SetBounds(14,y+105,298,67);
   status.SetBounds(14,y+176,298,75);
   Setup(Steps,game,UI.T("启动游戏","Start game"),14,y+260,133,40,StartGame);
   Setup(Steps,run,UI.T("自动确认","Auto confirm"),155,y+260,157,40,Submit);owner.Primary(run);rail.PinActions(run,game);
   grid.SelectionChanged+=(o,e)=>Selected();
   EventHandler changed=(o,e)=>{if(!Working){grid.RowCount=0;EndIdSearch();summary.Text="";Selected();}};
   filter.Editor.TextChanged+=changed;seed.TextChanged+=changed;
   count.ValueChanged+=changed;first.ValueChanged+=changed;
   if(Library.ColoRtc(code)){
    var rtcMenu=new ContextMenuStrip{Font=Font};
    rtcMenu.Items.Add(UI.T("选择初始 Seed","Initial Seed"),null,(o,e)=>RestartIds());
    grid.CellMouseDown+=(o,e)=>{
     if(!Working&&e.Button==MouseButtons.Right&&e.RowIndex>=0&&e.ColumnIndex>=0)
      grid.CurrentCell=grid[e.ColumnIndex,e.RowIndex];
    };
    rtcMenu.Opening+=(o,e)=>e.Cancel=Working||restartingIds||grid.CurrentCell==null;
    grid.ContextMenuStrip=rtcMenu;Disposed+=(o,e)=>rtcMenu.Dispose();
    var dynamicOffset=new Label{Text=UI.T("动态校准","Dynamic"),Bounds=offset.Bounds,TextAlign=ContentAlignment.MiddleLeft};
    Steps.Controls.Add(dynamicOffset);
    Action showOffset=()=>{offset.Visible=offset.Enabled=!Predicting;dynamicOffset.Visible=Predicting;};
    showOffset();
    predict.CheckedChanged+=(o,e)=>{showOffset();Generate(false);};
   }
   ResultExport.Attach(grid);
   timer.Tick+=(o,e)=>Poll();
   Steps.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(!Working)Steps.Hide();}};
   FormClosing+=(o,e)=>{if(Working&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
   FormClosed+=(o,e)=>{timer.Dispose();Steps.Dispose();};
   Generate(false);
  }
  static void Setup(Control f,Button b,string text,int x,int y,int w,int h,Action action){
   b.Text=text;b.SetBounds(x,y,w,h);b.Cursor=Cursors.Hand;
   b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.LightGray;
   b.Click+=(o,e)=>action();f.Controls.Add(b);
  }
  static void AddLabel(Control f,string text,int x,int y,int w){
   var l=new Label{Text=text};l.SetBounds(x,y,w,24);f.Controls.Add(l);
  }
  internal void Reveal(){
   if(gc)party.Show();
   if(!Visible)Show();if(!Steps.Visible)Steps.Show(this);
   WindowState=Steps.WindowState=FormWindowState.Normal;
   if(process()!=null&&dir==null)dir=start(null);
   Poll();timer.Start();pilot.DockVisible();Activate();
  }
  int Index(int index){return order[index]*(byDate?6:3);}
  DateTime DateAt(int j){
   uint date=rows[j+4],time=rows[j+5];
   return new DateTime((int)(date&65535),(int)((date>>16)&255),(int)(date>>24),(int)(time&255),(int)((time>>8)&255),0,DateTimeKind.Local);
  }
  long SortKey(int row,int col){
   int j=row*(byDate?6:3);
   uint id=rows[j+1];
   switch(col){
    case 0:return rows[j];
    case 1:return id&65535;
    case 2:return id>>16;
    case 5:return rows[j+2];
    case 3:if(pidMode)return rows[j+3]>>16;return ((id&65535)^(id>>16))>>3;
    default:return byDate?DateAt(j).Ticks:rows[j+2];
   }
  }
  void SortRows(int col){
   if(col<0||grid.RowCount==0)return;
   var head=grid.Columns[col].HeaderCell;
   int keep=order[grid.CurrentCell==null?0:grid.CurrentCell.RowIndex];
   int sign=head.SortGlyphDirection==SortOrder.Ascending?-1:1;
   foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=SortOrder.None;
   head.SortGlyphDirection=sign==1?SortOrder.Ascending:SortOrder.Descending;
   Array.Sort(order,(a,b)=>sign*SortKey(a,col).CompareTo(SortKey(b,col)));
   grid.CurrentCell=grid[idSearch?1:0,Array.IndexOf(order,keep)];grid.Invalidate();Selected();
  }
  void ShowPidInputs(bool show){
   if(show==pidMode)return;
   int dy=show?-53:53;
   foreach(Control c in Controls)if(c!=grid&&c!=summary&&c!=pidInputs)c.Visible=!show;
   pidMode=pidInputs.Visible=show;
   summary.Top+=dy;grid.SetBounds(grid.Left,grid.Top+dy,grid.Width,grid.Height-dy);
  }
  internal void UsePid(uint pid,int type,bool wild){
   if(gc||Working)return;
   grid.RowCount=0;ShowPidInputs(true);byDate=true;
   grid.Columns[0].HeaderText=UI.T("帧数","Adv.");grid.Columns[3].HeaderText=UI.T("异色","Shiny");
   grid.Columns[4].HeaderText=UI.T("启动时间","Boot time");
   grid.Columns[5].Visible=true;grid.Columns[4].FillWeight=164;
   pidInputs.BringToFront();
   wildTarget=wild;
   returnTarget.Text=wild?UI.T("回野生","Wild"):UI.T("回定点","Static");
   fixTid.Checked=false;
   requestedPid.Text=pid.ToString("X8");
   if(filter.Mode==0&&filter.Editor.TextLength!=0)requestedTid.Text=filter.Editor.Text;
   shinyFilter.SelectedIndex=type==3?0:type;
   SearchPid();grid.Focus();
  }
  void SearchPid(){
   if(Working)return;
   grid.RowCount=0;
   foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   uint pid;
   if(requestedPid.Text.Length!=8||!uint.TryParse(requestedPid.Text,System.Globalization.NumberStyles.HexNumber,null,out pid)){
    summary.Text=UI.T("请输入 8 位十六进制 PID","Enter an 8-digit hexadecimal PID");return;
   }
   int n=0;
   if(fixTid.Checked){
    if(!requestedTid.Parse(summary,"TID"))return;
    n=Dates(requestedTid,pid);
   }else{
    rows=new uint[128*6];
    n=FreeTidPlans(pid,shinyFilter.SelectedIndex,(uint)pidStart.Value,rows);
   }
   if(n<0){summary.Text=UI.T("无法计算","Calculation failed");return;}
   var matches=new System.Collections.Generic.List<int>();
   for(int i=0;i<n;i++){
    int j=i*6;uint initial=rows[j];rows[j]=rows[j+1];rows[j+1]=rows[j+2];rows[j+2]=initial;
    if(shinyFilter.SelectedIndex==0||shinyFilter.SelectedIndex==(rows[j+3]>>16))matches.Add(i);
   }
   matches.Sort((a,b)=>rows[a*6].CompareTo(rows[b*6]));
   order=matches.ToArray();grid.RowCount=order.Length;
   summary.Text=order.Length.ToString("N0")+UI.T(" 组"," pairs")+(fixTid.Checked?"":String.Format(UI.T("    任意 TID · 帧数 {0:N0}–{1:N0} · 最多 128 组","    Any TID · {0:N0}–{1:N0} · max 128"),pidStart.Value,pidStart.Value+127));
   Selected();
  }
  static uint GameCubeNext(uint v){return unchecked(v*214013u+2531011u);}
  static uint NamingStep(uint v,ref uint calls){
   v=GameCubeNext(v);calls++;
   if((v>>16)<6554){
    for(int i=0;i<4;i++)v=GameCubeNext(v);
    calls+=4;
   }
   return v;
  }
  // One Colosseum input opportunity per two naming steps. The two cursors
  // preserve the version-specific separation while the actual call count varies.
  int NamingRows(uint start){
   uint v=start,input=start,calls=1000,used=0;
   uint from=(uint)first.Value,end=Math.Min(1000001u,from+(uint)count.Value);
   inputs=new uint[(int)count.Value];
   for(int i=0;i<NamingSteps;i++)v=NamingStep(v,ref calls);
   int size=0;
   while(calls<end){
    if(calls>=from&&used>0){
     uint goal=unchecked(v*0xdd867b21u+0xd252c5a8u);
     uint one=GameCubeNext(goal),pair=(one>>16)|(GameCubeNext(one)&0xffff0000u);
     if(filter.Match(pair)){
      int j=3*size;
      rows[j]=calls;rows[j+1]=pair;rows[j+2]=goal;inputs[size++]=input;
     }
    }
    for(int i=0;i<2;i++){v=NamingStep(v,ref calls);input=NamingStep(input,ref used);}
   }
   return size;
  }
  bool idSearch;
  void EndIdSearch(){
   if(!idSearch)return;
   idSearch=false;grid.Columns[0].Visible=true;
   if(Library.ColoRtc(code))predict.Visible=true;
  }
  void FindIdSeeds(){
   if(!gc||Working)return;
   if(!filter.Parse(summary))return;
   if(filter.Tids.Count+filter.Sids.Count==0){
    summary.Text=UI.T("请输入 TID、SID 或 TID/SID","Enter TID, SID or TID/SID");return;
   }
   grid.RowCount=0;byDate=false;inputs=null;idSearch=true;
   grid.Columns[0].Visible=false;predict.Visible=false;
   foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   var matches=new System.Collections.Generic.List<uint>();
   bool useTid=filter.Tids.Count!=0;
   var keys=useTid?filter.Tids:filter.Sids;
   if(keys.Count>16){summary.Text=(useTid?"TID":"SID")+" ≤ 16 "+UI.T("个","values");return;}
   foreach(uint id in keys){
   uint high=id<<16;
   for(uint low=0;low<65536;low++){
    uint draw=high|low;
    uint one=useTid?draw:unchecked((draw-2531011u)*0xb9b33155u);
    uint two=GameCubeNext(one);
    if(!filter.Match((one>>16)|(two&0xffff0000u)))continue;
    matches.Add(unchecked((one-2531011u)*0xb9b33155u));
   }
   }
   rows=new uint[matches.Count*3];order=new int[matches.Count];
   for(int i=0;i<matches.Count;i++){
    uint one=GameCubeNext(matches[i]);
    order[i]=i;rows[3*i+1]=(one>>16)|(GameCubeNext(one)&0xffff0000u);rows[3*i+2]=matches[i];
   }
   grid.RowCount=matches.Count;
   summary.Text=matches.Count==0?UI.T("该组合没有对应的 Seed","No Seed for this pair"):matches.Count+UI.T(" 条"," results");
   Selected();
   if(matches.Count==0)status.Text=UI.T("请更换 TID 或 SID，扩大帧数范围无效。","Change TID or SID. A wider range will not help.");
  }
  int Dates(IdListBox source,uint? pid){
   var result=new List<uint>();
   uint[] buffer=new uint[128*6];
   foreach(uint entry in pid.HasValue?source.Items:filter.Pairs){
    int size=pid.HasValue?rsPidDates(entry,pid.Value,buffer):rsDates(entry&65535,entry>>16,buffer);
    if(size<0)return -1;
    for(int i=0;i<size*6;i++)result.Add(buffer[i]);
   }
   rows=result.ToArray();return rows.Length/6;
  }
  void Generate(bool date){
   EndIdSearch();
   clockMiss=false;grid.RowCount=0;byDate=date;
   foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   grid.Columns[4].HeaderText=date?UI.T("启动时间","Boot time"):"Seed";
   uint origin=0;
   if(!date&&!uint.TryParse(seed.Text,System.Globalization.NumberStyles.HexNumber,null,out origin)){
    summary.Text=UI.T("请输入十六进制 Seed","Invalid seed");return;
   }
   if(!filter.Parse(summary))return;
   rows=new uint[3*(int)count.Value];
   inputs=null;
   int size;
   if(Predicting)size=NamingRows(origin);
   else if(date){
    if(filter.Pairs.Count==0){summary.Text="TID/SID   00000/00000";return;}
    size=Dates(null,null);
   }else{
    int total=pairRows(gc?1u:0,origin,(uint)first.Value,(uint)count.Value,-1,-1,rows);
    size=total<0?-1:0;
    for(int j=0;j<total*3;j+=3){
     uint pair=rows[j+1];
     if(!filter.Match(pair))continue;
     Array.Copy(rows,j,rows,size++*3,3);
    }
   }
   if(size<0){summary.Text=UI.T("无法计算","Calculation failed");return;}
   order=new int[size];
   for(int i=0;i<size;i++){
    order[i]=i;
    if(date){
     int j=i*6;uint initial=rows[j];rows[j]=rows[j+1];rows[j+1]=rows[j+2];
     rows[j+2]=initial;
    }
   }
   grid.RowCount=size;summary.Text=size.ToString("N0")+UI.T(" 条"," results");
   if(Predicting&&size==0)summary.Text=UI.T("范围内无可达结果","No reachable result");
   Selected();
  }
  static uint RollsTo(uint a,uint b){
   unchecked{
    uint mul=214013,add=2531011,n=0;
    for(int i=0;i<32&&a!=b;i++){
     uint bit=1u<<i;
     if(((a^b)&bit)!=0){a=a*mul+add;n|=bit;}
     add*=mul+1;mul*=mul;
    }
    return n;
   }
  }
  bool TidOnly{get{return code.StartsWith("GC6")&&filter.Mode==0&&filter.Tids.Count>0;}}
  int candidateNumber;
  void ShowTarget(int j){
   target.Text=String.Format(promptPreview?UI.T("目标 TID {0:D5}\n目标 SID {1:D5}\n","Target TID {0:D5}\nTarget SID {1:D5}\n"):
    gc?UI.T("目标  TID {0:D5}    SID {1:D5}\n","Target  TID {0:D5}    SID {1:D5}\n"):"TID {0:D5}    SID {1:D5}\n",rows[j+1]&65535,rows[j+1]>>16)+
    (byDate?DateAt(j).ToString("yyyy-MM-dd HH:mm")+"    ":"")+"Seed "+rows[j+2].ToString("X8");
  }
  void FollowCandidate(string[] h){
   int number=int.Parse(h[11]);
   if(number<=candidateNumber)return;
   uint next=uint.Parse(h[12]),pair=uint.Parse(h[13]);
   if((pair&65535)!=(rows[Index(grid.CurrentCell.RowIndex)+1]&65535))return;
   int index=Array.FindIndex(order,x=>rows[3*x+2]==next&&rows[3*x+1]==pair);
   if(index<0){
    int prior=Index(grid.CurrentCell.RowIndex);
    uint frame=unchecked(rows[prior]+RollsTo(rows[prior+2],next));
    index=order.Length;
    if(rows.Length<(index+1)*3)Array.Resize(ref rows,(index+1)*3);
    rows[index*3]=frame;rows[index*3+1]=pair;rows[index*3+2]=next;
    Array.Resize(ref order,index+1);order[index]=index;
    grid.RowCount=order.Length;
    foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=SortOrder.None;
   }
   if(Predicting&&inputs!=null&&h.Length>=16){
    if(inputs.Length<=order[index])Array.Resize(ref inputs,order[index]+1);
    inputs[order[index]]=uint.Parse(h[14]);
   }
   grid.CurrentCell=grid[0,index];
   ShowTarget(Index(index));
   candidateNumber=number;
   summary.Text=String.Format(UI.T("同 TID 第 {0} 个候选 · SID {1:D5}","TID candidate {0} · SID {1:D5}"),number,pair>>16);
  }
  void Selected(){
   if(Working)return;
   int j=grid.CurrentCell==null||grid.RowCount==0||grid.CurrentCell.RowIndex<0||grid.CurrentCell.RowIndex>=order.Length?-1:Index(grid.CurrentCell.RowIndex);
   if(gc)generated=valid&&j>=0&&verifiedTrainer.HasValue&&verifiedTrainer==rows[j+1];
   if(j<0){rail.Index=0;target.Text=UI.T("选择一行结果","Select a result");run.Enabled=false;return;}
   ShowTarget(j);
   status.Text=code.StartsWith("GC6")?UI.T("取好名字，停在确认名字的「はい」\n不要按 A，点击自动确认\n自动试按并校准本次偏移值","Wait on Yes at name confirmation.\nClick Auto confirm instead of A.\nThe offset is calibrated for this run."):gc?UI.T("在取名确认前等待\n核对偏移值后点击自动确认","Wait at the name prompt.\nCheck the offset, then confirm."):
    UI.T("停在小田卷博士的最后一句\n偏移值填 0 可自动校准","Wait at Birch’s last prompt.\nSet offset to 0 to auto-calibrate.");
   if(TidOnly)status.Text=UI.T("停在确认名字的「はい」，不要按 A\n未命中将继续找同 TID，SID 可变\n勾选 SID 可锁定组合","Wait on Yes without pressing A.\nRetry same TID with any SID.\nCheck SID to lock the pair.");
   if(Predicting&&inputs!=null&&j/3<inputs.Length){
    status.Text=UI.T("停在确认名字的「はい」","Wait on Yes at name confirmation.")+"\n"+
     UI.T("预计按 A  Seed ","Input seed ")+inputs[j/3].ToString("X8")+"\n"+
     (TidOnly?UI.T("同 TID 自动顺延，SID 可变","Retry same TID, any SID"):UI.T("锁定所选 TID/SID","Selected IDs locked"));
   }
   if(idSearch&&Library.ColoRtc(code)&&!TidOnly)status.Text=UI.T("右键选择初始 Seed，配置 RTC。\n锁定所选 TID/SID。","Right-click for Initial Seed and RTC.\nSelected IDs locked.");
   if(code=="GC6E")status.Text=status.Text.Replace("「はい」","Yes");
   if(gc&&generated)status.Text=UI.T("TID/SID 已核对","IDs verified");
   rail.Index=valid?(generated?2:1):0;
   run.Enabled=valid&&!generated&&!clockMiss&&!expectedClock.HasValue;
  }
  void StartGame(){
   if(Library.ColoRtc(code)&&grid.CurrentCell!=null&&process()==null){RestartIds();return;}
   if(pidMode&&grid.CurrentCell!=null&&pilot.NativeRunning){
    uint boot=rows[Index(grid.CurrentCell.RowIndex)+2];
    pilot.BootRs(this,boot,()=>{dir=pilot.bridgeDir;last=DateTime.MinValue;valid=false;});
    return;
   }
   if(process()!=null)return;
   if(byDate&&grid.CurrentCell==null)return;
   dir=start(byDate?(DateTime?)DateAt(Index(grid.CurrentCell.RowIndex)):null);
   last=DateTime.MinValue;
  }
  void Submit(){
   if(dir==null||(!Working&&(!valid||grid.CurrentCell==null||generated||pilot.busy||pilot.starterActive)))return;
   int j=Index(grid.CurrentCell.RowIndex);
   uint goal=rows[j+2],ids=rows[j+1];
   if(byDate){
    if(!gc&&!Working&&AdvanceSeed(current,unchecked(0u-currentAdvance))!=goal){
     status.Text=UI.T("初始 Seed 不符，请按所选时间重启","Wrong seed. Restart at the selected time.");return;
    }
    goal=AdvanceSeed(goal,rows[j]);
   }
   string file=Path.Combine(dir,"request");
   try{
    if(File.Exists(file)){
     if(Working){
      // Replace a pending command with a cancel request in case the script consumed it.
      File.Delete(file);
     }else return;
    }
    string line=Working?"9 0 0 0 0":"16 "+(ids&65535)+" "+(ids>>16)+" "+goal+" "+(Predicting?0:offset.Value);
    if(!Working){candidateNumber=1;if(Predicting)line+=(TidOnly?" 1 ":" 0 ")+NamingSteps;else if(TidOnly)line+=" 1";}
    File.WriteAllText(file+".tmp",line,System.Text.Encoding.ASCII);File.Move(file+".tmp",file);
    if(gc){
     verifiedTrainer=null;
     live.Text=UI.T("等待生成 TID/SID","Waiting for TID/SID");
    }
    sent=DateTime.UtcNow;
    rateStart=DateTime.MinValue;frameRate="";
    predict.Enabled=false;
    Working=true;pidInputs.Enabled=grid.Enabled=seed.Enabled=first.Enabled=count.Enabled=filter.Enabled=offset.Enabled=find.Enabled=dates.Enabled=read.Enabled=false;
    run.Text=UI.T("停止并回退","Stop and restore");status.Text=gc?pilot.DolphinWaitHint:pilot.WaitForGame;
   }catch(IOException e){status.Text=e.Message;}
  }
  void Complete(string message){
   Working=false;pidInputs.Enabled=grid.Enabled=seed.Enabled=first.Enabled=count.Enabled=filter.Enabled=offset.Enabled=find.Enabled=dates.Enabled=true;
   predict.Enabled=true;offset.Enabled=!Predicting;
   run.Text=UI.T("自动确认","Auto confirm");status.Text=message;
  }
  bool restartingIds;
  uint? expectedClock;
  bool clockMiss;
  async void RestartIds(){
   if(Working||restartingIds||grid.CurrentCell==null||pilot.Home==null)return;
   int j=Index(grid.CurrentCell.RowIndex);
   uint goal=rows[j+2],pair=rows[j+1];
   var session=new CubeSession{Child=process(),Path=PathName,Code=code};
   restartingIds=true;run.Enabled=false;
   try{
    if(!await pilot.Home.ChooseColoClock(this,session,goal.ToString("X8"),30000,true))return;
    dir=session.Directory;last=DateTime.MinValue;valid=generated=false;verifiedTrainer=null;
    EndIdSearch();expectedClock=session.RtcOrigin;clockMiss=false;
    seed.Text=session.RtcOrigin.ToString("X8");first.Value=session.RtcCalls;
    // Naming input predictions belong to the previous naming screen.
    grid.RowCount=0;inputs=null;order=new[]{0};rows=new[]{(uint)session.RtcCalls,pair,goal};
    grid.RowCount=1;Selected();party.UpdateTeam(PartyReader.Empty());
    summary.Text=UI.T("正在核对初始 Seed","Verifying initial Seed");
   }catch(Exception ex){status.Text=ex.Message;}
   finally{restartingIds=false;if(!IsDisposed){Enabled=true;Selected();}}
  }
  void Poll(){
   if(!Visible||restartingIds)return;
   Process child=null;
   bool running=false;
   try{
    child=process();
    running=child!=null&&!child.HasExited;
    if(gc&&running)group.Update(Library.DolphinWindow(child,code),this,Steps,pilot.linked.Checked);
   }catch(InvalidOperationException){running=false;}
   catch(System.ComponentModel.Win32Exception){running=false;}
   game.Enabled=!running&&(!byDate||grid.CurrentCell!=null);
   game.Text=running?UI.T("运行中","Running"):byDate?UI.T("按所选日期启动","Start at selected time"):UI.T("启动游戏","Start game");
   if(!running&&Library.ColoRtc(code)&&grid.CurrentCell!=null)game.Text=UI.T("设时并启动","Start via RTC");
   if(pidMode&&running&&!Working&&grid.CurrentCell!=null){
    game.Enabled=true;game.Text=UI.T("设时并重启","Restart via RTC");
   }
   if(running&&dir==null)dir=start(null);
   if(!running||dir==null||File.Exists(Path.Combine(dir,"closed"))){
    if(Working)Complete(UI.T("游戏已关闭","Game closed"));
    if(gc){verifiedTrainer=null;generated=false;}
    valid=read.Enabled=run.Enabled=false;live.Text=UI.T("未连接","Offline");rail.Index=0;
    if(gc)party.UpdateTeam(PartyReader.Empty());
    if(!running){dir=null;expectedClock=null;last=DateTime.MinValue;if(gc)group.Update(IntPtr.Zero,this,Steps,false);}
    return;
   }
   string file=Path.Combine(dir,"frame");
   try{
    if(expectedClock.HasValue){
     string clock=Path.Combine(dir,"rtc.txt");
     if(File.Exists(clock)){
      var parts=File.ReadAllText(clock).Trim().Split();
      if(parts.Length==2&&parts[1].Length==8){
       clockMiss=parts[1]!=expectedClock.Value.ToString("X8");
       if(clockMiss)Library.ClockMisses(code).Add(expectedClock.Value);
       summary.Text=clockMiss?UI.T("初始 Seed 不符，请重选","Initial Seed mismatch. Retry."):UI.T("初始 Seed 已核对","Initial Seed verified");
       expectedClock=null;
      }
     }
    }
    if(!File.Exists(file)){
     valid=read.Enabled=false;run.Enabled=Working;
     if(gc){party.UpdateTeam(PartyReader.Empty());live.Text=UI.T("等待 Dolphin 脚本","Waiting for Dolphin Lua");}
     return;
    }
    var time=File.GetLastWriteTimeUtc(file);
    if(last==time){
     if(Working&&(DateTime.UtcNow-sent).TotalSeconds>5&&(gc?(DateTime.UtcNow-last).TotalSeconds>5:File.Exists(Path.Combine(dir,"request"))))
      status.Text=gc?pilot.DolphinWaitHint:pilot.WaitForGame;
     return;
    }
    string[] lines=File.ReadAllLines(file);
    if(lines.Length<2)return;
    string[] h=lines[0].Split();
    if(gc?h.Length<6||h[3]!=code:h.Length!=8)return;
    currentAdvance=gc?0u:uint.Parse(h[1]);
    current=Convert.ToUInt32(h[gc?0:2],gc?16:10);uint actual=uint.Parse(gc?lines[1]:h[4]);
    bool wasMatched=generated;
    int phase=int.Parse(h[gc?4:5]);uint left=uint.Parse(h[gc?5:7]);
    bool replied=Working&&time>=sent&&!File.Exists(Path.Combine(dir,"request"));
    // Dolphin reports the trainer memory even before name confirmation.
    // Phase 4 confirms a change after A and a match against this request.
    if(gc){
     if(replied&&TidOnly&&h.Length>=14&&grid.CurrentCell!=null)FollowCandidate(h);
     if(phase!=4||actual!=verifiedTrainer)verifiedTrainer=null;
     if(replied&&phase==4)verifiedTrainer=actual;
     generated=verifiedTrainer.HasValue&&grid.CurrentCell!=null&&verifiedTrainer==rows[Index(grid.CurrentCell.RowIndex)+1];
    }else generated=actual!=0||h[3]=="1";
    last=time;
    if(gc&&party.Visible)party.UpdateTeam(lines);
    if(!valid||gc&&wasMatched!=generated){valid=true;if(!Working)Selected();}
    live.Text="Seed "+current.ToString("X8")+"    "+UI.T("帧 ","Frame ")+h[gc?1:0]+"\n"+
     (!generated?UI.T("等待生成 ID","Waiting for IDs"):String.Format("TID {0:D5}    SID {1:D5}",actual&65535,actual>>16));
    bool reachable=true;
    if(!gc&&byDate&&!Working&&grid.CurrentCell!=null){
     int j=Index(grid.CurrentCell.RowIndex);
     uint boot=AdvanceSeed(current,unchecked(0u-currentAdvance));
     reachable=boot==rows[j+2]&&currentAdvance+offset.Value<rows[j]&&rows[j]-currentAdvance<=1000000;
     if(!generated)live.Text+="\n"+(reachable?UI.T("剩余帧数 ","Remaining ")+(rows[j]-currentAdvance).ToString("N0"):UI.T("请按所选时间启动或重启","Start or restart at selected time"));
    }
    if(gc){
     live.Text="Seed "+current.ToString("X8")+"    "+UI.T("模拟帧 ","Frame ")+h[1]+"\n"+
      (generated?String.Format("TID {0:D5}    SID {1:D5}",actual&65535,actual>>16)+UI.T("  已命中","  Match"):
       UI.T("等待生成 TID/SID","Waiting for TID/SID"));
     if(Working&&phase==3){
      uint frame=uint.Parse(h[1]);
      double seconds=(time-rateStart).TotalSeconds;
      if(rateStart==DateTime.MinValue||frame<rateFrame||seconds>=0.5){
       frameRate=seconds>0&&seconds<3&&frame>=rateFrame?"   "+((frame-rateFrame)/seconds).ToString("F0")+UI.T(" 帧/秒"," fps"):"";
       rateFrame=frame;rateStart=time;
      }
     }else{rateStart=DateTime.MinValue;frameRate="";}
     if(replied&&h.Length>=9&&uint.Parse(h[7])>0)
      live.Text+="\n"+UI.T("偏移值 ","Offset ")+h[6]+UI.T("   试按 ","   Probes ")+h[7]+UI.T("   误差 ","   Error ")+h[8];
     if(!Working&&!generated&&grid.CurrentCell!=null){
      uint delta=RollsTo(current,rows[Index(grid.CurrentCell.RowIndex)+2]);
      if(Predicting&&inputs!=null)delta=RollsTo(current,inputs[order[grid.CurrentCell.RowIndex]]);
      reachable=delta<=1000000&&(Predicting||delta>=offset.Value);
      live.Text+="\n"+(reachable?(Predicting?UI.T("按 A 前剩余 RNG 调用次数 ","Calls to A "):UI.T("剩余帧数 ","Remaining "))+delta.ToString("N0"):UI.T("超出帧数范围，请读档或重选","Out of range. Reload or reselect."));
     }
    }
    bool closeReplay=gc&&h.Length>=11&&h[10]!="-1";
    if(replied){
     // A probe can finish while the state is already being restored.
     uint measured=0;
     if(gc&&h.Length>=9&&uint.Parse(h[7])>0&&phase!=-4){
      measured=uint.Parse(h[6]);
      if(!Predicting&&measured>0&&measured<=offset.Maximum)offset.Value=measured;
     }
     if(phase==4&&generated){
      if(!Predicting&&(gc||offset.Value==0)&&left>0&&left<=10000)offset.Value=left;
      Complete((pidMode?UI.T("ID 已命中。请在目标前存档，再返回检索结果。","IDs verified. Save before the target, then return."):UI.T("TID/SID 已核对","IDs verified"))+(gc&&left>0?"\n"+UI.T("实测偏移值 ","Measured offset ")+left:""));
     }
     else if(phase==-12&&gc)Complete(UI.T("当前取名路径上没有可达目标\n请重新读取 Seed 或改变进入取名的时机","No target on this naming path.\nRefresh seed or change entry timing."));
     else if(phase==-8&&TidOnly)Complete(UI.T("范围内无更多同 TID 候选，已回退","No further TID in range. Restored."));
     else if(phase<0)Complete(phase==-8?UI.T("已回退，未能停在目标帧\n请从更早的存档改变进入取名的时机","Restored. Retry from an earlier save\nwith different entry timing."):phase==-7?UI.T("未生成 ID，已回退\n请停在小田卷博士的最后一句","No IDs generated. Restored.\nWait at Birch’s last prompt."):phase==-4?UI.T("目标已过或游戏状态不符","Target passed or invalid state"):
      phase==-3?UI.T("即时存读档失败","State error"):gc&&measured==0?UI.T("已回退，未测得新偏移值","Restored. No new offset."):UI.T("已回退","Restored")+(left>0&&left<=10000?UI.T("    实测偏移值 ","    Measured offset ")+left:""));
     else if(gc&&phase==1)status.Text=left>=128&&left<=300&&code.StartsWith("GC6")?UI.T("保存目标附近的进度","Saving nearby state"):UI.T("保存起始进度","Saving initial state");
     else if(gc&&phase==7)status.Text=closeReplay?UI.T("回读目标附近的进度","Restoring nearby state"):UI.T("正在回读即时存档","Restoring state");
     else if(Predicting&&phase==3&&h.Length>=16&&h[7]=="0"){
      status.Text=UI.T("预计按 A  Seed ","Input seed ")+uint.Parse(h[14]).ToString("X8")+"\n"+
       UI.T("剩余 RNG 调用次数 ","Calls left ")+left.ToString("N0")+frameRate+"\n"+
       (closeReplay?UI.T("已保存目标附近的进度","Nearby state saved"):UI.T("按取名画面规则过帧","Following naming sequence"));
     }
     else if(closeReplay&&phase==3){
      status.Text=UI.T("目标附近试按  ","Local attempt ")+(int.Parse(h[10])+1)+" / 12"+frameRate+"\n"+
       (h[9]=="0"?UI.T("正在定位按键时机","Timing input"):UI.T("预计按键帧 ≈ ","Est. input frame ≈ ")+h[9]);
     }
     else if(phase==3)status.Text=gc?UI.T("剩余 RNG 调用次数 ","Calls to input ")+left.ToString("N0")+"\n"+UI.T("累计帧数 ","Advances ")+h[2]+frameRate+"\n"+(h.Length>9&&h[9]!="0"?UI.T("预计按键帧 ≈ ","Est. input frame ≈ ")+h[9]:UI.T("采样帧速率中","Sampling advances")):pilot.NativeWait(left);
     else if(phase==6)status.Text=UI.T("正在核对 TID/SID","Checking TID/SID");
    }
    read.Enabled=!Working;run.Enabled=Working||reachable&&!generated&&grid.CurrentCell!=null&&!clockMiss&&!expectedClock.HasValue;
    rail.Index=grid.CurrentCell==null?0:generated||Working&&phase==6?2:1;
   }catch(IOException){}catch(FormatException){}catch(OverflowException){}
  }
 }
}
