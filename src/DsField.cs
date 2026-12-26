using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading.Tasks;

public partial class Pilot {
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int dsChoices(uint[] q,int size,[Out]uint[] output,int capacity);
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int dsGenerate(uint[] q,int size,[Out]uint[] output,int capacity);
 FieldWindow dsField;
 internal bool CloseDsField(){
  if(dsField==null||dsField.IsDisposed)return true;
  if(dsField.Working){dsField.Reveal();return false;}
  dsField.Close();return true;
 }
 internal void EditLinkedProfile(string path){
  if(dsField!=null&&!dsField.IsDisposed&&!dsField.Working&&dsField.GamePath==path&&dsField.DsMode==0)
   dsField.EditDsProfile();
 }
 internal void OpenDsField(Process process,string code,string path,int mode){
  int kind=mode==4?0:mode==18?1:2;
  if(dsField!=null&&!dsField.IsDisposed&&dsField.GamePath==path&&dsField.DsMode==kind&&!dsField.DsExited){
   if(process!=null)dsField.BindDs(process);
   dsField.Reveal();return;
  }
  if(!CloseDsField())return;
  var session=new DsSession(process,code,path,kind);
  dsField=new FieldWindow(this,kind==2,null,session);
  dsField.Reveal();
 }
 sealed class DsSession {
  internal Process Child;
  internal readonly string Path,Code;
  internal readonly uint Version;
  internal readonly int Mode,Revision;
  internal readonly Keys[] Keys;
  internal readonly PartyReader Reader;
  internal PlatinumRam Ram;
  internal readonly byte[] Bytes=new byte[0x400000];
  internal string[] Members=PartyReader.Empty();
  internal ulong Seed;
  internal uint Id;
  internal bool Ready;
  internal DsSession(Process process,string code,string path,int mode){
   Child=process;Code=code;Path=path;Mode=mode;
   Version=(uint)Array.IndexOf("ADA APA CPU IPK IPG IRB IRA IRE IRD".Split(),code.Substring(0,3));
   using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){f.Position=30;Revision=f.ReadByte();}
   Keys=SharedMap();Ram=new PlatinumRam(process,code);Reader=new PartyReader(code);
  }
  internal bool SampleSeed(){
   int address=Reader.SeedAddress((Code=="ADAJ"||Code=="APAJ")&&(Bytes[0x3ffe6c]&15)==12);
   if(address<0||!Ram.Ready()||!Ram.Read(address,probe))return false;
   Seed=Version<5?BitConverter.ToUInt32(probe,0):BitConverter.ToUInt64(probe,0);
   return true;
  }
  readonly byte[] probe=new byte[8];
  internal bool Read(){
   Ready=false;
   if(Child==null||Child.HasExited||!Ram.Snapshot(Bytes))return false;
   Members=Reader.Nds(Bytes);
   Ready=ulong.TryParse(Members[0],NumberStyles.HexNumber,null,out Seed)&&uint.TryParse(Members[1],out Id)&&Id!=0;
   return Ready;
  }
  internal string[] Slots(){return Mode==2?Reader.Nds(Bytes,true):Members;}
 }
 sealed partial class FieldWindow {
  readonly DsSession ds;
  bool DS{get{return ds!=null;}}
  bool DsStatic{get{return DS&&ds.Mode==0;}}
  bool Five{get{return DS&&version>=5;}}
  internal int DsMode{get{return ds.Mode;}}
  internal bool DsExited{get{return ds.Child!=null&&ds.Child.HasExited;}}
  void BindSession(Process child){
   ds.Child=child;ds.Ram=new PlatinumRam(child,code);previous=Rectangle.Empty;
  }
  internal void BindDs(Process child){if(ds.Child==null)BindSession(child);}
  DateTime? dsClock;
  int dsButtons,buttonCounts=7;
  int[] bootButtons;
  ulong? expectedBoot;
  ulong observedBoot;
  bool? bootMatched;
  DateTime checkBootAt;
  internal static string BootKeyText(int mask){
   if(mask==0)return UI.T("无","None");
   var names=new[]{"A","B","Select","Start","→","←","↑","↓","R","L","X","Y"};
   var keys=new List<string>();
   for(int i=0;i<12;i++)if((mask&(1<<i))!=0)keys.Add(names[i]);
   return String.Join("+",keys);
  }
  internal static IEnumerable<int> BootKeys(int counts){
   for(int count=0;count<=8;count++)if((counts&(1<<count))!=0)
    for(int keys=0;keys<4096;keys++){
     if((keys&48)==48||(keys&192)==192||(keys&780)==780)continue;
     int n=0;for(int b=keys;b!=0;b&=b-1)n++;
     if(n==count)yield return keys;
    }
  }
  Action useBootResult;
  readonly Timer dsTimer=new Timer{Interval=150};
  readonly CheckBox dsFollow=new CheckBox{Text=UI.T("跟随窗口","Follow"),Checked=true};
  readonly CheckBox regionalDex=new CheckBox{Text=UI.T("取得全国图鉴前","Regional Dex")};
  readonly CheckBox swarm=new CheckBox{Text=UI.T("大量出现","Swarm")};
  readonly CheckBox memory=new CheckBox{Text=UI.T("记忆连接","Memory Link")};
  readonly CheckBox charm=new CheckBox{Text=UI.T("闪耀护符","Shiny Charm")};
  readonly CheckBox international=new CheckBox{Text=UI.T("异国","Masuda")};
  readonly ComboBox period=Combo();
  readonly HashSet<string> oldMembers=new HashSet<string>();
  DateTime verifyBy;
  bool dsReady;
  readonly Button dsProfile=new Button();
  uint? plannedTrainer;
  ulong[] bootSeeds;
  DateTime[] bootTimes;
  CheckBox pidFirst,infiniteSearch;
  HashSet<uint> pfStarterSeeds;
  string pfCacheFile;
  // PokéFinder IVCacheSearcher writes Entralink, normal and roamer seed lists.
  static HashSet<uint> ReadStarterCache(string path,bool sequel){
   using(var reader=new BinaryReader(File.OpenRead(path))){
    if(reader.ReadUInt32()!=0xd08cb7c0||reader.ReadUInt32()!=0)throw new InvalidDataException();
    uint max=reader.ReadUInt32();
    if(max>100000)throw new InvalidDataException();
    int index=(int)max+5+(sequel?2:0);
    long total=0,skip=0;uint count=0;
    for(int i=0;i<3*max+11;i++){
     uint length=reader.ReadUInt32();
     if(i==index){skip=total;count=length;}
     total+=length;
    }
    var stream=reader.BaseStream;
    if(stream.Length-stream.Position!=total*4||count==0||count>2000000)throw new InvalidDataException();
    stream.Position+=skip*4;
    var result=new HashSet<uint>();
    for(int i=0;i<count;i++)result.Add(reader.ReadUInt32());
    return result;
   }
  }
  static bool CoveredByPF(uint[] q,int mask){
   return mask==6||mask==8||(q[14]>=30&&q[16]>=30&&q[18]>=30&&
    (q[15]>=30||q[17]>=30)&&(q[19]>=30||q[25]<=1));
  }
  DateTimePicker bootFrom,bootTo;
  bool PidFirst4 { get{return DsStatic&&!Five&&query!=null&&(query[45]&0x40000)!=0;} }
  void PlanStarterIds(){
   int row=Selected;
   if(row<0||!reverse||query==null||query[2]!=0||searchingBoot)return;
   if(ds.Child!=null&&!ds.Child.HasExited){summary.Text=UI.T("请先关闭游戏再规划新档","Close the game before planning new IDs");return;}
   uint pid=data[row+1];int kind=(int)(query[45]>>16)&3;
   if(!Five){
    if(kind==0)kind=(int)query[10];
    if(kind==0)kind=3;
    var ids4=new DsIds(null,code,Icon,clock=>pilot.Home.StartPlannedDs(GamePath,clock));
    var original=query;
    ids4.Show();
    var candidates=new HashSet<uint>();
    foreach(int j in order)candidates.Add(data[j+1]);
    ids4.PlanPid4(pid,kind,candidates,plannedTrainer,(pair,matchedPid)=>{
     if(IsDisposed||query!=original||order==null)return;
     plannedTrainer=identity=pair;query[7]=pair;
     int first=-1;
     for(int i=0;i<order.Length;i++){
      int j=order[i];
      data[j+8]=(uint)ShinyType(data[j+1],pair);
      if(first<0&&data[j+1]==matchedPid)first=i;
     }
     if(first>=0&&first<table.RowCount&&(Selected<0||data[Selected+1]!=matchedPid))table.CurrentCell=table[0,first];
     table.Invalidate();
     summary.Text="PID "+matchedPid.ToString("X8")+"    TID "+(pair&65535).ToString("D5")+"    SID "+(pair>>16).ToString("D5");
    });
    return;
   }
   if(cachedMac!=bootMac||cachedTimer!=bootTimer||cachedHardware!=bootHardware){
    summary.Text=UI.T("启动参数已更改，请重新检索","Boot settings changed. Search again.");return;
   }
   var date=bootTimes[row/11].Date;
   int lang="EFDIJKS".IndexOf(code[3]);
   int keys=bootButtons[row/11];
   ulong[] seeds;
   if(!daySeeds.TryGetValue(date.AddTicks(keys),out seeds)){
    seeds=new ulong[86400];
    if(lang<0||dsBootKeys((uint)keys,version,(uint)lang,bootMac,bootTimer,bootHardware,(uint)(2451545+(date-new DateTime(2000,1,1)).Days),0,86400,seeds)!=86400)return;
   }
   int margin=code=="IRBJ"||code=="IRAJ"?1:0;
   int best=100,chosen=-1;
   uint match=0;
   for(int second=0;second<seeds.Length&&best>margin;second++){
    ulong state=seeds[second];
    int intro=DsTrainer.Intro(state,version>=7);
    for(int i=0;i<intro+margin;i++)state=DsTrainer.Next(state);
    for(int i=margin;i<best;i++,state=DsTrainer.Next(state)){
     uint pair=DsTrainer.Pair5(state);
     int type=ShinyType(pid,pair);
     if(type==0||kind>0&&kind<3&&type!=kind)continue;
     chosen=second;best=i;match=pair;break;
    }
   }
   if(chosen>=0){
    DateTime at=date.AddSeconds(chosen);
    var ids=new DsIds(null,code,Icon,clock=>pilot.Home.StartPlannedDs(GamePath,clock??at,keys),(time,buttons)=>pilot.Home.StartPlannedDs(GamePath,time,buttons),()=>pilot.Home.DsChannel);
    ids.Show();ids.SetStarterPlan(pid,match,seeds[chosen],at,BootKeyText(keys));
    plannedTrainer=match;
    pidFirst.Checked=false;
    summary.Text="PID "+pid.ToString("X8")+"    TID "+(match&65535).ToString("D5")+"    SID "+(match>>16).ToString("D5");
    return;
   }
   summary.Text=UI.T("当天未找到匹配的 TID/SID","No matching IDs that day");
  }
  volatile bool cancelBoot;
  bool searchingBoot;
  readonly Dictionary<DateTime,ulong[]> daySeeds=new Dictionary<DateTime,ulong[]>();
  readonly Dictionary<DateTime,uint[]> starterIVs=new Dictionary<DateTime,uint[]>();
  [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
  static extern int dsStarterIVs(uint version,ulong[] seeds,uint count,[Out]uint[] output);
  static bool MatchStarterIVs(uint packed,uint[] q,int mask){
   int high=0,perfectCount=0;
   for(int i=0;i<6;i++,packed>>=5){
    uint iv=packed&31;
    if(iv<q[14+i]||iv>q[20+i])return false;
    if(iv>=30)high++;
    if(iv==31)perfectCount++;
   }
   return mask>=7?high>=mask-2:perfectCount>=mask;
  }
  readonly Queue<DateTime> dayOrder=new Queue<DateTime>();
  ulong cachedMac;
  uint cachedTimer,cachedHardware;
  static DateTimePicker BootDate(){
   return new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd",
    MinDate=new DateTime(2000,1,1),MaxDate=new DateTime(2099,12,31),Value=new DateTime(2000,1,1)};
  }
  ulong bootMac;
  uint bootTimer,bootHardware;
  bool profileReady;
  string ProfileFile{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",code,"boot-profile.txt");}}
  [DllImport("pilot_pf3.dll")] internal static extern int dsBootKeys(uint keys,uint version,uint language,ulong mac,uint timer,uint hardware,uint day,uint start,uint count,[Out]ulong[] seeds);
  // Hardware stays with the emulator. Keep trainer overrides separate for each save.
  string LegacyTrainer{get{var lines=File.Exists(ProfileFile)?File.ReadAllLines(ProfileFile):new string[0];return lines.Length>3?lines[3]:"";}}
  string TrainerFile{get{return Path.Combine(Path.GetDirectoryName(ProfileFile),"trainers",Path.GetFileName(Library.Battery(GamePath,code))+".txt");}}
  void LoadProfile(){
   try{
    if(Five&&DsStatic&&File.Exists(ProfileFile+".ivpath")){
     try{
      var file=File.ReadAllText(ProfileFile+".ivpath");
      pfStarterSeeds=ReadStarterCache(file,version>=7);pfCacheFile=file;
     }catch(Exception){pfStarterSeeds=null;pfCacheFile=null;}
    }
    if(!File.Exists(ProfileFile))return;
    var p=File.ReadAllLines(ProfileFile);uint id;
    int counts;if(p.Length>=5&&int.TryParse(p[4],out counts)&&counts>0&&counts<512)buttonCounts=counts;
    string trainer=File.Exists(TrainerFile)?File.ReadAllText(TrainerFile):p.Length>=4?p[3]:"";
    if(uint.TryParse(trainer,out id))plannedTrainer=id;
    profileReady=p.Length>=3&&ulong.TryParse(p[0],out bootMac)&&uint.TryParse(p[1],out bootTimer)&&uint.TryParse(p[2],out bootHardware)&&bootMac<(1UL<<48)&&bootTimer>0&&bootTimer<=65535&&bootHardware<=0xffffff&&ValidMac(bootMac.ToString("X12"));
    if(Five&&File.Exists(MacFile)&&CleanMac(File.ReadAllText(MacFile))!=bootMac.ToString("X12"))profileReady=false;
   }catch(IOException){}
  }
  void SetupBootDates(){
   bootFrom=BootDate();bootTo=BootDate();
   var file=Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(ProfileFile)),"static5-dates.txt");
   try{
    if(File.Exists(file)){
     string[] dates=File.ReadAllLines(file);
     var pickers=new[]{bootFrom,bootTo};
     for(int i=0;i<2&&i<dates.Length;i++){
      DateTime value;
      if(DateTime.TryParseExact(dates[i],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out value)
         &&value>=pickers[i].MinDate&&value<=pickers[i].MaxDate)pickers[i].Value=value;
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   EventHandler save=(o,e)=>{
    try{
     Directory.CreateDirectory(Path.GetDirectoryName(file));
     File.WriteAllLines(file,new[]{bootFrom.Value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
       bootTo.Value.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)});
    }catch(IOException){}catch(UnauthorizedAccessException){}
   };
   bootFrom.ValueChanged+=save;bootTo.ValueChanged+=save;
  }
  string MacFile{get{return Path.Combine(Path.GetDirectoryName(ProfileFile),"mac.txt");}}
  internal static string CleanMac(string value){return value.Trim().Replace(":","").Replace("-","").ToUpperInvariant();}
  internal static bool ValidMac(string value){
   ulong n;
   return value.Length==12&&ulong.TryParse(value,NumberStyles.AllowHexSpecifier,null,out n)&&n!=0&&(n&(1UL<<40))==0;
  }
  internal void EditDsProfile(){
   using(var f=new Form{Text=UI.T("检索设置","Search settings"),Font=Font,Icon=Icon,BackColor=Color.White,ClientSize=new Size(420,Five?410:152),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
    var keyChecks=new CheckBox[9];
    if(Five){
     Caption(f,UI.T("启动按键数","Buttons held at startup"),16,218,389);
     for(int i=0;i<9;i++){
      var box=keyChecks[i]=new CheckBox{Text=i.ToString(),Checked=(buttonCounts&(1<<i))!=0};
      Put(f,box,16+i*43,243,43,29);
     }
    }
    var cache=pfStarterSeeds;var path=pfCacheFile;
    var id=plannedTrainer??ds.Id;
    var use=new CheckBox{Text=UI.T("指定 TID/SID","Use trainer IDs"),Checked=plannedTrainer.HasValue||ds.Ready};
    Put(f,use,16,41,135,30);
    var t=Number(65535,(int)(id&65535));var s=Number(65535,(int)(id>>16));
    Caption(f,"TID",156,15,110);Caption(f,"SID",285,15,110);Put(f,t,156,42,116,29);Put(f,s,285,42,116,29);
    t.Enabled=s.Enabled=use.Checked;use.CheckedChanged+=(o,e)=>t.Enabled=s.Enabled=use.Checked;
    var fields=new TextBox[5];
    var custom=new CheckBox{Text=UI.T("自定义 MAC","Custom MAC"),Checked=Five&&File.Exists(MacFile)};
    string original=custom.Checked?CleanMac(File.ReadAllText(MacFile)):"";
    Func<bool> saveMac=()=>{
     string value=custom.Checked?CleanMac(fields[0].Text):"";
     if(custom.Checked&&!ValidMac(value)){MessageBox.Show(f,UI.T("请输入有效的 12 位 MAC 地址","Enter a valid 12-digit MAC"));return false;}
     if(value==original)return true;
     if(ds.Child!=null&&!ds.Child.HasExited){MessageBox.Show(f,UI.T("请先关闭游戏再更换 MAC","Close the game before changing MAC"));return false;}
     try{
      Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile));
      if(custom.Checked)File.WriteAllText(MacFile,value);else File.Delete(MacFile);
      original=value;profileReady=false;
      File.WriteAllLines(ProfileFile,new[]{"","","",LegacyTrainer});
      return true;
     }catch(IOException ex){MessageBox.Show(f,ex.Message);return false;}
    };
    if(Five){
     var choose=new Button();
     var fileName=new Label{Text=Path.GetFileName(path),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
     Put(f,fileName,167,294,232,35);
     string add=UI.T("导入个体值缓存","Load IV cache"),remove=UI.T("移除缓存","Remove cache");
     ButtonAt(f,choose,cache==null?add:remove,16,294,144,()=>{
      if(cache!=null){cache=null;path=null;fileName.Text="";choose.Text=add;return;}
      using(var open=new OpenFileDialog{Filter="PokéFinder (*.ivcache)|*.ivcache"}){
       if(open.ShowDialog(f)!=DialogResult.OK)return;
       try{
        cache=ReadStarterCache(open.FileName,version>=7);path=open.FileName;
        fileName.Text=Path.GetFileName(path);choose.Text=remove;
       }catch(Exception){MessageBox.Show(f,UI.T("请选择包含初始帧 0 的有效 PokéFinder 个体值缓存","Select a valid PokéFinder IV cache starting at 0"));}
      }
     });
     string[] names={"MAC","Timer0","VCount","VFrame","GxStat"};
     string[] values={bootMac.ToString("X12"),bootTimer.ToString("X4"),(bootHardware&255).ToString("X2"),(bootHardware>>8&255).ToString("X2"),(bootHardware>>16).ToString("X2")};
     for(int i=0;i<5;i++){
      int x=i==0?16:16+(i-1)*99,y=i==0?90:156,w=i==0?237:88;
      Caption(f,i==0?UI.T("MAC 地址","MAC address"):names[i],x,y,w);
      fields[i]=new TextBox{Text=profileReady?values[i]:"",MaxLength=i==0?17:values[i].Length,BackColor=Color.White,ForeColor=Color.Black,CharacterCasing=CharacterCasing.Upper};
      Put(f,fields[i],x,y+25,w,30);
     }
     Put(f,custom,266,113,135,30);
     if(custom.Checked)fields[0].Text=original;
     fields[0].ReadOnly=!custom.Checked;
     custom.CheckedChanged+=(o,e)=>{
      fields[0].ReadOnly=!custom.Checked;
      if(!custom.Checked)fields[0].Clear();else fields[0].Focus();
      for(int i=1;i<5;i++)fields[i].Clear();
     };
     var read=new Button();
     string readLabel=UI.T("读取启动参数","Read boot settings");
     fields[0].TextChanged+=(o,e)=>{
      for(int i=1;i<5;i++)fields[i].Clear();
      if(read.Enabled)read.Text=readLabel;
     };
     for(int i=1;i<5;i++)fields[i].TextChanged+=(o,e)=>{if(read.Enabled)read.Text=readLabel;};
     custom.CheckedChanged+=(o,e)=>read.Text=readLabel;
     var poll=new System.Windows.Forms.Timer{Interval=250};
     f.FormClosed+=(o,e)=>poll.Dispose();
     var until=DateTime.MinValue;
     Action sample=()=>{
      if(ds.Child==null||ds.Child.HasExited)return;
      string file=pilot.Home.DsChannel;
      try{
       if(File.Exists(file+".mac")&&!custom.Checked)fields[0].Text=CleanMac(File.ReadAllText(file+".mac"));
       if(!File.Exists(file+".boot"))return;
       var parts=File.ReadAllLines(file+".boot");uint timer,hw;
       if(parts.Length!=3||!ValidMac(CleanMac(parts[0])))return;
       if(!custom.Checked)fields[0].Text=CleanMac(parts[0]);
       if(!uint.TryParse(parts[1],out timer)||!uint.TryParse(parts[2],out hw)||
          timer==0||timer>65535||hw>0xffffff||CleanMac(parts[0])!=CleanMac(fields[0].Text))return;
       fields[1].Text=timer.ToString("X4");
       for(int i=0;i<3;i++)fields[i+2].Text=((hw>>(8*i))&255).ToString("X2");
       poll.Stop();read.Enabled=true;read.Text=UI.T("已读取","Read complete");
      }catch(IOException){}
     };
     poll.Tick+=(o,e)=>{
      sample();
      if(poll.Enabled&&(DateTime.UtcNow>until||ds.Child.HasExited)){
       poll.Stop();read.Enabled=true;read.Text=UI.T("未读取到，重试","Retry");
      }
     };
     ButtonAt(f,read,readLabel,16,359,195,()=>{
      if(!saveMac())return;
      if(ds.Child==null){
       var child=pilot.Home.StartPlannedDs(GamePath,null);
       if(child==null)return;
       BindSession(child);
      }
      for(int i=1;i<5;i++)fields[i].Clear();
      until=DateTime.UtcNow.AddSeconds(25);read.Enabled=false;read.Text=UI.T("正在读取","Reading");poll.Start();sample();
     });
     sample();
    }
    var ok=new Button();ButtonAt(f,ok,UI.T("确定","OK"),278,f.ClientSize.Height-51,123,()=>{
     if(Five){
      int counts=0;
      for(int i=0;i<9;i++)if(keyChecks[i].Checked)counts|=1<<i;
      if(counts==0){MessageBox.Show(f,UI.T("请选择启动按键数","Choose button counts"));return;}
      if(!saveMac())return;
      if(!ValidMac(CleanMac(fields[0].Text))){MessageBox.Show(f,UI.T("请先读取启动参数","Read boot settings first"));return;}
      var v=new ulong[5];
      for(int i=0;i<5;i++)if(!ulong.TryParse(i==0?CleanMac(fields[i].Text):fields[i].Text,NumberStyles.AllowHexSpecifier,null,out v[i])||i==1&&v[i]==0){fields[i].Focus();fields[i].SelectAll();return;}
      buttonCounts=counts;bootMac=v[0];bootTimer=(uint)v[1];bootHardware=(uint)(v[2]|v[3]<<8|v[4]<<16);profileReady=true;
     }
     plannedTrainer=use.Checked?(uint?)((uint)t.Value|((uint)s.Value<<16)):null;
     try{
      Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile));
      if(Five){
       if(path!=null)File.WriteAllText(ProfileFile+".ivpath",path);
       else File.Delete(ProfileFile+".ivpath");
      }
      Directory.CreateDirectory(Path.GetDirectoryName(TrainerFile));
      Pilot.Atomic(TrainerFile,System.Text.Encoding.UTF8.GetBytes(plannedTrainer.ToString()));
      File.WriteAllLines(ProfileFile,new[]{bootMac.ToString(),bootTimer.ToString(),bootHardware.ToString(),LegacyTrainer,buttonCounts.ToString()});
     }catch(IOException ex){MessageBox.Show(f,ex.Message);return;}
     pfStarterSeeds=cache;pfCacheFile=path;
     if(pidFirst!=null&&use.Checked)pidFirst.Checked=false;
     f.DialogResult=DialogResult.OK;
    });
    f.AcceptButton=ok;f.ShowDialog(this);
   }
  }
  async System.Threading.Tasks.Task SearchBootTimes(uint[] q){
   if(!profileReady){
    summary.Text=UI.T("请先填写检索设置","Set up the DS profile first");
    EditDsProfile();
    if(profileReady&&!IsDisposed)GenerateDs();
    return;
   }
   int lang="EFDIJKS".IndexOf(code[3]);if(lang<0){summary.Text=UI.T("无法识别游戏语言","Unknown ROM language");return;}
   int size=(int)(q[6]*q[41]);
   var startDay=bootFrom.Value.Date;
   var upper=new int[6];
   for(int i=0;i<6;i++){
    if(q[14+i]>q[20+i]){summary.Text=UI.T("最低个体值不能超过最高值","Minimum exceeds maximum");return;}
    upper[i]=(int)q[20+i];
   }
   if(!EnoughPerfect(upper,IVRequirement(perfect))){
    summary.Text=UI.T("个体值预设与上限冲突","IV preset conflicts with limits");return;
   }
   bool unlimited=infiniteSearch.Checked;
   int days=((unlimited?bootTo.MaxDate.Date:bootTo.Value.Date)-startDay).Days+1;
   if(days<=0){summary.Text=UI.T("结束日期不能早于开始日期","End date precedes start date");return;}
   if(cachedMac!=bootMac||cachedTimer!=bootTimer||cachedHardware!=bootHardware){
    daySeeds.Clear();starterIVs.Clear();dayOrder.Clear();cachedMac=bootMac;cachedTimer=bootTimer;cachedHardware=bootHardware;
   }
   var rows=new List<uint>();var used=new List<ulong>();var times=new List<DateTime>();
   int mask=IVRequirement(perfect);bool non=shiny.SelectedIndex==4;
   var locked=new List<Control>();
   foreach(Control c in Controls)if(c!=generate&&c.Enabled&&!(c is Label)){locked.Add(c);c.Enabled=false;}
   searchingBoot=true;cancelBoot=false;
   generate.Text=UI.T("取消","Cancel");
   summary.Text=UI.T("正在检索","Searching");
   var buttons=new List<int>();var combos=new List<int>(BootKeys(buttonCounts));
   int progress=0,keyProgress=0;
   var timer=new System.Windows.Forms.Timer{Interval=200};
   timer.Tick+=(o,e)=>summary.Text=UI.T("正在检索  ","Searching  ")+startDay.AddDays(progress).ToString("yyyy-MM-dd")+"    "+(progress+1)+" / "+days+"    "+BootKeyText(keyProgress);
   timer.Start();
   try{
    await System.Threading.Tasks.Task.Run(()=>{
     var buf=new uint[size*11];var args=(uint[])q.Clone();
     for(int day=0;day<days&&!cancelBoot&&used.Count<100000;day++){
      progress=day;
      var date=startDay.AddDays(day);
      foreach(int keys in combos){
      if(cancelBoot||used.Count>=100000)break;
      keyProgress=keys;
      var cacheKey=date.AddTicks(keys);
      ulong[] seeds;
      if(!daySeeds.TryGetValue(date.AddTicks(keys),out seeds)){
       seeds=new ulong[86400];
       int n=dsBootKeys((uint)keys,version,(uint)lang,bootMac,bootTimer,bootHardware,(uint)(2451545+(date-new DateTime(2000,1,1)).Days),0,86400,seeds);
       if(n!=86400)throw new ArgumentException(UI.T("请检查检索设置","Check search settings"));
       if(dayOrder.Count>=32){var oldest=dayOrder.Dequeue();daySeeds.Remove(oldest);starterIVs.Remove(oldest);}
       daySeeds.Add(cacheKey,seeds);dayOrder.Enqueue(cacheKey);
      }
      uint[] spreads=null;
      bool useFile=pfStarterSeeds!=null&&q[2]==0&&q[40]==0&&q[41]==1&&CoveredByPF(q,mask);
      if(!useFile&&q[2]==0&&q[40]==0&&q[41]==1&&(mask>0||Array.Exists(new[]{14,15,16,17,18,19},i=>q[i]>0||q[i+6]<31))){
       if(!starterIVs.TryGetValue(cacheKey,out spreads)){
        spreads=new uint[seeds.Length];
        if(dsStarterIVs(version,seeds,(uint)seeds.Length,spreads)!=seeds.Length)throw new InvalidOperationException(UI.T("无法计算个体值","IV calculation failed"));
        starterIVs.Add(cacheKey,spreads);
       }
      }
      for(int k=0;k<seeds.Length&&!cancelBoot&&used.Count<100000;k++){
       if(useFile&&!pfStarterSeeds.Contains((uint)(seeds[k]>>32)))continue;
       if(spreads!=null&&!MatchStarterIVs(spreads[k],q,mask))continue;
       args[4]=(uint)seeds[k];args[42]=(uint)(seeds[k]>>32);
       int total=dsGenerate(args,47,buf,size);
       if(total<0)throw new ArgumentException(UI.T("请检查帧范围","Check frame range"));
       for(int i=0;i<total*11&&used.Count<100000;i+=11){
        if(non&&buf[i+8]!=0||mask>0&&mask<=6&&!EnoughPerfect(Values(buf[i+5]),mask))continue;
        for(int j=0;j<11;j++)rows.Add(buf[i+j]);
        used.Add(seeds[k]);times.Add(date.AddSeconds(k));buttons.Add(keys);
        if(unlimited)return;
       }
      }
      }
     }
    });
   }catch(Exception e){if(!IsDisposed)summary.Text=e.Message;return;}finally{
    timer.Dispose();searchingBoot=false;
    if(!IsDisposed){foreach(var c in locked)c.Enabled=true;generate.Text=UI.T("检索","Search");}
   }
   if(IsDisposed)return;
   data=rows.ToArray();bootSeeds=used.ToArray();bootTimes=times.ToArray();bootButtons=buttons.ToArray();order=new int[used.Count];
   for(int i=0;i<order.Length;i++)order[i]=i*11;
   table.RowCount=order.Length;
   if(cancelBoot)summary.Text=UI.T("已取消，保留 ","Canceled, kept ")+order.Length;
   else if(unlimited&&order.Length==0)summary.Text=UI.T("已搜至 2099-12-31，未找到结果","No match through 2099-12-31");
   else if(order.Length==0)summary.Text=UI.T("没有结果，请扩大检索日期范围","No results. Extend the date range.");
   else if(unlimited){
    table.CurrentCell=table[17,0];
    summary.Text=UI.T("已找到目标  ","Found  ")+bootTimes[0].ToString("yyyy-MM-dd HH:mm:ss");
   }else summary.Text=order.Length==100000?UI.T("显示前 100,000 条","First 100,000 results"):order.Length+UI.T(" 条"," results");
   SelectTarget();
  }
  void DsInputs(){
   LoadProfile();
   if(!Five){
    var seedMenu=new ContextMenuStrip();
    seedMenu.Items.Add("Seed to Time",null,(o,e)=>{
     uint value;
     if(uint.TryParse(seed.Text,NumberStyles.HexNumber,null,out value)&&!reverse)
      new SeedTimeWindow(value,DateTime.Now.Year,(at,d)=>PlanContinue4(value,at,d)).Show(this);
     else new SeedTimeWindow().Show(this);
    });
    seedMenu.Items.Add(UI.T("复制","Copy"),null,(o,e)=>{seed.SelectAll();seed.Copy();});
    seedMenu.Items.Add(UI.T("粘贴","Paste"),null,(o,e)=>seed.Paste());
    seed.ContextMenuStrip=seedMenu;
    seed.TextChanged+=(o,e)=>ClearContinue4();
    if(Eggs){
     var menu=new ContextMenuStrip();
     menu.Items.Add("Seed to Time",null,(o,e)=>{
      uint value;
      if(uint.TryParse(pickupSeed.Text,NumberStyles.HexNumber,null,out value))
       new SeedTimeWindow(value,DateTime.Now.Year,(at,d)=>PlanContinue4(value,at,d,true)).Show(this);
     });
     pickupSeed.ContextMenuStrip=menu;
     pickupSeed.TextChanged+=(o,e)=>{if(continuePickup4)ClearContinue4();};
    }
    Disposed+=(o,e)=>ClearContinue4();
   }
   if(Five){seed.MaxLength=16;seed.Text="";count.Value=1000;}
   else if(Eggs){seed.Text="";count.Value=100;}
   first.Maximum=pickup.Maximum=1000000;pickupCount.Value=Eggs&&!Five?100:1;
   if(!Eggs){
    Input(terrain,DsStatic?UI.T("分类","Category"):UI.T("遭遇类型","Encounter"),16,8,167);
    if(DsStatic){
     string labels=Five?UI.T("御三家|化石|礼物|定点|传说|配信|游走|阿铁|琉璃","Starters|Fossils|Gifts|Static|Legends|Events|Roamers|Curtis|Yancy"):
      UI.T("御三家|化石|礼物|游戏城|定点|传说|配信|游走","Starters|Fossils|Gifts|Game Corner|Static|Legends|Events|Roamers");
     var cats=labels.Split('|');
     for(int i=0;i<cats.Length;i++){
      var q=new uint[47];q[0]=version;q[2]=(uint)i;
      if(dsChoices(q,47,areas,512)>0){categories.Add((uint)i);terrain.Items.Add(cats[i]);}
     }
     StaticSpecies(194,280);
     Input(lead,UI.T("队首","Lead"),484,8,198);
     species.SelectedIndexChanged+=(o,e)=>{if(direction.SelectedIndex>=0)LoadOffset();};
    }else{
     Input(place,UI.T("地点","Location"),193,8,230);
     Input(species,UI.T("宝可梦","Pokémon"),433,8,249);
     foreach(var line in LoadText(version<3?"dppt":version<5?"hgss":version<7?"bw":"bw2")){
      var v=line.Split(new[]{','},2);uint n;if(v.Length==2&&uint.TryParse(v[0],out n))places[n]=v[1];
     }
     string types=Five?UI.T("草丛|深色草丛|摇动草丛|冲浪|水纹冲浪|钓鱼|水纹钓鱼","Grass|Dark grass|Rustling grass|Surf|Ripple surf|Fishing|Ripple fishing"):
      UI.T("草丛|冲浪|破旧钓竿|好钓竿|厉害钓竿","Grass|Surf|Old Rod|Good Rod|Super Rod");
     if(!Five&&version>=3)types+=UI.T("|碎岩|捕虫大赛|头锤|头锤 2|特殊头锤","|Rock Smash|Bug Contest|Headbutt|Headbutt 2|Special tree");
     terrain.Items.AddRange(types.Split('|'));
     Input(lead,UI.T("队首","Lead"),16,72,161);
     Input(period,Five?UI.T("季节","Season"):UI.T("时段","Time"),187,72,112);
     period.Items.AddRange((Five?UI.T("春|夏|秋|冬","Spring|Summer|Fall|Winter"):UI.T("早晨|白天|夜晚","Morning|Day|Night")).Split('|'));
     period.SelectedIndex=Five?0:1;
     period.SelectedIndexChanged+=(o,e)=>DsChoices();
     place.SelectedIndexChanged+=(o,e)=>Species();
     if(!Five&&version>=3){
      Put(this,regionalDex,307,96,204,27);regionalDex.Visible=false;
      regionalDex.CheckedChanged+=(o,e)=>DsChoices();
      terrain.SelectedIndexChanged+=(o,e)=>{
       bool contest=terrain.SelectedIndex==6;
       swarm.Visible=!contest;regionalDex.Visible=contest;
      };
     }
     Put(this,swarm,307,96,109,27);swarm.CheckedChanged+=(o,e)=>DsChoices();
     if(version<3){Put(this,feebas,425,96,134,27);feebas.CheckedChanged+=(o,e)=>DsChoices();}
    }
    SetupLead();
    terrain.SelectedIndexChanged+=(o,e)=>DsChoices();
    if(terrain.Items.Count>0)terrain.SelectedIndex=0;
    if(Five){
     int x=DsStatic?351:424;
     Input(pickup,UI.T("个体值初始帧","IV start"),x,72,DsStatic?158:119);
     Input(pickupCount,UI.T("个体值帧数","IV count"),DsStatic?521:x+129,72,DsStatic?161:129);
    }
   }else{
    Input(species,UI.T("子代","Offspring"),16,8,200);
    for(uint i=1;i<=(Five?649:493);i++){species.Items.Add(names[i-1]);dex.Add(i);}
    species.SelectedIndex=0;
    Put(this,international,234,32,140,28);
    if(!Five){
     Input(pickupSeed,UI.T("领蛋 Seed","Pickup seed"),16,72,200);
     Input(pickup,UI.T("领蛋起始帧","Pickup start"),226,72,155);Input(pickupCount,UI.T("领蛋数量","Pickup count"),391,72,155);
    }else{
     Input(stone,UI.T("母方不变之石","Mother's Everstone"),16,72,202);
     stone.Items.Add(UI.T("不携带","None"));stone.Items.AddRange(natures);stone.SelectedIndex=0;
     Input(method,UI.T("母方特性","Mother's ability"),232,72,157);
     method.Items.AddRange(UI.T("特性 1|特性 2|隐藏特性","Ability 1|Ability 2|Hidden").Split('|'));method.SelectedIndex=0;
    }
   }
   if(version>=7&&Eggs){
    Put(this,memory,408,96,140,27);
    Put(this,charm,548,96,133,27);
   }
   foreach(CheckBox c in new[]{memory,charm,international,swarm,regionalDex})c.CheckedChanged+=InvalidateRows;
  }
  readonly List<uint> categories=new List<uint>();
  uint[] DsQuery(){
   var q=new uint[47];q[0]=version;q[1]=(uint)ds.Mode;
   if(!Eggs)q[2]=DsStatic?categories[terrain.SelectedIndex]:(uint)terrain.SelectedIndex;
   q[11]=(uint)Math.Max(0,period.SelectedIndex);q[13]=!Five&&version>=3&&terrain.SelectedIndex==6?(regionalDex.Checked?4u:0):
    (swarm.Checked?1u:0)|(feebas.Checked?2u:0);
   q[45]=(memory.Checked?1u:0)|(charm.Checked?2u:0);return q;
  }
  void DsChoices(){
   if(terrain.SelectedIndex<0)return;
   var q=DsQuery();Array.Clear(areas,0,areas.Length);
   int n=dsChoices(q,q.Length,areas,512);
   if(DsStatic){
    templates.Clear();dex.Clear();levels.Clear();species.Items.Clear();
    // Keep the original PF template index, even when the display names coincide.
    for(int i=0;i<n;i++){
     templates.Add(areas[3*i]);dex.Add(areas[3*i+1]);levels.Add(areas[3*i+2]);
    }
    species.DropDownWidth=species.Width;
    for(int i=0;i<n;i++){
     string label=names[dex[i]-1];
     bool duplicate=false,sameLevel=false;
     for(int j=0;j<n;j++){
      if(i==j||dex[i]!=dex[j])continue;
      duplicate=true;
      if(levels[i]==levels[j])sameLevel=true;
     }
     if(duplicate)label+=sameLevel?"    #"+(templates[i]+1):"    "+UI.T("等级","Level")+" "+levels[i];
     species.Items.Add(label);
     species.DropDownWidth=Math.Max(species.DropDownWidth,TextRenderer.MeasureText(label,species.Font).Width+SystemInformation.VerticalScrollBarWidth+10);
    }
    if(n>0)species.SelectedIndex=0;
   }else{
    place.Items.Clear();
    for(int i=0;i<n;i++){
     uint id=areas[14*i];string name;place.Items.Add(places.TryGetValue(id,out name)?name:"#"+id);
    }
    if(n>0)place.SelectedIndex=0;else Species();
   }
  }
  void ReadDsSeed(){
   if(!ds.Read())return;
   if(Five||Eggs){
    ulong start;int frame;
    if(!Five)pickupSeed.Text=ds.Seed.ToString("X8");
    if(!ds.Reader.InitialSeed(ds.Bytes,out start,out frame)){
     InvalidateRows(null,null);
     summary.Text=UI.T("未识别初始 Seed，请手动输入后生成。","Enter the initial seed, then generate.");return;
    }
    if(Five&&expectedBoot!=start){expectedBoot=null;bootMatched=null;dsClock=null;dsButtons=0;}
    seed.Text=start.ToString(Five?"X16":"X8");
   }else{seed.Text=ds.Seed.ToString("X8");first.Value=0;}
   GenerateDs();
  }
  async void GenerateDs(){
   if(searchingBoot){cancelBoot=true;return;}
   ClearResults();
   if(species.SelectedIndex<0||!Eggs&&!DsStatic&&place.SelectedIndex<0){summary.Text=UI.T("没有可用目标","No target");return;}
   var q=query=DsQuery();ulong initial=0;
   if(!reverse&&!ulong.TryParse(seed.Text,NumberStyles.HexNumber,null,out initial)||
      !uint.TryParse(pickupSeed.Text,NumberStyles.HexNumber,null,out q[43])){
    summary.Text=UI.T("请输入初始 Seed","Enter the initial seed.");return;
   }
   q[3]=DsStatic?templates[species.SelectedIndex]:(uint)Math.Max(0,place.SelectedIndex);
   q[4]=(uint)initial;q[42]=(uint)(initial>>32);
   q[5]=(uint)first.Value;q[6]=(uint)count.Value;
   identity=ds.Read()?(uint?)ds.Id:plannedTrainer;
   bool planPid=DsStatic&&q[2]==0&&shiny.SelectedIndex!=4&&
    (Five?(reverse?pidFirst.Checked||!identity.HasValue:!identity.HasValue):
     reverse&&(pidFirst.Checked||!identity.HasValue&&shiny.SelectedIndex!=0));
   if(planPid){
    identity=null;
    if(reverse)pidFirst.Checked=true;
   }
   if(!planPid&&!identity.HasValue&&shiny.SelectedIndex!=0){
    summary.Text=DsStatic?UI.T("请在检索设置中填写 TID/SID","Set trainer IDs in search settings"):UI.T("需要先读取训练家 ID","Read trainer IDs first.");return;
   }
   q[7]=identity.GetValueOrDefault();q[8]=(uint)nature.Mask;q[9]=PackedFilters();q[10]=(uint)shiny.SelectedIndex%4;
   if(planPid){q[45]|=q[10]<<16;if(!Five)q[45]|=0x40000;q[10]=0;}
   q[12]=dex[species.SelectedIndex];
   for(int i=0;i<12;i++){
    q[14+i]=(uint)bounds[i/6,i%6].Value;
    if(Eggs)q[26+i]=(uint)parents[i/6,i%6].Value;
   }
   q[38]=(uint)leadValue;q[39]=(uint)Math.Max(0,stone.SelectedIndex);
   q[40]=(uint)pickup.Value;q[41]=(uint)pickupCount.Value;
   if(Five&&DsStatic&&IVRequirement(perfect)==7)q[45]|=5u<<8;
   q[44]=international.Checked?1u:0;q[46]=(uint)Math.Max(0,method.SelectedIndex);
   if(q[6]>100000/q[41]){summary.Text=UI.T("两项搜索数量相乘不能超过 100,000","Combined search limit is 100,000.");return;}
   if(reverse&&Five){await SearchBootTimes(q);return;}
   if(reverse){if(!CheckWildRange(q))return;q[45]|=4;q[43]=(uint)delayMin.Value;q[40]=(uint)delayMax.Value;}
   int capacity=reverse?100000:(int)(q[6]*q[41]);data=new uint[capacity*11];
   int total=reverse?await SearchWild(q,data,capacity):dsGenerate(q,q.Length,data,capacity);
   if(IsDisposed)return;
   if(total==-2){summary.Text=UI.T("结果过多，请缩小范围","Too many results");return;}
   if(total<0){summary.Text=UI.T("请检查个体值和帧范围","Check IVs and frames.");return;}
   var matches=new List<int>(total);
   for(int i=0;i<total*11;i+=11){
    if(shiny.SelectedIndex==4&&data[i+8]!=0)continue;
    if(IVRequirement(perfect)>0&&!EnoughPerfect(Values(data[i+5]),IVRequirement(perfect)))continue;
    matches.Add(i);
   }
   order=matches.ToArray();table.RowCount=order.Length;
   summary.Text=order.Length.ToString("N0")+UI.T(" 条"," results")+(PidFirst4&&order.Length>0?UI.T(" · 选择 PID 后检索 TID/SID"," · Select a PID to find IDs"):"");SelectTarget();
  }
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr key,IntPtr data);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint key,uint mode);
  readonly CheckBox autoSave=new CheckBox{Text=UI.T("自动存档跳帧","Advance by saving")};
  bool saving,stopSaving;
  void CheckInputWindow(bool bird=false){
   if(IsDisposed||stopSaving||ds.Child.HasExited||ds.Child.MainWindowHandle!=dsWindow||
      (bird?IsIconic(dsWindow):GetForegroundWindow()!=dsWindow))
    throw new OperationCanceledException();
  }
  async Task TapDsKey(int index,bool bird=false,int duration=65){
   CheckInputWindow(bird);
   Keys key=ds.Keys[index];
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(!PostMessage(dsWindow,0x100,(IntPtr)key,(IntPtr)scan))throw new OperationCanceledException();
   try{await Task.Delay(duration);}
   finally{if(!ds.Child.HasExited)PostMessage(dsWindow,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));}
  }
  async Task<byte[]> MenuSample(){
   CheckInputWindow();
   string path=pilot.Home.DsChannel;
   File.Delete(path+".screen");File.WriteAllText(path+".sample","");
   for(int n=0;n<40;n++){
    await Task.Delay(50);CheckInputWindow();
    if(!File.Exists(path+".screen"))continue;
    var bytes=File.ReadAllBytes(path+".screen");
    if(bytes.Length==256*192*4)return bytes;
   }
   throw new IOException(UI.T("无法读取下屏，已停止","Cannot read lower screen."));
  }
  static bool SameMenu(byte[] a,byte[] b){
   int diff=0;
   for(int i=0;i<a.Length;i+=4)
    if((a[i]!=b[i]||a[i+1]!=b[i+1]||a[i+2]!=b[i+2])&&++diff>980)return false;
   return true;
  }
  Button chatot;
  int ChatotPair(){
   for(int i=2;i<7;i++)
    if(ds.Members[i].StartsWith("441 ")&&ds.Members[i+1].StartsWith("441 "))return i;
   return -1;
  }
  void StartChatot(){
   if(Working||Selected<0||reverse||ds.Child==null||!ds.Read()||ds.Id!=identity)return;
   int slot=ChatotPair();
   if(slot<0){
    MessageBox.Show(Steps,UI.T("请把两只已录音的聒噪鸟放在队伍相邻位置，再打开第一只的能力查看。","Place two Chatot with recorded Chatter next to each other and open the first summary."),chatot.Text);
    return;
   }
   uint left=Distance(DsGoal());
   if(left==0||left>1000000)return;
   string prompt=(Gift5&&data[Selected+6]!=0?UI.T("鹦鹉过帧不改变个体值帧。目标个体值帧 ","Chatot does not advance IVs. Target IV frame ")+data[Selected+6]+"\n\n":"")+String.Format(UI.T("队伍第 {0}、{1} 位是聒噪鸟。请先即时存档，确认两只都已录音，并已打开第 {0} 位的能力查看。\n\n将交替按下、上，前进 {2} 帧。","Chatot in slots {0} and {1}. Save a state first. Confirm both have recorded Chatter and slot {0}’s summary is open.\n\nAlternate Down and Up for {2} advances."),slot-1,slot,left);
   bool allowTalk=direction.SelectedIndex==0;
   if(allowTalk)prompt+=UI.T("\n\n到达目标后自动进入对话？\n是：退出三层菜单并按一次 A。请确认已面对目标，按 A 可能直接触发战斗或领取。\n否：停在聒噪鸟页面。","\n\nInteract at the target?\nYes: Close three menus and press A once. Face the target first. This may start a battle or claim a gift.\nNo: Stay on the summary.");
   var action=MessageBox.Show(Steps,prompt,chatot.Text,allowTalk?MessageBoxButtons.YesNoCancel:MessageBoxButtons.OKCancel,
    MessageBoxIcon.Question,allowTalk&&Pansage5?MessageBoxDefaultButton.Button1:MessageBoxDefaultButton.Button2);
   if(action!=DialogResult.Cancel)AdvanceChatot(slot,left,action==DialogResult.Yes);
  }
  async void AdvanceChatot(int slot,uint left,bool talk){
   saving=true;stopSaving=false;LockDs(true);
   string result=UI.T("已停止，请核对帧数","Stopped. Check advances.");
   Keys fastKey=ds.Keys[12];
   int scan=1|((int)MapVirtualKey((uint)fastKey,0)<<16);
   bool fast=false;
   try{
    dsWindow=ds.Child.MainWindowHandle;
    if(dsWindow==IntPtr.Zero||IsIconic(dsWindow))return;
    CheckInputWindow(true);
    if(left>1)fast=PostMessage(dsWindow,0x100,(IntPtr)fastKey,(IntPtr)scan);
    bool down=true;
    while(left>0){
     CheckInputWindow(true);
     if(!ds.Read()||ds.Id!=identity||ChatotPair()!=slot||Distance(DsGoal())!=left)return;
     live.Text=UI.T("自动过帧    剩余 ","Advancing    Left ")+left+"\nSeed  "+ds.Seed.ToString("X16");
     status.Text=UI.T("请勿操作模拟器","Leave emulator controls idle.");
     await TapDsKey(down?7:6,true,fast?16:65);
     var timer=Stopwatch.StartNew();
     while(true){
      await Task.Delay(fast?10:30);CheckInputWindow(true);
      if(!ds.SampleSeed())return;
      uint next=Distance(DsGoal());
      if(next==left-1)break;
      if(next!=left)return;
      if(timer.ElapsedMilliseconds>1800){
       result=UI.T("帧数未变，请检查录音和画面","No advance. Check Chatter and screen.");return;
      }
     }
     await Task.Delay(fast?65:240);CheckInputWindow(true);
     if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=left-1)return;
     left--;down=!down;
    }
    if(!talk){result=ReachedHint;return;}
    if(fast){
     PostMessage(dsWindow,0x101,(IntPtr)fastKey,new IntPtr(unchecked(scan|(int)0xc0000000)));
     fast=false;
    }
    status.Text=UI.T("正在退出菜单","Closing menus");
    await Task.Delay(300);
    // Summary -> party -> field menu -> map. BW ignores A during the closing animation.
    foreach(int pause in new[]{1450,1650,915}){
     CheckInputWindow(true);
     if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=0)return;
     await TapDsKey(1,true);
     await Task.Delay(pause);
    }
    CheckInputWindow(true);
    if(!ds.SampleSeed()||Distance(DsGoal())!=0)return;
    await TapDsKey(0,true);
    result=UI.T("已按 A，请核对对话和帧数","A sent. Check dialogue and advances.");
   }catch(OperationCanceledException){}
   finally{
    if(fast&&!ds.Child.HasExited)PostMessage(dsWindow,0x101,(IntPtr)fastKey,new IntPtr(unchecked(scan|(int)0xc0000000)));
    saving=false;if(!IsDisposed){LockDs(false);status.Text=result;}}
  }
  async void AdvanceBySaving(uint remaining){
   var channel=pilot.Home.DsChannel;
   if(String.IsNullOrEmpty(channel)||saving)return;
   string sav=Library.Battery(GamePath,ds.Code);
   if(!File.Exists(sav)){status.Text=UI.T("找不到电池存档，未发送按键","Battery save missing.");return;}
   if(MessageBox.Show(Steps,UI.T("请打开游戏菜单，光标停在存档。\n将备份当前电池存档，然后在游戏内覆盖存档 ","Open the game menu and highlight Save.\nBack up the battery save and save in game ")+remaining+UI.T(" 次。继续吗？"," times?"),autoSave.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
   saving=true;stopSaving=false;LockDs(true);
   string message=UI.T("已停止，请核对游戏画面","Stopped. Check the game.");
   try{
    dsWindow=ds.Child.MainWindowHandle;
    if(!SetForegroundWindow(dsWindow))return;
    await Task.Delay(300);CheckInputWindow();
    if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=remaining)return;
    var menu=await MenuSample();
    bool varied=false;
    for(int i=4;i<menu.Length;i+=4)if(menu[i]!=menu[0]||menu[i+1]!=menu[1]||menu[i+2]!=menu[2]){varied=true;break;}
    if(!varied||!SameMenu(menu,await MenuSample()))return;
    File.Copy(sav,sav+"."+DateTime.Now.ToString("yyyyMMddHHmmssfff")+".bak");
    while(remaining>0){
     if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=remaining)return;
     status.Text=UI.T("正在存档，剩余 ","Saving, remaining  ")+remaining;
     DateTime stamp=File.GetLastWriteTimeUtc(sav);
     await TapDsKey(0);await Task.Delay(1300);
     if(SameMenu(menu,await MenuSample()))return;
     if(!ds.Read()||ds.Id!=identity)return;
     if(Distance(DsGoal())==remaining&&File.GetLastWriteTimeUtc(sav)==stamp)await TapDsKey(0);
     bool written=false;
     for(int i=0;i<100;i++){
      await Task.Delay(200);CheckInputWindow();
      if(!ds.SampleSeed())continue;
      uint left=Distance(DsGoal());
      if(left!=remaining&&left!=remaining-1)return;
      if(left==remaining-1&&File.GetLastWriteTimeUtc(sav)>stamp){written=true;break;}
     }
     if(!written){message=UI.T("未核实存档写入，已停止","Save not verified. Stopped.");return;}
     remaining--;
     await Task.Delay(1600);
     if(!SameMenu(menu,await MenuSample())){
      await TapDsKey(1);await Task.Delay(800);
      if(!SameMenu(menu,await MenuSample())&&remaining!=0){message=UI.T("请重新打开菜单，选中存档后继续","Highlight Save again to continue.");return;}
     }
    }
    if(ds.Read()&&ds.Id==identity&&Distance(DsGoal())==0)
     message=UI.T("已到目标帧，请关闭菜单","On target. Close the menu.");
   }catch(OperationCanceledException){}catch(IOException e){message=e.Message;}catch(UnauthorizedAccessException e){message=e.Message;}
   finally{saving=false;if(!IsDisposed){LockDs(false);status.Text=message;}}
  }
  readonly WaitingImage starterPicture=new WaitingImage{Visible=false};
  Image starterGuide5,pansageGuide5;
  bool Pansage5 {get{return DsStatic&&code=="IRBJ"&&ds.Revision==0&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==511;}}
  bool Gift5 {get{return Five&&DsStatic&&query!=null&&query[2]==2;}}
  Panel gearPictures;
  void SetupGearPictures(){
   if(code!="IRBJ")return;
   string[] images={Resource(@"assets\guides\IRBJ\communication.png"),Resource(@"assets\guides\IRBJ\cgear.png")};
   if(!Array.TrueForAll(images,File.Exists))return;
   gearPictures=new Panel{Visible=false};
   Steps.Controls.Add(gearPictures);
   for(int i=0;i<2;i++){
    string caption=i==0?UI.T("1. 否（いいえ）","1. No (いいえ)"):UI.T("2. 是（はい）","2. Yes (はい)");
    var picture=new WaitingImage{AccessibleName=caption};
    using(var source=new Bitmap(images[i]))
     picture.Image=source.Clone(new Rectangle(0,0,source.Width,source.Height/2),source.PixelFormat);
    picture.Disposed+=(o,e)=>picture.Image.Dispose();
    picture.SetBounds(i*138,22,135,80);
    var title=new Label{Text=caption,TextAlign=ContentAlignment.MiddleCenter};
    title.SetBounds(i*138,0,135,22);
    gearPictures.Controls.AddRange(new Control[]{title,picture});
   }
   guide.TextChanged+=(o,e)=>UpdateGearPictures();
  }
  void UpdateGearPictures(){
   if(gearPictures==null||Steps.IsDisposed)return;
   bool show=!reverse&&Selected>=0&&guide.Text==GearHint5;
   if(show==gearPictures.Visible&&Steps.Visible&&(!show||!starterPicture.Visible))return;
   guide.Visible=!show;
   starterPicture.Visible=!show&&!reverse&&Selected>=0&&(Pansage5||BwStarter)&&starterPicture.Image!=null;
   gearPictures.Visible=show;
   if(show)gearPictures.BringToFront();
   LayoutSteps();
  }
  void SetupDs(){
   if(DsStatic&&Five){
    SetupGearPictures();
    string image=Resource(@"assets\guides\"+code+@"\starter.png");
    if(File.Exists(image)){
     using(var source=Image.FromFile(image))starterPicture.Image=new Bitmap(source);
     starterGuide5=starterPicture.Image;
     string gift=Resource(@"assets\guides\"+code+@"\pansage.png");
     if(code=="IRBJ"&&File.Exists(gift))using(var source=new Bitmap(gift)){
      int height=source.Height*2==source.Width*3?source.Height/2:source.Height;
      pansageGuide5=source.Clone(new Rectangle(0,0,source.Width,height),source.PixelFormat);
     }
     starterPicture.Disposed+=(o,e)=>{starterGuide5.Dispose();if(pansageGuide5!=null)pansageGuide5.Dispose();};
     starterPicture.AccessibleName=UI.T("御三家确认画面","Starter confirmation");
     Steps.Controls.Add(starterPicture);
    }
    var help=new ToolTip{AutoPopDelay=15000};Disposed+=(o,e)=>help.Dispose();
    help.SetToolTip(first,UI.T("黑白御三家每存档一次前进 1 帧。填 0 从无需存档的结果开始。","In Black and White, each in-game save advances one PID frame. Start at 0 for no saves."));
    help.SetToolTip(count,UI.T("从 PID 初始帧起检索多少帧。填 1 只查指定帧。","How many PID frames to check. Use 1 for exactly the starting advance."));
   }
   cubeParty=new TeamPanel(code){Dock=DockStyle.Bottom};
   cubeParty.encounterActions=EncounterActions;
   cubeParty.ClosePanel=()=>{cubeParty.Hide();LayoutSteps();};Steps.Controls.Add(cubeParty);
   Session=()=>ds.Child;Link=dsFollow;Team=cubeParty;
   SetTeam=visible=>{cubeParty.Visible=visible;LayoutSteps();RefreshDs();};
   game.Click+=(o,e)=>{
    if(ds.Child==null){
     if(reverse&&Five&&Selected>=0&&useBootResult!=null){
      useBootResult();
      if(Selected<0)return;
     }
     var child=pilot.Home.StartPlannedDs(GamePath,dsClock,dsClock.HasValue?dsButtons:0);
     if(child!=null&&Five&&DsStatic&&dsClock.HasValue&&query!=null){
      expectedBoot=((ulong)query[42]<<32)|query[4];bootMatched=null;
     }
     if(child!=null){
      BindSession(child);
      if(autoLaunch4&&continue4!=null&&!continue4.Matched&&ds.Version<3){
       continue4.Boot();LockDs(true);dsTimer.Interval=60;
      }
      RefreshDs();
     }
     else status.Text=pilot.Home.DsRunning?UI.T("请先保存游戏并关闭 melonDS","Save and close melonDS first"):UI.T("启动失败，请检查游戏版本和路径","Launch failed. Check the game version and path.");
    }else{cubeParty.Visible=!cubeParty.Visible;LayoutSteps();}
   };
   Put(Steps,dsFollow,16,166,220,30);
   Steps.ShowInTaskbar=false;
   dsFollow.CheckedChanged+=(o,e)=>previous=Rectangle.Empty;

   guide.Text=Eggs?UI.T("请停在领蛋确认前\n队伍中至少留一个空位","Wait before receiving the egg.\nKeep a party slot free."):
    DsStatic?UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm."):
    UI.T("请停在触发遇敌前\n选择按键后点击自动确认","Wait before the encounter.\nChoose the trigger and confirm.");
   direction.SelectedIndex=0;direction.Enabled=!Eggs;
   offset.ValueChanged+=(o,e)=>RefreshDs();
   Steps.Controls.Add(parity4);
   dsTimer.Tick+=(o,e)=>PollDs();
   Disposed+=(o,e)=>dsTimer.Dispose();dsTimer.Start();dsReady=true;
  }
  static ulong JumpDs(ulong seed,uint frames,bool fifth){
   unchecked{
    ulong m=fifth?0x5d588b656c078965UL:0x41c64e6dUL,b=fifth?0x269ec3UL:0x6073UL;
    for(;frames>0;frames>>=1){
     if((frames&1)!=0)seed=seed*m+b;
     b*=m+1;m*=m;
    }
    return fifth?seed:(uint)seed;
   }
  }
  // Only the active PID stream (pickup stream for DPPt/HGSS eggs) can be
  // checked before input. The resulting party/foe record verifies both streams.
  ulong DsGoal(){
   if(!Five&&Eggs)return JumpDs(query[43],data[Selected+6],false);
   return JumpDs(((ulong)query[42]<<32)|query[4],data[Selected],Five);
  }
  uint Distance(ulong goal){return DistanceFrom(JumpDs(ds.Seed,(uint)offset.Value,Five),goal);}
  uint DistanceFrom(ulong state,ulong goal){
   unchecked{
    ulong m=Five?0x5d588b656c078965UL:0x41c64e6dUL,b=Five?0x269ec3UL:0x6073UL;
    uint steps=0;
    for(int i=0;i<31;i++){
     if(((goal^state)&(1UL<<i))!=0){state=state*m+b;steps|=1u<<i;}
     b*=m+1;m*=m;
    }
    return (Five?state:(uint)state)==goal?steps:uint.MaxValue;
   }
  }
  bool BwStarter {get{return Five&&version<=6&&DsStatic&&query!=null&&query[2]==0;}}
  bool LinkStarterIds(){
   // PID-first results predate the new save. Keep the selected spread and update its shiny classification.
   if(!Five||!DsStatic||query[2]!=0||(identity.HasValue&&plannedTrainer!=ds.Id)||(plannedTrainer.HasValue&&plannedTrainer.Value!=ds.Id))return false;
   identity=ds.Id;query[7]=ds.Id;
   foreach(int row in order)data[row+8]=(uint)ShinyType(data[row+1],ds.Id);
   table.Invalidate();
   return true;
  }
  bool waitingForExit;
  // The menu seed is replaced only after Continue. Never use it as an encounter frame.
  sealed class ContinuePlan4:IDisposable {
   internal readonly uint Seed,Delay;
   internal readonly DateTime Time;
   internal uint Current,Press;
   internal int Interval=15;
   internal bool Matched,Sent;
   internal string Result="";
   MemoryMappedViewAccessor map;
   uint epoch,cursor;
   ulong previous;
   bool fast,aligned;
   DateTime deadline;
   IntPtr window;
   int lead;
   internal ContinuePlan4(uint seed,uint delay,DateTime time,int version){
    Seed=seed;Delay=delay;Time=time;
    lead=version<2?21:version==2?22:0;
   }
   internal void ReadDelay(DsSession session){
    bool original=(session.Code=="ADAJ"||session.Code=="APAJ")&&(session.Bytes[0x3ffe6c]&15)==12;
    int addr=DsTrainer.DelayAddress(session.Reader,session.Code,original);
    Current=addr>=0&&addr+4<=session.Bytes.Length?BitConverter.ToUInt32(session.Bytes,addr):0;
   }
   void Speed(bool on){
    if(map!=null&&(on||fast))map.Write(8195*8,on?((ulong)epoch<<48)|((ulong)(ushort)cursor<<32)|(Press-120):0UL);
    fast=on;
   }
   public void Dispose(){Speed(false);if(map!=null)map.Dispose();map=null;}
   bool Sample(){
    ulong header=map.ReadUInt64(8);
    cursor=(uint)header;
    ulong value=map.ReadUInt64(4098*8+(cursor&4095)*8L);
    if(header>>48!=0x4454||epoch!=((header>>32)&65535)||value>>48!=(cursor&65535))return false;
    Current=(uint)value;return Current>0;
   }
   internal int Phase=-1;
   internal string Stage="";
   internal bool Booting;
   int flips;
   uint waitUntil;
   DateTime nextInput;
   bool returning;
   int cancelStep;
   internal void Preview(DsSession session){
    if(Sent||session.Version>=3)return;
    Phase=-1;
    if(!session.Ready||Current==0)return;
    try{
     using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+session.Child.Id,MemoryMappedFileRights.Read))
     using(var view=memory.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
      if(view.Capacity<8199*8)return;
      ulong header=view.ReadUInt64(8);
      if(header>>48==0x4454)Phase=StablePhase(view,(uint)header);
     }
    }catch(IOException){}
   }
   internal void Confirm(DsSession session){
    Booting=false;flips=cancelStep=0;returning=false;
    nextInput=DateTime.MinValue;waitUntil=0;
    CheckMenu(session);
   }
   internal void Boot(){
    Booting=true;Sent=false;Result="";Phase=-1;flips=0;waitUntil=0;returning=false;
    deadline=DateTime.UtcNow.AddSeconds(50);
    nextInput=DateTime.UtcNow.AddSeconds(2);
    Stage=UI.T("正在启动游戏","Launching game");
    Interval=60;
   }
   static int StablePhase(MemoryMappedViewAccessor map,uint cursor){
    var phase=new DelayPhase4();
    for(int i=11;i>=0;i--){
     uint tick=cursor-(uint)i;
     ulong sample=map.ReadUInt64(4098*8+(tick&4095)*8L);
     if(sample>>48!=(tick&65535))return -1;
     phase.Push((uint)sample,(int)(sample>>32)&65535);
    }
    return phase.Stable;
   }
   void Tap(Keys key){
    int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
    if(!PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan))throw new IOException(UI.T("按键未发送","Input failed."));
    Release(window,key,scan);
   }
   void Navigate(DsSession session){
    if(DateTime.UtcNow<nextInput)return;
    session.Child.Refresh();window=session.Child.MainWindowHandle;
    if(window==IntPtr.Zero||!session.Ram.Snapshot(session.Bytes))return;
    ReadDelay(session);
    if(Current==0||Current<waitUntil)return;
    if(Current+30>=Delay)throw new IOException(UI.T("剩余 Delay 不足，请选择更大的 Delay","Choose a higher Delay."));
    if(cancelStep!=0){
     if(!session.SampleSeed()||session.Seed!=previous)throw new IOException(UI.T("菜单 Seed 已变化，已停止","Menu Seed changed."));
     if(cancelStep==1){Tap(session.Keys[0]);waitUntil=Current+210;cancelStep=2;}
     else if(cancelStep==2){Tap(session.Keys[1]);waitUntil=Current+225;cancelStep=3;}
     else{Tap(session.Keys[6]);waitUntil=Current+26;cancelStep=0;}
     return;
    }
    if(returning){
     Tap(session.Keys[0]);returning=false;waitUntil=Current+220;
     Stage=UI.T("正在返回继续游戏","Returning to Continue");return;
    }
    if(flips==0&&Current<540){
     if(Current>=300&&!session.Read())throw new IOException(UI.T("未检测到已有存档，已停止","No trainer data. Stopped."));
     Tap(session.Keys[0]);nextInput=DateTime.UtcNow.AddMilliseconds(600);
     waitUntil=Current+36;
     Stage=UI.T("正在跳过开场","Skipping intro");return;
    }
    if(Current<760)return;
    CheckMenu(session);
   }
   void CheckMenu(DsSession session){
    Start(session);
    if(session.Version>=3){Phase=-1;return;}
    if(Phase<0)throw new IOException(UI.T("无法确认 Delay 奇偶，已停止","Delay parity unavailable."));
    if(Phase!=(Delay&1)){
     if(flips>=2||Current+560>=Delay)
      throw new IOException(UI.T("Delay 奇偶不符，未按 A","Delay parity mismatch. No A sent."));
     flips++;Booting=true;
     if(session.Version==2){
      Tap(session.Keys[7]);cancelStep=1;waitUntil=Current+25;
      Stage=UI.T("正在切换奇偶，自动取消新游戏提示","Switching parity via New Game prompt");
     }else{
      Tap(session.Keys[1]);returning=true;waitUntil=Current+210;
      Stage=UI.T("奇偶不符，按 B 返回标题","Switching parity via title");
     }
     Dispose();Interval=60;deadline=DateTime.UtcNow.AddSeconds(20);return;
    }
    Booting=false;Stage="";
   }
   internal void Start(DsSession session){
    Dispose();Result="";Sent=aligned=false;Interval=15;
    session.Child.Refresh();window=session.Child.MainWindowHandle;
    if(window==IntPtr.Zero||!session.Read()||!session.Reader.InitialSeed(session.Bytes,out previous,out varFrame)||
       varFrame!=0||session.Seed!=previous||(previous&65535)!=(ulong)(Time.AddSeconds(-Math.Ceiling(Delay/59.8261)).Year-2000))
     throw new IOException(UI.T("请先停在「继续游戏」","Wait at Continue first."));
    using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+session.Child.Id,MemoryMappedFileRights.ReadWrite))
     map=memory.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite);
    if(map.Capacity<8199*8||map.ReadUInt64(8196*8)!=0x52544334)throw new IOException(UI.T("请更新 melonDS","Update melonDS."));
    epoch=(uint)(map.ReadUInt64(8)>>32)&65535;
    if(!Sample())throw new IOException(UI.T("等待 Delay 同步","Waiting for Delay."));
    if(Delay<=lead||Current>=Delay-lead)throw new IOException(UI.T("已错过 Delay，请读档或换更大的 Delay","Delay passed. Reload or choose a higher Delay."));
    Phase=StablePhase(map,cursor);
    Press=Delay-(uint)lead;
    deadline=DateTime.UtcNow.AddSeconds((Press-Current)/50.0+30);
   }
   int varFrame;
   internal bool Tick(DsSession session){
    if(DateTime.UtcNow>deadline)throw new IOException(UI.T("未读到新的初始 Seed，请核对继续画面","No new seed. Check the Continue screen."));
    if(Booting){Navigate(session);return false;}
    if(!Sample()||session.Child.MainWindowHandle!=window)throw new IOException(UI.T("读档或窗口变化，已停止","State or window changed."));
    if(Sent){
     ulong actual;int advances;
     if(!session.Ram.Snapshot(session.Bytes)||!session.Reader.InitialSeed(session.Bytes,out actual,out advances)||actual==previous)return false;
     // Reconstruct the nearest Delay including year carry and check the full seed.
     long hit=Delay+(short)((long)(actual&65535)-Delay-Time.Year+2000);
     Matched=actual==Seed&&hit==Delay;
     Result=(Matched?UI.T("已命中 ","Matched "):UI.T("未命中 ","Missed "))+actual.ToString("X8")+"   Delay "+hit;
     if(!Matched){
      long diff=hit-Delay;
      if(Math.Abs(diff)==1)Result+=session.Code.StartsWith("IP")
       ?UI.T("\n读档后点菜单下箭头，再点上箭头","\nReload. Tap down, then up.")
       :UI.T("\n请读回继续游戏画面，再点自动确认","\nReload Continue and confirm again.");
      else if(diff!=0&&Math.Abs(diff)<90&&lead+diff>=0)lead+=(int)diff;
     }
     return true;
    }
    if(Current<Press&&Press-Current<=3){
     var timer=Stopwatch.StartNew();
     while(Current<Press&&timer.ElapsedMilliseconds<65){
      System.Threading.Thread.Sleep(0);
      if(!Sample())throw new IOException(UI.T("Delay 同步中断","Delay sync lost."));
     }
    }
    if(Current>Press)throw new IOException(UI.T("已错过按 A 的 Delay，请读档","Missed A. Reload the state."));
    uint left=Press-Current;
    Speed(left>(fast?120u:180u));
    Interval=left<30?1:15;
    // CPUJ samples the game clock before it publishes the new Seed.
    // At Delay 1475 its RTC edge was 1471 but the game still used the prior second.
    var time=DsTrainer.EmulatorTime(map,cursor,session.Code=="CPUJ"?Delay-5:Delay);
    if(!aligned&&left<=420&&left>=75&&time.HasValue){
     if(!session.Read()||session.Seed!=previous)
      throw new IOException(UI.T("菜单 Seed 已变化，已停止","Menu seed changed. Stopped."));
     double seconds=(Time-time.Value).TotalSeconds;
     if(Math.Abs(seconds)>5)throw new IOException(UI.T("启动时间不符，请重新选择时间","Launch time mismatch."));
     if(seconds!=0)map.Write(8197*8,((ulong)epoch<<48)|((ulong)(ushort)cursor<<32)|unchecked((uint)(int)seconds));
     aligned=true;
    }
    if(left!=0)return false;
    Phase=StablePhase(map,cursor);
    if(session.Version<3&&Phase!=(Delay&1))throw new IOException(UI.T("Delay 奇偶不符，未按 A","Delay parity mismatch. No A sent."));
    if(time!=Time||!session.SampleSeed()||session.Seed!=previous||!Sample()||Current!=Press)
     throw new IOException(UI.T("时间或菜单 Seed 变化，未按 A","Time or menu seed changed. No A sent."));
    Keys key=session.Keys[0];int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
    if(!PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan))throw new IOException(UI.T("按键未发送","Input failed."));
    Release(window,key,scan);
    Sent=true;Interval=80;deadline=DateTime.UtcNow.AddSeconds(10);
    return false;
   }
   static async void Release(IntPtr handle,Keys key,int scan){
    await Task.Delay(55);PostMessage(handle,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  readonly Label parity4=new Label{TextAlign=ContentAlignment.MiddleCenter,Visible=false};
  bool autoLaunch4;
  ContinuePlan4 continue4;
  bool continuePickup4;
  string priorGuide4,priorTarget4;
  void ClearContinue4(){
   if(continue4==null)return;
   continue4.Dispose();continue4=null;dsClock=null;
   if(!IsDisposed&&!Steps.IsDisposed){SetContinueControls4(false);status.Text="";}
  }
  void SetContinueControls4(bool active){
   foreach(Control c in new Control[]{direction,buttonLabel,offset,offsetLabel})c.Visible=!active;
   parity4.Visible=active;
   if(!active&&priorGuide4!=null){guide.Text=priorGuide4;if(Selected<0)target.Text=priorTarget4;}
   LayoutSteps();
  }
  void PlanContinue4(uint seed4,DateTime time,uint delay,bool pickup4=false){
   if(Five||Working||DsTrainer.Seed(time,delay)!=seed4)return;
   ClearContinue4();
   continuePickup4=pickup4;
   continue4=new ContinuePlan4(seed4,delay,time,(int)version);
   priorGuide4=guide.Text;priorTarget4=target.Text;status.Text="";
   dsClock=time.AddSeconds(-Math.Ceiling(delay/59.8261));
   SetContinueControls4(true);RefreshDs();
  }
  void ShowContinue4(){
   var p=continue4;
   bool opened=ds.Child!=null;
   rail.Index=p.Sent?2:opened?1:0;
   if(Selected<0)target.Text=UI.T("继续游戏","Continue")+"    Seed  "+p.Seed.ToString("X8");
   bool auto=ds.Version<3;
   bool odd=(p.Delay&1)!=0;
   bool mismatch=p.Phase>=0&&p.Phase!=(p.Delay&1);
   parity4.Text=UI.T("目标 ","Target ")+(odd?UI.T("奇","Odd"):UI.T("偶","Even"))+"    "+
    (p.Phase<0?UI.T("等待检测","Checking"):UI.T("预计 ","Expected ")+(p.Phase==1?UI.T("奇","Odd"):UI.T("偶","Even"))+
     (mismatch?UI.T("   奇偶不符","   Mismatch"):UI.T("   一致","   Match")));
   parity4.BackColor=mismatch?Color.MistyRose:p.Phase<0?Color.AliceBlue:Color.Honeydew;
   parity4.ForeColor=mismatch?Color.Firebrick:p.Phase<0?Color.MidnightBlue:Color.DarkGreen;
   guide.Text=p.Sent?UI.T("已按 A，核对初始 Seed 和 Delay","Checking initial Seed and Delay"):
    auto&&(!opened||Working)?UI.T("自动进入「继续游戏」并核对奇偶\n运行期间请勿操作模拟器","Auto Continue and parity check.\nLeave the emulator controls idle."):
    UI.T("停在「继续游戏」，先即时存档\n点击自动确认，等待按 A","Save a state at Continue.\nClick Auto confirm to time A.");
   live.Text=UI.T("目标时间  ","Target  ")+p.Time.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+
    (Selected<0?"":"Seed  "+p.Seed.ToString("X8")+"    ")+UI.T("目标 Delay  ","Target Delay  ")+p.Delay+
    (opened?UI.T("\n当前 Delay  ","\nCurrent Delay  ")+p.Current:"");
   read.Enabled=false;run.Enabled=opened&&(Working||p.Current>0&&ds.Ready);
   run.Text=Working?UI.T("停止","Stop"):UI.T("自动确认","Auto confirm");
   waitingForExit=!opened&&pilot.Home.DsRunning;
   game.Enabled=!waitingForExit;
   if(!opened&&auto){
    run.Enabled=!waitingForExit;
    run.Text=UI.T("一键启动","Auto start");
   }
   game.Text=!opened&&auto?UI.T("仅启动","Start only"):opened?(cubeParty.Visible?UI.T("收起队伍","Hide party"):UI.T("显示队伍","Show party")):UI.T("按所选时间启动","Start at target time");
   status.Text=!opened?(waitingForExit?UI.T("请先保存游戏并关闭 melonDS","Save and close melonDS first"):UI.T("模拟启动  ","Launch  ")+dsClock.Value.ToString("HH:mm:ss")):
    Working?p.Booting?p.Stage:(p.Sent?UI.T("已按 A，正在核对初始 Seed","Checking initial seed"):"A   Delay "+p.Press):p.Result;
  }
  void FinishContinue4(string message){
   continue4.Dispose();continue4.Booting=false;continue4.Result=message;
   if(continue4.Matched){SetContinueControls4(false);ds.Read();rail.Index=2;}
   LockDs(false);status.Text=message;
  }
  bool restarting5,retry5;
  string GearHint5 {get{return UI.T("通信选「否」\n再选「是」关闭 C-Gear","Choose No, then Yes.\nKeep C-Gear off.");}}
  string StateHint5 {get{return UI.T("过帧或对话前请先即时存档","Save a state before advancing or talking.");}}
  string ReachedHint {get{return UI.T("已到目标，请退出后核对帧数","Target reached. Recheck after exiting.");}}
  void OfferRetry5(){
   retry5=dsClock.HasValue;
   if(chatot!=null)chatot.Visible=false;
   run.Enabled=retry5;
   if(retry5)run.Text=UI.T("按计划重启","Restart");
   guide.Text=retry5?UI.T("有即时存档可读档\n没有就按计划重启","Load a state or\nrestart as planned."):
    UI.T("读回即时存档\n或重新检索启动时间","Load a state or\nsearch for a time.");
   if(status.Text==ReachedHint||status.Text==StateHint5||status.Text==""||status.Text.StartsWith(UI.T("已命中  PID ","Matched  PID ")))
    status.Text=UI.T("已过目标或 Seed 不符","Past target or wrong Seed.");
  }
  bool RestartAction5 {get{return NeedsRestart5||retry5&&!Working&&ds.Child!=null&&dsClock.HasValue&&Selected>=0;}}
  bool NeedsRestart5 {get{return Five&&DsStatic&&ds.Child!=null&&!Working&&dsClock.HasValue&&Selected>=0&&
   (reverse||!expectedBoot.HasValue||bootMatched==false||expectedBoot!=(((ulong)query[42]<<32)|query[4]));}}
  void RestartSelected5(){
   if(restarting5||!RestartAction5)return;
   if(reverse){useBootResult();if(reverse||!NeedsRestart5)return;}
   if(!pilot.Home.CanRestartDs(ds.Child,GamePath)){status.Text=UI.T("请在游戏列表选中当前游戏","Select the running game in the library.");return;}
   string warning=retry5?UI.T("将从上次游戏内存档重新开始。\n未保存的进度会丢失，确定重启？\n","Restart from the last in-game save? Unsaved progress will be lost.\n"):UI.T("已在游戏内保存进度吗？未保存的进度会丢失。\n关闭当前游戏并按以下时间重启？\n","Saved in game? Unsaved progress will be lost.\nRestart at this time?\n");
   if(MessageBox.Show(Steps,warning+
    dsClock.Value.ToString("yyyy-MM-dd HH:mm:ss")+"  "+BootKeyText(dsButtons),UI.T("按计划重启","Restart"),
    MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   RestartConfirmed5();
  }
  async void RestartConfirmed5(){
   var child=ds.Child;
   if(!RestartAction5||!pilot.Home.CanRestartDs(child,GamePath))return;
   restarting5=true;Working=true;Enabled=false;Steps.Enabled=false;
   status.Text=UI.T("正在重启","Restarting");
   try{
    if(!child.CloseMainWindow()){status.Text=UI.T("未能关闭当前游戏","Could not close game.");return;}
    for(int i=0;i<200&&(!child.HasExited||pilot.Home.DsClosing);i++)await Task.Delay(50);
    if(IsDisposed||!child.HasExited||pilot.Home.DsClosing){if(!IsDisposed)status.Text=UI.T("重启超时，目标已保留","Restart timed out. Target retained.");return;}
    ds.Child=null;ds.Ready=false;expectedBoot=null;bootMatched=null;status.Text="";
   }catch(InvalidOperationException ex){status.Text=ex.Message;return;}
   finally{
    Working=restarting5=false;
    if(!IsDisposed){Enabled=true;Steps.Enabled=true;RefreshDs();}
   }
   if(!IsDisposed)game.PerformClick();
  }
  static int PartyIvs(uint packed){
   int[] iv=Values(packed);
   return iv[0]|iv[1]<<5|iv[2]<<10|iv[5]<<15|iv[3]<<20|iv[4]<<25;
  }
  bool VerifyGift5(int j){
   uint pid=data[j+1];
   int actual=-1,expected=PartyIvs(data[j+5]);
   for(int i=2;i<8;i++){
    var fields=ds.Members[i].Split();uint trainer;int iv;
    if(fields.Length<30||fields[0]!=data[j+2].ToString()||fields[1]!=pid.ToString()||
       !uint.TryParse(fields[29],out trainer)||trainer!=ds.Id||!int.TryParse(fields[3],out iv))continue;
    actual=iv;
    if(actual==expected)break;
   }
   if(actual>=0){
    int shinyType=ShinyType(pid,ds.Id);
    rail.Index=2;run.Enabled=false;
    bool exact=actual==expected;
    if(!exact){
     var spread=new uint[1];
     bool zero=dsStarterIVs(version,new[]{((ulong)query[42]<<32)|query[4]},1,spread)==1&&PartyIvs(spread[0])==actual;
     guide.Text=UI.T("PID 命中","PID matched")+"\n"+UI.T("目标个体值帧 ","Target IV frame ")+data[j+6]+"\n"+
      (zero?UI.T("符合个体值帧 0","Matches IV frame 0"):UI.T("个体值不符","IVs differ"));
    }else guide.Text=names[data[j+2]-1]+UI.T("\nPID 和个体值已核对","\nPID and IVs verified.");
    live.Text+=UI.T("\n命中 PID 帧  ","\nMatched PID frame  ")+data[j];
    status.Text=(exact?UI.T("已命中  PID ","Matched  PID "):"PID ")+pid.ToString("X8")+
     (shinyType==0?"":shinyType==1?UI.T("  星星","  Star"):UI.T("  方块","  Square"));
    return true;
   }
   return false;
  }
  void RefreshDs(){
   if(!dsReady||restarting5)return;
   UpdateGearPictures();
   bool wasRetry=retry5;
   retry5=false;
   if(chatot!=null){
    chatot.Visible=!wasRetry&&ds.Child!=null&&!reverse&&Selected>=0&&!BwStarter&&!NeedsRestart5&&(continue4==null||continue4.Matched);
    chatot.Enabled=false;
   }
   if(continue4!=null&&!continue4.Matched){ShowContinue4();return;}
   if(Five&&DsStatic&&!reverse&&Selected>=0&&dsClock.HasValue&&(ds.Child==null||!ds.Ready||bootMatched!=true))
    guide.Text=GearHint5;
   if(ds.Child==null){
    if(Five&&status.Text==UI.T("偏移值待校准","Offset unverified"))status.Text="";
    if(BwStarter&&!reverse&&Selected>=0)
     guide.Text=UI.T("请站在礼物盒前\n需要存档 ","Face the gift\nSaves needed  ")+data[Selected+4]+UI.T(" 次"," times");
    run.Text=UI.T("自动确认","Auto confirm");
    bool blocked=dsClock.HasValue&&pilot.Home.DsRunning;
    game.Enabled=!blocked;
    if(blocked)status.Text=UI.T("请先在游戏内存档并关闭 melonDS\n再按所选时间启动","Save in-game and close melonDS.\nThen start at the target time.");
    else if(waitingForExit)status.Text=UI.T("可以按所选时间启动了","Ready to start at the target time.");
    waitingForExit=blocked;
    game.Text=dsClock.HasValue?UI.T("按所选时间启动","Start at target time"):UI.T("启动游戏","Start game");
    read.Enabled=run.Enabled=false;live.Text=dsClock.HasValue?dsClock.Value.ToString("yyyy-MM-dd HH:mm:ss")+
     (Five?UI.T("\n启动按键  ","\nBoot buttons  ")+BootKeyText(dsButtons):""):UI.T("游戏未启动","Game not started");
    if(Five&&dsClock.HasValue&&!blocked&&!waitingForExit&&!Gift5)
     live.Text+=UI.T("\n通信选「否」，再确认关闭 C-Gear","\nSelect No, then confirm C-Gear off.");
    return;
   }
   game.Enabled=true;
   game.Text=cubeParty.Visible?UI.T("收起队伍","Hide party"):UI.T("显示队伍","Show party");
   read.Enabled=ds.Ready&&!Working;
   run.Text=Working?UI.T("停止","Stop"):UI.T("自动确认","Auto confirm");
   run.Enabled=Working;live.Text=UI.T("等待训练家数据","Waiting for trainer data");
   if(NeedsRestart5){
    run.Text=UI.T("按计划重启","Restart");run.Enabled=!searchingBoot;
    live.Text=dsClock.Value.ToString("yyyy-MM-dd HH:mm:ss")+UI.T("\n启动按键  ","\nBoot buttons  ")+BootKeyText(dsButtons)+
     (bootMatched==false&&!reverse?UI.T("\n初始 Seed 不符","\nSeed mismatch"):UI.T("\n请先在游戏内保存进度","\nSave in game first."));
    return;
   }
   if(expectedBoot.HasValue&&bootMatched!=true){
    if(ds.Ready&&DateTime.UtcNow>=checkBootAt){
     checkBootAt=DateTime.UtcNow.AddSeconds(1);
     ulong origin;int frame;
     if(ds.Reader.InitialSeed(ds.Bytes,out origin,out frame)){
      bootMatched=origin==expectedBoot.Value;
      observedBoot=origin;
     }
    }
    if(bootMatched!=true){live.Text=bootMatched.HasValue?UI.T("初始 Seed 不符，请重新启动","Seed mismatch. Restart.")+"\n"+UI.T("目标  ","Target  ")+expectedBoot.Value.ToString("X16")+"\n"+UI.T("实际  ","Actual  ")+observedBoot.ToString("X16"):UI.T("正在核对初始 Seed","Checking initial seed");return;}
   }
   if(!ds.Ready)return;
   live.Text=String.Format("TID {0:D5}    SID {1:D5}\nSeed  ",ds.Id&65535,ds.Id>>16)+ds.Seed.ToString(Five?"X16":"X8");
   if(reverse||Selected<0||Working)return;
   if(Five&&!identity.HasValue&&(!DsStatic||query[2]!=0)){
    live.Text+=UI.T("\n点击「读取游戏」后重新生成","\nRead game to regenerate with TID/SID.");return;
   }
   if(identity!=ds.Id&&!LinkStarterIds()){
    live.Text+="\n"+UI.T("存档的 TID/SID 与方案不符","TID/SID differ from the plan.");return;
   }
   if(Five&&DsStatic&&query[2]==0){
    uint wanted=(query[45]>>16)&3;
    if(wanted!=0&&(wanted&data[Selected+8])==0){
     live.Text+="\n"+UI.T("当前 TID/SID 不符合目标异色条件","IDs do not match the shiny filter.");return;
    }
   }
   uint left=Distance(DsGoal());
   if(Five&&DsStatic){
    uint current=DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed);
    // PF stores advances relative to the initial PID frame in column 4.
    if(data[Selected+4]<=data[Selected]&&current<data[Selected]-data[Selected+4]){
     guide.Text=GearHint5;
     status.Text=StateHint5;
     return;
    }
    if(Gift5&&VerifyGift5(Selected))return;
    if(!Gift5&&!BwStarter&&guide.Text==GearHint5)
     guide.Text=UI.T("请先即时存档，再过帧","Save a state before advancing.");
    if(left>1000000){
     live.Text+="\nPID  "+(current==uint.MaxValue?"—":current.ToString())+" / "+data[Selected];
     OfferRetry5();return;
    }
    if(wasRetry||status.Text==ReachedHint&&left!=0||status.Text==UI.T("已过目标或 Seed 不符","Past target or wrong Seed."))status.Text="";
    if(!BwStarter&&(status.Text==""||status.Text==UI.T("偏移值待校准","Offset unverified")))status.Text=StateHint5;
   }
   if(chatot!=null)chatot.Enabled=left>0&&left<=1000000;
   if(Gift5){
    uint current=DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed);
    if(rail.Index==2){rail.Index=1;status.Text=StateHint5;}
    if(data[Selected+6]!=0&&status.Text==StateHint5)
     status.Text=UI.T("鹦鹉过帧只改变 PID 帧","Chatot advances PID only, not IVs.");
    live.Text+="\nPID  "+current+" / "+data[Selected]+UI.T("    剩余 ","    Left ")+left;
    run.Enabled=left==0&&direction.SelectedIndex==0;
    guide.Text=left!=0?UI.T("先即时存档再过帧\n留意 NPC 移动","Save a state first.\nWatch NPCs."):
     direction.SelectedIndex!=0?UI.T("请将触发按键改为 A","Set the trigger to A."):
     UI.T("停在最后一句对话\n点击自动确认领取","Wait at the final line.\nAuto confirm to receive.");
    return;
   }
   if(BwStarter){
    if(status.Text==StateHint5)status.Text="";
    if(status.Text==UI.T("偏移值待校准","Offset unverified")||status.Text==UI.T("可以按所选时间启动了","Ready to start at the target time."))status.Text="";
    uint targetFrame=data[Selected];
    uint current=DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed);
    live.Text+="\n"+UI.T("当前 PID 帧  ","Current PID  ")+(current==uint.MaxValue?"—":current.ToString())+UI.T("    目标  ","    Target  ")+targetFrame;
    guide.Text=left==0?UI.T("无需再存档\n请站在礼物盒前\n点击自动确认\n选好御三家后选是","No more saves\nFace the gift\nClick Auto confirm\nChoose your starter"):
     left>1000000?UI.T("已错过目标，请读回之前的即时存档","Target passed. Load an earlier state."):
     UI.T("还需存档 ","Saves left  ")+left+UI.T(" 次\n每次前进 1 帧\n请在打开礼物前存档","\nOne frame per save\nSave before opening");
    if(!starterPicture.Visible&&left<=1000000)guide.Text=left==0?UI.T("请站在礼物盒前，点击自动确认\n打开后选择御三家","Face the gift and click Auto confirm.\nChoose a starter."):UI.T("每次存档前进 1 帧\n还需存档 ","One frame per save\nSaves left  ")+left;
    if(left==0&&direction.SelectedIndex!=0)guide.Text=UI.T("请将触发按键改为 A","Set the trigger to A.");
    bool advance=autoSave.Checked&&left>0&&left<=1000000;
    if(advance){
     run.Text=UI.T("开始存档跳帧","Start saving");
     guide.Text=UI.T("还需存档 ","Saves left  ")+left+UI.T(" 次\n打开游戏菜单\n光标停在存档\n点击开始存档跳帧","\nOpen the menu\nHighlight Save\nClick Start saving");
    }
    if(advance&&!starterPicture.Visible)guide.Text=UI.T("请打开游戏菜单，光标停在存档\n还需存档 ","Highlight Save in the menu\nSaves left  ")+left;
    run.Enabled=advance||left==0&&direction.SelectedIndex==0;
    return;
   }
   run.Enabled=left<=1000000;
   live.Text+="\n"+(left==0?UI.T("可以确认","Ready"):left>1000000?UI.T("请检查 Seed 和帧数","Check seed and frame"):UI.T("剩余帧数  ","Advance by  ")+left);
  }
  readonly Library.AutoSound fieldSound=new Library.AutoSound();
  void LockDs(bool busy){
   if(busy)fieldSound.Start(this,ds.Child);else fieldSound.Dispose();
   Working=busy;
   if(!busy){dsTimer.Interval=150;waiting=false;}
   foreach(Control c in Controls)c.Enabled=!busy;
   direction.Enabled=!Eggs&&!busy;offset.Enabled=!busy;
   RefreshDs();
  }
  static string DsRecord(string member){
   var parts=member.Split();
   if(parts.Length<4)return null;
   return parts[0]+" "+parts[1]+" "+parts[3];
  }
  bool waiting;
  IntPtr dsWindow;
  uint previousLeft;
  void SubmitDs(){
   if(continue4!=null&&!continue4.Matched){
    if(Working){FinishContinue4(UI.T("已停止","Stopped"));return;}
    if(ds.Child==null&&ds.Version<3){
     autoLaunch4=true;
     try{game.PerformClick();}finally{autoLaunch4=false;}
     return;
    }
    if(ds.Child==null||ds.Child.HasExited||!ds.Ram.Snapshot(ds.Bytes))return;
    try{
     continue4.Confirm(ds);
     LockDs(true);dsTimer.Interval=15;
    }catch(IOException ex){FinishContinue4(ex.Message);}
    return;
   }
   if(saving){stopSaving=true;return;}
   if(Working){LockDs(false);status.Text=UI.T("已停止","Stopped.");return;}
   if(Selected<0||ds.Child==null||ds.Child.HasExited||expectedBoot.HasValue&&bootMatched!=true)return;
   if(BwStarter&&autoSave.Checked){
    uint remaining=Distance(DsGoal());
    if(remaining>0&&remaining<=1000000){AdvanceBySaving(remaining);return;}
   }
   ds.Child.Refresh();var window=ds.Child.MainWindowHandle;
   if(window==IntPtr.Zero||IsIconic(window)){status.Text=UI.T("请先恢复模拟器窗口","Restore the emulator window.");return;}
   // A gift is confirmed immediately with a window-specific message at the exact PID frame.
   // A delayed input must retain foreground focus throughout the wait.
   if(!Gift5&&GetForegroundWindow()!=window)SetForegroundWindow(window);
   if(!ds.Read()||
      ds.Id!=identity||Distance(DsGoal())>(BwStarter||Gift5?0u:1000000u)||(!Gift5&&GetForegroundWindow()!=window)){
    status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");RefreshDs();return;
   }
   dsWindow=window;waiting=true;previousLeft=Distance(DsGoal());LockDs(true);
   WaitDs();
  }
  void WaitDs(){
   if((!Gift5&&GetForegroundWindow()!=dsWindow)||ds.Child.MainWindowHandle!=dsWindow||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("窗口或训练家变化，已停止","Focus or trainer changed.");return;
   }
   uint left=Distance(DsGoal());
   if(left>previousLeft){LockDs(false);status.Text=UI.T("错过目标，未按键","Target passed. No input sent.");return;}
   previousLeft=left;
   if(left>0){
    int interval=left<16?1:left<128?30:100;
    if(dsTimer.Interval!=interval)dsTimer.Interval=interval;
    status.Text=UI.T("剩余帧数  ","Advance by  ")+left;
    live.Text=String.Format("TID {0:D5}    SID {1:D5}\nSeed  ",ds.Id&65535,ds.Id>>16)+ds.Seed.ToString(Five?"X16":"X8");return;
   }
   if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=0){
    LockDs(false);status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");return;
   }
   waiting=false;dsTimer.Interval=150;PressDs(dsWindow);
  }
  async void PressDs(IntPtr window){
   var slots=ds.Slots();oldMembers.Clear();
   for(int i=2;i<=8;i++)oldMembers.Add(DsRecord(slots[i]));
   Keys key=ds.Keys[new[]{0,6,7,5,4}[direction.SelectedIndex]];
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(ds.Child.HasExited||ds.Child.MainWindowHandle!=window||(!Gift5&&GetForegroundWindow()!=window)||
      !PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan)){
    LockDs(false);status.Text=UI.T("未能按键","Input failed.");return;
   }
   try{
    verifyBy=DateTime.UtcNow.AddSeconds(60);
    status.Text=UI.T("已按键，等待结果","Waiting for the outcome.");rail.Index=2;
    await System.Threading.Tasks.Task.Delay(52);
   }finally{
    if(!ds.Child.HasExited)PostMessage(window,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  void PollDs(){
   if(saving||restarting5)return;
   if(ds.Child==null){if(Visible){if(waitingForExit!=(dsClock.HasValue&&pilot.Home.DsRunning))RefreshDs();group.Plan(this,Steps,dsFollow.Checked);}return;}
   if(ds.Child.HasExited){Working=false;Close();return;}
   if(!Visible)return;
   if(!Working)Place(ds.Child,dsFollow,Steps);
   if(continue4!=null&&!continue4.Matched){
    if(Working){
     try{
      if(continue4.Tick(ds)){FinishContinue4(continue4.Result);return;}
      dsTimer.Interval=continue4.Interval;
     }catch(IOException ex){FinishContinue4(ex.Message);return;}
    }else{
     ds.Read();continue4.ReadDelay(ds);continue4.Preview(ds);
    }
    ShowContinue4();return;
   }
   if(Working&&waiting){
    if(!ds.SampleSeed()){LockDs(false);status.Text=UI.T("游戏状态已变，未按键","Game changed. No input sent.");return;}
    WaitDs();return;
   }
   bool ready=ds.Read();
   cubeParty.UpdateNdsTeam(ready?ds.Reader.NdsPanel(ds.Bytes,ds.Members):PartyReader.Empty(),ds.Child);RefreshDs();
   if(!Working)return;
   if(!ready||DateTime.UtcNow>verifyBy||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("未能核对结果","Could not verify.");return;
   }
   var slots=ds.Slots();
   for(int i=DsStatic||Eggs?2:8;i<=(Eggs?7:8);i++){
    string record=DsRecord(slots[i]);
    if(record==null||oldMembers.Contains(record))continue;
    int j=Selected;if(j<0)break;
    uint dexId=data[j+2],pid=data[j+1];
    int packed=PartyIvs(data[j+5]);
    if(Gift5&&i<8&&record.StartsWith(dexId+" ")){
     var fields=slots[i].Split();
     uint actualPid,trainer;
     if(fields.Length<30||!uint.TryParse(fields[1],out actualPid)||!uint.TryParse(fields[29],out trainer))continue;
     int shinyType=ShinyType(actualPid,trainer);
     if(actualPid==pid&&trainer==ds.Id){LockDs(false);if(PartyIvs(data[j+5]).ToString()==fields[3])fieldSound.Hit(this,ds.Code,pilot.Home.DsChannel);return;}
     LockDs(false);
     status.Text=UI.T("未命中  PID ","Missed  PID ")+actualPid.ToString("X8")+
      (shinyType==0?"":shinyType==1?UI.T("  星星","  Star"):UI.T("  方块","  Square"));
     return;
    }
    if(record!=dexId+" "+pid+" "+packed)continue;
    LockDs(false);fieldSound.Hit(this,ds.Code,pilot.Home.DsChannel);status.Text=UI.T("PID 和个体值已核对","PID and IVs verified.");return;
   }
  }
 }
}
