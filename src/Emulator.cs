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
  if(used==0){status.Text="请先在模拟菜单开启倒带记录，再运行游戏。";return;}
  head=(head+history.Length-1)%history.Length;used--;
  paused=true;RefreshButtons();
  if(snapshot(history[head],history[head].Length,1)==0)status.Text="无法回退。";
 }
 void Next(){paused=true;advance=true;RefreshButtons();}
 bool Shortcut(Keys data,bool repeat){
  if(!loaded||busy)return false;
  if(data==(Keys.Control|Keys.P)){if(!repeat){paused=!paused;RefreshButtons();}return true;}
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
  if(MessageBox.Show(this,"复位会丢失未保存的进度。继续吗？","复位",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
  reboot();confirmedZero=false;ClearHistory();paused=false;RefreshButtons();
 }
 void ClockDialog(){
  using(var d=new Form()){
   d.Text="模拟时钟 · RTC";d.StartPosition=FormStartPosition.CenterParent;
   d.FormBorderStyle=FormBorderStyle.FixedDialog;d.ClientSize=new Size(410,228);d.Font=Font;
   var mode=new ComboBox(){DropDownStyle=ComboBoxStyle.DropDownList};
   mode.Items.AddRange(new object[]{"跟随系统时间","固定时间","从指定时间按模拟帧推进","与系统保持时间差"});
   mode.SetBounds(20,20,370,30);d.Controls.Add(mode);
   var date=new DateTimePicker(){Format=DateTimePickerFormat.Custom,CustomFormat="yyyy-MM-dd HH:mm:ss",Value=clockIndex==0?DateTime.Now:selected};
   date.SetBounds(20,65,370,32);d.Controls.Add(date);
   mode.SelectedIndexChanged+=(o,e)=>date.Enabled=mode.SelectedIndex!=0;
   mode.SelectedIndex=clockIndex;
   var note=new Label(){Text="仅调整模拟器 RTC，不会修改电脑时钟。游戏可能在复位后才重新读取时间。"};
   note.SetBounds(20,110,370,55);d.Controls.Add(note);
   var ok=new Button(){Text="应用",DialogResult=DialogResult.OK};ok.SetBounds(267,176,123,36);d.Controls.Add(ok);
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   clockIndex=mode.SelectedIndex;selected=date.Value;
   long ms=(long)(selected.ToUniversalTime()-epoch).TotalMilliseconds;
   if(clockIndex==2)ms-=(long)frameNumber()*280896000L/16777216L;
   if(clockIndex==3)ms-=(long)(DateTime.UtcNow-epoch).TotalMilliseconds;
   clockMode(clockIndex,clockIndex==0?0:ms);
   status.Text="时钟已设置 · "+mode.Text;
  }
 }
 void SaveFile(bool read){
  using(FileDialog d=read?(FileDialog)new OpenFileDialog():new SaveFileDialog()){
   d.Filter="GBA 电池存档|*.sav";
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   if(read && MessageBox.Show(this,"导入将替换内存中的电池存档并复位。继续吗？","导入",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   if(!read&&File.Exists(d.FileName)&&new FileInfo(d.FileName).Length==EmeraldRtcSize){
    MessageBox.Show(this,"此文件包含 mGBA 时钟数据。请另存为新的 128 KiB 存档。");return;
   }
   byte[] bytes=read?File.ReadAllBytes(d.FileName):new byte[EmeraldFlashSize];
   if(!EmeraldSaveSize(bytes.Length)||battery(bytes,EmeraldFlashSize,read?1:0)==0){status.Text="需要已初始化的 128 KiB 绿宝石存档。";return;}
   if(read){reboot();confirmedZero=false;ClearHistory();paused=false;RefreshButtons();}
   else Atomic(d.FileName,bytes);
   status.Text=read?(bytes.Length==EmeraldRtcSize?"已导入游戏进度，时钟数据保留在原文件。":"已导入并复位。"):"已导出游戏内存档。";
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
  var file=new ToolStripMenuItem("文件");var em=new ToolStripMenuItem("模拟");
  var av=new ToolStripMenuItem("画面");var tools=new ToolStripMenuItem("工具");
  var home=new ToolStripMenuItem("游戏库");
  home.Click+=(o,e)=>{if(Home!=null)Home.Return();};
  bar.Items.Add(home);
  var rng=new ToolStripMenuItem("乱数");
  MenuAction(rng,"表里 ID 乱数",ShowCalc,true);
  MenuAction(rng,"收起工具，继续游戏",GameOnly,true);
  bar.Items.Add(rng);
  bar.Items.AddRange(new ToolStripItem[]{file,em,av,tools});Controls.Add(bar);MainMenuStrip=bar;
  var autoMenu=new ToolStripMenuItem("脚本与自动化");
  var calcMenu=new ToolStripMenuItem("PokéFinder");
  autoMenu.Click+=(o,e)=>ShowTools();calcMenu.Click+=(o,e)=>ShowCalc();
  bar.Items.Add(calcMenu);bar.Items.Add(autoMenu);
  MenuAction(tools,"打开 Lua 脚本窗口",OpenEditor,false);
  MenuAction(tools,"重载绿宝石 ID 参数",ReloadTiming,false);
  tools.DropDownItems.Add(linked);
  linked.CheckedChanged+=(o,e)=>{if(linked.Checked)DockVisible();};
  MenuAction(tools,"排列三个窗口",ArrangeModules,false);
  MenuAction(file,"打开 ROM…",()=>{if(!loaded)LoadRom();else NewWindow();},false);
  MenuAction(file,"新建独立窗口",NewWindow,false);
  MenuAction(file,"导入电池存档…",()=>SaveFile(true),true);
  MenuAction(file,"导出电池存档…",()=>SaveFile(false),true);
  MenuAction(file,"即时存档    F5",()=>State(false),true);
  MenuAction(file,"即时读档    F8",()=>State(true),true);
  MenuAction(em,"暂停 / 继续    Ctrl+P",()=>{paused=!paused;RefreshButtons();},true);
  MenuAction(em,"前进一帧    Ctrl+N",Next,true);
  MenuAction(em,"复位    Ctrl+R",ResetGame,true);
  MenuAction(em,"切换加速    Shift+Tab",()=>turbo=!turbo,true);
  foreach(int n in new int[]{2,4,8,16,32}){
   int speed=n;MenuAction(em,"加速倍率    "+n+"×",()=>{multiplier=speed;status.Text="Tab 加速倍率 "+speed+"×";},false);
  }
  MenuAction(em,"开启 / 关闭倒带记录",()=>{record=!record;ClearHistory();status.Text=record?"已开启最近 120 帧记录。":"已关闭倒带。";},true);
  MenuAction(em,"后退一帧    Ctrl+B",Back,true);
  MenuAction(em,"模拟时钟…",ClockDialog,true);
  ZoomMenu(av);
  MenuAction(av,"保存截图…",()=>{using(var d=new SaveFileDialog(){Filter="PNG|*.png"})if(d.ShowDialog(this)==DialogResult.OK)image.Save(d.FileName,System.Drawing.Imaging.ImageFormat.Png);},true);
  MenuAction(tools,"项目来源与许可",()=>MessageBox.Show(this,File.ReadAllText(Pilot.Resource(@"CREDITS.md")),"PokeRNGPilot"),false);
  MenuAction(tools,"键盘设置…",EditKeys,false);
  MenuAction(tools,"打开即时档目录",()=>{Directory.CreateDirectory(slotDir);Process.Start("explorer.exe",slotDir);},true);
  MenuAction(tools,"启动完整 mGBA（独立窗口）",Original,false);
  FormClosed+=(o,e)=>{timer.Stop();menu.Dispose();};
 }
 void NewWindow(){
  if(Path.GetFileName(Application.ExecutablePath)=="PokeRNGPilot.exe"){Process.Start(Application.ExecutablePath);return;}
  var p=new ProcessStartInfo("powershell.exe","-NoProfile -STA -File Pilot.ps1");
  p.WorkingDirectory=Path.GetFullPath(@"..\..");p.WindowStyle=ProcessWindowStyle.Hidden;
  Process.Start(p);
 }
}
