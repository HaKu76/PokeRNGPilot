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
   internal int layout,trainer;
   internal string region="",regionTitle="";
   internal string title,original;
   internal string search;
   internal readonly List<string[]> entries=new List<string[]>();
  }
  readonly List<RoutePage> routes=new List<RoutePage>();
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
      route=new RoutePage{layout=int.Parse(a[1]),original=a[2],title=UI.English||a[3]==""?a[2]:a[3],search=a[2]+" "+a[3]};
      if(a.Length>=6&&a[4]!=""){
       route.region=a[4];route.regionTitle=UI.English||a[5]==""?a[4]:a[5];
       route.search+=" "+a[4]+" "+a[5];
      }
      routes.Add(route);
     }else if(a[0]=="D"){
      string group=UI.English||a[7]==""?a[1]:a[7];
      if(route==null||route.title!=group){
       route=new RoutePage{title=group,search=a[1]+" "+group};routes.Add(route);
      }
      route.entries.Add(a);route.search+=" "+a[2]+" "+a[3]+" "+a[4]+" "+a[8];
     }else if(route!=null){
      route.entries.Add(a);
      if(a[0]=="W")route.search+=" "+species[int.Parse(a[3])-1];
      else route.search+=" "+a[2]+" "+a[6]+" "+a[3].Replace('-',' ');
     }
    }
   }
  }
  string EncounterName(string key){
   switch(key){
    case "Shaking Spots":return UI.T("摇动草丛","Shaking grass");
    case "Doubles Grass":return UI.T("深色草丛","Dark grass");
    case "Ext. Grass":return UI.T("外侧草丛","Exterior grass");
    case "Int. Grass":return UI.T("内侧草丛","Interior grass");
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
  sealed class TrainerTeam {
   internal string title,search;
   internal int page;
   internal readonly List<TrainerMember> party=new List<TrainerMember>();
  }
  sealed class TrainerMember {
   internal int dex,level;
   internal string name,item;
  }
  sealed class DexBook {
   internal readonly SortedDictionary<int,TrainerTeam> trainers=new SortedDictionary<int,TrainerTeam>();
   internal readonly Dictionary<int,string[]> pokemon=new Dictionary<int,string[]>();
   internal readonly Dictionary<string,string> text=new Dictionary<string,string>();
   internal readonly Dictionary<string,string> english=new Dictionary<string,string>();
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
   internal readonly Dictionary<int,List<int>> parents=new Dictionary<int,List<int>>();
   internal readonly Dictionary<int,List<int>> children=new Dictionary<int,List<int>>();
   internal void Link(int source,int target){
    if(!children.ContainsKey(source))children[source]=new List<int>();
    if(!parents.ContainsKey(target))parents[target]=new List<int>();
    if(children[source].Contains(target))return;
    children[source].Add(target);parents[target].Add(source);
   }
   internal DexBook(int version,string[] stats){
    for(int i=0;i<stats.Length;i++)if(stats[i]!="0")slot[int.Parse(stats[i].Split()[0])]=i+1;
    using(var stream=File.OpenRead(Asset("dex"+version+".gz")))
    using(var zip=new GZipStream(stream,CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string row;
     while((row=reader.ReadLine())!=null){
      var fields=row.Split('\t');
      if(fields[0]=="P")pokemon.Add(int.Parse(fields[1]),fields);
      else{
       string key=fields[0]+fields[1],value=fields[UI.English||fields[2]==""?3:2];
       if(fields[0]!="E")english[key]=fields[3];
       if(text.ContainsKey(key))text[key]+=" / "+value;
       else text.Add(key,value);
      }
     }
    }
    foreach(var entry in pokemon){
     int source=int.Parse(entry.Value[3]);
     if(source>0)Link(source,entry.Key);
    }
   }
  }
  DexBook book;
  bool customStats;
  static string LogKey(string name){
   return new string(Array.FindAll(name.ToCharArray(),char.IsLetterOrDigit)).ToUpperInvariant();
  }
  Dictionary<string,int> LogAbilities(){
   var index=new Dictionary<string,int>();
   int limit=generation==3?76:generation==4?123:164;
   foreach(string lang in new[]{"en","zh"}){
    var names=File.ReadAllLines(Resource(@"assets\gen3\abilities_"+lang+".txt"));
    for(int i=0;i<limit;i++){
     string key=LogKey(names[i]);
     if(key.Length>0)index[key]=i+1;
    }
   }
   return index;
  }
  void ReadLogTraits(string[] fields,int id,string[] meta,string[] dex,Dictionary<string,int> abilityIds){
   var pair=fields[2].Split('/');
   if(pair.Length>2)throw new InvalidDataException(UI.T("属性格式错误 ","Invalid types ")+id);
   for(int i=0;i<2;i++){
    string value=pair[Math.Min(i,pair.Length-1)].Trim().ToUpperInvariant();
    int type=Array.IndexOf(types,value);
    if(type<0||type>16)throw new InvalidDataException(UI.T("无法识别属性 ","Unknown type ")+id+"  "+value);
    meta[2+i]=type.ToString();
   }
   if(fields.Length==9)return;
   var slots=new string[]{"","",""};
   for(int i=0;i<(generation==5?3:2)&&9+i<fields.Length;i++){
    string key=LogKey(fields[9+i]);
    if(key.Length==0||key=="NONE")continue;
    int skill;
    if(!abilityIds.TryGetValue(key,out skill))
     throw new InvalidDataException(UI.T("无法识别特性 ","Unknown ability ")+id+"  "+fields[9+i]);
    slots[i]=skill.ToString();
   }
   if(slots[0]=="")throw new InvalidDataException(UI.T("缺少第一特性 ","Missing first ability ")+id);
   meta[4]=slots[0];meta[5]=slots[1]==""?slots[0]:slots[1];
   dex[6]=String.Join(",",slots);
  }
  static string SpeciesKey(string name){
   return LogKey(name.Replace("♀","F").Replace("♂","M"));
  }
  void ReadLogTrainers(string file,DexBook next,Dictionary<string,int> names){
   bool reading=false;
   foreach(string raw in File.ReadLines(file)){
    string line=raw.Trim().Replace("Pokémon","Pokemon");
    if(line.StartsWith("--")){reading=line=="--Trainers Pokemon--";continue;}
    if(!reading)continue;
    if(line==""||line.StartsWith("Randomization of ")){reading=false;continue;}
    int start=line.IndexOf('('),end=line.LastIndexOf(')'),id;
    int split=end<0?-1:line.IndexOf(" - ",end,StringComparison.Ordinal);
    if(!line.StartsWith("#")||start<2||end<=start||split<0||
       !int.TryParse(line.Substring(1,start-1),out id)||id<1||next.trainers.ContainsKey(id))
     throw new InvalidDataException(UI.T("训练家记录错误 ","Invalid trainer ")+line);
    string full=line.Substring(start+1,end-start-1);
    int rename=full.IndexOf("=>",StringComparison.Ordinal);
    string title="#"+id+"   "+(rename<0?full:full.Substring(rename+2)).Trim();
    var team=new TrainerTeam{title=title,search=title+" "+full};
    foreach(string entry in line.Substring(split+3).Split(',')){
     int lv=entry.LastIndexOf(" Lv",StringComparison.OrdinalIgnoreCase),level;
     if(lv<1||!int.TryParse(entry.Substring(lv+3).TrimStart(' ','.'),out level)||level<1||level>100||team.party.Count>=6)
      throw new InvalidDataException(UI.T("训练家队伍格式错误 ","Invalid trainer party ")+entry);
     var parts=entry.Substring(0,lv).Split('@');
     string name=parts[0].Trim(),item=parts.Length>1?parts[1].Trim():"";
     int dex;names.TryGetValue(SpeciesKey(name),out dex);
     team.party.Add(new TrainerMember{dex=dex,name=name,item=item,level=level});
     team.search+=" "+name+" "+item+(dex>0?" "+species[dex-1]:"");
    }
    next.trainers.Add(id,team);
   }
  }
  static void ReadEvolutions(string file,DexBook next,Dictionary<string,int> names){
   bool reading=false,started=false;
   int nidoran=0;
   Func<string,int> resolve=name=>{
    string key=SpeciesKey(name);
    if(key=="NIDORAN")key+=nidoran++%2==0?"F":"M";
    int id;
    if(!names.TryGetValue(key,out id)||id<=0)throw new InvalidDataException(UI.T("进化表无法识别宝可梦 ","Unknown evolution species ")+name.Trim());
    return id;
   };
   foreach(string raw in File.ReadLines(file)){
    string line=raw.Trim();
    if(line=="--Randomized Evolutions--"){reading=true;continue;}
    if(!reading)continue;
    if(line.StartsWith("--")||line.StartsWith("Randomization of "))break;
    if(line.Length==0){if(started)break;continue;}
    int arrow=line.IndexOf("->",StringComparison.Ordinal);
    if(arrow<1)throw new InvalidDataException(UI.T("进化表格式错误 ","Invalid evolution row ")+line);
    int source=resolve(line.Substring(0,arrow));
    if(!started){
     next.parents.Clear();next.children.Clear();
     foreach(int id in next.pokemon.Keys)next.text.Remove("E"+id);
     started=true;
    }
    var destinations=line.Substring(arrow+2).Replace(" and ",",").Split(',');
    foreach(string part in destinations){
     if(part.Trim().Length==0)continue;
     int target;
     if(names.TryGetValue(SpeciesKey(part),out target)&&target>0)next.Link(source,target);
     else{
      string normalized=part.Replace(". ",".");
      foreach(string token in normalized.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries))
       next.Link(source,resolve(token));
     }
    }
   }
   if(reading&&!started)throw new InvalidDataException(UI.T("进化表为空","Empty evolution table"));
  }
  void ReadLogMoves(string file,DexBook next,string[] details){
   var names=File.ReadAllLines(Resource(@"assets\gen3\moves_en.txt"));
   var lookup=new Dictionary<string,int>();
   for(int i=1;i<=details.Length;i++)lookup[LogKey(names[i])]=i;
   var custom=new HashSet<int>();
   bool reading=false,header=false;
   foreach(string raw in File.ReadLines(file)){
    string line=raw.Trim();
    if(line.StartsWith("--")){reading=header=line=="--Move Data--";continue;}
    if(!reading)continue;
    if(line.Length==0||line.StartsWith("Randomization of ")){reading=false;continue;}
    var fields=line.Split('|');
    int id;
    if(!int.TryParse(fields[0],out id)){
     if(header){header=false;continue;}
     throw new InvalidDataException(UI.T("招式行格式错误","Invalid move row"));
    }
    header=false;
    if(fields.Length<6||id<1||id>details.Length||!custom.Add(id))
     throw new InvalidDataException(UI.T("招式编号错误或重复 ","Invalid or duplicate move ")+id);
    string type=fields[2].Trim().ToUpperInvariant();
    if(type=="???")type="UNKNOWN";
    if(Array.IndexOf(types,type)<0)throw new InvalidDataException(UI.T("未知招式属性 ","Unknown move type ")+type);
    var values=details[id-1].Split();
    values[0]=type;
    for(int i=3;i<=5;i++){
     string token=fields[i].Trim();
     if(token==""||token=="-")continue;
     byte value;
     if(!byte.TryParse(token,out value))throw new InvalidDataException(UI.T("招式数值错误 ","Invalid move data ")+id);
     values[i==3?1:i==4?3:2]=value.ToString();
    }
    details[id-1]=String.Join(" ",values);
    lookup[LogKey(fields[1])]=id;
   }
   var sets=new Dictionary<int,List<string>>();
   int current=0;
   reading=false;
   foreach(string raw in File.ReadLines(file)){
    string line=raw.Trim().Replace("Pokémon","Pokemon");
    if(line.StartsWith("--")){reading=line=="--Pokemon Movesets--";current=0;continue;}
    if(!reading)continue;
    if(line.Contains("->")&&char.IsDigit(line[0])){
     if(!int.TryParse(line.Split(' ')[0],out current)||!next.pokemon.ContainsKey(current)||sets.ContainsKey(current))
      throw new InvalidDataException(UI.T("升级招式编号错误 ","Invalid learnset ")+line);
     sets.Add(current,new List<string>());
     continue;
    }
    if(line.StartsWith("Egg Moves:")){current=0;continue;}
    if(current==0)continue;
    int colon=line.IndexOf(':'),level=0,moveId;
    if(colon<0)continue;
    string label=line.Substring(0,colon).Trim();
    if(label.StartsWith("Level ")){
     if(!int.TryParse(label.Substring(6),out level)||level<1||level>100)
      throw new InvalidDataException(UI.T("学习等级错误 ","Invalid move level ")+label);
    }else if(label!="Learned upon evolution")continue;
    if(!lookup.TryGetValue(LogKey(line.Substring(colon+1)),out moveId))
     throw new InvalidDataException(UI.T("无法识别招式 ","Unknown move ")+line);
    sets[current].Add(level+":"+moveId);
   }
   foreach(var set in sets){
    if(set.Value.Count==0)throw new InvalidDataException(UI.T("缺少升级招式 ","Missing learnset ")+set.Key);
    next.pokemon[set.Key][5]=String.Join(",",set.Value);
   }
  }
  static readonly int[] landRates={20,20,10,10,10,10,5,5,4,4,1,1},waterRates={60,30,5,4,1};
  string LogArea(string area,string method,int number){
   int preferred=0;
   if(dexVersion==8||dexVersion==9){
    int shift=dexVersion==9?4:0;
    if(area=="Lake Verity"&&method=="Walking")preferred=341+shift;
    if(area=="Route 204"&&method=="Walking")preferred=379+shift;
    if(area=="Route 204"&&method=="Old Rod")preferred=382+shift;
    if(area=="Route 218"&&method=="Walking")preferred=-1;
   }else if(dexVersion==10&&method=="Walking"){
    if(area=="Ruins of Alph")preferred=68;
    if(area=="Dark Cave")preferred=365;
   }else if(dexVersion==11){
    if(area=="Wellspring Cave"&&method=="Walking")preferred=181;
    if(area=="Wellspring Cave"&&method=="Shaking Spots")preferred=182;
    if(area.StartsWith("Pinwheel",StringComparison.OrdinalIgnoreCase)&&number>=18&&number<=23)
     return number<21?"Pinwheel Exterior":"Pinwheel Interior";
   }
   // Keep non-preferred sets separately discoverable without mixing their probabilities.
   return preferred!=0&&number!=preferred?area+"  #"+number:area;
  }
  List<RoutePage> ReadWildSets(string file,Dictionary<string,int> names){
   var result=new List<RoutePage>();
   bool reading=false;
   string title=null,season="";
   int setNumber=0,towerFloor=0;
   var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   var slots=new List<int[]>();
   Action flush=()=>{
    if(title==null)return;
    if(slots.Count==0)throw new InvalidDataException(UI.T("遇敌表为空 ","Empty encounter table ")+title);
    string area=title,method="";
    foreach(string key in new[]{"Grass/Cave","Doubles Grass","Shaking Grass","Shaking Spots","Ext. Grass","Int. Grass","Grass","Surfing","Surf","Rock Smash","Fishing","Old Rod","Good Rod","Super Rod","Headbutt","Bug Catching"}){
     int at=title.LastIndexOf(" "+key,StringComparison.OrdinalIgnoreCase);
     if(at<0)continue;
     area=title.Substring(0,at).Trim();method=title.Substring(at+1).Trim();
     if(method=="Grass/Cave")method="Walking";
     if(method=="Rock Smash")method="RockSmash";
     break;
    }
    area=LogArea(area,method,setNumber);
    if(dexVersion==10&&area=="Sprout Tower")area+=" "+(++towerFloor)+"F";
    if(dexVersion==14&&method=="Walking"&&(setNumber==142||setNumber==148))
     method=setNumber==142?"Ext. Grass":"Int. Grass";
    if(season!="")area+=" · "+season;
    if(!used.Add(area+"|"+method))area+="  #"+setNumber;
    var page=new RoutePage{layout=-1,original=area,title=area,search=area+" "+title+" #"+setNumber};
    Action<int,string,int[]> group=(start,label,weights)=>{
     var sums=new Dictionary<int,int[]>();
     int count=weights==null?slots.Count:weights.Length;
     for(int i=0;i<count;i++){
      var slot=slots[start+i];int id=slot[0];
      int[] value;
      if(!sums.TryGetValue(id,out value))sums[id]=value=new[]{101,0,0};
      value[0]=Math.Min(value[0],slot[1]);value[1]=Math.Max(value[1],slot[2]);
      if(weights!=null)value[2]+=weights[i];
     }
     page.search+=" "+EncounterName(label);
     foreach(var pair in sums){
      var v=pair.Value;
      page.entries.Add(new[]{"W","",label,pair.Key.ToString(),v[0].ToString(),v[1].ToString(),weights==null?"":v[2].ToString()});
      page.search+=" "+species[pair.Key-1];
     }
    };
    if(generation==3&&method=="Fishing"&&slots.Count==10){
     group(0,"Old Rod",new[]{70,30});group(2,"Good Rod",new[]{60,20,20});group(5,"Super Rod",new[]{40,40,15,4,1});
    }else if(method=="Headbutt"&&slots.Count==12){
     var rates=new[]{50,15,15,10,5,5};
     group(0,UI.T("头锤（常见）","Headbutt (C)"),rates);group(6,UI.T("头锤（稀有）","Headbutt (R)"),rates);
    }else{
     int[] rates=null;
     if(slots.Count==12&&(method.Contains("Grass")||method=="Walking"||method=="Shaking Spots"||method.Contains("Cave")))rates=landRates;
     if(slots.Count==5&&(method.Contains("Surf")||method=="RockSmash"||method=="Old Rod"))rates=waterRates;
     if(slots.Count==5&&(method=="Good Rod"||method=="Super Rod"||generation==5&&method.Contains("Fishing")))rates=new[]{40,40,15,4,1};
     if(gameGroup=="IPK"||gameGroup=="IPG"){
      if(slots.Count==5&&method.EndsWith(" Rod"))rates=new[]{40,30,15,10,5};
      if(slots.Count==2&&method=="RockSmash")rates=new[]{80,20};
      if(slots.Count==6&&method=="Headbutt")rates=new[]{50,15,15,10,5,5};
     }
     if(slots.Count==10&&method.Contains("Bug Catching"))rates=new[]{20,20,10,10,10,10,5,5,5,5};
     group(0,method==""?title:method,rates);
    }
    result.Add(page);slots.Clear();title=null;
   };
   foreach(string raw in File.ReadLines(file)){
    string line=raw.Trim().Replace("Pokémon","Pokemon");
    if(line=="--Wild Pokemon--"){reading=true;continue;}
    if(!reading)continue;
    if(line.StartsWith("--")||line.StartsWith("Randomization of "))break;
    if(line.StartsWith("Set #")){
     flush();
     int start=line.IndexOf(" - ",StringComparison.Ordinal),end;
     if(start<6||!int.TryParse(line.Substring(5,start-5),out setNumber))throw new InvalidDataException(line);
     title=line.Substring(start+3).Trim();season="";
     if(generation==5){
      var match=System.Text.RegularExpressions.Regex.Match(title,@"(?i)\b(Spring|Summer|Autumn|Fall|Winter)\b");
      if(match.Success){
       string token=match.Value.ToLowerInvariant();
       int index=token=="spring"?0:token=="summer"?1:token=="winter"?3:2;
       season=UI.T("春季|夏季|秋季|冬季","Spring|Summer|Autumn|Winter").Split('|')[index];
       title=title.Remove(match.Index,match.Length).Replace("()","").Replace("[]","").Replace("  "," ").Trim(' ','-');
      }
     }
     end=title.LastIndexOf(" (",StringComparison.Ordinal);
     if(end>0&&title.EndsWith(")")&&System.Text.RegularExpressions.Regex.IsMatch(title.Substring(end),@"(?i)rate|^\(\d+%?\)$"))
      title=title.Substring(0,end).Trim();
    }else if(line!=""){
     var match=System.Text.RegularExpressions.Regex.Match(line,@"^(.+?)\s+Lvs?\.?\s*(\d+)(?:-(\d+))?(?:\s|$)");
     int id,low,high;
     if(title==null||!match.Success||!names.TryGetValue(SpeciesKey(match.Groups[1].Value),out id)||id<=0||
        !int.TryParse(match.Groups[2].Value,out low)||!int.TryParse(match.Groups[3].Success?match.Groups[3].Value:match.Groups[2].Value,out high)||low<1||high>100||low>high)
      throw new InvalidDataException(UI.T("遇敌记录错误 ","Invalid encounter ")+line);
     slots.Add(new[]{id,low,high});
    }
   }
   flush();return result;
  }
  void LoadBaseStats(string file){
   var wildPages=new List<RoutePage>();
   var defaults=File.ReadAllLines(Asset("species"+(ds?generation.ToString():"")+".txt"));
   var next=new DexBook(dexVersion,defaults);
   var details=File.ReadAllLines(Asset("moves"+(ds?generation.ToString():"")+".txt"));
   if(file!=null){
    var found=new HashSet<int>();
    var abilityIds=LogAbilities();
    var names=new Dictionary<string,int>();
    bool reading=false,header=false;
    foreach(string raw in File.ReadLines(file)){
     string line=raw.Trim().Replace("Pokémon","Pokemon");
     if(line.StartsWith("Randomization of ",StringComparison.OrdinalIgnoreCase)){
      reading=false;
      int end=line.IndexOf(" completed",StringComparison.OrdinalIgnoreCase);
      if(end>17){
       string game=line.Substring(17,end-17).Replace("Pokemon ","").Replace(" Version","").Replace(" ","");
       if(!String.Equals(game,Library.EnglishGameName(gameGroup).Replace(" ",""),StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException(UI.T("日志与当前游戏版本不符","Log belongs to a different game"));
      }
     }
     if(line=="--Pokemon Base Stats & Types--"){reading=true;header=true;continue;}
     if(!reading)continue;
     if(line.StartsWith("--")||(line.Length==0&&found.Count>0)){reading=false;continue;}
     string[] fields=line.Split('|');
     int id;
     if(!int.TryParse(fields[0],out id)){
      if(header){if(line.Length!=0)header=false;continue;}
      throw new InvalidDataException(UI.T("种族值记录格式错误","Malformed base stat row"));
     }
     header=false;
     if(fields.Length<9||!next.pokemon.ContainsKey(id)||!found.Add(id))
      throw new InvalidDataException(UI.T("图鉴编号不匹配或重复 ","Unexpected or duplicate species ")+id);
     int total=0;
     var values=new int[6];
     for(int i=0;i<6;i++){
      if(!int.TryParse(fields[3+i],out values[i])||values[i]<1||values[i]>255)
       throw new InvalidDataException(UI.T("种族值超出范围 ","Invalid base stat for ")+id);
      total+=values[i];
     }
     string key=SpeciesKey(fields[1]);
     if(key=="NIDORAN"&&(id==29||id==32))key+=id==29?"F":"M";
     names[key]=names.ContainsKey(key)?0:id;
     next.pokemon[id][4]=String.Join(" ",values);
     int slot=next.slot[id]-1;
     var meta=defaults[slot].Split();meta[1]=total.ToString();
     ReadLogTraits(fields,id,meta,next.pokemon[id],abilityIds);
     defaults[slot]=String.Join(" ",meta);
    }
    if(found.Count!=next.pokemon.Count)
     throw new InvalidDataException(UI.T("种族值资料不完整 ","Incomplete base stats ")+found.Count+" / "+next.pokemon.Count);
    wildPages=ReadWildSets(file,names);
    ReadLogTrainers(file,next,names);
    ReadEvolutions(file,next,names);
    ReadLogMoves(file,next,details);
   }
   routes.Clear();ReadRoutes();
   if(wildPages.Count>0){
    foreach(var route in routes){
     route.entries.RemoveAll(e=>e[0]=="W");
     if(route.original!=null){
      route.search=route.title+" "+route.original+" "+route.region+" "+route.regionTitle;
      foreach(var item in route.entries)if(item[0]=="T")route.search+=" "+item[2]+" "+item[6]+" "+item[3].Replace('-',' ');
     }
    }
    foreach(var page in wildPages){
     var target=routes.Find(route=>route.original!=null&&LogKey(route.original)==LogKey(page.original));
     if(target==null)routes.Add(page);
     else{target.entries.AddRange(page.entries);target.search+=" "+page.search;}
    }
   }
   foreach(var pair in next.trainers){
    var team=pair.Value;
    routes.Add(new RoutePage{trainer=pair.Key,layout=-1,title=team.title,search=team.search});
    team.page=routes.Count;
   }
   Array.Copy(details,info,info.Length);headerDex=-1;
   Array.Copy(defaults,stats,stats.Length);book=next;customStats=file!=null;
   encounterStats=new[]{new EncounterStats(),new EncounterStats()};
   foreach(string entry in orderedLog){
    var parts=entry.Split('\t');long[] mon;
    if(Numbers(parts[1].Split(' '),out mon))TrackCounts(mon,parts[0]=="1");
   }
   if(dexPanel!=null)dexPanel.Dispose();
   if(optionsPanel!=null)optionsPanel.Dispose();
   Invalidate();
  }
  void ImportBaseStats(){
   using(var picker=new OpenFileDialog{Filter="Randomizer log|*.log;*.txt|All files|*.*",RestoreDirectory=true}){
    if(picker.ShowDialog(this)!=DialogResult.OK)return;
    try{
     LoadBaseStats(picker.FileName);
     MessageBox.Show(this,UI.T("本次会话已载入随机化资料，共 ","Loaded randomized data for this session. Species ")+book.pokemon.Count);
    }catch(Exception ex){
     if(!(ex is IOException||ex is InvalidDataException||ex is UnauthorizedAccessException))throw;
     MessageBox.Show(this,ex.Message);
    }
   }
  }
  int headerDex,headerLevel,upcoming;
  string learnedHeader,levelHint;
  bool jumpToLevels;
  void LearnHeader(int dex,int level){
   if(headerDex==dex&&headerLevel==level)return;
   if(book==null)book=new DexBook(dexVersion,stats);
   headerDex=dex;headerLevel=level;upcoming=0;
   var levels=new List<string>();
   int reached=0;
   string[] row;
   if(book.pokemon.TryGetValue(dex,out row)){
    foreach(var pair in row[5].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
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
  Panel dexPanel;
  void OpenDex(string kind,int selected){
   if(dexPanel!=null)return;
   ReadRoutes();
   if(book==null)book=new DexBook(dexVersion,stats);
   if(selected<1||(kind=="R"?selected>routes.Count:kind=="P"?!book.pokemon.ContainsKey(selected):!book.text.ContainsKey(kind+selected)))selected=0;
   bool showRanks=false;
   var host=dexPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor,ForeColor=Color.White};
   var pixel=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);host.Font=pixel;
   host.Disposed+=(o,e)=>{pixel.Dispose();dexPanel=null;};
   Controls.Add(host);host.BringToFront();
   var active=Color.FromArgb(63,66,78);
   var normal=Color.FromArgb(36,36,40);
   var gold=Color.FromArgb(255,217,96);
   var muted=Color.FromArgb(186,192,203);
   var link=Color.FromArgb(147,209,253);
   var backStack=new Stack<Action>();
   var body=new Panel{AutoScroll=true,Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom};
   body.SetBounds(0,32,host.Width,host.Height-32);host.Controls.Add(body);
   Action back=()=>{if(backStack.Count==0)host.Dispose();else backStack.Pop()();};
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
    backStack.Push(()=>{render(prev,old);body.AutoScrollPosition=new Point(0,pos);});
    render(k,id);
   };
   Func<string,int,string> name=(k,i)=>k=="R"?routes[i-1].title:k=="P"?species[i-1]:k=="A"?abilities[i-1]:moves[i];
   var query=new Dictionary<string,string>{{"P",""},{"M",""},{"A",""},{"R",""}};
   var keys=routes.Count==0?new[]{"P","M","A"}:new[]{"P","M","A","R"};
   var titles=new[]{UI.T("宝可梦","Pokémon"),UI.T("招式","Moves"),UI.T("特性","Abilities"),generation==3?UI.T("道路","Routes"):UI.T("训练家","Trainers")};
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
    foreach(var tab in tabs){tab.Value.BackColor=tab.Key==k?active:normal;tab.Value.ForeColor=tab.Key==k?gold:Color.White;}
    int width=body.Width-26;
    if(id==0){
     var field=new TextBox{BorderStyle=BorderStyle.FixedSingle,BackColor=normal,ForeColor=Color.White,Text=query[k]};
     bool routeList=k=="R";
     int left=routeList?104:98;
     field.SetBounds(left,3,body.Width-left-7,24);field.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
     var hint=new Label{Text=UI.T("名称或编号","Name or ID"),ForeColor=muted};
     hint.SetBounds(7,6,90,20);
     var list=new ListBox{BorderStyle=BorderStyle.None,IntegralHeight=false,BackColor=normal,ForeColor=Color.White,
      Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom};
     list.SetBounds(6,29,body.Width-12,body.Height-35);
     body.Controls.AddRange(new Control[]{field,hint,list});
     if(routeList){
      hint.Hide();
      button(body,UI.T("遇敌查询","Encounters"),6,0,90,()=>FindWild(FindForm(),gameGroup));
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
        if(route.search.IndexOf(needle,StringComparison.OrdinalIgnoreCase)<0)continue;
        text=route.title;
        if(currentRoute==i){
         ids.Insert(0,i);list.Items.Insert(0,UI.T("当前位置  ","Here  ")+text);continue;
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
     if(index<1||(target=="R"?index>routes.Count:target=="P"?!book.pokemon.ContainsKey(index):!book.text.ContainsKey(target+index)))return;
     var b=button(body,prefix+name(target,index)+"   ›",6,y,width,()=>go(target,index));
     b.TextAlign=ContentAlignment.MiddleLeft;b.ForeColor=link;y+=30;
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
     if(route.trainer!=0){
      var team=book.trainers[route.trainer];
      int min=100,max=0,total=0;
      foreach(var member in team.party){
       min=Math.Min(min,member.level);max=Math.Max(max,member.level);total+=member.level;
      }
      row("Lv."+min+"–"+max+UI.T("    平均等级 ","    Average ")+((double)total/team.party.Count).ToString("0.#"),gold);
      foreach(var member in team.party){
       string prefix="Lv."+member.level+"   ";
       if(member.dex>0)jump("P",member.dex,prefix);else row(prefix+member.name,Color.White);
       if(member.item!="")row("     @ "+member.item,muted);
      }
     }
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
     bool trainers=false;
     foreach(var a in route.entries){
      int trainerId;TrainerTeam roster;
      if((a[0]=="D"||a[0]=="T")&&int.TryParse(a[2],out trainerId)&&book.trainers.TryGetValue(trainerId,out roster)){
       if(a[0]=="T"&&a.Length>=9&&a[7]=="1"&&!CountTrainer(a))continue;
       string mark=a[0]=="T"&&trainerBits!=null&&CountTrainer(a)&&Defeated(a)?"✓ ":"";
       if(a[0]=="D"){
        row(a[3]+"   "+(UI.English||a[8]==""?a[4]:a[8]),muted);
        if(a[5]!=""||a[6]!="")row((a[6]==""?"":UI.T("徽章 ","Badge ")+a[6]+"   ")+(a[5]==""?"":"IV "+a[5]),muted);
       }else if(a[4]!="")row("("+a[4]+", "+a[5]+")",muted);
       jump("R",roster.page,mark);
      }else if(a[0]=="D"){
       row("#"+a[2]+"   "+a[3]+"   "+(UI.English||a[8]==""?a[4]:a[8]),link);
       if(a[5]!=""||a[6]!="")row((a[6]==""?"":UI.T("徽章 ","Badge ")+a[6]+"   ")+(a[5]==""?"":"IV "+a[5]),muted);
      }else if(a[0]=="T"){
       if(a.Length>=9&&a[7]=="1"&&!CountTrainer(a))continue;
       if(!trainers&&route.region=="")row(UI.T("训练家  ","Trainers  ")+TrainerProgress(route),gold);
       trainers=true;
       string result=trainerBits==null||!CountTrainer(a)?"":Defeated(a)?UI.T("已击败  ","Won  "):UI.T("未击败  ","Unbeaten  ");
       row(result+"#"+a[2]+"   "+(UI.English||a[6]==""?a[3].Replace('-',' '):a[6])+(a[4]==""?"":"    ("+a[4]+", "+a[5]+")"),link);
      }
     }
     string area="";
     foreach(var a in route.entries)if(a[0]=="W"){
      if(area!=a[2]){area=a[2];row(EncounterName(area),gold);}
      string rate=a[6].EndsWith(".0")?a[6].Substring(0,a[6].Length-2):a[6];
      jump("P",int.Parse(a[3]),"Lv."+a[4]+(a[4]==a[5]?"":"–"+a[5])+(rate==""?"   ":"   "+rate+"%   "));
     }
     if(route.trainer==0&&route.entries.Count==0)row(UI.T("暂无训练家或遇敌资料","No encounter data"),muted);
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
     var skills=p[6].Split(',');
     for(int i=0;i<skills.Length;i++)if(skills[i]!="")
      jump("A",int.Parse(skills[i]),i==2?UI.T("隐藏特性   ","Hidden   "):UI.T("特性   ","Ability   "));
     List<int> links;
     if(book.parents.TryGetValue(id,out links))foreach(int parent in links)jump("P",parent,UI.T("进化前   ","From   "));
     if(book.children.TryGetValue(id,out links))foreach(int child in links){
      jump("P",child,UI.T("进化为   ","To   "));
      string condition;if(book.text.TryGetValue("E"+child,out condition))row(condition,muted);
     }
     if(jumpToLevels)scrollTo=y;
     row(UI.T("升级招式","Level-up moves"),gold);
     foreach(string token in p[5].Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
      string[] v=token.Split(':');
      if(jumpToLevels&&upcoming>0&&int.Parse(v[0])==upcoming){
       scrollTo=y;
       row(UI.T("下次学习","Next level-up moves"),gold);
       jumpToLevels=false;
      }
      jump("M",int.Parse(v[1]),v[0]=="0"?UI.T("进化   ","Evo   "):"Lv."+v[0].PadLeft(2)+"   ");
     }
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
     if(matches.Count>0){
      row((k=="A"?UI.T("拥有此特性","With this ability"):UI.T("升级习得","Learn by level"))+"   "+matches.Count,gold);
      var list=new ListBox{IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=link,BackColor=normal};
      list.SetBounds(6,y,width,Math.Min(100,matches.Count*list.ItemHeight+3));
      foreach(int index in matches)list.Items.Add(index.ToString("000")+"   "+name("P",index));
      list.MouseClick+=(o,e)=>{int idx=list.IndexFromPoint(e.Location);if(idx>=0)go("P",matches[idx]);};
      body.Controls.Add(list);
     }
    }
    body.ResumeLayout();
    if(scrollTo>=0)body.AutoScrollPosition=new Point(0,scrollTo);
   };
   render(kind,selected);
   jumpToLevels=false;
  }
 }
}
