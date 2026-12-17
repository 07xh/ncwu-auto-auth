using System;
using System.IO;
namespace CampusAuth {class EdgeRegression {static int Main() {
 try{
 var f=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".json");try{var cfg=Cfg.Load(f);cfg.SetList("schedule.times",new System.Collections.Generic.List<string>{"07:00","22:05"});if(cfg.GetList("schedule.times").Count!=2 || cfg.Snapshot().GetList("schedule.times").Count!=2)throw new Exception("schedule list lost");}finally{if(File.Exists(f)) File.Delete(f);}
 var now=new DateTime(2026,1,2,7,0,18); var times=new System.Collections.Generic.List<string>{"07:00"};
 string gate=MainForm.ScheduleKey(now,times,"",false); if(gate==null||MainForm.ScheduleKey(now,times,gate,false)!=null||MainForm.ScheduleKey(now,times,"",true)!=null||MainForm.ScheduleKey(now.AddMinutes(1),times,"",false)!=null)throw new Exception("schedule minute/busy rule failed");
 var d=Portal.BrowserJson(new HttpResult{Ok=true,Code=200,Body="campus_cb({\"result\":1});"});if(d==null||!d.ContainsKey("result"))throw new Exception("valid JSONP rejected");
 if(Portal.BrowserJson(new HttpResult{Ok=true,Code=200,Body="other({\"result\":1});"})!=null)throw new Exception("mismatched callback accepted");
 var fallback=Portal.BrowserJson(new HttpResult{Ok=true,Code=200,Body="campus_cb({\"data\":{\"program_index\":\"prog\",\"page_index\":\"page\",\"login_method\":1,\"en_md5\":0,\"password_cut\":0},\"unsupported\":??});"});if(fallback!=null)throw new Exception("malformed JSONP must fail closed");
 var duplicate=Portal.BrowserJson(new HttpResult{Ok=true,Code=200,Body="campus_cb({\"data\":{\"program_index\":\"one\",\"program_index\":\"two\"}});"});if(duplicate!=null)throw new Exception("duplicate security field accepted");
 var bad=Portal.BrowserJson(new HttpResult{Ok=true,Code=200,Body="campus_cb({\"result\":1,\"result\":0,\"unsupported\":??});"});if(bad!=null&&bad.ContainsKey("result"))throw new Exception("conflicting result accepted");
 var exact=Portal.ReadBoundedBody(new MemoryStream(System.Text.Encoding.ASCII.GetBytes("abc")),3);if(exact!="abc")throw new Exception("response at size limit rejected");
 bool oversized=false;try{Portal.ReadBoundedBody(new MemoryStream(System.Text.Encoding.ASCII.GetBytes("abcd")),3);}catch(InvalidDataException){oversized=true;}if(!oversized)throw new Exception("oversized response accepted");
 Console.WriteLine("PASS schedule rules, config lists and safe JSONP parsing");return 0;
 }catch(Exception e){Console.WriteLine(e.Message);return 1;}
}}}