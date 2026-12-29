// Part of the hidden NDS_LAB runner in NdsStaticRoute.cs. Use a copy of
// IPKJ-run/lab-before.sav, standing directly below the machine facing north.
#if NDS_LAB
using System;
using System.Diagnostics;
using System.IO;

public partial class Pilot {
 sealed partial class FieldWindow {
  // HGSS automation starts at Continue. Only the hidden lab skips the title.
  void JohtoContinue(){
   var startup=Stopwatch.StartNew();
   uint lastTap=0;
   // The Qt window is created before the emulation thread publishes its
   // frame stream. Wait for an actual Delay before taking the turbo lease.
   while(continue4.Current<5){
    if(startup.Elapsed.TotalSeconds>=30)throw new TimeoutException("No hidden Johto instance");
    Pump(12);
    if(ds.Window!=IntPtr.Zero&&ds.Ram.Snapshot(ds.Bytes))continue4.ReadDelay(ds);
   }
   using(var memory=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+ds.Child.Id))
   using(ticks=memory.CreateViewAccessor()){
    try{
     Turbo(true);
     while(startup.Elapsed.TotalSeconds<30){
      Frames(8);
      if(!ds.Ram.Snapshot(ds.Bytes))continue;
      continue4.ReadDelay(ds);
      if(continue4.Current>765)break;
      if(continue4.Current<=lastTap+42||continue4.Current>=480)continue;
      lastTap=continue4.Current;
      TapLab(0);
     }
    }finally{if(fastLab)Turbo(false);}
   }
   if(!ds.Read()||ds.Members[2]!="-"||ds.Origin4()!=ds.Seed)
    throw new IOException("Expected an empty party at Continue");
   RefreshDs();SubmitDs();
  }
  // The lower screen zooms in on the chosen ball. The top screen alone
  // cannot distinguish a preview from the final confirmation.
  static int JohtoRed(byte[] pixels,int x,int y,int width,int height){
   int red=0;
   for(int row=y;row<y+height;row++)
    for(int i=(row*256+x)*4;i<(row*256+x+width)*4;i+=4)
     if(pixels[i+2]>180&&pixels[i+1]<90&&pixels[i]<90)red++;
   return red;
  }
  // Across all 14 ROMs the centre sprite has 605 green, 356 red or 368
  // blue pixels respectively. Exclude localized text and the rotating balls.
  static int JohtoSprite(int[] pixels){
   int green=0,red=0,blue=0,yellow=0;
   for(int y=68;y<120;y++)for(int x=93;x<159;x++){
    int p=pixels[y*256+x],r=(p>>16)&255,g=(p>>8)&255,b=p&255;
    if(g>170&&g>r+10&&g>b+75)green++;
    if(r>175&&r>g+75&&r>b+70)red++;
    if(b>165&&b>r+60&&b>g+25)blue++;
    if(r>190&&g>180&&b<130)yellow++;
   }
   // IPGJ shiny Chikorita has a yellow body (422 pixels), not a green one.
   if(yellow>=380&&red<80&&blue<50)return 0;
   if(green>=500&&red<80&&blue<50)return 0;
   if(red>=300&&green<50&&blue<50)return 1;
   if(blue>=300&&green<50&&red<100)return 2;
   return green+red+blue==0?-1:-2;
  }
  bool JohtoPrompt(int slot,bool expanded){
   var lower=new byte[UpperPixels*4];
   var request=ReadUpper(ds.Child,lower);
   while(!request.IsCompleted)Pump(5);
   var upper=request.Result;
   if(upper==null)throw new IOException("Missing simultaneous Johto screen capture");
   int top=JohtoRed(lower,90,13,79,27),bottom=JohtoRed(lower,85,73,87,60);
   return JohtoSprite(upper)==slot&&(expanded?top>1500&&bottom<100:top<600&&bottom>2700);
  }
  void RequireJohtoPrompt(int slot,bool expanded,ulong seedAfterOpening){
   if(!JohtoPrompt(slot,expanded)||!Working||!ds.Read()||ds.Id!=identity||
      ds.Members[2]!="-"||ds.Seed!=seedAfterOpening){
    throw new IOException("Unexpected machine state at slot "+slot+" expanded="+expanded+" Seed "+ds.Seed.ToString("X8"));
   }
  }
  void JohtoRecovery(ulong opened){
   int[] machine=TopPixels(starterPicture.Image);
   CheckLakeRollback("away from the machine",()=>{
    // Leave the machine using real controls. Merely facing the other
    // direction is not enough to move the camera.
    for(int step=0;step<3&&AtMachine4(ScreenNow(),machine);step++){
     TapLab(7);Frames(28);
    }
    if(AtMachine4(ScreenNow(),machine))throw new IOException("Did not leave the machine");
    status.Text="";
    Rejected("away from the machine");
    Frames(12);
    if(AtMachine4(ScreenNow(),machine))throw new IOException("Unexpected return to the machine");
   },screen=>AtMachine4(screen,machine));
   CheckLakeRollback("machine already opened",()=>{
    try{Turbo(true);TapLab(0);Frames(170);}
    finally{if(fastLab)Turbo(false);}
    if(!ds.Read()||ds.Seed!=opened||ds.Members[2]!="-"||!JohtoPrompt(-1,false))
     throw new IOException("Opening the machine did not consume the expected 12 advances");
    RefreshDs();
    if(run.Enabled||Distance(DsGoal())<=1000000)throw new IOException("Missed target still enabled");
    Console.WriteLine("Rejected past target at {0:X8}",ds.Seed);
   },screen=>AtMachine4(screen,machine));
  }
  void Johto(int slot){
   if(slot<0||slot>2||!Machine4||starterPicture.Image==null||!continue4.Matched||
      !ds.Read()||ds.Members[2]!="-"||ds.Id!=3050217609u||ds.Seed!=continue4.Seed)
    throw new IOException("Expected the empty-party Johto fixture at the matched Seed");
   RefreshDs();
   int row=Selected;
   uint dex=(uint)(152+3*slot),frame=(uint)(slot*4);
   if(row<0||data[row+2]!=dex||data[row]!=frame||offset.Value!=frame||
      !live.Text.Contains(UI.T("当前帧  ","Frame  ")+"0")||
      !live.Text.Contains(UI.T("第 0 帧按 A    剩余 0","A at 0    Remaining 0"))||
      Distance(DsGoal())!=0||!run.Enabled||Working||checkingChoice||
      !AtMachine4(ScreenNow(),TopPixels(starterPicture.Image)))
    throw new IOException("Wrong Johto target or machine position: "+live.Text+" "+status.Text);
   uint pid=data[row+1];
   int ivs=PartyIvs(data[row+5]);
   ulong opened=JumpDs(ds.Seed,12,false);
   Console.WriteLine("Prompt: {0} {1:X8}, {2}",StaticSceneKey(),ds.Seed,live.Text);
   JohtoRecovery(opened);
   // The FIRST A generates all three spreads. Exercise the application's
   // screen guard and input path for that A, never a replacement test tap.
   SubmitDs();
   for(int i=0;checkingChoice&&i<150;i++)Pump(10);
   if(checkingChoice||!Working||waiting)throw new IOException("No machine confirmation: "+status.Text);
   Frames(10); // release the application's key before accelerating text
   try{
    Turbo(true);
    Frames(170);
    RequireJohtoPrompt(-1,false,opened);
    Console.WriteLine("Machine: {0:X8} after 12 advances",ds.Seed);
    TapLab(0);Frames(90);
    RequireJohtoPrompt(0,false,opened);
    // Right cycles Chikorita -> Totodile -> Cyndaquil, unlike PF order.
    if(slot!=0){TapLab(4);Frames(68);RequireJohtoPrompt(2,false,opened);}
    if(slot==1){TapLab(4);Frames(68);RequireJohtoPrompt(1,false,opened);}
    TapLab(0);Frames(102);
   }finally{if(fastLab)Turbo(false);}
   Frames(6);
   RequireJohtoPrompt(slot,true,opened);
   Console.WriteLine("Confirmed Johto slot {0} before final A",slot);
   // Text length differs by language. Only send another A while both
   // screens still identify the same expanded ball and the party is empty.
   var elapsed=Stopwatch.StartNew();
   for(int tap=0;tap<4&&Working;tap++){
    if(tap!=0&&!JohtoPrompt(slot,true))break;
    if(!ds.Read()||ds.Id!=identity||ds.Seed!=opened)throw new IOException("Machine Seed or trainer changed");
    if(ds.Members[2]!="-")break;
    TapLab(0);
    long until=elapsed.ElapsedMilliseconds+1400;
    while(Working&&elapsed.ElapsedMilliseconds<until){Pump(45);PollDs();}
   }
   while(Working&&elapsed.ElapsedMilliseconds<15000){Pump(45);PollDs();}
   if(Working||status.Text!=VerifiedText||!ds.Read())throw new IOException("Unverified Johto pickup: "+status.Text);
   string member=ds.Members[2];
   Console.WriteLine("Pickup: {0} {1}",status.Text,member);
   string[] fields=member.Split();
   if(ds.Seed!=opened||ds.Id!=identity||fields.Length<30||fields[0]!=dex.ToString()||
      fields[1]!=pid.ToString()||fields[2]!="5"||fields[3]!=ivs.ToString()||fields[29]!=ds.Id.ToString())
    throw new IOException("Johto party record does not match the selected spread");
   Pump(320);PollDs();
   ulong cursor=ticks.ReadUInt64(8);
   Pump(550);PollDs();
   if(ticks.ReadUInt64(8)!=cursor||File.Exists(pilot.Home.DsChannel+".pause"))
    throw new IOException("Johto hit did not pause the emulator");
   if(Selected!=row||status.Text!=VerifiedText||!guide.Text.Contains(pid.ToString("X8"))||
      run.Enabled||rail.Index!=2||ds.Members[2]!=member)
    throw new IOException("Johto hit lost after refresh");
   Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
  }
 }
}
#endif
