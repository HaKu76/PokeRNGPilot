using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

// Offline NDS power checks. Run from the repository root.
// TrackerPowerNds.exe zh|en [build directory or executable] [ndstracker directory or MoveData.lua]
// Upstream: constants/MoveData.lua, utils/MoveUtils.lua and ui/MainScreen.lua.
static class TrackerPowerNds {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type type;
 static Control panel;
 static int gen,total;
 static string code,source;
 static readonly HashSet<int> compared=new HashSet<int>();
 static string[] info;
 static long[][] slots;
 static long[] user,foe;
 static Dictionary<long[],long[]> live;
 static readonly HashSet<string> errors=new HashSet<string>();
 static object Get(string field){return type.GetField(field,Instance).GetValue(panel);}
 static void Set(string field,object value){type.GetField(field,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(string actual,string expected,string label){
  total++;
  if(actual!=expected)errors.Add("Gen "+gen+" "+label+" expected "+expected+", got "+actual);
 }
 static string Base(int move){return info[move-1].Split()[1];}
 static void Power(int move,string expected,int index=0){
  var mon=slots[(int)Get("pick")];
  string actual=(string)Call("MovePower",move,mon,index,Base(move));
  Check(actual,expected,"move "+move+" slot "+Get("pick")+" dynamic "+Get("variablePower"));
 }
 static Dictionary<int,string> Markers(){
  var values=new Dictionary<int,string>{
   {67,"WT"},{175,"<HP"},{179,"<HP"},{216,">FR"},{217,"RNG"},{218,"<FR"},
   {222,"RNG"},{237,"VAR"},{284,">HP"},{323,">HP"},{360,"<SP"},{363,"BRY"},
   {374,"ITM"},{376,"<PP"},{378,">HP"},{386,"STA"},{447,"WT"},{462,">HP"}
  };
  if(gen==5){
   values.Add(251,"VAR");values.Add(484,">WT");values.Add(486,">SP");values.Add(515,"HP");values.Add(535,">WT");
  }
  return values;
 }
 // Detect new or changed marker rows once per generation.
 static void CompareSource(Dictionary<int,string> expected){
  if(!compared.Add(gen))return;
  int count=0;
  foreach(Match match in Regex.Matches(source,@"\bid\s*=\s*""(\d+)"",.*?\bpower\s*=\s*([^\r\n]+)",RegexOptions.Singleline)){
   int id=int.Parse(match.Groups[1].Value);
   if(id>info.Length)continue;
   var alternatives=Regex.Matches(match.Groups[2].Value,@"""([^""]+)""");
   if(alternatives.Count==0)continue;
   string value=alternatives[alternatives.Count==1?0:gen-1].Groups[1].Value;
   if(!Regex.IsMatch(value,@"[A-Z]"))continue;
   string marker;
   expected.TryGetValue(id,out marker);
   Check(marker,value,"upstream marker "+id);
   count++;
  }
  Check(count.ToString(),expected.Count.ToString(),"upstream marker count");
 }
 static long[] Member(int species){
  var member=new long[41];
  member[0]=species;member[1]=species;member[2]=42;member[4]=member[10]=100;
  member[11]=1;member[12]=376;member[13]=2;
  for(int i=32;i<39;i++)member[i]=6;
  return member;
 }
 static void CheckMarkers(){
  var markers=Markers();CompareSource(markers);
  Set("variablePower",false);
  slots[6]=foe;
  for(int id=1;id<=info.Length;id++){
   string marker;markers.TryGetValue(id,out marker);
   Check((string)Call("PowerMarker",id),marker,"marker "+id);
   if(marker==null)continue;
   Power(id,marker);
   Check((string)Call("ListedBasePower",id,Base(id)),marker,"listed "+id);
   var rows=(System.Collections.IList)Call("MoveTargets",id,0);
   Check(rows.Count.ToString(),"1","detail rows "+id);
   if(rows.Count==1)Check((string)rows[0].GetType().GetField("power",Instance).GetValue(rows[0]),marker,"detail "+id);
   Call("SetMoveGrid",id,"Power",0);
   Check((string)Get("gridPower"),marker,"hover "+id);
   Call("SetMoveGrid",id,"Power",-1);
   Check((string)Get("gridPower"),marker,"history "+id);
  }
  slots[6]=null;
  Power(251,gen==4?"10":"VAR");Power(1,"40");
  Set("variablePower",true);
  foreach(int id in new[]{217,222,360,363,374})Power(id,markers[id]);
  if(gen==5)foreach(int id in new[]{251,486,515})Power(id,markers[id]);
  foreach(int id in new[]{67,447,378,386,462})Power(id,markers[id]);
  if(gen==5){Power(484,">WT");Power(535,">WT");}
  Power(362,"65");
 }
 static void HpAndFriendship(){
  // MoveUtils.calculateLowHPBasedDamage uses strict decimal percentage cutoffs.
  user[4]=10000;
  int[] hp={1,416,417,1041,1042,2082,2083,3541,3542,6874,6875,10000,0,10001};
  string[] low={"200","200","150","150","100","100","80","80","40","40","20","20","—","—"};
  for(int i=0;i<hp.Length;i++){
   user[10]=hp[i];
   Power(175,low[i]);Power(179,low[i]);
  }
  foreach(int move in new[]{284,323}){
   user[10]=1;Power(move,"1");
   user[10]=1700;Power(move,"26");
   user[10]=10000;Power(move,"150");
   user[10]=0;Power(move,"—");
  }
  user[4]=0;Power(175,"—");Power(323,"—");
  user[4]=user[10]=100;
  // MainScreen.readMovesIntoUI applies Return before checkForVariableMoves.
  foreach(bool dynamicPower in new[]{false,true}){
   Set("variablePower",dynamicPower);
   foreach(int fr in new[]{0,249,250,252,253,255}){
    user[30]=fr;Power(216,fr>=250?(fr*2/5).ToString():">FR");Power(218,"<FR");
   }
  }
  foreach(int fr in new[]{-1,256}){user[30]=fr;Power(216,"—");Power(218,"—");}
  Set("nearMaxFriendshipPower",false);
  user[30]=125;Power(216,"50");Power(218,"52");
  Set("nearMaxFriendshipPower",true);
  user[30]=0;
  Set("pick",6);
  foe[30]=255;
  foreach(int id in new[]{175,179,216,218,284,323})Power(id,Markers()[id]);
  Set("enemyVitalsPower",true);
  Power(175,"20");Power(323,"150");Power(216,"102");
  Set("enemyVitalsPower",false);Set("pick",0);
 }
 static void TrumpCard(){
  string[] powers={"0","200","80","60","50","40","40","40","40"};
  user[18]=376;
  for(int i=0;i<powers.Length;i++){user[19]=i;Power(376,powers[i],3);}
  user[19]=-1;Power(376,"<PP",3);
  user[19]=3;
  Set("pick",6);
  Call("TrackSpeciesMoves",foe,1);
  foreach(bool tracked in new[]{false,true}){
   Set("trackedFoeMoves",tracked);Set("actualPP",false);
   Power(376,"40"); // Base PP 5 is public even when true PP is hidden.
   Set("actualPP",true);Power(376,"80");
   foe[13]=0;Power(376,"0");foe[13]=2;
  }
  // The recorded row can now refer to a different live move slot, or to no
  // matching slot at all. Do not reveal an unrelated move's remaining PP.
  foe[12]=1;foe[13]=1;Power(376,"40");
  foe[16]=376;foe[17]=3;Power(376,"60");
  Power(237,"VAR");
  Set("trackedFoeMoves",false);Set("pick",0);
 }
 static void TargetPower(){
  slots[6]=foe;
  live[user]=new long[9];live[foe]=new long[9];
  int[] weights={99,100,249,250,499,500,999,1000,1999,2000};
  for(int i=0;i<weights.Length;i++){
   live[foe][4]=weights[i];
   string power=(20+20*((i+1)/2)).ToString();
   Power(67,power);Power(447,power);
  }
  if(gen==5){
   live[user][4]=600;
   int[] targets={120,121,150,151,200,201,300,301};
   string[] expected={"120","100","100","80","80","60","60","40"};
   for(int i=0;i<targets.Length;i++){
    live[foe][4]=targets[i];Power(484,expected[i]);Power(535,expected[i]);
   }
  }
  foreach(int id in new[]{378,462}){
   foe[10]=100;Power(id,gen==4?"121":"120");
   foe[10]=50;Power(id,gen==4?"61":"60");
   foe[10]=101;Power(id,"—");
   foe[10]=0;Power(id,"—");
  }
  Power(67,"—");Power(386,"—");
  foe[10]=100;
  Power(386,"60");
  foe[32]=0;foe[37]=7;foe[38]=8;Power(386,"120");
  foe[33]=12;Power(386,"200");foe[33]=13;Power(386,"—");
  slots[6]=new long[32];Power(386,"60");
  slots[6]=new long[35];Power(386,"—");
  slots[6]=foe;foe[33]=6;
  Set("ordinaryDouble",true);Power(386,"120/—");
  slots[7]=Member(4);Power(386,"120/60");
  slots[7][10]=0;Power(386,"120/—");
  slots[7]=null;Set("ordinaryDouble",false);
  Power(386,"120");
 }
 static void Run(){
  info=(string[])Get("info");slots=(long[][])Get("slots");
  gen=(int)Get("generation");
  live=(Dictionary<long[],long[]>)Get("liveBattlers");
  Set("pick",0);Set("lead",0);Set("showFirstFight",true);Set("trackedFoeMoves",false);
  Set("nearMaxFriendshipPower",true);Set("enemyVitalsPower",false);
  user=slots[0]=Member(1);foe=Member(7);
  CheckMarkers();TargetPower();HpAndFriendship();TrumpCard();
 }
 [STAThread] static int Main(string[] args){
  string exe=Path.GetFullPath(args.Length>1?args[1]:"build/Nds/PokeRNGPilot.exe");
  if(Directory.Exists(exe))exe=Path.Combine(exe,"PokeRNGPilot.exe");
  string path=Path.GetFullPath(args.Length>2?args[2]:"work/ndstracker/ironmon_tracker/constants/MoveData.lua");
  if(Directory.Exists(path))path=Path.Combine(path,"ironmon_tracker/constants/MoveData.lua");
  if(!File.Exists(exe))Console.Error.WriteLine("Missing PokeRNGPilot build: "+exe);
  if(!File.Exists(path))Console.Error.WriteLine("Missing NDS tracker reference: "+path);
  if(!File.Exists(exe)||!File.Exists(path))return 2;
  source=File.ReadAllText(path);
  var app=Assembly.LoadFrom(exe);
  type=app.GetType("Pilot+TeamPanel");
  bool english=args.Length>0&&args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,english);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-nds-power-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string id in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"})foreach(int width in new[]{300,355}){
    code=id;
    using(panel=(Control)Activator.CreateInstance(type,new object[]{id})){
     Set("recordRoot",Path.Combine(scratch.FullName,id+width));
     panel.Size=new Size(width,234);Run();
    }
   }
   foreach(string error in errors)Console.Error.WriteLine(error);
   Console.WriteLine("NDS power "+(english?"en":"zh")+" 9 games x 2 widths, "+total+" checks, "+errors.Count+" unique mismatches");
   return errors.Count>0?1:0;
  }catch(Exception e){Console.Error.WriteLine(code+" "+e.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
