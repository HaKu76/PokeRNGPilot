using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Synthetic Azahar RPC responses. No emulator, connection or save is required.
static class TrackerCtrRecords {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static readonly int[] Clock={0x8ce2814,0x8cfbd88,0x34197648,0x33f8127c};
 static readonly int[] Wallet={0x8c6a6ac,0x8c71dc0,0x330d8fc0,0x33015210};
 static readonly int[] Owner={0x8c79c3c,0x8c81340,0x330d67d0,0x33012818};
 static readonly int[] Rewards={0x8c82ba0,0x8c8b36c,0x33124d58,0x33061168};
 static readonly int[] Items={0x8c67ecc,0x8c6f5e0,0x330d647c,0x330124a8};
 static readonly int[] DayCare={0x8c7ff44,0x8c88178,0x3313ec00,0x3307b010};
 static readonly int[] RecordCount={107,72,120,132};
 static Type type,reader;
 static Control panel;
 static string code,preview;
 static int game,stamps;
 static bool Seven{get{return game>=2;}}
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static object Read(string name,params object[] args){return reader.GetMethod(name,Static).Invoke(null,args);}
 static void Check(bool ok,string why){if(!ok)throw new Exception(code+" "+panel.Width+" "+why);}
 static Control Find(string name){return panel.Controls.Find(name,true).Single();}
 static void Click(string name){
  var control=Find(name);
  Check(control.Enabled&&control.Visible&&control.Parent.ClientRectangle.Contains(control.Bounds),"clipped "+name);
  typeof(Control).GetMethod("OnClick",Instance).Invoke(control,new object[]{EventArgs.Empty});
 }
 static void Press(Keys key){Check((bool)Call("ProcessCmdKey",new Message(),key),"key "+key);}
 static void Draw(string name){
  using(var bmp=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(bmp,panel.ClientRectangle);
   if(preview!=null&&name!=null)bmp.Save(preview+code+panel.Width+name+".png");
  }
 }
 static void Word(byte[] packet,int offset,uint value){BitConverter.GetBytes(value).CopyTo(packet,16+offset);}
 static void Stored(byte[] packet,int offset,byte dex){
  // Unshuffled PK6/7, checksum of a single nonzero word.
  Word(packet,offset,1);
  packet[16+offset+6]=packet[16+offset+8]=dex;
  Read("Words",packet,16+offset+8,224,1u);
 }
 static byte[] Packet(int address,int size,string fault){
  var packet=new byte[16+size];
  if(address==Owner[game])Word(packet,0,123);
  else if(address==Clock[game]){packet[16]=1;packet[18]=5;}
  else if(address==Wallet[game]){
   if(fault=="wallet")return new byte[19];
   Word(packet,0,77);
   if(Seven)Word(packet,4,0xfff8000fu|((uint)stamps<<4));
   else packet[20]=0x12;
   packet[16+new[]{0x34,0x28,0x118,0x118}[game]]=14;
  }else if(!Seven&&address==(game==0?0x8c6a6a0:0x8c6ddd4)){
   if(fault=="badge")return new byte[16];
   packet[16]=133;packet[17]=240;
  }else if(address==Items[game]){
   if(fault=="bag")return new byte[17];
   uint item=Seven?0x80000819u:0x20019u;
   Word(packet,0,item);
   if(fault=="duplicate")Word(packet,4,item);
  }else if(address==Rewards[game]){
   Word(packet,0,44);
   if(Seven)Word(packet,4,98);
  }else if(!Seven&&address==Rewards[game]-252){
   Check(size==600,"Gen VI record length");
   for(int i=0;i<63;i++)Word(packet,i*4,(uint)(100+i));
   Word(packet,252,fault=="anchor"?45u:44u);
   // OR/AS entry 182 is a 16-bit field capped at 7. X/Y must ignore it.
   packet[16+564]=(byte)(fault=="limit"?8:7);
  }else if(Seven&&address==(game==2?0x3313d5c4:0x330799d4)){
   Check(size==768,"Gen VII record window");
   int start=game==2?0:168;
   uint[] first={100,4,0,61,30,31,20,3,6,7,8,9,17,10,7,21,11,10,0,90,12};
   for(int i=0;i<38;i++)Word(packet,start+4*i,i<first.Length?first[i]:(uint)i);
   Word(packet,start+152,54);
   Word(packet,start+164,87);
   if(fault=="anchor")Word(packet,84+152,54);
   if(fault=="limit")Word(packet,start+164,1000000);
  }else if(address==DayCare[game]||game==1&&address==DayCare[game]+496){
   bool second=address!=DayCare[game];
   int slot=Seven?233:0;
   packet[16+slot]=(byte)(fault=="care"?2:1);
   if(!Seven)Word(packet,4,second?42u:31u);
   Stored(packet,slot+(Seven?1:8),(byte)(second?4:1));
   if(Seven||second)packet[16+(Seven?472:480)]=1;
  }else throw new Exception("Unexpected RPC "+address.ToString("X8"));
  return packet;
 }
 static string[] Snapshot(string fault){
  var read=new Func<int,int,byte[]>((a,n)=>Packet(a,n,fault));
  var rows=(string[])Read("Empty");
  string prefix=code.Substring(0,3);
  string stats=(string)Read("CtrSummary",prefix,rows,read);
  string care=(string)Read("CtrCare",prefix,read);
  Check(rows[1]=="123","identity");
  rows[2]="1 123 5 0 20 10 10 10 10 10 20 65 1 10 45 10 52 10 242 10";
  return rows.Concat(new[]{stats,care}.Where(line=>line!=null)).ToArray();
 }
 static void Update(string[] rows){Call("UpdateTeam",rows,null);}
 static void Test(){
  stamps=0x4081;
  var good=Snapshot("");
  Check(good[9]==(Seven?"-1 16513 1 25 2 120":"-1 133 1 25 2 200"),"badge or medicine "+good[9]);
  if(!Seven)Check(Snapshot("badge")[9]=="-1 18 1 25 2 200","Misc6 badge copy");
  Check(Snapshot("bag")[9]==(Seven?"-1 16513":"-1 133"),"short bag lost progress");
  Check(good[10].StartsWith(Seven?"stats 3900 77 14 44 98 4 100 ":"stats 3900 77 14 44 101 100 "),"record order");
  Check(good[11]==(Seven?"care 0 0 1 0 1 0 1":game==1?"care 1 31 0 0 0 1 0 1 42 0 0 1 4 0":"care 1 31 0 0 0 1 0"),"day care");
  Update(good);
  Check((int)Get(Seven?"stampMask":"mask")== (Seven?stamps:133),"badge mask");
  Check(((long[])Get("bag"))[4]==2&&((long[])Get("gameCounters")).Length==42,"bag or counters");
  Check((long)Call("NdsHealingTotal",20L,true)==(Seven?240:400),"uncapped HP");
  Draw("home");
  Call("ShowCounters");
  Draw("overview");
  string more=Seven?"moreStats7":"moreStats6";
  string first=Find(more).Text;
  for(int n=2;n<=4;n++){
   Click(more);Check(Find(more).Text.Contains(n+"/4"),"more "+n);Draw("page"+n);
  }
  Click(more);Draw(null);Click(more);
  Check(Find(more).Text==first,"overview wrap");
  Click("counter1");Draw("care");
  Check(!Find(more).Visible&&((long[])Get("daycareData")).Length==(game==1?14:7),"day care overlap");
  if(game==1){Click("counter2");Draw("care2");}
  Update(Snapshot("care"));
  Check(Get("daycareData")==null&&Get("gameCounters")!=null,"stale day care");
  Update(good);
  int tab=game==1?3:2;
  Click("counter"+tab);
  var list=(ListBox)Find(Seven?"recordDetails7":"recordDetails6");
  Check(list.Visible&&!Find(more).Visible&&list.Items.Count==RecordCount[game],"record count "+list.Items.Count);
  list.TopIndex=6;Draw("records");
  var fields=(Array)type.GetProperty("StatFields",Instance).GetValue(panel,null);
  var id=fields.GetValue(0).GetType().GetField("id",Instance);
  var ids=list.Items.Cast<int>().ToDictionary(i=>(int)id.GetValue(fields.GetValue(i)),i=>i);
  if(game==1)Check(((long[])Get("details5"))[ids[182]]==7,"OR/AS upper bound");
  if(Seven)Check(((long[])Get("details5"))[ids[41]]==87,"Z-Moves");
  Update(Snapshot("limit"));
  Check(list.Items.Count==(game==0?RecordCount[game]:1)&&((long[])Get("gameCounters")).Length==42,"record limit");
  Update(Snapshot("anchor"));
  Check(list.Items.Count==1&&((long[])Get("gameCounters")).Length==(Seven?5:4),"mismatched anchor");
  Update(good);
  Check(list.Items.Count==RecordCount[game],"records did not recover");
  if(Seven){
   Click("counter3");
   var stampList=(ListBox)Find("stampList");
   var count=Find("stampCount");
   Check(stampList.Visible&&!list.Visible&&!Find(more).Visible&&stampList.Items.Count==15,"stamp tab");
   Check(count.Text.Contains("3 / 15")&&!count.Bounds.IntersectsWith(stampList.Bounds),"stamp count or overlap");
   Draw("stamps");
   stamps=0;Update(Snapshot(""));Draw(null);
   Check((int)Get("stampMask")==0&&count.Text.Contains("0 / 15")&&stampList.Visible,"stale stamps");
   stamps=32767;Update(Snapshot(""));Draw("full");
   Check((int)Get("stampMask")==32767&&count.Text.Contains("15 / 15"),"full stamps");
   Update(Snapshot("wallet"));Draw(null);
   Check((int)Get("stampMask")==-1&&!stampList.Visible&&Get("bag")!=null&&Get("gameCounters")==null,"missing wallet");
   Update(good);
   Check(stampList.Visible&&count.Text.Contains("3 / 15"),"stamps did not recover");
   Press(Keys.Control|Keys.Shift|Keys.Tab);
   Check(list.Visible&&!stampList.Visible,"stamp to records");
  }
  Click("counter0");
  Check(Find(more).Visible&&!list.Visible&&Find(more).Text==first,"overview reset");
  Update(Snapshot("duplicate"));
  Check(Get("bag")==null&&Get("gameCounters")!=null,"duplicate medicine");
  Press(Keys.Escape);
  Check(Get("counterPanel")==null,"exit");
  Update((string[])Read("Empty"));
  Check(Get("gameCounters")==null&&Get("daycareData")==null,"clear");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");reader=app.GetType("PartyReader");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  if(args.Length>1)preview=args[1]+args[0];
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-ctr-records-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string gameCode in new[]{"EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    code=gameCode;game=Array.IndexOf(new[]{"EK","EC","BN","A2"},code.Substring(0,2));
    foreach(int width in new[]{300,355})using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
     type.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(scratch.FullName,code+width));
     panel.Size=new Size(width,234);panel.CreateControl();
     Test();
    }
   }
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
