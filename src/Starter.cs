using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;

public partial class Pilot {
 // PokéFinder Gen III static templates. Source IDs and revisions in CREDITS.md.
 sealed class Encounter {
  public readonly string Category,Name;
  public readonly int Species,Ratio,Source;
  public readonly string[] Abilities;
  public Encounter(string category,string name,int species,int ratio,int source,string first,string second){
   Abilities=new[]{"1 · "+first,"2 · "+second};
   Category=category;Name=name;Species=species;Ratio=ratio;Source=source;}
  public override string ToString(){return Name;}
  public string Gender(uint pid){return Ratio==255?"—":Ratio==254||(pid&255)<Ratio?"♀":"♂";}
 }
 static readonly Encounter[] encounters={
  new Encounter("御三家","菊草叶   Lv.5",152,31,1,"茂盛","茂盛"),
  new Encounter("御三家","火球鼠   Lv.5",155,31,1,"猛火","猛火"),
  new Encounter("御三家","小锯鳄   Lv.5",158,31,1,"激流","激流"),
  new Encounter("御三家","木守宫   Lv.5",277,31,1,"茂盛","茂盛"),
  new Encounter("御三家","火稚鸡   Lv.5",280,31,1,"猛火","猛火"),
  new Encounter("御三家","水跃鱼   Lv.5",283,31,1,"激流","激流"),
  new Encounter("化石","触手百合   Lv.20",388,31,1,"吸盘","吸盘"),
  new Encounter("化石","太古羽虫   Lv.20",390,31,1,"战斗盔甲","战斗盔甲"),
  new Encounter("赠送","飘浮泡泡   Lv.25",385,127,1,"阴晴不定","阴晴不定"),
  new Encounter("赠送","铁哑铃   Lv.5",398,255,1,"恒净之躯","恒净之躯"),
  new Encounter("赠送","小果然的蛋   Lv.5",360,127,1,"踩影","踩影"),
  new Encounter("定点","变隐龙   Lv.30",317,127,2,"变色","变色"),
  new Encounter("定点","霹雳电球   Lv.25",100,255,2,"隔音","静电"),
  new Encounter("定点","顽皮雷弹   Lv.30",101,255,2,"隔音","静电"),
  new Encounter("定点","树才怪   Lv.40",185,127,2,"结实","坚硬脑袋"),
  new Encounter("传说","雷吉洛克   Lv.40",401,255,2,"恒净之躯","恒净之躯"),
  new Encounter("传说","雷吉艾斯   Lv.40",402,255,2,"恒净之躯","恒净之躯"),
  new Encounter("传说","雷吉斯奇鲁   Lv.40",403,255,2,"恒净之躯","恒净之躯"),
  new Encounter("传说","拉帝亚斯   Lv.50",407,254,2,"飘浮","飘浮"),
  new Encounter("传说","拉帝欧斯   Lv.50",408,0,2,"飘浮","飘浮"),
  new Encounter("传说","盖欧卡   Lv.70",404,255,2,"降雨","降雨"),
  new Encounter("传说","固拉多   Lv.70",405,255,2,"日照","日照"),
  new Encounter("传说","烈空坐   Lv.70",406,255,2,"气闸","气闸"),
  new Encounter("活动","梦幻   Lv.30",151,255,2,"同步","同步"),
  new Encounter("活动","代欧奇希斯（速度）   Lv.30",410,255,2,"压迫感","压迫感"),
  new Encounter("活动","洛奇亚   Lv.70",249,255,2,"压迫感","压迫感"),
  new Encounter("活动","凤王   Lv.70",250,255,2,"压迫感","压迫感"),
  new Encounter("游走","拉帝亚斯   Lv.40",407,254,3,"飘浮","飘浮"),
  new Encounter("游走","拉帝欧斯   Lv.40",408,0,3,"飘浮","飘浮"),
 };
 Form starterWindow;
 Label starterStatus;
 Button starterRun;
 bool starterActive;
 static readonly string[] natures="勤奋 怕寂寞 勇敢 固执 顽皮 大胆 坦率 悠闲 淘气 乐天 胆小 急躁 认真 爽朗 天真 内敛 慢吞吞 冷静 害羞 马虎 温和 温顺 自大 慎重 浮躁".Split(' ');
 internal static uint NextSeed(uint x){return unchecked(x*0x41c64e6du+0x6073u);}
 internal static uint MethodOne(uint seed,out string iv){
  return StaticResult(seed,false,out iv);
 }
 internal static uint StaticResult(uint seed,bool method4,out string iv){
  uint a=NextSeed(seed),b=NextSeed(a);
  int[] values=new int[6];
  ReadIVs(b,method4,values);
  iv=String.Join("/",values);
  return (a>>16)|(b&0xffff0000);
 }
 static void ReadIVs(uint afterPid,bool method4,int[] values){
  uint c=NextSeed(afterPid),d=NextSeed(c);
  if(method4)d=NextSeed(d);
  int x=(int)(c>>16),y=(int)(d>>16);
  values[0]=x&31;values[1]=(x>>5)&31;values[2]=(x>>10)&31;
  values[3]=(y>>5)&31;values[4]=(y>>10)&31;values[5]=y&31;
 }
 static bool MatchIVs(int[] values,int[] low,int[] high){
  for(int i=0;i<6;i++)if(values[i]<low[i]||values[i]>high[i])return false;
  return true;
 }
 // PokéFinder Utilities::getShiny<true> uses the Gen III threshold.
 static int ShinyType(uint pid,uint trainer){
  uint xor=(pid^(pid>>16)^trainer^(trainer>>16))&65535;
  return xor==0?2:xor<8?1:0;
 }
 static readonly string[] powerTypes="格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶".Split(' ');
 static readonly int[] powerOrder={0,1,2,5,3,4};
 static int HiddenPower(int[] values,out int strength){
  int type=0,power=0;
  for(int i=0;i<6;i++){
   int iv=values[powerOrder[i]];
   type|=(iv&1)<<i;power|=((iv>>1)&1)<<i;
  }
  strength=30+power*40/63;
  return type*15/63;
 }
 static uint PrevSeed(uint seed){return unchecked((seed-0x6073u)*0xeeb9eb65u);}
 // Index the two 15-bit IV rolls. Each matching low half has two possible top bits.
 static IEnumerable<uint> StaticSeeds(int[] lo,int[] hi,bool fourth){
  int[] head=new int[32768],next=new int[65536];
  for(uint i=0;i<65536;i++){
   uint state=NextSeed(i);
   if(fourth)state=NextSeed(state);
   int bucket=(int)(state>>16)&32767;
   next[i]=head[bucket];head[bucket]=(int)i+1;
  }
  uint mul=fourth?0xc2a29a69u:0x41c64e6du;
  for(int hp=lo[0];hp<=hi[0];hp++)
  for(int atk=lo[1];atk<=hi[1];atk++)
  for(int def=lo[2];def<=hi[2];def++){
   uint first=(uint)(hp|(atk<<5)|(def<<10));
   int shift=(int)unchecked(first*mul)&32767;
   for(int spa=lo[3];spa<=hi[3];spa++)
   for(int spd=lo[4];spd<=hi[4];spd++)
   for(int spe=lo[5];spe<=hi[5];spe++){
    int second=spe|(spa<<5)|(spd<<10);
    for(int j=head[(second-shift)&32767];j!=0;j=next[j-1]){
     uint roll=(first<<16)|(uint)(j-1);
     uint seed=PrevSeed(PrevSeed(PrevSeed(roll)));
     yield return seed;
     yield return seed^0x80000000u;
    }
   }
  }
 }
 static IEnumerable<uint> ForwardSeeds(uint seed){
  for(int i=0;i<1000000;i++,seed=NextSeed(seed))yield return seed;
 }
 internal void OpenStarter(){
  if(starterWindow!=null&&!starterWindow.IsDisposed){starterWindow.WindowState=FormWindowState.Normal;starterWindow.Show();starterWindow.Activate();return;}
  var f=starterWindow=new Form{Text="绿宝石  /  定点乱数",Icon=Icon,ClientSize=new Size(700,650),Font=new Font("Microsoft YaHei UI",10),BackColor=Color.White,StartPosition=FormStartPosition.CenterScreen};
  f.MinimumSize=f.Size;
  var category=new ComboBox{Name="Category",DropDownStyle=ComboBoxStyle.DropDownList};
  foreach(var item in encounters)if(!category.Items.Contains(item.Category))category.Items.Add(item.Category);
  var species=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=15,IntegralHeight=false,DropDownHeight=360};
  species.Name="Species";
  var method=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  method.Items.AddRange(new[]{"Method 1","Method 4"});method.SelectedIndex=0;
  var trigger=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  trigger.Items.AddRange(new[]{"按 A","向上","向下","向左","向右"});trigger.SelectedIndex=0;
  int[] keys={1,64,128,32,16};
  var shiny=new ComboBox{Name="Shiny",AccessibleName="闪光类型",DropDownStyle=ComboBoxStyle.DropDownList};
  string[] labels={"非闪光","星星闪","方块闪"};
  shiny.Items.AddRange(labels);
  shiny.Items.AddRange(new[]{"任意闪光","不限闪光"});
  shiny.SelectedIndex=3;
  var nature=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
  nature.Items.Add("全部性格");nature.Items.AddRange(natures);nature.SelectedIndex=0;
  var find=new Button{Text="搜索后续推进"};
  var grid=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom};
  string[] names={"推进","PID","性格","性别","闪光","个体值","特性","觉醒力量"};
  int[] widths={81,81,66,45,59,153,83,78};
  for(int i=0;i<names.Length;i++)grid.Columns.Add(names[i],widths[i]);
  var note=starterStatus=new Label{Text="",Anchor=AnchorStyles.Left|AnchorStyles.Bottom|AnchorStyles.Right};
  var run=starterRun=new Button{Text="自动确认",Anchor=AnchorStyles.Right|AnchorStyles.Bottom};
  category.SetBounds(16,16,110,32);species.SetBounds(138,16,230,32);
  method.SetBounds(380,16,146,32);trigger.SetBounds(538,16,144,32);
  nature.SetBounds(16,64,150,32);shiny.SetBounds(178,64,172,32);find.SetBounds(512,58,170,38);
  grid.SetBounds(16,220,666,352);note.SetBounds(16,590,480,48);run.SetBounds(512,588,170,42);
  f.Controls.AddRange(new Control[]{category,species,method,trigger,nature,shiny,find,grid,note,run});
  foreach(Control c in f.Controls)c.Top+=44;
  grid.Height-=44;note.Top-=44;run.Top-=44;
  var gen=new RadioButton{Text="生成器",Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter};
  var all=new RadioButton{Text="搜索器",Appearance=Appearance.Button,TextAlign=ContentAlignment.MiddleCenter};
  var pidButton=new Button{Text="PID → 表里 ID"};
  var more=new Button{Text="下一页",Enabled=false};
  gen.SetBounds(16,10,113,34);all.SetBounds(130,10,113,34);
  more.SetBounds(372,10,128,34);pidButton.SetBounds(512,10,170,34);
  f.Controls.AddRange(new Control[]{gen,all,more,pidButton});
  IEnumerator<uint> cursor=null;
  bool fetching=false;
  EventHandler invalidate=(o,e)=>{
   cursor=null;more.Enabled=false;
   grid.Items.Clear();
   if(starterActive)return;
   note.Text="";
  };
  var ability=new ComboBox{Name="Ability",DropDownStyle=ComboBoxStyle.DropDownList};
  var power=new ComboBox{Name="Power",DropDownStyle=ComboBoxStyle.DropDownList};
  power.Items.Add("觉醒力量 · 全部");power.Items.AddRange(powerTypes);power.SelectedIndex=0;
  var minPower=new NumericUpDown{Minimum=30,Maximum=70,Value=30,AccessibleName="最低威力"};
  var maxPower=new NumericUpDown{Minimum=30,Maximum=70,Value=70,AccessibleName="最高威力"};
  var powerLabel=new Label{Text="威力",TextAlign=ContentAlignment.MiddleLeft};
  var dash=new Label{Text="–",TextAlign=ContentAlignment.MiddleCenter};
  ability.SetBounds(16,262,162,30);power.SetBounds(190,262,175,30);
  powerLabel.SetBounds(381,262,58,28);minPower.SetBounds(440,262,104,28);
  dash.SetBounds(545,262,32,28);maxPower.SetBounds(578,262,104,28);
  f.Controls.AddRange(new Control[]{ability,power,powerLabel,minPower,dash,maxPower});
  grid.Top+=42;grid.Height-=42;
  ability.SelectedIndexChanged+=invalidate;power.SelectedIndexChanged+=invalidate;
  minPower.ValueChanged+=invalidate;maxPower.ValueChanged+=invalidate;
  species.SelectedIndexChanged+=(o,e)=>{
   var selected=species.SelectedItem as Encounter;
   ability.Items.Clear();ability.Items.Add("全部特性");
   if(selected!=null)ability.Items.AddRange(selected.Abilities);
   ability.SelectedIndex=0;
  };
  method.SelectedIndexChanged+=invalidate;
  shiny.SelectedIndexChanged+=invalidate;nature.SelectedIndexChanged+=invalidate;
  category.SelectedIndexChanged+=(o,e)=>{
   species.Items.Clear();
   foreach(var item in encounters)if(item.Category==(string)category.SelectedItem)species.Items.Add(item);
   species.SelectedIndex=category.SelectedIndex==0?3:0;
  };
  category.SelectedIndex=0;
  var ivPanel=new Panel();
  ivPanel.SetBounds(16,150,666,106);f.Controls.Add(ivPanel);
  string[] stats={"HP","攻击","防御","特攻","特防","速度"};
  var bounds=new NumericUpDown[2,6];
  for(int i=-1;i<6;i++){
   int x=i<0?0:87+i*97;
   var heading=new Label{Text=i<0?"个体值":stats[i],TextAlign=ContentAlignment.MiddleLeft};
   heading.SetBounds(x,0,78,25);ivPanel.Controls.Add(heading);
   for(int row=0;row<2;row++){
    string title=row==0?"最低":"最高";
    int y=29+row*36;
    if(i<0){
     var label=new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft};
     label.SetBounds(x,y,78,28);ivPanel.Controls.Add(label);
     continue;
    }
    var field=bounds[row,i]=new NumericUpDown{Maximum=31,Value=row==0?0:31,AccessibleName=stats[i]+title};
    field.SetBounds(x,y,90,29);field.ValueChanged+=invalidate;ivPanel.Controls.Add(field);
   }
  }
  var resetIV=new Button{Text="重置个体值"};
  resetIV.SetBounds(372,102,128,38);f.Controls.Add(resetIV);
  resetIV.Click+=(o,e)=>{for(int i=0;i<6;i++){bounds[0,i].Value=0;bounds[1,i].Value=31;}};
  Action<bool> enableInputs=enabled=>{
   gen.Enabled=all.Enabled=pidButton.Enabled=enabled;more.Enabled=enabled&&cursor!=null;
   ability.Enabled=power.Enabled=minPower.Enabled=maxPower.Enabled=enabled;
   resetIV.Enabled=ivPanel.Enabled=category.Enabled=enabled;
   species.Enabled=method.Enabled=trigger.Enabled=nature.Enabled=shiny.Enabled=find.Enabled=grid.Enabled=enabled;
  };
  run.TextChanged+=(o,e)=>enableInputs(!starterActive);
  uint trainer=0,origin=0;
  bool known=false;
  gen.CheckedChanged+=(o,e)=>{
   find.Text=gen.Checked?"生成结果":"搜索种子";
   grid.Columns[0].Text=gen.Checked?"推进":"种子";
   shiny.SelectedIndex=gen.Checked&&loaded&&data[1]!=0?3:4;
   invalidate(o,e);
  };
  if(loaded&&data[1]!=0)gen.Checked=true;
  else{all.Checked=true;find.Text="搜索种子";grid.Columns[0].Text="种子";shiny.SelectedIndex=4;}
  var pidMenu=new ContextMenuStrip();
  foreach(int type in new[]{2,1,3}){
   int selectedType=type;
   pidMenu.Items.Add(type==3?"任意闪光":labels[type],null,(o,e)=>{
    if(grid.SelectedItems.Count!=1)return;
    uint requested=Convert.ToUInt32(grid.SelectedItems[0].SubItems[1].Text,16);
    Offline();calculator.UsePid(requested,selectedType);
   });
  }
  pidButton.Click+=(o,e)=>{
   if(grid.SelectedItems.Count!=1){note.Text="请先选择一条 PID 结果。";return;}
   pidMenu.Show(pidButton,0,pidButton.Height);
  };
  f.Disposed+=(o,e)=>pidMenu.Dispose();
  grid.SelectedIndexChanged+=(o,e)=>{
   if(grid.SelectedItems.Count!=1||starterActive||fetching||!all.Checked)return;
   uint target=(uint)grid.SelectedItems[0].Tag;
   note.Text="推进 "+idDistance(0,target)+(loaded?"    距当前 "+idDistance(data[0],target):"");
  };
  EventHandler search=async (o,e)=>{
   if(busy||starterActive||fetching)return;
   bool reverse=all.Checked;
   int[] low=new int[6],high=new int[6];
   for(int j=0;j<6;j++){
    low[j]=(int)bounds[0,j].Value;high[j]=(int)bounds[1,j].Value;
    if(low[j]>high[j]){note.Text=stats[j]+"的最低值不能超过最高值。";bounds[0,j].Focus();return;}
   }
   int slot=ability.SelectedIndex-1,element=power.SelectedIndex-1;
   int minimum=(int)minPower.Value,maximum=(int)maxPower.Value;
   if(minimum>maximum){note.Text="威力下限超过上限";return;}
   bool method4=method.SelectedIndex==1;
   var choice=(Encounter)species.SelectedItem;
   int filter=nature.SelectedIndex-1,shinyFilter=shiny.SelectedIndex;
   if(o!=more){
    known=loaded&&data[1]!=0;trainer=known?data[1]:0;origin=loaded?data[0]:0;
    if(!known&&shinyFilter!=4){note.Text="尚未读取 ID，请选「不限闪光」先找 PID。";return;}
    cursor=(reverse?StaticSeeds(low,high,method4):ForwardSeeds(origin)).GetEnumerator();
   }
   if(cursor==null)return;
   var page=cursor;
   fetching=true;enableInputs(false);run.Enabled=false;note.Text="计算中…";
   var rows=new List<ListViewItem>();
   bool done=await Task.Run(()=>{
    var values=new int[6];
    while(rows.Count<1000){
     if(!page.MoveNext())return true;
     uint seed=page.Current,a=NextSeed(seed),b=NextSeed(a);
     uint pid=(a>>16)|(b&0xffff0000);
     if(slot>=0&&(pid&1)!=slot)continue;
     int kind=ShinyType(pid,trainer);
     if(shinyFilter==3?kind==0:shinyFilter<3&&kind!=shinyFilter)continue;
     if(filter>=0&&pid%25!=filter)continue;
     ReadIVs(b,method4,values);
     if(!MatchIVs(values,low,high))continue;
     int strength;
     int hp=HiddenPower(values,out strength);
     if((element>=0&&element!=hp)||strength<minimum||strength>maximum)continue;
     string first=reverse?seed.ToString("X8"):idDistance(0,seed).ToString();
     rows.Add(new ListViewItem(new[]{first,pid.ToString("X8"),natures[pid%25],choice.Gender(pid),known?labels[kind]:"—",String.Join("/",values),choice.Abilities[pid&1],powerTypes[hp]+" "+strength}){Tag=seed});
    }
    return false;
   });
   if(f.IsDisposed)return;
   if(done)cursor=null;
   grid.BeginUpdate();grid.Items.Clear();grid.Items.AddRange(rows.ToArray());grid.EndUpdate();
   if(grid.Items.Count>0)grid.Items[0].Selected=true;
   fetching=false;enableInputs(true);run.Enabled=true;
   note.Text=(known?String.Format("TID {0:D5}    SID {1:D5}",trainer&65535,trainer>>16):"未指定 ID")+
    (reverse?"":"    起始 "+origin.ToString("X8"))+"    "+rows.Count+" 条";
  };
  find.Click+=search;more.Click+=search;
  grid.DoubleClick+=(o,e)=>{
   if(!all.Checked||grid.SelectedItems.Count!=1||fetching||starterActive)return;
   var row=(ListViewItem)grid.SelectedItems[0].Clone();
   uint target=(uint)row.Tag;
   gen.Checked=true;shiny.SelectedIndex=4;
   row.Text=idDistance(0,target).ToString();
   row.SubItems[4].Text=loaded&&data[1]!=0?labels[ShinyType(Convert.ToUInt32(row.SubItems[1].Text,16),data[1])]:"—";
   grid.Items.Add(row);row.Selected=true;
   note.Text=loaded?"距当前 "+idDistance(data[0],target)+" 推进":"已定位目标";
  };
  run.Click+=(o,e)=>{
   if(!starterActive&&(!NativeRunning||!loaded||data[1]==0)){note.Text="尚未读取游戏 ID";return;}
   if(!starterActive&&(busy||grid.SelectedItems.Count!=1||(known&&trainer!=data[1]))){note.Text="请读取当前游戏并选择目标。";return;}
   try{
    if(!starterActive){
     uint remaining=idDistance(data[0],(uint)grid.SelectedItems[0].Tag);
     if(remaining>1000000){note.Text="目标距当前 "+remaining+" 推进，自动确认范围为 100 万。";return;}
    }
    string path=Path.Combine(bridgeDir,"request");
    var choice=(Encounter)species.SelectedItem;
    int options=choice.Source*10000+(method.SelectedIndex==0?1000:4000)+keys[trigger.SelectedIndex];
    string command=starterActive?"9 0 0 0 0":"7 "+grid.SelectedItems[0].Tag+" "+data[1]+" "+choice.Species+" "+options;
    File.WriteAllText(path+".tmp",command,Encoding.ASCII);File.Move(path+".tmp",path);
    starterActive=waitingReply=true;run.Text="停止并回退";note.Text="等待游戏响应";
   }catch(IOException ex){note.Text=ex.Message;}
  };
  f.FormClosing+=(o,e)=>{if(starterActive&&NativeRunning){e.Cancel=true;note.Text="请先停止自动确认。";}};
  f.Show();
 }
 void StarterProgress(int stage,long left){
  if(stage==7||stage==8||stage==10){
   starterStatus.Text=stage==7?"校准确认延迟":stage==8?"剩余推进 "+left:"核对 PID 与个体值";
   return;
  }
  starterActive=false;starterRun.Text="自动确认";
  starterStatus.Text=stage==11?"PID 与个体值已核对":stage==-3?"回退失败，请检查游戏":stage==-4?"目标过期或游戏状态不符":"已回退";
 }
}
