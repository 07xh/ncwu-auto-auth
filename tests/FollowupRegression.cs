using System;
using System.IO;
namespace CampusAuth {class FollowupRegression {static int Main(){string script=Path.Combine(Path.GetTempPath(),"ncwu-test-"+Guid.NewGuid().ToString("N")+".ps1");try{
 var c=new Cfg(); if(!Portal.SupportsPortal(c))throw new Exception("empty config must use official portal");
 c.Set("auto.manualHold",true); if(!MainForm.HoldAutomaticAuthentication(c,false)||MainForm.HoldAutomaticAuthentication(c,true))throw new Exception("manual login blocked");
 c.Set("interface","Wired");
 var wifi=new Adapter{Name="WLAN",Wireless=true};
 if(!MainForm.ApplyCredentialSettings(c,"", "", "example","@cmcc","",wifi,(draft,pwd)=>true)||c.Get("interface","")!="Wired")throw new Exception("wireless save overwrote wired preference");
 if(MainForm.ApplyCredentialSettings(c,"", "", "changed","@cmcc","secret",wifi,(draft,pwd)=>false)||c.Get("account","")!="example")throw new Exception("encryption failure let configuration change");
 File.WriteAllText(script,"[Console]::Error.Write(('w'*262144)); [Console]::Write('STATE=On RESULT=READ_ONLY')");
 string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
 var result=Portal.RunChild(ps,"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+script+"\"",5000);
 if(result.Exit!=0||result.StdOut!="STATE=On RESULT=READ_ONLY"||result.StdErr.Length!=262144)throw new Exception("child pipe streams were not independent");
 Console.WriteLine("PASS official default, manual hold, wired preference, DPAPI failure, simultaneous streams");return 0;
 }catch(Exception e){Console.WriteLine(e.Message);return 1;}finally{if(File.Exists(script))File.Delete(script);}
}}}