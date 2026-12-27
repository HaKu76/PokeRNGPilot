using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Compare every move with the supplied PokeAPI sound and ballistics lists.
static class TrackerMoveFlags {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type type;
 static Control panel;
 static string code;
 static object Call(string name,params object[] args){return type.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool ok,int move,int skill){if(!ok)throw new Exception(code+" move "+move+" ability "+skill);}
 static void Test(int gen,HashSet<int> sound,HashSet<int> ball){
  var toggle=type.GetField("includeAbility",Instance);
  int limit=new[]{0,0,0,354,467,559,621,728}[gen];
  foreach(int skill in new[]{43,171}){
   for(int move=1;move<=limit;move++){
    bool blocked=skill==43?sound.Contains(move):gen>=6&&ball.Contains(move);
    Check((bool)Call("BlockedAttack",move,skill)==blocked,move,skill);
    if(!blocked)continue;
    toggle.SetValue(panel,true);
    Check((double)Call("AttackMatchup",move,0,0,skill,0,0)==0,move,skill);
    foreach(int attacker in new[]{104,163,164})
     Check((double)Call("AttackMatchup",move,0,attacker,skill,0,0)==1,move,skill);
    toggle.SetValue(panel,false);
    Check((double)Call("AttackMatchup",move,0,0,skill,0,0)==1,move,skill);
   }
  }
  if(gen<4)return;
  var target=new long[41];target[0]=1;target[11]=43;
  var data=new[]{1,0,0,0};
  foreach(bool enabled in new[]{false,true}){
   toggle.SetValue(panel,enabled);
   foreach(int attacker in new[]{0,104}){
    Check((double)Call("MoveFactor",195,-1,attacker,target,data)==(enabled&&attacker==0?0:1),195,43);
   }
  }
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var sound=new HashSet<int>(Array.ConvertAll(args[1].Split(','),int.Parse));
  var ball=new HashSet<int>(Array.ConvertAll(args[2].Split(','),int.Parse));
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-move-flags-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string game in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","GC6J","GXXJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ",
       "IRBJ","IRAJ","IREJ","IRDJ","EK2J","EKJJ","ECRJ","ECLJ","BNDJ","BNEJ","A2AJ","A2BJ"}){
    code=game;
    using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
     type.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(scratch.FullName,code));
     Test((int)type.GetField("generation",Instance).GetValue(panel),sound,ball);
    }
   }
  }catch(Exception e){Console.Error.WriteLine(code+" "+e.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
  return 0;
 }
}
