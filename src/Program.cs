using System;
using System.Windows.Forms;
static class Program {
 [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern int SetCurrentProcessExplicitAppUserModelID(string id);
 internal static bool DebugMode;
 internal static string Title{get{return DebugMode?"PokeRNGPilot (Debug)":"PokeRNGPilot";}}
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
