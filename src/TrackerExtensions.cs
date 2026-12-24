using System;
using System.IO;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Drawing;
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;

public partial class Pilot {
 internal sealed partial class TeamPanel {
  internal sealed class TrackerExtension:IDisposable {
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern IntPtr openTrackerLocalized(byte[] src,int size,byte[] settings,int length,LanguageAccess language,int english);
   [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
   delegate int LanguageAccess(IntPtr name,int size,IntPtr buffer);
   static readonly LanguageAccess languageReader=ReadLanguage;
   static readonly Lazy<Dictionary<string,byte[]>> languageRows=new Lazy<Dictionary<string,byte[]>>(()=>{
    var rows=new Dictionary<string,byte[]>(StringComparer.Ordinal);
    using(var zip=new System.IO.Compression.GZipStream(File.OpenRead(Asset("languages.gz")),System.IO.Compression.CompressionMode.Decompress))
    using(var reader=new StreamReader(zip)){
     string line;
     while((line=reader.ReadLine())!=null){
      int split=line.IndexOf(' ');
      if(split>0)rows[line.Substring(0,split)]=Encoding.UTF8.GetBytes(line.Substring(split+1));
     }
    }
    return rows;
   });
   static int ReadLanguage(IntPtr name,int size,IntPtr buffer){
    try{
     byte[] row;
     if(!languageRows.Value.TryGetValue(Marshal.PtrToStringAnsi(name,size),out row)||row.Length>=65536)return 0;
     Marshal.Copy(row,0,buffer,row.Length);
     return row.Length;
    }catch(Exception){return 0;}
   }
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern IntPtr takeTrackerSettings(IntPtr vm,out int size);
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern int tickTrackerPanelUI64(IntPtr vm,byte[] name,int[] party,[Out]byte[] result,int capacity,ref long options,ThemeAccess access,out int screen);
   [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
   delegate int ThemeAccess(IntPtr name,int length,int save,IntPtr code,IntPtr result);
   ThemeAccess accessTheme;
   Dictionary<string,string> stagedThemes;
   string stagedTheme;
   int AccessTheme(IntPtr name,int length,int save,IntPtr code,IntPtr result){
    try{
     var raw=new byte[length];
     Marshal.Copy(name,raw,0,length);
     string title=new UTF8Encoding(false,true).GetString(raw),value;
     if(code==IntPtr.Zero){
      if((stagedThemes==null||!stagedThemes.TryGetValue(title,out value))&&!owner.savedThemes.TryGetValue(title,out value))return 0;
      Marshal.Copy(Encoding.ASCII.GetBytes(value),0,result,80);
      return 1;
     }
     value=Marshal.PtrToStringAnsi(code,80);
     if(title.Length==0)title=Guid.NewGuid().ToString("N");
     if(!ValidTheme(title,value))return 0;
     if(save!=0){
      if(stagedThemes==null)stagedThemes=new Dictionary<string,string>();
      if(!owner.savedThemes.ContainsKey(title)&&!stagedThemes.ContainsKey(title)){
       int count=owner.savedThemes.Count;
       foreach(string key in stagedThemes.Keys)if(!owner.savedThemes.ContainsKey(key))count++;
       if(count>=128)return 0;
      }
      stagedThemes[title]=value;
     }
     stagedTheme=value;
     return 1;
    }catch(Exception){return 0;}
   }
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern void closeTrackerExtension(IntPtr vm);
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern int trackerPicture(IntPtr vm);
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern IntPtr trackerPictureFolder(IntPtr vm);
   internal string PictureFolder(){
    if(!live)return null;
    var raw=trackerPictureFolder(vm);
    int count=0;
    while(count<255&&Marshal.ReadByte(raw,count)!=0)count++;
    if(count==0)return null;
    byte[] bytes=new byte[count];
    Marshal.Copy(raw,bytes,0,count);
    string dir=imageRoot;
    foreach(string part in Encoding.UTF8.GetString(bytes).Split('/')){
     if(part.Length==0||part.EndsWith(".")||part.EndsWith(" ")||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
     dir=Path.Combine(dir,part);
     if(Directory.Exists(dir)&&(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return null;
    }
    return dir;
   }
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern int trackerStatAction(IntPtr vm);
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern int takeTrackerRepository(IntPtr vm,[Out]byte[] output,int capacity);
   internal string[] repository;
   void CollectRepository(){
    var raw=buffer;
    int size=takeTrackerRepository(vm,raw,raw.Length);
    if(size==0)return;
    string[] parts=Encoding.UTF8.GetString(raw,0,size).Split('\n');
    if(parts.Length!=4)return;
    try{ExtensionRepository(parts[0],parts[1]);repository=parts;}
    catch(ArgumentException){return;}
   }
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern IntPtr trackerDrawOps(IntPtr vm,out int count);
   [DllImport("pilot_desktop.dll",CallingConvention=CallingConvention.Cdecl)]
   static extern int syncTrackerDependency(IntPtr vm,IntPtr source,byte[] key);
   readonly Dictionary<string,TrackerExtension> dependencies=new Dictionary<string,TrackerExtension>();
   internal void Bind(Dictionary<string,TrackerExtension> ready){
    dependencies.Clear();
    foreach(string key in requires)dependencies[key]=ready[key];
   }
   IntPtr vm;
   readonly Dictionary<string,Bitmap> images=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
   internal string imageRoot=Pilot.Resource(@"scripts\extensions");
   int pixels;
   internal void ClearImages(){
    foreach(var image in images.Values)if(image!=null)image.Dispose();
    images.Clear();pixels=0;
   }
   Bitmap PackedImage(string key){
    string cached="packed:"+key;
    Bitmap result;
    if(images.TryGetValue(cached,out result))return result;
    if(images.Count>=64)ClearImages();
    images[cached]=null;
    using(var file=File.OpenRead(Asset("images.zip")))
    using(var archive=new ZipArchive(file,ZipArchiveMode.Read)){
     var entry=archive.GetEntry(key);
     if(entry==null||entry.Length>8388608)return null;
     using(var input=entry.Open())
     using(var data=new MemoryStream()){
      input.CopyTo(data);data.Position=0;
      using(var source=Image.FromStream(data)){
       if(source.Width>4096||source.Height>4096||source.Width*source.Height>4194304)return null;
       if(pixels+source.Width*source.Height>4194304)ClearImages();
       result=new Bitmap(source);pixels+=result.Width*result.Height;
       images[cached]=result;return result;
      }
     }
    }
   }
   Bitmap SheetFor(TeamPanel panel,string file){
    string relative=file.Replace('\\','/');
    const string prefix="ironmon_tracker/images/";
    if(panel.ds||!relative.StartsWith(prefix,StringComparison.Ordinal))return ImageFor(file);
    string[] parts=relative.Substring(prefix.Length).Split('/');
    bool walking=parts.Length==3&&parts[0]=="spritesWalkingPals";
    int style=Array.IndexOf(new[]{"pokemonVPet","pokemonStadium","pokemonMysteryDungeon","pokemonUpdated"},parts[0])+6;
    if(!walking&&(parts.Length!=2||style==5&&parts[0]!="pokemon"))return ImageFor(file);
    string name=parts[parts.Length-1];
    int slot;
    if(name.Length<5||!int.TryParse(name.Substring(0,name.Length-4),out slot)||slot<1||slot>411||
       name!=slot.ToString()+(!walking&&style==5?".gif":".png"))return null;
    if(!walking&&style==5)return ImageFor(Asset(name));
    Bitmap image;
    if(images.TryGetValue(relative,out image))return image;
    string path=Asset(walking?"walking.bin":"portraits.bin");
    long offset;int length;
    if(walking){
     int mode=Array.IndexOf(new[]{"idle","walk","sleep","faint"},parts[1]);
     PalSheet sheet;
     if(mode<0||!panel.IndexPals(path)||!panel.palSheets.TryGetValue(mode*1000+slot,out sheet))return null;
     offset=sheet.offset;length=sheet.length;
    }else{
     int[] entry;
     if(slot>panel.stats.Length||!panel.IndexPortraits(path)||!panel.portraitIndex.TryGetValue(style*1000+int.Parse(panel.stats[slot-1].Split()[0]),out entry))return null;
     offset=entry[0];length=entry[1];
    }
    using(var reader=new BinaryReader(File.OpenRead(path))){
     reader.BaseStream.Position=offset;
     using(var data=new MemoryStream(reader.ReadBytes(length)))
     using(var source=Image.FromStream(data)){
      if(images.Count>=64||pixels+source.Width*source.Height>4194304)ClearImages();
      image=new Bitmap(source);pixels+=image.Width*image.Height;
      images[relative]=image;return image;
     }
    }
   }
   Bitmap ImageFor(string file){
    try{
     if(String.IsNullOrWhiteSpace(file)||file.StartsWith(@"\\")||file.StartsWith("//"))return null;
     const string prefix="ironmon_tracker/images/";
     string relative=file.Replace('\\','/');
     if(relative==prefix+"icons/repel.png")file=Asset("repel/gba.png");
     else if(relative.StartsWith(prefix+"badges/",StringComparison.OrdinalIgnoreCase)){
      string badge=relative.Substring(prefix.Length+7);
      if(!System.Text.RegularExpressions.Regex.IsMatch(badge,@"\A(RSE|FRLG)_badge[1-8](_OFF)?\.png\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return null;
      file=Asset(badge);
     }
     else if(relative.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){
      string[] parts=relative.Substring(prefix.Length).Split('/');
      if(parts.Length==2&&parts[1].EndsWith(".png",StringComparison.OrdinalIgnoreCase)){
       switch(parts[0]){
        case "boxart":case "buttons":case "colorPicker":case "icons":case "player":
        case "trainerPortraits":case "trainers":return PackedImage(parts[0]+"/"+parts[1]);
       }
      }
      if(parts.Length!=2||(parts[0]!="types"&&parts[0]!="status"&&parts[0]!="maps"))return null;
      if(!parts[1].EndsWith(".png",StringComparison.OrdinalIgnoreCase))return null;
      string name=Path.GetFileNameWithoutExtension(parts[1]);
      if(name.Length==0||name.Length>24||Array.Exists(name.ToCharArray(),c=>c!='_'&&!(parts[0]=="maps"&&c=='-')&&!Char.IsLetter(c)))return null;
      file=Asset(parts[0]+"/"+(parts[0]=="status"?name.ToUpperInvariant():name.ToLowerInvariant())+".png");
     }
     string path=Path.GetFullPath(Path.Combine(imageRoot,file));
     string assets=Pilot.Resource("assets");
     string root=path.StartsWith(imageRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?imageRoot:assets;
     if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;
     Bitmap result;
     if(images.TryGetValue(path,out result))return result;
     if(images.Count>=64)ClearImages();
     images[path]=null;
     string suffix=Path.GetExtension(path).ToLowerInvariant();
     if(suffix!=".png"&&suffix!=".gif"&&suffix!=".jpg"&&suffix!=".jpeg"&&suffix!=".bmp")return null;
     for(string part=path;part!=root&&!String.IsNullOrEmpty(part);part=Path.GetDirectoryName(part)){
      if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)return null;
      if(String.Equals(part,root,StringComparison.OrdinalIgnoreCase))break;
     }
     using(var stream=File.OpenRead(path)){
      if(stream.Length>8388608)return null;
      using(var source=Image.FromStream(stream)){
       if(source.Width>4096||source.Height>4096||source.Width*source.Height>4194304)return null;
       if(pixels+source.Width*source.Height>4194304)ClearImages();
       result=new Bitmap(source);
       pixels+=result.Width*result.Height;
       images[path]=result;return result;
      }
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
     catch(ExternalException){}catch(OutOfMemoryException){}catch(NotSupportedException){}
    return null;
   }
   static string OpText(IntPtr op){
    string unused;
    return OpText(op,out unused);
   }
   static string OpText(IntPtr op,out string family){
    byte[] raw=new byte[384];Marshal.Copy(IntPtr.Add(op,28),raw,0,384);
    int size=Array.IndexOf(raw,(byte)0);
    family="";
    if(size>=0&&size+1<raw.Length&&raw[size+1]!=0){
     int end=Array.IndexOf(raw,(byte)0,size+1);
     if(end>size+1)family=Encoding.UTF8.GetString(raw,size+1,end-size-1);
    }
    return Encoding.UTF8.GetString(raw,0,size<0?raw.Length:size);
   }
   static Font ExtensionFont(TeamPanel panel,string family,int size,int flags){
    int pixels=Math.Max(6,Math.Min(48,size));
    var style=(FontStyle)(flags&15);
    if(family.Length!=0){
     try{return new Font(family,pixels,style,GraphicsUnit.Pixel);}
     catch(ArgumentException){}
    }
    var fallback=panel.fonts.Families[0];
    return new Font(fallback,pixels,fallback.IsStyleAvailable(style)?style:FontStyle.Regular,GraphicsUnit.Pixel);
   }
   readonly int[] palette=new int[14];
   void SyncPalette(TeamPanel panel){
    bool changed=false;
    for(int i=0;i<palette.Length;i++){
     int argb=i<themeKeys.Length?panel.PanelColor(themeKeys[i]).ToArgb():((i==12?panel.typeInk:panel.themeShadow)?1:0);
     if(palette[i]!=argb){palette[i]=argb;changed=true;}
    }
    if(changed)Call("@theme14",palette);
   }
   internal void Paint(TeamPanel panel,Graphics g){
    bool custom=panel.customScreen==this;
    if((!custom&&!redraw)||!started)return;
    SyncPalette(panel);
    Dispatch(custom?"@drawScreen":"afterRedraw");
    if(!live)return;
    int count;
    IntPtr ops=trackerDrawOps(vm,out count);
    int[] values=new int[7];
    for(int i=0;i<count;i++){
     IntPtr op=IntPtr.Add(ops,i*(28+384));
     Marshal.Copy(op,values,0,7);
     int x=values[1],y=values[2],w=values[3],h=values[4];
     Color ink=Color.FromArgb(values[5]),fill=Color.FromArgb(values[6]);
     if(values[0]==1&&w>0&&h>0){
      if(fill.A!=0)using(var brush=new SolidBrush(fill))g.FillRectangle(brush,x,y,w,h);
      if(ink.A!=0)using(var pen=new Pen(ink))g.DrawRectangle(pen,x,y,w-1,h-1);
     }else if(values[0]==8&&w>0&&h>0){
      if(fill.A!=0)using(var brush=new SolidBrush(fill))g.FillEllipse(brush,x,y,w,h);
      if(ink.A!=0)using(var pen=new Pen(ink))g.DrawEllipse(pen,x,y,w-1,h-1);
     }else if(values[0]==2){
      using(var pen=new Pen(ink))g.DrawLine(pen,x,y,w,h);
     }else if(values[0]==3){
      string family;
      string text=OpText(op,out family);
      using(var font=ExtensionFont(panel,family,w,h))
      using(var brush=new SolidBrush(ink)){
       if(fill.A!=0||(h&240)!=0){
        var bounds=g.MeasureString(text,font,PointF.Empty,StringFormat.GenericTypographic);
        if((h&48)!=0)x-=(int)Math.Round(bounds.Width*((h&32)!=0?1:.5));
        if((h&192)!=0)y-=(int)Math.Round(bounds.Height*((h&128)!=0?1:.5));
        if(fill.A!=0)using(var bg=new SolidBrush(fill))g.FillRectangle(bg,new RectangleF(new PointF(x,y),bounds));
       }
       g.DrawString(text,font,brush,x,y,StringFormat.GenericTypographic);
      }
     }else if(values[0]==7)ClearImages();
     else if(values[0]==5||values[0]==6){
      var image=SheetFor(panel,OpText(op));if(image==null)continue;
      var src=values[0]==5?new Rectangle(0,0,image.Width,image.Height):
       new Rectangle(values[5]>>16,values[5]&65535,values[6]>>16,values[6]&65535);
      if(src.Right>image.Width||src.Bottom>image.Height)continue;
      if(values[0]==5&&w==0&&h==0){w=image.Width;h=image.Height;}
      if(w<=0||h<=0)continue;
      var saved=g.Save();
      try{
       g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
       g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
       g.DrawImage(image,new Rectangle(x,y,w,h),src,GraphicsUnit.Pixel);
      }finally{g.Restore(saved);}
     }else if(values[0]==4&&values[5]>0&&values[5]<panel.icons.Length&&w>0&&h>0){
      int id=values[5];
      if(!panel.ds)id=panel.icons[id];
      if(id<=0||id>panel.stats.Length)continue;
      int size=Math.Min(128,Math.Min(w,h)),mode=values[6]&7;
      if(mode==5&&(panel.iconSet==7||panel.iconSet==5))panel.StaticIcon(g,id,x,y,size);
      else if(panel.iconSet!=7||mode<1||mode>4||!panel.DrawPalFrame(g,id,x,y,size,null,mode-1,(values[6]>>3)&7))
       panel.Sprite(g,id,x,y,size);
     }
    }
   }
   readonly byte[] buffer=new byte[2048];
   internal string status="",error="",title,author,version,description;
   internal bool configurable,clicks,redraw,customUpdate;
   internal string updateRepo;
   internal bool versionCheck;
   internal string CheckRelease(string body){
    if(!started||!versionCheck||updateRepo==null||String.IsNullOrEmpty(body)||body.Length>524288||body.IndexOf((char)0)>=0)return "invalid";
    return Call("@release:"+ReleaseUri(updateRepo).AbsoluteUri+" "+body,snapshot);
   }
   internal bool CanUpdate{get{return started&&(customUpdate||!String.IsNullOrEmpty(updateRepo));}}
   internal void RequestUpdate(){
    if(!CanUpdate)return;
    repository=null;
    if(customUpdate)Tick("downloadAndInstallUpdate",snapshot);
    else repository=new[]{updateRepo,"main","",""};
   }
   internal bool Hover(string sample){
    return started&&Call(sample,snapshot)=="hover";
   }
   internal bool Pointer(int x,int y){
    return started&&(redraw||(owner!=null&&owner.customScreen==this))&&Call("@pointer:"+x+":"+y,snapshot)=="clicked";
   }
   internal void Dispatch(string name){if(started)Tick(name,snapshot);}
   readonly int[] snapshot=new int[PartyWords];
   internal void Configure(){if(configurable)Tick("configureOptions",snapshot);}
   string LocalField(string name){
    string local=UI.English?"":Call("@"+name+"Zh",snapshot);
    return String.IsNullOrWhiteSpace(local)?Call("@"+name,snapshot):local;
   }
   internal bool live{get{return vm!=IntPtr.Zero;}}
   internal bool fighting,started;
   string directory;
   internal bool referenceLoaded;
   internal void SetReference(string reference){
    Call(reference,snapshot);
    referenceLoaded=true;
   }
   internal void SetDirectory(string catalog){
    if(directory==catalog)return;
    Call(catalog,snapshot);
    directory=catalog;
   }
   internal string[] requires=new string[0];
   internal void Start(){
    if(started||!live)return;
    error="";
    Tick("beforeGameDataLoad",snapshot);
    Tick("startup",snapshot);
    started=live;
   }
   internal void Stop(){
    if(started&&live)Tick("unload",snapshot);
    if(owner!=null)owner.ViewerCommand(this,-3);
    dependencies.Clear();started=fighting=false;
   }
   readonly string settingsPath;
   internal string settingsError="";
   internal static void ValidateSource(byte[] source){
    if(source.Length==0||source.Length>262144)throw new InvalidDataException(UI.T("脚本大小无效。","Invalid script size."));
    // openTrackerLocalized compiles the chunk. Only Tick runs its factory.
    var check=openTrackerLocalized(source,source.Length,null,0,languageReader,UI.English?1:0);
    if(check==IntPtr.Zero)throw new InvalidDataException(UI.T("Lua 语法检查失败，文件未更改。","Lua syntax check failed. No files changed."));
    closeTrackerExtension(check);
   }
   internal TrackerExtension(byte[] source):this(source,null){}
   readonly TeamPanel owner;
   internal TrackerExtension(byte[] source,string settingsFile):this(source,settingsFile,null){}
   internal TrackerExtension(byte[] source,string settingsFile,TeamPanel panel):this(source,settingsFile,panel,null){}
   internal TrackerExtension(byte[] source,string settingsFile,TeamPanel panel,string key){
    owner=panel;
    if(owner!=null)accessTheme=AccessTheme;
    settingsPath=settingsFile;
    try{
     byte[] saved=new byte[0];
     try{
      if(settingsPath!=null&&File.Exists(settingsPath)&&new FileInfo(settingsPath).Length<=32768)saved=File.ReadAllBytes(settingsPath);
     }catch(IOException ex){settingsError=ex.Message;}catch(UnauthorizedAccessException ex){settingsError=ex.Message;}
     vm=openTrackerLocalized(source,source.Length,saved,saved.Length,languageReader,UI.English?1:0);
     if(!live){error=UI.T("无法载入 Lua 脚本","Cannot load Lua source");return;}
     if(!String.IsNullOrEmpty(key))Call("@extensionKey:"+key,snapshot);
     if(owner!=null)SyncPalette(owner);
     requires=Call("@requiredExtKeys",snapshot).Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
     title=LocalField("name");author=Call("@author",snapshot);
     version=Call("@version",snapshot);description=LocalField("description");
     configurable=Call("@configureOptions",snapshot)=="enabled";
     versionCheck=Call("@checkForUpdates",snapshot)=="enabled";
     customUpdate=Call("@downloadAndInstallUpdate",snapshot)=="enabled";
     foreach(string field in new[]{"@github","@url"}){
      string candidate=Call(field,snapshot);
      if(String.IsNullOrWhiteSpace(candidate))continue;
      try{ExtensionRepository(candidate,"main");updateRepo=candidate;break;}
      catch(ArgumentException){}
     }
     clicks=Call("@onButtonClicked",snapshot)=="enabled";
     redraw=Call("@afterRedraw",snapshot)=="enabled";
     if(requires.Length==0)Start();
    }catch(Exception ex){error=ex.Message;Dispose();}
   }
   internal void Tick(string name,int[] data){
    if(!live||(data.Length!=45&&data.Length!=PartyWords))return;
    if(owner!=null&&name!="unload")SyncPalette(owner);
    if(name!="unload")foreach(var dep in dependencies){
     if(dep.Value.started&&syncTrackerDependency(vm,dep.Value.vm,Encoding.UTF8.GetBytes(dep.Key+"\0"))!=0)continue;
     error=UI.T("读取依赖失败  ","Dependency unavailable  ")+dep.Key;
     if(owner!=null)owner.ViewerCommand(this,-3);
    ClearImages();closeTrackerExtension(vm);vm=IntPtr.Zero;started=false;return;
    }
    if(data!=snapshot){
     if(data.Length==45)Array.Clear(snapshot,45,PartyWords-45);
     Array.Copy(data,snapshot,data.Length);
    }
    status=Call(name,snapshot);
   }
   string Call(string name,int[] data){
    if(!live)return "";
    long before=owner==null?-1:owner.ExtensionOptions(),options=before;
    stagedTheme=null;stagedThemes=null;
    int screen;
    int rc=tickTrackerPanelUI64(vm,Encoding.UTF8.GetBytes(name+"\0"),data,buffer,buffer.Length,ref options,accessTheme,out screen);
    if(stagedTheme!=null){
     Array.Clear(palette,0,palette.Length);
     if(stagedTheme==owner.ThemeCode())stagedTheme=null;
    }
    if(stagedThemes!=null){
     string saved;
     bool changed=false;
     foreach(var pair in stagedThemes)if(!owner.savedThemes.TryGetValue(pair.Key,out saved)||saved!=pair.Value){changed=true;break;}
     if(!changed)stagedThemes=null;
    }
    if(rc==0&&(options!=before||stagedTheme!=null||stagedThemes!=null)){
     try{owner.ApplyExtensionOptions(options,stagedTheme,stagedThemes);settingsError="";}
     catch(IOException ex){settingsError=ex.Message;}
     catch(UnauthorizedAccessException ex){settingsError=ex.Message;}
    }
    string value=Encoding.UTF8.GetString(buffer,0,Array.IndexOf(buffer,(byte)0));
    if(rc==0){
     if(settingsPath!=null){
      int length;
      var address=takeTrackerSettings(vm,out length);
      if(length>0){
       var bytes=new byte[length];
       Marshal.Copy(address,bytes,0,length);
       try{Atomic(settingsPath,bytes);settingsError="";}
       catch(IOException ex){settingsError=ex.Message;}catch(UnauthorizedAccessException ex){settingsError=ex.Message;}
      }
     }
     if(owner!=null&&name!="unload"){
      CollectRepository();
      if(options>=0&&(options&8388608)!=0)owner.ViewerCommand(this,trackerPicture(vm));
      if(rc==0&&data.Length>48){
       int action=trackerStatAction(vm);
       if(action!=0)owner.ApplyStatAction(action,data);
      }
      if(screen!=0)RequestScreen(screen);
     }
     return value;
    }
    error=value.Length>0?value:UI.T("扩展执行失败","Extension failed");
    if(owner!=null)owner.ViewerCommand(this,-3);
    ClearImages();closeTrackerExtension(vm);vm=IntPtr.Zero;started=false;return "";
   }
   int requestedScreen;
   void RequestScreen(int screen){
    if(owner.Disposing||owner.IsDisposed)return;
    if(!owner.IsHandleCreated){owner.ExtensionScreen(screen,this);return;}
    // Leave the current paint or mouse event before opening another view.
    if(requestedScreen!=0){requestedScreen=screen;return;}
    requestedScreen=screen;
    owner.BeginInvoke(new Action(()=>{
     int next=requestedScreen;requestedScreen=0;
     if(live&&started)owner.ExtensionScreen(next,this);
    }));
   }
   public void Dispose(){
    if(owner!=null&&owner.customScreen==this)owner.CloseCustomScreen();
    ClearImages();
    if(!live)return;
    Stop();
    if(live)closeTrackerExtension(vm);
    vm=IntPtr.Zero;
   }
  }
  readonly Dictionary<string,TrackerExtension> extensions=new Dictionary<string,TrackerExtension>();
  readonly List<TrackerExtension> running=new List<TrackerExtension>();
  internal static List<TrackerExtension> ResolveExtensions(Dictionary<string,TrackerExtension> registry){
   var ordered=new List<TrackerExtension>();
   var ready=new Dictionary<string,TrackerExtension>(StringComparer.OrdinalIgnoreCase);
   bool progress;
   do{
    progress=false;
    foreach(var pair in registry){
     var ext=pair.Value;
     string key=Path.GetFileNameWithoutExtension(pair.Key);
     if(!ext.live||ready.ContainsKey(key)||!Array.TrueForAll(ext.requires,ready.ContainsKey))continue;
     ext.Bind(ready);
     ext.Start();
     if(ext.started){ready.Add(key,ext);ordered.Add(ext);progress=true;}
    }
   }while(progress);
   foreach(var ext in registry.Values){
    if(!ext.live||ordered.Contains(ext))continue;
    ext.Stop();
    if(ext.live)ext.error=UI.T("依赖未启动，请检查是否启用或存在循环依赖。","Dependencies unavailable. Check enabled scripts and cycles.")+
     Environment.NewLine+String.Join(", ",Array.FindAll(ext.requires,key=>!ready.ContainsKey(key)));
   }
   return ordered;
  }
  void ResolveActive(){
   running.Clear();
   running.AddRange(ResolveExtensions(extensions));
   if(customScreen!=null&&!running.Contains(customScreen))CloseCustomScreen();
  }
  string ExtensionConfig{get{return SettingsFile+".extensions";}}
  string ExtensionDir{get{return Pilot.Resource(@"scripts\extensions");}}
  static string Fingerprint(byte[] bytes){
   using(var hash=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(bytes));
  }
  readonly List<string> allowedExtensions=new List<string>();
  TrackerExtension LoadExtension(string path,byte[] source){
   return new TrackerExtension(source,ExtensionConfig+"."+Path.GetFileName(path)+".settings",this,Path.GetFileNameWithoutExtension(path));
  }
  TrackerExtension customScreen;
  void CloseCustomScreen(){
   var previous=customScreen;
   customScreen=null;
   if(previous!=null&&previous.live&&!Disposing&&!IsDisposed)previous.Dispatch("@leaveScreen");
   if(!IsDisposed&&!Disposing)Invalidate();
  }
  void ApplyStatAction(int action,int[] data){
   if(!(hoenn||kanto)||!gbaPad||pick<6||pick>8||page!=ViewPage.Home||bagOpen||statsOpen||detail>=0||
      optionsPanel!=null||customScreen!=null||dexPanel!=null||counterPanel!=null||editingOptions||ViewedMember==null)return;
   if((data[48]&255)!=pick+1||data[pick*5+4]!=unchecked((int)ViewedMember[1]))return;
   for(int i=0;i<6;i++)if((action&(32<<i))!=0)ChangeMark((int)ViewedMember[0],i);
   int index=(action&15)-2;
   if(index<0){ClearPadStat();return;}
   padOwner=Identity(ViewedMember);padStat=index;padFrames=0;Invalidate();
  }
  void ExtensionScreen(int screen,TrackerExtension source){
   if(IsDisposed||Disposing||editingOptions||optionsPanel!=null||dexPanel!=null||counterPanel!=null)return;
   if(screen==111){OpenSceneInfo();return;}
   if(screen==110){
    if(customScreen!=null&&customScreen!=source)CloseCustomScreen();
    customScreen=source;hover=-1;tip.SetToolTip(this,"");Invalidate();return;
   }
   if(customScreen!=null)CloseCustomScreen();
   // InfoScreen packs the category, encounter method and GBA game ID.
   if(screen>=1<<20){
    int kind=screen>>20,id=screen&65535,area=(screen>>16)&15;
    if(kind==1&&id>0&&id<=stats.Length&&stats[id-1]!="0")OpenDex("P",int.Parse(stats[id-1].Split()[0]));
    else if(kind==2)OpenDex("M",id);
    else if(kind==3)OpenDex("A",id);
    else if(kind==5&&trainerTeams.ContainsKey(id))OpenDex("T",id);
    else if(kind==4){
     ReadRoutes();
     int index=routes.FindIndex(r=>r.layout==id);
     if(index<0)return;
     string[] methods={"","Walking","Surfing","Underwater","Static","RockSmash","Super Rod","Good Rod","Old Rod","Trainer"};
     OpenFilteredDex("R",index+1,area>0&&area<methods.Length?methods[area]:null);
    }
    return;
   }
   switch(screen){
    case 101:OpenMemberDex(ViewedMember);return;
    case 102:OpenDex("R",currentRoute);return;
    case 103:ShowCounters();return;
    case 104:ShowScores();return;
    case 105:ShowOptions(0);return;
    case 106:ShowOptions(1);return;
    case 107:if(opposingTrainer>0)OpenDex("T",opposingTrainer);return;
    case 108:if(Visible&&IsHandleCreated)Extras();return;
    case 109:ShowOptions(2);return;
   }
   if(screen!=100&&slots[pick]==null)return;
   if(screen==70&&catchState==null)return;
   if(screen==100||screen==7||screen==70){
    ViewPage target=screen==70?ViewPage.Catch:ViewPage.Home;
    if(page==target&&bagOpen==(screen==7)&&!statsOpen&&detail<0)return;
    page=target;bagOpen=screen==7;statsOpen=false;detail=-1;scroll=0;
    if(bagOpen){bagPage=0;FilterBag(0);}
    if(screen==70)hpAdjust=0;
    Invalidate();return;
   }
   if(screen==16||screen==22||screen==23||screen==24||screen==26||screen==29)NavigatePanel(screen,true);
  }
  void SetupExtensions(){
   Disposed+=(o,e)=>{for(int i=running.Count-1;i>=0;i--)running[i].Dispose();running.Clear();foreach(var ext in extensions.Values)ext.Dispose();extensions.Clear();};
   try{
    if(!File.Exists(ExtensionConfig)||!Directory.Exists(ExtensionDir))return;
    allowedExtensions.AddRange(File.ReadAllLines(ExtensionConfig));
    foreach(var path in Directory.GetFiles(ExtensionDir,"*.lua")){
     if(new FileInfo(path).Length>262144)continue;
     var src=File.ReadAllBytes(path);
     if(allowedExtensions.Contains(Path.GetFileName(path)+" "+Fingerprint(src)))extensions[path]=LoadExtension(path,src);
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   ResolveActive();
  }
  // Use the hit map that handles the click, including badge gutters and
  // scaled content. Don't merge disconnected buttons sharing an action.
  Rectangle ExtensionBounds(int hit,int x,int y){
   bool scaled=BadgeView;
   var r=scaled?BadgeBody(null):Rectangle.Empty;
   int fieldRow=hit>=1000?(BodyPoint(x,y).Y-66)/23:-1;
   Func<int,int,int> at=(a,b)=>{
    if(fieldRow>=0&&(BodyPoint(a,b).Y-66)/23!=fieldRow)return -1;
    if(!scaled||b<33)return HitBody(a,b);
    var point=BadgePoint(a,b,r);
    return HitBody(point.X,point.Y);
   };
   int left=x,right=x+1,top=y,bottom=y+1;
   while(left>0&&at(left-1,y)==hit)left--;
   while(right<Width&&at(right,y)==hit)right++;
   Func<int,bool> sameRow=row=>{
    for(int i=left;i<right;i++)if(at(i,row)!=hit)return false;
    return true;
   };
   while(top>0&&sameRow(top-1))top--;
   while(bottom<Height&&sameRow(bottom))bottom++;
   return Rectangle.FromLTRB(left+240,top,right+240,bottom);
  }
  string ExtensionText(int hit,int y){
   if(page==ViewPage.Battle){
    if(hit==76)return FieldAction();
    if(hit>=1000&&fieldPage>0){
     int row=(fieldPage-1)*6+(y-66)/23;
     if(row>=0&&row<fieldEffects.Count)return fieldEffects[row];
    }
   }
   if(page==ViewPage.History||page==ViewPage.Seen){
    if(hit==51&&IronHistory)return UI.T("升级招式","Level-up moves");
    if(hit==41)return UI.T("< 上一页","< Previous");
    if(hit==42)return UI.T("下一页 >","Next >");
    if(hit>=150&&hit<150+HistorySize){
     var entries=HistoryRows();
     int index=entries.Count-1-scroll-(hit-150);
     if(index>=0&&index<entries.Count)return entries[index].text;
    }
   }
   if(page==ViewPage.Map){
    if(hit==43)return MapTitle;
    if(hit>=90&&hit-90<roamers.Count)return species[roamers[hit-90][0]-1];
   }
   if(page==ViewPage.Catch&&(hit==CatchOneHp||hit>=71&&hit<=73))return CatchButton(hit);
   if(page==ViewPage.Home){
    if(hit==75&&enemyMove>0&&enemyMove<moves.Length)return moves[enemyMove];
    if(hit==77)return FieldSummary??"";
    if(bagOpen&&hit==89)return BagTab(4);
    if(bagOpen&&hit>=80&&hit<=86)return hit<84?BagTab(hit-80):hit==84?UI.T("上一页","Prev"):hit==85?UI.T("下一页","Next"):UI.T("返回","Back");
   }
   if(hit==50&&page==ViewPage.Profile)return UI.T("进化路线 ›","Evolution ›");
   if(hit>=FavoriteStart&&hit<FavoriteStart+3)return species[FavoriteDex(hit)-1];
   if(hit==45)return UI.T("查询图鉴","Look up");
   if(page==ViewPage.Extras&&hit>=ExtrasStart&&hit<ExtrasStart+extraTitles.Length)return extraTitles[hit-ExtrasStart];
   if(hit==DefenseToggle)return DefenseToggleText();
   if(hit==16||hit==74)return UI.T("返回","Back");
   if(page==ViewPage.Menu){
    if(hit>=20&&hit<20+pages.Length)return pages[hit-20];
    if(hit==43)return MapTitle;
    if(hit==44)return UI.T("记录与设置","Logs and settings");
   }
   if(page==ViewPage.Coverage){
    if(hit>=100&&hit<118)return typeNames[hit-100];
    if(hit>=120&&hit<126)return coverageFactors[hit-120]+"×";
    if(hit==130)return UI.T("属性表","Types")+" ›";
    if(hit==131)return UI.T("当前招式","Moves");
    if(hit==132)return UI.T("最终进化","Final only");
    if(hit==136)return expandedRows?UI.T("收起","Less"):UI.T("展开","More");
    if(hit>=133&&hit<=135)return CoverageTip(hit);
    if(hit>=140&&coverageStart+hit-140<coverageGroups[coverageGroup].Count){
     int key=coverageGroups[coverageGroup][coverageStart+hit-140];
     return species[coverageData[key][0]-1]+FormSuffix(key);
    }
   }
   var mon=ViewedMember;
   if(page==ViewPage.Party&&hit>=220&&hit<238)return PartyCaption(hit);
   if(page==ViewPage.Party&&hit>=30&&hit<36&&slots[hit-30]!=null)
    return DisplayName(hit-30,MemberData(slots[hit-30])[0]);
   if(page==ViewPage.Home&&mon!=null){
    if(hit==46)return DisplayName(pick,MemberData(mon)[0]);
    if(hit==48&&detail>=0&&detail<4){
     int id=(int)mon[12+2*detail];
     if(id>0&&id<moves.Length)return moves[id];
    }
    if(hit==50)return "Lv."+mon[2];
    if(hit==26)return pages[6];
    if(hit==51){LearnHeader(LearnKey(mon),(int)mon[2]);return learnedHeader;}
    if(hit==54)return UI.T("步数 ","Steps ")+Steps;
    if(hit==55)return Steps==0?UI.T("累计","Total"):UI.T("归零","Reset");
    if(hit==56&&currentRoute>0&&currentRoute<=routes.Count)return routes[currentRoute-1].title;
    if(hit>=60&&hit<65)return StageHint(mon,hit-60);
    if(hit==70&&catchState!=null)return CatchCaption();
    if(hit==78)return UI.T("队伍 ›","Team ›");
    if(hit==47){
     int skill=ds?(int)mon[11]:MemberData(mon)[4+mon[11]];
     if(skill>0&&skill<=abilities.Length)return abilities[skill-1];
    }
    if(hit>=10&&hit<=13){
     int move=(int)mon[12+2*(hit-10)];
     if(move>0&&move<moves.Length)return moves[move];
    }
   }
   return "";
  }
  string ExtensionButton(int hit,int x,int y){
   var point=BodyPoint(x,y);
   var box=ExtensionBounds(hit,x,y);
   int slot=hit<=6?hit:hit==49?7:hit==57?8:page==ViewPage.Party&&hit>=30&&hit<36?hit-30:
    page==ViewPage.Party&&hit>=220&&hit<238?(hit-220)%6:
    page==ViewPage.Home&&hit==20?pick:-1;
   var buttonMon=ViewedTarget(slot);
   int icon=buttonMon!=null?(int)buttonMon[0]:StartupFavorite(hit-FavoriteStart);
   bool selected=slot>=0&&slot==pick;
   if(page==ViewPage.Coverage){
    if(hit>=100&&hit<118)selected=customTypes.Contains(hit-100);
    if(hit>=120&&hit<126)selected=coverageGroup==hit-120;
    if(hit==131)selected=!manualCoverage;
    if(hit==132)selected=finalOnly;
    if(hit==136)selected=expandedRows;
   }
   if(page==ViewPage.Home&&hit==53&&ViewedMember!=null)selected=bookmarks.Contains((int)ViewedMember[0]);
   int type=icon>0?7:hit==132?3:hit>=60&&hit<65?8:hit==15||hit==44||hit==52||hit==53?6:2;
   string caption=ExtensionText(hit,point.Y);
   return String.Format("onButtonClicked:{0}:{1}:{2}:{3}:{4}:{5}:{6}:{7}:{8}:{9}:{10}:{11}:{12}",
    hit,point.X,point.Y,box.X,box.Y,box.Width,box.Height,type,icon,selected?1:0,x+240,y,page)+(caption.Length==0?"":":"+caption);
  }
  MouseButtons extensionButtons;
  bool ExtensionMouse(int x,int y,int wheel){
   if(running.Count==0)return false;
   int held=((extensionButtons&MouseButtons.Left)!=0?1:0)|
    ((extensionButtons&MouseButtons.Right)!=0?2:0)|((extensionButtons&MouseButtons.Middle)!=0?4:0);
   string sample="@mouse:"+(x<0?-1:x+240)+":"+y+":"+held+":"+wheel+":"+(ds?1:0);
   bool over=false,paint=false;
   foreach(var ext in running){
    if(customScreen!=null&&customScreen!=ext)continue;
    over|=ext.Hover(sample);paint|=ext.redraw||customScreen==ext;
    if(!ext.live){ResolveActive();break;}
   }
   if(paint)Invalidate();
   return over;
  }
  bool ExtensionPointer(int x,int y){
   bool handled=false;
   foreach(var ext in running){
    if(customScreen!=null&&customScreen!=ext)continue;
    handled|=ext.Pointer(x+240,y);
    if(!ext.live){ResolveActive();handled=true;break;}
   }
   if(handled)Invalidate();
   return handled;
  }
  void ExtensionInput(int hit,int x,int y){
   string input=null;
   int[] current=null;
   foreach(var ext in running){
    if(!ext.clicks)continue;
    if(input==null){input=ExtensionButton(hit,x,y);current=ExtensionParty();}
    ext.Tick(input,current);
    if(!ext.live){ResolveActive();break;}
   }
  }
  void ExtensionRedraw(Graphics graphics){
   foreach(var ext in running){
    if(customScreen!=null?customScreen!=ext:!ext.redraw)continue;
    var saved=graphics.Save();
    try{graphics.ResetTransform();ext.Paint(this,graphics);}
    finally{graphics.Restore(saved);}
    if(!ext.live){ResolveActive();break;}
   }
  }
  uint? ndsSampleFrame,previousSample;
  int ndsSamplePid;
  ulong ndsCursor;
  ushort[] inputHistory;
  int inputCount;
  void ReadGbaHistory(string header,string line){
   inputCount=0;
   if((running.Count==0&&!gbaPad)||line==null||!extensionFrame.HasValue)return;
   uint end,reported;
   string[] fields=line.Split(' ');
   if(fields.Length<4||fields.Length>7204||fields.Length%2!=0||
      !uint.TryParse(fields[1],out end)||!uint.TryParse(header.Split(' ')[0],out reported)||reported!=end){
    extensionFrame=null;return;
   }
   uint start=extensionFrame.Value;
   if(end<=start||end-start>3600)return;
   if(inputHistory==null)inputHistory=new ushort[3601];
   uint cursor=end;
   for(int i=fields.Length-2;i>=2;i-=2){
    uint at;ushort keys;
    if(!uint.TryParse(fields[i],out at)||at>cursor||!ushort.TryParse(fields[i+1],out keys)||keys>1023)break;
    uint from=Math.Max(at,start+1);
    for(;cursor>=from;cursor--)inputHistory[end-cursor+1]=keys;
    if(at<=start){
     inputCount=(int)(end-start);
     return;
    }
   }
   // The previous sample no longer belongs to this timeline.
   extensionFrame=null;
  }
  void ReadNdsHistory(MemoryMappedViewAccessor view,ulong cursor){
   uint tick=unchecked((uint)cursor);
   uint delta=unchecked(tick-(uint)ndsCursor);
   if((cursor>>32)!=(ndsCursor>>32)||delta>3600||previousPad<0){
    previousPad=-1;extensionFrame=null;delta=0;
   }
   if(inputHistory==null)inputHistory=new ushort[3601];
   uint frame=0;
   // Store newest first. A stale or overwritten record invalidates the batch.
   for(uint back=0;back<Math.Max(1u,delta);back++){
    uint serial=unchecked(tick-back);
    ulong value=view.ReadUInt64(16+8*(serial&4095));
    if((value>>48)!=(serial&65535))return;
    uint at=unchecked((uint)value);
    if(back==0)frame=at;
    else if(unchecked(at+back)!=frame)return;
    inputHistory[back+1]=(ushort)((value>>32)&8191);
   }
   if(previousSample.HasValue&&unchecked(previousSample.Value+delta)!=frame){
    previousPad=-1;delta=0;extensionFrame=null;
   }
   ndsCursor=cursor;
   inputCount=(int)delta;
   ndsSampleFrame=frame;
   palKeys=inputHistory[1];
  }
  static string[] AppendSides5(string[] rows,ulong packed){
   int[] values;
   if((packed>>60)==6){
    int[] radix={9,9,6,6,5,6,4,3,2,2,2,5,5,5};
    int[] order={0,1,3,4,6,8,2,7,5,9,10,11,12,13};
    values=new int[28];
    for(int side=0;side<2;side++){
     int word=(int)((packed>>(30*side))&0x3fffffff);
     for(int i=0;i<14;i++){
      values[14*side+order[i]]=word%radix[i];
      word/=radix[i];
     }
     if(word!=0)return rows;
    }
   }else if((packed>>50)==0x1535){
    int[] shifts={0,4,20,8,11,24,14,22,17}, masks={15,15,3,7,7,1,7,3,7};
    values=new int[18];
    for(int i=0;i<18;i++)values[i]=(int)((packed>>(25*(i/9)+shifts[i%9]))&(ulong)masks[i%9]);
   }else return rows;
   Array.Resize(ref rows,rows.Length+1);
   rows[rows.Length-1]="side-status "+String.Join(" ",values);
   return rows;
  }
  internal void UpdateNdsTeam(string[] rows,System.Diagnostics.Process game){
   int pid=game==null||game.HasExited?0:game.Id;
   if(pid!=ndsSamplePid){previousPad=-1;ndsSampleFrame=null;extensionFrame=null;ndsSamplePid=pid;ndsCursor=0;}
   inputCount=0;
   previousSample=ndsSampleFrame;
   ndsSampleFrame=null;
   palKeys=0;
   bool battle5=generation==5&&rows!=null&&Array.Exists(rows,line=>line!=null&&line.StartsWith("active5 ",StringComparison.Ordinal));
   if(pid!=0&&(battle5||ndsPad||running.Count!=0)&&rows!=null&&rows.Length>=10&&!String.IsNullOrEmpty(rows[0])){
    try{
     using(var shared=MemoryMappedFile.OpenExisting("PokeRNGPilot.NDS."+pid,MemoryMappedFileRights.Read))
     using(var view=shared.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)){
      if(battle5&&view.Capacity>=8200*8)rows=AppendSides5(rows,view.ReadUInt64(8199*8));
      if(ndsPad||running.Count!=0){
       ulong sample=view.ReadUInt64(0);
       ulong cursor=view.Capacity>=4098*8?view.ReadUInt64(8):0;
       if((cursor>>48)==0x4454)ReadNdsHistory(view,cursor);
       else if((sample>>48)==0x4453){
        ndsCursor=0;
        ndsSampleFrame=unchecked((uint)sample);
        palKeys=(int)((sample>>32)&8191);
        if(palKeys!=0)lastInput=Environment.TickCount;
       }
      }
     }
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   UpdateTeam(rows);
   if(!ndsSampleFrame.HasValue){previousPad=-1;return;}
   if(ndsCursor==0&&previousSample.HasValue&&ndsSampleFrame.Value<previousSample.Value)previousPad=-1;
   if(inputCount==0)HandlePad(palKeys);
   else for(int i=inputCount;i>0;i--)HandlePad(inputHistory[i]);
  }
  internal bool HasExtensionTimers{get{return running.Count!=0;}}
  uint? extensionFrame;
  int extensionTime;
  void AdvanceExtensions(string header,int now){
   bool gameInput=gbaPad&&(hoenn||kanto);
   if(running.Count==0&&!gameInput){extensionFrame=null;return;}
   var fields=(header??"").Split(' ');
   uint frame;
   int column=CubeStats&&fields.Length>=6?1:fields.Length==8?0:fields.Length==6?1:-1;
   int ctrKeys=0;
   if(generation>=6){
    if(fields.Length!=3||fields[0]!="hid"||!uint.TryParse(fields[1],out frame)||
       !int.TryParse(fields[2],out ctrKeys)||ctrKeys<0||ctrKeys>8191){
     if(extensionFrame.HasValue)foreach(var ext in running)ext.Dispatch("frames:0:-1:0");
     extensionFrame=null;return;
    }
   }else if(generation==4||generation==5){
    if(!ndsSampleFrame.HasValue){
     if(extensionFrame.HasValue)foreach(var ext in running)ext.Dispatch("frames:0:-1:0");
     extensionFrame=null;return;
    }
    frame=ndsSampleFrame.Value;
   }else if(column<0||!uint.TryParse(fields[column],out frame)){extensionFrame=null;return;}
   uint delta=extensionFrame.HasValue&&frame>extensionFrame.Value?frame-extensionFrame.Value:0;
   bool resetInput=!extensionFrame.HasValue||frame<extensionFrame.Value||delta>3600;
   int ms=unchecked(now-extensionTime);
   extensionFrame=frame;extensionTime=now;
   if(gameInput){
    if(resetInput){previousPad=-1;ClearPadStat();}
    if(inputCount==0||resetInput)AdvanceGbaPad(palKeys,(int)Math.Min(delta,150u));
    else for(int i=inputCount;i>0;i--)AdvanceGbaPad(inputHistory[i],1);
    if(running.Count==0)return;
   }
   // A rewind or large discontinuity starts a new sample, never replay a whole save.
   if(delta>3600)delta=0;
   var party=ExtensionParty();
   do{
    int chunk=(int)Math.Min(delta,60u);
    int keys=generation>=6?ctrKeys:palKeys;
    // The 3DS RPC sample is a snapshot, not a history of the entire polling interval.
    if(generation>=6&&delta>1&&ctrKeys!=0){
     keys=0;
     chunk=(int)Math.Min(delta-1,60u);
    }else if(inputCount>0&&delta>0&&delta<=inputCount){
     keys=inputHistory[delta];
     chunk=1;
     while(chunk<60&&chunk<delta&&inputHistory[delta-chunk]==keys)chunk++;
     if(keys!=0)lastInput=now;
    }
    int duration=resetInput?-1:delta==0?0:(int)((long)Math.Max(0,ms)*chunk/delta);
    string evt="frames:"+chunk+":"+duration+":"+keys+":"+(hoenn||kanto?1:0);
    foreach(var ext in running){
     ext.Tick(evt,party);
     if(!ext.live){ResolveActive();return;}
    }
    delta-=(uint)chunk;ms-=duration;
   }while(delta>0);
   Invalidate();
  }
  // Preserve the original 9 x 5 words, then battle positions and 9 detail records.
  string extensionBag,extensionBalls;
  int extensionOutcome=-1;
  const int MapWord=54+9*48, OutcomeWord=MapWord+377+108, PartyWords=OutcomeWord+1+9;
  void CopyInventory(int[] data){
   data[OutcomeWord]=extensionOutcome;
   if(trainerBits!=null)for(int i=0;i<trainerBits.Length;i++)data[MapWord+377+i]=trainerBits[i];
   int layout;
   if(lastLayout!=null&&int.TryParse(lastLayout.Substring(7),out layout)&&layout>0&&layout<1024)data[MapWord]=layout|(playerTile<<10);
   long[] quantities;
   if(extensionBalls!=null&&Numbers(extensionBalls.Substring(6).Split(' '),out quantities)&&quantities.Length==12)
    for(int i=0;i<12;i++)if(quantities[i]>0&&quantities[i]<=999)data[MapWord+i+1]=(int)quantities[i];
   if(extensionBag==null||!Numbers(extensionBag.Substring(4).Split(' '),out quantities)||quantities.Length%2!=0)return;
   for(int i=0;i<quantities.Length;i+=2){
    long id=quantities[i],qty=quantities[i+1];
    if(id>12&&id<=376&&qty>0&&qty<=999)data[MapWord+(int)id]=(int)qty;
   }
  }
  int[] ExtensionParty(){
   int[] data=new int[PartyWords];
   data[OutcomeWord]=-1;
   if(hoenn||kanto)CopyInventory(data);
   data[45]=lead+1;data[46]=partner+1;data[47]=thirdPartner+1;
   data[48]=pick+1;data[49]=opposingTrainer;data[50]=enemyLeft;data[51]=enemyRight;
   // Pack optional step data above the 16-bit trainer ID, without extending the native snapshot.
   if(repelSteps>0&&opposingTrainer>=0&&opposingTrainer<=65535){
    data[49]|=(repelSteps<<16)|(repelDuration<<24);
   }
   // Keep the viewed slot in the low byte. Only the GBA overlay uses the upper bytes.
   if((hoenn||kanto)&&gbaPad&&pick>=6&&ViewedMember!=null&&page==ViewPage.Home&&padStat>=0&&Identity(ViewedMember)==padOwner)
    data[48]|=((padStat+1)<<8)|(padFrames<<11)|(Math.Min(Width,4095)<<19);
   else if((hoenn||kanto)&&gbaPad&&pick>=6&&ViewedMember!=null&&page==ViewPage.Home&&lastPadOwner==Identity(ViewedMember))
    data[48]|=(7<<8)|((lastPadStat+1)<<11);
   // Low byte is generation. The upper bytes carry the validated trainer roster for PilotParty.
   data[52]=mask;data[53]=generation|(kanto?1<<24:0);
   List<int[]> roster;
   if(opposingTrainer>0&&trainerTeams.TryGetValue(opposingTrainer,out roster)&&roster.Count<=6)
    data[53]|=(roster.Count<<8)|((fallenSlots&63)<<16);
   for(int i=0;i<9;i++){
    var s=slots[i];if(s==null)continue;
    data[i*5]=int.Parse(stats[s[0]-1].Split()[0]);data[i*5+1]=(int)s[2];
    data[i*5+2]=(int)s[10];data[i*5+3]=(int)s[4];data[i*5+4]=unchecked((int)s[1]);
    int offset=54+i*48;
    for(int j=0;j<Math.Min(32,s.Length);j++)data[offset+j]=unchecked((int)s[j]);
    data[offset+22]=s.Length>22&&s[22]>=0&&s[22]<25?(int)s[22]:(int)(s[1]%25);
    bool stages=s.Length==40||s.Length==41;
    for(int j=0;j<7;j++)data[offset+32+j]=stages?(int)s[32+j]:6;
    int raw=s.Length>=33?(int)s[stages?39:32]:0;
    int condition=Status(s);
    data[offset+39]=raw==128&&generation<=4?6:condition==6?0:condition==0?0:condition==1?5:condition==2?1:condition==3?4:condition==4?3:2;
    var meta=MemberData(s);
    data[offset+40]=meta[2];data[offset+41]=meta[3];
    data[offset+42]=EffectiveAbility(s);
    data[offset+43]=IsShiny(s)?1:0;
    data[offset+44]=generation<=4&&raw>0&&raw<8?raw:0;
    long remaining;
    if(Experience(s,out remaining)>=0&&s[2]<100){
     var curve=growth[growth[0][meta[0]]];
     data[offset+45]=(int)(s[31]-curve[s[2]]);
     data[offset+46]=curve[s[2]+1]-curve[s[2]];
    }
    data[OutcomeWord+1+i]=MonGender(s);
    data[offset+47]=ds?(meta[4]==s[11]?0:meta[5]==s[11]?1:2):(int)s[11];
   }
   return data;
  }
  string extensionDirectory,directoryBranch,rivalName,directoryRival;
  string referenceData;
  string ExtensionReference(){
   if(referenceData!=null)return referenceData;
   var text=new StringBuilder("@reference:");
   foreach(string path in new[]{Asset("api3.gz"),Asset("api"+gameGroup+".gz")}){
    if(!File.Exists(path))continue;
    using(var zip=new System.IO.Compression.GZipStream(File.OpenRead(path),System.IO.Compression.CompressionMode.Decompress))
    using(var reader=new StreamReader(zip))text.Append(reader.ReadToEnd());
   }
   if(!UI.English){
    if(book==null)book=new DexBook(dexVersion,stats);
    foreach(var pair in book.slot)
     text.Append("LP").Append(pair.Value).Append(' ').Append(species[pair.Key-1]).Append('\n');
    foreach(string kind in new[]{"M","A"}){
     int count=kind=="M"?354:77;
     for(int id=1;id<=count;id++){
      string description;
      text.Append("L").Append(kind).Append(id).Append(' ').Append(kind=="M"?moves[id]:abilities[id-1]);
      if(book.text.TryGetValue(kind+id,out description))text.Append('\t').Append(description);
      text.Append('\n');
     }
    }
   }
   return referenceData=text.ToString();
  }
  string TrainerDirectory(){
   if(extensionDirectory!=null&&directoryBranch==rivalBranch&&directoryRival==rivalName)return extensionDirectory;
   ReadRoutes();ReadMachines();
   var text=new StringBuilder("@catalog:");
   var ids=new Dictionary<int,int>();
   for(int i=0;i<stats.Length;i++)if(stats[i]!="0")ids[int.Parse(stats[i].Split()[0])]=i+1;
   foreach(var machine in machineList)text.Append(machine.code).Append(' ').Append(machine.move).Append('\n');
   var rewards=GymMachines();
   text.Append("G");
   for(int i=0;i<rewards.GetLength(0);i++)text.Append(' ').Append(rewards[i,0]);
   text.Append('\n');
   var english=UI.English?items:File.ReadAllLines(Asset("items3_en.txt"));
   for(int i=0;i<items.Length&&i<english.Length;i++)
    text.Append("N ").Append(i).Append(' ').Append(items[i]).Append('\t').Append(english[i]).Append('\n');
   var rivals=new HashSet<int>();
   foreach(var route in routes){
    if(DarkLayout(route.layout))text.Append("DARK ").Append(route.layout).Append('\n');
    foreach(var e in route.entries)if(e[0]=="T"&&e[4]!=""&&e[5]!="")
     text.Append("TILE ").Append(route.layout).Append(' ').Append(e[4]).Append(' ').Append(e[5]).Append(' ').Append(e[2]).Append('\n');
    text.Append("R ").Append(route.layout);
    foreach(var entry in route.entries)if(entry[0]=="T"){
     if(kanto&&entry[8]!="")rivals.Add(int.Parse(entry[2]));
     if(CountTrainer(entry))text.Append(' ').Append(entry[2]);
    }
    text.Append('\n');
   }
   foreach(var pair in trainerTeams){
    int[] profile;
    if(!trainerProfiles.TryGetValue(pair.Key,out profile))continue;
    string[] identity;
    if(trainerIdentities.TryGetValue(pair.Key,out identity)){
     text.Append("I ").Append(pair.Key).Append(' ').Append(String.Join("\t",identity,1,4)).Append('\t')
      .Append(rivals.Contains(pair.Key)?rivalName:identity[5]).Append('\n');
    }
    text.Append("T ").Append(String.Join(" ",profile));
    foreach(var member in pair.Value){
     int slot;
     if(!ids.TryGetValue(member[1],out slot))continue;
     text.Append('|').Append(slot);
     for(int j=2;j<member.Length;j++)text.Append(' ').Append(member[j]);
    }
    text.Append('\n');
   }
   directoryBranch=rivalBranch;directoryRival=rivalName;
   return extensionDirectory=text.ToString();
  }
  void UpdateExtensions(){
   if(extensions.Count==0)return;
   var data=ExtensionParty();
   foreach(var ext in running){
    if(!ext.live){ResolveActive();break;}
    bool battle=slots[6]!=null;
    if(hoenn||kanto){
     if(!ext.referenceLoaded)ext.SetReference(ExtensionReference());
     ext.SetDirectory(TrainerDirectory());
    }
    ext.Tick("afterProgramDataUpdate",data);
    if(ext.fighting!=battle)ext.Tick(battle?"afterBattleBegins":"afterBattleEnds",data);
    if(battle)ext.Tick("afterBattleDataUpdate",data);
    ext.fighting=battle;
    if(!ext.live){ResolveActive();break;}
   }
  }
  static string PreviousExtension(string path){return path+".previous";}
  static string InstalledFingerprint(string path){
   if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(UI.T("无法更新链接文件。","Cannot update a linked file."));
   using(var stream=File.OpenRead(path))
   using(var hash=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(stream));
  }
  static bool ExtensionPicture(string name){
   switch(Path.GetExtension(name).ToLowerInvariant()){
    case ".png":case ".gif":case ".jpg":case ".jpeg":case ".bmp":return true;
   }
   return false;
  }
  static void CheckInstallFolder(string folder){
   for(var dir=new DirectoryInfo(folder);dir!=null;dir=dir.Parent)
    if(dir.Exists&&(dir.Attributes&FileAttributes.ReparsePoint)!=0)
     throw new IOException(UI.T("无法安装到链接目录。","Cannot install into a linked directory."));
  }
  static Uri ExtensionRepository(string input,string branch){
   string repo=input.Trim().TrimEnd('/');
   const string github="https://github.com/";
   if(repo.StartsWith(github,StringComparison.OrdinalIgnoreCase))repo=repo.Substring(github.Length);
   if(repo.EndsWith(".git",StringComparison.OrdinalIgnoreCase))repo=repo.Substring(0,repo.Length-4);
   if(!System.Text.RegularExpressions.Regex.IsMatch(repo,@"\A[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9_.-]{1,100}\z")||
      repo.EndsWith("/.")||repo.EndsWith("/.."))
    throw new ArgumentException(UI.T("请填写 GitHub 仓库地址或 作者/仓库名。","Enter a GitHub repository URL or owner/repo."));
   branch=branch.Trim();
   if(branch.Length==0)branch="main";
   if(branch.Length>200||branch.Contains("..")||!System.Text.RegularExpressions.Regex.IsMatch(branch,@"\A[A-Za-z0-9_-][A-Za-z0-9_.-]*(/[A-Za-z0-9_-][A-Za-z0-9_.-]*)*\z"))
    throw new ArgumentException(UI.T("请检查分支名称。","Check the branch name."));
   return new Uri("https://codeload.github.com/"+repo+"/zip/refs/heads/"+branch);
  }
  static Uri ReleaseUri(string repo){
   var parts=ExtensionRepository(repo,"main").Segments;
   return new Uri("https://api.github.com/repos/"+parts[1]+parts[2]+"releases/latest");
  }
  static string FetchRelease(Uri url,System.Threading.CancellationToken token){
   var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
   request.UserAgent="PokeRNGPilot";request.AllowAutoRedirect=false;
   request.Timeout=15000;request.ReadWriteTimeout=10000;
   using(token.Register(request.Abort))
   using(var response=(System.Net.HttpWebResponse)request.GetResponse()){
    if(response.StatusCode!=System.Net.HttpStatusCode.OK)throw new IOException(response.StatusDescription);
    using(var stream=response.GetResponseStream())
    using(var buffer=new MemoryStream()){
     byte[] chunk=new byte[8192];int count;
     while((count=stream.Read(chunk,0,chunk.Length))>0){
      if(buffer.Length+count>524288)throw new IOException(UI.T("版本信息过大。","Release metadata too large."));
      buffer.Write(chunk,0,count);
     }
     return Encoding.UTF8.GetString(buffer.ToArray());
    }
   }
  }
  static Dictionary<string,byte[]> ReadExtensionResponse(Stream input){return ReadRepositoryPackage(input,null);}
  static Dictionary<string,byte[]> ReadRepositoryPackage(Stream input,string[] request){
   using(var buffer=new MemoryStream()){
    byte[] chunk=new byte[65536];
    int size;
    while((size=input.Read(chunk,0,chunk.Length))>0){
     if(buffer.Length+size>16777216)throw new IOException(UI.T("扩展压缩包不能超过 16 MB。","Archive exceeds 16 MB."));
     buffer.Write(chunk,0,size);
    }
    buffer.Position=0;
    return ParseExtensionZip(buffer,request);
   }
  }
  static Dictionary<string,byte[]> DownloadExtension(Uri url,System.Threading.CancellationToken token,string[] filters){
   var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
   request.UserAgent="PokeRNGPilot";
   request.AllowAutoRedirect=false;
   request.Timeout=30000;request.ReadWriteTimeout=15000;
   using(token.Register(request.Abort)){
    token.ThrowIfCancellationRequested();
    using(var response=(System.Net.HttpWebResponse)request.GetResponse()){
     if(response.StatusCode!=System.Net.HttpStatusCode.OK)throw new IOException(response.StatusDescription);
     using(var body=response.GetResponseStream())return ReadRepositoryPackage(body,filters);
    }
   }
  }
  static bool ExcludedEntry(string path,string[] request){
   if(request==null)return false;
   string[] parts=path.Split('/');
   for(int i=0;i<parts.Length;i++){
    if(parts[i].Length==0)continue;
    foreach(string filter in request[i==parts.Length-1?3:2].Split('\t'))
     if(String.Equals(filter,parts[i],StringComparison.OrdinalIgnoreCase))return true;
   }
   return false;
  }
  Form BuildRepositoryForm(){
   var dialog=new Form{Text=UI.T("从 GitHub 导入扩展","Import from GitHub"),StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(456,194),BackColor=BackColor,ForeColor=PanelColor("FFFFFF"),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
   var repo=new TextBox{Name="Repository",MaxLength=250};
   var branch=new TextBox{Name="Branch",Text="main",MaxLength=200};
   var go=new Button{Name="Preview",Text=UI.T("下载并预览","Preview"),FlatStyle=FlatStyle.Flat,BackColor=PanelColor("FFE464"),ForeColor=BackColor};
   var cancel=new Button{Text=UI.T("取消","Cancel"),DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
   var caption=new Label{Text=UI.T("GitHub 仓库地址或 作者/仓库名","GitHub URL or owner/repo")};
   var refLabel=new Label{Text=UI.T("分支","Branch")};
   var status=new Label{Name="Status",Text=UI.T("确认文件清单后才会安装。","Review the files before installing."),AutoEllipsis=true};
   caption.SetBounds(16,14,296,22);refLabel.SetBounds(326,14,114,22);
   repo.SetBounds(16,40,296,26);branch.SetBounds(326,40,114,26);
   status.SetBounds(16,80,424,48);
   cancel.SetBounds(202,144,106,34);go.SetBounds(320,144,120,34);
   dialog.Controls.AddRange(new Control[]{repo,branch,caption,refLabel,status,cancel,go});
   dialog.AcceptButton=go;dialog.CancelButton=cancel;
   var stop=new System.Threading.CancellationTokenSource();
   dialog.FormClosed+=(o,e)=>stop.Cancel();
   dialog.Disposed+=(o,e)=>stop.Dispose();
   go.Click+=async(o,e)=>{
    var token=stop.Token;
    try{
     Uri url=ExtensionRepository(repo.Text,branch.Text);
     go.Enabled=repo.Enabled=branch.Enabled=false;
     status.Text=UI.T("正在下载并检查扩展包…","Downloading and checking package…");
     var filters=dialog.Tag as string[];
     if(filters!=null&&(repo.Text!=filters[0]||branch.Text!=filters[1]))filters=null;
     var files=await System.Threading.Tasks.Task.Run(()=>DownloadExtension(url,token,filters));
     if(token.IsCancellationRequested||dialog.IsDisposed)return;
     dialog.Tag=files;dialog.DialogResult=DialogResult.OK;
    }catch(Exception error){
     if(dialog.IsDisposed||token.IsCancellationRequested)return;
     status.Text=error.Message;
     go.Enabled=repo.Enabled=branch.Enabled=true;
    }
   };
   return dialog;
  }
  static Dictionary<string,byte[]> ReadExtensionZip(string path){
   using(var stream=File.OpenRead(path))return ParseExtensionZip(stream,null);
  }
  static Dictionary<string,byte[]> ParseExtensionZip(Stream stream,string[] request){
    if(stream.Length>16777216)throw new IOException(UI.T("扩展压缩包不能超过 16 MB。","Archive exceeds 16 MB."));
    using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
     var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
     string prefix=null;
     int count=0;
     long total=0;
     foreach(var entry in zip.Entries){
      if(ExcludedEntry(entry.FullName,request))continue;
      if(!entry.FullName.EndsWith(".lua",StringComparison.OrdinalIgnoreCase))continue;
      string folder=entry.FullName.Substring(0,entry.FullName.LastIndexOf('/')+1);
      if(prefix==null)prefix=folder;
      while(!folder.StartsWith(prefix,StringComparison.Ordinal))
       prefix=prefix.Length<2?String.Empty:prefix.Substring(0,prefix.LastIndexOf('/',prefix.Length-2)+1);
      if(++count>32)throw new IOException(UI.T("包内脚本超过 32 个。","More than 32 scripts."));
     }
     if(count==0)throw new IOException(UI.T("包内没有 Lua 脚本。","No Lua script in archive."));
     foreach(var entry in zip.Entries){
      if(ExcludedEntry(entry.FullName,request))continue;
      bool lua=entry.FullName.EndsWith(".lua",StringComparison.OrdinalIgnoreCase);
      if(!lua&&(!entry.FullName.StartsWith(prefix,StringComparison.Ordinal)||!ExtensionPicture(entry.FullName)))continue;
      foreach(string part in entry.FullName.Split('/')){
       if(String.IsNullOrWhiteSpace(part)||part.EndsWith(".")||part.EndsWith(" ")||
          part.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
          System.Text.RegularExpressions.Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM\d|LPT\d) *(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        throw new IOException(UI.T("扩展路径无效。","Invalid extension path."));
      }
      string name=lua?entry.Name:entry.FullName.Substring(prefix.Length).Replace('/','\\');
      if(files.ContainsKey(name))throw new IOException(UI.T("包内文件重名。","Duplicate file name.")+" "+name);
      if(entry.Length<1||entry.Length>(lua?262144:8388608)||(total+=entry.Length)>33554432||files.Count>=2048)
       throw new IOException(UI.T("扩展文件为空或超出大小限制。","Empty file or extension size limit exceeded.")+" "+name);
      using(var reader=new BinaryReader(entry.Open())){
       byte[] bytes=reader.ReadBytes((int)entry.Length);
       if(bytes.Length!=entry.Length||reader.BaseStream.ReadByte()!=-1)throw new InvalidDataException();
       if(lua)TrackerExtension.ValidateSource(bytes);
       else using(var data=new MemoryStream(bytes))
       using(var image=Image.FromStream(data,false,true)){
        if(image.Width>4096||image.Height>4096||image.Width*image.Height>4194304)throw new InvalidDataException(name);
       }
       files.Add(name,bytes);
      }
     }
     return files;
    }
  }
  static byte[] ExtensionBytes(string path){
   var info=new FileInfo(path);
   if(!info.Exists||(info.Attributes&FileAttributes.ReparsePoint)!=0)
    throw new IOException(UI.T("找不到脚本或文件是链接。","Missing script or symbolic link."));
   if(info.Length==0||info.Length>262144)throw new IOException(UI.T("请选择非空且不超过 256 KB 的脚本。","Select a nonempty script up to 256 KB."));
   return File.ReadAllBytes(path);
  }
  static void InstallScript(string path,byte[] source,string expected){
   if(!String.Equals(Path.GetExtension(path),".lua",StringComparison.OrdinalIgnoreCase)||String.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path)))
    throw new IOException(UI.T("请选择 Lua 文件。","Select a Lua file."));
   TrackerExtension.ValidateSource(source);
   WriteExtensionFile(path,source,expected);
  }
  static void WriteExtensionFile(string path,byte[] source,string expected){
   string folder=Path.GetDirectoryName(path),backup=PreviousExtension(path);
   Directory.CreateDirectory(folder);
   if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0||
      (File.Exists(backup)&&(File.GetAttributes(backup)&FileAttributes.ReparsePoint)!=0))
    throw new IOException(UI.T("无法更新链接目录或文件。","Cannot update a linked folder or file."));
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllBytes(temp,source);
    if(expected==null){File.Move(temp,path);return;}
    if(!File.Exists(path)||InstalledFingerprint(path)!=expected)
     throw new IOException(UI.T("文件已更改，请重新选择。","The file changed. Select it again."));
    if(Fingerprint(source)==expected)throw new IOException(UI.T("已安装相同版本。","Already installed."));
    File.Replace(temp,path,backup);
   }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  void ReplaceExtension(string path,byte[] source,string expected){
   ReplaceScripts(new[]{path},new[]{source},new[]{expected});
  }
  static void InstallBatch(string[] paths,byte[][] sources,string[] hashes){
   var rollback=new Stack<Action>();
   var temporary=new List<string>();
   try{
    for(int i=0;i<paths.Length;i++){
     string path=paths[i],backup=PreviousExtension(path),expected=hashes[i];
     CheckInstallFolder(Path.GetDirectoryName(path));
     if(expected!=null&&File.Exists(backup)){
      string saved=backup+"."+Guid.NewGuid().ToString("N")+".tmp";
      if((File.GetAttributes(backup)&FileAttributes.ReparsePoint)!=0)throw new IOException(backup);
      File.Move(backup,saved);
      temporary.Add(saved);
      rollback.Push(()=>File.Move(saved,backup));
     }
     if(ExtensionPicture(path))WriteExtensionFile(path,sources[i],expected);
     else InstallScript(path,sources[i],expected);
     string installed=Fingerprint(sources[i]);
     rollback.Push(()=>{
      if(InstalledFingerprint(path)!=installed)throw new IOException(path);
      if(expected==null)File.Delete(path);else File.Replace(backup,path,null);
     });
    }
   }catch(Exception failure){
    var errors=new List<Exception>{failure};
    while(rollback.Count>0)try{rollback.Pop()();}catch(Exception ex){errors.Add(ex);}
    if(errors.Count>1)throw new AggregateException(errors);
    throw;
   }
   foreach(string saved in temporary)try{File.Delete(saved);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  void ReplaceScripts(string[] paths,byte[][] sources,string[] hashes){
   var next=new List<string>(allowedExtensions);
   foreach(string path in paths){
    string file=Path.GetFileName(path);
    next.RemoveAll(x=>x.StartsWith(file+" ",StringComparison.OrdinalIgnoreCase));
   }
   bool changed=next.Count!=allowedExtensions.Count;
   if(changed)Atomic(ExtensionConfig,Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,next)));
   try{InstallBatch(paths,sources,hashes);}
   catch{
    if(changed)Atomic(ExtensionConfig,Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,allowedExtensions)));
    throw;
   }
   allowedExtensions.Clear();allowedExtensions.AddRange(next);
   var removed=new List<TrackerExtension>();
   foreach(string path in paths){
    TrackerExtension old;
    if(extensions.TryGetValue(path,out old)){extensions.Remove(path);removed.Add(old);}
   }
   if(removed.Count>0)ResolveActive();
   foreach(var old in removed)old.Dispose();
   if(Array.Exists(paths,ExtensionPicture))foreach(var ext in extensions.Values)ext.ClearImages();
   Invalidate();
  }
  void ShowExtensions(){
   using(var form=BuildExtensionForm())form.ShowDialog(this);
  }
  List<string> ReleaseCandidates(){
   var result=new List<string>();
   foreach(var pair in extensions){
    var ext=pair.Value;
    if(ext.CanUpdate&&ext.versionCheck&&ext.updateRepo!=null&&ext.repository==null)result.Add(pair.Key);
   }
   result.Sort(StringComparer.OrdinalIgnoreCase);
   return result;
  }
  string QueueRelease(string path,TrackerExtension expected,string body){
   TrackerExtension ext;
   if(!extensions.TryGetValue(path,out ext)||ext!=expected||!ext.CanUpdate||ext.repository!=null)return "skip";
   string result=ext.CheckRelease(body);
   if(result!="new")return result=="current"?result:"invalid";
   if(ext.repository==null)ext.RequestUpdate();
   return ext.started&&ext.repository!=null?"pending":"invalid";
  }
  Form BuildExtensionForm(){
   var form=new Form{Text=UI.T("战斗面板扩展","Tracker extensions"),StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(562,410),BackColor=BackColor,ForeColor=PanelColor("FFFFFF"),MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
   var timer=new Timer{Interval=250};
   var textFont=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel);
   var titleFont=new Font(textFont,FontStyle.Bold);
   form.Font=textFont;
   form.Disposed+=(s,e)=>{timer.Dispose();titleFont.Dispose();textFont.Dispose();};
   form.Shown+=(s,e)=>timer.Start();
   var list=new ListBox{BackColor=PanelColor("212123"),ForeColor=form.ForeColor,BorderStyle=BorderStyle.None,IntegralHeight=false};
   var header=new Label{Font=titleFont,UseMnemonic=false,ForeColor=PanelColor("FFE464"),AutoEllipsis=true};
   var output=new RichTextBox{DetectUrls=false,Multiline=true,ReadOnly=true,BackColor=form.BackColor,ForeColor=form.ForeColor,BorderStyle=BorderStyle.None,ScrollBars=RichTextBoxScrollBars.Vertical};
   var state=new Label{TextAlign=ContentAlignment.MiddleRight,ForeColor=PanelColor("FFFFFF")};
   var credits=new Label{UseMnemonic=false,ForeColor=PanelColor("FFFFFF"),AutoEllipsis=true};
   var options=new Button{Text=UI.T("选项","Options"),FlatStyle=FlatStyle.Flat};
   var toggle=new Button{FlatStyle=FlatStyle.Flat};
   var folder=new Button{Text=UI.T("打开扩展目录","Open folder"),FlatStyle=FlatStyle.Flat};
   var import=new Button{Name="ImportExtension",Text=UI.T("导入或更新…","Import / update…"),FlatStyle=FlatStyle.Flat};
   var batch=new Button{Name="CheckExtensions",Text=UI.T("检查全部更新…","Check all updates…"),FlatStyle=FlatStyle.Flat};
   var update=new Button{Name="UpdateExtension",Text=UI.T("请求更新…","Request update…"),FlatStyle=FlatStyle.Flat};
   var online=new Button{Name="RepositoryExtension",Text=UI.T("从 GitHub 导入…","From GitHub…"),FlatStyle=FlatStyle.Flat};
   var revert=new Button{Name="RestoreExtension",Text=UI.T("恢复上一版","Restore prior"),FlatStyle=FlatStyle.Flat};
   list.HorizontalScrollbar=true;
   toggle.BackColor=PanelColor("FFE464");toggle.ForeColor=form.BackColor;
   toggle.FlatAppearance.BorderSize=0;
   foreach(var button in new[]{folder,options,import,online,update,batch,revert})button.FlatAppearance.BorderColor=PanelColor("97979C");
   state.SetBounds(456,14,92,24);header.TextAlign=ContentAlignment.MiddleLeft;
   list.SetBounds(14,14,160,202);batch.SetBounds(14,230,160,34);header.SetBounds(190,14,262,24);credits.SetBounds(190,40,358,24);
   output.SetBounds(190,72,358,236);update.SetBounds(190,318,358,34);
   import.SetBounds(14,274,160,34);online.SetBounds(14,318,160,34);folder.SetBounds(14,362,160,34);
   revert.SetBounds(190,362,124,34);options.SetBounds(326,362,104,34);toggle.SetBounds(442,362,106,34);
   form.Controls.AddRange(new Control[]{list,header,credits,output,folder,import,online,update,batch,revert,options,toggle,state});
   folder.Click+=(o,e)=>{try{Directory.CreateDirectory(ExtensionDir);System.Diagnostics.Process.Start("explorer.exe","\""+ExtensionDir+"\"");}catch(Exception ex){MessageBox.Show(form,ex.Message);}};
   if(Directory.Exists(ExtensionDir))foreach(var file in Directory.GetFiles(ExtensionDir,"*.lua"))list.Items.Add(Path.GetFileName(file));
   bool checking=false;
   Action render=()=>{
    string file=list.SelectedItem as string;
    online.Text=UI.T("从 GitHub 导入…","From GitHub…");
    batch.Visible=checking||update.Enabled;
    if(file==null)update.Visible=false;
    toggle.Enabled=file!=null;
    revert.Visible=file!=null&&File.Exists(PreviousExtension(Path.Combine(ExtensionDir,file)));
    if(file==null){
     header.Text=UI.T("没有已安装的扩展","No extensions installed");
     credits.Text=state.Text="";options.Visible=false;toggle.Text=UI.T("启用","Enable");
     output.Text=UI.T("选择「导入或更新」添加 Lua 文件。","Choose Import / update to add a Lua file.");
     return;
    }
    TrackerExtension ext;
    extensions.TryGetValue(Path.Combine(ExtensionDir,file??""),out ext);
    options.Visible=ext!=null&&ext.started&&ext.configurable;
    bool offerUpdate=ext!=null&&ext.CanUpdate&&ext.repository==null;
    update.Visible=offerUpdate&&!checking;
    update.Text=offerUpdate&&ext.versionCheck&&ext.updateRepo!=null?UI.T("检查更新…","Check for updates…"):UI.T("请求更新…","Request update…");
    credits.Text=ext==null?"":UI.T("作者  ","By  ")+(String.IsNullOrEmpty(ext.author)?"—":ext.author)+"       "+UI.T("版本  ","Version  ")+(String.IsNullOrEmpty(ext.version)?"—":ext.version);
    header.Text=(ext!=null&&!String.IsNullOrWhiteSpace(ext.title)?ext.title:file=="BattleHP.lua"?UI.T("双方 HP 变化","HP history"):file);
    state.Text=(ext==null?UI.T("未启用","Disabled"):ext.started?UI.T("运行中","Active"):UI.T("已停止","Stopped"));
    toggle.Text=ext==null?UI.T("启用","Enable"):UI.T("停用","Disable");
    string message=ext==null?UI.T("仅启用可信的 Lua 文件。脚本更新后需重新启用。","Enable only trusted Lua files. Re-enable after updates."):ext.started?ext.status:ext.error;
    if(ext!=null&&ext.settingsError.Length>0)message=UI.T("扩展设置读写失败  ","Extension settings error  ")+ext.settingsError+"\n\n"+message;
    if(ext!=null&&ext.requires.Length>0)message=UI.T("依赖  ","Requires  ")+String.Join(", ",ext.requires)+"\n\n"+message;
    if(ext!=null&&!String.IsNullOrEmpty(ext.description))message=ext.description+"\n\n"+message;
    if(ext!=null&&ext.started&&ext.repository!=null){
     online.Text=UI.T("查看安装请求…","Review request…");
     message=UI.T("待确认的扩展来源  ","Requested repository  ")+ext.repository[0]+"\n"+UI.T("分支  ","Branch  ")+ext.repository[1]+"\n\n"+message;
    }
    message=message.Replace("\r","").Replace("\n",Environment.NewLine);
    if(output.Text!=message.Replace(Environment.NewLine,"\n"))output.Text=message;
   };
   Action<Dictionary<string,byte[]>> preview=package=>{
    var paths=new List<string>();
    var sources=new List<byte[]>();
    var hashes=new List<string>();
    var summary=new StringBuilder();
    int pictures=0;
    foreach(var item in package){
     string name=item.Key;
     foreach(string existing in list.Items)if(String.Equals(existing,name,StringComparison.OrdinalIgnoreCase)){name=existing;break;}
     string destination=Path.Combine(ExtensionDir,name);
     CheckInstallFolder(Path.GetDirectoryName(destination));
     string hash=File.Exists(destination)?InstalledFingerprint(destination):null;
     if(hash==Fingerprint(item.Value))continue;
     paths.Add(destination);sources.Add(item.Value);hashes.Add(hash);
     if(ExtensionPicture(name)){pictures++;continue;}
     summary.AppendLine((hash==null?UI.T("新增  ","Add  "):UI.T("更新  ","Update  "))+name);
    }
    if(paths.Count==0){MessageBox.Show(form,UI.T("已安装相同版本。","Already installed."),form.Text);return;}
    if(pictures>0)summary.AppendLine(UI.T("新增或更新图片  ","Images to install or update  ")+pictures);
    summary.AppendLine(UI.T("保留设置。请确认来源后手动启用脚本。","Settings are kept. Enable trusted scripts manually."));
    if(MessageBox.Show(form,summary.ToString(),form.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
    ReplaceScripts(paths.ToArray(),sources.ToArray(),hashes.ToArray());
    string first=null;
    foreach(string installed in paths){
     if(ExtensionPicture(installed))continue;
     string label=Path.GetFileName(installed);
     if(first==null)first=label;
     if(!list.Items.Contains(label))list.Items.Add(label);
    }
    if(first!=null)list.SelectedItem=first;
    render();return;
   };
   var cancelCheck=new System.Threading.CancellationTokenSource();
   form.Disposed+=(o,e)=>{cancelCheck.Cancel();cancelCheck.Dispose();};
   System.Threading.CancellationTokenSource batchStop=null;
   batch.Click+=async(o,e)=>{
    if(checking){batchStop.Cancel();return;}
    var paths=ReleaseCandidates();
    if(paths.Count==0){
     MessageBox.Show(form,UI.T("没有可检查的扩展。请先启用支持 GitHub 版本检查的扩展，或查看已有安装请求。","No releases to check. Enable an extension with GitHub version checks or review pending requests."),form.Text);
     return;
    }
    var plan=new Dictionary<string,TrackerExtension>();
    var sources=new StringBuilder();
    foreach(string path in paths){
     plan[path]=extensions[path];
     sources.AppendLine(Path.GetFileName(path)+"   "+plan[path].updateRepo);
    }
    if(MessageBox.Show(form,UI.T("检查以下扩展的 GitHub 发布版本？下载前可逐项确认。","Check these GitHub releases? Review each download separately.")+
       Environment.NewLine+sources,form.Text,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
    batchStop=System.Threading.CancellationTokenSource.CreateLinkedTokenSource(cancelCheck.Token);
    var token=batchStop.Token;
    var pending=new List<string>();
    var results=new StringBuilder();
    var releases=new Dictionary<Uri,string>();
    checking=true;update.Enabled=false;
    try{
     for(int i=0;i<paths.Count&&!token.IsCancellationRequested;i++){
      string path=paths[i];
      batch.Text=UI.T("取消 ","Cancel ")+(i+1)+"/"+paths.Count;
      string status;
      try{
       Uri url=ReleaseUri(plan[path].updateRepo);
       string body;
       if(!releases.TryGetValue(url,out body)){
        body=await System.Threading.Tasks.Task.Run(()=>FetchRelease(url,token));
        if(token.IsCancellationRequested||form.IsDisposed)return;
        releases[url]=body;
       }
       string result=QueueRelease(path,plan[path],body);
       if(result=="pending"){pending.Add(path);status=UI.T("待确认","Review");}
       else status=result=="current"?UI.T("已是最新","Current"):result=="skip"?UI.T("已跳过","Skipped"):UI.T("检查失败","Check failed");
      }catch(Exception ex){if(token.IsCancellationRequested)return;status=ex.Message;}
      results.AppendLine(Path.GetFileName(path)+"    "+status);
     }
     if(token.IsCancellationRequested||form.IsDisposed)return;
     if(pending.Count==0){MessageBox.Show(form,results.ToString(),form.Text);return;}
     if(MessageBox.Show(form,results+Environment.NewLine+UI.T("现在逐项查看安装请求？","Review installation requests now?"),form.Text,MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
     foreach(string path in pending){
      TrackerExtension ext;
      if(form.IsDisposed||token.IsCancellationRequested)return;
      if(!extensions.TryGetValue(path,out ext)||ext!=plan[path]||!ext.started||ext.repository==null)continue;
      int index=list.FindStringExact(Path.GetFileName(path));
      if(index<0)continue;
      list.SelectedIndex=index;render();online.PerformClick();
     }
    }finally{
     checking=false;batchStop.Dispose();batchStop=null;
     if(!form.IsDisposed){update.Enabled=true;batch.Text=UI.T("检查全部更新…","Check all updates…");render();}
    }
   };
   update.Click+=async(o,e)=>{
    TrackerExtension current;
    if(list.SelectedItem==null||!extensions.TryGetValue(Path.Combine(ExtensionDir,(string)list.SelectedItem),out current)||!current.CanUpdate)return;
    if(current.versionCheck&&current.updateRepo!=null){
     Uri url=ReleaseUri(current.updateRepo);
     if(MessageBox.Show(form,UI.T("从 GitHub 检查最新版本？","Check the latest release on GitHub?")+Environment.NewLine+url,form.Text,MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
     var token=cancelCheck.Token;
     try{
      update.Enabled=batch.Visible=false;
      string body=await System.Threading.Tasks.Task.Run(()=>FetchRelease(url,token));
      TrackerExtension selected;
      if(token.IsCancellationRequested||form.IsDisposed||list.SelectedItem==null||
         !extensions.TryGetValue(Path.Combine(ExtensionDir,(string)list.SelectedItem),out selected)||selected!=current||!current.CanUpdate)return;
      string result=current.CheckRelease(body);
      if(result=="current"){MessageBox.Show(form,UI.T("已是最新版本。","Already up to date."),form.Text);return;}
      if(result!="new")throw new IOException(UI.T("无法识别发布版本。","Could not identify the release version."));
     }catch(Exception ex){
      if(!token.IsCancellationRequested&&!form.IsDisposed)MessageBox.Show(form,ex.Message,form.Text);
      return;
     }finally{if(!form.IsDisposed){update.Enabled=true;render();}}
    }
    current.RequestUpdate();
    render();
    if(current.started&&current.repository!=null)online.PerformClick();
    else if(current.started)MessageBox.Show(form,UI.T("扩展没有提供有效的更新来源。","No valid update source was provided."),form.Text);
   };
   online.Click+=(o,e)=>{
    using(var dialog=BuildRepositoryForm()){
     dialog.Font=form.Font;
     TrackerExtension sender;
     extensions.TryGetValue(Path.Combine(ExtensionDir,list.SelectedItem as string??""),out sender);
     var request=sender!=null&&sender.started?sender.repository:null;
     if(request!=null){
      dialog.Tag=request;
      dialog.Controls["Repository"].Text=request[0];
      dialog.Controls["Branch"].Text=request[1];
      dialog.Controls["Status"].Text=UI.T("扩展请求下载，请先核对仓库地址和分支。","Requested by an extension. Check the repository and branch.");
     }
     if(dialog.ShowDialog(form)!=DialogResult.OK)return;
     try{
      var files=(Dictionary<string,byte[]>)dialog.Tag;
      preview(files);
     }
     catch(Exception error){MessageBox.Show(form,error.Message,form.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
   };
   Action<bool> install=undo=>{
    try{
     string file=list.SelectedItem as string,input;
     byte[] source=null;
     if(undo){
      if(file==null)return;
      input=PreviousExtension(Path.Combine(ExtensionDir,file));
     }else{
      using(var picker=new OpenFileDialog{Title=UI.T("导入或更新扩展","Import or update extension"),Filter="Lua / ZIP (*.lua, *.zip)|*.lua;*.zip",CheckFileExists=true,RestoreDirectory=true}){
       if(picker.ShowDialog(form)!=DialogResult.OK)return;
       input=picker.FileName;
      }
      if(String.Equals(Path.GetExtension(input),".zip",StringComparison.OrdinalIgnoreCase)){
       preview(ReadExtensionZip(input));return;
      }else{
       if(!String.Equals(Path.GetExtension(input),".lua",StringComparison.OrdinalIgnoreCase))throw new IOException(UI.T("请选择 Lua 或 ZIP 文件。","Select a Lua or ZIP file."));
       file=Path.GetFileName(input);
      }
      foreach(string entry in list.Items)if(String.Equals(entry,file,StringComparison.OrdinalIgnoreCase)){file=entry;break;}
     }
     string path=Path.Combine(ExtensionDir,file);
     if(source==null)source=ExtensionBytes(input);
     TrackerExtension.ValidateSource(source);
     string expected=File.Exists(path)?InstalledFingerprint(path):null;
     if(expected==Fingerprint(source)){MessageBox.Show(form,UI.T("已安装相同版本。","Already installed."),form.Text);return;}
     string prompt=undo?UI.T("恢复上一版扩展？","Restore the previous version?"):
      expected==null?UI.T("导入此扩展？","Import this extension?"):UI.T("更新同名扩展？","Update this extension?");
     string note=expected==null?UI.T("导入后需手动启用。","Enable it after import."):
      UI.T("将保留设置并停用当前版本。确认来源可信后再启用。","Settings are kept. Enable the replacement only if you trust it.");
     if(MessageBox.Show(form,prompt+"\n\n"+path+"\n\n"+note,form.Text,MessageBoxButtons.OKCancel,
      MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
     ReplaceExtension(path,source,expected);
     if(!list.Items.Contains(file))list.Items.Add(file);
     list.SelectedItem=file;render();
    }catch(Exception ex){MessageBox.Show(form,ex.Message,form.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
   };
   import.Click+=(o,e)=>install(false);
   revert.Click+=(o,e)=>install(true);
   options.Click+=(o,e)=>{
    TrackerExtension current;
    if(list.SelectedItem!=null&&extensions.TryGetValue(Path.Combine(ExtensionDir,(string)list.SelectedItem),out current)){
     current.Configure();render();
    }
   };
   toggle.Click+=(o,e)=>{
    string file=(string)list.SelectedItem,path=Path.Combine(ExtensionDir,file);
    try{
     var next=new List<string>(allowedExtensions);
     next.RemoveAll(x=>x.StartsWith(file+" ",StringComparison.Ordinal));
     TrackerExtension old;
     byte[] source=null;
     if(!extensions.TryGetValue(path,out old)){
      source=ExtensionBytes(path);TrackerExtension.ValidateSource(source);next.Add(file+" "+Fingerprint(source));
     }
     Atomic(ExtensionConfig,Encoding.UTF8.GetBytes(String.Join(Environment.NewLine,next)));
     allowedExtensions.Clear();allowedExtensions.AddRange(next);
     if(old!=null)extensions.Remove(path);
     else extensions[path]=LoadExtension(path,source);
     ResolveActive();
     if(old!=null)old.Dispose();
     UpdateExtensions();
     render();
    }catch(Exception ex){MessageBox.Show(form,ex.Message);}
   };
   list.SelectedIndexChanged+=(o,e)=>render();
   if(list.Items.Count>0)list.SelectedIndex=0;
   timer.Tick+=(o,e)=>render();render();return form;
  }
 }
}
