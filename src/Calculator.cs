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
  automation=new Form{Text="脚本与自动化"+sessionTag,Icon=Icon,BackColor=Color.White,Font=Font,
    StartPosition=FormStartPosition.Manual,ClientSize=new Size(350,612),FormBorderStyle=FormBorderStyle.Sizable};
  Attach(this);Attach(automation);
  automation.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;automation.Hide();DockVisible();}};
  BuildSteps();ReloadTiming();
  MinimumSize=new Size(510,470);ResizeRedraw=true;
  Resize+=(o,e)=>ResizeGame();ResizeGame();
  t.ValueChanged+=(o,e)=>selectedFrame=null;
  s.ValueChanged+=(o,e)=>selectedFrame=null;
  any.CheckedChanged+=(o,e)=>selectedFrame=null;
  Shown+=(o,e)=>{if(Home==null)ArrangeModules();else DockVisible();Activate();};
  FormClosed+=(o,e)=>{stopLua();if(editor!=null)editor.Dispose();automation.Dispose();if(calculator!=null)calculator.Dispose();if(Home!=null)Home.End();};
 }
 sealed class Calculator:Form {
  readonly Pilot app;
  readonly NumericUpDown input=new NumericUpDown(),start=new NumericUpDown(),length=new NumericUpDown(),sid=new NumericUpDown(),tsv=new NumericUpDown();
  readonly CheckBox fs=new CheckBox(),ft=new CheckBox();
  readonly DataGridView grid=new DataGridView();
  readonly Label summary=new Label();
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
  public void ReadGame(){
   if(app.NativeRunning&&!app.loaded){summary.Text="正在连接 mGBA…";return;}
   if(!app.loaded){summary.Text="未加载 ROM";return;}
   if(app.busy){summary.Text="搜索中";return;}
   if(!app.NativeRunning&&readTrainer(app.data)==0){summary.Text="游戏读取失败。";return;}
   if(!app.HasTid){
    baseAdvance=-1;grid.Invalidate();
    summary.Text="尚未确认表 ID";
    return;
   }
   input.Value=app.actualTid;
   uint d=idDistance(app.actualTid,app.data[0]);
   start.Value=app.data[1]==0&&d<=10000000?d+sidDelay():0;
   Generate();
   summary.Text="已读取 TID "+firstTid.ToString("D5")+"    ·    "+grid.RowCount.ToString("N0")+" 条";
  }
  uint targetPid;
  int wantedShiny;
  readonly Button clearPid=new Button{Visible=false,FlatStyle=FlatStyle.Flat};
  public void UsePid(uint pid,int kind){
   targetPid=pid;wantedShiny=kind;
   fs.Checked=ft.Checked=false;start.Value=0;
   clearPid.Text="PID "+pid.ToString("X8")+"   "+(kind==1?"星星闪":kind==2?"方块闪":"任意闪光")+"   ×";
   clearPid.Visible=true;Relayout();
   if(app.loaded&&app.HasTid)ReadGame();else Generate();
  }
  void Generate(){
   grid.RowCount=0;
   grid.Columns[3].HeaderText=wantedShiny==0?"TSV":"闪光";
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
   summary.Text=n<0?"输入超出范围":String.Format("共 {0:N0} 条    ·    推进 {1} – {2}",n,start.Value,start.Value+count-1);
  }
  void Pick(){
   if(grid.CurrentCell==null||app.busy)return;
   int i=grid.CurrentCell.RowIndex*3;
   app.any.Checked=false;app.t.Value=firstTid;app.s.Value=rows[i+1]>>16;
   bool ready=app.loaded&&app.HasTid&&app.actualTid==firstTid&&app.data[1]==0;
   app.selectedFrame=ready?(uint?)rows[i]:null;
   app.progress.Text="已选择 推进 "+rows[i];
   app.status.Text="在博士最后一句点击生成里 ID。编辑 ID 将解除推进数锁定。";
   if(!ready)app.status.Text="先在取名界面生成目标表 ID，再到博士最后一句读取游戏。";
   app.SelectPage(ready);app.ShowTools();
  }
  public void Compact(int width,int height){
   MinimumSize=new Size(390,335);
   Size=new Size(width,height);
   Relayout();
  }
  void Relayout(){
   int w=ClientSize.Width;
   int col=(w-40)/3;
   for(int i=0;i<3;i++){
    Controls[i].SetBounds(10+i*(col+10),8,col,22);
    Controls[5+i].SetBounds(10+i*(col+10),32,col,30);
   }
   fs.SetBounds(10,65,col,25);ft.SetBounds(20+col,65,col,25);
   sid.SetBounds(10,92,col,30);tsv.SetBounds(20+col,92,col,30);
   Controls[10].SetBounds(30+2*col,88,col,36);
   Controls[12].SetBounds(10,129,col,32);Controls[13].SetBounds(20+col,129,2*col+10,32);
   int shift=clearPid.Visible?34:0;
   clearPid.SetBounds(10,164,w-20,32);
   summary.SetBounds(10,165+shift,w-20,24);
   grid.SetBounds(8,190+shift,w-16,ClientSize.Height-198-shift);


   grid.Columns[5].HeaderText="按 A 帧";

  }
  public Calculator(Pilot parent){
   app=parent;Icon=app.Icon;Font=app.Font;Text="PokéFinder"+parent.sessionTag+"  /  绿宝石";
   BackColor=Color.White;ClientSize=new Size(814,558);MinimumSize=Size;
   StartPosition=FormStartPosition.CenterScreen;
   Add(new Label(),18,17,110,25,"表 ID  TID");
   Add(new Label(),142,17,120,25,"起始推进");
   Add(new Label(),292,17,102,25,"搜索数量");
   Add(fs,416,13,111,30,"筛选 SID");Add(ft,542,13,109,30,"筛选 TSV");
   Number(input,18,109,65535,app.loaded?(int)app.actualTid:(int)app.t.Value);
   Number(start,142,134,1000000000,0);Number(length,292,106,100000,100000);length.Minimum=1;
   Number(sid,416,110,65535,(int)app.s.Value);Number(tsv,542,102,8191,0);
   fs.CheckedChanged+=(o,e)=>ClearResults();ft.CheckedChanged+=(o,e)=>ClearResults();
   var go=Add(new Button(),666,38,128,40,"生成结果");go.FlatStyle=FlatStyle.Flat;app.Primary(go);go.Click+=(o,e)=>Generate();
   Add(summary,18,96,470,28,"");
   Add(new Button(),519,88,122,36,"读取游戏").Click+=(o,e)=>ReadGame();
   Add(new Button(),650,88,144,36,"采用选中结果").Click+=(o,e)=>Pick();
   Add(grid,18,136,776,361,"");grid.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
   grid.ReadOnly=true;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.RowHeadersVisible=false;
   grid.MultiSelect=false;grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.VirtualMode=true;
   grid.BackgroundColor=Color.White;grid.GridColor=Color.Gainsboro;grid.BorderStyle=BorderStyle.FixedSingle;
   grid.RowTemplate.Height=27;grid.ColumnHeadersHeight=32;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
   grid.DefaultCellStyle.Font=new Font("Consolas",11);grid.DefaultCellStyle.SelectionBackColor=app.blue;
   grid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(242,246,251);
   foreach(string name in new[]{"推进","TID","SID","TSV","等待帧","按 A 帧（估）"}){
    int idx=grid.Columns.Add(name,name);grid.Columns[idx].SortMode=DataGridViewColumnSortMode.NotSortable;
   }
   grid.CellValueNeeded+=(o,e)=>{
    int j=e.RowIndex*3;long wait=(long)rows[j]-baseAdvance;
    switch(e.ColumnIndex){
     case 0:e.Value=rows[j];break;
     case 1:e.Value=(rows[j+1]&65535).ToString("D5");break;
     case 2:e.Value=(rows[j+1]>>16).ToString("D5");break;
     case 3:e.Value=wantedShiny==0?rows[j+2].ToString("D4"):ShinyType(targetPid,rows[j+1])==2?"方块闪":"星星闪";break;
     default:e.Value=baseAdvance<0?"—":wait<0?"已过":(e.ColumnIndex==4?wait:atFrame+wait+1).ToString();break;
    }
   };
   grid.CellDoubleClick+=(o,e)=>{if(e.RowIndex>=0)Pick();};
   grid.DefaultCellStyle.Font=new Font("Consolas",9);
   grid.ColumnHeadersDefaultCellStyle.Font=new Font("Microsoft YaHei UI",8);
   Controls.Add(clearPid);
   clearPid.Click+=(o,e)=>{wantedShiny=0;clearPid.Visible=false;Relayout();Generate();};
   Resize+=(o,e)=>{if(WindowState!=FormWindowState.Minimized)Relayout();};
   if(app.loaded&&app.HasTid)ReadGame();else Generate();
  }
 }
}

