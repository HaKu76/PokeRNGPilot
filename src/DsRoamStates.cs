using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Threading.Tasks;

public partial class Pilot {
 sealed partial class FieldWindow {
  // A session belongs to one running copy of Platinum, HGSS, Black/White or Black 2/White 2. The emulator owns
  // both checkpoints. It accepts no paths, and invalidates them on a reset,
  // manual load or cart change. See PilotRoam in tools/patch_melonds.py.
  sealed class RoamStates:IDisposable {
   const int Tag=8209*8+UpperPixels*8,Request=Tag+8,Args=Tag+16,Reply=Tag+24,Status=Tag+32,Pixels=Tag+40;
   enum Op:byte {Begin=1,Pause,Resume,SaveIn,SaveOut,LoadIn,LoadOut,Step,Screen,Hit,Restore}
   readonly DsSession session;
   readonly Process child;
   readonly MemoryMappedViewAccessor view;
   readonly uint owner;
   int pending;
   uint lastStamp;
   bool started,disposed;

   static IOException Unsupported(){
    return new IOException(UI.T("请使用随包版 melonDS，以软件渲染启动游戏。",
     "Start the game in the bundled melonDS with software rendering."));
   }
   static IOException Changed(){
    return new IOException(UI.T("游戏状态已变，临时即时存档已失效。","Game changed. Temporary states are no longer available."));
   }
   static IOException Busy(){
    return new IOException(UI.T("请松开按键并关闭模拟器对话框。","Release the controls and close any emulator dialogs."));
   }
   internal RoamStates(DsSession ds){
    session=ds;child=ds.Child;
    if(child==null||child.HasExited||ds.Version<2||ds.Version>8)throw Unsupported();
    do{owner=BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(),0)&0xffffff;}while(owner==0);
    try{
     using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+child.Id,MemoryMappedFileRights.ReadWrite))
      view=memory.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite);
    }catch(FileNotFoundException){throw Unsupported();}
    if(view.Capacity<Pixels+UpperPixels*4||view.ReadUInt64(Tag)!=0x524F4131){
     view.Dispose();throw Unsupported();
    }
   }
   ulong Flags {
    get{
     if(disposed||session.Child!=child||child.HasExited)return 0;
     ulong status=view.ReadUInt64(Status);
     return (status>>8)==owner?status:0;
    }
   }
   internal bool Paused {get{return (Flags&1)!=0;}}
   internal bool Has(bool outside){return (Flags&(outside?4ul:2ul))!=0;}

   // Serialize requests, and wait for the emulation thread's acknowledgement
   // (not merely consumption of the request). The timestamp rejects old work
   // after a stalled game. The low byte becomes the result in the reply.
   static uint Stamp(){return unchecked((uint)((DateTime.UtcNow.Ticks-621355968000000000L)/TimeSpan.TicksPerMillisecond));}
   async Task Send(Op op,ulong args=0){
    if(Interlocked.CompareExchange(ref pending,1,0)!=0)throw Busy();
    try{
     if(disposed||session.Child!=child||child.HasExited)throw Changed();
     if(op==Op.Begin){
      if(started||view.ReadUInt64(Status)>>8!=0)throw Busy();
     }else if(!started||Flags==0)throw Changed();
     if(view.ReadUInt64(Request)!=0)throw Busy();
     uint stamp=Stamp();
     while(stamp==lastStamp){await Task.Delay(2).ConfigureAwait(false);stamp=Stamp();}
     lastStamp=stamp;
     ulong token=((ulong)stamp<<32)|((ulong)owner<<8);
     view.Write(Args,args);
     Thread.MemoryBarrier();
     view.Write(Request,token|(byte)op);
     long timeout=5000+(op==Op.Step?(long)(args>>32)*25:0);
     var watch=Stopwatch.StartNew();
     for(;;){
      if(session.Child!=child||child.HasExited)throw Changed();
      ulong reply=view.ReadUInt64(Reply);
      if((reply&~255ul)==token){
       Thread.MemoryBarrier();
       switch((byte)reply){
        case 0:return;
        case 1:throw Unsupported();
        case 2:throw Changed();
        case 3:throw Busy();
        case 4:throw new IOException(UI.T("请先暂停并确认即时存档。","Pause and check the save state first."));
        case 6:throw new IOException(UI.T("游戏内存档已变化，已取消读档。","In-game save changed. Restore cancelled."));
        case 7:throw Changed();
        default:throw new IOException(UI.T("临时即时存档操作失败。","Temporary save state operation failed."));
       }
      }
      if(watch.ElapsedMilliseconds>timeout)throw new IOException(UI.T("等待模拟器响应超时。","Emulator response timed out."));
      await Task.Delay(4).ConfigureAwait(false);
     }
    }finally{Interlocked.Exchange(ref pending,0);}
   }
   internal async Task Begin(ulong followUp=0){
    // Older bundled builds ignore the ticket. Has(true) then stays false.
    await Send(Op.Begin,followUp).ConfigureAwait(false);
    started=true;
   }
   internal Task Pause(){return Send(Op.Pause);}
   internal Task Resume(){return Send(Op.Resume);}
   // Save/Load return paused. The first checkpoint cannot be overwritten.
   internal Task Save(bool outside){return Send(outside?Op.SaveOut:Op.SaveIn);}
   internal Task Load(bool outside){return Send(outside?Op.LoadOut:Op.LoadIn);}
   internal Task Step(uint keyMask=0,int frames=1){
    if(keyMask>4095)throw new ArgumentOutOfRangeException("keyMask");
    if(frames<1||frames>1200)throw new ArgumentOutOfRangeException("frames");
    return Send(Op.Step,((ulong)frames<<32)|keyMask);
   }
   internal async Task<int[]> Screen(){
    await Send(Op.Screen).ConfigureAwait(false);
    var pixels=new int[UpperPixels];
    if(view.ReadArray(Pixels,pixels,0,pixels.Length)!=pixels.Length||!Paused)throw Changed();
    return pixels;
   }
   internal async Task Finish(bool hit,ulong followUp=0){
    if(!started)return;
    try{await Send(hit?Op.Hit:Op.Restore,hit?(PauseOnHit?0UL:1UL):followUp).ConfigureAwait(false);}
    finally{started=Flags!=0;}
   }
   public void Dispose(){
    if(disposed)return;
    try{
     // Exception path only. Normal callers await Finish in their finally.
     if(Flags!=0){started=true;Finish(false).GetAwaiter().GetResult();}
    }finally{disposed=true;view.Dispose();}
   }
  }
 }
}
