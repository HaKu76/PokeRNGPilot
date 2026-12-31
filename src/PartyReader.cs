using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;

// PokeLua maps, NDS Ironmon Tracker party layout, Citra Tracker party slots.
// Consume only full, checksum-valid Pokémon. Never write back to game memory.
internal sealed class PartyReader {
 readonly string code;
 readonly Dictionary<string,int[]> profiles=new Dictionary<string,int[]>();
 static readonly string[] Blocks="ABCD ABDC ACBD ACDB ADBC ADCB BACD BADC BCAD BCDA BDAC BDCA CABD CADB CBAD CBDA CDAB CDBA DABC DACB DBAC DBCA DCAB DCBA".Split();
 internal PartyReader(string code){
  this.code=code;
  foreach(string line in File.ReadAllLines(Pilot.Resource(@"assets\ironmon\nds.txt"))){
   int i=line.IndexOf(' ');profiles.Add(line.Substring(0,i),Array.ConvertAll(line.Substring(i+1).Split(),int.Parse));
  }
 }
 static uint U32(byte[] b,int i){return BitConverter.ToUInt32(b,i);}
 static int U16(byte[] b,int i){return BitConverter.ToUInt16(b,i);}
 static void Words(byte[] b,int start,int count,uint value){
  for(int i=start;i<start+count;i+=2){
   value=Pilot.NextSeed(value);
   b[i]^=(byte)(value>>16);b[i+1]^=(byte)(value>>24);
  }
 }
 static string Member(byte[] raw,int offset,int gen,bool egg=false){
  int gender;
  return MemberWithGender(raw,offset,gen,egg,out gender);
 }
 static bool DecodeStored(byte[] b,bool ctr,int size){
  int tail=8+4*size;
  uint key=U32(b,0);
  int checksum=U16(b,6);
  if(key==0&&checksum==0)return false;
  Words(b,8,4*size,ctr?key:(uint)checksum);
  int sum=0;
  for(int i=8;i<tail;i+=2)sum+=U16(b,i);
  if((sum&65535)!=checksum)return false;
  return true;
 }
 static int CareSpecies(byte[] source,int offset,int gen){
  int size=gen<=5?32:56;
  var data=new byte[8+4*size];
  if(offset<0||offset>source.Length-data.Length)return 0;
  Buffer.BlockCopy(source,offset,data,0,data.Length);
  if(!DecodeStored(data,gen>=6,size))return 0;
  string layout=Blocks[((U32(data,0)>>13)&31)%24];
  int id=U16(data,8+size*layout.IndexOf('A'));
  if((U32(data,8+size*layout.IndexOf('B')+(gen<=5?16:52))&0x40000000)!=0)return 0;
  return id>(gen==4?493:gen==5?649:gen==6?721:807)?0:id;
 }
 static string MemberWithGender(byte[] raw,int offset,int gen,bool egg,out int gender){
  gender=255;
  bool ctr=gen>5;
  int size=ctr?56:32,tail=8+4*size,length=tail+(ctr?22:20);
  if(offset<0||offset>raw.Length-length)return "-";
  var b=new byte[length];Buffer.BlockCopy(raw,offset,b,0,length);
  if(!DecodeStored(b,ctr,size))return "-";
  uint key=U32(b,0);
  Words(b,tail,length-tail,key);
  string layout=Blocks[((key>>13)&31)%24];
  int a=8+size*layout.IndexOf('A'),m=8+size*layout.IndexOf('B'),d=8+size*layout.IndexOf('D');
  int species=U16(b,a),level=b[tail+4],hpAt=tail+(ctr?8:6);
  uint iv=U32(b,m+(ctr?52:16));
  if(((iv&0x40000000)!=0)!=egg||species<1||species>(gen==4?493:gen==5?649:gen==6?721:807)||level<1||level>100)return "-";
  uint pid=ctr?U32(b,a+16):key;
  int hp=U16(b,hpAt),max=U16(b,hpAt+2);
  if(max==0||max>1024||hp>max)return "-";
  int moves=m+(ctr?26:0),nature=ctr?b[a+20]:gen==5?b[m+25]:(int)(pid%25);
  int ev=a+(ctr?22:16);
  int friendship=b[a+12];
  if(ctr){
   int sex=(b[a+21]>>1)&3;
   gender=sex==0?0:sex==1?254:255;
   int c=8+size*layout.IndexOf('C');
   int handler=b[c+0x1b];
   friendship=handler==0?b[d+0x1a]:handler==1?b[c+0x2a]:-1;
  }
  var row=new long[]{species,pid,level,iv&0x3fffffff,max,U16(b,hpAt+4),U16(b,hpAt+6),U16(b,hpAt+10),U16(b,hpAt+12),U16(b,hpAt+8),
   hp,b[a+(ctr?12:13)],0,0,0,0,0,0,0,0,U16(b,a+2),ctr?b[a+35]:b[d+26],nature,b[ev],b[ev+1],b[ev+2],b[ev+4],b[ev+5],b[ev+3],U32(b,a+4),friendship,U32(b,a+8)};
  for(int i=0;i<4;i++){row[12+2*i]=U16(b,moves+2*i);row[13+2*i]=b[moves+8+i];}
  string result=String.Join(" ",row);
  return ctr?result+" "+b[tail]+" "+(b[a+21]>>3):result;
 }
 internal static bool CubeFrame(string[] data){
  // Optional sections stay in wire order. A missing wallet or bag must
  // not prevent an independent daycare sample from reaching the panel.
  if(data.Length<10||data.Length>17)return false;
  int pos=10;
  if(pos<data.Length&&data[pos].StartsWith("stats "))pos++;
  if(pos<data.Length&&data[pos].StartsWith("stones "))pos++;
  if(pos<data.Length&&data[pos].StartsWith("care "))pos++;
  if(pos<data.Length&&data[pos].StartsWith("location "))pos++;
  if(pos<data.Length&&data[pos].StartsWith("cube-roster ")&&data[pos].Substring(12).Split('|').Length==5)pos++;
  if(pos<data.Length&&data[pos].StartsWith("cube-field ")&&data[pos].Substring(11).Split('|').Length==4){
   pos++;
   if(pos<data.Length&&data[pos].StartsWith("cube-battle ")){
    var fields=data[pos].Split(' ');
    if(fields.Length==4||fields.Length==5&&fields[2]=="4")pos++;
   }
  }
  return pos==data.Length;
 }
 internal static string[] Empty(){
  return new[]{"","","-","-","-","-","-","-","-","-1 -1"};
 }
 static int Pointer(byte[] bytes,int address){
  int at=address-0x2000000;
  if(at<0||at>bytes.Length-4)return -1;
  uint value=U32(bytes,at);
  return value>=0x2000000&&value<0x2400000?(int)value-0x2000000:-1;
 }
 internal int SeedAddress(bool original){
  int[] profile;
  return profiles.TryGetValue(code+(original?"*":""),out profile)?profile[5]-0x2000000:-1;
 }
 // An egg occupies a slot even when Member() omits it from the normal panel.
 internal int PartyCount4(byte[] bytes){
  if(bytes==null||bytes.Length<0x400000)return -1;
  int[] profile;
  bool original=(code=="ADAJ"||code=="APAJ")&&(bytes[0x3ffe6c]&15)==12;
  if(!profiles.TryGetValue(code+(original?"*":""),out profile)||profile[0]==0)return -1;
  int block=Pointer(bytes,profile[0]),party=block+profile[1];
  if(block<0||party<4||party>bytes.Length-6*236)return -1;
  return bytes[party-4]<=6?bytes[party-4]:-1;
 }
 // Primo uses the same final text for all three eggs. Check the active
 // ScriptContext, not just a flag which remains set after an earlier gift.
 internal int PrimoEgg4(byte[] bytes){
  int[] p;
  if(bytes==null||bytes.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return 0;
  int player=Pointer(bytes,p[3]);
  if(player<0||player+p[4]+0x11c4>bytes.Length||U32(bytes,player+p[4]+0x11c0)!=158)return 0;
  int found=0;
  for(int ctx=0;ctx<=bytes.Length-12;ctx+=4){
   if(bytes[ctx+1]!=2||U32(bytes,ctx)!=0x200)continue;
   uint callback=U32(bytes,ctx+4);
   if(callback<0x02000000||callback>=0x02400000)continue;
   int at=(int)U32(bytes,ctx+8)-0x02000000-7;
   if(at<0||at>bytes.Length-24||U16(bytes,at)!=0x1e)continue;
   // SetFlag, NPCMsg 18, buffer species, GiveEgg. Both operands must
   // name the same species as the flag for the current gift.
   int flag=U16(bytes,at+2);
   int dex=flag==0x159?179:flag==0x15a?194:flag==0x15b?218:0;
   if(dex==0||U32(bytes,at+4)!=0xbe12002d||U32(bytes,at+8)!=0x00ca0000||
      bytes[at+12]!=1||U16(bytes,at+13)!=dex||bytes[at+15]!=0||U32(bytes,at+16)!=0x008a0000||
      U16(bytes,at+20)!=dex||U16(bytes,at+22)!=14)continue;
   if(found!=0)return 0;
   found=dex;
  }
  return found;
 }
 // Offsets from the trainer ID to the current map and SpecialEncounter.roamers.
 // The first three releases are Moltres, Zapdos, Articuno. Route rejection
 // consumes another draw, so the later two offsets are conditional.
 internal bool BirdSequenceReady(byte[] ram,uint dex,uint seed){
  return BirdExtraAdvances(ram,dex,seed)==0;
 }
 // Negative means the initial release cannot be verified.
 internal int BirdExtraAdvances(byte[] ram,uint dex,uint seed){
  if(dex<144||dex>146||PlatinumMap(ram)!=82)return -1;
  int[] p=profiles[code];
  int start=Pointer(ram,p[3])+p[4]-0x78;
  if(start<0||start>ram.Length-0x8072)return -1;
  if((ram[start+0xfec+153/8]&(1<<(153%8)))!=0)return -1;
  for(int slot=3;slot<=5;slot++)if(ram[start+0x7ff4+20*slot+18]!=0)return -1;
  int extra=0;
  for(int slot=3;slot<149-(int)dex;slot++){
   for(int i=0;i<4;i++)seed=unchecked(seed*0x41c64e6du+0x6073u);
   for(;;){
    seed=unchecked(seed*0x41c64e6du+0x6073u);
    int next=(int)(seed>>16)/(65535/SinnohRoamerMaps.Length+1);
    if(next!=ram[start+0x806c+slot]&&SinnohRoamerMaps[next]!=U32(ram,start+0x7ff0))break;
    if(++extra>64)return -1;
   }
  }
  return extra;
 }
 internal string JohtoRoamer(byte[] ram,uint dex){
  bool eon=dex==380||dex==381;
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p)||!eon&&dex!=243&&dex!=244)return null;
  if(eon&&dex!=(code.StartsWith("IPK")?380:381))return null;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x6918||U32(ram,save+0x1244)!=(eon?54:217))return null;
  int at=save+(dex==243?0x68c4:dex==244?0x68d8:dex==380?0x68ec:0x6900);
  int level=eon?35:40;
  if(ram[at+18]==0)return "-";
  if(ram[at+18]!=1||U16(ram,at+12)!=dex||ram[at+16]!=level||U32(ram,at+4)>=0x40000000)return null;
  return dex+" "+U32(ram,at+8)+" "+level+" "+U32(ram,at+4);
 }
 internal bool TowerReleaseReady(byte[] ram){
  if(JohtoRoamer(ram,243)!="-"||JohtoRoamer(ram,244)!="-"||!JohtoPosition(ram,217,21,17,2))return false;
  int save=Pointer(ram,profiles[code][3]);
  for(int f=0x1c9;f<=0x1cb;f++)if((ram[save+0x10d4+f/8]&(1<<(f%8)))!=0)return false;
  return U16(ram,save+0xdf4+2*0xa1)==0;
 }
 internal int TowerExtraAdvances(byte[] ram,uint dex,uint seed){
  if(!TowerReleaseReady(ram))return -1;
  if(dex==243)return 0;
  int save=Pointer(ram,profiles[code][3]);
  // Raikou consumes four draws, then rejects its current and previous player routes.
  for(int i=0;i<4;i++)seed=unchecked(seed*0x41c64e6du+0x6073u);
  for(int extra=0;extra<16;extra++){
   seed=unchecked(seed*0x41c64e6du+0x6073u);
   uint route=(seed>>16)%16;
   if(route!=ram[save+0x6914]&&route+33!=U32(ram,save+0x68c0))return extra;
  }
  return -1;
 }
 internal string SinnohRoamer(byte[] ram,uint dex){
  bool bird=dex>=144&&dex<=146;
  if((!bird&&dex!=481&&dex!=488)||ram==null||ram.Length!=0x400000)return null;
  bool pt=code=="CPUJ"||code=="CPUE";
  if(bird&&!pt)return null;
  if(!pt&&code!="ADAJ"&&code!="APAJ"&&code!="ADAE"&&code!="APAE")return null;
  bool original=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
  int[] p;
  if(!profiles.TryGetValue(code+(original?"*":""),out p))return null;
  int save=Pointer(ram,p[3]);
  if(save<0)return null;
  int trainer=save+p[4],at=trainer+(pt?0x7f7c:0x732c)+20*(bird?149-(int)dex:dex==488?1:0);
  if(at>ram.Length-20||U32(ram,trainer+(pt?0x1208:0x11c4))!=(bird?82u:dex==481?313u:261u))return null;
  if(ram[at+18]==0)return "-";
  if(ram[at+18]!=1||U16(ram,at+12)!=dex||ram[at+16]!=(bird?60:50)||U32(ram,at+4)>=0x40000000)return null;
  return dex+" "+U32(ram,at+8)+" "+ram[at+16]+" "+U32(ram,at+4);
 }
 internal bool ManaphyPending4(byte[] ram){
  if(ram==null||ram.Length!=0x400000)return false;
  bool pt=code=="CPUJ"||code=="CPUE";
  bool johto=code.StartsWith("IP");
  if(!pt&&!johto&&code!="ADAJ"&&code!="APAJ"&&code!="ADAE"&&code!="APAE")return false;
  bool original=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
  int[] p;
  if(!profiles.TryGetValue(code+(original?"*":""),out p))return false;
  int save=Pointer(ram,p[3]);
  if(save<0)return false;
  // Diamond/Pearl store eleven active flags before the eight gift records.
  int first=save+p[4]+(johto?0x9e3c-0x74:pt?0xb5c0-0x78:0xa7fc-0x74);
  if(first<0||first>ram.Length-8*260)return false;
  for(int i=0;i<8;i++){
   int kind=U16(ram,first+260*i);
   if(kind!=0)return kind==7;
  }
  return false;
 }
 internal int PlatinumMap(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||(code!="CPUJ"&&code!="CPUE")||!profiles.TryGetValue(code,out p))return -1;
  int save=Pointer(ram,p[3]);
  // Platinum trainer ID at 0x78, current location at 0x1280.
  int map=save+p[4]+(0x1280-0x78);
  return save>=0&&map>=0&&map<=ram.Length-4?(int)U32(ram,map):-1;
 }
 internal int PlatinumRuinsState(byte[] ram,int map){
  if(map<588||map>592||(map&1)!=0||PlatinumMap(ram)!=map)return -1;
  var p=profiles[code];
  int start=Pointer(ram,p[3])+p[4]-0x78;
  // Iron, Iceberg and Rock Peak use consecutive variables 0x4069..0x406B.
  return U16(ram,start+0xdac+2*(0x69+(map-588)/2));
 }
 internal bool PlatinumRiftUsed(byte[] ram,int map){
  if((map!=584&&map!=585)||PlatinumMap(ram)!=map)return false;
  var p=profiles[code];
  int start=Pointer(ram,p[3])+p[4]-0x78;
  int index=map-584;
  // Spear Pillar scripts check both the encounter state and capture flag.
  return U16(ram,start+0xdac+2*(196+index))>=1||(ram[start+0xfec+26]&(1<<index))!=0;
 }
 // Goldenrod, Bill's house. The script sets flag 0x95 after giving Eevee.
 internal bool ReadyForJohtoGift(byte[] ram,uint species){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return false;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x1248||PartyCount4(ram)>=6)return false;
  int flags=save+0x10d4;
  uint map=U32(ram,save+0x1244);
   // The offer dialogue is only reached with all 540 PC slots empty.
   if(species==72)return map==236&&PartyCount4(ram)==1;
   // Steven enters stage 3 before the stone choice. The final dialogue names the species.
   if(species==252||species==255||species==258)
    return map==402&&U16(ram,save+0xdf4+2*0x130)==3&&(ram[flags+0x177/8]&0x80)==0;
   // Oak hides just the chosen ball before the shared final dialogue.
   if(species==1||species==4||species==7){
    int hidden=(ram[flags+0x2fe/8]>>6)|((ram[flags+0x300/8]&1)<<2);
    return map==505&&U16(ram,save+0xdf4+2*0x131)==2&&hidden==(species==1?1:species==7?2:4);
   }
   // Pewter Museum: VAR_407F stores the pending species until GiveMon.
   if(map==471&&species!=147&&species!=236)return species!=0&&U16(ram,save+0xdf4+2*0x7f)==species;
  if(species==236)return map==252&&(ram[flags+0x10c/8]&0x30)==0x20;
  // Shrine: TM59 received, neither receipt flag set. Quiz outcome affects moves only.
  return species==147&&map==288&&(ram[flags+0xda/8]&0x34)==4;
 }
 internal bool BillReady4(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return false;
  int save=Pointer(ram,p[3]);
  return save>=0&&save<=ram.Length-0x1248&&U32(ram,save+0x1244)==203&&
   (ram[save+0x10+0x10c4+0x95/8]&(1<<(0x95%8)))==0;
 }
 internal bool DeclinedAide4(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return false;
  int save=Pointer(ram,p[3]);
  const int flags=0x10+0x10c4;
  return save>=0&&save<=ram.Length-0x1248&&U32(ram,save+0x1244)==157&&
   (ram[save+flags+0x6f/8]&128)!=0&&(ram[save+flags+0x70/8]&1)==0;
 }
 // Goldenrod and Celadon. All prizes at a counter share the same handover text.
 // Read variable 0x4002 only while the active script is about to give it.
 internal int GameCornerPrize4(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return 0;
  int save=Pointer(ram,p[3]);
  bool jp=code.EndsWith("J");
  if(save<0||save>ram.Length-0x1248)return 0;
  uint map=U32(ram,save+0x1244);
  bool celadon=map==382;
  if(!celadon&&map!=(jp?183u:536u))return 0;
  int dex=U16(ram,save+0x10+0xde4+4);
  if(celadon?dex!=122&&dex!=133&&dex!=137:dex!=63&&dex!=147&&dex!=(code.StartsWith("IPK")?23:27))return 0;
  int found=0;
  for(int ctx=0;ctx<=ram.Length-12;ctx+=4){
   if(ram[ctx+1]!=2||U32(ram,ctx)!=0x20200)continue;
   uint callback=U32(ram,ctx+4);
   if(callback<0x02000000||callback>=0x02400000)continue;
   int at=(int)U32(ram,ctx+8)-0x02000000;
   // NPCMsg, PlaySE, GiveMon(VAR_4002, level 15).
   if(at<3||at>ram.Length-18||U16(ram,at-3)!=0x2d||ram[at-1]!=(celadon?13:jp?11:4)||
      U32(ram,at)!=0x06430049||U32(ram,at+4)!=0x40020089||U32(ram,at+8)!=15||
      U32(ram,at+12)!=0||U16(ram,at+16)!=0x800c)continue;
   if(found!=0)return 0;
   found=dex;
  }
  return found;
 }
 // Violet Mart. Both conversations suspend at the Yes/No command. The
 // second one includes the player's name so matching a fixed line fails.
 internal int AidePrompt4(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return 0;
  int player=Pointer(ram,p[3]);
  if(player<0||player+p[4]+0x11c4>ram.Length||U32(ram,player+p[4]+0x11c0)!=157)return 0;
  int found=0;
  for(int ctx=0;ctx<=ram.Length-0x80;ctx+=4){
   if(ram[ctx+1]!=2)continue;
   uint state=U32(ram,ctx);
   if(state!=0x200&&state!=0x10200)continue;
   uint callback=U32(ram,ctx+4),pc=U32(ram,ctx+8),start=U32(ram,ctx+0x7c);
   bool repeat=state==0x10200;
   if(callback<0x02000000||callback>=0x02400000||start<0x02000000||pc>0x023ffffa||
      pc!=start+(repeat?0x122u:0x6eu))continue;
   int at=(int)pc-0x02000000-13;
   if(U32(ram,at)!=0x840000be||ram[at+4]!=0||U16(ram,at+5)!=(repeat?0x0a09:0x0302)||
      U32(ram,at+7)!=0x02ec02ea||U32(ram,at+11)!=0x02eb800c||U32(ram,at+15)!=0x800c0011)continue;
   if(found!=0)return 0;
   found=repeat?2:1;
  }
  return found;
 }
 internal bool InNewBarkTown(byte[] ram){
  int[] profile;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out profile))return false;
  int save=Pointer(ram,profile[3]);
  return save>=0&&save<=ram.Length-0x1248&&U32(ram,save+0x1244)==60;
 }
 // The camera doesn't move when turning in place or opening the X menu.
 // Locate the live FieldSystem through its SaveData and Location pointers.
 // The saved facing direction stays unchanged until the next save.
 internal bool FacingJohtoMachine(byte[] ram){
  return JohtoPosition(ram,61,8,5,0);
 }
 internal bool ReadyForSurfBattle(byte[] ram,uint species){
  if(species!=130&&species!=131)return false;
  bool lapras=species==131;
  int map=lapras?154:88;
  int cx=lapras?18:525,cz=lapras?88:71,radius=lapras?3:2;
  const int start=0x02000000;
  int[] profile;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out profile))return false;
  int field=Pointer(ram,profile[3]+0x1f30);
  if(field<0||field>ram.Length-0x44)return false;
  int avatar=Pointer(ram,start+field+0x40);
  if(avatar<0||avatar>ram.Length-0x34)return false;
  int player=Pointer(ram,start+avatar+0x30);
  if(player<0||player>ram.Length-0x80)return false;
  int x=(int)U32(ram,player+0x64),z=(int)U32(ram,player+0x6c),dir=(int)U32(ram,player+0x28);
  if(x<cx-radius||x>cx+radius||z<cz-radius||z>cz+radius||dir<0||dir>3||!JohtoPosition(ram,map,x,z,dir))return false;
  if(dir<2)z+=dir==0?-1:1;
  else x+=dir==2?-1:1;
  // T29 and D25R0103 use moving event 3. Check the live object,
  // including its previous tile, rather than the spawn point in the save.
  for(int obj=player+4;obj<=Math.Min(player+0x3000,ram.Length-0x80);obj+=4){
   if(U32(ram,obj+0x10)!=(lapras?0x186:0xed)||U32(ram,obj+8)!=3||U32(ram,obj+12)!=map||
      U32(ram,obj+0x1c)!=(lapras?0x30a:0x1e3)||(U32(ram,obj)&1)==0)continue;
   return U32(ram,obj+0x58)==x&&U32(ram,obj+0x60)==z&&
          U32(ram,obj+0x64)==x&&U32(ram,obj+0x6c)==z&&
          U32(ram,obj+0x68)==U32(ram,player+0x68);
  }
  return false;
 }
 // The final Sinjoh line is identical for all three choices. D51R0201 keeps
 // the chosen species in 4009 and clears 4104 when the player confirms.
 internal int SinjohChoice(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return 0;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x1248||U32(ram,save+0x1244)!=522)return 0;
  int vars=save+0xdf4,scene=U16(ram,vars+2*0xfb);
  if((scene!=9&&scene!=14)||U16(ram,vars+2*0x104)!=0)return 0;
  int dex=U16(ram,vars+2*9);
  return dex==483||dex==484||dex==487?dex:0;
 }
 internal bool OnSnorlaxRoute(byte[] ram){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return false;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x1248||U32(ram,save+0x1244)!=19)return false;
  int flags=save+0x10d4;
  return (ram[flags+0x118/8]&0x81)==0x81&&(ram[flags+0x261/8]&2)==0;
 }
 internal bool InPewterEvent(byte[] ram,uint species){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!profiles.TryGetValue(code,out p))return false;
  if(!(species==380&&code.StartsWith("IPG")||species==381&&code.StartsWith("IPK")))return false;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x1248||U32(ram,save+0x1244)!=51)return false;
  // T03_010 calls ScrCmd_546(0) before the cry. The sprite alone is insufficient.
  int hidden=species==380?0x312:0x30d;
  return U16(ram,save+0xdf4+2*0x43)==0x6f2&&(ram[save+0x10d4+hidden/8]&(1<<(hidden%8)))==0;
 }
 internal bool AtJohtoTowerOrIsland(byte[] ram,uint species){
  int[] p;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out p))return false;
  int save=Pointer(ram,p[3]);
  if(save<0||save>ram.Length-0x1248)return false;
  uint map=U32(ram,save+0x1244);
  if(species==249||species==250){
   int flags=save+0x10d4;
   int mask=species==249?8:4;
   return map==(species==249?244u:340u)&&(ram[flags+0x242/8]&mask)==0
    &&(ram[flags+0x116/8]&(species==249?128:64))==0;
  }
  return species==382&&map==525||species==383&&map==524||species==384&&map==526;
 }
 internal bool ReadyForJohtoLegend(byte[] ram,uint species){
  int map,x,z,hidden,caught;
  switch(species){
   case 144:map=456;x=27;z=23;hidden=0x306;caught=0x16c;break;
   case 145:map=18;x=1419;z=185;hidden=0x297;caught=0x14a;break;
   case 146:map=462;x=10;z=10;hidden=0x307;caught=0x16d;break;
   case 245:map=29;x=1421;z=38;hidden=0x2a1;caught=0x175;break;
   case 150:map=451;x=56;z=25;hidden=0x305;caught=0x16b;break;
   default:return false;
  }
  if(!JohtoPosition(ram,map,x,z,0))return false;
  int flags=Pointer(ram,profiles[code][3])+0x10d4;
  return (ram[flags+hidden/8]&(1<<(hidden%8)))==0&&(ram[flags+caught/8]&(1<<(caught%8)))==0;
 }
 internal bool ReadyForElectrode(byte[] ram){
  // D35R0103: left bank, three separate removal flags.
  for(int i=0;i<3;i++){
   if(!JohtoPosition(ram,248,20,12+2*i,3))continue;
   int flags=Pointer(ram,profiles[code][3])+0x10d4;
   int removed=0xcb+i,hidden=0x1f5+i;
   return (ram[flags+(removed>>3)]&(1<<(removed&7)))==0&&
          (ram[flags+(hidden>>3)]&(1<<(hidden&7)))==0;
  }
  return false;
 }
 internal bool ReadyForTrap(byte[] ram,uint species){
  // B1F, first Koffing, Voltorb and Geodude events in D35R0102.
  int index=species==109?0:species==100?1:species==74?2:-1;
  if(index<0||!JohtoPosition(ram,247,index==0?12:index==1?13:15,index==0?18:17,0))return false;
  int save=Pointer(ram,profiles[code][3]);
  return U16(ram,save+0xdf4+2*(0xb2+index))==0;
 }
 internal bool JohtoPosition(byte[] ram,int map,int x,int y,int facing){
  const int start=0x02000000;
  int[] profile;
  if(ram==null||ram.Length!=0x400000||!code.StartsWith("IP")||!profiles.TryGetValue(code,out profile))return false;
  int save=Pointer(ram,profile[3]),location=save+0x1244;
  if(save<0||location>ram.Length-4||U32(ram,location)!=map)return false;
  // sFieldSysPtr in all supported HGSS revisions. Also check both
  // references to this save before following the avatar pointer.
  int field=Pointer(ram,profile[3]+0x1f30);
  if(field<0||field>ram.Length-0x70||U32(ram,field+12)!=start+save||
     U32(ram,field+0x20)!=start+location||U32(ram,field+0x10)!=0||U32(ram,field+0x6c)==0)return false;
  int manager=Pointer(ram,start+field),avatar=Pointer(ram,start+field+0x40);
  if(manager<0||manager>ram.Length-12||U32(ram,manager+8)!=0||avatar<0||avatar>ram.Length-0x34)return false;
  int player=Pointer(ram,start+avatar+0x30);
  return player>=0&&player<=ram.Length-0x70&&U32(ram,player+8)==0xff&&
   U32(ram,player+0x64)==x&&U32(ram,player+0x6c)==y&&
   U32(ram,player+0x28)==facing&&U32(ram,player+0x2c)==facing;
 }
 // HGSS builds three consecutive full Pokémon in the machine before the
 // player's choice. Locate them by their PIDs, never by a locale-specific
 // heap address. Member checks the checksum on a copy of each record.
 internal static string[] JohtoStarters(byte[] ram,uint seed,uint trainer){
  const int stride=236;
  var pids=new uint[3];
  for(int i=0;i<3;i++){
   uint low=Pilot.NextSeed(seed),high=Pilot.NextSeed(low);
   pids[i]=(low>>16)|(high&0xffff0000u);
   seed=Pilot.NextSeed(Pilot.NextSeed(high));
  }
  for(int pos=0;pos<=ram.Length-3*stride;pos+=4){
   if(ram[pos]!=(byte)pids[0]||U32(ram,pos)!=pids[0]||
      U32(ram,pos+stride)!=pids[1]||U32(ram,pos+2*stride)!=pids[2])continue;
   var mons=new string[3];
   for(int i=0;i<3;i++){
    mons[i]=Member(ram,pos+i*stride,4);
    var values=mons[i].Split();
    if(values.Length<30||values[0]!=(152+3*i).ToString()||values[2]!="5"||values[29]!=trainer.ToString())break;
    if(i==2)return mons;
   }
  }
  return null;
 }
 internal bool FacingMushroom5(byte[] ram,int level){
  int[] profile;
  if(!(code.StartsWith("IRB")||code.StartsWith("IRA"))||!profiles.TryGetValue(code,out profile))return false;
  int team=profile[1]-0x2000000;
  if(team<0||team+0x21000>ram.Length||U16(ram,team+0x1af58)!=(level==20?331:355))return false;
  // Use the live player object. The saved entrance coordinates do not follow steps.
  for(int at=team+0x1d000;at<team+0x21000;at+=4){
   if(U32(ram,at+8)!=255||U32(ram,at+12)!=1||U16(ram,at+24)!=0||U32(ram,at+44)!=uint.MaxValue)continue;
   int x=U16(ram,at+60),y=U16(ram,at+64);
   if(level==20&&(x==113&&y==372||x==104&&y==377)||
      level==30&&(x==435&&y==116||x==430&&y==115)||
      level==40&&(x==469&&y==105||x==463&&y==101))return true;
  }
  return false;
 }
 internal int PartyCount5(byte[] bytes){
  int[] profile;
  if(!profiles.TryGetValue(code,out profile)||profile[0]!=0)return -1;
  int at=profile[1]-0x2000000-4;
  return at>=0&&at<bytes.Length&&bytes[at]<=6?bytes[at]:-1;
 }
 // PokeLua stores MT at +4 in DPPt/HGSS and below the PID stream in BW/B2W2.
 // Accept a start only if the first two MT words match the same candidate.
 static uint InitWord(uint value,uint index){
  return unchecked(1812433253u*(value^(value>>30))+index);
 }
 internal static bool InitialMt4(ulong header){
  return (uint)(header>>32)==InitWord((uint)header,1);
 }
 static uint Twist(uint x,uint y,uint other){
  return other^(((x&0x80000000u)|(y&0x7fffffffu))>>1)^((y&1)!=0?0x9908b0dfu:0u);
 }
 static bool MatchMt(uint start,uint first,uint second){
  uint one=InitWord(start,1);
  if(start==first&&one==second)return true;
  uint two=InitWord(one,2),word=two;
  for(uint n=3;n<=397;n++)word=InitWord(word,n);
  return Twist(start,one,word)==first&&Twist(one,two,InitWord(word,398))==second;
 }
 internal bool InitialSeed(byte[] bytes,out ulong initial,out int advances){
  initial=0;advances=0;
  int address=SeedAddress((code=="ADAJ"||code=="APAJ")&&(bytes[0x3ffe6c]&15)==12);
  if(address<0)return false;
  bool five=code.StartsWith("IR");
  int mt=address+(five?(code.StartsWith("IRB")||code.StartsWith("IRA")?-0xed0:-0xef0):4);
  uint first=U32(bytes,mt),second=U32(bytes,mt+4);
  if(first==0&&second==0)return false;
  ulong candidate=five?BitConverter.ToUInt64(bytes,address):U32(bytes,address);
  // PokéFinder BWRNGR / PokeRNGR. Callers polling live frames cache this lookup.
  for(int i=0;i<=8192;i++){
   if(MatchMt(five?(uint)(candidate>>32):(uint)candidate,first,second)){
    initial=candidate;advances=i;return true;
   }
   unchecked{
    candidate=five?candidate*0xdedcedae9638806dUL+0x9b1ae6e9a384e6f9UL:(uint)candidate*0xeeb9eb65u+0x0a3561a1u;
   }
  }
  return false;
 }
 internal string[] Nds(byte[] bytes,bool eggs=false){
  var data=Empty();
  int[] p;
  bool dp=code=="ADAJ"||code=="APAJ";
  if(!profiles.TryGetValue(code+(dp&&(bytes[0x3ffe6c]&15)==12?"*":""),out p))return data;
  int gen=p[0]==0?5:4;
  int baseAddr=gen==4?Pointer(bytes,p[0]):0;
  int idAddr=gen==4?Pointer(bytes,p[3]):0;
  int party=gen==4?baseAddr+p[1]:p[1]-0x2000000;
  int foe=gen==4?baseAddr+p[2]:p[2]-0x2000000;
  int trainer=gen==4?idAddr+p[4]:p[4]-0x2000000;
  int seed=p[5]-0x2000000;
  data[0]=gen==4?U32(bytes,seed).ToString("X8"):BitConverter.ToUInt64(bytes,seed).ToString("X16");
  if(baseAddr<0||party<4||party>bytes.Length-6*236)return data;
  if(idAddr>=0&&trainer>=0&&trainer<=bytes.Length-4)data[1]=U32(bytes,trainer).ToString();
  int count=bytes[party-4];
  if(count>6||count==0)return data;
  for(int i=0;i<count;i++)data[2+i]=Member(bytes,party+i*(gen==4?236:220),gen,eggs);
  data[8]=Member(bytes,foe,gen);
  int badgeOffset=gen==4?(code.StartsWith("IP")?-26:code.StartsWith("CPU")?-30:-26):
   (code.StartsWith("IRB")||code.StartsWith("IRA")?0x83fc:0x82fc);
  if(party+badgeOffset<0||party+badgeOffset>=bytes.Length)return data;
  int badgeBits=bytes[party+badgeOffset];
  // HGSS playerBase A8, Johto 8E, Kanto 93 (ndstracker MemoryAddresses).
  if(code.StartsWith("IP"))badgeBits|=bytes[party-21]<<8;
  data[9]="-1 "+badgeBits;
  return data;
 }
 // Keep battle-only fields out of the snapshots used for RNG verification.
 static string Condition(byte[] ram,int addr){
  // Append form after status, leaving stage offsets and RNG snapshots unchanged.
  var b=new byte[136];
  Buffer.BlockCopy(ram,addr,b,0,136);
  Words(b,8,128,(uint)U16(b,6));
  int block=Blocks[((U32(b,0)>>13)&31)%24].IndexOf('B');
  int form=b[8+32*block+24]>>3;
  return ((ram[addr+136]^(int)(Pilot.NextSeed(U32(ram,addr))>>16))&255)+" "+form;
 }
 // ndstracker Program.scanForHealingItems. Positive amounts are HP,
 // negative amounts are eighths of max HP. Zero is a non-HP medicine.
 static int Medicine(int id){
  switch(id){
   case 23:case 24:return -8;
   case 158:return -2;
   case 159:case 160:case 161:case 162:case 163:case 208:return -1;
   case 25:case 35:return 200;
   case 33:return 100;
   case 32:return 80;
   case 31:return 60;
   case 26:case 30:case 34:return 50;
   case 17:case 43:case 134:case 504:return 20;
   case 155:return 10;
   case 18:case 19:case 20:case 21:case 22:case 27:case 36:case 42:case 54:
   case 38:case 39:case 40:case 41:case 149:case 150:case 151:case 152:
   case 153:case 154:case 156:case 157:case 219:case 591:return 0;
   default:return int.MinValue;
  }
 }
 static string MedicineRows(byte[] ram,int start,bool four){
  int capacity=four?40:48;
  if(start<0||start>ram.Length-4*(capacity+64))return null;
  var items=new List<string>();
  var seen=new HashSet<int>();
  for(int pocket=0;pocket<2;pocket++){
   int at=start+pocket*capacity*4;
   for(int i=0;i<(pocket==0?capacity:64);i++,at+=4){
    int id=U16(ram,at),count=U16(ram,at+2);
    if(id==0)break;
    if(id>(four?536:638)||count<1||count>999||!seen.Add(id))return null;
    int amount=Medicine(id);
    if(amount!=int.MinValue)items.Add(id+" "+count+" "+amount);
   }
  }
  return items.Count==0?" 0":" "+items.Count+" "+String.Join(" ",items);
 }
 // Ordinary items precede key items, TMs/HMs and (Gen IV only) mail.
 // The low six bits match the GBA order. Shiny, Dusk and Dawn use bits 6-8.
 static int EvolutionStones(byte[] ram,int medicineAt,bool four,bool hg){
  int capacity=four?165:310;
  int at=medicineAt-4*(capacity+(four?50+(hg?101:100)+12:83+109));
  if(at<0||at>ram.Length-capacity*4)return 0;
  int mask=0;
  for(int i=0;i<capacity;i++,at+=4){
   int id=U16(ram,at),count=U16(ram,at+2);
   if(id==0)break;
   if(id>(four?536:638)||count<1||count>999)return 0;
   if(id>=80&&id<=85)mask|=1<<(id-80);
   if(id>=107&&id<=109)mask|=1<<(id-101);
  }
  return mask;
 }
 // First party member and game records are in the same Gen IV save block.
 // PKHeX SaveBlockAccessor5BW/B2W2, PlayerData5, Misc5 and Zukan5.
 // Party member 1 starts eight bytes into block 26. Count species, not forms.
 // SaveBlockAccessor5BW/B2W2 block 38, PKHeX Record5 and RecordList_5.
 internal sealed class RecordField5 {
  internal readonly int id;
  internal readonly string name;
  readonly string zh;
  internal RecordField5(int key,string label,string chinese=null){id=key;name=label;zh=chinese;}
  internal string Label{get{return zh==null?name:UI.T(zh,name);}}
  internal bool SequelOnly{get{return id>=48&&id<=51||id>=125;}}
 }
 // Named entries in PKHeX RecordList_5 beyond the original two pages.
 internal static readonly RecordField5[] ExtraFields5={
  new RecordField5(2,"Storyline Completed Time"),
  new RecordField5(3,"Times Bicycled"),
  new RecordField5(22,"TVs Watched"),
  new RecordField5(24,"Pokemon Defeated"),
  new RecordField5(25,"EXP Earned (highest)"),
  new RecordField5(26,"EXP Earned (today)"),
  new RecordField5(28,"Mail Sent"),
  new RecordField5(29,"Nicknames Given"),
  new RecordField5(30,"Premier Balls earned"),
  new RecordField5(31,"Nimbasa Stadium Battles"),
  new RecordField5(35,"IR Trades"),
  new RecordField5(36,"IR Battles"),
  new RecordField5(37,"IR Wins"),
  new RecordField5(38,"IR Losses"),
  new RecordField5(41,"Times used Fly"),
  new RecordField5(42,"Trash Cans Checked"),
  new RecordField5(43,"Hidden Items Found"),
  new RecordField5(44,"Pass Powers Used"),
  new RecordField5(45,"Pokemon Caught in Entralink"),
  new RecordField5(46,"Super Effective Moves Used"),
  new RecordField5(47,"Times Challenged Battle Subway"),
  new RecordField5(48,"Tower/Treehollow Trainers Defeated"),
  new RecordField5(49,"Balloon Game Total Points"),
  new RecordField5(50,"Highest Box Office Gross"),
  new RecordField5(51,"Total Box Office Gross"),
  new RecordField5(71,"Champion Beaten"),
  new RecordField5(72,"Healed with Mom"),
  new RecordField5(73,"Used Splash"),
  new RecordField5(74,"Used Struggle"),
  new RecordField5(75,"Noneffective move used on you"),
  new RecordField5(76,"Own Pokémon Attacked"),
  new RecordField5(77,"Own Pokémon Fainted"),
  new RecordField5(78,"Failed to Run"),
  new RecordField5(79,"Pokemon Fled"),
  new RecordField5(80,"Failed Fishing"),
  new RecordField5(81,"Pokemon defeated (highest)"),
  new RecordField5(82,"Pokemon defeated (today)"),
  new RecordField5(83,"Trainers defeated (highest)"),
  new RecordField5(84,"Trainers defeated (today)"),
  new RecordField5(85,"Pokemon evolved (highest)"),
  new RecordField5(86,"Pokemon evolved (today)"),
  new RecordField5(87,"Fossils Restored"),
  new RecordField5(88,"Spin Trade"),
  new RecordField5(110,"Disturbed Tile Encounters"),
  new RecordField5(111,"Feeling Check"),
  new RecordField5(112,"Musicals Participated In"),
  new RecordField5(113,"Musicals Won"),
  new RecordField5(114,"Musicals with Friends"),
  new RecordField5(115,"Musicals with Friends Won"),
  new RecordField5(116,"Musical Fame Score"),
  new RecordField5(117,"Pokemon Tucked In"),
  new RecordField5(118,"Poketransfer Minigame Played"),
  new RecordField5(119,"Battle Institute Attempts"),
  new RecordField5(121,"Battle Institute Max Rank reached"),
  new RecordField5(122,"Battle Test High Score"),
  new RecordField5(123,"Vending Machines Used"),
  new RecordField5(124,"Rode Royal Unova"),
  new RecordField5(125,"Passers-by Guided"),
  new RecordField5(126,"Shops Created"),
  new RecordField5(127,"Xtransciever minigames Played"),
  new RecordField5(128,"Souvenirs Collected"),
  new RecordField5(129,"Movie Shoots")
 };
 // RecordList_5 names are stable UI keys, not offsets into the games'
 // record table. Native IDs include draws, daily pairs and reserved slots.
 static int NativeRecord5(int id){
  if(id<20)return id;
  if(id<=51)return id+1;
  if(id<=82)return id;
  return id+2;
 }
 static string Records5(byte[] ram,int team,bool sequel){
  int start=team+(0x1da00-0x18e08);
  if(start<0||start>ram.Length-0x1e0)return null;
  var data=new byte[0x1d8];
  Buffer.BlockCopy(ram,start+4,data,0,data.Length);
  Words(data,0,data.Length,U32(ram,start+0x1dc));
  // The step count sits before the protected region. Both versions have
  // 70 more full words, followed by 96 halfwords (see tracker_records5.py).
  Func<int,uint> counter=id=>{
   int native=NativeRecord5(id);
   return native==0?U32(ram,start):native<71?U32(data,(native-1)*4):(uint)U16(data,280+(native-71)*2);
  };
  var values=Array.ConvertAll(new[]{1,0,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,23,27,32,33},counter.Invoke);
  if(Array.Exists(values,v=>v>999999999))return null;
  string main="counts5 "+String.Join(" ",values);
  var extra=Array.ConvertAll(ExtraFields5,field=>!sequel&&field.SequelOnly?0u:counter(field.id));
  return Array.Exists(extra,v=>v>999999999)?main:main+" "+String.Join(" ",extra);
 }
 static string Stats5(byte[] ram,int team,bool sequel){
  int clock=team+0x61c,misc=team+(sequel?0x82f8:0x83f8),dex=team+(sequel?0x8600:0x8800);
  if(team<8||team>ram.Length-0x8800-5*0x54)return null;
  int hour=U16(ram,clock),minute=ram[clock+2],second=ram[clock+3];
  uint money=U32(ram,misc);
  if(minute>=60||second>=60||money>9999999)return null;
  int badges=0,seen=0,caught=0,shiny=0;
  for(int bits=ram[misc+4];bits!=0;bits>>=1)badges+=bits&1;
  for(int i=0;i<82;i++){
   int mask=i==81?1:255;
   int rare=(ram[dex+i+3*0x54]|ram[dex+i+4*0x54])&mask;
   int all=(ram[dex+i+0x54]|ram[dex+i+2*0x54]|rare)&mask;
   int owned=ram[dex+i]&mask;
   for(;all!=0;all&=all-1)seen++;
   for(;owned!=0;owned&=owned-1)caught++;
   for(;rare!=0;rare&=rare-1)shiny++;
  }
  string summary="stats "+(hour*3600+minute*60+second)+" "+money+" "+badges+" "+seen+" "+caught+" "+shiny;
  // BattleSubway5: past and best arrays both skip a reserved fifth slot.
  int subway=team+(sequel?0x8cf8:0x8ef8);
  if(subway>ram.Length-0x2c)return summary;
  var results=new int[17];
  results[0]=U16(ram,subway);
  for(int i=0;i<8;i++){
   int at=subway+8+2*(i<4?i:i+1);
   results[1+i]=U16(ram,at);
   results[9+i]=U16(ram,at+0x12);
  }
  summary+=" "+String.Join(" ",results);
  // PKHeX Daycare5, block 50. Two 228-byte slots precede the egg flag.
  int care=team+(sequel?0x7ef8:0x7ff8);
  uint first=U32(ram,care),secondSlot=U32(ram,care+228);
  if(first>1||secondSlot>1)return summary;
  uint exp1=first==1?U32(ram,care+224):0,exp2=secondSlot==1?U32(ram,care+452):0;
  if(exp1>999999999||exp2>999999999)return summary;
  return summary+" "+first+" "+exp1+" "+secondSlot+" "+exp2+" "+(ram[care+456]&1);
 }
 // Diamond/Pearl store 44 plain u32 counters before the u16 section.
 // pret/pokediamond: unk_02029FB0.c, scrcmd_berry_trees.c and encounter.c.
 static string RecordsDP(byte[] ram,int team){
  return DiamondCounters(ram,team,Trainer4(ram,team,false,false));
 }
 static string DiamondCounters(byte[] ram,int team,int[] trainer){
  int start=team+(0x5f08-0x98);
  if(team<0x98||start<0||start>ram.Length-44*4)return null;
  // DP: sub_020572D4 (movement), ov05_021F5C70 (hooked before battle),
  // sub_0206C9C0 and sub_0206D820 (evolution, including Shedinja).
  var values=Array.ConvertAll(new[]{0,5,3,7,8,10,12},i=>U32(ram,start+i*4));
  // GameStats_GetMaxValue: record 10 uses the lower 32-bit cap.
  if(values[0]>99999999||values[5]>999999||Array.Exists(values,v=>v>999999999))return null;
  if(trainer==null)return null;
  string main="stats "+String.Join(" ",values)+" "+String.Join(" ",Array.ConvertAll(trainer,x=>x.ToString()),0,5);
  // pokediamond ov11_0222D5C0_1 and _3: sub_02033590 selects local vs Wi-Fi.
  // Cases 1 and 2 are wins and losses. Do not derive totals from these alone.
  var battles=Array.ConvertAll(new[]{20,21,22,25,26,27},i=>U32(ram,start+i*4));
  if(Array.Exists(battles,v=>v>999999999))return main;
  string linked=main+" "+String.Join(" ",battles);
  // DP GameStats_GetValue: records 44 onward are halfwords at +0xB0.
  // CallTask_GameClear increments 46. sub_02082630 increments 63/65
  // and 64/66 on the regular and link contest branches respectively.
  if(start>ram.Length-0xb0-2*(66-44+1))return linked;
  var more=Array.ConvertAll(ExtraDP,f=>U16(ram,start+0xb0+2*(f.id-44)));
  if(Array.Exists(more,v=>v>9999))return linked;
  string contests=linked+" "+String.Join(" ",more);
  // ov11_0222D5C0_3, _0222FCDE: DRAW (3) and PLAYER_FLED (5) share
  // _0222FD32. sub_02033590 selects local record 23 or Wi-Fi record 28.
  var draws=Array.ConvertAll(DrawsDP,f=>U32(ram,start+4*f.id));
  if(Array.Exists(draws,v=>v>999999999))return contests;
  string results=contests+" "+String.Join(" ",draws);
  // sub_02082630 sets r5 for a newly awarded ribbon (sub_0208341C,
  // MON_DATA 122..141). Record 67 uses the full u16 range, unlike 63..66.
  int ribbon=start+0xb0+2*(67-44);
  if(ribbon>ram.Length-2)return results;
  results+=" "+U16(ram,ribbon);
  // DP overlays 71 and 80 increment these separately. The trainer card
  // (sub_02064E90) adds the two only when displaying a combined total.
  var trades=Array.ConvertAll(TradesDP,f=>U32(ram,start+4*f.id));
  return Array.Exists(trades,v=>v>999999999)?results:results+" "+String.Join(" ",trades);
 }
 static int[] Trainer4(byte[] ram,int team,bool pt,bool hg){
  // PKHeX SAV4DP, SAV4Pt, SAV4HGSS: General, Trainer1, Zukan4.
  if(team<0||team>ram.Length)return null;
  int general=team-(pt?0xa0:0x98);
  int bp=general+(hg?0x5bb8:pt?0x7234:0x65f8);
  if(general<0||bp>ram.Length-2)return null;
  int trainer=general+(pt?0x68:0x64),dex=general+(hg?0x12b8:pt?0x1328:0x12dc)+4;
  uint money=U32(ram,trainer+0x14);
  int minutes=ram[trainer+0x24],seconds=ram[trainer+0x25];
  if(minutes>=60||seconds>=60||money>999999)return null;
  int played=U16(ram,trainer+0x22)*3600+minutes*60+seconds;
  int badges=0,seen=0,owned=0;
  for(int bits=ram[trainer+0x1a];bits!=0;bits&=bits-1)badges++;
  if(hg)for(int bits=ram[trainer+0x1f];bits!=0;bits&=bits-1)badges++;
  for(int i=0;i<62;i++){
   int mask=i==61?31:255;
   for(int bits=ram[dex+i]&mask;bits!=0;bits&=bits-1)owned++;
   for(int bits=ram[dex+0x40+i]&mask;bits!=0;bits&=bits-1)seen++;
  }
  return new[]{played,(int)money,badges,seen,owned,U16(ram,bp)};
 }
 // pret/pokeplatinum generated/game_records.txt and pokeheartgold include/constants/game_stats.h.
 internal static readonly RecordField5[] ExtraDP={
  new RecordField5(46,"Times Entered Hall Of Fame"),
  new RecordField5(63,"Super Contest Participations"),
  new RecordField5(64,"Link Contest Participations"),
  new RecordField5(65,"Official Contest Wins"),
  new RecordField5(66,"Link Contest Wins"),
 };
 internal static readonly RecordField5[] DrawsDP={
  new RecordField5(23,"Local Link Battle Draws / Forfeits"),
  new RecordField5(28,"Wi-Fi Battle Draws / Forfeits"),
 };
 internal static readonly RecordField5[] TradesDP={
  new RecordField5(19,"Local trades","本地交换"),
  new RecordField5(24,"Wi-Fi trades","网络交换"),
 };
 internal static readonly RecordField5[] AllDP=JoinDP();
 static RecordField5[] JoinDP(){
  var fields=new List<RecordField5>(ExtraDP);
  fields.AddRange(DrawsDP);
  fields.Add(new RecordField5(67,"Ribbons Won"));
  fields.AddRange(TradesDP);
  return fields.ToArray();
 }
 internal static readonly RecordField5[] ExtraPt={
  new RecordField5(41,"Fainted In Battle"),
  new RecordField5(47,"Spheres Buried"),
  new RecordField5(48,"Watched TV"),
  new RecordField5(49,"Pokemon Nicknamed"),
  new RecordField5(52,"Times Cooked Poffins Alone"),
  new RecordField5(53,"Times Cooked Poffins In A Group"),
  new RecordField5(54,"Times Dressed Up Pokemon"),
  new RecordField5(56,"Times Stuck In Deep Mud"),
  new RecordField5(57,"Times Battled At Battleground"),
  new RecordField5(61,"Battle Castle Victories"),
  new RecordField5(62,"Battle Hall Victories"),
  new RecordField5(63,"Battle Arcade Victories"),
  new RecordField5(64,"Battle Factory Trades"),
  new RecordField5(65,"Castle Points Received"),
  new RecordField5(70,"Star Pieces Traded"),
  new RecordField5(73,"Times Entered Hall Of Fame"),
  new RecordField5(76,"Used Splash"),
  new RecordField5(78,"Used Selfdestruct"),
  new RecordField5(79,"Used Explosion"),
  new RecordField5(90,"Super Contest Participations"),
  new RecordField5(91,"Link Contest Participations"),
  new RecordField5(92,"Official Contest Wins"),
  new RecordField5(93,"Link Contest Wins"),
  new RecordField5(94,"Ribbons Won"),
  new RecordField5(95,"Used Ineffective Move"),
  new RecordField5(96,"Fainted Enemy Mon"),
  new RecordField5(97,"Attacked Ally"),
  new RecordField5(98,"Failed Escape"),
  new RecordField5(99,"Wild Mon Fled"),
  new RecordField5(100,"Fish Got Away"),
  new RecordField5(114,"Times Signed Trainer Card"),
  new RecordField5(115,"Pokemon Received From Fossil Revival"),
  new RecordField5(116,"Checked Footprints"),
  new RecordField5(117,"Honey Tree Pokemon Encountered"),
 };
 // Platinum overlay 16 increments 20/25 at battle start and 23/28
 // for draws and forfeits. Append to keep the previous wire order intact.
 internal static readonly RecordField5[] AllPt=JoinPt();
 static RecordField5[] JoinPt(){
  var fields=new List<RecordField5>(ExtraPt);
  fields.Add(new RecordField5(20,"Local battles","本地对战"));
  fields.Add(new RecordField5(25,"Wi-Fi battles","网络对战"));
  fields.AddRange(DrawsDP);
  return fields.ToArray();
 }
 internal static readonly RecordField5[] ExtraHG={
  new RecordField5(24,"Local Link Battle Draws / Forfeits"),
  new RecordField5(29,"Wi-Fi Battle Draws / Forfeits"),
  new RecordField5(42,"Opponent Mon Fainted"),
  new RecordField5(50,"Nicknames Given"),
  new RecordField5(51,"Premier Balls Earned"),
  new RecordField5(74,"League Wins"),
  new RecordField5(77,"Splashes"),
  new RecordField5(79,"Selfdestructs"),
  new RecordField5(80,"Explosions"),
  new RecordField5(91,"Local Contest Entries"),
  new RecordField5(92,"Comm Contest Entries"),
  new RecordField5(93,"Local Contest Wins"),
  new RecordField5(94,"Comm Contest Wins"),
  new RecordField5(95,"Ribbons Earned"),
  new RecordField5(96,"Ineffective Moves"),
  new RecordField5(97,"Player Mon Fainted"),
  new RecordField5(98,"Allies Damaged"),
  new RecordField5(99,"Run Failures"),
  new RecordField5(100,"Wild Mon Fled"),
  new RecordField5(101,"Fish Got Away"),
  new RecordField5(115,"Trainer Cards Signed"),
  new RecordField5(116,"Fossils Revived"),
  new RecordField5(120,"Eggs Spun"),
 };
 static readonly int[] MainPt={1,0,4,7,8,9,10,11,19,21,22,29,24,26,27,35,40,45,58,68,69,12,15,60};
 static readonly int[] MainHG={2,0,1,8,9,10,11,12,20,22,23,30,25,27,28,36,41,46,59,69,70,5,21,26};
 // HGSS adds the cycling counter after total steps. Subsequent limits
 // use the Platinum numbering, including the special Trainer Score cap.
 internal static uint RecordLimit4(bool hg,int index){
  int id=index<24?(hg?MainHG:MainPt)[index]:(hg?ExtraHG:AllPt)[index-24].id;
  if(hg)id--;
  if(id==1)return 99999999;
  if(id==3||id>=9&&id<=11||id>=41&&id<=56||id==70)return 999999;
  if(id<71)return 999999999;
  return id==71||id==72||id==74||id==75||id==94||id==112?65535u:9999u;
 }
 static string Records4(byte[] ram,int team,bool hg){
  int start=team+(hg?0x4b3c-0x98:0x61b0-0xa0),length=hg?448:444;
  if(start<0||start>ram.Length-length)return null;
  var data=new byte[length];
  Buffer.BlockCopy(ram,start,data,0,length);
  int first=hg?8:4,end=length-4;
  Words(data,first,end-first,U32(data,end));
  int sum=0;
  for(int i=first;i<end;i++)sum+=data[i];
  if((sum&65535)!=U16(data,end)||U16(data,end-2)!=0)return null;
  var indices=hg?MainHG:MainPt;
  var values=Array.ConvertAll(indices,i=>U32(data,i*4));
  for(int i=0;i<values.Length;i++)if(values[i]>RecordLimit4(hg,i))return null;
  int words=hg?72:71;
  var extra=Array.ConvertAll(hg?ExtraHG:AllPt,f=>f.id<words?U32(data,f.id*4):(uint)U16(data,words*4+(f.id-words)*2));
  string report="stats "+String.Join(" ",values);
  for(int i=0;i<extra.Length;i++)if(extra[i]>RecordLimit4(hg,i+values.Length)){
   if(hg||i<ExtraPt.Length)return report;
   Array.Resize(ref extra,ExtraPt.Length);
   break;
  }
  return report+" "+String.Join(" ",extra);
 }
 // Map IDs, not route numbers. Only the segments listed by the game can
 // host a roamer. See tests/tracker_roamer_maps.py (ARM9 and BW overlay 10).
 static readonly int[] SinnohRoamerMaps={
  342,343,344,345,346,347,349,350,353,354,356,362,363,365,366,367,
  371,373,380,382,383,385,388,391,467,392,395,200,204
 };
 static readonly int[] JohtoRoamerMaps={33,34,35,36,37,38,39,40,41,42,43,44,45,46,47,48};
 static readonly int[] KantoRoamerMaps={9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,91,92,93,27,28,30,32};
 static readonly int[] UnovaRoamerMaps={319,321,326,329,331,337,345,348,355,365,368,370,374,378,383,387};
 internal static bool RoamerMap(string group,int dex,int map){
  switch(group){
   case "ADA":case "APA":case "CPU":
    return (dex==481||dex==488||group=="CPU"&&dex>=144&&dex<=146)&&Array.IndexOf(SinnohRoamerMaps,map)>=0;
   case "IPK":case "IPG":
    if(dex==243||dex==244)return Array.IndexOf(JohtoRoamerMaps,map)>=0;
    return dex==(group=="IPK"?380:381)&&Array.IndexOf(KantoRoamerMaps,map)>=0;
   case "IRB":case "IRA":
    return dex==(group=="IRB"?641:642)&&Array.IndexOf(UnovaRoamerMaps,map)>=0;
   default:return false;
  }
 }
 // Gen IV Real96 scripts use 20-byte slots. Platinum skips the unused Darkrai slot.
 string Roamers4(byte[] ram,int team,bool hg,bool pt,out int player){
  player=-1;
  int at=team+(hg?0x681c:pt?0x7f54:0x7308);
  int[] expected=hg?(code.StartsWith("IPK")?new[]{243,244,380,0}:new[]{243,244,0,381}):pt?new[]{481,488,0,146,145,144}:new[]{481,488};
  if(at<0||at>ram.Length-20*expected.Length)return null;
  bool rev=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
  int[] profile;
  if(!profiles.TryGetValue(code+(rev?"*":""),out profile))return null;
  int root=Pointer(ram,profile[3]),pos=root+(hg?0x1244:pt?0x1294:0x144c);
  player=root>=0&&pos<=ram.Length-2?U16(ram,pos):-1;
  if(player==65535)player=-1;
  var active=new List<string>();
  bool invalid=false;
  foreach(int dex in expected){
   int b=at;at+=20;
   if(dex==0||ram[b+18]==0)continue;
   int map=unchecked((int)U32(ram,b)),hp=U16(ram,b+14),level=ram[b+16],raw=ram[b+17];
   int status=raw==0?0:raw<8?2:raw==8?5:raw==16?4:raw==32?3:raw==64?1:raw==128?6:-1;
   if(ram[b+18]!=1||U16(ram,b+12)!=dex||!RoamerMap(code.Substring(0,3),dex,map)||
      hp<1||hp>999||level<1||level>100||status<0){
    invalid=true;continue;
   }
   uint pid=U32(ram,b+8),iv=U32(ram,b+4);
   uint ordered=(iv&32767)|((iv>>5)&0x1ff8000)|((iv&0xf8000)<<10);
   active.Add(dex+" "+map+" "+player+" "+level+" "+hp+" "+status+" "+(pid%25)+" "+pid+" "+ordered);
  }
  if(active.Count==0)return invalid?null:"roam 0";
  return "roam "+String.Join(";",active);
 }
 // Real96 BW_RNG_DeSmuMe.lua, relative to partyAddr for all seven languages.
 internal static bool RoamerHealth5(int level,int hp,long iv){
  // Both BW roamers have base HP 79, no EVs, and are generated at level 40.
  return level==40&&hp>=1&&hp<=50+(158+(iv&31))*40/100;
 }
 internal sealed class RoamRecord {
  internal int Player=-1,Event,Species,Map,Hp,Status,Level,Nature;
  internal uint Pid,Ivs;
  internal bool Active,Valid;
  internal bool Pending {get{return Event==2&&!Active;}}
 }
 internal RoamRecord Route7(byte[] ram){
  int[] profile;
  if(!(code.StartsWith("IRB")||code.StartsWith("IRA"))||!profiles.TryGetValue(code,out profile))return null;
  return ReadRoamer5(ram,profile[1]-0x2000000);
 }
 RoamRecord ReadRoamer5(byte[] ram,int team){
  if(team<0||team>ram.Length-0x1af58-2)return null;
  bool black=code.StartsWith("IRB");
  int at=team+(black?0x8d10:0x8cfc),current=U16(ram,team+0x1af58);
  var r=new RoamRecord{Player=current<427?current:-1,Event=U16(ram,team+0x7478),Active=ram[at+18]!=0};
  if(!r.Active)return r;
  r.Species=U16(ram,at+12);r.Map=U16(ram,at);r.Hp=U16(ram,at+14);
  r.Nature=ram[at+2];r.Level=ram[at+16];r.Status=ram[at+17];
  r.Pid=U32(ram,at+8);r.Ivs=U32(ram,at+4)&0x3fffffff;
  // The first Route 7 record may precede assignment of the roaming map.
  // Never expose that transient value as a position in the tracker.
  r.Valid=ram[at+18]==1&&r.Species==(black?641:642)&&RoamerHealth5(r.Level,r.Hp,r.Ivs)&&
   r.Status<=5&&r.Nature<25&&(RoamerMap(code.Substring(0,3),r.Species,r.Map)||
    r.Map==65535&&r.Player==337&&r.Event==3);
  return r;
 }
 string Roamer5(byte[] ram,int team,out int player){
  var r=ReadRoamer5(ram,team);player=r==null?-1:r.Player;
  if(r==null)return null;
  if(!r.Active)return "roam 0";
  if(!r.Valid||r.Map==65535)return null;
  return "roam "+r.Species+" "+r.Map+" "+player+" "+r.Level+" "+r.Hp+" "+r.Status+
   " "+r.Nature+" "+r.Pid+" "+r.Ivs;
 }
 internal string[] NdsPanel(byte[] ram,string[] snapshot=null){
  int team;
  var rows=BattleRows(ram,snapshot??Nds(ram),out team);
  if(team<0)return rows;
  bool four=!code.StartsWith("IR");
  // Relative to playerBase outside battle and enemyBase during Gen IV battles.
  bool hg=code.StartsWith("IP"),pt=code.StartsWith("CPU");
  // HGSS: ndstracker checks leagueBeaten against 3 to switch badge sets.
  // Keep the event in the panel data only, separate from RNG snapshots.
  int leagueAt=team+(0x1000-0xa8);
  if(hg&&leagueAt<ram.Length){
   Array.Resize(ref rows,rows.Length+1);
   rows[rows.Length-1]="league4 "+ram[leagueAt];
  }
  // ndstracker MemoryAddresses: repelSteps relative to playerBase.
  int repelAt=team+(four?(hg?0x6919-0xa8:pt?0x8087-0xb4:0x764c-0x2ac):
   code.StartsWith("IRB")||code.StartsWith("IRA")?0x23d6dd-0x2349b4:0x2224d-0x19728);
  if(repelAt>=0&&repelAt<ram.Length&&ram[repelAt]>0&&ram[repelAt]<=250){
   Array.Resize(ref rows,rows.Length+1);
   rows[rows.Length-1]="repel "+ram[repelAt];
  }
  int medicineAt=team+(four?(hg?0xacc:pt?0xaac:0xaa8):-0x230);
  string medicine=null;
  if(four&&rows[8]!="-"&&!rows[9].StartsWith("-1 ")){
   int[] profile;
   bool rev=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
   if(profiles.TryGetValue(code+(rev?"*":""),out profile)){
    int battleAt=team-profile[1]+profile[2]-(hg?0x8590:pt?0x7ba0:0x791c);
    medicine=MedicineRows(ram,battleAt,true);
    if(medicine!=null)medicineAt=battleAt;
   }
  }
  if(medicine==null)medicine=MedicineRows(ram,medicineAt,four);
  rows[9]+=medicine;
  var names=new string[6];
  for(int i=0;i<6;i++){
   names[i]="-";
   int addr=team+i*(four?236:220);
   if(rows[2+i]=="-"||addr<0||addr>ram.Length-136)continue;
   var b=new byte[136];Buffer.BlockCopy(ram,addr,b,0,b.Length);
   Words(b,8,128,(uint)U16(b,6));
   string layout=Blocks[((U32(b,0)>>13)&31)%24];
   if((U32(b,24+32*layout.IndexOf('B'))&0x80000000)==0)continue;
   int start=8+32*layout.IndexOf('C');
   var text=new System.Text.StringBuilder(four?"D":"U");
   for(int j=0;j<10;j++){
    int ch=U16(b,start+j*2);
    if(ch==65535||ch==0)break;
    text.Append(ch.ToString("X4"));
   }
   names[i]=text.ToString();
  }
  Array.Resize(ref rows,rows.Length+2);
  rows[rows.Length-2]="stones "+(medicine==null?0:EvolutionStones(ram,medicineAt,four,hg));
  rows[rows.Length-1]="names "+String.Join(" ",names);
  if(!four&&(code.StartsWith("IRE")||code.StartsWith("IRD"))){
   // B2W2: party block +8 points at slot one. PlayerSaveData starts
   // 0x700 bytes after the party block. NowSpawnZone.ZoneID is at +4.
   int zone=team-8+0x700+4;
   if(team>=8&&zone<=ram.Length-2){
    Array.Resize(ref rows,rows.Length+1);
    rows[rows.Length-1]="location "+U16(ram,zone);
   }
  }else if(four||code.StartsWith("IRB")||code.StartsWith("IRA")){
   int player;
   string roam=four?Roamers4(ram,team,hg,pt,out player):Roamer5(ram,team,out player);
   if(player>=0){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]="location "+player;}
   if(roam!=null){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]=roam;}
  }
  {
   var summary4=four?Trainer4(ram,team,pt,hg):null;
   string records=four?(pt||hg?Records4(ram,team,hg):DiamondCounters(ram,team,summary4)):
    Stats5(ram,team,code.StartsWith("IRE")||code.StartsWith("IRD"));
   if(four){
    if(summary4!=null){
     Array.Resize(ref rows,rows.Length+1);
     rows[rows.Length-1]="trainer4 "+String.Join(" ",summary4);
    }
    // SAV4 General offsets relative to the first party member. Each slot ends in EXP.
    int care=team+(hg?0x15fc-0x98:pt?0x1654-0xa0:0x141c-0x98);
    if(care>=0&&care<=ram.Length-476){
     int a=CareSpecies(ram,care,4),b=CareSpecies(ram,care+236,4);
     if((a!=0||U32(ram,care)==0&&U32(ram,care+4)==0)&&
        (b!=0||U32(ram,care+236)==0&&U32(ram,care+240)==0)){
      Array.Resize(ref rows,rows.Length+1);
      rows[rows.Length-1]="care "+(a>0?1:0)+" "+(a>0?U32(ram,care+232):0)+" "+(b>0?1:0)+" "+(b>0?U32(ram,care+468):0)+" "+(U32(ram,care+472)!=0?1:0)+" "+a+" "+b;
     }
    }
   }
   if(!four&&records!=null){
    int care=team+(code.StartsWith("IRE")||code.StartsWith("IRD")?0x7ef8:0x7ff8);
    if(care>=0&&care<=ram.Length-457&&U32(ram,care)<=1&&U32(ram,care+228)<=1){
     int first=ram[care]==1?CareSpecies(ram,care+4,5):0;
     int secondId=ram[care+228]==1?CareSpecies(ram,care+232,5):0;
     Array.Resize(ref rows,rows.Length+1);
     rows[rows.Length-1]="care "+ram[care]+" "+(ram[care]==1?U32(ram,care+224):0)+" "+ram[care+228]+" "+(ram[care+228]==1?U32(ram,care+452):0)+" "+(ram[care+456]&1)+" "+first+" "+secondId;
    }
    string extra=Records5(ram,team,code.StartsWith("IRE")||code.StartsWith("IRD"));
    if(extra!=null){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]=extra;}
   }
   // PKHeX SaveBlockAccessor5B2W2 block 63, PWTBlock5.GetRecordOffset.
   // team points eight bytes into block 26. Keep PWT independent of daycare.
   int tournament=team+(0x23700-0x18e08)+0x5c;
   if(records!=null&&!four&&(code.StartsWith("IRE")||code.StartsWith("IRD"))&&tournament>=0&&tournament<=ram.Length-58){
    var scores=new int[29];
    for(int i=0;i<scores.Length;i++)scores[i]=U16(ram,tournament+i*2);
    Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]="pwt "+String.Join(" ",scores);
   }
   if(records!=null){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]=records;}
  }
  return rows;
 }
 // Gen IV BattleMon. The tracker address points to statBoosts at +0x18.
 // Only accept a whole, matching battler. Switch animations can mix two slots.
 // Preserve the first 11 Gen III fields and append the Gen IV duration counters.
 const int Volatile4Width=19;
 static void Volatile4(byte[] ram,int b,uint[] values,int position){
  uint a=U32(ram,b+0x88),d=U32(ram,b+0x8c);
  // Gen IV has no Rollout move id in slot 8. Store battlerIdBinding
  // there as position + 1 so older snapshots with zero have no source.
  uint status=U32(ram,b+0x70);
  uint binding=(status&0xe000)!=0?1u+((d>>6)&3):0u;
  uint[] entry={U32(ram,b+0x80),(uint)U16(ram,b+0xa8),(uint)U16(ram,b+0xac),
   (a>>11)&3,(a>>21)&7,(a>>13)&3,(a>>18)&7,0,binding,(a>>8)&7,d&3,
   a&7,(a>>3)&7,(d>>13)&7,(d>>16)&7,(d>>19)&7,
   // BattleMon.statusVolatile (HGSS status2). Substitute is verified via HP.
   status&~(1u<<24),
   // MoveEffectData.bindingMove, battlerIdMeanLook. Ignore stale fields after release.
   binding!=0?(uint)U16(ram,b+0xaa):0u,
   (status&(1u<<26))!=0?1u+((d>>8)&3):0u};
  entry.CopyTo(values,position*entry.Length);
 }
 // DP overlay 11, 0223E3A0..0223E65E and 0223F2C4. Only temporary
 // weather consumes weatherTurns. Other field states can retain an old value.
 internal static bool ValidField4(long mask,long turns){
  if(mask<0||mask>=0x80000||((mask>>12)&7)>5||(mask>>16)>5||turns<0||turns>uint.MaxValue)return false;
  long weather=mask&0x80ff;
  return (weather&(weather-1))==0&&((weather&0x55)==0||turns>=1&&turns<=8);
 }
 static void FieldEffects4(byte[] ram,int field,int count,List<string> lines){
  // FieldConditionData ends at +0x3c, followed by two masks and two 8-byte SideConditionData.
  if(field<0||field>ram.Length-0x54)return;
  var sides=new List<uint>();
  for(int i=0;i<2;i++){
   uint flags=U32(ram,field+0x3c+4*i);
   uint turns=U32(ram,field+0x44+8*i),layers=U32(ram,field+0x48+8*i);
   sides.AddRange(new uint[]{
    (flags&1)!=0?(turns>>2)&7:0,
    (flags&2)!=0?(turns>>7)&7:0,
    (flags&4)!=0?layers&3:0,
    (flags&8)!=0?(turns>>17)&7:0,
    (flags&64)!=0?(turns>>12)&7:0,
    (flags&128)>>7,(flags>>8)&3,(flags&1024)!=0?(layers>>2)&3:0,(flags>>12)&7
   });
  }
  lines.Add("side-status "+String.Join(" ",sides));
  var delayed=new List<uint>();
  for(int i=0;i<count;i++){
   uint source=U32(ram,field+24+4*i);
   delayed.AddRange(new uint[]{ram[field+8+i],source<4?source:255,(uint)U16(ram,field+16+2*i),
    ram[field+12+i],ram[field+56+i],0});
  }
  lines.Add("delayed "+String.Join(" ",delayed));
 }
 static string Battle4(byte[] ram,int stage,int member,string[] fields,int slot,bool gravity,bool recovered,out string condition){
  condition=null;
  int b=stage-0x18;
  if(b<0||b>ram.Length-0xc0)return null;
  // BtlCmd_Transform copies through ability, leaving personality, OT and HP intact.
  bool transformed=(U32(ram,b+0x70)&(1u<<21))!=0;
  int species=U16(ram,b);
  if(species<1||species>493||(!transformed&&species!=int.Parse(fields[0]))||
     (!(transformed&&recovered)&&U32(ram,b+0x68)!=uint.Parse(fields[1]))||U32(ram,b+0x74)!=uint.Parse(fields[29])||
     ram[b+0x34]!=int.Parse(fields[2])||U32(ram,b+0x50)!=uint.Parse(fields[4])||
     U32(ram,b+0x4c)>U32(ram,b+0x50))return null;
  int t1=ram[b+0x24],t2=ram[b+0x25],ability=ram[b+0x27];
  uint weight=U32(ram,b+0x20);
  if(t1>17||t2>17||t1==9||t2==9||ability>123||weight==0||weight>10000)return null;
  int[] statOffsets={2,4,8,10,6};
  foreach(int offset in statOffsets)if(U16(ram,b+offset)<1||U16(ram,b+offset)>999)return null;
  for(int j=0;j<4;j++)if(U16(ram,b+12+j*2)>467||ram[b+0x2c+j]>64)return null;
  // Keep the original ability, moves/PP and form for persistent observations.
  // Platinum BattleMon.moveEffectsMask (+0x80), MoveEffectsData second word (+0x8c).
  uint effects=U32(ram,b+0x80);
  bool suppressed=(ability!=121&&(effects&(1u<<21))!=0)||(ability==26&&(gravity||(effects&(1u<<10))!=0));
  int embargo=(int)((U32(ram,b+0x8c)>>19)&7);
  bool itemOff=embargo>0||(!suppressed&&ability==103);
  bool rooted=gravity||(effects&(1u<<10))!=0;
  bool grounded=rooted||(!itemOff&&U16(ram,b+0x78)==278);
  bool rising=((U32(ram,b+0x8c)>>13)&7)!=0;
  int flags=(suppressed?1:0)|(itemOff?2:0)|(grounded?4:rising?8:0);
  // BattleMon.moveEffectsData.substituteHP, before transformedPID.
  uint substituteHP=U32(ram,b+0xa0);
  if(substituteHP>0&&substituteHP<=255)flags|=32;
  string original=" "+species+" "+String.Join(" ",fields,11,9)+" "+Condition(ram,member).Split()[1]+" "+flags;
  for(int j=0;j<5;j++)fields[5+j]=U16(ram,b+statOffsets[j]).ToString();
  fields[10]=U32(ram,b+0x4c).ToString();
  fields[11]=ability.ToString();
  for(int j=0;j<4;j++){
   fields[12+2*j]=U16(ram,b+12+2*j).ToString();
   fields[13+2*j]=ram[b+0x2c+j].ToString();
  }
  fields[20]=U16(ram,b+0x78).ToString();
  condition=ram[b+0x6c]+" "+(ram[b+0x26]&31);
  return "active4 "+slot+" "+fields[1]+" "+(t1>9?t1-1:t1)+" "+(t2>9?t2-1:t2)+" "+weight+original;
 }
 // ndstracker BattleHandlerGen4.lastValidPID, scoped to one consecutive
 // sequence of validated snapshots at the same battler and party address.
 sealed class Identity4 {
  internal int address;
  internal uint pid,ot;
 }
 Identity4[] lastBattle4;
 // BattleSystem_SortMonSpeedOrder initializes only maxBattlers entries.
 // DP overlay 11: action order +0x21e8, speed order +0x21ec, mons +0x2d40.
 static bool FourPositionOrders(byte[] ram,int root){
  int start=root-0x18-0xb58;
  if(start<0||start>ram.Length-8)return false;
  for(int offset=0;offset<8;offset+=4){
   int seen=0;
   for(int i=0;i<4;i++){
    int pos=ram[start+offset+i];
    if(pos>3)return false;
    seen|=1<<pos;
   }
   if(seen!=15)return false;
  }
  return true;
 }
 static bool Matches4(byte[] ram,int b,string[] f){
  return U32(ram,b+0x74)==uint.Parse(f[29])&&ram[b+0x34]==int.Parse(f[2])&&
   U32(ram,b+0x50)==uint.Parse(f[4])&&((U32(ram,b+0x70)&0x200000)!=0||U16(ram,b)==int.Parse(f[0]));
 }
 static int FindMember4(byte[] ram,int start,int b,Identity4 previous,out bool recovered){
  recovered=false;
  uint pid=U32(ram,b+0x68);
  int found=-1,exact=-1,count=0;
  for(int j=0;j<6;j++){
   int at=start+j*236;
   if(at>ram.Length-236||U32(ram,at)!=pid)continue;
   string row=Member(ram,at,4);
   if(row=="-")continue;
   count++;found=at;
   if(!Matches4(ram,b,row.Split()))continue;
   if(exact>=0)return -1;
   exact=at;
  }
  if(exact>=0)return exact;
  // Some snapshots only have the PID and stat stages populated.
  if(count!=0)return count==1&&pid!=0&&(U32(ram,b+0x70)&0x200000)==0?found:-1;
  if(previous==null||(U32(ram,b+0x70)&0x200000)==0)return -1;
  int old=previous.address;
  if(old<start||old>=start+6*236||old>ram.Length-236||U32(ram,old)!=previous.pid||
     U32(ram,b+0x74)!=previous.ot)return -1;
  string saved=Member(ram,old,4);
  if(saved=="-"||!Matches4(ram,b,saved.Split()))return -1;
  recovered=true;
  return old;
 }
 // Gen V field effect slots 1, 2, 6, 7. Read the active flag separately
 // from the duration union because expired entries may retain the old timer.
 // Original six timed slots stay first. The rest are emitted only for a
 // verified live battler. A permanent condition has no countdown.
 static readonly int[] timedConditions5={11,13,23,30,32,19,14,15,20};
 static readonly int[] turnLimits5={4,4,4,5,3,5,2,5,4};
 static readonly int[] ongoing5={9,10,12,16,18,21,31,35,17,7,8};
 internal static readonly int[] conditionMoves5={269,50,227,393,477,373,281,377,195,171,174,259,380,73,275,479,392,193,213,0};
 static void OngoingConditions5(byte[] ram,int live,int offset,int[] effects){
  for(int j=0;j<ongoing5.Length;j++){
   int index=ongoing5[j];
   uint word=U32(ram,live+0x1c+4*index);
   int kind=(int)(word&7),value=1;
   if(index==8){
    // HandlerBind stores the trapping move above duration and source ID.
    int move=(int)(word>>15&65535);
    if(kind!=4||!BindingMove5(move))continue;
    int duration=(int)(word>>3&63),left=duration-ram[live+0xac+index];
    if(duration<5||duration>6||left<=0)continue;
    value=left*1000+move;
   }else if(index==7){
    if(kind!=3)continue;
   }else{
    if(kind!=1)continue;
    if(index==17){
     // Foresight and Odor Sleuth store the Ghost type, Miracle Eye stores Dark.
     value=(int)(word>>9&65535);
     if(value!=7&&value!=16)continue;
    }
   }
   // Condition_GetMonID: kind 3 uses bits 3..8, kind 4 bits 9..14.
   // Keep this battle ID until every column has been validated.
   if(index==7||index==8)value|=(1+(int)(word>>(kind==3?3:9)&63))<<16;
   effects[offset+timedConditions5.Length+j]=value;
  }
 }
 internal static bool BindingMove5(int move){
  return move==20||move==35||move==83||move==128||move==250||move==328||move==463;
 }
 // The battle overlay supplies its field pointer. Cache only the wrapper
 // location and validate it again on every snapshot, including state loads.
 int fieldWrapper5=-1;
 // The weather kind, duration, setter and countdown use the same object
 // as the field flags. Check their callbacks as well as the shared pointer.
 static readonly int[] weatherLiterals5={-0xbc,-0xac,-0x98,-0x88};
 static readonly int[] weatherRoutines5={0x60,0x68,0x78,0x88};
 static int CheckField5(byte[] ram,int pos,int team){
  if(pos<0xbc||pos>ram.Length-0xa8||U32(ram,pos)!=0x48011c01||U32(ram,pos+4)!=0x47184b01)return -1;
  int field=Pointer(ram,pos+8+0x2000000);
  int getter=Pointer(ram,pos+12+0x2000000)-1;
  if(field<0||(field&3)!=0||field>ram.Length-0x168||Math.Abs(team-field-0x40000)>0x4000)return -1;
  for(int i=0;i<weatherLiterals5.Length;i++){
   int at=pos+weatherLiterals5[i];
   if(U32(ram,at)!=0x02000000+field||U32(ram,at+4)!=0x02000001+pos+weatherRoutines5[i])return -1;
  }
  if(getter<0||(getter&1)!=0||getter>ram.Length-12||U32(ram,getter)!=0x18410089||
     U32(ram,getter+4)!=0x00802052||U32(ram,getter+8)!=0x47705808)return -1;
  // Verify the entire weather countdown, including the decrement and clear.
  // A partly overwritten overlay may still have a valid wrapper and getter.
  if(U32(ram,pos+0x88)!=0x2a006802||U32(ram,pos+0x8c)!=0x6841d00b||
     U32(ram,pos+0x90)!=0xd00829ff||U32(ram,pos+0x94)!=0x60411e49||
     U32(ram,pos+0x98)!=0x0611d105||U32(ram,pos+0x9c)!=0x21000e0a||
     U32(ram,pos+0xa0)!=0x1c106001||U32(ram,pos+0xa4)!=0x20004770)return -1;
  return field;
 }
 int LocateField5(byte[] ram,int team){
  int field=CheckField5(ram,fieldWrapper5,team);
  if(field>=0)return field;
  fieldWrapper5=-1;
  for(int pos=0;pos<=ram.Length-0xa8;pos+=2){
   if(ram[pos]!=1||ram[pos+1]!=0x1c)continue;
   field=CheckField5(ram,pos,team);
   if(field>=0){fieldWrapper5=pos;return field;}
  }
  return -1;
 }
 // BW overlay 93 / B2W2 overlay 167: main+8 -> server+0x44 -> flow.
 // Check both server links before trusting GetTurnCounter (flow+0x10).
 static int BattleTurn5(byte[] ram,int root){
  int main=root-0xcc;
  if(main<0||(main&3)!=0)return 0;
  int server=Pointer(ram,0x2000000+main+8);
  if(server<0||(server&3)!=0||server>ram.Length-0x48||
     Pointer(ram,0x2000000+server+4)!=main||
     Pointer(ram,0x2000000+server+8)!=root-4)return 0;
  int flow=Pointer(ram,0x2000000+server+0x44);
  if(flow<0||(flow&3)!=0||flow>ram.Length-0x14)return 0;
  uint turns=U32(ram,flow+0x10);
  return turns<10000?(int)turns+1:0;
 }
 static int FieldTurns5(byte[] ram,int field,int index){
  int at=field+4*index;
  if(field<0||at>ram.Length-0x14c||U32(ram,at+0x148)!=1)return 0;
  uint condition=U32(ram,at+0x28),elapsed=U32(ram,at+0x48);
  uint duration=(condition>>3)&63;
  return ((condition&7)==2||(condition&7)==4)&&duration==5&&elapsed<duration?(int)(duration-elapsed):0;
 }
 static bool SamePartyMember(byte[] ram,int address,int gen,string member){
  // PP and items can change the checksum mid-battle. Compare only stable
  // identity fields after validating the party member's own checksum.
  string[] live=Member(ram,address,gen).Split(),saved=member.Split();
  return live.Length>=30&&saved.Length>=30&&live[0]==saved[0]&&live[1]==saved[1]&&
   live[3]==saved[3]&&live[29]==saved[29];
 }
 string[] BattleRows(byte[] ram,string[] rows,out int team){
  var previous=lastBattle4;
  lastBattle4=null;
  team=-1;
  // An egg leaves a gap in the normal RNG snapshot. Keep the actual party
  // indices for the battle copy, nicknames and all six panel tabs.
  int anchor=Array.FindIndex(rows,2,6,row=>row!="-")-2;
  if(anchor<0){
   // A leftover opponent alone is not a battle. Leave the RNG input intact.
   if(rows[8]!="-"){rows=(string[])rows.Clone();rows[8]="-";}
   return rows;
  }
  int[] profile;
  bool rev=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
  if(!profiles.TryGetValue(code+(rev?"*":""),out profile))return rows;
  bool four=profile[0]!=0;
  int baseAt=four?Pointer(ram,profile[0]):0;
  if(baseAt<0)return rows;
  int enemy=four?baseAt+profile[2]:profile[2]-0x2000000;
  int party=four?baseAt+profile[1]:profile[1]-0x2000000;
  int gen=four?4:5,width=four?236:220,offsetInParty=anchor*width;
  if(party<4||party>ram.Length-width-offsetInParty)return rows;
  if(anchor>0&&(ram[party-4]<=anchor||ram[party-4]>6||Member(ram,party+offsetInParty,gen)!=rows[2+anchor]))return rows;
  team=party;
  rows=(string[])rows.Clone();
  for(int i=0;i<=6;i++){
   int addr=i==6?enemy:team+i*width;
   if(rows[2+i]!="-"&&addr>=0&&addr<=ram.Length-156)rows[2+i]+=" "+Condition(ram,addr);
  }
  if(rows[8]=="-")return rows;
  bool hg=code.StartsWith("IP"),bw=code.StartsWith("IRB")||code.StartsWith("IRA");
  // Real96 uses a different opponent party from NDS Tracker in BW and
  // Japanese B2W2. Keep the RNG snapshot intact. Only select the player-
  // relative layout when the copied member and a live position agree.
  int battleBase=enemy;
  if(!four){
   int candidate=team+(bw?0x26b254-0x2349b4:0x53b70-0x19728);
   int leadAt=candidate-(bw?0xac0:0x560),table=candidate-(bw?0x1a1c:0x14c8);
   if(candidate!=enemy&&leadAt>=0&&leadAt<=ram.Length-width-offsetInParty&&
      U32(ram,leadAt+offsetInParty)==U32(ram,team+offsetInParty)&&
      SamePartyMember(ram,leadAt+offsetInParty,gen,rows[2+anchor])){
    for(int column=0;column<3;column++){
     int liveAt=Pointer(ram,0x2000000+table+4*column);
     if(liveAt<0||liveAt>ram.Length-0x142)continue;
     int memberAt=Pointer(ram,0x2000000+liveAt);
     if(memberAt<0||memberAt>ram.Length-220)continue;
     int offset=memberAt-leadAt;
     if(offset>=0&&offset<6*220&&offset%220==0){battleBase=candidate;break;}
    }
   }
  }
  int own=battleBase-(four?(hg?0x5d0:0x5b0):(bw?0xac0:0x560));
  if(own<0||enemy>ram.Length-236||own>ram.Length-width-offsetInParty||
     U32(ram,own+offsetInParty)!=U32(ram,team+offsetInParty))return rows;
  if(anchor>0&&!SamePartyMember(ram,own+offsetInParty,gen,rows[2+anchor]))return rows;
  if(U32(ram,own+offsetInParty)==0){
   string lead=Member(ram,own+offsetInParty,gen);
   if(lead=="-"||lead!=Member(ram,team+offsetInParty,gen))return rows;
  }
  int root=battleBase-(four?(hg?0x523c:code.StartsWith("CPU")?0x488c:0x47f0):(bw?0x1a1c:0x14c8));
  if(root<0)return rows;
  int stride=4,active=2;
  bool multi=false,ordinaryTriple=false;int trainerCount=0;
  if(!four){
   int mode=battleBase+(bw?0x3b0a4:0x3c530);
   if(mode>=ram.Length||ram[mode]>3)return rows;
   active=Math.Min(3,1+ram[mode]);
   ordinaryTriple=ram[mode]==2;
   // Gen V has one 0x1c block per trainer, alternating sides.
   while(trainerCount<6&&U32(ram,root+0x18+trainerCount*0x1c)!=0)trainerCount++;
   if(trainerCount>2){multi=true;stride=0x38;active=trainerCount/2;}
  }
  var result=(string[])rows.Clone();
  var battlers=new List<string>();
  // Gen IV BattleContext: field mask to battleMons = 0x2bc0.
  // DP overlay 11: 0x180 -> 0x2d40. Pt/HGSS share the intervening layout.
  // root points to battleMons[0].statBoosts, not the start of BattleMon.
  int fieldAt=root-0x18-0x2bc0;
  int wildTurn5=-1;
  int[] timed5=four?null:new int[6*conditionMoves5.Length];
  int[] battleIds5=four?null:new[]{-1,-1,-1,-1,-1,-1};
  uint[] volatile4=four?new uint[4*Volatile4Width]:null;
  bool gravity=false,magicRoom=false;
  // Korean field offsets are unverified. Keep LocateField5 for offline checks only.
  if(!four&&code.Length==4&&"JDFIOS".IndexOf(code[3])>=0){
   bool jp=code[3]=='J';
   int field=team-(bw?(jp?0x3e600:0x3e5c0):(jp?0x40ae4:0x40b04));
   int[] turns5=Array.ConvertAll(new[]{1,2,6,7},id=>FieldTurns5(ram,field,id));
   gravity=turns5[1]!=0;magicRoom=turns5[3]!=0;
   // Weather and remaining turns precede the room tables. 255 never ticks down.
   uint sky=field>=0&&field<=ram.Length-8?U32(ram,field):0;
   uint duration=sky>0&&sky<=4?U32(ram,field+4):0;
   if(duration==0||duration>8&&duration!=255)sky=duration=0;
   if(sky!=0||Array.Exists(turns5,v=>v>0))
    battlers.Add("field5 "+String.Join(" ",turns5)+" "+sky+" "+duration);
  }
  string fieldLine=null;
  if(four&&fieldAt>=0&&fieldAt<=ram.Length-0x54){
   uint mask=U32(ram,fieldAt),turns=U32(ram,fieldAt+4);
   if(ValidField4(mask,turns)){
    gravity=(mask&0x7000)!=0;
    fieldLine="field4 "+mask+" "+((mask&0x55)!=0?turns:0);
   }
  }
  var visible5=new Dictionary<int,int>();
  var copies5=new Dictionary<int,int>();
  var foeColumns=!four&&active>=2?new string[active]:null;
  var identities=four?new Identity4[4]:null;
  string rightFoe4=null;
  int first=-1,second=-1,third=-1;
  int[] enemyAddresses={-1,-1,-1};
  for(int position=0;position<active*2;position++){
   bool opponent=(position&1)!=0;
   // A separate trainer's active member is not a slot in our party.
   if(multi&&!opponent&&position!=0)continue;
   bool recovered=false,transformed5=false,disguised5=false;
   int stage,member=-1,live=-1;
   if(four){
    stage=root+position*0xc0;
    if(ram[stage]!=6)continue;
    if(stage<24||stage-24>ram.Length-0xc0)continue;
    member=FindMember4(ram,opponent?enemy:own,stage-24,previous==null?null:previous[position],out recovered);
    if(member>=0&&position>=2&&identities[position-2]!=null&&identities[position-2].address==member)continue;
   }else{
    live=Pointer(ram,0x2000000+root+(opponent?0x1c:0)+position/2*stride);
    if(live<0||live>ram.Length-0x142)continue;
    // TransformSet preserves the party pointer. Illusion supplies a separate
    // display member at +4, which can have a different level than the user.
    disguised5=opponent&&(U32(ram,live+4)!=0||(ram[live+0x1b]&0x40)!=0);
    transformed5=!disguised5&&(ram[live+0x1b]&0x20)!=0;
    if(disguised5){
     // A failed snapshot must not expose the underlying lead via the fallback.
     rows[8]="-";
     if(position==1)result[8]="-";
     if(U32(ram,live+4)==0)continue;
    }
    member=Pointer(ram,0x2000000+live+(disguised5?4:0));
    stage=live+0xfc;
   }
   if(member<0)continue;

   string mon=Member(ram,member,four?4:5);
   if(mon=="-")continue;
   var fields=mon.Split();
   int slot=opponent?8:-1;
   if(!opponent){
    for(int j=2;j<8;j++)if(rows[j].StartsWith(fields[0]+" "+fields[1]+" ")){
     // Matching PID and species alone can select a different RNG target.
     var saved=rows[j].Split();
     if(saved.Length<30||!four&&saved[22]!=fields[22]||saved[29]!=fields[29]||saved[3]!=fields[3]||saved[2]!=fields[2])continue;
     if(slot>=0){slot=-1;break;}
     slot=j;
    }
    if(slot<0||slot-2==first||slot-2==second)continue;
   }
   // The party pointer and BattleMon can update on different frames. Keep
   // the verified member in its column but discard the other species' entire
   // battle block. Illusion deliberately displays a different party member.
   int liveSpecies=four?0:U16(ram,live+12);
   bool matching5=!four&&!disguised5&&liveSpecies==int.Parse(fields[0]);
   bool switching5=!four&&!disguised5&&liveSpecies!=0&&!matching5;
   if(!four&&!switching5){
    int hp=U16(ram,live+0x10),max=U16(ram,live+14);
    int level=ram[live+0x18];
    if(max<1||max>1024||hp>max||level<1||level>100)continue;
    if(opponent&&!disguised5&&level!=int.Parse(fields[2]))continue;
    if(disguised5){
     fields[2]=level.ToString();
     battlers.Add("active5 "+(6+position/2)+" "+fields[1]);
    }
    // BattleHandlerGen5._readBattleStats: only player stats are exposed.
    // During a switch the battle block can be partially populated.
    if(!opponent&&!transformed5){
     bool complete=true;
     for(int j=0;j<5;j++){
      int stat=U16(ram,live+0xee+2*j);
      if(stat<1||stat>999){complete=false;break;}
     }
     if(complete){
      fields[2]=level.ToString();
      for(int j=0;j<5;j++)fields[5+j]=U16(ram,live+0xee+2*j).ToString();
     }else if(level!=int.Parse(fields[2]))continue;
    }
    fields[4]=max.ToString();fields[10]=hp.ToString();
    if(!transformed5&&!disguised5){
     // A switch can expose an old moveset or a half-written slot.
     // Keep the decoded party moves together until all four live slots agree.
     bool complete=matching5;
     for(int j=0;complete&&j<4;j++){
      int at=live+0x104+14*j,id=U16(ram,at),pp=ram[at+2];
      complete=id<=559&&pp<=64&&(id!=0||pp==0&&fields[12+2*j]=="0");
     }
     if(complete){
      // Keep the verified party moveset for history even when battle moves are replaced.
      for(int j=0;j<4;j++)if(U16(ram,live+0x104+14*j)!=int.Parse(fields[12+2*j])){
       battlers.Add("original5 "+(opponent?6+position/2:slot-2)+" "+fields[1]+" "+fields[0]+" "+fields[29]+" "+String.Join(" ",fields,12,8));
       break;
      }
     }
     if(complete)for(int j=0;j<4;j++){
      int at=live+0x104+14*j;
      fields[12+j*2]=U16(ram,at).ToString();fields[13+j*2]=ram[at+2].ToString();
     }
    }
   }
   int[] offsets=four?new[]{1,2,4,5,3,6,7}:new[]{0,1,2,3,4,5,6};
   if(!switching5&&Array.Exists(offsets,n=>ram[stage+n]>12))continue;
   string condition=null;
   if(four){
    int position4=opponent?6+position/2:slot-2;
    // Battle4 overwrites the party stats and held item for display.
    string original4=String.Join(" ",fields,5,5)+" "+fields[20];
    string liveData=Battle4(ram,stage,member,fields,position4,gravity,recovered,out condition);
    if(liveData!=null){
     battlers.Add("original4 "+position4+" "+fields[1]+" "+fields[0]+" "+fields[29]+" "+original4);
     identities[position]=new Identity4{address=member,pid=uint.Parse(fields[1]),ot=uint.Parse(fields[29])};
     battlers.Add(liveData);
     Volatile4(ram,stage-0x18,volatile4,position);
    }
   }
   // capture.lua uses the species field as its base, 12 bytes past live.
   // Ignore incomplete swaps and the disguised opponent's underlying data.
   else if(matching5){
    int t1=ram[live+0xf8],t2=ram[live+0xf9];
    if(t1<=16&&t2<=16){
     int status=0;
     for(int j=0;j<5;j++)if((ram[live+0x20+4*j]&7)!=0){status=j+1;break;}
     string saved=Condition(ram,member);
     condition=status+saved.Substring(saved.IndexOf(' '));
     // BattleMon in BW overlay 93 and B2W2 overlay 167. SetWeight stores
     // the current hectograms after Autotomize, before ability/item modifiers.
     int weight=U16(ram,live+0x13e),ability=U16(ram,live+0x13c);
     int item=U16(ram,live+0x12),form=ram[live+0x141];
     // Low three bits identify a timed condition. Its counter counts up.
     bool floating=false;
     int effectOffset=position*conditionMoves5.Length;
     if(fields[10]!="0"){
      OngoingConditions5(ram,live,effectOffset,timed5);
      if(ram[live+0x19]<24)battleIds5[position]=ram[live+0x19];
     }
     for(int j=0;j<timedConditions5.Length;j++){
      int index=timedConditions5[j];
      uint word=U32(ram,live+0x1c+4*index);
      int duration=(int)(word>>3&63),move=(int)(word>>9&65535);
      int remaining=duration-ram[live+0xac+index];
      bool targeted=index==13||index==23;
      if((word&7)!=2||duration>turnLimits5[j]||remaining<=0||
         targeted&&(move==0||move>559))continue;
      timed5[effectOffset+j]=remaining*1000+(targeted?move:0);
      if(index==30||index==32)floating=true;
     }
     // BattleMon conditions 16 and 19 use the low three bits of each word.
     bool suppressed=(ram[live+0x5c]&7)!=0;
     bool embargo=(ram[live+0x68]&7)!=0;
     bool itemOff=magicRoom||embargo||(!suppressed&&ability==103);
     // Condition_CheckFloating checks Ingrain and Smack Down first.
     bool grounded=gravity||(ram[live+0x70]&7)!=0||(ram[live+0x98]&7)!=0;
     int disabled=(suppressed?1:0)|(itemOff?2:0)|(grounded?4:!itemOff&&item==278?20:(floating||!itemOff&&item==541)?8:0);
     // IsSubstituteActive in BW and B2W2 reads a u16.
     int substituteHP=live<=ram.Length-0x1f4?U16(ram,live+0x1f2):0;
     if(substituteHP>0&&substituteHP<=255)disabled|=32;
     // HandlerPersimBerry checks condition 6 via BattleMon + 0x1c + 4 * index.
     if((ram[live+0x34]&7)!=0)disabled|=64;
     string extra=weight>=1&&weight<=10000&&ability<=164&&item<=638&&form<32
      ?weight+" "+ability+" "+item+" "+form+" "+disabled:"0";
     if(transformed5&&extra!="0"){
      var copied=new int[13];
      for(int j=0;j<5;j++)copied[j]=U16(ram,live+0xee+2*j);
      for(int j=0;j<4;j++){
       int at=live+0x104+14*j;
       copied[5+2*j]=U16(ram,at);
       copied[6+2*j]=ram[at+2];
      }
      extra+=" "+String.Join(" ",copied);
     }
     if(extra!="0"){
      if(transformed5)copies5[live]=battlers.Count;
      else if(fields[10]!="0")visible5[live]=int.Parse(fields[0]);
     }
     // capture.lua read5 counts from the species field at live+12.
     if(position==1&&active==1&&live<=ram.Length-0x148)wildTurn5=U16(ram,live+0x146);
     battlers.Add("active5 "+(opponent?6+position/2:slot-2)+" "+fields[1]+" "+t1+" "+t2+" "+extra);
    }
   }
   if(opponent)enemyAddresses[position/2]=member;
   if(switching5)mon+=" "+Condition(ram,member);
   else mon=String.Join(" ",fields)+" "+String.Join(" ",Array.ConvertAll(offsets,n=>ram[stage+n].ToString()))+" "+(condition??Condition(ram,member));
   if(!opponent){
    if(position==0)first=slot-2;else if(position==2)second=slot-2;else third=slot-2;
    result[slot]=mon;
   }else if(foeColumns!=null)foeColumns[position/2]=mon;
   else if(position==1)result[8]=mon;
   else if(position==3){
    if(identities[3]!=null)rightFoe4=mon;
    else if(second>=0&&first>=0&&identities[2]==null){
     // Stage-only snapshots can describe a pair but cannot prove a vacancy.
     Array.Resize(ref result,11);
     result[10]="double "+second+" "+mon;
    }
   }
  }
  // TransformSet restores the original species. Corroborate only against
  // this snapshot; PP, HP and held items belong to the user of Transform.
  foreach(var copy in copies5){
   int source=copy.Key,match=0;
   if(U16(ram,source+0x104)==0)continue;
   foreach(var candidate in visible5){
    int at=candidate.Key;
    bool same=ram[source+0x141]==ram[at+0x141]&&U32(ram,source+0x13c)==U32(ram,at+0x13c);
    for(int j=0;same&&j<6;j++)same=U16(ram,source+0xee+2*j)==U16(ram,at+0xee+2*j);
    for(int j=0;same&&j<4;j++)same=U16(ram,source+0x104+14*j)==U16(ram,at+0x104+14*j);
    if(!same)continue;
    if(match!=0){match=0;break;}
    match=candidate.Value;
   }
   if(match>0&&match<=649)battlers[copy.Value]+=" "+match;
  }
  bool double4=four&&(identities[2]!=null||rightFoe4!=null||
   identities[0]!=null&&identities[1]!=null&&FourPositionOrders(ram,root));
  if(double4){
   // A surviving right battler is independent of the opposite trainer's party.
   // Only accept a missing left slot when it is empty or fainted, never mid-switch.
   for(int pos=0;pos<2;pos++){
    if(identities[pos]!=null)continue;
    int b=root-0x18+pos*0xc0;
    if(identities[pos+2]==null||b<0||b>ram.Length-0xc0||
       U16(ram,b)!=0&&U32(ram,b+0x4c)!=0)return rows;
   }
   if(identities[0]==null)first=-1;
   if(identities[1]==null)result[8]="-";
   if(identities[2]==null)second=-1;
   Array.Resize(ref result,11);
   result[10]="double "+second+" "+(rightFoe4??"-");
   battlers.Add("formation4 double");
  }else if(foeColumns!=null){
   // A null pointer denotes an empty column. Never shift the surviving battlers.
   if(first<0&&second<0&&third<0||Array.TrueForAll(foeColumns,v=>v==null))return rows;
   int[] player={first,second,third};
   for(int i=0;i<active;i++){
    if((!multi||i==0)&&player[i]<0&&U32(ram,root+i*stride)!=0)return rows;
    if(foeColumns[i]==null&&U32(ram,root+0x1c+i*stride)!=0)return rows;
   }
   Array.Resize(ref result,9+active);
   result[8]=foeColumns[0]??"-";
   result[10]="double "+second+" "+(foeColumns[1]??"-");
   if(active==3)result[11]="triple "+third+" "+(foeColumns[2]??"-");
   // Rotation also has three visible positions but no triple range rule.
   if(multi||ordinaryTriple||active==2)
    battlers.Add(multi?"formation5 multi"+active:ordinaryTriple?"formation5 triple":"formation5 double");
  }else{
   if(first<0)return rows;
   // A verified switching opponent can equal the party row byte for byte.
   if(enemyAddresses[0]<0){
    if(result.Length<=10||four||U32(ram,root+0x1c)!=0)return rows;
    result[8]="-";
   }
  }
  lastBattle4=identities;
  result[9]=first+rows[9].Substring(rows[9].IndexOf(' '));
  if(timed5!=null&&Array.Exists(timed5,v=>v>0)){
   // An ID is not a party slot. Resolve it only within this frame. On
   // switches, missing partners or duplicate IDs keep just the effect.
   for(int i=0;i<timed5.Length;i++)if(timed5[i]>=65536){
    int id=(timed5[i]>>16)-1,pos=Array.IndexOf(battleIds5,id);
    timed5[i]&=65535;
    if(pos>=0&&pos!=i/conditionMoves5.Length&&pos==Array.LastIndexOf(battleIds5,id))
     timed5[i]|=(pos+1)<<16;
   }
   battlers.Add("volatile5 "+String.Join(" ",timed5));
  }
  if(fieldLine!=null&&(identities[0]!=null||identities[2]!=null)&&(identities[1]!=null||identities[3]!=null)){
   int count=double4||second>=0?4:2;
   FieldEffects4(ram,fieldAt,count,battlers);
   // BattleContext.totalTurns at +0x150, field mask at +0x180.
   if(fieldAt>=0x30){
    uint completed=U32(ram,fieldAt-0x30);
    if(completed<10000)battlers.Add("battle-turn "+(completed+1));
   }
   // SideConditionData.followMeFlag and battlerIdFollowMe. Like the
   // target resolver, ignore a fainted redirector even before flag reset.
   int followMask=0;
   for(int side=0;side<2;side++){
    uint state=U32(ram,fieldAt+0x44+8*side);
    int pos=(int)(state>>21)&3;
    if((state&0x100000)!=0&&(pos&1)==side&&pos<count&&identities[pos]!=null&&
       U32(ram,root-0x18+0xc0*pos+0x4c)>0)followMask|=1<<pos;
   }
   if(followMask!=0)fieldLine+=" "+followMask;
   battlers.Add("volatile4 "+String.Join(" ",Array.ConvertAll(volatile4,n=>n.ToString()),0,count*Volatile4Width));
   battlers.Add(fieldLine);
  }
  // ndstracker MemoryAddresses.enemyTrainerID, relative to the validated
  // opponent party. Do not treat an empty or stale battle buffer as wild.
  int trainerAt=battleBase-(four?(hg?0x4f068-0x440aa:code.StartsWith("CPU")?0x4be5c-0x4189e:0x4cd88-0x42a8e):
   bw?0x26b254-0x2697be:0x53b70-0x5262e);
  int turn5=!four&&battlers.Exists(v=>v.StartsWith("active5 "))?BattleTurn5(ram,root):0;
  if(turn5>0)battlers.Add("battle-turn "+turn5);
  if(!multi&&trainerAt>=0&&trainerAt<=ram.Length-2){
   int trainer=U16(ram,trainerAt);
   if(trainer==0){
    if(!ordinaryTriple&&battlers.Exists(line=>line.StartsWith(four?"active4 6 ":"active5 6 ")))
    {
     battlers.Add("wild-encounter");
     if(turn5==0&&wildTurn5>=0&&wildTurn5<10000)battlers.Add("battle-turn "+(wildTurn5+1));
    }
   }else if(!four||double4||result.Length<=10){
    string[] columns=foeColumns??new[]{result[8]=="-"?null:result[8],rightFoe4};
    string roster=TrainerRoster(ram,trainer,four,battleBase,enemy,columns,enemyAddresses,battlers);
    if(roster!=null)battlers.Add(roster);
   }
  }
  if(battlers.Count>0){
   int start=result.Length;
   Array.Resize(ref result,start+battlers.Count);
   battlers.CopyTo(result,start);
  }
  return result;
 }
 // BW can use a player-relative battle table with the Real96 opponent
 // party. Every occupied column must resolve into the same contiguous team.
 static string TrainerRoster(byte[] ram,int trainer,bool four,int battleBase,int enemy,
                             string[] columns,int[] addresses,List<string> battlers){
  int width=four?236:220,first=Array.FindIndex(columns,s=>s!=null);
  if(first<0)return null;
  int offset=addresses[first]-battleBase;
  int start=offset>=0&&offset<6*width?battleBase:enemy;
  int[] activeHP={-1,-1,-1,-1,-1,-1};
  for(int col=0;col<columns.Length;col++){
   if(columns[col]==null)continue;
   int delta=addresses[col]-start;
   if(delta<0||delta>=6*width||delta%width!=0||activeHP[delta/width]>=0)return null;
   var fields=columns[col].Split();
   string prefix=(four?"active4 ":"active5 ")+(6+col)+" "+fields[1];
   if(!battlers.Exists(s=>s==prefix||s.StartsWith(prefix+" ",StringComparison.Ordinal)))return null;
   activeHP[delta/width]=int.Parse(fields[10]);
  }
  var roster=new List<string>();
  var values=new List<string>();
  var gear=new List<string>();
  int fainted=0;
  for(int i=0;i<6;i++){
   int at=start+i*width;
   if(at<0||at>ram.Length-width)return null;
   string member=Member(ram,at,four?4:5);
   if(member=="-"){
    if(U32(ram,at)!=0||U32(ram,at+4)!=0||Array.FindLastIndex(activeHP,h=>h>=0)>=i)return null;
    break;
   }
   var parts=member.Split();
   if(activeHP[i]==0||activeHP[i]<0&&parts[10]=="0")fainted|=1<<i;
   roster.Add(parts[0]+" "+parts[2]);
   values.Add(String.Join(" ",parts,4,6));
   gear.Add(String.Join(" ",parts,12,9));
  }
  var order=new[]{-1,-1,-1};
  for(int col=0;col<columns.Length;col++)if(columns[col]!=null)order[col]=(addresses[col]-start)/width;
  battlers.Add("trainer-active "+String.Join(" ",order));
  battlers.Add("trainer-gear "+trainer+" "+String.Join(" ",gear));
  battlers.Add("trainer-stats "+trainer+" "+String.Join(" ",values));
  return "trainer-party "+trainer+" "+fainted+" "+String.Join(" ",roster);
 }
 // Both RPC versions use the same local read packet. Negotiate once per socket.
 internal sealed class AzaharReader {
  readonly UdpClient client;
  int version,id;
  internal AzaharReader(UdpClient client){this.client=client;}
  byte[] Packet(int protocol,int address,int length){
   var request=new byte[24];
   Buffer.BlockCopy(new[]{protocol,++id,1,8,address,length},0,request,0,24);
   client.Send(request,request.Length);
   IPEndPoint source=null;
   var response=client.Receive(ref source);
   if(response.Length!=length+16||U32(response,0)!=protocol||U32(response,4)!=id||U32(response,8)!=1||U32(response,12)!=length)
    throw new InvalidDataException();
   version=protocol;
   return response;
  }
  internal byte[] Read(int address,int length){
   if(version==0){
    try{return Packet(2,address,length);}
    catch(SocketException ex){if(ex.SocketErrorCode!=SocketError.TimedOut)throw;}
    catch(InvalidDataException){}
    return Packet(1,address,length);
   }
   if(version==2||length<=1024)return Packet(version,address,length);
   var result=new byte[16+length];
   for(int offset=0;offset<length;offset+=1024){
    int count=Math.Min(1024,length-offset);
    Buffer.BlockCopy(Packet(1,address+offset,count),16,result,16+offset,count);
   }
   return result;
  }
 }
 // PKMN-NTR LookupTable and PKHeX PlayerBag6/7. RPC payload starts at byte 16.
 // PKMN-NTR DayCare1Offset points to the stored Pokemon, not the occupied flag.
 static string CtrCare(string prefix,Func<int,int,byte[]> read){
  int g=prefix.StartsWith("EK")?0:prefix.StartsWith("EC")?1:prefix.StartsWith("BN")?2:3;
  int start=new[]{0x8c7ff4c-8,0x8c88180-8,0x3313ec01-1,0x3307b011-1}[g];
  int stride=g<2?240:233,egg=g<2?480:472;
  var values=new List<uint>();
  for(int site=0;site<(g==1?2:1);site++){
   var raw=read(start+site*496,egg+1);
   if(raw==null||raw.Length<17+egg||raw[16]>1||raw[16+stride]>1||raw[16+egg]>1)return null;
   for(int i=0;i<2;i++){
    int slot=16+i*stride;
    values.Add(raw[slot]);
    uint exp=g<2&&raw[slot]==1?U32(raw,slot+4):0;
    if(exp>999999999)return null;
    values.Add(exp);
   }
   values.Add(raw[16+egg]);
   for(int i=0;i<2;i++){
    int slot=16+i*stride;
    values.Add(raw[slot]==1?(uint)CareSpecies(raw,slot+(g<2?8:1),g<2?6:7):0);
   }
  }
  return "care "+String.Join(" ",values);
 }
 static int CtrBagBase(int g){
  return new[]{0x8c67564,0x8c6ec70,0x330d5934,0x33011934}[g];
 }
 static int CtrStones(string prefix,Func<int,int,byte[]> read){
  int g=prefix.StartsWith("EK")?0:prefix.StartsWith("EC")?1:prefix.StartsWith("BN")?2:3;
  int start=CtrBagBase(g),bytes=(g<2?400:g==2?430:427)*4,mask=0;
  // Read the normal item pocket only. Gen VII packs quantity, order and flags.
  for(int offset=0;offset<bytes;offset+=512){
   int size=Math.Min(512,bytes-offset);
   var raw=read(start+offset,size);
   if(raw==null||raw.Length!=16+size)return 0;
   for(int i=16;i<raw.Length;i+=4){
    uint value=U32(raw,i);
    int item=g<2?U16(raw,i):(int)(value&1023);
    int bit=item>=80&&item<=85?item-80:item>=107&&item<=109?item-101:g>=2&&item==849?9:-1;
    if(bit<0)continue;
    int qty=g<2?U16(raw,i+2):(int)((value>>10)&1023);
    if(qty==0)continue;
    if(qty>999||(mask&(1<<bit))!=0)return 0;
    mask|=1<<bit;
   }
  }
  return mask;
 }
 static string CtrMedicine(int g,Func<int,int,byte[]> read){
  int medicine=CtrBagBase(g)+new[]{0x968,0x970,0xb48,0xb74}[g];
  int slots=new[]{64+64,64+64,64+72,60+67}[g];
  var raw=read(medicine,slots*4);
  if(raw==null||raw.Length<16+slots*4)return "";
  var list=new List<string>();
  var seen=new HashSet<int>();
  for(int i=16;i<16+slots*4;i+=4){
   uint v=U32(raw,i);
   int item=g<2?U16(raw,i):(int)(v&1023),qty=g<2?U16(raw,i+2):(int)((v>>10)&1023);
   if(item==0||qty==0)continue;
   int heal=Medicine(item);
   if(item==708||item==709||g>=2&&(item==504||item==852))heal=0;
   if(heal==int.MinValue)continue;
   if(qty>999||!seen.Add(item))return "";
   if(g>=2){
    if(item==25||item==35)heal=120;
    if(item==26)heal=60;
    if(item==30)heal=30;
    if(item==31)heal=50;
    if(item==32)heal=70;
    if(item==34)heal=60;
    if(item>=159&&item<=163)heal=-4;
   }
   list.Add(item+" "+qty+" "+heal);
  }
  return " "+list.Count+(list.Count==0?"":" "+String.Join(" ",list));
 }
 // PKHeX Records.RecordList_6 / RecordList_7, excluding the four existing pages.
 internal static readonly RecordField5[] ExtraFields6={
  new RecordField5(2,"Storyline Completed Time"),
  new RecordField5(3,"Times Bicycled"),
  new RecordField5(37,"Tips at Restaurant: ★☆☆"),
  new RecordField5(38,"Tips at Restaurant: ★★☆"),
  new RecordField5(39,"Tips at Restaurant: ★★★"),
  new RecordField5(40,"Tips at Restaurant: Sushi High Roller"),
  new RecordField5(41,"Tips at Café 1"),
  new RecordField5(42,"Tips at Café 2"),
  new RecordField5(43,"Tips at Café 3"),
  new RecordField5(44,"Tips at Cameraman"),
  new RecordField5(45,"Tips at Drink Vendors"),
  new RecordField5(46,"Tips at Poet"),
  new RecordField5(47,"Tips at Furfrou Trimmer"),
  new RecordField5(48,"Tips at Battle Maison 1"),
  new RecordField5(49,"Tips at Battle Maison 2"),
  new RecordField5(50,"Tips at Battle Maison 3"),
  new RecordField5(51,"Tips at Battle Maison 4"),
  new RecordField5(52,"Tips at Maid"),
  new RecordField5(53,"Tips at Butler"),
  new RecordField5(54,"Tips at Scary House"),
  new RecordField5(55,"Tips at Traveling Minstrel"),
  new RecordField5(56,"Tips at Special BGM 1"),
  new RecordField5(57,"Tips at Special BGM 2"),
  new RecordField5(58,"Tips at Frieser Furfrou"),
  new RecordField5(64,"Total Pokemiles Received"),
  new RecordField5(65,"Total Pokemiles sent to PGL"),
  new RecordField5(66,"Total Super Training Attempts"),
  new RecordField5(67,"Total Super Training Cleared"),
  new RecordField5(68,"IV Judge Evaluations"),
  new RecordField5(69,"Trash Cans inspected"),
  new RecordField5(70,"Inverse Battles"),
  new RecordField5(71,"Maison Battles"),
  new RecordField5(72,"Times changed character clothing"),
  new RecordField5(73,"Times changed character hairstyle"),
  new RecordField5(74,"Berries harvested"),
  new RecordField5(75,"Berry Field mutations"),
  new RecordField5(76,"PR Videos"),
  new RecordField5(77,"Friend Safari Encounters"),
  new RecordField5(78,"O-Powers Used"),
  new RecordField5(79,"Secret Base Updates"),
  new RecordField5(80,"Secret Base Flags Captured"),
  new RecordField5(81,"Contests Participated Count"),
  new RecordField5(82,"GTS Trades"),
  new RecordField5(83,"Wonder Trades"),
  new RecordField5(84,"Steps Sneaked"),
  new RecordField5(85,"Multiplayer Contests"),
  new RecordField5(86,"Pokeblocks used"),
  new RecordField5(87,"Times AreaNav Used"),
  new RecordField5(88,"Times DexNav Used"),
  new RecordField5(89,"Times BuzzNav Used"),
  new RecordField5(90,"Times PlayNav Used"),
  new RecordField5(100,"Champion Title Defense"),
  new RecordField5(101,"Times rested at home"),
  new RecordField5(102,"Times Splash used"),
  new RecordField5(103,"Times Struggle used"),
  new RecordField5(104,"Moves used with No Effect"),
  new RecordField5(105,"Own Fainted Pokémon"),
  new RecordField5(106,"Times attacked ally in battle"),
  new RecordField5(107,"Failed Run Attempts"),
  new RecordField5(108,"Wild encounters that fled"),
  new RecordField5(109,"Failed Fishing Attempts"),
  new RecordField5(110,"Pokemon Defeated (Highest)"),
  new RecordField5(111,"Pokemon Defeated (Today)"),
  new RecordField5(112,"Pokemon Caught (Highest)"),
  new RecordField5(113,"Pokemon Caught (Today)"),
  new RecordField5(114,"Trainers Battled (Highest)"),
  new RecordField5(115,"Trainers Battled (Today)"),
  new RecordField5(116,"Pokemon Evolved (Highest)"),
  new RecordField5(117,"Pokemon Evolved (Today)"),
  new RecordField5(118,"Fossils Restored"),
  new RecordField5(119,"Sweet Scent Encounters"),
  new RecordField5(120,"Battle Institute Tests"),
  new RecordField5(121,"Battle Institute Rank"),
  new RecordField5(122,"Battle Institute Score"),
  new RecordField5(123,"Last Tip at Restaurant: ★☆☆"),
  new RecordField5(124,"Last Tip at Restaurant: ★★☆"),
  new RecordField5(125,"Last Tip at Restaurant: ★★★"),
  new RecordField5(126,"Last Tip at Restaurant: Sushi High Roller"),
  new RecordField5(127,"Last Tip at Café 1"),
  new RecordField5(128,"Last Tip at Café 2"),
  new RecordField5(129,"Last Tip at Café 3"),
  new RecordField5(130,"Last Tip at Cameraman"),
  new RecordField5(131,"Last Tip at Drink Vendors"),
  new RecordField5(132,"Last Tip at Poet"),
  new RecordField5(133,"Last Tip at Furfrou Trimmer"),
  new RecordField5(134,"Last Tip at Battle Maison 1"),
  new RecordField5(135,"Last Tip at Battle Maison 2"),
  new RecordField5(136,"Last Tip at Battle Maison 3"),
  new RecordField5(137,"Last Tip at Battle Maison 4"),
  new RecordField5(138,"Last Tip at Maid"),
  new RecordField5(139,"Last Tip at Butler"),
  new RecordField5(140,"Last Tip at Scary House"),
  new RecordField5(141,"Last Tip at Traveling Minstrel"),
  new RecordField5(142,"Last Tip at Special BGM 1"),
  new RecordField5(143,"Last Tip at Special BGM 2"),
  new RecordField5(144,"Last Tip at Frieser Furfrou"),
  new RecordField5(145,"Photos Taken"),
  new RecordField5(146,"Times used Fly"),
  new RecordField5(147,"Battle Maison Streak: Singles"),
  new RecordField5(148,"Battle Maison Streak: Doubles"),
  new RecordField5(149,"Battle Maison Streak: Triples"),
  new RecordField5(150,"Battle Maison Streak: Rotation"),
  new RecordField5(151,"Battle Maison Streak: Multi"),
  new RecordField5(152,"Loto-ID Wins"),
  new RecordField5(153,"PP Ups used"),
  new RecordField5(154,"PSS Passerby Count (Today)"),
  new RecordField5(155,"Amie Used"),
  new RecordField5(156,"Roller Skate Count: Spin Left"),
  new RecordField5(157,"Roller Skate Count: Spin Right"),
  new RecordField5(158,"Roller Skate Count: Running Start"),
  new RecordField5(159,"Roller Skate Count: Parallel Swizzle"),
  new RecordField5(160,"Roller Skate Count: Drift-and-dash"),
  new RecordField5(161,"Roller Skate Count: 360 right"),
  new RecordField5(162,"Roller Skate Count: 360 left"),
  new RecordField5(163,"Roller Skate Count: Flips"),
  new RecordField5(164,"Roller Skate Count: Cosmic Flips"),
  new RecordField5(165,"Roller Skate Count: Grind"),
  new RecordField5(166,"Roller Skate Count: Combos"),
  new RecordField5(167,"Fishing Chains"),
  new RecordField5(168,"Secret Base Battles in your base"),
  new RecordField5(169,"Secret Base Battles in another base"),
  new RecordField5(170,"Contest Spectacular Photos taken"),
  new RecordField5(171,"Times used Soaring in the Sky"),
  new RecordField5(172,"Times used Dive"),
  new RecordField5(173,"Times used Sky Holes"),
  new RecordField5(174,"Times healed by Mom"),
  new RecordField5(175,"Times used Escape Rope"),
  new RecordField5(176,"Times used Dowsing Machine"),
  new RecordField5(177,"Trainer's Eye Rematches"),
  new RecordField5(179,"Shiny Pokémon Encountered"),
  new RecordField5(180,"Trick House Clears"),
  new RecordField5(181,"Eon Ticket 1 (SpotPass)"),
  new RecordField5(182,"Eon Ticket 2 (Mystery Gift)"),
 };
 internal static readonly RecordField5[] ExtraFields7={
  new RecordField5(2,"Storyline Completed Time"),
  new RecordField5(18,"Mart Stack Purchases"),
  new RecordField5(39,"Poke Beans Collected"),
  new RecordField5(40,"Battle Tree Challenges"),
  new RecordField5(41,"Z-Moves Used"),
  new RecordField5(42,"Balls Used"),
  new RecordField5(43,"Items Thieved"),
  new RecordField5(44,"Moves Used"),
  new RecordField5(45,"Levels Raised"),
  new RecordField5(46,"Ran From Battles"),
  new RecordField5(47,"Rock Smash Items"),
  new RecordField5(48,"Medicine Used"),
  new RecordField5(49,"Pay Day Money Received"),
  new RecordField5(50,"Total Thumbs-Ups"),
  new RecordField5(51,"Times Twirled (Pirouette)"),
  new RecordField5(52,"Record Thumbs-ups"),
  new RecordField5(53,"Pokemon Petted"),
  new RecordField5(54,"Poké Pelago Visits"),
  new RecordField5(55,"Poké Pelago Bean Trades"),
  new RecordField5(56,"Poké Pelago Tapped Pokémon"),
  new RecordField5(57,"Poké Pelago Bean Stacks put in Crate"),
  new RecordField5(58,"Poké Pelago Levels Gained"),
  new RecordField5(59,"Poké Pelago Friendship Increased"),
  new RecordField5(60,"Poké Pelago Eggs Hatched"),
  new RecordField5(62,"Battle Video QR Teams Scanned"),
  new RecordField5(63,"Battle Videos Watched"),
  new RecordField5(64,"Battle Videos Rebattled"),
  new RecordField5(65,"RotomDex Interactions"),
  new RecordField5(66,"Guests Interacted With"),
  new RecordField5(67,"Berry Piles (not full) Collected"),
  new RecordField5(68,"Berry Piles (full) Collected"),
  new RecordField5(69,"Items Reeled In"),
  new RecordField5(70,"Roto Lotos"),
  new RecordField5(72,"Stickers Collected"),
  new RecordField5(73,"Mantine Surf BP Earned"),
  new RecordField5(74,"Battle Agency Wins"),
  new RecordField5(100,"Champion Title Defense"),
  new RecordField5(101,"Times rested at home"),
  new RecordField5(102,"Times Splash used"),
  new RecordField5(103,"Times Struggle used"),
  new RecordField5(104,"Moves used with No Effect"),
  new RecordField5(105,"Own Fainted Pokémon"),
  new RecordField5(106,"Times attacked ally in battle"),
  new RecordField5(107,"Failed Run Attempts"),
  new RecordField5(108,"Wild encounters that fled"),
  new RecordField5(109,"Failed Fishing Attempts"),
  new RecordField5(110,"Pokemon Defeated (Highest)"),
  new RecordField5(111,"Pokemon Defeated (Today)"),
  new RecordField5(112,"Pokemon Caught (Highest)"),
  new RecordField5(113,"Pokemon Caught (Today)"),
  new RecordField5(114,"Trainers Battled (Highest)"),
  new RecordField5(115,"Trainers Battled (Today)"),
  new RecordField5(116,"Pokemon Evolved (Highest)"),
  new RecordField5(117,"Pokemon Evolved (Today)"),
  new RecordField5(118,"Fossils Restored"),
  new RecordField5(119,"Photos Rated"),
  new RecordField5(120,"Best (Super) Singles Streak"),
  new RecordField5(121,"Best (Super) Doubles Streak"),
  new RecordField5(122,"Best (Super) Multi Streak"),
  new RecordField5(123,"Loto-ID Wins"),
  new RecordField5(124,"PP Raised"),
  new RecordField5(125,"Amie Used"),
  new RecordField5(126,"Fishing Chains"),
  new RecordField5(127,"Shiny Pokémon Encountered"),
  new RecordField5(128,"Missions Participated In"),
  new RecordField5(129,"Facilities Hosted"),
  new RecordField5(130,"QR Code Scans"),
  new RecordField5(131,"Moves learned with TMs"),
  new RecordField5(132,"Café Drinks Bought"),
  new RecordField5(133,"Trainer Card Photos Taken"),
  new RecordField5(134,"Evolutions Cancelled"),
  new RecordField5(135,"SOS Battle Allies Called"),
  new RecordField5(136,"Friendship Raised"),
  new RecordField5(137,"Battle Royal Dome Battles"),
  new RecordField5(138,"Items Picked Up after Battle"),
  new RecordField5(139,"Ate in Malasadas Shop"),
  new RecordField5(140,"Hyper Trainings Received"),
  new RecordField5(141,"Dishes eaten in Battle Buffet"),
  new RecordField5(142,"Pokémon Refresh Accessed"),
  new RecordField5(143,"Pokémon Storage System Log-outs"),
  new RecordField5(144,"Lomi Lomi Massages"),
  new RecordField5(145,"Times laid down in Ilima's Bed"),
  new RecordField5(146,"Times laid down in Guzma's Bed"),
  new RecordField5(147,"Times laid down in Kiawe's Bed"),
  new RecordField5(148,"Times laid down in Lana's Bed"),
  new RecordField5(149,"Times laid down in Mallow's Bed"),
  new RecordField5(150,"Times laid down in Olivia's Bed"),
  new RecordField5(151,"Times laid down in Hapu's Bed"),
  new RecordField5(152,"Times laid down in Lusamine's Bed"),
  new RecordField5(153,"Ambush/Smash post-battle items received"),
  new RecordField5(154,"Rustling Tree Encounters"),
  new RecordField5(155,"Ledges Jumped Down"),
  new RecordField5(156,"Water Splash Encounters"),
  new RecordField5(157,"Sand Cloud Encounters"),
  new RecordField5(158,"Outfit Changes"),
  new RecordField5(159,"Battle Royal Dome Wins"),
  new RecordField5(160,"Pelago Treasure Hunts"),
  new RecordField5(161,"Pelago Training Sessions"),
  new RecordField5(162,"Pelago Hot Spring Sessions"),
  new RecordField5(163,"Special QR 1"),
  new RecordField5(164,"Special QR 2"),
  new RecordField5(165,"Special QR Code Scans"),
  new RecordField5(166,"Island Scans"),
  new RecordField5(167,"Rustling Bush Encounters"),
  new RecordField5(168,"Fly Shadow Encounters"),
  new RecordField5(169,"Rustling Grass Encounters"),
  new RecordField5(170,"Dirt Cloud Encounters"),
  new RecordField5(171,"Wimpod Chases"),
  new RecordField5(172,"Berry Tree Battles won"),
  new RecordField5(173,"Bubbling Spot Encounters/Items"),
  new RecordField5(174,"Times laid down in Own Bed"),
  new RecordField5(175,"Catch a lot of Pokémon!"),
  new RecordField5(176,"Trade Pokémon at the GTS!"),
  new RecordField5(177,"Hatch a lot of Eggs!"),
  new RecordField5(178,"Harvest Poké Beans!"),
  new RecordField5(179,"Get high scores with your Poké Finder!"),
  new RecordField5(180,"Find Pokémon using Island Scan!"),
  new RecordField5(181,"Catch Crabrawler!"),
  new RecordField5(182,"Defend your Champion title!"),
  new RecordField5(183,"Fish Pokémon at rare spots!"),
  new RecordField5(184,"Battle Royal!"),
  new RecordField5(185,"Try your luck!"),
  new RecordField5(186,"Get BP at the Battle Tree!"),
  new RecordField5(187,"Catch a lot of Pokémon!"),
  new RecordField5(188,"Ultra Wormhole Travels"),
  new RecordField5(189,"Mantine Surf Plays"),
  new RecordField5(190,"Photo Club Photos saved"),
  new RecordField5(191,"Battle Agency Battles"),
  new RecordField5(195,"Photo Club Sticker usage"),
  new RecordField5(196,"Photo Club Photo Shoots"),
  new RecordField5(197,"Highest Wormhole Travel Distance"),
  new RecordField5(198,"Highest Mantine Surf BP Earned"),
 };
 internal static bool HasCtrRecord(string game,int id){
  if(game.StartsWith("EK"))return !(id>=79&&id<=90||id>=168);
  if(game.StartsWith("EC"))return !(id>=37&&id<=58||id>=72&&id<=73||id>=75&&id<=77||id>=123&&id<=145||id>=156&&id<=166);
  if(game.StartsWith("BN"))return !(id>=70&&id<100||id>=188);
  return true;
 }
 // PKHeX RecordBlock6 / Records.MaxByType. Storage width alone isn't the limit.
 internal static uint CtrRecordLimit(string game,int id){
  if(id<0||id>=200)return 0;
  bool xy=game.StartsWith("EK"),ao=game.StartsWith("EC");
  if(xy||ao){
   if(id==121||ao&&id>=180&&id<=182)return 7;
   if(id==167)return 999;
   if(id>=123&&id<=144||ao&&id>=168&&id<=179)return 65535;
   if(id==59||id==60)return 99999;
   if(id==63)return 9999999;
   if(id>=7&&id<=9||id>=31&&id<=33||id>=(xy?79:91)&&id<100)return 999999;
  }else{
   bool sm=game.StartsWith("BN");
   if(id==126)return 999;
   if(!sm&&(id>=192&&id<=194||id==197))return 65535;
   if(id==66)return 9999999;
   if(id>=6&&id<=8||id>=24&&id<=26||id>=41&&id<=43||id==47||id==48||
      id>=51&&id<=69||id>=(sm?70:75)&&id<100)return 999999;
  }
  return id<100?999999999u:9999u;
 }
 static uint CtrRecord(byte[] block,int start,int id){
  return id<100?U32(block,start+4*id):(uint)U16(block,start+400+2*(id-100));
 }
 static string AdditionalCtrStats(byte[] block,int start,RecordField5[] fields,string game){
  if(block.Length-start<600)return "";
  // Preserve fixed column indices, but never interpret another game's fields.
  var values=new uint[fields.Length];
  for(int i=0;i<fields.Length;i++){
   int id=fields[i].id;
   if(!HasCtrRecord(game,id))continue;
   values[i]=CtrRecord(block,start,id);
   if(values[i]>CtrRecordLimit(game,id))return "";
  }
  return " "+String.Join(" ",values);
 }
 static bool ValidBattles7(byte[] block,int start,bool requireBattles){
  Func<int,uint> get=i=>U32(block,start+4*i);
  long battles=get(4)+0L+get(5);
  return get(0)>0&&(!requireBattles||get(1)>0&&battles>0)&&get(7)<=get(6)&&battles<=get(3)&&
   get(13)+0L+get(14)<=get(12)&&get(16)+0L+get(17)<=get(15);
 }
 // Zero FC spent is a weak anchor. Require a complete, unique record block.
 static bool UnspentRecords7(string game,byte[] block,int start){
  if(block.Length-start<600||!ValidBattles7(block,start,true))return false;
  for(int id=0;id<200;id++){
   if(HasCtrRecord(game,id)&&CtrRecord(block,start,id)>CtrRecordLimit(game,id))return false;
  }
  return true;
 }
 // SaveBlockAccessor7SM/USUM: blocks 21..27 occupy at least 0x18D74
 // bytes, and 28..32 at least 0x1594. Allow for alignment in RAM.
 // JoinFesta7: total FC = current FC + RecordList_7[38].
 static string CtrRecords7(string game,int rewards,uint current,uint total,Func<int,int,byte[]> read){
  if(current>total||total>=9999999)return "";
  const int span=0xA8+39*4;
  var block=read(rewards-0x508+0x18D74,0xA8+600);
  if(block==null||block.Length<16+span)return "";
  int start=-1;
  for(int pos=16;pos<=16+0xA8;pos+=4){
   if(U32(block,pos+38*4)!=total-current)continue;
   if(current==total&&!UnspentRecords7(game,block,pos))continue;
   if(start>=0)return "";
   start=pos;
  }
  if(start<0||!ValidBattles7(block,start,false))return "";
  Func<int,uint> get=i=>U32(block,start+4*i);
  var values=new List<uint>();
  foreach(int id in new[]{1,0,3,4,5,6,8,9,7,10,19,20,11,12,13,14,15,16,17}){
   uint value=get(id);
   if(value>CtrRecordLimit(game,id))return "";
   values.Add(value);
  }
  // RecordList_7 entries through Festival Coins Spent are in the same
  // verified snapshot. Keep the overview if the optional fields are invalid.
  var extra=new List<uint>();
  foreach(int id in new[]{21,22,23,29,27,28,24,33,34,35,25,26,30,31,32,36,37,38}){
   uint value=get(id);
   if(value>CtrRecordLimit(game,id))return " "+String.Join(" ",values);
   extra.Add(value);
  }
  values.AddRange(extra);
  return " "+String.Join(" ",values)+AdditionalCtrStats(block,start,ExtraFields7,game);
 }
 static string CtrSummary(string prefix,string[] rows,Func<int,int,byte[]> read){
  int g=prefix.StartsWith("EK")?0:prefix.StartsWith("EC")?1:prefix.StartsWith("BN")?2:3;
  int owner=new[]{0x8c79c3c,0x8c81340,0x330d67d0,0x33012818}[g];
  int clock=new[]{0x8ce2814,0x8cfbd88,0x34197648,0x33f8127c}[g];
  int wallet=new[]{0x8c6a6ac,0x8c71dc0,0x330d8fc0,0x33015210}[g];
  int points=new[]{0x34,0x28,0x118,0x118}[g];
  int rewards=new[]{0x8c82ba0,0x8c8b36c,0x33124d58,0x33061168}[g];
  // Trainer identity is independent of optional bag and statistics reads.
  rows[1]=U32(read(owner,4),16).ToString();
  int badges=-1;
  if(g<2){
   try{
    var badgeData=read(g==0?0x8c6a6a0:0x8c6ddd4,2);
    if(badgeData!=null&&badgeData.Length>=18)badges=badgeData[16];
   }
   catch(SocketException){}catch(InvalidDataException){}
  }
  string supplies="";
  try{supplies=CtrMedicine(g,read);}
  catch(SocketException){}catch(InvalidDataException){}
  rows[9]="-1 "+badges+supplies;
  var cash=read(wallet,points+4);
  if(cash==null||cash.Length<16+points+4)return null;
  // Misc6XY / Misc6AO keep a badge copy four bytes after money.
  if(g<2&&badges<0)rows[9]="-1 "+cash[20]+supplies;
  // Misc7 packs 15 passport stamps between unrelated flags.
  if(g>=2)rows[9]="-1 "+((U32(cash,20)>>4)&0x7fff)+supplies;
  var time=read(clock,4);
  if(time==null||time.Length<20)return null;
  uint money=U32(cash,16),bp=g<2?(uint)U16(cash,16+points):U32(cash,16+points);
  if(time[18]>=60||time[19]>=60||money>9999999||bp>9999)return null;
  int seconds=U16(time,16)*3600+time[18]*60+time[19];
  var reward=read(rewards,g<2?4:8);
  if(reward==null||reward.Length<(g<2?20:24))return null;
  uint current=U32(reward,16),total=g<2?0:U32(reward,20);
  if(current>999999999||total>999999999)return null;
  string summary="stats "+seconds+" "+money+" "+bp+" "+current+(g<2?"":" "+total);
  if(g<2){
   // PKMN-NTR TrainerPokeMilesOffset is PKHeX RecordList_6 entry 63.
   // Recheck that anchor in the same sample before exposing nearby records.
   try{
    var block=read(rewards-63*4,600);
    if(block==null||block.Length<272||U32(block,16+63*4)!=current)return summary;
    var extra=new List<uint>();
    foreach(int record in new[]{1,0,4,5,6,7,9,10}){
     uint value=U32(block,16+4*record);
     if(value>CtrRecordLimit(prefix,record))return summary;
     extra.Add(value);
    }
    summary+=" "+String.Join(" ",extra);
    // Append complete groups only, preserving earlier pages on invalid data.
    extra.Clear();
    foreach(int record in new[]{8,11,25,27,12,13,14,15,16,17,18,19}){
     uint value=U32(block,16+4*record);
     if(value>CtrRecordLimit(prefix,record))return summary;
     extra.Add(value);
    }
    summary+=" "+String.Join(" ",extra);
    extra.Clear();
    foreach(int record in new[]{20,21,22,23,24,26,28,29,30,31,34,35,32,33,59,60,61,62}){
     uint value=U32(block,16+4*record);
     if(value>CtrRecordLimit(prefix,record))return summary;
     extra.Add(value);
    }
    summary+=" "+String.Join(" ",extra)+AdditionalCtrStats(block,16,ExtraFields6,prefix);
   }catch(SocketException){}catch(InvalidDataException){}
  }
  if(g>=2){
   try{summary+=CtrRecords7(prefix,rewards,current,total,read);}
   catch(SocketException){}catch(InvalidDataException){}
  }
  return summary;
 }
 static string CtrSlot(byte[] block,int gen,out int gender){
  if(block==null||block.Length<382)throw new InvalidDataException();
  var raw=new byte[254];
  Buffer.BlockCopy(block,16,raw,0,232);
  Buffer.BlockCopy(block,16+344,raw,232,22);
  return MemberWithGender(raw,0,gen,false,out gender);
 }
 // Citra-Tracker-v2 and CitraRNG use different party bases on Gen VI.
 // Resolve one complete roster, never splice individual slots across builds.
 static void CtrTeam(string prefix,Func<int,int,byte[]> read,string[] team,int[] genders,uint[] constants){
  bool xy=prefix.StartsWith("EK"),ao=prefix.StartsWith("EC");
  int gen=xy||ao?6:7;
  int party=xy?0x8ce1ce8:ao?0x8cf727c:prefix.StartsWith("BN")?0x34195e10:0x33f7fa44;
  int fallback=xy?0x8ce1cf8:ao?0x8cfb26c:0;
  for(;;){
   var rows=new string[6];
   var sex=new int[6];
   var ids=new uint[6];
   try{
    for(int i=0;i<6;i++){
     var block=read(party+484*i,366);
     rows[i]=CtrSlot(block,gen,out sex[i]);
     if(rows[i]!="-")ids[i]=U32(block,16);
    }
    if(fallback==0||Array.Exists(rows,r=>r!="-")){
     Array.Copy(rows,0,team,2,6);
     Array.Copy(sex,genders,6);
     Array.Copy(ids,constants,6);
     return;
    }
   }catch(InvalidDataException){if(fallback==0)throw;}
   party=fallback;fallback=0;
  }
 }
 // Citra-Tracker-v2 getaddresses: wild roster, trainer roster, active species, PP.
 static readonly int[][] ctrBattles={
  new[]{142622412,142625484,138545352,136331232,136338160},
  new[]{0x8cf727c-6000000+815420,0x8cf727c-6000000+812536,0x8cf727c-0xaf2f5c+0x22ea60,0x8cf727c-0xaf2f5c-20,0x8cf727c-0xaf2f5c-20+6928},
  new[]{0x34195e10-30000000+5702188,0x33f7fa44-30000000+7998364,0x34195e10-68732064+68472752,0x34195e10-68732064-34,0x34195e10-68732064-34},
  new[]{0x33f7fa44-30000000+7011648,0x33f7fa44-30000000+7113628,0x33f7fa44-0x3f760d4+66286592,0x33f7fa44-0x3f760d4-34,0x33f7fa44-0x3f760d4-34}
 };
 static string CtrBattleRow(string row,byte[] buffer){
  // Citra-Tracker-v2: seven stages precede PP by 20 bytes. Each
  // 14-byte move record starts its PP pair with current, maximum.
  if(buffer==null||buffer.Length<80)return row;
  var fields=row.Split();
  if(fields.Length!=34)return row;
  bool populated=false;
  var stages=new string[7];
  for(int i=0;i<7;i++){
   byte stage=buffer[16+i];
   if(stage>12)return row;
   populated|=stage!=0;
   stages[i]=stage.ToString();
  }
  if(!populated)return row;
  for(int i=0;i<4;i++){
   int pp=buffer[36+14*i],max=buffer[37+14*i];
   if(max>64||pp>max||(fields[12+i*2]=="0")!=(max==0))return row;
   fields[13+i*2]=pp.ToString();
  }
  return String.Join(" ",fields,0,32)+" "+String.Join(" ",stages)+" "+fields[32]+" "+fields[33];
 }
 static string CtrLiveMember(string row,int pp,int gen,Func<int,int,byte[]> read,bool requireVitals=false){
  var vitals=read(pp-(gen==6?266:496),11);
  int max=U16(vitals,16),hp=U16(vitals,18),level=vitals[26];
  if(max<1||max>1024||hp>max||level<1||level>100)return requireVitals?"-":row;
  var fields=row.Split();
  fields[2]=level.ToString();fields[4]=max.ToString();fields[10]=hp.ToString();
  // Citra-Tracker-v2 reads the type pair at PP-24/PP-26. The
  // temporary ability is at PP-258 in Gen VI and PP+54 in Gen VII.
  int before=gen==6?24:26;
  var battle=read(pp-before,gen==6?68:81);
  var slice=new byte[80];
  Buffer.BlockCopy(battle,16+before-20,slice,16,64);
  string original=String.Join(" ",fields);
  string current=CtrBattleRow(original,slice);
  if(current==original)return current;
  int first=battle[16],second=battle[17],skill=gen==6?vitals[24]:battle[16+before+54];
  if(first>17||second>17||skill<1||skill>(gen==6?191:233))return current;
  return current+" "+first+" "+second+" "+skill;
 }
 static string[] CtrAllies(string[] team,int group,int kind,int count,Func<int,int,byte[]> read){
  // Citra-Tracker-v2 battle party order can differ from the overworld order.
  int roster=ctrBattles[group][kind]+(kind==0&&(group==0||group==2)?2980:-2980);
  int gen=group<2?6:7;
  var result=(string[])team.Clone();
  var used=new bool[8];
  var sampled=new CtrCandidate[count];
  for(int i=0;i<count;i++){
   int sex,address=roster+i*484;
   var block=read(address,366);
   var row=CtrSlot(block,gen,out sex);
   if(row=="-")return team;
   sampled[i]=new CtrCandidate{address=address,row=row,sex=sex,ec=U32(block,16)};
   var member=row.Split();
   int slot=-1;
   for(int j=2;j<8;j++){
    if(team[j]=="-")continue;
    var original=team[j].Split();
    if(original[0]!=member[0]||original[1]!=member[1]||original[3]!=member[3]||original[29]!=member[29])continue;
    if(slot!=-1)return team;
    slot=j;
   }
   if(slot<0||used[slot])return team;
   used[slot]=true;
   // Use the checksum-verified battle copy for held items, status and PP.
   // Keep overworld order, and publish only after the whole roster matches.
   result[slot]=CtrLiveMember(row,ctrBattles[group][3+kind]+i*(gen==6?580:816),gen,read);
  }
  // A mid-read reorder can otherwise publish another slot's HP and stages.
  foreach(var ally in sampled)if(!ally.Verify(gen,false,read))return team;
  return result;
 }
 sealed class CtrCandidate {
  internal int address,pp,sex;
  internal uint ec;
  internal string row;
  internal bool Alive{get{return row.Split()[10]!="0";}}
  internal bool Verify(int gen,bool checkHP,Func<int,int,byte[]> read){
   var block=read(address,366);
   int gender;
   if(U32(block,16)!=ec||CtrSlot(block,gen,out gender)!=row||gender!=sex)return false;
   if(!checkHP)return true;
   var vitals=read(pp-(gen==6?266:496),11);
   var data=row.Split();
   return U16(vitals,16)==int.Parse(data[4])&&U16(vitals,18)==int.Parse(data[10])&&vitals[26]==int.Parse(data[2]);
  }
 }
 // Validate Azahar's heap and linear heap ranges before following a field pointer.
 static int CtrFieldPtr7(byte[] data,int at,int length){
  uint p=U32(data,at);
  uint end=p>=0x30000000?0x40000000u:p>=0x14000000?0x1c000000u:p>=0x08000000?0x10000000u:0u;
  if((p&3)!=0||p>=end||end-p<length)throw new InvalidDataException();
  return (int)p;
 }
 static byte[] CtrFieldRead7(Func<int,int,byte[]> read,int address,int length){
  var packet=read(address,length);
  if(packet==null||packet.Length!=16+length)throw new InvalidDataException();
  return packet;
 }
 // PlayerGetZoneID selects a different field record during transitions.
 // Zero is a valid zone. Neither LastZoneID nor a met location identifies it.
 static int CtrMap7(string prefix,Func<int,int,byte[]> read){
  bool ultra=prefix=="A2A"||prefix=="A2B";
  if(!ultra&&prefix!="BND"&&prefix!="BNE")return -1;
  try{
   int root=0;
   for(int version=0;version<2;version++){
    bool update=version==0;
    int command=ultra?(update?0x380a98:0x37fa38):(update?0x377138:0x3760fc);
    uint branch=ultra?(update?0xeb0034c5u:0xeb003497u):(update?0xeb002595u:0xeb00256bu);
    var op=CtrFieldRead7(read,command,44);
    if(U32(op,16)!=0xe92d4010||U32(op,20)!=branch||U32(op,24)!=0xe590001c||
       U32(op,28)!=0xe5900024||U32(op,32)!=(ultra?0xe5901124u:0xe5901108u)||
       U32(op,48)!=(ultra?0x12800f72u:0x12800018u)||U32(op,52)!=0xe1d000b2)continue;
    // Confirm that the chained accessor still points at this revision's global.
    int accessor=command+12+4*(int)(branch&0xffffff);
    int expected=ultra?(update?0x6713dc:0x66f3dc):(update?0x640290:0x63e290);
    if(U32(CtrFieldRead7(read,accessor+0x30,4),16)!=expected)return -1;
    root=expected;
    break;
   }
   if(root==0)return -1;
   int flag=ultra?0x124:0x108,secondary=ultra?0x15ca:0x141a,count=ultra?380:295;
   int previous=-1,lastField=0,lastTable=0,lastPlace=0;
   uint lastMode=0;
   for(int pass=0;pass<2;pass++){
    int context=CtrFieldPtr7(CtrFieldRead7(read,root,4),16,0x20);
    int player=CtrFieldPtr7(CtrFieldRead7(read,context+0x1c,4),16,0x28);
    int field=CtrFieldPtr7(CtrFieldRead7(read,player+0x24,4),16,secondary+2);
    var state=CtrFieldRead7(read,field+0x54,flag+4-0x54);
    uint mode=U32(state,16+flag-0x54);
    int zone=mode==0?U16(state,16+0x62-0x54):U16(CtrFieldRead7(read,field+secondary,2),16);
    if(zone>=count)return -1;
    // GetPlaceNameIDFormZoneID checks this same 84-byte record table.
    int loader=CtrFieldPtr7(state,16,0x1c);
    var info=CtrFieldRead7(read,loader+0x14,8);
    if(U32(info,20)!=count*84)return -1;
    int table=CtrFieldPtr7(info,16,count*84);
    int place=U16(CtrFieldRead7(read,table+zone*84+0x1c,2),16);
    if(place<6||place>(ultra?232:192)||(place&1)!=0)return -1;
    if(pass==1&&(zone!=previous||field!=lastField||table!=lastTable||mode!=lastMode||place!=lastPlace))return -1;
    previous=zone;lastField=field;lastTable=table;lastMode=mode;lastPlace=place;
   }
   return previous;
  }catch(SocketException){return -1;}catch(InvalidDataException){return -1;}
 }
 // PKMN-NTR Bot_Breeding6 uses a four-byte map ID. These are field
 // map numbers, not the met-location IDs used in a Pokemon's summary.
 static int CtrMap6(string prefix,Func<int,int,byte[]> read){
  int address=prefix=="EKJ"||prefix=="EK2"?0x081828ec:prefix=="ECR"||prefix=="ECL"?0x08187bd4:0;
  if(address==0)return -1;
  try{
   var packet=read(address,4);
   if(packet==null||packet.Length<20)return -1;
   uint map=U32(packet,16);
   return map<(prefix.StartsWith("EK")?360u:536u)?(int)map:-1;
  }catch(SocketException){return -1;}catch(InvalidDataException){return -1;}
 }
 static string CtrOpponent(string prefix,Func<int,int,byte[]> read,string[] team,out int gender,out uint ec,out bool wild){
  string roster;
  return CtrBattleTeam(prefix,read,team,out gender,out ec,out wild,out roster);
 }
 static string CtrBattleTeam(string prefix,Func<int,int,byte[]> read,string[] team,out int gender,out uint ec,out bool wild,out string roster){
  roster=null;
  wild=false;
  ec=0;
  int partyCount=0;
  for(int j=2;j<8;j++)if(team[j]!="-")partyCount++;
  gender=255;
  int group=prefix.StartsWith("EK")?0:prefix.StartsWith("EC")?1:prefix.StartsWith("BN")?2:3;
  var addresses=ctrBattles[group];
  int species=U16(read(addresses[2],2),16);
  if(species<1||species>(group<2?721:group==2?802:807))return "-";
  string tag=species+" ";
  int gen=group<2?6:7,mode=-1;
  var candidates=new List<CtrCandidate>();
  var trainers=new List<CtrCandidate>();
  for(int kind=0;kind<2;kind++){
   if(read(addresses[3+kind],1)[16]>64)continue;
   for(int i=0;i<6;i++){
    int candidate;
    var block=read(addresses[kind]+484*i,366);
    var row=CtrSlot(block,group<2?6:7,out candidate);
    if(row=="-")break;
    var member=new CtrCandidate{row=row,sex=candidate,ec=U32(block,16),
     address=addresses[kind]+484*i,pp=addresses[3+kind]+(group<2?580*(partyCount+i):816*(12+i))};
    if(kind==1)trainers.Add(member);
    if(!row.StartsWith(tag,StringComparison.Ordinal))continue;
    // Never combine the wild and trainer rosters across a transition.
    if(mode>=0&&mode!=kind)return "-";
    mode=kind;
    candidates.Add(member);
   }
  }
  if(candidates.Count==0)return "-";
  var selected=candidates[0];
  bool repeated=candidates.Count>1;
  if(repeated){
   // The active species alone cannot identify a slot. Only a sole survivor
   // with matching party and live vitals can disambiguate a repeated species.
   if(partyCount==0||candidates.FindAll(c=>c.Alive).Count!=1)return "-";
   selected=candidates.Find(c=>c.Alive);
   foreach(var c in candidates)if(!c.Verify(gen,true,read))return "-";
  }
  string match=selected.row;
  var allies=team;
  if(partyCount>=1&&partyCount<=6){
   try{
    match=CtrLiveMember(match,selected.pp,gen,read,repeated);
    if(repeated){
     if(match=="-")return "-";
     var live=match.Split();
     var saved=selected.row.Split();
     if(live[2]!=saved[2]||live[4]!=saved[4]||live[10]!=saved[10])return "-";
    }
    allies=CtrAllies(team,group,mode,partyCount,read);
   }
   catch(InvalidDataException){if(repeated)return "-";}
  }
  // Azahar RPC reads span multiple frames. A switch can keep the same
  // species, so validate the matched party copy again before publishing
  // either side. Compare the stored row, not the live HP/PP overlay.
  foreach(var c in candidates)if(!c.Verify(gen,repeated,read))return "-";
  if(U16(read(addresses[2],2),16)!=species)return "-";
  Array.Copy(allies,2,team,2,6);
  // A failed or partial ally match can be leftover data from a previous
  // battle. Never add such an opponent to a route's encounter history.
  wild=mode==0&&allies!=team&&match.Split().Length==44;
  if(mode==1&&allies!=team&&match.Split().Length==44){
   // Include the bench only when a second pass confirms the entire party.
   // A short read must never make the first slot look like a one-member team.
   try{
    int unused;
    bool stable=trainers.TrueForAll(m=>candidates.Contains(m)||m.Verify(gen,false,read));
    if(stable&&trainers.Count<6){
     var next=read(addresses[1]+484*trainers.Count,366);
     stable=CtrSlot(next,gen,out unused)=="-"&&U32(next,16)==0;
    }
    if(stable)roster="ctr-party "+trainers.IndexOf(selected)+"|"+String.Join("|",trainers.ConvertAll(m=>m.row));
   }catch(InvalidDataException){}catch(SocketException){}
  }
  gender=selected.sex;ec=selected.ec;
  return match;
 }
 // Azahar HID SharedMem (hid.h, hid.cpp). Both rings are sampled at 234 Hz.
 // Use emulated ticks only for extension timers, never as RNG advances.
 int hidPage;
 static string CtrClock(byte[] block){
  const long clock=268111856,period=clock/234;
  const int pad=16,touch=pad+0xa8;
  if(block==null||block.Length!=16+0x108)return "";
  long tick=BitConverter.ToInt64(block,pad),prev=BitConverter.ToInt64(block,pad+8);
  uint index=U32(block,pad+16);
  long oldTouch=BitConverter.ToInt64(block,touch+8),newTouch=BitConverter.ToInt64(block,touch);
  if(index>7||prev<=0||tick<=prev||tick-prev<period*7||tick-prev>period*9||
     U32(block,touch+16)!=index||oldTouch<=0||newTouch<=oldTouch||
     Math.Abs(oldTouch-prev)>period/100||Math.Abs(newTouch-tick)>period/100)return "";
  int slot=(int)index;
  uint keys=U32(block,pad+28),valid=U32(block,touch+32+slot*8+4)&127;
  if(keys!=U32(block,pad+40+slot*16)||valid>1)return "";
  uint buttons=(keys&4095)|(valid<<12);
  long frame=(tick/clock)*60+((tick%clock+slot*period)*60)/clock;
  if(frame>uint.MaxValue)return "";
  return "hid "+frame+" "+buttons;
 }
 string CtrHid(Func<int,int,byte[]> read){
  // Shared mappings depend on title and build. Try one page per poll, then stay on a validated ring.
  string sample=CtrClock(read(0x10000000+hidPage*4096,0x108));
  if(sample=="")hidPage=(hidPage+1)%16;
  return sample;
 }
 internal string[] Azahar(bool timers=false){
  var result=Empty();
  string prefix=code.Substring(0,3);
  var constants=new uint[7];
  var genders=new int[7];genders[6]=255;
  string summary=null,care=null,location=null,roster=null;
  bool wildEncounter=false;
  using(var client=new UdpClient()){
   client.Connect(IPAddress.Loopback,45987);
   client.Client.ReceiveTimeout=250;
   Func<int,int,byte[]> read=new AzaharReader(client).Read;
   CtrTeam(prefix,read,result,genders,constants);
   if(result[2]!="-"){
    try{
     summary=CtrSummary(prefix,result,read);
    }catch(SocketException){}catch(InvalidDataException){}
    bool alola=prefix=="BND"||prefix=="BNE"||prefix=="A2A"||prefix=="A2B";
    int map=alola?CtrMap7(prefix,read):CtrMap6(prefix,read);
    bool wild=false;
    try{
     result[8]=CtrBattleTeam(prefix,read,result,out genders[6],out constants[6],out wild,out roster);
    }
    catch(SocketException){}catch(InvalidDataException){}
    if(map>=0&&(result[8]=="-"||map==(alola?CtrMap7(prefix,read):CtrMap6(prefix,read)))){
     location="location "+map;
     wildEncounter=wild;
    }else roster=null;
   }
   if(result[2]!="-"){
    try{care=CtrCare(prefix,read);}catch(SocketException){}catch(InvalidDataException){}
   }
   int stones=0;
   if(result[2]!="-"){
    try{stones=CtrStones(prefix,read);}catch(SocketException){}catch(InvalidDataException){}
   }
   if(timers){
    try{result[0]=CtrHid(read);}
    catch(SocketException){}catch(InvalidDataException){}
   }
   int last=11+(summary==null?0:1)+(care==null?0:1);
   Array.Resize(ref result,last+1+(location==null?0:wildEncounter||roster!=null?2:1));
   result[last]="stones "+stones;
   if(location!=null)result[last+1]=location;
   if(wildEncounter)result[last+2]="wild-encounter";
   else if(roster!=null)result[last+2]=roster;
  }
  if(care!=null)result[summary==null?11:12]=care;
  if(summary!=null)result[11]=summary;
  result[10]="genders "+String.Join(" ",genders);
  if(Array.Exists(result,r=>r!=null&&r.StartsWith("265 ",StringComparison.Ordinal))){
   Array.Resize(ref result,result.Length+1);
   result[result.Length-1]="ec "+String.Join(" ",constants);
  }
  return result;
 }
}

public partial class Pilot {
 internal sealed class ConsoleMonitor:Form {
  internal readonly Process Game;
  readonly string platform,folder,code;
  readonly PartyReader reader;
  readonly PlatinumRam nds;
  readonly byte[] ram;
  readonly TeamPanel tracker;
  readonly Timer poll=new Timer{Interval=200};
  readonly Label state=new Label(),ids=new Label();
  readonly CheckBox follow=new CheckBox{Checked=true,Text=UI.T("自动吸附","Snap"),AutoSize=true};
  bool reading;
  internal ConsoleMonitor(Process process,string id,string kind,string session,Icon icon){
   Game=process;platform=kind;code=id;folder=session;
   if(kind=="NDS"){nds=new PlatinumRam(process,code);ram=new byte[0x400000];}
   reader=new PartyReader(code);
   Text=Library.GameName(code.Substring(0,3))+UI.T("队伍面板"," Party");
   Font=new Font("Microsoft YaHei UI",10);Icon=icon;BackColor=Color.White;
   FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
   ClientSize=new Size(355,307);
   tracker=new TeamPanel(code){Dock=DockStyle.Bottom};tracker.ClosePanel=Close;
   Controls.AddRange(new Control[]{state,ids,follow,tracker});
   state.SetBounds(12,10,210,27);state.Text=UI.T("连接中","Connecting");
   follow.Location=new Point(228,10);ids.SetBounds(12,39,337,26);
   if(platform=="3DS"){
    ids.TextChanged+=(o,e)=>FitHeader();
    FitHeader();
   }
   poll.Tick+=(o,e)=>RefreshParty();
   FormClosed+=(o,e)=>poll.Dispose();
   Shown+=(o,e)=>{poll.Start();RefreshParty();};
  }
  readonly ToolGroup group=new ToolGroup();
  void FitHeader(){
   ids.Visible=ids.Text.Length!=0;
   int height=(ids.Text.Length==0?state.Bottom:ids.Bottom)+6+tracker.Height;
   if(ClientSize.Height!=height)ClientSize=new Size(ClientSize.Width,height);
  }
  void AttachWindow(){
   if(platform!="GC")Game.Refresh();
   var h=platform=="GC"?Library.DolphinWindow(Game,code):Game.MainWindowHandle;
   group.Update(h,this,null,follow.Checked);
  }
  string[] Snapshot(bool timers){
   if(platform=="NDS")return nds.Snapshot(ram)?reader.NdsPanel(ram):null;
   if(platform=="3DS")return reader.Azahar(timers);
   string file=Path.Combine(folder,"frame");
   if(!File.Exists(file))return null;
   var data=File.ReadAllLines(file);
   if(!PartyReader.CubeFrame(data))return null;
   string[] head=data[0].Split();
   return head.Length>=6&&head[3]==code?data:null;
  }
  async void RefreshParty(){
   if(reading||IsDisposed||Disposing)return;
   reading=true;
   try{
    try{
     if(Game.HasExited){Close();return;}
     AttachWindow();
    }catch(InvalidOperationException){Close();return;}
    catch(System.ComponentModel.Win32Exception){Close();return;}
    string[] rows=null;
    bool timers=false;
    try{rows=await Task.Run(()=>Snapshot(timers));}
    catch(IOException){}catch(SocketException){}catch(InvalidOperationException){}catch(InvalidDataException){}
    if(IsDisposed||Disposing)return;
    poll.Interval=rows==null?950:platform=="3DS"?600:200;
    if(rows==null){
     state.Text=platform=="3DS"?UI.T("请启用 Azahar RPC","Enable Azahar RPC"):
      platform=="GC"?UI.T("等待 Dolphin 脚本","Waiting for Dolphin Lua"):UI.T("等待 melonDS","Waiting for melonDS");
     ids.Text="";if(platform=="NDS")tracker.UpdateNdsTeam(PartyReader.Empty(),Game);else tracker.UpdateTeam(PartyReader.Empty());return;
    }
    if(platform=="NDS")tracker.UpdateNdsTeam(rows,Game);else tracker.UpdateTeam(rows);
    string[] header=rows[0].Split();
    state.Text=header[0]==""||header[0]=="hid"?code:"Seed  "+header[0];
    uint owner;
    ids.Text=uint.TryParse(rows[1],out owner)&&owner!=0?String.Format("TID {0:D5}    SID {1:D5}",owner&65535,owner>>16):code;
    if(header.Length>=4)ids.Text+=UI.T("    帧 ","    Frame ")+header[1];
   }finally{reading=false;}
  }
 }
}
