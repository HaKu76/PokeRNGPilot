using System;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Collections.Generic;

class GuideImageTest {
 static Type guide;
 static object Call(string method,params object[] args){
  return guide.GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
 }
 static void Main(string[] args){
  var app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
  guide=app.GetType("GuideImages",true);
  string scratch=Path.Combine(Path.GetTempPath(),"prp-guides-"+Guid.NewGuid());
  try{
   var embedded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string folder in (string[])Call("Entries",scratch,true))
    foreach(string file in (string[])Call("Entries",folder,false))
     embedded.Add(Path.GetFileName(folder)+"/"+Path.GetFileName(file));
   int count=0;
   foreach(string source in Directory.GetFiles("assets/guides","*.png",SearchOption.AllDirectories)){
    string key=Path.GetFileName(Path.GetDirectoryName(source))+"/"+Path.GetFileName(source);
    string path=Path.Combine(scratch,key);
    if(!embedded.Remove(key)||!(bool)Call("Exists",path))throw new Exception(key);
    using(var image=(Bitmap)Call("Load",path))
    using(var original=Image.FromFile(source))
    using(var data=app.GetManifestResourceStream("guides/"+key))
    using(var buffer=new MemoryStream()){
     data.CopyTo(buffer);
     if(image.Size!=original.Size||!System.Linq.Enumerable.SequenceEqual(buffer.ToArray(),File.ReadAllBytes(source)))throw new Exception(key);
    }
    count++;
   }
   if(count==0||embedded.Count!=0)throw new Exception("guide list");
   string dir=Directory.CreateDirectory(Path.Combine(scratch,"BPEJ")).FullName;
   string target=Path.Combine(dir,"capture.png");
   using(var custom=new Bitmap(8,9))custom.Save(target,System.Drawing.Imaging.ImageFormat.Png);
   using(var image=(Bitmap)Call("Load",target)){
    if(image.Size!=new Size(8,9))throw new Exception("override");
    File.Delete(target);
   }
   File.WriteAllText(target,"invalid PNG");
   using(var image=(Bitmap)Call("Load",target))
    if(image==null||image.Width<=8)throw new Exception("fallback");
   Console.WriteLine(count+" embedded images and override OK");
  }finally{if(Directory.Exists(scratch))Directory.Delete(scratch,true);}
 }
}
