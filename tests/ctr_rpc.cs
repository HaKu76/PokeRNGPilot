using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

// Synthetic peer implementing the packet layout of Azahar 2127.1.1.
// No emulator, ROM or player configuration is opened by this test.
sealed class CtrRpcTest : IDisposable {
 readonly UdpClient socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
 readonly Process owner=Process.GetCurrentProcess();
 readonly string folder=Path.GetFullPath(Path.Combine("work","ctr-rpc-"+Guid.NewGuid().ToString("N")));
 readonly Task network,menu;
 readonly int port;
 volatile bool stopping,paused,wrongSelection,corrupt,refuse,restarting,noRender;
 volatile int held,steps,saved,loaded,lastAddress,lastType,game;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
 static void Reject<T>(Action op) where T:Exception {
  try{op();}catch(T){return;}
  throw new Exception("Expected "+typeof(T).Name);
 }
 CtrRpcTest(){
  Directory.CreateDirectory(folder);
  port=((IPEndPoint)socket.Client.LocalEndPoint).Port;
  network=Task.Run((Action)Serve);
  menu=Task.Run((Action)Frames);
 }
 void Serve(){
  socket.Client.ReceiveTimeout=150;
  while(!stopping){
   IPEndPoint peer=null;
   byte[] req;
   try{req=socket.Receive(ref peer);}catch(SocketException ex){
    if(ex.SocketErrorCode==SocketError.TimedOut)continue;
    throw;
   }
   int op=BitConverter.ToInt32(req,8),x=BitConverter.ToInt32(req,16),y=BitConverter.ToInt32(req,20);
   Check(IPAddress.IsLoopback(peer.Address)&&BitConverter.ToInt32(req,0)==2,"endpoint");
   Check(req.Length==(op==11?32:24)&&BitConverter.ToInt32(req,12)==req.Length-16,"size");
   lastType=op;
   byte[] data;
   switch(op){
    case 1:
     lastAddress=x;data=new byte[y];
     if(y==232){data[0]=42;data[y-1]=9;}
     else if(y==2504)data[8]=7;
     else if(y==2500)data[0]=6;
     break;
    case 3:
     Check(x==0&&y>0,"process list");
     data=new byte[24];data[0]=1;data[4]=7;
     BitConverter.GetBytes(new[]{0x0004000000055e00UL,0x0004000000164800UL,0x000400000011c400UL}[game]).CopyTo(data,8);
     break;
    case 4:
     Check(x==0&&y==0,"do not change selected process");
     if(restarting){restarting=false;continue;}
     data=BitConverter.GetBytes(wrongSelection?2:game==0?-1:7);
     break;
    case 5:
     Check(x==1&&y==0,"screenshot scale");
     if(paused){
      if(noRender)continue;
      int target=steps+2;
      Check(SpinWait.SpinUntil(()=>steps>=target||!paused,2000)&&paused,"render while paused");
     }
     data=new byte[16];BitConverter.GetBytes(32769).CopyTo(data,12);
     break;
    case 6:
     data=new byte[y];
     if(x==0)BitConverter.GetBytes(0x0A1A0A0D474E5089UL).CopyTo(data,0);
     else{Check(x==32768&&y==1,"screenshot offset");data[0]=123;}
     break;
    case 9:case 10:
     Check(x==0&&y==0&&paused&&held==0,"state request");
     if(op==9)saved++;else{loaded++;restarting=!refuse;}
     data=BitConverter.GetBytes(refuse?0:1);
     break;
    case 11:
     Check(req.Skip(20).All(b=>b==0),"unexpected input flags");
     held=x;data=new byte[0];break;
    default:throw new Exception("Unsupported operation "+op);
   }
   var answer=new byte[16+data.Length];
   Buffer.BlockCopy(req,0,answer,0,12);
   BitConverter.GetBytes(data.Length).CopyTo(answer,12);
   Buffer.BlockCopy(data,0,answer,16,data.Length);
   if(op==11&&corrupt&&x!=0)answer[4]^=1;
   socket.Send(answer,answer.Length,peer);
  }
 }
 void Frames(){
  string input=Path.Combine(folder,"frame.request"),output=Path.Combine(folder,"frame.reply");
  File.WriteAllText(output,"stale paused");
  while(!stopping){
   if(!File.Exists(input)){Thread.Sleep(3);continue;}
   var cmd=File.ReadAllText(input).Split(' ');
   File.Delete(input);
   Check(cmd.Length==2&&cmd[0].Length==32,"Qt command");
   string result=null;
   switch(cmd[1]){
    case "status":break;
    case "pause":paused=true;break;
    case "resume":paused=false;break;
    case "step":if(!paused)result="rejected";else steps++;break;
    default:throw new Exception("Qt verb "+cmd[1]);
   }
   File.WriteAllText(output+".tmp",cmd[0]+" "+(result??(paused?"paused":"running")));
   File.Replace(output+".tmp",output,null);
  }
 }
 void Run(int otherPid){
  using(var other=Process.GetProcessById(otherPid))
  using(var otherRpc=new CtrAutomationRpc(other,folder,"EK2",port)){
   Reject<InvalidOperationException>(()=>otherRpc.Press("A"));
   Check(lastType==0,"wrong process received a datagram");
  }
  using(var wrong=new CtrAutomationRpc(owner,folder,"BND",port)){
   Reject<InvalidOperationException>(()=>wrong.Press("A"));
   Check(lastType==3&&held==0,"wrong title");
  }
  using(var rpc=new CtrAutomationRpc(owner,folder,"EK2",port)){
   wrongSelection=true;Reject<InvalidOperationException>(()=>rpc.Pause());wrongSelection=false;
   Check(!rpc.IsPaused(),"stale reply");
   Reject<InvalidOperationException>(()=>rpc.Step());
   Reject<InvalidOperationException>(()=>rpc.Save(0));
   Reject<ArgumentOutOfRangeException>(()=>rpc.Load(11));
   Reject<ArgumentOutOfRangeException>(()=>rpc.Read(-1,2));
   Reject<ArgumentException>(()=>rpc.Press("power"));
   var picture=rpc.Screenshot();
   Check(picture.Length==32769&&picture[32768]==123,"PNG transfer");
   rpc.Pause();Check(rpc.IsPaused(),"pause");
   Check(rpc.Screenshot()[32768]==123&&steps==2&&rpc.IsPaused(),"render on second step");
   noRender=true;
   Reject<TimeoutException>(()=>rpc.Screenshot());
   noRender=false;
   Check(steps==5&&rpc.IsPaused(),"render timeout after three steps");
   rpc.Press("A");Check(held==1,"A");
   Reject<InvalidOperationException>(()=>rpc.Screenshot());
   Reject<InvalidOperationException>(()=>rpc.Save(0));
   rpc.Step();rpc.Release();Check(held==0&&steps==6,"step and release");
   var party=rpc.Party();
   Check(party.Length==232&&party[0]==42&&party[231]==9&&lastAddress==0x8ce1cf8,"XY party");
   var mt=rpc.Snapshot();
   Check(mt.Length==2504&&mt[8]==7&&lastAddress==0x8c52848,"MT");
   refuse=true;Reject<IOException>(()=>rpc.Load(0));refuse=false;
   Check(steps==6,"rejected load");
   rpc.Save(0);rpc.Load(0);
   Check(!restarting&&steps==8&&saved==1&&loaded==2&&rpc.IsPaused(),"save/load/step");
   rpc.Resume();Check(!rpc.IsPaused(),"resume");
   corrupt=true;Reject<InvalidDataException>(()=>rpc.Press("B"));corrupt=false;
   Check(held==0,"release after lost acknowledgement");
   rpc.Press("B");Check(held==2,"B");
  }
  Check(held==0,"release on dispose");
  game=1;
  using(var rpc=new CtrAutomationRpc(owner,folder,"BND",port)){
   var sfmt=rpc.Snapshot();
   Check(sfmt.Length==2500&&sfmt[0]==6&&lastAddress==0x33195b88+2496,"SFMT");
   Check(rpc.Party()[0]==42&&lastAddress==0x34195e10,"SM party");
   Parallel.For(0,6,i=>Check(rpc.Read(0x34195e10,232)[0]==42,"threaded read"));
  }
  game=2;
  using(var rpc=new CtrAutomationRpc(owner,folder,"ECR",port)){
   Check(rpc.Party()[0]==42&&lastAddress==0x8cfb26c,"ORAS party on Route 101");
   Check(rpc.Snapshot().Length==2504&&lastAddress==0x8c59e44,"ORAS MT");
  }
 }
 public void Dispose(){
  stopping=true;
  try{Task.WaitAll(network,menu);}
  finally{
   socket.Close();owner.Dispose();
   foreach(string f in new[]{"frame.request","frame.reply","frame.reply.tmp"})File.Delete(Path.Combine(folder,f));
   Directory.Delete(folder);
  }
 }
 static int Main(string[] args){
  try{
   using(var test=new CtrRpcTest())test.Run(int.Parse(args[0]));
   Console.WriteLine("Azahar RPC and frame protocol OK");return 0;
  }catch(Exception e){Console.Error.WriteLine(e);return 1;}
 }
}
