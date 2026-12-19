using System;
using System.Windows.Forms;
static class Program {
 [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
 static extern int SetCurrentProcessExplicitAppUserModelID(string id);
 [STAThread] static void Main(){
  Environment.CurrentDirectory=AppDomain.CurrentDomain.BaseDirectory;
  SetCurrentProcessExplicitAppUserModelID("HaKu76.PokeRNGPilot");
  Application.EnableVisualStyles();
  Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new Library());
 }
}
