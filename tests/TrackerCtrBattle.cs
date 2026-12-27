using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Feed TeamPanel the three row layouts emitted by Azahar, without an emulator.
static class TrackerCtrBattle {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type type;
 static Control panel;
 static string preview;
 static object Get(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Property(string name){return type.GetProperty(name,Instance).GetValue(panel,null);}
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 static long[] Viewed{get{return (long[])Property("ViewedMember");}}
 static int Edge(int index){return (int)Call("TabEdge",index);}
 static void Click(int x,int y,MouseButtons button=MouseButtons.Left){
  Call("OnMouseDown",new MouseEventArgs(button,1,x,y,0));
 }
 static void Pick(int slot){Click((Edge(slot)+Edge(slot+1))/2,12);}
 static void Update(string[] rows){Call("UpdateTeam",rows,null);}
 static void Draw(string name=null){
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   if(name!=null&&preview!=null)image.Save(preview+name+".png");
   if(Viewed==null||Get("page").ToString()!="Home")return;
   int slot=(int)Get("pick"),left=Edge(slot),right=Edge(slot+1);
   Check(left>=0&&left<right&&right<=panel.Width-58,"tab bounds");
   int color=((Color)Call("PanelColor",slot==6?"613B44":"41414A")).ToArgb(),pixels=0;
   for(int y=0;y<32;y++)for(int x=left;x<right;x++)
    if(image.GetPixel(x,y).ToArgb()==color)pixels++;
   Check(pixels>2*(right-left),"missing tab highlight "+slot);
  }
 }
 static void Expect(int slot,int pid,int condition,bool stages,string label){
  var mon=Viewed;
  Check(mon!=null&&(int)Get("pick")==slot&&mon[1]==pid,label+" selection");
  Check((int)Call("Status",mon)==condition,label+" status");
  Check(Get("page").ToString()=="Home"&&(int)Get("detail")==-1,label+" navigation");
  Check((bool)Property("StageView")==stages,label+" stages");
  Draw(label);
 }
 static void Types(int first,int second,int ability,int total,int learnKey){
  var mon=Viewed;
  var meta=(int[])Call("MemberData",mon);
  Check(meta[1]==total&&meta[2]==first&&meta[3]==second&&mon[11]==ability,"temporary form, types or ability");
  Check((int)Call("LearnKey",mon)==learnKey,"form learnset");
 }
 // The base row has 32 fields before the optional stages, status and form.
 static string Mon(int dex,int pid,int skill,int hp=35,int pp=31){
  return dex+" "+pid+" 15 0 40 17 18 19 20 21 "+hp+" "+skill+" 33 "+pp+
   " 45 10 52 10 242 10 0 0 0 0 0 0 0 0 0 0 0 0";
 }
 const string Stages=" 7 8 9 5 4 6 6 ";
 static void Test(){
  Set("followEnemy",true);Set("includeAbility",true);
  // Azahar does not publish a party lead index. Preserve manual selection.
  var party=new[]{"","125",Mon(1,101,65)+" 0 0",Mon(4,102,66)+" 4 0",Mon(7,103,67)+" 0 0",
   "-","-","-","-","-1 -1","genders 0 254 0 0 0 0 255"};
  Update(party);Expect(0,101,0,false,"party");
  Pick(1);Expect(1,102,4,false,"bench");
  Pick(5);Expect(1,102,4,false,"empty");
  var battle=(string[])party.Clone();
  battle[2]=Mon(1,101,65,21,7)+Stages+"3 0 17 9 26";
  string foe=Mon(6,201,66,22,8);
  battle[8]=foe+Stages+"2 0 9 2 66";
  Update(battle);Expect(6,201,2,true,"foe");
  Types(9,2,66,534,6);
  Check(Viewed.Length==41&&Viewed[10]==22&&Viewed[13]==8&&Viewed[34]==9,"live HP, PP and stages");
  Click(30,221);
  Check(Get("page").ToString()=="Battle","stage footer");
  Draw("battle");
  Click(30,120,MouseButtons.Right);Expect(6,201,2,true,"return");
  Pick(0);Expect(0,101,3,true,"ally");
  Types(17,9,26,318,1);
  var meta=(int[])Call("MemberData",Viewed);
  Check(Convert.ToDouble(Call("LiveMatchup",4,0,Viewed,meta))==0&&
   Convert.ToDouble(Call("LiveMatchup",4,104,Viewed,meta))==2,"temporary immunity");
  var records=(Dictionary<string,long[]>)Get("records");
  Check(records["1-00000065-00000000-00000000"][11]==65,"temporary ally ability in history");
  Update(battle);Expect(0,101,3,true,"hold");
  Pick(6);
  battle[8]=foe+Stages+"1 1 9 15 181";
  Update(battle);Expect(6,201,1,true,"megaX");Types(9,15,181,634,32961);
  battle[8]=foe+Stages+"5 2 9 2 70";
  Update(battle);Expect(6,201,5,true,"megaY");Types(9,2,70,634,32962);
  Check(records["6-000000C9-00000000-00000000"][11]==66,"temporary enemy ability in history");
  var forms=(Dictionary<int,int>)Get("encounterForms");
  Check(forms[6]==2,"latest Mega form");
  Call("SwitchLog","other");
  Check(!forms.ContainsKey(6),"stale form after trainer change");
  Call("SwitchLog","0000007D");
  Check(forms[6]==2&&(int)Call("RecordForm",records["6-000000C9-00000000-00000000"])==2,"Mega form lost on reload");
  Update(battle);Pick(6);
  // An invalid overlay must never replace the base types or known ability.
  foreach(string invalid in new[]{"18 9 26","9 -1 26","17 9 0"}){
   battle[8]=foe+Stages+"0 0 "+invalid;
   Update(battle);Types(9,2,66,534,6);
   Check(!forms.ContainsKey(6),"old Mega form survived a switch");
   Check(Call("LiveData",Viewed)==null,"invalid live override "+invalid);
  }
  battle[8]=foe+" 13 6 6 6 6 6 6 0 0 17 9 26";
  Update(battle);Expect(6,201,0,false,"invalidStage");Types(9,2,66,534,6);
  battle[8]=foe+Stages+"0 0";
  Update(battle);Expect(6,201,0,true,"stagesOnly");Types(9,2,66,534,6);
  battle[8]=foe+" 0 0";
  Update(battle);Expect(6,201,0,false,"fallback");Types(9,2,66,534,6);
  Click(75,155);
  Check((int)Get("detail")==0,"move detail");
  battle[8]=Mon(6,202,66,0)+" 4 0";
  Update(battle);Expect(6,202,6,false,"replacement");
  Set("followEnemy",false);Pick(2);
  battle[8]=Mon(25,203,9)+" 0 0";
  Update(battle);Expect(2,103,0,false,"manual");
  Pick(6);Expect(6,203,0,false,"other");
  Update(party);Expect(0,101,0,false,"exit");Types(11,3,65,318,1);
  Check((int)Property("FirstFoe")==-1&&Call("LiveData",Viewed)==null&&Viewed[10]==35&&Viewed[13]==31,"stale battle");
  Pick(6);Expect(0,101,0,false,"vacant");
  Set("followEnemy",true);Update(battle);
  Expect(6,203,0,false,"reenter");
  Update(new[]{"incomplete"});
  Check(Viewed==null&&(int)Property("FirstFoe")==-1&&!(bool)Property("StageView"),"interrupted read");
  Draw("clear");
  Update(party);Expect(0,101,0,false,"recover");
  if((int)Get("generation")==7)Totems(battle);
 }
 static void Totems(string[] battle){
  battle[8]=Mon(20,300,82)+" 0 2";
  Update(battle);Pick(6);Types(16,0,82,413,33409);
  Check((int)Call("Weight",Viewed)==1050&&(int)Call("RecordForm",Viewed)==2,"Totem weight or form");
  Check(((string)Call("MemberSuffix",Viewed)).Contains("Totem"),"Totem label");
  Draw("totem");
  battle[8]=Mon(20,300,82)+" 0 1";
  Update(battle);
  Check((int)Call("Weight",Viewed)==255&&(int)Call("RecordForm",Viewed)==1,"Alolan weight");
  battle[8]=Mon(105,301,130)+" 0 2";
  Update(battle);Pick(6);
  bool ultra=(int)Get("dexVersion")==18;
  Check((int)Call("Weight",Viewed)==(ultra?980:450),"version-specific weight");
  Check((int)Call("RecordForm",Viewed)==(ultra?2:0),"version-specific Totem");
  if(ultra)Types(9,7,130,425,3361);
  foreach(int form in new[]{2,3,2}){
   battle[8]=Mon(778,302,209)+" 0 "+form;
   Update(battle);Pick(6);
   Check(((string)Call("MemberSuffix",Viewed)).Contains(form==2?"Disguised":"Busted"),"Mimikyu label");
  }
  Call("SwitchLog","other");
  Call("SwitchLog","0000007D");
  var records=(Dictionary<string,long[]>)Get("records");
  Check((int)Call("RecordForm",records["778-0000012E-00000000-00000000"])==2,"Mimikyu repeat lost on reload");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-ctr-battle-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string code in new[]{"EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
       Set("recordRoot",Path.Combine(scratch.FullName,code+width));
       if(args.Length>1)preview=args[1]+args[0]+code+width;
       panel.Size=new Size(width,234);panel.CreateControl();
       Test();
      }
     }catch(Exception error){Console.Error.WriteLine(code+" "+width+" "+error.GetBaseException());return 1;}
    }
    Console.WriteLine(code+" OK");
   }
   return 0;
  }finally{scratch.Delete(true);}
 }
}
