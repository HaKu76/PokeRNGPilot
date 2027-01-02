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
  LoadBattery();
 }
 string savedParents,savedEgg;
 int savedSteps;
 static bool ValidSection(byte[] bytes,int start,int size){
  uint sum=0;
  for(int i=0;i<size;i+=4)sum=unchecked(sum+BitConverter.ToUInt32(bytes,start+i));
  return unchecked((ushort)(sum+(sum>>16)))==BitConverter.ToUInt16(bytes,start+4086);
 }
 static string SavedParent(byte[] bytes,int at){
  if((bytes[at+19]&3)!=2)return null;
  uint pid=BitConverter.ToUInt32(bytes,at),ot=BitConverter.ToUInt32(bytes,at+4);
  uint[] words=new uint[12];int sum=0;
  for(int i=0;i<12;i++){
   uint w=words[i]=BitConverter.ToUInt32(bytes,at+32+i*4)^pid^ot;
   sum+=(int)((w&65535)+(w>>16));
  }
  if((sum&65535)!=BitConverter.ToUInt16(bytes,at+28))return null;
  int order=(int)(pid%24);
  uint growth=words[3*(order<6?0:new[]{1,1,2,3,2,3}[order%6])];
  uint iv=words[3*(order>=18?0:new[]{3,2,3,2,1,1}[order%6])+1];
  if((iv&0x40000000)!=0||(growth&65535)==0)return null;
  return String.Join(" ",new uint[]{growth&65535,pid,ot,growth>>16,iv&0x3fffffff});
 }
 void LoadBattery(){
  savedTrainer=null;savedParents=savedEgg=null;savedSteps=-1;
  saveText=romCode+"    "+UI.T("无存档","No save");
  if(String.IsNullOrEmpty(staticPath))return;
  try{
   string file=Library.ExistingSave(staticPath,romCode);
   if(!File.Exists(file))return;
   byte[] bytes=File.ReadAllBytes(file);
   if(!EmeraldSaveSize(bytes.Length))return;
   uint latest=0;
   // Never combine trainer, flags and daycare from different save rotations.
   for(int start=0;start<28*4096;start+=14*4096){
    int[] sections=new int[14];int mask=0;
    uint seq=BitConverter.ToUInt32(bytes,start+4092);
    for(int i=start;i<start+14*4096;i+=4096){
     int id=BitConverter.ToUInt16(bytes,i+4084);
     if(id>=14||BitConverter.ToUInt32(bytes,i+4088)!=0x08012025||BitConverter.ToUInt32(bytes,i+4092)!=seq)break;
     sections[id]=i;mask|=1<<id;
    }
    if(mask!=0x3fff||savedTrainer.HasValue&&unchecked((int)(seq-latest))<=0)continue;
    int t=sections[0];
    if(!ValidSection(bytes,t,Frlg?0xf24:RubySapphire?0x890:0xf2c)||!ValidSection(bytes,sections[Frlg?1:2],3968)||
       !ValidSection(bytes,sections[4],(Frlg?0x3d68:RubySapphire?0x3ac0:0x3d88)-3*3968))continue;
    latest=seq;savedTrainer=BitConverter.ToUInt32(bytes,t+10);
    saveText=String.Format("{0}    TID {1:D5}    SID {2:D5}    {3:D2}:{4:D2}:{5:D2}",romCode,
     savedTrainer.Value&65535,savedTrainer.Value>>16,BitConverter.ToUInt16(bytes,t+14),bytes[t+16],bytes[t+17]);
    int care=sections[4]+(RubySapphire?0x2f9c:Frlg?0x2f80:0x3030)-3*3968;
    string a=SavedParent(bytes,care),b=SavedParent(bytes,care+(RubySapphire?80:140));
    savedParents=a==null||b==null?null:"parents "+a+" "+b;
    int flag=Frlg?0xf2c:RubySapphire?0x1230:0x1280;
    int block=flag/3968;
    bool ready=(bytes[sections[1+block]+flag%3968]&64)!=0;
    int egg=care+280;
    savedSteps=255-bytes[egg-4];
    savedEgg=!ready?null:RubySapphire||Frlg?BitConverter.ToUInt16(bytes,egg).ToString("X4"):BitConverter.ToUInt32(bytes,egg).ToString("X8");
   }
  }catch(IOException){saveText=UI.T("存档读取失败","Save unavailable");}
   catch(UnauthorizedAccessException){saveText=UI.T("存档读取失败","Save unavailable");}
 }
 static uint[] ParsePokemon(string record){
  string[] parts=record.Split(' ');
  if(parts.Length!=10)return null;
  uint[] v=new uint[10];
  for(int i=0;i<10;i++)if(!UInt32.TryParse(parts[i],out v[i]))return null;
  return v;
 }
 void UpdateStaticLive(long advance,string report){
  if(refreshSeed!=null)refreshSeed();
  if(liveLine==null||liveLine.IsDisposed)return;
  liveLine.Text=UI.T("帧 ","Frame ")+nativeFrame.ToString("N0")+"     RNG "+advance.ToString("N0")+"\n"+UI.T("当前 Seed ","Live seed ")+data[0].ToString("X8")+
   (paintingTimer.HasValue?UI.T("   画作计时 ","   Timer ")+paintingTimer.Value.ToString("X4"):"");
  if(report!=livePokemon&&report.Contains("|")){
   livePokemon=report;

  }
  if(RubySapphire||Frlg)liveLine.Text+="    "+UI.T("初始 ","Init ")+GbaOrigin.ToString("X4");
  if((caveTravel||towerSegment==2)&&!starterActive){
   if(towerPause!=null&&bridgeDir!=null&&!File.Exists(Path.Combine(bridgeDir,"frame.paused"))){
    if(starterStatus.Text==towerPause)starterStatus.Text="";
    towerPause=null;
   }
   uint remaining=idDistance(data[0],towerTarget);
   monLine.Text=remaining>idDistance(towerStart,towerTarget)?UI.T("目标帧已过","Target passed"):String.Format(UI.T("剩余 {0:N0} 帧","{0:N0} advances left"),remaining);
   int steps=TowerRepel;
   if(!caveTravel&&steps>=0)monLine.Text+=String.Format(UI.T("    喷雾剩 {0} 步","    Repel: {0} steps"),steps);
  }else if(HasTrainerIds)monLine.Text=String.Format("{0}    TID {1:D5}    SID {2:D5}",romCode,data[1]&65535,data[1]>>16);
 }
 internal static string TowerGuide(string root,string code){
  var local=Path.Combine(root,code,"tower-entry.png");
  return MeasuredEmerald(code)&&!GuideImages.Exists(local)?Path.Combine(root,"BPEJ","tower-entry.png"):local;
 }
 internal static string GuideFile(string code,Encounter item){
  bool kanto=code.StartsWith("BPR")||code.StartsWith("BPG");
  string name=kanto&&item.Source==3?"roamer":kanto&&item.Source==1&&item.Species<=7?"starters":
   item.Source+"-"+item.Species+item.SiteSuffix;
  return Path.Combine(Resource(@"assets\guides"),code,name+".png");
 }
 void AddGuide(Form form,CheckBox paint,ListView grid,ComboBox species,Button run,Label offsetTitle,Encounter[] entries,Func<int> plannedShiny,Func<bool> searchFlow,Func<bool> needsSeed){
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
  var steps=RubySapphire||Frlg||EmeraldGenerator?new StepRail(tools,romCode,UI.T("目标","Target"),EmeraldGenerator?UI.T("绘画乱数","Painting RNG"):Frlg?"Seed":"RTC",UI.T("等待","Wait"),UI.T("核对","Verify")):new StepRail(tools,romCode,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
  staticRtc=RubySapphire||Frlg||EmeraldGenerator?new RsStep(this,tools,steps):null;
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
  if(EmeraldGenerator){pages[0].Controls.Add(paint);paint.Location=new Point(0,202);}
  var summary=label(pages[0],"",0,0,278,40);
  summary.Font=new Font(form.Font,FontStyle.Bold);
  var target=label(pages[0],"",0,54,278,EmeraldGenerator?146:178);target.TextAlign=ContentAlignment.TopLeft;
  var preview=StepPicture(pages[0],()=>species.Text);
  preview.SetBounds(0,54,150,138);
  string previewFile=null;
  Action clearPreview=()=>{
   var old=preview.Image;preview.Image=null;if(old!=null)old.Dispose();
  };
  preview.Disposed+=(o,e)=>clearPreview();
  Action refreshTarget=()=>{
   if(staticRtc!=null&&!staticRtc.Visible)steps.ShowSeedStep(searchFlow()||needsSeed());
   string nextText=staticRtc!=null&&needsSeed()?((Frlg||EmeraldGenerator)?UI.T("选择 Seed","Select seed"):UI.T("选择 RTC","RTC")):UI.T("下一步","Next");
   int wanted=plannedShiny();
   if(guidePage==0){
    run.Enabled=grid.SelectedItems.Count==1;
    run.Text=wanted!=0?UI.T("查 TID/SID","Find IDs"):nextText;
   }
   summary.Text=species.Text;
   var item=species.SelectedItem as Encounter;
   bool empty=grid.SelectedItems.Count==0;
   string file=empty&&item!=null?GuideFile(romCode,item):null;
   if(file!=previewFile){
    clearPreview();previewFile=file;
    if(file!=null&&GuideImages.Exists(file))
     try{using(var img=GuideImages.Load(file))preview.Image=new Bitmap(img);}
     catch(ArgumentException){}catch(IOException){}
   }
   bool shown=preview.Image!=null;
   preview.Visible=shown;
   target.Left=shown?158:0;target.Width=278-target.Left;
   if(empty){
    target.Text=shown?UI.T("等待画面\n点击图片放大\n\n到这里先停下，选好目标再继续。","Wait here\nClick to zoom.\n\nSelect a target before continuing."):
     UI.T("请在左侧选择目标。","Select a result on the left.");
    return;
   }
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
  var routeMap=MapAction(reference);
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
    string action=towerSegment==2?UI.T("自动爬塔","Auto climb"):paintingTrip&&(FieldBattle||VoltorbTarget)?UI.T("自动前往并遇敌","Travel and encounter"):paintingTrip?UI.T("自动前往并领取","Fly and collect"):missing?UI.T("自动监控并确认","Auto calibrate"):UI.T("自动确认","Auto confirm");
    if(run.Text!=action)run.Text=action;
   }
   monitorButton.Visible=connected&&!paintingTrip&&!IslandHandoff;
   monitorButton.BackColor=Color.White;
   monitorButton.ForeColor=color;
   if(IslandHandoff){
    run.Enabled=starterActive||connected&&AtIslandPier;
    prompt.Text=starterActive?UI.T("正在自动前往目标，请勿按键。","Travelling. Do not press buttons."):AtIslandPier?
     UI.T("已到达。原地点击「自动确认」，自动前往目标。","Stay here. Click Auto confirm to travel to the target."):
     romCode=="BPEJ"?String.Format(UI.T("选择「{0}」。下船后原地点击「自动确认」。","Choose {0}. On landing, click Auto confirm without moving."),TravelId==1511?"さいはてのことう":TravelId==4101?"たんじょうのしま":TravelId==2491||TravelId==2501?"へそのいわ":"みなみのことう"):
     UI.T("自行选船。下船后停在图示位置，勿移动。","Select your destination. Stay at the landing spot shown.");
    return;
   }
   if(RegiHandoff&&caveTravel&&!starterActive&&!monitoring){
    prompt.Text=UI.T("在图示位置面向目标，勿按 A。点击「自动确认」。","Face the target as shown. Do not press A. Click Auto confirm.");
    return;
   }
   if(WeatherTarget&&connected&&!monitoring){
    run.Enabled=starterActive||AtWeatherCave;
    prompt.Text=starterActive?UI.T("请勿按键","Do not press buttons."):CaveHint(false);
    return;
   }
   if(paintingTrip){
    if(towerSegment!=0){
     run.Enabled=starterActive||!connected||latestGbaReport!=null&&Array.IndexOf(latestGbaReport,"tower-entry 0")>=0;
     prompt.Text=starterActive?UI.T("请勿按键","Do not press buttons."):TowerHint();
     return;
    }
    if(!starterActive){prompt.Text=UI.T("已停止。检查路线后可重试。","Stopped. Check the route before retrying.");return;}
    prompt.Text=VoltorbTarget?UI.T("正在前往新紫堇，请勿按键。","Travelling to New Mauville. Do not press buttons."):FieldTrip?UI.T("正在自动前往目标，请勿按键。","Travelling to the target. Do not press buttons."):FossilTrip?UI.T("正在自动前往得文公司二楼。\n请勿按键或软复位。","Travelling to Devon 2F. Do not press buttons or reset."):UI.T("正在自动前往大吾家。\n请勿按键或软复位。","Flying to Steven’s house. Do not press buttons or reset.");
    return;
   }
   prompt.Text=instruction+"\n"+(!connected?UI.T("请先启动游戏。","Start the game first."):
    monitoring?UI.T("请在游戏里按键。","Press the key in game."):
    starterActive?UI.T("请勿按键","Auto confirm active. Do not press A."):
    missing?UI.T("自动试按并回退，再按目标确认","Probe, restore, then confirm."):
    UI.T("然后点击自动确认","Click Auto confirm."));
  };
  refreshTower=updatePrompt;
  offsetField.TextChanged+=(o,e)=>updatePrompt();
  run.TextChanged+=(o,e)=>updatePrompt();
  Action refresh=()=>{
   var item=species.SelectedItem as Encounter;
   if(item==null)return;
   bool bag=item.Species==277||item.Species==280||item.Species==283;
   var file=IslandHandoff?Resource(@"assets\guides\BPEJ\"+(TravelId==1511?"pier-faraway":TravelId==4071||TravelId==4081?"pier-southern":"pier-harbor")+".png"):towerSegment==2?TowerGuide(Resource(@"assets\guides"),romCode):paintingTrip?Resource(@"assets\guides\"+romCode+@"\painting.png"):GuideFile(romCode,item);
   if(picture.Image!=null){picture.Image.Dispose();picture.Image=null;}
   if(GuideImages.Exists(file))try{using(var img=GuideImages.Load(file))picture.Image=new Bitmap(img);}catch(ArgumentException){}catch(IOException){}
   string text=Frlg&&item.Source==1&&(item.Species==1||item.Species==4||item.Species==7)?
    (picture.Image!=null?UI.T("请对照图示，停在这句对话，勿按 A。","Wait at the dialogue shown. Do not press A."):
     UI.T("停在大木博士交给你宝可梦前的最后一句，勿按 A。","Wait at Oak’s last line before receiving your starter. Do not press A.")):
    bag||item.Species==398||item.Category==UI.T("御三家","Starters")?(romCode.EndsWith("J")?UI.T("光标停在 はい","Highlight はい. Do not press A."):UI.T("光标停在确认选项","Highlight Yes. Do not press A.")):
    item.Source==2?UI.T("停在触发战斗前的最后一步。","Stop one input before battle."):UI.T("停在最后一次确认前。","Stop before confirming.");
   if(MeasuredEmerald(romCode)){
    if(item.Source==3&&romCode!="BPEJ")text=item.Species==407?UI.T("电视剧情选择红色，勿按 A","Highlight red after the TV report. Do not press A."):UI.T("电视剧情选择蓝色，勿按 A","Highlight blue after the TV report. Do not press A.");
    else if(item.Source==3)text=item.Species==407?UI.T("电视剧情选择 あか，勿按 A","Choose あか (red) after the TV report."):UI.T("电视剧情选择 あお，勿按 A","Choose あお (blue) after the TV report.");
    else switch(item.Species){
     case 101:text=item.Site=="1"?UI.T("站在上排球右侧，面向左，勿按 A","Face left toward the upper right ball."):UI.T("站在下排球右侧，面向左，勿按 A","Face left toward the lower right ball.");break;
     case 404:case 405:case 250:text=UI.T("先面朝上，在图示位置停下，勿再走动","Face up at the position shown. Stop before the final step.");break;
     case 407:case 408:text=UI.T("在南方孤岛面向石碑，勿按 A","Face the stone on Southern Island. Do not press A.");break;
     case 185:text=romCode!="BPEJ"?UI.T("在树才怪右侧朝左浇水，停在战斗前最后一句","Water Sudowoodo from the right. Wait at the last line."):UI.T("浇水后停在「おそいかかってきた！」","After watering, wait at おそいかかってきた！");break;
     case 410:text=UI.T("完成移动后面向红色三角，勿按 A","Face the red triangle before the final A press.");break;
     case 151:text=UI.T("面向梦幻所在的草丛，勿按 A","Face Mew in the grass. Do not press A.");break;
     case 401:case 402:case 403:case 406:case 249:text=UI.T("面向目标，勿按 A","Face the target. Do not press A.");break;
    }
   }
   if(Frlg&&item.Source==2){
    if(item.Species==143)text=UI.T("用宝可梦之笛唤醒卡比兽，停在战斗前最后一句","Use the Poké Flute. Stop at the last line before battle.");
    else if(item.Species==97)text=UI.T("与女孩对话，停在战斗前最后一句","Talk to the girl. Stop at the last line before battle.");
    else if(item.Species==150)text=UI.T("与超梦对话，停在叫声画面，勿按 A","Talk to Mewtwo. Wait at its cry before pressing A.");
    else if(item.Species==250)text=UI.T("面朝上，在图示位置停下，勿再走动","Face up. Stop before the final step.");
    else if(item.Species==101&&item.Site=="1")text=UI.T("在左侧面朝右，勿按 A","Face right from the left. Do not press A.");
    else if(item.Species==410)text=UI.T("完成移动后面向红色三角，勿按 A","Face the red triangle after solving the puzzle. Do not press A.");
    else if(item.Species==101||item.Species==249||item.Species>=144&&item.Species<=146)text=UI.T("在目标下方面朝上，勿按 A","Face up from below the target. Do not press A.");
   }
   if(Frlg&&item.Source==1){
    switch(item.Species){
     case 106:case 107:text=UI.T("道场选好精灵球，光标停在确认选项","Choose the Poké Ball in the dojo. Highlight Yes.");break;
     case 129:text=UI.T("备好 500，购买时停在确认选项","Have 500 ready. Highlight Yes to buy.");break;
     case 133:text=UI.T("面向桌上的精灵球，勿按 A","Face the Poké Ball on the table. Do not press A.");break;
     case 131:case 175:text=UI.T("队伍留空位，停在领取前最后一句","Leave a slot. Stop at the last line before receiving the gift.");break;
     case 138:case 140:case 142:text=UI.T("化石复活后，停在研究员说出名字的最后一句","After revival, stop at the last line naming the Pokémon.");break;
     case 35:case 63:case 123:case 127:case 137:case 147:
      text=UI.T("队伍留空位，选好奖品，光标停在确认选项","Leave a slot. Select the prize and highlight Yes.");break;
    }
   }
   if(RubySapphire){
    if(item.Source==3)text=UI.T("在家看电视，停在报道最后一句","Watch TV at home. Stop at the final line of the report.");
    else if(item.Species==404||item.Species==405)text=UI.T("走近目标，停在宝珠发光的对话","Approach the target. Stop when the orb glows.");
    else if(item.Species==407||item.Species==408)text=UI.T("在南方孤岛面向石碑，勿按 A","Face the stone on Southern Island. Do not press A.");
    else if(item.Species==385)text=UI.T("队伍留空位，战后停在领取前最后一句","Leave a slot. After battle, stop at the last line before receiving the gift.");
    else if(item.Species==360)text=UI.T("选择是，停在下一句，勿按 A","Choose Yes. Stop at the next line before pressing A.");
    else if(item.Species==388||item.Species==390)text=UI.T("研究员说出宝可梦名字时，勿按 A","Stop when the scientist names the Pokémon.");
    else if(item.Species==317&&item.Site==null)text=UI.T("在桥上与大吾对话，停在战斗前最后一句","Talk to Steven on the bridge. Stop at the last line before battle.");
   }
   if(RubySapphire&&item.Species==101)text=UI.T("在右侧面朝左，勿按 A","Face left from the right. Do not press A.");
   if(RubySapphire&&item.Species>=401&&item.Species<=403||RubySapphire&&item.Species==406)text=UI.T("面向目标，勿按 A","Face the target. Do not press A.");
   if((MeasuredEmerald(romCode)||RubySapphire)&&item.Species==100)text=item.Site=="3"?UI.T("在精灵球上方面朝下，勿按 A","Face down from above the Poké Ball. Do not press A."):UI.T("在精灵球下方面朝上，勿按 A","Face up from below the Poké Ball. Do not press A.");
   if((MeasuredEmerald(romCode)||RubySapphire)&&item.FieldKecleon)text=UI.T("使用道具后停在战斗前最后一句","Use the scope. Stop at the last line before battle.");
   if(MeasuredEmerald(romCode)&&romCode!="BPEJ"){
    if(item.Species==317&&item.Site==null)text=UI.T("在桥上与大吾对话，停在战斗前最后一句","Talk to Steven on the bridge. Stop at the last line before battle.");
    if(item.Species==385)text=UI.T("队伍留空位，战后停在领取前最后一句","Leave a slot. After battle, stop at the last line before receiving the gift.");
    if(item.Species==360)text=UI.T("选择是，停在下一句，勿按 A","Choose Yes. Stop on the next line before pressing A.");
    if(item.Species==388||item.Species==390)text=UI.T("研究员说出宝可梦名字时，勿按 A","Stop when the scientist names the Pokémon. Do not press A.");
   }
   if(romCode=="BPEJ"&&item.Species==317){
    bool bridge=item.Site==null;
    if(bridge)text=UI.T("桥上与大吾对话，停在「おそいかかってきた！」","Wait at “おそいかかってきた！” on the bridge.");
    else text=UI.T("使用道具后停在「おそいかかってきた！」","Use the scope. Stop at “おそいかかってきた！”");
   }
   if(romCode=="BPEJ"&&item.Species==385)
    text=UI.T("队伍留空位，战后停在「この ポケモンを もらって おくれ」","Leave a slot. After battle, stop at “この ポケモンを もらって おくれ”.");
   if(romCode=="BPEJ"&&item.Species==360)
    text=UI.T("选择 はい 后，停在「たっぷり かわいがって おくれ！」","Choose はい. Stop at “たっぷり かわいがって おくれ！”");
   if(romCode=="BPEJ"&&(item.Species==388||item.Species==390)){
    string fossilName=item.Species==388?"リリーラ":"アノプス";
    text=String.Format(UI.T("停在「{0} でしたよ！」\n不要按 A","Stop at “{0} でしたよ！”\nDo not press A."),fossilName);
   }
   if(Frlg&&item.Source==3)text=romCode.EndsWith("J")?
    UI.T("交出蓝宝石后停在\n「ゆめが かなった のは…」","After the Sapphire, stop at\nゆめが かなった のは…"):
    UI.T("交出蓝宝石后，停在感谢你的对话","After the Sapphire, stop when Celio thanks you.");
   layoutStatic();
   instruction=text;updatePrompt();
  };
  var result=pages[2];
  var name=label(result,"",0,6,278,32);
  name.Font=new Font(form.Font.FontFamily,12,FontStyle.Bold);
  var expectedLabel=label(result,UI.T("目标 PID","Target PID"),0,57,120,32);
  var actualLabel=label(result,UI.T("实际 PID","Actual PID"),0,93,120,32);
  expectedLabel.ForeColor=actualLabel.ForeColor=muted;
  var expectedPid=label(result,"",120,57,158,32);
  var actualPid=label(result,"",120,93,158,32);
  expectedPid.Name="TargetPid";actualPid.Name="ActualPid";
  expectedPid.TextAlign=actualPid.TextAlign=ContentAlignment.MiddleRight;
  expectedPid.Font=actualPid.Font=new Font("Consolas",12,FontStyle.Bold);
  // Snapshot the encounter when verification completes. Changing party slots
  // or leaving battle must not replace the verified PID.
  Action showResult=()=>{
   var item=species.SelectedItem as Encounter;
   var parts=livePokemon.Split('|');
   int index=item==null?-1:item.Source-1;
   var actual=index>=0&&index<parts.Length?ParsePokemon(parts[index]):null;
   name.Text=item==null?"":item.Name;
   expectedPid.Text=grid.SelectedItems.Count==1?grid.SelectedItems[0].SubItems[1].Text:"—";
   actualPid.Text=actual==null||actual[0]!=item.Species?"—":actual[1].ToString("X8");
  };
  monLine=label(tools,saveText,12,454,278,26);
  liveLine=label(tools,"",12,484,278,46);
  var statusLine=label(tools,"",12,535,278,48);
  steps.Describe(()=>summary.Text+"\n"+target.Text,()=>prompt.Text,()=>guidePage==2?name.Text+"\n"+expectedLabel.Text+"  "+expectedPid.Text+"\n"+actualLabel.Text+"  "+actualPid.Text+"\n"+statusLine.Text:"");
  statusLine.ForeColor=color;
  starterStatus.TextChanged+=(o,e)=>statusLine.Text=guidePage==0?"":starterStatus.Text;
  tools.Controls.Add(run);run.SetBounds(12,592,278,42);run.Anchor=AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right;
  if(staticRtc!=null)staticRtc.VisibleChanged+=(o,e)=>{
   if(tools.IsDisposed||!tools.Visible)return;
   if(staticRtc.Visible){
    foreach(var page in pages)page.Visible=false;
    previous.Visible=run.Visible=monLine.Visible=liveLine.Visible=statusLine.Visible=false;
    steps.HideParameters();
    staticRtc.ArrangeHeader();
   }else{pages[guidePage].Visible=true;previous.Visible=guidePage>0;run.Visible=statusLine.Visible=true;layoutStatic();}
  };
  layoutStatic=()=>{
   if(tools.IsDisposed||tools.WindowState==FormWindowState.Minimized)return;
   if(staticRtc!=null&&staticRtc.Visible){
    staticRtc.ArrangeHeader();return;
   }
   bool compact=HasTracker(tools);
   int h=tools.ClientSize.Height-(compact?TrackerHeight:0),width=tools.ClientSize.Width-24;
   int end=h-50;
   bool verify=guidePage==2;
   monLine.Visible=liveLine.Visible=!verify;
   int body=verify?132:compact?232:384;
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
   steps.ParametersAt(pages[0].Top+(guidePage==1?fieldTop-5:guidePage==0?46:body+1));
   routeMap.Visible=WeatherTarget;
   ArrangeRouteLesson(picture,prompt,routeMap,WeatherTarget,0,0,278,fieldTop-10);
   offsetTitle.Top=offsetField.Top=fieldTop;
   monitorButton.SetBounds(0,fieldTop+35,278,34);
   int top=guidePage==1?pages[1].Bottom:compact?288:454;
   int row=liveLine.Font.Height+3;
   monLine.SetBounds(12,top,width,row);
   liveLine.SetBounds(12,monLine.Bottom,width,2*row);
   int statusTop=verify?result.Bottom+6:liveLine.Bottom+5;
   statusLine.SetBounds(12,statusTop,width,Math.Max(1,verify?Math.Min(3*row,end-statusTop-4):end-statusTop-4));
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
   if(staticRtc!=null&&staticRtc.Visible){steps.Index=1;return;}
   if((caveTravel||towerSegment==2)&&grid.SelectedItems.Count==1)towerTarget=(uint)grid.SelectedItems[0].Tag;
   if(i!=1){caveTravel=paintingTrip=false;towerSegment=0;}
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
   if(i==2)showResult();
   for(int j=0;j<3;j++){
    pages[j].Visible=i==j;

   }
  };
  species.SelectedIndexChanged+=(o,e)=>{guideStep(0);};
  form.VisibleChanged+=(o,e)=>{if(!form.Visible&&!tools.IsDisposed)tools.Hide();};
  tools.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(!starterActive&&seedSearch==null)tools.Hide();}};
  form.Disposed+=(o,e)=>{if(picture.Image!=null)picture.Image.Dispose();tools.Dispose();};
  guideStep(0);
 }
}
