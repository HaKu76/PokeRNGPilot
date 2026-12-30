using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class Pilot {
 internal static string BattleRecordsPath{get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"records");}}
 internal static void MigrateBattleRecords(string legacy,string destination){
  string marker=Path.Combine(destination,".legacy-imported");
  if(File.Exists(marker)||!Directory.Exists(legacy))return;
  Directory.CreateDirectory(destination);
  foreach(string folder in Directory.GetDirectories(legacy)){
   string code=Path.GetFileName(folder);
   if(!System.Text.RegularExpressions.Regex.IsMatch(code,"^[a-zA-Z0-9]{4}$")||
      (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)continue;
   foreach(string source in Directory.GetFiles(folder,"*.tsv")){
    if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)continue;
    string target=Path.Combine(destination,code,Path.GetFileName(source));
    if(File.Exists(target))continue;
    Directory.CreateDirectory(Path.GetDirectoryName(target));
    string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
     File.Copy(source,temp);
     try{File.Move(temp,target);}
     catch(IOException){if(!File.Exists(target))throw;}
    }finally{if(File.Exists(temp))File.Delete(temp);}
   }
  }
  using(File.Open(marker,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)){}
 }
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
  team.encounterActions=form==staticTools?staticEncounterActions:null;
  if(field!=null&&!field.IsDisposed&&field.Steps==form)field.BindGbaLookup(team);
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
  team.encounterActions=null;team.Dock=DockStyle.Fill;trackerHost.Controls.Add(team);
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
  readonly byte[] genderRatios,moveClasses,moveFlags;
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
   if(GbaTracker&&move==237&&(type<0||type>=17))return 0;
   if(generation==3&&(move==237||move==311))return type<9?1:2;
   return moveClasses[move-1];
  }
  readonly bool ds;
  readonly int[] icons;
  readonly int generation;
  long[] bag;
  bool bagOpen,statsOpen;
  enum ViewPage { Home, Menu, Profile, Defense, Coverage, Party, History, Seen, Battle, Map, Catch, Extras }
  ViewPage page;
  bool hoenn,kanto;
  int partner=-1,thirdPartner=-1,enemyLeft=1,enemyRight=2;
  readonly int[] catchRates=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\gen3\rates.txt")),int.Parse);
  bool showCatchRate;
  uint[] catchState;
  double BallPercent(uint[] model,int id){
   return Math.Pow(Math.Min(1,BattleWindow.CatchThreshold(model,id,alreadyCaught,rateBase)/65536.0),4)*100;
  }
  int rateBase,hpAdjust,hpAnchor;
  bool alreadyCaught;
  int safariBalls=-1;
  long[] stock;
  void ClearCatch(){
   catchState=null;stock=null;safariBalls=-1;alreadyCaught=false;rateBase=0;hpAdjust=hpAnchor=0;
  }
  const string SafariPrefix="safari-balls ";
  void ReadCatch(string line,string inventory,long[] previousFoe,string safari){
   var old=catchState;
   int preview=hpAdjust,anchor=hpAnchor;
   ClearCatch();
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
   if(old!=null&&SameEncounter(previousFoe,slots[6])&&old[2]==values[2]&&old[3]==values[3]
      &&old[5]==values[5]&&old[8]==values[8]&&old[11]==values[11]){
    hpAdjust=preview;hpAnchor=anchor;
   }
   catchState=values;
   if(values[11]>0){
    int count;
    if(safari!=null&&int.TryParse(safari.Substring(SafariPrefix.Length),out count)&&count>=0&&count<=30)safariBalls=count;
    return;
   }
   long[] counts;
   if(inventory!=null&&Numbers(inventory.Substring(6).Split(' '),out counts)&&counts.Length==12&&Array.TrueForAll(counts,n=>n>=0&&n<=999))stock=counts;
  }
  const int CatchOneHp=240;
  // Keep an exact HP anchor. Converting 1 HP to a whole percent before
  // applying the next step throws away up to 1% of the target's maximum HP.
  int PreviewHp(){
   int max=(int)catchState[3];
   int start=hpAnchor==0?(int)catchState[2]:hpAnchor;
   int change=(int)Math.Round(max*hpAdjust/100.0,MidpointRounding.AwayFromZero);
   return Math.Max(1,Math.Min(max,start+change));
  }
  void AdjustCatchHp(int hit){
   if(hit==72){hpAdjust=hpAnchor=0;return;}
   if(hit==CatchOneHp){hpAnchor=1;hpAdjust=0;return;}
   hpAdjust+=(hit-72)*10;
   int hp=PreviewHp();
   if(hp==1||hp==catchState[3]){hpAnchor=hp;hpAdjust=0;}
  }
  uint[] CatchPreview(){
   var model=(uint[])catchState.Clone();
   model[2]=(uint)PreviewHp();
   return model;
  }
  static string CatchStatus(uint raw){
   return raw==128?UI.T("剧毒","TOX"):UI.T("正常|麻痹|睡眠|冰冻|灼伤|中毒","OK|PAR|SLP|FRZ|BRN|PSN").Split('|')[GbaStatus(raw)];
  }
  static string CatchButton(int hit){
   return hit==CatchOneHp?"1 HP":hit==71?"-10%":hit==73?"+10%":UI.T("实际","Live");
  }
  void DrawCatch(Graphics g,Font font,Action<string,int,int,string> text,Action<int,int,int,int,string> box,int w){
   var model=CatchPreview();
   int max=(int)model[3];
   Func<string,int> measure=value=>(int)Math.Ceiling(g.MeasureString(value,font,1000,StringFormat.GenericTypographic).Width);
   string white="FFFFFF",gold="FFE464",dim="B9B9C0";
   text(species[int.Parse(stats[model[1]-1].Split()[0])-1]+"  Lv."+model[4],8,38,gold);
   string turn=UI.T("回合 ","Turn ")+(model[8]+1);
   text(turn,w-95-measure(turn),38,dim);
   text(CatchStatus(model[5]),w-81,38,model[5]==0?dim:white);
   text(UI.T("返回","Back"),w-42,38,gold);
   bool live=model[2]==catchState[2];
   string hp=(live?"":UI.T("预估 ","Est. "))+"HP "+model[2]+"/"+max;
   int percentHp=(int)Math.Round(model[2]*100.0/max);
   string fraction=percentHp==0?"<1%":percentHp==100&&model[2]<max?">99%":percentHp+"%";
   text(hp,8,60,live?white:gold);
   if(measure(hp)+measure(fraction)+18<=w-160)text(fraction,w-166-measure(fraction),60,dim);
   for(int i=0;i<4;i++){
    int x=w-160+i*39,hit=i==3?CatchOneHp:71+i;
    bool selected=hit==72&&live||hit==CatchOneHp&&!live&&model[2]==1;
    box(x,55,37,22,hover==hit||selected?"41414A":"28282B");
    string caption=CatchButton(hit);
    text(caption,x+(37-measure(caption))/2,60,selected?gold:white);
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
    int edge=x+w/2-12,amountEdge=edge-47;
    if(i%6==0){
     string quantity=UI.T("数量","Bag"),percent=UI.T("捕获率","Rate");
     text(UI.T("球种","Ball"),x+2,81,dim);
     text(quantity,amountEdge-measure(quantity),81,dim);
     text(percent,edge-measure(percent),81,dim);
    }
    long remaining=id==5?safariBalls:stock==null?-1:stock[id-1];
    bool owned=remaining>0;
    box(x,y,w/2-8,21,owned?"30363A":"212123");
    string amount=remaining<0?"—":remaining.ToString();
    string chance=rates[id].ToString("0.00")+"%";
    int amountX=amountEdge-measure(amount);
    string ball=Item(id);
    if(measure(ball)>amountX-x-5&&ball.EndsWith(" Ball",StringComparison.Ordinal))ball=ball.Substring(0,ball.Length-5);
    text(ball,x+2,y+4,owned?white:dim);
    text(amount,amountX,y+4,dim);
    text(chance,edge-measure(chance),y+4,owned?(rates[id]>=100?"7CF65A":gold):white);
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
  // Ironmon TrackerScreen.ShinyEffect, 45 frames per phase at 60 Hz.
  static readonly int[] sparkleRows={0,528,1296,552,198,2088,16,272,256,1732,256,256};
  readonly Timer sparkleTimer=new Timer{Interval=750};
  long[] sparkleOwner;
  int sparkleTicks;
  void StartSparkle(long[] mon){
   sparkleTimer.Stop();
   sparkleOwner=mon;
   sparkleTicks=20;
   sparkleTimer.Start();
   Invalidate();
  }
  void AdvanceSparkle(){
   if(--sparkleTicks<=0){
    sparkleTimer.Stop();
    sparkleOwner=null;
    sparkleTicks=0;
   }
   Invalidate();
  }
  static readonly int[] virusRows={0,1026,756,504,876,876,1020,924,504,756,1026,0};
  void DrawStatusIcon(Graphics g,long[] mon,bool shiny){
   if(!shiny&&(pick>=6||PokerusText(mon)==""))return;
   var rows=shiny?sparkleRows:virusRows;
   bool bright=hover==79||SameEncounter(sparkleOwner,mon)&&(sparkleTicks&1)==0;
   using(var ink=new SolidBrush(PanelColor(shiny?(bright?"FFFFFF":"FFE464"):(mon[21]&15)>0?"FF6464":"B0B0B0")))
    for(int y=0;y<12;y++)for(int x=0;x<12;x++)
     if((rows[y]&(2048>>x))!=0)g.FillRectangle(ink,8+x,37+y,1,1);
  }
  readonly Timer footerTimer=new Timer();
  bool pedometer,showRoute=true,rotateStages=true;
  int battleStat=-1,enemyMove,damageTaken;
  bool rotateDamage=true;
  bool DamageView{get{return (hoenn||kanto)&&StageView&&rotateDamage&&rotation!=0&&battleStat==5&&damageTaken>0;}}
  readonly List<string> fieldEffects=new List<string>();
  string weatherCaption;
  int fieldPage,battleTurn;
  string TurnCaption{get{return battleTurn>0?UI.T("回合 ","Turn ")+battleTurn:"";}}
  readonly Dictionary<int,int> pledgePartners=new Dictionary<int,int>();
  readonly Dictionary<int,int> fieldMoves=new Dictionary<int,int>();
  bool rotateField=true,hasWeather;
  readonly int[] firstEffect=new int[8];
  const int FieldScopeHit=980;
  int fieldScope=-1;
  readonly Dictionary<int,int> effectScopes=new Dictionary<int,int>();
  int EffectScope(int row){
   int scope;
   return effectScopes.TryGetValue(row,out scope)?scope:8;
  }
  int EffectRow(int visible){
   if(fieldScope<0)return visible<fieldEffects.Count?visible:-1;
   for(int i=0;i<fieldEffects.Count;i++)
    if(EffectScope(i)==fieldScope&&visible--==0)return i;
   return -1;
  }
  int EffectPages{
   get{
    if(fieldScope<0)return Math.Max(1,(fieldEffects.Count+5)/6);
    int count=0;
    for(int i=0;i<fieldEffects.Count;i++)if(EffectScope(i)==fieldScope)count++;
    return Math.Max(1,(count+5)/6);
   }
  }
  string ScopeName(int scope){
   if(scope<0)return UI.T("全部","All");
   if(scope==8)return UI.T("场地","Field");
   if(scope==4||scope==5)return scope==4?UI.T("我方队伍","Ally team"):UI.T("对手队伍","Foe team");
   int index=firstEffect[scope];
   if(index<0||index>=fieldEffects.Count)return "";
   return fieldEffects[index].Split(new[]{"    "},StringSplitOptions.None)[0];
  }
  // Mirror the two sides around the scope menu. Keep the same hit boxes
  // when an effect expires so another battler cannot slide under the mouse.
  int ScopeColumns{get{return FoeColumns==3||firstEffect[6]>=0||firstEffect[7]>=0?3:
   FoeColumns==2||firstEffect[2]>=0||firstEffect[3]>=0?2:1;}}
  int ScopeCell{get{return ScopeColumns==3?18:ScopeColumns==2?22:28;}}
  int ScopeEdge{get{return 64+ScopeCell*ScopeColumns;}}
  Rectangle ScopeBox(int scope){
   bool foe=(scope&1)!=0,team=scope==4||scope==5;
   int column=scope>=6?2:scope/2;
   if(foe&&!team)column=ScopeColumns-1-column;
   int x=team?26:64+column*ScopeCell;
   int width=team?36:ScopeCell;
   if(!team&&column>=ScopeColumns)return Rectangle.Empty;
   return new Rectangle(foe?Width-x-width:x,205,width,28);
  }
  int ScopeSlot(int scope){
   return scope==4||scope==5?-1:BattleSlotAt(scope>=6?scope-2:scope);
  }
  void SelectScope(int scope){
   fieldScope=scope;
   fieldPage=1;
   Invalidate();
  }
  ContextMenuStrip ScopeMenu(){
   var menu=new ContextMenuStrip();
   foreach(int scope in new[]{-1,8,4,5,0,1,2,3,6,7}){
    if(scope>=0){
     bool found=false;
     for(int j=0;j<fieldEffects.Count&&!found;j++)found=EffectScope(j)==scope;
     if(!found)continue;
    }
    int key=scope;
    var item=new ToolStripMenuItem(ScopeName(key)){Checked=key==fieldScope};
    item.Click+=(o,e)=>SelectScope(key);
    menu.Items.Add(item);
   }
   return menu;
  }
  void AddEffect(int position,string text){
   effectScopes[fieldEffects.Count]=position;
   if(firstEffect[position]<0)firstEffect[position]=fieldEffects.Count;
   fieldEffects.Add(text);
  }
  int SummaryIndex{
   get{
    if(generation==5){
     int col=BattleColumn(pick),side=pick>=6?1:0;
     int own=col<0||col>2?-1:firstEffect[(col==2?6:2*col)+side];
     return own>=0?own:firstEffect[4+side];
    }
    int index=pick==lead?0:pick==6?1:pick==partner?2:pick==7?3:-1;
    if(index<0)return -1;
    return firstEffect[index]>=0?firstEffect[index]:firstEffect[4+index%2];
   }
  }
  string FieldSummary{
   get{
    if(!rotateField||rotation==0||weatherCaption==null||!StageView)return null;
    int index=SummaryIndex;
    if(index<0&&generation==5&&fieldEffects.Count>0&&!fieldEffects[0].Contains("    "))return fieldEffects[0];
    if(index<0)return hasWeather?weatherCaption:null;
    string text=fieldEffects[index];
    return text.Substring(text.IndexOf("    ",StringComparison.Ordinal)+4);
   }
  }
  static string TurnsLeft(long count){
   return count+UI.T(" 回合",count==1?" turn":" turns");
  }
  void ReadSides(string line){
   long[] values;
   int width=generation>=4?9:5;
   if(line==null||!Numbers(line.Substring(12).Split(' '),out values))return;
   if(generation==5&&values.Length==28)width=14;
   if(values.Length!=width*2)return;
   int[] ids={115,113,191,219,54,446,366,390,381,469,501,518,519,520};
   int wall=generation==5?8:generation==4?7:5;
   int[] limits={wall,wall,3,5,5,1,generation==5?4:3,2,5,1,1,4,4,4};
   for(int i=0;i<values.Length;i++){
    int move=ids[i%width];
    if(values[i]<=0||values[i]>limits[i%width])continue;
    string side=i<width?UI.T("我方","Ally"):UI.T("对手","Foe");
    string duration=move==191||move==390?values[i]+UI.T(" 层",values[i]==1?" layer":" layers"):TurnsLeft(values[i]);
    fieldMoves.Add(fieldEffects.Count,move);
    string title=moves[move];
    if(i%width>=11){
     // Rainbow, sea of fire and swamp each require two different pledges.
     int partnerMove=move==520?518:move+1;
     pledgePartners[fieldEffects.Count]=partnerMove;
     title+=" + "+moves[partnerMove];
    }
    AddEffect(4+i/width,side+"    "+title+(move==446?"":" · "+duration));
   }
  }
  string Position5(int pos){
   string label=pos%2==0?UI.T("我方","Ally"):UI.T("对手","Foe");
   if(ordinaryTriple||ordinaryDouble||multiFoeColumns>0)label+=" "+(pos/2+1);
   return label;
  }
  void AddWeatherEffects(){
   if(!hasWeather)return;
   // Keep the weather timer visible while Cloud Nine / Air Lock suppress
   // its effects. Clicking the source goes to the ability in the Pokédex.
   for(int pos=0;pos<(generation==5?6:4);pos++){
    int slot=BattleSlotAt(pos);
    if(!SuppressesWeather(slot))continue;
    int ability=EffectiveAbility(slots[slot]);
    bool pair=ordinaryDouble||partner>=0||slots[7]!=null;
    string label=generation==5?Position5(pos):pair?
     UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|')[pos]:
     pos==0?UI.T("我方","Ally"):UI.T("对手","Foe");
    fieldAbilities[fieldEffects.Count]=ability;
    AddEffect(pos>=4?pos+2:pos,label+"    "+abilities[ability-1]+"   "+UI.T("失效·","Off·")+weatherCaption);
   }
  }
  void AddBattlerEffects(int previousPage,bool doubles){
   // Gen III already emits Substitute in field-status. DS rows must pass
   // the same slot and PID checks as the power calculation.
   if(generation!=4&&generation!=5)return;
   int before=fieldEffects.Count;
   for(int slot=0;slot<slots.Length;slot++){
    int column=BattleColumn(slot);
    if(column<0||column>(generation==4?1:2))continue;
    int flags=InactiveEffects(slots[slot]);
    if((flags&96)==0)continue;
    int pos=column*2+(slot>=6?1:0);
    string label;
    if(generation==5)label=Position5(pos);
    else if(doubles||column>0)label=UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|')[pos];
    else label=pos==0?UI.T("我方","Ally"):UI.T("对手","Foe");
    int summary=pos<4?pos:pos+2;
    if((flags&64)!=0)AddEffect(summary,label+"    "+UI.T("混乱","Confusion"));
    if((flags&32)!=0){
     fieldMoves.Add(fieldEffects.Count,164);
     AddEffect(summary,label+"    "+moves[164]);
    }
   }
   if(before==fieldEffects.Count)return;
   if(weatherCaption==null)weatherCaption=UI.T("场上状态","Field effects");
   fieldPage=Math.Min(previousPage,(fieldEffects.Count+5)/6);
  }
  // Disable and Encore refer to two different moves. Keep their ids separate
  // from the translated summary so either half can open the corresponding page.
  readonly Dictionary<int,int> affectedMoves=new Dictionary<int,int>();
  readonly Dictionary<int,string> affectedTurns=new Dictionary<int,string>();
  void TrackAffectedMove(int target,long turns){
   if(target<=0||target>=moves.Length||String.IsNullOrEmpty(moves[target]))return;
   affectedMoves[fieldEffects.Count]=target;
   if(turns>0)affectedTurns[fieldEffects.Count]=TurnsLeft(turns);
  }
  void ReadVolatile5(string line){
   long[] values;
   if(line==null)return;
   bool full=line.StartsWith("volatile5 ");
   int width=full?PartyReader.conditionMoves5.Length:6;
   if(!Numbers(line.Substring(full?10:9).Split(' '),out values)||values.Length!=6*width)return;
   for(int i=0;i<values.Length;i++){
    if(values[i]<=0||values[i]>((6<<16)+6559))continue;
    int pos=i/width,id=PartyReader.conditionMoves5[i%width],value=(int)values[i]&65535;
    int source=(int)(values[i]>>16)-1;
    if(source>=0&&id!=0&&id!=213)continue;
    int target=0,turns=0;
    if(id==193){
     if(value!=7&&value!=16)continue;
     if(value==16)id=357;
     RevealType(pos,value);
    }else if(id==0){
     id=value%1000;turns=value/1000;
     if(turns==0||!PartyReader.BindingMove5(id))continue;
    }else if(i%width<9){
     turns=value/1000;target=value%1000;
     if(turns<1||turns>5||target>559||(id==50||id==227)!=(target!=0))continue;
     if(target!=0)TrackAffectedMove(target,turns);
    }else if(value!=1)continue;
    // Infatuation can also come from an ability. Avoid attributing it to Attract.
    if(id!=213)fieldMoves.Add(fieldEffects.Count,id);
    string name=id==213?UI.T("着迷","Infatuated"):moves[id];
    string text=Position5(pos)+"    "+name+(target==0?"":" · "+moves[target])+
     (turns==0?"":" · "+TurnsLeft(turns));
    AddEffect(pos<4?pos:pos+2,FieldSource(text,source,pos,6));
   }
  }
  static readonly int[] statusMoves={116,144,0,99,164,194,0,171,174,193,111,259};
  readonly Dictionary<int,int> fieldSources=new Dictionary<int,int>();
  const int SourceHit=2000,FieldAbilityHit=2100;
  readonly Dictionary<int,int> fieldAbilities=new Dictionary<int,int>();
  int BattleSlotAt(int position){
   return (position&1)!=0?6+position/2:position==0?lead:position==2?partner:thirdPartner;
  }
  string FieldSource(string effect,int source,int position,int count){
   if((!GbaTracker&&!NdsRows)||source<0||source>=count||source==position)return effect;
   int slot=BattleSlotAt(source);
   if(slot<0||slot>=slots.Length||slots[slot]==null)return effect;
   // The fourth-generation party may already contain a replacement
   // while its battle record is still absent or belongs to the old PID.
   if(NdsRows&&(LiveData(slots[slot])==null||FaintedTarget(slots[slot])))return effect;
   int dex=MemberData(slots[slot])[0];
   if(dex<=0||dex>species.Length)return effect;
   fieldSources[fieldEffects.Count]=slot;
   return effect+" ← "+species[dex-1];
  }
  readonly Dictionary<long[],int> revealedTypes=new Dictionary<long[],int>();
  int pinnedReveal;
  int RevealedType(long[] mon){
   int type;
   if(mon==null)return -1;
   if(mon==pinnedFoe)return pinnedReveal;
   return revealedTypes.TryGetValue(mon,out type)?type:-1;
  }
  void RevealType(int position,int type){
   int slot=BattleSlotAt(position);
   if(slot>=0&&slot<slots.Length&&slots[slot]!=null)revealedTypes[slots[slot]]=type;
  }
  void ReadBattleStatus(long bits,int position,string[] positions,int wrapper=-1,int bindingMove=0,int trapper=-1){
    Action<string> add=text=>AddEffect(position,positions[position]+"    "+text);
    if((bits&7)!=0){
     add(UI.T("混乱","Confusion"));
     if((position&1)==0)confusedAllies|=1<<(position/2);
    }
    if((bits&(1L<<29))!=0)RevealType(position,7);
    if((bits&112)!=0){fieldMoves.Add(fieldEffects.Count,253);add(moves[253]);}
    if((bits&768)!=0)fieldMoves.Add(fieldEffects.Count,117);
    if((bits&768)!=0)add(moves[117]+" · "+TurnsLeft((bits>>8)&3));
    else if((bits&4096)!=0)add(UI.T("必须继续攻击","Locked into move"));
    if((bits&57344)!=0){
     string effect=UI.T("束缚","Bound");
     switch(bindingMove){
      case 20:case 35:case 83:case 128:case 250:case 328:case 463:
       fieldMoves.Add(fieldEffects.Count,bindingMove);
       effect=moves[bindingMove];break;
     }
     add(FieldSource(effect,wrapper,position,positions.Length));
    }
    if((bits&983040)!=0){
     long mask=(bits>>16)&15;
     int source=mask==1?0:mask==2?1:mask==4?2:mask==8?3:-1;
     add(FieldSource(UI.T("着迷","Infatuated"),source,position,positions.Length));
    }
    for(int j=0;j<statusMoves.Length;j++)if((bits&(1L<<(20+j)))!=0){
     if(statusMoves[j]!=0)fieldMoves.Add(fieldEffects.Count,statusMoves[j]);
     add(statusMoves[j]!=0?moves[statusMoves[j]]:j==2?UI.T("无法行动","Cannot act"):FieldSource(UI.T("无法逃走","Cannot escape"),trapper,position,positions.Length));
    }
   }
  void ReadVolatile(string line,string[] positions){
   long[] data;
   bool extended=generation==4&&line!=null&&line.StartsWith("volatile4 ");
   if(line==null||!Numbers(line.Substring(extended?10:9).Split(' '),out data))return;
   int width=extended?(data.Length==17*positions.Length?17:19):generation==4?16:11;
   int size=width*positions.Length;
   bool hasLoafing=GbaTracker&&data.Length==size+1&&data[size]<(1<<positions.Length);
   if((data.Length!=size&&!hasLoafing)||Array.Exists(data,v=>v<0||v>uint.MaxValue))return;
   for(int i=0;i<positions.Length;i++){
    int p=width*i;
    if(extended){
     int wrapper=data[p+8]>=1&&data[p+8]<=positions.Length?(int)data[p+8]-1:-1;
     int trapper=width==19&&data[p+18]>=1&&data[p+18]<=positions.Length?(int)data[p+18]-1:-1;
     ReadBattleStatus(data[p+16]&~(1L<<24),i,positions,wrapper,width==19?(int)data[p+17]:0,trapper);
    }
    long bits=data[p];
    Action<int,string> add=(id,extra)=>{
     if(id>0)fieldMoves.Add(fieldEffects.Count,id);
     AddEffect(i,positions[i]+"    "+(id>0?moves[id]:"")+extra);
    };
    Func<long,string> source=idx=>{
     if(idx<0||idx>=positions.Length)return "";
     string name=FieldSource("",(int)idx,i,positions.Length);
     return name.Length>0?name:" ← "+positions[idx];
    };
    Func<long,string> turns=n=>" · "+TurnsLeft(n);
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
    if((bits&196608)!=0){
     if((bits&65536)!=0)add(300,GbaTracker?FieldSource("",i,-1,positions.Length):"");
     if((bits&131072)!=0)add(346,GbaTracker?FieldSource("",i,-1,positions.Length):"");
    }
    if(generation==4){
     if((bits&(1<<21))!=0)add(380,"");
     if((bits&(1<<22))!=0){RevealType(i,16);add(357,"");}
     if((bits&(1<<23))!=0)add(379,"");
     if((bits&(1<<24))!=0)add(392,"");
     if((bits&(1<<28))!=0)add(293,"");
     if((bits&(1<<29))!=0)add(467,"");
     int[] timed={50,227,393,377,373};
     for(int j=0;j<timed.Length;j++){
      long duration=data[p+11+j];
      if(duration<=0||duration>(j<2?7:5))continue;
      long move=j<2?data[p+1+j]:0;
      if(move>0&&move<=467)TrackAffectedMove((int)move,duration);
      add(timed[j],turns(duration)+(move>0&&move<=467?" · "+moves[move]:""));
     }
    }else for(int j=1;j<=2;j++)if(data[p+j]>0&&data[p+j]<=354){
     TrackAffectedMove((int)data[p+j],0);
     add(j==1?50:227," · "+moves[data[p+j]]);
    }
    if(hasLoafing&&(data[size]&(1<<i))!=0){
     int slot=BattleSlotAt(i);
     var mon=slot<0?null:slots[slot];
     var live=LiveData(mon);
     if(live!=null&&live.Length>=6&&live[5]==54&&!FaintedTarget(mon)){
      fieldAbilities[fieldEffects.Count]=54;
      add(0,UI.English?"Loafing":abilities[53]);
     }
    }
    if(data[p+3]>0&&data[p+3]<=255)add(182," ×"+data[p+3]);
    if(data[p+4]>0&&data[p+4]<=3)add(254," ×"+data[p+4]);
    if(data[p+6]>0&&data[p+6]<=5)add(210," ×"+data[p+6]);
    if(generation!=4&&data[p+7]>0&&data[p+7]<=5&&(data[p+8]==205||data[p+8]==301))add((int)data[p+8],turns(data[p+7]));
    if(data[p+9]>0&&data[p+9]<=(generation==4?5:2))add(269,turns(data[p+9]));
   }
  }
  sealed class DelayedOrigin {
   internal int move,from,turns,dex,form;
  }
  const int DelayedSourceHit=3000;
  readonly Dictionary<int,DelayedOrigin> fieldOrigins=new Dictionary<int,DelayedOrigin>();
  DelayedOrigin[] pendingOrigins=new DelayedOrigin[8],previousOrigins=new DelayedOrigin[8];
  int wishLeft,wishRight;
  string DelayedSource(int key,int move,int turns,int from,int slot,string fallback){
   // A future attack names a battle position. Only bind it at cast time.
   // Wish instead records the party index, which survives a switch.
   var origin=previousOrigins[key];
   if(origin==null||origin.move!=move||origin.from!=from||turns>origin.turns){
    origin=new DelayedOrigin{move=move,from=from};
    if(slot>=0&&slot<slots.Length&&slots[slot]!=null&&!IsPartyEgg(slot)){
     var mon=slots[slot];
     if(move==273||(turns==3&&LiveData(mon)!=null&&!FaintedTarget(mon))){
      origin.dex=MemberData(mon)[0];
      origin.form=PortraitKey(mon);
     }
    }
   }
   pendingOrigins[key]=origin;
   origin.turns=turns;
   if(origin.dex<=0||origin.dex>species.Length)return fallback;
   fieldOrigins[fieldEffects.Count]=origin;
   return " ← "+species[origin.dex-1];
  }
  void ReadDelayed(string line,string[] positions){
   long[] data;
   if(line==null||!Numbers(line.Substring(8).Split(' '),out data)||data.Length!=6*positions.Length||
      Array.Exists(data,v=>v<0||v>65535))return;
   for(int i=0;i<positions.Length;i++){
    int p=i*6;
    Action<int,long,string> add=(move,count,source)=>{
     fieldMoves.Add(fieldEffects.Count,move);
     string time=count==0?"":" · "+TurnsLeft(count);
     AddEffect(i,positions[i]+"    "+moves[move]+time+source);
    };
    if(data[p]>0&&data[p]<=3&&(data[p+2]==248||data[p+2]==353)){
     int from=(int)data[p+1],move=(int)data[p+2];
     add(move,data[p],from<positions.Length?DelayedSource(i,move,(int)data[p],from,BattleSlotAt(from)," ← "+positions[from]):"");
    }
    if(data[p+3]>0&&data[p+3]<=2){
     int slot=(int)data[p+4];
     int member=(i&1)==0?slot:!GbaTracker?-1:slot==wishLeft?6:slot==wishRight?7:-1;
     add(273,data[p+3],slot<6?DelayedSource(i+4,273,(int)data[p+3],slot,member,UI.T(" ← 队伍 "," ← Slot ")+(slot+1)):"");
    }
    if(data[p+5]==1)add(282,0,"");
   }
  }
  string FieldAction(){
   int lastPage=EffectPages;
   return fieldPage==0?UI.T("场上状态 ›","Effects ›"):fieldPage==lastPage?UI.T("招式 ›","Moves ›"):UI.T("下一页 ›","Next ›");
  }
  int confusedAllies;
  // Ironmon BattleDetailsScreen.Maps.TerrainToNameKey, including indoor variants.
  static readonly string[] gbaTerrains={"Grass","Long Grass","Sand","Underwater","Water","Pond","Mountain","Cave","Building"};
  void ReadField(string line,string sides,string effects,string delayed,string terrain=null,string wrapped=null,string escape=null){
   revealedTypes.Clear();
   confusedAllies=0;
   for(int i=0;i<firstEffect.Length;i++)firstEffect[i]=-1;
   var spare=previousOrigins;
   previousOrigins=pendingOrigins;
   pendingOrigins=spare;
   Array.Clear(pendingOrigins,0,pendingOrigins.Length);
   fieldOrigins.Clear();
   fieldMoves.Clear();pledgePartners.Clear();fieldSources.Clear();fieldAbilities.Clear();
   affectedMoves.Clear();affectedTurns.Clear();
   effectScopes.Clear();fieldEffects.Clear();weatherCaption=null;weatherElement=0;hasWeather=false;
   long[] values;
   if(generation==5&&line!=null&&line.StartsWith("field5 ")&&Numbers(line.Substring(7).Split(' '),out values)&&
      values.Length==6&&Array.FindIndex(values,0,4,v=>v<0||v>5)<0&&
      values[4]>=0&&values[4]<=4&&values[5]>=0&&(values[5]<=8||values[5]==255)&&
      (values[4]==0)==(values[5]==0)&&Array.Exists(values,v=>v>0)){
    int[] rooms={433,356,472,478};
    for(int i=0;i<rooms.Length;i++){
     if(values[i]==0)continue;
     fieldMoves.Add(fieldEffects.Count,rooms[i]);
     fieldEffects.Add(moves[rooms[i]]+" · "+TurnsLeft(values[i]));
    }
    int sky=(int)values[4];
    hasWeather=sky!=0;
    weatherElement=sky==1?9:sky==2?10:sky==3?14:sky==4?5:0;
    weatherCaption=sky==1?UI.T("大晴天","Sun"):sky==2?UI.T("下雨","Rain"):sky==3?UI.T("冰雹","Hail"):
     sky==4?UI.T("沙暴","Sandstorm"):UI.T("场上状态","Field effects");
    if(hasWeather&&values[5]!=255)weatherCaption+=" · "+TurnsLeft(values[5]);
    ReadSides(sides);
    ReadVolatile5(effects);
    fieldPage=Math.Min(fieldPage,Math.Max(1,(fieldEffects.Count+5)/6));
    return;
   }
   if(generation==5&&(sides!=null||effects!=null)){
    ReadSides(sides);
    ReadVolatile5(effects);
    if(fieldEffects.Count>0){
     weatherCaption=UI.T("场上状态","Field effects");
     fieldPage=Math.Min(fieldPage,(fieldEffects.Count+5)/6);
     return;
    }
   }
   if(generation==4&&line!=null&&line.StartsWith("field4 ")&&Numbers(line.Substring(7).Split(' '),out values)&&
      (values.Length==2||values.Length==3)&&PartyReader.ValidField4(values[0],values[1])){
    int mask=(int)values[0],sky=mask&255;
    hasWeather=(mask&0x80ff)!=0;
    weatherElement=sky>=64?14:sky>=16?9:sky>=4?5:sky>0?10:0;
    weatherCaption=sky>=64?UI.T("冰雹","Hail"):sky>=16?UI.T("大晴天","Sun"):sky>=4?UI.T("沙暴","Sandstorm"):sky>0?UI.T("下雨","Rain"):(mask&32768)!=0?UI.T("大雾","Fog"):UI.T("无特殊天气","Clear");
    if((sky&85)!=0)weatherCaption+=" · "+TurnsLeft(values[1]);
    foreach(int id in new[]{356,433}){
     int turns=id==356?(mask>>12)&7:mask>>16;
     if(turns==0)continue;
     fieldMoves.Add(fieldEffects.Count,id);
     fieldEffects.Add(moves[id]+" · "+TurnsLeft(turns));
    }
    ReadSides(sides);
    bool doubles=delayed!=null&&delayed.Split(' ').Length==25;
    var sides4=doubles?UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|'):UI.T("我方|对手","Ally|Foe").Split('|');
    if(values.Length==3&&values[2]>0&&values[2]<(1<<sides4.Length)){
     for(int pos=0;pos<sides4.Length;pos++)if((values[2]&(1<<pos))!=0){
      fieldMoves.Add(fieldEffects.Count,266);
      AddEffect(pos,sides4[pos]+"    "+moves[266]);
     }
    }
    ReadDelayed(delayed,sides4);
    ReadVolatile(effects,sides4);
    fieldPage=Math.Min(fieldPage,Math.Max(1,(fieldEffects.Count+5)/6));
    return;
   }
   if(line==null||!(hoenn||kanto)||!Numbers(line.Substring(13).Split(' '),out values)||
      (values.Length!=4&&values.Length!=6)||Array.Exists(values,v=>v<0||v>uint.MaxValue)||values[0]>255||values[1]>255){
    fieldPage=0;return;
   }
   int weather=(int)values[0];
   // Permanent weather can carry the old timer. Bits from two different
   // weather groups indicate a stale sample, not a new weather condition.
   if(weather>7&&weather!=8&&weather!=16&&weather!=24&&weather!=32&&weather!=64&&weather!=96&&weather!=128)weather=0;
   hasWeather=weather!=0;
   weatherElement=weather>=128?14:weather>=32?9:weather>=8?5:weather>0?10:0;
   weatherCaption=weather>=128?UI.T("冰雹","Hail"):weather>=32?UI.T("大晴天","Sun"):weather>=8?UI.T("沙暴","Sandstorm"):weather>0?UI.T("下雨","Rain"):UI.T("无特殊天气","Clear");
   if(weather!=0&&(weather&0x56)==0&&values[1]>0&&values[1]<=5)weatherCaption+=" · "+TurnsLeft(values[1]);
   int area;
   if(terrain!=null&&int.TryParse(terrain.Substring("battle-terrain ".Length),out area)&&area>=0&&area<=19)
    fieldEffects.Add("Terrain: "+gbaTerrains[Math.Min(area,8)]);
   ReadSides(sides);
   string[] positions=values.Length==4?UI.T("我方|对手","Ally|Foe").Split('|'):UI.T("我方左|对手左|我方右|对手右","Ally L|Foe L|Ally R|Foe R").Split('|');
   ReadDelayed(delayed,positions);
   long[] sources=null,trappers=null;
   if(escape!=null&&(!Numbers(escape.Substring("escape-by ".Length).Split(' '),out trappers)||
      trappers.Length!=positions.Length))trappers=null;
   if(wrapped!=null&&(!Numbers(wrapped.Substring("wrapped-by ".Length).Split(' '),out sources)||
      sources.Length!=positions.Length))sources=null;
   for(int i=2;i<values.Length;i++){
    long source=sources==null?-1:sources[i-2];
    long trappedBy=trappers==null?-1:trappers[i-2];
    ReadBattleStatus(values[i],i-2,positions,source>=0&&source<positions.Length?(int)source:-1,
     trapper:trappedBy>=0&&trappedBy<positions.Length?(int)trappedBy:-1);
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
   if(battleStat>=5){battleStat=battleStat==5&&FieldSummary!=null?6:battleStat<7&&BattleRouteMethod()!=null?7:-1;return;}
   int next=rotateStages?ActiveBattleStat+1:5;
   while(next<5&&ViewedMember[32+next]==6)next++;
   battleStat=next<5?next:rotateDamage&&damageTaken>0?5:FieldSummary!=null?6:BattleRouteMethod()!=null?7:-1;
  }
  int currentRoute,footerPage=1;
  string routeSummary="";
  // Ironmon Battle.endBattle: TrainerBattleEnded runs for 300 emulated frames.
  bool showTrainerSummary=true;
  int trainerBattleRoute;
  uint? trainerEndFrame;
  static readonly ushort[] trainerSword={6,10,22,44,88,176,8544,12992,7552,3840,5632,11008,12672};
  void ExpireTrainerSummary(string header){
   if(!trainerEndFrame.HasValue)return;
   uint frame;
   if(uint.TryParse(header.Split(' ')[0],out frame)&&frame>=trainerEndFrame.Value&&frame-trainerEndFrame.Value<300)return;
   trainerEndFrame=null;
   if(hover==607){hover=-1;tip.SetToolTip(this,"");}
   Invalidate();
  }
  void UpdateTrainerSummary(string header,int previousRoute){
   if(!GbaTracker)return;
   if(previousRoute!=currentRoute||currentRoute==0||LeadMember==null){
    trainerBattleRoute=0;trainerEndFrame=null;
   }
   if(currentRoute==0||LeadMember==null)return;
   if(FirstFoe>=0){
    trainerEndFrame=null;
    if(opposingTrainer>0)trainerBattleRoute=currentRoute;
    else if(catchState!=null)trainerBattleRoute=0;
    return;
   }
   if(trainerBattleRoute==0)return;
   uint frame;
   if(trainerBattleRoute==currentRoute&&uint.TryParse(header.Split(' ')[0],out frame))
    trainerEndFrame=frame;
   trainerBattleRoute=0;
  }
  bool TrainerSummaryView{get{return CurrentFooter==3;}}
  string TrainerSummaryText(){
   var route=routes[currentRoute-1];
   return (route.region==""?UI.T("训练家  ","Trainers  "):UI.T("全区训练家  ","Area trainers  "))+AreaProgress(route);
  }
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
  string TrainerRosterProgress(RoutePage route){
   return CountProgress(new[]{route},true);
  }
  string CountProgress(IEnumerable<RoutePage> locations,bool members=false){
   int total=0,won=0;
   var counted=new HashSet<string>();
   foreach(var route in locations)foreach(var e in route.entries)if(e[0]=="T"&&CountTrainer(e)&&counted.Add(e[2])){
    int amount=1;
    if(members){
     List<int[]> roster;
     if(!trainerTeams.TryGetValue(int.Parse(e[2]),out roster))return "—";
     amount=roster.Count;
    }
    total+=amount;if(Defeated(e))won+=amount;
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
  bool SupportsSteps{get{return hoenn||kanto||records4||generation>=5;}}
  long TotalSteps{
   get{
    if(!SupportsSteps||gameCounters==null)return -1;
    if(generation==5)return counts5==null?-1:counts5[1];
    if(generation>=6)return gameCounters.Length>=12?gameCounters[generation-1]:-1;
    return gameCounters[1];
   }
  }
  long Steps{get{return Math.Max(0L,TotalSteps-stepsBase);}}
  int CurrentFooter{
   get{
    if(!(HasRoamers||SupportsSteps||CubeStats)||page!=ViewPage.Home||statsOpen||bagOpen||pick>=6||ViewedMember==null||FirstFoe>=0)return -1;
    if(trainerEndFrame.HasValue&&showTrainerSummary&&currentRoute>0&&trainerBits!=null&&
       routes[currentRoute-1].entries.Exists(e=>e[0]=="T"&&CountTrainer(e)))return 3;
    for(int i=0;i<3;i++){
     int n=((rotation==0?0:footerPage)+i)%3;
     if(n==0&&pedometer&&TotalSteps>=0&&(generation>=4||mapInfo!=null))return 0;
     if(n==1&&mask>=0&&badgeStyle!=2&&badgeLayout==0)return 1;
     if(n==2&&showRoute&&currentRoute>0)return 2;
    }
    return -1;
   }
  }
  bool StepView{get{return CurrentFooter==0;}}
  bool RouteView{get{return CurrentFooter==2;}}
  void ResetSteps(){
   if(TotalSteps<0)return;
   stepsBase=Steps==0?0:TotalSteps;Invalidate();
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
  long[] trainer4;
  string trainerReport4;
  void ReadTrainer4(string line){
   if(line==trainerReport4)return;
   trainerReport4=line;trainer4=null;
   long[] v;
   if(line!=null&&Numbers(line.Substring(9).Split(' '),out v)&&v.Length==6&&
      Array.TrueForAll(v,x=>x>=0)&&v[0]<65536L*3600&&v[1]<=999999&&v[2]<=(bikeRecords?16:8)&&
      v[3]<=(GbaTracker?386:493)&&v[4]<=(GbaTracker?386:493)&&v[5]<=(GbaTracker?2*0xffffff:65535))trainer4=v;
   if(counterPanel!=null)counterPanel.Invalidate();
  }
  long[] daycareData;
  string careReport;
  void ReadCare(string line){
   if(careReport==line)return;
   careReport=line;daycareData=null;
   long[] values;
   if(CubeStats){
    if(line!=null&&Numbers(line.Substring(5).Split(' '),out values)&&values.Length==4){
     int dex;
     if(Array.TrueForAll(values,v=>v==0))daycareData=values;
     else if(values[0]>0&&values[0]<=stats.Length&&!String.IsNullOrEmpty(stats[values[0]-1])&&
      int.TryParse(stats[values[0]-1].Split()[0],out dex)&&dex>0&&dex<=species.Length&&
      values[1]>=1&&values[1]<=values[2]&&values[2]<=100&&values[3]>=0&&values[3]<=1640000){
      values[0]=dex;daycareData=values;
     }
    }
   }else if(line!=null&&Numbers(line.Substring(5).Split(' '),out values)&&(values.Length==7||values.Length==14)){
    bool valid=true;
    for(int i=0;i<values.Length;i++)
     if(values[i]<0||values[i]>(i%7>=5?(hoenn||kanto?stats.Length:species.Length):i%7==1||i%7==3?999999999:1))valid=false;
    if(hoenn||kanto){
     for(int i=5;i<=6;i++){
      if(values[i]==0)continue;
      int dex;
      if(values[i]<1||values[i]>stats.Length||String.IsNullOrEmpty(stats[values[i]-1])||
         !int.TryParse(stats[values[i]-1].Split()[0],out dex)||dex<1||dex>species.Length)valid=false;
      else values[i]=dex;
     }
    }
    if(valid)daycareData=values;
   }
   if(counterPanel!=null)counterPanel.Invalidate();
  }
  long[] counts5,details5;
  // pret pokeruby, pokeemerald and pokefirered constants/game_stat.h.
  // Include only counters with a game-side writer. Skip unknown and unused IDs.
  PartyReader.RecordField5[] fields3;
  PartyReader.RecordField5[] GbaStatFields(){
   if(fields3!=null)return fields3;
   var fields=new List<PartyReader.RecordField5>();
   Action<int,string> add=(id,label)=>fields.Add(new PartyReader.RecordField5(id,label));
   add(1,"First HoF Play Time");add(10,"Entered HoF");add(13,"Hatched Eggs");add(14,"Evolved Pokémon");
   add(21,"Pokémon Trades");add(23,"Link Battle Wins");add(24,"Link Battle Losses");add(25,"Link Battle Draws");
   add(17,"Entered Safari Zone");add(18,"Used Cut");add(39,"Used Itemfinder");add(40,"Got Rained On");
   add(41,"Checked Pokédex");add(42,"Received Ribbons");add(43,"Jumped Down Ledges");add(47,"Used Day Care");
   add(28,"Slot Jackpots");
   bool emerald=gameGroup=="BPE";
   add(32,emerald?"Battle Tower Singles Streak":"Battle Tower Best Streak");
   if(emerald||kanto){
    add(26,"Used Splash");add(50,"Union Room Battles");
    add(51,emerald?"Played Berry Crush":"Berry Crush Points");
   }
   if(hoenn){
    add(2,"Started Trends");add(3,"Planted Berries");add(4,"Traded Bikes");add(6,"Got Interviewed");
    add(20,"Moved Secret Base");add(29,"Consecutive Roulette Wins");add(30,"Entered Battle Tower");
    add(33,"Pokéblocks");add(34,"Pokéblocks With Friends");add(35,"Won Link Contest");add(36,"Entered Contest");
    add(37,"Won Contest");add(44,"Watched TV");add(45,"Checked Clock");add(46,"Won Pokémon Lottery");
    add(48,"Rode Cable Car");add(49,"Entered Hot Springs");
   }
   return fields3=fields.ToArray();
  }
  string report3;
  void ReadCounts3(string line){
   if(report3==line)return;
   report3=line;details5=null;
   long[] raw;
   if(line!=null&&Numbers(line.Substring(8).Split(' '),out raw)&&raw.Length==(gameGroup=="BPE"||kanto?52:50)){
    details5=Array.ConvertAll(GbaStatFields(),f=>{
     long v=raw[f.id];
     if(f.id!=1)return v>=0&&v<=0xffffff?v:-1L;
     long m=v>>8&255,s=v&255;
     return v>0&&v<=uint.MaxValue&&m<60&&s<60?(v>>16)*3600+m*60+s:-1L;
    });
   }
   RefreshRecordList5();
  }
  PartyReader.RecordField5[] StatFields{get{return generation==6?PartyReader.ExtraFields6:generation==7?PartyReader.ExtraFields7:GbaTracker?GbaStatFields():records4?(dpRecords?PartyReader.AllDP:bikeRecords?PartyReader.ExtraHG:PartyReader.AllPt):PartyReader.ExtraFields5;}}
  ListBox recordList5;
  Action updateCounterNavigation;
  int displayedRecordCount=-1;
  int hoveredRecord=-1;
  void RecordHint(int key){
   hoveredRecord=key;
   string hint=key<0||details5==null||key>=details5.Length?"":StatFields[key].Label+"   "+RecordValue(key);
   if((tip.GetToolTip(recordList5)??"")!=hint)tip.SetToolTip(recordList5,hint);
  }
  string RecordValue(int key){
   long number=details5[key];
   if(number<0)return "—";
   if(generation==5&&StatFields[key].id==2){
    // The game writes a decimal HHMMSS value, not elapsed seconds.
    if(number==0||number>=1000000||number%100>=60||number/100%100>=60)return "—";
    return String.Format("{0}:{1:00}:{2:00}",number/10000,number/100%100,number%100);
   }
   if(GbaTracker&&StatFields[key].id==1)return String.Format("{0}:{1:00}:{2:00}",number/3600,number/60%60,number%60);
   return number.ToString("N0");
  }
  void RefreshRecordList5(){
   if(recordList5==null)return;
   if(updateCounterNavigation!=null)updateCounterNavigation();
   // Version and record order are fixed for the lifetime of this list.
   int count=details5==null?0:details5.Length;
   if(displayedRecordCount==count){
    if(hoveredRecord>=0)RecordHint(hoveredRecord);
    recordList5.Invalidate();return;
   }
   displayedRecordCount=count;
   RecordHint(-1);
   int top=recordList5.TopIndex,selected=recordList5.SelectedIndex;
   recordList5.BeginUpdate();
   try{
    recordList5.Items.Clear();
    if(details5==null){recordList5.Items.Add(-1);return;}
    for(int i=0;i<details5.Length;i++){
     var field=StatFields[i];
     int id=field.id;
     if((generation==6||generation==7)&&!PartyReader.HasCtrRecord(gameGroup,id))continue;
     if(generation!=5||HasPwt||!field.SequelOnly)recordList5.Items.Add(i);
    }
    if(selected>=0&&selected<recordList5.Items.Count)recordList5.SelectedIndex=selected;
    if(top>=0&&top<recordList5.Items.Count)recordList5.TopIndex=top;
   }finally{recordList5.EndUpdate();}
  }
  ListBox MakeRecordList5(){
   var list=new ListBox{Name="recordDetails"+generation,Visible=false,IntegralHeight=false,BorderStyle=BorderStyle.None,
    DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=25,BackColor=Color.FromArgb(28,28,31),ForeColor=Color.White};
   recordList5=list;displayedRecordCount=-1;
   list.DrawItem+=(o,e)=>{
    if(e.Index<0||e.Index>=list.Items.Count)return;
    if(details5==null){
     TextRenderer.DrawText(e.Graphics,UI.T("等待游戏统计数据","Waiting for game data"),Font,e.Bounds,Color.Silver,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
     return;
    }
    int key=(int)list.Items[e.Index];
    var field=StatFields[key];
    var r=e.Bounds;
    bool selected=(e.State&DrawItemState.Selected)!=0;
    e.DrawBackground();if(!selected&&e.Index%2==0)e.Graphics.FillRectangle(Brushes.Black,r);
    var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix;
    string value=RecordValue(key);
    for(int px=13;px>=10;px--){
     using(var font=new Font(fonts.Families[0],px,FontStyle.Regular,GraphicsUnit.Pixel)){
      int n=TextRenderer.MeasureText(e.Graphics,value,font,Size.Empty,flags).Width;
      int room=r.Width-n-25;
      if(px>10&&TextRenderer.MeasureText(e.Graphics,field.Label,font,Size.Empty,flags).Width>room)continue;
      TextRenderer.DrawText(e.Graphics,field.Label,font,new Rectangle(8,r.Y,room,r.Height),Color.White,flags|TextFormatFlags.EndEllipsis);
      TextRenderer.DrawText(e.Graphics,value,font,new Rectangle(r.Right-n-10,r.Y,n+2,r.Height),selected?Color.White:Color.Gold,flags|TextFormatFlags.Right);
      break;
     }
    }
   };
   string prefix="";
   DateTime typed=DateTime.MinValue;
   list.KeyPress+=(sender,args)=>{
    if(Char.IsControl(args.KeyChar)||details5==null)return;
    var now=DateTime.UtcNow;
    if((now-typed).TotalMilliseconds>1000)prefix="";
    typed=now;
    prefix+=args.KeyChar;
    args.Handled=true;
    for(int pass=0;pass<2;pass++){
     int start=prefix.Length>1?Math.Max(0,list.SelectedIndex):list.SelectedIndex+1;
     for(int i=0;i<list.Items.Count;i++){
      int at=(start+i)%list.Items.Count,key=(int)list.Items[at];
      if(key<0||!StatFields[key].Label.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
      RecordHint(-1);list.SelectedIndex=at;return;
     }
     prefix=args.KeyChar.ToString();
    }
   };
   list.LostFocus+=(sender,args)=>prefix="";
   list.MouseLeave+=(sender,args)=>RecordHint(-1);
   list.MouseWheel+=(sender,args)=>RecordHint(-1);
   list.MouseMove+=(sender,args)=>{
    int index=list.IndexFromPoint(args.Location);
    RecordHint(index<0?-1:(int)list.Items[index]);
   };
   list.Disposed+=(o,e)=>{tip.SetToolTip(list,null);recordList5=null;};
   RefreshRecordList5();
   return list;
  }
  string countsReport5;
  void ReadCounts5(string line){
   if(line==countsReport5)return;
   countsReport5=line;
   long[] values;
   counts5=details5=null;
   if(line!=null&&line.StartsWith("counts5 ")&&Numbers(line.Substring(8).Split(' '),out values)&&
      (values.Length==12||values.Length==24||values.Length==24+PartyReader.ExtraFields5.Length)){
    int count=Math.Min(24,values.Length);
    var main=new long[count];Array.Copy(values,main,count);
    if(Array.TrueForAll(main,v=>v>=0&&v<=999999999)){
     counts5=main;
     if(values.Length>24){
      var extra=new long[values.Length-24];
      bool valid=true;
      for(int i=0;i<extra.Length;i++){
       var field=PartyReader.ExtraFields5[i];
       if(!HasPwt&&field.SequelOnly)continue;
       long value=values[24+i];
       if(value<0||value>(field.id>=71?65535:999999999)){valid=false;break;}
       extra[i]=value;
      }
      if(valid)details5=extra;
     }
    }
   }
   RefreshRecordList5();
   if(counterPanel!=null)counterPanel.Invalidate();
  }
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
  readonly List<Action> counterTabs=new List<Action>();
  int counterTab;
  Action<int> stepCounterPage;
  void StepCounterTab(int direction){
   if(counterTabs.Count==0)return;
   counterTabs[(counterTab+direction+counterTabs.Count)%counterTabs.Count]();
  }
  void BindCounterTab(Button button,Action select){
   int index=counterTabs.Count;
   Action open=()=>{
    counterTab=index;
    tip.SetToolTip(counterPanel,null);
    select();
   };
   counterTabs.Add(open);
   button.Click+=(o,e)=>open();
  }
  int CubeWalletFields{get{return gameGroup=="GC6"?3:2;}}
  long[] ReadCubeCounters(string line){
   long[] values;
   if(line==null||!line.StartsWith("stats ")||!Numbers(line.Substring(6).Split(' '),out values))return null;
   int wallet=CubeWalletFields;
   if(values.Length<wallet||values.Length>wallet+2)return null;
   // Earlier scripts stop after the wallet or clock. Keep an unavailable
   // balance distinct from zero and never reuse the preceding frame's data.
   for(int i=0;i<values.Length;i++){
    long limit=i<wallet?9999999:i==wallet?65536L*3600-1:386;
    if(values[i]<0||values[i]>limit)values[i]=-1;
   }
   return Array.Exists(values,v=>v>=0)?values:null;
  }
  bool ValidRecordLength4(int count){
   if(dpRecords)return count==12||count==18||count==18+PartyReader.ExtraDP.Length||
    count==25||count==26||count==18+StatFields.Length;
   return count==24||count==24+StatFields.Length||!bikeRecords&&count==24+PartyReader.ExtraPt.Length;
  }
  bool ValidRecordGroups4(ref long[] values){
   // Trim only at complete report boundaries, in the same order as DiamondCounters.
   int main=dpRecords?12:24;
   for(int i=0;i<values.Length;i++){
    long limit=999999999;
    if(dpRecords){
     if(i==5)limit=999999;
     else if(i>=18&&i<23)limit=9999;
     else if(i==25)limit=65535;
    }else limit=PartyReader.RecordLimit4(bikeRecords,i);
    if(values[i]>=0&&values[i]<=limit)continue;
    if(i<main)return false;
    int keep=main;
    if(dpRecords)keep=i<18?12:i<23?18:i<25?23:i==25?25:26;
    else if(!bikeRecords&&i>=24+PartyReader.ExtraPt.Length)keep=24+PartyReader.ExtraPt.Length;
    Array.Resize(ref values,keep);
    break;
   }
   return true;
  }
  void ReadCounters(string line){
   if(counterReport==line)return;
   counterReport=line;gameCounters=null;Invalidate();
   if(CubeStats){
    gameCounters=ReadCubeCounters(line);
    if(counterPanel!=null)counterPanel.Invalidate();
    return;
   }
   long[] values;
   if(line!=null&&line.StartsWith("stats ")&&Numbers(line.Substring(6).Split(' '),out values)&&
      (generation==5?(values.Length==6||values.Length==23||values.Length==28):generation==6?(values.Length==4||values.Length==12||values.Length==24||values.Length==42||values.Length==42+StatFields.Length):generation==7?(values.Length==5||values.Length==24||values.Length==42||values.Length==42+StatFields.Length):records4?ValidRecordLength4(values.Length):values.Length==12)&&
      (records4?ValidRecordGroups4(ref values):Array.TrueForAll(values,v=>v>=0&&v<=(generation>=5?999999999:0xffffff)))&&
      (generation<6||(values[0]<65536L*3600&&values[1]<=9999999&&values[2]<=9999))&&
      (!dpRecords||(values[0]<=99999999&&values[7]<65536L*3600&&values[8]<=999999&&values[9]<=8&&values[10]<=493&&values[11]<=493))&&
      (generation!=5||(values[0]<65536L*3600&&values[1]<=9999999&&values[2]<=8&&values[3]<=649&&values[4]<=649&&values[5]<=values[3]))){
    if(generation==5&&values.Length==28&&(values[23]>1||values[25]>1||values[27]>1))Array.Resize(ref values,23);
    if(generation==5)for(int i=6;i<Math.Min(23,values.Length);i++)if(values[i]>65535){Array.Resize(ref values,6);break;}
    gameCounters=values;
   }
   if(generation==6||generation==7){
    details5=null;
    if(gameCounters!=null&&gameCounters.Length>42){
     bool valid=true;
     for(int i=42;i<gameCounters.Length;i++){
      int id=StatFields[i-42].id;
      if(PartyReader.HasCtrRecord(gameGroup,id)&&gameCounters[i]>PartyReader.CtrRecordLimit(gameGroup,id))valid=false;
     }
     if(valid){details5=new long[StatFields.Length];Array.Copy(gameCounters,42,details5,0,details5.Length);}
     Array.Resize(ref gameCounters,42);
    }
    RefreshRecordList5();
   }
   if(records4){
    int baseCount=dpRecords?18:24;
    details5=null;
    if(gameCounters!=null&&gameCounters.Length>baseCount){
     details5=new long[gameCounters.Length-baseCount];Array.Copy(gameCounters,baseCount,details5,0,details5.Length);
    }
    RefreshRecordList5();
   }
   if(counterPanel!=null)counterPanel.Invalidate();
  }
  static void FitCounterHeader(TableLayoutPanel strip,Button close){
   // Keep short labels from taking space needed by longer neighbors.
   var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine;
   close.Width=Math.Max(42,TextRenderer.MeasureText(close.Text,close.Font,Size.Empty,flags).Width+14);
   foreach(Control tab in strip.Controls){
    int column=strip.GetColumn(tab);
    int width=TextRenderer.MeasureText(tab.Text,tab.Font,Size.Empty,flags).Width+14;
    strip.ColumnStyles[column].Width=Math.Max(42,width);
   }
  }
  // Trainer Passport order, matching Misc7.Stamps and Stamp7.
  static readonly string[] stampNames={
   "Official Pokemon Trainer","Melemele Trial Completion","Akala Trial Completion","Ula’ula Trial Completion",
   "Poni Trial Completion","Island Challenge Completion","Melemele Pokedex Completion","Akala Pokedex Completion",
   "Ula’ula Pokedex Completion","Poni Pokedex Completion","Alola Pokedex Completion","50 Consecutive Single Battle Wins",
   "50 Consecutive Double Battle Wins","50 Consecutive MultiBattle Wins","Poke Finder Pro"
  };
  int stampMask=-1;
  Panel stampPanel;
  void RefreshStamps(){
   if(stampPanel==null)return;
   var list=(ListBox)stampPanel.Controls["stampList"];
   int count=0;
   for(int i=0;i<stampNames.Length;i++)if((stampMask&(1<<i))!=0)count++;
   stampPanel.Controls["stampCount"].Text=stampMask<0?UI.T("等待游戏统计数据","Waiting for game data"):
    "Stamps    "+count+" / "+stampNames.Length;
   list.Visible=stampMask>=0;
   list.Invalidate();
  }
  Panel MakeStamps(){
   var panel=stampPanel=new Panel{Name="stampPanel",Visible=false};
   var count=new Label{Name="stampCount",Dock=DockStyle.Top,Height=26,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Color.Gold};
   var list=new ListBox{Name="stampList",Dock=DockStyle.Fill,IntegralHeight=false,BorderStyle=BorderStyle.None,
    DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=25,BackColor=Color.FromArgb(28,28,31),ForeColor=Color.White};
   list.Items.AddRange(stampNames);
   list.DrawItem+=(o,e)=>{
    int index=e.Index;
    if(index<0||index>=stampNames.Length||stampMask<0)return;
    bool earned=(stampMask&(1<<index))!=0;
    var r=e.Bounds;
    using(var b=new SolidBrush((e.State&DrawItemState.Selected)!=0?Color.FromArgb(65,65,73):
      index%2==0?Color.FromArgb(37,37,41):list.BackColor))e.Graphics.FillRectangle(b,r);
    var flags=TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
    TextRenderer.DrawText(e.Graphics,(index+1).ToString("00"),list.Font,new Rectangle(6,r.Top,22,r.Height),Color.Silver,flags);
    TextRenderer.DrawText(e.Graphics,stampNames[index],list.Font,new Rectangle(30,r.Top,Math.Max(0,r.Width-56),r.Height),earned?Color.White:Color.Silver,flags);
    TextRenderer.DrawText(e.Graphics,earned?"✓":"—",list.Font,new Rectangle(r.Right-24,r.Top,22,r.Height),earned?Color.Gold:Color.Gray,flags|TextFormatFlags.HorizontalCenter);
   };
   list.MouseMove+=(o,e)=>{
    int i=list.IndexFromPoint(e.Location);
    string hint=i<0?"":stampNames[i];
    if(tip.GetToolTip(list)!=hint)tip.SetToolTip(list,hint);
   };
   list.MouseLeave+=(o,e)=>tip.SetToolTip(list,null);
   MouseEventHandler dismiss=(o,e)=>{if(e.Button==MouseButtons.Right&&counterPanel!=null)counterPanel.Dispose();};
   list.MouseUp+=dismiss;count.MouseUp+=dismiss;
   panel.Disposed+=(o,e)=>{tip.SetToolTip(list,null);stampPanel=null;};
   panel.Controls.Add(list);panel.Controls.Add(count);
   RefreshStamps();
   return panel;
  }
  void ShowCounters(){
   if(counterPanel!=null)return;
   HideHoverGrids();
   hover=-1;
   tip.SetToolTip(this,null);
   counterTab=0;
   var view=counterPanel=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(28,28,31)};
   var close=new Button{Text=UI.T("返回","Back"),Dock=DockStyle.Right,Width=60,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
   close.FlatAppearance.BorderSize=0;
   var header=new Label{Text="  "+UI.T("游戏统计","Game statistics"),Dock=DockStyle.Top,Height=29,ForeColor=Color.Gold,TextAlign=ContentAlignment.MiddleLeft};
   header.Controls.Add(close);view.Controls.Add(header);
   close.Click+=(o,e)=>view.Dispose();
   var cells=new Dictionary<Rectangle,string>();
   Action<Point> hintAt=point=>{
    string text="";
    foreach(var cell in cells)if(cell.Key.Contains(point)){text=cell.Value;break;}
    if(tip.GetToolTip(view)!=text)tip.SetToolTip(view,text);
   };
   view.MouseMove+=(o,e)=>hintAt(e.Location);
   view.MouseLeave+=(o,e)=>hintAt(new Point(-1,-1));
   view.Disposed+=(o,e)=>{tip.SetToolTip(view,null);updateCounterNavigation=null;stepCounterPage=null;counterTabs.Clear();counterPanel=null;Invalidate();};
   var names=UI.T("存档次数|步数|对战总数|野生对战|训练家对战|捕获数|垂钓遇敌|宝可梦中心|在家休息|碎岩|挣扎|购物次数",
    "Saves|Steps|Battles|Wild battles|Trainer battles|Caught|Hooked|Pokémon Center|Rest at home|Rock Smash|Struggle|Purchases").Split('|');
   int pageStart=0;
   if(generation>=6){
    names=generation==6?UI.T("游戏时间|持有金钱|对战点数|宝可里程点数|存档次数|步数|对战总数|野生对战|训练家对战|捕获数|孵化数|进化次数","Play time|Money|BP|Poké Miles|Saves|Steps|Battles|Wild battles|Trainer battles|Caught|Eggs hatched|Evolutions").Split('|'):
     UI.T("游戏时间|持有金钱|对战点数|圆庆币|累计圆庆币|存档次数|步数|对战总数|野生对战|训练家对战|捕获数|孵化数|进化次数|垂钓捕获|宝可梦中心|累计花费|寄放屋|本地交换|本地对战|本地对战胜|本地对战负|Battle Spot|Battle Spot Wins|Battle Spot Losses","Play time|Money|BP|Festival Coins|Total Festival Coins|Saves|Steps|Battles|Wild battles|Trainer battles|Caught|Eggs hatched|Evolutions|Fish caught|Pokémon Center|Money spent|Day Care|Link trades|Link battles|Link wins|Link losses|Battle Spot|Battle Spot Wins|Battle Spot Losses").Split('|');
   }else if(CubeStats){
    names=UI.T("持有金钱|宝可券|累计宝可券","Money|Poké Coupons|Total coupons").Split('|');
    Array.Resize(ref names,CubeWalletFields+2);
    names[CubeWalletFields]=UI.T("游戏时间","Play time");
    names[CubeWalletFields+1]="Strategy Memo";
   }else if(generation==5){
    names=UI.T("游戏时间|持有金钱|徽章数|见过的种类|捕获的种类|见过的异色种类","Play time|Money|Badges|Species seen|Species caught|Shiny species seen").Split('|');
   }else if(dpRecords){
    names=UI.T("训练家得分|步数|种植树果|野生对战|训练家对战|垂钓遇敌|进化次数|游戏时间|持有金钱|徽章数|见过的种类|捕获的种类|本地对战|本地对战胜|本地对战负|网络对战|网络对战胜|网络对战负","Score|Steps|Berries planted|Wild battles|Trainer battles|Hooked|Evolutions|Play time|Money|Badges|Species seen|Species caught|Local battles|Local wins|Local losses|Wi-Fi battles|Wi-Fi wins|Wi-Fi losses").Split('|');
   }else if(records4){
    names=UI.T("训练家得分|步数|种植树果|野生对战|训练家对战|捕获数|垂钓捕获|孵化数|本地交换|本地对战胜|本地对战负|对战塔胜利",
     "Score|Steps|Berries planted|Wild battles|Trainer battles|Caught|Fish caught|Eggs hatched|Local trades|Local wins|Local losses|Tower wins").Split('|');
    if(bikeRecords)names[2]=UI.T("骑车步数","Cycling");
    var extra=UI.T("网络交换|网络对战胜|网络对战负|累计花费|寄放培育屋|写信次数|挑战开拓区|获得 BP|消耗 BP",
     "Wi-Fi trades|Wi-Fi wins|Wi-Fi losses|Money spent|Day Care|Mail written|Frontier runs|BP earned|BP spent");
    extra+=bikeRecords?UI.T("|种植树果|本地对战|网络对战","|Berries planted|Local battles|Wi-Fi battles"):
     UI.T("|进化次数|挑战对战塔|对战工厂胜利","|Evolutions|Tower runs|Factory wins");
    Array.Resize(ref names,24);
    extra.Split('|').CopyTo(names,12);
   }
   if(generation==6){
    Array.Resize(ref names,42);
    new[]{
     "IR Trades","IR Battles","IR Battle Wins","IR Battle Losses","Mart Stack Purchases","Times watched TV",
     "Pokémon Defeated","Exp. Points Collected (Highest)","Exp. Points Collected (Today)","Deposited in the GTS",
     UI.T("获得 BP","BP earned"),UI.T("消耗 BP","BP spent"),
     "Nicknames Given","Bonus Premier Balls Received","Nice! Received","Birthday Wishes","Total People Met Online","Total People Passed By"
    }.CopyTo(names,24);
    UI.T("垂钓捕获|宝可梦中心|累计花费|寄放培育屋|本地交换|本地对战|本地对战胜|本地对战负|网络交换|网络对战|网络对战胜|网络对战负",
     "Fish caught|Pokémon Center|Money spent|Day Care|Link trades|Link battles|Link wins|Link losses|Wi-Fi trades|Wi-Fi battles|Wi-Fi wins|Wi-Fi losses").Split('|').CopyTo(names,12);
   }
   if(generation==7){
    Array.Resize(ref names,42);
    var extra=new[]{
     "Pokémon Defeated","Exp. Points Collected (Highest)","Exp. Points Collected (Today)","Super Effective Moves Used",
     UI.T("获得 BP","BP earned"),UI.T("消耗 BP","BP spent"),
     "Deposited in the GTS","Trades at the GTS","Wonder Trades","Quick Links","Nicknames Given","Bonus Premier Balls Received",
     "Clothing Count","Salon Uses","Berry Harvests","Pokemon Rides","Beans Given","Festival Coins Spent"
    };
    extra.CopyTo(names,24);
   }
   Button moreStats=null;
   Func<int[]> pages=null;
   Action<int> showMore=null;
   Action toggleRecords=null,toggleTournament=null;
   bool recordsShown=false;
   if(generation>=5){
    moreStats=new Button{Name="moreStats"+generation,Text=UI.T("更多统计","More"),Dock=DockStyle.Bottom,Height=26,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
    moreStats.FlatAppearance.BorderSize=0;
    pages=()=>{
     if(generation==5){
      if(counts5==null||counts5.Length<24)return new[]{5};
      return details5==null?new[]{5,6}:new[]{5,6,7};
     }
     return gameCounters!=null&&gameCounters.Length==42?new[]{12,24,30,36}:new[]{12};
    };
    updateCounterNavigation=()=>{
     if(pageStart!=0&&(generation==5?pageStart<5:pageStart<12||pageStart>=48))return;
     var tab=header.Controls.Find("counter0",true);
     if(tab.Length==0)return;
     var availablePages=pages();
     int current=Array.IndexOf(availablePages,pageStart);
     tab[0].Text=pageStart==0?UI.T("常用统计","Overview"):UI.T("更多统计","More");
     moreStats.Text=pageStart==0?UI.T("更多统计","More"):
      current<0||current+1==availablePages.Length?"‹  "+UI.T("常用统计","Overview"):
      UI.T("下一页","Next")+"   "+(current+2)+"/"+availablePages.Length+"  ›";
    };
    showMore=target=>{
     pageStart=target;
     if(generation==5){
      recordList5.Visible=pageStart==7;
      if(pageStart==7)recordList5.Focus();
     }
     updateCounterNavigation();
     view.Invalidate();
    };
    moreStats.Click+=(o,e)=>{
     var availablePages=pages();
     int current=Array.IndexOf(availablePages,pageStart);
     showMore(pageStart==0?availablePages[0]:current<0||current+1==availablePages.Length?0:availablePages[current+1]);
    };
    view.Controls.Add(moreStats);
   }
   if(records4){
    var list=MakeRecordList5();
    var next=new Button{Name="moreStats4",Dock=DockStyle.Bottom,Visible=false,Height=26,FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
    next.FlatAppearance.BorderSize=0;
    Action place=()=>list.SetBounds(0,header.Height,view.ClientSize.Width,Math.Max(0,view.ClientSize.Height-header.Height-next.Height));
    view.Controls.Add(list);view.Controls.Add(next);
    view.Resize+=(o,e)=>place();place();
    next.Click+=(o,e)=>toggleRecords();
    toggleRecords=()=>{
     recordsShown=!recordsShown;
     list.Visible=recordsShown;
     next.Text=recordsShown?"‹  "+UI.T("更多统计","More")+"  1/2":UI.T("下一页","Next")+"  2/2  ›";
     if(list.Visible)list.Focus();
    };
   }
   if(generation>=6||records4||hoenn||kanto||CubeStats){
    header.Text="";
    string careName=UI.T("寄放屋","Day Care");
    string[] titles=gameGroup.StartsWith("EC")?new[]{UI.T("常用统计","Overview"),careName+" 1",careName+" 2"}:new[]{UI.T("常用统计","Overview"),careName};
    if(records4){
     var trainerTitle=UI.T("训练家","Trainer");
     titles=new[]{titles[0],careName,UI.T("更多统计","More"),trainerTitle};
    }else if(GbaTracker){
     titles=new[]{titles[0],careName,UI.T("更多统计","More"),UI.T("训练家","Trainer")};
    }else if(generation==7){
     titles=new[]{titles[0],careName,UI.T("记录","Records"),"Stamps"};
    }else if(generation==6){
     Array.Resize(ref titles,titles.Length+1);
     titles[titles.Length-1]=UI.T("记录","Records");
    }
    if(GbaTracker||generation==6||generation==7){
     var list=MakeRecordList5();
     view.Controls.Add(list);
     if(generation==7)view.Controls.Add(MakeStamps());
     Action place=()=>{
      list.SetBounds(0,header.Height,view.ClientSize.Width,Math.Max(0,view.ClientSize.Height-header.Height));
      if(stampPanel!=null)stampPanel.Bounds=list.Bounds;
     };
     view.Resize+=(o,e)=>place();place();
    }
    var strip=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=titles.Length,RowCount=1,Margin=Padding.Empty};
    for(int i=0;i<titles.Length;i++){
     int index=i;
     strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/titles.Length));
     var tab=new Button{Name="counter"+i,Text=titles[i],Dock=DockStyle.Fill,FlatStyle=FlatStyle.Flat,Margin=Padding.Empty,ForeColor=i==0?Color.Gold:Color.White,BackColor=Color.FromArgb(53,53,57)};
     tab.FlatAppearance.BorderSize=0;
     BindCounterTab(tab,()=>{pageStart=(records4||GbaTracker)&&index>=2?(index==titles.Length-1?24:12):index;
      if(GbaTracker||generation==6||generation==7){
       if(generation==6&&index==titles.Length-1||generation==7&&index==2)pageStart=48;
       if(generation==7&&index==3)pageStart=49;
       recordList5.Visible=GbaTracker?pageStart==12:pageStart==48;
       if(stampPanel!=null){
        stampPanel.Visible=pageStart==49;
        if(pageStart==49)stampPanel.Controls["stampList"].Focus();
       }
       if(pageStart==12||pageStart==48)recordList5.Focus();
      }
      if(records4){
       recordsShown=false;recordList5.Visible=false;
       var next=view.Controls["moreStats4"];
       next.Visible=pageStart==12;next.Text=UI.T("下一页","Next")+"  2/2  ›";
      }
      if(moreStats!=null){moreStats.Visible=index==0;strip.Controls["counter0"].Text=UI.T("常用统计","Overview");moreStats.Text=UI.T("更多统计","More");}
      foreach(Control c in strip.Controls)c.ForeColor=c==tab?Color.Gold:Color.White;view.Invalidate();});
     strip.Controls.Add(tab,i,0);
    }
    header.Controls.Add(strip);strip.BringToFront();FitCounterHeader(strip,close);
   }else if(generation==5){
    header.Text="";
    var details=MakeRecordList5();
    view.Controls.Add(details);
    Action placeDetails=()=>details.SetBounds(0,header.Height,view.ClientSize.Width,Math.Max(0,view.ClientSize.Height-header.Height-moreStats.Height));
    view.Resize+=(o,e)=>placeDetails();placeDetails();
    var labels=UI.T("常用统计|对战地铁|寄放屋","Overview|Subway|Day Care").Split('|');
    var section=new Button{Dock=DockStyle.Bottom,Visible=false,Height=26,Name="pwtSection",FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=Color.FromArgb(53,53,57)};
    section.FlatAppearance.BorderSize=0;
    string nextTypes=UI.T("查看属性赛  ›","Type tournaments  ›");
    section.Click+=(o,e)=>toggleTournament();
    toggleTournament=()=>{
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
     BindCounterTab(button,()=>{
      details.Visible=false;pageStart=tab;moreStats.Visible=tab==0;tabs.Controls["counter0"].Text=UI.T("常用统计","Overview");moreStats.Text=UI.T("更多统计","More");
      if(HasPwt){section.Visible=tab==3;section.Text=nextTypes;}
      foreach(Control child in tabs.Controls)child.ForeColor=child==button?Color.Gold:Color.White;
      view.Invalidate();
     });
     tabs.Controls.Add(button,i,0);
    }
    header.Controls.Add(tabs);tabs.BringToFront();FitCounterHeader(tabs,close);
   }
   view.Paint+=(o,e)=>{
    cells.Clear();
    if(generation==5&&pageStart==7||GbaTracker&&pageStart==12||pageStart>=48)return;
    int rowCount=CubeStats?5:6;
    bool trainerPage=(records4||GbaTracker)&&pageStart==24;
    bool extra5=generation==5&&(pageStart==5||pageStart==6);
    bool carePage=(records4||hoenn||kanto||CubeStats)?pageStart==1:generation>=6&&pageStart>0&&pageStart<12;
    bool longRecords=generation>=6&&pageStart>=24;
    bool twoColumns=!(dpRecords&&pageStart==12)&&!longRecords&&!trainerPage&&(extra5||!carePage&&generation>=6&&gameCounters!=null&&gameCounters.Length>=12||!carePage&&generation<5&&!CubeStats);
    int available=view.ClientSize.Height-header.Height-(records4&&pageStart==12?26:moreStats!=null&&moreStats.Visible?moreStats.Height:0);
    bool summary3=GbaTracker&&pageStart==0&&trainer4!=null;
    int w=view.ClientSize.Width/(twoColumns?2:1),h=available/(rowCount+(summary3?1:0));
    if(h<=0||w<=0)return;
    bool tournamentPage=HasPwt&&(pageStart==3||pageStart==4);
    if(trainerPage?trainer4==null:carePage?daycareData==null||daycareData.Length<(CubeStats?4:7*pageStart):extra5?counts5==null||pageStart==6&&counts5.Length<24:tournamentPage?pwtCounters==null:gameCounters==null||(dpRecords&&pageStart==12&&gameCounters.Length<18)||(longRecords&&gameCounters.Length!=42)||(generation>=6&&pageStart==12&&gameCounters.Length<24)||(generation==5&&pageStart!=0&&gameCounters.Length<(pageStart==2?28:23))){
     TextRenderer.DrawText(e.Graphics,UI.T("等待游戏统计数据","Waiting for game data"),Font,view.ClientRectangle,Color.Silver,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
     return;
    }
    float sizePx=Math.Min(14f,Math.Min(h*.56f,w/12f));
    using(var font=new Font(fonts.Families[0],sizePx,FontStyle.Regular,GraphicsUnit.Pixel)){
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
     if(carePage&&CubeStats){
      int dex=(int)daycareData[0];
      string[] captions=UI.T("宝可梦|等级|获得经验","Pokémon|Level|EXP gained").Split('|');
      string[] fields={dex==0?UI.T("空","Empty"):species[dex-1],
       dex==0?"—":daycareData[1]+" → "+daycareData[2],dex==0?"—":daycareData[3].ToString("N0")};
      for(int i=0;i<3;i++){
       int top=header.Height+i*h;
       if(i%2==0)e.Graphics.FillRectangle(Brushes.Black,0,top,w,h);
       TextRenderer.DrawText(e.Graphics,captions[i],font,new Rectangle(6,top,w/3,h),Color.White,flags);
       TextRenderer.DrawText(e.Graphics,fields[i],font,new Rectangle(w/3,top,w*2/3-7,h),Color.Gold,flags|TextFormatFlags.Right);
      }
      return;
     }
     if(carePage||generation==5&&pageStart==2){
      var careValues=carePage?daycareData:gameCounters;
      int start=carePage?(pageStart-1)*7:23;
      bool egg=careValues[start+4]==1;
      string[] rows=UI.T("蛋|寄放位 1|获得经验|寄放位 2|获得经验","Egg|Slot 1|EXP gained|Slot 2|EXP gained").Split('|');
      int height=(view.ClientSize.Height-header.Height)/(generation==7?3:5);
      int row=0;
      for(int i=0;i<5;i++){
       if(generation==7&&(i==2||i==4))continue;
       int y=header.Height+row++*height;
       bool occupied=careValues[start+(i<3?0:2)]==1;
       string value=i==0?(egg?UI.T("可以领取","Ready"):UI.T("暂无","None")):
        i%2==1?(occupied?UI.T("寄放中","Occupied"):UI.T("空","Empty")):
        occupied?careValues[start+i-1].ToString("N0"):"—";
       if(occupied&&(i==1||i==3)&&daycareData!=null){
        int id=(int)daycareData[(carePage?start:0)+(i==1?5:6)];
        if(id>0&&id<=species.Length)value=species[id-1];
       }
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
     int offset=extra5||trainerPage?0:pageStart;
     var counters=trainerPage?trainer4:extra5?counts5:gameCounters;
     var labels=trainerPage?UI.T("游戏时间|持有金钱|徽章数|见过的种类|捕获的种类|BP","Play time|Money|Badges|Species seen|Species caught|BP").Split('|'):extra5?UI.T("存档次数|步数|对战总数|野生对战|训练家对战|捕获数|垂钓次数|孵化数|进化次数|宝可梦中心|本地交换|本地对战","Saves|Steps|Battles|Wild battles|Trainer battles|Caught|Times fished|Eggs hatched|Evolutions|Pokémon Center|Link trades|Link battles").Split('|'):names;
     if(trainerPage&&GbaTracker)labels[5]=UI.T("宝可梦中心 + 在家休息","Pokémon Center + Rest at home");
     int recordStart=extra5&&pageStart==6?12:0;
     if(recordStart!=0)labels=UI.T("本地对战胜|本地对战负|网络交换|网络对战|网络对战胜|网络对战负|购物次数|累计花费|寄放培育屋|GTS|获得 BP|消耗 BP",
      "Local wins|Local losses|Wi-Fi trades|Wi-Fi battles|Wi-Fi wins|Wi-Fi losses|Purchases|Money spent|Day Care|GTS|BP earned|BP spent").Split('|');
     int length=Math.Min(longRecords?6:12,Math.Min(labels.Length,counters.Length-recordStart)-offset);
     if(length<=0)return;
     var counts=new string[length];
     for(int i=0;i<length;i++){
      long value=counters[recordStart+offset+i];
      bool time=trainerPage?i==0:(!extra5&&generation>=5&&offset==0&&i==0)||(dpRecords&&offset+i==7)||(CubeStats&&i==CubeWalletFields);
      counts[i]=CubeStats&&value<0?"—":time?String.Format("{0}:{1:00}:{2:00}",value/3600,value/60%60,value%60):value.ToString("N0");
     }
     // Ironmon StatsScreen shows play time and the combined heal count
     // before the battle counters. Keep both individual counts below.
     int tableTop=header.Height;
     if(summary3){
      string clock=String.Format("{0}:{1:00}:{2:00}",trainer4[0]/3600,trainer4[0]/60%60,trainer4[0]%60);
      string heals=trainer4[5].ToString("N0");
      string play=UI.T("游戏时间","Play time"),total=names[7]+" + "+names[8];
      var band=new Rectangle(0,tableTop,view.ClientSize.Width,h);
      cells[band]=play+"   "+clock+Environment.NewLine+total+"   "+heals;
      string summary=play+"  "+clock+"     "+total+"  "+heals;
      if(TextRenderer.MeasureText(e.Graphics,summary,font,Size.Empty,flags).Width>band.Width-12)
       summary=clock+"     "+total+"  "+heals;
      using(var face=new Font(font.FontFamily,Math.Max(1f,font.Size*Math.Min(1f,(band.Width-12f)/Math.Max(1,TextRenderer.MeasureText(e.Graphics,summary,font,Size.Empty,flags).Width))),GraphicsUnit.Pixel))
       TextRenderer.DrawText(e.Graphics,summary,face,band,Color.Gold,flags|TextFormatFlags.HorizontalCenter);
      tableTop+=h;
     }
     // Keep both columns on the same scale, using the actual label/value pairs.
     float minPx=Math.Min(10f,sizePx);
     for(float px=sizePx;;px=Math.Max(minPx,px-1)){
      using(var face=new Font(fonts.Families[0],px,FontStyle.Regular,GraphicsUnit.Pixel)){
       var widths=new int[length];
       bool fits=true;
       for(int i=0;i<length;i++){
        widths[i]=TextRenderer.MeasureText(e.Graphics,counts[i],face,Size.Empty,flags).Width;
        if(TextRenderer.MeasureText(e.Graphics,labels[offset+i],face,Size.Empty,flags).Width+widths[i]>w-15)fits=false;
       }
       if(!fits&&px>minPx)continue;
       for(int i=0;i<length;i++){
        int x=i/rowCount*w,y=tableTop+i%rowCount*h;
        var bounds=new Rectangle(x,y,w,h);
        cells[bounds]=labels[offset+i]+"   "+counts[i];
        if(i%2==0)e.Graphics.FillRectangle(Brushes.Black,bounds);
        int size=widths[i];
        TextRenderer.DrawText(e.Graphics,labels[offset+i],face,new Rectangle(x+6,y,Math.Max(1,w-size-15),h),Color.Gainsboro,flags|TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics,counts[i],face,new Rectangle(x,y,w-6,h),Color.Gold,flags|TextFormatFlags.Right);
       }
       break;
      }
     }
    }
   };
   view.Resize+=(o,e)=>view.Invalidate();
   // Page through the current section before moving to the adjacent tab.
   // Reverse entry lands on that tab's last available page.
   stepCounterPage=direction=>{
    int[] extra=pages!=null&&(generation==5?counts5!=null:gameCounters!=null&&gameCounters.Length>=24)?pages():new int[0];
    if(counterTab==0&&showMore!=null){
     int current=pageStart==0?-1:Array.IndexOf(extra,pageStart);
     int target=current+direction;
     if(pageStart!=0&&current<0){showMore(0);return;}
     if(target>=0&&target<extra.Length){showMore(extra[target]);return;}
     if(target==-1&&direction<0){showMore(0);return;}
    }
    if(records4&&counterTab==2&&recordsShown==(direction<0)){toggleRecords();return;}
    if(HasPwt&&counterTab==3&&pageStart==(direction<0?4:3)){toggleTournament();return;}
    StepCounterTab(direction);
    if(direction>0)return;
    if(counterTab==0&&extra.Length>0)showMore(extra[extra.Length-1]);
    else if(records4&&counterTab==2)toggleRecords();
    else if(HasPwt&&counterTab==3)toggleTournament();
   };
   MouseEventHandler dismiss=(o,e)=>{if(e.Button==MouseButtons.Right)view.Dispose();};
   view.MouseUp+=dismiss;
   foreach(Control child in view.Controls)child.MouseUp+=dismiss;
   foreach(Control strip in header.Controls)
    if(strip is TableLayoutPanel)foreach(Control tab in strip.Controls)tab.MouseUp+=dismiss;
   Controls.Add(view);view.BringToFront();
  }
  bool HasRouteLocation{get{return GbaTracker||ds||CubeStats;}}
  bool HasRoamers{get{return hoenn||kanto||generation==4||gameGroup=="IRB"||gameGroup=="IRA";}}
  long[] roaming;
  readonly List<long[]> roamers=new List<long[]>();
  int selectedRoamer;
  uint? roamerOwner;
  void ReadRoamers(string line,uint? owner){
   int previous=selectedRoamer;
   if(roamerOwner!=owner)selectedRoamer=0;
   roamerOwner=owner;
   roamers.Clear();roaming=null;
   if(line=="roam 0")roaming=new long[]{0};
   else if(line!=null&&line.StartsWith("roam "))foreach(string part in line.Substring(5).Split(';')){
    long[] v;
    if(!Numbers(part.Split(),out v)||v.Length!=9||v[0]<1||v[0]>species.Length||
       v[1]<1||v[1]>65535||!PartyReader.RoamerMap(gameGroup,(int)v[0],(int)v[1])||
       v[2]<-1||v[2]>(generation==5?426:65534)||v[3]<1||v[3]>100||v[4]<1||v[4]>999||
       v[5]<0||v[5]>(generation==5?5:6)||v[6]<0||v[6]>=25||v[7]<0||v[7]>uint.MaxValue||
       v[8]<0||v[8]>0x3fffffff||generation==5&&!PartyReader.RoamerHealth5((int)v[3],(int)v[4],v[8])||
       roamers.Exists(other=>other[0]==v[0]))continue;
    roamers.Add(v);
   }
   if(roamers.Count>0)roaming=roamers.Find(v=>v[0]==selectedRoamer)??roamers[0];
   if(roaming==null||roaming[0]!=selectedRoamer)selectedRoamer=0;
   if(page==ViewPage.Map&&(previous!=selectedRoamer||hover>=90&&hover<95&&hover-90>=roamers.Count)){
    hover=-1;tip.SetToolTip(this,"");
   }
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
   if(dpRecords||gameGroup=="CPU"){
    if(row[1]==200)return UI.T("山谷发电厂","Valley Windworks");
    if(row[1]==204)return UI.T("多多罗钢铁厂","Fuego Ironworks");
   }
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
  // Emerald RoamerMove uses its own connections, not the world map exits.
  static readonly Dictionary<int,int[]> emeraldRoutes=new Dictionary<int,int[]>{
   {110,new int[]{111,117,118,134}},
   {111,new int[]{110,117,118}},
   {117,new int[]{111,110,118}},
   {118,new int[]{117,110,111,119,123}},
   {119,new int[]{118,120}},
   {120,new int[]{119,121}},
   {121,new int[]{120,122,123}},
   {122,new int[]{121,123}},
   {123,new int[]{122,118}},
   {124,new int[]{121,125,126}},
   {125,new int[]{124,127}},
   {126,new int[]{124,127}},
   {127,new int[]{125,126,128}},
   {128,new int[]{127,129}},
   {129,new int[]{128,130}},
   {130,new int[]{129,131}},
   {131,new int[]{130,132}},
   {132,new int[]{131,133}},
   {133,new int[]{132,134}},
   {134,new int[]{133,110}}
  };
  int previousRoamerMap;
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
      label(same?UI.T("同地图","Here"):"HP "+mon[4],w-70,y,same?green:dim);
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
    int shiny=roamerOwner.HasValue?PidShinyKind(row[7],roamerOwner.Value):-1;
    if(shiny>0)label("★ "+(shiny==2?UI.T("方块","Square"):UI.T("星星","Star")),w/2,133,gold);
    string[] captions=UI.T("HP 攻击 防御 特攻 特防 速度","HP Atk Def SpA SpD Spe").Split();
    var ivs=new int[6];
    for(int i=0;i<6;i++){
     int x=12+i*((w-16)/6);
     label(captions[i],x,156,dim);
     ivs[i]=(int)(row[8]>>(5*i))&31;
     label(ivs[i].ToString(),x,174,ivs[i]==31?gold:white);
    }
    // Unlike party records, the roamer row already has Speed in the last column.
    int power;
    int type=1+HiddenPower(ivs,out power);
    label(moves[237]+"   "+typeNames[type]+"   "+power,12,198,white);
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
    int[] roads;
    if(gameGroup=="BPE"&&(m[1]&255)==0&&emeraldRoutes.TryGetValue(route,out roads)){
     var choices=new List<string>();
     foreach(int road in roads)if(((road-85)<<8)!=previousRoamerMap)choices.Add(road.ToString());
     label(UI.T("步行跨区 · 可能前往的道路","Walking · likely next routes"),12,94,dim);
     label(string.Join(" / ",choices),12,116,white);
     label(UI.T("另有 1/16 概率随机换路","1 in 16 chance of a random move"),12,142,dim);
     label(UI.T("飞翔或进出建筑会随机换路","Flying or using doors rerolls the route"),12,164,dim);
    }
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
  // Preserve the order of the four moves and of later manual selections.
  readonly List<int> customTypes=new List<int>();
  bool includeAbility=true;
  const int DefenseToggle=239;
  string DefenseToggleText(){
   return includeAbility?UI.T("计入常驻特性  ·  点击忽略","Passive abilities on · Click to ignore"):UI.T("仅看属性  ·  点击计入特性","Types only · Include abilities");
  }
  SortedDictionary<double,List<int>> DefenseGroups(long[] mon,int[] data){
   var groups=new SortedDictionary<double,List<int>>();
   for(int i=0;i<(generation<6?17:18);i++){
    double multiplier=LiveMatchup(i,0,mon,data);
    List<int> types;
    if(!groups.TryGetValue(multiplier,out types))groups[multiplier]=types=new List<int>();
    types.Add(i);
   }
   return groups;
  }
  void DrawGbaDefense(Graphics g,Action<string,int,int,string> label,Action<int,int,int,int,string> box,long[] mon,int[] data){
   var groups=DefenseGroups(mon,data);
   const int columns=5;
   int rows=0;
   foreach(var list in groups.Values)rows+=(list.Count+columns-1)/columns;
   int pitch=Math.Min(27,146/rows),y=60;
   int cell=(Width-56)/columns;
   foreach(var group in groups){
    int lines=(group.Value.Count+columns-1)/columns;
    string ink=group.Key==1?"B9B9C0":group.Key>1?"FF6161":"7CF65A";
    box(6,y,Width-12,pitch*lines-2,"212123");
    box(6,y,2,pitch*lines-2,ink);
    label(group.Key.ToString("0.###")+"×",12,y+(pitch-16)/2,ink);
    for(int n=0;n<group.Value.Count;n++){
     int type=group.Value[n],center=50+n%columns*cell+cell/2;
     int top=y+n/columns*pitch+(pitch-16)/2;
     if(DrawTypeIcon(g,type,center-15,top+1))continue;
     box(center-20,top,40,14,colors[type]);
     label(typeNames[type],center-6*typeNames[type].Length,top,"121212");
    }
    y+=pitch*lines;
   }
   box(6,207,Width-12,25,hover==DefenseToggle?"41414A":"26262B");
   label(DefenseToggleText(),12,212,"FFE464");
  }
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
  // The low national numbers can collide with ordinary dex entries
  // in coverage lists (Rattata form 1 and Chandelure both map to 609).
  static int VariantKey(int dex,int form){
   return (dex<32?32768:0)+dex*32+form;
  }
  // Totem Raticate and Marowak use Alolan stats and learnsets, but
  // their own weight and form number in the party and encounter log.
  int ProfileKey(int dex,int form){
   if(generation==7&&form==2&&(dex==20||dex==105&&dexVersion==18))form=1;
   return VariantKey(dex,form);
  }
  // Cosmetic forms use the same species, learnset, and matchup entry.
  // Keep their portrait IDs separate from the battle data in formStats.
  readonly Dictionary<int,string[]> appearanceNames=new Dictionary<int,string[]>();
  readonly HashSet<int> genderPortraits=new HashSet<int>();
  void LoadAppearanceNames(){
   string path=Asset("forms/nds-labels.txt");
   if(!File.Exists(path))return;
   foreach(string row in File.ReadAllLines(path)){
    var fields=row.Split('|');
    int dex=int.Parse(fields[0]),form=int.Parse(fields[1]),key=VariantKey(dex,form);
    if(generation==4&&dex>493||generation==3&&dex!=351)continue;
    string name=fields[UI.English?4:3];
    if(fields[2]=="stats"&&!(dex==351&&generation==4)){
     if(formStats.ContainsKey(key)||generation==3&&dex==351&&form>0)formNames[key]=name;
     continue;
    }
    if(!NdsRows)continue;
    if(fields[2]=="gender")genderPortraits.Add(dex);
    string[] labels;
    if(!appearanceNames.TryGetValue(dex,out labels))labels=new string[0];
    Array.Resize(ref labels,form+1);
    labels[form]=name;
    appearanceNames[dex]=labels;
   }
  }
  int AppearanceIndex(long[] mon,int dex){
   if(genderPortraits.Contains(dex)){
    // Transform does not give the user the other Pokémon's PID.
    return dex==mon[0]&&MonGender(mon)==254?1:0;
   }
   return mon.Length==34||mon.Length==41?(int)mon[mon.Length-1]:0;
  }
  int PortraitKey(long[] mon){
   // Forecast writes the actual form's types. Global weather can still be
   // present when an ability has returned Castform to its normal form.
   if((GbaTracker||CubeStats)&&mon!=null&&mon[0]==385&&mon[10]>0){
    var live=LiveData(mon);
    if(live!=null&&live.Length==6&&live[5]==59&&live[2]==live[3]){
     int form3=live[2]==9?1:live[2]==10?2:live[2]==14?3:0;
     if(form3>0)return VariantKey(351,form3);
    }
   }
   if(mon==null||!NdsRows)return FormKey(mon);
   int dex=BattleSpecies(mon);
   string[] labels;
   if(!appearanceNames.TryGetValue(dex,out labels))return FormKey(mon);
   int form=AppearanceIndex(mon,dex);
   return form>0&&form<labels.Length?VariantKey(dex,form):0;
  }
  string MemberSuffix(long[] mon){
   if(mon==null)return "";
   int dex=BattleSpecies(mon);
   if(GbaTracker&&dex==410)return FormSuffix(386);
   if((GbaTracker||CubeStats)&&dex==385)return FormSuffix(PortraitKey(mon));
   if(generation>=6)return RecordSuffix(dex,RecordForm(mon));
   string[] labels;
   if(!NdsRows||!appearanceNames.TryGetValue(dex,out labels))return FormSuffix(FormKey(mon));
   if(genderPortraits.Contains(dex))return "";
   int form=AppearanceIndex(mon,dex);
   return form>=0&&form<labels.Length?" · "+labels[form]:"";
  }
  void LoadForms(){
   if(dexVersion==5||dexVersion==6||dexVersion==7||dexVersion==107){
    string variant=dexVersion==7?"attack":dexVersion==107?"defense":dexVersion==6?"speed":"normal";
    gbaDeoxysName=variant=="attack"?UI.T("攻击形态","Attack Forme"):
     variant=="defense"?UI.T("防御形态","Defense Forme"):
     variant=="speed"?UI.T("速度形态","Speed Forme"):UI.T("普通形态","Normal Forme");
    if(variant!="normal")formImages.Add(GbaDeoxysIcon,"forms/386-"+variant+".png");
   }
   if(GbaTracker||CubeStats){
    var names=new[]{"sunny","rainy","snowy"};
    for(int i=0;i<names.Length;i++)formImages.Add(VariantKey(351,i+1),"forms/351-"+names[i]+".png");
    LoadAppearanceNames();
   }
   if(generation<4||generation>7)return;
   string game=generation>=6?generation.ToString():dexVersion==8?"d":dexVersion==9?"pt":dexVersion==10?"hgss":dexVersion==11?"bw":"b2w2";
   foreach(var line in File.ReadAllLines(Asset(generation>=6?"forms/ctr"+game+".txt":"forms/nds.txt"))){
    var fields=line.Split();
    if(fields[0]!=game||fields.Length>16&&dexVersion<int.Parse(fields[16]))continue;
    int dex=int.Parse(fields[4]),key=VariantKey(dex,int.Parse(fields[1]));
    var data=new int[12];
    for(int j=0;j<data.Length;j++)data[j]=int.Parse(fields[j+4]);
    formStats.Add(key,data);
    formNames.Add(key,fields[3]=="alola"?"Alolan Form":fields.Length>16?fields[2].Replace('-',' '):UI.English?fields[3].Replace('-',' '):fields[2]);
    formImages.Add(key,"forms/"+dex+"-"+fields[3]+".png");
   }
   // The first 24 alternate forms in the 3DS tables use the same keys.
   LoadAppearanceNames();
   if(generation==7){
    foreach(int speciesId in new[]{20,735,738,754,758,784})
     formNames[VariantKey(speciesId,speciesId==20?2:1)]="Totem";
    if(dexVersion==18)foreach(int speciesId in new[]{105,743,752,777})
     formNames[VariantKey(speciesId,speciesId==105?2:1)]="Totem";
    formNames[VariantKey(778,1)]="Busted";
    formNames[VariantKey(778,2)]="Totem · Disguised";
    formNames[VariantKey(778,3)]="Totem · Busted";
   }
   string file=Asset("variants"+(generation>=6?dexVersion.ToString():gameGroup)+".txt");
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
  long[] pinnedBattle,pinnedOriginal;
  // Keep the exact observation paired with each live row, including duplicate
  // species. A pinned view must not look up a later encounter by identity.
  readonly Dictionary<long[],long[]> originalMembers=new Dictionary<long[],long[]>();
  long[] HistoryMember(long[] member){
   if(member==null)return null;
   if(member==pinnedFoe)return pinnedOriginal??member;
   long[] original;
   return originalMembers.TryGetValue(member,out original)?original:member;
  }
  long[] LiveData(long[] mon){
   if(mon==null)return null;
   if(mon==pinnedFoe)return pinnedBattle;
   long[] live;
   return liveBattlers.TryGetValue(mon,out live)?live:null;
  }
  bool BehindSubstitute(long[] mon){
   var live=LiveData(mon);
   if(live==null)return false;
   if(generation==3)return live[4]==1;
   return (InactiveEffects(mon)&32)!=0;
  }
  static bool ValidEffectFlags(long flags,long item){
   flags&=~32L;
   return flags>=0&&flags<=11||item==278&&(flags==20||flags==21);
  }
  int InactiveEffects(long[] mon){
   var live=LiveData(mon);
   if(generation==5&&live!=null&&live.Length>=9)return (int)live[8];
   return generation==4&&live!=null&&live.Length==17?(int)live[16]:0;
  }
  int AlternateAbility(long[] mon){
   if(!(hoenn||kanto)||pick<6||mon==null||mon[11]<0||mon[11]>1||
      showItem&&mon.Length>20&&mon[20]>0)return 0;
   var data=MemberData(mon);
   int other=data[5-mon[11]];
   return other>0&&other<=abilities.Length&&other!=data[4+mon[11]]?other:0;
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
   if(live.Length!=22&&(live.Length!=23||live[22]<1||live[22]>649))return false;
   for(int i=9;i<14;i++)if(live[i]<1||live[i]>999)return false;
   for(int i=14;i<22;i+=2)if(live[i]<0||live[i]>559||live[i+1]<0||live[i+1]>64)return false;
   return true;
  }
  bool ValidTransform3(long[] live){
   if(live.Length!=20||live[5]<1||live[5]>76||live[6]<1||live[6]>stats.Length||stats[live[6]-1]=="0")return false;
   for(int j=7;j<12;j++)if(live[j]<1||live[j]>999)return false;
   for(int j=12;j<20;j+=2)if(live[j]!=0&&!HasMoveData(live[j])||live[j+1]<0||live[j+1]>64)return false;
   return true;
  }
  string BattleName(long[] mon,int dex){
   return MemberName(pick,mon,dex);
  }
  string MemberName(int slot,long[] mon,int dex){
   if(BattleSpecies(mon)!=mon[0])return "→ "+species[dex-1]+MemberSuffix(mon);
   string name=DisplayName(slot,dex)+MemberSuffix(mon);
   var live=LiveData(mon);
   return generation==5&&live!=null&&live.Length>=22?moves[144]+" · "+name:name;
  }
  int BattleSpecies(long[] mon){
   var live=LiveData(mon);
   if(generation==5&&live!=null&&live.Length==23)return (int)live[22];
   if(generation==3&&live!=null&&live.Length==20)return (int)live[6];
   return generation==4&&live!=null&&live.Length==17?(int)live[5]:(int)mon[0];
  }
  int FormKey(long[] mon){
   if(formStats.Count==0||mon==null||(mon.Length!=34&&mon.Length!=41))return 0;
   long form=mon[mon.Length-1];
   if(form<=0||form>=32)return 0;
   int key=ProfileKey(BattleSpecies(mon),(int)form);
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
    if(generation==3&&battle.Length>=6&&battle[5]>0&&battle[5]<=76)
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
  enum CoverageView { Summary, ChooseType, TypeChart }
  CoverageView coverageView;
  const int CoverageChoose=138,CoverageChart=139;
  int coverageGroup,coverageStart,coverageAnchor;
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
    // All seven Minior core colors have the same battle profile.
    if(dex==774&&(form.Key&31)>7)continue;
    if(dex!=550&&dex!=647&&book.slot.ContainsKey(dex))coverageData[form.Key]=form.Value;
   }
   coverageAnchor=coverageStart=0;
   foreach(var rows in coverageGroups)rows.Clear();
   if(customTypes.Count==0)return;
   foreach(var entry in coverageData){
    int id=entry.Key;
    if(finalOnly&&coverageParents.Contains(entry.Value[0]))continue;
    var m=entry.Value;
    double best=0;
    foreach(int type in customTypes){
     double v=CoverageFactor(type,id==292?25:0,m[2],m[3]);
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
   if(dex==133)return gameGroup!="BPR"&&gameGroup!="BPG"&&gameGroup!="GC6";
   if(generation>=7&&dex==772)return true;
   if(generation>=5&&(dex==527||dex==541))return true;
   if(generation>=4&&(dex==406||dex==427||dex==433||dex==446||dex==447))return true;
   return dex==42||dex==113||dex==172||dex==173||dex==174||dex==175||dex==298;
  }
  bool HasFriendship(long[] a){
   return pick<6&&a.Length>30&&a[30]>=0&&a[30]<=255&&(ds||hoenn||kanto||CubeStats);
  }
  bool UsesFriendship(int dex,long[] a){
   return FriendshipEvolution(dex)||(generation==7&&dex==52&&(a.Length==34||a.Length==41)&&a[a.Length-1]==1);
  }
  string FriendshipTime(int dex){
   if(dex==133&&CubeStats)return "";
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
   for(int i=0;i<(generation==7?10:ds?9:6);i++)
    if((stoneMask&(1<<i))!=0&&condition==Item(i==9?849:ds?(i<6?80+i:101+i):93+i))return true;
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
    if(ally==null||ally==mon||IsPartyEgg(i))continue;
    // Use the party form, never temporary type changes from battle.
    int key=FormKey(ally);
    int[] data=key==0?Array.ConvertAll(stats[ally[0]-1].Split(),int.Parse):formStats[key];
    if(child==226?data[0]==223:data[2]==16||data[3]==16){
     met=true;
     return UI.T("已同行","In party");
    }
   }
   return UI.T("未同行","Missing");
  }
  string[] partyEc;
  int PersonalBranch(int dex,long[] mon){
   if(dex==133&&gameGroup=="GXX"&&pick<6){
    int shard=stoneMask&192;
    return shard==64?196:shard==128?197:0;
   }
   if(dex==790&&generation==7)return gameGroup=="BND"||gameGroup=="A2A"?791:792;
   if(dex==366&&mon.Length>20)return mon[20]==EvolutionItem(367)?367:mon[20]==EvolutionItem(368)?368:0;
   if(dex==265){
    uint value=(uint)mon[1];
    if(generation>=6){
     int slot=Array.IndexOf(slots,mon);
     if(slot<0||slot>=7||partyEc==null||partyEc.Length!=8||!uint.TryParse(partyEc[slot+1],out value))return 0;
    }
    return ((value>>16)%10)<5?266:268;
   }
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
  string OriginalRule(int child){
   if(generation!=7)return null;
   switch(child){
    case 20:return "Lv.20";
    case 28:return "Lv.22";
    case 38:return Item(82);
    case 53:return "Lv.28";
    default:return null;
   }
  }
  // Check the item against the single rule before adding regional labels.
  string MemberRule(int child,string rule,long[] member){
   if(child==745&&generation==7&&member!=null){
    // Rockruff's alternate personal record has its own evolution table.
    // Use the stored form, not a temporary battle ability.
    if(member.Length!=34&&member.Length!=41)return rule;
    long form=member[member.Length-1];
    int route=form==1&&dexVersion==18?2:form!=0?-1:
     gameGroup=="BND"||gameGroup=="A2A"?0:gameGroup=="BNE"||gameGroup=="A2B"?1:-1;
    string[] paths=rule.Split(new[]{" / "},StringSplitOptions.None);
    if(route>=0&&route<paths.Length)return paths[route];
   }
   string original=OriginalRule(child);
   return original!=null&&FormKey(member)==0?original:rule;
  }
  string EvolutionRule(int child,string rule,long[] member){
   // The same parent can yield either form in USUM. The party record
   // does not tell us whether the player is currently in Ultra Space.
   if(generation==7&&(child==26||child==103||child==105)){
    string alola=species[child-1]+FormSuffix(VariantKey(child,1))+"   "+rule;
    if(dexVersion!=18)return alola;
    return alola+Environment.NewLine+species[child-1]+"   Ultra Space · "+(child==105?"Lv.28":rule);
   }
   string original=OriginalRule(child);
   if(member!=null)return MemberRule(child,rule,member);
   if(original==null)return rule;
   return species[child-1]+"   "+original+Environment.NewLine+
    species[child-1]+FormSuffix(VariantKey(child,1))+"   "+rule;
  }
  bool CanUseStone(string rule,long[] mon){
   if(!StoneAvailable(rule))return false;
   if(rule.StartsWith("♂ "))return MonGender(mon)==0;
   if(rule.StartsWith("♀ "))return MonGender(mon)==254;
   return true;
  }
  bool NextLevelReady(long[] mon,string rule){
   int level;
   return rule.StartsWith("Lv.")&&int.TryParse(rule.Substring(3),out level)&&
    mon[2]<100&&mon[2]+1>=level&&(mon.Length<=20||mon[20]!=(ds?229:195));
  }
  // Opponents show the species' evolution condition only. A stone, party
  // member or learned move on the player's side cannot make a foe ready.
  string NdsFoeEvolutionBadge(int dex,long[] mon){
   if(book==null)book=new DexBook(dexVersion,stats);
   List<int> next;
   if(!book.children.TryGetValue(dex,out next))return "—";
   if(dex==265)return species[PersonalBranch(dex,mon)-1];
   string path=null;
   foreach(int child in next){
    string rule;
    if(!book.text.TryGetValue("E"+child,out rule)||GenderMismatch(rule,mon))continue;
    if(path!=null&&rule!=path)return UI.T("分支","Paths");
    path=rule;
   }
   if(path==null)return "—";
   if(UsesFriendship(dex,mon))return "♥220";
   return path;
  }
  string EvolutionBadge(int dex,long[] mon,out bool ready){
   ready=false;
   if(book==null)book=new DexBook(dexVersion,stats);
   List<int> next;
   if(!book.children.TryGetValue(dex,out next))return "";
   int branch=PersonalBranch(dex,mon);
   if(branch>0&&next.Contains(branch)){
    if(dex==133){
     ready=HasFriendship(mon)&&mon[30]>=220&&mon[2]<100&&mon[20]!=195;
     return species[branch-1];
    }
    int threshold=dex==265?7:dex==790?53:20;
    ready=dex!=236&&dex!=366&&mon[2]<100&&mon[2]+1>=threshold&&(mon.Length<=20||mon[20]!=(ds?229:195));
    return (dex==236?"≈":"")+species[branch-1];
   }
   if(next.Count!=1){
    // A choice of routes does not preclude a usable stone or a level-up.
    // Retain the paths link even when more than one route is available.
    foreach(int child in next){
     string path;
     if(!book.text.TryGetValue("E"+child,out path))continue;
     path=MemberRule(child,path,mon);
     if(CanUseStone(path,mon)||NextLevelReady(mon,path)){ready=true;break;}
    }
    return UI.T("分支","Paths");
   }
   string rule;
   if(!book.text.TryGetValue("E"+next[0],out rule))return "";
   rule=MemberRule(next[0],rule,mon);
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
   if(dex==415||dex==757){
    if(MonGender(mon)!=254)return "";
    rule=dex==415?"Lv.21":"Lv.33";
   }
   int level;
   if(rule.StartsWith("Lv.")&&int.TryParse(rule.Substring(3),out level)){
    ready=NextLevelReady(mon,rule);
    return rule;
   }
   ready=CanUseStone(rule,mon);
   if(rule.EndsWith(" Stone"))return UI.T("进化石","Stone");
   return rule.Length<=5?rule:UI.T("条件","Info");
  }
  string ShadowHint(long[] mon){
   if(!CubeStats||mon==null||(mon.Length!=35&&mon.Length!=36)||mon[32]<1||mon[32]>65535)return "";
   string id="Shadow ID "+mon[32];
   if(mon[33]==2)return id+"   Purified";
   if(mon[33]!=1)return id;
   return UI.T("暗影宝可梦","Shadow Pokémon")+"   "+id+"   Shadow EXP "+mon[34];
  }
  static readonly int[] NatureStatOrder={-1,0,1,3,4,2,-1};
  static readonly string[] EnglishPanelStats="HP ATK DEF SPA SPD SPE BST".Split(),ChinesePanelStats="HP 攻击 防御 特攻 特防 速度 总和".Split();
  static string[] PanelStatNames{get{return UI.English?EnglishPanelStats:ChinesePanelStats;}}
  string LevelTooltip(){
   long[] mon=ViewedMember;
   int dex=MemberData(mon)[0];
   string hint=page==ViewPage.Home&&pick<6?ExperienceHint():"";
   if(hint!="")hint+=Environment.NewLine;
   int nature=MemberNature(mon);
   if(nature>=0&&nature<natures.Length){
    string summary="Lv."+mon[2]+"  "+natures[nature];
    int up=nature/5,down=nature%5;
    if(up!=down)summary+="  +"+PanelStatNames[Array.IndexOf(NatureStatOrder,up)]+"  -"+PanelStatNames[Array.IndexOf(NatureStatOrder,down)];
    hint=summary+Environment.NewLine+hint;
   }
   string shadow=ShadowHint(mon);
   if(shadow!="")hint+=shadow+Environment.NewLine;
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
    string path=MemberRule(child,rule,mon);
    bool hasStone=pick<6&&CanUseStone(path,mon);
    bool levelReady=pick<6&&NextLevelReady(mon,path);
    rule=EvolutionRule(child,rule,mon);
    string note=pick<6?EvolutionCheck(dex,child,mon,out met):"";
    if(GenderMismatch(rule,mon))note=UI.T("性别不符","wrong gender");
    else if(hasStone||gameGroup=="GXX"&&pick<6&&(child==196&&(stoneMask&64)!=0||child==197&&(stoneMask&128)!=0))note=UI.T("持有","in Bag");
    hint+=(branch==child||levelReady||hasStone?"› ":"")+species[child-1]+"  "+rule+(note==""?"":"  · "+note)+Environment.NewLine;
   }
   return hint+UI.T("点击查看进化路线","Click for evolution");
  }
  int coverageAbility;
  readonly int[] coverageMoves=new int[4],coverageTypes=new int[4];
  double CoverageFactor(int type,int defender,int first,int second){
   if(manualCoverage||generation<6)return MoveMatchup(type,manualCoverage?0:coverageAbility,defender,first,second);
   double best=0;
   for(int i=0;i<4;i++)if(coverageTypes[i]==type)
    best=Math.Max(best,AttackMatchup(coverageMoves[i],type,coverageAbility,defender,first,second));
   return best;
  }
  void CurrentCoverage(){
   manualCoverage=false;
   SyncCoverage(true);
  }
  bool TypelessDamage(int move){
   // Struggle, and the pre-Gen V versions of Future Sight, Beat Up and Doom Desire.
   return move==165||generation<5&&(move==248||move==251||move==353);
  }
  bool UsesTypeMultiplier(int move){
   return move>0&&!FixedDamage(move)&&!TypelessDamage(move);
  }
  void SyncCoverage(bool force){
   if(manualCoverage||page!=ViewPage.Coverage)return;
   var mon=ViewedMember;
   int mask=0,ability=0,next=0;
   if(includeAbility&&mon!=null){
    int skill=EffectiveAbility(mon);
    if(skill==104||skill==113||skill==163||skill==164)ability=skill;
   }
   for(int i=0;i<4;i++){
    int move=ScreenMove(i);
    int type=UsesTypeMultiplier(move)?MoveType(move,mon):-1;
    if(generation>=6&&(coverageMoves[i]!=move||coverageTypes[i]!=type)){
     coverageMoves[i]=move;coverageTypes[i]=type;force=true;
    }
    if(type<0||type>=(generation>=6?18:17)||(mask&(1<<type))!=0)continue;
    mask|=1<<type;
    if(next>=customTypes.Count){customTypes.Add(type);force=true;}
    else if(customTypes[next]!=type){customTypes[next]=type;force=true;}
    next++;
   }
   if(next<customTypes.Count){customTypes.RemoveRange(next,customTypes.Count-next);force=true;}
   if(!force&&ability==coverageAbility)return;
   coverageAbility=ability;
   BuildCoverage();
  }
  int coverageDrag=-1;
  Rectangle CoverageTrack(){
   if(!NdsRows||!coverageList||coverageGroups[coverageGroup].Count<=RowCount)return Rectangle.Empty;
   return new Rectangle(Width-15,expandedRows?59:149,11,expandedRows?150:60);
  }
  int CoverageLast{get{return Math.Max(0,coverageGroups[coverageGroup].Count-RowCount);}}
  Rectangle CoverageThumb(Rectangle track){
   int last=Math.Max(1,CoverageLast);
   int height=Math.Max(14,track.Height*RowCount/(last+RowCount));
   return new Rectangle(track.X+2,track.Y+(int)Math.Round((track.Height-height)*(double)coverageStart/last),7,height);
  }
  void SeekCoverage(int y){
   Rectangle track=CoverageTrack();
   if(track.IsEmpty||page!=ViewPage.Coverage||coverageDrag<0)return;
   int range=track.Height-CoverageThumb(track).Height;
   int last=CoverageLast;
   int position=Math.Max(0,Math.Min(range,y-track.Y-coverageDrag));
   int first=(int)Math.Round(position*(double)last/range);
   if(first==coverageStart)return;
   coverageAnchor=coverageStart=first;
   Invalidate();
  }
  // CoverageCalcScreen.lua: the GBA overview, add-type picker and Pokémon
  // matchups are separate screens. The single-type chart stays accessible.
  Rectangle CoverageCell(int index,int columns,int top,int height){
   int col=index%columns;
   int left=5+(Width-8)*col/columns,right=5+(Width-8)*(col+1)/columns;
   return new Rectangle(left,top+index/columns*height,right-left-2,height-2);
  }
  Rectangle CoverageSlot(int i){
   // The six overview slots use Ironmon's 3 × 2 layout. The quick
   // filters in Matchups can add more without losing earlier selections.
   if(customTypes.Count<=6)return CoverageCell(i,3,85,27);
   return CoverageCell(i,6,85,customTypes.Count>12?18:27);
  }
  int GbaCoverageHit(int x,int y){
   if(y<58){
    if(x>=Width-50)return 16;
    return coverageView==CoverageView.Summary&&x<85&&customTypes.Count!=0?130:-1;
   }
   if(coverageView==CoverageView.ChooseType){
    for(int i=0;i<17;i++)
     if(CoverageCell(i,3,60,28).Contains(x,y)&&!customTypes.Contains(i))return 100+i;
    return -1;
   }
   if(CoverageCell(0,3,58,25).Contains(x,y))return customTypes.Count<6?CoverageChoose:-1;
   if(CoverageCell(1,3,58,25).Contains(x,y))return 131;
   if(CoverageCell(2,3,58,25).Contains(x,y))return customTypes.Count>0?133:-1;
   for(int i=0;i<Math.Max(6,customTypes.Count);i++)
    if(CoverageSlot(i).Contains(x,y))return i<customTypes.Count?100+customTypes[i]:CoverageChoose;
   for(int i=0;i<6;i++)
    if(CoverageCell(i,6,160,42).Contains(x,y)&&coverageGroups[i].Count!=0)return 120+i;
   if(CoverageCell(0,2,205,28).Contains(x,y))return 132;
   if(CoverageCell(1,2,205,28).Contains(x,y))return CoverageChart;
   return -1;
  }
  void DrawGbaCoverage(Graphics g,Font font,Action<string,int,int,string> label,Action<int,int,int,int,string> box){
   const string white="FFFFFF",gold="FFE464",dim="B9B9C0";
   Action<Rectangle,string,string> center=(r,s,color)=>{
    int size=(int)Math.Ceiling(g.MeasureString(s,font,1000,StringFormat.GenericTypographic).Width);
    label(s,r.Left+(r.Width-size)/2,r.Top+(r.Height-15)/2,color);
   };
   Action<Rectangle,int,string,string> button=(r,hit,s,color)=>{
    box(r.X,r.Y,r.Width,r.Height,hit>=0&&hover==hit?"41414A":"29292F");
    center(r,s,hit>=0?color:dim);
   };
   label(UI.T("返回","Back"),Width-44,40,gold);
   if(coverageView==CoverageView.ChooseType){
    label(UI.T("请选择攻击属性","Select attack types"),8,40,white);
    for(int i=0;i<17;i++){
     Rectangle r=CoverageCell(i,3,60,28);
     bool picked=customTypes.Contains(i);
     box(r.X,r.Y,r.Width,r.Height,picked?"212123":hover==100+i?"41414A":"29292F");
     if(picked)label("✓",r.X+5,r.Y+5,dim);
     else box(r.X,r.Y,3,r.Height,colors[i]);
     if(!DrawTypeIcon(g,i,r.Left+(r.Width-32)/2,r.Top+7))center(r,typeNames[i],picked?dim:colors[i]);
    }
    return;
   }
   int count=customTypes.Count;
   label(UI.T("宝可梦 ›","Matchups ›"),8,40,count>0?gold:dim);
   center(new Rectangle(0,34,Width,23),pages[3],white);
   button(CoverageCell(0,3,58,25),count<6?CoverageChoose:-1,UI.T("+ 属性","+ Type"),gold);
   button(CoverageCell(1,3,58,25),131,UI.T("当前招式","Moves"),manualCoverage?white:gold);
   button(CoverageCell(2,3,58,25),count>0?133:-1,UI.T("清空","Clear"),white);
   for(int i=0;i<Math.Max(6,count);i++){
    var r=CoverageSlot(i);
    if(i>=count){button(r,CoverageChoose,i==count||r.Contains(memberPointer)?"+":"",dim);continue;}
    int type=customTypes[i];
    bool over=hover==100+type;
    box(r.X,r.Y,r.Width,r.Height,over?"41414A":"212123");
    if(count<=6){
     box(r.X,r.Y,3,r.Height,colors[type]);
     center(new Rectangle(r.Right-19,r.Y,18,r.Height),"×",over?gold:dim);
     r.Width-=14;
    }
    if(!DrawTypeIcon(g,type,r.Left+(r.Width-32)/2,r.Top+(r.Height-12)/2))center(r,typeNames[type],colors[type]);
   }
   label(UI.T("最佳攻击倍率","Best effectiveness"),7,141,dim);
   int totalCount=0;
   foreach(var group in coverageGroups)totalCount+=group.Count;
   string totalText=UI.T("宝可梦 ","Pokémon ")+totalCount;
   label(totalText,Width-7-(int)Math.Ceiling(g.MeasureString(totalText,font,1000,StringFormat.GenericTypographic).Width),141,dim);
   string[] factors={"0×","¼×","½×","1×","2×","4×"};
   for(int i=0;i<6;i++){
    int total=coverageGroups[i].Count;
    var r=CoverageCell(i,6,160,42);
    box(r.X,r.Y,r.Width,r.Height,hover==120+i?"41414A":"29292F");
    center(new Rectangle(r.X,r.Y+1,r.Width,17),factors[i],dim);
    center(new Rectangle(r.X,r.Y+18,r.Width,18),total==0?"—":total.ToString(),total==0?dim:i>3?"7CF65A":white);
   }
   button(CoverageCell(0,2,205,28),132,(finalOnly?"☑ ":"☐ ")+UI.T("最终进化","Final only"),finalOnly?gold:white);
   button(CoverageCell(1,2,205,28),CoverageChart,UI.T("属性表 ›","Types ›"),white);
  }
  int CoverageHit(int x,int y){
   if(GbaTracker&&!coverageList&&coverageView!=CoverageView.TypeChart)return GbaCoverageHit(x,y);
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
   if(CoverageTrack().Contains(x,y))return 137;
   if(y<211){
    int index=NdsRows?(expandedRows?(y-59)/15:(y-149)/20):(y-149)/31*6+col;
    if(index>=RowCount)return -1;
    return coverageStart+index<count?140+index:-1;
   }
   if(generation>=6&&x>=Width/2-60&&x<Width/2)return 133;
   if(NdsRows&&count>0&&x>=Width/3&&x<Width*2/3)return 136;
   if(x<Width/3&&(coverageStart>0||GbaTracker&&count>RowCount))return 134;
   if(x>=Width*2/3&&(coverageStart+RowCount<count||GbaTracker&&count>RowCount))return 135;
   return -1;
  }
  void CoverageClick(int hit){
   if(hit==137)return;
   if(hit>=140){
    coverageAnchor=coverageStart+hit-140;
    int key=coverageGroups[coverageGroup][coverageAnchor];
    jumpToForm=key;
    try{OpenDex("P",coverageData[key][0]);}finally{jumpToForm=0;}
    return;
   }
   if(hit==CoverageChoose)coverageView=CoverageView.ChooseType;
   else if(hit==CoverageChart)coverageView=CoverageView.TypeChart;
   else if(hit==136){expandedRows=!expandedRows;coverageStart=Math.Min(CoverageLast,coverageAnchor/RowCount*RowCount);}
   else if(hit==134||hit==135){
    int count=coverageGroups[coverageGroup].Count;
    coverageStart+=hit==134?-RowCount:RowCount;
    if(GbaTracker){
     if(coverageStart<0)coverageStart=Math.Max(0,count-1)/RowCount*RowCount;
     if(coverageStart>=count)coverageStart=0;
    }else coverageStart=Math.Max(0,Math.Min(NdsRows?CoverageLast:Math.Max(0,count-1)/RowCount*RowCount,coverageStart));
    coverageAnchor=coverageStart;
   }
   else if(hit==133){customTypes.Clear();manualCoverage=true;BuildCoverage();}
   else if(hit==132){
    finalOnly=!finalOnly;BuildCoverage();
    try{SavePanelOptions();}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   else if(hit==131)CurrentCoverage();
   else if(hit==130){
    coverageList=!coverageList;
     coverageView=CoverageView.Summary;
    // Like Ironmon, open a populated group. An explicit choice of an empty group stays put while browsing.
    if(GbaTracker&&coverageList&&coverageGroups[coverageGroup].Count==0){
     int group=Array.FindIndex(coverageGroups,rows=>rows.Count>0);
     if(group>=0){coverageGroup=group;coverageAnchor=coverageStart=0;}
    }
   }
   else if(hit>=120){coverageList=true;coverageGroup=hit-120;coverageAnchor=coverageStart=0;}
   else{
    manualCoverage=true;
    if(!customTypes.Remove(hit-100))customTypes.Add(hit-100);
    coverageView=CoverageView.Summary;
    BuildCoverage();
   }
   hover=-1;tip.SetToolTip(this,"");
   Invalidate();
  }
  bool CoveragePreview{
   get{
    if(manualCoverage||!PreviewingHidden(ViewedMember))return false;
    for(int i=0;i<4;i++)if(ScreenMove(i)==237)return true;
    return false;
   }
  }
  string CoverageTip(int hit){
   if(hit==137)return "";
   if(hit==CoverageChoose)return UI.T("请选择攻击属性","Select attack types");
   if(hit==CoverageChart)return UI.T("属性表","Types");
   if(hit==131&&CoveragePreview)return moves[237]+"  "+typeNames[ActualHiddenType(ViewedMember[3])]+Environment.NewLine+UI.T("试算","Preview")+"  "+typeNames[hiddenPreview];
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
    label(UI.T("‹ 筛选","‹ Filters")+(CoveragePreview?"  ~ ":"   ")+coverageFactors[coverageGroup]+"×   "+coverageGroups[coverageGroup].Count,8,39,gold);
    label(UI.T("返回","Back"),w-44,39,gold);
   }else{
    label(GbaTracker?UI.T("‹ 打击面","‹ Coverage"):UI.T("属性表","Types")+" ›",8,39,gold);
    label((CoveragePreview?"~":"")+UI.T("当前招式","Moves"),81,39,manualCoverage?dim:gold);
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
     string count=coverageGroups[i].Count>0?coverageGroups[i].Count.ToString():"—";
     label(names[i],x+cw/2-7,116,i<3?"FF6161":i>3?"7CF65A":white);
     label(count,x+cw/2-1-count.Length*3,131,coverageGroup==i?gold:white);
     if(coverageGroup==i)box(x,146,cw-2,2,gold);
    }
   }
   var rows=coverageGroups[coverageGroup];
   if(NdsRows){
    var track=CoverageTrack();
    int inset=track.Width;
    int step=expandedRows?15:20;
    for(int i=0;i<RowCount&&coverageStart+i<rows.Count;i++){
     int y=(expandedRows?59:149)+step*i,key=rows[coverageStart+i];
     var data=coverageData[key];
     box(4,y,w-8,step,hover==140+i?"41414A":i%2==0?"29292F":"212123");
     string title=species[data[0]-1]+FormSuffix(key);
     int limit=Math.Max(5,(w-inset-138)/(UI.English?7:13));
     if(title.Length>limit)title=title.Substring(0,limit-1)+"…";
     label(title,9,y+(step-15)/2,white);
     for(int j=0;j<2;j++){
      int type=data[2+j],x=w-inset-129+j*45;
      if(j==0&&type==data[3])continue;
      if(UI.English)DrawTypeIcon(g,type,x,y+(step-12)/2);
      else label(typeNames[type],x,y+(step-15)/2,colors[type]);
     }
     label(data[1].ToString(),w-inset-33,y+(step-15)/2,dim);
    }
    if(!track.IsEmpty){
     Rectangle thumb=CoverageThumb(track);
     box(track.X,track.Y,track.Width,track.Height,"141417");
     box(thumb.X,thumb.Y,thumb.Width,thumb.Height,hover==137||coverageDrag>=0?gold:"858593");
    }
   }else for(int i=0;i<12&&coverageStart+i<rows.Count;i++){
    int x=4+(w-8)*(i%6)/6,y=149+i/6*31;
    if(hover==140+i)box(x,y,(w-8)/6-2,31,"41414A");
    int key=rows[coverageStart+i];
    Sprite(g,book.slot[coverageData[key][0]],x+(w-8)/12-15,y,30,false,null,key);
   }
   if(rows.Count==0)label(customTypes.Count==0?UI.T("请选择攻击属性","Select attack types"):UI.T("该倍率下没有宝可梦","No matches at this multiplier"),12,169,dim);
   if(coverageStart>0||GbaTracker&&rows.Count>RowCount)label(UI.T("‹ 上一页","‹ Prev"),9,214,gold);
   if(generation>=6)label(UI.T("清空","Clear"),w/2-54,214,gold);
   if(rows.Count>0)label((NdsRows?(expandedRows?UI.T("收起 ","Less "):UI.T("展开 ","More ")):"")+(NdsRows?(coverageStart+1)+"–"+Math.Min(rows.Count,coverageStart+RowCount)+"/"+rows.Count:(coverageStart/RowCount+1)+" / "+((rows.Count+RowCount-1)/RowCount)),w/2-(NdsRows?36:generation>=6?0:20),214,white);
   if(coverageStart+RowCount<rows.Count||GbaTracker&&rows.Count>RowCount)label(UI.T("下一页 ›","Next ›"),w-63,214,gold);
  }
  readonly Image[] emptyTypes=new Image[17];
  static readonly int[][] growth=Array.ConvertAll(File.ReadAllLines(Asset("growth.txt")),s=>Array.ConvertAll(s.Split(),int.Parse));
  bool ShowLevelBar(int slot,int hit){
   return slot>=0&&slot<6&&(showExperience||hoverExperience&&hit==50);
  }
  int Experience(long[] mon,out long remaining){
   remaining=0;
   if(mon==null||mon.Length<32||mon[2]<1||mon[2]>100)return -1;
   int dex=int.Parse(stats[mon[0]-1].Split()[0]),level=(int)mon[2];
   if(dex<1||dex>=growth[0].Length)return -1;
   var curve=growth[growth[0][dex]];
   if(mon[31]<curve[level]||mon[31]>curve[100]||level<100&&mon[31]>=curve[level+1])return -1;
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
    if(form>0&&form<32&&(generation>=6?formNames.ContainsKey(VariantKey(dex,(int)form)):dex==487||dex==492)&&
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
  int multiFoeColumns;
  int FirstFoe{get{return slots[6]!=null?6:slots[7]!=null?7:slots[8]!=null?8:-1;}}
  bool PartyMember(int i){return i>=0&&i<6&&slots[i]!=null&&!IsPartyEgg(i);}
  int PartyLead{get{
   int fallback=-1;
   for(int i=0;i<6;i++){
    if(!PartyMember(i))continue;
    if(!NdsRows||slots[i][10]>0)return i;
    if(fallback<0)fallback=i;
   }
   return Math.Max(0,fallback);
  }}
  long[] LeadMember{get{int i=PartyLead;return PartyMember(i)?slots[i]:null;}}
  int FirstAlly{get{return PartyMember(lead)?lead:PartyMember(partner)?partner:PartyMember(thirdPartner)?thirdPartner:PartyLead;}}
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
   if(generation!=5||pinnedFoe!=null||(!ordinaryTriple&&slots[8]==null)||move<=0||move>=ranges5.Length)return "";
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
  string MoveHoverText(int hit){
     string msg=UI.T("查看招式","Move details");
     if(detail<0)msg=BuildDexHint("M",ScreenMove(hit-10),msg,NdsRows);
     else msg=UI.T("返回招式","Back to moves");
     int hoveredMove=ScreenMove(hit-10);
     if(TrackingFoe&&hoveredMove>0&&!AllMovesObserved(ViewedMember)&&MoveMayBeReplaced(DisplayMoves(ViewedMember),hit-10,ViewedMember))
      msg=UI.T("* 可能已替换","* Possibly replaced")+Environment.NewLine+msg;
     if(detail<0&&SameTypeBonus(hoveredMove,ViewedMember))msg=UI.T("本系加成 · 威力栏显示基础或当前威力，未计入加成","STAB applies · Listed power excludes this bonus")+Environment.NewLine+msg;
     string targets=detail<0?TargetHint(hoveredMove,hit-10):"";
     if(targets!="")msg=targets+Environment.NewLine+msg;
     string range=detail<0?TripleRange(hoveredMove):"";
     if(range!="")msg=UI.T("三打射程 · ","Triple range · ")+range+Environment.NewLine+msg;
     if(hoveredMove==237&&PreviewingHidden(ViewedMember))msg=HiddenHint()+Environment.NewLine+msg;
     return msg;
  }
  Point? detailPointer;
  string DetailHoverText(int hit){
   string msg=UI.T("打开图鉴","Open Pokédex");
   if(hit==48){
      int selectedMove=ScreenMove(detail);
      msg=DexHint("M",selectedMove,msg);
      string targets=TargetHint(selectedMove,detail);
      if(targets!="")msg=targets+Environment.NewLine+msg;
   }else{
     int slot=hit-TargetRowHit;
     var target=ViewedTarget(slot);
     if(target==null)return "";
     var rows=MoveTargets(ScreenMove(detail),detail);
     int row=rows.FindIndex(line=>line.slot==slot);
     if(row<0)return "";
     msg=rows[row].Describe()+Environment.NewLine+DefenseHint(target)+Environment.NewLine+msg;
     if(slot>=6&&CanFocusFoe)msg+=Environment.NewLine+(focusedFoe==slot?UI.T("中键恢复全部目标","Middle-click for all targets"):UI.T("中键仅计算此目标","Middle-click to focus target"));
   }
   if(ScreenMove(detail)==237&&PreviewingHidden(ViewedMember))msg=HiddenHint()+Environment.NewLine+msg;
   return msg;
  }
  void RefreshMoveHover(){
   if(detailPointer.HasValue){
    var pointer=detailPointer.Value;
    int hit=page==ViewPage.Home&&ViewedMember!=null&&detail>=0&&!bagOpen&&!statsOpen&&ScreenMove(detail)>0?Hit(pointer.X,pointer.Y):-1;
    if(hit!=48&&(hit<TargetRowHit||hit>=TargetRowHit+9))hit=-1;
    if(hit!=hover){hover=hit;Invalidate();}
    string text=hit<0?"":DetailHoverText(hit);
    if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    if(detail<0||page!=ViewPage.Home)detailPointer=null;
    return;
   }
   if(hover<10||hover>13)return;
   if(page!=ViewPage.Home||ViewedMember==null||detail>=0||bagOpen||statsOpen||ScreenMove(hover-10)<=0){
    HideMoveGrid();hover=-1;tip.SetToolTip(this,"");return;
   }
   string message=MoveHoverText(hover);
   if(NdsRows){SetMoveGrid(ScreenMove(hover-10),message,hover-10);return;}
   if(tip.GetToolTip(this)!=message)tip.SetToolTip(this,message);
  }
  int focusedFoe=-1;
  int FoeColumns{get{return multiFoeColumns>0?multiFoeColumns:ordinaryTriple||slots[8]!=null?3:ordinaryDouble||slots[7]!=null?2:1;}}
  bool CanFocusFoe{get{return (generation==4||generation==5||CubeStats)&&pinnedFoe==null&&FoeColumns>1&&FirstFoe>=0;}}
  void FocusFoe(int slot){
   if(!CanFocusFoe||slot>=6&&(slot>8||slots[slot]==null))return;
   focusedFoe=slot;
   if(tabPointer>=0)RefreshTabHover();
   else if(detailPointer.HasValue||hover>=10&&hover<=13)RefreshMoveHover();
   else{hover=-1;tip.SetToolTip(this,"");}
   Invalidate();
  }
  static bool FaintedTarget(long[] target){
   return target!=null&&target[4]>0&&target[10]==0;
  }
  int TargetSlot(int index){
   if(pick<6&&focusedFoe>=6&&CanFocusFoe)return index==0?focusedFoe:-1;
   if(pick>=6&&HideFirstFight)return -1;
   if(pinnedFoe!=null&&pick<6)return index==0?6:-1;
   return pick<6?6+index:index==0?lead:index==1?partner:thirdPartner;
  }
  int TargetCount{
   get{
    if(multiFoeColumns>0&&pick<6&&focusedFoe<6&&pinnedFoe==null)return multiFoeColumns;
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
  int EffectiveWeatherType{
   get{
    if(weatherElement==0||FirstFoe<0||(lead<0&&partner<0&&thirdPartner<0)||
       SuppressesWeather(lead)||SuppressesWeather(partner)||SuppressesWeather(thirdPartner)||
       SuppressesWeather(6)||SuppressesWeather(7)||SuppressesWeather(8))return 0;
    return weatherElement;
   }
  }
  string MoveAccuracy(int move,long[] user,string original){
   // As for moves with no accuracy check, "-" does not promise a hit on an unreachable target.
   if(variablePower&&(hoenn||kanto||generation==4||generation==5)){
    if(move==87||(move==542&&generation==5)){
     int weather=EffectiveWeatherType;
     if(weather==10)return "-";
     if(weather==9)return "50";
    }
    if(move==59&&generation>=4&&EffectiveWeatherType==14)return "-";
   }
   if(!variablePower||!(hoenn||kanto||generation==4||generation==5)||(FirstFoe<0&&pinnedFoe==null)||!OneHitKO(move))
    return original=="0"?"-":original;
   var values=new string[TargetCount];
   for(int i=0;i<values.Length;i++){
    int slot=TargetSlot(i);
    var target=ViewedTarget(slot);
    if(target==null||FaintedTarget(target)||OutOfReach(move,slot)){values[i]="—";continue;}
    long delta=user[2]-target[2];
    values[i]=delta<0||SturdyBlocks(EffectiveAbility(user),target)?"×":Math.Min(100,30+delta).ToString();
   }
   return Array.TrueForAll(values,v=>v==values[0])?values[0]:String.Join("/",values);
  }
  bool variablePower=true,enemyVitalsPower,nearMaxFriendshipPower=true;
  // Ironmon MoveData markers describe the dependency without exposing a hidden value.
  string PowerMarker(int move){
   if(!GbaTracker&&generation!=4&&generation!=5)return null;
   switch(move){
    case 67:case 447:return "WT";
    case 175:case 179:return "<HP";
    case 216:return ">FR";
    case 218:return "<FR";
    case 217:case 222:return "RNG";
    case 237:return "VAR";
    case 251:return generation==5?"VAR":null;
    case 284:case 323:case 378:case 462:return ">HP";
    case 360:return "<SP";
    case 363:return "BRY";
    case 374:return "ITM";
    case 376:return "<PP";
    case 386:return "STA";
    case 484:case 535:return ">WT";
    case 486:return ">SP";
    case 515:return "HP";
    default:return null;
   }
  }
  bool trackedFoeMoves;
  bool TrackingFoe{get{return trackedFoeMoves&&(GbaTracker||NdsRows)&&pick>=6;}}
  bool TrackedOpponent(long[] mon){
   return (GbaTracker||NdsRows)&&trackedFoeMoves&&mon!=null&&(mon==pinnedFoe||Array.IndexOf(slots,mon)>=6);
  }
  // Keep collecting live observations without changing a locked list or its age markers.
  List<HistoryEntry> pinnedMoves,pinnedIndividual;
  List<HistoryEntry> DisplayMoves(long[] mon){
   if(mon==pinnedFoe)return pinnedMoves;
   List<HistoryEntry> rows;
   return foeMoves.TryGetValue(mon[0],out rows)?rows:null;
  }
  int ScreenMove(int index){return ListedMove(ViewedMember,index,TrackingFoe);}
  // The name list spans all generations. The game's own table also has
  // holes, notably the unused slot between Gen III and Shadow moves.
  bool HasMoveData(long id){
   return id>0&&id<=info.Length&&id<moves.Length&&!String.IsNullOrEmpty(info[id-1])&&!String.IsNullOrEmpty(moves[id]);
  }
  int ListedMove(long[] mon,int index,bool tracked){
   if(mon==null||index<0||index>=4)return 0;
   if(!tracked||AllMovesObserved(mon)){
    long id=mon[12+index*2];
    return HasMoveData(id)?(int)id:0;
   }
   var rows=DisplayMoves(mon);
   return rows!=null&&index<rows.Count?rows[index].id:0;
  }
  string ScreenPP(long[] mon,int index,string basePP){
   if(!TrackingFoe)return DisplayMovePP(mon,index,basePP,pick>=6);
   return TrackedPP(mon,ScreenMove(index),basePP);
  }
  string TrackedPP(long[] mon,int move,string basePP){
   if(actualPP&&move>0)for(int i=0;i<4;i++)
    if(mon[12+2*i]==move&&mon[13+2*i]>=0)return mon[13+2*i].ToString();
   return basePP;
  }
  string DisplayMovePP(long[] mon,int index,string basePP,bool enemy){
   return enemy&&!actualPP?basePP:mon[13+index*2].ToString();
  }
  string MovePower(int move,long[] mon,int index,string original){
   if(CubeStats&&move>354)return original=="0"?"-":original;
   // ndstracker's MainScreen handles the player's Return before the
   // variable-damage toggle. Its Frustration label remains a marker.
   if(NdsRows&&pick<6&&nearMaxFriendshipPower&&(move==216||move==218)){
    if(mon.Length<=30||mon[30]<0||mon[30]>255)return "—";
    return move==216&&mon[30]>=250?(mon[30]*2/5).ToString():PowerMarker(move);
   }
   if(!variablePower)return PowerMarker(move)??(original=="0"?"-":original);
   // A species record is not evidence of this opponent's Hidden Power.
   if(move==237&&(TrackedOpponent(mon)||GbaTracker&&!ValidHiddenIvs(mon)))return PowerMarker(move);
   if(move==67&&GbaTracker&&pick<6){
    // Ironmon Utils.calculateWeightBasedDamage uses zero for unidentified ghosts.
    if(ghostLevel>0&&pinnedFoe==null)return "0";
    if(FirstFoe<0&&ghostLevel==0)return PowerMarker(move);
   }
   if(pick>=6&&!enemyVitalsPower&&(move==175||move==179||move==284||move==323||move==216||move==218))
    return PowerMarker(move)??"—";
   if((move==175||move==179||move==284||move==323)&&(mon[4]<=0||mon[10]<=0||mon[10]>mon[4]))return "—";
   if(move==311&&EffectiveWeatherType!=0)return "100";
   if(move==512&&generation>=5){
    // Suppressing an item's effects does not empty the held-item slot.
    if(mon.Length<=20||mon[20]<0||pick>=6&&(!showItem||hideValues))return "—";
    return mon[20]==0?"110":original;
   }
   if(move==263){
    int status=Status(mon);
    return status==1||status==4||status==5?"140":original;
   }
   bool targetHP=generation>=4&&generation<=7&&(move==362||move==378||move==462);
   if(targetHP||WeightMove(move)||move==386||move==265||move==358||move==474||move==506){
    int power;
    if(!int.TryParse(original,out power))power=0;
    int user=WeightMove(move)?Weight(mon):0;
    var powers=new string[TargetCount];
    for(int i=0;i<powers.Length;i++){
     int slot=TargetSlot(i);
     var target=ViewedTarget(slot);
     // MainScreen retains MoveData's marker outside battle. Empty battle columns stay blank.
     if(NdsRows&&target==null&&powers.Length==1&&pick<6&&FirstFoe<0){
      // Fixed-base moves (Brine, Hex, etc.) still have a public base power.
      powers[i]=PowerMarker(move)??(power>0?original:"—");
      continue;
     }
     if((target==null&&powers.Length>1)||FaintedTarget(target)||OutOfReach(move,slot)){powers[i]="—";continue;}
     if(targetHP){
      // NDS MoveUtils.calculateWringCrushDamage uses the defender's HP.
      if(target==null||target[4]<=0||target[10]<=0||target[10]>target[4])powers[i]="—";
      else if(move==362)powers[i]=target[10]*2<=target[4]&&power>0?(power*2).ToString():original;
      else if(generation>=6){
       // Showdown Wring Out / Crush Grip: quantize HP before scaling power.
       long fraction=4096*target[10]/target[4];
       powers[i]=Math.Max(1,(12000*fraction+2047)/409600).ToString();
      }else{
       long rounded=(120*target[10]+target[4]/2)/target[4];
       powers[i]=(generation==4?rounded+1:Math.Max(1,rounded)).ToString();
      }
     }
     else if(move==386){
      // MoveUtils.calculatePunishmentPower falls back to base power for
      // a known opponent without stages. Reject partial or corrupt stages.
      powers[i]=NdsRows&&target!=null&&target.Length<=32?"60":StagePower(target,true);
     }
     else if(WeightMove(move))powers[i]=WeightPower(move,user,target==null?0:Weight(target));
     else{
      int condition=Status(target);
      bool boost=move==265?condition==1:move==358?condition==2:
       move==474?condition==5:condition>=1&&condition<=5;
      if(boost&&(move==265||move==358)&&BehindSubstitute(target))boost=false;
      powers[i]=boost&&power>0?(power*2).ToString():original;
     }
    }
    return Array.TrueForAll(powers,v=>v==powers[0])?powers[0]:String.Join("/",powers);
   }
   switch(move){
    case 500:return StagePower(mon,false);
    case 175:case 179:
     // Match MoveUtils.calculateLowHPBasedDamage on DS and Utils on GBA.
     if(generation==4||generation==5){
      double percent=(double)mon[10]/mon[4]*100;
      return percent<4.17?"200":percent<10.42?"150":percent<20.83?"100":percent<35.42?"80":percent<68.75?"40":"20";
     }
     long hp=48*mon[10]/mon[4];
     return hp<=1?"200":hp<=4?"150":hp<=9?"100":hp<=16?"80":hp<=32?"40":"20";
    case 284:case 323:return Math.Max(1,(150*mon[10]+mon[4]/2)/mon[4]).ToString();
    case 216:case 218:
     if(GbaTracker&&pick<6&&!friendshipReadiness)return PowerMarker(move);
     if(mon.Length<=30||mon[30]<0||mon[30]>255)return "—";
     long friendshipPower=Math.Max(1,(move==216?mon[30]:255-mon[30])*2/5);
     if((hoenn||kanto)&&nearMaxFriendshipPower&&friendshipPower<100)return move==216?">FR":"<FR";
     return friendshipPower.ToString();
    case 237:return hideValues&&pick>=6?"—":HiddenStrength(mon[3]).ToString();
    case 376:
     // NDS MainScreen passes the same public PP to the list and variable damage.
     long pp;
     if(pick>=6&&(!actualPP||TrackingFoe)){
      if(!NdsRows||move>info.Length||!long.TryParse(ScreenPP(mon,index,info[move-1].Split()[2]),out pp))return PowerMarker(move)??"—";
     }else pp=mon[13+index*2];
     if(pp<0)return PowerMarker(move)??"—";
     return pp==0?"0":pp==1?"200":pp==2?"80":pp==3?"60":pp==4?"50":"40";
   }
   return PowerMarker(move)??(original=="0"?"-":original);
  }
  // Item ids are shared by the DS and 3DS games. Type indices use the panel order.
  static readonly int[] plateTypes={9,10,12,11,14,1,3,4,2,13,6,5,7,15,16,8};
  static readonly int[] driveTypes={10,12,9,14};
  bool SameTypeBonus(int move,long[] mon){
   if(move<1||move>info.Length||mon==null||generation!=3&&FirstFoe<0&&pinnedFoe==null)return false;
   // Fixed damage, OHKO, recoil-only and typeless attacks ignore STAB.
   if(!UsesTypeMultiplier(move))return false;
   int type=MoveType(move,mon);
   if(type<0||type>=18)return false;
   var data=MemberData(mon);
   return type==data[2]||type==data[3];
  }
  // NDS Tracker PokemonData.TYPE_LIST order. Keep the simulated type
  // local to the displayed moves; never rewrite IVs or persisted records.
  static readonly int[] hiddenOrder={6,16,15,12,1,9,2,7,11,4,14,3,13,5,8,10};
  const int HiddenPrev=95,HiddenNext=96;
  readonly Timer hiddenLabelTimer=new Timer{Interval=1500};
  int hiddenPreview;
  void EndHiddenLabel(){
   hiddenLabelTimer.Stop();
   if(hiddenPreview==0)hiddenOwner=null;
   Invalidate();
  }
  string HiddenMoveLabel(long[] mon,int type){
   bool preview=PreviewingHidden(mon);
   if(hiddenLabelTimer.Enabled&&SameEncounter(hiddenOwner,mon))
    return (preview?UI.T("试算·","~ "):"")+typeNames[type];
   return (preview?"~":"")+moves[237];
  }
  long[] hiddenOwner;
  static bool ValidHiddenIvs(long[] mon){
   return mon!=null&&mon.Length>3&&mon[3]>=0&&mon[3]<=0x3fffffff;
  }
  static int ActualHiddenType(long iv){
   int bits=0;
   for(int j=0;j<6;j++)bits|=(int)((iv>>(j*5))&1)<<j;
   return 1+bits*15/63;
  }
  bool PreviewingHidden(long[] mon){
   return NdsRows&&hiddenPreview>0&&pick<6&&(page==ViewPage.Home||page==ViewPage.Coverage)&&mon==ViewedMember&&SameEncounter(hiddenOwner,mon);
  }
  string HiddenHint(){
   var mon=ViewedMember;
   int actual=ActualHiddenType(mon[3]);
   return moves[237]+"  "+typeNames[actual]+Environment.NewLine+
    (PreviewingHidden(mon)?UI.T("试算","Preview")+"  "+typeNames[hiddenPreview]+Environment.NewLine:"")+
    UI.T("左键切换属性，右键恢复","Left-click to cycle, right-click to reset");
  }
  void CycleHidden(int step){
   var mon=ViewedMember;
   int actual=ActualHiddenType(mon[3]);
   int pos=Array.IndexOf(hiddenOrder,PreviewingHidden(mon)?hiddenPreview:actual);
   int next=step==0?actual:hiddenOrder[(pos+step+hiddenOrder.Length)%hiddenOrder.Length];
   hiddenPreview=next==actual?0:next;
   hiddenLabelTimer.Stop();
   hiddenOwner=step==0?null:mon;
   if(step!=0)hiddenLabelTimer.Start();
   tip.SetToolTip(this,HiddenHint());
   Invalidate();
  }
  int MoveElement(int id,long[] mon,string baseType){
   long item=mon.Length>20&&(InactiveEffects(mon)&2)==0?mon[20]:0;
   if(id==311&&GbaTracker)return variablePower?EffectiveWeatherType:0;
   if(id==311&&(generation==4||generation==5))return EffectiveWeatherType;
   if(id==449&&generation>=4){
    if(item>=298&&item<=313)return plateTypes[item-298];
    if(generation>=6&&item==644)return 17;
   }
   if(id==546&&generation>=5&&item>=116&&item<=119)return driveTypes[item-116];
   if(id==718&&generation==7&&item>=904&&item<=920)return (int)item-903;
   if(id==237){
    if(GbaTracker&&!ValidHiddenIvs(mon)||TrackedOpponent(mon)||hideValues&&(mon==pinnedFoe||Array.IndexOf(slots,mon)>=6))return -1;
    return PreviewingHidden(mon)?hiddenPreview:ActualHiddenType(mon[3]);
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
  const int BagItemHit=700;
  static bool BagItemRow(int hit){return hit>=BagItemHit&&hit<BagItemHit+6;}
  int BagItemAt(int hit){
   int row=bagPage*6+hit-BagItemHit;
   return bagOpen&&bag!=null&&BagItemRow(hit)&&row<bagRows.Count?bagRows[row]:-1;
  }
  int bagPage,bagFilter;
  int BagPages{get{return Math.Max(1,(bagRows.Count+5)/6);}}
  bool CanPageBag(int step){
   return BagPages>1&&(GbaTracker||(step<0?bagPage>0:bagPage+1<BagPages));
  }
  readonly List<int> bagRows=new List<int>();
  int partyReturnSlot=-1;
  Rectangle PartyCard(int index){
   int column=index%3;
   return new Rectangle(5+column*(Width-6)/3,55+index/3*89,(column+1)*(Width-6)/3-column*(Width-6)/3-4,86);
  }
  static void DrawPartyHealth(Action<int,int,int,int,string> box,long[] mon,int x,int y,int width,int height){
   box(x,y,width,height,"111113");
   long maximum=mon[4],current=Math.Min(mon[10],maximum);
   if(current<=0)return;
   // TeamViewArea uses the HP ratio before rounding the bar to pixels.
   string ink=current*2>=maximum?"7CF65A":current*5>=maximum?"FFE464":"FF6161";
   box(x,y,(int)Math.Max(1,current*width/maximum),height,ink);
  }
  int PartyAbility(long[] mon){
   return ds?(int)mon[11]:MemberData(mon)[4+mon[11]];
  }
  int PartyCardHit(int x,int y){
   for(int i=0;i<6;i++){
    var card=PartyCard(i);
    if(!card.Contains(x,y))continue;
    var mon=slots[i];
    if(mon==null||IsPartyEgg(i))return -1;
    int dx=x-card.Left,dy=y-card.Top;
    if(dy>=16&&dy<48){
     if(dx<34)return 220+i;
     if(dx<66)return 226+i;
    }
    if(dy>=70&&PartyAbility(mon)>0)return 232+i;
    return 30+i;
   }
   return -1;
  }
  string PokerusText(long[] mon){
   if(mon==null||mon.Length<=21||mon[21]<=0||mon[21]>255)return "";
   return (mon[21]&15)>0?UI.T("宝可病毒","Pokérus"):UI.T("已痊愈","Cured");
  }
  string PartyCaption(int hit){
   int index=hit<36?hit-30:(hit-220)%6;
   var mon=slots[index];
   if(mon==null||IsPartyEgg(index))return "";
   if(hit>=232){
    int id=PartyAbility(mon);
    return id>0&&id<=abilities.Length?EffectLabel(mon,1,abilities[id-1]):"";
   }
   if(hit>=226)return pages[2];
   string name=MemberName(index,mon,MemberData(mon)[0]);
   if(hit>=220)return name;
   string caption=name+"   HP "+mon[10]+"/"+mon[4];
   string infection=PokerusText(mon);
   if(infection!="")caption+="   "+infection;
   string shadow=ShadowHint(mon);
   if(shadow!="")caption+=Environment.NewLine+shadow;
   int skill=PartyAbility(mon);
   if(skill>0&&skill<=abilities.Length)caption+=Environment.NewLine+EffectLabel(mon,1,abilities[skill-1]);
   if(showItem&&mon.Length>20&&mon[20]>0)caption+="   "+EffectLabel(mon,2,Item(mon[20]));
   for(int i=12;i<20;i+=2){
    long move=mon[i];
    if(HasMoveData(move))
     caption+=Environment.NewLine+moves[move]+"    PP "+mon[i+1];
   }
   return caption;
  }
  bool GbaTracker{get{return hoenn||kanto;}}
  int BagTabs{get{return GbaTracker?5:4;}}
  int BagHit(int column){
   if(GbaTracker&&column==4)return 89;
   return 80+(GbaTracker&&column>=2?5-column:column);
  }
  string BagTab(int index){return index==4?"Battle":UI.T("全部|HP|状态|PP","All|HP|Status|PP").Split('|')[index];}
  bool BattleItem(long id){return GbaTracker&&(id>=39&&id<=41||id>=73&&id<=79);}
  void AddBattleItems(string contents){
   long[] pairs;
   if(!GbaTracker||contents==null||bag==null||!Numbers(contents.Substring(4).Split(' '),out pairs)||pairs.Length%2!=0)return;
   var seen=new HashSet<long>();
   for(int at=3;at<bag.Length;at+=3)seen.Add(bag[at]);
   var merged=new List<long>(bag);
   for(int i=0;i<pairs.Length;i+=2){
    long id=pairs[i],qty=pairs[i+1];
    if(!BattleItem(id)||qty<=0||qty>999||!seen.Add(id))continue;
    merged.Add(id);merged.Add(qty);merged.Add(0);
   }
   merged[2]=(merged.Count-3)/3;
   bag=merged.ToArray();
  }
  bool ConfusedAlly(long[] mon){
   if(generation!=5&&confusedAllies==0)return false;
   int slot=Array.IndexOf(slots,mon);
   if(slot<0||slot>=6)return false;
   int column=BattleColumn(slot);
   long[] live;
   if(column<0||!liveBattlers.TryGetValue(mon,out live)||live[0]!=slot||live[1]!=mon[1])return false;
   if(generation==5)return (InactiveEffects(mon)&64)!=0;
   return (GbaTracker?live.Length>=6:generation==4&&live.Length==17)&&(confusedAllies&(1<<column))!=0;
  }
  bool HelpfulBagItem(int at,long[] mon){return HelpfulInCategory(at,mon,bagFilter);}
  bool HelpfulInCategory(int at,long[] mon,int category){
   if((!GbaTracker&&!NdsRows)||mon==null||mon[10]<=0||mon[4]<mon[10]||bag[at+1]<=0)return false;
   long id=bag[at],value=bag[at+2];
   if(category==1){
    long amount=value<0?mon[4]*(-value)/8:value;
    return amount>0&&3*(mon[4]-mon[10])>=2*amount;
   }
   if(category==3){
    for(int i=12;i<=18;i+=2)
     if(mon[i]>0&&mon[i]!=166&&mon[i+1]>=0&&mon[i+1]<=1)return true;
   }
   if(category==4)return id==40&&ConfusedAlly(mon)||id==39&&Status(mon)==2;
   if(category!=2)return false;
   bool fullCure=NdsRows?id==23||id==27||id==36||id==42||id==54||id==157||generation==5&&id==591:
    id==19||id==23||id==32||id==38||id==141;
   if((fullCure||id==(NdsRows?156:140))&&ConfusedAlly(mon))return true;
   int status=Status(mon);
   if(status<1||status>5)return false;
   if(fullCure)return true;
   if(NdsRows)return id==23-status||id==(status<=2?148+status:156-status);
   switch(status){
    case 1:return id==18||id==133;
    case 2:return id==17||id==134;
    case 3:return id==16||id==137;
    case 4:return id==15||id==136;
    default:return id==14||id==135;
   }
  }
  long BagRank(int at){
   long id=bag[at],value=bag[at+2];
   if(value!=0)return value<0?51000-value:50000+value;
   if(BattleItem(id))return 20000;
   if(PPKind(id)!=0)return 30000;
   return id==23||id==32||id==38||id==141?40002:40001;
  }
  int PPKind(long id){
   int first=ds?38:34;
   if(id==(ds?154:138))return 1;
   return id>=first&&id<first+4?(int)id-first+1:0;
  }
  // ndstracker/constants/ItemData.lua. Full Restore appears in both tabs, once in All.
  static readonly int[] healingOrder={23,24,158,162,208,159,163,161,160,35,25,33,32,31,26,34,30,43,17,504,134,155};
  static readonly int[] statusOrder={23,591,27,36,42,157,54,19,152,156,153,20,219,149,22,18,151,21,150};
  int BagKind(int at){
   return BattleItem(bag[at])?4:bag[at+2]!=0?1:PPKind(bag[at])!=0?3:2;
  }
  int NdsBagOrder(int at,int filter){
   int kind=filter==0?BagKind(at):filter;
   int id=(int)bag[at];
   int index=kind==1?Array.IndexOf(healingOrder,id):kind==2?Array.IndexOf(statusOrder,id):PPKind(id);
   return kind*10000+(index<0?999:index);
  }
  void FillBagRows(int filter,List<int> rows){
   rows.Clear();
   if(bag!=null)for(int at=3;at<bag.Length;at+=3){
    int kind=BagKind(at);
    if(filter==0||filter==kind||(filter==2&&bag[at]==(ds?23:19)))rows.Add(at);
   }
   if(NdsRows)rows.Sort((a,b)=>{
    int diff=NdsBagOrder(a,filter)-NdsBagOrder(b,filter);
    return diff!=0?diff:a-b;
   });
   if(GbaTracker)rows.Sort((left,right)=>{
    int order=BagRank(right).CompareTo(BagRank(left));
    return order!=0?order:bag[left].CompareTo(bag[right]);
   });
  }
  void FilterBag(int filter){
   bagFilter=filter;
   FillBagRows(filter,bagRows);
   bagPage=Math.Min(bagPage,Math.Max(0,(bagRows.Count-1)/6));
  }
  string BagEffect(int at){
   long v=bag[at+2],id=bag[at];
   if(BattleItem(id))return id==39?UI.T("唤醒","Sleep"):id==40?UI.T("解混乱","Confusion"):"";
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
   if(NdsRows&&id==219)return UI.T("着迷","Infatuated");
   if(berry==7)return UI.T("解混乱","Confusion");
   return NdsRows?UI.T("解状态","All"):UI.T("解状态","Status");
  }
  ToolTip bagGrid;
  bool bagGridActive;
  const int HealHit=67,CureHit=68;
  int previewBagPage,previewFilter;
  static int PreviewFilter(int hit){return hit==HealHit?1:hit==CureHit?2:hit==7?0:-1;}
  bool HasBagSummary{get{return showBag&&bag!=null&&(NdsRows||bag[2]>0)&&pick>=0&&pick<6;}}
  long NdsHealingTotal(long maxHp,bool asHp){
   if(maxHp<=0||bag==null)return 0;
   double total=0;
   for(int at=3;at<bag.Length;at+=3){
    if(BagKind(at)!=1)continue;
    long value=bag[at+2];
    double amount=value<0?-value*12.5*(asHp?maxHp/100.0:1.0):
     asHp?value:Math.Min(100.0,value*100.0/maxHp);
    total+=amount*bag[at+1];
   }
   return (long)Math.Floor(total+0.5);
  }
  int previewBagX;
  int CureLeft(long[] member){return Width-122-(PokerusText(member)==""?0:58)-68;}
  int BagSummaryHit(int x,long[] member){
   if(!NdsRows)return 7;
   if(x<6||x>=CureLeft(member)+68)return -1;
   if(x<38||CureLeft(member)<90)return 7;
   return x>=CureLeft(member)?CureHit:HealHit;
  }
  readonly List<int> previewBagRows=new List<int>();
  void HideBagGrid(){
   bagGridActive=false;
   previewBagPage=0;
   previewBagRows.Clear();
   if(bagGrid==null||bagGrid.GetToolTip(this).Length==0)return;
   if(IsHandleCreated)bagGrid.Hide(this);
   bagGrid.SetToolTip(this,"");
  }
  int previewCapacity=6;
  int BagGridPages{get{return Math.Max(1,(previewBagRows.Count+previewCapacity-1)/previewCapacity);}}
  int BagGridStart{get{return previewBagPage*previewCapacity;}}
  Size BagGridSize(){
   return new Size(282,32+21*Math.Max(1,Math.Min(previewCapacity,previewBagRows.Count-BagGridStart)));
  }
  // Keep the entire category visible if it fits. When paging, align with the six-row bag.
  int BagCapacity(int available,int count){
   int rows=Math.Max(1,(available-32)/21);
   return rows>=count?Math.Max(1,count):rows<6?rows:rows/6*6;
  }
  Rectangle BagPlacement(Rectangle bounds,Point cursor,int count){
   int above=cursor.Y-12-bounds.Top,below=bounds.Bottom-cursor.Y-20;
   int height=32+21*Math.Max(1,count);
   bool top=above>=height||above>=below;
   int capacity=BagCapacity(top?above:below,count);
   height=32+21*capacity;
   int x=Math.Max(bounds.Left,Math.Min(cursor.X-141,bounds.Right-282));
   int y=top?cursor.Y-12-height:cursor.Y+20;
   return new Rectangle(x,Math.Max(bounds.Top,Math.Min(y,bounds.Bottom-height)),282,height);
  }
  void SetBagGrid(int step,int hit){
   int filter=PreviewFilter(hit);
   if(filter<0){HideBagGrid();return;}
   if(filter!=previewFilter){previewBagPage=0;previewFilter=filter;}
   FillBagRows(filter,previewBagRows);
   if(ViewedMember==null){HideBagGrid();return;}
   bool visible=IsHandleCreated&&Visible;
   Rectangle placement=Rectangle.Empty;
   if(visible){
    Point cursor=MousePosition,local=PointToClient(cursor);
    visible=ClientRectangle.Contains(local)&&Hit(local.X,local.Y)==hit;
    if(visible)placement=BagPlacement(Screen.FromPoint(cursor).WorkingArea,cursor,previewBagRows.Count);
   }
   int start=BagGridStart;
   previewCapacity=visible?(placement.Height-32)/21:6;
   previewBagPage=(Math.Min(start/previewCapacity,BagGridPages-1)+step+BagGridPages)%BagGridPages;
   bagGridActive=true;
   if(tip.GetToolTip(this).Length!=0)tip.SetToolTip(this,"");
   if(bagGrid==null){
    bagGrid=new ToolTip{OwnerDraw=true,UseAnimation=false,UseFading=false,AutoPopDelay=30000};
    bagGrid.Popup+=(o,e)=>{if(!bagGridActive)e.Cancel=true;else e.ToolTipSize=BagGridSize();};
    bagGrid.Draw+=(o,e)=>DrawBagGrid(e.Graphics);
   }
   var lines=new List<string>{(previewBagPage+1)+" / "+BagGridPages,BagTab(filter)};
   if(previewBagRows.Count==0)lines.Add(UI.T("暂无此类道具","No items in this category"));
   for(int i=BagGridStart;i<Math.Min(BagGridStart+previewCapacity,previewBagRows.Count);i++){
    int at=previewBagRows[i];
    lines.Add(Item(bag[at])+" × "+bag[at+1]+"    "+BagEffect(at)+(HelpfulInCategory(at,ViewedMember,filter==0?BagKind(at):filter)?" *":""));
   }
   string hint=String.Join(Environment.NewLine,lines);
   if(bagGrid.GetToolTip(this)==hint)return;
   bagGrid.SetToolTip(this,hint);
   if(visible){
    if(placement.Bottom<MousePosition.Y)placement.Y+=placement.Height-BagGridSize().Height;
    bagGrid.Show(hint,this,PointToClient(placement.Location),30000);
   }
  }
  void DrawBagGrid(Graphics g){
   if(!bagGridActive||ViewedMember==null||bag==null)return;
   var size=BagGridSize();
   bool previous=drawingPartyTheme;
   drawingPartyTheme=PreparePartyTheme();
   try{
    using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel))
    using(var pen=new Pen(PanelColor("97979C"))){
     g.Clear(PanelColor("212123"));
     g.DrawRectangle(pen,0,0,size.Width-1,size.Height-1);
     var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
     Action<string,int,int,int,string,bool> text=(s,x,y,w,c,right)=>TextRenderer.DrawText(g,s,font,new Rectangle(x,y,w,20),PanelColor(c),flags|(right?TextFormatFlags.Right:0));
     if(previewBagRows.Count==0)text(UI.T("暂无此类道具","No items in this category"),9,26,260,"97979C",false);
     text(BagTab(previewFilter),9,2,110,"FFE464",false);
     if(BagGridPages>1)text(UI.T("滚轮切换","Scroll to switch"),122,2,108,"97979C",true);
     text((previewBagPage+1)+" / "+BagGridPages,230,2,41,"FFFFFF",true);
     g.DrawLine(pen,7,23,274,23);
     for(int i=0;i<previewCapacity&&BagGridStart+i<previewBagRows.Count;i++){
      int at=previewBagRows[BagGridStart+i],kind=previewFilter==0?BagKind(at):previewFilter,y=26+21*i;
      string ink=HelpfulInCategory(at,ViewedMember,kind)?"7CF65A":"FFFFFF";
      text(BagTab(kind),9,y,40,"97979C",false);
      text(Item(bag[at]),52,y,94,ink,false);
      text(BagEffect(at),148,y,80,"97979C",false);
      text("× "+bag[at+1],230,y,41,ink,true);
     }
    }
   }finally{drawingPartyTheme=previous;}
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
  static int MoveHistoryEdge(bool english){return english?57:42;}
  // Match the history opened by this header. Direct mode is per individual.
  bool MoreEnemyMoves{
   get{
    if(!GbaTracker||pick<6||ViewedMember==null)return false;
    List<HistoryEntry> rows;
    return (TrackingFoe?foeMoves.TryGetValue(ViewedMember[0],out rows):history.TryGetValue(Identity(ViewedMember),out rows))&&rows.Count>4;
   }
  }
  int MoveProgressEdge{get{return MoveHistoryEdge(UI.English)+(MoreEnemyMoves?8:0);}}
  string HpInk(long[] mon){
   if(mon[10]*5<=mon[4])return "FF6161";
   return GbaTracker&&pick<6&&mon[10]*2<=mon[4]?"FFE464":"FFFFFF";
  }
  readonly System.Drawing.Text.PrivateFontCollection fonts=new System.Drawing.Text.PrivateFontCollection();
  readonly System.Collections.Generic.Dictionary<int,Image> sprites=new System.Collections.Generic.Dictionary<int,Image>();
  readonly string[] types="NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK FAIRY UNKNOWN".Split();
  readonly string[] typeNames=UI.T("一般 格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶 妖精 未知",
   "Normal Fighting Flying Poison Ground Rock Bug Ghost Steel Fire Water Grass Electric Psychic Ice Dragon Dark Fairy Unknown").Split();
  readonly string[] colors="C5C2B9 FF896C B2C1FF DC94FF F1CC87 D4B76B C7DB68 BD9BF7 CADAE7 FF8866 76BFFF 83E398 FFE470 FF8EBD 93ECEB B39AFF C5AAA1 FFA4D3 C5C5C5".Split();
  readonly long[][] slots=new long[9][];
  readonly Image[] trainerBalls=new Image[2];
  bool TrainerStrip{get{return pick>=6&&pinnedFoe==null&&opposingTrainer>0&&trainerBalls[0]!=null;}}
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
   if(CubeStats)return mon.Length==36?GbaStatus(mon[35]):0;
   bool hasForm=mon.Length==34||mon.Length==41;
   if(!hasForm&&mon.Length!=33&&mon.Length!=40)return 0;
   long raw=mon[mon.Length-(hasForm?2:1)];
   if(generation>=5)return raw>=1&&raw<=5?(int)raw:0;
   return GbaStatus(raw);
  }
  static int GbaStatus(long raw){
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
  bool StageView{get{return (hoenn||kanto||generation>=4)&&page==ViewPage.Home&&!bagOpen&&!statsOpen&&HasStages(ViewedMember);}}
  const int AccEvaWidth=51;
  bool AccEvaVisible{get{return NdsRows&&showAccEva&&pick>=0&&pick<6&&StageView;}}
  static string StageText(long raw){return (raw-6).ToString("+0;-0;0");}
  static string StageHint(long[] mon,int index){
   return UI.T("攻击 防御 特攻 特防 速度 命中 闪避","Attack Defense Sp.Atk Sp.Def Speed Accuracy Evasion").Split()[index]+" "+StageText(mon[32+index]);
  }
  // A bench member has no battle stages. Keep the validated wild encounter accessible.
  bool CatchFooter{get{return catchState!=null&&page==ViewPage.Home&&!statsOpen&&!bagOpen&&ViewedMember!=null&&!StageView;}}
  bool FullWidthFooter{get{
   int section=CurrentFooter;
   return section==0||section==2||section==3;
  }}
  bool BadgeView{get{return !StageView&&!CatchFooter&&!(FullWidthFooter&&badgeLayout==0)&&mask>=0&&badgeStyle!=2&&page==ViewPage.Home&&!bagOpen&&!statsOpen&&ViewedMember!=null;}}
  Rectangle BadgeBody(Graphics g){
   const int top=33;
   int left=0,right=Width,upper=top,bottom=TrackerHeight;
   if(!BadgeView)return new Rectangle(0,top,Width,Footer-top);
   // Steps, routes and post-battle progress share the unscaled footer.
   // Reserve their full width for both rendering and pointer mapping.
   if(FullWidthFooter)bottom=Footer;
   int badgeHeight=bottom-top;
   int sets=TwoRegions&&badgeRegion<2?2:1;
   int spacing=ds&&generation<=5&&badgeSpacer?5:0;
   int layout=badgeLayout;
   if(sets==1&&layout>=4)layout=layout==4?2:1;
   for(int row=0;row<sets;row++){
    int side=layout==4?2+row:layout==5?1-row:layout;
    bool vertical=side>=2;
    int size=vertical?18:sets==1?20:16;
    int x=0,y=top;
    switch(side){
     case 0:bottom-=size;y=bottom;bottom-=spacing;break;
     case 1:y=upper;upper+=size+spacing;break;
     case 2:x=left;left+=size+spacing;break;
     case 3:right-=size;x=right;right-=spacing;break;
    }
    if(g==null)continue;
    int zone=!TwoRegions?0:badgeRegion==4?(kantoUnlocked?1:0):(badgeRegion+row)%2;
    int extent=vertical?badgeHeight:Width;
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
  bool fieldRowHovered;
  string FieldRowHint(int row,int hit){
   string text=fieldEffects[row];
   if(hit>FieldAbilityHit&&hit<=FieldAbilityHit+abilities.Length)
    text+=Environment.NewLine+UI.T("特性","Ability")+" · "+abilities[hit-FieldAbilityHit-1];
   if(hit>=1000&&hit<SourceHit)text+=Environment.NewLine+UI.T("查看招式 · ","Move details · ")+moves[hit-1000];
   return text;
  }
  void RefreshFieldHover(){
   if(!fieldRowHovered)return;
   int x=memberPointer.X,y=memberPointer.Y;
   int row=page==ViewPage.Battle&&dexPanel==null&&optionsPanel==null?FieldEffectAt(BodyPoint(x,y).Y):-1;
   fieldRowHovered=row>=0;
   hover=fieldRowHovered?Hit(x,y):-1;
   Cursor=hover<0?Cursors.Default:Cursors.Hand;
   string text=fieldRowHovered?FieldRowHint(row,hover):"";
   if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
  }
  int FieldEffectAt(int y){
   if(fieldPage<=0||y<66||y>=204)return -1;
   int index=(fieldPage-1)*6+(y-66)/23;
   return EffectRow(index);
  }
  Point BodyPoint(int x,int y){
   if(y<33||!BadgeView)return new Point(x,y);
   return BadgePoint(x,y,BadgeBody(null));
  }
  Point BadgePoint(int x,int y,Rectangle r){
   if(!r.Contains(x,y)){
    if(y>=Footer&&y<TrackerHeight&&x>=0&&x<Width&&FullWidthFooter)return new Point(x,y);
    return new Point(-1,-1);
   }
   return new Point((x-r.Left)*Width/r.Width,33+(y-r.Top)*(Footer-33)/r.Height);
  }
  readonly ToolTip tip=new ToolTip();
  int pick,mask,lead=-1,detail=-1,hover=-1;
  string last;
  readonly string recordRoot;
  sealed class HistoryEntry{
   public readonly int id;
   readonly string caption;
   public int lastLevel;
   int low,high;
   public string text{get{return low==0?caption:"Lv."+low+(high>low?"–"+high:"")+"    "+caption;}}
   public HistoryEntry(int key,string caption){id=key;this.caption=caption;}
   public HistoryEntry Snapshot(){return (HistoryEntry)MemberwiseClone();}
   public bool SeenAt(int level){
    if(level<1||level>100)return false;
    bool changed=lastLevel!=level;
    lastLevel=level;
    if(low==0||level<low)low=level;
    if(level>high)high=level;
    return changed;
   }
   public override string ToString(){return text;}
  }
  readonly Dictionary<string,List<HistoryEntry>> history=new Dictionary<string,List<HistoryEntry>>();
  readonly List<HistoryEntry> seen=new List<HistoryEntry>();
  bool speciesHistory;
  bool CanGroupMoves{get{return NdsRows&&page==ViewPage.History&&pick>=6&&ViewedMember!=null;}}
  readonly Dictionary<long,List<HistoryEntry>> foeMoves=new Dictionary<long,List<HistoryEntry>>();
  // NDS BattleHandlerBase.checkEnemyPP records only moves with spent PP.
  // The old TSV format left field 5 at zero. Never infer usage from missing PP.
  readonly int[] baseMovePP;
  // GBA member() supplies live PP. Keep per-battler evidence across switches
  // but never use a previous fight or a log replay as the baseline.
  readonly Dictionary<string,long[]> previousMoves=new Dictionary<string,long[]>();
  readonly Dictionary<string,HashSet<long>> usedThisFight=new Dictionary<string,HashSet<long>>();
  readonly Dictionary<string,int> lastReportedMove=new Dictionary<string,int>();
  void ClearBattleMoves(){previousMoves.Clear();usedThisFight.Clear();lastReportedMove.Clear();}
  bool AllMovesObserved(long[] mon){
   HashSet<long> known;
   if(!GbaTracker||!usedThisFight.TryGetValue(Identity(mon),out known)||known.Count<4)return false;
   for(int i=12;i<20;i+=2)if(!known.Contains(mon[i]))return false;
   return true;
  }
  int reportedGbaMove;
  int ObserveGbaMoves(long[] mon){
   string key=Identity(mon);
   long[] before;
   previousMoves.TryGetValue(key,out before);
   previousMoves[key]=mon;
   int priorReport;
   lastReportedMove.TryGetValue(key,out priorReport);
   lastReportedMove[key]=reportedGbaMove;
   int used=0;
   for(int i=12;i<20;i+=2){
    long move=mon[i],pp=mon[i+1];
    if(move<=0||move==165||move>=baseMovePP.Length)continue;
    if((move!=reportedGbaMove||move==priorReport)&&(before==null||before[i]!=move||pp<0||
       before[i+1]<=pp||before[i+1]>baseMovePP[move]*8/5))continue;
    HashSet<long> known;
    if(!usedThisFight.TryGetValue(key,out known))usedThisFight[key]=known=new HashSet<long>();
    known.Add(move);
    used|=1<<((i-12)/2);
   }
   return used;
  }
  int ObservedMoveMask(long[] mon){
   if(loadingLog)return mon[5]>=0&&mon[5]<16?(int)mon[5]:0;
   if(GbaTracker)return ObserveGbaMoves(mon);
   int mask=0;
   for(int slot=0;slot<4;slot++){
    long move=mon[12+2*slot],pp=mon[13+2*slot];
    if(move>0&&move<baseMovePP.Length&&pp>=0&&pp<baseMovePP[move])mask|=1<<slot;
   }
   return mask;
  }
  // A repeated snapshot may be a real move reappearing after another encounter.
  // Keep snapshot deduplication, but replay changes to the four displayed moves.
  int RepeatedMoves(long[] mon,int used,long[] before){
   List<HistoryEntry> rows;
   if(!foeMoves.TryGetValue(mon[0],out rows))return used;
   int changed=0;
   for(int slot=0;slot<4;slot++){
    int i=12+2*slot;
    if((used&(1<<slot))==0||mon[i]<=0||mon[i]>=moves.Length)continue;
    if(NdsRows&&before!=null&&before[2]==mon[2]&&before[i]==mon[i]&&before[i+1]==mon[i+1])continue;
    int at=rows.FindIndex(r=>r.id==mon[i]);
    if(at<0||at>=4||rows[at].lastLevel!=mon[2])changed|=1<<slot;
   }
   return changed;
  }
  void ReplayMoveEvent(string[] fields){
   Guid id;
   long[] values;
   if(!(GbaTracker||NdsRows)||fields.Length!=3||!Guid.TryParseExact(fields[1],"N",out id)||
      !Numbers(fields[2].Split(' '),out values)||values.Length!=6||
      values[0]<1||values[0]>stats.Length||stats[values[0]-1]=="0"||values[1]<1||values[1]>100)return;
   var mon=new long[20];
   mon[0]=values[0];mon[2]=values[1];
   int mask=0;
   for(int i=0;i<4;i++){
    long move=values[i+2];
    if(move<0||move>=moves.Length||GbaTracker&&move==165)return;
    if(move!=0){mask|=1<<i;mon[12+i*2]=move;}
   }
   string line="U\t"+id.ToString("N")+"\t"+String.Join(" ",values);
   if(mask==0||!logged.Add(line))return;
   orderedLog.Add(line);
   TrackSpeciesMoves(mon,mask);
  }
  void TrackSpeciesMoves(long[] mon,int used){
   if(used==0)return;
   List<HistoryEntry> rows;
   if(!foeMoves.TryGetValue(mon[0],out rows))foeMoves[mon[0]]=rows=new List<HistoryEntry>(4);
   for(int i=12;i<20;i+=2){
    if((used&(1<<((i-12)/2)))==0||mon[i]<=0||mon[i]>=moves.Length)continue;
    int id=(int)mon[i];
    if(GbaTracker&&id==165)continue;
    var row=rows.Find(r=>r.id==id);
    if(row==null){
     row=new HistoryEntry(id,moves[id]);
     if(GbaTracker)rows.Insert(0,row);
     else if(rows.Count==4){rows.RemoveAt(3);rows.Insert(0,row);}
     else rows.Add(row);
    }
    else if(GbaTracker&&rows.IndexOf(row)>=4){rows.Remove(row);rows.Insert(0,row);}
    if(row.SeenAt((int)mon[2]))speciesRevision++;
   }
  }
  // NDS MoveUtils.getStars: equal observation levels have the same rank.
  bool MoveMayBeReplaced(List<HistoryEntry> rows,int index,long[] mon){
   var row=rows[index];
   mon=HistoryMember(mon);
   if(row.lastLevel<=1||KnowsMove(mon,row.id))return false;
   LearnHeader(LearnKey(mon),(int)mon[2]);
   return ReplacedByLevel(rows,index,(int)mon[2],moveLevels);
  }
  static bool ReplacedByLevel(List<HistoryEntry> rows,int index,int currentLevel,List<int> levels){
   var row=rows[index];
   if(row.lastLevel<=1||row.lastLevel>=currentLevel)return false;
   int rank=1;
   foreach(var other in rows)if(other.lastLevel<row.lastLevel)rank++;
   foreach(int level in levels)if(level>row.lastLevel&&level<=currentLevel&&--rank==0)return true;
   return false;
  }
  List<HistoryEntry> HistoryRows(){
   if(page==ViewPage.Seen)return seen;
   List<HistoryEntry> rows;
   if(SpeciesMoveList){
    rows=DisplayMoves(ViewedMember);
    if(rows==null)return new List<HistoryEntry>();
    return rows;
   }
   if(pinnedFoe!=null&&ViewedMember==pinnedFoe)return pinnedIndividual??new List<HistoryEntry>();
   if(ViewedMember!=null&&history.TryGetValue(Identity(ViewedMember),out rows))return rows;
   return new List<HistoryEntry>();
  }
  bool GbaSpeciesHistory{get{return IronHistory&&TrackingFoe&&ViewedMember!=null;}}
  bool IronHistory{get{return GbaTracker&&page==ViewPage.History;}}
  int HistorySize{get{return IronHistory?7:6;}}
  int HistoryPitch{get{return IronHistory?17:22;}}
  int HistoryTop{get{return IronHistory?87:63;}}
  void DrawMoveLevels(Graphics g,Font font,Action<string,int,int,string> label,Action<int,int,int,int,string> box,long[] mon){
   const string dim="B9B9C0",green="7CF65A",gold="FFE464";
   LearnHeader(LearnKey(mon),(int)mon[2]);
   int count=moveLevels.Count;
   if(count==0){label(UI.T("暂无升级招式","No level-up moves"),10,61,dim);return;}
   int columns=count<=12?count:(count+1)/2;
   int left=7,space=Width-2*left;
   for(int i=0;i<count;i++){
    int col=i%columns,x=left+space*col/columns,end=left+space*(col+1)/columns;
    int y=(count<=12?60:53)+16*(i/columns);
    int level=moveLevels[i];
    bool next=upcoming==level;
    string value=level.ToString();
    int width=(int)Math.Ceiling(g.MeasureString(value,font,Width,StringFormat.GenericTypographic).Width);
    box(x,y,end-x-1,15,hover==51||next?"41414A":"lowerBox");
    label(value,x+(end-x-width)/2,y,next?gold:level<=mon[2]?green:dim);
   }
  }
  bool SpeciesMoveList{get{return GbaSpeciesHistory||CanGroupMoves&&speciesHistory;}}
  // Both trackers already store the four visible species moves in screen order.
  // Individual and encounter logs append new entries at the end.
  int HistoryIndex(int count,int row){return SpeciesMoveList?scroll+row:count-1-scroll-row;}
  int HistoryLink(int row){
   var entries=HistoryRows();
   int i=HistoryIndex(entries.Count,row);
   return row>=0&&row<HistorySize&&i>=0&&i<entries.Count?entries[i].id:0;
  }
  static bool KnowsMove(long[] mon,int move){
   for(int i=12;i<20;i+=2)if(mon[i]==move)return true;
   return false;
  }
  readonly HashSet<string> encountered=new HashSet<string>();
  int scroll;
  static bool SameEncounter(long[] a,long[] b){
   return a!=null&&b!=null&&a[0]==b[0]&&a[1]==b[1]&&a[3]==b[3]&&
    (a.Length>=30&&b.Length>=30?a[29]==b[29]:a.Length<30&&b.Length<30);
  }
  int ShinyKind(long[] mon){
   if(mon==null||mon.Length<30)return -1;
   return PidShinyKind(mon[1],mon[29]);
  }
  int PidShinyKind(long pid,long trainer){
   long xor=pid^trainer;
   int value=(int)((xor^(xor>>16))&65535);
   return value==0?2:value<(generation>=6?16:8)?1:0;
  }
  bool IsShiny(long[] mon){return ShinyKind(mon)>0;}
  string RecordShiny(long[] mon){
   int kind=ShinyKind(mon);
   return kind<0?"—":kind==2?UI.T("方块","Square"):kind==1?UI.T("星星","Star"):UI.T("否","No");
  }
  string Identity(long[] mon){
   return mon[0]+"-"+mon[1].ToString("X8")+"-"+(mon[3]<0?"?":mon[3].ToString("X8"))+"-"+(mon.Length<30?"?":mon[29].ToString("X8"));
  }
  static string IvText(long packed){
   return packed<0?"—":String.Join("/",Array.ConvertAll(shifts,n=>((packed>>n)&31).ToString()));
  }
  readonly Dictionary<string,long[]> records=new Dictionary<string,long[]>();
  const int FavoriteStart=241;
  int StartupFavorite(int index){
   if(!GbaTracker||page!=ViewPage.Home||ViewedMember!=null||HidePartyBody||index<0||index>=3)return 0;
   foreach(int slot in bookmarks)if(index--==0)return slot;
   return 0;
  }
  Rectangle FavoriteBounds(int index){
   int cell=(Width-16)/3;
   return new Rectangle(8+index*cell,44,cell-3,42);
  }
  int FavoriteDex(int hit){
   int slot=StartupFavorite(hit-FavoriteStart);
   return slot==0?0:int.Parse(stats[slot-1].Split()[0]);
  }
  readonly HashSet<int> bookmarks=new HashSet<int>();
  void ToggleBookmark(int id){
   if(!bookmarks.Add(id))bookmarks.Remove(id);
   WriteMarks();Invalidate();
  }
  // ndstracker IconDrawer.lua
  // TrackerScreen.LogViewerQuickAccess and Constants.PixelImages.MAGNIFYING_GLASS.
  static readonly byte[] routePin={60,126,231,195,195,231,126,126,60,60,24,24};
  // Only narrow the route when all matching slots agree, including static encounters.
  string fishingMethod,terrainMethod;
  string WildRouteMethod(int dex,int level){
   if(currentRoute<=0||currentRoute>routes.Count)return null;
   string method=null;
   bool ambiguous=false,terrainMatch=false,rodMatch=false;
   foreach(var entry in routes[currentRoute-1].entries){
    int low,high;
    if(entry.Length<6||entry[0]!="W"||entry[3]!=dex.ToString()||
       !int.TryParse(entry[4],out low)||!int.TryParse(entry[5],out high)||level<low||level>high)continue;
    // The conditional Route 119 table also contains the ordinary fish.
    // A rod alone cannot tell us that those were caught on a Feebas tile.
    if(entry[2].EndsWith(FeebasSuffix,StringComparison.Ordinal)){
     if(dex==349&&fishingMethod!=null&&entry[2]==fishingMethod+FeebasSuffix)return entry[2];
     continue;
    }
    if(fishingMethod==entry[2])return fishingMethod;
    terrainMatch|=entry[2]==terrainMethod;
    rodMatch|=entry[2].EndsWith(" Rod");
    if(method!=null&&method!=entry[2])ambiguous=true;
    method=entry[2];
   }
   if(fishingMethod!=null)return null;
   if(terrainMatch&&!rodMatch)return terrainMethod;
   return ambiguous?null:method;
  }
  bool WildRouteLink{
   get{return GbaTracker&&pick==6&&catchState!=null&&opposingTrainer==0&&pinnedFoe==null&&
    currentRoute>0&&currentRoute<=routes.Count&&routes[currentRoute-1].entries.Exists(e=>e[0]=="W");}
  }
  static readonly int[] routeLens={224,272,520,520,520,272,232,6,7,3};
  Rectangle RouteShortcut(long[] member){
   if(!GbaTracker||pick>=6||member==null||routes.Count==0)return Rectangle.Empty;
   int right=Width-122-(PokerusText(member)==""?0:58);
   return right<116?Rectangle.Empty:new Rectangle(right-22,111,22,23);
  }
  void DrawRouteShortcut(Graphics g,Rectangle area,string color){
   using(var ink=new SolidBrush(PanelColor(color)))
    for(int y=0;y<10;y++)for(int x=0;x<10;x++)
     if((routeLens[y]&(512>>x))!=0)g.FillRectangle(ink,area.Left+6+x,area.Top+6+y,1,1);
  }
  // NDS Tracker IconDrawer.LOCKED / UNLOCKED, MSB first.
  const int PinHit=69;
  static readonly byte[] lockedIcon={0,48,72,72,252,252,252,252,252,252};
  static readonly byte[] unlockedIcon={0,48,72,8,252,132,132,132,132,252};
  bool PinVisible{get{return (NdsRows||CubeStats)&&allowPin&&pick>=6&&cubePreview==null&&ViewedMember!=null&&page==ViewPage.Home&&!bagOpen&&!statsOpen;}}
  string PinHint(){return pinnedFoe==null?UI.T("锁定对手快照","Lock opponent"):UI.T("解除锁定，返回实时数据","Resume live data");}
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
  bool loadingLog,recordReadFailed;
  readonly HashSet<string> logged=new HashSet<string>();
  readonly List<string> orderedLog=new List<string>();
  // Tracker.TrackEncounter (GBA) counts a party position once per battle.
  // BattleHandlerBase (NDS) logs each new entrant, even a returning PID.
  // The individual log cannot reconstruct either count from PP changes.
  sealed class Sighting {
   internal int species,level;
   internal long stamp;
   internal string identity,kind;
  }
  sealed class SpeciesVisits {
   internal int wild,trainer,total,last;
   internal long stamp;
   internal void Finish(Sighting entry){
    if(entry.stamp<stamp)return;
    last=entry.level;stamp=entry.stamp;
   }
  }
  // Preserve the last known level in old, PID-only logs. They have no
  // per-entry records, so do not infer a count from their rows.
  readonly Dictionary<int,int> levelBySpecies=new Dictionary<int,int>();
  readonly Dictionary<int,int> encounterForms=new Dictionary<int,int>();
  readonly Dictionary<int,int> observedForms=new Dictionary<int,int>(3);
  void EncounterForm(int dex,int form,string token){
   if(!ds||dex<1||dex>stats.Length||stats[dex-1]=="0"||form<0||form>=32)return;
   int key=VariantKey(dex,form);
   string[] names;
   if(form>0&&!formNames.ContainsKey(key)&&
      (!appearanceNames.TryGetValue(dex,out names)||form>=names.Length||String.IsNullOrEmpty(names[form])))return;
   int previous;
   encounterForms.TryGetValue(dex,out previous);
   if(token==null&&previous==form)return;
   string line="F\t"+(token??Guid.NewGuid().ToString("N"))+"\t"+dex+" "+form;
   if(!logged.Add(line))return;
   if(form==0)encounterForms.Remove(dex);else encounterForms[dex]=form;
   orderedLog.Add(line);AppendRecord(line);
   speciesRevision++;
  }
  readonly Dictionary<int,SpeciesVisits> visits=new Dictionary<int,SpeciesVisits>();
  readonly Sighting[] onField=new Sighting[3];
  readonly Sighting[] gbaBattle=new Sighting[6];
  string[] pinnedVisit;
  bool showVisits;
  const int VisitHit=620;
  static readonly byte[] visitIcon={60,66,145,145,141,129,66,60};
  static readonly byte[] liveIcon={0,32,96,254,99,35,3,0};
  void ResetVisits(){
   visits.Clear();levelBySpecies.Clear();encounterForms.Clear();pinnedVisit=null;
   speciesRevision++;
   Array.Clear(onField,0,onField.Length);Array.Clear(gbaBattle,0,gbaBattle.Length);
  }
  void CountVisit(Sighting entry,string kind,string token){
   if(!logged.Add("S\t"+token))return;
   SpeciesVisits summary;
   if(!visits.TryGetValue(entry.species,out summary))visits[entry.species]=summary=new SpeciesVisits();
   summary.total++;
   speciesRevision++;
   if(kind=="W")summary.wild++;
   if(kind=="T")summary.trainer++;
   // A replay is historical. Live visits only update the previous level
   // upon departure (NDS) or after the battle ends (GBA).
   if(loadingLog)summary.Finish(entry);
   string line="S\t"+token+"\t"+entry.stamp+"\t"+entry.species+"\t"+entry.level+"\t"+kind;
   orderedLog.Add(line);AppendRecord(line);
  }
  void ReplayVisit(string[] fields){
   Guid id;
   var entry=new Sighting();
   if(fields.Length!=6||!Guid.TryParseExact(fields[1],"N",out id)||id==Guid.Empty||
      !long.TryParse(fields[2],out entry.stamp)||entry.stamp<=0||entry.stamp>DateTime.MaxValue.Ticks||
      !int.TryParse(fields[3],out entry.species)||entry.species<1||entry.species>stats.Length||stats[entry.species-1]=="0"||
      !int.TryParse(fields[4],out entry.level)||entry.level<1||entry.level>100||
      !(NdsRows&&fields[5]=="N"||GbaTracker&&(fields[5]=="W"||fields[5]=="T")))return;
   CountVisit(entry,fields[5],id.ToString("N"));
  }
  void TrackVisits(int active,string kind){
   if(FirstFoe<0&&active<0&&partner<0&&thirdPartner<0){
    // Ignore empty/error snapshots. A valid party must return to the field.
    if(LeadMember==null)return;
    foreach(var entry in GbaTracker?gbaBattle:onField)
     if(entry!=null)visits[entry.species].Finish(entry);
    Array.Clear(onField,0,onField.Length);Array.Clear(gbaBattle,0,gbaBattle.Length);
    return;
   }
   if(GbaTracker&&(kind==null||ghostLevel>0))return;
   for(int i=0;i<onField.Length;i++){
    var mon=slots[6+i];
    var previous=onField[i];
    // The raw enemy buffer can survive a battle or contain a disguised
    // party member. Only use independently validated live positions.
    if(mon!=null&&(!liveBattlers.ContainsKey(mon)||mon[3]<0))continue;
    var original=HistoryMember(mon);
    string identity=mon!=null?Identity(original):null;
    int position=i==0?enemyLeft-1:enemyRight-1;
    if(previous!=null&&previous.identity==identity&&(!GbaTracker||previous==gbaBattle[position]))continue;
    if(previous!=null&&NdsRows){visits[previous.species].Finish(previous);speciesRevision++;}
    onField[i]=null;
    if(mon==null)continue;
    if(GbaTracker&&gbaBattle[position]!=null&&gbaBattle[position].identity==identity){
     onField[i]=gbaBattle[position];continue;
    }
    var entry=new Sighting{species=(int)original[0],level=(int)original[2],identity=identity,kind=kind,stamp=DateTime.UtcNow.Ticks};
    onField[i]=entry;
    if(GbaTracker)gbaBattle[position]=entry;
    CountVisit(entry,NdsRows?"N":kind,Guid.NewGuid().ToString("N"));
   }
  }
  string VisitHint(){
   var lines=VisitText(pick);
   if(lines==null)return "";
   if(showVisits)return showItem?UI.T("携带道具 · 特性","Held item · Ability"):UI.T("特性","Ability");
   return String.Join(Environment.NewLine,lines);
  }
  string[] VisitText(int slot){
   if(slot<6||slot>8)return null;
   if(pinnedFoe!=null)return pinnedVisit;
   var entry=onField[slot-6];
   var mon=slots[slot];
   if(entry==null||mon==null||!liveBattlers.ContainsKey(mon)||entry.identity!=Identity(HistoryMember(mon)))return null;
   var v=visits[entry.species];
   string count=NdsRows?UI.T("遇见记录  ","Total seen  ")+v.total:
    entry.kind=="W"?UI.T("野生  ","Seen (Wild)  ")+Math.Min(999,v.wild):
    UI.T("训练家  ","Seen (Trainer)  ")+Math.Min(999,v.trainer);
   string last=UI.T("上次  ",NdsRows?"Last level  ":"Last seen  ")+(v.last==0?"—":"Lv."+v.last);
   return new[]{count,last};
  }
  void ResetObservedHistory(){
   encounterStats=new[]{new EncounterStats(),new EncounterStats()};
   records.Clear();history.Clear();foeMoves.Clear();seen.Clear();encountered.Clear();
   encounterForms.Clear();levelBySpecies.Clear();
   speciesRevision++;
  }
  void SwitchLog(string key){
   string file=key==null?null:Path.Combine(recordRoot,key+".tsv");
   if(recordFile==file)return;
   if(logChanging!=null)logChanging();
   if(NdsRows){branchTrainer=0;observedBranch=null;branchRevision++;}
   ResetVisits();
   Array.Clear(pendingOrigins,0,pendingOrigins.Length);
   ClearPadStat();previousPad=-1;
   focusedFoe=-1;pinnedFoe=null;pinnedMoves=pinnedIndividual=null;pinnedStats=null;pinnedBattle=pinnedOriginal=null;
   firstFightStarted=firstFightComplete=false;
   ResetObservedHistory();
   wildLog.Clear();wildIdentities.Clear();wildByMap.Clear();wildByMethod.Clear();previewRoute=0;routePreviews.Clear();routeCards.Clear();HideRouteGrid();
   ClearBattleMoves();speciesHistory=false;marks.Clear();bookmarks.Clear();logged.Clear();orderedLog.Clear();logError="";
   trainerEndFrame=null;trainerBattleRoute=0;
   ReadRepel(null);stepsBase=0;footerPage=1;recordFile=file;last=null;scroll=0;
   recordReadFailed=false;RememberChoices();
   if(file!=null&&File.Exists(file))ReadRecords(file,false);
  }
  void ReadRecords(string file,bool merge){
   if(merge&&String.Equals(file,recordFile,StringComparison.OrdinalIgnoreCase))return;
   // A merge is a replay too. Preserve unknown ability markers and never
   // append rows while reading. Publish one replacement after a complete read.
   if(recordReadFailed)return;
   try{
    WithRecordLock(()=>{
     string[] lines=File.ReadAllLines(file);
     if(merge)RefreshSharedRecords();
     ReplayRows(lines,merge);
     if(merge&&recordFile!=null)CommitRecords();
     else RememberChoices();
     logError="";
    });
   }
   catch(IOException e){recordReadFailed=!merge;logError=e.Message;return;}
   catch(UnauthorizedAccessException e){recordReadFailed=!merge;logError=e.Message;return;}
   if(merge){
    speciesRevision++;
    if(refreshSpecies!=null)refreshSpecies();
    Invalidate();
   }
  }
  void ReplayRows(string[] lines,bool merge){
   loadingLog=true;
   try{
    foreach(var line in lines){
     if(logged.Contains(line)||wildLog.Contains(line))continue;
     var fields=line.Split('\t');
     if(fields[0]=="RIVAL"){
      int trainer;
      if(!merge&&fields.Length==2&&int.TryParse(fields[1],out trainer))RememberBranch(trainer,true);
      continue;
     }
     if(fields[0]=="S"){ReplayVisit(fields);continue;}
     if(fields[0]=="F"){
      Guid token;
      int dex,form;
      if(fields.Length==3&&Guid.TryParseExact(fields[1],"N",out token)){
       var parts=fields[2].Split(' ');
       if(parts.Length==2&&int.TryParse(parts[0],out dex)&&int.TryParse(parts[1],out form))
        EncounterForm(dex,form,token.ToString("N"));
      }
      continue;
     }
     if(fields[0]=="U"){ReplayMoveEvent(fields);continue;}
     if(fields[0]=="W"){ReadWild(fields);continue;}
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
     if(mon.Length==30&&(mon[29]<0||mon[29]>uint.MaxValue))continue;
     // Old TSV rows left both the IV word and its presence marker at zero.
     if(mon[9]!=1)mon[3]=-1;
     else if(mon[3]<0||mon[3]>0x3fffffff)continue;
     Observe(mon,fields[0]=="1");
    }
   }finally{loadingLog=false;}
  }
  string logError="";
  int RecordForm(long[] mon){
   if(!ds)return 0;
   long raw=mon.Length==34||mon.Length==41?mon[mon.Length-1]:
    (mon.Length==20||mon.Length==30)&&mon[4]==0&&mon[7]==1?mon[6]:0;
   if(raw<=0||raw>=32)return 0;
   int dex=(int)mon[0],form=(int)raw;
   string[] labels;
   return formNames.ContainsKey(VariantKey(dex,form))||
    (appearanceNames.TryGetValue(dex,out labels)&&form<labels.Length&&!String.IsNullOrEmpty(labels[form]))?form:0;
  }
  string RecordSuffix(int dex,int form){
   string[] labels;
   if(appearanceNames.TryGetValue(dex,out labels)&&!genderPortraits.Contains(dex)&&form<labels.Length&&!String.IsNullOrEmpty(labels[form]))
    return " · "+labels[form];
   return form==0?"":FormSuffix(VariantKey(dex,form));
  }
  bool LogMember(long[] mon,bool foe){
   int used=(GbaTracker||NdsRows)&&foe?ObservedMoveMask(mon):0;
   long[] before=null;
   if(NdsRows&&foe&&!loadingLog){
    string key=Identity(mon);
    previousMoves.TryGetValue(key,out before);
    previousMoves[key]=mon;
   }
   if(recordFile==null){if(used!=0)TrackSpeciesMoves(mon,RepeatedMoves(mon,used,before));return true;}
   var entry=new long[mon.Length>=30?30:20];
   if(entry.Length==30)entry[29]=mon[29];
   Array.Copy(mon,entry,3);
   entry[5]=used;
   // Compact TSV rows omit the live stats. Preserve the form per identity,
   // including returns to a previously logged form with identical moves.
   if(ds){
    int form=RecordForm(mon);
    if(form!=0){entry[6]=form;entry[7]=1;}
    if(loadingLog&&mon[8]>0&&mon[8]<=int.MaxValue)entry[8]=mon[8];
   }
   if(mon[3]>=0){entry[3]=mon[3];entry[9]=1;}
   // Older logs did not store abilities. A zero marker means unknown, not slot 0.
   if(!loadingLog||mon[10]==1){entry[10]=1;entry[11]=mon[11];}
   for(int i=12;i<20;i+=2)entry[i]=mon[i];
   var line=(foe?"1":"0")+"\t"+String.Join(" ",entry);
   if(ds&&!loadingLog){
    long[] prior;
    if(records.TryGetValue(Identity(mon),out prior)&&RecordForm(prior)!=entry[6]&&logged.Contains(line)){
     entry[8]=orderedLog.Count+1;
     line=(foe?"1":"0")+"\t"+String.Join(" ",entry);
    }
   }
   if(!logged.Add(line)){
    // A replayed duplicate must not roll back the latest level or form.
    // A live duplicate may still carry newer HP, PP or other live stats.
    if(loadingLog)return false;
    if(used==0)return true;
    used=RepeatedMoves(mon,used,before);
    if(used==0)return true;
    var values=new long[]{mon[0],mon[2],0,0,0,0};
    for(int i=0;i<4;i++)if((used&(1<<i))!=0)values[i+2]=mon[12+i*2];
    line="U\t"+Guid.NewGuid().ToString("N")+"\t"+String.Join(" ",values);
    logged.Add(line);
   }else TrackCounts(entry,foe,Identity(mon));
   orderedLog.Add(line);
   if(used!=0)TrackSpeciesMoves(entry,used);
   AppendRecord(line);
   return true;
  }
  void AppendRecord(string line){
   if(loadingLog||recordReadFailed||recordFile==null)return;
   try{
    WithRecordLock(()=>{
     Directory.CreateDirectory(recordRoot);
     // An imported TSV may not end with a newline.
     using(var stream=new FileStream(recordFile,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read)){
      if(stream.Length>0){
       stream.Seek(-1,SeekOrigin.End);
       if(stream.ReadByte()!=10)line=Environment.NewLine+line;
      }
      var bytes=System.Text.Encoding.UTF8.GetBytes(line+Environment.NewLine);
      stream.Write(bytes,0,bytes.Length);
     }
    });
    logError="";
   }catch(IOException e){logError=e.Message;}catch(UnauthorizedAccessException e){logError=e.Message;}
  }
  event Action logChanging;
  int RecordAbility(long[] mon){
   // Compact rows use index 10 for presence. A live row has a positive
   // maximum HP instead. Never infer the first ability in a legacy row.
   if(mon[4]==0&&mon[10]!=1||mon[11]<0||mon[11]>(ds?abilities.Length:1))return 0;
   // Use the original species and slot, not a transient ability from battle.
   int id=ds?(int)mon[11]:int.Parse(stats[mon[0]-1].Split()[4+mon[11]]);
   return id>0&&id<=abilities.Length?id:0;
  }
  void BrowseRecords(){
   using(var dialog=RecordBrowser())dialog.ShowDialog(this);
  }
  Form RecordBrowser(){
    try{WithRecordLock(RefreshSharedRecords);}
    catch(IOException e){logError=e.Message;}
    catch(UnauthorizedAccessException e){logError=e.Message;}
    var owner=FindForm();
    var dialog=new Form{Text=UI.T("对战记录","Battle log"),Icon=owner==null?null:owner.Icon,StartPosition=FormStartPosition.CenterParent,Font=Font,ClientSize=new Size(708,405)};
    var search=new TextBox{Name="RecordSearch",AccessibleName=UI.T("搜索名字、PID、特性或招式","Search name, PID, ability or move")};
    var list=new ListView{Name="RecordRows",View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true};
    var searchTip=new ToolTip();
    searchTip.SetToolTip(search,search.AccessibleName);
    dialog.Disposed+=(o,e)=>searchTip.Dispose();
    var only=new CheckBox{Text=UI.T("只看收藏","Favorites"),AutoSize=true,Anchor=AnchorStyles.Right|AnchorStyles.Top};
    var shiny=new CheckBox{Text=UI.T("异色","Shiny"),AutoSize=true,Anchor=AnchorStyles.Right|AnchorStyles.Top};
    var filters=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,FlowDirection=FlowDirection.RightToLeft,Anchor=AnchorStyles.Right|AnchorStyles.Top};
    filters.Controls.AddRange(new Control[]{only,shiny});
    dialog.Controls.Add(filters);
    dialog.MinimumSize=dialog.Size;
    filters.Location=new Point(694-filters.PreferredSize.Width,14);
    search.SetBounds(14,14,filters.Left-26,28);list.SetBounds(14,52,680,292);
    search.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
    list.Anchor=search.Anchor|AnchorStyles.Bottom;
    list.Columns.Add(UI.T("宝可梦","Pokémon"),108);list.Columns.Add(UI.T("等级","Level"),55);
    list.Columns.Add("PID",94);list.Columns.Add(UI.T("异色","Shiny"),78);
    list.Columns.Add(UI.T("特性","Ability"),96);list.Columns.Add(UI.T("个体值","IVs"),145);
    list.Columns.Add(UI.T("来源","Source"),65);list.Columns.Add(UI.T("已见招式","Observed moves"),148);
    var load=new Button{Name="ImportLog",Text=UI.T("导入","Import"),Enabled=recordFile!=null&&!recordReadFailed};
    var save=new Button{Name="ExportLog",Text=UI.T("导出","Export")};
    var count=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
    count.SetBounds(14,352,325,38);count.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
    load.SetBounds(448,352,115,38);save.SetBounds(575,352,119,38);
    load.Anchor=save.Anchor=AnchorStyles.Right|AnchorStyles.Bottom;UI.PrimaryButton(save);
    dialog.Controls.AddRange(new Control[]{search,list,count,load,save});
    Button bySpecies=null;
    string returnIdentity=null;
    int returnTop=0;
    if(NdsRows){
     count.Width=284;
     bySpecies=new Button{Name="BrowseSpecies",Text=UI.T("遇见记录","Encounters")+"  ›",Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
     bySpecies.SetBounds(310,352,126,38);
     dialog.Controls.Add(bySpecies);
     Action<long[]> browse=member=>{
      returnIdentity=member==null?null:Identity(member);
      returnTop=list.TopItem==null?0:list.TopItem.Index;
      var viewer=member==null?TrackedSpeciesPage(0):EncounterPage((int)member[0],member);
      foreach(Control control in dialog.Controls)control.Visible=false;
      dialog.Controls.Add(viewer);viewer.BringToFront();viewer.SelectNextControl(null,true,true,true,false);
     };
     bySpecies.Click+=(s,e)=>browse(null);
     list.ItemActivate+=(s,e)=>{
      if(list.SelectedItems.Count==1&&list.SelectedItems[0].Tag!=null)browse((long[])list.SelectedItems[0].Tag);
     };
    }
    Action populate=()=>{
     int nameWidth=108,abilityWidth=96;
     list.BeginUpdate();list.Items.Clear();
     try{
      foreach(var pair in records){
       var mon=pair.Value;
       bool marked=bookmarks.Contains((int)mon[0]);
       if(only.Checked&&!marked||shiny.Checked&&!IsShiny(mon))continue;
       int ability=RecordAbility(mon);
       string[] cols={(marked?"♥ ":"")+species[int.Parse(stats[mon[0]-1].Split()[0])-1]+(ds?RecordSuffix((int)mon[0],RecordForm(mon)):""),
        mon[2].ToString(),mon[1].ToString("X8"),RecordShiny(mon),ability==0?"—":abilities[ability-1],hideValues&&encountered.Contains(pair.Key)?"—":IvText(mon[3]),
        encountered.Contains(pair.Key)?UI.T("对手","Foe"):UI.T("队伍","Party"),String.Join("  ",history[pair.Key])};
       if(String.Join(" ",cols).IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0){
        nameWidth=Math.Max(nameWidth,TextRenderer.MeasureText(cols[0],list.Font).Width+12);
        abilityWidth=Math.Max(abilityWidth,TextRenderer.MeasureText(cols[4],list.Font).Width+12);
        list.Items.Add(new ListViewItem(cols){Name=pair.Key,Tag=encountered.Contains(pair.Key)?mon:null,ToolTipText=String.Join("   ",cols)});
       }
      }
      list.Columns[0].Width=Math.Min(260,nameWidth);
      list.Columns[4].Width=Math.Min(180,abilityWidth);
      count.Text=logError.Length>0?logError:list.Items.Count+UI.T(" 条记录"," records");
     }finally{list.EndUpdate();}
    };
    dialog.ControlRemoved+=(s,e)=>{
     if(e.Control.Name!="TrackedSpecies"||dialog.Disposing||dialog.IsDisposed)return;
     foreach(Control control in dialog.Controls)control.Visible=true;
     populate();
     if(returnIdentity!=null&&list.Items.ContainsKey(returnIdentity)){
      var selected=list.Items[returnIdentity];
      list.TopItem=list.Items[Math.Min(returnTop,list.Items.Count-1)];
      selected.Selected=selected.Focused=true;selected.EnsureVisible();list.Focus();
     }else bySpecies.Focus();
    };
    load.Click+=(o,e)=>{using(var picker=new OpenFileDialog{Filter="PokeRNGPilot (*.tsv)|*.tsv"}){
     if(picker.ShowDialog(dialog)==DialogResult.OK&&!dialog.IsDisposed){ReadRecords(picker.FileName,true);populate();}
    }};
    save.Click+=(o,e)=>{using(var picker=new SaveFileDialog{Filter="PokeRNGPilot (*.tsv)|*.tsv",FileName="battle.tsv"}){
     if(picker.ShowDialog(dialog)!=DialogResult.OK||dialog.IsDisposed)return;
     try{
      if(recordReadFailed&&String.Equals(picker.FileName,recordFile,StringComparison.OrdinalIgnoreCase))return;
      ExportRecords(picker.FileName);
    }catch(Exception ex){MessageBox.Show(dialog,ex.Message);}
    }};
    shiny.CheckedChanged+=(o,e)=>populate();
    only.CheckedChanged+=(o,e)=>populate();
    search.TextChanged+=(o,e)=>populate();populate();
    // A file picker can pump a trainer change while the log is open.
    logChanging+=dialog.Dispose;
    dialog.Disposed+=(o,e)=>logChanging-=dialog.Dispose;
    dialog.ClientSize=new Size(Math.Max(708,Math.Min(920,Screen.FromControl(this).WorkingArea.Width-60)),405);
    return dialog;
  }
  const int ExtrasStart=200;
  readonly string[] extraTitles={
   UI.T("外观与显示","Appearance"),
   UI.T("对战记录","Battle log"),
   UI.T("战斗设置","Battle options"),
   UI.T("遇敌统计","Encounter statistics"),
   UI.T("主题配色","Colors"),
   UI.T("种族值排行","Base stat rankings"),
   UI.T("快捷键","Shortcuts"),
   UI.T("能力标记计分板","Marking score sheet"),
   UI.T("双方 HP 变化","Battle HP"),
   UI.T("游戏统计","Game statistics"),
   UI.T("操作说明","Controls")
  };
  void Extras(){
   if(page==ViewPage.Extras){BackPanel();return;}
   returnToMenu=page==ViewPage.Menu;
   page=ViewPage.Extras;
   bagOpen=statsOpen=false;
   detail=hover=-1;
   Invalidate();
  }
  bool ExtraEnabled(int index){
   return index!=9||hoenn||kanto||records4||generation>=5||CubeStats;
  }
  Rectangle ExtraBounds(int index){
   return new Rectangle(6+index%2*(Width/2),38+index/2*32,Width/2-12,29);
  }
  void OpenExtra(int index){
   if(!ExtraEnabled(index))return;
   switch(index){
    case 0:ShowOptions(0);break;
    case 1:BrowseRecords();break;
    case 2:ShowOptions(1);break;
    case 3:ShowEncounterStats();break;
    case 4:ShowOptions(2);break;
    case 5:ShowRankings();break;
    case 6:ShowOptions(3);break;
    case 7:ShowScores();break;
    case 8:ShowHp();break;
    case 9:ShowCounters();break;
    case 10:MessageBox.Show(this,UI.T("点击头像切换队员，点击招式查看详情。\n右键能力名称可标记加减，右键其他区域返回上一页。\n对战记录自动保存。","Click a portrait or move for details.\nRight-click a stat to mark it, or elsewhere to go back.\nLogs persist."));break;
   }
  }
  void Observe(long[] mon,bool foe){
   if(!LogMember(mon,foe))return;
   string id=Identity(mon);records[id]=mon;
   List<HistoryEntry> events;
   if(!history.TryGetValue(id,out events))history[id]=events=new List<HistoryEntry>();
   if(foe&&ds){
    int prior;
    if(!levelBySpecies.TryGetValue((int)mon[0],out prior)||prior!=mon[2])speciesRevision++;
    levelBySpecies[(int)mon[0]]=(int)mon[2];
   }
   if(foe&&encountered.Add(id)){
    int dex=int.Parse(stats[mon[0]-1].Split()[0]);
    seen.Add(new HistoryEntry(dex,"Lv."+mon[2]+"   "+species[dex-1]+"    "+mon[1].ToString("X8")));
   }
   for(int i=12;i<20;i+=2){
    if(!HasMoveData(mon[i]))continue;int m=(int)mon[i];
    var entry=events.Find(line=>line.id==m);
    if(entry==null){entry=new HistoryEntry(m,moves[m]);events.Add(entry);}
    entry.SeenAt((int)mon[2]);
   }
  }
  public TeamPanel(string code){
   recordRoot=Path.Combine(BattleRecordsPath,Path.GetFileName(code));
   string group=code.Substring(0,3);
   bikeRecords=group=="IPG"||group=="IPK";dpRecords=group=="ADA"||group=="APA";records4=bikeRecords||group=="CPU"||dpRecords;
   gameGroup=group;dexVersion=DexVersion(group);
   hoenn=group=="BPE"||group=="AXV"||group=="AXP";kanto=group=="BPR"||group=="BPG";
   generation="EKJ EK2 ECR ECL".Contains(group)?6:"BND BNE A2A A2B".Contains(group)?7:group.StartsWith("IR")?5:"ADA APA CPU IPG IPK".Contains(group)?4:3;
   ds=generation!=3;LoadForms();
   string suffix=ds?generation.ToString():"";
   stats=File.ReadAllLines(Asset("species"+suffix+".txt"));
   info=File.ReadAllLines(Asset("moves"+suffix+".txt"));
   moveClasses=File.ReadAllBytes(Asset("categories"+generation+".bin"));
   // Starting with 356 these IDs have a different meaning in each GC
   // game. Never show the later-generation names at the same indices.
   if(CubeStats)foreach(var row in ShadowMoves(group)){
    int move=int.Parse(row[0]);
    if(move>info.Length)Array.Resize(ref info,move);
    if(move>moveClasses.Length)Array.Resize(ref moveClasses,move);
    info[move-1]="Shadow "+row[2]+" "+row[3]+" "+row[4];
    moves[move]=row[1];
    byte.TryParse(row[5],out moveClasses[move-1]);
   }
   baseMovePP=new int[info.Length+1];
   if(NdsRows||GbaTracker)for(int i=0;i<info.Length;i++){
    var fields=info[i].Split();
    if(fields.Length>2)int.TryParse(fields[2],out baseMovePP[i+1]);
   }
   // Hypnosis changed from 70 to 60 in Platinum.
   if(group=="ADA"||group=="APA")info[94]="PSYCHIC 0 20 70";
   genderRatios=generation<=5?File.ReadAllBytes(Asset("gender"+generation+".bin")):new byte[0];
   string flagFile=Asset("moveflags"+generation+".bin");
   moveFlags=File.Exists(flagFile)?File.ReadAllBytes(flagFile):new byte[0];
   items=File.ReadAllLines(Asset((ds?"items":"items3")+(UI.English?"_en":"_zh")+".txt"));
   icons=new int[808];
   var original=File.ReadAllLines(Asset("species.txt"));
   for(int i=0;i<original.Length;i++)if(original[i]!="0")icons[int.Parse(original[i].Split()[0])]=i+1;
   string set=badgeFamily=group=="BPR"||group=="BPG"?"FRLG":generation==4?(group.StartsWith("IP")?"HGSS":"DPPT"):
    generation==5?(group=="IRE"||group=="IRD"?"BW2":"BW"):generation==6&&group.StartsWith("EK")?"XY":"RSE";
   ResizeRedraw=true;
   if(hoenn||kanto||ds){
    trainerBalls[0]=Image.FromFile(Asset("pokeball_large.png"));
    trainerBalls[1]=Image.FromFile(Asset("pokeball_large_off.png"));
   }
   fonts.AddFontFile(Asset("fusion-pixel-12px-monospaced-zh_hans.ttf"));
   DoubleBuffered=true;BackColor=Color.FromArgb(17,17,19);
   Size=new Size(328,TrackerHeight);
   for(int i=0;i<16;i++)badges[i]=set=="XY"?KalosBadge(i):Image.FromFile(Asset(set+"_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   if(TwoRegions)for(int i=0;i<16;i++)badges[16+i]=Image.FromFile(Asset("HGSS_K_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   hiddenLabelTimer.Tick+=(o,e)=>EndHiddenLabel();
   sparkleTimer.Tick+=(o,e)=>AdvanceSparkle();
   footerTimer.Tick+=(o,e)=>{
    var cursor=PointToClient(MousePosition);
    if(ClientRectangle.Contains(cursor)&&cursor.Y>=Footer)return;
    if(StageView&&(rotateStages||rotateDamage||rotateField||BattleRouteMethod()!=null)){
     AdvanceBattleStat();Invalidate();return;
    }
    int shown=CurrentFooter;if(shown<0||shown==3)return;
    footerPage=(shown+1)%3;if(CurrentFooter!=shown)Invalidate();
   };
   SetupOptions();
   MouseLeave+=(o,e)=>{fieldRowHovered=false;HideHoverGrids();tip.SetToolTip(this,"");tabPointer=-1;detailPointer=null;hover=-1;Invalidate();};
   MouseWheel+=(o,e)=>{
    if(e.Delta==0||optionsPanel!=null||dexPanel!=null)return;
    if(counterPanel!=null){
     if((recordList5==null||!recordList5.Visible)&&(stampPanel==null||!stampPanel.Visible))StepCounterTab(e.Delta<0?1:-1);
     return;
    }
    int step=e.Delta<0?1:-1;
    if(NdsRows&&!bagOpen&&page==ViewPage.Coverage&&coverageList){
     coverageAnchor=coverageStart=Math.Max(0,Math.Min(CoverageLast,coverageStart+step));
     Invalidate();return;
    }
    if(CubeStats&&(Hit(e.X,e.Y)==6||Hit(e.X,e.Y)==49)){CycleCubeEnemy(step);return;}
    int over=Hit(e.X,e.Y);
    if(NdsRows&&PreviewFilter(over)>=0){SetBagGrid(step,over);return;}
    if(over==56||over==NdsRouteHit){
     string hint=RouteHint(step);
     SetRouteHint(hint);
     return;
    }
    if(!bagOpen&&(generation==4||generation==5)&&page==ViewPage.Home&&!statsOpen&&detail<0)
     CycleBattler(step);
    else StepPanelPage(step);
   };
   MouseCaptureChanged+=(o,e)=>{if(!Capture&&coverageDrag>=0){coverageDrag=-1;Invalidate();}};
   MouseUp+=(o,e)=>{if(coverageDrag>=0){coverageDrag=-1;Capture=false;Invalidate();}};
   MouseMove+=(o,e)=>{
    if(coverageDrag>=0){SeekCoverage(BodyPoint(e.X,e.Y).Y);return;}
    tabPointer=-1;detailPointer=null;
    int hit=Hit(e.X,e.Y);
    memberPointer=e.Location;fieldRowHovered=false;
    if(page==ViewPage.Home&&detail>=0&&(hit==48||hit>=TargetRowHit&&hit<TargetRowHit+9))detailPointer=e.Location;
    if(hit!=hover){
     if(hit==NdsRouteHit||hover==NdsRouteHit)previewRoute=0;
     hover=hit;Invalidate();
    }
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    if(hit!=56&&hit!=NdsRouteHit)HideRouteGrid();
    bool moveRow=NdsRows&&hit>=10&&hit<=13&&page==ViewPage.Home&&ViewedMember!=null&&detail<0;
    bool historyMove=NdsRows&&hit>=150&&hit<150+HistorySize&&page==ViewPage.History;
    if(!moveRow&&!historyMove)HideMoveGrid();
    if(DefenseHover(hit,e.Location)){HideBagGrid();HideLevelGrid();SetDefenseGrid(hit,e.Location);return;}
    HideDefenseGrid();
    if(NdsRows&&PreviewFilter(hit)>=0){previewBagX=BodyPoint(e.X,e.Y).X;HideLevelGrid();if(!bagGridActive||previewFilter!=PreviewFilter(hit))SetBagGrid(0,hit);return;}
    HideBagGrid();
    if(IsLevelHover(hit)){RefreshLevelHover();return;}
    HideLevelGrid();
    if(hit==56||hit==NdsRouteHit){SetRouteHint(RouteHint(0));return;}
    string msg=hit>=60&&hit<67?StageHint(ViewedMember,hit-60):hit==54?UI.T("设置步数目标","Set step goal"):hit==55?UI.T("归零后再次点击恢复累计步数","Click again at zero to restore total"):hit==52?UI.T("外观与显示","Appearance"):hit==57?UI.T("右侧对手","Right opponent"):hit==49?(FoeColumns==3?UI.T("中间对手","Middle opponent"):UI.T("右侧对手","Right opponent")):hit>=45?UI.T("打开图鉴","Open Pokédex"):hit==44?UI.T("记录与设置","Logs and settings"):hit==43?MapTitle:hit==41?UI.T("上一页","Previous"):hit==42?UI.T("下一页","Next"):hit==15?UI.T("面板菜单","Menu"):hit>=20&&hit<30?pages[hit-20]:hit>=30?UI.T("查看队员","View member"):hit==16?UI.T("返回","Back"):hit==14?UI.T("返回","Back"):hit==7?UI.T("回复道具","Healing items"):hit==9?UI.T("个体值与努力值","IVs and EVs"):hit==8?UI.T("关闭","Close"):hit==6?UI.T("对手","Opponent"):hit>=10?UI.T("查看招式","Move details"):"";
    if(page==ViewPage.Home&&ViewedMember!=null){
     if(hit==20||hit==22)msg=DefenseHint(ViewedMember)+Environment.NewLine+msg;
     if(hit==48&&detail>=0){
      msg=DetailHoverText(hit);
     }
    }
    if(hit>=10&&hit<=13&&ViewedMember!=null){
     msg=MoveHoverText(hit);
    }
    if(MemberHoverHit(hit))msg=MemberHint(hit);
    if(page==ViewPage.Battle&&fieldPage>0){
     int row=FieldEffectAt(BodyPoint(e.X,e.Y).Y);
     if(row>=0){fieldRowHovered=true;msg=FieldRowHint(row,hit);}
    }
    if(hit==77)msg=FieldSummary+UI.T(" · 查看场上状态"," · View effects");
    if(hit>FieldScopeHit&&hit<=FieldScopeHit+8){
     int scope=hit-FieldScopeHit-1,slot=ScopeSlot(scope);
     msg=ScopeName(scope);
     if(slot>=0&&slot<slots.Length&&slots[slot]!=null)msg+=" · "+MemberName(slot,slots[slot],BattleSpecies(slots[slot]));
    }
    if(hit==FieldScopeHit)msg=ScopeName(fieldScope)+UI.T(" · 场上状态"," · Effects");
    if(hit==76)msg=UI.T("切换招式与场上状态","Cycle moves and field effects");
    if(hit==78)msg=(CubeStats?cubeTeams[opposingTrainer].entry[4]+Environment.NewLine:"")+UI.T("查看训练家队伍  #","View trainer team  #")+opposingTrainer;
    if(hit==75)msg=moves[enemyMove]+UI.T(" · 查看招式"," · Move details");
    if(hit==CatchOneHp||hit>=70&&hit<=74)msg=hit==70?(showCatchRate?Item(catchState[11]>0?5:4)+" · ":"")+UI.T("比较精灵球捕获率","Compare catch rates"):hit==74?UI.T("返回","Back"):UI.T("仅预估捕获率，不改变游戏 HP","Preview only. Game HP stays unchanged.");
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
    if(hit>=150&&hit<150+HistorySize&&(page==ViewPage.History||page==ViewPage.Seen)){
     int id=HistoryLink(hit-150);
     msg=page==ViewPage.Seen?UI.T("查看宝可梦图鉴","View Pokédex"):BuildDexHint("M",id,UI.T("查看招式","Move details"),NdsRows);
    }
    if(hit==43&&page==ViewPage.Map)msg=UI.T("返回游走列表","Back to roamers");
    if(e.Y<33&&e.X>=0&&e.X<Width-57){
     tabPointer=e.X;
     msg=TabCaption(hit);
    }
    if(page==ViewPage.Home&&hit>=TargetRowHit&&hit<TargetRowHit+9){
     msg=DetailHoverText(hit);
    }
    if(page==ViewPage.Extras&&hit>=ExtrasStart&&hit<ExtrasStart+extraTitles.Length){
     int option=hit-ExtrasStart;
     msg=extraTitles[option];
     if(option==1||option==3)msg+=UI.T(" · 本地记录，读档不会回退"," · Local history survives loading a save.");
     if(option==9)msg+=UI.T(" · 读取游戏数据"," · Read from the game.");
    }
    if(page==ViewPage.Party&&(hit>=30&&hit<36||hit>=220&&hit<238))msg=PartyCaption(hit);
    if(hit==DefenseToggle)msg=DefenseToggleText();
    if(hit>=FavoriteStart&&hit<FavoriteStart+3)msg=species[FavoriteDex(hit)-1];
    if(hit==HiddenPrev||hit==HiddenNext)msg=HiddenHint();
    if(hit==VisitHit)msg=VisitHint();
    if(hit==79)msg=RecordShiny(ViewedMember)+UI.T(" · 点击重播异色特效"," · Click to replay sparkles");
    if(hit==PinHit)msg=PinHint();
    if(hit==7)msg=BagHint();
    if(hit==58||hit==59||hit==87||BagItemRow(hit))msg=StatCopyHint(hit);
    if(OpponentDexHit(hit)){
     string action=UI.T("打开图鉴","Open Pokédex");
     msg=hit==19?action:msg+Environment.NewLine+action;
    }
    if(IsPrediction(hit)){
     int stat=hit-PredictionHit;
     msg=(StageView&&stat>0?StageHint(ViewedMember,stat-1)+Environment.NewLine:"")+
      UI.T("点击修改标记","Click to edit mark")+"  + / − / =";
    }
    if(hit==18)msg=UI.T("面板菜单","Menu");
    if(hit==608)msg=routes[currentRoute-1].title+" · "+EncounterName(BattleRouteMethod());
    if(hit==17)msg=WildRouteLink?RouteHint(0):UI.T("道路","Routes");
    if(hit==89)msg=BagTab(4);
    if(hit>=80&&hit<=86)msg=hit<=83?BagTab(hit-80):hit==84?UI.T("上一页","Previous"):hit==85?UI.T("下一页","Next"):UI.T("返回","Back");
    if(moveRow){SetMoveGrid(ScreenMove(hit-10),msg,hit-10);return;}
    if(historyMove&&HistoryLink(hit-150)>0){SetMoveGrid(HistoryLink(hit-150),msg);return;}
    if(hit>=600&&hit<600+cubeCount){
     int index=hit-600;
     msg=species[CubeDex(index)-1]+"   HP "+cubeHp[index]+"/"+cubeMaxHp[index];
    }
    if(hit==607)msg=routes[currentRoute-1].title+" · "+TrainerSummaryText();
    if(hit==606)msg=UI.T("遇敌查询","Encounter Lookup")+" · "+species[CubeDex(cubeOrdinal-1)-1];
    if(tip.GetToolTip(this)!=msg)tip.SetToolTip(this,msg);
   };
   MouseDown+=(o,e)=>{
    if(fieldRowHovered){fieldRowHovered=false;tip.SetToolTip(this,"");}
    int bagStart=bagGridActive?BagGridStart/6:0;
    HideHoverGrids();
    Focus();
    int hit=Hit(e.X,e.Y);
    if(hit>FieldScopeHit&&hit<=FieldScopeHit+8){
     int scope=hit-FieldScopeHit-1;
     SelectScope(scope==fieldScope?-1:scope);
     return;
    }
    if(hit==FieldScopeHit){
     var menu=ScopeMenu();
     menu.Closed+=(sender,args)=>{if(IsHandleCreated&&!IsDisposed)BeginInvoke(new Action(menu.Dispose));else menu.Dispose();};
     menu.Show(this,new Point(Width/2-menu.PreferredSize.Width/2,208),ToolStripDropDownDirection.AboveRight);
     return;
    }
    if(page==ViewPage.Coverage&&hit==137&&e.Button==MouseButtons.Left){
     int y=BodyPoint(e.X,e.Y).Y;
     var thumb=CoverageThumb(CoverageTrack());
     Capture=true;
     coverageDrag=y>=thumb.Top&&y<thumb.Bottom?y-thumb.Top:thumb.Height/2;
     SeekCoverage(y);Invalidate();return;
    }
    if(hit==HiddenPrev||hit==HiddenNext){
     if(e.Button==MouseButtons.Left||e.Button==MouseButtons.Right)
      CycleHidden(e.Button==MouseButtons.Right?0:hit==HiddenPrev?-1:1);
     return;
    }
    if(hit==VisitHit&&e.Button==MouseButtons.Left){
     showVisits=!showVisits;
     try{SavePanelOptions();}
     catch(IOException ex){logError=ex.Message;}
     catch(UnauthorizedAccessException ex){logError=ex.Message;}
     hover=Hit(e.X,e.Y);tip.SetToolTip(this,hover==VisitHit?VisitHint():"");Invalidate();return;
    }
    if(hit==79){if(e.Button==MouseButtons.Left)StartSparkle(ViewedMember);return;}
    if(page==ViewPage.Home&&hit>=TargetRowHit&&hit<TargetRowHit+9&&e.Button!=MouseButtons.Right){
     int slot=hit-TargetRowHit;
     if(e.Button==MouseButtons.Middle&&slot>=6&&CanFocusFoe)FocusFoe(focusedFoe==slot?-1:slot);
     if(e.Button==MouseButtons.Left)OpenMemberDex(ViewedTarget(slot));
     return;
    }
    if(CanFocusFoe&&e.Button==MouseButtons.Middle&&(hit==6||hit==49||hit==57)){
     int clicked=hit==6?6:hit==49?7:8;
     FocusFoe(focusedFoe==clicked?-1:clicked);return;
    }
    if(e.Button==MouseButtons.Right){
     if(hit==NdsRouteHit&&NdsRouteProgress()!=""){HideRouteGrid();OpenFoeRoute(ViewedMember);return;}
     if(hit==56){SetRouteHint(SwitchRoutePreview());return;}
     if(allowPin&&(hit==6||hit==49||hit==57)){TogglePin(hit==49?7:hit==57?8:6);return;}
     var pos=BodyPoint(e.X,e.Y);
     if(!HidePartyBody&&!bagOpen&&ViewedMember!=null&&page==ViewPage.Home&&pos.X>=Width-122&&pos.Y>=36&&pos.Y<120){
      ChangeMark((int)ViewedMember[0],(pos.Y-36)/14);
      Invalidate();return;
     }
     BackPanel();return;
    }
    if(e.Button!=MouseButtons.Left)return;
    if(hit==NdsRouteHit){SetRouteHint(SwitchRoutePreview());return;}
    if(IsPrediction(hit)){ChangeMark((int)ViewedMember[0],hit-PredictionHit);return;}
    if(hit==DefenseToggle&&page==ViewPage.Defense){includeAbility=!includeAbility;tip.SetToolTip(this,DefenseToggleText());Invalidate();return;}
    if(page==ViewPage.Coverage&&hit>=100){CoverageClick(hit);return;}
    if(hit>=150&&hit<150+HistorySize&&(page==ViewPage.History||page==ViewPage.Seen)){
     int id=HistoryLink(hit-150);
     if(id>0)OpenDex(page==ViewPage.Seen?"P":"M",id);
     return;
    }
    if(hit==58||hit==59||hit==87||BagItemRow(hit)){
     string value=StatCopyText(hit);
     if(value.Length>0)try{
      Clipboard.SetText(value);
      tip.Show(UI.T("已复制  ","Copied  ")+value,this,10,Height-30,1200);
     }catch(System.Runtime.InteropServices.ExternalException){tip.Show(UI.T("剪贴板被占用，请重试","Clipboard busy. Try again."),this,10,Height-30,1500);}
     return;
    }
    if(hit==8){ClosePanel();return;}
    if(hit<0)return;
    if(OpponentDexHit(hit)){OpenMemberDex(ViewedMember);return;}
    if(hit>=60&&hit<67){if(hideValues&&pick>=6)return;hit=9;}
    if(bagOpen&&(hit>=80&&hit<=86||hit==89)){
     if(hit<=83||hit==89){bagPage=0;FilterBag(hit==89?4:hit-80);}
     else if(hit==84||hit==85)StepPanelPage(hit==84?-1:1);
     else bagOpen=false;
     Invalidate();return;
    }
    if(hit==78){
     int memberIndex=CubeStats?cubeTeamSlots[cubeOrdinal-1]:(BodyPoint(e.X,e.Y).X-8)/16;
     OpenDexAt("T",opposingTrainer,null,memberIndex);
     return;
    }
    if(hit==18){NavigatePanel(15);return;}
    if(hit>=600&&hit<=605){CycleCubeEnemy(hit-600+1-cubeOrdinal);return;}
    if(hit==608&&slots[6]!=null){OpenFoeRoute(slots[6]);return;}
    if(hit==607){OpenFilteredDex("R",currentRoute,"@trainers");return;}
    if(hit==606){OpenDex("W",CubeDex(cubeOrdinal-1));return;}
    if(hit==17||hit==56){
     HideRouteGrid();
     if(hit==17&&WildRouteLink&&slots[6]!=null)OpenFoeRoute(slots[6]);
     else OpenFilteredDex("R",sharedRoom!=null?0:currentRoute,null);
     return;
    }
    if(hit==CatchOneHp||hit>=70&&hit<=74){
     if(hit==70){returnToMenu=false;page=ViewPage.Catch;hpAdjust=hpAnchor=0;}
     else if(hit==74)page=ViewPage.Home;
     else if(catchState!=null)AdjustCatchHp(hit);
     Invalidate();return;
    }
    if(hit==54){ChooseGoal();return;}
    if(hit==55){ResetSteps();return;}
    if(hit==PinHit){
     TogglePin(pick);
     tip.SetToolTip(this,PinVisible?PinHint():"");
     return;
    }
    if(hit==158&&CanGroupMoves){HideMoveGrid();speciesHistory=!speciesHistory;scroll=0;Invalidate();return;}
    if(hit==52){ShowOptions(0);return;}
    if(hit==53){ToggleBookmark((int)ViewedMember[0]);RefreshMemberHover();return;}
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
    if(hit==49||hit==57||hit>=0&&hit<=6){SelectBattler(hit==49?7:hit==57?8:hit);return;}
    if(hit>=FavoriteStart&&hit<FavoriteStart+3){OpenDex("P",FavoriteDex(hit));return;}
    if(hit==45){OpenDex("P",0);return;}
    if(hit==46){OpenMemberDex(ViewedMember);return;}
    if(hit==47||hit==88){
     var mon=ViewedMember;
     OpenDex("A",hit==88?AlternateAbility(mon):ds?(int)mon[11]:MemberData(mon)[4+mon[11]]);return;
    }
    if(hit>=DelayedSourceHit){
     DelayedOrigin origin;
     if(fieldOrigins.TryGetValue(hit-DelayedSourceHit,out origin)){
      int previous=jumpToForm;
      jumpToForm=origin.form;
      try{OpenDex("P",origin.dex);}
      finally{jumpToForm=previous;}
     }
     return;
    }
    if(hit>FieldAbilityHit&&hit<=FieldAbilityHit+abilities.Length){OpenDex("A",hit-FieldAbilityHit);return;}
    if(hit>=SourceHit&&hit<SourceHit+slots.Length){OpenMemberDex(slots[hit-SourceHit]);return;}
    if(hit>=1000){OpenDex("M",hit-1000);return;}
    if(hit==76){fieldPage=(fieldPage+1)%(1+EffectPages);if(fieldPage==0)fieldScope=-1;Invalidate();return;}
    if(hit==77){fieldScope=-1;returnToMenu=false;fieldPage=1+Math.Max(0,SummaryIndex)/6;page=ViewPage.Battle;Invalidate();return;}
    if(hit==75){OpenDex("M",enemyMove);return;}
    if(hit==48){OpenDex("M",ScreenMove(detail));return;}
    if(page==ViewPage.Extras&&hit>=ExtrasStart&&hit<ExtrasStart+extraTitles.Length){OpenExtra(hit-ExtrasStart);return;}
    if(page==ViewPage.Party&&hit>=220&&hit<238){
     int index=(hit-220)%6;
     if(hit<226)OpenMemberDex(slots[index]);
     else if(hit>=232)OpenDex("A",PartyAbility(slots[index]));
     else{
      partyReturnSlot=pick;page=ViewPage.Defense;
      SelectBattler(index,false);
     }
     return;
    }
    if(hit==44){Extras();return;}
    if(hit==28){BrowseRecords();return;}
    if(hit>=90&&hit<95&&page==ViewPage.Map){
     roaming=roamers[hit-90];selectedRoamer=(int)roaming[0];Invalidate();return;
    }
    if(hit==43){if(page!=ViewPage.Map)returnToMenu=page==ViewPage.Menu;selectedRoamer=0;page=ViewPage.Map;Invalidate();return;}
    if(hit==41||hit==42){StepPanelPage(hit==41?-1:1);return;}
    scroll=0;
    if(hit==15||hit==16||hit>=20&&hit<30){
     NavigatePanel(hit);return;
    }
    if(hit==HealHit||hit==CureHit){
     bagPage=previewFilter==PreviewFilter(hit)?bagStart:0;FilterBag(PreviewFilter(hit));bagOpen=true;Invalidate();return;
    }
    if(page==ViewPage.Party&&hit>=30&&hit<36){
     int previous=pick;
     SelectBattler(hit-30);
     partyReturnSlot=previous;
     return;
    }
    if(hit==7){
     bagPage=bagStart;FilterBag(0);bagOpen=true;
    }
    else if(hit==9){if(statsOpen){BackPanel();return;}returnToMenu=false;statsOpen=true;detail=-1;}
    else if(hit==14){BackPanel();return;}
    else if(hit>=10){HideMoveGrid();detail=detail==hit-10?-1:hit-10;}
    else{pick=hit;detail=-1;bagOpen=false;}
    Invalidate();
   };
  }
  static readonly ViewPage[] menuPages={ViewPage.Profile,ViewPage.Home,ViewPage.Defense,ViewPage.Coverage,ViewPage.Party,ViewPage.Home,ViewPage.History,ViewPage.Seen,ViewPage.Home,ViewPage.Battle};
  bool returnToMenu;
  void BackPanel(){
   if(counterPanel!=null){counterPanel.Dispose();return;}
   HideHoverGrids();
   if(GbaTracker&&page==ViewPage.Coverage&&(coverageList||coverageView!=CoverageView.Summary)){
    coverageList=false;coverageView=CoverageView.Summary;
   }
   else if(partyReturnSlot>=0&&(page==ViewPage.Defense||
           page==ViewPage.Home&&!statsOpen&&!bagOpen&&detail<0)){
    if(ViewedTarget(partyReturnSlot)!=null)pick=partyReturnSlot;
    partyReturnSlot=-1;
    page=ViewPage.Party;
   }
   else if(bagOpen){bagOpen=false;RefreshStatHover();}
   else if(page==ViewPage.Map&&selectedRoamer!=0)selectedRoamer=0;
   else if(page==ViewPage.Home&&!statsOpen)detail=-1;
   else{
    page=returnToMenu&&ViewedMember!=null&&page!=ViewPage.Menu?ViewPage.Menu:ViewPage.Home;
    statsOpen=false;
    detail=-1;
    returnToMenu=false;
   }
   hover=-1;
   tip.SetToolTip(this,"");
   Cursor=Cursors.Default;
   Invalidate();
  }
  void NavigatePanel(int hit,bool preserve=false){
   // Script screen 16 requests the menu explicitly.
   if(hit==16&&!preserve){BackPanel();return;}
   var next=hit==15&&page==ViewPage.Menu?ViewPage.Home:hit==15||hit==16?ViewPage.Menu:menuPages[hit-20];
   if(preserve&&next==page&&!bagOpen&&!statsOpen)return;
   HideHoverGrids();
   partyReturnSlot=-1;
   returnToMenu=page==ViewPage.Menu&&hit>=20;
   scroll=0;
   if(hit==29){fieldScope=-1;fieldPage=0;}
   detail=-1;bagOpen=false;statsOpen=hit==21;
   page=next;
   if(page==ViewPage.Coverage){expandedRows=false;coverageList=ds;coverageGroup=0;coverageView=CoverageView.Summary;CurrentCoverage();}
   Invalidate();
  }
  string CatchCaption(){return showCatchRate?BallPercent(catchState,catchState[11]>0?5:4).ToString("0.00")+"% ›":UI.T("捕获率 ›","Catch ›");}
  const int PredictionHit=610;
  bool GbaPredictionBoxes{get{return GbaTracker&&hideValues&&pick>=6;}}
  Rectangle PredictionBox(int stat){
   return new Rectangle(Width-40,36+14*stat,16,14);
  }
  static bool IsPrediction(int hit){return hit>=PredictionHit&&hit<PredictionHit+6;}
  int Hit(int x,int y){
   var pos=BodyPoint(x,y);return HitBody(pos.X,pos.Y);
  }
  static readonly int[] shifts={0,5,10,20,25,15};
  static string IvSummary(long packed){
   int v=0,u=0;
   foreach(int shift in shifts){
    long value=(packed>>shift)&31;
    if(value==31)v++;
    else if(value==30)u++;
   }
   return v+"V  "+u+"U";
  }
  static int MemberNature(long[] a){return a.Length>22&&a[22]>=0&&a[22]<25?(int)a[22]:(int)(a[1]%25);}
  // NDS MainScreen.readNatureSpecificBerry. Item order differs from nature stat order.
  static readonly int[] berryStats={0,3,2,4,1};
  string BerryHint(long[] mon){
   if(!NdsRows||mon==null||mon.Length<=20||mon[20]<159||mon[20]>163)return "";
   int nature=MemberNature(mon);
   if(nature<0)return "";
   bool dislikes=nature/5!=nature%5&&nature%5==berryStats[mon[20]-159];
   return Environment.NewLine+(dislikes?UI.T("这只宝可梦讨厌这种味道。","Your Pokémon will dislike this."):UI.T("这只宝可梦不讨厌这种味道。","Yum!"));
  }
  string StatCopyHint(int hit){
    string value=StatCopyText(hit);
    if(value.Length==0)return "";
    if(hit==87||BagItemRow(hit)){
     int at=BagItemAt(hit);
     var mon=ViewedMember;
     var lines=new List<string>{at<0?EffectLabel(mon,2,value):value+" × "+bag[at+1]+"    "+BagEffect(at)};
     string note=TrackerNote("I",(int)(at<0?mon[20]:bag[at]));
     if(note.Length>0)AppendHintLines(lines,note,52,true);
     return String.Join(Environment.NewLine,lines)+(at<0?BerryHint(mon):"")+Environment.NewLine+UI.T("点击复制","Click to copy");
    }
    if(hit==58)return UI.T("点击复制 PID","Click to copy PID");
    return UI.T("点击复制个体值","Click to copy IVs")+"  "+value+Environment.NewLine+"V = 31    U = 30";
  }
  void RefreshStatHover(){
   if(hover!=58&&hover!=59&&hover!=87&&!BagItemRow(hover))return;
   string message=StatCopyHint(hover);
   if(tip.GetToolTip(this)!=message)tip.SetToolTip(this,message);
   if(message.Length==0){hover=-1;Cursor=Cursors.Default;}
  }
  string StatCopyText(int hit){
   if(BagItemRow(hit)){
    int at=BagItemAt(hit);
    return at<0?"":Item(bag[at]);
   }
   var mon=ViewedMember;
   if(page!=ViewPage.Home||bagOpen||HidePartyBody||mon==null)return "";
   if(hit==87)return showItem&&mon.Length>20&&mon[20]>0?Item(mon[20]):"";
   if(!statsOpen||hideValues&&pick>=6)return "";
   if(hit==58)return mon[1].ToString("X8");
   if(hit==59)return IvText(mon[3]);
   return "";
  }
  Point memberPointer;
  static bool MemberHoverHit(int hit){
   return hit==46||hit==47||hit==50||hit==53||hit==88;
  }
  string MemberHint(int hit){
   var mon=ViewedMember;
   if(mon==null)return "";
   if(hit==50)return LevelTooltip();
   if(hit==53)return bookmarks.Contains((int)mon[0])?UI.T("取消收藏","Remove favorite"):UI.T("收藏宝可梦","Favorite species");
   if(hit==46){
    int dex=MemberData(mon)[0];
    string speciesName=species[dex-1];
    return MemberName(pick,mon,dex)+(DisplayName(pick,dex)!=speciesName&&BattleSpecies(mon)==mon[0]?" · "+speciesName:"");
   }
   int ability=hit==88?AlternateAbility(mon):ds?(int)mon[11]:MemberData(mon)[4+mon[11]];
   return (hit==88?"? ":"")+DexHint("A",ability,UI.T("打开图鉴","Open Pokédex"));
  }
  void RefreshMemberHover(){
   if(!MemberHoverHit(hover))return;
   string text=(page==ViewPage.Home||page==ViewPage.Profile)&&ViewedMember!=null&&Hit(memberPointer.X,memberPointer.Y)==hover?MemberHint(hover):"";
   if(text==""){hover=-1;Cursor=Cursors.Default;}
   if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
  }
  int tabPointer=-1;
  string TabCaption(int hit){
   int slot=hit==49?7:hit==57?8:hit;
   if(slot<0||slot>8||slot<6&&HideFirstFight)return "";
   if(IsPartyEgg(slot))return UI.T("蛋","Egg");
   if(slot==6&&ghostLevel>0&&pinnedFoe==null)return GhostCaption;
   var member=ViewedTarget(slot);
   if(member==null)return "";
   string text=MemberName(slot,member,MemberData(member)[0])+"   Lv."+member[2];
   if(slot<6||!hideValues)text+="   HP "+member[10]+"/"+member[4];
   if(slot<6)return text;
   var lines=VisitText(slot);
   if(lines!=null)text+=Environment.NewLine+String.Join("   ",lines);
   if(CubeStats&&cubeCount>1&&pinnedFoe==null)text+=Environment.NewLine+UI.T("滚轮切换对手队员","Scroll to browse opposing party");
   if(CanFocusFoe)text+=Environment.NewLine+(focusedFoe==slot?UI.T("中键恢复全部目标","Middle-click for all targets"):UI.T("中键仅计算此目标","Middle-click to focus target"));
   if(allowPin)text+=Environment.NewLine+(pinnedFoe==null?UI.T("右键锁定对手快照","Right-click to lock opponent"):UI.T("右键解除锁定，返回实时数据","Right-click to resume live data"));
   return text;
  }
  bool IsLevelHover(int hit){return hit==51||NdsRows&&hit==26&&page==ViewPage.Home;}
  void RefreshLevelHover(){
   var member=ViewedMember;
   string message="";
   if(page==ViewPage.Home&&detail<0&&!statsOpen&&!bagOpen&&member!=null){
    LearnHeader(LearnKey(member),(int)member[2]);
    if(NdsRows&&moveLevels.Count>0){
     if(tip.GetToolTip(this)!="")tip.SetToolTip(this,"");
     ShowLevelGrid();return;
    }
    message=LevelHoverText();
   }
   HideLevelGrid();
   if(tip.GetToolTip(this)!=message)tip.SetToolTip(this,message);
  }
  void RefreshTabHover(){
   if(tabPointer<0)return;
   int hit=tabPointer<Width-57?HitBody(tabPointer,10):-1;
   hover=hit;
   Cursor=hit<0?Cursors.Default:Cursors.Hand;
   string text=TabCaption(hit);
   if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
  }
  void HideHoverGrids(){HideMoveGrid();HideBagGrid();HideDefenseGrid();HideRouteGrid();HideLevelGrid();}
  void SelectBattler(int slot,bool home=true){
   cubePreview=null;
   HideHoverGrids();pick=slot;
   if(home){page=ViewPage.Home;bagOpen=statsOpen=false;partyReturnSlot=-1;}
   detail=hover=-1;detailPointer=null;
   tip.SetToolTip(this,"");RefreshTabHover();Invalidate();
  }
  // Reserve the menu and close buttons. Give all nine positions equal
  // priority on narrow triples, keeping the original single-battle layout.
  int TabEdge(int index){
   int foes=pinnedFoe!=null?1:FoeColumns;
   int span=Width-58;
   if(foes>1&&span<33*(6+foes))return index*span/(6+foes);
   return index<=6?index*33:198+(index-6)*(span-198)/foes;
  }
  // TrackerScreen.InvisibleStatsArea covers the stat labels and values.
  // Keep the adjacent IV/EV columns independent, including in badge layouts.
  bool OpponentDexHit(int hit){
   return GbaTracker&&pick>=6&&page==ViewPage.Home&&!bagOpen&&!statsOpen&&
    ViewedMember!=null&&(hit==19||hit>=60&&hit<65);
  }
  int HitBody(int x,int y){
   if(y<33){
    if(x>=Width-26)return 8;
    if(x<0)return -1;
    if(x>=Width-57)return ViewedMember!=null?15:44;
    int end=pinnedFoe==null?6+FoeColumns:7;
    for(int n=0;n<end;n++){
     if(n+1<end&&x>=TabEdge(n+1))continue;
     if(n==6&&(pinnedFoe!=null||ghostLevel>0))return 6;
     return slots[n]==null?-1:n==8?57:n==7?49:n;
    }
    return -1;
   }
   if(page==ViewPage.Extras){
    for(int i=0;i<extraTitles.Length;i++)if(ExtraEnabled(i)&&ExtraBounds(i).Contains(x,y))return ExtrasStart+i;
    return ExtraBounds(extraTitles.Length).Contains(x,y)?16:-1;
   }
   if(ViewingGhost)return -1;
   if(HidePartyBody||ViewedMember==null){
    for(int i=0;i<3;i++)if(FavoriteBounds(i).Contains(x,y)&&StartupFavorite(i)>0)return FavoriteStart+i;
    return x>=8&&x<Width-8&&y>=135&&y<167?45:-1;
   }
   if(page==ViewPage.Coverage)return CoverageHit(x,y);
   if(page==ViewPage.Defense||page==ViewPage.Party){
    if(y<55)return x>=Width-56&&x<Width?16:-1;
    if(page==ViewPage.Defense)return x>=6&&x<Width-6&&y>=207&&y<232?DefenseToggle:-1;
    if(GbaTracker)return PartyCardHit(x,y);
    if(x<5||x>=Width-5||y<61||y>=229||(y-61)%28==27)return -1;
    int slot=(y-61)/28;
    return slots[slot]==null?-1:x<36?220+slot:30+slot;
   }
   if(page==ViewPage.Menu){
    int column=x<Width/2?0:1;
    if(y>=198)return HasRoamers&&column==0?43:44;
    if(y>=102&&y<134&&column==1)return 45;
    return y>=38?20+((y-38)/32)*2+column:15;
   }
   if(page==ViewPage.History||page==ViewPage.Seen){
    if(IronHistory){
     if(y<53)return x>=Width-56?16:x>=Width-126?45:-1;
     if(y<HistoryTop)return 51;
    }else if(y<61&&x>=Width-56)return 16;
    else if(CanGroupMoves&&y<61&&x>=Width-155)return 158;
    if(y>=HistoryTop+HistoryPitch*HistorySize){
     int total=HistoryRows().Count;
     if(total<=HistorySize||x>=Width/2-30&&x<Width/2+30)return -1;
     if(x<Width/2)return IronHistory||scroll>0?41:-1;
     return IronHistory||scroll+HistorySize<total?42:-1;
    }
    int row=(y-HistoryTop)/HistoryPitch;
    return y>=HistoryTop&&HistoryLink(row)>0?150+row:-1;
   }
   if(page==ViewPage.Catch){
    int dx=x-Width+160;
    if(y>=55&&y<77&&dx>=0&&dx<156&&dx%39<37)return dx/39==3?CatchOneHp:71+dx/39;
    return y<55&&x>=Width-60?74:-1;
   }
   if(page==ViewPage.Battle&&fieldPage>0&&y>=205&&y<234){
    for(int scope=0;scope<8;scope++)
     if(firstEffect[scope]>=0&&ScopeBox(scope).Contains(x,y))return FieldScopeHit+1+scope;
    if(x>=0&&x<26&&fieldPage>1)return 41;
    if(x>=Width-26&&x<Width&&fieldPage<EffectPages)return 42;
    if(x>=ScopeEdge&&x<Width-ScopeEdge&&fieldEffects.Count>0)return FieldScopeHit;
    return -1;
   }
   if(page==ViewPage.Battle&&fieldPage>0&&y>=66&&y<204){
    int move;
    int effectIndex=FieldEffectAt(y);
    if(effectIndex<0)return -1;
    if(x>=Width*3/5&&fieldOrigins.ContainsKey(effectIndex))return DelayedSourceHit+effectIndex;
    if(fieldAbilities.TryGetValue(effectIndex,out move))return FieldAbilityHit+move;
    if(x>=Width/2&&(pledgePartners.TryGetValue(effectIndex,out move)||affectedMoves.TryGetValue(effectIndex,out move)))return 1000+move;
    int sourceSlot;
    if((x>=Width*3/5||!fieldMoves.ContainsKey(effectIndex))&&fieldSources.TryGetValue(effectIndex,out sourceSlot))
     return SourceHit+sourceSlot;
    return fieldMoves.TryGetValue(effectIndex,out move)?1000+move:-1;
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
    if(y>=37&&y<60&&x>=6&&x<Width-6)return BagHit(((x-6+1)*BagTabs-1)/(Width-12));
    if(y>=66&&y<192&&x>=6&&x<Width-6){
     int row=BagItemHit+(y-66)/21;
     return BagItemAt(row)>=0?row:-1;
    }
    if(y>=197&&y<225){
     if(x<72&&CanPageBag(-1))return 84;
     if(x>=122&&x<194&&CanPageBag(1))return 85;
     if(x>=Width-64)return 86;
    }
    return -1;
   }
   if(statsOpen&&!bagOpen&&page==ViewPage.Home&&y>=134&&!(hideValues&&pick>=6)){
    if(y>=Footer)return x<142?58:59;
    if(y>=166&&y<183)return 59;
    return 14;
   }
   if(x>=61&&x<Width-(ds?142:122)&&y>=(NdsRows&&pick>=6?52:ds?51:65)&&y<(ds?65:81)&&
      (NdsRows||pick<6||ViewedMember.Length>=32&&ViewedMember[0]==265&&PersonalBranch(265,ViewedMember)!=0))return 50;
   if(x>=Width-142&&x<Width-122&&y>=35){
    if(GbaTracker&&y<52)return 18;
    if(PinVisible&&y>=66&&y<80)return PinHit;
    if(ds&&y<71)return y<53?52:53;
   }
   if(GbaTracker&&x>=6&&x<22&&y>=35&&y<51&&IsShiny(ViewedMember))return 79;
   if(x<61&&y<110)return y>=81?22:20;
   if(x>=61&&x<Width-122&&y>=35&&y<52)return 46;
   if(x>=Width-122-AccEvaWidth&&x<Width-122&&y>=80&&y<110&&AccEvaVisible)return y<94?65:66;
   if(x>=61&&x<Width-122&&y>=80&&y<110&&(x>=Width-140||showVisits)&&VisitText(pick)!=null)return VisitHit;
   if(x>=61&&x<Width-122&&y>=80&&y<94){
    if(AlternateAbility(ViewedMember)>0)return 88;
    if(StatCopyText(87).Length>0)return 87;
   }
   if(x>=61&&x<Width-122&&y>=94&&y<110)return 47;
   if(detail>=0&&!statsOpen&&y>=MovesY&&y<Footer){
    if(HasTargetRows(ScreenMove(detail))){
     if(y<TargetRowsY)return x<Width-48?48:10+detail;
     if(FoeColumns==1&&y>=TargetRowsY+TargetRowHeight(1))return 10+detail;
     int count=TargetCount,row=(y-TargetRowsY)/TargetRowHeight(count);
     if(row>=count)return -1;
     int slot=TargetSlot(row);
     return ViewedTarget(slot)==null?-1:TargetRowHit+slot;
    }
    if(x<Width-65)return 48;
   }
   if(y>=134&&y<MovesY&&x<Width-148&&!statsOpen)return x<MoveProgressEdge?26:51;
   if(y>=Footer&&(CatchFooter||StageView&&catchState!=null&&x>=Width-152&&x<Width-82))return 70;
   if(y>=Footer&&battleStat==7&&x<Width-152&&BattleRouteMethod()!=null)return 608;
   if(y>=Footer&&battleStat==6&&FieldSummary!=null&&x<(catchState==null?Width-82:Width-152))return 77;
   if(y>=Footer&&DamageView&&enemyMove>0&&x<(catchState==null?Width-82:Width-152))return 75;
   if(StageView&&y>=Footer)return 29;
   // GBA TrackerScreen gives each hidden stat its own marking button.
   if(GbaPredictionBoxes&&ViewedMember!=null&&y>=36&&y<120&&PredictionBox((y-36)/14).Contains(x,y))
    return PredictionHit+(y-36)/14;
   // NDS MainScreen: the six prediction labels are independent of IV/EV.
   if(NdsRows&&pick>=6&&ViewedMember!=null&&!statsOpen&&detail<0&&
      y>=36&&y<120&&x>=Width-96&&x<Width-82)return PredictionHit+(y-36)/14;
   if(StageView&&x>=Width-122&&x<Width-82&&y>=50&&y<120)return 60+(y-50)/14;
   if(y>=Footer&&CubeTrainerLink&&x>=Width-140)return 78;
   if(y>=Footer&&TrainerSummaryView)return 607;
   if(y>=Footer&&RouteView)return 56;
   if(y>=Footer&&StepView)return x>=Width-58?55:54;
   if(y>=Footer)return 24;
   if(x>=Width-122&&y<134){
    if(x<Width-54&&OpponentDexHit(19))return 19;
    return hideValues&&pick>=6?-1:9;
   }
   if(y>=111&&y<134&&x>=6&&CubeStrip){
    int index=(x-6)/CubeSpan;
    if(index<cubeCount)return 600+index;
    if(CubeLookup().Contains(x,y))return 606;
   }
   if(ndsRouteBounds.Contains(x,y)&&NdsRouteProgress()!="")return NdsRouteHit;
   if(y>=111&&y<134&&(RouteShortcut(ViewedMember).Contains(x,y)||
      WildRouteLink&&x>=6&&x<Width-122))return 17;
   if(TrainerStrip&&y>=111&&y<134&&x>=6&&x<Math.Min(Width-122,56+16*trainerTeams[opposingTrainer].Count))return 78;
   if(y>=111&&y<134&&HasBagSummary)return BagSummaryHit(x,ViewedMember);
   if(y>=MovesY&&y<Footer){
    if(statsOpen)return 14;
    int i=(y-MovesY)/16;
    if(detail>=0)return detail+10;
    if(NdsRows&&pick<6&&ScreenMove(i)==237&&x>=7&&x<39)return x<23?HiddenPrev:HiddenNext;
    if(ScreenMove(i)>0)return 10+i;
   }
   return -1;
  }
  protected override void Dispose(bool disposing){
   if(disposing){CloseLeadViewer();foreach(var image in repelIcons)if(image!=null)image.Dispose();sparkleTimer.Dispose();hiddenLabelTimer.Dispose();footerTimer.Dispose();portraitTimer.Dispose();if(levelGrid!=null)levelGrid.Dispose();if(routeGrid!=null)routeGrid.Dispose();if(moveGrid!=null)moveGrid.Dispose();if(bagGrid!=null)bagGrid.Dispose();if(defenseGrid!=null)defenseGrid.Dispose();tip.Dispose();foreach(var v in sprites.Values)v.Dispose();foreach(var b in badges)if(b!=null)b.Dispose();foreach(var ball in trainerBalls)if(ball!=null)ball.Dispose();foreach(var icon in conditions)if(icon!=null)icon.Dispose();foreach(var icon in emptyTypes)if(icon!=null)icon.Dispose();foreach(var icon in typeIcons)if(icon!=null)icon.Dispose();fonts.Dispose();}
   base.Dispose(disposing);
  }
  // Special GBA sprites are not species IDs. Preserve real slots without
  // passing unrevealed data to the observation log or battle analysis.
  int partyEggs,ghostLevel;
  readonly long[][] eggMembers=new long[6][];
  bool showEggData;
  bool IsPartyEgg(int i){return i>=0&&i<6&&(partyEggs&(1<<i))!=0;}
  bool ViewingGhost{get{return ghostLevel>0&&pick==6&&pinnedFoe==null;}}
  void ApplyEggVisibility(){
   if(!GbaTracker)return;
   for(int i=0;i<6;i++)if(IsPartyEgg(i))slots[i]=showEggData?eggMembers[i]:null;
   if(!showEggData&&IsPartyEgg(pick))SelectBattler(FirstAlly);
  }
  static int ReadMarker(string[] data,string prefix,int max){
   string line=Array.Find(data,v=>v.StartsWith(prefix,StringComparison.Ordinal));
   int n;
   return line!=null&&int.TryParse(line.Substring(prefix.Length),out n)&&n>0&&n<=max?n:0;
  }
  string[] cubeSource;
  uint? cubeOwner;
  int cubeSlot,cubeCount,cubeIndex,cubeFainted;
  long[] cubeSelection,cubePreview;
  readonly long[][] cubeRoster=new long[6][];
  readonly int[] cubePositions=new int[2];
  readonly Dictionary<int,long[]> cubeLive=new Dictionary<int,long[]>();
  readonly Dictionary<int,long[]> cubeOriginal=new Dictionary<int,long[]>();
  int cubeOrdinal{get{
   if(cubePreview==null&&pick>=6&&pick<=7&&cubePositions[pick-6]>0)return cubePositions[pick-6];
   return cubeIndex;
  }}
  readonly int[] cubeSpecies=new int[6],cubeHp=new int[6],cubeMaxHp=new int[6];
  bool CubeStrip{get{return CubeStats&&pick>=6&&cubeCount>0&&pinnedFoe==null&&ViewedMember!=null;}}
  bool CubeTrainerLink{get{return CubeStrip&&opposingTrainer>0&&page==ViewPage.Home&&!statsOpen&&!bagOpen;}}
  int CubeSpan{get{return Math.Min(23,Math.Max(1,(Width-150-(showPid||PokerusText(ViewedMember)!=""?56:0))/cubeCount));}}
  int CubeDex(int index){return int.Parse(stats[cubeSpecies[index]-1].Split()[0]);}
  Rectangle CubeLookup(){
   ReadRoutes();
   return EncountersFor(CubeDex(cubeOrdinal-1))==null?Rectangle.Empty:new Rectangle(6+cubeCount*CubeSpan,111,22,23);
  }
  string[] ReadCubeField(string[] view,int[] occupied,string field){
   string[] lanes=field.Substring(11).Split('|');
   if(lanes.Length!=4)return view;
   int[] position={-1,-1,-1,-1};
   string[] rows={"-","-","-","-"};
   for(int lane=0;lane<4;lane++){
    int i;long[] member,original,details;
    string[] parts=lanes[lane].Split(';');
    if(parts.Length!=3||!int.TryParse(parts[0],out i)||i<0||i>=6||
       !Numbers(parts[1].Split(' '),out member)||!ValidMember(member)||member[10]==0||
       !Numbers(parts[2].Split(' '),out details)||(details.Length!=4&&details.Length!=18)||
       details[0]<0||details[0]>16||details[1]<0||details[1]>16||details[2]!=0||details[3]<1||details[3]>76)continue;
    int ordinal=0;
    if(lane<2){
     if(!Numbers(view[2+i].Split(' '),out original)||!ValidMember(original))continue;
    }else{
     ordinal=Array.IndexOf(occupied,i,0,cubeCount)+1;
     if(ordinal==0)continue;
     original=cubeRoster[ordinal-1];
    }
    if(!SameEncounter(member,original)||member[2]!=original[2])continue;
    if((lane&1)!=0&&position[lane-1]==i)continue;
    int index=lane<2?i:lane+4;
    long[] live=new long[2+details.Length];
    live[0]=index;live[1]=member[1];Array.Copy(details,0,live,2,details.Length);
    if(live.Length==20&&!ValidTransform3(live))continue;
    position[lane]=i;rows[lane]=parts[1];
    cubeLive[index]=live;cubeOriginal[index]=original;
    if(lane>=2){
     cubePositions[lane-2]=ordinal;
     cubeHp[ordinal-1]=(int)member[10];cubeMaxHp[ordinal-1]=(int)member[4];
     cubeFainted&=~(1<<(ordinal-1));
    }
   }
   if(position[2]<0&&position[3]<0){
    cubeLive.Clear();cubeOriginal.Clear();return view;
   }
   for(int i=0;i<2;i++)if(position[i]>=0)view[2+position[i]]=rows[i];
   view[8]=rows[2];
   var normalized=new List<string>(view);
   normalized.Add("foe-slots "+position[2]+" "+position[3]);
   if(position[1]>=0||position[3]>=0)normalized.Add("double "+position[1]+" "+rows[3]);
   cubeLead=position[0];
   return normalized.ToArray();
  }
  int cubeLead=-1,cubeReturnLane=-1;
  string[] SelectCubeEnemy(string[] data,uint? trainer,int step){
   // real96 exposes party order, not battlefield positions. Keep the raw
   // snapshot intact for automation and for repeated wheel navigation.
   string line=Array.Find(data,s=>s.StartsWith("cube-roster "));
   string[] tail=line==null?null:line.Substring(12).Split('|');
   long[] previous=cubeOwner==trainer?cubeSelection:null;
   bool preview=cubePreview!=null&&pick>=6;
   cubeSource=null;cubeSelection=cubePreview=null;cubeCount=cubeIndex=cubeFainted=0;
   cubeLive.Clear();cubeOriginal.Clear();cubeLead=cubeReturnLane=-1;
   Array.Clear(cubePositions,0,2);Array.Clear(cubeSpecies,0,6);Array.Clear(cubeRoster,0,6);
   string[] rows=new[]{data[8],"-","-","-","-","-"};
   if(tail!=null&&tail.Length==5)Array.Copy(tail,0,rows,1,5);
   var occupied=new int[6];
   int current=-1,firstLive=-1;
   for(int i=0;i<6;i++){
    long[] member;
    if(rows[i]=="-"||!Numbers(rows[i].Split(' '),out member)||!ValidMember(member))continue;
    // Slots can move. Follow this individual, not just its species or slot.
    if(SameEncounter(previous,member)&&(current<0||i==cubeSlot))current=cubeCount;
    if(member[10]==0)cubeFainted|=1<<cubeCount;
    else if(firstLive<0)firstLive=cubeCount;
    cubeSpecies[cubeCount]=(int)member[0];
    cubeHp[cubeCount]=(int)member[10];
    cubeMaxHp[cubeCount]=(int)member[4];
    occupied[cubeCount]=i;
    cubeRoster[cubeCount++]=member;
   }
   if(cubeCount==0){cubeSlot=0;return data;}
   if(current<0){preview=false;current=Math.Max(0,firstLive);}
   cubeIndex=(current+step+cubeCount)%cubeCount+1;
   cubeSlot=occupied[cubeIndex-1];
   cubeSelection=cubeRoster[cubeIndex-1];
   cubeSource=data;cubeOwner=trainer;
   var view=(string[])data.Clone();
   view[8]=rows[cubeSlot];
   string field=Array.Find(data,s=>s.StartsWith("cube-field "));
   if(field!=null){
    view=ReadCubeField(view,occupied,field);
    if(preview&&cubeLive.Count!=0){
     cubeReturnLane=Array.IndexOf(cubePositions,cubeIndex);
     if(cubeReturnLane<0)cubePreview=cubeSelection;
    }
   }
   return view;
  }
  void CycleCubeEnemy(int step){
   if(cubeSource==null||cubeCount<2||pinnedFoe!=null)return;
   if(cubeLive.Count!=0){
    int index=(cubeOrdinal-1+step+cubeCount)%cubeCount;
    int lane=Array.IndexOf(cubePositions,index+1);
    SelectBattler(lane>=0?6+lane:FirstFoe);
    cubeIndex=index+1;cubeSelection=cubeRoster[index];
    if(lane<0)cubePreview=cubeSelection;
    Invalidate();return;
   }
   SelectCubeEnemy(cubeSource,cubeOwner,step);
   UpdateTeam(cubeSource,cubeOwner);
   RefreshTabHover();
   Invalidate();
  }
  bool ValidMember(long[] a){
   return a.Length>=20&&a[0]>0&&a[0]<=stats.Length&&!String.IsNullOrEmpty(stats[a[0]-1])&&stats[a[0]-1]!="0"&&
    a[4]>0&&a[10]>=0&&a[10]<=a[4]&&a[1]>=0&&a[1]<=uint.MaxValue&&
    a[2]>=1&&a[2]<=100&&a[11]>=0&&a[11]<=(ds?abilities.Length:1);
  }
  public void UpdateTeam(string[] data,uint? trainer=null){
   // Validate before applying any part of the snapshot. An interrupted read
   // must invalidate the same live data as a disconnected emulator.
   if(data==null||data.Length<10||Array.IndexOf(data,null)>=0)data=PartyReader.Empty();
   var flags=data[9].Split(' ');
   long[] dataFlags;
   if(!Numbers(flags,out dataFlags)||flags.Length<2||dataFlags[0]<-1||dataFlags[0]>5){
    data=PartyReader.Empty();
    flags=data[9].Split(' ');
    Numbers(flags,out dataFlags);
   }
   if(CubeStats){
    uint owner;
    data=SelectCubeEnemy(data,trainer??(uint.TryParse(data[1],out owner)?owner:(uint?)null),0);
    if(cubeLive.Count>0)dataFlags[0]=cubeLead;
   }
   if(generation>=4||hoenn||kanto||CubeStats)ReadCare(Array.Find(data,line=>line.StartsWith("care ")));
   if(GbaTracker)ReadCounts3(Array.Find(data,line=>line.StartsWith("counts3 ")));
   if(records4||GbaTracker)ReadTrainer4(Array.Find(data,line=>line.StartsWith(GbaTracker?"trainer3 ":"trainer4 ")));
   if(generation==5)ReadCounts5(Array.Find(data,line=>line.StartsWith("counts5 ")));
   if(HasPwt)ReadPwt(Array.Find(data,line=>line.StartsWith("pwt ")));
   int previousBranchRevision=branchRevision;
   uint id;
   uint? liveTrainer=trainer??(uint.TryParse(data[1],out id)?id:(uint?)null);
   if(liveTrainer.HasValue)SwitchLog(liveTrainer.Value.ToString("X8"));
   // Empty snapshots can interrupt a battle briefly. A team without a
   // trainer, however, must never append to the previous owner's file.
   else if(generation>=6||Array.FindIndex(data,2,7,line=>line!="-")>=0)SwitchLog(null);
   if(hoenn||kanto||records4||generation>=5||CubeStats)ReadCounters(Array.Find(data,line=>line.StartsWith("stats ")));
   if(TotalSteps>=0&&TotalSteps<stepsBase)stepsBase=0;
   ReadRepel(Array.Find(data,line=>line.StartsWith("repel ")));
   var loc=Array.Find(data,line=>line.StartsWith("map "));
   string location=Array.Find(data,r=>r.StartsWith("location "));
   string roamLine=Array.Find(data,r=>r.StartsWith("roam "));
   var areaLine=Array.Find(data,line=>line.StartsWith("wild-area "));
   var rodLine=Array.Find(data,line=>line.StartsWith("fishing-rod "));
   var fight=Array.Find(data,line=>line.StartsWith("battle "));
   var inventory=Array.Find(data,line=>line.StartsWith("balls "));
   var safari=GbaTracker?Array.Find(data,line=>line.StartsWith(SafariPrefix,StringComparison.Ordinal)):null;
   var stones=Array.Find(data,line=>line.StartsWith("stones "));
   if(!(hoenn||kanto||CubeStats||ds)||stones==null||!int.TryParse(stones.Substring(7),out stoneMask)||stoneMask<0||stoneMask>(generation==7?1023:ds?511:gameGroup=="GXX"?255:63))stoneMask=0;
   var pair=Array.Find(data,line=>line.StartsWith("double "));
   var triple=generation==5?Array.Find(data,line=>line.StartsWith("triple ")):null;
   var layout=Array.Find(data,line=>line.StartsWith("layout "));
   var wins=Array.Find(data,line=>line.StartsWith("trainers "));
   var namesLine=Array.Find(data,line=>line.StartsWith("names "));
   var attack=Array.Find(data,line=>line.StartsWith("attack "));
   string usedLine=GbaTracker?Array.Find(data,line=>line.StartsWith("used3 ")):null;
   long[] usedEvent=null;
   if(usedLine!=null&&(!Numbers(usedLine.Substring(6).Split(' '),out usedEvent)||usedEvent.Length!=3||
      usedEvent[2]<1||usedEvent[2]>354||usedEvent[2]==165))usedEvent=null;
   ReadAttack(attack);
   if(hoenn||kanto){
    string keys=Array.Find(data,line=>line.StartsWith("pal-keys "));
    if(keys==null||!int.TryParse(keys.Substring(9),out palKeys))palKeys=0;
    if(palKeys!=0)lastInput=Environment.TickCount;
    ReadGbaHistory(data[0],Array.Find(data,line=>line.StartsWith("pal-history ")));
   }
   var escapeLine=GbaTracker?Array.Find(data,line=>line.StartsWith("escape-by ")):null;
   var wrappedLine=GbaTracker?Array.Find(data,line=>line.StartsWith("wrapped-by ")):null;
   var terrainLine=GbaTracker?Array.Find(data,line=>line.StartsWith("battle-terrain ")):null;
   var fieldStatus=Array.Find(data,line=>line.StartsWith(generation==4?"field4 ":generation==5?"field5 ":"field-status "));
   var sideStatus=Array.Find(data,line=>line.StartsWith("side-status "));
   var effects=Array.Find(data,line=>line.StartsWith("volatile ")||generation==4&&line.StartsWith("volatile4 ")||generation==5&&line.StartsWith("volatile5 "));
   var delayed=Array.Find(data,line=>line.StartsWith("delayed "));
   string activePrefix="active"+generation+" ";
   var battlers=generation>=3&&generation<=5?Array.FindAll(data,line=>line.StartsWith(activePrefix)):new string[0];
   var trainerOrder=Array.Find(data,line=>line.StartsWith("trainer-active "));
   var trainerGear=Array.Find(data,line=>line.StartsWith("trainer-gear "));
   var trainerStats=Array.Find(data,line=>line.StartsWith("trainer-stats "));
   var trainerParty=Array.Find(data,line=>line.StartsWith("trainer-party "));
   var contents=Array.Find(data,line=>line.StartsWith("bag "));
   var ecLine=generation>=6?Array.Find(data,line=>line.StartsWith("ec ")):null;
   var genderLine=Array.Find(data,line=>line.StartsWith("genders "));
   var rivalLine=Array.Find(data,line=>line.StartsWith("rival-name "));
   var resultLine=Array.Find(data,line=>line.StartsWith("battle-result "));
   multiFoeColumns=generation!=5?0:Array.IndexOf(data,"formation5 multi3")>=0?3:Array.IndexOf(data,"formation5 multi2")>=0?2:0;
   bool tripleLayout=generation==5&&Array.IndexOf(data,"formation5 triple")>=0;
   ordinaryDouble=generation==4?Array.IndexOf(data,"formation4 double")>=0:
    generation==5&&Array.IndexOf(data,"formation5 double")>=0||CubeStats&&pair!=null;
   int tile=ReadPlayerTile(Array.Find(data,line=>line.StartsWith("player-tile ")));
   bool knownTrainer=liveTrainer.HasValue;
   bool wildEncounter=knownTrainer&&(NdsRows&&trainerParty==null||generation>=6)&&Array.IndexOf(data,"wild-encounter")>=0;
   string key=(CubeStats?String.Join(",",cubeSpecies)+"|":"")+cubeOrdinal+"/"+cubeCount+"|"+knownTrainer+"|"+wildEncounter+"|"+tile+"|"+multiFoeColumns+"|"+(tripleLayout?"triple":ordinaryDouble?"double":"")+String.Join("|",battlers)+resultLine+ecLine+genderLine+rivalLine+contents+delayed+effects+sideStatus+wrappedLine+escapeLine+terrainLine+fieldStatus+attack+usedLine+String.Join("|",data,2,8)+loc+pair+triple+layout+wins+areaLine+rodLine+fight+inventory+namesLine+roamLine+stones+location+trainerParty+"|"+trainerStats+"|"+trainerGear+"|"+trainerOrder+Array.Find(data,line=>line.StartsWith("foe-slots "));
   string kind3=GbaTracker?Array.Find(data,line=>line=="encounter3 W"||line=="encounter3 T"):null;
   string ctrLine=generation>=6&&knownTrainer?Array.Find(data,line=>line.StartsWith("ctr-party ")):null;
   if(ctrLine!=null)key+="|"+ctrLine;
   string cubeBattleLine=CubeStats?Array.Find(data,line=>line.StartsWith("cube-battle ")):null;
   if(CubeStats)key+="|"+cubeFainted+"|"+Array.Find(data,line=>line.StartsWith("cube-field "))+"|"+Array.Find(data,line=>line.StartsWith("cube-roster "))+"|"+cubeBattleLine;
   if(kind3!=null)key+="|"+kind3;
   if(safari!=null)key+="|"+safari;
   if(TwoRegions){
    kantoUnlocked=ReadMarker(data,"league4 ",255)>=3;
    key+="|"+kantoUnlocked;
   }
   bool wasGhost=ghostLevel>0,selectedWasEgg=IsPartyEgg(pick);
   partyEggs=GbaTracker?ReadMarker(data,"egg-slots ",63):0;
   ghostLevel=kanto?ReadMarker(data,"ghost-foe ",100):0;
   battleTurn=GbaTracker||NdsRows?ReadMarker(data,"battle-turn ",NdsRows?10000:256):0;
   key+="|"+partyEggs+"|"+ghostLevel+"|"+battleTurn;
   ordinaryTriple=tripleLayout;
   ExpireTrainerSummary(data[0]);
   if(last==key){AdvanceGbaButtons(data[0]);return;}
   int previousRoute=currentRoute;
   var previousRoom=sharedRoom;
   int previousFieldPage=fieldPage;
   var words=namesLine==null?new string[0]:namesLine.Split(' ');
   for(int i=0;i<6;i++)nicknames[i]=words.Length==7?DecodeName(words[i+1]):"";
   bool redrawTeam=false;
   if(hoenn||kanto){
    bool flagsChanged=lastFlags!=wins||lastLayout!=layout||tile!=playerTile;
    playerTile=tile;
    SetRoute(layout,wins);
    flagsChanged|=ReadFallenSlots(trainerParty,trainerStats);
    redrawTeam=flagsChanged;
   }
   else if(HasRouteLocation){
    ReadMappedLocation(location);
   }
   if(NdsRows){
    redrawTeam=ReadFallenSlots(trainerParty,trainerStats);
    if(knownTrainer&&opposingTrainer>0)RememberBranch(opposingTrainer,false);
    redrawTeam|=previousBranchRevision!=branchRevision;
   }
   if(previousRoute!=currentRoute||previousRoom!=sharedRoom){
    previewRoute=0;
    routePreviews.Clear();routeCards.Clear();
    if(hover==56)SetRouteHint(currentRoute>0&&RouteView?RouteHint(0):"");
    if(currentRoute==0)routeSummary="";
    if(refreshRouteIndex!=null)refreshRouteIndex();
   }
   if(NdsRows&&HasRoamers)ReadRoamers(roamLine,liveTrainer);
   mapInfo=null;
   previousRoamerMap=-1;
   if(gameGroup=="BPE"){
    var history=Array.Find(data,line=>line.StartsWith("roam-prev "));
    int prev;
    if(history!=null&&int.TryParse(history.Substring(10),out prev))previousRoamerMap=prev;
   }
   if(loc!=null){
    long[] map;
    if(Numbers(loc.Substring(4).Split(' '),out map)&&map.Length==8)mapInfo=Array.ConvertAll(map,v=>(int)v);
   }
   var foeOrder=Array.Find(data,line=>line.StartsWith("foe-slots "));
   int leftNo,rightNo;
   var orderFields=(foeOrder??"").Split(' ');
   wishLeft=orderFields.Length==3&&int.TryParse(orderFields[1],out leftNo)?leftNo:-1;
   wishRight=orderFields.Length==3&&int.TryParse(orderFields[2],out rightNo)?rightNo:-1;
   enemyLeft=wishLeft>=0&&wishLeft<6?wishLeft+1:1;
   enemyRight=wishRight>=0&&wishRight<6?wishRight+1:2;
   int active=(int)dataFlags[0];
   if(IsPartyEgg(active))active=-1;
   mask=generation==7?-1:(int)dataFlags[1];
   if(generation==7){
    int stamps=dataFlags[1]>=0&&dataFlags[1]<=0x7fff?(int)dataFlags[1]:-1;
    if(stampMask!=stamps){stampMask=stamps;RefreshStamps();}
   }
   bag=flags.Length>=3&&dataFlags[2]>=0&&dataFlags[2]<=100&&flags.Length==3+3*dataFlags[2]?dataFlags:null;
   AddBattleItems(contents);
   if(bag==null||!NdsRows&&bag[2]==0)bagOpen=false;
   else if(bagOpen)FilterBag(bagFilter);
   liveBattlers.Clear();originalMembers.Clear();
   bool hoveredWildRoute=hover==NdsRouteHit;
   wildRouteSlots=0;
   partyEc=ecLine==null?null:ecLine.Split();
   partyGenders=genderLine==null?new string[0]:genderLine.Split();
   var previousFoe=slots[6];
   var previousRight=slots[7];
   var previousThird=slots[8];
   bool wasOnField=pick==lead||pick==partner||pick==thirdPartner;
   var previousPick=slots[pick];
   int priorDetailMove=TrackingFoe?ScreenMove(detail):0;
   var extra=pair==null?new string[0]:pair.Split(new[]{' '},3);
   if(extra.Length!=3||!int.TryParse(extra[1],out partner)||partner<0||partner>=6||partner==active||IsPartyEgg(partner))partner=-1;
   var lastPair=triple==null?new string[0]:triple.Split(new[]{' '},3);
   bool multiTriple=extra.Length==3&&extra[1]=="-1"&&lastPair.Length==3&&lastPair[1]=="-1";
   if((partner<0&&!tripleLayout)||lastPair.Length!=3||!int.TryParse(lastPair[1],out thirdPartner)||thirdPartner<0||thirdPartner>=6||thirdPartner==partner||thirdPartner==active||IsPartyEgg(thirdPartner))thirdPartner=-1;
   observedForms.Clear();
   for(int i=0;i<slots.Length;i++){
    var parts=(i<7?data[2+i]:i==8?(thirdPartner>=0||multiTriple||tripleLayout&&lastPair.Length==3?lastPair[2]:"-"):extra.Length==3?extra[2]:"-").Split(' ');slots[i]=null;
    if(i<6)eggMembers[i]=null;
    else if(ghostLevel>0)continue;
    long[] a;
    if(parts.Length<20||!Numbers(parts,out a)||!ValidMember(a))continue;
    if(IsPartyEgg(i)){
     eggMembers[i]=a;
     if(showEggData)slots[i]=a;
     continue;
    }
    // Gen V ChangeForm also mutates the battle copy of the party. Only
    // a matched live battler below may reapply a battle-only form.
    if(generation==5&&(a.Length==34||a.Length==41)&&(a[0]==351||a[0]==421||a[0]==555||a[0]==648))
     a[a.Length-1]=0;
    long[] observation=a;
    long[] cubeBattle;
    if(CubeStats&&cubeLive.TryGetValue(i,out cubeBattle)){
     observation=cubeOriginal[i];
     if(cubeBattle.Length==20){
      Array.Copy(cubeBattle,7,a,5,5);
      Array.Copy(cubeBattle,12,a,12,8);
     }
     liveBattlers[a]=cubeBattle;
    }
    if(generation>=6&&a.Length==44){
     long first=a[41],second=a[42],skill=a[43];
     Array.Resize(ref a,41);
     observation=a;
     if(first>=0&&first<=17&&second>=0&&second<=17&&skill>0&&skill<=abilities.Length&&HasStages(a)){
      a=(long[])observation.Clone();
      a[11]=skill;
      liveBattlers[a]=new long[]{i,a[1],first,second,0};
     }
    }
    if(generation==3?a.Length==40:a.Length==41)foreach(string row in battlers){
     long[] live;
     if(Numbers(row.Substring(8).Split(),out live)&&(live.Length==5||(generation==3&&(live.Length==6||ValidTransform3(live)))||
        (generation==5&&ValidBattle5(live)&&live[5]>=0&&live[5]<=164&&live[6]>=0&&live[6]<=638&&live[7]>=0&&live[7]<32&&ValidEffectFlags(live[8]&~64L,live[6]))||
        (generation==4&&live.Length==17&&ValidEffectFlags(live[16],0)&&live[5]>0&&live[5]<=493&&live[6]>=0&&live[6]<=123))&&live[0]==i&&live[1]==a[1]&&
        live[2]>=0&&live[2]<17&&live[3]>=0&&live[3]<17&&(generation==4||generation==5&&live.Length>=9?live[4]>0&&live[4]<=10000:live[4]==0||generation==3&&live[4]==1)){
      if(generation==4&&live.Length==17){
       observation=(long[])a.Clone();
       Array.Copy(live,6,observation,11,9);
       observation[40]=live[15];
       string prefix="original4 "+i+" "+a[1]+" "+a[0]+" "+a[29]+" ";
       string saved=Array.Find(data,line=>line.StartsWith(prefix,StringComparison.Ordinal));
       long[] original;
       if(saved!=null&&Numbers(saved.Substring(prefix.Length).Split(),out original)&&original.Length==6&&
          original[5]>=0&&original[5]<=536&&Array.FindIndex(original,0,5,v=>v<1||v>999)<0){
        Array.Copy(original,0,observation,5,5);
        observation[20]=original[5];
       }
      }
      if(generation==5&&live.Length>=9){
       // Do not persist temporary ability, held item or form changes.
       a=(long[])observation.Clone();
       a[11]=live[5];a[20]=live[6];
       // TransformSet restores the original species, but not the copied form.
       if(live.Length!=22)a[40]=live[7];
       if(live.Length>=22){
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
    if(generation==5&&observation.Length>=30){
     string prefix="original5 "+i+" "+observation[1]+" "+observation[0]+" "+observation[29]+" ";
     string saved=Array.Find(data,line=>line.StartsWith(prefix,StringComparison.Ordinal));
     long[] original;
     if(saved!=null&&Numbers(saved.Substring(prefix.Length).Split(),out original)&&original.Length==8){
      bool valid=true;
      for(int j=0;j<8;j+=2)
       if(original[j]<0||original[j]>559||original[j+1]<0||original[j+1]>64)valid=false;
      if(valid){
       observation=(long[])observation.Clone();
       Array.Copy(original,0,observation,12,8);
      }
     }
    }
    reportedGbaMove=i>=6&&usedEvent!=null&&usedEvent[0]==i&&usedEvent[1]==a[1]?(int)usedEvent[2]:0;
    if(observation!=a)originalMembers[a]=observation;
    Observe(observation,i>=6);
    if(i>=6&&ds&&(observation.Length==34||observation.Length==41)&&
       observation[observation.Length-1]>=0&&observation[observation.Length-1]<32){
     int dex=(int)observation[0];
     // The species browser follows the last form seen on the field.
     // A transformed opponent still belongs to its original record.
     long[] shown=BattleSpecies(a)==dex?a:observation;
     observedForms[dex]=generation>=6?RecordForm(shown):AppearanceIndex(shown,dex);
    }
    reportedGbaMove=0;
    if(wildEncounter&&i>=6&&liveBattlers.ContainsKey(a)){
     TrackWild(observation);
     if(NdsRows&&a[10]>0&&observation[3]>=0)wildRouteSlots|=1<<i;
    }
   }
   // Match the last observed level when two opponents share a species.
   foreach(var pairForm in observedForms)EncounterForm(pairForm.Key,pairForm.Value,null);
   if((GbaTracker||NdsRows)&&FirstFoe<0)ClearBattleMoves();
   if(hoenn||kanto||NdsRows){
    redrawTeam|=ReadTrainerActive(NdsRows?trainerOrder:foeOrder,trainerGear);
    if(redrawTeam&&refreshTrainerView!=null)refreshTrainerView();
   }
   if(generation>=6&&UpdateCtrTrainer(location,ctrLine)&&refreshTrainerView!=null)refreshTrainerView();
   if(CubeStats&&UpdateCubeTrainer(cubeBattleLine)&&refreshTrainerView!=null)refreshTrainerView();
   if(hiddenOwner!=null&&!SameEncounter(hiddenOwner,slots[pick])){hiddenPreview=0;hiddenOwner=null;hiddenLabelTimer.Stop();}
   if(!CanFocusFoe||focusedFoe>=6&&slots[focusedFoe]==null)focusedFoe=-1;
   if(gameGroup=="CPU"&&!firstFightComplete&&LeadMember!=null){
    if((active>=0||partner>=0||thirdPartner>=0)&&FirstFoe>=0)firstFightStarted=true;
    else if(firstFightStarted&&active<0&&FirstFoe<0)firstFightComplete=true;
   }
   // Pinning freezes only the opponent. Keep tracking our active slot
   // and invalidate its move detail when switching or learning a move.
   if(pinnedFoe==null||pick<6){
    int primary=active>=0||!(tripleLayout||ordinaryDouble)?active:partner>=0?partner:thirdPartner;
    bool lostPosition=(tripleLayout||ordinaryDouble)&&wasOnField&&pick<6&&pick!=active&&pick!=partner&&pick!=thirdPartner;
    // Keep the inspected battler and move detail when another column changes.
    bool stillActive=(tripleLayout||ordinaryDouble)&&(pick>=6||wasOnField&&!lostPosition)&&
     SameEncounter(previousPick,slots[pick]);
    if(!stillActive&&!(lockEnemy&&pick>=6&&ViewedMember!=null)&&(active!=lead||lostPosition)&&primary>=0&&primary<6&&slots[primary]!=null){pick=primary;detail=-1;}
    if(detail>=0&&detail<4&&previousPick!=null&&
       (!SameEncounter(previousPick,slots[pick])||(TrackingFoe?priorDetailMove!=ScreenMove(detail):previousPick[12+detail*2]!=slots[pick][12+detail*2]))){
     detail=hover=-1;detailPointer=null;tip.SetToolTip(this,"");Cursor=Cursors.Default;
    }
    var before=new[]{previousFoe,previousRight,previousThird};
    int next=-1;
    if(pinnedFoe==null&&followEnemy)for(int slot=6;slot<=8;slot++){
     if(slots[slot]!=null&&!SameEncounter(before[slot-6],slots[slot])){next=slot;break;}
    }
    // An opponent may disappear before the old active slot is cleared.
    // Resolve the next party view against this snapshot, not the old lead.
    if(ghostLevel>0&&pinnedFoe==null){
     if(followEnemy&&!wasGhost)next=6;
    }else if(next<0&&pick>=6&&!SameEncounter(before[pick-6],slots[pick]))
     next=slots[pick]!=null?pick:FirstFoe>=0?FirstFoe:
      (GbaTracker||NdsRows)?(PartyMember(primary)?primary:PartyLead):FirstAlly;
    if(next<0&&pick<6&&primary<0){
     // A fresh selection skips Eggs and fainted NDS members. When the
     // player explicitly selects a fainted member, keep it on updates.
     if(NdsRows&&slots[pick]!=null&&slots[pick][10]==0&&(previousPick==null||previousPick[10]>0))next=PartyLead;
     if(IsPartyEgg(pick)&&!selectedWasEgg&&LeadMember!=null)next=PartyLead;
    }
    // A bench preview belongs to an individual, not to the active lane
    // behind it. Follow it onto the field only if it actually switches in.
    if(cubeReturnLane>=0)next=6+cubeReturnLane;
    else if(cubePreview!=null){
     next=-1;
     if(pick<6||slots[pick]==null)pick=FirstFoe;
    }
    if(next>=0){
     pick=next;detail=hover=-1;detailPointer=null;tip.SetToolTip(this,"");
     statsOpen=bagOpen=false;
     if(followEnemy){page=ViewPage.Home;partyReturnSlot=-1;}
    }
   }
   if(hoenn||kanto){
    if(IsShiny(slots[6])&&!SameEncounter(previousFoe,slots[6]))StartSparkle(slots[6]);
    ReadCatch(fight,inventory,previousFoe,safari);
    terrainMethod=catchState==null||areaLine==null?null:areaLine.Substring(10);
    fishingMethod=catchState==null?null:rodLine=="fishing-rod 262"?"Old Rod":
     rodLine=="fishing-rod 263"?"Good Rod":rodLine=="fishing-rod 264"?"Super Rod":null;
    if(knownTrainer&&catchState!=null&&trainerParty==null)TrackWild(slots[6]);
    if(hover==17&&pick>=6){
     tip.SetToolTip(this,WildRouteLink?RouteHint(0):"");
     if(!WildRouteLink){hover=-1;Cursor=Cursors.Default;}
    }
    if(page==ViewPage.Catch&&catchState==null)page=ViewPage.Home;
   }
   if(knownTrainer&&(GbaTracker||NdsRows))
    TrackVisits(active,kind3!=null?kind3.Substring("encounter3 ".Length):trainerParty!=null?"T":GbaTracker&&catchState!=null?"W":null);
   if(active!=lead||!StageView)battleStat=-1;
   lead=active;last=key;
   if(page==ViewPage.Party&&dexPanel==null&&(hover>=30&&hover<36||hover>=220&&hover<238)){
    string caption=PartyCaption(hover);
    if(tip.GetToolTip(this)!=caption)tip.SetToolTip(this,caption);
    if(caption==""){hover=-1;Cursor=Cursors.Default;}
   }
   // Field rows can outlive the opponent during a transition. Resolve all
   // columns first so a vacant left slot does not erase a doubles battle.
   UpdateTrainerSummary(data[0],previousRoute);
   if(hover==607){
    if(TrainerSummaryView)tip.SetToolTip(this,routes[currentRoute-1].title+" · "+TrainerSummaryText());
    else{hover=-1;tip.SetToolTip(this,"");}
   }
   if(FirstFoe<0)ReadField(null,null,null,null);
   else{
    ReadField(fieldStatus,sideStatus,effects,delayed,terrainLine,wrappedLine,escapeLine);
    AddBattlerEffects(previousFieldPage,generation==4&&delayed!=null&&delayed.Split(' ').Length==25);
    AddWeatherEffects();
   }
   if(FirstFoe<0||fieldScope>=0&&EffectRow(0)<0)fieldScope=-1;
   if(fieldPage>0)fieldPage=Math.Min(fieldPage,EffectPages);
   if(hoveredWildRoute&&(hover!=NdsRouteHit||NdsRouteProgress()==""||dexPanel!=null)){
    HideRouteGrid();
    if(hover==NdsRouteHit){hover=-1;Cursor=Cursors.Default;}
   }else if(hover==NdsRouteHit&&previewRoute!=currentRoute)SetRouteHint(RouteHint(0));
   if(hover==56&&(ds||CubeStats)){
    if(!RouteView||dexPanel!=null)HideRouteGrid();
    else if(previewRoute!=currentRoute)SetRouteHint(RouteHint(0));
   }
   if(showLeadViewer)RefreshLeadViewer();
   AdvanceGbaButtons(data[0]);
   RecordHp();
   if(refreshChart!=null)refreshChart();
   if(refreshSpecies!=null)refreshSpecies();
   if(!ViewingGhost&&ViewedMember==null){
    pick=LeadMember!=null?PartyLead:Math.Max(0,FirstFoe);detail=-1;
   }
   SyncCoverage(false);
   if(bagGridActive){if(PreviewFilter(hover)>=0&&NdsRows&&HitBody(previewBagX,119)==hover)SetBagGrid(0,hover);else HideBagGrid();}
   RefreshDefenseGrid();
   RefreshStatHover();
   RefreshMemberHover();
   RefreshFieldHover();
   if(hover==VisitHit){
    string hint=VisitHint();
    if(hint.Length==0){hover=-1;Cursor=Cursors.Default;}
    if(tip.GetToolTip(this)!=hint)tip.SetToolTip(this,hint);
   }
   if(ds||GbaTracker)RefreshMoveHover();
   if(gridMove!=0&&page==ViewPage.History){
    int link=HistoryLink(hover-150);
    if(link!=gridMove){
     if(link>0)SetMoveGrid(link,BuildDexHint("M",link,UI.T("查看招式","Move details"),true));
     else HideMoveGrid();
    }
   }
   RefreshTabHover();
   if(IsLevelHover(hover))RefreshLevelHover();
   else HideLevelGrid();
   Invalidate();
  }
  static bool Numbers(string[] fields,out long[] values){
   values=new long[fields.Length];
   for(int i=0;i<fields.Length;i++)if(!long.TryParse(fields[i],out values[i]))return false;
   return true;
  }
  void Sprite(Graphics g,int id,int x,int y,int size,bool shiny=false,long[] member=null,int variant=0){
   if(member!=null&&id==member[0])id=BattleSpecies(member);
   int key=variant!=0?variant:PortraitKey(member);
   if(NdsRows&&key!=0&&DrawNdsForm(g,key,x,y,size,shiny))return;
   string file;
   if(id==410&&gbaDeoxysName.Length>0)key=GbaDeoxysIcon;
   if(formImages.TryGetValue(key,out file)){
    if(iconSet==5){
     int sheet=key==GbaDeoxysIcon?key+(dexVersion==7?1:dexVersion==107?2:3):key;
     if(DrawIndexedPortrait(g,(shiny?200000:100000)+sheet,5,x,y,size))return;
    }
    Image portrait;
    if(!sprites.TryGetValue(-key,out portrait))sprites[-key]=portrait=Image.FromFile(Asset(file));
    int height=size*portrait.Height/portrait.Width;
    g.DrawImage(portrait,x,y+(size-height)/2,size,height);
    return;
   }
   if(iconSet==7&&DrawPal(g,id,x,y,size,member))return;
   if(iconSet!=0&&iconSet!=7&&DrawPortrait(g,id,x,y,size,shiny))return;
   StaticIcon(g,id,x,y,size);
  }
  string GhostCaption{get{return UI.T("幽灵","Ghost")+"   Lv."+ghostLevel;}}
  void SpecialIcon(Graphics g,int id,int x,int y,int size){
   // These two IDs belong to the GBA artwork only. Do not look them up
   // as national Pokédex numbers or use the standard species data table.
   int key=-900000-iconSet*1000-id;
   Image icon;
   if(!sprites.TryGetValue(key,out icon)){
    string file=Asset("special/"+iconSet+"-"+id+".png");
    if(iconSet<2||iconSet==5||!File.Exists(file)){StaticIcon(g,id,x,y,size);return;}
    sprites[key]=icon=Image.FromFile(file);
   }
   if(iconSet!=7){g.DrawImage(icon,x,y,size,size);return;}
   int tick=(int)((uint)Environment.TickCount/33%(id==412?72:108));
   int frame=tick<48?0:tick<56?1:tick<(id==412?64:100)?2:3;
   g.DrawImage(icon,new Rectangle(x,y,size,size),new Rectangle(32*frame,0,32,32),GraphicsUnit.Pixel);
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
    drawingPartyTheme=PreparePartyTheme();
    try{
     if(drawingPartyTheme)e.Graphics.Clear(PanelColor("111113"));
     else if(blackBoxes)e.Graphics.Clear(Color.Black);
     DrawTracker(e);
    }finally{drawingPartyTheme=false;}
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
    int foeLeft=TabEdge(6),foeWidth=w-58-foeLeft;
    int tabCount=pinnedFoe==null&&FoeColumns>1?6+FoeColumns:6;
    for(int i=0;i<tabCount;i++){
     int left=TabEdge(i),cell=TabEdge(i+1)-left-1;
     box(left,0,cell,32,pick==i?(i<6?"41414A":"613B44"):"232326");
     int size=Math.Min(32,cell);
     if(IsPartyEgg(i)){SpecialIcon(g,412,left+(cell-size)/2,(32-size)/2,size);continue;}
     var member=slots[i];
     if(member==null)continue;
     Sprite(g,(int)member[0],left+(cell-size)/2,(32-size)/2,size,IsShiny(member),member);
     if(i>=6&&IsShiny(member))label("★",left,0,gold);
     if(i>=6&&pick<6&&focusedFoe==i)box(left,30,cell,2,gold);
    }
    if(pinnedFoe!=null){
     box(foeLeft,0,foeWidth,32,pick>=6?"613B44":"232326");
     label(UI.T("已锁定","Locked"),foeLeft+(foeWidth-40)/2,10,gold);
    }else if(tabCount==6){
    box(foeLeft,0,foeWidth,32,pick>=6?"613B44":"232326");
    if(ghostLevel>0)SpecialIcon(g,413,foeLeft+(foeWidth-32)/2,0,32);
    else if(slots[6]==null&&showRepel&&repelSteps>0){
     int span=foeWidth;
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
     int startX=foeLeft+(span-size-(icon?20:0))/2;
     if(icon)g.DrawImageUnscaled(repelIcons[tier],startX+2,ds?1:5);
     label(text,startX+(icon?20:0),6,white);
     box(203,24,span-10,3,"41414A");
     box(203,24,Math.Max(1,(span-10)*repelSteps/repelDuration),3,ink);
    }else if(CubeStats&&cubeCount>1&&pinnedFoe==null){
     bool stacked=foeWidth<60,shiny=IsShiny(slots[6]);
     int center=foeLeft+foeWidth/2;
     label(shiny?"★":UI.T("对手","Foe"),stacked?center-(shiny?6:UI.English?9:12):foeLeft+4,stacked?2:10,shiny?gold:"FF9393");
     label(cubeOrdinal+"/"+cubeCount,stacked?center-9:foeLeft+foeWidth-28,stacked?17:10,white);
    }else label(IsShiny(slots[6])?UI.T("异色","★"):UI.T("对手","Foe"),foeLeft+(foeWidth-24)/2,10,slots[6]==null?"858998":IsShiny(slots[6])?gold:"FF9393");
    }
    box(w-57,0,29,32,page==ViewPage.Menu||page==ViewPage.Extras||hover==15?"41414A":"232326");
    for(int i=0;i<3;i++)box(w-50,10+5*i,14,2,white);
    label("×",w-21,10,dim);
    var a=ViewedMember;
    if(page==ViewPage.Extras){
     for(int i=0;i<=extraTitles.Length;i++){
      bool back=i==extraTitles.Length;
      if(!back&&!ExtraEnabled(i))continue;
      var bounds=ExtraBounds(i);
      bool over=hover==(back?16:ExtrasStart+i);
      box(bounds.X,bounds.Y,bounds.Width,bounds.Height,over?"41414A":"26262B");
      string caption=back?UI.T("返回","Back"):extraTitles[i];
      string source=i==1||i==3?UI.T("本地","Local"):i==9?UI.T("游戏","Game"):"";
      label(caption,bounds.X+8,bounds.Y+7,back||over?gold:white);
      if(source.Length>0&&TextRenderer.MeasureText(caption+"   "+source,Font).Width<=bounds.Width-12)
       label(source,bounds.Right-TextRenderer.MeasureText(source,Font).Width-5,bounds.Y+7,"9CCAC4");
     }
     return;
    }
    if(ViewingGhost){
     int middle=(Footer+33)/2;
     SpecialIcon(g,413,(w-64)/2,middle-44,64);
     int width=(int)Math.Ceiling(g.MeasureString(GhostCaption,font,1000,StringFormat.GenericTypographic).Width);
     label(GhostCaption,(w-width)/2,middle+24,white);
     return;
    }
    if(a==null||HidePartyBody){
     for(int i=0;i<3;i++){
      int slot=StartupFavorite(i);
      if(slot==0)break;
      var r=FavoriteBounds(i);
      box(r.X,r.Y,r.Width,r.Height,hover==FavoriteStart+i?"41414A":"26262B");
      Sprite(g,slot,r.X+(r.Width-32)/2,r.Y+5,32);
      label("★",r.X+3,r.Y+2,gold);
     }
     if(HidePartyBody)label(UI.T("首战结束后显示我方数据","Party stats after first battle"),w/2-(UI.English?96:66),100,dim);
     else label(UI.T("等待队伍数据","Waiting for party"),w/2-50,100,dim);
     box(8,135,w-16,32,hover==45?"41414A":"26262B");label(UI.T("查询图鉴","Look up"),w/2-26,145,gold);return;}
    if(page==ViewPage.History)a=HistoryMember(a);
    var meta=MemberData(a);
    int nature=MemberNature(a);
    Func<string,int,string> fitText=(text,space)=>{
     if(!bodyFrame.IsEmpty)space=(int)(space*bodyFrame.Width/(double)Width);
     if(g.MeasureString(text,font,1000,StringFormat.GenericTypographic).Width<=space)return text;
     while(text.Length>0){
      text=text.Substring(0,text.Length-1);
      if(g.MeasureString(text+"…",font,1000,StringFormat.GenericTypographic).Width<=space)return text+"…";
     }
     return "";
    };
    if(page==ViewPage.Catch&&catchState!=null){DrawCatch(g,font,label,box,w);return;}
    if(page==ViewPage.Coverage&&coverageList){DrawCoverage(g,label,box);return;}
    if(page==ViewPage.Coverage&&GbaTracker&&coverageView!=CoverageView.TypeChart){DrawGbaCoverage(g,font,label,box);return;}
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
     int size=HistorySize,lastPage=Math.Max(0,entries.Count-1)/size;
     scroll=Math.Min(scroll,lastPage*size);
     int titleY=IronHistory?36:42;
     var historyTitle=g.Save();
     g.SetClip(new Rectangle(8,titleY-2,w-(IronHistory?136:CanGroupMoves?165:65),19),System.Drawing.Drawing2D.CombineMode.Intersect);
     string heading=movesPage?species[meta[0]-1]+"   "+pages[6]:pages[7];
     if(CanGroupMoves)heading=speciesHistory?species[meta[0]-1]+"   "+entries.Count:"PID "+a[1].ToString("X8");
     else if(!IronHistory)heading+="    "+entries.Count;
     else if(g.MeasureString(heading,font,Width,StringFormat.GenericTypographic).Width>w-138)
      heading=species[meta[0]-1];
     label(heading,10,titleY,gold);
     g.Restore(historyTitle);
     label(UI.T("返回","Back"),w-49,titleY,hover==16?white:gold);
     if(CanGroupMoves)label(speciesHistory?"PID ›":fitText(species[meta[0]-1],75)+" ›",w-151,titleY,hover==158?white:gold);
     if(IronHistory){
      label(UI.T("查询图鉴","Look up"),w-123,titleY,hover==45?white:gold);
      DrawMoveLevels(g,font,label,box,a);
     }
     for(int i=0;i<size&&i+scroll<entries.Count;i++){
      int index=HistoryIndex(entries.Count,i);
      var entry=entries[index];
      int y=HistoryTop+(IronHistory?1:3)+i*HistoryPitch;
      if(hover==150+i)box(6,HistoryTop+i*HistoryPitch,w-12,HistoryPitch-1,"34343A");
      var savedHistory=g.Save();
      g.SetClip(new Rectangle(8,y-1,w-(movesPage?96:30),21),System.Drawing.Drawing2D.CombineMode.Intersect);
      bool star=SpeciesMoveList&&MoveMayBeReplaced(entries,index,a);
      label(entry.text,10,y,white);
      g.Restore(savedHistory);
      if(movesPage){
       bool current=KnowsMove(a,entry.id);
       label(current?UI.T("当前","Current"):SpeciesMoveList?(star?"*":"—"):UI.T("已替换","Replaced"),w-85,y,current?green:star?gold:dim);
      }
      label("›",w-20,y,gold);
     }
     if(entries.Count==0)label(UI.T("暂无记录","No records yet"),10,HistoryTop+2,dim);
     if(CanGroupMoves&&speciesHistory){
      label(UI.T("* 可能已替换","* Possibly replaced"),10,210,gold);
      return;
     }
     bool wrap=IronHistory&&lastPage>0;
     label(UI.T("< 上一页","< Previous"),10,210,scroll==0&&!wrap?dim:white);
     string paging=(scroll/size+1)+" / "+(lastPage+1)+(IronHistory?"  ("+entries.Count+")":"");
     int pageWidth=(int)Math.Ceiling(g.MeasureString(paging,font,Width,StringFormat.GenericTypographic).Width);
     label(paging,(w-pageWidth)/2,210,gold);
     label(UI.T("下一页 >","Next >"),w-76,210,scroll+size>=entries.Count&&!wrap?dim:white);return;
    }
    if(page==ViewPage.Battle){
     if(weatherCaption!=null){
      int lastPage=EffectPages;
      label(FieldAction(),w-110,42,gold);
      if(fieldPage>0){
       Action<string,int,int,int,string> fieldLabel=(value,left,right,top,color)=>{
        using(var format=new StringFormat(StringFormat.GenericTypographic))
        using(var brush=new SolidBrush(PanelColor(color))){
         format.FormatFlags=StringFormatFlags.NoWrap;
         format.Trimming=StringTrimming.EllipsisCharacter;
         g.DrawString(value,font,brush,new RectangleF(left,top,Math.Max(1,right-left),22),format);
        }
       };
       int weatherLeft=10;
       if(battleTurn>0){
        weatherLeft+=(int)Math.Ceiling(g.MeasureString(TurnCaption,font).Width)+8;
        fieldLabel(TurnCaption,10,weatherLeft,42,white);
       }
       fieldLabel(weatherCaption,weatherLeft,w-114,42,gold);
       if(fieldEffects.Count==0)label(UI.T("暂无临时状态","No temporary effects"),10,77,dim);
       int start=(fieldPage-1)*6;
       for(int lineIndex=0;lineIndex<6;lineIndex++){
        int j=EffectRow(start+lineIndex);
        if(j<0)break;
        int y=69+lineIndex*23;
        int affected;
        if(affectedMoves.TryGetValue(j,out affected)){
         string effect=fieldEffects[j],duration;
         int mid=w/2;
         int end=affectedTurns.TryGetValue(j,out duration)?w-60:w-4;
         int nameLeft=Math.Min(70,mid/2);
         fieldLabel(effect.Substring(0,effect.IndexOf("    ",StringComparison.Ordinal)),8,nameLeft-2,y,dim);
         fieldLabel(moves[fieldMoves[j]],nameLeft,mid-14,y,gold);
         label("›",mid-12,y,dim);
         fieldLabel(moves[affected],mid+2,end-2,y,gold);
         if(duration!=null)fieldLabel(duration,end,w-2,y,white);
         continue;
        }
        int otherPledge;
        if(pledgePartners.TryGetValue(j,out otherPledge)){
         string effect=fieldEffects[j];
         fieldLabel(effect.Substring(0,effect.IndexOf("    ",StringComparison.Ordinal)),10,49,y,dim);
         fieldLabel(moves[fieldMoves[j]],50,w/2-17,y,gold);
         label("+",w/2-16,y,dim);
         fieldLabel(moves[otherPledge],w/2+2,w-62,y,gold);
         fieldLabel(effect.Substring(effect.LastIndexOf(" · ",StringComparison.Ordinal)+3),w-60,w-2,y,white);
         continue;
        }
        if(fieldMoves.ContainsKey(j)&&(fieldSources.ContainsKey(j)||fieldOrigins.ContainsKey(j))){
         string text=fieldEffects[j];
         int arrow=text.LastIndexOf(" ← ",StringComparison.Ordinal);
         if(arrow>=0){
          int divide=w*3/5;
          string caption=text.Substring(0,arrow);
          if(fieldOrigins.ContainsKey(j)&&g.MeasureString(caption,font).Width>divide-13){
           // Keep the countdown visible even when the move name is clipped.
           int timer=caption.LastIndexOf(" · ",StringComparison.Ordinal);
           if(timer>=0)caption=fieldOrigins[j].turns+" · "+caption.Substring(0,timer).Replace("    "," ");
          }
          fieldLabel(caption,10,divide-3,y,gold);
          fieldLabel(text.Substring(arrow+1),divide,w-22,y,gold);
          label("›",w-20,y,gold);
          continue;
         }
        }
        bool clickable=fieldMoves.ContainsKey(j)||fieldSources.ContainsKey(j)||fieldAbilities.ContainsKey(j);
        fieldLabel(fieldEffects[j],10,clickable?w-28:w-6,y,clickable?gold:white);
        if(clickable)label("›",w-23,y,gold);
       }
       if(fieldEffects.Count>0){
        box(0,204,w,1,"41414A");
        if(fieldPage>1)label("‹",9,211,gold);
        for(int scope=0;scope<8;scope++){
         Rectangle tab=ScopeBox(scope);
         if(tab.IsEmpty)continue;
         bool enabled=firstEffect[scope]>=0;
         int memberIndex=ScopeSlot(scope);
         if(enabled&&(fieldScope==scope||hover==FieldScopeHit+1+scope))box(tab.X,205,tab.Width,26,"41414A");
         if(scope==4||scope==5)
          fieldLabel(scope==4?UI.T("我方","Ally"):UI.T("对手","Foe"),tab.X+3,tab.Right,211,enabled?white:dim);
         else if(memberIndex>=0&&memberIndex<slots.Length&&slots[memberIndex]!=null){
          var battler=slots[memberIndex];
          var clip=g.Save();
          try{
           g.SetClip(tab,System.Drawing.Drawing2D.CombineMode.Intersect);
           int iconSize=Math.Min(28,tab.Width+6);
           Sprite(g,(int)battler[0],tab.X+(tab.Width-iconSize)/2,217-iconSize/2,iconSize,IsShiny(battler),battler);
          }finally{g.Restore(clip);}
         }else if(enabled)label((scope>=6?3:1+scope/2).ToString(),tab.X+5,211,white);
         if(enabled)box(tab.X+2,230,tab.Width-4,2,fieldScope==scope?gold:white);
        }
        string scopeText=ScopeName(fieldScope)+(lastPage>1?" "+fieldPage+"/"+lastPage:"")+" ▾";
        int scopeWidth=(int)Math.Ceiling(g.MeasureString(scopeText,font).Width);
        if(scopeWidth>w-2*ScopeEdge)scopeText=(lastPage>1?fieldPage+"/"+lastPage:ScopeName(fieldScope))+" ▾";
        scopeWidth=(int)Math.Ceiling(g.MeasureString(scopeText,font).Width);
        fieldLabel(scopeText,Math.Max(ScopeEdge,(w-scopeWidth)/2),w-ScopeEdge,211,hover==FieldScopeHit?white:gold);
        if(fieldPage<lastPage)label("›",w-16,211,gold);
       }
       return;
      }
     }
     label(pages[9],10,42,gold);
     if(battleTurn>0)label(TurnCaption,16+(int)Math.Ceiling(g.MeasureString(pages[9],font).Width),42,white);
     int own=FirstAlly;
     for(int side=0;side<2;side++){
      var mon=ViewedTarget(side==0?(pick<6&&HasStages(ViewedMember)?pick:own):(pick>=6?pick:6));int col=10+side*w/2;
      if(mon==null){label("—",col,70,dim);continue;}
      int dex=int.Parse(stats[mon[0]-1].Split()[0]);
      label(species[dex-1]+" Lv."+mon[2],col,68,IsShiny(mon)?gold:white);
      if(IsShiny(mon))label(UI.T("异色","Shiny"),col+w/2-50,88,gold);
      label("HP "+mon[10]+"/"+mon[4],col,88,green);
      bool tracked=TrackedOpponent(mon);
      for(int i=0;i<4;i++){
       int m=ListedMove(mon,i,tracked);if(m<=0||m>=moves.Length||m>info.Length)continue;
       int type=MoveType(m,mon);
       string basePP=info[m-1].Split()[2];
       string pp=tracked?TrackedPP(mon,m,basePP):DisplayMovePP(mon,i,basePP,side==1);
       label(moves[m]+" "+pp,col,115+i*25,type>=0&&type<colors.Length?colors[type]:dim);
      }
     }
     return;
    }
    if(page!=ViewPage.Home){
     if(page==ViewPage.Coverage)label(UI.T("宝可梦 ›","Matchups ›"),9,41,gold);
     else label(page==ViewPage.Party?pages[4]:species[meta[0]-1]+"   "+pages[page==ViewPage.Profile?0:page==ViewPage.Defense?2:3],9,41,white);
     label(UI.T("返回","Back"),w-44,41,gold);
     if(page==ViewPage.Party&&GbaTracker){
      for(int i=0;i<6;i++){
       var card=PartyCard(i);
       int left=card.Left,top=card.Top,cw=card.Width;
       var member=slots[i];
       bool over=hover==30+i||hover==220+i||hover==226+i||hover==232+i;
       box(left,top,cw,card.Height,over?"34343A":"212123");
       if(IsPartyEgg(i)){
        label(UI.T("蛋","Egg"),left+4,top+1,white);
        SpecialIcon(g,412,left+2,top+16,32);
        label("???",left+37,top+17,dim);
        label("Lv.??",card.Right-36,top+17,dim);
        continue;
       }
       if(member==null)continue;
       var data=MemberData(member);
       bool shiny=IsShiny(member);
       if(pick==i)box(left,top,2,card.Height,gold);
       label(fitText((shiny?"★ ":"")+DisplayName(i,data[0]),cw-7),left+4,top+1,shiny?gold:white);
       Sprite(g,(int)member[0],left+2,top+16,32,shiny,member);
       for(int part=0;part<(data[2]==data[3]?1:2);part++){
        int type=data[2+part],ty=top+17+part*15;
        if(DrawTypeIcon(g,type,left+34,ty))continue;
        box(left+34,ty,30,14,colors[type]);
        label(typeNames[type],left+49-6*typeNames[type].Length,ty,"121212");
       }
       string cardLevel="L"+member[2];
       int levelWidth=(int)Math.Ceiling(g.MeasureString(cardLevel,font,1000,StringFormat.GenericTypographic).Width);
       label(cardLevel,card.Right-levelWidth-2,top+16,dim);
       DrawStatus(g,member,card.Right-22,top+33);
       int bar=cw-8;
       DrawPartyHealth(box,member,left+4,top+48,bar,4);
       long remaining;
       int progress=showExperience?Experience(member,out remaining):-1;
       if(progress>=0)box(left+4,top+53,bar*progress/100,2,"69C7FF");
       if(showItem)label(fitText(member.Length>20&&member[20]>0?Item(member[20]):"—",bar),left+4,top+55,dim);
       int skill=data[4+member[11]];
       if(skill>0&&skill<=abilities.Length)label(fitText(abilities[skill-1],bar),left+4,top+70,gold);
      }
     }else if(page==ViewPage.Party){
      for(int i=0;i<6;i++){
       int top=61+i*28;var mon=slots[i];
       box(5,top,w-10,27,pick==i||hover==30+i||hover==220+i?"34343A":"212123");
       if(mon==null)continue;
       var data=MemberData(mon);
       Sprite(g,(int)mon[0],8,top,26,IsShiny(mon),mon);
       label(fitText((IsShiny(mon)?"★ ":"")+MemberName(i,mon,data[0]),w-202),38,top+7,IsShiny(mon)?gold:white);
       label("Lv."+mon[2],w-157,top+7,dim);
       label(mon[10]+"/"+mon[4],w-107,top+7,white);
       int barTop=top+11;
       if(Status(mon)!=0){
        DrawStatus(g,mon,w-47,top+2);
        barTop=top+18;
       }
       DrawPartyHealth(box,mon,w-61,barTop,48,5);
      }
     }else if(page==ViewPage.Profile){
      Sprite(g,(int)a[0],10,60,52,IsShiny(a),a);
      label("No."+meta[0].ToString("D3")+"   Lv."+a[2]+"   "+natures[nature],68,67,white);
      label("PID  "+a[1].ToString("X8"),68,88,dim);
      box(w-106,83,100,23,hover==50?"41414A":"29292F");
      label(UI.T("进化路线 ›","Evolution ›"),w-96,88,gold);
      int skill=ds?(int)a[11]:meta[4+a[11]];
      string[] captions=UI.T("特性 携带道具 觉醒力量 种族值总和 努力值合计","Ability Item HiddenPower BST EVs").Split();
      string[] values={skill>0&&skill<=abilities.Length?abilities[skill-1]:"-",showItem&&a.Length>20?Item(a[20]):"-",
       typeNames[ActualHiddenType(a[3])]+"  "+HiddenStrength(a[3]),meta[1].ToString(),a.Length>=29?Effort(a)+" / 510":"-"};
      values[0]=EffectLabel(a,1,values[0]);if(showItem)values[1]=EffectLabel(a,2,values[1]);
      if(pick>=6&&hideValues){values[2]="—";values[4]="—";}
      bool friendship=HasFriendship(a);
      int step=friendship?20:22,topY=friendship?108:118;
      for(int i=0;i<5;i++){
       if((i==1&&!showItem)||(i==4&&!showEV))continue;
       label(captions[i],12,topY,dim);label(values[i],110,topY,white);
       topY+=step;
      }
      if(friendship){
       bool evolves=UsesFriendship(meta[0],a);
       int cap=evolves?220:255;
       label(UI.T("亲密度","Friendship"),12,topY,dim);
       label(a[30]+" / 255",110,topY,white);
       string hint=FriendshipTime(meta[0]);
       if(evolves)label((a[30]>=cap?UI.T("达标","Ready"):"≥220")+" "+hint,181,topY,a[30]>=cap?green:dim);
       int span=w-269;
       if(span>0){
        box(258,topY+5,span,5,"111113");
        int fill=(int)(span*Math.Min(cap,a[30])/cap);
        if(fill>0)box(258,topY+5,fill,5,a[30]>=cap?green:gold);
       }
      }
     }else if(page==ViewPage.Defense&&GbaTracker){
      DrawGbaDefense(g,label,box,a,meta);
     }else{
      bool defense=page==ViewPage.Defense;
      var attacks=new int[customTypes.Count];customTypes.CopyTo(attacks);
      for(int i=0;i<(generation<6?17:18);i++){
       double factor=0;
       if(defense)factor=LiveMatchup(i,0,a,meta);
       else foreach(int attack in attacks)if(attack>=0)factor=Math.Max(factor,CoverageFactor(attack,0,i,i));
       int x=6+i%3*(w/3),y=65+i/3*24;
       box(x,y,w/3-8,22,"212123");
       if(!DrawTypeIcon(g,i,x+5,y+5))label(typeNames[i],x+3,y+5,colors[i]);
       label(!defense&&Array.TrueForAll(attacks,v=>v<0)?"-":factor==0.25?"¼":factor==0.5?"½":factor+"x",x+w/3-46,y+5,
        factor==1?dim:(factor>1)==defense?red:green);
      }
      label(defense?DefenseToggleText():
       (!manualCoverage?(CoveragePreview?"~":"")+UI.T("当前招式  ·  查看宝可梦打击面","Current moves · Matchups"):UI.T("自选攻击属性  ","Custom types  ")+customTypes.Count+UI.T(" 种  ·  修改"," · Edit")),9,212,gold);
     }
     return;
    }
    if(bagOpen){
     for(int i=0;i<BagTabs;i++){
      int x=6+(w-12)*i/BagTabs,end=6+(w-12)*(i+1)/BagTabs;
      int tabHit=BagHit(i),filter=tabHit==89?4:tabHit-80;
      bool selected=bagFilter==filter;
      box(x,37,end-x-2,23,selected?"41414A":hover==tabHit?"303036":"212123");
      string title=BagTab(filter);
      int span=(int)Math.Ceiling(g.MeasureString(title,font,1000,StringFormat.GenericTypographic).Width);
      label(title,x+Math.Max(1,(end-x-span-2)/2),42,selected?gold:white);
     }
     if(bagRows.Count==0)label(UI.T("暂无此类道具","No items in this category"),12,82,dim);
     for(int i=0;i<6&&bagPage*6+i<bagRows.Count;i++){
      int at=bagRows[bagPage*6+i],y=69+i*21;
      if(hover==BagItemHit+i)box(6,y-3,w-12,21,"303036");
      var ink=HelpfulBagItem(at,ViewedMember)?green:white;
      int nameX=GbaTracker&&DrawIndexedPortrait(g,300000+(int)bag[at],0,10,y,16)?32:12;
      var savedClip=g.Save();
      g.SetClip(new Rectangle(nameX,y-1,w-151-nameX,21),System.Drawing.Drawing2D.CombineMode.Intersect);
      label(Item(bag[at]),nameX,y,ink);
      g.Restore(savedClip);
      label(BagEffect(at),w-148,y,GbaTracker||NdsRows?dim:green);
      label("× "+bag[at+1],w-60,y,ink);
     }
     box(6,193,w-12,1,"41414A");
     label(UI.T("上一页","Prev"),12,203,CanPageBag(-1)?gold:dim);
     label((bagPage+1)+" / "+BagPages,74,203,white);
     label(UI.T("下一页","Next"),132,203,CanPageBag(1)?gold:dim);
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
    if(GbaTracker)PixelIcon(g,gearIcon,split-14,39,hover==18?gold:white);
    if(ds){
     bool favorite=bookmarks.Contains((int)a[0]);
     PixelIcon(g,gearIcon,split-14,39,hover==52?gold:drawingPartyTheme?white:"gear");
     PixelIcon(g,favorite?markedIcon:bookmarkIcon,split-14,56,favorite||hover==53?gold:dim);
    }
    if(PinVisible){
     if(hover==PinHit)box(split-19,66,18,14,"41414A");
     PixelIcon(g,pinnedFoe==null?unlockedIcon:lockedIcon,split-13,68,pinnedFoe!=null||hover==PinHit?gold:white);
    }
    string displayed=(IsPartyEgg(pick)?UI.T("蛋·","Egg "):"")+BattleName(a,meta[0]);
    int gender=displayGender?MonGender(a):255;
    // Badge rails scale the icons, but labels stay at their original pixel size.
    float nameScale=!bodyFrame.IsEmpty?bodyFrame.Width/(float)w:1;
    float nameWidth=g.MeasureString(displayed,font,1000,StringFormat.GenericTypographic).Width;
    int nameSpace=split-(GbaTracker?86:ds?82:67);
    bool genderOnPortrait=gender!=255&&nameWidth>(nameSpace-12)*nameScale;
    if(gender!=255&&!genderOnPortrait)nameSpace-=12;
    if(nameWidth>nameSpace*nameScale){
     string suffix=MemberSuffix(a);
     if(suffix!=""&&displayed.EndsWith(suffix,StringComparison.Ordinal)){
      string baseName=displayed.Substring(0,displayed.Length-suffix.Length);
      string compact=baseName+suffix.Replace(" · ","·");
      displayed=g.MeasureString(compact,font,1000,StringFormat.GenericTypographic).Width<=nameSpace*nameScale?compact:baseName;
     }
     displayed=fitText(displayed,nameSpace);
    }
    label(displayed,63,38,IsShiny(a)?gold:white);
    if(gender!=255){
     var symbol=gender==0?maleIcon:femaleIcon;
     if(genderOnPortrait){
      box(46,68,12,12,"212123");
      PixelIcon(g,symbol,gender==0?48:49,70,white);
     }else{
      int end=67+(int)Math.Ceiling(g.MeasureString(displayed,font,1000,StringFormat.GenericTypographic).Width/nameScale);
      PixelIcon(g,symbol,end,41,white);
     }
    }
    if(GbaTracker)DrawStatusIcon(g,a,IsShiny(a));else if(IsShiny(a))label("★",8,38,gold);
    label("HP "+a[10]+"/"+a[4],63,ds?66:52,HpInk(a));
    string levelText="Lv."+a[2]+"  "+natures[nature];
    bool foeEvolution=NdsRows&&pick>=6;
    float levelScale=nameScale;
    bool friendshipRow=(!(hoenn||kanto)||friendshipReadiness)&&HasFriendship(a)&&UsesFriendship(meta[0],a);
    bool badgeReady=false;
    string levelBadge="";
    if(!friendshipRow&&(foeEvolution||pick<6||meta[0]==265&&PersonalBranch(265,a)!=0))
     levelBadge=foeEvolution?NdsFoeEvolutionBadge(meta[0],a):EvolutionBadge(meta[0],a,out badgeReady);
    // Use the same right edge for measuring and painting. The bookmark only
    // occupies this row on DS. Reserve space for the next level when possible.
    int levelEnd=split-(foeEvolution?20:ds?18:4);
    Func<string,int> measureLevelRow=text=>(int)Math.Ceiling(g.MeasureString(text,font,1000,StringFormat.GenericTypographic).Width/levelScale);
    int levelRoom=levelEnd-63;
    string shortBadge=levelBadge.StartsWith("Lv.",StringComparison.Ordinal)?"›"+levelBadge.Substring(3):levelBadge;
    int reserve=friendshipRow?10:levelBadge==""?0:measureLevelRow(shortBadge);
    if(reserve>0){
     levelRoom-=6;
     if(measureLevelRow(a[2]+" "+natures[nature])+reserve>levelRoom)reserve=friendshipRow?10:measureLevelRow("›");
     levelRoom-=reserve;
    }
    if(measureLevelRow(levelText)>levelRoom)levelText=levelText.Replace("  "," ");
    if(measureLevelRow(levelText)>levelRoom)levelText=a[2]+" "+natures[nature];
    levelText=fitText(levelText,levelRoom);
    label(levelText,63,ds?52:66,white);
    if(friendshipRow){
     int left=69+measureLevelRow(levelText);
     int space=levelEnd-left;
     int ready=FriendshipProgress(meta[0],(int)a[30]);
     bool eligible=ready==100;
     string status=eligible?UI.T("达标","Ready"):"♥";
     if(gameGroup=="GXX"&&meta[0]==133){
      if(PersonalBranch(133,a)>0)status=EvolutionBadge(133,a,out eligible);
      else{status="♥";eligible=false;}
     }
     int caption=(int)Math.Ceiling(g.MeasureString(status,font,1000,StringFormat.GenericTypographic).Width/levelScale);
     if(space>=caption){
      label(status,left,ds?52:66,eligible?green:gold);
      left+=caption+3;
      space-=caption+3;
     }
     if(space>=10){
      box(left,ds?56:70,space,4,"41414A");
      if(ready>0)box(left,ds?56:70,Math.Max(1,space*ready/100),4,eligible?green:gold);
     }
    }
    else if(levelBadge!=""){
     int left=69+measureLevelRow(levelText);
     int space=levelEnd-left;
     string badge=measureLevelRow(levelBadge)<=space?levelBadge:measureLevelRow(shortBadge)<=space?shortBadge:"›";
     if(measureLevelRow(badge)<=space)label(badge,left,ds?52:66,badgeReady?green:gold);
    }
    if(ShowLevelBar(pick,hover)){
     long remaining;
     int progress=Experience(a,out remaining);
     if(progress>=0){
      int length=split-(ds?84:68);
      box(64,ds?64:79,length,2,"41414A");
      if(progress>0)box(64,ds?64:79,Math.Max(1,length*progress/100),2,"69C7FF");
     }
    }
    int infoWidth=split-68;
    if(AccEvaVisible){
     infoWidth-=AccEvaWidth;
     for(int j=0;j<2;j++){
      long stage=a[37+j];
      string key=j==0?UI.T("命中","ACC"):UI.T("闪避","EVA");
      label(key+" "+StageText(stage),split-AccEvaWidth,80+14*j,stage==6?dim:stage>6?green:red);
     }
    }
    var visit=VisitText(pick);
    if(visit!=null){
     box(split-17,84,15,20,hover==VisitHit?"41414A":"34343A");
     PixelIcon(g,showVisits?liveIcon:visitIcon,split-14,90,hover==VisitHit?gold:white);
     infoWidth-=16;
    }
    if(visit!=null&&showVisits){
     for(int i=0;i<2;i++){
      string line=visit[i];
      if(UI.English&&fitText(line,infoWidth)!=line)
       line=line.Replace("Seen (Trainer)","Trainer").Replace("Seen (Wild)","Wild").Replace("Total seen","Seen").Replace("Last level","Last").Replace("Last seen","Last");
      label(fitText(line,infoWidth),63,80+14*i,i==0?gold:white);
     }
    }else{
     int alternate=AlternateAbility(a);
     if(alternate>0)label(fitText("? "+abilities[alternate-1],infoWidth),63,80,dim);
     else if(showItem&&a.Length>20)label(fitText(EffectLabel(a,2,Item(a[20])),infoWidth),63,80,(InactiveEffects(a)&2)!=0?dim:gold);
     int ability=ds?(int)a[11]:meta[4+a[11]];
     if(ability>0&&ability<=abilities.Length)label(fitText(EffectLabel(a,1,abilities[ability-1]),infoWidth),63,94,(InactiveEffects(a)&1)!=0?dim:gold);
    }
    for(int i=0;i<(meta[2]==meta[3]?1:2);i++){
     int type=meta[2+i],y=81+14*i;
     if(DrawTypeIcon(g,type,19,y))continue;
     box(8,y,52,13,colors[type]);string name=typeNames[type];
     label(name,34-name.Length*(UI.English?3:6),y,"121212");
    }
    string infection=PokerusText(a);
    string wildProgress=NdsRouteProgress();
    var shortcut=RouteShortcut(a);
    int bagWidth=shortcut.IsEmpty?split-(infection!=""?68:14):shortcut.Left-12;
    if(!shortcut.IsEmpty)DrawRouteShortcut(g,shortcut,hover==17?gold:dim);
    if(HasBagSummary){
     double heal=0;long count=0;
     for(int i=3;i<bag.Length;i+=3){
      long value=bag[i+2];if(value==0)continue;count+=bag[i+1];
      if(!ds)heal+=bag[i+1]*(value<0?-value*12.5:Math.Min(100.0,value*100.0/a[4]));
     }
     if(ds)heal=NdsHealingTotal(a[4],showHealHP);
     else if(showHealHP)heal=Math.Round(heal*a[4]/100);
     if(NdsRows&&CureLeft(a)>=90){
      long cures=0;
      for(int at=3;at<bag.Length;at+=3)if(BagKind(at)==2||bag[at]==23)cures+=bag[at+1];
      int edge=CureLeft(a);
      string amount=heal+(showHealHP?" HP":"%");
      string total=amount+" ("+count+")";
      label(BagTab(0),9,116,hover==7?gold:dim);
      label(fitText(total,edge-42),39,116,hover==HealHit?gold:green);
      label(fitText(BagTab(2)+" "+cures,64),edge,116,hover==CureHit?gold:white);
     }else if(NdsRows){
      string compact=heal+(showHealHP?" HP":"%")+" ("+count+")";
      label(fitText(compact,bagWidth),10,116,green);
     }else if(count==0)label(fitText(GbaTracker?UI.T("背包","Bag"):UI.T("状态药与 PP 回复","Status & PP items"),bagWidth),10,116,green);
     else label(fitText(UI.T("背包回复 ","Heals ")+(int)heal+(showHealHP?" HP":"%")+" ("+count+")",bagWidth),10,116,green);
    }else if(wildProgress!=""){
     string ink=hover==NdsRouteHit?gold:white;
     PixelIcon(g,routePin,10,116,ink);
     label(wildProgress,24,116,ink);
     if(showPid){
      int start=ndsRouteBounds.Right+2,space=split-start-(infection==""?4:58);
      string pid=a[1].ToString("X8");
      if(fitText("PID "+pid,space)=="PID "+pid)label("PID "+pid,start,116,dim);
      else if(fitText(pid,space)==pid)label(pid,start,116,dim);
     }
    }else if(WildRouteLink){
     PixelIcon(g,routePin,10,116,hover==17?gold:white);
     int end=split-(infection!=""?58:4);
     bool pidFits=showPid&&end>=114;
     int space=end-27-(pidFits?57:0);
     string title=routes[currentRoute-1].title;
     string caption=fitText(title,space);
     if(caption!=title){
      // The number distinguishes roads when the PID and Pokérus share this row.
      int first=0;
      while(first<title.Length&&!char.IsDigit(title[first]))first++;
      int lastDigit=first;
      while(lastDigit<title.Length&&char.IsDigit(title[lastDigit]))lastDigit++;
      if(lastDigit>first&&(first==0||title.StartsWith("Route ",StringComparison.Ordinal)))
       caption=fitText(title.Substring(first,lastDigit-first),space);
     }
     label(caption,24,116,hover==17?gold:white);
     if(pidFits)label(a[1].ToString("X8"),end-52,116,dim);
    }else if(TrainerStrip){
     int count=trainerTeams[opposingTrainer].Count;
     for(int i=0;i<count;i++)g.DrawImage(trainerBalls[Fallen(opposingTrainer,i)?1:0],9+16*i,115,14,14);
     label(UI.T("队伍 ›","Team ›"),11+16*count,116,hover==78?gold:white);
     if(showPid&&infection==""&&split>=16*count+108)
      label(a[1].ToString("X8"),split-54,116,dim);
    }else if(CubeStrip){
     int span=CubeSpan;
     for(int i=0;i<cubeCount;i++){
      int x=6+i*span;
      if(hover==600+i)box(x,111,span,22,"34343A");
      Sprite(g,cubeSpecies[i],x,111+(22-span)/2,span);
      if((cubeFainted&(1<<i))!=0)box(x+2,128,span-4,2,red);
      if(i+1==cubeOrdinal)box(x,131,span,2,gold);
     }
     var lookup=CubeLookup();
     if(!lookup.IsEmpty)DrawRouteShortcut(g,lookup,hover==606?gold:dim);
     if(showPid&&infection=="")label(a[1].ToString("X8"),split-54,116,dim);
    }else if(showPid)label("PID "+a[1].ToString("X8"),10,116,dim);
    if(infection!="")label(infection,split-54,116,(a[21]&15)>0?red:dim);
    if(OpponentDexHit(hover))box(split+1,35,67,98,"34343A");
    var names=PanelStatNames;
    int up=nature/5,down=nature%5;
    var order=NatureStatOrder;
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
     bool editing=i<6&&hover==PredictionHit+i;
     if(GbaPredictionBoxes&&i<6){
      var cell=PredictionBox(i);
      if(editing||selectedStat&&PadHighlightVisible)box(cell.X,cell.Y,cell.Width,cell.Height,"41414A");
      g.DrawRectangle(rule,cell.X+1,cell.Y+1,cell.Width-3,cell.Height-3);
      if(mark!="")label(mark,cell.X+5,y,mark=="+"?green:mark=="−"?red:white);
      if(stage!=0)DrawStage(g,stage,split+31,y);
     }else{
      if(editing)box(split+26,y,14,14,"41414A");
      if(editing&&mark=="")label("·",split+30,y,dim);
      else if(stage!=0&&!((editing||selectedStat)&&mark!="")){
       DrawStage(g,stage,split+31,y);
      }else if(mark!="")label(mark,split+30,y,mark=="+"?green:mark=="−"?red:gold);
     }
     string value=i==6?meta[1].ToString():a[4+i].ToString();
     // Keep a four-digit battle stat clear of both the chevrons and the IV column.
     label(value,split+(alignRight?64-6*value.Length:40),y,natureNumbers?c:white);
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
      long ivValue=(a[3]>>shifts[i])&31;
      label(ivValue.ToString(),88+35*i,169,ivValue==31?green:ivValue==30?gold:white);
      label(a.Length>=29?a[23+i].ToString():"-",88+35*i,185,gold);
      if(a.Length>=29)total+=(int)a[23+i];
     }
     label(UI.T("个体值","IVs"),9,169,white);
     label(UI.T("努力值","EVs"),9,185,gold);
     label(a.Length>=29?UI.T("努力值合计 ","EV total ")+total+" / 510":UI.T("未读取努力值","EVs unavailable"),9,201,dim);
     label("PID "+a[1].ToString("X8"),9,218,hover==58?white:dim);
     label(IvSummary(a[3]),w-82,218,hover==59?white:gold);
     return;
    }
    // Size each column once for the whole move list, including split target values.
    var moveRows=new string[4][];
    var listedPower=new string[4];
    var listedAccuracy=new string[4];
    int widestPower=0,widestAccuracy=0;
    for(int row=0;row<4;row++){
     int id=ScreenMove(row);
     if(id<1||id>info.Length||id>=moves.Length)continue;
     var fields=moveRows[row]=info[id-1].Split();
     listedPower[row]=MovePower(id,a,row,fields[1]);
     listedAccuracy[row]=MoveAccuracy(id,a,fields[3]);
     widestPower=Math.Max(widestPower,(int)Math.Ceiling(g.MeasureString(listedPower[row],font,1000,StringFormat.GenericTypographic).Width));
     widestAccuracy=Math.Max(widestAccuracy,(int)Math.Ceiling(g.MeasureString(listedAccuracy[row],font,1000,StringFormat.GenericTypographic).Width));
    }
    // Text is drawn at native size even when side badges compress the body.
    double moveScale=bodyFrame.IsEmpty?1.0:bodyFrame.Width/(double)w;
    Func<string,int> moveWidth=text=>(int)Math.Ceiling(g.MeasureString(text,font,1000,StringFormat.GenericTypographic).Width/moveScale);
    int accX=Math.Min(w-41,w-9-(int)Math.Ceiling(widestAccuracy/moveScale));
    int powerX=Math.Min(w-92,accX-6-Math.Max(24,(int)Math.Ceiling(widestPower/moveScale)));
    int ppX=Math.Min(w-(moveIcons||drawingPartyTheme?124:143),powerX-26);
    LearnHeader(LearnKey(a),(int)a[2]);
    int historyEdge=MoveProgressEdge;
    label(UI.T("招式","Moves"),9,136,hover==26?gold:"heading");
    if(historyEdge>MoveHistoryEdge(UI.English))label("*",historyEdge-11,136,gold);
    label(learnedCount,historyEdge,136,hover==51?gold:"heading");
    if(upcoming>0){
     int headerEnd=historyEdge+9+(int)Math.Ceiling(g.MeasureString(learnedCount,font,Width,StringFormat.GenericTypographic).Width);
     string nextLevel="("+upcoming+")";
     if(headerEnd+g.MeasureString(nextLevel,font,Width,StringFormat.GenericTypographic).Width<ppX-3)
      label(nextLevel,headerEnd,136,pick<6&&upcoming==a[2]+1?gold:dim);
    }
    var detailRows=detail>=0&&detail<4&&moveRows[detail]!=null?MoveTargets(ScreenMove(detail),detail):null;
    bool targetDetail=detailRows!=null&&detailRows.Count>0;
    if(targetDetail){powerX=w-92;accX=w-41;ppX=w-145;}
    label(targetDetail?(showEffect?UI.T("倍率","Mult"):""):"PP",ppX,136,"heading");label(UI.T("威力","Pow"),powerX,136,"heading");label(UI.T("命中","Acc"),accX,136,"heading");
    rule.Color=PanelColor("lowerBorder");
    box(5,MovesY,w-10,64,"lowerBox");g.DrawRectangle(rule,5,MovesY,w-11,64);
    if(TrackingFoe&&ScreenMove(0)==0)label(UI.T("暂无记录","No records yet"),10,MovesY+6,dim);
    for(int i=0;i<4;i++){
     int m=ScreenMove(i),y=MovesY+2+16*i;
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
      bool simulated=m==237&&PreviewingHidden(a);
      string title=simulated?UI.T("试算·","~ ")+moves[m]:moves[m];
      if(targetDetail){
       var targets=detailRows;
       string remaining=ScreenPP(a,i,move[2]);
       bool single=FoeColumns==1;
       int titleSpace=single?w-191:w-243;
       if(simulated&&fitText(title,titleSpace)!=title)title=UI.T("试算","Preview");
       label(fitText(title,titleSpace)+" ›",9,152,simulated?gold:color);
       label(fitText(typeNames[type],single?70:48),single?w-170:w-222,152,stab?green:color);
       label("PP "+remaining,single?w-96:w-170,152,"lowerText");
       if(single){
        label(UI.T("基础 PP ","Base PP ")+move[2],9,192,dim);
        if(stab)label(UI.T("本系","STAB"),w-88,192,green);
       }else label(fitText(TripleRange(m),74),w-120,152,gold);
       label(UI.T("返回","Back"),w-41,152,green);
       int spacing=TargetRowHeight(targets.Count);
       for(int n=0;n<targets.Count;n++){
        var line=targets[n];
        int top=TargetRowsY+n*spacing;
        if(hover>=TargetRowHit&&hover==TargetRowHit+TargetSlot(n))box(6,top,w-12,spacing,"3F424E");
        label(fitText(line.position,43),9,top,dim);
        if(line.name!=null)label(fitText(line.name,ppX-59),55,top,"lowerText");
        if(line.notice!=null){label(line.notice,ppX,top,dim);continue;}
        if(line.effect!=null)label(line.effect,ppX,top,gold);
        label(line.power,powerX,top,stab?green:"lowerText");
        label(line.accuracy,accX,top,"lowerText");
       }
       break;
      }
      label(title+"  ›",9,157,simulated?gold:color);label((CubeStats&&m>354?"Shadow":typeNames[type])+(stab?UI.T(" · 本系"," · STAB"):""),w-110,157,stab?green:color);
      label("PP "+ScreenPP(a,i,move[2])+"    "+UI.T("基础 PP ","Base PP ")+move[2],9,176,"lowerText");
      label(TripleRange(m),w-100,176,gold);
      label(UI.T("威力 ","Power ")+powerText+"    "+UI.T("命中 ","Accuracy ")+accuracy,9,195,dim);
      label(UI.T("返回","Back"),w-49,195,green);break;
     }
     bool categories=showCategory||drawingPartyTheme;
     int category=categories&&!(m==237&&generation==3&&type==18)?DamageClass(m,type):0;
     bool hiddenArrows=m==237&&NdsRows&&pick<6;
     int iconX=hiddenArrows?41:9;
     if(hiddenArrows){
      for(int side=0;side<2;side++){
       int left=7+16*side;
       box(left,y-1,15,15,hover==HiddenPrev+side?"41414A":"26262B");
       label(side==0?"‹":"›",left+4,y,PreviewingHidden(a)?gold:white);
      }
     }
     if(category!=0)PixelIcon(g,category==1?physicalIcon:specialIcon,iconX,y+3,drawingPartyTheme?"lowerText":category==1?"physical":"special");
     int nameX=iconX+(categories&&moveClasses.Length>0?11:0);
     bool effectSpace=showEffect&&(TargetCount>1||ViewedTarget(TargetSlot(0))!=null);
     int limit=ppX-(effectSpace?23+13*Math.Max(0,TargetCount-1):4);
     bool markedMove=TrackingFoe&&!AllMovesObserved(a)&&MoveMayBeReplaced(DisplayMoves(a),i,a);
     if(markedMove)limit-=moveWidth("*")+3;
     string moveName=hiddenArrows?HiddenMoveLabel(a,type):moves[m];
     if(drawingPartyTheme||moveIcons){
      bool colored=drawingPartyTheme||tintIcons;
      string tag=CubeStats&&m>354?"Shadow":typeNames[type];
      int tagText=moveWidth(tag),width=Math.Max(28,tagText+6);
      int room=limit-nameX-Math.Min(moveWidth(moveName),UI.English?72:56);
      if(room>=35&&colored&&!(CubeStats&&m>354)&&DrawTypeIcon(g,type,nameX,y+2))nameX+=35;
      else if(width+4<=room){
       box(nameX,y,width,13,colored?colors[type]:"lowerText");
       label(tag,nameX+(width-tagText)/2,y,colored?"121212":"lowerBox");
       nameX+=width+4;
      }else if(room>=9){
       box(nameX,y+2,5,10,colors[type]);
       nameX+=9;
      }
     }
     if(hiddenArrows&&hiddenLabelTimer.Enabled&&PreviewingHidden(a)&&moveWidth(moveName)>limit-nameX)
      moveName="~"+typeNames[type];
     moveName=fitText(moveName,limit-nameX);
     label(moveName,nameX,y,color);
     if(markedMove)label("*",Math.Min(limit,nameX+moveWidth(moveName)+2),y,gold);
     bool basePP=pick>=6&&!actualPP;
     string shownPP=ScreenPP(a,i,move[2]);
     label(shownPP,ppX,y,!basePP&&shownPP=="0"?"FF9393":"lowerText");
     if(showEffect){
      int targets=TargetCount;
      for(int j=0;j<targets;j++){
       int target=TargetSlot(j);
       if(OutOfReach(m,target))label("—",ppX-20-13*(targets-1-j),y,dim);
       else if(target>=0)DrawEffect(g,m,target,ppX-20-13*(targets-1-j),y);
      }
     }
     label(powerText,powerX,y,stab?green:"lowerText");
     label(accuracy,accX,y,"lowerText");
    }
    g.Restore(badgeState);bodyFrame=Rectangle.Empty;
    if(StageView){
     int stat=ActiveBattleStat;
     string encounter=battleStat==7?BattleRouteMethod():null;
     if(encounter!=null){
      string ratio=BattleRouteProgress(encounter);
      int room=(int)Math.Ceiling(g.MeasureString(ratio,font,w,StringFormat.GenericTypographic).Width);
      label(fitText(EncounterName(encounter),w-172-room),9,217,hover==608?gold:white);
      label(ratio,w-158-room,217,green);
     }else if(battleStat==6&&FieldSummary!=null){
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
    }else if(CatchFooter){
     string target=DisplayName(6,MemberData(slots[6])[0]);
     if(showCatchRate)target+="   "+Item(catchState[11]>0?5:4);
     label(fitText(target,w-92),9,217,white);
     label(CatchCaption(),w-76,217,gold);
    }else if(TrainerSummaryView){
     for(int sy=0;sy<trainerSword.Length;sy++)for(int sx=0;sx<14;sx++)
      if((trainerSword[sy]&(8192>>sx))!=0)box(9+sx,217+sy,1,1,green);
     string progress=TrainerSummaryText()+" ›";
     int room=(int)Math.Ceiling(g.MeasureString(progress,font,w,StringFormat.GenericTypographic).Width);
     label(fitText(routes[currentRoute-1].title,w-room-48),29,217,white);
     label(progress,w-room-10,217,hover==607?gold:green);
    }else if(RouteView){
     int routeX=w-(ds||CubeStats?120:166);
     label(fitText(CurrentRouteTitle,routeX-14),8,217,gold);
     label(routeSummary,routeX,217,white);
    }else if(StepView){
     label(UI.T("步数 ","Steps ")+Steps,8,217,stepGoal>0&&Steps>=stepGoal?gold:white);
     label(UI.T("目标 ","Goal ")+(stepGoal>0?stepGoal.ToString():"—"),Width/2-30,217,dim);
     label(Steps==0?UI.T("累计","Total"):UI.T("归零","Reset"),Width-53,217,gold);
    }
    if(CubeTrainerLink){
     string title=cubeTeams[opposingTrainer].entry[3];
     label(fitText(title,117)+" ›",w-137,217,hover==78?gold:white);
    }
    if(!StageView&&!CatchFooter&&!FullWidthFooter&&!BadgeView&&showIV&&!(hideValues&&pick>=6))label("IV  "+String.Join("  ",Array.ConvertAll(shifts,n=>((a[3]>>n)&31).ToString())),9,217,dim);
   }
  }
 }
}
