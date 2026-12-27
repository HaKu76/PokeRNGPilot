using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Ironmon Battle.lua tracks Transform/Role Play separately from the party
// and resets temporary data on switching. Forecast is verified in tracker_forms3.py.
static class TrackerForms3 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type type;
 static Control panel;
 static string code;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool value,string why){if(!value)throw new Exception(code+" "+panel.Width+" "+why);}
 static long[] Slot(int i){return ((long[][])Get("slots"))[i];}
 static int[] Data(int i){return (int[])Call("MemberData",Slot(i));}
 static int Portrait(int i){return (int)Call("PortraitKey",Slot(i));}
 static int Ability(int i){return (int)Call("EffectiveAbility",Slot(i));}
 static string Member(int id,int pid,int hp=80){
  var values=new int[40];
  values[0]=id;values[1]=pid;values[2]=30;values[4]=100;values[10]=hp;
  for(int i=5;i<10;i++)values[i]=40;
  values[12]=id==132?144:311;values[13]=10;
  for(int i=32;i<39;i++)values[i]=6;
  return String.Join(" ",values);
 }
 static void Update(params string[] rows){Call("UpdateTeam",rows,null);}
 static void Draw(){
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 static string Sprite(int slot){
  using(var b=new Bitmap(32,32)){
   using(var g=Graphics.FromImage(b))
    Call("Sprite",g,(int)Slot(slot)[0],0,0,32,false,Slot(slot),0);
   using(var data=new MemoryStream()){
    b.Save(data,System.Drawing.Imaging.ImageFormat.Png);
    return Convert.ToBase64String(data.ToArray());
   }
  }
 }
 static void Transform(){
  string ditto=Member(132,123),foe=Member(25,456);
  string transform="active3 0 123 15 2 0 76 406 121 122 123 124 125 85 5 45 5 0 0 0 0";
  Update("","",ditto,Member(25,789),"-","-","-","-",foe,"0 0",transform,"field-status 1 4 0 0");
  var live=Slot(0);
  Check(live[0]==132&&live[1]==123&&live[5]==121&&live[12]==85&&live[13]==5,"Transform stats and identity");
  Check(Data(0)[0]==384&&Data(0)[2]==15&&Data(0)[3]==2&&Ability(0)==76,"Transform ability and types");
  var original=(long[])Call("HistoryMember",live);
  Check(original[0]==132&&original[5]==40&&original[12]==144&&original[13]==10,"history changed");
  Draw();
  foreach(string invalid in new[]{transform.Replace(" 123 15 "," 999 15 "),transform.Replace(" 406 "," 999 "),
                                 transform.Replace(" 85 5 "," 355 5 "),transform.Replace(" 121 "," 0 ")}){
   Update("","",ditto,"-","-","-","-","-",foe,"0 0",invalid);
   Check(Data(0)[0]==132&&Slot(0)[12]==144&&Slot(0)[5]==40,"invalid Transform accepted");
  }
  Update("","",ditto,Member(25,789),"-","-","-","-",foe,"0 0",transform);
  Update("","",ditto,Member(25,789),"-","-","-","-",foe,"1 0","active3 1 789 12 12 0 13");
  Check(Data(0)[0]==132&&Slot(0)[5]==40&&Slot(0)[12]==144&&Ability(0)==7,"switch restoration");
  Check(Ability(1)==13&&Data(1)[0]==25,"Role Play");
  Update("","",ditto,Member(25,789),"-","-","-","-","-","-1 0");
  Check(Ability(1)==9&&Ability(0)==7,"end battle ability restoration");
  Draw();
 }
 static void Deoxys(){
  Update("","",Member(410,123),"-","-","-","-","-","-","-1 0");
  string variant=code=="BPEJ"?"speed":code=="BPRJ"?"attack":code=="BPGJ"?"defense":"normal";
  var paths=(Dictionary<int,string>)Get("formImages");
  Check(Data(0)[0]==386&&((string)Call("MemberSuffix",Slot(0))).Length>0,"Deoxys identity");
  Check(variant=="normal"?!paths.ContainsKey(386*32):paths[386*32]=="forms/386-"+variant+".png","Deoxys "+variant);
  Draw();
 }
 static void Forecast(){
  string ally=Member(385,123),foe=Member(385,456);
  Update("","",ally,"-","-","-","-","-","-","-1 0");
  string normal=Sprite(0);
  var images=new HashSet<string>{normal};
  foreach(var sample in new[]{new[]{32,9,1},new[]{1,10,2},new[]{128,14,3}}){
   int t=sample[1],key=351*32+sample[2];
   string weather="field-status "+sample[0]+" 4 0 0 0 0";
   string types=t+" "+t+" 0 59";
   Update("","",ally,Member(385,222),"-","-","-","-",foe,"0 0",
    "double 1 "+Member(385,555),weather,"active3 0 123 "+types,"active3 1 222 "+types,
    "active3 6 456 "+types,"active3 7 555 "+types);
   foreach(int i in new[]{0,1,6,7}){
    Check(Portrait(i)==key,"Forecast expected "+key+" got "+Portrait(i));
    Check(Data(i)[0]==351&&Data(i)[2]==t&&Data(i)[3]==t&&Ability(i)==59,"Forecast type");
   }
   Check(images.Add(Sprite(0)),"duplicate forecast image");
   Draw();
   // Suppression returns the active types to Normal while weather persists.
   foreach(int suppress in new[]{13,76}){
    Update("","",ally,"-","-","-","-","-",foe,"0 0",weather,"active3 0 123 0 0 0 59",
     "active3 6 456 0 0 0 "+suppress);
    Check(Portrait(0)==0&&Data(0)[2]==0&&Sprite(0)==normal,"weather suppression "+suppress);
   }
   Update("","",ally,"-","-","-","-","-",foe,"0 0",weather,"active3 0 999 "+types);
   Check(Portrait(0)==0&&Data(0)[2]==0,"old PID");
   Update("","",Member(385,123,0),"-","-","-","-","-",foe,"0 0",weather,"active3 0 123 "+types);
   Check(Portrait(0)==0,"fainted Forecast user");
   Update("","",ally,"-","-","-","-","-",foe,"0 0",weather,"active3 0 123 "+t+" "+t+" 0 26");
   Check(Portrait(0)==0,"lost Forecast");
   Update("","",ally,"-","-","-","-","-",foe,"0 0",weather,"active3 0 123 "+t+" 0 0 59");
   Check(Portrait(0)==0,"mixed type snapshot");
   Update("","",ally,"-","-","-","-","-",foe,"0 0",weather,"active3 0 123 "+types);
   Check(Portrait(0)==key,"Forecast recovery");
   Update("","",ally,"-","-","-","-","-","-","-1 0");
   Check(Portrait(0)==0&&Data(0)[2]==0&&Sprite(0)==normal,"battle end");
  }
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-forms3-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string game in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ"}){
    code=game;
    foreach(int width in new[]{300,355}){
     using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
      Set("recordRoot",Path.Combine(scratch.FullName,code+width));
      Set("iconSet",0);Set("followEnemy",false);
      panel.Size=new Size(width,234);
      Transform();Deoxys();Forecast();
     }
    }
   }
   Console.WriteLine("Forms3 "+args[0]+" 10 configurations OK");
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
