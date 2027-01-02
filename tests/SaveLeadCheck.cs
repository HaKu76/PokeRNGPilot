using System;
using System.IO;
using System.Reflection;
class SaveLeadCheck {
 static void Main(){
  var flags=BindingFlags.NonPublic|BindingFlags.Static;
  var matcher=typeof(Library).GetMethod("MatchBattery",flags);
  var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()));
  var path=Path.Combine(folder.FullName,"Pokemon - SoulSilver Version (Japan)-20270101-175129-834.sav");
  try{
   using(var file=File.Create(path))file.SetLength(524288);
   var targets=new[]{"NDS/IPGJ00.sav","NDS/IPGE00.sav"};
   Func<string,string> id=f=>Path.GetFileNameWithoutExtension(f);
   if((string)matcher.Invoke(null,new object[]{path,folder.FullName,targets,id,null})!=targets[0])throw new Exception("SoulSilver");
   string diamond=Path.Combine(folder.FullName,"Pocket Monsters - Diamond (Japan).sav");
   File.Move(path,diamond);path=diamond;
   targets=new[]{"NDS/ADAE05.sav","NDS/ADAJ00.sav","NDS/APAJ06.sav"};
   if((string)matcher.Invoke(null,new object[]{path,folder.FullName,targets,id,null})!=targets[1])throw new Exception("Diamond");
   var key=typeof(Pilot).GetNestedType("FieldWindow",BindingFlags.NonPublic).GetMethod("LeadKey",flags);
   Func<int,int,int,int> read=(a,n,g)=>(int)key.Invoke(null,new object[]{a,n,g});
   if(read(28,10,0)!=1010||read(56,0,254)!=2001||read(56,0,0)!=2000||read(56,0,255)!=-1||read(9,0,0)!=9)throw new Exception("Lead");
   Console.WriteLine("Save and lead checks passed");
  }finally{File.Delete(path);folder.Delete();}
 }
}
