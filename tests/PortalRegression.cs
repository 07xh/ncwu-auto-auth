using System;
using System.Reflection;
namespace CampusAuth {
 class PortalRegression {
 static void Want(bool yes,string test){if(!yes)throw new Exception(test);Console.WriteLine("PASS "+test);}
 static bool Captive(string location,string address){var m=typeof(Portal).GetMethod("IsCampusRedirect");if(m==null)throw new Exception("missing real captive redirect state");return (bool)m.Invoke(null,new object[]{location,"10.1.1.10",address});}
 static int Main(){try{
 var sample="http://10.1.1.10/a79.htm?userip=192.0.2.127&wlanacip=x";
 Want(Captive(sample,"192.0.2.127"),"matching captive redirect overrides stale portal root");
 Want(!Captive(sample,"192.0.2.126"),"redirect for another adapter not trusted");
 Want(!Captive("https://example.org/a79.htm?userip=192.0.2.127","192.0.2.127"),"wrong gateway not trusted");
 Want(!Captive("http://10.1.1.10/a79.htm?userip=192.0.2.127&userip=192.0.2.126","192.0.2.127"),"ambiguous client parameter rejected");
 Want(!Captive("http://10.1.1.10/other?userip=192.0.2.127","192.0.2.127"),"wrong landing path not trusted");
 Want(!Captive("https://1.1.1.1/","192.0.2.127"),"normal HTTPS redirect not captive");
 var ep=typeof(Portal).GetMethod("BrowserLoginEndpoint");if(ep==null)throw new Exception("missing browser profile validation");
 string good="authloginIP='';authloginport=801;authloginpath='/eportal/?c=ACSetting&a=Login';authloginparam='url=drappall';authuserfield='DDDDD';authpassfield='upass';authexenable=0;authtype=1;";
 var u=(Uri)ep.Invoke(null,new object[]{good,"10.1.1.10"});
 Want(u!=null && u.Port==801 && u.Query.Contains("url=drappall"),"use page declared port and query");
 Want(ep.Invoke(null,new object[]{good.Replace("authloginIP=''","authloginIP='203.0.113.1'"),"10.1.1.10"})==null,"never send credentials to another host");
 Want(ep.Invoke(null,new object[]{good.Replace("authloginport=801","authloginport=53"),"10.1.1.10"})==null,"reject unapproved ports");
 Want(ep.Invoke(null,new object[]{good.Replace("authexenable=0","authexenable=1"),"10.1.1.10"})==null,"do not guess an unsupported login mode");
 return 0;}catch(Exception e){Console.WriteLine(e.Message);return 1;}}
 }
}