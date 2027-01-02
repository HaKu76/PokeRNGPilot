using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class CtrStarterForm:Form {
 readonly Process child;
 readonly string session,game;
 readonly CtrStarterScene[] scenes;
 readonly Pilot.ToolGroup group=new Pilot.ToolGroup();
 readonly System.Windows.Forms.Timer followTimer=new System.Windows.Forms.Timer{Interval=180};
 readonly CheckBox follow=new CheckBox{Text=UI.T("自动吸附","Snap to game"),Checked=true,AutoSize=true};
 readonly GroupBox info=new GroupBox{Text=UI.T("乱数信息","RNG Info")};
 readonly GroupBox filters=new GroupBox{Text=UI.T("筛选项","Filters")};
 readonly Label prompt=new Label(),detail=new Label(),seed=new Label(),status=new Label{UseMnemonic=false};
 readonly ComboBox choice=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
 readonly PictureBox guide;
 readonly NumericUpDown first=Number(0,1000000),last=Number(10000,1000000),perfect=Number(0,6),tries=Number(5,50);
 readonly CheckBox shiny=new CheckBox{Text=UI.T("异色","Shiny"),AutoSize=true};
 readonly NumericUpDown[] low=new NumericUpDown[6],high=new NumericUpDown[6];
 readonly Label[] statLabels=new Label[6];
 readonly ListView rows=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,BorderStyle=BorderStyle.FixedSingle};
 readonly Button search=new Button{Text=UI.T("读取并检索","Read and search")};
 readonly Button test=new Button();
 readonly Button drive=new Button();
 readonly Button cancel=new Button{Text=UI.T("停止","Stop")};
 readonly Label attempts=new Label{Text=UI.T("尝试次数","Attempts"),TextAlign=ContentAlignment.MiddleRight};
 readonly string[] stats={"HP",UI.T("攻击","Atk"),UI.T("防御","Def"),UI.T("特攻","SpA"),UI.T("特防","SpD"),UI.T("速度","Spe")};
 CancellationTokenSource running;
 CtrStarterPlan plan;
 bool closing;
 bool? giftShiny;
 int measured=-1;
 const int DisplayLimit=3000;
 static NumericUpDown Number(int value,int max){
  return new NumericUpDown{Maximum=max,Value=value,TextAlign=HorizontalAlignment.Right};
 }
 static void Field(Control parent,string text,Control c,int x,int y,int w){
  c.AccessibleName=text;c.SetBounds(x,y+21,w,25);
  parent.Controls.Add(new Label{Text=text,Location=new Point(x,y),Size=new Size(w,20)});
  parent.Controls.Add(c);
 }
 internal CtrStarterForm(Process child,string session,string game,Icon icon){
  this.child=child;this.session=session;this.game=game;
  scenes=CtrStarterScene.List(game);
  if(scenes.Length==0)throw new ArgumentException("game");
  Text=Library.GameName(game)+"   /   "+UI.T("定点乱数","Static encounters");
  Icon=icon;Font=SystemFonts.MessageBoxFont;BackColor=Color.White;
  StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(730,620);MinimumSize=SizeFromClientSize(new Size(634,548));
  Controls.AddRange(new Control[]{info,filters,rows,search,test,drive,attempts,tries,cancel,status});
  guide=Pilot.StepPicture(info,()=>choice.Text);
  guide.SetBounds(12,22,137,164);
  choice.Items.AddRange(scenes.Select(s=>s.Name).ToArray());UI.FitList(choice);
  choice.SetBounds(163,24,148,28);
  info.Controls.AddRange(new Control[]{choice,follow,prompt,detail,seed});
  Field(info,UI.T("初始帧","Initial Advances"),first,163,119,122);
  Field(info,UI.T("最大帧数","Max Advances"),last,295,119,122);
  detail.ForeColor=UI.Highlight;
  Field(filters,UI.T("至少 31 个数","Minimum 31s"),perfect,12,22,111);
  shiny.Location=new Point(139,44);filters.Controls.Add(shiny);
  for(int i=0;i<6;i++){
   statLabels[i]=new Label{Text=stats[i]};filters.Controls.Add(statLabels[i]);
   low[i]=Number(0,31);low[i].AccessibleName=stats[i]+UI.T(" 最小值"," minimum");filters.Controls.Add(low[i]);
   high[i]=Number(31,31);high[i].AccessibleName=stats[i]+UI.T(" 最大值"," maximum");
   filters.Controls.Add(high[i]);
  }
  tries.Minimum=1;tries.AccessibleName=attempts.Text;
  foreach(string h in new[]{UI.T("帧数","Advances"),"EC","PID",UI.T("异色","Shiny")}.Concat(stats))rows.Columns.Add(h);
  ResultOrder.Enable(rows,4,2,1);
  UI.PrimaryButton(drive);
  choice.SelectedIndexChanged+=(s,e)=>SelectScene();
  rows.SelectedIndexChanged+=(s,e)=>UpdateActions();
  search.Click+=(s,e)=>Execute(search);
  drive.Click+=(s,e)=>Execute(drive);
  test.Click+=(s,e)=>Execute(test);
  cancel.Click+=(s,e)=>{if(running!=null)running.Cancel();};
  choice.SelectedIndex=0;
  followTimer.Tick+=(s,e)=>{
   if(child.HasExited){followTimer.Stop();Close();return;}
   child.Refresh();group.Update(child.MainWindowHandle,this,null,follow.Checked);
  };
  Shown+=(s,e)=>followTimer.Start();
  FormClosing+=(s,e)=>{
   if(running!=null){closing=true;e.Cancel=true;running.Cancel();}
  };
  SizeChanged+=(s,e)=>Arrange();Arrange();
 }
 protected override void Dispose(bool disposing){
  if(disposing){
   if(plan!=null)plan.Dispose();
   followTimer.Dispose();
   if(guide!=null&&guide.Image!=null){guide.Image.Dispose();guide.Image=null;}
  }
  base.Dispose(disposing);
 }
 void Arrange(){
  int w=ClientSize.Width,h=ClientSize.Height;
  info.SetBounds(10,6,w-20,199);
  follow.Location=new Point(info.Width-follow.PreferredSize.Width-14,28);
  prompt.SetBounds(163,57,info.Width-174,40);
  detail.SetBounds(163,97,info.Width-174,22);
  seed.SetBounds(163,168,info.Width-174,22);
  filters.SetBounds(10,212,w-20,109);
  for(int i=0;i<6;i++){
   int dx=(filters.Width-151)/6,x=139+i*dx;
   statLabels[i].SetBounds(x,18,dx-5,20);
   low[i].SetBounds(x,40,dx-7,26);high[i].SetBounds(x,73,dx-7,26);
  }
  shiny.Location=new Point(13,75);
  rows.SetBounds(10,332,w-20,h-428);
  int extra=Math.Max(0,rows.Width-596);
  for(int i=0;i<10;i++)rows.Columns[i].Width=(i==0?84:i<3?88:i==3?70:40)+extra/10;
  int y=h-85;
  search.SetBounds(10,y,128,33);test.SetBounds(144,y,128,33);
  cancel.SetBounds(w-84,y,74,33);drive.SetBounds(w-205,y,115,33);
  attempts.SetBounds(w-344,y,72,33);tries.SetBounds(w-266,y+5,54,26);
  status.SetBounds(11,y+41,w-22,42);
 }
 void SelectScene(){
  var scene=scenes[choice.SelectedIndex];
  var old=guide.Image;guide.Image=GuideImages.Load(scene.Guide);if(old!=null)old.Dispose();
  test.Text=scene.Trade?UI.T("交换并回退","Test trade"):scene.Wild?UI.T("遇敌并回退","Test encounter"):UI.T("试领并回退","Test and restore");
  drive.Text=scene.Trade?UI.T("自动交换","Auto trade"):scene.Wild?UI.T("自动遇敌","Auto encounter"):UI.T("自动领取","Auto receive");
  // Preserve the filter when switching between locked and unlocked encounters.
  shiny.Enabled=!scene.Locked;
  if(scene.Locked){
   if(!giftShiny.HasValue)giftShiny=shiny.Checked;
   shiny.Checked=false;
  }else if(giftShiny.HasValue){
   shiny.Checked=giftShiny.Value;giftShiny=null;
  }
  // A Moon starter was generated at 78. Blink state can change this again,
  // so do not prune the initial search based on observed offsets.
  first.Value=0;
  prompt.Text=scene.Prompt;
  if(plan!=null)plan.Dispose();
  plan=null;measured=-1;rows.Items.Clear();Detail();UpdateActions();
  status.Text=scene.Locked?scene.Name+UI.T("不会是异色。"," cannot be Shiny. ")+
   (scene.Magearna||scene.CellGift||scene.DexioGift?UI.T("试领会回退，命中会暂停。","Tests restore the state. Hits pause."):
    scene.Cosplay?UI.T("命中后暂停，请继续领取。","Resume after a hit to finish receiving the gift."):
    scene.Lucario?UI.T("个体值固定为 6/25/16/25/19/31。","IVs are fixed at 6/25/16/25/19/31."):
    scene.Trade?UI.T("交换前请核对队伍第 2 位。","Check Slot 2 before trading."):
    scene.Wurmple?UI.T("命中后暂停在战斗中。","Hits pause in battle."):
    UI.T("命中后暂停在战斗中，请自行捕捉。","Hits pause in battle. Catch manually.")):
   UI.T("启用 Azahar RPC，在等待画面读取。检索后游戏暂停，帧数从暂停处起算。",
   "Enable Azahar RPC and read at the pictured prompt. Advances start at the pause.");
 }
 void Detail(){
  var scene=scenes[choice.SelectedIndex];
  seed.Text=plan==null?"":plan.Seed.HasValue?"Seed  "+plan.Seed.Value.ToString("X8")+"     "+
   UI.T("当前帧数  ","Current advances  ")+plan.SeedFrame:
   UI.T("未匹配初始 Seed，使用当前状态。","Initial Seed unmatched. Using live state.")+(scene.Six?"  MT":"  SFMT");
  detail.Text=UI.T("偏移值  ","Offset  ")+(measured<0?scene.Offsets:measured.ToString())+
   (scene.Trade?"     "+UI.T("对方 ","Partner ")+"TID "+(scene.TradeOwner&65535)+"   SID "+(scene.TradeOwner>>16):
    plan==null?"":"     TID "+(plan.ResultOwner&65535)+"   SID "+(plan.ResultOwner>>16));
 }
 void UpdateActions(){
  bool idle=running==null;
  search.Enabled=choice.Enabled=first.Enabled=last.Enabled=filters.Enabled=tries.Enabled=idle;
  test.Enabled=idle&&plan!=null;drive.Enabled=test.Enabled&&rows.SelectedItems.Count==1;
  rows.Enabled=idle;cancel.Enabled=!idle;
 }
 void ShowRows(CtrStarterResult[] results){
  rows.BeginUpdate();
  try{
   ResultOrder.Reset(rows);rows.Items.Clear();
   var items=results.Take(DisplayLimit).Select((r,i)=>new ListViewItem(new[]{
    r.Frame.ToString(),r.EC.ToString("X8"),r.PID.ToString("X8"),r.Shiny<16?UI.T("是","Yes"):"—"
   }.Concat(r.IV.Split('/')).ToArray()){Tag=r,BackColor=i%2==0?Color.White:Color.FromArgb(246,248,252)}).ToArray();
   rows.Items.AddRange(items);
   if(items.Length>0){
    var pick=items.FirstOrDefault(v=>((CtrStarterResult)v.Tag).Frame==(measured>=0?measured:plan.Offsets[0]))??items[0];
    pick.Selected=true;pick.Focused=true;pick.EnsureVisible();
   }
  }finally{rows.EndUpdate();}
 }
 void Report(string text){
  BeginInvoke(new Action(()=>{if(running!=null)status.Text=text;}));
 }
 async void Execute(Button action){
  if(running!=null)return;
  var scene=scenes[choice.SelectedIndex];
  var target=action==drive?(CtrStarterResult)rows.SelectedItems[0].Tag:null;
  int from=(int)first.Value,to=(int)last.Value,count=(int)tries.Value,min=(int)perfect.Value;
  int[] lo=low.Select(v=>(int)v.Value).ToArray(),hi=high.Select(v=>(int)v.Value).ToArray();
  bool onlyShiny=!scene.Locked&&shiny.Checked;
  if(action==search&&(from>to||lo.Where((v,i)=>v>hi[i]).Any())){
   status.Text=UI.T("请检查帧数和个体值范围。","Check the advances and IV ranges.");return;
  }
  running=new CancellationTokenSource();var token=running.Token;
  UpdateActions();status.Text=UI.T("正在检查等待画面…","Checking the waiting screen…");
  try{
   using(var rpc=new CtrAutomationRpc(child,session,game)){
    if(action==search){
     var origin=plan;
     string baseUser=Pilot.AzaharUser(Path.GetDirectoryName(child.MainModule.FileName));
     var results=await Task.Run(()=>{
      if(origin!=null){
       try{origin.Verify(rpc);}catch(InvalidOperationException){origin.Dispose();origin=null;}
      }
      if(origin==null)origin=CtrStarterPlan.Capture(scene,rpc,baseUser);
      try{return origin.Search(from,to,min,lo,hi,onlyShiny,token).Take(DisplayLimit+1).ToArray();}
      catch{if(origin!=plan)origin.Dispose();throw;}
     });
     if(plan!=origin)measured=-1;
     plan=origin;Detail();ShowRows(results);
     status.Text=(results.Length>DisplayLimit?UI.T("只显示前 3000 条，请缩小范围。","First 3,000 shown. Narrow the range."):
      UI.T("结果  ","Results  ")+results.Length)+"    "+
      (scene.Trade?UI.T("已暂停。测试后会回退，命中后暂停在交换中。","Paused. Tests restore the state. Hits pause during the trade."):
       scene.NavTutorial?UI.T("已暂停。测试后会回退，命中后请继续对话并潜行靠近。","Paused. Tests restore the state. After a hit, finish the dialogue and sneak up."):
       scene.Wurmple?UI.T("已暂停。测试后会回退，命中后暂停在战斗中。","Paused. Tests restore the state. Hits pause in battle."):
       scene.Wild?UI.T("已暂停。测试后会回退，命中后暂停在战斗中，请自行捕捉。","Paused. Tests restore the state. Hits pause in battle. Catch manually."):
       UI.T("已暂停。试领会回退，命中会暂停。","Paused. Tests restore the state. Hits pause.")+
       (scene.Six?"":UI.T("自动跳过昵称。"," Nickname is skipped.")));
    }else{
     string user=Pilot.AzaharUser(Path.GetDirectoryName(child.MainModule.FileName));
     var driver=new CtrStarterDriver(plan,rpc,user,token,Report);
     int tested=measured;
     bool hit=await Task.Run(()=>driver.Run(target,target==null?1:count,tested));
     string message=driver.Received==null?"":driver.Actual+"   "+driver.Received.Summary;
     if(hit){
      plan.Dispose();plan=null;status.Text=(scene.NavTutorial?UI.T("已命中并暂停，请潜行靠近。  ","Hit and paused. Sneak up.  "):scene.Wild&&!scene.Wurmple?UI.T("已命中并暂停，请自行捕捉。  ","Hit and paused. Catch manually.  "):UI.T("已命中并暂停  ","Hit and paused  "))+message;
      Library.NotifyHit(this,Library.GameName(game));
     }else{
      if(target==null){
       measured=driver.Actual;Detail();
       rows.SelectedItems.Clear();
       foreach(ListViewItem row in rows.Items)if(((CtrStarterResult)row.Tag).Frame==measured){
        row.Selected=true;row.EnsureVisible();break;
       }
      }
      status.Text=(target!=null?UI.T("未命中，已回退  ","Missed and restored  "):
       scene.Trade?UI.T("交换后已回退  ","Trade restored  "):scene.Wild?UI.T("遇敌后已回退  ","Encounter restored  "):UI.T("试领后已回退  ","Test restored  "))+message;
     }
    }
   }
  }catch(OperationCanceledException){status.Text=UI.T("已停止。","Stopped.");}
  catch(Exception e){if(plan!=null)plan.Dispose();plan=null;measured=-1;Detail();status.Text=e.Message;}
  finally{running.Dispose();running=null;UpdateActions();if(closing)Close();}
 }
}
