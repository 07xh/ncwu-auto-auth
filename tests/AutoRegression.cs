using System;
namespace CampusAuth
{
    class AutoRegression
    {
        static void C(bool value, string name)
        {
            if (!value) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        static int Main()
        {
            try
            {
                string fields = "<input type=\"text\" name=\"DDDDD\">" +
                    "<input name=\"upass\" type=\"password\">" +
                    "<select name=\"ISP_select\"><option value=\"@cmcc\">A</option></select>";
                Func<string, bool> allowed = value => Portal.AllowsAutomaticTemplate(value, "@cmcc");
                C(allowed(fields), "approved username/password/ISP form");
                C(allowed(fields + "<input name=\"captcha\" type=\"hidden\">"), "hidden CAPTCHA");
                C(!allowed(fields + "<input name=\"captcha\">"), "visible CAPTCHA");
                C(!allowed(fields + "<input name=\"C1\" type=\"checkbox\">"), "terms stay manual");
                C(!allowed(fields + "<input name=\"authorize\" type=\"hidden\">"), "extra authorization");
                C(!allowed(fields + "<input name=\"otp\" type=\"text\">"), "OTP stays manual");
                C(!allowed(fields + "<textarea name=\"otp\"></textarea>"), "textarea validation stays manual");
                C(!allowed(fields + "<button name=\"confirm\">OK</button>"), "button validation stays manual");
                C(!allowed(fields + "<input name=\"extra\" type=\"hidden\">"), "unknown fields fail closed");
                C(!allowed(fields + "<select name=\"ISP_select\"><option value=\"@cmcc\">A</option></select>"), "duplicate selector rejected");
                C(!allowed(fields.Replace("@cmcc", "@unicom")), "wrong ISP");
                C(!Portal.AllowsAutomaticTemplate("<html>unknown</html>", "@cmcc"), "missing template");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}