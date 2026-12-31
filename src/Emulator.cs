using System;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Diagnostics;
public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern uint frameNumber();
 [DllImport("pilot_desktop.dll")] static extern void reboot();
 [DllImport("pilot_desktop.dll")] static extern int clockMode(int mode,long ms);
 [DllImport("pilot_desktop.dll")] static extern long gameTime();
 [DllImport("pilot_desktop.dll")] static extern int battery([In,Out] byte[] block,int size,int restore);
 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly MenuStrip bar=new MenuStrip();
 readonly DateTime epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
 bool turbo,advance,record;
 int multiplier=8,clockIndex;
 DateTime selected=DateTime.Now;

 byte[][] history=new byte[120][];
 int head,used;
 void ClearHistory(){head=used=0;}
 void Remember(){
  if(history[head]==null)history[head]=new byte[snapshotSize()];
  if(snapshot(history[head],history[head].Length,0)==1){
   head=(head+1)%history.Length;used=Math.Min(used+1,history.Length);
  }
 }
 void Back(){
  if(used==0){status.Text=UI.T("请先在模拟菜单开启倒带记录，再运行游戏。","Enable rewind first.");return;}
  head=(head+history.Length-1)%history.Length;used--;
  paused=true;RefreshButtons();
  if(snapshot(history[head],history[head].Length,1)==0)status.Text=UI.T("无法回退。","Cannot rewind.");
 }
 void Next(){paused=true;advance=true;RefreshButtons();}
 bool Shortcut(Keys data,bool repeat){
  if(!loaded||busy)return false;
  if(data==keys[11]||data==(Keys.Control|Keys.P)){if(!repeat){paused=!paused;RefreshButtons();}return true;}
  if(data==Keys.Tab||data==(Keys.Shift|Keys.Tab)){
   if(!repeat && data!=Keys.Tab)turbo=!turbo;
   return true;
  }
  if(data==(Keys.Control|Keys.N)){Next();return true;}
  if(data==(Keys.Control|Keys.B)){Back();return true;}
  if(data==(Keys.Control|Keys.R)){if(!repeat)ResetGame();return true;}
  return false;
 }
 void ResetGame(){
  if(MessageBox.Show(this,UI.T("复位会丢失未保存的进度。继续吗？","Discard unsaved progress?"),UI.T("复位","Reset"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  reboot();confirmedZero=false;ClearHistory();paused=false;RefreshButtons();
 }
 void ClockDialog(){
  using(var d=new Form()){
   d.Text=UI.T("模拟时钟  RTC","RTC");d.StartPosition=FormStartPosition.CenterParent;
   d.FormBorderStyle=FormBorderStyle.FixedDialog;d.ClientSize=new Size(410,228);d.Font=Font;
   var mode=new ComboBox(){DropDownStyle=ComboBoxStyle.DropDownList};
   mode.Items.AddRange(new object[]{UI.T("跟随系统时间","System time"),UI.T("固定时间","Fixed time"),UI.T("从指定时间按模拟帧计时","Advance with frames"),UI.T("与系统保持时间差","Offset")});
   mode.SetBounds(20,20,370,30);d.Controls.Add(mode);
   var date=new DateTimePicker(){Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd HH:mm:ss",Value=clockIndex==0?DateTime.Now:selected};
   date.SetBounds(20,65,370,32);d.Controls.Add(date);
   mode.SelectedIndexChanged+=(o,e)=>date.Enabled=mode.SelectedIndex!=0;
   mode.SelectedIndex=clockIndex;
   var note=new Label(){Text=UI.T("仅调整模拟器 RTC，不会修改电脑时钟。游戏可能在复位后才重新读取时间。","Reset may be required.")};
   note.SetBounds(20,110,370,55);d.Controls.Add(note);
   var ok=new Button(){Text=UI.T("应用","Apply"),DialogResult=DialogResult.OK};ok.SetBounds(267,176,123,36);d.Controls.Add(ok);
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   clockIndex=mode.SelectedIndex;selected=date.Value;
   long ms=(long)(selected.ToUniversalTime()-epoch).TotalMilliseconds;
   if(clockIndex==2)ms-=(long)frameNumber()*280896000L/16777216L;
   if(clockIndex==3)ms-=(long)(DateTime.UtcNow-epoch).TotalMilliseconds;
   clockMode(clockIndex,clockIndex==0?0:ms);
   status.Text=UI.T("时钟已设置  ","RTC set ")+mode.Text;
  }
 }
 void SaveFile(bool read){
  using(FileDialog d=read?(FileDialog)new OpenFileDialog():new SaveFileDialog()){
   d.Filter=UI.T("GBA 电池存档|*.sav","GBA save|*.sav");
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   if(read && MessageBox.Show(this,UI.T("导入将替换内存中的电池存档并复位。继续吗？","Import and reset?"),UI.T("导入","Import"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   if(!read&&File.Exists(d.FileName)&&new FileInfo(d.FileName).Length==EmeraldRtcSize){
    MessageBox.Show(this,UI.T("此文件包含 mGBA 时钟数据。请另存为新的 128 KiB 存档。","Choose a new file to preserve RTC data."));return;
   }
   byte[] bytes=read?File.ReadAllBytes(d.FileName):new byte[EmeraldFlashSize];
   if(!EmeraldSaveSize(bytes.Length)||battery(bytes,EmeraldFlashSize,read?1:0)==0){status.Text=UI.T("需要已初始化的 128 KiB 绿宝石存档。","Expected a 128 KiB Emerald save.");return;}
   if(read){reboot();confirmedZero=false;ClearHistory();paused=false;RefreshButtons();}
   else Atomic(d.FileName,bytes);
   status.Text=read?(bytes.Length==EmeraldRtcSize?UI.T("已导入游戏进度，时钟数据保留在原文件。","Imported. RTC retained in source file."):UI.T("已导入并复位。","Imported")):UI.T("已导出游戏内存档。","Exported");
  }
 }
 void Original(){
  string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"mGBA-0.10.5-win32","mGBA.exe");
  if(!File.Exists(exe)){
   using(var d=new OpenFileDialog(){Filter="mGBA|mGBA.exe"}){
    if(d.ShowDialog(this)!=DialogResult.OK)return;exe=d.FileName;
   }
  }
  if(loaded){paused=true;RefreshButtons();}
  try{Process.Start(new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)});}
  catch(Exception ex){status.Text=ex.Message;}
 }
 void MenuAction(ToolStripMenuItem parent,string name,Action fn,bool game){
  var item=new ToolStripMenuItem(name);parent.DropDownItems.Add(item);
  parent.DropDownOpening+=(o,e)=>item.Enabled=!busy&&(!game||loaded);
  item.Click+=(o,e)=>{
   if(busy||(game&&!loaded))return;
   timer.Stop();
   try{fn();}catch(Exception ex){status.Text=ex.Message;}
   finally{ActiveControl=null;if(loaded)timer.Start();}
  };
 }
 void InitMenu(){

  ClientSize=new Size(760,686);
  bar.Font=Font;bar.BackColor=Color.White;
  var file=new ToolStripMenuItem(UI.T("文件","File"));var em=new ToolStripMenuItem(UI.T("模拟","Emulation"));
  var av=new ToolStripMenuItem(UI.T("画面","Video"));var tools=new ToolStripMenuItem(UI.T("工具","Tools"));
  var home=new ToolStripMenuItem(UI.T("游戏列表","Game list"));
  home.Click+=(o,e)=>{if(Home!=null)Home.Return();};
  bar.Items.Add(home);
  var rng=new ToolStripMenuItem(UI.T("乱数","RNG"));
  MenuAction(rng,UI.T("TID/SID 乱数","TID/SID"),ShowCalc,true);
  MenuAction(rng,UI.T("收起工具，继续游戏","Hide tools"),GameOnly,true);
  bar.Items.Add(rng);
  bar.Items.AddRange(new ToolStripItem[]{file,em,av,tools});Controls.Add(bar);MainMenuStrip=bar;
  var autoMenu=new ToolStripMenuItem(UI.T("脚本与自动化","Automation"));
  var calcMenu=new ToolStripMenuItem("PokéFinder");
  autoMenu.Click+=(o,e)=>ShowTools();calcMenu.Click+=(o,e)=>ShowCalc();
  bar.Items.Add(calcMenu);bar.Items.Add(autoMenu);
  MenuAction(tools,UI.T("打开 Lua 脚本窗口","Lua scripts"),OpenEditor,false);
  MenuAction(tools,UI.T("重载绿宝石 ID 参数","Reload ID settings"),ReloadTiming,false);
  tools.DropDownItems.Add(linked);
  linked.CheckedChanged+=(o,e)=>{if(linked.Checked)DockVisible();};
  MenuAction(tools,UI.T("排列三个窗口","Arrange windows"),ArrangeModules,false);
  MenuAction(file,UI.T("打开 ROM…","Open ROM…"),()=>{if(!loaded)LoadRom();else NewWindow();},false);
  MenuAction(file,UI.T("新建独立窗口","New instance"),NewWindow,false);
  MenuAction(file,UI.T("导入电池存档…","Import save…"),()=>SaveFile(true),true);
  MenuAction(file,UI.T("导出电池存档…","Export save…"),()=>SaveFile(false),true);
  MenuAction(file,UI.T("即时存档    F5","Save state    F5"),()=>State(false),true);
  MenuAction(file,UI.T("即时读档    F8","Load state    F8"),()=>State(true),true);
  MenuAction(em,UI.T("暂停    P","Pause    P"),()=>{paused=!paused;RefreshButtons();},true);
  MenuAction(em,UI.T("前进一帧    Ctrl+N","Next frame    Ctrl+N"),Next,true);
  MenuAction(em,UI.T("复位    Ctrl+R","Reset    Ctrl+R"),ResetGame,true);
  MenuAction(em,UI.T("切换加速    Shift+Tab","Fast forward    Shift+Tab"),()=>turbo=!turbo,true);
  foreach(int n in new int[]{2,4,8,16,32}){
   int speed=n;MenuAction(em,UI.T("加速倍率    ","Speed    ")+n+"×",()=>{multiplier=speed;status.Text=UI.T("Tab 加速倍率 ","Tab speed ")+speed+"×";},false);
  }
  MenuAction(em,UI.T("开启 / 关闭倒带记录","Toggle rewind"),()=>{record=!record;ClearHistory();status.Text=record?UI.T("已开启最近 120 帧记录。","Rewind on"):UI.T("已关闭倒带。","Rewind off");},true);
  MenuAction(em,UI.T("后退一帧    Ctrl+B","Previous frame    Ctrl+B"),Back,true);
  MenuAction(em,UI.T("模拟时钟…","RTC…"),ClockDialog,true);
  ZoomMenu(av);
  MenuAction(av,UI.T("保存截图…","Screenshot…"),()=>{using(var d=new SaveFileDialog(){Filter="PNG|*.png"})if(d.ShowDialog(this)==DialogResult.OK)image.Save(d.FileName,System.Drawing.Imaging.ImageFormat.Png);},true);
  MenuAction(tools,UI.T("项目来源与许可","Credits"),()=>Library.ShowCredits(this),false);
  MenuAction(tools,UI.T("按键设置…","Keyboard…"),EditKeys,false);
  MenuAction(tools,UI.T("打开即时档目录","State folder"),()=>{Directory.CreateDirectory(slotDir);Process.Start("explorer.exe",slotDir);},true);
  MenuAction(tools,UI.T("启动完整 mGBA（独立窗口）","Open mGBA"),Original,false);
  FormClosed+=(o,e)=>{timer.Stop();menu.Dispose();};
 }
 void NewWindow(){
  string home=AppDomain.CurrentDomain.GetData("PokeRNGPilot.Home") as string;
  string exe=String.IsNullOrEmpty(home)?Application.ExecutablePath:Path.Combine(home,"dist","PokeRNGPilot.exe");
  if(!File.Exists(exe)){MessageBox.Show(this,exe,Program.Title);return;}
  Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
 }
}
