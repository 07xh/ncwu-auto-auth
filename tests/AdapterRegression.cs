using System;
using System.Reflection;
using System.IO;
namespace CampusAuth {
 class ProbeRegression {
 static void Check(bool ok,string title) { if(!ok) throw new Exception(title); Console.WriteLine("PASS "+title); }
 static PortalState Eval(bool ok,string marker,bool internet) {
  var m=typeof(Portal).GetMethod("ClassifyState",BindingFlags.Public|BindingFlags.Static);
  if(m==null) throw new Exception("Missing classifier: portal authentication and internet reachability are not independent");
  return (PortalState)m.Invoke(null,new object[]{new HttpResult { Ok=ok, Body="Dr.COMWebLoginID_"+marker+".htm", Code=ok?200:0 },internet});
 }
 static int Main(){
 try {
  Check(Eval(true,"1",false).State=="limited","Authenticated + direct test fails is limited");
  Check(Eval(true,"3",true).State=="online","Authenticated + direct test succeeds is online");
  Check(Eval(true,"0",true).State=="offline","Unauthenticated portal stays unauthenticated");
  Check(Eval(true,"2",false).State=="offline","Portal login failure stays unauthenticated");
  Check(Eval(false,"1",true).State=="internet_only","Internet does not imply campus authentication");
  Check(Eval(false,"1",false).State=="unknown","Two failures are not proof of bad credentials");
  Check(Eval(false,"1",false).Marker=="","Ignore marker on failed portal request");
  Check(Eval(true,"9",false).State=="unknown","Unexpected portal page does not imply authentication");
  var adapters = new System.Collections.Generic.List<Adapter> { new Adapter {Name="WLAN"}, new Adapter {Name="Ethernet Campus"} };
  var chooser=typeof(Portal).GetMethod("PreferredIndex",BindingFlags.Public|BindingFlags.Static);
  Check(chooser!=null && (int)chooser.Invoke(null,new object[]{adapters,"Ethernet Campus"})==1,"Configured campus adapter selected even when WiFi comes first");
  Check((int)chooser.Invoke(null,new object[]{adapters,"missing"})==0,"Missing adapter falls back");
  Check((int)chooser.Invoke(null,new object[]{new System.Collections.Generic.List<Adapter>(),"missing"})==-1,"No adapter leaves selection empty");
  return 0;
 } catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
 }
}