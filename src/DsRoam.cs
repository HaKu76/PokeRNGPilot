using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

public partial class Pilot {
 sealed partial class FieldWindow {
  bool Roam5 {get{return version<=6&&Category5(6);}}
  bool roamBusy,roamStop,roamChecked;
  int roamActual=-1,roamMin,roamStartMap,roamNext;
  ulong roamTicket,roamStartSeed;
  uint[] roamCandidate;
#if NDS_ROAM_TEST
  bool labResumed;
#endif
  CheckBox roamAuto;
  Button roamSearch;
  NumericUpDown roamTries;
  Label roamLimit;
  readonly Bitmap[] roamImages=new Bitmap[4];
  readonly int[][] roamPixels=new int[4][];
  ulong RoamOrigin {get{return ((ulong)query[42]<<32)|query[4];}}
  string RoamDoor {get{return UI.T("站在屋内门口\n关闭菜单\n自动出门并重试","Stand at the door\ninside. Close menus\nfor auto exit.");}}
  void SetupRoam5(){
   roamAuto=new CheckBox{Text=UI.T("顺延下一个异色","Next shiny"),Visible=false};
   Steps.Controls.Add(roamAuto);
   statusTip.SetToolTip(roamAuto,UI.T("仅尝试异色，星星和方块都接受，忽略其他筛选。错过后自动顺延，所有目标共用最多尝试次数。","Only try shinies, star or square, ignoring other filters. Move on automatically after a miss. All targets share the attempt limit."));
   roamTries=Number(40,10,1);roamTries.Visible=false;
   roamLimit=new Label{Text=UI.T("最多尝试次数","Max attempts"),TextAlign=ContentAlignment.MiddleLeft,Visible=false};
   Steps.Controls.Add(roamLimit);Steps.Controls.Add(roamTries);
   roamSearch=new Button{Visible=false};
   ButtonAt(Steps,roamSearch,"",16,0,108,AdvanceRoamTarget);
   statusTip.SetToolTip(roamTries,UI.T("临时即时存档不占用 Slot。未命中或停止时回到起点。","Temporary states use no Slot. Stop or miss to return to the start."));
   var phases=new[]{"door","cry","penultimate","final"};
   for(int i=0;i<phases.Length;i++){
    string path=Resource(@"assets\guides\"+code+@"\roam-"+phases[i]+".png");
    if(!GuideImages.Exists(path))continue;
    using(var image=GuideImages.Load(path)){
     if(image.Width!=256||image.Height<192)continue;
     roamImages[i]=image.Clone(new Rectangle(0,0,256,192),image.PixelFormat);
     roamPixels[i]=TopPixels(roamImages[i]);
    }
   }
   Steps.Disposed+=(o,e)=>{foreach(var image in roamImages)if(image!=null)image.Dispose();};
   decimal[] other=null,range={0,2000,0,1};
   terrain.SelectedIndexChanged+=(o,e)=>{
    bool active=Roam5;
    if(active==(other!=null))return;
    ResetRoamResult();
    var old=new[]{first.Value,count.Value,pickup.Value,pickupCount.Value};
    var values=active?range:other;
    if(active)other=old;else{other=null;range=old;}
    previousWild[0]=previousWild[1]=null;
    first.Value=values[0];count.Value=values[1];pickup.Value=values[2];pickupCount.Value=values[3];
    direction.Visible=buttonLabel.Visible=offset.Visible=offsetLabel.Visible=lead.Enabled=!active;
    roamAuto.Visible=roamLimit.Visible=roamTries.Visible=active;
    status.Text="";
    if(!active&&!reverse)guide.Text=UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm.");
    SelectTarget();LayoutSteps();
   };
  }
  void SelectRoam5(){
   ResetRoamResult();
   roamChecked=false;
   status.Text="";
   if(reverse)guide.Text=UI.T("天气和剧情会增加 PID 帧数\n双击结果带入生成器","Weather advances PID frames.\nDouble-click to use a result.");
   else guide.Text=Selected<0?UI.T("先选目标\n增大 PID 帧数\n可查看更多结果","Select a target.\nRaise PID count\nfor more results."):RoamDoor;
   LayoutSteps();
  }
  void ResetRoamResult(){
   roamActual=-1;roamMin=int.MaxValue;roamNext=0;roamTicket=0;roamCandidate=null;
   if(roamSearch!=null)roamSearch.Visible=false;
   status.ForeColor=SystemColors.ControlText;
  }
  void ClearStaleRoamMiss(){
   if(roamActual<0)return;
   ResetRoamResult();status.Text="";rail.Index=1;
  }
  // Keep the profile, template and actual IV stream. Rollover and verification
  // must not inherit the original nature, gender, ability, power or IV filters.
  uint[] RoamQuery(int j,bool shinyOnly){
   var q=(uint[])query.Clone();
   q[8]=q[9]=q[38]=0;q[10]=shinyOnly?3u:0u;q[45]&=3;
   for(int n=0;n<6;n++){q[14+n]=0;q[20+n]=31;}
   q[40]=data[j+6];q[41]=1;
   return q;
  }
  // PF's PID start is relative to the initial advances. Search forward
  // from the last target, independently of the generator's displayed range.
  int NextRoamFrame(int j){
   int floor=Math.Max((int)data[j]+1,roamMin);
   int basis=(int)(data[j]-data[j+4]);
   var q=RoamQuery(j,true);
   int end=Math.Min(1000001-basis,floor-basis+100000);
   roamCandidate=null;
   var rows=new uint[4096*11];
   for(int start=floor-basis;start<end;start+=4096){
    q[5]=(uint)start;q[6]=(uint)Math.Min(4096,end-start);
    int n=dsGenerate(q,q.Length,rows,4096);
    if(n<0)break;
    for(int k=0;k<n*11;k+=11){
     if(rows[k]<floor||rows[k+5]!=data[j+5]||rows[k+8]==0)continue;
     roamCandidate=new uint[11];Array.Copy(rows,k,roamCandidate,0,11);
     return (int)rows[k];
    }
   }
   return -1;
  }
  bool SelectNextRoam(int next){
   int j=Selected;
   var candidate=roamCandidate;
   if(j<0||candidate==null||candidate[0]!=next||candidate[8]==0||candidate[2]!=data[j+2]||
      candidate[6]!=data[j+6]||candidate[5]!=data[j+5]||!ds.Ready||ds.Id!=query[7])return false;
   int row=Array.FindIndex(order,k=>data[k]==next&&data[k+1]==candidate[1]&&data[k+6]==candidate[6]);
   if(row<0){
    // Add just this explicitly requested exception. Never rewrite filters
    // or regenerate thousands of unrelated rows to make it selectable.
    int index=data.Length;
    Array.Resize(ref data,index+11);Array.Copy(candidate,0,data,index,11);
    row=order.Length;Array.Resize(ref order,row+1);order[row]=index;
    foreach(DataGridViewColumn col in table.Columns)col.HeaderCell.SortGlyphDirection=SortOrder.None;
    table.RowCount=order.Length;
    summary.Text=order.Length.ToString("N0")+UI.T(" 条，含顺延异色"," results incl. next shiny");
   }
   table.CurrentCell=table[0,row];SelectTarget();
   return Selected==order[row];
  }
  string RoamTitle(int j){
   return names[data[j+2]-1]+"    PID  "+data[j+1].ToString("X8")+"\n"+
    UI.T("PID 帧 ","PID frame ")+data[j]+UI.T("    个体值帧 ","    IV frame ")+data[j+6];
  }
  bool RollRoamTarget(ref int j,ref int goal){
   int next=NextRoamFrame(j);
   if(next<0)return false;
   if(!SelectNextRoam(next))throw new IOException(UI.T("目标已变化，请重新生成","Target changed. Generate again."));
   j=Selected;goal=next;target.Text=RoamTitle(j);
   ResetRoamResult();
   status.Text=UI.T("自动顺延  PID 帧  ","Auto rollover  PID frame  ")+goal;
   return true;
  }
  void AdvanceRoamTarget(){
   if(Working||!Roam5||reverse||showDsSearch==null||Selected<0||roamActual<0||!run.Enabled||RestartAction5)return;
   if(roamNext>0){
    ulong ticket=roamTicket;
    if(SelectNextRoam(roamNext)&&run.Enabled&&!RestartAction5)RunRoam5(ticket);
    return;
   }
   int floor=Math.Max((int)data[Selected]+1,roamMin);
   showDsSearch();
   if(!reverse)return;
   if(order!=null){
    int next=Array.FindIndex(order,k=>data[k]>=floor);
    if(next>=0){
     table.CurrentCell=table[17,next];SelectTarget();return;
    }
   }
   table.CurrentCell=null;SelectTarget();
   guide.Text=UI.T("请扩大 PID 帧数或换启动时间\n再检索目标","Increase PID count or change the date.\nSearch again.");
  }
  void ShowRoamMiss(int j,int map){
   int goal=(int)data[j],diff=roamActual-goal;
   rail.Index=2;
   status.ForeColor=Color.Firebrick;
   status.Text=UI.T("未命中  目标 ","Miss  Target ")+goal+UI.T("  最近 ","  Closest ")+roamActual+" ("+(diff>0?"+":"")+diff+")";
   if(roamNext==0){
    roamNext=NextRoamFrame(j);
    roamSearch.Text=roamNext>0?UI.T("顺延 ","Try ")+roamNext:UI.T("返回检索器","Searcher");
    statusTip.SetToolTip(roamSearch,roamNext>0?
     UI.T("顺延到下一只异色，忽略其他筛选。","Try the next shiny, ignoring other filters."):
     UI.T("同一初始 Seed 下没有找到后续目标，换启动时间再试。","No later match found. Choose another time."));
   }
   bool early=roamMin>goal;
   live.Text=RoamHeader()+UI.T("\n当前 PID 帧  ","\nCurrent PID frame  ")+DistanceFrom(RoamOrigin,ds.Seed);
   ShowRoam5(map==344?0:3,(map==344?UI.T("已退回屋内","Back inside"):UI.T("已退回最后一句","Back at prompt"))+
    (roamNext>0?UI.T("\n顺延只看异色\n无需重启","\nTry the next shiny\nwithout restarting."):
     early?UI.T("\n选更高的 PID 帧\n或换启动时间","\nPick a later frame\nor a new time."):
     UI.T("\n可再试一次\n或换目标","\nRetry or choose\nanother target.")));
   run.Text=UI.T("再试一次","Retry");
   if(!roamSearch.Visible){roamSearch.Visible=true;LayoutSteps();}
  }
  void ShowRoam5(int phase,string hint){
   if(phase>=0)starterPicture.Image=roamImages[phase];
   guide.Text=hint;
  }
  void RefreshRoam5(int j){
   var r=ds.Reader.Route7(ds.Bytes);
   if(roamChecked&&(r==null||!r.Active)||roamActual>=0&&(r==null||!r.Pending||r.Player!=roamStartMap)){
    roamChecked=false;ResetRoamResult();status.Text="";rail.Index=1;LayoutSteps();
   }
   uint current=DistanceFrom(RoamOrigin,ds.Seed);
   if(current==uint.MaxValue||current>1000000)ClearStaleRoamMiss();
   else if(ds.Seed!=roamStartSeed)roamTicket=0;
   string header=RoamHeader();
   live.Text=header+UI.T("\nPID 帧  ","\nPID frame  ")+(current==uint.MaxValue?"—":current.ToString())+" / "+data[j];
   if(r==null||roamImages[0]==null||roamImages[1]==null||roamImages[3]==null||code[3]!='I'&&roamImages[2]==null){
    guide.Text=UI.T("此版本缺少等待画面","Missing guide for this version.");return;
   }
   if(r.Active){
    roamChecked=true;
    bool hit=r.Valid&&r.Species==data[j+2]&&r.Pid==data[j+1]&&r.Nature==data[j+10]&&r.Ivs==data[j+5];
    rail.Index=2;
    if(hit)live.Text=header+UI.T("\n生成 PID 帧  ","\nGenerated PID frame  ")+data[j];
    ShowRoam5(3,hit?UI.T("已命中\nPID、性格和\n个体值一致","Matched PID,\nnature and IVs."):
     UI.T("已生成\n请核对结果","Already generated.\nCheck the result."));
    status.ForeColor=hit?Color.DarkGreen:Color.Firebrick;
    status.Text=r.Valid?"PID  "+r.Pid.ToString("X8")+(hit?UI.T("  已命中","  Matched"):UI.T("  未命中，与目标不符","  Miss  Mismatch")):
     UI.T("等待游走数据","Waiting for roamer data");
    if(!hit&&dsClock.HasValue){retry5=true;run.Text=UI.T("按计划重启","Restart");run.Enabled=true;}
    return;
   }
   rail.Index=1;
   if(current==uint.MaxValue||current>1000000){
    guide.Text=UI.T("初始 Seed 不符\n请读取游戏","Seed mismatch.\nRead the game.");return;
   }
   if(current<data[j]-data[j+4]){guide.Text=GearHint5;return;}
   if(!r.Pending||(r.Player!=337&&r.Player!=344)){
    ShowRoam5(0,UI.T("请先完成屋内剧情\n站在门口","Finish the scene\ninside first."));return;
   }
   if(current>data[j]){
    if(roamSearch!=null)roamSearch.Visible=false;
    if(roamAuto.Checked){
     ShowRoam5(r.Player==344?0:3,UI.T("已过目标\n点击自动确认\n顺延到下一项","Past target.\nAuto confirm to\ntry the next PID."));
     run.Enabled=true;return;
    }
    ShowRoam5(r.Player==344?0:3,UI.T("已过目标\n请选择更高的\nPID 帧","Past target.\nChoose a later\nPID frame."));
    if(dsClock.HasValue){retry5=true;run.Text=UI.T("按计划重启","Restart");run.Enabled=true;}
    return;
   }
   if(roamActual>=0)ShowRoamMiss(j,r.Player);
   else ShowRoam5(r.Player==344?0:3,r.Player==344?RoamDoor:UI.T("停在最后一句\n不要按 A\n点击自动确认","Wait here.\nDo not press A.\nAuto confirm."));
   run.Enabled=true;
  }
  string RoamHeader(){
   return "TID "+(ds.Id&65535)+"   SID "+(ds.Id>>16)+SessionTimer5+UI.T("\n初始 Seed  ","\nInitial Seed  ")+RoamOrigin.ToString("X16");
  }

  // Only the text and prompt are stable outdoors. Rain, sprite movement and
  // the season must not enter the comparison. Indoors exclude the player's
  // sprite, but check the door, carpet and the dark area beyond the doorway.
  bool RoamScreen(int[] screen,int phase){
   var expected=roamPixels[phase];
   if(phase==0)return SameRegion(screen,expected,100,32,74,35,30)&&
    SameRegion(screen,expected,96,93,20,22,10)&&SameRegion(screen,expected,140,93,20,22,10)&&
    SameRegion(screen,expected,56,140,145,31,15);
   return SameRegion(screen,expected,10,152,224,30,12)&&SameRegion(screen,expected,237,175,13,12,44);
  }
  void CheckRoam5(){
   if(roamStop||IsDisposed||Steps.IsDisposed)throw new OperationCanceledException();
  }
  PartyReader.RoamRecord ReadRoam5(){
   CheckRoam5();
   if(!ds.Read()||ds.Id!=identity)throw new IOException(UI.T("无法核对 TID/SID","Check TID/SID."));
   var r=ds.Reader.Route7(ds.Bytes);
   if(r==null)throw new IOException(UI.T("无法读取游走数据","Cannot read roamer data."));
   return r;
  }
  async Task RoamWait(RoamStates states,int frames){
   while(frames>0){
    CheckRoam5();
    int chunk=Math.Min(90,frames);
    await states.Step(0,chunk);frames-=chunk;
   }
  }
  async Task RoamExit(RoamStates states,int route){
   if(!RoamScreen(await states.Screen(),0))throw new IOException(UI.T("请在屋内门口关闭菜单","Close menus at the exit."));
   // Check the restored picture before advancing. The first rendered
   // frame after a load can still be incomplete in melonDS.
   await RoamWait(states,route);
   CheckRoam5();
   await states.Step(128,5);
   await RoamWait(states,90);
   int previous=0;
   for(int phase=1;phase<=3;phase++){
    if(phase==2&&code[3]=='I')continue; // Italian combines the last two lines.
    ShowRoam5(phase,UI.T("正在核对剧情","Checking scene"));
    int elapsed=0;
    while(true){
     var screen=await states.Screen();
     if(RoamScreen(screen,phase))break;
     if(elapsed>=(phase==1?2100:previous==1?1080:240)){
#if NDS_ROAM_TEST
      RoamTrace(phase,screen);
#endif
      throw new IOException(UI.T("未识别等待画面","Dialogue not recognized."));
     }
     // The cry appears before the weather animation ends. Only repeat an
     // ignored press when the previous fully printed line is still visible.
     if(previous>0&&elapsed>0&&elapsed%48==0&&RoamScreen(screen,previous)){
      CheckRoam5();await states.Step(1,4);
     }
     int group=phase==1?48:12;
     await RoamWait(states,group);elapsed+=group;
    }
    var scene=ReadRoam5();
#if NDS_LAB
    Console.WriteLine("scene={0} elapsed={1} frame={2}",phase,elapsed,DistanceFrom(RoamOrigin,ds.Seed));
#endif
    if(!scene.Pending||scene.Player!=337)throw new IOException(UI.T("请核对剧情进度","Check story progress."));
    if(phase==3){await RoamWait(states,12);break;}
    previous=phase;
    await RoamWait(states,phase==2||code[3]=='I'?8+route*3:8);
    await states.Step(1,4);await RoamWait(states,12);
   }
   await states.Save(true);
  }
  // Recover the generation frame from the actual record, independently of
  // the user's filters. The live PID RNG is already further along.
  int RoamFrame5(int j,PartyReader.RoamRecord r,uint now){
   var q=RoamQuery(j,false);
   uint basis=data[j]-data[j+4];
   if(now<basis||now>1008192)return -1;
   q[6]=Math.Min(4096u,now-basis+1);
   q[5]=now-basis+1-q[6];
   var rows=new uint[q[6]*11];
   int total=dsGenerate(q,q.Length,rows,(int)q[6]),found=-1;
   for(int n=0;n<total*11;n+=11)if(rows[n+1]==r.Pid&&rows[n+10]==r.Nature&&rows[n+5]==r.Ivs){
    if(found>=0)return -1;
    found=(int)rows[n];
   }
   return found;
  }
  struct RoamTrial {
   internal int Press,Generated;
  }
  async Task<RoamTrial> RoamAttempt(RoamStates states,int j,int delay){
   await RoamWait(states,delay);
   var pre=ReadRoam5();
   if(!pre.Pending||pre.Player!=337||!RoamScreen(await states.Screen(),3))
    throw new IOException(UI.T("请停在图中最后一句","Wait at the final dialogue."));
   uint before=DistanceFrom(RoamOrigin,ds.Seed);
   if(delay==0&&before>data[j])throw new IOException(UI.T("出门后已过目标，请选更高的 PID 帧","Past target. Select a later PID frame."));
   live.Text=RoamHeader()+UI.T("\n按 A 时的 PID 帧  ","\nPID frame at A  ")+before;
   CheckRoam5();
#if NDS_ROAM_TEST
   Console.WriteLine("input {0} {1:X16}",before,ds.Seed);
#endif
   await states.Step(1,4);
   for(int i=0;i<15;i++){
    await RoamWait(states,60);
    var r=ReadRoam5();
#if NDS_ROAM_TEST
    Console.WriteLine("check {0} event={1} active={2} map={3} valid={4} PID={5:X8}",i,r.Event,r.Active,r.Map,r.Valid,r.Pid);
#endif
    if(i<2&&r.Pending&&RoamScreen(await states.Screen(),3)){
     before=DistanceFrom(RoamOrigin,ds.Seed);
     live.Text=RoamHeader()+UI.T("\n按 A 时的 PID 帧  ","\nPID frame at A  ")+before;
     CheckRoam5();
#if NDS_ROAM_TEST
     Console.WriteLine("input {0} {1:X16}",before,ds.Seed);
#endif
     await states.Step(1,4);
    }
    if(!r.Valid||r.Event!=3||r.Player!=337)continue;
    if(r.Ivs!=data[j+5])throw new IOException(UI.T("个体值不符，请核对个体值帧","IVs differ. Check IV frame."));
    uint now=DistanceFrom(RoamOrigin,ds.Seed);
    int got=RoamFrame5(j,r,now);
#if NDS_LAB
    Console.WriteLine("wait={0} A={1} now={2} got={3} PID={4:X8} nature={5} IV={6:X8} target={7}",delay,before,now,got,r.Pid,r.Nature,r.Ivs,data[j]);
#endif
    if(got<0||got<before||r.Species!=data[j+2])throw new IOException(UI.T("无法核对游走 PID 帧","Cannot verify PID frame."));
    if(got==data[j]&&(r.Pid!=data[j+1]||r.Nature!=data[j+10]))throw new IOException(UI.T("目标 PID 或性格不符","PID or nature mismatch."));
    return new RoamTrial{Press=(int)before,Generated=got};
   }
#if NDS_ROAM_TEST
   RoamTrace(4,await states.Screen());
#endif
   throw new IOException(UI.T("未读到游走结果","No roamer record."));
  }
  // Keep the indoor restore point. Move only the replaceable outdoor
  // checkpoint so long waits are paid once, not again on every attempt.
  async Task ApproachRoam5(RoamStates states,int goal,int cost){
   await states.Load(true);
   ReadRoam5();
   uint current=DistanceFrom(RoamOrigin,ds.Seed);
   int reserve=2*Math.Max(120,cost);
   int stop=goal-reserve;
   if(current>=stop)return;
   while(current<stop){
    CheckRoam5();
    live.Text=RoamHeader()+UI.T("\nPID 帧  ","\nPID frame  ")+current+" / "+goal;
    await RoamWait(states,Math.Min(450,stop-(int)current));
    var scene=ReadRoam5();
    uint next=DistanceFrom(RoamOrigin,ds.Seed);
    if(!scene.Pending||scene.Player!=337||next<=current||next>=goal-reserve/2)return;
    current=next;
   }
   if(RoamScreen(await states.Screen(),3)){
    await states.Save(true);
#if NDS_LAB
    Console.WriteLine("checkpoint={0} target={1}",current,goal);
#endif
   }
  }
  async Task<bool> DriveRoam5(RoamStates states,int j,ulong ticket){
   await states.Begin(ticket);await states.Pause();
   var r=ReadRoam5();
   ulong initial;int start;
   if(!ds.Reader.InitialSeed(ds.Bytes,out initial,out start)||initial!=RoamOrigin)
    throw new IOException(UI.T("请重新核对初始 Seed","Recheck initial Seed."));
   int goal=(int)data[j];
   if(start>goal&&!roamAuto.Checked)throw new IOException(UI.T("已过目标，请选更高的 PID 帧","Select a later PID frame."));
   bool outside=r.Player==337;
   if(!r.Pending||!outside&&r.Player!=344||!RoamScreen(await states.Screen(),outside?3:0))
    throw new IOException(UI.T("请停在图中位置并关闭菜单","Close menus at the scene shown."));
   CheckRoam5();
   bool reuse=ticket!=0&&states.Has(true)&&roamStartMap==r.Player&&roamStartSeed==ds.Seed;
   roamStartMap=r.Player;roamStartSeed=ds.Seed;
   // Slot 0 always belongs to this click, even if we started outdoors.
   // Slot 1 can advance without ever losing the user's original position.
   await states.Save(false);
   if(reuse){
    await states.Load(true);
    var saved=ReadRoam5();
    // The starting Seed was verified above. InitialSeed's 8192-frame
    // discovery window does not apply to a known Seed and a long wait.
    uint resumed=DistanceFrom(RoamOrigin,ds.Seed);
    if(!saved.Pending||saved.Player!=337||resumed<start||resumed>goal||!RoamScreen(await states.Screen(),3)){
     await states.Load(false);reuse=false;
    }
#if NDS_LAB
    if(reuse)Console.WriteLine("resume={0} target={1}",resumed,goal);
#endif
#if NDS_ROAM_TEST
    labResumed=reuse;
#endif
   }
   if(!reuse){
    if(outside)await states.Save(true);else await RoamExit(states,0);
   }
   if(roamAuto.Checked){
    ReadRoam5();
    uint promptFrame=DistanceFrom(RoamOrigin,ds.Seed);
    if(promptFrame>1000000)throw new IOException(UI.T("请重新核对初始 Seed","Recheck initial Seed."));
    if(promptFrame>goal||data[j+8]==0){
     roamMin=(int)promptFrame;
     if(!RollRoamTarget(ref j,ref goal))throw new IOException(UI.T("没有后续目标，请换启动时间","No later match. Choose another time."));
    }
   }
   int delay=0,low=-1,high=-1,lower=0,upper=0,last=-1,stride=1,route=0;
   int limit=(int)roamTries.Value,bestPress=0;
   for(int attempt=1;attempt<=limit;attempt++){
    CheckRoam5();
    ShowRoam5(3,UI.T("自动确认","Auto confirm")+"\n"+attempt+" / "+limit);
    var trial=await RoamAttempt(states,j,delay);
    int got=trial.Generated;
    if(got==goal)return true;
    if(roamActual<0||Math.Abs(got-goal)<Math.Abs(roamActual-goal)){
     roamActual=got;
     bestPress=goal-(got-trial.Press);
    }
    roamMin=Math.Min(roamMin,got);
    status.Text=UI.T("未命中  目标 ","Miss  Target ")+goal+UI.T("  实际 ","  Actual ")+got;
    if(attempt==limit)break;
    if(attempt==1&&goal-got>1200){
     await ApproachRoam5(states,goal,got-trial.Press);
     await states.Load(true);
     continue;
    }
    // Bracket the target using observed outcomes. Weather can produce a
    // plateau, so increase the spacing on repeated hits. All delays here
    // are emulator frames, never treated as a fixed PID RNG offset.
    if(got<goal){low=delay;lower=got;}else{high=delay;upper=got;}
    if(low<0&&high>0){
     // A calibrated first press on a different route may be too late.
     delay=Math.Max(0,high-(got-goal));
     await states.Load(true);
     continue;
    }
    if(high>=0&&(low<0||high-low<=1)){
     if(roamAuto.Checked){
      if(!RollRoamTarget(ref j,ref goal))break;
#if NDS_LAB
      Console.WriteLine("rollover={0} attempt={1}/{2}",goal,attempt,limit);
#endif
      if(got==goal){
       var record=ReadRoam5();
       if(record.Valid&&record.Species==data[j+2]&&record.Pid==data[j+1]&&
          record.Nature==data[j+10]&&record.Ivs==data[j+5])return true;
       throw new IOException(UI.T("目标 PID 或性格不符","PID or nature mismatch."));
      }
      if(goal-got>1200)await ApproachRoam5(states,goal,got-trial.Press);
      await states.Load(true);
      low=high=last=-1;stride=1;route=delay=0;
      continue;
     }
     // Do not discard a long outdoor wait just to change the exit by
     // one frame. Preserve it for a later target instead.
     if(outside||low<0&&route>0||trial.Press-start>2400)break;
     await states.Load(false);
     await RoamExit(states,++route);
     // Adjacent inputs skipped the target. Change the exit and dialogue,
     // keep the closest measured cost after A and re-read the new prompt.
     // The estimated wait is a starting point, never proof of a hit.
     ReadRoam5();
     uint prompt=DistanceFrom(RoamOrigin,ds.Seed);
     if(prompt>goal)break;
     delay=prompt<bestPress?bestPress-(int)prompt:0;
     low=high=last=-1;stride=1;
     continue;
    }
    stride=last==got?Math.Min(stride*2,256):1;
    if(high<0)delay=low+Math.Max(stride,Math.Min(goal-got,1200));
    else if(last!=got&&Math.Abs(goal-got)<=12){
     // Near a hit, try the measured correction before bisecting. The
     // global interpolation margin can otherwise step over a close match.
     delay=Math.Max(low+1,Math.Min(high-1,delay+(goal-got)));
    }else{
     // Interpolate only within observed bounds. Force progress even on
     // repeated frames or a large jump between adjacent outcomes.
     int width=high-low;
     int estimate=last==got?width/2:(int)Math.Round((double)width*(goal-lower)/(upper-lower));
     int margin=Math.Max(1,width/10);
     delay=low+Math.Max(margin,Math.Min(width-margin,estimate));
    }
    last=got;
    await states.Load(true);
   }
   return false;
  }
  async void RunRoam5(ulong ticket=0){
   if(Working||reverse||Selected<0)return;
   int j=Selected;
   roamBusy=true;roamStop=false;
   ResetRoamResult();LayoutSteps();rail.Index=1;
   bool hit=false;
   string message="";
   try{
    LockDs(true);roamTries.Enabled=roamAuto.Enabled=false;run.Text=UI.T("停止","Stop");run.Enabled=true;
    status.Text=UI.T("未命中时自动回退","Restore on miss");
    using(var states=new RoamStates(ds)){
     try{hit=await DriveRoam5(states,j,ticket);CheckRoam5();}
     catch(OperationCanceledException){hit=false;message=UI.T("已停止","Stopped.");}
     catch(Exception ex){hit=false;message=ex.Message;}
     if(!IsDisposed)run.Enabled=false;
     if(!hit&&message==""&&roamActual>=0&&states.Has(true))roamTicket=BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0);
     await states.Finish(hit,roamTicket);
    }
   }catch(Exception ex){hit=false;message=ex.Message;}
   finally{
    roamBusy=false;
    if(!IsDisposed&&!Steps.IsDisposed){
     if(hit||message!="")ResetRoamResult();
     ds.Read();roamTries.Enabled=roamAuto.Enabled=true;
     if(hit)fieldSound.Hit(this,code,null);
     LockDs(false);lead.Enabled=false;
     if(!hit&&message!="")status.Text=message;
    }
   }
  }
 }
}
