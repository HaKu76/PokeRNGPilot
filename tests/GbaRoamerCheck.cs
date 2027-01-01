using System;
using System.Reflection;
using System.Runtime.Serialization;
class GbaRoamerCheck {
 static Type panel;
 static object Call(string method,object instance,params object[] args){
  return panel.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static).Invoke(instance,args);
 }
 static void Expect(object value,object expected){
  if(!expected.Equals(value))throw new Exception(value+" != "+expected);
 }
 static void Main(string[] args){
  panel=Assembly.LoadFrom(args[0]).GetType("Pilot+TeamPanel",true);
  Expect(Call("GbaRoamerRoute",null,0x1803,false),6);
  Expect(Call("GbaRoamerRoute",null,0x2703,false),21);
  Expect(Call("GbaRoamerRoute",null,0x2803,false),-1);
  Expect(Call("GbaRoamerRoute",null,0x2903,false),22);
  Expect(Call("GbaRoamerRoute",null,0x2c03,false),25);
  Expect(Call("GbaRoamerRoute",null,0x2a00,true),127);
  Expect(Call("NextRoads",null,6,0x1703,false),"7 / 8 / 11");
  Expect(Call("NextRoads",null,6,-1,false),"5 / 7 / 8 / 11");
  Expect(Call("NextRoads",null,110,0x1a00,true),"117 / 118 / 134");
  Expect(Call("NextRoads",null,119,0x2100,true),"120");
  var obj=FormatterServices.GetUninitializedObject(panel);
  panel.GetField("generation",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(obj,3);
  const long owner=0xf7b6e854;
  foreach(int x in new[]{0,1,7,8,65535})
   Expect(Call("PidShinyKind",obj,owner^x,owner),x==0?2:x<8?1:0);
  Console.WriteLine("GBA roamer checks passed");
 }
}
