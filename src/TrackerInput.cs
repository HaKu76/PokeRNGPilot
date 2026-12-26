using System;
using System.IO;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Drawing;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public partial class Pilot {
 internal sealed partial class TeamPanel {
  uint? ndsSampleFrame,previousSample;
  int ndsSamplePid;
  ulong ndsCursor;
  ushort[] inputHistory;
  int inputCount;
  void ReadGbaHistory(string header,string line){
   inputCount=0;
   if(!gbaPad||line==null||!padFrame.HasValue)return;
   uint end,reported;
   string[] fields=line.Split(' ');
   if(fields.Length<4||fields.Length>7204||fields.Length%2!=0||
      !uint.TryParse(fields[1],out end)||!uint.TryParse(header.Split(' ')[0],out reported)||reported!=end){
    return;
   }
   uint start=padFrame.Value;
   if(end<=start||end-start>3600)return;
   if(inputHistory==null)inputHistory=new ushort[3601];
   uint cursor=end;
   for(int i=fields.Length-2;i>=2;i-=2){
    uint at;ushort keys;
    if(!uint.TryParse(fields[i],out at)||at>cursor||!ushort.TryParse(fields[i+1],out keys)||keys>1023)break;
    uint from=Math.Max(at,start+1);
    for(;cursor>=from;cursor--)inputHistory[end-cursor+1]=keys;
    if(at<=start){
     inputCount=(int)(end-start);
     return;
    }
   }
   // The previous sample no longer belongs to this timeline.

  }
  void ReadNdsHistory(MemoryMappedViewAccessor view,ulong cursor){
   uint tick=unchecked((uint)cursor);
   uint delta=unchecked(tick-(uint)ndsCursor);
   if((cursor>>32)!=(ndsCursor>>32)||delta>3600||previousPad<0){
    previousPad=-1;delta=0;
   }
   if(inputHistory==null)inputHistory=new ushort[3601];
   uint frame=0;
   // Store newest first. A stale or overwritten record invalidates the batch.
   for(uint back=0;back<Math.Max(1u,delta);back++){
    uint serial=unchecked(tick-back);
    ulong value=view.ReadUInt64(16+8*(serial&4095));
    if((value>>48)!=(serial&65535))return;
    uint at=unchecked((uint)value);
    if(back==0)frame=at;
    else if(unchecked(at+back)!=frame)return;
    inputHistory[back+1]=(ushort)((value>>32)&8191);
   }
   if(previousSample.HasValue&&unchecked(previousSample.Value+delta)!=frame){
    previousPad=-1;delta=0;
   }
   ndsCursor=cursor;
   inputCount=(int)delta;
   ndsSampleFrame=frame;
   palKeys=inputHistory[1];
  }
  static string[] AppendSides5(string[] rows,ulong packed){
   int[] values;
   if((packed>>60)==6){
    int[] radix={9,9,6,6,5,6,4,3,2,2,2,5,5,5};
    int[] order={0,1,3,4,6,8,2,7,5,9,10,11,12,13};
    values=new int[28];
    for(int side=0;side<2;side++){
     int word=(int)((packed>>(30*side))&0x3fffffff);
     for(int i=0;i<14;i++){
      values[14*side+order[i]]=word%radix[i];
      word/=radix[i];
     }
     if(word!=0)return rows;
    }
   }else if((packed>>50)==0x1535){
    int[] shifts={0,4,20,8,11,24,14,22,17}, masks={15,15,3,7,7,1,7,3,7};
    values=new int[18];
    for(int i=0;i<18;i++)values[i]=(int)((packed>>(25*(i/9)+shifts[i%9]))&(ulong)masks[i%9]);
   }else return rows;
   Array.Resize(ref rows,rows.Length+1);
   rows[rows.Length-1]="side-status "+String.Join(" ",values);
   return rows;
  }
  internal void UpdateNdsTeam(string[] rows,System.Diagnostics.Process game){
   int pid=game==null||game.HasExited?0:game.Id;
   if(pid!=ndsSamplePid){previousPad=-1;ndsSampleFrame=null;ndsSamplePid=pid;ndsCursor=0;}
   inputCount=0;
   previousSample=ndsSampleFrame;
   ndsSampleFrame=null;
   palKeys=0;
   bool battle5=generation==5&&rows!=null&&Array.Exists(rows,line=>line!=null&&line.StartsWith("active5 ",StringComparison.Ordinal));
   if(pid!=0&&(battle5||ndsPad)&&rows!=null&&rows.Length>=10&&!String.IsNullOrEmpty(rows[0])){
    try{
     using(var shared=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+pid,MemoryMappedFileRights.Read))
     using(var view=shared.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
      if(battle5&&view.Capacity>=8200*8)rows=AppendSides5(rows,view.ReadUInt64(8199*8));
      if(ndsPad){
       ulong sample=view.ReadUInt64(0);
       ulong cursor=view.Capacity>=4098*8?view.ReadUInt64(8):0;
       if((cursor>>48)==0x4454)ReadNdsHistory(view,cursor);
       else if((sample>>48)==0x4453){
        ndsCursor=0;
        ndsSampleFrame=unchecked((uint)sample);
        palKeys=(int)((sample>>32)&8191);
        if(palKeys!=0)lastInput=Environment.TickCount;
       }
      }
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   UpdateTeam(rows);
   if(!ndsSampleFrame.HasValue){previousPad=-1;return;}
   if(ndsCursor==0&&previousSample.HasValue&&ndsSampleFrame.Value<previousSample.Value)previousPad=-1;
   if(inputCount==0)HandlePad(palKeys);
   else for(int i=inputCount;i>0;i--)HandlePad(inputHistory[i]);
  }

  uint? padFrame;
  void AdvanceGbaButtons(string header){
   if(!gbaPad||!(hoenn||kanto)){padFrame=null;return;}
   uint frame;
   if(!uint.TryParse((header??"").Split(' ')[0],out frame)){padFrame=null;return;}
   uint delta=padFrame.HasValue&&frame>padFrame.Value?frame-padFrame.Value:0;
   bool reset=!padFrame.HasValue||frame<padFrame.Value||delta>3600;
   padFrame=frame;
   if(reset){previousPad=-1;ClearPadStat();}
   if(inputCount==0||reset)AdvanceGbaPad(palKeys,(int)Math.Min(delta,150u));
   else for(int i=inputCount;i>0;i--)AdvanceGbaPad(inputHistory[i],1);
  }
  readonly List<string> hpHistory=new List<string>();
  readonly long[] previousHp=new long[9],previousPid=new long[9];
  readonly bool[] knownHp=new bool[9];
  bool trackingHp;
  ListBox hpView;
  void RecordHp(){
   bool battle=slots[6]!=null||slots[7]!=null||slots[8]!=null;
   if(battle&&!trackingHp){hpHistory.Clear();Array.Clear(knownHp,0,9);}
   trackingHp=battle;
   if(!battle)return;
   for(int i=0;i<slots.Length;i++){
    var m=slots[i];
    if(m==null||IsPartyEgg(i)){knownHp[i]=false;continue;}
    long hp=m[10];
    if(knownHp[i]&&previousPid[i]==m[1]&&hp!=previousHp[i]){
     hpHistory.Insert(0,(i+1)+"   Lv."+m[2]+"   "+previousHp[i]+" → "+hp+"   ("+(hp-previousHp[i]).ToString("+0;-0;0")+" HP)");
     if(hpHistory.Count>12)hpHistory.RemoveAt(12);
    }
    knownHp[i]=true;previousPid[i]=m[1];previousHp[i]=hp;
   }
   RefreshHp();
  }
  int hpSide;
  void RefreshHp(){
   if(hpView==null||hpView.IsDisposed)return;
   hpView.BeginUpdate();hpView.Items.Clear();
   foreach(var line in hpHistory)if(hpSide==0||(hpSide==1)==(line[0]<='6'))hpView.Items.Add(line);
   if(hpView.Items.Count==0)hpView.Items.Add(UI.T("暂无 HP 变化","No HP changes yet"));
   hpView.EndUpdate();
  }
  void ShowHp(){
   if(hpView!=null&&!hpView.IsDisposed){hpView.FindForm().Activate();return;}
   var win=new Form{Text=UI.T("双方 HP 变化","Battle HP"),Font=SystemFonts.MessageBoxFont,ClientSize=new Size(340,320),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
   var side=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};
   side.Items.AddRange(new[]{UI.T("双方","Both sides"),UI.T("我方","Allies"),UI.T("对手","Opponents")});
   int saved;
   if(int.TryParse(ReadHpSide(),out saved)&&saved>=0&&saved<=2)hpSide=saved;
   side.SelectedIndex=hpSide;
   hpView=new ListBox{Dock=DockStyle.Fill,IntegralHeight=false,BackColor=BackColor,ForeColor=Color.White,BorderStyle=BorderStyle.None};
   win.Controls.Add(hpView);win.Controls.Add(side);
   side.SelectedIndexChanged+=(o,e)=>{
    hpSide=side.SelectedIndex;RefreshHp();
    try{Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));Atomic(SettingsFile+".hp",Encoding.ASCII.GetBytes(hpSide.ToString()));}
    catch(IOException){}catch(UnauthorizedAccessException){}
   };
   RefreshHp();win.Show(FindForm());
  }
  string ReadHpSide(){
   try{return File.ReadAllText(SettingsFile+".hp");}catch(IOException){}catch(UnauthorizedAccessException){}return "";
  }
 }
}
