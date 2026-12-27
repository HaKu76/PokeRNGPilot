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
  sealed class RouteSelector:ComboBox {
   // The native flat combo omits its selection when the panel is printed
   // to a bitmap. Keep the native popup, keyboard and focus handling.
   protected override void WndProc(ref Message m){
    base.WndProc(ref m);
    if((m.Msg!=0x317&&m.Msg!=0x318)||m.WParam==IntPtr.Zero||SelectedIndex<0||IsDisposed)return;
    using(var g=Graphics.FromHdc(m.WParam)){
     var rect=new Rectangle(3,2,Width-SystemInformation.VerticalScrollBarWidth-6,Height-4);
     using(var fill=new SolidBrush(BackColor))g.FillRectangle(fill,rect);
     TextRenderer.DrawText(g,GetItemText(SelectedItem),Font,rect,ForeColor,
      TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
    }
   }
  }
  sealed class RoutePage {
   internal int layout;
   internal int encounterMap=-1;
   internal string region="",regionTitle="";
   internal string title;
   internal string wildLocation,englishTitle;
   internal bool fieldPage;
   internal readonly List<int> references=new List<int>();
   internal List<string[]> localTeams;
   internal string search;
   internal List<KeyValuePair<string[],string>> encounterSearch;
   internal readonly List<string[]> entries=new List<string[]>();
  }
  readonly List<RoutePage> routes=new List<RoutePage>();
  readonly Dictionary<int,int> mapRoutes=new Dictionary<int,int>();
  // Keep the original encounter rows so both directions use the same conditions.
  Dictionary<int,List<KeyValuePair<int,string[]>>> encountersByDex;
  List<KeyValuePair<int,string[]>> EncountersFor(int dex){
   if(encountersByDex==null){
    encountersByDex=new Dictionary<int,List<KeyValuePair<int,string[]>>>();
    for(int i=0;i<routes.Count;i++)foreach(var entry in routes[i].entries){
     if(entry[0]!="W"||routes[i].fieldPage)continue;
     int speciesId=int.Parse(entry[3]);
     List<KeyValuePair<int,string[]>> matches;
     if(!encountersByDex.TryGetValue(speciesId,out matches))
      encountersByDex.Add(speciesId,matches=new List<KeyValuePair<int,string[]>>());
     matches.Add(new KeyValuePair<int,string[]>(i+1,entry));
    }
   }
   List<KeyValuePair<int,string[]>> found;
   return encountersByDex.TryGetValue(dex,out found)?found:null;
  }
  static bool MixedHorde(string[] entry){return entry.Length==9&&(entry[2]=="Horde"||entry[2].StartsWith("Horde\t"));}
  static string EncounterWeight(string[] entry){
   if(MixedHorde(entry))return "   "+entry[7]+"%   ×"+entry[8];
   string value=entry[6];
   if(value.EndsWith(".0"))value=value.Substring(0,value.Length-2);
   return value==""?"":"   "+value+"%";
  }
  string EncounterSummary(string[] entry){
   string restriction=EncounterRestriction(entry);
   return (restriction==""?"":restriction+"   ")+"Lv."+entry[4]+(entry[4]==entry[5]?"":"–"+entry[5])+
    EncounterWeight(entry);
  }
  // The route list is sorted for display. Persist a map number, never its list position.
  // Save in encounter order. A HashSet can reuse a removed legacy row's index.
  readonly System.Collections.Specialized.OrderedDictionary wildLog=new System.Collections.Specialized.OrderedDictionary();
  readonly Dictionary<int,SortedDictionary<int,WildSightings>> wildByMap=new Dictionary<int,SortedDictionary<int,WildSightings>>();
  int EncounterMap(RoutePage route){return GbaTracker?route.layout:route.encounterMap;}
  readonly HashSet<string> wildIdentities=new HashSet<string>();
  readonly Dictionary<int,Dictionary<string,SortedDictionary<int,WildSightings>>> wildByMethod=new Dictionary<int,Dictionary<string,SortedDictionary<int,WildSightings>>>();
  SortedDictionary<int,WildSightings> MethodSightings(int map,string method,bool create=false){
   Dictionary<string,SortedDictionary<int,WildSightings>> groups;
   if(!wildByMethod.TryGetValue(map,out groups)){
    if(!create)return null;
    wildByMethod[map]=groups=new Dictionary<string,SortedDictionary<int,WildSightings>>();
   }
   SortedDictionary<int,WildSightings> group;
   if(!groups.TryGetValue(method,out group)&&create)groups[method]=group=new SortedDictionary<int,WildSightings>();
   return group;
  }
  static void CountSighting(SortedDictionary<int,WildSightings> group,int dex,int level){
   WildSightings info;
   if(!group.TryGetValue(dex,out info))group[dex]=info=new WildSightings{order=group.Count};
   int index=info.levels.BinarySearch(level);
   if(index<0)info.levels.Insert(~index,level);
   info.count++;
  }
  void AddWild(int map,int dex,int level,uint pid,uint iv,bool fromFile){
   StoreWild(map,dex,level,pid,iv,fromFile,null);
  }
  void StoreWild(int map,int dex,int level,uint pid,uint iv,bool fromFile,string method){
   if(!HasRouteLocation||map<0||map>65535||dex<1||dex>species.Length||level<1||level>100||iv>0x3fffffff)return;
   string line="W\t"+gameGroup+"\t"+map+"\t"+dex+"\t"+level+"\t"+pid+"\t"+iv;
   // A legacy sighting may acquire a method later. Replace its bare row
   // without counting it twice, but retain distinct rods for the same PID/IVs.
   bool first=wildIdentities.Add(line),upgrade=false;
   if(!String.IsNullOrEmpty(method)&&GbaTracker&&method.Length<=64){
    method=method.Replace(" · 丑丑鱼钓点",FeebasSuffix);
    upgrade=wildLog.Contains(line);
    if(upgrade)wildLog.Remove(line);
    line+="\t"+method;
   }else{
    if(!first)return;
    method=null;
   }
   if(wildLog.Contains(line))return;
   wildLog.Add(line,null);
   SortedDictionary<int,WildSightings> group;
   if(!wildByMap.TryGetValue(map,out group))wildByMap[map]=group=new SortedDictionary<int,WildSightings>();
   if(!upgrade)CountSighting(group,dex,level);
   if(method!=null)CountSighting(MethodSightings(map,method,true),dex,level);
   previewRoute=0;
   if(!fromFile&&recordFile!=null&&!recordReadFailed){
    try{Directory.CreateDirectory(recordRoot);File.AppendAllText(recordFile,line+Environment.NewLine);}
    catch(IOException ex){logError=ex.Message;}catch(UnauthorizedAccessException ex){logError=ex.Message;}
   }
  }
  void ReadWild(string[] fields){
   int map,dex,level;uint pid,iv;
   if((fields.Length==7||fields.Length==8&&GbaTracker)&&fields[1]==gameGroup&&int.TryParse(fields[2],out map)&&int.TryParse(fields[3],out dex)&&
    int.TryParse(fields[4],out level)&&uint.TryParse(fields[5],out pid)&&uint.TryParse(fields[6],out iv))
    StoreWild(map,dex,level,pid,iv,true,fields.Length==8?fields[7]:null);
  }
  void TrackWild(long[] mon){
   if(mon==null||currentRoute<=0||recordFile==null||mon[3]<0)return;
   int dex=int.Parse(stats[mon[0]-1].Split()[0]);
   StoreWild(EncounterMap(routes[currentRoute-1]),dex,(int)mon[2],(uint)mon[1],(uint)mon[3],false,
    GbaTracker?WildRouteMethod(dex,(int)mon[2]):null);
  }
  string BattleRouteMethod(){
   if(!GbaTracker||!showRoute||rotation==0||catchState==null||opposingTrainer!=0||slots[6]==null||!StageView)return null;
   var foe=slots[6];
   return WildRouteMethod(int.Parse(stats[foe[0]-1].Split()[0]),(int)foe[2]);
  }
  string BattleRouteProgress(string method){
   return MethodProgress(routes[currentRoute-1],method);
  }
  string MethodProgress(RoutePage route,string method){
   var observed=MethodSightings(EncounterMap(route),method);
   var pool=new HashSet<int>();
   int seen=0;
   foreach(var entry in route.entries){
    int dex;
    if(entry.Length>=4&&entry[0]=="W"&&entry[2]==method&&int.TryParse(entry[3],out dex)&&pool.Add(dex)&&
       observed!=null&&observed.ContainsKey(dex))seen++;
   }
   return seen+"/"+pool.Count;
  }
  sealed class WildSightings{
   internal readonly List<int> levels=new List<int>();
   internal int count,order;
  }
  List<int> WildOrder(SortedDictionary<int,WildSightings> group){
   var keys=new List<int>(group.Keys);
   keys.Sort((a,b)=>{
    if(GbaTracker)return group[a].order.CompareTo(group[b].order);
    var x=group[a].levels;
    var y=group[b].levels;
    for(int i=0;i<Math.Min(x.Count,y.Count);i++)
     if(x[i]!=y[i])return x[i].CompareTo(y[i]);
    if(x.Count!=y.Count)return x.Count.CompareTo(y.Count);
    int byName=String.Compare(species[a-1],species[b-1],StringComparison.CurrentCulture);
    return byName!=0?byName:a.CompareTo(b);
   });
   return keys;
  }
  string WildProgress(RoutePage route,SortedDictionary<int,WildSightings> observed){
   var pool=new HashSet<int>();
   int seen=0;
   foreach(var entry in route.entries){
    int dex;
    if(entry[0]=="W"&&int.TryParse(entry[3],out dex)&&dex>0&&dex<=species.Length&&
       pool.Add(dex)&&observed.ContainsKey(dex))seen++;
   }
   return pool.Count==0?"":seen+"/"+pool.Count;
  }
  string WildHeading(RoutePage route,SortedDictionary<int,WildSightings> observed){
   string progress=WildProgress(route,observed);
   return UI.T("野生对战","Wild battles")+(progress==""?"":"    "+progress);
  }
  // Only a live, undisguised opponent can expose the current map's sightings.
  const int NdsRouteHit=609;
  int wildRouteSlots;
  readonly Rectangle ndsRouteBounds=new Rectangle(6,111,61,23);
  string NdsRouteProgress(){
   if(!NdsRows||!showRoute||pick<6||pinnedFoe!=null||opposingTrainer!=0||
      (wildRouteSlots&(1<<pick))==0||currentRoute<=0||currentRoute>routes.Count||
      page!=ViewPage.Home||bagOpen||ViewedMember==null)return "";
   var here=routes[currentRoute-1];
   SortedDictionary<int,WildSightings> observed;
   return wildByMap.TryGetValue(EncounterMap(here),out observed)?WildProgress(here,observed):"";
  }
  string WildMark(SortedDictionary<int,WildSightings> observed,int dex){
   return observed!=null&&observed.ContainsKey(dex)?"✓ ":"";
  }
  string WildCaption(WildSightings info){
   var parts=new List<string>();
   var levels=info.levels;
   for(int i=0;i<levels.Count;i++){
    int first=levels[i];
    while(i+1<levels.Count&&levels[i+1]==levels[i]+1)i++;
    parts.Add(first.ToString()+(levels[i]==first?"":"–"+levels[i]));
   }
   return "Lv."+String.Join(", ",parts)+"    ×"+info.count;
  }
  int previewRoute,previewIndex,previewObservedPages,previewLastTable,previewLastObserved;
  string SwitchRoutePreview(){
   string hint=RouteHint(0);
   if(hint==""||previewObservedPages==0||previewObservedPages==routePreviews.Count)return hint;
   if(previewIndex>=previewObservedPages){previewLastTable=previewIndex;previewIndex=previewLastObserved;}
   else{previewLastObserved=previewIndex;previewIndex=previewLastTable;}
   return RouteHint(0);
  }
  readonly List<string> routePreviews=new List<string>();
  sealed class RoutePreviewRow {
   internal int dex;
   internal string detail;
   internal bool seen;
  }
  sealed class RoutePreviewPage {
   internal string title;
   internal List<RoutePreviewRow> rows;
  }
  readonly List<RoutePreviewPage> routeCards=new List<RoutePreviewPage>();
  void AddRoutePages(string title,List<RoutePreviewRow> rows){
   for(int start=0;start<rows.Count;start+=10){
    var slice=rows.GetRange(start,Math.Min(10,rows.Count-start));
    routeCards.Add(new RoutePreviewPage{title=title,rows=slice});
    var lines=slice.ConvertAll(r=>r.dex==0?"?":(r.seen?"✓ ":"")+species[r.dex-1]+"    "+r.detail);
    routePreviews.Add(title+Environment.NewLine+String.Join(Environment.NewLine,lines));
   }
  }
  ToolTip routeGrid;
  void HideRouteGrid(){
   if(routeGrid==null||routeGrid.GetToolTip(this).Length==0)return;
   if(IsHandleCreated)routeGrid.Hide(this);
   routeGrid.SetToolTip(this,"");
  }
  void SetRouteHint(string hint){
   if(!(NdsRows||generation>=6)||hint.Length==0||previewIndex>=routeCards.Count){
    HideRouteGrid();
    if(tip.GetToolTip(this)!=hint)tip.SetToolTip(this,hint);
    return;
   }
   if(tip.GetToolTip(this).Length!=0)tip.SetToolTip(this,"");
   if(routeGrid==null){
    routeGrid=new ToolTip{OwnerDraw=true,UseAnimation=false,UseFading=false,AutoPopDelay=30000};
    routeGrid.Popup+=(o,e)=>{if(previewIndex>=routeCards.Count)e.Cancel=true;else e.ToolTipSize=RouteGridSize();};
    routeGrid.Draw+=(o,e)=>DrawRouteGrid(e.Graphics);
   }
   if(routeGrid.GetToolTip(this)==hint)return;
   HideRouteGrid();
   routeGrid.SetToolTip(this,hint);
   // Keep the trigger accessible when switching pages without moving the pointer.
   if(IsHandleCreated&&Visible&&ContainsPointerOverRoute()){
    Size size=RouteGridSize();
    Rectangle bounds=Screen.FromControl(this).WorkingArea;
    Point origin=PointToScreen(new Point((Width-size.Width)/2,(hover==NdsRouteHit?ndsRouteBounds.Top:Footer)-4));
    int left=Math.Max(bounds.Left,Math.Min(origin.X,bounds.Right-size.Width));
    int top=Math.Max(bounds.Top,Math.Min(origin.Y-size.Height,bounds.Bottom-size.Height));
    if(hover==NdsRouteHit&&origin.Y-size.Height<bounds.Top)
     top=Math.Min(bounds.Bottom-size.Height,PointToScreen(new Point(0,ndsRouteBounds.Bottom+4)).Y);
    routeGrid.Show(hint,this,PointToClient(new Point(left,top)),30000);
   }
  }
  bool ContainsPointerOverRoute(){
   Point cursor=PointToClient(MousePosition);
   if(!ClientRectangle.Contains(cursor))return false;
   int hit=Hit(cursor.X,cursor.Y);
   return hit==56||hit==NdsRouteHit;
  }
  Size RouteGridSize(){
   int rows=previewIndex<routeCards.Count?routeCards[previewIndex].rows.Count:0;
   return new Size(Math.Max(300,Math.Min(Width,420)),76+rows*27);
  }
  void DrawRouteGrid(Graphics g){
   if(previewIndex>=routeCards.Count||currentRoute<=0||currentRoute>routes.Count)return;
   var card=routeCards[previewIndex];
   var size=RouteGridSize();
   int w=size.Width,h=size.Height;
   bool previous=drawingPartyTheme;
   drawingPartyTheme=PreparePartyTheme();
   try{
    if(book==null)book=new DexBook(dexVersion,stats);
    Color box=PanelColor("212123"),dim=PanelColor("97979C"),ink=PanelColor("FFFFFF"),gold=PanelColor("FFE464");
    using(var bg=new SolidBrush(box))
    using(var pen=new Pen(dim))
    using(var stripe=new SolidBrush(Color.FromArgb(13,ink)))
    using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel)){
     g.FillRectangle(bg,0,0,w,h);
     g.DrawRectangle(pen,0,0,w-1,h-1);
     var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
     Action<string,int,int,int,Color,bool> text=(s,x,y,width,color,right)=>
      TextRenderer.DrawText(g,s,font,new Rectangle(x,y,width,23),color,flags|(right?TextFormatFlags.Right:0));
     text(CurrentRouteTitle,9,2,w-82,gold,false);
     text((previewIndex+1)+" / "+routeCards.Count,w-74,2,64,ink,true);
     text(card.title,9,24,w-18,ink,false);
     g.DrawLine(pen,1,48,w-2,48);
     for(int i=0;i<card.rows.Count;i++){
      var row=card.rows[i];
      int y=49+i*27,slot;
      if((i&1)==0)g.FillRectangle(stripe,1,y,w-2,27);
      if(row.dex==0){text("?",14,y+2,34,dim,false);continue;}
      if(book.slot.TryGetValue(row.dex,out slot))Sprite(g,slot,5,y,26);
      int split=Math.Min(w/2,Math.Max(119,40+TextRenderer.MeasureText(g,species[row.dex-1],font,Size.Empty,flags).Width));
      text(species[row.dex-1],36,y+2,split-36,row.seen?gold:ink,false);
      text(row.detail,split,y+2,w-split-9,ink,true);
     }
     if(routeCards.Count>1)text(UI.T("滚轮切换","Scroll"),9,h-25,75,ink,false);
     bool toggle=previewObservedPages>0&&previewObservedPages<routeCards.Count;
     text(toggle?(hover==NdsRouteHit?UI.T("左键切换 · 右键查看道路","Left: switch · Right: details"):UI.T("右键切换记录与遇敌表","Right-click to switch")):UI.T("查看道路资料","Route details"),88,h-25,w-97,gold,true);
    }
   }finally{drawingPartyTheme=previous;}
  }
  string RouteHint(int step){
   if(currentRoute<=0||currentRoute>routes.Count)return "";
   var here=routes[currentRoute-1];
   string heading=CurrentRouteTitle+UI.T(" · 查看道路资料"," · Route details");
   if(here.entries.Count==0&&here.localTeams!=null)
    return heading+"\n"+UI.T("本地点训练家  ","Local trainers  ")+here.localTeams.Count;
   if(previewRoute!=currentRoute){
    previewRoute=currentRoute;
    previewIndex=0;
    routePreviews.Clear();routeCards.Clear();
    var methods=new List<string>();
    var groups=new Dictionary<string,List<RoutePreviewRow>>();
    var pool=new HashSet<int>();
    SortedDictionary<int,WildSightings> observed;
    wildByMap.TryGetValue(EncounterMap(here),out observed);
    foreach(int section in sharedRoom??new List<int>{currentRoute})
    foreach(var entry in routes[section-1].entries){
     if(entry[0]!="W")continue;
     int dex;
     if(!int.TryParse(entry[3],out dex)||dex<1||dex>species.Length)continue;
     pool.Add(dex);
     List<RoutePreviewRow> rows;
     string method=sharedRoom==null?entry[2]:routes[section-1].title+" · "+EncounterName(entry[2]);
     if(!groups.TryGetValue(method,out rows)){
      methods.Add(method);
      groups.Add(method,rows=new List<RoutePreviewRow>());
     }
     var sightings=GbaTracker?MethodSightings(EncounterMap(here),entry[2]):observed;
     string detail=EncounterSummary(entry);
     if(!rows.Exists(r=>r.dex==dex&&r.detail==detail))
      rows.Add(new RoutePreviewRow{dex=dex,detail=detail,seen=sightings!=null&&sightings.ContainsKey(dex)});
    }
    if(observed!=null){
     var lines=WildOrder(observed).ConvertAll(id=>new RoutePreviewRow{dex=id,detail=WildCaption(observed[id])});
     if(NdsRows||generation>=6)foreach(int id in pool)if(!observed.ContainsKey(id))lines.Add(new RoutePreviewRow());
     AddRoutePages(WildHeading(here,observed),lines);
    }
    previewLastObserved=0;
    previewLastTable=previewObservedPages=routePreviews.Count;
    foreach(string method in methods)AddRoutePages((sharedRoom!=null?method:EncounterName(method))+(GbaTracker&&observed!=null?"  "+MethodProgress(here,method):""),groups[method]);
   }
   int count=routePreviews.Count;
   if(count==0)return heading;
   previewIndex=(previewIndex+step+count)%count;
   if(previewObservedPages>0&&previewObservedPages<count)heading+=hover==NdsRouteHit?
    UI.T(" · 左键切换记录与遇敌表 · 右键查看道路"," · Left-click to switch · Right-click for route details"):
    UI.T(" · 右键切换记录与遇敌表"," · Right-click for records or encounters");
   return heading+Environment.NewLine+routePreviews[previewIndex]+(count==1?"":
    Environment.NewLine+UI.T("滚轮切换","Scroll to switch")+"    "+(previewIndex+1)+" / "+count);
  }
  // A single outdoor room may cover several exits. Never infer which
  // trainer is nearby from the order of the encounter table.
  readonly Dictionary<int,List<int>> sharedRooms=new Dictionary<int,List<int>>();
  List<int> sharedRoom;
  string CurrentRouteTitle{get{
   if(sharedRoom==null)return routes[currentRoute-1].title;
   var names=new List<string>();
   foreach(int section in sharedRoom){
    var name=WildTitlePart(routes[section-1].title,false);
    if(!names.Contains(name))names.Add(name);
   }
   return String.Join(" / ",names);
  }}
  void ReadMappedLocation(string line){
   int map,index;
   var previousRoom=sharedRoom;
   sharedRoom=null;
   if(line==null||!int.TryParse(line.Substring(9),out map)||map<0||map>65535){currentRoute=0;return;}
   ReadRoutes();
   if(!mapRoutes.TryGetValue(map,out index)){currentRoute=0;return;}
   if(sharedRooms.TryGetValue(map,out sharedRoom)){
    currentRoute=index;
    routeSummary=UI.T("地点 ","Locations ")+sharedRoom.Count+"  ›";
    return;
   }
   if(currentRoute==index&&previousRoom==null)return;
   currentRoute=index;
   if(routes[index-1].entries.Count==0&&routes[index-1].localTeams!=null){
    routeSummary=UI.T("训练家 ","Trainers ")+routes[index-1].localTeams.Count+"  ›";
    return;
   }
   var wild=new HashSet<string>();
   foreach(var entry in routes[index-1].entries)if(entry[0]=="W")wild.Add(entry[3]);
   if(generation>=6&&wild.Count==0){routeSummary=UI.T("当前位置","Current location");return;}
   routeSummary=CubeStats?UI.T("宝可梦 ","Pokémon ")+wild.Count+"  ›":UI.T("野生 ","Wild ")+wild.Count+UI.T(" 种  ›"," species  ›");
  }
  static string EncounterRestriction(string[] entry){
   return entry[1]=="never"?UI.T("不能异色","Never shiny"):"";
  }
  static IEnumerable<string[]> WildRows(string group){
   string file=Asset("wild"+group+".gz");
   if(!File.Exists(file))yield break;
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     var fields=line.Split('\t');
     if(fields[0]=="A")for(int i=1;i<=2;i++){
      string title=fields[i];
      int split=title.IndexOf(" · ",StringComparison.Ordinal);
      if(split>0&&title.Substring(0,split).Replace('’','\'')==title.Substring(split+3).Replace('’','\''))
       fields[i]=title.Substring(0,split);
     }
     yield return fields;
    }
   }
  }
  internal static string CubeRequirement(string group,int dex,string[] names){
   if(group=="GC6"&&dex==250)
    return UI.T("使用剧情队伍在 Battle Mode 连胜 100 人，中途不换队，并在最后一战前净化全部 48 只暗影宝可梦。",
     "Battle Mode: win 100 battles with the same story team. Purify all 48 Shadow Pokémon before the last win.");
   if(group!="GXX")return "";
   switch(dex){
    case 149:return UI.T("先捕获其余 82 只暗影宝可梦，再去 Gateon Port 灯塔找 Miror B.。",
     "Snag the other 82 Shadow Pokémon, then meet Miror B. at the Gateon Port lighthouse.");
    case 152:case 155:case 158:
     return UI.T("在 Mt. Battle 一次连胜 100 人，中途不换队、不进化。每次三选一，每种限领一次。",
      "Win all 100 Mt. Battle fights in one run without changing or evolving the team. Pick one per run, once per species.");
    case 239:return UI.T("交给 Hordel 的必须是本存档中他托付的","Give Hordel his own ")+names[174]+UI.T("，净化后也可进化为"," after purification, or its evolution, ")+names[175];
    case 213:case 246:case 307:
     return UI.T("交给 Duking 交换所需的宝可梦","Trade to Duking")+"  "+names[dex==213?282:dex==246?193:327];
    default:return "";
   }
  }
  internal static IEnumerable<string[]> LookupWild(string group,int dex){
   string area=null;
   foreach(var row in WildRows(group)){
    if(row[0]=="A"){area=UI.English?row[1]:row[2];continue;}
    if(area==null||row[0]!="W"||int.Parse(row[3])!=dex)continue;
    string restriction=EncounterRestriction(row);
    string method=WildMethod(row[2])+(restriction==""?"":" · "+restriction);
    string level=row[4]==row[5]?row[4]:row[4]+"–"+row[5];
    yield return new[]{area,method+EncounterWeight(row),level};
   }
  }
  // Both exporters separate the canonical English location and section
  // with " · ". This index is for browsing only, never a RAM map number.
  readonly Dictionary<string,List<int>> wildSections=new Dictionary<string,List<int>>(StringComparer.Ordinal);
  static string WildTitlePart(string title,bool section){
   int at=title.IndexOf(" · ",StringComparison.Ordinal);
   return at<0?title:section?title.Substring(at+3):title.Substring(0,at);
  }
  void ReadWildRoutes(){
   RoutePage route=null;
   var cubeSections=CubeStats?new Dictionary<string,int>():null;
   foreach(var a in WildRows(gameGroup)){
     if(a[0]=="A"){
      route=new RoutePage{englishTitle=a[1],title=UI.English?a[1]:a[2],search=a[1]+" "+a[2]};
      routes.Add(route);
      if(cubeSections!=null)cubeSections[a[1]]=routes.Count;
      route.wildLocation=a.Length>4&&a[4]!=""?a[4]:WildTitlePart(a[1],false);
      if(trainersByArea.TryGetValue(a[1],out route.localTeams))
       foreach(var local in route.localTeams)trainerDestination[int.Parse(local[2])]=routes.Count;
      List<int> sections;
      if(!wildSections.TryGetValue(route.wildLocation,out sections))
       wildSections.Add(route.wildLocation,sections=new List<int>());
      sections.Add(routes.Count);
      foreach(string key in a[3].Split(',')){
       int map;if(int.TryParse(key,out map)){
        if(route.encounterMap<0)route.encounterMap=map;
        int first;
        if(CubeStats&&mapRoutes.TryGetValue(map,out first)){
         List<int> shared;
         if(!sharedRooms.TryGetValue(map,out shared))sharedRooms.Add(map,shared=new List<int>{first});
         shared.Add(routes.Count);
        }else mapRoutes[map]=routes.Count;
       }
      }
     }else if(route!=null){
      route.entries.Add(a);
     }
   }
   if(cubeSections!=null)ReadCubeTeams(cubeSections);
   else if(generation>=6)ReadCtrZones();
  }
  // The original field index and the encounter database's location id are
  // different namespaces. Keep a per-field roster even for shared route pages.
  readonly Dictionary<int,List<string[]>> ctrLocal=new Dictionary<int,List<string[]>>();
  readonly HashSet<int[]> ctrFixedMoves=new HashSet<int[]>();
  static IEnumerable<string[]> CtrRows(string file){
   if(!File.Exists(file))yield break;
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null)yield return line.Split('\t');
   }
  }
  // An empty four-move block means the game chooses level-up moves.
  // Never pad a trainer's explicitly supplied one-, two- or three-move set.
  void CtrDefaultMoves(int[] member){
   if(member[5]!=0||member[6]!=0||member[7]!=0||member[8]!=0){ctrFixedMoves.Add(member);return;}
   if(book==null)book=new DexBook(dexVersion,stats);
   int form;
   string levels;
   if(!rosterForms.TryGetValue(member,out form)||!formLevels.TryGetValue(form,out levels))
    levels=book.pokemon[member[1]][5];
   var learned=new List<int>();
   foreach(var part in levels.Split(',')){
    int level,move;
    var values=part.Split(':');
    if(values.Length!=2||!int.TryParse(values[0],out level)||level<1||level>member[2]||
       !int.TryParse(values[1],out move)||!HasMoveData(move)||learned.Contains(move))continue;
    if(learned.Count==4)learned.RemoveAt(0);
    learned.Add(move);
   }
   learned.CopyTo(member,5);
  }
  void ReadCtrZones(){
   var pages=new Dictionary<string,int>(StringComparer.Ordinal);
   var byPlace=new Dictionary<string,int>(StringComparer.Ordinal);
   var zones=new List<string[]>(CtrRows(Asset("zones"+gameGroup+".gz")));
   var labels=new Dictionary<string,string>(StringComparer.Ordinal);
   foreach(var fields in zones)if(fields.Length>=4){
    labels[WildTitlePart(fields[2],false)]=WildTitlePart(fields[3],false);
    labels[fields[2]]=fields[3];
   }
   for(int n=0;n<routes.Count;n++){
    var page=routes[n];
    pages[page.englishTitle]=n+1;
    string root=WildTitlePart(page.title,false),translated;
    if(!UI.English&&labels.TryGetValue(page.title,out translated))page.title=translated;
    else if(!UI.English&&labels.TryGetValue(root,out translated))page.title=translated+page.title.Substring(root.Length);
    page.search+=" "+page.title;
   }
   foreach(var fields in zones){
    int field;
    if(fields.Length<4||!int.TryParse(fields[0],out field)||field<0||field>65535)continue;
    if(mapRoutes.ContainsKey(field))continue;
    int dest;
    if(fields.Length==5&&pages.TryGetValue(fields[4],out dest)){
     mapRoutes[field]=dest;
     var page=routes[dest-1];
     if(page.encounterMap<0)page.encounterMap=field;
     if(generation==7&&fields[1]=="150"){
      // The encounter database calls the abandoned supermarket Royal Avenue.
      page.title=UI.English?fields[2]:fields[3];
      page.search+=" "+fields[2]+" "+fields[3];
     }
     continue;
    }
    // A zone may contain several patches of grass. Offer the sections
    // individually. Do not add their percentages or pick a patch arbitrarily.
    string key=String.Join("\t",fields,1,fields.Length-1);
    if(!byPlace.TryGetValue(key,out dest)){
     var route=new RoutePage{title=UI.English?fields[2]:fields[3],search=fields[2]+" "+fields[3],
      encounterMap=field,fieldPage=true};
     for(int i=4;i<fields.Length;i++){
      int section;
      if(!pages.TryGetValue(fields[i],out section))continue;
      var source=routes[section-1];
      route.references.Add(section);
      route.search+=" "+source.search;
      foreach(var item in source.entries){
       var copy=(string[])item.Clone();
       copy[2]=item[2]+"\t"+WildTitlePart(source.title,true);
       route.entries.Add(copy);
      }
     }
     routes.Add(route);
     byPlace[key]=dest=routes.Count;
    }
    mapRoutes[field]=dest;
   }
   extraTeams=new RoutePage{title=UI.T("训练家","Trainers")};
   foreach(var f in CtrRows(Asset("trainers"+gameGroup+".gz"))){
    int trainer;
    if(f.Length!=7||!int.TryParse(f[0],out trainer)||trainer<1||trainerTeams.ContainsKey(trainer))continue;
    var team=new List<int[]>();
    foreach(string text in f[6].Split('|')){
     long[] raw;
     if(!Numbers(text.Split(' '),out raw)||raw.Length!=8||Array.Exists(raw,n=>n<0||n>65535)||
        raw[0]<1||raw[0]>species.Length||raw[1]<1||raw[1]>100||raw[3]>=32){team.Clear();break;}
     var member=new[]{trainer,(int)raw[0],(int)raw[1],(int)raw[2],0,(int)raw[4],(int)raw[5],(int)raw[6],(int)raw[7]};
     if(raw[3]!=0)rosterForms[member]=ProfileKey(member[1],(int)raw[3]);
     CtrDefaultMoves(member);
     team.Add(member);
    }
    if(team.Count<1||team.Count>6)continue;
    trainerTeams[trainer]=team;
    trainerGroups[trainer]=f[5];
    if(!cubeClasses.Contains(f[5]))cubeClasses.Add(f[5]);
    int field,destination=0;
    if(int.TryParse(f[2],out field))mapRoutes.TryGetValue(field,out destination);
    string location=destination==0?"":routes[destination-1].title;
    string title=f[4]!=""?f[4]:location!=""?location:RosterSpecies(team[0]);
    string description=(f[5]+" "+f[4]).Trim();
    if(location!="")description+=(description==""?"":" · ")+location;
    var entry=new[]{"D",f[5],f[0],title,description,"","",location,description,title,"","0"};
    extraTeams.entries.Add(entry);
    if(destination==0)continue;
    var page=routes[destination-1];
    if(page.localTeams==null)page.localTeams=new List<string[]>();
    page.localTeams.Add(entry);
    page.search+=" #"+trainer+" "+description;
    trainerDestination[trainer]=destination;
    if(!ctrLocal.ContainsKey(field))ctrLocal[field]=new List<string[]>();
    ctrLocal[field].Add(entry);
   }
   cubeClasses.Sort(StringComparer.OrdinalIgnoreCase);
  }
  // Match the complete ordered party in the exact zone. Only use authored
  // moves to break ties, never moves inferred from a level-up learnset.
  bool UpdateCtrTrainer(string location,string line){
   int previous=opposingTrainer;
   string old=trainerActiveKey;
   opposingTrainer=fallenSlots=0;
   trainerValues=null;trainerActiveKey="";
   Array.Clear(trainerActive,0,6);
   int field;
   List<string[]> candidates;
   if(line==null||!line.StartsWith("ctr-party ")||location==null||!location.StartsWith("location ")||
      currentRoute==0||!int.TryParse(location.Substring(9),out field)||
      !ctrLocal.TryGetValue(field,out candidates)||slots[6]==null)return previous!=0;
   var rows=line.Substring(10).Split('|');
   int active;
   if(rows.Length<2||rows.Length>7||!int.TryParse(rows[0],out active)||active<0||active>=rows.Length-1)return previous!=0;
   var roster=new long[rows.Length-1][];
   for(int i=0;i<roster.Length;i++){
    if(!Numbers(rows[i+1].Split(' '),out roster[i])||roster[i].Length!=34||
       roster[i][10]<0||roster[i][10]>roster[i][4])return previous!=0;
   }
   if(slots[6][0]!=roster[active][0]||slots[6][1]!=roster[active][1]||slots[6][3]!=roster[active][3])return previous!=0;
   var matches=new List<int>();
   foreach(var entry in candidates){
    int id=int.Parse(entry[2]);
    var team=trainerTeams[id];
    if(team.Count!=roster.Length)continue;
    int slot=0;
    while(slot<team.Count&&team[slot][1]==roster[slot][0]&&team[slot][2]==roster[slot][2])slot++;
    if(slot==team.Count)matches.Add(id);
   }
   if(matches.Count>1)matches.RemoveAll(id=>{
    var team=trainerTeams[id];
    for(int i=0;i<team.Count;i++){
     int key;
     var member=team[i];
     if((rosterForms.TryGetValue(member,out key)?key%32:0)!=roster[i][33])return true;
     if(ctrFixedMoves.Contains(member))
      for(int j=0;j<4;j++)if(member[5+j]!=roster[i][12+2*j])return true;
    }
    return false;
   });
   if(matches.Count!=1)return previous!=0;
   int match=matches[0];
   opposingTrainer=match;
   trainerValues=new long[1+6*roster.Length];
   trainerValues[0]=match;
   for(int i=0;i<roster.Length;i++){
    var mon=i==active?slots[6]:roster[i];
    if(mon[10]==0)fallenSlots|=1<<i;
    Array.Copy(mon,4,trainerValues,1+6*i,6);
    trainerActive[i]=mon;
   }
   trainerActiveKey=line+"|"+String.Join(" ",slots[6]);
   return previous!=match||old!=trainerActiveKey;
  }
  readonly Random trainerRandom=new Random();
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
  readonly Dictionary<int,string> trainerGroups=new Dictionary<int,string>();
  readonly Dictionary<int,string> trainerPortraits=new Dictionary<int,string>();
  readonly Dictionary<int[],int> rosterForms=new Dictionary<int[],int>();
  RoutePage extraTeams;
  readonly Dictionary<string,List<string[]>> trainersByArea=new Dictionary<string,List<string[]>>();
  readonly Dictionary<int,int> trainerDestination=new Dictionary<int,int>();
  // Orre indexes encounters by battle. Trainer numbers are local to a
  // particular deck in XD, and a rematch can have a different lineup.
  sealed class CubeTeam {
   internal int deck,trainer;
   internal string[] entry;
   internal int[] shadows;
  }
  readonly Dictionary<int,CubeTeam> cubeTeams=new Dictionary<int,CubeTeam>();
  readonly List<string> cubeClasses=new List<string>();
  readonly int[] cubeTeamSlots=new int[6];
  // Room scripts can identify a building without identifying its floor.
  // Keep these battles together without replacing the more precise map links.
  Dictionary<int,int> ReadCubeRooms(){
   var rooms=new Dictionary<int,int>();
   var areas=new Dictionary<string,int>();
   string file=Asset("rooms"+gameGroup+".txt");
   if(!File.Exists(file))return rooms;
   foreach(var row in File.ReadLines(file)){
    var cells=row.Split('\t');
    int room,id;
    if(cells.Length!=2||!int.TryParse(cells[0],out room)||cells[1]=="")continue;
    string title=cells[1];
    if(!areas.TryGetValue(title,out id)){
     routes.Add(new RoutePage{title=title,search=title});
     areas[title]=id=routes.Count;
    }
    rooms[room]=id;
    if(!mapRoutes.ContainsKey(room))mapRoutes[room]=id;
   }
   return rooms;
  }
  void ReadCubeTeams(Dictionary<string,int> destinations){
   string file=Asset("trainers"+gameGroup+".gz");
   if(!File.Exists(file))return;
   var rooms=ReadCubeRooms();
   extraTeams=new RoutePage{title=UI.T("训练家","Trainers")};
   ReadCubeTeamFile(file,destinations,rooms);
   if(gameGroup=="GXX"&&File.Exists(Asset("virtualGXX.gz")))ReadCubeTeamFile(Asset("virtualGXX.gz"),destinations,rooms);
   cubeClasses.Sort(StringComparer.OrdinalIgnoreCase);
  }
  void ReadCubeTeamFile(string file,Dictionary<string,int> destinations,Dictionary<int,int> rooms){
   using(var zip=new GZipStream(File.OpenRead(file),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     var f=line.Split('\t');
     if(f.Length!=7&&f.Length!=8)continue;
     int battle,trainer,deck=gameGroup=="GC6"?0:1;
     if(!int.TryParse(f[0],out battle)||battle<1||cubeTeams.ContainsKey(battle)||
        !int.TryParse(f[1],out trainer)||trainer<1||f.Length==8&&!int.TryParse(f[7],out deck))continue;
     var members=new List<int[]>();
     var shadowIds=new List<int>();
     foreach(string slot in f[6].Split('|')){
      long[] unit;
      if(!Numbers(slot.Split(' '),out unit)||unit.Length!=8||unit[0]<1||unit[0]>386||unit[1]<1||unit[1]>100||
         Array.Exists(unit,v=>v<0||v>65535)){members.Clear();break;}
      var member=new int[]{battle,(int)unit[0],(int)unit[1],(int)unit[2],0,0,0,0,0};
      for(int move=0;move<4;move++)member[5+move]=(int)unit[4+move];
      members.Add(member);
      shadowIds.Add((int)unit[3]);
     }
     if(members.Count<1||members.Count>6)continue;
     var areas=new List<int>();
     foreach(string section in f[3].Split('|')){
      int destination;
      if(destinations.TryGetValue(section,out destination)&&!areas.Contains(destination))areas.Add(destination);
     }
     if(f[3]=="")foreach(string value in f[2].Split(',')){
      int room,destination;
      if(int.TryParse(value,out room)&&rooms.TryGetValue(room,out destination)&&!areas.Contains(destination))areas.Add(destination);
     }
     string title=f[4]!=""?f[4]:f[5]!=""?f[5]:UI.T("训练家","Trainer");
     string full=(f[5]+" "+f[4]).Trim();
     string location=String.Join(" / ",areas.ConvertAll(n=>routes[n-1].title));
     string hint=full+(location!=""?" · "+location:"");
     var entry=new[]{"D",f[5],f[0],title,hint,"","",location,hint,title,"","0"};
     cubeTeams.Add(battle,new CubeTeam{deck=deck,trainer=trainer,entry=entry,shadows=shadowIds.ToArray()});
     trainerTeams.Add(battle,members);
     trainerGroups.Add(battle,f[5]);
     if(!cubeClasses.Contains(f[5]))cubeClasses.Add(f[5]);
     extraTeams.entries.Add(entry);
     foreach(int area in areas){
      var route=routes[area-1];
      if(route.localTeams==null)route.localTeams=new List<string[]>();
      route.localTeams.Add(entry);
      route.search+=" "+full;
     }
     if(areas.Count==1)trainerDestination[battle]=areas[0];
    }
   }
  }
  static bool SameCubeMoves(int[] unit,long[] original){
   for(int i=0;i<4;i++)if(unit[5+i]!=original[12+2*i])return false;
   return true;
  }
  // Never assign a trainer based on the room, player ID or a single lead.
  // Even a valid battle number may still belong to the previous encounter.
  bool MatchCubeTeam(string line,out int battle){
   battle=0;
   long[] ids;
   CubeTeam candidate;
   if(cubeLive.Count==0||line==null||!Numbers(line.Substring(12).Split(' '),out ids)||ids.Length<3||ids.Length>4||
      ids[0]<=0||ids[0]>(gameGroup=="GXX"?441:565))return false;
   int key=(int)ids[0];
   // XD's simulation table replaces the ordinary battle team. Its row
   // number and trainer number are independent, and some rows are empty.
   if(ids.Length==4){
    if(gameGroup!="GXX"||ids[1]!=4||ids[3]<1||ids[3]>67)return false;
    key=1000+(int)ids[3];
   }
   if(!cubeTeams.TryGetValue(key,out candidate)||candidate.deck!=ids[1]||candidate.trainer!=ids[2])return false;
   var team=trainerTeams[key];
   if(team.Count!=cubeCount)return false;
   int assigned=0;
   for(int ordinal=0;ordinal<cubeCount;ordinal++){
    var mon=cubeRoster[ordinal];
    int dex=CubeDex(ordinal),match=-1,possible=0,exact=0;
    for(int i=0;i<team.Count;i++){
     if(team[i][1]!=dex||team[i][2]!=mon[2])continue;
     if(mon.Length>=35&&mon[32]>0&&candidate.shadows[i]!=mon[32])continue;
     possible++;
     if(possible==1)match=i;
     if(SameCubeMoves(team[i],mon)){match=i;exact++;}
    }
    if(match<0||possible>1&&exact!=1||(assigned&(1<<match))!=0)return false;
    assigned|=1<<match;
    cubeTeamSlots[ordinal]=match;
   }
   battle=key;
   return true;
  }
  bool UpdateCubeTrainer(string line){
   int previous=opposingTrainer;
   string old=trainerActiveKey;
   trainerValues=null;trainerActiveKey="";
   Array.Clear(trainerActive,0,6);
   fallenSlots=0;
   if(line!=null)ReadRoutes();
   if(!MatchCubeTeam(line,out opposingTrainer))return previous!=0;
   trainerValues=new long[1+6*cubeCount];
   trainerValues[0]=opposingTrainer;
   for(int i=0;i<cubeCount;i++){
    int index=cubeTeamSlots[i],lane=Array.IndexOf(cubePositions,i+1);
    var mon=lane<0?cubeRoster[i]:slots[6+lane];
    if(mon==null)continue;
    if(mon[10]==0)fallenSlots|=1<<index;
    Array.Copy(mon,4,trainerValues,1+6*index,6);
    if(mon.Length>=21)trainerActive[index]=mon;
    trainerActiveKey+=index+" "+String.Join(" ",mon)+" "+EffectiveAbility(mon)+"|";
   }
   return previous!=opposingTrainer||old!=trainerActiveKey;
  }
  IEnumerable<RoutePage> TrainerPages(){
   foreach(var page in routes)yield return page;
   if(extraTeams!=null)yield return extraTeams;
  }
  string RosterSpecies(int[] unit){
   string name=species[unit[1]-1];
   int key;
   if(!rosterForms.TryGetValue(unit,out key))return name;
   string[] labels;
   if(appearanceNames.TryGetValue(unit[1],out labels)&&(key%32)<labels.Length)return name+" · "+labels[key%32];
   return name+FormSuffix(key);
  }
  void ReadTrainerTeams(){
   string portraits=Asset(@"trainerPortraits\"+gameGroup+".txt");
   if(!ds&&File.Exists(portraits))foreach(string line in File.ReadLines(portraits)){
    var pair=line.Split(' ');int number;
    if(pair.Length>=2&&int.TryParse(pair[0],out number)&&Path.GetFileName(pair[1])==pair[1]){
     trainerPortraits[number]=Asset(@"trainerPortraits\"+pair[1]);
     trainerGroups[number]=pair.Length>2?pair[2]:"Other";
    }
   }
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
   string extra=Asset("rosters"+gameGroup+".gz");
   if(!NdsRows||!File.Exists(extra))return;
   var names=new Dictionary<int,string[]>();
   string namesFile=Asset("trainerNames"+(gameGroup=="APA"?"ADA":gameGroup=="IPG"?"IPK":gameGroup)+".gz");
   if(File.Exists(namesFile)){
    using(var zip=new GZipStream(File.OpenRead(namesFile),CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string line;
     while((line=reader.ReadLine())!=null){
      var data=line.Split('\t');
      names.Add(int.Parse(data[0]),data);
     }
    }
   }
   extraTeams=new RoutePage{title=UI.T("其他","Other")};
   using(var zip=new GZipStream(File.OpenRead(extra),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     int start=line.IndexOf(' ');
     int form=int.Parse(line.Substring(0,start));
     var unit=Array.ConvertAll(line.Substring(start+1).Split(' '),int.Parse);
     int tid=unit[0];
     if(form>0)rosterForms[unit]=VariantKey(unit[1],form);
     if(!trainerTeams.ContainsKey(tid)){
      trainerTeams.Add(tid,new List<int[]>());
      trainerGroups[tid]="Other";
      string[] info;
      bool named=names.TryGetValue(tid,out info);
      string title=named?info[1]:RosterSpecies(unit);
      string detail=named?info[2]:"";
      string translated=named&&info.Length>3?info[3]:detail;
      var entry=new[]{"D","Other",tid.ToString(),title,detail,"","",extraTeams.title,translated,title,"","0"};
      extraTeams.entries.Add(entry);
      if(named&&info.Length>4&&info[4]!=""){
       List<string[]> group;
       if(!trainersByArea.TryGetValue(info[4],out group))trainersByArea.Add(info[4],group=new List<string[]>());
       group.Add(entry);
      }
     }
     trainerTeams[tid].Add(unit);
    }
   }
  }
  int opposingTrainer,fallenSlots;
  readonly long[][] trainerActive=new long[6][];
  string trainerActiveKey="";
  bool ReadTrainerActive(string order,string gear){
   Array.Clear(trainerActive,0,trainerActive.Length);
   string key="";
   long[] indexes;
   if(opposingTrainer>0&&order!=null&&Numbers(order.Substring(order.IndexOf(' ')+1).Split(),out indexes)&&
      indexes.Length==(NdsRows?3:2)){
    var team=trainerTeams[opposingTrainer];
    for(int col=0;col<indexes.Length;col++){
     long index=indexes[col];
     var mon=slots[6+col];
     if(mon==null||index<0||index>=team.Count||mon.Length<21)continue;
     var expected=team[(int)index];
     if(!stats[mon[0]-1].StartsWith(expected[1]+" ")||mon[2]!=expected[2])continue;
     if(trainerActive[index]!=null){Array.Clear(trainerActive,0,6);key="";break;}
     trainerActive[index]=mon;
     key+=index+" "+String.Join(" ",Array.ConvertAll(mon,n=>n.ToString()),11,10)+"|";
    }
   }
   // Rebuild from this snapshot only. A rewind or switch must never inherit
   // a consumed item or PP from a different frame.
   long[] saved;
   if(opposingTrainer>0&&gear!=null&&Numbers(gear.Substring(13).Split(),out saved)&&
      saved[0]==opposingTrainer&&saved.Length==1+9*trainerTeams[opposingTrainer].Count){
    for(int i=0;i<trainerTeams[opposingTrainer].Count;i++){
     if(trainerActive[i]!=null)continue;
     var row=new long[21];
     Array.Copy(saved,1+9*i,row,12,9);
     trainerActive[i]=row;
    }
    key+=gear;
   }
   if(key==trainerActiveKey)return false;
   trainerActiveKey=key;
   return true;
  }
  long TeamItem(int trainer,int index,int original){
   if(!showItem)return -1;
   var mon=trainer==opposingTrainer?trainerActive[index]:null;
   return mon==null||mon[20]<0||mon[20]>=items.Length?original:mon[20];
  }
  int[] TeamMoves(int trainer,int index,int[] member){
   var mon=trainer==opposingTrainer?trainerActive[index]:null;
   var result=new int[4];
   // Transform can replace the entire moveset, including the number of moves.
   // Never splice old moves into empty slots of a valid battle snapshot.
   if(mon!=null){
    bool valid=true,any=false;
    for(int i=0;i<4;i++){
     long move=mon[12+2*i];
     if(move==0)continue;
     if(!HasMoveData(move)){
      if(CubeStats)continue;
      valid=false;break;
     }
     result[i]=(int)move;any=true;
    }
    if(valid&&any)return result;
    Array.Clear(result,0,4);
   }
   Array.Copy(member,5,result,0,Math.Min(4,member.Length-5));
   if(CubeStats||generation>=6)for(int i=0;i<4;i++)if(!HasMoveData(result[i]))result[i]=0;
   return result;
  }
  string TeamMoveText(int trainer,int index,int slot,int move){
   string pp=info[move-1].Split()[2];
   var mon=trainer==opposingTrainer?trainerActive[index]:null;
   int pos=12+2*slot;
   if(actualPP&&mon!=null&&mon[pos]==move&&mon[pos+1]>=0&&mon[pos+1]<=64)
    pp=mon[pos+1]+"/"+pp;
   return moves[move]+"  PP "+pp;
  }
  List<int> TeamAbilities(int trainer,int slot,out bool known){
   var live=trainer==opposingTrainer?trainerActive[slot]:null;
   int actual=live==null?0:CubeStats?EffectiveAbility(live):(int)live[11];
   known=actual>0&&actual<=abilities.Length;
   if(known)return new List<int>{actual};
   var member=trainerTeams[trainer][slot];
   int variant;
   int[] data;
   var result=new List<int>();
   Action<int> add=value=>{if(value>0&&value<=abilities.Length&&!result.Contains(value))result.Add(value);};
   if(rosterForms.TryGetValue(member,out variant)&&formStats.TryGetValue(variant,out data)){
    add(data[4]);add(data[5]);
   }else{
    var options=book.pokemon[member[1]][6].Split(',');
    for(int i=0;i<Math.Min(2,options.Length);i++){
     int ability;
     if(int.TryParse(options[i],out ability))add(ability);
    }
   }
   return result;
  }
  string observedBranch;
  int branchTrainer,branchRevision;
  void RememberBranch(int trainer,bool replay){
   if(!NdsRows||trainer<=0||trainer==branchTrainer)return;
   ReadRoutes();
   string key=trainer.ToString();
   foreach(var route in routes){
    var row=route.entries.Find(e=>e.Length>=12&&e[0]=="D"&&e[2]==key&&e[11]!="0");
    if(row==null)continue;
    if(row[11]==observedBranch)return;
    observedBranch=row[11];branchTrainer=trainer;branchRevision++;
    if(!replay&&recordFile!=null&&!recordReadFailed){
     try{
      Directory.CreateDirectory(recordRoot);
      File.AppendAllText(recordFile,"RIVAL\t"+key+Environment.NewLine);
     }catch(IOException ex){logError=ex.Message;}catch(UnauthorizedAccessException ex){logError=ex.Message;}
    }
    return;
   }
  }
  string trainerValuesLine;
  long[] trainerValues;
  bool ReadFallenSlots(string line,string values){
   bool changed=trainerValuesLine!=values;
   trainerValuesLine=values;
   trainerValues=null;
   int before=opposingTrainer,mask=fallenSlots;
   opposingTrainer=fallenSlots=0;
   if(line!=null&&(NdsRows||trainerBits!=null)){
    if(NdsRows)ReadRoutes();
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
     if(bits>=0&&(!NdsRows||routes.Exists(r=>r.entries.Exists(e=>e[0]=="D"&&e[2]==fields[1])))){opposingTrainer=id;fallenSlots=bits;}
    }
   }
   long[] parsed;
   if(opposingTrainer>0&&values!=null&&Numbers(values.Substring(14).Split(' '),out parsed)&&
      parsed.Length==1+trainerTeams[opposingTrainer].Count*6&&parsed[0]==opposingTrainer)
    trainerValues=parsed;
   return changed||before!=opposingTrainer||mask!=fallenSlots;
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
  Action refreshTrainerView,refreshRouteIndex;
  sealed class GridState{
   internal int group,filter,sort,page;
   internal int exactSpecies;
   internal string query="";
   internal GridState Snapshot(){return (GridState)MemberwiseClone();}
  }
  sealed class GridEntry{
   internal int id,slot,score;
   internal string name,description,group;
  }
  string[][] dexEnglish;
  List<GridEntry> FindSpecies(GridState state){
   var results=new List<GridEntry>();
   bool nds=generation==4||generation==5;
   if(nds&&dexEnglish==null)dexEnglish=Array.ConvertAll(new[]{"species","abilities","moves"},n=>File.ReadAllLines(Resource(@"assets\gen3\"+n+"_en.txt")));
   string needle=state.query.Trim().TrimStart('#');
   // SearchKeyboard compares the beginning of a species name. Keep substring
   // lookup for move and ability descriptions and the GBA browser.
   Func<string,bool> contains=text=>nds&&state.filter==0?text.StartsWith(needle,StringComparison.OrdinalIgnoreCase):
    text.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0;
   Func<int,bool> alias=i=>nds&&i<dexEnglish[state.filter].Length&&contains(dexEnglish[state.filter][i]);
   foreach(var pair in book.pokemon){
    int dex=pair.Key;
    if(state.group==1&&!bookmarks.Contains(book.slot[dex]))continue;
    string title=species[dex-1]+(dex==386?FormSuffix(dex):"");
    string detail="";
    if(needle!=""){
     if(state.filter==0){
      if(!contains(title)&&!contains(dex.ToString("000"))&&!alias(dex-1))continue;
     }else if(state.filter==1){
      foreach(string token in pair.Value[6].Split(',')){
       int ability;
       if(int.TryParse(token,out ability)&&ability>0&&ability<=abilities.Length&&(contains(abilities[ability-1])||alias(ability-1))){
        detail=abilities[ability-1];break;
       }
      }
      if(detail=="")continue;
     }else{
      foreach(string token in pair.Value[5].Split(',')){
       var level=token.Split(':');
       int move;
       if(level.Length==2&&int.TryParse(level[1],out move)&&move>0&&move<moves.Length&&(contains(moves[move])||alias(move))){
        detail="Lv."+level[0]+"  "+moves[move];break;
       }
      }
      if(detail=="")continue;
     }
    }
    var values=Array.ConvertAll(pair.Value[4].Split(),int.Parse);
    int total=0;foreach(int value in values)total+=value;
    string description=title+"   BST "+total;
    if(state.sort>=3)description+="   "+IVNames[state.sort-3]+" "+values[state.sort-3];
    if(detail!="")description+="\n"+detail;
    results.Add(new GridEntry{id=dex,name=title,description=description,score=state.sort<3?total:values[state.sort-3]});
   }
   results.Sort((a,b)=>{
    int order=state.sort==0?0:state.sort==1?String.Compare(a.name,b.name,StringComparison.CurrentCultureIgnoreCase):
     b.score.CompareTo(a.score);
    return order==0?a.id.CompareTo(b.id):order;
   });
   return results;
  }
  bool MatchesTrainerMember(GridState state,int[] member,bool nds,Func<string,bool> contains){
   int dex=member[1];
   if(state.filter==1)return state.exactSpecies>0?dex==state.exactSpecies:contains(nds?RosterSpecies(member):species[dex-1]);
   if(state.filter==2){
    for(int m=5;m<member.Length;m++)if(HasMoveData(member[m])&&contains(moves[member[m]]))return true;
    return false;
   }
   if(state.filter!=3)return false;
   int variant;
   int[] profile;
   if(rosterForms.TryGetValue(member,out variant)&&formStats.TryGetValue(variant,out profile)){
    foreach(int ability in new[]{profile[4],profile[5],formHidden.ContainsKey(variant)?formHidden[variant]:0})
     if(ability>0&&ability<=abilities.Length&&contains(abilities[ability-1]))return true;
   }else foreach(string token in book.pokemon[dex][6].Split(',')){
    int ability;
    if(int.TryParse(token,out ability)&&ability>0&&ability<=abilities.Length&&contains(abilities[ability-1]))return true;
   }
   return false;
  }
  List<GridEntry> FindTrainers(GridState state){
   string needle=state.query.Trim().TrimStart('#');
   Func<string,bool> contains=value=>value.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0;
   var groupKeys=new[]{"","Rival","Gym","Elite4","Boss","Other"};
   var found=new List<GridEntry>();
   var seenIds=new HashSet<int>();
   foreach(var route in TrainerPages())foreach(var entry in route.entries){
    bool nds=entry[0]=="D";
    if(!nds&&(entry[0]!="T"||!CountTrainer(entry)))continue;
    int id=int.Parse(entry[2]);
    if(!seenIds.Add(id)||!trainerTeams.ContainsKey(id))continue;
    string group;
    if(!trainerGroups.TryGetValue(id,out group))group="Other";
    if(state.group>0&&(CubeStats||generation>=6?cubeClasses[state.group-1]:groupKeys[state.group])!=group)continue;
    string[] identity;
    string original=trainerIdentities.TryGetValue(id,out identity)?identity[4]+" "+identity[5]:"";
    string title=UI.English?entry[3].Replace('-',' '):entry[6];
    if(nds){
     title=entry[3]==""?route.title+" "+entry[10]:UI.English||entry[9]==""?entry[3]:entry[9];
     original=(UI.English?entry[4]:entry[8])+(entry[11]=="0"?"":"   ["+entry[11]+"]");
    }
    int picked=0;
    var team=trainerTeams[id];
    if(needle!=""){
     if(state.filter==0){
      if(state.query.TrimStart().StartsWith("#")?id.ToString()!=needle:!contains(entry[3].Replace('-',' '))&&!contains(title)&&!contains(original)&&id.ToString()!=needle&&
       !(nds?contains(entry[1])||contains(entry[7])||contains(entry[9])||contains(entry[4])||contains(entry[8]):contains(entry[6])))continue;
     }else{
      picked=-1;
      for(int i=0;i<team.Count;i++){
       if(!nds&&hideUnbeaten&&!Defeated(entry)&&!Fallen(id,i))continue;
       if(MatchesTrainerMember(state,team[i],nds,contains)){picked=i;break;}
      }
      if(picked<0)continue;
     }
    }
    int level=0;
    foreach(var member in team)level=Math.Max(level,member[2]);
    string desc=title+"  #"+id+"    Lv."+level+"\n"+(CubeStats||generation>=6?"":route.title+"\n")+original;
    found.Add(new GridEntry{id=id,group=group,name=title,slot=picked,score=level,description=desc});
   }
   found.Sort((a,b)=>{
    int order;
    if(state.sort==0){
     order=String.CompareOrdinal(a.group,b.group);
     if(order==0&&a.group!="Other")order=a.score.CompareTo(b.score);
    }else if(state.sort==1)order=String.Compare(a.name,b.name,StringComparison.CurrentCultureIgnoreCase);
    else order=state.sort==2?a.score.CompareTo(b.score):b.score.CompareTo(a.score);
    return order==0?a.id.CompareTo(b.id):order;
   });
   return found;
  }
  string[] MatchingEncounter(RoutePage route,string needle){
   if(route.encounterSearch==null){
    route.encounterSearch=new List<KeyValuePair<string[],string>>();
    foreach(var row in route.entries){
     if(row[0]!="W")continue;
     string text=species[int.Parse(row[3])-1]+" "+EncounterName(row[2])+" "+EncounterRestriction(row);
     route.encounterSearch.Add(new KeyValuePair<string[],string>(row,text));
    }
   }
   if(route.encounterSearch.Count==0)return null;
   var words=needle.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
   string[] fallback=null;
   foreach(var pair in route.encounterSearch){
    bool matches=true;
    foreach(string word in words){
     if(pair.Value.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0||
        route.title.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)continue;
     matches=false;break;
    }
    if(!matches)continue;
    // A condition can contain the species name too (Feebas Tile).
    // Prefer the actual species over another fish sharing the same tile.
    string pokemon=species[int.Parse(pair.Key[3])-1];
    if(needle.IndexOf(pokemon,StringComparison.OrdinalIgnoreCase)>=0)return pair.Key;
    if(fallback==null)fallback=pair.Key;
   }
   return fallback;
  }
  bool RouteMatches(RoutePage route,string needle){
   if(route.search.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0)return true;
   if(MatchingEncounter(route,needle)!=null)return true;
   if(route.localTeams!=null)
    foreach(var local in route.localTeams)
     foreach(var unit in trainerTeams[int.Parse(local[2])])
      if(species[unit[1]-1].IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0)return true;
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
   if(routes.Count!=0)return;
   if(generation>=6||CubeStats){ReadWildRoutes();return;}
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
      int trainerId=int.Parse(a[2]);
      trainerPortraits[trainerId]=Asset(@"trainerPortraits\"+badgeFamily+"_"+(a[3]==""?a[1]:a[3])+".png");
      trainerGroups[trainerId]=a[6]!=""?"Gym":a[1]=="Team Plasma"||a[1]=="N"||a[3]=="Archer"||
       a[3]=="Petrel"||a[3]=="Ghetsis"||a[3]=="N"?"Boss":a[3]=="Red"?"Other":
       a[1].StartsWith("Elite 4",StringComparison.Ordinal)?"Elite4":"Rival";
      string group=UI.English||a[7]==""?a[1]:a[7];
      if(route==null||route.title!=group){
       route=new RoutePage{title=group,search=a[1]+" "+a[7]};routes.Add(route);
      }
      route.entries.Add(a);route.search+=" "+a[2]+" "+a[3]+" "+a[4]+" "+a[8]+(a.Length>9?" "+a[9]:"");
     }else if(route!=null){
      // Ironmon marks each Route 119 rod with a zero-rate Feebas row.
      // Keep ordinary encounters intact and show the conditional pool separately.
      if(a[0]=="W"&&a[1]=="35"&&a[3]=="349"&&a[6]=="0.0"&&
         (gameGroup=="BPE"||gameGroup=="AXV"||gameGroup=="AXP")){
       string tile=a[2]+FeebasSuffix;
       var culture=System.Globalization.CultureInfo.InvariantCulture;
       foreach(var normal in route.entries.FindAll(e=>e[0]=="W"&&e[2]==a[2])){
        var other=(string[])normal.Clone();
        other[2]=tile;
        other[6]=(decimal.Parse(normal[6],culture)/2).ToString("0.##",culture);
        route.entries.Add(other);
       }
       a[2]=tile;a[6]="50";
      }
      route.entries.Add(a);
      if(a[0]!="W")route.search+=" "+a[2]+" "+a[6]+" "+a[3].Replace('-',' ');
     }
    }
   }
   ReadTrainerTeams();
   if(ds)ReadWildRoutes();
  }
  internal Func<string,string[],List<KeyValuePair<string,Func<bool>>>> encounterActions;
  internal static int[] NdsSelection(string[] entry,int preferred){
   var key=entry[2].Split(':');
   int period=key[1].Contains(preferred.ToString())?preferred:key[1][0]-'0';
   return new[]{int.Parse(key[0]),int.Parse(entry[1]),period,int.Parse(key[2]),int.Parse(entry[3])};
  }
  internal static IEnumerable<ListViewItem> LookupNds(string group,int dex,int preferred){
   string area=null;
   bool five=group.StartsWith("IR");
   foreach(var entry in WildRows(group)){
    if(entry[0]=="A"){area=UI.English?entry[1]:entry[2];continue;}
    if(area==null||entry[0]!="W"||int.Parse(entry[3])!=dex)continue;
    string method=NdsMethod(entry[2],five);
    string level=entry[4]==entry[5]?entry[4]:entry[4]+"–"+entry[5];
    yield return new ListViewItem(new[]{area,method,level}){
     Tag=NdsSelection(entry,preferred),
     ToolTipText=area+"   "+method+"   "+level};
   }
  }
  string EncounterName(string key){
   int section=key.IndexOf('\t');
   if(section>=0)return WildMethod(key.Substring(0,section))+" · "+key.Substring(section+1);
   return ds&&generation<6&&key.Contains(":")?NdsMethod(key,generation==5):WildMethod(key);
  }
  static string NdsMethod(string key,bool five){
    var parts=key.Split(':');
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
  const string FeebasSuffix=" · Feebas Tile";
  static string WildMethod(string key){
   const string scan="Island Scan · ";
   if(key.StartsWith(scan,StringComparison.Ordinal)){
    DayOfWeek day;
    if(Enum.TryParse(key.Substring(scan.Length),out day)&&Enum.IsDefined(typeof(DayOfWeek),day))
     return scan+System.Globalization.CultureInfo.GetCultureInfo(UI.English?"en-US":"zh-CN").DateTimeFormat.GetDayName(day);
   }
   if(key.EndsWith(FeebasSuffix,StringComparison.Ordinal))
    return WildMethod(key.Substring(0,key.Length-FeebasSuffix.Length))+UI.T(" · 丑丑鱼钓点",FeebasSuffix);
   if(key.StartsWith("SOS · ",StringComparison.Ordinal)||key.StartsWith("Sos From Bubbling Spot · ",StringComparison.Ordinal)){
    var parts=key.Split(new[]{" · "},StringSplitOptions.None);
    for(int i=1;i<parts.Length;i++){
     switch(parts[i]){
      case "Day":parts[i]=UI.T("白天","Day");break;
      case "Night":parts[i]=UI.T("夜晚","Night");break;
      case "Rain":parts[i]=UI.T("下雨","Rain");break;
      case "Hail":parts[i]=UI.T("冰雹","Hail");break;
      case "Sandstorm":parts[i]=UI.T("沙暴","Sandstorm");break;
     }
    }
    return String.Join(" · ",parts);
   }
   if(key=="Walking · Day"||key=="Walking · Night")
    return WildMethod("Walking")+" · "+(key=="Walking · Day"?UI.T("白天","Day"):UI.T("夜晚","Night"));
   int suffix=key.IndexOf(" · ",StringComparison.Ordinal);
   if(suffix>=0)return WildMethod(key.Substring(0,suffix))+key.Substring(suffix);
   switch(key){
    case "PokeSpot":return UI.T("宝可地点","PokeSpot");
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
  static IEnumerable<string[]> ShadowMoves(string group){
   string path=Asset("shadow"+group+".txt");
   if(!File.Exists(path))yield break;
   foreach(string line in File.ReadLines(path)){
    var row=line.Split('\t');
    int move;
    if(row.Length>=6&&int.TryParse(row[0],out move)&&move>=356&&move<=(group=="GC6"?356:373))yield return row;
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
    if(version==12||version==13)foreach(var row in ShadowMoves(version==12?"GC6":"GXX")){
     string key="M"+row[0];
     text[key]=english[key]=row.Length>=7&&row[6]!=""?row[6]:row[1];
    }
   }
  }
  DexBook book;
  // Only main-screen rows have a live PP slot. History uses the original move table.
  ToolTip moveGrid;
  int gridMove,gridType;
  string gridDescription,gridPP,gridPower,gridAccuracy;
  void HideMoveGrid(){
   if(gridMove==0)return;
   gridMove=0;gridDescription=gridPP=gridPower=gridAccuracy=null;
   if(IsHandleCreated)moveGrid.Hide(this);
   moveGrid.SetToolTip(this,"");
  }
  void SetMoveGrid(int id,string message,int row=-1){
   if(!HasMoveData(id)){HideMoveGrid();return;}
   // A history entry has no live user or PP slot, even if its ID matches a current move.
   var user=row>=0?ViewedMember:null;
   var fields=info[id-1].Split();
   int type=user==null?Array.IndexOf(types,fields[0]):MoveElement(id,user,fields[0]);
   if(type<0)type=types.Length-1;
   string pp=user==null?fields[2]:ScreenPP(user,row,fields[2]);
   string power=user==null?ListedBasePower(id,fields[1]):MovePower(id,user,row,fields[1]);
   string accuracy=user==null?(fields[3]=="0"?"—":fields[3]):MoveAccuracy(id,user,fields[3]);
   if(tip.GetToolTip(this).Length!=0)tip.SetToolTip(this,"");
   if(moveGrid==null){
    moveGrid=new ToolTip{OwnerDraw=true,UseAnimation=false,UseFading=false,AutoPopDelay=30000};
    moveGrid.Popup+=(o,e)=>{
     if(gridMove==0)e.Cancel=true;
     else e.ToolTipSize=MoveGridLayout(null);
    };
    moveGrid.Draw+=(o,e)=>MoveGridLayout(e.Graphics);
   }
   if(gridMove==id&&gridDescription==message&&gridType==type&&gridPP==pp&&gridPower==power&&gridAccuracy==accuracy)return;
   HideMoveGrid();
   gridMove=id;gridDescription=message;
   gridType=type;gridPP=pp;gridPower=power;gridAccuracy=accuracy;
   moveGrid.SetToolTip(this,message);
  }
  string ListedBasePower(int id,string value){
   return PowerMarker(id)??(value=="0"?"—":value);
  }
  Size MoveGridLayout(Graphics g){
   if(gridMove==0)return Size.Empty;
   int width=Math.Min(352,Math.Max(280,Width-8));
   var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl;
   using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel)){
    int height=TextRenderer.MeasureText(gridDescription,font,new Size(width-18,32767),flags).Height;
    var size=new Size(width,height+39);
    if(g==null)return size;
    bool previous=drawingPartyTheme;
    drawingPartyTheme=PreparePartyTheme();
    try{
     int type=gridType,category=DamageClass(gridMove,type);
     Color ink=PanelColor("FFFFFF");
     g.Clear(PanelColor("212123"));
     using(var pen=new Pen(PanelColor("97979C"))){
      g.DrawRectangle(pen,0,0,width-1,size.Height-1);
      g.DrawLine(pen,7,25,width-8,25);
     }
     Action<string,int,int,Color> header=(s,x,w,c)=>TextRenderer.DrawText(g,s,font,new Rectangle(x,3,w,20),c,
      TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
     if(category!=0)PixelIcon(g,category==1?physicalIcon:specialIcon,8,10,category==1?"physical":"special");
     else PixelIcon(g,statusMoveIcon,8,10,"FFFFFF");
     if(type>=0&&!DrawTypeIcon(g,type,29,7)){
      using(var brush=new SolidBrush(PanelColor(colors[type])))g.FillRectangle(brush,22,5,45,16);
      header(typeNames[type],22,45,PanelColor("121212"));
     }
     int col=(width-72)/3;
     header("PP "+gridPP,70,col,ink);
     // Split values are already listed by target below the header.
     header(UI.T("威力 ","Pow ")+(gridPower.Contains("/")?"↓":gridPower),70+col,col,ink);
     header(UI.T("命中 ","Acc ")+(gridAccuracy.Contains("/")?"↓":gridAccuracy),70+2*col,col,ink);
     TextRenderer.DrawText(g,gridDescription,font,new Rectangle(9,30,width-18,height),ink,flags);
    }finally{drawingPartyTheme=previous;}
    return size;
   }
  }
  static readonly byte[] statusMoveIcon={56,68,130,254,130,68,56};
  string MoveDetails(int id){
   if(id<1||id>moveFlags.Length)return "";
   int flags=moveFlags[id-1],priority=(flags>>1)-8;
   return "Contact "+((flags&1)!=0?"Yes":"No")+(priority==0?"":"   Priority "+priority.ToString("+0;-0",System.Globalization.CultureInfo.InvariantCulture));
  }
  static readonly Lazy<Dictionary<int,string>> emeraldNotes=new Lazy<Dictionary<int,string>>(()=>IronmonText("A","sdescriptionEmerald"));
  static readonly Lazy<Dictionary<int,string>> ironmonMoves=new Lazy<Dictionary<int,string>>(()=>IronmonText("M","ssummary"));
  static Dictionary<int,string> IronmonText(string prefix,string field){
   var notes=new Dictionary<int,string>();
   using(var zip=new GZipStream(File.OpenRead(Asset("api3.gz")),CompressionMode.Decompress))
   using(var reader=new StreamReader(zip)){
    string line;
    while((line=reader.ReadLine())!=null){
     if(!line.StartsWith(prefix,StringComparison.Ordinal))continue;
     var fields=line.Split('\t');
     int at=Array.IndexOf(fields,field);
     int key;
     if(at>0&&at+1<fields.Length&&fields[at+1].Length>1&&int.TryParse(fields[0].Split(' ')[0].Substring(1),out key))
      notes[key]=fields[at+1].Substring(1);
    }
   }
   return notes;
  }
  static readonly Lazy<Dictionary<int,string>> ironmonAbilities=new Lazy<Dictionary<int,string>>(()=>IronmonText("A","sdescription"));
  static readonly Lazy<string[]> moveNotes4=NoteTable("move",4),moveNotes5=NoteTable("move",5);
  static readonly Lazy<string[]> abilityNotes4=NoteTable("ability",4),abilityNotes5=NoteTable("ability",5);
  static readonly Lazy<string[]> itemNotes4=NoteTable("item",4),itemNotes5=NoteTable("item",5);
  static Lazy<string[]> NoteTable(string kind,int gen){
   return new Lazy<string[]>(()=>{
    using(var zip=new GZipStream(File.OpenRead(Asset(kind+"_notes"+gen+".gz")),CompressionMode.Decompress))
    using(var reader=new StreamReader(zip))return reader.ReadToEnd().Split('\n');
   });
  }
  string NoteSource{get{return GbaTracker?"Ironmon":"ndstracker";}}
  string TrackerNote(string kind,int id){
   if(kind=="I"&&NdsRows&&id>0){
    var notes=(generation==4?itemNotes4:itemNotes5).Value;
    return id<=notes.Length?notes[id-1]:"";
   }
   if(id<1||(kind!="M"&&kind!="A"))return "";
   bool move=kind=="M";
   if(NdsRows){
    var table=move?(generation==4?moveNotes4:moveNotes5):(generation==4?abilityNotes4:abilityNotes5);
    return id<=table.Value.Length?table.Value[id-1]:"";
   }
   string summary;
   return GbaTracker&&(move?ironmonMoves:ironmonAbilities).Value.TryGetValue(id,out summary)?summary:"";
  }
  string EmeraldNote(int id){
   string original;
   if(gameGroup!="BPE"||!emeraldNotes.Value.TryGetValue(id,out original))return "";
   if(UI.English)return original;
   switch(id){
    case 1:return "在对战金字塔中，遇敌率只降低 25%。";
    case 8:return "位于队首时，沙暴中的遇敌率降低 50%。";
    case 9:case 42:return "位于队首时，若当地有"+(id==9?"电":"钢")+"属性宝可梦，有 50% 的概率优先遇到该属性。";
    case 14:return "更容易遇到携带道具的野生宝可梦。";
    case 21:case 60:return "钓鱼时更容易有宝可梦上钩。";
    case 22:case 51:return "位于队首时，若野生宝可梦比它低至少 5 级，有 50% 的概率避免这次遇敌。";
    case 28:return "位于队首时，有 50% 的概率让野生宝可梦的性格与它相同。";
    case 31:return "位于队首时，已登记的训练家打来电话的频率翻倍。";
    case 40:case 49:return "蛋的孵化时间减半。";
    case 46:case 55:case 72:return "位于队首时，有 50% 的概率让野生宝可梦以该处可出现的最高等级出现。";
    case 52:return "在野外使用居合斩时，割草范围的半径增加一格。";
    case 53:return "捡到的道具随自身等级或对战金字塔的层数而变化。";
    case 56:return "位于队首时，若性别允许，有 2/3 的概率让野生宝可梦与它性别相反。";
    case 68:return "在野外更常听到野生宝可梦的叫声。";
    case 71:return "遇敌率提高 100%。";
    case 73:return "位于队首时，遇敌率降低 50%。";
    default:return original;
   }
  }
  static void AppendHintLines(List<string> lines,string text,int limit,bool original){
   while(text.Length>limit){
    int cut=original?text.LastIndexOf(' ',limit):limit;
    if(cut<=0)cut=limit;
    if(char.IsHighSurrogate(text[cut-1]))cut--;
    lines.Add(text.Substring(0,cut));
    text=text.Substring(cut).TrimStart();
   }
   lines.Add(text);
  }
  string DexHint(string kind,int id,string fallback){return BuildDexHint(kind,id,fallback,false);}
  string BuildDexHint(string kind,int id,string fallback,bool wrapInGrid){
   if(id<=0)return fallback;
   if(book==null)book=new DexBook(dexVersion,stats);
   string text;
   if(!book.text.TryGetValue(kind+id,out text)||String.IsNullOrWhiteSpace(text))return fallback;
   string name=kind=="M"?CaptureMove(id):id<=abilities.Length?abilities[id-1]:"";
   bool original=UI.English||text==book.english[kind+id];
   string source=!original&&generation<7?"  ·  第七世代说明":"";
   var lines=new List<string>{name+source};
   if(kind=="M"){string details=MoveDetails(id);if(details!="")lines.Add(details);}
   int limit=wrapInGrid?int.MaxValue:original?52:26;
   AppendHintLines(lines,text,limit,original);
   string summary=TrackerNote(kind,id);
   if(summary!=""&&summary!=book.english[kind+id])AppendHintLines(lines,NoteSource+" · "+summary,wrapInGrid?int.MaxValue:52,true);
   string extra=kind=="A"?EmeraldNote(id):"";
   if(extra!="")lines.Add(UI.T("绿宝石","In Emerald")+Environment.NewLine+extra);
   lines.Add(fallback);
   return String.Join(Environment.NewLine,lines);
  }
  // NDS HoverFrameFactory: omit neutral types and list weaknesses first.
  ToolTip defenseGrid;
  Point? defensePointer;
  void HideDefenseGrid(){
   defensePointer=null;
   if(defenseGrid==null||defenseGrid.GetToolTip(this).Length==0)return;
   if(IsHandleCreated)defenseGrid.Hide(this);
   defenseGrid.SetToolTip(this,"");
  }
  bool DefenseHover(int hit,Point pos){
   if(!NdsRows||page!=ViewPage.Home||ViewedMember==null||dexPanel!=null||hit!=20&&hit!=22)return false;
   Point point=BodyPoint(pos.X,pos.Y);
   return hit!=20||point.X<22||point.X>=48||point.Y>=48||Status(ViewedMember)==0;
  }
  void SetDefenseGrid(int hit,Point pos){
   string hint=DefenseHint(ViewedMember)+Environment.NewLine+pages[hit-20];
   if(tip.GetToolTip(this).Length!=0)tip.SetToolTip(this,"");
   if(defenseGrid==null){
    defenseGrid=new ToolTip{OwnerDraw=true,UseAnimation=false,UseFading=false,AutoPopDelay=30000};
    defenseGrid.Popup+=(o,e)=>{
     if(!defensePointer.HasValue||ViewedMember==null)e.Cancel=true;
     else e.ToolTipSize=DefenseGridLayout(null,ViewedMember);
    };
    defenseGrid.Draw+=(o,e)=>{if(ViewedMember!=null)DefenseGridLayout(e.Graphics,ViewedMember);};
   }
   defensePointer=pos;
   if(defenseGrid.GetToolTip(this)!=hint)defenseGrid.SetToolTip(this,hint);
  }
  void RefreshDefenseGrid(){
   if(!defensePointer.HasValue)return;
   var p=defensePointer.Value;
   int hit=Hit(p.X,p.Y);
   if(DefenseHover(hit,p))SetDefenseGrid(hit,p);
   else HideDefenseGrid();
  }
  Size DefenseGridLayout(Graphics g,long[] mon){
   var groups=DefenseGroups(mon,MemberData(mon));
   groups.Remove(1);
   int rows=0;
   foreach(var list in groups.Values)rows+=(list.Count+2)/3;
   var size=new Size(204,30+Math.Max(1,rows)*19+groups.Count*3);
   if(g==null)return size;
   bool previous=drawingPartyTheme;
   drawingPartyTheme=PreparePartyTheme();
   try{
    using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel))
    using(var pen=new Pen(PanelColor("97979C"))){
     g.Clear(PanelColor("212123"));
     g.DrawRectangle(pen,0,0,size.Width-1,size.Height-1);
     var flags=TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
     Action<string,Rectangle,string> text=(s,r,c)=>TextRenderer.DrawText(g,s,font,r,PanelColor(c),flags|TextFormatFlags.HorizontalCenter);
     text(DefenseHint(mon).Split(new[]{Environment.NewLine},StringSplitOptions.None)[0],new Rectangle(4,1,196,21),"FFE464");
     g.DrawLine(pen,5,22,198,22);
     int y=26;
     if(groups.Count==0)text(UI.T("所有属性均为等倍","All types deal neutral damage"),new Rectangle(2,y,200,18),"FFFFFF");
     var keys=new List<double>(groups.Keys);
     keys.Reverse();
     foreach(double factor in keys){
      var list=groups[factor];
      text(factor.ToString("0.###")+"×",new Rectangle(3,y,49,16),factor>1?"FF6161":"7CF65A");
      for(int i=0;i<list.Count;i++){
       int type=list[i],x=54+i%3*49,top=y+i/3*19;
       if(DrawTypeIcon(g,type,x+7,top+2))continue;
       var rect=new Rectangle(x,top,45,16);
       using(var brush=new SolidBrush(PanelColor(colors[type])))g.FillRectangle(brush,rect);
       text(typeNames[type],rect,"121212");
      }
      y+=((list.Count+2)/3)*19+3;
     }
    }
   }finally{drawingPartyTheme=previous;}
   return size;
  }
  string DefenseHint(long[] mon){
   var meta=MemberData(mon);
   int skill=EffectiveAbility(mon);
   var groups=DefenseGroups(mon,meta);
   groups.Remove(1);
   return DefenseSummary(species[meta[0]-1]+MemberSuffix(mon)+" · "+
    (includeAbility&&skill>0&&skill<=abilities.Length?abilities[skill-1]:UI.T("仅看属性","Types only")),groups);
  }
  // Both the dex portrait hover and the defense page show intrinsic types.
  // They must not inherit the live party's passive ability or type overrides.
  SortedDictionary<double,List<int>> DexDefenseGroups(int[] profile){
   var groups=new SortedDictionary<double,List<int>>();
   for(int attack=0;attack<(generation<6?17:18);attack++){
    double factor=Factor(attack,profile[2]);
    if(profile[2]!=profile[3])factor*=Factor(attack,profile[3]);
    if(factor==1)continue;
    if(!groups.ContainsKey(factor))groups.Add(factor,new List<int>());
    groups[factor].Add(attack);
   }
   return groups;
  }
  string DexDefenseHint(string title,int[] profile){
   return DefenseSummary(title+" · "+UI.T("仅看属性","Types only"),DexDefenseGroups(profile));
  }
  string DefenseSummary(string title,SortedDictionary<double,List<int>> groups){
   var lines=new List<string>{title};
   foreach(var group in groups){
    string tag=group.Key==0?UI.T("免疫","Immune"):group.Key>1?UI.T("弱点","Weak"):UI.T("抵抗","Resists");
    lines.Insert(1,tag+" ×"+group.Key.ToString("0.###")+"   "+String.Join("  ",group.Value.ConvertAll(type=>typeNames[type])));
   }
   if(groups.Count==0)lines.Add(UI.T("所有属性均为等倍","All types deal neutral damage"));
   return String.Join(Environment.NewLine,lines);
  }
  int headerDex,headerLevel,upcoming;
  readonly List<int> moveLevels=new List<int>();
  string learnedHeader,learnedCount,levelHint;
  readonly List<int> upcomingMoves=new List<int>();
  bool jumpToLevels,jumpToEvolution;
  int jumpToForm;
  // ndstracker MoveUtils.calculateLevelRangeOfMove: a fifth move displaces
  // the oldest one. A second occurrence has its own interval.
  static IEnumerable<string> MoveWindows(string learned,int move){
   var rows=learned.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
   string suffix=":"+move;
   for(int i=0;i<rows.Length;i++){
    if(!rows[i].EndsWith(suffix,StringComparison.Ordinal))continue;
    int start=int.Parse(rows[i].Split(':')[0]);
    int end=i+4<rows.Length?Math.Max(start,int.Parse(rows[i+4].Split(':')[0])-1):100;
    yield return "Lv. "+start+" – "+end;
   }
  }
  string AbilityCount(int key){
   int[] data;
   string[] values=formStats.TryGetValue(key,out data)?
    new[]{data[4].ToString(),data[5].ToString(),formHidden[key].ToString()}:book.pokemon[key][6].Split(',');
   var unique=new HashSet<int>();
   foreach(string value in values){
    int ability;
    if(int.TryParse(value,out ability)&&ability>0)unique.Add(ability);
   }
   return unique.Count==1?UI.T("唯一特性","Only ability"):UI.T("特性 1 / ","1 of ")+unique.Count;
  }
  static int TrainerIconSize(int width,int count){return Math.Max(1,Math.Min(28,(width-108)/count));}
  static void BindDexResults(ListBox list,Action<int> open,Action<int,Point> click=null){
   list.MouseClick+=(o,e)=>{
    int index=list.IndexFromPoint(e.Location);
    if(e.Button!=MouseButtons.Left||index<0)return;
    if(click==null)open(index);else click(index,e.Location);
   };
   list.KeyDown+=(o,e)=>{
    if(e.KeyCode!=Keys.Enter||list.SelectedIndex<0)return;
    e.SuppressKeyPress=true;
    open(list.SelectedIndex);
   };
  }
  void OpenMemberDex(long[] mon){
   if(mon==null){OpenDex("P",0);return;}
   int previous=jumpToForm;
   jumpToForm=PortraitKey(mon);
   try{OpenDex("P",MemberData(mon)[0]);}
   finally{jumpToForm=previous;}
  }
  ToolTip levelGrid;
  const int LevelColumns=8,LevelCell=27,LevelRow=21;
  Size LevelGridSize(){
   return new Size(LevelColumns*LevelCell+12,48+LevelRow*((moveLevels.Count+LevelColumns-1)/LevelColumns+upcomingMoves.Count));
  }
  void DrawLevelGrid(Graphics g){
   Size size=LevelGridSize();
   bool oldTheme=drawingPartyTheme;
   drawingPartyTheme=PreparePartyTheme();
   try{
    Color box=PanelColor("212123"),border=PanelColor("97979C"),ink=PanelColor("FFFFFF"),reached=PanelColor("FF6161");
    using(var fill=new SolidBrush(box))
    using(var pen=new Pen(border))
    using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel)){
     g.FillRectangle(fill,0,0,size.Width,size.Height);
     g.DrawRectangle(pen,0,0,size.Width-1,size.Height-1);
     var flags=TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
     TextRenderer.DrawText(g,UI.T("学习等级","Move levels")+"   "+learnedCount,font,new Rectangle(0,0,size.Width,24),ink,flags);
     for(int i=0;i<moveLevels.Count;i++){
      int x=6+i%LevelColumns*LevelCell,y=24+i/LevelColumns*LevelRow;
      g.DrawRectangle(pen,x,y,LevelCell,LevelRow);
      TextRenderer.DrawText(g,moveLevels[i].ToString(),font,new Rectangle(x,y,LevelCell,LevelRow),moveLevels[i]<=headerLevel?reached:ink,flags);
     }
     int nextY=size.Height-23-LevelRow*upcomingMoves.Count;
     foreach(int move in upcomingMoves){
      TextRenderer.DrawText(g,"Lv."+upcoming+"   "+moves[move],font,new Rectangle(5,nextY,size.Width-10,LevelRow),PanelColor("FFE464"),flags|TextFormatFlags.EndEllipsis);
      nextY+=LevelRow;
     }
     TextRenderer.DrawText(g,hover==26?pages[6]:UI.T("点击查看升级招式","Click for level-up moves"),font,new Rectangle(0,size.Height-23,size.Width,22),ink,flags);
    }
   }finally{drawingPartyTheme=oldTheme;}
  }
  void HideLevelGrid(){
   if(levelGrid!=null&&levelGrid.GetToolTip(this).Length>0)levelGrid.SetToolTip(this,"");
  }
  string LevelHoverText(){
   if(hover!=26)return levelHint;
   return levelHint.Substring(0,levelHint.LastIndexOf('\n')+1)+pages[6];
  }
  bool ShowLevelGrid(){
   if(!NdsRows||!IsLevelHover(hover)||ViewedMember==null||moveLevels.Count==0)return false;
   if(levelGrid==null){
    levelGrid=new ToolTip{OwnerDraw=true,UseAnimation=false,UseFading=false};
    levelGrid.Popup+=(o,e)=>e.ToolTipSize=LevelGridSize();
    levelGrid.Draw+=(o,e)=>DrawLevelGrid(e.Graphics);
   }
   string text=LevelHoverText();
   if(levelGrid.GetToolTip(this)!=text)levelGrid.SetToolTip(this,text);
   return true;
  }
  string LevelUpData(int dex){
   if(book==null)book=new DexBook(dexVersion,stats);
   string[] row;
   string learned;
   if(!formLevels.TryGetValue(dex,out learned)&&book.pokemon.TryGetValue(dex,out row))learned=row[5];
   return learned;
  }
  void LearnHeader(int dex,int level){
   if(headerDex==dex&&headerLevel==level)return;
   string learned=LevelUpData(dex);
   headerDex=dex;headerLevel=level;upcoming=0;moveLevels.Clear();upcomingMoves.Clear();
   var levels=new List<string>();
   int reached=0;
   if(learned!=null){
    foreach(var pair in learned.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries)){
     var fields=pair.Split(':');
     int at=int.Parse(fields[0]);
     if(at==0)continue;
     if(at<=level)reached++;
     else{
      if(upcoming==0||at<upcoming){upcoming=at;upcomingMoves.Clear();}
      int move;
      if(at==upcoming&&fields.Length>1&&int.TryParse(fields[1],out move)&&move>0&&move<moves.Length&&!upcomingMoves.Contains(move))
       upcomingMoves.Add(move);
     }
     moveLevels.Add(at);
     levels.Add(at.ToString());
    }
   }
   learnedCount=reached+"/"+levels.Count;
   learnedHeader=UI.T("招式","Moves")+"  "+learnedCount;
   levelHint=levels.Count==0?UI.T("没有升级招式","No level-up moves"):UI.T("学习等级","Move levels");
   for(int i=0;i<levels.Count;i++)levelHint+=(i%8==0?"\n":"  ")+levels[i];
   foreach(int move in upcomingMoves)levelHint+="\nLv."+upcoming+"   "+moves[move];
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
  // Location updates promote one route to the front, even while a detail is open.
  sealed class DexListPosition{
   readonly int selected,top,selectedRoute,topRoute;
   readonly bool focused;
   public DexListPosition(ListBox list){
    selected=list.SelectedIndex;top=list.TopIndex;focused=list.Focused;
    var ids=list.Tag as List<int>;
    if(ids==null)return;
    if(selected>=0&&selected<ids.Count)selectedRoute=ids[selected];
    if(top>0&&top<ids.Count)topRoute=ids[top];
   }
   public void Restore(ListBox list,bool returning){
    if(list==null||list.Items.Count==0)return;
    var ids=list.Tag as List<int>;
    int index=ids!=null&&selectedRoute>0?ids.IndexOf(selectedRoute):selected;
    int first=ids!=null&&topRoute>0?ids.IndexOf(topRoute):top;
    if(index>=0&&index<list.Items.Count)list.SelectedIndex=index;
    if(returning&&(focused||list.Name=="DexIndex"&&index>=0))list.Focus();
    list.TopIndex=Math.Max(0,Math.Min(first,list.Items.Count-1));
   }
  }
  Panel dexPanel;
  Action dexBack;
  Action<int> dexPage;
  void OpenDex(string kind,int selected){OpenFilteredDex(kind,selected,null);}
  void OpenFilteredDex(string kind,int selected,string methodFilter){
   OpenDexAt(kind,selected,methodFilter,0);
  }
  void OpenDexAt(string kind,int selected,string methodFilter,int memberIndex){
   OpenDexPage(kind,selected,methodFilter,memberIndex,null);
  }
  void OpenWildRoute(int dex,int level,string method){
   if(currentRoute<=0||currentRoute>routes.Count)return;
   string[] match=null;
   foreach(var entry in routes[currentRoute-1].entries){
    int low,high;
    if(entry.Length<6||entry[0]!="W"||entry[3]!=dex.ToString()||
       method!=null&&entry[2]!=method||!int.TryParse(entry[4],out low)||
       !int.TryParse(entry[5],out high)||level<low||level>high)continue;
    if(match!=null){match=null;break;}
    match=entry;
   }
   OpenDexPage("R",currentRoute,match==null?method:match[2],0,match);
  }
  void OpenFoeRoute(long[] foe){
   int dex=int.Parse(stats[foe[0]-1].Split()[0]),level=(int)foe[2];
   OpenWildRoute(dex,level,GbaTracker?WildRouteMethod(dex,level):null);
  }
  void OpenDexPage(string kind,int selected,string methodFilter,int memberIndex,string[] initialEncounter){
   if(dexPanel!=null)return;
   ReadRoutes();
   if(book==null)book=new DexBook(dexVersion,stats);
   if(kind=="F"){if(!formLevels.ContainsKey(selected)){kind="P";selected=0;}}
   else if(kind=="W"){if(selected<1||!book.pokemon.ContainsKey(selected)||EncountersFor(selected)==null)selected=0;}
   else if(kind=="T"){if(!trainerTeams.ContainsKey(selected)){kind="R";selected=0;}}
   else if(selected<1||(kind=="R"?selected>routes.Count:kind=="P"?!book.pokemon.ContainsKey(selected):!book.text.ContainsKey(kind+selected)))selected=0;
   ReadMachines();
   bool showRanks=false;
   var host=dexPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor,ForeColor=Color.White};
   var pixel=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);host.Font=pixel;
   host.Disposed+=(o,e)=>{refreshTrainerView=null;refreshRouteIndex=null;dexBack=null;dexPage=null;pixel.Dispose();dexPanel=null;};
   Controls.Add(host);host.BringToFront();
   var active=Color.FromArgb(63,66,78);
   var normal=Color.FromArgb(36,36,40);
   var gold=Color.FromArgb(255,217,96);
   var muted=Color.FromArgb(186,192,203);
   var link=Color.FromArgb(147,209,253);
   var backStack=new Stack<Action>();
   int routeDisplay=1;
   string[] highlightedEncounter=initialEncounter;
   var lastEncounterBySpecies=new Dictionary<int,string[]>();
   var routeFilters=new Dictionary<int,string>();
   if(methodFilter!=null)routeFilters[selected]=methodFilter;
   var trainerGrid=new GridState();
   bool ndsDex=generation==4||generation==5;
   var appearanceChoice=new Dictionary<int,int>();
   var pokemonGrid=new GridState{sort=ndsDex?1:0};
   string dexOwner=recordFile;
   Action<int> turnGrid=null;
   Action refreshGrid=null;
   var trainerPicks=new Dictionary<int,int>();
   var trainerBranches=new Dictionary<RoutePage,string>();
   int branchSeen=branchRevision;
   bool allBranches=false;
   if(kind=="T"&&memberIndex>=0&&memberIndex<trainerTeams[selected].Count)trainerPicks[selected]=memberIndex;
   var body=new Panel{AutoScroll=true,Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom};
   body.SetBounds(0,32,host.Width,host.Height-32);host.Controls.Add(body);
   Action back=()=>{if(backStack.Count==0)host.Dispose();else backStack.Pop()();};
   dexBack=back;
   dexPage=step=>{
    if(turnGrid!=null){turnGrid(step);return;}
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
   var query=new Dictionary<string,string>{{"P",""},{"M",""},{"A",""},{"R",""},{"W",""}};
   Action<string,int> render=null;
   // Preserve the order of the overview that opened this detail, even across nested links.
   List<int> detailOrder=null,overviewOrder=null;
   GridState trainerSearch=null;
   Action<string,int> go=(k,id)=>{
    var oldOrder=detailOrder;
    string previousOwner=recordFile;
    detailOrder=kind==k&&selected==0&&id>0?overviewOrder:null;
    var previousTrainers=trainerGrid.Snapshot();
    var oldTrainerSearch=trainerSearch;
    trainerSearch=GbaTracker&&kind=="J"&&k=="T"&&trainerGrid.filter!=0?previousTrainers:null;
    var previousPokemon=pokemonGrid.Snapshot();
    string prev=kind;int old=selected;int pos=-body.AutoScrollPosition.Y;
    int oldSlot;
    trainerPicks.TryGetValue(old,out oldSlot);
    if(k=="J"&&prev=="P"&&old>0)
     trainerGrid=new GridState{filter=1,query=species[old-1],exactSpecies=old};
    string search;query.TryGetValue(prev,out search);
    var positions=new Dictionary<string,DexListPosition>();
    foreach(Control child in body.Controls){
     var list=child as ListBox;
     if(list!=null&&list.Name.Length>0)
      positions[list.Name]=new DexListPosition(list);
    }
    backStack.Push(()=>{
     detailOrder=oldOrder;
     if(ndsDex&&prev=="P"&&old>0&&oldOrder!=null&&previousPokemon.group==1&&previousOwner!=recordFile)
      detailOrder=FindSpecies(previousPokemon).ConvertAll(hit=>hit.id);
     trainerSearch=oldTrainerSearch;
     if(prev=="T")trainerPicks[old]=oldSlot;
     if(prev=="J"||k=="J")trainerGrid=previousTrainers;
     if(prev=="P"&&old==0)pokemonGrid=previousPokemon;
     if(old==0&&search!=null)query[prev]=search;
     render(prev,old);
     foreach(var entry in positions)entry.Value.Restore(body.Controls[entry.Key] as ListBox,true);
     body.AutoScrollPosition=new Point(0,pos);
    });
    render(k,id);
   };
   Action<int,string[]> openEncounter=(destination,encounter)=>{
    string before;
    bool restore=routeFilters.TryGetValue(destination,out before);
    var previousEncounter=highlightedEncounter;
    int previousDisplay=routeDisplay;
    highlightedEncounter=encounter;
    if(routeDisplay==0)routeDisplay=1;
    routeFilters[destination]=encounter[2];
    go("R",destination);
    var returnToMatches=backStack.Pop();
    backStack.Push(()=>{
     highlightedEncounter=previousEncounter;
     routeDisplay=previousDisplay;
     if(restore)routeFilters[destination]=before;else routeFilters.Remove(destination);
     returnToMatches();
    });
   };
   Func<string,int,string> name=(k,i)=>k=="R"?routes[i-1].title:k=="P"?species[i-1]+(i==386?FormSuffix(i):""):k=="A"?abilities[i-1]:moves[i];
   var keys=routes.Count==0?new[]{"P","M","A"}:new[]{"P","M","A","R"};
   var titles=new[]{UI.T("宝可梦","Pokémon"),UI.T("招式","Moves"),UI.T("特性","Abilities"),UI.T("道路","Routes")};
   int unit=(host.Width-50)/keys.Length;
   for(int i=0;i<keys.Length;i++){
    string key=keys[i];
    tabs[key]=button(host,titles[i],i*unit,0,unit-1,()=>{if(kind!=key||selected!=0)go(key,0);});
    tabs[key].Name="DexTab"+key;
   }
   var exit=button(host,"×",keys.Length*unit,0,host.Width-keys.Length*unit,back);
   Action layoutTabs=()=>{
    int backWidth=UI.English?42:50;
    int available=host.Width-backWidth,total=0,left=0;
    var desired=Array.ConvertAll(keys,key=>TextRenderer.MeasureText(tabs[key].Text,tabs[key].Font,
     Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width);
    foreach(int pixels in desired)total+=pixels;
    int extra=available-total;
    for(int i=0;i<keys.Length;i++){
     var tab=tabs[keys[i]];
     int cell=desired[i]+extra*(i+1)/keys.Length-extra*i/keys.Length;
     tab.SetBounds(left,0,Math.Max(1,cell-1),28);left+=cell;
    }
    exit.SetBounds(available,0,backWidth,28);
   };
   host.Resize+=(o,e)=>layoutTabs();
   layoutTabs();
   render=(k,id)=>{
    refreshRouteIndex=null;turnGrid=null;refreshGrid=null;
    if(branchSeen!=branchRevision){
     trainerBranches.Clear();allBranches=false;branchSeen=branchRevision;
    }
    kind=k;selected=id;
    reset();
    exit.Text=backStack.Count>0?UI.T("返回","Back"):"×";
    string tabKey=k=="J"||k=="T"||k=="W"?"R":k=="G"?"M":k=="L"||k=="H"||k=="F"||k=="D"||k=="V"?"P":k;
    foreach(var tab in tabs){tab.Value.BackColor=tab.Key==tabKey?active:normal;tab.Value.ForeColor=tab.Key==tabKey?gold:Color.White;}
    int width=body.Width-26;
    bool dsGrid=k=="P"&&id==0&&ndsDex;
    bool speciesGrid=k=="P"&&id==0&&(hoenn||kanto||dsGrid);
    if(id==0&&!speciesGrid){
     var field=new TextBox{Name="DexQuery",BorderStyle=BorderStyle.FixedSingle,BackColor=normal,ForeColor=Color.White,Text=query[k]};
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
      button(body,UI.T("遇敌查询","Encounters"),6,0,90,()=>{
       if(CubeStats||generation>=6)go("W",0);
       else FindWild(FindForm(),gameGroup);
      }).Name="RouteLookup";
      if((hoenn||kanto||ds||CubeStats)&&trainerTeams.Count>0){
       button(body,UI.T("训练家","Trainers"),98,0,76,()=>go("J",1)).Name="TrainerLookup";
       field.SetBounds(180,3,body.Width-187,24);
      }
     }
     if(k=="M"&&trainerTeams.Count>0&&GymMachines()!=null){
      hint.Hide();
      button(body,UI.T("道馆奖励","Gym TMs"),6,0,86,()=>go("G",1)).Name="GymRewards";
     }
     var ids=new List<int>();
     list.Tag=ids;
     Action filter=()=>{
      query[k]=field.Text;string needle=field.Text.Trim().TrimStart('#');
      list.BeginUpdate();list.Items.Clear();ids.Clear();
      int max=routeList?routes.Count:k=="P"||k=="W"?book.pokemon.Count:k=="M"?Math.Min(info.Length,moves.Length-1):abilities.Length;
      for(int i=1;i<=max;i++){
       if(k=="W"&&EncountersFor(i)==null)continue;
       if(!routeList&&(k=="P"||k=="W"?!book.pokemon.ContainsKey(i):!book.text.ContainsKey(k+i)))continue;
       string text=i.ToString("000")+"   "+name(k=="W"?"P":k,i);
       if(routeList){
        var route=routes[i-1];
        if(route.fieldPage&&route.localTeams==null&&i!=currentRoute)continue;
        if(!RouteMatches(route,needle))continue;
        text=route.title;
        if(ds&&route.entries.Count!=0)
         text=(route.entries[0][0]=="D"?UI.T("训练家  ","Trainer  "):UI.T("遇敌    ","Wild  "))+text;
        if(currentRoute==i||sharedRoom!=null&&sharedRoom.Contains(i)){
         ids.Insert(0,i);list.Items.Insert(0,UI.T("当前位置  ","Here  ")+route.title);continue;
        }
       }else if(text.IndexOf(needle,StringComparison.OrdinalIgnoreCase)<0)continue;
       ids.Add(i);list.Items.Add(text);
      }
      if(ids.Count>0)list.SelectedIndex=0;
      list.EndUpdate();
     };
     if(routeList&&HasRouteLocation)refreshRouteIndex=()=>{
      if(list.IsDisposed||field.IsDisposed)return;
      var position=new DexListPosition(list);
      list.BeginUpdate();
      try{
       filter();
       position.Restore(list,false);
      }finally{list.EndUpdate();}
     };
     field.TextChanged+=(o,e)=>filter();
     Action choose=()=>{
      if(list.SelectedIndex<0)return;
      overviewOrder=new List<int>(ids);
      int chosen=ids[list.SelectedIndex];
      if(routeList){
       var destination=routes[chosen-1];
       string term=field.Text.Trim().TrimStart('#');
       if(term.Length>0&&destination.search.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0){
        var match=MatchingEncounter(destination,term);
        if(match!=null){openEncounter(chosen,match);return;}
       }
      }
      go(k,chosen);
     };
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
    Action<int> drawBranches=height=>{
      int half=width/2;
      Action<bool> change=showAll=>{
       if(allBranches==showAll)return;
       int top=-body.AutoScrollPosition.Y;
       allBranches=showAll;
       render(k,id);
       body.AutoScrollPosition=new Point(0,top);
      };
      var detected=button(body,UI.T("自动","Auto")+"  #"+branchTrainer,6,y,half-1,()=>change(false));
      tip.SetToolTip(detected,UI.T("根据训练家 #","Based on trainer #")+branchTrainer);
      var all=button(body,UI.T("全部","All"),6+half,y,half,()=>change(true));
      detected.Name="DetectedBranch";all.Name="AllBranches";
      (allBranches?all:detected).BackColor=active;
      (allBranches?all:detected).ForeColor=gold;
      detected.Height=all.Height=height;
      y+=height+3;
    };
    Action<string,Color> row=(value,color)=>{
     var l=new Label{Text=value,ForeColor=color,UseMnemonic=false,AutoSize=true,MaximumSize=new Size(width,0)};
     l.Location=new Point(6,y);body.Controls.Add(l);y+=Math.Max(16,l.GetPreferredSize(new Size(width,0)).Height)+5;
    };
    int jumpHeight=28;
    Button jumpButton=null;
    Action<string,int,string> jump=(target,index,prefix)=>{
     jumpButton=null;
     if(index<1||(target=="P"?!book.pokemon.ContainsKey(index):!book.text.ContainsKey(target+index)))return;
     var b=button(body,prefix+name(target,index)+"   ›",6,y,width,()=>go(target,index));
     if(ndsDex&&target=="A"){
      b.Name="DexAbility"+index;
      tip.SetToolTip(b,DexHint("A",index,UI.T("打开图鉴","Open Pokédex")));
     }
     jumpButton=b;
     b.Height=jumpHeight;b.TextAlign=ContentAlignment.MiddleLeft;b.ForeColor=link;y+=jumpHeight+2;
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
    Action<int> navigation=limit=>{
     int cursorIndex=detailOrder!=null?detailOrder.IndexOf(id):-1;
     if(cursorIndex<0&&limit==0)return;
     Action<int> adjacent=step=>{
      int next=cursorIndex<0?(id-1+limit+step)%limit+1:
       detailOrder[(cursorIndex+detailOrder.Count+step)%detailOrder.Count];
      if(CubeStats&&k=="M"&&cursorIndex<0)
       while(next!=id&&!HasMoveData(next))next=(next-1+limit+step)%limit+1;
      render(k,next);
     };
     var prevDetail=button(body,"‹",6,0,29,()=>adjacent(-1));
     var nextDetail=button(body,"›",width-24,0,29,()=>adjacent(1));
     prevDetail.Name="DexPrevious";nextDetail.Name="DexNext";
     prevDetail.Enabled=nextDetail.Enabled=cursorIndex<0?!(ndsDex&&k=="P"&&detailOrder!=null):detailOrder.Count>1;
    };
    if(k=="D"||k=="V"){
     // Species pages use intrinsic typing. Live battle overrides and
     // the party's passive ability toggle belong to the battler view.
     int[] profile=k=="V"?formStats[id]:Array.ConvertAll(stats[book.slot[id]-1].Split(),int.Parse);
     row(name("P",profile[0])+(k=="V"?"   "+formNames[id]:"")+"   ·   "+pages[2],gold);
     row(typeNames[profile[2]]+(profile[2]==profile[3]?"":" / "+typeNames[profile[3]])+"   ·   "+UI.T("仅看属性","Types only"),muted);
     var groups=DexDefenseGroups(profile);
     int columns=Math.Max(1,Math.Min(4,width/(UI.English?63:52)));
     foreach(var group in groups){
      string caption=group.Key==0?UI.T("免疫","Immune"):group.Key>1?UI.T("弱点","Weak"):UI.T("抵抗","Resists");
      string multiplier=group.Key==0.25?"¼":group.Key==0.5?"½":group.Key.ToString();
      row(multiplier+"×   "+caption,PanelColor(group.Key>1?"FF6161":"7CF65A"));
      for(int n=0;n<group.Value.Count;n++){
       int attack=group.Value[n],col=n%columns;
       var badge=new Label{Name="DefenseType"+attack,Text=typeNames[attack],Tag=group.Key,
        BackColor=PanelColor(colors[attack]),ForeColor=Color.FromArgb(17,17,19),
        TextAlign=ContentAlignment.MiddleCenter,UseMnemonic=false};
       badge.SetBounds(6+col*width/columns,y+n/columns*22,width/columns-3,19);
       body.Controls.Add(badge);
      }
      y+=((group.Value.Count+columns-1)/columns)*22+4;
     }
     body.ResumeLayout();
     return;
    }
    if(k=="W"){
     string captionText=name("P",id)+"   ·   "+UI.T("遇敌查询","Encounter Lookup");
     if(detailOrder==null)row(captionText,gold);
     else{
      navigation(0);
      var titleLabel=new Label{Name="DexTitle",Text=captionText,TextAlign=ContentAlignment.MiddleCenter,
       ForeColor=gold,UseMnemonic=false};
      int titleRoom=width-61;
      int height=Math.Max(28,titleLabel.GetPreferredSize(new Size(titleRoom,0)).Height+4);
      titleLabel.SetBounds(36,0,titleRoom,height);body.Controls.Add(titleLabel);y=height+3;
     }
     int lastArea=0;
     foreach(var match in EncountersFor(id)){
      int destination=match.Key;
      var encounter=match.Value;
      if(lastArea!=destination){row(routes[destination-1].title,Color.White);lastArea=destination;}
      string caption=EncounterName(encounter[2])+"    "+EncounterSummary(encounter)+"   ›";
      var targetButton=button(body,caption,6,y,width,()=>{
       lastEncounterBySpecies[id]=encounter;
       openEncounter(destination,encounter);
      });
      targetButton.Name="EncounterDestination";
      targetButton.Tag=destination;
      targetButton.ForeColor=link;
      string[] lastSelection;
      if(lastEncounterBySpecies.TryGetValue(id,out lastSelection)&&lastSelection==encounter){
       targetButton.BackColor=active;
       targetButton.ForeColor=gold;
      }
      targetButton.TextAlign=ContentAlignment.MiddleLeft;
      targetButton.Height=Math.Max(29,TextRenderer.MeasureText(caption,host.Font,new Size(width-14,0),
       TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+10);
      y+=targetButton.Height+2;
      if(encounterActions!=null){
       foreach(var action in encounterActions(routes[destination-1].title,encounter)){
        var apply=button(body,action.Key,6,y,width,()=>{
         if(action.Value()&&!host.IsDisposed)host.Dispose();
        });
        apply.Name="DexApply";apply.ForeColor=gold;
        y+=30;
       }
      }
      string requirement=CubeRequirement(gameGroup,id,species);
      if(requirement!="")row(requirement,muted);
     }
     body.ResumeLayout();return;
    }
    if(k=="F"){
     var form=formStats[id];
     var title=button(body,species[form[0]-1]+" · "+formNames[id]+"  ›",6,y,width,()=>{
      jumpToForm=id;
      try{go("P",form[0]);}finally{jumpToForm=0;}
     });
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
    if(k=="J"||speciesGrid){
     var browser=speciesGrid?pokemonGrid:trainerGrid;
     string prefix=speciesGrid?"Pokemon":"Trainer";
     int room=body.Width-12;
     Func<string,string[],int,int,int,int,ComboBox> picker=(key,options,choice,x,top,w)=>{
      var box=new RouteSelector{Name=key,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
       BackColor=normal,ForeColor=Color.White};
      box.Items.AddRange(options);box.SelectedIndex=choice;
      box.SetBounds(x,top,w,24);body.Controls.Add(box);return box;
     };
     ComboBox groupBox=null,sortBox,filterBox;
     if(speciesGrid){
      var sorts=new List<string>{UI.T("编号","No."),UI.T("名称","Name"),"BST"};
      sorts.AddRange(IVNames);
      sortBox=picker("PokemonSort",sorts.ToArray(),browser.sort,room-76,1,82);
      filterBox=picker("PokemonFilter",UI.English?new[]{"Pokémon","Ability","Move"}:
       new[]{"宝可梦","特性","招式"},browser.filter,6,1,86);
     }else{
      var groups=UI.English?new[]{"All","Rival","Gym","Elite 4","Boss","Other"}:
       new[]{"全部","劲敌","道馆","四天王","首领","其他"};
      if(CubeStats||generation>=6){
       var classes=cubeClasses.ConvertAll(s=>s==""?UI.T("其他","Other"):s);
       classes.Insert(0,groups[0]);groups=classes.ToArray();
      }
      groupBox=picker("TrainerGroup",groups,browser.group,6,1,room/2-1);
      if(CubeStats||generation>=6)groupBox.DropDownWidth=Math.Max(groupBox.Width,210);
      sortBox=picker("TrainerSort",UI.English?new[]{"Default","Name","Level ↑","Level ↓"}:
       new[]{"默认","名称","等级 ↑","等级 ↓"},browser.sort,7+room/2,1,room/2-1);
      filterBox=picker("TrainerFilter",UI.English?new[]{"Trainer","Pokémon","Move","Ability"}:
       new[]{"训练家","宝可梦","招式","特性"},browser.filter,6,28,94);
     }
     var searchBox=new TextBox{Name=speciesGrid?"DexQuery":"TrainerQuery",Text=browser.query,ForeColor=Color.White,BackColor=normal};
     var searchFrame=new Panel{BackColor=normal};
     searchFrame.Paint+=(sender,args)=>args.Graphics.DrawRectangle(Pens.Gray,0,0,searchFrame.Width-1,searchFrame.Height-1);
     if(speciesGrid)searchFrame.SetBounds(96,1,room-176,22);
     else searchFrame.SetBounds(104,28,room-98,22);
     body.Controls.Add(searchFrame);
     searchBox.BorderStyle=BorderStyle.None;searchBox.SetBounds(4,3,searchFrame.Width-8,16);
     searchFrame.Controls.Add(searchBox);
     if(dsGrid){
      // PokemonOverviewScreen: four matches and a keyboard with a bookmark toggle.
      Action<string> insert=key=>{
       if(searchBox.TextLength-searchBox.SelectionLength<18)searchBox.SelectedText=key;
       searchBox.Focus();
      };
      string[] keyRows={"1234567890","QWERTYUIOP","ASDFGHJKL","ZXCVBNM-"};
      for(int keyRow=0;keyRow<keyRows.Length;keyRow++){
       int inset=keyRow==3?0:(10-keyRows[keyRow].Length)*room/24;
       for(int j=0;j<keyRows[keyRow].Length;j++){
        string key=keyRows[keyRow][j].ToString();
        var b=button(body,key,6+room*j/12+inset,27+keyRow*24,room*(j+1)/12-room*j/12-1,()=>insert(key));
        b.Name="DexKey"+key;b.Height=23;b.BackColor=active;
       }
      }
      int right=6+room*10/12;
      var space=button(body,"",6+room*8/12,99,right-(6+room*8/12)-1,()=>insert(" "));
      space.Name="DexSpace";space.AccessibleName="Space";space.Height=23;space.BackColor=active;
      space.Paint+=(sender,args)=>{
       int x=space.Width/2;
       args.Graphics.DrawLines(Pens.White,new[]{new Point(x-9,10),new Point(x-9,14),new Point(x+9,14),new Point(x+9,10)});
      };
      var erase=button(body,"←",right,27,room-room*10/12,()=>{
       if(searchBox.SelectionLength==0&&searchBox.SelectionStart>0)searchBox.Select(searchBox.SelectionStart-1,1);
       searchBox.SelectedText="";searchBox.Focus();
      });
      erase.Name="DexErase";erase.Height=23;
      var clear=button(body,"×",right,51,erase.Width,()=>{searchBox.Clear();searchBox.Focus();});
      clear.Name="DexClear";clear.Height=23;
      Button mark=null;
      mark=button(body,"♥",right,75,erase.Width,()=>{
       browser.group=1-browser.group;browser.page=0;
       mark.ForeColor=browser.group==1?gold:muted;
       if(searchBox.TextLength>0)searchBox.Clear();else refreshGrid();
      });
      mark.Name="DexBookmarks";mark.Height=47;mark.ForeColor=browser.group==1?gold:muted;
      tip.SetToolTip(mark,UI.T("收藏","Bookmarks"));
     }
     int pitch=dsGrid?51:speciesGrid?49:60,rows=dsGrid?1:speciesGrid?3:2;
     var cards=new Panel{Name=prefix+"Grid"};cards.SetBounds(6,175-rows*pitch,room,rows*pitch);body.Controls.Add(cards);
     var status=new Label{Name=prefix+"Page",TextAlign=ContentAlignment.MiddleCenter,ForeColor=gold};
     status.SetBounds(49,176,room-86,23);body.Controls.Add(status);
     var previous=button(body,"‹",6,176,42,()=>turnGrid(-1));
     var following=button(body,"›",room-36,176,42,()=>turnGrid(1));
     previous.Height=following.Height=23;previous.Name=prefix+"Previous";following.Name=prefix+"Next";
     var ball=speciesGrid?null:Image.FromFile(Asset(@"trainerPortraits\pokeball.png"));
     if(ball!=null)cards.Disposed+=(sender,args)=>ball.Dispose();
     var results=new List<GridEntry>();
     int columns=dsGrid?4:speciesGrid?Math.Max(4,room/65):Math.Max(3,room/94),capacity=rows*columns;
     turnGrid=step=>{
      int pages=(results.Count+capacity-1)/capacity;
      bool cycle=dsGrid&&pages>1;
      browser.page=cycle?(browser.page+pages+step)%pages:Math.Min(Math.Max(0,browser.page+step),Math.Max(0,pages-1));
      previous.Enabled=cycle||browser.page>0;following.Enabled=cycle||browser.page+1<pages;
      status.Text=pages==0?UI.T("无结果","No results"):(browser.page+1)+" / "+pages+"    ("+results.Count+")";
      cards.SuspendLayout();
      while(cards.Controls.Count>0)cards.Controls[0].Dispose();
      int start=browser.page*capacity;
      for(int offset=0;offset<capacity&&start+offset<results.Count;offset++){
       var hit=results[start+offset];
       int col=offset%columns,x=room*col/columns;
       var card=button(cards,"",x,offset/columns*pitch,room*(col+1)/columns-x-2,()=>{
        if(speciesGrid)go("P",hit.id);
        else{trainerPicks[hit.id]=hit.slot;go("T",hit.id);}
       });
       card.Name=prefix+"Card"+hit.id;card.Tag=hit.id;card.Height=pitch-2;
       card.AccessibleName=hit.description;tip.SetToolTip(card,hit.description);
       string path;
       Image portrait=!speciesGrid&&trainerPortraits.TryGetValue(hit.id,out path)&&File.Exists(path)?Image.FromFile(path):null;
       card.Disposed+=(sender,args)=>{tip.SetToolTip(card,null);if(portrait!=null)portrait.Dispose();};
       card.Paint+=(sender,args)=>{
        var g=args.Graphics;
        var style=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g,hit.name,card.Font,new Rectangle(0,0,card.Width,16),Color.White,style);
        if(speciesGrid){
         int spriteLeft=browser.sort>=2?1:(card.Width-32)/2;
         Sprite(g,book.slot[hit.id],spriteLeft,15,32);
         if(browser.sort>=2)TextRenderer.DrawText(g,hit.score.ToString(),card.Font,new Rectangle(33,23,card.Width-33,18),gold,style);
         return;
        }
        int count=trainerTeams[hit.id].Count;
        if(portrait!=null)g.DrawImage(portrait,5,16,32,32);
        else if(ds||CubeStats){
         var iconMember=trainerTeams[hit.id][hit.slot];
         int variant;
         rosterForms.TryGetValue(iconMember,out variant);
         Sprite(g,book.slot[iconMember[1]],3,16,32,false,null,variant);
        }
        TextRenderer.DrawText(g,"#"+hit.id,card.Font,new Rectangle(38,16,card.Width-39,16),link,style);
        TextRenderer.DrawText(g,"Lv."+hit.score,card.Font,new Rectangle(38,32,card.Width-39,16),gold,style);
        for(int j=0;j<count;j++)g.DrawImage(ball,(card.Width-count*9)/2+j*9,49,8,8);
       };
      }
      cards.ResumeLayout();
     };
     refreshGrid=()=>{
      results=speciesGrid?FindSpecies(browser):FindTrainers(browser);
      if(speciesGrid)overviewOrder=results.ConvertAll(hit=>hit.id);
      turnGrid(0);
     };
     EventHandler change=(sender,args)=>{
      if(groupBox!=null)browser.group=groupBox.SelectedIndex;
      if(sender==filterBox||sender==searchBox)browser.exactSpecies=0;
      browser.sort=sortBox.SelectedIndex;
      browser.filter=filterBox.SelectedIndex;browser.query=searchBox.Text;browser.page=0;
      refreshGrid();
     };
     if(groupBox!=null)groupBox.SelectedIndexChanged+=change;
     sortBox.SelectedIndexChanged+=change;
     filterBox.SelectedIndexChanged+=change;searchBox.TextChanged+=change;
     searchBox.KeyDown+=(sender,args)=>{
      if(args.KeyCode==Keys.Escape){args.SuppressKeyPress=true;back();return;}
      if(args.KeyCode==Keys.Down&&cards.Controls.Count!=0){args.SuppressKeyPress=true;cards.Controls[0].Focus();return;}
      if(args.KeyCode!=Keys.Enter||cards.Controls.Count==0)return;
      args.SuppressKeyPress=true;((Button)cards.Controls[0]).PerformClick();
     };
     refreshGrid();body.ResumeLayout();searchBox.Focus();searchBox.SelectAll();return;
    }
    if(k=="G"){
     var machines=GymMachines();
     int first=id==2?8:0;
     bool gymBranch=badgeFamily=="BW"&&observedBranch!=null;
     if(gymBranch){y=0;drawBranches(22);}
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
      if(gymBranch&&!allBranches)leaders.RemoveAll(e=>e.Length>=12&&e[11]!="0"&&e[11]!=observedBranch);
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
      y+=TwoRegions||gymBranch?h:h+2;
     }
     body.ResumeLayout();return;
    }
    if(k=="T"){
     var team=trainerTeams[id];
     Action<int,int,Control> showTeamStats=(statIndex,top,anchor)=>{
      var teamUnit=team[statIndex];
      int from=1+6*statIndex;
      bool live=id==opposingTrainer&&trainerValues!=null;
      for(int i=0;live&&i<6;i++)live=trainerValues[from+i]>0&&trainerValues[from+i]<=999;
      var baseValues=book.pokemon[teamUnit[1]][4].Split();
      int variant;
      int[] profileData;
      if(rosterForms.TryGetValue(teamUnit,out variant)&&formStats.TryGetValue(variant,out profileData))
       for(int j=0;j<6;j++)baseValues[j]=profileData[6+j].ToString();
      string hintText=live?UI.T("能力值","Stats"):CubeStats||generation>=6?UI.T("种族值","Base stats"):UI.T("能力值估算","Estimated stats");
      if(anchor==null){
       if(NdsRows)hintText+="    "+UI.T("个体值 ","IV ")+teamUnit[4];
       var source=new Label{Name="TeamStatsSource",Text=hintText,ForeColor=gold,TextAlign=ContentAlignment.MiddleCenter};
       bool abilityKnown;
       var skillIds=TeamAbilities(id,statIndex,out abilityKnown);
       int labelWidth=skillIds.Count==0?width:Math.Min(width*3/5,TextRenderer.MeasureText(hintText,body.Font).Width+4);
       source.AutoEllipsis=true;source.SetBounds(6,top,labelWidth,17);body.Controls.Add(source);
       tip.SetToolTip(source,hintText);
       for(int n=0;n<skillIds.Count;n++){
        int skill=skillIds[n],skillWidth=(width-labelWidth)/skillIds.Count;
        string skillText=abilities[skill-1];
        var abilityLink=new LinkLabel{Name="TeamAbility"+n,Text=skillText+(abilityKnown?"":" ?"),Tag=skill,
         AutoEllipsis=true,UseMnemonic=false,LinkColor=link,LinkBehavior=LinkBehavior.HoverUnderline,
         TextAlign=ContentAlignment.MiddleCenter};
        abilityLink.SetBounds(6+labelWidth+n*skillWidth,top,skillWidth,17);
        abilityLink.LinkClicked+=(sender,args)=>go("A",skill);
        tip.SetToolTip(abilityLink,skillText+(abilityKnown?"":UI.T("   可能拥有此特性","   Possible ability"))+"\n"+DexHint("A",skill,""));
        body.Controls.Add(abilityLink);
       }
      }
      for(int i=0;i<6;i++){
       int value=((2*int.Parse(baseValues[i])+teamUnit[4])*teamUnit[2]+50)/100+(i==0?teamUnit[2]+10:5);
       if(i==0&&teamUnit[1]==292)value=1;
       if(live)value=(int)trainerValues[from+i];
       else if(CubeStats||generation>=6)value=int.Parse(baseValues[i]);
       if(anchor!=null){
        hintText+=(i%3==0?Environment.NewLine:"    ")+IVNames[i]+" "+value;
        continue;
       }
       var cell=new Label{Text=IVNames[i]+"\n"+value,BackColor=normal,Name="Estimate"+i,TextAlign=ContentAlignment.MiddleCenter};
       cell.SetBounds(6+i*(width/6),top+18,width/6-1,32);body.Controls.Add(cell);
      }
      if(anchor!=null)tip.SetToolTip(anchor,hintText);
     };
     if(ds||CubeStats){
      foreach(var group in TrainerPages()){
       var entry=group.entries.Find(a=>a[0]=="D"&&int.Parse(a[2])==id);
       if(entry==null)continue;
       // Retain the chosen starter branch across shared battles and wraparound.
       string branch;
       if(!trainerBranches.TryGetValue(group,out branch))branch=observedBranch??"1";
       if(entry.Length>=12&&entry[11]!="0")trainerBranches[group]=branch=entry[11];
       int localPage;
       var source=generation>=6&&trainerDestination.TryGetValue(id,out localPage)?routes[localPage-1].localTeams:group.entries;
       var battles=source.FindAll(a=>a[0]=="D"&&trainerTeams.ContainsKey(int.Parse(a[2]))&&
        (a.Length<12||a[11]=="0"||a[11]==branch));
       int index=battles.IndexOf(entry);
       Action<int> cycleTrainer=delta=>render("T",int.Parse(battles[(index+delta+battles.Count)%battles.Count][2]));
       int destination=routes.IndexOf(group)+1;
       if(group==extraTeams)trainerDestination.TryGetValue(id,out destination);
       int left=6,space=width;
       string portraitFile=Asset(@"trainerPortraits\"+badgeFamily+"_"+(entry[3]==""?entry[1]:entry[3])+".png");
       if(!CubeStats&&File.Exists(portraitFile)){
        var portrait=button(body,"",6,0,66,()=>go("R",destination));
        portrait.Name="TrainerPortrait";portrait.Height=88;
        portrait.AccessibleName=group.title;
        var face=Image.FromFile(portraitFile);
        portrait.Disposed+=(sender,args)=>face.Dispose();
        portrait.Paint+=(sender,args)=>{
         int h=Math.Min(86,64*face.Height/face.Width),w=h*face.Width/face.Height;
         args.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
         args.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
         args.Graphics.DrawImage(face,(66-w)/2,88-h,w,h);
        };
        left+=68;space-=68;
       }
       int edge=battles.Count>1?23:0;
       if(edge>0){
        button(body,"‹",left,0,22,()=>cycleTrainer(-1)).Name="PrevTrainer";
        button(body,"›",left+space-22,0,22,()=>cycleTrainer(1)).Name="NextTrainer";
       }
       string title=entry[3]==""?group.title+(entry.Length>=12?" "+entry[10]:""):UI.English?entry[3]:entry[9];
       int pickIndex;
       trainerPicks.TryGetValue(id,out pickIndex);
       var caption=button(body,"↗ "+title+"  #"+id,left+edge,0,space-2*edge,()=>{
        if(destination==0){go("J",1);return;}
        if(group==extraTeams)routeFilters[destination]="@trainers";
        go("R",destination);
       });
       caption.Name="TrainerName";caption.ForeColor=link;caption.AutoEllipsis=true;
       caption.AccessibleDescription=entry[4]==""?group.title:(UI.English||entry[8]==""?entry[4]:entry[8]);
       tip.SetToolTip(caption,caption.AccessibleDescription);
       Action<int> selectMember=next=>{trainerPicks[id]=(next+team.Count)%team.Count;render("T",id);};
       if(team.Count>1){
        button(body,"‹",left,30,22,()=>selectMember(pickIndex-1)).Name="PrevMember";
        button(body,"›",left+space-22,30,22,()=>selectMember(pickIndex+1)).Name="NextMember";
       }
       int step=Math.Min(38,(space-46)/team.Count);
       int startBalls=left+(space-step*team.Count)/2;
       for(int i=0;i<team.Count;i++){
        int target=i;
        var ball=button(body,"",startBalls+i*step,30,step-1,()=>selectMember(target));
        ball.Name="Member"+i;ball.AccessibleName=RosterSpecies(team[i]);
        tip.SetToolTip(ball,ball.AccessibleName);
        if(i==pickIndex)ball.BackColor=active;
        bool lit=id==opposingTrainer?!Fallen(id,i):i==pickIndex;
        var icon=Image.FromFile(Asset(lit?"pokeball_large.png":"pokeball_large_off.png"));
        ball.Image=icon;ball.Disposed+=(sender,args)=>icon.Dispose();
       }
       var selectedMon=team[pickIndex];
       int speciesId=selectedMon[1],level=selectedMon[2];
       int variantId;
       bool formPage=rosterForms.TryGetValue(selectedMon,out variantId)&&formLevels.ContainsKey(variantId);
       int shadowId=CubeStats?cubeTeams[id].shadows[pickIndex]:0;
       var speciesButton=button(body,"Lv."+level+"  "+RosterSpecies(selectedMon)+"  ›",left,60,space*3/5,()=>go(formPage?"F":"P",formPage?variantId:speciesId));
       tip.SetToolTip(speciesButton,speciesButton.Text);
       speciesButton.Padding=new Padding(26,0,0,0);
       speciesButton.Paint+=(sender,args)=>Sprite(args.Graphics,book.slot[speciesId],1,0,28,false,null,variantId);
       speciesButton.AutoEllipsis=true;speciesButton.ForeColor=link;speciesButton.Name="TeamSpecies";
       if(shadowId>0){
        speciesButton.ForeColor=Color.FromArgb(212,159,255);
        tip.SetToolTip(speciesButton,speciesButton.Text+"   Shadow ID "+shadowId);
       }
       long heldId=TeamItem(id,pickIndex,selectedMon[3]);
       var held=new Label{Name="TeamItem",Text=heldId<0?"":heldId>0?Item(heldId):UI.T("无携带物","No item"),ForeColor=muted,
        AutoEllipsis=true,TextAlign=ContentAlignment.MiddleCenter};
       held.SetBounds(left+space*3/5+1,60,space*2/5-1,28);body.Controls.Add(held);
       tip.SetToolTip(held,held.Text);
       showTeamStats(pickIndex,89,null);
       var dsMoves=TeamMoves(id,pickIndex,selectedMon);
       for(int j=0;j<4;j++){
        int move=dsMoves[j],column=j%2;
        if(move==0)continue;
        var action=button(body,TeamMoveText(id,pickIndex,j,move),6+column*(width/2+1),141+j/2*30,width/2-1,()=>go("M",move));
        action.Name="TeamMove"+j;action.Tag=move;action.AutoEllipsis=true;
        tip.SetToolTip(action,action.Text+"\n"+DexHint("M",move,""));
        if((CubeStats||generation>=6)&&TextRenderer.MeasureText(action.Text,action.Font).Width>action.Width-8){
         // Flat buttons reserve enough vertical padding to clip the second
         // line in the 300 px panel. Keep the full label for keyboard users.
         string pp=action.Text.Substring(action.Text.LastIndexOf("  PP ",StringComparison.Ordinal)+2);
         action.AccessibleName=action.Text;action.Text="";
         action.Paint+=(sender,args)=>{
          var flags=TextFormatFlags.SingleLine|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
          TextRenderer.DrawText(args.Graphics,moves[move],pixel,new Rectangle(0,0,action.Width,14),Color.White,flags);
          TextRenderer.DrawText(args.Graphics,pp,pixel,new Rectangle(0,14,action.Width,14),muted,flags);
         };
        }
       }
       body.ResumeLayout();return;
      }
     }
     int[] profile;
     int badgeWidth=Math.Max(36,TextRenderer.MeasureText("#9999",body.Font).Width+6);
     var shuffle=button(body,"#"+id,6+width-badgeWidth,y,badgeWidth,()=>{
      var choices=new List<int>();
      foreach(var pair in trainerTeams)if(pair.Key!=id&&pair.Value.Count>0)choices.Add(pair.Key);
      if(choices.Count>0)render("T",choices[trainerRandom.Next(choices.Count)]);
     });
     shuffle.Height=Math.Max(16,body.Font.Height+2);shuffle.Name="RandomTrainer";shuffle.AccessibleName=UI.T("随机训练家","Random trainer");
     shuffle.UseCompatibleTextRendering=false;
     string iconPath;
     if(trainerPortraits.TryGetValue(id,out iconPath)&&File.Exists(iconPath)){
      var icon=Image.FromFile(iconPath);
      shuffle.Height+=32;
      shuffle.Image=icon;shuffle.ImageAlign=ContentAlignment.TopCenter;
      shuffle.TextAlign=ContentAlignment.BottomCenter;
      shuffle.Disposed+=(sender,args)=>icon.Dispose();
     }
     tip.SetToolTip(shuffle,shuffle.AccessibleName);
     bool concealed=hideUnbeaten;
     int trainerArea=0,areaStart=0;
     string heading=UI.T("训练家","Trainer");
     foreach(var group in routes){
      var entry=group.entries.Find(a=>a[0]=="T"&&int.Parse(a[2])==id&&a[7]=="1");
      if(entry==null)continue;
      heading=(UI.English?entry[3].Replace('-',' '):entry[6])+"    ";
      trainerArea=routes.IndexOf(group)+1;
      areaStart=heading.Length;
      heading+=group.title;
      if(Defeated(entry))concealed=false;
      if(trainerBits!=null)heading+=Defeated(entry)?UI.T("  已击败","  Won"):UI.T("  未击败","  Unbeaten");
      break;
     }
     if(trainerArea==0){row(heading,gold);y-=4;}
     else{
      var location=new LinkLabel{Name="TrainerRoute",Text=heading,ForeColor=gold,LinkColor=link,ActiveLinkColor=gold,
       AutoSize=true,UseMnemonic=false,MaximumSize=new Size(width-badgeWidth-4,0),Location=new Point(6,y)};
      location.LinkArea=new LinkArea(areaStart,routes[trainerArea-1].title.Length);
      location.LinkClicked+=(o,e)=>go("R",trainerArea);
      body.Controls.Add(location);y+=Math.Max(16,location.PreferredHeight)+1;
     }
     if(trainerProfiles.TryGetValue(id,out profile)){
      int flags=profile[2];
      string ai=(flags&4)!=0?UI.T("高级","Smart"):(flags&2)!=0?UI.T("中级","Semi-smart"):
       (flags&1)!=0?UI.T("普通","Normal"):flags==0?UI.T("简单","Basic"):UI.T("复杂","Complex");
      int low=100,high=0;
      foreach(var mon in team){low=Math.Min(low,mon[2]);high=Math.Max(high,mon[2]);}
      int nextX=6,lineHeight=16;
      Action<string,string,string> part=(key,value,ink)=>{
       var label=new Label{Name=key,Text=value,Font=body.Font,AutoSize=true,UseMnemonic=false,ForeColor=PanelColor(ink)};
       var size=label.GetPreferredSize(Size.Empty);
       if(nextX>6&&nextX+size.Width>(y<shuffle.Bottom?shuffle.Left-4:width+6)){y+=lineHeight+1;nextX=6;lineHeight=16;}
       label.Location=new Point(nextX,y);body.Controls.Add(label);
       nextX+=size.Width+3;lineHeight=Math.Max(lineHeight,size.Height);
      };
      part("TrainerFormat",profile[1]==1?UI.T("双打","Double"):UI.T("单打","Single"),"FFFFFF");
      var lead=LeadMember;
      part("TrainerLevels","Lv."+low+(low==high?"":"–"+high),lead!=null&&lead[2]>0&&lead[2]<low?"FF6161":"FFE464");
      part("TrainerAverage",UI.T("平均个体值 ","Avg IV ")+profile[3],profile[3]>0?"FFE464":"FFFFFF");
      part("TrainerAI","AI "+ai,(flags&7)==1?"FFFFFF":"FFE464");
      y+=lineHeight+1;
      var counts=new SortedDictionary<int,int>();
      for(int i=4;i<profile.Length;i++){
       int key=profile[i];counts[key]=counts.ContainsKey(key)?counts[key]+1:1;
      }
      var supplies=new List<string>();
      foreach(var pair in counts)supplies.Add(Item(pair.Key)+(pair.Value>1?" ×"+pair.Value:""));
      var items=new Label{Text=UI.T("训练家道具  ","Trainer items  ")+(supplies.Count==0?"—":string.Join("  ",supplies)),
       AutoSize=true,UseMnemonic=false,ForeColor=PanelColor("FFFFFF"),Location=new Point(6,y),
       MaximumSize=new Size(y<shuffle.Bottom?width-badgeWidth-4:width,0)};
      body.Controls.Add(items);y+=Math.Max(16,items.PreferredHeight)+1;
     }
     y=Math.Max(y,shuffle.Bottom+1);
     int selectedSlot;
     trainerPicks.TryGetValue(id,out selectedSlot);
     if(concealed&&!Fallen(id,selectedSlot)){
      for(int i=0;i<team.Count;i++)if(Fallen(id,i)){selectedSlot=i;break;}
     }
     int cellWidth=width/6;
     // LogTabTrainerDetails highlights all search hits, independently of which slot is selected.
     string term=trainerSearch==null?"":trainerSearch.query.Trim().TrimStart('#');
     Func<string,bool> matchesSearch=value=>value.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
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
      showTeamStats(i,0,member);
      member.AccessibleName=species[mon[1]-1]+"  "+member.Text;
      if(i==selectedSlot){member.BackColor=active;member.ForeColor=gold;}
      if(term!=""&&MatchesTrainerMember(trainerSearch,mon,false,matchesSearch)){
       member.FlatAppearance.BorderColor=gold;member.FlatAppearance.BorderSize=1;
      }
      member.Paint+=(sender,args)=>{
       Sprite(args.Graphics,book.slot[mon[1]],(member.Width-30)/2,-2,30);
       if(TeamItem(id,target,mon[3])>0)args.Graphics.FillEllipse(Brushes.Gold,member.Width-8,3,5,5);
       if(Fallen(id,target))args.Graphics.DrawImage(trainerBalls[1],1,1,12,12);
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
     long gbaHeld=TeamItem(id,selectedSlot,current[3]);
     var heldItem=new Label{Name="TeamItem",Text=gbaHeld<0?"":gbaHeld>0?Item(gbaHeld):UI.T("无携带物","No item"),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleCenter};
     var memberIv=new Label{Name="MemberIV",Text="IV "+current[4],ForeColor=gold,TextAlign=ContentAlignment.MiddleCenter};
     memberIv.SetBounds(6+width/2-24,y,48,28);body.Controls.Add(memberIv);
     heldItem.SetBounds(7+width/2+24,y,width/2-25,28);body.Controls.Add(heldItem);y+=30;
     var gbaMoves=TeamMoves(id,selectedSlot,current);
     for(int j=0;j<4;j++){
      int move=gbaMoves[j],col=j%2;
      if(move==0)continue;
      var action=button(body,TeamMoveText(id,selectedSlot,j,move),6+col*(width/2+1),y+j/2*30,width/2-2,()=>go("M",move));
      action.Name="TeamMove"+j;action.Tag=move;action.AutoEllipsis=true;
      if(term!=""&&trainerSearch.filter==2&&matchesSearch(moves[move]))action.ForeColor=gold;
      tip.SetToolTip(action,action.Text+"\n"+DexHint("M",move,""));
     }
     showTeamStats(selectedSlot,0,memberIv);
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
    Button selectedEncounter=null;
    int last=k=="R"?routes.Count:k=="P"?book.pokemon.Count:k=="M"?info.Length:abilities.Length;
    while(last>0&&k!="P"&&k!="R"&&!book.text.ContainsKey(k+last))last--;
    int end=last;
    navigation(end);
    var header=new Label{Text=(k=="R"?"":"#"+id.ToString("000")+"   ")+name(k,id),TextAlign=ContentAlignment.MiddleCenter,ForeColor=gold};
    header.Name="DexTitle";header.UseMnemonic=false;
    List<int> sections=null;
    if(k=="R"&&routes[id-1].wildLocation!=null){
     sections=wildSections[routes[id-1].wildLocation];
     if(sections.Count>1)header.Text=WildTitlePart(routes[id-1].title,false);
    }
    int titleWidth=width-61;
    int titleHeight=Math.Max(28,header.GetPreferredSize(new Size(titleWidth,0)).Height+4);
    header.SetBounds(36,0,titleWidth,titleHeight);body.Controls.Add(header);y=titleHeight+7;
    if(k=="R"){
     var route=routes[id-1];
     if(sections!=null&&sections.Count>1){
      var places=new RouteSelector{Name="RouteSection",AccessibleName=UI.T("选择地点","Locations"),
       DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=normal,ForeColor=Color.White};
      int popup=width;
      foreach(int section in sections){
       string text=WildTitlePart(routes[section-1].title,true);
       places.Items.Add(text);
       popup=Math.Max(popup,TextRenderer.MeasureText(text,host.Font).Width+SystemInformation.VerticalScrollBarWidth+18);
      }
      places.DropDownWidth=popup;
      places.SelectedIndex=sections.IndexOf(id);
      places.SetBounds(6,y,width,24);body.Controls.Add(places);
      places.SelectionChangeCommitted+=(sender,args)=>{
       int n=places.SelectedIndex;
       if(n<0||sections[n]==id)return;
       int destination=sections[n];
       string method;
       if(routeFilters.TryGetValue(id,out method)){
        // Keep the same time or encounter method across adjacent areas.
        // An unavailable method must not silently select another period.
        routeFilters[destination]=routes[destination-1].entries.Exists(
         entry=>entry[0]=="W"&&entry[2]==method)?method:"";
       }
       go("R",destination);
      };
      y+=32;
     }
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
     if(route.localTeams!=null||GbaTracker&&methods.Count>1&&route.entries.Exists(e=>e[0]=="T"))methods.Add("@trainers");
     string filterKey=route.entries.Count==0&&route.localTeams!=null?"@trainers":"";
     if(route.references.Count>0){
      var zones=new RouteSelector{Name="FieldSections",AccessibleName=UI.T("选择地点","Locations"),
       DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=normal,ForeColor=Color.White};
      zones.Items.Add(UI.T("全部","All"));
      foreach(int linked in route.references)zones.Items.Add(routes[linked-1].title);
      zones.SelectedIndex=0;zones.SetBounds(6,y,width-4,24);body.Controls.Add(zones);y+=30;
      zones.SelectionChangeCommitted+=(sender,args)=>{
       if(zones.SelectedIndex>0)go("R",route.references[zones.SelectedIndex-1]);
      };
     }
     if(methods.Count>1 && !((generation>=6||CubeStats) && methods.Count==2)){
      string saved;
      if(routeFilters.TryGetValue(id,out saved)&&methods.Contains(saved))filterKey=saved;
      else if(quickWalkingRoute==id&&methods.Contains("Walking"))filterKey="Walking";
      routeFilters[id]=filterKey;
      int cursor=methods.IndexOf(filterKey);
      Action<int> chooseMethod=n=>{
       if(n<0||n>=methods.Count||n==cursor)return;
       routeFilters[id]=methods[n];render("R",id);
      };
      var selector=new RouteSelector{Name="RouteMethod",AccessibleName=UI.T("遭遇类型","Encounter method"),
       DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=normal,ForeColor=Color.White};
      selector.Items.Add(UI.T("全部 · 地点资料","All location data"));
      foreach(string method in methods)if(method!="")selector.Items.Add(method=="@trainers"?UI.T("训练家","Trainers"):EncounterName(method));
      selector.SelectedIndex=cursor;selector.DropDownWidth=Math.Max(width,280);
      selector.SetBounds(39,y+3,width-66,24);body.Controls.Add(selector);
      selector.SelectionChangeCommitted+=(sender,args)=>chooseMethod(selector.SelectedIndex);
      int count=methods.Count-1;
      button(body,"‹",6,y,29,()=>chooseMethod(cursor<=1?count:cursor-1)).Name="PreviousMethod";
      button(body,"›",width-24,y,29,()=>chooseMethod(cursor>=count?1:cursor+1)).Name="NextMethod";
      y+=32;
     }
     SortedDictionary<int,WildSightings> observed=null;
     if(HasRouteLocation)wildByMap.TryGetValue(EncounterMap(route),out observed);
     bool specific=GbaTracker&&filterKey!=""&&filterKey!="@trainers";
     if(specific){
      observed=MethodSightings(EncounterMap(route),filterKey);
      string[] modes=UI.T("记录|等级|%|全部","Records|Level|%|All").Split('|');
      for(int n=0;n<modes.Length;n++){
       int mode=n,x=6+width*n/4;
       var control=button(body,modes[n],x,y,6+width*(n+1)/4-x-2,()=>{routeDisplay=mode;render("R",id);});
       control.Name="RouteDisplay"+mode;
       if(mode==routeDisplay){control.BackColor=active;control.ForeColor=gold;}
      }
      y+=31;
      row(EncounterName(filterKey)+"    "+MethodProgress(route,filterKey),gold);
     }
     if(filterKey==""||filterKey=="@trainers"){
     if(route.localTeams!=null&&filterKey==""){
      button(body,UI.T("本地点训练家  ","Local trainers  ")+route.localTeams.Count+"   ›",6,y,width-4,()=>{
       routeFilters[id]="@trainers";render("R",id);
      }).Name="LocalTrainers";
      y+=30;
     }else if(route.localTeams!=null){
      row(UI.T("本地点训练家  ","Local trainers  ")+route.localTeams.Count,gold);
      foreach(var local in route.localTeams){
       int trainer=int.Parse(local[2]);
       var members=trainerTeams[trainer];
       var openTeam=button(body,"#"+trainer+"   "+local[3],6,y,width-4,()=>go("T",trainer));
       if(generation>=6&&local[3]==route.title)
        openTeam.Text="#"+trainer+"   Lv."+members[0][2]+"  "+RosterSpecies(members[0]);
       openTeam.Name="LocalTrainer"+trainer;
       openTeam.TextAlign=ContentAlignment.MiddleLeft;
       openTeam.AutoEllipsis=true;
       int size=Math.Min(26,(width-132)/members.Count);
       openTeam.Padding=new Padding(0,0,size*members.Count,0);
       tip.SetToolTip(openTeam,(UI.English?local[4]:local[8])+"\n"+String.Join(", ",members.ConvertAll(RosterSpecies).ToArray()));
       openTeam.Paint+=(sender,args)=>{
        for(int slot=0;slot<members.Count;slot++){
         int variant;
         rosterForms.TryGetValue(members[slot],out variant);
         Sprite(args.Graphics,book.slot[members[slot][1]],openTeam.Width-size*(members.Count-slot)-2,(28-size)/2,size,false,null,variant);
        }
       };
       y+=30;
      }
     }
     if(filterKey==""&&observed!=null){
      row(WildHeading(route,observed),gold);
      foreach(int wildDex in WildOrder(observed))jump("P",wildDex,WildCaption(observed[wildDex])+"    ");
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
      row(UI.T("本地点训练家  ","Local trainers  ")+TrainerProgress(route)+UI.T("    宝可梦  ","    Pokémon  ")+TrainerRosterProgress(route),gold);
     }
     if(methods.Count==1&&route.entries.Count>0&&route.entries[0][0]=="D")y=32;
     int cards=0;
     int columns=Math.Max(1,width/94);
     int cardWidth=width/columns-3;
     bool branchChoice=observedBranch!=null&&route.entries.Exists(e=>e[0]=="D"&&e.Length>=12&&e[11]!="0");
     if(branchChoice)drawBranches(28);
     Image rivalBall=null;
     if(route.entries.Count>0&&route.entries[0][0]=="D"&&route.entries[0][3]==""){
      string bannerFile=Asset(@"trainerPortraits\"+badgeFamily+"_"+route.entries[0][1]+"_rival.png");
      if(File.Exists(bannerFile)){
       var banner=new PictureBox{Name="RivalBanner",Image=Image.FromFile(bannerFile),SizeMode=PictureBoxSizeMode.CenterImage};
       banner.SetBounds(6,y,width,64);body.Controls.Add(banner);y+=67;
       rivalBall=Image.FromFile(Asset(@"trainerPortraits\pokeball.png"));
       banner.Disposed+=(sender,args)=>{banner.Image.Dispose();rivalBall.Dispose();};
       columns=3;cardWidth=width/columns-3;
      }
     }
     bool trainers=false;
     foreach(var a in route.entries){
      if(a[0]=="D"){
       if(branchChoice&&!allBranches&&a.Length>=12&&a[11]!="0"&&a[11]!=observedBranch)continue;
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
       string ivText=a[5];
       if(trainerTeams.ContainsKey(teamId)){
        int minIv=31,maxIv=0;
        foreach(var member in trainerTeams[teamId]){
         minIv=Math.Min(minIv,member[4]);maxIv=Math.Max(maxIv,member[4]);
        }
        ivText=minIv==maxIv?minIv.ToString():minIv+"–"+maxIv;
       }
       string place=UI.English||a[8]==""?a[4]:a[8];
       if(rivalBall!=null&&trainer==""&&trainerTeams.ContainsKey(teamId)){
        int col=cards++%columns;
        if(col==0&&cards>1)y+=84;
        var roster=trainerTeams[teamId];
        string details="#"+teamId+"  IV "+ivText;
        var card=button(body,"",6+col*(cardWidth+3),y,cardWidth,()=>go("T",teamId));
        card.Name="RivalTeam";card.Height=81;card.Tag=teamId;
        card.AccessibleName=place+" "+details;tip.SetToolTip(card,card.AccessibleName);
        card.Paint+=(sender,args)=>{
         var g=args.Graphics;
         var align=TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine;
         TextRenderer.DrawText(g,place,card.Font,new Rectangle(1,3,card.Width-2,17),link,align);
         int slot=Math.Min(14,(card.Width-4)/6);
         for(int j=0;j<6;j++){
          int x=(card.Width-slot*6)/2+j*slot+slot/2;
          if(j<roster.Count)g.DrawImage(rivalBall,x-4,23,8,8);
          else g.FillRectangle(Brushes.Gray,x-1,26,2,2);
         }
         int size=Math.Min(28,(card.Width-2)/roster.Count);
         for(int j=0;j<roster.Count;j++)
          Sprite(g,book.slot[roster[j][1]],(card.Width-size*roster.Count)/2+j*size,46-size/2,size);
         TextRenderer.DrawText(g,details,card.Font,new Rectangle(1,61,card.Width-2,18),muted,align);
        };
        continue;
       }
       if(cards>0){cards=0;y+=84;}
       trainerLink(a[2],"#"+a[2]+"   "+(trainer==""?"":trainer+"   ")+place);
       if(ivText!=""||a[6]!="")row((a[6]==""?"":UI.T("徽章 ","Badge ")+a[6]+"   ")+(ivText==""?"":UI.T("个体值 ","IV ")+ivText),muted);
      }else if(a[0]=="T"){
       if(a.Length>=9&&a[7]=="1"&&!CountTrainer(a))continue;
       if(!trainers&&route.region=="")row(UI.T("训练家  ","Trainers  ")+TrainerProgress(route)+UI.T("    宝可梦  ","    Pokémon  ")+TrainerRosterProgress(route),gold);
       trainers=true;
       string result=trainerBits==null||!CountTrainer(a)?"":Defeated(a)?UI.T("已击败  ","Won  "):UI.T("未击败  ","Unbeaten  ");
       trainerLink(a[2],result+"#"+a[2]+"   "+(UI.English||a[6]==""?a[3].Replace('-',' '):a[6])+TrainerPosition(a,id));
      }
     }
     }
     bool sectionIsMethod=sections!=null&&sections.Count>1&&methods.Count==2&&
      WildTitlePart(route.title,true)==EncounterName(methods[1]);
     if(sectionIsMethod&&route.entries.Count<=5)jumpHeight=Math.Min(28,Math.Max(22,body.Font.Height+6));
     string area="",lastHorde="";
     Action<Button,string[]> markEncounter=(control,entry)=>{
      if(control==null||entry!=highlightedEncounter)return;
      control.BackColor=active;
      control.ForeColor=gold;
      control.Tag=entry;
      selectedEncounter=control;
     };
     int tileIndex=0,tileColumns=Math.Max(1,width/71);
     // The GBA record, level and rate tabs use the same grid. Unknown
     // cells never carry the identity of an unseen encounter.
     Action<int,string,string[],bool> routeTile=(dex,caption,entry,seen)=>{
      int col=tileIndex%tileColumns,left=6+col*width/tileColumns;
      int top=y+tileIndex/tileColumns*54,span=6+(col+1)*width/tileColumns-left-2;
      tileIndex++;
      if(dex==0){
       var unknown=new Label{Name="RouteUnknown",Text="?",ForeColor=muted,BackColor=normal,TextAlign=ContentAlignment.MiddleCenter};
       unknown.SetBounds(left,top,span,52);body.Controls.Add(unknown);
       return;
      }
      int spriteSlot=book.slot[dex];
      var tile=button(body,caption,left,top,span,()=>go("P",dex));
      tile.Name="RouteSpecies"+dex;
      tile.AccessibleName=name("P",dex)+" "+caption;
      tip.SetToolTip(tile,name("P",dex)+"   "+(entry==null?caption:EncounterSummary(entry)));
      tile.Disposed+=(sender,args)=>tip.SetToolTip(tile,null);
      tile.Height=52;
      tile.TextAlign=ContentAlignment.BottomCenter;
      if(entry==null&&TextRenderer.MeasureText(caption,tile.Font).Width>span-6){
       string compact=caption.Replace("    "," ");
       if(TextRenderer.MeasureText(compact,tile.Font).Width>span-6)compact=compact.Substring(3);
       tile.Text=TextRenderer.MeasureText(compact,tile.Font).Width<=span-6?compact:"×"+observed[dex].count;
      }
      tile.ForeColor=seen?gold:Color.White;
      if(entry!=null)markEncounter(tile,entry);
      tile.Paint+=(sender,args)=>{
       Sprite(args.Graphics,spriteSlot,(tile.Width-32)/2,0,32);
       if(seen)using(var mark=new Pen(gold,2))
        args.Graphics.DrawLines(mark,new[]{new Point(5,9),new Point(8,12),new Point(13,5)});
      };
     };
     if(specific&&routeDisplay==0){
      var pool=new HashSet<int>();
      foreach(var entry in route.entries)if(entry[0]=="W"&&entry[2]==filterKey)pool.Add(int.Parse(entry[3]));
      if(observed!=null)foreach(int dex in WildOrder(observed))
       if(pool.Remove(dex)&&book.slot.ContainsKey(dex))routeTile(dex,WildCaption(observed[dex]),null,true);
      for(int n=0;n<pool.Count;n++)routeTile(0,null,null,false);
     }else foreach(var a in route.entries)if(a[0]=="W"&&(filterKey==""||a[2]==filterKey)){
      if(area!=a[2]){
       area=a[2];
       if(filterKey==""&&!sectionIsMethod)row(EncounterName(area)+(GbaTracker?"    "+MethodProgress(route,area):""),gold);
      }
      int dexNumber=int.Parse(a[3]);
      if(MixedHorde(a)){
       if(lastHorde==a[7])continue;
       lastHorde=a[7];
       var group=route.entries.FindAll(e=>MixedHorde(e)&&e[7]==lastHorde);
       string title=lastHorde+"%   Lv."+a[4];
       int pad=TextRenderer.MeasureText(title,body.Font).Width+10;
       int space=width-pad;
       bool stack=group.Exists(e=>TextRenderer.MeasureText(name("P",int.Parse(e[3]))+" ×"+e[8],body.Font).Width+12>space/group.Count);
       var weightLabel=new Label{Text=title,ForeColor=gold,TextAlign=ContentAlignment.MiddleLeft};
       weightLabel.SetBounds(7,y,pad-2,28);body.Controls.Add(weightLabel);
       for(int n=0;n<group.Count;n++){
        var member=group[n];
        int number=int.Parse(member[3]),span=stack?space:space/group.Count;
        var cell=button(body,name("P",number)+" ×"+member[8],6+pad+(stack?0:n*span),y,span-2,()=>go("P",number));
        cell.Name="HordeMember"+lastHorde+"_"+number;
        cell.ForeColor=link;
        markEncounter(cell,member);
        if(stack)y+=31;
       }
       if(!stack)y+=31;
       continue;
      }
      var seenHere=GbaTracker?MethodSightings(EncounterMap(route),area):observed;
      string details=EncounterSummary(a);
      if(specific&&routeDisplay==1)details="Lv."+a[4]+(a[4]==a[5]?"":"–"+a[5]);
      if(specific&&routeDisplay==2)details=a[6]==""?"—":(a[6].EndsWith(".0")?a[6].Substring(0,a[6].Length-2):a[6])+"%";
      if(specific&&(routeDisplay==1||routeDisplay==2)&&book.slot.ContainsKey(dexNumber)){
       routeTile(dexNumber,details,a,seenHere!=null&&seenHere.ContainsKey(dexNumber));
       continue;
      }
      jump("P",dexNumber,WildMark(seenHere,dexNumber)+details+"   ");
      markEncounter(jumpButton,a);
      string requirement=CubeRequirement(gameGroup,dexNumber,species);
      if(requirement!="")row(requirement,muted);
     }
     if(route.entries.Count==0&&route.localTeams==null)row(UI.T("暂无训练家或遇敌资料","No encounter data"),muted);
    }else if(k=="P"){
     string[] p=book.pokemon[id];int local=book.slot[id];
     int[] m=Array.ConvertAll(stats[local-1].Split(),int.Parse);
     var sprite=new Panel{Name="DexPortrait"};sprite.SetBounds(5,y,44,44);
     int displayedForm=0;
     sprite.Paint+=(o,e)=>{
      e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
      e.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
      Sprite(e.Graphics,local,0,0,44,false,null,displayedForm);
     };
     body.Controls.Add(sprite);
     int textLeft=sprite.Right+7;
     string typeHint=ndsDex?DexDefenseHint(name("P",id),m):pages[2];
     if(ndsDex){
      tip.SetToolTip(sprite,typeHint);
      Button favorite=null;
      Action repaintMark=()=>{
       bool saved=bookmarks.Contains(local);
       favorite.ForeColor=saved?gold:muted;
       favorite.Text=saved?"♥":"♡";
      };
      favorite=button(body,"",width-24,y,29,()=>{ToggleBookmark(local);repaintMark();});
      favorite.Name="DexFavorite";favorite.Height=21;
      favorite.AccessibleName=UI.T("收藏","Bookmarks");
      tip.SetToolTip(favorite,favorite.AccessibleName);
      repaintMark();
     }
     for(int i=0;i<(m[2]==m[3]?1:2);i++){
      int type=m[2+i];
      var tag=new Label{Name="DexType"+i,Text=typeNames[type],TextAlign=ContentAlignment.MiddleCenter,
       BackColor=PanelColor(colors[type]),ForeColor=Color.FromArgb(17,17,19),UseMnemonic=false};
      tag.Cursor=Cursors.Hand;tip.SetToolTip(tag,typeHint);
      tag.Click+=(o,e)=>go("D",id);
      tag.SetBounds(textLeft+i*70,y+1,66,18);body.Controls.Add(tag);
     }
     int bst=0;foreach(string stat in p[4].Split())bst+=int.Parse(stat);
     var summary=new Label{Name="DexCatchStats",Text=UI.T("基础捕获率 ","Catch rate ")+p[2]+"    BST "+bst,
      ForeColor=muted,TextAlign=ContentAlignment.MiddleLeft};
     summary.SetBounds(textLeft,y+21,width+6-textLeft,21);body.Controls.Add(summary);
     y=sprite.Bottom+3;
     string[] looks;
     if(ndsDex&&appearanceNames.TryGetValue(id,out looks)){
      var choices=new Button[looks.Length];
      Action<int> choose=index=>{
       appearanceChoice[id]=index;
       displayedForm=index==0?0:VariantKey(id,index);
       sprite.AccessibleName=species[id-1]+" · "+looks[index];
       tip.SetToolTip(sprite,DexDefenseHint(sprite.AccessibleName,m));
       sprite.Invalidate();
       for(int j=0;j<choices.Length;j++){
        choices[j].BackColor=j==index?active:normal;
        choices[j].ForeColor=j==index?gold:Color.White;
       }
      };
      for(int i=0;i<looks.Length;i++){
       int index=i,left=i*width/looks.Length,right=(i+1)*width/looks.Length;
       var choice=button(body,looks[i],6+left,y,right-left-2,()=>choose(index));
       choice.Name="DexAppearance"+i;
       choice.AccessibleName=species[id-1]+" · "+looks[i];
       choices[i]=choice;
      }
      int initial;
      if(!appearanceChoice.TryGetValue(id,out initial)&&jumpToForm/32==id&&jumpToForm%32<looks.Length)
       initial=jumpToForm%32;
      choose(initial);
      y+=31;
     }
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
     var defenses=button(body,pages[2]+"   ›",6,y,width,()=>go("D",id));
     defenses.Name="DexDefenses";defenses.ForeColor=link;y+=31;
     var locations=EncountersFor(id);
     if(locations!=null){
      var lookup=button(body,UI.T("遇敌查询","Encounter Lookup")+"    "+locations.Count+"   ›",6,y,width,()=>go("W",id));
      lookup.Name="SpeciesEncounters";lookup.ForeColor=link;y+=31;
     }
     if((hoenn||kanto||ds||CubeStats)&&trainerTeams.Count>0){
      var lookup=button(body,UI.T("训练家","Trainers")+"   ›",6,y,width,()=>go("J",1));
      lookup.Name="SpeciesTrainers";lookup.ForeColor=link;y+=31;
     }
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
      if(ndsDex)tip.SetToolTip(image,DexDefenseHint(name("P",id)+" · "+formNames[formId],values));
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
      var formDefense=button(body,pages[2]+"   ›",6,y,width,()=>go("V",formId));
      formDefense.Name="FormDefense"+formId;formDefense.ForeColor=link;y+=31;
      if(formLevels.ContainsKey(formId)){
       var details=button(body,formNames[formId]+UI.T(" · 特性与升级招式 ›"," · Abilities and moves ›"),6,y,width,()=>go("F",formId));
       details.Name="FormLevels"+formId;details.ForeColor=link;
       details.Height=Math.Max(28,TextRenderer.MeasureText(details.Text,details.Font,new Size(Math.Max(1,width-16),0),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height+8);
       y+=details.Height+3;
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
     int headerTop=y;
     row(UI.T("进化路线","Evolution"),gold);
     bool showParent=parent>0&&(!GbaTracker||showPreEvolutions);
     if(GbaTracker){
      if(parent>0){
       var preSwitch=new CheckBox{Name="ShowPreEvolutions",Checked=showPreEvolutions,AutoSize=true,
        ForeColor=link,Cursor=Cursors.Hand,Text=UI.T("进化前","Show Pre Evolutions")};
       body.Controls.Add(preSwitch);
       var size=preSwitch.GetPreferredSize(Size.Empty);
       int top=size.Width+96>width?y:headerTop;
       preSwitch.Location=new Point(6+width-size.Width,top);
       y=Math.Max(y,top+size.Height+4);
       preSwitch.Click+=(sender,args)=>{
        showPreEvolutions=preSwitch.Checked;
        try{SavePanelOptions();}
        catch(IOException ex){logError=ex.Message;}
        catch(UnauthorizedAccessException ex){logError=ex.Message;}
        int pos=-body.AutoScrollPosition.Y;
        render("P",id);
        body.AutoScrollPosition=new Point(0,pos);
       };
      }
      var chain=new List<int>();
      if(showParent)chain.Add(parent);
      chain.Add(id);
      foreach(var pair in book.pokemon)if(pair.Value[3]==p[1])chain.Add(pair.Key);
      if(chain.Count>1){
       int x=6;
       for(int n=0;n<chain.Count;n++){
        int dex=chain[n];
        bool current=dex==id;
        if(n>0&&(current||chain[n-1]==id)){
         var arrow=new Label{Text="›",TextAlign=ContentAlignment.MiddleCenter,ForeColor=muted};
         arrow.SetBounds(x,y,14,36);body.Controls.Add(arrow);x+=14;
        }
        if(x+36>width+6){x=6;y+=40;}
        int slot=book.slot[dex];
        var icon=button(body,"",x,y,36,()=>{if(!current)go("P",dex);});
        icon.Name="EvolutionIcon"+dex;icon.AccessibleName=name("P",dex);
        icon.Height=36;
        if(current){
         icon.BackColor=active;icon.FlatAppearance.BorderSize=1;icon.FlatAppearance.BorderColor=gold;
         icon.TabStop=false;icon.Cursor=Cursors.Default;
        }
        icon.Paint+=(sender,args)=>Sprite(args.Graphics,slot,2,2,32);
        int evolved=dex==parent?id:dex;
        string rule;
        string hint=icon.AccessibleName;
        if(!current&&book.text.TryGetValue("E"+evolved,out rule))hint+=Environment.NewLine+EvolutionRule(evolved,rule,null);
        tip.SetToolTip(icon,hint);
        icon.Disposed+=(sender,args)=>tip.SetToolTip(icon,null);
        x+=40;
       }
       y+=40;
      }
     }
     if(showParent){
      jump("P",parent,UI.T("进化前   ","From   "));
      string previous;
      if(book.text.TryGetValue("E"+id,out previous))row(EvolutionRule(id,previous,null),muted);
     }
     int branches=0;
     foreach(var entry in book.pokemon)if(entry.Value[3]==p[1]){
      branches++;
      jump("P",entry.Key,UI.T("进化为   ","To   "));
      string condition;if(book.text.TryGetValue("E"+entry.Key,out condition))row(EvolutionRule(entry.Key,condition,null),muted);
     }
     if(branches==0)row(parent>0?UI.T("已是最终进化","Fully evolved"):UI.T("本作无进化路线","No evolution in this game"),muted);
     drawLevels(p[5]);
     if(levelScroll>=0)scrollTo=levelScroll;
    }else{
     if(k=="M"){
      string[] move=info[id-1].Split();int type=Array.IndexOf(types,move[0]);
      if(id==237&&GbaTracker){
       type=-1;
       for(int i=0;i<4;i++)if(ScreenMove(i)==id){type=MoveType(id,ViewedMember);break;}
       if(type<0)type=types.Length-1;
      }
      row((type>=0?typeNames[type]:move[0])+"   PP "+move[2]+"   "+UI.T("威力 ","Pow ")+ListedBasePower(id,move[1])+"   "+UI.T("命中 ","Acc ")+(move[3]=="0"?"—":move[3]),link);
     }
     if(k=="M"){
      // Hidden Power has no fixed category in Gen III without a user.
      if(!(generation==3&&id==237)){
       int category=DamageClass(id,Array.IndexOf(types,info[id-1].Split()[0]));
       var caption=new Label{Name="MoveCategory",Text=category==1?"Physical":category==2?"Special":"Status",
        ForeColor=Color.White,AutoSize=true,Padding=new Padding(category==0?0:14,0,0,0),Location=new Point(6,y)};
       if(category!=0)caption.Paint+=(sender,args)=>PixelIcon(args.Graphics,category==1?physicalIcon:specialIcon,
        1,Math.Max(0,(caption.Height-7)/2),category==1?"physical":"special");
       body.Controls.Add(caption);
       y+=Math.Max(16,caption.PreferredHeight)+5;
      }
      string details=MoveDetails(id);if(details!="")row(details,gold);
     }
     string extra=k=="A"?EmeraldNote(id):"";
     if(extra!=""){
      row(UI.T("绿宝石","In Emerald"),gold);
      row(extra,link);
     }
     bool translated=!UI.English&&generation<7&&book.text[k+id]!=book.english[k+id];
     if(translated)row("第七世代中文说明",muted);
     row(book.text[k+id],Color.White);
     if(translated){
      row("早期版本英文说明",gold);
      row(book.english[k+id],muted);
     }
     string summary=TrackerNote(k,id);
     if(summary!=""&&summary!=book.english[k+id]){
      row(NoteSource,gold);
      row(summary,link);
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
     if((NdsRows||CubeStats)&&(k=="M"||k=="A")){
      var results=new List<Tuple<int,List<int>>>();
      var labels=new List<string>();
      foreach(var group in TrainerPages())foreach(var battle in group.entries){
       if(battle[0]!="D")continue;
       if(!allBranches&&observedBranch!=null&&battle.Length>=12&&battle[11]!="0"&&battle[11]!=observedBranch)continue;
       int trainer=int.Parse(battle[2]);
       List<int[]> team;
       if(!trainerTeams.TryGetValue(trainer,out team))continue;
       var found=new List<int>();
       for(int slot=0;slot<team.Count;slot++){
        var mon=team[slot];
        // Use this battle's four moves, not the species' entire learnset.
        int variant;
        int dexKey=rosterForms.TryGetValue(mon,out variant)&&formStats.ContainsKey(variant)?variant:mon[1];
        if(k=="M"?Array.IndexOf(mon,id,5)>=0:matches.Contains(dexKey))found.Add(slot);
       }
       if(found.Count==0)continue;
       string title=battle[3]==""?group.title+(battle.Length>=12?" "+battle[10]:""):
        UI.English||battle[9]==""?battle[3]:battle[9];
       labels.Add(title+"  #"+trainer);
       results.Add(Tuple.Create(trainer,found));
      }
      row(UI.T("训练家  ","Trainers  ")+results.Count+(k=="A"?UI.T("   可能拥有此特性","   Possible ability"):""),gold);
      if(observedBranch!=null)drawBranches(23);
      if(results.Count>0){
       var trainersList=new ListBox{Name="TrainerMatches",IntegralHeight=false,BorderStyle=BorderStyle.None,
        DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=29,ForeColor=link,BackColor=normal};
       trainersList.SetBounds(6,y,width,Math.Min(4,results.Count)*29);
       trainersList.DrawItem+=(sender,args)=>{
        if(args.Index<0||args.Index>=results.Count)return;
        args.DrawBackground();
        var result=results[args.Index];
        int side=TrainerIconSize(args.Bounds.Width,result.Item2.Count);
        int left=args.Bounds.Right-side*result.Item2.Count;
        TextRenderer.DrawText(args.Graphics,trainersList.Items[args.Index].ToString(),trainersList.Font,
         new Rectangle(args.Bounds.X+3,args.Bounds.Y,left-4,args.Bounds.Height),args.ForeColor,
         TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        foreach(int slot in result.Item2){
         var iconMember=trainerTeams[result.Item1][slot];
         int variant;
         rosterForms.TryGetValue(iconMember,out variant);
         Sprite(args.Graphics,book.slot[iconMember[1]],left,args.Bounds.Y+(29-side)/2,side,false,null,variant);
         left+=side;
        }
        args.DrawFocusRectangle();
       };
       foreach(var result in results){
        var memberNames=result.Item2.ConvertAll(slot=>RosterSpecies(trainerTeams[result.Item1][slot]));
        trainersList.Items.Add(labels[trainersList.Items.Count]+"   "+String.Join(", ",memberNames.ToArray()));
       }
       int hoverTrainer=-1;
       trainersList.MouseMove+=(sender,args)=>{
        int index=trainersList.IndexFromPoint(args.Location);
        if(index==hoverTrainer)return;
        hoverTrainer=index;
        tip.SetToolTip(trainersList,index<0?"":trainersList.Items[index].ToString());
       };
       Action<int,int> openTrainer=(idx,icon)=>{
        var target=results[idx];
        trainerPicks[target.Item1]=target.Item2[icon];
        go("T",target.Item1);
       };
       BindDexResults(trainersList,idx=>openTrainer(idx,0),(idx,point)=>{
        var bounds=trainersList.GetItemRectangle(idx);
        int count=results[idx].Item2.Count;
        int side=TrainerIconSize(bounds.Width,count);
        int left=bounds.Right-count*side;
        openTrainer(idx,point.X<left?0:Math.Min(count-1,(point.X-left)/side));
       });
       body.Controls.Add(trainersList);y+=trainersList.Height+5;
      }
     }
     if(k=="M")foreach(var machine in machineList){
      if(machine.move!=id)continue;
      row(machine.code+"   "+UI.T("可学宝可梦","Compatible Pokémon")+"   "+machine.learners.Length,gold);
      var learners=new ListBox{Name="Learners"+machine.code,IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=link,BackColor=normal};
      learners.SetBounds(6,y,width,Math.Min(100,machine.learners.Length*learners.ItemHeight+3));
      var keysByDex=new List<int>(machine.learners);
      keysByDex.Sort((a,b)=>(uniqueMachineForms.Contains(a)?a:a*32).CompareTo(uniqueMachineForms.Contains(b)?b:b*32));
      foreach(int key in keysByDex)learners.Items.Add((uniqueMachineForms.Contains(key)?key/32:key).ToString("000")+"   "+MachineSpecies(key));
      BindDexResults(learners,idx=>{
       int key=keysByDex[idx];
       go(uniqueMachineForms.Contains(key)?"L":"P",key);
      });
      body.Controls.Add(learners);y+=learners.Height+5;
     }
     if(matches.Count>0){
      row((k=="A"?UI.T("拥有此特性","With this ability"):UI.T("升级习得","Learn by level"))+"   "+matches.Count,gold);
      var list=new ListBox{IntegralHeight=false,BorderStyle=BorderStyle.None,ForeColor=link,BackColor=normal};
      list.SetBounds(6,y,width,Math.Min(100,matches.Count*list.ItemHeight+3));
      list.Name="DexMatches";
      matches.Sort((a,b)=>(formLevels.ContainsKey(a)?(a&32767):a*32).CompareTo(formLevels.ContainsKey(b)?(b&32767):b*32));
      var targets=new List<int>();
      var speciesTitles=new List<string>();
      var hints=new List<string>();
      foreach(int index in matches){
       bool variant=formLevels.ContainsKey(index);
       int dex=variant?formStats[index][0]:index;
       string title=dex.ToString("000")+"   "+name("P",dex)+(variant?" · "+formNames[index]:"");
       IEnumerable<string> details=NdsRows&&k=="M"?MoveWindows(variant?formLevels[index]:book.pokemon[index][5],id):
        new[]{NdsRows?AbilityCount(index):""};
       foreach(string hint in details){
        targets.Add(index);speciesTitles.Add(title);hints.Add(hint);
        list.Items.Add(hint==""?title:title+"   "+hint);
       }
      }
      if(NdsRows){
       list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=29;
       list.Height=Math.Min(4,targets.Count)*list.ItemHeight;
       list.DrawItem+=(sender,args)=>{
        int at=args.Index;
        if(at<0||at>=targets.Count)return;
        args.DrawBackground();
        int key=targets[at],form=formLevels.ContainsKey(key)?key:0;
        int dex=form==0?key:formStats[key][0];
        var bounds=args.Bounds;
        Sprite(args.Graphics,book.slot[dex],bounds.Left,bounds.Top,28,false,null,form);
        int hintWidth=TextRenderer.MeasureText(args.Graphics,hints[at],list.Font).Width+3;
        var style=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(args.Graphics,speciesTitles[at],list.Font,
         new Rectangle(bounds.Left+29,bounds.Top,bounds.Width-29-hintWidth,bounds.Height),
         args.ForeColor,style|TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(args.Graphics,hints[at],list.Font,
         new Rectangle(bounds.Right-hintWidth,bounds.Top,hintWidth,bounds.Height),
         (args.State&DrawItemState.Selected)!=0?args.ForeColor:gold,style|TextFormatFlags.Right);
        args.DrawFocusRectangle();
       };
       int hovered=-1;
       list.MouseMove+=(sender,args)=>{
        int index=list.IndexFromPoint(args.Location);
        if(index==hovered)return;
        hovered=index;
        tip.SetToolTip(list,index<0?"":list.Items[index].ToString());
       };
      }
      BindDexResults(list,idx=>go(formLevels.ContainsKey(targets[idx])?"F":"P",targets[idx]));
      body.Controls.Add(list);
     }
    }
    body.ResumeLayout();
    if(scrollTo>=0||selectedEncounter!=null){
     // WinForms ignores AutoScrollPosition until the scrollable panel exists.
     if(!body.Created)body.CreateControl();
     body.PerformLayout();
     if(selectedEncounter!=null){
      int top=selectedEncounter.Top-body.AutoScrollPosition.Y;
      scrollTo=top+selectedEncounter.Height<=body.ClientSize.Height?0:
       Math.Max(0,top-(body.ClientSize.Height-selectedEncounter.Height)/2);
     }
     body.AutoScrollPosition=new Point(0,scrollTo);
    }
   };
   if(hoenn||kanto||ds||CubeStats)refreshTrainerView=()=>{
    bool ownerChanged=ndsDex&&dexOwner!=recordFile;
    dexOwner=recordFile;
    if(ownerChanged&&kind=="P"&&pokemonGrid.group==1){
     if(refreshGrid!=null){pokemonGrid.page=0;refreshGrid();return;}
     if(detailOrder!=null)detailOrder=FindSpecies(pokemonGrid).ConvertAll(hit=>hit.id);
    }
    if(refreshGrid!=null&&kind=="J"){refreshGrid();return;}
    if((kind=="R"&&!NdsRows&&selected>0)||kind=="T"||(ownerChanged&&kind=="P"&&selected>0)||
       (branchSeen!=branchRevision&&selected>0&&(kind=="R"||kind=="G"||kind=="M"||kind=="A"))){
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
