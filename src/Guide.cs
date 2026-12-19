using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;

public partial class Pilot {
 sealed class MultiFilter:Button {
  readonly ToolStripDropDown menu=new ToolStripDropDown{Padding=Padding.Empty};
  readonly CheckBox[] checks;
  readonly string[] items;
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   int x=Width-16,y=Height/2;
   using(var pen=new Pen(Enabled?Color.FromArgb(60,71,80):Color.Gray,1.5f))
    e.Graphics.DrawLines(pen,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});
  }
  public int Mask {get;private set;}
  public event EventHandler Changed;
  static string Effect(int index){
   var stats=UI.T("攻击 防御 速度 特攻 特防","Atk Def Spe SpA SpD").Split(' ');
   int up=index/5,down=index%5;
   return up==down?UI.T("无修正","Neutral"):"+"+stats[up]+"  −"+stats[down];
  }
  public MultiFilter(string name,string[] choices){
   items=choices;AccessibleName=name;
   FlatStyle=FlatStyle.Flat;
   FlatAppearance.BorderColor=SystemColors.ControlDark;
   FlatAppearance.MouseOverBackColor=Color.FromArgb(234,245,250);
   Padding=new Padding(3,0,20,0);TextAlign=ContentAlignment.MiddleLeft;Cursor=Cursors.Hand;
   AccessibleRole=AccessibleRole.ComboBox;
   bool nature=choices==natures;
   int rows=(items.Length+2)/2,w=nature?215:130;
   var panel=new Panel{Size=new Size(2*w+16,rows*28+12),BackColor=Color.White,Font=new Font("Microsoft YaHei UI",9)};
   checks=new CheckBox[items.Length+1];
   for(int j=0;j<checks.Length;j++){
    int index=j-1;
    var box=checks[j]=new CheckBox{AutoCheck=false,Text=index<0?UI.T("全部","All"):items[index],Cursor=Cursors.Hand};
    int x=8+(j/rows)*w,y=6+(j%rows)*28;
    box.SetBounds(x,y,w-4,28);
    box.Click+=(o,e)=>SetMask(index<0?0:Mask^(1<<index));
    panel.Controls.Add(box);
    if(nature&&index>=0){
     box.Width=95;
     var effect=new Label{Text=Effect(index),TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.DimGray,Cursor=Cursors.Hand};
     effect.SetBounds(x+95,y,w-99,28);
     effect.Click+=(o,e)=>SetMask(Mask^(1<<index));
     panel.Controls.Add(effect);
    }
   }
   menu.Items.Add(new ToolStripControlHost(panel){Margin=Padding.Empty,Padding=Padding.Empty,AutoSize=false,Size=panel.Size});
   SetMask(0);
   Click+=(o,e)=>menu.Show(this,0,Height);
   KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down||e.KeyCode==Keys.F4){menu.Show(this,0,Height);e.Handled=true;}};
   Disposed+=(o,e)=>menu.Dispose();
  }
  public void SetMask(int value){
   Mask=value==(1<<items.Length)-1?0:value;
   var names=new List<string>();
   checks[0].Checked=Mask==0;
   for(int i=0;i<items.Length;i++){
    bool active=(Mask&(1<<i))!=0;
    checks[i+1].Checked=active;
    if(active)names.Add(items[i]);
   }
   Text=names.Count==0?UI.T("全部","Any"):names.Count==1?names[0]:UI.T("已选 ","Selected ")+names.Count;
   if(Changed!=null)Changed(this,EventArgs.Empty);
  }
 }
 int romRevision;
 string staticPath,romCode="BPEJ",saveText="";
 uint? savedTrainer;
 uint? StaticTrainer{get{return loaded&&data[1]!=0?(uint?)data[1]:savedTrainer;}}
 Label liveLine,monLine,guideResult;
 Action<int> guideStep;
 int guidePage;
 string livePokemon="";
 internal void SetStaticRom(string path){
  if(staticPath!=path&&starterWindow!=null&&!starterWindow.IsDisposed)starterWindow.Dispose();
  staticPath=path;
  using(var file=File.OpenRead(path)){
   file.Position=172;var code=new byte[4];file.Read(code,0,4);romCode=System.Text.Encoding.ASCII.GetString(code);
   file.Position=188;romRevision=file.ReadByte();
  }
  savedTrainer=null;saveText=romCode+"    "+UI.T("无存档","No save");
  try{
   string file=Path.ChangeExtension(path,".sav");
   if(!File.Exists(file)||!EmeraldSaveSize(new FileInfo(file).Length))return;
   byte[] bytes=File.ReadAllBytes(file);
   uint latest=0;
   for(int i=0;i<28*4096;i+=4096){
    if(BitConverter.ToUInt16(bytes,i+4084)!=0||BitConverter.ToUInt32(bytes,i+4088)!=0x08012025)continue;
    uint seq=BitConverter.ToUInt32(bytes,i+4092),sum=0;
    for(int j=0;j<0xf2c;j+=4)sum=unchecked(sum+BitConverter.ToUInt32(bytes,i+j));
    if((ushort)(sum+(sum>>16))!=BitConverter.ToUInt16(bytes,i+4086))continue;
    if(savedTrainer.HasValue&&unchecked((int)(seq-latest))<=0)continue;
    latest=seq;savedTrainer=BitConverter.ToUInt32(bytes,i+10);
    saveText=String.Format("{0}    TID {1:D5}    SID {2:D5}    {3:D2}:{4:D2}:{5:D2}",romCode,
     savedTrainer.Value&65535,savedTrainer.Value>>16,BitConverter.ToUInt16(bytes,i+14),bytes[i+16],bytes[i+17]);
   }
  }catch(IOException){saveText=UI.T("存档读取失败","Save unavailable");}
 }
 static string PokemonLine(string record){
  string[] parts=record.Split(' ');
  if(parts.Length!=10)return "";
  uint[] v=new uint[10];
  for(int i=0;i<10;i++)if(!UInt32.TryParse(parts[i],out v[i]))return "";
  var choice=Array.Find(encounters,item=>item.Species==v[0]);
  string name=choice==null?"#"+v[0]:choice.Name.Split(new[]{" Lv.", "   "},StringSplitOptions.None)[0];
  uint iv=v[3];
  string values=String.Join("/",new uint[]{iv&31,(iv>>5)&31,(iv>>10)&31,(iv>>15)&31,(iv>>20)&31,(iv>>25)&31});
  return name+" Lv."+v[2]+"   PID "+v[1].ToString("X8")+"   "+natures[v[1]%25]+"   IV "+values+
   "\n"+UI.T("能力值  ","Stats  ")+String.Join("/",new uint[]{v[4],v[5],v[6],v[7],v[8],v[9]});
 }
 void UpdateStaticLive(long advance,string report){
  if(liveLine==null||liveLine.IsDisposed)return;
  liveLine.Text=UI.T("帧 ","Frame ")+nativeFrame.ToString("N0")+"    RNG "+advance.ToString("N0")+"    Seed "+data[0].ToString("X8");
  var slots=report.Split('|');
  if(slots.Length!=2)return;
  string team=PokemonLine(slots[0]),enemy=PokemonLine(slots[1]);
  livePokemon=(team==""?"":UI.T("队伍  ","Party  ")+team)+(enemy==""?"":"\n"+UI.T("敌方  ","Enemy  ")+enemy);
  if(guideResult!=null&&!guideResult.IsDisposed)guideResult.Text=livePokemon.Trim();
  if(data[1]!=0)monLine.Text=String.Format("{0}    TID {1:D5}    SID {2:D5}",romCode,data[1]&65535,data[1]>>16);
 }
 static string GuideFile(string code,Encounter item){
  return Path.Combine(Resource(@"assets\guides"),code,item.Source+"-"+item.Species+".png");
 }
 void AddGuide(Form form,ListView grid,ComboBox species,Button run,Label offsetTitle){
  var reference=new Panel{BackColor=Color.WhiteSmoke};
  reference.Bounds=grid.Bounds;reference.Anchor=grid.Anchor;
  var picture=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
  picture.SetBounds(8,8,264,176);
  var prompt=new Label{TextAlign=ContentAlignment.MiddleLeft};
  prompt.SetBounds(290,8,355,108);
  offsetTitle.SetBounds(290,132,65,30);offsetTitle.TextAlign=ContentAlignment.MiddleLeft;
  offsetField.SetBounds(356,133,85,30);
  reference.Controls.AddRange(new Control[]{offsetTitle,offsetField});
  monitorButton.SetBounds(463,130,171,34);reference.Controls.Add(monitorButton);
  var result=guideResult=new Label{BackColor=Color.WhiteSmoke,Padding=new Padding(12),Bounds=grid.Bounds,Anchor=grid.Anchor};
  reference.Controls.AddRange(new Control[]{picture,prompt});
  form.Controls.AddRange(new Control[]{reference,result});
  var steps=new Button[3];
  string[] titles={UI.T("1  选目标","1  Target"),UI.T("2  等待画面","2  Wait here"),UI.T("3  实际数值","3  Live stats")};

  string instruction="";
  Action updatePrompt=()=>{
   bool connected=NativeRunning;
   if(guidePage==1)run.Visible=!connected||starterActive||offsetField.Text!="";
   monitorButton.Visible=connected;
   monitorButton.BackColor=offsetField.Text==""?Color.Teal:Color.White;
   monitorButton.ForeColor=offsetField.Text==""?Color.White:Color.Teal;
   prompt.Text=instruction+"\n"+(!connected?UI.T("启动游戏后再监控偏移值。","Start the game to monitor the offset."):monitoring?UI.T("请回到游戏按键。","Press the key in game."):offsetField.Text==""?UI.T("先点「监控偏移值」，再回游戏按键。","Click Monitor offset, then press the key in game."):UI.T("选好目标后点击「自动确认」。","Select a target, then click Auto confirm."));};
  offsetField.TextChanged+=(o,e)=>updatePrompt();
  run.TextChanged+=(o,e)=>updatePrompt();
  Action refresh=()=>{
   var item=species.SelectedItem as Encounter;
   if(item==null)return;
   bool bag=item.Species==277||item.Species==280||item.Species==283;
   var file=GuideFile(romCode,item);
   if(picture.Image!=null){picture.Image.Dispose();picture.Image=null;}
   if(File.Exists(file))try{using(var img=Image.FromFile(file))picture.Image=new Bitmap(img);}catch(ArgumentException){}catch(IOException){}
   string text=bag?(romCode=="BPEJ"?UI.T("光标停在「はい」，先别按 A。","Leave the cursor on はい. Do not press A."):UI.T("光标停在确认选项，先别按 A。","Highlight Yes. Do not press A.")):
    item.Source==2?UI.T("停在触发战斗前的最后一步。","Stop one input before battle."):UI.T("停在最后一次确认前。","Stop before the final confirmation.");
   instruction=(picture.Image==null?item.Name:UI.T("请停在这个画面","Wait on this screen"))+"\n"+text;updatePrompt();
   int x=picture.Image==null?18:290;
   offsetTitle.Left=x;offsetField.Left=x+66;monitorButton.Left=x+173;
   prompt.Left=x;prompt.Width=picture.Image==null?605:355;
  };
  guideStep=i=>{
   refreshStaticMode();
   if(!starterActive){
    if(i==2)run.Text=UI.T("返回目标","Back to targets");
    else if(i==1)run.Text=NativeRunning?UI.T("自动确认","Auto confirm"):UI.T("启动游戏","Start game");
    else run.Text=NativeRunning?UI.T("下一步","Next"):UI.T("PID → 表里 ID","PID → Trainer IDs");
   }
   guidePage=i;grid.Visible=i==0;reference.Visible=i==1;result.Visible=i==2;
   run.Visible=i!=0||NativeRunning||grid.SelectedItems.Count==1;
   if(i==1){monitorButton.Enabled=NativeRunning&&!starterActive;refresh();}
   if(i==2)result.Text=livePokemon.Trim();
   for(int j=0;j<3;j++){
    steps[j].BackColor=i==j?Color.FromArgb(229,241,241):Color.White;
    steps[j].FlatAppearance.BorderColor=i==j?Color.Teal:Color.Gainsboro;
    steps[j].ForeColor=i==j?Color.FromArgb(0,90,86):Color.DimGray;
   }
  };
  for(int i=0;i<3;i++){
   int j=i;var button=steps[i]=new Button{Text=titles[i],FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
   button.FlatAppearance.BorderColor=Color.Gainsboro;
   button.SetBounds(16+223*i,302,220,32);button.Click+=(o,e)=>{if(!starterActive)guideStep(j);};form.Controls.Add(button);
  }
  foreach(Control c in new Control[]{reference,grid,result}){c.Top=340;c.Height=188;}
  monLine=new Label{Text=saveText};liveLine=new Label();
  monLine.SetBounds(16,535,652,23);liveLine.SetBounds(16,560,652,23);
  monLine.Anchor=liveLine.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  form.Controls.AddRange(new Control[]{monLine,liveLine});
  species.SelectedIndexChanged+=(o,e)=>{if(guidePage!=0)guideStep(0);};
  form.Disposed+=(o,e)=>{if(picture.Image!=null)picture.Image.Dispose();};
  grid.SelectedIndexChanged+=(o,e)=>{if(guidePage==0&&!NativeRunning)run.Visible=grid.SelectedItems.Count==1;};
  guideStep(0);
 }
}
