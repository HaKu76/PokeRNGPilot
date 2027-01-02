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
 internal static bool ValidColoCard(byte[] bytes,string code){return FieldWindow.CardTrainer(bytes,code).HasValue;}
 internal sealed class CubeSession {
  internal string Code,Directory,Path,UserFolder;
  internal Process Child;
  internal uint Id,Seed,Frame,RtcOrigin;
  internal int RtcCalls;
  internal int Revision;
  internal bool Ready,Spot;
 }
 Form catchWindow;
 bool catching;
 internal void OpenSnag(CubeSession session){
  if(!Library.ColoRtc(session.Code))return;
  if(catchWindow!=null&&!catchWindow.IsDisposed){catchWindow.Activate();return;}
  if(PairBusy||FieldBusy||busy||starterActive)return;
  HidePairs();HideField();
  var dock=new ToolGroup();
  var w=catchWindow=new Form{Text=Library.GameName("GC6")+UI.T("捕捉乱数"," Capture RNG"),Icon=Icon,
   Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,ForeColor=UI.Primary,ClientSize=new Size(480,524),
   FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,StartPosition=FormStartPosition.CenterScreen};
  Func<string,int,int,int,int,Label> label=(text,x,y,width,height)=>{
   var l=new Label{Text=text,Bounds=new Rectangle(x,y,width,height),TextAlign=ContentAlignment.MiddleLeft};
   w.Controls.Add(l);return l;
  };
  var heading=label(UI.T("捕捉目标","Capture target"),18,12,320,26);
  heading.Font=new Font(w.Font,FontStyle.Bold);
  var target=label("",18,42,444,50);
  target.BackColor=Color.FromArgb(240,245,248);target.Padding=new Padding(10,0,0,0);
  var pic=new PictureBox{Bounds=new Rectangle(18,110,242,194),SizeMode=PictureBoxSizeMode.Zoom};
  pic.Image=GuideImages.Load(Resource(@"assets\guides\GC6J\capture.png"));
  w.Controls.Add(pic);
  if(pic.Image!=null){
   pic.Cursor=Cursors.Hand;
   pic.Click+=(o,e)=>{
    using(var view=new Form{Text=w.Text,Icon=Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=pic.Image.Size,BackColor=Color.Black})
    using(var full=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=pic.Image}){
     view.Controls.Add(full);full.Click+=(a,b)=>view.Close();view.ShowDialog(w);
    }
   };
  }
  label(UI.T("① 第一只选择球，对准暗影宝可梦并确认。","1. Choose a ball and confirm the Shadow target."),276,100,188,68);
  label(UI.T("② 第二只停在右下角「呼唤」，先别按 A。","2. Highlight Call for your second Pokémon. Do not press A."),276,168,188,74);
  label(UI.T("③ 点击自动确认。失败后读档重试，成功后核对 PID。","3. Auto confirm retries from a checkpoint and verifies the PID."),276,242,188,78);
  label(UI.T("最多尝试次数","Attempt limit"),18,326,180,30);
  var limit=new NumericUpDown{Minimum=1,Maximum=100,Value=30,Bounds=new Rectangle(204,327,88,30)};
  w.Controls.Add(limit);
  var progress=new ProgressBar{Bounds=new Rectangle(18,392,444,6),Visible=false};
  w.Controls.Add(progress);
  var live=label("",18,363,444,27);
  var note=label("",18,401,444,54);
  var start=new Button{Bounds=new Rectangle(18,462,444,44)};
  UI.PrimaryButton(start);w.Controls.Add(start);
  var timer=new Timer{Interval=120};
  string folder=session.Directory,request=Path.Combine(folder,"request"),result=Path.Combine(folder,"capture");
  var species=File.ReadAllLines(Resource(@"assets\ironmon\species.txt"));
  var names=File.ReadAllLines(Resource(@"assets\gen3\species"+UI.T("_zh","_en")+".txt"));
  int token=0,raw=0;uint pid=0,owner=0;
  bool pending=false,stopping=false,ready=false,finished=false;
  string confirm=UI.T("自动确认","Auto confirm");
  start.Text=confirm;start.Enabled=false;
  Func<string,bool> send=cmd=>{
   string tmp=Path.Combine(folder,"capture-"+Guid.NewGuid().ToString("N"));
   try{File.WriteAllText(tmp,cmd);File.Move(tmp,request);return true;}
   catch(IOException){if(File.Exists(tmp))File.Delete(tmp);return false;}
  };
  start.Click+=(o,e)=>{
   if(pending){
    stopping=true;start.Enabled=false;
    note.Text=UI.T("正在回退。若已暂停，请恢复游戏。","Restoring. Resume Dolphin if paused.");return;
   }
   if(!ready||FieldBusy||PairBusy||File.Exists(Path.Combine(folder,"advancing")))return;
   token=Environment.TickCount&int.MaxValue;
   if(!send(String.Format("31 {0} {1} 0 {2} {3} 0 {4}",token,pid,owner,limit.Value,raw)))return;
   progress.Value=0;progress.Maximum=(int)limit.Value;progress.Visible=true;
   catching=pending=true;finished=false;limit.Enabled=false;
   start.Text=UI.T("停止并回退","Stop and restore");
   note.Text=UI.T("等待游戏响应，若已暂停请按 P 恢复。","Waiting for Dolphin. Press P to resume if paused.");
  };
  timer.Tick+=(o,e)=>{
   try{
    if(session.Child.HasExited){pending=false;w.Close();return;}
    dock.Update(Library.DolphinWindow(session.Child,session.Code),w,null,linked.Checked);
    if(pending){
     if(stopping&&!File.Exists(request)&&send("32 "+token+" 0 0 0"))stopping=false;
     if(!File.Exists(result))return;
     var r=File.ReadAllText(result).Trim().Split();
     if(r.Length<5||r[0]!=token.ToString()||r[3]!=pid.ToString())return;
     int state=int.Parse(r[1]);
     progress.Value=Math.Min(progress.Maximum,int.Parse(r[2]));
     live.Text=UI.T("尝试 ","Attempt ")+r[2]+" / "+limit.Value+"     Seed  "+r[4];
     int measured;
     if(r.Length>=6&&int.TryParse(r[5],out measured)&&measured>=0)
      live.Text+=UI.T("    偏移值 ","    Offset ")+measured;
     if(state==1||state==2){
      if(start.Enabled)note.Text=state==1?UI.T("正在准备即时存档","Preparing checkpoint"):UI.T("正在核对队伍和电脑盒子中的 PID","Checking the PID in the party and PC.");
      return;
     }
     progress.Visible=false;finished=true;catching=pending=stopping=false;limit.Enabled=true;start.Text=confirm;start.Enabled=false;
     note.Text=state==3?UI.T("捕捉成功，PID 已核对。","Caught and PID verified."):
      state==-4?UI.T("PID 未核对，已暂停。请检查队伍或电脑。","PID unverified. Paused. Check your party or PC."):
      state==-3?UI.T("请核对暗影目标和「呼唤」位置后重试。","Check the Shadow target and Call position."):
      state==-2?UI.T("已停止并回退","Stopped and restored."):UI.T("已达到尝试上限，已回退","Attempt limit reached. Restored.");
     return;
    }
    var lines=File.ReadAllLines(Path.Combine(folder,"frame"));
    if(!PartyReader.CubeFrame(lines))return;
    if(lines.Length<2)return;
    var h=lines[0].Split();
    if(h.Length<6||h[3]!=session.Code||!uint.TryParse(lines[1],out owner))return;
    if(!finished)live.Text="Seed  "+h[0]+"     "+UI.T("模拟帧 ","Frame ")+h[1];
    var row=Array.Find(lines,x=>x.StartsWith("cube-field "));
    ready=false;
    if(row!=null){
     var lanes=row.Substring(11).Split('|');
     for(int j=2;j<lanes.Length;j++){
      var entry=lanes[j].Split(';');if(entry.Length<2)continue;
      var a=entry[1].Split();
      if(a.Length<33||a[32]=="0"||a[10]=="0")continue;
      if(finished&&pid.ToString()!=a[1])finished=false;
      raw=int.Parse(a[0]);pid=uint.Parse(a[1]);
      if(raw<1||raw>species.Length)continue;
      int dex=int.Parse(species[raw-1].Split()[0]);
      if(dex<1||dex>names.Length)continue;
      target.Text=names[dex-1]+"   Lv."+a[2]+"    HP "+a[10]+"/"+a[4]+"    PID "+pid.ToString("X8");
      ready=true;break;
     }
    }
    if(!ready&&!finished)target.Text=UI.T("等待暗影宝可梦上场","Waiting for a Shadow Pokémon");
    start.Enabled=ready&&!File.Exists(Path.Combine(folder,"advancing"));
    if(!finished)note.Text=UI.T("请先确认站位和指令。自动重试期间不要操作游戏。","Check the cursor before starting. Leave the game controls untouched while retrying.");
   }catch(IOException){}catch(FormatException){}catch(InvalidOperationException){pending=false;w.Close();}
  };
  w.FormClosing+=(o,e)=>{if(pending&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;start.PerformClick();}};
  w.FormClosed+=(o,e)=>{catching=false;timer.Dispose();if(pic.Image!=null)pic.Image.Dispose();};
  timer.Start();w.Show();dock.Update(Library.DolphinWindow(session.Child,session.Code),w,null,linked.Checked);
 }
 internal bool? EmbeddedCubeParty(string path,bool? visible=null){
  Form host=null;
  if(field!=null&&!field.IsDisposed&&field.Cube&&field.GamePath==path&&!field.CubeEnded)
   host=field.Steps;
  if((host==null||!host.Visible)&&pairs!=null&&!pairs.IsDisposed&&pairs.PathName==path)
   host=pairs.Steps;
  if(host==null||host.IsDisposed||!host.Visible)return null;
  foreach(Control control in host.Controls){
   var panel=control as TeamPanel;
   if(panel==null)continue;
   if(visible.HasValue&&panel.Visible!=visible.Value){
    panel.Visible=visible.Value;
    host.PerformLayout();
   }
   return panel.Visible;
  }
  return null;
 }
 internal void OpenCube(CubeSession session){
  if(PairBusy||FieldBusy||busy||starterActive)return;
  HidePairs();
  if(catchWindow!=null&&!catchWindow.IsDisposed)catchWindow.Close();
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
   Input(pickupSeed,UI.T("遇敌 Seed","Encounter seed"),16,72,138);
   Input(pickup,UI.T("遇敌起始帧","Encounter start"),164,72,145);
   Input(pickupCount,UI.T("遇敌数量","Count"),319,72,130);
   ButtonAt(this,readSpot,UI.T("读取遇敌 Seed","Read encounter seed"),459,91,223,async ()=>{
    if(Connected&&!Working&&await PauseForRead(this,cube.Directory,PollCube)&&Connected&&!Working){
     pickupSeed.Text=cube.Seed.ToString("X8");pickup.Value=0;
    }
   });
   count.Maximum=1000000;count.Value=100;pickupCount.Value=100;pickupSeed.Text="";
   place.SelectedIndexChanged+=(o,e)=>{Species();if(direction.SelectedIndex>=0)LoadOffset();};
   int n=areaList(version,0,0,areas,512);
   var labels=UI.T("岩石|绿洲|洞窟","Rock|Oasis|Cave").Split('|');
   for(int i=0;i<n;i++)place.Items.Add(labels[areas[i*14]]);
   if(n>0)place.SelectedIndex=0;
  }
  // PF display order differs from the existing native and saved offset keys.
  // UI groups can mix PF categories. Keep native IDs on each row for generation and lookup.
  readonly List<int> cubeSources=new List<int>();
  const int SnagListIndex=3,DialogueIndex=4,TransitionIndex=5,ChainIndex=6,ReaderIndex=7;
  // First encounters in Colosseum. Keep optional Card e battles together at the end.
  static readonly uint[] ColoStory={197,196,296,153,156,159,200,218,164,180,188,195,162,193,223,226,211,307,206,333,185,237,244,166,245,
   207,215,221,234,168,190,198,205,210,329,243,192,225,214,227,241,359,229,357,376,248,235,217,213,176,179,175,212};
  static int StoryRank(uint id){
   int rank=Array.IndexOf(ColoStory,id);
   return rank<0?int.MaxValue:rank;
  }
  static bool IsDirectionalEncounter(int id){return id==190||id==198||id==205||id==207||id==214||id==215||id==221||id==227||id==234||id==241;}
  static bool IsEReader(int id){return id==175||id==179||id==212;}
  int CubeGroup(int source,int id){
   if(Library.ColoRtc(code)){
    if(code=="GC6J"&&source==1&&IsEReader(id))return ReaderIndex;
    if((source==0||source==1)&&IsDirectionalEncounter(id))return SnagListIndex;
    if(source==1&&id==217)return SnagListIndex;
    if(source==1&&id==296)return ChainIndex;
    if(source==0)switch(id){
     case 192:case 225:case 185:case 206:case 235:case 237:case 244:case 245:return SnagListIndex;
     case 153:case 156:case 159:case 162:case 164:case 166:case 168:case 180:case 188:case 195:
     case 176:case 200:case 210:case 211:case 218:case 243:case 307:case 329:case 333:return DialogueIndex;
     case 193:case 223:return TransitionIndex;
     case 213:case 226:case 229:case 248:case 357:case 359:case 376:return ChainIndex;
    }
   }
   return source==2?1:source==1?2:0;
  }
  int CubeCategory{get{
   int i=species.SelectedIndex;
   return i>=0&&i<cubeSources.Count?cubeSources[i]:terrain.SelectedIndex==1?2:terrain.SelectedIndex==2?1:0;
  }}
  bool IsChannel{get{return Cube&&!Spot&&CubeCategory==2;}}
  readonly ComboBox evolutionForm=Combo();
  bool Dunsparce{get{return Cube&&!Spot&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==206;}}
  int EvolutionFilter{get{return Dunsparce?evolutionForm.SelectedIndex:0;}}
  static int EvolutionIndex(uint pid){return pid%100==0?2:1;}
  static bool MatchesEvolution(uint pid,int filter){
   // Transported Gen III Pokémon use the original PID as encryption constant.
   return filter==0||EvolutionIndex(pid)==filter;
  }
  void CubeInputs(){
   if(!Spot){count.Maximum=1000000;count.Value=1000000;}
   Input(terrain,UI.T("分类","Category"),16,8,198);
   StaticSpecies(224,458);
   var formLabel=new Label{Text=UI.T("土龙节节","Dudunsparce"),TextAlign=ContentAlignment.MiddleLeft};
   evolutionForm.AccessibleName=formLabel.Text;
   evolutionForm.Items.AddRange(new[]{UI.T("任意","Any"),UI.T("两节形态","Two-Segment Form"),UI.T("三节形态","Three-Segment Form")});
   evolutionForm.SelectedIndex=0;
   Put(this,formLabel,421,8,178,24);
   Put(this,evolutionForm,421,33,178,29);
   Label speciesLabel=null;
   foreach(Control c in Controls)if(c is Label&&c.Left==224&&c.Top==8)speciesLabel=(Label)c;
   species.SelectedIndexChanged+=(o,e)=>{
    bool show=Dunsparce;
    formLabel.Visible=evolutionForm.Visible=show;
    if(table.Columns.Contains("evolution"))table.Columns["evolution"].Visible=show;
    species.Width=show?187:375;
    if(speciesLabel!=null)speciesLabel.Width=species.Width;
   };
   terrain.Items.AddRange(new[]{"Non Shadow Locks",UI.T("频道","Channel"),"Shadow Locks"});
   if(Library.ColoRtc(code))terrain.Items.AddRange(new[]{UI.T("图鉴过帧","Snag List"),UI.T("战前对话","Pre-battle Dialogue"),UI.T("切换场景","Area Transition"),UI.T("连战","Consecutive Battles")});
   if(code=="GC6J")terrain.Items.Add(UI.T("E卡联动","e-Reader"));
   feebas.Text="First Shadow Unset";
   Put(this,feebas,16,91,342,32);
   species.SelectedIndexChanged+=(o,e)=>{
    int index=species.SelectedIndex;
    if(index<0)return;
    feebas.Visible=secondShadow[index];feebas.Checked=false;
    LoadOffset();
   };
   terrain.SelectedIndexChanged+=(o,e)=>{
    var entries=new uint[512*4];
    species.Items.Clear();templates.Clear();dex.Clear();levels.Clear();secondShadow.Clear();cubeSources.Clear();
    int group=terrain.SelectedIndex;
    for(int source=0;source<=2;source++){
     if(group<SnagListIndex&&source!=(group==1?2:group==2?1:0))continue;
     if(group>=SnagListIndex&&source==2)continue;
     int n=cubeList(version,(uint)source,entries,512);
     for(int i=0;i<n*4;i+=4){
      uint id=entries[i+1];
      if(id==0||id>386||(group>=SnagListIndex&&!(Library.ColoRtc(code)&&group==SnagListIndex&&source==0&&id==156)&&CubeGroup(source,(int)id)!=group))continue;
      int at=dex.Count;
      if(code=="GC6J"||code=="GC6E"){
       int rank=StoryRank(id);
       while(at>0&&StoryRank(dex[at-1])>rank)at--;
      }
      cubeSources.Insert(at,source);dex.Insert(at,id);templates.Insert(at,entries[i]);secondShadow.Insert(at,entries[i+3]!=0);
      levels.Insert(at,entries[i+2]);species.Items.Insert(at,names[id-1]);
     }
    }
    if(templates.Count>0)species.SelectedIndex=0;
   };
   terrain.SelectedIndex=0;
  }
  IEnumerable<int[]> CubeChoices(int wanted,string location){
   if(Spot){
    for(int i=0;i<place.Items.Count;i++){
     if(place.Items[i].ToString()!=location)continue;
     for(int j=1;j<=13;j++)if((areas[i*14+j]&65535)==wanted){
      yield return new[]{-1,i,wanted};break;
     }
    }
    yield break;
   }
   foreach(var choice in CubeTemplates(wanted,location))yield return choice;
  }
  bool CubeHasTemplate(int wanted){
   using(var choices=CubeTemplates(wanted,"").GetEnumerator())return choices.MoveNext();
  }
  IEnumerable<int[]> CubeTemplates(int wanted,string location){
   var entries=new uint[512*4];
   for(int category=0;category<=1;category++){
    int count=cubeList(version,(uint)category,entries,512);
    for(int i=0;i<count*4;i+=4){
     if(entries[i+1]!=wanted)continue;
     // PF separates Spheal at Cipher Lab from Phenac/Citadark.
     if(version==6&&wanted==363&&location.StartsWith("Cipher Lab")&&entries[i]!=10)continue;
     yield return new[]{category,(int)entries[i],wanted};
    }
   }
  }
  bool ApplyCubeChoice(int[] v){
   if(Working||v==null||v.Length!=3||Spot!=(v[0]==-1))return false;
   if(Spot)place.SelectedIndex=v[1];else terrain.SelectedIndex=CubeGroup(v[0],v[2]);
   int index=Spot?dex.IndexOf((uint)v[2]):-1;
   if(!Spot)for(int i=0;i<templates.Count;i++)if(cubeSources[i]==v[0]&&templates[i]==v[1]&&dex[i]==v[2]){index=i;break;}
   if(index<0||dex[index]!=v[2])return false;
   species.SelectedIndex=index;
   return true;
  }
  readonly CheckBox nextBird=new CheckBox{Text=UI.T("顺延到下一异色","Next shiny"),Checked=true};
  int[] birdRows;
  bool birdRolling,birdSent;
  uint birdLast;
  int birdBatch,birdMask,birdForm;
  string BirdCommand(int selected){
   birdRolling=nextBird.Checked&&data[selected+8]!=0;
   birdBatch=1;birdSent=false;birdForm=EvolutionFilter;birdMask=IVRequirement(perfect);
   return PackBirdRows(selected,birdRolling?"30":"27");
  }
  string PackBirdRows(int selected,string kind){
   var indices=new List<int>();
   for(int i=0;i<order.Length;i++){
    int k=order[i];
    if(k==selected||nextBird.Checked&&data[selected+8]!=0&&data[k+8]!=0&&data[k]>data[selected])indices.Add(i);
   }
   indices.Sort((a,b)=>data[order[a]].CompareTo(data[order[b]]));
   var cmd=new System.Text.StringBuilder(kind);
   var chosen=new List<int>();
   foreach(int i in indices){
    int k=order[i];
    uint left=CubeDistance(cube.Seed,data[k+4]);
    if(left<8||left>CubeRange)continue;
    int[] iv=Values(data[k+5]);uint packed=0;
    for(int j=0;j<6;j++)packed|=(uint)iv[powerOrder[j]]<<(j*5);
    cmd.AppendFormat(" {0} {1} {2}",data[k+4],data[k+1],packed);
    if(chosen.Count==0)cmd.AppendFormat(" {0} 0 {2} {1}",identity,internalId[data[k+2]],HideoutMenu?2:1);
    chosen.Add(i);
    if(chosen.Count==512)break;
   }
   birdRows=chosen.ToArray();
   return chosen.Count==0?null:cmd.ToString();
  }
  // Rebase each batch at the last tested seed. The original rollback stays in Lua.
  void ContinueBird(uint last){
   string file=Path.Combine(cube.Directory,"request");
   if((birdSent&&birdLast==last)||File.Exists(file))return;
   var q=(uint[])query.Clone();
   q[4]=last;q[5]=1;q[6]=100000;
   if(q[10]==0)q[10]=3;
   var buffer=new uint[1000000];
   int size=GenerateEncounters(q,q.Length,buffer,100000);
   var rows=new List<int>();
   for(int k=0;k<size*10;k+=10)
    if(buffer[k+8]!=0&&MatchesEvolution(buffer[k+1],birdForm)&&(birdMask==0||EnoughPerfect(Values(buffer[k+5]),birdMask)))rows.Add(k);
   string command=null;
   if(rows.Count>0){
    table.RowCount=0;
    // Keep the original Seed and cumulative advances across local search batches.
    uint elapsed=CubeDistance(query[4],last);
    foreach(int k in rows)buffer[k]=unchecked(buffer[k]+elapsed);
    query[5]=unchecked(elapsed+1);query[6]=q[6];
    first.Maximum=uint.MaxValue;first.Value=query[5];
    data=buffer;order=rows.ToArray();
    table.RowCount=order.Length;table.CurrentCell=table[0,0];
    summary.Text=order.Length.ToString("N0")+UI.T(" 条"," results");
    command=PackBirdRows(order[0],"28");
   }
   if(command==null){
    // No matches in this interval. Advance without pressing A.
    uint end=last;
    for(int i=0;i<100000;i++)end=unchecked(end*214013u+2531011u);
    command=size<0?"9 0 0 0 0":"29 "+end+" 0 0 "+identity+" 0 1 "+internalId[q[12]];
    birdRows=null;
    target.Text=UI.T("正在查找下一批异色","Searching for more shinies");
   }
   File.WriteAllText(file+".tmp",command,System.Text.Encoding.ASCII);
   File.Move(file+".tmp",file);
   birdLast=last;birdSent=true;birdBatch++;
  }
  // PF Colosseum templates 0..4 are starters and distributions. Only
  // the battle templates have an opposing team to verify.
  const uint ReaderLimit=10000000;
  uint CubeRange{get{return Makuhita||HideoutWalk?10000000u:EReaderShadow?ReaderLimit:1000000u;}}
  bool EReaderShadow{get{return Cube&&!Spot&&code=="GC6J"&&CubeCategory==1&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&IsEReader((int)dex[species.SelectedIndex]);}}
  bool DirectionalEncounter{get{return Cube&&!Spot&&Library.ColoRtc(code)&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&IsDirectionalEncounter((int)dex[species.SelectedIndex]);}}
  bool ShadowBattle{get{return DirectionalEncounter||EReaderShadow||(Cube&&!Spot&&Library.ColoRtc(code)&&CubeCategory==1&&species.SelectedIndex>=0&&dex[species.SelectedIndex]==217)||(Cube&&!Spot&&Library.ColoRtc(code)&&CubeCategory==0&&species.SelectedIndex>=0&&species.SelectedIndex<templates.Count&&templates[species.SelectedIndex]>=9);}}
  bool ShuckleChain{get{return ShadowBattle&&Library.ColoRtc(code)&&dex[species.SelectedIndex]==213;}}
  string ChainPrize{get{
   if(!ShadowBattle||!Library.ColoRtc(code)||species.SelectedIndex>=dex.Count)return null;
   switch(dex[species.SelectedIndex]){
    case 226:return "660";
    case 359:return "1,152";
    case 229:return "480";
    case 357:return "1,920";
    case 376:return "1,960";
    case 248:return "5,600";
    default:return null;
   }
  }}
  bool StillQuilava{get{return ShadowBattle&&Library.ColoRtc(code)&&(terrain.SelectedIndex==SnagListIndex||returnStarter==156||returnStarter==-1)&&dex[species.SelectedIndex]==156;}}
  bool HideoutWalk{get{return ShadowBattle&&Library.ColoRtc(code)&&(dex[species.SelectedIndex]==235||dex[species.SelectedIndex]==217);}}
  bool HideoutMenu{get{return StillQuilava||HideoutWalk;}}
  string SnagListSteps(){
   return UI.T("打开菜单，将光标停在第一项「宝可梦」，按 B 关闭菜单。","Open the menu, highlight Pokémon (the first option), then press B to close it. ")+
    (StillQuilava?UI.T("按图站好，先别对话。确认 NPC 不动、Seed 不变，首位放太阳伊布等可过帧的普通宝可梦。点击自动确认后，自动打开暗影宝可梦图鉴快速过帧，按需查看首位状态微调，退出立即按 A。勾选顺延可跳过过近或未命中的目标。","Stand as shown before talking. Keep the NPC still and Seed stable. Lead with Espeon or another non-Shadow Pokémon that advances RNG. Auto confirm opens the Snag List, fine-tunes in Summary as needed and presses A on exit. Enable rollover to skip close or missed targets."):
     HideoutWalk?UI.T("首位放太阳伊布等可过帧的普通宝可梦。按图站好，先别往下走。图鉴过帧后会自动下移并按 A 继续对话。","Lead with Espeon or another non-Shadow Pokémon that advances RNG. Stand as shown. Pilot moves down and presses A after the Snag List."):
     EReaderShadow?UI.T("按图面向对手，首位放太阳伊布等可过帧的普通宝可梦。图鉴过帧后按需查看首位状态微调。无法微调时自动回退到图鉴，按 A 后核对 PID。","Face the trainer and lead with Espeon. Pilot advances in the Snag List, fine-tunes in Summary when possible and checks the PID after pressing A."):
     UI.T("按图站好，首位放太阳伊布等可过帧的普通宝可梦。","Stand as shown and lead with Espeon or another non-Shadow Pokémon that advances RNG."));
  }
  bool SnagListGuide{get{return EReaderShadow||HideoutMenu||ShadowBattle&&Library.ColoRtc(code)&&species.SelectedIndex<dex.Count&&CubeGroup(CubeCategory,(int)dex[species.SelectedIndex])==SnagListIndex;}}
  bool WalkFromMenu{get{return ShadowBattle&&Library.ColoRtc(code)&&species.SelectedIndex<dex.Count&&(dex[species.SelectedIndex]==185||dex[species.SelectedIndex]==237||dex[species.SelectedIndex]==244);}}
  bool Remoraid{get{return ShadowBattle&&Library.ColoRtc(code)&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==223;}}
  bool Yanma{get{return ShadowBattle&&Library.ColoRtc(code)&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==193;}}
  bool Swablu{get{return Cube&&!Spot&&Library.ColoRtc(code)&&CubeCategory==0&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==333;}}
  Image prizeImage,birdImage,croconawImage,croconawReturnImage,bayleefImage,quilavaImage,quilavaReturnImage,quilavaFieldImage,smeargleImage,ursaringImage,yanmaImage,remoraidImage,mantineImage,absolImage,houndoomImage,tropiusImage,metagrossImage,tyranitarImage,shuckleImage,togeticImage,qwilfishImage,medititeImage,dunsparceFieldImage,quagsireImage,flaaffyImage,furretImage,ledianImage,ariadosImage,granbullImage,vibravaImage,raikouImage,misdreavusImage,slugmaImage,skiploomImage,noctowlImage,hitmontopImage,enteiImage,suicuneImage,stantlerImage,aipomImage,sunfloraImage,delibirdImage,heracrossImage,skarmoryImage,miltankImage,forretressImage,murkrowImage,sneaselImage,piloswineImage,gligarImage,togepiImage,mareepImage,scizorImage,sudowoodoImage;
  int returnStarter;
  static int StarterForRoom(string[] lines,int previous){
   // Both rematches share the progress hint. Older scripts only report the room.
   if(lines.Length>0&&lines[0]!=null){
    var header=lines[0].Split();
    if(header.Length>=18&&header[3]=="GC6J"){
     if(header[17]=="1")return -1;
     if(header[17]=="0")return 0;
    }
   }
   // Menu snapshots can omit the field room. Never infer story progress from a missing sample.
   foreach(string line in lines){
    int room;
    if(line!=null&&line.StartsWith("location ",StringComparison.Ordinal)&&int.TryParse(line.Substring(9),out room)&&room>0&&room<900)
     return room==132?156:room==69?159:0;
   }
   return previous;
  }
  Image BattleGuideImage{
   get{
    if(!ShadowBattle||!Library.ColoRtc(code)||species.SelectedIndex>=dex.Count)return null;
    switch(dex[species.SelectedIndex]){
     case 235:return smeargleImage;
     case 217:return ursaringImage;
     case 159:return (returnStarter==159||returnStarter==-1)&&croconawReturnImage!=null?croconawReturnImage:croconawImage;
     case 153:return bayleefImage;
     case 156:return StillQuilava?quilavaFieldImage:returnStarter==156&&quilavaReturnImage!=null?quilavaReturnImage:quilavaImage;
     case 193:return yanmaImage;
     case 223:return remoraidImage;
     case 176:return togeticImage;
     case 213:return shuckleImage;
     case 226:return mantineImage;
     case 359:return absolImage;
     case 229:return houndoomImage;
     case 357:return tropiusImage;
     case 376:return metagrossImage;
     case 248:return tyranitarImage;
     case 244:return enteiImage;
     case 245:return suicuneImage;
     case 234:return stantlerImage;
     case 205:return forretressImage;
     case 198:return murkrowImage;
     case 192:return sunfloraImage;
     case 225:return delibirdImage;
     case 190:return aipomImage;
     case 214:return heracrossImage;
     case 241:return miltankImage;
     case 227:return skarmoryImage;
     case 215:return sneaselImage;
     case 221:return piloswineImage;
     case 207:return gligarImage;
     case 175:return togepiImage;
     case 179:return mareepImage;
     case 212:return scizorImage;
     case 237:return hitmontopImage;
     case 185:return sudowoodoImage;
     case 162:return furretImage;
     case 243:return raikouImage;
     case 329:return vibravaImage;
     case 210:return granbullImage;
     case 168:return ariadosImage;
     case 166:return ledianImage;
     case 200:return misdreavusImage;
     case 218:return slugmaImage;
     case 180:return flaaffyImage;
     case 188:return skiploomImage;
     case 195:return quagsireImage;
     case 164:return noctowlImage;
     case 211:return qwilfishImage;
     case 206:return dunsparceFieldImage;
     case 307:return medititeImage;
     default:return null;
    }
   }
  }
  static Image LoadCubeGuide(string name){
   string file=Resource(@"assets\guides\GC6J\"+name+".png");
   if(!GuideImages.Exists(file))return null;
   using(var image=GuideImages.Load(file))return new Bitmap(image);
  }
  bool Makuhita{get{return Cube&&!Spot&&Library.ColoRtc(code)&&CubeCategory==1&&species.SelectedIndex>=0&&species.SelectedIndex<dex.Count&&dex[species.SelectedIndex]==296;}}
  bool CubeSearch,cubeScanning,stopCubeScan;
  // Colosseum GCI layout, see PKHeX SAV3Colosseum and ColoCrypto.
  // Work on a private copy and validate both checksums before trusting ID32.
  static uint CardWord(byte[] b,int n){
   return ((uint)b[n]<<24)|((uint)b[n+1]<<16)|((uint)b[n+2]<<8)|b[n+3];
  }
  internal static uint? CardTrainer(byte[] b,string game){
   const int size=0x1e000;
   if(b.Length!=0x60040||System.Text.Encoding.ASCII.GetString(b,0,6)!=game+"01"||
      System.Text.Encoding.ASCII.GetString(b,8,17)!="pokemon_colosseum")return null;
   int latest=-1,at=0;
   for(int i=0;i<3;i++){
    int pos=0x6040+i*size,serial=unchecked((int)CardWord(b,pos+4));
    if(serial>latest){latest=serial;at=pos;}
   }
   if(latest<0)return null;
   uint sum=0;
   for(int i=0;i<32;i+=4)sum=unchecked(sum+CardWord(b,at+i));
   if(sum!=0)return null;
   var slot=new byte[size];Array.Copy(b,at,slot,0,size);
   Array.Clear(slot,12,4);
   using(var sha=System.Security.Cryptography.SHA1.Create()){
    byte[] block=new byte[20];
    for(int i=0;i<20;i++)block[i]=(byte)(255-slot[size-20+i]);
    for(int i=24;i<size-40;i+=20){
     byte[] next=sha.ComputeHash(b,at+i,20);
     for(int j=0;j<20;j++)slot[i+j]^=block[j];
     block=next;
    }
    byte[] hash=sha.ComputeHash(slot,0,size-40);
    for(int i=0;i<20;i++)if(hash[i]!=slot[size-20+i])return null;
   }
   return CardWord(slot,0xa4);
  }
  uint? cardId;
  bool cubePartyPresent;
  bool LiveCubeTrainer{get{return cube.Ready&&(cube.Id!=0||(cubePartyPresent&&cardId==0));}}
  uint? CubeTrainer{get{return LiveCubeTrainer?(uint?)cube.Id:cardId;}}
  DateTime cardCheck,cardStamp;
  string cardPath;
  void ReadCubeCard(){
   if(!code.StartsWith("GC6")||String.IsNullOrEmpty(cube.UserFolder)||DateTime.UtcNow<cardCheck)return;
   cardCheck=DateTime.UtcNow.AddSeconds(2);
   try{
    string folder=Path.Combine(cube.UserFolder,"GC",code=="GC6J"?"JAP":code=="GC6E"?"USA":"EUR","Card A");
    var files=Directory.GetFiles(folder,"*-"+code+"-pokemon_colosseum.gci");
    if(files.Length==1){
     var file=new FileInfo(files[0]);
     if(file.FullName==cardPath&&file.LastWriteTimeUtc==cardStamp)return;
     if(file.Length==0x60040){
      cardId=CardTrainer(File.ReadAllBytes(file.FullName),code);
      cardPath=file.FullName;cardStamp=file.LastWriteTimeUtc;return;
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   cardPath=null;cardId=null;
  }
  // The title screen contains a temporary trainer. Only the ID tool needs it.
  void UpdateCubeTrainer(uint raw,string[] lines){
   if(code.StartsWith("GC6")){
    bool present=false;
    for(int i=2;i<8;i++)if(lines[i]!="-"&&lines[i].Length>0){present=true;break;}
    cubePartyPresent=present;
    if(!present)raw=0;
   }
   cube.Id=raw;
   CheckCubeTrainer(raw!=0?(uint?)raw:cardId);
  }
  void CheckCubeTrainer(uint? raw){
   if(!raw.HasValue||IsChannel)return;
   for(int i=0;i<2;i++){
    var saved=previousWild[i];
    if(saved!=null&&saved.trainer!=raw)previousWild[i]=null;
   }
   if(Working||identity==raw||!identity.HasValue)return;
   if(cubeScanning){stopCubeScan=true;return;}
   if(order!=null){
    ClearResults();
    summary.Text=UI.T("TID/SID 已变更，请重新检索或生成","TID/SID changed. Search or generate again.");
   }
  }
  // Split the largest IV dimension until every native search fits the result buffer.
  async System.Threading.Tasks.Task SearchCubeRows(uint[] q){
   var pending=new Stack<uint[]>();pending.Push((uint[])q.Clone());
   var result=new List<uint>();
   var buffer=new uint[1000000];
   long total=1,done=0;
   for(int i=0;i<6;i++)total*=q[20+i]-q[14+i]+1;
   int mask=IVRequirement(perfect),form=EvolutionFilter;
   bool nonShiny=shiny.SelectedIndex==4,limited=false;
   var disabled=new List<Control>();
   cubeScanning=true;stopCubeScan=false;
   foreach(Control c in Controls)if(c.Enabled&&c!=generate&&!(c is Label)&&c!=table){disabled.Add(c);c.Enabled=false;}
   generate.Text=UI.T("停止","Stop");run.Enabled=false;status.Text="";
   summary.Text=UI.T("正在检索","Searching");
   try{
    while(pending.Count>0&&!stopCubeScan&&!limited){
     var part=pending.Pop();
     long combos=1;int axis=0;
     for(int i=0;i<6;i++){
      combos*=part[20+i]-part[14+i]+1;
      if(part[20+i]-part[14+i]>part[20+axis]-part[14+axis])axis=i;
     }
     if(combos>16384){
      uint mid=(part[14+axis]+part[20+axis])/2;
      var high=(uint[])part.Clone();high[14+axis]=mid+1;part[20+axis]=mid;
      pending.Push(high);pending.Push(part);continue;
     }
     int size=await System.Threading.Tasks.Task.Run(()=>GenerateEncounters(part,part.Length,buffer,100000));
     if(IsDisposed)return;
     if(!IsChannel&&CubeTrainer!=q[7]){
      ClearResults();summary.Text=UI.T("请读取 TID/SID 后重新检索","Read TID/SID and search again.");return;
     }
     if(size<0){summary.Text=UI.T("检索失败","Search failed");return;}
     for(int k=0;k<size*10;k+=10){
      if(!MatchesEvolution(buffer[k+1],form)||nonShiny&&buffer[k+8]!=0||mask!=0&&!EnoughPerfect(Values(buffer[k+5]),mask))continue;
      for(int i=0;i<10;i++)result.Add(buffer[k+i]);
      if(result.Count==1000000){limited=true;break;}
     }
     done+=combos;
     summary.Text=String.Format("{0:P2}     {1:N0}",(double)done/total,result.Count/10)+UI.T(" 条"," results");
    }
    data=result.ToArray();order=new int[data.Length/10];
    for(int i=0;i<order.Length;i++)order[i]=10*i;
    table.RowCount=order.Length;
    summary.Text=(limited?UI.T("仅显示前 ","First "):stopCubeScan?UI.T("已停止  ","Stopped  "):"")+order.Length.ToString("N0")+UI.T(" 条"," results");
   }finally{
    cubeScanning=false;
    if(!IsDisposed){
     foreach(Control c in disabled)c.Enabled=true;
     generate.Text=UI.T("检索","Search");SelectTarget();
    }
   }
  }
  Action<bool> changeCubeMode;
  readonly Button cubeFill=new Button();
  readonly Label cubeIds=new Label{TextAlign=ContentAlignment.MiddleLeft};
  static uint CubeDistance(uint current,uint goal){
   unchecked{
    uint distance=0,mul=214013,add=2531011;
    for(int i=0;i<32;i++){
     if(((current^goal)&(1u<<i))!=0){
      current=current*mul+add;distance|=1u<<i;
     }
     add*=mul+1;mul*=mul;
    }
    return distance;
   }
  }
  bool cubePreview;
  void UseCubeSeed(){
   int j=Selected;
   if(!CubeSearch||j<0||Working||!Enabled||!IsChannel&&CubeTrainer!=identity)return;
   uint chosen=data[j+4];
   changeCubeMode(false);
   if(IsChannel){seed.Text=chosen.ToString("X8");first.Value=0;count.Value=1;Generate();return;}
   uint distance=CubeDistance(cube.Seed,chosen);
   bool reachable=cube.Ready&&distance<=CubeRange&&distance>=offset.Value;
   seed.Text=(reachable?cube.Seed:chosen).ToString("X8");first.Value=reachable?distance:0;count.Value=1;
   Generate();
   cubePreview=!reachable;
   if(cubePreview){
    status.Text=code=="GC6J"?UI.T("当前 Seed 无法直接到达，请选择初始 Seed。","Out of range. Use GameCube RTC."):
     UI.T("当前 Seed 无法直接到达该目标。","Target out of range from current Seed.");
    RefreshCube();
   }
  }
  bool restartingCube,rtcChecked;
  uint? rtcGoal,rtcActual;
  int cubePhase;
  string rtcWarning;
  void CheckCubeClock(){
   if(rtcChecked||code!="GC6J"||Spot)return;
   string file=Path.Combine(cube.Directory,"rtc.txt");
   if(!File.Exists(file))return;
   string[] pair=File.ReadAllText(file).Trim().Split();
   uint expected,actual;
   var hex=System.Globalization.NumberStyles.HexNumber;
   if(pair.Length!=2||pair[0].Length!=8||pair[1].Length!=8||
      !uint.TryParse(pair[0],hex,null,out expected)||!uint.TryParse(pair[1],hex,null,out actual))return;
   rtcChecked=true;rtcActual=actual;
   if(expected==actual){
    if(rtcGoal.HasValue)status.Text=UI.T("初始 Seed 已核对，请从记忆卡继续游戏","Initial Seed verified. Continue from the memory card.");
    return;
   }
   Library.MissedOrigins.Add(expected);
   rtcWarning=String.Format(UI.T("初始 Seed 不符  {0:X8} → {1:X8}\n右键目标行，重新选择初始 Seed","Initial Seed mismatch  {0:X8} → {1:X8}\nRight-click the row to retry."),expected,actual);
   status.Text=rtcWarning;
  }
  bool ReadPlannedCube(){
   int j=Selected;
   if(!rtcGoal.HasValue||j<0||data[j+4]!=rtcGoal.Value)return false;
   if(!rtcChecked||rtcWarning!=null)return true;
   uint distance=CubeDistance(cube.Seed,rtcGoal.Value);
   if(distance>10000000||distance<offset.Value){
    status.Text=UI.T("目标超出范围，请右键重新选择初始 Seed","Out of range. Right-click to select another initial Seed.");
    return true;
   }
   seed.Text=cube.Seed.ToString("X8");first.Value=distance;count.Value=1;
   Generate();return true;
  }
  async void RestartCube(){
   int j=Selected;
   if(j<0||Working||cubeScanning||restartingCube||pilot.Home==null||CubeSearch&&(CubeTrainer!=identity))return;
   string selected=data[j+4].ToString("X8");
   restartingCube=true;
   try{
    run.Enabled=false;
    if(!await pilot.Home.ChooseColoClock(this,cube,selected,Makuhita?85000:105365))return;
    Enabled=true;
    // Keep the chosen encounter while Dolphin boots without a trainer ID.
    var row=new uint[10];Array.Copy(data,j,row,0,10);
    var parameters=(uint[])query.Clone();
    var trainer=identity;
    if(CubeSearch)changeCubeMode(false);
    ClearResults();
    seed.Text=cube.RtcOrigin.ToString("X8");first.Value=cube.RtcCalls;count.Value=1;
    parameters[4]=cube.RtcOrigin;parameters[5]=row[0]=(uint)cube.RtcCalls;parameters[6]=1;
    query=parameters;identity=trainer;data=row;order=new[]{0};
    table.RowCount=1;SelectTarget();
    cubePhase=0;rtcChecked=false;rtcActual=null;rtcGoal=row[4];rtcWarning=null;
    cubeTime=DateTime.MinValue;
    cubePreview=false;
    cubeParty.UpdateTeam(PartyReader.Empty());
    status.Text=UI.T("正在核对初始 Seed","Verifying initial Seed");
   }catch(Exception error){status.Text=error.Message;}
   finally{
    restartingCube=false;
    if(!IsDisposed){Enabled=true;RefreshCube();}
   }
  }
  void SetupCube(){
   ReadCubeCard();
   if(!Spot){
    var forward=new ModeButton();
    var back=new ModeButton();
    cubeFill.Text=UI.T("带入生成器","Use in generator");
    var generatorInputs=new List<Control>{seed,first,count,read};
    int shift=code.StartsWith("GC6")?54:24;
    int labelTop=seed.Top-25;
    foreach(Control item in Controls){
     if(item is Label&&item.Top==labelTop&&item.Left<read.Left)generatorInputs.Add(item);
     if(item.Top>=135&&item!=table)item.Top-=shift;
    }
    table.Top-=shift;table.Height+=shift;
    summary.AutoEllipsis=true;
    feebas.SetBounds(16,70,342,33);
    Put(this,cubeIds,16,seed.Top-23,539,54);
    ModeBar(forward,back,cubeFill);
    ButtonAt(this,lookup,UI.T("遇敌查询","Encounters"),231,5,124,Lookup);
    changeCubeMode=search=>{
     if(Working||!Enabled)return;
     RememberMode(CubeSearch);
     ClearResults();
     CubeSearch=search;
     PaintModeBar(forward,back,cubeFill,search);
     cubeIds.Visible=cubeFill.Visible=search;
     foreach(Control input in generatorInputs)input.Visible=!search;
     generate.Text=search?UI.T("检索","Search"):UI.T("生成","Generate");
     table.Columns["evolution"].DisplayIndex=16;
     table.Columns[0].Visible=!search;
     table.Columns[15].DisplayIndex=search?0:15;
     table.Columns[10].DisplayIndex=search?2:10;
     table.Columns["evolution"].DisplayIndex=table.Columns[1].DisplayIndex+1;
     RestoreMode(search,15);
     SelectTarget();
     if(cubeParty!=null)LayoutSteps();
    };
    forward.Click+=(o,e)=>{if(CubeSearch)changeCubeMode(false);};
    back.Click+=(o,e)=>{if(!CubeSearch)changeCubeMode(true);};
    cubeFill.Click+=(o,e)=>UseCubeSeed();
    PaintModeBar(forward,back,cubeFill,false);
    cubeIds.Visible=cubeFill.Visible=false;
   }
   if(Library.ColoRtc(code)&&!Spot){
    Put(Steps,nextBird,16,327,273,28);nextBird.Visible=false;
    statusTip.SetToolTip(nextBird,UI.T("按当前条件持续查找异色，直到命中或停止。取消勾选只尝试选中目标。","Keep searching for matching shinies until a hit or stop. Uncheck for the selected target only."));
    bool autoShiny=false,autoRange=false;
    species.SelectedIndexChanged+=(o,e)=>{
     if(autoShiny){
      if(shiny.SelectedIndex==3)shiny.SelectedIndex=0;
      autoShiny=false;
     }
     if(autoRange&&count.Value==2000000)count.Value=1000000;
     autoRange=false;
     count.Maximum=Makuhita||ShadowBattle?CubeRange:1000000u;
     if((HideoutMenu||DirectionalEncounter||EReaderShadow||(SnagListGuide&&(dex[species.SelectedIndex]==192||dex[species.SelectedIndex]==225)))&&!CubeSearch&&shiny.SelectedIndex==0&&count.Value==1000000){
      autoShiny=true;
      shiny.SelectedIndex=3;
     }
     if((EReaderShadow||HideoutWalk&&dex[species.SelectedIndex]==217)&&count.Value==1000000){
      count.Value=2000000;autoRange=true;
     }
     LayoutSteps();
    };
   }
   if(code=="GC6J"&&!Spot){
    var menu=new ContextMenuStrip{Font=Font};
    menu.Items.Add(UI.T("选择初始 Seed","Initial Seed"),null,(o,e)=>RestartCube());
    table.CellMouseDown+=(o,e)=>{
     if(e.Button==MouseButtons.Right&&e.RowIndex>=0&&e.ColumnIndex>=0&&!Working&&!cubeScanning)
      table.CurrentCell=table[e.ColumnIndex,e.RowIndex];
    };
    menu.Opening+=(o,e)=>{
     var pos=table.PointToClient(Cursor.Position);
     menu.Items[0].Enabled=!IsChannel&&!Working&&!cubeScanning&&!restartingCube&&Selected>=0&&table.HitTest(pos.X,pos.Y).RowIndex>=0&&
      (!CubeSearch||CubeTrainer==identity);
    };
    table.ContextMenuStrip=menu;
    Disposed+=(o,e)=>menu.Dispose();
   }
   if(Library.ColoRtc(code)&&!Spot){
    prizeImage=LoadCubeGuide("makuhita");birdImage=LoadCubeGuide("swablu");
    croconawImage=LoadCubeGuide("croconaw");croconawReturnImage=LoadCubeGuide("croconaw-return");bayleefImage=LoadCubeGuide("bayleef");quilavaImage=LoadCubeGuide("quilava");quilavaFieldImage=LoadCubeGuide("quilava-field");quilavaReturnImage=LoadCubeGuide("quilava-return");
    smeargleImage=LoadCubeGuide("smeargle");ursaringImage=LoadCubeGuide("ursaring");yanmaImage=LoadCubeGuide("yanma");remoraidImage=LoadCubeGuide("remoraid");mantineImage=LoadCubeGuide("mantine");
    absolImage=LoadCubeGuide("absol");houndoomImage=LoadCubeGuide("houndoom");tropiusImage=LoadCubeGuide("tropius");
    metagrossImage=LoadCubeGuide("metagross");tyranitarImage=LoadCubeGuide("tyranitar");
    togeticImage=LoadCubeGuide("togetic");shuckleImage=LoadCubeGuide("shuckle");qwilfishImage=LoadCubeGuide("qwilfish");medititeImage=LoadCubeGuide("meditite");
    furretImage=LoadCubeGuide("furret");
    raikouImage=LoadCubeGuide("raikou");
    vibravaImage=LoadCubeGuide("vibrava");
    granbullImage=LoadCubeGuide("granbull");
    ariadosImage=LoadCubeGuide("ariados");
    ledianImage=LoadCubeGuide("ledian");
    misdreavusImage=LoadCubeGuide("misdreavus");
    slugmaImage=LoadCubeGuide("slugma");
    flaaffyImage=LoadCubeGuide("flaaffy");
    skiploomImage=LoadCubeGuide("skiploom");
    quagsireImage=LoadCubeGuide("quagsire");noctowlImage=LoadCubeGuide("noctowl");
    scent.Disposed+=(o,e)=>{foreach(var image in new[]{croconawImage,croconawReturnImage,bayleefImage,quilavaImage,quilavaReturnImage,quilavaFieldImage,smeargleImage,ursaringImage,yanmaImage,remoraidImage,mantineImage,absolImage,houndoomImage,tropiusImage,metagrossImage,tyranitarImage,shuckleImage,togeticImage,qwilfishImage,medititeImage,dunsparceFieldImage,quagsireImage,flaaffyImage,furretImage,ledianImage,ariadosImage,granbullImage,vibravaImage,raikouImage,misdreavusImage,slugmaImage,skiploomImage,noctowlImage,hitmontopImage,enteiImage,suicuneImage,stantlerImage,aipomImage,sunfloraImage,delibirdImage,heracrossImage,skarmoryImage,miltankImage,forretressImage,murkrowImage,sneaselImage,piloswineImage,gligarImage,togepiImage,mareepImage,scizorImage,sudowoodoImage})if(image!=null)image.Dispose();};
    scent.Disposed+=(o,e)=>{if(prizeImage!=null)prizeImage.Dispose();if(birdImage!=null)birdImage.Dispose();};
    enteiImage=LoadCubeGuide("entei");
    suicuneImage=LoadCubeGuide("suicune");
    forretressImage=LoadCubeGuide("forretress");
    murkrowImage=LoadCubeGuide("murkrow");
    sunfloraImage=LoadCubeGuide("sunflora");
    delibirdImage=LoadCubeGuide("delibird");
    heracrossImage=LoadCubeGuide("heracross");
    skarmoryImage=LoadCubeGuide("skarmory");
    miltankImage=LoadCubeGuide("miltank");
    aipomImage=LoadCubeGuide("aipom");
    sneaselImage=LoadCubeGuide("sneasel");
    stantlerImage=LoadCubeGuide("stantler");
    piloswineImage=LoadCubeGuide("piloswine");
    gligarImage=LoadCubeGuide("gligar");
    togepiImage=LoadCubeGuide("togepi");
    mareepImage=LoadCubeGuide("mareep");
    scizorImage=LoadCubeGuide("scizor");
    hitmontopImage=LoadCubeGuide("hitmontop");
    sudowoodoImage=LoadCubeGuide("sudowoodo");
    dunsparceFieldImage=LoadCubeGuide("dunsparce-field");
    scent.Visible=false;Put(Steps,scent,16,120,132,99);
    guide.Click+=(o,e)=>{
     if(!Swablu||CubeSearch)return;
     using(var before=LoadCubeGuide("swablu-before"))
     using(var help=new Form{Text=names[332],Font=Font,Icon=Icon,ClientSize=new Size(710,445),StartPosition=FormStartPosition.CenterParent,BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
      var intro=new Label{Text=UI.T("从记忆卡继续游戏，前往 Pyrite Cave。须在首次触发这场战斗前操作。","Continue from the memory card. Reach Hunter Zalo in Pyrite Cave before the first battle.")};
      intro.SetBounds(16,12,678,48);help.Controls.Add(intro);
      for(int k=0;k<2;k++){
       var pic=new WaitingImage{Image=k==0?before:birdImage};
       pic.SetBounds(16+346*k,62,332,266);help.Controls.Add(pic);
       var step=new Label{Text=k==0?UI.T("1. 在楼梯口面向训练家，先建即时存档，再按一次 A。","1. Face the trainer at the stairs. Save a state, then press A once."):
        UI.T("2. 等到「出世しよ～！」，不要再按 A。读取当前 Seed，重新生成目标。","2. Wait at 「出世しよ～！」. Do not press A again. Read the current Seed and generate new targets.")};
       step.SetBounds(16+346*k,338,332,100);help.Controls.Add(step);
      }
      help.ShowDialog(Steps);
     }
    };
   }
   if(Spot)ButtonAt(this,lookup,UI.T("遇敌查询","Encounters"),555,28,127,Lookup);
   direction.Enabled=false;direction.SelectedIndex=0;
   game.Click+=(o,e)=>{cubeParty.Visible=!cubeParty.Visible;LayoutSteps();};
   cubeParty=new TeamPanel(code){Dock=DockStyle.Bottom};
   cubeParty.VisibleChanged+=(s,e)=>{if(Steps.Visible&&!Steps.Disposing)LayoutSteps();};
   cubeParty.encounterActions=EncounterActions;
   cubeParty.ClosePanel=()=>{cubeParty.Hide();LayoutSteps();};Steps.Controls.Add(cubeParty);
   var timer=new Timer{Interval=120};timer.Tick+=(o,e)=>PollCube();
   Disposed+=(o,e)=>timer.Dispose();timer.Start();
  }
  void RefreshCube(){
   if(cubeScanning||restartingCube)return;
   lookup.Enabled=!Working;
   nextBird.Visible =ShadowBattle&&!CubeSearch;
   nextBird.Enabled =ShadowBattle&&!Working&&Selected>=0&&data[Selected+8]!=0;
   offsetLabel.Visible=offset.Visible=!ShadowBattle||CubeSearch;
   offset.Enabled=!Working&&!ShadowBattle;

   if(cubeParty==null)return;
   game.Text=cubeParty.Visible?UI.T("收起面板","Hide panel"):UI.T("显示面板","Show panel");
   readSpot.Enabled=read.Enabled=cube.Ready&&!Working;
   run.Text=Working?UI.T("停止并回退","Stop and restore"):UI.T("自动确认","Auto confirm");
   bool initial=!Spot&&Selected>=0&&query[2]==0&&(data[Selected+2]==133||data[Selected+2]==196||data[Selected+2]==197);
   bool missed=(!rtcChecked||rtcWarning!=null)&&rtcGoal.HasValue&&Selected>=0&&data[Selected+4]==rtcGoal.Value;
   run.Enabled=Working||!missed&&!cubePreview&&cube.Ready&&Selected>=0&&(initial||identity==cube.Id&&LiveCubeTrainer);
   var trainer=CubeTrainer;
   live.Text=!cube.Ready?UI.T("等待 Dolphin 脚本","Waiting for Dolphin Lua"):
    (trainer.HasValue?String.Format("TID {0:D5}    SID {1:D5}",trainer.Value&65535,trainer.Value>>16)+
      (!LiveCubeTrainer?UI.T("  记忆卡","  Memory card"):""):"TID —    SID —")+
     "\nSeed  "+cube.Seed.ToString("X8")+"    "+UI.T("模拟帧 ","Frame ")+cube.Frame;
   if(Makuhita&&!CubeSearch&&cube.Ready&&rtcActual.HasValue&&rtcWarning==null){
    uint elapsed=CubeDistance(rtcActual.Value,cube.Seed);
    if(elapsed<=10000000){
     live.Text+="\nRNG "+elapsed.ToString("N0");
     if(Selected>=0&&rtcGoal.HasValue&&data[Selected+4]==rtcGoal.Value){
      long left=(long)cube.RtcCalls-elapsed;
      live.Text+=(left<0?UI.T("  已过 ","  Past "):UI.T("  剩余 ","  Left "))+Math.Abs(left).ToString("N0");
      if(!Working&&left<offset.Value){
       run.Enabled=false;
       if((cubePhase==0||cubePhase==-4)&&cube.Id==identity)
        status.Text=UI.T("已错过确认时机，右键目标行重新选择初始 Seed","Too late. Right-click the row for another initial Seed.");
      }
     }
    }
   }
   if(CubeSearch){
    cubeFill.Enabled=Selected>=0&&(IsChannel||identity==CubeTrainer);
    cubeIds.Text=IsChannel?"TID  40122":trainer.HasValue?String.Format("TID  {0:D5}          SID  {1:D5}",trainer.Value&65535,trainer.Value>>16)+
     (LiveCubeTrainer?"":UI.T("     记忆卡","     Memory card")):
     UI.T("未读取到 TID/SID，请从记忆卡继续游戏","TID/SID unavailable. Continue from the memory card.");
    read.Enabled=false;
    run.Enabled=cubeFill.Enabled&&Enabled;
    run.Text=UI.T("带入生成器","Use in Generator");
    if(Selected>=0)target.Text=names[data[Selected+2]-1]+"    PID "+data[Selected+1].ToString("X8")+"\nSeed  "+data[Selected+4].ToString("X8");
    guide.Text=!IsChannel&&code=="GC6J"?UI.T("右键选择初始 Seed\n双击结果带入生成器","Right-click for Initial Seed.\nDouble-click to use the Seed."):
     UI.T("按个体值范围检索 Seed\n双击结果带入生成器","Search by IV range.\nDouble-click to use the Seed.");
    return;
   }
   if(IsChannel){
    run.Enabled=read.Enabled=false;
    live.Text="TID  40122";guide.Text="Pokémon Channel";
    return;
   }
   direction.SelectedIndex=DirectionalEncounter?(dex[species.SelectedIndex]==227?4:(dex[species.SelectedIndex]==190||dex[species.SelectedIndex]==205)?3:(dex[species.SelectedIndex]==214||dex[species.SelectedIndex]==215||dex[species.SelectedIndex]==241)?1:2):Remoraid||WalkFromMenu?1:0;
   guide.Cursor=Swablu?Cursors.Hand:Cursors.Default;
   bool firstBattle=SnagListGuide&&(dex[species.SelectedIndex]==237||dex[species.SelectedIndex]==244||dex[species.SelectedIndex]==245);
   if(SnagListGuide){
    string position=HideoutWalk?UI.T("按图站好，别下移","Do not move down."):
     StillQuilava?UI.T("等 NPC 停下再开始","Wait for a still NPC."):
     EReaderShadow?UI.T("按图面向对手","Face the trainer."):
     firstBattle?UI.T("初战前按图站好","Before battle 1"):UI.T("按图站好","Stand as shown.");
    guide.Text=position+"\n"+UI.T("光标放首项「宝可梦」\n按 B 关闭菜单","Highlight Pokémon\n(first), then close\nthe menu.")+
     (UI.T("\n首位放太阳伊布等\n可过帧的普通宝可梦","\nLead with Espeon."));
    return;
   }
   guide.Text=ShadowBattle&&code=="GC6J"&&dex[species.SelectedIndex]==176?UI.T("停在最后一句\nボクと バトルだ！\n不要再按 A\n点击自动确认","Wait at the line\nボクと バトルだ！\nDo not press A.\nAuto confirm."):ShuckleChain?UI.T("停在胜利提示页\n不要再按 A\n点击自动确认","Wait at the victory\nmessage. Click\nAuto confirm."):ChainPrize!=null?UI.T("停在 "+ChainPrize+" 奖金页\n不要再按 A\n点击自动确认","Wait at the "+ChainPrize+"\nprize message.\nAuto confirm."):Remoraid?UI.T("先开门，面朝上\n站到轻按一次 ↑\n就能进屋的位置\n由脚本按 ↑","Open the door.\nStand one tap ↑\nfrom entering.\nPilot presses ↑."):Yanma?UI.T("停在桥头对话\n不要再按 A\n点击自动确认","Wait at the bridge.\nDo not press A.\nAuto confirm."):BattleGuideImage!=null?UI.T("停在图示对话\n不要再按 A\n点击自动确认","Wait here.\nDo not press A.\nAuto confirm."):Swablu?UI.T("停在图示对话\n不要再按 A\n点击查看步骤","Wait here.\nDo not press A.\nClick for steps."):ShadowBattle?UI.T("试用：停在战斗前最后一句对话。\n不要按 A，点击自动确认。","Trial: wait at the last pre-battle line.\nClick Auto confirm instead of A."):Makuhita?UI.T("停在 520 奖金页\n点击自动确认\n自动过帧并核对","Wait at the 520\nprize message.\nAuto confirm."):Spot?UI.T("按投食帧手动投食\n停在遇敌前，点击自动确认","Set the food manually.\nConfirm at the encounter."):initial?UI.T("停在名字确认前\n然后点击自动确认","Wait before confirming the name.\nClick Auto confirm."):
    CubeCategory==1?UI.T("停在触发战斗的对话前\n然后点击自动确认","Wait before triggering battle.\nClick Auto confirm."):
    UI.T("停在领取或遇敌前\n然后点击自动确认","Wait at the last prompt.\nClick Auto confirm.");
  }
  void PollCube(){
   if(restartingCube)return;
   try{
    if(cube.Child.HasExited){Working=false;Close();return;}
    if(!Visible)return;
    CheckCubeClock();
    var previous=CubeTrainer;ReadCubeCard();
    if(previous!=CubeTrainer){CheckCubeTrainer(CubeTrainer);RefreshCube();}
    var h=Library.DolphinWindow(cube.Child,code);
    group.Update(h,this,Steps,pilot.linked.Checked);
    var path=Path.Combine(cube.Directory,"frame");
    if(!File.Exists(path)){cube.Ready=false;CheckCubeTrainer(CubeTrainer);cubeParty.UpdateTeam(PartyReader.Empty());RefreshGame();return;}
    var stamp=File.GetLastWriteTimeUtc(path);
    if(stamp==cubeTime)return;
    var lines=File.ReadAllLines(path);
    if(!PartyReader.CubeFrame(lines))return;
    var header=lines[0].Split();
    if(header.Length<6||header[3]!=code)return;
    uint seed=Convert.ToUInt32(header[0],16),id=uint.Parse(lines[1]),frame=uint.Parse(header[1]);
    int phase=cubePhase=int.Parse(header[4]);
    if(phase==3)phase=8;
    uint left=uint.Parse(header[5]);
    cube.Seed=seed;cube.Frame=frame;UpdateCubeTrainer(id,lines);cube.Ready=true;cubeTime=stamp;
    if(Library.ColoRtc(code)&&!Working){
     int second=StarterForRoom(lines,returnStarter);
     if(second!=returnStarter){
      returnStarter=second;
      if(ShadowBattle&&(dex[species.SelectedIndex]==156||dex[species.SelectedIndex]==159)){LayoutSteps();RefreshCube();}
     }
    }
    cubeParty.UpdateTeam(lines);
    if(Working&&ShadowBattle&&birdRolling&&header.Length>=13){
     if(phase==13){
      status.Text=UI.T("正在查找下一批异色","Searching for more shinies");
      ContinueBird(uint.Parse(header[12]));return;
     }
     if(phase==8||phase==10)birdSent=false;
    }
    int candidate=0;
    if(Working&&ShadowBattle&&birdRows!=null&&header.Length>=13){
     candidate=int.Parse(header[11]);
     if(candidate>0&&candidate<=birdRows.Length){
      int row=birdRows[candidate-1],k=order[row];
      if(data[k+4]==uint.Parse(header[12])&&(Selected!=k||birdBatch>1)){
       if(Selected!=k)table.CurrentCell=table[0,row];
       target.Text=names[data[k+2]-1]+"    "+natures[data[k+1]%25]+"\nPID  "+data[k+1].ToString("X8")+"\n"+UI.T("目标帧 ","Frame ")+data[k];
      }
     }
    }
    Report(new long[]{frame,0,seed,0,id,phase,0,left},null);
    if(Working&&ShadowBattle&&candidate>0&&birdRows!=null&&phase==8)
     status.Text=String.Format(UI.T("第 {3} 批  {0}/{1}    剩余帧数 {2:N0}","Batch {3}  {0}/{1}    Left {2:N0}"),candidate,birdRows.Length,left,birdBatch);
    if(Working&&(Yanma||Remoraid||ShuckleChain||ChainPrize!=null||SnagListGuide)&&phase==10)status.Text=UI.T("正在自动对话，等待核对 PID","Advancing dialogue to check PID");
    if(Working&&birdRows!=null&&HideoutMenu&&header.Length>=17&&(phase==8||phase==10)){
     string step=header[16];
     string action=step=="1"?UI.T("正在打开暗影宝可梦图鉴","Opening Snag List"):step=="2"?UI.T("图鉴快速过帧","Advancing in Snag List"):step=="3"?UI.T("查看首位状态微调","Fine-tuning in summary"):step=="4"?UI.T("正在退出菜单","Closing menus"):null;
     if(action!=null)status.Text=action+"\n"+String.Format(UI.T("第 {0} 批  {1}/{2}    剩余帧数 {3:N0}","Batch {0}  {1}/{2}    Left {3:N0}"),birdBatch,candidate,birdRows.Length,left);
    }
    if(Working&&Makuhita&&header.Length>=11){
     int retries=int.Parse(header[10]);
     if(retries>=0)status.Text+="  "+UI.T("临近存档","Checkpoint")+(retries>0?UI.T("  重试 ","  Retry ")+retries:"");
    }
   }catch(IOException){}catch(FormatException){}catch(OverflowException){}
   catch(InvalidOperationException){Working=false;Close();}
  }
 }
}
