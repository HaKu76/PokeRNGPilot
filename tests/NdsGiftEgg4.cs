// Synthetic Gen IV party records. No game, user profile, ROM or save is opened.
using System;
using System.IO;
using System.Reflection;

public partial class Pilot {
 public static void Main(){
  root=Path.GetDirectoryName(typeof(Pilot).Assembly.Location);
  var header=Path.Combine(root,"fixture.bin");
  File.WriteAllBytes(header,new byte[32]);
  FieldWindow.TestGiftEggs4(header);
 }
 sealed partial class FieldWindow {
  static void CheckEgg(bool ok,string why){
   if(!ok)throw new InvalidDataException(why);
  }
  static byte[] EggRecord4(uint species,bool egg,uint pid=123,uint ivs=0x12345678){
   var pk=new byte[236];
   var blocks=(string[])typeof(PartyReader).GetField("Blocks",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
   string order=blocks[((pid>>13)&31)%24];
   BitConverter.GetBytes(pid).CopyTo(pk,0);
   BitConverter.GetBytes(species).CopyTo(pk,8+32*order.IndexOf('A'));
   BitConverter.GetBytes(ivs|(egg?0x40000000u:0)).CopyTo(pk,24+32*order.IndexOf('B'));
   pk[140]=1;pk[142]=pk[144]=12;
   uint sum=0;
   for(int i=8;i<136;i+=2)sum+=BitConverter.ToUInt16(pk,i);
   BitConverter.GetBytes((ushort)sum).CopyTo(pk,6);
   var words=typeof(PartyReader).GetMethod("Words",BindingFlags.NonPublic|BindingFlags.Static);
   words.Invoke(null,new object[]{pk,8,128,sum&65535});
   words.Invoke(null,new object[]{pk,136,20,pid});
   return pk;
  }
  static void CheckMachine4(DsSession ds,int savePointer){
   const int start=0x02000000,save=0x90000,field=0x101000,manager=0x102000,avatar=0x104000,player=0x106000;
   var ram=ds.Bytes;
   Action<int,int> set=(offset,value)=>BitConverter.GetBytes(value).CopyTo(ram,offset);
   set(savePointer,start+save);
   set(savePointer+0x1f30,start+field);
   set(save+0x1244,61);
   set(field,start+manager);
   set(field+12,start+save);
   set(field+0x20,start+save+0x1244);
   set(field+0x40,start+avatar);
   set(field+0x6c,1);
   set(avatar+0x30,start+player);
   set(player+8,255);
   set(player+0x64,8);
   set(player+0x6c,5);
   CheckEgg(ds.Reader.FacingJohtoMachine(ram),"Expected a usable starter machine");
   foreach(int at in new[]{savePointer,savePointer+0x1f30,save+0x1244,field,field+12,field+0x10,field+0x20,
      field+0x40,field+0x6c,manager+8,avatar+0x30,player+8,player+0x28,player+0x2c,player+0x64,player+0x6c}){
    int before=BitConverter.ToInt32(ram,at);
    set(at,before>=start?start+ram.Length-1:before^1);
    CheckEgg(!ds.Reader.FacingJohtoMachine(ram),"Unsafe machine state at "+at.ToString("X"));
    set(at,before);
   }
   CheckEgg(ds.Reader.FacingJohtoMachine(ram),"Machine did not recover");
  }
  internal static void CheckPrimo4(DsSession ds,int address){
   var memory=ds.Bytes;
   const int map=0x91244, script=0x200000, ctx=0x103000;
   BitConverter.GetBytes(0x02090000).CopyTo(memory,address);
   BitConverter.GetBytes(158).CopyTo(memory,map);
   BitConverter.GetBytes(0x200).CopyTo(memory,ctx);
   BitConverter.GetBytes(0x021ee741).CopyTo(memory,ctx+4);
   BitConverter.GetBytes(script+7+0x02000000).CopyTo(memory,ctx+8);
   int n=0;
   foreach(byte species in new byte[]{179,194,218}){
    byte[] line={30,0,(byte)(89+n++),1,45,0,18,190,0,0,202,0,1,species,0,0,0,0,138,0,species,0,14,0};
    line.CopyTo(memory,script);
    CheckEgg(ds.Reader.PrimoEgg4(memory)==species,"Primo gift");
    memory[script+20]=0;
    CheckEgg(ds.Reader.PrimoEgg4(memory)==0,"Primo mixed species");
    memory[script+20]=species;
   }
   memory[map]=0;
   CheckEgg(ds.Reader.PrimoEgg4(memory)==0,"Wrong map");
   memory[map]=158;
   memory[ctx+1]=0;
   CheckEgg(ds.Reader.PrimoEgg4(memory)==0,"Stale script");
  }
  internal static void TestGiftEggs4(string header){
   int eggs=0,templates=0,profiles=0;
   var maps=File.ReadAllLines(Resource(@"assets\ironmon\nds.txt"));
   for(uint version=0;version<5;version++){
    var code=new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ"}[version];
    var fields=Array.Find(maps,line=>line.StartsWith(code+" ")).Split();
    var ds=new DsSession(null,code,header,0);
    BitConverter.GetBytes(0x2080000).CopyTo(ds.Bytes,int.Parse(fields[1])-0x2000000);
    int team=0x80000+int.Parse(fields[2]);
    EggRecord4(25,false).CopyTo(ds.Bytes,team);
    ds.Bytes[team-4]=2;
    for(uint category=0;category<8;category++){
     var q=new uint[47];q[0]=version;q[2]=category;q[6]=q[41]=1;
     q[4]=0x070A06BE;
     for(int n=20;n<26;n++)q[n]=31;
     var rows=new uint[512*3];
     int total=dsChoices(q,q.Length,rows,512);
     CheckEgg(total>=0,"PF choices");
     for(int i=0;i<total;i++){
      q[3]=rows[i*3];q[12]=rows[i*3+1];
      bool egg=(category==2&&rows[i*3+2]==1)||(category==6&&q[12]==490);
      CheckEgg(IsGiftEgg4(q)==egg,"PF template "+version+"/"+category+"/"+q[3]);
      templates++;
      if(!egg)continue;
      eggs++;
      var target=new uint[11];
      CheckEgg(dsGenerate(q,q.Length,target,1)==1&&target[2]==q[12],"PF result");
      uint ivs=(target[5]&0x7fff)|((target[5]>>10)&0xf8000)|((target[5]&0x1ff8000)<<5);
      EggRecord4(target[2],true,target[1],ivs).CopyTo(ds.Bytes,team+236);
      string wanted=target[2]+" "+target[1]+" "+PartyIvs(target[5]);
      CheckEgg(DsRecord(ds.Slots(1)[3])==wanted,"Wrong species, PID or IVs: "+wanted);
      q[1]=2;CheckEgg(!IsGiftEgg4(q),"Daycare");q[1]=0;
      q[0]=5;CheckEgg(!IsGiftEgg4(q),"Gen V");
      q[0]=version;
     }
    }
   }
   CheckEgg(eggs==24,"Expected fourteen gift and ten event egg templates across five games");
   foreach(string line in maps){
    var fields=line.Split();
    if(fields[1]=="0")continue;
    string code=fields[0].Substring(0,4);
    var ds=new DsSession(null,code,header,0);
    var ram=ds.Bytes;
    if(fields[0].EndsWith("*"))ram[0x3ffe6c]=12;
    CheckEgg(ds.Reader.PartyCount4(ram)==-1,"Missing pointer");
    const int block=0x80000;
    BitConverter.GetBytes(block+0x2000000).CopyTo(ram,int.Parse(fields[1])-0x2000000);
    int team=block+int.Parse(fields[2]),foe=block+int.Parse(fields[3]);
    var egg=EggRecord4(175,true);
    var normal=EggRecord4(175,false);
    normal.CopyTo(ram,team);egg.CopyTo(ram,team+236);normal.CopyTo(ram,foe);
    ram[team-4]=2;
    ds.Members=ds.Reader.Nds(ram);
    CheckEgg(ds.Slots()[2]!="-"&&ds.Slots()[3]=="-"&&ds.Slots()[8]!="-","Normal slots");
    CheckEgg(ds.Reader.PartyCount4(ram)==2&&ds.Slots(2)[3]=="-"&&ds.Slots(2)[8]=="-","Old egg or foe");
    ram[team-4]=3;
    normal.CopyTo(ram,team+472);
    CheckEgg(ds.Slots(2)[4]=="-","Not an egg");
    egg.CopyTo(ram,team+472);
    var result=ds.Slots(2);
    CheckEgg(DsRecord(result[4])=="175 123 305419896"&&result[3]=="-"&&result[8]=="-","New egg");
    CheckEgg(DsRecord(ds.Slots(2)[4])==DsRecord(result[4]),"Refresh");
    ram[team+472+8]^=1;
    CheckEgg(ds.Slots(2)[4]=="-","Invalid checksum");
    egg.CopyTo(ram,team+5*236);ram[team-4]=6;
    CheckEgg(ds.Reader.PartyCount4(ram)==6&&ds.Slots(5)[7]!="-"&&ds.Slots(6)[7]=="-","Last slot");
    ram[team-4]=7;CheckEgg(ds.Reader.PartyCount4(ram)==-1,"Invalid count");
    if(code.StartsWith("IP")){
     int address=int.Parse(fields[4])-0x02000000;
     CheckMachine4(ds,address);
     CheckPrimo4(ds,address);
    }
    profiles++;
   }
   CheckEgg(profiles>0,"No Gen IV profiles");
   Console.WriteLine("Gen IV synthetic: {0} egg cases / {1} PF records, {2} RAM profiles",eggs,templates,profiles);
  }
 }
}
