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
  readonly NumericUpDown tid=new NumericUpDown{Maximum=65535},sid=new NumericUpDown{Maximum=65535};
  readonly NumericUpDown offset=new NumericUpDown{Maximum=10000};
  readonly CheckBox ft=new CheckBox{Text="TID"},fs=new CheckBox{Text="SID"};
  readonly DataGridView grid=new DataGridView();
  readonly Label summary=new Label(),status=new Label(),target=new Label(),live=new Label();
  readonly Button game=new Button(),run=new Button(),read=new Button(),find=new Button(),dates=new Button();
  readonly Panel pidInputs=new Panel{Visible=false,BackColor=Color.White};
  readonly NumericUpDown requestedTid=new NumericUpDown{Maximum=65535};
  readonly TextBox requestedPid=new TextBox{MaxLength=8,CharacterCasing=CharacterCasing.Upper};
  readonly ComboBox shinyFilter=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  bool pidMode;
  readonly Timer timer=new Timer{Interval=150};
  readonly StepRail rail;
  readonly TeamPanel party;
  DateTime sent;
  readonly string setting;
  uint[] rows;
  int[] order;
  bool byDate,valid,generated;
  uint current;
  string dir;
  DateTime last;
  internal Label RunStatus{get{return status;}}
  internal bool Working;
  internal PairWindow(Pilot owner,string id,string path,Func<DateTime?,string> launch,Func<Process> child){
   pilot=owner;start=launch;process=child;code=id;PathName=path;gc=id.StartsWith("G");
   setting=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","offsets",id+"-pair.txt");
   Text=Library.GameName(id.Substring(0,3))+UI.T("表里 ID 乱数"," Trainer IDs");
   Icon=owner.Icon;Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
   ClientSize=new Size(475,582);MinimumSize=Size;
   AddLabel(this,"Seed",16,14,141);AddLabel(this,UI.T("起始帧","Start"),166,14,140);
   AddLabel(this,UI.T("搜索数量","Count"),316,14,140);
   Controls.AddRange(new Control[]{seed,first,count,ft,fs,tid,sid,grid,summary});
   seed.SetBounds(16,39,138,30);first.SetBounds(166,39,138,30);count.SetBounds(316,39,142,30);
   ft.SetBounds(16,76,116,23);fs.SetBounds(166,76,116,23);
   tid.SetBounds(16,101,138,28);sid.SetBounds(166,101,138,28);
   Setup(this,find,UI.T("生成结果","Generate"),316,91,142,38,()=>Generate(false));owner.Primary(find);
   Setup(this,read,UI.T("读取当前种子","Read seed"),16,145,213,34,()=>{
    if(!valid)return;
    seed.Text=current.ToString("X8");first.Value=0;Generate(false);
   });
   Setup(this,dates,UI.T("反查启动日期","Find boot time"),238,145,220,34,()=>Generate(true));
   if(gc){dates.Visible=false;read.Width=442;}
   summary.SetBounds(16,187,442,27);
   grid.SetBounds(16,217,442,347);grid.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right;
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
    pidInputs.SetBounds(0,0,475,141);
    Controls.Add(pidInputs);pidInputs.BringToFront();
    AddLabel(pidInputs,"TID",16,14,130);AddLabel(pidInputs,"PID",158,14,140);
    AddLabel(pidInputs,UI.T("异色","Shiny"),310,14,148);
    requestedTid.SetBounds(16,39,130,30);requestedPid.SetBounds(158,39,140,30);
    shinyFilter.SetBounds(310,39,148,30);
    shinyFilter.Items.AddRange(UI.T("星星/方块|星星|方块","Star/Square|Star|Square").Split('|'));
    pidInputs.Controls.AddRange(new Control[]{requestedTid,requestedPid,shinyFilter});
    var searchPid=new Button();
    Setup(pidInputs,searchPid,UI.T("检索","Search"),310,87,148,38,SearchPid);owner.Primary(searchPid);
    Setup(pidInputs,new Button(),UI.T("返回表里 ID","Back to Trainer IDs"),16,87,190,38,()=>{
     ShowPidInputs(false);
     grid.RowCount=0;grid.Columns[5].Visible=false;grid.Columns[4].FillWeight=145;grid.Columns[3].HeaderText="TSV";
     Generate(false);
    });
    EventHandler reset=(o,e)=>{if(pidMode&&!Working){grid.RowCount=0;summary.Text="";Selected();}};
    requestedTid.ValueChanged+=reset;requestedPid.TextChanged+=reset;shinyFilter.SelectedIndexChanged+=reset;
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
   rail=new StepRail(Steps,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   rail.SetBounds(14,13,298,36);
   var pic=new WaitingImage();
   string image=Resource(@"assets\guides\"+code+(gc?@"\tid.png":@"\birch.png"));
   if(File.Exists(image)){using(var original=Image.FromFile(image))pic.Image=new Bitmap(original);pic.Disposed+=(o,e)=>pic.Image.Dispose();}
   int y=62;
   if(gc){
    Steps.ClientSize=new Size(326,y+(pic.Image==null?0:156)+314+TrackerHeight);Steps.MinimumSize=Steps.Size;
    party=new TeamPanel(code){Dock=DockStyle.Bottom};
    party.ClosePanel=()=>party.Hide();Steps.Controls.Add(party);
   }
   if(pic.Image!=null){pic.SetBounds(14,y,298,145);Steps.Controls.Add(pic);y+=156;}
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
   int value;
   if(File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out value)&&value>=0&&value<=10000)offset.Value=value;
   else if(!gc){
    string defaults=Resource(@"assets\gen3\offsets.txt");
    if(File.Exists(defaults))foreach(string line in File.ReadLines(defaults)){
     var parts=line.Split('|');
     if(parts.Length==4&&parts[0]==code&&parts[2]=="Trainer IDs"&&int.TryParse(parts[3],out value)&&value>=0&&value<=offset.Maximum){
      offset.Value=value;break;
     }
    }
   }
   offset.ValueChanged+=(o,e)=>{
    try{Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,offset.Value.ToString());}
    catch(IOException ex){status.Text=ex.Message;}
   };
   live.SetBounds(14,y+105,298,67);
   status.SetBounds(14,y+176,298,75);
   Setup(Steps,game,UI.T("启动游戏","Start game"),14,y+260,133,40,StartGame);
   Setup(Steps,run,UI.T("自动确认","Auto confirm"),155,y+260,157,40,Submit);owner.Primary(run);rail.PinActions(run,game);
   grid.SelectionChanged+=(o,e)=>Selected();
   EventHandler changed=(o,e)=>{if(!Working){grid.RowCount=0;summary.Text="";Selected();}};
   ft.CheckedChanged+=changed;fs.CheckedChanged+=changed;seed.TextChanged+=changed;
   tid.ValueChanged+=changed;sid.ValueChanged+=changed;count.ValueChanged+=changed;first.ValueChanged+=changed;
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
   grid.CurrentCell=grid[0,Array.IndexOf(order,keep)];grid.Invalidate();Selected();
  }
  void ShowPidInputs(bool show){
   if(show==pidMode)return;
   int dy=show?-46:46;
   pidMode=pidInputs.Visible=show;dates.Visible=read.Visible=!show;
   summary.Top+=dy;grid.SetBounds(grid.Left,grid.Top+dy,grid.Width,grid.Height-dy);
  }
  internal void UsePid(uint pid,int type){
   if(gc||Working)return;
   grid.RowCount=0;ShowPidInputs(true);byDate=true;
   grid.Columns[3].HeaderText=UI.T("异色","Shiny");
   grid.Columns[4].HeaderText=UI.T("启动时间","Boot time");
   grid.Columns[5].Visible=true;grid.Columns[4].FillWeight=164;
   pidInputs.BringToFront();
   requestedPid.Text=pid.ToString("X8");
   if(ft.Checked)requestedTid.Value=tid.Value;
   shinyFilter.SelectedIndex=type==3?0:type;
   SearchPid();requestedTid.Focus();requestedTid.Select(0,requestedTid.Text.Length);
  }
  void SearchPid(){
   if(Working)return;
   grid.RowCount=0;
   foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   uint pid;
   if(requestedPid.Text.Length!=8||!uint.TryParse(requestedPid.Text,System.Globalization.NumberStyles.HexNumber,null,out pid)){
    summary.Text=UI.T("请输入 8 位十六进制 PID","Enter an 8-digit hexadecimal PID");return;
   }
   rows=new uint[128*6];
   int n=rsPidDates((uint)requestedTid.Value,pid,rows);
   if(n<0){summary.Text=UI.T("无法计算","Calculation failed");return;}
   var matches=new System.Collections.Generic.List<int>();
   for(int i=0;i<n;i++){
    int j=i*6;uint initial=rows[j];rows[j]=rows[j+1];rows[j+1]=rows[j+2];rows[j+2]=initial;
    if(shinyFilter.SelectedIndex==0||shinyFilter.SelectedIndex==(rows[j+3]>>16))matches.Add(i);
   }
   matches.Sort((a,b)=>rows[a*6].CompareTo(rows[b*6]));
   order=matches.ToArray();grid.RowCount=order.Length;
   summary.Text=order.Length.ToString("N0")+UI.T(" 条"," results");Selected();
  }
  void Generate(bool date){
   grid.RowCount=0;byDate=date;
   foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   grid.Columns[4].HeaderText=date?UI.T("启动时间","Boot time"):"Seed";
   uint origin=0;
   if(!date&&!uint.TryParse(seed.Text,System.Globalization.NumberStyles.HexNumber,null,out origin)){
    summary.Text=UI.T("请输入十六进制种子","Invalid seed");return;
   }
   if(date)ft.Checked=fs.Checked=true;
   rows=new uint[date?96:3*(int)count.Value];
   int size=date?rsDates((uint)tid.Value,(uint)sid.Value,rows):pairRows(gc?1u:0,origin,(uint)first.Value,(uint)count.Value,ft.Checked?(int)tid.Value:-1,fs.Checked?(int)sid.Value:-1,rows);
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
  void Selected(){
   if(Working)return;
   int j=grid.CurrentCell==null||grid.RowCount==0||grid.CurrentCell.RowIndex<0||grid.CurrentCell.RowIndex>=order.Length?-1:Index(grid.CurrentCell.RowIndex);
   if(j<0){rail.Index=0;target.Text=UI.T("选择一行结果","Select a result");run.Enabled=false;return;}
   target.Text=String.Format("TID {0:D5}    SID {1:D5}\n",rows[j+1]&65535,rows[j+1]>>16)+
    (byDate?DateAt(j).ToString("yyyy-MM-dd HH:mm")+"    ":"")+"Seed "+rows[j+2].ToString("X8");
   status.Text=code.StartsWith("GC6")?UI.T("取好名字，停在确认名字的「はい」\n不要按 A，点击自动确认\n偏移值填 0 可自动试按校准","Wait on Yes at name confirmation.\nClick Auto confirm instead of A.\nOffset 0 calibrates automatically."):gc?UI.T("在取名确认前等待\n核对偏移值后点击自动确认","Wait at the name prompt.\nCheck the offset, then confirm."):
    UI.T("停在小田卷博士的最后一句\n偏移值填 0 可自动校准","Wait at Birch’s last prompt.\nSet offset to 0 to auto-calibrate.");
   rail.Index=valid?(generated?2:1):0;
   run.Enabled=valid&&!generated;
  }
  void StartGame(){
   if(process()!=null)return;
   if(byDate&&grid.CurrentCell==null)return;
   dir=start(byDate?(DateTime?)DateAt(Index(grid.CurrentCell.RowIndex)):null);
   last=DateTime.MinValue;
  }
  void Submit(){
   if(dir==null||(!Working&&(!valid||grid.CurrentCell==null||generated||pilot.busy||pilot.starterActive)))return;
   int j=Index(grid.CurrentCell.RowIndex);
   uint goal=rows[j+2],ids=rows[j+1];
   if(byDate)for(uint i=0;i<rows[j];i++)goal=NextSeed(goal);
   if(gc&&!Working&&ids==0){status.Text=UI.T("Dolphin 暂不支持核对双零 ID","Dolphin cannot verify two zero IDs yet");return;}
   string file=Path.Combine(dir,"request");
   try{
    if(File.Exists(file)){
     if(Working){
      // Replace a pending command with a cancel request in case the script consumed it.
      File.Delete(file);
     }else return;
    }
    string line=Working?"9 0 0 0 0":"16 "+(ids&65535)+" "+(ids>>16)+" "+goal+" "+offset.Value;
    File.WriteAllText(file+".tmp",line,System.Text.Encoding.ASCII);File.Move(file+".tmp",file);
    sent=DateTime.UtcNow;
    Working=true;pidInputs.Enabled=grid.Enabled=seed.Enabled=first.Enabled=count.Enabled=tid.Enabled=sid.Enabled=ft.Enabled=fs.Enabled=offset.Enabled=find.Enabled=dates.Enabled=read.Enabled=false;
    run.Text=UI.T("停止并回退","Stop and restore");status.Text=pilot.WaitForGame;
   }catch(IOException e){status.Text=e.Message;}
  }
  void Complete(string message){
   Working=false;pidInputs.Enabled=grid.Enabled=seed.Enabled=first.Enabled=count.Enabled=tid.Enabled=sid.Enabled=ft.Enabled=fs.Enabled=offset.Enabled=find.Enabled=dates.Enabled=true;
   run.Text=UI.T("自动确认","Auto confirm");status.Text=message;
  }
  void Poll(){
   if(!Visible)return;
   var child=process();
   bool running=child!=null&&!child.HasExited;
   game.Enabled=!running&&(!byDate||grid.CurrentCell!=null);
   game.Text=running?UI.T("运行中","Running"):byDate?UI.T("按所选日期启动","Start at selected time"):UI.T("启动游戏","Start game");
   if(running&&dir==null)dir=start(null);
   if(!running||dir==null||File.Exists(Path.Combine(dir,"closed"))){
    if(Working)Complete(UI.T("游戏已关闭","Game closed"));
    valid=read.Enabled=run.Enabled=false;live.Text=UI.T("未连接","Offline");rail.Index=0;
    if(gc)party.UpdateTeam(PartyReader.Empty());
    if(!running){dir=null;if(gc)group.Update(IntPtr.Zero,this,Steps,false);}
    return;
   }
   if(gc)group.Update(Library.DolphinWindow(child,code),this,Steps,pilot.linked.Checked);
   string file=Path.Combine(dir,"frame");
   try{
    if(!File.Exists(file)){
     valid=read.Enabled=false;run.Enabled=Working;
     if(gc){party.UpdateTeam(PartyReader.Empty());live.Text=UI.T("等待 Dolphin 脚本","Waiting for Dolphin Lua");}
     return;
    }
    var time=File.GetLastWriteTimeUtc(file);
    if(last==time){
     if(Working&&(DateTime.UtcNow-sent).TotalSeconds>5&&File.Exists(Path.Combine(dir,"request")))
      status.Text=UI.T("脚本未响应，请检查模拟器是否暂停","Check if emulation is paused");
     return;
    }
    string[] lines=File.ReadAllLines(file);
    if(lines.Length<2)return;
    string[] h=lines[0].Split();
    if(h.Length!=(gc?6:8)||gc&&h[3]!=code)return;
    current=Convert.ToUInt32(h[gc?0:2],gc?16:10);uint actual=uint.Parse(gc?lines[1]:h[4]);
    generated=gc?h[4]=="4"&&grid.CurrentCell!=null&&actual==rows[Index(grid.CurrentCell.RowIndex)+1]:actual!=0||h[3]=="1";
    int phase=int.Parse(h[gc?4:5]);uint left=uint.Parse(h[gc?5:7]);
    last=time;
    if(gc&&party.Visible)party.UpdateTeam(lines);
    if(!valid){valid=true;if(!Working)Selected();}
    live.Text="Seed "+current.ToString("X8")+"    "+UI.T("帧 ","Frame ")+h[gc?1:0]+"\n"+
     (!generated?UI.T("等待生成 ID","Waiting for IDs"):String.Format("TID {0:D5}    SID {1:D5}",actual&65535,actual>>16));
    bool reachable=true;
    if(gc){
     live.Text="Seed "+current.ToString("X8")+"    "+UI.T("模拟帧 ","Frame ")+h[1]+"\n"+
      (actual==0?UI.T("等待读数","Waiting"):String.Format("TID {0:D5}    SID {1:D5}",actual&65535,actual>>16)+(generated?"":UI.T("（未核对）"," (pending)")));
     if(!Working&&!generated&&grid.CurrentCell!=null){
      uint delta=RollsTo(current,rows[Index(grid.CurrentCell.RowIndex)+2]);
      reachable=delta<=1000000&&delta>=offset.Value;
      live.Text+="\n"+(reachable?UI.T("剩余推进 ","Remaining ")+delta.ToString("N0"):UI.T("超出推进范围，请读档或重选","Out of range. Reload or reselect."));
     }
    }
    if(Working&&time>=sent&&!File.Exists(Path.Combine(dir,"request"))){
     if(phase==4&&generated){
      if((gc||offset.Value==0)&&left>0&&left<=10000)offset.Value=left;
      Complete(UI.T("表里 ID 已核对","IDs verified"));
     }
     else if(phase<0)Complete(phase==-8?UI.T("已回退，未能停在目标推进\n请从更早的存档改变进入取名的时机","Restored. Retry from an earlier save\nwith different entry timing."):phase==-7?UI.T("未生成 ID，已回退\n请停在小田卷博士的最后一句","No IDs generated. Restored.\nWait at Birch’s last prompt."):phase==-4?UI.T("目标已过或游戏状态不符","Target passed or invalid state"):
      phase==-3?UI.T("即时存读档失败","State error"):UI.T("已回退","Restored")+(!gc&&left>0&&left<=10000?UI.T("    实测偏移 ","    Measured offset ")+left:""));
     else if(gc&&phase==7)status.Text=UI.T("正在回读即时存档","Restoring state");
     else if(phase==3)status.Text=gc?UI.T("剩余推进 ","Remaining ")+left:pilot.NativeWait(left);
     else if(phase==6)status.Text=UI.T("正在核对 ID","Checking IDs");
    }
    read.Enabled=!Working;run.Enabled=Working||reachable&&!generated&&grid.CurrentCell!=null;
    rail.Index=grid.CurrentCell==null?0:generated||Working&&phase==6?2:1;
   }catch(IOException){}catch(FormatException){}catch(OverflowException){}
  }
 }
}
