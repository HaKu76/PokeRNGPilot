using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// One launcher session, one emulator process and one verified 3DS application.
// Use from a worker thread. Qt controls the frame limiter; the bundled Azahar
// v2 protocol supplies input, savestates and read-only game observations.
internal sealed class CtrAutomationRpc : IDisposable {
 const int Timeout=900;
 const int ProcessList=3,GetProcess=4,TakeScreenshot=5,ReadScreenshot=6,SaveState=9,LoadState=10,SetInput=11;
 static readonly string[] Buttons={"A","B","SELECT","START","RIGHT","LEFT","UP","DOWN","R","L","X","Y",null,null,"ZL","ZR"};
 readonly object gate=new object();
 readonly Process process;
 readonly string session,game;
 readonly ulong title;
 readonly int party,port;
 UdpClient client;
 PartyReader.AzaharReader reader;
 int id=Int32.MinValue; // PartyReader uses positive IDs on the same socket.
 bool held,disposed;

 internal CtrAutomationRpc(Process process,string session,string game):this(process,session,game,45987){}
 // Protocol tests use an ephemeral loopback port, even if a real game is open.
 internal CtrAutomationRpc(Process process,string session,string game,int port){
  if(process==null)throw new ArgumentNullException("process");
  if(!Directory.Exists(session))throw new DirectoryNotFoundException(session);
  int index=Array.IndexOf(CtrStorage.Games,game);
  if(index<0)throw new ArgumentException("game");
  this.process=process;this.session=Path.GetFullPath(session);this.game=game;this.port=port;
  title=Convert.ToUInt64("00040000"+CtrStorage.Titles[index],16);
  party=game.StartsWith("EK")?0x8ce1cf8:game.StartsWith("EC")?0x8cfb26c:game.StartsWith("BN")?0x34195e10:0x33f7fa44;
 }

 [DllImport("iphlpapi.dll")]
 static extern uint GetExtendedUdpTable([Out] byte[] table,ref int size,bool sorted,int family,int tableClass,int reserved);

 // AF_INET / UDP_TABLE_OWNER_PID. Windows stores the port in network order
 // in the first two bytes of a DWORD. Reject shared or foreign bindings.
 bool OwnsPort(){
  if(disposed)throw new ObjectDisposedException("CtrAutomationRpc");
  if(process.HasExited)throw new InvalidOperationException("Azahar");
  int size=4096;
  for(int attempt=0;attempt<4;attempt++){
   byte[] table=new byte[size];
   uint error=GetExtendedUdpTable(table,ref size,false,2,1,0);
   if(error==122)continue;
   if(error!=0)throw new System.ComponentModel.Win32Exception((int)error);
   int count=BitConverter.ToInt32(table,0);
   bool found=false;
   for(int i=0,p=4;i<count;i++,p+=12){
    if((table[p+4]<<8|table[p+5])!=port)continue;
    uint address=BitConverter.ToUInt32(table,p);
    if(address!=0&&address!=0x0100007f)continue;
    if(found||BitConverter.ToInt32(table,p+8)!=process.Id)
     throw new InvalidOperationException("Azahar RPC (UDP "+port+")");
    found=true;
   }
   return found;
  }
  throw new IOException("Azahar RPC (UDP)");
 }

 void Connect(){
  if(client!=null)return;
  client=new UdpClient(AddressFamily.InterNetwork);
  client.Connect(IPAddress.Loopback,port);
  client.Client.SendTimeout=Timeout;
  reader=new PartyReader.AzaharReader(client);
 }
 void Disconnect(){
  if(client!=null)client.Close();
  client=null;reader=null;
 }
 void Send(int type,params int[] args){
  int bytes=args.Length*4;
  var packet=new byte[16+bytes];
  Buffer.BlockCopy(new[]{2,++id,type,bytes},0,packet,0,16);
  Buffer.BlockCopy(args,0,packet,16,bytes);
  client.Client.ReceiveTimeout=type==SaveState||type==LoadState?20000:type==TakeScreenshot?12000:Timeout;
  client.Send(packet,packet.Length);
 }
 byte[] Receive(int type){
  IPEndPoint peer=null;
  var response=client.Receive(ref peer);
  if(response.Length<16||BitConverter.ToInt32(response,0)!=2||BitConverter.ToInt32(response,4)!=id||
     BitConverter.ToInt32(response,8)!=type||BitConverter.ToInt32(response,12)!=response.Length-16)
   throw new InvalidDataException("Azahar RPC #"+type);
  return response;
 }
 byte[] Request(int type,params int[] args){
  Send(type,args);
  return Receive(type);
 }
 void Verify(){
  if(!OwnsPort())throw new IOException(UI.T("请启用 Azahar RPC","Enable Azahar RPC"));
  Connect();
  // Do not change the emulator's global process selection. 0xffffffff
  // means the default application, otherwise the selected PID must match.
  var selected=Request(GetProcess,0,0);
  if(selected.Length!=20)throw new InvalidDataException("Azahar RPC (PID)");
  uint pid=BitConverter.ToUInt32(selected,16);
  var list=Request(ProcessList,0,Int32.MaxValue);
  if(list.Length<20||(list.Length-20)%20!=0||BitConverter.ToInt32(list,16)!=(list.Length-20)/20)
   throw new InvalidDataException("Azahar RPC (ProcessList)");
  bool found=false;
  for(int p=20;p<list.Length;p+=20){
   ulong app=BitConverter.ToUInt64(list,p+4);
   if((app>>32)!=0x00040000)continue;
   if(app!=title||found||(pid!=UInt32.MaxValue&&pid!=BitConverter.ToUInt32(list,p)))
    throw new InvalidOperationException("Azahar RPC ("+app.ToString("X16")+")");
   found=true;
  }
  if(!found)throw new InvalidOperationException("Azahar RPC ("+title.ToString("X16")+")");
 }

 // QSaveFile replaces the reply atomically. Only the nonce of this operation
 // may acknowledge it. Never resend a timed-out command (especially step).
 bool Frame(string op){
  string token=Guid.NewGuid().ToString("N"),tmp=Path.Combine(session,token+".tmp");
  string path=Path.Combine(session,"frame.request"),reply=Path.Combine(session,"frame.reply");
  string command=token+" "+op;
  try{
   File.WriteAllText(tmp,command,Encoding.ASCII);
   File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
  var watch=Stopwatch.StartNew();
  while(watch.ElapsedMilliseconds<2500){
   Thread.Sleep(5);
   if(process.HasExited)break;
   if(!File.Exists(reply))continue;
   string text;
   try{
    using(var f=new FileStream(reply,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    using(var r=new StreamReader(f))text=r.ReadToEnd();
   }catch(UnauthorizedAccessException ex){
    // A handle can briefly report ERROR_ACCESS_DENIED during replacement.
    // Stay within the original timeout and never resend the command.
    if((ex.HResult&65535)!=5)throw;
    continue;
   }catch(IOException ex){
    // Windows can deny a new handle while Qt replaces the old reply.
    // Poll for the original nonce again, never resend an input or a step.
    int code=ex.HResult&65535;
    if(code!=2&&code!=32&&code!=33)throw;
    continue;
   }
   if(text==token+" paused")return true;
   if(text==token+" running")return false;
   if(text.StartsWith(token,StringComparison.Ordinal))throw new InvalidOperationException("Azahar "+op);
  }
  try{if(File.ReadAllText(path)==command)File.Delete(path);}catch(IOException){}
  throw new TimeoutException("Azahar "+op);
 }
 internal bool IsPaused(){lock(gate){Verify();return Frame("status");}}
 internal void Pause(){
  lock(gate){
   Verify();
   if(!Frame("pause"))throw new InvalidOperationException("Azahar pause");
   Thread.Sleep(160);
  }
 }
 internal void Resume(){
  lock(gate){
   Verify();
   if(Frame("resume"))throw new InvalidOperationException("Azahar resume");
  }
 }
 internal void Step(){
  lock(gate){
   Verify();
   if(!Frame("step"))throw new InvalidOperationException("Azahar step");
   Thread.Sleep(80);
  }
 }
 internal void CircleUp(){
  lock(gate){
   Verify();
   held=true;
   try{
    // Azahar SetInput packs signed circle pad X and Y into the last word.
    if(Request(SetInput,0,1<<3,0,150<<16).Length!=16)throw new InvalidDataException("Azahar RPC (Circle Pad)");
   }catch{TryRelease();throw;}
  }
 }
 void Input(int mask){
  if(Request(SetInput,mask,0,0,0).Length!=16)throw new InvalidDataException("Azahar RPC (SetInput)");
  held=mask!=0;
 }
 internal void Press(string button){
  int bit=Array.IndexOf(Buttons,(button??"").ToUpperInvariant());
  if(bit<0)throw new ArgumentException("button");
  lock(gate){
   Verify();
   held=true; // A lost reply does not imply the button was never pressed.
   try{Input(1<<bit);}catch{TryRelease();throw;}
  }
 }
 internal void Release(){
  lock(gate){
   if(!held)return;
   try{Verify();Input(0);}catch{TryRelease();throw;}
  }
 }
 void TryRelease(){
  if(!held)return;
  // A pending stale response must not prevent the release request.
  Disconnect();
  try{Verify();Input(0);}
  catch(IOException){}catch(System.ComponentModel.Win32Exception){}
  catch(InvalidOperationException){}catch(InvalidDataException){}
 }
 internal byte[] Snapshot(){lock(gate){Verify();return CtrTimeFinder.Snapshot(game,reader);}}
 internal byte[] Party(){return PartyAt(0);}
 internal byte[] PartyAt(int slot){
  if(slot<0||slot>=6)throw new ArgumentOutOfRangeException("slot");
  return Read(party+484*slot,232);
 }
 internal byte[] Read(int addr,int length){
  if(addr<0)throw new ArgumentOutOfRangeException("addr");
  if(length<=0||length>32768)throw new ArgumentOutOfRangeException("length");
  lock(gate){
   Verify();
   var data=new byte[length];
   Buffer.BlockCopy(reader.Read(addr,length),16,data,0,length);
   return data;
  }
 }

 // Azahar queues the capture on its render thread. While paused, send once
 // and drive the next render with bounded Qt steps, never Resume. No other
 // UDP transaction can consume the reply while this instance holds the lock.
 // Sample the RNG after this operation: a capture can cost 1-3 video frames.
 internal byte[] Screenshot(){
  lock(gate){
   Verify();
   bool paused=Frame("status");
   if(paused&&held)throw new InvalidOperationException("Azahar screenshot (SetInput)");
   byte[] info;
   Send(TakeScreenshot,1,0);
   try{
    if(paused){
     bool ready=client.Client.Poll(50000,SelectMode.SelectRead);
     for(int i=0;i<3&&!ready;i++){
      if(!Frame("step"))throw new InvalidOperationException("Azahar step");
      ready=client.Client.Poll(i==2?1000000:180000,SelectMode.SelectRead);
     }
     if(!ready)throw new TimeoutException("Azahar screenshot");
    }
    info=Receive(TakeScreenshot);
   }catch{Disconnect();throw;}
   if(info.Length!=32)throw new InvalidDataException("Azahar RPC (ScreenshotInfo)");
   int status=BitConverter.ToInt32(info,16),size=BitConverter.ToInt32(info,28);
   if(status!=0)throw new IOException("Azahar screenshot ("+status+")");
   if(size<24||size>4*1024*1024)throw new InvalidDataException("Azahar RPC (PNG)");
   var png=new byte[size];
   for(int pos=0;pos<size;pos+=32768){
    int length=Math.Min(32768,size-pos);
    var chunk=Request(ReadScreenshot,pos,length);
    if(chunk.Length!=16+length)throw new InvalidDataException("Azahar RPC (ReadScreenshot)");
    Buffer.BlockCopy(chunk,16,png,pos,length);
   }
   if(BitConverter.ToUInt64(png,0)!=0x0A1A0A0D474E5089UL)throw new InvalidDataException("Azahar RPC (PNG)");
   if(paused&&!Frame("status"))throw new InvalidOperationException("Azahar pause");
   return png;
  }
 }

 internal void Save(int slot){State(slot,false);}
 internal void Load(int slot){State(slot,true);}
 void State(int slot,bool load){
  if(slot<0||slot>10)throw new ArgumentOutOfRangeException("slot");
  lock(gate){
   Verify();
   if(held||!Frame("status"))throw new InvalidOperationException("Azahar pause");
   var response=Request(load?LoadState:SaveState,slot,0);
   if(response.Length!=20||BitConverter.ToUInt32(response,16)!=1)
    throw new IOException(UI.T("即时状态操作失败","State error"));
   // The acknowledgement only queues a core signal. A paused core processes
   // it on the next step. Loading tears down and recreates the RPC listener.
   if(!Frame("step"))throw new InvalidOperationException("Azahar step");
   Thread.Sleep(1000);
   if(load){
    Disconnect();
    var watch=Stopwatch.StartNew();
    while(true){
     if(watch.ElapsedMilliseconds>=8000)throw new TimeoutException("Azahar RPC (LoadState)");
     try{if(OwnsPort()){Verify();break;}}
     catch(SocketException){Disconnect();}
     Thread.Sleep(60);
    }
   }else Verify();
   if(!Frame("status"))throw new InvalidOperationException("Azahar pause");
  }
 }
 public void Dispose(){
  lock(gate){
   if(disposed)return;
   try{TryRelease();}finally{Disconnect();disposed=true;}
  }
 }
}
