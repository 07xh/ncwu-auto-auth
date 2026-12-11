using System;
using System.Reflection;
namespace CampusAuth { class AutoRegression {
static void Want(bool pass,string title){if(!pass)throw new Exception(title);Console.WriteLine("PASS "+title);}
static int Main(){try {
 var method=typeof(Portal).GetMethod("AllowsAutomaticTemplate");if(method==null)throw new Exception("automatic template safety gate is missing");
 var form="<input type=\"text\" name=\"DDDDD\"><input name=\"upass\" type=\"password\"><select name=\"ISP_select\"><option value=\"@cmcc\">A</option></select>";
 Func<string,bool> gate=(x)=>(bool)method.Invoke(null,new object[]{x,"@cmcc"});
 Want(gate(form+"<input name=\"captcha\" style=\"display: none\">"),"profile with hidden CAPTCHA");
 Want(!gate(form+"<input name=\"captcha\">"),"visible CAPTCHA stays manual");
 Want(!gate(form+"<input name=\"C1\">"),"terms stay manual");
 Want(!gate(form+"<input name=\"authorize\">"),"extra authorization stays manual");
 Want(!gate(form+"<input name=\"otp\">"),"unrecognized challenge stays manual");
 Want(!gate(form.Replace("@cmcc","@unicom")),"configured ISP must be offered");
 Want(!gate("<html>unknown</html>"),"missing template stays manual");
 return 0;}catch(Exception e){Console.WriteLine(e.Message);return 1;}
}}}