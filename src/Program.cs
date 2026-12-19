using System;
using System.Windows.Forms;
static class Program {
 [STAThread] static void Main(){
  Environment.CurrentDirectory=AppDomain.CurrentDomain.BaseDirectory;
  Application.EnableVisualStyles();
  Application.SetCompatibleTextRenderingDefault(false);
  Application.Run(new Library());
 }
}
