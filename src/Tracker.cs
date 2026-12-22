using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class Pilot {
 const int TrackerHeight=234;
 TeamPanel team;
 Form trackerHost;
 bool HasTracker(Form form){return team!=null&&!team.IsDisposed&&team.Parent==form;}
 void RefreshTrackerLayout(){
  if(field!=null&&!field.IsDisposed)field.LayoutSteps();
  if(layoutIds!=null)layoutIds();
  if(layoutStatic!=null)layoutStatic();
 }
 void FollowTracker(Form form){
  if(team==null||team.IsDisposed)return;
  if(trackerHost!=null)trackerHost.Hide();
  team.Dock=DockStyle.Bottom;team.Height=TrackerHeight;
  form.Controls.Add(team);team.BringToFront();
  RefreshTrackerLayout();
 }
 void CloseTracker(){
  if(team==null)return;
  team.Dispose();team=null;
  if(trackerHost!=null){var host=trackerHost;trackerHost=null;host.Dispose();}
  if(bridgeDir!=null)try{File.Delete(Path.Combine(bridgeDir,"team"));}catch(IOException){}
  RefreshTrackerLayout();
 }
 void ShowTracker(){
  if(team==null||team.IsDisposed){
   team=new TeamPanel(romCode);
   team.ClosePanel=CloseTracker;
   File.WriteAllText(Path.Combine(bridgeDir,"team"),"1");
  }
  foreach(var form in new[]{battle==null?null:battle.Steps,field==null?null:field.Steps,staticTools,
                            pairs==null?null:pairs.Steps,automation}){
   if(form==null||form.IsDisposed||!form.Visible)continue;
   FollowTracker(form);form.WindowState=FormWindowState.Normal;form.Activate();return;
  }
  if(trackerHost==null||trackerHost.IsDisposed){
   trackerHost=new Form{Text="Ironmon Tracker",Icon=Icon,ClientSize=new Size(328,TrackerHeight),
     FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,BackColor=team.BackColor};
   trackerHost.FormClosed+=(o,e)=>{
    if(trackerHost==o){trackerHost=null;CloseTracker();}
   };
   Attach(trackerHost);
  }
  team.Dock=DockStyle.Fill;trackerHost.Controls.Add(team);
  if(!trackerHost.Visible)trackerHost.Show();
  trackerHost.WindowState=FormWindowState.Normal;DockVisible();trackerHost.Activate();
 }
 internal sealed partial class TeamPanel:Panel {
  public Action ClosePanel;
  readonly string badgeFamily;
  static string Asset(string name){return Resource(@"assets\ironmon\"+name);}
  static string[] Names(string name){return File.ReadAllLines(Resource(@"assets\gen3\"+name+(UI.English?"_en":"_zh")+".txt"));}
  readonly string[] species=Names("species"),moves=Names("moves"),abilities=Names("abilities");
  internal string CaptureMove(int id){return id>0&&id<moves.Length?moves[id]:"#"+id;}
  readonly string[] stats,info,items;
  readonly byte[] genderRatios,moveClasses;
  static readonly byte[] maleIcon={7,3,53,72,132,132,72,48},femaleIcon={112,136,136,136,112,32,112,32};
  static readonly byte[] physicalIcon={146,84,56,254,56,84,146},specialIcon={56,68,146,170,146,68,56};
  string[] partyGenders=new string[0];
  int MonGender(long[] mon){
   if(generation>=6){
    int slot=mon==null?-1:Array.IndexOf(slots,mon);
    if(slot<0||slot>=7||partyGenders.Length<=slot+1)return 255;
    string sex=partyGenders[slot+1];
    return sex=="0"?0:sex=="254"?254:255;
   }
   if(mon==null||mon[0]<1||mon[0]>genderRatios.Length)return 255;
   int ratio=genderRatios[mon[0]-1];
   if(ratio==255||ratio==254||ratio==0)return ratio;
   return (mon[1]&255)<ratio?254:0;
  }
  int DamageClass(int move,int type){
   if(move<1||move>moveClasses.Length)return 0;
   if(generation==3&&(move==237||move==311))return type<9?1:2;
   return moveClasses[move-1];
  }
  readonly bool ds;
  readonly int[] icons;
  readonly int generation;
  long[] bag;
  bool bagOpen,statsOpen;
  enum ViewPage { Home, Menu, Profile, Defense, Coverage, Party, History, Seen, Battle, Map, Catch }
  ViewPage page;
  bool hoenn,kanto;
  int partner=-1,thirdPartner=-1,enemyLeft=1,enemyRight=2;
  readonly int[] catchRates=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\gen3\rates.txt")),int.Parse);
  bool showCatchRate;
  uint[] catchState;
  double BallPercent(uint[] model,int id){
   return Math.Pow(Math.Min(1,BattleWindow.CatchThreshold(model,id,alreadyCaught,rateBase)/65536.0),4)*100;
  }
  int rateBase,hpAdjust;
  bool alreadyCaught;
  long[] stock;
  void ReadCatch(string line,string inventory){
   var old=catchState;catchState=null;stock=null;
   if(line==null||slots[6]==null)return;
   var fields=line.Split(' ');
   var values=new uint[14];
   if(fields.Length!=16||fields[15].Length!=98)return;
   for(int i=0;i<14;i++)if(!uint.TryParse(fields[1+i],out values[i]))return;
   if(values[0]!=slots[6][1]||values[1]!=slots[6][0]||values[2]==0||values[2]>values[3]||values[3]>1024)return;
   int dex=int.Parse(stats[values[1]-1].Split()[0]);
   if(dex<=0||dex>=catchRates.Length||dex>392)return;
   byte bits;
   if(!byte.TryParse(fields[15].Substring((dex-1)/8*2,2),System.Globalization.NumberStyles.HexNumber,null,out bits))return;
   alreadyCaught=(bits&(1<<((dex-1)%8)))!=0;
   rateBase=catchRates[dex];
   if(old==null||old[0]!=values[0])hpAdjust=0;
   catchState=values;
   long[] counts;
   if(inventory!=null&&Numbers(inventory.Substring(6).Split(' '),out counts)&&counts.Length==12&&Array.TrueForAll(counts,n=>n>=0&&n<=999))stock=counts;
  }
  void DrawCatch(Action<string,int,int,string> text,Action<int,int,int,int,string> box,int w){
   var model=(uint[])catchState.Clone();
   int max=(int)model[3];
   model[2]=(uint)Math.Max(1,Math.Min(max,(int)model[2]+(int)Math.Round(max*hpAdjust/100.0,MidpointRounding.AwayFromZero)));
   string white="FFFFFF",gold="FFE464",dim="B9B9C0";
   text(species[int.Parse(stats[model[1]-1].Split()[0])-1]+"  Lv."+model[4],8,38,gold);
   text(UI.T("回合 ","Turn ")+(model[8]+1),w/2,38,dim);
   text(UI.T("返回","Back"),w-42,38,gold);
   text((hpAdjust==0?"":UI.T("预估 ","Est. "))+"HP "+model[2]+"/"+max+"  "+UI.T("正常|麻痹|睡眠|冰冻|灼伤|中毒|濒死","OK|PAR|SLP|FRZ|BRN|PSN|FNT").Split('|')[Status(slots[6])],8,60,hpAdjust==0?white:gold);
   for(int i=0;i<3;i++){
    int x=w-142+i*46;
    box(x,55,43,22,hover==71+i?"41414A":"28282B");
    text(i==0?"-10%":i==2?"+10%":UI.T("实际","Live"),x+9,60,i==1&&hpAdjust==0?gold:white);
   }
   var ids=new List<int>();
   var rates=new double[13];
   for(int id=1;id<=12;id++){
    if((id==5)!=(model[11]>0))continue;
    ids.Add(id);
    rates[id]=BallPercent(model,id);
   }
   ids.Sort((a,b)=>{
    int order=stock==null?0:(stock[b-1]>0).CompareTo(stock[a-1]>0);
    if(order==0)order=rates[b].CompareTo(rates[a]);
    return order==0?a.CompareTo(b):order;
   });
   for(int i=0;i<ids.Count;i++){
    int id=ids[i],x=5+(i/6)*(w/2),y=98+i%6*22;
    if(i%6==0){
     text(UI.T("球种","Ball"),x+2,81,dim);text(UI.T("数量","Bag"),x+w/2-86,81,dim);text(UI.T("捕获率","Rate"),x+w/2-51,81,dim);
    }
    bool owned=stock!=null&&stock[id-1]>0;
    box(x,y,w/2-8,21,owned?"30363A":"212123");
    text(Item(id),x+2,y+4,owned?white:dim);
    text(id==5||stock==null?"—":stock[id-1].ToString(),x+w/2-84,y+4,dim);
    text(rates[id].ToString("0.00")+"%",x+w/2-55,y+4,owned?gold:white);
   }
  }
  bool showNickname;
  readonly string[] nicknames=new string[6];
  static readonly Dictionary<string,string> alphabet=ReadAlphabet();
  static Dictionary<string,string> ReadAlphabet(){
   var result=new Dictionary<string,string>();
   foreach(var line in File.ReadAllLines(Asset("nicknames.txt")))
    if(line.Length>=8)result[line.Substring(0,5)]=line.Substring(6,line.Length-7);
   return result;
  }
  static string DecodeName(string value){
   if(value.Length<5||value.Length>41||value.Length%4!=1)return "";
   var name=new System.Text.StringBuilder();
   for(int i=1;i<value.Length;i+=4){
    string code=value.Substring(i,4),letter;
    if(!alphabet.TryGetValue(value[0]+code,out letter)){
     if(value[0]=='J'&&alphabet.TryGetValue("L"+code,out letter)){}
     else if(value[0]=='U'){
      ushort n;
      if(!ushort.TryParse(code,System.Globalization.NumberStyles.HexNumber,null,out n)||char.IsControl((char)n)||char.IsSurrogate((char)n))return "";
      letter=((char)n).ToString();
     }else return "";
    }
    name.Append(letter);
   }
   return name.ToString().Trim();
  }
  string DisplayName(int slot,int dex){
   return showNickname&&slot>=0&&slot<6&&!String.IsNullOrEmpty(nicknames[slot])?nicknames[slot]:species[dex-1];
  }
  int[] mapInfo;
  readonly Timer footerTimer=new Timer();
  bool pedometer,showRoute=true,rotateStages=true;
  int battleStat=-1,enemyMove,damageTaken;
  bool rotateDamage=true;
  bool DamageView{get{return (hoenn||kanto)&&StageView&&rotateDamage&&rotation!=0&&battleStat==5&&damageTaken>0;}}
  readonly List<string> fieldEffects=new List<string>();
  string weatherCaption;
  int fieldPage;
  readonly Dictionary<int,int> fieldMoves=new Dictionary<int,int>();
  bool rotateField=true,hasWeather;
  readonly int[] firstEffect=new int[6];
  void AddEffect(int position,string text){
   if(firstEffect[position]<0)firstEffect[position]=fieldEffects.Count;
   fieldEffects.Add(text);
  }
  int SummaryIndex{
   get{
    int index=pick==lead?0:pick==6?1:pick==partner?2:pick==7?3:-1;
    if(index<0)return -1;
    return firstEffect[index]>=0?firstEffect[index]:firstEffect[4+index%2];
   }
  }
  string FieldSummary{
   get{
    if(!rotateField||rotation==0||weatherCaption==null||!StageView)return null;
    int index=SummaryIndex;
    if(index<0&&generation==5&&fieldEffects.Count>0)return fieldEffects[0];
    if(index<0)return hasWeather?weatherCaption:null;
    string text=fieldEffects[index];
    return text.Substring(text.IndexOf("    ",StringComparison.Ordinal)+4);
   }
  }
  void ReadSides(string line){
   long[] values;
   int width=generation==4?9:5;
   if(line==null||!Numbers(line.Substring(12).Split(' '),out values)||values.Length!=width*2)return;
   int[] ids={115,113,191,219,54,446,366,390,381};
   int wall=generation==4?7:5;
   int[] limits={wall,wall,3,5,5,1,3,2,5};
   for(int i=0;i<values.Length;i++){
    int move=ids[i%width];
    if(values[i]<=0||values[i]>limits[i%width])continue;
    string side=i<width?UI.T("我方","Ally"):UI.T("对手","Foe");
    string unit=move==191||move==390?UI.T(" 层",values[i]==1?" layer":" layers"):UI.T(" 回合",values[i]==1?" turn":" turns");
    fieldMoves.Add(fieldEffects.Count,move);
    AddEffect(4+i/width,side+"    "+moves[move]+(move==446?"":" · "+values[i]+unit));
   }
  }
  void ReadVolatile(string line,string[] positions){
   long[] data;
   int width=generation==4?16:11;
   if(line==null||!Numbers(line.Substring(9).Split(' '),out data)||data.Length!=width*positions.Length||
      Array.Exists(data,v=>v<0||v>uint.MaxValue))return;
   for(int i=0;i<positions.Length;i++){
    int p=width*i;
    long bits=data[p];
    Action<int,string> add=(id,extra)=>{
     if(id>0)fieldMoves.Add(fieldEffects.Count,id);
     AddEffect(i,positions[i]+"    "+(id>0?moves[id]:"")+extra);
    };
    Func<long,string> source=idx=>idx<positions.Length?" ← "+positions[idx]:"";
    Func<long,string> turns=n=>" · "+n+UI.T(" 回合",n==1?" turn":" turns");
    if((bits&4)!=0)add(73,source(bits&3));
    if((bits&24)!=0)add(199,source(data[p+10]));
    if((bits&32)!=0&&data[p+5]<=3)add(195,turns(1+data[p+5]));
    if((bits&64)!=0)add(0,UI.T("空中","Airborne"));
    if((bits&128)!=0)add(0,UI.T("地下","Underground"));
    if((bits&262144)!=0)add(0,UI.T("水下","Underwater"));
    if((bits&256)!=0)add(107,"");
    if((bits&512)!=0)add(268,"");
    if((bits&1024)!=0)add(275,"");
    if((bits&6144)!=0)add(281,"");
    if((bits&8192)!=0)add(286,"");
    if((bits&16384)!=0)add(288,"");
    if((bits&65536)!=0)add(300,"");
    if((bits&131072)!=0)add(346,"");
    if(generation==4){
     if((bits&(1<<21))!=0)add(380,"");
     if((bits&(1<<22))!=0)add(357,"");
     if((bits&(1<<23))!=0)add(379,"");
     if((bits&(1<<24))!=0)add(392,"");
     if((bits&(1<<28))!=0)add(293,"");
     if((bits&(1<<29))!=0)add(467,"");
     int[] timed={50,227,393,377,373};
     for(int j=0;j<timed.Length;j++){
      long duration=data[p+11+j];
      if(duration<=0||duration>(j<2?7:5))continue;
      long move=j<2?data[p+1+j]:0;
      add(timed[j],turns(duration)+(move>0&&move<=467?" · "+moves[move]:""));
     }
    }else for(int j=1;j<=2;j++)if(data[p+j]>0&&data[p+j]<=354)add(j==1?50:227," · "+moves[data[p+j]]);
    if(data[p+3]>0&&data[p+3]<=255)add(182," ×"+data[p+3]);
    if(data[p+4]>0&&data[p+4]<=3)add(254," ×"+data[p+4]);
    if(data[p+6]>0&&data[p+6]<=5)add(210," ×"+data[p+6]);
    if(data[p+7]>0&&data[p+7]<=5&&(data[p+8]==205||data[p+8]==301))add((int)data[p+8],turns(data[p+7]));
    if(data[p+9]>0&&data[p+9]<=(generation==4?5:2))add(269,turns(data[p+9]));
   }
  }
  void ReadDelayed(string line,string[] positions){
   long[] data;
   if(line==null||!Numbers(line.Substring(8).Split(' '),out data)||data.Length!=6*positions.Length||
      Array.Exists(data,v=>v<0||v>65535))return;
   for(int i=0;i<positions.Length;i++){
    int p=i*6;
    Action<int,long,string> add=(move,count,source)=>{
     fieldMoves.Add(fieldEffects.Count,move);
     string time=count==0?"":" · "+count+UI.T(" 回合",count==1?" turn":" turns");
     AddEffect(i,positions[i]+"    "+moves[move]+time+source);
    };
    if(data[p]>0&&data[p]<=3&&(data[p+2]==248||data[p+2]==353)){
     long from=data[p+1];
     add((int)data[p+2],data[p],from<positions.Length?" ← "+positions[from]:"");
    }
    if(data[p+3]>0&&data[p+3]<=2){
     long slot=data[p+4];
     add(273,data[p+3],slot<6?UI.T(" ← 队伍 "," ← Slot ")+(slot+1):"");
    }
    if(data[p+5]==1)add(282,0,"");
   }
  }
  string FieldAction(){
   int lastPage=1+Math.Max(0,fieldEffects.Count-1)/6;
   return fieldPage==0?UI.T("场上状态 ›","Effects ›"):fieldPage==lastPage?UI.T("招式 ›","Moves ›"):UI.T("下一页 ›","Next ›");
  }
  void ReadField(string line,string sides,string effects,string delayed){
   for(int i=0;i<firstEffect.Length;i++)firstEffect[i]=-1;
   fieldMoves.Clear();
   fieldEffects.Clear();weatherCaption=null;weatherElement=0;hasWeather=false;
   long[] values;
   if(generation==5&&line!=null&&line.StartsWith("field5 ")&&Numbers(line.Substring(7).Split(' '),out values)&&
      values.Length==6&&Array.FindIndex(values,0,4,v=>v<0||v>5)<0&&
      values[4]>=0&&values[4]<=4&&values[5]>=0&&(values[5]<=8||values[5]==255)&&
      (values[4]==0)==(values[5]==0)&&Array.Exists(values,v=>v>0)){
    int[] rooms={433,356,472,478};
    for(int i=0;i<rooms.Length;i++){
     if(values[i]==0)continue;
     fieldMoves.Add(fieldEffects.Count,rooms[i]);
     fieldEffects.Add(moves[rooms[i]]+" · "+values[i]+UI.T(" 回合",values[i]==1?" turn":" turns"));
    }
    int sky=(int)values[4];
    hasWeather=sky!=0;
    weatherElement=sky==1?9:sky==2?10:sky==3?14:sky==4?5:0;
    weatherCaption=sky==1?UI.T("大晴天","Sun"):sky==2?UI.T("下雨","Rain"):sky==3?UI.T("冰雹","Hail"):
     sky==4?UI.T("沙暴","Sandstorm"):UI.T("场上状态","Field effects");
    if(hasWeather&&values[5]!=255)weatherCaption+=" · "+values[5]+UI.T(" 回合",values[5]==1?" turn":" turns");
    fieldPage=Math.Min(fieldPage,1);
    return;
   }
   if(generation==4&&line!=null&&line.StartsWith("field4 ")&&Numbers(line.Substring(7).Split(' '),out values)&&
      values.Length==2&&values[0]>=0&&values[0]<0x80000&&values[1]>=0&&values[1]<=8){
    int mask=(int)values[0],sky=mask&255;
    hasWeather=(mask&0x80ff)!=0;
    weatherElement=sky>=64?14:sky>=16?9:sky>=4?5:sky>0?10:0;
    weatherCaption=sky>=64?UI.T("冰雹","Hail"):sky>=16?UI.T("大晴天","Sun"):sky>=4?UI.T("沙暴","Sandstorm"):sky>0?UI.T("下雨","Rain"):(mask&32768)!=0?UI.T("大雾","Fog"):UI.T("无特殊天气","Clear");
    if((sky&85)!=0&&values[1]>0)weatherCaption+=" · "+values[1]+UI.T(" 回合"," turns");
    foreach(int id in new[]{356,433}){
     int turns=id==356?(mask>>12)&7:mask>>16;
     if(turns==0)continue;
     fieldMoves.Add(fieldEffects.Count,id);
     fieldEffects.Add(moves[id]+" · "+turns+UI.T(" 回合"," turns"));
    }
    ReadSides(sides);
    bool doubles=delayed!=null&&delayed.Split(' ').Length==25;
    var sides4=doubles?UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|'):UI.T("我方|对手","Ally|Foe").Split('|');
    ReadDelayed(delayed,sides4);
    ReadVolatile(effects,sides4);
    fieldPage=Math.Min(fieldPage,Math.Max(1,(fieldEffects.Count+5)/6));
    return;
   }
   if(line==null||!(hoenn||kanto)||!Numbers(line.Substring(13).Split(' '),out values)||
      (values.Length!=4&&values.Length!=6)||Array.Exists(values,v=>v<0||v>uint.MaxValue)||values[0]>255||values[1]>255){
    fieldPage=0;return;
   }
   int weather=(int)values[0];hasWeather=weather!=0;
   weatherElement=weather>=128?14:weather>=32?9:weather>=8?5:weather>0?10:0;
   weatherCaption=weather>=128?UI.T("冰雹","Hail"):weather>=32?UI.T("大晴天","Sun"):weather>=8?UI.T("沙暴","Sandstorm"):weather>0?UI.T("下雨","Rain"):UI.T("无特殊天气","Clear");
   if(weather!=0&&(weather&0x56)==0&&values[1]>0)weatherCaption+=" · "+values[1]+UI.T(" 回合"," turns");
   ReadSides(sides);
   string[] positions=values.Length==4?UI.T("我方|对手","Ally|Foe").Split('|'):UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|');
   ReadDelayed(delayed,positions);
   int[] moveIds={116,144,0,99,164,194,0,171,174,193,111,259};
   for(int i=2;i<values.Length;i++){
    long bits=values[i];
    Action<string> add=text=>AddEffect(i-2,positions[i-2]+"    "+text);
    if((bits&7)!=0)add(UI.T("混乱","Confusion"));
    if((bits&112)!=0){fieldMoves.Add(fieldEffects.Count,253);add(moves[253]);}
    if((bits&768)!=0)fieldMoves.Add(fieldEffects.Count,117);
    if((bits&768)!=0)add(moves[117]+" · "+((bits>>8)&3)+UI.T(" 回合"," turns"));
    else if((bits&4096)!=0)add(UI.T("必须继续攻击","Locked into move"));
    if((bits&57344)!=0)add(UI.T("束缚","Bound"));
    if((bits&983040)!=0)add(UI.T("着迷","Infatuated"));
    for(int j=0;j<moveIds.Length;j++)if((bits&(1L<<(20+j)))!=0){
     if(moveIds[j]!=0)fieldMoves.Add(fieldEffects.Count,moveIds[j]);
     add(moveIds[j]!=0?moves[moveIds[j]]:j==2?UI.T("无法行动","Cannot act"):UI.T("无法逃走","Cannot escape"));
    }
   }
   ReadVolatile(effects,positions);
   fieldPage=Math.Min(fieldPage,Math.Max(1,(fieldEffects.Count+5)/6));
  }
  void ReadAttack(string line){
   enemyMove=damageTaken=0;
   if(line==null||!(hoenn||kanto))return;
   long[] values;
   if(!Numbers(line.Substring(7).Split(' '),out values)||values.Length!=2||values[0]<0||values[0]>354||values[0]>=moves.Length||values[1]<=0||values[1]>65535)return;
   enemyMove=(int)values[0];damageTaken=(int)values[1];
  }
  int ActiveBattleStat{
   get{return (hoenn||kanto)&&rotateStages&&rotation!=0&&StageView&&battleStat>=0&&battleStat<5&&ViewedMember[32+battleStat]!=6?battleStat:-1;}
  }
  void AdvanceBattleStat(){
   if(battleStat>=5){battleStat=battleStat==5&&FieldSummary!=null?6:-1;return;}
   int next=rotateStages?ActiveBattleStat+1:5;
   while(next<5&&ViewedMember[32+next]==6)next++;
   battleStat=next<5?next:rotateDamage&&damageTaken>0?5:FieldSummary!=null?6:-1;
  }
  int currentRoute,footerPage=1;
  string routeSummary="";
  string lastLayout;
  int playerTile;
  int ReadPlayerTile(string line){
   if(line==null)return 0;
   var a=line.Split(' ');
   uint x,y,flash;
   if(a.Length!=4||!uint.TryParse(a[1],out x)||!uint.TryParse(a[2],out y)||!uint.TryParse(a[3],out flash)||x>511||y>511||flash>8)return 0;
   return (int)(x|(y<<9)|((flash+1)<<18));
  }
  bool DarkLayout(int layout){
   if(kanto)return layout==154||layout==155;
   if(layout==65)return true;
   if(gameGroup!="BPE")layout--;
   return layout==133||layout==134||layout==163||layout==285||layout==286;
  }
  string TrainerPosition(string[] entry,int routeId){
   if(entry[4]=="")return "";
   int dx,dy;
   if(playerTile!=0&&routeId>0&&routeId==currentRoute&&int.TryParse(entry[4],out dx)&&int.TryParse(entry[5],out dy)){
    dx-=playerTile&511;dy-=(playerTile>>9)&511;
    if((playerTile>>18)>2&&DarkLayout(routes[routeId-1].layout)&&(Math.Abs(dx)>1||Math.Abs(dy)>1))return "";
    return "   "+(dx<0?"←"+(-dx):dx>0?"→"+dx:"")+(dy<0?" ↑"+(-dy):dy>0?" ↓"+dy:"")+(dx==0&&dy==0?"◎":"");
   }
   return "    ("+entry[4]+", "+entry[5]+")";
  }
  string lastFlags,rivalBranch;
  byte[] trainerBits;
  bool Defeated(string[] entry){
   int id=int.Parse(entry[2]);
   return trainerBits!=null&&id>=0&&id/8<trainerBits.Length&&(trainerBits[id/8]&(1<<(id%8)))!=0;
  }
  bool CountTrainer(string[] entry){
   return entry.Length>=9&&entry[7]=="1"&&(entry[8]==""||rivalBranch==null||entry[8]==rivalBranch);
  }
  string TrainerProgress(RoutePage route){
   return CountProgress(new[]{route});
  }
  string AreaProgress(RoutePage route){
   if(route.region=="")return TrainerProgress(route);
   return CountProgress(routes.FindAll(r=>r.region==route.region));
  }
  string CountProgress(IEnumerable<RoutePage> locations){
   int total=0,won=0;
   var counted=new HashSet<string>();
   foreach(var route in locations)foreach(var e in route.entries)if(e[0]=="T"&&CountTrainer(e)&&counted.Add(e[2])){
    total++;if(Defeated(e))won++;
   }
   return (trainerBits==null?"":won+"/")+total;
  }
  void SetRoute(string line,string flags){
   if(lastLayout==line&&lastFlags==flags)return;
   lastFlags=flags;trainerBits=null;rivalBranch=null;
   lastLayout=line;
   currentRoute=0;
   int layout;
   if(line==null||!int.TryParse(line.Substring(7),out layout)||layout<=0)return;
   ReadRoutes();
   currentRoute=routes.FindIndex(r=>r.layout==layout)+1;
   if(currentRoute==0)return;
   int bytes=kanto?96:gameGroup=="BPE"?108:87;
   if(flags!=null&&flags.Length==9+bytes*2){
    var bits=new byte[bytes];
    bool ok=true;
    for(int i=0;i<bytes;i++)if(!byte.TryParse(flags.Substring(9+i*2,2),System.Globalization.NumberStyles.HexNumber,null,out bits[i])){ok=false;break;}
    if(ok){
     trainerBits=bits;
     foreach(var route in routes)foreach(var e in route.entries)
      if(e[0]=="T"&&e.Length>=9&&e[7]=="1"&&e[8]!=""&&Defeated(e)){rivalBranch=e[8];break;}
    }
   }
   var wild=new HashSet<string>();
   foreach(var entry in routes[currentRoute-1].entries){
    if(entry[0]=="W")wild.Add(entry[3]);
   }
   var here=routes[currentRoute-1];
   routeSummary=UI.T("野生 ","Wild ")+wild.Count+(here.region==""?UI.T("  训练家 ","  Trainers "):UI.T("  全区训练家 ","  Area "))+AreaProgress(here);
  }
  readonly Image[] repelIcons=new Image[4];
  int repelSteps,repelDuration;
  void ReadRepel(string line){
   int steps;
   if(line==null||!int.TryParse(line.Substring(6),out steps)||steps<=0||steps>250)steps=0;
   if(steps==repelSteps)return;
   if(steps==0)repelDuration=0;
   else if(steps>repelSteps)repelDuration=steps<=100?100:steps<=200?200:250;
   repelSteps=steps;
   Invalidate();
  }
  int rotation=2,stepGoal;
  long stepsBase;
  long Steps{get{return CubeStats||generation>=5||gameCounters==null?0:Math.Max(0L,gameCounters[1]-stepsBase);}}
  int CurrentFooter{
   get{
    if(!HasRoamers||page!=ViewPage.Home||statsOpen||bagOpen||pick>=6||ViewedMember==null||FirstFoe>=0)return -1;
    for(int i=0;i<3;i++){
     int n=((rotation==0?0:footerPage)+i)%3;
     if(n==0&&generation!=5&&pedometer&&gameCounters!=null&&(records4||mapInfo!=null))return 0;
     if(n==1&&mask>=0&&badgeStyle!=2&&badgeLayout==0)return 1;
     if(n==2&&showRoute&&currentRoute>0)return 2;
    }
    return -1;
   }
  }
  bool StepView{get{return CurrentFooter==0;}}
  bool RouteView{get{return CurrentFooter==2;}}
  void ResetSteps(){
   if(gameCounters==null)return;
   stepsBase=Steps==0?0:gameCounters[1];Invalidate();
  }
  void ChooseGoal(){
   var menu=new ContextMenuStrip();
   var number=new NumericUpDown{Minimum=0,Maximum=999999,Value=stepGoal,Width=120};
   menu.Items.Add(new ToolStripControlHost(number));
   menu.Items.Add(UI.T("设置目标（0 关闭）","Set goal (0 disables)"),null,(o,e)=>{stepGoal=(int)number.Value;Invalidate();});
   menu.Closed+=(o,e)=>BeginInvoke(new Action(menu.Dispose));
   menu.Show(this,new Point(Width/2,Footer));
  }
  bool records4,bikeRecords,dpRecords;
  bool CubeStats{get{return gameGroup=="GC6"||gameGroup=="GXX";}}
  long[] gameCounters;
  bool HasPwt{get{return gameGroup=="IRE"||gameGroup=="IRD";}}
  string pwtReport;
  long[] pwtCounters;
  void ReadPwt(string line){
   if(line==pwtReport)return;
   pwtReport=line;pwtCounters=null;
   long[] values;
   if(line!=null&&Numbers(line.Substring(4).Split(' '),out values)&&values.Length==29&&Array.TrueForAll(values,v=>v>=0&&v<=65535))pwtCounters=values;
   if(counterPanel!=null)counterPanel.Invalidate();
  }
  string counterReport;
  Panel counterPanel;
  void ReadCounters(string line){
   if(counterReport==line)return;
   counterReport=line;gameCounters=null;Invalidate();
   long[] values;
   if(line!=null&&line.StartsWith("stats ")&&Numbers(line.Substring(6).Split(' '),out values)&&
      (generation==5?(values.Length==6||values.Length==23||values.Length==28):values.Length==(generation>=6?generation-2:CubeStats?(gameGroup=="GC6"?3:2):records4&&!dpRecords?24:12))&&
      Array.TrueForAll(values,v=>v>=0&&v<=(records4||generation>=5||CubeStats?999999999:0xffffff))&&
      (generation<6||(values[0]<65536L*3600&&values[1]<=9999999&&values[2]<=9999))&&
      (!CubeStats||(values[0]<=9999999&&values[1]<=9999999&&(values.Length==2||values[2]<=99999999)))&&
      (!dpRecords||(values[0]<=99999999&&values[7]<65536L*3600&&values[8]<=999999&&values[9]<=8&&values[10]<=493&&values[11]<=493))&&
      (generation!=5||(values[0]<65536L*3600&&values[1]<=9999999&&values[2]<=8&&values[3]<=649&&values[4]<=649&&values[5]<=values[3]))){
    if(generation==5&&values.Length==28&&(values[23]>1||values[25]>1||values[27]>1))Array.Resize(ref values,23);
    if(generation==5)for(int i=6;i<Math.Min(23,values.Length);i++)if(values[i]>65535){Array.Resize(ref values,6);break;}
    gameCounters=values;
   }
   if(counterPanel!=null)counterPanel.Invalidate();
  }
  void ShowCounters(){
   if(counterPanel!=null)return;
   var view=counterPanel=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(28,28,31)};
   var close=new Button{Text=UI.T("返回","Back"),Dock=DockStyle.Right,Width=60,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
   close.FlatAppearance.BorderSize=0;
   var header=new Label{Text="  "+UI.T("游戏统计","Game statistics"),Dock=DockStyle.Top,Height=29,ForeColor=Color.Gold,TextAlign=ContentAlignment.MiddleLeft};
   header.Controls.Add(close);view.Controls.Add(header);
   close.Click+=(o,e)=>view.Dispose();
   view.Disposed+=(o,e)=>counterPanel=null;
   var names=UI.T("存档次数|步数|对战总数|野生对战|训练家对战|捕获数|垂钓遇敌|宝可梦中心|在家休息|碎岩|挣扎|购物次数",
    "Saves|Steps|Battles|Wild battles|Trainer battles|Caught|Hooked|Pokémon Center|Rest at home|Rock Smash|Struggle|Purchases").Split('|');
   int pageStart=0;
   if(generation>=6){
    names=generation==6?UI.T("游戏时间|持有金钱|对战点数|宝可里程点数","Play time|Money|BP|Poké Miles").Split('|'):
     UI.T("游戏时间|持有金钱|对战点数|圆庆币|累计圆庆币","Play time|Money|BP|Festival Coins|Total Festival Coins").Split('|');
   }else if(CubeStats){
    names=UI.T("持有金钱|宝可券|累计宝可券","Money|Poké Coupons|Total coupons").Split('|');
    if(gameGroup=="GXX")Array.Resize(ref names,2);
   }else if(generation==5){
    names=UI.T("游戏时间|持有金钱|徽章数|见过的种类|捕获的种类|见过的异色种类","Play time|Money|Badges|Species seen|Species caught|Shiny species seen").Split('|');
   }else if(dpRecords){
    names=UI.T("训练家得分|步数|种植树果|野生对战|训练家对战|垂钓遇敌|进化次数|游戏时间|持有金钱|徽章数|见过的种类|捕获的种类","Score|Steps|Berries planted|Wild battles|Trainer battles|Hooked|Evolutions|Play time|Money|Badges|Species seen|Species caught").Split('|');
   }else if(records4){
    names=UI.T("训练家得分|步数|种植树果|野生对战|训练家对战|捕获数|垂钓捕获|孵化数|本地交换|本地对战胜|本地对战负|对战塔胜利",
     "Score|Steps|Berries planted|Wild battles|Trainer battles|Caught|Fish caught|Eggs hatched|Local trades|Local wins|Local losses|Tower wins").Split('|');
    if(bikeRecords){names[1]=UI.T("步行步数","Walking");names[2]=UI.T("骑车步数","Cycling");}
    var extra=UI.T("网络交换|网络对战胜|网络对战负|累计花费|寄放培育屋|写信次数|挑战开拓区|获得 BP|消耗 BP",
     "Wi-Fi trades|Wi-Fi wins|Wi-Fi losses|Money spent|Day Care|Mail written|Frontier runs|BP earned|BP spent");
    extra+=bikeRecords?UI.T("|种植树果|本地对战|网络对战","|Berries planted|Local battles|Wi-Fi battles"):
     UI.T("|进化次数|挑战对战塔|对战工厂胜利","|Evolutions|Tower runs|Factory wins");
    Array.Resize(ref names,24);
    extra.Split('|').CopyTo(names,12);
   }
   if(generation==5){
    header.Text="";
    var labels=UI.T("常用统计|对战地铁|寄放屋","Overview|Subway|Day Care").Split('|');
    var section=new Button{Dock=DockStyle.Bottom,Visible=false,Height=26,Name="pwtSection",FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
    section.FlatAppearance.BorderSize=0;
    string nextTypes=UI.T("查看属性赛  ›","Type tournaments  ›");
    section.Click+=(o,e)=>{
     pageStart=pageStart==3?4:3;
     section.Text=pageStart==3?nextTypes:UI.T("‹  返回综合赛","‹  Other tournaments");
     view.Invalidate();
    };
    if(HasPwt){Array.Resize(ref labels,4);labels[3]="PWT";view.Controls.Add(section);}
    else section.Dispose();
    var tabs=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=labels.Length,RowCount=1,Margin=Padding.Empty};
    for(int i=0;i<labels.Length;i++){
     int tab=i;
     tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/labels.Length));
     var button=new Button{Name="counter"+tab,Text=labels[i],Dock=DockStyle.Fill,Margin=Padding.Empty,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(53,53,57),ForeColor=tab==0?Color.Gold:Color.White};
     button.FlatAppearance.BorderSize=0;
     button.Click+=(o,e)=>{
      pageStart=tab;
      if(HasPwt){section.Visible=tab==3;section.Text=nextTypes;}
      foreach(Control child in tabs.Controls)child.ForeColor=child==button?Color.Gold:Color.White;
      view.Invalidate();
     };
     tabs.Controls.Add(button,i,0);
    }
    header.Controls.Add(tabs);tabs.BringToFront();
   }else if(records4&&!dpRecords){
    string more=UI.T("更多统计","More");
    var page=new Button{Text=more,Dock=DockStyle.Right,Width=86,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
    page.FlatAppearance.BorderSize=0;
    page.Click+=(o,e)=>{
     pageStart=12-pageStart;
     page.Text=pageStart==0?more:UI.T("常用统计","Overview");
     view.Invalidate();
    };
    header.Controls.Add(page);
    page.BringToFront();
   }
   view.Paint+=(o,e)=>{
    int rowCount=CubeStats?5:6;
    int w=view.ClientSize.Width/(CubeStats||generation>=5?1:2),h=(view.ClientSize.Height-header.Height)/rowCount;
    if(h<=0||w<=0)return;
    bool tournamentPage=HasPwt&&pageStart>=3;
    if(tournamentPage?pwtCounters==null:gameCounters==null||(generation==5&&pageStart!=0&&gameCounters.Length<(pageStart==2?28:23))){
     TextRenderer.DrawText(e.Graphics,UI.T("等待游戏统计数据","Waiting for game data"),Font,view.ClientRectangle,Color.Silver,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
     return;
    }
    using(var font=new Font(fonts.Families[0],Math.Min(14f,Math.Min(h*.56f,w/12f)),FontStyle.Regular,GraphicsUnit.Pixel)){
     var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding;
     if(tournamentPage){
      bool typeCup=pageStart==4;
      string[] titles=typeCup?UI.T("一般|格斗|飞行|毒|地面|岩石|虫|幽灵|钢|火|水|草|电|超能力|冰|龙|恶","Normal|Fighting|Flying|Poison|Ground|Rock|Bug|Ghost|Steel|Fire|Water|Grass|Electric|Psychic|Ice|Dragon|Dark").Split('|'):
       UI.T("冠军|帆巴|合众|关都|城都|丰缘|神奥|世界|租借|租借大师|混合|混合大师","Champions|Driftveil|Unova|Kanto|Johto|Hoenn|Sinnoh|World|Rental|Rental Master|Mix|Mix Master").Split('|');
      int perColumn=(titles.Length+1)/2,width=w/2,height=(view.ClientSize.Height-header.Height-26)/perColumn;
      for(int i=0;i<titles.Length;i++){
       int x=i/perColumn*width,y=header.Height+i%perColumn*height;
       string score=pwtCounters[(typeCup?0:17)+i].ToString();
       int numberWidth=TextRenderer.MeasureText(e.Graphics,score,font,Size.Empty,flags).Width+4;
       TextRenderer.DrawText(e.Graphics,titles[i],font,new Rectangle(x+7,y,Math.Max(1,width-14-numberWidth),height),Color.Gainsboro,flags|TextFormatFlags.EndEllipsis);
       TextRenderer.DrawText(e.Graphics,score,font,new Rectangle(x+width-7-numberWidth,y,numberWidth,height),Color.Gold,flags|TextFormatFlags.Right);
      }
      return;
     }
     if(generation==5&&pageStart==2){
      bool egg=gameCounters[27]==1;
      string[] rows=UI.T("蛋|寄放位 1|获得经验|寄放位 2|获得经验","Egg|Slot 1|EXP gained|Slot 2|EXP gained").Split('|');
      int height=(view.ClientSize.Height-header.Height)/5;
      for(int i=0;i<5;i++){
       int y=header.Height+i*height;
       bool occupied=gameCounters[i<3?23:25]==1;
       string value=i==0?(egg?UI.T("可以领取","Ready"):UI.T("暂无","None")):
        i%2==1?(occupied?UI.T("寄放中","Occupied"):UI.T("空","Empty")):
        occupied?gameCounters[i+22].ToString("N0"):"—";
       if(i==0||i==3||i==4)e.Graphics.FillRectangle(Brushes.Black,0,y,w,height);
       TextRenderer.DrawText(e.Graphics,rows[i],font,new Rectangle(i%2==0&&i!=0?18:7,y,w/2-20,height),Color.Gainsboro,flags);
       TextRenderer.DrawText(e.Graphics,value,font,new Rectangle(w/2,y,w/2-7,height),i==0&&egg?Color.LightGreen:Color.Gold,flags|TextFormatFlags.Right);
      }
      return;
     }
     if(generation==5&&pageStart==1){
      string[] modes=UI.T("单打|双打|多人 · NPC|多人 · 好友|超级单打|超级双打|超级多人 · NPC|超级多人 · 好友",
       "Single|Double|Multi · NPC|Multi · Friend|Super Single|Super Double|Super Multi · NPC|Super Multi · Friend").Split('|');
      int height=(view.ClientSize.Height-header.Height)/9;
      if(height<1)return;
      for(int row=0;row<9;row++){
       int top=header.Height+row*height;
       if(row%2==0)e.Graphics.FillRectangle(Brushes.Black,0,top,w,height);
       string title=row==0?"BP  "+gameCounters[6].ToString("N0"):modes[row-1];
       TextRenderer.DrawText(e.Graphics,title,font,new Rectangle(6,top,w/2-6,height),row==0?Color.Gold:Color.Gainsboro,flags|TextFormatFlags.EndEllipsis);
       for(int col=0;col<2;col++){
        string text=row==0?(col==0?UI.T("上次","Last"):UI.T("纪录","Best")):gameCounters[6+row+8*col].ToString("N0");
        TextRenderer.DrawText(e.Graphics,text,font,new Rectangle(w/2+col*w/4,top,w/4-8,height),col==0?Color.Gainsboro:Color.Gold,flags|TextFormatFlags.Right);
       }
      }
      return;
     }
     for(int i=0;i<Math.Min(12,names.Length);i++){
      int x=i/rowCount*w,y=header.Height+i%rowCount*h;
      if(i%2==0)e.Graphics.FillRectangle(Brushes.Black,x,y,w,h);
      long value=gameCounters[pageStart+i];
      string count=(generation>=5&&i==0)||(dpRecords&&i==7)?String.Format("{0}:{1:00}:{2:00}",value/3600,value/60%60,value%60):value.ToString("N0");
      int size=TextRenderer.MeasureText(e.Graphics,count,font,new Size(w,h),flags).Width;
      TextRenderer.DrawText(e.Graphics,names[pageStart+i],font,new Rectangle(x+6,y,Math.Max(1,w-size-15),h),Color.Gainsboro,flags|TextFormatFlags.EndEllipsis);
      TextRenderer.DrawText(e.Graphics,count,font,new Rectangle(x,y,w-6,h),Color.Gold,flags|TextFormatFlags.Right);
     }
    }
   };
   view.Resize+=(o,e)=>view.Invalidate();
   Controls.Add(view);view.BringToFront();
  }
  bool HasRoamers{get{return hoenn||kanto||generation==4||gameGroup=="IRB"||gameGroup=="IRA";}}
  long[] roaming;
  readonly List<long[]> roamers=new List<long[]>();
  int selectedRoamer;
  void ReadRoamers(string line){
   roamers.Clear();roaming=null;
   if(line=="roam 0")roaming=new long[]{0};
   else if(line!=null)foreach(string part in line.Substring(5).Split(';')){
    long[] v;
    if(!Numbers(part.Split(),out v)||v.Length!=9||v[0]<1||v[0]>species.Length||
       v[5]<0||v[5]>6||v[6]<0||v[6]>=25)continue;
    roamers.Add(v);
   }
   if(roamers.Count>0)roaming=roamers.Find(v=>v[0]==selectedRoamer)??roamers[0];
   if(roaming==null||roaming[0]!=selectedRoamer)selectedRoamer=0;
  }
  int RoamerRoute(int map){
   if(generation==5)return UnovaRoute(map);
   if(gameGroup=="CPU"&&map==591)return 228;
   if(bikeRecords)switch(map){
    case 9:return 1;
    case 10:return 2;
    case 11:return 3;
    case 12:return 4;
    case 13:return 5;
    case 14:return 6;
    case 15:return 7;
    case 16:return 8;
    case 17:return 9;
    case 18:return 10;
    case 19:return 11;
    case 20:return 12;
    case 21:return 13;
    case 22:return 14;
    case 23:return 15;
    case 24:return 16;
    case 25:return 17;
    case 26:return 18;
    case 91:return 19;
    case 92:return 20;
    case 93:return 21;
    case 27:return 22;
    case 28:return 24;
    case 29:return 25;
    case 30:return 26;
    case 31:return 27;
    case 32:return 28;
    case 33:return 29;
    case 34:return 30;
    case 35:return 31;
    case 36:return 32;
    case 37:return 33;
    case 38:return 34;
    case 39:return 35;
    case 40:return 36;
    case 41:return 37;
    case 42:return 38;
    case 43:return 39;
    case 44:return 42;
    case 45:return 43;
    case 46:return 44;
    case 47:return 45;
    case 48:return 46;
    default:return 0;
   }
   switch(map){
    case 342:return 201;
    case 343:return 202;
    case 344:return 203;
    case 345:case 346:return 204;
    case 347:case 348:case 349:return 205;
    case 80:case 350:case 351:return 206;
    case 353:return 207;
    case 109:case 354:case 355:return 208;
    case 110:case 356:case 357:case 358:case 359:case 360:case 361:return 209;
    case 362:case 363:case 364:return 210;
    case 365:case 366:return 211;
    case 111:case 367:case 371:case 372:return 212;
    case 373:case 374:return 213;
    case 380:case 381:return 214;
    case 149:case 382:return 215;
    case 383:case 384:return 216;
    case 385:case 386:case 387:return 217;
    case 388:case 389:case 390:return 218;
    case 391:return 219;
    case 467:return 220;
    case 392:case 394:return 221;
    case 395:case 396:case 397:case 398:return 222;
    case 468:return 223;
    case 399:return 224;
    case 193:case 400:case 498:return 225;
    case 469:case 499:return 226;
    case 403:case 500:return 227;
    case 406:case 501:case 502:case 503:return 228;
    case 407:return 229;
    case 471:return 230;
    default:return 0;
   }
  }
  string RoamerPlace(long[] row){
   int road=RoamerRoute((int)row[1]);
   return road>0?UI.T(road+"号道路","Route "+road):UI.T("地图 ","Map ")+row[1];
  }
  static int UnovaRoute(int map){
   switch(map){
    case 317:return 1;
    case 319:return 2;
    case 321:case 322:case 323:return 3;
    case 326:case 327:case 328:return 4;
    case 304:case 329:case 330:return 5;
    case 305:case 331:case 332:case 336:return 6;
    case 306:case 337:case 343:case 344:return 7;
    case 307:case 345:return 8;
    case 308:case 348:return 9;
    case 355:case 356:case 357:case 358:case 359:case 360:case 361:case 362:case 363:case 364:return 10;
    case 309:case 365:case 367:return 11;
    case 310:case 368:return 12;
    case 311:case 370:case 371:case 373:return 13;
    case 312:case 374:return 14;
    case 313:case 378:case 382:return 15;
    case 314:case 383:return 16;
    case 423:return 17;
    case 387:case 388:return 18;
    default:return 0;
   }
  }
  string MapTitle{get{return UI.T("游走位置","Roamer");}}
  void DrawMap(Action<string,int,int,string> label,int w){
   const string gold="FFE464",white="FFFFFF",green="7CF65A",dim="B9B9C0";
   if(generation==4||generation==5){
    label(MapTitle,12,42,gold);
    label(UI.T("返回","Back"),w-54,42,gold);
    if(roaming==null||roaming.Length==1){
     label(roaming==null?UI.T("等待地图数据","Waiting for map"):UI.T("暂无游走宝可梦","No active roamer"),12,76,dim);
     return;
    }
    if(generation==4&&selectedRoamer==0){
     for(int i=0;i<roamers.Count;i++){
      var mon=roamers[i];
      int y=70+30*i;
      bool same=mon[1]==mon[2];
      label(species[mon[0]-1],12,y,hover==90+i?gold:white);
      label(RoamerPlace(mon),w/3,y,same?green:white);
      label(same?UI.T("同地图","Here"):"HP "+mon[4],w-88,y,same?green:dim);
      label("›",w-19,y,gold);
     }
     return;
    }
    long[] row=roaming;
    bool here=row[1]==row[2];
    label(species[row[0]-1]+"   Lv."+row[3]+"   "+natures[row[6]],12,70,white);
    string place=RoamerPlace(row);
    label(place+(here?UI.T("   与你同处一地","   Here"):""),12,91,here?green:white);
    label("HP "+row[4]+"    "+UI.T("正常|麻痹|睡眠|冰冻|灼伤|中毒|剧毒","Healthy|Paralyzed|Asleep|Frozen|Burned|Poisoned|Badly poisoned").Split('|')[row[5]],12,112,white);
    label("PID "+row[7].ToString("X8"),12,133,dim);
    string[] captions=UI.T("HP 攻击 防御 特攻 特防 速度","HP Atk Def SpA SpD Spe").Split();
    for(int i=0;i<6;i++){
     int x=12+i*((w-16)/6);
     label(captions[i],x,164,dim);
     long iv=(row[8]>>(5*i))&31;
     label(iv.ToString(),x,184,iv==31?gold:white);
    }
    return;
   }
   if(mapInfo==null){label(UI.T("等待地图数据","Waiting for map"),12,48,dim);return;}
   int[] m=mapInfo;
   int id=Array.IndexOf(icons,m[0]);
   if(m[0]<=0||id<=0||id>species.Length)label(UI.T("暂无游走宝可梦","No active roamer"),12,44,dim);
   else{
    int route=(m[1]>>8)+(hoenn?85:-18);
    string location=(m[1]&255)==0&&route>=(hoenn?101:1)&&route<=(hoenn?134:25)?
     UI.T(route+"号道路","Route "+route):UI.T("地图 ","Map ")+m[1].ToString("X4");
    label(species[id-1]+"   Lv."+m[3]+"    HP "+m[4],12,42,gold);
    label(location+(m[1]==m[2]?UI.T("   与你同处一地","   Here"):""),12,62,m[1]==m[2]?green:white);
   }
  }
  readonly string[] pages=UI.English?new[]{"Summary","IVs and EVs","Defenses","Coverage","Party","Moves","Move history","Seen","Battle log","Battle"}:
   new[]{"宝可梦资料","个体值与努力值","属性防御","招式打击面","队伍总览","返回招式","招式记录","遇见记录","对战记录","战斗详情"};
  // PokeAPI type_efficacy, attack rows in National type order.
  static readonly string[] matchup={
   "11111h10h111111111","21hh12h021111h212h","12111h21h112h11111","111hhh1h0112111112","110212h1221h211111","1h21h121h211112111","1hhh111hhh1212112h","0111111211111211h1","11111211hhh1h12112","11111h212hh2112h11","1111221112hh111h11","11hh22h1hh2h111h11","11210111112hh11h11","12121111h1111h1101","11212111hhh211h211","11111111h111111210","1h11111211111211hh","121h1111hh11111221"
  };
  double Factor(int attack,int defense){
   if(attack<0||attack>=18||defense<0||defense>=18)return 1;
   if(generation<6&&defense==8&&(attack==7||attack==16))return 0.5;
   char v=matchup[attack][defense];
   return v=='h'?0.5:v-'0';
  }
  readonly HashSet<int> customTypes=new HashSet<int>();
  bool includeAbility=true;
  double DefenseMultiplier(int type,int skill,double value){
   if(!includeAbility)return value;
   if(skill==25&&value<=1)return 0;
   if((type==4&&skill==26)||(type==9&&skill==18)||(type==10&&(skill==11||skill==87||(generation>=5&&skill==114)))||
      (type==12&&(skill==10||skill==78||(generation>=5&&skill==31)))||(type==11&&skill==157))return 0;
   if((skill==47&&(type==9||type==14))||((skill==85||skill==199)&&type==9))return value/2;
   if(skill==218&&type==9)return value*2;
   if(skill==87&&type==9)return value*1.25;
   if(value>1&&(skill==111||skill==116||skill==232))return value*.75;
   return value;
  }
  readonly Dictionary<int,int[]> formStats=new Dictionary<int,int[]>();
  readonly Dictionary<int,string> formNames=new Dictionary<int,string>(),formImages=new Dictionary<int,string>();
  readonly Dictionary<int,string> formLevels=new Dictionary<int,string>();
  readonly Dictionary<int,int> formHidden=new Dictionary<int,int>();
  // GBA stores all Deoxys forms in the same local species slot (410).
  string gbaDeoxysName="";
  const int GbaDeoxysIcon=386*32;
  void LoadForms(){
   if(dexVersion==5||dexVersion==6||dexVersion==7||dexVersion==107){
    string variant=dexVersion==7?"attack":dexVersion==107?"defense":dexVersion==6?"speed":"normal";
    gbaDeoxysName=variant=="attack"?UI.T("攻击形态","Attack Forme"):
     variant=="defense"?UI.T("防御形态","Defense Forme"):
     variant=="speed"?UI.T("速度形态","Speed Forme"):UI.T("普通形态","Normal Forme");
    if(variant!="normal")formImages.Add(GbaDeoxysIcon,"forms/386-"+variant+".png");
   }
   if(generation!=4&&generation!=5)return;
   string game=dexVersion==8?"d":dexVersion==9?"pt":dexVersion==10?"hgss":dexVersion==11?"bw":"b2w2";
   foreach(var line in File.ReadAllLines(Asset("forms/nds.txt"))){
    var fields=line.Split();
    if(fields[0]!=game)continue;
    int dex=int.Parse(fields[4]),key=32*dex+int.Parse(fields[1]);
    var data=new int[12];
    for(int j=0;j<data.Length;j++)data[j]=int.Parse(fields[j+4]);
    formStats.Add(key,data);
    formNames.Add(key,UI.English?fields[3].Replace('-',' '):fields[2]);
    formImages.Add(key,"forms/"+dex+"-"+fields[3]+".png");
   }
   string file=Asset("variants"+gameGroup+".txt");
   if(File.Exists(file))foreach(var line in File.ReadAllLines(file)){
    var parts=line.Split(' ');
    int key=int.Parse(parts[0]);
    if(!formStats.ContainsKey(key))continue;
    formHidden[key]=int.Parse(parts[1]);
    formLevels[key]=parts[2];
   }
  }
  int LearnKey(long[] mon){
   int key=FormKey(mon);
   return formLevels.ContainsKey(key)?key:int.Parse(stats[mon[0]-1].Split()[0]);
  }
  long[] pinnedBattle;
  long[] LiveData(long[] mon){
   if(mon==null)return null;
   if(mon==pinnedFoe)return pinnedBattle;
   long[] live;
   return liveBattlers.TryGetValue(mon,out live)?live:null;
  }
  int InactiveEffects(long[] mon){
   var live=LiveData(mon);
   if(generation==5&&live!=null&&live.Length>=9)return (int)live[8];
   return generation==4&&live!=null&&live.Length==17?(int)live[16]:0;
  }
  int EffectiveAbility(long[] mon){
   if((InactiveEffects(mon)&1)!=0)return 0;
   return ds?(int)mon[11]:MemberData(mon)[4+mon[11]];
  }
  string EffectLabel(long[] mon,int flag,string name){
   return (InactiveEffects(mon)&flag)==0||(flag==2&&(mon.Length<=20||mon[20]==0))?name:UI.T("失效·","Off·")+name;
  }
  static bool ValidBattle5(long[] live){
   if(live.Length==9)return true;
   if(live.Length!=22)return false;
   for(int i=9;i<14;i++)if(live[i]<1||live[i]>999)return false;
   for(int i=14;i<22;i+=2)if(live[i]<0||live[i]>559||live[i+1]<0||live[i+1]>64)return false;
   return true;
  }
  bool ValidTransform3(long[] live){
   if(live.Length!=20||live[5]<1||live[5]>77||live[6]<1||live[6]>stats.Length||stats[live[6]-1]=="0")return false;
   for(int j=7;j<12;j++)if(live[j]<1||live[j]>999)return false;
   for(int j=12;j<20;j+=2)if(live[j]<0||live[j]>354||live[j+1]<0||live[j+1]>64)return false;
   return true;
  }
  int BattleSpecies(long[] mon){
   var live=LiveData(mon);
   if(generation==3&&live!=null&&live.Length==20)return (int)live[6];
   return generation==4&&live!=null&&live.Length==17?(int)live[5]:(int)mon[0];
  }
  int FormKey(long[] mon){
   if(formStats.Count==0||mon==null||(mon.Length!=34&&mon.Length!=41))return 0;
   long form=mon[mon.Length-1];
   if(form<=0||form>=32)return 0;
   int key=BattleSpecies(mon)*32+(int)form;
   return formStats.ContainsKey(key)?key:0;
  }
  readonly Dictionary<long[],long[]> liveBattlers=new Dictionary<long[],long[]>();
  int[] MemberData(long[] mon){
   if(pinnedFoe!=null&&mon==pinnedFoe)return pinnedStats;
   int key=FormKey(mon);
   var data=key==0?Array.ConvertAll(stats[BattleSpecies(mon)-1].Split(),int.Parse):formStats[key];
   long[] battle;
   if(liveBattlers.TryGetValue(mon,out battle)){
    if(key!=0)data=(int[])data.Clone();
    data[2]=(int)battle[2];data[3]=(int)battle[3];
    // Keep the ability slot in the party and encounter log unchanged.
    if(generation==3&&battle.Length>=6&&battle[5]>0&&battle[5]<=77)
     data[4+mon[11]]=(int)battle[5];
   }
   return data;
  }
  string FormSuffix(int key){
   if(key==386&&gbaDeoxysName.Length>0)return " · "+gbaDeoxysName;
   string name;
   return formNames.TryGetValue(key,out name)?" · "+name:"";
  }
  static readonly double[] coverageFactors={0,.25,.5,1,2,4};
  readonly List<int>[] coverageGroups=Array.ConvertAll(coverageFactors,v=>new List<int>());
  readonly Dictionary<int,int[]> coverageData=new Dictionary<int,int[]>();
  readonly HashSet<int> coverageParents=new HashSet<int>();
  bool coverageList,finalOnly,manualCoverage;
  int coverageGroup,coverageStart;
  bool expandedRows;
  bool NdsRows{get{return generation==4||generation==5;}}
  int RowCount{get{return NdsRows?(expandedRows?10:3):12;}}
  void BuildCoverage(){
   if(book==null)book=new DexBook(dexVersion,stats);
   if(coverageData.Count==0){
    foreach(var entry in book.pokemon){
     int slot;
     if(!book.slot.TryGetValue(entry.Key,out slot))continue;
     coverageData[entry.Key]=Array.ConvertAll(stats[slot-1].Split(),int.Parse);
     coverageParents.Add(int.Parse(entry.Value[3]));
    }
   }
   foreach(var form in formStats){
    int dex=form.Value[0];
    if(dex!=550&&dex!=647&&book.slot.ContainsKey(dex))coverageData[form.Key]=form.Value;
   }
   coverageStart=0;
   foreach(var rows in coverageGroups)rows.Clear();
   if(customTypes.Count==0)return;
   foreach(var entry in coverageData){
    int id=entry.Key;
    if(finalOnly&&coverageParents.Contains(entry.Value[0]))continue;
    var m=entry.Value;
    double best=0;
    foreach(int type in customTypes){
     double v=MoveMatchup(type,manualCoverage?0:coverageAbility,id==292?25:0,m[2],m[3]);
     best=Math.Max(best,v);
    }
    coverageGroups[Array.IndexOf(coverageFactors,best)].Add(id);
   }
   foreach(var rows in coverageGroups)rows.Sort((a,b)=>{
    int cmp=coverageData[b][1].CompareTo(coverageData[a][1]);
    return cmp==0?a.CompareTo(b):cmp;
   });
  }
  // National dex numbers for friendship-based evolution.
  bool FriendshipEvolution(int dex){
   if(dex==133)return gameGroup!="BPR"&&gameGroup!="BPG";
   if(generation>=7&&dex==772)return true;
   if(generation>=5&&(dex==527||dex==541))return true;
   if(generation>=4&&(dex==406||dex==427||dex==433||dex==446||dex==447))return true;
   return dex==42||dex==113||dex==172||dex==173||dex==174||dex==175||dex==298;
  }
  bool HasFriendship(long[] a){
   return pick<6&&a.Length>30&&a[30]>=0&&a[30]<=255&&(ds||hoenn||kanto);
  }
  bool UsesFriendship(int dex,long[] a){
   return FriendshipEvolution(dex)||(generation==7&&dex==52&&a.Length==34&&a[33]==1);
  }
  string FriendshipTime(int dex){
   if(dex==133)return UI.T("分昼夜","Day/night");
   if(dex==433)return UI.T("夜间","Night");
   return dex==406||dex==447?UI.T("白天","Day"):"";
  }
  int FriendshipProgress(int dex,int value){
   int start=dex==427||dex==772?0:dex==113||dex==173?140:70;
   return Math.Max(0,Math.Min(100,(value-start)*100/(220-start)));
  }
  int stoneMask;
  bool StoneAvailable(string condition){
   if(stoneMask==0)return false;
   if(condition.StartsWith("♂ ")||condition.StartsWith("♀ "))condition=condition.Substring(2);
   for(int i=0;i<(ds?9:6);i++)
    if((stoneMask&(1<<i))!=0&&condition==Item(ds?(i<6?80+i:101+i):93+i))return true;
   return false;
  }
  int EvolutionItem(int child){
   switch(child){
    case 186:case 199:return ds?221:187;
    case 208:case 212:return ds?233:199;
    case 230:return ds?235:201;
    case 233:return ds?252:218;
    case 367:return ds?226:192;
    case 368:return ds?227:193;
    case 113:return 110;
    case 350:return generation>=5?537:0;
    case 461:return 326;
    case 464:return 321;
    case 466:return 322;
    case 467:return 323;
    case 472:return 327;
    case 474:return 324;
    case 477:return 325;
    case 683:return 647;
    case 685:return 646;
    default:return 0;
   }
  }
  static int EvolutionMove(int child){
   switch(child){
    case 122:case 185:return 102;
    case 424:return 458;
    case 463:return 205;
    case 465:case 469:case 473:return 246;
    case 763:return 23;
    case 804:return 406;
    default:return 0;
   }
  }
  string EvolutionCheck(int dex,int child,long[] mon,out bool met){
   met=false;
   if(mon.Length<21)return "";
   int item=EvolutionItem(child);
   if(item!=0)return mon[20]==item?UI.T("已携带","Held"):UI.T("未携带","Not held");
   if(generation<4)return "";
   int move=EvolutionMove(child);
   if(move!=0){
    for(int i=12;i<=18;i+=2)if(mon[i]==move){
     met=true;
     return UI.T("已学会","Known");
    }
    string[] data;
    int next=0;
    if(book.pokemon.TryGetValue(dex,out data)){
     foreach(string pair in data[5].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
      var fields=pair.Split(':');
      if(int.Parse(fields[1])!=move)continue;
      int level=int.Parse(fields[0]);
      if(level>mon[2]&&(next==0||level<next))next=level;
     }
    }
    return next>0?"Lv."+next+UI.T(" 可学"," to learn"):UI.T("未学会","Not known");
   }
   if(child!=226&&child!=675)return "";
   for(int i=0;i<6;i++){
    var ally=slots[i];
    if(ally==null||ally==mon)continue;
    var data=stats[ally[0]-1].Split();
    if(child==226?data[0]=="223":data[2]=="16"||data[3]=="16"){
     met=true;
     return UI.T("已同行","In party");
    }
   }
   return UI.T("未同行","Missing");
  }
  int PersonalBranch(int dex,long[] mon){
   if(dex==366&&mon.Length>20)return mon[20]==EvolutionItem(367)?367:mon[20]==EvolutionItem(368)?368:0;
   if(dex==265&&generation<=5)return ((mon[1]>>16)%10)<5?266:268;
   if(dex==236&&mon[5]>0&&mon[6]>0)return mon[5]>mon[6]?106:mon[5]<mon[6]?107:237;
   if(dex==412){
    int sex=MonGender(mon);
    return sex==254?413:sex==0?414:0;
   }
   return 0;
  }
  bool GenderMismatch(string rule,long[] mon){
   int sex=MonGender(mon);
   return sex==0&&rule.Contains("♀")||sex==254&&rule.Contains("♂");
  }
  string EvolutionBadge(int dex,long[] mon,out bool ready){
   ready=false;
   if(book==null)book=new DexBook(dexVersion,stats);
   List<int> next;
   if(!book.children.TryGetValue(dex,out next))return "";
   int branch=PersonalBranch(dex,mon);
   if(branch>0&&next.Contains(branch)){
    int threshold=dex==265?7:20;
    ready=dex!=236&&dex!=366&&mon[2]<100&&mon[2]+1>=threshold&&mon[20]!=(ds?229:195);
    return (dex==236?"≈":"")+species[branch-1];
   }
   if(next.Count!=1)return UI.T("分支","Paths");
   string rule;
   if(!book.text.TryGetValue("E"+next[0],out rule))return "";
   if(GenderMismatch(rule,mon))return "";
   bool met;
   if(EvolutionItem(next[0])!=0){
    if(dex==349)return UI.T("条件","Info");
    if(mon.Length<=20||mon[20]!=EvolutionItem(next[0]))return UI.T("需携带","Item");
    return next[0]==113?UI.T("白天","Day"):next[0]==461||next[0]==472?UI.T("夜晚","Night"):UI.T("交换","Trade");
   }
   string check=EvolutionCheck(dex,next[0],mon,out met);
   if(check!=""){
    ready=met&&mon[2]<100&&mon[20]!=229&&(next[0]!=675||mon[2]>=31);
    return check;
   }
   if(dex==415&&MonGender(mon)==254)rule="Lv.21";
   int level;
   if(rule.StartsWith("Lv.")&&int.TryParse(rule.Substring(3),out level)){
    ready=mon[2]<100&&mon[2]+1>=level&&(mon.Length<=20||mon[20]!=(ds?229:195));
    return rule;
   }
   ready=!rule.StartsWith("♂ ")&&!rule.StartsWith("♀ ")&&StoneAvailable(rule);
   if(rule.EndsWith(" Stone"))return UI.T("进化石","Stone");
   return rule.Length<=5?rule:UI.T("条件","Info");
  }
  string LevelTooltip(){
   long[] mon=ViewedMember;
   int dex=MemberData(mon)[0];
   string hint=page==ViewPage.Home?ExperienceHint()+Environment.NewLine:"";
   if(HasFriendship(mon)&&UsesFriendship(dex,mon))
    hint+=UI.T("亲密度 ","Friendship ")+mon[30]+" / 220  "+FriendshipTime(dex)+Environment.NewLine;
   if(book==null)book=new DexBook(dexVersion,stats);
   List<int> next;
   int branch=PersonalBranch(dex,mon);
   if(branch>0&&dex==236)hint+=UI.T("按当前攻防预览，进化以升级后数值为准","Preview only. Uses stats after leveling up.")+Environment.NewLine;
   if(book.children.TryGetValue(dex,out next))foreach(int child in next){
    string rule;
    if(!book.text.TryGetValue("E"+child,out rule))continue;
    bool met;
    string note=pick<6?EvolutionCheck(dex,child,mon,out met):"";
    if(GenderMismatch(rule,mon))note=UI.T("性别不符","wrong gender");
    else if(StoneAvailable(rule))note=UI.T("持有","in Bag");
    hint+=(branch==child?"› ":"")+species[child-1]+"  "+rule+(note==""?"":"  · "+note)+Environment.NewLine;
   }
   return hint+UI.T("点击查看进化路线","Click for evolution");
  }
  int coverageAbility;
  void CurrentCoverage(){
   manualCoverage=false;
   SyncCoverage(true);
  }
  void SyncCoverage(bool force){
   if(manualCoverage||page!=ViewPage.Coverage)return;
   var mon=ViewedMember;
   int mask=0,ability=0;
   if(includeAbility&&mon!=null){
    int skill=EffectiveAbility(mon);
    if(skill==104||skill==113||skill==163||skill==164)ability=skill;
   }
   if(mon!=null)for(int i=0;i<4;i++){
    int move=(int)mon[12+i*2];
    if(move==237&&pick>=6&&hideValues)continue;
    int type=MoveType(move,mon);
    if(type>=0&&type<(generation>=6?18:17))mask|=1<<type;
   }
   int old=0;
   foreach(int type in customTypes)old|=1<<type;
   if(!force&&mask==old&&ability==coverageAbility)return;
   coverageAbility=ability;
   customTypes.Clear();
   for(int i=0;i<18;i++)if((mask&(1<<i))!=0)customTypes.Add(i);
   BuildCoverage();
  }
  int CoverageHit(int x,int y){
   if(y<59){
    if(x>=Width-50)return 16;
    if(expandedRows)return 136;
    if(x<80)return 130;
    if(!coverageList)return -1;
    return x<Width-142?131:132;
   }
   if(!coverageList)return y>=207?130:-1;
   if(x<4||x>=Width-4)return -1;
   int col=(x-4)*6/(Width-8);
   if(!expandedRows&&y<116){
    int type=(y-59)/19*6+col;
    return type<(generation>=6?18:17)?100+type:133;
   }
   if(!expandedRows&&y<149)return 120+col;
   int count=coverageGroups[coverageGroup].Count;
   if(y<211){
    int index=NdsRows?(expandedRows?(y-59)/15:(y-149)/20):(y-149)/31*6+col;
    if(index>=RowCount)return -1;
    return coverageStart+index<count?140+index:-1;
   }
   if(NdsRows&&x>=Width/3&&x<Width*2/3)return 136;
   if(x<Width/3&&coverageStart>0)return 134;
   if(x>=Width*2/3&&coverageStart+RowCount<count)return 135;
   return -1;
  }
  void CoverageClick(int hit){
   if(hit>=140){
    int key=coverageGroups[coverageGroup][coverageStart+hit-140];
    jumpToForm=key;
    try{OpenDex("P",coverageData[key][0]);}finally{jumpToForm=0;}
    return;
   }
   if(hit==136){expandedRows=!expandedRows;coverageStart=coverageStart/RowCount*RowCount;}
   else if(hit>=134)coverageStart+=hit==134?-RowCount:RowCount;
   else if(hit==133){customTypes.Clear();manualCoverage=true;BuildCoverage();}
   else if(hit==132){finalOnly=!finalOnly;BuildCoverage();}
   else if(hit==131)CurrentCoverage();
   else if(hit==130)coverageList=!coverageList;
   else if(hit>=120){coverageGroup=hit-120;coverageStart=0;}
   else{
    manualCoverage=true;
    if(!customTypes.Remove(hit-100))customTypes.Add(hit-100);
    BuildCoverage();
   }
   Invalidate();
  }
  string CoverageTip(int hit){
   if(hit==136)return expandedRows?UI.T("显示筛选","Show filters"):UI.T("展开列表","Expand list");
   if(hit>=140){
    int id=coverageGroups[coverageGroup][coverageStart+hit-140];
    var m=coverageData[id];
    string typing=typeNames[m[2]]+(m[2]==m[3]?"":" / "+typeNames[m[3]]);
    return species[m[0]-1]+FormSuffix(id)+"  "+typing+Environment.NewLine+UI.T("种族值总和 ","BST ")+m[1]+UI.T("  ·  点击查看图鉴","  ·  Open Pokédex");
   }
   if(hit>=130)return UI.T("切换打击面视图|使用当前攻击招式|仅显示无法继续进化的宝可梦|清空所选属性|上一页|下一页","Switch view|Use current attacks|Fully evolved only|Clear types|Previous|Next").Split('|')[hit-130];
   if(hit>=120)return UI.T("最佳攻击倍率 ","Best effectiveness ")+coverageFactors[hit-120]+"×";
   return typeNames[hit-100];
  }
  void DrawCoverage(Graphics g,Action<string,int,int,string> label,Action<int,int,int,int,string> box){
   const string white="FFFFFF",gold="FFE464",dim="B9B9C0";
   int w=Width;
   if(expandedRows){
    label(UI.T("‹ 筛选","‹ Filters")+"   "+coverageFactors[coverageGroup]+"×   "+coverageGroups[coverageGroup].Count,8,39,gold);
    label(UI.T("返回","Back"),w-44,39,gold);
   }else{
    label(UI.T("属性表","Types")+" ›",8,39,gold);
    label(UI.T("当前招式","Moves"),81,39,manualCoverage?dim:gold);
    label((finalOnly?"☑ ":"☐ ")+UI.T("最终进化","Final only"),w-140,39,finalOnly?gold:white);
    label(UI.T("返回","Back"),w-44,39,gold);
    for(int i=0;i<18;i++){
     int col=i%6,x=4+((w-8)*col+5)/6,y=59+i/6*19,cw=4+((w-8)*(col+1)+5)/6-x;
     bool clear=i==17&&generation<6,selected=!clear&&customTypes.Contains(i);
     box(x,y,cw-2,17,selected?colors[i]:hover==(clear?133:100+i)?"41414A":"212123");
     string name=clear?UI.T("清空","Clear"):typeNames[i];
     if(!clear&&UI.English&&generation<=5){
      if(!selected){
       if(emptyTypes[i]==null)emptyTypes[i]=Image.FromFile(Asset("types/"+name.ToLowerInvariant()+"_empty.png"));
       g.DrawImageUnscaled(emptyTypes[i],x+(cw-32)/2,y+2);
      }else DrawTypeIcon(g,i,x+(cw-32)/2,y+2);
     }else label(name,x+Math.Max(0,(cw-2-name.Length*(UI.English?6:12))/2),y+1,selected?"111113":clear?gold:dim);
    }
    string[] names={"0×","¼×","½×","1×","2×","4×"};
    for(int i=0;i<6;i++){
     int x=4+((w-8)*i+5)/6,cw=4+((w-8)*(i+1)+5)/6-x;
     box(x,116,cw-2,32,coverageGroup==i?"41414A":"212123");
     string count=coverageGroups[i].Count.ToString();
     label(names[i],x+cw/2-7,116,i<3?"FF6161":i>3?"7CF65A":white);
     label(count,x+cw/2-1-count.Length*3,131,coverageGroup==i?gold:white);
     if(coverageGroup==i)box(x,146,cw-2,2,gold);
    }
   }
   var rows=coverageGroups[coverageGroup];
   if(NdsRows){
    int step=expandedRows?15:20;
    for(int i=0;i<RowCount&&coverageStart+i<rows.Count;i++){
     int y=(expandedRows?59:149)+step*i,key=rows[coverageStart+i];
     var data=coverageData[key];
     box(4,y,w-8,step,hover==140+i?"41414A":i%2==0?"29292F":"212123");
     string title=species[data[0]-1]+FormSuffix(key);
     int limit=Math.Max(5,(w-138)/(UI.English?7:13));
     if(title.Length>limit)title=title.Substring(0,limit-1)+"…";
     label(title,9,y+(step-15)/2,white);
     for(int j=0;j<2;j++){
      int type=data[2+j],x=w-129+j*45;
      if(j==0&&type==data[3])continue;
      if(UI.English)DrawTypeIcon(g,type,x,y+(step-12)/2);
      else label(typeNames[type],x,y+(step-15)/2,colors[type]);
     }
     label(data[1].ToString(),w-33,y+(step-15)/2,dim);
    }
   }else for(int i=0;i<12&&coverageStart+i<rows.Count;i++){
    int x=4+(w-8)*(i%6)/6,y=149+i/6*31;
    if(hover==140+i)box(x,y,(w-8)/6-2,31,"41414A");
    int key=rows[coverageStart+i];
    Sprite(g,book.slot[coverageData[key][0]],x+(w-8)/12-15,y,30,false,null,key);
   }
   if(rows.Count==0)label(customTypes.Count==0?UI.T("请选择攻击属性","Select attack types"):UI.T("该倍率下没有宝可梦","No matches at this multiplier"),12,169,dim);
   if(coverageStart>0)label(UI.T("‹ 上一页","‹ Prev"),9,214,gold);
   if(rows.Count>0)label((NdsRows?(expandedRows?UI.T("收起 ","Less "):UI.T("展开 ","More ")):"")+(coverageStart/RowCount+1)+" / "+((rows.Count+RowCount-1)/RowCount),w/2-(NdsRows?36:20),214,white);
   if(coverageStart+RowCount<rows.Count)label(UI.T("下一页 ›","Next ›"),w-63,214,gold);
  }
  readonly Image[] emptyTypes=new Image[17];
  static readonly int[][] growth=Array.ConvertAll(File.ReadAllLines(Asset("growth.txt")),s=>Array.ConvertAll(s.Split(),int.Parse));
  int Experience(long[] mon,out long remaining){
   remaining=0;
   if(mon==null||mon.Length<32||mon[2]<1||mon[2]>100)return -1;
   int dex=int.Parse(stats[mon[0]-1].Split()[0]),level=(int)mon[2];
   if(dex<1||dex>=growth[0].Length)return -1;
   var curve=growth[growth[0][dex]];
   if(mon[31]<curve[level])return -1;
   if(level==100)return 100;
   remaining=Math.Max(0,curve[level+1]-mon[31]);
   return (int)Math.Min(100,100*(mon[31]-curve[level])/(curve[level+1]-curve[level]));
  }
  string ExperienceHint(){
   long remaining;
   int percent=Experience(ViewedMember,out remaining);
   if(percent<0)return "";
   if(ViewedMember[2]==100)return UI.T("已达到最高等级","Maximum level");
   return UI.T("距离升级还差 ","Next level in ")+remaining.ToString("N0")+UI.T(" 点经验"," EXP");
  }
  static readonly int[] speciesWeights=Array.ConvertAll(File.ReadAllLines(Asset("weights.txt")),int.Parse);
  static Dictionary<int,int> FormWeights(int gen){
   var result=new Dictionary<int,int>();
   foreach(string line in File.ReadAllLines(Asset("formweights"+gen+".txt"))){
    int[] fields=Array.ConvertAll(line.Split(),int.Parse);
    result.Add(fields[0]*32+fields[1],fields[2]);
   }
   return result;
  }
  static readonly Dictionary<int,int> weights6=FormWeights(6),weights7=FormWeights(7);
  int Weight(long[] mon){
   if(mon==null)return 0;
   int dex=int.Parse(stats[BattleSpecies(mon)-1].Split()[0]);
   if(dex<=0||dex>speciesWeights.Length)return 0;
   var battle=LiveData(mon);
   if(generation==4&&battle!=null&&battle[4]>0)return (int)battle[4];
   int weight=speciesWeights[dex-1];
   if(generation>=4&&(mon.Length==34||mon.Length==41)){
    long form=mon[mon.Length-1];
    int adjusted;
    // Only Giratina and Shaymin change weight in the DS form tables.
    if(form>0&&form<32&&(generation>=6||dex==487||dex==492)&&
       (generation==7?weights7:weights6).TryGetValue(dex*32+(int)form,out adjusted))weight=adjusted;
   }
   if(generation==5&&battle!=null&&battle[4]>0)weight=(int)battle[4];
   if(generation<5||weight<=0)return weight;
   // Units are 0.1 kg. Apply ability before item and round each division down.
   int disabled=InactiveEffects(mon);
   long ability=(disabled&1)==0?mon[11]:0;
   if(ability==134)weight*=2;
   else if(ability==135)weight/=2;
   if(mon.Length>20&&mon[20]==539&&ability!=103&&(disabled&2)==0)weight/=2;
   return Math.Max(1,weight);
  }
  static bool WeightMove(int move){return move==67||move==447||move==484||move==535;}
  static string WeightPower(int move,int user,int target){
   if(target<=0)return "—";
   if(move==67||move==447)return target<100?"20":target<250?"40":target<500?"60":target<1000?"80":target<2000?"100":"120";
   if(user<=0)return "—";
   return user>=5*target?"120":user>=4*target?"100":user>=3*target?"80":user>=2*target?"60":"40";
  }
  int HiddenStrength(long iv){
   if(generation>=6)return 60;
   int bits=0;
   for(int i=0;i<6;i++)bits|=(int)((iv>>(5*i+1))&1)<<i;
   return 30+bits*40/63;
  }
  static readonly byte[] ranges5=File.ReadAllBytes(Asset("range5.bin"));
  bool ordinaryTriple,ordinaryDouble;
  int FirstFoe{get{return slots[6]!=null?6:slots[7]!=null?7:slots[8]!=null?8:-1;}}
  int FirstAlly{get{return lead>=0?lead:partner>=0?partner:thirdPartner>=0?thirdPartner:Math.Max(0,Array.FindIndex(slots,0,6,v=>v!=null));}}
  int BattleColumn(int slot){
   if(slot<0||slot>=slots.Length||slots[slot]==null)return -1;
   return slot>=6?slot-6:slot==lead?0:slot==partner?1:slot==thirdPartner?2:-1;
  }
  bool OutOfReach(int move,int target){
   if(!ordinaryTriple||pinnedFoe!=null||move<=0||move>=ranges5.Length)return false;
   switch(ranges5[move]){
    case 2:case 8:case 9:case 10:case 11:break;
    default:return false;
   }
   // Each trainer's slots run from their own left to right, mirrored across the field.
   int from=BattleColumn(pick),to=BattleColumn(target);
   return from>=0&&from==to&&from!=1&&(pick<6)!=(target<6);
  }
  string TripleRange(int move){
   if(generation!=5||(!ordinaryTriple&&slots[8]==null)||move<=0||move>=ranges5.Length)return "";
   if(pick<6&&focusedFoe>=6&&OutOfReach(move,focusedFoe))return UI.T("超出射程","Too far");
   switch(ranges5[move]){
    case 22:return UI.T("可跨位","Long range");
    case 9:return UI.T("周围全体","Nearby");
    case 11:return UI.T("相邻对手","Near foes");
    case 2:case 8:case 10:return UI.T("相邻单体","Adjacent");
    case 3:return UI.T("相邻同伴","Near ally");
    case 5:return UI.T("自身或同伴","Self/ally");
    case 7:return UI.T("自身","Self");
    case 4:case 13:return UI.T("己方全体","Our side");
    case 6:return UI.T("对方场地","Foe side");
    case 12:case 14:return UI.T("全场","Field");
    default:return "";
   }
  }
  int focusedFoe=-1;
  int FoeColumns{get{return ordinaryTriple||slots[8]!=null?3:ordinaryDouble||slots[7]!=null?2:1;}}
  bool CanFocusFoe{get{return (generation==4||generation==5)&&pinnedFoe==null&&FoeColumns>1&&FirstFoe>=0;}}
  void FocusFoe(int slot){
   if(!CanFocusFoe||slot>=6&&(slot>8||slots[slot]==null))return;
   focusedFoe=slot;hover=-1;tip.SetToolTip(this,"");Invalidate();
  }
  int TargetSlot(int index){
   if(pick<6&&focusedFoe>=6&&CanFocusFoe)return index==0?focusedFoe:-1;
   if(pick>=6&&HideFirstFight)return -1;
   if(pinnedFoe!=null&&pick<6)return index==0?6:-1;
   return pick<6?6+index:index==0?lead:index==1?partner:thirdPartner;
  }
  int TargetCount{
   get{
    if((ordinaryTriple||ordinaryDouble)&&pinnedFoe==null&&(pick<6?focusedFoe<6:!HideFirstFight))return ordinaryTriple?3:2;
    for(int i=2;i>=1;i--){
     int slot=TargetSlot(i);
     if(slot>=0&&slots[slot]!=null)return i+1;
    }
    return 1;
   }
  }
  int weatherElement;
  bool SuppressesWeather(int slot){
   if(slot<0||slots[slot]==null||slots[slot][10]<=0)return false;
   var mon=slots[slot];
   int ability=EffectiveAbility(mon);
   return ability==13||ability==76;
  }
  int WeatherBallType{
   get{
    if(weatherElement==0||FirstFoe<0||(lead<0&&partner<0&&thirdPartner<0)||
       SuppressesWeather(lead)||SuppressesWeather(partner)||SuppressesWeather(thirdPartner)||
       SuppressesWeather(6)||SuppressesWeather(7)||SuppressesWeather(8))return 0;
    return weatherElement;
   }
  }
  string MoveAccuracy(int move,long[] user,string original){
   if(!variablePower||!(hoenn||kanto||generation==4||generation==5)||(slots[6]==null&&slots[7]==null&&slots[8]==null)||(move!=12&&move!=32&&move!=90&&move!=329))
    return original=="0"?"-":original;
   var values=new string[TargetCount];
   for(int i=0;i<values.Length;i++){
    int slot=TargetSlot(i);
    var target=ViewedTarget(slot);
    if(target==null||OutOfReach(move,slot)){values[i]="—";continue;}
    long delta=user[2]-target[2];
    values[i]=delta<0?"×":Math.Min(100,30+delta).ToString();
   }
   return Array.TrueForAll(values,v=>v==values[0])?values[0]:String.Join("/",values);
  }
  bool variablePower=true,enemyVitalsPower,nearMaxFriendshipPower;
  string MovePower(int move,long[] mon,int index,string original){
   if(!variablePower)return original=="0"?"-":original;
   if(pick>=6&&!enemyVitalsPower&&(move==175||move==179||move==284||move==323||move==216||move==218))
    return "—";
   if((move==175||move==179||move==284||move==323)&&(mon[4]<=0||mon[10]<0||mon[10]>mon[4]))return "—";
   if(move==311&&WeatherBallType!=0)return "100";
   if(move==263){
    int status=Status(mon);
    return status==1||status==4||status==5?"140":original;
   }
   if(WeightMove(move)||move==386||move==358||move==362||move==474||move==506){
    int power;
    if(!int.TryParse(original,out power))power=0;
    int user=WeightMove(move)?Weight(mon):0;
    var powers=new string[TargetCount];
    for(int i=0;i<powers.Length;i++){
     int slot=TargetSlot(i);
     var target=ViewedTarget(slot);
     if((target==null&&TargetCount>1)||OutOfReach(move,slot)){powers[i]="—";continue;}
     if(move==386)powers[i]=StagePower(target,true);
     else if(WeightMove(move))powers[i]=WeightPower(move,user,target==null?0:Weight(target));
     else{
      int condition=Status(target);
      bool boost=move==358?condition==2:move==362?target!=null&&target[10]*2<=target[4]:
       move==474?condition==5:condition>=1&&condition<=5;
      powers[i]=boost&&power>0?(power*2).ToString():original;
     }
    }
    return Array.TrueForAll(powers,v=>v==powers[0])?powers[0]:String.Join("/",powers);
   }
   switch(move){
    case 500:return StagePower(mon,false);
    case 175:case 179:
     long hp=48*mon[10]/mon[4];
     return hp<=1?"200":hp<=4?"150":hp<=9?"100":hp<=16?"80":hp<=32?"40":"20";
    case 284:case 323:return Math.Max(1,(150*mon[10]+mon[4]/2)/mon[4]).ToString();
    case 216:case 218:
     if(mon.Length<=30||mon[30]<0||mon[30]>255)return "—";
     long friendshipPower=Math.Max(1,(move==216?mon[30]:255-mon[30])*2/5);
     if((hoenn||kanto)&&nearMaxFriendshipPower&&friendshipPower<100)return move==216?">FR":"<FR";
     return friendshipPower.ToString();
    case 237:return hideValues&&pick>=6?"—":HiddenStrength(mon[3]).ToString();
    case 376:
     if(pick>=6&&!actualPP)return "—";
     long pp=mon[13+index*2];
     return pp<=0?"0":pp==1?"200":pp==2?"80":pp==3?"60":pp==4?"50":"40";
   }
   return original=="0"?"-":original;
  }
  // Item ids are shared by the DS and 3DS games. Type indices use the panel order.
  static readonly int[] plateTypes={9,10,12,11,14,1,3,4,2,13,6,5,7,15,16,8};
  static readonly int[] driveTypes={10,12,9,14};
  bool SameTypeBonus(int move,long[] mon){
   if(move<1||move>info.Length||mon==null||generation!=3&&FirstFoe<0&&pinnedFoe==null)return false;
   // Fixed damage, OHKO, recoil-only and typeless attacks ignore STAB.
   switch(move){
    case 12:case 32:case 49:case 68:case 69:case 82:case 90:case 101:case 117:
    case 149:case 162:case 165:case 243:case 283:case 329:case 368:case 515:case 717:return false;
    case 248:case 251:case 353:if(generation<5)return false;break;
   }
   int type=MoveType(move,mon);
   if(type<0||type>=18)return false;
   var data=MemberData(mon);
   return type==data[2]||type==data[3];
  }
  int MoveElement(int id,long[] mon,string baseType){
   long item=mon.Length>20&&(InactiveEffects(mon)&2)==0?mon[20]:0;
   if(id==311&&(hoenn||kanto||generation==4||generation==5))return WeatherBallType;
   if(id==449&&generation>=4){
    if(item>=298&&item<=313)return plateTypes[item-298];
    if(generation>=6&&item==644)return 17;
   }
   if(id==546&&generation>=5&&item>=116&&item<=119)return driveTypes[item-116];
   if(id==718&&generation==7&&item>=904&&item<=920)return (int)item-903;
   if(id==237){
    if(hideValues&&(mon==pinnedFoe||Array.IndexOf(slots,mon)>=6))return -1;
    int bits=0;
    for(int j=0;j<6;j++)bits|=(int)((mon[3]>>(j*5))&1)<<j;
    return 1+bits*15/63;
   }
   return Array.IndexOf(types,baseType);
  }
  int MoveType(int id,long[] mon){
   if(id<=0||id>info.Length||mon==null)return -1;
   var move=info[id-1].Split();
   // A zero base power can still represent a damaging move (e.g. Gyro Ball).
   int element=MoveElement(id,mon,move[0]);
   return element>=0&&DamageClass(id,element)!=0?element:-1;
  }
  static int Effort(long[] a){
   int total=0;
   for(int i=23;i<29;i++)total+=(int)a[i];
   return total;
  }
  int bagPage,bagFilter;
  readonly List<int> bagRows=new List<int>();
  string BagTab(int index){return UI.T("全部|HP|状态|PP","All|HP|Status|PP").Split('|')[index];}
  int PPKind(long id){
   int first=ds?38:34;
   if(id==(ds?154:138))return 1;
   return id>=first&&id<first+4?(int)id-first+1:0;
  }
  void FilterBag(int filter){
   bagFilter=filter;
   bagRows.Clear();
   if(bag!=null)for(int at=3;at<bag.Length;at+=3){
    int kind=bag[at+2]!=0?1:PPKind(bag[at])!=0?3:2;
    if(filter==0||filter==kind||(filter==2&&bag[at]==(ds?23:19)))bagRows.Add(at);
   }
   bagPage=Math.Min(bagPage,Math.Max(0,(bagRows.Count-1)/6));
  }
  string BagEffect(int at){
   long v=bag[at+2],id=bag[at];
   if(v>0)return v+" HP";
   if(v<0)return id==(ds?23:19)?UI.T("全满＋解状态","Full + cure"):(-v*12.5)+"%";
   switch(PPKind(id)){
    case 1:return "PP +10";
    case 2:return "PP MAX";
    case 3:return UI.T("全 PP +10","All +10");
    case 4:return UI.T("全 PP 满","All PP");
   }
   int drug=(int)id-(ds?18:14),berry=(int)id-(ds?149:133);
   if(drug>=0&&drug<5)return UI.T("解毒|治灼伤|解冻|唤醒|解麻痹","Poison|Burn|Freeze|Sleep|Paralysis").Split('|')[drug];
   if(berry>=0&&berry<5)return UI.T("解麻痹|唤醒|解毒|治灼伤|解冻","Paralysis|Sleep|Poison|Burn|Freeze").Split('|')[berry];
   if(berry==7)return UI.T("解混乱","Confusion");
   return UI.T("解状态","Status");
  }
  string BagHint(){
   var lines=new List<string>();
   for(int at=3;at<bag.Length;at+=3){
    if(lines.Count==8){lines.Add(UI.T("点击查看全部","Click for all items"));break;}
    lines.Add(Item(bag[at])+" × "+bag[at+1]+"    "+BagEffect(at));
   }
   return String.Join(Environment.NewLine,lines);
  }
  const int MovesY=150,Footer=214;
  readonly System.Drawing.Text.PrivateFontCollection fonts=new System.Drawing.Text.PrivateFontCollection();
  readonly System.Collections.Generic.Dictionary<int,Image> sprites=new System.Collections.Generic.Dictionary<int,Image>();
  readonly string[] types="NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK FAIRY UNKNOWN".Split();
  readonly string[] typeNames=UI.T("一般 格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶 妖精 未知",
   "Normal Fighting Flying Poison Ground Rock Bug Ghost Steel Fire Water Grass Electric Psychic Ice Dragon Dark Fairy Unknown").Split();
  readonly string[] colors="C5C2B9 FF896C B2C1FF DC94FF F1CC87 D4B76B C7DB68 BD9BF7 CADAE7 FF8866 76BFFF 83E398 FFE470 FF8EBD 93ECEB B39AFF C5AAA1 FFA4D3 C5C5C5".Split();
  readonly long[][] slots=new long[9][];
  readonly Image[] trainerBalls=new Image[2];
  bool TrainerStrip{get{return pick>=6&&opposingTrainer>0&&trainerBalls[0]!=null;}}
  static Image KalosBadge(int index){
   var image=new Bitmap(18,18);
   using(var g=Graphics.FromImage(image))
   using(var font=new Font(FontFamily.GenericSansSerif,11,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    g.FillEllipse(index>=8?Brushes.Gold:Brushes.DimGray,1,1,16,16);
    g.DrawString((index%8+1).ToString(),font,index>=8?Brushes.Black:Brushes.White,new RectangleF(0,0,18,18),center);
   }
   return image;
  }
  readonly Image[] badges=new Image[32];
  static string StagePower(long[] mon,bool punishment){
   if(!HasStages(mon))return "—";
   int boosts=0;
   for(int i=32;i<39;i++)boosts+=Math.Max(0,(int)mon[i]-6);
   return (punishment?Math.Min(200,60+20*boosts):20+20*boosts).ToString();
  }
  static readonly string[] statusIcons={"","PAR","SLP","FRZ","BRN","PSN","FNT"};
  readonly Image[] conditions=new Image[7],typeIcons=new Image[19];
  bool DrawTypeIcon(Graphics g,int type,int x,int y){
   if(!UI.English||generation>5)return false;
   if(typeIcons[type]==null){
    var path=Asset("types/"+typeNames[type].ToLowerInvariant()+".png");
    if(!File.Exists(path))return false;
    typeIcons[type]=Image.FromFile(path);
   }
   g.DrawImageUnscaled(typeIcons[type],x,y);
   return true;
  }
  int Status(long[] mon){
   if(mon==null)return 0;
   if(mon[10]==0)return 6;
   bool hasForm=mon.Length==34||mon.Length==41;
   if(!hasForm&&mon.Length!=33&&mon.Length!=40)return 0;
   long raw=mon[mon.Length-(hasForm?2:1)];
   if(generation>=5)return raw>=1&&raw<=5?(int)raw:0;
   if(raw>0&&raw<8)return 2;
   return raw==8||raw==128?5:raw==16?4:raw==32?3:raw==64?1:0;
  }
  void DrawStatus(Graphics g,long[] mon,int x,int y){
   int condition=Status(mon);
   if(condition==0)return;
   if(conditions[condition]==null)conditions[condition]=Image.FromFile(Asset("status/"+statusIcons[condition]+".png"));
   g.DrawImageUnscaled(conditions[condition],x,y);
  }
  static bool HasStages(long[] mon){
   if(mon==null||(mon.Length!=39&&mon.Length!=40&&mon.Length!=41))return false;
   for(int i=32;i<39;i++)if(mon[i]<0||mon[i]>12)return false;
   return true;
  }
  bool StageView{get{return (hoenn||kanto||generation==4||generation==5)&&page==ViewPage.Home&&!bagOpen&&!statsOpen&&HasStages(ViewedMember);}}
  static string StageText(long raw){return (raw-6).ToString("+0;-0;0");}
  static string StageHint(long[] mon,int index){
   return UI.T("攻击 防御 特攻 特防 速度 命中 闪避","Attack Defense Sp.Atk Sp.Def Speed Accuracy Evasion").Split()[index]+" "+StageText(mon[32+index]);
  }
  bool BadgeView{get{return !StageView&&!((StepView||RouteView)&&badgeLayout==0)&&mask>=0&&badgeStyle!=2&&page==ViewPage.Home&&!bagOpen&&!statsOpen&&ViewedMember!=null;}}
  Rectangle BadgeBody(Graphics g){
   const int top=33;
   int left=0,right=Width,upper=top,bottom=TrackerHeight;
   if(!BadgeView)return new Rectangle(0,top,Width,Footer-top);
   int sets=TwoRegions&&badgeRegion<2?2:1;
   int layout=badgeLayout;
   if(sets==1&&layout>=4)layout=layout==4?2:1;
   for(int row=0;row<sets;row++){
    int side=layout==4?2+row:layout==5?1-row:layout;
    bool vertical=side>=2;
    int size=vertical?18:sets==1?20:16;
    int x=0,y=top;
    switch(side){
     case 0:bottom-=size;y=bottom;break;
     case 1:y=upper;upper+=size;break;
     case 2:x=left;left+=size;break;
     case 3:right-=size;x=right;break;
    }
    if(g==null)continue;
    int zone=TwoRegions?(badgeRegion+row)%2:0;
    int extent=vertical?TrackerHeight-top:Width;
    int gap=Math.Min(29,extent/8);
    int offset=(extent-8*gap)/2;
    for(int i=0;i<8;i++){
     int owned=(mask>>(zone*8+i))&1;
     if(badgeStyle==1&&owned==0)continue;
     int at=offset+i*gap,icon=Math.Min(size-2,18);
     g.DrawImage(badges[zone*16+owned*8+i],x+(vertical?1:at+(gap-icon)/2),y+(vertical?at+(gap-icon)/2:1),icon,icon);
    }
   }
   if(layout!=0&&layout!=5)bottom=Math.Min(bottom,upper+Footer-top);
   return Rectangle.FromLTRB(left,upper,right,bottom);
  }
  Point BodyPoint(int x,int y){
   if(y<33||!BadgeView)return new Point(x,y);
   return BadgePoint(x,y,BadgeBody(null));
  }
  Point BadgePoint(int x,int y,Rectangle r){
   if(!r.Contains(x,y))return new Point(0,Footer);
   return new Point((x-r.Left)*Width/r.Width,33+(y-r.Top)*(Footer-33)/r.Height);
  }
  readonly ToolTip tip=new ToolTip();
  int pick,mask,lead=-1,detail=-1,hover=-1;
  string last;
  readonly string recordRoot;
  sealed class HistoryEntry{
   public readonly int id;
   public readonly string text;
   public HistoryEntry(int key,string caption){id=key;text=caption;}
   public override string ToString(){return text;}
  }
  readonly Dictionary<string,List<HistoryEntry>> history=new Dictionary<string,List<HistoryEntry>>();
  readonly List<HistoryEntry> seen=new List<HistoryEntry>();
  List<HistoryEntry> HistoryRows(){
   if(page==ViewPage.Seen)return seen;
   List<HistoryEntry> rows;
   if(ViewedMember!=null&&history.TryGetValue(Identity(ViewedMember),out rows))return rows;
   return new List<HistoryEntry>();
  }
  int HistoryLink(int row){
   var entries=HistoryRows();
   int i=entries.Count-1-scroll-row;
   return row>=0&&row<6&&i>=0&&i<entries.Count?entries[i].id:0;
  }
  static bool KnowsMove(long[] mon,int move){
   for(int i=12;i<20;i+=2)if(mon[i]==move)return true;
   return false;
  }
  readonly HashSet<string> encountered=new HashSet<string>();
  int scroll;
  bool IsShiny(long[] mon){
   if(mon==null||mon.Length<30)return false;
   long xor=mon[1]^mon[29];
   return ((xor^(xor>>16))&65535)<(generation>=6?16:8);
  }
  string Identity(long[] mon){return mon[0]+"-"+mon[1].ToString("X8");}
  readonly Dictionary<string,long[]> records=new Dictionary<string,long[]>();
  readonly HashSet<int> bookmarks=new HashSet<int>();
  void ToggleBookmark(int id){
   if(!bookmarks.Add(id))bookmarks.Remove(id);
   WriteMarks();Invalidate();
  }
  // ndstracker IconDrawer.lua
  static readonly byte[] gearIcon={24,126,126,231,231,126,126,24};
  static readonly byte[] bookmarkIcon={126,129,129,129,129,129,153,165,195};
  static readonly byte[] markedIcon={126,255,255,255,255,255,255,231,195};
  void PixelIcon(Graphics g,byte[] rows,int x,int y,string color){
   using(var ink=new SolidBrush(PanelColor(color)))
    for(int j=0;j<rows.Length;j++)for(int i=0;i<8;i++)
     if((rows[j]&(128>>i))!=0)g.FillRectangle(ink,x+i,y+j,1,1);
  }
  readonly Dictionary<int,char[]> marks=new Dictionary<int,char[]>();
  bool followEnemy,hideValues;
  string recordFile;
  bool loadingLog;
  readonly HashSet<string> logged=new HashSet<string>();
  readonly List<string> orderedLog=new List<string>();
  void SwitchLog(string key){
   string file=key==null?null:Path.Combine(recordRoot,key+".tsv");
   if(recordFile==file)return;
   ClearPadStat();previousPad=-1;
   focusedFoe=-1;pinnedFoe=null;pinnedStats=null;pinnedBattle=null;
   firstFightStarted=firstFightComplete=false;
   encounterStats=new[]{new EncounterStats(),new EncounterStats()};
   records.Clear();history.Clear();seen.Clear();encountered.Clear();marks.Clear();bookmarks.Clear();logged.Clear();orderedLog.Clear();logError="";
   ReadRepel(null);stepsBase=0;footerPage=1;recordFile=file;last=null;scroll=0;
   if(file!=null&&File.Exists(file))ReadRecords(file,false);
  }
  void ReadRecords(string file,bool merge){
   if(merge&&String.Equals(file,recordFile,StringComparison.OrdinalIgnoreCase))return;
   loadingLog=!merge;
   try{
    foreach(var line in File.ReadLines(file)){
     var fields=line.Split('\t');
     if(fields.Length==2&&fields[0]=="B"){
      int id;
      if(int.TryParse(fields[1],out id)&&id>0&&id<=stats.Length&&stats[id-1]!="0")bookmarks.Add(id);
      continue;
     }
     if(fields.Length==3&&fields[0]=="M"){
      int slot;
      if(int.TryParse(fields[1],out slot)&&slot>0&&slot<=stats.Length&&stats[slot-1]!="0"&&
       fields[2].Length==6&&Array.TrueForAll(fields[2].ToCharArray(),v=>".+-=".IndexOf(v)>=0))
       marks[slot]=fields[2].Replace('.', '\0').Replace('-', '−').ToCharArray();
      continue;
     }
     if(fields.Length!=2||(fields[0]!="0"&&fields[0]!="1"))continue;
     long[] mon;
     if(!Numbers(fields[1].Split(' '),out mon)||(mon.Length!=20&&mon.Length!=30)||mon[0]<1||mon[0]>stats.Length||
        stats[mon[0]-1]=="0"||mon[1]<0||mon[1]>uint.MaxValue||mon[2]<1||mon[2]>100)continue;
     Observe(mon,fields[0]=="1");
    }
   }catch(IOException e){logError=e.Message;}catch(UnauthorizedAccessException e){logError=e.Message;}
   finally{loadingLog=false;}
   if(merge){WriteMarks();Invalidate();}
  }
  string logError="";
  void LogMember(long[] mon,bool foe){
   if(recordFile==null)return;
   var entry=new long[mon.Length>=30?30:20];
   if(entry.Length==30)entry[29]=mon[29];
   Array.Copy(mon,entry,3);
   // Older logs did not store abilities. A zero marker means unknown, not slot 0.
   if(!loadingLog||mon[10]==1){entry[10]=1;entry[11]=mon[11];}
   for(int i=12;i<20;i+=2)entry[i]=mon[i];
   var line=(foe?"1":"0")+"\t"+String.Join(" ",entry);
   if(!logged.Add(line))return;
   orderedLog.Add(line);
   TrackCounts(entry,foe);
   if(loadingLog)return;
   try{
    Directory.CreateDirectory(recordRoot);
    File.AppendAllText(recordFile,line+Environment.NewLine);
    logError="";
   }catch(IOException e){logError=e.Message;}catch(UnauthorizedAccessException e){logError=e.Message;}
  }
  void BrowseRecords(){
   using(var dialog=new Form{Text=UI.T("对战记录","Battle log"),Icon=FindForm().Icon,StartPosition=FormStartPosition.CenterParent,Font=Font,ClientSize=new Size(610,405)}){
    var search=new TextBox{AccessibleName=UI.T("搜索名字、PID 或招式","Search name, PID or move")};
    var list=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false};
    var only=new CheckBox{Text=UI.T("只看收藏","Favorites"),AutoSize=true,Anchor=AnchorStyles.Right|AnchorStyles.Top};
    only.Location=new Point(482,16);dialog.Controls.Add(only);
    search.SetBounds(14,14,455,28);list.SetBounds(14,52,582,292);
    search.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
    list.Anchor=search.Anchor|AnchorStyles.Bottom;
    list.Columns.Add(UI.T("宝可梦","Pokémon"),108);list.Columns.Add("PID",94);
    list.Columns.Add(UI.T("来源","Source"),65);list.Columns.Add(UI.T("已见招式","Observed moves"),284);
    var load=new Button{Text=UI.T("导入","Import")};var save=new Button{Text=UI.T("导出","Export")};
    var count=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
    count.SetBounds(14,352,325,38);count.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
    load.SetBounds(350,352,115,38);save.SetBounds(477,352,119,38);
    load.Anchor=save.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;UI.PrimaryButton(save);
    dialog.Controls.AddRange(new Control[]{search,list,count,load,save});
    Action populate=()=>{
     list.BeginUpdate();list.Items.Clear();
     try{
      foreach(var pair in records){
       var mon=pair.Value;
       bool marked=bookmarks.Contains((int)mon[0]);
       if(only.Checked&&!marked)continue;
       string[] cols={(marked?"★ ":"")+species[int.Parse(stats[mon[0]-1].Split()[0])-1],mon[1].ToString("X8"),
        encountered.Contains(pair.Key)?UI.T("对手","Foe"):UI.T("队伍","Party"),String.Join("  ",history[pair.Key])};
       if(String.Join(" ",cols).IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)
        list.Items.Add(new ListViewItem(cols));
      }
      count.Text=logError.Length>0?logError:list.Items.Count+UI.T(" 条记录"," records");
     }finally{list.EndUpdate();}
    };
    load.Click+=(o,e)=>{using(var picker=new OpenFileDialog{Filter="PokeRNGPilot (*.tsv)|*.tsv"}){
     if(picker.ShowDialog(dialog)==DialogResult.OK){ReadRecords(picker.FileName,true);populate();}
    }};
    save.Click+=(o,e)=>{using(var picker=new SaveFileDialog{Filter="PokeRNGPilot (*.tsv)|*.tsv",FileName="battle.tsv"}){
     if(picker.ShowDialog(dialog)!=DialogResult.OK)return;
     try{File.WriteAllLines(picker.FileName,EntriesWithMarks());}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}
    }};
    only.CheckedChanged+=(o,e)=>populate();
    search.TextChanged+=(o,e)=>populate();populate();dialog.ShowDialog(this);
   }
  }
  bool extrasVisible;
  void Extras(){
   if(extrasVisible)return;
   var menu=new ContextMenuStrip{ShowImageMargin=true,Font=Font};
   menu.Closed+=(o,e)=>{extrasVisible=false;BeginInvoke(new Action(menu.Dispose));};
   menu.Items.Add(UI.T("能力标记计分板","Marking score sheet"),null,(o,e)=>ShowScores());
   menu.Items.Add(UI.T("对战记录","Battle log"),null,(o,e)=>BrowseRecords());
   if(hoenn||kanto||records4||generation>=5||CubeStats)menu.Items.Add(UI.T("游戏统计","Game statistics"),null,(o,e)=>ShowCounters());
   menu.Items.Add(UI.T("种族值排行","Base stat rankings"),null,(o,e)=>ShowRankings());
   menu.Items.Add(UI.T("遇敌统计","Encounter statistics"),null,(o,e)=>ShowEncounterStats());
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add(UI.T("外观与显示","Appearance"),null,(o,e)=>ShowOptions(0));
   menu.Items.Add(UI.T("战斗设置","Battle options"),null,(o,e)=>ShowOptions(1));
   menu.Items.Add(UI.T("主题配色","Colors"),null,(o,e)=>ShowOptions(2));
   menu.Items.Add(UI.T("扩展管理","Extensions"),null,(o,e)=>ShowExtensions());
   menu.Items.Add(UI.T("快捷键","Shortcuts"),null,(o,e)=>ShowOptions(3));
   menu.Items.Add(UI.T("操作说明","Controls"),null,(o,e)=>MessageBox.Show(this,UI.T("点击头像切换队员，点击招式查看详情。\n右键能力名称可标记加减，右键其他区域返回首页。\n对战记录自动保存。","Click a portrait or move for details.\nRight-click a stat to mark it, or elsewhere to return home.\nLogs persist.")));
   menu.Show(this,new Point(Width/2,198));extrasVisible=menu.Visible;
  }
  void Observe(long[] mon,bool foe){
   LogMember(mon,foe);
   string id=Identity(mon);records[id]=mon;
   List<HistoryEntry> events;
   if(!history.TryGetValue(id,out events))history[id]=events=new List<HistoryEntry>();
   if(foe&&encountered.Add(id)){
    int dex=int.Parse(stats[mon[0]-1].Split()[0]);
    seen.Add(new HistoryEntry(dex,"Lv."+mon[2]+"   "+species[dex-1]+"    "+mon[1].ToString("X8")));
   }
   for(int i=12;i<20;i+=2){
    int m=(int)mon[i];if(m<=0||m>=moves.Length)continue;
    if(!events.Exists(line=>line.id==m))events.Add(new HistoryEntry(m,"Lv."+mon[2]+"    "+moves[m]));
   }
  }
  public TeamPanel(string code){
   recordRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","battle-records",Path.GetFileName(code));
   string group=code.Substring(0,3);
   bikeRecords=group=="IPG"||group=="IPK";dpRecords=group=="ADA"||group=="APA";records4=bikeRecords||group=="CPU"||dpRecords;
   gameGroup=group;dexVersion=DexVersion(group);
   hoenn=group=="BPE"||group=="AXV"||group=="AXP";kanto=group=="BPR"||group=="BPG";
   generation="EKJ EK2 ECR ECL".Contains(group)?6:"BND BNE A2A A2B".Contains(group)?7:group.StartsWith("IR")?5:"ADA APA CPU IPG IPK".Contains(group)?4:3;
   ds=generation!=3;LoadForms();
   string suffix=ds?generation.ToString():"";
   stats=File.ReadAllLines(Asset("species"+suffix+".txt"));
   info=File.ReadAllLines(Asset("moves"+suffix+".txt"));
   genderRatios=generation<=5?File.ReadAllBytes(Asset("gender"+generation+".bin")):new byte[0];
   moveClasses=File.ReadAllBytes(Asset("categories"+generation+".bin"));
   items=File.ReadAllLines(Asset((ds?"items":"items3")+(UI.English?"_en":"_zh")+".txt"));
   icons=new int[808];
   var original=File.ReadAllLines(Asset("species.txt"));
   for(int i=0;i<original.Length;i++)if(original[i]!="0")icons[int.Parse(original[i].Split()[0])]=i+1;
   string set=badgeFamily=group=="BPR"||group=="BPG"?"FRLG":generation==4?(group.StartsWith("IP")?"HGSS":"DPPT"):
    generation==5?(group=="IRE"||group=="IRD"?"BW2":"BW"):generation==6&&group.StartsWith("EK")?"XY":"RSE";
   ResizeRedraw=true;
   if(hoenn||kanto){
    trainerBalls[0]=Image.FromFile(Asset("pokeball_large.png"));
    trainerBalls[1]=Image.FromFile(Asset("pokeball_large_off.png"));
   }
   fonts.AddFontFile(Asset("fusion-pixel-12px-monospaced-zh_hans.ttf"));
   DoubleBuffered=true;BackColor=Color.FromArgb(17,17,19);
   Size=new Size(328,TrackerHeight);
   for(int i=0;i<16;i++)badges[i]=set=="XY"?KalosBadge(i):Image.FromFile(Asset(set+"_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   if(TwoRegions)for(int i=0;i<16;i++)badges[16+i]=Image.FromFile(Asset("HGSS_K_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   footerTimer.Tick+=(o,e)=>{
    var cursor=PointToClient(MousePosition);
    if(ClientRectangle.Contains(cursor)&&cursor.Y>=Footer)return;
    if(StageView&&(rotateStages||rotateDamage||rotateField)){
     AdvanceBattleStat();Invalidate();return;
    }
    int shown=CurrentFooter;if(shown<0)return;
    footerPage=(shown+1)%3;if(CurrentFooter!=shown)Invalidate();
   };
   SetupOptions();
   SetupExtensions();
   MouseLeave+=(o,e)=>{hover=-1;extensionButtons=MouseButtons.None;ExtensionMouse(-1,-1,0);Invalidate();};
   MouseUp+=(o,e)=>{extensionButtons&=~e.Button;ExtensionMouse(e.X,e.Y,0);};
   MouseWheel+=(o,e)=>{
    if(ExtensionMouse(e.X,e.Y,e.Delta)||customScreen!=null)return;
    if(e.Delta==0||optionsPanel!=null||dexPanel!=null)return;
    int step=e.Delta<0?1:-1;
    if(!bagOpen&&(generation==4||generation==5)&&page==ViewPage.Home&&!statsOpen&&detail<0)
     CycleBattler(step);
    else StepPanelPage(step);
   };
   MouseMove+=(o,e)=>{
    extensionButtons=e.Button;
    if(ExtensionMouse(e.X,e.Y,0)){
     hover=-1;Cursor=Cursors.Hand;tip.SetToolTip(this,"");return;
    }
    if(customScreen!=null){Cursor=Cursors.Default;return;}
    int hit=Hit(e.X,e.Y);
    if(hit!=hover){hover=hit;Invalidate();}
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    if(hit==51)LearnHeader(LearnKey(ViewedMember),(int)ViewedMember[2]);
    string msg=hit>=60&&hit<65?StageHint(ViewedMember,hit-60):hit==56?routes[currentRoute-1].title+UI.T(" · 查看道路资料"," · Route details"):hit==54?UI.T("设置步数目标","Set step goal"):hit==55?UI.T("归零后再次点击恢复累计步数","Click again at zero to restore total"):hit==52?UI.T("外观与显示","Appearance"):hit==53?(bookmarks.Contains((int)ViewedMember[0])?UI.T("取消收藏","Remove favorite"):UI.T("收藏宝可梦","Favorite species")):hit==51?levelHint:hit==50?LevelTooltip():hit==57?UI.T("右侧对手","Right opponent"):hit==49?(FoeColumns==3?UI.T("中间对手","Middle opponent"):UI.T("右侧对手","Right opponent")):hit>=45?UI.T("打开图鉴","Open Pokédex"):hit==44?UI.T("记录与设置","Logs and settings"):hit==43?MapTitle:hit==41?UI.T("上一页","Previous"):hit==42?UI.T("下一页","Next"):hit==15?UI.T("面板菜单","Menu"):hit>=20&&hit<30?pages[hit-20]:hit>=30?UI.T("查看队员","View member"):hit==16?UI.T("返回菜单","Back to menu"):hit==14?UI.T("返回招式","Back to moves"):hit==7?UI.T("回复道具","Healing items"):hit==9?UI.T("个体值与努力值","IVs and EVs"):hit==8?UI.T("关闭","Close"):hit==6?UI.T("对手","Opponent"):hit>=10?UI.T("查看招式","Move details"):"";
    if(page==ViewPage.Home&&ViewedMember!=null){
     if(hit==20||hit==22)msg=DefenseHint(ViewedMember)+Environment.NewLine+msg;
     if(hit==47){
      var mon=ViewedMember;
      int ability=ds?(int)mon[11]:MemberData(mon)[4+mon[11]];
      msg=DexHint("A",ability,msg);
     }
     if(hit==48&&detail>=0){
      int selectedMove=(int)ViewedMember[12+2*detail];
      msg=DexHint("M",selectedMove,msg);
      string targets=TargetHint(selectedMove,detail);
      if(targets!="")msg=targets+Environment.NewLine+msg;
     }
    }
    if(hit>=10&&hit<=13&&ViewedMember!=null){
     if(detail<0)msg=DexHint("M",(int)ViewedMember[12+2*(hit-10)],msg);
     else msg=UI.T("返回招式","Back to moves");
     int hoveredMove=(int)ViewedMember[12+2*(hit-10)];
     if(detail<0&&SameTypeBonus(hoveredMove,ViewedMember))msg=UI.T("本系加成 · 威力栏显示基础或当前威力，未计入加成","STAB applies · Listed power excludes this bonus")+Environment.NewLine+msg;
     string targets=detail<0?TargetHint(hoveredMove,hit-10):"";
     if(targets!="")msg=targets+Environment.NewLine+msg;
     string range=detail<0?TripleRange(hoveredMove):"";
     if(range!="")msg=UI.T("三打射程 · ","Triple range · ")+range+Environment.NewLine+msg;
    }
    if(hit==46||hit>=0&&hit<6){
     int slot=hit==46?pick:hit;
     string speciesName=species[int.Parse(stats[ViewedTarget(slot)[0]-1].Split()[0])-1];
     string shown=DisplayName(slot,int.Parse(stats[ViewedTarget(slot)[0]-1].Split()[0]));
     if(shown!=speciesName)msg=shown+" · "+speciesName;
    }
    if(hit>=1000)msg=fieldEffects[(fieldPage-1)*6+(e.Y-66)/23]+Environment.NewLine+UI.T("查看招式 · ","Move details · ")+moves[hit-1000];
    if(hit==77)msg=FieldSummary+UI.T(" · 查看场上状态"," · View effects");
    if(hit==76)msg=UI.T("切换招式与场上状态","Cycle moves and field effects");
    if(hit==78)msg=UI.T("查看训练家队伍  #","View trainer team  #")+opposingTrainer;
    if(hit==75)msg=moves[enemyMove]+UI.T(" · 查看招式"," · Move details");
    if(hit>=70&&hit<=74)msg=hit==70?(showCatchRate?Item(catchState[11]>0?5:4)+" · ":"")+UI.T("比较精灵球捕获率","Compare catch rates"):hit==74?UI.T("返回","Back"):UI.T("仅预估捕获率，不改变游戏 HP","Preview only. Game HP stays unchanged.");
    if(hit==20&&page==ViewPage.Home){
     var point=BodyPoint(e.X,e.Y);
     int status=Status(ViewedMember);
     if(status!=0&&point.X>=22&&point.X<48&&point.Y<48){
      long[] current=ViewedMember;
      msg=status==5&&generation<=4&&current[current.Length-(current.Length==34||current.Length==41?2:1)]==128?UI.T("剧毒","Badly poisoned"):
       UI.T("正常|麻痹|睡眠|冰冻|灼伤|中毒|濒死","Healthy|Paralyzed|Asleep|Frozen|Burned|Poisoned|Fainted").Split('|')[status];
     }
    }
    if(page==ViewPage.Coverage&&hit>=100)msg=CoverageTip(hit);
    if(hit>=90&&hit<95)msg=UI.T("查看游走详情","View roamer details");
    if(hit>=150&&hit<156){
     int id=HistoryLink(hit-150);
     msg=page==ViewPage.Seen?UI.T("查看宝可梦图鉴","View Pokédex"):DexHint("M",id,UI.T("查看招式","Move details"));
    }
    if(hit==43&&page==ViewPage.Map)msg=UI.T("返回游走列表","Back to roamers");
    if(allowPin&&(hit==6||hit==49||hit==57))msg=pinnedFoe==null?UI.T("右键锁定对手快照","Right-click to lock opponent"):UI.T("右键解除锁定，返回实时数据","Right-click to resume live data");
    if(CanFocusFoe&&(hit==6||hit==49||hit==57)){
     int foeIndex=hit==6?6:hit==49?7:8;
     string action=focusedFoe==foeIndex?UI.T("中键恢复全部目标","Middle-click for all targets"):UI.T("中键仅计算此目标","Middle-click to focus target");
     msg=allowPin?action+Environment.NewLine+msg:action;
    }
    if(page==ViewPage.Home&&hit>=TargetRowHit&&hit<TargetRowHit+9){
     int slot=hit-TargetRowHit;
     var target=ViewedTarget(slot);
     msg=DisplayName(slot,MemberData(target)[0])+UI.T(" · 查看图鉴"," · Open Pokédex")+Environment.NewLine+DefenseHint(target);
     if(slot>=6&&CanFocusFoe)msg+=Environment.NewLine+(focusedFoe==slot?UI.T("中键恢复全部目标","Middle-click for all targets"):UI.T("中键仅计算此目标","Middle-click to focus target"));
    }
    if(hit==7)msg=BagHint();
    if(hit>=80&&hit<=86)msg=hit<=83?BagTab(hit-80):hit==84?UI.T("上一页","Previous"):hit==85?UI.T("下一页","Next"):UI.T("返回","Back");
    if(tip.GetToolTip(this)!=msg)tip.SetToolTip(this,msg);
   };
   MouseDown+=(o,e)=>{
    Focus();
    extensionButtons|=e.Button;
    if(customScreen!=null){
     ExtensionMouse(e.X,e.Y,0);
     if(e.Button==MouseButtons.Right&&customScreen!=null)customScreen.Dispatch("@screenBack");
     else if(e.Button==MouseButtons.Left&&customScreen!=null)ExtensionPointer(e.X,e.Y);
     return;
    }
    if(ExtensionMouse(e.X,e.Y,0)&&e.Button!=MouseButtons.Left)return;
    int hit=Hit(e.X,e.Y);
    if(page==ViewPage.Home&&hit>=TargetRowHit&&hit<TargetRowHit+9&&e.Button!=MouseButtons.Right){
     int slot=hit-TargetRowHit;
     if(e.Button==MouseButtons.Middle&&slot>=6&&CanFocusFoe)FocusFoe(focusedFoe==slot?-1:slot);
     if(e.Button==MouseButtons.Left)OpenDex("P",MemberData(ViewedTarget(slot))[0]);
     return;
    }
    if(CanFocusFoe&&e.Button==MouseButtons.Middle&&(hit==6||hit==49||hit==57)){
     int clicked=hit==6?6:hit==49?7:8;
     FocusFoe(focusedFoe==clicked?-1:clicked);return;
    }
    if(e.Button==MouseButtons.Right){
     if(allowPin&&(hit==6||hit==49||hit==57)){TogglePin(hit==49?7:hit==57?8:6);return;}
     var pos=BodyPoint(e.X,e.Y);
     if(!HidePartyBody&&!bagOpen&&ViewedMember!=null&&page==ViewPage.Home&&pos.X>=Width-122&&pos.Y>=36&&pos.Y<120){
      ChangeMark((int)ViewedMember[0],(pos.Y-36)/14);
      Invalidate();return;
     }
     page=ViewPage.Home;bagOpen=statsOpen=false;detail=-1;Invalidate();return;
    }
    if(e.Button!=MouseButtons.Left)return;
    if(running.Count!=0&&ExtensionPointer(e.X,e.Y))return;
    if(hit>=0&&running.Count!=0){
     ExtensionInput(hit,e.X,e.Y);
    }
    if(e.Y>=207&&page==ViewPage.Defense){includeAbility=!includeAbility;Invalidate();return;}
    if(page==ViewPage.Coverage&&hit>=100){CoverageClick(hit);return;}
    if(hit>=150&&hit<156&&(page==ViewPage.History||page==ViewPage.Seen)){
     int id=HistoryLink(hit-150);
     if(id>0)OpenDex(page==ViewPage.Seen?"P":"M",id);
     return;
    }
    if(hit==8){ClosePanel();return;}
    if(hit<0)return;
    if(hit>=60&&hit<65){if(hideValues&&pick>=6)return;hit=9;}
    if(bagOpen&&hit>=80&&hit<=86){
     if(hit<=83){bagPage=0;FilterBag(hit-80);}
     else if(hit==84||hit==85)StepPanelPage(hit==84?-1:1);
     else bagOpen=false;
     Invalidate();return;
    }
    if(hit==78){OpenDex("T",opposingTrainer);return;}
    if(hit==56){OpenDex("R",currentRoute);return;}
    if(hit>=70&&hit<=74){
     if(hit==70){page=ViewPage.Catch;hpAdjust=0;}
     else if(hit==74)page=ViewPage.Home;
     else if(hit==72)hpAdjust=0;
     else if(catchState!=null){
      int max=(int)catchState[3],hp=(int)catchState[2];
      int proposed=hpAdjust+(hit-72)*10;
      if(proposed>=-100*(hp-1)/max-9&&proposed<=100*(max-hp)/max+9)
       hpAdjust=Math.Max(-90,Math.Min(90,proposed));
     }
     Invalidate();return;
    }
    if(hit==54){ChooseGoal();return;}
    if(hit==55){ResetSteps();return;}
    if(hit==52){ShowOptions(0);return;}
    if(hit==53){ToggleBookmark((int)ViewedMember[0]);return;}
    if(hit==51){
     int dex=LearnKey(ViewedMember);
     LearnHeader(dex,(int)ViewedMember[2]);
     jumpToLevels=true;
     OpenDex(formLevels.ContainsKey(dex)?"F":"P",dex);return;
    }
    if(hit==50){
     jumpToEvolution=true;
     try{OpenDex("P",MemberData(ViewedMember)[0]);}finally{jumpToEvolution=false;}
     return;
    }
    if(hit==49||hit==57||hit>=0&&hit<=6){pick=hit==49?7:hit==57?8:hit;page=ViewPage.Home;detail=-1;bagOpen=statsOpen=false;Invalidate();return;}
    if(hit==45){OpenDex("P",0);return;}
    if(hit==46){OpenDex("P",int.Parse(stats[ViewedMember[0]-1].Split()[0]));return;}
    if(hit==47){
     var mon=ViewedMember;
     OpenDex("A",ds?(int)mon[11]:MemberData(mon)[4+mon[11]]);return;
    }
    if(hit>=1000){OpenDex("M",hit-1000);return;}
    if(hit==76){fieldPage=(fieldPage+1)%(2+Math.Max(0,fieldEffects.Count-1)/6);Invalidate();return;}
    if(hit==77){fieldPage=1+Math.Max(0,SummaryIndex)/6;page=ViewPage.Battle;Invalidate();return;}
    if(hit==75){OpenDex("M",enemyMove);return;}
    if(hit==48){OpenDex("M",(int)ViewedMember[12+detail*2]);return;}
    if(hit==44){Extras();return;}
    if(hit==28){BrowseRecords();return;}
    if(hit>=90&&hit<95&&page==ViewPage.Map){
     roaming=roamers[hit-90];selectedRoamer=(int)roaming[0];Invalidate();return;
    }
    if(hit==43){selectedRoamer=0;page=ViewPage.Map;Invalidate();return;}
    if(hit==41||hit==42){StepPanelPage(hit==41?-1:1);return;}
    scroll=0;
    if(hit==15||hit==16||hit>=20&&hit<30){
     NavigatePanel(hit);return;
    }
    if(hit>=30){hit-=30;page=ViewPage.Home;statsOpen=false;}
    if(hit==7){
     bagPage=0;FilterBag(0);bagOpen=true;
    }
    else if(hit==9){statsOpen=!statsOpen;detail=-1;}
    else if(hit==14)statsOpen=false;
    else if(hit>=10)detail=detail==hit-10?-1:hit-10;
    else{pick=hit;detail=-1;bagOpen=false;}
    Invalidate();
   };
  }
  static readonly ViewPage[] menuPages={ViewPage.Profile,ViewPage.Home,ViewPage.Defense,ViewPage.Coverage,ViewPage.Party,ViewPage.Home,ViewPage.History,ViewPage.Seen,ViewPage.Home,ViewPage.Battle};
  void NavigatePanel(int hit,bool preserve=false){
   var next=hit==15&&page==ViewPage.Menu?ViewPage.Home:hit==15||hit==16?ViewPage.Menu:menuPages[hit-20];
   if(preserve&&next==page&&!bagOpen&&!statsOpen)return;
   scroll=0;
   if(hit==29)fieldPage=0;
   detail=-1;bagOpen=false;statsOpen=hit==21;
   page=next;
   if(page==ViewPage.Coverage){expandedRows=false;coverageList=ds;coverageGroup=0;CurrentCoverage();}
   Invalidate();
  }
  string CatchCaption(){return showCatchRate?BallPercent(catchState,catchState[11]>0?5:4).ToString("0.00")+"% ›":UI.T("捕获率 ›","Catch ›");}
  int Hit(int x,int y){
   var pos=BodyPoint(x,y);return HitBody(pos.X,pos.Y);
  }
  int HitBody(int x,int y){
   if(y<33){
    if(x>=Width-26)return 8;
    if(x<0)return -1;
    if(x>=Width-57)return ViewedMember!=null?15:44;
    if(x>=198&&pinnedFoe!=null)return 6;
    if(x>=198&&FoeColumns>1){
     int col=Math.Min(FoeColumns-1,(x-198)/Math.Max(1,(Width-256)/FoeColumns));
     return slots[6+col]==null?-1:col==0?6:col==1?49:57;
    }
    int n=x<198?x/33:6;
    return slots[n]!=null?n:-1;
   }
   if(HidePartyBody||ViewedMember==null)return y>=135&&y<167?45:-1;
   if(page==ViewPage.Coverage)return CoverageHit(x,y);
   if(page==ViewPage.Menu){
    int column=x<Width/2?0:1;
    if(y>=198)return HasRoamers&&column==0?43:44;
    if(y>=102&&y<134&&column==1)return 45;
    return y>=38?20+((y-38)/32)*2+column:15;
   }
   if(page==ViewPage.History||page==ViewPage.Seen){
    if(y>=201)return x<Width/2?(scroll>0?41:-1):(scroll+6<HistoryRows().Count?42:-1);
    int row=(y-63)/22;
    return y>=63&&HistoryLink(row)>0?150+row:-1;
   }
   if(page==ViewPage.Party&&y>=61&&y<229){
    int slot=(y-61)/28;
    if(slots[slot]!=null)return 30+slot;
   }
   if(page==ViewPage.Catch){
    if(y>=55&&y<77&&x>=Width-142&&x<Width-4)return 71+(x-Width+142)/46;
    return y<55&&x>=Width-60?74:-1;
   }
   if(page==ViewPage.Battle&&fieldPage>0&&y>=66&&y<204){
    int move;
    return fieldMoves.TryGetValue((fieldPage-1)*6+(y-66)/23,out move)?1000+move:-1;
   }
   if(page==ViewPage.Battle&&weatherCaption!=null&&x>=Width-132&&y>=33&&y<65)return 76;
   if(page==ViewPage.Profile&&x>=Width-106&&x<Width-6&&y>=83&&y<107)return 50;
   if(page==ViewPage.Map&&generation==4){
    if(selectedRoamer!=0)return 43;
    if(y>=62&&y<62+30*roamers.Count)return 90+(y-62)/30;
    return y<62?16:-1;
   }
   if(page!=ViewPage.Home)return 16;
   if(bagOpen){
    if(y>=37&&y<60&&x>=6&&x<Width-6)return 80+(x-6)*4/(Width-12);
    if(y>=197&&y<225){
     if(x<72&&bagPage>0)return 84;
     if(x>=122&&x<194&&(bagPage+1)*6<bagRows.Count)return 85;
     if(x>=Width-64)return 86;
    }
    return -1;
   }
   if(pick<6&&x>=61&&x<Width-(ds?142:122)&&y>=(ds?51:65)&&y<(ds?65:81)&&ViewedMember.Length>=32)return 50;
   if(ds&&x>=Width-142&&x<Width-122&&y>=35&&y<71)return y<53?52:53;
   if(x<61&&y<110)return y>=81?22:20;
   if(x>=61&&x<Width-122&&y>=35&&y<52)return 46;
   if(x>=61&&x<Width-122&&y>=92&&y<110)return 47;
   if(detail>=0&&!statsOpen&&y>=MovesY&&y<Footer){
    if(HasTargetRows((int)ViewedMember[12+2*detail])){
     if(y<TargetRowsY)return x<Width-48?48:10+detail;
     int count=TargetCount,row=(y-TargetRowsY)/TargetRowHeight(count);
     if(row>=count)return -1;
     int slot=TargetSlot(row);
     return ViewedTarget(slot)==null?-1:TargetRowHit+slot;
    }
    if(x<Width-65)return 48;
   }
   if(y>=134&&y<MovesY&&x<Width-148&&!statsOpen)return 51;
   if(StageView&&y>=Footer&&catchState!=null&&x>=Width-152&&x<Width-82)return 70;
   if(y>=Footer&&battleStat==6&&FieldSummary!=null&&x<(catchState==null?Width-82:Width-152))return 77;
   if(y>=Footer&&DamageView&&enemyMove>0&&x<(catchState==null?Width-82:Width-152))return 75;
   if(StageView&&y>=Footer)return 29;
   if(StageView&&x>=Width-122&&x<Width-82&&y>=50&&y<120)return 60+(y-50)/14;
   if(y>=Footer&&RouteView)return 56;
   if(y>=Footer&&StepView)return x>=Width-58?55:54;
   if(y>=Footer)return 24;
   if(x>=Width-122&&y<134)return hideValues&&pick>=6?-1:9;
   if(TrainerStrip&&y>=111&&y<134&&x>=6&&x<Math.Min(Width-122,56+16*trainerTeams[opposingTrainer].Count))return 78;
   if(y>=111&&y<134&&showBag&&bag!=null&&bag[2]>0&&pick<6)return 7;
   if(y>=MovesY&&y<Footer){
    if(statsOpen)return 14;
    int i=(y-MovesY)/16;
    if(detail>=0)return detail+10;
    if(ViewedMember[12+2*i]>0)return 10+i;
   }
   return -1;
  }
  protected override void Dispose(bool disposing){
   if(disposing){CloseLeadViewer();foreach(var image in repelIcons)if(image!=null)image.Dispose();footerTimer.Dispose();portraitTimer.Dispose();tip.Dispose();foreach(var v in sprites.Values)v.Dispose();foreach(var b in badges)if(b!=null)b.Dispose();foreach(var ball in trainerBalls)if(ball!=null)ball.Dispose();foreach(var icon in conditions)if(icon!=null)icon.Dispose();foreach(var icon in emptyTypes)if(icon!=null)icon.Dispose();foreach(var icon in typeIcons)if(icon!=null)icon.Dispose();fonts.Dispose();}
   base.Dispose(disposing);
  }
  public void UpdateTeam(string[] data,uint? trainer=null){
   if(HasPwt)ReadPwt(data==null||data.Length<10?null:Array.Find(data,line=>line!=null&&line.StartsWith("pwt ")));
   if(data==null||data.Length<10){ReadCounters(null);ReadRepel(null);return;}
   uint id;
   if(trainer.HasValue)SwitchLog(trainer.Value.ToString("X8"));
   else if(uint.TryParse(data[1],out id))SwitchLog(id.ToString("X8"));
   else if(generation>=6)SwitchLog(null); // Never append unidentified teams to the previous trainer's log.
   if(hoenn||kanto||records4||generation>=5||CubeStats)ReadCounters(Array.Find(data,line=>line.StartsWith("stats ")));
   ReadRepel(Array.Find(data,line=>line.StartsWith("repel ")));
   var loc=Array.Find(data,line=>line.StartsWith("map "));
   string location=Array.Find(data,r=>r.StartsWith("location "));
   string roamLine=Array.Find(data,r=>r.StartsWith("roam "));
   var fight=Array.Find(data,line=>line.StartsWith("battle "));
   var inventory=Array.Find(data,line=>line.StartsWith("balls "));
   var stones=Array.Find(data,line=>line.StartsWith("stones "));
   if(!(hoenn||kanto||generation==4||generation==5)||stones==null||!int.TryParse(stones.Substring(7),out stoneMask)||stoneMask<0||stoneMask>(ds?511:63))stoneMask=0;
   var pair=Array.Find(data,line=>line.StartsWith("double "));
   var triple=generation==5?Array.Find(data,line=>line.StartsWith("triple ")):null;
   var layout=Array.Find(data,line=>line.StartsWith("layout "));
   var wins=Array.Find(data,line=>line.StartsWith("trainers "));
   var namesLine=Array.Find(data,line=>line.StartsWith("names "));
   var attack=Array.Find(data,line=>line.StartsWith("attack "));
   ReadAttack(attack);
   if(hoenn||kanto){
    string keys=Array.Find(data,line=>line.StartsWith("pal-keys "));
    if(keys==null||!int.TryParse(keys.Substring(9),out palKeys))palKeys=0;
    if(palKeys!=0)lastInput=Environment.TickCount;
    ReadGbaHistory(data[0],Array.Find(data,line=>line.StartsWith("pal-history ")));
   }
   var fieldStatus=Array.Find(data,line=>line.StartsWith(generation==4?"field4 ":generation==5?"field5 ":"field-status "));
   var sideStatus=Array.Find(data,line=>line.StartsWith("side-status "));
   var effects=Array.Find(data,line=>line.StartsWith("volatile "));
   var delayed=Array.Find(data,line=>line.StartsWith("delayed "));
   string activePrefix="active"+generation+" ";
   var battlers=generation>=3&&generation<=5?Array.FindAll(data,line=>line.StartsWith(activePrefix)):new string[0];
   var trainerParty=Array.Find(data,line=>line.StartsWith("trainer-party "));
   var contents=Array.Find(data,line=>line.StartsWith("bag "));
   var genderLine=Array.Find(data,line=>line.StartsWith("genders "));
   var rivalLine=Array.Find(data,line=>line.StartsWith("rival-name "));
   var resultLine=Array.Find(data,line=>line.StartsWith("battle-result "));
   bool tripleLayout=generation==5&&Array.IndexOf(data,"formation5 triple")>=0;
   ordinaryDouble=generation==5&&Array.IndexOf(data,"formation5 double")>=0;
   int tile=ReadPlayerTile(Array.Find(data,line=>line.StartsWith("player-tile ")));
   string key=tile+"|"+(tripleLayout?"triple":ordinaryDouble?"double":"")+String.Join("|",battlers)+resultLine+genderLine+rivalLine+contents+delayed+effects+sideStatus+fieldStatus+attack+String.Join("|",data,2,8)+loc+pair+triple+layout+wins+fight+inventory+namesLine+roamLine+stones+location+trainerParty+Array.Find(data,line=>line.StartsWith("foe-slots "));
   ordinaryTriple=tripleLayout;
   if(last==key){AdvanceExtensions(data[0],Environment.TickCount);return;}
   ReadField(fieldStatus,sideStatus,effects,delayed);
   var words=namesLine==null?new string[0]:namesLine.Split(' ');
   for(int i=0;i<6;i++)nicknames[i]=words.Length==7?DecodeName(words[i+1]):"";
   if(hoenn||kanto){
    bool flagsChanged=lastFlags!=wins||lastLayout!=layout||tile!=playerTile;
    playerTile=tile;
    SetRoute(layout,wins);
    rivalName=rivalLine==null?"":DecodeName(rivalLine.Substring(11));
    byte resultCode;
    extensionOutcome=resultLine!=null&&byte.TryParse(resultLine.Substring(14),out resultCode)?resultCode:-1;
    extensionBag=contents;extensionBalls=inventory;
    flagsChanged|=ReadFallenSlots(trainerParty);
    if(flagsChanged&&refreshTrainerView!=null)refreshTrainerView();
   }
   else if(ds&&HasRoamers)NdsLocation(location);
   if(generation>=4&&HasRoamers)ReadRoamers(roamLine);
   mapInfo=null;
   if(loc!=null){
    long[] map;
    if(Numbers(loc.Substring(4).Split(' '),out map)&&map.Length==8)mapInfo=Array.ConvertAll(map,v=>(int)v);
   }
   var foeOrder=Array.Find(data,line=>line.StartsWith("foe-slots "));
   int leftNo,rightNo;
   var orderFields=(foeOrder??"").Split(' ');
   enemyLeft=orderFields.Length==3&&int.TryParse(orderFields[1],out leftNo)&&leftNo>=0&&leftNo<6?leftNo+1:1;
   enemyRight=orderFields.Length==3&&int.TryParse(orderFields[2],out rightNo)&&rightNo>=0&&rightNo<6?rightNo+1:2;
   var flags=data[9].Split(' ');
   long[] dataFlags;
   if(!Numbers(flags,out dataFlags)||flags.Length<2||dataFlags[0]<-1||dataFlags[0]>5)return;
   int active=(int)dataFlags[0];
   mask=(int)dataFlags[1];
   bag=flags.Length>=3&&dataFlags[2]>=0&&dataFlags[2]<=100&&flags.Length==3+3*dataFlags[2]?dataFlags:null;
   if(bag==null||bag[2]==0)bagOpen=false;
   else if(bagOpen)FilterBag(bagFilter);
   liveBattlers.Clear();
   partyGenders=genderLine==null?new string[0]:genderLine.Split();
   var previousFoe=slots[6];
   var previousRight=slots[7];
   var previousThird=slots[8];
   bool wasOnField=pick==lead||pick==partner||pick==thirdPartner;
   var extra=pair==null?new string[0]:pair.Split(new[]{' '},3);
   if(extra.Length!=3||!int.TryParse(extra[1],out partner)||partner<0||partner>=6||partner==active)partner=-1;
   var lastPair=triple==null?new string[0]:triple.Split(new[]{' '},3);
   bool multiTriple=extra.Length==3&&extra[1]=="-1"&&lastPair.Length==3&&lastPair[1]=="-1";
   if((partner<0&&!tripleLayout)||lastPair.Length!=3||!int.TryParse(lastPair[1],out thirdPartner)||thirdPartner<0||thirdPartner>=6||thirdPartner==partner||thirdPartner==active)thirdPartner=-1;
   for(int i=0;i<slots.Length;i++){
    var parts=(i<7?data[2+i]:i==8?(thirdPartner>=0||multiTriple||tripleLayout&&lastPair.Length==3?lastPair[2]:"-"):extra.Length==3?extra[2]:"-").Split(' ');slots[i]=null;
    long[] a;
    if(parts.Length<20||!Numbers(parts,out a))continue;
    if(a[0]<=0||a[0]>stats.Length||stats[a[0]-1]=="0"||a[4]<=0||a[10]>a[4]||a[1]<0||
       a[2]<1||a[2]>100||a[11]<0||a[11]>(ds?abilities.Length:1))continue;
    long[] observation=a;
    if(generation==3?a.Length==40:a.Length==41)foreach(string row in battlers){
     long[] live;
     if(Numbers(row.Substring(8).Split(),out live)&&(live.Length==5||(generation==3&&(live.Length==6||ValidTransform3(live)))||
        (generation==5&&ValidBattle5(live)&&live[5]>=0&&live[5]<=164&&live[6]>=0&&live[6]<=638&&live[7]>=0&&live[7]<32&&live[8]>=0&&live[8]<=11)||
        (generation==4&&live.Length==17&&live[16]>=0&&live[16]<=11&&live[5]>0&&live[5]<=493&&live[6]>=0&&live[6]<=123))&&live[0]==i&&live[1]==a[1]&&
        live[2]>=0&&live[2]<17&&live[3]>=0&&live[3]<17&&(generation==4||generation==5&&live.Length>=9?live[4]>0&&live[4]<=10000:live[4]==0)){
      if(generation==4&&live.Length==17){
       observation=(long[])a.Clone();
       Array.Copy(live,6,observation,11,9);
       observation[40]=live[15];
      }
      if(generation==5&&live.Length>=9){
       // Do not persist temporary ability, held item or form changes.
       a=(long[])observation.Clone();
       a[11]=live[5];a[20]=live[6];a[40]=live[7];
       if(live.Length==22){
        Array.Copy(live,9,a,5,5);
        Array.Copy(live,14,a,12,8);
       }
      }
      if(generation==3&&live.Length==20){
       a=(long[])observation.Clone();
       Array.Copy(live,7,a,5,5);
       Array.Copy(live,12,a,12,8);
      }
      liveBattlers[a]=live;
      break;
     }
    }
    slots[i]=a;
    if(generation==5&&i>=6&&Array.IndexOf(battlers,"active5 "+i+" "+a[1])>=0)continue;
    Observe(observation,i>=6);
   }
   if(!CanFocusFoe||focusedFoe>=6&&slots[focusedFoe]==null)focusedFoe=-1;
   if(gameGroup=="CPU"&&!firstFightComplete&&slots[0]!=null){
    if((active>=0||partner>=0||thirdPartner>=0)&&FirstFoe>=0)firstFightStarted=true;
    else if(firstFightStarted&&active<0&&FirstFoe<0)firstFightComplete=true;
   }
   if(pinnedFoe==null){
    int primary=active>=0||!(tripleLayout||ordinaryDouble)?active:partner>=0?partner:thirdPartner;
    bool lostPosition=(tripleLayout||ordinaryDouble)&&wasOnField&&pick<6&&pick!=active&&pick!=partner&&pick!=thirdPartner;
    if(!(lockEnemy&&pick>=6&&ViewedMember!=null)&&(active!=lead||lostPosition)&&primary>=0&&primary<6&&slots[primary]!=null){pick=primary;detail=-1;}
    if(followEnemy&&slots[6]!=null&&(previousFoe==null||previousFoe[1]!=slots[6][1])){pick=6;detail=-1;statsOpen=false;bagOpen=false;page=ViewPage.Home;}
    else if(followEnemy&&slots[7]!=null&&(previousRight==null||previousRight[1]!=slots[7][1])){pick=7;detail=-1;statsOpen=bagOpen=false;page=ViewPage.Home;}
    else if(followEnemy&&slots[8]!=null&&(previousThird==null||previousThird[1]!=slots[8][1])){pick=8;detail=-1;statsOpen=bagOpen=false;page=ViewPage.Home;}
    if(pick>=6&&ViewedMember==null){pick=slots[6]!=null?6:slots[7]!=null?7:8;detail=-1;}
   }
   if(hoenn||kanto){
    ReadCatch(fight,inventory);
    if(page==ViewPage.Catch&&catchState==null)page=ViewPage.Home;
   }
   if(active!=lead||!StageView)battleStat=-1;
   lead=active;last=key;
   if(showLeadViewer)RefreshLeadViewer();
   AdvanceExtensions(data[0],Environment.TickCount);
   UpdateExtensions();
   if(refreshChart!=null)refreshChart();
   if(ViewedMember==null){pick=Math.Max(0,Array.FindIndex(slots,v=>v!=null));detail=-1;}
   SyncCoverage(false);
   Invalidate();
  }
  static bool Numbers(string[] fields,out long[] values){
   values=new long[fields.Length];
   for(int i=0;i<fields.Length;i++)if(!long.TryParse(fields[i],out values[i]))return false;
   return true;
  }
  void Sprite(Graphics g,int id,int x,int y,int size,bool shiny=false,long[] member=null,int variant=0){
   if(member!=null&&id==member[0])id=BattleSpecies(member);
   int key=variant!=0?variant:FormKey(member);
   string file;
   if(id==410&&iconSet==0&&gbaDeoxysName.Length>0)key=GbaDeoxysIcon;
   if(formImages.TryGetValue(key,out file)){
    Image portrait;
    if(!sprites.TryGetValue(-key,out portrait))sprites[-key]=portrait=Image.FromFile(Asset(file));
    g.DrawImage(portrait,x,y,size,size);
    return;
   }
   if(iconSet==7&&DrawPal(g,id,x,y,size,member))return;
   if(iconSet!=0&&iconSet!=7&&DrawPortrait(g,id,x,y,size,shiny))return;
   StaticIcon(g,id,x,y,size);
  }
  void StaticIcon(Graphics g,int id,int x,int y,int size){
   Image icon;
   if(!sprites.TryGetValue(id,out icon)){
    int local=ds?icons[id]:id;
    string path=Asset(local>0?local+".gif":@"nds\"+id+".png");
    if(!File.Exists(path)){
     using(var brush=new SolidBrush(Color.White))g.DrawString(id.ToString(),Font,brush,x+4,y+8);
     return;
    }
    sprites[id]=icon=Image.FromFile(path);
   }
   g.DrawImage(icon,x,y,size,size);
  }
  internal string Item(long id){return id<=0?"—":id<items.Length?items[id]:"#"+id;}
  protected override void OnPaint(PaintEventArgs e){
   if(customScreen==null){
    drawingPartyTheme=PreparePartyTheme();
    try{
     if(drawingPartyTheme)e.Graphics.Clear(PanelColor("111113"));
     else if(blackBoxes)e.Graphics.Clear(Color.Black);
     DrawTracker(e);
    }finally{drawingPartyTheme=false;}
   }
   else e.Graphics.Clear(BackColor);
   if(running.Count!=0)ExtensionRedraw(e.Graphics);
  }
  void DrawTracker(PaintEventArgs e){
   var g=e.Graphics;
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
   g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
   g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
   using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var rule=new Pen(PanelColor("97979C"))){
    Action<int,int,int,int,string> box=(x,y,width,h,c)=>{using(var b=new SolidBrush(blackBoxes&&!drawingPartyTheme&&(c=="212123"||c=="lowerBox"||c=="111113")?Color.Black:PanelColor(c)))g.FillRectangle(b,x,y,width,h);};
    Rectangle bodyFrame=Rectangle.Empty;
    Action<string,int,int,string> label=(s,x,y,c)=>{
     using(var b=new SolidBrush(PanelColor(c))){
      bool shadow=(drawingPartyTheme||(themeShadow&&!blackBoxes))&&b.Color.GetBrightness()>.55;
      if(bodyFrame.IsEmpty){
       if(shadow)g.DrawString(s,font,Brushes.Black,x+1,y+1,StringFormat.GenericTypographic);
       g.DrawString(s,font,b,x,y,StringFormat.GenericTypographic);return;
      }
      var state=g.Save();
      g.ResetTransform();
      int tx=bodyFrame.X+(int)Math.Round(x*bodyFrame.Width/(double)Width);
      int ty=bodyFrame.Y+(int)Math.Round((y-33)*bodyFrame.Height/(double)(Footer-33));
      if(shadow)g.DrawString(s,font,Brushes.Black,tx+1,ty+1,StringFormat.GenericTypographic);
      g.DrawString(s,font,b,tx,ty,StringFormat.GenericTypographic);
      g.Restore(state);
     }
    };
    const string white="FFFFFF",dim="B9B9C0",green="7CF65A",gold="FFE464",red="FF6161";
    int w=Width,split=w-122;
    for(int i=0;i<6;i++){
     box(i*33,0,32,32,pick==i?"41414A":"232326");
     if(slots[i]!=null)Sprite(g,(int)slots[i][0],i*33,0,32,IsShiny(slots[i]),slots[i]);
    }
    if(pinnedFoe!=null){
     box(198,0,w-256,32,pick>=6?"613B44":"232326");
     label(UI.T("已锁定","Locked"),198+(w-256-40)/2,10,gold);
    }else if(FoeColumns>1){
     int enemies=FoeColumns,half=(w-256)/enemies;
     for(int i=0;i<enemies;i++){
      int left=198+i*half;
      box(left,0,half-1,32,pick==6+i?"613B44":"232326");
      var foe=slots[6+i];
      if(foe==null)continue;
      int size=Math.Min(32,half-1);
      Sprite(g,(int)foe[0],left+(half-size)/2,(32-size)/2,size,IsShiny(foe),foe);
      if(IsShiny(foe))label("★",left,0,gold);
      if(pick<6&&focusedFoe==6+i)box(left,30,half-1,2,gold);
     }
    }else{
    box(198,0,w-256,32,pick>=6?"613B44":"232326");
    if(slots[6]==null&&showRepel&&repelSteps>0){
     int span=w-256;
     int tier=!ds?0:repelDuration==250?3:repelDuration==200?2:1;
     bool icon=span>=58;
     if(icon&&repelIcons[tier]==null){
      string file=Asset("repel/"+new[]{"gba","repel","superrepel","maxrepel"}[tier]+".png");
      if(File.Exists(file))repelIcons[tier]=Image.FromFile(file);
     }
     icon=icon&&repelIcons[tier]!=null;
     string text=icon?repelSteps+UI.T(" 步"," steps"):UI.T("喷雾 ","Repel ")+repelSteps;
     int size=(int)Math.Ceiling(g.MeasureString(text,font,1000,StringFormat.GenericTypographic).Width);
     if(size>span-(icon?24:4)){text=repelSteps.ToString();size=(int)g.MeasureString(text,font).Width;}
     string ink=repelSteps*4<=repelDuration?red:repelSteps*2<=repelDuration?gold:green;
     int startX=198+(span-size-(icon?20:0))/2;
     if(icon)g.DrawImageUnscaled(repelIcons[tier],startX+2,ds?1:5);
     label(text,startX+(icon?20:0),6,white);
     box(203,24,span-10,3,"41414A");
     box(203,24,Math.Max(1,(span-10)*repelSteps/repelDuration),3,ink);
    }else label(IsShiny(slots[6])?UI.T("异色","★"):UI.T("对手","Foe"),198+(w-256-24)/2,10,slots[6]==null?"858998":IsShiny(slots[6])?gold:"FF9393");
    }
    box(w-57,0,29,32,page==ViewPage.Menu||hover==15?"41414A":"232326");
    for(int i=0;i<3;i++)box(w-50,10+5*i,14,2,white);
    label("×",w-21,10,dim);
    var a=ViewedMember;
    if(a==null||HidePartyBody){
     if(HidePartyBody)label(UI.T("首战结束后显示我方数据","Party stats after first battle"),w/2-(UI.English?96:66),100,dim);
     else label(UI.T("等待队伍数据","Waiting for party"),w/2-50,100,dim);
     box(8,135,w-16,32,hover==45?"41414A":"26262B");label(UI.T("查询图鉴","Look up"),w/2-26,145,gold);return;}
    var meta=MemberData(a);
    int nature=a.Length>22&&a[22]>=0&&a[22]<25?(int)a[22]:(int)(a[1]%25);
    if(page==ViewPage.Catch&&catchState!=null){DrawCatch(label,box,w);return;}
    if(page==ViewPage.Coverage&&coverageList){DrawCoverage(g,label,box);return;}
    if(page==ViewPage.Map){DrawMap(label,w);return;}
    if(page==ViewPage.Menu){
     if(HasRoamers){
      box(6,198,w/2-12,28,hover==43?"41414A":"26262B");label(MapTitle,15,205,gold);
     }
     int more=HasRoamers?w/2+6:6;
     box(more,198,w-more-6,28,hover==44?"41414A":"26262B");
     label(UI.T("记录与设置","Logs and settings"),more+9,205,gold);
     for(int i=0;i<pages.Length;i++){
      int x=6+i%2*(w/2),y=38+i/2*32;
      box(x,y,w/2-12,29,hover==(i==5?45:20+i)?"41414A":"26262B");
      label(i==5?UI.T("查询图鉴","Look up"):pages[i],x+9,y+10,i==5?gold:white);
      label(">",x+w/2-25,y+10,gold);
     }
     return;
    }
    if(page==ViewPage.History||page==ViewPage.Seen){
     bool movesPage=page==ViewPage.History;
     var entries=HistoryRows();
     scroll=Math.Min(scroll,Math.Max(0,entries.Count-1)/6*6);
     label((movesPage?species[meta[0]-1]+"   "+pages[6]:pages[7])+"    "+entries.Count,10,42,gold);
     for(int i=0;i<6&&i+scroll<entries.Count;i++){
      var entry=entries[entries.Count-1-scroll-i];
      int y=66+i*22;
      if(hover==150+i)box(6,y-3,w-12,21,"34343A");
      label(entry.text,10,y,white);
      if(movesPage){
       bool current=KnowsMove(a,entry.id);
       label(current?UI.T("当前","Current"):UI.T("已替换","Replaced"),w-85,y,current?green:dim);
      }
      label("›",w-20,y,gold);
     }
     if(entries.Count==0)label(UI.T("暂无记录","No records yet"),10,68,dim);
     label(UI.T("< 上一页","< Previous"),10,210,scroll==0?dim:white);
     label(UI.T("下一页 >","Next >"),w-76,210,scroll+6>=entries.Count?dim:white);return;
    }
    if(page==ViewPage.Battle){
     if(weatherCaption!=null){
      int lastPage=1+Math.Max(0,fieldEffects.Count-1)/6;
      label(FieldAction(),w-110,42,gold);
      if(fieldPage>0){
       label(weatherCaption,10,42,gold);
       if(fieldEffects.Count==0)label(UI.T("暂无临时状态","No temporary effects"),10,77,dim);
       int start=(fieldPage-1)*6;
       for(int j=start;j<Math.Min(start+6,fieldEffects.Count);j++){
        int y=69+(j-start)*23;
        bool clickable=fieldMoves.ContainsKey(j);
        using(var format=new StringFormat(StringFormat.GenericTypographic))
        using(var brush=new SolidBrush(PanelColor(clickable?gold:white))){
         format.FormatFlags|=StringFormatFlags.NoWrap;
         format.Trimming=StringTrimming.EllipsisCharacter;
         g.DrawString(fieldEffects[j],font,brush,new RectangleF(10,y,w-38,22),format);
        }
        if(clickable)label("›",w-23,y,gold);
       }
       if(lastPage>1)label(fieldPage+" / "+lastPage,w-65,214,dim);
       return;
      }
     }
     label(pages[9],10,42,gold);
     int own=FirstAlly;
     for(int side=0;side<2;side++){
      var mon=ViewedTarget(side==0?(pick<6&&HasStages(ViewedMember)?pick:own):(pick>=6?pick:6));int col=10+side*w/2;
      if(mon==null){label("—",col,70,dim);continue;}
      int dex=int.Parse(stats[mon[0]-1].Split()[0]);
      label(species[dex-1]+" Lv."+mon[2],col,68,IsShiny(mon)?gold:white);
      if(IsShiny(mon))label(UI.T("异色","Shiny"),col+w/2-50,88,gold);
      label("HP "+mon[10]+"/"+mon[4],col,88,green);
      for(int i=0;i<4;i++){
       int m=(int)mon[12+2*i];if(m<=0||m>=moves.Length||m>info.Length)continue;
       int type=MoveType(m,mon);
       label(moves[m]+" "+(side==1&&!actualPP?info[m-1].Split()[2]:mon[13+2*i].ToString()),col,115+i*25,type>=0&&type<colors.Length?colors[type]:dim);
      }
     }
     return;
    }
    if(page!=ViewPage.Home){
     if(page==ViewPage.Coverage)label(UI.T("宝可梦 ›","Matchups ›"),9,41,gold);
     else label(page==ViewPage.Party?pages[4]:species[meta[0]-1]+"   "+pages[page==ViewPage.Profile?0:page==ViewPage.Defense?2:3],9,41,white);
     label(UI.T("返回","Back"),w-44,41,gold);
     if(page==ViewPage.Party){
      for(int i=0;i<6;i++){
       int top=61+i*28;var mon=slots[i];
       box(5,top,w-10,27,pick==i||hover==30+i?"34343A":"212123");
       if(mon==null)continue;
       var data=stats[mon[0]-1].Split();
       Sprite(g,(int)mon[0],8,top,26,IsShiny(mon),mon);
       label((IsShiny(mon)?"★ ":"")+DisplayName(i,int.Parse(data[0])),38,top+7,IsShiny(mon)?gold:white);
       label("Lv."+mon[2],w-157,top+7,dim);
       label(mon[10]+"/"+mon[4],w-107,top+7,white);
       int width=(int)(48*mon[10]/mon[4]);
       box(w-61,top+11,48,5,"111113");
       if(width>0)box(w-61,top+11,width,5,width<10?red:width<24?gold:green);
      }
     }else if(page==ViewPage.Profile){
      Sprite(g,(int)a[0],10,60,52,IsShiny(a),a);
      label("No."+meta[0].ToString("D3")+"   Lv."+a[2]+"   "+natures[nature],68,67,white);
      label("PID  "+a[1].ToString("X8"),68,88,dim);
      box(w-106,83,100,23,hover==50?"41414A":"29292F");
      label(UI.T("进化路线 ›","Evolution ›"),w-96,88,gold);
      int skill=ds?(int)a[11]:meta[4+a[11]];
      int bits=0;
      for(int i=0;i<6;i++){
       bits|=(int)((a[3]>>(5*i))&1)<<i;
      }
      string[] captions=UI.T("特性 携带道具 觉醒力量 种族值总和 努力值合计","Ability Item HiddenPower BST EVs").Split();
      string[] values={skill>0&&skill<=abilities.Length?abilities[skill-1]:"-",a.Length>20?Item(a[20]):"-",
       typeNames[1+bits*15/63]+"  "+HiddenStrength(a[3]),meta[1].ToString(),a.Length>=29?Effort(a)+" / 510":"-"};
      values[0]=EffectLabel(a,1,values[0]);values[1]=EffectLabel(a,2,values[1]);
      if(pick>=6&&hideValues){values[2]="—";values[4]="—";}
      bool friendship=HasFriendship(a);
      int step=friendship?20:22,topY=friendship?108:118;
      for(int i=0;i<5;i++){label(captions[i],12,topY+i*step,dim);label(values[i],110,topY+i*step,white);}
      if(friendship){
       bool evolves=UsesFriendship(meta[0],a);
       int cap=evolves?220:255;
       label(UI.T("亲密度","Friendship"),12,208,dim);
       label(a[30]+" / 255",110,208,white);
       string hint=FriendshipTime(meta[0]);
       if(evolves)label((a[30]>=cap?UI.T("达标","Ready"):"≥220")+" "+hint,181,208,a[30]>=cap?green:dim);
       int span=w-269;
       if(span>0){
        box(258,213,span,5,"111113");
        int fill=(int)(span*Math.Min(cap,a[30])/cap);
        if(fill>0)box(258,213,fill,5,a[30]>=cap?green:gold);
       }
      }
     }else{
      bool defense=page==ViewPage.Defense;
      var attacks=new int[customTypes.Count];customTypes.CopyTo(attacks);
      for(int i=0;i<(generation<6?17:18);i++){
       double factor=0;
       if(defense)factor=LiveMatchup(i,0,a,meta);
       else foreach(int attack in attacks)if(attack>=0)factor=Math.Max(factor,MoveMatchup(attack,manualCoverage?0:coverageAbility,0,i,i));
       int x=6+i%3*(w/3),y=65+i/3*24;
       box(x,y,w/3-8,22,"212123");
       label(typeNames[i],x+3,y+5,colors[i]);
       label(!defense&&Array.TrueForAll(attacks,v=>v<0)?"-":factor==0.25?"¼":factor==0.5?"½":factor+"x",x+w/3-46,y+5,
        factor==1?dim:(factor>1)==defense?red:green);
      }
      label(defense?(includeAbility?UI.T("计入常驻特性  ·  点击忽略","Passive abilities on · Click to ignore"):UI.T("仅看属性  ·  点击计入特性","Types only · Include abilities")):
       (!manualCoverage?UI.T("当前招式  ·  查看宝可梦打击面","Current moves · Matchups"):UI.T("自选攻击属性  ","Custom types  ")+customTypes.Count+UI.T(" 种  ·  修改"," · Edit")),9,212,gold);
     }
     return;
    }
    if(bagOpen){
     for(int i=0;i<4;i++){
      int x=6+(w-12)*i/4;
      box(x,37,(w-12)/4-2,23,bagFilter==i?"41414A":hover==80+i?"303036":"212123");
      label(BagTab(i),x+10,42,bagFilter==i?gold:white);
     }
     if(bagRows.Count==0)label(UI.T("暂无此类道具","No items in this category"),12,82,dim);
     for(int i=0;i<6&&bagPage*6+i<bagRows.Count;i++){
      int at=bagRows[bagPage*6+i],y=69+i*21;
      label(Item(bag[at]),12,y,white);
      label(BagEffect(at),w-148,y,green);
      label("× "+bag[at+1],w-60,y,white);
     }
     box(6,193,w-12,1,"41414A");
     label(UI.T("上一页","Prev"),12,203,bagPage>0?gold:dim);
     label((bagPage+1)+" / "+Math.Max(1,(bagRows.Count+5)/6),74,203,white);
     label(UI.T("下一页","Next"),132,203,(bagPage+1)*6<bagRows.Count?gold:dim);
     label(UI.T("返回","Back"),w-52,203,gold);
     return;
    }
    var badgeState=g.Save();
    if(BadgeView){
     var r=bodyFrame=BadgeBody(g);
     g.TranslateTransform(r.Left,r.Top);
     g.ScaleTransform(r.Width/(float)Width,r.Height/(float)(Footer-33));
     g.TranslateTransform(0,-33);
    }
    box(5,34,w-10,100,"212123");
    g.DrawRectangle(rule,5,34,w-11,100);
    g.DrawLine(rule,split,34,split,134);
    g.DrawLine(rule,5,110,split,110);
    Sprite(g,(int)a[0],9,34,48,IsShiny(a),a);
    DrawStatus(g,a,25,36);
    if(ds){
     bool favorite=bookmarks.Contains((int)a[0]);
     PixelIcon(g,gearIcon,split-14,39,hover==52?gold:drawingPartyTheme?white:"gear");
     PixelIcon(g,favorite?markedIcon:bookmarkIcon,split-14,56,favorite||hover==53?gold:dim);
    }
    string displayed=BattleSpecies(a)!=a[0]?"→ "+species[meta[0]-1]:DisplayName(pick,meta[0]);
    int gender=displayGender?MonGender(a):255;
    int nameSpace=split-(ds?82:67)-(gender==255?0:12);
    while(displayed.Length>1&&g.MeasureString(displayed,font,1000,StringFormat.GenericTypographic).Width>nameSpace)
     displayed=displayed.Substring(0,displayed.Length-(displayed.EndsWith("…")?2:1))+"…";
    label(displayed,63,38,IsShiny(a)?gold:white);
    if(gender!=255){
     int end=67+(int)Math.Ceiling(g.MeasureString(displayed,font,1000,StringFormat.GenericTypographic).Width);
     PixelIcon(g,gender==0?maleIcon:femaleIcon,end,41,white);
    }
    if(IsShiny(a))label("★",8,38,gold);
    label("HP "+a[10]+"/"+a[4],63,ds?66:52,a[10]*5<=a[4]?red:white);
    string levelText="Lv."+a[2]+"  "+natures[nature];
    label(levelText,63,ds?52:66,white);
    if((!(hoenn||kanto)||friendshipReadiness)&&HasFriendship(a)&&UsesFriendship(meta[0],a)){
     int left=69+(int)Math.Ceiling(g.MeasureString(levelText,font,1000,StringFormat.GenericTypographic).Width);
     int space=split-(ds?18:4)-left;
     int ready=FriendshipProgress(meta[0],(int)a[30]);
     string status=ready==100?UI.T("达标","Ready"):"♥";
     int caption=(int)Math.Ceiling(g.MeasureString(status,font,1000,StringFormat.GenericTypographic).Width);
     if(space>=caption){
      label(status,left,ds?52:66,ready==100?green:gold);
      left+=caption+3;
      space-=caption+3;
     }
     if(space>=10){
      box(left,ds?56:70,space,4,"41414A");
      if(ready>0)box(left,ds?56:70,Math.Max(1,space*ready/100),4,ready==100?green:gold);
     }
    }
    else if(pick<6){
     bool ready;
     string badge=EvolutionBadge(meta[0],a,out ready);
     if(badge!=""){
      int left=69+(int)Math.Ceiling(g.MeasureString(levelText,font,1000,StringFormat.GenericTypographic).Width);
      int space=split-(ds?18:4)-left;
      if(g.MeasureString(badge,font,1000,StringFormat.GenericTypographic).Width>space)badge="›";
      if(space>=8)label(badge,left,ds?52:66,ready?green:gold);
     }
    }
    if(pick<6&&(showExperience||hover==50)){
     long remaining;
     int progress=Experience(a,out remaining);
     if(progress>=0){
      int length=split-(ds?84:68);
      box(64,ds?64:79,length,2,"41414A");
      if(progress>0)box(64,ds?64:79,Math.Max(1,length*progress/100),2,"69C7FF");
     }
    }
    if(showItem&&a.Length>20)label(EffectLabel(a,2,Item(a[20])),63,80,(InactiveEffects(a)&2)!=0?dim:gold);
    int ability=ds?(int)a[11]:meta[4+a[11]];
    if(ability>0&&ability<=abilities.Length)label(EffectLabel(a,1,abilities[ability-1]),63,94,(InactiveEffects(a)&1)!=0?dim:gold);
    for(int i=0;i<(meta[2]==meta[3]?1:2);i++){
     int type=meta[2+i],y=81+14*i;
     if(DrawTypeIcon(g,type,19,y))continue;
     box(8,y,52,13,colors[type]);string name=typeNames[type];
     label(name,34-name.Length*(UI.English?3:6),y,"121212");
    }
    if(showBag&&bag!=null&&bag[2]>0&&pick<6){
     double heal=0;long count=0;
     for(int i=3;i<bag.Length;i+=3){
      long value=bag[i+2];if(value==0)continue;count+=bag[i+1];
      heal+=bag[i+1]*(value<0?-value*12.5:Math.Min(100.0,value*100.0/a[4]));
     }
     if(count==0)label(UI.T("状态药与 PP 回复","Status & PP items"),10,116,green);
     else label(UI.T("背包回复 ","Heals ")+(showHealHP?Math.Round(heal*a[4]/100)+" HP":(int)heal+"%")+" ("+count+")",10,116,green);
    }else if(TrainerStrip){
     int count=trainerTeams[opposingTrainer].Count;
     for(int i=0;i<count;i++)g.DrawImage(trainerBalls[Fallen(opposingTrainer,i)?1:0],9+16*i,115,14,14);
     label(UI.T("队伍 ›","Team ›"),11+16*count,116,hover==78?gold:white);
     if(showPid&&(a.Length<=21||a[21]==0)&&split>=16*count+108)
      label(a[1].ToString("X8"),split-54,116,dim);
    }else if(showPid)label("PID "+a[1].ToString("X8"),10,116,dim);
    if(a.Length>21&&a[21]>0)label((a[21]&15)>0?UI.T("宝可病毒","Pokérus"):UI.T("已痊愈","Cured"),split-54,116,(a[21]&15)>0?red:dim);
    var names=UI.English?"HP ATK DEF SPA SPD SPE BST".Split():"HP 攻击 防御 特攻 特防 速度 总和".Split();
    int up=nature/5,down=nature%5;
    int[] order={-1,0,1,3,4,2,-1},shifts={0,5,10,20,25,15};
    for(int i=0;i<7;i++){
     int y=36+14*i;
     string c=up==down?white:order[i]==up?green:order[i]==down?red:white;
     char[] marked;
     string mark=i<6&&marks.TryGetValue((int)a[0],out marked)&&marked[i]!=0?marked[i].ToString():"";
     bool selectedStat=i==padStat&&pick>=6&&Identity(a)==padOwner&&(generation==3?gbaPad:ndsPad);
     if(selectedStat&&PadHighlightVisible){
      box(split+1,y,38,14,"41414A");
      box(split+1,y,2,14,gold);
     }
     label(names[i],split+5,y,c);
     int stage=StageView&&i>=1&&i<=5?(int)a[31+i]-6:0;
     if(stage!=0&&!(selectedStat&&mark!="")){
      for(int j=0;j<Math.Min(3,Math.Abs(stage));j++){
       string tint=Math.Abs(stage)>j+3?(stage>0?green:red):white;
       int cx=split+34,cy=y+10-j*4;
       using(var pen=new Pen(PanelColor(tint))){
        g.DrawLines(pen,new[]{new Point(cx-3,cy),new Point(cx,cy-Math.Sign(stage)*2),new Point(cx+3,cy)});
       }
      }
     }else if(mark!="")label(mark,split+30,y,mark=="+"?green:mark=="−"?red:gold);
     string value=i==6?meta[1].ToString():a[4+i].ToString();
     label(value,alignRight?split+58-6*value.Length:split+40,y,natureNumbers?c:white);
     string iv=i==6?"IV":((a[3]>>shifts[i])&31).ToString();
     string ev=i==6?"EV":a.Length>=29?a[23+i].ToString():"-";
     if(hideValues&&pick>=6)continue;
     if(showIV)label(iv,alignRight?split+85-6*iv.Length:split+73,y,dim);
     if(showEV)label(ev,alignRight?split+110-6*ev.Length:split+98,y,gold);
    }
    if(statsOpen&&!(hideValues&&pick>=6)){
     label(UI.T("能力值","Stats"),9,137,white);
     label(UI.T("返回","Back"),w-49,137,green);
     int total=0;
     for(int i=0;i<6;i++){
      label(names[i],88+35*i,153,dim);
      label(((a[3]>>shifts[i])&31).ToString(),88+35*i,169,white);
      label(a.Length>=29?a[23+i].ToString():"-",88+35*i,185,gold);
      if(a.Length>=29)total+=(int)a[23+i];
     }
     label(UI.T("个体值","IVs"),9,169,white);
     label(UI.T("努力值","EVs"),9,185,gold);
     label(a.Length>=29?UI.T("努力值合计 ","EV total ")+total+" / 510":UI.T("未读取努力值","EVs unavailable"),9,201,dim);
     label("PID "+a[1].ToString("X8"),9,218,dim);
     return;
    }
    // Size each column once for the whole move list, including split target values.
    var moveRows=new string[4][];
    var listedPower=new string[4];
    var listedAccuracy=new string[4];
    int widestPower=0,widestAccuracy=0;
    for(int row=0;row<4;row++){
     int id=(int)a[12+2*row];
     if(id<1||id>info.Length||id>=moves.Length)continue;
     var fields=moveRows[row]=info[id-1].Split();
     listedPower[row]=MovePower(id,a,row,fields[1]);
     listedAccuracy[row]=MoveAccuracy(id,a,fields[3]);
     widestPower=Math.Max(widestPower,(int)Math.Ceiling(g.MeasureString(listedPower[row],font,1000,StringFormat.GenericTypographic).Width));
     widestAccuracy=Math.Max(widestAccuracy,(int)Math.Ceiling(g.MeasureString(listedAccuracy[row],font,1000,StringFormat.GenericTypographic).Width));
    }
    int accX=Math.Min(w-41,w-9-widestAccuracy);
    int powerX=Math.Min(w-92,accX-6-Math.Max(24,widestPower));
    int ppX=Math.Min(w-143,powerX-26);
    LearnHeader(LearnKey(a),(int)a[2]);
    label(learnedHeader,9,136,hover==51?gold:"heading");
    if(upcoming>0){
     int headerEnd=22+(int)Math.Ceiling(g.MeasureString(learnedHeader,font,Width,StringFormat.GenericTypographic).Width);
     label("("+upcoming+")",headerEnd,136,pick<6&&upcoming==a[2]+1?gold:dim);
    }
    var detailRows=detail>=0&&detail<4&&moveRows[detail]!=null?MoveTargets((int)a[12+2*detail],detail):null;
    bool targetDetail=detailRows!=null&&detailRows.Count>0;
    if(targetDetail){powerX=w-92;accX=w-41;ppX=w-145;}
    label(targetDetail?(showEffect?UI.T("倍率","Mult"):""):"PP",ppX,136,"heading");label(UI.T("威力","Pow"),powerX,136,"heading");label(UI.T("命中","Acc"),accX,136,"heading");
    rule.Color=PanelColor("lowerBorder");
    box(5,MovesY,w-10,64,"lowerBox");g.DrawRectangle(rule,5,MovesY,w-11,64);
    for(int i=0;i<4;i++){
     int m=(int)a[12+i*2],y=MovesY+2+16*i;
     if(m<1||m>info.Length||m>=moves.Length){if(detail==i)detail=-1;continue;}
     var move=moveRows[i];
     string powerText=listedPower[i];
     string accuracy=listedAccuracy[i];
     bool stab=SameTypeBonus(m,a);
     int type=MoveElement(m,a,move[0]);
     if(type<0)type=types.Length-1;
     string color=typeInk&&!drawingPartyTheme?colors[type]:"lowerText";
     if(detail==i){
      box(6,MovesY+1,w-12,63,"lowerBox");
      if(targetDetail){
       var targets=detailRows;
       string remaining=pick>=6&&!actualPP?move[2]:a[13+2*i].ToString();
       label(moves[m]+" ›",9,152,color);
       label(typeNames[type],w-222,152,stab?green:color);
       label("PP "+remaining,w-176,152,"lowerText");
       label(TripleRange(m),w-111,152,gold);
       label(UI.T("返回","Back"),w-41,152,green);
       int spacing=TargetRowHeight(targets.Count);
       for(int n=0;n<targets.Count;n++){
        var line=targets[n];
        int top=TargetRowsY+n*spacing;
        if(hover>=TargetRowHit&&hover==TargetRowHit+TargetSlot(n))box(6,top,w-12,spacing,"3F424E");
        label(line.position,9,top,dim);
        if(line.name!=null)label(line.name,52,top,"lowerText");
        if(line.notice!=null){label(line.notice,ppX,top,dim);continue;}
        if(line.effect!=null)label(line.effect,ppX,top,gold);
        label(line.power,powerX,top,stab?green:"lowerText");
        label(line.accuracy,accX,top,"lowerText");
       }
       break;
      }
      label(moves[m]+"  ›",9,157,color);label(typeNames[type]+(stab?UI.T(" · 本系"," · STAB"):""),w-110,157,stab?green:color);
      label("PP "+(pick>=6&&!actualPP?move[2]:a[13+2*i].ToString())+"    "+UI.T("基础 PP ","Base PP ")+move[2],9,176,"lowerText");
      label(TripleRange(m),w-100,176,gold);
      label(UI.T("威力 ","Power ")+powerText+"    "+UI.T("命中 ","Accuracy ")+accuracy,9,195,dim);
      label(UI.T("返回","Back"),w-49,195,green);break;
     }
     bool categories=showCategory||drawingPartyTheme;
     int category=categories&&!(m==237&&generation==3&&type==18)?DamageClass(m,type):0;
     if(category!=0)PixelIcon(g,category==1?physicalIcon:specialIcon,9,y+3,drawingPartyTheme?"lowerText":category==1?"physical":"special");
     int nameX=categories&&moveClasses.Length>0?20:9;
     if(drawingPartyTheme||moveIcons){
      bool colored=drawingPartyTheme||tintIcons;
      if(colored&&DrawTypeIcon(g,type,nameX,y+2))nameX+=35;
      else{
       string tag=typeNames[type];
       int width=Math.Max(28,tag.Length*12+4);
       box(nameX,y,width,13,colored?colors[type]:"lowerText");
       label(tag,nameX+width/2-tag.Length*6,y,colored?"121212":"lowerBox");
       nameX+=width+4;
      }
     }
     int limit=ppX-(showEffect?23+13*Math.Max(0,TargetCount-1):4);
     string moveName=moves[m];
     while(moveName.Length>1&&g.MeasureString(moveName,font,1000,StringFormat.GenericTypographic).Width>limit-nameX)
      moveName=moveName.Substring(0,moveName.Length-(moveName.EndsWith("…")?2:1))+"…";
     label(moveName,nameX,y,color);
     bool basePP=pick>=6&&!actualPP;
     label(basePP?move[2]:a[13+2*i].ToString(),ppX,y,!basePP&&a[13+2*i]==0?"FF9393":"lowerText");
     if(showEffect){
      int targets=TargetCount;
      for(int j=0;j<targets;j++){
       int target=TargetSlot(j);
       if(OutOfReach(m,target))label("—",ppX-20-13*(targets-1-j),y,dim);
       else if(target>=0)DrawEffect(label,m,target,ppX-20-13*(targets-1-j),y);
      }
     }
     label(powerText,powerX,y,stab?green:"lowerText");
     label(accuracy,accX,y,"lowerText");
    }
    g.Restore(badgeState);bodyFrame=Rectangle.Empty;
    if(StageView){
     int stat=ActiveBattleStat;
     if(battleStat==6&&FieldSummary!=null){
      using(var format=new StringFormat(StringFormat.GenericTypographic))
      using(var brush=new SolidBrush(PanelColor(gold))){
       format.FormatFlags|=StringFormatFlags.NoWrap;
       format.Trimming=StringTrimming.EllipsisCharacter;
       g.DrawString(FieldSummary,font,brush,new RectangleF(9,217,w-(catchState==null?94:164),21),format);
      }
     }else if(DamageView){
      int edge=catchState==null?w-84:w-153;
      string dmg="−"+damageTaken+" HP";
      int own=FirstAlly;
      var clip=g.Save();g.SetClip(new Rectangle(5,Footer,edge-79,22));
      label(enemyMove==0?UI.T("双打受伤","Team"):moves[enemyMove],8,217,white);
      g.Restore(clip);
      label(dmg,edge-73,217,slots[own]!=null&&damageTaken>=slots[own][10]?red:gold);
     }else if(stat>=0){
      label(StageHint(a,stat),9,217,a[32+stat]>6?green:red);
      label("×"+(a[32+stat]>=6?(a[32+stat]-4)/2.0:2.0/(8-a[32+stat])).ToString("0.##"),catchState==null?w/3:88,217,white);
     }else{
      label(StageHint(a,5),9,217,a[37]==6?dim:a[37]>6?green:red);
      label(StageHint(a,6),catchState==null?w/3:88,217,a[38]==6?dim:a[38]>6?green:red);
     }
     if(catchState!=null){
      string caption=CatchCaption();
      label(caption,w-145,217,gold);
     }
     label(UI.T("战斗详情 ›","Battle ›"),w-80,217,gold);
    }else if(RouteView){
     int routeX=w-(ds?120:166);
     var clip=g.Save();g.SetClip(new Rectangle(5,Footer,routeX-10,20));
     label(routes[currentRoute-1].title,8,217,gold);g.Restore(clip);
     label(routeSummary,routeX,217,white);
    }else if(StepView){
     label(UI.T("步数 ","Steps ")+Steps,8,217,stepGoal>0&&Steps>=stepGoal?gold:white);
     label(UI.T("目标 ","Goal ")+(stepGoal>0?stepGoal.ToString():"—"),Width/2-30,217,dim);
     label(Steps==0?UI.T("累计","Total"):UI.T("归零","Reset"),Width-53,217,gold);
    }
    if(!StageView&&!RouteView&&!StepView&&!BadgeView&&showIV&&!(hideValues&&pick>=6))label("IV  "+String.Join("  ",Array.ConvertAll(shifts,n=>((a[3]>>n)&31).ToString())),9,217,dim);
   }
  }
 }
}
