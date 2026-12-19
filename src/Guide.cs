using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;

public partial class Pilot {
 sealed class MultiFilter:Button {
  readonly ContextMenuStrip menu=new ContextMenuStrip();
  readonly string[] items;
  readonly string caption;
  public int Mask {get;private set;}
  public event EventHandler Changed;
  public MultiFilter(string name,string[] choices){
   caption=name;items=choices;Text=caption;AccessibleName=name;
   menu.AutoClose=true;
   menu.Closing+=(o,e)=>{if(e.CloseReason==ToolStripDropDownCloseReason.ItemClicked)e.Cancel=true;};
   menu.Items.Add(UI.T("全部","All"),null,(o,e)=>SetMask(0));
   menu.Items.Add(new ToolStripSeparator());
   for(int i=0;i<items.Length;i++){
    int bit=1<<i;
    menu.Items.Add(items[i],null,(o,e)=>SetMask(Mask^bit));
   }
   SetMask(0);
   Click+=(o,e)=>menu.Show(this,0,Height);
   Disposed+=(o,e)=>menu.Dispose();
  }
  public void SetMask(int value){
   Mask=value==(1<<items.Length)-1?0:value;
   var names=new List<string>();
   ((ToolStripMenuItem)menu.Items[0]).Checked=Mask==0;
   for(int i=0;i<items.Length;i++){
    bool active=(Mask&(1<<i))!=0;
    ((ToolStripMenuItem)menu.Items[i+2]).Checked=active;
    if(active)names.Add(items[i]);
   }
   Text=names.Count==0?caption:names.Count==1?names[0]:UI.T("已选 ","Selected ")+names.Count;
   if(Changed!=null)Changed(this,EventArgs.Empty);
  }
 }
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
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","guides",code,item.Source+"-"+item.Species+".png");
 }
 void AddGuide(Form form,ListView grid,ComboBox species,Button run,Label note){
  var reference=new Panel{BackColor=Color.WhiteSmoke};
  reference.Bounds=grid.Bounds;reference.Anchor=grid.Anchor;
  var picture=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom};
  picture.SetBounds(8,8,264,176);
  var prompt=new Label{TextAlign=ContentAlignment.MiddleLeft};
  prompt.SetBounds(290,12,355,110);
  var pick=new Button{Text=UI.T("选择参考图","Choose image")};pick.SetBounds(290,134,156,34);
  var result=guideResult=new Label{BackColor=Color.WhiteSmoke,Padding=new Padding(12),Bounds=grid.Bounds,Anchor=grid.Anchor};
  reference.Controls.AddRange(new Control[]{picture,prompt,pick});
  form.Controls.AddRange(new Control[]{reference,result});
  var steps=new Button[3];
  string[] titles={UI.T("1  选目标","1  Target"),UI.T("2  等待画面","2  Wait here"),UI.T("3  实际数值","3  Live stats")};

  Action refresh=()=>{
   var item=species.SelectedItem as Encounter;
   if(item==null)return;
   bool bag=item.Species==277||item.Species==280||item.Species==283;
   var file=GuideFile(romCode,item);
   if(picture.Image!=null){picture.Image.Dispose();picture.Image=null;}
   if(File.Exists(file))try{using(var img=Image.FromFile(file))picture.Image=new Bitmap(img);}catch(ArgumentException){}catch(IOException){}
   string text=bag?(romCode=="BPEJ"?UI.T("光标停在「はい」，先别按 A。","Leave the cursor on はい. Do not press A."):UI.T("光标停在确认选项，先别按 A。","Highlight Yes. Do not press A.")):
    item.Source==2?UI.T("停在触发战斗前的最后一步。","Stop one input before battle."):UI.T("停在最后一次确认前。","Stop before the final confirmation.");
   prompt.Text=(picture.Image==null?item.Name:UI.T("请停在这个画面","Wait on this screen"))+"\n"+text+"\n"+UI.T("然后点击「自动确认」。","Then click Auto confirm.");
   if(picture.Image==null){prompt.Left=18;prompt.Width=605;pick.Left=18;}else{prompt.Left=290;prompt.Width=355;pick.Left=290;}
  };
  pick.Click+=(o,e)=>{
   var item=species.SelectedItem as Encounter;if(item==null)return;
   using(var dlg=new OpenFileDialog{Filter="PNG|*.png",RestoreDirectory=true}){
    if(staticPath!=null)dlg.InitialDirectory=Path.GetDirectoryName(staticPath);
    if(dlg.ShowDialog(form)!=DialogResult.OK)return;
    try{
     var file=GuideFile(romCode,item);Directory.CreateDirectory(Path.GetDirectoryName(file));
     using(var img=Image.FromFile(dlg.FileName))if(img.Width<1)return;
     if(dlg.FileName!=file)File.Copy(dlg.FileName,file,true);
     refresh();
    }catch(Exception ex){MessageBox.Show(form,ex.Message);}
   }
  };
  guideStep=i=>{
   if(!starterActive)run.Text=i==2?UI.T("返回目标","Back to targets"):i==0?UI.T("下一步","Next"):UI.T("自动确认","Auto confirm");
   guidePage=i;grid.Visible=i==0;reference.Visible=i==1;result.Visible=i==2;
   if(i==1)refresh();
   if(i==2)result.Text=livePokemon.Trim();
   for(int j=0;j<3;j++)steps[j].BackColor=i==j?Color.FromArgb(217,231,243):Color.White;
  };
  for(int i=0;i<3;i++){
   int j=i;var button=steps[i]=new Button{Text=titles[i],FlatStyle=FlatStyle.Flat};
   button.FlatAppearance.BorderColor=Color.Gainsboro;
   button.SetBounds(16+147*i,300,144,32);button.Click+=(o,e)=>guideStep(j);form.Controls.Add(button);
  }
  foreach(Control c in new Control[]{reference,grid,result}){c.Top=340;c.Height=188;}
  monLine=new Label{Text=saveText};liveLine=new Label();
  monLine.SetBounds(16,535,652,23);liveLine.SetBounds(16,560,652,23);
  monLine.Anchor=liveLine.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
  form.Controls.AddRange(new Control[]{monLine,liveLine});
  species.SelectedIndexChanged+=(o,e)=>{if(guidePage!=0)guideStep(0);};
  form.Disposed+=(o,e)=>{if(picture.Image!=null)picture.Image.Dispose();};
  guideStep(0);
 }
}
