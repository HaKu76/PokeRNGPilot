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
  readonly Label summary=new Label(),note=new Label();
  uint[] rows;uint firstTid,atFrame;long baseAdvance=-1;
  T Add<T>(T c,int x,int y,int w,int h,string txt) where T:Control{
   c.SetBounds(x,y,w,h);c.Text=txt;Controls.Add(c);return c;
  }
  void Number(NumericUpDown n,int x,int w,int limit,int value){
   Add(n,x,48,w,30,"0");n.Maximum=limit;n.Value=value;n.Font=new Font("Consolas",13);
   n.ValueChanged+=(o,e)=>ClearResults();
  }
  void ClearResults(){grid.RowCount=0;summary.Text="参数已改变，请重新生成。";}
  [DllImport("pilot_desktop.dll")] static extern int readTrainer([Out]uint[] values);
  public void ReadGame(){
   if(!app.loaded){note.Text="当前窗口未加载 ROM。请核对模拟器与计算器标题中的编号。";return;}
   if(app.busy){note.Text="正在搜索，请等待命中或停止后再读取。";return;}
   if(readTrainer(app.data)==0){note.Text="游戏读取失败。";return;}
   if(!app.HasTid){
    baseAdvance=-1;grid.Invalidate();
    summary.Text="尚未确认表 ID";
    note.Text="取名后自动同步，也可以输入表 ID 离线计算。";return;
   }
   input.Value=app.actualTid;
   uint d=idDistance(app.actualTid,app.data[0]);
   start.Value=app.data[1]==0&&d<=10000000?d+sidDelay():0;
   Generate();
   summary.Text="已读取 TID "+firstTid.ToString("D5")+"    ·    "+grid.RowCount.ToString("N0")+" 条";
   if(baseAdvance<0)note.Text="已读取游戏。按键帧仅在表 ID 生成后、里 ID 写入前估算。";
  }
  void Generate(){
   grid.RowCount=0;
   firstTid=(uint)input.Value;
   int count=(int)length.Value;
   rows=new uint[count*3];
   int n=idRows(firstTid,(uint)start.Value,(uint)count,fs.Checked?(int)sid.Value:-1,ft.Checked?(int)tsv.Value:-1,rows);
   baseAdvance=-1;
   if(app.loaded&&app.HasTid&&firstTid==app.actualTid&&app.data[1]==0){
    uint d=idDistance(firstTid,app.data[0]);
    if(d<=10000000){baseAdvance=d+sidDelay();atFrame=frameNumber();}
   }
   grid.RowCount=Math.Max(0,n);
   summary.Text=n<0?"输入超出范围":String.Format("共 {0:N0} 条    ·    PF 推进 {1} – {2}",n,start.Value,start.Value+count-1);
   note.Text=baseAdvance<0?"离线计算。载入对应游戏并停在博士最后一句，点击「读取游戏」估算按键帧。":
     "快照帧 "+atFrame+"   ·   PF 起点 "+baseAdvance+"   ·   按键帧按日版最后一句、延迟 "+sidDelay()+" 推进估算";
  }
  void Pick(){
   if(grid.CurrentCell==null||app.busy)return;
   int i=grid.CurrentCell.RowIndex*3;
   app.any.Checked=false;app.t.Value=firstTid;app.s.Value=rows[i+1]>>16;
   app.selectedFrame=rows[i];
   app.progress.Text="已选择 PF 推进 "+rows[i];
   app.status.Text="在博士最后一句点击生成里 ID。编辑 ID 将解除推进数锁定。";
   app.SelectPage(true);app.ShowTools();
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
   summary.SetBounds(10,165,w-20,24);
   grid.SetBounds(8,190,w-16,ClientSize.Height-241);


   grid.Columns[5].HeaderText="按 A 帧";
   note.SetBounds(10,ClientSize.Height-48,w-20,48);

  }
  public Calculator(Pilot parent){
   app=parent;Icon=app.Icon;Font=app.Font;Text="PF 计算器"+parent.sessionTag+"  /  绿宝石";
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
   foreach(string name in new[]{"PF 推进","TID","SID","TSV","等待帧","按 A 帧（估）"}){
    int idx=grid.Columns.Add(name,name);grid.Columns[idx].SortMode=DataGridViewColumnSortMode.NotSortable;
   }
   grid.CellValueNeeded+=(o,e)=>{
    int j=e.RowIndex*3;long wait=(long)rows[j]-baseAdvance;
    switch(e.ColumnIndex){
     case 0:e.Value=rows[j];break;
     case 1:e.Value=(rows[j+1]&65535).ToString("D5");break;
     case 2:e.Value=(rows[j+1]>>16).ToString("D5");break;
     case 3:e.Value=rows[j+2].ToString("D4");break;
     default:e.Value=baseAdvance<0?"—":wait<0?"已过":(e.ColumnIndex==4?wait:atFrame+wait+1).ToString();break;
    }
   };
   grid.CellDoubleClick+=(o,e)=>{if(e.RowIndex>=0)Pick();};
   Add(note,18,510,778,42,"");note.ForeColor=app.muted;note.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   grid.DefaultCellStyle.Font=new Font("Consolas",9);
   grid.ColumnHeadersDefaultCellStyle.Font=new Font("Microsoft YaHei UI",8);
   note.Font=new Font("Microsoft YaHei UI",8);
   Resize+=(o,e)=>{if(WindowState!=FormWindowState.Minimized)Relayout();};
   if(app.loaded)ReadGame();else note.Text="打开 ROM 后自动同步，或输入 TID 离线生成。";
  }
 }
}

