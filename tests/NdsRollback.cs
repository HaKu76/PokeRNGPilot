// Part of the hidden NdsStaticRoute harness only. No keyboard shortcuts:
// the private melonDS channel invokes its own Slot 8 save/load actions.
#if NDS_LAB
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;

public partial class Pilot {
 sealed partial class FieldWindow {
  string LakeSlot(){
   string lab=Path.GetFullPath(@"build\nds-lab");
   string dir=Path.Combine(lab,GiftScene4||CryBattle4?GiftFolder((int)data[Selected+2],code+"-"+ds.Revision):"route-"+code+"-"+ds.Revision);
   string channel=pilot.Home.DsChannel;
   Guid token;
   if(!(DpChoice4||Machine4||GiftScene4||CryBattle4)||fastLab||checkingChoice||Working||ds.Window==IntPtr.Zero||
      Path.GetFullPath(ds.Path)!=Path.Combine(dir,"lake.nds")||
      !String.Equals(ds.Child.MainModule.FileName,Path.Combine(dir,"melonDS.exe"),StringComparison.OrdinalIgnoreCase)||
      Path.GetDirectoryName(channel)!=dir||!Path.GetFileName(channel).StartsWith("lab-")||
      !Guid.TryParseExact(Path.GetFileName(channel).Substring(4),"N",out token))
    throw new IOException("Expected a hidden starter test with a private channel");
   foreach(var name in new[]{Path.GetDirectoryName(lab),lab,dir,ds.Path,Path.Combine(dir,"lake.sav"),Path.Combine(dir,"melonDS.toml")})
    if((File.GetAttributes(name)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked fixture: "+name);
   var cfg=File.ReadAllText(Path.Combine(dir,"melonDS.toml")).Replace('\\','/');
   if(!cfg.Contains("SavestatePath = \""+dir.Replace('\\','/')+"\"")||
      !cfg.Contains("RelocSRAM = false")||cfg.Contains("RelocSRAM = true"))
    throw new IOException("Set SavestatePath to the fixture directory and disable Savestate.RelocSRAM");
   return Path.Combine(dir,"lake.ml8");
  }
  static string LabDigest(string path){
   using(var sha=SHA256.Create())
   using(var f=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(f));
  }
  // The load can publish its frame change just before releasing the file.
  // Retry only a sharing violation and confirm ownership again each time.
  static void ReleaseLabSlot(string slot,string owned){
   for(int retry=0;retry<21;retry++){
    try{
     if((File.GetAttributes(slot)&FileAttributes.ReparsePoint)!=0||LabDigest(slot)!=owned)
      throw new IOException("Slot 8 changed, leaving it untouched");
     File.Delete(slot);
     return;
    }catch(IOException ex){
     if((ex.HResult&65535)!=32||retry==20)throw;
     Pump(40);
    }
   }
  }
  // The frontend consumes the marker before running the action. Wait for
  // actual file completion or a discontinuity in the emulator's frame stream.
  void SlotRequest(bool save,Func<bool> done){
   string channel=pilot.Home.DsChannel,marker=channel+(save?".save8":".load8");
   using(File.Open(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
   try{
    var watch=Stopwatch.StartNew();
    while(watch.ElapsedMilliseconds<8000){
     if(ds.Child.HasExited)throw new IOException("Lab emulator exited during Slot 8 operation");
     if(File.Exists(channel+".error"))throw new IOException(File.ReadAllText(channel+".error"));
     if(!File.Exists(marker)&&done())return;
     Pump(5);
    }
    throw new TimeoutException("Slot 8 "+(save?"save":"load")+" incomplete");
   }finally{if(File.Exists(marker))File.Delete(marker);}
  }
  // melonDS 1.1 writes a 16-byte MELN header, a 16-byte NDSG section
  // header, then the hardware configuration word followed by main RAM.
  static bool ReadLakeState(string path,out byte[] ram){
   ram=null;
   if(!File.Exists(path))return false;
   if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked Slot 8");
   FileStream stream;
   try{stream=File.OpenRead(path);}catch(IOException){return false;} // still being written
   using(var r=new BinaryReader(stream)){
    if(stream.Length<36+0x400000)return false;
    if(r.ReadUInt32()!=0x4e4c454d)throw new InvalidDataException("Invalid MELN header");
    stream.Position=8;
    if(r.ReadUInt32()!=stream.Length)return false;
    stream.Position=16;
    if(r.ReadUInt32()!=0x4753444e||r.ReadUInt32()<20+0x400000)
     throw new InvalidDataException("Missing NDSG section");
    stream.Position=36;
    ram=r.ReadBytes(0x400000);
    return ram.Length==0x400000;
   }
  }
  static DateTime LakeClock(byte[] ram){
   var clock=new byte[7];DateTime rtc;
   Buffer.BlockCopy(ram,0x3ffde8,clock,0,clock.Length);
   if(!DsTrainer.Clock(clock,out rtc))throw new IOException("Invalid game clock");
   return rtc;
  }
  void CheckLakeRollback(string reason,Action divert,Func<int[],bool> restored,bool expectEnabled=true){
   string slot=LakeSlot(),battery=Path.ChangeExtension(slot,".sav");
   using(new FileStream(slot+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
    // Never replace or remove a pre-existing state, even after a failed run.
    if(Directory.GetFileSystemEntries(Path.GetDirectoryName(slot),"lake.ml8").Length!=0)
     throw new IOException("Slot 8 is already occupied: "+slot);
    string before=LabDigest(battery),owned=null;
    bool lake=SurfBattle4;
    if(!ds.Read()||!lake&&Distance(DsGoal())!=0||!restored(ScreenNow()))
     throw new IOException("Not at the expected checkpoint for "+reason);
    int beforeCount=ds.Reader.PartyCount4(ds.Bytes);
    if(CryBattle4?beforeCount<1||beforeCount>6:GiftScene4?!CanReceive4():beforeCount!=0)throw new IOException("Wrong party before checkpoint");
    ulong seedBefore=ds.Seed;uint trainer=ds.Id;
    try{
     byte[] saved=null;
     SlotRequest(true,()=>ReadLakeState(slot,out saved));
     var team=ds.Reader.Nds(saved);
     if(team[0]!=seedBefore.ToString("X8")||team[1]!=trainer.ToString()||ds.Reader.PartyCount4(saved)!=beforeCount)
      throw new IOException("Unexpected Seed, TID/SID or party in Slot 8");
     owned=LabDigest(slot);
     bool original=(code=="ADAJ"||code=="APAJ")&&(saved[0x3ffe6c]&15)==12;
     int address=DsTrainer.DelayAddress(ds.Reader,code,original);
     uint delay=BitConverter.ToUInt32(saved,address);
     var rtc=LakeClock(saved);
     divert();
     if(LakeSlot()!=slot||LabDigest(slot)!=owned||!ds.Read()||ds.Id!=trainer)
      throw new IOException("Checkpoint or session changed");
     uint late=BitConverter.ToUInt32(ds.Bytes,address);
     ulong epoch=ticks.ReadUInt64(8)>>32;
     if(epoch>>16!=0x4454||late<=delay+30)throw new IOException("No observable progress before reload");
     SlotRequest(false,()=>ticks.ReadUInt64(8)>>32!=epoch);
     // The lake's moving NPCs can consume the target during a five-frame wait.
     if(!lake)Frames(5);
     if(!ds.Read()||ds.Id!=trainer||ds.Seed!=seedBefore||ds.Reader.PartyCount4(ds.Bytes)!=beforeCount||!lake&&Distance(DsGoal())!=0)
      throw new IOException(String.Format("Slot 8 restore mismatch: Seed {0:X8}/{1:X8}, trainer {2}/{3}, party {4}/{5}",
       seedBefore,ds.Seed,trainer,ds.Id,beforeCount,ds.Reader.PartyCount4(ds.Bytes)));
     uint now=BitConverter.ToUInt32(ds.Bytes,address);
     var clock=LakeClock(ds.Bytes);
     // The emulator keeps running after a load. Allow the observation lag,
     // but require the actual Delay to move back to the saved checkpoint.
     if(now<delay||now>delay+24||now>=late||clock<rtc||clock>rtc.AddSeconds(1))
      throw new IOException(String.Format("Unexpected Delay {0}/{1}/{2} or RTC {3:T}/{4:T}",delay,late,now,rtc,clock));
     RefreshDs();
     if(!restored(lake?null:ScreenNow()))throw new IOException("Checkpoint position did not recover");
     if(!lake&&run.Enabled!=expectEnabled)throw new IOException("Auto Confirm did not recover");
     Console.WriteLine("Restored {0}: Slot 8 Seed {1:X8} Delay {2}/{3}/{4} RTC {5:T}/{6:T}",reason,seedBefore,delay,late,now,rtc,clock);
    }finally{
     if(owned!=null&&File.Exists(slot))ReleaseLabSlot(slot,owned);
     if(LabDigest(battery)!=before)throw new IOException("Starter battery save changed");
    }
   }
  }
  void RollbackWrongStarter(int slot,int[] choice){
   int wrong=slot==0?1:0;
   int[] other;
   using(var image=Image.FromFile(Path.Combine("assets","guides",code,
    "static-"+ds.Revision+"-0-"+wrong+"-"+(387+3*wrong)+".png")))other=TopPixels(image);
   CheckLakeRollback("wrong starter",()=>{
    if(wrong==1){TapLab(4);Frames(18);}
    TapLab(0);Frames(65);
    if(!IsDpChoice(ScreenNow(),other))throw new IOException("Did not reach the other starter's Yes prompt");
    status.Text="";
    Rejected("wrong starter");
    Frames(8);
    if(!IsDpChoice(ScreenNow(),other))throw new IOException("Unexpected input on the wrong starter");
   },screen=>SameRegion(screen,choice,21,147,214,43,65));
  }
  void RollbackPastFrame(int[] wanted){
   CheckLakeRollback("past frame",()=>{
    // A manual input consumes the real PID stream. Never forge a missed
    // frame by changing the generator target or writing to game memory.
    ulong from=ds.Seed;
    TapLab(0);
    for(int i=0;i<50;i++){
     Frames(4);
     if(ds.Read()&&ds.Members[2]!="-"&&ds.Seed!=from)break;
    }
    if(!ds.Read()||ds.Members[2]=="-"||ds.Seed==from||DistanceFrom(from,ds.Seed)>1000000||Distance(DsGoal())<=1000000)
     throw new IOException("Did not observe a real frame overrun and pickup");
    RefreshDs();
    if(run.Enabled||Working)throw new IOException("Auto Confirm still enabled after passing the target");
    Console.WriteLine("Past target: {0:X8} -> {1:X8}, advanced {2}",from,ds.Seed,DistanceFrom(from,ds.Seed));
   },screen=>IsDpChoice(screen,wanted));
  }
 }
}
#endif
