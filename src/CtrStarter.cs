using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

internal sealed class CtrStarterScene {
 internal readonly string Game,Name,Guide,Offsets;
 internal readonly int Species;
 internal bool Six {get{return IsXY(Game)||IsHoenn(Game);}}
 internal static readonly int[] Fossils={696,698,345,347,138,140,142,410,408,564,566};
 internal bool Fossil {get{return (IsXY(Game)||IsHoenn(Game))&&Fossils.Contains(Species);}}
 internal bool Lucario {get{return Species==448&&IsXY(Game);}}
 internal bool Lapras {get{return Species==131&&IsXY(Game);}}
 internal bool LavaridgeEgg {get{return IsHoenn(Game)&&(Species==360||Species==175);}}
 internal bool Wynaut {get{return IsHoenn(Game)&&Species==360;}}
 internal bool Castform {get{return IsHoenn(Game)&&Species==351;}}
 internal bool Cosplay {get{return IsHoenn(Game)&&Species==25;}}
 internal readonly int SiteIndex;
 internal bool Kecleon {get{return IsHoenn(Game)&&Species==352;}}
 internal bool Electrode {get{return IsHoenn(Game)&&Species==101;}}
 internal bool Regi {get{return IsHoenn(Game)&&Species>=377&&Species<=379;}}
 internal bool Spiritomb {get{return IsHoenn(Game)&&Species==442;}}
 internal bool Voltorb {get{return IsHoenn(Game)&&Species==100;}}
 internal bool CaveOfOrigin {get{return Game=="ECL"&&Species==382||Game=="ECR"&&Species==383;}}
 internal bool EonTicket {get{return Game=="ECL"&&Species==381||Game=="ECR"&&Species==380;}}
 internal bool IslandGift {get{return Game=="ECL"&&Species==380||Game=="ECR"&&Species==381;}}
 internal bool PartyGift {get{return Castform||IslandGift||LavaridgeEgg||Cosplay||LabGift||Fossil||Lucario||Lapras;}}
 internal bool LabGift {get{return IsXY(Game)&&(Species==1||Species==4||Species==7);}}
 internal bool Hotel {get{return (Species==129||Species==133)&&IsXY(Game);}}
 internal readonly int ShaunaChoice;
 internal bool Shauna {get{return ShaunaChoice>=0;}}
 internal bool Corsola {get{return IsHoenn(Game)&&Species==222;}}
 internal bool Skitty {get{return IsHoenn(Game)&&Species==300;}}
 internal bool Makuhita {get{return IsHoenn(Game)&&Species==296;}}
 internal bool Trade {get{return Corsola||Skitty||Makuhita||IsXY(Game)&&(Shauna||Hotel||Species==83||Species==208||Species==625||Species==280);}}
 internal int[] FixedIV {get{
  if(Shauna)return ShaunaChoice==0?new[]{20,20,20,20,20,31}:ShaunaChoice==1?new[]{20,31,20,20,20,20}:new[]{20,20,20,31,20,20};
  if(Castform)return new[]{-1,-1,-1,31,-1,-1};
  if(Lapras)return new[]{31,20,20,20,20,20};
  if(Lucario)return new[]{6,25,16,25,19,31};
  if(Species==280)return new[]{20,20,20,31,20,31};
  if(Makuhita||Species==625)return new[]{-1,31,-1,-1,-1,-1};
  if(Species==208)return new[]{-1,-1,31,-1,-1,-1};
  if(Corsola)return new[]{31,-1,-1,-1,31,-1};
  if(Skitty||Species==83)return new[]{-1,-1,-1,-1,-1,31};
  if(Species==129)return new[]{-1,31,-1,31,-1,-1};
  return null;
 }}
 internal uint TradeOwner {get{return Corsola?325u:Skitty?3239u:Makuhita?30724u:Shauna?37u:Species==280?37110u:Species==625?3447u:Species==208?19250u:Species==133?29294u:Species==129?44285u:185u;}}
 internal bool Locked {get{return (Wild&&!NavTutorial&&!EonTicket&&!Electrode&&!Voltorb&&!Spiritomb&&!Regi&&!Kecleon)||Trade||Lucario||Cosplay;}}
 internal byte[] ResultData(CtrAutomationRpc rpc){
  if(CaveOfOrigin){
   var raw=rpc.Read(0x81feec8,232);
   return PartyReader.CtrGift(raw)==null?null:raw;
  }
  if(NavTutorial)return rpc.Read(0x8d3b9ac,232);
  return Trade?rpc.PartyAt(1):Wild?CtrRoute2.Opponent(rpc,Species):rpc.Party();
 }
 internal bool AcceptsBranch(int choice){return !Shauna||choice==ShaunaChoice;}
 internal bool TradeReady(CtrAutomationRpc rpc){
  var offered=PartyReader.CtrGift(ResultData(rpc));
  if(Corsola)return offered!=null&&offered.Species==182&&(rpc.Read(0x8c81adc+0x305,1)[0]&1)==0;
  if(Skitty)return offered!=null&&offered.Species==327&&(rpc.Read(0x8c81adc+0x304,1)[0]&0x80)==0;
  if(Makuhita)return offered!=null&&offered.Species==287&&(rpc.Read(0x8c81adc+0x304,1)[0]&0x40)==0;
  if(Shauna)return offered!=null&&AcceptsBranch(BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+96,2),0))&&
    (rpc.Read(0x8c7a3d8+0x2f0+190/8,1)[0]&(1<<(190%8)))==0;
  if(Hotel){
   int guest=Species==133?3:0;
   return offered!=null&&(guest==3||offered.Species==130)&&
     BitConverter.ToUInt16(rpc.Read(0x8c7a3d8,2),0)==(0x400|guest);
  }
  int flag=Species==280?320:Species==625?185:Species==208?191:426;
  int requested=Species==625?39:Species==208?370:659;
  return offered!=null&&(Species==280||offered.Species==requested)&&
   (rpc.Read(0x8c7a3d8+0x2f0+flag/8,1)[0]&(1<<(flag%8)))==0;
 }
 internal bool Bridge {get{return Species==143&&IsXY(Game);}}
 internal bool Mascot {get{return Game=="EKJ"&&Species==716||Game=="EK2"&&Species==717;}}
 internal bool NavTutorial {get{return IsHoenn(Game)&&Species==261;}}
 internal bool GiftReady(CtrAutomationRpc rpc){
  // DllField's position is cleared during the post-battle cutscene.
  if(IslandGift)return BitConverter.ToUInt32(rpc.Read(0x8c81adc+334,4),0)==2;
  if(Castform)return CastformReady(rpc.Read(0x8187bd4,44));
  if(Devon)return DevonReady(rpc.Read(0x8187bd4,44));
  if(LavaridgeEgg)return EggReady(Species,rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+147/8,301/8-147/8+1));
  if(!Cosplay)return true;
  return CosplayReady(rpc.Read(0x8187bd4,44),BitConverter.ToUInt16(rpc.Read(0x8c81adc+434,2),0));
 }
 internal bool Devon {get{return Fossil&&IsHoenn(Game);}}
 internal static bool CastformReady(byte[] field){
  return BitConverter.ToUInt16(field,0)==393&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==153&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==297;
 }
 internal static bool DevonReady(byte[] field){
  return BitConverter.ToUInt16(field,0)==287&&BitConverter.ToInt32(field,4)==1&&
   BitConverter.ToSingle(field,32)==225&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==459;
 }
 internal static bool EggReady(int species,byte[] field,byte[] flags){
  // Lavaridge script 2 checks flags 147 (Wynaut), 187 (Togepi) and 301 (story).
  if(field==null||field.Length<44||flags==null||flags.Length<=301/8-147/8)return false;
  bool firstReceived=(flags[0]&(1<<(147%8)))!=0;
  bool secondReceived=(flags[187/8-147/8]&(1<<(187%8)))!=0;
  bool story=(flags[301/8-147/8]&(1<<(301%8)))!=0;
  if(secondReceived||(species==360?firstReceived:species!=175||!firstReceived||!story))return false;
  return BitConverter.ToUInt16(field,0)==9&&BitConverter.ToInt32(field,4)==2&&
   BitConverter.ToSingle(field,32)==1629&&BitConverter.ToSingle(field,36)==74&&BitConverter.ToSingle(field,40)==2529;
 }
 internal static bool CosplayReady(byte[] field,int progress){
  return BitConverter.ToUInt16(field,0)==242&&BitConverter.ToSingle(field,32)==441&&
   BitConverter.ToSingle(field,40)==261&&progress==1;
 }
 internal bool Wurmple {get{return IsHoenn(Game)&&Species==265;}}
 internal static bool WurmpleReady(byte[] pos,byte[] dex){
  // ORAS Pokédex, species 265. Check all four seen regions and the encounter counter.
  for(int region=0;region<4;region++)if((dex[0x68+33+region*0x60]&1)!=0)return false;
  return BitConverter.ToUInt16(dex,0x896)==0&&BitConverter.ToInt32(pos,0)==23&&BitConverter.ToInt32(pos,4)==2&&
   BitConverter.ToSingle(pos,32)==1719&&BitConverter.ToSingle(pos,36)==2&&BitConverter.ToSingle(pos,40)==2691;
 }
 internal bool Route2 {get{return Species==16&&IsXY(Game);}}
 internal bool Zygarde {get{return Species==718&&IsXY(Game);}}
 internal bool Mewtwo {get{return Species==150&&IsXY(Game);}}
 internal bool Bird {get{return IsXY(Game)&&Species>=144&&Species<=146;}}
 internal bool Legendary {get{return Regi||CaveOfOrigin||EonTicket||Mascot||Zygarde||Mewtwo||Bird;}}
 internal bool AcceptsRoamer(int species){return !Bird||Species==species;}
 internal bool BirdReady(byte[] pos,byte[] roamer,int step){
  return Bird&&step==1&&BitConverter.ToUInt16(pos,0)==351&&BitConverter.ToInt32(pos,4)==0&&
   BitConverter.ToSingle(pos,32)==333&&BitConverter.ToSingle(pos,36)==-51&&BitConverter.ToSingle(pos,40)==333&&
   AcceptsRoamer(BitConverter.ToUInt16(roamer,0)&1023)&&(roamer[7]>>4)==2;
 }
 internal bool Wild {get{return Spiritomb||Electrode||Kecleon||Voltorb||NavTutorial||Wurmple||Bridge||Route2||Legendary;}}
 internal static bool InFront(byte[] pos){
  return BitConverter.ToUInt16(pos,0)==341&&BitConverter.ToInt32(pos,4)==0&&
   BitConverter.ToSingle(pos,32)==711&&BitConverter.ToSingle(pos,36)==3&&BitConverter.ToSingle(pos,40)==747;
 }
 internal static bool TicketReady(byte[] field,byte[] progress){
  return BitConverter.ToUInt16(field,0)==215&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==369&&BitConverter.ToSingle(field,36)==38&&BitConverter.ToSingle(field,40)==333&&
   BitConverter.ToUInt16(progress,2)==1;
 }
 internal bool VoltorbReady(byte[] field,byte[] flags){
  int i=SiteIndex;
  return Voltorb&&BitConverter.ToUInt16(field,0)==139&&BitConverter.ToInt32(field,4)==2&&
   BitConverter.ToSingle(field,32)==new[]{243,459,531,567}[i]&&BitConverter.ToSingle(field,36)==2&&
   BitConverter.ToSingle(field,40)==new[]{369,405,405,135}[i]&&(BitConverter.ToUInt16(flags,0)&(128<<i))==0;
 }
 internal bool KecleonReady(byte[] field,int work,int flags){
  if(!Kecleon||BitConverter.ToUInt16(field,0)!=(SiteIndex==3?9:48)||BitConverter.ToInt32(field,4)!=0)return false;
  float x=BitConverter.ToSingle(field,32),z=BitConverter.ToSingle(field,36),y=BitConverter.ToSingle(field,40);
  if(SiteIndex==0)return x==1917&&z==2&&y==2169&&work==1&&(flags&192)==0;
  if(SiteIndex==3)return x==1503&&y==2403&&z==74&&(flags&192)==64;
  int shift=SiteIndex*2;
  if(work!=2||((flags>>shift)&3)!=1)return false;
  return SiteIndex==1?x==2115&&z==-52&&y==2079:SiteIndex==2&&x==2259&&z==2&&y==3195;
 }
 internal bool ElectrodeReady(byte[] field,int flags){
  bool sapphire=Game=="ECL";
  int i=SiteIndex;
  return Electrode&&BitConverter.ToUInt16(field,0)==(sapphire?97:174)&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==(sapphire?513+i*18:261-i*18)&&BitConverter.ToSingle(field,36)==2&&
   BitConverter.ToSingle(field,40)==909+i*18&&(flags&(1<<((sapphire?2:4)+i)))==0;
 }
 internal bool RegiReady(byte[] field,int flags){
  if(!Regi)return false;
  int index=Species-377;
  return BitConverter.ToUInt16(field,0)==new[]{77,158,159}[index]&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==1089&&BitConverter.ToSingle(field,40)==261&&
   BitConverter.ToSingle(field,36)==(index==2?-7:2)&&(flags&(16<<index))==0;
 }
 internal bool SpiritombReady(byte[] field,int story,int flags){
  return Spiritomb&&BitConverter.ToUInt16(field,0)==155&&BitConverter.ToInt32(field,4)==3&&
   BitConverter.ToSingle(field,32)==27&&BitConverter.ToSingle(field,36)==-200.5f&&BitConverter.ToSingle(field,40)==423&&
   (story&224)==32&&(flags&4)==0;
 }
 internal bool WildReady(CtrAutomationRpc rpc){
  if(Regi)return RegiReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+131,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Spiritomb)return SpiritombReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+37,1)[0],
    rpc.Read(0x8c81adc+0x2f0+115,1)[0])&&PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Electrode)return ElectrodeReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+130,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Kecleon)return KecleonReady(rpc.Read(0x8187bd4,44),BitConverter.ToUInt16(rpc.Read(0x8c81adc+326,2),0),
    rpc.Read(0x8c81adc+0x2f0+(SiteIndex==0?87:63),1)[0])&&PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Voltorb)return VoltorbReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+115,2))&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(CaveOfOrigin){
   byte[] field=rpc.Read(0x8187bd4,44);
   int flag=Species==382?743:744;
   return BitConverter.ToUInt16(field,0)==(Species==382?121:122)&&BitConverter.ToInt32(field,4)==0&&
    BitConverter.ToSingle(field,32)==387&&BitConverter.ToSingle(field,40)==387&&
    BitConverter.ToSingle(field,36)==(Species==382?-142:-70)&&
    (rpc.Read(0x8c81adc+0x2f0+flag/8,1)[0]&(1<<(flag%8)))==0&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  }
  if(EonTicket)return TicketReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+334,4))&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(NavTutorial){
   var field=rpc.Read(0x8187bd4,44);
   return BitConverter.ToUInt16(field,0)==23&&BitConverter.ToInt32(field,4)==0&&
    BitConverter.ToSingle(field,32)==1899&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==2367&&
    BitConverter.ToUInt32(ResultData(rpc),0)==0&&PartyReader.CtrGift(rpc.Party())!=null;
  }
  if(Wurmple)return WurmpleReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81fe4,0x898))&&
   PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Route2)return CtrRoute2.Ready(rpc);
  if(Bird)return BirdReady(rpc.Read(0x81828ec,44),rpc.Read(0x8c7d254,8),
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+460,2),0))&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species)==null;
  if(Zygarde||Mewtwo){
   int flag=Zygarde?886:1059;
   return BitConverter.ToUInt16(rpc.Read(0x81828ec,2),0)==(Zygarde?346:319)&&
    (rpc.Read(0x8c7a3d8+0x2f0+flag/8,1)[0]&(1<<(flag%8)))==0&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species)==null;
  }
  if(Mascot){
   var pos=rpc.Read(0x81828ec,44);
   return InFront(pos)&&
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+404,2),0)==5&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species)==null;
  }
  return BitConverter.ToUInt16(rpc.Read(0x81828ec,2),0)==264&&
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+254,2),0)==5&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species)==null;
 }
 internal int TapSteps(int attempt){
  if(Kecleon&&SiteIndex==3)return 5;
  if(Kecleon&&SiteIndex==1&&(Game=="ECR"||attempt>0))return 5;
  if((Castform||Skitty)&&Game=="ECR")return 5;
  if(Corsola||Electrode||Regi)return 5;
  if(Voltorb)return Game=="ECL"&&SiteIndex==0?3:5;
  return Devon&&attempt>0?5:3;
 }
 internal bool StartsBattle {get{return Wild?!NavTutorial:IsHoenn(Game)&&!Trade&&!PartyGift;}}
 internal bool Ultra {get{return Game=="A2A"||Game=="A2B";}}
 internal int OwnerAddress {get{return IsXY(Game)?0x8c79c3c:IsHoenn(Game)?0x8c81340:Ultra?0x33012818:0x330d67d0;}}
 internal int Typical {
  get{
   if(Regi)return Candidates(null)[0];
   if(Spiritomb)return Game=="ECL"?63:62;
   if(CaveOfOrigin)return Game=="ECR"?3920:3935;
   if(Lapras||Lucario)return 21;
   if(Devon&&(Game=="ECL"&&(Species==138||Species==566||Species==698)||
              Game=="ECR"&&(Species==138||Species==140||Species==142||Species==345||Species==564)))return 82;
   if(Fossil)return 83;
   if(LabGift)return Game=="EK2"&&Species!=4?4:5;
   if(Hotel)return Species==133&&Game=="EKJ"?3:2;
   if(Kecleon&&SiteIndex==3)return Game=="ECL"?63:62;
   if(Kecleon)return SiteIndex==0?64:Game=="ECL"?62:63;
   if(Electrode)return Game=="ECL"?211:213;
   if(Voltorb)return (Game=="ECL"?new[]{206,207,207,207}:new[]{209,209,207,207})[SiteIndex];
   if(EonTicket)return 63;
   if(IslandGift)return Game=="ECL"?2:3;
   if(LavaridgeEgg)return 3;
   if(Castform)return 3;
   if(Cosplay)return 5;
   if(Corsola)return 3;
   if(Skitty)return Game=="ECR"?3:2;
   if(Makuhita)return Game=="ECR"?2:3;
   if(Trade)return Species==280&&Game=="EK2"?2:3;
   if(NavTutorial)return Game=="ECL"?69:71;
   if(Wurmple)return Game=="ECL"?104:105;
   if(Bird)return 177;
   if(Mewtwo)return 65;
   if(Zygarde)return Game=="EKJ"?63:62;
   if(Mascot)return Game=="EKJ"?221:271;
   if(Bridge)return 63;
   if(Wild)return 76;
   if(Game=="ECR")return Species==252?189:Species==255?140:141;
   if(Game=="ECL")return Species==252?189:140;
   if(Game=="EKJ")return Species==650?280:Species==653?274:320;
   if(IsXY(Game))return Species==656?320:Species==653?273:272;
   return 115;
  }
 }
 static bool IsXY(string game){return game=="EKJ"||game=="EK2";}
 static bool IsHoenn(string game){return game=="ECR"||game=="ECL";}
 internal static bool Supports(string game){return Array.IndexOf(CtrStorage.Games,game)>=0;}
 internal static CtrStarterScene[] List(string game){
  if(!Supports(game))return new CtrStarterScene[0];
  string[] names=File.ReadAllLines(Pilot.Resource(UI.English?@"assets\gen3\species_en.txt":@"assets\gen3\species_zh.txt"));
  int first=IsXY(game)?650:IsHoenn(game)?252:722;
  var list=new[]{0,3,6}.Select(i=>new CtrStarterScene(game,first+i,names[first+i-1])).ToList();
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,265,names[264]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,261,names[260]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,296,names[295]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,25,names[24]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,360,names[359]));
  if(IsHoenn(game))foreach(int n in Fossils)list.Add(new CtrStarterScene(game,n,names[n-1]));
  if(IsHoenn(game)){int n=game=="ECL"?380:381;list.Add(new CtrStarterScene(game,n,names[n-1]));
   int ticket=game=="ECL"?381:380;list.Add(new CtrStarterScene(game,ticket,names[ticket-1]));
   for(int i=0;i<4;i++)list.Add(new CtrStarterScene(game,100,names[99]+" "+(i+1),siteIndex:i));
   list.Add(new CtrStarterScene(game,351,names[350]));
   list.Add(new CtrStarterScene(game,300,names[299]));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，桥上）"," (Route 120, bridge)")));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，桥北）"," (Route 120, north of bridge)"),siteIndex:1));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，南段）"," (Route 120, south)"),siteIndex:2));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（釜炎镇）"," (Lavaridge Town)"),siteIndex:3));
   bool sapphire=game=="ECL";
   list.Add(new CtrStarterScene(game,101,names[100]+(sapphire?UI.T("（左上）"," (upper left)"):UI.T("（右上）"," (upper right)"))));
   list.Add(new CtrStarterScene(game,101,names[100]+(sapphire?UI.T("（右下）"," (lower right)"):UI.T("（左下）"," (lower left)")),siteIndex:1));
   list.Add(new CtrStarterScene(game,222,names[221]));
   int origin=game=="ECL"?382:383;
   list.Add(new CtrStarterScene(game,origin,names[origin-1]));
   list.Add(new CtrStarterScene(game,175,names[174]));
   list.Add(new CtrStarterScene(game,442,names[441]));
   if(game=="ECL")list.Add(new CtrStarterScene(game,377,names[376]));
  }
  if(IsXY(game)){list.Add(new CtrStarterScene(game,16,names[15]));list.Add(new CtrStarterScene(game,83,names[82]));
   foreach(int n in new[]{1,4,7})list.Add(new CtrStarterScene(game,n,names[n-1]));
   list.Add(new CtrStarterScene(game,143,names[142]));
   list.Add(new CtrStarterScene(game,129,names[128]));
   list.Add(new CtrStarterScene(game,133,names[132]));
   foreach(int n in Fossils)list.Add(new CtrStarterScene(game,n,names[n-1]));
   list.Add(new CtrStarterScene(game,208,names[207]));
   list.Add(new CtrStarterScene(game,448,names[447]));
   list.Add(new CtrStarterScene(game,131,names[130]));
   int legend=game=="EKJ"?716:717;
   list.Add(new CtrStarterScene(game,legend,names[legend-1]));
   list.Add(new CtrStarterScene(game,625,names[624]));
   list.Add(new CtrStarterScene(game,656,names[655],0));
   list.Add(new CtrStarterScene(game,650,names[649],1));
   list.Add(new CtrStarterScene(game,653,names[652],2));
   list.Add(new CtrStarterScene(game,280,names[279]));
   list.Add(new CtrStarterScene(game,718,names[717]));
   list.Add(new CtrStarterScene(game,150,names[149]));
   for(int n=144;n<=146;n++)list.Add(new CtrStarterScene(game,n,names[n-1]));
  }
  return list.ToArray();
 }
 CtrStarterScene(string game,int species,string name,int shaunaChoice=-1,int siteIndex=0){
  SiteIndex=siteIndex;
  ShaunaChoice=shaunaChoice;
  Game=game;Species=species;Name=Shauna?name+UI.T("（莎娜交换）"," (Shauna trade)"):name;
  Guide=Path.Combine(Pilot.Resource(@"assets\guides"),game+(Six?"J":"A"),(Shauna?"shauna-":"static-")+species+(siteIndex==0?"":"-"+(siteIndex+1))+".png");
  if(Devon&&game=="ECL"&&species==696){Offsets="82 / 83";return;}
  if(LavaridgeEgg){Offsets=Wynaut&&game=="ECL"?"2 / 3":"3";return;}
  if(Cosplay){Offsets=game=="ECL"?"4 / 5":"5";return;}
  if(Lucario||Lapras){Offsets=game=="EKJ"?"20 / 21":"21";return;}
  if(Zygarde){Offsets="62 / 63";return;}
  if(Mewtwo){Offsets="64 / 65";return;}
  if(NavTutorial){Offsets=game=="ECL"?"68 / 69 / 70 / 71":"68 / 71";return;}
  if(Wurmple){Offsets="103 / 104 / 105";return;}
  if(Bird){Offsets="176 / 177";return;}
  if(Kecleon&&SiteIndex==3&&game=="ECL"){Offsets="62 / 63";return;}
  if(Electrode){Offsets=Game=="ECL"&&SiteIndex==0?"211 / 212":"211 / 213";return;}
  if(Regi){Offsets=string.Join(" / ",Candidates(null).OrderBy(v=>v));return;}
  if(Spiritomb){Offsets="61 / 62 / 63";return;}
  if(CaveOfOrigin){Offsets=game=="ECR"?"3919 / 3920":"3933 / 3935";return;}
  if(Kecleon||Castform||Mascot||Fossil||IslandGift||EonTicket||Voltorb){Offsets=Typical.ToString();return;}
  if(LabGift){Offsets=Game=="EKJ"&&species==1?"4 / 5":Typical.ToString();return;}
  if(Corsola&&game=="ECL"){Offsets="2 / 3";return;}
  if(Trade){Offsets=game=="EKJ"&&!Shauna?"2 / 3":Typical.ToString();return;}
  if(Bridge){Offsets="63";return;}
  if(Wild){Offsets="76 / 77";return;}
  if(game=="EKJ"){
   Offsets=species==650?"272 / 274 / 280":species==653?"272 / 274":"320 / 322";
   return;
  }
  if(IsHoenn(game)){
   Offsets=species==258?"140 / 141":Typical.ToString();
   return;
  }
  // Observations, not fixed delays. See tests/ctr_starter.cs.
  switch(species){
   case 650:Offsets="272";break;
   case 653:Offsets="272 / 273 / 274";break;
   case 656:Offsets="319 / 320 / 322";break;
   default:Offsets=UI.T("动态","Dynamic");break;
  }
 }
 internal CtrTimeFinder Rng(byte[] b){return Six?CtrTimeFinder.FromLive6(b):CtrTimeFinder.FromLive7(b);}
 internal int[] Candidates(byte[] b){
  if(Regi)return new[]{253,251};
  if(Spiritomb)return new[]{Typical,125-Typical,61};
  if(CaveOfOrigin)return Game=="ECR"?new[]{3920,3919}:new[]{3935,3933};
  if(Devon)return new[]{Typical,165-Typical};
  if(IslandGift)return new[]{Typical,5-Typical};
  if(Kecleon)return new[]{Typical,SiteIndex==0?63:125-Typical};
  if(Electrode)return Game=="ECL"&&SiteIndex==0?new[]{211,212}:new[]{Typical,424-Typical};
  if(Voltorb)return new[]{Typical,207,206,208,209}.Distinct().ToArray();
  if(Castform||LavaridgeEgg)return new[]{3,2};
  if(Cosplay)return new[]{5,4};
  if(NavTutorial)return Game=="ECL"?new[]{69,71,68,70}:new[]{71,68,70,69};
  if(Wurmple)return Game=="ECL"?new[]{104,103,105}:new[]{105,104,103};
  if(Bird)return new[]{177,176};
  if(Mewtwo)return new[]{65,64};
  if(Zygarde)return new[]{Typical,125-Typical};
  if(Lapras||Lucario)return new[]{21,20};
  if(Trade)return Corsola||Skitty||Makuhita||Game=="EKJ"||Species==280?new[]{Typical,5-Typical}:new[]{Typical};
  if(Route2)return new[]{Typical,77};
  return Six?new[]{Typical,Typical+2,Typical-3,Typical+1,Typical-1,Typical-2}:new CtrTimeline(b,Ultra).Offsets();
 }
 internal string Prompt {
  get{return Lapras?UI.T("12 号道路，与路牌旁的男子对话，停在「わかった」。队伍需有空位。","Route 12. Talk to the man by the sign and wait on the first choice. Keep a party slot free."):
   Lucario?UI.T("塔顶对战后先拒绝，再与路卡利欧对话，停在「はい」。队伍需有空位。","Decline after battle, then talk to Lucario again. Wait on Yes with a free party slot."):
   Kecleon&&SiteIndex==3?UI.T("釜炎镇宝可梦中心右侧通道进入温泉。面朝上调查，选择是，停在「おそいかかってきた！」。命中后自行捕捉。","Lavaridge springs, right entrance. Face up, say Yes and wait for the attack message. Catch manually."):
   Kecleon&&SiteIndex>0?UI.T("120 号道路，从下方向上调查，选择是。停在「おそいかかってきた！」，命中后自行捕捉。","Route 120. Face up, investigate and select Yes. Wait for the attack message. Catch manually."):
   Kecleon?UI.T("120 号道路桥上，从下方与大吾对话。停在「おそいかかってきた！」，命中后自行捕捉。","Route 120 bridge. Talk to Steven from below. Wait at the attack message after Kecleon appears. Catch manually."):
   Electrode&&SiteIndex==0?UI.T("基地房间，先拾取目标下方的道具，再站到原处面朝上。命中后自行捕捉。","Hideout room. Pick up the item below the target, stand in its place and face up. Catch manually."):
   Electrode?UI.T("基地房间，站在目标正下方面朝上。命中后自行捕捉。","Hideout room. Stand below the target and face up. Catch manually."):
   Voltorb?UI.T("新紫堇，站在球的右侧面朝左。命中后自行捕捉。","New Mauville. Stand on the right of the ball facing left. Catch manually."):
   Regi?UI.T("穿过石门，站在"+Name+"正下方面朝上，按 A 前等待。命中后自行捕捉。","Enter the inner chamber and face "+Name+" from below. Wait before pressing A. Catch manually after a hit."):
   Spiritomb?UI.T("海紫堇，停在「ユラーッ！」。命中后自行捕捉。","Sea Mauville. Wait for Spiritomb’s cry. Catch manually after a hit."):
   CaveOfOrigin?UI.T("觉醒祠最深处，站在平台前端正中间，面朝上，按 A 触发剧情前等待。命中后自行捕捉。","Cave of Origin, center of the platform edge, facing north. Wait before pressing A. Catch manually after a hit."):
   EonTicket?UI.T("南方孤岛瀑布前，面朝上，停在叫声对话框。命中后自行捕捉。","Southern Island, facing north at the waterfall. Wait at the cry prompt. Catch manually."):
   IslandGift?UI.T("南方孤岛双打后，停在「てもちに　くわわった！」。队伍需有空位。","After the Southern Island double battle, wait at the pictured party message. Leave a party slot free."):
   Fossil?UI.T("复活化石后，停在研究员说出宝可梦名字的对话。队伍需有空位。","After revival, wait when the scientist names the Pokémon. Keep a party slot free."):
   LabGift?UI.T("密阿雷市研究所，确认选择后停在博士念出名字的对话。队伍需有空位。","Lumiose Lab. Wait when the professor names your choice. Keep a party slot free."):
   Species==133?UI.T("旅馆女仆，选择第 2 位的宝可梦，确认后停在图示对话。","Hotel Maid. Offer a Pokémon in Slot 2, then wait here."):
   Hotel?UI.T("旅馆登山男，确认交换第 2 位的暴鲤龙后停在图示对话。","Hotel Hiker. Offer Gyarados in Slot 2 and wait at this dialogue."):
   Shauna?UI.T("家门口与莎娜交换，选择队伍第 2 位，确认后停在「やった！」。","Trade Slot 2 with Shauna outside your house. Wait for the pictured line."):
   Species==280?UI.T("密阿雷市，与卡露妮交换，选择队伍第 2 位，确认后停在图示对话。","Lumiose City. Offer Slot 2 to Diantha and wait at the pictured dialogue."):
   Species==625?UI.T("映雪市，选择队伍第 2 位的胖丁，确认后停在图示对话。","Snowbelle City. Offer Jigglypuff in Slot 2, then wait here."):
   Species==208?UI.T("遥香市宝可梦中心，选择队伍第 2 位的爱心鱼，确认后停在图示对话。","Cyllage Pokémon Center. Offer Luvdisc in Slot 2, then wait here."):
   LavaridgeEgg?UI.T("釜炎镇沙浴旁，从右侧与婆婆对话，选择「はい」，等到「タマゴを　もらった！」。队伍留一个空位。","In Lavaridge Town, talk to the woman by the sand baths from her right. Choose Yes and wait for the pictured message. Leave one party slot free."):
   Castform?UI.T("天气研究所二楼，站在研究员下方面朝上，停在「ポワルンを　もらった！」。队伍留一个空位。","Weather Institute 2F. Face the scientist from below. Wait at the Castform received message with a free party slot."):
   Cosplay?UI.T("秋叶镇会场右侧楼梯前，等到「ゆうしょう　まちがいなし！」。队伍留一个空位。","Fallarbor Contest Hall, near the right stairs. Wait for the pictured line. Leave one party slot free."):
   Corsola?UI.T("暮水镇东南民宅，选择队伍第 2 位的美丽花。确认交换后停在「じゃあ　こうかん　しよっか！」。","Southeast house in Pacifidlog. Offer Bellossom in Slot 2. Confirm and wait at the next message."):
   Skitty?UI.T("茵郁市宝可梦中心右侧树屋，选择队伍第 2 位的晃晃斑。确认交换后，按 A 跳过「ありがとう！！」，停在下一段。","Fortree City, treehouse right of the Pokémon Center. Offer Spinda in Slot 2. After confirming, press A once at the thank-you message."):
   Makuhita?UI.T("卡那兹市道馆东侧民宅，选择队伍第 2 位的懒人獭，确认后停在图示对话。","House east of Rustboro Gym. Confirm Slakoth in Slot 2 and wait at this dialogue."):
   Trade?UI.T("白檀市，选择队伍第 2 位的掘掘兔，确认后停在图示对话。","Santalune City. Confirm Bunnelby in Slot 2 and wait at this dialogue."):
   NavTutorial?UI.T("101 号道路，小遥喊「こっちこっち！」时等待。命中后潜行靠近并自行捕捉。","Route 101. Wait at May’s first call. Sneak up after the hit. Catch manually."):
   Wurmple?UI.T("101 号道路初次遇敌前，站在左侧草丛右边面朝左。","Before the first Route 101 encounter, face left at the right edge of the western grass."):
   Bird?UI.T("游走结束后，在洞内触发格下方一格面朝上。命中后自行捕捉。","After roaming, face up one tile below the trigger in the den. Catch manually."):
   Mewtwo?UI.T("与超梦对话后，等到画面上方出现叫声。命中后自行捕捉。","Wait for Mewtwo’s cry at the top of the screen. Catch manually."):
   Zygarde?UI.T("终结洞窟，停在基格尔德的叫声对话框。命中后自行捕捉。","Terminus Cave. Wait at Zygarde’s cry. Catch manually."):
   Mascot?UI.T("闪焰队基地，再次挑战时站在正前方面朝上。命中后自行捕捉。","Team Flare HQ rematch. Stand directly in front and face up. Catch manually."):
   Bridge?UI.T("7 号道路，吹笛后停在卡比兽睁开眼睛的提示。命中后自行捕捉。","Route 7. Wait when Snorlax opens its eyes. Catch manually."):
   Wild?UI.T("2 号道路第一片草丛，正中走入一格后面朝上。命中后自行捕捉。","Route 2, first patch. Step one tile into the middle, face up. Catch manually."):
   Six?UI.T("选好精灵球，停在最后一次确认的「はい」。","Select a ball and wait at the final Yes prompt."):
   Ultra?UI.T("抱起宝可梦后，停在「决定选"+Name+"！」，先别按 A。","Wait for the message shown after lifting "+Name+". Do not press A yet."):
   UI.T("等库库伊说「你们就是永远的朋友了！」，先别按 A。","Wait for Kukui’s final line shown here. Do not press A yet.");}
 }
 // Scale-1 RPC images, independent of the desktop window and DPI.
 // Use the selected model when multiple choices share a dialogue.
 internal bool Matches(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  using(var reference=GuideImages.Load(Guide)){
   if(reference==null||reference.Size!=frame.Size)return false;
   if(LavaridgeEgg)return Error(reference,frame,20,201,190,224)<3&&Error(reference,frame,100,72,280,167)<38;
   if(Castform)return Error(reference,frame,22,202,194,225)<2&&Error(reference,frame,90,30,208,160)<32;
   if(Cosplay)return Error(reference,frame,26,183,366,224)<3&&Error(reference,frame,53,46,306,167)<40;
   if(Lapras)return Error(reference,frame,53,24,327,60)<4&&Error(reference,frame,246,99,370,141)<4&&GiftYes(frame,215,true);
   if(Lucario)return Error(reference,frame,40,203,272,221)<4&&Error(reference,frame,319,99,374,141)<6&&GiftYes(frame,293,false);
   if(Bridge)return Error(reference,frame,39,185,208,221)<4&&Error(reference,frame,102,60,252,158)<40;
   if(NavTutorial)return Error(reference,frame,40,8,225,52)<5&&Error(reference,frame,60,70,140,168)<40;
   if(Wurmple)return Error(reference,frame,45,245,350,460)<7&&Error(reference,frame,172,94,228,166)<85;
   if(Bird)return Error(reference,frame,42,30,358,232)<15&&Error(reference,frame,54,250,340,300)<10;
   if(Mewtwo)return Error(reference,frame,151,34,231,54)<3&&Error(reference,frame,146,22,252,64)<7;
   if(Zygarde)return Error(reference,frame,122,190,250,210)<3&&Error(reference,frame,125,175,275,225)<6;
   if(Mascot)return LegendVisible(frame)&&Error(reference,frame,140,40,260,154)<48&&Error(reference,frame,171,162,229,218)<20&&Error(reference,frame,43,254,356,291)<12;
   if(Kecleon)return Error(reference,frame,20,183,273,224)<3&&(SiteIndex==0?Error(reference,frame,139,98,197,149)<32:Error(reference,frame,30,15,370,165)<20);
   if(Electrode)return Error(reference,frame,Game=="ECL"?204:116,83,Game=="ECL"?284:196,152)<10&&Error(reference,frame,20,20,380,190)<15;
   if(Voltorb)return Error(reference,frame,166,129,181,146)<10&&Error(reference,frame,30,20,370,200)<14;
   if(Regi)return Error(reference,frame,170,54,230,105)<28&&Error(reference,frame,100,20,300,196)<24;
   if(Spiritomb)return Error(reference,frame,18,21,111,45)<3&&Error(reference,frame,125,72,215,175)<24;
   if(CaveOfOrigin)return Error(reference,frame,184,168,216,207)<39&&Error(reference,frame,80,65,320,220)<42&&Error(reference,frame,45,248,347,303)<30;
   if(EonTicket)return Error(reference,frame,140,33,244,55)<3&&Error(reference,frame,86,80,310,177)<36;
   if(Wild)return CtrRoute2.Field(frame);
   if(IslandGift)return Error(reference,frame,22,183,105,202)<2&&Error(reference,frame,120,183,300,203)<3&&Error(reference,frame,8,8,100,155)<38;
   if(Devon)return Error(reference,frame,78,183,192,201)<2&&Error(reference,frame,20,203,258,220)<3;
   if(Fossil)return Error(reference,frame,96,24,208,41)<2&&Error(reference,frame,38,44,275,61)<3;
   if(LabGift)return Error(reference,frame,38,24,164,41)<3&&Error(reference,frame,38,44,270,61)<4;
   if(Hotel)return Error(reference,frame,39,24,276,61)<4;
   if(Shauna)return Error(reference,frame,39,185,110,204)<4&&Error(reference,frame,120,185,352,220)<4;
   if(Species==280)return Error(reference,frame,39,185,317,221)<3;
   if(Species==625)return Error(reference,frame,39,185,254,221)<3;
   if(Species==208)return Error(reference,frame,39,185,236,221)<4;
   if(Trade)return Error(reference,frame,51,187,316,224)<3&&Error(reference,frame,135,53,259,173)<15;
   if(Six)return YesSelected(frame)&&Error(reference,frame,35,182,284,233)<9 &&
    Error(reference,frame,268,302,349,361)<13 &&
    Error(reference,frame,64,24,267,175)<31;
   if(Ultra)return UltraCaption(reference,frame);
   return Error(reference,frame,35,163,310,228)<10 &&
    Error(reference,frame,14,20,125,141)<31;
  }
 }
 // USUM names the choice in the final message. The Pokémon turns in
 // the player's hands, so match the bright text, not its current pose.
 static bool UltraCaption(Bitmap reference,Bitmap frame){
  int shared=0,changed=0;
  for(int y=188;y<208;y++)for(int x=47;x<169;x++){
   bool a=reference.GetPixel(x,y).GetBrightness()>=0.55f;
   bool b=frame.GetPixel(x,y).GetBrightness()>=0.55f;
   if(a&&b)shared++;
   else if(a!=b)changed++;
  }
  return shared>100&&changed*5<shared&&Error(reference,frame,48,208,337,228)<18;
 }
 // The two confirmation states share the same text. The cursor's red
 // corners cover too few pixels to change the mean error significantly.
 static bool YesSelected(Bitmap frame){
  int count=0;
  for(int y=302;y<330;y++)for(int x=270;x<360;x++){
   if(x>286&&x<344)continue;
   var c=frame.GetPixel(x,y);
   if(c.R>155&&c.G<95&&c.B<95)count++;
  }
  return count>=30;
 }
 // In Alola the two white choice bars appear after the nickname animation.
 // The blue background moves, so restrict sampling to the button interiors.
 internal static bool Nickname(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  foreach(int y in new[]{328,389}){
   int light=0;
   for(int x=80;x<=320;x+=4){
    var c=frame.GetPixel(x,y);
    if(c.R>=210&&c.G>=225&&c.B>=235)light++;
   }
   if(light<52)return false;
  }
  foreach(int y in new[]{286,359,430}){
   var c=frame.GetPixel(115,y);
   if(c.R>90||c.G>130||c.B>150)return false;
  }
  return true;
 }
 internal static bool BattleMenu(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  int red=0;
  for(int y=304;y<=380;y+=4)for(int x=140;x<=260;x+=4){
   var c=frame.GetPixel(x,y);
   if(c.R>180&&c.G<124&&c.B<108)red++;
  }
  var left=frame.GetPixel(75,286);var right=frame.GetPixel(325,286);
  return red>295&&left.G>200&&left.B>200&&right.G>200&&right.B>200;
 }
 // The cursor oscillates horizontally. Compare the two rows using the outline or the bright core.
 static bool GiftYes(Bitmap frame,int left,bool outline){
  int balance=0;
  for(int y=103;y<117;y++)for(int x=left;x<left+24;x++){
   float top=frame.GetPixel(x,y).GetBrightness(),bottom=frame.GetPixel(x,y+20).GetBrightness();
   if(outline?top<0.16f:top>0.77f)balance++;
   if(outline?bottom<0.16f:bottom>0.77f)balance--;
  }
  return balance>15;
 }
 bool LegendVisible(Bitmap frame){
  int red=0;
  for(int y=30;y<110;y++)for(int x=170;x<230;x++){
   var c=frame.GetPixel(x,y);
   if(c.R>110&&c.R>2*c.G&&c.R>2*c.B)red++;
  }
  return Species==717?red>400:red<100;
 }
 static double Error(Bitmap a,Bitmap b,int x1,int y1,int x2,int y2){
  long error=0;int count=0;
  for(int y=y1;y<y2;y+=2)for(int x=x1;x<x2;x+=2){
   var c=a.GetPixel(x,y);var d=b.GetPixel(x,y);
   error+=Math.Abs(c.R-d.R)+Math.Abs(c.G-d.G)+Math.Abs(c.B-d.B);count+=3;
  }
  return (double)error/count;
 }
}
// XY Route 2. Only the first scripted battle, at the center tile tested
// after crossing the bridge. A trainer battle uses the same opponent buffer.
internal static class CtrRoute2 {
 internal static bool Field(Bitmap frame){
  // Both sides of the player are grass. Check the unshaded lower screen
  // separately to reject the X menu. Map, coordinates and event are read
  // from the paused game; a matching image alone is never sufficient.
  int green=0;
  for(int x=133;x<=267;x+=4)for(int y=94;y<=148;y+=4){
   if(x>181&&x<219)continue;
   var c=frame.GetPixel(x,y);
   if(c.G>c.R+18&&c.G>c.B+18)green++;
  }
  var bottom=frame.GetPixel(201,246);
  return green>=265&&bottom.GetBrightness()>0.30f;
 }
 internal static bool Position(byte[] position,ushort step){
  return step==0&&BitConverter.ToInt32(position,0)==259&&
   BitConverter.ToSingle(position,32)==8289&&BitConverter.ToSingle(position,36)==72&&
   BitConverter.ToSingle(position,40)==8649;
 }
 internal static bool Ready(CtrAutomationRpc rpc){
  // PKHeX EventWork6.GetWork(117): 0 before the battle, 1 after it,
  // 2 after the catching tutorial. The event remains 0 during battle.
  return Position(rpc.Read(0x81828ec,44),BitConverter.ToUInt16(rpc.Read(0x8c7a4c2,2),0))&&
    PartyReader.CtrGift(rpc.Party())!=null;
 }
 internal static byte[] Opponent(CtrAutomationRpc rpc,int species=16){
  bool hoenn=(species>=377&&species<=379)||species==442||species==101||species==352||species==100||species==265||species==380||species==381;
  byte[] active=rpc.Read(hoenn?0x8432d80:0x84208c8,16);
  if(BitConverter.ToUInt16(active,0)!=species)return null;
  byte[] raw=rpc.Read(hoenn?0x81feec8:0x81ff744,232);
  if(BitConverter.ToUInt32(raw,0)!=BitConverter.ToUInt32(active,12))return null;
  return raw;
 }
}
internal sealed class CtrStarterResult {
 internal int Species,Frame,MetLevel;
 internal uint PID,EC,Owner;
 internal string IV;
 internal bool Matches(CtrStarterResult actual){
  return actual!=null&&actual.Species==Species&&actual.Owner==Owner&&actual.PID==PID&&actual.EC==EC&&actual.IV==IV;
 }
 internal string Summary {get{return "EC "+EC.ToString("X8")+"   PID "+PID.ToString("X8")+"   "+IV;}}
 internal int Shiny {
  get{uint x=PID^Owner;return (int)((x^(x>>16))&65535);}
 }
}

// Reserve only a previously absent file. Never delete a changed state, even
// when the player used the same slot manually while the tool was open.
internal sealed class CtrCheckpoint:IDisposable {
 readonly int slot;
 readonly string file;
 byte[] digest;
 internal bool Keep;
 internal CtrCheckpoint(string user,string game){
  string title="00040000"+CtrStorage.Titles[Array.IndexOf(CtrStorage.Games,game)].ToUpperInvariant();
  foreach(int i in new[]{0,10,9,8,7,6,5,4,3,2,1}){
   string path=Path.Combine(user,"states",title+"."+i.ToString("D2")+".cst");
   if(File.Exists(path)||Directory.Exists(path))continue;
   slot=i;file=path;return;
  }
  throw new IOException(UI.T("没有空闲的即时存档 Slot。","No free save state Slot."));
 }
 byte[] Hash(){
  using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
  using(var sha=SHA256.Create()){
   if(f.Length<256||f.ReadByte()!='C'||f.ReadByte()!='S'||f.ReadByte()!='T'||f.ReadByte()!=27)
    throw new InvalidDataException(file);
   var id=new byte[8];
   if(f.Read(id,0,8)!=8||BitConverter.ToUInt64(id,0).ToString("X16")!=Path.GetFileName(file).Substring(0,16))
    throw new InvalidDataException(file);
   f.Position=0;
   return sha.ComputeHash(f);
  }
 }
 internal void Save(CtrAutomationRpc rpc){
  if(File.Exists(file)||digest!=null)throw new IOException(file);
  rpc.Save(slot);
  var clock=Stopwatch.StartNew();
  for(;;){
   try{digest=Hash();return;}
   catch(IOException){if(clock.ElapsedMilliseconds>6000)throw;}
   Thread.Sleep(80);
  }
 }
 internal void Validate(){if(digest==null||!digest.SequenceEqual(Hash()))throw new InvalidDataException(file);}
 internal void Restore(CtrAutomationRpc rpc){
  Validate();
  rpc.Load(slot);
 }
 public void Dispose(){
  try{if(!Keep&&digest!=null&&File.Exists(file)&&digest.SequenceEqual(Hash()))File.Delete(file);}
  catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
 }
}

internal sealed class CtrStarterPlan:IDisposable {
 internal CtrCheckpoint Checkpoint {get;private set;}
 public void Dispose(){if(Checkpoint!=null){Checkpoint.Dispose();Checkpoint=null;}}
 internal readonly CtrStarterScene Scene;
 internal readonly byte[] Origin;
 internal readonly uint Owner;
 internal readonly int[] Offsets;
 internal uint? Seed {get;private set;}
 internal int SeedFrame {get;private set;}
 internal CtrStarterPlan(CtrStarterScene scene,byte[] origin,uint owner){
  Scene=scene;Origin=origin;Owner=owner;Offsets=scene.Candidates(origin);
 }
 internal void CheckSeed(uint candidate){
  Seed=null;SeedFrame=-1;
  var live=Scene.Rng(Origin);ulong first=live.Next(),second=live.Next();
  var rng=new CtrTimeFinder(candidate,Scene.Six);
  ulong previous=rng.Next();
  // A raw field (often zero on unpatched XY) is not proof of a Seed.
  // Compare consecutive outputs and the cursor independently.
  int index=BitConverter.ToInt32(Origin,Scene.Six?4:2496);
  int stride=Scene.Six?1:2;
  for(int i=0;i<=1000000;i++){
   ulong current=rng.Next();
   if(previous==first&&current==second&&i*stride%624==index%624){
    Seed=candidate;SeedFrame=i;return;
   }
   previous=current;
  }
 }
 internal static CtrStarterPlan Capture(CtrStarterScene scene,CtrAutomationRpc rpc,string user=null){
  CtrCheckpoint checkpoint=null;
  bool paused=rpc.IsPaused();
  try{
   using(var stream=new MemoryStream(rpc.Screenshot()))
   using(var bitmap=new Bitmap(stream)){
    if(!scene.Matches(bitmap))throw new InvalidOperationException(UI.T(
     "等待画面不符。请核对宝可梦、游戏语言和默认上下屏布局。","Check the Pokémon, game language and default screen layout against the guide."));
   }
   rpc.Pause();
   if(scene.Wild){
    if(!scene.WildReady(rpc))throw new InvalidOperationException(!scene.Route2?scene.Prompt:UI.T(
     "请核对 2 号道路的位置和首次遭遇进度。","Check the Route 2 position and first encounter event."));
   }else if(scene.Trade){
    if(!scene.TradeReady(rpc))throw new InvalidOperationException(scene.Prompt);
   }else if(!scene.PartyGift&&!Empty(rpc))throw new InvalidOperationException(UI.T("队伍不为空。","Party is not empty."));
   // Azahar processes SaveState on a step. In the field that step can consume MT.
   // Define the search origin after saving, and retain this slot across trials.
   if(scene.Bird||scene.Wurmple||scene.NavTutorial||scene.Kecleon||scene.Electrode||scene.Voltorb||scene.Regi||scene.Spiritomb||scene.CaveOfOrigin||scene.EonTicket||scene.Devon||scene.Castform||scene.IslandGift){
    checkpoint=new CtrCheckpoint(user,scene.Game);
    checkpoint.Save(rpc);
    if(scene.PartyGift?!scene.GiftReady(rpc):!scene.WildReady(rpc))throw Stale();
   }
   uint owner=BitConverter.ToUInt32(rpc.Read(scene.OwnerAddress,4),0);
   var plan=new CtrStarterPlan(scene,rpc.Snapshot(),owner);
   if(scene.Trade)plan.Offered=PartyReader.CtrGift(scene.ResultData(rpc));
   if(scene.PartyGift){
    if(!scene.GiftReady(rpc))throw new InvalidOperationException(scene.Prompt);
    plan.partySlot=FreeSlot(rpc);
   }
   plan.CheckSeed(BitConverter.ToUInt32(scene.Six?plan.Origin:rpc.Read(scene.Ultra?0x32663bf0:0x325a3878,4),0));
   plan.Checkpoint=checkpoint;
   return plan;
  }catch{
   if(checkpoint!=null)checkpoint.Dispose();
   if(!paused)try{if(rpc.IsPaused())rpc.Resume();}catch(Exception){}
   throw;
  }
 }
 static bool Empty(CtrAutomationRpc rpc){return rpc.Party().Take(8).All(v=>v==0);}
 internal CtrStarterResult Offered {get;private set;}
 int partySlot;
 static int FreeSlot(CtrAutomationRpc rpc){
  for(int i=0;i<6;i++){
   var data=rpc.PartyAt(i);
   if(data.Take(8).All(v=>v==0)&&i>0)return i;
   if(PartyReader.CtrGift(data)==null)break;
  }
  throw new InvalidOperationException(UI.T("请检查队伍和空位。","Check the party and leave a slot free."));
 }
 internal byte[] ResultData(CtrAutomationRpc rpc){
  return Scene.PartyGift?rpc.PartyAt(partySlot):Scene.ResultData(rpc);
 }
 internal uint ResultOwner {get{return Scene.Trade?Scene.TradeOwner:Owner;}}
 internal bool Ready(CtrAutomationRpc rpc){return Scene.PartyGift?Scene.GiftReady(rpc)&&partySlot==FreeSlot(rpc):Scene.Trade?Scene.TradeReady(rpc)&&Offered.Matches(PartyReader.CtrGift(Scene.ResultData(rpc))):Scene.Wild?Scene.WildReady(rpc):Empty(rpc);}
 internal IEnumerable<CtrStarterResult> Search(int first,int last,int perfect,int[] min,int[] max,bool shiny,CancellationToken token){
  return SearchFrom(Origin,first,last,perfect,min,max,shiny,token);
 }
 internal IEnumerable<CtrStarterResult> SearchFrom(byte[] source,int first,int last,int perfect,int[] min,int[] max,bool shiny,CancellationToken token){
  foreach(var row in Scene.Rng(source).Search(DateTime.MinValue,0,first,last,Scene.Legendary||Scene.Cosplay||Scene.IslandGift?3:0,perfect,token,min,max,Scene.FixedIV)){
   var result=new CtrStarterResult{Species=Scene.Species,Owner=ResultOwner,Frame=(int)row[2],
    EC=Convert.ToUInt32((string)row[3],16),PID=Convert.ToUInt32((string)row[4],16),IV=(string)row[5]};
   // Stationary6: the 60 pre-EC calls are already included in our measured
   // offset. This Pidgey flips PID bit 28 on a shiny roll. No extra draw.
   if(Scene.Locked&&result.Shiny<16)result.PID^=0x10000000u;
   if(!shiny||result.Shiny<16)yield return result;
  }
 }
 // The ORAS story battles have an upstream Delay of 3300. Keep room for
 // variation without increasing the work for an early match.
 internal int LocateLimit {get{return Math.Max(Scene.Six?4096:1200,Offsets.Max()+256);}}
 internal int Locate(byte[] input,CtrStarterResult gift,CancellationToken token){
  foreach(var row in SearchFrom(input,0,LocateLimit,0,null,null,false,token))
   if(row.Matches(gift))return row.Frame;
  throw new InvalidDataException(UI.T("实收结果未匹配 RNG 状态。","No matching RNG state for this Pokémon."));
 }
 static Exception Stale(){return new InvalidOperationException(UI.T("游戏状态已变化，请重新读取。","Game state changed. Read again."));}
 internal void Verify(CtrAutomationRpc rpc){
  if(!rpc.IsPaused()||!Ready(rpc)||!Origin.SequenceEqual(rpc.Snapshot())||
    BitConverter.ToUInt32(rpc.Read(Scene.OwnerAddress,4),0)!=Owner)throw Stale();
 }
 // Compare two consecutive outputs rather than inferring distance from
 // elapsed wall time or a wrapping cursor.
 internal int Distance(byte[] before,byte[] after,int limit){
  if(before.SequenceEqual(after))return 0;
  var rng=Scene.Rng(before);var observed=Scene.Rng(after);
  ulong x=observed.Next(),y=observed.Next(),p=rng.Next();
  for(int i=0;i<=limit;i++){
   ulong q=rng.Next();
   if(x==p&&y==q)return i;
   p=q;
  }
  throw Stale();
 }
}

// One run owns an initially vacant state slot. All input is released before
// any reload. The checkpoint is scoped to the run, never the native main.
internal sealed class CtrStarterDriver {
 readonly CtrStarterPlan plan;
 readonly CtrAutomationRpc rpc;
 readonly CancellationToken stop;
 readonly Action<string> progress;
 readonly string user;
 int stepWindow;
 internal CtrStarterResult Received;
 internal int Actual=-1,Attempts;
 internal CtrStarterDriver(CtrStarterPlan plan,CtrAutomationRpc rpc,string user,CancellationToken stop,Action<string> progress){
  this.plan=plan;this.rpc=rpc;this.user=user;this.stop=stop;this.progress=progress;
  stepWindow=plan.Scene.Six?26:plan.Scene.Ultra?46:95;
 }
 void Wait(int ms){
  if(stop.WaitHandle.WaitOne(ms))stop.ThrowIfCancellationRequested();
 }
 void Tap(string button,int steps){
  stop.ThrowIfCancellationRequested();
  try{
   rpc.Press(button);
   if(steps==0)Wait(100);
   for(int i=0;i<steps;i++){stop.ThrowIfCancellationRequested();rpc.Step();}
  }finally{rpc.Release();}
 }
 CtrStarterResult Receive(){
  var clock=Stopwatch.StartNew();
  bool nickname=false;long checkAt=850;
  while(clock.ElapsedMilliseconds<(plan.Scene.CaveOfOrigin?90000:20000)){
   stop.ThrowIfCancellationRequested();
   var gift=PartyReader.CtrGift(plan.ResultData(rpc),plan.Scene.LavaridgeEgg);
   if(gift!=null&&(!plan.Scene.Trade||!plan.Offered.Matches(gift))){
    rpc.Pause();
    var confirmed=PartyReader.CtrGift(plan.ResultData(rpc),plan.Scene.LavaridgeEgg);
    if(!gift.Matches(confirmed)||(plan.Scene.CaveOfOrigin&&confirmed.MetLevel!=45)||(plan.Scene.NavTutorial&&confirmed.MetLevel!=5)||(plan.Scene.Kecleon&&confirmed.MetLevel!=(plan.Scene.SiteIndex==3?40:30))||((plan.Scene.Corsola||plan.Scene.Spiritomb)&&confirmed.MetLevel!=50)||((plan.Scene.Electrode||plan.Scene.Regi)&&confirmed.MetLevel!=40)||(plan.Scene.Voltorb&&confirmed.MetLevel!=25)||(plan.Scene.Castform&&confirmed.MetLevel!=30)||gift.Species!=plan.Scene.Species||gift.Owner!=plan.ResultOwner)
     throw new InvalidDataException(UI.T("实收结果与当前游戏不符。","Unexpected Pokémon or trainer."));
    return confirmed;
   }
   // Wait for the nickname prompt before sending B.
   if(!plan.Scene.Six&&!nickname&&clock.ElapsedMilliseconds>=checkAt){
    if(rpc.IsPaused())throw new InvalidOperationException("Azahar");
    using(var stream=new MemoryStream(rpc.Screenshot()))
    using(var frame=new Bitmap(stream)){
     if(CtrStarterScene.Nickname(frame)){
      Wait(120);Tap("B",0);nickname=true;
     }
    }
    checkAt=clock.ElapsedMilliseconds+240;
   }
   Wait(35);
  }
  throw new TimeoutException(plan.Scene.Wild?UI.T("未读到野生宝可梦。","No wild Pokémon detected."):
   UI.T("未读到领取结果。","No gift was received."));
 }
 // Keep the original checkpoint through all trials. Recompute progress from
 // the actual stream on every pause, including across a block boundary.
 int Advance(byte[] source,int target,int preferred,int trial,bool now){
  int advanced=plan.Distance(plan.Origin,source,32);
  int idle=0;
  var clock=Stopwatch.StartNew();
  double rate=plan.Scene.Six?0.25:1.5;
  bool ultra=plan.Scene.Ultra;
  var phase=plan.Scene.Six?null:new CtrTimeline(source,ultra);
  while(true){
   stop.ThrowIfCancellationRequested();
   int left=target-advanced;
   int[] offsets=phase==null?plan.Scene.Candidates(source):phase.Offsets();
   int aim=ultra&&trial==0?offsets[0]:preferred;
   if(now||left<=aim||
     (trial==0&&phase!=null&&left<=(ultra?CtrTimeline.UltraMax:138)&&phase.ModeledOffsets().Contains(left))||
     (trial==0&&advanced==0&&offsets.Contains(left)))return advanced;
   if(idle>(ultra?82:25)||clock.Elapsed.TotalMinutes>60)
    throw new TimeoutException(UI.T("RNG 帧数异常。","RNG did not advance as expected."));
   int lead=left-aim;
   bool run=lead>stepWindow;
   var elapsed=Stopwatch.StartNew();
   if(run){
    int ms=Math.Max(4,Math.Min(1800,(int)(lead*0.68/rate)-12));
    rpc.Resume();Wait(ms);rpc.Pause();
   }else rpc.Step();
   byte[] next=rpc.Snapshot();
   int delta=plan.Distance(source,next,run?50000:32);
   if(phase!=null){
    if(run)phase=new CtrTimeline(next,ultra);
    else phase.Observe(next);
   }
   if(run&&delta>0){
    double time=Math.Max(1,elapsed.Elapsed.TotalMilliseconds-160);
    rate=Math.Max(0.01,delta/time);
    // A resume can run a burst of frames before Qt acknowledges pause.
    // On retry, single-step through the region that the burst skipped.
    if(delta>lead)stepWindow=Math.Max(stepWindow,Math.Min(delta+8,1024));
   }
   advanced+=delta;
   idle=delta==0?idle+1:0;
   source=next;
   if(run||advanced%10==0)progress(UI.T("当前帧数  ","Advances  ")+advanced+" / "+target);
   if(advanced>target)break;
  }
  return advanced;
 }
 void Restore(CtrCheckpoint state,byte[] saved){
  // On ORAS the party changes while DllField is unloading. Loading a
  // savestate there can leave Azahar with an outstanding core operation.
  // Only a miss continues to the first battle menu, with no button held.
  state.Keep=true;
  rpc.Release();
  if(!rpc.IsPaused())rpc.Pause();
  if(plan.Scene.StartsBattle&&(plan.Scene.Wild&&!plan.Scene.Route2?plan.Scene.ResultData(rpc)!=null:!plan.Ready(rpc))){
   rpc.Resume();
   try{
    var watch=Stopwatch.StartNew();
    for(;;){
     Thread.Sleep(350);
     using(var stream=new MemoryStream(rpc.Screenshot()))
     using(var frame=new Bitmap(stream))if(CtrStarterScene.BattleMenu(frame))break;
     if(watch.ElapsedMilliseconds>20000)
      throw new TimeoutException(UI.T("未检测到战斗菜单，已保留即时存档。","Battle menu not found. Save state retained."));
    }
   }finally{rpc.Pause();}
  }
  state.Restore(rpc);
  if(!saved.SequenceEqual(rpc.Snapshot())||!plan.Ready(rpc))
   throw new InvalidDataException(UI.T("回退后状态不符，已保留即时存档。","State mismatch after restore. Save state retained."));
  state.Keep=false;
 }
 internal bool Run(CtrStarterResult target,int limit,int measured=-1){
  plan.Verify(rpc);
  if(plan.Checkpoint!=null)plan.Checkpoint.Validate();
  if(target!=null&&(target.Owner!=plan.ResultOwner||target.Species!=plan.Scene.Species||
     !target.Matches(plan.Search(target.Frame,target.Frame,0,null,null,false,stop).Single())))
   throw new ArgumentException("Target");
  stop.ThrowIfCancellationRequested();
  using(var local=plan.Checkpoint==null?new CtrCheckpoint(user,plan.Scene.Game):null){
   var state=plan.Checkpoint??local;
   if(local!=null)state.Save(rpc);
   byte[] saved=rpc.Snapshot();
   plan.Distance(plan.Origin,saved,32);
   int preferred=plan.Scene.Six?plan.Scene.Typical:plan.Scene.Candidates(saved)[0];
   bool hit=false;
   try{
    for(int attempt=0;attempt<limit;attempt++){
     stop.ThrowIfCancellationRequested();
     Attempts=attempt+1;
     progress(UI.T("尝试  ","Attempt  ")+Attempts+" / "+limit);
     if(attempt>0)Restore(state,saved);
     int expected=target==null?0:target.Frame;
     int previousWindow=stepWindow;
     int advanced=Advance(saved,expected,preferred,attempt,target==null||expected==measured&&attempt==0);
     byte[] input=rpc.Snapshot();
     if(target!=null&&(advanced>expected||advanced==expected&&!plan.Scene.Ultra)){
      // Overshooting while running says nothing about the input offset.
      if(stepWindow==previousWindow)preferred+=plan.Scene.Six||plan.Scene.Ultra?2:6;
      continue;
     }
     if(!rpc.IsPaused()||!plan.Ready(rpc))throw new InvalidDataException("Azahar");
     // Azahar can start on either half of a 30 Hz game update. A two-step
     // press missed the input on the archived Fennekin confirmation.
     // XY debounces walking after a state load. The movement spans
     // fourteen emulator steps. Release before the next tile.
     // At Devon the first three steps after a restore can miss a field input.
     // Keep the same leading edge and cover one more 30 Hz update on retries.
     if(plan.Scene.Wurmple)Tap("LEFT",36);else if(plan.Scene.Route2||plan.Scene.Bird)Tap("UP",9);else Tap("A",plan.Scene.TapSteps(attempt));
     rpc.Resume();
     try{Received=Receive();}
     catch(TimeoutException){
      if(!plan.Scene.PartyGift||attempt+1>=limit)throw;
      rpc.Pause();
      using(var stream=new MemoryStream(rpc.Screenshot()))
      using(var frame=new Bitmap(stream)){
       if(!plan.Scene.Matches(frame)||!plan.Ready(rpc))throw;
      }
      progress(UI.T("仍在领取前的对话，回退后重试。","Still at the gift prompt. Restoring to retry."));
      continue;
     }
     int offset=plan.Locate(input,Received,stop);
     Actual=advanced+offset;
     Received.Frame=Actual;
     progress((plan.Scene.Wild?UI.T("遇敌  ","Encounter  "):UI.T("实收  ","Received  "))+Actual+"   "+Received.Summary);
     if(target==null)return false;
     if(Actual==target.Frame&&target.Matches(Received)){hit=true;return true;}
     // An early generation wants a later trigger. For the same wait point,
     // retry identical input too: Y can vary by several MT calls.
     if(!plan.Scene.Ultra&&expected-advanced>=offset-4&&expected-advanced<=offset+4&&attempt%2==0)
      preferred=expected-advanced;
     else preferred=offset;
    }
    return false;
   }finally{
    // A failed load is not safe to issue a second time.
    if(!hit&&!state.Keep)Restore(state,saved);
   }
  }
 }
}
