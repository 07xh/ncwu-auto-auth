using System;
using System.Reflection;
namespace CampusAuth { class WirelessRegression { static int Main(){
try {
var ss=typeof(Portal).GetMethod("SsidFromNetsh");var gate=typeof(Portal).GetMethod("NetworkAllowsAutomaticAuthentication");
if(ss==null || gate==null)throw new Exception("missing wireless profile guard");
string id="11223344-1122-3344-5566-0123456789ab";
string payload="    Name : WLAN\r\n    GUID : "+id+"\r\n    SSID : Ncwu\r\n    BSSID : not-the-ssid\r\n";
if((string)ss.Invoke(null,new object[]{payload,id})!="Ncwu" || (string)ss.Invoke(null,new object[]{payload,"another"})!="")throw new Exception("SSID must belong to selected adapter");
Func<bool,string,string,string,string,bool> ok=(w,a,p,s,e)=>(bool)gate.Invoke(null,new object[]{w,a,p,s,e});
if(!ok(false,"Ethernet","Ethernet","","Ncwu")||ok(false,"Other","Ethernet","Ncwu","Ncwu")||!ok(true,"WLAN","Ethernet","Ncwu","Ncwu")||ok(true,"WLAN","WLAN","Other","Ncwu")||ok(true,"WLAN","WLAN","","Ncwu")||ok(true,"WLAN","WLAN","Ncwu-guest","Ncwu"))throw new Exception("wrong wireless credentials guard");
Console.WriteLine("PASS wireless SSID is adapter specific, exact, and fail-closed");return 0;
}catch(Exception e){Console.WriteLine(e.Message);return 1;}
}}}