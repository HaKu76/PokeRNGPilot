// Part of the hidden NDS_LAB runner in NdsStaticRoute.cs. Use a copy of
// IPKJ-run/lab-before.sav, standing directly below the machine facing north.
#if NDS_LAB
using System;
using System.Diagnostics;
using System.IO;

public partial class Pilot {
 sealed partial class FieldWindow {
  void JohtoRecovery(ulong opened){
   int[] machine=TopPixels(starterPicture.Image);
   CheckLakeRollback("away from the machine",()=>{
    // The X menu blocks input. Turning in place keeps the camera fixed.
    TapLab(10);Frames(42);
    if(!ds.Read()||ds.Reader.FacingJohtoMachine(ds.Bytes))throw new IOException("Menu still allows input");
    Rejected("open menu");
    TapLab(1);Frames(40);
    TapLab(7);Frames(30);
    if(!ds.Read()||ds.Reader.FacingJohtoMachine(ds.Bytes)||!AtMachine4(ScreenNow(),machine))throw new IOException("Did not turn in place");
    Rejected("facing away");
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
    if(!ds.Read()||ds.Seed!=opened||ds.Members[2]!="-"||ds.Reader.PartyCount4(ds.Bytes)!=0)
     throw new IOException("Opening the machine did not consume the expected 12 advances");
    RefreshDs();
    if(run.Enabled||Distance(DsGoal())<=1000000)throw new IOException("Missed target still enabled");
    Console.WriteLine("Rejected past target at {0:X8}",ds.Seed);
   },screen=>AtMachine4(screen,machine));
  }
  void CheckMachineInput(ulong begin,ulong end){
   uint count=unchecked((uint)end-(uint)begin);
   if(begin>>32!=end>>32||count==0||count>4096)throw new IOException("Missing input history");
   bool down=false;int presses=0;
   for(uint n=1;n<=count;n++){
    uint tick=unchecked((uint)begin+n);
    ulong sample=ticks.ReadUInt64(16+8*(tick&4095));
    int keys=(int)(sample>>32)&8191;
    if(sample>>48!=(tick&65535)||keys>1)throw new IOException("Unexpected machine input");
    if(keys==1&&!down)presses++;
    down=keys==1;
   }
   if(presses!=1||down)throw new IOException("Expected one released A, observed "+presses+" down="+down);
   Console.WriteLine("Machine input: one A, released");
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
      !ds.Reader.FacingJohtoMachine(ds.Bytes)||!AtMachine4(ScreenNow(),TopPixels(starterPicture.Image)))
    throw new IOException("Wrong Johto target or machine position: "+live.Text+" "+status.Text);
   uint pid=data[row+1];
   int ivs=PartyIvs(data[row+5]);
   ulong opened=JumpDs(ds.Seed,12,false);
   Console.WriteLine("Prompt: {0} {1:X8}, {2}",StaticSceneKey(),ds.Seed,live.Text);
   JohtoRecovery(opened);
   // The only application input here is A at the machine. Never choose
   // or take a starter, including after the emulator has paused.
   ulong begin=ticks.ReadUInt64(8);
   SubmitDs();
   var elapsed=Stopwatch.StartNew();
   while((checkingChoice||Working)&&elapsed.ElapsedMilliseconds<18000){Pump(45);PollDs();}
   if(Working||checkingChoice||machinePreview==null||!ds.Read()||ds.Seed!=opened||ds.Id!=identity||
      ds.Reader.PartyCount4(ds.Bytes)!=0||ds.Members[2]!="-")
   {
    CheckMachineInput(begin,ticks.ReadUInt64(8));
    throw new IOException("No verified preview at "+ds.Seed.ToString("X8")+" with an empty party: "+status.Text);
   }
   Console.WriteLine("Machine: {0:X8} after 12 advances",ds.Seed);
   for(int i=0;i<3;i++){
    string[] fields=machinePreview[i].Split();
    if(fields.Length<30||fields[0]!=(152+3*i).ToString()||fields[2]!="5"||fields[29]!=ds.Id.ToString()||
       !live.Text.Contains(uint.Parse(fields[1]).ToString("X8"))||!live.Text.Contains(MachineShiny(uint.Parse(fields[1]))))
     throw new IOException("Incomplete preview for starter "+i);
    if(i==slot&&(fields[1]!=pid.ToString()||fields[3]!=ivs.ToString()))
     throw new IOException("Wrong target spread");
    Console.WriteLine("Preview {0}: {1}",i,machinePreview[i]);
   }
   Pump(320);PollDs();
   ulong cursor=ticks.ReadUInt64(8);
   Pump(550);PollDs();
   if(ticks.ReadUInt64(8)!=cursor||File.Exists(pilot.Home.DsChannel+".pause"))
    throw new IOException("Johto preview did not pause the emulator");
   CheckMachineInput(begin,cursor);
   if(Selected!=row||!status.Text.Contains(UI.T("已命中","Matched"))||!status.Text.Contains(MachineShiny(pid))||
      run.Enabled||rail.Index!=2||ds.Members[2]!="-"||ds.Reader.PartyCount4(ds.Bytes)!=0)
    throw new IOException("Johto preview lost after refresh: "+status.Text);
   Console.WriteLine("No selection. Party empty. "+status.Text);
   Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
  }
 }
}
#endif
