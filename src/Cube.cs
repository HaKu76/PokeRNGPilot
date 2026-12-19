using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public partial class Pilot {
 [DllImport("pilot_pf3.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern int cubeList(uint version,uint shadow,[Out]uint[] result,int capacity);
 internal sealed class CubeSession {
  internal string Code,Directory,Path;
  internal Process Child;
  internal uint Id,Seed,Frame;
  internal int Revision;
  internal bool Ready,Spot;
 }
 internal void OpenCube(CubeSession session){
  if(PairBusy||FieldBusy||busy||starterActive)return;
  HidePairs();
  foreach(Form f in new Form[]{calculator,automation,starterWindow,staticTools})
   if(f!=null&&!f.IsDisposed)f.Hide();
  if(field!=null&&!field.IsDisposed&&(!field.Cube||field.Spot!=session.Spot||field.GamePath!=session.Path||field.CubeEnded))field.Close();
  if(field==null||field.IsDisposed){
   field=new FieldWindow(this,false,session);
   Attach(field);Attach(field.Steps);
  }
  field.Reveal();
 }
 sealed partial class FieldWindow {
  readonly CubeSession cube;
  internal bool Cube{get{return cube!=null;}}
  uint LiveSeed{get{return Cube?cube.Seed:pilot.data[0];}}
  readonly List<uint> templates=new List<uint>();
  readonly List<bool> secondShadow=new List<bool>();
  TeamPanel cubeParty;
  DateTime cubeTime;
  internal bool Spot{get{return Cube&&cube.Spot;}}
  internal bool CubeEnded{get{return Cube&&cube.Child.HasExited;}}
  readonly Button readSpot=new Button();
  void SpotInputs(){
   Input(place,UI.T("地点","Location"),16,8,193);
   Input(species,UI.T("宝可梦","Pokémon"),219,8,206);
   Input(pickupSeed,UI.T("遇敌种子","Encounter seed"),16,72,138);
   Input(pickup,UI.T("遇敌起始帧","Encounter start"),164,72,145);
   Input(pickupCount,UI.T("遇敌数量","Count"),319,72,130);
   ButtonAt(this,readSpot,UI.T("读取遇敌种子","Read encounter seed"),459,91,223,()=>{
    if(Connected){pickupSeed.Text=cube.Seed.ToString("X8");pickup.Value=0;}
   });
   count.Value=100;pickupCount.Value=100;pickupSeed.Text="";
   place.SelectedIndexChanged+=(o,e)=>{Species();if(direction.SelectedIndex>=0)LoadOffset();};
   int n=areaList(version,0,0,areas,512);
   var labels=UI.T("岩石|绿洲|洞窟","Rock|Oasis|Cave").Split('|');
   for(int i=0;i<n;i++)place.Items.Add(labels[areas[i*14]]);
   if(n>0)place.SelectedIndex=0;
  }
  void CubeInputs(){
   Input(terrain,UI.T("类型","Category"),16,8,198);
   Input(species,UI.T("宝可梦","Pokémon"),224,8,458);
   terrain.Items.AddRange(new[]{UI.T("定点与赠送","Static and gifts"),UI.T("暗影宝可梦","Shadow Pokémon")});
   feebas.Text=UI.T("第一只暗影宝可梦尚未生成","First shadow not generated");
   Put(this,feebas,16,91,342,32);
   species.SelectedIndexChanged+=(o,e)=>{
    int index=species.SelectedIndex;
    if(index<0)return;
    feebas.Visible=secondShadow[index];feebas.Checked=false;
    LoadOffset();
   };
   terrain.SelectedIndexChanged+=(o,e)=>{
    var entries=new uint[512*4];
    int n=cubeList(version,(uint)terrain.SelectedIndex,entries,512);
    species.Items.Clear();templates.Clear();dex.Clear();secondShadow.Clear();
    for(int i=0;i<n*4;i+=4){
     uint id=entries[i+1];
     if(id==0||id>386)continue;
     dex.Add(id);templates.Add(entries[i]);secondShadow.Add(entries[i+3]!=0);
     species.Items.Add(names[id-1]+"    Lv."+entries[i+2]+"    #"+(entries[i]+1));
    }
    if(templates.Count>0)species.SelectedIndex=0;
   };
   terrain.SelectedIndex=0;
  }
  void SetupCube(){
   direction.Enabled=false;direction.SelectedIndex=0;
   game.Click+=(o,e)=>{cubeParty.Visible=!cubeParty.Visible;LayoutSteps();};
   cubeParty=new TeamPanel(code){Dock=DockStyle.Bottom};
   cubeParty.ClosePanel=()=>{cubeParty.Hide();LayoutSteps();};Steps.Controls.Add(cubeParty);
   var timer=new Timer{Interval=120};timer.Tick+=(o,e)=>PollCube();
   Disposed+=(o,e)=>timer.Dispose();timer.Start();
  }
  void RefreshCube(){
   if(cubeParty==null)return;
   game.Text=cubeParty.Visible?UI.T("收起队伍","Hide party"):UI.T("显示队伍","Show party");
   readSpot.Enabled=read.Enabled=cube.Ready&&!Working;
   run.Text=Working?UI.T("停止并回退","Stop and restore"):UI.T("自动确认","Auto confirm");
   bool initial=!Spot&&Selected>=0&&query[2]==0&&(data[Selected+2]==133||data[Selected+2]==196||data[Selected+2]==197);
   run.Enabled=Working||cube.Ready&&Selected>=0&&identity==cube.Id&&(initial||cube.Id!=0);
   live.Text=!cube.Ready?UI.T("等待 Dolphin 脚本","Waiting for Dolphin Lua"):
    String.Format("TID {0:D5}    SID {1:D5}\nSeed  {2:X8}    "+UI.T("帧 ","Frame ")+"{3}",cube.Id&65535,cube.Id>>16,cube.Seed,cube.Frame);
   guide.Text=Spot?UI.T("按投食帧手动投食\n停在遇敌前，点击自动确认","Set the food manually.\nConfirm at the encounter."):initial?UI.T("停在名字确认前\n然后点击自动确认","Wait before confirming the name.\nClick Auto confirm."):
    terrain.SelectedIndex==1?UI.T("停在触发战斗的对话前\n然后点击自动确认","Wait before triggering battle.\nClick Auto confirm."):
    UI.T("停在领取或遇敌前\n然后点击自动确认","Wait at the last prompt.\nClick Auto confirm.");
  }
  void PollCube(){
   try{
    if(cube.Child.HasExited){Working=false;Close();return;}
    if(!Visible)return;
    var h=cube.Child.MainWindowHandle;
    if(h==IntPtr.Zero){cube.Child.Refresh();h=cube.Child.MainWindowHandle;}
    if(h!=IntPtr.Zero&&pilot.linked.Checked&&!IsZoomed(h)&&!IsIconic(h)){
     Rectangle a=BoundsOf(h,true),b=BoundsOf(Handle,true),c=BoundsOf(Steps.Handle,true);
     var area=Screen.FromHandle(h).WorkingArea;
     if(a.Width+b.Width+c.Width<=area.Width&&!a.IsEmpty){
      int x=Math.Max(area.Left,Math.Min(a.Left,area.Right-a.Width-b.Width-c.Width));
      MoveVisible(h,x,a.Top);MoveVisible(Handle,x+a.Width,a.Top);MoveVisible(Steps.Handle,x+a.Width+b.Width,a.Top);
     }
    }
    var path=Path.Combine(cube.Directory,"frame");
    if(!File.Exists(path)){cube.Ready=false;cubeParty.UpdateTeam(PartyReader.Empty());RefreshGame();return;}
    var stamp=File.GetLastWriteTimeUtc(path);
    if(stamp==cubeTime)return;
    var lines=File.ReadAllLines(path);
    if(lines.Length!=10)return;
    var header=lines[0].Split();
    if(header.Length!=6||header[3]!=code)return;
    uint seed=Convert.ToUInt32(header[0],16),id=uint.Parse(lines[1]),frame=uint.Parse(header[1]);
    int phase=int.Parse(header[4]);
    uint left=uint.Parse(header[5]);
    cube.Seed=seed;cube.Frame=frame;cube.Id=id;cube.Ready=true;cubeTime=stamp;
    cubeParty.UpdateTeam(lines);
    Report(new long[]{frame,0,seed,0,id,phase,0,left},null);
   }catch(IOException){}catch(FormatException){}catch(OverflowException){}
   catch(InvalidOperationException){Working=false;Close();}
  }
 }
}
