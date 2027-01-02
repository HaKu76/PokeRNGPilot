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
 static readonly int[] SunFossilOffsets={23,44,46,46,46,44,44,24,32,46,35};
 static readonly int[] MoonFossilOffsets={46,35,44,29,2,31,30,35,29,24,44};
 static readonly int[] UltraSunFossilOffsets={30,32,30,32,32,32,32,16,32,6,18};
 static readonly int[] UltraMoonFossilOffsets={27,16,24,19,20,25,16,30,32,1,18};
 internal bool AeroGift {get{return !Six&&Species==142&&SiteIndex==1;}}
 internal bool SurfPikachu {get{return Ultra&&Species==25&&SiteIndex==1;}}
 internal bool PartnerCap {get{return Ultra&&Species==25&&SiteIndex==0;}}
 internal bool DexioGift {get{return Ultra&&Species==718&&SiteIndex==2;}}
 internal bool Celesteela {get{return Game=="A2B"&&Species==797;}}
 internal bool Kartana {get{return Game=="A2A"&&Species==798;}}
 internal bool Pheromosa {get{return Game=="A2B"&&Species==795;}}
 internal bool Buzzwole {get{return Game=="A2A"&&Species==794;}}
 internal bool Nihilego {get{return Ultra&&Species==793;}}
 internal bool Xurkitree {get{return Ultra&&Species==796;}}
 internal bool FirstUB {get{return (Nihilego||Buzzwole||Celesteela)&&SiteIndex==1;}}
 internal bool RepeatUB {get{return SiteIndex==0&&(Nihilego||Buzzwole||Pheromosa||Celesteela||Kartana||Xurkitree||Guzzlord);}}
 internal bool UltraBeast {get{return FirstUB||RepeatUB;}}
 internal bool Guzzlord {get{return Ultra&&Species==799;}}
 static readonly Dictionary<string,int[]> TapuOffsets=new Dictionary<string,int[]>{
  {"A2A",new[]{66,61,66,73}},
  {"A2B",new[]{66,66,67,62}},
  {"BND",new[]{61,62,66,73}},
  {"BNE",new[]{67,61,66,66}},
 };
 internal bool Tapu {get{return (Ultra||Game=="BND"||Game=="BNE")&&Species>=785&&Species<=788;}}
 internal int TapuMap {get{return (Ultra?new[]{11,62,127,211}:new[]{7,52,107,182})[Species-785];}}
 internal bool Exeggutor {get{return Species==103&&(Game=="BND"||Game=="BNE");}}
 internal bool AlolaBattle {get{return AlolaLegendaryBattle||Pikipek||Exeggutor;}}
 internal bool Altar {get{return (Game=="BND"&&Species==791)||(Game=="BNE"&&Species==792);}}
 internal bool Trail {get{return (Game=="A2A"&&Species==791)||(Game=="A2B"&&Species==792);}}
 // Species, map, Slot, Ultra Sun and Ultra Moon offsets.
 static readonly int[,] SpaceWildRows={
  {561,256,13,229,229},{695,257,13,197,212},{450,258,13,212,193},{618,259,13,206,171},
  {150,257,1,229,269}
 };
 int SpaceWildIndex {get{
  if(Ultra)for(int i=0;i<SpaceWildRows.GetLength(0);i++)if(SpaceWildRows[i,0]==Species)return i;
  return -1;
 }}
 internal int SpaceWildMap {get{return SpaceWild?SpaceWildRows[SpaceWildIndex,1]:0;}}
 internal bool SpaceWild {get{return SpaceWildIndex>=0;}}
 internal int SpaceSlot {get{return SpaceWild?SpaceWildRows[SpaceWildIndex,2]:0;}}
 internal bool SpaceLegend {get{return SpaceWild&&SpaceSlot<=10;}}
 internal bool AcceptsSpaceWild(int map,int zone,bool shiny,int flags){
  // Event flags 1..15 select the opponent independently of the cry.
  return SpaceWild&&map==SpaceWildMap&&zone==map+77&&(SpaceLegend||!shiny)
   &&(flags&0xfffe)==(0xfffe^(1<<SpaceSlot));
 }
 internal bool AlolaLegendaryBattle {get{return SpaceWild||Trail||Altar||CaveZygarde||UltraBeast||Tapu;}}
 internal bool CaveZygarde {get{return Ultra&&Species==718&&SiteIndex==3;}}
 internal bool CellGift {get{return !Six&&Species==718&&SiteIndex<2;}}
 internal bool Magearna {get{return !Six&&Species==801;}}
 internal bool Porygon {get{return !Six&&Species==137;}}
 internal bool NullGift {get{return Ultra&&Species==772;}}
 internal bool Poipole {get{return Ultra&&Species==803;}}
 internal bool AlolaReceived {get{return Poipole||NullGift||DexioGift||CellGift||Magearna||AlolaFossil||AeroGift||Porygon||PartnerCap||SurfPikachu;}}
 internal bool AlolaFossil {get{return SiteIndex==0&&(Game=="BND"||Game=="BNE"||Ultra)&&Fossils.Contains(Species);}}
 internal bool Fossil {get{return (IsXY(Game)||IsHoenn(Game)||AlolaFossil)&&Fossils.Contains(Species);}}
 internal bool Lucario {get{return Species==448&&IsXY(Game);}}
 internal bool Lapras {get{return Species==131&&IsXY(Game);}}
 internal bool NurseryEgg {get{return Species==133&&(Game=="BND"||Game=="BNE"||Ultra);}}
 internal bool GiftEgg {get{return NurseryEgg||LavaridgeEgg;}}
 internal bool LavaridgeEgg {get{return IsHoenn(Game)&&(Species==360||Species==175);}}
 internal bool Wynaut {get{return IsHoenn(Game)&&Species==360;}}
 internal bool ResortGift {get{return IsHoenn(Game)&&(Species==319||Species==323);}}
 internal bool Beldum {get{return IsHoenn(Game)&&Species==374;}}
 internal bool Castform {get{return IsHoenn(Game)&&Species==351;}}
 internal bool Cosplay {get{return IsHoenn(Game)&&Species==25;}}
 internal readonly int SiteIndex;
 internal bool Kecleon {get{return IsHoenn(Game)&&Species==352;}}
 internal bool Electrode {get{return IsHoenn(Game)&&Species==101;}}
 sealed class RingSite {
  internal readonly int Map,X,Y,Facing,Event,Work,Branch;
  internal readonly float Height;
  internal RingSite(int map,int x,float height,int y,int done,int work=0,int branch=0,int facing=0){
   Map=map;X=x;Height=height;Y=y;Event=done;Work=work;Branch=branch;Facing=facing;
  }
 }
 static RingSite FindRing(string game,int species){
  if(!IsHoenn(game))return null;
  if(game=="ECL"&&species==249)return new RingSite(154,351,-27,243,2910);
  if(game=="ECR"&&species==250)return new RingSite(145,99,355.625f,729,2911,facing:2);
  if(species>=243&&species<=245)return new RingSite(468,369,-34,117,2907+species-243,330,species-242);
  if(species>=638&&species<=640)return new RingSite(469,135,83,135,2921+species-638,331,species-637);
  if(species>=480&&species<=482)return new RingSite(526,369,-52,153,2912+species-480,332,species-479);
  if(species==485)return new RingSite(167,261,2,135,2917);
  if(species==488)return new RingSite(467,171,56,189,2920);
  if(species==(game=="ECL"?644:643))return new RingSite(527,387,38,369,game=="ECL"?2927:2926);
  if(species==646)return new RingSite(528,369,-52,153,2929);
  return null;
 }
 readonly RingSite ring;
 internal int RingMap {get{return ring==null?0:ring.Map;}}
 internal int RingBranch {get{return ring==null?0:ring.Branch;}}
 internal bool MirageRing {get{return ring!=null;}}
 internal bool Storm {get{return IsHoenn(Game)&&(Species==641||Species==642||Species==645);}}
 internal bool Soaring {get{return Rift||Storm;}}
 internal bool Rift {get{return IsHoenn(Game)&&(Species==483||Species==484||Species==487);}}
 internal bool SkyPillar {get{return IsHoenn(Game)&&(Species==384||Species==386);}}
 internal bool Rayquaza {get{return IsHoenn(Game)&&Species==384;}}
 internal bool Regigigas {get{return IsHoenn(Game)&&Species==486;}}
 internal bool Regi {get{return IsHoenn(Game)&&Species>=377&&Species<=379;}}
 internal bool Spiritomb {get{return IsHoenn(Game)&&Species==442;}}
 internal bool Voltorb {get{return IsHoenn(Game)&&Species==100;}}
 internal bool CaveOfOrigin {get{return Game=="ECL"&&Species==382||Game=="ECR"&&Species==383;}}
 internal bool EonTicket {get{return Game=="ECL"&&Species==381||Game=="ECR"&&Species==380;}}
 internal bool IslandGift {get{return Game=="ECL"&&Species==380||Game=="ECR"&&Species==381;}}
 // Event work 74, 75 and 76 store Johto, Sinnoh and Unova choices in this order.
 internal static readonly int[] BirchSpecies={152,155,158,387,390,393,495,498,501};
 internal int BirchChoice {get{return IsHoenn(Game)?Array.IndexOf(BirchSpecies,Species):-1;}}
 internal bool Birch {get{return BirchChoice>=0;}}
 internal bool AcceptsBirch(int choice){return !Birch||choice==BirchChoice;}
 internal bool BirchReady(int choice,int progress,int stage){
  if(!Birch||!AcceptsBirch(choice-28))return false;
  int expected=BirchChoice<3?0:BirchChoice<6?6:3;
  return progress==expected&&stage==expected+2;
 }
 internal bool PartyGift {get{return AlolaReceived||ResortGift||Beldum||Birch||Castform||IslandGift||GiftEgg||Cosplay||LabGift||Fossil||Lucario||Lapras;}}
 internal bool LabGift {get{return IsXY(Game)&&(Species==1||Species==4||Species==7);}}
 internal bool Hotel {get{return (Species==129||Species==133)&&IsXY(Game);}}
 internal readonly int ShaunaChoice;
 internal bool Shauna {get{return ShaunaChoice>=0;}}
 internal bool Corsola {get{return IsHoenn(Game)&&Species==222;}}
 internal bool Skitty {get{return IsHoenn(Game)&&Species==300;}}
 internal bool Makuhita {get{return IsHoenn(Game)&&Species==296;}}
 sealed class AlolaExchange {
  internal readonly int Offer,Map,Level,FixedStat,SunOffset,MoonOffset;
  internal readonly uint Owner;
  internal AlolaExchange(int offer,int map,int level,uint owner,int fixedStat,int sun,int moon){
   Offer=offer;Map=map;Level=level;Owner=owner;FixedStat=fixedStat;SunOffset=sun;MoonOffset=moon;
  }
 }
 static AlolaExchange ExchangeFor(string game,int species){
  // Offer, map, received level, trainer ID32, fixed IV index, offsets in version order.
  if(game=="BND"||game=="BNE"){
   if(species==66)return new AlolaExchange(21,48,9,410,1,30,25);
   if(species==761)return new AlolaExchange(506,96,16,610507,1,30,26);
   if(species==663)return new AlolaExchange(760,168,59,581022,5,15,20);
   if(species==762)return new AlolaExchange(210,168,43,610503,4,15,20);
   if(species==76)return new AlolaExchange(93,163,32,610602,2,18,40);
   if(species==440)return new AlolaExchange(674,139,27,10913,3,35,24);
   if(species==61)return new AlolaExchange(41,94,22,590916,0,35,24);
  }
  if(game=="A2A"||game=="A2B"){
   if(species==701)return new AlolaExchange(21,57,8,410,1,31,24);
   if(species==714)return new AlolaExchange(506,116,19,610507,3,31,29);
   if(species==128)return new AlolaExchange(760,197,59,581022,5,20,20);
   if(species==422)return new AlolaExchange(210,197,44,610503,2,5,5);
   if(species==709)return new AlolaExchange(708,192,33,610602,4,30,24);
   if(species==24)return new AlolaExchange(732,113,22,10913,2,35,29);
   if(species==339)return new AlolaExchange(72,112,21,590916,0,30,23);
  }
  return null;
 }
 readonly AlolaExchange exchange;
 internal bool AlolaTrade {get{return exchange!=null;}}
 internal bool ValidExchange(CtrStarterResult received){
  return AlolaTrade&&received!=null&&received.Species==Species&&received.Owner==exchange.Owner&&
   received.MetLevel==exchange.Level&&received.Form==(Species==76?1:0);
 }
 internal bool Machop {get{return AlolaTrade&&Species==66;}}
 internal bool Bounsweet {get{return AlolaTrade&&Species==761;}}
 internal bool Trade {get{return AlolaTrade||Corsola||Skitty||Makuhita||IsXY(Game)&&(Shauna||Hotel||Species==83||Species==208||Species==625||Species==280);}}
 internal int[] FixedIV {get{
  if(Pikipek)return new[]{-1,-1,-1,-1,-1,1};
  if(Shauna)return ShaunaChoice==0?new[]{20,20,20,20,20,31}:ShaunaChoice==1?new[]{20,31,20,20,20,20}:new[]{20,20,20,31,20,20};
  if(Beldum)return new[]{-1,-1,31,-1,31,-1};
  if(Castform)return new[]{-1,-1,-1,31,-1,-1};
  if(Lapras)return new[]{31,20,20,20,20,20};
  if(Lucario)return new[]{6,25,16,25,19,31};
  if(Species==280)return new[]{20,20,20,31,20,31};
  if(AlolaTrade){
   int[] iv={-1,-1,-1,-1,-1,-1};
   iv[exchange.FixedStat]=31;
   return iv;
  }
  if(Makuhita||Species==625)return new[]{-1,31,-1,-1,-1,-1};
  if(Species==208)return new[]{-1,-1,31,-1,-1,-1};
  if(Corsola)return new[]{31,-1,-1,-1,31,-1};
  if(Skitty||Species==83)return new[]{-1,-1,-1,-1,-1,31};
  if(Species==129)return new[]{-1,31,-1,31,-1,-1};
  return null;
 }}
 internal uint TradeOwner {get{return AlolaTrade?exchange.Owner:Corsola?325u:Skitty?3239u:Makuhita?30724u:Shauna?37u:Species==280?37110u:Species==625?3447u:Species==208?19250u:Species==133?29294u:Species==129?44285u:185u;}}
 internal bool Locked {get{return DexioGift||CellGift||Magearna||(Wild&&!SpaceLegend&&!UltraBeast&&!NavTutorial&&!EonTicket&&!Electrode&&!Voltorb&&!Spiritomb&&!Soaring&&!Regigigas&&!Regi&&!MirageRing&&!Kecleon)||Trade||Lucario||Cosplay;}}
 internal byte[] ResultData(CtrAutomationRpc rpc){
  if(Soaring||CaveOfOrigin){
   var raw=rpc.Read(0x81feec8,232);
   return PartyReader.CtrGift(raw)==null?null:raw;
  }
  if(AlolaBattle){
   var raw=rpc.Read(SpaceWild?0x3254f4ac:Trail?0x329ac878:Ultra?0x32991cbc:0x32a69cbc,232);
   var opponent=PartyReader.CtrGift(raw);
   int level=Pikipek?3:Exeggutor?40:Altar?55:60;
   return opponent!=null&&opponent.Species==Species&&opponent.MetLevel==level&&opponent.Form==(Exeggutor?1:0)?raw:null;
  }
  if(NavTutorial)return rpc.Read(0x8d3b9ac,232);
  return Trade?rpc.PartyAt(1):Wild?CtrRoute2.Opponent(rpc,Species,IsHoenn(Game)):rpc.Party();
 }
 internal bool AcceptsBranch(int choice){return !Shauna||choice==ShaunaChoice;}
 internal bool TradeReady(CtrAutomationRpc rpc){
  var offered=PartyReader.CtrGift(ResultData(rpc));
  if(AlolaTrade)return offered!=null&&offered.Species==exchange.Offer&&
   BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==exchange.Map;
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
  if(Birch){
   var work=rpc.Read(0x8c81adc+74*2,(247-74+1)*2);
   return BirchReady(BitConverter.ToUInt16(work,2*(BirchChoice/3)),
    BitConverter.ToUInt16(work,2*(123-74)),BitConverter.ToUInt16(work,2*(247-74)));
  }
  // DllField's position is cleared during the post-battle cutscene.
  if(IslandGift)return BitConverter.ToUInt32(rpc.Read(0x8c81adc+334,4),0)==2;
  if(ResortGift)return ResortReady(rpc.Read(0x8187bd4,44));
  if(Beldum){
   var field=rpc.Read(0x8187bd4,44);
   return BitConverter.ToUInt16(field,0)==335&&BitConverter.ToInt32(field,4)==0&&
    BitConverter.ToSingle(field,32)==153&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==171;
  }
  if(Castform)return CastformReady(rpc.Read(0x8187bd4,44));
  if(SurfPikachu)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==109;
  if(PartnerCap)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==110;
  if(Poipole)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==248;
  if(NullGift)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==197;
  if(DexioGift||CellGift)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?173:149);
  if(Magearna)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?41:35);
  if(Porygon)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?169:145);
  if(AeroGift)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?217:186);
  if(AlolaFossil)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?101:86);
  if(Devon)return DevonReady(rpc.Read(0x8187bd4,44));
  if(NurseryEgg)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==(Ultra?102:87);
  if(LavaridgeEgg)return EggReady(Species,rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+147/8,301/8-147/8+1));
  if(!Cosplay)return true;
  return CosplayReady(rpc.Read(0x8187bd4,44),BitConverter.ToUInt16(rpc.Read(0x8c81adc+434,2),0));
 }
 internal bool Devon {get{return Fossil&&IsHoenn(Game);}}
 internal bool ResortReady(byte[] field){
  return ResortGift&&BitConverter.ToUInt16(field,0)==521&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==(Species==319?153:117)&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==153;
 }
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
 internal bool Pikipek {get{return Species==731&&(Game=="BND"||Game=="BNE");}}
 internal bool Route2 {get{return Species==16&&IsXY(Game);}}
 internal bool Zygarde {get{return Species==718&&IsXY(Game);}}
 internal bool Mewtwo {get{return Species==150&&IsXY(Game);}}
 internal bool Bird {get{return IsXY(Game)&&Species>=144&&Species<=146;}}
 internal bool Legendary {get{return AlolaLegendaryBattle||MirageRing||Soaring||SkyPillar||Regigigas||Regi||CaveOfOrigin||EonTicket||Mascot||Zygarde||Mewtwo||Bird;}}
 internal bool AcceptsRoamer(int species){return !Bird||Species==species;}
 internal bool BirdReady(byte[] pos,byte[] roamer,int step){
  return Bird&&step==1&&BitConverter.ToUInt16(pos,0)==351&&BitConverter.ToInt32(pos,4)==0&&
   BitConverter.ToSingle(pos,32)==333&&BitConverter.ToSingle(pos,36)==-51&&BitConverter.ToSingle(pos,40)==333&&
   AcceptsRoamer(BitConverter.ToUInt16(roamer,0)&1023)&&(roamer[7]>>4)==2;
 }
 internal bool Wild {get{return Exeggutor||Pikipek||Spiritomb||Electrode||Kecleon||Voltorb||NavTutorial||Wurmple||Bridge||Route2||Legendary;}}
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
  if(!Kecleon||BitConverter.ToUInt16(field,0)!=(SiteIndex==4?337:SiteIndex==3?9:48)||BitConverter.ToInt32(field,4)!=0)return false;
  float x=BitConverter.ToSingle(field,32),z=BitConverter.ToSingle(field,36),y=BitConverter.ToSingle(field,40);
  if(SiteIndex==0)return x==1917&&z==2&&y==2169&&work==1&&(flags&192)==0;
  if(SiteIndex==4)return x==225&&y==387&&z==2&&work==5&&(flags&3)==1;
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
 internal bool AcceptsRing(int map,int branch){return !MirageRing||map==RingMap&&branch==RingBranch;}
 internal bool RingReady(byte[] field,int branch,int flags){
  if(!MirageRing||!AcceptsRing(BitConverter.ToUInt16(field,0),branch)||(flags&(1<<(ring.Event%8)))!=0)return false;
  // Underwater movement is continuous. The trigger covers tiles 17 through 21.
  if(Species==249)return BitConverter.ToInt32(field,4)==0&&Math.Abs(BitConverter.ToSingle(field,32)-ring.X)<45&&
   Math.Abs(BitConverter.ToSingle(field,40)-ring.Y)<=9;
  return BitConverter.ToInt32(field,4)==ring.Facing&&BitConverter.ToSingle(field,32)==ring.X&&
   BitConverter.ToSingle(field,40)==ring.Y&&Math.Abs(BitConverter.ToSingle(field,36)-ring.Height)<0.01;
 }
 internal bool SkyPillarReady(byte[] field,byte[] work,int flags){
  return SkyPillar&&BitConverter.ToUInt16(field,0)==181&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==729&&Math.Abs(BitConverter.ToSingle(field,36)-92)<0.01&&BitConverter.ToSingle(field,40)==531&&
   BitConverter.ToUInt16(work,0)==(Rayquaza?8:9)&&BitConverter.ToUInt16(work,8)==(Rayquaza?3:4)&&(flags&(Rayquaza?16:2))==0;
 }
 internal bool RegigigasReady(byte[] field,int flags){
  return Regigigas&&BitConverter.ToUInt16(field,0)==158&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==1089&&BitConverter.ToSingle(field,36)==2&&BitConverter.ToSingle(field,40)==225&&
   (flags&112)==112;
 }
 internal bool RegiReady(byte[] field,int flags){
  if(!Regi)return false;
  int index=Species-377;
  return BitConverter.ToUInt16(field,0)==new[]{77,158,159}[index]&&BitConverter.ToInt32(field,4)==0&&
   BitConverter.ToSingle(field,32)==1089&&BitConverter.ToSingle(field,40)==261&&
   BitConverter.ToSingle(field,36)==2&&(flags&(16<<index))==0;
 }
 internal bool SpiritombReady(byte[] field,int story,int flags){
  return Spiritomb&&BitConverter.ToUInt16(field,0)==155&&BitConverter.ToInt32(field,4)==3&&
   BitConverter.ToSingle(field,32)==27&&BitConverter.ToSingle(field,36)==-200.5f&&BitConverter.ToSingle(field,40)==423&&
   (story&224)==32&&(flags&4)==0;
 }
 internal bool AcceptsFlightParty(int[] party){
  if(Storm){
   bool duo=party.Contains(641)&&party.Contains(642);
   bool weather=party.Contains(351);
   return Species==645?duo&&!weather:weather&&!duo;
  }
  if(!Rift)return true;
  bool pair=party.Contains(483)&&party.Contains(484);
  bool trio=party.Contains(480)&&party.Contains(481)&&party.Contains(482);
  return Species==487?pair&&!trio:trio&&!pair;
 }
 // USUM event flags 1576-1582 record the first encounters on these maps.
 internal bool UltraBeastReady(int map,byte flags){
  if(Nihilego)return map==244&&((flags&1)==0)==FirstUB;
  if(Xurkitree)return map==249&&(flags&2)!=0;
  if(Celesteela)return map==250&&((flags&4)==0)==FirstUB;
  if(Kartana)return map==252&&(flags&16)!=0;
  if(Pheromosa)return map==251&&(flags&8)!=0;
  if(Buzzwole)return map==253&&((flags&32)==0)==FirstUB;
  return Guzzlord&&map==255&&(flags&64)!=0;
 }
 internal bool WildReady(CtrAutomationRpc rpc){
  if(UltraBeast)return UltraBeastReady(BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0),rpc.Read(0x33013799,1)[0])&&ResultData(rpc)==null;
  if(Exeggutor)return BitConverter.ToUInt16(rpc.Read(0x330d6734,2),0)==185&&ResultData(rpc)==null;
  if(SpaceWild){
   var location=rpc.Read(0x3301277c,4);
   return AcceptsSpaceWild(BitConverter.ToUInt16(location,0),BitConverter.ToUInt16(location,2),
    rpc.Read(0x33015341,1)[0]!=0,BitConverter.ToUInt16(rpc.Read(0x330136d4,2),0))&&ResultData(rpc)==null;
  }
  if(Trail)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==7&&ResultData(rpc)==null;
  if(Altar)return BitConverter.ToUInt16(rpc.Read(0x330d6734,2),0)==(Species==791?177:179)&&ResultData(rpc)==null;
  if(Tapu)return BitConverter.ToUInt16(rpc.Read(Ultra?0x3301277c:0x330d6734,2),0)==TapuMap&&ResultData(rpc)==null;
  if(CaveZygarde)return BitConverter.ToUInt16(rpc.Read(0x3301277c,2),0)==213&&ResultData(rpc)==null;
  if(Soaring){
   var party=new List<int>();
   for(int i=0;i<6;i++){
    var member=PartyReader.CtrGift(rpc.PartyAt(i));
    if(member==null)break;
    party.Add(member.Species);
   }
   return AcceptsFlightParty(party.ToArray())&&ResultData(rpc)==null;
  }
  if(MirageRing){
   int branch=ring.Work==0?0:BitConverter.ToUInt16(rpc.Read(0x8c81adc+ring.Work*2,2),0);
   return RingReady(rpc.Read(0x8187bd4,44),branch,rpc.Read(0x8c81adc+0x2f0+ring.Event/8,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  }
  if(SkyPillar)return SkyPillarReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+410,10),rpc.Read(0x8c81adc+0x2f0+(Rayquaza?117:130),1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Regigigas)return RegigigasReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+366,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Regi)return RegiReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+131,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Spiritomb)return SpiritombReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+37,1)[0],
    rpc.Read(0x8c81adc+0x2f0+115,1)[0])&&PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Electrode)return ElectrodeReady(rpc.Read(0x8187bd4,44),rpc.Read(0x8c81adc+0x2f0+130,1)[0])&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  if(Kecleon)return KecleonReady(rpc.Read(0x8187bd4,44),BitConverter.ToUInt16(rpc.Read(0x8c81adc+(SiteIndex==4?412:326),2),0),
    rpc.Read(0x8c81adc+0x2f0+(SiteIndex==0?87:SiteIndex==4?64:63),1)[0])&&PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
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
  if(Pikipek){
   var position=rpc.Read(0x330d6734,20);
   return BitConverter.ToUInt16(position,0)==0&&Math.Abs(BitConverter.ToSingle(position,8)-28503.6f)<1&&
    Math.Abs(BitConverter.ToSingle(position,12)+820.25f)<1&&Math.Abs(BitConverter.ToSingle(position,16)-15592.3f)<1&&
    PartyReader.CtrGift(rpc.Party())!=null&&ResultData(rpc)==null;
  }
  if(Route2)return CtrRoute2.Ready(rpc);
  if(Bird)return BirdReady(rpc.Read(0x81828ec,44),rpc.Read(0x8c7d254,8),
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+460,2),0))&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species,IsHoenn(Game))==null;
  if(Zygarde||Mewtwo){
   int flag=Zygarde?886:1059;
   return BitConverter.ToUInt16(rpc.Read(0x81828ec,2),0)==(Zygarde?346:319)&&
    (rpc.Read(0x8c7a3d8+0x2f0+flag/8,1)[0]&(1<<(flag%8)))==0&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species,IsHoenn(Game))==null;
  }
  if(Mascot){
   var pos=rpc.Read(0x81828ec,44);
   return InFront(pos)&&
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+404,2),0)==5&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species,IsHoenn(Game))==null;
  }
  return BitConverter.ToUInt16(rpc.Read(0x81828ec,2),0)==264&&
    BitConverter.ToUInt16(rpc.Read(0x8c7a3d8+254,2),0)==5&&
    PartyReader.CtrGift(rpc.Party())!=null&&CtrRoute2.Opponent(rpc,Species,IsHoenn(Game))==null;
 }
 internal int TapSteps(int attempt){
  if(SpaceWild)return 110;
  if(FirstUB&&Buzzwole)return 180;
  if(Exeggutor||AlolaLegendaryBattle||AlolaTrade||NurseryEgg||AlolaReceived)return 5;
  if(Kecleon&&SiteIndex>=3)return 5;
  if(Kecleon&&SiteIndex==1&&(Game=="ECR"||attempt>0))return 5;
  if((Castform||Skitty)&&Game=="ECR")return 5;
  if(ResortGift||Beldum||Birch||Corsola||Electrode||Soaring||SkyPillar||Regigigas||Regi||MirageRing)return 5;
  if(Voltorb)return Game=="ECL"&&SiteIndex==0?3:5;
  return Devon&&attempt>0?5:3;
 }
 internal bool StartsBattle {get{return Wild?!NavTutorial:IsHoenn(Game)&&!Trade&&!PartyGift;}}
 internal bool Ultra {get{return Game=="A2A"||Game=="A2B";}}
 internal int OwnerAddress {get{return IsXY(Game)?0x8c79c3c:IsHoenn(Game)?0x8c81340:Ultra?0x33012818:0x330d67d0;}}
 internal int Typical {
  get{
   if(AlolaBattle||Birch||Soaring||SkyPillar||Regigigas||Regi||MirageRing)return Candidates(null)[0];
   if(Spiritomb)return Game=="ECL"?63:62;
   if(CaveOfOrigin)return Game=="ECR"?3920:3935;
   if(Lapras||Lucario)return 21;
   if(Devon&&(Game=="ECL"&&(Species==138||Species==566||Species==698)||
              Game=="ECR"&&(Species==138||Species==140||Species==142||Species==345||Species==564)))return 82;
   if(SurfPikachu)return Game=="A2A"?22:28;
   if(PartnerCap)return Game=="A2A"?93:100;
   if(Poipole)return Game=="A2A"?84:78;
   if(NullGift)return Game=="A2A"?24:48;
   if(DexioGift)return Game=="A2A"?86:63;
   if(CellGift&&Ultra)return SiteIndex==0?(Game=="A2A"?119:90):(Game=="A2A"?123:191);
   if(CellGift)return SiteIndex==0?(Game=="BND"?98:152):(Game=="BND"?69:156);
   if(Magearna)return Game=="BND"?129:Game=="BNE"?123:Game=="A2A"?72:62;
   if(Porygon)return Game=="BND"?40:Game=="BNE"?60:Game=="A2A"?53:55;
   if(AeroGift)return Game=="BND"?57:Game=="BNE"?80:Game=="A2A"?28:43;
   if(AlolaFossil){
    var offsets=Ultra?(Game=="A2A"?UltraSunFossilOffsets:UltraMoonFossilOffsets):(Game=="BND"?SunFossilOffsets:MoonFossilOffsets);
    return offsets[Array.IndexOf(Fossils,Species)];
   }
   if(Fossil)return 83;
   if(LabGift)return Game=="EK2"&&Species!=4?4:5;
   if(Hotel)return Species==133&&Game=="EKJ"?3:2;
   if(Kecleon&&SiteIndex==4)return 62;
   if(Kecleon&&SiteIndex==3)return Game=="ECL"?63:62;
   if(Kecleon)return SiteIndex==0?64:Game=="ECL"?62:63;
   if(Electrode)return Game=="ECL"?211:213;
   if(Voltorb)return (Game=="ECL"?new[]{206,207,207,207}:new[]{209,209,207,207})[SiteIndex];
   if(EonTicket)return 63;
   if(IslandGift)return Game=="ECL"?2:3;
   if(NurseryEgg)return Ultra?(Game=="A2A"?28:30):Game=="BND"?21:25;
   if(LavaridgeEgg)return 3;
   if(ResortGift)return Species==319&&Game=="ECL"?2:3;
   if(Beldum||Castform)return 3;
   if(Cosplay)return 5;
   if(Corsola)return 3;
   if(Skitty)return Game=="ECR"?3:2;
   if(Makuhita)return Game=="ECR"?2:3;
   if(AlolaTrade)return Game=="A2A"||Game=="BND"?exchange.SunOffset:exchange.MoonOffset;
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
  if(!IsXY(game)&&!IsHoenn(game)){
   if(game=="BND"||game=="BNE"){
    list.Add(new CtrStarterScene(game,103,names[102]));
    int altar=game=="BND"?791:792;
    list.Add(new CtrStarterScene(game,altar,names[altar-1]));
   }
   if(game=="A2A"||game=="A2B"){
    list.Add(new CtrStarterScene(game,772,names[771]));
    list.Add(new CtrStarterScene(game,803,names[802]));
    for(int i=0;i<SpaceWildRows.GetLength(0);i++){int id=SpaceWildRows[i,0];list.Add(new CtrStarterScene(game,id,names[id-1]));}
    int trail=game=="A2A"?791:792;
    list.Add(new CtrStarterScene(game,trail,names[trail-1]));
   }
   for(int id=785;id<=788;id++)list.Add(new CtrStarterScene(game,id,names[id-1]));
   list.Add(new CtrStarterScene(game,718,names[717]+" (10%)"));
   list.Add(new CtrStarterScene(game,718,names[717]+" (50%)",siteIndex:1));
   if(game=="A2A"||game=="A2B")list.Add(new CtrStarterScene(game,718,names[717]+" (Lv. 63)",siteIndex:2));
   if(game=="A2A"||game=="A2B"){
    list.Add(new CtrStarterScene(game,718,names[717]+" (Lv. 60)",siteIndex:3));
    foreach(int id in new[]{793,game=="A2A"?794:795,796,game=="A2A"?798:797,799}){
     var firstEncounter=new CtrStarterScene(game,id,names[id-1]+UI.T(" (初次)"," (First Encounter)"),siteIndex:1);
     if(firstEncounter.FirstUB)list.Add(firstEncounter);
     list.Add(new CtrStarterScene(game,id,names[id-1]+(firstEncounter.FirstUB?UI.T(" (再次遭遇)"," (Repeat Encounter)"):"")));
    }
   }
  }
  if(game=="BND"||game=="BNE")foreach(int id in new[]{731,66,133,761,61,440,76,762,663})list.Add(new CtrStarterScene(game,id,names[id-1]));
  if(game=="A2A"||game=="A2B")foreach(int id in new[]{701,133,714,339,24,709,422,128})list.Add(new CtrStarterScene(game,id,names[id-1]));
  if(!IsXY(game)&&!IsHoenn(game))foreach(int id in new[]{408,410,564,566,138,140,142,345,347,696,698})list.Add(new CtrStarterScene(game,id,names[id-1]));
  if(!IsXY(game)&&!IsHoenn(game))list.Add(new CtrStarterScene(game,142,names[141]+" (Lv. 40)",siteIndex:1));
  if(!IsXY(game)&&!IsHoenn(game))list.Add(new CtrStarterScene(game,137,names[136]));
  if(game=="A2A"||game=="A2B"){
   list.Add(new CtrStarterScene(game,25,names[24]+" (QR)"));
   list.Add(new CtrStarterScene(game,25,names[24]+UI.T("（冲浪）"," (Surf)"),siteIndex:1));
  }
  if(!IsXY(game)&&!IsHoenn(game))list.Add(new CtrStarterScene(game,801,names[800]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,265,names[264]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,261,names[260]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,296,names[295]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,25,names[24]));
  if(IsHoenn(game))list.Add(new CtrStarterScene(game,360,names[359]));
  if(IsHoenn(game))foreach(int n in Fossils)list.Add(new CtrStarterScene(game,n,names[n-1]));
  if(IsHoenn(game)){int n=game=="ECL"?380:381;list.Add(new CtrStarterScene(game,n,names[n-1]));
   int ticket=game=="ECL"?381:380;list.Add(new CtrStarterScene(game,ticket,names[ticket-1]));
   for(int i=0;i<4;i++)list.Add(new CtrStarterScene(game,100,names[99]+" "+(i+1),siteIndex:i));
   foreach(int id in new[]{374,319,323})list.Add(new CtrStarterScene(game,id,names[id-1]));
   list.Add(new CtrStarterScene(game,351,names[350]));
   list.Add(new CtrStarterScene(game,300,names[299]));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，桥上）"," (Route 120, bridge)")));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，桥北）"," (Route 120, north of bridge)"),siteIndex:1));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（120 号道路，南段）"," (Route 120, south)"),siteIndex:2));
   list.Add(new CtrStarterScene(game,352,names[351]+UI.T("（釜炎镇）"," (Lavaridge Town)"),siteIndex:3));
   list.Add(new CtrStarterScene(game,352,names[351]+" (Mossdeep Space Center)",siteIndex:4));
   bool sapphire=game=="ECL";
   list.Add(new CtrStarterScene(game,101,names[100]+(sapphire?UI.T("（左上）"," (upper left)"):UI.T("（右上）"," (upper right)"))));
   list.Add(new CtrStarterScene(game,101,names[100]+(sapphire?UI.T("（右下）"," (lower right)"):UI.T("（左下）"," (lower left)")),siteIndex:1));
   list.Add(new CtrStarterScene(game,222,names[221]));
   int origin=game=="ECL"?382:383;
   list.Add(new CtrStarterScene(game,origin,names[origin-1]));
   list.Add(new CtrStarterScene(game,175,names[174]));
   list.Add(new CtrStarterScene(game,442,names[441]));
   foreach(int id in new[]{243,244,245,480,481,482,485,488,638,639,640,sapphire?644:643,646})
    list.Add(new CtrStarterScene(game,id,names[id-1]));
   foreach(int id in new[]{152,155,158,495,498,501,387,390,393})
    list.Add(new CtrStarterScene(game,id,names[id-1]));
   int storm=game=="ECL"?642:641;
   list.Add(new CtrStarterScene(game,storm,names[storm-1]));
   list.Add(new CtrStarterScene(game,645,names[644]));
   int bell=game=="ECL"?249:250;
   list.Add(new CtrStarterScene(game,bell,names[bell-1]));
   int rift=game=="ECL"?483:484;
   list.Add(new CtrStarterScene(game,rift,names[rift-1]));
   list.Add(new CtrStarterScene(game,487,names[486]));
   foreach(int id in new[]{384,386})list.Add(new CtrStarterScene(game,id,names[id-1]));
   list.Add(new CtrStarterScene(game,486,names[485]));
   for(int regi=377;regi<=379;regi++)list.Add(new CtrStarterScene(game,regi,names[regi-1]));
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
  ring=FindRing(game,species);
  SiteIndex=siteIndex;
  ShaunaChoice=shaunaChoice;
  exchange=ExchangeFor(game,species);
  Game=game;Species=species;Name=Shauna?name+UI.T("（莎娜交换）"," (Shauna trade)"):name;
  Guide=Path.Combine(Pilot.Resource(@"assets\guides"),game+(Six?"J":"A"),(Shauna?"shauna-":"static-")+species+(siteIndex==0?"":"-"+(siteIndex+1))+".png");
  if(Exeggutor||AlolaLegendaryBattle){Offsets=string.Join(" / ",Candidates(null));return;}
  if(Pikipek){Offsets=game=="BND"?"151":"111 / 112";return;}
  if(Devon&&game=="ECL"&&species==696){Offsets="82 / 83";return;}
  if(NurseryEgg){Offsets=Game=="BNE"?"24 / 25":Typical.ToString();return;}
  if(LavaridgeEgg){Offsets=Wynaut&&game=="ECL"?"2 / 3":"3";return;}
  if(Cosplay){Offsets=game=="ECL"?"4 / 5":"5";return;}
  if(Lucario||Lapras){Offsets=game=="EKJ"?"20 / 21":"21";return;}
  if(Zygarde){Offsets="62 / 63";return;}
  if(Mewtwo){Offsets="64 / 65";return;}
  if(NavTutorial){Offsets=game=="ECL"?"68 / 69 / 70 / 71":"68 / 71";return;}
  if(Wurmple){Offsets="103 / 104 / 105";return;}
  if(Bird){Offsets="176 / 177";return;}
  if(Kecleon&&SiteIndex>=3&&game=="ECL"){Offsets="62 / 63";return;}
  if(Electrode){Offsets=Game=="ECL"&&SiteIndex==0?"211 / 212":"211 / 213";return;}
  if(Birch||Soaring||SkyPillar||Regigigas||Regi||MirageRing){Offsets=string.Join(" / ",Candidates(null).OrderBy(v=>v));return;}
  if(Spiritomb){Offsets="61 / 62 / 63";return;}
  if(CaveOfOrigin){Offsets=game=="ECR"?"3919 / 3920":"3933 / 3935";return;}
  if(ResortGift&&species==319&&game=="ECR"){Offsets="2 / 3";return;}
  if(AlolaFossil&&Game=="BNE"&&Species==138){Offsets="2 / 44";return;}
  if(AlolaReceived||ResortGift||Beldum||Kecleon||Castform||Mascot||Fossil||IslandGift||EonTicket||Voltorb){Offsets=Typical.ToString();return;}
  if(LabGift){Offsets=Game=="EKJ"&&species==1?"4 / 5":Typical.ToString();return;}
  if(Corsola&&game=="ECL"){Offsets="2 / 3";return;}
  if(Bounsweet&&game=="BNE"){Offsets="26 / 27";return;}
  if(Machop&&game=="BNE"){Offsets="20 / 25";return;}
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
  if(FirstUB&&Buzzwole)return new[]{1370};
  if(FirstUB&&Celesteela)return new[]{839};
  if(FirstUB)return Game=="A2A"?new[]{644}:new[]{600};
  if(Buzzwole)return new[]{181};
  if(Celesteela)return new[]{225};
  if(Kartana)return new[]{173};
  if(Pheromosa)return new[]{219};
  if(Nihilego)return Game=="A2A"?new[]{179}:new[]{142,144};
  if(Xurkitree)return Game=="A2A"?new[]{199}:new[]{184};
  if(Guzzlord)return Game=="A2A"?new[]{198}:new[]{165,164};
  if(Exeggutor)return new[]{Game=="BND"?242:165};
  if(SpaceWild)return new[]{SpaceWildRows[SpaceWildIndex,Game=="A2A"?3:4]};
  if(Trail)return new[]{Species==791?667:527};
  if(Altar)return new[]{Species==791?301:311};
  if(Tapu)return new[]{TapuOffsets[Game][Species-785]};
  if(CaveZygarde)return new[]{73};
  if(Pikipek)return Game=="BND"?new[]{151}:new[]{111,112};
  if(Birch&&Species==152)return new[]{2};
  if(Birch&&Species==155)return Game=="ECL"?new[]{3}:new[]{2};
  if(Birch&&Species==158)return Game=="ECL"?new[]{2}:new[]{3};
  if(Birch&&Species==495)return Game=="ECL"?new[]{2}:new[]{3};
  if(Birch&&Species==498)return new[]{2};
  if(Birch&&Species==501)return Game=="ECL"?new[]{3}:new[]{2};
  if(Birch&&Species==387)return new[]{3};
  if(Birch&&Species==390)return new[]{2};
  if(Birch&&Species==393)return Game=="ECL"?new[]{3}:new[]{2};
  if(MirageRing&&Species==249)return new[]{80};
  if(MirageRing&&Species==250)return new[]{80,82};
  if(MirageRing&&Species==243)return Game=="ECL"?new[]{78,79}:new[]{79,78,77};
  if(MirageRing&&Species==244)return Game=="ECL"?new[]{79,78}:new[]{79,78,77};
  if(MirageRing&&Species==245)return Game=="ECL"?new[]{79,78,77}:new[]{79,78};
  if(MirageRing&&Species==638)return Game=="ECL"?new[]{78,79,77}:new[]{79,78,77};
  if(MirageRing&&Species==639)return Game=="ECL"?new[]{79,78,77}:new[]{78,79,77};
  if(MirageRing&&Species==640)return new[]{79,78};
  if(MirageRing&&Species==480)return Game=="ECL"?new[]{79,78}:new[]{78,79,77};
  if(MirageRing&&Species==481)return Game=="ECL"?new[]{79,78,77}:new[]{78,79};
  if(MirageRing&&Species==482)return Game=="ECL"?new[]{78,79}:new[]{78,77};
  if(MirageRing&&Species==485)return Game=="ECL"?new[]{78,79}:new[]{79,78};
  if(MirageRing&&Species==488)return Game=="ECL"?new[]{78,77}:new[]{79,78};
  if(MirageRing&&Species==643)return new[]{78};
  if(MirageRing&&Species==644)return new[]{78};
  if(MirageRing&&Species==646)return Game=="ECL"?new[]{79,78,77}:new[]{78,77};
  if(Storm&&Species==642)return new[]{152,153};
  if(Storm&&Species==645&&Game=="ECR")return new[]{153};
  if(Soaring)return Game=="ECL"?new[]{153,152}:new[]{152};
  if(Rayquaza)return Game=="ECL"?new[]{62,63}:new[]{62};
  if(SkyPillar)return Game=="ECL"?new[]{363,362}:new[]{362};
  if(Regigigas)return new[]{62};
  if(Regi&&Species==377)return Game=="ECL"?new[]{252,253,251}:new[]{252,253};
  if(Regi&&Species==378)return Game=="ECL"?new[]{247,246,245}:new[]{246,247,245};
  if(Regi)return new[]{227,226};
  if(Spiritomb)return new[]{Typical,125-Typical,61};
  if(CaveOfOrigin)return Game=="ECR"?new[]{3920,3919}:new[]{3935,3933};
  if(Devon)return new[]{Typical,165-Typical};
  if(IslandGift)return new[]{Typical,5-Typical};
  if(Kecleon)return new[]{Typical,SiteIndex==0?63:125-Typical};
  if(Electrode)return Game=="ECL"&&SiteIndex==0?new[]{211,212}:new[]{Typical,424-Typical};
  if(Voltorb)return new[]{Typical,207,206,208,209}.Distinct().ToArray();
  if(ResortGift&&Species==319&&Game=="ECR")return new[]{3,2};
  if(ResortGift||Beldum)return new[]{Typical};
  if(AlolaReceived)return AlolaFossil&&Game=="BNE"&&Species==138?new[]{Typical,44}:new[]{Typical};
  if(NurseryEgg)return Game=="BNE"?new[]{25,24}:new[]{Typical};
  if(Castform||LavaridgeEgg)return new[]{3,2};
  if(Cosplay)return new[]{5,4};
  if(NavTutorial)return Game=="ECL"?new[]{69,71,68,70}:new[]{71,68,70,69};
  if(Wurmple)return Game=="ECL"?new[]{104,103,105}:new[]{105,104,103};
  if(Bird)return new[]{177,176};
  if(Mewtwo)return new[]{65,64};
  if(Zygarde)return new[]{Typical,125-Typical};
  if(Lapras||Lucario)return new[]{21,20};
  if(Bounsweet&&Game=="BNE")return new[]{26,27};
  if(Machop&&Game=="BNE")return new[]{25,20};
  if(Trade)return Corsola||Skitty||Makuhita||Game=="EKJ"||Species==280?new[]{Typical,5-Typical}:new[]{Typical};
  if(Route2)return new[]{Typical,77};
  return Six?new[]{Typical,Typical+2,Typical-3,Typical+1,Typical-1,Typical-2}:new CtrTimeline(b,Ultra).Offsets();
 }
 internal string Prompt {
  get{return Lapras?UI.T("12 号道路，与路牌旁的男子对话，停在「わかった」。队伍需有空位。","Route 12. Talk to the man by the sign and wait on the first choice. Keep a party slot free."):
   Lucario?UI.T("塔顶对战后先拒绝，再与路卡利欧对话，停在「はい」。队伍需有空位。","Decline after battle, then talk to Lucario again. Wait on Yes with a free party slot."):
   Kecleon&&SiteIndex==4?UI.T("Mossdeep Space Center 一楼，站在宇航服正下方面朝上调查。选择是，停在「おそいかかってきた！」，命中后自行捕捉。","Mossdeep Space Center 1F. Face the space suit from below, investigate and choose Yes. Wait at the attack message. Catch manually."):
   Kecleon&&SiteIndex==3?UI.T("釜炎镇宝可梦中心右侧通道进入温泉。面朝上调查，选择是，停在「おそいかかってきた！」。命中后自行捕捉。","Lavaridge springs, right entrance. Face up, say Yes and wait for the attack message. Catch manually."):
   Kecleon&&SiteIndex>0?UI.T("120 号道路，从下方向上调查，选择是。停在「おそいかかってきた！」，命中后自行捕捉。","Route 120. Face up, investigate and select Yes. Wait for the attack message. Catch manually."):
   Kecleon?UI.T("120 号道路桥上，从下方与大吾对话。停在「おそいかかってきた！」，命中后自行捕捉。","Route 120 bridge. Talk to Steven from below. Wait at the attack message after Kecleon appears. Catch manually."):
   Electrode&&SiteIndex==0?UI.T("基地房间，先拾取目标下方的道具，再站到原处面朝上。命中后自行捕捉。","Hideout room. Pick up the item below the target, stand in its place and face up. Catch manually."):
   Electrode?UI.T("基地房间，站在目标正下方面朝上。命中后自行捕捉。","Hideout room. Stand below the target and face up. Catch manually."):
   Voltorb?UI.T("新紫堇，站在球的右侧面朝左。命中后自行捕捉。","New Mauville. Stand on the right of the ball facing left. Catch manually."):
   MirageRing&&Species==249?UI.T("海紫堇水下，沿楼梯中央向上靠近光环，停在「はい」。命中后自行捕捉。","Sea Mauville underwater. Approach the ring up the middle of the stairs and wait on Yes. Catch manually."):
   MirageRing&&Species==250?UI.T("海紫堇甲板，沿斜梁走到光环前，停在「はい」。命中后自行捕捉。","Sea Mauville deck. Walk up the beam to the ring and wait on Yes. Catch manually."):
   MirageRing?UI.T(Name+"，与光环互动，停在「はい」上，按 A 前等待。命中后自行捕捉。",Name+". Interact with the ring and wait with Yes selected. Catch manually after a hit."):
   Storm&&Species==645?UI.T("带上龙卷云和雷电云，飞向黑云，停在「はい」。命中后自行捕捉。","Bring Tornadus and Thundurus. Fly into the dark cloud and wait on Yes. Catch manually."):
   Storm?UI.T("带上飘浮泡泡，飞向黑云，停在「はい」。命中后自行捕捉。","Bring Castform. Fly into the dark cloud and wait on Yes. Catch manually."):
   Rift&&Species==487?UI.T("带上帝牙卢卡和帕路奇亚。调查空中裂缝，停在「はい」。命中后自行捕捉。","Bring Dialga and Palkia. Inspect the rift while soaring and wait on Yes. Catch manually."):
   Rift?UI.T("带上由克希、艾姆利多和亚克诺姆。调查空中裂缝，停在「はい」。命中后自行捕捉。","Bring Uxie, Mesprit and Azelf. Inspect the rift while soaring and wait on Yes. Catch manually."):
   Rayquaza?UI.T("塔顶面朝上调查烈空坐，停在白色锯齿对话框显示叫声时。命中后自行捕捉。","Face Rayquaza from below at the summit and wait at its cry. Catch manually after a hit."):
   SkyPillar?UI.T("塔顶再战。面朝上调查黑色三角形，停在「めのまえの　せきばんが……！！！」。命中后自行捕捉。","Summit rematch. Face the black triangle from below and wait at the second message. Catch manually."):
   Regigigas?UI.T("白天带齐三只，雷吉艾斯取昵称并携带不融冰。走到冰面中央，停在「ズッ　ズッ！！」。命中后自行捕捉。","Daytime with all three Regis. Nickname Regice and give it Never-Melt Ice. Wait at the footsteps on the ice. Catch manually."):
   Regi?UI.T("穿过石门，站在"+Name+"正下方面朝上，按 A 前等待。命中后自行捕捉。","Enter the inner chamber and face "+Name+" from below. Wait before pressing A. Catch manually after a hit."):
   Spiritomb?UI.T("海紫堇，停在「ユラーッ！」。命中后自行捕捉。","Sea Mauville. Wait for Spiritomb’s cry. Catch manually after a hit."):
   CaveOfOrigin?UI.T("觉醒祠最深处，站在平台前端正中间，面朝上，按 A 触发剧情前等待。命中后自行捕捉。","Cave of Origin, center of the platform edge, facing north. Wait before pressing A. Catch manually after a hit."):
   EonTicket?UI.T("南方孤岛瀑布前，面朝上，停在叫声对话框。命中后自行捕捉。","Southern Island, facing north at the waterfall. Wait at the cry prompt. Catch manually."):
   Birch?UI.T("101 号道路，选择"+Name+"后，停在博士交给你宝可梦前的最后一句。队伍留一个空位。","On Route 101, choose "+Name+" and wait at the professor's last line before receiving it. Leave a party slot free."):
   IslandGift?UI.T("南方孤岛双打后，停在「てもちに　くわわった！」。队伍需有空位。","After the Southern Island double battle, wait at the pictured party message. Leave a party slot free."):
   SurfPikachu?UI.T("Heahea City，刷新 4 个冲浪点的纪录后选择是，停在「得到了皮卡丘！」。队伍留一个空位。","Heahea City. Beat all four Mantine Surf records. Choose Yes and wait at the received message. Leave a party slot free."):
   PartnerCap?UI.T("皮卡丘山谷，停在「得到了皮卡丘！」。队伍留一个空位。","Pikachu Valley. Wait at the received message for Pikachu. Leave a party slot free."):
   FirstUB&&Buzzwole?UI.T("初次遭遇时，沿藤蔓上坡，在平台前面朝上停下。自动向上走，命中后自行捕捉。","For the first encounter, stop on the vine facing up just before the platform. The pilot walks forward. Catch manually after a hit."):
   FirstUB&&Celesteela?UI.T("初次遭遇时，面朝发光的竹笋，在土堆前停下。命中后自行捕捉。","For the first encounter, stop at the mound facing the glowing shoots. Catch manually after a hit."):
   FirstUB?UI.T("初次遭遇时，走到石头前，等 A 提示出现。命中后自行捕捉。","For the first encounter, stand at the rock and wait for the A prompt. Catch manually after a hit."):
   RepeatUB?UI.T("再次遭遇时，走到目标正前方，面朝它停下。命中后自行捕捉。","For a repeat encounter, stand directly in front of the target and face it. Catch manually after a hit."):
   Exeggutor?UI.T("莉莉艾惊呼并喊出你的名字时停下。命中后自行捕捉。","Wait when Lillie cries out and calls your name. Catch manually after a hit."):
   SpaceLegend?UI.T("在图示位置面朝上存档，读档后不要移动。命中后自行捕捉。","Face north as shown. Save, reload and stay still. Catch manually after a hit."):
   SpaceWild?UI.T("在图示位置面朝上存档，读档后不要移动。仅适用于进入时已确定为非闪光的"+Name+"。命中后自行捕捉。","Face north as shown. Save, reload and stay still. Only for a non-shiny "+Name+" determined on entry. Catch manually after a hit."):
   Trail?UI.T("走到目标正前方，面朝它停下。命中后自行捕捉。","Stand directly in front of the target and face it. Catch manually after a hit."):
   Altar?UI.T("剧情结束后走到目标正前方，面朝它停下。命中后自行捕捉。","After the cutscene, stand directly in front of the target and face it. Catch manually after a hit."):
   Tapu?UI.T("调查遗迹里的石像，停在叫声对话。命中后自行捕捉。","Touch the statue in the ruins and wait at the cry. Catch manually after a hit."):
   CaveZygarde?UI.T("调查洞窟里的基格尔德，停在叫声对话。命中后自行捕捉。","Interact with Zygarde in the cave. Wait at its cry. Catch manually after a hit."):
   NullGift?UI.T("在波尼古道沿路向右，停在「得到了属性：空！」。队伍留一个空位。","Head east on Ancient Poni Path. Wait at the received message for Type: Null. Leave a party slot free."):
   Poipole?UI.T("返回后与"+(Game=="A2A"?"米翎":"达尔斯")+"对话，选择「我知道了」，停在「得到了毒贝比！」。队伍留一个空位。","On your return, talk to "+(Game=="A2A"?"Soliera":"Dulse")+" and accept Poipole. Wait at the received message. Leave a party slot free."):
   DexioGift?UI.T("在 16 号道路战胜德克希欧，停在「得到了基格尔德！」。队伍留一个空位。","Defeat Dexio on Route 16. Wait at the received message for Zygarde. Leave a party slot free."):
   CellGift?UI.T("16 号道路，选「仅基格尔德多面体」。停在「"+(SiteIndex==0?"１０":"５０")+"％形态的基格尔德！」。队伍留一个空位。","Route 16. Use the Zygarde Cube only. Wait at the "+(SiteIndex==0?"10":"50")+"% Forme message. Leave a party slot free."):
   Magearna?UI.T("商场二楼，停在「"+(Ultra?"得到了":"获得了")+Name+"！」。队伍留一个空位。","Shopping mall, 2F. Wait at the received message for "+Name+". Leave a party slot free."):
   Porygon?UI.T("15 号道路 Aether House 右侧房间，"+(Ultra?"选择是，":"")+"停在「"+(Ultra?"得到了":"获得了")+Name+"！」。队伍留一个空位。","Route 15, right room in Aether House. "+(Ultra?"Choose Yes. ":"")+"Wait at the received message for "+Name+". Leave a party slot free."):
   AeroGift?UI.T("西南船屋内，选择是，停在「"+(Ultra?"得到了":"获得了")+"化石翼龙！」。队伍留一个空位。","Southwest boat in Seafolk Village. Choose Yes and wait at the received message. Leave a party slot free."):
   AlolaFossil?UI.T("8 号道路，停在「获得了"+Name+"！」。队伍留一个空位，自动跳过昵称。","Route 8. Wait at the received message for "+Name+". Leave a party slot free. Nickname is skipped."):
   Fossil?UI.T("复活化石后，停在研究员说出宝可梦名字的对话。队伍需有空位。","After revival, wait when the scientist names the Pokémon. Keep a party slot free."):
   LabGift?UI.T("密阿雷市研究所，确认选择后停在博士念出名字的对话。队伍需有空位。","Lumiose Lab. Wait when the professor names your choice. Keep a party slot free."):
   NurseryEgg?UI.T("寄放屋柜台，选择「是」，停在「"+(Ultra?"得到了蛋！":"获得了蛋！")+"」。队伍留一个空位。","At the Nursery counter, accept the Egg and wait at the received message. Leave a party slot free."):
   Species==133?UI.T("旅馆女仆，选择第 2 位的宝可梦，确认后停在图示对话。","Hotel Maid. Offer a Pokémon in Slot 2, then wait here."):
   Hotel?UI.T("旅馆登山男，确认交换第 2 位的暴鲤龙后停在图示对话。","Hotel Hiker. Offer Gyarados in Slot 2 and wait at this dialogue."):
   Shauna?UI.T("家门口与莎娜交换，选择队伍第 2 位，确认后停在「やった！」。","Trade Slot 2 with Shauna outside your house. Wait for the pictured line."):
   Species==280?UI.T("密阿雷市，与卡露妮交换，选择队伍第 2 位，确认后停在图示对话。","Lumiose City. Offer Slot 2 to Diantha and wait at the pictured dialogue."):
   Species==625?UI.T("映雪市，选择队伍第 2 位的胖丁，确认后停在图示对话。","Snowbelle City. Offer Jigglypuff in Slot 2, then wait here."):
   Species==208?UI.T("遥香市宝可梦中心，选择队伍第 2 位的爱心鱼，确认后停在图示对话。","Cyllage Pokémon Center. Offer Luvdisc in Slot 2, then wait here."):
   LavaridgeEgg?UI.T("釜炎镇沙浴旁，从右侧与婆婆对话，选择「はい」，等到「タマゴを　もらった！」。队伍留一个空位。","In Lavaridge Town, talk to the woman by the sand baths from her right. Choose Yes and wait for the pictured message. Leave one party slot free."):
   ResortGift&&Species==319?UI.T("站在右侧 NPC 正下方，面朝上。选择「はい」后停在「サメハダーを　うけとった！」，队伍留一个空位。","Face the NPC on the right from below. Choose Yes and wait at the Sharpedo received message with a free party slot."):
   ResortGift?UI.T("站在左侧 NPC 正下方，面朝上。选择「はい」后停在「バクーダを　うけとった！」，队伍留一个空位。","Face the NPC on the left from below. Choose Yes and wait at the Camerupt received message with a free party slot."):
   Beldum?UI.T("站在桌上精灵球的正下方，面朝上。选择「はい」后停在「ダンバルを　てもちに　くわえた！」，队伍留一个空位。","Face the ball on the table from below. Choose Yes and wait at the message that Beldum joined your party. Leave a party slot free."):
   Castform?UI.T("天气研究所二楼，站在研究员下方面朝上，停在「ポワルンを　もらった！」。队伍留一个空位。","Weather Institute 2F. Face the scientist from below. Wait at the Castform received message with a free party slot."):
   Cosplay?UI.T("秋叶镇会场右侧楼梯前，等到「ゆうしょう　まちがいなし！」。队伍留一个空位。","Fallarbor Contest Hall, near the right stairs. Wait for the pictured line. Leave one party slot free."):
   Corsola?UI.T("暮水镇东南民宅，选择队伍第 2 位的美丽花。确认交换后停在「じゃあ　こうかん　しよっか！」。","Southeast house in Pacifidlog. Offer Bellossom in Slot 2. Confirm and wait at the next message."):
   Skitty?UI.T("茵郁市宝可梦中心右侧树屋，选择队伍第 2 位的晃晃斑。确认交换后，按 A 跳过「ありがとう！！」，停在下一段。","Fortree City, treehouse right of the Pokémon Center. Offer Spinda in Slot 2. After confirming, press A once at the thank-you message."):
   Makuhita?UI.T("卡那兹市道馆东侧民宅，选择队伍第 2 位的懒人獭，确认后停在图示对话。","House east of Rustboro Gym. Confirm Slakoth in Slot 2 and wait at this dialogue."):
   AlolaTrade&&exchange.Offer==760?UI.T("波尼险路，选择队伍第 2 位的穿着熊，停在「是穿着熊和"+Name+"的新旅程哦！」。","Poni Gauntlet. Offer Bewear in Slot 2 and wait at the last message."):
   AlolaTrade&&exchange.Offer==210?UI.T("海上居民之村，选择队伍第 2 位的布鲁皇，停在「"+Name+"就拜托你了哦。」。","Seafolk Village. Offer Granbull in Slot 2 and wait at the last message."):
   AlolaTrade&&Species==709?UI.T("Tapu Village 宝可梦中心，选择队伍第 2 位的小木灵，停在「腐烂的树桩上变成的……」。","Tapu Village Pokémon Center. Offer Phantump in Slot 2 and wait at the last message."):
   AlolaTrade&&Species==76?UI.T("Tapu Village 宝可梦中心，选择队伍第 2 位的鬼斯通，停在「进行一下宝可梦交换吧？」。","Tapu Village Pokémon Center. Offer Haunter in Slot 2 and wait at the last message."):
   AlolaTrade&&Species==24?UI.T("8 号道路宝可梦中心，选择队伍第 2 位的喇叭啄鸟，停在「喇叭啄鸟，你好！」。","Route 8 Pokémon Center. Offer Trumbeak in Slot 2 and wait at the farewell message."):
   AlolaTrade&&Species==440?UI.T("Malie City，选择队伍第 2 位的顽皮熊猫，停在「顽皮熊猫，你好。」。","Malie City. Offer Pancham in Slot 2 and wait at the farewell message."):
   AlolaTrade&&Species==339?UI.T("Royal Avenue 宝可梦中心，选择队伍第 2 位的玛瑙水母，停在「泥泥鳅也拜托你了！」。","Royal Avenue Pokémon Center. Offer Tentacool in Slot 2 and wait at the last message."):
   AlolaTrade&&Species==61?UI.T("Konikoni City 宝可梦中心，选择队伍第 2 位的超音蝠，停在「蚊香君也拜托你了！」。","Konikoni City Pokémon Center. Offer Zubat in Slot 2 and wait at the last message."):
   AlolaTrade&&exchange.Offer==506?UI.T("5 号道路宝可梦中心，选择队伍第 2 位的小约克，停在「嗯，交换吧！」。","Route 5 Pokémon Center. Offer Lillipup in Slot 2 and wait at the last message."):
   AlolaTrade&&exchange.Offer==21?UI.T("2 号道路宝可梦中心，选择队伍第 2 位的烈雀，停在「"+Name+"也拜托你了！」。","Route 2 Pokémon Center. Offer Spearow in Slot 2 and wait at the last message."):
   Trade?UI.T("白檀市，选择队伍第 2 位的掘掘兔，确认后停在图示对话。","Santalune City. Confirm Bunnelby in Slot 2 and wait at this dialogue."):
   NavTutorial?UI.T("101 号道路，小遥喊「こっちこっち！」时等待。命中后潜行靠近并自行捕捉。","Route 101. Wait at May’s first call. Sneak up after the hit. Catch manually."):
   Pikipek?UI.T("1 号道路捕捉教学后原地存档，读档后别移动。命中后自行捕捉。","Save after the Route 1 tutorial. Reload and stand still. Catch manually."):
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
 internal bool CellBall(Bitmap frame){
  if(!CellGift||frame.Width!=400||frame.Height!=480)return false;
  using(var reference=GuideImages.Load(Path.Combine(Path.GetDirectoryName(Guide),"cell-ball.png")))
   return reference!=null&&Error(reference,frame,48,189,213,207)<2;
 }
 static bool NihilegoNear(Bitmap frame,bool first){
  // The A prompt tracks the rock and may shift horizontally with the player's position.
  int orange=0;
  for(int y=100;y<135;y++)for(int x=165;x<235;x++){
   var c=frame.GetPixel(x,y);
   if(c.R>230&&c.G>135&&c.G<230&&c.B<65)orange++;
  }
  if(first)return orange>=70;
  if(orange>=70)return false;
  int bright=0;
  for(int y=110;y<165;y+=2)for(int x=157;x<244;x+=2){
   var c=frame.GetPixel(x,y);
   if(c.R>145&&c.G>160&&c.B>175)bright++;
  }
  return bright>=90;
 }
 internal bool Matches(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  using(var reference=GuideImages.Load(Guide)){
   if(reference==null||reference.Size!=frame.Size)return false;
   if(NurseryEgg)return Error(reference,frame,45,205,136,226)<3&&Error(reference,frame,146,49,254,160)<22;
   if(LavaridgeEgg)return Error(reference,frame,20,201,190,224)<3&&Error(reference,frame,100,72,280,167)<38;
   if(ResortGift)return Error(reference,frame,22,182,230,204)<2&&Error(reference,frame,95,54,248,166)<32;
   if(Beldum)return Error(reference,frame,24,201,313,224)<2&&Error(reference,frame,90,30,270,160)<32;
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
   if(MirageRing)return Error(reference,frame,18,183,198,222)<3&&Error(reference,frame,317,96,374,142)<5&&GiftYes(frame,293,false);
   if(Soaring)return Error(reference,frame,12,192,311,Storm?230:213)<4&&Error(reference,frame,280,78,333,92)<8&&SoaringYes(frame);
   if(Rayquaza)return Error(reference,frame,93,191,267,210)<3&&Error(reference,frame,126,40,274,157)<30;
   if(SkyPillar)return Error(reference,frame,18,181,269,206)<2&&Error(reference,frame,105,50,285,162)<20;
   if(Regigigas)return Error(reference,frame,21,181,169,205)<2&&Error(reference,frame,65,25,335,161)<20;
   if(Regi)return Error(reference,frame,170,54,230,105)<28&&Error(reference,frame,100,20,300,196)<24;
   if(Spiritomb)return Error(reference,frame,18,21,111,45)<3&&Error(reference,frame,125,72,215,175)<24;
   if(CaveOfOrigin)return Error(reference,frame,184,168,216,207)<39&&Error(reference,frame,80,65,320,220)<42&&Error(reference,frame,45,248,347,303)<30;
   if(EonTicket)return Error(reference,frame,140,33,244,55)<3&&Error(reference,frame,86,80,310,177)<36;
   if(Celesteela||Kartana)return Error(reference,frame,0,15,380,105)<19&&Error(reference,frame,150,102,250,213)<23&&Error(reference,frame,25,202,371,235)<12;
   if(Pheromosa)return Error(reference,frame,34,25,360,125)<22&&Error(reference,frame,130,148,270,198)<27&&Error(reference,frame,42,200,350,227)<14;
   if(FirstUB&&Buzzwole)return Error(reference,frame,5,12,388,100)<18&&Error(reference,frame,145,107,239,205)<20&&Error(reference,frame,52,190,350,230)<19;
   if(Buzzwole)return Error(reference,frame,50,175,350,231)<32&&Error(reference,frame,140,35,290,123)<52;
   if(Nihilego)return Error(reference,frame,10,10,390,100)<20&&Error(reference,frame,60,201,340,235)<18&&NihilegoNear(frame,FirstUB);
   if(Xurkitree)return Error(reference,frame,0,12,395,68)<20&&Error(reference,frame,128,83,272,184)<30&&Error(reference,frame,60,192,334,230)<10;
   if(Guzzlord)return Error(reference,frame,0,15,67,183)<18&&Error(reference,frame,315,18,397,182)<18&&Error(reference,frame,55,212,345,237)<15;
   if(Exeggutor)return Error(reference,frame,48,189,94,208)<3&&Error(reference,frame,44,165,165,179)<4&&Error(reference,frame,66,22,190,156)<29;
   if(SpaceWild)return Error(reference,frame,173,137,227,226)<32&&Error(reference,frame,20,8,380,137)<12;
   if(Trail)return Error(reference,frame,160,40,240,100)<32&&Error(reference,frame,166,130,234,162)<22&&Error(reference,frame,73,41,112,114)<22&&Error(reference,frame,30,155,370,230)<18;
   if(Altar)return Error(reference,frame,135,10,265,95)<36&&Error(reference,frame,160,94,240,155)<22&&Error(reference,frame,40,155,370,230)<18;
   if(Tapu)return Error(reference,frame,52,188,172,207)<3&&Error(reference,frame,52,35,348,165)<16;
   if(CaveZygarde)return Error(reference,frame,45,185,169,208)<3&&Error(reference,frame,140,30,260,165)<25;
   if(Pikipek)return Error(reference,frame,175,85,225,180)<14&&Error(reference,frame,45,245,355,470)<3&&Error(reference,frame,10,5,390,222)<22;
   if(Wild)return CtrRoute2.Field(frame);
   if(IslandGift)return Error(reference,frame,22,183,105,202)<2&&Error(reference,frame,120,183,300,203)<3&&Error(reference,frame,8,8,100,155)<38;
   if(Devon)return Error(reference,frame,78,183,192,201)<2&&Error(reference,frame,20,203,258,220)<3;
   if(CellGift)return Error(reference,frame,48,189,86,207)<2&&Error(reference,frame,86,189,213,207)<2;
   if(AlolaReceived){
    // The tower lights show through the Poipole message box.
    if(Error(reference,frame,49,210,172,226)>=(Poipole?4:2)||Error(reference,frame,180,205,325,225)>=4)return false;
    // The two Pikachu gifts share the same text. Avoid the moving trainer in the center.
    if(Species==25)return Error(reference,frame,315,15,385,140)<40;
    return Species!=142||Error(reference,frame,100,40,300,165)<24;
   }
   if(Fossil)return Error(reference,frame,96,24,208,41)<2&&Error(reference,frame,38,44,275,61)<3;
   if(Birch)return Error(reference,frame,18,23,275,44)<3&&Error(reference,frame,83,82,221,161)<32;
   if(LabGift)return Error(reference,frame,38,24,164,41)<3&&Error(reference,frame,38,44,270,61)<4;
   if(Hotel)return Error(reference,frame,39,24,276,61)<4;
   if(Shauna)return Error(reference,frame,39,185,110,204)<4&&Error(reference,frame,120,185,352,220)<4;
   if(Species==280)return Error(reference,frame,39,185,317,221)<3;
   if(Species==625)return Error(reference,frame,39,185,254,221)<3;
   if(Species==208)return Error(reference,frame,39,185,236,221)<4;
   if(AlolaTrade)return Error(reference,frame,48,184,208,226)<4;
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
 internal static bool AlolaDex(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  // The registration animation spans both screens. On the entry page
  // the lower screen changes to the species description and controls.
  int upper=0,lower=0,white=0;
  for(int x=50;x<350;x+=10){
   var a=frame.GetPixel(x,42);
   var b=frame.GetPixel(x,265);
   var c=frame.GetPixel(x,335);
   if(a.B>155&&a.G>95&&a.B>a.R+65)upper++;
   if(b.B>125&&b.G>85&&b.B>b.R+40)lower++;
   if(c.R>220&&c.G>220&&c.B>220)white++;
  }
  int aqua=0;
  for(int y=310;y<=440;y+=10){
   var d=frame.GetPixel(85,y);
   if(d.B>150&&d.G>120&&d.G>d.R+65)aqua++;
  }
  return lower>=14&&(aqua>=10||upper>=12&&white>=12);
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
 internal static bool AlolaBattleMenu(Bitmap frame){
  if(frame.Width!=400||frame.Height!=480)return false;
  var fight=frame.GetPixel(340,325);
  var party=frame.GetPixel(65,310);
  var run=frame.GetPixel(160,452);
  if(run.B<=run.R+60)return false;
  if(fight.R>175&&fight.G<135&&party.G>party.R+40)return true;
  // Ultra games use a pink Fight panel and a lighter party panel.
  var flame=frame.GetPixel(325,385);
  var green=frame.GetPixel(75,302);
  return fight.R>220&&fight.B>210&&fight.G<205&&flame.R>220&&flame.B<140&&green.G>green.R+35;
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
 static bool SoaringYes(Bitmap frame){
  int top=0,bottom=0;
  for(int y=65;y<102;y++)for(int x=267;x<363;x++){
   var a=frame.GetPixel(x,y);var b=frame.GetPixel(x,y+30);
   if(a.R>150&&a.G<70&&a.B<70)top++;
   if(b.R>150&&b.G<70&&b.B<70)bottom++;
  }
  return top>60&&top>bottom;
 }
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
 internal static byte[] Opponent(CtrAutomationRpc rpc,int species,bool hoenn){
  byte[] active=rpc.Read(hoenn?0x8432d80:0x84208c8,16);
  if(BitConverter.ToUInt16(active,0)!=species)return null;
  byte[] raw=rpc.Read(hoenn?0x81feec8:0x81ff744,232);
  if(BitConverter.ToUInt32(raw,0)!=BitConverter.ToUInt32(active,12))return null;
  return raw;
 }
}
internal sealed class CtrStarterResult {
 internal int Species,Frame,MetLevel,Form;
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
   if(scene.AlolaBattle||scene.AlolaReceived||scene.NurseryEgg||scene.AlolaTrade||scene.Bird||scene.Wurmple||scene.NavTutorial||scene.Kecleon||scene.Electrode||scene.Voltorb||scene.MirageRing||scene.Soaring||scene.SkyPillar||scene.Regigigas||scene.Regi||scene.Spiritomb||scene.CaveOfOrigin||scene.EonTicket||scene.Devon||scene.ResortGift||scene.Beldum||scene.Castform||scene.Birch||scene.IslandGift){
    checkpoint=new CtrCheckpoint(user,scene.Game);
    checkpoint.Save(rpc);
    if(scene.Trade?!scene.TradeReady(rpc):scene.PartyGift?!scene.GiftReady(rpc):!scene.WildReady(rpc))throw Stale();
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
 internal uint ResultOwner {get{return Scene.PartnerCap?2039170715u:Scene.Trade?Scene.TradeOwner:Owner;}}
 internal bool Ready(CtrAutomationRpc rpc){return Scene.PartyGift?Scene.GiftReady(rpc)&&partySlot==FreeSlot(rpc):Scene.Trade?Scene.TradeReady(rpc)&&Offered.Matches(PartyReader.CtrGift(Scene.ResultData(rpc))):Scene.Wild?Scene.WildReady(rpc):Empty(rpc);}
 internal IEnumerable<CtrStarterResult> Search(int first,int last,int perfect,int[] min,int[] max,bool shiny,CancellationToken token){
  return SearchFrom(Origin,first,last,perfect,min,max,shiny,token);
 }
 internal IEnumerable<CtrStarterResult> SearchFrom(byte[] source,int first,int last,int perfect,int[] min,int[] max,bool shiny,CancellationToken token){
  foreach(var row in Scene.Rng(source).Search(DateTime.MinValue,0,first,last,Scene.Poipole||Scene.NullGift||Scene.DexioGift||Scene.CellGift||Scene.Magearna||Scene.SurfPikachu||Scene.Legendary||Scene.Cosplay||Scene.IslandGift?3:0,perfect,token,min,max,Scene.FixedIV,Scene.Trade&&!Scene.Six)){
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
   if(button=="CircleUp")rpc.CircleUp();else rpc.Press(button);
   if(steps==0)Wait(100);
   for(int i=0;i<steps;i++){stop.ThrowIfCancellationRequested();rpc.Step();}
  }finally{rpc.Release();}
 }
 CtrStarterResult Receive(){
  var clock=Stopwatch.StartNew();
  bool nickname=false;long checkAt=850;
  while(clock.ElapsedMilliseconds<(plan.Scene.CaveOfOrigin||plan.Scene.FirstUB?90000:plan.Scene.AlolaReceived?35000:20000)){
   stop.ThrowIfCancellationRequested();
   var gift=PartyReader.CtrGift(plan.ResultData(rpc),plan.Scene.GiftEgg);
   if(gift!=null&&(!plan.Scene.Trade||!plan.Offered.Matches(gift))){
    rpc.Pause();
    var confirmed=PartyReader.CtrGift(plan.ResultData(rpc),plan.Scene.GiftEgg);
    if(!gift.Matches(confirmed)||((plan.Scene.Poipole||plan.Scene.NullGift||plan.Scene.Magearna||plan.Scene.SurfPikachu)&&confirmed.Form!=0)||(plan.Scene.PartnerCap&&(confirmed.MetLevel!=21||confirmed.Form!=7))||(plan.Scene.CellGift&&((confirmed.MetLevel!=30&&confirmed.MetLevel!=50)||confirmed.Form!=(plan.Scene.SiteIndex==0?1:0)))||(plan.Scene.DexioGift&&(confirmed.Form!=1||confirmed.MetLevel!=63))||(plan.Scene.AlolaReceived&&!plan.Scene.CellGift&&!plan.Scene.DexioGift&&!plan.Scene.PartnerCap&&confirmed.MetLevel!=(plan.Scene.NullGift?60:plan.Scene.Magearna?50:plan.Scene.Porygon?30:(plan.Scene.Poipole||plan.Scene.AeroGift||plan.Scene.SurfPikachu)?40:15))||(plan.Scene.NurseryEgg&&confirmed.MetLevel!=1)||(plan.Scene.AlolaTrade&&!plan.Scene.ValidExchange(confirmed))||(plan.Scene.SkyPillar&&confirmed.MetLevel!=(plan.Scene.Rayquaza?70:80))||(plan.Scene.CaveOfOrigin&&confirmed.MetLevel!=45)||(plan.Scene.NavTutorial&&confirmed.MetLevel!=5)||(plan.Scene.Kecleon&&confirmed.MetLevel!=(plan.Scene.SiteIndex==4?45:plan.Scene.SiteIndex==3?40:30))||((plan.Scene.Soaring||plan.Scene.Regigigas||plan.Scene.MirageRing||plan.Scene.Corsola||plan.Scene.Spiritomb)&&confirmed.MetLevel!=50)||((plan.Scene.Electrode||plan.Scene.Regi)&&confirmed.MetLevel!=40)||(plan.Scene.Voltorb&&confirmed.MetLevel!=25)||(plan.Scene.Birch&&confirmed.MetLevel!=5)||(plan.Scene.ResortGift&&confirmed.MetLevel!=40)||(plan.Scene.Beldum&&confirmed.MetLevel!=1)||(plan.Scene.Castform&&confirmed.MetLevel!=30)||gift.Species!=plan.Scene.Species||gift.Owner!=plan.ResultOwner)
     throw new InvalidDataException(UI.T("实收结果与当前游戏不符。","Unexpected Pokémon or trainer."));
    return confirmed;
   }
   // Wait for the nickname prompt before sending B.
   if(!plan.Scene.Six&&!plan.Scene.Wild&&!plan.Scene.Trade&&(!plan.Scene.PartyGift||plan.Scene.AlolaReceived)&&!nickname&&clock.ElapsedMilliseconds>=checkAt){
    if(rpc.IsPaused())throw new InvalidOperationException("Azahar");
    using(var stream=new MemoryStream(rpc.Screenshot()))
    using(var frame=new Bitmap(stream)){
     if(plan.Scene.AlolaReceived&&CtrStarterScene.AlolaDex(frame)){
      Tap("B",0);Wait(180);
     }else if(CtrStarterScene.Nickname(frame)){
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
  var phase=plan.Scene.Six||plan.Scene.Wild||plan.Scene.Trade||plan.Scene.PartyGift?null:new CtrTimeline(source,ultra);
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
     using(var frame=new Bitmap(stream))if(plan.Scene.Six?CtrStarterScene.BattleMenu(frame):CtrStarterScene.AlolaBattleMenu(frame))break;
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
     if(plan.Scene.SpaceWild||plan.Scene.FirstUB&&plan.Scene.Buzzwole)Tap("CircleUp",plan.Scene.TapSteps(attempt));else if(plan.Scene.Pikipek)Tap("CircleUp",110);else if(plan.Scene.Wurmple)Tap("LEFT",36);else if(plan.Scene.Route2||plan.Scene.Bird)Tap("UP",9);else Tap("A",plan.Scene.TapSteps(attempt));
     if(plan.Scene.CellGift){
      // Both forms share the next message. Verify it before committing the second input.
      for(int step=0;step<35;step++){stop.ThrowIfCancellationRequested();rpc.Step();}
      using(var stream=new MemoryStream(rpc.Screenshot()))
      using(var frame=new Bitmap(stream))
       if(!plan.Scene.CellBall(frame))throw new InvalidDataException("Zygarde");
      Tap("A",5);
     }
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
