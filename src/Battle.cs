using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public partial class Pilot {
 BattleWindow battle;
 void OpenBattle(bool virus){
  if(!NativeRunning||busy||starterActive||PairBusy||FieldBusy||virus&&Frlg)return;
  HidePairs();HideField();
  foreach(Form f in new Form[]{calculator,automation,starterWindow,staticTools})
   if(f!=null&&!f.IsDisposed)f.Hide();
  if(battle!=null&&!battle.IsDisposed&&battle.Virus!=virus)battle.Close();
  if(battle==null||battle.IsDisposed){
   battle=new BattleWindow(this,virus);Attach(battle);Attach(battle.Steps);
  }
  battle.Reveal();
 }
 sealed class BattleWindow:Form {
  internal readonly bool Virus;
  internal readonly Form Steps;
  internal Label RunStatus{get{return status;}}
  internal bool Working;
  readonly Pilot pilot;
  readonly string request,setting,flag;
  readonly string[] names,balls;
  readonly int[] national,rates;
  readonly Label title=new Label(),summary=new Label(),live=new Label(),guide=new StepHint(),status=new Label(),goal=new Label();
  readonly StepRail rail;
  readonly ListView table=new ListView{View=View.Details,MultiSelect=false,FullRowSelect=true,HideSelection=false,GridLines=true};
  readonly NumericUpDown start=new NumericUpDown{Maximum=900000,Value=1200,Increment=60},offset=new NumericUpDown{Maximum=10000};
  readonly Button find=new Button(),run=new Button();
  uint[] state;
  bool caught,completed;
  uint? closedFight;
  int dex,ball,job,verifiedSlot=-1;
  long verifiedPid;
  bool fillingOffset;
  int retry,observedOffset;
  void FillOffset(long value,bool save){
   if(value<1||value>10000)return;
   fillingOffset=true;
   try{
    offset.Value=value;
    if(save){Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,value.ToString());}
   }catch(IOException ex){status.Text=ex.Message;}
   finally{fillingOffset=false;}
  }
  string snapshot;
  sealed class Target {
   public uint Seed,Parameter;
   public string Info;
  }
  static void Put(Form f,Control c,int x,int y,int w,int h){
   c.SetBounds(x,y,w,h);f.Controls.Add(c);
  }
  static void LabelAt(Form f,string text,int x,int y,int w){
   Put(f,new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft},x,y,w,26);
  }
  internal BattleWindow(Pilot p,bool virus){
   Virus=virus;pilot=p;
   var lang=UI.T("_zh.txt","_en.txt");
   names=File.ReadAllLines(Resource(@"assets\gen3\species"+lang));
   balls=File.ReadAllLines(Resource(@"assets\ironmon\items3"+lang));
   rates=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\gen3\rates.txt")),int.Parse);
   national=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\ironmon\species.txt")),s=>int.Parse(s.Split()[0]));
   flag=Path.Combine(p.bridgeDir,"battle");request=Path.Combine(p.bridgeDir,"request");
   setting=Path.Combine(root,"offsets",p.romCode+"-"+p.romRevision+(virus?"-pokerus":"-capture")+".txt");
   Text=Library.GameName(p.romCode.Substring(0,3))+(virus?UI.T("宝可病毒"," Pokérus"):UI.T("捕捉乱数"," Capture RNG"));
   Icon=p.Icon;Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
   ClientSize=new Size(439,650);MinimumSize=Size;
   Put(this,title,16,14,407,34);title.Font=new Font(Font,FontStyle.Bold);
   Put(this,summary,16,51,407,48);
   LabelAt(this,UI.T("起始帧","Start"),16,109,80);Put(this,start,99,109,137,30);
   Put(this,find,246,104,177,36);find.Text=UI.T("搜索目标","Find targets");p.Primary(find);
   Put(this,table,16,155,407,480);table.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   ResultExport.Attach(table);
   table.Columns.Add(UI.T("帧数","Advances"),82);
   table.Columns.Add(UI.T("判定前 Seed","Roll seed"),108);
   table.Columns.Add(virus?UI.T("Slot","Slot"):UI.T("精灵球","Ball"),104);
   table.Columns.Add(UI.T("判定值","Roll"),80);
   table.ColumnClick+=(o,e)=>SortColumn(e.Column);
   Steps=new Form{Text=UI.T("脚本与自动化","Automation"),Icon=Icon,Font=Font,BackColor=Color.White,ClientSize=new Size(326,650)};
   Steps.MinimumSize=Steps.Size;
   rail=new StepRail(Steps,p.romCode,UI.T("目标","Target"),UI.T("等待","Wait"),UI.T("核对","Verify"));
   rail.SetStepBounds(14,298);
   rail.Describe(()=>goal.Text,()=>guide.Text,()=>rail.Index==2?status.Text:virus?UI.T("核对队伍中的宝可病毒感染状态。","Check the party for Pokérus."):UI.T("投球后核对捕捉结果。","Check the outcome after throwing the ball."));
   Put(Steps,goal,16,60,294,54);goal.Font=new Font(Font,FontStyle.Bold);
   Put(Steps,guide,16,120,294,64);
   guide.Text=virus?UI.T("请停在此画面\n然后点击自动确认","Wait at the last EXP message.\nClick Auto confirm without pressing A."):
    UI.T("光标停在「使用」，不要按 A\n点击自动投球，挣脱后自动回退重试","Highlight Use without pressing A.\nAuto throw retries on breakout.");
   string image=Resource(@"assets\guides\"+p.romCode+(virus?@"\pokerus.png":@"\capture.png"));
   bool hasGuide=GuideImages.Exists(image);
   if(hasGuide&&!virus)guide.Text=UI.T("光标停在 つかう，不要按 A\n点击自动投球，挣脱后自动重试","Highlight Use without pressing A.\nAuto throw retries on breakout.");
   if(virus&&!hasGuide)guide.Text=UI.T("请停在获得经验值的画面\n然后点击自动确认","Wait at the EXP message.\nClick Auto confirm.");
   if(hasGuide){
    var pic=new WaitingImage();
    using(var bitmap=GuideImages.Load(image))pic.Image=new Bitmap(bitmap);
    pic.Disposed+=(o,e)=>pic.Image.Dispose();
    Put(Steps,pic,16,50,294,108);
    ArrangeLesson(pic,guide,16,50,294,143);goal.SetBounds(16,197,294,28);
   }
   int y=hasGuide?237:196;
   rail.ParametersAt(y-7);
   LabelAt(Steps,UI.T("偏移值 (0 自动)","Offset (0 auto)"),16,y,148);
   Put(Steps,offset,168,y,142,30);
   Put(Steps,live,16,hasGuide?268:230,294,48);Put(Steps,status,16,hasGuide?316:289,294,hasGuide?46:64);
   Put(Steps,run,16,365,294,41);p.Primary(run);run.Cursor=Cursors.Hand;rail.PinActions(run);
   if(Program.DebugMode){
    title.Width=276;
    var log=new Button{Text=UI.T("偏移值记录","Offset log")};
    Put(this,log,304,12,119,33);
    log.Click+=(o,e)=>Library.ShowOffsetLog(this,virus?"pokerus.tsv":"capture.tsv",pilot.bridgeDir);
   }
   int v;
   if(virus&&File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out v)&&v>=0&&v<=10000)offset.Value=v;

   offset.ValueChanged+=(o,e)=>{
    if(fillingOffset)return;
    if(!Virus){status.Text="";ClearRows();return;}
    try{Directory.CreateDirectory(Path.GetDirectoryName(setting));File.WriteAllText(setting,offset.Value.ToString());status.Text="";}
    catch(IOException ex){status.Text=ex.Message;}
   };
   start.ValueChanged+=(o,e)=>ClearRows();
   find.Click+=(o,e)=>Generate();run.Click+=(o,e)=>Submit();table.SelectedIndexChanged+=(o,e)=>SelectTarget();
   Steps.FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if(!Working)HideBoth();}};
   FormClosing+=(o,e)=>{if(e.CloseReason==CloseReason.UserClosing&&Working)e.Cancel=true;};
   VisibleChanged+=(o,e)=>{if(!Visible)ClearFlag();};
   Disposed+=(o,e)=>{ClearFlag();Steps.Dispose();};
   Reset();
  }
  void ClearFlag(){try{File.Delete(flag);}catch(IOException){}}
  internal void HideBoth(){if(!Working){Steps.Hide();Hide();}}
  internal void Reveal(){
   if(!Visible){Reset();Show();}
   if(!Steps.Visible)Steps.Show(this);
   WindowState=Steps.WindowState=FormWindowState.Normal;
   File.WriteAllText(flag,"1");pilot.ShowTracker();pilot.DockVisible();Activate();
  }
  void Reset(){
   closedFight=null;Working=completed=false;verifiedSlot=-1;state=null;snapshot=null;
   title.Text=Virus?UI.T("等待经验值提示","Waiting for EXP"):UI.T("等待野生单打","Waiting for a wild battle");
   live.Text=summary.Text="";find.Enabled=false;ClearRows();
  }
  int sorted=-1;
  bool ascending;
  void SortColumn(int index){
   if(index<0||table.Items.Count==0)return;
   if(sorted!=-1)table.Columns[sorted].Text=table.Columns[sorted].Text.TrimEnd('▲','▼');
   ascending=index!=sorted||!ascending;sorted=index;
   var h=table.Columns[index];h.Text+=ascending?"▲":"▼";
   h.Width=Math.Max(h.Width,TextRenderer.MeasureText(h.Text,Font).Width+12);
   table.ListViewItemSorter=new BattleOrder(index,ascending);
   if(table.SelectedItems.Count>0)table.SelectedItems[0].EnsureVisible();
  }
  sealed class BattleOrder:System.Collections.IComparer{
   readonly int column,sign;
   internal BattleOrder(int index,bool asc){column=index;sign=asc?1:-1;}
   public int Compare(object a,object b){
    var x=((ListViewItem)a).SubItems[column].Text;var y=((ListViewItem)b).SubItems[column].Text;
    return sign*(column==0?int.Parse(x).CompareTo(int.Parse(y)):String.CompareOrdinal(x,y));
   }
  }
  void ClearRows(){
   table.Items.Clear();table.ListViewItemSorter=null;
   if(sorted>=0)table.Columns[sorted].Text=table.Columns[sorted].Text.TrimEnd('▲','▼');
   sorted=-1;SelectTarget();
  }
  Target Selected{get{return table.SelectedItems.Count==0?null:(Target)table.SelectedItems[0].Tag;}}
  void SelectTarget(){
   if(completed){rail.Index=2;run.Enabled=false;return;}
   var t=Selected;goal.Text=t==null?UI.T("请选择目标","Select a target"):t.Info+"    "+t.Seed.ToString("X8");
   run.Enabled=Working||t!=null&&state!=null&&pilot.loaded;
   run.Text=Working?UI.T("停止并回退","Stop and restore"):Virus?UI.T("自动确认","Auto confirm"):UI.T("自动投球","Auto throw");
   rail.Index=verifiedSlot>=0?2:t==null?0:1;
   if(verifiedSlot>=0)goal.Text=UI.T("已核对感染状态","Pokérus verified");
  }
  // Gen III Cmd_handleballthrow rounds after each integer operation.
  int Threshold(){return CatchThreshold(state,ball,caught,rates[dex]);}
  internal static int CatchThreshold(uint[] state,int ball,bool caught,int baseRate){
   int hp=(int)state[2],max=(int)state[3],level=(int)state[4],ailment=(int)state[5];
   int rate=ball==5?(int)state[11]*1275/100:baseRate;
   int bonus=10;
   switch(ball){
    case 1:return 65536;
    case 2:bonus=20;break;
    case 3:case 5:bonus=15;break;
    case 6:if(state[6]==6||state[7]==6||state[6]==11||state[7]==11)bonus=30;break;
    case 7:if(state[10]!=0)bonus=35;break;
    case 8:bonus=Math.Max(10,40-level);break;
    case 9:if(caught)bonus=30;break;
    case 10:bonus=Math.Min(40,10+(int)state[8]);break;
   }
   int a=(rate*bonus/10)*(3*max-2*hp)/(3*max);
   if((ailment&39)!=0)a*=2;
   if((ailment&216)!=0)a=a*15/10;
   if(a>254)return 65536;
   return a<=0?0:1048560/(int)Math.Sqrt((int)Math.Sqrt(16711680/a));
  }
  int Slot(uint row){
   uint valid=state[12],infected=state[13];
   for(int i=0;i<128&&valid!=0;i++){
    row=NextSeed(row);int bit=(int)((row>>16)%6);
    if((valid&(1u<<bit))!=0)return (infected&(1u<<bit))==0?bit:-1;
   }
   return -1;
  }
  void Generate(){
   ClearRows();if(state==null||!find.Enabled)return;
   verifiedSlot=-1;status.Text="";
   uint skip=(uint)start.Value;
   uint press=AdvanceSeed(pilot.data[0],skip);
   uint roll=AdvanceSeed(press,(uint)offset.Value+1);
   int threshold=Virus?0:Threshold();
   table.BeginUpdate();
   for(;skip<=1000000&&table.Items.Count<256;skip++,press=NextSeed(press),roll=NextSeed(roll)){
    int param=ball;
    uint value=roll>>16;
    if(Virus){
     if(value!=0x4000&&value!=0x8000&&value!=0xc000)continue;
     param=Slot(roll);if(param<0)continue;
    }else{
     uint r=roll;int i=0;
     for(;i<4&&r>>16<threshold;i++)r=NextSeed(r);
     if(i!=4)continue;
    }
    string name=Virus?UI.T("队伍 ","Slot ")+(param+1):balls[ball];
    var target=new Target{Seed=PrevSeed(roll),Parameter=(uint)param,Info=name};
    uint distance=skip+(uint)offset.Value;
    table.Items.Add(new ListViewItem(new[]{distance.ToString(),target.Seed.ToString("X8"),name,value.ToString("X4")}){Tag=target});
   }
   table.EndUpdate();
   if(table.Items.Count!=0)table.Items[0].Selected=true;
   else status.Text=UI.T("当前范围内无匹配结果","No matching frames");
   SelectTarget();
  }
  void Submit(){
   var t=Selected;
   if(!Working&&(t==null||state==null||!pilot.loaded||!pilot.NativeRunning||pilot.busy||pilot.starterActive||pilot.PairBusy))return;
   try{
    if(File.Exists(request)){if(!Working)return;File.Delete(request);}
    if(!Working){retry=observedOffset=0;job=Guid.NewGuid().GetHashCode()&0x7fffffff;verifiedSlot=-1;}
    string line=Working?"9 0 0 0 0 0 0 0":String.Format("{0} {1} {2} {3} {4} {5} {6} {7}",Virus?22:21,
     t.Seed,state[0],state[2],pilot.data[1],offset.Value,t.Parameter,state[5]);
    line+=" "+job;
    if(!Virus&&!Working)line+=" "+Threshold();
    if(Virus&&!Working){
     retry=0;
     uint nearest=1000001,alternate=0;
     foreach(ListViewItem row in table.Items){
      var other=(Target)row.Tag;
      if(other.Parameter!=t.Parameter||((t.Seed^other.Seed)&1)==0)continue;
      uint ahead=idDistance(t.Seed,other.Seed);
      if(ahead<nearest&&idDistance(pilot.data[0],other.Seed)<=1000000){nearest=ahead;alternate=other.Seed;}
     }
     if(nearest<=1000000)line+=" "+alternate;
    }
    File.WriteAllText(request+".tmp",line,System.Text.Encoding.ASCII);File.Move(request+".tmp",request);
    Working=true;find.Enabled=table.Enabled=offset.Enabled=start.Enabled=false;
    status.Text=pilot.WaitForGame;SelectTarget();
   }catch(IOException e){status.Text=e.Message;}
  }
  static long VirusPid(string[] report,int slot){
   string row=Array.Find(report,s=>s.StartsWith("pkrs "));
   if(row==null)return -2;
   var parts=row.Split(' ');long pid;
   return parts.Length==3&&parts[1]==slot.ToString()&&long.TryParse(parts[2],out pid)?pid:-2;
  }
  internal void Report(long[] x,string[] report){
   if(!Visible)return;
   live.Text=String.Format("Seed  {0:X8}\n",x[2])+UI.T("模拟帧 ","Frame ")+x[0]+UI.T("    帧数 ","    Advances ")+x[1];
   if(Working){
    if(File.Exists(request)||x[6]!=job)return;
    if(Virus){
     var command=Array.Find(report,s=>s.StartsWith("virus-goal "));
     if(command!=null){
      var values=command.Split(' ');uint seed;int delay,index;
      if(values.Length==4&&uint.TryParse(values[1],out seed)&&int.TryParse(values[2],out delay)&&int.TryParse(values[3],out index)){
       if(index>0){retry=index;FillOffset(delay,false);}
       if(Selected!=null&&Selected.Seed!=seed)foreach(ListViewItem row in table.Items){
        if(((Target)row.Tag).Seed==seed){row.Selected=true;row.EnsureVisible();break;}
       }
      }
     }
    }
    if(!Virus){
     var command=Array.Find(report,s=>s.StartsWith("capture-offset "));
     if(command!=null){
      var timing=command.Split(' ');int delay,index;
      if(timing.Length>=3&&int.TryParse(timing[1],out delay)&&int.TryParse(timing[2],out index)){
       retry=index;observedOffset=delay;
       if(timing.Length>=4&&Selected!=null&&timing[3]!=Selected.Seed.ToString("X8"))
        goal.Text=UI.T("重试目标 Seed  ","Retry Seed  ")+timing[3];
      }
     }
    }
    string again=retry>0?UI.T("重试 ","Retry ")+retry+"    ":"";
    if(x[5]==8){run.Text=UI.T("停止并回退","Stop and restore");status.Text=again+pilot.NativeWait(x[7]);}
    else if(x[5]==16){
     run.Text=UI.T("停止并保留现场","Stop and keep");
     status.Text=again+(pilot.nativeAudio==1?UI.T("已静音快进    ","Muted    "):"")+
      (offset.Value==0&&observedOffset==0?UI.T("测量投球偏移值","Measuring offset"):UI.T("核对摇球结果","Checking throw"));
     if(observedOffset>0)status.Text+="\n"+UI.T("本次偏移值 ","Throw offset ")+observedOffset;
    }
    else if(x[5]==17){
     // An unknown outcome must not blacklist the opponent. Read a fresh
     // battle snapshot even when the player returns to the same ball.
     closedFight=null;completed=false;
     Working=false;table.Enabled=offset.Enabled=start.Enabled=true;
     state=null;snapshot=null;find.Enabled=false;ClearRows();
     status.Text=UI.T("已保留进度，未确认捕捉结果\n未抓到时，选好球后重新搜索","Result unknown. Progress kept.\nIf missed, select a ball and search again.");
     return;
    }
    else if(x[5]==10)status.Text=Virus?(x[7]==0?UI.T("正在监控战斗结束时的偏移值","Measuring the end of battle"):
     again+UI.T("核对偏移值 ","Verifying offset ")+x[7]):again+UI.T("正在核对","Verifying");
    else if(x[5]==11||x[5]<0){
     Working=false;table.Enabled=offset.Enabled=start.Enabled=true;
     string success=Virus?UI.T("宝可病毒已核对","Pokérus verified"):UI.T("捕捉成功","Caught");
     if(Virus&&Selected!=null&&x[5]==11){
      verifiedSlot=(int)Selected.Parameter;
      verifiedPid=VirusPid(report,verifiedSlot);
      success=Selected.Info+UI.T(" 已感染宝可病毒"," has Pokérus");
      if(x[7]>0)success+="\n"+UI.T("本次偏移值 ","Offset used ")+x[7];
     }
     status.Text=x[5]==11?success:x[5]==-4?UI.T("目标已过或战斗状态已改变","Target passed or battle changed"):
      x[5]==-8?UI.T("战斗未结束，已回退\n请停在最后一条经验值提示","Battle still active. Restored.\nWait at the last EXP message."):
      x[5]==-9?UI.T("未测到偏移值，已回退\n请换一个更晚的目标帧","No offset found. Restored.\nTry a later target."):
      x[5]==-3?UI.T("即时存读档失败","State error"):x[5]==-2?UI.T("已回退","Restored"):UI.T("未命中，已回退","Missed. Restored.");
     if(Virus&&x[5]==11)FillOffset(x[7],true);
     if(x[5]==-1&&x[7]>0&&x[7]<=10000){
      if(Virus)FillOffset(x[7],false);
      status.Text+="\n"+UI.T("候选偏移值 ","Possible offset ")+x[7];
     }
     if(x[5]==11){if(!Virus&&state!=null)closedFight=state[0];completed=true;snapshot=null;state=null;find.Enabled=false;run.Text=UI.T("已完成","Completed");}
     else find.Enabled=state!=null;
     SelectTarget();
     if(x[5]==11){
      rail.Index=2;goal.Text=Virus?UI.T("已核对感染状态","Pokérus verified"):success;
      title.Text=goal.Text;summary.Text="";
     }
    }
    return;
   }
   if(verifiedSlot>=0){
    long pid=VirusPid(report,verifiedSlot);
    if(pid==-1||pid>=0&&verifiedPid>=0&&pid!=verifiedPid){
     status.Text="";verifiedSlot=-1;Reset();
    }else if(pid>=0)verifiedPid=pid;
   }
   var line=Array.Find(report,s=>s.StartsWith("battle "));
   if(line==null)return;
   if(line==snapshot)return;
   if(line=="battle -"){closedFight=null;if(state!=null)Reset();return;}
   var parts=line.Split(' ');if(parts.Length!=16)return;
   var incoming=new uint[14];
   for(int i=0;i<14;i++)if(!uint.TryParse(parts[i+1],out incoming[i]))return;
   if(closedFight==incoming[0])return;
   closedFight=null;
   if(incoming[1]==0||incoming[1]>national.Length||incoming[3]==0||incoming[2]>incoming[3]||parts[15].Length!=98){Reset();return;}
   dex=national[incoming[1]-1];if(dex==0||dex>=rates.Length){Reset();return;}
   if(completed){completed=false;verifiedSlot=-1;status.Text="";ClearRows();}
   bool sameFight=Virus&&state!=null&&state[0]==incoming[0]&&state[2]==incoming[2]&&
     state[12]==incoming[12]&&state[13]==incoming[13];
   if(snapshot!=null&&!sameFight)ClearRows();snapshot=line;state=incoming;
   ball=state[11]>0?5:(int)state[9];
   caught=(Convert.ToByte(parts[15].Substring((dex-1)/8*2,2),16)&(1<<((dex-1)%8)))!=0;
   title.Text=names[dex-1]+"    Lv."+state[4]+"    HP "+state[2]+" / "+state[3];
   if(Virus){
    find.Enabled=state[2]==0&&(state[12]&~state[13])!=0;
    summary.Text=state[2]>0?UI.T("请先击倒对手","Defeat the opponent first"):find.Enabled?UI.T("可以搜索感染帧","Ready to search"):UI.T("队伍中没有可感染的宝可梦","No eligible party members");
   }else{
    find.Enabled=state[2]>0&&ball>0&&ball<=12;
    summary.Text=find.Enabled?balls[ball]+UI.T("    本回合捕获率 ","    Catch rate ")+Math.Pow(Math.Min(1,Threshold()/65536.0),4).ToString("P2"):
     UI.T("请在背包中选择精灵球","Select a ball in the bag");
   }
  }
 }
}
