using System.Collections.Generic;
﻿using System;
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
 sealed class IdListBox:TextBox {
  readonly ToolTip tip=new ToolTip();
  public readonly HashSet<uint> Values=new HashSet<uint>();
  public readonly List<uint> Items=new List<uint>();
  public uint Value{set{Text=value.ToString();}}
  public IdListBox(){
   Text="0";
   Multiline=true;AcceptsReturn=true;WordWrap=false;ScrollBars=ScrollBars.Vertical;
   tip.SetToolTip(this,UI.T("每行输入一项","One entry per line"));
  }
  protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
  public bool Parse(Label message,string name,uint max=65535){
   Values.Clear();Items.Clear();
   foreach(string word in Lines){
    if(word.Length==0)continue;
    uint v;
    if(!uint.TryParse(word,System.Globalization.NumberStyles.None,null,out v)||v>max){Items.Clear();break;}
    if(Values.Add(v))Items.Add(v);
   }
   if(Items.Count>0)return true;
   message.Text=name+"  0–"+max+UI.T("，每行输入一项"," (one per line)");
   Focus();SelectAll();return false;
  }
 }
 sealed class IdFilterPanel:Panel {
  public readonly TextBox Editor=new TextBox{Multiline=true,AcceptsReturn=true,WordWrap=false,ScrollBars=ScrollBars.Vertical,Font=new Font("Consolas",11)};
  public readonly List<uint> Tids=new List<uint>(),Sids=new List<uint>(),Pairs=new List<uint>();
  readonly HashSet<uint> tids=new HashSet<uint>(),sids=new HashSet<uint>(),pairs=new HashSet<uint>(),tsvs=new HashSet<uint>();
  readonly string[] names={"TID","SID","TID/SID","PID","TSV"};
  readonly RadioButton[] modes=new RadioButton[5];
  public int Mode;
  public IdFilterPanel(){
   Controls.Add(Editor);
   for(int i=0;i<5;i++){
    int key=i;
    var b=modes[i]=new RadioButton{Text=names[i],AutoSize=true};
    Controls.Add(b);
    b.CheckedChanged+=(o,e)=>{if(b.Checked){Mode=key;Editor.Clear();}};
   }
   modes[0].Checked=true;
   // Re-measure when inherited fonts or monitor scaling change.
   Layout+=(o,e)=>{
    int left=0;
    for(int i=0;i<modes.Length;i++){
     var button=modes[i];
     Size size=button.GetPreferredSize(Size.Empty);
     button.Location=new Point(0,Math.Max(0,((2*i+1)*Height/modes.Length-size.Height)/2));
     left=Math.Max(left,Math.Max(button.Width,size.Width));
    }
    left+=Math.Max(6,Font.Height/3);
    Editor.SetBounds(left,0,Math.Max(1,ClientSize.Width-left),ClientSize.Height);
   };
  }
  public void Set(int mode,string text){modes[mode].Checked=true;Editor.Text=text;}
  static bool Id(string word,out uint v){
   return uint.TryParse(word,System.Globalization.NumberStyles.None,null,out v)&&v<=65535;
  }
  public bool Parse(Label label){
   Tids.Clear();Sids.Clear();Pairs.Clear();tids.Clear();sids.Clear();pairs.Clear();tsvs.Clear();
   int line=0;
   foreach(string word in Editor.Lines){
    line++;
    if(word.Length==0)continue;
    uint a,b;
    if(Mode==2){
     var parts=word.Split('/');
     if(parts.Length==2&&Id(parts[0],out a)&&Id(parts[1],out b)){
      uint pair=a|(b<<16);
      if(pairs.Add(pair))Pairs.Add(pair);
      if(tids.Add(a))Tids.Add(a);
      if(sids.Add(b))Sids.Add(b);
      continue;
     }
    }else if(Mode==3){
     if(word.Length<=8&&uint.TryParse(word,System.Globalization.NumberStyles.HexNumber,null,out a)){
      tsvs.Add(((a>>16)^(a&65535))>>3);continue;
     }
    }else if(Id(word,out a)&&(Mode!=4||a<=8191)){
     if(Mode==0&&tids.Add(a))Tids.Add(a);
     if(Mode==1&&sids.Add(a))Sids.Add(a);
     if(Mode==4)tsvs.Add(a);
     continue;
    }
    label.Text=names[Mode]+" · "+UI.T("第 "+line+" 行格式错误","Invalid line "+line);
    Editor.Focus();Editor.Select(Editor.GetFirstCharIndexFromLine(line-1),word.Length);return false;
   }
   return true;
  }
  public bool Match(uint pair){
   if(pairs.Count!=0)return pairs.Contains(pair);
   return (tids.Count==0||tids.Contains(pair&65535))&&(sids.Count==0||sids.Contains(pair>>16))&&
    (tsvs.Count==0||tsvs.Contains(((pair>>16)^(pair&65535))>>3));
  }
 }
 sealed class Calculator:Form {
  readonly Pilot app;
  readonly NumericUpDown start=new NumericUpDown(),length=new NumericUpDown();
  readonly NumericUpDown input=new NumericUpDown();
  readonly IdFilterPanel filter=new IdFilterPanel();
  readonly Label[] captions=new Label[3];
  readonly Label randomTitle=new Label(),filterTitle=new Label();
  readonly Button go=new Button();
  bool Includes(uint id){return filter.Tids.Count==0?input.Value==id:filter.Tids.Contains(id);}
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
   Add(n,x,48,w,30,"0");n.Maximum=limit;n.Value=value;n.Font=new Font("Consolas",11);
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
  // Passive updates must not replace the selected PID search with the old save.
  public void SyncTrainer(){
   if(rows==null||grid.RowCount==0||app.data[1]==0&&app.HasTid&&!Includes(app.actualTid)){
    ReadGame();return;
   }
   baseAdvance=-1;
   if(app.HasTid&&app.data[1]==0&&Includes(app.actualTid)){
    uint d=idDistance(app.actualTid,app.data[0]);
    if(d<=10000000){baseAdvance=d+sidDelay();atFrame=app.nativeFrame;}
    if(grid.CurrentCell!=null){
     int i=Index(grid.CurrentCell.RowIndex);
     if(app.t.Value==app.actualTid&&(rows[i+1]&65535)==app.actualTid&&app.s.Value==(rows[i+1]>>16))app.selectedFrame=rows[i];
    }
   }
   grid.Invalidate();
  }
  public void ReadGame(){
   readGame.Enabled=app.loaded;
   if(app.NativeRunning&&!app.loaded){summary.Text=UI.T("正在连接 mGBA…","Connecting…");return;}
   if(!app.loaded){summary.Text=UI.T("未加载 ROM","No ROM loaded");return;}
   if(app.busy){summary.Text=UI.T("搜索中","Searching");return;}
   if(!app.NativeRunning&&readTrainer(app.data)==0){summary.Text=UI.T("游戏读取失败。","Read failed");return;}
   if(!app.HasTid){
    baseAdvance=-1;grid.Invalidate();
    summary.Text=UI.T("尚未确认 TID","Waiting for TID");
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
   string shiny=kind==1?UI.T("星星","Star"):kind==2?UI.T("方块","Square"):UI.T("星星/方块","Any shiny");
   pidLabel.Text=UI.T("目标 PID  ","Target PID  ")+pid.ToString("X8")+"    "+shiny;
   pidLabel.Visible=clearPid.Visible=true;Relayout();
  }
  void ClearPid(){
   app.plan=null;
   if(planFilter){filter.Set(0,"");start.Value=0;length.Value=100000;}
   planFilter=false;wantedShiny=0;
   pidLabel.Visible=clearPid.Visible=false;
   Relayout();Generate();
  }
  public void PlanIds(StarterPlan item){
   SetPid(item.Pid,item.Kind);
   planFilter=true;
   input.Value=item.Tid;start.Value=item.Advance;length.Value=1;
   filter.Set(1,item.Sid.ToString());Generate();
  }
  public void UsePid(uint pid,int kind){
   app.plan=null;
   if(planFilter)length.Value=100000;
   planFilter=false;
   SetPid(pid,kind);
   filter.Set(0,"");start.Value=0;
   if(app.loaded&&app.HasTid)ReadGame();else Generate();
  }
  void Generate(){
   grid.RowCount=0;
   order=null;foreach(DataGridViewColumn c in grid.Columns)c.HeaderCell.SortGlyphDirection=SortOrder.None;
   grid.Columns[3].HeaderText=wantedShiny==0?"TSV":UI.T("异色","Shiny");
   if(!filter.Parse(summary))return;
   firstTid=(uint)input.Value;
   var ids=filter.Tids.Count==0?new List<uint>{firstTid}:filter.Tids;
   int count=(int)length.Value,n=0;
   if((long)count*ids.Count>1000000){
    summary.Text=UI.T("TID 数量 × 搜索数量不能超过 1,000,000","TIDs × count must not exceed 1,000,000");return;
   }
   rows=new uint[count*ids.Count*3];
   uint[] batch=new uint[count*3];
   foreach(uint id in ids){
    int size=idRows(id,(uint)start.Value,(uint)count,-1,-1,batch);
    if(size<0){summary.Text=UI.T("输入超出范围","Invalid range");return;}
    for(int j=0;j<size*3;j+=3){
     uint pair=batch[j+1];
     if(!filter.Match(pair))continue;
     if(wantedShiny!=0){
      int type=ShinyType(targetPid,pair);
      if(wantedShiny==3?type==0:type!=wantedShiny)continue;
     }
     Array.Copy(batch,j,rows,n++*3,3);
    }
   }
   baseAdvance=-1;
   if(app.loaded&&app.HasTid&&Includes(app.actualTid)&&app.data[1]==0){
    uint d=idDistance(app.actualTid,app.data[0]);
    if(d<=10000000){baseAdvance=d+sidDelay();atFrame=app.NativeRunning?app.nativeFrame:frameNumber();}
   }
   grid.RowCount=Math.Max(0,n);
   summary.Text=n<0?UI.T("输入超出范围","Invalid range"):String.Format(UI.T("{0:N0} 条    RNG {1} – {2}","{0:N0} results    Advances {1} – {2}"),n,start.Value,start.Value+count-1);
  }
  void Pick(){
   if(grid.CurrentCell==null||app.busy)return;
   int i=Index(grid.CurrentCell.RowIndex);
   uint picked=rows[i+1]&65535;
   if(app.plan!=null&&(picked!=app.plan.Tid||rows[i]!=app.plan.Advance))app.plan=null;
   app.any.Checked=false;app.t.Value=picked;app.s.Value=rows[i+1]>>16;
   bool ready=app.loaded&&app.HasTid&&app.actualTid==picked&&app.data[1]==0;
   app.selectedFrame=ready||!app.HasTid||app.data[1]!=0?(uint?)rows[i]:null;
   app.progress.Text=UI.T("已选择 RNG 帧 ","Selected advance ")+rows[i];
   app.status.Text=UI.T("在博士最后一句点击生成 SID。编辑 ID 将解除帧数锁定。","Generate SID at the last prompt.");
   if(!ready)app.status.Text=UI.T("先在取名界面生成目标 TID，再到博士最后一句读取游戏。","Generate TID first.");
   app.SelectPage(ready);app.ShowTools();
  }
  public void Compact(int width,int height){
   MinimumSize=new Size(420,408);
   Size=new Size(width,height);
   Relayout();
  }
  void Relayout(){
   int w=ClientSize.Width;
   int split=Math.Min(w/2,w-214);
   randomTitle.SetBounds(10,6,split-12,23);filterTitle.SetBounds(split+5,6,split-15,23);
   filter.SetBounds(split+5,34,w-split-15,152);
   var fields=new Control[]{input,start,length};
   int label=Math.Min(112,split-98);
   for(int i=0;i<3;i++){
    captions[i].SetBounds(10,34+i*38,label,35);
    fields[i].SetBounds(label+10,34+i*38,split-label-20,30);
   }
   go.SetBounds(10,150,split-20,36);
   readGame.SetBounds(10,194,106,32);
   summary.SetBounds(122,199,w-130,26);
   int shift=wantedShiny!=0?40:0;
   pidLabel.SetBounds(10,231,w-126,32);clearPid.SetBounds(w-108,231,98,32);
   grid.SetBounds(8,233+shift,w-16,Math.Max(60,ClientSize.Height-241-shift));
   grid.Columns[5].HeaderText=UI.T("按 A 帧","Press A");

  }
  public Calculator(Pilot parent){
   app=parent;Icon=app.Icon;Font=app.Font;Text=Library.GameName(app.romCode.Substring(0,3))+UI.T(" TID/SID 乱数"," TID/SID")+parent.sessionTag;
   BackColor=Color.White;ClientSize=new Size(486,536);MinimumSize=new Size(420,408);
   StartPosition=FormStartPosition.CenterScreen;
   Add(randomTitle,0,0,1,1,UI.T("乱数信息","RNG Info"));
   Add(filterTitle,0,0,1,1,UI.T("筛选项","Filters"));
   randomTitle.Font=filterTitle.Font=new Font(Font,FontStyle.Bold);
   var labels=new[]{"TID",UI.T("初始帧","Initial Advances"),UI.T("搜索数量","Count")};
   for(int i=0;i<3;i++)captions[i]=Add(new Label(),0,0,1,1,labels[i]);
   Number(input,18,109,65535,app.loaded?(int)app.actualTid:(int)app.t.Value);
   Number(start,142,134,1000000000,0);Number(length,292,106,100000,100000);length.Minimum=1;
   Controls.Add(filter);filter.Editor.TextChanged+=(o,e)=>ClearResults();
   Add(go,0,0,1,1,UI.T("生成","Generate"));go.FlatStyle=FlatStyle.Flat;app.Primary(go);go.Click+=(o,e)=>Generate();
   Add(summary,18,96,470,28,"");
   Add(readGame,519,88,122,36,UI.T("读取游戏","Read game")).Click+=async (o,e)=>{
    if(await app.ReadGbaFrame(this))ReadGame();
   };
   var resultsMenu=new ContextMenuStrip{Font=Font};
   var useResult=resultsMenu.Items.Add(UI.T("采用此结果","Use this result"),null,(o,e)=>Pick());
   grid.ContextMenuStrip=resultsMenu;
   resultsMenu.Opening+=(o,e)=>useResult.Enabled=!app.busy&&grid.CurrentCell!=null&&grid.CurrentCell.Selected;
   grid.CellMouseDown+=(o,e)=>{
    if(e.Button!=MouseButtons.Right||e.RowIndex<0||e.ColumnIndex<0)return;
    grid.CurrentCell=grid[e.ColumnIndex,e.RowIndex];
   };
   grid.MouseDown+=(o,e)=>{
    if(e.Button==MouseButtons.Right&&grid.HitTest(e.X,e.Y).Type!=DataGridViewHitTestType.Cell)grid.ClearSelection();
   };
   grid.Disposed+=(o,e)=>resultsMenu.Dispose();
   Add(grid,18,136,776,361,"");grid.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
   ResultExport.Attach(grid);
   grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.RowHeadersVisible=false;
   grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.VirtualMode=true;
   grid.BackgroundColor=Color.White;grid.GridColor=Color.Gainsboro;grid.BorderStyle=BorderStyle.FixedSingle;
   grid.RowTemplate.Height=27;grid.ColumnHeadersHeight=32;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.DefaultCellStyle.Font=new Font("Consolas",11);grid.DefaultCellStyle.SelectionBackColor=app.blue;
   grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(242,246,251);
   foreach(string name in new[]{UI.T("帧数","Advances"),"TID","SID","TSV",UI.T("等待帧","Wait"),UI.T("按 A 帧（估）","A frame")}){
    int idx=grid.Columns.Add(name,name);grid.Columns[idx].SortMode=DataGridViewColumnSortMode.Programmatic;
   }
   grid.ColumnHeaderMouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)SortColumn(e.ColumnIndex);};
   grid.CellValueNeeded+=(o,e)=>{
    int j=Index(e.RowIndex);long wait=(long)rows[j]-baseAdvance;
    switch(e.ColumnIndex){
     case 0:e.Value=rows[j];break;
     case 1:e.Value=(rows[j+1]&65535).ToString("D5");break;
     case 2:e.Value=(rows[j+1]>>16).ToString("D5");break;
     case 3:e.Value=wantedShiny==0?rows[j+2].ToString("D4"):ShinyType(targetPid,rows[j+1])==2?UI.T("方块","Square"):UI.T("星星","Star");break;
     default:e.Value=baseAdvance<0||(rows[j+1]&65535)!=app.actualTid?"—":wait<0?UI.T("已过","Past"):(e.ColumnIndex==4?wait:atFrame+wait+1).ToString();break;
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

