using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Real96 DP/Pt/HGSS and BW: exercise the reader -> panel path without a process or save.
// The corresponding game tables are checked separately in tracker_roamer_maps.py.
static class TrackerRoamers {
 const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
 const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
 static Type panelType,readerType;
 static Control panel;
 static bool en;
 static string version;
 static object Read(string name){return panelType.GetField(name,Instance).GetValue(panel);}
 static object Call(string name,params object[] args){return panelType.GetMethod(name,Instance).Invoke(panel,args);}
 static void Check(bool value,string message){if(!value)throw new Exception(version+" "+message);}
 static void Click(int x,int y){Call("OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,x,y,0));}
 static void Update(string[] rows){Call("UpdateNdsTeam",rows,null);}
 static void Write(byte[] ram,int p,int value){BitConverter.GetBytes(value).CopyTo(ram,p);}
 static void Write16(byte[] ram,int p,int value){BitConverter.GetBytes((ushort)value).CopyTo(ram,p);}
 static void Slot(byte[] ram,int p,int species,int map,bool four){
  Write(ram,p,map);
  if(!four)ram[p+2]=10;
  Write(ram,p+4,four?31<<15:31+(31<<25));
  Write(ram,p+8,125);
  Write16(ram,p+12,species);Write16(ram,p+14,71);
  ram[p+16]=(byte)(four?50:40);ram[p+17]=(byte)(four?128:2);ram[p+18]=1;
 }
 static string Data(string[] rows){return Array.Find(rows,s=>s.StartsWith("roam "));}
 static List<long[]> Group(){return (List<long[]>)Read("roamers");}
 static int Selected(){return (int)Read("selectedRoamer");}
 static string Labels(){
  var texts=new List<string>();
  using(var image=new Bitmap(panel.Width,panel.Height)){
   panel.DrawToBitmap(image,panel.ClientRectangle);
   using(var g=Graphics.FromImage(image))
   using(var font=new Font(((System.Drawing.Text.PrivateFontCollection)Read("fonts")).Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel)){
    var extent=new Dictionary<int,float>();
    Action<string,int,int,string> capture=(s,x,y,c)=>{
     float right;
     Check(!extent.TryGetValue(y,out right)||right<=x,"overlap "+s+" at "+x+","+y+" after "+right);
     right=x+g.MeasureString(s,font,1000,StringFormat.GenericTypographic).Width;
     Check(right<=panel.Width&&y+font.GetHeight(g)<=panel.Height,"clipped "+s);
     extent[y]=right;texts.Add(s);
    };
    Call("DrawMap",capture,panel.Width);
   }
  }
  return String.Join("|",texts);
 }
 static void Inspect(string code,int width,bool testUI){
  var reader=Activator.CreateInstance(readerType,Instance,null,new object[]{code},null);
  var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(reader);
  var profile=profiles[version];
  bool four=!code.StartsWith("IR"),hg=code.StartsWith("IP"),pt=code.StartsWith("CPU");
  bool sequel=code.StartsWith("IRE")||code.StartsWith("IRD");
  int[] species=hg?(code.StartsWith("IPK")?new[]{243,244,380,0}:new[]{243,244,0,381}):
   pt?new[]{481,488,0,146,145,144}:four?new[]{481,488}:new[]{code.StartsWith("IRB")?641:642};
  int[] maps=hg?new[]{33,34,91,92}:four?new[]{200,204,342,343,344,345}:new[]{337};
  var ram=new byte[4194304];
  if(version.EndsWith("*"))ram[0x3ffe6c]=12;
  if(four){
   Write(ram,profile[0]-0x2000000,0x2010000);
   Write(ram,profile[3]-0x2000000,0x2080000);
  }
  int team=four?0x10000+profile[1]:profile[1]-0x2000000;
  ram[team-4]=1;
  int at=team+(hg?0x681c:pt?0x7f54:four?0x7308:code.StartsWith("IRB")?0x8d10:0x8cfc);
  int player=four?0x80000+(hg?0x1244:pt?0x1294:0x144c):team+0x1af58;
  for(int i=0;i<species.Length;i++)Slot(ram,at+20*i,species[i]==0?491:species[i],maps[i],four);
  Write16(ram,player,maps[0]);
  string[] snap={"","125","1 124 5 0 20 10 10 10 10 10 20 0 1 15 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0","-","-","-","-","-","-","-1 -1"};
  var read=readerType.GetMethod("NdsPanel",Instance);
  Func<string[]> rows=()=>(string[])read.Invoke(reader,new object[]{ram,snap});
  string data=Data(rows());
  if(sequel){Check(data==null,"B2W2 must not use BW layout");return;}
  int count=hg?3:pt?5:four?2:1;
  Check(data!=null&&data.Split(';').Length==count,"active count "+data);
  Check(data.Split(';')[0]=="roam "+species[0]+" "+maps[0]+" "+maps[0]+
   (four?" 50 71 6 0 125 1040187392":" 40 71 2 10 125 1040187423"),"decode "+data);
  if(!testUI)return;
  panel.Size=new Size(width,234);
  Update(rows());
  var page=panelType.GetField("page",Instance);
  page.SetValue(panel,Enum.Parse(page.FieldType,"Menu"));
  Click(35,207);
  Check(Read("page").ToString()=="Map"&&Group().Count==count,"open map");
  string labels=Labels();
  Check(labels.Contains(en?"Here":"同")||!four&&labels.Contains("与你同处一地"),"same map "+labels);
  if(four){
   if(!hg)Check(labels.Contains(en?"Valley Windworks":"山谷发电厂")&&labels.Contains(en?"Fuego Ironworks":"多多罗钢铁厂"),"landmarks");
   Click(33,72+30*(count-1));
   int last=species[species.Length-1]==0?380:species[species.Length-1];
   Check(Selected()==last,"last slot");
   ram[at+18]=0;Update(rows());
   Check(Selected()==last&&Group().Count==count-1,"retain selection by species");
   int slot=at+20*Array.IndexOf(species,last);
   Write(ram,slot,maps[Array.IndexOf(species,last)]+65536);
   Update(rows());Check(Selected()==0&&Group().Count==count-2,"reject high map bits");
   Write(ram,slot,maps[Array.IndexOf(species,last)]);
   ram[at+18]=1;Update(rows());
   Click(33,72);Check(Selected()==species[0],"first slot");
   Click(width-30,47);Check(Selected()==0,"back");
   Click(33,72);
  }
  labels=Labels();
  string hidden=((string[])Read("moves"))[237]+"   "+((string[])Read("typeNames"))[four?2:3]+"   35";
  Check(labels.Contains("★ "+(en?"Square":"方块"))&&labels.Contains(hidden),"PID and Hidden Power "+labels);
  snap[1]="124";Update(rows());
  if(four){Check(Selected()==0,"owner changed");Click(33,72);}
  Check(Labels().Contains("★ "+(en?"Star":"星星")),"star");
  snap[1]="";Update(rows());
  if(four)Click(33,72);
  Check(!Labels().Contains("★"),"unknown owner");
  snap[1]="125";
  Write16(ram,player,65535);Update(rows());
  Check(Group()[0][2]==-1&&!Labels().Contains(en?"Here":"同地图"),"unknown player");
  if(!hg&&four){
   Write(ram,at,345);Write16(ram,player,346);Update(rows());
   Check(!Labels().Contains(en?"Here":"同地图"),"different segments");
  }
  if(!four){
   Write16(ram,at,345);Write16(ram,player,345);Update(rows());
   Check(Labels().Contains(en?"Route 8":"8号道路"),"map change");
   Write16(ram,at,337);Write16(ram,player,337);
  }
  for(int i=1;i<species.Length;i++)ram[at+20*i+18]=0;
  Write16(ram,at,maps[0]);
  foreach(int map in new[]{0,65535,427,hg?9:four?348:338}){
   Write16(ram,at,map);Update(rows());
   Check(Read("roaming")==null&&Group().Count==0&&Labels().Contains(en?"Waiting for map":"等待地图数据"),"invalid map "+map);
  }
  Write16(ram,at,maps[0]);
  foreach(int offset in four?new[]{12,14,16,17,18}:new[]{2,12,14,16,17,18}){
   byte old=ram[at+offset];ram[at+offset]=255;
   if(offset==14)ram[at+14]=0;
   Update(rows());Check(Read("roaming")==null,"invalid byte "+offset);
   ram[at+offset]=old;Update(rows());Check(Group().Count==1,"recovery");
  }
  if(!four){
   ram[at+14]=126;Update(rows());Check(Read("roaming")==null,"excess HP");
   ram[at+14]=125;Update(rows());Check(Group().Count==1,"max HP");
  }
  ram[at+18]=0;Update(rows());
  Check(Group().Count==0&&Labels().Contains(en?"No active roamer":"暂无游走宝可梦"),"inactive");
  ram[at+18]=1;
  var corrupt=rows();
  int index=Array.FindIndex(corrupt,line=>line.StartsWith("roam "));
  corrupt[index]+=";"+corrupt[index].Substring(5);Update(corrupt);
  Check(Group().Count==1,"duplicate species");
  corrupt[index]="roam "+species[0]+" "+maps[0]+" 35 40 1 0 0 -1 0";Update(corrupt);
  Check(Read("roaming")==null,"negative PID");
  Update(rows());Check(Group().Count==1,"active before disconnect");
  Update(null);Check(Read("roaming")==null&&Group().Count==0&&Selected()==0,"disconnect");
  Update(rows());Check(Group().Count==1,"reconnect");
 }
 [STAThread] static int Main(string[] args){
  en=args[0]=="en";
  var app=Assembly.LoadFrom(Path.GetFullPath("build/Nds/PokeRNGPilot.exe"));
  panelType=app.GetType("Pilot+TeamPanel");
  readerType=app.GetType("PartyReader");
  app.GetType("UI").GetField("English",Static).SetValue(null,en);
  var scratch=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"prp-nds-roam-"+Guid.NewGuid()));
  try{
   app.GetType("Pilot").GetField("root",Static).SetValue(null,scratch.FullName);
   var baseReader=Activator.CreateInstance(readerType,Instance,null,new object[]{"ADAJ"},null);
   var profiles=(Dictionary<string,int[]>)readerType.GetField("profiles",Instance).GetValue(baseReader);
   foreach(string entry in profiles.Keys){
    version=entry;
    string code=entry.Substring(0,4);
    if(!entry.EndsWith("J"))Inspect(code,0,false);
    else foreach(int width in new[]{300,355}){
     using(panel=(Control)Activator.CreateInstance(panelType,new object[]{code})){
      panelType.GetField("recordRoot",Instance).SetValue(panel,Path.Combine(scratch.FullName,code+width));
      Inspect(code,width,true);
     }
    }
   }
   Console.WriteLine(args[0]+" "+profiles.Count+" versions OK");
  }catch(Exception error){
   Console.Error.WriteLine(version+" "+error.GetBaseException());return 1;
  }finally{scratch.Delete(true);}
  return 0;
 }
}
