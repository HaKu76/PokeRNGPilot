using System;
using System.IO;
using System.Linq;
using System.Threading;

class CtrStarterTest {
 static void Check(string dir,string name,int offset,string ec,string pid,string iv){
  var rng=name.StartsWith("snap")?CtrTimeFinder.FromLive7(File.ReadAllBytes(Path.Combine(dir,name+".sfmt"))):
   CtrTimeFinder.FromLive6(File.ReadAllBytes(Path.Combine(dir,name+".mt")));
  var hit=rng.Search(DateTime.MinValue,0,offset,offset,0,0,CancellationToken.None).Single();
  if((string)hit[3]!=ec||(string)hit[4]!=pid||(string)hit[5]!=iv)
   throw new Exception(name+" "+string.Join(" ",hit));
  Console.WriteLine(name+" "+offset+" "+ec+" "+pid+" "+iv);
 }
 internal static void CheckEggFlag(){
  // EC 1 uses ABCD. Toggle only the egg flag with a valid checksum.
  foreach(bool egg in new[]{false,true}){
   var raw=new byte[232];
   raw[0]=1;raw[8]=104;raw[9]=1;
   if(egg)raw[119]=64;
   raw[6]=104;raw[7]=(byte)(1+raw[119]);
   uint key=1;
   for(int i=8;i<232;i+=2){
    key=Pilot.NextSeed(key);
    raw[i]^=(byte)(key>>16);raw[i+1]^=(byte)(key>>24);
   }
   var result=PartyReader.CtrGift(raw,egg);
   if(result==null||result.Species!=360||PartyReader.CtrGift(raw,!egg)!=null)
    throw new Exception("Gift egg flag");
   raw[6]^=1;
   if(PartyReader.CtrGift(raw,egg)!=null)throw new Exception("Gift egg checksum");
  }
 }
 static void Main(string[] args){
  CheckEggFlag();
  try{Run(args);}catch(Exception e){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
 }
 static void Run(string[] args){
  var six=CtrStarterScene.List("EK2");
  string no=Path.Combine(args[0],"653","no.png");
  if(File.Exists(no))using(var image=new System.Drawing.Bitmap(no)){
   if(six.Any(s=>s.Matches(image)))throw new Exception("No selected");
  }
  var y=new CtrStarterPlan(six[1],File.ReadAllBytes(Path.Combine(args[0],"anchor.mt")),0);
  y.CheckSeed(0);
  if(y.Seed.HasValue)throw new Exception("Unverified MT seed");
  if(args.Length>1){
   int[] frames={14478,14607,15144};
   for(int i=0;i<frames.Length;i++){
    var snapshot=File.ReadAllBytes(Path.Combine(args[1],"sun"+i+".sfmt"));
    var plan=new CtrStarterPlan(CtrStarterScene.List("BND")[0],snapshot,0);
    plan.CheckSeed(0xe398084a);
    if(plan.Seed!=0xe398084a||plan.SeedFrame!=frames[i])throw new Exception("Seed match");
    plan.CheckSeed(0xe398084b);
    if(plan.Seed.HasValue)throw new Exception("Wrong seed");
    var live=CtrTimeFinder.FromLive7(snapshot);
    var reference=new CtrTimeFinder(0xe398084a);
    for(int j=0;j<frames[i];j++)reference.Next();
    for(int j=0;j<2000;j++)
     if(live.Next()!=reference.Next())throw new Exception("SFMT "+i+" "+j);
    Console.WriteLine("Sun "+frames[i]+" OK");
   }
  }
  if(args.Length>2){
   string prompt=Path.Combine(args[2],"722","sun-nickname.png");
   if(File.Exists(prompt)){
    using(var image=new System.Drawing.Bitmap(prompt))
     if(!CtrStarterScene.Nickname(image))throw new Exception("Nickname");
    foreach(string img in new[]{"722/sun-after-b.png","722-wait.png","725-wait.png","728-wait.png","choose.png"})
     using(var image=new System.Drawing.Bitmap(Path.Combine(args[2],img)))
      if(CtrStarterScene.Nickname(image))throw new Exception("Premature B "+img);
   }
   Check(args[2],"snap722",115,"5CCF33A1","245C1D27","31/14/20/15/28/4");
   Check(args[2],"snap725",107,"C27F0410","7C9DF63D","15/11/12/21/26/11");
   Check(args[2],"snap728",118,"3224B107","5390C367","18/20/14/9/10/2");
  }
  string dir=args[0];
  Check(dir,"pre1",272,"FE47BCF5","BE2B0E82","19/8/12/21/17/9");
  Check(dir,"650b",272,"BD192D23","E57E5653","2/24/24/13/15/27");
  Check(dir,"653a",272,"7DC6364A","DF823C8E","15/28/28/16/24/6");
  Check(dir,"653b",274,"7DC6364A","DF823C8E","15/28/28/16/24/6");
  Check(dir,"656a",322,"5AA64372","1972881D","18/9/22/4/3/11");
  Check(dir,"656b",319,"9FB34355","714E7714","13/25/11/3/18/9");
  Check(dir,"anchor",272,"B67EF838","6900EFE3","23/20/6/15/22/4");
  Check(dir,"anchor",274,"BC18D682","A4B04351","6/15/22/4/22/6");
  if(args.Length>3)CheckDriver(args[3],"EKJ");
  if(args.Length>4)CheckDriver(args[4],"BNE");
  if(args.Length>5){
   CheckDriver(args[5],"ECR");
   using(var battle=new System.Drawing.Bitmap(Path.Combine(args[5],"OR258diag.png")))
    if(!CtrStarterScene.BattleMenu(battle))throw new Exception("OR battle");
   foreach(var scene in CtrStarterScene.List("ECR"))using(var wait=GuideImages.Load(scene.Guide))
    if(CtrStarterScene.BattleMenu(wait))throw new Exception("OR waiting");
  }
  if(args.Length>6)CheckDriver(args[6],"ECL");
  if(args.Length>7){
   CheckDriver(args[7],"A2A");
   string retry=Path.Combine(args[7],"725","retry-61");
   var scene=CtrStarterScene.List("A2A")[1];
   var actual=PartyReader.CtrGift(File.ReadAllBytes(retry+".pk"));
   var plan=new CtrStarterPlan(scene,File.ReadAllBytes(retry+".sfmt"),actual.Owner);
   var target=plan.Search(61,61,0,null,null,false,CancellationToken.None).Single();
   string log=File.ReadAllText(retry+".log");
   if(!target.Matches(actual)||!log.Contains("59   EC 58DE6CF5")||!log.TrimEnd().EndsWith("hit=True paused=True actual=61"))
    throw new Exception("US retry");
   using(var nickname=new System.Drawing.Bitmap(Path.Combine(args[7],"US722after.png")))
    if(!CtrStarterScene.Nickname(nickname))throw new Exception("US nickname");
  }
  if(args.Length>8)CheckDriver(args[8],"A2B");
  if(args.Length>9)CheckRoute2(args[9],"EK2");
  for(int j=87;j<Math.Min(args.Length,91);j++){
   int i=(j-87)%2;
   bool sapphire=j<89;
   var scene=CtrStarterScene.List(sapphire?"ECL":"ECR").Single(s=>s.Electrode&&s.SiteIndex==i);
   CheckDriverScene(args[j],scene);
   if(scene.Locked||!scene.StartsBattle||scene.TapSteps(0)!=5)throw new Exception("Electrode");
   foreach(string suffix in new[]{"Item","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(sapphire?"AS":"OR")+"101"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Electrode "+suffix);
   var field=new byte[44];field[0]=(byte)(sapphire?97:174);
   BitConverter.GetBytes(sapphire?513f+i*18:261f-i*18).CopyTo(field,32);
   BitConverter.GetBytes(2f).CopyTo(field,36);
   BitConverter.GetBytes(909f+i*18).CopyTo(field,40);
   int bit=1<<((sapphire?2:4)+i);
   if(!scene.ElectrodeReady(field,0)||scene.ElectrodeReady(field,bit))throw new Exception("Electrode event");
   BitConverter.GetBytes(sapphire?531f-i*18:243f+i*18).CopyTo(field,32);
   if(scene.ElectrodeReady(field,0))throw new Exception("Item");
  }
  for(int j=85;j<Math.Min(args.Length,87);j++){
   var scene=CtrStarterScene.List(j==85?"ECL":"ECR").Single(s=>s.Kecleon&&s.SiteIndex==3);
   CheckDriverScene(args[j],scene);
   var field=new byte[44];field[0]=9;
   BitConverter.GetBytes(1503f).CopyTo(field,32);
   BitConverter.GetBytes(74f).CopyTo(field,36);
   BitConverter.GetBytes(2403f).CopyTo(field,40);
   if(!scene.KecleonReady(field,2,106)||scene.KecleonReady(field,2,234)||scene.TapSteps(0)!=5)throw new Exception("Lavaridge");
   foreach(string suffix in new[]{"Reload","Before","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==85?"AS":"OR")+"352"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Lavaridge "+suffix);
  }
  for(int j=79;j<Math.Min(args.Length,85);j++){
   int i=(j-79)%3;
   string code=j<82?"ECL":"ECR";
   var scene=CtrStarterScene.List(code).Single(s=>s.Kecleon&&s.SiteIndex==i);
   if(!scene.Wild||scene.Locked||!scene.StartsBattle)throw new Exception("Route 120");
   if(scene.TapSteps(0)!=(i==1&&code=="ECR"?5:3)||scene.TapSteps(1)!=(i==1?5:3))throw new Exception("Route 120 input");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Reload","Before","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j<82?"AS":"OR")+"352"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Route 120 "+suffix);
   var field=new byte[44];field[0]=48;
   BitConverter.GetBytes(new[]{1917f,2115f,2259f}[i]).CopyTo(field,32);
   BitConverter.GetBytes(i==1?-52f:2f).CopyTo(field,36);
   BitConverter.GetBytes(new[]{2169f,2079f,3195f}[i]).CopyTo(field,40);
   int work=i==0?1:2,flags=i==0?60:i==1?230:218;
   if(!scene.KecleonReady(field,work,flags)||scene.KecleonReady(field,work,255)||scene.KecleonReady(field,0,flags))
    throw new Exception("Route 120 event");
   field[4]=1;
   if(scene.KecleonReady(field,work,flags))throw new Exception("Route 120 facing");
  }
  for(int j=77;j<Math.Min(args.Length,79);j++){
   var trade=CtrStarterScene.List(j==77?"ECL":"ECR").Single(s=>s.Skitty);
   CheckDriverScene(args[j],trade);
   if(trade.TradeOwner!=3239||trade.FixedIV[5]!=31||trade.StartsBattle||!trade.Trade||
      trade.Typical!=(j==77?2:3)||trade.TapSteps(0)!=(j==77?3:5))throw new Exception("Skitty");
   foreach(string file in new[]{"skittyRoom","skittyYes","300Wait","300Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==77?"AS":"OR")+file+".png")))
     if(trade.Matches(bmp)!=(file=="300Wait"))throw new Exception(file);
  }
  int[] birchSpecies={152,155,158,495,498,501,387,390,393};
  foreach(int j in new[]{175,176,183,184}.Where(i=>i<args.Length)){
   string title=j==175?"Sun":j==176?"Moon":j==183?"US":"UM";
   var scene=CtrStarterScene.List(j==175?"BND":j==176?"BNE":j==183?"A2A":"A2B").Single(s=>s.NurseryEgg);
   CheckDriverScene(args[j],scene);
   foreach(string suffix in scene.Ultra?new[]{"Ask","Yes","No","Refused","Wait","Hit"}:new[]{"Ask","Yes","No","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],title+"133"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Nursery "+suffix);
  }
  CheckAlolaTrade(args,173,false,66,410,9,1);
  CheckAlolaTrade(args,177,false,761,610507,16,1);
  CheckAlolaTrade(args,185,true,701,410,8,1);
  CheckAlolaTrade(args,187,true,714,610507,19,3);
  CheckAlolaTrade(args,189,false,61,590916,22,0);
  CheckAlolaTrade(args,191,true,339,590916,21,0);
  CheckAlolaTrade(args,193,true,24,10913,22,2);
  CheckAlolaTrade(args,195,false,440,10913,27,3);
  CheckAlolaTrade(args,197,true,709,610602,33,4);
  CheckAlolaTrade(args,199,false,76,610602,32,2);
  CheckAlolaTrade(args,201,true,422,610503,44,2);
  CheckAlolaTrade(args,203,false,762,610503,43,4);
  CheckAlolaTrade(args,205,true,128,581022,59,5);
  CheckAlolaTrade(args,207,false,663,581022,59,5);
  for(int j=171;j<Math.Min(args.Length,173);j++){
   var scene=CtrStarterScene.List(j==171?"BND":"BNE").Single(s=>s.Pikipek);
   CheckDriverScene(args[j],scene);
   var snapshot731=File.ReadAllBytes(Path.Combine(args[j],scene.Game+"731.sfmt"));
   var pk731=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(args[j],scene.Game+"731.pk")));
   if(pk731.MetLevel!=3||!pk731.IV.EndsWith("/1"))throw new Exception("Route 1 record");
   using(var shinyPlan=new CtrStarterPlan(scene,snapshot731,pk731.PID)){
    var locked=shinyPlan.Search(scene.Typical,scene.Typical,0,null,null,false,CancellationToken.None).Single();
    if(locked.PID!=(pk731.PID^0x10000000u)||locked.Shiny<16)throw new Exception("Route 1 shiny lock");
    if(shinyPlan.Search(scene.Typical,scene.Typical,0,null,new[]{31,31,31,31,31,0},false,CancellationToken.None).Any())
     throw new Exception("Route 1 fixed Speed");
   }
   using(var wait=new System.Drawing.Bitmap(Path.Combine(args[j],"731-wait.png")))
   using(var hit=new System.Drawing.Bitmap(Path.Combine(args[j],(j==171?"Sun":"Moon")+"731Hit.png")))
    if(!scene.Matches(wait)||scene.Matches(hit))throw new Exception("Route 1 screen");
  }
  for(int j=169;j<Math.Min(args.Length,171);j++){
   bool underwater=j==169;
   var scene=CtrStarterScene.List(underwater?"ECL":"ECR").Single(s=>s.Species==(underwater?249:250));
   CheckDriverScene(args[j],scene);
   var field=new byte[44];
   BitConverter.GetBytes(underwater?154:145).CopyTo(field,0);
   BitConverter.GetBytes(underwater?0:2).CopyTo(field,4);
   BitConverter.GetBytes(underwater?351f:99f).CopyTo(field,32);
   BitConverter.GetBytes(underwater?-26.89476f:355.625f).CopyTo(field,36);
   BitConverter.GetBytes(underwater?248f:729f).CopyTo(field,40);
   if(!scene.RingReady(field,0,0)||scene.RingReady(field,0,underwater?64:128))throw new Exception("Sea Mauville event");
   foreach(string suffix in new[]{"Ring","Sense","Prompt","No","Wait","Battle","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(underwater?"AS249":"OR250")+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Sea Mauville "+j+suffix);
  }
  for(int j=165;j<Math.Min(args.Length,169);j++){
   bool asVersion=j%2==1;
   int species=j<167?(asVersion?642:641):645;
   var scene=CtrStarterScene.List(asVersion?"ECL":"ECR").Single(s=>s.Species==species);
   if(!scene.Storm||scene.Locked||!scene.Legendary||scene.TapSteps(0)!=5||
      scene.AcceptsFlightParty(new[]{351})!=(species!=645)||scene.AcceptsFlightParty(new[]{641,642})!=(species==645)||
      scene.AcceptsFlightParty(new[]{641})||scene.AcceptsFlightParty(new[]{642})||scene.AcceptsFlightParty(new[]{351,641,642}))
    throw new Exception("Storm party");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Field","Flute","Sky","Time","No","Wait","Battle","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(asVersion?"AS":"OR")+species+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Storm "+species+suffix);
  }
  for(int j=161;j<Math.Min(args.Length,165);j++){
   bool asVersion=j%2==1;
   int species=j<163?(asVersion?483:484):487;
   var scene=CtrStarterScene.List(asVersion?"ECL":"ECR").Single(s=>s.Species==species);
   if(!scene.Rift||scene.Locked||!scene.Legendary||scene.TapSteps(0)!=5||
      scene.AcceptsFlightParty(new[]{480,481,482})!=(species!=487)||scene.AcceptsFlightParty(new[]{484,483})!=(species==487)||
      scene.AcceptsFlightParty(new[]{480,481})||scene.AcceptsFlightParty(new[]{483})||scene.AcceptsFlightParty(new[]{480,481,482,483,484}))
    throw new Exception("Rift party");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Field","Flute","Sky","Time","No","Wait","Battle","Hit"}){
    if(species!=487&&suffix=="No")continue;
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(asVersion?"AS":"OR")+species+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Rift "+species+suffix);
   }
  }
  for(int j=157;j<Math.Min(args.Length,161);j++){
   bool ray=j<159;
   string game=j%2==1?"ECL":"ECR";
   var scene=CtrStarterScene.List(game).Single(s=>s.SkyPillar&&s.Rayquaza==ray);
   var field=new byte[44];
   BitConverter.GetBytes(181).CopyTo(field,0);
   BitConverter.GetBytes(729f).CopyTo(field,32);
   BitConverter.GetBytes(92.00006f).CopyTo(field,36);
   BitConverter.GetBytes(531f).CopyTo(field,40);
   var story=ray?new byte[]{8,0,0,0,0,0,0,0,3,0}:new byte[]{9,0,0,0,0,0,0,0,4,0};
   int flags=ray?237:253;
   if(!scene.SkyPillarReady(field,story,flags)||scene.SkyPillarReady(field,story,255)||scene.TapSteps(0)!=5||!scene.Locked||!scene.Legendary)
    throw new Exception("Sky Pillar event");
   story[8]=(byte)(ray?4:3);
   if(scene.SkyPillarReady(field,story,flags))throw new Exception("Sky Pillar stage");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Field","Ladder","Door","Before","Talk1","Wait","Battle","Hit"}){
    if(ray&&suffix=="Talk1")continue;
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(game=="ECL"?"AS":"OR")+scene.Species+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Sky Pillar "+suffix);
   }
  }
  for(int j=155;j<Math.Min(args.Length,157);j++){
   var scene=CtrStarterScene.List(j==155?"ECL":"ECR").Single(s=>s.Regigigas);
   var field=new byte[44];
   BitConverter.GetBytes(158).CopyTo(field,0);
   BitConverter.GetBytes(1089f).CopyTo(field,32);
   BitConverter.GetBytes(2f).CopyTo(field,36);
   BitConverter.GetBytes(225f).CopyTo(field,40);
   if(!scene.RegigigasReady(field,112)||scene.RegigigasReady(field,96)||scene.TapSteps(0)!=5||scene.Locked||!scene.Legendary)
    throw new Exception("Regigigas event");
   BitConverter.GetBytes(261f).CopyTo(field,40);
   if(scene.RegigigasReady(field,112))throw new Exception("Regice position");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Door","Room","Talk1","Wait","Battle","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==155?"AS":"OR")+"486"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Regigigas "+suffix);
  }
  for(int j=153;j<Math.Min(args.Length,155);j++){
   var scene=CtrStarterScene.List(j==153?"ECL":"ECR").Single(s=>s.Kecleon&&s.SiteIndex==4);
   var field=new byte[44];
   BitConverter.GetBytes(337).CopyTo(field,0);
   BitConverter.GetBytes(225f).CopyTo(field,32);
   BitConverter.GetBytes(2f).CopyTo(field,36);
   BitConverter.GetBytes(387f).CopyTo(field,40);
   if(!scene.KecleonReady(field,5,0xdd)||scene.KecleonReady(field,5,0xde)||scene.KecleonReady(field,4,0xdd)||scene.TapSteps(0)!=5)
    throw new Exception("Mossdeep event");
   BitConverter.GetBytes(207f).CopyTo(field,32);
   if(scene.KecleonReady(field,5,0xdd))throw new Exception("Mossdeep position");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Door","Before","Yes","Scope","Reveal","Wait","Battle","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==153?"AS":"OR")+"Space"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Mossdeep "+suffix);
  }
  for(int j=151;j<Math.Min(args.Length,153);j++){
   foreach(int n in new[]{319,323}){
    var scene=CtrStarterScene.List(j==151?"ECL":"ECR").Single(s=>s.Species==n);
    if(scene.Locked||scene.StartsBattle||!scene.PartyGift||scene.TapSteps(0)!=5||!scene.ResortGift)throw new Exception("Resort gift");
    var pos=new byte[44];
    BitConverter.GetBytes(521).CopyTo(pos,0);
    BitConverter.GetBytes(2f).CopyTo(pos,36);
    BitConverter.GetBytes(153f).CopyTo(pos,40);
    foreach(float x in new[]{117f,153f}){
     BitConverter.GetBytes(x).CopyTo(pos,32);
     if(scene.ResortReady(pos)!=(x==(n==319?153:117)))throw new Exception("Resort position");
    }
    if(j==152&&n==319&&!scene.Candidates(null).SequenceEqual(new[]{3,2}))throw new Exception("Sharpedo offsets");
    CheckDriverScene(args[j],scene);
    foreach(string suffix in new[]{"Door","Before","Yes","Wait","After","Hit"})
     using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==151?"AS":"OR")+n+suffix+".png")))
      if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Resort "+n+suffix);
   }
  }
  for(int j=149;j<Math.Min(args.Length,151);j++){
   var scene=CtrStarterScene.List(j==149?"ECL":"ECR").Single(s=>s.Beldum);
   if(scene.Locked||scene.StartsBattle||!scene.PartyGift||scene.FixedIV[2]!=31||scene.FixedIV[4]!=31||scene.TapSteps(0)!=5)throw new Exception("Beldum");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Door","Wait","After","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==149?"AS":"OR")+"374"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Beldum "+suffix);
  }
  for(int j=131;j<Math.Min(args.Length,149);j++){
   string g=j%2==1?"AS":"OR";
   int idx=(j-131)/2,n=birchSpecies[idx],stage=idx/3;
   var scene=CtrStarterScene.List(g=="AS"?"ECL":"ECR").Single(s=>s.Species==n);
   CheckDriverScene(args[j],scene);
   if(!scene.Birch||!scene.PartyGift||scene.Locked||scene.StartsBattle||scene.TapSteps(0)!=5)
    throw new Exception("Birch gift "+n);
   string prefix=Path.Combine(args[j],g+n);
   var events=File.ReadAllText(prefix+"Event.txt").Split(' ').Select(int.Parse).ToArray();
   int choice=events[new[]{0,2,1}[stage]];
   for(int id=28;id<=36;id++)
    if(scene.BirchReady(id,events[3],events[4])!=(id==choice))throw new Exception("Birch selection "+n);
   if(scene.BirchReady(choice,events[3]+3,events[4])||scene.BirchReady(choice,events[3],events[4]+1))
    throw new Exception("Birch stage "+n);
   foreach(string tag in new[]{"Choice","Wait","After"})
    using(var bmp=new System.Drawing.Bitmap(prefix+tag+".png"))
     if(scene.Matches(bmp)!=(tag=="Wait"))throw new Exception(prefix+tag);
   var actual=PartyReader.CtrGift(File.ReadAllBytes(prefix+"probe0.pk"));
   if(actual==null||actual.Species!=n||actual.MetLevel!=5)throw new Exception(prefix);
   using(var plan=new CtrStarterPlan(scene,File.ReadAllBytes(prefix+"probe0.mt"),actual.Owner)){
    int frame=plan.Search(0,100,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(actual)).Frame;
    if(!plan.Offsets.Contains(frame))throw new Exception(prefix+" "+frame);
   }
  }
  int[] ringSpecies={243,243,244,244,245,245,638,638,639,639,640,640,480,480,481,481,482,482,485,485,488,488,644,643,646,646};
  for(int j=105;j<Math.Min(args.Length,105+ringSpecies.Length);j++){
   string g=j%2==1?"AS":"OR";
   int n=ringSpecies[j-105];
   var scene=CtrStarterScene.List(g=="AS"?"ECL":"ECR").Single(s=>s.Species==n);
   CheckDriverScene(args[j],scene);
   if(scene.Locked||!scene.Legendary||!scene.StartsBattle||scene.TapSteps(0)!=5)throw new Exception("Mirage ring");
   // Map, X, live height, Y, facing, event flag, branch.
   int[] ringData;
   switch(n){
    case 243: ringData=new[]{468,369,-34,117,0,2907,1};break;
    case 244: ringData=new[]{468,369,-34,117,0,2908,2};break;
    case 245: ringData=new[]{468,369,-34,117,0,2909,3};break;
    case 638: ringData=new[]{469,135,83,135,0,2921,1};break;
    case 639: ringData=new[]{469,135,83,135,0,2922,2};break;
    case 640: ringData=new[]{469,135,83,135,0,2923,3};break;
    case 480: ringData=new[]{526,369,-52,153,0,2912,1};break;
    case 481: ringData=new[]{526,369,-52,153,0,2913,2};break;
    case 482: ringData=new[]{526,369,-52,153,0,2914,3};break;
    case 485: ringData=new[]{167,261,2,135,0,2917,0};break;
    case 488: ringData=new[]{467,171,56,189,0,2920,0};break;
    case 644: ringData=new[]{527,387,38,369,0,2927,0};break;
    case 643: ringData=new[]{527,387,38,369,0,2926,0};break;
    case 646: ringData=new[]{528,369,-52,153,0,2929,0};break;
    default:throw new Exception("Missing ring fixture");
   }
   int flag=1<<(ringData[5]%8),expectedBranch=ringData[6];
   var ringField=new byte[44];
   BitConverter.GetBytes(ringData[0]).CopyTo(ringField,0);
   BitConverter.GetBytes(ringData[4]).CopyTo(ringField,4);
   for(int axis=0;axis<3;axis++)BitConverter.GetBytes((float)ringData[axis+1]).CopyTo(ringField,32+axis*4);
   if(ringData[0]==468)BitConverter.GetBytes(-33.999985f).CopyTo(ringField,36);
   for(int branch=0;branch<=3;branch++)
    if(scene.RingReady(ringField,branch,255^flag)!=(branch==expectedBranch))throw new Exception("Ring branch");
   if(scene.RingReady(ringField,expectedBranch,flag))throw new Exception("Ring event");
   foreach(int pos in new[]{0,4,32,36,40}){
    var wrong=(byte[])ringField.Clone();
    Array.Clear(wrong,pos,4);
    if(pos==4)wrong[pos]=1;
    if(scene.RingReady(wrong,expectedBranch,0))throw new Exception("Ring position "+pos);
   }
   foreach(string file in new[]{"Ring","Talk","Ask","Wait","Battle"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],g+n+file+".png")))
     if(scene.Matches(bmp)!=(file=="Wait"))throw new Exception(g+n+file);
   foreach(int probe in new[]{0,1}){
    string path=Path.Combine(args[j],g+n+"probe"+probe);
    var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"));
    if(actual==null||actual.Species!=n||actual.MetLevel!=50)throw new Exception(path);
    using(var plan=new CtrStarterPlan(scene,File.ReadAllBytes(path+".mt"),actual.Owner)){
     int frame=plan.Search(0,400,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(actual)).Frame;
     if(!plan.Offsets.Contains(frame))throw new Exception(path+" "+frame);
    }
   }
  }
  for(int j=99;j<Math.Min(args.Length,105);j++){
   string g=j%2==1?"AS":"OR";
   int n=377+(j-99)/2;
   var scene=CtrStarterScene.List(g=="AS"?"ECL":"ECR").Single(s=>s.Species==n);
   CheckDriverScene(args[j],scene);
   if(scene.Locked||!scene.Legendary||!scene.StartsBattle||scene.TapSteps(0)!=5)throw new Exception("Regi");
   var regiField=new byte[44];
   regiField[0]=new byte[]{77,158,159}[n-377];
   BitConverter.GetBytes(1089f).CopyTo(regiField,32);
   BitConverter.GetBytes(2f).CopyTo(regiField,36);
   BitConverter.GetBytes(261f).CopyTo(regiField,40);
   int flag=16<<(n-377);
   if(!scene.RegiReady(regiField,112^flag)||scene.RegiReady(regiField,flag))throw new Exception("Regi event flag");
   foreach(int offset in new[]{0,4,32,36,40}){
    regiField[offset]^=1;
    if(scene.RegiReady(regiField,0))throw new Exception("Regi field "+offset);
    regiField[offset]^=1;
   }
   foreach(string file in new[]{"Door","Wait","Battle"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],g+n+file+".png")))
     if(scene.Matches(bmp)!=(file=="Wait"))throw new Exception(g+n+file);
   foreach(int probe in new[]{0,1}){
    string path=Path.Combine(args[j],g+n+"probe"+probe);
    var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"));
    if(actual==null||actual.Species!=n||actual.MetLevel!=40)throw new Exception(path);
    using(var plan=new CtrStarterPlan(scene,File.ReadAllBytes(path+".mt"),actual.Owner)){
     int frame=plan.Search(0,400,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(actual)).Frame;
     if(!plan.Offsets.Contains(frame))throw new Exception(path+" "+frame);
    }
   }
  }
  for(int j=97;j<Math.Min(args.Length,99);j++){
   var scene=CtrStarterScene.List(j==97?"ECL":"ECR").Single(s=>s.Spiritomb);
   CheckDriverScene(args[j],scene);
   for(int probe=0;probe<2;probe++){
    string path=Path.Combine(args[j],(j==97?"AS":"OR")+"442probe"+probe);
    var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"));
    if(actual==null||actual.Species!=442||actual.MetLevel!=50)throw new Exception(path);
    using(var plan=new CtrStarterPlan(scene,File.ReadAllBytes(path+".mt"),actual.Owner)){
     int offset=probe==1?61:j==97?62:63;
     if(!plan.Offsets.OrderBy(v=>v).SequenceEqual(new[]{61,62,63})||
        !plan.Search(offset,offset,0,null,null,false,CancellationToken.None).Single().Matches(actual))
      throw new Exception("Spiritomb offset "+path);
    }
   }
   if(scene.Locked||!scene.StartsBattle||scene.Legendary||scene.TapSteps(0)!=3)throw new Exception("Spiritomb");
   var field=new byte[44];field[0]=155;field[4]=3;
   BitConverter.GetBytes(27f).CopyTo(field,32);
   BitConverter.GetBytes(-200.5f).CopyTo(field,36);
   BitConverter.GetBytes(423f).CopyTo(field,40);
   if(!scene.SpiritombReady(field,32,51)||scene.SpiritombReady(field,32,55)||scene.SpiritombReady(field,96,51))throw new Exception("Sea Mauville flags");
   // AS Room was captured after advancing the ellipsis. OR Room is still at the ellipsis.
   foreach(string file in new[]{"Room","Wait","Battle"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==97?"AS442":"OR442")+file+".png")))
     if(scene.Matches(bmp)!=(file=="Wait"||j==97&&file=="Room"))throw new Exception("Spiritomb "+file);
   if(args.Length>98)
    using(var before=new System.Drawing.Bitmap(Path.Combine(args[98],"OR442Room.png")))
     if(scene.Matches(before))throw new Exception("Spiritomb ellipsis");
  }
  for(int j=95;j<Math.Min(args.Length,97);j++){
   var egg=CtrStarterScene.List(j==95?"ECL":"ECR").Single(s=>s.Species==175);
   if(!egg.LavaridgeEgg||egg.Wynaut||!egg.PartyGift||egg.TapSteps(0)!=3)throw new Exception("Togepi");
   CheckDriverScene(args[j],egg);
   foreach(string file in new[]{"Reload","Before","Yes","Talk","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==95?"AS175":"OR175")+file+".png")))
     if(egg.Matches(bmp)!=(file=="Wait"))throw new Exception("Togepi "+file);
  }
  for(int j=93;j<Math.Min(args.Length,95);j++){
   var scene=CtrStarterScene.List(j==93?"ECL":"ECR").Single(s=>s.CaveOfOrigin);
   CheckDriverScene(args[j],scene);
   string path=Path.Combine(args[j],j==93?"ASorigina":"ORorigina");
   var state=File.ReadAllBytes(path+".mt");
   var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"));
   using(var plan=new CtrStarterPlan(scene,state,6214u|(34126u<<16))){
    if(actual==null||actual.MetLevel!=45||plan.Locate(state,actual,CancellationToken.None)!=(j==93?3933:3919))
     throw new Exception("Cave of Origin probe "+scene.Game);
   }
   if(!scene.Legendary||!scene.Locked||scene.TapSteps(0)!=3||!scene.Candidates(null).SequenceEqual(j==93?new[]{3935,3933}:new[]{3920,3919}))throw new Exception(scene.Game);
   foreach(string file in new[]{"Room","Reload","Wait","Battle","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==93?"AS382":"OR383")+file+".png")))
     if(scene.Matches(bmp)!=(file!="Hit"&&file!="Battle"))throw new Exception(scene.Game+" "+file);
  }
  for(int j=91;j<Math.Min(args.Length,93);j++){
   var trade=CtrStarterScene.List(j==91?"ECL":"ECR").Single(s=>s.Corsola);
   CheckDriverScene(args[j],trade);
   if(j==91){
    var origin=File.ReadAllBytes(Path.Combine(args[j],"AScorsola.mt"));
    var received=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(args[j],"AScorsola.pk")));
    var probe=new CtrStarterPlan(trade,origin,6214u|(34126u<<16));
    // Synthetic long-delay check on a recorded ORAS MT state, not a battle sample.
    var distant=probe.Search(3300,3300,0,null,null,false,CancellationToken.None).Single();
    distant.Frame=-1;
    if(probe.Locate(origin,distant,CancellationToken.None)!=3300)throw new Exception("Long Delay");
    distant.Owner^=1;
    try{probe.Locate(origin,distant,CancellationToken.None);throw new Exception("Wrong owner");}
    catch(InvalidDataException){}
    var result=probe.SearchFrom(origin,0,5,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(received));
    if(result.Frame!=2||result.EC!=0x6B78289Au||result.PID!=149660180||result.IV!="31/14/4/11/31/17"||
       result.Owner!=325||received.MetLevel!=50||!probe.Offsets.Contains(result.Frame))throw new Exception("AS Corsola probe");
   }
   if(trade.TradeOwner!=325||trade.FixedIV[0]!=31||trade.FixedIV[4]!=31||trade.StartsBattle||!trade.Trade||
      trade.Typical!=3||trade.TapSteps(0)!=5)throw new Exception("Corsola");
   foreach(string file in new[]{"corsolaRoom","corsolaYes","222Wait","222Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==91?"AS":"OR")+file+".png")))
     if(trade.Matches(bmp)!=(file=="222Wait"))throw new Exception(file);
  }
  for(int j=75;j<Math.Min(args.Length,77);j++){
   var scene=CtrStarterScene.List(j==75?"ECL":"ECR").Single(s=>s.Castform);
   if(scene.Locked||scene.StartsBattle||!scene.PartyGift||scene.FixedIV[3]!=31||scene.TapSteps(0)!=(j==75?3:5))throw new Exception("Castform");
   CheckDriverScene(args[j],scene);
   foreach(string suffix in new[]{"Before","Wait","Hit","Reload"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==75?"AS":"OR")+"351"+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Castform "+suffix);
  }
  for(int j=67;j<Math.Min(args.Length,75);j++){
   int i=(j-67)%4;
   var scene=CtrStarterScene.List(j<71?"ECL":"ECR").Single(s=>s.Voltorb&&s.SiteIndex==i);
   if(scene.Locked||scene.Legendary||!scene.StartsBattle||!scene.Wild)throw new Exception("New Mauville");
   CheckDriverScene(args[j],scene);
   using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],"100.png")))
    if(!scene.Matches(bmp))throw new Exception("New Mauville screen");
   var field=new byte[44];field[0]=139;field[4]=2;
   BitConverter.GetBytes(new[]{243f,459f,531f,567f}[i]).CopyTo(field,32);
   BitConverter.GetBytes(2f).CopyTo(field,36);
   BitConverter.GetBytes(new[]{369f,405f,405f,135f}[i]).CopyTo(field,40);
   if(!scene.VoltorbReady(field,new byte[2])||scene.VoltorbReady(field,BitConverter.GetBytes(128<<i)))throw new Exception("Ball flag");
   field[4]=0;
   if(scene.VoltorbReady(field,new byte[2]))throw new Exception("Ball facing");
  }
  for(int j=65;j<Math.Min(args.Length,67);j++){
   var scene=CtrStarterScene.List(j==65?"ECL":"ECR").Single(s=>s.EonTicket);
   var other=CtrStarterScene.List(j==65?"ECR":"ECL").Single(s=>s.EonTicket);
   if(scene.Locked||!scene.StartsBattle||!scene.Wild||scene.PartyGift)throw new Exception("Ticket battle");
   CheckDriverScene(args[j],scene);
   foreach(string name in new[]{"Reload","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==65?"AS381":"OR380")+name+".png")))
     if(scene.Matches(bmp)!=(name=="Wait")||other.Matches(bmp))throw new Exception("Ticket "+name);
   var field=new byte[44];field[0]=215;
   BitConverter.GetBytes(369f).CopyTo(field,32);
   BitConverter.GetBytes(38f).CopyTo(field,36);
   BitConverter.GetBytes(333f).CopyTo(field,40);
   var progress=new byte[]{4,0,1,0};
   if(!CtrStarterScene.TicketReady(field,progress)||CtrStarterScene.TicketReady(field,new byte[4]))throw new Exception("Ticket progress");
   field[4]=2;
   if(CtrStarterScene.TicketReady(field,progress))throw new Exception("Ticket facing");
  }
  for(int j=63;j<Math.Min(args.Length,65);j++){
   var scene=CtrStarterScene.List(j==63?"ECL":"ECR").Single(s=>s.IslandGift);
   var other=CtrStarterScene.List(j==63?"ECR":"ECL").Single(s=>s.IslandGift);
   CheckDriverScene(args[j],scene);
   foreach(string name in new[]{"Reload","Before","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==63?"AS380":"OR381")+name+".png")))
     if(scene.Matches(bmp)!=(name=="Wait")||other.Matches(bmp))throw new Exception("Island "+name);
  }
  for(int j=59;j<Math.Min(args.Length,61);j++){
   var egg=CtrStarterScene.List(j==59?"ECR":"ECL").Single(s=>s.Wynaut);
   CheckDriverScene(args[j],egg);
   var pos=new byte[44];pos[0]=9;pos[4]=2;
   BitConverter.GetBytes(1629f).CopyTo(pos,32);
   BitConverter.GetBytes(74f).CopyTo(pos,36);
   BitConverter.GetBytes(2529f).CopyTo(pos,40);
   var flags=new byte[20];
   for(int mask=0;mask<8;mask++){
    flags[0]=(byte)(0x10|((mask&1)<<3));
    flags[5]=(byte)((mask&2)<<2);
    flags[19]=(byte)((mask&4)<<3);
    if(CtrStarterScene.EggReady(360,pos,flags)!=((mask&3)==0)||
       CtrStarterScene.EggReady(175,pos,flags)!=(mask==5))throw new Exception("Egg flags "+mask);
   }
   flags[5]=0;
   pos[4]=0;
   if(CtrStarterScene.EggReady(175,pos,flags))throw new Exception("Togepi facing");
   flags[0]=0x10;
   if(CtrStarterScene.EggReady(360,pos,flags))throw new Exception("Wynaut facing");
   foreach(string name in new[]{"Reload","Before","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==59?"OR360":"AS360")+name+".png")))
     if(egg.Matches(bmp)!=(name=="Wait"))throw new Exception("Egg "+name);
  }
  for(int j=57;j<Math.Min(args.Length,59);j++){
   var pika=CtrStarterScene.List(j==57?"ECR":"ECL").Single(s=>s.Cosplay);
   CheckDriverScene(args[j],pika);
   var pos=new byte[44];pos[0]=242;
   BitConverter.GetBytes(441f).CopyTo(pos,32);
   BitConverter.GetBytes(261f).CopyTo(pos,40);
   if(!CtrStarterScene.CosplayReady(pos,1)||CtrStarterScene.CosplayReady(pos,0)||CtrStarterScene.CosplayReady(pos,2))throw new Exception("Contest progress");
   foreach(string name in new[]{"Reload","Before","Wait","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==57?"OR25":"AS25")+name+".png")))
     if(pika.Matches(bmp)!=(name=="Wait"))throw new Exception("Contest "+name);
  }
  for(int j=55;j<Math.Min(args.Length,57);j++){
   var trade=CtrStarterScene.List(j==55?"ECR":"ECL").Single(s=>s.Makuhita);
   CheckDriverScene(args[j],trade);
   if(trade.TradeOwner!=30724||trade.FixedIV[1]!=31||trade.StartsBattle)throw new Exception("Makuhita");
   foreach(string file in new[]{"makuRoom","makuYes","296Wait"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==55?"OR":"AS")+file+".png")))
     if(trade.Matches(bmp)!=(file=="296Wait"))throw new Exception(file);
  }
  for(int j=53;j<Math.Min(args.Length,55);j++){
   var nav=CtrStarterScene.List(j==53?"ECR":"ECL").Single(s=>s.NavTutorial);
   CheckDriverScene(args[j],nav);
   if(nav.Locked||PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(args[j],"battle.pk"))).MetLevel!=5)throw new Exception("DexNav");
   foreach(var name in new[]{"Wait","Reload","Hit"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],(j==53?"OR261":"AS261")+name+".png")))
     if(nav.Matches(bmp)!=(name=="Wait"))throw new Exception("DexNav "+name);
  }
  for(int w=51;w<Math.Min(args.Length,53);w++){
   string prefix=w==51?"OR":"AS";
   var worm=CtrStarterScene.List(w==51?"ECR":"ECL").Single(s=>s.Wurmple);
   CheckDriverScene(args[w],worm);
   foreach(string file in new[]{"Night.png",prefix+"265Wait.png",prefix+"265Hit.png"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[w],file)))
     if(worm.Matches(bmp)==file.EndsWith("Hit.png"))throw new Exception(file);
   var loc=new byte[44];
   loc[0]=23;loc[4]=2;
   BitConverter.GetBytes(1719f).CopyTo(loc,32);
   BitConverter.GetBytes(2f).CopyTo(loc,36);
   BitConverter.GetBytes(2691f).CopyTo(loc,40);
   var dex=new byte[0x898];
   if(!CtrStarterScene.WurmpleReady(loc,dex))throw new Exception("Route 101");
   foreach(int index in new[]{0x89,0xe9,0x149,0x1a9,0x896}){
    dex[index]=1;
    if(CtrStarterScene.WurmpleReady(loc,dex))throw new Exception("Already seen");
    dex[index]=0;
   }
  }
  if(args.Length>50){
   for(int i=0;i<6;i++){
    var bird=CtrStarterScene.List(i<3?"EKJ":"EK2").Single(s=>s.Bird&&s.Species==144+i%3);
    CheckDriverScene(args[45+i],bird);
    var pos=new byte[44];
    BitConverter.GetBytes(351).CopyTo(pos,0);
    BitConverter.GetBytes(333f).CopyTo(pos,32);
    BitConverter.GetBytes(-51f).CopyTo(pos,36);
    BitConverter.GetBytes(333f).CopyTo(pos,40);
    var roam=new byte[8];
    roam[0]=(byte)bird.Species;
    roam[7]=32;
    if(!bird.BirdReady(pos,roam,1)||bird.BirdReady(pos,roam,0))throw new Exception("Bird event");
    foreach(int p in new[]{0,4,32,36,40}){
     pos[p]^=1;
     if(bird.BirdReady(pos,roam,1))throw new Exception("Bird position");
     pos[p]^=1;
    }
    roam[7]=16;
    if(bird.BirdReady(pos,roam,1))throw new Exception("Still roaming");
    roam[7]=32;
    roam[0]=(byte)(144+(i+1)%3);
    if(bird.BirdReady(pos,roam,1))throw new Exception("Wrong species");
   }
  }
  if(args.Length>44){
   CheckDriverScene(args[43],CtrStarterScene.List("EKJ").Single(s=>s.Mewtwo));
   CheckDriverScene(args[44],CtrStarterScene.List("EK2").Single(s=>s.Mewtwo));
  }
  if(args.Length>42){
   CheckDriverScene(args[41],CtrStarterScene.List("EKJ").Single(s=>s.Zygarde));
   CheckDriverScene(args[42],CtrStarterScene.List("EK2").Single(s=>s.Zygarde));
  }
  if(args.Length>40){
   CheckExchange(args[39],"EKJ",280);
   CheckExchange(args[40],"EK2",280);
  }
  if(args.Length>38){
   for(int i=0;i<6;i++){
    var entries=CtrStarterScene.List(i<3?"EKJ":"EK2");
    var scene=entries.Single(s=>s.ShaunaChoice==i%3);
    CheckDriverScene(args[33+i],scene);
    using(var image=new System.Drawing.Bitmap(Path.Combine(args[33+i],scene.Species+".png")))
     foreach(var candidate in entries)
      if(candidate.Matches(image)!=candidate.Shauna)throw new Exception("Shauna mismatch "+candidate.Name);
   }
  }
  if(args.Length>32){CheckExchange(args[31],"EKJ",625);CheckExchange(args[32],"EK2",625);}
  if(args.Length>30){
   byte[] pos=new byte[44];
   BitConverter.GetBytes(341).CopyTo(pos,0);
   BitConverter.GetBytes(711f).CopyTo(pos,32);
   BitConverter.GetBytes(3f).CopyTo(pos,36);
   BitConverter.GetBytes(747f).CopyTo(pos,40);
   if(!CtrStarterScene.InFront(pos))throw new Exception("HQ position");
   pos[4]=1;
   if(CtrStarterScene.InFront(pos))throw new Exception("Facing away");
   foreach(var g in new[]{"EKJ","EK2"}){
    var scene=CtrStarterScene.List(g).Single(s=>s.Mascot);
    CheckDriverScene(args[g=="EKJ"?29:30],scene);
    foreach(string file in new[]{"XlegReload","YlegReload","YlegA","YlegB","YlegC"})
     using(var frame=new System.Drawing.Bitmap(Path.Combine(args[file[0]=='X'?29:30],file+".png")))
      if(scene.Matches(frame)!=((file[0]=='X')==(g=="EKJ")))throw new Exception("Legend "+g+" "+file);
   }
  }
  if(args.Length>28){
   foreach(var g in new[]{"EKJ","EK2"}){
    var scene=CtrStarterScene.List(g).Single(s=>s.Lapras);
    var folder=args[g=="EKJ"?27:28];
    CheckDriverScene(folder,scene);
    using(var declined=new System.Drawing.Bitmap(Path.Combine(folder,(g=="EKJ"?"X":"Y")+"lapNo.png")))
     if(scene.Matches(declined))throw new Exception("Lapras No");
   }
  }
  if(args.Length>26){
   foreach(var g in new[]{"EKJ","EK2"}){
    var scene=CtrStarterScene.List(g).Single(s=>s.Lucario);
    CheckDriverScene(args[g=="EKJ"?25:26],scene);
    using(var declined=new System.Drawing.Bitmap(Path.Combine(args[25],"XlucaNo.png")))
     if(scene.Matches(declined))throw new Exception("Lucario No");
   }
  }
  if(args.Length>24){CheckExchange(args[23],"EKJ",208);CheckExchange(args[24],"EK2",208);}
  for(int i=0;i<2&&args.Length>269+i;i++){
   string game=i==0?"BND":"BNE",islandDir=args[269+i],prefix=(i==0?"Sun":"Moon")+"Ex";
   var scene=CtrStarterScene.List(game).Single(s=>s.Exeggutor);
   if(!scene.Locked||!scene.StartsBattle||scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(islandDir,scene);
   foreach(string stage in new[]{"Far","Talk","Call","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(islandDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Call"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>267+i;i++){
   string game=i==0?"BND":"BNE",dirAltar=args[267+i],prefix=(i==0?"Sun":"Moon")+"AltarStory";
   var scene=CtrStarterScene.List(game).Single(s=>s.Altar);
   if(scene.Species!=791+i||!scene.Locked||!scene.StartsBattle||!scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(dirAltar,scene);
   foreach(string stage in new[]{"Far","Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dirAltar,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>271+i;i++){
   string game=i==0?"A2A":"A2B",dirTrail=args[271+i],prefix=(i==0?"US":"UM")+"Trail";
   var scene=CtrStarterScene.List(game).Single(s=>s.Trail);
   if(scene.Species!=791+i||!scene.Locked||!scene.StartsBattle||!scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(dirTrail,scene);
   foreach(string stage in new[]{"Away","Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dirTrail,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>273+i;i++){
   string game=i==0?"A2A":"A2B",dirNull=args[273+i],prefix=(i==0?"US":"UM")+"NullGift";
   var scene=CtrStarterScene.List(game).Single(s=>s.NullGift);
   if(scene.Species!=772||scene.Locked||scene.StartsBattle||!scene.PartyGift||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(dirNull,scene);
   foreach(string stage in new[]{"Intro","Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dirNull,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>275+i;i++){
   string game=i==0?"A2A":"A2B",dirPoi=args[275+i],prefix=(i==0?"US":"UM")+"Poi";
   var scene=CtrStarterScene.List(game).Single(s=>s.Poipole);
   if(scene.Species!=803||scene.Locked||scene.StartsBattle||!scene.PartyGift||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(dirPoi,scene);
   foreach(string stage in new[]{"Intro","Ask","Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dirPoi,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<10&&args.Length>277+i;i++){
   int species=new[]{618,695,450,561,150}[i/2], map=new[]{259,257,258,256,257}[i/2];
   string game=i%2==0?"A2A":"A2B",dirWild=args[277+i],prefix=(i%2==0?"US":"UM")+"Wild"+species;
   var scene=CtrStarterScene.List(game).Single(s=>s.SpaceWild&&s.Species==species);
   int slot=species==150?1:13,flags=0xfffe^(1<<slot);
   if(scene.SpaceWildMap!=map||scene.Locked!=(slot>10)||!scene.StartsBattle||scene.PartyGift||scene.TapSteps(0)!=110
      ||!scene.AcceptsSpaceWild(map,map+77,false,flags)||scene.AcceptsSpaceWild(map,map+77,true,flags)!=(slot<=10)
      ||scene.AcceptsSpaceWild(map+1,map+77,false,flags)||scene.AcceptsSpaceWild(map,map+76,false,flags)
      ||scene.AcceptsSpaceWild(map,map+77,false,0xffff)||scene.AcceptsSpaceWild(map,map+77,false,0))throw new Exception(prefix);
   for(int other=1;other<=15;other++)
    if(scene.AcceptsSpaceWild(map,map+77,false,0xffff^(1<<other))!=(other==slot))throw new Exception(prefix);
   CheckDriverScene(dirWild,scene);
   foreach(string stage in new[]{"Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dirWild,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<16&&args.Length>251+i;i++){
   int version=i/8*2+i%2,id=785+i%8/2;
   string game=new[]{"A2A","A2B","BND","BNE"}[version],shrine=args[251+i];
   string prefix=new[]{"US","UM","Sun","Moon"}[version]+"Tapu"+id;
   var scene=CtrStarterScene.List(game).Single(s=>s.Tapu&&s.Species==id);
   int map=(version<2?new[]{11,62,127,211}:new[]{7,52,107,182})[id-785];
   if(!scene.Locked||!scene.StartsBattle||!scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=5||scene.TapuMap!=map)throw new Exception(prefix);
   CheckDriverScene(shrine,scene);
   foreach(string stage in new[]{"Near","Touch","Cry","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(shrine,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Cry"))throw new Exception(prefix+" "+stage);
  }
  foreach(var ub in new[]{
   new{Index=250,Species=794,Map=253,Mask=32,Prefix="BFirst",Stages="Arrival Far Wait Hit"},
   new{Index=249,Species=797,Map=250,Mask=4,Prefix="CeleFirst",Stages="Arrival Far Wait Hit"},
   new{Index=247,Species=798,Map=252,Mask=16,Prefix="Karta",Stages="Arrival Far Wait Hit"},
   new{Index=248,Species=797,Map=250,Mask=4,Prefix="Cele",Stages="Arrival Far Wait Hit"},
   new{Index=245,Species=794,Map=253,Mask=32,Prefix="Buzz",Stages="Arrival Far Wait Hit"},
   new{Index=246,Species=795,Map=251,Mask=8,Prefix="Phero",Stages="Arrival Far Wait Hit"},
   new{Index=243,Species=793,Map=244,Mask=1,Prefix="NFirst",Stages="Arrival Far Wait Hit"},
   new{Index=237,Species=799,Map=255,Mask=64,Prefix="799Repeat",Stages="Wait Hit"},
   new{Index=239,Species=796,Map=249,Mask=2,Prefix="X",Stages="Arrival Wait Hit"},
   new{Index=241,Species=793,Map=244,Mask=1,Prefix="N",Stages="Arrival Far Wait Hit"}
  })for(int i=0;i<2&&args.Length>ub.Index+i;i++){
   bool exclusive=ub.Species==794||ub.Species==795||ub.Species==797||ub.Species==798;
   if(exclusive&&i>0)break;
   bool moon=exclusive?(ub.Species==795||ub.Species==797):i==1;
   if(exclusive&&CtrStarterScene.List(moon?"A2A":"A2B").Any(s=>s.Species==ub.Species))throw new Exception(ub.Prefix);
   string game=moon?"A2B":"A2A",ubDir=args[ub.Index+i],prefix=(moon?"UM":"US")+ub.Prefix;
   bool firstUB=ub.Prefix.EndsWith("First",StringComparison.Ordinal);
   var scene=CtrStarterScene.List(game).Single(s=>s.UltraBeast&&s.FirstUB==firstUB&&s.Species==ub.Species);
   byte flags=firstUB?(byte)0:(byte)ub.Mask;
   if(scene.Locked||!scene.StartsBattle||!scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=(ub.Prefix=="BFirst"?180:5)||
      !scene.UltraBeastReady(ub.Map,flags)||scene.UltraBeastReady(ub.Map,(byte)(255-flags))||
      scene.UltraBeastReady(ub.Map-1,flags))throw new Exception(prefix);
   CheckDriverScene(ubDir,scene);
   foreach(string stage in ub.Stages.Split(' '))
    using(var image=new System.Drawing.Bitmap(Path.Combine(ubDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>235+i;i++){
   string game=i==0?"A2A":"A2B",dexDir=args[235+i],prefix=(i==0?"US":"UM")+"Dex";
   var scene=CtrStarterScene.List(game).Single(s=>s.DexioGift);
   if(!scene.Locked||!scene.PartyGift||scene.StartsBattle||scene.TapSteps(0)!=5)throw new Exception(prefix);
   CheckDriverScene(dexDir,scene);
   foreach(string stage in new[]{"Challenge","Win","Before","Wait","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dexDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<2&&args.Length>233+i;i++){
   string game=i==0?"A2A":"A2B",caveDir=args[233+i],prefix=(i==0?"US":"UM")+"Cave";
   var scene=CtrStarterScene.List(game).Single(s=>s.CaveZygarde);
   if(!scene.Locked||!scene.StartsBattle||!scene.Legendary||scene.PartyGift||scene.TapSteps(0)!=5||scene.Typical!=73)throw new Exception(prefix);
   CheckDriverScene(caveDir,scene);
   foreach(string stage in new[]{"Cry","Hit"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(caveDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Cry"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<8&&args.Length>225+i;i++){
   int version=i/4*2+i%2;
   string game=new[]{"BND","BNE","A2A","A2B"}[version],cellDir=args[225+i];
   string prefix=new[]{"Sun","Moon","US","UM"}[version]+"Cell"+(i%4<2?"10":"50");
   var scene=CtrStarterScene.List(game).Single(s=>s.CellGift&&s.SiteIndex==i%4/2);
   if(!scene.Locked||!scene.PartyGift||scene.StartsBattle)throw new Exception(prefix);
   CheckDriverScene(cellDir,scene);
   foreach(string stage in new[]{"Ask","Yes","Wait","Form","Ball"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(cellDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Form")||scene.CellBall(image)!=(stage=="Ball"))throw new Exception(prefix+" "+stage);
  }
  for(int i=0;i<4&&args.Length>221+i;i++){
   string game=new[]{"BND","BNE","A2A","A2B"}[i],mageDir=args[221+i];
   var scene=CtrStarterScene.List(game).Single(s=>s.Magearna);
   if(!scene.Locked||!scene.PartyGift||scene.StartsBattle||scene.TapSteps(0)!=5)throw new Exception(game+" Magearna");
   CheckDriverScene(mageDir,scene);
   foreach(string stage in new[]{"Ask","Before","Wait"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(mageDir,new[]{"Sun","Moon","US","UM"}[i]+"Mage"+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(game+" Magearna "+stage);
  }
  for(int i=0;i<4&&args.Length>217+i;i++){
   bool surf=i>=2;
   string game=i%2==0?"A2A":"A2B",capDir=args[217+i];
   string prefix=(i%2==0?"US":"UM")+(surf?"Surf":"Cap");
   var scene=CtrStarterScene.List(game).Single(s=>surf?s.SurfPikachu:s.PartnerCap);
   CheckDriverScene(capDir,scene);
   foreach(string stage in surf?new[]{"Ask","Before","Last","Yes","Wait"}:new[]{"Ask","Before","Wait"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(capDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(game+" Cap "+stage);
  }
  for(int i=0;i<8&&args.Length>209+i;i++){
   bool pory=i>=4;
   string game=new[]{"BND","BNE","A2A","A2B"}[i%4],giftDir=args[209+i];
   string prefix=new[]{"Sun","Moon","US","UM"}[i%4]+(pory?"Pory":"Aero");
   var scene=CtrStarterScene.List(game).Single(s=>pory?s.Porygon:s.AeroGift);
   CheckDriverScene(giftDir,scene);
   foreach(string stage in pory&&scene.Ultra?new[]{"Ask","Before","Yes","Wait"}:new[]{"Ask",pory?"Before":"Yes","Wait"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(giftDir,prefix+stage+".png")))
     if(scene.Matches(image)!=(stage=="Wait"))throw new Exception(prefix+" "+stage);
  }
  if(args.Length>181)CheckFossils(args[181],"A2A");
  if(args.Length>182)CheckFossils(args[182],"A2B");
  if(args.Length>179)CheckFossils(args[179],"BND");
  if(args.Length>180)CheckFossils(args[180],"BNE");
  if(args.Length>61)CheckFossils(args[61],"ECL");
  if(args.Length>62)CheckFossils(args[62],"ECR");
  if(args.Length>22){CheckFossils(args[21],"EKJ");CheckFossils(args[22],"EK2");}
  if(args.Length>20)for(int i=17;i<=20;i++)CheckExchange(args[i],i%2==1?"EKJ":"EK2",i<19?129:133);
  if(args.Length>16){CheckBridge(args[15],"EKJ");CheckBridge(args[16],"EK2");}
  if(args.Length>14){CheckLab(args[13],"EKJ");CheckLab(args[14],"EK2");}
  if(args.Length>12){CheckTrade(args[11],"EKJ");CheckTrade(args[12],"EK2");}
  if(args.Length>10)CheckRoute2(args[10],"EKJ");
 }
 static void CheckAlolaTrade(string[] args,int first,bool ultra,int species,uint owner,int level,int fixedStat){
  for(int j=first;j<Math.Min(args.Length,first+2);j++){
   bool sun=j==first;
   string version=ultra?(sun?"US":"UM"):(sun?"Sun":"Moon");
   string game=ultra?(sun?"A2A":"A2B"):(sun?"BND":"BNE");
   var scene=CtrStarterScene.List(game).Single(s=>s.Species==species);
   CheckDriverScene(args[j],scene);
   var received=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(args[j],game+species+".pk")));
   if(!scene.ValidExchange(received)||received.Owner!=owner||scene.TradeOwner!=owner||received.MetLevel!=level||received.IV.Split('/')[fixedStat]!="31")
    throw new Exception("Alola trade "+game+" "+species);
   if(received.Form!=(species==76?1:0))throw new Exception("Trade form "+game+" "+species);
   received.Form^=1;
   if(scene.ValidExchange(received))throw new Exception("Wrong form accepted "+species);
   var stages=new System.Collections.Generic.List<string>{"Ask","Wait","Hit"};
   if(species==709)stages.Add("Story");
   if(species==76)stages.AddRange(new[]{"Yes","Rock"});
   if(species==701||species==61||species==339||species==422||species==762)stages.Add("Thanks");
   if(species==714&&!sun)stages.Add("Party");
   foreach(string suffix in stages)
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(args[j],version+species+suffix+".png")))
     if(scene.Matches(bmp)!=(suffix=="Wait"))throw new Exception("Alola trade "+game+" "+species+suffix);
  }
 }
 static void CheckFossils(string dir,string game){
  var fossils=CtrStarterScene.List(game).Where(s=>s.Fossil).ToArray();
  if(fossils.Length!=11)throw new Exception("Missing fossils");
  if(game=="ECL"||game=="ECR"){
   var pos=new byte[44];
   BitConverter.GetBytes(287).CopyTo(pos,0);
   BitConverter.GetBytes(1).CopyTo(pos,4);
   BitConverter.GetBytes(225f).CopyTo(pos,32);
   BitConverter.GetBytes(2f).CopyTo(pos,36);
   BitConverter.GetBytes(459f).CopyTo(pos,40);
   if(!CtrStarterScene.DevonReady(pos))throw new Exception("Devon counter");
   foreach(int index in new[]{0,4,32,36,40}){
    pos[index]^=1;
    if(CtrStarterScene.DevonReady(pos))throw new Exception("Devon location "+index);
    pos[index]^=1;
   }
   foreach(string suffix in new[]{"Reload","Menu"})
    using(var bmp=new System.Drawing.Bitmap(Path.Combine(dir,(game=="ECL"?"AS":"OR")+"fossil"+suffix+".png")))
     if(fossils.Any(scene=>scene.Matches(bmp)))throw new Exception("Devon "+suffix);
  }
  if(game=="BNE"){
   foreach(string stage in new[]{"Dex","Added","Entry"})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dir,"Moon142"+stage+".png")))
     if(!CtrStarterScene.AlolaDex(image))throw new Exception("Missed dex "+stage);
   foreach(int id in new[]{138,142})
    using(var image=new System.Drawing.Bitmap(Path.Combine(dir,"Moon"+id+"Nickname.png")))
     if(CtrStarterScene.AlolaDex(image)||!CtrStarterScene.Nickname(image))throw new Exception("Nickname "+id);
  }
  foreach(var scene in fossils){
   CheckDriverScene(dir,scene);
   if(scene.AlolaFossil)
    using(var prior=new System.Drawing.Bitmap(Path.Combine(dir,(game=="A2A"?"US":game=="A2B"?"UM":game=="BNE"?"Moon":"Sun")+scene.Species+"Revived.png")))
     if(fossils.Any(s=>s.Matches(prior)))throw new Exception("Early fossil prompt "+scene.Species);
   using(var image=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+(scene.Six?".png":"-wait.png"))))
    foreach(var candidate in fossils)
     if(candidate.Matches(image)!=(candidate==scene))throw new Exception("Fossil mismatch "+game+" "+scene.Species+" "+candidate.Species);
  }
 }
 static void CheckExchange(string dir,string game,int n){
  var scene=CtrStarterScene.List(game).Single(s=>s.Species==n);
  CheckDriverScene(dir,scene);
  using(var image=new System.Drawing.Bitmap(Path.Combine(dir,n+".png")))
   foreach(var trade in CtrStarterScene.List(game).Where(s=>s.Trade))
    if(trade.Matches(image)!=(n==trade.Species))throw new Exception("Trade mismatch "+game+" "+n);
  if(n==280)using(var before=new System.Drawing.Bitmap(Path.Combine(dir,(game=="EKJ"?"X":"Y")+"ralWait.png")))
    if(scene.Matches(before))throw new Exception("Early Diantha prompt");
  if(n==129&&game=="EKJ"){
   var extra=new CtrStarterPlan(scene,File.ReadAllBytes(Path.Combine(dir,"extra.mt")),0x9f121603);
   var pk=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(dir,"extra.pk")));
   if(!extra.Search(2,2,2,null,null,false,CancellationToken.None).Single().Matches(pk)||
      extra.Search(0,100,0,null,new[]{31,31,31,30,31,31},false,CancellationToken.None).Any())throw new Exception("Trade IVs");
  }
 }
 static void CheckBridge(string dir,string game){
  var scene=CtrStarterScene.List(game).Single(s=>s.Bridge);
  CheckDriverScene(dir,scene);
  using(var image=new System.Drawing.Bitmap(Path.Combine(dir,"143.png")))
  using(var before=new System.Drawing.Bitmap(Path.Combine(dir,game=="EKJ"?"XsnorAwake.png":"YsnorAwake.png")))
   if(!scene.Matches(image)||scene.Matches(before))throw new Exception("Bridge mismatch "+game);
 }
 static void CheckLab(string dir,string game){
  foreach(var scene in CtrStarterScene.List(game).Where(s=>s.LabGift)){
   CheckDriverScene(dir,scene);
   foreach(int n in new[]{1,4,7})using(var image=new System.Drawing.Bitmap(Path.Combine(dir,n+".png")))
    if(scene.Matches(image)!=(n==scene.Species))throw new Exception("Lab mismatch "+game+" "+n);
  }
 }
 static void CheckTrade(string dir,string game){
  var scene=CtrStarterScene.List(game).Single(s=>s.Species==83);
  CheckDriverScene(dir,scene);
  using(var wait=new System.Drawing.Bitmap(Path.Combine(dir,"83.png")))
  using(var confirm=new System.Drawing.Bitmap(Path.Combine(dir,game=="EKJ"?"XtradeWait.png":"YtradeWait.png")))
   if(!scene.Matches(wait)||scene.Matches(confirm))throw new Exception("Trade prompt "+game);
  var plan=new CtrStarterPlan(scene,File.ReadAllBytes(Path.Combine(dir,game+"83.mt")),0x9f121603);
  if(plan.Search(0,500,0,null,null,false,CancellationToken.None).Any(r=>r.Owner!=185||r.Shiny<16||!r.IV.EndsWith("/31"))||
     plan.Search(0,500,0,null,new[]{31,31,31,31,31,30},false,CancellationToken.None).Any())throw new Exception("Trade rules");
  if(game=="EKJ"&&!plan.Search(53,53,0,null,null,false,CancellationToken.None).Single().Matches(
     PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(dir,"53.pk")))))throw new Exception("Trade retry");
 }
 static void CheckRoute2(string dir,string game){
  var scene=CtrStarterScene.List(game).Single(s=>s.Species==16);
  CheckDriverScene(dir,scene);
  // 3DSRNGTool Stationary6 reference. At MT Seed 5489, frame zero
  // in the tool with Delay 14 places the EC at index 75 of this stream.
  var data=new byte[2504];
  uint seed=5489;
  for(int i=0;i<624;i++){
   BitConverter.GetBytes(seed).CopyTo(data,8+4*i);
   seed=unchecked(1812433253u*(seed^(seed>>30))+(uint)(i+1));
  }
  foreach(uint owner in new uint[]{0,0x33c0,0x33cf,0x33d0,0x33cf0000}){
   var test=new CtrStarterPlan(scene,data,owner);
   var result=test.Search(75,75,0,null,null,false,CancellationToken.None).Single();
   bool locked=owner!=0&&owner!=0x33d0;
   if(result.EC!=0xc3851eee||result.PID!=(locked?0xe341c081u:0xf341c081u)||
      result.IV!="15/1/21/14/4/12"||result.Shiny<16||
      test.Search(75,90,0,null,null,true,CancellationToken.None).Any())throw new Exception("Route 2 shiny lock");
  }
  var position=new byte[44];
  BitConverter.GetBytes(259).CopyTo(position,0);
  BitConverter.GetBytes(8289f).CopyTo(position,32);
  BitConverter.GetBytes(72f).CopyTo(position,36);
  BitConverter.GetBytes(8649f).CopyTo(position,40);
  if(!CtrRoute2.Position(position,0)||CtrRoute2.Position(position,1)||CtrRoute2.Position(position,2))throw new Exception("Route 2 event");
  foreach(int i in new[]{0,2,32,36,40}){
   position[i]^=1;
   if(CtrRoute2.Position(position,0))throw new Exception("Route 2 position "+i);
   position[i]^=1;
  }
  string id=game=="EK2"?"Y":"X";
  using(var menu=new System.Drawing.Bitmap(Path.Combine(dir,id+"pidgeyNative.png")))
  using(var field=new System.Drawing.Bitmap(Path.Combine(dir,id+"pidgeyReload.png"))){
   if(scene.Matches(menu)||!scene.Matches(field)||!CtrStarterScene.BattleMenu(menu)||CtrStarterScene.BattleMenu(field))
    throw new Exception("Route 2 guide");
  }
  var before=File.ReadAllBytes(Path.Combine(dir,game+"-r2-reload.mt"));
  var opponent=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(dir,game+"-r2-reload-81FF744.pk")));
  var plan=new CtrStarterPlan(scene,before,0x9f121603);
  if(!plan.Search(76,76,0,null,null,false,CancellationToken.None).Single().Matches(opponent))throw new Exception("Route 2 native");
  if(id=="Y"){
   var caught=PartyReader.CtrGift(File.ReadAllBytes(Path.Combine(dir,"EK2-r2-caught.pk")));
   if(!opponent.Matches(caught))throw new Exception("Route 2 catch");
   using(var menu=new System.Drawing.Bitmap(Path.Combine(dir,"Yg.png")))
    if(scene.Matches(menu))throw new Exception("X menu open");
  }else{
   foreach(int target in new[]{95,135}){
    var path=Path.Combine(dir,"16","target-"+target);
    var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"));
    var retry=new CtrStarterPlan(scene,File.ReadAllBytes(path+".mt"),plan.Owner);
    string log=File.ReadAllText(path+".log");
    if(!retry.Search(target,target,0,null,null,false,CancellationToken.None).Single().Matches(actual)||
       !log.TrimEnd().EndsWith("hit=True paused=True actual="+target))throw new Exception("Route 2 target "+target);
   }
  }
  Console.WriteLine(game+" Route 2 native "+opponent.Summary);
 }
 static void CheckDriver(string dir,string game){
  foreach(var scene in CtrStarterScene.List(game).Where(s=>!s.Wild&&!s.Trade&&!s.PartyGift))CheckDriverScene(dir,scene);
 }
 static void CheckDriverScene(string dir,CtrStarterScene scene){
   string game=scene.Game;
   if(scene.Ultra&&!scene.PartyGift&&!scene.Trade&&!scene.Wild){
    using(var yes=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+"-yes.png")))
    using(var wait=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+"-wait.png")))
     if(scene.Matches(yes)||!scene.Matches(wait)||CtrStarterScene.Nickname(wait))
      throw new Exception("USUM prompt "+scene.Species);
   }
   string path=Path.Combine(dir,game+scene.Species);
   var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"),scene.GiftEgg);
   if(actual==null||actual.Species!=scene.Species||scene.Exeggutor&&(actual.Form!=1||actual.MetLevel!=40)||scene.AlolaLegendaryBattle&&(actual.Form!=0||actual.MetLevel!=(scene.Altar?55:60)||actual.IV.Split('/').Count(v=>v=="31")<3)||(scene.Poipole||scene.NullGift||scene.Magearna||scene.SurfPikachu)&&(actual.Form!=0||actual.IV.Split('/').Count(v=>v=="31")<3)||scene.PartnerCap&&(actual.MetLevel!=21||actual.Form!=7||actual.Owner!=2039170715u)||scene.CellGift&&(actual.Form!=(scene.SiteIndex==0?1:0)||actual.MetLevel!=(game=="BND"?30:50)||actual.IV.Split('/').Count(v=>v=="31")<3)||scene.DexioGift&&(actual.Form!=1||actual.MetLevel!=63||actual.IV.Split('/').Count(v=>v=="31")<3)||scene.AlolaReceived&&!scene.CellGift&&!scene.DexioGift&&!scene.PartnerCap&&actual.MetLevel!=(scene.NullGift?60:scene.Magearna?50:scene.Porygon?30:(scene.Poipole||scene.SurfPikachu||scene.AeroGift)?40:15)||scene.SkyPillar&&actual.MetLevel!=(scene.Rayquaza?70:80)||scene.ResortGift&&actual.MetLevel!=40||scene.Beldum&&actual.MetLevel!=1||scene.Birch&&actual.MetLevel!=5||scene.CaveOfOrigin&&actual.MetLevel!=45||(scene.Soaring||scene.Regigigas||scene.MirageRing||scene.Spiritomb||scene.Corsola)&&actual.MetLevel!=50||(scene.Regi||scene.Electrode)&&actual.MetLevel!=40||scene.Voltorb&&actual.MetLevel!=25||(scene.Castform||scene.Kecleon)&&actual.MetLevel!=(scene.Kecleon&&scene.SiteIndex==4?45:scene.Kecleon&&scene.SiteIndex==3?40:30))throw new Exception(path);
   var origin=File.ReadAllBytes(path+(scene.Six?".mt":".sfmt"));
   var plan=new CtrStarterPlan(scene,origin,scene.PartnerCap?0u:actual.Owner);
   if((scene.DexioGift||scene.CaveZygarde||scene.Tapu||scene.SpaceWild&&!scene.SpaceLegend||scene.Altar||scene.Trail||scene.Exeggutor||scene.CellGift||scene.Magearna)&&plan.Search(0,50000,0,null,null,true,CancellationToken.None).Any())
    throw new Exception(scene.Name+" shiny lock");
   if(scene.SpaceLegend&&!plan.Search(0,100000,0,null,null,true,CancellationToken.None).Any())
    throw new Exception(scene.Name+" shiny search");
   if(scene.PartnerCap){
    var shiny=plan.Search(0,100000,0,null,null,true,CancellationToken.None).First();
    uint x=shiny.PID^2039170715u;
    if(shiny.Owner!=2039170715u||((x^(x>>16))&65535)>=16)throw new Exception("Partner Cap owner");
   }
   var result=plan.Search(0,plan.LocateLimit,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(actual));
   if((scene.SpaceWild||scene.Exeggutor||scene.Altar||scene.Trail||scene.Tapu||scene.AlolaReceived||scene.AlolaTrade||scene.Pikipek||scene.Soaring||scene.SkyPillar||scene.Regigigas||scene.ResortGift||scene.Beldum||scene.Birch||scene.MirageRing||scene.Regi||scene.Spiritomb||scene.Devon||scene.GiftEgg||scene.IslandGift||scene.EonTicket||scene.Voltorb||scene.Electrode||scene.Castform||scene.Skitty||scene.Kecleon||scene.Corsola||scene.CaveOfOrigin)&&(scene.Typical!=result.Frame||!plan.Offsets.Contains(result.Frame)))throw new Exception("Encounter offset "+path);
   var log=File.ReadAllText(Path.Combine(dir,scene.Species.ToString(),"driver.log"));
   if(!log.Contains("hit EC "+result.EC.ToString("X8")+"   PID "+result.PID.ToString("X8")+"   "+result.IV)||
      !log.TrimEnd().EndsWith("hit=True paused=True actual="+result.Frame))throw new Exception("Driver log "+path);
   if(!scene.Six){
    string[] fields=log.Split('\n')[1].Trim().Split(' ');
    plan.CheckSeed(Convert.ToUInt32(fields[1],16));
    if(!plan.Seed.HasValue||plan.SeedFrame!=int.Parse(fields[3]))throw new Exception("Seed "+path);
   }
   Console.WriteLine(game+" "+scene.Species+" "+result.Frame+" "+result.Summary);
 }
}
