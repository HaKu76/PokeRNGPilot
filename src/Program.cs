using System;
using System.Windows.Forms;
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.1.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion(Program.VersionLabel)]
static class Program {
 internal const string VersionLabel="v0.1";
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
  Application.Run(new Library());
 }
}
