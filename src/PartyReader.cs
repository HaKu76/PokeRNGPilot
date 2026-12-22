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
 static string MemberWithGender(byte[] raw,int offset,int gen,bool egg,out int gender){
  gender=255;
  bool ctr=gen>5;
  int size=ctr?56:32,tail=8+4*size,length=tail+(ctr?22:20);
  if(offset<0||offset>raw.Length-length)return "-";
  var b=new byte[length];Buffer.BlockCopy(raw,offset,b,0,length);
  uint key=U32(b,0);
  int checksum=U16(b,6);
  if(key==0&&checksum==0)return "-";
  Words(b,8,4*size,ctr?key:(uint)checksum);
  int sum=0;
  for(int i=8;i<tail;i+=2)sum+=U16(b,i);
  if((sum&65535)!=checksum)return "-";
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
 // PokeLua stores MT at +4 in DPPt/HGSS and below the PID stream in BW/B2W2.
 // Accept a start only if the first two MT words match the same candidate.
 static uint InitWord(uint value,uint index){
  return unchecked(1812433253u*(value^(value>>30))+index);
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
  // PokéFinder BWRNGR / PokeRNGR. This is only used on explicit reads.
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
 // Diamond/Pearl store 44 plain u32 counters before the u16 section.
 // pret/pokediamond: unk_02029FB0.c, scrcmd_berry_trees.c and encounter.c.
 static string RecordsDP(byte[] ram,int team){
  int start=team+(0x5f08-0x98);
  if(team<0||start<0||start>ram.Length-44*4)return null;
  var values=Array.ConvertAll(new[]{0,3,7,8},i=>U32(ram,start+i*4));
  if(values[0]>99999999||Array.Exists(values,v=>v>999999999))return null;
  return "stats "+String.Join(" ",values);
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
  var indices=hg?new[]{2,0,1,8,9,10,11,12,20,22,23,30,25,27,28,36,41,46,59,69,70,5,21,26}:new[]{1,0,4,7,8,9,10,11,19,21,22,29,24,26,27,35,40,45,58,68,69,12,15,60};
  var values=Array.ConvertAll(indices,i=>U32(data,i*4));
  if(Array.Exists(values,v=>v>999999999))return null;
  return "stats "+String.Join(" ",values);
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
  var active=new List<string>();
  bool invalid=false;
  foreach(int dex in expected){
   int b=at;at+=20;
   if(dex==0||ram[b+18]==0)continue;
   int map=U16(ram,b),hp=U16(ram,b+14),level=ram[b+16],raw=ram[b+17];
   int status=raw==0?0:raw<8?2:raw==8?5:raw==16?4:raw==32?3:raw==64?1:raw==128?6:-1;
   if(ram[b+18]!=1||U16(ram,b+12)!=dex||map==0||map>600||hp>999||level<1||level>100||status<0){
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
 string Roamer5(byte[] ram,int team){
  int at=team+(code.StartsWith("IRB")?0x8d10:0x8cfc),player=team+0x1af58;
  if(team<0||player>ram.Length-2)return null;
  if(ram[at+18]==0)return "roam 0";
  int dex=U16(ram,at+12),map=U16(ram,at),hp=U16(ram,at+14);
  if(ram[at+18]!=1||dex!=(code.StartsWith("IRB")?641:642)||map<1||map>427||
     hp>999||ram[at+16]<1||ram[at+16]>100||ram[at+17]>5||ram[at+2]>=25)return null;
  return "roam "+dex+" "+map+" "+U16(ram,player)+" "+ram[at+16]+" "+hp+" "+ram[at+17]+
   " "+ram[at+2]+" "+U32(ram,at+8)+" "+U32(ram,at+4);
 }
 internal string[] NdsPanel(byte[] ram,string[] snapshot=null){
  int team;
  var rows=BattleRows(ram,snapshot??Nds(ram),out team);
  if(team<0)return rows;
  bool four=!code.StartsWith("IR");
  // Relative to playerBase outside battle and enemyBase during Gen IV battles.
  bool hg=code.StartsWith("IP"),pt=code.StartsWith("CPU");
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
  if(four||code.StartsWith("IRB")||code.StartsWith("IRA")){
   int player=team+0x1af58<=ram.Length-2?U16(ram,team+0x1af58):-1;
   string roam=four?Roamers4(ram,team,hg,pt,out player):Roamer5(ram,team);
   if(player>=0){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]="location "+player;}
   if(roam!=null){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]=roam;}
  }
  if(four){
   string records=pt||hg?Records4(ram,team,hg):RecordsDP(ram,team);
   if(records!=null){Array.Resize(ref rows,rows.Length+1);rows[rows.Length-1]=records;}
  }
  return rows;
 }
 // Gen IV BattleMon. The tracker address points to statBoosts at +0x18.
 // Only accept a whole, matching battler. Switch animations can mix two slots.
 static string Battle4(byte[] ram,int stage,string[] fields,int slot,out string condition){
  condition=null;
  int b=stage-0x18;
  if(b<0||b>ram.Length-0xc0||U16(ram,b)!=int.Parse(fields[0])||
     U32(ram,b+0x68)!=uint.Parse(fields[1])||U32(ram,b+0x74)!=uint.Parse(fields[29])||
     ram[b+0x34]!=int.Parse(fields[2])||U32(ram,b+0x50)!=uint.Parse(fields[4])||
     U32(ram,b+0x4c)>U32(ram,b+0x50))return null;
  int t1=ram[b+0x24],t2=ram[b+0x25],ability=ram[b+0x27];
  uint weight=U32(ram,b+0x20);
  if(t1>17||t2>17||t1==9||t2==9||ability>123||weight==0||weight>10000)return null;
  int[] statOffsets={2,4,8,10,6};
  foreach(int offset in statOffsets)if(U16(ram,b+offset)<1||U16(ram,b+offset)>999)return null;
  for(int j=0;j<4;j++)if(U16(ram,b+12+j*2)>467||ram[b+0x2c+j]>64)return null;
  for(int j=0;j<5;j++)fields[5+j]=U16(ram,b+statOffsets[j]).ToString();
  fields[10]=U32(ram,b+0x4c).ToString();
  fields[11]=ability.ToString();
  for(int j=0;j<4;j++){
   fields[12+2*j]=U16(ram,b+12+2*j).ToString();
   fields[13+2*j]=ram[b+0x2c+j].ToString();
  }
  fields[20]=U16(ram,b+0x78).ToString();
  condition=ram[b+0x6c]+" "+(ram[b+0x26]&31);
  return "active4 "+slot+" "+fields[1]+" "+(t1>9?t1-1:t1)+" "+(t2>9?t2-1:t2)+" "+weight;
 }
 string[] BattleRows(byte[] ram,string[] rows,out int team){
  team=-1;
  if(rows[2]=="-")return rows;
  int[] profile;
  bool rev=(code=="ADAJ"||code=="APAJ")&&(ram[0x3ffe6c]&15)==12;
  if(!profiles.TryGetValue(code+(rev?"*":""),out profile))return rows;
  bool four=profile[0]!=0;
  int baseAt=four?Pointer(ram,profile[0]):0;
  if(baseAt<0)return rows;
  int enemy=four?baseAt+profile[2]:profile[2]-0x2000000;
  team=four?baseAt+profile[1]:profile[1]-0x2000000;
  rows=(string[])rows.Clone();
  for(int i=0;i<=6;i++){
   int addr=i==6?enemy:team+i*(four?236:220);
   if(rows[2+i]!="-"&&addr>=0&&addr<=ram.Length-156)rows[2+i]+=" "+Condition(ram,addr);
  }
  if(rows[8]=="-")return rows;
  bool hg=code.StartsWith("IP"),bw=code.StartsWith("IRB")||code.StartsWith("IRA");
  int own=enemy-(four?(hg?0x5d0:0x5b0):(bw?0xac0:0x560));
  if(own<0||enemy>ram.Length-236||U32(ram,own)==0||U32(ram,own)!=U32(ram,four?baseAt+profile[1]:profile[1]-0x2000000))return rows;
  int root=enemy-(four?(hg?0x523c:code.StartsWith("CPU")?0x488c:0x47f0):(bw?0x1a1c:0x14c8));
  if(root<0)return rows;
  int stride=4,active=2;
  bool multi=false;int trainerCount=0;
  if(!four){
   int mode=enemy+(bw?0x3b0a4:0x3c530);
   if(mode>=ram.Length||ram[mode]>3)return rows;
   active=Math.Min(3,1+ram[mode]);
   // Gen V has one 0x1c block per trainer, alternating sides.
   while(trainerCount<6&&U32(ram,root+0x18+trainerCount*0x1c)!=0)trainerCount++;
   if(trainerCount>2){multi=true;stride=0x38;active=trainerCount/2;}
  }
  var result=(string[])rows.Clone();
  var battlers=new List<string>();
  int first=-1,second=-1,third=-1;
  for(int position=0;position<active*2;position++){
   bool opponent=(position&1)!=0;
   // A separate trainer's active member is not a slot in our party.
   if(multi&&!opponent&&position!=0)continue;
   int stage,member=-1,live=-1;
   if(four){
    stage=root+position*0xc0;
    if(ram[stage]!=6)continue;
    uint pid=U32(ram,stage+0x50);
    if(pid==0)continue;
    for(int j=0;j<6;j++){
     int at=(opponent?enemy:own)+j*236;
     if(at<=ram.Length-236&&U32(ram,at)==pid){member=at;break;}
    }
   }else{
    live=Pointer(ram,0x2000000+root+(opponent?0x1c:0)+position/2*stride);
    if(live<0||live>ram.Length-0x138)continue;
    member=Pointer(ram,0x2000000+live+(opponent&&U32(ram,live+4)!=0?4:0));
    stage=live+0xfc;
   }
   if(member<0)continue;
   string mon=Member(ram,member,four?4:5);
   if(mon=="-")continue;
   var fields=mon.Split();
   int slot=opponent?8:-1;
   if(!opponent){
    for(int j=2;j<8;j++)if(rows[j].StartsWith(fields[0]+" "+fields[1]+" ")){slot=j;break;}
    if(slot<0||slot-2==first||slot-2==second)continue;
   }
   if(!four){
    int hp=U16(ram,live+0x10),max=U16(ram,live+14);
    int level=ram[live+0x18];
    if(max<1||max>1024||hp>max||level<1||level>100)continue;
    if(opponent&&level!=int.Parse(fields[2]))continue;
    // BattleHandlerGen5._readBattleStats: only player stats are exposed.
    // During a switch the battle block can be partially populated.
    if(!opponent){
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
    for(int j=0;j<4;j++){
     int move=live+0x104+14*j;
     fields[12+j*2]=U16(ram,move).ToString();fields[13+j*2]=ram[move+2].ToString();
    }
   }
   int[] offsets=four?new[]{1,2,4,5,3,6,7}:new[]{0,1,2,3,4,5,6};
   if(Array.Exists(offsets,n=>ram[stage+n]>12))continue;
   string condition=null;
   if(four){
    string liveData=Battle4(ram,stage,fields,opponent?6+position/2:slot-2,out condition);
    if(liveData!=null)battlers.Add(liveData);
   }
   // capture.lua uses the species field as its base, 12 bytes past live.
   // Ignore incomplete swaps and the disguised opponent's underlying data.
   else if(U16(ram,live+12)==int.Parse(fields[0])&&(!opponent||U32(ram,live+4)==0)){
    int t1=ram[live+0xf8],t2=ram[live+0xf9];
    if(t1<=16&&t2<=16){
     int status=0;
     for(int j=0;j<5;j++)if((ram[live+0x20+4*j]&7)!=0){status=j+1;break;}
     string saved=Condition(ram,member);
     condition=status+saved.Substring(saved.IndexOf(' '));
     battlers.Add("active5 "+(opponent?6+position/2:slot-2)+" "+fields[1]+" "+t1+" "+t2+" 0");
    }
   }
   mon=String.Join(" ",fields)+" "+String.Join(" ",Array.ConvertAll(offsets,n=>ram[stage+n].ToString()))+" "+(condition??Condition(ram,member));
   if(!opponent){
    if(position==0)first=slot-2;else if(position==2)second=slot-2;else third=slot-2;
    result[slot]=mon;
   }else if(position==1)result[8]=mon;
   else if(position==3&&(second>=0||multi)){Array.Resize(ref result,11);result[10]="double "+second+" "+mon;}
   else if(position==5&&(third>=0||multi)&&result.Length==11){Array.Resize(ref result,12);result[11]="triple "+third+" "+mon;}
  }
  if(first<0||result[8]==rows[8])return rows;
  result[9]=first+rows[9].Substring(rows[9].IndexOf(' '));
  if(battlers.Count>0){
   int start=result.Length;
   Array.Resize(ref result,start+battlers.Count);
   battlers.CopyTo(result,start);
  }
  return result;
 }
 // Azahar RPC v2, local read requests only. No global process/target changes.
 static byte[] Read(UdpClient client,int id,int address,int length){
  var request=new byte[24];
  Buffer.BlockCopy(new[]{2,id,1,8,address,length},0,request,0,24);
  client.Send(request,request.Length);
  IPEndPoint source=null;
  var response=client.Receive(ref source);
  if(response.Length!=length+16||U32(response,0)!=2||U32(response,4)!=id||U32(response,8)!=1||U32(response,12)!=length)
   throw new InvalidDataException();
  return response;
 }
 internal string[] Azahar(){
  var result=Empty();
  string prefix=code.Substring(0,3);
  int gen="EKJ EK2 ECR ECL".Contains(prefix)?6:7;
  int party=prefix.StartsWith("EK")?0x8ce1ce8:prefix.StartsWith("EC")?0x8cf727c:prefix.StartsWith("BN")?0x34195e10:0x33f7fa44;
  var genders=new int[6];
  using(var client=new UdpClient()){
   client.Connect(IPAddress.Loopback,45987);
   client.Client.ReceiveTimeout=250;
   for(int i=0;i<6;i++){
    var block=Read(client,i+1,party+484*i,366);
    var raw=new byte[254];
    Buffer.BlockCopy(block,16,raw,0,232);
    Buffer.BlockCopy(block,16+344,raw,232,22);
    result[2+i]=MemberWithGender(raw,0,gen,false,out genders[i]);
   }
  }
  Array.Resize(ref result,result.Length+1);
  result[result.Length-1]="genders "+String.Join(" ",genders);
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
   poll.Tick+=(o,e)=>RefreshParty();
   FormClosed+=(o,e)=>poll.Dispose();
   Shown+=(o,e)=>{poll.Start();RefreshParty();};
  }
  readonly ToolGroup group=new ToolGroup();
  void AttachWindow(){
   if(platform!="GC")Game.Refresh();
   var h=platform=="GC"?Library.DolphinWindow(Game,code):Game.MainWindowHandle;
   group.Update(h,this,null,follow.Checked);
  }
  string[] Snapshot(){
   if(platform=="NDS")return nds.Snapshot(ram)?reader.NdsPanel(ram):null;
   if(platform=="3DS")return reader.Azahar();
   string file=Path.Combine(folder,"frame");
   if(!File.Exists(file))return null;
   var data=File.ReadAllLines(file);
   if(data.Length!=10)return null;
   string[] head=data[0].Split();
   return head.Length==6&&head[3]==code?data:null;
  }
  async void RefreshParty(){
   if(reading||IsDisposed)return;
   if(Game.HasExited){Close();return;}
   reading=true;
   try{
    AttachWindow();
    string[] rows=null;
    try{rows=await Task.Run(()=>Snapshot());}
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
    state.Text=header[0]==""?code:"Seed  "+header[0];
    uint owner;
    ids.Text=uint.TryParse(rows[1],out owner)&&owner!=0?String.Format("TID {0:D5}    SID {1:D5}",owner&65535,owner>>16):code;
    if(header.Length>=4)ids.Text+=UI.T("    帧 ","    Frame ")+header[1];
   }finally{reading=false;}
  }
 }
}
