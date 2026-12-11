using System;
using System.Reflection;
namespace CampusAuth {class TimerRegression {static int Main(){
 try{var m=typeof(Portal).GetMethod("CanAutoAttempt");
 if(m==null)throw new Exception("auto timer guard missing");
 Func<string,bool,bool,bool> gate=(state,redirect,attempted)=>(bool)m.Invoke(null,new object[]{new PortalState {State=state,Detail=redirect?"公网请求被送回校园网认证页，尚未放行":""},attempted});
 if(!gate("offline",true,false)||gate("offline",false,false)||gate("online",true,false)||gate("offline",true,true)||gate("unknown",true,false))throw new Exception("incorrect login retry policy");
 Console.WriteLine("PASS only once for a verified captive outage");return 0;}catch(Exception e){Console.WriteLine(e.Message);return 1;}
}}}