// Compiled with NdsStaticRoute.cs only for the isolated, hidden route harness.
#if NDS_LAB
using System;
using System.Drawing;
using System.IO;

public partial class Pilot {
 sealed partial class FieldWindow {
  static int[] PlatinumReference(string name){
   using(var image=Image.FromFile(Path.Combine(@"tests\fixtures\platinum",name+".png")))
    return TopPixels(image);
  }
  static bool PlatinumField(int[] image,int[] field){
   // The route banner and the moving grass must not mask the case or the player.
   return SameRegion(image,field,96,60,60,46,100)&&SameRegion(image,field,101,82,36,20,24);
  }
  static bool PlatinumText(int[] image,int[] expected){
   // Exclude the pulsing arrow, the animated hand and the bouncing balls.
   return SameRegion(image,expected,104,4,46,42,30)&&SameRegion(image,expected,20,148,198,40,45);
  }
  uint PlatinumFrame(string stage){
   if(!ds.Read()||ds.Id!=308046651u||ds.Members[2]!="-")
    throw new IOException("Expected the empty HAKU party at "+stage);
   uint advances=DistanceFrom(continue4.Seed,ds.Seed);
   Console.WriteLine("Platinum {0}: Seed {1:X8} frame {2} tick {3}",stage,ds.Seed,advances,(uint)ticks.ReadUInt64(8));
   if(advances>1000000)throw new IOException("Unexpected Platinum RNG state");
   return advances;
  }
  void PlatinumWaitForTarget(){
   // The two field screenshots and the rejected input take a variable number
   // of emulated frames. Wait for a real NPC advance, never a fixed wall time.
   uint target=data[Selected],current=PlatinumFrame("waiting");
   uint start=(uint)ticks.ReadUInt64(8);
   while(current<target&&unchecked((uint)ticks.ReadUInt64(8)-start)<600){
    Frames(1);
    if(!ds.Read()||ds.Id!=308046651u||ds.Members[2]!="-")
     throw new IOException("Lost the Route 201 save while waiting");
    uint actual=DistanceFrom(continue4.Seed,ds.Seed);
    if(actual!=current){
     current=actual;
     Console.WriteLine("Platinum NPC: Seed {0:X8} frame {1} tick {2}",ds.Seed,current,(uint)ticks.ReadUInt64(8));
    }
   }
   current=PlatinumFrame("open");
   if(current!=target||Distance(DsGoal())!=0)
    throw new IOException("Planned frame "+target+", observed "+current+" outside the briefcase. No confirmation sent.");
  }
  void Platinum(int slot){
   if((code!="CPUJ"&&code!="CPUE")||ds.Revision!=0||slot<0||slot>2||
      continue4==null||!continue4.Matched||!DpChoice4||starterPicture.Image==null||
      Selected<0||data[Selected+2]!=387+3*slot||query[4]!=continue4.Seed||offset.Value!=0)
    throw new IOException("Wrong Platinum route or target");
   string language=code=="CPUE"?"-en":"";
   var field=PlatinumReference("field");
   var box=PlatinumReference("box"+language);
   var choice=PlatinumReference("choice"+language);
   var wanted=TopPixels(starterPicture.Image);
   var image=ScreenNow();
   for(int i=0;i<32&&!PlatinumField(image,field);i++){Frames(6);image=ScreenNow();}
   Snapshot(image,200);
   if(!PlatinumField(image,field))throw new IOException("Not facing the briefcase on Route 201");
   PlatinumFrame("map");

   // NPCs can advance the RNG while the field is visible. A rejected input must
   // leave the player in the field, but the two Seed readings need not be equal.
   RefreshDs();SubmitDs();
   for(int i=0;checkingChoice&&i<120;i++)Pump(10);
   if(checkingChoice||Working||!status.Text.Contains(UI.T("未按 A","No input sent"))||
      !PlatinumField(ScreenNow(),field))throw new IOException("Overworld input was not rejected: "+status.Text);
   Console.WriteLine("Correctly rejected overworld");
   PlatinumWaitForTarget();
   TapLab(0);
   Turbo(true);
   try{
    for(int i=0;i<52;i++){
     Frames(14);image=ScreenNow();
     if(PlatinumText(image,box))break;
     // Continue can still be fading in when the first visible A is pressed.
     // Only retry on the intact field. Never mash through the selection.
     if(i>=3&&i%3==0&&PlatinumField(image,field))TapLab(0);
    }
   }finally{Turbo(false);}
   Snapshot(image,201);
   if(!PlatinumText(image,box))throw new IOException("Briefcase dialogue missing");
   PlatinumFrame("box");
   Frames(22);TapLab(0);
   for(int i=0;i<25;i++){
    Frames(9);image=ScreenNow();
    if(PlatinumText(image,choice))break;
    if(i>=10&&i%5==0&&PlatinumText(image,box))TapLab(0);
   }
   Snapshot(image,202);
   if(!PlatinumText(image,choice))throw new IOException("Selection text missing");
   Frames(38);
   uint selection=PlatinumFrame("choice");
   // A calibration run must never replace the target picked before boot.
   if(selection!=data[Selected]||Distance(DsGoal())!=0)
    throw new IOException("Planned frame "+data[Selected]+", observed "+selection+" at the briefcase. No confirmation sent.");
   RollbackWrongStarter(slot,choice);
   for(int i=0;i<slot;i++){TapLab(4);Frames(21);}
   TapLab(0);Frames(72);image=ScreenNow();Snapshot(image,300);
   if(!IsDpChoice(image,wanted))throw new IOException("Unexpected starter or cursor");
   uint prompt=PlatinumFrame("prompt");
   if(selection!=prompt)throw new IOException("RNG moved during selection");
   if(prompt!=data[Selected]||Distance(DsGoal())!=0)
    throw new IOException("Planned frame "+data[Selected]+", observed "+prompt+" at Yes. No confirmation sent.");

   TapLab(1);Frames(64);
   if(!PlatinumText(ScreenNow(),choice))throw new IOException("B did not return to the briefcase");
   Rejected("cancelled choice");
   TapLab(0);Frames(72);
   if(!IsDpChoice(ScreenNow(),wanted))throw new IOException("Selection was lost on retry");
   Console.WriteLine("Reopened the same choice after B");
   TapLab(7);Frames(21);Rejected("No cursor");
   TapLab(6);Frames(21);
   if(!IsDpChoice(ScreenNow(),wanted)||PlatinumFrame("retry")!=prompt)
    throw new IOException("Wrong cursor or frame after retry");
   RollbackPastFrame(wanted);
   if(PlatinumFrame("restored")!=prompt)throw new IOException("Reload changed the planned frame");
   RefreshDs();
   Console.WriteLine("Prompt: {0} {1:X8}, {2}",StaticSceneKey(),ds.Seed,live.Text);
   if(!run.Enabled)throw new IOException("Auto Confirm unavailable: "+status.Text);
   SubmitDs();
   for(int i=0;i<180&&(checkingChoice||Working);i++){Pump(65);PollDs();}
   if(checkingChoice||Working||status.Text!=VerifiedText)throw new IOException("No verified pickup: "+status.Text);
   var mon=ds.Members[2].Split();
   if(mon.Length<30||mon[0]!=(387+3*slot).ToString()||mon[1]!=data[Selected+1].ToString()||
      mon[2]!="5"||mon[3]!=PartyIvs(data[Selected+5]).ToString()||mon[29]!="308046651")
    throw new IOException("Unexpected starter in the first slot");
   Console.WriteLine("Pickup: {0} {1}",status.Text,ds.Members[2]);
   Pump(320);PollDs();var cursor=ticks.ReadUInt64(8);Pump(550);PollDs();
   if(status.Text!=VerifiedText||!guide.Text.Contains(data[Selected+1].ToString("X8"))||run.Enabled||
      ticks.ReadUInt64(8)!=cursor||File.Exists(pilot.Home.DsChannel+".pause"))
    throw new IOException("Verification or pause did not persist");
   Console.WriteLine("Passed. Paused at tick "+(uint)cursor);
  }
 }
}
#endif
