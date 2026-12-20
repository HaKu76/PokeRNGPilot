using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern uint idDistance(uint tid,uint seed);
 [DllImport("pilot_desktop.dll")] static extern int idRows(uint tid,uint first,uint count,int sid,int tsv,[Out] uint[] result);
 [DllImport("pilot_desktop.dll")] static extern int exactSid(uint tid,uint sid,uint advance);
 Form automation;
 Calculator calculator;
 uint? selectedFrame;
 uint actualTid {get{return data[1]!=0?data[1]&65535:data[3];}}
 bool arranging;
 void Reveal(Form tool){
  if(!tool.Visible)tool.Show();
  if(tool.WindowState==FormWindowState.Minimized)tool.WindowState=FormWindowState.Normal;
  if(linked.Checked&&!arranging){
   if(Visible&&WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;
   DockVisible();
  }
  tool.Activate();
 }
 void ShowTools(){Reveal(automation);}
 void ShowCalc(){
  if(calculator==null||calculator.IsDisposed){
   calculator=new Calculator(this);Attach(calculator);
   calculator.Compact(465,Height);
  }
  Reveal(calculator);
 }
 void SplitWindows(){
  automation=new Form{Text=UI.T("脚本与自动化","Automation")+sessionTag,Icon=Icon,BackColor=Color.White,Font=Font,
    StartPosition=FormStartPosition.Manual,ClientSize=new Size(350,612),FormBorderStyle=FormBorderStyle.Sizable};
  Attach(this);Attach(automation);
  automation.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;automation.Hide();DockVisible();}};
  BuildSteps();LoadIdGuide("BPEJ",0);
  MinimumSize=new Size(510,470);ResizeRedraw=true;
  Resize+=(o,e)=>ResizeGame();ResizeGame();
  EventHandler targetChanged=(o,e)=>{
   selectedFrame=null;
   if(plan!=null&&(any.Checked||t.Value!=plan.Tid||s.Value!=plan.Sid))plan=null;
  };
  t.ValueChanged+=targetChanged;s.ValueChanged+=targetChanged;any.CheckedChanged+=targetChanged;
  Shown+=(o,e)=>{if(Home==null)ArrangeModules();else DockVisible();Activate();};
  FormClosed+=(o,e)=>{stopLua();if(editor!=null)editor.Dispose();automation.Dispose();if(calculator!=null)calculator.Dispose();if(Home!=null)Home.End();};
 }
 sealed class Calculator:Form {
  readonly Pilot app;
  readonly NumericUpDown input=new NumericUpDown(),start=new NumericUpDown(),length=new NumericUpDown(),sid=new NumericUpDown(),tsv=new NumericUpDown();
  readonly CheckBox fs=new CheckBox(),ft=new CheckBox();
  readonly DataGridView grid=new DataGridView();
  readonly Label summary=new Label();
  int[] order;
  int Index(int row){return (order==null?row:order[row])*3;}
  uint Key(int row,int col){
   int i=row*3;
   if(col==1)return rows[i+1]&65535;
   if(col==2)return rows[i+1]>>16;
   if(col==3)return wantedShiny==0?rows[i+2]:(uint)ShinyType(targetPid,rows[i+1]);
   return rows[i];
  }
  void SortColumn(int col){
   if(col<0||grid.RowCount==0)return;
   int selected=grid.CurrentCell==null?-1:Index(grid.CurrentCell.RowIndex)/3;
   var head=grid.Columns[col].HeaderCell;
   bool asc=head.SortGlyphDirection!=SortOrder.Ascending;
   foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=SortOrder.None;
   head.SortGlyphDirection=asc?SortOrder.Ascending:SortOrder.Descending;
   if(order==null){order=new int[grid.RowCount];for(int j=0;j<order.Length;j++)order[j]=j;}
   Array.Sort(order,(a,b)=>{
    int cmp=Key(a,col).CompareTo(Key(b,col));
    return cmp==0?a.CompareTo(b):asc?cmp:-cmp;
   });
   if(selected>=0)grid.CurrentCell=grid[grid.CurrentCell.ColumnIndex,Array.IndexOf(order,selected)];
   grid.Invalidate();
  }
  uint[] rows;uint firstTid,atFrame;long baseAdvance=-1;
  T Add<T>(T c,int x,int y,int w,int h,string txt) where T:Control{
   c.SetBounds(x,y,w,h);c.Text=txt;Controls.Add(c);return c;
  }
  void Number(NumericUpDown n,int x,int w,int limit,int value){
   Add(n,x,48,w,30,"0");n.Maximum=limit;n.Value=value;n.Font=new Font("Consolas",13);
   n.ValueChanged+=(o,e)=>ClearResults();
  }
  void ClearResults(){grid.RowCount=0;summary.Text="";}
  [DllImport("pilot_desktop.dll")] static extern int readTrainer([Out]uint[] values);
  public void OffsetChanged(){if(grid.RowCount>0)Generate();}
  public void AdjustTiming(long delta){
   if(baseAdvance<0)return;
   baseAdvance+=delta;
   grid.Invalidate();
  }
  public void Disconnect(){
   baseAdvance=-1;atFrame=0;
   grid.Invalidate();
   summary.Text=UI.T("离线","Offline")+"    "+grid.RowCount.ToString("N0")+UI.T(" 条"," results");
   readGame.Enabled=false;
  }
  public void SetConnected(bool value){readGame.Enabled=value;}
  readonly Button readGame=new Button();
  public void ReadGame(){
   readGame.Enabled=app.loaded;
   if(app.NativeRunning&&!app.loaded){summary.Text=UI.T("正在连接 mGBA…","Connecting…");return;}
   if(!app.loaded){summary.Text=UI.T("未加载 ROM","No ROM loaded");return;}
   if(app.busy){summary.Text=UI.T("搜索中","Searching");return;}
   if(!app.NativeRunning&&readTrainer(app.data)==0){summary.Text=UI.T("游戏读取失败。","Read failed");return;}
   if(!app.HasTid){
    baseAdvance=-1;grid.Invalidate();
    summary.Text=UI.T("尚未确认表 ID","Waiting for TID");
    return;
   }
   if(app.plan!=null&&app.actualTid==app.plan.Tid&&app.data[1]==0){PlanIds(app.plan);return;}
   input.Value=app.actualTid;
   uint d=idDistance(app.actualTid,app.data[0]);
   start.Value=app.data[1]==0&&d<=10000000?d+sidDelay():0;
   Generate();
   summary.Text=UI.T("已读取 TID ","TID ")+firstTid.ToString("D5")+"        "+grid.RowCount.ToString("N0")+UI.T(" 条"," results");
  }
  uint targetPid;
  int wantedShiny;
  readonly Label pidLabel=new Label{Visible=false,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
  readonly Button clearPid=new Button{Text=UI.T("清除筛选","Clear filter"),Visible=false,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
  bool planFilter;
  void SetPid(uint pid,int kind){
   targetPid=pid;wantedShiny=kind;
   string shiny=kind==1?UI.T("星星闪","Star"):kind==2?UI.T("方块闪","Square"):UI.T("星星闪或方块闪","Any shiny");
   pidLabel.Text=UI.T("目标 PID  ","Target PID  ")+pid.ToString("X8")+"    "+shiny;
   pidLabel.Visible=clearPid.Visible=true;Relayout();
  }
  void ClearPid(){
   app.plan=null;
   if(planFilter){fs.Checked=false;start.Value=0;length.Value=100000;}
   planFilter=false;wantedShiny=0;
   pidLabel.Visible=clearPid.Visible=false;
   Relayout();Generate();
  }
  public void PlanIds(StarterPlan item){
   SetPid(item.Pid,item.Kind);
   planFilter=true;ft.Checked=false;
   input.Value=item.Tid;start.Value=item.Advance;length.Value=1;
   sid.Value=item.Sid;fs.Checked=true;Generate();
  }
  public void UsePid(uint pid,int kind){
   app.plan=null;
   if(planFilter)length.Value=100000;
   planFilter=false;
   SetPid(pid,kind);
   fs.Checked=ft.Checked=false;start.Value=0;
   if(app.loaded&&app.HasTid)ReadGame();else Generate();
  }
  void Generate(){
   grid.RowCount=0;
   order=null;foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=SortOrder.None;
   grid.Columns[3].HeaderText=wantedShiny==0?"TSV":UI.T("闪光","Shiny");
   firstTid=(uint)input.Value;
   int count=(int)length.Value;
   rows=new uint[count*3];
   int n=idRows(firstTid,(uint)start.Value,(uint)count,fs.Checked?(int)sid.Value:-1,ft.Checked?(int)tsv.Value:-1,rows);
   if(wantedShiny!=0&&n>0){
    int keep=0;
    for(int j=0;j<n;j++){
     int type=ShinyType(targetPid,rows[j*3+1]);
     if(wantedShiny==3?type==0:type!=wantedShiny)continue;
     if(keep!=j)Array.Copy(rows,j*3,rows,keep*3,3);
     keep++;
    }
    n=keep;
   }
   baseAdvance=-1;
   if(app.loaded&&app.HasTid&&firstTid==app.actualTid&&app.data[1]==0){
    uint d=idDistance(firstTid,app.data[0]);
    if(d<=10000000){baseAdvance=d+sidDelay();atFrame=app.NativeRunning?app.nativeFrame:frameNumber();}
   }
   grid.RowCount=Math.Max(0,n);
   summary.Text=n<0?UI.T("输入超出范围","Invalid range"):String.Format(UI.T("{0:N0} 条    RNG {1} – {2}","{0:N0} results    Advances {1} – {2}"),n,start.Value,start.Value+count-1);
  }
  void Pick(){
   if(grid.CurrentCell==null||app.busy)return;
   int i=Index(grid.CurrentCell.RowIndex);
   if(app.plan!=null&&(firstTid!=app.plan.Tid||rows[i]!=app.plan.Advance))app.plan=null;
   app.any.Checked=false;app.t.Value=firstTid;app.s.Value=rows[i+1]>>16;
   bool ready=app.loaded&&app.HasTid&&app.actualTid==firstTid&&app.data[1]==0;
   app.selectedFrame=ready?(uint?)rows[i]:null;
   app.progress.Text=UI.T("已选择 RNG 帧 ","Selected advance ")+rows[i];
   app.status.Text=UI.T("在博士最后一句点击生成里 ID。编辑 ID 将解除推进数锁定。","Generate SID at the last prompt.");
   if(!ready)app.status.Text=UI.T("先在取名界面生成目标表 ID，再到博士最后一句读取游戏。","Generate TID first.");
   app.SelectPage(ready);app.ShowTools();
  }
  public void Compact(int width,int height){
   MinimumSize=new Size(390,335);
   Size=new Size(width,height);
   Relayout();
  }
  void Relayout(){
   int w=ClientSize.Width;
   int col=Math.Min(152,(w-40)/3);
   for(int i=0;i<3;i++){
    Controls[i].SetBounds(10+i*(col+10),8,col,22);
    Controls[5+i].SetBounds(10+i*(col+10),32,col,30);
   }
   fs.SetBounds(10,65,col,25);ft.SetBounds(20+col,65,col,25);
   sid.SetBounds(10,92,col,30);tsv.SetBounds(20+col,92,col,30);
   Controls[10].SetBounds(30+2*col,88,col,36);
   readGame.SetBounds(10,129,col,32);
   int shift=wantedShiny!=0?43:0;
   int right=30+3*col;
   pidLabel.SetBounds(11,167,right-118,34);
   clearPid.SetBounds(right-98,168,98,32);
   summary.SetBounds(20+col,134,w-col-23,26);
   grid.SetBounds(8,166+shift,w-16,ClientSize.Height-174-shift);


   grid.Columns[5].HeaderText=UI.T("按 A 帧","Press A");

  }
  public Calculator(Pilot parent){
   app=parent;Icon=app.Icon;Font=app.Font;Text=Library.GameName(app.romCode.Substring(0,3))+UI.T("表里 ID 乱数"," Trainer IDs")+parent.sessionTag;
   BackColor=Color.White;ClientSize=new Size(486,536);MinimumSize=new Size(390,335);
   StartPosition=FormStartPosition.CenterScreen;
   Add(new Label(),18,17,110,25,UI.T("表 ID  TID","TID"));
   Add(new Label(),142,17,120,25,UI.T("起始帧 (RNG)","Initial Advances"));
   Add(new Label(),292,17,102,25,UI.T("搜索数量","Count"));
   Add(fs,416,13,111,30,UI.T("筛选 SID","Filter SID"));Add(ft,542,13,109,30,UI.T("筛选 TSV","Filter TSV"));
   Number(input,18,109,65535,app.loaded?(int)app.actualTid:(int)app.t.Value);
   Number(start,142,134,1000000000,0);Number(length,292,106,100000,100000);length.Minimum=1;
   Number(sid,416,110,65535,(int)app.s.Value);Number(tsv,542,102,8191,0);
   fs.CheckedChanged+=(o,e)=>ClearResults();ft.CheckedChanged+=(o,e)=>ClearResults();
   var go=Add(new Button(),666,38,128,40,UI.T("生成结果","Generate"));go.FlatStyle=FlatStyle.Flat;app.Primary(go);go.Click+=(o,e)=>Generate();
   Add(summary,18,96,470,28,"");
   Add(readGame,519,88,122,36,UI.T("读取游戏","Read game")).Click+=(o,e)=>ReadGame();
   var resultsMenu=new ContextMenuStrip();
   resultsMenu.Items.Add(UI.T("采用此结果","Use this result"),null,(o,e)=>Pick());
   grid.CellMouseDown+=(o,e)=>{
    if(e.Button!=MouseButtons.Right||e.RowIndex<0||e.ColumnIndex<0)return;
    grid.CurrentCell=grid[e.ColumnIndex,e.RowIndex];
    resultsMenu.Items[0].Enabled=!app.busy;
    resultsMenu.Show(Cursor.Position);
   };
   grid.Disposed+=(o,e)=>resultsMenu.Dispose();
   Add(grid,18,136,776,361,"");grid.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
   grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.RowHeadersVisible=false;
   grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.VirtualMode=true;
   grid.BackgroundColor=Color.White;grid.GridColor=Color.Gainsboro;grid.BorderStyle=BorderStyle.FixedSingle;
   grid.RowTemplate.Height=27;grid.ColumnHeadersHeight=32;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.DefaultCellStyle.Font=new Font("Consolas",11);grid.DefaultCellStyle.SelectionBackColor=app.blue;
   grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(242,246,251);
   foreach(string name in new[]{UI.T("RNG 帧","Advances"),"TID","SID","TSV",UI.T("等待帧","Wait"),UI.T("按 A 帧（估）","A frame")}){
    int idx=grid.Columns.Add(name,name);grid.Columns[idx].SortMode=DataGridViewColumnSortMode.Programmatic;
   }
   grid.ColumnHeaderMouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)SortColumn(e.ColumnIndex);};
   grid.CellValueNeeded+=(o,e)=>{
    int j=Index(e.RowIndex);long wait=(long)rows[j]-baseAdvance;
    switch(e.ColumnIndex){
     case 0:e.Value=rows[j];break;
     case 1:e.Value=(rows[j+1]&65535).ToString("D5");break;
     case 2:e.Value=(rows[j+1]>>16).ToString("D5");break;
     case 3:e.Value=wantedShiny==0?rows[j+2].ToString("D4"):ShinyType(targetPid,rows[j+1])==2?UI.T("方块闪","Square"):UI.T("星星闪","Star");break;
     default:e.Value=baseAdvance<0?"—":wait<0?UI.T("已过","Past"):(e.ColumnIndex==4?wait:atFrame+wait+1).ToString();break;
    }
   };
   grid.CellDoubleClick+=(o,e)=>{if(e.RowIndex>=0)Pick();};
   grid.DefaultCellStyle.Font=new Font("Consolas",9);
   grid.ColumnHeadersDefaultCellStyle.Font=new Font("Microsoft YaHei UI",8);
   Controls.AddRange(new Control[]{pidLabel,clearPid});
   pidLabel.ForeColor=app.ink;
   clearPid.ForeColor=app.blue;clearPid.FlatAppearance.BorderColor=Color.FromArgb(175,190,202);
   clearPid.Click+=(o,e)=>ClearPid();
   Resize+=(o,e)=>{if(WindowState!=FormWindowState.Minimized)Relayout();};
   Shown+=(o,e)=>Relayout();readGame.Enabled=app.loaded;Relayout();
   if(app.loaded&&app.HasTid)ReadGame();else Generate();
  }
 }
}

