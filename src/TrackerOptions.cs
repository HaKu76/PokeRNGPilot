using System;
using System.IO;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;

public partial class Pilot {
 internal sealed partial class TeamPanel {
  readonly Timer portraitTimer=new Timer();
  // Optional user-installed Ironmon add-on. Keep its image stream alive for GIF playback.
  sealed class LeadViewer:Form{
   readonly PictureBox picture=new PictureBox{BackColor=Color.Transparent,SizeMode=PictureBoxSizeMode.Zoom};
   readonly Label missing=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Padding=new Padding(10)};
   MemoryStream bytes;
   string current;
   public LeadViewer(){
    ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.FixedToolWindow;
    StartPosition=FormStartPosition.Manual;ClientSize=new Size(250,250);
    Controls.Add(picture);Controls.Add(missing);
    missing.Cursor=Cursors.Hand;
    missing.Click+=(o,e)=>{
     if(current==null)return;
     string path=current;current=null;
     Display(Path.GetDirectoryName(path),Path.GetFileNameWithoutExtension(path),Text);
    };
   }
   protected override bool ShowWithoutActivation{get{return true;}}
   void Release(){
    var image=picture.Image;picture.Image=null;
    if(image!=null)image.Dispose();
    if(bytes!=null)bytes.Dispose();
    bytes=null;current=null;
   }
   protected override void Dispose(bool disposing){if(disposing&&!picture.IsDisposed)Release();base.Dispose(disposing);}
   public void Display(string folder,string name,string title){
    string path=Path.Combine(folder,name+".gif");
    if(current==path)return;
    Release();current=path;Text=title;
    missing.Visible=true;picture.Visible=false;
    string retry=Environment.NewLine+UI.T("点击重新加载","Click to reload");
    missing.Text=UI.T("请添加图片","Add image")+Environment.NewLine+Path.GetFileName(folder)+Path.DirectorySeparatorChar+name+".gif"+retry;
    if(name.Length==0||Path.GetFileName(path)!=name+".gif"||!File.Exists(path))return;
    missing.Text=UI.T("无法读取动图","Cannot load GIF")+Environment.NewLine+name+".gif"+retry;
    try{
     if(((File.GetAttributes(folder)|File.GetAttributes(path))&FileAttributes.ReparsePoint)!=0)return;
     using(var file=File.OpenRead(path)){
      if(file.Length>8388608||file.Length<10)return;
      bytes=new MemoryStream();file.CopyTo(bytes);bytes.Position=0;
     }
     using(var check=new BinaryReader(bytes,System.Text.Encoding.ASCII,true)){
      var header=new string(check.ReadChars(6));
      if(header!="GIF87a"&&header!="GIF89a")return;
      int width=check.ReadUInt16(),height=check.ReadUInt16();
      if(width<1||height<1||width>2048||height>2048)return;
      bytes.Position=0;
     }
     var image=Image.FromStream(bytes);
     double scale=Math.Min(1,Math.Min(250.0/image.Width,210.0/image.Height));
     int w=Math.Max(1,(int)(image.Width*scale)),h=Math.Max(1,(int)(image.Height*scale));
     picture.SetBounds((250-w)/2,210-h,w,h);
     picture.Image=image;missing.Visible=false;picture.Visible=true;
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
     catch(System.Runtime.InteropServices.ExternalException){}catch(OutOfMemoryException){}
    finally{if(picture.Image==null&&bytes!=null){bytes.Dispose();bytes=null;}}
   }
  }
  bool showLeadViewer;
  LeadViewer leadViewer;
  string[] viewerNames;
  void CloseLeadViewer(){
   if(leadViewer==null)return;
   var old=leadViewer;leadViewer=null;old.Dispose();
  }
  void RefreshLeadViewer(){
   if(!showLeadViewer||IsDisposed||Disposing){CloseLeadViewer();return;}
   var parent=FindForm();
   int slot=FirstAlly;
   var mon=IsPartyEgg(slot)?null:slots[slot];
   int id=mon==null?0:(int)mon[0];
   if(!Visible||parent==null||!parent.Visible||id==0){
    if(leadViewer!=null)leadViewer.Hide();
    return;
   }
   int dex=int.Parse(stats[id-1].Split()[0]);
   if(viewerNames==null)viewerNames=File.ReadAllLines(Resource(@"assets\gen3\species_en.txt"));
   if(dex<1||dex>viewerNames.Length||dex>species.Length){CloseLeadViewer();return;}
   if(leadViewer==null||leadViewer.IsDisposed){
    leadViewer=new LeadViewer();
    var area=Screen.FromControl(this).WorkingArea;
    int x=parent.Right+leadViewer.Width<=area.Right?parent.Right:parent.Left-leadViewer.Width;
    leadViewer.Location=new Point(Math.Max(area.Left,x),Math.Max(area.Top,Math.Min(parent.Top,area.Bottom-leadViewer.Height)));
    leadViewer.FormClosed+=(sender,e)=>{
     if(leadViewer!=sender)return;
     leadViewer=null;showLeadViewer=false;
     if(!editingOptions&&!Disposing&&!IsDisposed&&e.CloseReason==CloseReason.UserClosing){
      try{SavePanelOptions();}catch(IOException){}catch(UnauthorizedAccessException){}
     }
    };
   }
   leadViewer.Display(Resource(@"scripts\extensions\pokemonAnimated"),viewerNames[dex-1].ToLowerInvariant(),species[dex-1]);
   if(!leadViewer.Visible)leadViewer.Show(parent);
  }
  int iconSet,badgeStyle,direction,animation;
  int badgeLayout,badgeRegion;
  bool kantoUnlocked;
  bool badgeSpacer=true;
  bool TwoRegions{get{return gameGroup=="IPK"||gameGroup=="IPG";}}
  bool showRepel=true;
  bool lockEnemy,showEffect,fastIcons,showHealHP;
  bool hoverExperience=true,showAccEva=true;
  bool showExperience,displayGender,showCategory=true,natureNumbers=true;
  bool actualPP=true,showIV=true,showEV=true,showItem=true,showBag=true,showPid=true,alignRight=true;
  static readonly string[] themeKeys={"111113","212123","97979C","FFFFFF","B9B9C0","FFE464","7CF65A","FF6161","lowerText","lowerBorder","lowerBox","heading"};
  static readonly int[] presetOrder={10,7,6,0,-1,4,2,3,1,8,9,5};
  bool typeInk=true,themeShadow=true,autoPartyTheme;
  static readonly Lazy<Dictionary<int,string[]>> partyThemes=new Lazy<Dictionary<int,string[]>>(()=>{
   var themes=new Dictionary<int,string[]>();
   foreach(string row in File.ReadAllLines(Asset("nds-themes.txt"))){
    string[] fields=row.Split(' ');
    int id;
    if(fields.Length==12&&int.TryParse(fields[0],out id))themes[id]=fields;
   }
   return themes;
  });
  int cachedTheme;
  readonly Dictionary<string,Color> partyColors=new Dictionary<string,Color>();
  bool drawingPartyTheme;
  bool PreparePartyTheme(){
   if(!autoPartyTheme||generation<4||generation>5)return false;
   var mon=LeadMember;
   if(mon==null)return false;
   int id=PortraitKey(mon);
   if(id==0||!partyThemes.Value.ContainsKey(id))id=BattleSpecies(mon)*32;
   if(id==cachedTheme)return true;
   string[] fields;
   if(!partyThemes.Value.TryGetValue(id,out fields))return false;
   for(int i=0;i<themeKeys.Length;i++)if(presetOrder[i]>=0)
    partyColors[themeKeys[i]]=ColorTranslator.FromHtml("#"+fields[1+presetOrder[i]]);
   partyColors["B9B9C0"]=Blend(partyColors["212123"],partyColors["FFFFFF"],85);
   cachedTheme=id;
   return true;
  }
  bool NdsTheme{get{return generation==4||generation==5;}}
  bool moveIcons,tintIcons,blackBoxes;
  static readonly string[] ndsIconKeys={"physical","special","gear"};
  string ExchangeCode(){
   string code=ThemeCode();
   if(!NdsTheme)return code;
   var fields=new List<string>(code.Substring(0,76).Split(' '));
   foreach(string key in ndsIconKeys)fields.Add((PanelColor(key).ToArgb()&0xffffff).ToString("X6"));
   foreach(bool flag in new[]{typeInk,themeShadow,moveIcons,tintIcons,blackBoxes,showCategory})fields.Add(flag?"1":"0");
   return String.Join(" ",fields);
  }
  bool ImportTheme(string input){
   if(String.IsNullOrWhiteSpace(input)||input.Length>1024)return false;
   var fields=new List<string>(input.ToUpperInvariant().Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
   int count=fields.FindIndex(v=>v.Length==1);
   if(count!=10&&count!=11&&count!=13&&count!=14)return false;
   int flags=fields.Count-count;
   if(count>=13?(!NdsTheme||flags!=6):(flags<1||flags>2))return false;
   for(int i=0;i<count;i++)if(!System.Text.RegularExpressions.Regex.IsMatch(fields[i],"^[A-F0-9]{6}$"))return false;
   for(int i=count;i<fields.Count;i++)if(fields[i]!="0"&&fields[i]!="1")return false;
   if(count==10||count==13){fields.Insert(0,fields[0]);count++;}
   if(flags==1)fields.Add("1");
   UseTheme(String.Join(" ",fields.GetRange(0,11))+" "+fields[count]+" "+fields[count+1]);
   autoPartyTheme=false;
   if(NdsTheme){
    for(int i=0;i<3;i++)palette[ndsIconKeys[i]]=ColorTranslator.FromHtml("#"+fields[count==14?11+i:i==2?0:1]);
    moveIcons=count==14&&fields[16]=="1";tintIcons=count==14&&fields[17]=="1";
    blackBoxes=count==14&&fields[18]=="1";showCategory=count!=14||fields[19]=="1";
   }
   return true;
  }
  bool ExchangeTheme(bool import){
   using(var form=new Form{Text=import?UI.T("导入主题","Import theme"):UI.T("导出主题","Export theme"),
    ClientSize=new Size(432,167),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,
    FormBorderStyle=FormBorderStyle.FixedDialog,ShowInTaskbar=false,Font=Font}){
    var text=new TextBox{Multiline=true,ReadOnly=!import,Text=import?"":ExchangeCode(),MaxLength=1024,ScrollBars=ScrollBars.Vertical};
    text.SetBounds(12,12,408,76);
    var hint=new Label{Text=import?UI.T("粘贴主题码或打开主题文件","Paste a theme code or open a file"):UI.T("可复制主题码或保存为文本文件","Copy the code or save it as text"),AutoEllipsis=true};
    hint.SetBounds(12,96,408,23);
    var file=new Button{Text=import?UI.T("打开文件","Open file"):UI.T("保存文件","Save file")};
    var action=new Button{Text=import?UI.T("应用","Apply"):UI.T("复制","Copy")};
    var cancel=new Button{Text=UI.T("关闭","Close"),DialogResult=DialogResult.Cancel};
    file.SetBounds(12,122,110,32);action.SetBounds(226,122,94,32);cancel.SetBounds(326,122,94,32);
    form.Controls.AddRange(new Control[]{text,hint,file,action,cancel});form.CancelButton=cancel;
    file.Click+=(o,e)=>{
     using(FileDialog dialog=import?(FileDialog)new OpenFileDialog():new SaveFileDialog{FileName=gameGroup+"-theme.txt"}){
      dialog.Filter="Text (*.txt)|*.txt";
      if(dialog.ShowDialog(form)!=DialogResult.OK)return;
      try{
       if(import){
        if(new FileInfo(dialog.FileName).Length>4096){hint.Text=UI.T("文件过大","File too large");return;}
        text.Text=File.ReadAllText(dialog.FileName);
       }else{File.WriteAllText(dialog.FileName,text.Text);hint.Text=UI.T("已保存","Saved");}
      }catch(IOException ex){hint.Text=ex.Message;}catch(UnauthorizedAccessException ex){hint.Text=ex.Message;}
     }
    };
    action.Click+=(o,e)=>{
     if(!import){
      try{Clipboard.SetText(text.Text);hint.Text=UI.T("已复制","Copied");}
      catch(System.Runtime.InteropServices.ExternalException ex){hint.Text=ex.Message;}
     }else if(ImportTheme(text.Text))form.DialogResult=DialogResult.OK;
     else hint.Text=UI.T("主题码格式有误，请检查颜色和开关数量","Invalid theme code. Check the colors and switches.");
    };
    return form.ShowDialog(this)==DialogResult.OK;
   }
  }
  string ThemeCode(){
   var fields=new string[13];
   for(int i=0;i<themeKeys.Length;i++)if(presetOrder[i]>=0)fields[presetOrder[i]]=(PanelColor(themeKeys[i]).ToArgb()&0xffffff).ToString("X6");
   fields[11]=typeInk?"1":"0";fields[12]=themeShadow?"1":"0";
   return String.Join(" ",fields);
  }
  void UseTheme(string code){
   var fields=code.Split(' ');
   for(int i=0;i<themeKeys.Length;i++)if(presetOrder[i]>=0)palette[themeKeys[i]]=ColorTranslator.FromHtml("#"+fields[presetOrder[i]]);
   var text=palette["FFFFFF"];var box=palette["212123"];
   palette["B9B9C0"]=Blend(box,text,80);
   typeInk=fields[11]=="1";themeShadow=fields[12]=="1";
  }
  static Color Blend(Color a,Color b,int percent){
   int f=100-percent;
   return Color.FromArgb((a.R*f+b.R*percent)/100,(a.G*f+b.G*percent)/100,(a.B*f+b.B*percent)/100);
  }
  readonly Dictionary<string,Color> palette=new Dictionary<string,Color>();
  bool showFirstFight=true,firstFightStarted,firstFightComplete;
  bool HideFirstFight{get{return gameGroup=="CPU"&&!showFirstFight&&!firstFightComplete;}}
  bool HidePartyBody{get{return HideFirstFight&&pick<6&&page==ViewPage.Home&&ViewedMember!=null;}}
  static readonly int[] defaultPad={3,9,8,2,9,8,9,8,8};
  readonly int[] padBindings=(int[])defaultPad.Clone();
  bool PadAction(int i){return i==8?hoenn||kanto:i<3||i>=6||generation==4||generation==5;}
  int PadConflict(int action,int key){
   // Overlapping contexts: home, foe, own battler and paged screens.
   int[] contexts={11,9,1,3,2,2,4,4,10};
   for(int i=0;i<padBindings.Length;i++)
    if(i!=action&&PadAction(i)&&(contexts[i]&contexts[action])!=0&&padBindings[i]==key)return i;
   return -1;
  }
  int PadMask(int action){return 1<<padBindings[action];}
  void StepPanelPage(int step){
   if(bagOpen){
    if(!CanPageBag(step))return;
    int count=BagPages;
    bagPage=GbaTracker?((bagPage+step)%count+count)%count:Math.Max(0,Math.Min(count-1,bagPage+step));
    RefreshStatHover();
   }
   else if(page==ViewPage.History||page==ViewPage.Seen){
    HideMoveGrid();
    int size=HistorySize,count=Math.Max(0,HistoryRows().Count-1)/size+1;
    int next=scroll/size+step;
    scroll=size*(IronHistory?((next%count)+count)%count:Math.Max(0,Math.Min(count-1,next)));
   }
   else if(page==ViewPage.Coverage&&coverageList){
    int count=coverageGroups[coverageGroup].Count;
    if(GbaTracker?count>RowCount:step<0?coverageStart>0:coverageStart+RowCount<count)CoverageClick(step<0?134:135);
   }else if(page==ViewPage.Battle&&weatherCaption!=null)
    fieldPage=Math.Max(0,Math.Min(EffectPages,fieldPage+step));
   else return;
   hover=-1;Invalidate();
  }
  bool ndsPad,gbaPad;
  int padStat=-1,padFrames;
  string padOwner;
  int lastPadStat;
  string lastPadOwner;
  bool PadHighlightVisible{
   get{return padStat>=0&&(!(hoenn||kanto)||padFrames%60<30);}
  }
  void ClearPadStat(){
   lastPadOwner=null;lastPadStat=0;
   if(padStat<0)return;
   padStat=-1;padOwner=null;Invalidate();
  }
  void OpenSceneInfo(){
   if(page!=ViewPage.Home||bagOpen||statsOpen||detail>=0||padStat>=0)return;
    if(FirstFoe>=0&&opposingTrainer>0)OpenDex("T",opposingTrainer);
    else if(FirstFoe>=0)OpenMemberDex(pick>=6?ViewedMember:ViewedTarget(focusedFoe>=6?focusedFoe:FirstFoe));
    else if(currentRoute>0)QuickRoute(LeadMember==null?0:(int)LeadMember[2]);
    else if(LeadMember!=null)OpenMemberDex(LeadMember);
  }
  void AdvanceGbaPad(int keys,int elapsed){
   if(padStat>=0){
    bool visible=PadHighlightVisible;
    padFrames+=elapsed;
    if(padFrames>=150){
     lastPadOwner=padOwner;lastPadStat=padStat;
     padStat=-1;padOwner=null;Invalidate();
    }else if(visible!=PadHighlightVisible)Invalidate();
   }
   HandlePad(keys);
  }
  int previousPad=-1;
  bool HandleTargetPad(int keys,int pressed){
   int targetKeys=PadMask(4)|PadMask(5);
   if((pressed&targetKeys)!=0&&CanFocusFoe&&pick<6){
    // BattleHandlerBase indexes enemy slots from 1. L increments, R decrements.
    int first=FirstFoe,lastEnemy=slots[8]!=null?8:slots[7]!=null?7:6;
    int current=focusedFoe<6?first:focusedFoe;
    int step=(pressed&PadMask(4))!=0?1:-1;
    int next=current+step;
    while(next>=first&&next<=lastEnemy&&slots[next]==null)next+=step;
    FocusFoe((keys&targetKeys)==targetKeys?-1:Math.Max(first,Math.Min(lastEnemy,next)));
    return true;
   }
   return false;
  }
  void HandlePad(int keys){
   int pressed=keys&~previousPad;
   previousPad=keys;
   bool gba=hoenn||kanto;
   if(padStat>=0&&(pick<6||ViewedMember==null||Identity(ViewedMember)!=padOwner))ClearPadStat();
   if(!(gba?gbaPad:ndsPad)||pressed==0||(optionsPanel!=null&&!DexInFront))return;
   // Ignore the game's soft-reset chord.
   if((keys&780)==780||(keys&15)==15)return;
   if(counterPanel!=null){
    int previous=PadMask(6),next=PadMask(7);
    if((keys&(previous|next))==(previous|next)&&(pressed&(previous|next))!=0)counterPanel.Dispose();
    else if((pressed&previous)!=0)stepCounterPage(-1);
    else if((pressed&next)!=0)stepCounterPage(1);
    return;
   }
   if(dexPanel==null&&(statsOpen||detail>=0)){
    if(!statsOpen&&!bagOpen&&page==ViewPage.Home)HandleTargetPad(keys,pressed);
    return;
   }
   int paging=PadMask(6)|PadMask(7);
   if((gba||dexPanel!=null)&&(keys&paging)==paging&&(pressed&paging)!=0){
    if(dexBack!=null)dexBack();
    else BackPanel();
    return;
   }
   if(dexPanel!=null){
    if(dexPage!=null&&(pressed&paging)!=0)dexPage((pressed&PadMask(6))!=0?-1:1);
    return;
   }
   if(page!=ViewPage.Home||bagOpen){
    if((pressed&PadMask(6))!=0)StepPanelPage(-1);
    else if((pressed&PadMask(7))!=0)StepPanelPage(1);
    return;
   }
   if(gba&&padStat<0&&(pressed&PadMask(8))!=0){
    OpenSceneInfo();
    return;
   }
   if(pick>=6&&ViewedMember!=null&&(pressed&(PadMask(1)|PadMask(2)))!=0){
    if((pressed&PadMask(1))!=0){
     padOwner=Identity(ViewedMember);
     padStat=gba&&padStat<0&&lastPadOwner==padOwner?lastPadStat:(padStat+1)%6;
     padFrames=0;Invalidate();
    }else if(padStat>=0){
     ChangeMark((int)ViewedMember[0],padStat);padFrames=0;
    }
    return;
   }
   if(!gba&&(pressed&PadMask(3))!=0&&allowPin){TogglePin(pick<6&&focusedFoe>=6?focusedFoe:pick>=6?pick:FirstFoe);return;}
   if(HandleTargetPad(keys,pressed))return;
   if((pressed&PadMask(0))!=0)CycleView();
  }
  // CHANGE_VIEW visits both sides. Wheel navigation stays on the current side.
  void CycleView(){
   ClearPadStat();
   if(ghostLevel>0&&pinnedFoe==null){
    if(LeadMember!=null)SelectBattler(ViewingGhost?FirstAlly:6,false);
    return;
   }
   if(FirstFoe<0&&pinnedFoe==null){
    if(!GbaTracker)CycleBattler(1);
    return;
   }
   // Ironmon Battle.togglePokemonViewed alternates sides in doubles.
   // The NDS tracker cycles allies first, even with an opponent pinned.
   int[] order;
   if(GbaTracker){
    bool guest=gameGroup=="BPE"&&(opposingTrainer==514||opposingTrainer==734);
    order=new[]{lead,6,guest?-1:partner,7};
   }else if(pinnedFoe!=null){
    order=FirstFoe<0?new[]{FirstAlly,6}:new[]{lead,partner,thirdPartner,6};
   }else order=new[]{lead,partner,thirdPartner,6,7,8};
   int start=Array.IndexOf(order,pick);
   for(int i=1;i<=order.Length;i++){
    int slot=order[(start+i)%order.Length];
    if(slot<0||ViewedTarget(slot)==null)continue;
    SelectBattler(slot,false);return;
   }
  }
  bool allowPin;
  long[] pinnedFoe;
  int[] pinnedStats;
  long[] ViewedMember{get{return pick>=6?(pinnedFoe??cubePreview??slots[pick]):slots[pick];}}
  long[] ViewedTarget(int slot){return slot<0?null:slot>=6&&pinnedFoe!=null?pinnedFoe:slots[slot];}
  int pinnedSlot;
  void TogglePin(int slot){
   if(pinnedFoe==null){
    if(!allowPin||cubePreview!=null||!CubeStats&&(generation<4||generation>5)||slot<6||slot>8||slots[slot]==null)return;
    focusedFoe=-1;
    pinnedSlot=slot;
    pinnedVisit=VisitText(slot);
    pinnedReveal=RevealedType(slots[slot]);
    pinnedOriginal=(long[])HistoryMember(slots[slot]).Clone();
    pinnedBattle=LiveData(slots[slot]);
    pinnedStats=(int[])MemberData(slots[slot]).Clone();
    var observed=DisplayMoves(slots[slot]);
    pinnedMoves=observed==null?null:observed.ConvertAll(row=>row.Snapshot());
    List<HistoryEntry> individual;
    pinnedIndividual=history.TryGetValue(Identity(slots[slot]),out individual)
     ?individual.ConvertAll(row=>row.Snapshot()):null;
    pinnedFoe=(long[])slots[slot].Clone();
    pick=6;
   }else{
    var snapshot=pinnedFoe;
    pinnedVisit=null;
    pinnedFoe=null;pinnedMoves=pinnedIndividual=null;pinnedStats=null;pinnedBattle=pinnedOriginal=null;
    if(pick>=6)pick=SameEncounter(slots[pinnedSlot],snapshot)?pinnedSlot:FirstFoe>=0?FirstFoe:FirstAlly;
   }
   SelectBattler(pick);
  }
  bool doublesMode;
  void CycleBattler(int direction){
   if(pinnedFoe!=null&&pick>=6){
    SelectBattler(FirstAlly,false);return;
   }
   int[] order=pick>=6?new[]{6,7,8}:FirstFoe>=0?new[]{lead,partner,thirdPartner}:doublesMode?new[]{0,1}:new[]{0,1,2,3,4,5};
   int start=Array.IndexOf(order,pick);
   if(start<0&&direction<0)start=0;
   for(int i=1;i<=order.Length;i++){
    int slot=order[(start+direction*i+order.Length)%order.Length];
    if(slot<0||slots[slot]==null)continue;
    SelectBattler(slot,false);return;
   }
  }
  readonly Keys[] shortcuts={Keys.D1,Keys.D2,Keys.D3,Keys.D4,Keys.D5,Keys.D6,Keys.D0,Keys.M,Keys.D,Keys.B,Keys.N,Keys.L};
  readonly Dictionary<int,int[]> portraitIndex=new Dictionary<int,int[]>();
  string SettingsFile{get{return Path.Combine(Pilot.root,"tracker",gameGroup+".ini");}}
  Color PanelColor(string key){
   var colors=drawingPartyTheme?partyColors:palette;
   Color result;
   if(colors.TryGetValue(key,out result))return result;
   if(key=="physical"||key=="special"||key=="gear")return PanelColor("FFFFFF");
   if(key=="lowerText"||key=="heading")return PanelColor("FFFFFF");
   if(key=="lowerBorder")return PanelColor("97979C");
   if(key=="lowerBox")return PanelColor("212123");
   if(colors.ContainsKey("212123")&&colors["212123"].ToArgb()!=unchecked((int)0xff212123)){
    if(key=="232326"||key=="26262B"||key=="29292F")return colors["212123"];
    if(key=="41414A"||key=="34343A"||key=="303036"||key=="613B44")return Blend(colors["212123"],PanelColor("FFFFFF"),18);
   }
   return ColorTranslator.FromHtml("#"+key);
  }
  sealed class PalSheet{
   internal int width,height,length,total;
   internal long offset;
   internal int[] end;
  }
  readonly Dictionary<int,PalSheet> palSheets=new Dictionary<int,PalSheet>();
  readonly Dictionary<long,int> faintStart=new Dictionary<long,int>();
  int palKeys,lastInput=Environment.TickCount;
  bool allowWalking=true,friendshipReadiness=true,showPreEvolutions=true;
  static int WalkRow(int keys){
   bool right=(keys&16)!=0,left=(keys&32)!=0,up=(keys&64)!=0,down=(keys&128)!=0;
   if(right)return down?1:up?3:2;
   if(left)return down?7:up?5:6;
   return up?4:0;
  }
  bool DrawPal(Graphics g,int id,int x,int y,int size,long[] mon){
   return DrawPalFrame(g,id,x,y,size,mon,-1,0);
  }
  bool IndexPals(string path){
   if(palSheets.Count==0){
    if(!File.Exists(path))return false;
    using(var r=new BinaryReader(File.OpenRead(path))){
     int count=r.ReadInt32();
     for(int i=0;i<count;i++){
      int k=r.ReadInt32();
      var sheet=new PalSheet{width=r.ReadInt32(),height=r.ReadInt32(),end=new int[r.ReadInt32()]};
      for(int j=0;j<sheet.end.Length;j++)sheet.end[j]=sheet.total+=r.ReadInt32();
      sheet.length=r.ReadInt32();sheet.offset=r.BaseStream.Position;
      r.BaseStream.Position+=sheet.length;palSheets.Add(k,sheet);
     }
    }
   }
   return true;
  }
  readonly Dictionary<int,int[]> ndsPortraitIndex=new Dictionary<int,int[]>();
  static bool IndexPortraits(string file,Dictionary<int,int[]> index){
   if(index.Count==0){
    if(!File.Exists(file))return false;
    using(var r=new BinaryReader(File.OpenRead(file))){
     int count=r.ReadInt32();
     for(int i=0;i<count;i++)index.Add(r.ReadInt32(),new[]{r.ReadInt32(),r.ReadInt32()});
    }
   }
   return true;
  }
  bool DrawPalFrame(Graphics g,int id,int x,int y,int size,long[] mon,int requested,int facing){
   string path=Asset("walking.bin");
   if(!IndexPals(path))return false;
   int now=Environment.TickCount,status=Status(mon);
   bool walk=allowWalking&&(palKeys&240)!=0&&FirstFoe<0&&page==ViewPage.Home&&!bagOpen&&!statsOpen;
   int mode=status==6?3:status==2||unchecked((uint)(now-lastInput))>=55000?2:walk?1:0;
   if(requested>=0)mode=requested;
   PalSheet s;
   if(!palSheets.TryGetValue(mode*1000+id,out s)){
    mode=0;if(!palSheets.TryGetValue(id,out s))return false;
   }
   int key=20000+mode*1000+id;
   Image image;
   if(!sprites.TryGetValue(key,out image)){
    using(var f=File.OpenRead(path)){
     f.Position=s.offset;
     using(var r=new BinaryReader(f))
     using(var ms=new MemoryStream(r.ReadBytes(s.length)))
     using(var decoded=Image.FromStream(ms))sprites[key]=image=new Bitmap(decoded);
    }
   }
   uint elapsed=unchecked((uint)now);
   // Extension icons have no party PID. Keep their timing separate from live members.
   long identity=mon!=null?mon[1]:-(long)id;
   if(mode==3){
    int start;
    if(!faintStart.TryGetValue(identity,out start))faintStart[identity]=start=now;
    elapsed=unchecked((uint)(now-start));
   }else if(mon!=null||requested>=0)faintStart.Remove(identity);
   long tick=(long)elapsed*(fastIcons?90:60)/1000;
   tick=mode==3?Math.Min(s.total-1,tick):tick%s.total;
   int col=0;
   while(col<s.end.Length-1&&tick>=s.end[col])col++;
   int row=mode==1?(requested>=0?facing:WalkRow(palKeys)):0;
   int side=Math.Max(40,Math.Max(s.width,s.height));
   int w=s.width*size/side,h=s.height*size/side;
   g.DrawImage(image,new Rectangle(x+(size-w)/2,y+(size-h)/2,w,h),
    new Rectangle(col*s.width,row*s.height,s.width,s.height),GraphicsUnit.Pixel);
   return true;
  }
  bool DrawPortrait(Graphics g,int id,int x,int y,int size,bool shiny){
   if(iconSet==7)return DrawPal(g,id,x,y,size,null);
   int dex=int.Parse(stats[id-1].Split()[0]);
   int style=iconSet;
   if(style==6&&dex>386)style=1;
   if(!ds&&style>=2&&style<=4)style+=5;
   int key=style*1000+dex;
   string file=Asset("portraits.bin");
   if(!IndexPortraits(file,portraitIndex))return false;
   if(shiny&&style==5&&portraitIndex.ContainsKey(key+10000))key+=10000;
   return DrawIndexedPortrait(g,key,style,x,y,size);
  }
  bool DrawNdsForm(Graphics g,int form,int x,int y,int size,bool shiny){
   int style=iconSet>=1&&iconSet<=5?iconSet:1;
   if(style==5){
    // Stat forms already have their HGSS sheets in the shared archive.
    if(formStats.ContainsKey(form)){
     if(shiny&&DrawIndexedPortrait(g,200000+form,5,x,y,size))return true;
     if(DrawIndexedPortrait(g,100000+form,5,x,y,size))return true;
    }else{
     if(shiny&&DrawIndexedPortrait(g,580000+form,5,x,y,size))return true;
     if(DrawIndexedPortrait(g,550000+form,5,x,y,size))return true;
    }
    // A few forms have no walking sheet. Keep the correct appearance.
    style=1;
   }
   return DrawIndexedPortrait(g,400000+style*30000+form,style,x,y,size);
  }
  bool DrawIndexedPortrait(Graphics g,int key,int style,int x,int y,int size){
   string file=Asset(key>=400000?"forms/nds-icons.bin":"portraits.bin");
   var index=key>=400000?ndsPortraitIndex:portraitIndex;
   if(!IndexPortraits(file,index))return false;
   int[] entry;
   if(!index.TryGetValue(key,out entry))return false;
   Image image;
   if(!sprites.TryGetValue(key,out image)){
    using(var f=File.OpenRead(file)){
     f.Position=entry[0];
     using(var r=new BinaryReader(f))
     using(var ms=new MemoryStream(r.ReadBytes(entry[1])))
     using(var decoded=Image.FromStream(ms))sprites[key]=image=new Bitmap(decoded);
    }
   }
   if(style==5){
    int side=image.Width/4;
    g.DrawImage(image,new Rectangle(x,y,size,size),new Rectangle((animation%4)*side,direction*side,side,side),GraphicsUnit.Pixel);
   }else g.DrawImage(image,x,y,size,size);
   return true;
  }
  double MoveMatchup(int type,int attacker,int defender,int first,int second){
   return AttackMatchup(0,type,attacker,defender,first,second);
  }
  static bool BypassesAbility(int attacker){
   return attacker==104||attacker==163||attacker==164;
  }
  static bool OneHitKO(int move){
   return move==12||move==32||move==90||move==329;
  }
  bool SturdyBlocks(int attacker,long[] target){
   return includeAbility&&!BypassesAbility(attacker)&&EffectiveAbility(target)==5;
  }
  double AttackMatchup(int move,int type,int attacker,int defender,int first,int second){
   return ResolveMatchup(move,type,attacker,defender,first,second,-1);
  }
  // PokeAPI move_flag_map: sound (9) and ballistics (18). Self and
  // party moves do not target the opposing side.
  bool SoundStatus(int move){
   switch(move){
    case 45:case 46:case 47:case 48:case 103:case 195:case 319:case 320:return true;
    case 568:case 575:case 590:return generation>=6;
    default:return false;
   }
  }
  bool BlockedAttack(int move,int defender){
   if(defender==43){
    if(SoundStatus(move))return true;
    switch(move){
     case 173:case 253:case 304:return true;
     case 405:case 448:return generation>=4;
     case 496:case 497:case 547:case 555:return generation>=5;
     case 574:case 586:return generation>=6;
     case 664:case 691:case 728:return generation>=7;
    }
   }
   if(defender==171&&generation>=6){
    switch(move){
     case 121:case 140:case 188:case 190:case 192:case 247:case 296:case 301:
     case 311:case 331:case 350:case 360:case 396:case 402:case 411:case 412:
     case 426:case 439:case 443:case 486:case 491:case 545:return true;
     case 676:case 690:return generation>=7;
    }
   }
   return false;
  }
  double ResolveMatchup(int move,int type,int attacker,int defender,int first,int second,int revealed){
   // Only remove the identified type's immunity. The other type and
   // defensive abilities still apply, including Wonder Guard.
   int ignored=(type==0||type==1)&&(revealed==7||includeAbility&&attacker==113)?7:
    type==13&&revealed==16?16:-1;
   double value=first==ignored?1:Factor(type,first);
   if(first!=second&&second!=ignored)value*=Factor(type,second);
   if(generation>=6){
    // Apply both modifiers before Wonder Guard and damage-reducing abilities.
    if(move==573&&(first==10||second==10))value*=2/Factor(type,10);
    if(move==560)value*=Factor(2,first)*(second==first?1:Factor(2,second));
    if(generation>=7&&(move==713||move==714||move==722||move==723||move==724||move==725))attacker=104;
   }
   // Mold Breaker, Turboblaze and Teravolt bypass defensive abilities
   // except Prism Armor. Keep the generic defense page attacker-independent.
   bool bypass=BypassesAbility(attacker);
   if(includeAbility&&!bypass&&BlockedAttack(move,defender))return 0;
   if(!bypass||defender==232)value=DefenseMultiplier(type,defender,value);
   return value;
  }
  double LiveMatchup(int type,int attacker,long[] target,int[] data){
   return LiveAttack(0,type,attacker,target,data);
  }
  double LiveAttack(int move,int type,int attacker,long[] target,int[] data){
   int skill=EffectiveAbility(target),first=data[2],second=data[3];
   if(type==4&&generation>=4){
    int effects=InactiveEffects(target);
    bool arrows=generation>=6&&move==614;
    if(generation>=6&&target.Length>20&&skill!=103){
     if(target[20]==541)effects|=8;
     if(target[20]==278)effects|=20;
    }
    // Air Balloon and Magnet Rise survive Mold Breaker, but not Thousand Arrows.
    if((effects&8)!=0&&!arrows)return 0;
    if((effects&4)!=0||arrows){
     if(skill==26)skill=0;
     // Bit 16 means Iron Ball alone grounded the holder (Gen V onward).
     bool neutral=(effects&16)!=0||arrows&&(effects&4)==0;
     if(neutral&&(first==2||second==2)||first==2&&second==2)first=second=0;
     if(first==2)first=second;
     if(second==2)second=first;
    }
   }
   return ResolveMatchup(move,type,attacker,skill,first,second,RevealedType(target));
  }
  sealed class TargetLine{
   public int slot;
   public string position,name,power,accuracy,effect,notice;
   public string Describe(){
    string prefix=position+"  "+(name==null?"":name+"  ");
    return prefix+(notice??(UI.T("威力 ","Pow ")+power+UI.T("  命中 ","  Acc ")+accuracy+(effect==null?"":"  "+effect)));
   }
  }
  string TargetHint(int move,int index){
   return String.Join(Environment.NewLine,MoveTargets(move,index).ConvertAll(line=>line.Describe()));
  }
  const int TargetRowHit=160, TargetRowsY=168;
  static int TargetRowHeight(int count){return count==3?15:18;}
  bool StatusMatchup(int move){
   return SoundStatus(move)||(GbaTracker||NdsRows)&&StatusImmunities(move)!=0;
  }
  static bool FixedDamage(int move){
   switch(move){
    case 12:case 32:case 49:case 68:case 69:case 82:case 90:case 101:case 117:
    case 149:case 162:case 243:case 283:case 329:case 368:case 515:case 717:return true;
    default:return false;
   }
  }
  bool StatusBlocked(int move,int attacker,long[] target,int[] data){
   // Type immunities are independent of ability suppression and Mold Breaker.
   if((move!=137||GbaTracker)&&BlockedByType(move,data[2],data[3]))return true;
   if(!includeAbility||BypassesAbility(attacker))return false;
   int skill=EffectiveAbility(target);
   if(skill==43&&SoundStatus(move))return true;
   switch(move){
    case 46:return skill==21;
    case 47:case 320:return skill==15||skill==72;
    case 48:return skill==20;
    case 73:return generation>=5&&skill==157;
    case 77:case 92:case 139:return skill==17;
    case 137:return skill==7; // Ghost types are immune to Glare only on GBA.
    case 86:return skill==7||generation>=4&&(skill==10||skill==78)||generation>=5&&skill==31;
    case 261:return skill==18||skill==41;
    default:return false;
   }
  }
  double MoveFactor(int move,int type,int attacker,long[] target,int[] data){
   if(StatusMatchup(move))
    return StatusBlocked(move,attacker,target,data)?0:1;
   if(OneHitKO(move)&&SturdyBlocks(attacker,target))return 0;
   if(TypelessDamage(move))return 1;
   double factor=LiveAttack(move,type,attacker,target,data);
   // Ironmon Utils.netEffectiveness: fixed damage retains immunity only.
   return FixedDamage(move)&&factor!=0?1:factor;
  }
  bool HasTargetRows(int move){
   if((generation!=4&&generation!=5)||ViewedMember==null||move<1||move>info.Length||
      pinnedFoe!=null||TargetCount==1&&ViewedTarget(TargetSlot(0))==null)return false;
   int type=MoveType(move,ViewedMember);
   return StatusMatchup(move)||type>=0&&DamageClass(move,type)!=0;
  }
  List<TargetLine> MoveTargets(int move,int index){
   var lines=new List<TargetLine>();
   if(!HasTargetRows(move))return lines;
   var user=ViewedMember;
   int type=MoveType(move,user);
   var fields=info[move-1].Split();
   var powers=MovePower(move,user,index,fields[1]).Split('/');
   var accuracy=MoveAccuracy(move,user,fields[3]).Split('/');

   int count=TargetCount;
   for(int i=0;i<count;i++){
    int slot=TargetSlot(i);
    int column=pick<6&&focusedFoe>=6?focusedFoe-6:i;
    var line=new TargetLine{slot=slot};lines.Add(line);
    line.position=FoeColumns==1?(pick<6?UI.T("对手","Foe"):UI.T("我方","Ally")):(column==0?UI.T("左","Left"):column==1&&FoeColumns==3?UI.T("中","Center"):UI.T("右","Right"));
    var other=ViewedTarget(slot);
    if(other==null){line.notice=UI.T("空位","Empty");continue;}
    var data=MemberData(other);
    line.name=DisplayName(slot,data[0]);
    if(FaintedTarget(other)){line.notice=UI.T("濒死","Fainted");continue;}
    if(OutOfReach(move,slot)){line.notice=UI.T("超出射程","Too far");continue;}
    line.power=powers.Length==count?powers[i]:powers[0];
    line.accuracy=accuracy.Length==count?accuracy[i]:accuracy[0];
    if(showEffect)line.effect="×"+MoveFactor(move,type,EffectiveAbility(user),other,data).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
   }
   return lines;
  }
  // Ironmon MoveData.StatusMovesWillFail uses the two current battle types.
  static int StatusImmunities(int move){
   switch(move){
    case 73:return 1<<11;
    case 77:case 92:case 139:return (1<<3)|(1<<8);
    case 86:return 1<<4;
    case 137:return 1<<7;
    case 261:return 1<<9;
    default:return 0;
   }
  }
  static bool BlockedByType(int move,int first,int second){
   int mask=StatusImmunities(move);
   return (uint)first<18&&(mask&(1<<first))!=0||(uint)second<18&&(mask&(1<<second))!=0;
  }
  // A five-pixel chevron fits each target column even in triple battles.
  static readonly byte[] effectUp={32,80,136},effectDown={136,80,32},effectMiss={136,80,32,80,136};
  void DrawStage(Graphics g,int stage,int x,int y){
   // NDS negative stages fill from the top. Ironmon always fills bottom-up.
   int intensity=Math.Abs(stage);
   for(int i=0;i<Math.Min(3,intensity);i++){
    int offset=NdsRows&&stage<0?3+2*i:7-2*i;
    string color=intensity>3+i?(stage>0?"7CF65A":"FF6161"):"FFFFFF";
    PixelIcon(g,stage>0?effectUp:effectDown,x,y+offset,color);
   }
  }
  void DrawMultiplier(Graphics g,double factor,int x,int y){
   if(factor==1)return;
   if(factor==0){PixelIcon(g,effectMiss,x+3,y+4,"FF6161");return;}
   bool up=factor>1;
   bool twice=factor>=4||factor<=.25;
   var icon=up?effectUp:effectDown;
   string color=up?"7CF65A":"FF6161";
   PixelIcon(g,icon,x+3,y+(twice?4:5),color);
   if(twice)PixelIcon(g,icon,x+3,y+6,color);
  }
  void DrawEffect(Graphics g,int move,int target,int x,int y){
   int attack=MoveType(move,ViewedMember);
   long[] other=ViewedTarget(target);
   if(other==null||FaintedTarget(other))return;
   if(attack<0&&!StatusMatchup(move))return;
   var data=MemberData(other);
   var user=ViewedMember;
   int attacker=EffectiveAbility(user);
   double factor=MoveFactor(move,attack,attacker,other,data);
   DrawMultiplier(g,factor,x,y);
  }
  bool DefaultEnemyVitalsPower{get{return !(hoenn||kanto||generation==4||generation==5);}}
  void SetupOptions(){
   showEggData=GbaTracker;
   trackedFoeMoves=false;
   enemyVitalsPower=DefaultEnemyVitalsPower;
   showEffect=NdsRows;
   SetStyle(ControlStyles.Selectable,true);TabStop=true;
   if(File.Exists(SettingsFile)){
    try{LoadOptions(File.ReadAllLines(SettingsFile));}
    catch(IOException ex){logError=ex.Message;}
    catch(UnauthorizedAccessException ex){logError=ex.Message;}
   }
   portraitTimer.Tick+=(o,e)=>{
    animation=(animation+1)%4;
    if(iconSet==5||iconSet==7)Invalidate();
    else Invalidate(new Rectangle(0,214,Width,20));
   };
   VisibleChanged+=(o,e)=>RefreshOptions();
   RefreshOptions();
  }
  void RefreshOptions(){
   ApplyEggVisibility();
   SyncCoverage(false);
   if(GbaTracker)RefreshMoveHover();
   RefreshLeadViewer();
   BackColor=PanelColor("111113");
   footerTimer.Interval=new[]{3500,7000,3500,1750,1167,875}[rotation];
   footerTimer.Enabled=Visible&&(pedometer||showRoute||rotateStages||rotateDamage||rotateField)&&rotation!=0&&(HasRoamers||SupportsSteps);
   portraitTimer.Interval=iconSet==7?33:iconSet==5?(fastIcons?133:167):1000;
   portraitTimer.Enabled=Visible&&(iconSet==5||iconSet==7);
   Invalidate();
  }
  // Keep the carousel speed when a script temporarily stops rotation.
  bool editingOptions;
  int stoppedSpeed=2;
  void SavePanelOptions(){
   Atomic(SettingsFile,System.Text.Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,ExportOptions())));
  }
  readonly Dictionary<string,string> savedThemes=new Dictionary<string,string>();
  static bool ValidTheme(string name,string code){
   return name.Length>0&&name.Trim()==name&&name!="Active Theme (Custom)"&&
    System.Text.Encoding.UTF8.GetByteCount(name)<=128&&
    !System.Text.RegularExpressions.Regex.IsMatch(name,@"[|\p{C}\p{Zl}\p{Zp}]")&&
    System.Text.RegularExpressions.Regex.IsMatch(code,@"\A([0-9A-F]{6} ){11}[01] [01]\z");
  }
  string[] ExportOptions(){
   var rows=new List<string>();
   if(GbaTracker)rows.Add("showPreEvolutions="+(showPreEvolutions?1:0));
   if(GbaTracker){rows.Add("showEggData="+(showEggData?1:0));rows.Add("eggVisibilityVersion=1");}
   if(hoenn||kanto)rows.Add("hideUnbeaten="+(hideUnbeaten?1:0));
   if(gameGroup=="CPU")rows.Add("showFirstFight="+(showFirstFight?1:0));
   if(hoenn||kanto||generation==4||generation==5)
    for(int i=0;i<padBindings.Length;i++)if(PadAction(i))rows.Add("padButton"+i+"="+padBindings[i]);
   if(hoenn||kanto)rows.Add("gbaPad="+(gbaPad?1:0));
   rows.Add("ndsPad="+(ndsPad?1:0));
   rows.Add("allowPin="+(allowPin?1:0));
   rows.Add("doublesMode="+(doublesMode?1:0));
   rows.Add("nearMaxFriendshipPower="+(nearMaxFriendshipPower?1:0));
   rows.Add("enemyVitalsPower="+(enemyVitalsPower?1:0));
   rows.Add("variablePower="+(variablePower?1:0));
   rows.Add("gender="+(displayGender?1:0));rows.Add("category="+(showCategory?1:0));rows.Add("natureNumbers="+(natureNumbers?1:0));
   rows.Add("stoppedSpeed="+(rotation==0?stoppedSpeed:rotation));
   rows.Add("leadViewer="+(showLeadViewer?1:0));
   rows.Add("nicknames="+(showNickname?1:0));
   rows.Add("showCatchRate="+(showCatchRate?1:0));
   rows.Add("rotateField="+(rotateField?1:0));
   rows.Add("rotateDamage="+(rotateDamage?1:0));
   rows.Add("rotateStages="+(rotateStages?1:0));
   rows.Add("showTrainerSummary="+(showTrainerSummary?1:0));
   rows.Add("showRoute="+(showRoute?1:0));
   rows.Add("pedometer="+(pedometer?1:0));rows.Add("rotation="+rotation);rows.Add("stepGoal="+stepGoal);
   rows.Add("badgeSpacer="+(badgeSpacer?1:0));
   rows.Add("badgeLayout="+badgeLayout);rows.Add("badgeRegion="+badgeRegion);
   rows.Add("friendshipReadiness="+(friendshipReadiness?1:0));
   rows.Add("allowWalking="+(allowWalking?1:0));
   rows.Add("icon="+iconSet);rows.Add("badges="+badgeStyle);rows.Add("direction="+direction);
   string[] names="follow hide lock effect fast hp pp iv ev item bag pid align exp repel".Split();
   bool[] flags={followEnemy,hideValues,lockEnemy,showEffect,fastIcons,showHealHP,actualPP,showIV,showEV,showItem,showBag,showPid,alignRight,showExperience,showRepel};
   for(int i=0;i<names.Length;i++)rows.Add(names[i]+"="+(flags[i]?"1":"0"));
   if(GbaTracker||NdsRows){
    rows.Add("trackedFoeMoves="+(trackedFoeMoves?1:0));
    rows.Add("showVisits="+(showVisits?1:0));
   }
   rows.Add("finalOnly="+(finalOnly?1:0));
   if(NdsRows)rows.Add("accEva="+(showAccEva?1:0));
   if(NdsRows)rows.Add("hoverExp="+(hoverExperience?1:0));
   foreach(var pair in savedThemes)rows.Add("preset="+pair.Key+"|"+pair.Value);
   if(generation==4||generation==5)rows.Add("autoPartyTheme="+(autoPartyTheme?1:0));
   rows.Add("typeInk="+(typeInk?1:0));rows.Add("themeShadow="+(themeShadow?1:0));
   if(NdsTheme){
    rows.Add("moveIcons="+(moveIcons?1:0));rows.Add("tintIcons="+(tintIcons?1:0));rows.Add("blackBoxes="+(blackBoxes?1:0));
    foreach(string key in ndsIconKeys)rows.Add("color"+key+"="+(PanelColor(key).ToArgb()&0xffffff).ToString("X6"));
   }
   foreach(string key in themeKeys)rows.Add("color"+key+"="+(PanelColor(key).ToArgb()&0xffffff).ToString("X6"));
   for(int i=0;i<shortcuts.Length;i++)rows.Add("key"+i+"="+(int)shortcuts[i]);
   return rows.ToArray();
  }
  void LoadOptions(string[] rows){
   var values=new Dictionary<string,string>();
   savedThemes.Clear();
   foreach(string line in rows){
    if(line.StartsWith("preset=")){
     var parts=line.Substring(7).Split('|');
     if(parts.Length==2&&savedThemes.Count<128&&ValidTheme(parts[0],parts[1]))savedThemes[parts[0]]=parts[1];
     continue;
    }
    int i=line.IndexOf('=');
    if(i>0)values[line.Substring(0,i)]=line.Substring(i+1);
   }
   Func<string,int,int,int> get=(name,fallback,max)=>{
    int n;string s;
    return values.TryGetValue(name,out s)&&int.TryParse(s,out n)&&n>=0&&n<=max?n:fallback;
   };
   // Older files always saved the previous off default, even if never edited.
   showEggData=GbaTracker&&(!values.ContainsKey("eggVisibilityVersion")||get("showEggData",1,1)>0);
   hideUnbeaten=(hoenn||kanto)&&get("hideUnbeaten",0,1)>0;
   showFirstFight=get("showFirstFight",1,1)>0;
   for(int i=0;i<padBindings.Length;i++)padBindings[i]=get("padButton"+i,defaultPad[i],generation==3?9:11);
   for(int i=0;i<padBindings.Length;i++)if(PadAction(i)&&PadConflict(i,padBindings[i])>=0){
    defaultPad.CopyTo(padBindings,0);break;
   }
   gbaPad=get("gbaPad",0,1)>0;
   ndsPad=get("ndsPad",0,1)>0;
   allowPin=get("allowPin",0,1)>0;
   doublesMode=get("doublesMode",0,1)>0;
   nearMaxFriendshipPower=get("nearMaxFriendshipPower",1,1)>0;
   enemyVitalsPower=get("enemyVitalsPower",DefaultEnemyVitalsPower?1:0,1)>0;
   variablePower=get("variablePower",1,1)>0;
   displayGender=get("gender",0,1)>0;showCategory=get("category",1,1)>0;natureNumbers=get("natureNumbers",1,1)>0;
   stoppedSpeed=Math.Max(1,get("stoppedSpeed",2,5));
   showLeadViewer=get("leadViewer",0,1)>0;
   showNickname=get("nicknames",0,1)>0;
   showCatchRate=get("showCatchRate",0,1)>0;
   rotateField=get("rotateField",1,1)>0;
   rotateDamage=get("rotateDamage",1,1)>0;
   rotateStages=get("rotateStages",1,1)>0;
   showTrainerSummary=get("showTrainerSummary",1,1)>0;
   showRoute=get("showRoute",1,1)>0;
   pedometer=get("pedometer",0,1)>0;rotation=get("rotation",2,5);stepGoal=get("stepGoal",0,999999);
   badgeSpacer=get("badgeSpacer",1,1)>0;
   badgeLayout=get("badgeLayout",0,TwoRegions?5:3);badgeRegion=get("badgeRegion",0,TwoRegions?4:3);
   showPreEvolutions=get("showPreEvolutions",1,1)>0;
   friendshipReadiness=get("friendshipReadiness",1,1)>0;
   allowWalking=get("allowWalking",1,1)>0;
   iconSet=get("icon",0,hoenn||kanto?7:6);badgeStyle=get("badges",0,2);direction=get("direction",0,3);
   followEnemy=get("follow",0,1)>0;hideValues=get("hide",0,1)>0;lockEnemy=get("lock",0,1)>0;
   showEffect=get("effect",NdsRows?1:0,1)>0;fastIcons=get("fast",0,1)>0;
   showHealHP=get("hp",0,1)>0;actualPP=get("pp",1,1)>0;showIV=get("iv",1,1)>0;showEV=get("ev",1,1)>0;
   showRepel=get("repel",1,1)>0;
   showItem=get("item",1,1)>0;showBag=get("bag",1,1)>0;showPid=get("pid",1,1)>0;alignRight=get("align",1,1)>0;showExperience=get("exp",0,1)>0;
   trackedFoeMoves=(GbaTracker||NdsRows)&&get("trackedFoeMoves",0,1)>0;
   showVisits=(GbaTracker||NdsRows)&&get("showVisits",0,1)>0;
   finalOnly=get("finalOnly",0,1)>0;
   showAccEva=get("accEva",1,1)>0;
   hoverExperience=!NdsRows||get("hoverExp",1,1)>0;
   moveIcons=NdsTheme&&get("moveIcons",0,1)>0;tintIcons=NdsTheme&&get("tintIcons",0,1)>0;blackBoxes=NdsTheme&&get("blackBoxes",0,1)>0;
   autoPartyTheme=get("autoPartyTheme",0,1)>0;
   typeInk=get("typeInk",1,1)>0;themeShadow=get("themeShadow",1,1)>0;
   palette.Clear();
   var keys=new List<string>(themeKeys);
   if(NdsTheme)keys.AddRange(ndsIconKeys);
   foreach(string key in keys){
    string hex;int number;
    if(values.TryGetValue("color"+key,out hex)&&hex.Length==6&&int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,null,out number))
     palette[key]=Color.FromArgb(255,Color.FromArgb(number));
   }
   for(int i=0;i<shortcuts.Length;i++)shortcuts[i]=(Keys)get("key"+i,(int)shortcuts[i],0x7ffff);
  }
  bool DexInFront{
   get{return dexPanel!=null&&(optionsPanel==null||Controls.GetChildIndex(dexPanel)<Controls.GetChildIndex(optionsPanel));}
  }
  Func<Keys,bool> optionsCommand;
  protected override bool ProcessCmdKey(ref Message msg,Keys keyData){
   if(DexInFront){
    if(keyData==Keys.Escape&&dexBack!=null){dexBack();return true;}
    if((keyData==Keys.PageDown||keyData==Keys.PageUp)&&dexPage!=null){
     dexPage(keyData==Keys.PageDown?1:-1);return true;
    }
   }
   else if(optionsPanel!=null&&optionsCommand!=null&&optionsCommand(keyData))return true;
   if(dexPanel!=null||optionsPanel!=null)return base.ProcessCmdKey(ref msg,keyData);
   if(counterPanel!=null){
    if(keyData==Keys.Escape){counterPanel.Dispose();return true;}
    if(keyData==Keys.PageUp||keyData==Keys.PageDown){
     if(recordList5!=null&&recordList5.Focused)return base.ProcessCmdKey(ref msg,keyData);
     stepCounterPage(keyData==Keys.PageUp?-1:1);return true;
    }
    if(keyData==(Keys.Control|Keys.Tab)||keyData==(Keys.Control|Keys.Shift|Keys.Tab)){
     StepCounterTab((keyData&Keys.Shift)!=0?-1:1);return true;
    }
    return base.ProcessCmdKey(ref msg,keyData);
   }
   if(ViewedMember==null&&keyData==shortcuts[7]){Extras();return true;}
   if(keyData==Keys.Escape){BackPanel();return true;}
   int which=Array.IndexOf(shortcuts,keyData);
   if(which<0)return base.ProcessCmdKey(ref msg,keyData);
   HideHoverGrids();
   if(which==11){
    if(!allowPin&&pinnedFoe==null)return base.ProcessCmdKey(ref msg,keyData);
    TogglePin(pick<6&&focusedFoe>=6?focusedFoe:pick>=6?pick:FirstFoe);return true;
   }
   if(which==10){
    if(generation<4||generation>5||page!=ViewPage.Home||bagOpen||statsOpen||detail>=0)return base.ProcessCmdKey(ref msg,keyData);
    CycleView();return true;
   }
   if(which<7){
    if(which==6&&pinnedFoe==null){
     for(int i=0;i<3;i++){
      int next=6+((pick<6?0:pick-5)+i)%3;
      if(slots[next]!=null){which=next;break;}
     }
    }
    if(ViewedTarget(which)==null&&!(which==6&&ghostLevel>0))return true;
    returnToMenu=false;SelectBattler(which);return true;
   }else if(which==8){OpenDex("P",0);return true;}
   else page=which==7?ViewPage.Menu:ViewPage.Battle;
   returnToMenu=false;
   bagOpen=statsOpen=false;detail=-1;Invalidate();return true;
  }
  IEnumerable<string> EntriesWithMarks(){
   if(branchTrainer>0)yield return "RIVAL\t"+branchTrainer;
   foreach(string line in orderedLog)yield return line;
   foreach(string line in wildLog.Keys)yield return line;
   foreach(int slot in bookmarks)yield return "B\t"+slot;
   foreach(var pair in marks)yield return "M\t"+pair.Key+"\t"+new string(pair.Value).Replace('\0','.').Replace('−','-');
  }
  // A calculator, the capture window and another running instance can all
  // share a trainer. Serialize appends with the read/replace operation.
  void WithRecordLock(Action action){
   if(recordFile==null){action();return;}
   string name=@"Local\PokeRNGPilot.Record."+gameGroup+"."+Path.GetFileName(recordFile).ToUpperInvariant();
   using(var gate=new System.Threading.Mutex(false,name)){
    try{
     if(!gate.WaitOne(500))throw new IOException(UI.T("对战记录正在使用中。","Battle log is busy."));
    }catch(System.Threading.AbandonedMutexException){} // The caller now owns the mutex.
    try{action();}finally{gate.ReleaseMutex();}
   }
  }
  readonly HashSet<int> savedBookmarks=new HashSet<int>();
  readonly Dictionary<int,char[]> savedMarks=new Dictionary<int,char[]>();
  void RememberChoices(){
   savedBookmarks.Clear();savedBookmarks.UnionWith(bookmarks);
   savedMarks.Clear();
   foreach(var pair in marks)savedMarks.Add(pair.Key,(char[])pair.Value.Clone());
  }
  static bool HistoryRow(string line){
   return line.Length>=2&&line[1]=='\t'&&"01UF".IndexOf(line[0])>=0;
  }
  void RefreshSharedRecords(){
   if(recordFile==null||recordReadFailed)return;
   string[] lines;
   try{lines=File.ReadAllLines(recordFile);}
   catch(FileNotFoundException){return;}
   catch(DirectoryNotFoundException){return;}
   // Keep local edits relative to the last snapshot. Changes to separate
   // stats of the same species are independent, as are explicit removals.
   var removed=new HashSet<int>(savedBookmarks);removed.ExceptWith(bookmarks);
   var added=new HashSet<int>(bookmarks);added.ExceptWith(savedBookmarks);
   var flags=new Dictionary<int,char[]>(marks);
   var original=new Dictionary<int,char[]>(savedMarks);
   bookmarks.Clear();marks.Clear();
   // Another window can append between two observations of the same PID.
   // Replay changes in file order, then any still-unsaved local observations.
   // Keep visit tokens and live battle positions so no entry is counted twice.
   List<string> prior=null;
   if(Array.Exists(lines,line=>HistoryRow(line)&&!logged.Contains(line))){
    prior=orderedLog.FindAll(HistoryRow);
    orderedLog.RemoveAll(HistoryRow);
    logged.RemoveWhere(HistoryRow);
    ResetObservedHistory();
   }
   ReplayRows(lines,false);
   if(prior!=null)ReplayRows(prior.ToArray(),false);
   // An export refreshes the view without committing pending local edits.
   // Use the disk version as the next baseline even in that case.
   RememberChoices();
   bookmarks.ExceptWith(removed);bookmarks.UnionWith(added);
   var ids=new HashSet<int>(original.Keys);ids.UnionWith(flags.Keys);
   foreach(int id in ids){
    char[] before,after,merged;
    original.TryGetValue(id,out before);
    flags.TryGetValue(id,out after);
    if(!marks.TryGetValue(id,out merged))merged=new char[6];
    for(int i=0;i<6;i++){
     char value=after==null?'\0':after[i];
     if(value!=(before==null?'\0':before[i]))merged[i]=value;
    }
    if(Array.TrueForAll(merged,c=>c==0))marks.Remove(id);
    else marks[id]=merged;
   }
  }
  void WriteRecordFile(string file){
   Atomic(file,System.Text.Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,EntriesWithMarks())+Environment.NewLine));
  }
  void CommitRecords(){
   WriteRecordFile(recordFile);
   RememberChoices();
  }
  void ExportRecords(string file){
   WithRecordLock(()=>{
    bool same=String.Equals(file,recordFile,StringComparison.OrdinalIgnoreCase);
    if(same&&recordReadFailed)return;
    RefreshSharedRecords();
    if(same)CommitRecords();
    else WriteRecordFile(file);
   });
  }
  void WriteMarks(){
   if(recordFile==null||recordReadFailed)return;
   try{
    ExportRecords(recordFile);
    logError="";
   }catch(IOException ex){logError=ex.Message;}catch(UnauthorizedAccessException ex){logError=ex.Message;}
  }
  // NDS TrackedPokemonScreen uses a species template. Only observed opponents,
  // species-level move events and saved predictions belong in this browser.
  int speciesRevision;
  Action refreshSpecies;
  Panel TrackedSpeciesPage(int preferred){
   return EncounterPage(preferred,null);
  }
  Panel EncounterPage(int preferred,long[] member){
   var savedLog=recordFile;
   var ordered=new List<int>();
   Func<int,string> name=slot=>species[int.Parse(stats[slot-1].Split()[0])-1];
   Action rebuild=()=>{
    var pool=new HashSet<int>(marks.Keys);
    foreach(var key in foeMoves.Keys)pool.Add((int)key);
    foreach(int slot in levelBySpecies.Keys)pool.Add(slot);
    foreach(int slot in visits.Keys)pool.Add(slot);
    ordered.Clear();ordered.AddRange(pool);
    var comparer=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(UI.English?"en-US":"zh-CN"),true);
    ordered.Sort((a,b)=>{int result=comparer.Compare(name(a),name(b));return result==0?a.CompareTo(b):result;});
   };
   rebuild();
   Color bg=PanelColor("212123"),fg=PanelColor("FFFFFF"),gold=PanelColor("FFE464"),muted=PanelColor("B9B9C0");
   var view=new Panel{Name="TrackedSpecies",Dock=DockStyle.Fill,Size=new Size(708,405),BackColor=bg,ForeColor=fg};
   var tools=new ToolTip();
   view.Disposed+=(o,e)=>tools.Dispose();
   var top=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
   Func<string,string,Button> button=(id,text)=>{
    var b=new Button{Name=id,Text=text,FlatStyle=FlatStyle.Flat,ForeColor=fg,BackColor=PanelColor("111113"),
     UseMnemonic=false,Cursor=Cursors.Hand,AutoEllipsis=true};
    b.FlatAppearance.BorderSize=0;view.Controls.Add(b);return b;
   };
   var search=new TextBox{Name="SpeciesSearch",AccessibleName=UI.T("搜索名字或招式","Search name or move")};
   var caption=new Label{Text=search.AccessibleName,ForeColor=muted,TextAlign=ContentAlignment.MiddleLeft};
   caption.SetBounds(14,10,205,24);view.Controls.Add(caption);
   search.SetBounds(14,38,205,28);view.Controls.Add(search);search.TabIndex=0;
   tools.SetToolTip(search,search.AccessibleName);
   var list=new ListBox{Name="SpeciesIndex",BackColor=PanelColor("111113"),ForeColor=fg,BorderStyle=BorderStyle.None,
    IntegralHeight=false,Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left,TabIndex=1};
   list.SetBounds(14,76,205,268);view.Controls.Add(list);
   list.DrawMode=DrawMode.OwnerDrawFixed;
   list.ItemHeight=Math.Max(26,list.Font.Height+6);
   list.FontChanged+=(s,e)=>list.ItemHeight=Math.Max(26,list.Font.Height+6);
   list.DrawItem+=(s,e)=>{
    if(e.Index<0||e.Index>=list.Items.Count)return;
    bool selected=(e.State&DrawItemState.Selected)!=0;
    using(var fill=new SolidBrush(selected?gold:list.BackColor))e.Graphics.FillRectangle(fill,e.Bounds);
    var box=Rectangle.Inflate(e.Bounds,-7,0);
    TextRenderer.DrawText(e.Graphics,(string)list.Items[e.Index],e.Font,box,selected?PanelColor("111113"):fg,
     TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
   };
   var previous=button("SpeciesPrevious","‹");
   var next=button("SpeciesNext","›");
   previous.AccessibleName=UI.T("上一页","Previous");next.AccessibleName=UI.T("下一页","Next");
   var counter=new Label{Name="SpeciesCount",TextAlign=ContentAlignment.MiddleCenter};
   view.Controls.Add(counter);
   previous.SetBounds(14,355,46,36);counter.SetBounds(61,355,111,36);next.SetBounds(173,355,46,36);
   previous.Anchor=counter.Anchor=next.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;
   var back=button("SpeciesBack",UI.T("返回","Back"));
   back.SetBounds(612,14,82,34);back.Anchor=AnchorStyles.Right|AnchorStyles.Top;
   back.Click+=(o,e)=>view.Dispose();
   var portrait=new Panel{Location=new Point(232,14),Size=new Size(60,60)};
   var title=new Label{Name="SpeciesTitle",Anchor=top,ForeColor=gold,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
   var kind=new Label{Name="SpeciesTypes",Anchor=top,ForeColor=muted,TextAlign=ContentAlignment.MiddleLeft};
   var totals=new Label{Name="SpeciesVisits",Anchor=AnchorStyles.Top|AnchorStyles.Right,ForeColor=fg,
    AutoEllipsis=true,TextAlign=ContentAlignment.MiddleRight};
   title.SetBounds(304,14,300,29);kind.SetBounds(304,49,144,26);totals.SetBounds(448,49,246,26);
   view.Controls.AddRange(new Control[]{portrait,title,kind,totals});
   int current=0,variant=0;
   portrait.Paint+=(o,e)=>{if(current>0)Sprite(e.Graphics,current,0,0,60,false,null,variant);};
   var statsBar=new TableLayoutPanel{Location=new Point(232,82),Size=new Size(462,42),Anchor=top,ColumnCount=6,RowCount=1};
   view.Controls.Add(statsBar);
   var statNames=UI.T("HP 攻击 防御 特攻 特防 速度","HP Atk Def SpA SpD Spe").Split();
   var predictions=new Button[6];
   Action refreshMarks=()=>{
    char[] flags;
    marks.TryGetValue(current,out flags);
    for(int j=0;j<6;j++){
     char flag=flags==null?'\0':flags[j];
     predictions[j].Text=statNames[j]+" "+(flag==0?"·":flag.ToString());
     predictions[j].ForeColor=flag=='+'?PanelColor("7CF65A"):flag=='−'?PanelColor("FF6161"):flag=='='?gold:fg;
     predictions[j].Enabled=current>0&&recordFile==savedLog;
    }
   };
   for(int i=0;i<6;i++){
    int stat=i;
    var b=predictions[i]=button("SpeciesMark"+i,"");
    b.Dock=DockStyle.Fill;b.Margin=new Padding(0,0,2,0);
    statsBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/6));statsBar.Controls.Add(b,i,0);
    b.Click+=(s,e)=>{if(current>0&&savedLog==recordFile){ChangeMark(current,stat);refreshMarks();}};
   }
   var detail=new TextBox{Name="SpeciesDescription",ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
    BorderStyle=BorderStyle.None,BackColor=bg,ForeColor=fg,Anchor=top|AnchorStyles.Bottom};
   detail.SetBounds(232,278,462,113);view.Controls.Add(detail);
   var buttons=new Button[4];
   int explained=0;
   Action<int> explain=index=>{
    explained=index<0?0:(int)buttons[index].Tag;
    for(int i=0;i<4;i++)buttons[i].ForeColor=i==index?gold:fg;
    detail.Text=index<0?"":BuildDexHint("M",(int)buttons[index].Tag,"",true).TrimEnd();
   };
   for(int i=0;i<4;i++){
    int at=i;
    var b=buttons[i]=button("SpeciesMove"+i,"");
    b.SetBounds(232,132+34*i,462,32);b.Anchor=top;b.TextAlign=ContentAlignment.MiddleLeft;
    b.Click+=(o,e)=>{if(b.Tag!=null)explain(at);};
   }
   var matches=new List<int>();
   Action select=()=>{
    int index=list.SelectedIndex;
    current=index<0?0:matches[index];
    counter.Text=(index+1)+" / "+matches.Count;
    previous.Enabled=next.Enabled=matches.Count>1;
    int level;
    levelBySpecies.TryGetValue(current,out level);
    SpeciesVisits summary;
    totals.Text="";
    if(visits.TryGetValue(current,out summary)){
     if(summary.last>0)level=summary.last;
     foreach(var entry in onField)if(entry!=null&&entry.species==current)level=entry.level;
     totals.Text=UI.T("遇见记录  ","Total seen  ")+summary.total;
    }
    int form;
    encounterForms.TryGetValue(current,out form);
    bool individual=member!=null&&current==member[0];
    if(individual){
     level=(int)member[2];form=RecordForm(member);
     totals.Text="PID  "+member[1].ToString("X8");
    }
    variant=form>0?ProfileKey(current,form):0;
    string suffix=RecordSuffix(current,form);
    title.Text=current==0?UI.T("暂无记录","No records yet"):name(current)+suffix+(level>0?"    Lv. "+level:"");
    tools.SetToolTip(title,title.Text);
    kind.Text="";
    if(current>0){
     int[] data;
     if(!formStats.TryGetValue(variant,out data))data=Array.ConvertAll(stats[current-1].Split(),int.Parse);
     kind.Text=typeNames[data[2]]+(data[2]==data[3]?"":" / "+typeNames[data[3]]);
    }
    portrait.Invalidate();refreshMarks();
    List<HistoryEntry> rows;
    if(individual){
     rows=new List<HistoryEntry>();
     List<HistoryEntry> events;
     if(history.TryGetValue(Identity(member),out events)){
      for(int pos=12;pos<20;pos+=2){
       var move=events.Find(r=>r.id==member[pos]);
       if(move!=null)rows.Add(move);
      }
     }
    }else foeMoves.TryGetValue(current,out rows);
    int size=rows==null?0:Math.Min(4,rows.Count);
    // The species template has no confirmed current moves. Keep the live
    // member's LearnHeader cache intact while browsing the encounter log.
    var levels=new List<int>();
    if(!individual&&size>0&&level>1){
     var data=LevelUpData(formLevels.ContainsKey(variant)?variant:int.Parse(stats[current-1].Split()[0]));
     if(data!=null)foreach(var pair in data.Split(new[]{','},StringSplitOptions.RemoveEmptyEntries))
      levels.Add(int.Parse(pair.Split(':')[0]));
    }
    for(int i=0;i<4;i++){
     var b=buttons[i];
     b.Tag=i<size?(object)rows[i].id:null;
     b.Enabled=i<size;
     bool star=!individual&&i<size&&ReplacedByLevel(rows,i,level,levels);
     tools.SetToolTip(b,star?UI.T("* 可能已替换","* Possibly replaced"):"");
     b.Text=i<size?"  "+rows[i].text+(star?" *":"")+"     PP "+baseMovePP[rows[i].id]:i==0?UI.T("暂无记录","No records yet"):"—";
    }
    explain(size>0?0:-1);
   };
   list.SelectedIndexChanged+=(o,e)=>select();
   Action<int> cycle=step=>{if(matches.Count>0)list.SelectedIndex=(list.SelectedIndex+step+matches.Count)%matches.Count;};
   previous.Click+=(o,e)=>cycle(-1);next.Click+=(o,e)=>cycle(1);
   search.KeyDown+=(o,e)=>{
    if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){cycle(e.KeyCode==Keys.Down?1:-1);e.SuppressKeyPress=true;}
   };
   Action filter=()=>{
    string query=search.Text.Trim();
    int wanted=preferred==0?current:preferred;
    preferred=0;
    list.BeginUpdate();
    try{
     list.Items.Clear();matches.Clear();
     foreach(int slot in ordered){
      string label=name(slot);
      List<HistoryEntry> rows;
      if(label.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0&&
       (!foeMoves.TryGetValue(slot,out rows)||!rows.Exists(m=>moves[m.id].IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)))continue;
      matches.Add(slot);list.Items.Add(label);
     }
     if(matches.Count>0)list.SelectedIndex=Math.Max(0,matches.IndexOf(wanted));
     else select();
    }finally{list.EndUpdate();}
   };
   search.TextChanged+=(o,e)=>filter();
   filter();
   int revision=speciesRevision;
   Action refresh=()=>{
    if(recordFile!=savedLog){view.Dispose();return;}
    if(revision==speciesRevision)return;
    revision=speciesRevision;
    int prior=current,move=explained,first=list.TopIndex;
    rebuild();filter();
    if(current==prior&&current!=0){
     if(first>=0&&first<list.Items.Count)list.TopIndex=first;
     for(int i=0;i<buttons.Length;i++)if(object.Equals(buttons[i].Tag,move)){explain(i);break;}
    }
   };
   refreshSpecies+=refresh;
   view.Disposed+=(o,e)=>refreshSpecies-=refresh;
   return view;
  }
  void ChangeMark(int slot,int stat){
   char[] flags;
   if(!marks.TryGetValue(slot,out flags))marks[slot]=flags=new char[6];
   char old=flags[stat];
   flags[stat]=old=='+'?'−':old=='−'?'=':old=='='?'\0':'+';
   if(Array.TrueForAll(flags,v=>v==0))marks.Remove(slot);
   WriteMarks();Invalidate();
  }
  // StatMarkingScoreSheet.lua uses a 25-point margin on the three overlapping ranges.
  static bool CorrectMark(char mark,int stat,int skill,int value){
   Func<double,bool> inside=x=>mark=='+'?x>=90:mark=='−'?x<=95:mark=='='&&x>=45&&x<=140;
   if(stat==1&&(skill==37||skill==74))return inside(Math.Min(255,value*2));
   if(stat==1&&skill==55)return inside(Math.Min(255,value*1.5));
   if(stat==4&&skill==47&&inside(Math.Min(255,value*2)))return true;
   return inside(value);
  }
  sealed class EncounterStats {
   internal readonly HashSet<string> individuals=new HashSet<string>(),shiny=new HashSet<string>();
   internal readonly List<Dictionary<int,HashSet<string>>> groups=new List<Dictionary<int,HashSet<string>>>();
   internal EncounterStats(){for(int i=0;i<5;i++)groups.Add(new Dictionary<int,HashSet<string>>());}
   internal void Add(int group,int value,string identity){
    HashSet<string> members;
    if(!groups[group].TryGetValue(value,out members))groups[group][value]=members=new HashSet<string>();
    members.Add(identity);
   }
  }
  EncounterStats[] encounterStats={new EncounterStats(),new EncounterStats()};
  Action refreshChart;
  void TrackCounts(long[] mon,bool foe,string identity){
   var counts=encounterStats[foe?1:0];
   int[] data;
   int form=RecordForm(mon);
   if(form==0||!formStats.TryGetValue(ProfileKey((int)mon[0],form),out data))data=MemberData(mon);
   if(counts.individuals.Add(identity)){
    counts.Add(0,data[0],identity);
    counts.Add(1,data[2],identity);counts.Add(1,data[3],identity);
    counts.Add(4,data[1]<300?0:data[1]<400?1:data[1]<500?2:3,identity);
   }
   if(IsShiny(mon))counts.shiny.Add(identity);
   for(int i=12;i<20;i+=2)if(mon[i]>0&&mon[i]<moves.Length)counts.Add(2,(int)mon[i],identity);
   int ability=RecordAbility(mon);
   if(ability>0&&ability<=abilities.Length)counts.Add(3,ability,identity);
  }
  void ShowEncounterStats(){
   if(optionsPanel!=null)return;
   HideHoverGrids();hover=-1;tip.SetToolTip(this,null);
   var panel=optionsPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor};
   Controls.Add(panel);panel.BringToFront();
   var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);
   panel.Font=font;
   panel.Disposed+=(o,e)=>{refreshChart=null;optionsCommand=null;optionsPanel=null;font.Dispose();};
   int side=1,group=0,offset=0,tracked=-1,pageSize=7,filter=-1,parentOffset=0;
   string file=recordFile;
   string[] titles=UI.T("宝可梦|属性|招式|特性|种族值总和","Species|Types|Moves|Abilities|Base stat total").Split('|');
   string[] ranges={"< 300","300 – 399","400 – 499","500+"};
   var bars=new Panel{Name="EncounterBars",BackColor=BackColor};
   bars.SetBounds(4,32,panel.Width-8,panel.Height-63);
   panel.Controls.Add(bars);
   Func<string,int,int,int,Action,Button> button=(caption,x,y,width,click)=>{
    var b=new Button{Text=caption,FlatStyle=FlatStyle.Flat,BackColor=PanelColor("212123"),ForeColor=PanelColor("FFFFFF"),Cursor=Cursors.Hand,UseMnemonic=false};
    b.SetBounds(x,y,width,26);b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>click();panel.Controls.Add(b);return b;
   };
   Action render=null;
   var source=button("",4,3,58,()=>{side=1-side;filter=-1;offset=0;render();});
   var prev=button("‹",65,3,25,()=>{group=(group+4)%5;filter=-1;offset=0;render();});
   var title=new Label{Name="EncounterTitle",AutoEllipsis=true,ForeColor=PanelColor("FFE464"),TextAlign=ContentAlignment.MiddleCenter};
   panel.Controls.Add(title);
   var next=button("›",0,3,25,()=>{group=(group+1)%5;filter=-1;offset=0;render();});
   var close=button(UI.T("返回","Back"),0,3,48,()=>{
    if(filter<0){panel.Dispose();return;}
    filter=-1;offset=parentOffset;render();
   });
   next.Name="NextGroup";prev.Name="PreviousGroup";close.Name="Back";source.Name="EncounterSide";
   var summary=new Label{Name="EncounterSummary",AutoEllipsis=true,ForeColor=PanelColor("B9B9C0"),TextAlign=ContentAlignment.MiddleLeft};
   panel.Controls.Add(summary);
   var prevPage=button("‹",0,0,25,()=>{offset=Math.Max(0,offset-pageSize);render();});
   var nextPage=button("›",0,0,25,()=>{offset+=pageSize;render();});
   prevPage.Name="PreviousPage";nextPage.Name="NextPage";
   optionsCommand=key=>{
    Button action=key==Keys.Escape?close:key==Keys.PageDown?nextPage:key==Keys.PageUp?prevPage:
     key==Keys.Right?next:key==Keys.Left?prev:null;
    if(action==null)return false;
    if(action.Enabled)action.PerformClick();
    return true;
   };
   var hints=new ToolTip();
   panel.Disposed+=(o,e)=>hints.Dispose();
   render=()=>{
    tracked=orderedLog.Count;
    var data=encounterStats[side];
    HashSet<string> subset=null;
    if(filter>=0&&!data.groups[group].TryGetValue(filter,out subset))filter=-1;
    int category=subset==null?group:0,total=subset==null?data.individuals.Count:subset.Count;
    var counts=new Dictionary<int,int>();
    foreach(var pair in data.groups[category]){
     int matches=0;
     if(subset==null)matches=pair.Value.Count;
     else foreach(string identity in pair.Value)if(subset.Contains(identity))matches++;
     if(matches>0)counts.Add(pair.Key,matches);
    }
    var keys=new List<int>(counts.Keys);
    keys.Sort((a,b)=>category==4||counts[a]==counts[b]?a.CompareTo(b):counts[b].CompareTo(counts[a]));
    int w=panel.Width,h=panel.Height;
    bars.SetBounds(4,32,Math.Max(1,w-8),Math.Max(1,h-63));
    pageSize=Math.Max(1,(bars.Height+2)/24);
    offset=Math.Min(offset,Math.Max(0,keys.Count-1))/pageSize*pageSize;
    source.Text=side==1?UI.T("对手 ⇄","Foe ⇄"):UI.T("队伍 ⇄","Party ⇄");
    string caption=filter<0?titles[group]:group==1?typeNames[filter]:ranges[filter];
    title.SetBounds(91,3,w-174,26);title.Text=caption+"   "+(1+offset/pageSize)+"/"+Math.Max(1,(keys.Count+pageSize-1)/pageSize);
    hints.SetToolTip(title,title.Text);
    next.Left=w-81;close.Left=w-52;
    prevPage.Location=new Point(w-57,h-29);nextPage.Location=new Point(w-29,h-29);
    prevPage.Enabled=offset>0;nextPage.Enabled=offset+pageSize<keys.Count;
    summary.SetBounds(7,h-29,w-68,26);
    int shiny=0;
    if(subset==null)shiny=data.shiny.Count;
    else foreach(string identity in data.shiny)if(subset.Contains(identity))shiny++;
    summary.Text=UI.T("种类 ","Species ")+(subset==null?data.groups[0].Count:keys.Count)+UI.T("    个体 ","   Total ")+total+UI.T("    异色 ","   Shiny ")+shiny;
    hints.SetToolTip(summary,summary.Text);
    bars.SuspendLayout();
    while(bars.Controls.Count>0){hints.SetToolTip(bars.Controls[0],null);bars.Controls[0].Dispose();}
    if(keys.Count==0)bars.Controls.Add(new Label{Text=UI.T("暂无记录","No records yet"),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,ForeColor=PanelColor("B9B9C0")});
    for(int i=offset;i<Math.Min(keys.Count,offset+pageSize);i++){
     int id=keys[i],count=counts[id];
     string label=category==0?species[id-1]:category==1?typeNames[id]:category==2?moves[id]:category==3?abilities[id-1]:ranges[id];
     string kind=category==0?"P":category==2?"M":category==3?"A":null;
     var row=new Panel{Tag=id,BackColor=PanelColor("212123"),Cursor=Cursors.Hand};
     row.SetBounds(0,(i-offset)*24,bars.Width,22);
     double fraction=(double)count/total;
     string value=count+"   "+(fraction*100).ToString("0.#")+"%";
     row.AccessibleName=label+"   "+value;
     hints.SetToolTip(row,row.AccessibleName);
     row.Paint+=(sender,e)=>{
      using(var fill=new SolidBrush(PanelColor("41414A")))e.Graphics.FillRectangle(fill,0,0,(int)(row.Width*fraction),22);
      var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
      TextRenderer.DrawText(e.Graphics,label,font,new Rectangle(6,0,row.Width-111,22),PanelColor("FFFFFF"),flags);
      TextRenderer.DrawText(e.Graphics,value+"  ›",font,new Rectangle(row.Width-103,0,97,22),PanelColor("FFE464"),flags|TextFormatFlags.Right);
     };
     if(kind!=null)row.Click+=(o,e)=>OpenDex(kind,id);
     else row.Click+=(o,e)=>{parentOffset=offset;offset=0;filter=id;render();};
     bars.Controls.Add(row);
    }
    bars.ResumeLayout();
   };
   refreshChart=()=>{if(recordFile!=file)panel.Dispose();else if(tracked!=orderedLog.Count)render();};
   panel.Resize+=(o,e)=>render();
   panel.MouseWheel+=(o,e)=>{if(e.Delta<0&&nextPage.Enabled)nextPage.PerformClick();else if(e.Delta>0&&prevPage.Enabled)prevPage.PerformClick();};
   render();source.Focus();
  }
  static readonly int[][] rankFields={new[]{3,5},new[]{1,5},new[]{0,4},new[]{0,2},new[]{0,2,4},new[]{0,2,4}};
  int[] RankSpecies(int category,Dictionary<int,int[]> data){
   var scores=new Dictionary<int,int>();
   foreach(var pair in data){
    int sum=0;
    foreach(int i in rankFields[category])sum+=pair.Value[i];
    scores.Add(pair.Key,sum);
   }
   var ids=new List<int>(scores.Keys);
   ids.Sort((a,b)=>scores[a]==scores[b]?a.CompareTo(b):category==5?scores[a].CompareTo(scores[b]):scores[b].CompareTo(scores[a]));
   return ids.GetRange(0,Math.Min(10,ids.Count)).ToArray();
  }
  void ShowRankings(){
   if(optionsPanel!=null)return;
   if(book==null)book=new DexBook(dexVersion,stats);
   var data=new Dictionary<int,int[]>();
   foreach(var pair in book.pokemon)if(book.slot.ContainsKey(pair.Key))data.Add(pair.Key,Array.ConvertAll(pair.Value[4].Split(),int.Parse));
   if(data.Count==0)return;
   var host=optionsPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor};
   Controls.Add(host);host.BringToFront();
   var pixel=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);
   host.Font=pixel;
   host.Disposed+=(o,e)=>{optionsPanel=null;pixel.Dispose();};
   string[] labels=UI.T("特攻与速度|攻击与速度|特殊耐久|物理耐久|综合耐久最高|综合耐久最低","Special attackers|Physical attackers|Special walls|Physical walls|Bulkiest overall|Most frail").Split('|');
   int category=0,index=0;
   int[] ids=RankSpecies(category,data);
   Func<string,int,int,int,Action,Button> add=(caption,x,y,width,click)=>{
    var b=new Button{Text=caption,FlatStyle=FlatStyle.Flat,BackColor=PanelColor("303036"),ForeColor=PanelColor("FFFFFF"),Cursor=Cursors.Hand,UseMnemonic=false};
    b.SetBounds(x,y,width,25);b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>click();host.Controls.Add(b);return b;
   };
   Action refresh=null;
   Action<int> change=step=>{category=(category+step+6)%6;index=0;ids=RankSpecies(category,data);refresh();};
   Action<int> select=step=>{index=(index+step+ids.Length)%ids.Length;refresh();};
   add("‹",4,4,28,()=>change(-1));
   var right=add("›",0,4,28,()=>change(1));
   var back=add(UI.T("返回","Back"),0,4,52,()=>host.Dispose());
   add("‹",4,36,28,()=>select(-1));
   var forward=add("›",0,36,28,()=>select(1));
   var link=add("",35,36,100,()=>OpenDex("P",ids[index]));
   link.ForeColor=PanelColor("FFE464");
   refresh=()=>{
    int w=host.Width;
    right.Left=w-87;back.Left=w-56;forward.Left=w-32;link.Width=Math.Max(1,w-70);
    link.Text="#"+(index+1)+"   "+species[ids[index]-1]+"  ›";
    host.Invalidate();
   };
   host.Paint+=(o,e)=>{
    int w=host.Width,id=ids[index],sum=0,total=0;
    int[] vals=data[id],fields=rankFields[category];
    Action<string,int,int,int,string> print=(s,x,y,width,color)=>TextRenderer.DrawText(e.Graphics,s,pixel,new Rectangle(x,y,width,20),PanelColor(color),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
    print(labels[category],33,6,w-121,"FFFFFF");
    Sprite(e.Graphics,book.slot[id],8,65,43);
    var parts=new List<string>();
    foreach(int i in fields){sum+=vals[i];parts.Add(IVNames[i]);}
    foreach(int v in vals)total+=v;
    print(String.Join(" + ",parts)+" = "+sum,52,66,w-56,"FFE464");
    print(UI.T("种族值总和 ","Base stat total ")+total,52,86,w-56,"FFFFFF");
    int step=Math.Max(18,(host.Height-108)/6);
    for(int i=0;i<6;i++){
     int y=108+step*i;
     print(IVNames[i],3,y,46,"FFFFFF");print(vals[i].ToString(),w-42,y,40,"FFFFFF");
     using(var bg=new SolidBrush(PanelColor("37373B")))
     using(var fill=new SolidBrush(PanelColor(Array.IndexOf(fields,i)>=0?"FFE464":"80BED4"))){
      e.Graphics.FillRectangle(bg,51,y+5,w-96,10);
      e.Graphics.FillRectangle(fill,51,y+5,(w-96)*vals[i]/255,10);
     }
    }
   };
   host.Resize+=(o,e)=>refresh();
   host.MouseWheel+=(o,e)=>select(e.Delta>0?-1:1);
   refresh();link.Focus();
  }
  void ShowScores(){
   if(optionsPanel!=null)return;
   if(book==null)book=new DexBook(dexVersion,stats);
   string boundLog=recordFile;
   var panel=optionsPanel=new Panel{Dock=DockStyle.Fill,BackColor=BackColor};
   var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);
   panel.Font=font;panel.Disposed+=(o,e)=>{optionsPanel=null;font.Dispose();};
   Controls.Add(panel);panel.BringToFront();
   var exit=new Button{Text=UI.T("返回","Back"),FlatStyle=FlatStyle.Flat,BackColor=PanelColor("212123"),ForeColor=PanelColor("FFE464"),Cursor=Cursors.Hand};
   exit.SetBounds(panel.Width-56,3,50,25);exit.Anchor=AnchorStyles.Right|AnchorStyles.Top;
   exit.FlatAppearance.BorderSize=0;exit.Click+=(o,e)=>panel.Dispose();panel.Controls.Add(exit);
   var summary=new Label{ForeColor=PanelColor("FFFFFF"),TextAlign=ContentAlignment.MiddleLeft};
   summary.SetBounds(7,2,panel.Width-65,27);panel.Controls.Add(summary);
   var grid=new DataGridView{ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,
    AllowUserToResizeColumns=false,RowHeadersVisible=false,BackgroundColor=BackColor,BorderStyle=BorderStyle.None,
    GridColor=PanelColor("97979C"),EnableHeadersVisualStyles=false,ColumnHeadersHeight=25,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
   grid.DefaultCellStyle.BackColor=PanelColor("212123");grid.DefaultCellStyle.ForeColor=PanelColor("FFFFFF");
   grid.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
   grid.ColumnHeadersDefaultCellStyle.BackColor=BackColor;grid.ColumnHeadersDefaultCellStyle.ForeColor=PanelColor("B9B9C0");
   grid.ColumnHeadersDefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;
   grid.SetBounds(5,31,panel.Width-10,panel.Height-62);grid.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right|AnchorStyles.Bottom;
   grid.Columns.Add("species",UI.T("宝可梦","Species"));grid.Columns[0].FillWeight=240;
   for(int j=0;j<5;j++)grid.Columns.Add("s"+j,IVNames[j]);
   foreach(DataGridViewColumn col in grid.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
   panel.Controls.Add(grid);
   var help=new Label{ForeColor=PanelColor("B9B9C0"),Text=UI.T("点击数值修改标记，速度不计分","Click a stat to edit. Speed is ungraded.")};
   help.SetBounds(7,panel.Height-24,panel.Width-12,22);help.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;panel.Controls.Add(help);
   Action rebuild=()=>{
    int scroll=grid.FirstDisplayedScrollingRowIndex;
    int hits=0,total=0;
    grid.Rows.Clear();
    var keys=new List<int>(marks.Keys);keys.Sort();
    foreach(int slot in keys){
     char[] flags=marks[slot];
     if(new string(flags,0,5).Trim('\0').Length==0)continue;
     var meta=stats[slot-1].Split();int dex=int.Parse(meta[0]);
     string[] data;if(!book.pokemon.TryGetValue(dex,out data))continue;
     int skill=int.Parse(meta[4]);var values=data[4].Split();
     int idx=grid.Rows.Add();var row=grid.Rows[idx];row.Tag=slot;row.Cells[0].Value=species[dex-1];
     for(int j=0;j<5;j++){
      var cell=row.Cells[j+1];cell.Value=values[j];
      if(flags[j]==0)continue;
      bool ok=CorrectMark(flags[j],j,skill,int.Parse(values[j]));
      total++;if(ok)hits++;
      cell.Value=flags[j]+values[j];cell.Style.ForeColor=PanelColor(ok?"7CF65A":"FF6161");
      cell.ToolTipText=ok?UI.T("正确","Correct"):UI.T("错误","Incorrect");
     }
    }
    grid.ClearSelection();
    if(scroll>=0&&scroll<grid.RowCount)grid.FirstDisplayedScrollingRowIndex=scroll;
    double percent=total==0?0:Math.Round(hits*100.0/total,1);
    summary.Text=total==0?UI.T("右键能力名称添加标记","Right-click stats to mark"):
     (percent>=90?"A":percent>=80?"B":percent>=70?"C":"D")+"   "+percent+"%    "+UI.T("正确 ","Hits ")+hits+UI.T("    错误 ","    Misses ")+(total-hits);
    if(logError.Length>0)help.Text=logError;
   };
   grid.CellClick+=(o,e)=>{
    if(boundLog!=recordFile){panel.Dispose();return;}
    if(e.RowIndex<0||e.ColumnIndex<1)return;
    ChangeMark((int)grid.Rows[e.RowIndex].Tag,e.ColumnIndex-1);
    grid.BeginInvoke(new Action(()=>{if(!grid.IsDisposed)rebuild();}));
   };
   rebuild();
  }
  Panel optionsPanel;
  void ShowOptions(int tab){
   if(optionsPanel!=null)return;
   var before=ExportOptions();
   editingOptions=true;
   var panel=optionsPanel=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(24,24,27),ForeColor=Color.White};
   var font=new Font(fonts.Families[0],12,FontStyle.Regular,GraphicsUnit.Pixel);
   panel.Font=font;panel.Disposed+=(o,e)=>{editingOptions=false;if(!allowPin&&pinnedFoe!=null)TogglePin(6);optionsCommand=null;optionsPanel=null;font.Dispose();};
   Controls.Add(panel);panel.BringToFront();
   var area=new Panel{Name="OptionFields",AutoScroll=true};
   panel.Controls.Add(area);
   Func<Control,string,Action,Button> button=(owner,title,action)=>{
    var b=new Button{Text=title,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(48,48,54),ForeColor=Color.White,Cursor=Cursors.Hand};
    b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>action();owner.Controls.Add(b);return b;
   };
   var cancel=button(panel,UI.T("取消","Cancel"),()=>{LoadOptions(before);RefreshOptions();panel.Dispose();});
   var apply=button(panel,UI.T("保存","Save"),()=>{
    try{SavePanelOptions();}
    catch(Exception ex){MessageBox.Show(this,ex.Message);return;}
    bagOpen=statsOpen=false;panel.Dispose();RefreshOptions();
   });
   cancel.Name="CancelOptions";apply.Name="SaveOptions";apply.ForeColor=Color.Gold;
   var tabs=new Button[4];
   Action layout=()=>{
    int w=panel.Width,h=panel.Height;
    for(int i=0;i<4;i++)tabs[i].SetBounds(i*w/4,0,w/4-1,27);
    area.SetBounds(5,32,w-10,Math.Max(30,h-67));
    cancel.SetBounds(5,h-30,w/2-7,26);apply.SetBounds(w/2+2,h-30,w/2-7,26);
   };
   Action<int> draw=null;
   draw=index=>{
    tab=index;
    area.SuspendLayout();area.AutoScrollPosition=Point.Empty;
    while(area.Controls.Count>0)area.Controls[0].Dispose();
    for(int i=0;i<4;i++)tabs[i].ForeColor=index==i?Color.Gold:Color.White;
    int y=0,w=Math.Max(1,area.Width-SystemInformation.VerticalScrollBarWidth-4);
    Action<string,bool,Action<bool>> toggle=(text,value,change)=>{
     var check=new CheckBox{Text=text,Checked=value,Cursor=Cursors.Hand};
     int textWidth=Math.Max(1,w-6-19);
     int textHeight=TextRenderer.MeasureText(text,area.Font,new Size(textWidth,int.MaxValue),
      TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height;
     check.SetBounds(6,y,w-6,Math.Max(24,textHeight+4));y+=check.Height+1;
     check.CheckedChanged+=(o,e)=>{change(check.Checked);RefreshOptions();};area.Controls.Add(check);
    };
    Action<string,string[],int,Action<int>> combo=(text,items,value,change)=>{
     var title=new Label{Text=text,TextAlign=ContentAlignment.MiddleLeft};
     title.SetBounds(6,y,83,25);area.Controls.Add(title);
     var list=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Color.FromArgb(48,48,54),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
     list.Items.AddRange(items);list.SelectedIndex=value;list.SetBounds(91,y,w-92,25);y+=30;
     list.SelectedIndexChanged+=(o,e)=>{change(list.SelectedIndex);RefreshOptions();};area.Controls.Add(list);
    };
    if(index==0){
     var preview=new Panel{BackColor=PanelColor("212123")};
     preview.SetBounds(6,0,w-8,42);
     preview.Paint+=(o,e)=>{
      e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
      e.Graphics.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
      for(int i=0;i<6;i++){
       if(IsPartyEgg(i)){SpecialIcon(e.Graphics,412,(preview.Width*i)/6,0,40);continue;}
       var mon=slots[i];
       Sprite(e.Graphics,mon!=null?(int)mon[0]:1+i,(preview.Width*i)/6,0,40,IsShiny(mon),mon);
      }
     };
     EventHandler previewFrame=(o,e)=>{if((iconSet==5||iconSet==7)&&!preview.IsDisposed)preview.Invalidate();};
     portraitTimer.Tick+=previewFrame;
     preview.Disposed+=(o,e)=>portraitTimer.Tick-=previewFrame;
     area.Controls.Add(preview);y=47;
     string portraits=UI.T("默认|NDS|竞技场|探险队|新版|心金魂银 · 动态|电子宠物","Default|NDS|Stadium|Explorers|Updated|HGSS animated|V-Pet");
     if(hoenn||kanto)portraits+=UI.T("|同行伙伴 · 动态","|Walking Pals");
     combo(UI.T("头像","Portrait"),portraits.Split('|'),iconSet,n=>{iconSet=n;preview.Invalidate();});
     combo(UI.T("头像朝向","Direction"),UI.T("正面|向左|向右|背面","Front|Left|Right|Back").Split('|'),direction,n=>{direction=n;preview.Invalidate();});
     combo(UI.T("徽章","Badges"),UI.T("全部|已获得|隐藏","All|Earned|Hide").Split('|'),badgeStyle,n=>badgeStyle=n);
     if(GbaTracker)toggle(UI.T("战后显示训练家进度","Trainer progress after battle"),showTrainerSummary,b=>showTrainerSummary=b);
     if(HasRouteLocation)toggle(UI.T("当前位置","Current location"),showRoute,b=>showRoute=b);
     if(hoenn||kanto){
      toggle(UI.T("场上状态","Field effects"),rotateField,b=>rotateField=b);
      toggle(UI.T("最近受到的伤害","Last damage taken"),rotateDamage,b=>rotateDamage=b);
      toggle(UI.T("战斗能力变化","Battle stat changes"),rotateStages,b=>rotateStages=b);
     }
     if(SupportsSteps)toggle(UI.T("计步器","Pedometer"),pedometer,b=>pedometer=b);
     if(HasRoamers||SupportsSteps)combo(UI.T("底栏轮播","Rotation"),UI.T("关闭|0.5×|1×|2×|3×|4×","Off|0.5×|1×|2×|3×|4×").Split('|'),rotation,n=>{if(rotation!=0)stoppedSpeed=rotation;rotation=n;});
     if(TwoRegions)combo(UI.T("地区","Regions"),UI.T("城都和关都|关都和城都|仅城都|仅关都|城都 → 关都","Johto + Kanto|Kanto + Johto|Johto|Kanto|Johto → Kanto").Split('|'),badgeRegion,n=>badgeRegion=n);
     if(generation<=5&&(ds||hoenn||kanto)){
      string layouts=UI.T("下方|上方|左侧|右侧","Below|Above|Left|Right");
      if(TwoRegions)layouts+=UI.T("|分列两侧|分列上下","|Left and right|Above and below");
      combo(UI.T("徽章位置","Position"),layouts.Split('|'),badgeLayout,n=>badgeLayout=n);
      if(ds)toggle(UI.T("徽章间距","Badge spacing"),badgeSpacer,b=>badgeSpacer=b);
     }
     if(GbaTracker)toggle(UI.T("允许查看蛋的资料","Allow viewing Egg details"),showEggData,b=>showEggData=b);
     if(hoenn||kanto)toggle(UI.T("显示亲密度进化进度和招式威力","Show friendship readiness and move power"),friendshipReadiness,b=>friendshipReadiness=b);
     if(hoenn||kanto)toggle(UI.T("同行伙伴跟随方向键","Walk with directional input"),allowWalking,b=>allowWalking=b);
     toggle(UI.T("队首动图窗口","Animated Pokémon popout"),showLeadViewer,b=>showLeadViewer=b);
     toggle(UI.T("加快头像动作","Faster animation"),fastIcons,b=>fastIcons=b);
     toggle(UI.T("显示性别","Show gender"),displayGender,b=>displayGender=b);
     toggle(UI.T("性格修正数值着色","Color stats by nature"),natureNumbers,b=>natureNumbers=b);
     toggle(UI.T("能力数值右对齐","Right-align stats"),alignRight,b=>alignRight=b);
     toggle(UI.T("个体值","IVs"),showIV,b=>showIV=b);
     toggle(UI.T("努力值","EVs"),showEV,b=>showEV=b);
     if(NdsRows)toggle(UI.T("显示命中和闪避","Show Accuracy and Evasion"),showAccEva,b=>showAccEva=b);
     if(NdsRows)combo(UI.T("经验条","EXP bar"),UI.T("关闭|悬停等级时显示|常显","Off|Hover over level|Always").Split('|'),
      showExperience?2:hoverExperience?1:0,n=>{showExperience=n==2;hoverExperience=n!=0;});
     else toggle(UI.T("常显经验条","Always show EXP bar"),showExperience,b=>showExperience=b);
     if(hoenn||kanto||generation==4||generation==5)toggle(UI.T("显示队员昵称","Show nicknames"),showNickname,b=>showNickname=b);
     toggle(UI.T("携带道具","Held item"),showItem,b=>showItem=b);
     if(hoenn||kanto||generation==4||generation==5)toggle(UI.T("喷雾剂剩余步数","Repel steps"),showRepel,b=>showRepel=b);
     toggle(UI.T("背包回复","Bag heals"),showBag,b=>showBag=b);
     toggle(UI.T("用 HP 显示回复量","Show healing as HP"),showHealHP,b=>showHealHP=b);
     toggle(UI.T("没有背包数据时显示 PID","Show PID without bag data"),showPid,b=>showPid=b);
    }else if(index==1){
     if(generation==4||generation==5||CubeStats)toggle(UI.T("允许锁定对手快照","Enable opponent locking"),allowPin,b=>allowPin=b);
     if(gameGroup=="CPU")toggle(UI.T("首战结束前显示我方数据","Show party stats before first battle ends"),showFirstFight,b=>showFirstFight=b);
     if(generation==4||generation==5)toggle(UI.T("双打模式（战斗外只轮换前两位）","Cycle first two outside battle"),doublesMode,b=>doublesMode=b);
     toggle(UI.T("遇敌时切换到对手","Switch to new opponent"),followEnemy,b=>followEnemy=b);
     toggle(UI.T("换队员时继续查看对手","Keep opponent selected"),lockEnemy,b=>lockEnemy=b);
     toggle(UI.T("隐藏对手个体值和努力值","Hide opponent IVs and EVs"),hideValues,b=>hideValues=b);
     if(hoenn||kanto)toggle(UI.T("隐藏未击败训练家的队员","Hide unbeaten trainers’ teams"),hideUnbeaten,b=>hideUnbeaten=b);
     if(GbaTracker||NdsRows)toggle(UI.T("主屏显示对手的遇见记录","Show encounters on the main screen"),showVisits,b=>showVisits=b);
     if(GbaTracker||NdsRows)toggle(UI.T("主屏显示同种对手的招式记录","Show tracked enemy moves on the main screen"),trackedFoeMoves,b=>{
      trackedFoeMoves=b;detail=hover=-1;HideMoveGrid();
      if(GbaTracker)tip.SetToolTip(this,"");
      Invalidate();
     });
     toggle(UI.T("显示对手剩余 PP","Show remaining enemy PP"),actualPP,b=>actualPP=b);
     if(hoenn||kanto)toggle(UI.T("底栏显示精灵球捕获率","Poké Ball catch rate"),showCatchRate,b=>showCatchRate=b);
     toggle(UI.T("显示物理与特殊图标","Show move categories"),showCategory,b=>showCategory=b);
     toggle(hoenn||kanto?UI.T("按战况计算威力与一击必杀命中率","Dynamic power and OHKO accuracy"):UI.T("按当前战况计算招式威力","Calculate variable move power"),variablePower,b=>variablePower=b);
     if(hoenn||kanto)toggle(UI.T("报恩和迁怒仅显示 100 以上的威力","Return / Frustration: show only 100+"),nearMaxFriendshipPower,b=>nearMaxFriendshipPower=b);
     if(NdsRows)toggle(UI.T("我方报恩仅显示 100 以上的威力，迁怒显示 <FR","Party Return only at 100+ power, Frustration as <FR"),nearMaxFriendshipPower,b=>nearMaxFriendshipPower=b);
     toggle(UI.T("按对手 HP 和亲密度计算其招式威力","Use foe HP and friendship for power"),enemyVitalsPower,b=>enemyVitalsPower=b);
     toggle(UI.T("显示招式属性克制","Show type effectiveness"),showEffect,b=>showEffect=b);
    }else if(index==2){
     var labels=UI.T("背景|上框背景|上框边线|正文|辅助文字|强调|提升|降低|招式文字|下框边线|下框背景|标题","Background|Upper box|Upper border|Text|Secondary|Accent|Boost|Drop|Move text|Lower border|Lower box|Heading").Split('|');
     CheckBox follow=null;
     if(generation==4||generation==5){
      toggle(UI.T("配色跟随队首宝可梦","Match lead Pokémon colors"),autoPartyTheme,b=>autoPartyTheme=b);
      follow=(CheckBox)area.Controls[area.Controls.Count-1];
      follow.Name="autoPartyTheme";
     }
     var presets=new List<string>{UI.T("自定义","Custom"),UI.T("默认主题","Default Theme")};
     var codes=new List<string>{"","FFFFFF FFFFFF 00FF00 FF0000 FFFF00 FFFFFF AAAAAA 222222 AAAAAA 222222 000000 1 1"};
     foreach(string line in File.ReadAllLines(Asset("themes.txt"))){
      string[] parts=line.Split('|');
      if(parts.Length!=2||!System.Text.RegularExpressions.Regex.IsMatch(parts[1],@"^([0-9A-F]{6} ){11}[01] [01]$"))continue;
      presets.Add(parts[0]);codes.Add(parts[1]);
     }
     foreach(var pair in savedThemes){
      int existing=pair.Key=="Default Theme"?1:presets.FindIndex(2,item=>item==pair.Key);
      if(existing>=0)codes[existing]=pair.Value;
      else{presets.Add(pair.Key);codes.Add(pair.Value);}
     }
     var custom=new Dictionary<string,Color>(palette);
     bool customInk=typeInk,customShadow=themeShadow;
     var swatchKeys=new List<string>(themeKeys);
     if(NdsTheme){
      swatchKeys.AddRange(ndsIconKeys);
      labels=(String.Join("|",labels)+UI.T("|物理图标|特殊图标|设置图标","|Physical icon|Special icon|Gear icon")).Split('|');
     }
     var repaintAll=new List<Action>();
     combo(UI.T("主题预设","Theme"),presets.ToArray(),Math.Max(0,codes.IndexOf(ThemeCode())),n=>{
      if(n<0)return;
      if(follow!=null)follow.Checked=false;
      if(n==0){
       palette.Clear();
       foreach(var pair in custom)palette[pair.Key]=pair.Value;
       typeInk=customInk;themeShadow=customShadow;
      }else UseTheme(codes[n]);
      foreach(var paint in repaintAll)paint();
     });
     var selector=(ComboBox)area.Controls[area.Controls.Count-1];
     button(area,UI.T("导入主题","Import theme"),()=>{if(ExchangeTheme(true)){RefreshOptions();draw(2);}}).SetBounds(0,y,w/2-3,26);
     button(area,UI.T("导出主题","Export theme"),()=>ExchangeTheme(false)).SetBounds(w/2,y,w/2-3,26);
     y+=30;
     for(int i=0;i<swatchKeys.Count;i++){
      string key=swatchKeys[i];
      Button swatch=null;
      Action repaint=()=>{swatch.BackColor=PanelColor(key);swatch.ForeColor=swatch.BackColor.GetBrightness()>.53?Color.Black:Color.White;};
      swatch=button(area,labels[i],()=>{
       using(var picker=new ColorDialog{Color=PanelColor(key),FullOpen=true}){
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        if(follow!=null)follow.Checked=false;
        palette[key]=picker.Color;
        custom=new Dictionary<string,Color>(palette);customInk=typeInk;customShadow=themeShadow;
        selector.SelectedIndex=0;repaint();RefreshOptions();
       }
      });
      swatch.SetBounds(i%2*(w/2),y+i/2*28,w/2-3,25);repaintAll.Add(repaint);repaint();
     }
     y+=((swatchKeys.Count+1)/2)*28;
     bool syncing=false;
     Action changed=()=>{
      if(follow!=null)follow.Checked=false;
      custom=new Dictionary<string,Color>(palette);customInk=typeInk;customShadow=themeShadow;
      selector.SelectedIndex=0;
     };
     toggle(UI.T("按属性着色招式名","Color moves by type"),typeInk,b=>{if(!syncing){typeInk=b;changed();}});
     var inkToggle=(CheckBox)area.Controls[area.Controls.Count-1];
     toggle(UI.T("文字阴影","Text shadows"),themeShadow,b=>{if(!syncing){themeShadow=b;changed();}});
     var shadowToggle=(CheckBox)area.Controls[area.Controls.Count-1];
     repaintAll.Add(()=>{syncing=true;inkToggle.Checked=typeInk;shadowToggle.Checked=themeShadow;syncing=false;});
     if(NdsTheme){
      toggle(UI.T("显示招式属性图标","Move type icons"),moveIcons,b=>{moveIcons=b;follow.Checked=false;});
      toggle(UI.T("彩色属性图标","Color type icons"),tintIcons,b=>{tintIcons=b;follow.Checked=false;});
      toggle(UI.T("纯黑背景","Black backgrounds"),blackBoxes,b=>{blackBoxes=b;follow.Checked=false;});
      toggle(UI.T("显示物理与特殊图标","Physical and special icons"),showCategory,b=>{showCategory=b;follow.Checked=false;});
     }
     var resetColors=button(area,UI.T("恢复默认配色","Reset colors"),()=>{palette.Clear();if(NdsTheme)showCategory=true;moveIcons=tintIcons=blackBoxes=autoPartyTheme=false;typeInk=themeShadow=true;RefreshOptions();draw(2);});
     resetColors.Name="resetColors";resetColors.SetBounds(0,y,w-3,26);
    }else{
     if(hoenn||kanto||generation==4||generation==5){
      bool gba=hoenn||kanto;
      toggle(UI.T("游戏按键联动","Game controls"),gba?gbaPad:ndsPad,b=>{
       if(gba)gbaPad=b;else ndsPad=b;
       previousPad=-1;ClearPadStat();
      });
      var actions=UI.T("切换视图|对手 · 选能力|对手 · 标记|锁定对手|我方 · 目标 +|我方 · 目标 −|上一页|下一页|场景资料","Switch view|Foe · Stat|Foe · Mark|Lock foe|Target +|Target −|Previous|Next|Quick info").Split('|');
      var keys=(gba?"A B Select Start → ← ↑ ↓ R L":"A B Select Start → ← ↑ ↓ R L X Y").Split();
      var message=new Label{ForeColor=Color.Gold};
      var bindings=new ComboBox[actions.Length];
      for(int i=0;i<actions.Length;i++){
       if(!PadAction(i))continue;
       int n=i;
       var title=new Label{Text=actions[i],TextAlign=ContentAlignment.MiddleLeft};
       title.SetBounds(6,y,102,25);area.Controls.Add(title);
       var key=bindings[n]=new ComboBox{Name="padButton"+i,DropDownStyle=ComboBoxStyle.DropDownList,
        BackColor=Color.FromArgb(48,48,54),ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
       key.Items.AddRange(keys);key.SelectedIndex=padBindings[i];
       key.SetBounds(110,y,w-110,25);area.Controls.Add(key);y+=29;
       key.SelectedIndexChanged+=(o,e)=>{
        int value=key.SelectedIndex;
        if(value<0||value==padBindings[n])return;
        int conflict=PadConflict(n,value);
        if(conflict>=0){
         key.SelectedIndex=padBindings[n];
         message.Text=keys[value]+UI.T(" 已用于 "," in use by ")+actions[conflict];message.BringToFront();area.ScrollControlIntoView(message);
         return;
        }
        padBindings[n]=value;previousPad=-1;message.Text="";
       };
      }
      var reset=button(area,UI.T("恢复默认","Reset"),()=>{
       defaultPad.CopyTo(padBindings,0);previousPad=-1;
       for(int j=0;j<bindings.Length;j++)if(bindings[j]!=null)bindings[j].SelectedIndex=padBindings[j];
       message.Text="";
      });
      reset.Name="resetPad";reset.SetBounds(6,y,90,25);
      message.Name="padConflict";message.SetBounds(100,y,w-100,25);area.Controls.Add(message);y+=31;
      var heading=new Label{Text=UI.T("键盘快捷键","Keyboard shortcuts"),ForeColor=Color.Silver};
      heading.SetBounds(6,y,w-6,23);area.Controls.Add(heading);y+=25;
     }
     var names=UI.T("队员 1|队员 2|队员 3|队员 4|队员 5|队员 6|对手|菜单|图鉴|战斗详情|轮换查看|锁定对手","Party 1|Party 2|Party 3|Party 4|Party 5|Party 6|Enemy|Menu|Pokédex|Battle|Cycle slot|Lock foe").Split('|');
     for(int i=0;i<names.Length;i++){
      if(i==10&&(generation<4||generation>5))break;
      int n=i;
      var title=new Label{Text=names[i],TextAlign=ContentAlignment.MiddleLeft};title.SetBounds(6,y,102,25);area.Controls.Add(title);
      var b=button(area,shortcuts[n].ToString(),()=>{});
      b.SetBounds(110,y,w-110,25);y+=29;
      b.Click+=(o,e)=>{b.Text=UI.T("请按键","Press a key");b.Focus();};
      b.Leave+=(o,e)=>b.Text=shortcuts[n].ToString();
      b.KeyDown+=(o,e)=>{
       e.SuppressKeyPress=true;
       if(e.KeyCode==Keys.Escape){b.Text=shortcuts[n].ToString();return;}
       if(e.KeyCode==Keys.ControlKey||e.KeyCode==Keys.ShiftKey||e.KeyCode==Keys.Menu)return;
       int old=Array.IndexOf(shortcuts,e.KeyData,0,generation==4||generation==5?shortcuts.Length:10);
       if(old!=-1&&old!=n){b.Text=UI.T("已占用","In use");return;}
       shortcuts[n]=e.KeyData;b.Text=e.KeyData.ToString();
      };
     }
    }
    area.ResumeLayout(true);
   };
   string[] labelsTop=UI.T("外观|战斗|配色|快捷键","Display|Battle|Colors|Keys").Split('|');
   for(int i=0;i<4;i++){int n=i;tabs[i]=button(panel,labelsTop[i],()=>draw(n));tabs[i].Name="OptionsTab"+i;}
   optionsCommand=key=>{
    if(key==Keys.Escape){
     foreach(Control c in area.Controls)
      if((c is ComboBox&&((ComboBox)c).DroppedDown)||(tab==3&&c.Focused&&c is Button))return false;
     cancel.PerformClick();return true;
    }
    if(key!=(Keys.Control|Keys.Tab)&&key!=(Keys.Control|Keys.Shift|Keys.Tab))return false;
    draw((tab+((key&Keys.Shift)!=0?3:1))%4);tabs[tab].Focus();return true;
   };
   panel.Resize+=(o,e)=>{
    int width=area.Width,scroll=-area.AutoScrollPosition.Y;
    layout();
    if(width==area.Width)return;
    draw(tab);area.AutoScrollPosition=new Point(0,scroll);
   };
   layout();draw(tab);
  }
 }
}
