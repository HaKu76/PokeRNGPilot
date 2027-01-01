// Hidden route and real Slot 8 restore on a separate game save per gift.
#if NDS_LAB
using System;
using System.IO;
using System.Diagnostics;

public partial class Pilot {
 static string GiftFolder(int dex,string version){
  if(dex==245&&version.StartsWith("IP")&&Environment.GetEnvironmentVariable("PRP_BURNED_TOWER")=="1")return "story-245-tower-"+version;
  if(Environment.GetEnvironmentVariable("PRP_VERMILION")=="1")return "story-"+dex+"-release-"+version;
  if(dex==244&&Environment.GetEnvironmentVariable("PRP_TOWER_REDRAW")=="1")return "route-redraw-244-"+version;
  if(dex==147&&Environment.GetEnvironmentVariable("PRP_SHRINE")=="1")return "story-147-shrine-"+version;
  string z=Environment.GetEnvironmentVariable("PRP_ELECTRODE_Z");
  if(dex==101&&(z=="14"||z=="16"))return "story-101-z"+z+"-"+version;
  if(Environment.GetEnvironmentVariable("PRP_CELADON")=="1")return "story-"+dex+"-celadon-"+version;
  if((dex==483||dex==484)&&Environment.GetEnvironmentVariable("PRP_FIRST_PILLAR")=="1")return "story-"+dex+"-first-"+version;
  if(dex==490&&Environment.GetEnvironmentVariable("PRP_MANAPHY_EGG")=="1")return "story-490-egg-"+version;
  if(dex==484&&version.StartsWith("CPU"))return "story-484-chain-"+version;
  if(dex==487&&Environment.GetEnvironmentVariable("PRP_ORIGIN")=="1")return "story-487-origin-"+version;
  return "story-"+(dex==175?"":dex+"-")+version;
 }
 sealed partial class FieldWindow {
  void WaitLakeTarget(){
   for(int i=0;i<700;i++){
    if(!ds.Read())throw new IOException("Lost field data at Lake of Rage");
    uint left=Distance(DsGoal());
    if(left==0&&ds.Reader.ReadyForSurfBattle(ds.Bytes,data[Selected+2]))return;
    if(left>1000000)break;
    Frames(2);
   }
   throw new IOException("Surf encounter unavailable at target frame");
  }
  void CheckCryBattle4(){
   string wanted=data[Selected+2]+" "+data[Selected+1]+" "+PartyIvs(data[Selected+5]);

   if(SurfBattle4){
    bool lapras=data[Selected+2]==131;
    if(!lapras){TapLab(6);Frames(24);}
    if(!ds.Read())throw new IOException("Lake read failed");
    if(!CryBattle4||offset.Value!=0||ds.Id!=plannedTrainer||Distance(DsGoal())>1000000)throw new IOException("Invalid lake target");
    Rejected(lapras?"Lapras out of reach":"Gyarados out of reach");
    Console.WriteLine("Surf checkpoint {0:X8}",ds.Seed);
    CheckLakeRollback("lake approach",()=>{
     if(lapras){TapLab(6);Frames(18);}
     WaitLakeTarget();
     Snapshot(ScreenNow(),302);
     if(!ds.Read()||Distance(DsGoal())!=0||!ds.Reader.ReadyForSurfBattle(ds.Bytes,data[Selected+2]))throw new IOException("Lake target moved");
     Console.WriteLine("Cry: {0} {1:X8}, TID {2} SID {3}",StaticSceneKey(),ds.Seed,ds.Id&65535,ds.Id>>16);
     TapLab(0);
     try{Turbo(true);Frames(TowerRelease4?1100:650);}finally{Turbo(false);}
     if(!ds.Read()||!Opponent4(ResultSlots()[8])||DsRecord(ResultSlots()[8])!=wanted)
      throw new IOException("Manual lake mismatch: "+ResultSlots()[8]);
     Console.WriteLine("Manual opponent: "+ResultSlots()[8]);
    },screen=>lapras?ds.Reader.JohtoPosition(ds.Bytes,154,17,89,0):ds.Reader.JohtoPosition(ds.Bytes,88,525,72,0));
    if(lapras){TapLab(6);Frames(18);}
    WaitLakeTarget();
    RefreshDs();
    if(!run.Enabled)throw new IOException("Auto Confirm unavailable at lake target: "+status.Text);
    ConfirmBattleLab(wanted);return;
   }
   if(data[Selected+2]==143){
    // Fixture opens on the map with the radio dial saved at the top.
    TapLab(10);Frames(55);TapLab(7);Frames(18);TapLab(7);Frames(18);
    TapLab(0);Frames(170);TapLab(5);Frames(20);TapLab(0);Frames(220);
    Snapshot(ScreenNow(),300);
    TapLab(1);Frames(150);TapLab(1);Frames(180);TapLab(1);Frames(65);
    TapLab(0);Frames(220);
    if(!ds.Read())throw new IOException("Route 11 read failed");
    Snapshot(ScreenNow(),301);
   }
   if(VermilionRelease4){
    try{
     Turbo(true);
     Frames(100);TapLab(7,28);Frames(480);
     Snapshot(ScreenNow(),300);
     if(!ds.Read()||ReleaseRecord4!="-")throw new IOException("Expected Vermilion outside fan club");
     Console.WriteLine("Outside fan club {0:X8}",ds.Seed);
     int pages=code[3]=='J'||code[3]=='D'?10:code[3]=='F'?9:8;
     for(int i=1;i<pages;i++){TapLab(0);Frames(115);}
    }finally{Turbo(false);}
    if(!ds.Read())throw new IOException("Steven unavailable");
    Console.WriteLine("Steven portrait {0:X8}",ds.Seed);
   }else if(EonLegend4(data[Selected+2])){
    // Pewter City's wandering NPCs advance the RNG until the first interaction.
    for(int i=0;i<900;i++){
     if(!ds.Read()||!ds.Reader.InPewterEvent(ds.Bytes,data[Selected+2]))throw new IOException("Pewter event unavailable");
     uint left=Distance(DsGoal());
     if(left==0||left>1000000)break;
     Frames(2);
    }
   }
   if(data[Selected+2]==185){
    // Wandering NPCs run until the interaction locks the overworld.
    TapLab(0);Frames(240);
    if(!ds.Read())throw new IOException("Route 36 read failed");
    if(Distance(DsGoal())!=0)throw new IOException("NPC movement changed the planned frame");
   }
   if(!CryBattle4||offset.Value!=(TowerRelease4&&data[Selected+2]==244?5:BirdRelease4?(146-data[Selected+2])*5:0)||ds.Id!=plannedTrainer||Distance(DsGoal())!=(SinnohRelease4&&!BirdRelease4?4u:0u))
    throw new IOException("Unexpected field Seed or target: "+ds.Seed.ToString("X8"));
   var expected=TopPixels(starterPicture.Image);
   if(data[Selected+2]>=377&&data[Selected+2]<=379&&ds.Reader.PlatinumMap(ds.Bytes)!=588+2*(379-data[Selected+2]))
    throw new IOException("Wrong ruins map");
   if(data[Selected+2]>=377&&data[Selected+2]<=379&&
      ds.Reader.PlatinumRuinsState(ds.Bytes,ds.Reader.PlatinumMap(ds.Bytes))!=270)
    throw new IOException("Statue not activated");
   if(JohtoLegend4){
    TapLab(5);Frames(24);
    Rejected("facing away from "+(data[Selected+2]==144?"Articuno":data[Selected+2]==245?"Suicune":data[Selected+2]==145?"Zapdos":data[Selected+2]==150?"Mewtwo":"Moltres"));
    TapLab(6);Frames(24);
    if(!ds.Read())throw new IOException("No data after turn");
   }else if(data[Selected+2]==101){
    TapLab(6);Frames(24);
    Rejected("facing away from Electrode");
    TapLab(4);Frames(24);
    if(!ds.Read())throw new IOException("No data after turn");
   }else if(TowerRelease4){
    TapLab(6);Frames(24);Rejected("wrong facing");
    TapLab(5);Frames(24);
   }else if(FloorTrap4){
    if(direction.SelectedIndex!=1||!ds.Reader.ReadyForTrap(ds.Bytes,data[Selected+2]))throw new IOException("Wrong trap or key");
    TapLab(5);Frames(24);
    Rejected("facing away from trap");
    TapLab(6);Frames(24);if(!ds.Read())throw new IOException("No field data after turning");
   }else Rejected("before cry");
   if(data[Selected+2]==185){
    for(int page=0;page<2;page++){
     TapLab(0);Frames(240);Rejected(page==0?"watering":"before attack text");
    }
    TapLab(0);Frames(230);
   }else if(data[Selected+2]==479){
    TapLab(0);Frames(300);Rejected("TV introduction");
    TapLab(0);Frames(300);Rejected("TV question");
   }
   if(data[Selected+2]==486){
    try{
     Turbo(true);
     for(int page=0;page<7;page++){TapLab(0);Frames(240);}
    }finally{Turbo(false);}
    Rejected("statue ellipsis");
    TapLab(0);Frames(240);
   }else if(data[Selected+2]==483||data[Selected+2]==484){
    TapLab(6);Frames(20);
    if(version==2){
     int map=ds.Reader.PlatinumMap(ds.Bytes);
     if(map!=(data[Selected+2]==483?584:585))throw new IOException("Unexpected rift map "+map);
     if(ds.Reader.PlatinumRiftUsed(ds.Bytes,map))throw new IOException("Rift already spent");
     if(map==585&&!ds.Members[7].StartsWith("483 3965448345 70 212152678 "))throw new IOException("Missing captured Dialga");
     if(map==585)Console.WriteLine("After Dialga capture: "+ds.Members[7]);
     TapLab(0);Frames(300);Rejected("rift introduction");
     TapLab(0);Frames(160);Rejected("rift name");
     TapLab(0);Frames(160);Rejected("rift question");
     TapLab(0);Frames(180);
    }else{TapLab(6);Frames(190);}
   }else if(BirdRelease4){
    for(int j=0;j<9;j++){TapLab(0);Frames(100);}
    Rejected("before final line");
    TapLab(0);Frames(120);
   }else if(SinnohRelease4){
    TapLab(0);Frames(180);
    if(data[Selected+2]==481){Rejected("portrait");TapLab(0);Frames(160);}
   }else if(!TowerRelease4&&!JohtoLegend4&&!FloorTrap4&&data[Selected+2]!=101&&data[Selected+2]!=185){TapLab(0);Frames(data[Selected+2]==479?280:data[Selected+2]==143?220:102);}
   Snapshot(ScreenNow(),302);
   if(!ds.Read())throw new IOException("No field data before battle");
   if(!BattlePrompt4(ScreenNow(),expected))throw new IOException("Battle prompt not ready");
   if(Distance(DsGoal())!=0)throw new IOException("Battle frame changed: "+ds.Seed.ToString("X8"));
   if(DsRecord(ResultSlots()[8])!=null)throw new IOException("Opponent already present: "+ResultSlots()[8]);
   RefreshDs();
   Console.WriteLine("Cry: {0} {1:X8}, TID {2} SID {3}",StaticSceneKey(),ds.Seed,ds.Id&65535,ds.Id>>16);
   if(TowerRelease4&&Environment.GetEnvironmentVariable("PRP_TOWER_REDRAW")=="1"){
    int extra=1;
    if(run.Enabled||ds.Reader.TowerExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed)!=extra||
       !guide.Text.Contains(UI.T("路线重抽多过 "+extra+" 帧",extra+" extra advance")))
     throw new IOException("Route redraw not blocked");
    var before=ds.Seed;
    SubmitDs();
    for(int j=0;checkingChoice&&j<120;j++)Pump(10);
    if(Working||checkingChoice||!ds.Read()||ds.Seed!=before||!BattlePrompt4(ScreenNow(),expected))
     throw new IOException("Unexpected input on redraw");
    string actual=ds.Seed==0x070A06D0u?"244 497380413 677725499":"244 1783665778 357061799";
    CheckLakeRollback("redraw",()=>{
     TapLab(5);
     try{Turbo(true);Frames(TowerRelease4?1100:650);}finally{Turbo(false);}
     if(!ds.Read()||DsRecord(ResultSlots()[8])!=actual||actual==wanted)
      throw new IOException("Unexpected redraw result "+ResultSlots()[8]);
     Console.WriteLine("Manual redraw: "+actual);
    },screen=>BattlePrompt4(screen,expected)&&!ReleaseUnavailable4&&ds.Reader.TowerExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed)==1,false);
    Console.WriteLine("Verified redraw guard and restore");
    return;
   }
   if(BirdRelease4&&Environment.GetEnvironmentVariable("PRP_BIRD_REDRAW")=="1"){
    int extra=ds.Seed==0x806663a6u?2:1;
    if(run.Enabled||ds.Reader.BirdExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed)!=extra||
       !guide.Text.Contains(UI.T("预计多过 "+extra+" 帧",extra+" extra advance")))
     throw new IOException("Route redraw not blocked");
    var before=ds.Seed;
    SubmitDs();
    for(int j=0;checkingChoice&&j<120;j++)Pump(10);
    if(Working||checkingChoice||!ds.Read()||ds.Seed!=before||!BattlePrompt4(ScreenNow(),expected))
     throw new IOException("Unexpected input on redraw");
    // PF frames 8 at 070A141F, 7 at 070A06C1 and 12 at 070A06DB.
    string actual=extra==2?"145 2337891882 550706871":data[Selected+2]==145?"145 3583307685 633261601":"144 3693848492 108352713";
    CheckLakeRollback("redraw",()=>{
     TapLab(0);
     try{Turbo(true);Frames(TowerRelease4?1100:650);}finally{Turbo(false);}
     if(!ds.Read()||DsRecord(ResultSlots()[8])!=actual||actual==wanted)
      throw new IOException("Unexpected redraw result "+ResultSlots()[8]);
     Console.WriteLine("Manual redraw: "+actual);
    },screen=>BattlePrompt4(screen,expected)&&!ReleaseUnavailable4&&!ds.Reader.BirdSequenceReady(ds.Bytes,data[Selected+2],(uint)ds.Seed),false);
    Console.WriteLine("Verified redraw guard and restore");
    return;
   }
   CheckLakeRollback(RoamerRelease4?"released":"battle started",()=>{
    TapLab(TowerRelease4?5:FloorTrap4?6:0);
    try{Turbo(true);Frames(TowerRelease4?1100:650);}finally{Turbo(false);}
    if(!ds.Read()||!Opponent4(ResultSlots()[8])||DsRecord(ResultSlots()[8])!=wanted)
     throw new IOException("Manual opponent mismatch: "+ResultSlots()[8]);
    Console.WriteLine((RoamerRelease4?"Manual release: ":"Manual opponent: ")+ResultSlots()[8]);
   },screen=>BattlePrompt4(screen,expected));
   ConfirmBattleLab(wanted);
  }
  void ConfirmBattleLab(string wanted){
   SubmitDs();
   var elapsed=Stopwatch.StartNew();
   while((checkingChoice||Working)&&elapsed.ElapsedMilliseconds<22000){Pump(30);PollDs();}
   Pump(350);PollDs();
   ulong cursor=ticks.ReadUInt64(8);
   Pump(550);PollDs();
   if(checkingChoice||Working||!ds.Read()||!Opponent4(ResultSlots()[8])||DsRecord(ResultSlots()[8])!=wanted||
      ticks.ReadUInt64(8)!=cursor||status.Text!=VerifiedText||run.Enabled||rail.Index!=2||
      File.Exists(pilot.Home.DsChannel+".pause"))throw new IOException("Battle verification failed: "+status.Text+" "+ResultSlots()[8]);
   Console.WriteLine((RoamerRelease4?"Auto release: ":"Auto opponent: ")+ResultSlots()[8]);
   Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
  }
  // Only for the lab trainer. Enter both word pairs with the game menus.
  void OpenWords4(){
   for(int i=0;i<16;i++){
    int[] screen=ScreenNow();
    int c=screen[52*256+121];
    if(((c>>16)&255)>220&&((c>>8)&255)>175&&(c&255)<130&&screen[43*256+112]==screen[36*256+100]){
     Frames(30);
     return;
    }
    TapLab(0);Frames(94);
   }
   throw new IOException("No word input screen");
  }
  void EnterWords4(int speciesId){
   string key=code.Substring(3)+" "+speciesId+" ";
   var line=Array.Find(File.ReadAllLines(@"tests\fixtures\johto\words.txt"),p=>p.StartsWith(key));
   if(line==null)throw new IOException("Missing word order for "+key);
   string[] fields=line.Split();
   for(int i=0;i<4;i++){
    if(i%2==0)OpenWords4();
    else{TapLab(4);Frames(18);}
    int group=int.Parse(fields[2+i*2]),index=int.Parse(fields[3+i*2]);
    TapLab(0);Frames(51);
    for(int j=0;j<group/3;j++){TapLab(7);Frames(15);}
    if(group%3!=0){TapLab(group%3==1?4:5);Frames(15);}
    TapLab(0);Frames(51);
    for(int j=0;j<index/10;j++){TapLab(8);Frames(30);}
    // The last R scroll stops at a full five-row viewport.
    int[] totals={1,0,0,0,138,38,code.EndsWith("E")?33:38,102,104,47,0,23};
    int top=Math.Min(index/10*5,Math.Max(0,(totals[group]+1)/2-5));
    for(int j=0;j<index/2-top;j++){TapLab(7);Frames(15);}
    if(index%2!=0){TapLab(4);Frames(15);}
    Snapshot(ScreenNow(),310+i);
    TapLab(0);Frames(54);
    if(i%2==1){
     TapLab(7);Frames(15);
     TapLab(0);Frames(40);
     TapLab(0);Frames(165);
    }
   }
  }
  void CheckGift4(int speciesId){
   bool fossil=query[2]==1,egg=GiftEgg4;
   bool pewter=fossil&&ds.Version>=3;
   bool dpEevee=speciesId==133&&ds.Version<2;
   bool repeat=Aide4&&Environment.GetEnvironmentVariable("PRP_REPEAT_AIDE")=="1";
   int count=ds.Version==2?5:SinjohGift4||egg||pewter||dpEevee||Bill4||JohtoNpcGift4||GameCorner4?1:0;
   if(!GiftScene4||GiftEgg4!=egg||ds.Id!=plannedTrainer||ds.Reader.PartyCount4(ds.Bytes)!=count||
      offset.Value!=0||!continue4.Matched||data[Selected+2]!=speciesId)
    throw new IOException("Wrong party, gift or launch");
   var expected=TopPixels(starterPicture.Image);
   bool ready=false;
   try{
    Turbo(true);
    if(repeat){
     for(int i=0;i<(code.EndsWith("E")?3:4);i++){TapLab(0);Frames(135);}
     if(!ds.Read()||ds.Reader.AidePrompt4(ds.Bytes)!=1)throw new IOException("Missing first question");
     TapLab(7);Frames(28);
     TapLab(0);Frames(125);
     for(int i=0;i<("FJS".Contains(code.Substring(3))?4:3);i++){TapLab(0);Frames(104);}
     if(!ds.Read()||ds.Reader.PartyCount4(ds.Bytes)!=count||ds.Reader.AidePrompt4(ds.Bytes)!=0)
      throw new IOException("Did not decline the egg");
     Console.WriteLine("Declined first offer");
    }
    if(!fossil||pewter||ds.Version==2){
     if(pewter){TapLab(7);Frames(16);}
     if(ds.Version==2){TapLab(1);Frames(90);} // dismiss the journal if present
     Turbo(false);
     // NPCs can advance the stream even with an identical boot and save.
     uint start=(uint)ticks.ReadUInt64(8);
     uint approach=data[Selected];
     if(OakGift4){
      if(approach<4)throw new IOException("Not enough frames for Oak's preview");
      approach-=4;
     }
     while(true){
      if(!ds.SampleSeed())throw new IOException("Lost field Seed");
      uint frame=DistanceFrom(continue4.Seed,ds.Seed);
      if(frame==approach){
       if(OakGift4)Console.WriteLine("Before Oak preview: "+frame);
       break;
      }
      if(frame>approach||unchecked((uint)ticks.ReadUInt64(8)-start)>1200)
       throw new IOException("Field at frame "+frame+", no input sent");
      Frames(1);
     }
    }
    bool jp=code.EndsWith("J");
    if(StevenGift4){
     TapLab(6);Frames(30);
     TapLab(4);Frames(30);
    }
    if(Primo4){Turbo(true);EnterWords4(speciesId);}
    int menuPage=Environment.GetEnvironmentVariable("PRP_CELADON")=="1"?("JD".Contains(code.Substring(3))?3:2):jp?3:"FI".Contains(code.Substring(3))?1:2;
    int npcPages=OakGift4?2:speciesId==72?(code.EndsWith("D")?7:jp||code.EndsWith("S")?6:5):(speciesId==236?"JDI":"I").Contains(code.Substring(3))?4:3;
    if(SinjohGift4){
     TapLab(6);Frames(220);
     // In German, Cynthia's Giratina introduction spans two pages.
     if(code.EndsWith("D")&&speciesId==487){TapLab(0);Frames(220);}
     if(!ds.Read()||ds.Reader.SinjohChoice(ds.Bytes)!=0||GiftPrompt4(ScreenNow(),expected))throw new IOException("Accepted selection page");
     Snapshot(ScreenNow(),301);
     Rejected("previous page");
     Turbo(true);TapLab(0);Frames(8700);
     if(!ds.Read()||ds.Reader.SinjohChoice(ds.Bytes)!=speciesId)throw new IOException("Wrong Mystri choice");
     Console.WriteLine("Mystri choice "+speciesId);
    }
    int pages=SinjohGift4?0:pewter?(code.EndsWith("F")?2:3):JohtoNpcGift4?npcPages:GameCorner4?menuPage+2:Bill4?("JDF".Contains(code.Substring(3))?9:7):speciesId==490?4:speciesId==137?(jp?8:7):speciesId==447?(jp?5:6):repeat?1:Aide4?(code.EndsWith("E")?3:4):dpEevee?8:Primo4?("JFI".Contains(code.Substring(3))?3:4):fossil?5:speciesId==440?3:egg?7:jp?16:13;
    if(StevenGift4){
     menuPage=code.EndsWith("S")?9:code.EndsWith("E")?10:11;
     pages=menuPage+("JDI".Contains(code.Substring(3))?2:1);
    }
    for(int page=1;page<=pages;page++){
     if(StevenGift4&&page==menuPage+1){
      for(int j=0;j<(speciesId-252)/3;j++){TapLab(7);Frames(30);}
      Console.WriteLine("Steven choice "+speciesId+" page "+menuPage);
     }
     if(GameCorner4&&page==menuPage+1){
      int choice=speciesId==63||speciesId==122?0:speciesId==147||speciesId==137?2:1;
      for(int j=0;j<choice;j++){TapLab(7);Frames(20);}
     }
     if(Primo4)Snapshot(ScreenNow(),320+page);
     if(GiftPrompt4(ScreenNow(),expected))throw new IOException("Premature final dialogue");
     if(page==pages){
      Turbo(false);
      Snapshot(ScreenNow(),301);
      Rejected("previous page");
     }
     TapLab(0);
     if(page==1)Turbo(true);
     Frames(JohtoNpcGift4?260:GameCorner4?200:Bill4?210:speciesId==490?260:speciesId==137?400:speciesId==447?300:dpEevee?395:speciesId==440?335:fossil?285:egg&&page==2?230:105);
     if(!ds.Read())throw new IOException("Lost game in conversation");
     Console.WriteLine("Dialogue {0}: {1:X8} frame {2}",page,ds.Seed,DistanceFrom(continue4.Seed,ds.Seed));
     if(page==1)Snapshot(ScreenNow(),300);
     if(Distance(DsGoal())!=0)throw new IOException("Wrong conversation frame");
    }
    if(speciesId==440||Aide4){
     TapLab(7);Frames(25);Rejected("No cursor");
     TapLab(6);Frames(25);
    }
    if(Aide4){
     if(!ds.Read()||ds.Reader.AidePrompt4(ds.Bytes)!=(repeat?2:1))throw new IOException("Wrong aide question");
     if(repeat)Console.WriteLine("Confirmed second offer");
     Console.WriteLine("Pending egg "+speciesId);
    }
    if(Primo4){
     if(!ds.Read()||ds.Reader.PrimoEgg4(ds.Bytes)!=speciesId)throw new IOException("Wrong pending egg");
     Console.WriteLine("Pending egg "+speciesId);
    }
    if(GameCorner4){
     if(!ds.Read()||ds.Reader.GameCornerPrize4(ds.Bytes)!=speciesId)throw new IOException("Wrong pending prize");
     Console.WriteLine("Pending prize "+speciesId);
    }
    if(OakGift4){
     if(!ds.Read())throw new IOException("Missing Oak state");
     foreach(uint other in new uint[]{1,4,7})
      if(ds.Reader.ReadyForJohtoGift(ds.Bytes,other)!=(other==speciesId))
       throw new IOException("Wrong Oak ball");
     Console.WriteLine("Oak ball "+speciesId);
    }
    if(pewter){
     if(!ds.Read()||!ds.Reader.ReadyForJohtoGift(ds.Bytes,(uint)speciesId))
      throw new IOException("Missing pending fossil");
     foreach(uint other in new uint[]{138,140,142,345,347,408,410})
      if(other!=speciesId&&ds.Reader.ReadyForJohtoGift(ds.Bytes,other))
       throw new IOException("Wrong pending fossil accepted");
     Console.WriteLine("Pending fossil "+speciesId);
    }
    var screen=ScreenNow();
    Snapshot(screen,302);
    if(StevenGift4){
     foreach(int other in new[]{252,255,258}){
      if(other==speciesId)continue;
      string key="static-"+ds.Revision+"-0-"+(9+(other-252)/3)+"-"+other;
      using(var guide=GuideImages.Load(Resource(@"assets\guides\"+code+@"\"+key+".png"))){
       if(GiftPrompt4(screen,TopPixels(guide)))throw new IOException("Accepted wrong stone "+other);
       Console.WriteLine("Rejected stone "+other);
      }
     }
    }
    ready=GiftPrompt4(screen,expected);
   }finally{if(fastLab)Turbo(false);}
   if(!ready||!ds.Read()||Distance(DsGoal())!=0||ds.Reader.PartyCount4(ds.Bytes)!=count)
    throw new IOException("Wrong gift prompt");
   RefreshDs();
   if(Aide4&&(aideRepeat4==null||starterPicture.Image!=(repeat?aideRepeat4:staticImage)))
    throw new IOException("Wrong first or repeat waiting image");
   Console.WriteLine("Gift prompt: {0} {1:X8}, TID {2} SID {3}",StaticSceneKey(),ds.Seed,ds.Id&65535,ds.Id>>16);
   CheckLakeRollback("gift received",()=>{
    var before=ds.Seed;
    TapLab(0);Frames(speciesId==490?1:48);
    for(int i=0;i<(SinjohGift4?130:JohtoNpcGift4||pewter?90:42);i++){
     if(ds.Read()&&ds.Reader.PartyCount4(ds.Bytes)==count+1&&
        (!(SinjohGift4||JohtoNpcGift4||pewter)||DsRecord(ds.Reader.Nds(ds.Bytes,false)[2+count])!=null)&&
        (speciesId!=490||ds.Reader.Nds(ds.Bytes,true)[2+count]!="-"))break;
     Frames(6);
    }
    if(speciesId==490&&ds.Read())Console.WriteLine("Egg snapshot: "+ds.Reader.Nds(ds.Bytes,true)[2+count]);
    if(!ds.Read()||ds.Reader.PartyCount4(ds.Bytes)!=count+1||ds.Seed!=JumpDs(before,4,false))
     throw new IOException("Manual pickup at Seed "+ds.Seed.ToString("X8")+" count "+ds.Reader.PartyCount4(ds.Bytes));
    var given=ds.Reader.Nds(ds.Bytes,egg)[2+count];
    if(DsRecord(given)!=speciesId+" "+data[Selected+1]+" "+PartyIvs(data[Selected+5]))
     throw new IOException("Manual gift mismatch");
    RefreshDs();
    if(run.Enabled||Working||count==5&&CanReceive4())throw new IOException("Repeat pickup not blocked");
    Console.WriteLine("Manual gift: "+given);
    Console.WriteLine("Past target: {0:X8} -> {1:X8}, advanced 4",before,ds.Seed);
   },screen=>GiftPrompt4(screen,expected));
   SubmitDs();
   var elapsed=Stopwatch.StartNew();
   while((checkingChoice||Working)&&elapsed.ElapsedMilliseconds<12000){Pump(30);PollDs();}
   // Hit requests a pause asynchronously. Inspect the settled snapshot.
   while(File.Exists(pilot.Home.DsChannel+".pause")&&elapsed.ElapsedMilliseconds<14000)Pump(10);
   if(checkingChoice||Working||status.Text!=VerifiedText||!ds.Read())
    throw new IOException("Gift auto confirm failed: "+status.Text);
   var actual=ds.Reader.Nds(ds.Bytes,egg)[2+count];
   if(ds.Reader.PartyCount4(ds.Bytes)!=count+1||!OwnPartyMember(actual)||giftCount4!=count||
      DsRecord(actual)!=speciesId+" "+data[Selected+1]+" "+PartyIvs(data[Selected+5]))
    throw new IOException("Expected the newly appended gift: "+actual+" count="+ds.Reader.PartyCount4(ds.Bytes)+" before="+giftCount4+" trainer="+ds.Id);
   Console.WriteLine("Gift pickup: "+actual);
   Pump(300);PollDs();
   ulong cursor=ticks.ReadUInt64(8);
   Pump(550);PollDs();
   if(ticks.ReadUInt64(8)!=cursor||status.Text!=VerifiedText||run.Enabled||rail.Index!=2||
      File.Exists(pilot.Home.DsChannel+".pause"))throw new IOException("Gift result or pause lost");
   Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
  }
 }
}
#endif
