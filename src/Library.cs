using System;
using System.IO;
using System.Linq;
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
 // Cover hues with darker values for legible text and white step numbers.
 internal static Color GameColor(string code){
  switch(code!=null&&code.Length>=3?code.Substring(0,3):""){
   case "AXV":return Color.FromArgb(162,34,66);
   case "AXP":return Color.FromArgb(57,72,154);
   case "BPR":return Color.FromArgb(166,59,18);
   case "BPG":return Color.FromArgb(66,112,28);
   case "BPE":return Color.FromArgb(0,104,77);
   case "GC6":return Color.FromArgb(135,67,38);
   case "GXX":return Color.FromArgb(71,54,145);
   case "ADA":return Color.FromArgb(40,87,139);
   case "APA":return Color.FromArgb(152,63,105);
   case "CPU":return Color.FromArgb(118,65,61);
   case "IPK":return Color.FromArgb(133,86,6);
   case "IPG":return Color.FromArgb(71,93,123);
   case "IRB":return Color.FromArgb(53,52,67);
   case "IRA":return Color.FromArgb(80,101,112);
   case "IRE":return Color.FromArgb(0,98,130);
   case "IRD":return Color.FromArgb(158,55,56);
   case "EKJ":return Color.FromArgb(18,85,149);
   case "EK2":return Color.FromArgb(156,37,77);
   case "ECR":return Color.FromArgb(171,32,43);
   case "ECL":return Color.FromArgb(24,74,153);
   case "BND":return Color.FromArgb(153,80,9);
   case "BNE":return Color.FromArgb(84,53,147);
   case "A2A":return Color.FromArgb(153,51,33);
   case "A2B":return Color.FromArgb(105,59,137);
   default:return UI.Primary;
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
  coverBounds=DrawExhibitBase(g,r,cover,accent);
  if(Current==null||coverBounds.IsEmpty)return;
  string group=GroupOf(Current);
  if(Platform(group)=="GBA"||Generation(group)==4)
   DrawCoverFoil(g,coverBounds,tiltX,tiltY,lift);
 }
 static Rectangle DrawExhibitBase(Graphics g,Rectangle r,Image cover,Color accent){
  var saved=g.Save();
  try{
   g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var mask=Round(r,18)){
    using(var bg=new SolidBrush(night))g.FillPath(bg,mask);
    g.SetClip(mask,CombineMode.Intersect);
   }
   // Keep the controls on solid navy. Use the same backdrop for all box ratios.
   int start=r.Left+240;
   if(start<r.Right){
    using(var wash=new LinearGradientBrush(new Point(start-2,r.Top),new Point(r.Right+2,r.Top),night,accent)){
     wash.WrapMode=WrapMode.TileFlipX;
     wash.Blend=new Blend{Positions=new[]{0f,.16f,.65f,1f},Factors=new[]{0f,.05f,.78f,1f}};
     g.FillRectangle(wash,start,r.Top,r.Right-start,r.Height);
    }
    using(var stripe=new SolidBrush(Color.FromArgb(12,Color.White))){
     foreach(int[] band in new[]{new[]{26,13},new[]{47,42},new[]{266,7},new[]{283,52}}){
      int left=start+band[0],right=left+band[1],slant=r.Height/2;
      g.FillPolygon(stripe,new[]{new Point(left,r.Bottom),new Point(right,r.Bottom),
       new Point(right+slant,r.Top),new Point(left+slant,r.Top)});
     }
    }
   }
   if(cover==null)return Rectangle.Empty;
   double scale=Math.Min(363.0/cover.Width,232.0/cover.Height);
   int w=Math.Max(1,(int)Math.Round(cover.Width*scale)),h=Math.Max(1,(int)Math.Round(cover.Height*scale));
   var dest=new Rectangle(r.Right-200-w/2,r.Y+(r.Height-h)/2,w,h);
   using(var shade=new SolidBrush(Color.FromArgb(10,Color.Black))){
    for(int i=9;i>=1;i--){
     var shadow=Rectangle.Inflate(dest,i,i);shadow.Offset(0,4);
     g.FillRectangle(shade,shadow);
    }
   }
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   using(var edges=new System.Drawing.Imaging.ImageAttributes()){
    edges.SetWrapMode(WrapMode.TileFlipXY);
    g.DrawImage(cover,dest,0,0,cover.Width,cover.Height,GraphicsUnit.Pixel,edges);
   }
   return dest;
  }finally{g.Restore(saved);}
 }
 // One transparent layer in print coordinates. Only the reflection changes.
 sealed class FoilFacet {
  internal PointF[] outline;
  internal float angle,phase;
  internal RectangleF bounds;
 }
 static readonly Color[] foilSpectrum={Color.DeepSkyBlue,Color.Aquamarine,Color.PaleGreen,Color.LemonChiffon,Color.Gold,Color.LightSalmon,Color.Violet,Color.CornflowerBlue};
 static readonly FoilFacet[] foil=MakeFoil();
 static FoilFacet[] MakeFoil(){
  var rng=new Random(413);
  var facets=new List<FoilFacet>();
  for(int row=0;row<14;row++)for(int col=0;col<23;col++){
   float u=16*col+12*(float)rng.NextDouble(),v=16*row+12*(float)rng.NextDouble();
   float radius=4+11*(float)rng.NextDouble(),angle=6.28f*(float)rng.NextDouble();
   var shape=new PointF[rng.Next(3,6)];
   for(int k=0;k<shape.Length;k++){
    double a=angle+Math.PI*2*(k+.3*rng.NextDouble())/shape.Length;
    float length=radius*(.6f+.4f*(float)rng.NextDouble());
    shape[k]=new PointF(u+length*(float)Math.Cos(a),v+length*(float)Math.Sin(a));
   }
   facets.Add(new FoilFacet{outline=shape,bounds=new RectangleF(u-radius,v-radius,radius*2,radius*2),
    angle=angle,phase=(float)rng.NextDouble()});
  }
  return facets.ToArray();
 }
 static void DrawCoverFoil(Graphics g,Rectangle dest,float x,float y,float light){
  if(light<=0||dest.Width<=0||dest.Height<=0)return;
  var state=g.Save();
  try{
   g.SetClip(dest,CombineMode.Intersect);
   g.TranslateTransform(dest.X,dest.Y);
   float scale=Math.Max(dest.Height/216f,dest.Width/360f);
   g.ScaleTransform(scale,scale);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   foreach(var facet in foil){
    var b=facet.bounds;
    if(b.Left*scale>=dest.Width)continue;
    double phase=facet.phase+.31*x+.22*y+.0017*b.X-.001*b.Y;
    double incidence=Math.Max(0,1-4*Math.Abs(phase-Math.Round(phase)));
    int alpha=(int)(light*incidence*incidence*162);
    if(alpha<3)continue;
    int hue=(int)(16+facet.angle*2+2*x-y)%foilSpectrum.Length;
    using(var gradient=new LinearGradientBrush(b,Color.FromArgb(alpha,foilSpectrum[hue]),
     Color.FromArgb(alpha/2,foilSpectrum[(hue+2)%foilSpectrum.Length]),facet.angle*57.3f))
     g.FillPolygon(gradient,facet.outline);
   }
  }finally{g.Restore(state);}
 }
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
 Button catch3,virus,wild,egg,newStarter,starter,remove,empty,play,ids,seedTime,capture,tracker,ctrFinder,ctrSaves;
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
  if(Installed3ds(path))return UI.T("已安装","Installed");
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
  using(var d=new Form{Text=UI.T("偏移值记录","Offset log"),Icon=owner.Icon,Font=owner.Font,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(720,370)}){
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
  foreach(var dir in GuideImages.Entries(root,true)){
   var id=Path.GetFileName(dir);if(!memo.ContainsKey(id))memo[id]=new Dictionary<string,string>();
  }
  if(memo.ContainsKey("IPKJ")&&!memo.ContainsKey("IPGJ"))memo["IPGJ"]=new Dictionary<string,string>();
  if(Directory.Exists(local))foreach(var file in Directory.GetFiles(local,"????-*-*.txt")){
   string[] parts=Path.GetFileNameWithoutExtension(file).Split('-');
   if(parts.Length!=4||parts[0].Length!=4||(parts[2]!="held"&&parts[2]!="pickup"))continue;
   if(!memo.ContainsKey(parts[0]))memo[parts[0]]=new Dictionary<string,string>();
  }
  using(var d=new Form{Text=UI.T("偏移值与等待画面","Offsets and waiting screens"),Icon=Icon,Font=Font,BackColor=Color.White,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,ClientSize=new Size(720,400)}){
   var game=new ComboBox{Name="GuideGame",AccessibleName=UI.T("游戏","Game"),DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=16,IntegralHeight=false,DropDownHeight=320};
   var generation=new ComboBox{Name="GuideGeneration",DropDownStyle=ComboBoxStyle.DropDownList};
   generation.SetBounds(16,15,139,32);d.Controls.Add(generation);
   game.SetBounds(165,15,226,32);
   var pick=new ComboBox{Name="GuideLanguage",AccessibleName=UI.T("语言","Language"),DropDownStyle=ComboBoxStyle.DropDownList};
   pick.SetBounds(401,15,145,32);
   if(Program.DebugMode){
    var logs=new Button{Text=UI.T("偏移值记录","Offset log")};logs.SetBounds(564,12,140,34);
    logs.Click+=(o,e)=>ShowOffsetLog(d,"*.tsv",null);
    d.Controls.Add(logs);
   }
   var rows=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable};
   rows.SetBounds(16,58,340,325);rows.Columns.Add(UI.T("项目","Action"),156);rows.Columns.Add(UI.T("偏移值","Offset"),157);rows.ShowItemToolTips=true;
   var empty=new Label{Text=UI.T("暂无等待画面","No screenshot"),TextAlign=ContentAlignment.MiddleCenter};
   empty.SetBounds(368,105,336,224);d.Controls.AddRange(new Control[]{game,pick,rows,empty});
   var pic=Pilot.StepPicture(d,()=>d.Text);pic.Bounds=empty.Bounds;pic.BringToFront();
   Action clear=()=>{var old=pic.Image;pic.Image=null;if(old!=null)old.Dispose();};
   rows.SelectedIndexChanged+=(o,e)=>{
    clear();pic.Hide();if(rows.SelectedItems.Count==0)return;
    string path=(string)rows.SelectedItems[0].Tag;
    if(path!=null&&GuideImages.Exists(path)){pic.Image=GuideImages.Load(path);pic.Show();}
   };
   var groups=new List<string>();
   var available=releaseOrder.Where(k=>memo.Keys.Any(v=>v.StartsWith(k))).ToList();
   var generations=available.Select(Generation).Distinct().ToList();
   foreach(int gen in generations)generation.Items.Add(GenerationLabel(gen));
   var english=File.ReadAllLines(Pilot.Resource(@"assets\gen3\species_en.txt"));
   var names=UI.English?english:File.ReadAllLines(Pilot.Resource(@"assets\gen3\species_zh.txt"));
   Func<string,string> captionFor=key=>{
    switch(key){
     case "starters":return UI.T("御三家","Starters");
     case "roamer":return UI.T("游走","Roamer");
     case "roam-door":return UI.T("游走（门口）","Roamer (door)");
     case "roam-cry":return UI.T("游走（叫声）","Roamer (cry)");
     case "roam-final":return UI.T("游走（最后一句）","Roamer (last line)");
     case "roam-penultimate":return UI.T("游走（倒数第二句）","Roamer (penultimate line)");
    }
    var parts=key.Split('-');
    int n;
    if(parts[0]=="static"&&int.TryParse(parts.Last(),out n)&&n>0&&n<=names.Length)return names[n-1];
    int index=Array.FindIndex(english,v=>String.Equals(v,parts[0],StringComparison.OrdinalIgnoreCase));
    if(index<0)return key;
    return names[index]+(key.EndsWith("-return")?UI.T("（返回后）"," (return)"):key.EndsWith("-field")?UI.T("（场景中）"," (field)"):"");
   };
   var ids=new List<string>();
   string initial=Current==null?null:codes[Current];
   char preferred=initial!=null&&initial.Length>=4?initial[3]:'J';
   bool rebuilding=false;
   game.SelectedIndexChanged+=(o,e)=>{
    if(game.SelectedIndex<0)return;
    rebuilding=true;
    ids.Clear();pick.Items.Clear();
    string key=groups[game.SelectedIndex];
    foreach(char suffix in "JEODFISKPA"){
     string variant=key+suffix;
     if(!memo.ContainsKey(variant))continue;
     ids.Add(variant);
     // The 3DS title is multilingual. Label the language in the waiting screen.
     pick.Items.Add(variant=="BNDA"||variant=="BNEA"||variant=="A2AA"||variant=="A2BA"?UI.T("简体中文","Simplified Chinese"):
      variant=="EK2J"||variant=="EKJJ"||variant=="ECRJ"||variant=="ECLJ"?UI.T("日语","Japanese"):Lang(variant));
    }
    pick.Enabled=ids.Count>1;
    int index=ids.IndexOf(key+preferred);
    if(index<0&&(preferred=='E'||preferred=='O'))index=ids.FindIndex(v=>v[3]=='E'||v[3]=='O');
    if(ids.Count>0)pick.SelectedIndex=Math.Max(0,index);
    rebuilding=false;
   };
   pick.SelectedIndexChanged+=(o,e)=>{
    string previous=!rebuilding&&rows.SelectedItems.Count>0?rows.SelectedItems[0].Text:null;
    clear();pic.Hide();rows.Items.Clear();if(pick.SelectedIndex<0)return;string id=ids[pick.SelectedIndex];var notes=memo[id];
    if(!rebuilding)preferred=id[3];
    bool hoenn=id.StartsWith("BPE")||id.StartsWith("AXV")||id.StartsWith("AXP");
    bool kantogame=id.StartsWith("BPR")||id.StartsWith("BPG");
    // Sort guides and memo-only entries together, independently of the display language.
    string[] order=hoenn?
     "birch tid sid starter 1-277 1-280 1-283 capture pokerus sweet-scent fishing rock-smash egg-held egg-pickup 1-360 Fossils 1-388 1-390 1-385 Castform 2-317 2-317-field Kecleon painting 2-100 2-100-2 2-100-3 Voltorb 2-101 2-101-2 2-401 2-402 2-403 2-406 Regirock Regice Registeel Rayquaza Roamer roamer 3-407 3-408 1-398 1-152 1-155 1-158 2-404 2-405 2-185 2-407 2-408 2-151 2-410 2-249 2-250 Kyogre Groudon Sudowoodo".Split(' '):
     kantogame?"seed tid sid starter 1-1 1-4 1-7 capture pokerus sweet-scent fishing rock-smash 1-129 1-133 1-35 1-63 1-127 1-147 1-123 1-137 1-106 1-107 1-131 2-143 2-143-2 1-138 1-140 1-142 2-97 2-101 2-101-2 2-144 2-145 2-146 1-175 egg-held egg-pickup 3-243 3-244 3-245 2-150 2-249 2-250 2-410".Split(' '):new string[0];
    var entries=new SortedList<int,ListViewItem>();
    Action<string,ListViewItem> add=(key,row)=>{
     int rank=Array.IndexOf(order,key);
     entries.Add((rank<0?order.Length:rank)*10000+entries.Count,row);
    };
    var used=new HashSet<string>();
    string group=id.Substring(0,3);
    pic.Bounds=Platform(group)=="3DS"?new Rectangle(empty.Left,rows.Top,empty.Width,rows.Height):empty.Bounds;
    foreach(var scene in CtrStarterScene.List(group)){
     if(Path.GetFileName(Path.GetDirectoryName(scene.Guide))!=id)continue;
     add(Path.GetFileNameWithoutExtension(scene.Guide),new ListViewItem(new[]{scene.Name,scene.Offsets}){Tag=scene.Guide,ToolTipText=scene.Prompt});
    }
    foreach(string item in new[]{"name-confirmation|TID/SID（确认名字）|TID/SID (confirm name)|","bayleef|月桂叶|Bayleef|","quilava|火岩鼠|Quilava|","croconaw|蓝鳄|Croconaw|","makuhita|幕下力士|Makuhita|","swablu-before|青绵鸟（对话前）|Swablu (before dialogue)|","swablu|青绵鸟|Swablu|","yanma|蜻蜻蜓|Yanma|","communication|通信设置|Communication|","cgear|C-Gear|C-Gear|","starter|御三家|Starters|","pansage|花椰猴|Pansage|","birch|TID/SID|TID/SID|","tid|TID|TID|tid","sid|SID|SID|sid","sweet-scent|甜甜香气|Sweet Scent|wild-0-0","sweet-scent|冲浪|Surf|wild-1-0","fishing|破旧钓竿|Old Rod|wild-2-0","fishing|好钓竿|Good Rod|wild-3-0","fishing|厉害钓竿|Super Rod|wild-4-0","rock-smash|碎岩|Rock Smash|wild-5-0","egg-held|蛋生成（最后一步）|Held (last step)|held-*","egg-pickup|蛋领取（A）|Pickup (A)|pickup-0","capture|捕捉|Capture|capture","pokerus|宝可病毒|Pokérus|pokerus","painting|绘画乱数|Painting RNG|painting","seed|Seed Bot|Seed Bot|"}){
     var f=item.Split('|');var path=Path.Combine(root,id,f[0]+".png");
     if(!(hoenn||kantogame)){
      if(f[3]=="wild-1-0"||f[3]=="wild-3-0"||f[3]=="wild-4-0")continue;
      if(f[0]=="fishing")f=new[]{"fishing","钓鱼","Fishing",""};
     }
     if(f[0]=="starter"&&(hoenn||kantogame))continue;
     if(f[0]=="birch"&&id.StartsWith("GC6"))continue;
     if(id=="IPGJ"&&f[0]=="tid"&&!GuideImages.Exists(path))path=Path.Combine(root,"IPKJ","tid.png");
     if(id=="AXPJ"&&f[0]=="birch"&&!GuideImages.Exists(path))path=Path.Combine(root,"AXVJ","birch.png");
     string key=f[0]=="painting"?"Painting":f[2];string value="—";
     if(f[0]=="tid"&&id.StartsWith("GC6"))continue;
     if(f[0]=="birch"){
      string setting=Path.Combine(local,id+"-pair.txt");
      int n;if(File.Exists(setting)&&int.TryParse(File.ReadAllText(setting),out n))value=n.ToString();
     }
     if(f[3]!=""&&Directory.Exists(local)){
      var files=Directory.GetFiles(local,id+"-*-"+f[3]+".txt");
      bool egg=f[0].StartsWith("egg-");
      if(egg)Array.Sort(files,(a,b)=>File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
      foreach(var file in files){
       int n;
       if(!Int32.TryParse(File.ReadAllText(file),out n)||(egg||f[3].StartsWith("wild-"))&&(n<=0||n>10000))continue;
       string rev=Path.GetFileName(file).Split('-')[1];
       value=(value=="—"?"":value+", ")+rev+" → "+n;
       if(egg)break;
      }
     }
     bool hasLocal=value!="—";
     if(!hasLocal&&(hoenn||kantogame)){
      int preset=f[3].StartsWith("wild-")?Pilot.WildOffset(id,0,f[3][5]-'0'):
       f[0].StartsWith("egg-")?Pilot.EggOffset(id,f[0]=="egg-pickup"):0;
      if(preset>0)value=preset.ToString();
     }
     if(value=="—"&&notes.ContainsKey(key))value=notes[key].Split('|')[1];
     if(!GuideImages.Exists(path)&&value=="—")continue;
     bool dynamicId=id.StartsWith("GC6")&&f[0]=="name-confirmation";
     if(dynamicId)value=UI.T("动态校准","Dynamic");
     string detail=value;
     if(hasLocal&&value.IndexOf(", ")<0&&value.Contains(" → "))value=value.Substring(value.IndexOf(" → ")+3);
     used.Add(key);
     add(f[0],new ListViewItem(new[]{f[UI.English?2:1],value}){Tag=path,ToolTipText=dynamicId?UI.T("每次自动确认时重新校准偏移值","Recalibrated on each automatic confirmation"):hasLocal?UI.T("本地记录  ","Local record  ")+detail:value=="—"?"":UI.T("备忘录","Notes")});
    }
    if(hoenn||kantogame){
     // Use the same site, source, trigger and measured offset as the automation panel.
     used.UnionWith(new[]{"Starters","Fossils","Voltorb","Kecleon","Castform","Beldum","Lileep","Anorith","Regirock","Regice","Registeel","Rayquaza","Roamer","Kyogre","Groudon","Sudowoodo","Southern Island","Lugia","Deoxys","Snorlax"});
     foreach(var encounter in Pilot.StaticTableFor(id)){
      string tag=encounter.FieldKecleon?"2-317-field":encounter.Source+"-"+encounter.Species+encounter.SiteSuffix;
      string path=Pilot.GuideFile(id,encounter);
      int options=encounter.Source*10000+(encounter.StepUp(id)?1064:1001);
      string offset=encounter.FieldKecleon?Pilot.FieldKecleonOffset(id,0,options):Pilot.DefaultOffset(id,0,encounter.Species,options);
      var values=new SortedDictionary<int,string>();
      if(Directory.Exists(local)){
       foreach(string file in Directory.GetFiles(local,id+"-*-"+encounter.OffsetKey(options)+".txt")){
        int revision,n;
        if(int.TryParse(Path.GetFileName(file).Split('-')[1],out revision)&&
           int.TryParse(File.ReadAllText(file),out n)&&n>=0&&n<=1024)values[revision]=n.ToString();
       }
      }
      string tip=UI.T("实测值","Measured");
      if(values.Count>0){
       var revisions=new List<string>();
       foreach(var value in values)revisions.Add("Rev "+value.Key+" → "+value.Value);
       tip=UI.T("本地记录  ","Local record  ")+string.Join(", ",revisions);
       offset=values.Count==1&&values.ContainsKey(0)?values[0]:string.Join(", ",revisions);
      }
      string title=encounter.ToString();
      if(encounter.FieldKecleon)title=UI.T("变隐龙 ","Kecleon ")+encounter.Site;
      if(encounter.Species==407||encounter.Species==408)title+=encounter.Source==3?" Lv.40":" Lv.50";
      add(tag,new ListViewItem(new[]{title,offset==""?"—":offset}){Tag=path,ToolTipText=title+"  "+tip});
     }
    }
    var shown=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(ListViewItem row in entries.Values)if(row.Tag is string)shown.Add((string)row.Tag);
    string folder=Path.Combine(root,id);
    foreach(var file in GuideImages.Entries(folder,false)){
     if(!shown.Add(file))continue;
     string caption=Path.GetFileNameWithoutExtension(file);
     // Route handoffs belong only in the automation guide.
     if(caption=="tower-entry"||caption.StartsWith("pier-",StringComparison.OrdinalIgnoreCase))continue;
     if(id.StartsWith("GC6")&&caption=="tid")continue;
     add(caption,new ListViewItem(new[]{captionFor(caption),"—"}){Tag=file});
    }
    foreach(var n in notes)if(!used.Contains(n.Key))add(n.Key,new ListViewItem(new[]{UI.English?n.Key:n.Value.Split('|')[0],n.Value.Split('|')[1]}){ToolTipText=UI.T("备忘录","Notes")});
    foreach(var row in entries.Values)rows.Items.Add(row);
    if(rows.Items.Count>0){
     var target=rows.Items.Cast<ListViewItem>().FirstOrDefault(r=>r.Text==previous)??rows.Items[0];
     target.Selected=true;target.EnsureVisible();
    }
   };
   generation.SelectedIndexChanged+=(o,e)=>{
    groups.Clear();game.Items.Clear();
    foreach(string k in available.Where(k=>Generation(k)==generations[generation.SelectedIndex])){
     groups.Add(k);game.Items.Add(GameName(k)+(Generation(k)==3?UI.T("（"," (")+(Platform(k)=="GC"?"NGC":Platform(k))+UI.T("）",")"):""));
    }
    game.SelectedIndex=Math.Max(0,groups.FindIndex(k=>initial!=null&&initial.StartsWith(k)));
   };
   d.Shown+=(o,e)=>{
    string key=available.Find(k=>initial!=null&&initial.StartsWith(k));
    if(generations.Count>0)generation.SelectedIndex=key==null?0:generations.IndexOf(Generation(key));
   };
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
     case ".app":
      s.Position=0x11c;
      if(r.ReadUInt32()!=0x00040000)return null;
      goto case ".cxi";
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
 string ctrSession;
 CtrStarterForm ctrStarter;
 bool HasCtrStarter(string path){
  return path!=null&&active==path&&ctrSession!=null&&external!=null&&!external.HasExited&&
   codes.ContainsKey(path)&&CtrStarterScene.Supports(GroupOf(path));
 }
 void OpenCtrStarter(string path){
  if(!HasCtrStarter(path))return;
  if(ctrStarter==null||ctrStarter.IsDisposed){
   ctrStarter=new CtrStarterForm(external,ctrSession,GroupOf(path),Icon);
   ctrStarter.Show();
   return;
  }
  if(ctrStarter.WindowState==FormWindowState.Minimized)ctrStarter.WindowState=FormWindowState.Normal;
  ctrStarter.Activate();
 }
 void CloseCtrSession(){
  ctrSession=null;
  if(ctrStarter!=null&&!ctrStarter.IsDisposed)ctrStarter.Close();
  ctrStarter=null;
 }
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
 string dolphinFolder,dolphinUser;
 [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern IntPtr quietSession(int pid);
 [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
 static extern void restoreSession(IntPtr session);
 sealed class HitNotice:Form{
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x08000000;return cp;}}
 }
 internal sealed class AutoSound:IDisposable{
  IntPtr audio;
  Timer timer;
  Process game;
  public void Hit(Form owner,string code,string channel){
   Dispose();
   if(Pilot.PauseOnHit&&!string.IsNullOrEmpty(channel)){
    try{File.WriteAllText(channel+".pause","1");}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   NotifyHit(owner,GameName(code.Substring(0,3)));
  }
  public void Start(Form owner,Process process){
   Dispose();
   if(process==null||!Pilot.Alerts().StartsWith("1"))return;
   game=process;
   owner.Disposed-=Closed;owner.Disposed+=Closed;
   timer=new Timer{Interval=150};timer.Tick+=Check;timer.Start();Check(null,null);
  }
  void Closed(object sender,EventArgs e){Dispose();}
  void Check(object sender,EventArgs e){
   try{if(game.HasExited){Dispose();return;}if(audio==IntPtr.Zero)audio=quietSession(game.Id);}
   catch(InvalidOperationException){Dispose();}
  }
  public void Dispose(){
   if(timer!=null){timer.Dispose();timer=null;}
   if(audio!=IntPtr.Zero){restoreSession(audio);audio=IntPtr.Zero;}
  }
 }
#if !NDS_LAB
 static HitNotice notice;
#endif
 internal static void NotifyHit(Form owner,string game,bool other=false){
#if !NDS_LAB
  string flags=Pilot.Alerts().PadRight(4,'1');
  string title=other?UI.T("遇到其他异色","Other shiny found"):UI.T("已成功击中目标","Target reached");
  var icon=owner.Icon??SystemIcons.Information;
  if(flags[3]=='1'){
   if(notice!=null)notice.Dispose();
   var box=notice=new HitNotice{Icon=icon,Text="PokeRNGPilot",ClientSize=new Size(336,88),StartPosition=FormStartPosition.Manual,ShowInTaskbar=false,TopMost=true,FormBorderStyle=FormBorderStyle.None,BackColor=Color.White};
   var screen=Screen.FromControl(owner).WorkingArea;
   box.Location=new Point(screen.Right-box.Width-16,screen.Bottom-box.Height-16);
   var bold=new Font("Microsoft YaHei UI",12,FontStyle.Bold);
   var sub=new Font("Microsoft YaHei UI",9);
   box.Disposed+=(o,e)=>{bold.Dispose();sub.Dispose();};
   box.Paint+=(o,e)=>{
    var g=e.Graphics;
    g.DrawRectangle(Pens.Silver,0,0,box.Width-1,box.Height-1);
    g.DrawIcon(icon,new Rectangle(18,28,32,32));
    TextRenderer.DrawText(g,title,bold,new Rectangle(64,14,240,32),Color.FromArgb(30,42,56),TextFormatFlags.VerticalCenter);
    TextRenderer.DrawText(g,game,sub,new Rectangle(64,46,240,26),Color.DimGray,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
    TextRenderer.DrawText(g,"×",bold,new Point(307,6),Color.DimGray);
   };
   box.Cursor=Cursors.Hand;box.Click+=(o,e)=>box.Close();box.Show();
  }
  if(flags[1]=='1')Pilot.PlayHit();
  if(flags[2]=='1'){
   var tray=new NotifyIcon{Icon=icon,Text="PokeRNGPilot",Visible=true};
   var expire=new Timer{Interval=15000};
   expire.Tick+=(o,e)=>{expire.Dispose();tray.Dispose();};expire.Start();
   tray.ShowBalloonTip(5000,title,game,ToolTipIcon.None);
  }
#endif
 }
 void WatchPilotMenu(Process child,string path,string folder,bool ctr){
  var poll=new Timer{Interval=100};
  IntPtr audio=IntPtr.Zero;
  string advancing=Path.Combine(folder,"advancing"),hit=Path.Combine(folder,"hit");
  Action release=()=>{if(audio!=IntPtr.Zero){restoreSession(audio);audio=IntPtr.Zero;}};
  poll.Disposed+=(o,e)=>{release();};
  string request=Path.Combine(folder,"menu.request"),visible=Path.Combine(folder,"party.visible");
  poll.Tick+=(o,e)=>{
   if(IsDisposed||external!=child||active!=path||child.HasExited){poll.Dispose();return;}
   try{
    if(!ctr){
    bool advancingNow=File.Exists(advancing);
    if(!advancingNow)release();
    if(advancingNow||File.Exists(hit)){
     string flags=Pilot.Alerts().PadRight(3,'0');
     if(advancingNow&&flags[0]=='1'){
      if(audio==IntPtr.Zero)audio=quietSession(child.Id);
     }else release();
     if(File.Exists(hit)){
      string result=File.ReadAllText(hit);
      if(result.Length==0)return;
      File.Delete(hit);
      NotifyHit(this,externalTitle,result=="12");
     }
    }
    }
    bool? embedded=ctr?null:pilot.EmbeddedCubeParty(path);
    if(embedded.HasValue)CloseConsole(child);
    bool shown=embedded??(monitor!=null&&!monitor.IsDisposed&&monitor.Game==child&&monitor.Visible);
    if(shown!=File.Exists(visible)){
     if(shown)File.WriteAllText(visible,"1");else File.Delete(visible);
    }
    if(!File.Exists(request))return;
    string action=File.ReadAllText(request);
    File.Delete(request);
    if(action=="party"){
     if(embedded.HasValue)pilot.EmbeddedCubeParty(path,!shown);
     else if(shown)monitor.Close();else ShowConsole();
    }else if(ctr){
     if(action=="static")OpenCtrStarter(path);
     else if(action=="timefinder"&&CtrTimeFinder.Supports(GroupOf(path)))OpenCtrFinder(path);
    }else if(action=="ids")RubyPairs(path);
    else if(action=="capture")OpenDolphinCapture(path);
    else if(action=="static"||action=="spot"&&GroupOf(path)=="GXX")
     OpenDolphinField(path,action=="spot");
   }catch(IOException){}catch(UnauthorizedAccessException){}
  };
  FormClosed+=(o,e)=>poll.Dispose();
  poll.Start();
 }
 void OpenDolphinCapture(string path){
  if(external==null||active!=path||dolphinFolder==null||!ColoRtc(codes[path]))return;
  pilot.OpenSnag(new Pilot.CubeSession{Child=external,Code=codes[path],Directory=dolphinFolder,Path=path});
 }
 void OpenDolphinField(string path,bool spot){
  if(external==null||active!=path||dolphinFolder==null)return;
  CloseConsole(external);
  pilot.OpenCube(new Pilot.CubeSession{Child=external,Spot=spot,Path=path,Code=codes[path],Directory=dolphinFolder,UserFolder=dolphinUser,Revision=revisions[path]});
 }
 void CloseConsole(Process child){
  if(monitor!=null&&!monitor.IsDisposed&&monitor.Game==child)monitor.Close();
 }
 void OpenMonitor(Process process,string code,string platform,string folder){
  if(monitor==null||monitor.IsDisposed||monitor.Game!=process){
   if(monitor!=null&&!monitor.IsDisposed)monitor.Close();
   monitor=new Pilot.ConsoleMonitor(process,code,platform,folder,Icon);monitor.Show();
  }else{monitor.WindowState=FormWindowState.Normal;monitor.Activate();}
 }
 void ShowConsole(){
  if(active!=null&&dolphinFolder!=null&&pilot.EmbeddedCubeParty(active,true).HasValue){
   CloseConsole(external);return;
  }
  if(external!=null&&!external.HasExited&&active!=null)
   OpenMonitor(external,codes[active],Platform(GroupOf(active)),dolphinFolder);
 }

 string externalTitle;
 // GC6J01, bundled Real96 4f31abb82e. Cold boots at 1700000000 and
 // 1700000001 gave F4DA6E0C and F744692C. One second adds 40,500,000.
 // Divide by 32 before inverting the odd multiplier modulo 2^27.
 const uint ColoEpochSeed=0x02683E0C,ColoPeriod=1u<<27;
 static readonly DateTime ColoEpoch=new DateTime(2000,1,1,0,0,0,DateTimeKind.Utc);
 struct ClockRow{
  internal uint Seconds,Seed;
  internal int Advances;
 }
 // Same Seed recurs every 2^27 seconds. Store only one entry per advance.
 // GC6J01 cold-boot observations on Dolphin 4f31abb82e. These started one higher.
 internal static readonly HashSet<uint> MissedOrigins=new HashSet<uint>{0x7b0d3e2c,0x599bba8c,0x7b8cf02c};
 static readonly HashSet<uint> UsMissedOrigins=new HashSet<uint>{0x134e1bec};
 internal static HashSet<uint> ClockMisses(string code){return code=="GC6E"?UsMissedOrigins:MissedOrigins;}
 static List<ClockRow> ColoTimes(uint origin,uint target,int min,int max,DateTime end){
  return ClockRows(origin,target,min,max,end,MissedOrigins);
 }
 static List<ClockRow> ClockRows(uint origin,uint target,int min,int max,DateTime end,HashSet<uint> misses){
  var rows=new List<ClockRow>();
  long until=(long)(end.Date-ColoEpoch).TotalSeconds;
  unchecked{
   uint seed=target;
   for(int i=0;i<=max;i++){
    if(i>=min&&((seed-origin)&31)==0){
     uint sec=(((seed-origin)>>5)*0x4e4069u)&(ColoPeriod-1);
     if(sec<until&&(origin!=ColoEpochSeed||!misses.Contains(seed)))rows.Add(new ClockRow{Seconds=sec,Seed=seed,Advances=i});
    }
    seed=(seed-2531011u)*0xb9b33155u;
   }
  }
  return rows;
 }
 internal static bool ColoRtc(string code){return code=="GC6J"||code=="GC6E";}
 internal string ColoTarget="";
 async void StartColoClock(){await ChooseColoClock(this,null,ColoTarget,105365);}
 internal async System.Threading.Tasks.Task<bool> ChooseColoClock(Form owner,Pilot.CubeSession session,string selected,int reserve,bool ids=false){
  bool restart=session!=null&&session.Child!=null;
  string path=session!=null?session.Path:Current;
  if(path==null||!codes.ContainsKey(path)||!ColoRtc(codes[path])||
     (restart?(active!=path||external!=session.Child):active!=null))return false;
  using(var dialog=new Form{Text="GameCube RTC",StartPosition=FormStartPosition.CenterParent,Font=Font,
   ClientSize=new Size(552,486),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Color.White}){
   var startSeed=new TextBox{Text=ColoEpochSeed.ToString("X8"),CharacterCasing=CharacterCasing.Upper,MaxLength=8};
   var target=new TextBox{Text=selected,ReadOnly=session!=null,CharacterCasing=CharacterCasing.Upper,MaxLength=8};
   var min=new NumericUpDown{Maximum=10000000,ThousandsSeparator=true,Increment=1000,Value=reserve};
   var max=new NumericUpDown{Maximum=10000000,ThousandsSeparator=true,Increment=1000,Value=reserve+100000};
   var end=new DateTimePicker{Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd",MinDate=ColoEpoch.AddDays(1),MaxDate=new DateTime(2099,12,31),Value=ColoEpoch.AddDays(1554)};
   var search=new Button{Text=UI.T("检索","Search")};
   var launch=new Button{Text=restart?UI.T("重启游戏","Restart game"):UI.T("启动游戏","Start game"),DialogResult=DialogResult.OK};
   var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel};
   var note=new Label{ForeColor=muted,Text=restart?UI.T("重启会丢失未保存的进度。请从记忆卡继续游戏，读取即时存档会恢复旧 Seed。","Restarting discards unsaved progress. Continue from the memory card. Loading a state restores its old Seed."):
    UI.T("仅本次启动使用 RTC。请从记忆卡继续游戏，读取即时存档会恢复旧 Seed。","RTC applies to this launch only. Continue from the memory card. Loading a state restores its old Seed.")};
   if(ids)note.Text=(restart?UI.T("重启会丢失未保存的进度。","Restarting discards unsaved progress. "):"")+
    UI.T("开始新游戏，停在名字确认画面。读取即时存档会恢复旧 Seed。","Start a new game and wait at name confirmation. Loading a state restores the old Seed.");
   var grid=new ListView{View=View.Details,VirtualMode=true,MultiSelect=false,FullRowSelect=true,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable};
   ResultExport.Attach(grid);
   grid.Columns.Add(UI.T("时间","Time")+" (UTC)",226);grid.Columns.Add(UI.T("帧数","Advances"),124);grid.Columns.Add("Seed",130);
   var info=new Label{ForeColor=ink,TextAlign=ContentAlignment.MiddleLeft};
   var captions=new[]{"Origin Seed",UI.T("最小帧数","Min Advance"),UI.T("目标Seed","Target Seed"),UI.T("最大帧数","Max Advance"),UI.T("最后日期","End Date")};
   Control[] fields={startSeed,min,target,max,end};
   for(int i=0;i<fields.Length;i++){
    int x=16+i%2*268,y=16+i/2*37;
    var label=new Label{Text=captions[i],TextAlign=ContentAlignment.MiddleLeft};
    label.SetBounds(x,y,100,29);fields[i].SetBounds(x+101,y,149,29);
    dialog.Controls.AddRange(new Control[]{label,fields[i]});
   }
   search.SetBounds(385,87,149,32);grid.SetBounds(16,132,518,236);
   note.SetBounds(16,379,518,51);info.SetBounds(16,435,248,36);
   cancel.SetBounds(273,435,116,36);launch.SetBounds(400,435,134,36);
   dialog.Controls.AddRange(new Control[]{search,grid,note,info,launch,cancel});
   dialog.CancelButton=cancel;
   var rows=new List<ClockRow>();
   var ends=new List<int>();
   Func<int,ClockRow> rowAt=index=>{
    int k=ends.BinarySearch(index+1);if(k<0)k=~k;
    var row=rows[k];row.Seconds+=ColoPeriod*(uint)(index-(k==0?0:ends[k-1]));return row;
   };
   grid.RetrieveVirtualItem+=(o,e)=>{
    var r=rowAt(e.ItemIndex);
    e.Item=new ListViewItem(new[]{ColoEpoch.AddSeconds(r.Seconds).ToString("yyyy-MM-dd HH:mm:ss"),r.Advances.ToString("N0"),r.Seed.ToString("X8")});
   };
   grid.SelectedIndexChanged+=(o,e)=>launch.Enabled=grid.SelectedIndices.Count==1;
   dialog.AcceptButton=launch;
   EventHandler reset=(o,e)=>{
    grid.SelectedIndices.Clear();grid.VirtualListSize=0;launch.Enabled=false;info.Text="";
    uint value;
    search.Enabled=min.Value<=max.Value&&uint.TryParse(startSeed.Text,System.Globalization.NumberStyles.HexNumber,null,out value)&&uint.TryParse(target.Text,System.Globalization.NumberStyles.HexNumber,null,out value);
   };
   startSeed.TextChanged+=reset;target.TextChanged+=reset;min.ValueChanged+=reset;max.ValueChanged+=reset;end.ValueChanged+=reset;
   search.Click+=(o,e)=>{
    reset(null,null);
    rows=ClockRows(Convert.ToUInt32(startSeed.Text,16),Convert.ToUInt32(target.Text,16),(int)min.Value,(int)max.Value,end.Value,ClockMisses(codes[path]));
    ends.Clear();int total=0;
    long last=(long)(end.Value.Date-ColoEpoch).TotalSeconds-1;
    foreach(var r in rows){total+=1+(int)((last-r.Seconds)/ColoPeriod);ends.Add(total);}
    grid.VirtualListSize=total;
    info.Text=total.ToString("N0")+UI.T(" 条"," results");
    if(total>0){grid.SelectedIndices.Add(0);grid.Items[0].Focused=true;grid.EnsureVisible(0);launch.Enabled=true;}
   };
   dialog.Shown+=(o,e)=>{reset(null,null);if(search.Enabled)search.PerformClick();};
   ClockRow chosen=new ClockRow();
   bool confirmed=false;
   launch.Click+=(o,e)=>{
    if(grid.SelectedIndices.Count!=1){dialog.DialogResult=DialogResult.None;return;}
    chosen=rowAt(grid.SelectedIndices[0]);confirmed=true;
   };
   if(dialog.ShowDialog(owner)!=DialogResult.OK||!confirmed)return false;
   uint rtc=946684800u+chosen.Seconds,origin=chosen.Seed;
   int calls=chosen.Advances;
   ColoTarget=target.Text;
   if(restart){
    if(external!=session.Child||active!=path||!File.Exists(Path.Combine(Pilot.Resource("Dolphin"),"Dolphin.exe")))return false;
    var old=external;old.Refresh();
    if(!old.CloseMainWindow())return false;
    owner.Enabled=false;
    // The existing UI-thread Exited handler releases the process and screenshot watcher.
    for(int i=0;i<300&&external==old;i++)await System.Threading.Tasks.Task.Delay(100);
    if(owner.IsDisposed||IsDisposed||external!=null||active!=null)return false;
   }
   if(active!=null||external!=null)return false;
   LaunchExternal(0,rtc,origin,path);
   if(external==null||active!=path)return false;
   if(session!=null){
    session.Child=external;session.Directory=dolphinFolder;session.UserFolder=dolphinUser;
    session.RtcOrigin=origin;session.RtcCalls=calls;
    session.Ready=false;session.Id=session.Seed=session.Frame=0;
   }
   return true;
  }
 }
 void LaunchExternal(int mode,uint? rtc=null,uint origin=0,string launchPath=null,DateTime? ctrTime=null){
  string gamePath=launchPath??Current;
  try{
   if(external!=null&&!external.HasExited){
    var handle=ExternalWindow();ShowWindow(handle,9);SetForegroundWindow(handle);if(mode==5)ShowConsole();return;
   }
   string platform=Platform(GroupOf(gamePath));
   string name=platform=="GC"?"Dolphin":platform=="3DS"?"azahar":platform=="NDS"?"melonDS":"mGBA";
   string root=Path.GetDirectoryName(index);
   string setting=Path.Combine(root,name+".path");
   string exe=File.Exists(setting)?File.ReadAllText(setting).Trim():Path.Combine(Pilot.Resource(name),name+".exe");
   if(platform=="3DS"){
    if(CtrStorage.Portable)CtrStorage.Prepare(Path.GetDirectoryName(DefaultAzaharExe()),CtrStorage.Runtime);
    exe=AzaharExe();
   }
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
   string args=(platform=="GC"?"-e ":"")+"\""+gamePath+"\"";
   var start=new ProcessStartInfo(exe,args){WorkingDirectory=dir,UseShellExecute=false};
   string shotSource=null;
   dolphinFolder=null;
   string ctrMenu=null;
   if(platform=="3DS"){
    if(File.Exists(Path.Combine(dir,@"plugins\generic\prppilot.dll"))){
     ctrMenu=Path.Combine(root,"sessions",Guid.NewGuid().ToString("N"));
     Directory.CreateDirectory(ctrMenu);
     start.EnvironmentVariables["PRP_SESSION"]=ctrMenu;
     start.EnvironmentVariables["PRP_AZAHAR"]="1";
     start.EnvironmentVariables["QT_QPA_GENERIC_PLUGINS"]="prppilot";
     if(UI.English)start.EnvironmentVariables["PRP_EN"]="1";
     if(CtrStarterScene.Supports(GroupOf(gamePath)))start.EnvironmentVariables["PRP_CTR_STATIC"]="1";
     else start.EnvironmentVariables.Remove("PRP_CTR_STATIC");
     if(CtrTimeFinder.Supports(GroupOf(gamePath)))start.EnvironmentVariables["PRP_TIMEFINDER"]="1";
     else start.EnvironmentVariables.Remove("PRP_TIMEFINDER");
    }
    CtrStorage.ResetClock(Pilot.AzaharUser(dir));
    try{Pilot.ApplyAzaharScreenshot(dir);shotSource=AzaharShots(Pilot.AzaharUser(dir));}
    catch(Exception error){MessageBox.Show(this,error.Message,UI.T("未同步截图键","Screenshot shortcut unchanged"));}
   }
   if(platform=="GC"){
    // Session-only override. Leave Dolphin's standalone preferences intact.
    if(rtc.HasValue){
     if(exe!=packaged||!ColoRtc(codes[gamePath]))throw new InvalidOperationException("GC6J / GC6E / Dolphin 4f31abb82e");
     args="-C Dolphin.Core.EnableCustomRTC=True -C Dolphin.Core.CustomRTCValue="+rtc.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)+" "+args;
     start.EnvironmentVariables["PRP_RTC_ORIGIN"]=origin.ToString("X8");
    }
    args="-C Dolphin.Display.RenderToMain=True "+args;
    start.Arguments=args;
    dolphinFolder=Path.Combine(root,"sessions",Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dolphinFolder);
    start.EnvironmentVariables["PRP_SESSION"]=dolphinFolder;
    start.EnvironmentVariables["PRP_NGC_LOG"]=Pilot.NgcLogPath;
    start.EnvironmentVariables["PRP_CODE"]=codes[gamePath];
    if(exe==packaged){
     if(File.Exists(Path.Combine(dir,@"QtPlugins\generic\prppilot.dll"))){
      start.EnvironmentVariables["QT_QPA_GENERIC_PLUGINS"]="prppilot";
      if(UI.English)start.EnvironmentVariables["PRP_EN"]="1";
     }
     string user=Path.Combine(root,"Dolphin","User");
     Directory.CreateDirectory(user);
     dolphinUser=user;shotSource=Path.Combine(user,"ScreenShots");
     Pilot.ApplyDolphinKeyboard(user);
     start.Arguments="-u \""+user+"\" " +args;
    }else{
     string folder=File.Exists(Path.Combine(dir,"portable.txt"))?Path.Combine(dir,"User"):
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Dolphin Emulator");
     if(!Directory.Exists(folder)&&!File.Exists(Path.Combine(dir,"portable.txt")))
      folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Dolphin Emulator");
     dolphinUser=folder;shotSource=Path.Combine(folder,"ScreenShots");
     if(Directory.Exists(folder)||File.Exists(Path.Combine(dir,"portable.txt"))){
      try{Pilot.ApplyDolphinKeyboard(folder,true);}
      catch(Exception error){MessageBox.Show(this,error.Message,UI.T("未同步截图键","Screenshot shortcut unchanged"));}
     }
    }
   }
   FileSystemWatcher shots=null;
   if(shotSource!=null){
    try{shots=WatchShots(shotSource,ShotFolder(codes[gamePath]),codes[gamePath],platform=="GC");}
    catch(Exception error){MessageBox.Show(this,error.Message,UI.T("无法归档截图","Cannot archive screenshots"));}
   }
   Process proc;
   string clockUser=ctrTime.HasValue?Pilot.AzaharUser(dir):null;
   try{
    if(clockUser!=null){CtrStorage.RequireClosed();CtrStorage.SetClock(clockUser,ctrTime.Value);}
    proc=Process.Start(start);
   }catch{
    if(shots!=null)shots.Dispose();
    if(clockUser!=null)CtrStorage.ResetClock(clockUser);
    throw;
   }
   if(clockUser!=null)proc.Exited+=(o,e)=>{
    try{CtrStorage.ResetClock(clockUser);}catch(Exception error){if(!IsDisposed)MessageBox.Show(this,error.Message);}
   };
   if(shots!=null)proc.Exited+=(o,e)=>shots.Dispose();
   CloseCtrSession();
   external=proc;externalTitle=GameName(GroupOf(gamePath));active=gamePath;ctrSession=ctrMenu;
   if(platform=="GC"&&start.EnvironmentVariables["QT_QPA_GENERIC_PLUGINS"]=="prppilot")
    WatchPilotMenu(proc,active,dolphinFolder,false);
   if(ctrMenu!=null)WatchPilotMenu(proc,active,ctrMenu,true);
   proc.SynchronizingObject=this;
   proc.Exited+=(o,e)=>{
    if(!IsDisposed&&monitor!=null&&!monitor.IsDisposed&&monitor.Game==proc)monitor.Close();
    if(!IsDisposed&&external==proc){CloseCtrSession();external=null;active=null;if(sessions)Populate(true);else UpdateState();}
    proc.Dispose();
   };
   proc.EnableRaisingEvents=true;UpdateState();if(mode==5)ShowConsole();
  }catch(Exception e){if(ctrTime.HasValue)throw;MessageBox.Show(this,e.Message);}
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
       if(gc&&source.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","Dolphin","User")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)){
        input.Dispose();
        File.Move(path,target);
       }else CopyNew(path,target);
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
  return ResolveBattery(Battery(rom,code),code,LegacySave(rom,code),Path.ChangeExtension(rom,".sav"));
 }
 static string ResolveBattery(string dest,string code,string old,string adjacent){
  if(File.Exists(dest)||SkipImport(dest))return dest;
  var nested=Path.Combine(Path.GetDirectoryName(dest),code,Path.GetFileName(dest));
  if(File.Exists(nested))return nested;
  if(File.Exists(old))return old;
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
 static string ImportRom(string file,string folder){
  file=Path.GetFullPath(file);
  string dest=Path.Combine(folder,Path.GetFileName(file));
  if(String.Equals(dest,file,StringComparison.OrdinalIgnoreCase))return dest;
  bool exists=File.Exists(dest);
  if(exists){
   using(var hash=System.Security.Cryptography.SHA256.Create())
   using(var a=File.OpenRead(file))
   using(var b=File.OpenRead(dest)){
    if(!Convert.ToBase64String(hash.ComputeHash(a)).Equals(Convert.ToBase64String(hash.ComputeHash(b))))
     throw new IOException(UI.T("同名 ROM 内容不同，请改名后再添加。","Different ROM with the same name. Rename it first.")+"\n"+dest);
   }
  }
  string code=Code(file);
  if(code!=null&&(Platform(code.Substring(0,3))=="GBA"||Platform(code.Substring(0,3))=="NDS"))
   PrepareStorage(file,code);
  if(!exists){
   Directory.CreateDirectory(folder);
   File.Move(file,dest);
  }
  return dest;
 }
 string HiddenFile{get{return index+".hidden";}}
 static bool IsRomFile(string path){
  switch(Path.GetExtension(path).ToLowerInvariant()){
   case ".gba":case ".nds":case ".iso":case ".gcm":case ".rvz":case ".wia":case ".cci":case ".cxi":case ".3ds":return true;
   default:return false;
  }
 }
 static bool Installed3ds(string path){return String.Equals(Path.GetExtension(path),".app",StringComparison.OrdinalIgnoreCase);}
 string AzaharExe(){
  return CtrStorage.Portable?Path.Combine(CtrStorage.Runtime,"azahar.exe"):DefaultAzaharExe();
 }
 string DefaultAzaharExe(){
  string setting=Path.Combine(Path.GetDirectoryName(index),"azahar.path");
  if(File.Exists(setting)){
   string exe=File.ReadAllText(setting).Trim();
   if(File.Exists(exe))return exe;
  }
  string package=Path.Combine(Pilot.Resource("azahar"),"azahar.exe");
  if(!File.Exists(package)&&File.Exists(Pilot.Resource("CMakeLists.txt")))
   package=Pilot.Resource(Path.Combine("dist","azahar","azahar.exe"));
  return package;
 }
 static IEnumerable<string> InstalledTitles(string user){
  string sd=CtrStorage.Sd(user);
  string root=Path.Combine(sd,"Nintendo 3DS");
  if(!Directory.Exists(root))yield break;
  foreach(var id0 in Directory.GetDirectories(root))
   foreach(var id1 in Directory.GetDirectories(id0)){
    var titles=Path.Combine(id1,"title","00040000");
    if(!Directory.Exists(titles))continue;
    foreach(var game in Directory.GetDirectories(titles)){
     var content=Path.Combine(game,"content");
     if(!Directory.Exists(content))continue;
     foreach(var file in Directory.GetFiles(content,"*.app")){
      if(Code(file)==null)continue;
      yield return file;break;
     }
    }
   }
 }
 DateTime nextInstalledScan;
 bool ScanRoms(){
  int before=games.Count;
  try{
   var hidden=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(File.Exists(HiddenFile))hidden.UnionWith(File.ReadAllLines(HiddenFile));
   if(Directory.Exists(RomFolder))foreach(string file in Directory.GetFiles(RomFolder)){
    if(hidden.Contains(file)||codes.ContainsKey(file)||!IsRomFile(file))continue;
    try{Register(file);}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   if(DateTime.UtcNow>=nextInstalledScan){
    nextInstalledScan=DateTime.UtcNow.AddSeconds(30);
    foreach(var file in InstalledTitles(Pilot.AzaharUser(Path.GetDirectoryName(AzaharExe()))))
     if(!hidden.Contains(file)&&!codes.ContainsKey(file))Register(file);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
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
 void ChangeLibrary(string path,bool add,string movedFrom=null){
  var entries=File.Exists(index)?new List<string>(File.ReadAllLines(index)):new List<string>();
  if(movedFrom!=null){
   entries.RemoveAll(f=>String.Equals(f,movedFrom,StringComparison.OrdinalIgnoreCase));
   games.RemoveAll(f=>String.Equals(f,movedFrom,StringComparison.OrdinalIgnoreCase));
   codes.Remove(movedFrom);revisions.Remove(movedFrom);
  }
  entries.RemoveAll(f=>String.Equals(f,path,StringComparison.OrdinalIgnoreCase));
  if(Installed3ds(path)||String.Equals(Path.GetDirectoryName(path),RomFolder,StringComparison.OrdinalIgnoreCase)){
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
 void About(){ShowCredits(this);}
 internal static void ShowCredits(Form owner){
  using(var dialog=CreditsDialog(owner.Font)){
   dialog.Icon=owner.Icon;
   dialog.ShowDialog(owner);
  }
 }
 static Form CreditsDialog(Font font){
  var dialog=new Form{Text=UI.T("关于 PokeRNGPilot","About PokeRNGPilot")+" "+Program.VersionLabel,StartPosition=FormStartPosition.CenterParent,Font=font,BackColor=Color.White,MinimizeBox=false,ClientSize=new Size(710,536),Padding=new Padding(16)};
  dialog.MinimumSize=dialog.Size;
  var ink=Color.FromArgb(30,42,57);
  var accent=Color.FromArgb(12,105,101);
  var muted=Color.FromArgb(84,97,112);
  var bold=new Font(font,FontStyle.Bold);
  var title=new Font(font.FontFamily,font.SizeInPoints+4,FontStyle.Bold);
  dialog.Disposed+=(o,e)=>{bold.Dispose();title.Dispose();};
  var header=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(4,0,0,12)};
  var page=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Name="sources",TabStop=true};
  dialog.Controls.Add(page);dialog.Controls.Add(header);
  Action<string> open=url=>{try{Process.Start(url);}catch(Exception ex){MessageBox.Show(dialog,ex.Message);}};
  Action<string,Action> link=(name,action)=>{
   var item=new LinkLabel{Text=name,AutoSize=true,LinkColor=accent,LinkBehavior=LinkBehavior.HoverUnderline,Margin=new Padding(10,8,4,4)};
   item.LinkClicked+=(o,e)=>action();
   header.Controls.Add(item);
  };
  header.Controls.Add(new Label{Text="PokeRNGPilot  "+Program.VersionLabel,Font=title,AutoSize=true,ForeColor=ink,Margin=new Padding(0,2,22,4)});
  link("GitHub",()=>open("https://github.com/HaKu76/PokeRNGPilot"));
  link(UI.T("开源许可","Licenses"),()=>open(Pilot.Resource("licenses")));
  string credits;
  try{
   using(var data=typeof(Library).Assembly.GetManifestResourceStream("credits")){
    if(data==null)credits=File.ReadAllText(Pilot.Resource("CREDITS.md"));
    else using(var reader=new StreamReader(data))credits=reader.ReadToEnd();
   }
  }
  catch(IOException ex){credits=ex.Message;}
  catch(UnauthorizedAccessException ex){credits=ex.Message;}
  link(UI.T("完整鸣谢","Full credits"),()=>{
   using(var full=new Form{Text=UI.T("完整鸣谢","Full credits"),Font=font,Icon=dialog.Icon,StartPosition=FormStartPosition.CenterParent,ClientSize=dialog.ClientSize,BackColor=Color.White,Padding=new Padding(16)}){
    full.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,BackColor=Color.White,BorderStyle=BorderStyle.None,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Text=credits.Replace("\r\n","\n").Replace("\n",Environment.NewLine)});
    full.ShowDialog(dialog);
   }
  });
  var categories=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  Action<string,string> group=(names,label)=>{foreach(string name in names.Split(' '))categories[name]=label;};
  group("Ironmon-Tracker NDS-Ironmon-Tracker Citra-Tracker-v2",UI.T("信息面板","Info Panel"));
  group("mgba melonDS dolphin azahar BizHawk",UI.T("模拟器","Emulation"));
  group("PokeFinder EncounterTableGenerator PokeRNGKit RS-TID-SID-Frame-Finder_CHN ten-lines",UI.T("乱数工具","RNG tools"));
  group("PokeLua LuaScripts pk_emu_scripts PokeRNG-LuaScripts",UI.T("脚本","Scripts"));
  group("PokemonRNGGuides PokemonRNGGuides_CHN PokémonRNG blog.bzl-web.com DragonflyCave",UI.T("教程与机制","Guides"));
  group("SDL libepoxy Lua Qt",UI.T("运行库","Libraries"));
  group("fusion-pixel-font Haku76.github.io PSPCN PMDCollab sprites",UI.T("界面与素材","Design & art"));
  var rows=new List<Tuple<string,string,string,string>>();
  var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  Action<string,string,string> add=(name,owner,url)=>{
   if(!seen.Add(url))return;
   string label;
   if(!categories.TryGetValue(name,out label))label=UI.T("游戏资料","Game data");
   rows.Add(Tuple.Create(label,name,owner,url));
  };
  foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(credits,@"https://github\.com/([\w.-]+)/([\w.-]+)",System.Text.RegularExpressions.RegexOptions.ECMAScript))
   add(m.Groups[2].Value,m.Groups[1].Value,m.Value);
  foreach(string entry in new[]{"Lua www.lua.org","Qt www.qt.io","PokémonRNG www.pokemonrng.com","PMDCollab sprites.pmdcollab.org","DragonflyCave www.dragonflycave.com","blog.bzl-web.com blog.bzl-web.com"}){
   var parts=entry.Split(' ');
   string url="https://"+parts[1]+"/";
   if(credits.Contains(url))add(parts[0],parts[1],url);
  }
  var order=new List<string>{UI.T("乱数工具","RNG tools"),UI.T("模拟器","Emulation"),UI.T("信息面板","Info Panel"),
   UI.T("脚本","Scripts"),UI.T("游戏资料","Game data"),UI.T("教程与机制","Guides"),UI.T("界面与素材","Design & art"),UI.T("运行库","Libraries")};
  rows.Sort((a,b)=>{int c=order.IndexOf(a.Item1).CompareTo(order.IndexOf(b.Item1));return c!=0?c:String.Compare(a.Item2,b.Item2,true);});
  page.SuspendLayout();
  int y=6;
  Action<string> heading=text=>{
   var label=new Label{Text=text,UseMnemonic=false,AutoSize=true,Font=bold,ForeColor=accent,Location=new Point(6,y)};
   page.Controls.Add(label);y+=label.PreferredHeight+8;
  };
  string last=null;
  foreach(var row in rows){
   if(last!=row.Item1){
    if(last!=null)y+=20;
   last=row.Item1;heading(last);
   }
   var item=new LinkLabel{Name="project",Text=row.Item2+(row.Item2==row.Item3?"":"  "+row.Item3),Tag=row.Item4,AutoSize=true,
    ForeColor=muted,LinkColor=ink,ActiveLinkColor=accent,LinkBehavior=LinkBehavior.HoverUnderline,Location=new Point(6,y)};
   item.LinkArea=new LinkArea(0,row.Item2.Length);
   item.LinkClicked+=(o,e)=>open((string)item.Tag);
   page.Controls.Add(item);y+=item.PreferredHeight+6;
  }
  y+=26;
  heading(UI.T("特别鸣谢","Special thanks"));
  // Use the intended pronunciation of each nickname, independent of Windows locale.
  string colosseum=UI.T("提供圆形竞技场存档，协助测试","Provided Pokémon Colosseum saves for testing");
  var people=new SortedDictionary<string,string[]>(StringComparer.Ordinal){
   {"bi",new[]{"逼人弃了甲",UI.T("KFCV50 支持","KFCV50 support")}},
   {"tian",new[]{"天地间的小草",colosseum}},
   {"tu",new[]{"图图犬",colosseum}},
   {"xuan",new[]{"炫夜鳞",UI.T("提供五代存档测试","Provided Gen 5 saves for testing"),""}},
   {"yu",new[]{"余裕",colosseum+UI.T("，并提供 AI Token 支持"," and AI token support")}},
   {"cha",new[]{"差生文具多",UI.T("提供存档测试，并提供 KFCV50 支持","Provided saves for testing and KFCV50 support")}},
   {"fu",new[]{"拂晓",UI.T("KFCV50 支持","KFCV50 support")}},
   {"li",new[]{"厉害啊",UI.T("KFCV50 支持","KFCV50 support")}},
   {"qian",new[]{"千一",UI.T("AI Token 支持","AI token support")}}
  };
  foreach(var person in people.Values){
   var friend=new Label{Name="contributor",Text=person[0],Font=bold,AutoSize=true,ForeColor=ink,Location=new Point(6,y)};
   page.Controls.Add(friend);
   if(person.Length==2)page.Controls.Add(new Label{Text=UI.T("（群友）","(community member)"),AutoSize=true,ForeColor=muted,Location=new Point(8+friend.PreferredWidth,y)});
   y+=friend.PreferredHeight+3;
   var reason=new Label{Text=person[1],AutoSize=true,ForeColor=muted,Location=new Point(6,y)};
   page.Controls.Add(reason);y+=reason.PreferredHeight+14;
  }
  page.AutoScrollMinSize=new Size(0,y+12);
  page.ResumeLayout();
  return dialog;
 }
 bool importing,installingCia;
 static bool IsCia(string path){return String.Equals(Path.GetExtension(path),".cia",StringComparison.OrdinalIgnoreCase);}
 async System.Threading.Tasks.Task InstallCias(string[] files){
  string exe=AzaharExe();
  if(!CtrStorage.Portable&&!File.Exists(exe))throw new FileNotFoundException(exe);
  var running=Process.GetProcessesByName("azahar");
  foreach(var process in running)process.Dispose();
  if(running.Length!=0){
   MessageBox.Show(this,UI.T("请先关闭 Azahar，再安装 CIA。","Close Azahar before installing CIA files."));return;
  }
  if(MessageBox.Show(this,UI.T("使用 Azahar 安装以下游戏或更新？原 CIA 文件将保留。","Install these titles or updates with Azahar? Original CIA files will be kept.")+
     "\n\n"+String.Join("\n",Array.ConvertAll(files,Path.GetFileName))+"\n\n"+exe,"Azahar",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
  if(CtrStorage.Portable)CtrStorage.Prepare(Path.GetDirectoryName(DefaultAzaharExe()),CtrStorage.Runtime);
  CtrStorage.ResetClock(CtrUser());
  installingCia=true;
  try{
   var errors=new List<string>();
   foreach(string file in files){
    Text=Program.Title+"   "+UI.T("正在安装  ","Installing  ")+Path.GetFileName(file);
    var start=new ProcessStartInfo(exe,"--install \""+file+"\""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false};
    int result=await System.Threading.Tasks.Task.Run(()=>{
     // On Windows Azahar displays a modal result dialog without a stdout handle.
     start.RedirectStandardOutput=true;
     using(var child=Process.Start(start)){
      child.StandardOutput.ReadToEnd();
      child.WaitForExit();
      return child.ExitCode;
     }
    });
    if(IsDisposed)return;
    if(result!=0)errors.Add(Path.GetFileName(file)+(result==7?UI.T("  (CIA 已加密)","  (CIA is encrypted)"):"  (Azahar "+result+")"));
   }
   nextInstalledScan=DateTime.MinValue;
   var current=Current;
   if(ScanRoms()){Populate(false);if(current!=null)SelectRom(current);}
   if(errors.Count!=0)MessageBox.Show(this,UI.T("以下 CIA 安装失败，请检查文件和 Azahar 提示。","Installation failed. Check the files and Azahar messages.")+"\n\n"+String.Join("\n",errors),"Azahar",MessageBoxButtons.OK,MessageBoxIcon.Warning);
  }finally{installingCia=false;}
 }
 void AddGame(){PickGames(false);}
 async void PickGames(bool ciaOnly){
  if(importing)return;
  using(var dialog=new OpenFileDialog{Filter=ciaOnly?"3DS CIA|*.cia":"ROM / CIA|*.gba;*.nds;*.iso;*.gcm;*.rvz;*.wia;*.cci;*.cxi;*.3ds;*.cia|3DS CIA|*.cia",Multiselect=true,RestoreDirectory=true}){
   var romDir=Directory.Exists(Pilot.Resource("roms"))?Pilot.Resource("roms"):Path.GetFullPath(@"..\roms");
   if(Directory.Exists(romDir))dialog.InitialDirectory=romDir;
   if(dialog.ShowDialog(this)!=DialogResult.OK)return;
   var roms=Array.FindAll(dialog.FileNames,f=>!IsCia(f));
   var cias=Array.FindAll(dialog.FileNames,IsCia);
   if(Array.Exists(roms,f=>!String.Equals(Path.GetDirectoryName(f),RomFolder,StringComparison.OrdinalIgnoreCase)) &&
      MessageBox.Show(this,UI.T("将选中的 ROM 移到以下文件夹？移动后原位置不再保留文件。已有同名文件时保留原件。","Move selected ROMs to this folder? Originals will leave their current location unless the name already exists.")+"\n\n"+RomFolder,UI.T("添加 ROM","Add ROM"),MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   importing=true;
   try{
    var rejected=new List<string>();
    foreach(string file in roms){
     if(Code(file)==null){rejected.Add(Path.GetFileName(file));continue;}
     Text=Program.Title+"   "+UI.T("校验中  ","Checking  ")+Path.GetFileName(file);
     if(await CheckImport(file)&&!IsDisposed){
      Text=Program.Title+"   "+UI.T("正在导入  ","Importing  ")+Path.GetFileName(file);
      var dest=await System.Threading.Tasks.Task.Run(()=>ImportRom(file,RomFolder));
      if(!IsDisposed)ChangeLibrary(dest,true,File.Exists(file)?null:file);
     }
     if(IsDisposed)return;
    }
    if(cias.Length>0&&!IsDisposed)await InstallCias(cias);
    if(rejected.Count>0&&!IsDisposed)MessageBox.Show(this,UI.T("未识别的游戏文件","Unrecognized games")+"\n"+String.Join("\n",rejected));
   }catch(Exception e){if(!IsDisposed)MessageBox.Show(this,e.Message);}
   finally{importing=false;if(!IsDisposed)Text=Program.Title;}
  }
 }
 static string GenerationLabel(int i){return UI.T("第"+"三四五六七"[i-3]+"世代","Generation "+i);}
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
   var b=new Button{FlatStyle=FlatStyle.Flat,BackColor=paper,Cursor=Cursors.Hand,Text=GenerationLabel(i)};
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
  manageSaves.Visible=!sessions;
  bool ctr=Current!=null&&Platform(GroupOf(Current))=="3DS";
  ctrFinder.Visible=ctrSaves.Visible=ctr;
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
  bool snag=gc&&ColoRtc(codes[Current]);
  catch3.Visible=gba||snag;
  tracker.Left=snag?626:290;tracker.Width=snag?318:654;
  ConfigureFieldActions(wild,egg,gba,DsGame,spot);
  bool lastRow=DsGame&&Generation(GroupOf(Current))==5;
  egg.Left=lastRow?290:626;egg.Width=lastRow?654:318;
  starter.Visible=gba||gc||DsGame;starter.Width=gc&&!spot?654:318;
  virus.Visible=gba&&!GroupOf(Current).StartsWith("BPR")&&!GroupOf(Current).StartsWith("BPG");
  ids.Width=gba||DsGame?318:654;
  ids.Visible=gba||gc||DsGame;
  tracker.Visible=Current!=null&&!gba&&!DsGame;
  tracker.Top=gc?523:433;
  capture.Text=catch3.Text;
  seedTime.Visible=DsGame&&Generation(GroupOf(Current))==4;
  capture.Visible=DsGame;
  remove.Visible=!sessions;

  if(DsGame&&RunningPt&&Current==ptGame)play.Text=UI.T("继续游戏","Continue");
  tip.SetToolTip(version,Current==null?"":Path.GetFileName(Current));Invalidate();play.Invalidate();
 }
 internal void LaunchStaticGame(string path){
  if(pilot.LaunchClock!=null&&active==null&&Current!=path&&path!=null){
   Populate(false);SelectRom(path);
  }
  if(path==null||Current!=path){Show();Activate();return;}
  Launch(0);
 }
 internal void RubyPairs(string path){
  bool gc=Platform(GroupOf(path))=="GC";
  if(gc&&active==path)CloseConsole(external);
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
  if(installingCia)return;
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
   if(mode==21)OpenDolphinCapture(Current);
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
  Action settings=()=>pilot.Keyboard(()=>{
   if(pilot.NativeRunning||RunningPt||pilot.Visible||external!=null){
    MessageBox.Show(this,UI.T("下次启动生效","Applied on next launch"));return;
   }
   Application.Restart();
  });
  var titles=new[]{UI.T("游戏列表","Game list"),UI.T("运行实例","Sessions"),UI.T("设置","Settings"),
   UI.T("＋ 添加 ROM","+ Add ROM"),UI.T("新建实例","New instance"),UI.T("速查","Reference"),UI.T("关于","About")};
  var handlers=new System.Action[]{()=>Populate(false),()=>Populate(true),settings,AddGame,()=>pilot.Spawn(),()=>{},About};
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
   if(Current!=null&&(DsGame||Platform(GroupOf(Current))=="GBA"))
    menu.Items.Add(UI.T("存档管理…","Manage saves…"),null,(sender,args)=>BeginInvoke(new Action(ManageSaves)));
   if(Current!=null&&(DsGame||Platform(GroupOf(Current))=="GBA"))menu.Items.Add(UI.T("打开存档位置","Show save in folder"),null,(sender,args)=>OpenSaves());
   if(Current!=null&&(DsGame||Platform(GroupOf(Current))=="GBA"))
    menu.Items.Add(UI.T("打开即时存档位置","Open save states folder"),null,(sender,args)=>{
     var dir=GameFolder("states",codes[Current]);Directory.CreateDirectory(dir);
     Process.Start("explorer.exe","\""+dir+"\"");
    });
   if(Current!=null&&ColoRtc(codes[Current])&&active==null)
    menu.Items.Add("GameCube RTC…",null,(sender,args)=>BeginInvoke(new Action(StartColoClock)));
   if(Current!=null)menu.Items.Add(UI.T("打开截图位置","Open screenshots folder"),null,(sender,args)=>{
    try{Process.Start("explorer.exe","\""+ShotFolder(codes[Current])+"\"");}
    catch(Exception error){MessageBox.Show(this,error.Message);}
   });
   if(DsGame&&RunningPt&&Current==ptGame)menu.Items.Add(UI.T("自动驾驶","Autopilot"),null,(sender,args)=>DsToolsMenu());
   if(Current!=null&&Platform(GroupOf(Current))=="3DS"){
    string rom=Current,game=codes[rom].Substring(0,3);
    menu.Items.Add(UI.T("存档管理…","Manage saves…"),null,(sender,args)=>BeginInvoke(new Action(()=>CtrManager(this,game))));
    if(HasCtrStarter(rom)){
     var autopilot=new ToolStripMenuItem(UI.T("自动驾驶","Autopilot"));
     autopilot.DropDownItems.Add(UI.T("定点乱数","Static encounters"),null,(sender,args)=>BeginInvoke(new Action(()=>OpenCtrStarter(rom))));
     menu.Items.Add(autopilot);
    }
    if(CtrTimeFinder.Supports(game))
     menu.Items.Add("3DSTimeFinder…",null,(sender,args)=>BeginInvoke(new Action(()=>{
      OpenCtrFinder(rom);
     })));
   }
   if(Current!=null&&Platform(GroupOf(Current))=="3DS")
    menu.Items.Add(UI.T("安装 CIA 更新…","Install CIA update…"),null,(sender,args)=>BeginInvoke(new Action(()=>PickGames(true))));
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
  ids=Action(UI.T("TID/SID 乱数","TID/SID"),290,433,654,45,Color.White,ink,()=>Launch(1),UI.T("生成 TID 与 SID","Generate TID and SID"));
  seedTime=Action(UI.SeedTimeName,290,523,318,45,Color.White,ink,()=>new SeedTimeWindow().Show(this),"seed");
  newStarter=Action(UI.T("新档异色御三家","Shiny starter"),290,568,654,45,Color.White,ink,()=>{
   if(active!=null&&active!=Current){Launch(1);return;}
   if(!pilot.CanPlan){MessageBox.Show(this,UI.T("请先停止当前任务。","Stop the current task first."));return;}
   var item=pilot.ChooseStarter(this);
   if(item==null)return;
   Launch(1);
   if(active==Current)pilot.ApplyStarterPlan(item);
  },"plan");
  capture=Action(UI.T("捕捉乱数","Capture RNG"),626,433,318,45,Color.White,ink,()=>Launch(5),UI.T("野生单打  各球种捕获预测","Wild singles"));
  ctrFinder=Action("3DSTimeFinder",290,478,318,45,Color.White,ink,()=>OpenCtrFinder(Current),"seed");
  ctrSaves=Action(UI.T("3DS 存档管理","3DS saves"),626,478,318,45,Color.White,ink,()=>CtrManager(this,GroupOf(Current)));
  tracker=Action(UI.T("信息面板","Info Panel"),290,433,654,45,Color.White,ink,()=>Launch(5),"tracker");
  manageSaves=Action(UI.T("存档管理","Saves"),16,554,112,44,Color.White,ink,ManageSaves);
  remove=Action(UI.T("移除版本","Remove"),138,554,112,44,Color.White,ink,RemoveGame);
  tip.SetToolTip(remove,UI.T("从游戏列表移除，保留 ROM 和存档","Remove from the list. Keep ROM and saves."));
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
  FormClosed+=(o,e)=>{CloseCtrSession();foreach(var cover in covers.Values)if(cover!=null)cover.Dispose();tip.Dispose();pilot.CloseStaticWindow();pilot.Dispose();};
 }
 public void Return(){Populate(false);Show();Activate();}
 public void EndNative(){active=null;UpdateState();}
 public void End(){active=null;Close();}
}


