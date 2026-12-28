using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;

public partial class Pilot {
 // PokéFinder Gen III static templates. Source IDs and revisions in CREDITS.md.
 sealed class Encounter {
  public readonly string Category,Name;
  public readonly int Species,Ratio,Source;
  public readonly string[] Abilities;
  public Encounter(string category,string name,int species,int ratio,int source,string first,string second){
   Abilities=new[]{"1  "+first,"2  "+second};
   Category=category;Name=name;Species=species;Ratio=ratio;Source=source;}
  public override string ToString(){return Name.Split(new[]{" Lv."},StringSplitOptions.None)[0].TrimEnd();}
  public string Gender(uint pid){return Ratio==255?"—":Ratio==254||(pid&255)<Ratio?"♀":"♂";}
 }
 static readonly Encounter[] encounters={
  new Encounter(UI.T("御三家","Starters"),UI.T("菊草叶   Lv.5","Chikorita Lv.5"),152,31,1,UI.T("茂盛","Overgrow"),UI.T("茂盛","Overgrow")),
  new Encounter(UI.T("御三家","Starters"),UI.T("火球鼠   Lv.5","Cyndaquil Lv.5"),155,31,1,UI.T("猛火","Blaze"),UI.T("猛火","Blaze")),
  new Encounter(UI.T("御三家","Starters"),UI.T("小锯鳄   Lv.5","Totodile Lv.5"),158,31,1,UI.T("激流","Torrent"),UI.T("激流","Torrent")),
  new Encounter(UI.T("御三家","Starters"),UI.T("木守宫   Lv.5","Treecko Lv.5"),277,31,1,UI.T("茂盛","Overgrow"),UI.T("茂盛","Overgrow")),
  new Encounter(UI.T("御三家","Starters"),UI.T("火稚鸡   Lv.5","Torchic Lv.5"),280,31,1,UI.T("猛火","Blaze"),UI.T("猛火","Blaze")),
  new Encounter(UI.T("御三家","Starters"),UI.T("水跃鱼   Lv.5","Mudkip Lv.5"),283,31,1,UI.T("激流","Torrent"),UI.T("激流","Torrent")),
  new Encounter(UI.T("化石","Fossils"),UI.T("触手百合   Lv.20","Lileep Lv.20"),388,31,1,UI.T("吸盘","Suction Cups"),UI.T("吸盘","Suction Cups")),
  new Encounter(UI.T("化石","Fossils"),UI.T("太古羽虫   Lv.20","Anorith Lv.20"),390,31,1,UI.T("战斗盔甲","Battle Armor"),UI.T("战斗盔甲","Battle Armor")),
  new Encounter(UI.T("礼物","Gifts"),UI.T("飘浮泡泡   Lv.25","Castform Lv.25"),385,127,1,UI.T("阴晴不定","Forecast"),UI.T("阴晴不定","Forecast")),
  new Encounter(UI.T("礼物","Gifts"),UI.T("铁哑铃   Lv.5","Beldum Lv.5"),398,255,1,UI.T("恒净之躯","Clear Body"),UI.T("恒净之躯","Clear Body")),
  new Encounter(UI.T("礼物","Gifts"),UI.T("小果然的蛋   Lv.5","Wynaut Egg Lv.5"),360,127,1,UI.T("踩影","Shadow Tag"),UI.T("踩影","Shadow Tag")),
  new Encounter(UI.T("定点","Stationary"),UI.T("变隐龙   Lv.30","Kecleon Lv.30"),317,127,2,UI.T("变色","Color Change"),UI.T("变色","Color Change")),
  new Encounter(UI.T("定点","Stationary"),UI.T("霹雳电球   Lv.25","Voltorb Lv.25"),100,255,2,UI.T("隔音","Soundproof"),UI.T("静电","Static")),
  new Encounter(UI.T("定点","Stationary"),UI.T("顽皮雷弹   Lv.30","Electrode Lv.30"),101,255,2,UI.T("隔音","Soundproof"),UI.T("静电","Static")),
  new Encounter(UI.T("定点","Stationary"),UI.T("树才怪   Lv.40","Sudowoodo Lv.40"),185,127,2,UI.T("结实","Sturdy"),UI.T("坚硬脑袋","Rock Head")),
  new Encounter(UI.T("传说","Legends"),UI.T("雷吉洛克   Lv.40","Regirock Lv.40"),401,255,2,UI.T("恒净之躯","Clear Body"),UI.T("恒净之躯","Clear Body")),
  new Encounter(UI.T("传说","Legends"),UI.T("雷吉艾斯   Lv.40","Regice Lv.40"),402,255,2,UI.T("恒净之躯","Clear Body"),UI.T("恒净之躯","Clear Body")),
  new Encounter(UI.T("传说","Legends"),UI.T("雷吉斯奇鲁   Lv.40","Registeel Lv.40"),403,255,2,UI.T("恒净之躯","Clear Body"),UI.T("恒净之躯","Clear Body")),
  new Encounter(UI.T("传说","Legends"),UI.T("拉帝亚斯   Lv.50","Latias Lv.50"),407,254,2,UI.T("飘浮","Levitate"),UI.T("飘浮","Levitate")),
  new Encounter(UI.T("传说","Legends"),UI.T("拉帝欧斯   Lv.50","Latios Lv.50"),408,0,2,UI.T("飘浮","Levitate"),UI.T("飘浮","Levitate")),
  new Encounter(UI.T("传说","Legends"),UI.T("盖欧卡   Lv.70","Kyogre Lv.70"),404,255,2,UI.T("降雨","Drizzle"),UI.T("降雨","Drizzle")),
  new Encounter(UI.T("传说","Legends"),UI.T("固拉多   Lv.70","Groudon Lv.70"),405,255,2,UI.T("日照","Drought"),UI.T("日照","Drought")),
  new Encounter(UI.T("传说","Legends"),UI.T("烈空坐   Lv.70","Rayquaza Lv.70"),406,255,2,UI.T("气闸","Air Lock"),UI.T("气闸","Air Lock")),
  new Encounter(UI.T("配信","Events"),UI.T("梦幻   Lv.30","Mew Lv.30"),151,255,2,UI.T("同步","Synchronize"),UI.T("同步","Synchronize")),
  new Encounter(UI.T("配信","Events"),UI.T("代欧奇希斯（速度）   Lv.30","Deoxys Speed Lv.30"),410,255,2,UI.T("压迫感","Pressure"),UI.T("压迫感","Pressure")),
  new Encounter(UI.T("配信","Events"),UI.T("洛奇亚   Lv.70","Lugia Lv.70"),249,255,2,UI.T("压迫感","Pressure"),UI.T("压迫感","Pressure")),
  new Encounter(UI.T("配信","Events"),UI.T("凤王   Lv.70","Ho-Oh Lv.70"),250,255,2,UI.T("压迫感","Pressure"),UI.T("压迫感","Pressure")),
  new Encounter(UI.T("游走","Roamers"),UI.T("拉帝亚斯   Lv.40","Latias Lv.40"),407,254,3,UI.T("飘浮","Levitate"),UI.T("飘浮","Levitate")),
  new Encounter(UI.T("游走","Roamers"),UI.T("拉帝欧斯   Lv.40","Latios Lv.40"),408,0,3,UI.T("飘浮","Levitate"),UI.T("飘浮","Levitate")),
 };
 bool Frlg{get{return romCode.StartsWith("BPR")||romCode.StartsWith("BPG");}}
 bool RubySapphire{get{return romCode.StartsWith("AX");}}
 // Ruby/Sapphire boot from the RTC. A search row holds the state before
 // encounter generation, not the 16-bit value that can be set at boot.
 static readonly Lazy<DateTime[]> RsTimes=new Lazy<DateTime[]>(()=>{
  var times=new DateTime[65536];
  var epoch=new DateTime(2000,1,1);
  for(int minute=0;minute<366*1440;minute++){
   int h=minute/60%24,m=minute%60;
   int raw=1440*(minute/1440+1)+960*(h/10)+60*(h%10)+16*(m/10)+m%10;
   int seed=(raw^(raw>>16))&65535;
   if(times[seed]==default(DateTime))times[seed]=epoch.AddMinutes(minute);
  }
  return times;
 });
 // Ten Lines uses a sorted index of the 16-bit origins. Pack each origin
 // below its position on the full RNG cycle, independent of ROM timing.
 static readonly Lazy<ulong[]> OriginIndex=new Lazy<ulong[]>(()=>{
  var index=new ulong[65536];
  for(uint s=0;s<65536;s++)index[s]=((ulong)idDistance(0,s)<<16)|s;
  Array.Sort(index);return index;
 });
 static IEnumerable<uint> BootOrigins(uint target,bool clock,uint minimum){
  var index=OriginIndex.Value;
  uint end=idDistance(0,target),latest=unchecked(end-minimum);
  int lo=0,hi=index.Length;
  while(lo<hi){
   int mid=lo+(hi-lo)/2;
   if((index[mid]>>16)<=latest)lo=mid+1;else hi=mid;
  }
  for(int i=0;i<index.Length;i++){
   ulong entry=index[(lo-1-i)&65535];
   uint advances=unchecked(end-(uint)(entry>>16));
   if(advances>1000000)yield break;
   uint seed=(uint)(entry&65535);
   if(!clock||RsTimes.Value[seed]!=default(DateTime))yield return seed;
  }
 }
 Action resumeRtc;
 DateTime restartDeadline;
 void BootRs(Form owner,uint seed,Action started){
  if(!RubySapphire||seed>65535)return;
  if(busy||starterActive||PairBusy||FieldBusy||resumeRtc!=null){
   MessageBox.Show(owner,UI.T("请先结束当前任务或等待重启完成。","Finish the current task or wait for restart."));return;
  }
  DateTime clock=RsTimes.Value[seed];
  string path=staticPath;
  Action boot=()=>{
   if(owner.IsDisposed||staticPath!=path)return;
   LaunchClock=clock;
   try{Home.LaunchStaticGame(path);}finally{LaunchClock=null;}
   if(NativeRunning)started();
  };
  if(!NativeRunning){boot();return;}
  if(MessageBox.Show(owner,UI.T("将关闭当前 mGBA 并从游戏内存档重新启动。未保存的进度会丢失。请确认已在目标前存档。","Restart mGBA from the in-game save? Unsaved progress will be lost.")+
   "\n\nRTC   "+clock.ToString("yyyy-MM-dd HH:mm")+"     Seed   "+seed.ToString("X4"),
   UI.T("按初始 Seed 重启","Restart with RTC"),MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
  if(!NativeRunning||!native.CloseMainWindow()){MessageBox.Show(owner,UI.T("无法关闭 mGBA，请手动退出后再试。","Close mGBA and try again."));return;}
  restartDeadline=DateTime.UtcNow.AddSeconds(15);resumeRtc=boot;
 }
 // Shared initial seed step for stationary and wild encounters. Keep the original
 // selection until the user accepts a seed or the emulator confirms it.
 sealed class RsStep:Panel {
  readonly Pilot pilot;
  readonly Form host;
  readonly StepRail rail;
  readonly ListView seeds=new ListView{Name="Origins",View=View.Details,FullRowSelect=true,HideSelection=false,
   MultiSelect=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle};
  readonly Label title=new Label(),time=new Label(),details=new Label(),hint=new Label();
  readonly Button back,launch,apply;
  Action<uint,uint> transfer;
  uint goal,expected;
  int previous;bool previousSeed;
  bool exact,pending;
  readonly bool bot;
  readonly NumericUpDown cap=new NumericUpDown{Name="SeedCap",Minimum=3,Maximum=1000000,Value=100000,ThousandsSeparator=true};
  readonly Label capTitle=new Label{Text=UI.T("最大帧数","Max Advances"),TextAlign=ContentAlignment.MiddleLeft};
  readonly PictureBox seedImage;
  readonly CheckBox multiple=new CheckBox{Text=UI.T("匹配列表中任一 Seed","Match any listed seed"),Checked=true};
  Form source;
  byte[] mask;
  bool stopping;
  string runningText;
  public RsStep(Pilot p,Form parent,StepRail steps){
   pilot=p;host=parent;rail=steps;bot=p.Frlg;Name=bot?"SeedStep":"RtcStep";
   ResultExport.Attach(seeds);
   if(bot){
    Controls.AddRange(new Control[]{multiple,cap,capTitle});
    cap.ValueChanged+=(o,e)=>{if(!pending&&!exact)FillOrigins();};
    var image=Resource(@"assets\guides\"+p.romCode+@"\seed.png");
    if(GuideImages.Exists(image)){
     seedImage=StepPicture(this,()=>"Seed Bot");
     using(var original=GuideImages.Load(image))seedImage.Image=new Bitmap(original);
     seedImage.Disposed+=(o,e)=>seedImage.Image.Dispose();
    }
    multiple.CheckedChanged+=(o,e)=>RefreshChoice();
   }
   BackColor=Color.White;Visible=false;
   parent.Controls.Add(this);
   Controls.AddRange(new Control[]{title,time,details,hint,seeds});
   title.Font=new Font(parent.Font,FontStyle.Bold);
   time.Font=new Font(parent.Font.FontFamily,13,FontStyle.Bold);
   hint.ForeColor=Color.FromArgb(76,88,99);
   seeds.Columns.Add(UI.T("初始 Seed","Initial seed"),114);
   seeds.Columns.Add(UI.T("帧数","Advances"),126,HorizontalAlignment.Right);
   seeds.SelectedIndexChanged+=(o,e)=>RefreshChoice();
   back=p.ActionBtn(this,UI.T("上一步","Back"),()=>{if(bot&&pending)CancelSeed();else Dismiss();});
   apply=p.ActionBtn(this,UI.T("仅带入生成器","Use in generator"),()=>Accept(false));
   launch=p.ActionBtn(this,"",()=>Accept(true));p.Primary(launch);
   launch.Name="Launch";apply.Name="Transfer";
   parent.Layout+=(o,e)=>{if(Visible)Arrange();};
   parent.VisibleChanged+=(o,e)=>{if(!parent.Visible)Dismiss();};
  }
  void Arrange(){
   int h=host.ClientSize.Height-(pilot.HasTracker(host)?TrackerHeight:0)-54;
   SetBounds(0,54,host.ClientSize.Width,h);
   int w=Width-32;
   title.SetBounds(16,0,w,26);
   if(bot){
    bool small=h<465,preview=seedImage!=null;
    int footer=h-(exact?55:101),textHeight=small?72:62;
    int pic=preview?(small?66:Math.Min(158,h-405)):0;
    int textTop=footer-textHeight;
    int seedBottom=textTop-(small?0:pic)-(exact?6:34);
    capTitle.SetBounds(16,29,w-132,28);cap.SetBounds(Width-142,29,126,28);
    int top=exact?30:63;
    seeds.SetBounds(16,top,w,exact?62:Math.Max(55,seedBottom-top));
    multiple.SetBounds(16,seedBottom+3,w,26);
    if(preview){
     int y=small?textTop:textTop-pic;
     ArrangeLesson(seedImage,hint,16,y,w,footer-y);
    }else hint.SetBounds(16,textTop,w,textHeight);
    if(exact||!preview){
     details.Visible=time.Visible=exact;
     details.SetBounds(16,98,w,22);time.SetBounds(16,122,w,32);
    }else details.Visible=time.Visible=false;
    apply.SetBounds(16,h-97,w,36);back.SetBounds(16,h-51,88,38);launch.SetBounds(112,h-51,w-96,38);
    return;
   }
   int listEnd=exact?96:h-234;
   seeds.SetBounds(16,30,w,listEnd-30);
   details.SetBounds(16,listEnd+6,w,22);time.SetBounds(16,listEnd+28,w,32);
   int hintTop=listEnd+63;
   hint.SetBounds(16,hintTop,w,h-hintTop-101);
   apply.SetBounds(16,h-97,w,36);back.SetBounds(16,h-51,88,38);launch.SetBounds(112,h-51,w-96,38);
  }
  void FillOrigins(){
   seeds.BeginUpdate();seeds.Items.Clear();
   // The title transition has already consumed two advances on readback.
   foreach(uint s in exact?(IEnumerable<uint>)new[]{goal}:BootOrigins(goal,!bot,bot?3u:0u)){
    if(s>65535||(!bot&&RsTimes.Value[s]==default(DateTime)))continue;
    uint frames=exact?0:idDistance(s,goal);
    if(bot&&!exact&&frames>cap.Value)break;
    seeds.Items.Add(new ListViewItem(new[]{s.ToString("X4"),exact?"—":frames.ToString("N0")}){Tag=s});
   }
   seeds.EndUpdate();
   if(seeds.Items.Count==0){
    apply.Enabled=launch.Enabled=false;details.Text=time.Text="";
    hint.Text=bot?UI.T("范围内没有可用 Seed，请调高最大帧数。","No matching seed. Increase Max Advances."):UI.T("未找到启动时间","No boot times.");
    return;
   }
   seeds.Items[0].Selected=seeds.Items[0].Focused=true;seeds.Items[0].EnsureVisible();
   RefreshChoice();
  }
  public void Open(uint target,bool manual,Action<uint,uint> use){
   if(pending)return;
   goal=target;transfer=use;exact=manual;capTitle.Visible=cap.Visible=multiple.Visible=bot&&!exact;
   if(!Visible){previous=rail.Index;previousSeed=rail.HasSeedStep;}
   rail.ShowSeedStep(true);
   title.Text=manual?UI.T("初始 Seed","Initial seed"):UI.T("目标 Seed   ","Target seed   ")+target.ToString("X8");
   apply.Visible=!manual;
   if(!host.Visible)host.Show();
   Arrange();Show();BringToFront();rail.Index=1;host.Activate();
   FillOrigins();seeds.Focus();
  }
  void RefreshChoice(){
   apply.Enabled=launch.Enabled=!pending&&seeds.SelectedItems.Count==1;
   if(!launch.Enabled)return;
   expected=(uint)seeds.SelectedItems[0].Tag;
   if(bot){
    details.Text=UI.T("当前选择   初始 Seed","Selected initial seed");
    time.Text=expected.ToString("X4")+(exact?"":"    "+seeds.SelectedItems[0].SubItems[1].Text+UI.T(" 帧"," advances"));
    hint.Text=UI.T("在「继续游戏」菜单或标题画面开始。自动尝试按 A，命中即暂停。","Start at Continue or the title screen. The bot presses A and pauses on a match.");
    launch.Text=!pilot.NativeRunning?UI.T("启动游戏","Start game"):UI.T("开始刷 Seed","Start Seed Bot");
    return;
   }
   details.Text=UI.T("模拟器启动时间","Emulator boot time");
   time.Text=RsTimes.Value[expected].ToString("yyyy-MM-dd   HH:mm");
   hint.Text=UI.T("启动后选择「继续游戏」。载入即时存档会覆盖当前 Seed。","Continue from the game save. Loading a save state replaces the seed.");
   launch.Text=pilot.NativeRunning?UI.T("设时并重启","Restart via RTC"):UI.T("设时并启动","Start via RTC");
  }
  void StartSeed(){
   if(!pilot.NativeRunning){
    if(pilot.Home!=null)pilot.Home.LaunchStaticGame(pilot.staticPath);
    RefreshChoice();return;
   }
   if(pilot.busy||pilot.starterActive||pilot.FieldBusy||pilot.PairBusy||!pilot.loaded||!pilot.HasTrainerIds){
    hint.Text=UI.T("请先结束其他任务，并确认已读取游戏存档。","Finish other tasks and check that the save is loaded.");return;
   }
   string dir=pilot.bridgeDir;
   int job=++pilot.tidJob;
   mask=new byte[65536];
   foreach(ListViewItem row in seeds.Items)
    if(row.Selected||(!exact&&multiple.Checked))mask[(uint)row.Tag]=1;
   try{
    if(File.Exists(Path.Combine(dir,"request"))||File.Exists(Path.Combine(dir,"tid-pending")))return;
    Atomic(Path.Combine(dir,"seed-"+job+".mask"),mask);
    Atomic(Path.Combine(dir,"tid-pending"),Encoding.ASCII.GetBytes("23 "+job+" 0 0 0"));
   }catch(IOException ex){hint.Text=ex.Message;return;}
   source=host==pilot.staticTools?pilot.starterWindow:(Form)pilot.field;
   source.Enabled=false;pilot.seedSearch=this;pilot.busy=pending=true;stopping=false;
   pilot.RefreshButtons();
   seeds.Enabled=apply.Enabled=launch.Enabled=cap.Enabled=multiple.Enabled=false;
   back.Text=UI.T("停止回退","Restore");launch.Text=UI.T("正在刷 Seed","Searching");
   runningText=UI.T("正在识别标题或继续游戏菜单…","Checking title or Continue…");PauseHint();
   pilot.StartWorkers(job,0,pilot.staticPath,dir,mask);
  }
  void CancelSeed(){
   if(stopping)return;
   try{
    pilot.StopWorkers();
    File.Delete(Path.Combine(pilot.bridgeDir,"tid-pending"));
    Atomic(Path.Combine(pilot.bridgeDir,"request"),Encoding.ASCII.GetBytes("9 0 0 0 0"));
    stopping=true;runningText=UI.T("正在回退…","Restoring…");PauseHint();
   }catch(IOException ex){hint.Text=ex.Message;}
  }
  public void PauseHint(){
   hint.Text=File.Exists(Path.Combine(pilot.bridgeDir,"frame.paused"))?pilot.ResumeHint:runningText;
  }
  public void ProgressSeed(long tries,uint last){
   if(stopping)return;
   runningText=UI.T("前台尝试 ","Live attempts ")+tries.ToString("N0")+"    Seed "+last.ToString("X4");
   PauseHint();
  }
  public void EndSeed(int phase,uint hit){
   pilot.StopWorkers();pilot.seedSearch=null;pilot.busy=pending=false;
   if(!source.IsDisposed)source.Enabled=true;
   pilot.RefreshButtons();
   if(IsDisposed)return;
   back.Text=UI.T("上一步","Back");cap.Enabled=multiple.Enabled=seeds.Enabled=true;RefreshChoice();
   if(phase==-3){hint.Text=UI.T("即时状态不可用，请重新进入继续游戏菜单。","State unavailable. Return to Continue.");return;}
   if(phase!=24||hit>65535||mask[hit]==0||pilot.GbaOrigin!=hit){
    hint.Text=phase==-2?UI.T("已回退到开始前的画面","Starting state restored"):
     UI.T("未确认初始 Seed，请从标题或继续游戏菜单重试。","No seed confirmed. Retry at the title or Continue.");return;
   }
   expected=hit;FinishChoice();
   string msg="Seed "+hit.ToString("X4")+String.Format(UI.T(" 已命中，游戏已暂停。按 {0} 恢复后选择「继续游戏」"," matched. Paused. Press {0}, then select Continue."),BindForm.DisplayKey(pilot.keys[11]));
   pilot.seedNotice=msg;
   if(host==pilot.staticTools){pilot.guideStep(1);pilot.starterStatus.Text=msg;}
   else pilot.field.RunStatus.Text=msg;
  }
  public void Dismiss(){
   if(bot&&pending){CancelSeed();return;}
   if(Visible){rail.ShowSeedStep(previousSeed);rail.Index=previous;}
   Hide();pending=false;transfer=null;
   seeds.Enabled=apply.Enabled=launch.Enabled=back.Enabled=true;
  }
  void Accept(bool boot){
   if(pending||seeds.SelectedItems.Count!=1)return;
   if(boot){
    if(bot){StartSeed();return;}
    pilot.BootRs(host,expected,()=>{
     pending=true;seeds.Enabled=apply.Enabled=launch.Enabled=false;
     hint.Text=UI.T("正在核对开机 Seed…","Checking initial seed…");
    });
   }else FinishChoice();
  }
  void FinishChoice(){
   var use=transfer;
   Dismiss();
   if(use!=null)use(expected,idDistance(expected,goal));
  }
  public void Check(){
   if(bot||!pending||pilot.nativeFrame<5)return;
   if(pilot.GbaOrigin!=expected){
    pending=false;seeds.Enabled=apply.Enabled=launch.Enabled=true;
    RefreshChoice();
    hint.Text=UI.T("开机 Seed 不符，实际为 ","Seed mismatch. Actual ")+pilot.GbaOrigin.ToString("X4");
    return;
   }
   FinishChoice();
   if(host==pilot.staticTools)pilot.guideStep(1);
  }
 }
 RsStep staticRtc;
 void ChooseRs(Form owner,uint target,bool exact,Action<uint,uint> apply){
  var panel=owner==starterWindow?staticRtc:((FieldWindow)owner).rtc;
  panel.Open(target,exact,apply);
 }
 void UseRsSeed(Form owner,TextBox box){
   ushort value;
   if(!ushort.TryParse(box.Text,System.Globalization.NumberStyles.HexNumber,null,out value)){
    MessageBox.Show(owner,UI.T("初始 Seed 范围为 0000–FFFF。","Enter a seed from 0000 to FFFF."));return;
   }
   ChooseRs(owner,value,true,null);
 }
 Encounter[] StaticTable(){
  if(!Frlg&&!RubySapphire)return encounters;
  string dir=Resource(@"assets\gen3");
  string suffix=UI.English?"_en.txt":"_zh.txt";
  var names=File.ReadAllLines(Path.Combine(dir,"species"+suffix));
  var abilities=File.ReadAllLines(Path.Combine(dir,"abilities"+suffix));
  var categories=UI.T("御三家|化石|礼物|游戏城|定点|传说|配信|游走","Starters|Fossils|Gifts|Game Corner|Stationary|Legends|Events|Roamers").Split('|');
  var result=new List<Encounter>();
  foreach(var line in File.ReadAllLines(Path.Combine(dir,"static.txt"))){
   var fields=line.Split();
   if(!fields[0].Contains(romCode.Substring(0,3)))continue;
   int cat=int.Parse(fields[1]),n=int.Parse(fields[2]);
   result.Add(new Encounter(categories[cat],names[n-1]+"   Lv."+fields[4],int.Parse(fields[3]),int.Parse(fields[5]),
    cat<4?1:cat==7?3:2,abilities[int.Parse(fields[6])-1],abilities[int.Parse(fields[7])-1]));
  }
  return result.ToArray();
 }
 Func<string,string[],List<KeyValuePair<string,Func<bool>>>> staticEncounterActions;
 Form starterWindow;
 Label starterStatus;
 Button starterRun;
 bool starterActive,monitoring,autoMeasuring;
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern IntPtr SetCueBanner(IntPtr handle,int message,IntPtr flags,string text);
 Button monitorButton;
 Action refreshSeed;
 Action<uint,uint> setStaticOrigin;
 TextBox offsetField;
 string offsetPath;
 static readonly string[] natures=UI.T("勤奋 怕寂寞 勇敢 固执 顽皮 大胆 坦率 悠闲 淘气 乐天 胆小 急躁 认真 爽朗 天真 内敛 慢吞吞 冷静 害羞 马虎 温和 温顺 自大 慎重 浮躁","Hardy Lonely Brave Adamant Naughty Bold Docile Relaxed Impish Lax Timid Hasty Serious Jolly Naive Modest Mild Quiet Bashful Rash Calm Gentle Sassy Careful Quirky").Split(' ');
 internal static uint NextSeed(uint x){return unchecked(x*0x41c64e6du+0x6073u);}
 internal static uint MethodOne(uint seed,out string iv){
  return StaticResult(seed,false,out iv);
 }
 internal static uint StaticResult(uint seed,bool method4,out string iv){
  uint a=NextSeed(seed),b=NextSeed(a);
  int[] values=new int[6];
  ReadIVs(b,method4,values);
  iv=String.Join("/",values);
  return (a>>16)|(b&0xffff0000);
 }
 static void ReadIVs(uint afterPid,bool method4,int[] values){
  uint c=NextSeed(afterPid),d=NextSeed(c);
  if(method4)d=NextSeed(d);
  int x=(int)(c>>16),y=(int)(d>>16);
  values[0]=x&31;values[1]=(x>>5)&31;values[2]=(x>>10)&31;
  values[3]=(y>>5)&31;values[4]=(y>>10)&31;values[5]=y&31;
 }
  static readonly string[] IVNames={"HP",UI.T("攻击","Atk"),UI.T("防御","Def"),UI.T("特攻","SpA"),UI.T("特防","SpD"),UI.T("速度","Spe")};
 // Shared section headings stay on the same baseline across calculator modes.
 static Control CalcSection(Form host,int kind){
  var title=new Label{Name="CalcSection"+kind,Text=new[]{UI.T("设置","Settings"),UI.T("筛选项","Filters"),UI.T("乱数信息","RNG info")}[kind],
   Font=new Font(host.Font,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(39,53,69)};
  title.Paint+=(o,e)=>{
   int x=TextRenderer.MeasureText(title.Text,title.Font).Width+10;
   if(x<title.Width)using(var pen=new Pen(Color.FromArgb(218,225,231)))e.Graphics.DrawLine(pen,x,title.Height/2,title.Width,title.Height/2);
  };
  host.Controls.Add(title);return title;
 }
 sealed class IVBound:NumericUpDown {
  readonly int fallback;
  internal IVBound(int initial){Maximum=31;fallback=initial;Value=initial;}
  protected override void OnTextChanged(EventArgs e){
   base.OnTextChanged(e);
   if(Text.Length!=0||!UserEdit)return;
   UserEdit=false;
   Value=fallback;
   UpdateEditText();
   Select(0,Text.Length);
  }
 }
 static NumericUpDown[,] IVFields(Form f,int left,int top,EventHandler invalidate){
  var ivPanel=new Panel();
  ivPanel.SetBounds(left,top,666,104);f.Controls.Add(ivPanel);
  var stats=IVNames;
  var shortcuts=new ToolTip();
  f.Disposed+=(o,e)=>shortcuts.Dispose();
  var bounds=new NumericUpDown[2,6];
  for(int i=-1;i<6;i++){
   int x=i<0?0:91+i*97;
   Control heading;
   if(i<0)heading=new Label{Text=UI.T("个体值","IVs"),TextAlign=ContentAlignment.MiddleLeft};
   else{
    var statButton=new Button{Text=stats[i],FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(240,245,247),ForeColor=Color.FromArgb(22,85,101)};
    statButton.FlatAppearance.BorderSize=0;
    statButton.FlatAppearance.MouseOverBackColor=Color.FromArgb(208,231,237);
    heading=statButton;
   }
   heading.SetBounds(x,0,i<0?78:90,26);ivPanel.Controls.Add(heading);
   if(i>=0){
    int stat=i;
    heading.Cursor=Cursors.Hand;
    shortcuts.SetToolTip(heading,UI.T("单击：清空\nCtrl + 单击：31\nAlt + 单击：30–31\nCtrl + Alt + 单击：0","Click to reset\nCtrl + click for 31\nAlt + click for 30–31\nCtrl + Alt + click for 0"));
    heading.Click+=(o,e)=>ApplyIV(bounds,stat,ModifierKeys);
   }
   for(int row=0;row<2;row++){
    string title=row==0?UI.T("最小","Min"):UI.T("最大","Max");
    int y=31+row*33;
    if(i<0){
     var label=new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft};
     label.SetBounds(x,y,78,28);ivPanel.Controls.Add(label);
     continue;
    }
    var field=bounds[row,i]=new IVBound(row==0?0:31){AccessibleName=stats[i]+title};
    field.SetBounds(x,y,90,29);field.ValueChanged+=invalidate;ivPanel.Controls.Add(field);
   }
  }
  return bounds;
 }
 static void ApplyIV(NumericUpDown[,] bounds,int stat,Keys modifiers){
  bool zero=modifiers==(Keys.Control|Keys.Alt);
  bounds[0,stat].Value=modifiers==Keys.Control?31:modifiers==Keys.Alt?30:0;
  bounds[1,stat].Value=zero?0:31;
 }
 static bool MatchIVs(int[] values,int[] low,int[] high){
  for(int i=0;i<6;i++)if(values[i]<low[i]||values[i]>high[i])return false;
  return true;
 }
 // PokéFinder Utilities::getShiny<true> uses the Gen III threshold.
 static int ShinyType(uint pid,uint trainer){
  uint xor=(pid^(pid>>16)^trainer^(trainer>>16))&65535;
  return xor==0?2:xor<8?1:0;
 }
 static readonly string[] powerTypes=UI.T("格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶","Fighting Flying Poison Ground Rock Bug Ghost Steel Fire Water Grass Electric Psychic Ice Dragon Dark").Split(' ');
 static readonly int[] powerOrder={0,1,2,5,3,4};
 static int HiddenPower(int[] values,out int strength){
  int type=0,power=0;
  for(int i=0;i<6;i++){
   int iv=values[powerOrder[i]];
   type|=(iv&1)<<i;power|=((iv>>1)&1)<<i;
  }
  strength=30+power*40/63;
  return type*15/63;
 }
 static uint PrevSeed(uint seed){return unchecked((seed-0x6073u)*0xeeb9eb65u);}
 static string IVPresetTitle{get{return UI.T("个体值预设","IV preset");}}
 // 1..6 count perfect IVs, 7 counts any five stats >=30. Other presets use explicit ranges.
 static int IVRequirement(ComboBox choice){
  return choice.SelectedIndex>=1&&choice.SelectedIndex<=7?choice.SelectedIndex:0;
 }
 static void SetupIVPresets(ComboBox choice,NumericUpDown[,] limits){
  choice.AccessibleName=IVPresetTitle;
  choice.Items.Add(UI.T("任意","Any"));
  for(int i=1;i<6;i++)choice.Items.Add(UI.T("至少 ","Min ")+i+"V");
  choice.Items.AddRange(new[]{"6V",UI.T("至少 5 项 30–31","5+ stats 30–31"),UI.T("全部 30–31","All 30–31"),
   "6U",UI.T("5V 攻击不限","5V, any Atk"),UI.T("5V 特攻不限","5V, any SpA"),UI.T("自定义","Custom")});
  choice.SelectedIndex=0;
  bool applying=false,wasRange=false;
  choice.SelectedIndexChanged+=(o,e)=>{
   int mode=choice.SelectedIndex;
   if(mode==12){wasRange=false;return;}
   bool range=mode>=8||mode==6;
   if(!range&&!wasRange&&mode!=0)return;
   applying=true;
   try{
    for(int i=0;i<6;i++){
     bool any=!range||mode==10&&i==1||mode==11&&i==3;
     limits[0,i].Value=any?0:mode==8||mode==9?30:31;
     limits[1,i].Value=mode==9?30:31;
    }
    wasRange=range;
   }finally{applying=false;}
  };
  foreach(NumericUpDown input in limits)input.ValueChanged+=(o,e)=>{
   if(!applying&&(choice.SelectedIndex==0||wasRange))choice.SelectedIndex=12;
  };
 }
 // Index the two 15-bit IV rolls. Each matching low half has two possible top bits.
 static bool EnoughPerfect(int[] values,int required){
  if(required==0)return true;
  int minimum=required==7?30:31;
  if(required==7)required=5;
  for(int i=0;i<6;i++)if(values[i]>=minimum&&--required==0)return true;
  return false;
 }
 static IEnumerable<uint> StaticSeeds(int[] lo,int[] hi,bool fourth,int required){
  int floor=required==7?30:31;
  if(required==7)required=5;
  int[] head=new int[32768],next=new int[65536];
  for(uint i=0;i<65536;i++){
   uint state=NextSeed(i);
   if(fourth)state=NextSeed(state);
   int bucket=(int)(state>>16)&32767;
   next[i]=head[bucket];head[bucket]=(int)i+1;
  }
  uint mul=fourth?0xc2a29a69u:0x41c64e6du;
  for(int hp=lo[0];hp<=hi[0];hp++)
  for(int atk=lo[1];atk<=hi[1];atk++)
  for(int def=lo[2];def<=hi[2];def++){
   int need=required-(hp>=floor?1:0)-(atk>=floor?1:0)-(def>=floor?1:0);
   if(need>3)continue;
   uint first=(uint)(hp|(atk<<5)|(def<<10));
   int shift=(int)unchecked(first*mul)&32767;
   // Enforce the preset minimum when every remaining slot is needed.
   for(int spa=need==3?Math.Max(floor,lo[3]):lo[3];spa<=hi[3];spa++)
   for(int spd=need-(spa>=floor?1:0)==2?Math.Max(floor,lo[4]):lo[4];spd<=hi[4];spd++){
    int last=need-(spa>=floor?1:0)-(spd>=floor?1:0);
    for(int spe=last==1?Math.Max(floor,lo[5]):lo[5];spe<=hi[5];spe++){
     if(last>(spe>=floor?1:0))continue;
     int second=spe|(spa<<5)|(spd<<10);
     for(int j=head[(second-shift)&32767];j!=0;j=next[j-1]){
      uint roll=(first<<16)|(uint)(j-1);
      uint seed=PrevSeed(PrevSeed(PrevSeed(roll)));
      yield return seed;
      yield return seed^0x80000000u;
     }
    }
   }
  }
 }
 static IEnumerable<uint> RoamerSeeds(int[] lo,int[] hi){
  for(int attack=lo[1];attack<=Math.Min(7,hi[1]);attack++)
  for(int hp=lo[0];hp<=hi[0];hp++)
  for(uint i=0;i<0x1000000;i++){
   uint v=((i>>16)<<24)|((uint)(attack*32+hp)<<16)|(i&65535);
   yield return PrevSeed(PrevSeed(PrevSeed(v)));
  }
 }
 static IEnumerable<uint> ForwardSeeds(uint seed,uint start,uint count){
  seed=AdvanceSeed(seed,start);
  for(uint i=0;i<count;i++,seed=NextSeed(seed))yield return seed;
 }
 // Local AXVJ, AXPJ and BPEJ rev 0 bag confirmations, all three starters.
 internal static string DefaultOffset(string code,int revision,int species,int options){
  if(code=="BPGJ"&&revision==0&&species>=243&&species<=245&&options==31001)return "2";
  if(revision!=0||options!=11001)return "";
  if(code=="BPRJ"&&(species==1||species==4||species==7))return "2";
  return (code=="BPEJ"||code=="AXVJ"||code=="AXPJ")&&(species==277||species==280||species==283)?"2":"";
 }
 internal void OpenStarter(){
  if(PairBusy||seedSearch!=null)return;
  HidePairs();
  if(FieldBusy)return;
  HideField();
  if(NativeRunning&&!busy){
   if(calculator!=null&&!calculator.IsDisposed)calculator.Hide();
   automation.Hide();
  }
  if(starterWindow!=null&&!starterWindow.IsDisposed){
   monLine.Text=saveText;
   if(!starterActive)guideStep(guidePage);
   starterWindow.WindowState=FormWindowState.Normal;starterWindow.Show();staticTools.Show();starterWindow.Activate();
   DockVisible();
   return;
  }
  BuildStarter();
  Attach(starterWindow);starterWindow.Show();staticTools.Show();DockVisible();
 }
 void BuildStarter(){
  var entries=StaticTable();
  var f=starterWindow=new Form{Text=Library.GameName(romCode.Substring(0,3))+UI.T("定点乱数"," Static Encounters"),Icon=Icon,ClientSize=new Size(700,650),Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,StartPosition=FormStartPosition.CenterScreen};
  f.MinimumSize=new Size(590,f.Height);
  var category=new ComboBox{Name="Category",DropDownStyle=ComboBoxStyle.DropDownList};
  foreach(var item in entries)if(!category.Items.Contains(item.Category))category.Items.Add(item.Category);
  var species=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=15,IntegralHeight=false,DropDownHeight=360};
  species.Name="Species";
  var method=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  method.Items.AddRange(new[]{"Method 1","Method 4"});method.SelectedIndex=0;
  var trigger=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  trigger.Items.AddRange(new[]{UI.T("按 A","Press A"),UI.T("向上","Up"),UI.T("向下","Down"),UI.T("向左","Left"),UI.T("向右","Right")});trigger.SelectedIndex=0;
  int[] keys={1,64,128,32,16};
  var shiny=new ComboBox{Name="Shiny",AccessibleName=UI.T("异色","Shiny"),DropDownStyle=ComboBoxStyle.DropDownList};
  string[] labels={UI.T("非异色","No"),UI.T("星星","Star"),UI.T("方块","Square")};
  shiny.Items.AddRange(new[]{UI.T("任意","Any"),UI.T("星星","Star"),UI.T("方块","Square"),UI.T("星星/方块","Star/Square")});
  shiny.SelectedIndex=0;
  var nature=new MultiFilter(UI.T("全部性格","All natures"),natures);
  var find=new Button{Text=UI.T("生成","Generate")};
  var grid=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom};
  string[] names={UI.T("帧数","Advances"),"PID",UI.T("性格","Nature"),UI.T("性别","Sex"),UI.T("异色","Shiny"),IVNames[0],IVNames[1],IVNames[2],IVNames[3],IVNames[4],IVNames[5],UI.T("特性","Ability"),UI.T("觉醒属性","HP type")};
  grid.Font=new Font(f.Font.FontFamily,9);
  int[] widths={84,84,71,52,62,42,46,46,46,46,46,94,95};
  for(int i=0;i<names.Length;i++)grid.Columns.Add(names[i],widths[i]);
  ResultOrder.Enable(grid,5,1,0);
  var note=starterStatus=new Label{Text="",Anchor=AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right};
  var run=starterRun=new Button{Text=UI.T("自动确认","Auto confirm"),Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  category.SetBounds(16,56,148,32);species.SetBounds(174,56,135,32);species.DropDownWidth=214;
  var level=new TextBox{ReadOnly=true,BackColor=Color.WhiteSmoke,TabStop=false,TextAlign=HorizontalAlignment.Center,AccessibleName=UI.T("等级","Level")};
  level.SetBounds(317,56,71,32);f.Controls.Add(level);
  method.SetBounds(398,56,138,32);trigger.SetBounds(546,56,136,32);
  nature.SetBounds(16,97,148,32);shiny.SetBounds(398,98,138,32);find.SetBounds(512,256,170,34);
  foreach(var action in new[]{find,run}){
   action.FlatStyle=FlatStyle.Flat;action.FlatAppearance.BorderSize=0;
   UI.PrimaryButton(action);
  }
  grid.SetBounds(16,304,666,282);note.SetBounds(16,598,470,40);run.SetBounds(512,588,170,42);
  f.Controls.AddRange(new Control[]{category,species,method,trigger,nature,shiny,find,grid,note,run});

  var gen=new RadioButton{Text=UI.T("生成器","Generator"),Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter};
  var all=new RadioButton{Text=UI.T("检索器","Searcher"),Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter};
  gen.SetBounds(16,6,113,38);all.SetBounds(129,6,113,38);
  foreach(var tab in new[]{gen,all}){
   tab.FlatStyle=FlatStyle.Flat;tab.FlatAppearance.BorderSize=0;tab.Cursor=Cursors.Hand;
   tab.FlatAppearance.CheckedBackColor=Color.White;
   tab.FlatAppearance.MouseOverBackColor=Color.FromArgb(243,247,248);
   tab.Paint+=(o,e)=>{
    Library.PaintSwitch(e.Graphics,tab,tab==gen,tab.Checked);
   };
   tab.CheckedChanged+=(o,e)=>tab.Invalidate();
  }
  f.Controls.AddRange(new Control[]{gen,all});
  find.Cursor=run.Cursor=Cursors.Hand;

  IEnumerator<uint> cursor=null;
  bool fetching=false;
  EventHandler invalidate=(o,e)=>{
   cursor=null;
   if(starterActive)return;
   if(grid.Items.Count>0&&o!=gen&&o!=species&&o!=category){
    note.Text=grid.Items.Count.ToString("N0")+UI.T(" 条  上次结果"," previous results");return;
   }
   ResultOrder.Reset(grid);grid.Items.Clear();
   note.Text="";
  };
  // Keep the seed shown alongside results fixed to that search, including later pages.
  var seedLabel=new Label{Text=UI.T("初始 Seed","Initial seed"),TextAlign=ContentAlignment.MiddleLeft};
  var seedBox=new TextBox{Name="Seed",AccessibleName="Seed",MaxLength=8,CharacterCasing=CharacterCasing.Upper,Text="00000000"};

  var fromGame=new CheckBox{Name="ReadSeed",Text=UI.T("从游戏读取","Read from game"),Checked=NativeRunning};
  var trainerLabel=new Label{TextAlign=ContentAlignment.MiddleRight};
  seedLabel.SetBounds(16,54,54,29);seedBox.SetBounds(72,55,142,30);
  fromGame.SetBounds(228,53,174,31);trainerLabel.SetBounds(404,54,278,29);
  var initial=new NumericUpDown{Name="InitialAdvances",Maximum=uint.MaxValue};
  var maximum=new NumericUpDown{Name="MaxAdvances",Minimum=1,Maximum=uint.MaxValue,Value=10000000};
  bool syncInitial=true,updatingInitial=false;
  initial.ValueChanged+=(o,e)=>{if(!updatingInitial){syncInitial=false;invalidate(o,e);}};
  maximum.ValueChanged+=invalidate;
  Action syncFrame=()=>{
   if(!syncInitial||initial.ContainsFocus)return;
   updatingInitial=true;
   try{initial.Value=GbaAdvances;}finally{updatingInitial=false;}
  };
  var seedControls=new Control[]{seedLabel,seedBox,fromGame,initial,maximum};f.Controls.Add(trainerLabel);
  f.Controls.AddRange(seedControls);
  bool seedFrozen=false;
  Action<uint> showSeed=value=>{
   string text=value.ToString("X8");
   if(seedBox.Text==text)return;
   seedFrozen=true;seedBox.Text=text;seedFrozen=false;
  };
  refreshSeed=()=>{
   if(f.IsDisposed||!gen.Checked)return;
   if(!fetching&&cursor==null&&grid.Items.Count==0){
    if(fromGame.Checked&&loaded){showSeed(GbaOrigin);syncFrame();}
    var pair=StaticTrainer;
    trainerLabel.Text=pair.HasValue?String.Format("TID {0:D5}    SID {1:D5}",pair.Value&65535,pair.Value>>16):"";
   }
  };
  seedBox.ReadOnly=fromGame.Checked;
  seedBox.TextChanged+=(o,e)=>{if(!seedFrozen)invalidate(o,e);};
  fromGame.CheckedChanged+=(o,e)=>{
   syncInitial=fromGame.Checked;seedBox.ReadOnly=fromGame.Checked;invalidate(o,e);refreshSeed();
   if(!fromGame.Checked){seedBox.Focus();seedBox.SelectAll();}
  };
  var genderFilter=new ComboBox{Name="Gender",DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=150};
  genderFilter.Items.AddRange(new[]{UI.T("任意","Any"),"♂","♀",UI.T("无性别","Genderless")});
  genderFilter.SelectedIndex=0;genderFilter.SelectedIndexChanged+=invalidate;
  var ability=new ComboBox{Name="Ability",DropDownStyle=ComboBoxStyle.DropDownList};
  var power=new MultiFilter(UI.T("觉醒力量","Hidden Power"),powerTypes);
  var minPower=new NumericUpDown{Minimum=30,Maximum=70,Value=30,AccessibleName=UI.T("最低威力","Min power")};
  var maxPower=new NumericUpDown{Minimum=30,Maximum=70,Value=70,AccessibleName=UI.T("最高威力","Max power")};
  var powerLabel=new Label{Text=UI.T("觉醒威力","Power"),TextAlign=ContentAlignment.MiddleLeft};
  var dash=new Label{Text="–",TextAlign=ContentAlignment.MiddleCenter};
  ability.SetBounds(174,111,214,30);power.SetBounds(546,111,136,27);
  nature.SetBounds(16,111,148,27);shiny.SetBounds(398,111,138,30);
  f.Controls.AddRange(new Control[]{genderFilter,ability,power,powerLabel,minPower,dash,maxPower});

  ability.SelectedIndexChanged+=invalidate;power.Changed+=invalidate;
  minPower.ValueChanged+=invalidate;maxPower.ValueChanged+=invalidate;
  species.SelectedIndexChanged+=(o,e)=>{
   var selected=species.SelectedItem as Encounter;
   level.Text=selected==null?"":selected.Name.Substring(selected.Name.LastIndexOf("Lv.",StringComparison.Ordinal)+3);
   ability.Items.Clear();ability.Items.Add(UI.T("任意","Any"));
   if(selected!=null)ability.Items.AddRange(selected.Abilities);
   ability.SelectedIndex=0;
  };
  method.SelectedIndexChanged+=invalidate;
  shiny.SelectedIndexChanged+=invalidate;nature.Changed+=invalidate;
  category.SelectedIndexChanged+=(o,e)=>{
   trigger.Visible=category.SelectedIndex!=0;method.Width=trigger.Visible?138:284;trigger.SelectedIndex=0;
   species.Items.Clear();
   foreach(var item in entries)if(item.Category==(string)category.SelectedItem)species.Items.Add(item);
   species.SelectedIndex=category.SelectedIndex==0&&romCode.StartsWith("BPE")?3:0;
  };
  category.SelectedIndex=0;
  var bounds=IVFields(f,16,148,invalidate);
  var ivPanel=bounds[0,0].Parent;
  var perfect=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  SetupIVPresets(perfect,bounds);
  perfect.SetBounds(16,258,148,32);f.Controls.Add(perfect);
  perfect.SelectedIndexChanged+=invalidate;
  var resetIV=new Button{Text=UI.T("重置个体值","Reset IVs")};
  resetIV.FlatStyle=FlatStyle.Flat;resetIV.FlatAppearance.BorderColor=Color.LightGray;resetIV.Cursor=Cursors.Hand;
  resetIV.SetBounds(398,256,104,34);f.Controls.Add(resetIV);
  resetIV.Click+=(o,e)=>{perfect.SelectedIndex=0;for(int i=0;i<6;i++){bounds[0,i].Value=0;bounds[1,i].Value=31;}};
  Action<bool> enableInputs=enabled=>{
   initial.Enabled=maximum.Enabled=fromGame.Enabled=seedBox.Enabled=gen.Enabled=all.Enabled=enabled;
   genderFilter.Enabled=ability.Enabled=power.Enabled=minPower.Enabled=maxPower.Enabled=enabled;
   monitorButton.Enabled=enabled&&NativeRunning;
   offsetField.Enabled=perfect.Enabled=resetIV.Enabled=ivPanel.Enabled=category.Enabled=enabled;
   species.Enabled=method.Enabled=trigger.Enabled=nature.Enabled=shiny.Enabled=find.Enabled=grid.Enabled=enabled;
  };
  run.TextChanged+=(o,e)=>enableInputs(!starterActive);
  uint trainer=0,origin=0;bool searchTarget=false;
  bool known=false;int plannedShiny=0;
  gen.CheckedChanged+=(o,e)=>{
   foreach(var control in seedControls)control.Visible=gen.Checked;
   find.Text=gen.Checked?UI.T("生成","Generate"):UI.T("检索","Search");
   grid.Columns[0].Text=gen.Checked?UI.T("帧数","Advances"):UI.T("Seed","Seed");
   shiny.SelectedIndex=0;
   invalidate(o,e);
  };
  foreach(var control in seedControls)control.Visible=false;
  if(loaded&&HasTrainerIds)gen.Checked=true;
  else{all.Checked=true;find.Text=UI.T("检索","Search");grid.Columns[0].Text=UI.T("Seed","Seed");shiny.SelectedIndex=0;}
  var pidMenu=new ContextMenuStrip();
  var lookup=new ToolStripMenuItem(UI.T("用 PID 查 TID/SID","Find shiny IDs"));
  pidMenu.Items.Add(lookup);
  ResultExport.Attach(grid,pidMenu);
  foreach(int type in new[]{3,1,2}){
   int selectedType=type;
   lookup.DropDownItems.Add(type==3?UI.T("星星/方块","Star/Square"):labels[type],null,(o,e)=>{
    if(grid.SelectedItems.Count!=1||busy||starterActive||fetching||PairBusy)return;
    uint requested=Convert.ToUInt32(grid.SelectedItems[0].SubItems[1].Text,16);
    PlanGbaIds(requested,selectedType,false);
   });
  }
  grid.MouseUp+=(o,e)=>{
   if(e.Button!=MouseButtons.Right||starterActive||fetching||busy)return;
   var row=grid.GetItemAt(e.X,e.Y);
   if(row==null)return;
   row.Selected=row.Focused=true;
   pidMenu.Show(grid,e.Location);
  };
  grid.KeyDown+=(o,e)=>{
   if((e.KeyCode==Keys.Apps||e.Shift&&e.KeyCode==Keys.F10)&&grid.SelectedItems.Count==1){
    e.SuppressKeyPress=true;
    var rect=grid.SelectedItems[0].Bounds;
    pidMenu.Show(grid,rect.Left+24,rect.Bottom);
   }
  };
  f.Disposed+=(o,e)=>pidMenu.Dispose();
  grid.SelectedIndexChanged+=(o,e)=>{
   if(grid.SelectedItems.Count!=1||starterActive||fetching||!all.Checked)return;
   uint target=(uint)grid.SelectedItems[0].Tag;
   if(plannedShiny!=0){note.Text=UI.T("双击结果检索目标 TID/SID","Double-click to find IDs");return;}
   if(Frlg){note.Text=UI.T("双击目标选择初始 Seed 并自动刷取","Double-click to choose an initial seed and run Seed Bot");return;}
   if(RubySapphire){note.Text=UI.T("双击结果选择初始 Seed 和启动时间","Double-click to select initial seed and RTC");return;}
   note.Text=UI.T("帧数 ","Advances ")+idDistance(loaded?GbaOrigin:0,target)+(loaded?UI.T("    距当前 ","    Remaining ")+idDistance(data[0],target):"");
  };
  EventHandler search=async (o,e)=>{
   if(busy||starterActive||fetching)return;
   bool reverse=all.Checked;searchTarget=false;
   ResultOrder.Reset(grid);
   grid.Columns[0].Text=reverse?UI.T("Seed","Seed"):UI.T("帧数","Advances");
   int[] low=new int[6],high=new int[6];
   for(int j=0;j<6;j++){
    low[j]=(int)bounds[0,j].Value;high[j]=(int)bounds[1,j].Value;
    if(low[j]>high[j]){note.Text=IVNames[j]+UI.T("的最低值不能超过最高值。"," minimum exceeds maximum.");bounds[0,j].Focus();return;}
   }
   int required=IVRequirement(perfect);
   if(!EnoughPerfect(high,required)){note.Text=UI.T("个体值预设与上限冲突","Too many perfect IVs for these limits");return;}
   int slot=ability.SelectedIndex-1,element=power.Mask,genderIndex=genderFilter.SelectedIndex;
   int minimum=(int)minPower.Value,powerLimit=(int)maxPower.Value;
   if(minimum>powerLimit){note.Text=UI.T("威力下限超过上限","Invalid power range");return;}
   bool method4=method.SelectedIndex==1;
   var choice=(Encounter)species.SelectedItem;
   bool bugged=choice.Source==3&&(Frlg||RubySapphire);
   if(bugged&&(low[1]>7||low[2]+low[3]+low[4]+low[5]>0||required>1)){
    note.Text=UI.T("游走宝可梦的攻击个体值最高为 7，除 HP 和攻击外均为 0。","Roamers have Atk 0–7 and zero Def, SpA, SpD and Spe.");return;
   }
   int filter=nature.Mask,shinyFilter=shiny.SelectedIndex;
   {
    known=StaticTrainer.HasValue;trainer=StaticTrainer.GetValueOrDefault();
    if(!reverse){
     if(fromGame.Checked){
      if(!loaded){note.Text=UI.T("请先打开游戏或手动填写 Seed","Open the game or enter a seed");return;}
      origin=GbaOrigin;syncFrame();
     }else if(!uint.TryParse(seedBox.Text,System.Globalization.NumberStyles.HexNumber,null,out origin)){
      note.Text=UI.T("请输入十六进制 Seed","Enter a hexadecimal seed");seedBox.Focus();return;
     }
     showSeed(origin);
    }
    plannedShiny=known?0:shinyFilter;
    if(plannedShiny!=0)shinyFilter=0;
    trainerLabel.Text=known?String.Format("TID {0:D5}    SID {1:D5}",trainer&65535,trainer>>16):
     plannedShiny!=0?UI.T("新档 · 目标","New game · ")+shiny.Text:"";
    cursor=(reverse?(bugged?RoamerSeeds(low,high):StaticSeeds(low,high,method4,required)):ForwardSeeds(origin,(uint)initial.Value,(uint)maximum.Value)).GetEnumerator();
   }
   if(cursor==null)return;
   guideStep(0);
   var page=cursor;
   fetching=true;enableInputs(false);run.Enabled=false;note.Text=UI.T("计算中…","Searching…");
   var rows=new List<ListViewItem>();
   bool done=await Task.Run(()=>{
    var values=new int[6];
    while(rows.Count<10001){
     if(!page.MoveNext())return true;
     uint seed=page.Current,a=NextSeed(seed),b=NextSeed(a);
     uint pid=(a>>16)|(b&0xffff0000);
     if(slot>=0&&(pid&1)!=slot)continue;
     if(genderIndex>0&&choice.Gender(pid)!=(genderIndex==1?"♂":genderIndex==2?"♀":"—"))continue;
     int kind=ShinyType(pid,trainer);
     if(!MatchesShiny(shinyFilter,kind))continue;
     if(filter!=0&&(filter&(1<<(int)(pid%25)))==0)continue;
     ReadIVs(b,method4,values);
     if(bugged){values[1]&=7;Array.Clear(values,2,4);}
     if(!MatchIVs(values,low,high)||!EnoughPerfect(values,required))continue;
     int strength;
     int hp=HiddenPower(values,out strength);
     if((element!=0&&(element&(1<<hp))==0)||strength<minimum||strength>powerLimit)continue;
     string first=reverse?seed.ToString("X8"):idDistance(origin,seed).ToString();
     rows.Add(new ListViewItem(new[]{first,pid.ToString("X8"),natures[pid%25],choice.Gender(pid),known?labels[kind]:plannedShiny!=0?UI.T("待定","TBD"):"—",values[0].ToString(),values[1].ToString(),values[2].ToString(),values[3].ToString(),values[4].ToString(),values[5].ToString(),choice.Abilities[pid&1],powerTypes[hp]+" "+strength}){Tag=seed});
    }
    return false;
   });
   if(f.IsDisposed)return;
   if(!done)rows.RemoveAt(10000);
   cursor=null;
   grid.BeginUpdate();ResultOrder.Reset(grid);grid.Items.Clear();grid.Items.AddRange(rows.ToArray());grid.EndUpdate();
   if(grid.Items.Count>0)grid.Items[0].Selected=true;
   fetching=false;enableInputs(true);run.Enabled=grid.SelectedItems.Count==1;
   if(plannedShiny!=0){note.Text=rows.Count.ToString("N0")+UI.T(" 条候选    选中 PID 后检索 TID/SID"," candidates · Select a PID to find IDs");return;}
   note.Text=(reverse?(known?String.Format("TID {0:D5}    SID {1:D5}    ",trainer&65535,trainer>>16):UI.T("未指定 ID    ","No IDs    ")):"")+
    (done?rows.Count+UI.T(" 条"," results"):UI.T("仅显示前 10,000 条","First 10,000 only"));
  };
  find.Click+=search;
  grid.SelectedIndexChanged+=(o,e)=>{if(staticRtc!=null&&staticRtc.Visible)staticRtc.Dismiss();};
  setStaticOrigin=(boot,advance)=>{
   if(grid.SelectedItems.Count!=1)return;
   var row=(ListViewItem)grid.SelectedItems[0].Clone();
   uint target=(uint)row.Tag;
   gen.Checked=true;shiny.SelectedIndex=0;
   if(RubySapphire||Frlg){fromGame.Checked=false;initial.Value=advance;}
   searchTarget=true;origin=boot;showSeed(origin);
   known=StaticTrainer.HasValue;trainer=StaticTrainer.GetValueOrDefault();
   row.Text=idDistance(origin,target).ToString();
   row.SubItems[4].Text=known?labels[ShinyType(Convert.ToUInt32(row.SubItems[1].Text,16),trainer)]:"—";
   ResultOrder.Reset(grid);grid.Items.Clear();grid.Items.Add(row);row.Selected=true;
   if(Frlg)note.Text="Seed "+origin.ToString("X4")+"    "+UI.T("帧数 ","Advances ")+advance.ToString("N0");
   else if(RubySapphire)note.Text="RTC  "+RsTimes.Value[origin].ToString("yyyy-MM-dd HH:mm")+"    "+UI.T("帧数 ","Advances ")+advance.ToString("N0");
   else note.Text=loaded?UI.T("距当前 ","Remaining ")+idDistance(data[0],target)+UI.T(" 帧"," advances"):UI.T("已定位目标","Target selected");
  };
  Func<bool> planSelected=()=>{
   if(plannedShiny==0||grid.SelectedItems.Count!=1||fetching||starterActive)return false;
   var row=grid.SelectedItems[0];
   uint pid=Convert.ToUInt32(row.SubItems[1].Text,16);
   var pair=StaticTrainer;
   if(!pair.HasValue||!MatchesShiny(plannedShiny,ShinyType(pid,pair.Value))){
    PlanGbaIds(pid,plannedShiny,false);return true;
   }
   trainer=pair.Value;known=true;
   trainerLabel.Text=String.Format("TID {0:D5}    SID {1:D5}",trainer&65535,trainer>>16);
   row.SubItems[4].Text=labels[ShinyType(pid,trainer)];
   return false;
  };
  Action useResult=()=>{
   if(planSelected()||!all.Checked||fetching||starterActive)return;
   if(grid.SelectedItems.Count!=1){note.Text=UI.T("请先选择目标","Select a result");return;}
   if(RubySapphire||Frlg)ChooseRs(f,(uint)grid.SelectedItems[0].Tag,false,setStaticOrigin);
   else setStaticOrigin(loaded?GbaOrigin:0,0);
  };
  grid.DoubleClick+=(o,e)=>useResult();
  if(RubySapphire||Frlg){
   var item=new ToolStripMenuItem(Frlg?UI.T("选择初始 Seed","Select initial seed"):UI.T("选择初始 Seed 和启动时间","Choose initial seed and boot time"));
   item.Click+=(o,e)=>useResult();pidMenu.Items.Insert(0,item);
   pidMenu.Opening+=(o,e)=>item.Visible=all.Checked;
  }
  monitorButton=new Button{FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,Text=UI.T("监控偏移值","Monitor offset")};
  monitorButton.FlatAppearance.BorderColor=UI.Highlight;
  var offsetTitle=new Label{Text=UI.T("偏移值","Offset"),TextAlign=ContentAlignment.MiddleRight};

  offsetField=new TextBox{MaxLength=4,TextAlign=HorizontalAlignment.Center};
  offsetField.HandleCreated+=(o,e)=>SetCueBanner(offsetField.Handle,0x1501,IntPtr.Zero,UI.T("未校准","Unset"));

  Func<int> optionsFor=()=>((Encounter)species.SelectedItem).Source*10000+(method.SelectedIndex==0?1000:4000)+keys[trigger.SelectedIndex];

  EventHandler refreshOffset=(o,e)=>{
   if(species.SelectedItem==null)return;
   var item=(Encounter)species.SelectedItem;
   offsetPath=Path.Combine(root,"offsets",romCode+"-"+romRevision+"-"+item.Species+"-"+optionsFor()+".txt");
   string fallback=DefaultOffset(romCode,romRevision,item.Species,optionsFor());
   offsetField.Text=File.Exists(offsetPath)?File.ReadAllText(offsetPath).Trim():fallback;
  };
  species.SelectedIndexChanged+=refreshOffset;method.SelectedIndexChanged+=refreshOffset;trigger.SelectedIndexChanged+=refreshOffset;
  refreshOffset(null,null);
  offsetField.Leave+=(o,e)=>{
   int value;
   if(offsetField.Text!=""&&(!Int32.TryParse(offsetField.Text,out value)||value<0||value>1024)){note.Text=UI.T("偏移值范围为 0–1024","Offset range 0–1024");return;}
   try{Atomic(offsetPath,Encoding.ASCII.GetBytes(offsetField.Text));}
   catch(IOException ex){note.Text=ex.Message;}
  };
  monitorButton.Click+=(o,e)=>{
   if(!NativeRunning||!loaded||busy||starterActive||!HasTrainerIds){note.Text=UI.T("请先进入游戏","Load your game first");return;}
   try{
    string path=Path.Combine(bridgeDir,"request");
    File.WriteAllText(path+".tmp","8 0 "+data[1]+" "+((Encounter)species.SelectedItem).Species+" "+optionsFor(),Encoding.ASCII);
    File.Move(path+".tmp",path);
    monitoring=starterActive=waitingReply=true;
    run.Text=UI.T("停止监控","Stop monitor");note.Text=UI.T("正在连接","Connecting");
   }catch(IOException ex){note.Text=ex.Message;}
  };
  run.Click+=(o,e)=>{
   if(!starterActive&&guidePage==2){guideStep(0);return;}
   if(!NativeRunning&&guidePage==1){
    if(RubySapphire&&!fromGame.Checked&&origin<=65535)UseRsSeed(f,seedBox);
    else if(Home!=null)Home.LaunchStaticGame(staticPath);
    return;
   }
   if(!starterActive&&guidePage==0){
    if(planSelected())return;
    if((RubySapphire||Frlg)&&all.Checked){useResult();return;}
    if(grid.SelectedItems.Count==1&&(RubySapphire||Frlg)&&origin<=65535&&(!loaded||GbaOrigin!=origin)){
     ChooseRs(f,origin,true,null);return;
    }
    if(grid.SelectedItems.Count==1)guideStep(1);
    else note.Text=UI.T("请选择目标","Select a target");
    return;
   }
   if(!starterActive&&(!NativeRunning||!loaded||!HasTrainerIds)){note.Text=UI.T("尚未读取游戏 ID","Waiting for trainer IDs");return;}
   if(!starterActive&&plannedShiny!=0&&grid.SelectedItems.Count==1&&!MatchesShiny(plannedShiny,ShinyType(Convert.ToUInt32(grid.SelectedItems[0].SubItems[1].Text,16),data[1]))){
    note.Text=UI.T("当前 TID/SID 与目标异色不符","IDs do not match the requested shiny type");return;
   }
   if(!starterActive&&(busy||grid.SelectedItems.Count!=1||(known&&trainer!=data[1]))){note.Text=UI.T("请读取当前游戏并选择目标。","Read the game and select a target.");return;}
   try{
    int offset=0;
    if(!starterActive){
     autoMeasuring=Program.DebugMode||offsetField.Text=="";
     if(!autoMeasuring&&(!Int32.TryParse(offsetField.Text,out offset)||offset<0||offset>1024)){
      note.Text=UI.T("请先监控或填写偏移值（0–1024）","Monitor or enter an offset (0–1024)");return;
     }
     if((RubySapphire||Frlg)&&origin<=65535&&origin!=GbaOrigin){
      if(Frlg){ChooseRs(f,origin,true,null);return;}
      note.Text=UI.T("初始 Seed 不符，请返回目标设时重启","Wrong initial seed. Restart via RTC.");return;
     }
     uint goal=(uint)grid.SelectedItems[0].Tag;
     uint remaining=idDistance(data[0],goal);
     if(remaining>idDistance(origin,goal)||remaining<=offset){note.Text=UI.T("已错过按键时机","Input time has passed");return;}
    }
    string path=Path.Combine(bridgeDir,"request");
    var choice=(Encounter)species.SelectedItem;
    int options=optionsFor();
    if(!starterActive&&autoMeasuring)offset=-1;
    string command=starterActive?"9 0 0 0 0":"7 "+grid.SelectedItems[0].Tag+" "+data[1]+" "+choice.Species+" "+options+" "+offset+" "+idDistance(data[0],(uint)grid.SelectedItems[0].Tag);
    File.WriteAllText(path+".tmp",command,Encoding.ASCII);File.Move(path+".tmp",path);
    waitEstimate.Reset();starterActive=waitingReply=true;run.Text=monitoring?UI.T("停止监控","Stop monitor"):UI.T("停止并回退","Stop and restore");note.Text=WaitForGame;
   }catch(IOException ex){note.Text=ex.Message;}
  };
  f.FormClosing+=(o,e)=>{
   if(e.CloseReason!=CloseReason.UserClosing)return;
   e.Cancel=true;
   if((starterActive||seedSearch!=null)&&NativeRunning){note.Text=UI.T("请先停止当前任务。","Stop the current task first.");return;}
   f.Hide();DockVisible();
  };
  AddGuide(f,grid,species,run,offsetTitle,entries,()=>plannedShiny,
   ()=>!gen.Checked||searchTarget,
   ()=>!gen.Checked||grid.SelectedItems.Count==1&&origin<=65535&&(!loaded||GbaOrigin!=origin));
  gen.CheckedChanged+=(o,e)=>{searchTarget=false;if(!starterActive)guideStep(0);};
  var attachedTools=staticTools;
  // Gen III party species are internal IDs. Route data uses National Dex numbers.
  var internalNames=File.ReadAllLines(Resource(@"assets\ironmon\species.txt"));
  staticEncounterActions=(location,record)=>{
   var actions=new List<KeyValuePair<string,Func<bool>>>();
   if(record[2]!="Static"||record[4]!=record[5])return actions;
   Encounter match=null;
   foreach(var candidate in entries){
    if(candidate.Source!=2||candidate.Species<1||candidate.Species>internalNames.Length||
       !internalNames[candidate.Species-1].StartsWith(record[3]+" ",StringComparison.Ordinal)||
       !candidate.Name.EndsWith("Lv."+record[4],StringComparison.Ordinal))continue;
    if(match!=null)return actions;
    match=candidate;
   }
   if(match!=null)actions.Add(new KeyValuePair<string,Func<bool>>(UI.T("带入定点乱数","Use static encounter"),()=>{
    if(f.IsDisposed||starterWindow!=f||!HasTracker(attachedTools)||starterActive||busy||seedSearch!=null||cursor!=null)return false;
    category.SelectedItem=match.Category;
    species.SelectedItem=match;
    return species.SelectedItem==match;
   }));
   return actions;
  };
  var toolsButton=new Button{Text=UI.T("脚本与自动化","Automation"),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
  toolsButton.FlatAppearance.BorderColor=Color.LightGray;
  toolsButton.SetBounds(512,596,170,38);toolsButton.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;
  toolsButton.Click+=(o,e)=>{staticTools.Show();staticTools.WindowState=FormWindowState.Normal;DockVisible();staticTools.Activate();};
  f.Controls.Add(toolsButton);
  var settings=CalcSection(f,0);
  var filters=CalcSection(f,1);
  var rng=CalcSection(f,2);
  var captions=new Dictionary<Control,Label>();
  Action<Control,string> caption=(input,title)=>{
   var l=new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(65,76,88)};
   input.AccessibleName=title;captions.Add(input,l);f.Controls.Add(l);
  };
  caption(category,UI.T("分类","Category"));caption(species,UI.T("宝可梦","Pokémon"));
  caption(level,UI.T("等级","Level"));caption(trigger,UI.T("触发按键","Trigger"));
  caption(genderFilter,UI.T("性别","Gender"));caption(nature,UI.T("性格","Nature"));caption(ability,UI.T("特性","Ability"));
  caption(shiny,UI.T("异色","Shiny"));caption(power,UI.T("觉醒力量","Hidden Power"));
  caption(method,UI.T("生成方式","Method"));caption(initial,UI.T("初始帧","Initial frame"));
  caption(maximum,UI.T("最大帧数","Frame count"));
  seedLabel.TextAlign=ContentAlignment.MiddleLeft;captions.Add(seedBox,seedLabel);
  if(RubySapphire||Frlg)seedBox.DoubleClick+=(o,e)=>UseRsSeed(f,seedBox);
  var presetLabel=new Label{Text=IVPresetTitle,TextAlign=ContentAlignment.MiddleLeft};
  f.Controls.Add(presetLabel);
  var matrix=new Dictionary<Control,Rectangle>();
  foreach(Control c in ivPanel.Controls)matrix[c]=c.Bounds;
  Action reflow=()=>{
   if(f.WindowState==FormWindowState.Minimized)return;
   f.SuspendLayout();
   int available=Math.Max(530,f.ClientSize.Width-32);
   Func<int,int> sx=x=>x*available/666;
   int shift=0;
   Action<Control,int,int,int> place=(c,x,y,w)=>{
    c.SetBounds(16+sx(x),y-shift,sx(x+w)-sx(x),29);
    Label l;if(captions.TryGetValue(c,out l)){
     l.SetBounds(c.Left,c.Top-24,c.Width,23);
     l.Visible=!(c==trigger&&category.SelectedIndex==0)&&(!(c==initial||c==maximum||c==seedBox)||gen.Checked);
    }
   };
   trainerLabel.SetBounds(248,8,available-232,32);
   int right=16+available;
   int leftWidth=(available-22)/2;
   int rightStart=16+leftWidth+22;
   rng.SetBounds(16,48,leftWidth,22);settings.SetBounds(rightStart,48,right-rightStart,22);
   Action<Control,int,int,int,int> inline=(c,x,y,total,captionWidth)=>{
    captionWidth=Math.Max(captionWidth,UI.CaptionWidth(captions[c])+3);
    captions[c].SetBounds(x,y,captionWidth-3,28);
    c.SetBounds(x+captionWidth,y,total-captionWidth,28);
   };
   int labelWidth=Math.Max(UI.CaptionWidth(captions[method]),Math.Max(UI.CaptionWidth(captions[category]),UI.CaptionWidth(captions[species])))+3;
   inline(method,16,76,leftWidth,labelWidth);
   inline(category,rightStart,76,right-rightStart,labelWidth);
   inline(species,rightStart,110,right-rightStart,labelWidth);
   inline(level,rightStart,144,category.SelectedIndex==0?right-rightStart:labelWidth+52,labelWidth);
   int triggerLeft=rightStart+labelWidth+60;
   inline(trigger,triggerLeft,144,right-triggerLeft,UI.English?58:64);
   captions[trigger].Visible=category.SelectedIndex!=0;
   int readWidth=UI.CaptionWidth(fromGame);
   inline(seedBox,16,110,leftWidth-readWidth-5,Math.Min(labelWidth,leftWidth-readWidth-108));
   fromGame.SetBounds(16+leftWidth-readWidth,110,readWidth,28);
   int half=(leftWidth-8)/2;
   inline(initial,16,144,half,UI.English?46:49);
   inline(maximum,24+half,144,leftWidth-half-8,UI.English?49:62);
   captions[initial].Text=UI.T("初始帧","Start");
   captions[maximum].Text=UI.T("最大帧数","Count");
   captions[initial].Visible=captions[maximum].Visible=gen.Checked;
   if(!gen.Checked){
    inline(trigger,16,110,leftWidth,labelWidth);
    inline(level,right-99,110,99,45);
    inline(species,rightStart,110,right-rightStart-107,labelWidth);
   }
   bool stacked=gen.Checked&&(initial.Width<118||maximum.Width<105);
   if(stacked){
    captions[initial].SetBounds(16,141,half,22);
    captions[maximum].SetBounds(24+half,141,leftWidth-half-8,22);
    initial.SetBounds(16,164,half,28);maximum.SetBounds(24+half,164,leftWidth-half-8,28);
   }
   shift=gen.Checked?(stacked?-20:0):34;
   filters.SetBounds(16,180-shift,available,22);
   place(nature,0,230,127);place(genderFilter,137,230,97);place(ability,244,230,137);place(shiny,391,230,117);place(power,518,230,148);
   ivPanel.SetBounds(16,266-shift,available,98);
   foreach(var kv in matrix){
    var r=kv.Value;kv.Key.SetBounds(sx(r.X),r.Y,sx(r.Right)-sx(r.X),r.Height);
   }
   int presetWidth=Math.Max(sx(90),UI.CaptionWidth(presetLabel));
   presetLabel.SetBounds(16,371-shift,presetWidth,29);
   perfect.SetBounds(16+presetWidth,371-shift,sx(224)-presetWidth,29);
   place(resetIV,232,371,104);
   int rangeStart=resetIV.Right+8,rangeEnd=16+sx(542);
   int gap=UI.CaptionWidth(dash),powerWidth=UI.CaptionWidth(powerLabel);
   int numberWidth=(rangeEnd-rangeStart-gap-powerWidth)/2;
   powerLabel.SetBounds(rangeStart,371-shift,powerWidth,29);
   minPower.SetBounds(powerLabel.Right,371-shift,numberWidth,29);
   dash.SetBounds(minPower.Right,371-shift,gap,29);
   maxPower.SetBounds(dash.Right,371-shift,numberWidth,29);
   find.SetBounds(16+sx(554),368-shift,available-sx(554),35);
   grid.SetBounds(16,414-shift,available,Math.Max(66,note.Top-426+shift));
   f.ResumeLayout(false);
   // Keep complete hexadecimal seeds, PIDs and IV columns readable at narrow widths.
   int[] compact={77,78,57,43,55,39,42,42,42,42,42,80,83};
   double extra=Math.Max(0,Math.Min(1,(grid.Width-580)/86.0));
   for(int i=0;i<widths.Length;i++)grid.Columns[i].Width=compact[i]+(int)((widths[i]-compact[i])*extra);
  };

  category.SelectedIndexChanged+=(o,e)=>reflow();
  f.ClientSizeChanged+=(o,e)=>reflow();
  gen.CheckedChanged+=(o,e)=>{reflow();refreshSeed();};
  f.Disposed+=(o,e)=>{if(starterWindow==f){refreshSeed=null;setStaticOrigin=null;staticEncounterActions=null;}};
  reflow();refreshSeed();
  selectStarter=item=>{
   gen.Checked=true;category.SelectedIndex=0;species.SelectedIndex=3+item.Starter;
   trigger.SelectedIndex=method.SelectedIndex=0;
   var choice=(Encounter)species.SelectedItem;
   trainer=item.Trainer;known=true;
   origin=item.Tid;showSeed(origin);
   trainerLabel.Text=String.Format("TID {0:D5}    SID {1:D5}",item.Tid,item.Sid);
   cursor=null;
   int[] values=new int[6];ReadIVs(NextSeed(NextSeed(item.Seed)),false,values);
   int strength,hp=HiddenPower(values,out strength);
   ResultOrder.Reset(grid);grid.Items.Clear();
   grid.Columns[0].Text=UI.T("目标帧","Target");
   var row=new ListViewItem(new[]{item.Distance.ToString("N0"),item.Pid.ToString("X8"),natures[item.Pid%25],choice.Gender(item.Pid),
    labels[item.Kind],values[0].ToString(),values[1].ToString(),values[2].ToString(),values[3].ToString(),values[4].ToString(),values[5].ToString(),choice.Abilities[item.Pid&1],powerTypes[hp]+" "+strength}){Tag=item.Seed};
   grid.Items.Add(row);row.Selected=true;
   note.Text=UI.T("前往 101 号道路，打开背包。中途不要重启游戏。","Go to the bag on Route 101 without resetting.");
   refreshOffset(null,null);
   guideStep(1);
  };

 }
 void StarterProgress(int stage,long left){
  if(monitoring){
   if(stage==13||stage==14){
    starterStatus.Text=stage==13?UI.T("监控中，请在游戏里按键","Monitoring. Press the key in game."):UI.T("等待宝可梦生成","Waiting for encounter");
    return;
   }
   monitoring=starterActive=false;guideStep(1);
   if(stage==12){
    starterStatus.Text=UI.T("实测偏移值 ","Measured offset ")+left;
    if(offsetField.Text==""){offsetField.Text=left.ToString();try{Atomic(offsetPath,Encoding.ASCII.GetBytes(offsetField.Text));}catch(IOException ex){starterStatus.Text=ex.Message;}}
   }else starterStatus.Text=stage==-2?UI.T("监控已停止","Monitor stopped"):stage==-6?UI.T("日志写入失败","Log unavailable"):UI.T("未匹配，请检查定点和方法","No match. Check encounter and method.");
   return;
  }
  if(stage==8||stage==10){
   starterStatus.Text=stage==8?TimedWait(left):UI.T("核对 PID 与个体值","Checking PID and IVs");
   return;
  }
  if(autoMeasuring&&stage==11&&left>=0&&left<=1024){
   offsetField.Text=left.ToString();
   try{Atomic(offsetPath,Encoding.ASCII.GetBytes(offsetField.Text));}
   catch(IOException ex){starterActive=false;guideStep(2);starterStatus.Text=ex.Message;return;}
  }
  autoMeasuring=false;
  starterActive=false;guideStep(stage==11?2:1);
  starterStatus.Text=stage==11?UI.T("PID 与个体值已核对","PID and IVs verified"):stage==-5?UI.T("自动监控未匹配，已回退","No match. Restored."):stage==-3?UI.T("回退失败，请检查游戏","Restore failed"):stage==-4?UI.T("目标过期或游戏状态不符","Target passed or game state mismatch"):UI.T("已回退","Restored");
 }
}
