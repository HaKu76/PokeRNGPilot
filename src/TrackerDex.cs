using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

public partial class Pilot {
 internal sealed partial class TeamPanel {
  readonly int dexVersion;
  readonly string gameGroup;
  sealed class RoutePage {
   internal int layout;
   internal string region="",regionTitle="";
   internal string title;
   internal string search;
   internal readonly List<string[]> entries=new List<string[]>();
  }
  readonly List<RoutePage> routes=new List<RoutePage>();
  readonly Dictionary<int,int> mapRoutes=new Dictionary<int,int>();
  void NdsLocation(string line){
   int map,index;
   if(line==null||!int.TryParse(line.Substring(9),out map)){currentRoute=0;return;}
   ReadRoutes();
   if(!mapRoutes.TryGetValue(map,out index)){currentRoute=0;return;}
   if(currentRoute==index)return;
   currentRoute=index;
   var wild=new HashSet<string>();
   foreach(var entry in routes[index-1].entries)wild.Add(entry[3]);
   routeSummary=UI.T("野生 ","Wild ")+wild.Count+UI.T(" 种  ›"," species  ›");
  }
  void ReadWildRoutes(){
   string file=Asset("wild"+gameGroup+".gz");
   if(!File.Exists(file))return;
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    RoutePage route=null;
    string line;
    while((line=reader.ReadLine())!=null){
     var a=line.Split('	');
     if(a[0]=="A"){
      route=new RoutePage{title=UI.English?a[1]:a[2],search=a[1]+" "+a[2]};
      routes.Add(route);
      foreach(string key in a[3].Split(',')){
       int map;if(int.TryParse(key,out map))mapRoutes[map]=routes.Count;
      }
     }else if(route!=null){
      route.entries.Add(a);
      route.search+=" "+species[int.Parse(a[3])-1];
      if(route.entries.Count==1||route.entries[route.entries.Count-2][2]!=a[2])route.search+=" "+EncounterName(a[2]);
     }
    }
   }
  }
  readonly Dictionary<int,List<int[]>> trainerTeams=new Dictionary<int,List<int[]>>();
  readonly Dictionary<int,int[]> trainerProfiles=new Dictionary<int,int[]>();
  sealed class Machine {
   internal string code;
   internal int move;
   internal int[] learners;
   internal bool Accepts(int dex){return Array.BinarySearch(learners,dex)>=0;}
  }
  readonly List<Machine> machineList=new List<Machine>();
  readonly HashSet<int> uniqueMachineForms=new HashSet<int>();
  string MachineSpecies(int key){
   if(uniqueMachineForms.Contains(key))return species[key/32-1]+" · "+formNames[key];
   return species[key-1]+(key==413?UI.T(" · 草木蓑衣"," · Plant"):"");
  }
  void ReadMachines(){
   string path=Asset("machines"+gameGroup+".gz");
   if(!File.Exists(path)||machineList.Count!=0)return;
   using(var zip=new GZipStream(File.OpenRead(path),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     var parts=line.Split(' ');
     var learners=new int[parts.Length-2];
     for(int i=0;i<learners.Length;i++)learners[i]=int.Parse(parts[i+2]);
     foreach(int learner in learners)if(formNames.ContainsKey(learner))uniqueMachineForms.Add(learner);
     machineList.Add(new Machine{code=parts[0],move=int.Parse(parts[1]),learners=learners});
    }
   }
  }
  readonly Dictionary<int,string[]> trainerIdentities=new Dictionary<int,string[]>();
  void ReadTrainerTeams(){
   string identities=Asset("identities"+gameGroup+".gz");
   if(!ds&&File.Exists(identities)){
    using(var zip=new GZipStream(File.OpenRead(identities),CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string line;
     while((line=reader.ReadLine())!=null){
      var fields=line.Split('\t');
      if(fields.Length==6)trainerIdentities[int.Parse(fields[0])]=fields;
     }
    }
   }
   string profiles=Asset("profiles"+gameGroup+".gz");
   if(!ds&&File.Exists(profiles)){
    using(var zip=new GZipStream(File.OpenRead(profiles),CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string line;
     while((line=reader.ReadLine())!=null){
      var fields=Array.ConvertAll(line.Split(' '),int.Parse);
      trainerProfiles[fields[0]]=fields;
     }
    }
   }
   string file=Asset("teams"+gameGroup+".gz");
   if(!File.Exists(file))return;
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     var mon=Array.ConvertAll(line.Split(' '),int.Parse);
     if(!trainerTeams.ContainsKey(mon[0]))trainerTeams.Add(mon[0],new List<int[]>());
     trainerTeams[mon[0]].Add(mon);
    }
   }
  }
  int opposingTrainer,fallenSlots;
  bool ReadFallenSlots(string line){
   int before=opposingTrainer,mask=fallenSlots;
   opposingTrainer=fallenSlots=0;
   if(line!=null&&trainerBits!=null){
    var fields=line.Split(' ');
    int id,bits;
    List<int[]> team;
    if(fields.Length>=5&&int.TryParse(fields[1],out id)&&trainerTeams.TryGetValue(id,out team)&&
       fields.Length==3+team.Count*2&&int.TryParse(fields[2],out bits)&&bits>=0&&bits<(1<<team.Count)){
     for(int i=0;i<team.Count;i++){
      int slot;
      if(!int.TryParse(fields[3+i*2],out slot)||slot<1||slot>stats.Length||
         !stats[slot-1].StartsWith(team[i][1]+" ")||fields[4+i*2]!=team[i][2].ToString()){
       bits=-1;break;
      }
     }
     if(bits>=0){opposingTrainer=id;fallenSlots=bits;}
    }
   }
   return before!=opposingTrainer||mask!=fallenSlots;
  }
  bool Fallen(int trainer,int index){return trainer==opposingTrainer&&(fallenSlots&(1<<index))!=0;}
  // Ironmon TrainerData.GymTMs and NDS GameInfo.GYM_TMS, paired with
  // move IDs from each game's original TM table. Badge order is regional.
  int[,] GymMachines(){
   if(hoenn)return new int[,]{{39,317},{8,339},{34,351},{50,315},{42,263},{40,332},{4,347},{3,352}};
   if(kanto)return new int[,]{{39,317},{3,352},{34,351},{19,202},{6,92},{4,347},{38,126},{26,89}};
   if(TwoRegions)return new int[,]{{51,355},{89,369},{45,213},{30,247},{1,264},{23,231},{7,258},{59,406},
    {80,157},{3,352},{34,351},{19,202},{84,398},{48,285},{50,315},{92,433}};
   if(generation==4)return new int[,]{{76,446},{86,447},{60,409},{55,362},{65,421},{91,430},{72,419},{57,451}};
   if(badgeFamily=="BW")return new int[,]{{83,526},{67,514},{76,522},{72,521},{78,523},{62,512},{79,524},{82,525}};
   if(badgeFamily=="BW2")return new int[,]{{83,526},{9,474},{76,522},{72,521},{78,523},{62,512},{82,525},{55,503}};
   return null;
  }
  IEnumerable<string[]> GymLeaders(int badge){
   int leader=hoenn?265+badge:kanto?new[]{414,415,416,417,418,420,419,350}[badge]:0;
   foreach(var route in routes)foreach(var entry in route.entries){
    if(leader!=0){
     if(entry[0]=="T"&&entry[2]==leader.ToString()&&entry[7]=="1"){yield return entry;yield break;}
    }else if(entry[0]=="D"&&entry[6]==(badge%8+1).ToString()&&(entry[1]=="Kanto Gyms")== (badge>=8))
     yield return entry;
   }
  }
  bool hideUnbeaten;
  Action refreshTrainerView;
  bool RouteMatches(RoutePage route,string needle){
   if(route.search.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0)return true;
   foreach(var entry in route.entries){
    if(entry[0]!="D"&&entry[0]!="T")continue;
    if(entry[0]=="T"&&!CountTrainer(entry))continue;
    List<int[]> team;
    if(!trainerTeams.TryGetValue(int.Parse(entry[2]),out team))continue;
    bool hidden=entry[0]=="T"&&hideUnbeaten&&!Defeated(entry);
    for(int i=0;i<team.Count;i++)
     if((!hidden||Fallen(team[i][0],i))&&species[team[i][1]-1].IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0)return true;
   }
   return false;
  }
  void ReadRoutes(){
   if(routes.Count!=0||generation>5||gameGroup=="GC6"||gameGroup=="GXX")return;
   string code=gameGroup=="APA"?"ADA":gameGroup=="IPG"?"IPK":gameGroup=="IRD"?"IRE":gameGroup;
   string file=Asset("routes"+code+".gz");
   if(!File.Exists(file))return;
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    RoutePage route=null;
    while((line=reader.ReadLine())!=null){
     var a=line.Split('\t');
     if(a[0]=="R"){
      route=new RoutePage{layout=int.Parse(a[1]),title=UI.English||a[3]==""?a[2]:a[3],search=a[2]+" "+a[3]};
      if(a.Length>=6&&a[4]!=""){
       route.region=a[4];route.regionTitle=UI.English||a[5]==""?a[4]:a[5];
       route.search+=" "+a[4]+" "+a[5];
      }
      routes.Add(route);
     }else if(a[0]=="D"){
      string group=UI.English||a[7]==""?a[1]:a[7];
      if(route==null||route.title!=group){
       route=new RoutePage{title=group,search=a[1]+" "+a[7]};routes.Add(route);
      }
      route.entries.Add(a);route.search+=" "+a[2]+" "+a[3]+" "+a[4]+" "+a[8]+(a.Length>9?" "+a[9]:"");
     }else if(route!=null){
      route.entries.Add(a);
      if(a[0]=="W")route.search+=" "+species[int.Parse(a[3])-1];
      else route.search+=" "+a[2]+" "+a[6]+" "+a[3].Replace('-',' ');
     }
    }
   }
   ReadTrainerTeams();
   if(ds)ReadWildRoutes();
  }
  string EncounterName(string key){
   if(ds&&key.Contains(":")){
    var parts=key.Split(':');
    bool five=generation==5;
    string method=(five?UI.T("草丛|深色草丛|摇动草丛|冲浪|水纹冲浪|钓鱼|水纹钓鱼","Grass|Dark grass|Rustling grass|Surf|Ripple surf|Fishing|Ripple fishing"):
     UI.T("草丛|冲浪|破旧钓竿|好钓竿|厉害钓竿|碎岩|捕虫大赛|头锤|头锤 2|特殊头锤","Grass|Surf|Old Rod|Good Rod|Super Rod|Rock Smash|Bug Contest|Headbutt|Headbutt 2|Special tree")).Split('|')[int.Parse(parts[0])];
    string condition=parts.Length>2?parts[2]:"0";
    if(condition=="1")method+=UI.T(" · 大量出现"," · Swarm");
    if(condition=="2")method+=UI.T(" · 丑丑鱼钓点"," · Feebas tile");
    if(condition=="4")method+=UI.T(" · 取得全国图鉴前"," · Regional Dex");
    else if(!five&&parts[0]=="6")method+=UI.T(" · 取得全国图鉴后"," · National Dex");
    if(parts[1].Length==(five?4:3))return method;
    var periods=(five?UI.T("春|夏|秋|冬","Spring|Summer|Fall|Winter"):UI.T("早晨|白天|夜晚","Morning|Day|Night")).Split('|');
    return method+"  "+String.Join("/",Array.ConvertAll(parts[1].ToCharArray(),c=>periods[c-'0']));
   }
   switch(key){
    case "Walking":return UI.T("草丛 / 洞窟","Walking");
    case "Surfing":return UI.T("冲浪","Surfing");
    case "Underwater":return UI.T("潜水","Underwater");
    case "Static":return UI.T("定点","Static");
    case "RockSmash":return UI.T("碎岩","Rock Smash");
    case "Old Rod":return UI.T("破旧钓竿","Old Rod");
    case "Good Rod":return UI.T("好钓竿","Good Rod");
    case "Super Rod":return UI.T("厉害钓竿","Super Rod");
    default:return key;
   }
  }
  static int DexVersion(string game){
   switch(game){
    case "BPE":return 6;
    case "BPR":return 7;
    case "BPG":return 107;
    case "ADA":case "APA":return 8;
    case "CPU":return 9;
    case "IPK":case "IPG":return 10;
    case "IRA":case "IRB":return 11;
    case "GC6":return 12;
    case "GXX":return 13;
    case "IRE":case "IRD":return 14;
    case "EKJ":case "EK2":return 15;
    case "ECR":case "ECL":return 16;
    case "BND":case "BNE":return 17;
    case "A2A":case "A2B":return 18;
    default:return 5;
   }
  }
  sealed class DexBook {
   internal readonly Dictionary<int,string[]> pokemon=new Dictionary<int,string[]>();
   internal readonly Dictionary<string,string> text=new Dictionary<string,string>();
   internal readonly Dictionary<string,string> english=new Dictionary<string,string>();
   internal readonly Dictionary<int,List<int>> children=new Dictionary<int,List<int>>();
   internal readonly Dictionary<int,int> slot=new Dictionary<int,int>();
   readonly Dictionary<int,int[]> ranks=new Dictionary<int,int[]>();
   internal int[] StatRanks(int speciesId){
    if(ranks.Count==0){
     var values=new Dictionary<int,int[]>();
     foreach(var entry in pokemon){
      values.Add(entry.Key,Array.ConvertAll(entry.Value[4].Split(),int.Parse));
      ranks.Add(entry.Key,new int[6]);
     }
     var order=new List<int>(values.Keys);
     for(int i=0;i<6;i++){
      order.Sort((a,b)=>values[a][i]==values[b][i]?a.CompareTo(b):values[b][i].CompareTo(values[a][i]));
      for(int j=0;j<order.Count;j++)ranks[order[j]][i]=j+1;
     }
    }
    return ranks[speciesId];
   }
   internal DexBook(int version,string[] stats){
    for(int i=0;i<stats.Length;i++)if(stats[i]!="0")slot[int.Parse(stats[i].Split()[0])]=i+1;
    using(var stream=File.OpenRead(Asset("dex"+version+".gz")))
    using(var zip=new GZipStream(stream,CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string row;
     while((row=reader.ReadLine())!=null){
      var fields=row.Split('\t');
      if(fields[0]=="P"){
       int id=int.Parse(fields[1]),parent=int.Parse(fields[3]);
       pokemon.Add(id,fields);
       if(parent>0){
        if(!children.ContainsKey(parent))children.Add(parent,new List<int>());
        children[parent].Add(id);
       }
      }
      else{
       string key=fields[0]+fields[1],value=fields[UI.English||fields[2]==""?3:2];
       if(fields[0]!="E")english[key]=fields[3];
       if(text.ContainsKey(key))text[key]+=" / "+value;
       else text.Add(key,value);
      }
     }
    }
   }
  }
  DexBook book;
  string DexHint(string kind,int id,string fallback){
   if(id<=0)return fallback;
   if(book==null)book=new DexBook(dexVersion,stats);
   string text;
   if(!book.text.TryGetValue(kind+id,out text)||String.IsNullOrWhiteSpace(text))return fallback;
   string name=kind=="M"?CaptureMove(id):id<=abilities.Length?abilities[id-1]:"";
   string source=!UI.English&&generation<7?"  ·  第七世代说明":"";
   var lines=new List<string>{name+source};
   int limit=UI.English?52:26;
   while(text.Length>limit){
    int cut=UI.English?text.LastIndexOf(' ',limit):limit;
    if(cut<=0)cut=limit;
    if(char.IsHighSurrogate(text[cut-1]))cut--;
    lines.Add(text.Substring(0,cut));
    text=text.Substring(cut).TrimStart();
   }
   lines.Add(text);lines.Add(fallback);
   return String.Join(Environment.NewLine,lines);
  }
  string DefenseHint(long[] mon){
   var meta=MemberData(mon);
   int skill=EffectiveAbility(mon);
   var groups=new SortedDictionary<double,List<string>>();
   for(int i=0;i<(generation<6?17:18);i++){
    double multiplier=LiveMatchup(i,0,mon,meta);
    if(multiplier==1)continue;
    if(!groups.ContainsKey(multiplier))groups.Add(multiplier,new List<string>());
    groups[multiplier].Add(typeNames[i]);
   }
   var lines=new List<string>();
   lines.Add(species[meta[0]-1]+FormSuffix(meta[0]==386&&generation==3?386:FormKey(mon))+" · "+(includeAbility&&skill>0&&skill<=abilities.Length?abilities[skill-1]:UI.T("仅看属性","Types only")));
   foreach(var group in groups){
    string tag=group.Key==0?UI.T("免疫","Immune"):group.Key>1?UI.T("弱点","Weak"):UI.T("抵抗","Resists");
    lines.Insert(1,tag+" ×"+group.Key.ToString("0.###")+"   "+String.Join("  ",group.Value));
   }
   if(groups.Count==0)lines.Add(UI.T("所有属性均为等倍","All types deal neutral damage"));
   return String.Join(Environment.NewLine,lines);
  }
  int headerDex,headerLevel,upcoming;
  string learnedHeader,levelHint;
  bool jumpToLevels,jumpToEvolution;
  int jumpToForm;
  void LearnHeader(int dex,int level){
   if(headerDex==dex&&headerLevel==level)return;
   if(book==null)book=new DexBook(dexVersion,stats);
   headerDex=dex;headerLevel=level;upcoming=0;
   var levels=new List<string>();
   int reached=0;
   string[] row;
   string learned;
   if(!formLevels.TryGetValue(dex,out learned)&&book.pokemon.TryGetValue(dex,out row))learned=row[5];
   if(learned!=null){
    foreach(var pair in learned.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
     int at=int.Parse(pair.Split(':')[0]);
     if(at==0)continue;
     if(at<=level)reached++;
     else if(upcoming==0||at<upcoming)upcoming=at;
     levels.Add(at.ToString());
    }
   }
   learnedHeader=UI.T("招式","Moves")+"  "+reached+"/"+levels.Count;
   levelHint=levels.Count==0?UI.T("没有升级招式","No level-up moves"):UI.T("学习等级","Move levels");
   for(int i=0;i<levels.Count;i++)levelHint+=(i%8==0?"\n":"  ")+levels[i];
   levelHint+=UI.T("\n点击查看升级招式","\nClick for level-up moves");
  }
  // Ironmon Input.infoShortcutPressed and RouteData.getPivotOrSafariRouteIds.
  int[] EarlyRoutes(bool safari){
   if(kanto)return safari?new[]{147,148,149,150}:new[]{89,90,110,117};
   bool emerald=gameGroup=="BPE";
   if(safari)return emerald?new[]{238,239,240,241,394,395}:new[]{239,240,241,242};
   return new[]{17,18,19,20,32,emerald?135:136};
  }
  int quickWalkingRoute;
  void QuickRoute(int level){
   int id=currentRoute;
   if(id<=0||id>routes.Count)return;
   int layout=routes[id-1].layout;
   bool safari=Array.IndexOf(EarlyRoutes(true),layout)>=0;
   if(level<13||safari){
    bool town=kanto?layout>=78&&layout<=80:layout==1||layout==4||layout==10||layout==11;
    if(town&&!routes[id-1].entries.Exists(e=>e[0]=="W"&&e[2]=="Walking")){
     int first=EarlyRoutes(false)[0];
     int index=routes.FindIndex(r=>r.layout==first);
     if(index>=0)id=index+1;
    }
    quickWalkingRoute=id;
   }
   try{OpenDex("R",id);}finally{quickWalkingRoute=0;}
  }
  Panel dexPanel;
  Action dexBack;
  Action<int> dexPage;
  void OpenDex(string kind,int selected){OpenFilteredDex(kind,selected,null);}
  void OpenFilteredDex(string kind,int selected,string methodFilter){
   if(dexPanel!=null)return;
   ReadRoutes();
   if(book==null)book=new DexBook(dexVersion,stats);
   if(kind=="F"){if(!formLevels.ContainsKey(selected)){kind="P";selected=0;}}
   else if(kind=="T"){if(!trainerTeams.ContainsKey(selected)){kind="R";selected=0;}}
   else if(selected<1||(kind=="R"?selected>routes.Count:kind=="P"?!book.pokemon.ContainsKey(selected):!book.text.ContainsKey(kind+selected)))selected=0;
   ReadMachines();
   bool showRanks=false;
   var host=dexPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor,ForeColor=Color.White};
   var pixel=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);host.Font=pixel;
   host.Disposed+=(o,e)=>{refreshTrainerView=null;dexBack=null;dexPage=null;pixel.Dispose();dexPanel=null;};
   Controls.Add(host);host.BringToFront();
   var active=Color.FromArgb(63,66,78);
   var normal=Color.FromArgb(36,36,40);
   var gold=Color.FromArgb(255,217,96);
   var muted=Color.FromArgb(186,192,203);
   var link=Color.FromArgb(147,209,253);
   var backStack=new Stack<Action>();
   var routeFilters=new Dictionary<int,string>();
   if(methodFilter!=null)routeFilters[selected]=methodFilter;
   var trainerPicks=new Dictionary<int,int>();
   var body=new Panel{AutoScroll=true,Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom};
   body.SetBounds(0,32,host.Width,host.Height-32);host.Controls.Add(body);
   Action back=()=>{if(backStack.Count==0)host.Dispose();else backStack.Pop()();};
   dexBack=back;
   dexPage=step=>{
    var list=body.Controls["DexIndex"] as ListBox;
    if(list!=null){
     if(list.Items.Count==0)return;
     int count=Math.Max(1,list.ClientSize.Height/list.ItemHeight-1);
     list.SelectedIndex=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+step*count));
     list.Focus();
    }else{
     int next=-body.AutoScrollPosition.Y+step*Math.Max(1,body.ClientSize.Height-24);
     body.AutoScrollPosition=new Point(0,Math.Max(0,next));
    }
   };
   Action reset=()=>{
    body.SuspendLayout();body.AutoScrollPosition=Point.Empty;
    while(body.Controls.Count>0)body.Controls[0].Dispose();
   };
   Func<Control,string,int,int,int,Action,Button> button=(parent,title,x,y,width,click)=>{
    var b=new Button{FlatStyle=FlatStyle.Flat,BackColor=normal,ForeColor=Color.White,
     Cursor=Cursors.Hand,Text=title,UseMnemonic=false,TabStop=true};
    b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=active;
    b.SetBounds(x,y,width,28);b.Click+=(o,e)=>click();
    parent.Controls.Add(b);return b;
   };
   var tabs=new Dictionary<string,Button>();
   Action<string,int> render=null;
   Action<string,int> go=(k,id)=>{
    string prev=kind;int old=selected;int pos=-body.AutoScrollPosition.Y;
    var indexList=body.Controls["DexIndex"] as ListBox;
    int index=indexList==null?-1:indexList.SelectedIndex;
    int first=indexList==null?0:indexList.TopIndex;
    backStack.Push(()=>{
     render(prev,old);body.AutoScrollPosition=new Point(0,pos);
     var restored=body.Controls["DexIndex"] as ListBox;
     if(restored!=null&&index>=0&&index<restored.Items.Count){
      restored.SelectedIndex=index;restored.TopIndex=first;restored.Focus();
     }
    });
    render(k,id);
   };
   Func<string,int,string> name=(k,i)=>k=="R"?routes[i-1].title:k=="P"?species[i-1]+(i==386?FormSuffix(i):""):k=="A"?abilities[i-1]:moves[i];
   var query=new Dictionary<string,string>{{"P",""},{"M",""},{"A",""},{"R",""}};
   var keys=routes.Count==0?new[]{"P","M","A"}:new[]{"P","M","A","R"};
   var titles=new[]{UI.T("宝可梦","Pokémon"),UI.T("招式","Moves"),UI.T("特性","Abilities"),UI.T("道路","Routes")};
   int unit=(host.Width-50)/keys.Length;
   for(int i=0;i<keys.Length;i++){
    string key=keys[i];
    tabs[key]=button(host,titles[i],i*unit,0,unit-1,()=>{backStack.Clear();render(key,0);});
   }
   var exit=button(host,"×",keys.Length*unit,0,host.Width-keys.Length*unit,back);
   host.Resize+=(o,e)=>{
    int n=(host.Width-50)/keys.Length;
    for(int i=0;i<keys.Length;i++)tabs[keys[i]].SetBounds(i*n,0,n-1,28);
    exit.SetBounds(keys.Length*n,0,host.Width-keys.Length*n,28);
   };
   render=(k,id)=>{
    kind=k;selected=id;
    reset();
    exit.Text=backStack.Count>0?UI.T("返回","Back"):"×";
    string tabKey=k=="T"?"R":k=="G"?"M":k=="L"||k=="H"||k=="F"?"P":k;
    foreach(var tab in tabs){tab.Value.BackColor=tab.Key==tabKey?active:normal;tab.Value.ForeColor=tab.Key==tabKey?gold:Color.White;}
    int width=body.Width-26;
    if(id==0){
     var field=new TextBox{BorderStyle=BorderStyle.FixedSingle,BackColor=normal,ForeColor=Color.White,Text=query[k]};
     bool routeList=k=="R";
     int left=routeList?104:98;
     field.SetBounds(left,3,body.Width-left-7,24);field.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
     var hint=new Label{Text=UI.T("名称或编号","Name or ID"),ForeColor=muted};
     hint.SetBounds(7,6,90,20);
     var list=new ListBox{Name="DexIndex",BorderStyle=BorderStyle.None,IntegralHeight=false,BackColor=normal,ForeColor=Color.White,
      Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom};
     list.SetBounds(6,29,body.Width-12,body.Height-35);
     body.Controls.AddRange(new Control[]{field,hint,list});
     if(routeList){
      hint.Hide();
      button(body,UI.T("遇敌查询","Encounters"),6,0,90,()=>FindWild(FindForm(),gameGroup));
     }
     if(k=="M"&&trainerTeams.Count>0&&GymMachines()!=null){
      hint.Hide();
      button(body,UI.T("道馆奖励","Gym TMs"),6,0,86,()=>go("G",1)).Name="GymRewards";
     }
     var ids=new List<int>();
     Action filter=()=>{
      query[k]=field.Text;string needle=field.Text.Trim().TrimStart('#');
      list.BeginUpdate();list.Items.Clear();ids.Clear();
      int max=routeList?routes.Count:k=="P"?book.pokemon.Count:k=="M"?Math.Min(info.Length,moves.Length-1):abilities.Length;
      for(int i=1;i<=max;i++){
       if(!routeList&&(k=="P"?!book.pokemon.ContainsKey(i):!book.text.ContainsKey(k+i)))continue;
       string text=i.ToString("000")+"   "+name(k,i);
       if(routeList){
        var route=routes[i-1];
        if(!RouteMatches(route,needle))continue;
        text=route.title;
        if(ds&&route.entries.Count!=0)
         text=(route.entries[0][0]=="D"?UI.T("训练家  ","Trainer  "):UI.T("遇敌    ","Wild  "))+text;
        if(currentRoute==i){
         ids.Insert(0,i);list.Items.Insert(0,UI.T("当前位置  ","Here  ")+route.title);continue;
        }
       }else if(text.IndexOf(needle,StringComparison.OrdinalIgnoreCase)<0)continue;
       ids.Add(i);list.Items.Add(text);
      }
      if(ids.Count>0)list.SelectedIndex=0;
      list.EndUpdate();
     };
     field.TextChanged+=(o,e)=>filter();
     Action choose=()=>{if(list.SelectedIndex>=0)go(k,ids[list.SelectedIndex]);};
     list.MouseClick+=(o,e)=>{if(list.IndexFromPoint(e.Location)>=0)choose();};
     KeyEventHandler navigate=(o,e)=>{
      if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;choose();}
      else if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;back();}
      else if(o==field&&e.KeyCode==Keys.Down){e.SuppressKeyPress=true;list.Focus();}
     };
     field.KeyDown+=navigate;list.KeyDown+=navigate;
     filter();body.ResumeLayout();field.Focus();field.SelectAll();return;
    }
    int y=4;
    Action<string,Color> row=(value,color)=>{
     var l=new Label{Text=value,ForeColor=color,UseMnemonic=false,AutoSize=true,MaximumSize=new Size(width,0)};
     l.Location=new Point(6,y);body.Controls.Add(l);y+=Math.Max(16,l.GetPreferredSize(new Size(width,0)).Height)+5;
    };
    Action<string,int,string> jump=(target,index,prefix)=>{
     if(index<1||(target=="P"?!book.pokemon.ContainsKey(index):!book.text.ContainsKey(target+index)))return;
     var b=button(body,prefix+name(target,index)+"   ›",6,y,width,()=>go(target,index));
     b.TextAlign=ContentAlignment.MiddleLeft;b.ForeColor=link;y+=30;
    };
    int levelScroll=-1;
    Action<string> drawLevels=learned=>{
     if(jumpToLevels)levelScroll=y;
     row(UI.T("升级招式","Level-up moves"),gold);
     foreach(string token in learned.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
      string[] v=token.Split(':');
      if(jumpToLevels&&upcoming>0&&int.Parse(v[0])==upcoming){
       levelScroll=y;
       row(UI.T("下次学习","Next level-up moves"),gold);
       jumpToLevels=false;
      }
      jump("M",int.Parse(v[1]),v[0]=="0"?UI.T("进化   ","Evo   "):"Lv."+v[0].PadLeft(2)+"   ");
     }
    };
    if(k=="F"){
     var form=formStats[id];
     var title=button(body,species[form[0]-1]+" · "+formNames[id]+"  ›",6,y,width,()=>go("P",form[0]));
     title.ForeColor=gold;title.Name="VariantSpecies";y+=31;
     jump("A",form[4],UI.T("特性   ","Ability   "));
     if(form[5]!=form[4])jump("A",form[5],UI.T("特性   ","Ability   "));
     if(formHidden[id]>0&&formHidden[id]!=form[4]&&formHidden[id]!=form[5])
      jump("A",formHidden[id],UI.T("隐藏特性   ","Hidden   "));
     drawLevels(formLevels[id]);
     body.ResumeLayout();
     if(levelScroll>=0)body.AutoScrollPosition=new Point(0,levelScroll);
     return;
    }
    if(k=="L"||k=="H"){
     bool gym=k=="H";
     var all=button(body,UI.T("可学招式","Compatible"),6,0,width/2-1,()=>render("L",id));
     var rewards=button(body,UI.T("道馆奖励","Gym TMs"),7+width/2,0,width/2-1,()=>render("H",id));
     all.Name="AllMachines";rewards.Name="GymCompatibility";
     (gym?rewards:all).BackColor=active;(gym?rewards:all).ForeColor=gold;
     y=32;
     var available=machineList.FindAll(m=>m.Accepts(id));
     int dexId=uniqueMachineForms.Contains(id)?id/32:id;
     if(uniqueMachineForms.Contains(dexId*32+1)){
      for(int i=0;i<3;i++){
       int choice=i==0?dexId:dexId*32+i;
       var option=button(body,i==0?UI.T("草木蓑衣","Plant"):formNames[choice],6+i*(width/3),y,width/3-2,()=>render(k,choice));
       option.Name="MachineForm"+i;
       if(choice==id){option.BackColor=active;option.ForeColor=gold;}
      }
      y+=31;
     }
     row(species[dexId-1]+"    "+UI.T("可学 ","Compatible ")+available.Count+" / "+machineList.Count,link);
     if(gym){
      var gymData=GymMachines();
      for(int i=0;i<gymData.GetLength(0);i++){
       if(TwoRegions&&i%8==0)row(i==0?UI.T("城都","Johto"):UI.T("关都","Kanto"),gold);
       var machine=machineList.Find(m=>m.code=="TM"+gymData[i,0].ToString("00"));
       if(machine==null)continue;
       var badge=new PictureBox{Image=badges[(i<8?8:24)+i%8],SizeMode=PictureBoxSizeMode.CenterImage};
       int col=i%2;
       int x=6+col*(width/2+1);
       badge.SetBounds(x,y,18,30);body.Controls.Add(badge);
       bool ok=machine.Accepts(id);
       var action=button(body,moves[machine.move],x+19,y,width/2-62,()=>go("M",machine.move));
       action.Height=30;action.AutoEllipsis=true;action.Name="Reward"+machine.code;
       action.ForeColor=ok?link:Color.White;
       tip.SetToolTip(action,machine.code+"   "+moves[machine.move]);
       var status=new Label{Text=ok?UI.T("可学","Yes"):UI.T("不可学","No"),ForeColor=ok?gold:muted,
        Name="Accept"+machine.code,Tag=ok,TextAlign=ContentAlignment.MiddleCenter};
       status.SetBounds(x+width/2-43,y,42,30);body.Controls.Add(status);
       if(col==1)y+=33;
      }
     }else{
      available.Sort((a,b)=>a.code[0]==b.code[0]?String.CompareOrdinal(a.code,b.code):b.code[0]-a.code[0]);
      foreach(var machine in available){
       var action=button(body,machine.code+"   "+moves[machine.move],6,y,width,()=>go("M",machine.move));
       action.Name=machine.code;action.TextAlign=ContentAlignment.MiddleLeft;action.Height=23;y+=25;
      }
     }
     body.ResumeLayout();return;
    }
    if(k=="G"){
     var machines=GymMachines();
     int first=id==2?8:0;
     if(TwoRegions){
      var johto=button(body,UI.T("城都","Johto"),6,0,width/2-1,()=>render("G",1));
      var kantoTab=button(body,UI.T("关都","Kanto"),7+width/2,0,width/2-1,()=>render("G",2));
      johto.Height=kantoTab.Height=23;kantoTab.Name="KantoRewards";johto.Name="JohtoRewards";
      (first==0?johto:kantoTab).ForeColor=gold;
      (first==0?johto:kantoTab).BackColor=active;
      y=25;
     }
     for(int i=first;i<first+8;i++){
      var leaders=new List<string[]>(GymLeaders(i));
      int mid=leaders.Count>1?width/2:width*3/5;
      int leaderWidth=(width-mid)/Math.Max(1,leaders.Count);
      const int h=22;
      for(int n=0;n<leaders.Count;n++){
       var entry=leaders[n];
       int trainer=int.Parse(entry[2]),move=machines[i,1];
       string leader=UI.English?entry[3]:entry[ds?9:6];
       if(n==0){
        var badge=new PictureBox{Image=badges[(i<8?8:24)+i%8],SizeMode=PictureBoxSizeMode.CenterImage};
        badge.SetBounds(6,y,21,h);body.Controls.Add(badge);
        var tm=button(body,"TM"+machines[i,0].ToString("00")+"   "+moves[move],29,y,mid-24,()=>go("M",move));
        tm.Height=h;tm.TextAlign=ContentAlignment.MiddleLeft;tm.Name="GymMove"+trainer;
        tm.Tag=move;tm.AutoEllipsis=true;tm.ForeColor=link;
        tm.MouseEnter+=(sender,args)=>tip.SetToolTip(tm,DexHint("M",move,tm.Text));
       }
       var opponent=button(body,leader+(leaders.Count==1?" ›":""),7+mid+n*leaderWidth,y,leaderWidth-1,()=>go("T",trainer));
       opponent.Name="GymLeader"+trainer;opponent.Height=h;opponent.AutoEllipsis=true;
      }
      y+=TwoRegions?h:h+2;
     }
     body.ResumeLayout();return;
    }
    if(k=="T"){
     var team=trainerTeams[id];
     if(ds){
      foreach(var group in routes){
       var entry=group.entries.Find(a=>a[0]=="D"&&int.Parse(a[2])==id);
       if(entry==null)continue;
       var battles=group.entries.FindAll(a=>a[0]=="D"&&trainerTeams.ContainsKey(int.Parse(a[2])));
       int index=battles.IndexOf(entry);
       Action<int> cycleTrainer=delta=>render("T",int.Parse(battles[(index+delta+battles.Count)%battles.Count][2]));
       button(body,"‹",6,0,28,()=>cycleTrainer(-1)).Name="PrevTrainer";
       button(body,"›",width-22,0,28,()=>cycleTrainer(1)).Name="NextTrainer";
       string title=entry[3]==""?group.title:UI.English?entry[3]:entry[9];
       int pickIndex;
       trainerPicks.TryGetValue(id,out pickIndex);
       int iv=team[pickIndex][4];
       var caption=new Label{Text=title+"  #"+id+"    "+UI.T("个体值 ","IV ")+iv,ForeColor=gold,
        AutoEllipsis=true,TextAlign=ContentAlignment.MiddleCenter,Name="TrainerName"};
       caption.SetBounds(35,0,width-58,28);body.Controls.Add(caption);
       Action<int> selectMember=next=>{trainerPicks[id]=(next+team.Count)%team.Count;render("T",id);};
       button(body,"‹",6,30,28,()=>selectMember(pickIndex-1)).Name="PrevMember";
       button(body,"›",width-22,30,28,()=>selectMember(pickIndex+1)).Name="NextMember";
       int step=(width-58)/team.Count;
       for(int i=0;i<team.Count;i++){
        int target=i;
        var ball=button(body,"",35+i*step,30,step-1,()=>selectMember(target));
        ball.Name="Member"+i;ball.AccessibleName=species[team[i][1]-1];
        if(i==pickIndex)ball.BackColor=active;
        var icon=Image.FromFile(Asset(i==pickIndex?"pokeball_large.png":"pokeball_large_off.png"));
        ball.Image=icon;ball.Disposed+=(sender,args)=>icon.Dispose();
       }
       var selectedMon=team[pickIndex];
       int speciesId=selectedMon[1],level=selectedMon[2];
       var speciesButton=button(body,"Lv."+level+"  "+species[speciesId-1]+"  ›",6,60,width/2,()=>go("P",speciesId));
       speciesButton.ForeColor=link;speciesButton.Name="TeamSpecies";
       var held=new Label{Text=selectedMon[3]>0?Item(selectedMon[3]):UI.T("无携带物","No item"),ForeColor=muted,
        AutoEllipsis=true,TextAlign=ContentAlignment.MiddleCenter};
       held.SetBounds(7+width/2,60,width/2-1,28);body.Controls.Add(held);
       var baseValues=book.pokemon[speciesId][4].Split();
       var estimate=new Label{Text=UI.T("能力值估算","Estimated stats"),ForeColor=gold,TextAlign=ContentAlignment.MiddleCenter};
       estimate.SetBounds(6,89,width,17);body.Controls.Add(estimate);
       for(int i=0;i<6;i++){
        int value=((2*int.Parse(baseValues[i])+iv)*level+50)/100+(i==0?level+10:5);
        if(i==0&&speciesId==292)value=1;
        var cell=new Label{Text=IVNames[i]+"\n"+value.ToString(),BackColor=normal,Name="Estimate"+i,
         TextAlign=ContentAlignment.MiddleCenter};
        cell.SetBounds(6+i*(width/6),107,width/6-1,32);body.Controls.Add(cell);
       }
       for(int j=5;j<selectedMon.Length;j++){
        int move=selectedMon[j],column=(j-5)%2;
        var action=button(body,moves[move]+"  PP "+info[move-1].Split()[2],6+column*(width/2+1),141+(j-5)/2*30,width/2-1,()=>go("M",move));
        action.Name="TeamMove"+(j-5);action.AutoEllipsis=true;
       }
       body.ResumeLayout();return;
      }
     }
     int[] profile;
     bool concealed=hideUnbeaten;
     string heading=UI.T("训练家","Trainer")+"  #"+id;
     foreach(var group in routes){
      var entry=group.entries.Find(a=>a[0]=="T"&&int.Parse(a[2])==id&&a[7]=="1");
      if(entry==null)continue;
      heading=(UI.English?entry[3].Replace('-',' '):entry[6])+"  #"+id+"    "+group.title;
      if(Defeated(entry))concealed=false;
      if(trainerBits!=null)heading+=Defeated(entry)?UI.T("  已击败","  Won"):UI.T("  未击败","  Unbeaten");
      break;
     }
     row(heading,gold);y-=4;
     if(trainerProfiles.TryGetValue(id,out profile)){
      int flags=profile[2];
      string ai=(flags&4)!=0?UI.T("高级","Smart"):(flags&2)!=0?UI.T("中级","Semi-smart"):
       (flags&1)!=0?UI.T("普通","Normal"):flags==0?UI.T("简单","Basic"):UI.T("复杂","Complex");
      int low=100,high=0;
      foreach(var mon in team){low=Math.Min(low,mon[2]);high=Math.Max(high,mon[2]);}
      row((profile[1]==1?UI.T("双打","Double"):UI.T("单打","Single"))+"   Lv."+low+(low==high?"":"–"+high)
       +UI.T("   平均个体值 ","   Avg IV ")+profile[3]+"   AI "+ai,muted);y-=4;
      var counts=new SortedDictionary<int,int>();
      for(int i=4;i<profile.Length;i++){
       int key=profile[i];counts[key]=counts.ContainsKey(key)?counts[key]+1:1;
      }
      var supplies=new List<string>();
      foreach(var pair in counts)supplies.Add(Item(pair.Key)+(pair.Value>1?" ×"+pair.Value:""));
      row(UI.T("训练家道具  ","Trainer items  ")+(supplies.Count==0?"—":string.Join("  ",supplies)),Color.White);y-=4;
     }
     int selectedSlot;
     trainerPicks.TryGetValue(id,out selectedSlot);
     if(concealed&&!Fallen(id,selectedSlot)){
      for(int i=0;i<team.Count;i++)if(Fallen(id,i)){selectedSlot=i;break;}
     }
     int cellWidth=width/6;
     for(int i=0;i<team.Count;i++){
      int target=i;
      var mon=team[i];
      bool hiddenSlot=concealed&&!Fallen(id,i);
      var member=button(body,"Lv."+mon[2],6+i*cellWidth,y,cellWidth-2,()=>{if(!hiddenSlot){trainerPicks[id]=target;render("T",id);}});
      member.Height=46;member.Name="Member"+i;member.TextAlign=ContentAlignment.BottomCenter;
      if(hiddenSlot){
       member.AccessibleName=member.Text;member.TabStop=false;member.Cursor=Cursors.Default;
       var ball=Image.FromFile(Asset("pokeball_large_off.png"));
       member.Image=ball;member.ImageAlign=ContentAlignment.TopCenter;
       member.Disposed+=(sender,args)=>ball.Dispose();
       continue;
      }
      member.AccessibleName=species[mon[1]-1]+"  "+member.Text;
      if(i==selectedSlot){member.BackColor=active;member.ForeColor=gold;}
      member.Paint+=(sender,args)=>{
       Sprite(args.Graphics,book.slot[mon[1]],(member.Width-30)/2,-2,30);
       if(mon[3]>0)args.Graphics.FillEllipse(Brushes.Gold,member.Width-8,3,5,5);
      };
     }
     y+=48;
     if(concealed&&!Fallen(id,selectedSlot)){
      row(trainerBits==null?UI.T("未读取到训练家记录，队员已隐藏","Trainer record unavailable. Team hidden."):
       UI.T("击败这位训练家后可查看队员","Defeat this trainer to reveal the team."),muted);
      body.ResumeLayout();return;
     }
     var current=team[selectedSlot];
     var details=button(body,species[current[1]-1]+"  ›",6,y,width/2-25,()=>go("P",current[1]));
     details.ForeColor=link;details.Name="TeamSpecies";
     var heldItem=new Label{Text=current[3]>0?Item(current[3]):UI.T("无携带物","No item"),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleCenter};
     var memberIv=new Label{Name="MemberIV",Text="IV "+current[4],ForeColor=gold,TextAlign=ContentAlignment.MiddleCenter};
     memberIv.SetBounds(6+width/2-24,y,48,28);body.Controls.Add(memberIv);
     heldItem.SetBounds(7+width/2+24,y,width/2-25,28);body.Controls.Add(heldItem);y+=30;
     for(int j=5;j<current.Length;j++){
      int move=current[j],col=(j-5)%2;
      var action=button(body,moves[move]+"  PP "+info[move-1].Split()[2],6+col*(width/2+1),y,width/2-2,()=>go("M",move));
      action.Name="TeamMove"+(j-5);action.AutoEllipsis=true;
      if(col==1)y+=30;
     }
     body.ResumeLayout();return;
    }
    Action<string,string> trainerLink=(key,caption)=>{
     int tid=int.Parse(key);
     if(!trainerTeams.ContainsKey(tid)){row(caption,muted);return;}
     var open=button(body,caption+"   ›",6,y,width,()=>go("T",tid));
     open.Tag=tid;open.ForeColor=link;open.TextAlign=ContentAlignment.MiddleLeft;
     open.AutoEllipsis=true;y+=30;
    };
    int scrollTo=-1;
    int last=k=="R"?routes.Count:k=="P"?book.pokemon.Count:k=="M"?info.Length:abilities.Length;
    while(last>0&&k!="P"&&k!="R"&&!book.text.ContainsKey(k+last))last--;
    int end=last;
    button(body,"‹",6,0,29,()=>render(k,id==1?end:id-1));
    button(body,"›",width-24,0,29,()=>render(k,id==end?1:id+1));
    var header=new Label{Text=(k=="R"?"":"#"+id.ToString("000")+"   ")+name(k,id),TextAlign=ContentAlignment.MiddleCenter,ForeColor=gold};
    header.SetBounds(36,0,width-61,28);body.Controls.Add(header);y=35;
    if(k=="R"){
     var route=routes[id-1];
     if(hoenn||kanto){
      bool safari=Array.IndexOf(EarlyRoutes(true),route.layout)>=0;
      var group=EarlyRoutes(safari);
      int at=Array.IndexOf(group,route.layout);
      if(at>=0){
       int nextLayout=group[(at+1)%group.Length];
       int nextRoute=routes.FindIndex(r=>r.layout==nextLayout)+1;
       if(nextRoute>0){
        var nextArea=button(body,(safari?UI.T("狩猎地带","Safari Zone"):UI.T("初期道路","Early routes"))+"  "+(at+1)+"/"+group.Length+"   ›   "+routes[nextRoute-1].title,6,y,width-4,()=>{
         quickWalkingRoute=nextRoute;
         try{go("R",nextRoute);}finally{quickWalkingRoute=0;}
        });
        nextArea.Name="NextRouteGroup";y+=30;
       }
      }
     }
     var methods=new List<string>{""};
     foreach(var encounter in route.entries)
      if(encounter[0]=="W"&&!methods.Contains(encounter[2]))methods.Add(encounter[2]);
     string filterKey="";
     if(methods.Count>1){
      string saved;
      if(routeFilters.TryGetValue(id,out saved)&&methods.Contains(saved))filterKey=saved;
      else if(quickWalkingRoute==id&&methods.Contains("Walking"))filterKey="Walking";
      routeFilters[id]=filterKey;
      int cursor=methods.IndexOf(filterKey);
      Action<int> chooseMethod=n=>{
       if(n<0||n>=methods.Count||n==cursor)return;
       routeFilters[id]=methods[n];render("R",id);
      };
      var selector=new ComboBox{Name="RouteMethod",AccessibleName=UI.T("遭遇类型","Encounter method"),
       DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=normal,ForeColor=Color.White};
      selector.Items.Add(UI.T("全部 · 地点资料","All location data"));
      foreach(string method in methods)if(method!="")selector.Items.Add(EncounterName(method));
      selector.SelectedIndex=cursor;selector.DropDownWidth=Math.Max(width,280);
      selector.SetBounds(39,y+3,width-66,24);body.Controls.Add(selector);
      selector.SelectionChangeCommitted+=(sender,args)=>chooseMethod(selector.SelectedIndex);
      int count=methods.Count-1;
      button(body,"‹",6,y,29,()=>chooseMethod(cursor<=1?count:cursor-1)).Name="PreviousMethod";
      button(body,"›",width-24,y,29,()=>chooseMethod(cursor>=count?1:cursor+1)).Name="NextMethod";
      y+=32;
     }
     if(filterKey==""){
     if(route.region!=""){
      row(route.regionTitle,gold);
      var floors=button(body,UI.T("全区训练家  ","Area trainers  ")+AreaProgress(route)+UI.T("    选择地点 ▾","    Locations ▾"),6,y,width,()=>{});
      y+=32;
      floors.Click+=(sender,args)=>{
       var menu=new ContextMenuStrip{ShowCheckMargin=true,ShowImageMargin=false};
       for(int i=0;i<routes.Count;i++){
        var other=routes[i];
        if(other.region!=route.region)continue;
        int destination=i+1;
        var item=new ToolStripMenuItem(other.title+"    "+TrainerProgress(other)){Checked=destination==id};
        item.Click+=(s,e)=>{if(destination!=id)go("R",destination);};
        menu.Items.Add(item);
       }
       menu.Closed+=(s,e)=>BeginInvoke(new Action(menu.Dispose));
       menu.Show(floors,0,floors.Height);
      };
      row(UI.T("本地点训练家  ","Local trainers  ")+TrainerProgress(route),gold);
     }
     if(methods.Count==1&&route.entries.Count>0&&route.entries[0][0]=="D")y=32;
     int cards=0;
     int columns=Math.Max(1,width/94);
     int cardWidth=width/columns-3;
     bool trainers=false;
     foreach(var a in route.entries){
      if(a[0]=="D"){
       string trainer=UI.English||a.Length<10||a[9]==""?a[3]:a[9];
       int teamId=int.Parse(a[2]);
       if(trainer!=""&&trainerTeams.ContainsKey(teamId)){
        string imagePath=Asset("vs_"+badgeFamily+"_"+a[3]+".png");
        if(File.Exists(imagePath)){
         int col=cards++%columns;
         if(col==0&&cards>1)y+=84;
         var card=button(body,trainer,6+col*(cardWidth+3),y,cardWidth,()=>go("T",teamId));
         card.Height=81;card.Tag=teamId;card.TextAlign=ContentAlignment.BottomCenter;
         card.AccessibleName=trainer+" #"+teamId;
         var portrait=Image.FromFile(imagePath);
         card.Disposed+=(sender,args)=>portrait.Dispose();
         int number;
         Image badge=int.TryParse(a[6],out number)&&number>=1&&number<=8?
          badges[(a[1]=="Kanto Gyms"?23:7)+number]:null;
         card.Paint+=(sender,args)=>{
          float scale=Math.Min(1f,Math.Min((card.Width-4f)/portrait.Width,58f/portrait.Height));
          int w=(int)(portrait.Width*scale),h=(int)(portrait.Height*scale);
          args.Graphics.DrawImage(portrait,(card.Width-w)/2,60-h,w,h);
          if(badge!=null)args.Graphics.DrawImage(badge,2,2,16,16);
         };
         continue;
        }
       }
       if(cards>0){cards=0;y+=84;}
       trainerLink(a[2],"#"+a[2]+"   "+(trainer==""?"":trainer+"   ")+(UI.English||a[8]==""?a[4]:a[8]));
       if(trainer==""&&trainerTeams.ContainsKey(teamId)){
        var preview=button(body,"",6,y,width,()=>go("T",teamId));
        preview.AccessibleName="#"+teamId;preview.Height=32;
        preview.Paint+=(sender,args)=>{
         int x=2;
         foreach(var member in trainerTeams[teamId]){
          Sprite(args.Graphics,book.slot[member[1]],x,0,32);
          x+=33;
         }
        };
        y+=34;
       }
       string ivText=a[5];
       if(trainerTeams.ContainsKey(teamId)){
        int minIv=31,maxIv=0;
        foreach(var member in trainerTeams[teamId]){
         minIv=Math.Min(minIv,member[4]);maxIv=Math.Max(maxIv,member[4]);
        }
        ivText=minIv==maxIv?minIv.ToString():minIv+"–"+maxIv;
       }
       if(ivText!=""||a[6]!="")row((a[6]==""?"":UI.T("徽章 ","Badge ")+a[6]+"   ")+(ivText==""?"":UI.T("个体值 ","IV ")+ivText),muted);
      }else if(a[0]=="T"){
       if(a.Length>=9&&a[7]=="1"&&!CountTrainer(a))continue;
       if(!trainers&&route.region=="")row(UI.T("训练家  ","Trainers  ")+TrainerProgress(route),gold);
       trainers=true;
       string result=trainerBits==null||!CountTrainer(a)?"":Defeated(a)?UI.T("已击败  ","Won  "):UI.T("未击败  ","Unbeaten  ");
       trainerLink(a[2],result+"#"+a[2]+"   "+(UI.English||a[6]==""?a[3].Replace('-',' '):a[6])+TrainerPosition(a,id));
      }
     }
     }
     string area="";
     foreach(var a in route.entries)if(a[0]=="W"&&(filterKey==""||a[2]==filterKey)){
      if(area!=a[2]){
       area=a[2];
       if(filterKey=="")row(EncounterName(area),gold);
      }
      string rate=a[6].EndsWith(".0")?a[6].Substring(0,a[6].Length-2):a[6];
      jump("P",int.Parse(a[3]),"Lv."+a[4]+(a[4]==a[5]?"":"–"+a[5])+(rate==""?"   ":"   "+rate+"%   "));
     }
     if(route.entries.Count==0)row(UI.T("暂无训练家或遇敌资料","No encounter data"),muted);
    }else if(k=="P"){
     string[] p=book.pokemon[id];int local=book.slot[id];
     int[] m=Array.ConvertAll(stats[local-1].Split(),int.Parse);
     var sprite=new Panel();sprite.SetBounds(5,y,44,44);
     sprite.Paint+=(o,e)=>Sprite(e.Graphics,local,0,0,44);body.Controls.Add(sprite);
     row("        "+typeNames[m[2]]+(m[2]==m[3]?"":" / "+typeNames[m[3]]),link);
     int bst=0;foreach(string stat in p[4].Split())bst+=int.Parse(stat);
     row("        "+UI.T("基础捕获率 ","Catch rate ")+p[2]+"    BST "+bst,muted);
     y=Math.Max(y,82);
     var vals=p[4].Split();
     var cells=new Label[6];
     Button toggle=null;
     Action updateStats=()=>{
      var ranks=showRanks?book.StatRanks(id):null;
      toggle.Text=showRanks?UI.T("单项排名","Rank")+"  / "+book.pokemon.Count+"   ⇄":UI.T("种族值   ⇄   查看排名","Base stats   ⇄   Show ranks");
      for(int i=0;i<6;i++){
       cells[i].Text=IVNames[i]+"  "+(showRanks?"#"+ranks[i]:vals[i]);
       cells[i].ForeColor=showRanks?gold:Color.White;
      }
     };
     toggle=button(body,"",6,y,width,()=>{showRanks=!showRanks;updateStats();});
     toggle.Name="StatRankToggle";toggle.ForeColor=link;y+=30;
     for(int j=0;j<2;j++){
      for(int i=0;i<3;i++){
       int at=i+j*3;
       var cell=cells[at]=new Label{Name="StatCell"+at,BackColor=normal,TextAlign=ContentAlignment.MiddleCenter};
       cell.SetBounds(6+i*(width/3),y,width/3-1,21);body.Controls.Add(cell);
      }
      y+=22;
     }
     y+=4;
     updateStats();
     if(machineList.Count>0){
      var tm=button(body,UI.T("招式学习器","TM / HM")+"   "+machineList.FindAll(mach=>mach.Accepts(id)).Count+"   ›",6,y,width,()=>go("L",id));
      tm.Name="MachineList";tm.ForeColor=link;y+=31;
     }
     foreach(var variant in formStats){
      int formId=variant.Key;
      var values=variant.Value;
      if(values[0]!=id)continue;
      int top=y;
      var image=new Panel{Name="FormIcon"+formId};
      image.SetBounds(6,top,32,32);
      image.Paint+=(o,e)=>Sprite(e.Graphics,local,0,0,32,false,null,formId);
      body.Controls.Add(image);
      string typing=typeNames[values[2]]+(values[2]==values[3]?"":" / "+typeNames[values[3]]);
      if(jumpToForm==formId)scrollTo=top;
      var heading=new Label{Text=formNames[formId]+"   "+typing+"   BST "+values[1],ForeColor=gold,AutoSize=true,MaximumSize=new Size(width-40,0)};
      heading.Location=new Point(45,y);body.Controls.Add(heading);
      y+=Math.Max(17,heading.GetPreferredSize(new Size(width-40,0)).Height)+2;
      for(int stat=0;stat<6;stat++){
       int column=stat%3,cellWidth=(width-40)/3;
       var cell=new Label{Text=IVNames[stat]+" "+values[stat+6],ForeColor=muted,TextAlign=ContentAlignment.MiddleLeft};
       cell.SetBounds(45+cellWidth*column,y+18*(stat/3),cellWidth,18);body.Controls.Add(cell);
      }
      y+=41;
      if(formLevels.ContainsKey(formId)){
       var details=button(body,formNames[formId]+UI.T(" · 特性与升级招式 ›"," · Abilities and moves ›"),6,y,width,()=>go("F",formId));
       details.Name="FormLevels"+formId;details.ForeColor=link;y+=31;
      }
      if(uniqueMachineForms.Contains(formId)){
       var variantTM=button(body,formNames[formId]+UI.T(" · 招式学习器 ›"," · TM / HM ›"),6,y,width,()=>go("L",formId));
       variantTM.Name="FormMachines"+formId;variantTM.ForeColor=link;y+=31;
      }
     }
     var skills=p[6].Split(',');
     for(int i=0;i<skills.Length;i++)if(skills[i]!="")
      jump("A",int.Parse(skills[i]),i==2?UI.T("隐藏特性   ","Hidden   "):UI.T("特性   ","Ability   "));
     int parent=int.Parse(p[3]);
     if(jumpToEvolution)scrollTo=y;
     row(UI.T("进化路线","Evolution"),gold);
     if(parent>0){
      jump("P",parent,UI.T("进化前   ","From   "));
      string previous;
      if(book.text.TryGetValue("E"+id,out previous))row(previous,muted);
     }
     int branches=0;
     foreach(var entry in book.pokemon)if(entry.Value[3]==p[1]){
      branches++;
      jump("P",entry.Key,UI.T("进化为   ","To   "));
      string condition;if(book.text.TryGetValue("E"+entry.Key,out condition))row(condition,muted);
     }
     if(branches==0)row(parent>0?UI.T("已是最终进化","Fully evolved"):UI.T("本作无进化路线","No evolution in this game"),muted);
     drawLevels(p[5]);
     if(levelScroll>=0)scrollTo=levelScroll;
    }else{
     if(k=="M"){
      string[] move=info[id-1].Split();int type=Array.IndexOf(types,move[0]);
      row((type>=0?typeNames[type]:move[0])+"   PP "+move[2]+"   "+UI.T("威力 ","Pow ")+move[1]+"   "+UI.T("命中 ","Acc ")+(move[3]=="0"?"—":move[3]),link);
     }
     if(!UI.English&&generation<7)row("第七世代中文说明",muted);
     row(book.text[k+id],Color.White);
     if(!UI.English&&generation<7){
      row("早期版本英文说明",gold);
      row(book.english[k+id],muted);
     }
     var matches=new List<int>();
     foreach(var pair in book.pokemon){
      string key=id.ToString();
      if(k=="A"?Array.IndexOf(pair.Value[6].Split(','),key)>=0:
       Array.Exists(pair.Value[5].Split(','),part=>part.EndsWith(":"+key,StringComparison.Ordinal)))matches.Add(pair.Key);
     }
     foreach(var variant in formLevels){
      var data=formStats[variant.Key];
      if(k=="A"?data[4]==id||data[5]==id||formHidden[variant.Key]==id:
       Array.Exists(variant.Value.Split(','),part=>part.EndsWith(":"+id,StringComparison.Ordinal)))matches.Add(variant.Key);
     }
     if(k=="M")foreach(var machine in machineList){
      if(machine.move!=id)continue;
      row(machine.code+"   "+UI.T("可学宝可梦","Compatible Pokémon")+"   "+machine.learners.Length,gold);
      var learners=new ListBox{Name="Learners"+machine.code,IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=link,BackColor=normal};
      learners.SetBounds(6,y,width,Math.Min(100,machine.learners.Length*learners.ItemHeight+3));
      var keysByDex=new List<int>(machine.learners);
      keysByDex.Sort((a,b)=>(uniqueMachineForms.Contains(a)?a:a*32).CompareTo(uniqueMachineForms.Contains(b)?b:b*32));
      foreach(int key in keysByDex)learners.Items.Add((uniqueMachineForms.Contains(key)?key/32:key).ToString("000")+"   "+MachineSpecies(key));
      learners.MouseClick+=(o,e)=>{
       int idx=learners.IndexFromPoint(e.Location);
       if(idx>=0){
        int key=keysByDex[idx];
        go(uniqueMachineForms.Contains(key)?"L":"P",key);
       }
      };
      body.Controls.Add(learners);y+=learners.Height+5;
     }
     if(matches.Count>0){
      row((k=="A"?UI.T("拥有此特性","With this ability"):UI.T("升级习得","Learn by level"))+"   "+matches.Count,gold);
      var list=new ListBox{IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=link,BackColor=normal};
      list.SetBounds(6,y,width,Math.Min(100,matches.Count*list.ItemHeight+3));
      list.Name="DexMatches";
      matches.Sort((a,b)=>(formLevels.ContainsKey(a)?a:a*32).CompareTo(formLevels.ContainsKey(b)?b:b*32));
      foreach(int index in matches){
       int dex=formLevels.ContainsKey(index)?index/32:index;
       list.Items.Add(dex.ToString("000")+"   "+name("P",dex)+(dex==index?"":" · "+formNames[index]));
      }
      list.MouseClick+=(o,e)=>{int idx=list.IndexFromPoint(e.Location);if(idx>=0)go(formLevels.ContainsKey(matches[idx])?"F":"P",matches[idx]);};
      body.Controls.Add(list);
     }
    }
    body.ResumeLayout();
    if(scrollTo>=0)body.AutoScrollPosition=new Point(0,scrollTo);
   };
   if(hoenn||kanto)refreshTrainerView=()=>{
    if((kind=="R"&&selected>0)||(hideUnbeaten&&kind=="T")){
     int pos=-body.AutoScrollPosition.Y;
     render(kind,selected);
     body.AutoScrollPosition=new Point(0,pos);
    }
   };
   render(kind,selected);
   jumpToEvolution=false;
   jumpToLevels=false;
  }
 }
}
