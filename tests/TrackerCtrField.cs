using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Use the packaged teams, but supply all live data in memory. No RPC, save or ROM.
static class TrackerCtrField {
 const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type type;
 static Control panel;
 static string code;
 static object Get(string name){return type.GetField(name,I).GetValue(panel);}
 static object Call(string name,params object[] values){return type.GetMethod(name,I).Invoke(panel,values);}
 static void Check(bool ok,string reason){if(!ok)throw new Exception(code+" "+reason);}
 static string Row(int dex,int level,int pid,int hp){
  return dex+" "+pid+" "+level+" 0 40 17 18 19 20 21 "+hp+" 65 33 21 45 10 0 0 0 0 0 0 0 0 0 0 0 0 0 125 0 0";
 }
 static void Test(){
  string prefix=code.Substring(0,3);
  var sample=new[]{"","125",Row(1,5,101,22)+" 0 0","-","-","-","-","-","-","-1 -1","genders 0 254 0 0 0 0 255"};
  Call("UpdateTeam",sample.Concat(new[]{"location 0"}).ToArray(),null);
  var pages=(Dictionary<int,int>)Get("mapRoutes");
  var routes=(IList)Get("routes");
  int expected=code.StartsWith("EK")?360:code.StartsWith("EC")?536:code.StartsWith("BN")?295:380;
  Check(pages.Count==expected&&Enumerable.Range(0,expected).All(n=>pages.ContainsKey(n)),"field coverage");
  foreach(var kv in pages){
   Call("ReadMappedLocation","location "+kv.Key);
   Check((int)Get("currentRoute")==kv.Value&&kv.Value>0&&kv.Value<=routes.Count,"route "+kv.Key);
   Check(!String.IsNullOrWhiteSpace((string)Call("RouteHint",0)),"hint "+kv.Key);
  }
  Call("ReadMappedLocation","location "+expected);
  Check((int)Get("currentRoute")==0,"out-of-range map");
  var slots=(long[][])Get("slots");
  var teams=(Dictionary<int,List<int[]>>)Get("trainerTeams");
  var forms=(Dictionary<int[],int>)Get("rosterForms");
  Func<int[],int> form=m=>forms.ContainsKey(m)?forms[m]%32:0;
  var locals=(Dictionary<int,List<string[]>>)Get("ctrLocal");
  int identified=0,ambiguous=0;
  bool integrated=false;
  foreach(var site in locals){
   string place="location "+site.Key;
   Call("ReadMappedLocation",place);
   foreach(var entry in site.Value){
    int id=int.Parse(entry[2]);
    var team=teams[id];
    string[] rows=team.Select((m,i)=>{
     var row=Row(m[1],m[2],1000+i,i==0?22:0).Split();
     for(int j=0;j<4;j++)row[12+2*j]=m[5+j].ToString();
     return String.Join(" ",row);
    }).ToArray();
    string party="ctr-party 0|"+String.Join("|",rows.Select((m,i)=>m+" 0 "+form(team[i])));
    Func<int[],string> sig=m=>m[1]+"."+m[2]+"."+form(m)+"."+String.Join(".",m.Skip(5));
    bool unique=site.Value.Count(e=>teams[int.Parse(e[2])].Select(sig).SequenceEqual(team.Select(sig)))==1;
    string current=rows[0]+" 6 6 6 6 6 6 6 0 0 11 3 65";
    if(!integrated&&unique&&team.Count>1){
     sample[8]=current;
     Call("UpdateTeam",sample.Concat(new[]{place,party}).ToArray(),null);
     Check((int)Get("opposingTrainer")==id,"update team "+id);
     Check((int)Get("fallenSlots")==((1<<team.Count)-2),"fainted slots "+id);
     Check(((IDictionary)Get("wildLog")).Count==0,"trainer marked wild");
     sample[8]="-";
     Call("UpdateTeam",sample.Concat(new[]{place}).ToArray(),null);
     Check((int)Get("opposingTrainer")==0&&Get("trainerValues")==null,"stale active team");
     integrated=true;
    }
    slots[6]=Array.ConvertAll(rows[0].Split(),long.Parse);
    Call("UpdateCtrTrainer",place,party);
    Check((int)Get("opposingTrainer")==(unique?id:0),"unique party "+id);
    if(unique)identified++;else ambiguous++;
    Call("UpdateCtrTrainer",place,party+"|");
    Check((int)Get("opposingTrainer")==0&&Get("trainerValues")==null,"invalid party");
    Call("UpdateCtrTrainer","location "+expected,party);
    Check((int)Get("opposingTrainer")==0,"stale place");
    slots[6][1]++;
    Call("UpdateCtrTrainer",place,party);
    Check((int)Get("opposingTrainer")==0,"changed PID");
   }
  }
  Check(integrated,"no sample");
  Console.WriteLine(prefix+" "+pages.Count+" maps, "+identified+" unique, "+ambiguous+" ambiguous");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",S).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-ctr-field-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",S).SetValue(null,scratch.FullName);
   foreach(string key in new[]{"EKJJ","EK2J","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    code=key;
    using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
     type.GetField("recordRoot",I).SetValue(panel,Path.Combine(scratch.FullName,code));
     panel.Size=new Size(300,234);panel.CreateControl();Test();
    }
   }
   return 0;
  }catch(Exception error){Console.Error.WriteLine(code+" "+error.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
 }
}
