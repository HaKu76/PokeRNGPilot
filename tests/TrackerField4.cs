using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Synthetic Gen IV BattleContext -> PartyReader -> panel. No emulator or save.
// Run from the repository root, once each with zh and en.
static class TrackerField4 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type readerType,panelType;
 static string version;
 static bool en;
 static void Check(bool ok,string message){if(!ok)throw new Exception(version+" "+message);}
 static void Put(byte[] bytes,int at,int n){BitConverter.GetBytes(n).CopyTo(bytes,at);}
 static object Reader(string code){return Activator.CreateInstance(readerType,Instance,null,new object[]{code},null);}
 static byte[] Member(byte pid){
  var raw=new byte[236];
  raw[0]=pid;raw[6]=1;raw[8]=1;raw[140]=5;raw[142]=12;raw[144]=20;
  var words=readerType.GetMethod("Words",Static);
  words.Invoke(null,new object[]{raw,8,128,(uint)1});
  words.Invoke(null,new object[]{raw,136,20,(uint)pid});
  return raw;
 }
 static void CheckProfile(int[] profile,Control panel){
  var reader=Reader(version.Substring(0,4));
  var ram=new byte[4194304];
  const int block=0x80000;
  Put(ram,profile[0]-0x02000000,0x02000000+block);
  if(version.EndsWith("*"))ram[0x3ffe6c]=12;
  bool hg=version.StartsWith("IP"),pt=version.StartsWith("CPU");
  int team=block+profile[1],enemy=block+profile[2],own=enemy-(hg?0x5d0:0x5b0);
  // ndstracker MemoryAddresses: enemyBase relative to statStagesPlayer.
  int stages=enemy-(hg?0x4f068-0x49e2c:pt?0x4be5c-0x475d0:0x4cd88-0x48598);
  int context=stages-0x2d58,field=context+0x180,mon=context+0x2d40;
  ram[team-4]=1;
  Member(21).CopyTo(ram,team);Member(21).CopyTo(ram,own);Member(22).CopyTo(ram,enemy);
  for(int side=0;side<2;side++){
   int b=mon+192*side;
   new byte[]{1,0,31,0,32,0,35,0,33,0,34,0,85,0}.CopyTo(ram,b);
   new byte[]{6,6,6,6,6,6,6,6}.CopyTo(ram,b+24);
   ram[b+32]=90;ram[b+39]=26;ram[b+44]=7;ram[b+52]=5;ram[b+76]=12;ram[b+80]=20;
   ram[b+104]=(byte)(21+side);
  }
  var read=readerType.GetMethod("NdsPanel",Instance);
  Func<string[]> snapshot=()=>(string[])read.Invoke(reader,new object[]{ram,null});
  Action<string[]> update=rows=>{if(panel!=null)panelType.GetMethod("UpdateNdsTeam",Instance).Invoke(panel,new object[]{rows,null});};
  Func<string,object> get=name=>panelType.GetField(name,Instance).GetValue(panel);
  Action clear=()=>{
   if(panel==null)return;
   Check(get("weatherCaption")==null&&!(bool)get("hasWeather")&&(int)get("weatherElement")==0&&
    ((List<string>)get("fieldEffects")).Count==0&&((Dictionary<int,int>)get("fieldMoves")).Count==0,
    "stale field or move link");
  };
  Put(ram,context+0x150,12);
  Action<int,int,int> test=(mask,turns,element)=>{
   Put(ram,field,mask);Put(ram,field+4,turns);
   string[] rows=snapshot();
   string line=Array.Find(rows,r=>r.StartsWith("field4 "));
   int countdown=(mask&0x55)!=0?turns:0;
   string expected="field4 "+mask+" "+countdown;
   Check(line==expected&&Array.IndexOf(rows,"battle-turn 13")>=0,expected+" got "+line);
   update(rows);
   if(panel==null)return;
   string text=(string)get("weatherCaption");
   Check(text!=null&&(int)get("weatherElement")==element&&(bool)get("hasWeather")==((mask&0x80ff)!=0),"weather "+mask);
   Check(countdown==0?!text.Contains(" · "):text.EndsWith(" · "+countdown+(en?countdown==1?" turn":" turns":" 回合")),text);
   var effects=(List<string>)get("fieldEffects");
   var links=(Dictionary<int,int>)get("fieldMoves");
   int n=0;
   foreach(int id in new[]{356,433}){
    int left=id==356?(mask>>12)&7:mask>>16;
    if(left==0)continue;
    Check(links[n]==id&&effects[n].EndsWith(" · "+left+(en?left==1?" turn":" turns":" 回合")),"effect timer "+id);
    n++;
   }
   Check(effects.Count==n&&links.Count==n,"effect expiry "+mask);
  };
  int[] elements={10,5,9,14};
  for(int i=0;i<4;i++){
   int sky=1<<(i*2);
   test(sky|0x55000,8,elements[i]);
   test(sky|0x21000,1,elements[i]);
   test(sky<<1,7,elements[i]);
  }
  test(0x8000,3,0);test(0x10000,255,0);test(0,0,0);
  foreach(var pair in new[]{new[]{1,0},new[]{4,9},new[]{16,-1},new[]{3,5},new[]{0x8010,4},
    new[]{0x6000,1},new[]{0x60000,2},new[]{0x80000,0}}){
   test(0x12001,3,10);
   var bad=snapshot();
   bad[Array.FindIndex(bad,r=>r.StartsWith("field4 "))]="field4 "+pair[0]+" "+pair[1];
   update(bad);clear();
   Put(ram,field,pair[0]);Put(ram,field+4,pair[1]);
   var invalid=snapshot();
   Check(!Array.Exists(invalid,r=>r.StartsWith("field4 ")),"accepted "+pair[0]+"/"+pair[1]);
   update(invalid);clear();
  }
  // The only surviving foe can be on the right in a double battle.
  Array.Copy(ram,mon+192,ram,mon+576,192);Array.Clear(ram,mon+192,192);
  test(0x11004,1,5);
  if(panel!=null){
   Check((int)get("battleTurn")==13,"right foe turn");
   panelType.GetField("page",Instance).SetValue(panel,Enum.Parse(get("page").GetType(),"Battle"));
   using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
  }
  Array.Clear(ram,enemy,236);update(snapshot());clear();
  if(panel!=null)Check((int)get("battleTurn")==0,"stale battle turn");
  Member(22).CopyTo(ram,enemy);test(0x11004,1,5);
  update(null);clear();test(0x11004,1,5);
 }
 [STAThread] static int Main(string[] args){
  en=args.Length>0&&args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  readerType=app.GetType("PartyReader");panelType=app.GetType("Pilot+TeamPanel");
  app.GetType("UI").GetField("English",Static).SetValue(null,en);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-field4-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(Reader("ADAJ"));
   int count=0;
   foreach(var profile in profiles){
    if(profile.Value[0]==0)continue;
    version=profile.Key;
    if(!version.EndsWith("J"))CheckProfile(profile.Value,null);
    else foreach(int width in new[]{300,355}){
     using(var panel=(Control)Activator.CreateInstance(panelType,new object[]{version})){
      panelType.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(scratch.FullName,version+width));
      panel.Size=new Size(width,234);
      CheckProfile(profile.Value,panel);
     }
    }
    count++;
   }
   Check(count>=37,"missing regional profiles");
   Console.WriteLine("Field4 "+(en?"en":"zh")+" "+count+" profiles OK");
  }catch(Exception e){Console.Error.WriteLine(version+" "+e.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
  return 0;
 }
}
