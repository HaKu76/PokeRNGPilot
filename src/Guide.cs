using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;

public partial class Pilot {
 sealed class MultiFilter:Button {
  readonly ToolStripDropDown menu=new ToolStripDropDown{Padding=Padding.Empty};
  readonly CheckBox[] checks;
  readonly string[] items;
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   int x=Width-16,y=Height/2;
   using(var pen=new Pen(Enabled?Color.FromArgb(60,71,80):Color.Gray,1.5f))
    e.Graphics.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
  }
  public int Mask {get;private set;}
  public event EventHandler Changed;
  public MultiFilter(string name,string[] choices){
   items=choices;AccessibleName=name;
   FlatStyle=FlatStyle.Flat;
   FlatAppearance.BorderColor=SystemColors.ControlDark;
   FlatAppearance.MouseOverBackColor=Color.FromArgb(234,245,250);
   Padding=new Padding(3,0,20,0);TextAlign=ContentAlignment.MiddleLeft;Cursor=Cursors.Hand;
   AccessibleRole=AccessibleRole.ComboBox;
   bool nature=choices==natures;
   var panel=new Panel{BackColor=Color.White,Font=new Font("Microsoft YaHei UI",9)};
   var stats=UI.T("攻击 防御 速度 特攻 特防","Atk Def Spe SpA SpD").Split(' ');
   int nameWidth=0,statWidth=0;
   foreach(string item in items)nameWidth=Math.Max(nameWidth,TextRenderer.MeasureText(item,panel.Font).Width+24);
   foreach(string stat in stats)statWidth=Math.Max(statWidth,TextRenderer.MeasureText("−"+stat,panel.Font).Width+2);
   int rows=(items.Length+2)/2,w=nature?nameWidth+2*statWidth+10:Math.Max(74,nameWidth+14);
   panel.Size=new Size(2*w+16,rows*28+12);
   panel.Paint+=(o,e)=>{
    var r=panel.ClientRectangle;
    using(var pen=new Pen(Color.FromArgb(110,122,134)))
     e.Graphics.DrawRectangle(pen,0,0,r.Width-1,r.Height-1);
    e.Graphics.DrawLine(Pens.Gainsboro,r.Width/2,8,r.Width/2,r.Height-9);
   };
   checks=new CheckBox[items.Length+1];
   for(int j=0;j<checks.Length;j++){
    int index=j-1;
    var box=checks[j]=new CheckBox{AutoCheck=false,Text=index<0?UI.T("全部","All"):items[index],Cursor=Cursors.Hand};
    int x=8+(j/rows)*w,y=6+(j%rows)*28;
    box.SetBounds(x,y,w-10,28);
    box.Click+=(o,e)=>SetMask(index<0?0:Mask^(1<<index));
    panel.Controls.Add(box);
    if(nature&&index>=0){
     box.Width=nameWidth;
     int up=index/5,down=index%5;
     bool neutral=up==down;
     box.AccessibleName=items[index]+" "+(neutral?UI.T("无修正","Neutral"):"+"+stats[up]+" −"+stats[down]);
     for(int part=0;part<(neutral?1:2);part++){
      var effect=new Label{Text=neutral?UI.T("无修正","Neutral"):part==0?"+"+stats[up]:"−"+stats[down],
       TextAlign=ContentAlignment.MiddleLeft,Cursor=Cursors.Hand,
       ForeColor=neutral?Color.DimGray:part==0?Color.FromArgb(182,44,55):Color.FromArgb(34,87,178)};
      effect.SetBounds(x+nameWidth+part*statWidth,y,neutral?statWidth*2:statWidth,28);
      effect.Click+=(o,e)=>SetMask(Mask^(1<<index));
      panel.Controls.Add(effect);
     }
    }
   }
   menu.Items.Add(new ToolStripControlHost(panel){Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false,Size=panel.Size});
   SetMask(0);
   Click+=(o,e)=>menu.Show(this,0,Height+1);
   KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down||e.KeyCode==Keys.F4){menu.Show(this,0,Height+1);e.Handled=true;}};
   Disposed+=(o,e)=>menu.Dispose();
  }
  public void SetMask(int value){
   Mask=value==(1<<items.Length)-1?0:value;
   var names=new List<string>();
   checks[0].Checked=Mask==0;
   for(int i=0;i<items.Length;i++){
    bool active=(Mask&(1<<i))!=0;
    checks[i+1].Checked=active;
    if(active)names.Add(items[i]);
   }
   Text=names.Count==0?UI.T("任意","Any"):names.Count==1?names[0]:UI.T("已选 ","Selected ")+names.Count;
   if(Changed!=null)Changed(this,EventArgs.Empty);
  }
 }
 int romRevision;
 string staticPath,romCode="BPEJ",saveText="";
 uint? savedTrainer;
 uint? StaticTrainer{get{return loaded&&HasTrainerIds?(uint?)data[1]:savedTrainer;}}
 Label liveLine,monLine;
 Form staticTools;
 Action renderStats;
 Action<int> guideStep;
 int guidePage;
 string livePokemon="-|-";
 void HideStaticSession(){
  monitoring=starterActive=false;
  if(starterWindow==null||starterWindow.IsDisposed)return;
  starterWindow.Hide();
  livePokemon="-|-";liveLine.Text=monLine.Text=starterStatus.Text="";
  guideStep(0);
 }
 internal void CloseStaticWindow(){
  if(starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Dispose();
 }
 internal void SetStaticRom(string path){
  if(staticPath!=path&&field!=null&&!field.IsDisposed)field.Close();
  if(staticPath!=path&&starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Dispose();
  if(staticPath!=path&&calculator!=null&&!calculator.IsDisposed)calculator.Dispose();
  livePokemon="-|-";staticPath=path;
  using(var file=File.OpenRead(path)){
   file.Position=172;var code=new byte[4];file.Read(code,0,4);romCode=System.Text.Encoding.ASCII.GetString(code);
   file.Position=188;romRevision=file.ReadByte();
  }
  savedTrainer=null;saveText=romCode+"    "+UI.T("无存档","No save");
  try{
   string file=Library.ExistingSave(path,romCode);
   if(!File.Exists(file)||!EmeraldSaveSize(new FileInfo(file).Length))return;
   byte[] bytes=File.ReadAllBytes(file);
   uint latest=0;
   for(int i=0;i<28*4096;i+=4096){
    if(BitConverter.ToUInt16(bytes,i+4084)!=0||BitConverter.ToUInt32(bytes,i+4088)!=0x08012025)continue;
    uint seq=BitConverter.ToUInt32(bytes,i+4092),sum=0;
    for(int j=0;j<(Frlg?0xf24:RubySapphire?0x890:0xf2c);j+=4)sum=unchecked(sum+BitConverter.ToUInt32(bytes,i+j));
    if((ushort)(sum+(sum>>16))!=BitConverter.ToUInt16(bytes,i+4086))continue;
    if(savedTrainer.HasValue&&unchecked((int)(seq-latest))<=0)continue;
    latest=seq;savedTrainer=BitConverter.ToUInt32(bytes,i+10);
    saveText=String.Format("{0}    TID {1:D5}    SID {2:D5}    {3:D2}:{4:D2}:{5:D2}",romCode,
     savedTrainer.Value&65535,savedTrainer.Value>>16,BitConverter.ToUInt16(bytes,i+14),bytes[i+16],bytes[i+17]);
   }
  }catch(IOException){saveText=UI.T("存档读取失败","Save unavailable");}
 }
 static uint[] ParsePokemon(string record){
  string[] parts=record.Split(' ');
  if(parts.Length!=10)return null;
  uint[] v=new uint[10];
  for(int i=0;i<10;i++)if(!UInt32.TryParse(parts[i],out v[i]))return null;
  return v;
 }
 static int[] PokemonIVs(uint packed){
  // GBA stores Speed before SpA and SpD. Display Speed last, as in the calculator.
  return Array.ConvertAll(new[]{0,5,10,20,25,15},shift=>(int)(packed>>shift)&31);
 }
 void UpdateStaticLive(long advance,string report){
  if(refreshSeed!=null)refreshSeed();
  if(liveLine==null||liveLine.IsDisposed)return;
  liveLine.Text=UI.T("帧 ","Frame ")+nativeFrame.ToString("N0")+"     RNG "+advance.ToString("N0")+"\n"+UI.T("当前 Seed ","Live seed ")+data[0].ToString("X8")+
   (paintingTimer.HasValue?UI.T("   绘画 ","   Timer ")+paintingTimer.Value.ToString("X4"):"");
  if(report!=livePokemon&&report.Contains("|")){
   livePokemon=report;
   if(guidePage==2)renderStats();
  }
  if(RubySapphire||Frlg)liveLine.Text+="    "+UI.T("初始 ","Init ")+GbaOrigin.ToString("X4");
  if(HasTrainerIds)monLine.Text=String.Format("{0}    TID {1:D5}    SID {2:D5}",romCode,data[1]&65535,data[1]>>16);
 }
 static string GuideFile(string code,Encounter item){
  if(code=="BPGJ"&&item.Source==3)return Path.Combine(Resource(@"assets\guides"),code,"roamer.png");
  string name=code=="BPRJ"&&item.Source==1&&(item.Species==1||item.Species==4||item.Species==7)
   ?"starters.png":item.Source+"-"+item.Species+".png";
  string file=Path.Combine(Resource(@"assets\guides"),code,name);
  return file;
 }
 void AddGuide(Form form,ListView grid,ComboBox species,Button run,Label offsetTitle,Encounter[] entries,Func<int> plannedShiny,Func<bool> searchFlow,Func<bool> needsSeed){
  var tools=staticTools=new Form{Text=UI.T("脚本与自动化","Scripts and Automation")+sessionTag,
   Icon=Icon,Font=form.Font,BackColor=Color.White,ClientSize=new Size(302,650),
   StartPosition=FormStartPosition.Manual,MaximizeBox=false};
  tools.MinimumSize=tools.Size;
  Attach(tools);
  var color=UI.Primary;
  var muted=Color.FromArgb(76,88,99);
  Func<Control,string,int,int,int,int,Label> label=(parent,text,x,y,w,h)=>{
   var l=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
   l.SetBounds(x,y,w,h);parent.Controls.Add(l);return l;
  };
  var pages=new Panel[3];
  var steps=RubySapphire||Frlg?new StepRail(tools,romCode,UI.T("目标","Target"),Frlg?"Seed":"RTC",UI.T("等待","Wait"),UI.T("核对","Verify")):new StepRail(tools,romCode,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
  staticRtc=RubySapphire||Frlg?new RsStep(this,tools,steps):null;
  var previous=ActionBtn(tools,UI.T("上一步","Back"),()=>{
   if(starterActive||guidePage==0)return;
   if(guidePage==1&&staticRtc!=null&&searchFlow()&&grid.SelectedItems.Count==1){
    uint targetSeed=(uint)grid.SelectedItems[0].Tag;
    guideStep(0);ChooseRs(form,targetSeed,false,setStaticOrigin);
   }else guideStep(guidePage-1);
  });
  for(int i=0;i<3;i++){
   var page=pages[i]=new Panel();page.SetBounds(12,56,278,384);tools.Controls.Add(page);
  }
  var summary=label(pages[0],"",0,0,278,40);
  summary.Font=new Font(form.Font,FontStyle.Bold);
  var target=label(pages[0],"",0,54,278,178);target.TextAlign=ContentAlignment.TopLeft;
  Action refreshTarget=()=>{
   if(staticRtc!=null&&!staticRtc.Visible)steps.ShowSeedStep(searchFlow()||needsSeed());
   string nextText=staticRtc!=null&&needsSeed()?(Frlg?UI.T("选择 Seed","Select seed"):UI.T("选择 RTC","RTC")):UI.T("下一步","Next");
   int wanted=plannedShiny();
   if(guidePage==0){
    run.Enabled=grid.SelectedItems.Count==1;
    run.Text=wanted!=0?UI.T("查 TID/SID","Find IDs"):nextText;
   }
   summary.Text=species.Text;
   if(grid.SelectedItems.Count==0){target.Text=UI.T("请在左侧选择目标。","Select a result on the left.");return;}
   var cells=grid.SelectedItems[0].SubItems;
   if(wanted!=0){
    var pair=StaticTrainer;
    int kind=pair.HasValue?ShinyType(Convert.ToUInt32(cells[1].Text,16),pair.Value):0;
    bool match=MatchesShiny(wanted,kind);
    cells[4].Text=match?(kind==2?UI.T("方块","Square"):UI.T("星星","Star")):UI.T("待定","TBD");
    if(match&&guidePage==0)run.Text=nextText;
   }
   target.Text="PID    "+cells[1].Text+"\n\n"+cells[2].Text+"    "+cells[3].Text+"    "+cells[4].Text+
    "\n\n"+cells[11].Text+"    "+cells[12].Text;
   for(int i=0;i<6;i++)target.Text+=(i%3==0?"\n":"    ")+IVNames[i]+" "+cells[5+i].Text;
  };
  grid.SelectedIndexChanged+=(o,e)=>refreshTarget();
  var reference=pages[1];
  var picture=StepPicture(reference,()=>species.Text);
  picture.SetBounds(0,0,278,185);
  var prompt=new StepHint();reference.Controls.Add(prompt);
  offsetTitle.SetBounds(0,294,90,30);offsetTitle.TextAlign=ContentAlignment.MiddleLeft;
  offsetField.SetBounds(101,295,176,30);
  monitorButton.SetBounds(0,334,278,38);
  reference.Controls.AddRange(new Control[]{offsetTitle,offsetField,monitorButton});
  string instruction="";
  Action updatePrompt=()=>{
   if(guidePage!=1)return;
   bool connected=NativeRunning;
   bool missing=offsetField.Text=="";
   run.Visible=true;
   if(connected&&!starterActive){
    string action=missing||Program.DebugMode?UI.T("自动监控并确认","Auto calibrate"):UI.T("自动确认","Auto confirm");
    if(run.Text!=action)run.Text=action;
   }
   monitorButton.Visible=connected;
   monitorButton.BackColor=Color.White;
   monitorButton.ForeColor=color;
   prompt.Text=instruction+"\n"+(!connected?UI.T("请先启动游戏。","Start the game first."):
    monitoring?UI.T("请在游戏里按键。","Press the key in game."):
    starterActive?UI.T("请勿按键","Auto confirm active. Do not press A."):
    missing||Program.DebugMode?UI.T("自动试按并回退，再按目标确认","Probe, restore, then confirm."):
    UI.T("然后点击自动确认","Click Auto confirm."));
  };
  offsetField.TextChanged+=(o,e)=>updatePrompt();
  run.TextChanged+=(o,e)=>updatePrompt();
  Action refresh=()=>{
   var item=species.SelectedItem as Encounter;
   if(item==null)return;
   bool bag=item.Species==277||item.Species==280||item.Species==283;
   var file=GuideFile(romCode,item);
   if(picture.Image!=null){picture.Image.Dispose();picture.Image=null;}
   if(GuideImages.Exists(file))try{using(var img=GuideImages.Load(file))picture.Image=new Bitmap(img);}catch(ArgumentException){}catch(IOException){}
   string text=Frlg&&item.Source==1&&(item.Species==1||item.Species==4||item.Species==7)?
    UI.T("停在博士对话，勿按 A","Stop at Oak’s line. Don’t press A."):
    bag||item.Category==UI.T("御三家","Starters")?(romCode.EndsWith("J")?UI.T("光标停在 はい","Highlight はい. Do not press A."):UI.T("光标停在确认选项","Highlight Yes. Do not press A.")):
    item.Source==2?UI.T("停在触发战斗前的最后一步。","Stop one input before battle."):UI.T("停在最后一次确认前。","Stop before confirming.");
   if(Frlg&&item.Source==3)text=romCode=="BPGJ"?
    UI.T("交出蓝宝石后停在\n「ゆめが かなった のは…」","After the Sapphire, stop at\nゆめが かなった のは…"):
    UI.T("交出蓝宝石后，停在感谢你的对话","After the Sapphire, stop when Celio thanks you.");
   layoutStatic();
   instruction=text;updatePrompt();
  };
  var result=pages[2];
  var slots=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  slots.Items.AddRange(new[]{UI.T("队伍末位","Last party member"),UI.T("对手","Opponent"),UI.T("游走","Roamers")});
  slots.SetBounds(0,0,278,30);result.Controls.Add(slots);
  var name=label(result,"",0,36,278,32);name.Font=new Font(form.Font.FontFamily,12,FontStyle.Bold);
  var info=label(result,"",0,70,278,28);info.ForeColor=muted;
  var values=new Label[7,3];
  string[] stats=UI.T("能力 HP 攻击 防御 特攻 特防 速度","Stat HP Atk Def SpA SpD Spe").Split(' ');
  for(int row=0;row<7;row++)for(int col=0;col<3;col++){
   var l=values[row,col]=label(result,col==0?stats[row]:row==0?(col==1?UI.T("个体值","IV"):UI.T("能力值","Value")):"—",col*92,110+row*35,92,35);
   l.TextAlign=ContentAlignment.MiddleCenter;
   if(row==0){l.ForeColor=muted;l.BackColor=Color.FromArgb(237,242,245);}
   else if(row%2==0)l.BackColor=Color.FromArgb(247,249,250);
  }
  renderStats=()=>{
   var parts=livePokemon.Split('|');
   var v=slots.SelectedIndex>=0&&slots.SelectedIndex<parts.Length?ParsePokemon(parts[slots.SelectedIndex]):null;
   var item=v==null?null:Array.Find(entries,c=>c.Species==v[0]);
   string title=item==null?"":item.Name.Split(new[]{" Lv.","   "},StringSplitOptions.None)[0];
   name.Text=v==null?UI.T("暂无数据","No data"):(item==null?"#"+v[0]:title)+"    Lv."+v[2];
   info.Text=v==null?"":"PID  "+v[1].ToString("X8")+"      "+natures[v[1]%25];
   var iv=v==null?null:PokemonIVs(v[3]);
   for(int i=0;i<6;i++){
    values[i+1,1].Text=v==null?"—":iv[i].ToString();
    values[i+1,1].ForeColor=v!=null&&iv[i]==31?color:Color.Black;
    values[i+1,2].Text=v==null||slots.SelectedIndex==2?"—":v[4+i].ToString();
   }
  };
  slots.SelectedIndexChanged+=(o,e)=>renderStats();
  slots.SelectedIndex=0;
  Action selectSlot=()=>{var item=species.SelectedItem as Encounter;if(item!=null)slots.SelectedIndex=item.Source-1;};
  selectSlot();
  monLine=label(tools,saveText,12,454,278,26);
  liveLine=label(tools,"",12,484,278,46);
  var statusLine=label(tools,"",12,535,278,48);
  steps.Describe(()=>summary.Text+"\n"+target.Text,()=>prompt.Text,()=>info.Text+"\n"+(guidePage==2?statusLine.Text:""));
  statusLine.ForeColor=color;
  starterStatus.TextChanged+=(o,e)=>statusLine.Text=guidePage==0?"":starterStatus.Text;
  tools.Controls.Add(run);run.SetBounds(12,592,278,42);run.Anchor=AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right;
  layoutStatic=()=>{
   if(tools.IsDisposed||tools.WindowState==FormWindowState.Minimized)return;
   bool compact=HasTracker(tools);
   int h=tools.ClientSize.Height-(compact?TrackerHeight:0),width=tools.ClientSize.Width-24;
   int end=h-50;
   int body=compact?232:384;
   int fieldTop=compact?158:294;
   if(guidePage==1){
    // Reserve the action, two lines of timing and three lines of game data first.
    int footer=3*(liveLine.Font.Height+3)+2*(statusLine.Font.Height+3)+16;
    body=Math.Min(286,end-56-footer);
    fieldTop=body-78;
   }
   for(int j=0;j<3;j++){

    pages[j].SetBounds((tools.ClientSize.Width-278)/2,56,278,body);
   }
   steps.GuideNavigation(12,width,guidePage==0?run:previous);
   steps.ParametersAt(pages[0].Top+(guidePage==1?fieldTop-5:guidePage==0?46:compact?81:104));
   ArrangeLesson(picture,prompt,0,0,278,fieldTop-10);
   offsetTitle.Top=offsetField.Top=fieldTop;
   monitorButton.SetBounds(0,fieldTop+35,278,34);
   name.SetBounds(0,compact?30:36,278,compact?25:32);
   info.SetBounds(0,compact?55:70,278,compact?23:28);
   for(int r=0;r<7;r++)for(int c=0;c<3;c++)
    values[r,c].SetBounds(c*92,(compact?85:110)+r*(compact?21:35),92,compact?21:35);
   int top=guidePage==1?pages[1].Bottom:compact?288:454;
   int row=liveLine.Font.Height+3;
   monLine.SetBounds(12,top,width,row);
   liveLine.SetBounds(12,monLine.Bottom,width,2*row);
   int statusTop=liveLine.Bottom+5;
   statusLine.SetBounds(12,statusTop,width,Math.Max(1,end-statusTop-4));
   if(guidePage==0)return;
   int actionWidth=width;
   run.SetBounds(12+width-actionWidth,end,actionWidth,38);
  };
  run.TextChanged+=(o,e)=>previous.Enabled=!starterActive;
  run.EnabledChanged+=(o,e)=>{
   if(run.Enabled){run.BackColor=color;run.ForeColor=Color.White;run.FlatAppearance.BorderColor=color;}
   else {run.BackColor=Color.FromArgb(233,238,243);run.FlatAppearance.BorderColor=run.BackColor;}
  };
  tools.Resize+=(o,e)=>layoutStatic();
  tools.VisibleChanged+=(o,e)=>{if(tools.Visible)FollowTracker(tools);};
  layoutStatic();
  guideStep=i=>{
   if(staticRtc!=null&&!staticRtc.Visible)steps.ShowSeedStep(searchFlow()||needsSeed());
   guidePage=i;steps.Index=steps.HasSeedStep&&i>0?i+1:i;previous.Visible=i>0;previous.Enabled=!starterActive;run.Enabled=true;statusLine.Text=starterActive&&i==1?starterStatus.Text:"";layoutStatic();
   if(!starterActive){
    if(i==2)run.Text=UI.T("返回目标","Back to targets");
    else if(i==1)run.Text=NativeRunning?UI.T("自动确认","Auto confirm"):UI.T("启动游戏","Start game");
    else run.Text=UI.T("下一步","Next");
   }
   run.Visible=true;
   if(i==0)refreshTarget();
   if(i==1){monitorButton.Enabled=NativeRunning&&!starterActive;refresh();}
   if(i==2)renderStats();
   for(int j=0;j<3;j++){
    pages[j].Visible=i==j;

   }
  };
  species.SelectedIndexChanged+=(o,e)=>{selectSlot();guideStep(0);};
  form.VisibleChanged+=(o,e)=>{if(!form.Visible&&!tools.IsDisposed)tools.Hide();};
  tools.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(!starterActive&&seedSearch==null)tools.Hide();}};
  form.Disposed+=(o,e)=>{if(picture.Image!=null)picture.Image.Dispose();tools.Dispose();};
  guideStep(0);
 }
}
