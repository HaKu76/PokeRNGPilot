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
 Dictionary<string,string> gbaCatalog,discCatalog;
 internal static Dictionary<string,string> DiscDatabase(string path){
  var db=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  foreach(string line in File.ReadLines(path)){
   int i=line.IndexOf('\t');
   if(i==40)db[line.Substring(0,i)]=line.Substring(i+1);
  }
  return db;
 }
 async Task<bool> CheckImport(string file){
  string ext=Path.GetExtension(file).ToLowerInvariant();
  bool gba=ext==".gba";
  if(!gba&&ext!=".nds"&&ext!=".iso"&&ext!=".gcm")return true;
  string database=Pilot.Resource(gba?"nointro.dat":@"assets\roms.tsv");
  if(gba&&!File.Exists(database))database=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"nointro.dat");
  if(gba&&gbaCatalog==null&&File.Exists(database))gbaCatalog=await Task.Run(()=>RomDatabase(database));
  if(!gba&&discCatalog==null&&File.Exists(database))discCatalog=await Task.Run(()=>DiscDatabase(database));
  var db=gba?gbaCatalog:discCatalog;
  if(IsDisposed)return false;
  var result=db==null?null:await Task.Run(()=>CheckRom(file,db));
  if(IsDisposed)return false;
  if(result!=null&&result[3]=="")throw new IOException(result[2]);
  if(result!=null&&result[2]!=""){
   return true;
  }
  string reason=result==null?UI.T("找不到校验记录。","Missing checksum catalog."):UI.T("文件校验未匹配，","Unknown checksum.");
  return MessageBox.Show(this,Path.GetFileName(file)+"\n"+reason+UI.T("仍要添加吗？"," Add anyway?"),"PokeRNGPilot",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes;
 }
}
