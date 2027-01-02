using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public partial class Pilot {
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int areaList(uint version,uint type,uint tile,[Out]uint[] result,int capacity);
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl,EntryPoint="encounters")]
 static extern int GenerateEncounters(uint[] parameters,int size,[Out]uint[] result,int capacity);

 FieldWindow field;
 bool FieldBusy{get{return catching||field!=null&&!field.IsDisposed&&field.Working||battle!=null&&!battle.IsDisposed&&battle.Working;}}
 void HideField(){
  if(!catching&&catchWindow!=null&&!catchWindow.IsDisposed)catchWindow.Close();
  if(battle!=null&&!battle.IsDisposed)battle.HideBoth();
  if(field==null||field.IsDisposed||field.Working)return;
  field.Hide();field.Steps.Hide();
 }
 internal void OpenField(bool eggs){
  if(PairBusy||busy||starterActive||FieldBusy)return;
  HidePairs();
  if(battle!=null&&!battle.IsDisposed)battle.HideBoth();
  foreach(var f in new Form[]{starterWindow,staticTools,calculator,automation})
   if(f!=null&&!f.IsDisposed)f.Hide();
  if(field!=null&&!field.IsDisposed&&(field.GamePath!=staticPath||field.Eggs!=eggs))field.Close();
  if(field==null||field.IsDisposed){
   field=new FieldWindow(this,eggs);
   Attach(field);Attach(field.Steps);
  }
  field.Reveal();
 }
 static uint AdvanceSeed(uint seed,uint steps){
  unchecked{
   uint m=0x41c64e6du,b=0x6073u;
   for(;steps>0;steps>>=1){
    if((steps&1)!=0)seed=seed*m+b;
    b*=m+1;m*=m;
   }
   return seed;
  }
 }
 internal static void FindWild(Form owner,string id){FieldWindow.FindWild(owner,id,null);}
 internal static int EggOffset(string code,bool pickup){
  if(!SupportedFieldRom(code))return 0;
  return pickup?(code.StartsWith("BPE")?3:2):17;
 }
 static bool SupportedFieldRom(string code){
  return code!=null&&code.Length==4&&"JEFDSI".Contains(code[3].ToString())&&
   Array.IndexOf(new[]{"BPE","BPR","BPG","AXV","AXP"},code.Substring(0,3))>=0;
 }
 internal static int WildOffset(string code,int revision,int terrain){
  if(!SupportedFieldRom(code))return 0;
  if(terrain==5)return RockSmashOffset(code,revision);
  if(terrain>=2&&terrain<=4)return terrain==4?4:3;
  if(terrain!=0&&terrain!=1)return 0;
  return code.StartsWith("BPE")?263+terrain:code.StartsWith("AX")?259:258;
 }
 internal static int RockSmashOffset(string code,int revision){
  return SupportedFieldRom(code)?181:0;
 }
 sealed partial class FieldWindow:DsTool {
  internal readonly Form Steps;
  internal readonly bool Eggs;
  internal readonly string GamePath;
  internal bool Working;
  bool GbaWild{get{return !DS&&!Cube&&!Eggs;}}
  readonly Button monitor=new Button();
  readonly PictureBox scent=new WaitingImage();
  Image grassGuide,fishGuide,rockGuide,heldGuide,pickupGuide;
  bool syncedWild,wildSearchTarget;
  readonly CheckBox wildPainting=PaintingChoice();
  bool PaintWild{get{return GbaWild&&emerald&&wildPainting.Checked&&pilot.PaintingAvailable(0);}}
  bool WildSeedChoice{get{return rtc!=null&&(!emerald||PaintWild);}}
  bool NeedWildSeed{get{return GbaWild&&rtc!=null&&(!emerald||wildSearchTarget&&PaintWild)&&(!Connected||Selected>=0&&query!=null&&query[4]<=65535&&query[4]!=pilot.GbaOrigin);}}
  uint CurrentAdvance(){
   return pilot.GbaAdvances;
  }
  readonly Pilot pilot;
  readonly bool emerald;
  readonly uint version;
  readonly string code;
  readonly string[] names,abilities;
  readonly int[] internalId=new int[387];
  readonly Dictionary<uint,string> places=new Dictionary<uint,string>();
  readonly List<uint> dex=new List<uint>();
  readonly ComboBox terrain=Combo(),place=Combo(),species=Combo(),method=Combo(),shiny=Combo(),perfect=Combo(),cubeGender=Combo(),abilitySlot=Combo();
  readonly ComboBox compatibility=Combo(),stone=Combo(),direction=Combo();
  readonly CheckBox retryShiny=new CheckBox{Text=UI.T("其他异色也重试","Retry other shinies")};
  readonly CheckBox feebas=new CheckBox{Text=UI.T("丑丑鱼钓点","Feebas tile")};
  readonly MultiFilter nature=new MultiFilter(UI.T("性格","Nature"),natures),power=new MultiFilter(UI.T("觉醒力量","Hidden Power"),powerTypes);
  readonly NumericUpDown first=Number(1000000000,0),count=Number(100000,100000,1);
  readonly NumericUpDown pickup=Number(1000000000,0),pickupCount=Number(100000,100,1);
  readonly NumericUpDown calibration=Number(255,0),redraw=Number(255,0),offset=Number(10000,0);
  readonly CheckBox showStats=new CheckBox();
  readonly NumericUpDown[,] bounds,parents=new NumericUpDown[2,6];
  readonly TextBox seed=Hex(),pickupSeed=Hex();
  readonly Button generate=new Button(),read=new Button(),run=new Button(),game=new Button(),held=new Button(),take=new Button();
  readonly Label summary=new Label(),target=new Label(),live=new Label(),status=new Label(),guide=new StepHint();
  readonly StepRail rail;
  internal readonly RsStep rtc;
  readonly Control buttonLabel,offsetLabel;
  readonly DataGridView table=new DataGridView();
  readonly uint[] areas=new uint[512*14];
  uint[] data,query;
  int[] order;
  bool collecting,reloading,calibrated;
  uint? identity;
  string trainerNotice;
  static string TrainerNotice(uint? planned,uint current,bool ready){
   if(!ready||planned==current)return null;
   if(!planned.HasValue)return UI.T("生成时未读取 TID/SID，请重新生成","No TID/SID at generation. Generate again.");
   return String.Format(UI.T("目标 TID/SID {0:D5}/{1:D5}\n当前 {2:D5}/{3:D5}，请重新生成","Target TID/SID {0:D5}/{1:D5}\nLive {2:D5}/{3:D5}. Generate again."),
    planned.Value&65535,planned.Value>>16,current&65535,current>>16);
  }
  int wildShinyPlan;
  Button wildFill;
  bool NeedsWildIds(){
   int j=Selected;
   if(!GbaWild||wildShinyPlan==0||j<0)return false;
   var pair=pilot.StaticTrainer;
   if(!pair.HasValue||!MatchesShiny(wildShinyPlan,ShinyType(data[j+1],pair.Value)))return true;
   if(identity!=pair){identity=pair;query[7]=pair.Value;table.Invalidate();}
   return false;
  }
  bool PlanWildIds(){
   if(!NeedsWildIds())return false;
   pilot.PlanGbaIds(data[Selected+1],wildShinyPlan,true);return true;
  }
  string setting;
  readonly Button lead=new Button{FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleLeft,
   Cursor=Cursors.Hand,BackColor=Color.White,Padding=new Padding(2,0,17,0)};
  int leadValue;
  internal static int LeadKey(int ability,int nature,int gender){
   if(ability==28)return nature>=0&&nature<25?1000+nature:-1;
   if(ability==56)return gender==0?2000:gender==254?2001:-1;
   return ability;
  }
  void SetupLead(){
   lead.FlatAppearance.BorderColor=SystemColors.ControlDark;
   lead.Text=UI.T("无","None");
   lead.Paint+=(o,e)=>{
    int x=lead.Width-14,y=lead.Height/2;
    using(var pen=new Pen(lead.Enabled?UI.Primary:SystemColors.GrayText))
     e.Graphics.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
   };
   var menu=new ContextMenuStrip{Font=Font};
   lead.Disposed+=(o,e)=>menu.Dispose();
   lead.Click+=(o,e)=>menu.Show(lead,new Point(0,lead.Height));
   lead.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down){e.SuppressKeyPress=true;lead.PerformClick();}};
   ToolStripMenuItem selected=null;
   var options=new Dictionary<int,ToolStripMenuItem>();
   Action<ToolStripItemCollection,string,int,string,int> add=(list,name,value,display,key)=>{
    var option=new ToolStripMenuItem(name);
    options[key]=option;
    option.Tag=display??name;
    if(selected==null){selected=option;option.Checked=true;}
    option.Click+=(o,e)=>{
     if(selected==option)return;
     selected.Checked=false;selected=option;option.Checked=true;
     lead.Text=display??name;leadValue=value;InvalidateRows(null,null);
    };
    list.Add(option);
   };
   Func<string,ToolStripMenuItem> group=name=>{
    var sub=new ToolStripMenuItem(name);
    menu.Items.Add(sub);return sub;
   };
   add(menu.Items,lead.Text,0,null,0);
   bool wild=!DS||!DsStatic;
   if(wild&&DS)add(menu.Items,UI.T("复眼","Compound Eyes"),32,null,14);
   var charm=group(UI.T("迷人身躯","Cute Charm"));
   add(charm.DropDownItems,UI.T("雄性队首","Male lead"),4,charm.Text+" ♂",2000);
   add(charm.DropDownItems,UI.T("雌性队首","Female lead"),3,charm.Text+" ♀",2001);
   if(wild&&DS&&version>=3){
    var rates=group(UI.T("遭遇率修正","Encounter Modifier")).DropDownItems;
    if(!Five){
     add(rates,UI.T("沙穴","Arena Trap"),33,null,71);
     add(rates,UI.T("发光","Illuminate"),33,null,35);
     add(rates,UI.T("无防守","No Guard"),33,null,99);
    }
    add(rates,UI.T("黏着","Sticky Hold"),6,null,60);
    add(rates,UI.T("吸盘","Suction Cups"),6,null,21);
   }
   if(wild){
    var levels=group(UI.T("遭遇等级机率修正","Level Modifier"));
    add(levels.DropDownItems,UI.T("活力","Hustle"),5,null,55);
    add(levels.DropDownItems,UI.T("压迫感","Pressure"),5,null,46);
    add(levels.DropDownItems,UI.T("干劲","Vital Spirit"),5,null,72);
    var slots=group(UI.T("遭遇种类修正","Slot Modifier"));
    add(slots.DropDownItems,UI.T("磁力","Magnet Pull"),2,null,42);
    add(slots.DropDownItems,UI.T("静电","Static"),1,null,9);
    if(DS&&!Five&&version>=3)terrain.SelectedIndexChanged+=(o,e)=>{
     bool contest=terrain.SelectedIndex==6;
     levels.Available=slots.Available=!contest;
     if(contest&&(leadValue==5||leadValue==1||leadValue==2))menu.Items[0].PerformClick();
    };
   }
   var sync=group(UI.T("同步","Synchronize"));
   for(int i=0;i<natures.Length;i++)add(sync.DropDownItems,natures[i],7+i,UI.T("同步 ","Sync ")+natures[i],1000+i);
   var live=new ToolStripMenuItem();
   menu.Items.Add(live);
   ToolStripMenuItem detected=null;
   menu.Opening+=(o,e)=>{
    detected=null;live.Enabled=false;
    live.Text=UI.T("未读到队首","Lead unavailable");
    if(!Connected||Working)return;
    var panel=DS?cubeParty:pilot.team;
    int ability,nature,gender;
    if(panel==null||panel.IsDisposed||!panel.ReadLead(out ability,out nature,out gender))return;
    int key=LeadKey(ability,nature,gender);
    if(key<0)return;
    if(!options.TryGetValue(key,out detected)||detected.OwnerItem!=null&&!detected.OwnerItem.Available)detected=options[0];
    live.Enabled=true;
    live.Text=UI.T("套用队首  ","Use lead  ")+detected.Tag;
   };
   live.Click+=(o,e)=>{if(detected!=null&&!Working&&Connected)detected.PerformClick();};
  }
  static ComboBox Combo(){return new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,DropDownHeight=300};}
  static NumericUpDown Number(int max,int value,int min=0){return new NumericUpDown{Minimum=min,Maximum=max,Value=value};}
  static TextBox Hex(){return new TextBox{MaxLength=8,Text="00000000",CharacterCasing=CharacterCasing.Upper};}
  static void Put(Control parent,Control c,int x,int y,int w,int h){
   c.SetBounds(x,y,w,h);parent.Controls.Add(c);
  }
  static void Caption(Control panel,string text,int x,int y,int width){
   Put(panel,new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft},x,y,width,24);
  }
  readonly List<uint> levels=new List<uint>();
  void StaticSpecies(int x,int width){
   var level=new TextBox{ReadOnly=true,TabStop=false,TextAlign=HorizontalAlignment.Center,BackColor=Color.WhiteSmoke};
   Input(species,UI.T("宝可梦","Pokémon"),x,8,width-83);
   Input(level,UI.T("等级","Level"),x+width-73,8,73);
   species.SelectedIndexChanged+=(o,e)=>{
    int index=species.SelectedIndex;
    level.Text=index>=0&&index<levels.Count?levels[index].ToString():"";
   };
  }
  void Input(Control c,string title,int x,int y,int width){
   c.AccessibleName=title;
   var label=new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft};
   Put(this,label,x,y,width,24);
   if(c==first)firstCaption=label;
   if(c==count)countCaption=label;
   Put(this,c,x,y+25,width,29);
  }
  static void ButtonAt(Control panel,Button b,string name,int x,int y,int width,Action action){
   b.Text=name;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.Silver;b.Cursor=Cursors.Hand;
   Put(panel,b,x,y,width,35);b.Click+=(o,e)=>action();
  }
  static string[] LoadText(string file){
   return File.ReadAllLines(Resource(@"assets\gen3\"+file+UI.T("_zh.txt","_en.txt")));
  }
  internal FieldWindow(Pilot p,bool egg,CubeSession console=null,DsSession session=null){
   ds=session;cube=console;pilot=p;Eggs=egg;GamePath=DS?ds.Path:Cube?cube.Path:p.staticPath;code=DS?ds.Code:Cube?cube.Code:p.romCode;
   string id=code.Substring(0,3);
   version=DS?ds.Version:(uint)Array.IndexOf(new[]{"AXV","AXP","BPE","BPR","BPG","GC6","GXX"},id);emerald=!DS&&version==2;
   int internalSlot=0;
   foreach(var line in File.ReadAllLines(Resource(@"assets\ironmon\species.txt"))){
    internalSlot++;int national=int.Parse(line.Split()[0]);
    if(national>0&&national<internalId.Length)internalId[national]=internalSlot;
   }
   names=LoadText("species");abilities=LoadText("abilities");
   Text=Library.GameName(id)+(Spot?" Poké Spot":Cube||DsStatic?UI.T("定点乱数"," Static Encounters"):egg?UI.T("孵化乱数"," Egg RNG"):UI.T("野生乱数"," Wild RNG"));
   Icon=p.Icon;Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
   ClientSize=new Size(698,650);MinimumSize=Size;
   if(DS)DsInputs();else if(Spot)SpotInputs();else if(Cube)CubeInputs();else{
   Input(species,egg?UI.T("子代","Offspring"):UI.T("宝可梦","Pokémon"),egg?16:396,8,egg?188:161);
   Input(method,UI.T("生成方式","Method"),567,8,115);
   if(!egg){
    foreach(var line in LoadText(emerald?"e":version<2?"rs":"frlg")){
     var v=line.Split(new[]{','},2);uint index;
     if(v.Length==2&&uint.TryParse(v[0],out index))places[index]=v[1];
    }
    Input(terrain,UI.T("遭遇类型","Encounter"),16,8,128);
    Input(place,UI.T("地点","Location"),154,8,232);
    terrain.Items.AddRange(UI.T("草丛|冲浪|破旧钓竿|好钓竿|厉害钓竿|碎岩","Grass|Surf|Old Rod|Good Rod|Super Rod|Rock Smash").Split('|'));
    method.Items.AddRange(new[]{"H1","H2","H4","H1 + H2","H1 + H4","H2 + H4","H1 + H2 + H4"});
    SetupLead();lead.Enabled=emerald;
    Input(lead,UI.T("队首","Lead"),16,72,188);
    Put(this,feebas,219,96,136,27);
    Put(this,retryShiny,359,96,165,27);
    terrain.SelectedIndexChanged+=(o,e)=>Areas();
    feebas.CheckedChanged+=(o,e)=>{if(!changingArea)UpdateFishing();};
    place.SelectedIndexChanged+=(o,e)=>{if(!changingArea)UpdateFishing();};
    terrain.SelectedIndex=0;
   }else{
    for(int i=1;i<=386;i++){dex.Add((uint)i);species.Items.Add(names[i-1]);}
    species.SelectedIndex=0;
    method.Items.AddRange(UI.T("普通|分裂|交替","Normal|Split|Alternate").Split('|'));
    if(!emerald)method.Items.Add(UI.T("Mixed","Mixed"));
    compatibility.Items.AddRange(new[]{"20%","50%","70%"});compatibility.SelectedIndex=1;
    Input(compatibility,UI.T("好感度","Compatibility"),214,8,132);
    statusTip.SetToolTip(compatibility,UI.T("每次生蛋判定的成功率，取决于父母的种类和原训练家。","Chance per egg check, based on species and original trainers."));
    stone.Items.Add(UI.T("不携带","None"));stone.Items.AddRange(natures);stone.SelectedIndex=0;
    Input(stone,UI.T("不变之石性格","Everstone nature"),356,8,201);stone.Enabled=emerald;
    if(emerald){
     Input(calibration,UI.T("校准值","Calibration"),459,72,98);
     Caption(this,UI.T("查看图鉴","Redraws"),566,72,116);
     Put(this,redraw,566,97,55,29);Put(this,redrawMax,627,97,55,29);
     redraw.ValueChanged+=(o,e)=>redrawMax.Minimum=redraw.Value;
    }
    if(GbaEgg)first.Maximum=pickup.Maximum=uint.MaxValue;
    first.Value=pickup.Value=1000;
    count.Minimum=pickupCount.Minimum=0;
    count.Maximum=first.Maximum;pickupCount.Maximum=pickup.Maximum;
    count.Value=pickupCount.Value=10000;
    if(emerald)redrawMax.Value=10;
   }
   method.SelectedIndex=GbaWild&&emerald?1:0;
   }
   Input(nature,UI.T("性格","Nature"),16,135,107);
   Input(cubeGender,UI.T("性别","Gender"),130,135,88);
   cubeGender.Items.AddRange(new[]{UI.T("任意","Any"),"♂","♀",UI.T("无性别","Genderless")});
   UI.FitList(cubeGender);cubeGender.SelectedIndex=0;
   Input(abilitySlot,UI.T("特性","Ability"),225,135,88);
   abilitySlot.Items.AddRange(new[]{UI.T("任意","Any"),"1","2"});
   if(Five)abilitySlot.Items.Add(UI.T("隐藏特性","Hidden Ability"));
   UI.FitList(abilitySlot);abilitySlot.SelectedIndex=0;
   Input(power,UI.T("觉醒力量","Hidden Power"),320,135,119);
   Input(shiny,UI.T("异色","Shiny"),446,135,108);
   UI.FitList(shiny);
   shiny.Items.AddRange(UI.T("任意|星星|方块|星星/方块|非异色","Any|Star|Square|Shiny|Non-shiny").Split('|'));shiny.SelectedIndex=0;
   Input(perfect,IVPresetTitle,561,135,121);UI.FitList(perfect);
   bounds=IVFields(this,16,201,InvalidateRows,showStats);
   showStats.CheckedChanged+=(o,e)=>{
    for(int i=4;i<10&&i<table.Columns.Count;i++)table.Columns[i].HeaderCell.SortGlyphDirection=SortOrder.None;
    table.Invalidate();
   };
   SetupIVPresets(perfect,bounds);
   int y=306;
   if(egg){
    for(int j=0;j<2;j++,y+=32){
     Caption(this,j==0?UI.T("父母A","Parent A"):UI.T("父母B","Parent B"),16,y,87);
     for(int i=0;i<6;i++)Put(this,parents[j,i]=Number(31,31),107+97*i,y,90,28);
    }
   }
   if(GbaEgg){
    Input(seed,UI.T("Seed (生成)","Held seed"),16,72,130);
    Input(first,UI.T("蛋生成帧（最小）","Held frame (min)"),155,72,143);
    Input(count,UI.T("蛋生成帧（最大）","Held frame (max)"),307,72,143);
    Input(pickupSeed,UI.T("Seed (领取)","Pickup seed"),16,y,130);
    Input(pickup,UI.T("蛋领取帧（最小）","Pickup frame (min)"),155,y,143);
    Input(pickupCount,UI.T("蛋领取帧（最大）","Pickup frame (max)"),307,y,143);
    seed.Enabled=pickupSeed.Enabled=!emerald;
   }else{
   Input(seed,Spot?UI.T("投食 Seed","Food seed"):DS&&(Five||egg)?UI.T("初始 Seed","Initial seed"):egg?UI.T("Seed (生成)","Held seed"):GbaWild?UI.T("初始 Seed","Initial seed"):"Seed",16,y,Five?202:138);seed.Enabled=!(egg&&emerald);
   if(DsStatic&&Five){
    Input(first,UI.T("PID 初始帧","PID start"),16,72,155);
    Input(count,UI.T("PID 帧数","PID count"),183,72,155);
   }else{
   Input(first,Spot?UI.T("投食初始帧","Food start"):Five?UI.T("初始帧","Start"):egg?UI.T("蛋生成帧","Held frame"):UI.T("初始帧","Start"),Five?226:164,y,Five?85:145);
   Input(count,Spot?UI.T("投食数量","Food count"):egg?UI.T("最大帧数","Held count"):UI.T("最大帧数","Count"),319,y,130);
   }
   }
   ButtonAt(this,read,Spot?UI.T("读取投食","Read food"):UI.T("读取游戏","Read game"),459,y+19,106,ReadSeed);
   ButtonAt(this,generate,UI.T("生成","Generate"),575,y+19,107,Generate);p.Primary(generate);
   if(!egg&&!DS&&!Spot){Put(this,summary,GbaWild?524:364,89,GbaWild?158:318,35);summary.TextAlign=ContentAlignment.MiddleRight;}
   else{Put(this,summary,16,y+60,666,24);y+=27;}
   Grid(y+68);
   Steps=new Form{Text=UI.T("脚本与自动化","Automation"),Icon=Icon,Font=Font,BackColor=Color.White,ClientSize=new Size(305,650)};
   Steps.MinimumSize=Steps.Size;
   rail=(GbaWild||GbaEgg&&!emerald)?new StepRail(Steps,code,UI.T("目标","Target"),emerald?UI.T("绘画乱数","Painting RNG"):version<2?"RTC":"Seed",UI.T("等待","Wait"),UI.T("核对","Verify")):new StepRail(Steps,code,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   rail.SetStepBounds(13,279);
   rail.Describe(()=>target.Text,()=>Cube&&!CubeSearch&&SnagListGuide?SnagListSteps():guide.Text,()=>rail.Index==(rail.HasSeedStep?3:2)?status.Text:UI.T("核对实际宝可梦的 PID 和个体值。","Compare the actual PID and IVs with the target."));
   if(GbaWild||GbaEgg&&!emerald)rtc=new RsStep(p,Steps,rail);
   if(GbaWild&&emerald){Steps.Controls.Add(wildPainting);Steps.Shown+=(o,e)=>RefreshGame();rail.ShowSeedStep(false);first.Maximum=uint.MaxValue;}
   if(GbaEgg&&rtc!=null){
    seed.DoubleClick+=(o,e)=>{if(!Working)pilot.UseRsSeed(this,seed);};
    pickupSeed.DoubleClick+=(o,e)=>{if(Working)return;if(RsPickupTarget)OpenPickupRtc();else pilot.UseRsSeed(this,pickupSeed);};
   }
   Put(Steps,target,16,70,273,89);target.Font=new Font(Font,FontStyle.Bold);
   if(egg&&!DS){
    string folder=Resource(@"assets\guides\"+code);
    string heldPath=Path.Combine(folder,"egg-held.png"),pickupPath=Path.Combine(folder,"egg-pickup.png");
    if(GuideImages.Exists(heldPath))using(var image=GuideImages.Load(heldPath))heldGuide=new Bitmap(image);
    if(GuideImages.Exists(pickupPath))using(var image=GuideImages.Load(pickupPath))pickupGuide=new Bitmap(image);
    if(heldGuide!=null||pickupGuide!=null){
     Put(Steps,scent,173,60,116,78);
     scent.Disposed+=(o,e)=>{if(heldGuide!=null)heldGuide.Dispose();if(pickupGuide!=null)pickupGuide.Dispose();};
    }
    ButtonAt(Steps,held,UI.T("生成","Held"),16,166,132,()=>SetMode(false));
    ButtonAt(Steps,take,UI.T("领取","Pickup"),157,166,132,()=>SetMode(true));
   }
   if(GbaWild){
    first.Maximum=count.Maximum=uint.MaxValue;
    string file=Resource(@"assets\guides\"+code+@"\sweet-scent.png");
    {
     if(GuideImages.Exists(file))using(var image=GuideImages.Load(file))grassGuide=new Bitmap(image);
     string fishing=Path.Combine(Path.GetDirectoryName(file),"fishing.png");
     if(GuideImages.Exists(fishing))using(var image=GuideImages.Load(fishing))fishGuide=new Bitmap(image);
     string rock=Path.Combine(Path.GetDirectoryName(file),"rock-smash.png");
     if(GuideImages.Exists(rock))using(var image=GuideImages.Load(rock))rockGuide=new Bitmap(image);
     scent.Disposed+=(o,e)=>{if(grassGuide!=null)grassGuide.Dispose();if(fishGuide!=null)fishGuide.Dispose();if(rockGuide!=null)rockGuide.Dispose();};
     Put(Steps,scent,16,120,273,88);
    }
    ButtonAt(Steps,monitor,UI.T("监控偏移值","Measure offset"),16,0,273,()=>SubmitWildProbe());
   }
   Put(Steps,guide,16,211,273,71);
   buttonLabel=new Label{Text=UI.T("触发按键","Trigger")};Put(Steps,buttonLabel,16,287,122,25);Put(Steps,direction,142,286,147,28);
   direction.Items.AddRange(new[]{"A","↑","↓","←","→"});
   direction.SelectedIndexChanged+=(o,e)=>LoadOffset();
   offsetLabel=new Label{Text=DsStatic?UI.T("初始帧","Initial Advances"):UI.T("偏移值","Offset")};Put(Steps,offsetLabel,16,328,122,25);Put(Steps,offset,142,327,147,29);
   offset.ValueChanged+=SaveOffset;
   Put(Steps,live,16,378,273,82);Put(Steps,status,16,463,273,74);
   status.TextChanged+=(o,e)=>statusTip.SetToolTip(status,status.Text);
   Disposed+=(o,e)=>statusTip.Dispose();
   ButtonAt(Steps,game,UI.T("启动游戏","Start game"),16,548,273,()=>{
    if(PickupRtc)return;
    if(RsPickupTarget&&Connected&&NurseryPid!=null&&!File.Exists(pilot.eggCheckpoint)){OpenPickupRtc();return;}
    if(GbaEgg&&collecting&&Connected&&File.Exists(pilot.eggCheckpoint)){RestorePickup();return;}
    if(rtc!=null&&!reverse&&(!emerald||NeedWildSeed)){syncedWild=GbaWild;pilot.UseRsSeed(this,GbaEgg&&collecting?pickupSeed:seed);}
    else if(!Cube&&!DS)pilot.Home.LaunchStaticGame(GamePath);
   });
   ButtonAt(Steps,run,"",16,595,273,Submit);p.Primary(run);
   held.EnabledChanged+=PaintMode;take.EnabledChanged+=PaintMode;
   SetMode(false);
   if(GbaEgg)SetupEggFilters();
   if(DS)SetupDs();else if(Cube)SetupCube();
   if(DsStatic){
    chatot=new Button();
    ButtonAt(Steps,chatot,UI.T("鹦鹉自动过帧","Auto Chatot"),16,548,90,StartChatot);
    chatot.Visible=false;
   }
   rail.PinActions(run,game,chatot,roamSearch);
   Steps.ClientSizeChanged+=(o,e)=>{if(!Steps.IsDisposed&&Steps.WindowState!=FormWindowState.Minimized)LayoutSteps();};
   Steps.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(!Working&&pilot.seedSearch==null)HideBoth();}};
   FormClosing+=(o,e)=>{if((Working||pilot.seedSearch!=null)&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
   Disposed+=(o,e)=>Steps.Dispose();
   if(DsStatic){
    SetupWildModes();
    seed.TextChanged+=(o,e)=>{if(!reverse)dsClock=null;};
   }
   if(!Cube&&!Eggs&&!DsStatic){
    if(!Five)SetupWildModes();
    if(GbaWild){
     ButtonAt(this,leadHistory,UI.T("队首校准","Lead history"),532,5,150,ShowLeadHistory);
     leadHistory.Visible=!reverse;
    }
    if(GbaWild&&version<3)ButtonAt(this,new Button(),UI.T("丑丑鱼地图","Feebas map"),354,5,156,OpenRiver);
    if(Five)summary.Width=505;
    ButtonAt(this,lookup,UI.T("遇敌查找","Find Pokémon"),Five?528:231,Five?summary.Top:5,Five?153:112,Lookup);
   }
   table.SelectionChanged+=(o,e)=>SelectTarget();
   ResultExport.Attach(table);
   SetupPfTools();
   foreach(Control c in Controls){
    if(c is ComboBox)((ComboBox)c).SelectedIndexChanged+=InvalidateRows;
    if(c is NumericUpDown)((NumericUpDown)c).ValueChanged+=InvalidateRows;
    if(c is TextBox)c.TextChanged+=InvalidateRows;
   }
   feebas.CheckedChanged+=InvalidateRows;power.Changed+=InvalidateRows;nature.Changed+=InvalidateRows;
   terrain.SelectedIndexChanged+=(o,e)=>LoadOffset();
   if(GbaWild){
    terrain.SelectedIndexChanged+=(o,e)=>LayoutSteps();
    direction.SelectedIndexChanged+=(o,e)=>LayoutSteps();
   }
   ArrangeCalculator();
   if(Five){
    int room=Screen.FromControl(this).WorkingArea.Height-Height-30;
    Height+=Math.Min(148,Math.Max(0,room));
   }
   SelectTarget();RefreshGame();
  }
  // Rows from the individual game builders are relative to their block.
  // Keep alternate controls (seed vs dates, PID plan vs live input) in the same row.
  void ArrangeCalculator(){
   int top=terrain.Parent==this?terrain.Top-25:species.Top-25;
   if(Spot)top=place.Top-25;
   int filterTop=nature.Top-25;
   int rngTop=(GbaEgg?pickup.Top:seed.Top)-25;
   int oldBottom=table.Bottom;
   const int sectionHeight=25;
   bool frameRow=DsStatic||Spot||(Eggs&&!Five);
   int moveUp=frameRow?64:0;
   int discard=DsStatic&&!Five?64:0;
   SuspendLayout();
   foreach(Control c in Controls){
    if(c.Top<top||c==table)continue;
    if(c.Top>=rngTop)c.Top+=3*sectionHeight-discard;
    else if(c.Top>=filterTop)c.Top+=2*sectionHeight-moveUp;
    else if(frameRow&&c.Top>=top+64&&c.Top<top+124)
     c.Top=rngTop-moveUp+3*sectionHeight+(c.Top-top-64);
    else c.Top+=sectionHeight-(frameRow&&c.Top>=top+124?moveUp:0);
   }
   int rngShift=Five?(Eggs?16:4):0;
   if(Five){
    int filterY=filterTop+sectionHeight-moveUp;
    int rngY=rngTop+2*sectionHeight-moveUp;
    foreach(Control c in Controls){
     if(c==table)continue;
     if(c.Top>=rngY)c.Top-=rngShift;
     else if(c.Top>=filterY)c.Top-=7;
    }
    table.Top-=rngShift;
   }
   table.Top+=3*sectionHeight-discard;
   table.Height=oldBottom-table.Top;
   bool flags=Five&&version>=7&&!Eggs;
   CalcSection(this,0).SetBounds(16,top,flags?376:666,22);
   if(flags){
    Put(this,memory,404,top,138,25);
    Put(this,charm,546,top,136,25);
   }
   CalcSection(this,1).SetBounds(16,filterTop+sectionHeight-moveUp-(Five?7:0),666,22);
   int sectionY=rngTop+2*sectionHeight-moveUp-rngShift;
   bool cubeModes=Cube&&!Spot;
   CalcSection(this,2).SetBounds(16,sectionY,cubeModes?254:666,22);
   if(cubeModes)summary.SetBounds(278,sectionY-1,404,24);
   ResumeLayout(false);
  }
  internal void LayoutSteps(){
   if(rtc!=null&&rtc.Visible){rtc.ArrangeHeader();return;}
   bool compact=Cube||DS?cubeParty.Visible:pilot.HasTracker(Steps);
   rail.Top=compact?4:14;
   target.SetBounds(16,compact?44:70,273,compact?70:89);
   if(DS||Cube){
    // Reserve the docked tracker first. Keep telemetry and actions in the same order when collapsed.
    int bottom=StepRail.ScriptBottom(Steps)-10;
    int y=rail.Bottom+4;
    if(DS){dsFollow.SetBounds(16,y,273,23);y+=26;}
    target.SetBounds(16,y,273,DS?45:63);y=target.Bottom+3;
    if(DS&&continue4!=null&&!continue4.Matched){
     int width=Steps.ClientSize.Width-32;
     target.SetBounds(16,y-48,width,44);
     guide.SetBounds(16,target.Bottom+4,width,48);
     rail.ParametersAt(guide.Bottom+6);
     live.SetBounds(16,guide.Bottom+14,width,62);
     parity4.SetBounds(16,live.Bottom+4,width,26);
     status.SetBounds(16,parity4.Bottom+5,width,Math.Max(40,bottom-46-parity4.Bottom-5));
     return;
    }
    if(Cube){
     scent.Image=Swablu?birdImage:Makuhita?prizeImage:BattleGuideImage;
     scent.Visible=!CubeSearch&&scent.Image!=null;
    }
    bool rewardGuide=Cube&&!CubeSearch&&scent.Image!=null;
    bool gear=DS&&gearPictures!=null&&gearPictures.Visible;
    if(gear){
     gearPictures.SetBounds(16,y,273,102);
     guide.SetBounds(16,y,273,102);
    }else if(rewardGuide){
     scent.SetBounds(16,SnagListGuide?y+10:y,128,96);
     guide.SetBounds(151,y,138,SnagListGuide?116:96);
    }else if(DS&&starterPicture.Visible){
     if(starterPicture.Image!=null&&starterPicture.Image.Width>=starterPicture.Image.Height){
      starterPicture.SetBounds(16,y,136,102);
      guide.SetBounds(160,y,129,102);
     }else{
     starterPicture.SetBounds(16,y,78,117);
     guide.SetBounds(104,y,185,117);
     }
    }else guide.SetBounds(16,y,273,Roam5?64:48);
    int start=guide.Bottom+(compact?14:36);
    if(Roam5&&roamTries!=null){
     rail.ParametersAt(start-7);
     int width=Steps.ClientSize.Width-32;
     int labelWidth=UI.English?103:94;
     roamAuto.SetBounds(16,start,width-labelWidth-58,26);
     roamLimit.SetBounds(16+width-labelWidth-54,start,labelWidth,26);
     roamTries.SetBounds(16+width-50,start,50,26);
     live.SetBounds(16,start+30,width,62);
     status.SetBounds(16,live.Bottom+2,width,Math.Max(23,bottom-41-live.Bottom));
     return;
    }
    if((gear||rewardGuide||DS&&starterPicture.Visible)&&compact){
     direction.Top=buttonLabel.Top=offset.Top=offsetLabel.Top=start;
     buttonLabel.SetBounds(16,start+2,42,26);direction.SetBounds(58,start,58,27);
     if(Cube)nextBird.SetBounds(126,start,164,28);
     offsetLabel.SetBounds(132,start+2,68,26);offset.SetBounds(201,start,88,27);
     if(DsStatic&&UI.English){
      offsetLabel.SetBounds(120,start+2,108,26);offset.SetBounds(229,start,60,27);
     }
     buttonLabel.Text=UI.T("按键","Key");rail.ParametersAt(start-7);
     live.SetBounds(16,start+31,273,60);status.SetBounds(16,start+91,273,Math.Max(24,bottom-38-start-92));
     return;
    }
    buttonLabel.Text=UI.T("触发按键","Trigger");buttonLabel.Width=122;
    direction.Left=offset.Left=142;direction.Width=offset.Width=147;
    offsetLabel.Left=16;offsetLabel.Width=122;
    rail.ParametersAt(start-8);
    direction.Top=start;buttonLabel.Top=start+2;
    if(Cube)nextBird.SetBounds(16,start+34,273,28);
    offset.Top=start+34;offsetLabel.Top=start+36;
    int action=bottom-38;
    live.SetBounds(16,start+71,273,65);
    status.SetBounds(16,live.Bottom+2,273,Math.Max(36,action-live.Bottom-4));
    return;
   }
   if(GbaEgg){LayoutEggSteps(compact);return;}
   held.Top=take.Top=compact?114:166;
   guide.SetBounds(16,compact?(Eggs&&!DS?151:114):211,273,compact?51:71);
   direction.Top=compact?205:286;buttonLabel.Top=direction.Top+1;
   offset.Top=compact?238:327;offsetLabel.Top=offset.Top+1;
   live.SetBounds(16,compact?269:378,273,compact?68:82);
   status.SetBounds(16,compact?335:463,273,compact?33:74);
   if(!compact)status.Height=Math.Max(54,Steps.ClientSize.Height-52-status.Top);
   if(GbaWild){
    bool fishing=terrain.SelectedIndex>=2&&terrain.SelectedIndex<=4;
    scent.Image=fishing?fishGuide:terrain.SelectedIndex<2?grassGuide:terrain.SelectedIndex==5?rockGuide:null;
    bool show=!reverse&&scent.Image!=null&&direction.SelectedIndex==0&&terrain.SelectedIndex>=0;
    scent.Visible=show;
    if(!reverse)guide.Text=terrain.SelectedIndex==5?UI.T("选「是」后，停在使用碎岩的提示，勿再按 A。","Choose Yes. Stop at the used Rock Smash message. Do not press A again."):show&&fishing?UI.T("停在钓到宝可梦的提示\n然后点击自动确认","Stop at the message shown.\nClick Auto confirm."):show?UI.T("对照图示选中甜甜香气\n然后点击自动确认","Highlight Sweet Scent as shown.\nClick Auto confirm."):UI.T("请停在触发遇敌前\n选择按键，然后点击自动确认","Wait before the encounter.\nChoose a key and confirm.");
    if(compact){
     target.SetBounds(16,43,273,38);
     guide.SetBounds(16,84,273,66);direction.Top=buttonLabel.Top=158;
     offset.Top=offsetLabel.Top=190;monitor.SetBounds(16,223,273,32);
     live.SetBounds(16,257,273,66);status.SetBounds(16,324,273,42);
    }else{
     target.SetBounds(16,56,273,65);scent.SetBounds(16,122,273,107);
     guide.SetBounds(16,233,273,48);monitor.SetBounds(16,363,273,33);
     live.Top=401;status.Top=485;status.Height=59;
    }
    if(show)ArrangeLesson(scent,guide,16,compact?82:122,273,compact?71:152);
    else guide.SetBounds(16,compact?86:122,273,compact?62:152);
   }
   if(GbaWild&&emerald&&wildPainting.Visible){
    scent.Visible=false;
    if(!reverse)guide.Text=UI.T("看画后自动出馆并暂停。取消勾选可使用当前 Seed。","Pauses outside after viewing. Uncheck to use the current seed.");
    wildPainting.Location=new Point(16,compact?85:125);
    guide.SetBounds(16,compact?113:155,273,compact?40:88);
   }
   rail.ParametersAt(direction.Top-4);
  }
  void LayoutEggSteps(bool compact){
   // Keep the pinned actions clear even when the tracker is reparented.
   int bottom=StepRail.ScriptBottom(Steps)-54;
   bool picture=scent.Image!=null;
   int y=compact?43:56;
   target.SetBounds(16,y,273,compact?46:68);
   y=target.Bottom+(compact?3:12);
   held.Top=take.Top=y;
   int hintY=held.Bottom+(compact?2:8);
   if(picture)ArrangeLesson(scent,guide,16,hintY,273,compact?74:126);
   else guide.SetBounds(16,hintY,273,compact?42:48);
   int rule=guide.Bottom+(compact?2:6);
   rail.ParametersAt(rule);
   direction.Visible=buttonLabel.Visible=!collecting;
   y=rule+(compact?5:12);
   if(!collecting){
    direction.Top=y;buttonLabel.Top=y+1;
    y=Math.Max(direction.Bottom,buttonLabel.Bottom)+(compact?4:9);
   }
   offset.Top=y;offsetLabel.Top=y+1;
   y=Math.Max(offset.Bottom,offsetLabel.Bottom)+(compact?3:12);
   live.SetBounds(16,y,273,compact?60:68);
   y=live.Bottom+(compact?2:6);
   status.SetBounds(16,y,273,Math.Max(1,bottom-y));
  }
  void HideBoth(){Hide();Steps.Hide();}
  internal void Reveal(){
   if(GbaEgg&&Connected)pilot.SyncNursery(this);
   else if(GbaEgg&&!pilot.NativeRunning&&query==null)ReadBatteryEgg();
   if(!Visible)Show();if(!Steps.Visible)Steps.Show(this);
   if(!Cube&&!DS)pilot.FollowTracker(Steps);LayoutSteps();
   WindowState=Steps.WindowState=FormWindowState.Normal;RefreshGame();if(!DS)pilot.DockVisible();else previous=Rectangle.Empty;Activate();
  }
  RiverMap river;
  int[] riverData;
  internal void UpdateRiver(string[] report){
   if(!GbaWild||version>=3)return;
   riverData=null;
   foreach(string line in report)if(line.StartsWith("map ")){
    var parts=line.Split(' ');int seed,x,y;
    if(parts.Length==9&&int.TryParse(parts[6],out seed)&&int.TryParse(parts[7],out x)&&int.TryParse(parts[8],out y)&&seed>=0)
     riverData=new[]{seed,x,y};
   }
   if(river!=null&&!river.IsDisposed)river.UpdatePosition(Connected?riverData:null);
  }
  void OpenRiver(){
   if(river==null||river.IsDisposed){
    river=new RiverMap(GamePath){Icon=Icon,Font=Font};
    river.UpdatePosition(Connected?riverData:null);river.Show(this);
   }else{river.WindowState=FormWindowState.Normal;river.Activate();}
  }
  internal sealed class RiverMap:Form{
   readonly string[] land=File.ReadAllLines(Resource(@"assets\gen3\route119-map.txt"));
   readonly Point[] tiles=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\gen3\route119.txt")),line=>{
    var v=line.Split(' ');return new Point(int.Parse(v[0])-7,int.Parse(v[1])-7);
   });
   readonly List<int> spots=new List<int>();
   readonly Bitmap terrainMap;
   readonly int scale;
   readonly Label info=new Label{AutoSize=false};
   int seed=-1,selected=-1;
   Point player=new Point(-8,-8),center=new Point(19,65);
   bool follow;
   // RSE MapLayout and Tileset structures. ROM pointers are GBA bus addresses.
   static int Ptr(byte[] rom,int at){
    int p=BitConverter.ToInt32(rom,at)-0x08000000;
    if(p<0||p>rom.Length-24)throw new InvalidDataException();
    return p;
   }
   static byte[] Tiles(byte[] rom,int set){
    int p=Ptr(rom,set+4);
    var result=new byte[16384];
    if(rom[set]==0){Buffer.BlockCopy(rom,p,result,0,result.Length);return result;}
    if(rom[p]!=16)throw new InvalidDataException();
    int end=BitConverter.ToInt32(rom,p)>>8;p+=4;
    if(end<=0||end>result.Length)throw new InvalidDataException();
    for(int i=0;i<end;){
     int flags=rom[p++];
     for(int mask=128;mask!=0&&i<end;mask>>=1){
      if((flags&mask)==0){result[i++]=rom[p++];continue;}
      int pair=rom[p++]*256+rom[p++],distance=(pair&4095)+1;
      for(int n=(pair>>12)+3;n>0&&i<end;n--){result[i]=result[i-distance];i++;}
     }
    }
    return result;
   }
   Bitmap LoadRoute(string path){
    byte[] rom=File.ReadAllBytes(path);
    for(int layout=0;layout+24<=rom.Length;layout+=4){
     if(rom[layout]!=40||BitConverter.ToInt32(rom,layout)!=40||BitConverter.ToInt32(rom,layout+4)!=140)continue;
     int map=BitConverter.ToInt32(rom,layout+12)-0x08000000;
     if(map<0||map>rom.Length-11200)continue;
     int water=0;
     foreach(Point t in tiles)if((BitConverter.ToUInt16(rom,map+2*(40*t.Y+t.X))&1023)==368)water++;
     if(water<250)continue;
     return Render(rom,layout,40,140);
    }
    return null;
   }
   internal static Bitmap EmeraldRoute(string path,int location){
    int road=roads[location];
    byte[] rom=File.ReadAllBytes(path);
    // Locate the layout table by its sequence of route dimensions, independent of language.
    for(int i=0;i+180<rom.Length;i+=4){
     if(rom[i+139]!=8)continue;
     int anchor=BitConverter.ToInt32(rom,i+136)-0x08000000;
     if(anchor<0||anchor>rom.Length-24||BitConverter.ToInt32(rom,anchor)!=40||BitConverter.ToInt32(rom,anchor+4)!=140)continue;
     int check=BitConverter.ToInt32(rom,i+124)-0x08000000;
     if(check<0||check>rom.Length-24||BitConverter.ToInt32(rom,check)!=100||BitConverter.ToInt32(rom,check+4)!=20)continue;
     int layout=Ptr(rom,i+(road-85)*4);
     int w=BitConverter.ToInt32(rom,layout),h=BitConverter.ToInt32(rom,layout+4);
     if(w>0&&w<=100&&h>0&&h<=80)return Render(rom,layout,w,h,location);
    }
    throw new InvalidDataException();
   }
   static Bitmap Render(byte[] rom,int layout,int width,int height,int location=0){
     int map=Ptr(rom,layout+12);
     int primary=Ptr(rom,layout+16),secondary=Ptr(rom,layout+20);
     var gfx=new[]{Tiles(rom,primary),Tiles(rom,secondary)};
     int[] meta={Ptr(rom,primary+12),Ptr(rom,secondary+12)},colors=new int[256];
     for(int i=0;i<208;i++){
      int v=BitConverter.ToUInt16(rom,Ptr(rom,(i<96?primary:secondary)+8)+2*i);
      colors[i]=Color.FromArgb((v&31)*255/31,(v>>5&31)*255/31,(v>>10&31)*255/31).ToArgb();
     }
     var pixels=new int[width*height*256];
     for(int k=0;k<width*height;k++){
      int id=BitConverter.ToUInt16(rom,map+2*k)&1023;
      // Apply the active weather event's metatiles to the preview only.
      if(location!=0){
       int dx=k%width-caveX[location],dy=k/width-caveY[location];
       if(location<=8){
        if(dx==0&&(dy==0||dy==-1))id=(location==1?0x34f:location<=4?0x261:0xa7)+dy*8;
       }else{
        int distance=Math.Abs(2*dx-1)+Math.Abs(2*dy-1);
        if(distance<=4)id=distance==2?0x14f:0x14e;
       }
      }
      for(int q=0;q<8;q++){
       int t=BitConverter.ToUInt16(rom,meta[id>>9]+16*(id&511)+2*q);
       int origin=(k/width*16+(q&2)*4)*width*16+k%width*16+(q&1)*8;
       for(int y=0;y<8;y++)for(int x=0;x<8;x++){
        int u=(t&1024)!=0?7-x:x,v=(t&2048)!=0?7-y:y;
        int index=(gfx[t>>9&1][(t&511)*32+v*4+u/2]>>((u&1)*4))&15;
        if(index!=0||q<4)pixels[origin+y*width*16+x]=colors[(t>>12)*16+index];
       }
      }
     }
     var bitmap=new Bitmap(width*16,height*16,System.Drawing.Imaging.PixelFormat.Format32bppRgb);
     var bits=bitmap.LockBits(new Rectangle(0,0,width*16,height*16),System.Drawing.Imaging.ImageLockMode.WriteOnly,bitmap.PixelFormat);
     try{Marshal.Copy(pixels,0,bits.Scan0,pixels.Length);}finally{bitmap.UnlockBits(bits);}
     return bitmap;
   }
   public RiverMap(string path){
    Text=UI.T("119 号道路   丑丑鱼钓点","Route 119   Feebas tiles");
    BackColor=Color.White;DoubleBuffered=true;ClientSize=new Size(604,592);
    FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterParent;
    try{terrainMap=LoadRoute(path);}
    catch(Exception ex){if(!(ex is IOException||ex is InvalidDataException||ex is IndexOutOfRangeException||ex is ArgumentException||ex is UnauthorizedAccessException))throw;System.Diagnostics.Debug.WriteLine(ex);}
    scale=terrainMap==null?1:16;
    if(terrainMap==null){
     terrainMap=new Bitmap(40,140);Text+=UI.T("（示意图）"," (schematic)");
     for(int y=0;y<140;y++)for(int x=0;x<40;x++){
     int rgb=new[]{0x276654,0x64b276,0xc8e5a0,0x9d977c,0x547a81,0x70b7d6,0x67c7e6}["Tglxrw~".IndexOf(land[y][x])];
     terrainMap.SetPixel(x,y,Color.FromArgb(rgb>>16,(rgb>>8)&255,rgb&255));
    }
    }
    Put(this,info,192,14,400,42);
    for(int i=0;i<6;i++){
     int n=i;var b=new Button{Text=(i+1).ToString(),Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat};
     Put(this,b,192+i*66,62,59,34);
     b.Click+=(o,e)=>{if(n<spots.Count){follow=false;selected=n;center=tiles[spots[n]-1];RefreshView();}};
    }
    ButtonAt(this,new Button(),UI.T("定位自己","Locate me"),450,533,138,()=>{if(player.X>=0){follow=true;selected=-1;center=player;RefreshView();}});
    Put(this,new Label{Text=UI.T("橙色  钓点     紫色  当前位置","Orange  Fish     Purple  You"),TextAlign=ContentAlignment.MiddleLeft},192,528,254,42);
    Disposed+=(o,e)=>terrainMap.Dispose();
    MouseDown+=(o,e)=>{
     if(e.X<16||e.X>=176||e.Y<16||e.Y>=576)return;
     center=new Point((e.X-16)/4,(e.Y-16)/4);follow=false;selected=-1;
     for(int i=0;i<spots.Count;i++){var t=tiles[spots[i]-1];if(Math.Abs(t.X-center.X)<=1&&Math.Abs(t.Y-center.Y)<=1){selected=i;center=t;break;}}
     RefreshView();
    };
   }
   public void UpdatePosition(int[] data){
    int key=data==null?-1:data[0];Point pos=data==null?new Point(-8,-8):new Point(data[1]-7,data[2]-7);
    if(key==seed&&pos==player&&info.Text.Length>0)return;
    player=pos;
    if(key!=seed){
     seed=key;spots.Clear();uint r=(uint)key;
     if(key>=0)for(int i=0;i<6;){
      r=unchecked(r*0x41c64e6du+0x3039u);int n=(int)(r>>16)%447;if(n==0)n=447;
      if(n<4)continue;i++;if(!spots.Contains(n))spots.Add(n);
     }
     spots.Sort();selected=spots.Count==0?-1:0;follow=false;
     if(selected>=0)center=tiles[spots[0]-1];
    }
    if(follow&&player.X>=0)center=player;
    RefreshView();
   }
   void RefreshView(){
    center.X=Math.Max(10,Math.Min(29,center.X));center.Y=Math.Max(10,Math.Min(129,center.Y));
    info.Text=seed<0?UI.T("请先进入游戏并读取存档","Load your game first"):
     UI.T("钓点 ","Tiles ")+spots.Count+"     Seed "+seed.ToString("X4")+"\n"+
     (player.X<0?UI.T("进入 119 号道路后显示当前位置","Enter Route 119 to see your position"):UI.T("当前位置已标出","Position marked"));
    for(int i=0;i<spots.Count&&player.X>=0;i++){
     Point tile=tiles[spots[i]-1];int dx=tile.X-player.X,dy=tile.Y-player.Y;
     if(Math.Abs(dx)+Math.Abs(dy)!=1)continue;
     string arrow=dx==1?"→":dx==-1?"←":dy==1?"↓":"↑";
     info.Text=info.Text.Split('\n')[0]+"\n"+UI.T("朝 "+arrow+" 抛竿，钓点 "+(i+1),"Cast "+arrow+" to tile "+(i+1));break;
    }
    foreach(Control c in Controls)if(c.Top==62){
     int i=(c.Left-192)/66;c.Enabled=i<spots.Count;c.BackColor=i==selected?UI.Primary:Color.White;c.ForeColor=i==selected?Color.White:UI.Primary;
    }else if(c.Top==533)c.Enabled=player.X>=0;
    Invalidate();
   }
   protected override void OnPaint(PaintEventArgs e){
    base.OnPaint(e);var g=e.Graphics;
    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
    g.DrawImage(terrainMap,new Rectangle(16,16,160,560),0,0,terrainMap.Width,terrainMap.Height,GraphicsUnit.Pixel);
    int left=center.X-10,top=center.Y-10;
    g.DrawImage(terrainMap,new Rectangle(192,112,399,399),left*scale,top*scale,21*scale,21*scale,GraphicsUnit.Pixel);
    using(var pen=new Pen(Color.FromArgb(75,Color.White)))for(int i=1;i<21;i++){
     g.DrawLine(pen,192+19*i,112,192+19*i,511);g.DrawLine(pen,192,112+19*i,591,112+19*i);
    }
    g.DrawRectangle(Pens.White,16+4*left,16+4*top,84,84);
    for(int i=0;i<=spots.Count;i++){
     bool you=i==spots.Count;Point t=you?player:tiles[spots[i]-1];if(t.X<0)continue;
     int x=t.X*4+18,y=t.Y*4+18;
     var brush=you?Brushes.Indigo:Brushes.OrangeRed;
     g.FillEllipse(Brushes.White,x-5,y-5,10,10);g.FillEllipse(brush,x-4,y-4,8,8);
     if(t.X<left||t.Y<top||t.X>=left+21||t.Y>=top+21)continue;
     var rect=new Rectangle(192+(t.X-left)*19,112+(t.Y-top)*19,19,19);
     if(you){g.FillEllipse(brush,rect.X+4,rect.Y+4,11,11);g.DrawEllipse(Pens.White,rect.X+4,rect.Y+4,11,11);}
     else{g.FillRectangle(brush,rect);TextRenderer.DrawText(g,(i+1).ToString(),Font,rect,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);}
    }
   }
  }
  string lastMethod="";
  bool probing,autoWild;
  Action chooseWildRtc;
  string LeadFile{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","wild-leads",code+"-"+pilot.romRevision+".tsv");}}
  string ContextKey(){
   return terrain.SelectedIndex+"-"+(place.SelectedIndex<0?0:areas[place.SelectedIndex*14])+"-"+leadValue+"-"+(feebas.Checked?1:0);
  }
  static string Identify(uint press,uint pid,uint iv){
   var found=new List<string>();
   uint low=NextSeed(press);
   for(int i=0;i<12000;i++){
    uint high=NextSeed(low);
    if(((low>>16)|(high&0xffff0000u))==pid){
     uint a=NextSeed(high),b=NextSeed(a),c=NextSeed(b);
     uint[] first={a,b,a},second={b,c,c};
     for(uint m=0;m<3;m++)if((((first[m]>>16)&32767)|(((second[m]>>16)&32767)<<15))==iv&&!found.Contains(MethodName(m)))found.Add(MethodName(m));
    }
    low=high;
   }
   return found.Count==0?"?":String.Join(" / ",found);
  }
  internal void ObserveWild(string[] report){
   if(!GbaWild)return;
   string chosen=probing||Selected<0?"—":MethodName(data[Selected+8]);
   string outcome=Array.Find(report,r=>r.StartsWith("wild-result "));
   foreach(var line in report){
    if(!line.StartsWith("wild-observed "))continue;
    string[] f=line.Split(' ');uint press,pid,iv,leadPid;int raw,head;
    if(f.Length!=8||!uint.TryParse(f[1],out press)||!uint.TryParse(f[2],out pid)||!uint.TryParse(f[3],out iv)||
       !int.TryParse(f[4],out raw)||!uint.TryParse(f[5],out leadPid)||!int.TryParse(f[6],out head))continue;
    string actual=Identify(press,pid,iv);
    if(outcome==null||outcome=="wild-result "+f[4]+" "+f[2]+" "+f[3]+" "+f[7])lastMethod=actual;
    string record=String.Join("\t",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),ContextKey(),head.ToString(),leadPid.ToString("X8"),
     raw.ToString(),pid.ToString("X8"),chosen,actual,f[7],press.ToString("X8"),iv.ToString("X8"));
    try{Directory.CreateDirectory(Path.GetDirectoryName(LeadFile));File.AppendAllText(LeadFile,record+"\n");}
    catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  string WildName(string raw){
   int n;if(!int.TryParse(raw,out n))return "—";
   int i=Array.IndexOf(internalId,n);
   return i>0&&i<=names.Length?names[i-1]:"—";
  }
  void ShowLeadHistory(){
   using(var dialog=new Form{Text=UI.T("队首校准","Lead history"),Icon=Icon,Font=Font,BackColor=Color.White,
    StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(780,405)}){
    var advice=new Label{TextAlign=ContentAlignment.MiddleLeft};Put(dialog,advice,16,8,748,54);
    var list=new ListView{View=View.Details,FullRowSelect=true,HeaderStyle=ColumnHeaderStyle.Nonclickable};
    Put(dialog,list,16,69,748,318);list.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
    var titles=UI.T("队首|队首 PID|遇到|实际 PID|目标|实测|偏移值|时间","Lead|Lead PID|Species|Actual PID|Target|Actual|Offset|Time").Split('|');
    int[] widths={90,95,92,95,57,102,56,152};
    for(int i=0;i<titles.Length;i++)list.Columns.Add(titles[i],widths[i]);
    string key=ContextKey(),recommend=null;
    int j=Selected;
    try{
     var lines=File.Exists(LeadFile)?File.ReadAllLines(LeadFile):new string[0];
     for(int i=lines.Length-1;i>=0;i--){
      var f=lines[i].Split('\t');if(f.Length!=11||f[1]!=key)continue;
      var item=list.Items.Add(new ListViewItem(new[]{WildName(f[2]),f[3],WildName(f[4]),f[5],f[6],f[7],f[8],f[0]}));
      if(j>=0&&f[5]==data[j+1].ToString("X8")&&f[4]==internalId[data[j+2]].ToString()&&f[7]==MethodName(data[j+8])){
       item.BackColor=Color.FromArgb(225,236,255);
       if(recommend==null)recommend=WildName(f[2])+"  "+f[3];
      }
     }
    }catch(IOException ex){MessageBox.Show(this,ex.Message);return;}
    advice.Text=place.Text+"    "+terrain.Text+(j<0?"":"    "+names[data[j+2]-1]+"  "+data[j+1].ToString("X8")+"  "+MethodName(data[j+8]))+"\n"+
     (recommend!=null?UI.T("曾命中该组合的队首  ","Previously matched lead  ")+recommend:
      UI.T("更换队首后，点击监控偏移值记录实际方法。","Change the lead, then measure the offset to record the method."));
    dialog.ShowDialog(this);
   }
  }
  readonly Button leadHistory=new Button();
  static readonly uint[][] methodSets={new uint[]{0},new uint[]{1},new uint[]{2},new uint[]{0,1},new uint[]{0,2},new uint[]{1,2},new uint[]{0,1,2}};
  static string MethodName(uint m){return m==0?"H1":m==1?"H2":"H4";}
  readonly Button lookup=new Button();
  void Lookup(){FindWild(this,code.Substring(0,3),this);}
  internal static void FindWild(Form owner,string initial,FieldWindow source){
   using(var dialog=CreateLookup(owner,initial,source))dialog.ShowDialog(owner);
  }
  internal void BindGbaLookup(TeamPanel panel){
   if(GbaWild)panel.encounterActions=EncounterActions;
  }
  int[] GbaSelection(string[] entry){
   string method=entry[2].Split('–','\u00b7')[0].Trim();
   int type=Array.IndexOf(new[]{"Walking","Surfing","Old Rod","Good Rod","Super Rod","RockSmash"},method);
   uint area;
   if(type<0||entry.Length<8||!uint.TryParse(entry[7],out area))return null;
   int tile=entry[2]==method?0:1;
   var slots=new uint[512*14];
   int n=areaList(version,(uint)type,(uint)tile,slots,512);
   int wanted=int.Parse(entry[3]);
   int[] match=null;
   for(int i=0;i<n;i++){
    if(slots[14*i]!=area)continue;
    for(int j=1;j<=13;j++){
     if((slots[14*i+j]&65535)!=wanted)continue;
     if(match!=null)return null;
     match=new[]{type,i,0,tile,wanted};
     break;
    }
   }
   return match;
  }
  List<KeyValuePair<string,Func<bool>>> EncounterActions(string location,string[] entry){
   var actions=new List<KeyValuePair<string,Func<bool>>>();
   if(Working||IsDisposed||Eggs||DsStatic)return actions;
   string caption=!Cube?UI.T("带入野生乱数","Use encounter"):UI.T("带入生成器","Use in Generator");
   if(Cube){
    var options=new List<int[]>(CubeChoices(int.Parse(entry[3]),location));
    foreach(var option in options){
     string title=caption;
     actions.Add(new KeyValuePair<string,Func<bool>>(title,()=>!IsDisposed&&!Working&&ApplyLookup(option)));
    }
   }else if(GbaWild){
    var selection=GbaSelection(entry);
    if(selection!=null)actions.Add(new KeyValuePair<string,Func<bool>>(caption,()=>!IsDisposed&&!Working&&pilot.HasTracker(Steps)&&ApplyLookup(selection)));
   }else if(DS&&entry[2].Contains(":")){
    actions.Add(new KeyValuePair<string,Func<bool>>(caption,()=>!IsDisposed&&!Working&&ApplyLookup(TeamPanel.NdsSelection(entry,period.SelectedIndex))));
   }
   return actions;
  }
  bool ApplyLookup(int[] v){
     if(Cube)return ApplyCubeChoice(v);
     terrain.SelectedIndex=v[0];
     if(DS){
      period.SelectedIndex=v[2];swarm.Checked=v[3]==1;
      regionalDex.Checked=v[3]==4;feebas.Checked=v[3]==2;
      int index=0;
      while(index<place.Items.Count&&areas[index*14]!=v[1])index++;
      if(index==place.Items.Count)return false;
      place.SelectedIndex=index;
     }else{
      place.SelectedIndex=v[1];feebas.Checked=v[3]==1;
     }
     int selectedSpecies=dex.IndexOf((uint)v[4]);
     if(selectedSpecies<0)return false;
     species.SelectedIndex=selectedSpecies;
     return true;
  }
  static Form CreateLookup(Form owner,string initial,FieldWindow source){
    var dialog=new Form{Text=UI.T("遇敌查询","Encounter Lookup"),Icon=owner.Icon,Font=owner.Font,BackColor=Color.White,
    StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(590,456),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false};
    string[] games="AXV AXP BPE BPR BPG ADA APA CPU IPK IPG IRB IRA IRE IRD GC6 GXX EKJ EK2 ECR ECL BND BNE A2A A2B".Split();
    var names=LoadText("species");
    var game=new ComboBox{Name="LookupGame",DropDownStyle=ComboBoxStyle.DropDownList};
    foreach(string id in games)game.Items.Add(Library.GameName(id));
    var picker=new ComboBox{Name="LookupSpecies",DropDownStyle=ComboBoxStyle.DropDown,AutoCompleteMode=AutoCompleteMode.SuggestAppend,AutoCompleteSource=AutoCompleteSource.ListItems};
    Caption(dialog,UI.T("游戏","Game"),16,8,182);Caption(dialog,UI.T("宝可梦","Pokémon"),210,8,224);
    Put(dialog,game,16,34,182,30);Put(dialog,picker,210,34,224,30);
    var list=new ListView{Name="LookupResults",View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,HeaderStyle=ColumnHeaderStyle.Nonclickable};
    ResultExport.Attach(list);
    Put(dialog,list,16,82,558,310);
    list.Columns.Add(UI.T("地点","Location"),230);list.Columns.Add(UI.T("遭遇类型","Encounter type"),183);list.Columns.Add(UI.T("等级范围","Level range"),118);
    var note=new Label{TextAlign=ContentAlignment.MiddleLeft};Put(dialog,note,16,405,342,35);
    var use=new Button();
    Action apply=()=>{
     if(source==null||!use.Enabled||list.SelectedItems.Count==0)return;
     int[] v=(int[])list.SelectedItems[0].Tag;
     if(!source.ApplyLookup(v)){note.Text=UI.T("没有符合条件的地点","No encounters found");return;}
     dialog.Close();
    };
    ButtonAt(dialog,use,UI.T("带入野生乱数","Use encounter"),373,404,201,apply);
    use.Name="LookupApply";
    bool cubeLookup=source!=null&&source.Cube;
    if(cubeLookup){
     use.Text=UI.T("带入生成器","Use in Generator");
     list.Height-=52;
     list.SelectedIndexChanged+=(o,e)=>use.Enabled=list.SelectedItems.Count==1&&list.SelectedItems[0].Tag is int[];
    }
    use.Visible=source!=null;list.DoubleClick+=(o,e)=>apply();
    note.Name="LookupNote";
    var normalNote=note.Bounds;
    var applyCaption=use.Text;
    Action reset=()=>{
     list.Items.Clear();use.Enabled=false;use.Visible=source!=null;
     note.Text="";note.Bounds=normalNote;use.Text=applyCaption;
    };
    var find=new Button();dialog.AcceptButton=find;
    game.SelectedIndexChanged+=(o,e)=>{
     if(game.SelectedIndex<0)return;
     int old=picker.SelectedIndex;reset();picker.BeginUpdate();picker.Items.Clear();
     string group=games[game.SelectedIndex];
     int cap=group=="GC6"||group=="GXX"||game.SelectedIndex<5?386:game.SelectedIndex<10?493:
      game.SelectedIndex<14?649:group.StartsWith("E")?721:group.StartsWith("B")?802:807;
     for(int i=0;i<cap;i++)picker.Items.Add(names[i]);
     picker.EndUpdate();picker.SelectedIndex=cap==0?-1:old>=0&&old<cap?old:0;
    };
    picker.TextChanged+=(o,e)=>reset();
    int initialIndex=Array.IndexOf(games,initial);
    game.SelectedIndex=initialIndex>=0?initialIndex:Array.IndexOf(games,"BPE");
    if(source!=null&&source.species.SelectedIndex>=0&&source.species.SelectedIndex<source.dex.Count&&source.dex[source.species.SelectedIndex]>0)
     picker.SelectedIndex=(int)source.dex[source.species.SelectedIndex]-1;
    ButtonAt(dialog,find,UI.T("查找","Find"),447,31,127,()=>{
     reset();int wanted=picker.SelectedIndex+1;
     if(wanted==0){note.Text=UI.T("请选择宝可梦","Choose a Pokémon");return;}
     if(game.SelectedIndex>=14){
      string requirement=TeamPanel.CubeRequirement(games[game.SelectedIndex],wanted,names);
      if(requirement!=""){
       use.Visible=cubeLookup;
       note.SetBounds(list.Left,list.Bottom+3,list.Width,(cubeLookup?use.Top:dialog.ClientSize.Height)-list.Bottom-5);
       note.Text=requirement;
      }
      foreach(var row in TeamPanel.LookupWild(games[game.SelectedIndex],wanted)){
       string hint=String.Join("   ",row)+(requirement==""?"":Environment.NewLine+requirement);
       var choices=new List<int[]>();
       if(cubeLookup&&games[game.SelectedIndex]==initial)choices.AddRange(source.CubeChoices(wanted,row[0]));
       if(choices.Count==0)list.Items.Add(new ListViewItem(row){ToolTipText=hint});
       foreach(var choice in choices){
        var cells=(string[])row.Clone();
        list.Items.Add(new ListViewItem(cells){ToolTipText=hint,Tag=choice});
       }
      }
      if(list.Items.Count==0)note.Text=UI.T("没有符合条件的地点","No encounters found");
      else{
       list.Items[0].Selected=true;
       if(cubeLookup&&list.Items[0].Tag==null){
        use.Text=games[game.SelectedIndex]!=initial?Library.GameName(games[game.SelectedIndex]):
         list.Items[0].SubItems[1].Text.StartsWith(UI.T("宝可地点","PokeSpot"))?"Poké Spot":
         source.Spot&&source.CubeHasTemplate(wanted)?UI.T("定点乱数","Static Encounters"):UI.T("仅供查询","Reference only");
       }
      }
      return;
     }
     if(game.SelectedIndex>=5){
      int preferred=source!=null&&source.DS?source.period.SelectedIndex:-1;
      foreach(var item in TeamPanel.LookupNds(games[game.SelectedIndex],wanted,preferred))list.Items.Add(item);
     }else{
     int v=game.SelectedIndex;
     var areas=new Dictionary<uint,string>();
     foreach(string line in LoadText(v<2?"rs":v==2?"e":"frlg")){
      var pair=line.Split(new[]{','},2);uint key;if(pair.Length==2&&uint.TryParse(pair[0],out key))areas[key]=pair[1];
     }
     var methods=UI.T("草丛|冲浪|破旧钓竿|好钓竿|厉害钓竿|碎岩","Grass|Surf|Old Rod|Good Rod|Super Rod|Rock Smash").Split('|');
     var slots=new uint[512*14];
     for(int type=0;type<methods.Length;type++)
     for(int flag=0;flag<=(v<3&&wanted==349&&type>=2&&type<=4?1:0);flag++){
      int count=areaList((uint)v,(uint)type,(uint)flag,slots,512);
      for(int i=0;i<count;i++){
       int low=101,high=0;
       for(int j=1;j<=13;j++){
        uint raw=slots[i*14+j];if((raw&65535)!=wanted)continue;
        low=Math.Min(low,(int)(raw>>16&255));high=Math.Max(high,(int)(raw>>24));
       }
       if(high==0)continue;
       string area;if(!areas.TryGetValue(slots[i*14],out area))area="#"+slots[i*14];
       string range=low==high?low.ToString():low+"–"+high;
       string method=methods[type]+(flag==0?"":UI.T("  钓点","  Feebas"));
       list.Items.Add(new ListViewItem(new[]{area,method,range}){ToolTipText=area+"   "+method+"   "+range,Tag=new[]{type,i,0,flag,wanted}});
      }
     }
     }
     if(list.Items.Count==0){note.Text=UI.T("没有符合条件的地点","No encounters found");return;}
     list.Items[0].Selected=true;use.Enabled=source!=null&&games[game.SelectedIndex]==initial;
     if(source!=null&&!use.Enabled)note.Text=UI.T("可带入当前游戏的结果","Only the current game can be applied");
    });
    return dialog;
  }
  bool changingArea;
  bool OnFishingTile{get{return GbaWild&&version<3&&terrain.SelectedIndex>=2&&terrain.SelectedIndex<=4&&
   place.SelectedIndex>=0&&areas[place.SelectedIndex*14]==(emerald?33u:73u);}}
  void UpdateFishing(){
   changingArea=true;
   try{
    uint keep=species.SelectedIndex>=0&&species.SelectedIndex<dex.Count?dex[species.SelectedIndex]:0;
    feebas.Enabled=OnFishingTile&&!Working;
    if(!OnFishingTile)feebas.Checked=false;
    Array.Clear(areas,0,areas.Length);
    areaList(version,(uint)terrain.SelectedIndex,feebas.Checked?1u:0,areas,512);
    Species();
    if(keep!=0&&dex.Contains(keep))species.SelectedIndex=dex.IndexOf(keep);
   }finally{changingArea=false;}
  }
  void Areas(){
   int previousIndex=place.SelectedIndex;
   uint old=previousIndex<0?uint.MaxValue:areas[previousIndex*14];
   changingArea=true;place.BeginUpdate();
   try{
    place.Items.Clear();
    int n=areaList(version,(uint)terrain.SelectedIndex,0,areas,512),next=0;
    for(int i=0;i<n;i++){
     uint id=areas[i*14];string name;if(id==old)next=i;
     place.Items.Add(places.TryGetValue(id,out name)?name:"#"+id);
    }
    if(n>0)place.SelectedIndex=next;
   }finally{place.EndUpdate();changingArea=false;}
   UpdateFishing();
  }
  void Species(){
   species.Items.Clear();dex.Clear();
   species.Items.Add(UI.T("全部","All"));dex.Add(0);
   if(place.SelectedIndex>=0)for(int i=1;i<=13;i++){
    uint id=areas[place.SelectedIndex*14+i]&65535;
    if(id>0&&id<=names.Length&&!dex.Contains(id)){dex.Add(id);species.Items.Add(names[id-1]);}
   }
   species.SelectedIndex=0;
  }
  void Grid(int top){
   Put(this,table,16,top,666,634-top);
   table.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
   table.BackgroundColor=Color.White;table.GridColor=Color.Gainsboro;
   table.ReadOnly=table.VirtualMode=true;
   table.AllowUserToAddRows=table.AllowUserToDeleteRows=table.RowHeadersVisible=table.MultiSelect=table.AllowUserToResizeRows=false;
   table.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
   table.DefaultCellStyle.SelectionBackColor=pilot.blue;table.RowTemplate.Height=Five?24:26;table.ColumnHeadersHeight=Five?28:32;
   table.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.False;
   string[] titles={Spot?UI.T("投食帧","Food"):Five?UI.T("PID 帧","PID frame"):Eggs?UI.T("蛋生成帧","Held"):UI.T("帧","Frame"),Spot?UI.T("遇敌帧","Encounter"):Five&&!Eggs?UI.T("个体值帧","IV frame"):Eggs&&!Five?UI.T("蛋领取帧","Pickup"):UI.T("宝可梦","Pokémon"),
    UI.T("性格","Nature"),UI.T("异色","Shiny"),IVNames[0],IVNames[1],IVNames[2],IVNames[3],IVNames[4],IVNames[5],"PID",
    UI.T("特性","Ability"),UI.T("性别","Gender"),UI.T("觉醒属性","HP type"),UI.T("等级","Level"),Five||Spot?UI.T("宝可梦","Pokémon"):Cube?"Seed":UI.T("Slot","Slot")};
   int[] widths={84,Eggs?84:116,84,83,48,56,56,56,56,56,100,124,57,102,63,Cube?104:60};
   if(Five||Spot){widths[1]=99;widths[15]=123;}
   for(int i=0;i<titles.Length-(Eggs?2:DsStatic&&!Five?1:0);i++){
    var col=table.Columns[table.Columns.Add("c"+i,titles[i])];col.Width=widths[i];
    col.SortMode=DataGridViewColumnSortMode.Programmatic;
    if(i>=4&&i<10)col.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
   }
   if(Five&&!DsStatic){
    table.Columns[10].DisplayIndex=2;
    if(!Eggs)table.Columns[15].DisplayIndex=3;
   }
   if(Cube&&!Spot){
    var form=table.Columns[table.Columns.Add("evolution",evolutionForm.AccessibleName)];
    form.Width=UI.English?176:100;
    form.SortMode=DataGridViewColumnSortMode.Programmatic;
    form.DisplayIndex=2;
    form.Visible=Dunsparce;
   }
   table.CellValueNeeded+=(o,e)=>{
    if(order!=null&&e.RowIndex>=0&&e.RowIndex<order.Length)e.Value=Value(order[e.RowIndex],e.ColumnIndex);
   };
   table.ColumnHeaderMouseClick+=(o,e)=>SortRows(e.ColumnIndex);
   table.CellDoubleClick+=(o,e)=>{if(CubeSearch&&e.RowIndex>=0){UseCubeSeed();return;}if(!reverse&&e.RowIndex>=0){Steps.Show();Steps.Activate();}};
  }
  int Selected{get{return table.CurrentCell==null||order==null||table.CurrentCell.RowIndex>=order.Length?-1:order[table.CurrentCell.RowIndex];}}
  static int[] Values(uint packed){
   var a=new int[6];for(int i=0;i<6;i++)a[i]=(int)(packed>>(i*5)&31);return a;
  }
  object Value(int j,int c){
   uint pid=data[j+1];
   if(Cube&&!Spot&&c==16)return evolutionForm.Items[EvolutionIndex(pid)];
   if(DsStatic&&Five&&c==19)return data[j+4];
   if(DsStatic&&reverse){
    if(!Five&&c==15)return data[j+6].ToString("X8");
    if(Five&&c==16)return bootSeeds[j/11].ToString("X16");
    if(Five&&c==18)return BootKeyText(bootButtons[j/11]);
    if(Five&&c==17)return bootTimes[j/11].ToString("yyyy-MM-dd HH:mm:ss");
   }
   switch(c){
    case 17:return MethodName(data[j+8]);
    case 16:return data[j+6].ToString("X8");
    case 0:return data[j];
    case 1:if(Spot||Eggs!=Five)return data[j+6];return names[data[j+2]-1];
    case 2:return natures[DS?data[j+10]:pid%25];
    case 3:return !identity.HasValue&&(!Cube||Spot)?(wildShinyPlan!=0||Five&&DsStatic&&query!=null&&query[2]==0?UI.T("待定","TBD"):"—"):new[]{"—",UI.T("星星","Star"),UI.T("方块","Square")}[Cube||DS?(int)data[j+8]:ShinyType(pid,identity.Value)];
    case 10:return pid.ToString("X8");
    case 11:return data[j+7]==0||data[j+7]>abilities.Length?"—":abilities[data[j+7]-1];
    case 12:return new[]{"♂","♀","—"}[data[j+9]];
    case 13:int v;return powerTypes[HiddenPower(Values(data[j+5]),out v)]+" "+v;
    case 14:return data[j+3];
    case 15:if(Five||Spot)return names[data[j+2]-1];if(Cube)return data[j+4].ToString("X8");return data[j+4];
    default:
     uint iv=data[j+5]>>(5*(c-4))&31;
     if(c<4||c>9||!showStats.Checked)return iv;
     return ResultStat(data[j+2],data[j+3],DS?data[j+10]:pid%25,c-4,iv);
   }
  }
  void SortRows(int c){
   if(Working)return;
   if(c<0||order==null||order.Length<2)return;
   int keep=Selected;
   var header=table.Columns[c].HeaderCell;
   bool asc=header.SortGlyphDirection!=SortOrder.Ascending;
   foreach(DataGridViewColumn col in table.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   header.SortGlyphDirection=asc?SortOrder.Ascending:SortOrder.Descending;
   if(c==19||c==0||c==10||c==1&&(Spot||Eggs!=Five)||c>=4&&c<10||c==14||c==15&&!Five&&!Spot&&!(DsStatic&&reverse)){
    var keys=Array.ConvertAll(order,j=>c==10?data[j+1]:c==15&&Cube?data[j+4]:(uint)Value(j,c));
    Array.Sort(keys,order);
   }else Array.Sort(Array.ConvertAll(order,j=>(string)Value(j,c)),order);
   if(!asc)Array.Reverse(order);
   if(keep>=0)table.CurrentCell=table[table.CurrentCell.ColumnIndex,Array.IndexOf(order,keep)];
   table.Invalidate();SelectTarget();
  }
  internal Label RunStatus{get{return status;}}
  void InvalidateRows(object sender,EventArgs args){
   if(Cube&&!Spot&&sender!=seed&&sender!=first&&sender!=count){
    previousWild[0]=previousWild[1]=null;
   }
   if(Working)return;
   if(Roam5&&sender!=seed&&sender!=terrain&&sender!=species&&sender!=memory&&sender!=charm){
    // Never advance a previous roamer search under newly edited filters.
    if(sender!=count)previousWild[0]=previousWild[1]=null;
    if(order!=null)ClearResults();
    return;
   }
   if(DsStatic&&!Five&&(sender==species||sender==terrain)){
    // A previous row must not arm a different encounter's picture and offset.
    previousWild[0]=previousWild[1]=null;
    ClearResults();return;
   }
   if(Five&&(sender==seed||sender==memory||sender==charm||sender==terrain||sender==species)){
    if(sender==seed){expectedBoot=null;bootMatched=null;dsButtons=0;dsClock=null;}
    if(sender!=seed){previousWild[0]=previousWild[1]=null;dsClock=null;dsButtons=0;}
    ClearResults();return;
   }
   if((GbaEgg||!Eggs&&!Cube)&&order!=null&&order.Length>0){
    summary.Text=order.Length.ToString("N0")+UI.T(" 条  上次结果"," previous results")+(GbaWild&&query!=null?"  "+method.Items[(int)query[11]]:"");
    return;
   }
   ClearResults();
  }
  void ClearResults(){
   if(Working)return;
   cubePreview=false;table.RowCount=0;order=null;summary.Text="";
   foreach(DataGridViewColumn col in table.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
   SelectTarget();
  }
  sealed class WildResults{
   public uint[] rows,parameters;
   public decimal rangeFirst,rangeCount;
   public uint? machineFrame;
   public int[] indices;
   public uint? trainer;
   public DateTime? clock;
   public int buttons;
   public int selected,scroll,column,shinyPlan;
   public SortOrder sort;
   public string text;
  }
  readonly WildResults[] previousWild=new WildResults[2];
  bool reverse;
  readonly NumericUpDown delayMin=Number(65535,0),delayMax=Number(65535,65535);
  sealed class ModeButton:Button{
   protected override void OnPaint(PaintEventArgs e){
    e.Graphics.Clear(BackColor);
    TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle,ForeColor,BackColor);
   }
  }
  bool GbaEgg{get{return Eggs&&!DS&&!Cube;}}
  readonly NumericUpDown redrawMax=Number(255,0);
  readonly CheckBox existingEgg=new CheckBox();
  readonly TextBox eggPid=new TextBox();
  internal string NurseryPid;
  internal string NurseryParents;
  internal int NurserySteps=-1;
  bool walkingEgg;
  int walkDirection;
  bool CanWalkEgg{get{return GbaEgg&&!collecting&&NurseryPid==null&&NurseryParents!=null&&NurserySteps>=0&&NurserySteps!=1;}}
  // National species order: base species, gender ratio, egg groups.
  static readonly Lazy<int[][]> Breeding=new Lazy<int[][]>(()=>Array.ConvertAll(
   File.ReadAllLines(Resource(@"assets\gen3\breeding.txt")),line=>Array.ConvertAll(line.Split(),int.Parse)));
  bool ReadParents(){
   var words=(NurseryParents??"").Split();
   uint[] v=new uint[10];
   if(words.Length!=11)return false;
   for(int i=0;i<10;i++)if(!uint.TryParse(words[i+1],out v[i]))return false;
   int a=Array.IndexOf(internalId,(int)v[0]),b=Array.IndexOf(internalId,(int)v[5]);
   if(a<1||b<1)return false;
   var x=Breeding.Value[a-1];var y=Breeding.Value[b-1];
   bool femaleA=x[1]==254||x[1]!=255&&(v[1]&255)<x[1];
   bool femaleB=y[1]==254||y[1]!=255&&(v[6]&255)<y[1];
   bool ditto=a==132||b==132;
   bool groups=x[2]==y[2]||x[2]==y[3]||x[3]==y[2]||x[3]==y[3];
   if(x[2]==15||y[2]==15||a==132&&b==132||!ditto&&(!groups||femaleA==femaleB||x[1]==255||y[1]==255))return false;
   int child=(ditto?a!=132:femaleA)?x[0]:y[0];
   if(child==298&&v[3]!=220&&v[8]!=220)child=183;
   if(child==360&&v[3]!=221&&v[8]!=221)child=202;
   if(child==32)child=29;
   if(child==313)child=314;
   species.SelectedIndex=dex.IndexOf((uint)child);
   compatibility.SelectedIndex=(a==b?1:0)+(v[2]!=v[7]?1:0);
   int donor=(ditto?a==132:femaleA)?0:5;
   stone.SelectedIndex=emerald&&v[donor+3]==195?(int)(v[donor+1]%25)+1:0;
   for(int j=0;j<2;j++)for(int i=0;i<6;i++)
    parents[j,powerOrder[i]].Value=(v[j*5+4]>>(5*i))&31;
   return true;
  }
  internal uint? NurseryTimer;
  void SetupEggFilters(){
   summary.SetBounds(310,430,372,26);
   summary.TextAlign=ContentAlignment.MiddleRight;
   existingEgg.Text=emerald?UI.T("使用已有蛋 PID","Use egg PID"):UI.T("使用 PID 低 16 位","Use low PID");
   Put(this,existingEgg,16,428,165,28);Put(this,eggPid,185,428,118,28);
   existingEgg.CheckedChanged+=(o,e)=>{
    if(Working)return;
    if(existingEgg.Checked&&NurseryPid!=null)eggPid.Text=NurseryPid;
    SetMode(existingEgg.Checked);EnableEggFields();
   };
   eggPid.MaxLength=emerald?8:4;eggPid.CharacterCasing=CharacterCasing.Upper;
   if(emerald){
    int col=table.Columns.Add("redraw",UI.T("查看图鉴","Redraw"));
    table.Columns[col].DisplayIndex=1;table.Columns[col].Width=94;
    table.Columns[col].SortMode=DataGridViewColumnSortMode.Programmatic;
   }
   table.CellFormatting+=(o,e)=>{
    if(e.ColumnIndex<4||e.ColumnIndex>9||order==null||e.RowIndex<0||e.RowIndex>=order.Length)return;
    uint source=data[order[e.RowIndex]+8]>>(2*(e.ColumnIndex-4))&3;
    if(source!=0)e.CellStyle.ForeColor=source==1?Color.RoyalBlue:Color.Firebrick;
   };
   table.CellToolTipTextNeeded+=(o,e)=>{
    if(e.ColumnIndex<4||e.ColumnIndex>9||order==null||e.RowIndex<0||e.RowIndex>=order.Length)return;
    uint source=data[order[e.RowIndex]+8]>>(2*(e.ColumnIndex-4))&3;
    e.ToolTipText=source==0?UI.T("随机","Random"):source==1?UI.T("遗传自父母A","Inherited from Parent A"):UI.T("遗传自父母B","Inherited from Parent B");
   };
   EnableEggFields();
  }
  void EnableEggFields(){
   bool h=!existingEgg.Checked;
   eggPid.Enabled=!h;
   pickupSeed.Enabled=!emerald;first.Enabled=count.Enabled=compatibility.Enabled=h;seed.Enabled=h&&!emerald;
   calibration.Enabled=redraw.Enabled=redrawMax.Enabled=stone.Enabled=h&&emerald;
   held.Enabled=h;take.Enabled=true;
  }
  void ModeBar(Button forward,Button back,Button fill){
   forward.Text=UI.T("生成器","Generator");back.Text=UI.T("检索器","Searcher");
   foreach(Control c in Controls)c.Top+=40;
   table.Height-=40;
   Put(this,forward,16,6,102,32);Put(this,back,118,6,102,32);Put(this,fill,532,6,150,32);
  }
  static void PaintModeBar(Button forward,Button back,Button fill,bool search){
   foreach(var b in new[]{forward,back,fill}){
    b.FlatStyle=FlatStyle.Flat;b.Cursor=Cursors.Hand;
    b.FlatAppearance.BorderSize=0;
    bool on=b==(search?back:forward);
    b.BackColor=on?UI.Primary:Color.FromArgb(236,240,244);b.ForeColor=on?Color.White:UI.Primary;
   }
  }
  void RememberMode(bool search){
     var saved=new WildResults{clock=dsClock,buttons=dsButtons,rows=data,parameters=query,indices=order,trainer=identity,shinyPlan=wildShinyPlan,
      rangeFirst=first.Value,rangeCount=count.Value,machineFrame=johtoFrame4,
      selected=table.CurrentCell==null?-1:table.CurrentCell.RowIndex,scroll=table.FirstDisplayedScrollingRowIndex,column=-1,text=summary.Text};
     foreach(DataGridViewColumn c in table.Columns)if(c.HeaderCell.SortGlyphDirection!=SortOrder.None){saved.column=c.Index;saved.sort=c.HeaderCell.SortGlyphDirection;}
     previousWild[search?1:0]=saved;
  }
  void RestoreMode(bool search,int col){
    var prior=previousWild[search?1:0];
    previousWild[search?1:0]=null;
    if(johtoFrame4!=null&&search)ApplyJohtoRange4();
    if(prior!=null&&prior.machineFrame!=johtoFrame4)prior=null;
    if(johtoFrame4.HasValue&&prior!=null){
     first.Value=prior.rangeFirst;count.Value=prior.rangeCount;
    }
    if(prior!=null&&prior.indices!=null){
     if(!Cube&&Five&&!search){dsClock=prior.clock;dsButtons=prior.buttons;}
     data=prior.rows;query=prior.parameters;order=prior.indices;identity=prior.trainer;wildShinyPlan=prior.shinyPlan;
     table.RowCount=order.Length;
     if(prior.selected>=0&&prior.selected<order.Length)table.CurrentCell=table[search?col:0,prior.selected];
     if(prior.scroll>=0&&prior.scroll<order.Length)table.FirstDisplayedScrollingRowIndex=prior.scroll;
     if(prior.column>=0)table.Columns[prior.column].HeaderCell.SortGlyphDirection=prior.sort;
     summary.Text=prior.text;
    }
  }
  // Low 16 bits are Hidden Power types. Zero in either upper byte means Any.
  uint PackedFilters(){
   return ((uint)power.Mask&65535u)|((uint)cubeGender.SelectedIndex<<16)|((uint)abilitySlot.SelectedIndex<<24);
  }
#if NDS_LAB
  Action<bool> labChangeMode;
#endif
  void SetupWildModes(){
   var forward=new ModeButton();
   var back=new ModeButton();
   bool rs=rtc!=null;
   if(rs&&!emerald)seed.DoubleClick+=(o,e)=>{syncedWild=true;pilot.UseRsSeed(this,seed);};
   var fill=new Button{Text=rs?UI.T("选择初始 Seed","Initial seed"):UI.T("带入生成器","Use in generator")};
   if(GbaWild)wildFill=fill;
   ModeBar(forward,back,fill);
   if(GbaWild&&emerald){
    wildPainting.CheckedChanged+=(o,e)=>{
     if(Working||pilot.seedSearch!=null)return;
     if(reverse){SelectTarget();return;}
     if(!wildPainting.Checked&&wildSearchTarget&&Selected>=0){
      int j=Selected;
      if(rtc.Visible)rtc.Dismiss();
      UseLiveWildTarget(AdvanceSeed(query[4],data[j]),(int)data[j+8]);
     }
    };
   }
   var delay=new Label{Text=UI.T("Delay 范围","Delay range"),TextAlign=ContentAlignment.MiddleLeft};
   Put(this,delay,232,6,105,30);Put(this,delayMin,338,8,85,28);Put(this,delayMax,430,8,85,28);
   delayMin.ValueChanged+=InvalidateRows;delayMax.ValueChanged+=InvalidateRows;
   int col=table.Columns.Add("origin","Seed");
   table.Columns[col].Width=103;table.Columns[col].SortMode=DataGridViewColumnSortMode.Programmatic;
   table.Columns[col].DisplayIndex=0;
   if(DsStatic){
    if(Five){
     int time=table.Columns.Add("bootTime",UI.T("启动时间","Boot time"));
     table.Columns[time].Width=177;table.Columns[time].DisplayIndex=0;
     table.Columns[time].SortMode=DataGridViewColumnSortMode.Programmatic;
     table.Columns[col].Width=166;first.Value=0;count.Value=100;
     SetupBootDates();
     int keyCol=table.Columns.Add("bootKeys",UI.T("Buttons","Buttons"));
     table.Columns[keyCol].Width=112;table.Columns[keyCol].DisplayIndex=1;
     table.Columns[keyCol].SortMode=DataGridViewColumnSortMode.Programmatic;
     table.Columns[10].DisplayIndex=3;
     pidFirst=new CheckBox{Text=UI.T("先选 PID","Plan PID first"),Checked=!plannedTrainer.HasValue&&!ds.Ready};
     Put(this,pidFirst,16,seed.Top,124,seed.Height);
     int saves=table.Columns.Add("saves",UI.T("过帧","Advances"));
     table.Columns[saves].SortMode=DataGridViewColumnSortMode.Programmatic;
     table.Columns[saves].Width=82;table.Columns[saves].DisplayIndex=1;
     table.Columns[saves].Visible=false;
     pidFirst.BringToFront();
     terrain.SelectedIndexChanged+=(o,e)=>{pidFirst.Enabled=Starter5;pidFirst.Visible=reverse&&Starter5;};
     pidFirst.CheckedChanged+=(o,e)=>{if(pidFirst.Checked&&shiny.SelectedIndex==4)shiny.SelectedIndex=3;};
     shiny.SelectedIndexChanged+=(o,e)=>{if(shiny.SelectedIndex==4)pidFirst.Checked=false;};
     Disposed+=(o,e)=>cancelBoot=true;
    }
    if(!Five){
     delayMin.Value=600;delayMax.Value=2000;
     Disposed+=(o,e)=>cancelBoot=true;
     table.Columns[10].DisplayIndex=2;
     table.Columns[1].DisplayIndex=11;
     table.SizeChanged+=(o,e)=>FitStatic4();
     Shown+=(o,e)=>FitStatic4();

    }
    ButtonAt(this,dsProfile,UI.T("检索设置","Settings"),224,5,116,EditDsProfile);
    if(!Five){
     count.Value=1000;
     if(version>=3){
      Put(this,johtoMode4,read.Left,first.Top,read.Width,first.Height);
      johtoMode4.Items.AddRange(new object[]{UI.T("不过帧","No advances"),UI.T("过帧","Advance")});
      johtoMode4.SelectedIndex=0;
      johtoMode4.Visible=false;
      johtoMode4.SelectedIndexChanged+=(o,e)=>{
       if(!reverse||!johtoFrame4.HasValue)return;
       ApplyJohtoRange4();
       ClearResults();
      };
     }
     SelectJohtoRange4();
     species.SelectedIndexChanged+=(o,e)=>SelectJohtoRange4();
     dsProfile.Text="TID/SID";dsProfile.SetBounds(228,6,104,32);
     delay.Text=UI.T("Delay","Delay");delay.Left=339;delay.Width=48;
     delayMin.Left=387;delayMin.Width=66;delayMax.Left=459;delayMax.Width=66;
    }
   }
   if(GbaWild){
    int m=table.Columns.Add("method",UI.T("生成方式","Method"));
    table.Columns[m].Width=74;table.Columns[m].DisplayIndex=3;
    table.Columns[m].SortMode=DataGridViewColumnSortMode.Programmatic;
   }
   var dates=new Panel();
   if(DsStatic&&Five){
    Put(this,dates,149,seed.Top-25,396,56);
    Put(this,autoSave,228,seed.Top,220,seed.Height);
    autoSave.CheckedChanged+=(o,e)=>RefreshDs();
    Caption(dates,UI.T("开始日期","Start date"),0,0,188);
    Caption(dates,UI.T("结束日期","End date"),198,0,90);
    infiniteSearch=new CheckBox{Text=UI.T("无限搜索","Unlimited"),TextAlign=ContentAlignment.MiddleLeft};
    Put(dates,infiniteSearch,297,0,99,24);
    infiniteSearch.CheckedChanged+=(o,e)=>bootTo.Enabled=!infiniteSearch.Checked;
    Put(dates,bootFrom,0,25,188,29);Put(dates,bootTo,198,25,198,29);
   }else dates.Dispose();
   Action<bool> change=search=>{
    if(Working)return;
    if(reverse!=search){
     RememberMode(reverse);
     if(DsStatic&&!Five)SwitchFrameRange4(search);
    }
    wildShinyPlan=0;ClearResults();reverse=search;wildSearchTarget=false;
    if(GbaWild&&rtc!=null)rail.ShowSeedStep(search&&WildSeedChoice);
    if(DS&&search){dsClock=null;if(!Five)ClearContinue4();}
    if(Five&&!search){dsClock=null;dsButtons=0;}
    PaintModeBar(forward,back,fill,reverse);
    if(!search)guide.Text=DsStatic?UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm."):UI.T("请停在触发遇敌前\n选择按键，然后点击自动确认","Stop before the encounter.\nChoose a key and confirm.");
    leadHistory.Visible=GbaWild&&!search;
    fill.Visible=table.Columns[col].Visible=search;
    if(GbaWild)LayoutSteps();
    table.Columns[0].Visible=DS||!search;
    seed.Enabled=!search;first.Enabled=count.Enabled=DS||!search;
    lookup.Visible=!DS||!search;
    if(chainButton!=null)chainButton.Visible=!search;
    delay.Visible=delayMin.Visible=delayMax.Visible=DS&&!Five&&search;
    if(DsStatic&&!Five){ShowSeed4();FitStatic4();}
    if(DsStatic&&Five){
     dates.Visible=table.Columns[18].Visible=table.Columns[17].Visible=search;
     pidFirst.Visible=search&&Starter5;
     seed.Visible=!search;
     foreach(Control c in Controls)if(c is Label&&c.Text==seed.AccessibleName)c.Visible=!search;
    }
    generate.Text=search?UI.T("检索","Search"):UI.T("生成","Generate");
    read.Visible=!search;
    RestoreMode(search,col);
    SelectTarget();
   };
   forward.Click+=(o,e)=>{if(reverse)change(false);};back.Click+=(o,e)=>{if(!reverse)change(true);};
#if NDS_LAB
   labChangeMode=change;
#endif
   if(rs)chooseWildRtc=()=>UseSearchResult(change);
   fill.Click+=(o,e)=>UseSearchResult(change);
   table.CellDoubleClick+=(o,e)=>{if(e.RowIndex<0)return;if(reverse)UseSearchResult(change);else if(GbaWild)PlanWildIds();};
   if(DS){
    if(Five){useBootResult=()=>UseSearchResult(change);showDsSearch=()=>change(true);}
    var menu=new ContextMenuStrip();
    if(!Five){
     Action chooseTime=()=>{
      if(!reverse||Selected<0||Working||searchingBoot)return;
      uint selectedSeed=data[Selected+6];
      using(var win=new SeedTimeWindow(selectedSeed,SeedYear4(selectedSeed),(at,frames)=>{
      UseSearchResult(change);
      if(!reverse)PlanContinue4(selectedSeed,at,frames);
      }))win.ShowDialog(this);
     };
     var searchTime=menu.Items.Add(UI.SeedTimeName,null,(o,e)=>chooseTime());
     menu.Opening+=(o,e)=>searchTime.Visible=reverse;
     if(DsStatic)ButtonAt(this,staticTime4,UI.SeedTimeName,seed.Left,seed.Top-4,seed.Width,chooseTime);
    }
    if(DsStatic){
     var ids=menu.Items.Add(UI.T("用 PID 检索 TID/SID","Find IDs for PID"),null,(o,e)=>PlanStarterIds());
     if(Five)menu.Opening+=(o,e)=>ids.Visible=query!=null&&query[2]==0;
     else{
      var all=menu.Items.Add("",null,(o,e)=>PlanStarterIds(true));
      menu.Opening+=(o,e)=>{
       bool available=reverse&&Selected>=0&&query!=null&&query[2]==0;
       ids.Visible=available;all.Visible=false;
       if(!available)return;
       ids.Text=UI.T("用所选 PID 检索 TID/SID","Find IDs for selected PID")+" ("+data[Selected+1].ToString("X8")+")";
       int unique=StarterPids().Count;
       all.Text=UI.T("用全部 PID 检索 TID/SID","Find IDs for all PIDs")+" ("+unique.ToString("N0")+")";
       all.Visible=unique>1;
      };
     }
    }
    var transfer=menu.Items.Add(UI.T("带入生成器","Use in generator"),null,(o,e)=>UseSearchResult(change));
    int actions=menu.Items.Count;
    menu.Opening+=(o,e)=>{
     transfer.Visible=reverse;
     for(int i=0;i<actions;i++)menu.Items[i].Enabled=reverse&&Selected>=0&&!Working;
    };
    table.CellMouseDown+=(o,e)=>{if(reverse&&e.Button==MouseButtons.Right&&e.RowIndex>=0&&e.ColumnIndex>=0)table.CurrentCell=table[e.ColumnIndex,e.RowIndex];};
    table.ContextMenuStrip=menu;
   }
   change(DsStatic&&ds.Child==null);
  }
  void FitStatic4(){
   if(!DsStatic||Five||table.Columns.Count<16)return;
   // Keep the full IV block together before the horizontally scrollable details.
   int width=table.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-3;
   if(width<300)return;
   int[] cols={15,0,10,2,3,4,5,6,7,8,9};
   int[] weights={86,60,86,72,58,43,48,48,48,48,48};
   int total=0;
   for(int i=0;i<cols.Length;i++)if(table.Columns[cols[i]].Visible)total+=weights[i];
   int unit=width;
   foreach(int detail in new[]{1,11,12,13,14}){
    int next=unit-table.Columns[detail].Width;
    if(next<total*Font.Height/16.0)break;
    unit=next;
   }
   int used=0;
   for(int i=0;i<cols.Length;i++){
    var c=table.Columns[cols[i]];
    if(!c.Visible)continue;
    int w=i==cols.Length-1?unit-used:unit*weights[i]/total;
    c.Width=Math.Max(25,w);used+=w;
   }
  }
  void ShowSeed4(){
   bool show=reverse;
   johtoMode4.Visible=show&&version>=3&&johtoFrame4.HasValue;
   staticTime4.Visible=show;
   seed.Visible=!show;
   foreach(Control c in Controls)if(c is Label&&c.Text==seed.AccessibleName)c.Visible=!show;
  }
  void UseLiveWildTarget(uint goal,int selectedMethod){
   uint boot=pilot.CurrentSearchOrigin(goal);
   syncedWild=true;wildSearchTarget=false;method.SelectedIndex=selectedMethod;
   seed.Text=boot.ToString("X8");first.Value=idDistance(boot,goal);count.Value=1;Generate();
   if(Connected&&Selected>=0)status.Text=UI.T("距当前 ","Remaining ")+idDistance(LiveSeed,goal).ToString("N0")+UI.T(" 帧"," advances");
  }
  void UseSearchResult(Action<bool> change){
   int j=Selected;if(j<0||!reverse||PlanWildIds())return;
   if(DsStatic&&Five){
    ulong boot=bootSeeds[j/11];var when=bootTimes[j/11];
    uint pidStart=query[5],pidCount=query[6],iv=data[j+6],pid=data[j+1],advance=data[j];
    change(false);
    // Entering the seed normally invalidates both mode caches. Retain the
    // exact search that produced this roamer so a miss can lead back to it.
    var prior=Roam5?previousWild[1]:null;
    seed.Text=boot.ToString("X16");dsClock=when;dsButtons=bootButtons[j/11];first.Value=pidStart;count.Value=pidCount;pickup.Value=iv;pickupCount.Value=1;Generate();
    if(prior!=null)previousWild[1]=prior;
    if(order!=null)for(int i=0;i<order.Length;i++)if(data[order[i]]==advance&&data[order[i]+1]==pid){table.CurrentCell=table[0,i];return;}
    dsClock=null;dsButtons=0;ClearResults();summary.Text=UI.T("目标已变化，请重新检索","Target changed. Search again.");
    return;
   }
   uint origin=data[j+6],frame=data[j];
   if(GbaWild&&emerald&&!PaintWild){
    int selectedMethod=(int)data[j+8];
    change(false);UseLiveWildTarget(AdvanceSeed(origin,frame),selectedMethod);
    return;
   }
   if(rtc!=null){
    int selectedMethod=(int)data[j+8];
    pilot.ChooseRs(this,emerald?AdvanceSeed(origin,frame):origin,false,(boot,n)=>{
     change(false);syncedWild=true;method.SelectedIndex=selectedMethod;
     seed.Text=boot.ToString("X8");first.Value=n;count.Value=1;wildSearchTarget=true;GenerateRows(false);
    });
    return;
   }
   if(GbaWild)method.SelectedIndex=(int)data[j+8];
   change(false);seed.Text=origin.ToString("X8");first.Value=frame;count.Value=1;Generate();
  }
  bool CheckWildRange(uint[] q){
   long combinations=1;
   for(int i=0;i<6;i++){
    if(q[14+i]>q[20+i]){summary.Text=UI.T("个体值下限不能超过上限","Invalid IV range");return false;}
    if(IVRequirement(perfect)==6){
     if(q[20+i]<31){summary.Text=UI.T("6V 与个体值上限冲突","6V conflicts with IV limits");return false;}
     q[14+i]=31;
    }
    combinations*=q[20+i]-q[14+i]+1;
   }
   if(DS&&delayMin.Value>delayMax.Value){summary.Text=UI.T("请检查 Delay 范围","Invalid delay range");return false;}
   if(CubeSearch||GbaWild)return true;
   if(DsStatic&&!Five)return true; // SearchStatic4 bounds each batch.
   if(combinations>65536||DS&&combinations*q[6]>2000000){
    summary.Text=UI.T("请缩小个体值或帧范围","Narrow the IV or frame range");return false;
   }
   return true;
  }
  bool SyncWildSeed(){
   syncedWild=true;
   uint advances=CurrentAdvance();
   seed.Text=pilot.GbaOrigin.ToString("X8");
   first.Value=advances;return true;
  }
  static void ShiftEggRange(NumericUpDown min,NumericUpDown max,decimal start){
   decimal width=Math.Max(0,max.Value-min.Value);
   min.Value=start%4294967296m;
   max.Value=Math.Min(max.Maximum,min.Value+width);
  }
  void ReadBatteryEgg(){
   NurseryParents=pilot.savedParents;NurseryPid=pilot.savedEgg;
   NurseryTimer=null;NurserySteps=pilot.savedSteps;
   if(!ReadParents()){
    existingEgg.Checked=false;eggPid.Clear();SetMode(false);
    summary.Text=NurseryParents==null?UI.T("存档中未读到两只寄放宝可梦","No pair in save"):UI.T("亲代组合不兼容","Incompatible parents");
    return;
   }
   existingEgg.Checked=NurseryPid!=null;
   eggPid.Text=NurseryPid??"";
   SetMode(existingEgg.Checked);
   summary.Text=UI.T("已从存档读取父母A、父母B","Parents loaded from save");
  }
  async void ReadSeed(){
   if(GbaEgg&&!pilot.NativeRunning&&!Working){
    pilot.LoadBattery();ClearResults();ReadBatteryEgg();RefreshGame();return;
   }
   if(!DS&&Connected){
    if(Working)return;
    bool ready=Cube?await PauseForRead(this,cube.Directory,PollCube):await pilot.ReadGbaFrame(this);
    if(!ready||Working||!Connected)return;
   }
   if(GbaEgg&&Connected)pilot.SyncNursery(this);
   ReadNurseryOrSeed(false);
  }
  void ReadNurseryOrSeed(bool afterWalk){
   if(DS){ReadDsSeed();return;}
   if(!Connected)return;
   if(GbaEgg){
    if(!ReadParents()){ClearResults();summary.Text=String.IsNullOrEmpty(NurseryParents)?
     UI.T("未读到两只宝可梦，请检查寄放状态","Check both daycare slots"):
     UI.T("亲代组合不兼容","Incompatible parents");return;}
    existingEgg.Checked=!String.IsNullOrEmpty(NurseryPid);
    if(collecting!=existingEgg.Checked)SetMode(existingEgg.Checked);
   }
   if(GbaWild){if(!SyncWildSeed())return;}
   else if(Eggs&&emerald){
    var n=pilot.data[0];uint f=0;
    unchecked{
     uint m=0x41c64e6d,b=0x6073,x=0;
     for(int i=0;i<32;i++){
      if(((x^n)&(1u<<i))!=0){x=x*m+b;f|=1u<<i;}
      b*=m+1;m*=m;
     }
    }
    if(!existingEgg.Checked){
     ShiftEggRange(first,count,f+(afterWalk?600m:0m)+220*redrawMax.Value);
     if(NurseryTimer.HasValue){
      long delta=(long)f-NurseryTimer.Value+1;
      if(delta<0||delta>255){summary.Text=UI.T("请手动核对校准值","Check calibration manually");return;}
      calibration.Value=delta;
     }
    }
    // Emerald pickup is timed from the next soft reset. Keep the user's range.
    // Only sync to this session when explicitly reading an already held egg.
    if(existingEgg.Checked)ShiftEggRange(pickup,pickupCount,f+1000m+offset.Value);
   }else{
    if(GbaEgg){
     string boot=pilot.GbaOrigin.ToString("X8");
     if(existingEgg.Checked){
      pickupSeed.Text=boot;
      ShiftEggRange(pickup,pickupCount,(decimal)pilot.GbaAdvances+1000m+offset.Value);
     }else{
      bool independent=afterWalk&&!String.Equals(seed.Text,pickupSeed.Text,StringComparison.OrdinalIgnoreCase);
      seed.Text=boot;
      ShiftEggRange(first,count,(decimal)pilot.GbaAdvances+(afterWalk?600:0));
      if(!independent){
       pickupSeed.Text=boot;
       ShiftEggRange(pickup,pickupCount,count.Value+1000m);
      }
     }
    }else{
     if(Cube&&!Spot&&ReadPlannedCube())return;
     seed.Text=LiveSeed.ToString("X8");first.Value=0;
     if(Spot)return;
    }
   }
   if(GbaEgg&&existingEgg.Checked){
    if(String.IsNullOrEmpty(NurseryPid)){summary.Text=UI.T("培育屋还没有蛋","No egg at the daycare");return;}
    eggPid.Text=NurseryPid;
   }
   if(CanWalkEgg){
    ClearResults();summary.Text=UI.T("已读取父母A、父母B","Parents loaded");RefreshGame();return;
   }
   GenerateRows(afterWalk);
  }
  // Inclusive 0..uint.MaxValue contains 2^32 frames. Keep lengths wide
  // until the native call, whose limits apply to one batch only.
  async System.Threading.Tasks.Task<int> SearchEggs(uint[] args,uint[] output,int size){
   long heldFrames=args[6]==0?1L<<32:args[6],pickupFrames=args[41]==0?1L<<32:args[41];
   long redraws=1L+args[13]-args[43];
   long heldBatch=Math.Min(100000,Math.Max(1,20000000/(redraws*Math.Min(pickupFrames,100000))));
   int found=0;
   var chunk=(uint[])args.Clone();
   var buffer=new uint[output.Length];
   var disabled=new List<Control>();
   wildScanning=true;stopWildScan=false;
   foreach(Control c in Controls)if(c.Enabled&&c!=generate&&!(c is Label)&&c!=table){disabled.Add(c);c.Enabled=false;}
   Steps.Enabled=false;generate.Text=UI.T("取消","Cancel");
   try{
    for(long h=0;h<heldFrames;h+=heldBatch){
     chunk[5]=args[5]+(uint)h;chunk[6]=(uint)Math.Min(heldBatch,heldFrames-h);
     for(long k=0;k<pickupFrames;k+=100000){
      chunk[40]=args[40]+(uint)k;chunk[41]=(uint)Math.Min(100000,pickupFrames-k);
      summary.Text=((h+chunk[6]*(double)k/pickupFrames)/heldFrames).ToString("P1");
      int n=await System.Threading.Tasks.Task.Run(()=>GenerateEncounters(chunk,chunk.Length,buffer,size-found));
      if(IsDisposed||stopWildScan)return -4;
      if(n<0)return n;
      Array.Copy(buffer,0,output,found*10,n*10);found+=n;
      if(found==size)return found;
     }
    }
    return found;
   }finally{
    wildScanning=false;
    if(!IsDisposed){
     foreach(Control c in disabled)c.Enabled=true;
     Steps.Enabled=true;generate.Text=UI.T("生成","Generate");RefreshGame();
    }
   }
  }
  async System.Threading.Tasks.Task<int> SearchWild(uint[] args,uint[] output,int size){
   summary.Text=GbaEgg?UI.T("正在生成","Generating"):UI.T("正在反查 Seed","Searching seeds");
   Enabled=false;
   try{
    return await System.Threading.Tasks.Task.Run(()=>DS?dsGenerate(args,args.Length,output,size):GenerateEncounters(args,args.Length,output,size));
   }finally{if(!IsDisposed)Enabled=true;}
  }
  bool wildScanning,stopWildScan;
  static async System.Threading.Tasks.Task ScanWildIvs(uint[] q,Func<bool> cancelled,Action<uint[],int,uint,long,long> batch){
   var pending=new Stack<uint[]>();
   var methods=methodSets[q[11]];
   for(int i=methods.Length-1;i>=0;i--){
    var part=(uint[])q.Clone();part[11]=methods[i];pending.Push(part);
   }
   long total=methods.Length,done=0;
   for(int i=0;i<6;i++)total*=q[20+i]-q[14+i]+1;
   var buffer=new uint[1000000];
   while(pending.Count!=0&&!cancelled()){
    var part=pending.Pop();
    long combinations=1;int axis=-1;
    for(int i=0;i<6;i++){
     combinations*=part[20+i]-part[14+i]+1;
     if(axis<0&&part[20+i]>part[14+i])axis=i;
    }
    if(combinations<=16384){
     int size=await System.Threading.Tasks.Task.Run(()=>GenerateEncounters(part,part.Length,buffer,buffer.Length/10));
     if(size>=0){
      done+=combinations;batch(buffer,size,part[11],done,total);continue;
     }
     if(size!=-2||axis<0)throw new InvalidOperationException(UI.T("检索失败","Search failed"));
    }
    // Split the first varying IV to preserve PF order. Retry overflowing batches in full.
    uint mid=(part[14+axis]+part[20+axis])/2;
    var high=(uint[])part.Clone();high[14+axis]=mid+1;part[20+axis]=mid;
    pending.Push(high);pending.Push(part);
   }
  }
  async System.Threading.Tasks.Task SearchGbaWild(uint[] q){
   int mask=IVRequirement(perfect),form=EvolutionFilter;
   bool nonShiny=shiny.SelectedIndex==4;
   var rows=new List<uint>();var disabled=new List<Control>();
   int nextPrompt=1000000;
   wildScanning=true;stopWildScan=false;
   foreach(Control c in Controls)if(c.Enabled&&c!=generate&&!(c is Label)&&c!=table){disabled.Add(c);c.Enabled=false;}
   generate.Text=UI.T("取消","Cancel");summary.Text="0%";status.Text="";
   try{
    await ScanWildIvs(q,()=>stopWildScan||IsDisposed||!Visible,(buffer,size,m,done,total)=>{
     if(IsDisposed)return;
     for(int k=0;k<size*10;k+=10){
      if(!MatchesEvolution(buffer[k+1],form)||nonShiny&&ShinyType(buffer[k+1],q[7])!=0||mask!=0&&!EnoughPerfect(Values(buffer[k+5]),mask))continue;
      buffer[k+8]=m;
      for(int r=0;r<10;r++)rows.Add(buffer[k+r]);
     }
     summary.Text=String.Format("{0:0.00}%  {1:N0}",100.0*done/total,rows.Count/10);
     if(!stopWildScan&&Visible&&done<total&&rows.Count/10>=nextPrompt){
      nextPrompt+=1000000;
      stopWildScan=MessageBox.Show(this,UI.T("结果较多，继续检索会占用更多内存。是否继续？","Many results. Continue using more memory?"),summary.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes;
     }
    });
   }catch(Exception error){if(!IsDisposed)summary.Text=error.Message;return;}
   finally{
    wildScanning=false;
    if(!IsDisposed){foreach(Control c in disabled)c.Enabled=true;generate.Text=UI.T("检索","Search");}
   }
   if(IsDisposed||!Visible)return;
   data=rows.ToArray();order=new int[data.Length/10];
   for(int i=0;i<order.Length;i++)order[i]=10*i;
   if(q[11]>=3)Array.Sort(order,(a,b)=>{
    int cmp=data[a+6].CompareTo(data[b+6]);return cmp==0?data[a+8].CompareTo(data[b+8]):cmp;
   });
   table.RowCount=order.Length;
   summary.Text=(stopWildScan?UI.T("已取消 ","Canceled "):"")+order.Length.ToString("N0")+UI.T(" 条"," results");
   SelectTarget();
  }
  void Generate(){if(wildScanning){stopWildScan=true;return;}wildSearchTarget=false;GenerateRows(false);}
  async void GenerateRows(bool afterWalk,uint? focusPickup=null,string pickupMessage=null,bool verified=false){
   if(cubeScanning){stopCubeScan=true;return;}
   if(DS){GenerateDs();return;}
   ClearResults();
   if(species.SelectedIndex<0||!Cube&&!Eggs&&place.SelectedIndex<0){summary.Text=UI.T("此版本没有对应地点","No areas available");return;}
   identity=Spot?CubeTrainer:Cube?(CubeTrainer??0u):pilot.StaticTrainer;
   wildShinyPlan=GbaWild&&!identity.HasValue&&shiny.SelectedIndex>0&&shiny.SelectedIndex<4?shiny.SelectedIndex:0;
   if(!identity.HasValue&&shiny.SelectedIndex>0&&wildShinyPlan==0){summary.Text=UI.T("需要先读取训练家 ID","Read trainer IDs first");return;}
   var q=query=new uint[45];q[0]=version;q[1]=Eggs?1u:0;
   if(Spot){
    if(first.Value+count.Value>1000000001m||pickup.Value+pickupCount.Value>1000000001m){
     summary.Text=UI.T("请检查帧范围","Check frame range");return;
    }
    q[1]=2;q[3]=(uint)place.SelectedIndex;q[40]=(uint)pickup.Value;q[41]=(uint)pickupCount.Value;
   }else if(Cube){q[2]=(uint)CubeCategory;q[3]=templates[species.SelectedIndex];}
   else if(!Eggs){q[2]=(uint)terrain.SelectedIndex;q[3]=(uint)place.SelectedIndex;q[26]=(uint)leadValue;}
   var hex=System.Globalization.NumberStyles.HexNumber;
   if(!CubeSearch&&!reverse&&!existingEgg.Checked&&!uint.TryParse(seed.Text,hex,null,out q[4])||!uint.TryParse(pickupSeed.Text,hex,null,out q[44])){
    summary.Text=UI.T("请检查 Seed","Invalid seed");return;
   }
   if(Cube)q[42]=(uint)cubeGender.SelectedIndex;
   q[5]=(uint)first.Value;q[6]=(uint)count.Value;q[7]=identity.GetValueOrDefault();
   q[8]=(uint)nature.Mask;q[9]=PackedFilters();q[10]=wildShinyPlan!=0?0u:(uint)shiny.SelectedIndex%4;
   q[11]=Cube?0:(uint)method.SelectedIndex+(Eggs&&!emerald?3u:0);q[12]=dex[species.SelectedIndex];q[13]=feebas.Checked?1u:0;
   for(int i=0;i<12;i++)q[14+i]=(uint)bounds[i/6,i%6].Value;
   if(Eggs){
    q[2]=existingEgg.Checked?2u:0u;
    // The UI shows absolute bounds, the native generator takes inclusive counts.
    if(!existingEgg.Checked&&count.Value<first.Value){summary.Text=UI.T("蛋生成帧最大值不能小于最小值","Held maximum is below minimum");return;}
    if(pickupCount.Value<pickup.Value){summary.Text=UI.T("蛋领取帧最大值不能小于最小值","Pickup maximum is below minimum");return;}
    if(!existingEgg.Checked)q[6]=unchecked((uint)(count.Value-first.Value)+1);
    if(existingEgg.Checked){
     if(!uint.TryParse(eggPid.Text,hex,null,out q[3])){summary.Text=UI.T("请读取游戏或输入蛋 PID","Read the game or enter the egg PID");return;}
     q[5]=0;q[6]=1;
    }
    for(int i=0;i<12;i++)q[26+i]=(uint)parents[i/6,i%6].Value;
    q[38]=new uint[]{20,50,70}[compatibility.SelectedIndex];q[39]=(uint)stone.SelectedIndex;
    q[40]=(uint)pickup.Value;q[41]=unchecked((uint)(pickupCount.Value-pickup.Value)+1);q[42]=(uint)calibration.Value;q[43]=(uint)redraw.Value;q[13]=(uint)redrawMax.Value;
    if(existingEgg.Checked)q[42]=q[43]=q[13]=0;
    if(!existingEgg.Checked&&IVRequirement(perfect)<=6)q[3]=(uint)IVRequirement(perfect);
   }
   if(Cube&&code.StartsWith("GC6")&&q[2]==1&&!CubeTrainer.HasValue){
    summary.Text=UI.T("请从记忆卡继续游戏，等待读取 TID/SID","Continue from the memory card and wait for TID/SID.");return;
   }
   if(CubeSearch){
    if(q[10]!=0&&((version==5&&q[2]==0&&(q[12]==196||q[12]==197))||(version==6&&q[2]==1))){
     summary.Text=UI.T("该宝可梦无法生成异色","This Pokémon cannot be shiny");
     status.Text=names[q[12]-1]+UI.T("无法生成异色，请更改筛选条件。"," cannot be shiny. Change the filter.");
     return;
    }
    if(!IsChannel&&!CubeTrainer.HasValue){summary.Text=UI.T("需要先读取 TID/SID","Read TID/SID first");return;}
    if(!CheckWildRange(q))return;
    q[1]=4;q[5]=0;q[6]=1;
    await SearchCubeRows(q);return;
   }
   if(reverse){if(!CheckWildRange(q))return;q[1]=3;q[5]=0;q[6]=100000;if(GbaWild){await SearchGbaWild(q);return;}}
   bool spotSearch=Spot&&(long)q[6]*q[41]>100000;
   int capacity=GbaEgg||spotSearch?100000:GbaWild?(int)Math.Min(q[6],100000u):(int)(q[6]*(Spot?q[41]:1));
   bool rewardSearch=Cube&&!Spot&&capacity>100000;
   if(spotSearch||rewardSearch||GbaWild&&(q[11]>=3||q[6]>100000)){
    Enabled=false;summary.Text=UI.T("正在生成","Generating");
    var chunk=(uint[])q.Clone();var buffer=new uint[1000000];var rows=new List<uint>();bool limited=false;
    try{
     int mask=IVRequirement(perfect),form=EvolutionFilter;bool nonShiny=shiny.SelectedIndex==4;
     await System.Threading.Tasks.Task.Run(()=>{
      // Keep complete encounter ranges together so each food frame stays in PF order.
      int batch=spotSearch?(int)(100000/q[41]):30000;
      for(long pos=0;pos<q[6];pos+=batch){
       chunk[5]=unchecked(q[5]+(uint)pos);chunk[6]=(uint)Math.Min(batch,q[6]-pos);
       int begin=rows.Count;
       foreach(uint m in methodSets[q[11]]){
        chunk[11]=m;
        int size=GenerateEncounters(chunk,chunk.Length,buffer,100000);
        if(size<0)throw new ArgumentException(size==-2?UI.T("结果过多，请缩小范围","Too many results"):UI.T("请检查帧范围","Check frame range"));
        for(int k=0;k<size*10;k+=10){
         if(!MatchesEvolution(buffer[k+1],form)||nonShiny&&(rewardSearch||spotSearch?(int)buffer[k+8]:ShinyType(buffer[k+1],q[7]))!=0||mask!=0&&!EnoughPerfect(Values(buffer[k+5]),mask))continue;
         if(!rewardSearch&&!spotSearch)buffer[k+8]=m;
         for(int r=0;r<10;r++)rows.Add(buffer[k+r]);
        }
       }
       if(q[11]>=3){
        int[] sorted=new int[(rows.Count-begin)/10];
        for(int k=0;k<sorted.Length;k++)sorted[k]=begin+10*k;
        Array.Sort(sorted,(a,b)=>{
         int cmp=rows[a].CompareTo(rows[b]);
         return cmp==0?rows[a+8].CompareTo(rows[b+8]):cmp;
        });
        var merged=new uint[rows.Count-begin];
        for(int k=0;k<sorted.Length;k++)rows.CopyTo(sorted[k],merged,k*10,10);
        rows.RemoveRange(begin,merged.Length);rows.AddRange(merged);
       }
       if(rows.Count>2000000){rows.RemoveRange(2000000,rows.Count-2000000);limited=true;break;}
      }
     });
    }catch(Exception error){summary.Text=error.Message;return;}
    finally{if(!IsDisposed)Enabled=true;}
    if(IsDisposed)return;
    data=rows.ToArray();order=new int[data.Length/10];
    for(int i=0;i<order.Length;i++)order[i]=10*i;
    table.RowCount=order.Length;summary.Text=limited?UI.T("仅显示前 200,000 条","First 200,000 only"):order.Length.ToString("N0")+UI.T(" 条"," results");SelectTarget();return;
   }
   data=new uint[capacity*10];
   int total=GbaEgg?await SearchEggs(q,data,capacity):reverse?await SearchWild(q,data,capacity):GenerateEncounters(q,q.Length,data,capacity);
   if(IsDisposed)return;
   if(GbaEgg&&total==-4){summary.Text=UI.T("已取消","Canceled");return;}
   if(GbaEgg&&total==-3){summary.Text=UI.T("请缩小帧范围或增加筛选条件","Narrow the range or add filters");return;}
   if(total==-2){summary.Text=UI.T("结果过多，请缩小范围","Too many results");return;}
   if(total<0){summary.Text=UI.T("请检查个体值上下限和帧范围","Check IV and frame ranges");return;}
   var matches=new List<int>(total);int evo=EvolutionFilter;
   for(int i=0;i<total*10;i+=10){
    if(!MatchesEvolution(data[i+1],evo))continue;
    if(shiny.SelectedIndex==4&&(Cube?data[i+8]!=0:ShinyType(data[i+1],q[7])!=0))continue;
    if(IVRequirement(perfect)!=0&&!EnoughPerfect(Values(data[i+5]),IVRequirement(perfect)))continue;
    if(GbaWild)data[i+8]=q[11];
    matches.Add(i);
   }
   if(GbaEgg){
    SetMode(existingEgg.Checked);
    table.Columns[0].Visible=!existingEgg.Checked;
    if(emerald)table.Columns[14].Visible=!existingEgg.Checked;
   }
   order=matches.ToArray();table.RowCount=order.Length;
   summary.Text=GbaEgg&&total==capacity?UI.T("已达 10 万条上限","100k limit reached"):order.Length.ToString("N0")+UI.T(" 条"," results");SelectTarget();
   if(focusPickup.HasValue){
    int index=Array.FindIndex(order,i=>data[i+6]==focusPickup.Value);
    if(index>=0)table.CurrentCell=table.Rows[index].Cells[1];
    status.Text=pickupMessage;
    rail.Index=(rtc==null?1:2)+(verified?1:0);
   }
   if(afterWalk&&Connected&&NurserySteps==1&&!Working){
    if(order.Length==0){status.Text=UI.T("剩 1 步，未找到符合筛选条件的蛋","One step left. No matching eggs.");return;}
    table.CurrentCell=table.Rows[0].Cells[0];
    direction.SelectedIndex=walkDirection;
    Submit(false,true);
   }
  }
  void PaintMode(object sender,EventArgs args){
   foreach(Button b in new[]{held,take}){
    bool active=(b==take)==collecting;
    b.BackColor=active?(b.Enabled?UI.Primary:Color.FromArgb(232,237,244)):Color.White;
    b.ForeColor=active&&b.Enabled?Color.White:Color.Black;
   }
  }
  string PickupMethod(int index){
   return index>=0&&index<method.Items.Count?method.Items[index].ToString():UI.T("未确定","Unknown");
  }
  string PickupMethods(int observed){
   int selected=(int)query[11]-(emerald?0:3);
   return UI.T("目标 ","Goal ")+PickupMethod(selected)+UI.T("  实测 ","  Actual ")+PickupMethod(observed);
  }
  bool restoringPickup;
  void RestorePickup(){
   if(Working||pilot.busy||pilot.PairBusy||pilot.starterActive)return;
   string file=Path.Combine(pilot.bridgeDir,"request");
   try{
    if(File.Exists(file))return;
    File.WriteAllText(file+".tmp","28 0 0 0 0",System.Text.Encoding.ASCII);
    File.Move(file+".tmp",file);
    restoringPickup=Working=true;status.Text=pilot.WaitForGame;
    foreach(Control c in Controls)if(!(c is Label))c.Enabled=false;
    held.Enabled=take.Enabled=offset.Enabled=false;RefreshGame();
   }catch(IOException ex){status.Text=ex.Message;}
  }
  string PickupAlternatives(int j){
   // Each permitted method must independently pass PF and the extra UI filters.
   uint[] q=(uint[])query.Clone(),row=new uint[10];
   q[2]=2;q[3]=emerald?data[j+1]:data[j+1]&65535u;
   q[5]=q[13]=q[42]=q[43]=0;q[6]=q[41]=1;q[40]=data[j+6];
   int[] options={-1,-1,-1,-1};
   for(int m=0;m<method.Items.Count&&m<4;m++){
    q[11]=(uint)(m+(emerald?0:3));
    Array.Clear(row,0,row.Length);
    if(GenerateEncounters(q,q.Length,row,1)!=1||row[1]!=data[j+1]||row[2]!=data[j+2])continue;
    int[] iv=Values(row[5]);
    if(IVRequirement(perfect)!=0&&!EnoughPerfect(iv,IVRequirement(perfect)))continue;
    int packed=0;
    for(int i=0;i<6;i++)packed|=iv[powerOrder[i]]<<(5*i);
    options[m]=packed;
   }
   return " "+String.Join(" ",options);
  }
  void FinishPickup(int actual,string message,bool verified){
   int j=Selected;
   bool change=j>=0&&actual>=0&&actual<method.Items.Count&&actual!=method.SelectedIndex;
   Complete(message);
   if(!change){if(verified)rail.Index=rtc==null?2:3;return;}
   uint frame=data[j+6],pid=data[j+1];
   method.SelectedIndex=actual;
   existingEgg.Checked=true;
   eggPid.Text=emerald?pid.ToString("X8"):(pid&65535).ToString("X4");
   GenerateRows(false,frame,message,verified);
  }
  string heldPause;
  bool RsPickupTarget{get{return GbaEgg&&version<2&&collecting&&Selected>=0&&query!=null;}}
  // Both frames are relative to the boot seed. Compare before subtracting
  // so a missed input cannot turn into a wait of almost a full RNG cycle.
  static bool NeedsPickupBoot(uint boot,uint wanted,uint now,uint target,uint delay){
   return boot!=wanted||now>=target||target-now<delay+2u;
  }
  bool PickupBot{
   get{return GbaEgg&&version>=3&&collecting&&Selected>=0&&query!=null&&query[44]<=65535&&Connected&&
    NurseryPid!=null&&NeedsPickupBoot(pilot.GbaOrigin,query[44],CurrentAdvance(),data[Selected+6],(uint)offset.Value);}
  }
  bool PickupRtc{
   get{
    if(!RsPickupTarget)return false;
    if(!pilot.NativeRunning)return true;
    return Connected&&NurseryPid!=null&&NeedsPickupBoot(pilot.GbaOrigin,query[44],CurrentAdvance(),data[Selected+6],(uint)offset.Value);
   }
  }
  string RsPickupHint(){
   if(!pilot.NativeRunning)return UI.T("从存档启动，读档后\n停在图示对话","Load your save.\nStop as shown.");
   if(PickupRtc)return pilot.GbaOrigin!=query[44]?
    UI.T("领取 Seed 不同\n先在老爷爷面前存档","Seed differs.\nSave by the man."):
    UI.T("已错过按键时机\n先在老爷爷面前存档","Too late to press.\nSave by the man.");
   return UI.T("队伍留一个空位\n停在图示，勿再按 A","Leave a slot.\nStop as shown.");
  }
  void OpenPickupRtc(){
   if(Selected<0||query==null)return;
   uint boot=query[44],input;
   if(boot>65535||!uint.TryParse(pickupSeed.Text,System.Globalization.NumberStyles.HexNumber,null,out input)||input!=boot){
    status.Text=UI.T("请检查领取 Seed 并重新生成","Check pickup seed and generate again.");return;
   }
   pilot.ChooseRs(this,boot,true,(origin,unused)=>{
    guide.Text=UI.T("读档后与老爷爷对话\n停在图示，勿再按 A","Load and talk to the man.\nStop at the line shown.");
    status.Text=PickupPrompt();rail.Index=2;RefreshGame();
   });
  }
  string PickupPrompt(){
   return pickupGuide!=null?UI.T("对话停在图中最后一句，留一个空位\n点击自动确认，自动过帧领蛋","Stop at the line shown. Leave a slot.\nClick Auto confirm to advance."):
    UI.T("停在领取前最后一句，留一个空位\n点击自动确认，自动过帧领蛋","Stop at the last line. Leave a slot.\nClick Auto confirm to advance.");
  }
  void SetMode(bool pickupMode){
   collecting=pickupMode;PaintMode(null,null);
   direction.Enabled=!collecting;direction.SelectedIndex=Eggs&&!collecting?1:0;
   guide.Text=!Eggs?UI.T("请停在触发遇敌前\n选择按键，然后点击自动确认","Stop before the encounter.\nChoose a key and confirm."):
    collecting?UI.T("请停在确认领取蛋的画面\n队伍中至少留一个空位","Wait at the egg prompt.\nLeave a free party slot."):
    UI.T("请停在最后一步前\n选好迈出下一步的方向","Stop one step before the roll.\nChoose a direction.");
   if(GbaEgg){
    scent.Image=collecting?pickupGuide:heldGuide;
    scent.Visible=scent.Image!=null;
    if(!collecting&&heldPause!=null){if(status.Text==heldPause)status.Text="";heldPause=null;}
    if(collecting&&emerald)guide.Text=UI.T("先在老爷爷面前存档，暂不领蛋\nCtrl+R 软复位，读档后尽快对话","Save by the Day-Care Man first.\nCtrl+R, load, then talk to him.");
    else if(collecting&&!emerald)guide.Text=UI.T("停在领取前最后一句，留一个空位\n换 Seed 前先在老爷爷面前存档","Stop at the last line. Leave a slot.\nSave by the man before reseeding.");
    else if(collecting&&pickupGuide!=null)guide.Text=UI.T("停在图中最后一句，队伍留一个空位\n然后点击自动确认","Wait at the line shown. Leave a slot.\nClick Auto confirm.");
    SelectTarget();LayoutSteps();
   }
   LoadOffset();
   if(GbaEgg)offsetLabel.Text=collecting||!emerald?UI.T("偏移值 (0 自动)","Offset (0 auto)"):UI.T("偏移值","Offset");
   if(GbaEgg&&collecting&&emerald&&!Working&&heldPause==null)status.Text=PickupPrompt();
   RefreshGame();
  }
  void LoadOffset(){
   if(DS&&direction.SelectedIndex<0)return;
   if(Cube&&species.SelectedIndex<0)return;
   string kind=Spot?"spot-"+place.SelectedIndex:DS?"ds-"+ds.Mode+"-"+terrain.SelectedIndex+"-"+(DsStatic?species.SelectedIndex:0):Cube?"cube-"+CubeCategory+"-"+templates[species.SelectedIndex]:Eggs?(collecting?"pickup":"held"):"wild-"+terrain.SelectedIndex;
   setting=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","offsets",
    code+"-"+(DS?ds.Revision:Cube?cube.Revision:pilot.romRevision)+"-"+kind+"-"+direction.SelectedIndex+".txt");
   reloading=true;int value=0;
   try{calibrated=File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out value)&&value>=0&&value<=10000;}
   catch(IOException){calibrated=false;}
   if((GbaWild||GbaEgg)&&(!calibrated||value==0)){
    calibrated=false;value=0;
    if(GbaWild&&direction.SelectedIndex==0){
     value=WildOffset(code,pilot.romRevision,terrain.SelectedIndex);
     // An inherited estimate still needs a probe on first use.
     calibrated=value>0&&code.EndsWith("J")&&pilot.romRevision==0;
    }
    if(GbaEgg){
     string dir=Path.GetDirectoryName(setting);
     if(!collecting&&Directory.Exists(dir))try{
      var files=Directory.GetFiles(dir,code+"-"+pilot.romRevision+"-held-*.txt");
      Array.Sort(files,(a,b)=>File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
      foreach(string file in files){
       int n;if(int.TryParse(File.ReadAllText(file),out n)&&n>0&&n<=10000){value=n;break;}
      }
     }catch(IOException){}
     if(value==0)value=EggOffset(code,collecting);
     calibrated=value>0;
    }
   }
   if(!calibrated&&Makuhita){calibrated=true;value=106;}
   if(!calibrated&&DsStatic&&direction.SelectedIndex==Trigger4){
    int measured;
    if(StaticOffsets.TryGetValue(code+"/"+StaticSceneKey(),out measured)){calibrated=true;value=measured;}
   }
   offset.Value=calibrated||GbaWild?value:0;reloading=false;
   status.Text=calibrated?"":DsStatic?UI.T("初始帧待校准","Initial advances unverified"):UI.T("偏移值待校准","Offset unverified");
  }
  void SaveOffset(object sender,EventArgs args){
   if(reloading)return;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,offset.Value.ToString());calibrated=true;
    status.Text="";
   }catch(IOException e){status.Text=e.Message;}
  }
  bool Connected{get{return DS?ds.Ready:Cube?cube.Ready:pilot.NativeRunning&&pilot.loaded&&pilot.staticPath==GamePath;}}
  void SelectTarget(){
   if(Working)return;
   if(rtc!=null&&rtc.Visible)rtc.Dismiss();
   int j=Selected;
   if(DsStatic&&Five&&table.Columns.Count>19){
    table.Columns[19].ToolTipText=BwStarter?UI.T("从初始 PID 帧算起，实际还需存档几次请看进游戏后的剩余帧数","From the initial PID frame. Check the remaining frames in game before saving."):
     UI.T("从初始 PID 帧算起，包含 NPC 移动增加的帧数","From the initial PID frame, including NPC movement.");
    table.Columns[19].Visible=Starter5||Gift5;
    autoSave.Visible=!reverse&&BwStarter;
   }
   int oldHeight=starterPicture.Visible?1:0;
   if(DsStatic&&dsReady){
    bool gift=Dreamyard5;
    if(starterPicture.Image==pansageGuide5&&pansageGuide5!=null&&!gift&&!reverse)
     guide.Text=UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm.");
    starterPicture.Image=Roam5?roamImages[0]:StaticSceneImage()??(Pansage5?pansageGuide5:BwStarter?starterGuide5:null);
    starterPicture.AccessibleName=Starter5?UI.T("御三家确认画面","Starter confirmation"):UI.T("等待画面","Final dialogue");
    starterPicture.Visible=(!reverse||!Roam5&&j<0)&&starterPicture.Image!=null&&(gearPictures==null||!gearPictures.Visible);
    if(!reverse&&gift)guide.Text=UI.T("留意 NPC 移动\n停在图中最后一句","NPCs advance PID frames.\nWait at the line shown.");
    if(gift||oldHeight!=(starterPicture.Visible?1:0))LayoutSteps();
   }
   target.Text=j<0?UI.T("请先选择目标","Select a result"):Roam5?RoamTitle(j):
    names[data[j+2]-1]+(GbaWild?"  "+MethodName(data[j+8]):"")+(DS?"    PID  ":"    "+natures[data[j+1]%25]+"\nPID  ")+data[j+1].ToString("X8")+"\n"+
    (Spot?UI.T("投食帧 ","Food ")+data[j]+UI.T("    遇敌帧 ","    Encounter ")+data[j+6]:Five?UI.T("PID 帧 ","PID frame ")+data[j]+(Eggs?"":UI.T("    个体值帧 ","    IV frame ")+data[j+6]):Eggs?UI.T("生成蛋 ","Held ")+data[j]+UI.T("    领取蛋 ","    Pickup ")+data[j+6]:UI.T("目标帧 ","Frame ")+data[j]);
   if(GbaWild&&!reverse&&j>=0)
    target.Text=names[data[j+2]-1]+"  "+MethodName(data[j+8])+"  "+natures[data[j+1]%25]+"\nPID "+data[j+1].ToString("X8")+"    "+UI.T("目标帧 ","Frame ")+data[j];
   if(GbaEgg&&j>=0){
    string pid=data[j+1].ToString("X8");
    target.Text=names[data[j+2]-1]+"    PID "+pid+"\n"+(collecting?UI.T("蛋领取帧 ","Pickup ")+data[j+6]:
     UI.T("蛋生成帧 ","Held ")+data[j]+(emerald?UI.T("    查看图鉴 ","    Redraws ")+data[j+3]:""));
   }
   if(GbaEgg&&emerald&&!collecting&&j>=0){
    guide.Text=data[j+3]==0?UI.T("请停在最后一步前\n选择当前朝向，然后点击自动确认","Stop one step before the roll.\nChoose your facing direction."):
     UI.T("菜单光标停在图鉴，关闭菜单\n自动查看图鉴 ","Highlight Pokédex, then close menu.\nAutomatic redraws: ")+data[j+3]+UI.T(" 次","");
   }
   if(reverse)guide.Text=DS?UI.T("右键结果，选择「Seed查询时间」\n双击结果带入生成器","Right-click for Seed to Time.\nDouble-click to use in the generator."):UI.T("选择 Seed 后带入生成器","Select a seed to use in the generator.");
   if(DsStatic&&!Five){
    staticTime4.Enabled=reverse&&j>=0&&!searchingBoot;
    if(reverse)guide.Text=j<0?UI.T("选择条件后检索\n异色检索请先确认 TID/SID","Set filters and search.\nCheck TID/SID for shinies."):
     UI.T("点击「Seed查询时间」选择启动时间\n双击结果带入生成器","Use Seed to Time to plan startup.\nDouble-click for the generator.");
    else if(dsReady)UpdateChoice4();
    if(reverse&&j<0&&johtoFrame4.HasValue)
     guide.Text=version<2?UI.T("神事湖选球前无需过帧\n只检索第 0 帧","No advances at the lake.\nSearch only frame 0."):
      version==2?UI.T("201 号道路的 NPC 会过帧\n开箱前核对当前帧","NPCs advance the RNG.\nCheck before opening the case."):
      johtoMode4.SelectedIndex==0?
      UI.T("不过帧：在机器前存档\n只检索第 ","Save at the machine.\nSearch only frame ")+johtoFrame4.Value+UI.T(" 帧",""):
      UI.T("过帧：首次进研究所前存档\n在门外等 NPC 过帧，提前进门","Save before entering the lab.\nWait outside for NPCs, then enter early.");
   }
   if(reverse&&rtc!=null&&version>=3)guide.Text=UI.T("双击目标选择初始 Seed 并自动刷取","Double-click to use Seed Bot");
   if(reverse&&GbaWild&&version<2)guide.Text=UI.T("双击结果选择初始 Seed 和启动时间","Double-click to select seed and RTC");
   if(reverse&&Five){
    if(j>=0){dsClock=bootTimes[j/11];dsButtons=bootButtons[j/11];}
    else if(j<0)dsClock=null;
    guide.Text=BwStarter?UI.T("双击结果带入生成器\n进游戏后看剩余帧数再存档","Double-click to use the result.\nCheck frames in game before saving."):UI.T("双击结果带入启动时间和初始 Seed","Double-click to use the boot time and seed");
    if(j>=0)target.Text=names[data[j+2]-1]+"    "+bootTimes[j/11].ToString("yyyy-MM-dd HH:mm:ss")+"\nSeed "+bootSeeds[j/11].ToString("X16");
   }else if(reverse&&DS&&j>=0)target.Text=names[data[j+2]-1]+"    Seed "+data[j+6].ToString("X8");
   else if(reverse&&j>=0)target.Text=names[data[j+2]-1]+"    Seed "+data[j+6].ToString("X8")+"\n"+(WildSeedChoice?UI.T("双击选择初始 Seed","Double-click to choose initial seed"):UI.T("双击结果带入生成器","Double-click to use in generator"));
   if(GbaWild&&rtc!=null&&!rtc.Visible)rail.ShowSeedStep(reverse&&WildSeedChoice||wildSearchTarget||j>=0&&NeedWildSeed);
   if(DsStatic&&dsReady&&j<0&&starterPicture.Visible)
    target.Text=UI.T("等待画面预览（点击放大）\n到图示位置先停下","Waiting screen (click to zoom)\nStop here before proceeding.");
   rail.Index=j<0||reverse?0:rail.HasSeedStep&&!NeedWildSeed?2:1;
   if(Roam5&&dsReady)SelectRoam5();
   RefreshGame();
  }
  internal void RefreshGame(){
   if(DS){RefreshDs();return;}
   if(!Connected&&river!=null&&!river.IsDisposed)river.UpdatePosition(null);
   if(!Connected&&Working)Complete(UI.T("游戏已关闭","Game closed"));
   if(Cube){RefreshCube();return;}
   game.Enabled=!pilot.NativeRunning;bool offlineEgg=GbaEgg&&!pilot.NativeRunning;
   read.Enabled=(Connected||offlineEgg)&&!Working&&!wildScanning;
   if(GbaEgg)read.Text=offlineEgg?UI.T("读取存档","Read save"):UI.T("读取游戏","Read game");
   game.Text=Connected?UI.T("运行中","Running"):UI.T("启动游戏","Start game");
   if(GbaWild&&rtc!=null&&!rtc.Visible&&!reverse&&Selected>=0&&!Working&&rail.Index!=(rail.HasSeedStep?3:2)){
    bool needsSeed=NeedWildSeed;
    rail.ShowSeedStep(wildSearchTarget||needsSeed);
    rail.Index=rail.HasSeedStep&&!needsSeed?2:1;
   }
   if(rtc!=null&&!reverse&&(!GbaWild||NeedWildSeed)){
    game.Text=emerald?UI.T("查看画作","View painting"):version>=3?UI.T("刷初始 Seed","Seed Bot"):UI.T("设置启动时间","Set RTC");game.Enabled=!Working;
   }
   run.Text=Working?UI.T("停止并回退","Stop and restore"):UI.T("自动确认","Auto confirm");
   run.Enabled=Working||!reverse&&Connected&&Selected>=0&&pilot.HasTrainerIds&&identity==pilot.data[1];
   if(GbaEgg&&collecting&&Connected&&(rtc==null||File.Exists(pilot.eggCheckpoint))){
    game.Text=UI.T("恢复领蛋前","Restore egg");game.Enabled=!Working&&File.Exists(pilot.eggCheckpoint);
    if(restoringPickup){run.Enabled=false;run.Text=UI.T("正在恢复","Restoring");}
   }
   if(GbaEgg&&collecting&&!Working&&offset.Value==0)run.Text=UI.T("自动监控并确认","Auto calibrate");
   if(GbaEgg&&version>=3&&collecting&&!Working){
    guide.Text=PickupBot?UI.T("在老爷爷面前存档\n点击刷 Seed，再按 Ctrl+R","Save by the man.\nOpen Seed Bot, then Ctrl+R."):UI.T("队伍留一个空位\n停在图示，勿再按 A","Leave a slot.\nStop as shown.");
    if(PickupBot&&!restoringPickup){run.Text=UI.T("已存档，刷 Seed","Saved • Seed Bot");}
   }
   if(RsPickupTarget&&!Working){
    guide.Text=RsPickupHint();
    if(Connected&&NurseryPid!=null&&!File.Exists(pilot.eggCheckpoint))game.Text=UI.T("设置 RTC","Set RTC");
   }
   if(PickupRtc&&!Working){
    game.Enabled=false;game.Text=UI.T("领取 Seed ","Pickup seed ")+(query==null?"—":query[44].ToString("X4"));
    run.Text=offlineEgg?UI.T("设置 RTC","Set RTC"):UI.T("已存档，设置 RTC","Saved • Set RTC");run.Enabled=Selected>=0;
   }
   if(CanWalkEgg&&!Working){
    run.Text=UI.T("自动生成蛋","Auto egg");
    run.Enabled=Connected&&Enabled&&pilot.HasTrainerIds;
    guide.Text=emerald&&redrawMax.Value>0?UI.T("菜单光标停在图鉴，关闭菜单\n柜台前朝上，下方留一格","Point to Pokédex. Close menu.\nFace counter. Leave room behind."):
     UI.T("柜台前朝上，下方留一格\n自动往返后使用首个匹配结果","Face the counter. Leave space behind.\nWalk and use the first match.");
   }
   live.Text=Connected?String.Format("TID {0:D5}    SID {1:D5}\nSeed  {2:X8}    "+UI.T("帧 ","Frame ")+"{3}",pilot.data[1]&65535,pilot.data[1]>>16,pilot.data[0],pilot.nativeFrame):pilot.NativeRunning?UI.T("等待 mGBA","Waiting for mGBA"):pilot.saveText;
   if(GbaEgg&&collecting&&Connected)
    live.Text=String.Format("TID {0:D5}    SID {1:D5}\nSeed {2:X8}   RNG {3:N0}",pilot.data[1]&65535,pilot.data[1]>>16,LiveSeed,emerald?idDistance(0,LiveSeed):CurrentAdvance());
   if(RsPickupTarget&&Connected&&NurseryPid!=null&&!PickupRtc&&!Working){
    uint left=data[Selected+6]-CurrentAdvance()-(uint)offset.Value;
    live.Text+="\n"+UI.T("距按键约 ","Press in ~")+left.ToString("N0")+UI.T(" 帧"," advances");
   }else if(GbaEgg&&(Connected||offlineEgg)&&NurserySteps>=0)
    live.Text+="\n"+(NurseryPid==null?UI.T("剩余步数 ","Steps left ")+NurserySteps:(emerald?UI.T("已生成蛋  PID ","Egg PID "):UI.T("PID 低 16 位 ","Low PID "))+NurseryPid);
   if(GbaWild){
    if(reverse&&rtc!=null){
     run.Text=emerald?(PaintWild?UI.T("选择 Seed","Select seed"):UI.T("带入生成器","Use in generator")):version>=3?UI.T("选择 Seed","Select seed"):UI.T("选择 RTC","Select RTC");run.Enabled=Selected>=0;
     game.Enabled=false;
    }else if(!Working&&(!calibrated))run.Text=UI.T("自动监控并确认","Auto calibrate");
    monitor.Enabled=Connected&&!Working&&!reverse&&place.SelectedIndex>=0&&pilot.HasTrainerIds;
    if(Connected){
     string boot=rtc!=null?"   "+UI.T("初始 ","Init ")+pilot.GbaOrigin.ToString("X4"):"";
     live.Text=String.Format("TID {0:D5}    SID {1:D5}\n"+UI.T("当前 Seed ","Live seed ")+"{2:X8}"+boot+"\nRNG {3:N0}    "+UI.T("模拟帧 ","Frame ")+"{4:N0}",pilot.data[1]&65535,pilot.data[1]>>16,LiveSeed,CurrentAdvance(),pilot.nativeFrame);
    }
   }
   if(GbaWild&&emerald&&pilot.seedSearch==null){
    bool available=pilot.PaintingAvailable(0);
    bool offer=available&&!Working&&(reverse||wildSearchTarget&&NeedWildSeed);
    if(wildPainting.Visible!=offer&&Steps.Visible){
     wildPainting.Visible=offer;
     LayoutSteps();
    }

    if(reverse){
     if(!rtc.Visible)rail.ShowSeedStep(PaintWild);
     guide.Text=PaintWild?UI.T("双击目标选择初始 Seed","Double-click to choose an initial seed"):UI.T("双击结果带入生成器","Double-click to use in generator");
    }
   }
   bool needsIds=!Working&&NeedsWildIds();
   if(wildFill!=null&&reverse)wildFill.Text=needsIds?UI.T("查 TID/SID","Find IDs"):WildSeedChoice?UI.T("选择初始 Seed","Initial seed"):UI.T("带入生成器","Use in generator");
   if(needsIds){
    run.Text=UI.T("查 TID/SID","Find IDs");run.Enabled=true;
    game.Enabled=monitor.Enabled=false;
    status.Text=UI.T("新档  目标","New game  ")+shiny.Items[wildShinyPlan]+UI.T("，先按 PID 检索 TID/SID","  Find matching IDs first");
    if(reverse)guide.Text=UI.T("双击目标，检索可用的 TID/SID","Double-click a target to find IDs.");
    return;
   }
   if(wildShinyPlan!=0&&!Working&&Selected>=0&&status.Text.StartsWith(UI.T("新档  目标","New game  "))){
    status.Text=UI.T("TID/SID 与目标异色匹配","IDs match the shiny target");
    if(reverse&&!emerald)guide.Text=rtc!=null&&version>=3?UI.T("双击目标选择初始 Seed 并自动刷取","Double-click to use Seed Bot"):rtc!=null?UI.T("双击结果选择初始 Seed 和启动时间","Double-click to select seed and RTC"):UI.T("双击结果带入生成器","Double-click to use in generator");
   }
   string notice=TrainerNotice(identity,pilot.data[1],Connected&&Selected>=0&&!Working&&pilot.HasTrainerIds);
   if(notice!=null){
    run.Enabled=false;
    status.Text=notice;
   }else if(trainerNotice!=null&&status.Text==trainerNotice)status.Text="";
   trainerNotice=notice;
  }
  void StopWild(){
   string file=Path.Combine(pilot.bridgeDir,"request");
   try{
    File.WriteAllText(file+".tmp","9 0 0 0 0",System.Text.Encoding.ASCII);
    if(File.Exists(file))File.Delete(file);
    File.Move(file+".tmp",file);
   }catch(IOException error){status.Text=error.Message;}
  }
  HashSet<uint> probeOffsets;
  int probeRound;
  void SubmitWildProbe(bool repeat=false){
   if(!repeat){probeOffsets=null;probeRound=0;}
   if(!Connected||Working||reverse||pilot.busy||pilot.starterActive||pilot.PairBusy||!pilot.HasTrainerIds||place.SelectedIndex<0)return;
   string file=Path.Combine(pilot.bridgeDir,"request");
   if(File.Exists(file))return;
   try{
    int key=new[]{1,64,128,32,16}[direction.SelectedIndex];
    File.WriteAllText(file+".tmp","24 "+(probeRound*13)+" 0 0 "+pilot.data[1]+" 0 "+key+" 1",System.Text.Encoding.ASCII);
    File.Move(file+".tmp",file);
    probing=true;lastMethod="";Working=true;status.Text=UI.T("正在监控遇敌偏移值","Measuring encounter offset");
    foreach(Control c in Controls)if(!(c is Label))c.Enabled=false;
    direction.Enabled=offset.Enabled=false;RefreshGame();
   }catch(IOException error){status.Text=error.Message;}
  }
  void ApplyWildSample(string sample){
   string[] fields=(sample??"").Split(' ');
   uint press,pid,iv,speciesId,level=0,lower=0,upper=0;
   if((fields.Length!=5&&fields.Length!=8)||fields.Length==8&&(!uint.TryParse(fields[5],out level)||!uint.TryParse(fields[6],out lower)||!uint.TryParse(fields[7],out upper))||!uint.TryParse(fields[1],out press)||!uint.TryParse(fields[2],out pid)||
      !uint.TryParse(fields[3],out iv)||!uint.TryParse(fields[4],out speciesId)){
    Complete(UI.T("未读到遇敌数据，已回退","Missing encounter. Restored."));return;
   }
   uint[] q=new uint[45],rows=new uint[100010];
   q[0]=version;q[2]=(uint)terrain.SelectedIndex;q[3]=(uint)place.SelectedIndex;q[4]=press;
   q[6]=10001;q[7]=pilot.data[1];q[11]=(uint)method.SelectedIndex;q[13]=feebas.Checked?1u:0;q[26]=(uint)leadValue;
   for(int i=20;i<26;i++)q[i]=31;
   bool timed=upper>lower&&upper<=10001;
   var result=new List<string>();var delays=new HashSet<uint>();
   uint delay=0;
   for(int m=0;m<3;m++){
    q[11]=(uint)m;
    int size=GenerateEncounters(q,q.Length,rows,10001);
    var hits=new List<string>();
    for(int j=0;j<size*10;j+=10){
     if(rows[j+1]!=pid||internalId[rows[j+2]]!=speciesId||level!=0&&rows[j+3]!=level)continue;
     if(timed&&(rows[j]<lower||rows[j]>=upper)||probeOffsets!=null&&!probeOffsets.Contains(rows[j]))continue;
     uint packed=0;
     for(int i=0;i<6;i++)packed|=((rows[j+5]>>(5*powerOrder[i]))&31u)<<(5*i);
     if(packed!=iv)continue;
     delay=rows[j];delays.Add(delay);hits.Add(delay+" (Slot "+rows[j+4]+")");
    }
    if(hits.Count!=0)result.Add(method.Items[m]+"  "+String.Join(", ",hits));
   }
   if(delays.Count>1&&probeRound<3&&fields.Length==8){
    probeOffsets=delays;probeRound++;
    bool resume=autoWild;
    Complete(UI.T("正在复测偏移值","Rechecking offset"));
    SubmitWildProbe(true);autoWild=resume&&Working;return;
   }
   string details=String.Join("    ",result);
   if(Program.DebugMode)try{
    File.AppendAllText(Path.Combine(pilot.bridgeDir,"wild-methods.tsv"),
     DateTime.Now.ToString("s")+"\t"+press.ToString("X8")+"\t"+pid.ToString("X8")+"\t"+place.Text+"\t"+details+"\n");
   }catch(IOException){}
   if(delays.Count==1){offset.Value=delay;SaveOffset(null,null);}
   if(autoWild&&delays.Count==1&&calibrated){
    Complete(UI.T("偏移值已回填","Offset updated"));Submit(true);return;
   }
   Complete(delays.Count==0?UI.T("H1、H2、H4 均未匹配，请核对地点","No H1/H2/H4 match. Check area."):
    details+"\n"+(delays.Count==1?UI.T("偏移值已回填","Offset updated"):UI.T("多个候选，请换一帧重测","Multiple matches. Retry on a different frame.")));
  }
  void Submit(){Submit(false);}
  void Submit(bool measured,bool afterWalk=false){

   if(DS&&RestartAction5){RestartSelectedDs();return;}
   if(!Working&&PlanWildIds())return;
   if(CubeSearch){UseCubeSeed();return;}
   if(cubePreview&&!Working)return;
   if(reverse){if(chooseWildRtc!=null)chooseWildRtc();return;}
   uint requestedPid;
   if(!Working&&GbaEgg&&Selected>=0&&(existingEgg.Checked!=(query[2]==2)||species.SelectedIndex<0||query[12]!=dex[species.SelectedIndex]||
     existingEgg.Checked&&(!uint.TryParse(eggPid.Text,System.Globalization.NumberStyles.HexNumber,null,out requestedPid)||requestedPid!=query[3]))){
    status.Text=UI.T("请重新生成","Generate again");return;
   }
   if(PickupBot&&!Working){
    pickupSeed.Text=query[44].ToString("X8");pilot.UseRsSeed(this,pickupSeed);return;
   }
   if(PickupRtc&&!Working){OpenPickupRtc();return;}
   if(!Working&&GbaWild&&Selected>=0&&(query[2]!=(uint)terrain.SelectedIndex||query[3]!=(uint)place.SelectedIndex||
       query[13]!=(feebas.Checked?1u:0)||query[11]!=(uint)method.SelectedIndex||query[26]!=(uint)leadValue)){
    status.Text=UI.T("遇敌条件已变，请重新生成","Encounter changed. Generate again.");return;
   }
   if(DS){SubmitDs();return;}
   if(!Working&&(!Connected||pilot.busy||pilot.starterActive||pilot.PairBusy||Selected<0&&!CanWalkEgg))return;
   if(walkingEgg||CanWalkEgg&&!Working){
    if(!Working&&!ReadParents()){status.Text=UI.T("亲代组合不兼容","Incompatible parents");return;}
    string path=Path.Combine(pilot.bridgeDir,"request");
    try{
     if(File.Exists(path))return;
     File.WriteAllText(path+".tmp",Working?"9 0 0 0 0":"25 0 0 0 "+pilot.data[1],System.Text.Encoding.ASCII);
     File.Move(path+".tmp",path);
     walkingEgg=Working=true;Enabled=held.Enabled=take.Enabled=direction.Enabled=offset.Enabled=false;
     status.Text=pilot.WaitForGame;RefreshGame();
    }catch(IOException ex){status.Text=ex.Message;}
    return;
   }
   if(Working&&GbaWild){StopWild();return;}
   int j=Selected;
   string file=Path.Combine(Cube?cube.Directory:pilot.bridgeDir,"request");
   try{
    if(File.Exists(file)){if(!Working)return;File.Delete(file);}
    if(Working&&ShadowBattle)birdRolling=false;
    int kind=Makuhita?24:Cube?23:!Eggs?18:collecting?19:20;
    uint frame=collecting?data[j+6]:data[j];
    if(kind==20&&emerald)frame+=query[42]+3*data[j+3];
    uint goal=Cube?data[j+4]:AdvanceSeed(query[collecting?44:4],frame);
    if(GbaEgg&&!emerald&&!Working){
     if(collecting&&!String.Equals(NurseryPid,(data[j+1]&65535).ToString("X4"),StringComparison.OrdinalIgnoreCase)){
      status.Text=UI.T("请读入存有目标蛋的游戏存档","Load the save with the target egg.");return;
     }
     uint boot=query[collecting?44:4];
     if(boot<=65535&&boot!=pilot.GbaOrigin){
      status.Text=collecting?UI.T("请先存档，再双击领取 Seed","Save first. Double-click Pickup seed."):UI.T("请双击生成 Seed","Double-click Held seed.");return;
     }
    }
    if(GbaEgg&&emerald&&collecting&&!Working){
     if(NurseryPid==null||!String.Equals(NurseryPid,data[j+1].ToString("X8"),StringComparison.OrdinalIgnoreCase)){
      status.Text=UI.T("请读入存有目标蛋的游戏存档","Load the save with the target egg.");return;
     }
     if(idDistance(LiveSeed,goal)>int.MaxValue){
      status.Text=UI.T("已错过领取帧，请按 Ctrl+R 软复位","Frame passed. Soft reset (Ctrl+R).");return;
     }
     heldPause=null;
    }
    if(GbaWild&&!Working){
     if(NeedWildSeed&&query[4]<=65535&&query[4]!=pilot.GbaOrigin){
      if(emerald||version>=3){pilot.UseRsSeed(this,seed);return;}
      status.Text=UI.T("初始 Seed 不符，请设置启动时间","Wrong initial seed. Set RTC.");return;
     }
     bool probe=!measured&&(!calibrated);
     uint remaining=idDistance(LiveSeed,goal);
     if(remaining>idDistance(query[4],goal)||remaining<=(probe?0:offset.Value)){
      status.Text=UI.T("按键时机已过，请读取游戏重新生成","Input frame passed. Read game again.");return;
     }
     if(probe){SubmitWildProbe();autoWild=Working&&probing;return;}
    }
    int[] iv=Values(data[j+5]);uint packed=0;
    for(int i=0;i<6;i++)packed|=(uint)iv[powerOrder[i]]<<(i*5);
    int key=new[]{1,64,128,32,16}[direction.SelectedIndex];
    string command=Working?"9 0 0 0 0":String.Format("{0} {1} {2} {3} {4} {5} {6} {7}",afterWalk?26:kind,goal,data[j+1],packed,identity,offset.Value,key,internalId[data[j+2]]);
    if(!Working&&GbaEgg&&collecting){
     command+=PickupAlternatives(j);
     if(version<2)command+=" "+idDistance(LiveSeed,goal);
    }
    if(!Working&&GbaEgg&&emerald&&!collecting)command+=" "+data[j+3];
    if(GbaWild&&!Working){probing=false;lastMethod="";}
    if(ShadowBattle&&!Working){
     command=BirdCommand(j);
     if(command==null){status.Text=UI.T("目标已过，请重新读取游戏","Targets passed. Read game again.");return;}
    }
    if(GbaWild&&!Working)command+=" "+(retryShiny.Checked?1:0)+" "+(data[j+8]+10*query[2]+100*query[13])+" "+idDistance(LiveSeed,goal)+" "+data[j+3];
    File.WriteAllText(file+".tmp",command,System.Text.Encoding.ASCII);File.Move(file+".tmp",file);
    status.Text=Cube?pilot.DolphinWaitHint:pilot.WaitForGame;Working=true;
    foreach(Control input in Controls)if(!(input is Label))input.Enabled=false;
    held.Enabled=take.Enabled=direction.Enabled=offset.Enabled=false;RefreshGame();
   }catch(IOException e){status.Text=e.Message;}
  }
  readonly ToolTip statusTip=new ToolTip{AutoPopDelay=20000};
  void Complete(string message){
   restoringPickup=Working=autoWild=false;
   foreach(Control input in Controls)input.Enabled=true;
   seed.Enabled=!(Eggs&&emerald);lead.Enabled=stone.Enabled=emerald;
   if(GbaWild)feebas.Enabled=OnFishingTile;
   held.Enabled=take.Enabled=offset.Enabled=true;direction.Enabled=!collecting&&!Cube;
   if(GbaEgg)EnableEggFields();
   status.Text=message;RefreshGame();
  }
  internal void Report(long[] x,string daycare,string sample=null){
   if(!Visible)return;
   RefreshGame();
   if(GbaWild&&!syncedWild&&Connected&&(version>=2||pilot.nativeFrame>=5)&&!Working&&!reverse&&order==null)SyncWildSeed();
   if(heldPause!=null&&!Working&&Connected&&!File.Exists(Path.Combine(pilot.bridgeDir,"frame.paused"))){
    if(status.Text==heldPause)status.Text=PickupBot?"":RsPickupTarget?(PickupRtc?"":UI.T("建议先存档，再与老爷爷对话","Save before talking to the man.")):PickupPrompt();
    heldPause=null;
   }
   if(Eggs&&!GbaEgg&&daycare!=null)live.Text+="\n"+daycare;
   if(!Working||File.Exists(Path.Combine(Cube?cube.Directory:pilot.bridgeDir,"request")))return;
   if(restoringPickup){
    Complete(x[5]==29?UI.T("已恢复领蛋前的即时存档","Pre-pickup state restored")+"\n"+pilot.ResumeHint:UI.T("恢复失败","Restore failed"));
    rail.Index=rtc==null?1:2;return;
   }
   if(walkingEgg){
    if(x[5]==25){status.Text=UI.T("自动往返中","Walking")+(pilot.nativeAudio==1?UI.T("  加速中","  Fast forward"):"");return;}
    if(x[5]==26||x[5]<0){
     walkingEgg=false;Enabled=true;
     Complete(x[5]==26?UI.T("剩 1 步，正在生成","One step left. Generating"):UI.T("已停止，请检查柜台前的站位","Stopped. Check the counter position."));
     if(x[5]==26){walkDirection=x[7]==128?2:1;ReadNurseryOrSeed(true);}
    }
    return;
   }
   if(GbaWild&&x[5]==-10){ApplyWildSample(sample);return;}
   if(x[5]==18){
    var fields=(sample??"").Split(' ');int raw;uint pid;
    if(fields.Length==5&&fields[0]=="wild-result"&&int.TryParse(fields[1],out raw)&&uint.TryParse(fields[2],out pid)){
     int id=Array.IndexOf(internalId,raw);
     if(id>0&&id<=names.Length&&Selected>=0){
      string reason=pid!=data[Selected+1]?UI.T("PID 不符","PID mismatch"):id!=data[Selected+2]?UI.T("PID 相同，种类不同","Same PID, wrong species"):UI.T("个体值不同","Different IVs");
      if(pid==data[Selected+1]&&id==data[Selected+2]&&lastMethod!="")
       reason=UI.T("目标 ","Target ")+MethodName(data[Selected+8])+UI.T("    实测 ","    Actual ")+lastMethod;
      Complete(UI.T("已保留异色","Kept shiny ")+names[id-1]+UI.T("  偏移值 ","  Offset ")+fields[4]+"\n"+reason);return;
     }
    }
    Complete(UI.T("遇到其他异色，已保留现场","Unexpected shiny. Game kept."));return;
   }
   if(ShadowBattle&&x[5]==12){Complete(UI.T("遇到其他异色，已保留现场","Unexpected shiny. Game kept."));return;}
   if(StillQuilava&&(x[5]==-15||x[5]==-9)){Complete(UI.T("请按图调整站位，确认 NPC 不移动且 Seed 不变。","Check your position. Wait for a stationary NPC and a stable Seed."));return;}
   if(SnagListGuide&&(x[5]==-15||x[5]==-9)){Complete(UI.T("请按图站好后重试","Stand as shown and retry."));return;}
   if(ShuckleChain&&(x[5]==-15||x[5]==-9)){Complete(UI.T("请停在图示胜利提示页","Wait at the victory message shown."));return;}
   if(ChainPrize!=null&&(x[5]==-15||x[5]==-9)){Complete(UI.T("请停在 "+ChainPrize+" 奖金页","Wait at the "+ChainPrize+" prize message."));return;}
   if(Remoraid&&(x[5]==-15||x[5]==-9)){Complete(UI.T("请先开门，站到轻按一次 ↑ 就能进屋的位置","Open the door and face up as shown."));return;}
   if(Yanma&&x[5]==-15){Complete(UI.T("对话或切场异常，已回退","Dialogue or scene failed. Restored."));return;}
   if(ShadowBattle&&x[5]==-9){Complete(Yanma?UI.T("请回到切换场景前的对话","Return to the dialogue before the scene change."):UI.T("未识别战前对话，请核对等待图","Check the pre-battle dialogue against the guide.")+"\n"+UI.T("场景值 ","Scene ")+x[7].ToString("X8"));return;}
   if(GbaEgg&&collecting){
    if(x[5]==-14){Complete(version<2?UI.T("已错过按键帧，存档后设置 RTC","Input passed. Save, then set RTC."):emerald?UI.T("已错过按键帧，按 Ctrl+R 软复位","Input passed. Soft reset (Ctrl+R)."):UI.T("已错过按键帧，请重新选择","Input passed. Select a later frame."));return;}
    if(x[5]==-22){Complete(UI.T("预存档失败，已停止领蛋","Backup failed. Pickup stopped."));return;}
    if(x[5]==-21){
     int actual=(int)(x[6]%10)-1,delay=(int)(x[6]/10);
     if(delay>=0&&delay<=offset.Maximum)offset.Value=delay;

     string iv=String.Join("/",Array.ConvertAll(new[]{0,5,10,20,25,15},shift=>((x[7]>>shift)&31).ToString()));
     FinishPickup(actual,PickupMethods(actual)+"   Delay "+delay+"\n"+UI.T("已回退  IV ","Restored  IV ")+iv,false);
     return;
    }
    if(x[5]==-20){Complete(UI.T("已回退，无法从个体值确定 Delay","Restored. IVs gave no unique Delay."));return;}
    if(x[5]==-15){Complete(UI.T("未命中，已回退。请重试","Missed. Restored. Retry."));return;}
    if(x[5]==-16){Complete(UI.T("请在队伍中留一个空位","Leave a free party slot."));return;}
    if(x[5]==-17){Complete(UI.T("未读到目标蛋，请核对 PID","Target egg missing. Check PID."));return;}
    if(x[5]==-18){Complete(UI.T("距离超过 100 万帧，请稍后重试","Over 1M advances away. Try later."));return;}
    if(x[5]==-19){Complete(UI.T("未检测到蛋入队，已回退\n请停在最后一句对话","Restored. No egg added.\nWait at the last line."));return;}
    if(x[5]==8&&x[6]>0){
     status.Text=UI.T("试领 ","Trial ")+PickupMethod((int)(x[6]%10)-1)+"   Delay "+(x[6]/10-1)+"\n"+pilot.NativeWait(x[7]);return;
    }
    if(x[5]==10&&x[6]<0){status.Text=UI.T("正在试按 A，监控蛋入队","Testing A and watching the party");return;}
    if(x[5]==11){
     if(x[7]>=0&&x[7]<=offset.Maximum){
      if(offset.Value!=x[7])offset.Value=x[7];else SaveOffset(offset,EventArgs.Empty);
     }
     FinishPickup((int)x[6]-1,PickupMethods((int)x[6]-1)+"   Delay "+x[7]+"\n"+pilot.ResumeHint,true);return;
    }
   }
   if(GbaEgg&&x[5]==27){
    status.Text=UI.T("自动查看图鉴，剩余 ","Pokédex redraws left: ")+x[7]+UI.T(" 次","");return;
   }
   if(GbaEgg&&x[5]==-13){Complete(UI.T("已回退。请将菜单光标移到图鉴\n关闭菜单后重新确认","Restored. Highlight Pokédex,\nclose the menu and retry."));return;}
   if(GbaEgg&&x[5]==-12){Complete(UI.T("未能核对图鉴次数，已回退","Redraw unverified. Restored."));return;}
   if(x[5]==8)status.Text=Cube||DS?UI.T("剩余帧数 ","Remaining ")+x[7]:GbaWild?pilot.TimedWait(x[7]):pilot.NativeWait(x[7]);
   else if(x[5]==10)status.Text=UI.T("正在核对","Verifying");
   else if(x[5]==11){
    if(!Cube&&!DS&&!Eggs&&x[7]>=0&&x[7]<=offset.Maximum&&offset.Value!=x[7])offset.Value=x[7];
    if(Eggs&&!collecting){
     if(GbaEgg&&x[7]>=0&&x[7]<=offset.Maximum){
      if(offset.Value!=x[7])offset.Value=x[7];else SaveOffset(offset,EventArgs.Empty);
     }
     SetMode(true);
     if(GbaEgg&&version<2){
      heldPause=UI.T("蛋已生成，按 P 继续","Egg ready. Press P to resume.")+"\n"+
       (PickupRtc?UI.T("存档后设置 RTC，暂不领蛋","Save before setting RTC."):UI.T("可直接领取，建议先存档","No restart needed. Save first if desired."));
      Complete(heldPause);
      SelectTarget();
     }else if(emerald){
      heldPause=UI.T("蛋 PID 一致","Held PID verified")+"   Delay "+x[7]+"\n"+pilot.ResumeHint;
      Complete(heldPause);
     }else if(GbaEgg&&version>=3){
      heldPause=UI.T("蛋已生成，按 P 继续\n在老爷爷面前存档，暂不领蛋","Egg ready. Press P.\nSave by the man before pickup.");
      Complete(heldPause);SelectTarget();
     }else Complete(UI.T("蛋 PID 低 16 位一致","Low PID verified")+"   Delay "+x[7]+"\n"+pilot.ResumeHint);
    }else{Complete(GbaWild&&Selected>=0&&lastMethod!=""?
      UI.T("目标 ","Target ")+MethodName(data[Selected+8])+UI.T("    实测 ","    Actual ")+lastMethod+"\n"+UI.T("PID 和个体值已核对","PID and IVs verified"):
      UI.T("PID 和个体值已核对","PID and IVs verified"));rail.Index=rail.HasSeedStep?3:2;}
   }else if(x[5]<0)Complete(x[5]==-4?UI.T("目标已过或游戏状态不符","Target passed or wrong state"):
    x[5]==-3?UI.T("即时存读档失败","State error"):x[5]==-2?UI.T("已回退","Restored"):UI.T("未命中，已回退","Missed. Restored.")+(GbaWild&&lastMethod!=""?UI.T("  实测 ","  Actual ")+lastMethod:""));
  }
 }
}
