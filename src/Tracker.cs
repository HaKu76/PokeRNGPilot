using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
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
  bool bagOpen,statsOpen;
  enum ViewPage { Home, Menu, Profile, Defense, Coverage, Party, History, Seen, Notes, Battle, Map }
  ViewPage page;
  bool hoenn,kanto;
  int[] mapInfo;
  static Point[] route119;
  string MapTitle{get{return hoenn?UI.T("游走与丑丑鱼","Roamer and Feebas"):UI.T("游走位置","Roamer");}}
  void DrawMap(Action<string,int,int,string> label,int w){
   const string gold="FFE464",white="FFFFFF",green="7CF65A",dim="B9B9C0";
   if(mapInfo==null){label(UI.T("等待地图数据","Waiting for map"),12,48,dim);return;}
   int[] m=mapInfo;
   int id=Array.IndexOf(icons,m[0]);
   if(m[0]<=0||id<=0||id>species.Length)label(UI.T("暂无游走宝可梦","No active roamer"),12,44,dim);
   else{
    int route=(m[1]>>8)+(hoenn?85:-18);
    string location=(m[1]&255)==0&&route>=(hoenn?101:1)&&route<=(hoenn?134:25)?
     UI.T(route+"号道路","Route "+route):UI.T("地图 ","Map ")+m[1].ToString("X4");
    label(species[id-1]+"   Lv."+m[3]+"    HP "+m[4],12,42,gold);
    label(location+(m[1]==m[2]?UI.T("   与你同处一地","   Here"):""),12,62,m[1]==m[2]?green:white);
   }
   if(!hoenn||m[5]<0)return;
   if(route119==null)route119=Array.ConvertAll(File.ReadAllLines(Resource(@"assets\gen3\route119.txt")),line=>{
    var xy=line.Split(' ');return new Point(int.Parse(xy[0]),int.Parse(xy[1]));
   });
   label(UI.T("119号道路   丑丑鱼","Route 119   Feebas")+"    "+m[5].ToString("X4"),12,89,gold);
   uint seed=(uint)m[5];int[] ids=new int[6];
   for(int i=0;i<6;){
    seed=unchecked(seed*0x41c64e6du+0x3039u);
    int n=(int)(seed>>16)%447;if(n==0)n=447;
    if(n>=4)ids[i++]=n;
   }
   Array.Sort(ids);
   for(int i=0;i<6;i++){
    var pos=route119[ids[i]-1];int dx=pos.X-m[6],dy=pos.Y-m[7];
    string arrow=Math.Abs(dx)+Math.Abs(dy)!=1?"":dx==1?"→":dx==-1?"←":dy==1?"↓":"↑";
    label("#"+ids[i]+"  ("+pos.X+","+pos.Y+") "+arrow,12+i%2*(w/2),113+i/2*22,arrow==""?white:green);
   }
   label(m[6]<0?UI.T("前往119号道路查看位置","Go to Route 119"):UI.T("当前位置  ","Position  ")+m[6]+", "+m[7],12,188,white);
  }
  readonly string[] pages=UI.English?new[]{"Summary","IVs and EVs","Defenses","Coverage","Party","Moves","Move history","Seen","Notes","Battle"}:
   new[]{"宝可梦资料","个体值与努力值","属性防御","招式打击面","队伍总览","返回招式","招式记录","遇见记录","笔记","战斗详情"};
  // PokeAPI type_efficacy, attack rows in National type order.
  static readonly string[] matchup={
   "11111h10h111111111","21hh12h021111h212h","12111h21h112h11111","111hhh1h0112111112","110212h1221h211111","1h21h121h211112111","1hhh111hhh1212112h","0111111211111211h1","11111211hhh1h12112","11111h212hh2112h11","1111221112hh111h11","11hh22h1hh2h111h11","11210111112hh11h11","12121111h1111h1101","11212111hhh211h211","11111111h111111210","1h11111211111211hh","121h1111hh11111221"
  };
  double Factor(int attack,int defense){
   if(attack<0||attack>=18||defense<0||defense>=18)return 1;
   if(generation<6&&defense==8&&(attack==7||attack==16))return 0.5;
   char v=matchup[attack][defense];
   return v=='h'?0.5:v-'0';
  }
  int MoveType(int id,long[] mon){
   if(id<=0||id>info.Length)return -1;
   var move=info[id-1].Split();
   if(id==237){
    int bits=0;
    for(int j=0;j<6;j++)bits|=(int)((mon[3]>>(j*5))&1)<<j;
    return 1+bits*15/63;
   }
   int power;
   return int.TryParse(move[1],out power)&&power>0?Array.IndexOf(types,move[0]):-1;
  }
  static int Effort(long[] a){
   int total=0;
   for(int i=23;i<29;i++)total+=(int)a[i];
   return total;
  }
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
  int pick,mask,lead=-1,detail=-1,hover=-1;
  string last;
  readonly string notesDir;
  readonly Dictionary<string,List<string>> history=new Dictionary<string,List<string>>();
  readonly List<string> seen=new List<string>();
  readonly HashSet<string> encountered=new HashSet<string>();
  int scroll;
  bool IsShiny(long[] mon){
   if(mon==null||mon.Length<30)return false;
   long xor=mon[1]^mon[29];
   return ((xor^(xor>>16))&65535)<(generation>=6?16:8);
  }
  string Identity(long[] mon){return mon[0]+"-"+mon[1].ToString("X8");}
  string NoteFile(long[] mon){return Path.Combine(notesDir,mon[0]+".txt");}
  string ReadNote(long[] mon){
   try{var file=NoteFile(mon);return File.Exists(file)?File.ReadAllText(file):"";}
   catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}
  }
  string note="",noteKey;
  void EditNote(long[] mon){
   using(var editor=new Form{Text=pages[8]+"   "+species[int.Parse(stats[mon[0]-1].Split()[0])-1],
     Font=Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(348,190)}){
    var input=new TextBox{Multiline=true,MaxLength=256,ScrollBars=ScrollBars.Vertical,Text=ReadNote(mon),Dock=DockStyle.Fill};
    var save=new Button{Text=UI.T("保存","Save"),Dock=DockStyle.Bottom,Height=36,DialogResult=DialogResult.OK};
    UI.PrimaryButton(save);editor.Controls.Add(input);editor.Controls.Add(save);
    if(editor.ShowDialog(this)!=DialogResult.OK)return;
    try{Directory.CreateDirectory(notesDir);File.WriteAllText(NoteFile(mon),input.Text);noteKey=null;}
    catch(IOException ex){MessageBox.Show(ex.Message);}
    catch(UnauthorizedAccessException ex){MessageBox.Show(ex.Message);}
   }
  }
  void Observe(long[] mon,bool foe){
   string id=Identity(mon);
   List<string> events;
   if(!history.TryGetValue(id,out events))history[id]=events=new List<string>();
   if(foe&&encountered.Add(id)){
    int dex=int.Parse(stats[mon[0]-1].Split()[0]);
    seen.Add("Lv."+mon[2]+"   "+species[dex-1]+"    "+mon[1].ToString("X8"));
   }
   for(int i=12;i<20;i+=2){
    int m=(int)mon[i];if(m<=0||m>=moves.Length)continue;
    if(!events.Exists(line=>line.EndsWith("  "+moves[m],StringComparison.Ordinal)))events.Add("Lv."+mon[2]+"    "+moves[m]);
   }
  }
  public TeamPanel(string code){
   notesDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","notes",Path.GetFileName(code));
   string group=code.Substring(0,3);
   hoenn=group=="BPE"||group=="AXV"||group=="AXP";kanto=group=="BPR"||group=="BPG";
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
   MouseLeave+=(o,e)=>{hover=-1;Invalidate();};
   MouseMove+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    if(hit!=hover){hover=hit;Invalidate();}
    Cursor=hit<0?Cursors.Default:Cursors.Hand;
    string msg=hit==43?MapTitle:hit==40?UI.T("编辑笔记","Edit note"):hit==41?UI.T("上一页","Previous"):hit==42?UI.T("下一页","Next"):hit==15?UI.T("面板菜单","Menu"):hit>=20&&hit<30?pages[hit-20]:hit>=30?UI.T("查看队员","View member"):hit==16?UI.T("返回菜单","Back to menu"):hit==14?UI.T("返回招式","Back to moves"):hit==7?UI.T("回复道具","Healing items"):hit==9?UI.T("个体值与努力值","IVs and EVs"):hit==8?UI.T("关闭","Close"):hit==6?UI.T("对手","Opponent"):hit>=10?UI.T("查看招式","Move details"):"";
    if(tip.GetToolTip(this)!=msg)tip.SetToolTip(this,msg);
   };
   MouseDown+=(o,e)=>{
    int hit=Hit(e.X,e.Y);
    if(e.Button==MouseButtons.Right){
     page=ViewPage.Home;bagOpen=statsOpen=false;detail=-1;Invalidate();return;
    }
    if(e.Button!=MouseButtons.Left)return;
    if(hit==8){ClosePanel();return;}
    if(hit<0)return;
    if(hit==43){page=ViewPage.Map;Invalidate();return;}
    if(hit==40){EditNote(slots[pick]);Invalidate();return;}
    if(hit==41||hit==42){scroll=Math.Max(0,scroll+(hit==41?-6:6));Invalidate();return;}
    scroll=0;
    if(hit==15||hit==16||hit>=20&&hit<30){
     detail=-1;bagOpen=false;statsOpen=hit==21;
     if(hit==15)page=page==ViewPage.Menu?ViewPage.Home:ViewPage.Menu;
     else if(hit==16)page=ViewPage.Menu;
     else page=new[]{ViewPage.Profile,ViewPage.Home,ViewPage.Defense,ViewPage.Coverage,ViewPage.Party,ViewPage.Home,ViewPage.History,ViewPage.Seen,ViewPage.Notes,ViewPage.Battle}[hit-20];
     Invalidate();return;
    }
    if(hit>=30){hit-=30;page=ViewPage.Home;statsOpen=false;}
    if(hit==7){
     if(!bagOpen)bagPage=0;
     else if((bagPage+1)*6<bag[2]){bagPage++;Invalidate();return;}
     bagOpen=!bagOpen;
    }
    else if(hit==9){statsOpen=!statsOpen;detail=-1;}
    else if(hit==14)statsOpen=false;
    else if(hit>=10)detail=detail==hit-10?-1:hit-10;
    else{pick=hit;detail=-1;bagOpen=false;}
    Invalidate();
   };
  }
  int Hit(int x,int y){
   if(y<33){
    if(x>=Width-26)return 8;
    if(x<0)return -1;
    if(x>=Width-57)return slots[pick]!=null?15:-1;
    int n=x<198?x/33:6;
    return slots[n]!=null?n:-1;
   }
   if(slots[pick]==null)return -1;
   if(page==ViewPage.Menu){
    int column=x<Width/2?0:1;
    if(hoenn||kanto)return y>=198?43:y>=38?20+((y-38)/32)*2+column:15;
    return y>=39&&y<229?20+((y-39)/38)*2+column:15;
   }
   if(page==ViewPage.Notes&&y>=65)return 40;
   if((page==ViewPage.History||page==ViewPage.Seen)&&y>=201)return x<Width/2?41:42;
   if(page==ViewPage.Party&&y>=61&&y<229){
    int slot=(y-61)/28;
    if(slots[slot]!=null)return 30+slot;
   }
   if(page!=ViewPage.Home)return 16;
   if(bagOpen)return 7;
   if(x<61&&y<110)return y>=81?22:20;
   if(y>=Footer)return 24;
   if(x>=Width-122&&y<134)return 9;
   if(y>=111&&y<134&&bag!=null&&bag[2]>0&&pick!=6)return 7;
   if(y>=MovesY&&y<Footer){
    if(statsOpen)return 14;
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
   var loc=Array.Find(data,line=>line.StartsWith("map "));
   string key=String.Join("|",data,2,8)+loc;if(last==key)return;
   mapInfo=null;
   if(loc!=null){
    long[] map;
    if(Numbers(loc.Substring(4).Split(' '),out map)&&map.Length==8)mapInfo=Array.ConvertAll(map,v=>(int)v);
   }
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
    slots[i]=a;Observe(a,i==6);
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
    int w=Width,split=w-122;
    for(int i=0;i<6;i++){
     box(i*33,0,32,32,pick==i?"41414A":"232326");
     if(slots[i]!=null)Sprite(g,(int)slots[i][0],i*33,0,32);
    }
    box(198,0,w-256,32,pick==6?"613B44":"232326");
    label(IsShiny(slots[6])?UI.T("异色","★"):UI.T("对手","Foe"),198+(w-256-24)/2,10,slots[6]==null?"858998":IsShiny(slots[6])?gold:"FF9393");
    box(w-57,0,29,32,page==ViewPage.Menu||hover==15?"41414A":"232326");
    for(int i=0;i<3;i++)box(w-50,10+5*i,14,2,white);
    label("×",w-21,10,dim);
    var a=slots[pick];
    if(a==null){label(UI.T("等待队伍数据","Waiting for party"),w/2-50,110,dim);return;}
    var meta=Array.ConvertAll(stats[a[0]-1].Split(),int.Parse);
    int nature=a.Length>22&&a[22]>=0&&a[22]<25?(int)a[22]:(int)(a[1]%25);
    if(page==ViewPage.Map){DrawMap(label,w);return;}
    if(page==ViewPage.Menu){
     if(hoenn||kanto){
      box(6,198,w-12,28,hover==43?"41414A":"26262B");label(MapTitle,15,205,gold);
     }
     for(int i=0;i<pages.Length;i++){
      int x=6+i%2*(w/2),y=38+i/2*((hoenn||kanto)?32:38);
      box(x,y,w/2-12,(hoenn||kanto)?29:34,hover==20+i?"41414A":"26262B");
      label(pages[i],x+9,y+10,white);
      label(">",x+w/2-25,y+10,gold);
     }
     return;
    }
    if(page==ViewPage.History||page==ViewPage.Seen){
     bool movesPage=page==ViewPage.History;
     var entries=movesPage?history[Identity(a)]:seen;
     scroll=Math.Min(scroll,Math.Max(0,entries.Count-1)/6*6);
     label((movesPage?species[meta[0]-1]+"   "+pages[6]:pages[7])+"    "+entries.Count,10,42,gold);
     for(int i=0;i<6&&i+scroll<entries.Count;i++)label(entries[entries.Count-1-scroll-i],10,66+i*22,white);
     if(entries.Count==0)label(UI.T("暂无记录","No records yet"),10,68,dim);
     label(UI.T("< 上一页","< Previous"),10,210,scroll==0?dim:white);
     label(UI.T("下一页 >","Next >"),w-76,210,scroll+6>=entries.Count?dim:white);return;
    }
    if(page==ViewPage.Notes){
     if(noteKey!=Identity(a)){noteKey=Identity(a);note=ReadNote(a);}
     label(species[meta[0]-1]+"   "+pages[8],10,42,gold);
     box(7,64,w-14,162,hover==40?"313138":"232326");
     g.DrawString(note,font,Brushes.White,new RectangleF(13,70,w-26,128));
     label(UI.T("编辑笔记","Edit note"),12,205,green);return;
    }
    if(page==ViewPage.Battle){
     label(pages[9],10,42,gold);
     int own=lead>=0&&lead<6?lead:0;
     for(int side=0;side<2;side++){
      var mon=slots[side==0?own:6];int col=10+side*w/2;
      if(mon==null){label("—",col,70,dim);continue;}
      int dex=int.Parse(stats[mon[0]-1].Split()[0]);
      label(species[dex-1]+" Lv."+mon[2],col,68,IsShiny(mon)?gold:white);
      if(IsShiny(mon))label(UI.T("异色","Shiny"),col+w/2-50,88,gold);
      label("HP "+mon[10]+"/"+mon[4],col,88,green);
      for(int i=0;i<4;i++){
       int m=(int)mon[12+2*i];if(m<=0||m>=moves.Length)continue;
       int type=MoveType(m,mon);
       label(moves[m]+" "+mon[13+2*i],col,115+i*25,type>=0&&type<colors.Length?colors[type]:dim);
      }
     }
     return;
    }
    if(page!=ViewPage.Home){
     label(page==ViewPage.Party?pages[4]:species[meta[0]-1]+"   "+pages[page==ViewPage.Profile?0:page==ViewPage.Defense?2:3],9,41,white);
     label(UI.T("返回","Back"),w-44,41,gold);
     if(page==ViewPage.Party){
      for(int i=0;i<6;i++){
       int top=61+i*28;var mon=slots[i];
       box(5,top,w-10,27,pick==i||hover==30+i?"34343A":"212123");
       if(mon==null)continue;
       var data=stats[mon[0]-1].Split();
       Sprite(g,(int)mon[0],8,top,26);
       label((IsShiny(mon)?"★ ":"")+species[int.Parse(data[0])-1],38,top+7,IsShiny(mon)?gold:white);
       label("Lv."+mon[2],w-157,top+7,dim);
       label(mon[10]+"/"+mon[4],w-107,top+7,white);
       int width=(int)(48*mon[10]/mon[4]);
       box(w-61,top+11,48,5,"111113");
       if(width>0)box(w-61,top+11,width,5,width<10?red:width<24?gold:green);
      }
     }else if(page==ViewPage.Profile){
      Sprite(g,(int)a[0],10,60,52);
      label("No."+meta[0].ToString("D3")+"   Lv."+a[2]+"   "+natures[nature],68,67,white);
      label("PID  "+a[1].ToString("X8"),68,88,dim);
      int skill=ds?(int)a[11]:meta[4+a[11]];
      int bits=0,strength=0;
      for(int i=0;i<6;i++){
       bits|=(int)((a[3]>>(5*i))&1)<<i;
       strength|=(int)((a[3]>>(5*i+1))&1)<<i;
      }
      string[] captions=UI.T("特性 携带道具 觉醒力量 种族值总和 努力值合计","Ability Item HiddenPower BST EVs").Split();
      string[] values={skill>0&&skill<=abilities.Length?abilities[skill-1]:"-",a.Length>20?Item(a[20]):"-",
       typeNames[1+bits*15/63]+"  "+(generation>=6?60:30+strength*40/63),meta[1].ToString(),a.Length>=29?Effort(a)+" / 510":"-"};
      for(int i=0;i<5;i++){label(captions[i],12,118+i*22,dim);label(values[i],110,118+i*22,white);}
     }else{
      bool defense=page==ViewPage.Defense;
      var attacks=new int[4];
      for(int i=0;i<4;i++)attacks[i]=MoveType((int)a[12+i*2],a);
      for(int i=0;i<(generation<6?17:18);i++){
       double factor=0;
       if(defense)factor=Factor(i,meta[2])*(meta[2]==meta[3]?1:Factor(i,meta[3]));
       else foreach(int attack in attacks)if(attack>=0)factor=Math.Max(factor,Factor(attack,i));
       int x=6+i%3*(w/3),y=65+i/3*24;
       box(x,y,w/3-8,22,"212123");
       label(typeNames[i],x+3,y+5,colors[i]);
       label(!defense&&Array.TrueForAll(attacks,v=>v<0)?"-":factor==0.25?"¼":factor==0.5?"½":factor+"x",x+w/3-30,y+5,
        factor==1?dim:(factor>1)==defense?red:green);
      }
      label(defense?UI.T("属性倍率，不计特性","Type matchups before abilities"):UI.T("攻击招式对单属性的最高倍率","Best move type vs. each single type"),9,214,dim);
     }
     return;
    }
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
    label(species[meta[0]-1],63,38,IsShiny(a)?gold:white);
    if(IsShiny(a))label("★",8,38,gold);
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
    if(a.Length>21&&a[21]>0)label((a[21]&15)>0?UI.T("宝可病毒","Pokérus"):UI.T("已痊愈","Cured"),split-54,116,(a[21]&15)>0?red:dim);
    var names=UI.English?"HP ATK DEF SPA SPD SPE BST".Split():"HP 攻击 防御 特攻 特防 速度 总和".Split();
    int up=nature/5,down=nature%5;
    int[] order={-1,0,1,3,4,2,-1},shifts={0,5,10,20,25,15};
    for(int i=0;i<7;i++){
     int y=36+14*i;
     string c=up==down?white:order[i]==up?green:order[i]==down?red:white;
     label(names[i],split+5,y,c);
     string value=i==6?meta[1].ToString():a[4+i].ToString();
     label(value,split+58-6*value.Length,y,c);
     string iv=i==6?"IV":((a[3]>>shifts[i])&31).ToString();
     string ev=i==6?"EV":a.Length>=29?a[23+i].ToString():"-";
     label(iv,split+85-6*iv.Length,y,dim);
     label(ev,split+110-6*ev.Length,y,gold);
    }
    if(statsOpen){
     label(UI.T("能力值","Stats"),9,137,white);
     label(UI.T("返回","Back"),w-49,137,green);
     int total=0;
     for(int i=0;i<6;i++){
      label(names[i],88+35*i,153,dim);
      label(((a[3]>>shifts[i])&31).ToString(),88+35*i,169,white);
      label(a.Length>=29?a[23+i].ToString():"-",88+35*i,185,gold);
      if(a.Length>=29)total+=(int)a[23+i];
     }
     label(UI.T("个体值","IVs"),9,169,white);
     label(UI.T("努力值","EVs"),9,185,gold);
     label(a.Length>=29?UI.T("努力值合计 ","EV total ")+total+" / 510":UI.T("未读取努力值","EVs unavailable"),9,201,dim);
     label("PID "+a[1].ToString("X8"),9,218,dim);
     return;
    }
    label(UI.T("招式","Move"),9,136,white);
    label("PP",w-143,136,white);label(UI.T("威力","Pow"),w-92,136,white);label(UI.T("命中","Acc"),w-41,136,white);
    box(5,MovesY,w-10,64,"212123");g.DrawRectangle(rule,5,MovesY,w-11,64);
    for(int i=0;i<4;i++){
     int m=(int)a[12+i*2],y=MovesY+2+16*i;
     if(m<1||m>info.Length||m>=moves.Length){if(detail==i)detail=-1;continue;}
     var move=info[m-1].Split();
     int type=m==237?MoveType(m,a):Array.IndexOf(types,move[0]);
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
