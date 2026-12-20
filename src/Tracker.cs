using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public partial class Pilot {
 const int TrackerHeight=234;
 TeamPanel team;
 Form trackerHost;
 bool HasTracker(Form form){return team!=null&&!team.IsDisposed&&team.Parent==form;}
 void RefreshTrackerLayout(){
  if(field!=null&&!field.IsDisposed)field.LayoutSteps();
  if(layoutIds!=null)layoutIds();
  if(layoutStatic!=null)layoutStatic();
 }
 void FollowTracker(Form form){
  if(team==null||team.IsDisposed)return;
  if(trackerHost!=null)trackerHost.Hide();
  team.Dock=DockStyle.Bottom;team.Height=TrackerHeight;
  form.Controls.Add(team);team.BringToFront();
  RefreshTrackerLayout();
 }
 void CloseTracker(){
  if(team==null)return;
  team.Dispose();team=null;
  if(trackerHost!=null){var host=trackerHost;trackerHost=null;host.Dispose();}
  if(bridgeDir!=null)try{File.Delete(Path.Combine(bridgeDir,"team"));}catch(IOException){}
  RefreshTrackerLayout();
 }
 void ShowTracker(){
  if(team==null||team.IsDisposed){
   team=new TeamPanel(romCode);
   team.ClosePanel=CloseTracker;
   File.WriteAllText(Path.Combine(bridgeDir,"team"),"1");
  }
  foreach(var form in new[]{battle==null?null:battle.Steps,field==null?null:field.Steps,staticTools,
                            pairs==null?null:pairs.Steps,automation}){
   if(form==null||form.IsDisposed||!form.Visible)continue;
   FollowTracker(form);form.WindowState=FormWindowState.Normal;form.Activate();return;
  }
  if(trackerHost==null||trackerHost.IsDisposed){
   trackerHost=new Form{Text="Ironmon Tracker",Icon=Icon,ClientSize=new Size(328,TrackerHeight),
     FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,BackColor=team.BackColor};
   trackerHost.FormClosed+=(o,e)=>{
    if(trackerHost==o){trackerHost=null;CloseTracker();}
   };
   Attach(trackerHost);
  }
  team.Dock=DockStyle.Fill;trackerHost.Controls.Add(team);
  if(!trackerHost.Visible)trackerHost.Show();
  trackerHost.WindowState=FormWindowState.Normal;DockVisible();trackerHost.Activate();
 }
 internal sealed class TeamPanel:Panel {
  public Action ClosePanel;
  static string Asset(string name){return Resource(@"assets\ironmon\"+name);}
  static string[] Names(string name){return File.ReadAllLines(Resource(@"assets\gen3\"+name+(UI.English?"_en":"_zh")+".txt"));}
  readonly string[] species=Names("species"),moves=Names("moves"),abilities=Names("abilities");
  readonly string[] stats,info,items;
  readonly bool ds;
  readonly int[] icons;
  readonly int generation;
  long[] bag;
  bool bagOpen,showIV=true;
  int bagPage;
  const int MovesY=150,Footer=214;
  readonly System.Drawing.Text.PrivateFontCollection fonts=new System.Drawing.Text.PrivateFontCollection();
  readonly System.Collections.Generic.Dictionary<int,Image> sprites=new System.Collections.Generic.Dictionary<int,Image>();
  readonly string[] types="NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK FAIRY UNKNOWN".Split();
  readonly string[] typeNames=UI.T("一般 格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶 妖精 未知",
   "Normal Fighting Flying Poison Ground Rock Bug Ghost Steel Fire Water Grass Electric Psychic Ice Dragon Dark Fairy Unknown").Split();
  readonly string[] colors="C5C2B9 FF896C B2C1FF DC94FF F1CC87 D4B76B C7DB68 BD9BF7 CADAE7 FF8866 76BFFF 83E398 FFE470 FF8EBD 93ECEB B39AFF C5AAA1 FFA4D3 C5C5C5".Split();
  readonly long[][] slots=new long[7][];
  readonly Image[] badges=new Image[16];
  readonly ToolTip tip=new ToolTip();
  int pick,mask,lead=-1,detail=-1;
  string last;
  public TeamPanel(string code){
   string group=code.Substring(0,3);
   generation="EKJ EK2 ECR ECL".Contains(group)?6:"BND BNE A2A A2B".Contains(group)?7:group.StartsWith("IR")?5:"ADA APA CPU IPG IPK".Contains(group)?4:3;
   ds=generation!=3;
   string suffix=ds?generation.ToString():"";
   stats=File.ReadAllLines(Asset("species"+suffix+".txt"));
   info=File.ReadAllLines(Asset("moves"+suffix+".txt"));
   items=File.ReadAllLines(Asset((ds?"items":"items3")+(UI.English?"_en":"_zh")+".txt"));
   icons=new int[808];
   var original=File.ReadAllLines(Asset("species.txt"));
   for(int i=0;i<original.Length;i++)if(original[i]!="0")icons[int.Parse(original[i].Split()[0])]=i+1;
   string set=group=="BPR"||group=="BPG"?"FRLG":generation==4?(group.StartsWith("IP")?"HGSS":"DPPT"):
    generation==5?(group=="IRE"||group=="IRD"?"BW2":"BW"):"RSE";
   ResizeRedraw=true;
   fonts.AddFontFile(Asset("fusion-pixel-12px-monospaced-zh_hans.ttf"));
   DoubleBuffered=true;BackColor=Color.FromArgb(17,17,19);
   Size=new Size(328,TrackerHeight);
   for(int i=0;i<16;i++)badges[i]=Image.FromFile(Asset(set+"_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   MouseMove+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    string msg=hit==7?UI.T("回复道具","Healing items"):hit==9?UI.T("切换个体值","Toggle IVs"):hit==8?UI.T("关闭","Close"):hit==6?UI.T("对手","Opponent"):hit>=10?UI.T("查看招式","Move details"):"";
    if(tip.GetToolTip(this)!=msg)tip.SetToolTip(this,msg);
   };
   MouseDown+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    if(hit==8){ClosePanel();return;}
    if(hit<0)return;
    if(hit==7){
     if(!bagOpen)bagPage=0;
     else if((bagPage+1)*6<bag[2]){bagPage++;Invalidate();return;}
     bagOpen=!bagOpen;
    }
    else if(hit==9)showIV=!showIV;
    else if(hit>=10)detail=detail==hit-10?-1:hit-10;
    else{pick=hit;detail=-1;bagOpen=false;}
    Invalidate();
   };
  }
  int Hit(int x,int y){
   if(y<33){
    if(x>=Width-26)return 8;
    if(x<0)return -1;
    int n=x<198?x/33:6;
    return slots[n]!=null?n:-1;
   }
   if(slots[pick]==null)return -1;
   if(bagOpen)return 7;
   if(x>=Width-(showIV?96:73)&&y<134)return 9;
   if(y>=111&&y<134&&bag!=null&&bag[2]>0&&pick!=6)return 7;
   if(y>=MovesY&&y<Footer){
    int i=(y-MovesY)/16;
    if(detail>=0)return detail+10;
    if(slots[pick][12+2*i]>0)return 10+i;
   }
   return -1;
  }
  protected override void Dispose(bool disposing){
   if(disposing){tip.Dispose();foreach(var v in sprites.Values)v.Dispose();foreach(var b in badges)if(b!=null)b.Dispose();fonts.Dispose();}
   base.Dispose(disposing);
  }
  public void UpdateTeam(string[] data){
   if(data.Length<10)return;
   string key=String.Join("|",data,2,8);if(last==key)return;
   var flags=data[9].Split(' ');
   long[] dataFlags;
   if(!Numbers(flags,out dataFlags)||flags.Length<2||dataFlags[0]<-1||dataFlags[0]>5)return;
   int active=(int)dataFlags[0];
   mask=(int)dataFlags[1];
   bag=flags.Length>=3&&dataFlags[2]>=0&&dataFlags[2]<=100&&flags.Length==3+3*dataFlags[2]?dataFlags:null;
   if(bag==null||bagPage*6>=bag[2])bagOpen=false;
   for(int i=0;i<7;i++){
    var parts=data[2+i].Split(' ');slots[i]=null;
    long[] a;
    if(parts.Length<20||!Numbers(parts,out a))continue;
    if(a[0]<=0||a[0]>stats.Length||stats[a[0]-1]=="0"||a[4]<=0||a[10]>a[4]||a[1]<0||
       a[2]<1||a[2]>100||a[11]<0||a[11]>(ds?abilities.Length:1))continue;
    slots[i]=a;
   }
   if(active!=lead&&active>=0&&active<6&&slots[active]!=null){pick=active;detail=-1;}
   lead=active;last=key;
   if(slots[pick]==null){pick=Math.Max(0,Array.FindIndex(slots,v=>v!=null));detail=-1;}
   Invalidate();
  }
  static bool Numbers(string[] fields,out long[] values){
   values=new long[fields.Length];
   for(int i=0;i<fields.Length;i++)if(!long.TryParse(fields[i],out values[i]))return false;
   return true;
  }
  void Sprite(Graphics g,int id,int x,int y,int size){
   Image icon;
   if(!sprites.TryGetValue(id,out icon)){
    int local=ds?icons[id]:id;
    string path=Asset(local>0?local+".gif":@"nds\"+id+".png");
    if(!File.Exists(path)){
     using(var brush=new SolidBrush(Color.White))g.DrawString(id.ToString(),Font,brush,x+4,y+8);
     return;
    }
    sprites[id]=icon=Image.FromFile(path);
   }
   g.DrawImage(icon,x,y,size,size);
  }
  string Item(long id){return id<=0?"—":id<items.Length?items[id]:"#"+id;}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
   g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
   g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
   using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var rule=new Pen(Color.FromArgb(151,151,156))){
    Action<int,int,int,int,string> box=(x,y,width,h,c)=>{using(var b=new SolidBrush(ColorTranslator.FromHtml("#"+c)))g.FillRectangle(b,x,y,width,h);};
    Action<string,int,int,string> label=(s,x,y,c)=>{using(var b=new SolidBrush(ColorTranslator.FromHtml("#"+c)))g.DrawString(s,font,b,x,y,StringFormat.GenericTypographic);};
    const string white="FFFFFF",dim="B9B9C0",green="7CF65A",gold="FFE464",red="FF6161";
    int w=Width,split=w-(showIV?96:73);
    for(int i=0;i<6;i++){
     box(i*33,0,32,32,pick==i?"41414A":"232326");
     if(slots[i]!=null)Sprite(g,(int)slots[i][0],i*33,0,32);
    }
    box(198,0,w-230,32,pick==6?"613B44":"232326");
    label(UI.T("对手","Foe"),198+(w-230-24)/2,10,slots[6]==null?"858998":"FF9393");
    label("×",w-21,10,dim);
    var a=slots[pick];
    if(a==null){label(UI.T("等待队伍数据","Waiting for party"),w/2-50,110,dim);return;}
    var meta=Array.ConvertAll(stats[a[0]-1].Split(),int.Parse);
    int nature=a.Length>22&&a[22]>=0&&a[22]<25?(int)a[22]:(int)(a[1]%25);
    if(bagOpen){
     label(UI.T("回复道具","Healing items"),12,44,green);
     for(int i=0;i<6&&bagPage*6+i<bag[2];i++){
      int at=3+(bagPage*6+i)*3,y=69+i*21;
      label(Item(bag[at]),12,y,white);
      long v=bag[at+2];
      label(v>0?v+" HP":(-v*12.5)+"%",w-134,y,green);
      label("× "+bag[at+1],w-64,y,white);
     }
     label((bagPage+1)*6<bag[2]?UI.T("下一页","Next"):UI.T("返回","Back"),w-58,210,gold);
     return;
    }
    box(5,34,w-10,100,"212123");
    g.DrawRectangle(rule,5,34,w-11,100);
    g.DrawLine(rule,split,34,split,134);
    g.DrawLine(rule,5,110,split,110);
    Sprite(g,(int)a[0],9,34,48);
    label(species[meta[0]-1],63,38,white);
    label("HP "+a[10]+"/"+a[4],63,52,a[10]*5<=a[4]?red:white);
    label("Lv."+a[2]+"  "+natures[nature],63,66,white);
    if(a.Length>20)label(Item(a[20]),63,80,gold);
    int ability=ds?(int)a[11]:meta[4+a[11]];
    if(ability>0&&ability<=abilities.Length)label(abilities[ability-1],63,94,gold);
    for(int i=0;i<(meta[2]==meta[3]?1:2);i++){
     int type=meta[2+i],y=81+14*i;
     box(8,y,52,13,colors[type]);string name=typeNames[type];
     label(name,34-name.Length*(UI.English?3:6),y,"121212");
    }
    if(bag!=null&&pick!=6){
     double heal=0;long count=0;
     for(int i=3;i<bag.Length;i+=3){
      long value=bag[i+2];count+=bag[i+1];
      heal+=bag[i+1]*(value<0?-value*12.5:Math.Min(100.0,value*100.0/a[4]));
     }
     label(UI.T("背包回复 ","Heals ")+(int)heal+"% ("+count+")",10,116,green);
    }else label("PID "+a[1].ToString("X8"),10,116,dim);
    if(a.Length>21&&a[21]>0)label((a[21]&15)>0?"PKRS":UI.T("痊愈","Cured"),split-38,116,(a[21]&15)>0?red:dim);
    var names=UI.English?"HP ATK DEF SPA SPD SPE BST".Split():"HP 攻击 防御 特攻 特防 速度 总和".Split();
    int up=nature/5,down=nature%5;
    int[] order={-1,0,1,3,4,2,-1},shifts={0,5,10,20,25,15};
    for(int i=0;i<7;i++){
     int y=36+14*i;
     string c=up==down?white:order[i]==up?green:order[i]==down?red:white;
     label(names[i],split+5,y,c);
     string value=i==6?meta[1].ToString():a[4+i].ToString();
     label(value,split+58-6*value.Length,y,c);
     if(showIV)label(i==6?"IV":((a[3]>>shifts[i])&31).ToString(),split+72,y,dim);
    }
    label(UI.T("招式","Move"),9,136,white);
    label("PP",w-143,136,white);label(UI.T("威力","Pow"),w-92,136,white);label(UI.T("命中","Acc"),w-41,136,white);
    box(5,MovesY,w-10,64,"212123");g.DrawRectangle(rule,5,MovesY,w-11,64);
    for(int i=0;i<4;i++){
     int m=(int)a[12+i*2],y=MovesY+2+16*i;
     if(m<1||m>info.Length||m>=moves.Length){if(detail==i)detail=-1;continue;}
     var move=info[m-1].Split();
     int type=Array.IndexOf(types,move[0]);
     if(type<0)type=types.Length-1;
     string color=colors[type];
     if(detail==i){
      box(6,MovesY+1,w-12,63,"212123");
      label(moves[m],9,157,color);label(typeNames[type],w-100,157,color);
      label("PP "+a[13+2*i]+"    "+UI.T("基础 PP ","Base PP ")+move[2],9,176,white);
      label(UI.T("威力 ","Power ")+move[1]+"    "+UI.T("命中 ","Accuracy ")+(move[3]=="0"?"-":move[3]),9,195,dim);
      label(UI.T("返回","Back"),w-49,195,green);break;
     }
     label(moves[m],9,y,color);
     label(a[13+2*i].ToString(),w-143,y,white);
     label(move[1]=="0"?"-":move[1],w-92,y,white);
     label(move[3]=="0"?"-":move[3],w-41,y,white);
    }
    if(mask>=0)for(int i=0;i<8;i++)g.DrawImage(badges[i+(((mask>>i)&1)*8)],(w-232)/2+i*29,215,18,18);
    else label("IV  "+String.Join("  ",Array.ConvertAll(shifts,n=>((a[3]>>n)&31).ToString())),9,217,dim);
   }
  }
 }
}
