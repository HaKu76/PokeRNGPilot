using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public partial class Pilot {
 const int TrackerHeight=234;
 TeamPanel team;
 bool HasTracker(Form form){return team!=null&&!team.IsDisposed&&team.Parent==form;}
 void RefreshTrackerLayout(){
  if(layoutIds!=null)layoutIds();
  if(layoutStatic!=null)layoutStatic();
 }
 void FollowTracker(Form form){
  if(team==null||team.IsDisposed)return;
  form.Controls.Add(team);team.Dock=DockStyle.Bottom;team.BringToFront();
  RefreshTrackerLayout();
 }
 void CloseTracker(){
  if(team==null)return;
  team.Dispose();team=null;
  if(bridgeDir!=null)try{File.Delete(Path.Combine(bridgeDir,"team"));}catch(IOException){}
  RefreshTrackerLayout();
 }
 void ShowTracker(){
  if(team==null||team.IsDisposed){
   team=new TeamPanel();
   team.ClosePanel=CloseTracker;
   File.WriteAllText(Path.Combine(bridgeDir,"team"),"1");
  }
  var form=staticTools!=null&&!staticTools.IsDisposed&&staticTools.Visible?staticTools:automation;
  if(!form.Visible)form.Show();
  FollowTracker(form);form.WindowState=FormWindowState.Normal;form.Activate();
 }
 sealed class TeamPanel:Panel {
  public Action ClosePanel;
  static string Asset(string name){return Resource(@"assets\ironmon\"+name);}
  static string[] Names(string name){return File.ReadAllLines(Resource(@"assets\gen3\"+name+(UI.English?"_en":"_zh")+".txt"));}
  readonly string[] species=Names("species"),moves=Names("moves"),abilities=Names("abilities");
  readonly string[] stats=File.ReadAllLines(Asset("species.txt")),info=File.ReadAllLines(Asset("moves.txt"));
  readonly System.Drawing.Text.PrivateFontCollection fonts=new System.Drawing.Text.PrivateFontCollection();
  readonly System.Collections.Generic.Dictionary<int,Image> sprites=new System.Collections.Generic.Dictionary<int,Image>();
  readonly string[] types="NORMAL FIGHTING FLYING POISON GROUND ROCK BUG GHOST STEEL FIRE WATER GRASS ELECTRIC PSYCHIC ICE DRAGON DARK UNKNOWN".Split();
  readonly string[] typeNames=UI.T("一般 格斗 飞行 毒 地面 岩石 虫 幽灵 钢 火 水 草 电 超能力 冰 龙 恶 未知",
   "Normal Fighting Flying Poison Ground Rock Bug Ghost Steel Fire Water Grass Electric Psychic Ice Dragon Dark Unknown").Split();
  readonly string[] colors="C5C2B9 FF896C B2C1FF DC94FF F1CC87 D4B76B C7DB68 BD9BF7 CADAE7 FF8866 76BFFF 83E398 FFE470 FF8EBD 93ECEB B39AFF C5AAA1 C5C5C5".Split();
  readonly long[][] slots=new long[7][];
  readonly Image[] badges=new Image[16];
  readonly ToolTip tip=new ToolTip();
  int pick,mask,lead=-1,detail=-1;
  string last;
  public TeamPanel(){
   ResizeRedraw=true;
   fonts.AddFontFile(Asset("fusion-pixel-12px-monospaced-zh_hans.ttf"));
   DoubleBuffered=true;BackColor=Color.FromArgb(26,28,36);
   Size=new Size(328,TrackerHeight);
   for(int i=0;i<16;i++)badges[i]=Image.FromFile(Asset("RSE_badge"+(i%8+1)+(i<8?"_OFF":"")+".png"));
   MouseMove+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    string msg=hit==8?UI.T("关闭","Close"):hit==6?UI.T("对手","Opponent"):hit>=10?UI.T("查看招式","Move details"):"";
    if(tip.GetToolTip(this)!=msg)tip.SetToolTip(this,msg);
   };
   MouseDown+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    if(hit==8){ClosePanel();return;}
    if(hit<0)return;
    if(hit>=10)detail=detail==hit-10?-1:hit-10;
    else{pick=hit;detail=-1;}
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
   if(slots[pick]!=null&&y>=131&&y<211){
    int i=(y-131)/20;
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
   int active,bits;
   if(flags.Length!=2||!int.TryParse(flags[0],out active)||!int.TryParse(flags[1],out bits))return;
   mask=bits;
   for(int i=0;i<7;i++){
    var parts=data[2+i].Split(' ');slots[i]=null;
    if(parts.Length!=20)continue;
    var a=Array.ConvertAll(parts,long.Parse);
    if(a[0]>0&&a[0]<=411&&stats[a[0]-1]!="0"&&a[4]>0&&a[10]<=a[4])slots[i]=a;
   }
   if(active!=lead&&active>=0&&active<6&&slots[active]!=null){pick=active;detail=-1;}
   lead=active;last=key;
   if(slots[pick]==null){pick=Math.Max(0,Array.FindIndex(slots,v=>v!=null));detail=-1;}
   Invalidate();
  }
  void Sprite(Graphics g,int id,int x,int y,int size){
   Image icon;
   if(!sprites.TryGetValue(id,out icon))sprites[id]=icon=Image.FromFile(Asset(id+".gif"));
   g.DrawImage(icon,x,y,size,size);
  }
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
   g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
   g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
   using(var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var title=new Font(fonts.Families[0],24,FontStyle.Regular,GraphicsUnit.Pixel)){
    Action<int,int,int,int,string> box=(x,y,width,h,c)=>{using(var b=new SolidBrush(ColorTranslator.FromHtml("#"+c)))g.FillRectangle(b,x,y,width,h);};
    Action<string,int,int,string> label=(s,x,y,c)=>{using(var b=new SolidBrush(ColorTranslator.FromHtml("#"+c)))g.DrawString(s,font,b,x,y,StringFormat.GenericTypographic);};
    const string white="F8F9FC",dim="B6BDCA",green="74E4BF";
    int w=Width;
    for(int i=0;i<6;i++){
     box(i*33,0,32,32,pick==i?"414956":"262B34");
     if(slots[i]!=null)Sprite(g,(int)slots[i][0],i*33,0,32);
     if(i==pick)box(i*33,30,32,2,green);
    }
    box(198,0,w-230,32,pick==6?"613B44":"262B34");
    label(UI.T("对手","Foe"),198+(w-230-24)/2,10,slots[6]==null?"858998":"FF9393");
    label("×",w-21,10,dim);
    for(int i=0;i<8;i++)g.DrawImage(badges[i+(((mask>>i)&1)*8)],(w-232)/2+i*29,213,20,20);
    var a=slots[pick];
    if(a==null){label(UI.T("等待队伍数据","Waiting for party"),w/2-54,110,dim);return;}
    var meta=Array.ConvertAll(stats[a[0]-1].Split(),int.Parse);
    int split=w-105;
    Sprite(g,(int)a[0],1,34,52);
    label(species[meta[0]-1],54,41,white);
    label("Lv."+a[2],split-49,41,dim);
    label("HP "+a[10]+"/"+a[4],54,60,white);
    double hp=(double)a[10]/a[4];box(54,77,split-64,4,"393E49");box(54,77,(int)((split-64)*hp),4,hp>.5?green:hp>.2?"FFD55F":"FF7777");
    label(abilities[meta[4+a[11]]-1],9,92,green);
    label(natures[a[1]%25],split-78,92,dim);
    label(typeNames[meta[2]],9,111,colors[meta[2]]);
    if(meta[2]!=meta[3])label(typeNames[meta[3]],split-78,111,colors[meta[3]]);
    box(split,34,w-split,96,"252934");
    var names=UI.English?"HP ATK DEF SPA SPD SPE".Split():"HP 攻击 防御 特攻 特防 速度".Split();
    int nature=(int)(a[1]%25),up=nature/5,down=nature%5;
    int[] order={-1,0,1,3,4,2};
    for(int i=0;i<6;i++){
     int y=37+15*i;
     label(names[i],split+5,y,up==down?dim:order[i]==up?"FF9393":order[i]==down?"8CBEFF":dim);
     label(a[4+i].ToString(),split+39,y,white);
     label(((a[3]>>(new[]{0,5,10,20,25,15}[i]))&31).ToString(),split+77,y,green);
    }
    for(int i=0;i<4;i++){
     int m=(int)a[12+i*2],y=134+20*i;
     if(m<1||m>info.Length){if(detail==i)detail=-1;continue;}
     var move=info[m-1].Split();
     int type=Array.IndexOf(types,move[0]);
     if(type<0)type=types.Length-1;
     string color=colors[type];
     if(detail==i){
      box(0,131,w,80,"282E39");
      label(moves[m],9,140,color);label(typeNames[type],w-100,140,color);
      label("PP "+a[13+2*i]+"    "+UI.T("基础 PP ","Base PP ")+move[2],9,163,white);
      label(UI.T("威力 ","Power ")+move[1]+"    "+UI.T("命中 ","Accuracy ")+(move[3]=="0"?"-":move[3]),9,186,dim);
      label(UI.T("返回","Back"),w-49,186,green);break;
     }
     if(i%2==0)box(0,y-3,w,20,"242733");
     label(moves[m],9,y,color);
     label("PP "+a[13+2*i],w-171,y,white);
     label(UI.T("威 ","Pow ")+(move[1]=="0"?"-":move[1]),w-121,y,dim);
     label(UI.T("命 ","Acc ")+(move[3]=="0"?"-":move[3]),w-54,y,dim);
    }
   }
  }
 }
}
