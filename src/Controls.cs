using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

public partial class Pilot {
 [DllImport("pilot_desktop.dll")] static extern int snapshotSize();
 [DllImport("pilot_desktop.dll")] static extern int snapshot([In,Out] byte[] bytes,int size,int restore);
 static string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot");
 string slotDir;
 int slot=1;
 Button slotButton,saveButton,loadButton,config;

 static readonly string[] actions={"A","B","Select","Start","右","左","上","下","R","L","加速"};
 static readonly Keys[] defaults={Keys.Z,Keys.X,Keys.Back,Keys.Enter,Keys.Right,Keys.Left,Keys.Up,Keys.Down,Keys.S,Keys.A,Keys.Space};
 Keys[] keys=(Keys[])defaults.Clone();
 string keyFile=Path.Combine(root,"keys.txt");
 bool Editing {get{return t.ContainsFocus||s.ContainsFocus;}}
 static void Atomic(string path,byte[] data){
  Directory.CreateDirectory(Path.GetDirectoryName(path));
  string tmp=path+"."+Guid.NewGuid()+".tmp";
  try{
   File.WriteAllBytes(tmp,data);
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 void State(bool load){
  if(!loaded||busy)return;
  try{
   string path=Path.Combine(slotDir,slot+".prp");
   int n=snapshotSize();
   using(var sha=SHA256.Create()){
    if(load){
     if(!File.Exists(path)){status.Text="槽 "+slot+" 没有即时档。";return;}
     if(new FileInfo(path).Length!=n+32)throw new InvalidDataException();
     byte[] file=File.ReadAllBytes(path),hash=sha.ComputeHash(file,32,n);
     for(int i=0;i<32;i++)if(hash[i]!=file[i])throw new InvalidDataException();
     byte[] b=new byte[n];Buffer.BlockCopy(file,32,b,0,n);
     if(snapshot(b,n,1)==0)throw new InvalidDataException();
     confirmedZero=false;ClearHistory();paused=true;RefreshButtons();
     status.Text="已读取槽 "+slot+"，按 P 继续。";
    }else{
     byte[] b=new byte[n],file=new byte[n+32];
     if(snapshot(b,n,0)==0)throw new InvalidDataException();
     Buffer.BlockCopy(sha.ComputeHash(b),0,file,0,32);
     Buffer.BlockCopy(b,0,file,32,n);Atomic(path,file);
     status.Text="即时档已保存到槽 "+slot+"   "+DateTime.Now.ToString("HH:mm:ss");
    }
   }
  }catch(Exception ex){status.Text="即时档操作失败："+ex.Message;}
 }
 void ChooseSlot(){
  while(menu.Items.Count>0)menu.Items[0].Dispose();
  for(int i=1;i<=10;i++){
   int index=i;
   string path=Path.Combine(slotDir,i+".prp");
   menu.Items.Add("槽 "+i+"    "+(File.Exists(path)?File.GetLastWriteTime(path).ToString("MM-dd HH:mm:ss"):"空"),null,
    (o,e)=>{slot=index;slotButton.Text="槽 "+slot+" ▾";ActiveControl=null;});
  }

  menu.Show(slotButton,0,slotButton.Height);
 }
 static bool Allowed(Keys k){
  return (k>=Keys.A&&k<=Keys.Z&&k!=Keys.P)||(k>=Keys.D0&&k<=Keys.D9)||
   (k>=Keys.NumPad0&&k<=Keys.Divide)||(k>=Keys.Left&&k<=Keys.Down)||
   k==Keys.Space||k==Keys.Enter||k==Keys.Back||k==Keys.ShiftKey||k==Keys.ControlKey||
   (k>=Keys.OemSemicolon&&k<=Keys.OemQuestion)||k==Keys.OemOpenBrackets||k==Keys.OemCloseBrackets;
 }
 class BindForm:Form {
  public Keys[] map;
  Button[] buttons=new Button[11];int pending=-1;
  void Sync(){for(int i=0;i<map.Length;i++)buttons[i].Text=i==pending?"按下新键…":map[i].ToString();}
  protected override bool ProcessCmdKey(ref Message m,Keys data){
   if(pending<0)return base.ProcessCmdKey(ref m,data);
   Keys key=data&Keys.KeyCode;
   if(key==Keys.Escape){pending=-1;Sync();return true;}
   if(!Allowed(key)){buttons[pending].Text="请换一个键";return true;}
   int old=Array.IndexOf(map,key);if(old>=0)map[old]=map[pending];
   map[pending]=key;pending=-1;Sync();return true;
  }
  public BindForm(Keys[] current){
   map=(Keys[])current.Clone();Text="键盘设置";ClientSize=new Size(440,390);
   StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
   Font=new Font("Microsoft YaHei UI",10);
   for(int i=0;i<map.Length;i++){
    int j=i,x=16+210*(i/6),y=16+42*(i%6);
    Label l=new Label(){Text=actions[i]};l.SetBounds(x,y+5,65,26);Controls.Add(l);
    var b=buttons[i]=new Button();b.SetBounds(x+66,y,121,34);Controls.Add(b);
    b.Click+=(o,e)=>{pending=j;Sync();};
   }
   var note=new Label(){Text="点击按键后按新键。重复键自动交换，Esc 取消。\nP 暂停，F5 存档，F8 读档。"};
   note.SetBounds(16,274,416,55);Controls.Add(note);
   var reset=new Button(){Text="恢复默认"};reset.SetBounds(16,338,116,36);Controls.Add(reset);
   reset.Click+=(o,e)=>{pending=-1;map=(Keys[])defaults.Clone();Sync();};
   var ok=new Button(){Text="保存",DialogResult=DialogResult.OK};ok.SetBounds(300,338,120,36);Controls.Add(ok);Sync();
  }
 }
 void EditKeys(){
  timer.Stop();
  try{
   using(var d=new BindForm(keys)){
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    Atomic(keyFile,System.Text.Encoding.UTF8.GetBytes(string.Join(",",d.map)));
    keys=d.map;
   }
  }catch(Exception e){status.Text=e.Message;}
  finally{if(loaded)timer.Start();}
 }
 protected override bool ProcessCmdKey(ref Message m,Keys data){
  Keys k=data&Keys.KeyCode;
  if(Editing){
   if(k==Keys.Enter||k==Keys.Escape){ActiveControl=null;return true;}
   return base.ProcessCmdKey(ref m,data);
  }
  if(Shortcut(data,(m.LParam.ToInt64()&0x40000000)!=0))return true;
  if(loaded && (k==Keys.F5||k==Keys.F8||k==Keys.P)){
   if(!busy && (m.LParam.ToInt64()&0x40000000)==0){
    if(k==Keys.P){paused=!paused;RefreshButtons();}else State(k==Keys.F8);
   }
   return true;
  }
  if((k>=Keys.Left&&k<=Keys.Down)||k==Keys.Enter||k==Keys.Space||Array.IndexOf(keys,k)>=0)return true;
  return base.ProcessCmdKey(ref m,data);
 }
 void ControlsInit(){
  try{
   var map=Array.ConvertAll(File.ReadAllText(keyFile).Split(','),x=>(Keys)Enum.Parse(typeof(Keys),x));
   if(map.Length==11&&Array.TrueForAll(map,Allowed)&&new System.Collections.Generic.HashSet<Keys>(map).Count==11)keys=map;
  }catch(Exception){}
  slotButton=Btn(322,38,78,"槽 1 ▾",ChooseSlot);
  saveButton=Btn(406,38,92,"即时存档",()=>State(false));
  loadButton=Btn(504,38,92,"即时读档",()=>State(true));
  config=Btn(938,38,148,"键盘设置",EditKeys);
 }
}