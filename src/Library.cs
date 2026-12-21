using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

public sealed partial class Library:Form {
 readonly Color ink=Color.FromArgb(33,37,44),muted=Color.FromArgb(93,100,111);
 readonly Color paper=Color.White;
 Color gameAccent {get{return Current==null?ink:GameColor(GroupOf(Current));}}
 static Color GameColor(string group){
  switch(group){
   case "BPR":case "AXV":case "ECR":case "BND":case "A2A":return Color.FromArgb(176,65,36);
   case "AXP":case "ECL":case "BNE":case "A2B":return Color.FromArgb(39,77,159);
   case "BPG":case "BPE":return Color.FromArgb(0,107,84);
   case "IPK":return Color.FromArgb(147,94,14);
   case "IPG":return Color.FromArgb(74,91,131);
   case "ADA":case "EKJ":case "IRE":return Color.FromArgb(37,89,143);
   case "APA":case "EK2":case "IRD":return Color.FromArgb(157,61,100);
   case "GXX":case "GC6":return Color.FromArgb(84,64,143);
   case "IRB":return Color.FromArgb(46,45,60);
   default:return Color.FromArgb(67,78,105);
  }
 }
 static readonly string[] releaseOrder="AXV AXP GC6 BPR BPG BPE GXX ADA APA CPU IPK IPG IRB IRA IRE IRD EKJ EK2 ECR ECL BND BNE A2A A2B".Split();
 // National dex numbers match Pokémon RNG Guides' game directory.
 static readonly Dictionary<string,int> mascots=new Dictionary<string,int>{
  {"AXV",383},{"AXP",382},{"BPE",384},{"BPR",6},{"BPG",3},{"GC6",197},{"GXX",249},
  {"ADA",483},{"APA",484},{"CPU",487},{"IPK",250},{"IPG",249},
  {"IRB",643},{"IRA",644},{"IRE",646},{"IRD",646},{"EKJ",716},{"EK2",717},
  {"ECR",383},{"ECL",382},{"BND",791},{"BNE",792},{"A2A",800},{"A2B",800}
 };
 readonly Dictionary<int,Image> portraits=new Dictionary<int,Image>();
 void GamePortrait(Graphics g,string name,Rectangle row){
  int id;
  if(!mascots.TryGetValue(name,out id))return;
  Image icon;
  if(!portraits.TryGetValue(id,out icon)){
   string path=Pilot.Resource(@"assets\game-icons\"+id+".png");
   if(!File.Exists(path))return;
   using(var image=Image.FromFile(path))portraits[id]=icon=new Bitmap(image);
  }
  int size=Math.Min(32,row.Height);
  var state=g.Save();
  g.InterpolationMode=InterpolationMode.NearestNeighbor;
  g.PixelOffsetMode=PixelOffsetMode.Half;
  g.DrawImage(icon,new Rectangle(row.X+23+(32-size)/2,row.Top+(row.Height-size)/2,size,size));
  g.Restore(state);
 }
 readonly Dictionary<string,int> revisions=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
 readonly Timer hoverTimer=new Timer{Interval=16};
 Rectangle coverBounds;
 float lift,tiltX,tiltY,goalX,goalY;
 bool overCover;
 void HoverCover(Point point){
  bool over=!sessions&&Current!=null&&coverBounds.Contains(point);

  goalX=over?2f*(point.X-coverBounds.X)/coverBounds.Width-1:0;
  goalY=over?2f*(point.Y-coverBounds.Y)/coverBounds.Height-1:0;
  if(over||overCover!=over)hoverTimer.Start();
  overCover=over;
 }
 void AnimateCover(){
  float goal=overCover?1:0;
  lift+=(goal-lift)*.22f;tiltX+=(goalX-tiltX)*.22f;tiltY+=(goalY-tiltY)*.22f;
  if(Math.Abs(goal-lift)+Math.Abs(goalX-tiltX)+Math.Abs(goalY-tiltY)<.012){
   lift=goal;tiltX=goalX;tiltY=goalY;hoverTimer.Stop();
  }
  Invalidate(Rectangle.Inflate(coverBounds,18,18));
 }
 readonly Dictionary<string,Image> covers=new Dictionary<string,Image>();

 Image Cover(){
  if(Current==null)return null;
  string id=codes[Current];
  Image image;
  if(covers.TryGetValue(id,out image))return image;
  string path=Path.GetFullPath(Path.Combine(Pilot.Resource(@"assets\covers"),CoverName(id.Substring(0,3))+".jpg"));
  if(File.Exists(path)){
   try{using(var original=Image.FromFile(path))image=new Bitmap(original);}
   catch(Exception ex){Debug.WriteLine(ex);}
  }
  covers[id]=image;
  return image;
 }
 static readonly Color night=Color.FromArgb(25,37,54);
 void Hero(Graphics g,Rectangle r){
  var state=g.Save();
  try{DrawExhibit(g,r,Cover(),gameAccent);}finally{g.Restore(state);}
 }
 void DrawExhibit(Graphics g,Rectangle r,Image cover,Color accent){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var mask=Round(r,18)){
   using(var bg=new SolidBrush(night))g.FillPath(bg,mask);
   var saved=g.Save();
   g.SetClip(mask,CombineMode.Intersect);
   int cx=r.Right-201,cy=r.Y+r.Height/2;
   using(var brush=new LinearGradientBrush(new Rectangle(r.X+240,r.Y,418,r.Height),night,accent,0f)){

    g.FillRectangle(brush,r.X+240,r.Y,r.Width-240,r.Height);
   }
   using(var dot=new SolidBrush(Color.FromArgb(28,Color.White)))
    for(int x=r.X+253;x<r.Right;x+=9)for(int y=r.Y+3;y<r.Bottom;y+=9)g.FillEllipse(dot,x,y,2,2);
   using(var ring=new Pen(Color.FromArgb(36,Color.White),13)){
    g.DrawEllipse(ring,cx-165,cy-165,330,330);
    g.DrawLine(ring,cx-165,cy,cx-48,cy);
    g.DrawLine(ring,cx+48,cy,cx+165,cy);
    g.DrawEllipse(ring,cx-48,cy-48,96,96);
   }
   g.Restore(saved);
  }
  if(cover==null){coverBounds=Rectangle.Empty;return;}
  double scale=Math.Min(363.0/cover.Width,232.0/cover.Height);
  int w=(int)Math.Round(cover.Width*scale),h=(int)Math.Round(cover.Height*scale);
  var dest=new Rectangle(r.Right-200-w/2,r.Y+(r.Height-h)/2,w,h);
  coverBounds=dest;
  g.InterpolationMode=InterpolationMode.HighQualityBicubic;
  using(var edges=new System.Drawing.Imaging.ImageAttributes()){
   edges.SetWrapMode(WrapMode.TileFlipXY);
   g.DrawImage(cover,dest,0,0,cover.Width,cover.Height,GraphicsUnit.Pixel,edges);
  }
  if(Current==null)return;
  string group=GroupOf(Current);
  if(CoverName(group)=="BPEJ")
   DrawEmeraldFoil(g,dest,tiltX,tiltY,lift);
  else if(lift>0&&(Platform(group)=="GBA"||Generation(group)==4))
   DrawFlakes(g,new[]{new PointF(dest.Left,dest.Top),new PointF(dest.Right,dest.Top),new PointF(dest.Left,dest.Bottom)},w,h);
 }
 // Each flake keeps its position on the printed surface and has its own reflection angle.
 struct Flake{internal float u,v,angle,size;}
 static Flake[] MakeFlakes(){
  var rand=new Random(413);
  var result=new Flake[5900];
  for(int i=0;i<result.Length;i++)result[i]=new Flake{
   u=.015f+.97f*(float)rand.NextDouble(),v=.02f+.96f*(float)rand.NextDouble(),
   angle=(float)rand.NextDouble(),size=.5f+1.4f*(float)Math.Pow(rand.NextDouble(),3)};
  return result;
 }
 static readonly Flake[] flakes=MakeFlakes();
 static readonly Color[] glints={Color.White,Color.FromArgb(177,242,255),Color.FromArgb(255,239,175),Color.FromArgb(226,211,255)};
 void DrawFlakes(Graphics g,PointF[] corners,int width,int height){
  var a=corners[0];float ux=corners[1].X-a.X,uy=corners[1].Y-a.Y,vx=corners[2].X-a.X,vy=corners[2].Y-a.Y;
  var points=new PointF[3];
  using(var brush=new SolidBrush(Color.White)){
   for(int i=0;i<Math.Min(flakes.Length,flakes.Length*width*height/(363*232));i++){
    var f=flakes[i];
    float phase=f.angle+.35f*tiltX+.21f*tiltY+.32f*f.u-.12f*f.v;
    float reflection=1-12*Math.Abs(phase-(float)Math.Round(phase));
    if(reflection<=0)continue;
    float x=a.X+ux*f.u+vx*f.v,y=a.Y+uy*f.u+vy*f.v,r=f.size;
    float energy=reflection*lift;
    brush.Color=Color.FromArgb((int)(222*energy),glints[i%4]);
    points[0]=new PointF(x-r,y);points[1]=new PointF(x+r*.7f,y-r);points[2]=new PointF(x+r,y+r);
    g.FillPolygon(brush,points);
    if(energy>.84f&&r>1.6f){
     brush.Color=Color.FromArgb((int)((energy-.84f)*750),Color.White);
     g.FillRectangle(brush,x-3,y-.4f,6,.8f);g.FillRectangle(brush,x-.4f,y-3,.8f,6);
    }
   }
  }
 }
 // Coordinates on the 797 x 508 BPEJ print. Keep the ink and logos opaque.
 static void DrawEmeraldFoil(Graphics g,Rectangle dest,float x,float y,float light){
  var state=g.Save();
  try{
   g.TranslateTransform(dest.X,dest.Y);
   g.ScaleTransform(dest.Width/797f,dest.Height/508f);
   using(var mask=new GraphicsPath(FillMode.Winding)){
    foreach(var outline in foilWindows){
     var points=new Point[outline.Length/2];
     for(int i=0;i<points.Length;i++)points[i]=new Point(outline[i*2],outline[i*2+1]);
     mask.AddPolygon(points);
    }
    g.SetClip(mask,CombineMode.Intersect);
   }
   using(var baseTint=new SolidBrush(Color.FromArgb(96,32,58,67)))g.FillRectangle(baseTint,0,0,797,508);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   var rand=new Random(413);
   var shard=new PointF[5];
   for(int i=0;i<465;i++){
    float u=805f*(float)rand.NextDouble(),v=100+305f*(float)rand.NextDouble();
    float r=7+29f*(float)rand.NextDouble(),angle=6.28f*(float)rand.NextDouble();
    for(int k=0;k<5;k++){
     double a=angle+1.257*k;
     float size=r*(.55f+.65f*(float)rand.NextDouble());
     shard[k]=new PointF(u+size*(float)Math.Cos(a),v+size*(float)Math.Sin(a));
    }
    if(v<118)continue;
    double phase=angle+u*.007+v*.009+x*2.3+y*1.6;
    int alpha=(int)((158+62*light)*Math.Pow(.5+.5*Math.Cos(phase),1.6));
    if(alpha<6)continue;
    int index=(int)(32+phase*1.45+i*3)%foilSpectrum.Length;
    using(var brush=new LinearGradientBrush(new RectangleF(u-1.3f*r,v-1.3f*r,2.6f*r,2.6f*r),
      Color.FromArgb(alpha,foilSpectrum[index]),Color.FromArgb(alpha,foilSpectrum[(index+2)%foilSpectrum.Length]),angle*57.3f))
     g.FillPolygon(brush,shard);
   }
  }finally{g.Restore(state);}
 }
 static readonly Color[] foilSpectrum={Color.RoyalBlue,Color.Aqua,Color.SpringGreen,Color.LightYellow,Color.Gold,Color.Coral,Color.Plum,Color.MediumSlateBlue};
 static readonly int[][] foilWindows={
  new[]{0,113,21,113,16,149,26,178,61,198,100,190,124,152,114,113,175,113,190,153,118,214,134,235,107,299,107,348,127,398,0,398},
  new[]{176,301,249,251,262,301,298,332,206,334,201,354,179,355},
  new[]{328,332,371,305,401,234,457,274,440,307,409,336},
  new[]{430,189,456,221,449,249,432,226},
  new[]{531,331,562,251,597,214,660,268,656,335},
  new[]{602,143,613,124,645,137,656,162,638,191},
  new[]{691,217,743,204,775,195,797,172,797,399,741,399,740,355,779,349},
  new[]{641,349,660,338,660,390,690,378,699,398,642,399}
 };
 readonly Dictionary<string,string> codes=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 readonly List<string> games=new List<string>();
 const int playWidth=208;
 readonly Button version=new Button();
 int variantIndex=-1;
 readonly List<string> variants=new List<string>();
 readonly Dictionary<string,string> chosen=new Dictionary<string,string>();
 string activeCode;
 readonly ListBox list=new ListBox();
 readonly ToolTip tip=new ToolTip();
 readonly string index=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","library.txt");
 readonly Pilot pilot;
 Button catch3,virus,wild,egg,newStarter,starter,remove,empty,play,ids,seedTime,capture,tracker;
 bool sessions;
 string active;
 List<IntPtr> windows=new List<IntPtr>();
 delegate bool WindowVisitor(IntPtr hwnd,IntPtr arg);
 [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor f,IntPtr arg);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint id);
 [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h,StringBuilder title,int len);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 string Current{get{return sessions||variantIndex<0?null:variants[variantIndex];}}
 string GroupOf(string path){return codes[path].Substring(0,3);}
 string RegionName(string path){
  string id=codes[path];
  if((id.StartsWith("IPG")||id.StartsWith("IPK"))&&id[3]=='E'&&revisions[path]==10)return UI.T("欧版","Europe");
  return id[3]=='E'||id[3]=='O'?UI.T("美版","USA"):Lang(id);
 }
 string Revision(string path){
  int rev=revisions[path];
  if(rev<0)return "";
  string number=Platform(GroupOf(path))=="GBA"?"1."+rev:"Rev "+rev;
  int n=0,total=0;
  foreach(string f in variants)if(codes[f]==codes[path]&&revisions[f]==rev){
   total++;if(f==path)n=total;
  }
  return total>1?number+" #"+n:number;
 }
 string VariantLabel(string path){return RegionName(path)+" "+codes[path]+" "+Revision(path);}
 void ChooseVariant(int index){
  variantIndex=index;
  if(Current!=null)chosen[GroupOf(Current)]=Current;
  version.AccessibleName=UI.T("游戏版本","Game version");
  version.AccessibleDescription=Current==null?"":VariantLabel(Current);
  version.Invalidate();
  UpdateState();
 }
 void DrawVariant(Graphics g,string path,int width,int height,bool selected,bool arrow){
  var muted=Color.FromArgb(201,218,238);
  string[] values={RegionName(path),codes[path],Revision(path)};
  if(values[2].Contains(" #"))values[2]=values[2].Replace("Rev ","R");
  int[] edges={6,70,120,width-27};
  for(int i=0;i<values.Length;i++){
   var rect=new Rectangle(edges[i],0,edges[i+1]-edges[i],height);
   using(var font=new Font("Microsoft YaHei UI",i==0?9.5f:9f,i==0?FontStyle.Bold:FontStyle.Regular)){
    TextRenderer.DrawText(g,values[i],font,rect,i==0?Color.White:muted,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
   }
  }
  int x=width-17,y=height/2;
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var pen=new Pen(arrow?muted:Color.FromArgb(255,205,72),1.8f)){
   if(arrow)g.DrawLines(pen,new[]{new Point(x-5,y-2),new Point(x,y+3),new Point(x+5,y-2)});
   else if(selected)g.DrawLines(pen,new[]{new Point(x-5,y),new Point(x-2,y+3),new Point(x+5,y-4)});
  }
 }
 sealed class VariantItem:ToolStripMenuItem{
  readonly Library library;
  readonly string path;
  public VariantItem(Library owner,string file):base(owner.VariantLabel(file)){
   library=owner;path=file;
   AutoSize=false;Margin=Padding.Empty;Size=new Size(owner.version.Width,34);
   AccessibleDescription=Path.GetFileName(file);
  }
  protected override void OnPaint(PaintEventArgs e){
   e.Graphics.Clear(Selected?Color.FromArgb(64,83,104):Checked?Color.FromArgb(47,66,87):night);
   e.Graphics.DrawRectangle(Pens.SlateGray,0,-1,Width-1,Height+1);
   library.DrawVariant(e.Graphics,path,library.version.Width,Height,Checked,false);
  }
 }
 ContextMenuStrip CreateVersionMenu(){
  var menu=new ContextMenuStrip{ShowImageMargin=false,ShowCheckMargin=false,ShowItemToolTips=false,Font=Font,
   Padding=new Padding(1),BackColor=night,MinimumSize=new Size(version.Width,0),MaximumSize=new Size(version.Width,0)};
  for(int i=0;i<variants.Count;i++){
   int index=i;
   var item=new VariantItem(this,variants[i]){Checked=i==variantIndex};
   item.Click+=(o,e)=>ChooseVariant(index);
   menu.Items.Add(item);
  }
  return menu;
 }
 void VersionMenu(){
  if(variants.Count<1)return;
  var menu=CreateVersionMenu();
  menu.Closed+=(o,e)=>BeginInvoke(new Action(menu.Dispose));
  menu.Show(version,0,version.Height+3);
 }
 void SelectGroup(){
  variantIndex=-1;variants.Clear();
  if(sessions||list.SelectedIndex<0){UpdateState();return;}
  string group=(string)list.SelectedItem;
  lastGroup[expanded]=group;
  variants.AddRange(games.FindAll(path=>GroupOf(path)==group));
  variants.Sort((x,y)=>{
   const string order="JEOPDFISKA";
   int n=order.IndexOf(codes[x][3])-order.IndexOf(codes[y][3]);
   if(n==0)n=revisions[x]-revisions[y];
   return n!=0?n:String.Compare(x,y,StringComparison.OrdinalIgnoreCase);
  });

  string previous;
  chosen.TryGetValue(group,out previous);
  ChooseVariant(Math.Max(0,variants.IndexOf(previous)));
 }
 void SelectRom(string path){
  if(path==null||!codes.ContainsKey(path))return;
  if(Generation(GroupOf(path))!=expanded)Expand(Generation(GroupOf(path)));
  list.SelectedItem=GroupOf(path);
  ChooseVariant(variants.FindIndex(x=>String.Equals(x,path,StringComparison.OrdinalIgnoreCase)));
 }
 static GraphicsPath Round(Rectangle r,int radius){
  var p=new GraphicsPath();int d=radius*2;
  p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
  p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 static void Fill(Graphics g,Color c,Rectangle rect,int radius){
  using(var path=Round(rect,radius))using(var br=new SolidBrush(c))g.FillPath(br,path);
 }
 static void Draw(Graphics g,string text,int x,int y,int w,int h,float size,Color c,bool bold=false,bool center=false){
  using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular))
  TextRenderer.DrawText(g,text,f,new Rectangle(x,y,w,h),c,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|(center?TextFormatFlags.HorizontalCenter:0));
 }
 static string DataRoot(string name){
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot",name);
 }
 internal static void ShowOffsetLog(Form owner,string file,string session){
  using(var d=new Form{Text=UI.T("偏移记录","Offset log"),Icon=owner.Icon,Font=owner.Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(720,370)}){
   var pick=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};
   var view=new TextBox{Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,BackColor=Color.White,Font=new Font("Consolas",10)};
   d.Controls.Add(view);d.Controls.Add(pick);
   var paths=new List<string>();string root=DataRoot("sessions");
   if(Directory.Exists(root))foreach(string path in Directory.GetFiles(root,file,SearchOption.AllDirectories)){
    if(file=="*.tsv"&&!Array.Exists(new[]{"capture.tsv","pokerus.tsv","wild.tsv","wild-methods.tsv"},n=>n==Path.GetFileName(path)))continue;
    paths.Add(path);
   }
   paths.Sort((x,y)=>File.GetLastWriteTime(y).CompareTo(File.GetLastWriteTime(x)));
   foreach(string path in paths)pick.Items.Add(File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss")+"    "+Path.GetFileName(path)+(Path.GetDirectoryName(path)==session?UI.T("    本次","    Current"):""));
   pick.SelectedIndexChanged+=(o,e)=>{
    try{view.Lines=File.ReadAllLines(paths[pick.SelectedIndex]);view.SelectionStart=view.TextLength;view.ScrollToCaret();}
    catch(IOException ex){view.Text=ex.Message;}
   };
   int current=paths.FindIndex(path=>Path.GetDirectoryName(path)==session);
   if(paths.Count>0)pick.SelectedIndex=Math.Max(0,current);
   else{pick.Hide();view.Text=UI.T("暂无记录。请在 Debug 模式下测量偏移值。","No records. Measure an offset in Debug mode.");}
   d.ShowDialog(owner);
  }
 }
 void ShowReference(){
  string root=Pilot.Resource(@"assets\guides"),local=DataRoot("offsets");
  var memo=new Dictionary<string,Dictionary<string,string>>();
  foreach(string line in File.ReadAllLines(Pilot.Resource(@"assets\gen3\offsets.txt"))){
   var f=line.Split('|');if(f.Length!=4)continue;
   if(!memo.ContainsKey(f[0]))memo[f[0]]=new Dictionary<string,string>();
   memo[f[0]][f[2]]=f[1]+"|"+f[3];
  }
  foreach(var dir in Directory.GetDirectories(root)){
   var id=Path.GetFileName(dir);if(!memo.ContainsKey(id))memo[id]=new Dictionary<string,string>();
  }
  using(var d=new Form{Text=UI.T("偏移值与等待画面","Offsets and waiting screens"),Icon=Icon,Font=Font,BackColor=Color.White,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,ClientSize=new Size(720,400)}){
   var pick=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};pick.SetBounds(16,15,330,32);
   var logs=new Button{Text=UI.T("偏移记录","Offset log")};logs.SetBounds(564,12,140,34);
   logs.Click+=(o,e)=>ShowOffsetLog(d,"*.tsv",null);
   var rows=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable};
   rows.SetBounds(16,58,340,325);rows.Columns.Add(UI.T("项目","Action"),156);rows.Columns.Add(UI.T("偏移值","Offset"),157);rows.ShowItemToolTips=true;
   var empty=new Label{Text=UI.T("暂无等待画面","No screenshot"),TextAlign=ContentAlignment.MiddleCenter};
   empty.SetBounds(368,105,336,224);d.Controls.AddRange(new Control[]{pick,logs,rows,empty});
   var pic=Pilot.StepPicture(d,()=>d.Text);pic.Bounds=empty.Bounds;pic.BringToFront();
   Action clear=()=>{var old=pic.Image;pic.Image=null;if(old!=null)old.Dispose();};
   rows.SelectedIndexChanged+=(o,e)=>{
    clear();pic.Hide();if(rows.SelectedItems.Count==0)return;
    string path=(string)rows.SelectedItems[0].Tag;
    if(path!=null&&File.Exists(path)){pic.Image=Image.FromFile(path);pic.Show();}
   };
   var ids=new List<string>(memo.Keys);ids.Sort();
   foreach(var id in ids)pick.Items.Add(GameName(id.Substring(0,3))+"    "+Lang(id));
   pick.SelectedIndexChanged+=(o,e)=>{
    clear();pic.Hide();rows.Items.Clear();if(pick.SelectedIndex<0)return;string id=ids[pick.SelectedIndex];var notes=memo[id];
    var used=new HashSet<string>();
    foreach(string item in new[]{"birch|表里 ID|Trainer IDs|","tid|表 ID|TID|tid","sid|里 ID|SID|sid","sweet-scent|甜甜香气|Sweet Scent|wild-0-0","fishing|钓鱼|Fishing|","capture|捕捉|Capture|capture","pokerus|宝可病毒|Pokérus|pokerus","1-277|木守宫|Treecko|277-11001","1-280|火稚鸡|Torchic|280-11001","1-283|水跃鱼|Mudkip|283-11001"}){
     var f=item.Split('|');var path=Path.Combine(root,id,f[0]+".png");
     string key=f[0].StartsWith("1-")?"Starters":f[2];string value="—";
     if(f[0]=="tid"&&(id.StartsWith("AXV")||id.StartsWith("AXP")))continue;
     if(f[0]=="birch"){
      string setting=Path.Combine(local,id+"-pair.txt");
      int n;if(File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out n))value=n.ToString();
     }
     if(f[3]!=""&&Directory.Exists(local))foreach(var file in Directory.GetFiles(local,id+"-*-"+f[3]+".txt")){
      int n;if(Int32.TryParse(File.ReadAllText(file),out n)){
       string rev=Path.GetFileName(file).Split('-')[1];
       value=(value=="—"?"":value+", ")+rev+" → "+n;
      }
     }
     bool hasLocal=value!="—";
     if(!hasLocal&&notes.ContainsKey(key))value=notes[key].Split('|')[1];
     if(!File.Exists(path)&&value=="—")continue;
     string detail=value;
     if(hasLocal&&value.IndexOf(", ")<0&&value.Contains(" → "))value=value.Substring(value.IndexOf(" → ")+3);
     used.Add(key);
     rows.Items.Add(new ListViewItem(new[]{f[UI.English?2:1],value}){Tag=path,ToolTipText=hasLocal?UI.T("本地记录  ","Local record  ")+detail:value=="—"?"":UI.T("备忘录","Notes")});
    }
    foreach(var n in notes)if(!used.Contains(n.Key))rows.Items.Add(new ListViewItem(new[]{UI.English?n.Key:n.Value.Split('|')[0],n.Value.Split('|')[1]}){ToolTipText=UI.T("备忘录","Notes")});
    if(rows.Items.Count>0)rows.Items[0].Selected=true;
   };
   d.Shown+=(o,e)=>pick.SelectedIndex=Math.Max(0,ids.IndexOf(Current==null?null:codes[Current]));
   d.ShowDialog(this);clear();
  }
 }
 internal static void PaintSwitch(Graphics g,Control b,bool first,bool selected){
  var ink=Color.FromArgb(33,37,44);
  bool hover=b.ClientRectangle.Contains(b.PointToClient(Cursor.Position));
  g.Clear(Color.White);
  g.SmoothingMode=SmoothingMode.AntiAlias;
  if(selected||hover)Fill(g,selected?ink:Color.FromArgb(237,241,244),new Rectangle(2,5,b.Width-4,b.Height-10),16);
  Draw(g,b.Text,2,0,b.Width-4,b.Height,10.5f,selected?Color.White:ink,selected,true);
 }
 void DrawTool(Graphics g,Button b,Color accent){
  var state=g.Save();g.TranslateTransform(13,13);
  using(var pen=new Pen(accent,1.7f)){
   pen.StartCap=pen.EndCap=LineCap.Round;
   if(b==ids){
    g.DrawRectangle(pen,0,2,20,15);g.DrawEllipse(pen,3,5,5,5);g.DrawArc(pen,2,11,7,5,190,160);
    g.DrawLine(pen,12,7,17,7);g.DrawLine(pen,12,11,16,11);
   }else if(b==wild){
    g.DrawBezier(pen,3,16,0,4,12,6,18,1);g.DrawBezier(pen,18,1,18,13,13,19,3,16);g.DrawLine(pen,1,19,12,9);
   }else if(b==egg){
    g.DrawBezier(pen,10,1,2,1,-3,19,10,19);g.DrawBezier(pen,10,1,18,1,23,19,10,19);
    g.DrawEllipse(pen,6,6,4,4);g.DrawEllipse(pen,11,12,3,3);
   }else if(b==starter){
    g.DrawEllipse(pen,2,2,16,16);g.DrawEllipse(pen,8,8,4,4);
    for(int i=0;i<4;i++){g.DrawLine(pen,10,0,10,5);g.TranslateTransform(10,10);g.RotateTransform(90);g.TranslateTransform(-10,-10);}
   }else if(b==newStarter){
    g.DrawPolygon(pen,new[]{new Point(9,1),new Point(11,8),new Point(18,10),new Point(11,12),new Point(9,19),new Point(7,12),new Point(0,10),new Point(7,8)});
    g.DrawLine(pen,17,0,17,5);g.DrawLine(pen,15,3,19,3);
   }else if(b==tracker){
    g.DrawEllipse(pen,6,0,8,8);g.DrawArc(pen,2,10,16,16,180,180);
   }else if(b==virus){
    for(int i=0;i<3;i++){g.DrawEllipse(pen,6,0,8,20);g.TranslateTransform(10,10);g.RotateTransform(60);g.TranslateTransform(-10,-10);}
   }else if(b==seedTime){
    g.DrawEllipse(pen,1,1,18,18);g.DrawLine(pen,10,5,10,10);g.DrawLine(pen,10,10,14,12);
   }else{
    g.DrawEllipse(pen,1,1,18,18);g.DrawEllipse(pen,7,7,6,6);g.DrawLine(pen,1,10,7,10);g.DrawLine(pen,13,10,19,10);
   }
  }
  g.Restore(state);
 }
 Button Action(string label,int x,int y,int width,int height,Color bg,Color fg,System.Action click,string detail=""){
  var b=new Button{Text=label,AccessibleName=label,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=paper};
  b.SetBounds(x,y,width,height);b.FlatAppearance.BorderSize=0;
  b.Paint+=(o,e)=>{
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   bool hover=b.ClientRectangle.Contains(b.PointToClient(Cursor.Position))&&b.Enabled;
   bool tab=label==UI.T("运行实例","Sessions")||label==UI.T("游戏列表","Game list");
   bool activeTab=tab&&(sessions==(label==UI.T("运行实例","Sessions")));
   bool primary=b==play||b==empty;
   var tint=Color.FromArgb(243,245,247);
   g.Clear(primary?(hover?ControlPaint.Light(ink,.16f):ink):hover?tint:paper);
   if(tab){
    PaintSwitch(g,b,label==UI.T("游戏列表","Game list"),activeTab);
    if(b.Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(6,8,b.Width-12,b.Height-16));
    return;
   }
   if(b==play&&!sessions){
    g.Clear(night);
    Fill(g,hover?Color.FromArgb(216,230,241):Color.FromArgb(245,248,251),new Rectangle(0,0,b.Width,b.Height),8);
    using(var arrow=new SolidBrush(night))g.FillPolygon(arrow,new[]{new Point(21,20),new Point(21,33),new Point(32,26)});
    Draw(g,b.Text,24,0,b.Width-32,b.Height,11,night,true,true);
   }
   else if(detail=="")Draw(g,b.Text,0,0,b.Width,b.Height-2,10.5f,primary?Color.White:b==remove?muted:ink,activeTab||primary,true);
   else{
    g.Clear(paper);
    var accent=gameAccent;
    Fill(g,Color.FromArgb(hover?31:12,accent),new Rectangle(0,2,b.Width,b.Height-4),10);
    DrawTool(g,b,accent);
    Draw(g,b.Text,44,0,b.Width-70,b.Height,10.5f,hover?accent:ink,true);

    using(var pen=new Pen(hover?ink:muted,1.5f)){
     int end=b.Width-16,mid=b.Height/2;
     g.DrawLines(pen,new[]{new Point(end-5,mid-5),new Point(end,mid),new Point(end-5,mid+5)});
    }
   }
   if(b.Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(3,3,b.Width-6,b.Height-6));
  };
  b.Click+=(o,e)=>click();Controls.Add(b);return b;
 }
 // Game code prefix, platform, cover key, localized name.
 static readonly Dictionary<string,string[]> catalog=new Dictionary<string,string[]>{
  {"BPE",new[]{"GBA","Emerald","绿宝石"}},{"AXV",new[]{"GBA","Ruby","红宝石"}},{"AXP",new[]{"GBA","Sapphire","蓝宝石"}},
  {"BPR",new[]{"GBA","FireRed","火红"}},{"BPG",new[]{"GBA","LeafGreen","叶绿"}},
  {"CPU",new[]{"NDS","Platinum","白金"}},{"ADA",new[]{"NDS","Diamond","钻石"}},{"APA",new[]{"NDS","Pearl","珍珠"}},
  {"IPK",new[]{"NDS","HeartGold","心金"}},{"IPG",new[]{"NDS","SoulSilver","魂银"}},
  {"IRB",new[]{"NDS","Black","黑"}},{"IRA",new[]{"NDS","White","白"}},{"IRE",new[]{"NDS","Black 2","黑 2"}},{"IRD",new[]{"NDS","White 2","白 2"}},
  {"GC6",new[]{"GC","Colosseum","圆形竞技场"}},{"GXX",new[]{"GC","XD","XD 暗之旋风"}},
  {"EKJ",new[]{"3DS","X","X"}},{"EK2",new[]{"3DS","Y","Y"}},{"ECR",new[]{"3DS","Omega Ruby","欧米伽红宝石"}},
  {"ECL",new[]{"3DS","Alpha Sapphire","阿尔法蓝宝石"}},{"BND",new[]{"3DS","Sun","太阳"}},{"BNE",new[]{"3DS","Moon","月亮"}},
  {"A2A",new[]{"3DS","Ultra Sun","究极之日"}},{"A2B",new[]{"3DS","Ultra Moon","究极之月"}}
 };
 internal static string GameName(string group){var g=catalog[group];return UI.T(g[2],g[1]);}
 static string Platform(string group){return catalog[group][0];}
 static string CoverName(string group){return group=="BPE"||group=="CPU"?group+"J":"Pokémon "+catalog[group][1];}
 static string Code(string path){
  if(String.IsNullOrEmpty(path))return null;
  try{
   using(var s=File.OpenRead(path))
   using(var r=new BinaryReader(s)){
    Func<long,int,string> at=(pos,n)=>{s.Position=pos;return Encoding.ASCII.GetString(r.ReadBytes(n));};
    string id,platform;
    switch(Path.GetExtension(path).ToLowerInvariant()){
     case ".gba":
      if(s.Length<1048576||s.Length>33554432)return null;
      id=at(172,4);platform="GBA";break;
     case ".nds":
      if(s.Length<512)return null;
      id=at(12,4);platform="NDS";break;
     case ".iso":case ".gcm":case ".rvz":case ".wia":
      long disc=0;
      if(path.EndsWith(".rvz",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".wia",StringComparison.OrdinalIgnoreCase)){
       if(at(0,3)!="RVZ"&&at(0,3)!="WIA")return null;
       disc=0x58;
      }
      s.Position=disc+28;if(r.ReadUInt32()!=0x3d9f33c2)return null;
      id=at(disc,4);platform="GC";break;
     case ".cci":case ".cxi":case ".3ds":
      long partition=0;
      if(at(256,4)=="NCSD"){s.Position=0x120;partition=512L*r.ReadUInt32();}
      if(at(partition+256,4)!="NCCH")return null;
      id=at(partition+0x150,10);if(!id.StartsWith("CTR-P-"))return null;
      id=id.Substring(6);platform="3DS";break;
     default:return null;
    }
    if(id.Length!=4||!catalog.ContainsKey(id.Substring(0,3))||Platform(id.Substring(0,3))!=platform)return null;
    if(platform=="NDS"&&id[3]=='O'&&id.StartsWith("IR"))return id;
    return (platform=="3DS"?"A":"JEDFISKP").IndexOf(id[3])>=0?id:null;
   }
  }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 static string Lang(string id){return id==null?"":id[3]=='O'?UI.T("英文版","English"):new[]{UI.T("日版","Japanese"),UI.T("英文版","English"),UI.T("德版","German"),UI.T("法版","French"),UI.T("意版","Italian"),UI.T("西班牙版","Spanish"),UI.T("韩版","Korean"),UI.T("欧版","Europe"),UI.T("多语言","Multilingual")}["JEDFISKPA".IndexOf(id[3])];}
 Process external;
 Pilot.ConsoleMonitor monitor;
 internal static IntPtr DolphinWindow(Process child,string code){
  child.Refresh();
  uint pid=(uint)child.Id;
  IntPtr render=IntPtr.Zero;
  if(!string.IsNullOrEmpty(code))EnumWindows((h,arg)=>{
   uint owner;GetWindowThreadProcessId(h,out owner);
   if(owner!=pid||!IsWindowVisible(h))return true;
   var title=new StringBuilder(512);
   GetWindowText(h,title,title.Capacity);
   if(title.ToString().IndexOf("("+code,StringComparison.OrdinalIgnoreCase)<0)return true;
   render=h;return false;
  },IntPtr.Zero);
  return render!=IntPtr.Zero?render:child.MainWindowHandle;
 }
 IntPtr ExternalWindow(){
  if(dolphinFolder!=null&&active!=null&&codes.ContainsKey(active))return DolphinWindow(external,codes[active]);
  external.Refresh();return external.MainWindowHandle;
 }
 string dolphinFolder;
 void WatchDolphinMenu(Process child,string path,string folder){
  var poll=new Timer{Interval=100};
  string request=Path.Combine(folder,"menu.request"),visible=Path.Combine(folder,"party.visible");
  poll.Tick+=(o,e)=>{
   if(IsDisposed||external!=child||active!=path||child.HasExited){poll.Dispose();return;}
   try{
    bool shown=monitor!=null&&!monitor.IsDisposed&&monitor.Game==child&&monitor.Visible;
    if(shown!=File.Exists(visible)){
     if(shown)File.WriteAllText(visible,"1");else File.Delete(visible);
    }
    if(!File.Exists(request))return;
    string action=File.ReadAllText(request);
    File.Delete(request);
    if(action=="party"){
     if(shown)monitor.Close();else ShowConsole();
    }else if(action=="ids")RubyPairs(path);
    else if(action=="static"||action=="spot"&&GroupOf(path)=="GXX")
     OpenDolphinField(path,action=="spot");
   }catch(IOException){}catch(UnauthorizedAccessException){}
  };
  FormClosed+=(o,e)=>poll.Dispose();
  poll.Start();
 }
 void OpenDolphinField(string path,bool spot){
  if(external==null||active!=path||dolphinFolder==null)return;
  pilot.OpenCube(new Pilot.CubeSession{Child=external,Spot=spot,Path=path,Code=codes[path],Directory=dolphinFolder,Revision=revisions[path]});
 }
 void OpenMonitor(Process process,string code,string platform,string folder){
  if(monitor==null||monitor.IsDisposed||monitor.Game!=process){
   if(monitor!=null&&!monitor.IsDisposed)monitor.Close();
   monitor=new Pilot.ConsoleMonitor(process,code,platform,folder,Icon);monitor.Show();
  }else{monitor.WindowState=FormWindowState.Normal;monitor.Activate();}
 }
 void ShowConsole(){
  if(external!=null&&!external.HasExited&&active!=null)
   OpenMonitor(external,codes[active],Platform(GroupOf(active)),dolphinFolder);
 }

 string externalTitle;
 void LaunchExternal(int mode){
  try{
   if(external!=null&&!external.HasExited){
    var handle=ExternalWindow();ShowWindow(handle,9);SetForegroundWindow(handle);if(mode==5)ShowConsole();return;
   }
   string platform=Platform(GroupOf(Current));
   string name=platform=="GC"?"Dolphin":platform=="3DS"?"azahar":platform=="NDS"?"melonDS":"mGBA";
   string root=Path.GetDirectoryName(index);
   string setting=Path.Combine(root,name+".path");
   string exe=File.Exists(setting)?File.ReadAllText(setting).Trim():Path.Combine(Pilot.Resource(name),name+".exe");
   string packaged=Path.Combine(Pilot.Resource("Dolphin"),"Dolphin.exe");
   if(platform=="GC"&&File.Exists(packaged))exe=packaged;
   if(!File.Exists(exe)){
    using(var pick=new OpenFileDialog{Title=UI.T("选择 ","Select ")+name,Filter=name+"|"+name+".exe",RestoreDirectory=true}){
     if(pick.ShowDialog(this)!=DialogResult.OK)return;
     exe=pick.FileName;Directory.CreateDirectory(root);File.WriteAllText(setting,exe);
    }
   }
   string dir=Path.GetDirectoryName(exe);
   if(name=="mGBA")Pilot.ApplyKeyboard(Path.Combine(dir,"config.ini"),false);
   string args=(platform=="GC"?"-e ":"")+"\""+Current+"\"";
   var start=new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false};
   string shotSource=null;
   dolphinFolder=null;
   if(platform=="3DS"){
    try{Pilot.ApplyAzaharScreenshot(dir);shotSource=AzaharShots(Pilot.AzaharUser(dir));}
    catch(Exception error){MessageBox.Show(this,error.Message,UI.T("未同步截图键","Screenshot shortcut unchanged"));}
   }
   if(platform=="GC"){
    // Session-only override. Leave Dolphin's standalone preferences intact.
    args="-C Dolphin.Display.RenderToMain=True "+args;
    start.Arguments=args;
    dolphinFolder=Path.Combine(root,"sessions",Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dolphinFolder);
    start.EnvironmentVariables["PRP_SESSION"]=dolphinFolder;
    start.EnvironmentVariables["PRP_CODE"]=codes[Current];
    if(exe==packaged){
     if(File.Exists(Path.Combine(dir,@"QtPlugins\generic\prppilot.dll"))){
      start.EnvironmentVariables["QT_QPA_GENERIC_PLUGINS"]="prppilot";
      if(UI.English)start.EnvironmentVariables["PRP_EN"]="1";
     }
     string user=Path.Combine(root,"Dolphin","User");
     Directory.CreateDirectory(user);
     shotSource=Path.Combine(user,"ScreenShots");
     Pilot.ApplyDolphinKeyboard(user);
     start.Arguments="-u \""+user+"\" " +args;
    }else{
     string folder=File.Exists(Path.Combine(dir,"portable.txt"))?Path.Combine(dir,"User"):
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Dolphin Emulator");
     if(!Directory.Exists(folder)&&!File.Exists(Path.Combine(dir,"portable.txt")))
      folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Dolphin Emulator");
     shotSource=Path.Combine(folder,"ScreenShots");
     if(Directory.Exists(folder)||File.Exists(Path.Combine(dir,"portable.txt"))){
      try{Pilot.ApplyDolphinKeyboard(folder,true);}
      catch(Exception error){MessageBox.Show(this,error.Message,UI.T("未同步截图键","Screenshot shortcut unchanged"));}
     }
    }
   }
   FileSystemWatcher shots=null;
   if(shotSource!=null){
    try{shots=WatchShots(shotSource,ShotFolder(codes[Current]),codes[Current],platform=="GC");}
    catch(Exception error){MessageBox.Show(this,error.Message,UI.T("无法归档截图","Cannot archive screenshots"));}
   }
   Process proc;
   try{proc=Process.Start(start);}catch{if(shots!=null)shots.Dispose();throw;}
   if(shots!=null)proc.Exited+=(o,e)=>shots.Dispose();
   external=proc;externalTitle=GameName(GroupOf(Current));active=Current;
   if(platform=="GC"&&start.EnvironmentVariables["QT_QPA_GENERIC_PLUGINS"]=="prppilot")
    WatchDolphinMenu(proc,active,dolphinFolder);
   proc.SynchronizingObject=this;
   proc.Exited+=(o,e)=>{if(!IsDisposed&&external==proc){external=null;active=null;if(sessions)Populate(true);else UpdateState();}proc.Dispose();};
   proc.EnableRaisingEvents=true;UpdateState();if(mode==5)ShowConsole();
  }catch(Exception e){MessageBox.Show(this,e.Message);}
 }
 internal static string ShotFolder(string code){
  string dir=GameFolder("screenshots",code);
  Directory.CreateDirectory(dir);
  return dir;
 }
 static string AzaharShots(string user){
  string config=Path.Combine(user,"config","qt-config.ini");
  string path=null;
  bool ui=false;
  foreach(string raw in File.ReadAllLines(config)){
   var line=raw.Trim();
   if(line.StartsWith("["))ui=line=="[UI]";
   if(!ui)continue;
   if(line==@"Paths\screenshotPath\default=true")return Path.Combine(user,"screenshots");
   if(line.StartsWith(@"Paths\screenshotPath="))path=line.Substring(line.IndexOf('=')+1).Trim('"').Replace(@"\\",@"\");
  }
  return !String.IsNullOrEmpty(path)&&Path.IsPathRooted(path)?path:Path.Combine(user,"screenshots");
 }
 static FileSystemWatcher WatchShots(string source,string dest,string code,bool gc){
  Directory.CreateDirectory(source);
  var watch=new FileSystemWatcher(source,"*.png"){IncludeSubdirectories=gc,NotifyFilter=NotifyFilters.FileName};
  Action<string> queue=path=>{
   string name=Path.GetFileName(path);
   if(gc?!name.StartsWith(code,StringComparison.OrdinalIgnoreCase):
    !System.Text.RegularExpressions.Regex.IsMatch(name,@"_\d{2}\.\d{2}\.\d{2}_\d{2}\.\d{2}\.\d{2}\.\d{1,3}\.png$"))return;
   if(String.Equals(Path.GetDirectoryName(path),dest,StringComparison.OrdinalIgnoreCase))return;
   System.Threading.Tasks.Task.Run(async ()=>{
    for(int retry=0;retry<25;retry++){
     await System.Threading.Tasks.Task.Delay(200).ConfigureAwait(false);
     try{
      using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
       if(input.Length<12)continue;
       input.Seek(-8,SeekOrigin.End);
       if(input.ReadByte()!=73||input.ReadByte()!=69||input.ReadByte()!=78||input.ReadByte()!=68)continue;
       var target=Path.Combine(dest,name);
       if(File.Exists(target))target=Path.Combine(dest,Path.GetFileNameWithoutExtension(name)+"-"+Guid.NewGuid().ToString("N")+".png");
       CopyNew(path,target);
       return;
      }
     }catch(IOException){}catch(UnauthorizedAccessException){break;}
    }
    Trace.TraceWarning("Screenshot not archived: "+path);
   });
  };
  watch.Created+=(o,e)=>queue(e.FullPath);
  watch.Renamed+=(o,e)=>queue(e.FullPath);
  watch.EnableRaisingEvents=true;
  return watch;
 }
 static readonly string RomFolder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"roms");
 static string GameFolder(string kind,string code){
  return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,kind,Platform(code.Substring(0,3)));
 }
 internal static string Battery(string rom,string code){
  return Path.Combine(GameFolder("saves",code),Path.GetFileNameWithoutExtension(rom)+".sav");
 }
 static string LegacySave(string rom,string code){
  return Platform(code.Substring(0,3))=="GBA"?Path.ChangeExtension(rom,".sav"):
   Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","melonDS",code,"Battery",Path.GetFileNameWithoutExtension(rom)+".sav");
 }
 internal static string ExistingSave(string rom,string code){
  string dest=Battery(rom,code),old=LegacySave(rom,code);
  if(File.Exists(dest))return dest;
  var nested=Path.Combine(GameFolder("saves",code),code,Path.GetFileName(dest));
  if(File.Exists(nested))return nested;
  if(File.Exists(old))return old;
  var adjacent=Path.ChangeExtension(rom,".sav");
  return File.Exists(adjacent)?adjacent:dest;
 }
 static void CopyNew(string file,string dest){
  Directory.CreateDirectory(Path.GetDirectoryName(dest));
  string temp=dest+"."+Guid.NewGuid()+".tmp";
  try{File.Copy(file,temp,false);File.Move(temp,dest);}
  finally{if(File.Exists(temp))File.Delete(temp);}
 }
 internal static string PrepareStorage(string rom,string code){
  string save=Battery(rom,code),old=ExistingSave(rom,code),states=GameFolder("states",code);
  Directory.CreateDirectory(Path.GetDirectoryName(save));
  Directory.CreateDirectory(states);
  string prefix=Path.GetFileNameWithoutExtension(rom);
  bool gba=Platform(code.Substring(0,3))=="GBA";
  if(old!=save)CopyNew(old,save);
  for(int i=0;i<=9;i++){
   string name=prefix+(gba?".ss":".ml")+i;
   string source=Path.Combine(states,code,name),dest=Path.Combine(states,name);
   if(!File.Exists(source))source=Path.Combine(Path.GetDirectoryName(rom),name);
   if(File.Exists(source)&&!File.Exists(dest))CopyNew(source,dest);
  }
  return states;
 }
 static string ImportRom(string file){
  string dest=Path.Combine(RomFolder,Path.GetFileName(file));
  if(String.Equals(dest,file,StringComparison.OrdinalIgnoreCase))return dest;
  if(File.Exists(dest)){
   using(var hash=System.Security.Cryptography.SHA256.Create())
   using(var a=File.OpenRead(file))
   using(var b=File.OpenRead(dest)){
    if(!Convert.ToBase64String(hash.ComputeHash(a)).Equals(Convert.ToBase64String(hash.ComputeHash(b))))
     throw new IOException(UI.T("同名 ROM 内容不同，请改名后再添加。","Different ROM with the same name. Rename it first.")+"\n"+dest);
   }
  }else CopyNew(file,dest);
  string code=Code(file);
  if(code!=null&&(Platform(code.Substring(0,3))=="GBA"||Platform(code.Substring(0,3))=="NDS"))
   PrepareStorage(file,code);
  return dest;
 }
 string HiddenFile{get{return index+".hidden";}}
 static bool IsRomFile(string path){
  switch(Path.GetExtension(path).ToLowerInvariant()){
   case ".gba":case ".nds":case ".iso":case ".gcm":case ".rvz":case ".wia":case ".cci":case ".cxi":case ".3ds":return true;
   default:return false;
  }
 }
 bool ScanRoms(){
  if(!Directory.Exists(RomFolder))return false;
  int before=games.Count;
  try{
   var hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(File.Exists(HiddenFile))hidden.UnionWith(File.ReadAllLines(HiddenFile));
   foreach(string file in Directory.GetFiles(RomFolder)){
    if(hidden.Contains(file)||codes.ContainsKey(file)||!IsRomFile(file))continue;
    try{Register(file);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
  return games.Count!=before;
 }
 void Register(string path){
  path=Path.GetFullPath(path);
  string code=Code(path);
  if(code==null||codes.ContainsKey(path))return;
  int rev=-1;
  string platform=Platform(code.Substring(0,3));
  if(platform!="3DS"){
   using(var rom=File.OpenRead(path)){
    rom.Position=platform=="GBA"?188:platform=="NDS"?30:Path.GetExtension(path).ToLowerInvariant()==".iso"||Path.GetExtension(path).ToLowerInvariant()==".gcm"?7:95;
    rev=rom.ReadByte();
   }
  }
  revisions[path]=rev;codes.Add(path,code);games.Add(path);
 }
 void ChangeLibrary(string path,bool add){
  var entries=File.Exists(index)?new List<string>(File.ReadAllLines(index)):new List<string>();
  entries.RemoveAll(f=>String.Equals(f,path,StringComparison.OrdinalIgnoreCase));
  if(String.Equals(Path.GetDirectoryName(path),RomFolder,StringComparison.OrdinalIgnoreCase)){
   var hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(File.Exists(HiddenFile))hidden.UnionWith(File.ReadAllLines(HiddenFile));
   if(add)hidden.Remove(path);else hidden.Add(path);
   Pilot.Atomic(HiddenFile,new UTF8Encoding(false).GetBytes(string.Join(Environment.NewLine,hidden)));
  }else if(add)entries.Add(path);
  Pilot.Atomic(index,new UTF8Encoding(false).GetBytes(string.Join(Environment.NewLine,entries)));
  string group=add?null:GroupOf(path);
  if(add)Register(path);
  else{list.SelectedIndex=-1;games.Remove(path);codes.Remove(path);}
  Populate(false);
  if(add)SelectRom(path);else if(list.Items.Contains(group))list.SelectedItem=group;
 }
 void RemoveGame(){
  string path=Current;
  if(path==null)return;
  if(MessageBox.Show(this,UI.T("从游戏列表移除以下游戏？\n","Remove this game from the library?\n")+path+UI.T("\n\nROM 和存档都会保留，正在运行的游戏不受影响。","\n\nROMs, saves and running games will be kept."),UI.T("移除游戏","Remove game"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
  try{ChangeLibrary(path,false);}catch(Exception ex){MessageBox.Show(this,ex.Message);}
 }
 void About(){
  using(var dialog=new Form{Text=UI.T("关于 PokeRNGPilot","About PokeRNGPilot"),Icon=Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(548,416),Font=Font,BackColor=Color.White,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
   Action<string,string,int,int> link=(name,url,x,y)=>{
    var item=new LinkLabel{Text=name,AutoSize=true,LinkColor=ink,LinkBehavior=LinkBehavior.HoverUnderline,Location=new Point(x,y)};
    item.LinkClicked+=(o,e)=>{try{Process.Start(url);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};
    dialog.Controls.Add(item);
   };
   string github="https://github.com/";
   link("PokeRNGPilot",github+"HaKu76/PokeRNGPilot",22,19);
   int row=61;
   Action<string,string,string> credit=(title,name,repo)=>{
    dialog.Controls.Add(new Label{Text=title,ForeColor=muted,AutoSize=true,Location=new Point(22,row)});
    link(name,repo.StartsWith("https:")?repo:github+repo,155,row);row+=32;
   };
   credit(UI.T("乱数计算","RNG calculations"),"PokéFinder","Admiral-Fish/PokeFinder");
   credit(UI.T("ID 与图标","IDs and icon"),"PokeRNGKit","HaKu76/PokeRNGKit");
   credit(UI.T("模拟器","Emulators"),"mGBA","mgba-emu/mgba");link("melonDS",github+"melonDS-emu/melonDS",241,row-32);
   link("Dolphin",github+"Real96/dolphin",343,row-32);link("Azahar",github+"azahar-emu/azahar",441,row-32);
   credit(UI.T("脚本","Scripts"),"PokeLua","Real96/PokeLua");link("LuaScripts",github+"DevonStudios/LuaScripts",270,row-32);
   credit(UI.T("教程","Guides"),"Pokémon RNG Guides","zaksabeast/PokemonRNGGuides");link(UI.T("中文版","Chinese"),github+"HaKu76/PokemonRNGGuides_CHN",365,row-32);
   credit(UI.T("游戏资料","Game data"),"pokeplatinum","pret/pokeplatinum");link("pokeheartgold",github+"pret/pokeheartgold",310,row-32);
   credit(UI.T("运行库","Libraries"),"Lua","https://www.lua.org/");link("SDL",github+"libsdl-org/SDL",222,row-32);link("Qt","https://www.qt.io/",288,row-32);link("libepoxy",github+"anholt/libepoxy",350,row-32);
   credit(UI.T("追踪面板","Tracker"),"Ironmon Tracker","besteon/Ironmon-Tracker");link("Fusion Pixel",github+"TakWolf/fusion-pixel-font",316,row-32);
   link(UI.T("全部引用与鸣谢","Full credits"),Pilot.Resource("CREDITS.md"),22,361);
   link(UI.T("开源许可","Licenses"),Pilot.Resource("licenses"),239,361);
   dialog.ShowDialog(this);
  }
 }
 bool importing;
 async void AddGame(){
  if(importing)return;
  using(var dialog=new OpenFileDialog{Filter="ROM|*.gba;*.nds;*.iso;*.gcm;*.rvz;*.wia;*.cci;*.cxi;*.3ds",Multiselect=true,RestoreDirectory=true}){
   var romDir=Directory.Exists(Pilot.Resource("roms"))?Pilot.Resource("roms"):Path.GetFullPath(@"..\roms");
   if(Directory.Exists(romDir))dialog.InitialDirectory=romDir;
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   importing=true;
   try{
    var rejected=new List<string>();
    foreach(string file in dialog.FileNames){
     if(Code(file)==null){rejected.Add(Path.GetFileName(file));continue;}
     Text=Program.Title+"   "+UI.T("校验中  ","Checking  ")+Path.GetFileName(file);
     if(await CheckImport(file)&&!IsDisposed){
      Text=Program.Title+"   "+UI.T("正在导入  ","Importing  ")+Path.GetFileName(file);
      var dest=await System.Threading.Tasks.Task.Run(()=>ImportRom(file));
      if(!IsDisposed)ChangeLibrary(dest,true);
     }
     if(IsDisposed)return;
    }
    if(rejected.Count>0)MessageBox.Show(this,UI.T("未识别的游戏文件","Unrecognized games")+"\n"+String.Join("\n",rejected));
   }catch(Exception e){if(!IsDisposed)MessageBox.Show(this,e.Message);}
   finally{importing=false;if(!IsDisposed)Text=Program.Title;}
  }
 }
 static int Generation(string group){
  int i=Array.IndexOf(releaseOrder,group);
  return i<7?3:i<12?4:i<16?5:i<20?6:7;
 }
 readonly Dictionary<int,Button> sections=new Dictionary<int,Button>();
 readonly Dictionary<int,string> lastGroup=new Dictionary<int,string>();
 int expanded=3,gameCount;
 void Expand(int gen){
  expanded=gen;
  Populate(false);
  list.Focus();
 }
 void BuildSections(){
  for(int i=3;i<=7;i++){
   int gen=i;
   var b=new Button{FlatStyle=FlatStyle.Flat,BackColor=paper,Cursor=Cursors.Hand,Text=UI.T("第"+"三四五六七"[i-3]+"世代","Generation "+i)};
   b.FlatAppearance.BorderSize=0;
   b.Click+=(o,e)=>Expand(gen);
   b.Paint+=(o,e)=>{
    var g=e.Graphics;
    bool open=expanded==gen;
    g.Clear(b.ClientRectangle.Contains(b.PointToClient(Cursor.Position))?Color.FromArgb(245,247,249):paper);
    g.SmoothingMode=SmoothingMode.AntiAlias;
    using(var pen=new Pen(open?ink:muted,1.6f)){
     g.DrawLines(pen,open?new[]{new Point(9,16),new Point(14,21),new Point(19,16)}:
       new[]{new Point(12,13),new Point(17,18),new Point(12,23)});
    }
    Draw(g,b.Text,27,0,165,36,10.5f,open?ink:muted,true);
    Draw(g,b.Tag.ToString(),188,0,42,36,10,muted,false,true);
   };
   b.Visible=false;sections.Add(i,b);Controls.Add(b);
  }
 }
 void LibraryRows(){
  var groups=new List<string>();
  foreach(string group in releaseOrder)if(games.Exists(p=>GroupOf(p)==group))groups.Add(group);
  gameCount=groups.Count;
  if(groups.Count>0&&!groups.Exists(g=>Generation(g)==expanded))expanded=Generation(groups[0]);
  int headers=0;
  foreach(var pair in sections){
   int count=groups.FindAll(g=>Generation(g)==pair.Key).Count;
   pair.Value.Tag=count;
   pair.Value.Visible=count>0;
   if(count>0)headers++;
  }
  int y=124;
  foreach(var pair in sections){
   if((int)pair.Value.Tag==0)continue;
   pair.Value.SetBounds(16,y,234,36);
   pair.Value.Invalidate();
   y+=36;
   if(pair.Key!=expanded)continue;
   foreach(string group in groups)if(Generation(group)==expanded)list.Items.Add(group);
   int row=Math.Min(43,(542-124-headers*36)/list.Items.Count);
   list.ItemHeight=row;
   list.SetBounds(16,y,234,row*list.Items.Count);
   y+=list.Height;
  }
  if(list.Items.Count>0){
   string previous;
   lastGroup.TryGetValue(expanded,out previous);
   list.SelectedIndex=previous!=null&&list.Items.Contains(previous)?list.Items.IndexOf(previous):0;
  }
 }
 void Populate(bool running){
  HoverCover(new Point(-1,-1));
  list.SelectedIndex=-1;sessions=running;list.Items.Clear();windows.Clear();
  if(!running)LibraryRows();
  else{
   foreach(var b in sections.Values)b.Visible=false;
   list.ItemHeight=62;list.SetBounds(16,162,936,400);
   EnumWindows((h,z)=>{
    var title=new StringBuilder(260);GetWindowText(h,title,title.Capacity);
    if(IsWindowVisible(h)&&title.ToString().EndsWith(" (PokeRNGPilot)")){
     uint id;GetWindowThreadProcessId(h,out id);
     try{using(var proc=Process.GetProcessById((int)id))if(proc.ProcessName=="PokeRNGPilot"||id==Process.GetCurrentProcess().Id){
      windows.Add(h);list.Items.Add(title.ToString().Replace(" (PokeRNGPilot)",""));}}
     catch(ArgumentException){}
    }
    return true;
   },IntPtr.Zero);
  }
  if(running&&pilot.NativeRunning){pilot.native.Refresh();windows.Add(pilot.native.MainWindowHandle);list.Items.Add(GameName(activeCode.Substring(0,3))+" "+activeCode+"  #"+pilot.native.Id);}
  if(running&&external!=null&&!external.HasExited){windows.Add(ExternalWindow());list.Items.Add(externalTitle+"  #"+external.Id);}
  if(running&&RunningPt){nds.Refresh();if(nds.MainWindowHandle!=IntPtr.Zero){windows.Add(nds.MainWindowHandle);list.Items.Add(GameName(ptCode.Substring(0,3))+" "+ptCode+"  #"+nds.Id);}}
  if(running&&list.Items.Count>0)list.SelectedIndex=0;
  UpdateState();
 }
 // A hidden parent makes every child's Visible getter false during startup.
 static void ConfigureFieldActions(Button wild,Button egg,bool gba,bool nds,bool spot){
  bool breeding=gba||nds;
  egg.Visible=breeding;
  wild.Visible=breeding||spot;
  wild.Text=spot?"Poké Spot":UI.T("野生乱数","Wild encounters");
  wild.Top=nds||spot?478:433;
  egg.Top=nds?523:478;
 }
 void UpdateState(){
  if(play==null||empty==null)return;
  bool blank=!sessions&&games.Count==0;
  empty.Visible=blank;
  newStarter.Visible=Current!=null&&codes[Current]=="BPEJ";
  list.Visible=!blank&&list.Items.Count>0;
  version.Visible=!blank&&Current!=null;
  if(blank)catch3.Visible=virus.Visible=wild.Visible=egg.Visible=tracker.Visible=play.Visible=remove.Visible=ids.Visible=starter.Visible=seedTime.Visible=capture.Visible=false;
  AcceptButton=blank?empty:play;
  if(blank){Invalidate(true);return;}

  foreach(Control c in Controls)if(c is Button)c.Invalidate();
  play.Text=sessions?UI.T("切换到游戏","Switch to game"):Current==null?UI.T("添加 ROM","Add ROM"):Current==active?UI.T("继续游戏","Continue"):UI.T("启动游戏","Start game");
  play.Visible=play.Enabled=!sessions||windows.Count>0;
  play.Location=sessions?new Point(735,94):new Point(314,278);


  list.Invalidate();
  bool gba=Current!=null&&Platform(GroupOf(Current))=="GBA";
  bool gc=Current!=null&&Platform(GroupOf(Current))=="GC";
  bool spot=gc&&GroupOf(Current)=="GXX";
  catch3.Visible=gba;
  ConfigureFieldActions(wild,egg,gba,DsGame,spot);
  bool lastRow=DsGame&&Generation(GroupOf(Current))==5;
  egg.Left=lastRow?290:626;egg.Width=lastRow?654:318;
  starter.Visible=gba||gc||DsGame;starter.Width=gc&&!spot?654:318;
  virus.Visible=gba&&!GroupOf(Current).StartsWith("BPR")&&!GroupOf(Current).StartsWith("BPG");
  ids.Width=gba||DsGame?318:654;
  ids.Visible=gba||gc||DsGame;
  tracker.Visible=Current!=null&&!gba&&!DsGame;
  tracker.Top=gc?523:433;
  capture.Text=UI.T("捕捉计算器与队伍","Capture & party");
  seedTime.Visible=DsGame&&Generation(GroupOf(Current))==4;
  capture.Visible=DsGame;
  remove.Visible=!sessions;
  if(DsGame&&RunningPt&&Current==ptGame)play.Text=UI.T("继续游戏","Continue");
  tip.SetToolTip(version,Current==null?"":Path.GetFileName(Current));Invalidate();play.Invalidate();
 }
 internal void LaunchStaticGame(string path){
  if(path==null||Current!=path){Show();Activate();return;}
  Launch(0);
 }
 internal void RubyPairs(string path){
  bool gc=Platform(GroupOf(path))=="GC";
  Func<Process> child=()=>active!=path?null:gc?external:pilot.native;
  pilot.ShowPairs(codes[path],path,clock=>{
   if(active==null){
    if(Current!=path||sessions){Populate(false);SelectRom(path);}
    pilot.LaunchClock=clock;
    try{Launch(6);}finally{pilot.LaunchClock=null;}
   }
   return child()==null?null:gc?dolphinFolder:pilot.bridgeDir;
  },child);
 }
 void Launch(int mode){
  if(sessions){
   if(list.SelectedIndex<0)return;
   var h=windows[list.SelectedIndex];if(!IsWindowVisible(h)){Populate(true);return;}if(h==pilot.Handle)Hide();ShowWindow(h,9);SetForegroundWindow(h);return;
  }
  if(Current==null){AddGame();if(Current==null)return;}
  if(active!=null&&Current!=active){MessageBox.Show(this,UI.T("当前实例已有运行中的游戏。请选择新建实例。","Use a new instance to run another game."));return;}
  if(Code(Current)==null){MessageBox.Show(this,UI.T("找不到游戏，请重新添加 ROM。","ROM missing. Add the game again."));return;}
  if(mode==1&&(GroupOf(Current).StartsWith("AX")||Platform(GroupOf(Current))=="GC")){RubyPairs(Current);return;}
  if(Platform(GroupOf(Current))!="GBA"&&!DsGame){
   LaunchExternal(mode);
   if(mode==4||mode==18)OpenDolphinField(Current,mode==18);
   return;
  }
  if(DsGame){OpenPlatinum(mode);return;}
  if(mode==18||mode==19){
   if(!pilot.NativeRunning)pilot.SetStaticRom(Current);
   pilot.OpenField(mode==19);return;
  }
  if(mode==4&&!pilot.NativeRunning){pilot.SetStaticRom(Current);pilot.OpenStarter();return;}
   try{
    pilot.NativeGame(Current,mode);
    if(pilot.NativeRunning){active=Current;activeCode=codes[Current];UpdateState();if(mode==0){ShowWindow(pilot.native.MainWindowHandle,9);SetForegroundWindow(pilot.native.MainWindowHandle);}}
   }catch(Exception ex){MessageBox.Show(this,ex.Message);}

 }
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
  g.DrawIcon(Icon,new Rectangle(28,23,32,32));
  Draw(g,"PokeRNGPilot",68,15,219,48,17,ink,true);
  g.DrawLine(Pens.Gainsboro,0,72,968,72);
  if(!sessions&&games.Count==0)return;
  if(sessions){
   Draw(g,UI.T("运行实例   ","Sessions   ")+windows.Count,24,96,410,45,15,ink,true);
   if(windows.Count==0)Draw(g,UI.T("尚无运行中的游戏","No games running"),24,225,920,50,12,muted,false,true);
   return;
  }
  g.DrawLine(Pens.Gainsboro,266,73,266,624);
  Draw(g,UI.T("本地游戏   ","Games   ")+gameCount,22,86,222,34,10,muted,true);
  if(Current==null)return;
  var area=new Rectangle(290,98,654,268);
  Hero(g,area);
  Fill(g,Color.FromArgb(72,91,112),new Rectangle(314,123,60,24),12);
  Draw(g,Platform(GroupOf(Current)),314,122,60,26,9,Color.White,true,true);
  int gen=Generation(GroupOf(Current));
  Draw(g,UI.T("第"+"三四五六七"[gen-3]+"世代","GEN "+gen),384,122,145,26,10,Color.FromArgb(193,212,230),true);
  string title=GameName(GroupOf(Current));
  Draw(g,title,306,154,242,62,title.Length>9?17:title.Length>5?22:28,Color.White,true);




  Draw(g,starter.Visible?UI.T("自动驾驶","Autopilot"):UI.T("工具","Tools"),290,384,245,40,13,ink,true);

 }
 readonly ContextMenuStrip referenceMenu=new ContextMenuStrip();
 public Library(){
  Text=Program.Title;StartPosition=FormStartPosition.CenterScreen;
  Font=new Font("Microsoft YaHei UI",10);BackColor=paper;ClientSize=new Size(968,624);
  FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;DoubleBuffered=true;
  pilot=new Pilot();Icon=pilot.Icon;pilot.Home=this;
  if(File.Exists(index))foreach(var f in File.ReadAllLines(index))if(File.Exists(f))Register(f);
  var titles=new[]{UI.T("游戏列表","Game list"),UI.T("运行实例","Sessions"),UI.T("按键设置","Controls"),
   UI.T("＋ 添加 ROM","+ Add ROM"),UI.T("新建实例","New instance"),UI.T("速查","Reference"),UI.T("语言","Language"),UI.T("关于","About")};
  var handlers=new System.Action[]{()=>Populate(false),()=>Populate(true),pilot.Keyboard,AddGame,()=>pilot.Spawn(),()=>{},()=>{},About};
  var buttons=new Button[titles.Length];
  using(var font=new Font("Microsoft YaHei UI",10.5f,FontStyle.Bold)){
   var widths=Array.ConvertAll(titles,t=>TextRenderer.MeasureText(t,font).Width);
   int left=245,spare=ClientSize.Width-left-12;
   foreach(int width in widths)spare-=width;
   for(int i=0;i<titles.Length;i++){
    int width=widths[i]+spare/(titles.Length-i);
    buttons[i]=Action(titles[i],left,18,width,44,Color.White,ink,handlers[i]);
    left+=width;spare-=width-widths[i];
   }
  }

  referenceMenu.Items.Add(UI.T("遇敌查询","Encounter Lookup"),null,(a,b)=>BeginInvoke(new Action(()=>Pilot.FindWild(this,Current==null?"BPE":GroupOf(Current)))));
  referenceMenu.Items.Add(UI.T("偏移值与等待画面","Offsets and waiting screens"),null,(a,b)=>BeginInvoke(new Action(ShowReference)));
  buttons[5].Click+=(o,e)=>referenceMenu.Show(buttons[5],0,buttons[5].Height);
  buttons[5].Disposed+=(o,e)=>referenceMenu.Dispose();
  var language=buttons[6];
  language.Click+=(o,e)=>{
   var menu=new ContextMenuStrip();
   foreach(string name in new[]{"简体中文","English"}){
    bool english=name=="English";
    var item=new ToolStripMenuItem(name){Checked=UI.English==english};
    item.Click+=(sender,args)=>{
     if(UI.English==english)return;
     UI.SelectLanguage(english);
     if(pilot.NativeRunning||RunningPt||pilot.Visible){MessageBox.Show(this,UI.T("下次启动生效","Applied on next launch"));return;}
     Application.Restart();
    };
    menu.Items.Add(item);
   }
   menu.Closed+=(sender,args)=>BeginInvoke(new MethodInvoker(menu.Dispose));
   menu.Show(language,0,language.Height);
  };
  BuildSections();
  list.SelectionMode=SelectionMode.One;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=72;
  list.BackColor=paper;list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;
  int hoverRow=-1;
  Action<int> hover=row=>{
   if(row==hoverRow)return;
   int old=hoverRow;hoverRow=row;
   if(old>=0&&old<list.Items.Count)list.Invalidate(list.GetItemRectangle(old));
   if(row>=0&&row<list.Items.Count)list.Invalidate(list.GetItemRectangle(row));
  };
  list.Cursor=Cursors.Hand;
  list.MouseMove+=(o,e)=>hover(list.IndexFromPoint(e.Location));
  list.MouseLeave+=(o,e)=>hover(-1);
  list.MouseUp+=(o,e)=>{
   if(sessions||e.Button!=MouseButtons.Right)return;
   int row=list.IndexFromPoint(e.Location);
   if(row<0)return;
   list.SelectedIndex=row;
   var menu=new ContextMenuStrip();
   if(Current!=null&&(DsGame||Platform(GroupOf(Current))=="GBA"))menu.Items.Add(UI.T("打开存档位置","Show save in folder"),null,(sender,args)=>OpenSaves());
   if(Current!=null&&(DsGame||Platform(GroupOf(Current))=="GBA"))
    menu.Items.Add(UI.T("打开即时存档位置","Open save states folder"),null,(sender,args)=>{
     var dir=GameFolder("states",codes[Current]);Directory.CreateDirectory(dir);
     Process.Start("explorer.exe","\""+dir+"\"");
    });
   if(Current!=null)menu.Items.Add(UI.T("打开截图位置","Open screenshots folder"),null,(sender,args)=>{
    try{Process.Start("explorer.exe","\""+ShotFolder(codes[Current])+"\"");}
    catch(Exception error){MessageBox.Show(this,error.Message);}
   });
   if(DsGame&&RunningPt&&Current==ptGame)menu.Items.Add(UI.T("自动驾驶","Autopilot"),null,(sender,args)=>DsToolsMenu());
   menu.Items.Add(UI.T("从游戏列表移除    Del","Remove from library    Del"),null,(sender,args)=>RemoveGame());
   menu.Closed+=(sender,args)=>BeginInvoke(new MethodInvoker(menu.Dispose));
   menu.Show(list,e.Location);
  };
  list.KeyDown+=(o,e)=>{if(!sessions&&e.KeyCode==Keys.Delete){e.SuppressKeyPress=true;RemoveGame();}};
  list.DrawItem+=(o,e)=>{
   if(e.Index<0)return;
   var g=e.Graphics;bool selected=(e.State&DrawItemState.Selected)!=0;
   var a=e.Bounds;
   g.FillRectangle(Brushes.White,a);
   a.Inflate(0,-2);
   string name=list.Items[e.Index].ToString();
   var accent=sessions?ink:GameColor(name);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   if(selected)Fill(g,Color.FromArgb(28,accent),a,8);
   else if(e.Index==hoverRow)Fill(g,Color.FromArgb(245,247,249),a,8);
   if(sessions)Draw(g,name,a.X+14,a.Y,a.Width-28,a.Height,11,ink,true);
   else{
    GamePortrait(g,name,a);
    Draw(g,GameName(name),a.X+60,a.Y,a.Width-110,a.Height,10.5f,selected?accent:ink,selected);
    Draw(g,Platform(name),a.Right-46,a.Y,40,a.Height,9,selected?accent:muted,false,true);
   }
  };
  version.FlatStyle=FlatStyle.Flat;version.FlatAppearance.BorderSize=0;
  version.Cursor=Cursors.Hand;
  version.SetBounds(314,217,playWidth,38);
  version.Paint+=(o,e)=>{
   var g=e.Graphics;
   g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(night);
   if(Current==null)return;
   bool hot=version.ClientRectangle.Contains(version.PointToClient(Cursor.Position))||version.Focused;
   Fill(g,hot?Color.FromArgb(64,83,104):Color.FromArgb(42,57,77),version.ClientRectangle,8);
   DrawVariant(g,Current,version.Width,version.Height,false,true);
  };
  version.Click+=(o,e)=>VersionMenu();
  version.PreviewKeyDown+=(o,e)=>{if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up)e.IsInputKey=true;};
  version.KeyDown+=(o,e)=>{
   if(e.KeyCode==Keys.F4||(e.Alt&&e.KeyCode==Keys.Down)){e.SuppressKeyPress=true;VersionMenu();}
   else if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){
    e.SuppressKeyPress=true;
    int nextVariant=variantIndex+(e.KeyCode==Keys.Down?1:-1);
    if(nextVariant>=0&&nextVariant<variants.Count)ChooseVariant(nextVariant);
   }
  };
  hoverTimer.Tick+=(o,e)=>AnimateCover();

  MouseMove+=(o,e)=>HoverCover(e.Location);
  MouseLeave+=(o,e)=>HoverCover(new Point(-1,-1));
  FormClosed+=(o,e)=>{hoverTimer.Dispose();foreach(var image in portraits.Values)image.Dispose();};
  Controls.Add(version);
  list.SelectedIndexChanged+=(o,e)=>SelectGroup();list.DoubleClick+=(o,e)=>Launch(0);Controls.Add(list);
  play=Action(UI.T("启动游戏","Start game"),282,272,playWidth,53,Color.FromArgb(255,205,72),ink,()=>Launch(0));
  catch3=Action(UI.T("捕捉乱数","Capture RNG"),290,523,318,45,Color.White,ink,()=>Launch(21),"capture");
  virus=Action(UI.T("宝可病毒","Pokérus"),626,523,318,45,Color.White,ink,()=>Launch(22),"virus");
  wild=Action(UI.T("野生乱数","Wild encounters"),626,433,318,45,Color.White,ink,()=>Launch(18),"wild");
  egg=Action(UI.T("孵化乱数","Eggs"),626,478,318,45,Color.White,ink,()=>Launch(19),"egg");
  starter=Action(UI.T("定点乱数","Static Encounters"),290,478,318,45,Color.White,ink,()=>Launch(4),"starter");
  ids=Action(UI.T("表里 ID 乱数","Trainer IDs"),290,433,654,45,Color.White,ink,()=>Launch(1),UI.T("生成 TID 与 SID","Generate TID and SID"));
  seedTime=Action("Seed to Time",290,523,318,45,Color.White,ink,()=>new SeedTimeWindow().Show(this),"seed");
  newStarter=Action(UI.T("新档异色御三家","Shiny starter"),290,568,654,45,Color.White,ink,()=>{
   if(active!=null&&active!=Current){Launch(1);return;}
   if(!pilot.CanPlan){MessageBox.Show(this,UI.T("请先停止当前任务。","Stop the current task first."));return;}
   var item=pilot.ChooseStarter(this);
   if(item==null)return;
   Launch(1);
   if(active==Current)pilot.ApplyStarterPlan(item);
  },"plan");
  capture=Action(UI.T("捕捉计算器","Capture"),626,433,318,45,Color.White,ink,()=>Launch(5),UI.T("野生单打  各球种捕获预测","Wild singles"));
  tracker=Action(UI.T("队伍面板","Party tracker"),290,433,654,45,Color.White,ink,()=>Launch(5),"tracker");
  remove=Action(UI.T("移除当前版本","Remove version"),16,554,234,44,Color.White,ink,RemoveGame);
  empty=Action(UI.T("请添加游戏 ROM","Add a game ROM"),374,324,220,48,Color.White,gameAccent,AddGame);
  ScanRoms();
  var rescan=new Timer{Interval=2500};
  EventHandler refreshRoms=(o,e)=>{
   if(importing||sessions||!Visible||IsDisposed)return;
   var selected=Current;
   if(ScanRoms()){Populate(false);if(selected!=null)SelectRom(selected);}
  };
  Activated+=refreshRoms;
  rescan.Tick+=refreshRoms;
  rescan.Start();
  FormClosed+=(o,e)=>rescan.Dispose();
  Populate(false);ActiveControl=games.Count==0?empty:play;
  FormClosing+=(o,e)=>{if(active!=null&&pilot.Visible&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();pilot.Activate();}};
  FormClosed+=(o,e)=>{foreach(var cover in covers.Values)if(cover!=null)cover.Dispose();tip.Dispose();pilot.CloseStaticWindow();pilot.Dispose();};
 }
 public void Return(){Populate(false);Show();Activate();}
 public void EndNative(){active=null;UpdateState();}
 public void End(){active=null;Close();}
}


