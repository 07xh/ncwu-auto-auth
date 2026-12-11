using System;
using System.Threading;
namespace CampusAuth{class NetworkStateRegression{static int Main(){
 try{
 var start=new ManualResetEvent(false);
 Func<HttpResult> p=()=>{if(!start.WaitOne(1000))throw new Exception("portal not parallel");return new HttpResult{Ok=true,Code=200,Body="Dr.COMWebLoginID_0.htm"};};
 var a=Portal.CollectNetworkState(()=>null,p,()=>{start.Set();return true;});
 if(a.State!="internet_only")throw new Exception("confirmed Internet should not be called offline without an actual captive redirect");
 var captured=Portal.CollectNetworkState(()=> "http://10.1.1.10/a79.htm",()=>new HttpResult {Ok=true,Body="Dr.COMWebLoginID_1.htm"},()=>true);
 if(captured.State!="offline"||!Portal.CanAutoAttempt(captured,false))throw new Exception("verified redirect must win over other probes");
 var blocked=Portal.CollectNetworkState(()=>null,()=>new HttpResult{Ok=false},()=>false);
 if(blocked.State!="unknown"||Portal.CanAutoAttempt(blocked,false))throw new Exception("unreachable portal must not submit password");
 Console.WriteLine("PASS concurrent status, captive precedence, upstream failure fail-closed");return 0;
 }catch(Exception e){Console.WriteLine(e.Message);return 1;}
}}}