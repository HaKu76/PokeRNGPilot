using System;
using System.IO;
internal static class UI {
 static readonly string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PokeRNGPilot","language.txt");
 internal static readonly bool English=File.Exists(file)&&File.ReadAllText(file).Trim()=="en";
 internal static void SelectLanguage(bool english){
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  File.WriteAllText(file,english?"en":"zh");
 }
 internal static string T(string zh,string en){return English?en:zh;}
}
