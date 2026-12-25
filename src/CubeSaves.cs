using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;

public sealed partial class Library {
 // Dolphin GCMemcardUtils and GCMemcard. Normalize every container to GCI.
 const int Block=8192;
 static int Word(byte[] b,int p){return b[p]*256+b[p+1];}
 static void PutWord(byte[] b,int p,int v){b[p]=(byte)(v>>8);b[p+1]=(byte)v;}
 static bool CardSum(byte[] b,int start,int end,int pos,bool write){
  int sum=0,inv=0;
  for(int i=start;i<end;i+=2){
   int v=Word(b,i);sum=(sum+v)&65535;inv=(inv+65535-v)&65535;
  }
  if(sum==65535)sum=0;
  if(inv==65535)inv=0;
  if(write){PutWord(b,pos,sum);PutWord(b,pos+2,inv);}
  return Word(b,pos)==sum&&Word(b,pos+2)==inv;
 }
 static InvalidDataException BadCard(){
  return new InvalidDataException(UI.T("记忆卡格式或校验错误","Invalid memory card format or checksum"));
 }
 static int CardCopy(byte[] b,bool bat){
  int best=-1,version=-32769;
  for(int p=(bat?3:1)*Block,n=0;n<2;n++,p+=Block){
   bool valid=bat?CardSum(b,p+4,p+Block,p,false):CardSum(b,p,p+Block-4,p+Block-4,false);
   int v=(short)Word(b,p+(bat?4:Block-6));
   if(valid&&v>version){best=p;version=v;}
  }
  if(best<0)throw BadCard();
  return best;
 }
 static bool IsCubeEntry(byte[] b,int at){
  string id=Encoding.ASCII.GetString(b,at,6);
  return (id.StartsWith("GC6")||id.StartsWith("GXX"))&&"JEP".Contains(id[3])&&id.EndsWith("01");
 }
 static List<byte[]> ReadImage(byte[] b){
  int blocks=b.Length/Block;
  if(b.Length%Block!=0||blocks<64||blocks>2048||(blocks&(blocks-1))!=0||
     Word(b,34)*16!=blocks||!CardSum(b,0,508,508,false))throw BadCard();
  int dir=CardCopy(b,false),bat=CardCopy(b,true);
  var used=new bool[blocks];
  var saves=new List<byte[]>();
  for(int i=0;i<127;i++){
   int at=dir+i*64;
   if(b[at]==255)continue;
   int count=Word(b,at+56),next=Word(b,at+54);
   if(count==0||count>blocks-5)throw BadCard();
   byte[] save=IsCubeEntry(b,at)?new byte[64+count*Block]:null;
   if(save!=null)Array.Copy(b,at,save,0,64);
   for(int j=0;j<count;j++){
    if(next<5||next>=blocks||used[next])throw BadCard();
    used[next]=true;
    if(save!=null)Array.Copy(b,next*Block,save,64+j*Block,Block);
    next=Word(b,bat+next*2);
   }
   if(next!=65535)throw BadCard();
   if(save!=null)saves.Add(save);
  }
  return saves;
 }
 static byte[] NewImage(byte[] gci){
  int count=Word(gci,56),blocks=64;
  while(blocks<count+5)blocks*=2;
  if(blocks>2048||count==0||gci.Length!=64+count*Block)throw BadCard();
  var b=Enumerable.Repeat((byte)255,blocks*Block).ToArray();
  Array.Copy(Guid.NewGuid().ToByteArray(),b,12);
  Array.Clear(b,12,22);
  long ticks=(long)((DateTime.UtcNow-new DateTime(2000,1,1)).TotalSeconds*40500000);
  for(int i=19;i>=12;i--){b[i]=(byte)ticks;ticks>>=8;}
  PutWord(b,34,blocks/16);PutWord(b,36,gci[3]=='J'?1:0);
  CardSum(b,0,508,508,true);
  Array.Copy(gci,0,b,Block,64);PutWord(b,Block+54,5);
  PutWord(b,2*Block-6,0);
  CardSum(b,Block,2*Block-4,2*Block-4,true);
  Array.Copy(b,Block,b,2*Block,Block);
  int bat=3*Block;
  Array.Clear(b,bat,Block);
  PutWord(b,bat+6,blocks-5-count);PutWord(b,bat+8,4+count);
  for(int i=5;i<5+count;i++)PutWord(b,bat+i*2,i==4+count?65535:i+1);
  CardSum(b,bat+4,bat+Block,bat,true);
  Array.Copy(b,bat,b,4*Block,Block);
  Array.Copy(gci,64,b,5*Block,count*Block);
  return b;
 }
 static void SwapDatel(byte[] b,int start){
  foreach(int i in new[]{6,44,46,48,50,52,54,56,58,60,62}){
   int p=start+i;byte t=b[p];b[p]=b[p+1];b[p+1]=t;
  }
 }
 static List<byte[]> DecodeCube(byte[] b){
  if(b.Length<64)throw BadCard();
  int header=b.Length%Block;
  if(header==0)return ReadImage(b);
  if(header!=64&&header!=192&&header!=336)throw BadCard();
  if(header==192&&Encoding.ASCII.GetString(b,0,12)!="DATELGC_SAVE"||
     header==336&&Encoding.ASCII.GetString(b,0,6)!="GCSAVE")throw BadCard();
  var gci=b.Skip(header-64).ToArray();
  if(header==192)SwapDatel(gci,0);
  if(header==336)PutWord(gci,56,b.Length/Block);
  if(!IsCubeEntry(gci,0)||Word(gci,56)!=b.Length/Block)throw BadCard();
  return new List<byte[]>{gci};
 }
 static byte[] EncodeCube(byte[] gci,string ext){
  if(ext==".raw"||ext==".gcp")return NewImage(gci);
  if(ext==".gci")return gci;
  if(ext!=".sav"&&ext!=".gcs")throw BadCard();
  int start=ext==".sav"?128:272;
  var result=new byte[start+gci.Length];
  Encoding.ASCII.GetBytes(ext==".sav"?"DATELGC_SAVE":"GCSAVE").CopyTo(result,0);
  gci.CopyTo(result,start);
  if(ext==".sav")SwapDatel(result,start);else PutWord(result,start+56,1);
  return result;
 }
 static bool CubeSav(string file){
  using(var stream=File.OpenRead(file)){
   var head=new byte[12];
   return stream.Read(head,0,12)==12&&(Encoding.ASCII.GetString(head)=="DATELGC_SAVE"||
    Encoding.ASCII.GetString(head,0,6)=="GCSAVE"||IsCubeEntry(head,0));
  }
 }
 static byte[] SelectCubeSave(Form owner,string file){
  if(new FileInfo(file).Length>2048*Block)throw BadCard();
  var saves=DecodeCube(File.ReadAllBytes(file));
  if(saves.Count==0)throw new InvalidDataException(UI.T("未找到支持的 NGC 存档","No supported NGC saves found"));
  if(saves.Count==1)return saves[0];
  using(var dlg=new Form{Text=Path.GetFileName(file),Font=owner.Font,StartPosition=FormStartPosition.CenterParent,
   ClientSize=new System.Drawing.Size(430,246),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   var list=new ListBox();list.SetBounds(16,16,398,170);
   foreach(var bytes in saves){
    string code=Encoding.ASCII.GetString(bytes,0,4);
    list.Items.Add(GameName(code.Substring(0,3))+"    "+code+"    "+Encoding.ASCII.GetString(bytes,8,32).Split((char)0)[0]);
   }
   list.SelectedIndex=0;
   var ok=new Button{Text=UI.T("选择","Select"),DialogResult=DialogResult.OK};
   var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel};
   ok.SetBounds(300,194,114,36);cancel.SetBounds(176,194,114,36);
   dlg.Controls.AddRange(new Control[]{list,ok,cancel});dlg.AcceptButton=ok;dlg.CancelButton=cancel;
   return dlg.ShowDialog(owner)==DialogResult.OK?saves[list.SelectedIndex]:null;
  }
 }
 const string CubeFilter="NGC (GCI, RAW, GCP, GCS, Datel SAV)|*.gci;*.gcs;*.sav;*.raw;*.gcp";
 static void ExportCube(Form owner,string file){
  if(file==null){
   using(var open=new OpenFileDialog{Filter=CubeFilter,CheckFileExists=true}){
    if(open.ShowDialog(owner)!=DialogResult.OK)return;
    file=open.FileName;
   }
  }
  byte[] gci=SelectCubeSave(owner,file);
  if(gci==null)return;
  using(var picker=new SaveFileDialog{FileName=Path.GetFileNameWithoutExtension(file),Filter="GCI|*.gci|GCS|*.gcs|Datel SAV|*.sav|RAW|*.raw|GCP|*.gcp",OverwritePrompt=true}){
   if(picker.ShowDialog(owner)!=DialogResult.OK)return;
   string dest=picker.FileName;
   if(String.Equals(dest,file,StringComparison.OrdinalIgnoreCase))throw BadCard();
   string ext=Path.GetExtension(dest).ToLowerInvariant();
   if(File.Exists(dest)&&(ext==".raw"||ext==".gcp"))
    throw new IOException(UI.T("请使用新文件名，避免覆盖整张记忆卡。","Choose a new filename to avoid replacing an entire card."));
   var data=EncodeCube(gci,ext);
   string temp=dest+"."+Guid.NewGuid()+".tmp";
   try{
    File.WriteAllBytes(temp,data);
    if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
 }
}
