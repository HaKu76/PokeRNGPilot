using System;
using System.Windows.Forms;
[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.3.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion(Program.VersionLabel)]
static class Program {
 internal const string VersionLabel="v0.3";
 [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern int SetCurrentProcessExplicitAppUserModelID(string id);
 internal static bool DebugMode;
 internal static string Title{get{return "PokeRNGPilot "+VersionLabel+(DebugMode?" (Debug)":"");}}
 [STAThread] static void Main(string[] args){
#if DEBUG
  DebugMode=true;
#else
  DebugMode=Array.Exists(args,s=>String.Equals(s,"--debug",StringComparison.OrdinalIgnoreCase));
#endif
  Environment.CurrentDirectory=AppDomain.CurrentDomain.BaseDirectory;
  SetCurrentProcessExplicitAppUserModelID("HaKu76.PokeRNGPilot");
  Application.EnableVisualStyles();
  Application.SetCompatibleTextRenderingDefault(false);
  try{
   Pilot.MigrateBattleRecords(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "PokeRNGPilot","battle-records"),Pilot.BattleRecordsPath);
  }catch(Exception ex){
   if(!(ex is System.IO.IOException||ex is UnauthorizedAccessException))throw;
   MessageBox.Show(UI.T("旧对战记录未全部迁移，原文件已保留。","Battle log migration incomplete. Original files retained.")+Environment.NewLine+ex.Message,Title);
  }
  Application.Run(new Library());
 }
}
