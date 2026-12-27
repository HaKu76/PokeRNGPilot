using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// BattleHandlerGen4:_getPokemonData keeps the user's last valid PID during
// Transform. Program.checkForAlternateForm distinguishes cosmetic/stat forms.
// Run this offline from the project root with zh, then en.
static class TrackerForms4 {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static Type readerType,panelType;
 static Control panel;
 static string code;
 static readonly HashSet<string> leaks=new HashSet<string>();
 static object Call(string name,params object[] args){return panelType.GetMethod(name,Instance).Invoke(panel,args);}
 static object Get(string name){return panelType.GetField(name,Instance).GetValue(panel);}
 static void Check(bool ok,string detail){if(!ok)throw new Exception(code+" "+panel.Width+" "+detail);}
 static void Put(byte[] ram,int at,int n){BitConverter.GetBytes(n).CopyTo(ram,at);}
 static void Short(byte[] ram,int at,int n){BitConverter.GetBytes((ushort)n).CopyTo(ram,at);}
 static byte[] Member(int species,byte pid,byte form,byte ability){
  var data=new byte[236];
  data[0]=pid;Short(data,8,species);data[10]=123;data[21]=ability;
  data[40]=33;data[48]=8;data[64]=(byte)(form<<3);
  data[140]=5;data[142]=12;data[144]=20;
  for(int j=0;j<5;j++)data[146+j*2]=(byte)(13+j);
  int sum=0;
  for(int i=8;i<136;i+=2)sum+=BitConverter.ToUInt16(data,i);
  Short(data,6,sum);
  var words=readerType.GetMethod("Words",Static);
  words.Invoke(null,new object[]{data,8,128,(uint)(ushort)sum});
  words.Invoke(null,new object[]{data,136,20,(uint)pid});
  return data;
 }
 static void Active(byte[] ram,int b,int species,byte pid,byte form,byte type,byte ability){
  Array.Clear(ram,b,192);
  Short(ram,b,species);
  for(int j=0;j<5;j++)ram[b+2+2*j]=(byte)(31+j);
  ram[b+12]=85;
  for(int j=0;j<8;j++)ram[b+24+j]=6;
  ram[b+32]=90;ram[b+36]=ram[b+37]=type;ram[b+38]=(byte)(0xe0|form);ram[b+39]=ability;
  ram[b+44]=5;ram[b+52]=5;ram[b+76]=9;ram[b+80]=20;ram[b+104]=pid;ram[b+120]=12;
 }
 static long[] Slot(int slot){return ((long[][])Get("slots"))[slot];}
 static void Verify(int slot,int original,int shown,int form,int type,int ability){
  var mon=Slot(slot);
  Check(mon!=null&&mon[0]==original&&mon[1]==(slot==0?21:22),"party identity");
  var meta=(int[])Call("MemberData",mon);
  Check(meta[0]==shown&&meta[2]==type&&meta[3]==type&&mon[11]==ability,"live data "+shown);
  Check((int)Call("PortraitKey",mon)==(form==0?0:shown*32+form),"portrait "+shown+"/"+form);
  Check((form==0||((string)Call("MemberSuffix",mon)).Length>0)&&mon[40]==form,"form label "+shown);
  Check(mon[5]==31&&mon[12]==85&&mon[20]==12,"live stats, moves and item");
 }
 static void Inspect(){
  var reader=Activator.CreateInstance(readerType,Instance,null,new object[]{code},null);
  var profile=((Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(reader))[code];
  var ram=new byte[4194304];
  Put(ram,profile[0]-0x02000000,0x02080000);
  bool hg=code.StartsWith("IP"),pt=code.StartsWith("CPU");
  int team=0x80000+profile[1],enemy=0x80000+profile[2],own=enemy-(hg?0x5d0:0x5b0);
  int actor=enemy-(hg?0x523c:pt?0x488c:0x47f0)-24,foe=actor+192;
  ram[team-4]=1;Member(351,21,0,59).CopyTo(ram,team);Array.Copy(ram,team,ram,own,236);
  Member(421,22,0,122).CopyTo(ram,enemy);
  Func<string[]> rows=()=>(string[])readerType.GetMethod("NdsPanel",Instance).Invoke(reader,new object[]{ram,null});
  Action update=()=>Call("UpdateNdsTeam",rows(),null);
  // The high bits of BattleMon +0x26 are not form bits.
  Active(ram,foe,421,22,1,12,122);
  foreach(byte form in new byte[]{1,2,3,0}){
   byte raw=new byte[]{0,10,11,15}[form];
   Active(ram,actor,351,21,form,raw,59);
   update();Verify(0,351,351,form,raw>9?raw-1:raw,59);Verify(6,421,421,1,11,122);
   var original=(long[])Call("HistoryMember",Slot(0));
   Check(original[40]==0&&original[12]==33,"weather form persisted");
   Check(((Dictionary<int,int>)Get("encounterForms"))[421]==1,"species view lost sunshine form");
  }
  // The opponent's copied species, moves, stats and item must not pollute
  // the original seen record. Use a stat form available in every Gen IV game.
  Member(132,22,0,7).CopyTo(ram,enemy);
  Active(ram,foe,132,22,0,0,7);update();
  Active(ram,foe,386,22,2,14,46);Put(ram,foe+0x70,1<<21);
  foreach(byte pid in new byte[]{22,99,99}){
   ram[foe+104]=pid;update();Verify(6,132,386,2,13,46);
   using(var image=new Bitmap(panel.Width,panel.Height))panel.DrawToBitmap(image,panel.ClientRectangle);
   var saved=(long[])Call("HistoryMember",Slot(6));
   Check(!((Dictionary<int,int>)Get("encounterForms")).ContainsKey(132),"copied appearance persisted");
   Check(saved[0]==132&&saved[11]==7&&saved[12]==33&&saved[13]==8&&saved[40]==0,"copied form or moves in history");
   var records=(Dictionary<string,long[]>)Get("records");
   var recorded=records[(string)Call("Identity",saved)];
   Check(recorded[5]==saved[5]&&recorded[20]==saved[20]&&recorded[40]==0,"record differs from original");
   if(saved[5]!=13||saved[6]!=14||saved[7]!=16||saved[8]!=17||saved[9]!=15||saved[20]!=123)
    leaks.Add(code+" "+panel.Width+" temporary stats/item in history: "+saved[5]+"/"+saved[20]);
  }
  panelType.GetField("allowPin",Instance).SetValue(panel,true);
  Call("TogglePin",6);
  ram[foe+116]=1;update();
  Check(Get("weatherCaption")==null&&((System.Collections.IDictionary)Get("liveBattlers")).Count==0,"reused PID with wrong owner");
  Active(ram,foe,132,22,0,0,7);update();Verify(6,132,132,0,0,7);
  var pinned=(long[])Get("pinnedFoe");
  Check(pinned!=null&&(int)Call("PortraitKey",pinned)==386*32+2&&((long[])Call("HistoryMember",pinned))[40]==0,"pinned form");
  Call("TogglePin",6);
  Check(Get("pinnedFoe")==null,"unpin");
  if(pt||hg){
   Member(492,22,1,32).CopyTo(ram,enemy);
   Active(ram,foe,492,22,0,12,30);update();Verify(6,492,492,0,11,30);
   Check(((long[])Call("HistoryMember",Slot(6)))[40]==1,"lost original Sky form");
   Active(ram,foe,492,22,1,12,32);update();Verify(6,492,492,1,11,32);
  }
  Active(ram,actor,351,21,3,15,59);update();Verify(0,351,351,3,14,59);
  Array.Clear(ram,enemy,236);update();
  Check(Slot(6)==null&&Slot(0)[5]==13&&Slot(0)[20]==123&&((int)Call("PortraitKey",Slot(0)))==0,"battle exit");
  Call("UpdateNdsTeam",null,null);
  Check(Slot(0)==null&&Slot(6)==null,"disconnect");
 }
 [STAThread] static int Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  readerType=app.GetType("PartyReader");panelType=app.GetType("Pilot+TeamPanel");
  bool en=args.Length>0&&args[0]=="en";
  app.GetType("UI").GetField("English",Static).SetValue(null,en);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-forms4-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   foreach(string id in new[]{"ADAJ","APAJ","CPUJ","IPKJ","IPGJ"})foreach(int width in new[]{300,355}){
    code=id;
    using(panel=(Control)Activator.CreateInstance(panelType,new object[]{id})){
     panelType.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(scratch.FullName,id+width));
     panel.Size=new Size(width,234);Inspect();
    }
   }
   if(leaks.Count>0)throw new Exception(String.Join(Environment.NewLine,leaks));
   Console.WriteLine("Forms4 "+(en?"en":"zh")+" 5 games x 2 widths OK");
  }catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
  finally{scratch.Delete(true);}
  return 0;
 }
}
