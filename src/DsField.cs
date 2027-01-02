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
 // English Gen V cartridges use O (IRBO, IRAO, IREO, IRDO). PF's
 // Language enum assigns English index 0, also used by E profiles.
 static int DsLanguage5(char region){return region=='O'?0:"EFDIJKS".IndexOf(region);}
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int dsChoices(uint[] q,int size,[Out]uint[] output,int capacity);
 [DllImport("pilot_pf3.dll",EntryPoint="dsGenerate",CallingConvention=CallingConvention.Cdecl)]
 static extern int GenerateNativeDs(uint[] q,int size,[Out]uint[] output,int capacity);
 // Both BW2 Foongus scripts use the same battle command. PF lists only
 // level 29. Keep the local level 36 choice separate from PF indices.
 const uint Foongus36=0x10006;
 static int dsGenerate(uint[] q,int size,uint[] output,int capacity){
  if((q[0]!=7&&q[0]!=8)||q[1]!=0||q[2]!=3||q[3]!=Foongus36)
   return GenerateNativeDs(q,size,output,capacity);
  var native=(uint[])q.Clone();native[3]=6;
  int count=GenerateNativeDs(native,size,output,capacity);
  for(int i=0;i<count;i++){
   if(output[i*11+2]!=590||output[i*11+3]!=29)throw new InvalidOperationException("Unexpected Foongus template");
   output[i*11+3]=36;
  }
  return count;
 }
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
  // A lab session can supply the HWND of its hidden emulator. Normal sessions
  // always resolve the current visible window after each process refresh.
  internal IntPtr Window {
   get{
#if NDS_LAB
    return FieldWindow.LabWindow(Child);
#else
    return Child.MainWindowHandle;
#endif
   }
  }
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
  // The MT header identifies the start of the current Gen IV run. Cache the
  // reverse lookup, not the frame count: a state load can move either way.
  ulong mtHeader;
  uint? origin4;
  DateTime nextOriginCheck;
  internal uint? Origin4(){
   int addr=Reader.SeedAddress((Code=="ADAJ"||Code=="APAJ")&&(Bytes[0x3ffe6c]&15)==12);
   if(addr<0||addr>Bytes.Length-12)return null;
   ulong header=BitConverter.ToUInt64(Bytes,addr+4);
   if(header==0)return null;
   if(header!=mtHeader||!origin4.HasValue&&DateTime.UtcNow>=nextOriginCheck){
    ulong start;int advances;
    mtHeader=header;
    origin4=PartyReader.InitialMt4(header)?(uint)header:
     Reader.InitialSeed(Bytes,out start,out advances)?(uint?)start:null;
    nextOriginCheck=DateTime.UtcNow.AddSeconds(1);
   }
   return origin4;
  }
  internal bool Read(){
   Ready=false;
   if(Child==null||Child.HasExited||!Ram.Snapshot(Bytes))return false;
   Members=Reader.Nds(Bytes);
   Ready=ulong.TryParse(Members[0],NumberStyles.HexNumber,null,out Seed)&&uint.TryParse(Members[1],out Id)&&Id!=0;
   return Ready;
  }
  internal string[] Slots(int? giftEggCount4=null){
   if(!giftEggCount4.HasValue)return Mode==2?Reader.Nds(Bytes,true):Members;
   // A gift egg is appended to the party. Ignore old eggs, ordinary party
   // members and the opponent, even when they match the target PID and IVs.
   var result=PartyReader.Empty();
   int before=giftEggCount4.Value;
   if(before>0&&before<6&&Reader.PartyCount4(Bytes)==before+1){
    int slot=before+2;
    result[slot]=Reader.Nds(Bytes,true)[slot];
   }
   return result;
  }
 }
 internal static string BootMac5(string dir){return FieldWindow.ReadMac5(dir);}
 sealed partial class FieldWindow {
  readonly DsSession ds;
  bool DS{get{return ds!=null;}}
  bool DsStatic{get{return DS&&ds.Mode==0;}}
  bool Five{get{return DS&&version>=5;}}
  internal int DsMode{get{return ds.Mode;}}
  Process restartChild;
  internal bool DsExited{get{return ds.Child!=null&&ds.Child!=restartChild&&ds.Child.HasExited;}}
  void DetachRestartChild(){
   restartChild=ds.Child=null;ds.Ready=false;expectedBoot=null;bootMatched=null;sessionTimer5=null;
  }
  void BindSession(Process child){
   verifiedDs=null;machinePreview=null;doorPrediction=false;
   giftQuery5=null;
   if(waitingForExit){waitingForExit=false;status.Text="";}
   sessionTimer5=null;nextTimerRead5=DateTime.MinValue;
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
  Action useBootResult,showDsSearch;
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
  uint? BatteryIds(){
   return DsStatic&&!String.IsNullOrEmpty(GamePath)?Library.BatteryTrainer(Library.Battery(GamePath,code),code):null;
  }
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
  HashSet<uint> StarterPids(){
   var set=new HashSet<uint>();
   foreach(int j in order)set.Add(data[j+1]);
   return set;
  }
  void PlanStarterIds(bool all=false){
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
    var candidates=StarterPids();
    ids4.PlanPid4(pid,kind,candidates,all,plannedTrainer,(pair,matchedPid)=>{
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
   var selectedQuery=query;
   var selectedData=data;
   var ids=pilot.Home.CreateDsIds(null,GamePath,code);
   ids.PlanPid5(pid,kind,bootTimes[row/11].Date,pair=>{
    if(IsDisposed||!reverse||query!=selectedQuery||data!=selectedData||order==null)return;
    plannedTrainer=identity=pair;query[7]=pair;
    foreach(int j in order)data[j+8]=(uint)ShinyType(data[j+1],pair);
    pidFirst.Checked=false;
    int index=Array.IndexOf(order,row);
    if(index>=0&&index<table.RowCount)table.CurrentCell=table[0,index];
    table.Invalidate();
    summary.Text="PID "+pid.ToString("X8")+"    TID "+(pair&65535).ToString("D5")+"    SID "+(pair>>16).ToString("D5");
   });
   ids.Show();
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
  uint? sessionTimer5;
  DateTime nextTimerRead5;
  void ReadSessionTimer5(){
   if(!Five||sessionTimer5.HasValue||pilot.Home==null||ds.Child==null||DateTime.UtcNow<nextTimerRead5)return;
   string channel=pilot.Home.DsChannel;
   if(string.IsNullOrEmpty(channel))return;
   nextTimerRead5=DateTime.UtcNow.AddMilliseconds(500);
   try{
    string file=channel+".boot";
    if(!File.Exists(file))return;
    string[] values=File.ReadAllLines(file);uint timer;
    if(values.Length==3&&uint.TryParse(values[1],out timer)&&timer>0&&timer<=65535)sessionTimer5=timer;
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  string SessionTimer5 {get{return sessionTimer5.HasValue?"   Timer0 "+sessionTimer5.Value.ToString("X4"):"";}}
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
    if(Five&&!MatchesMac5(ProfileFile,bootMac))profileReady=false;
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
  static string SharedMac5(string dir){return Path.Combine(Path.GetDirectoryName(dir),"gen5-mac.txt");}
  internal static string MacRoot5{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS");}}
  internal static string GlobalMac5(string root){
   string file=Path.Combine(root,"gen5-mac.txt");
   return File.Exists(file)?CleanMac(File.ReadAllText(file)):LegacyMac5(root);
  }
  internal static string ReadMac5(string dir){
   string shared=SharedMac5(dir),local=Path.Combine(dir,"mac.txt");
   if(File.Exists(shared))return CleanMac(File.ReadAllText(shared));
   if(File.Exists(local))return CleanMac(File.ReadAllText(local));
   // Reuse an unambiguous legacy setting without changing any per-ROM files.
   return Path.GetFileName(dir).StartsWith("IR")?LegacyMac5(Path.GetDirectoryName(dir)):"";
  }
  static string LegacyMac5(string root){
   string found="";
   if(!Directory.Exists(root))return "";
   foreach(string folder in Directory.GetDirectories(root,"IR??")){
    string file=Path.Combine(folder,"mac.txt");
    if(!File.Exists(file))continue;
    string mac=CleanMac(File.ReadAllText(file));
    if(!ValidMac(mac))continue;
    if(found!=""&&found!=mac)return "";
    found=mac;
   }
   return found;
  }
  internal static void SaveMac5(string dir,string value){
   SaveGlobalMac5(Path.GetDirectoryName(dir),value);
  }
  internal static void SaveGlobalMac5(string root,string value){
   // An empty global setting explicitly disables legacy overrides.
   string file=Path.Combine(root,"gen5-mac.txt");
   if(value!=""&&!ValidMac(value))throw new InvalidDataException(UI.T("请输入有效的 12 位 MAC 地址","Enter a valid 12-digit MAC"));
   if(File.Exists(file)&&CleanMac(File.ReadAllText(file))==value)return;
   Pilot.Atomic(file,System.Text.Encoding.ASCII.GetBytes(value));
  }
  internal static bool MatchesMac5(string profile,ulong mac){
   string dir=Path.GetDirectoryName(profile),value=ReadMac5(dir);
   return value!=""?value==mac.ToString("X12"):
    File.GetLastWriteTimeUtc(SharedMac5(dir))<=File.GetLastWriteTimeUtc(profile);
  }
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
    var id=plannedTrainer??(ds.Ready?ds.Id:BatteryIds()??0u);
    var use=new CheckBox{Text=UI.T("指定 TID/SID","Use trainer IDs"),Checked=plannedTrainer.HasValue||ds.Ready};
    Put(f,use,16,41,135,30);
    var t=Number(65535,(int)(id&65535));var s=Number(65535,(int)(id>>16));
    Caption(f,"TID",156,15,110);Caption(f,"SID",285,15,110);Put(f,t,156,42,116,29);Put(f,s,285,42,116,29);
    t.Enabled=s.Enabled=use.Checked;use.CheckedChanged+=(o,e)=>t.Enabled=s.Enabled=use.Checked;
    var fields=new TextBox[5];
    string dir=Path.GetDirectoryName(ProfileFile),original=Five?ReadMac5(dir):"";
    if(Five&&profileReady&&!MatchesMac5(ProfileFile,bootMac))profileReady=false;
    var custom=new CheckBox{Text=UI.T("自定义 MAC","Custom MAC"),Checked=original!=""};
    Func<bool> saveMac=()=>{
     string value=custom.Checked?CleanMac(fields[0].Text):"";
     if(custom.Checked&&!ValidMac(value)){MessageBox.Show(f,UI.T("请输入有效的 12 位 MAC 地址","Enter a valid 12-digit MAC"));return false;}
     try{
      if(value==original){
       if(value!=ReadMac5(dir)){MessageBox.Show(f,UI.T("MAC 已更改，请重新打开检索设置","MAC changed. Reopen search settings."));return false;}
       if(value!="")SaveMac5(dir,value);return true;
      }
      if(ds.Child!=null&&!ds.Child.HasExited){MessageBox.Show(f,UI.T("请先关闭游戏再更换 MAC","Close the game before changing MAC"));return false;}
      Directory.CreateDirectory(Path.GetDirectoryName(ProfileFile));
      SaveMac5(dir,value);
      original=value;profileReady=false;
      File.WriteAllLines(ProfileFile,new[]{"","","",LegacyTrainer,buttonCounts.ToString()});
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
      bool empty=true;
      for(int i=1;i<5;i++)if(!string.IsNullOrWhiteSpace(fields[i].Text))empty=false;
      var v=new ulong[5];
      if(!empty){
       if(!ValidMac(CleanMac(fields[0].Text))){MessageBox.Show(f,UI.T("请先读取启动参数","Read boot settings first"));return;}
       for(int i=0;i<5;i++)if(!ulong.TryParse(i==0?CleanMac(fields[i].Text):fields[i].Text,NumberStyles.AllowHexSpecifier,null,out v[i])||i==1&&v[i]==0){fields[i].Focus();fields[i].SelectAll();return;}
      }
      if(!saveMac())return;
      buttonCounts=counts;bootMac=v[0];bootTimer=(uint)v[1];bootHardware=(uint)(v[2]|v[3]<<8|v[4]<<16);profileReady=!empty;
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
      File.WriteAllLines(ProfileFile,Five&&!profileReady?new[]{"","","",LegacyTrainer,buttonCounts.ToString()}:new[]{bootMac.ToString(),bootTimer.ToString(),bootHardware.ToString(),LegacyTrainer,buttonCounts.ToString()});
     }catch(IOException ex){MessageBox.Show(f,ex.Message);return;}
     pfStarterSeeds=cache;pfCacheFile=path;
     if(pidFirst!=null&&use.Checked)pidFirst.Checked=false;
     f.DialogResult=DialogResult.OK;
    });
    f.AcceptButton=ok;f.ShowDialog(this);
   }
  }
  async System.Threading.Tasks.Task SearchBootTimes(uint[] q){
   if(profileReady&&!MatchesMac5(ProfileFile,bootMac))profileReady=false;
   if(!profileReady){
    summary.Text=UI.T("请先填写检索设置","Set up the DS profile first");
    EditDsProfile();
    if(profileReady&&!IsDisposed)GenerateDs();
    return;
   }
   int lang=DsLanguage5(code[3]);if(lang<0){summary.Text=UI.T("无法识别游戏语言","Unknown ROM language");return;}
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
  int SeedYear4(uint value){
   int year=DateTime.Now.Year;
   if(!DsStatic||version>=2||!johtoFrame4.HasValue||String.IsNullOrEmpty(GamePath))return year;
   int saved;
   Library.BatteryTrainer(Library.Battery(GamePath,code),code,out saved);
   return LakeYear4(value,year,saved,code);
  }
  static int LakeYear4(uint value,int year,int saved,string code){
   if(saved<=2000)return year;
   // Avoid date rollover on entering the lake. Prefer the observed direct boot parity.
   year=Math.Min(year,saved-1);
   if(year>2000&&(code.EndsWith("J")||code.EndsWith("E"))&&
      (((int)(value&65535)-year)&1)!=(code.EndsWith("J")?1:0))year--;
   return year;
  }
  void DsInputs(){
   LoadProfile();
   if(!Five){
    var seedMenu=new ContextMenuStrip();
    seedMenu.Items.Add(UI.SeedTimeName,null,(o,e)=>{
     uint value;
     if(uint.TryParse(seed.Text,NumberStyles.HexNumber,null,out value)&&!reverse){
      using(var dialog=new SeedTimeWindow(value,SeedYear4(value),(at,d)=>PlanContinue4(value,at,d)))dialog.ShowDialog(this);
     }
     else new SeedTimeWindow().Show(this);
    });
    seedMenu.Items.Add(UI.T("复制","Copy"),null,(o,e)=>{seed.SelectAll();seed.Copy();});
    seedMenu.Items.Add(UI.T("粘贴","Paste"),null,(o,e)=>seed.Paste());
    seed.ContextMenuStrip=seedMenu;
    seed.TextChanged+=(o,e)=>ClearContinue4();
    if(Eggs){
     var menu=new ContextMenuStrip();
     menu.Items.Add(UI.SeedTimeName,null,(o,e)=>{
      uint value;
      if(uint.TryParse(pickupSeed.Text,NumberStyles.HexNumber,null,out value)){
       using(var dialog=new SeedTimeWindow(value,DateTime.Now.Year,(at,d)=>PlanContinue4(value,at,d,true)))dialog.ShowDialog(this);
      }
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
     species.SelectedIndexChanged+=(o,e)=>{
      if(direction.SelectedIndex<0)return;
      if(Trigger4!=0)direction.SelectedIndex=Trigger4;
      else if(wasFloor4)direction.SelectedIndex=0;
      wasFloor4=Trigger4!=0;
      LoadOffset();
     };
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
     if((version==7||version==8)&&q[2]==3&&areas[3*i]==6&&areas[3*i+1]==590&&areas[3*i+2]==29){
      templates.Add(Foongus36);dex.Add(590);levels.Add(36);
     }
    }
    n=templates.Count;
    UI.FitList(species);
    for(int i=0;i<n;i++){
     string label=names[dex[i]-1];
     bool duplicate=false,sameLevel=false;
     for(int j=0;j<n;j++){
      if(i==j||dex[i]!=dex[j])continue;
      duplicate=true;
      if(levels[i]==levels[j])sameLevel=true;
     }
     // PF Gen IV legendary templates 13/14 use Altered, 15/32 use Origin.
     if(!Five&&q[2]==5&&dex[i]==487){
      bool origin=templates[i]==15||templates[i]==32;
      label+=" ("+(origin?UI.T("起源形态","Origin"):UI.T("别种形态","Altered"))+")";
     }else if(duplicate)label+=sameLevel?"    #"+(templates[i]+1):"    "+UI.T("等级","Level")+" "+levels[i];
     species.Items.Add(label);
    }
    // PF also lists the later Kanto gifts here. Keep template order and
    // open HGSS on the first starter available in Elm's lab.
    if(n>0)species.SelectedIndex=!Five&&version>=3&&q[2]==0?Math.Max(0,dex.IndexOf(152u)):0;
   }else{
    place.Items.Clear();
    for(int i=0;i<n;i++){
     uint id=areas[14*i];string name;place.Items.Add(places.TryGetValue(id,out name)?name:"#"+id);
    }
    if(n>0)place.SelectedIndex=0;else Species();
   }
  }
  uint? johtoFrame4;
  Label firstCaption,countCaption;
  void SwitchFrameRange4(bool search){
   firstCaption.Text=first.AccessibleName=search?UI.T("最小帧数","Min Advance"):UI.T("初始帧","Initial Advances");
   countCaption.Text=count.AccessibleName=search?UI.T("最大帧数","Max Advance"):UI.T("帧数","Count");
   Func<decimal,decimal,decimal> convert=(start,n)=>search?start+n-1:Math.Min(100000,Math.Max(1,n-start+1));
   decimal next=convert(first.Value,count.Value);
   if(johtoFrame4.HasValue)otherCount4=convert(otherFirst4,otherCount4);
   count.Minimum=search?0:1;
   count.Maximum=search?first.Maximum+99999:100000;
   count.Value=next;
  }
  readonly ComboBox johtoMode4=Combo();
  void ApplyJohtoRange4(){
   bool active=reverse&&johtoFrame4.HasValue;
   johtoMode4.Visible=active&&version>=3;
   bool advance=active&&johtoMode4.SelectedIndex==1;
   first.Enabled=count.Enabled=!active||advance||version==2;
   if(!johtoFrame4.HasValue)return;
   first.Value=johtoFrame4.Value+(advance?1:0);
   int length=advance||version==2?1000:1;
   count.Value=reverse?first.Value+length-1:length;
  }
  decimal otherFirst4,otherCount4;
  void SelectJohtoRange4(){
   // Elm's machine creates all three in order. The later gifts share
   // PF's Starters category but use the regular, editable frame range.
   int i=species.SelectedIndex;
   uint? frame=null;
   if(terrain.SelectedIndex>=0&&categories[terrain.SelectedIndex]==0&&i>=0&&i<dex.Count){
    switch(dex[i]){
     // At Lake Verity no RNG calls occur before confirmation. Platinum
     // has moving NPCs on Route 201, so keep its search range editable.
     case 387:case 390:case 393:frame=0;break;
     case 152:frame=0;break;
     case 155:frame=4;break;
     case 158:frame=8;break;
    }
   }
   if(frame==johtoFrame4)return;
   if(!johtoFrame4.HasValue){otherFirst4=first.Value;otherCount4=count.Value;}
   johtoFrame4=frame;
   ApplyJohtoRange4();
   if(!frame.HasValue){first.Value=otherFirst4;count.Value=otherCount4;}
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
   }else{
    uint? origin=ds.Origin4();
    uint frame=origin.HasValue?DistanceFrom(origin.Value,ds.Seed):uint.MaxValue;
    uint slot=johtoFrame4.GetValueOrDefault();
    bool fromStart=frame<=first.Maximum-slot;
    seed.Text=(fromStart?origin.Value:ds.Seed).ToString("X8");
    first.Value=(fromStart?frame:0)+slot;
   }
   GenerateDs();
  }
  static long StaticCombinations(uint[] q){
   long n=1;
   for(int i=14;i<20;i++)n*=q[i+6]-q[i]+1;
   return n;
  }
  // Split in PF's nested IV loop order. Keep each native result vector bounded.
  static IEnumerable<uint[]> StaticBatches(uint[] q){
   // Method 1 filters shiny PIDs before searching initial seeds.
   long budget=q[2]==0&&q[10]!=0?65536000L:100000L;
   long combinations=StaticCombinations(q);
   if(combinations<=65536&&combinations*q[6]<=budget){
    yield return q;yield break;
   }
   int i=14;
   while(q[i]==q[i+6])i++;
   uint mid=(q[i]+q[i+6])/2;
   var left=(uint[])q.Clone();left[i+6]=mid;
   var right=(uint[])q.Clone();right[i]=mid+1;
   foreach(var batch in StaticBatches(left))yield return batch;
   foreach(var batch in StaticBatches(right))yield return batch;
  }
  async Task<int> SearchStatic4(uint[] q,uint[] output,int capacity){
   var locked=new List<Control>();
   foreach(Control c in Controls)if(c!=generate&&c.Enabled&&!(c is Label)){locked.Add(c);c.Enabled=false;}
   searchingBoot=true;cancelBoot=false;
   generate.Text=UI.T("取消","Cancel");
   try{
    long done=0,total=StaticCombinations(q);
    int used=0;
    var buffer=new uint[output.Length];
    foreach(var batch in StaticBatches(q)){
     if(cancelBoot||IsDisposed||used==capacity)break;
     summary.Text=UI.T("正在检索 ","Searching ")+done.ToString("N0")+" / "+total.ToString("N0");
     int n=await Task.Run(()=>dsGenerate(batch,batch.Length,buffer,capacity));
     // The static bridge reports -2 only after filling every available row.
     if(n==-2||n>capacity-used)n=capacity-used;
     if(n<0)return n;
     Array.Copy(buffer,0,output,used*11,n*11);
     used+=n;done+=StaticCombinations(batch);
    }
    return used;
   }finally{
    searchingBoot=false;
    if(!IsDisposed){foreach(var c in locked)c.Enabled=true;generate.Text=UI.T("检索","Search");}
   }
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
   if(DsStatic&&!Five&&reverse){
    if(count.Value<first.Value||count.Value-first.Value>=100000){
     summary.Text=UI.T("最大帧数应在最小帧数至最小帧数 + 99999 之间","Max Advance must be within 0–99999 of Min Advance.");return;
    }
    q[6]=(uint)(count.Value-first.Value+1);
   }
   identity=ds.Read()?(uint?)ds.Id:plannedTrainer??BatteryIds();
   bool planPid=Five&&DsStatic&&q[2]==0&&shiny.SelectedIndex!=4&&(!identity.HasValue||reverse&&pidFirst.Checked);
   if(planPid){
    identity=null;
    if(reverse)pidFirst.Checked=true;
   }
   if(!planPid&&!identity.HasValue&&shiny.SelectedIndex!=0){
    summary.Text=DsStatic?UI.T("请先填写 TID/SID","Set trainer IDs in search settings"):UI.T("需要先读取训练家 ID","Read trainer IDs first.");return;
   }
   q[7]=identity.GetValueOrDefault();q[8]=(uint)nature.Mask;q[9]=PackedFilters();q[10]=(uint)shiny.SelectedIndex%4;
   if(planPid){q[45]|=q[10]<<16;q[10]=0;}
   q[12]=dex[species.SelectedIndex];
   for(int i=0;i<12;i++){
    q[14+i]=(uint)bounds[i/6,i%6].Value;
    if(Eggs)q[26+i]=(uint)parents[i/6,i%6].Value;
   }
   q[38]=Roam5?0u:(uint)leadValue;q[39]=(uint)Math.Max(0,stone.SelectedIndex);
   q[40]=(uint)pickup.Value;q[41]=(uint)pickupCount.Value;
   if(Five&&DsStatic&&IVRequirement(perfect)==7)q[45]|=5u<<8;
   q[44]=international.Checked?1u:0;q[46]=(uint)Math.Max(0,method.SelectedIndex);
   if(q[6]>100000/q[41]){summary.Text=UI.T("两项搜索数量相乘不能超过 100,000","Combined search limit is 100,000.");return;}
   if(reverse&&Five){await SearchBootTimes(q);return;}
   if(reverse){if(!CheckWildRange(q))return;q[45]|=4;q[43]=(uint)delayMin.Value;q[40]=(uint)delayMax.Value;}
   int capacity=reverse?100000:(int)(q[6]*q[41]);data=new uint[capacity*11];
   bool static4=reverse&&DsStatic&&!Five;
   int total=static4?await SearchStatic4(q,data,capacity):reverse?await SearchWild(q,data,capacity):dsGenerate(q,q.Length,data,capacity);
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
   summary.Text=order.Length.ToString("N0")+UI.T(" 条"," results");
   if(static4&&total==capacity)summary.Text=UI.T("显示前 100,000 条","First 100,000 results");
   else if(static4&&cancelBoot)summary.Text=UI.T("已取消，保留 ","Canceled, kept ")+order.Length;
   else if(static4&&order.Length==0)summary.Text=UI.T("没有匹配结果，请调整筛选项或 Delay 范围","No matches. Adjust filters or Delay.");
   SelectTarget();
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
   return await LowerSample(pilot.Home.DsChannel,CheckInputWindowForSave);
  }
  void CheckInputWindowForSave(){CheckInputWindow();}
  static async Task<byte[]> LowerSample(string path,Action check){
   check();
   File.Delete(path+".screen");File.WriteAllText(path+".sample","");
   for(int n=0;n<40;n++){
    await Task.Delay(50);check();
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
   if(Gift5&&!CanReceive5()){RefreshDs();return;}
   int slot=ChatotPair();
   if(slot<0){
    MessageBox.Show(Steps,UI.T("请把两只已录音的聒噪鸟放在队伍相邻位置，再打开第一只的能力查看。","Place two Chatot with recorded Chatter next to each other and open the first summary."),chatot.Text);
    return;
   }
   uint left=Distance(DsGoal());
   uint reserve=SinnohRelease4&&!BirdRelease4?4u:0u;
   if(left<=reserve||left>1000000||ReleaseUnavailable4)return;
   string prompt=(Gift5&&data[Selected+6]!=0?UI.T("鹦鹉过帧不改变个体值帧。目标个体值帧 ","Chatot does not advance IVs. Target IV frame ")+data[Selected+6]+"\n\n":"")+String.Format(UI.T("队伍第 {0}、{1} 位是聒噪鸟。请先即时存档，确认两只都已录音，并已打开第 {0} 位的能力查看。\n\n将交替按下、上，前进 {2} 帧。","Chatot in slots {0} and {1}. Save a state first. Confirm both have recorded Chatter and slot {0}’s summary is open.\n\nAlternate Down and Up for {2} advances."),slot-1,slot,left-reserve);
   if(reserve!=0)prompt+=UI.T("\n调查会消耗 4 帧，已预留。","\n4 advances are reserved for interacting.");
   bool allowTalk=direction.SelectedIndex==0;
   if(allowTalk)prompt+=UI.T("\n\n到达目标后自动进入对话？\n是：退出三层菜单并按一次 A。请确认已面对目标，按 A 可能直接触发战斗或领取。\n否：停在聒噪鸟页面。","\n\nInteract at the target?\nYes: Close three menus and press A once. Face the target first. This may start a battle or claim a gift.\nNo: Stay on the summary.");
   var action=MessageBox.Show(Steps,prompt,chatot.Text,allowTalk?MessageBoxButtons.YesNoCancel:MessageBoxButtons.OKCancel,
    MessageBoxIcon.Question,allowTalk&&Dreamyard5?MessageBoxDefaultButton.Button1:MessageBoxDefaultButton.Button2);
   if(action!=DialogResult.Cancel)AdvanceChatot(slot,left,reserve,action==DialogResult.Yes);
  }
  async void AdvanceChatot(int slot,uint left,uint reserve,bool talk){
   saving=true;stopSaving=false;LockDs(true);
   string result=UI.T("已停止，请核对帧数","Stopped. Check advances.");
   Keys fastKey=ds.Keys[12];
   int scan=1|((int)MapVirtualKey((uint)fastKey,0)<<16);
   bool fast=false;
   try{
    dsWindow=ds.Child.MainWindowHandle;
    if(dsWindow==IntPtr.Zero||IsIconic(dsWindow))return;
    CheckInputWindow(true);
    if(left>reserve+1)fast=PostMessage(dsWindow,0x100,(IntPtr)fastKey,(IntPtr)scan);
    bool down=true;
    while(left>reserve){
     CheckInputWindow(true);
     if(!ds.Read()||ds.Id!=identity||Gift5&&!CanReceive5()||ChatotPair()!=slot||Distance(DsGoal())!=left)return;
     live.Text=Five?UI.T("自动过帧    剩余 ","Advancing    Left ")+left+"\nSeed  "+ds.Seed.ToString("X16"):
      LiveDs()+"\n"+InputFrame4(left);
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
    if(!talk){result=reserve==0?ReachedHint:UI.T("剩余 4 帧，请退出菜单后调查","4 left. Exit menus and interact.");return;}
    if(fast){
     PostMessage(dsWindow,0x101,(IntPtr)fastKey,new IntPtr(unchecked(scan|(int)0xc0000000)));
     fast=false;
    }
    status.Text=UI.T("正在退出菜单","Closing menus");
    await Task.Delay(300);
    // Summary -> party -> field menu -> map. BW ignores A during the closing animation.
    foreach(int pause in new[]{1450,1650,915}){
     CheckInputWindow(true);
     if(!ds.Read()||ds.Id!=identity||ReleaseUnavailable4||Distance(DsGoal())!=reserve)return;
     await TapDsKey(1,true);
     await Task.Delay(pause);
    }
    CheckInputWindow(true);
    if(!ds.Read()||ds.Id!=identity||Gift5&&!CanReceive5()||ReleaseUnavailable4||Distance(DsGoal())!=reserve)return;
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
  Image starterGuide5,pansageGuide5,labDoor4,aideRepeat4;
  // Only observations with the matching revision, PF template and species.
  static readonly Dictionary<string,int> StaticOffsets=new Dictionary<string,int>{
   {"IREJ/static-1-7-0-56",0},
   {"IRDI/static-0-7-0-56",0},
   {"IRDI/static-0-7-1-202",0},
   {"IRDI/static-0-7-2-280",0},
   {"IRDI/static-0-7-3-408",0},
   {"IRDI/static-0-7-4-111",0},
   {"IRDI/static-0-7-5-422",0},
   {"IRDI/static-0-7-6-302",0},
   {"IRDI/static-0-7-7-442",0},
   {"IRDI/static-0-7-8-143",0},
   {"IRDI/static-0-7-9-231",0},
   {"IRDI/static-0-7-10-327",0},
   {"IRDI/static-0-7-11-175",0},
   {"IRDI/static-0-8-0-52",0},
   {"IRDI/static-0-8-1-202",0},
   {"IRDI/static-0-8-2-280",0},
   {"IRDI/static-0-8-3-410",0},
   {"IRDI/static-0-8-4-111",0},
   {"IRDI/static-0-8-5-422",0},
   {"IRDI/static-0-8-6-303",0},
   {"IRDI/static-0-8-7-442",0},
   {"IRDI/static-0-8-8-143",0},
   {"IRDI/static-0-8-9-216",0},
   {"IRDI/static-0-8-10-327",0},
   {"IRDI/static-0-8-11-175",0},
   {"IRDD/static-0-7-0-56",0},
   {"IRDD/static-0-7-1-202",0},
   {"IRDD/static-0-7-2-280",0},
   {"IRDD/static-0-7-3-408",0},
   {"IRDD/static-0-7-4-111",0},
   {"IRDD/static-0-7-5-422",0},
   {"IRDD/static-0-7-6-302",0},
   {"IRDD/static-0-7-7-442",0},
   {"IRDD/static-0-7-8-143",0},
   {"IRDD/static-0-7-9-231",0},
   {"IRDD/static-0-7-10-327",0},
   {"IRDD/static-0-7-11-175",0},
   {"IRDD/static-0-8-0-52",0},
   {"IRDD/static-0-8-1-202",0},
   {"IRDD/static-0-8-2-280",0},
   {"IRDD/static-0-8-3-410",0},
   {"IRDD/static-0-8-4-111",0},
   {"IRDD/static-0-8-5-422",0},
   {"IRDD/static-0-8-6-303",0},
   {"IRDD/static-0-8-7-442",0},
   {"IRDD/static-0-8-8-143",0},
   {"IRDD/static-0-8-9-216",0},
   {"IRDD/static-0-8-10-327",0},
   {"IRDD/static-0-8-11-175",0},
   {"IRDO/static-0-7-1-202",0},
   {"IRDO/static-0-7-2-280",0},
   {"IRDO/static-0-7-3-408",0},
   {"IRDO/static-0-7-4-111",0},
   {"IRDO/static-0-7-5-422",0},
   {"IRDO/static-0-7-6-302",0},
   {"IRDO/static-0-7-7-442",0},
   {"IRDO/static-0-7-8-143",0},
   {"IRDO/static-0-7-9-231",0},
   {"IRDO/static-0-7-10-327",0},
   {"IRDO/static-0-7-11-175",0},
   {"IRDO/static-0-8-1-202",0},
   {"IRDO/static-0-8-2-280",0},
   {"IRDO/static-0-8-3-410",0},
   {"IRDO/static-0-8-4-111",0},
   {"IRDO/static-0-8-5-422",0},
   {"IRDO/static-0-8-6-303",0},
   {"IRDO/static-0-8-7-442",0},
   {"IRDO/static-0-8-8-143",0},
   {"IRDO/static-0-8-9-216",0},
   {"IRDO/static-0-8-10-327",0},
   {"IRDO/static-0-8-11-175",0},
   {"IRDS/static-0-7-0-56",0},
   {"IRDS/static-0-7-1-202",0},
   {"IRDS/static-0-7-2-280",0},
   {"IRDS/static-0-7-3-408",0},
   {"IRDS/static-0-7-4-111",0},
   {"IRDS/static-0-7-5-422",0},
   {"IRDS/static-0-7-6-302",0},
   {"IRDS/static-0-7-7-442",0},
   {"IRDS/static-0-7-8-143",0},
   {"IRDS/static-0-7-9-231",0},
   {"IRDS/static-0-7-10-327",0},
   {"IRDS/static-0-7-11-175",0},
   {"IRDS/static-0-8-0-52",0},
   {"IRDS/static-0-8-1-202",0},
   {"IRDS/static-0-8-2-280",0},
   {"IRDS/static-0-8-3-410",0},
   {"IRDS/static-0-8-4-111",0},
   {"IRDS/static-0-8-5-422",0},
   {"IRDS/static-0-8-6-303",0},
   {"IRDS/static-0-8-7-442",0},
   {"IRDS/static-0-8-8-143",0},
   {"IRDS/static-0-8-9-216",0},
   {"IRDS/static-0-8-10-327",0},
   {"IRDS/static-0-8-11-175",0},
   {"IREF/static-0-7-0-56",0},
   {"IREF/static-0-7-1-202",0},
   {"IREF/static-0-7-2-280",0},
   {"IREF/static-0-7-3-408",0},
   {"IREF/static-0-7-4-111",0},
   {"IREF/static-0-7-5-422",0},
   {"IREF/static-0-7-6-302",0},
   {"IREF/static-0-7-7-442",0},
   {"IREF/static-0-7-8-143",0},
   {"IREF/static-0-7-9-231",0},
   {"IREF/static-0-7-10-327",0},
   {"IREF/static-0-7-11-175",0},
   {"IREF/static-0-8-0-52",0},
   {"IREF/static-0-8-1-202",0},
   {"IREF/static-0-8-2-280",0},
   {"IREF/static-0-8-3-410",0},
   {"IREF/static-0-8-4-111",0},
   {"IREF/static-0-8-5-422",0},
   {"IREF/static-0-8-6-303",0},
   {"IREF/static-0-8-7-442",0},
   {"IREF/static-0-8-8-143",0},
   {"IREF/static-0-8-9-216",0},
   {"IREF/static-0-8-10-327",0},
   {"IREF/static-0-8-11-175",0},
   {"IRES/static-0-7-0-56",0},
   {"IRES/static-0-7-1-202",0},
   {"IRES/static-0-7-2-280",0},
   {"IRES/static-0-7-3-408",0},
   {"IRES/static-0-7-4-111",0},
   {"IRES/static-0-7-5-422",0},
   {"IRES/static-0-7-6-302",0},
   {"IRES/static-0-7-7-442",0},
   {"IRES/static-0-7-8-143",0},
   {"IRES/static-0-7-9-231",0},
   {"IRES/static-0-7-10-327",0},
   {"IRES/static-0-7-11-175",0},
   {"IRES/static-0-8-0-52",0},
   {"IRES/static-0-8-1-202",0},
   {"IRES/static-0-8-2-280",0},
   {"IRES/static-0-8-3-410",0},
   {"IRES/static-0-8-4-111",0},
   {"IRES/static-0-8-5-422",0},
   {"IRES/static-0-8-6-303",0},
   {"IRES/static-0-8-7-442",0},
   {"IRES/static-0-8-8-143",0},
   {"IRES/static-0-8-9-216",0},
   {"IRES/static-0-8-10-327",0},
   {"IRES/static-0-8-11-175",0},
   {"IRDF/static-0-7-0-56",0},
   {"IRDF/static-0-7-1-202",0},
   {"IRDF/static-0-7-2-280",0},
   {"IRDF/static-0-7-3-408",0},
   {"IRDF/static-0-7-4-111",0},
   {"IRDF/static-0-7-5-422",0},
   {"IRDF/static-0-7-6-302",0},
   {"IRDF/static-0-7-7-442",0},
   {"IRDF/static-0-7-8-143",0},
   {"IRDF/static-0-7-9-231",0},
   {"IRDF/static-0-7-10-327",0},
   {"IRDF/static-0-7-11-175",0},
   {"IRDF/static-0-8-0-52",0},
   {"IRDF/static-0-8-1-202",0},
   {"IRDF/static-0-8-2-280",0},
   {"IRDF/static-0-8-3-410",0},
   {"IRDF/static-0-8-4-111",0},
   {"IRDF/static-0-8-5-422",0},
   {"IRDF/static-0-8-6-303",0},
   {"IRDF/static-0-8-7-442",0},
   {"IRDF/static-0-8-8-143",0},
   {"IRDF/static-0-8-9-216",0},
   {"IRDF/static-0-8-10-327",0},
   {"IRDF/static-0-8-11-175",0},
   {"IREI/static-0-7-0-56",0},
   {"IREI/static-0-7-1-202",0},
   {"IREI/static-0-7-2-280",0},
   {"IREI/static-0-7-3-408",0},
   {"IREI/static-0-7-4-111",0},
   {"IREI/static-0-7-5-422",0},
   {"IREI/static-0-7-6-302",0},
   {"IREI/static-0-7-7-442",0},
   {"IREI/static-0-7-8-143",0},
   {"IREI/static-0-7-9-231",0},
   {"IREI/static-0-7-10-327",0},
   {"IREI/static-0-7-11-175",0},
   {"IREI/static-0-8-0-52",0},
   {"IREI/static-0-8-1-202",0},
   {"IREI/static-0-8-2-280",0},
   {"IREI/static-0-8-3-410",0},
   {"IREI/static-0-8-4-111",0},
   {"IREI/static-0-8-5-422",0},
   {"IREI/static-0-8-6-303",0},
   {"IREI/static-0-8-7-442",0},
   {"IREI/static-0-8-8-143",0},
   {"IREI/static-0-8-9-216",0},
   {"IREI/static-0-8-10-327",0},
   {"IREI/static-0-8-11-175",0},
   {"IREO/static-0-8-11-175",0},
   {"IRED/static-0-8-2-280",0},
   {"IRED/static-0-8-3-410",0},
   {"IRED/static-0-8-4-111",0},
   {"IRED/static-0-8-5-422",0},
   {"IRED/static-0-8-6-303",0},
   {"IRED/static-0-8-7-442",0},
   {"IRED/static-0-8-8-143",0},
   {"IRED/static-0-8-9-216",0},
   {"IRED/static-0-8-10-327",0},
   {"IRED/static-0-8-11-175",0},
   {"IRED/static-0-7-8-143",0},
   {"IRED/static-0-7-9-231",0},
   {"IRED/static-0-7-10-327",0},
   {"IRED/static-0-7-11-175",0},
   {"IRED/static-0-7-4-111",0},
   {"IRED/static-0-7-5-422",0},
   {"IRED/static-0-7-6-302",0},
   {"IRED/static-0-7-7-442",0},
   {"IRED/static-0-7-2-280",0},
   {"IRED/static-0-7-3-408",0},
   {"IRED/static-0-8-0-52",0},
   {"IRED/static-0-8-1-202",0},
   {"IRED/static-0-7-0-56",0},
   {"IRED/static-0-7-1-202",0},
   {"IREO/static-0-8-8-143",0},
   {"IREO/static-0-8-9-216",0},
   {"IREO/static-0-8-10-327",0},
   {"IREO/static-0-8-4-111",0},
   {"IREO/static-0-8-5-422",0},
   {"IREO/static-0-8-6-303",0},
   {"IREO/static-0-8-7-442",0},
   {"IREO/static-0-7-1-202",0},
   {"IREO/static-0-7-2-280",0},
   {"IREO/static-0-7-3-408",0},
   {"IREO/static-0-7-4-111",0},
   {"IREO/static-0-7-5-422",0},
   {"IREO/static-0-7-6-302",0},
   {"IREO/static-0-7-7-442",0},
   {"IREO/static-0-7-8-143",0},
   {"IREO/static-0-7-9-231",0},
   {"IREO/static-0-7-10-327",0},
   {"IREO/static-0-7-11-175",0},
   {"IREO/static-0-8-1-202",0},
   {"IREO/static-0-8-2-280",0},
   {"IREO/static-0-8-3-410",0},
   {"IRDJ/static-1-8-6-303",0},
   {"IRDJ/static-1-8-7-442",0},
   {"IRDJ/static-1-8-8-143",0},
   {"IRDJ/static-1-8-9-216",0},
   {"IRDJ/static-1-8-10-327",0},
   {"IRDJ/static-1-8-11-175",0},
   {"IRDJ/static-1-8-2-280",0},
   {"IRDJ/static-1-8-3-410",0},
   {"IRDJ/static-1-8-4-111",0},
   {"IRDJ/static-1-8-5-422",0},
   {"IRDO/static-0-8-0-52",0},
   {"IRDJ/static-1-7-9-231",0},
   {"IRDJ/static-1-7-10-327",0},
   {"IRDJ/static-1-7-11-175",0},
   {"IRDJ/static-1-8-1-202",0},
   {"IRDJ/static-1-7-2-280",0},
   {"IRDJ/static-1-7-3-408",0},
   {"IRDJ/static-1-7-4-111",0},
   {"IRDJ/static-1-7-5-422",0},
   {"IRDJ/static-1-7-6-302",0},
   {"IRDJ/static-1-7-7-442",0},
   {"IRDJ/static-1-7-8-143",0},
   {"IRDO/static-0-7-0-56",0},
   {"IREJ/static-1-8-10-327",0},
   {"IREJ/static-1-8-11-175",0},
   {"IRDJ/static-1-7-0-56",0},
   {"IRDJ/static-1-7-1-202",0},
   {"IREJ/static-1-8-3-410",0},
   {"IREJ/static-1-8-4-111",0},
   {"IREJ/static-1-8-5-422",0},
   {"IREJ/static-1-8-6-303",0},
   {"IREJ/static-1-8-7-442",0},
   {"IREJ/static-1-8-8-143",0},
   {"IREJ/static-1-8-9-216",0},
   {"IREO/static-0-8-0-52",0},
   {"IREJ/static-1-8-1-202",0},
   {"IREJ/static-1-8-2-280",0},
   {"IREO/static-0-7-0-56",0},
   {"IREJ/static-1-7-8-143",0},
   {"IREJ/static-1-7-9-231",0},
   {"IREJ/static-1-7-10-327",0},
   {"IREJ/static-1-8-0-52",0},
   {"IREJ/static-1-7-3-408",0},
   {"IREJ/static-1-7-4-111",0},
   {"IREJ/static-1-7-5-422",0},
   {"IREJ/static-1-7-6-302",0},
   {"IREJ/static-1-7-7-442",0},
   {"IREJ/static-1-7-1-202",0},
   {"IREJ/static-1-7-2-280",0},
   {"IREJ/static-1-7-11-175",0},
   {"IRDJ/static-1-8-0-52",0},
   {"IREJ/static-1-1-0-138",0},
   {"IREJ/static-1-1-1-140",0},
   {"IREJ/static-1-1-2-142",0},
   {"IREJ/static-1-1-3-345",0},
   {"IREJ/static-1-1-4-347",0},
   {"IREJ/static-1-1-5-408",0},
   {"IREJ/static-1-1-6-410",0},
   {"IREJ/static-1-1-7-564",0},
   {"IREJ/static-1-1-8-566",0},
   {"IREJ/static-1-2-4-133",0},
   {"IRDD/static-0-4-26-646",0},
   {"IRDF/static-0-4-26-646",0},
   {"IRDI/static-0-4-26-646",0},
   {"IRDJ/static-1-4-26-646",0},
   {"IRDO/static-0-4-26-646",0},
   {"IRDS/static-0-4-26-646",0},
   {"IRED/static-0-4-26-646",0},
   {"IREF/static-0-4-26-646",0},
   {"IREI/static-0-4-26-646",0},
   {"IREJ/static-1-4-26-646",0},
   {"IREO/static-0-4-26-646",0},
   {"IRES/static-0-4-26-646",0},
   {"IRDD/static-0-4-24-643",0},
   {"IRDF/static-0-4-24-643",0},
   {"IRDI/static-0-4-24-643",0},
   {"IRDJ/static-1-4-24-643",0},
   {"IRDO/static-0-4-24-643",0},
   {"IRDS/static-0-4-24-643",0},
   {"IRED/static-0-4-25-644",0},
   {"IREF/static-0-4-25-644",0},
   {"IREI/static-0-4-25-644",0},
   {"IREJ/static-1-4-25-644",0},
   {"IREO/static-0-4-25-644",0},
   {"IRES/static-0-4-25-644",0},
   {"IRDD/static-0-4-10-380",0},
   {"IRDF/static-0-4-10-380",0},
   {"IRDI/static-0-4-10-380",0},
   {"IRDJ/static-1-4-10-380",0},
   {"IRDO/static-0-4-10-380",0},
   {"IRDS/static-0-4-10-380",0},
   {"IRED/static-0-4-11-381",0},
   {"IREF/static-0-4-11-381",0},
   {"IREI/static-0-4-11-381",0},
   {"IREJ/static-1-4-11-381",0},
   {"IREO/static-0-4-11-381",0},
   {"IRES/static-0-4-11-381",0},
   {"IRDD/static-0-4-17-488",0},
   {"IRDF/static-0-4-17-488",0},
   {"IRDI/static-0-4-17-488",0},
   {"IRDJ/static-1-4-17-488",0},
   {"IRDO/static-0-4-17-488",0},
   {"IRDS/static-0-4-17-488",0},
   {"IRED/static-0-4-17-488",0},
   {"IREF/static-0-4-17-488",0},
   {"IREI/static-0-4-17-488",0},
   {"IREJ/static-1-4-17-488",0},
   {"IREO/static-0-4-17-488",0},
   {"IRES/static-0-4-17-488",0},
   {"IRDD/static-0-4-15-485",0},
   {"IRDF/static-0-4-15-485",0},
   {"IRDI/static-0-4-15-485",0},
   {"IRDJ/static-1-4-15-485",0},
   {"IRDO/static-0-4-15-485",0},
   {"IRDS/static-0-4-15-485",0},
   {"IRED/static-0-4-15-485",0},
   {"IREF/static-0-4-15-485",0},
   {"IREI/static-0-4-15-485",0},
   {"IREJ/static-1-4-15-485",0},
   {"IREO/static-0-4-15-485",0},
   {"IRES/static-0-4-15-485",0},
   {"IRDS/static-0-4-16-486",0},
   {"IRES/static-0-4-16-486",0},
   {"IRDD/static-0-4-16-486",0},
   {"IRDF/static-0-4-16-486",0},
   {"IRDI/static-0-4-16-486",0},
   {"IRDJ/static-1-4-16-486",0},
   {"IRDO/static-0-4-16-486",0},
   {"IRED/static-0-4-16-486",0},
   {"IREF/static-0-4-16-486",0},
   {"IREI/static-0-4-16-486",0},
   {"IREJ/static-1-4-16-486",0},
   {"IREO/static-0-4-16-486",0},
   {"IRDD/static-0-4-7-377",0},
   {"IRDD/static-0-4-8-378",0},
   {"IRDD/static-0-4-9-379",0},
   {"IRDF/static-0-4-7-377",0},
   {"IRDF/static-0-4-8-378",0},
   {"IRDF/static-0-4-9-379",0},
   {"IRDI/static-0-4-7-377",0},
   {"IRDI/static-0-4-8-378",0},
   {"IRDI/static-0-4-9-379",0},
   {"IRDJ/static-1-4-7-377",0},
   {"IRDJ/static-1-4-8-378",0},
   {"IRDJ/static-1-4-9-379",0},
   {"IRDO/static-0-4-7-377",0},
   {"IRDO/static-0-4-8-378",0},
   {"IRDO/static-0-4-9-379",0},
   {"IRDS/static-0-4-7-377",0},
   {"IRDS/static-0-4-8-378",0},
   {"IRDS/static-0-4-9-379",0},
   {"IRED/static-0-4-7-377",0},
   {"IRED/static-0-4-8-378",0},
   {"IRED/static-0-4-9-379",0},
   {"IREF/static-0-4-7-377",0},
   {"IREF/static-0-4-8-378",0},
   {"IREF/static-0-4-9-379",0},
   {"IREI/static-0-4-7-377",0},
   {"IREI/static-0-4-8-378",0},
   {"IREI/static-0-4-9-379",0},
   {"IREJ/static-1-4-8-378",0},
   {"IREJ/static-1-4-9-379",0},
   {"IREO/static-0-4-7-377",0},
   {"IREO/static-0-4-8-378",0},
   {"IREO/static-0-4-9-379",0},
   {"IRES/static-0-4-7-377",0},
   {"IRES/static-0-4-8-378",0},
   {"IRES/static-0-4-9-379",0},
   {"IREJ/static-1-4-7-377",0},
   {"IRDD/static-0-4-13-481",0},
   {"IRDI/static-0-4-13-481",0},
   {"IRDS/static-0-4-13-481",0},
   {"IRED/static-0-4-13-481",0},
   {"IRES/static-0-4-13-481",0},
   {"IRDF/static-0-4-13-481",0},
   {"IREI/static-0-4-13-481",0},
   {"IRDO/static-0-4-13-481",0},
   {"IREF/static-0-4-13-481",0},
   {"IREO/static-0-4-13-481",0},
   {"IRDJ/static-1-4-13-481",0},
   {"IREJ/static-1-4-13-481",0},
   {"IRDD/static-0-4-14-482",0},
   {"IRDF/static-0-4-14-482",0},
   {"IRDI/static-0-4-14-482",0},
   {"IRDO/static-0-4-14-482",0},
   {"IRDS/static-0-4-14-482",0},
   {"IRED/static-0-4-14-482",0},
   {"IREF/static-0-4-14-482",0},
   {"IREI/static-0-4-14-482",0},
   {"IRES/static-0-4-14-482",0},
   {"IRDJ/static-1-4-14-482",0},
   {"IREO/static-0-4-14-482",0},
   {"IRDS/static-0-4-12-480",0},
   {"IREJ/static-1-4-14-482",0},
   {"IRDD/static-0-4-12-480",0},
   {"IRDF/static-0-4-12-480",0},
   {"IRDI/static-0-4-12-480",0},
   {"IRDJ/static-1-4-12-480",0},
   {"IRDO/static-0-4-12-480",0},
   {"IRED/static-0-4-12-480",0},
   {"IREF/static-0-4-12-480",0},
   {"IREI/static-0-4-12-480",0},
   {"IREJ/static-1-4-12-480",0},
   {"IREO/static-0-4-12-480",0},
   {"IRES/static-0-4-12-480",0},
   {"IRDD/static-0-3-17-612",0},
   {"IRDF/static-0-3-17-612",0},
   {"IRDI/static-0-3-17-612",0},
   {"IRDS/static-0-3-17-612",0},
   {"IRED/static-0-3-17-612",0},
   {"IREI/static-0-3-17-612",0},
   {"IRES/static-0-3-17-612",0},
   {"IREF/static-0-3-17-612",0},
   {"IRDO/static-0-3-17-612",0},
   {"IREO/static-0-3-17-612",0},
   {"IREJ/static-1-3-17-612",0},
   {"IRDJ/static-1-3-17-612",0},
   {"IRDS/static-0-3-16-558",0},
   {"IRES/static-0-3-16-558",0},
   {"IRDD/static-0-3-16-558",0},
   {"IRDI/static-0-3-16-558",0},
   {"IRED/static-0-3-16-558",0},
   {"IREI/static-0-3-16-558",0},
   {"IRDF/static-0-3-16-558",0},
   {"IRDJ/static-1-3-16-558",0},
   {"IRDO/static-0-3-16-558",0},
   {"IREF/static-0-3-16-558",0},
   {"IREO/static-0-3-16-558",0},
   {"IREJ/static-1-3-16-558",0},
   {"IRDD/static-0-3-9-591",0},
   {"IRDF/static-0-3-9-591",0},
   {"IRDI/static-0-3-9-591",0},
   {"IRDO/static-0-3-9-591",0},
   {"IRDS/static-0-3-9-591",0},
   {"IRDJ/static-1-3-9-591",0},
   {"IRDS/static-0-3-8-591",0},
   {"IRDD/static-0-3-8-591",0},
   {"IRDF/static-0-3-8-591",0},
   {"IRDI/static-0-3-8-591",0},
   {"IRDJ/static-1-3-8-591",0},
   {"IRDO/static-0-3-8-591",0},
   {"IRDD/static-0-3-6-590",0},
   {"IRDD/static-0-3-7-591",0},
   {"IRDF/static-0-3-7-591",0},
   {"IRDI/static-0-3-7-591",0},
   {"IRDJ/static-1-3-7-591",0},
   {"IRDO/static-0-3-7-591",0},
   {"IRDS/static-0-3-6-590",0},
   {"IRDS/static-0-3-7-591",0},
   {"IRED/static-0-3-8-591",0},
   {"IREF/static-0-3-8-591",0},
   {"IREI/static-0-3-8-591",0},
   {"IREJ/static-1-3-8-591",0},
   {"IREO/static-0-3-8-591",0},
   {"IRES/static-0-3-8-591",0},
   {"IRDF/static-0-3-6-590",0},
   {"IRDI/static-0-3-6-590",0},
   {"IRDO/static-0-3-6-590",0},
   {"IRED/static-0-3-9-591",0},
   {"IRES/static-0-3-9-591",0},
   {"IRDD/static-0-3-65542-590",0},
   {"IRDJ/static-1-3-6-590",0},
   {"IRDS/static-0-3-65542-590",0},
   {"IREF/static-0-3-9-591",0},
   {"IREI/static-0-3-9-591",0},
   {"IREO/static-0-3-9-591",0},
   {"IRDF/static-0-3-65542-590",0},
   {"IRDI/static-0-3-65542-590",0},
   {"IRDO/static-0-3-65542-590",0},
   {"IRED/static-0-3-7-591",0},
   {"IREJ/static-1-3-9-591",0},
   {"IRES/static-0-3-7-591",0},
   {"IRDJ/static-1-3-65542-590",0},
   {"IRED/static-0-3-6-590",0},
   {"IREF/static-0-3-6-590",0},
   {"IREF/static-0-3-7-591",0},
   {"IREI/static-0-3-6-590",0},
   {"IREI/static-0-3-7-591",0},
   {"IREJ/static-1-3-7-591",0},
   {"IREO/static-0-3-7-591",0},
   {"IRES/static-0-3-6-590",0},
   {"IRED/static-0-3-65542-590",0},
   {"IREF/static-0-3-65542-590",0},
   {"IREI/static-0-3-65542-590",0},
   {"IREJ/static-1-3-6-590",0},
   {"IREJ/static-1-3-65542-590",0},
   {"IREO/static-0-3-6-590",0},
   {"IREO/static-0-3-65542-590",0},
   {"IRES/static-0-3-65542-590",0},
   {"IREJ/static-1-2-5-585",0},
   {"IREJ/static-1-2-6-443",0},
   {"IREJ/static-1-2-8-440",0},
   {"IREJ/static-1-2-9-129",0},
   {"IREJ/static-1-3-10-593",0},
   {"IREJ/static-1-3-13-630",0},
   {"IREJ/static-1-3-14-637",0},
   {"IREJ/static-1-3-15-637",0},
   {"IREJ/static-1-4-18-638",0},
   {"IREJ/static-1-4-19-638",0},
   {"IREJ/static-1-4-20-639",0},
   {"IREJ/static-1-4-21-639",0},
   {"IREJ/static-1-4-22-640",0},
   {"IREJ/static-1-4-23-640",0},
   {"IREO/static-0-1-0-138",0},
   {"IREO/static-0-1-1-140",0},
   {"IREO/static-0-1-2-142",0},
   {"IREO/static-0-1-3-345",0},
   {"IREO/static-0-1-4-347",0},
   {"IREO/static-0-1-5-408",0},
   {"IREO/static-0-1-6-410",0},
   {"IREO/static-0-1-7-564",0},
   {"IREO/static-0-1-8-566",0},
   {"IREO/static-0-2-4-133",0},
   {"IREO/static-0-2-5-585",0},
   {"IREO/static-0-2-6-443",0},
   {"IREO/static-0-2-8-440",0},
   {"IREO/static-0-2-9-129",0},
   {"IREO/static-0-3-10-593",0},
   {"IREO/static-0-3-13-630",0},
   {"IREO/static-0-3-14-637",0},
   {"IREO/static-0-3-15-637",0},
   {"IREO/static-0-4-18-638",0},
   {"IREO/static-0-4-19-638",0},
   {"IREO/static-0-4-20-639",0},
   {"IREO/static-0-4-21-639",0},
   {"IREO/static-0-4-22-640",0},
   {"IREO/static-0-4-23-640",0},
   {"IRED/static-0-1-0-138",0},
   {"IRED/static-0-1-1-140",0},
   {"IRED/static-0-1-2-142",0},
   {"IRED/static-0-1-3-345",0},
   {"IRED/static-0-1-4-347",0},
   {"IRED/static-0-1-5-408",0},
   {"IRED/static-0-1-6-410",0},
   {"IRED/static-0-1-7-564",0},
   {"IRED/static-0-1-8-566",0},
   {"IRED/static-0-2-4-133",0},
   {"IRED/static-0-2-5-585",0},
   {"IRED/static-0-2-6-443",0},
   {"IRED/static-0-2-8-440",0},
   {"IRED/static-0-2-9-129",0},
   {"IRED/static-0-3-10-593",0},
   {"IRED/static-0-3-13-630",0},
   {"IRED/static-0-3-14-637",0},
   {"IRED/static-0-3-15-637",0},
   {"IRED/static-0-4-18-638",0},
   {"IRED/static-0-4-19-638",0},
   {"IRED/static-0-4-20-639",0},
   {"IRED/static-0-4-21-639",0},
   {"IRED/static-0-4-22-640",0},
   {"IRED/static-0-4-23-640",0},
   {"IREF/static-0-1-0-138",0},
   {"IREF/static-0-1-1-140",0},
   {"IREF/static-0-1-2-142",0},
   {"IREF/static-0-1-3-345",0},
   {"IREF/static-0-1-4-347",0},
   {"IREF/static-0-1-5-408",0},
   {"IREF/static-0-1-6-410",0},
   {"IREF/static-0-1-7-564",0},
   {"IREF/static-0-1-8-566",0},
   {"IREF/static-0-2-4-133",0},
   {"IREF/static-0-2-5-585",0},
   {"IREF/static-0-2-6-443",0},
   {"IREF/static-0-2-8-440",0},
   {"IREF/static-0-2-9-129",0},
   {"IREF/static-0-3-10-593",0},
   {"IREF/static-0-3-13-630",0},
   {"IREF/static-0-3-14-637",0},
   {"IREF/static-0-3-15-637",0},
   {"IREF/static-0-4-18-638",0},
   {"IREF/static-0-4-19-638",0},
   {"IREF/static-0-4-20-639",0},
   {"IREF/static-0-4-21-639",0},
   {"IREF/static-0-4-22-640",0},
   {"IREF/static-0-4-23-640",0},
   {"IREI/static-0-1-0-138",0},
   {"IREI/static-0-1-1-140",0},
   {"IREI/static-0-1-2-142",0},
   {"IREI/static-0-1-3-345",0},
   {"IREI/static-0-1-4-347",0},
   {"IREI/static-0-1-5-408",0},
   {"IREI/static-0-1-6-410",0},
   {"IREI/static-0-1-7-564",0},
   {"IREI/static-0-1-8-566",0},
   {"IREI/static-0-2-4-133",0},
   {"IREI/static-0-2-5-585",0},
   {"IREI/static-0-2-6-443",0},
   {"IREI/static-0-2-8-440",0},
   {"IREI/static-0-2-9-129",0},
   {"IREI/static-0-3-10-593",0},
   {"IREI/static-0-3-13-630",0},
   {"IREI/static-0-3-14-637",0},
   {"IREI/static-0-3-15-637",0},
   {"IREI/static-0-4-18-638",0},
   {"IREI/static-0-4-19-638",0},
   {"IREI/static-0-4-20-639",0},
   {"IREI/static-0-4-21-639",0},
   {"IREI/static-0-4-22-640",0},
   {"IREI/static-0-4-23-640",0},
   {"IRES/static-0-1-0-138",0},
   {"IRES/static-0-1-1-140",0},
   {"IRES/static-0-1-2-142",0},
   {"IRES/static-0-1-3-345",0},
   {"IRES/static-0-1-4-347",0},
   {"IRES/static-0-1-5-408",0},
   {"IRES/static-0-1-6-410",0},
   {"IRES/static-0-1-7-564",0},
   {"IRES/static-0-1-8-566",0},
   {"IRES/static-0-2-4-133",0},
   {"IRES/static-0-2-5-585",0},
   {"IRES/static-0-2-6-443",0},
   {"IRES/static-0-2-8-440",0},
   {"IRES/static-0-2-9-129",0},
   {"IRES/static-0-3-10-593",0},
   {"IRES/static-0-3-13-630",0},
   {"IRES/static-0-3-14-637",0},
   {"IRES/static-0-3-15-637",0},
   {"IRES/static-0-4-18-638",0},
   {"IRES/static-0-4-19-638",0},
   {"IRES/static-0-4-20-639",0},
   {"IRES/static-0-4-21-639",0},
   {"IRES/static-0-4-22-640",0},
   {"IRES/static-0-4-23-640",0},
   {"IRDJ/static-1-1-0-138",0},
   {"IRDJ/static-1-1-1-140",0},
   {"IRDJ/static-1-1-2-142",0},
   {"IRDJ/static-1-1-3-345",0},
   {"IRDJ/static-1-1-4-347",0},
   {"IRDJ/static-1-1-5-408",0},
   {"IRDJ/static-1-1-6-410",0},
   {"IRDJ/static-1-1-7-564",0},
   {"IRDJ/static-1-1-8-566",0},
   {"IRDJ/static-1-2-4-133",0},
   {"IRDJ/static-1-2-5-585",0},
   {"IRDJ/static-1-2-7-147",0},
   {"IRDJ/static-1-2-8-440",0},
   {"IRDJ/static-1-2-9-129",0},
   {"IRDJ/static-1-3-11-593",0},
   {"IRDJ/static-1-3-12-628",0},
   {"IRDJ/static-1-3-14-637",0},
   {"IRDJ/static-1-3-15-637",0},
   {"IRDJ/static-1-4-18-638",0},
   {"IRDJ/static-1-4-19-638",0},
   {"IRDJ/static-1-4-20-639",0},
   {"IRDJ/static-1-4-21-639",0},
   {"IRDJ/static-1-4-22-640",0},
   {"IRDJ/static-1-4-23-640",0},
   {"IRDO/static-0-1-0-138",0},
   {"IRDO/static-0-1-1-140",0},
   {"IRDO/static-0-1-2-142",0},
   {"IRDO/static-0-1-3-345",0},
   {"IRDO/static-0-1-4-347",0},
   {"IRDO/static-0-1-5-408",0},
   {"IRDO/static-0-1-6-410",0},
   {"IRDO/static-0-1-7-564",0},
   {"IRDO/static-0-1-8-566",0},
   {"IRDO/static-0-2-4-133",0},
   {"IRDO/static-0-2-5-585",0},
   {"IRDO/static-0-2-7-147",0},
   {"IRDO/static-0-2-8-440",0},
   {"IRDO/static-0-2-9-129",0},
   {"IRDO/static-0-3-11-593",0},
   {"IRDO/static-0-3-12-628",0},
   {"IRDO/static-0-3-14-637",0},
   {"IRDO/static-0-3-15-637",0},
   {"IRDO/static-0-4-18-638",0},
   {"IRDO/static-0-4-19-638",0},
   {"IRDO/static-0-4-20-639",0},
   {"IRDO/static-0-4-21-639",0},
   {"IRDO/static-0-4-22-640",0},
   {"IRDO/static-0-4-23-640",0},
   {"IRDD/static-0-1-0-138",0},
   {"IRDD/static-0-1-1-140",0},
   {"IRDD/static-0-1-2-142",0},
   {"IRDD/static-0-1-3-345",0},
   {"IRDD/static-0-1-4-347",0},
   {"IRDD/static-0-1-5-408",0},
   {"IRDD/static-0-1-6-410",0},
   {"IRDD/static-0-1-7-564",0},
   {"IRDD/static-0-1-8-566",0},
   {"IRDD/static-0-2-4-133",0},
   {"IRDD/static-0-2-5-585",0},
   {"IRDD/static-0-2-7-147",0},
   {"IRDD/static-0-2-8-440",0},
   {"IRDD/static-0-2-9-129",0},
   {"IRDD/static-0-3-11-593",0},
   {"IRDD/static-0-3-12-628",0},
   {"IRDD/static-0-3-14-637",0},
   {"IRDD/static-0-3-15-637",0},
   {"IRDD/static-0-4-18-638",0},
   {"IRDD/static-0-4-19-638",0},
   {"IRDD/static-0-4-20-639",0},
   {"IRDD/static-0-4-21-639",0},
   {"IRDD/static-0-4-22-640",0},
   {"IRDD/static-0-4-23-640",0},
   {"IRDF/static-0-1-0-138",0},
   {"IRDF/static-0-1-1-140",0},
   {"IRDF/static-0-1-2-142",0},
   {"IRDF/static-0-1-3-345",0},
   {"IRDF/static-0-1-4-347",0},
   {"IRDF/static-0-1-5-408",0},
   {"IRDF/static-0-1-6-410",0},
   {"IRDF/static-0-1-7-564",0},
   {"IRDF/static-0-1-8-566",0},
   {"IRDF/static-0-2-4-133",0},
   {"IRDF/static-0-2-5-585",0},
   {"IRDF/static-0-2-7-147",0},
   {"IRDF/static-0-2-8-440",0},
   {"IRDF/static-0-2-9-129",0},
   {"IRDF/static-0-3-11-593",0},
   {"IRDF/static-0-3-12-628",0},
   {"IRDF/static-0-3-14-637",0},
   {"IRDF/static-0-3-15-637",0},
   {"IRDF/static-0-4-18-638",0},
   {"IRDF/static-0-4-19-638",0},
   {"IRDF/static-0-4-20-639",0},
   {"IRDF/static-0-4-21-639",0},
   {"IRDF/static-0-4-22-640",0},
   {"IRDF/static-0-4-23-640",0},
   {"IRDI/static-0-1-0-138",0},
   {"IRDI/static-0-1-1-140",0},
   {"IRDI/static-0-1-2-142",0},
   {"IRDI/static-0-1-3-345",0},
   {"IRDI/static-0-1-4-347",0},
   {"IRDI/static-0-1-5-408",0},
   {"IRDI/static-0-1-6-410",0},
   {"IRDI/static-0-1-7-564",0},
   {"IRDI/static-0-1-8-566",0},
   {"IRDI/static-0-2-4-133",0},
   {"IRDI/static-0-2-5-585",0},
   {"IRDI/static-0-2-7-147",0},
   {"IRDI/static-0-2-8-440",0},
   {"IRDI/static-0-2-9-129",0},
   {"IRDI/static-0-3-11-593",0},
   {"IRDI/static-0-3-12-628",0},
   {"IRDI/static-0-3-14-637",0},
   {"IRDI/static-0-3-15-637",0},
   {"IRDI/static-0-4-18-638",0},
   {"IRDI/static-0-4-19-638",0},
   {"IRDI/static-0-4-20-639",0},
   {"IRDI/static-0-4-21-639",0},
   {"IRDI/static-0-4-22-640",0},
   {"IRDI/static-0-4-23-640",0},
   {"IRDS/static-0-1-0-138",0},
   {"IRDS/static-0-1-1-140",0},
   {"IRDS/static-0-1-2-142",0},
   {"IRDS/static-0-1-3-345",0},
   {"IRDS/static-0-1-4-347",0},
   {"IRDS/static-0-1-5-408",0},
   {"IRDS/static-0-1-6-410",0},
   {"IRDS/static-0-1-7-564",0},
   {"IRDS/static-0-1-8-566",0},
   {"IRDS/static-0-2-4-133",0},
   {"IRDS/static-0-2-5-585",0},
   {"IRDS/static-0-2-7-147",0},
   {"IRDS/static-0-2-8-440",0},
   {"IRDS/static-0-2-9-129",0},
   {"IRDS/static-0-3-11-593",0},
   {"IRDS/static-0-3-12-628",0},
   {"IRDS/static-0-3-14-637",0},
   {"IRDS/static-0-3-15-637",0},
   {"IRDS/static-0-4-18-638",0},
   {"IRDS/static-0-4-19-638",0},
   {"IRDS/static-0-4-20-639",0},
   {"IRDS/static-0-4-21-639",0},
   {"IRDS/static-0-4-22-640",0},
   {"IRDS/static-0-4-23-640",0},
   {"IRBJ/static-0-3-4-555",4},
   {"IRAJ/static-0-3-4-555",4},
   {"IRBO/static-0-3-4-555",4},
   {"IRAO/static-0-3-4-555",4},
   {"IRBD/static-0-3-4-555",4},
   {"IRAD/static-0-3-4-555",4},
   {"IRBF/static-0-3-4-555",4},
   {"IRAF/static-0-3-4-555",4},
   {"IRBI/static-0-3-4-555",4},
   {"IRAI/static-0-3-4-555",4},
   {"IRBS/static-0-3-4-555",4},
   {"IRAS/static-0-3-4-555",4},
   {"IPGJ/static-0-1-0-138",0},
   {"IPKI/static-0-0-11-258",0},
   {"IPGE/static-10-0-11-258",0},
   {"IPKI/static-0-0-10-255",0},
   {"IPGE/static-10-0-10-255",0},
   {"IPGJ/static-0-0-11-258",0},
   {"IPGJ/static-0-0-10-255",0},
   {"IPKJ/static-0-0-11-258",0},
   {"IPKI/static-0-0-9-252",0},
   {"IPGE/static-10-0-9-252",0},
   {"IPKJ/static-0-0-10-255",0},
   {"IPKJ/static-0-0-9-252",0},
   {"IPKE/static-10-0-11-258",0},
   {"IPKE/static-10-0-10-255",0},
   {"IPGJ/static-0-0-9-252",0},
   {"IPGI/static-0-0-11-258",0},
   {"IPGI/static-0-0-10-255",0},
   {"IPKE/static-10-0-9-252",0},
   {"IPKD/static-0-0-11-258",0},
   {"IPGI/static-0-0-9-252",0},
   {"IPKF/static-0-0-11-258",0},
   {"IPGE/static-0-0-11-258",0},
   {"IPKS/static-0-0-11-258",0},
   {"IPKF/static-0-0-10-255",0},
   {"IPKD/static-0-0-10-255",0},
   {"IPKS/static-0-0-10-255",0},
   {"IPKD/static-0-0-9-252",0},
   {"IPGE/static-0-0-10-255",0},
   {"IPKF/static-0-0-9-252",0},
   {"IPGE/static-0-0-9-252",0},
   {"IPKS/static-0-0-9-252",0},
   {"IPGF/static-0-0-11-258",0},
   {"IPGD/static-0-0-11-258",0},
   {"IPKE/static-0-0-11-258",0},
   {"IPKE/static-0-0-10-255",0},
   {"IPKE/static-0-0-9-252",0},
   {"IPGS/static-0-0-11-258",0},
   {"IPGS/static-0-0-10-255",0},
   {"IPGS/static-0-0-9-252",0},
   {"IPGF/static-0-0-10-255",0},
   {"IPGF/static-0-0-9-252",0},
   {"IPGD/static-0-0-10-255",0},
   {"IPGD/static-0-0-9-252",0},
   {"IPKF/static-0-0-5-7",0},
   {"IPKF/static-0-0-4-4",0},
   {"IPKF/static-0-0-3-1",0},
   {"IPKD/static-0-0-5-7",0},
   {"IPKD/static-0-0-4-4",0},
   {"IPGS/static-0-0-5-7",0},
   {"IPGS/static-0-0-4-4",0},
   {"IPGS/static-0-0-3-1",0},
   {"IPGE/static-10-0-5-7",0},
   {"IPGE/static-10-0-4-4",0},
   {"IPGD/static-0-0-5-7",0},
   {"IPGD/static-0-0-4-4",0},
   {"IPGD/static-0-0-3-1",0},
   {"IPKS/static-0-0-5-7",0},
   {"IPKE/static-10-0-5-7",0},
   {"IPKD/static-0-0-3-1",0},
   {"IPGI/static-0-0-5-7",0},
   {"IPGI/static-0-0-4-4",0},
   {"IPGE/static-10-0-3-1",0},
   {"IPKS/static-0-0-4-4",0},
   {"IPKS/static-0-0-3-1",0},
   {"IPKE/static-10-0-4-4",0},
   {"IPKE/static-10-0-3-1",0},
   {"IPGI/static-0-0-3-1",0},
   {"IPGF/static-0-0-5-7",0},
   {"IPKI/static-0-0-5-7",0},
   {"IPKI/static-0-0-4-4",0},
   {"IPKI/static-0-0-3-1",0},
   {"IPKE/static-0-0-5-7",0},
   {"IPKE/static-0-0-4-4",0},
   {"IPKE/static-0-0-3-1",0},
   {"IPGF/static-0-0-4-4",0},
   {"IPGF/static-0-0-3-1",0},
   {"IPGE/static-0-0-5-7",0},
   {"IPGE/static-0-0-4-4",0},
   {"IPGE/static-0-0-3-1",0},
   {"IPKJ/static-0-0-5-7",0},
   {"IPKJ/static-0-0-4-4",0},
   {"IPKJ/static-0-0-3-1",0},
   {"IPGJ/static-0-0-5-7",0},
   {"IPGJ/static-0-0-4-4",0},
   {"IPGJ/static-0-0-3-1",0},
   {"IPKE/static-10-2-6-72",0},
   {"IPGE/static-10-2-6-72",0},
   {"IPKS/static-0-2-6-72",0},
   {"IPKI/static-0-2-6-72",0},
   {"IPKF/static-0-2-6-72",0},
   {"IPKE/static-0-2-6-72",0},
   {"IPKD/static-0-2-6-72",0},
   {"IPGS/static-0-2-6-72",0},
   {"IPGI/static-0-2-6-72",0},
   {"IPGF/static-0-2-6-72",0},
   {"IPGE/static-0-2-6-72",0},
   {"IPGD/static-0-2-6-72",0},
   {"IPKS/static-0-1-6-410",0},
   {"IPKS/static-0-1-5-408",0},
   {"IPKS/static-0-1-4-347",0},
   {"IPKS/static-0-1-3-345",0},
   {"IPKS/static-0-1-2-142",0},
   {"IPKS/static-0-1-1-140",0},
   {"IPKS/static-0-1-0-138",0},
   {"IPKJ/static-0-2-6-72",0},
   {"IPGJ/static-0-2-6-72",0},
   {"IPKI/static-0-1-6-410",0},
   {"IPKI/static-0-1-5-408",0},
   {"IPKI/static-0-1-4-347",0},
   {"IPKI/static-0-1-3-345",0},
   {"IPKI/static-0-1-2-142",0},
   {"IPKI/static-0-1-1-140",0},
   {"IPKI/static-0-1-0-138",0},
   {"IPKD/static-0-1-6-410",0},
   {"IPKD/static-0-1-5-408",0},
   {"IPKD/static-0-1-4-347",0},
   {"IPKD/static-0-1-3-345",0},
   {"IPKD/static-0-1-2-142",0},
   {"IPKD/static-0-1-1-140",0},
   {"IPKD/static-0-1-0-138",0},
   {"IPKF/static-0-1-6-410",0},
   {"IPKF/static-0-1-5-408",0},
   {"IPKF/static-0-1-4-347",0},
   {"IPKF/static-0-1-3-345",0},
   {"IPKF/static-0-1-2-142",0},
   {"IPKF/static-0-1-1-140",0},
   {"IPGE/static-10-1-6-410",0},
   {"IPKF/static-0-1-0-138",0},
   {"IPGS/static-0-1-6-410",0},
   {"IPGE/static-10-1-5-408",0},
   {"IPGE/static-10-1-4-347",0},
   {"IPGE/static-10-1-3-345",0},
   {"IPGS/static-0-1-5-408",0},
   {"IPGS/static-0-1-4-347",0},
   {"IPGS/static-0-1-3-345",0},
   {"IPKE/static-10-1-6-410",0},
   {"IPKE/static-10-1-5-408",0},
   {"IPGE/static-10-1-2-142",0},
   {"IPGE/static-10-1-1-140",0},
   {"IPGE/static-10-1-0-138",0},
   {"IPGS/static-0-1-2-142",0},
   {"IPGS/static-0-1-1-140",0},
   {"IPGI/static-0-1-6-410",0},
   {"IPGI/static-0-1-5-408",0},
   {"IPGI/static-0-1-4-347",0},
   {"IPKE/static-10-1-4-347",0},
   {"IPKE/static-10-1-3-345",0},
   {"IPKE/static-10-1-2-142",0},
   {"IPKE/static-10-1-1-140",0},
   {"IPGI/static-0-1-3-345",0},
   {"IPGI/static-0-1-2-142",0},
   {"IPGI/static-0-1-1-140",0},
   {"IPGF/static-0-1-6-410",0},
   {"IPKE/static-10-1-0-138",0},
   {"IPGF/static-0-1-5-408",0},
   {"IPGF/static-0-1-4-347",0},
   {"IPKE/static-0-1-6-410",0},
   {"IPKE/static-0-1-5-408",0},
   {"IPKE/static-0-1-4-347",0},
   {"IPKE/static-0-1-3-345",0},
   {"IPGF/static-0-1-3-345",0},
   {"IPGF/static-0-1-2-142",0},
   {"IPGF/static-0-1-1-140",0},
   {"IPGD/static-0-1-6-410",0},
   {"IPKE/static-0-1-2-142",0},
   {"IPGD/static-0-1-5-408",0},
   {"IPKE/static-0-1-1-140",0},
   {"IPKE/static-0-1-0-138",0},
   {"IPGD/static-0-1-4-347",0},
   {"IPGD/static-0-1-3-345",0},
   {"IPGD/static-0-1-2-142",0},
   {"IPGD/static-0-1-1-140",0},
   {"IPGE/static-0-1-6-410",0},
   {"IPGE/static-0-1-5-408",0},
   {"IPGE/static-0-1-4-347",0},
   {"IPGE/static-0-1-3-345",0},
   {"IPGE/static-0-1-2-142",0},
   {"IPGE/static-0-1-1-140",0},
   {"IPGS/static-0-1-0-138",0},
   {"IPGI/static-0-1-0-138",0},
   {"IPGF/static-0-1-0-138",0},
   {"IPGD/static-0-1-0-138",0},
   {"IPGE/static-0-1-0-138",0},
   {"IPKJ/static-0-1-6-410",0},
   {"IPKJ/static-0-1-5-408",0},
   {"IPKJ/static-0-1-4-347",0},
   {"IPKJ/static-0-1-3-345",0},
   {"IPKJ/static-0-1-2-142",0},
   {"IPKJ/static-0-1-1-140",0},
   {"IPKJ/static-0-1-0-138",0},
   {"IPGJ/static-0-1-6-410",0},
   {"IPGJ/static-0-1-5-408",0},
   {"IPGJ/static-0-1-4-347",0},
   {"IPGJ/static-0-1-3-345",0},
   {"IPGJ/static-0-1-2-142",0},
   {"IPGJ/static-0-1-1-140",0},
   {"IPKE/static-10-3-2-137",0},
   {"IPKE/static-10-3-1-133",0},
   {"IPKE/static-10-3-0-122",0},
   {"IPGE/static-10-3-2-137",0},
   {"IPGE/static-10-3-1-133",0},
   {"IPKS/static-0-3-2-137",0},
   {"IPKS/static-0-3-1-133",0},
   {"IPGE/static-10-3-0-122",0},
   {"IPKS/static-0-3-0-122",0},
   {"IPKI/static-0-3-2-137",0},
   {"IPKI/static-0-3-1-133",0},
   {"IPGS/static-0-3-2-137",0},
   {"IPGS/static-0-3-1-133",0},
   {"IPGS/static-0-3-0-122",0},
   {"IPKI/static-0-3-0-122",0},
   {"IPKF/static-0-3-2-137",0},
   {"IPKF/static-0-3-1-133",0},
   {"IPKF/static-0-3-0-122",0},
   {"IPKD/static-0-3-2-137",0},
   {"IPKD/static-0-3-1-133",0},
   {"IPKD/static-0-3-0-122",0},
   {"IPGI/static-0-3-2-137",0},
   {"IPGI/static-0-3-1-133",0},
   {"IPGI/static-0-3-0-122",0},
   {"IPGF/static-0-3-2-137",0},
   {"IPGF/static-0-3-1-133",0},
   {"IPGD/static-0-3-2-137",0},
   {"IPGD/static-0-3-1-133",0},
   {"IPGD/static-0-3-0-122",0},
   {"IPKJ/static-0-3-2-137",0},
   {"IPKJ/static-0-3-1-133",0},
   {"IPKJ/static-0-3-0-122",0},
   {"IPKE/static-0-3-2-137",0},
   {"IPKE/static-0-3-1-133",0},
   {"IPKE/static-0-3-0-122",0},
   {"IPGJ/static-0-3-2-137",0},
   {"IPGJ/static-0-3-1-133",0},
   {"IPGJ/static-0-3-0-122",0},
   {"IPGF/static-0-3-0-122",0},
   {"IPGE/static-0-3-2-137",0},
   {"IPGE/static-0-3-1-133",0},
   {"IPGE/static-0-3-0-122",0},
   {"IPKI/static-0-3-3-63",0},
   {"IPKI/static-0-3-4-23",0},
   {"IPKI/static-0-3-6-147",0},
   {"IPGI/static-0-3-6-147",0},
   {"IPKF/static-0-3-3-63",0},
   {"IPKF/static-0-3-4-23",0},
   {"IPKF/static-0-3-6-147",0},
   {"IPGI/static-0-3-3-63",0},
   {"IPGI/static-0-3-5-27",0},
   {"IPGF/static-0-3-6-147",0},
   {"IPKS/static-0-3-3-63",0},
   {"IPKS/static-0-3-4-23",0},
   {"IPKS/static-0-3-6-147",0},
   {"IPKE/static-10-3-3-63",0},
   {"IPKE/static-10-3-4-23",0},
   {"IPKE/static-10-3-6-147",0},
   {"IPKE/static-0-3-3-63",0},
   {"IPKE/static-0-3-4-23",0},
   {"IPKE/static-0-3-6-147",0},
   {"IPKD/static-0-3-3-63",0},
   {"IPKD/static-0-3-4-23",0},
   {"IPKD/static-0-3-6-147",0},
   {"IPGS/static-0-3-3-63",0},
   {"IPGS/static-0-3-5-27",0},
   {"IPGS/static-0-3-6-147",0},
   {"IPGE/static-10-3-3-63",0},
   {"IPGE/static-10-3-5-27",0},
   {"IPGE/static-10-3-6-147",0},
   {"IPGE/static-0-3-3-63",0},
   {"IPGE/static-0-3-5-27",0},
   {"IPGE/static-0-3-6-147",0},
   {"IPGD/static-0-3-3-63",0},
   {"IPGD/static-0-3-5-27",0},
   {"IPGD/static-0-3-6-147",0},
   {"IPKJ/static-0-3-3-63",0},
   {"IPKJ/static-0-3-4-23",0},
   {"IPKJ/static-0-3-6-147",0},
   {"IPGJ/static-0-3-3-63",0},
   {"IPGJ/static-0-3-5-27",0},
   {"IPGJ/static-0-3-6-147",0},
   {"IPGF/static-0-3-3-63",0},
   {"IPGF/static-0-3-5-27",0},
   {"IPKE/static-10-2-7-133",0},
   {"IPKS/static-0-2-7-133",0},
   {"IPKJ/static-0-2-7-133",0},
   {"IPKI/static-0-2-7-133",0},
   {"IPKF/static-0-2-7-133",0},
   {"IPKE/static-0-2-7-133",0},
   {"IPKD/static-0-2-7-133",0},
   {"IPGS/static-0-2-7-133",0},
   {"IPKE/static-10-2-9-236",0},
   {"IPKS/static-0-2-9-236",0},
   {"IPKJ/static-0-2-9-236",0},
   {"IPKI/static-0-2-9-236",0},
   {"IPKF/static-0-2-9-236",0},
   {"IPKE/static-0-2-9-236",0},
   {"IPKD/static-0-2-9-236",0},
   {"IPGS/static-0-2-9-236",0},
   {"IPGJ/static-0-2-9-236",0},
   {"IPGI/static-0-2-9-236",0},
   {"IPGF/static-0-2-9-236",0},
   {"IPGE/static-10-2-9-236",0},
   {"IPGE/static-0-2-9-236",0},
   {"IPGD/static-0-2-9-236",0},
   {"IPKE/static-10-2-8-147",0},
   {"IPKS/static-0-2-8-147",0},
   {"IPKJ/static-0-2-8-147",0},
   {"IPKI/static-0-2-8-147",0},
   {"IPKF/static-0-2-8-147",0},
   {"IPKE/static-0-2-8-147",0},
   {"IPKD/static-0-2-8-147",0},
   {"IPGS/static-0-2-8-147",0},
   {"IPGJ/static-0-2-8-147",0},
   {"IPGI/static-0-2-8-147",0},
   {"IPGF/static-0-2-8-147",0},
   {"IPGE/static-10-2-8-147",0},
   {"IPGE/static-0-2-8-147",0},
   {"IPGD/static-0-2-8-147",0},
   {"IPGJ/static-0-2-7-133",0},
   {"IPGI/static-0-2-7-133",0},
   {"IPGF/static-0-2-7-133",0},
   {"IPGE/static-10-2-7-133",0},
   {"IPGE/static-0-2-7-133",0},
   {"IPGD/static-0-2-7-133",0},
   {"IPKS/static-0-6-1-490",0},
   {"IPKS/static-0-6-0-490",0},
   {"IPKE/static-10-6-1-490",0},
   {"IPKE/static-10-6-0-490",0},
   {"IPGE/static-10-6-1-490",0},
   {"IPGE/static-10-6-0-490",0},
   {"IPKJ/static-0-6-1-490",0},
   {"IPKJ/static-0-6-0-490",0},
   {"IPKI/static-0-6-1-490",0},
   {"IPKI/static-0-6-0-490",0},
   {"IPKF/static-0-6-1-490",0},
   {"IPKF/static-0-6-0-490",0},
   {"IPKE/static-0-6-1-490",0},
   {"IPKE/static-0-6-0-490",0},
   {"IPKD/static-0-6-1-490",0},
   {"IPKD/static-0-6-0-490",0},
   {"IPGS/static-0-6-1-490",0},
   {"IPGS/static-0-6-0-490",0},
   {"IPGJ/static-0-6-1-490",0},
   {"IPGJ/static-0-6-0-490",0},
   {"IPGI/static-0-6-1-490",0},
   {"IPGI/static-0-6-0-490",0},
   {"IPGF/static-0-6-1-490",0},
   {"IPGF/static-0-6-0-490",0},
   {"IPGE/static-0-6-1-490",0},
   {"IPGE/static-0-6-0-490",0},
   {"IPGD/static-0-6-1-490",0},
   {"IPGD/static-0-6-0-490",0},
   {"APAE/static-5-6-0-490",0},
   {"APAE/static-5-6-1-490",0},
   {"ADAE/static-5-6-0-490",0},
   {"ADAE/static-5-6-1-490",0},
   {"APAJ/static-6-6-0-490",0},
   {"APAJ/static-6-6-1-490",0},
   {"ADAJ/static-0-6-0-490",0},
   {"ADAJ/static-0-6-1-490",0},
   {"CPUE/static-0-6-0-490",0},
   {"CPUE/static-0-6-1-490",0},
   {"CPUJ/static-0-6-0-490",0},
   {"CPUJ/static-0-6-1-490",0},
   {"CPUE/static-0-7-2-144",10},
   {"CPUE/static-0-7-3-145",5},
   {"CPUE/static-0-7-4-146",0},
   {"CPUJ/static-0-7-2-144",10},
   {"CPUJ/static-0-7-3-145",5},
   {"CPUJ/static-0-7-4-146",0},
   {"APAE/static-5-7-1-488",0},
   {"APAE/static-5-7-0-481",0},
   {"ADAE/static-5-7-1-488",0},
   {"ADAE/static-5-7-0-481",0},
   {"APAJ/static-6-7-1-488",0},
   {"APAJ/static-6-7-0-481",0},
   {"ADAJ/static-0-7-1-488",0},
   {"ADAJ/static-0-7-0-481",0},
   {"CPUE/static-0-7-1-488",0},
   {"CPUE/static-0-7-0-481",0},
   {"CPUJ/static-0-7-0-481",0},
   {"CPUJ/static-0-7-1-488",0},
   {"CPUE/static-0-6-3-492",0},
   {"CPUE/static-0-6-2-491",0},
   {"CPUJ/static-0-6-3-492",0},
   {"CPUJ/static-0-6-2-491",0},
   {"APAE/static-5-5-11-486",0},
   {"ADAE/static-5-5-11-486",0},
   {"APAJ/static-6-5-11-486",0},
   {"ADAJ/static-0-5-11-486",0},
   {"CPUE/static-0-5-12-486",0},
   {"CPUJ/static-0-5-12-486",0},
   {"CPUE/static-0-5-0-377",0},
   {"CPUJ/static-0-5-0-377",0},
   {"CPUE/static-0-5-1-378",0},
   {"CPUJ/static-0-5-1-378",0},
   {"CPUE/static-0-5-2-379",0},
   {"CPUJ/static-0-5-2-379",0},
   {"CPUE/static-0-5-8-484",0},
   {"CPUJ/static-0-5-8-484",0},
   {"CPUE/static-0-5-7-483",0},
   {"CPUJ/static-0-5-7-483",0},
   {"APAE/static-5-5-6-484",0},
   {"ADAE/static-5-5-5-483",0},
   {"APAJ/static-6-5-6-484",0},
   {"ADAJ/static-0-5-5-483",0},
   {"CPUE/static-0-5-15-487",0},
   {"CPUJ/static-0-5-15-487",0},
   {"CPUE/static-0-5-14-487",0},
   {"CPUJ/static-0-5-14-487",0},
   {"APAE/static-5-5-13-487",0},
   {"ADAE/static-5-5-13-487",0},
   {"APAJ/static-6-5-13-487",0},
   {"ADAJ/static-0-5-13-487",0},
   {"APAE/static-5-5-9-485",0},
   {"ADAE/static-5-5-9-485",0},
   {"APAJ/static-6-5-9-485",0},
   {"ADAJ/static-0-5-9-485",0},
   {"CPUE/static-0-5-10-485",0},
   {"CPUJ/static-0-5-10-485",0},
   {"APAE/static-5-4-2-479",0},
   {"ADAE/static-5-4-2-479",0},
   {"APAJ/static-6-4-2-479",0},
   {"ADAJ/static-0-4-2-479",0},
   {"CPUE/static-0-4-3-479",0},
   {"CPUJ/static-0-4-3-479",0},
   {"APAE/static-5-5-4-482",0},
   {"ADAE/static-5-5-4-482",0},
   {"APAJ/static-6-5-4-482",0},
   {"ADAJ/static-0-5-4-482",0},
   {"CPUE/static-0-5-4-482",0},
   {"CPUJ/static-0-5-4-482",0},
   {"APAE/static-5-5-3-480",0},
   {"ADAE/static-5-5-3-480",0},
   {"APAJ/static-6-5-3-480",0},
   {"ADAJ/static-0-5-3-480",0},
   {"CPUE/static-0-5-3-480",0},
   {"CPUJ/static-0-5-3-480",0},
   {"APAE/static-5-4-4-442",0},
   {"ADAE/static-5-4-4-442",0},
   {"APAJ/static-6-4-4-442",0},
   {"ADAJ/static-0-4-4-442",0},
   {"CPUE/static-0-4-4-442",0},
   {"CPUJ/static-0-4-4-442",0},
   {"CPUE/static-0-2-2-137",0},
   {"CPUJ/static-0-2-2-137",0},
   {"CPUE/static-0-2-5-447",0},
   {"CPUJ/static-0-2-5-447",0},
   {"APAE/static-5-2-5-447",0},
   {"ADAE/static-5-2-5-447",0},
   {"APAJ/static-6-2-5-447",0},
   {"ADAJ/static-0-2-5-447",0},
   {"IPGD/static-0-2-10-175",0},
   {"IPGE/static-0-2-10-175",0},
   {"IPGE/static-10-2-10-175",0},
   {"IPGF/static-0-2-10-175",0},
   {"IPGI/static-0-2-10-175",0},
   {"IPGJ/static-0-2-10-175",0},
   {"IPGS/static-0-2-10-175",0},
   {"IPKD/static-0-2-10-175",0},
   {"IPKE/static-0-2-10-175",0},
   {"IPKE/static-10-2-10-175",0},
   {"IPKF/static-0-2-10-175",0},
   {"IPKI/static-0-2-10-175",0},
   {"IPKJ/static-0-2-10-175",0},
   {"IPKS/static-0-2-10-175",0},
   {"APAE/static-5-2-0-133",0},
   {"ADAE/static-5-2-0-133",0},
   {"APAJ/static-6-2-0-133",0},
   {"ADAJ/static-0-2-0-133",0},
   {"ADAE/static-5-4-0-425",0},
   {"IPKJ/static-0-4-12-185",0},
   {"IPKD/static-0-4-12-185",0},
   {"IPKE/static-0-4-12-185",0},
   {"IPKE/static-10-4-12-185",0},
   {"IPKF/static-0-4-12-185",0},
   {"IPKI/static-0-4-12-185",0},
   {"IPKS/static-0-4-12-185",0},
   {"IPGJ/static-0-4-12-185",0},
   {"IPGD/static-0-4-12-185",0},
   {"IPGE/static-0-4-12-185",0},
   {"IPGE/static-10-4-12-185",0},
   {"IPGF/static-0-4-12-185",0},
   {"IPGI/static-0-4-12-185",0},
   {"IPGS/static-0-4-12-185",0},
   {"IPKJ/static-0-4-5-100",0},
   {"IPKJ/static-0-4-6-74",0},
   {"IPKJ/static-0-4-7-109",0},
   {"IPKD/static-0-4-5-100",0},
   {"IPKD/static-0-4-6-74",0},
   {"IPKD/static-0-4-7-109",0},
   {"IPKE/static-0-4-5-100",0},
   {"IPKE/static-0-4-6-74",0},
   {"IPKE/static-0-4-7-109",0},
   {"IPKE/static-10-4-5-100",0},
   {"IPKE/static-10-4-6-74",0},
   {"IPKE/static-10-4-7-109",0},
   {"IPKF/static-0-4-5-100",0},
   {"IPKF/static-0-4-6-74",0},
   {"IPKF/static-0-4-7-109",0},
   {"IPKI/static-0-4-5-100",0},
   {"IPKI/static-0-4-6-74",0},
   {"IPKI/static-0-4-7-109",0},
   {"IPKS/static-0-4-5-100",0},
   {"IPKS/static-0-4-6-74",0},
   {"IPKS/static-0-4-7-109",0},
   {"IPGJ/static-0-4-5-100",0},
   {"IPGJ/static-0-4-6-74",0},
   {"IPGJ/static-0-4-7-109",0},
   {"IPGD/static-0-4-5-100",0},
   {"IPGD/static-0-4-6-74",0},
   {"IPGD/static-0-4-7-109",0},
   {"IPGE/static-0-4-5-100",0},
   {"IPGE/static-0-4-6-74",0},
   {"IPGE/static-0-4-7-109",0},
   {"IPGE/static-10-4-5-100",0},
   {"IPGE/static-10-4-6-74",0},
   {"IPGE/static-10-4-7-109",0},
   {"IPGF/static-0-4-5-100",0},
   {"IPGF/static-0-4-6-74",0},
   {"IPGF/static-0-4-7-109",0},
   {"IPGI/static-0-4-5-100",0},
   {"IPGI/static-0-4-6-74",0},
   {"IPGI/static-0-4-7-109",0},
   {"IPGS/static-0-4-5-100",0},
   {"IPGS/static-0-4-6-74",0},
   {"IPGS/static-0-4-7-109",0},
   {"IPKJ/static-0-4-8-130",0},
   {"IPKD/static-0-4-8-130",0},
   {"IPKE/static-0-4-8-130",0},
   {"IPKE/static-10-4-8-130",0},
   {"IPKF/static-0-4-8-130",0},
   {"IPKI/static-0-4-8-130",0},
   {"IPKS/static-0-4-8-130",0},
   {"IPKJ/static-0-4-9-131",0},
   {"IPKD/static-0-4-9-131",0},
   {"IPKE/static-0-4-9-131",0},
   {"IPKE/static-10-4-9-131",0},
   {"IPKF/static-0-4-9-131",0},
   {"IPKI/static-0-4-9-131",0},
   {"IPKS/static-0-4-9-131",0},
   {"IPGJ/static-0-4-9-131",0},
   {"IPGD/static-0-4-9-131",0},
   {"IPGE/static-0-4-9-131",0},
   {"IPGE/static-10-4-9-131",0},
   {"IPGF/static-0-4-9-131",0},
   {"IPGI/static-0-4-9-131",0},
   {"IPGS/static-0-4-9-131",0},
   {"IPGJ/static-0-4-8-130",0},
   {"IPGD/static-0-4-8-130",0},
   {"IPGE/static-0-4-8-130",0},
   {"IPGE/static-10-4-8-130",0},
   {"IPGF/static-0-4-8-130",0},
   {"IPGI/static-0-4-8-130",0},
   {"IPGS/static-0-4-8-130",0},
   {"IPKJ/static-0-4-10-101",0},
   {"IPKD/static-0-4-10-101",0},
   {"IPKE/static-0-4-10-101",0},
   {"IPKE/static-10-4-10-101",0},
   {"IPKF/static-0-4-10-101",0},
   {"IPKI/static-0-4-10-101",0},
   {"IPKS/static-0-4-10-101",0},
   {"IPGJ/static-0-4-10-101",0},
   {"IPGD/static-0-4-10-101",0},
   {"IPGE/static-0-4-10-101",0},
   {"IPGE/static-10-4-10-101",0},
   {"IPGF/static-0-4-10-101",0},
   {"IPGI/static-0-4-10-101",0},
   {"IPGS/static-0-4-10-101",0},
   {"IPGD/static-0-5-18-146",0},
   {"IPGE/static-0-5-18-146",0},
   {"IPGE/static-10-5-18-146",0},
   {"IPGF/static-0-5-18-146",0},
   {"IPGI/static-0-5-18-146",0},
   {"IPGJ/static-0-5-18-146",0},
   {"IPGS/static-0-5-18-146",0},
   {"IPKD/static-0-5-18-146",0},
   {"IPKE/static-0-5-18-146",0},
   {"IPKE/static-10-5-18-146",0},
   {"IPKF/static-0-5-18-146",0},
   {"IPKI/static-0-5-18-146",0},
   {"IPKJ/static-0-5-18-146",0},
   {"IPKS/static-0-5-18-146",0},
   {"IPGD/static-0-5-16-144",0},
   {"IPGE/static-0-5-16-144",0},
   {"IPGE/static-10-5-16-144",0},
   {"IPGF/static-0-5-16-144",0},
   {"IPGI/static-0-5-16-144",0},
   {"IPGJ/static-0-5-16-144",0},
   {"IPGS/static-0-5-16-144",0},
   {"IPKD/static-0-5-16-144",0},
   {"IPKE/static-0-5-16-144",0},
   {"IPKE/static-10-5-16-144",0},
   {"IPKF/static-0-5-16-144",0},
   {"IPKI/static-0-5-16-144",0},
   {"IPKJ/static-0-5-16-144",0},
   {"IPKS/static-0-5-16-144",0},
   {"IPGD/static-0-5-19-150",0},
   {"IPGE/static-0-5-19-150",0},
   {"IPGE/static-10-5-19-150",0},
   {"IPGF/static-0-5-19-150",0},
   {"IPGI/static-0-5-19-150",0},
   {"IPGJ/static-0-5-19-150",0},
   {"IPGS/static-0-5-19-150",0},
   {"IPKD/static-0-5-19-150",0},
   {"IPKE/static-0-5-19-150",0},
   {"IPKE/static-10-5-19-150",0},
   {"IPKF/static-0-5-19-150",0},
   {"IPKI/static-0-5-19-150",0},
   {"IPKJ/static-0-5-19-150",0},
   {"IPKS/static-0-5-19-150",0},
   {"IPGD/static-0-5-17-145",0},
   {"IPGE/static-0-5-17-145",0},
   {"IPGE/static-10-5-17-145",0},
   {"IPGF/static-0-5-17-145",0},
   {"IPGI/static-0-5-17-145",0},
   {"IPGJ/static-0-5-17-145",0},
   {"IPGS/static-0-5-17-145",0},
   {"IPKD/static-0-5-17-145",0},
   {"IPKE/static-0-5-17-145",0},
   {"IPKE/static-10-5-17-145",0},
   {"IPKF/static-0-5-17-145",0},
   {"IPKI/static-0-5-17-145",0},
   {"IPKJ/static-0-5-17-145",0},
   {"IPKS/static-0-5-17-145",0},
   {"IPKD/static-0-5-27-382",0},
   {"IPKE/static-0-5-27-382",0},
   {"IPKE/static-10-5-27-382",0},
   {"IPKF/static-0-5-27-382",0},
   {"IPKI/static-0-5-27-382",0},
   {"IPKJ/static-0-5-27-382",0},
   {"IPKS/static-0-5-27-382",0},
   {"IPGD/static-0-5-28-383",0},
   {"IPGE/static-0-5-28-383",0},
   {"IPGE/static-10-5-28-383",0},
   {"IPGF/static-0-5-28-383",0},
   {"IPGI/static-0-5-28-383",0},
   {"IPGJ/static-0-5-28-383",0},
   {"IPGS/static-0-5-28-383",0},
   {"IPGD/static-0-5-29-384",0},
   {"IPGE/static-0-5-29-384",0},
   {"IPGE/static-10-5-29-384",0},
   {"IPGF/static-0-5-29-384",0},
   {"IPGI/static-0-5-29-384",0},
   {"IPGJ/static-0-5-29-384",0},
   {"IPGS/static-0-5-29-384",0},
   {"IPKD/static-0-5-29-384",0},
   {"IPKE/static-0-5-29-384",0},
   {"IPKE/static-10-5-29-384",0},
   {"IPKF/static-0-5-29-384",0},
   {"IPKI/static-0-5-29-384",0},
   {"IPKJ/static-0-5-29-384",0},
   {"IPKS/static-0-5-29-384",0},
   {"IPGD/static-0-5-20-245",0},
   {"IPGE/static-0-5-20-245",0},
   {"IPGE/static-10-5-20-245",0},
   {"IPGF/static-0-5-20-245",0},
   {"IPGI/static-0-5-20-245",0},
   {"IPGJ/static-0-5-20-245",0},
   {"IPGS/static-0-5-20-245",0},
   {"IPKD/static-0-5-20-245",0},
   {"IPKE/static-0-5-20-245",0},
   {"IPKE/static-10-5-20-245",0},
   {"IPKF/static-0-5-20-245",0},
   {"IPKI/static-0-5-20-245",0},
   {"IPKJ/static-0-5-20-245",0},
   {"IPKS/static-0-5-20-245",0},
   {"IPGD/static-0-5-26-380",0},
   {"IPGE/static-0-5-26-380",0},
   {"IPGE/static-10-5-26-380",0},
   {"IPGF/static-0-5-26-380",0},
   {"IPGI/static-0-5-26-380",0},
   {"IPGJ/static-0-5-26-380",0},
   {"IPGS/static-0-5-26-380",0},
   {"IPKD/static-0-5-25-381",0},
   {"IPKE/static-0-5-25-381",0},
   {"IPKE/static-10-5-25-381",0},
   {"IPKF/static-0-5-25-381",0},
   {"IPKI/static-0-5-25-381",0},
   {"IPKJ/static-0-5-25-381",0},
   {"IPKS/static-0-5-25-381",0},
   {"IPGD/static-0-4-11-143",0},
   {"IPGE/static-0-4-11-143",0},
   {"IPGE/static-10-4-11-143",0},
   {"IPGF/static-0-4-11-143",0},
   {"IPGI/static-0-4-11-143",0},
   {"IPGJ/static-0-4-11-143",0},
   {"IPGS/static-0-4-11-143",0},
   {"IPKD/static-0-4-11-143",0},
   {"IPKE/static-0-4-11-143",0},
   {"IPKE/static-10-4-11-143",0},
   {"IPKF/static-0-4-11-143",0},
   {"IPKI/static-0-4-11-143",0},
   {"IPKJ/static-0-4-11-143",0},
   {"IPKS/static-0-4-11-143",0},
   {"IPGD/static-0-5-22-249",0},
   {"IPGE/static-0-5-22-249",0},
   {"IPGE/static-10-5-22-249",0},
   {"IPGF/static-0-5-22-249",0},
   {"IPGI/static-0-5-22-249",0},
   {"IPGJ/static-0-5-22-249",0},
   {"IPGS/static-0-5-22-249",0},
   {"IPKD/static-0-5-21-249",0},
   {"IPKE/static-0-5-21-249",0},
   {"IPKE/static-10-5-21-249",0},
   {"IPKF/static-0-5-21-249",0},
   {"IPKI/static-0-5-21-249",0},
   {"IPKJ/static-0-5-21-249",0},
   {"IPKS/static-0-5-21-249",0},
   {"IPGD/static-0-5-24-250",0},
   {"IPGE/static-0-5-24-250",0},
   {"IPGE/static-10-5-24-250",0},
   {"IPGF/static-0-5-24-250",0},
   {"IPGI/static-0-5-24-250",0},
   {"IPGJ/static-0-5-24-250",0},
   {"IPGS/static-0-5-24-250",0},
   {"IPKD/static-0-5-23-250",0},
   {"IPKE/static-0-5-23-250",0},
   {"IPKE/static-10-5-23-250",0},
   {"IPKF/static-0-5-23-250",0},
   {"IPKI/static-0-5-23-250",0},
   {"IPKJ/static-0-5-23-250",0},
   {"IPKS/static-0-5-23-250",0},
   {"IPGF/static-0-5-30-483",0},
   {"IPGJ/static-0-5-30-483",0},
   {"IPKE/static-0-5-30-483",0},
   {"IPKJ/static-0-5-30-483",0},
   {"IPGE/static-0-5-30-483",0},
   {"IPGI/static-0-5-30-483",0},
   {"IPKE/static-10-5-30-483",0},
   {"IPKF/static-0-5-30-483",0},
   {"IPGE/static-0-5-31-484",0},
   {"IPGF/static-0-5-31-484",0},
   {"IPGI/static-0-5-31-484",0},
   {"IPGJ/static-0-5-31-484",0},
   {"IPKE/static-0-5-31-484",0},
   {"IPKE/static-10-5-31-484",0},
   {"IPKF/static-0-5-31-484",0},
   {"IPKJ/static-0-5-31-484",0},
   {"IPGF/static-0-5-32-487",0},
   {"IPGJ/static-0-5-32-487",0},
   {"IPKE/static-0-5-32-487",0},
   {"IPKJ/static-0-5-32-487",0},
   {"IPGE/static-10-5-30-483",0},
   {"IPGS/static-0-5-30-483",0},
   {"IPKD/static-0-5-30-483",0},
   {"IPKI/static-0-5-30-483",0},
   {"IPGE/static-10-5-31-484",0},
   {"IPGS/static-0-5-31-484",0},
   {"IPKI/static-0-5-31-484",0},
   {"IPGE/static-0-5-32-487",0},
   {"IPGI/static-0-5-32-487",0},
   {"IPKE/static-10-5-32-487",0},
   {"IPKF/static-0-5-32-487",0},
   {"IPGD/static-0-5-30-483",0},
   {"IPKS/static-0-5-30-483",0},
   {"IPGE/static-10-5-32-487",0},
   {"IPGS/static-0-5-32-487",0},
   {"IPKI/static-0-5-32-487",0},
   {"IPGD/static-0-5-31-484",0},
   {"IPGD/static-0-5-32-487",0},
   {"IPKD/static-0-5-31-484",0},
   {"IPKD/static-0-5-32-487",0},
   {"IPKS/static-0-5-31-484",0},
   {"IPKS/static-0-5-32-487",0},
   {"IPGD/static-0-7-5-243",0},
   {"IPGD/static-0-7-6-244",5},
   {"IPGE/static-0-7-5-243",0},
   {"IPGE/static-0-7-6-244",5},
   {"IPGE/static-10-7-5-243",0},
   {"IPGE/static-10-7-6-244",5},
   {"IPGF/static-0-7-5-243",0},
   {"IPGF/static-0-7-6-244",5},
   {"IPGI/static-0-7-5-243",0},
   {"IPGI/static-0-7-6-244",5},
   {"IPGJ/static-0-7-5-243",0},
   {"IPGJ/static-0-7-6-244",5},
   {"IPGS/static-0-7-5-243",0},
   {"IPGS/static-0-7-6-244",5},
   {"IPKD/static-0-7-5-243",0},
   {"IPKD/static-0-7-6-244",5},
   {"IPKE/static-0-7-5-243",0},
   {"IPKE/static-0-7-6-244",5},
   {"IPKE/static-10-7-5-243",0},
   {"IPKE/static-10-7-6-244",5},
   {"IPKF/static-0-7-5-243",0},
   {"IPKF/static-0-7-6-244",5},
   {"IPKI/static-0-7-5-243",0},
   {"IPKI/static-0-7-6-244",5},
   {"IPKJ/static-0-7-5-243",0},
   {"IPKJ/static-0-7-6-244",5},
   {"IPKS/static-0-7-5-243",0},
   {"IPKS/static-0-7-6-244",5},
   {"IPGD/static-0-7-8-381",0},
   {"IPGE/static-0-7-8-381",0},
   {"IPGE/static-10-7-8-381",0},
   {"IPGF/static-0-7-8-381",0},
   {"IPGI/static-0-7-8-381",0},
   {"IPGJ/static-0-7-8-381",0},
   {"IPGS/static-0-7-8-381",0},
   {"IPKD/static-0-7-7-380",0},
   {"IPKE/static-0-7-7-380",0},
   {"IPKE/static-10-7-7-380",0},
   {"IPKF/static-0-7-7-380",0},
   {"IPKI/static-0-7-7-380",0},
   {"IPKJ/static-0-7-7-380",0},
   {"IPKS/static-0-7-7-380",0},
   {"ADAJ/static-0-4-0-425",0},
   {"APAE/static-5-4-0-425",0},
   {"APAJ/static-6-4-0-425",0},
   {"CPUE/static-0-4-1-425",0},
   {"CPUJ/static-0-4-1-425",0},
   {"ADAE/static-5-0-0-387",0},
   {"ADAE/static-5-0-1-390",0},
   {"ADAE/static-5-0-2-393",0},
   {"ADAE/static-5-1-0-138",0},
   {"ADAE/static-5-1-1-140",0},
   {"ADAE/static-5-1-2-142",0},
   {"ADAE/static-5-1-3-345",0},
   {"ADAE/static-5-1-4-347",0},
   {"ADAE/static-5-1-5-408",0},
   {"ADAE/static-5-1-6-410",0},
   {"ADAE/static-5-2-4-440",0},
   {"ADAJ/static-0-0-0-387",0},
   {"ADAJ/static-0-0-1-390",0},
   {"ADAJ/static-0-0-2-393",0},
   {"ADAJ/static-0-1-0-138",0},
   {"ADAJ/static-0-1-1-140",0},
   {"ADAJ/static-0-1-2-142",0},
   {"ADAJ/static-0-1-3-345",0},
   {"ADAJ/static-0-1-4-347",0},
   {"ADAJ/static-0-1-5-408",0},
   {"ADAJ/static-0-1-6-410",0},
   {"ADAJ/static-0-2-4-440",0},
   {"APAE/static-5-0-0-387",0},
   {"APAE/static-5-0-1-390",0},
   {"APAE/static-5-0-2-393",0},
   {"APAE/static-5-1-0-138",0},
   {"APAE/static-5-1-1-140",0},
   {"APAE/static-5-1-2-142",0},
   {"APAE/static-5-1-3-345",0},
   {"APAE/static-5-1-4-347",0},
   {"APAE/static-5-1-5-408",0},
   {"APAE/static-5-1-6-410",0},
   {"APAE/static-5-2-4-440",0},
   {"APAJ/static-6-0-0-387",0},
   {"APAJ/static-6-0-1-390",0},
   {"APAJ/static-6-0-2-393",0},
   {"APAJ/static-6-1-0-138",0},
   {"APAJ/static-6-1-1-140",0},
   {"APAJ/static-6-1-2-142",0},
   {"APAJ/static-6-1-5-408",0},
   {"APAJ/static-6-1-6-410",0},
   {"APAJ/static-6-1-3-345",0},
   {"APAJ/static-6-1-4-347",0},
   {"APAJ/static-6-2-4-440",0},
   {"CPUE/static-0-0-0-387",0},
   {"CPUE/static-0-0-1-390",0},
   {"CPUE/static-0-0-2-393",0},
   {"CPUE/static-0-2-3-175",0},
   {"CPUE/static-0-2-1-133",0},
   {"CPUE/static-0-1-0-138",0},
   {"CPUE/static-0-1-5-408",0},
   {"CPUE/static-0-1-6-410",0},
   {"CPUE/static-0-1-1-140",0},
   {"CPUE/static-0-1-2-142",0},
   {"CPUE/static-0-1-3-345",0},
   {"CPUE/static-0-1-4-347",0},
   {"CPUJ/static-0-0-0-387",0},
   {"CPUJ/static-0-0-1-390",0},
   {"CPUJ/static-0-0-2-393",0},
   {"CPUJ/static-0-2-3-175",0},
   {"CPUJ/static-0-2-1-133",0},
   {"CPUJ/static-0-1-0-138",0},
   {"CPUJ/static-0-1-5-408",0},
   {"CPUJ/static-0-1-6-410",0},
   {"CPUJ/static-0-1-1-140",0},
   {"CPUJ/static-0-1-2-142",0},
   {"CPUJ/static-0-1-3-345",0},
   {"CPUJ/static-0-1-4-347",0},
   {"IPKD/static-0-0-6-152",0},
   {"IPKD/static-0-0-7-155",4},
   {"IPKD/static-0-0-8-158",8},
   {"IPKD/static-0-2-11-179",0},
   {"IPKD/static-0-2-12-194",0},
   {"IPKD/static-0-2-13-218",0},
   {"IPKE/static-0-0-6-152",0},
   {"IPKE/static-0-0-7-155",4},
   {"IPKE/static-0-0-8-158",8},
   {"IPKE/static-10-0-6-152",0},
   {"IPKE/static-10-0-7-155",4},
   {"IPKE/static-10-0-8-158",8},
   {"IPKE/static-0-2-11-179",0},
   {"IPKE/static-0-2-12-194",0},
   {"IPKE/static-0-2-13-218",0},
   {"IPKE/static-10-2-11-179",0},
   {"IPKE/static-10-2-12-194",0},
   {"IPKE/static-10-2-13-218",0},
   {"IPKF/static-0-0-6-152",0},
   {"IPKF/static-0-0-7-155",4},
   {"IPKF/static-0-0-8-158",8},
   {"IPKF/static-0-2-11-179",0},
   {"IPKF/static-0-2-12-194",0},
   {"IPKF/static-0-2-13-218",0},
   {"IPKI/static-0-0-6-152",0},
   {"IPKI/static-0-0-7-155",4},
   {"IPKI/static-0-0-8-158",8},
   {"IPKI/static-0-2-11-179",0},
   {"IPKI/static-0-2-13-218",0},
   {"IPKI/static-0-2-12-194",0},
   {"IPKJ/static-0-0-6-152",0},
   {"IPKJ/static-0-0-7-155",4},
   {"IPKJ/static-0-0-8-158",8},
   {"IPKJ/static-0-2-11-179",0},
   {"IPKJ/static-0-2-12-194",0},
   {"IPKJ/static-0-2-13-218",0},
   {"IPKS/static-0-0-6-152",0},
   {"IPKS/static-0-0-7-155",4},
   {"IPKS/static-0-0-8-158",8},
   {"IPKS/static-0-2-11-179",0},
   {"IPKS/static-0-2-12-194",0},
   {"IPKS/static-0-2-13-218",0},
   {"IPGD/static-0-0-6-152",0},
   {"IPGD/static-0-0-7-155",4},
   {"IPGD/static-0-0-8-158",8},
   {"IPGD/static-0-2-11-179",0},
   {"IPGD/static-0-2-12-194",0},
   {"IPGD/static-0-2-13-218",0},
   {"IPGE/static-0-0-6-152",0},
   {"IPGE/static-0-0-7-155",4},
   {"IPGE/static-0-0-8-158",8},
   {"IPGE/static-10-0-6-152",0},
   {"IPGE/static-10-0-7-155",4},
   {"IPGE/static-10-0-8-158",8},
   {"IPGE/static-0-2-11-179",0},
   {"IPGE/static-0-2-12-194",0},
   {"IPGE/static-0-2-13-218",0},
   {"IPGE/static-10-2-11-179",0},
   {"IPGE/static-10-2-12-194",0},
   {"IPGE/static-10-2-13-218",0},
   {"IPGF/static-0-0-6-152",0},
   {"IPGF/static-0-0-7-155",4},
   {"IPGF/static-0-0-8-158",8},
   {"IPGF/static-0-2-11-179",0},
   {"IPGF/static-0-2-12-194",0},
   {"IPGF/static-0-2-13-218",0},
   {"IPGI/static-0-0-6-152",0},
   {"IPGI/static-0-0-7-155",4},
   {"IPGI/static-0-0-8-158",8},
   {"IPGI/static-0-2-11-179",0},
   {"IPGI/static-0-2-13-218",0},
   {"IPGI/static-0-2-12-194",0},
   {"IPGJ/static-0-0-6-152",0},
   {"IPGJ/static-0-0-7-155",4},
   {"IPGJ/static-0-0-8-158",8},
   {"IPGJ/static-0-2-11-179",0},
   {"IPGJ/static-0-2-12-194",0},
   {"IPGJ/static-0-2-13-218",0},
   {"IPGS/static-0-0-6-152",0},
   {"IPGS/static-0-0-7-155",4},
   {"IPGS/static-0-0-8-158",8},
   {"IPGS/static-0-2-11-179",0},
   {"IPGS/static-0-2-12-194",0},
   {"IPGS/static-0-2-13-218",0},
   {"IRBD/static-0-0-0-495",0},
   {"IRBD/static-0-0-1-498",0},
   {"IRBD/static-0-0-2-501",0},
   {"IRBF/static-0-0-0-495",0},
   {"IRBF/static-0-0-1-498",0},
   {"IRBF/static-0-0-2-501",0},
   {"IRBI/static-0-0-0-495",0},
   {"IRBI/static-0-0-1-498",0},
   {"IRBI/static-0-0-2-501",0},
   {"IRBJ/static-0-0-0-495",0},
   {"IRBJ/static-0-0-1-498",0},
   {"IRBJ/static-0-0-2-501",0},
   {"IRAF/static-0-2-0-511",0},
   {"IRAJ/static-0-2-0-511",0},
   {"IRAO/static-0-2-0-511",0},
   {"IRBD/static-0-2-0-511",0},
   {"IRBF/static-0-2-0-511",0},
   {"IRBI/static-0-2-0-511",0},
   {"IRBS/static-0-2-0-511",0},
   {"IRAJ/static-0-2-1-513",0},
   {"IRAO/static-0-2-1-513",0},
   {"IRBD/static-0-2-1-513",0},
   {"IRBJ/static-0-2-1-513",0},
   {"IRAS/static-0-2-0-511",0},
   {"IRAF/static-0-2-1-513",0},
   {"IRBF/static-0-2-1-513",0},
   {"IRBI/static-0-2-1-513",0},
   {"IRAD/static-0-2-2-515",0},
   {"IRBO/static-0-2-2-515",0},
   {"IRBO/static-0-2-0-511",0},
   {"IRBS/static-0-2-1-513",0},
   {"IRAD/static-0-2-0-511",0},
   {"IRBD/static-0-2-2-515",0},
   {"IRAI/static-0-2-0-511",0},
   {"IRAS/static-0-2-1-513",0},
   {"IRAF/static-0-2-2-515",0},
   {"IRAI/static-0-2-2-515",0},
   {"IRAO/static-0-2-2-515",0},
   {"IRAS/static-0-2-2-515",0},
   {"IRBI/static-0-2-2-515",0},
   {"IRBO/static-0-2-1-513",0},
   {"IRBJ/static-0-2-2-515",0},
   {"IRAD/static-0-2-1-513",0},
   {"IRAJ/static-0-2-2-515",0},
   {"IRAI/static-0-2-1-513",0},
   {"IRBF/static-0-2-2-515",0},
   {"IRBS/static-0-2-2-515",0},
   {"IRBO/static-0-1-0-138",0},
   {"IRBO/static-0-1-1-140",0},
   {"IRBO/static-0-1-2-142",0},
   {"IRBO/static-0-1-3-345",0},
   {"IRBO/static-0-1-4-347",0},
   {"IRBO/static-0-1-5-408",0},
   {"IRBO/static-0-1-6-410",0},
   {"IRAJ/static-0-2-3-636",0},
   {"IRAJ/static-0-2-9-129",0},
   {"IRAO/static-0-2-3-636",0},
   {"IRAO/static-0-2-9-129",0},
   {"IRAD/static-0-2-3-636",0},
   {"IRAD/static-0-2-9-129",0},
   {"IRAF/static-0-2-3-636",0},
   {"IRAF/static-0-2-9-129",0},
   {"IRAI/static-0-2-3-636",0},
   {"IRAI/static-0-2-9-129",0},
   {"IRAS/static-0-2-3-636",0},
   {"IRAS/static-0-2-9-129",0},
   {"IRBO/static-0-2-3-636",0},
   {"IRBO/static-0-2-9-129",0},
   {"IRBD/static-0-2-3-636",0},
   {"IRBD/static-0-2-9-129",0},
   {"IRBF/static-0-2-3-636",0},
   {"IRBF/static-0-2-9-129",0},
   {"IRBI/static-0-2-3-636",0},
   {"IRBI/static-0-2-9-129",0},
   {"IRBS/static-0-2-3-636",0},
   {"IRBS/static-0-2-9-129",0},
   {"IRBJ/static-0-2-3-636",0},
   {"IRBJ/static-0-2-9-129",0},
   {"IRBJ/static-0-2-10-570",0},
   {"IRAJ/static-0-3-5-637",0},
   {"IRAO/static-0-3-5-637",0},
   {"IRAD/static-0-3-5-637",0},
   {"IRAF/static-0-3-5-637",0},
   {"IRAI/static-0-3-5-637",0},
   {"IRAS/static-0-3-5-637",0},
   {"IRAJ/static-0-4-0-638",0},
   {"IRAJ/static-0-4-1-639",0},
   {"IRAJ/static-0-4-2-640",0},
   {"IRAO/static-0-4-0-638",0},
   {"IRAO/static-0-4-1-639",0},
   {"IRAO/static-0-4-2-640",0},
   {"IRAD/static-0-4-0-638",0},
   {"IRAD/static-0-4-1-639",0},
   {"IRAD/static-0-4-2-640",0},
   {"IRAF/static-0-4-0-638",0},
   {"IRAF/static-0-4-1-639",0},
   {"IRAF/static-0-4-2-640",0},
   {"IRAI/static-0-4-0-638",0},
   {"IRAI/static-0-4-1-639",0},
   {"IRAI/static-0-4-2-640",0},
   {"IRAS/static-0-4-0-638",0},
   {"IRAS/static-0-4-1-639",0},
   {"IRAS/static-0-4-2-640",0},
   {"IRBJ/static-0-4-0-638",0},
   {"IRBJ/static-0-4-1-639",0},
   {"IRBJ/static-0-4-2-640",0},
   {"IRBO/static-0-4-0-638",0},
   {"IRBO/static-0-4-1-639",0},
   {"IRBO/static-0-4-2-640",0},
   {"IRBD/static-0-4-0-638",0},
   {"IRBD/static-0-4-1-639",0},
   {"IRBD/static-0-4-2-640",0},
   {"IRBF/static-0-4-0-638",0},
   {"IRBF/static-0-4-1-639",0},
   {"IRBF/static-0-4-2-640",0},
   {"IRBI/static-0-4-0-638",0},
   {"IRBI/static-0-4-1-639",0},
   {"IRBI/static-0-4-2-640",0},
   {"IRBS/static-0-4-0-638",0},
   {"IRBS/static-0-4-1-639",0},
   {"IRBS/static-0-4-2-640",0},
   {"IRBJ/static-0-5-1-571",0},
   {"IRAJ/static-0-5-1-571",0},
   {"IRBO/static-0-5-1-571",0},
   {"IRAO/static-0-5-1-571",0},
   {"IRBD/static-0-5-1-571",0},
   {"IRAD/static-0-5-1-571",0},
   {"IRBF/static-0-5-1-571",0},
   {"IRAF/static-0-5-1-571",0},
   {"IRBI/static-0-5-1-571",0},
   {"IRAI/static-0-5-1-571",0},
   {"IRBS/static-0-5-1-571",0},
   {"IRAS/static-0-5-1-571",0},
   {"IRAJ/static-0-5-0-494",0},
   {"IRAJ/static-0-4-6-646",0},
   {"IRAO/static-0-5-0-494",0},
   {"IRAO/static-0-4-6-646",0},
   {"IRAD/static-0-5-0-494",0},
   {"IRAD/static-0-4-6-646",0},
   {"IRAF/static-0-5-0-494",0},
   {"IRAF/static-0-4-6-646",0},
   {"IRAI/static-0-5-0-494",0},
   {"IRAI/static-0-4-6-646",0},
   {"IRAS/static-0-5-0-494",0},
   {"IRAS/static-0-4-6-646",0},
   {"IRBJ/static-0-5-0-494",0},
   {"IRBJ/static-0-4-5-645",0},
   {"IRAJ/static-0-4-5-645",0},
   {"IRBO/static-0-4-5-645",0},
   {"IRAO/static-0-4-5-645",0},
   {"IRBD/static-0-4-5-645",0},
   {"IRAD/static-0-4-5-645",0},
   {"IRBF/static-0-4-5-645",0},
   {"IRAF/static-0-4-5-645",0},
   {"IRBI/static-0-4-5-645",0},
   {"IRAI/static-0-4-5-645",0},
   {"IRBS/static-0-4-5-645",0},
   {"IRAS/static-0-4-5-645",0},
   {"IRBJ/static-0-4-3-643",0},
   {"IRAJ/static-0-4-4-644",0},
   {"IRBO/static-0-4-3-643",0},
   {"IRAO/static-0-4-4-644",0},
   {"IRBD/static-0-4-3-643",0},
   {"IRAD/static-0-4-4-644",0},
   {"IRBF/static-0-4-3-643",0},
   {"IRAF/static-0-4-4-644",0},
   {"IRBI/static-0-4-3-643",0},
   {"IRAI/static-0-4-4-644",0},
   {"IRBS/static-0-4-3-643",0},
   {"IRAS/static-0-4-4-644",0},
   {"IRBJ/static-0-4-6-646",0},
   {"IRBO/static-0-5-0-494",0},
   {"IRBO/static-0-4-6-646",0},
   {"IRBD/static-0-5-0-494",0},
   {"IRBD/static-0-4-6-646",0},
   {"IRBF/static-0-5-0-494",0},
   {"IRBF/static-0-4-6-646",0},
   {"IRBI/static-0-5-0-494",0},
   {"IRBI/static-0-4-6-646",0},
   {"IRBS/static-0-5-0-494",0},
   {"IRBS/static-0-4-6-646",0},
   {"IRAJ/static-0-3-0-518",0},
   {"IRAO/static-0-3-0-518",0},
   {"IRAD/static-0-3-0-518",0},
   {"IRAF/static-0-3-0-518",0},
   {"IRAI/static-0-3-0-518",0},
   {"IRAS/static-0-3-0-518",0},
   {"IRBJ/static-0-3-0-518",0},
   {"IRBO/static-0-3-0-518",0},
   {"IRBD/static-0-3-0-518",0},
   {"IRBF/static-0-3-0-518",0},
   {"IRBI/static-0-3-0-518",0},
   {"IRBS/static-0-3-0-518",0},
   {"IRBJ/static-0-3-5-637",0},
   {"IRBO/static-0-3-5-637",0},
   {"IRBD/static-0-3-5-637",0},
   {"IRBF/static-0-3-5-637",0},
   {"IRBI/static-0-3-5-637",0},
   {"IRBS/static-0-3-5-637",0},
   {"IRBJ/static-0-3-1-590",0},
   {"IRBJ/static-0-3-2-590",0},
   {"IRBJ/static-0-3-3-591",0},
   {"IRBO/static-0-3-1-590",0},
   {"IRBO/static-0-3-2-590",0},
   {"IRBO/static-0-3-3-591",0},
   {"IRBD/static-0-3-1-590",0},
   {"IRBD/static-0-3-2-590",0},
   {"IRBD/static-0-3-3-591",0},
   {"IRBF/static-0-3-1-590",0},
   {"IRBF/static-0-3-2-590",0},
   {"IRBF/static-0-3-3-591",0},
   {"IRBI/static-0-3-1-590",0},
   {"IRBI/static-0-3-2-590",0},
   {"IRBI/static-0-3-3-591",0},
   {"IRBS/static-0-3-1-590",0},
   {"IRBS/static-0-3-2-590",0},
   {"IRBS/static-0-3-3-591",0},
   {"IRAJ/static-0-3-1-590",0},
   {"IRAJ/static-0-3-2-590",0},
   {"IRAJ/static-0-3-3-591",0},
   {"IRAO/static-0-3-1-590",0},
   {"IRAO/static-0-3-2-590",0},
   {"IRAO/static-0-3-3-591",0},
   {"IRAD/static-0-3-1-590",0},
   {"IRAD/static-0-3-2-590",0},
   {"IRAD/static-0-3-3-591",0},
   {"IRAF/static-0-3-1-590",0},
   {"IRAF/static-0-3-2-590",0},
   {"IRAF/static-0-3-3-591",0},
   {"IRAI/static-0-3-1-590",0},
   {"IRAI/static-0-3-2-590",0},
   {"IRAI/static-0-3-3-591",0},
   {"IRAS/static-0-3-1-590",0},
   {"IRAS/static-0-3-2-590",0},
   {"IRAS/static-0-3-3-591",0},
   {"IRBO/static-0-2-10-570",0},
   {"IRBD/static-0-2-10-570",0},
   {"IRBF/static-0-2-10-570",0},
   {"IRBI/static-0-2-10-570",0},
   {"IRBS/static-0-2-10-570",0},
   {"IRAJ/static-0-2-10-570",0},
   {"IRAO/static-0-2-10-570",0},
   {"IRAD/static-0-2-10-570",0},
   {"IRAF/static-0-2-10-570",0},
   {"IRAI/static-0-2-10-570",0},
   {"IRAS/static-0-2-10-570",0},
   {"IRBO/static-0-1-7-564",0},
   {"IRBO/static-0-1-8-566",0},
   {"IRBD/static-0-1-0-138",0},
   {"IRBD/static-0-1-1-140",0},
   {"IRBD/static-0-1-2-142",0},
   {"IRBD/static-0-1-3-345",0},
   {"IRBD/static-0-1-4-347",0},
   {"IRBD/static-0-1-5-408",0},
   {"IRBD/static-0-1-6-410",0},
   {"IRBD/static-0-1-7-564",0},
   {"IRBD/static-0-1-8-566",0},
   {"IRBF/static-0-1-0-138",0},
   {"IRBF/static-0-1-1-140",0},
   {"IRBF/static-0-1-2-142",0},
   {"IRBF/static-0-1-3-345",0},
   {"IRBF/static-0-1-4-347",0},
   {"IRBF/static-0-1-5-408",0},
   {"IRBF/static-0-1-6-410",0},
   {"IRBF/static-0-1-7-564",0},
   {"IRBF/static-0-1-8-566",0},
   {"IRBI/static-0-1-0-138",0},
   {"IRBI/static-0-1-1-140",0},
   {"IRBI/static-0-1-2-142",0},
   {"IRBI/static-0-1-3-345",0},
   {"IRBI/static-0-1-4-347",0},
   {"IRBI/static-0-1-5-408",0},
   {"IRBI/static-0-1-6-410",0},
   {"IRBI/static-0-1-7-564",0},
   {"IRBI/static-0-1-8-566",0},
   {"IRBS/static-0-1-0-138",0},
   {"IRBS/static-0-1-1-140",0},
   {"IRBS/static-0-1-2-142",0},
   {"IRBS/static-0-1-3-345",0},
   {"IRBS/static-0-1-4-347",0},
   {"IRBS/static-0-1-5-408",0},
   {"IRBS/static-0-1-6-410",0},
   {"IRBS/static-0-1-7-564",0},
   {"IRBS/static-0-1-8-566",0},
   {"IRAO/static-0-1-0-138",0},
   {"IRAO/static-0-1-1-140",0},
   {"IRAO/static-0-1-2-142",0},
   {"IRAO/static-0-1-3-345",0},
   {"IRAO/static-0-1-4-347",0},
   {"IRAO/static-0-1-5-408",0},
   {"IRAO/static-0-1-6-410",0},
   {"IRAO/static-0-1-7-564",0},
   {"IRAO/static-0-1-8-566",0},
   {"IRAD/static-0-1-0-138",0},
   {"IRAD/static-0-1-1-140",0},
   {"IRAD/static-0-1-2-142",0},
   {"IRAD/static-0-1-3-345",0},
   {"IRAD/static-0-1-4-347",0},
   {"IRAD/static-0-1-5-408",0},
   {"IRAD/static-0-1-6-410",0},
   {"IRAD/static-0-1-7-564",0},
   {"IRAD/static-0-1-8-566",0},
   {"IRAF/static-0-1-0-138",0},
   {"IRAF/static-0-1-1-140",0},
   {"IRAF/static-0-1-2-142",0},
   {"IRAF/static-0-1-3-345",0},
   {"IRAF/static-0-1-4-347",0},
   {"IRAF/static-0-1-5-408",0},
   {"IRAF/static-0-1-6-410",0},
   {"IRAF/static-0-1-7-564",0},
   {"IRAF/static-0-1-8-566",0},
   {"IRAI/static-0-1-0-138",0},
   {"IRAI/static-0-1-1-140",0},
   {"IRAI/static-0-1-2-142",0},
   {"IRAI/static-0-1-3-345",0},
   {"IRAI/static-0-1-4-347",0},
   {"IRAI/static-0-1-5-408",0},
   {"IRAI/static-0-1-6-410",0},
   {"IRAI/static-0-1-7-564",0},
   {"IRAI/static-0-1-8-566",0},
   {"IRAS/static-0-1-0-138",0},
   {"IRAS/static-0-1-1-140",0},
   {"IRAS/static-0-1-2-142",0},
   {"IRAS/static-0-1-3-345",0},
   {"IRAS/static-0-1-4-347",0},
   {"IRAS/static-0-1-5-408",0},
   {"IRAS/static-0-1-6-410",0},
   {"IRAS/static-0-1-7-564",0},
   {"IRAS/static-0-1-8-566",0},
   {"IRBJ/static-0-1-0-138",0},
   {"IRBJ/static-0-1-1-140",0},
   {"IRBJ/static-0-1-2-142",0},
   {"IRBJ/static-0-1-3-345",0},
   {"IRBJ/static-0-1-4-347",0},
   {"IRBJ/static-0-1-5-408",0},
   {"IRBJ/static-0-1-6-410",0},
   {"IRBJ/static-0-1-7-564",0},
   {"IRBJ/static-0-1-8-566",0},
   {"IRAJ/static-0-1-0-138",0},
   {"IRAJ/static-0-1-1-140",0},
   {"IRAJ/static-0-1-2-142",0},
   {"IRAJ/static-0-1-3-345",0},
   {"IRAJ/static-0-1-4-347",0},
   {"IRAJ/static-0-1-5-408",0},
   {"IRAJ/static-0-1-6-410",0},
   {"IRAJ/static-0-1-7-564",0},
   {"IRAJ/static-0-1-8-566",0},
   {"IRBJ/static-0-2-0-511",0},
   {"IRBO/static-0-0-0-495",0},
   {"IRBO/static-0-0-1-498",0},
   {"IRBO/static-0-0-2-501",0},
   {"IRBS/static-0-0-0-495",0},
   {"IRBS/static-0-0-1-498",0},
   {"IRBS/static-0-0-2-501",0},
   {"IRAD/static-0-0-0-495",0},
   {"IRAD/static-0-0-1-498",0},
   {"IRAD/static-0-0-2-501",0},
   {"IRAF/static-0-0-0-495",0},
   {"IRAF/static-0-0-1-498",0},
   {"IRAF/static-0-0-2-501",0},
   {"IRAI/static-0-0-0-495",0},
   {"IRAI/static-0-0-1-498",0},
   {"IRAI/static-0-0-2-501",0},
   {"IRAJ/static-0-0-0-495",0},
   {"IRAJ/static-0-0-1-498",0},
   {"IRAJ/static-0-0-2-501",0},
   {"IRAO/static-0-0-0-495",0},
   {"IRAO/static-0-0-1-498",0},
   {"IRAO/static-0-0-2-501",0},
   {"IRAS/static-0-0-0-495",0},
   {"IRAS/static-0-0-1-498",0},
   {"IRAS/static-0-0-2-501",0},
   {"IRED/static-0-0-0-495",0},
   {"IRED/static-0-0-1-498",0},
   {"IRED/static-0-0-2-501",0},
   {"IREF/static-0-0-0-495",0},
   {"IREF/static-0-0-1-498",0},
   {"IREF/static-0-0-2-501",0},
   {"IREI/static-0-0-0-495",0},
   {"IREI/static-0-0-1-498",0},
   {"IREI/static-0-0-2-501",0},
   {"IREJ/static-1-0-0-495",0},
   {"IREJ/static-1-0-1-498",0},
   {"IREJ/static-1-0-2-501",0},
   {"IREO/static-0-0-0-495",0},
   {"IREO/static-0-0-1-498",0},
   {"IREO/static-0-0-2-501",0},
   {"IRES/static-0-0-0-495",0},
   {"IRES/static-0-0-1-498",0},
   {"IRES/static-0-0-2-501",0},
   {"IRDD/static-0-0-0-495",0},
   {"IRDD/static-0-0-1-498",0},
   {"IRDD/static-0-0-2-501",0},
   {"IRDF/static-0-0-0-495",0},
   {"IRDF/static-0-0-1-498",0},
   {"IRDF/static-0-0-2-501",0},
   {"IRDI/static-0-0-0-495",0},
   {"IRDI/static-0-0-1-498",0},
   {"IRDI/static-0-0-2-501",0},
   {"IRDJ/static-1-0-0-495",0},
   {"IRDJ/static-1-0-1-498",0},
   {"IRDJ/static-1-0-2-501",0},
   {"IRDO/static-0-0-0-495",0},
   {"IRDO/static-0-0-1-498",0},
   {"IRDO/static-0-0-2-501",0},
   {"IRDS/static-0-0-0-495",0},
   {"IRDS/static-0-0-1-498",0},
   {"IRDS/static-0-0-2-501",0}
  };
  string staticImagePath;
  Image staticImage;
  bool wasFloor4;
  bool FloorTrap4 {get{
   int i=species.SelectedIndex,c=terrain.SelectedIndex;
   return DsStatic&&!Five&&version>=3&&c>=0&&c<categories.Count&&categories[c]==4&&
    i>=0&&i<dex.Count&&(dex[i]==100||dex[i]==74||dex[i]==109);
  }}
  bool TowerRelease4 {get{
   int i=species.SelectedIndex,c=terrain.SelectedIndex;
   return DsStatic&&!Five&&version>=3&&c>=0&&c<categories.Count&&categories[c]==7&&
    i>=0&&i<dex.Count&&(dex[i]==243||dex[i]==244);
  }}
  int Trigger4 {get{return TowerRelease4?3:FloorTrap4?1:0;}}
  string StaticSceneKey(){
   int category=terrain.SelectedIndex,index=species.SelectedIndex;
   if(!DsStatic||category<0||category>=categories.Count||index<0||index>=templates.Count||index>=dex.Count)return null;
   return "static-"+ds.Revision+"-"+categories[category]+"-"+templates[index]+"-"+dex[index];
  }
  Image StaticSceneImage(){return LoadStaticScene(false);}
  Image LoadStaticScene(bool alternate){
   string key=StaticSceneKey();
   if(alternate&&key!=null)key+="-alternate";
   string path=key==null?null:Resource(@"assets\guides\"+code+@"\"+key+".png");
   // This upper screen shows the tower and Suicune, with no localized text.
   if(alternate&&JohtoLegend4&&data[Selected+2]==245&&!GuideImages.Exists(path))
    path=Resource(@"assets\guides\IPGJ\static-0-5-20-245-alternate.png");
   if(path!=staticImagePath){
    if(staticImage!=null){starterPicture.Image=null;staticImage.Dispose();staticImage=null;}
    staticImagePath=path;
    if(path!=null&&GuideImages.Exists(path))
     using(var source=GuideImages.Load(path)){
      // In Sinnoh the question and cursor share the top screen. In Johto
      // the machine is on that screen. BW uses the touch screen too.
      bool upper=TowerRelease4||version>=3&&version<5&&categories[terrain.SelectedIndex]==7&&EonLegend4(dex[species.SelectedIndex])||version<5&&(categories[terrain.SelectedIndex]==6&&dex[species.SelectedIndex]==490||version<=2&&SinnohRoamer4(categories[terrain.SelectedIndex],dex[species.SelectedIndex])||version==2&&EventCry4(categories[terrain.SelectedIndex],dex[species.SelectedIndex])||categories[terrain.SelectedIndex]==5&&LegendCry4(dex[species.SelectedIndex])||categories[terrain.SelectedIndex]==4&&(dex[species.SelectedIndex]==442||dex[species.SelectedIndex]==479)||categories[terrain.SelectedIndex]==0||
       categories[terrain.SelectedIndex]==2&&(dex[species.SelectedIndex]==137||dex[species.SelectedIndex]==447||version<2&&dex[species.SelectedIndex]==133));
      staticImage=upper&&source.Height*2==source.Width*3
       ?source.Clone(new Rectangle(0,0,source.Width,source.Height/2),source.PixelFormat)
       :new Bitmap(source);
     }
   }
   return staticImage;
  }
  bool Dreamyard5 {get{
   int i=species.SelectedIndex;
   return DsStatic&&Five&&version<=6&&ds.Revision==0&&i>=0&&i<dex.Count&&
    (dex[i]==511||dex[i]==513||dex[i]==515)&&StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());
  }}
  bool Pansage5 {get{return DsStatic&&code=="IRBJ"&&ds.Revision==0&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==511;}}
  bool Category5(uint category){
   int i=terrain.SelectedIndex;
   return Five&&DsStatic&&i>=0&&i<categories.Count&&categories[i]==category;
  }
  bool RouteEgg5 {get{return Category5(2)&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==(version<=6?636u:440u);}}
  bool Bridge5 {get{return Category5(2)&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==129;}}
  bool Zorua5 {get{return Category5(2)&&version<=6&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==570;}}
  bool Swords5 {get{
   int i=species.SelectedIndex;
   return version>=7&&Category5(4)&&i>=0&&i<dex.Count&&dex[i]>=638&&dex[i]<=640;
  }}
  bool CryBattle5 {get{
   int i=species.SelectedIndex;
   if(RouteBird5)return version==7;
   if(Swords5)return true;
   if(version>=7&&Category5(4)&&i>=0&&i<dex.Count&&(dex[i]>=480&&dex[i]<=482||dex[i]>=377&&dex[i]<=381||dex[i]==485||dex[i]==486||dex[i]==488||dex[i]==646||dex[i]==(version==7?644:643)))return true;
   if(Category5(3)&&i>=0&&i<dex.Count&&(dex[i]==637||version>=7&&(dex[i]==593||dex[i]==558||dex[i]==612)))return true;
   return version<=6&&i>=0&&i<dex.Count&&(Category5(3)&&dex[i]==518||
    Category5(4)&&(dex[i]>=638&&dex[i]<=640||dex[i]==645||dex[i]==646||version==5&&dex[i]==643||version==6&&dex[i]==644)||Category5(5)&&(dex[i]==494||dex[i]==571));
  }}
  bool RouteBird5 {get{
   int i=species.SelectedIndex;
   return version>=7&&Category5(3)&&i>=0&&i<dex.Count&&dex[i]==(version==7?630u:628u);
  }}
  bool Desert5 {get{
   int i=species.SelectedIndex;
   if(RouteBird5)return version==8;
   return Category5(3)&&version<=6&&i>=0&&i<dex.Count&&dex[i]==555;
  }}
  bool FieldBattle5 {get{return Mushroom5||CryBattle5||Desert5;}}
  int BattleOffset5 {get{return Desert5&&!RouteBird5?4:0;}}
  bool Mushroom5 {get{
   int i=species.SelectedIndex;
   return Category5(3)&&i>=0&&i<dex.Count&&(dex[i]==590||dex[i]==591);
  }}
  bool Fossil5 {get{return Category5(1)&&Five;}}
  bool Ferris5 {get{return version>=7&&(Category5(7)||Category5(8));}}
  uint GiftTrainer5 {get{return Ferris5?(Category5(7)?54118u:10303u):ds.Id;}}
  bool Gift5 {get{return Category5(2)||Fossil5||Ferris5;}}
  Panel gearPictures;
  void SetupGearPictures(){
   string root=@"assets\guides\"+code+@"\";
   string[] images={Resource(root+"communication.png"),Resource(root+"cgear.png")};
   if(!Array.TrueForAll(images,GuideImages.Exists))return;
   gearPictures=new Panel{Visible=false};
   Steps.Controls.Add(gearPictures);
   for(int i=0;i<2;i++){
    string caption=i==0?UI.T("1. 否","1. No"):UI.T("2. 是","2. Yes");
    if(code[3]=='J')caption+=i==0?" (いいえ)":" (はい)";
    var picture=new WaitingImage{AccessibleName=caption};
    using(var source=GuideImages.Load(images[i]))
     picture.Image=source.Clone(new Rectangle(0,0,source.Width,Math.Min(192,source.Height)),source.PixelFormat);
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
   bool show=Selected>=0&&guide.Text==GearHint5;
   if(show==gearPictures.Visible&&Steps.Visible&&(!show||!starterPicture.Visible))return;
   guide.Visible=!show;
   starterPicture.Visible=!show&&(!reverse||!Roam5&&Selected<0)&&starterPicture.Image!=null;
   gearPictures.Visible=show;
   if(show)gearPictures.BringToFront();
   LayoutSteps();
  }
  void SetupDs(){
   if(DsStatic){
    Steps.Controls.Add(starterPicture);
    starterPicture.Disposed+=(o,e)=>{
     if(staticImage!=null)staticImage.Dispose();
     if(labDoor4!=null)labDoor4.Dispose();
     if(aideRepeat4!=null)aideRepeat4.Dispose();
     if(starterGuide5!=null)starterGuide5.Dispose();
     if(pansageGuide5!=null)pansageGuide5.Dispose();
    };
   }
   if(DsStatic&&version==2){
    string field=Resource(@"assets\guides\"+code+@"\briefcase-field.png");
    if(GuideImages.Exists(field))using(var source=GuideImages.Load(field))
     labDoor4=source.Clone(new Rectangle(0,0,256,192),source.PixelFormat);
   }
   if(DsStatic&&!Five&&version>=3){
    string door=Resource(@"assets\guides\"+code+@"\lab-door-"+ds.Revision+".png");
    if(GuideImages.Exists(door))using(var source=GuideImages.Load(door))
     labDoor4=source.Clone(new Rectangle(0,0,256,192),source.PixelFormat);
    string retry=Resource(@"assets\guides\"+code+@"\static-"+ds.Revision+"-2-10-175-repeat.png");
    if(GuideImages.Exists(retry))using(var source=GuideImages.Load(retry))aideRepeat4=new Bitmap(source);
   }
   if(DsStatic&&Five){
    SetupGearPictures();
    string image=Resource(@"assets\guides\"+code+@"\starter.png");
    if(GuideImages.Exists(image)){
     using(var source=GuideImages.Load(image))starterGuide5=new Bitmap(source);
    }
    string gift=Resource(@"assets\guides\"+code+@"\pansage.png");
    if(code=="IRBJ"&&GuideImages.Exists(gift))using(var source=GuideImages.Load(gift)){
      int height=source.Height*2==source.Width*3?source.Height/2:source.Height;
      pansageGuide5=source.Clone(new Rectangle(0,0,source.Width,height),source.PixelFormat);
    }
    var help=new ToolTip{AutoPopDelay=15000};Disposed+=(o,e)=>help.Dispose();
    Action hint=()=>help.SetToolTip(first,BwStarter?
     UI.T("黑白御三家每存档一次前进 1 帧。填 0 从无需存档的结果开始。","In Black and White, each in-game save advances one PID frame. Start at 0 for no saves."):
     UI.T("从游戏的初始 PID 帧算起。要扩大范围，请增大 PID 帧数。","Relative to the initial PID frame. Increase PID count to cover more frames."));
    hint();terrain.SelectedIndexChanged+=(o,e)=>hint();
    help.SetToolTip(count,UI.T("从 PID 初始帧起检索多少帧。填 1 只查指定帧。","How many PID frames to check. Use 1 for exactly the starting advance."));
   }
   cubeParty=new TeamPanel(code){Dock=DockStyle.Bottom};
   cubeParty.encounterActions=EncounterActions;
   cubeParty.ClosePanel=()=>{cubeParty.Hide();LayoutSteps();};Steps.Controls.Add(cubeParty);
   Session=()=>ds.Child;Link=dsFollow;Team=cubeParty;
   SetTeam=visible=>{cubeParty.Visible=visible;LayoutSteps();RefreshDs();};
   game.Click+=(o,e)=>{
    if(ds.Child==null)LaunchDsPlan();
    else if(RestartAction4)RestartSelectedDs();
    else{cubeParty.Visible=!cubeParty.Visible;LayoutSteps();}
   };
   Put(Steps,dsFollow,16,166,220,30);
   Steps.ShowInTaskbar=false;
   dsFollow.CheckedChanged+=(o,e)=>previous=Rectangle.Empty;

   guide.Text=Eggs?UI.T("请停在领蛋确认前\n队伍中至少留一个空位","Wait before receiving the egg.\nKeep a party slot free."):
    DsStatic?UI.T("请停在领取或战斗前\n选好目标后点击自动确认","Wait before the gift or battle.\nSelect a target and confirm."):
    UI.T("请停在触发遇敌前\n选择按键后点击自动确认","Wait before the encounter.\nChoose the trigger and confirm.");
   direction.SelectedIndex=0;direction.Enabled=!Eggs;
   if(!Five){
    string hint=DsStatic?UI.T("按键时的帧数 = 目标帧 − 初始帧","Press at the target advance minus initial advances."):UI.T("从按键到生成相差的 RNG 帧数。按键时的帧数 = 目标帧 − 偏移值。",
     "RNG advances between input and generation. Press at the target frame minus the offset.");
    statusTip.SetToolTip(offset,hint);statusTip.SetToolTip(offsetLabel,hint);
   }
   offset.ValueChanged+=(o,e)=>RefreshDs();
   Steps.Controls.Add(parity4);
   if(DsStatic&&Five&&version<=6)SetupRoam5();
   dsTimer.Tick+=(o,e)=>PollDs();
   Disposed+=(o,e)=>dsTimer.Dispose();dsTimer.Start();dsReady=true;
  }
  void LaunchDsPlan(){
   if(reverse&&Five&&Selected>=0&&useBootResult!=null){
    useBootResult();
    if(reverse||Selected<0)return;
   }
   var child=pilot.Home.StartPlannedDs(GamePath,dsClock,dsClock.HasValue?dsButtons:0);
   if(child==null){
    status.Text=pilot.Home.DsRunning?UI.T("请先保存游戏并关闭 melonDS","Save and close melonDS first"):UI.T("启动失败，请检查游戏版本和路径","Launch failed. Check the game version and path.");
    return;
   }
   if(Five&&DsStatic&&dsClock.HasValue&&query!=null){
    expectedBoot=((ulong)query[42]<<32)|query[4];bootMatched=null;checkBootAt=DateTime.MinValue;
    status.Text="";guide.Text=GearHint5;
   }
   BindSession(child);
   if(autoLaunch4&&continue4!=null&&!continue4.Matched){
    continue4.Boot();LockDs(true);dsTimer.Interval=60;
   }
   RefreshDs();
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
  bool Starter5 {get{return Category5(0);}}
  bool BwStarter {get{return Starter5&&version<=6;}}
  bool BwChoice {get{return Starter5&&staticImage!=null&&staticImage.Height==384&&
   StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());}}
  bool LinkStarterIds(){
   // PID-first results predate the new save. Keep the selected spread and update its shiny classification.
   if(!DsStatic||query==null||query[2]!=0||order==null||
      (!Five&&(identity.HasValue||query[10]!=0||shiny.SelectedIndex!=0))||
      (identity.HasValue&&plannedTrainer!=ds.Id)||(plannedTrainer.HasValue&&plannedTrainer.Value!=ds.Id))return false;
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
   const int MenuTag=8214*8+256*192*12;
   ulong menuTicket;
   bool fast,aligned;
   DateTime deadline;
   IntPtr window;
   int lead;
   internal ContinuePlan4(uint seed,uint delay,DateTime time,DsSession session){
    Seed=seed;Delay=delay;Time=time;
    // Continue timing is measured in Delay, independently of encounter advances.
    // Continue → initial Seed. HG/SS measurements cluster at 21–23,
    // including IPGJ Rev 0 (1675 → 1697). Calibrate each session below.
    lead=session.Version<2?21:22;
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
   void SpeedIntro(DsSession session){
    if(Delay<=Current+240)return;
    if(map==null){
     try{
      using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+session.Child.Id,MemoryMappedFileRights.ReadWrite))
       map=memory.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite);
     }catch(FileNotFoundException){return;}
     if(map.Capacity<8199*8||map.ReadUInt64(8194*8)!=0x49444634){Dispose();return;}
     epoch=(uint)(map.ReadUInt64(8)>>32)&65535;
    }
    ulong header=map.ReadUInt64(8);
    if(header>>48!=0x4454||((header>>32)&65535)!=epoch)
     throw new IOException(UI.T("读档或窗口变化，已停止","State or window changed."));
    cursor=(uint)header;
    // Stop before the menu check even if the UI stops polling.
    uint stop=Math.Min(Delay-200,Math.Max(740u,waitUntil));
    // Release the skip key before the next tap even at high turbo speeds.
    if(Current<540)stop=Math.Min(stop,waitUntil>Current?waitUntil-12:Current+20);
    if(stop<=Current)return;
    map.Write(8195*8,((ulong)epoch<<48)|((ulong)(ushort)cursor<<32)|stop);
    fast=true;
   }
   public void Dispose(){
    Speed(false);
    if(map!=null){
     if(menuTicket!=0&&map.ReadUInt64(MenuTag+16)==menuTicket)map.Write(MenuTag+16,0UL);
     map.Dispose();
    }
    menuTicket=0;map=null;
   }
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
   Task<int[]> menuImage;
   bool manualMenu;
   internal void Preview(DsSession session){
    if(Sent)return;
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
   int parityRetries;
   internal void Confirm(DsSession session){
    parityRetries=0;
    Booting=manualMenu=true;flips=cancelStep=0;returning=false;menuImage=null;
    Sent=false;Result="";Stage=UI.T("正在核对「继续游戏」","Checking Continue");
    deadline=DateTime.UtcNow.AddSeconds(3);
    nextInput=DateTime.MinValue;waitUntil=0;
    CheckMenu(session);
   }
   internal void Boot(){
    parityRetries=0;manualMenu=false;menuImage=null;
    Booting=true;Sent=Matched=false;Result="";Phase=-1;flips=cancelStep=0;Current=waitUntil=0;returning=false;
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
   void Tap(DsSession session,Keys key){
    int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
    if(!PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan))throw new IOException(UI.T("按键未发送","Input failed."));
    Release(session,window,key,scan);
   }
   void AlignContinue(DsSession session,uint left,DateTime? time){
    if(!aligned&&left<=420&&left>=75&&time.HasValue){
     if(!session.Read()||session.Seed!=previous)
      throw new IOException(UI.T("菜单 Seed 已变化，已停止","Menu seed changed. Stopped."));
     double seconds=(Time-time.Value).TotalSeconds;
     if(Math.Abs(seconds)>5)throw new IOException(UI.T("启动时间不符，请重新选择时间","Launch time mismatch."));
     const int planOffset=8206*8+256*192*4;
     if(map.Capacity>=planOffset+16&&map.ReadUInt64(planOffset)==0x43544331){
      // Resolve the countdown in the emulator, away from the RTC rollover.
      uint target=(uint)(Time-new DateTime(2000,1,1)).TotalSeconds;
      map.Write(planOffset+8,((ulong)epoch<<48)|((ulong)(ushort)Delay<<32)|target);
     }else if(seconds!=0)map.Write(8197*8,((ulong)epoch<<48)|((ulong)(ushort)cursor<<32)|unchecked((uint)(int)seconds));
     aligned=true;
    }
   }
   void Navigate(DsSession session){
    if(DateTime.UtcNow<nextInput)return;
    session.Child.Refresh();window=session.Window;
    if(window==IntPtr.Zero||!session.Ram.Snapshot(session.Bytes))return;
    ReadDelay(session);
    if(Current==0)return;
    SpeedIntro(session);
    if(cancelStep!=0&&!aligned&&map!=null&&Current+240<Delay&&Current<Press)
     AlignContinue(session,Press-Current,DsTrainer.EmulatorTime(map,cursor,session.Code=="CPUJ"?Delay-5:Delay));
    if(Current<waitUntil)return;
    if(Current+30>=Delay)throw new IOException(UI.T("剩余 Delay 不足，请选择更大的 Delay","Choose a higher Delay."));
    if(cancelStep!=0){
     if(!session.SampleSeed()||session.Seed!=previous)throw new IOException(UI.T("菜单 Seed 已变化，已停止","Menu Seed changed."));
     // Allow both scroll animations to finish. Left restores button focus
     // without selecting another card or consuming the timed A.
     if(session.Version>=3&&cancelStep==1){TouchArrow(2);waitUntil=Current+80;cancelStep=2;}
     else if(session.Version>=3){Tap(session,session.Keys[5]);waitUntil=Current+30;cancelStep=0;}
     else if(cancelStep==1){Tap(session,session.Keys[0]);waitUntil=Current+145;cancelStep=2;}
     else if(cancelStep==2){Tap(session,session.Keys[1]);waitUntil=Current+150;cancelStep=3;}
     else{Tap(session,session.Keys[6]);waitUntil=Current+26;cancelStep=0;}
     return;
    }
    if(returning){
     Tap(session,session.Keys[0]);returning=false;waitUntil=Current+220;
     Stage=UI.T("正在返回继续游戏","Returning to Continue");return;
    }
    // HG/SS may already be accepting Continue on the lower screen at 500.
    if(flips==0&&Current<(session.Version>=3?470:540)){
     if(Current>=300&&!session.Read()){
      // HG/SS briefly clears the party while switching from title to menu.
      // Stop tapping through that transition and check the actual card below.
      if(session.Version>=3)return;
      throw new IOException(UI.T("未检测到已有存档，已停止","No trainer data. Stopped."));
     }
     Tap(session,session.Keys[0]);nextInput=DateTime.UtcNow.AddMilliseconds(85);
     waitUntil=Current+(session.Version>=3?44u:36u);
     Stage=UI.T("正在跳过开场","Skipping intro");return;
    }
    if(Current<(session.Version<2?560:760))return;
    CheckMenu(session);
   }
   static bool ContinueSelected(int[] pixels,bool johto=false){
    if(pixels==null||pixels.Length!=256*192)return false;
    // Diamond/Pearl. The selected save is the tall white first card.
    // New Game is a shorter grey row. Ignore the localized labels, trainer,
    // badges and changing highlight border.
    int panel=0,next=0,blue=0,ink=0;
    for(int y=0;y<192;y+=2)for(int x=0;x<256;x+=2){
     int c=pixels[y*256+x],r=(c>>16)&255,g=(c>>8)&255,b=c&255;
     if((x<16||x>=240)&&b>190&&r<155&&g<155)blue++;
     if(x<24||x>=(johto?208:232))continue;
     if(y>=8&&y<88){
      if(r>=236&&g>=236&&b>=236)panel++;
      else if(y<=22&&x<130&&r<145&&g<145&&b<145)ink++;
     }
     if(y>=104&&y<120&&r>=165&&r<=230&&g>=165&&g<=230&&b>=165&&b<=230)next++;
    }
    return johto?panel>2750&&next>425&&blue>1000&&ink>=12:
     panel>3400&&next>550&&blue>1400&&ink>=12;
   }
   static async Task<int[]> ReadContinue(DsSession session){
    if(session.Version<3)return await ReadUpper(session.Child);
    // HG/SS displays the save on the touch screen. The upper screen is black.
    var lower=new byte[UpperPixels*4];
    if(await ReadUpper(session.Child,lower)==null)return null;
    var result=new int[UpperPixels];
    Buffer.BlockCopy(lower,0,result,0,lower.Length);
    return result;
   }
   void CheckMenu(DsSession session){
    if(session.Version!=2){
     if(menuImage==null){menuImage=ReadContinue(session);Interval=16;return;}
     if(!menuImage.IsCompleted)return;
     var request=menuImage;menuImage=null;
     if(request.IsFaulted){
      throw new IOException(UI.T("无法读取上屏，已停止","Top screen unavailable."),request.Exception);
     }
     if(request.Result==null)throw new IOException(UI.T("未读到上屏，请检查模拟器版本或暂停状态","Cannot read top screen. Check emulator version and pause state."));
     if(!ContinueSelected(request.Result,session.Version>=3)){
      if(!manualMenu){
       if(flips==0&&Current<(session.Version>=3?980:800))return;
       // After B -> title -> A, the first capture can still show the fade.
       // Resample without input. Navigate also checks the remaining Delay.
       if(session.Version<2&&flips>0&&Current>=waitUntil&&Current-waitUntil<160)return;
      }
      if(session.Version>=3&&flips!=0)
       throw new IOException(UI.T("未按 A，请点上箭头返回\n按左选中「继续游戏」后重试","No A sent. Tap up, then press Left\nto focus Continue and retry."));
      throw new IOException(UI.T("请先停在「继续游戏」","Wait at Continue first."));
     }
    }
    Start(session);
#if NDS_LAB
    if(Environment.GetEnvironmentVariable("PRP_LAB_DELAY_RESAMPLE")=="1"&&parityRetries==0&&session.Version<=2){
     Phase=-1;Console.WriteLine("Testing unavailable Delay parity");
    }
#endif
    // The Continue screen may be visible before the last 12 samples settle.
    // Recheck the screen without navigating or sending input.
    if(Phase<0&&parityRetries<3&&Press>Current+60){
     parityRetries++;manualMenu=Booting=true;Interval=32;
     Stage=UI.T("正在核对「继续游戏」","Checking Continue");
     return;
    }
    parityRetries=0;manualMenu=Booting=false;Stage="";
#if NDS_LAB
    if(session.Version>=3)Console.WriteLine("Checked Johto Continue on the lower screen");
#endif
    if(session.Version>=3){
     if(Phase<0)throw new IOException(UI.T("无法确认 Delay 奇偶，已停止","Delay parity unavailable."));
     if(Phase!=(Delay&1)){
      if(Current+235>=Press)throw new IOException(UI.T("切换奇偶时间不足，未按 A\n请选更大的 Delay","No time to switch. No A sent.\nChoose a higher Delay."));
      if(flips!=0)throw new IOException(JohtoParity);
      flips++;Booting=true;
      TouchArrow(1);cancelStep=1;waitUntil=Current+80;
      Stage=UI.T("正在切换奇偶","Switching parity");
      Interval=30;deadline=DateTime.UtcNow.AddSeconds(20);
     }
     return;
    }
    if(Phase<0)throw new IOException(UI.T("无法确认 Delay 奇偶，已停止","Delay parity unavailable."));
    if(Phase!=(Delay&1)){
     if(flips>=2||Current+(session.Version==2?390:560)>=Delay)
      throw new IOException(UI.T("Delay 奇偶不符，未按 A","Delay parity mismatch. No A sent."));
     flips++;Booting=true;
     if(session.Version==2){
      Tap(session,session.Keys[7]);cancelStep=1;waitUntil=Current+25;
      Stage=UI.T("正在切换奇偶，自动取消新游戏提示","Switching parity via New Game prompt");
     }else{
      Tap(session,session.Keys[1]);returning=true;waitUntil=Current+210;
      Stage=UI.T("奇偶不符，按 B 返回标题","Switching parity via title");
     }
     Dispose();Interval=60;deadline=DateTime.UtcNow.AddSeconds(20);return;
    }
   }
   void TouchArrow(uint direction){
    if(map==null||map.Capacity<MenuTag+48||map.ReadUInt64(MenuTag+32)!=0x41525231)
     throw new IOException(JohtoParity);
    ulong head=map.ReadUInt64(8);
    if((ushort)(head>>32)!=epoch||map.ReadUInt64(MenuTag+40)!=0)
     throw new IOException(UI.T("读档或窗口变化，已停止","State or window changed."));
    map.Write(MenuTag+40,((ulong)epoch<<48)|((ulong)(uint)head<<16)|direction);
   }
   internal void Start(DsSession session){
    Dispose();Result="";Sent=aligned=false;Interval=15;
    session.Child.Refresh();window=session.Window;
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
   string JohtoParity {get{return UI.T("未按 A，点下箭头再点上箭头\n按左选中「继续游戏」后重试","No A sent. Tap down, then up.\nPress Left to focus Continue and retry.");}}
   void MarkSent(){
    Sent=true;Interval=80;deadline=DateTime.UtcNow.AddSeconds(10);
   }
   internal bool Tick(DsSession session){
    if(DateTime.UtcNow>deadline)throw new IOException(UI.T("未读到新的初始 Seed，请核对继续画面","No new seed. Check the Continue screen."));
    if(Booting){if(manualMenu)CheckMenu(session);else Navigate(session);return false;}
    if(!Sample()||session.Window!=window)throw new IOException(UI.T("读档或窗口变化，已停止","State or window changed."));
    if(menuTicket!=0){
     ulong reply=map.ReadUInt64(MenuTag+24);
     if((reply&~1UL)!=menuTicket){
      if(Current>Press+3||DateTime.UtcNow>deadline)throw new IOException(UI.T("未能核对按键，请读档","Input unverified. Reload the state."));
      return false;
     }
     menuTicket=0;
     if((reply&1)==0)throw new IOException(UI.T("状态已变，未按键","State changed. Input cancelled."));
#if NDS_LAB
     // The native reply can arrive after this tick's initial sample.
     if(Current<Press&&(!Sample()||session.Window!=window))throw new IOException("Lost Continue sample");
     Console.WriteLine("Native Continue A at Delay {0}, observed {1}",Press,Current);
#endif
     MarkSent();
    }
    if(Sent){
     ulong actual;int advances;
     if(!session.Ram.Snapshot(session.Bytes)||!session.Reader.InitialSeed(session.Bytes,out actual,out advances)||actual==previous)return false;
     // Reconstruct the nearest Delay including year carry and check the full seed.
     long hit=Delay+(short)((long)(actual&65535)-Delay-Time.Year+2000);
     Matched=actual==Seed&&hit==Delay;
     Result=(Matched?UI.T("已命中 ","Matched "):UI.T("未命中 ","Missed "))+actual.ToString("X8")+"   Delay "+hit;
     if(!Matched){
      long diff=hit-Delay;
      if(diff==0)Result+=UI.T("\nDelay 一致，时间不符。请按计划重启","\nDelay matched. Time differs. Restart.");
      else if(Math.Abs(diff)==1)Result+=session.Code.StartsWith("IP")
       ?UI.T("\n读档后点菜单下箭头，再点上箭头","\nReload. Tap down, then up.")
       :UI.T("\n请读回继续游戏画面，再点自动确认","\nReload Continue and confirm again.");
      else if(diff!=0&&Math.Abs(diff)<90&&lead+diff>=0)lead+=(int)diff;
     }
     return true;
    }
    bool native=Press<=65535&&map.Capacity>=MenuTag+32&&map.ReadUInt64(MenuTag)==0x41444c31;
    if(!native&&Current<Press&&Press-Current<=3){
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
    AlignContinue(session,left,time);
    if(left>(native?10u:0u))return false;
    Phase=StablePhase(map,cursor);
    if(Phase!=(Delay&1))throw new IOException(session.Version>=3?JohtoParity:UI.T("Delay 奇偶不符，未按 A","Delay parity mismatch. No A sent."));
    // A new RTC edge can arrive between reading the cursor and projecting
    // the target second. Retry only while the native input is still unarmed.
    if(native&&left>4&&!time.HasValue)return false;
#if NDS_LAB
    if(time!=Time)Console.WriteLine("RTC at Delay {0}: predicted {1:O}, expected {2:O}",Current,time,Time);
#endif
    if(time!=Time||!session.SampleSeed()||session.Seed!=previous)
     throw new IOException(UI.T("时间或菜单 Seed 变化，未按 A","Time or menu seed changed. No A sent."));
    if(!Sample())throw new IOException(UI.T("Delay 同步中断","Delay sync lost."));
    if(Current>Press||!native&&Current!=Press)
     throw new IOException(UI.T("已错过按 A 的 Delay，请读档","Missed A. Reload the state."));
    if(native){
     // The emulator rechecks the history epoch, Delay, parity, Seed and
     // physical input on the exact frame. Never replay a missed request.
     bool original=(session.Code=="ADAJ"||session.Code=="APAJ")&&(session.Bytes[0x3ffe6c]&15)==12;
     int at=session.Reader.SeedAddress(original);
     if(at<=0||at>0x3ffffc||map.ReadUInt64(MenuTag+16)!=0)
      throw new IOException(UI.T("按键未发送","Input failed."));
     menuTicket=((ulong)epoch<<48)|((ulong)(ushort)cursor<<32)|((ulong)Press<<16)|2;
     map.Write(MenuTag+24,0UL);
     map.Write(MenuTag+8,((ulong)(Delay&1)<<63)|((ulong)(uint)at<<32)|(uint)previous);
     map.Write(MenuTag+16,menuTicket);
     Interval=10;deadline=DateTime.UtcNow.AddSeconds(2);
     return false;
    }
    Keys key=session.Keys[0];int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
    if(!PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan))throw new IOException(UI.T("按键未发送","Input failed."));
    Release(session,window,key,scan);
    MarkSent();
    return false;
   }
   static async void Release(DsSession session,IntPtr handle,Keys key,int scan){
    var child=session.Child;
    await Task.Delay(55);
    if(child==null||child!=session.Child||child.HasExited||session.Window!=handle)return;
    PostMessage(handle,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
  }
  readonly Label parity4=new Label{TextAlign=ContentAlignment.MiddleCenter,Visible=false};
  bool autoLaunch4;
  readonly Button staticTime4=new Button();
  bool StevenGift4 {get{return DsStatic&&!Five&&!reverse&&version>=3&&query!=null&&query[2]==0&&query[3]>=9&&query[3]<=11;}}
  bool OakGift4 {get{return DsStatic&&!Five&&!reverse&&version>=3&&query!=null&&query[2]==0&&query[3]>=3&&query[3]<=5;}}
  bool StarterScene4 {get{return !OakGift4&&!StevenGift4&&DsStatic&&!Five&&!reverse&&query!=null&&query[2]==0&&Selected>=0
   &&StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());}}
  bool DpChoice4 {get{return version<=2&&StarterScene4;}}
  bool Machine4 {get{return version>=3&&StarterScene4;}}
  bool SinjohGift4 {get{return version>=3&&version<5&&query!=null&&query[2]==5&&Selected>=0&&
   (query[3]==30&&data[Selected+2]==483||query[3]==31&&data[Selected+2]==484||query[3]==32&&data[Selected+2]==487);}}
  bool GiftScene4 {get{return DsStatic&&!Five&&!reverse&&query!=null&&(SinjohGift4||OakGift4||StevenGift4||query[2]==1||query[2]==2||query[2]==6&&query[3]<=1||version>=3&&query[2]==3&&query[3]<=6)&&Selected>=0
   &&StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());}}
  static bool SinnohRoamer4(uint category,uint id){return category==7&&(id==481||id==488||id>=144&&id<=146);}
  bool VermilionRelease4 {get{return DsStatic&&!Five&&version>=3&&query!=null&&query[2]==7&&Selected>=0&&EonLegend4(data[Selected+2]);}}
  bool SinnohRelease4 {get{return CryBattle4&&version<=2&&query[2]==7;}}
  bool BirdRelease4 {get{return SinnohRelease4&&data[Selected+2]>=144&&data[Selected+2]<=146;}}
  string ReleaseRecord4 {get{return version>=3?ds.Reader.JohtoRoamer(ds.Bytes,data[Selected+2]):ds.Reader.SinnohRoamer(ds.Bytes,data[Selected+2]);}}
  bool RoamerRelease4 {get{return CryBattle4&&query[2]==7;}}
  bool ReleaseUnavailable4 {get{return RoamerRelease4&&ReleaseRecord4!="-";}}
  static bool EventCry4(uint category,uint id){return category==6&&(id==491||id==492);}
  static bool LegendCry4(uint id){return (id>=377&&id<=379)||JohtoTowerOrIsland4(id)||EonLegend4(id)||id==480||id==482||id==483||id==484||id==485||id==486||id==487;}
  bool SurfBattle4 {get{return CryBattle4&&(data[Selected+2]==130||data[Selected+2]==131);}}
  static bool EonLegend4(uint id){return id==380||id==381;}
  static bool JohtoTowerOrIsland4(uint id){return id==249||id==250||id>=382&&id<=384;}
  bool JohtoLegend4 {get{return version>=3&&version<5&&query!=null&&query[2]==5&&Selected>=0
   &&(query[3]==16&&data[Selected+2]==144||query[3]==17&&data[Selected+2]==145||query[3]==18&&data[Selected+2]==146||query[3]==19&&data[Selected+2]==150||query[3]==20&&data[Selected+2]==245);}}
  bool CryBattle4 {get{return DsStatic&&!Five&&!reverse&&query!=null&&Selected>=0
   &&(version>=3?TowerRelease4||VermilionRelease4||JohtoLegend4||query[2]==5&&(JohtoTowerOrIsland4(data[Selected+2])||EonLegend4(data[Selected+2]))||query[2]==4&&(data[Selected+2]==143||data[Selected+2]==185||data[Selected+2]==101||data[Selected+2]==130||data[Selected+2]==131||FloorTrap4):query[2]==4&&(data[Selected+2]==425||data[Selected+2]==479||data[Selected+2]==442)||SinnohRoamer4(query[2],data[Selected+2])||version==2&&EventCry4(query[2],data[Selected+2])||query[2]==5&&LegendCry4(data[Selected+2]))
   &&StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());}}
  bool GiftPrompt5 {get{return Gift5&&staticImage!=null&&StaticOffsets.ContainsKey(code+"/"+StaticSceneKey());}}
  bool BengaGift5 {get{return version>=7&&Category5(2)&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==(version==7?443u:147u);}}
  bool OfficeGift5 {get{return BengaGift5||version>=7&&Category5(2)&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&(dex[species.SelectedIndex]==133||dex[species.SelectedIndex]==585);}}
  bool CheckScreen {get{return StarterScene4||GiftScene4||CryBattle4||BwChoice||GiftPrompt5;}}
  bool Primo4 {get{return GiftScene4&&version>=3&&query[2]==2&&query[3]>=11&&query[3]<=13;}}
  bool Aide4 {get{return GiftScene4&&version>=3&&query[2]==2&&query[3]==10&&data[Selected+2]==175;}}
  bool JohtoNpcGift4 {get{return GiftScene4&&version>=3&&(OakGift4||StevenGift4||query[2]==2&&(query[3]==6&&data[Selected+2]==72||query[3]==8&&data[Selected+2]==147||query[3]==9&&data[Selected+2]==236));}}
  bool Bill4 {get{return GiftScene4&&version>=3&&query[2]==2&&query[3]==7&&data[Selected+2]==133;}}
  bool GameCorner4 {get{return GiftScene4&&query[2]==3;}}
  string GiftGuide4 {get{return SinjohGift4?
    UI.T("选好目标后等动画结束\n停在图中这句话\n先即时存档","Choose your target.\nAfter the animation,\nsave a state here."):StevenGift4?
    UI.T("选好石头后停在图中\n核对宝可梦名称\n先即时存档","Choose a stone.\nCheck the name.\nSave a state here."):OakGift4?
    UI.T("选球后选「是」\n停在图中这句话\n先即时存档","Choose a ball,\nthen Yes. Save a\nstate on this line."):JohtoNpcGift4&&data[Selected+2]==72?
    UI.T("队伍只留一只\n电脑里不能有宝可梦\n图示处先即时存档","One in party.\nEmpty all Boxes.\nSave state here."):GameCorner4?
    UI.T("选好宝可梦和「是」\n停在图中这句话\n先即时存档","Choose a prize,\nthen Yes. Save a\nstate on this line."):Bill4?
    UI.T("先选「是」\n停在图中最后一句\n先即时存档","Choose Yes first.\nStop at this line.\nSave a state."):data[Selected+2]==490?
    UI.T("收到蛋后再按 A\n停在告别语\n先即时存档","After the egg text,\nstop at goodbye.\nSave a state."):data[Selected+2]==440||Aide4?
    UI.T("先即时存档\n光标停在「是」\n点击自动确认","Save a state first.\nHighlight Yes.\nClick Auto confirm."):UI.T("先即时存档\n停在图中最后一句\n点击自动确认","Save a state first.\nStay on this line.\nClick Auto confirm.");}}
  void UpdateChoice4(){
   if(!DsStatic||Five)return;
   bool planned=continue4!=null&&!continue4.Matched;
   bool show=!planned&&(!reverse||!Roam5&&Selected<0)&&starterPicture.Image!=null;
   if(starterPicture.Visible!=show){starterPicture.Visible=show;LayoutSteps();}
   if(!planned&&DpChoice4)guide.Text=version==2?
    UI.T("面向行李箱\n到目标帧自动开箱\n请自行选球","Face the case.\nAuto-open at target.\nPick a ball yourself."):
    UI.T("选球后停在确认画面\n先即时存档\n到目标帧再自动确认","Choose a ball.\nStay on Yes.\nSave a state.\nConfirm at target.");
   if(!planned&&Machine4)guide.Text=UI.T("面对机器，先即时存档\n自动确认只打开机器\n请自行选球","Face the machine.\nSave a state first.\nAuto confirm opens\nthe machine only.");
   if(!planned&&GiftScene4)guide.Text=GiftGuide4;
   if(!planned&&CryBattle4)guide.Text=CryGuide4;
  }
  static string CheckRuins4(int map,uint id,int state){
   if(map<587||map>592)return null;
   if((map&1)!=0)return UI.T("这里没有圆点\n请带活动赠送的\n雷吉奇卡斯再进","No dots here.\nReturn with event\nRegigigas.");
   if(map!=588+2*(379-id))return UI.T("遗迹与目标不符\n请核对宝可梦","Wrong ruins.\nCheck your target.");
   if(state==0x122)return UI.T("已经捕获\n请核对存档","Already caught.\nCheck your save.");
   if(state==0x118)return UI.T("本次挑战已结束\n离开遗迹再进入","Battle ended.\nExit and re-enter.");
   if(state>=0&&state<0x104)return UI.T("踩完七个圆点\n等提示出现后\n再去调查雕像","Step on all 7 dots.\nWait for the text.\nCheck the statue.");
   return null;
  }
  string BattleWarning4(){
   if(version!=2||!CryBattle4)return null;
   uint id=data[Selected+2];
   int map=ds.Reader.PlatinumMap(ds.Bytes);
   if(id>=377&&id<=379)return CheckRuins4(map,id,ds.Reader.PlatinumRuinsState(ds.Bytes,map));
   if(id!=483&&id!=484)return null;
   return CheckRift4(map,id,ds.Reader.PlatinumRiftUsed(ds.Bytes,map));
  }
  static string CheckRift4(int map,uint id,bool used){
   if(used&&map==584&&id==484)return UI.T("蓝色裂缝已结束\n返回山洞再出来","Blue rift used.\nRe-enter via cave.");
   if(used)return UI.T("此处已无法挑战\n请核对存档","Rift already used.\nCheck your save.");
   if(map==220||map==221)return UI.T("这里没有裂缝\n请核对剧情和宝珠","No rift here.\nCheck story and orb.");
   if(map==584&&id==484)return UI.T("当前是蓝色裂缝\n目标在粉色裂缝","Blue rift here.\nFind the pink rift.");
   if(map==585&&id==483)return UI.T("当前是粉色裂缝\n目标在蓝色裂缝","Pink rift here.\nFind the blue rift.");
   return null;
  }
  static int MissingTitan4(string[] members,int count){
   if(count<1||count>6||members==null||members.Length<2+count)return 0;
   int present=0;
   for(int i=2;i<2+count;i++){
    // A partial party read cannot establish that a species is missing.
    string member=members[i];
    if(String.IsNullOrEmpty(member)||member=="-")return 0;
    if(member.StartsWith("377 ",StringComparison.Ordinal))present|=1;
    if(member.StartsWith("378 ",StringComparison.Ordinal))present|=2;
    if(member.StartsWith("379 ",StringComparison.Ordinal))present|=4;
   }
   return (present&1)==0?377:(present&2)==0?378:(present&4)==0?379:0;
  }
  string CryGuide4 {get{
   if(data[Selected+2]==131)return UI.T("星期五冲浪接近\n先即时存档\n正对拉普拉斯","Surf on Friday.\nSave a state first.\nFace Lapras.");
   if(data[Selected+2]==130)return UI.T("冲浪时正对暴鲤龙\n先即时存档\n按 A 进入战斗","Face Gyarados.\nSave a state first.\nA starts the battle.");
   if(JohtoLegend4)return UI.T("站在目标正下方\n面朝上，先即时存档\n按 A 直接进入战斗","Stand below it.\nFace up and save.\nA starts the battle.");
   if(data[Selected+2]==101)return UI.T("站在左列任一只左侧\n面朝右，先即时存档\n按 A 直接进入战斗","Stand left of one.\nFace right and save.\nA starts the battle.");
   if(VermilionRelease4)return UI.T("大吾展示图片时\n停在图中文字页\n先即时存档","When Steven shows it,\nstop at this line.\nSave a state.");
   if(TowerRelease4)return UI.T("按图站好，面朝左\n先即时存档\n自动确认向左一步","Face left as shown.\nSave a state first.\nAuto steps left.");
   if(FloorTrap4)return UI.T("按图站好，面朝上\n先即时存档\n自动确认向上一步","Face up as shown.\nSave a state first.\nAuto steps up.");
   if(data[Selected+2]==143)return UI.T("播放宝可梦之笛\n停在图中最后一句\n先即时存档","Play the Poké Flute.\nStop at this line.\nSave a state.");
   if(data[Selected+2]==185)return UI.T("浇水后继续对话\n停在图中最后一句\n先即时存档","Water the tree.\nStop at this line.\nSave a state.");
   if(data[Selected+2]==486&&ds!=null){
    int missing=MissingTitan4(ds.Members,ds.Reader.PartyCount4(ds.Bytes));
    if(missing!=0)return UI.T("首次唤醒需带齐\n队伍缺少\n","First encounter:\nMissing from party\n")+names[missing-1];
   }
   return data[Selected+2]==479?UI.T("夜间调查电视\n选「是」后停在\n敲电视的文字页\n先即时存档","At night, check TV.\nChoose Yes. Stop at\n“thumped the TV set!”\nSave a state."):
    BirdRelease4?UI.T("首次领取道具后\n停在图中文字页\n先即时存档","After the gift,\nstop at this line.\nSave a state."):
    data[Selected+2]==481?UI.T("调查消耗 4 帧\n停在叫声文字页\n先即时存档","Allow 4 advances.\nStop at the cry.\nSave a state."):
    data[Selected+2]==488?UI.T("调查消耗 4 帧\n停在立绘画面\n先即时存档","Allow 4 advances.\nStop at the portrait.\nSave a state."):
    data[Selected+2]==491?UI.T("调查前过帧\n停在两行省略号\n先即时存档","Advance first.\nWait for two lines of dots.\nSave a state."):
    data[Selected+2]==486?UI.T("调查前过帧\n省略号后等叫声\n先即时存档","Advance first.\nWait past the dots.\nSave at the cry."):
    version==2&&data[Selected+2]>=377&&data[Selected+2]<=379?UI.T("踩完七个圆点\n调查雕像等叫声\n先即时存档","Step on all 7 dots.\nCheck the statue.\nSave at the cry."):
    version==2&&(data[Selected+2]==483||data[Selected+2]==484)?UI.T("调查前过帧\n选「是」等叫声\n先即时存档","Advance first.\nYes, then wait for\nthe cry. Save a state."):
    version<2&&(data[Selected+2]==483||data[Selected+2]==484)?UI.T("靠近前过帧\n停在叫声对话\n先即时存档","Advance first.\nStop at the cry.\nSave a state."):
    data[Selected+2]==492||LegendCry4(data[Selected+2])?UI.T("对话前过帧\n等叫声结束\n先即时存档","Advance first.\nWait for the cry.\nSave a state."):
    data[Selected+2]==442?UI.T("调查前过帧\n等叫声结束\n先即时存档","Advance before\nexamining the tower.\nSave after the cry."):UI.T("周五在发电厂外\n对话前过帧\n等叫声结束\n先即时存档","Friday, outside\nValley Windworks.\nAdvance first.\nSave after the cry.");}}
  ContinuePlan4 continue4;
  bool continuePickup4;
  string priorGuide4,priorTarget4;
  void ClearContinue4(){
   casePlan4=null;caseOpened4=false;
   if(continue4==null)return;
   doorPlan4=null;doorFailed4=false;continue4.Dispose();continue4=null;dsClock=null;
   if(!IsDisposed&&!Steps.IsDisposed){SetContinueControls4(false);status.Text="";}
  }
  void SetContinueControls4(bool active){
   foreach(Control c in new Control[]{direction,buttonLabel,offset,offsetLabel})c.Visible=!active;
   parity4.Visible=active;
   if(!active&&priorGuide4!=null){guide.Text=priorGuide4;if(Selected<0)target.Text=priorTarget4;}
   UpdateChoice4();
   LayoutSteps();
  }
  void PlanContinue4(uint seed4,DateTime time,uint delay,bool pickup4=false){
   if(Five||Working||DsTrainer.Seed(time,delay)!=seed4)return;
   ClearContinue4();
   continuePickup4=pickup4;
   continue4=new ContinuePlan4(seed4,delay,time,ds);
   priorGuide4=guide.Text;priorTarget4=target.Text;status.Text="";
   dsClock=time.AddSeconds(-Math.Ceiling(delay/59.8261));
   SetContinueControls4(true);RefreshDs();
  }
  static bool TvDaytime4(int hour){return hour>=4&&hour<20;}
  void ShowContinue4(){
   var p=continue4;
   bool opened=ds.Child!=null;
   rail.Index=p.Sent?2:opened?1:0;
   if(Selected<0)target.Text=UI.T("继续游戏","Continue")+"    Seed  "+p.Seed.ToString("X8");
   bool odd=(p.Delay&1)!=0;
   bool mismatch=p.Phase>=0&&p.Phase!=(p.Delay&1);
   parity4.Text=UI.T("目标 ","Target ")+(odd?UI.T("奇","Odd"):UI.T("偶","Even"))+"    "+
    (p.Phase<0?UI.T("等待检测","Checking"):UI.T("预计 ","Expected ")+(p.Phase==1?UI.T("奇","Odd"):UI.T("偶","Even"))+
     (mismatch?UI.T("   奇偶不符","   Mismatch"):UI.T("   一致","   Match")));
   parity4.BackColor=mismatch?Color.MistyRose:p.Phase<0?Color.AliceBlue:Color.Honeydew;
   parity4.ForeColor=mismatch?Color.Firebrick:p.Phase<0?Color.MidnightBlue:Color.DarkGreen;
   guide.Text=p.Sent&&!Working?UI.T("可读回「继续游戏」的即时存档\n或按计划重启","Reload a state at Continue\nor restart as planned."):
    p.Sent?UI.T("已按 A，核对初始 Seed 和 Delay","Checking initial Seed and Delay"):
    !Working&&CryBattle4&&data[Selected+2]==479&&TvDaytime4(p.Time.Hour)?
     UI.T("电视只在 20:00 至次日 03:59 触发\n请换夜间目标，或等到晚上再调查","TV event only from 20:00 to 03:59.\nChoose a night target or wait until night."):
    !opened||Working?UI.T("自动进入「继续游戏」并核对奇偶\n运行期间请勿操作模拟器","Auto Continue and parity check.\nLeave the emulator controls idle."):
    UI.T("停在「继续游戏」，先即时存档\n点击自动确认，等待按 A","Save a state at Continue.\nClick Auto confirm to time A.");
   live.Text=UI.T("目标时间  ","Target  ")+p.Time.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+
    (Selected<0?"":"Seed  "+p.Seed.ToString("X8")+"    ")+UI.T("目标 Delay  ","Target Delay  ")+p.Delay+
    (opened?UI.T("\n当前 Delay  ","\nCurrent Delay  ")+p.Current:"");
   read.Enabled=false;run.Enabled=opened&&(Working||p.Current>0&&ds.Ready);
   run.Text=Working?UI.T("停止","Stop"):UI.T("自动确认","Auto confirm");
   waitingForExit=!opened&&pilot.Home.DsRunning;
   game.Enabled=!waitingForExit;
   if(!opened){
    run.Enabled=!waitingForExit;
    run.Text=UI.T("一键启动","Auto start");
   }
   game.Text=RestartAction4?UI.T("按计划重启","Restart"):!opened?UI.T("仅启动","Start only"):cubeParty.Visible?UI.T("收起面板","Hide panel"):UI.T("显示面板","Show panel");
   status.Text=!opened?(waitingForExit?UI.T("请先保存游戏并关闭 melonDS","Save and close melonDS first"):UI.T("模拟启动  ","Launch  ")+dsClock.Value.ToString("HH:mm:ss")):
    Working?p.Booting?p.Stage:(p.Sent?UI.T("已按 A，正在核对初始 Seed","Checking initial seed"):"A   Delay "+p.Press):
    String.IsNullOrEmpty(p.Result)?RestartWarning:p.Result;
  }
  void FinishContinue4(string message){
   continue4.Dispose();continue4.Booting=false;continue4.Result=message;
   if(continue4.Matched){
    SetContinueControls4(false);ds.Read();rail.Index=2;
    if(PlatinumCase4){casePlan4=continue4;caseOpened4=false;}
    if(Machine4&&data[Selected]>(uint)offset.Value){
     doorPlan4=continue4;doorUntil4=DateTime.UtcNow.AddSeconds(20);
    }
   }
   LockDs(false);status.Text=message;
  }
  bool restarting5,retry5;
  string RestartWarning {get{return UI.T("重启会丢失未保存的进度","Restart discards unsaved progress.");}}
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
  bool retryField4,doorFailed4;
  bool RestartAction4 {get{return !Five&&!Working&&ds.Child!=null&&continue4!=null&&(!continue4.Matched||retryField4||doorFailed4)&&dsClock.HasValue;}}
  async void RestartSelectedDs(){
   if(restarting5||!(RestartAction4||RestartAction5))return;
   if(Five&&reverse){useBootResult();if(reverse||!dsClock.HasValue||Selected<0)return;}
   var child=ds.Child;
   if(!pilot.Home.CanRestartDs(child,GamePath)){
    status.Text=UI.T("游戏已变化或 ROM 不可用，未重启","Game changed or ROM missing. Restart cancelled.");return;
   }
   restarting5=true;Working=true;Enabled=false;Steps.Enabled=false;
   status.Text=UI.T("正在重启","Restarting");
   try{
    child.Refresh();
    if(!child.CloseMainWindow()){status.Text=UI.T("未能关闭当前游戏","Could not close game.");return;}
    restartChild=child;
    for(int i=0;i<200&&(!child.HasExited||pilot.Home.DsClosing);i++)await Task.Delay(50);
    if(IsDisposed||!child.HasExited||pilot.Home.DsClosing){if(!IsDisposed)status.Text=UI.T("重启超时，目标已保留","Restart timed out. Target retained.");return;}
    DetachRestartChild();status.Text="";
   }catch(InvalidOperationException ex){status.Text=ex.Message;return;}
   finally{
    Working=restarting5=false;
    if(!IsDisposed){Enabled=true;Steps.Enabled=true;RefreshDs();}
   }
   if(!IsDisposed){
    if(!Five&&continue4!=null&&continue4.Matched)
     PlanContinue4(continue4.Seed,continue4.Time,continue4.Delay,continuePickup4);
    autoLaunch4=!Five;
    try{LaunchDsPlan();}finally{autoLaunch4=false;}
   }
  }
  static int PartyIvs(uint packed){
   int[] iv=Values(packed);
   return iv[0]|iv[1]<<5|iv[2]<<10|iv[5]<<15|iv[3]<<20|iv[4]<<25;
  }
  string verifiedDs;
  // PF EncounterData4 uses template IDs, not the filtered combo-box index.
  // Level alone also matches Regigigas and the Sinjoh Ruins legends.
  static bool IsGiftEgg4(uint[] q){
   if(q==null||q[0]>4||q[1]!=0)return false;
   if(q[2]==6)return q[3]<=1&&q[12]==490; // Both Manaphy egg templates
   if(q[2]!=2)return false;
   switch(q[3]){
    case 3:return q[0]==2&&q[12]==175;
    case 4:return q[0]<2&&q[12]==440;
    case 5:return q[0]<=2&&q[12]==447;
    case 10:return q[0]>=3&&q[12]==175;
    case 11:return q[0]>=3&&q[12]==179;
    case 12:return q[0]>=3&&q[12]==194;
    case 13:return q[0]>=3&&q[12]==218;
    default:return false;
   }
  }
  bool GiftEgg4 {get{return DsStatic&&!Five&&IsGiftEgg4(query);}}
  int giftCount4=-1;
  bool CanReceive4(){
   if(!GiftEgg4&&!GiftScene4)return true;
   if(GiftScene4&&data[Selected+2]==490&&!ds.Reader.ManaphyPending4(ds.Bytes))return false;
   int count=ds.Reader.PartyCount4(ds.Bytes);
   return count>=(GiftEgg4?1:0)&&count<6;
  }
  string[] ResultSlots(){
   if(RoamerRelease4){
    var roamer=PartyReader.Empty();
    roamer[8]=ReleaseRecord4??"-";
    return roamer;
   }
   if(RouteEgg5)return ds.Reader.Nds(ds.Bytes,true);
   if(GiftEgg4)return ds.Slots(giftCount4);
   if(!GiftScene4)return ds.Slots();
   var result=PartyReader.Empty();
   if(giftCount4>=0&&giftCount4<6&&ds.Reader.PartyCount4(ds.Bytes)==giftCount4+1)
    result[2+giftCount4]=ds.Members[2+giftCount4];
   return result;
  }
  uint[] giftQuery5;
  int giftRow5,giftCount5;
  uint giftOwner5;
  bool CanReceive5(){
   int count=ds.Reader.PartyCount5(ds.Bytes);
   return Starter5?count==0:count>0&&(Ferris5?count<=6:count<6);
  }
  string[] ferrisBefore;
  void SnapshotFerris(){
   ferrisBefore=new string[giftCount5];
   for(int i=0;i<giftCount5;i++)ferrisBefore[i]=DsRecord(ds.Members[i+2]);
  }
  // Follow the newly appended slot, including a manual A at the prompt.
  // Never attribute an old party member or the opponent to this attempt.
  int NewGiftSlot5(int j){
   int count=ds.Reader.PartyCount5(ds.Bytes);
   if(count<0||Gift5&&count==0)return -1;
   if(giftQuery5!=query||giftRow5!=j||giftOwner5!=ds.Id||count<giftCount5||count>giftCount5+1){
    giftQuery5=query;giftRow5=j;giftOwner5=ds.Id;giftCount5=count;
    if(Ferris5)SnapshotFerris();
   }
   if(Ferris5){
    if(count!=giftCount5||ferrisBefore==null||ferrisBefore.Length!=count)return -1;
    int changed=-1;
    for(int i=0;i<count;i++){
     string record=DsRecord(ds.Members[i+2]);
     if(record==null||ferrisBefore[i]==null)return -1;
     if(record==ferrisBefore[i])continue;
     if(changed!=-1)return -1;
     changed=i+2;
    }
    return changed;
   }
   return count==giftCount5+1?2+giftCount5:-1;
  }
  string VerifiedText {get{return GiftScene4&&data[Selected+2]==490?UI.T("蛋的 PID 和个体值已核对","Egg PID and IVs verified."):UI.T("PID 和个体值已核对","PID and IVs verified.");}}
  bool KeepVerifiedDs(int j){
   if(verifiedDs==null)return false;
   if(verifiedDs==data[j+2]+" "+data[j+1]+" "+PartyIvs(data[j+5])){
    var slots=ResultSlots();
    for(int i=CryBattle4||FieldBattle5?8:2;i<=8;i++){
     if(CryBattle4&&!Opponent4(slots[i]))continue;
     if((Starter5||Gift5)&&(i!=NewGiftSlot5(j)||!OwnPartyMember(slots[i])))continue;
     if(StarterScene4&&(i!=2||!OwnPartyMember(slots[i])))continue;
     if((GiftScene4||GiftEgg4)&&!OwnPartyMember(slots[i]))continue;
     if(DsRecord(slots[i])!=verifiedDs)continue;
     rail.Index=2;run.Enabled=false;status.Text=VerifiedText;
     guide.Text=UI.T("已命中","Matched")+"\nPID  "+data[j+1].ToString("X8");
     if(chatot!=null)chatot.Visible=false;
     return true;
    }
   }
   verifiedDs=null;
   if(status.Text==VerifiedText)status.Text="";
   UpdateChoice4();
   return false;
  }
  bool OwnPartyMember(string member){
   string[] fields=member.Split();uint trainer;
   return fields.Length>=30&&uint.TryParse(fields[29],out trainer)&&trainer==GiftTrainer5;
  }
  // Check the received spread independently of the user's search filters.
  // A repeated spread in this range is not sufficient to identify one frame.
  static int MatchingIvFrame5(uint[] selected,uint relative,uint pid,int actual){
   const int limit=32;
   var q=(uint[])selected.Clone();
   q[5]=relative;q[6]=1;q[8]=q[9]=q[10]=0;
   for(int i=0;i<6;i++){q[14+i]=0;q[20+i]=31;}
   q[40]=0;q[41]=limit;q[45]&=3;
   var rows=new uint[11*limit];
   int count=dsGenerate(q,q.Length,rows,limit),match=-1;
   for(int i=0;i<count*11;i+=11){
    if(rows[i+1]!=pid||PartyIvs(rows[i+5])!=actual)continue;
    if(match>=0)return -1;
    match=(int)rows[i+6];
   }
   return match;
  }
  bool VerifyGift5(int j){
   uint pid=data[j+1];
   int slot=NewGiftSlot5(j),actual,expected=PartyIvs(data[j+5]);
   if(slot<0)return false;
   var received=RouteEgg5?ResultSlots()[slot]:ds.Members[slot];
   if(!OwnPartyMember(received))return false;
   var fields=received.Split();
   if(fields[0]==data[j+2].ToString()&&fields[1]==pid.ToString()&&int.TryParse(fields[3],out actual)){
    int shinyType=ShinyType(pid,GiftTrainer5);
    rail.Index=2;run.Enabled=false;
    bool exact=actual==expected;
    if(!exact){
     OfferRetry5();
     int matched=MatchingIvFrame5(query,data[j+4],pid,actual);
     guide.Text=UI.T("PID 命中","PID matched")+"\n"+UI.T("目标个体值帧 ","Target IV frame ")+data[j+6]+"\n"+
      (matched>=0?UI.T("符合个体值帧 ","Matches IV frame ")+matched:UI.T("个体值不符","IVs differ"))+
      (retry5?UI.T("\n读档或按计划重启","\nReload or restart."):UI.T("\n请读回即时存档","\nReload a state."));
    }else guide.Text=names[data[j+2]-1]+UI.T("\nPID 和个体值已核对","\nPID and IVs verified.");
    live.Text+=UI.T("\n命中 PID 帧  ","\nMatched PID frame  ")+data[j];
    status.Text=(exact?UI.T("已命中  PID ","Matched  PID "):"PID ")+pid.ToString("X8")+
     (shinyType==0?"":shinyType==1?UI.T("  星星","  Star"):UI.T("  方块","  Square"));
    return true;
   }
   return false;
  }
  string LiveDs(){
   string text=String.Format("TID {0:D5}    SID {1:D5}\n",ds.Id&65535,ds.Id>>16);
   if(Five)return text+"Seed  "+ds.Seed.ToString("X16");
   uint? origin=ds.Origin4();
   uint current=origin.HasValue?DistanceFrom(origin.Value,ds.Seed):uint.MaxValue;
   string seedNow="Seed  "+ds.Seed.ToString("X8");
   if(statusTip.GetToolTip(live)!=seedNow)statusTip.SetToolTip(live,seedNow);
   text+=origin.HasValue?UI.T("初始 Seed ","Initial Seed ")+origin.Value.ToString("X8"):seedNow;
   if(StarterScene4&&current>1000000)return text;
   // Read Game can start a generator partway through an existing run.
   // Keep the counter on the same axis as its target, and label it explicitly.
   if(!reverse&&Selected>=0&&query!=null){
    uint start=Eggs?query[43]:query[4];
    if(start!=origin){
     uint relative=DistanceFrom(start,ds.Seed);
     if(relative!=uint.MaxValue&&relative<=(current==uint.MaxValue?1000000u:current))
      return text+UI.T("  相对帧  ","  Relative  ")+relative;
    }
   }
   return text+UI.T("  当前帧  ","  Frame  ")+(current==uint.MaxValue?"—":current.ToString());
  }
  string InputFrame4(uint left){
   uint target=Eggs?data[Selected+6]:data[Selected];
   if(target<(uint)offset.Value)return UI.T("目标帧小于初始帧，请重新选择","Target below initial advances. Choose another frame.");
   return String.Format(UI.T("第 {0} 帧按 {1}    剩余 {2}","{1} at {0}    Remaining {2}"),target-(uint)offset.Value,direction.Text,left);
  }
  bool DsPressHeld {get{return !Working&&(run.Capture||game.Capture||chatot!=null&&chatot.Capture||roamSearch!=null&&roamSearch.Capture);}}
  void RefreshDs(){
   if(!dsReady||restarting5||roamBusy)return;
   // Do not drop WinForms mouse capture between button-down and Click.
   if(DsPressHeld)return;
   if(roamActual>=0&&(ds.Child==null||!ds.Ready||identity!=ds.Id||NeedsRestart5||expectedBoot.HasValue&&bootMatched!=true))
    ClearStaleRoamMiss();
   ReadSessionTimer5();
   UpdateGearPictures();
   bool wasRetry=retry5;
   retry5=false;
   if(chatot!=null){
    chatot.Visible=!Roam5&&!wasRetry&&ds.Child!=null&&!reverse&&Selected>=0&&!Starter5&&!StarterScene4&&!NeedsRestart5&&(continue4==null||continue4.Matched);
    chatot.Enabled=false;
   }
   if(retryField4&&status.Text==MissedField4)status.Text="";
   retryField4=false;
   if(continue4!=null&&!continue4.Matched){ShowContinue4();return;}
   if(Five&&DsStatic&&Selected>=0&&(dsClock.HasValue&&(ds.Child==null||bootMatched!=true||NeedsRestart5)||ds.Child!=null&&!ds.Ready))
    guide.Text=GearHint5;
   if(ds.Child==null){
    if(Five&&status.Text==UI.T("初始帧待校准","Initial advances unverified"))status.Text="";
    if(Starter5&&!reverse&&Selected>=0&&!dsClock.HasValue)
     guide.Text=BwStarter?UI.T("站在礼物盒前\n进入游戏后核对剩余帧数","Face the gift.\nCheck the remaining frames in game."):
      UI.T("在高台面对白露存档\n启动后核对 PID 帧","Save facing Bianca.\nCheck PID on entry.");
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
   game.Text=RestartAction4?UI.T("按计划重启","Restart"):cubeParty.Visible?UI.T("收起面板","Hide panel"):UI.T("显示面板","Show panel");
   read.Enabled=ds.Ready&&!Working;
   run.Text=Working?UI.T("停止","Stop"):UI.T("自动确认","Auto confirm");
   run.Enabled=Working;live.Text=UI.T("等待训练家数据","Waiting for trainer data");
   if(NeedsRestart5){
    run.Text=UI.T("按计划重启","Restart");run.Enabled=!searchingBoot;
    live.Text=dsClock.Value.ToString("yyyy-MM-dd HH:mm:ss")+
     (bootMatched==false&&!reverse?UI.T("\n初始 Seed 不符","\nSeed mismatch")+SessionTimer5:
      UI.T("\n启动按键  ","\nBoot buttons  ")+BootKeyText(dsButtons))+"\n"+RestartWarning;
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
   live.Text=LiveDs();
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
   if(Roam5){RefreshRoam5(Selected);return;}
   if(machinePreview!=null&&ShowMachinePreview())return;
   if(DsStatic&&KeepVerifiedDs(Selected))return;
   if(PlatinumCase4&&caseOpened4&&ds.Members[2]!="-"){
    run.Enabled=false;
    if(OwnPartyMember(ds.Members[2])){
     verifiedDs=DsRecord(ds.Members[2]);
     if(!KeepVerifiedDs(Selected))status.Text=UI.T("领取结果与目标不符","Starter differs from target.");
    }
    return;
   }
   if(!CanReceive4()){
    live.Text+="\n"+(GiftScene4&&data[Selected+2]==490&&!ds.Reader.ManaphyPending4(ds.Bytes)?
     UI.T("请检查下一份礼物是否为玛纳霏的蛋","Check that the Manaphy Egg is next."):ds.Reader.PartyCount4(ds.Bytes)==6?
     UI.T("请在队伍中留一个空位","Leave a free party slot."):UI.T("等待队伍数据","Waiting for party data"));
    run.Enabled=false;return;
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
    if((Gift5||Starter5)&&VerifyGift5(Selected))return;
    if(Gift5&&left<=1000000&&!CanReceive5()){
     guide.Text=ds.Reader.PartyCount5(ds.Bytes)==6?
      UI.T("请在队伍中留一个空位","Leave a free party slot."):
      UI.T("等待队伍数据","Waiting for party data");
     status.Text="";run.Enabled=false;
     if(chatot!=null)chatot.Enabled=false;
     return;
    }
    if(!Gift5&&!Starter5&&guide.Text==GearHint5)
     guide.Text=UI.T("请先即时存档，再过帧","Save a state before advancing.");
    if(left>1000000){
     live.Text+="\nPID  "+(current==uint.MaxValue?"—":current.ToString())+" / "+data[Selected];
     OfferRetry5();return;
    }
    if(wasRetry||status.Text==ReachedHint&&left!=0||status.Text==UI.T("已过目标或 Seed 不符","Past target or wrong Seed."))status.Text="";
    if(!Starter5&&(status.Text==""||status.Text==UI.T("初始帧待校准","Initial advances unverified")))status.Text=StateHint5;
   }
   if(chatot!=null)chatot.Enabled=left>(SinnohRelease4&&!BirdRelease4?4u:0u)&&left<=1000000&&!ReleaseUnavailable4;
   if(FieldBattle5){
    int location=ds.Reader.FieldPosition5(ds.Bytes,(int)data[Selected+2],(int)data[Selected+3]);
    int missing=MissingRegi5();
    bool ready=location!=0&&ds.Id==identity&&missing==0&&DsRecord(ds.Members[8])==null;
    if(location!=0){
     var image=LoadStaticScene(location==2)??StaticSceneImage();
     if(starterPicture.Image!=image)starterPicture.Image=image;
    }
    guide.Text=RouteBird5?(version==7?
     UI.T("周四，先即时存档\n对话前过帧\n停在图中对话","Thursday. Save first.\nAdvance before talking.\nWait at this text."):
     UI.T("周一，先即时存档\n停在图中对话\n自动等待并按 A","Monday. Save first.\nWait at this text.\nAuto waits, then A.")):
     CryBattle5&&(data[Selected+2]==380||data[Selected+2]==381)?UI.T("迈步前即时存档\n向右走，按 A\n停在第二次叫声","Save before stepping.\nStep right, press A.\nWait at the second cry."):
     CryBattle5&&(data[Selected+2]==485||data[Selected+2]==488)?UI.T("出现后即时存档\n面朝上按 A\n停在下方叫声","Save after it appears.\nFace up, press A.\nWait at the lower cry."):
     CryBattle5&&data[Selected+2]==486?UI.T("石像前即时存档\n朝上按三次 A\n停在下方叫声","Save by the statue.\nFace up, press A 3 times.\nWait at the lower cry."):
     CryBattle5&&data[Selected+2]==482?UI.T("出现后即时存档\n站在右侧朝左按 A\n停在下方叫声","Save after it appears.\nFace left, press A.\nWait at the lower cry."):
     CryBattle5&&data[Selected+2]==481?UI.T("出现后即时存档\n站在上方朝下按 A\n停在图中叫声","Save after it appears.\nFace down, press A.\nWait at the cry."):
     CryBattle5&&data[Selected+2]==480?UI.T("出现后即时存档\n面朝上按 A\n停在下方叫声","Save after it appears.\nFace up, press A.\nWait at the lower cry."):
     CryBattle5&&version>=7&&data[Selected+2]>=377&&data[Selected+2]<=379?UI.T("石像前即时存档\n朝上按两次 A\n停在下方叫声","Save by the statue.\nFace up, press A twice.\nWait at the lower cry."):
     CryBattle5&&data[Selected+2]==558?UI.T("先即时存档再过帧\n面朝上按 A 选「是」\n停在图中叫声","Save before advancing.\nFace up and choose Yes.\nWait at the cry."):
     CryBattle5&&data[Selected+2]==593?(version==7?
      UI.T("周一，先即时存档\n面朝上按 A\n停在图中对话","Monday. Save first.\nFace up and press A.\nWait at this text."):
      UI.T("周四，先即时存档\n面朝上按 A\n停在图中对话","Thursday. Save first.\nFace up and press A.\nWait at this text.")):
     Desert5?UI.T("先即时存档\n停在图中对话\n自动等待并按 A","Save a state first.\nWait at this text.\nAuto waits, then A."):
     CryBattle5&&version>=7&&data[Selected+2]==646?UI.T("先即时存档再过帧\n面朝上按 A\n停在上方叫声","Save before advancing.\nFace up, press A.\nWait at the upper cry."):
     CryBattle5&&(data[Selected+2]==643||data[Selected+2]==644)?
      (location==2?UI.T("N 的城堡","N's Castle"):location==1?UI.T("龙螺旋之塔顶层","Dragonspiral Tower"):UI.T("面朝上","Face up"))+
      UI.T("\n先即时存档\n停在图中对话","\nSave a state first.\nWait at this text."):
     CryBattle5&&data[Selected+2]==571?UI.T("进场前即时存档\n跳过上方叫声\n停在下方对话","Save before entering.\nSkip the cry above.\nWait at bottom text."):
     CryBattle5&&data[Selected+2]==645?UI.T("召唤后即时存档\n面朝上按 A\n停在图中对话","Save after summoning.\nFace up and press A.\nWait at this text."):
     CryBattle5&&data[Selected+2]==518?UI.T("周五，先即时存档\n站在右侧朝左\n对话前点自动确认","Friday. Save a state.\nFace left on the right.\nAuto before talking."):
     CryBattle5?UI.T("先即时存档再过帧\n面朝上按 A\n停在图中对话","Save before advancing.\nFace up and press A.\nWait at this dialogue."):
     UI.T("站在目标正下方\n面朝上，关闭菜单\n先即时存档","Stand below it.\nFace up, close menus.\nSave a state first.");
    live.Text+="\nPID  "+DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed)+" / "+data[Selected];
    run.Enabled=ready&&direction.SelectedIndex==0&&offset.Value==BattleOffset5&&(!Desert5||staticImage!=null&&left<=1000000)&&(!CryBattle5||(DreamBattle5?left<=1000000:left==0)&&staticImage!=null);
    if(missing!=0&&location!=0)status.Text=UI.T("队伍缺少 ","Add to the party: ")+names[missing-1];
    else if(!ready)status.Text=UI.T("请核对位置和朝向","Check position and facing.");
    else if((CryBattle5||Desert5)&&staticImage==null)status.Text=UI.T("缺少确认画面","Missing reference.");
    else if((CryBattle5||Desert5&&left>1000000)&&left!=0)status.Text=left>1000000?UI.T("已过目标或 Seed 不符","Target passed or wrong Seed"):UI.T("剩余帧数  ","Advance by  ")+left;
    else if(!run.Enabled)status.Text=UI.T("按键 A，初始帧 ","Button A, Initial Advances ")+BattleOffset5;
    else if(battleNotice5!=null&&battleOwner5==ds.Child&&battleRow5==Selected&&battleData5==data)
     status.Text=battleNotice5;
    else status.Text=UI.T("剩余帧数  ","Advance by  ")+left;
    return;
   }
   if(Gift5){
    uint current=DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed);
    if(rail.Index==2){rail.Index=1;status.Text=StateHint5;}
    if(data[Selected+6]!=0&&status.Text==StateHint5)
     status.Text=UI.T("鹦鹉过帧只改变 PID 帧","Chatot advances PID only, not IVs.");
    live.Text+="\nPID  "+current+" / "+data[Selected]+UI.T("    剩余 ","    Left ")+left;
    run.Enabled=!checkingChoice&&left==0&&direction.SelectedIndex==0&&(!(Fossil5||Zorua5||RouteEgg5||Bridge5||OfficeGift5||Ferris5)||GiftPrompt5);
    guide.Text=(Fossil5||Zorua5||RouteEgg5||Bridge5||OfficeGift5||Ferris5)&&!GiftPrompt5?UI.T("缺少确认画面\n无法自动确认","Missing reference.\nCannot confirm."):
     Ferris5&&left!=0?UI.T("对话前即时存档\n留意 NPC 过帧\n对话后核对帧数","Save a state\nbefore talking.\nWatch NPCs.\nCheck frames."):
     left!=0?UI.T("先即时存档再过帧\n留意 NPC 移动","Save a state first.\nWatch NPCs."):
     direction.SelectedIndex!=0?UI.T("请将触发按键改为 A","Set the trigger to A."):
     RouteEgg5?UI.T("选中「是」，不要按 A\n点击自动确认领取","Highlight Yes. Wait.\nAuto confirm to receive."):
     Ferris5?UI.T("交换前即时存档\n选「是」\n停在最后一页\n点击自动确认","Save a state.\nChoose Yes.\nAt the last page\nAuto confirm"):
     BengaGift5?UI.T("停在图示对话页\n点击自动确认领取","Wait at the dialogue shown.\nAuto confirm to receive."):
     OfficeGift5?UI.T("选「是」后停在图示页\n点击自动确认领取","Choose Yes and wait.\nAuto confirm to receive."):
     Bridge5?UI.T("付款后停在图示页\n点击自动确认领取","Wait after payment.\nAuto confirm to receive."):
     Zorua5?UI.T("选中图中的精灵球\n先即时存档再确认","Highlight the Poké Ball.\nSave a state first."):
     UI.T("停在最后一句对话\n点击自动确认领取","Wait at the final line.\nAuto confirm to receive.");
    return;
   }
   if(Starter5){
    if(status.Text==StateHint5)status.Text="";
    if(status.Text==UI.T("初始帧待校准","Initial advances unverified")||status.Text==UI.T("可以按所选时间启动了","Ready to start at the target time."))status.Text="";
    uint targetFrame=data[Selected];
    uint current=DistanceFrom(((ulong)query[42]<<32)|query[4],ds.Seed);
    live.Text+="\n"+UI.T("当前 PID 帧  ","Current PID  ")+(current==uint.MaxValue?"—":current.ToString())+UI.T("    目标  ","    Target  ")+targetFrame;
    if(!BwChoice||!CanReceive5()){
     guide.Text=!BwChoice?UI.T("缺少确认画面\n无法自动确认","Missing reference.\nCannot confirm."):
      UI.T("队伍已有宝可梦\n请核对存档","Party not empty.\nCheck the save.");
     run.Enabled=false;
     return;
    }
    if(!BwStarter){
     // From the overlook to the selection the PID frame may move.
     // Only the live frame at the Yes prompt determines the final input.
     guide.Text=left!=0?UI.T("先即时存档\n选球时再核对\n剩余帧数  ","Save a state first.\nRecheck on Yes.\nRemaining  ")+left:
      direction.SelectedIndex!=0?UI.T("请将触发按键改为 A","Set the trigger to A."):
      UI.T("先即时存档\n选球停在「是」\n再点自动确认","Save a state.\nStop on Yes.\nClick Auto confirm.");
     run.Enabled=!checkingChoice&&left==0&&direction.SelectedIndex==0;
     return;
    }
    guide.Text=left==0?UI.T("先即时存档，再选球\n停在「是」\n点击自动确认","Save a state first.\nChoose the starter.\nStay on Yes.\nClick Auto confirm."):
     left>1000000?UI.T("已错过目标，请读回之前的即时存档","Target passed. Load an earlier state."):
     UI.T("还需存档 ","Saves left  ")+left+UI.T(" 次\n每次前进 1 帧\n请在打开礼物前存档","\nOne frame per save\nSave before opening");
    if(!starterPicture.Visible&&left<=1000000)guide.Text=left==0?UI.T("先即时存档再选球\n停在「是」，点击自动确认","Save a state. Choose your starter.\nClick Auto confirm on Yes."):UI.T("每次存档前进 1 帧\n还需存档 ","One frame per save\nSaves left  ")+left;
    if(left==0&&direction.SelectedIndex!=0)guide.Text=UI.T("请将触发按键改为 A","Set the trigger to A.");
    bool advance=autoSave.Checked&&left>0&&left<=1000000;
    if(advance){
     run.Text=UI.T("开始存档跳帧","Start saving");
     guide.Text=UI.T("还需存档 ","Saves left  ")+left+UI.T(" 次\n打开游戏菜单\n光标停在存档\n点击开始存档跳帧","\nOpen the menu\nHighlight Save\nClick Start saving");
    }
    if(advance&&!starterPicture.Visible)guide.Text=UI.T("请打开游戏菜单，光标停在存档\n还需存档 ","Highlight Save in the menu\nSaves left  ")+left;
    run.Enabled=!checkingChoice&&(advance||left==0&&direction.SelectedIndex==0);
    return;
   }
   if(StarterScene4||GiftScene4||CryBattle4){
    if(JohtoLegend4&&data[Selected+2]==245){
     bool tower=ds.Reader.InBurnedTowerB1(ds.Bytes);
     var picture=LoadStaticScene(tower);
     if(starterPicture.Image!=picture)starterPicture.Image=picture;
    }
    if(Aide4&&aideRepeat4!=null){
     var picture=ds.Reader.DeclinedAide4(ds.Bytes)?aideRepeat4:staticImage;
     if(starterPicture.Image!=picture)starterPicture.Image=picture;
    }
    if(CryBattle4){
     if(DsRecord(ds.Members[8])!=null){
      run.Enabled=false;
      guide.Text=UI.T("已进入战斗\n重试请读回\n战斗前即时存档","In battle.\nReload the state\nbefore battle\nto retry.");
      return;
     }
     if(ReleaseUnavailable4){
      run.Enabled=false;
      guide.Text=ReleaseRecord4==null?
       UI.T("请先到目标地点\n核对等待画面","Go to the target.\nCheck the screen."):
       UI.T("已开始游走\n请读回即时存档","Already roaming.\nReload a state.");
      return;
     }
     if((BirdRelease4||TowerRelease4)&&left==0){
      int extra=TowerRelease4?ds.Reader.TowerExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed):ds.Reader.BirdExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed);
      if(extra!=0){
       guide.Text=TowerRelease4?(extra<0?CryGuide4:String.Format(UI.T("路线重抽多过 {0} 帧\n请更换目标帧","{0} extra advances.\nPick a new frame."),extra)):extra<0?UI.T("仅支持首次游走\n请检查存档","First release only.\nCheck your save."):
        String.Format(UI.T("预计多过 {0} 帧\n读回对话前存档\n更换目标帧",extra==1?"1 extra advance\nReload before talk.\nPick a new frame.":"{0} extra advances\nReload before talk.\nPick a new frame."),extra);
       run.Enabled=false;return;
      }
     }
     string warning=BattleWarning4();
     if(warning!=null){guide.Text=warning;run.Enabled=false;return;}
     guide.Text=left>1000000?UI.T("已过目标帧\n读档或重新启动","Target passed.\nReload or restart."):CryGuide4;
    }
    if(GiftScene4){
     guide.Text=left>1000000?UI.T("已错过目标\n读档或重新检索","Target passed.\nReload or search."):
      OakGift4&&left>4?String.Format(UI.T("查看球会过 4 帧\n再过 {0} 帧查看球\n留意 NPC 移动","Preview adds 4.\nAdvance {0} more,\nthen check ball."),left-4):
      OakGift4&&left==4?UI.T("现在查看目标球\n选「是」后停下\n核对当前帧","Check the ball.\nChoose Yes, then\ncheck advances."):
      OakGift4&&left>0?UI.T("查看球还需 4 帧\n请读档或换目标","Preview needs 4.\nReload or choose\nanother target."):
      left>0?UI.T("对话前先过帧\n留意 NPC 移动","Advance first.\nWatch NPCs."):GiftGuide4;
    }else if(!CryBattle4&&ds.Members[2]!="-"){
     live.Text+="\n"+UI.T("队伍已有宝可梦，请核对存档","Party not empty. Check the save.");
     run.Enabled=false;return;
    }
    if(data[Selected]<(uint)offset.Value){
     live.Text+="\n"+UI.T("目标帧小于初始帧，请重新选择","Target below initial advances. Choose another frame.");
     run.Enabled=false;return;
    }
    bool outside=Machine4&&ds.Reader.InNewBarkTown(ds.Bytes);
    if(!checkingChoice&&(left>1000000||outside&&left==0)){
     retryField4=true;
     if(RestartAction4){
      game.Text=UI.T("按计划重启","Restart");
      status.Text=MissedField4;
     }
    }
    if(Machine4&&labDoor4!=null&&starterPicture.Image!=(outside?labDoor4:staticImage))
     starterPicture.Image=outside?labDoor4:staticImage;
    if(Machine4&&(outside||data[Selected]>(uint)offset.Value)){
     guide.Text=left>1000000||outside&&left==0?UI.T("请读回门外即时存档\n提前进门再核对","Reload outside.\nEnter earlier."):
      outside?UI.T("正对研究所大门\n进门后自动暂停\n请自行对话选球","Face the lab door.\nPause on entry.\nTalk and pick."):
      left>0?UI.T("屋内等待不过帧\n读回门外即时存档\n稍晚进门","No advances inside.\nReload outside.\nEnter later."):
      UI.T("面对机器，先即时存档\n自动确认只打开机器\n请自行选球","Save at machine.\nAuto confirm opens it.\nChoose a ball.");
    }
    bool atDoor=outside&&left>0&&left<=1000000&&ds.Reader.JohtoPosition(ds.Bytes,60,684,394,0);
    run.Enabled=!checkingChoice&&direction.SelectedIndex==Trigger4&&(atDoor||!outside&&left==0);
    if(PlatinumCase4){
     if(caseOpened4&&left!=0)caseOpened4=false;
     if(labDoor4!=null)starterPicture.Image=caseOpened4?staticImage:labDoor4;
     run.Enabled=!caseOpened4&&left<=1000000&&direction.SelectedIndex==0&&offset.Value==0;
     if(caseOpened4){
      guide.Text=UI.T("已开箱\n请自行选球和领取","Case open.\nChoose and collect\nyour starter.");
      live.Text+="\n"+UI.T("开箱帧数  ","Opened at  ")+data[Selected];return;
     }
     else if(left<=1000000)guide.Text=UI.T("面向行李箱\n自动确认将等待\n到目标帧开箱","Face the case.\nAuto Confirm waits\nthen opens it.");
    }
    if(atDoor&&doorPlan4!=null&&doorPlan4==continue4&&DateTime.UtcNow<doorUntil4&&run.Enabled){
     var plan=doorPlan4;int row=Selected;doorPlan4=null;
     BeginInvoke((Action)(()=>{if(!IsDisposed&&continue4==plan&&Selected==row&&run.Enabled&&!Working&&Machine4&&ds.Read()&&ds.Reader.JohtoPosition(ds.Bytes,60,684,394,0))RunDoor4();}));
    }
    if(version<2&&DpChoice4&&data[Selected]==0&&left>1000000&&!checkingChoice){
     guide.Text=UI.T("已过第 0 帧\n请重新选时间\n再按计划重启","Past frame 0.\nChoose a new time,\nthen restart.");
     live.Text+="\n"+UI.T("请选择早于存档的日期","Choose a date before the save.");
     return;
    }
    live.Text+="\n"+(left>1000000?UI.T("请读回即时存档或重新选择时间","Reload a state or choose a new time."):
     PlatinumCase4?UI.T("距开箱还剩 ","Until opening: ")+left+UI.T(" 帧"," advances"):
     direction.SelectedIndex!=Trigger4?UI.T("请核对触发按键","Check trigger key."):
     InputFrame4(left));
    return;
   }
   run.Enabled=left<=1000000;
   live.Text+="\n"+(!Five&&left<=1000000?InputFrame4(left):left==0?UI.T("可以确认","Ready"):left>1000000?UI.T("请检查 Seed 和帧数","Check seed and frame"):UI.T("剩余帧数  ","Advance by  ")+left);
  }
  readonly Library.AutoSound fieldSound=new Library.AutoSound();
  string MissedField4 {get{return UI.T("已错过目标，读档或按计划重启","Missed target. Reload or restart.");}}
  void LockDs(bool busy){
   if(!busy)machineRun++;
   if(!busy&&Working&&run.Capture)run.Capture=false;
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
  // The emulator publishes a complete top screen for one request. Old builds have
  // a shorter history, so never write a request without checking both tag and size.
  const int UpperPixels=256*192;
  static async Task<int[]> ReadUpper(Process child,byte[] lower=null){
   if(child==null||child.HasExited)return null;
   using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+child.Id,MemoryMappedFileRights.ReadWrite))
   using(var view=memory.CreateViewAccessor(0,0,MemoryMappedFileAccess.ReadWrite)){
    if(view.Capacity<8206*8+UpperPixels*4||view.ReadUInt64(8203*8)!=0x55505031)return null;
    const int lowerStart=8209*8+UpperPixels*4;
    if(lower!=null&&(lower.Length!=UpperPixels*4||view.Capacity<lowerStart+lower.Length||
       view.ReadUInt64(lowerStart-8)!=0x50414931))return null;
    ulong header=view.ReadUInt64(8);
    if(header>>48!=0x4454)return null;
    ulong epoch=(header>>32)&65535;
    ulong request=(epoch<<48)|((ulong)Stopwatch.GetTimestamp()&0x7fffffffffffUL);
    if(lower!=null)request|=1UL<<47;
    if(request==0)return null;
    view.Write(8204*8,request);
    for(int i=0;i<50;i++){
     await Task.Delay(10);
     if(child.HasExited||((view.ReadUInt64(8)>>32)&65535)!=epoch)return null;
     if(view.ReadUInt64(8205*8)!=request)continue;
     var pixels=new int[UpperPixels];
     if(view.ReadArray(8206*8,pixels,0,pixels.Length)!=pixels.Length)return null;
     if(lower!=null&&view.ReadArray(lowerStart,lower,0,lower.Length)!=lower.Length)return null;
     return view.ReadUInt64(8205*8)==request?pixels:null;
    }
    return null;
   }
  }
  static int[] TopPixels(Image image){
   if(image==null||image.Width!=256||image.Height<192)return null;
   using(var copy=new Bitmap(256,192,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
    // Compare DS pixels directly, independent of the PNG and desktop DPI.
    using(var g=Graphics.FromImage(copy))g.DrawImage(image,new Rectangle(0,0,256,192),0,0,256,192,GraphicsUnit.Pixel);
    var pixels=new int[UpperPixels];
    var bits=copy.LockBits(new Rectangle(0,0,256,192),System.Drawing.Imaging.ImageLockMode.ReadOnly,copy.PixelFormat);
    try{Marshal.Copy(bits.Scan0,pixels,0,pixels.Length);}finally{copy.UnlockBits(bits);}
    return pixels;
   }
  }
  // Sand moves behind the translucent dialogue. Compare the lettering only.
  static bool DesertText(int[] actual,int[] expected){
   if(actual==null||expected==null)return false;
   int text=0,errors=0;
   for(int y=150;y<184;y++)for(int i=y*256+10;i<y*256+236;i++){
    bool white=(expected[i]&255)>200;
    if(white)text++;
    if(white!=((actual[i]&255)>200)&&++errors>10)return false;
   }
   return text>100;
  }
  static bool SameRegion(int[] actual,int[] expected,int x,int y,int width,int height,int tolerance){
   if(actual==null||expected==null)return false;
   int errors=0;
   for(int row=y;row<y+height;row++)for(int p=row*256+x;p<row*256+x+width;p++){
    int a=actual[p],b=expected[p];
    if(Math.Abs((a&255)-(b&255))>15||Math.Abs(((a>>8)&255)-((b>>8)&255))>15||
       Math.Abs(((a>>16)&255)-((b>>16)&255))>15)
     if(++errors>tolerance)return false;
   }
   return true;
  }
  // Eight offers share the same species and text across both traders.
  // The hat above the player identifies the partner before the exchange.
  static bool FerrisPage5(int[] actual,int[] expected){
   return SameRegion(actual,expected,120,58,16,12,4)
    &&SameRegion(actual,expected,10,5,218,35,4);
  }
  static bool IsDpChoice(int[] actual,int[] expected){
   // Same box and prompt for all three. Require the selected sprite, text and
   // the cursor on Yes separately. A whole-screen threshold can miss a moved cursor.
   return SameRegion(actual,expected,92,46,72,80,120)
    &&SameRegion(actual,expected,20,148,216,40,45)
    &&SameRegion(actual,expected,178,91,59,46,10);
  }
  static bool TextPixel4(int color){
   return (color&255)<150&&((color>>8)&255)<150&&((color>>16)&255)<150;
  }
  static int TextEnd4(int[] pixels){
   for(int x=231;x>=16;x--)
    for(int y=153;y<168;y++)if(TextPixel4(pixels[y*256+x]))return x;
   return -1;
  }
  static bool AtGiftText4(int[] actual,int[] expected,uint category,uint species){
   if(actual==null||expected==null)return false;
   if(species==440)return SameRegion(actual,expected,16,153,216,31,4)
     &&SameRegion(actual,expected,198,105,47,32,4);
   // Cynthia and Primo use fixed text. Ignore the border and animated arrow.
   if(category==3||category!=1&&species!=133&&species!=137&&species!=479)return SameRegion(actual,expected,16,153,216,31,4);
   // The player name changes the width of line one. Fossils and Japanese
   // Eevee put the species on line two. English Platinum uses a single line.
   int right=TextEnd4(expected),end=TextEnd4(actual);
   if(end<20||right<20)return false;
   int ink=0,errors=0;
   for(int y=168;y<184;y++)for(int i=y*256+15;i<y*256+232;i++){
    bool black=TextPixel4(expected[i]);
    if(black)ink++;
    if(black!=TextPixel4(actual[i])&&++errors>4)return false;
   }
   if(ink>=30)return true;
   // English pickup and TV messages start with a variable-width trainer name.
   int suffix=species==479?98:107;
   if((species!=133&&species!=137&&species!=479)||right<15+suffix||end<15+suffix)return false;
   for(int y=153;y<168;y++)for(int dx=0;dx<suffix;dx++)
    if(TextPixel4(expected[y*256+right-dx])!=TextPixel4(actual[y*256+end-dx])&&++errors>4)return false;
   return true;
  }
  bool GiftPrompt4(int[] actual,int[] expected){
   if(SinjohGift4)return ds.Reader.SinjohChoice(ds.Bytes)==data[Selected+2]&&actual!=null&&expected!=null&&SameRegion(actual,expected,16,153,216,31,4);
   if(GiftScene4&&version>=3&&query[2]==1)
    return ds.Reader.ReadyForJohtoGift(ds.Bytes,data[Selected+2])&&actual!=null&&expected!=null&&SameRegion(actual,expected,16,153,216,31,4);
   if(GameCorner4&&ds.Reader.GameCornerPrize4(ds.Bytes)!=data[Selected+2])return false;
   if(JohtoNpcGift4&&!ds.Reader.ReadyForJohtoGift(ds.Bytes,data[Selected+2]))return false;
   if(Bill4)return ds.Reader.BillReady4(ds.Bytes)&&actual!=null&&expected!=null&&SameRegion(actual,expected,16,153,216,31,4);
   if(Aide4)return ds.Reader.AidePrompt4(ds.Bytes)!=0;
   if(GiftScene4&&data[Selected+2]==490&&!ds.Reader.ManaphyPending4(ds.Bytes))return false;
   return GiftScene4&&AtGiftText4(actual,expected,query[2],data[Selected+2]);
  }
  static bool AideYes4(byte[] lower){
   if(lower==null||lower.Length!=UpperPixels*4)return false;
   foreach(int x in new[]{16,33,55,218,231}){
    int yes=(52*256+x)*4,no=(100*256+x)*4;
    if(Math.Abs(lower[yes+2]-219)>=24||Math.Abs(lower[yes+1]-56)>=24||Math.Abs(lower[yes]-65)>=24)return false;
    for(int i=0;i<3;i++)if(Math.Abs(lower[no+i]-65)>=24)return false;
   }
   return true;
  }
  bool BattlePrompt4(int[] actual,int[] expected){
   if(SurfBattle4)return ds.Reader.ReadyForSurfBattle(ds.Bytes,data[Selected+2]);
   if(data[Selected+2]==143&&!ds.Reader.OnSnorlaxRoute(ds.Bytes))return false;
   if(VermilionRelease4)return ReleaseRecord4=="-"&&AtGiftText4(actual,expected,7,data[Selected+2])&&SameRegion(actual,expected,77,36,86,86,8);
   if(EonLegend4(data[Selected+2])&&!ds.Reader.InPewterEvent(ds.Bytes,data[Selected+2]))return false;
   if(JohtoTowerOrIsland4(data[Selected+2])&&!ds.Reader.AtJohtoTowerOrIsland(ds.Bytes,data[Selected+2]))return false;
   if(JohtoLegend4)return ds.Reader.ReadyForJohtoLegend(ds.Bytes,data[Selected+2]);
   if(data[Selected+2]==101)return ds.Reader.ReadyForElectrode(ds.Bytes);
   if(TowerRelease4)return ds.Reader.TowerReleaseReady(ds.Bytes);
   if(FloorTrap4)return ds.Reader.ReadyForTrap(ds.Bytes,data[Selected+2]);
   // Darkrai's two lines of dots can also occur outside Newmoon Island.
   if(EventCry4(query[2],data[Selected+2])&&
      ds.Reader.PlatinumMap(ds.Bytes)!=(data[Selected+2]==491?321:274))return false;
   return data[Selected+2]==479?AtGiftText4(actual,expected,4,479):Cry4(actual,expected,data[Selected+2]);
  }
  static bool Cry4(int[] actual,int[] expected,uint id){
   if(id==488)return SameRegion(actual,expected,79,36,82,84,60);
   // Only compare the cry, excluding the moving windmill, border and arrow.
   return SameRegion(actual,expected,14,152,218,32,4)
     &&(id!=487||SameRegion(actual,expected,0,0,64,128,6000));
  }
  bool Opponent4(string member){
   var parts=member.Split();
   return parts.Length>=4&&parts[0]==data[Selected+2].ToString()&&parts[2]==data[Selected+3].ToString();
  }
  static bool AtMachine4(int[] actual,int[] expected){
   // Leave the moving assistant, text, and the player's sprite out of the
   // comparison. The player still needs to face north before the first A.
   return SameRegion(actual,expected,104,28,48,44,110)
     &&SameRegion(actual,expected,22,30,74,35,110)
     &&SameRegion(actual,expected,52,110,136,48,130);
  }
  // Wait until the large ball is visible on the lower screen, rather
  // than pausing on a black screen during the scene transition.
  static bool MachineVisible(byte[] pixels){
   int red=0;
   for(int row=73;row<133;row++)
    for(int i=(row*256+85)*4;i<(row*256+172)*4;i+=4)
     if(pixels[i+2]>180&&pixels[i+1]<90&&pixels[i]<90)red++;
   return red>2700;
  }
  bool doorPrediction;
  string[] PredictDoor4(uint seed){
   var result=new string[3];
   for(int i=0;i<3;i++){
    uint low=NextSeed(seed),high=NextSeed(low),first=NextSeed(high);
    seed=NextSeed(first);
    uint pid=(low>>16)|(high&0xffff0000u);
    uint iv=((first>>16)&32767)|(((seed>>16)&32767)<<15);
    result[i]=(152+3*i)+" "+pid+" 5 "+iv;
   }
   return result;
  }
  string[] machinePreview;
  uint machineSeed,machineOwner;
  int machineRun;
  string MachineShiny(uint pid){
   int kind=ShinyType(pid,machineOwner);
   return kind==0?UI.T("非异色","Non-shiny"):kind==1?UI.T("星星","Star"):UI.T("方块","Square");
  }
  bool MachineMatch(int row){
   int slot=((int)data[row+2]-152)/3;
   return slot>=0&&slot<3&&DsRecord(machinePreview[slot])==data[row+2]+" "+data[row+1]+" "+PartyIvs(data[row+5]);
  }
  bool ShowMachinePreview(){
   int row=Selected;
   if(doorPrediction&&Machine4&&ds.Id==machineOwner&&ds.Seed==machineSeed&&ds.Reader.PartyCount4(ds.Bytes)==0){
    rail.Index=2;run.Enabled=false;
    guide.Text=UI.T("已进研究所\n继续对话并选球","Inside the lab.\nTalk to Elm and pick.");
    var predicted=new string[3];
    for(int i=0;i<3;i++){
     uint value=uint.Parse(machinePreview[i].Split()[1]);
     predicted[i]=names[151+3*i]+"  "+value.ToString("X8")+"  "+MachineShiny(value);
    }
    live.Text=String.Join("\n",predicted);
    status.Text=MachineMatch(row)?UI.T("进门帧命中，以上为预测","Entry matched. Predicted results."):UI.T("预测与目标不符","Prediction differs from target.");
    return true;
   }
   if(doorPrediction){
    doorPrediction=false;
    machinePreview=Machine4&&ds.Id==machineOwner&&ds.Seed==JumpDs(machineSeed,12,false)?
     PartyReader.JohtoStarters(ds.Bytes,machineSeed,machineOwner):null;
   }
   if(machinePreview==null||!Machine4||ds.Id!=machineOwner||ds.Seed!=JumpDs(machineSeed,12,false)){
    machinePreview=null;
    status.Text="";
    UpdateChoice4();
    return false;
   }
   bool match=MachineMatch(row);
   rail.Index=2;run.Enabled=false;
   string[] lines=new string[3];
   int chosen=-1;
   for(int i=0;i<3;i++){
    uint pid=uint.Parse(machinePreview[i].Split()[1]);
    lines[i]=names[151+3*i]+"  "+pid.ToString("X8")+"  "+MachineShiny(pid);
    if(DsRecord(ds.Members[2])==DsRecord(machinePreview[i])&&OwnPartyMember(ds.Members[2]))chosen=i;
   }
   live.Text=String.Join("\n",lines);
   if(chosen>=0){
    guide.Text=UI.T("已选择","Selected")+"\n"+names[151+3*chosen];
    status.Text=match&&data[row+2]==152+3*chosen?VerifiedText:
     UI.T("已选择其他结果","Different result selected");
    return true;
   }
   status.Text=match?UI.T("已命中  ","Matched  ")+names[data[row+2]-1]+"  "+MachineShiny(data[row+1]):
    UI.T("未命中，请读回机器前的即时存档","Missed. Reload before the machine.");
   guide.Text=match?UI.T("三只已生成\n恢复模拟后\n请自行选球","All three are ready.\nResume and choose\nyour starter."):
    UI.T("请核对三只的结果\n选球不会改变结果","Check all three.\nChoosing won't reroll.");
   return true;
  }
  // One A opens the machine. Read the actual trio before the user makes
  // a choice. No further key, touch or confirmation belongs to this path.
  async Task CheckMachine4(int job,Process child){
   var lower=new byte[UpperPixels*4];
   var watch=Stopwatch.StartNew();
   while(watch.ElapsedMilliseconds<12000){
    await Task.Delay(120);
    if(IsDisposed||job!=machineRun||!Working||ds.Child!=child||child.HasExited)return;
    if(ds.Seed!=JumpDs(machineSeed,12,false))continue;
    var top=await ReadUpper(child,lower);
    if(IsDisposed||job!=machineRun||!Working||ds.Child!=child||child.HasExited)return;
    if(top==null||!MachineVisible(lower))continue;
    if(!ds.Read()||ds.Id!=machineOwner||ds.Seed!=JumpDs(machineSeed,12,false)||
       ds.Reader.PartyCount4(ds.Bytes)!=0||!Machine4)return;
    var trio=PartyReader.JohtoStarters(ds.Bytes,machineSeed,machineOwner);
    if(trio==null)continue;
    machinePreview=trio;
    bool matched=MachineMatch(Selected);
    LockDs(false);
    if(matched)fieldSound.Hit(this,ds.Code,pilot.Home.DsChannel);
    return;
   }
  }
  static bool IsBwChoice(int[] upper,byte[] lower,Image expected){
   if(expected==null||expected.Width!=256||expected.Height!=384||lower==null||lower.Length!=UpperPixels*4)return false;
   // The top screen identifies the starter. The bottom screen identifies
   // the highlighted answer. Ignore the animated ball and its reflections.
   if(!SameRegion(upper,TopPixels(expected),72,138,112,44,35))return false;
   var actual=new int[UpperPixels];
   Buffer.BlockCopy(lower,0,actual,0,lower.Length);
   using(var bottom=new Bitmap(256,192)){
    using(var g=Graphics.FromImage(bottom))g.DrawImage(expected,new Rectangle(0,0,256,192),0,192,256,192,GraphicsUnit.Pixel);
    var prompt=TopPixels(bottom);
    // Compare both button interiors. The outlines pulse independently
    // and the animated ball is visible behind the question at the bottom.
    return SameRegion(actual,prompt,194,94,48,12,35)&&SameRegion(actual,prompt,194,116,48,12,35);
   }
  }
  static int ReceiptEnd5(int[] pixels,int top){
   for(int x=237;x>=12;x--)for(int y=top;y<top+15;y++)
    if((pixels[y*256+x]&255)>160)return x;
   return -1;
  }
  bool ReceiptText5(int[] pixels,int[] expected){
   // The translucent receipt on Marvelous Bridge includes the moving sky.
   // Compare the white lettering independently of the background there.
   bool bridge=Bridge5;
   if(pixels==null||expected==null||(pixels[159*256+9]&255)>(bridge?80:40))return false;
   if(ReceiptEnd5(expected,169)>=0){
    if(!bridge)return SameRegion(pixels,expected,10,167,222,17,4);
    int mismatches=0;
    for(int y=167;y<184;y++)for(int x=10;x<232;x++){
     int p=y*256+x;
     if(((pixels[p]&255)>160)!=((expected[p]&255)>160)&&++mismatches>4)return false;
    }
    return true;
   }
   // Single-line translations end with the species. Align the suffix
   // independently of trainer name width, and never match an empty line.
   int end=ReceiptEnd5(expected,152),actual=ReceiptEnd5(pixels,152);
   if(end<80||actual<64||ReceiptEnd5(pixels,169)>=0)return false;
   int width=Math.Min(end-51,actual-12),errors=0;
   for(int y=152;y<167;y++)for(int i=0;i<width;i++)
    if((bridge?((pixels[y*256+actual-i]&255)>160)!=((expected[y*256+end-i]&255)>160):
        Math.Abs((pixels[y*256+actual-i]&255)-(expected[y*256+end-i]&255))>15)&&++errors>4)return false;
   return true;
  }
  static bool CryArrow5(int[] pixels,bool upper){
   // The text appears before the game accepts A. The dark arrow bobs two
   // pixels, with the same shape in the upper and lower speech bubbles.
   int top=upper?32:176;
   for(int y=top;y<=top+2;y++){
    int matches=0;
    for(int dy=0;dy<5;dy++)for(int x=0;x<8;x++){
     int p=pixels[(y+dy)*256+240+x];
     int b=p&255,g=(p>>8)&255,r=(p>>16)&255;
     bool dark=r>=55&&r<=120&&g>=55&&g<=120&&b>=55&&b<=120;
     int inset=Math.Max(0,dy-1);
     // At the sloping edges the antialiased pixels are gray (~162).
     if(x>=inset&&x<8-inset?dark:r>135&&g>135&&b>135)matches++;
    }
    if(matches>=38)return true;
   }
   return false;
  }
  static bool ReceiptArrow5(int[] pixels){
   // The white triangle bobs in the bottom right after the fanfare.
   for(int y=173;y<=181;y++){
    int white=0;
    for(int dy=0;dy<5;dy++)for(int x=240;x<248;x++){
     int p=pixels[(y+dy)*256+x];
     if((p&255)>200&&((p>>8)&255)>200&&((p>>16)&255)>200)white++;
    }
    if(white>=24)return true;
   }
   return false;
  }
  bool checkingChoice;
  async void CheckDsScene(){
   checkingChoice=true;
   int row=Selected;var rows=data;var child=ds.Child;var key=StaticSceneKey();
   run.Enabled=false;
   try{
    // A released ball and the Yes prompt can have identical top screens.
    // The cursor must be sampled together with the starter.
    byte[] lower=BwChoice||Aide4?new byte[UpperPixels*4]:null;
    // The roaming lake sprite has no fixed screen position. Sample its live
    // map object instead of waiting for a screenshot while NPCs advance.
    bool lake=SurfBattle4;
    var pixels=lake?null:await ReadUpper(child,lower);
    if(IsDisposed||row!=Selected||data!=rows||Working||child!=ds.Child||key!=StaticSceneKey()||
       reverse||direction.SelectedIndex!=Trigger4||!CheckScreen||continue4!=null&&!continue4.Matched)return;
    if(lake?!ds.Read():pixels==null){status.Text=UI.T("未读到等待画面，请检查模拟器版本或暂停状态","Cannot read the prompt. Check emulator version and pause state.");return;}
    var expected=TopPixels(Machine4||PlatinumCase4?staticImage:starterPicture.Image);
    if(expected==null){status.Text=UI.T("缺少等待画面，未按 A","Missing reference. No input sent.");return;}
    if(BattleWarning4()!=null){status.Text=UI.T("请核对上方提示，未按 A","Check the guide. No input sent.");return;}
    if(CryBattle4&&(ReleaseUnavailable4||!BattlePrompt4(pixels,expected)||DsRecord(ds.Members[8])!=null)){
     if(data[Selected+2]==131){status.Text=UI.T("请等拉普拉斯停在正前方，未按 A","Wait for Lapras in front. No input sent.");return;}
     if(data[Selected+2]==130){status.Text=UI.T("请等暴鲤龙停在正前方，未按 A","Wait for Gyarados in front. No input sent.");return;}
     if(JohtoLegend4){status.Text=UI.T("请在目标正下方面朝上，未按 A","Face up below it. No input sent.");return;}
     if(data[Selected+2]==101){status.Text=UI.T("请在顽皮雷弹左侧朝右，未按 A","Face right beside Electrode. No input sent.");return;}
     if(FloorTrap4){status.Text=UI.T("请核对站位和陷阱，未按键","Check position and trap. No input sent.");return;}
     status.Text=data[Selected+2]==479?UI.T("请停在敲电视的文字页，未按 A","Wait at the TV message. No input sent."):UI.T("请停在图中的叫声画面，未按 A","Wait at the pictured cry. No input sent.");return;
    }
    if(GiftScene4&&((GameCorner4||SinjohGift4)&&!ds.Read()||Aide4&&(!AideYes4(lower)||!ds.Read())||!GiftPrompt4(pixels,expected))){
     status.Text=GameCorner4?UI.T("请核对兑换的宝可梦和对话，未按 A","Check the prize and dialogue. No input sent."):data[row+2]==440||Aide4?UI.T("请核对对话和「是」光标，未按 A","Check the prompt and Yes cursor. No input sent."):
      UI.T("请停在图中最后一句，未按 A","Check the last line. No input sent.");return;
    }
    if(GiftPrompt5&&(Fossil5||Bridge5)){
     // The first line includes the trainer's name in Japanese. Match the
     // species line and wait for the game to accept one A input.
     var watch=Stopwatch.StartNew();
     while(ReceiptText5(pixels,expected)&&!ReceiptArrow5(pixels)&&watch.ElapsedMilliseconds<8000){
      await Task.Delay(45);
      if(IsDisposed||child!=ds.Child||child.HasExited)return;
      pixels=await ReadUpper(child,null);
      if(IsDisposed||row!=Selected||data!=rows||Working||child!=ds.Child||key!=StaticSceneKey()||
         reverse||direction.SelectedIndex!=0||!GiftPrompt5||!(Fossil5||Bridge5))return;
     }
    }
    if(GiftPrompt5&&Zorua5&&(!SameRegion(pixels,expected,48,27,160,29,4)||
       !SameRegion(pixels,expected,58,60,30,30,4)||!SameRegion(pixels,expected,0,96,256,64,4))){
     status.Text=UI.T("请选中图中的精灵球，未按 A","Highlight the Poké Ball. No input sent.");return;
    }
    if(GiftPrompt5&&!Zorua5&&(Ferris5?(!FerrisPage5(pixels,expected)||!CryArrow5(pixels,true)):
       OfficeGift5?(!SameRegion(pixels,expected,10,5,218,35,4)||!CryArrow5(pixels,true)):RouteEgg5?(!SameRegion(pixels,expected,10,5,218,35,4)||
       !SameRegion(pixels,expected,186,76,66,41,4)):(Bridge5||Fossil5)?(!ReceiptText5(pixels,expected)||!ReceiptArrow5(pixels)):
       !SameRegion(pixels,expected,12,153,220,31,4))){
     status.Text=Ferris5?UI.T("核对交换对象和最后一页，未按 A","Check trader and final page. No input."):
      UI.T("请停在图中文字页，未按 A","Check the dialogue. No input sent.");return;
    }
    if(Machine4&&!AtMachine4(pixels,expected)){
     status.Text=UI.T("请停在机器前，未按 A","Stand in front of the machine. No input sent.");return;
    }
    if(DpChoice4&&!IsDpChoice(pixels,expected)||BwChoice&&!IsBwChoice(pixels,lower,starterPicture.Image)){
     status.Text=UI.T("请核对所选宝可梦和确认光标，未按 A","Check the starter and Yes cursor. No input sent.");return;
    }
    StartDsInput();
   }catch(OperationCanceledException){}
   catch(IOException){if(!IsDisposed)status.Text=UI.T("未读到等待画面，未按 A","Waiting screen unavailable. No input sent.");}
   catch(UnauthorizedAccessException){if(!IsDisposed)status.Text=UI.T("未读到上屏，未按 A","Top screen unavailable. No input sent.");}
   finally{checkingChoice=false;if(!IsDisposed&&!Working)RefreshDs();}
  }
  ContinuePlan4 casePlan4;
  bool caseOpened4;
  bool PlatinumCase4 {get{return version==2&&DpChoice4;}}
  int[] CaseReference4(string name){
   using(var img=GuideImages.Load(Resource(@"assets\guides\"+code+@"\briefcase-"+name+".png"))){
    if(img==null)throw new IOException("Missing briefcase image");
    return TopPixels(img);
   }
  }
  static bool CaseField4(int[] p,int[] r){
   // The rival turns independently. Match the case and player to his left.
   return CasePatch4(p,r,96,60,40,46)&&CasePatch4(p,r,101,82,35,20);
  }
  // Compare local contrast so morning and night palettes keep the same landmarks.
  static bool CasePatch4(int[] p,int[] r,int x,int y,int w,int h){
   if(p==null||r==null||p.Length<256*192||r.Length<256*192)return false;
   double a=0,b=0,aa=0,bb=0,ab=0,n=w*h;
   for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++){
    int u=p[j*256+i],v=r[j*256+i];
    int l=((u>>16)&255)+2*((u>>8)&255)+(u&255);
    int m=((v>>16)&255)+2*((v>>8)&255)+(v&255);
    a+=l;b+=m;aa+=l*l;bb+=m*m;ab+=l*m;
   }
   double variance=n*aa-a*a,reference=n*bb-b*b;
   return variance>reference*0.35&&n*ab-a*b>0.91*Math.Sqrt(variance*reference);
  }
  static bool CaseText4(int[] p,int[] r){
   return SameRegion(p,r,104,4,46,42,30)&&SameRegion(p,r,20,148,198,40,45);
  }
  async Task<bool> OpenCase4(RoamStates states,bool boot){
   var field=CaseReference4("field");var box=CaseReference4("box");var choice=CaseReference4("choice");
   await states.Begin();await states.Pause();
   for(int i=0;!CaseField4(await states.Screen(),field);i++){
#if NDS_LAB
    if(i%20==0)Snapshot(await states.Screen(),500+i);
#endif
    if(!boot||i>=60||roamStop)return false;
    await states.Step(0,6);
   }
   DoorCheck4();
   await states.Save(false);
   ulong goal=DsGoal();
   var timer=Stopwatch.StartNew();
   while(Distance(goal)!=0){
    uint left=Distance(goal);
#if NDS_LAB
    Console.WriteLine("Case left "+left);
#endif
    if(left>1000000||timer.Elapsed.TotalMinutes>3)return false;
    live.Text=LiveDs()+"\n"+InputFrame4(left);
    await DoorStep4(states,0,0,left>48?24:left>12?4:1);
   }
#if NDS_LAB
   Snapshot(await states.Screen(),599);
#endif
   if(!CaseField4(await states.Screen(),field))return false;
   DoorCheck4();
   if(ds.Seed!=goal)return false;
   await DoorStep4(states,0,4,12);
   bool advanced=false;
   for(int i=0;i<120;i++){
#if NDS_LAB
    if(i%10==0)Snapshot(await states.Screen(),600+i);
#endif
    if(ds.Seed!=goal)return false;
    var p=await states.Screen();
    if(CaseText4(p,choice)){
     await DoorStep4(states,0,0,38);
     p=await states.Screen();
     if(ds.Seed!=goal||!CaseText4(p,choice))return false;
#if NDS_LAB
     Snapshot(p,699);
#endif
     return true;
    }
    if(!advanced&&CaseText4(p,box)){
     await DoorStep4(states,0,0,22);
     if(ds.Seed!=goal||!CaseText4(await states.Screen(),box))return false;
     await DoorStep4(states,0,4,12);advanced=true;
    }else await DoorStep4(states,0,0,8);
   }
   return false;
  }
  async void RunCase4(bool boot){
   if(Working||roamBusy||!PlatinumCase4||caseOpened4||offset.Value!=0||direction.SelectedIndex!=0)return;
   bool hit=false;
   string message=UI.T("未开箱，请核对位置和帧数","Check position and advances.");
   roamBusy=true;roamStop=false;
   try{
    LockDs(true);game.Enabled=false;run.Text=UI.T("停止","Stop");run.Enabled=true;
    guide.Text=UI.T("自动过帧中\n到目标帧自动开箱","Advancing.\nOpening at target.");
    using(var states=new RoamStates(ds)){
     hit=await OpenCase4(states,boot);
     bool skipped=!hit&&states.Has(false)&&Distance(DsGoal())>1000000;
     await states.Finish(hit);
     if(skipped)message=UI.T("已过目标帧，已回退。请换目标帧","Frame passed. Restored. Pick another frame.");
    }
   }catch(OperationCanceledException){hit=false;message=UI.T("已停止","Stopped");}
   catch(Exception ex){hit=false;message=ex.Message;}
   finally{
    roamBusy=false;caseOpened4=hit;
    if(!IsDisposed&&!Steps.IsDisposed){
     ds.Read();LockDs(false);
     status.Text=hit?UI.T("已命中目标帧，请自行选球","Target reached. Choose a ball."):message;
    }
   }
  }
  ContinuePlan4 doorPlan4;
  DateTime doorUntil4;
  void DoorCheck4(){
   if(IsDisposed||roamStop||Steps.IsDisposed)throw new OperationCanceledException();
   if(!ds.Read()||ds.Id!=identity||ds.Reader.PartyCount4(ds.Bytes)!=0)
    throw new IOException(UI.T("存档已变化","Save changed."));
  }
  async Task DoorStep4(RoamStates states,int key,int hold,int wait){
   if(roamStop||IsDisposed)throw new OperationCanceledException();
   if(hold>0)await states.Step(1u<<key,hold);
   await states.Step(0,wait);
   DoorCheck4();
  }
  async Task<bool> DriveDoor4(RoamStates states){
   await states.Begin();await states.Pause();DoorCheck4();
   if(!ds.Reader.JohtoPosition(ds.Bytes,60,684,394,0))return false;
   await states.Save(false);
   ulong goal=DsGoal();
   uint left=Distance(goal);
   var watch=Stopwatch.StartNew();
   while(left>8&&left<=1000000){
    if(watch.Elapsed.TotalSeconds>100)return false;
    live.Text=LiveDs()+"\n"+InputFrame4(left);
    await DoorStep4(states,0,0,(int)Math.Min(240u,Math.Max(1u,(left-8)*3)));
    left=Distance(goal);
   }
   if(left==0||left>1000000||!ds.Reader.JohtoPosition(ds.Bytes,60,684,394,0))return false;
   await states.Save(true);
   int delay=0;
   for(int attempt=0;attempt<12;attempt++){
    if(attempt>0){await states.Load(true);DoorCheck4();}
    if(delay>0)await DoorStep4(states,0,0,delay);
    if(!ds.Reader.JohtoPosition(ds.Bytes,60,684,394,0))return false;
    status.Text=UI.T("正在进门","Entering lab")+"  "+(attempt+1)+" / 12";
    await DoorStep4(states,6,5,240);
    if(!ds.Reader.JohtoPosition(ds.Bytes,61,4,14,0))return false;
    left=Distance(goal);
#if NDS_LAB
    Console.WriteLine("Lab entry wait {0}, Seed {1:X8}, left {2}",delay,ds.Seed,left);
#endif
    if(left==0)break;
    if(attempt==11)return false;
    if(left>1000000){if(delay==0)return false;delay=Math.Max(0,delay-11);}
    else delay+=Math.Min(80,(int)left*10+attempt+1);
   }
   machineOwner=ds.Id;machineSeed=(uint)ds.Seed;
   machinePreview=PredictDoor4(machineSeed);
   doorPrediction=true;
#if NDS_LAB && !NDS_ROAM_TEST
   Snapshot(await states.Screen(),401);
#endif
   return MachineMatch(Selected);
  }
  async void RunDoor4(){
   if(Working||!Machine4||direction.SelectedIndex!=0||!ds.Read()||ds.Id!=identity)return;
   doorPlan4=null;doorFailed4=false;roamBusy=true;roamStop=false;
   bool hit=false;
   string message=UI.T("未命中，请重试或按计划重启","Missed. Retry or restart.");
   try{
    LockDs(true);game.Enabled=false;run.Text=UI.T("停止","Stop");run.Enabled=true;
    guide.Text=UI.T("自动过帧中\n请勿操作模拟器","Advancing.\nLeave controls idle.");
    using(var states=new RoamStates(ds)){
     hit=await DriveDoor4(states);
     await states.Finish(hit);
    }
   }catch(OperationCanceledException){message=UI.T("已停止","Stopped");}
   catch(Exception ex){message=ex.Message;hit=false;}
   finally{
    roamBusy=false;
    if(!IsDisposed&&!Steps.IsDisposed){
     doorFailed4=!hit;if(!hit){machinePreview=null;doorPrediction=false;}
     ds.Read();LockDs(false);
     if(!hit)status.Text=message;
    }
   }
  }
  string battleNotice5;
  Process battleOwner5;
  int battleRow5;
  uint[] battleData5;
  int MissingRegi5(){
   if(version<7||data[Selected+2]!=486)return 0;
   for(int id=377;id<=379;id++){
    bool found=false;
    for(int i=2;i<8;i++){
     string member=ds.Members[i];
     if(member!=null&&member.StartsWith(id+" ",StringComparison.Ordinal)){found=true;break;}
    }
    if(!found)return id;
   }
   return 0;
  }
  bool DreamBattle5 {get{return CryBattle5&&Selected>=0&&data[Selected+2]==518;}}
  async Task<bool> ApproachDream5(RoamStates states,ulong goal,int[] reference){
   uint previous=uint.MaxValue;
   var timer=Stopwatch.StartNew();
   while(!roamStop&&!IsDisposed&&timer.Elapsed.TotalSeconds<60&&ds.Read()&&AtFieldBattle5()){
    uint left=Distance(goal);
    if(left>1000000)return false;
    int[] screen=await states.Screen();
    if(SameRegion(screen,reference,8,150,225,31,4))return left==0;
    // Require the field and both sprites. Do not press A over another dialogue.
    if(!SameRegion(screen,reference,10,8,236,120,900))return false;
    int bright=0;
    for(int p=150*256;p<181*256;p++)if((screen[p]&255)>220)bright++;
    if(bright>4000||roamStop||IsDisposed)return false;
    if(left<=4&&previous!=left){
     previous=left;
     await states.Save(true);
     if(roamStop||IsDisposed)return false;
     await states.Step(1,3);
     await states.Step(0,137);
     if(!ds.Read()||!AtFieldBattle5())return false;
     if(Distance(goal)==0&&SameRegion(await states.Screen(),reference,8,150,225,31,4))return true;
     await states.Load(true);
     if(left==0)return false;
    }
    await states.Step(0,left>12?30:6);
   }
   return false;
  }
  bool AtFieldBattle5(){
   return Selected>=0&&ds.Id==identity&&MissingRegi5()==0&&DsRecord(ds.Members[8])==null&&ds.Reader.FieldPosition5(ds.Bytes,(int)data[Selected+2],(int)data[Selected+3])!=0;
  }
  async void RunFieldBattle5(){
   if(direction.SelectedIndex!=0||offset.Value!=BattleOffset5||!ds.Read()||!AtFieldBattle5())return;
   if(CryBattle5&&(staticImage==null||!DreamBattle5&&Distance(DsGoal())!=0))return;
   battleNotice5=null;battleOwner5=ds.Child;battleRow5=Selected;battleData5=data;
   bool hit=false;
   string message=UI.T("未命中，已回退","Missed. Restored.");
   roamBusy=true;roamStop=false;
   try{
    LockDs(true);game.Enabled=false;run.Text=UI.T("停止","Stop");run.Enabled=true;
    ulong goal=DsGoal();
    using(var states=new RoamStates(ds)){
     await states.Begin();await states.Pause();await states.Save(false);
     {
      var timer=Stopwatch.StartNew();
      if(DreamBattle5&&!await ApproachDream5(states,goal,TopPixels(staticImage))){
       await states.Finish(false);
       return;
      }
      bool checkedEntry=false,whiteRoad=RouteBird5&&version==8;
      int ticksNearTarget=-1;
      while(!roamStop&&!IsDisposed&&timer.Elapsed.TotalSeconds<90&&ds.Read()&&AtFieldBattle5()){
       uint left=Distance(goal);
#if NDS_LAB
       if(left<=12||left>1000000)File.AppendAllText(Path.Combine(root,"battle.txt"),String.Format("Seed {0:X16} left {1}\n",ds.Seed,left));
#endif
       if(CryBattle5||Desert5&&(!checkedEntry||left==0)){
        int[] pixels=await states.Screen();
        bool upperCry=Swords5||version<=6&&data[Selected+2]==637||data[Selected+2]==646;
        int[] reference=TopPixels(staticImage);
        bool desertText=Desert5||RouteBird5||data[Selected+2]==571;
        if(roamStop||IsDisposed||CryBattle5&&left!=0||!(desertText?DesertText(pixels,reference):SameRegion(pixels,reference,8,upperCry?6:150,225,31,4))){
         message=UI.T("请停在图中文字页，未按 A","Check the dialogue. No input sent.");
         break;
        }
        if(!desertText&&(Swords5||CryArrow5(reference,upperCry))){
         int waited=0;
         while(!CryArrow5(pixels,upperCry)&&waited<240&&!roamStop&&!IsDisposed){
          await states.Step(0,4);waited+=4;
          if(!ds.Read()||!AtFieldBattle5()||Distance(goal)!=0)break;
          pixels=await states.Screen();
          if(!SameRegion(pixels,reference,8,upperCry?6:150,225,31,4))break;
         }
         if(roamStop||IsDisposed||!CryArrow5(pixels,upperCry)||
            !SameRegion(pixels,reference,8,upperCry?6:150,225,31,4)){
          message=UI.T("请停在图中文字页，未按 A","Check the dialogue. No input sent.");
          break;
         }
        }
        checkedEntry=true;
       }
       if(left>1000000){
        message=UI.T("已跳过目标，未按 A，已回退","Skipped target. No input. Restored.");
        break;
       }
       if(left>0){
        status.Text=UI.T("剩余帧数  ","Advance by  ")+left;
        int step=left>60?30:left>12?4:1;
        // Keep the original rollback point. A second, temporary point lets us
        // replay the last two ticks if sand advances during the button press.
        if(whiteRoad&&left<=12&&ticksNearTarget<0){
         await states.Save(true);
         ticksNearTarget=0;
        }
        await states.Step(0,step);
        if(ticksNearTarget>=0)ticksNearTarget+=step;
        continue;
       }
       for(int early=0;early<=Math.Max(0,Math.Min(2,ticksNearTarget))&&!roamStop&&!IsDisposed;early++){
        if(early>0){
         await states.Load(true);
         if(ticksNearTarget>early)await states.Step(0,ticksNearTarget-early);
         if(!ds.Read()||!AtFieldBattle5()||Distance(goal)>12||
            !DesertText(await states.Screen(),TopPixels(staticImage))||roamStop||IsDisposed)break;
        }
#if NDS_LAB
        Console.WriteLine(early==0?"Battle A {0:X16}":"Retry "+early+" A {0:X16}",ds.Seed);
#endif
        await states.Step(1,3);
        bool retry=false;
        for(int i=0;i<(Mushroom5?30:90)&&!roamStop&&!IsDisposed;i++){
         await states.Step(0,10);
         if(!ds.Read()||ds.Id!=identity)break;
         string actual=DsRecord(ds.Members[8]);
         if(actual==null)continue;
#if NDS_LAB
         File.AppendAllText(Path.Combine(root,"battle.txt"),String.Format("Result {0:X16} {1} expected PID {2:X8}\n",ds.Seed,actual,data[Selected+1]));
#endif
         var opponent=ds.Members[8].Split();
         bool candidate=opponent[0]==data[Selected+2].ToString()&&opponent[2]==data[Selected+3].ToString()&&
             opponent[3]==PartyIvs(data[Selected+5]).ToString();
         hit=candidate&&opponent[1]==data[Selected+1].ToString();
         if(hit)verifiedDs=actual;
         retry=!hit&&whiteRoad&&candidate;
         break;
        }
        if(!retry)break;
       }
       break;
      }
     }
     await states.Finish(hit);
     if(roamStop&&!hit)message=UI.T("已停止，已回退","Stopped. Restored.");
    }
   }catch(Exception ex){message=ex.Message;hit=false;}
   finally{
    roamBusy=false;
    if(!IsDisposed&&!Steps.IsDisposed){
     battleNotice5=hit?null:message;
     ds.Read();LockDs(false);
     status.Text=hit?VerifiedText:message;
    }
   }
  }
  void SubmitDs(){
   if(roamBusy){roamStop=true;run.Enabled=false;return;}
   if(continue4!=null&&!continue4.Matched){
    if(Working){FinishContinue4(UI.T("已停止","Stopped"));return;}
    if(ds.Child==null){
     autoLaunch4=true;
     try{LaunchDsPlan();}finally{autoLaunch4=false;}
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
   if(Roam5){RunRoam5();return;}
   if(FieldBattle5){RunFieldBattle5();return;}
   if(PlatinumCase4){RunCase4(false);return;}
   if(Machine4&&ds.Reader.InNewBarkTown(ds.Bytes)){RunDoor4();return;}
   if(BwStarter&&autoSave.Checked){
    uint remaining=Distance(DsGoal());
    if(remaining>0&&remaining<=1000000){AdvanceBySaving(remaining);return;}
   }
   if(checkingChoice)return;
   if(Starter5&&!BwChoice||(Fossil5||Zorua5||RouteEgg5||Bridge5||OfficeGift5||Ferris5)&&!GiftPrompt5)return;
   if(CheckScreen){CheckDsScene();return;}
   StartDsInput();
  }
  void StartDsInput(){
   ds.Child.Refresh();var window=ds.Window;
   if(window==IntPtr.Zero||IsIconic(window)){status.Text=UI.T("请先恢复模拟器窗口","Restore the emulator window.");return;}
   // A gift is confirmed immediately with a window-specific message at the exact PID frame.
   // A delayed input must retain foreground focus throughout the wait.
   if(!ImmediateDs&&GetForegroundWindow()!=window)SetForegroundWindow(window);
   if(!ds.Read()||!CanReceive4()||StarterScene4&&ds.Members[2]!="-"||(Gift5||Starter5)&&!CanReceive5()||
      ds.Id!=identity||Distance(DsGoal())>(BwStarter||ImmediateDs?0u:1000000u)||(!ImmediateDs&&GetForegroundWindow()!=window)){
    status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");RefreshDs();return;
   }
   dsWindow=window;previousLeft=Distance(DsGoal());waiting=previousLeft!=0;LockDs(true);
   WaitDs();
  }
  bool ImmediateDs {get{return Gift5||CheckScreen;}}
  void WaitDs(){
   if((!ImmediateDs&&GetForegroundWindow()!=dsWindow)||ds.Window!=dsWindow||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("窗口或训练家变化，已停止","Focus or trainer changed.");return;
   }
   uint left=Distance(DsGoal());
#if NDS_LAB
   Console.WriteLine("WaitDs left={0} prev={1} waiting={2} seed={3:X8} target={4:X8}",left,previousLeft,waiting,ds.Seed,DsGoal());
#endif
   if(left>previousLeft){LockDs(false);status.Text=UI.T("错过目标，未按键","Target passed. No input sent.");return;}
   previousLeft=left;
   if(left>0){
    int interval=left<16?1:left<128?30:100;
    if(dsTimer.Interval!=interval)dsTimer.Interval=interval;
    status.Text=Five?UI.T("剩余帧数  ","Advance by  ")+left:InputFrame4(left);
    live.Text=LiveDs();return;
   }
   if(!ds.Read()||ds.Id!=identity||Distance(DsGoal())!=0||!CanReceive4()||(Gift5||Starter5)&&!CanReceive5()){
    LockDs(false);status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");return;
   }
   if(CryBattle4&&JohtoLegend4&&!ds.Reader.ReadyForJohtoLegend(ds.Bytes,data[Selected+2])||SurfBattle4&&!ds.Reader.ReadyForSurfBattle(ds.Bytes,data[Selected+2])||CryBattle4&&data[Selected+2]==101&&!ds.Reader.ReadyForElectrode(ds.Bytes)||FloorTrap4&&(direction.SelectedIndex!=1||!ds.Reader.ReadyForTrap(ds.Bytes,data[Selected+2]))||TowerRelease4&&(direction.SelectedIndex!=3||ds.Reader.TowerExtraAdvances(ds.Bytes,data[Selected+2],(uint)ds.Seed)!=0)||ReleaseUnavailable4||BirdRelease4&&!ds.Reader.BirdSequenceReady(ds.Bytes,data[Selected+2],(uint)ds.Seed)){
    LockDs(false);status.Text=UI.T("状态已变，未按键","State changed. Input cancelled.");return;
   }
   if(CryBattle4&&DsRecord(ds.Members[8])!=null){
    LockDs(false);status.Text=UI.T("已在战斗中，未按 A","Already in battle. No input sent.");return;
   }
   if(Machine4&&!ds.Reader.FacingJohtoMachine(ds.Bytes)){
    LockDs(false);status.Text=UI.T("请关闭菜单并面朝机器，未按 A","Close the menu and face the machine. No input sent.");return;
   }
   if(Aide4&&ds.Reader.AidePrompt4(ds.Bytes)==0){
    LockDs(false);status.Text=UI.T("对话已变化，未按 A","Dialogue changed. No input sent.");return;
   }
   if(GameCorner4&&ds.Reader.GameCornerPrize4(ds.Bytes)!=data[Selected+2]){
    LockDs(false);status.Text=UI.T("请核对兑换的宝可梦，未按 A","Check the selected prize. No input sent.");return;
   }
   if(Primo4&&ds.Reader.PrimoEgg4(ds.Bytes)!=data[Selected+2]){
    LockDs(false);status.Text=UI.T("请核对所选的蛋，未按 A","Check the selected Egg. No input sent.");return;
   }
   waiting=false;dsTimer.Interval=150;PressDs(dsWindow);
  }
  // A fixed wall-clock pulse can fall between emulator frames. Hold a
  // single keydown until the emulator samples A, never tap a second time.
  async Task HoldMachineA(Process child,int job){
   var watch=Stopwatch.StartNew();
   try{
    using(var memory=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+child.Id,MemoryMappedFileRights.Read))
    using(var view=memory.CreateViewAccessor(0,16,MemoryMappedFileAccess.Read)){
     ulong start=view.ReadUInt64(8);
     while(job==machineRun&&ds.Child==child&&!IsDisposed&&!child.HasExited&&watch.ElapsedMilliseconds<240){
      await Task.Delay(8);
      ulong cursor=view.ReadUInt64(8);
      if(cursor>>48!=0x4454||cursor>>32!=start>>32)break;
      if(unchecked((uint)cursor-(uint)start)<3)continue;
      ulong sample=view.ReadUInt64(0);
      if(sample>>48==0x4453&&((sample>>32)&1)!=0)break;
     }
    }
   }catch(IOException ex){Debug.WriteLine(ex);}
   catch(UnauthorizedAccessException ex){Debug.WriteLine(ex);}
   catch(InvalidOperationException ex){Debug.WriteLine(ex);}
  }
  async void PressDs(IntPtr window){
   int job=++machineRun;
   var child=ds.Child;
   bool machine=Machine4;
   if(machine){machineSeed=(uint)ds.Seed;machineOwner=ds.Id;machinePreview=null;doorPrediction=false;}
   if(Gift5||Starter5){
    giftQuery5=query;giftRow5=Selected;giftOwner5=ds.Id;giftCount5=ds.Reader.PartyCount5(ds.Bytes);
    if(Ferris5)SnapshotFerris();
   }
   if(GiftEgg4||GiftScene4)giftCount4=ds.Reader.PartyCount4(ds.Bytes);
   var slots=ResultSlots();oldMembers.Clear();
   for(int i=CryBattle4?8:2;i<=8;i++)oldMembers.Add(DsRecord(slots[i]));
   Keys key=ds.Keys[new[]{0,6,7,5,4}[direction.SelectedIndex]];
   int scan=1|((int)MapVirtualKey((uint)key,0)<<16);
   if(ds.Child.HasExited||ds.Window!=window||(!ImmediateDs&&GetForegroundWindow()!=window)||
      !PostMessage(window,0x100,(IntPtr)key,(IntPtr)scan)){
    LockDs(false);status.Text=UI.T("未能按键","Input failed.");return;
   }
   try{
#if NDS_LAB
    Console.WriteLine("Sent "+(TowerRelease4?"Left":FloorTrap4?"Up":"A")+" at {0:X8} waiting={1} party before={2}",ds.Seed,waiting,ds.Members[2]);
#endif
    verifyBy=DateTime.UtcNow.AddSeconds(60);
    status.Text=UI.T("已按键，等待结果","Waiting for the outcome.");rail.Index=2;
    if(machine)guide.Text=UI.T("正在核对三只的结果\n请稍候","Checking all three.\nPlease wait.");
    if(Starter5)guide.Text=UI.T("显示已获得后\n再按一次 A\n等待队伍更新","After receiving,\npress A once more.\nWait for the party.");
    if(machine)await HoldMachineA(child,job);
    else await System.Threading.Tasks.Task.Delay(52);
   }finally{
    if(ds.Child!=null&&!ds.Child.HasExited&&ds.Window==window)PostMessage(window,0x101,(IntPtr)key,new IntPtr(unchecked(scan|(int)0xc0000000)));
   }
   if(!machine||!Working||IsDisposed||job!=machineRun)return;
   try{await CheckMachine4(job,child);}
   catch(IOException ex){Debug.WriteLine(ex);}
   catch(InvalidOperationException ex){Debug.WriteLine(ex);}
   catch(UnauthorizedAccessException ex){Debug.WriteLine(ex);}
   if(!IsDisposed&&Working&&job==machineRun){
    LockDs(false);UpdateChoice4();
    status.Text=UI.T("未能核对三只，请自行查看或读档","Could not verify. Check manually or reload.");
   }
  }
  void PollDs(){
   if(roamBusy||saving||restarting5||checkingChoice)return;
   if(DsPressHeld)return;
   // A late close after a restart timeout belongs to the previous session.
   // Keep the selected row and wait for an explicit launch in that case.
   if(restartChild!=null&&ds.Child==restartChild&&restartChild.HasExited){
    if(pilot.Home.DsClosing)return;
    DetachRestartChild();RefreshDs();
   }
   if(ds.Child==null&&Visible&&pilot.Home!=null){
    var running=pilot.Home.GetRunningDs(GamePath);
    if(running!=null){BindSession(running);RefreshDs();return;}
   }
   if(ds.Child==null){
#if !NDS_LAB
    if(Visible){if(waitingForExit!=(dsClock.HasValue&&pilot.Home.DsRunning))RefreshDs();group.Plan(this,Steps,dsFollow.Checked);}
#endif
    return;
   }
   if(ds.Child.HasExited){Working=false;Close();return;}
#if !NDS_LAB
   if(!Visible)return;
   Place(ds.Child,dsFollow,Steps,!Working);
#endif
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
   if(casePlan4!=null&&casePlan4==continue4&&ready&&!Working){
    casePlan4=null;
    if(PlatinumCase4&&ds.Id==identity&&ds.Members[2]=="-"&&continue4.Matched&&
       query[4]==continue4.Seed&&Distance(DsGoal())<=1000000){RunCase4(true);return;}
   }
   if(!Working)return;
   if(!ready||DateTime.UtcNow>verifyBy||ds.Id!=identity){
    LockDs(false);status.Text=UI.T("未能核对结果","Could not verify.");return;
   }
   if(Machine4)return; // CheckMachine4 verifies the preview, never a pickup.
   var slots=ResultSlots();
   for(int i=CryBattle4?8:DsStatic||Eggs?2:8;i<=(Eggs?7:8);i++){
    if(CryBattle4&&!Opponent4(slots[i]))continue;
    string record=DsRecord(slots[i]);
    if(record==null)continue;
    int j=Selected;if(j<0)break;
    if(Gift5||Starter5){
     if(i!=NewGiftSlot5(j)||!OwnPartyMember(slots[i]))continue;
    }else if(oldMembers.Contains(record))continue;
    if(StarterScene4&&(i!=2||!OwnPartyMember(slots[i])))continue;
    if((GiftScene4||GiftEgg4)&&!OwnPartyMember(slots[i]))continue;
    uint dexId=data[j+2],pid=data[j+1];
    int packed=PartyIvs(data[j+5]);
    if(CryBattle4&&record!=dexId+" "+pid+" "+packed){
     LockDs(false);
     status.Text=RoamerRelease4?UI.T("未命中，请读回游走前即时存档","Missed. Reload before release."):UI.T("未命中，请读回战斗前即时存档","Missed. Reload before battle.");
     return;
    }
    if((Gift5||Starter5)&&i<8&&record.StartsWith(dexId+" ")){
     var fields=slots[i].Split();
     uint actualPid,trainer;
     if(fields.Length<30||!uint.TryParse(fields[1],out actualPid)||!uint.TryParse(fields[29],out trainer))continue;
     int shinyType=ShinyType(actualPid,trainer);
     if(actualPid==pid&&trainer==GiftTrainer5){
      bool exact=packed.ToString()==fields[3];
      if(exact)verifiedDs=record;
      LockDs(false);
      if(exact)fieldSound.Hit(this,ds.Code,pilot.Home.DsChannel);
      return;
     }
     LockDs(false);
     status.Text=UI.T("未命中  PID ","Missed  PID ")+actualPid.ToString("X8")+
      (shinyType==0?"":shinyType==1?UI.T("  星星","  Star"):UI.T("  方块","  Square"));
     return;
    }
    if(record!=dexId+" "+pid+" "+packed)continue;
    if(DsStatic)verifiedDs=record;
    LockDs(false);fieldSound.Hit(this,ds.Code,pilot.Home.DsChannel);status.Text=VerifiedText;return;
   }
  }
 }
}
