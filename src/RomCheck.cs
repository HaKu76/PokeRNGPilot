using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed partial class Library {
 internal static Dictionary<string,string> RomDatabase(string path){
  var db=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  var entry=new Regex(@"^\s*rom \( name ""(.+\.gba)"" .*?sha1 ([0-9a-fA-F]{40})\b",RegexOptions.IgnoreCase);
  foreach(string line in File.ReadLines(path)){
   var m=entry.Match(line);
   if(m.Success)db[m.Groups[2].Value]=m.Groups[1].Value;
  }
  if(db.Count==0)throw new InvalidDataException("No-Intro DAT");
  return db;
 }
 internal static string[] CheckRom(string path,Dictionary<string,string> db){
  try{
   using(var file=File.OpenRead(path))
   using(var sha=SHA1.Create()){
    string hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
    string title;
    bool found=db.TryGetValue(hash,out title);
    return new[]{Path.GetFileName(path),found?UI.T("匹配","Match"):UI.T("未匹配","Unknown"),title??"",hash};
   }
  }catch(Exception ex){
   if(!(ex is IOException || ex is UnauthorizedAccessException))throw;
   return new[]{Path.GetFileName(path),UI.T("读取失败","Read error"),ex.Message,""};
  }
 }
 void VerifyRoms(){
  using(var pick=new OpenFileDialog{Multiselect=true,Filter="Game Boy Advance|*.gba",RestoreDirectory=true}){
   string roms=Path.GetFullPath(Pilot.Resource(@"..\roms"));
   if(Directory.Exists(Pilot.Resource("roms")))roms=Pilot.Resource("roms");
   if(Directory.Exists(roms))pick.InitialDirectory=roms;
   if(pick.ShowDialog(this)!=DialogResult.OK)return;
   string[] files=pick.FileNames;
   using(var form=new Form{Text="No-Intro / GBA",Width=940,Height=510,Icon=Icon,StartPosition=FormStartPosition.CenterParent}){
    var list=new ListView{View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,GridLines=true};
    list.Columns.Add(UI.T("文件","File"),220);
    list.Columns.Add(UI.T("校验","Status"),90);
    list.Columns.Add("No-Intro",345);
    list.Columns.Add("SHA-1",330);
    form.Controls.Add(list);
    bool closed=false;
    form.FormClosed+=(s,e)=>closed=true;
    form.Shown+=async (s,e)=>{
     try{
      var db=RomDatabase(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"nointro.dat"));
      int done=0,matched=0;
      foreach(string file in files){
       string[] row=await Task.Run(()=>CheckRom(file,db));
       if(closed)return;
       if(row[3]!="" && row[2]!="")matched++;
       list.Items.Add(new ListViewItem(row));
       form.Text=String.Format(UI.T("GBA 校验  {0}/{1}    匹配 {2}","GBA verification  {0}/{1}    Matches {2}"),++done,files.Length,matched);
      }
     }catch(Exception ex){if(!closed)MessageBox.Show(form,ex.Message);}
    };
    form.ShowDialog(this);
   }
  }
 }
}
