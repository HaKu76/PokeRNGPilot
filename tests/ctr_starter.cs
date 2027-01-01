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
  for(int j=59;j<Math.Min(args.Length,61);j++){
   var egg=CtrStarterScene.List(j==59?"ECR":"ECL").Single(s=>s.Wynaut);
   CheckDriverScene(args[j],egg);
   var pos=new byte[44];pos[0]=9;pos[4]=2;
   BitConverter.GetBytes(1629f).CopyTo(pos,32);
   BitConverter.GetBytes(74f).CopyTo(pos,36);
   BitConverter.GetBytes(2529f).CopyTo(pos,40);
   if(!CtrStarterScene.WynautReady(pos))throw new Exception("Egg position");
   pos[4]=0;
   if(CtrStarterScene.WynautReady(pos))throw new Exception("Egg facing");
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
  if(args.Length>22){CheckFossils(args[21],"EKJ");CheckFossils(args[22],"EK2");}
  if(args.Length>20)for(int i=17;i<=20;i++)CheckExchange(args[i],i%2==1?"EKJ":"EK2",i<19?129:133);
  if(args.Length>16){CheckBridge(args[15],"EKJ");CheckBridge(args[16],"EK2");}
  if(args.Length>14){CheckLab(args[13],"EKJ");CheckLab(args[14],"EK2");}
  if(args.Length>12){CheckTrade(args[11],"EKJ");CheckTrade(args[12],"EK2");}
  if(args.Length>10)CheckRoute2(args[10],"EKJ");
 }
 static void CheckFossils(string dir,string game){
  var fossils=CtrStarterScene.List(game).Where(s=>s.Fossil).ToArray();
  if(fossils.Length!=11)throw new Exception("Missing fossils");
  foreach(var scene in fossils){
   CheckDriverScene(dir,scene);
   using(var image=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+".png")))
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
   if(scene.Ultra){
    using(var yes=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+"-yes.png")))
    using(var wait=new System.Drawing.Bitmap(Path.Combine(dir,scene.Species+"-wait.png")))
     if(scene.Matches(yes)||!scene.Matches(wait)||CtrStarterScene.Nickname(wait))
      throw new Exception("USUM prompt "+scene.Species);
   }
   string path=Path.Combine(dir,game+scene.Species);
   var actual=PartyReader.CtrGift(File.ReadAllBytes(path+".pk"),scene.Wynaut);
   if(actual==null||actual.Species!=scene.Species)throw new Exception(path);
   var origin=File.ReadAllBytes(path+(scene.Six?".mt":".sfmt"));
   var plan=new CtrStarterPlan(scene,origin,actual.Owner);
   var result=plan.Search(0,1000,0,null,null,false,CancellationToken.None).Single(r=>r.Matches(actual));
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
