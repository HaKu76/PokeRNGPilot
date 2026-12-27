using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

// Feed complete Azahar RPC packets to the desktop reader. No socket, emulator or save.
static class TrackerCtrOpponent {
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 // Citra-Tracker-v2: foe parties, active species, PP bases, player parties.
 static readonly int[][] Maps={
  new[]{0x08803ecc,0x08804acc,0x084208c8,0x08203fe0,0x08205af0,0x08804a70,0x08803f28},
  new[]{0x08805638,0x08804af4,0x08432d80,0x0820430c,0x08205e1c,0x08804a94,0x08803f50},
  new[]{0x32a69cbc,0x32a84260,0x34156920,0x3000994e,0x3000994e,0x32a6a860,0x32a836bc},
  new[]{0x32993404,0x329ac260,0x33f40d70,0x3000994e,0x3000994e,0x32992860,0x329ab6bc}
 };
 delegate string Opponent(string version,Func<int,int,byte[]> read,string[] party,out int gender,out uint ec,out bool wild,out string opponentRoster);
 static Opponent Battle;
 static Action<byte[],int,int,uint> Words;
 static Func<string,byte[],string> Overlay;
 const uint Key=16u<<13; // CDAB shuffle
 static string code,scenario;
 static int group;
 static bool Six{get{return group<2;}}
 static int MaxSpecies{get{return Six?721:group==2?802:807;}}
 static void Check(bool ok,string message){if(!ok)throw new Exception(code+" "+scenario+" "+message);}
 static void Half(byte[] packet,int offset,int value){BitConverter.GetBytes((ushort)value).CopyTo(packet,offset);}
 static byte[] Slot(int species,int pid=77,int hp=8,int sex=1,uint key=Key,int handler=1){
  var packet=new byte[382];
  BitConverter.GetBytes(key).CopyTo(packet,16);
  // Shuffled PK6/7 fields at stored offsets, followed by the detached party data.
  int a=16+120,b=16+176;
  Half(packet,a,species);Half(packet,a+4,123);Half(packet,a+16,pid);
  packet[a+21]=(byte)(25|(sex<<1));packet[16+35]=(byte)handler;
  packet[16+50]=37;packet[16+90]=242;
  packet[b+26]=33;packet[b+34]=35;
  packet[360]=4;packet[364]=5;packet[368]=(byte)hp;packet[370]=20;
  int sum=0;
  for(int p=24;p<248;p+=2)sum+=BitConverter.ToUInt16(packet,p);
  Half(packet,22,sum);
  Words(packet,24,224,key);Words(packet,360,22,key);
  return packet;
 }
 static string Row(int species,int pid=77,int hp=8,int handler=1){
  return species+" "+pid+" 5 0 20 0 0 0 0 0 "+hp+" 0 33 35 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 123 "+
   (handler==0?242:handler==1?37:-1)+" 0 4 3";
 }
 static void Stages(){
  string row=Row(1);
  var buf=new byte[80];
  buf[36]=8;buf[37]=35;
  Check(Overlay(row,buf)==row,"empty stages");
  new byte[]{7,8,9,5,4,6,12}.CopyTo(buf,16);
  string live=Overlay(row,buf);
  Check(live.Split().Length==41&&live.Split()[13]=="8"&&live.Split()[34]=="9","stage overlay");
  Check(Overlay(row,new byte[79])==row&&Overlay(row,null)==row,"short overlay");
  buf[36]=36;Check(Overlay(row,buf)==row,"PP above max");
  buf[36]=0;buf[37]=65;Check(Overlay(row,buf)==row,"PP cap");
  buf[37]=64;Check(Overlay(row,buf).Split()[13]=="0","empty PP");
  buf[51]=1;Check(Overlay(row,buf)==row,"PP without move");
  buf[51]=0;buf[22]=13;Check(Overlay(row,buf)==row,"invalid stage");
 }
 // Every address is relative to one version's known RPC layout. Faults can
 // affect only the second read of an address, as during a switch or revival.
 sealed class Snapshot {
  readonly Dictionary<Tuple<int,int>,Func<int,byte[]>> packets=new Dictionary<Tuple<int,int>,Func<int,byte[]>>();
  readonly Dictionary<Tuple<int,int>,int> calls=new Dictionary<Tuple<int,int>,int>();
  readonly int[] map=Maps[group];
  readonly int kind,stride=Six?580:816,offset=Six?266:496,before=Six?24:26;
  readonly int count;
  readonly string[] party={"","","-","-","-","-","-","-","-","-1 -1"};
  readonly int species;
  int Active{get{return map[2];}}
  int Foe(int slot){return map[kind]+484*slot;}
  int Own(int slot){return map[5+kind]+484*slot;}
  int PP(int slot){return map[3+kind]+stride*((Six?count:12)+slot);}
  void Put(int address,int length,Func<int,byte[]> reply){packets[Tuple.Create(address,length)]=reply;}
  void Put(int address,byte[] packet){Put(address,packet.Length-16,n=>packet);}
  byte[] Read(int address,int length){
   var key=Tuple.Create(address,length);
   Check(packets.ContainsKey(key),"unexpected RPC "+address.ToString("X8")+" length "+length);
   int n;calls.TryGetValue(key,out n);calls[key]=++n;
   var packet=packets[key](n);
   // AzaharReader.Packet rejects truncated packets before CtrOpponent sees them.
   if(packet.Length!=16+length)throw new InvalidDataException();
   return (byte[])packet.Clone();
  }
  static byte[] Species(int dex){var packet=new byte[18];Half(packet,16,dex);return packet;}
  static byte[] Points(byte pp){var packet=new byte[17];packet[16]=pp;return packet;}
  static byte[] Vitals(int hp,int max,int level){
   var packet=new byte[27];Half(packet,16,max);Half(packet,18,hp);
   packet[24]=26;packet[26]=(byte)level;return packet;
  }
  byte[] State(int stage){
   var packet=new byte[16+(Six?68:81)];
   packet[16]=17;packet[17]=9;
   if(!Six)packet[96]=26;
   new byte[]{(byte)stage,8,9,5,4,6,6}.CopyTo(packet,16+before-20);
   packet[16+before]=8;packet[17+before]=35;
   return packet;
  }
  void Live(int pp,int stage){
   Put(pp-offset,Vitals(31,40,12));Put(pp-before,State(stage));
  }
  internal Snapshot(bool trainer,int size,int last,int dex){
   kind=trainer?1:0;count=size;species=dex;
   Put(Active,Species(species));
   for(int i=0;i<2;i++){
    Put(map[3+i],Points(64));
    for(int j=0;j<6;j++)Put(map[i]+484*j,new byte[382]);
   }
   for(int i=0;i<last;i++)Put(Foe(i),Slot(2));
   Put(Foe(last),Slot(species));
   Live(PP(last),7);
   for(int i=0;i<count;i++){
    int dexOwn=i+1;
    var stale=Row(dexOwn).Split();stale[20]="234";stale[32]="0";stale[13]="7";
    party[2+i]=String.Join(" ",stale);
    int slot=count-1-i;
    Put(Own(slot),Slot(dexOwn));Live(map[3+kind]+stride*slot,8+slot%4);
   }
  }
  void Repeated(string mode){
   Put(Foe(0),366,n=>Slot(species,78,mode=="bothAlive"||mode=="revival"&&n>=3?8:0));
   Put(Foe(1),Slot(species,77,mode=="bothDown"?0:8));
   Put(PP(0)-offset,Vitals(mode=="swappedHP"?8:0,20,5));
   Put(PP(1)-offset,11,n=>{
    // The first and last samples agree. The live read between them must
    // still reject a conflicting, impossible or incomplete HP sample.
    if(n==2&&mode=="shortLive")return new byte[26];
    int hp=mode=="hpMismatch"?9:8;
    if(n==2&&mode=="invalidLive")hp=25;
    if(mode=="swappedHP"||mode=="fainted"&&n==2)hp=0;
    return Vitals(hp,mode=="maxChanged"&&n==2?21:20,mode=="levelChanged"&&n==2?6:5);
   });
  }
  internal void Run(string mode,bool repeated){
   scenario=mode;
   if(repeated)Repeated(mode);
   switch(mode){
    case "idle":Put(Active,Species(0));break;
    case "invalidDex":Put(Active,Species(MaxSpecies+1));Put(Foe(0),Slot(MaxSpecies+1));break;
    case "benchChanged":Put(Foe(0),366,n=>Slot(n==1?2:3));break;
    case "benchGrew":Put(Foe(2),366,n=>n==1?new byte[382]:Slot(3));break;
    case "overlap":Put(map[1-kind],Slot(species));break;
    case "pp":Put(map[3+kind],Points(65));break;
    case "switch":Put(Active,2,n=>Species(n==1?species:2));break;
    case "sameSpecies":Put(Foe(0),366,n=>Slot(species,n==1?77:78));break;
    case "changedEC":Put(Foe(0),366,n=>Slot(species,77,8,1,n==1?Key:Key+1));break;
    case "changedGender":Put(Foe(0),366,n=>Slot(species,77,8,n==1?1:0));break;
    case "invalid":case "badRecheck":
     Put(Foe(0),366,n=>{var p=Slot(species);if(mode=="invalid"||n>1)p[22]^=1;return p;});break;
    case "brokenRoster":var broken=Slot(1);broken[22]^=1;Put(Own(1),broken);break;
    case "duplicateRoster":Put(Own(1),Slot(2));break;
    case "ambiguousAlly":party[3]=party[2];Put(Own(0),Slot(1));break;
    case "shortRoster":Put(Own(1),366,n=>new byte[381]);break;
    // Same enemy throughout. The player can still switch while we read
    // live data. Never publish half the new party or log a wild encounter.
    case "allySwitch":Put(Own(0),366,n=>Slot(n==1?2:1));Put(Own(1),366,n=>Slot(n==1?1:2));break;
    case "allyPID":Put(Own(0),366,n=>Slot(2,n==1?77:78));break;
    case "allyEC":Put(Own(0),366,n=>Slot(2,77,8,1,n==1?Key:Key+1));break;
    case "allyGender":Put(Own(0),366,n=>Slot(2,77,8,n==1?1:0));break;
    case "allyHP":Put(Own(1),366,n=>Slot(1,77,n==1?8:7));break;
    case "allyCorrupt":Put(Own(1),366,n=>{var p=Slot(1);if(n>1)p[22]^=1;return p;});break;
    case "allyShort":Put(Own(1),366,n=>n==1?Slot(1):new byte[381]);break;
    case "shortVitals":Put(PP(0)-offset,11,n=>new byte[26]);break;
    case "invalidStage":Put(PP(0)-before,State(13));break;
    case "invalidAbility":
     if(Six){var v=Vitals(31,40,12);v[24]=192;Put(PP(0)-offset,v);}
     else {var b=State(7);b[96]=234;Put(PP(0)-before,b);}
     break;
    case "invalidType":var t=State(7);t[17]=18;Put(PP(0)-before,t);break;
    case "badHP":Put(PP(0)-offset,Vitals(41,40,12));break;
    case "male":Put(Foe(0),Slot(species,77,8,0,Key,0));break;
    case "unknown":Put(Foe(0),Slot(species,77,8,2,Key,2));break;
   }
   var original=(string[])party.Clone();
   int gender;uint ec;bool wild;
   string opponentRoster;
   string foe=Battle(code,Read,party,out gender,out ec,out wild,out opponentRoster);
   int size=mode=="trainer"?1:mode=="later"||mode=="survivor"?2:mode=="full"?6:0;
   if(size==0)Check(opponentRoster==null,"unconfirmed trainer snapshot");
   else{
    Check(opponentRoster!=null,"missing trainer snapshot");
    var slots=opponentRoster.Split('|');
    Check(slots.Length==size+1&&slots[0]=="ctr-party "+(size-1),"trainer slot count");
    Check(slots[size].StartsWith(species+" "),"active trainer species");
   }
   bool roster=mode=="brokenRoster"||mode=="duplicateRoster"||mode=="ambiguousAlly"||mode=="shortRoster"||
    mode.StartsWith("ally",StringComparison.Ordinal);
   bool live=mode=="wild"||mode=="trainer"||mode=="later"||mode=="full"||mode=="maxSpecies"||mode.StartsWith("bench")||
    mode=="survivor"||mode=="male"||mode=="unknown";
   bool basic=mode=="shortVitals"||mode=="emptyParty"||mode=="badHP";
   bool partial=mode=="invalidAbility"||mode=="invalidType";
   bool noFoe=!live&&!basic&&!roster&&!partial&&mode!="invalidStage";
   Check(wild==(kind==0&&live),"wild flag");
   if(noFoe){
    Check(foe=="-"&&gender==255&&ec==0&&party.SequenceEqual(original),"stale battle "+foe);
    return;
   }
   Check(ec==Key&&gender==(mode=="male"?0:mode=="unknown"?255:254),"identity");
   var expected=Row(species,77,8,mode=="male"?0:mode=="unknown"?2:1).Split();
   if(!basic&&!repeated){expected[2]="12";expected[4]="40";expected[10]="31";}
   string result=String.Join(" ",expected);
   if(live||roster||partial){
    expected[13]="8";
    result=String.Join(" ",expected,0,32)+" 7 8 9 5 4 6 6 4 3"+(partial?"":" 17 9 26");
   }
   Check(foe==result,"foe "+foe);
   if(roster||mode=="shortVitals"){
    Check(party.SequenceEqual(original),"partial ally update");return;
   }
   for(int i=0;i<count;i++){
    var row=party[2+i].Split();
    Check(row.Length==44&&row[0]==(i+1).ToString()&&row[13]=="8"&&row[20]=="0"&&row[39]=="4"&&
     row[32]==(8+(count-1-i)%4).ToString()&&row[10]=="31","ally order "+i);
   }
  }
 }
 static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  var reader=app.GetType("PartyReader");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  Battle=(Opponent)Delegate.CreateDelegate(typeof(Opponent),reader.GetMethod("CtrBattleTeam",Static));
  Words=(Action<byte[],int,int,uint>)Delegate.CreateDelegate(typeof(Action<byte[],int,int,uint>),reader.GetMethod("Words",Static));
  Overlay=(Func<string,byte[],string>)Delegate.CreateDelegate(typeof(Func<string,byte[],string>),reader.GetMethod("CtrBattleRow",Static));
  try{
   Stages();
   foreach(string version in new[]{"EKJ","EK2","ECR","ECL","BND","BNE","A2A","A2B"}){
    code=version;group=Array.IndexOf(new[]{"EK","EC","BN","A2"},code.Substring(0,2));
    foreach(string mode in new[]{"wild","trainer","later","full","maxSpecies","male","unknown","emptyParty",
     "idle","invalidDex","invalid","badRecheck","switch","sameSpecies","changedEC","changedGender","overlap",
     "pp","brokenRoster","duplicateRoster","ambiguousAlly","shortRoster","shortVitals","badHP","invalidStage",
     "allySwitch","allyPID","allyEC","allyGender","allyHP","allyCorrupt","allyShort",
     "invalidAbility","invalidType","benchChanged","benchGrew"}){
     bool trainer=mode=="trainer"||mode=="later"||mode=="full"||mode.StartsWith("bench");
     new Snapshot(trainer,mode=="full"?6:mode=="emptyParty"?0:2,mode=="full"?5:mode=="later"||mode.StartsWith("bench")?1:0,
      mode=="maxSpecies"?MaxSpecies:1).Run(mode,false);
    }
    foreach(string mode in new[]{"survivor","bothAlive","bothDown","revival","hpMismatch","maxChanged","levelChanged",
     "swappedHP","fainted","invalidLive","shortLive"})
     new Snapshot(true,2,1,1).Run(mode,true);
    new Snapshot(true,0,1,1).Run("noPartyForDuplicate",true);
   }
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+scenario+" "+error.GetBaseException());return 1;}
 }
}
