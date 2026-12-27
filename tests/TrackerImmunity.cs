using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Ironmon AbilityData.getTypeDefensiveAbilities / Utils.netEffectiveness and
// NDS MoveUtils.netEffectiveness. Check the two opposing positions independently.
static class TrackerImmunity {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Control panel;
 static Type type;
 static object Read(string name){return type.GetField(name,Instance).GetValue(panel);}
 static void Set(string name,object value){type.GetField(name,Instance).SetValue(panel,value);}
 static object Call(string name,params object[] values){return type.GetMethod(name,Instance).Invoke(panel,values);}
 static int gen;
 static string step;
 static void Assert(bool ok,string label){if(!ok)throw new Exception(step+": "+label);}
 static long[] Slot(int n){return ((long[][])Read("slots"))[n];}
 static string Member(int slot,int ability,int move){
  var a=new long[gen==3?40:41];
  a[0]=1;a[1]=100+slot;a[2]=30;a[4]=a[10]=60;
  for(int i=5;i<10;i++)a[i]=45;
  if(gen!=3)a[11]=ability;
  a[12]=move;a[13]=10;
  for(int i=32;i<39;i++)a[i]=6;
  return String.Join(" ",a);
 }
 static string Active(int slot,int skill,int flags,int first=0,int second=0){
  string prefix="active"+gen+" "+slot+" "+(100+slot)+" "+first+" "+second+" ";
  if(gen==3)return prefix+"0 "+skill;
  if(gen==4)return prefix+"69 1 65 33 10 0 0 0 0 0 0 0 "+flags;
  return prefix+"69 "+skill+" 0 0 "+flags;
 }
 static void Battle(int move,int defender,int attacker=65,int flags=0,int attackerFlags=0,int first=0,int second=0){
  step="move "+move+" vs "+defender+" attacker "+attacker+" flags "+flags+"/"+attackerFlags;
  var rows=new[]{"","42",Member(0,attacker,move),Member(1,65,33),"-","-","-","-",Member(6,defender,33),"0 0",
   "double 1 "+Member(7,65,33),"formation"+gen+" double",Active(0,attacker,attackerFlags),Active(1,65,0),
   Active(6,defender,flags,first,second),Active(7,65,0,first,second)};
  Call("UpdateTeam",rows,null);
  Assert((int)Call("EffectiveAbility",Slot(6))==((flags&1)==1?0:defender),"live target");
  Assert((int)Call("EffectiveAbility",Slot(0))==((attackerFlags&1)==1?0:attacker),"live attacker");
 }
 static string Row(object row){return (string)row.GetType().GetField("effect",Instance).GetValue(row);}
 static void CheckEffect(int move,int left,int right=1){
  // Compare the main panel's glyph with the expected multiplier glyph.
  using(var actual=new Bitmap(32,20))
  using(var expected=new Bitmap(32,20)){
   using(var g=Graphics.FromImage(actual))
   using(var h=Graphics.FromImage(expected)){
    Call("DrawEffect",g,move,6,0,0);Call("DrawEffect",g,move,7,16,0);
    Call("DrawMultiplier",h,(double)left,0,0);Call("DrawMultiplier",h,(double)right,16,0);
   }
   for(int x=0;x<actual.Width;x++)for(int y=0;y<actual.Height;y++)
    Assert(actual.GetPixel(x,y)==expected.GetPixel(x,y),"main glyph "+x+","+y+" wanted "+left+"/"+right);
  }
  if(gen==3)return;
  var lines=(System.Collections.IList)Call("MoveTargets",move,0);
  Assert(lines.Count==2,"missing double target rows");
  Assert(Row(lines[0])=="×"+left&&Row(lines[1])=="×"+right,"rows "+Row(lines[0])+"/"+Row(lines[1]));
  var hint=(string)Call("TargetHint",move,0);
  Assert(hint.Contains("×"+left)&&hint.Contains("×"+right),"hover rows");
 }
 static void Defense(int attack,int factor){
  var target=Slot(6);
  var data=(int[])Call("MemberData",target);
  var groups=(SortedDictionary<double,List<int>>)Call("DefenseGroups",target,data);
  Assert(groups.ContainsKey(factor)&&groups[factor].Contains(attack),"defense "+attack+" wanted "+factor);
 }
 static void SwitchTargets(){
  Battle(85,10);CheckEffect(85,0);
  if(gen>=4){
   foreach(int slot in new[]{7,6,7}){
    Call("FocusFoe",slot);
    var lines=(System.Collections.IList)Call("MoveTargets",85,0);
    Assert(lines.Count==1&&Row(lines[0])==(slot==6?"×0":"×1"),"focused target "+slot);
   }
   Call("FocusFoe",-1);CheckEffect(85,0);
  }
  Battle(85,65);CheckEffect(85,1);
  Defense(12,1);
 }
 static void Immune(int move,int defender,int attack=-1){
  Battle(move,defender);CheckEffect(move,0);
  if(attack>=0)Defense(attack,0);
  Set("includeAbility",false);CheckEffect(move,1);
  if(attack>=0)Defense(attack,1);
  Set("includeAbility",true);CheckEffect(move,0);
  if(gen<4)return;
  Battle(move,defender,65,1);CheckEffect(move,1);
  if(attack>=0)Defense(attack,1);
  foreach(var bypass in gen==4?new[]{104}:new[]{104,163,164}){
   Battle(move,defender,bypass);CheckEffect(move,1);
   if(attack>=0)Defense(attack,0);
   Battle(move,defender,bypass,0,1);CheckEffect(move,0);
  }
 }
 static void Status(){
  // Ironmon Languages/English.lua: Roar, Sing, Supersonic and Grass Whistle
  // have their own counters as well as the shared Soundproof check.
  Immune(46,21);Immune(48,20);
  foreach(int move in new[]{47,320}){
   Immune(move,15);Immune(move,72);
  }
  foreach(int move in new[]{46,47,48,320})Immune(move,43);
  Immune(261,18);Immune(261,41);Immune(86,7);Immune(137,7);
  // Only the GBA games block Glare against Ghost. Limber is independent.
  Battle(137,7,65,0,0,7,7);CheckEffect(137,0,gen==3?0:1);
  Battle(137,65,65,0,0,7,7);CheckEffect(137,gen==3?0:1,gen==3?0:1);
  foreach(int move in new[]{77,92,139})Immune(move,17);
  // Volt Absorb did not block Thunder Wave on the GBA.
  Battle(86,10);CheckEffect(86,gen==3?1:0);
  Battle(86,31);CheckEffect(86,gen==5?0:1);
  if(gen>=4){
   Immune(86,10);Immune(86,78);
   Battle(86,10,104,0,0,4,4);CheckEffect(86,0,0);
   Battle(92,17,104,0,0,8,8);CheckEffect(92,0,0);
   Battle(261,41,104,0,0,9,9);CheckEffect(261,0,0);
  }
  if(gen==5){Immune(86,31);Immune(73,157);}
  // Wonder Guard has no effect on these non-damaging moves.
  foreach(int move in new[]{73,86,92,261}){
   Battle(move,25);CheckEffect(move,1);
  }
 }
 static void Check(int width){
  gen=(int)Read("generation");
  Set("followEnemy",false);Set("showFirstFight",true);Set("showEffect",true);Set("includeAbility",true);
  panel.Size=new Size(width,234);
  Immune(85,10,12);Immune(55,11,10);Immune(52,18,9);Immune(89,26,4);
  Immune(33,25,0);Immune(304,43);Immune(45,43);Immune(90,5);
  Battle(67,25);CheckEffect(67,2,2);
  Battle(165,25);CheckEffect(165,1);
  Battle(85,31);CheckEffect(85,gen==5?0:1);
  if(gen>=4){
   Immune(85,78,12);Immune(55,87,10);
   Battle(55,114);CheckEffect(55,gen==5?0:1);
   Battle(89,26,104,0,0,2,2);CheckEffect(89,0,0);
   Battle(89,26,65,4);CheckEffect(89,1);
   Battle(89,26,104,8);CheckEffect(89,0);
   Battle(33,65,113,0,0,7,7);CheckEffect(33,1);
   Battle(33,65,113,0,1,7,7);CheckEffect(33,0,0);
  }
  if(gen==5){Immune(85,31,12);Immune(55,114,10);Immune(22,157,11);}
  SwitchTargets();
  Status();
  using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  type=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,args[0]=="en");
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-immunity-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(var code in new[]{"AXVJ","AXPJ","BPEJ","BPRJ","BPGJ","ADAJ","APAJ","CPUJ","IPKJ","IPGJ","IRAJ","IRBJ","IREJ","IRDJ"}){
    foreach(int width in new[]{300,355}){
     try{
      using(panel=(Control)Activator.CreateInstance(type,new object[]{code})){
       Set("recordRoot",Path.Combine(scratch.FullName,code+width));
       Check(width);
      }
     }catch(Exception error){
      Console.Error.WriteLine(code+" "+width+" "+error.GetBaseException());return 1;
     }
    }
    Console.WriteLine(args[0]+" "+code+" OK");
   }
  }finally{scratch.Delete(true);}
  return 0;
 }
}
