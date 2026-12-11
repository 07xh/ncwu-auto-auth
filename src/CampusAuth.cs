// 校园网自动认证 · 图形界面版
// 编译：build.cmd   或   csc /target:winexe /win32icon:app.ico /out:CampusAuth.exe /r:System.Web.Extensions.dll /r:System.Security.dll CampusAuth.cs
// 协议：Dr.COM 城市热点 eportal，POST /eportal/?c=ACSetting&a=Login

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CampusAuth
{
    // ---------------------------------------------------------------- 配置

    class Cfg
    {
        public Dictionary<string, object> Root = new Dictionary<string, object>();
        public string FilePath = "";

        static JavaScriptSerializer Ser()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = 4 * 1024 * 1024;
            return s;
        }

        public static Cfg Load(string path)
        {
            var c = new Cfg();
            c.FilePath = path;
            if (File.Exists(path))
            {
                try
                {
                    string txt = File.ReadAllText(path, Encoding.UTF8);
                    var d = Ser().Deserialize<Dictionary<string, object>>(txt);
                    if (d != null) c.Root = d;
                }
                catch { }
            }
            return c;
        }

        public object GetRaw(string dotted)
        {
            object cur = Root;
            foreach (string part in dotted.Split('.'))
            {
                var d = cur as Dictionary<string, object>;
                if (d == null || !d.ContainsKey(part)) return null;
                cur = d[part];
            }
            return cur;
        }

        public string Get(string dotted, string def)
        {
            object v = GetRaw(dotted);
            if (v == null) return def;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(s) ? def : s;
        }

        public int GetInt(string dotted, int def)
        {
            string s = Get(dotted, null);
            if (s == null) return def;
            int n;
            return int.TryParse(s, out n) ? n : def;
        }

        public bool GetBool(string dotted, bool def)
        {
            string s = Get(dotted, null);
            if (s == null) return def;
            return s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1";
        }

        public List<string> GetList(string dotted)
        {
            var list = new List<string>();
            var arr = GetRaw(dotted) as System.Collections.ArrayList;
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    string s = Convert.ToString(o, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                }
            }
            return list;
        }

        public void SetList(string dotted, List<string> values)
        {
            Set(dotted, values.ToArray());
        }

        public void Set(string dotted, object value)
        {
            string[] parts = dotted.Split('.');
            Dictionary<string, object> cur = Root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (!cur.ContainsKey(parts[i]) || !(cur[parts[i]] is Dictionary<string, object>))
                    cur[parts[i]] = new Dictionary<string, object>();
                cur = (Dictionary<string, object>)cur[parts[i]];
            }
            cur[parts[parts.Length - 1]] = value;
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, Ser().Serialize(Root), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- 网卡 / 门户

    class Adapter
    {
        public string Name, Desc, Ip, Mac, Gateway, Id;
        public bool Wireless;
        public int Index;
        public override string ToString() { return Name + "  " + Ip; }
    }

    class HttpResult
    {
        public int Code;
        public string Body = "";
        public string Headers = "";
        public string Error = "";
        public bool Ok;
    }

    class PortalState
    {
        public string State = "unknown";
        public string Marker = "";
        public string Uid = "";
        public string Detail = "";
        public int Code;
    }

    static class Portal
    {
        public static readonly Encoding Gbk = Encoding.GetEncoding(936);

        const string SkipPattern =
            "FlClash|Mihomo|Meta Tunnel|Tailscale|Wintun|WireGuard|TAP-|vEthernet|Hyper-V|VMware|VirtualBox|Bluetooth|Wi-Fi Direct|Loopback|Npcap|ZeroTier";

        public static string SsidFromNetsh(string output, string interfaceId)
        {
            Guid target;
            if (!Guid.TryParse(interfaceId,out target)) return "";
            bool matches = false;
            foreach(string line in (output ?? "").Split('\n'))
            {
                var guid = Regex.Match(line,@"^\s*GUID\s*:\s*([{}0-9A-Fa-f-]+)\s*$",RegexOptions.IgnoreCase);
                if(guid.Success)
                {
                    Guid found;
                    matches = Guid.TryParse(guid.Groups[1].Value,out found) && found == target;
                    continue;
                }
                if(matches)
                {
                    var ssid = Regex.Match(line,@"^\s*SSID\s*:\s*(.*?)\s*$",RegexOptions.IgnoreCase);
                    if(ssid.Success) return ssid.Groups[1].Value;
                }
            }
            return "";
        }

        static string LiveSsid(Adapter adapter)
        {
            if (!adapter.Wireless) return "";
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"netsh.exe"),"wlan show interfaces");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                using(var p=System.Diagnostics.Process.Start(info))
                {
                    if(!p.WaitForExit(2500)) { try{p.Kill();}catch{} return ""; }
                    return p.ExitCode == 0 ? SsidFromNetsh(p.StandardOutput.ReadToEnd(),adapter.Id) : "";
                }
            }
            catch(Exception) { return ""; }
        }

        public static bool NetworkAllowsAutomaticAuthentication(bool wireless, string name, string wiredName, string ssid, string campusSsid)
        {
            return wireless ? !String.IsNullOrEmpty(campusSsid) && String.Equals(ssid,campusSsid,StringComparison.Ordinal)
                : !String.IsNullOrEmpty(wiredName) && String.Equals(name,wiredName,StringComparison.OrdinalIgnoreCase);
        }

        public static bool AllowedCampusAdapter(Cfg cfg, Adapter a)
        {
            return NetworkAllowsAutomaticAuthentication(a.Wireless,a.Name,cfg.Get("interface",""),LiveSsid(a),cfg.Get("wireless.ssid","Ncwu"));
        }


        public static int PreferredIndex(List<Adapter> adapters, string preferred)
        {
            if (adapters.Count == 0) return -1;
            if (!String.IsNullOrEmpty(preferred))
                for (int i = 0; i < adapters.Count; i++)
                    if (String.Equals(adapters[i].Name, preferred, StringComparison.OrdinalIgnoreCase))
                        return i;
            return 0;
        }

        public static List<Adapter> GetAdapters()
        {
            var list = new List<Adapter>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (Regex.IsMatch(ni.Name + " " + ni.Description, SkipPattern, RegexOptions.IgnoreCase)) continue;

                IPInterfaceProperties props;
                int index;
                try { props = ni.GetIPProperties(); index = props.GetIPv4Properties().Index; } catch { continue; }

                string ip = null;
                foreach (var ua in props.UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork) { ip = ua.Address.ToString(); break; }
                if (ip == null) continue;

                string gw = null;
                foreach (var g in props.GatewayAddresses)
                    if (g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0")
                    { gw = g.Address.ToString(); break; }

                string mac = "";
                try
                {
                    var pa = ni.GetPhysicalAddress();
                    if (pa != null)
                    {
                        string h = pa.ToString();
                        if (h.Length == 12) mac = Regex.Replace(h, "..", "$0-").TrimEnd('-').ToLowerInvariant();
                    }
                }
                catch { }

                var a = new Adapter();
                a.Id = ni.Id; a.Wireless = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; a.Index = index; a.Name = ni.Name; a.Desc = ni.Description; a.Ip = ip; a.Mac = mac; a.Gateway = gw;
                list.Add(a);
            }
            return list;
        }

        public static HttpResult Http(string url, string method, byte[] body, string localIp,
                                      int timeoutMs, bool follow, string referer)
        {
            var res = new HttpResult();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Proxy = null;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.KeepAlive = false;
                req.ConnectionGroupName = localIp ?? String.Empty;
                req.Method = method;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = follow;
                req.KeepAlive = false;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                if (referer != null) req.Referer = referer;

                if (localIp != null)
                {
                    IPAddress bind;
                    if (IPAddress.TryParse(localIp, out bind))
                    {
                        req.ServicePoint.BindIPEndPointDelegate =
                            delegate(ServicePoint sp, IPEndPoint remote, int retry)
                            {
                                return new IPEndPoint(bind, 0);
                            };
                    }
                }

                if (body != null)
                {
                    req.ContentType = "application/x-www-form-urlencoded";
                    req.ContentLength = body.Length;
                    using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                }

                using (var resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (var sr = new StreamReader(rs, Gbk))
                {
                    res.Code = (int)resp.StatusCode;
                    res.Headers = resp.Headers.ToString();
                    res.Body = sr.ReadToEnd();
                    res.Ok = true;
                }
            }
            catch (WebException we)
            {
                var r = we.Response as HttpWebResponse;
                if (r != null)
                {
                    try
                    {
                        using (Stream rs = r.GetResponseStream())
                        using (var sr = new StreamReader(rs, Gbk))
                        {
                            res.Body = sr.ReadToEnd();
                            res.Headers = r.Headers.ToString();
                        }
                    }
                    catch { }
                    res.Code = (int)r.StatusCode;
                    res.Ok = true;
                    try { r.Close(); } catch { }
                }
                else { res.Error = we.Message; res.Ok = false; }
            }
            catch (Exception ex) { res.Error = ex.Message; res.Ok = false; }
            return res;
        }

        public static string Marker(string body)
        {
            if (body == null) return null;
            var m = Regex.Match(body, @"Dr\.COMWebLoginID_(\d)\.htm");
            return m.Success ? m.Groups[1].Value : null;
        }

        const int IpUnicastIf = 31;

        static bool ProbeHttps(Adapter a, string address, string host)
        {
            try
            {
                if (a.Index <= 0) return false;
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)IpUnicastIf, IPAddress.HostToNetworkOrder(a.Index));
                    socket.Bind(new IPEndPoint(IPAddress.Parse(a.Ip), 0));
                    var pending = socket.BeginConnect(IPAddress.Parse(address), 443, null, null);
                    using (var wait = pending.AsyncWaitHandle)
                        if (!wait.WaitOne(2500)) return false;
                    socket.EndConnect(pending);
                    using (var stream = new NetworkStream(socket))
                    {
                        stream.ReadTimeout = 2500;
                        stream.WriteTimeout = 2500;
                        using (var ssl = new System.Net.Security.SslStream(stream, false))
                        {
                            ssl.AuthenticateAsClient(host, null, System.Security.Authentication.SslProtocols.Tls12, false);
                            return ssl.IsAuthenticated;
                        }
                    }
                }
            }
            catch (Exception) { return false; }
        }

        public static bool CheckPublic(Adapter a)
        {
            var primary = Task.Factory.StartNew(() => ProbeHttps(a, "223.5.5.5", "dns.alidns.com"), System.Threading.CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
            var secondary = Task.Factory.StartNew(() => ProbeHttps(a, "1.12.12.12", "doh.pub"), System.Threading.CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
            Task.WaitAll(primary, secondary);
            return primary.Result || secondary.Result;
        }

        public static bool PortalAuthenticated(PortalState state)
        {
            return state.Marker == "1" || state.Marker == "3";
        }

        public static PortalState ClassifyState(HttpResult r, bool publicOk)
        {
            var st = new PortalState();
            st.Code = r.Code;
            if (r.Ok)
            {
                st.Marker = Marker(r.Body) ?? "";
                var u = Regex.Match(r.Body, "uid='([^']*)'");
                st.Uid = u.Success ? u.Groups[1].Value : "";
                if (PortalAuthenticated(st))
                {
                    st.State = publicOk ? "online" : "limited";
                    st.Detail = publicOk ? "门户已认证，外网探测通过" : "门户已认证，外网探测未通过";
                    return st;
                }
                if (st.Marker == "0" || st.Marker == "2")
                {
                    st.State = "offline";
                    st.Detail = st.Marker == "0" ? "登录页：未认证" : "失败页：未认证";
                    return st;
                }
            }
            st.State = publicOk ? "internet_only" : "unknown";
            st.Detail = publicOk ? "外网探测通过，校园认证状态未确认"
                : (r.Ok ? "门户返回未知页面，外网探测未通过" : "门户不可达，外网探测未通过");
            return st;
        }

        public static bool IsCampusRedirect(string value, string portalHost, string wiredIp)
        {
            Uri endpoint;
            if (!Uri.TryCreate(value, UriKind.Absolute, out endpoint) ||
                endpoint.Scheme != Uri.UriSchemeHttp || endpoint.Port != 80 ||
                !String.Equals(endpoint.Host, portalHost, StringComparison.OrdinalIgnoreCase) ||
                endpoint.UserInfo.Length != 0 || endpoint.AbsolutePath != "/a79.htm") return false;
            int matches = 0;
            foreach (string part in endpoint.Query.TrimStart('?').Split('&'))
            {
                string[] fields = part.Split(new char[] { '=' }, 2);
                if (fields.Length == 2 && fields[0] == "userip")
                {
                    if (fields[1] != wiredIp) return false;
                    matches++;
                }
            }
            return matches == 1;
        }

        public static string CampusRedirect(string portalHost, Adapter a)
        {
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)IpUnicastIf, IPAddress.HostToNetworkOrder(a.Index));
                    socket.Bind(new IPEndPoint(IPAddress.Parse(a.Ip), 0));
                    var pending = socket.BeginConnect(IPAddress.Parse("1.1.1.1"), 80, null, null);
                    using (var wait = pending.AsyncWaitHandle)
                        if (!wait.WaitOne(2000)) return null;
                    socket.EndConnect(pending);
                    using (var stream = new NetworkStream(socket))
                    {
                        stream.ReadTimeout = 2500;
                        stream.WriteTimeout = 2500;
                        var request = Encoding.ASCII.GetBytes("GET / HTTP/1.0\r\nHost: 1.1.1.1\r\nConnection: close\r\n\r\n");
                        stream.Write(request, 0, request.Length);
                        var header = new StringBuilder();
                        for (int i = 0; i < 8192; i++)
                        {
                            int b = stream.ReadByte();
                            if (b < 0) break;
                            header.Append((char)b);
                            int n = header.Length;
                            if (n >= 4 && header[n-4] == '\r' && header[n-3] == '\n' && header[n-2] == '\r' && header[n-1] == '\n') break;
                        }
                        string h = header.ToString();
                        if (!Regex.IsMatch(h, @"^HTTP/1\.[01] 30[12378]\b")) return null;
                        var match = Regex.Match(h, @"(?im)^Location:[ \t]*([^\r\n]+)");
                        string location = match.Success ? match.Groups[1].Value.Trim() : "";
                        return IsCampusRedirect(location, portalHost, a.Ip) ? location : null;
                    }
                }
            }
            catch (Exception) { return null; }
        }

        static string ProfileField(string page, string field)
        {
            var matches = Regex.Matches(page ?? "", @"\b" + Regex.Escape(field) + @"\s*=\s*(?:'([^']*)'|""([^""]*)""|([0-9]+))");
            if (matches.Count != 1) return null;
            var m = matches[0];
            for (int k = 1; k <= 3; k++) if (m.Groups[k].Success) return m.Groups[k].Value;
            return null;
        }

        public static Uri BrowserLoginEndpoint(string page, string host)
        {
            IPAddress gateway;
            if (!IPAddress.TryParse(host, out gateway) || gateway.ToString() != "10.1.1.10") return null;
            var target = ProfileField(page, "authloginIP");
            if (target == null || (target != "" && target != host)) return null;
            if (ProfileField(page, "authloginport") != "801" ||
                ProfileField(page, "authloginpath") != "/eportal/?c=ACSetting&a=Login" ||
                ProfileField(page, "authloginparam") != "url=drappall" ||
                ProfileField(page, "authuserfield") != "DDDDD" ||
                ProfileField(page, "authpassfield") != "upass" ||
                ProfileField(page, "authexenable") != "0" || ProfileField(page, "authtype") != "1") return null;
            return new Uri("http://" + host + ":801/eportal/?c=ACSetting&a=Login&url=drappall");
        }


        static string Attr(string tag, string attribute)
        {
            var m = Regex.Match(tag, @"(?i)\b" + Regex.Escape(attribute) + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))");
            for (int i=1;i<=3;i++) if (m.Groups[i].Success) return m.Groups[i].Value;
            return null;
        }

        public static bool AllowsAutomaticTemplate(string template, string carrier)
        {
            bool user = false, pass = false, offer = false, selector = false;
            foreach (Match m in Regex.Matches(template ?? "", @"(?is)<(?:input|select|option)\b[^>]*>"))
            {
                string tag = m.Value;
                string name = (Attr(tag, "name") ?? "").ToLowerInvariant();
                if (tag.StartsWith("<input", StringComparison.OrdinalIgnoreCase))
                {
                    if (name == "ddddd") user = true;
                    if (name == "upass" && Attr(tag, "type") == "password") pass = true;
                    if (name == "captcha")
                    {
                        if (!Regex.IsMatch(Attr(tag, "style") ?? "", @"(?i)(?:^|;)\s*display\s*:\s*none(?:\s*!important)?\s*(?:;|$)")) return false;
                    }
                    else if (Regex.IsMatch(name, "captcha|verify|otp|totp|mfa|sms|^c1$|authorize|agreement|consent")) return false;
                }
                if (tag.StartsWith("<select", StringComparison.OrdinalIgnoreCase) && name == "isp_select") selector = true;
                if (tag.StartsWith("<option", StringComparison.OrdinalIgnoreCase) && Attr(tag, "value") == carrier) offer = true;
            }
            return user && pass && selector && offer;
        }

        static string QueryValue(Uri u, string key)
        {
            string found = null;
            foreach (string part in u.Query.TrimStart('?').Split('&'))
            {
                string[] kv = part.Split(new char[]{'='},2);
                if (kv.Length == 2 && kv[0] == key)
                {
                    if (found != null) return null;
                    found = Uri.UnescapeDataString(kv[1]);
                }
            }
            return found;
        }

        static string EncodeQuery(params string[] parameters)
        {
            var list = new List<string>();
            for (int i=0;i+1<parameters.Length;i+=2)
                list.Add(Uri.EscapeDataString(parameters[i])+"="+Uri.EscapeDataString(parameters[i+1] ?? ""));
            return String.Join("&",list.ToArray());
        }

        static Dictionary<string,object> BrowserJson(HttpResult r)
        {
            if (!r.Ok || r.Code != 200 || r.Body.Length > 131072) return null;
            string body = r.Body.Trim();
            const string prefix = "campus_cb(";
            if (body.StartsWith(prefix, StringComparison.Ordinal) && (body.EndsWith(")") || body.EndsWith(");")))
                body = body.Substring(prefix.Length, body.Length-prefix.Length-(body.EndsWith(");")?2:1)).Trim();
            if (!body.StartsWith("{") || !body.EndsWith("}")) return null;
            try { return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(body); }
            catch (Exception)
            {
                // Read only the expected scalar flags from this exact portal envelope.
                var output = new Dictionary<string,object>();
                var flags = new Dictionary<string,object>();
                foreach (string key in new [] {"program_index","page_index","login_method","en_md5","password_cut","register_mode","ac_logout","result","code"})
                {
                    var fields = Regex.Matches(body, @"""" + key + @"""\s*:\s*(?:""([A-Za-z0-9_-]{1,40})""|([0-9]{1,8}))\s*(?=[,}])");
                    if (fields.Count != 1) continue;
                    var m = fields[0];
                    string value = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    if (key == "result" || key == "code") output.Add(key,value); else flags.Add(key,value);
                }
                if (flags.Count >= 5 && Regex.IsMatch(body, @"""data""\s*:\s*\{")) output.Add("data",flags);
                return output;
            }
        }

        static string RecordValue(Dictionary<string,object> data, string key)
        {
            object value;
            return data != null && data.TryGetValue(key,out value) ? Convert.ToString(value,CultureInfo.InvariantCulture) : "";
        }

        public static string ModernLogin(Cfg cfg, Adapter a, out bool verified, bool submit)
        {
            verified = false;
            const string host = "10.1.1.10";
            const string baseUrl = "http://10.1.1.10:801/eportal/";
            if (cfg.Get("portal.host","") != host || !AllowedCampusAdapter(cfg,a))
                return "未确认选中的校园网卡或校园 Wi-Fi，未提交";
            string landing = CampusRedirect(host,a);
            if (landing == null) return "未检测到需认证的校园网络，未提交";
            var page = Http(landing,"GET",null,a.Ip,4500,false,null);
            if (!page.Ok || page.Code != 200 || BrowserLoginEndpoint(page.Body,host) == null)
                return "未确认学校认证页版本，请用浏览器";
            var uri = new Uri(landing);
            string controller = QueryValue(uri,"wlanacip");
            string acName = QueryValue(uri,"wlanacname") ?? "";
            string mac = QueryValue(uri,"wlanusermac");
            IPAddress addr;
            if (String.IsNullOrEmpty(controller) || !IPAddress.TryParse(controller,out addr) ||
                controller != (a.Wireless ? cfg.Get("wireless.acIp",cfg.Get("portal.acIp","")) : cfg.Get("portal.acIp","")) || !Regex.IsMatch(mac ?? "", @"^[0-9A-Fa-f:-]{12,17}$") ||
                Regex.Replace(mac, "[:-]", "") != Regex.Replace(a.Mac, "[:-]", "").ToUpperInvariant() &&
                !String.Equals(Regex.Replace(mac,"[:-]",""),Regex.Replace(a.Mac,"[:-]",""), StringComparison.OrdinalIgnoreCase))
                return "门户与本机网卡信息不一致，未提交";
            string account = cfg.Get("account","");
            string carrier = cfg.Get("carrier","");
            if (account.Contains("@"))
            {
                var split = account.LastIndexOf('@');
                carrier = account.Substring(split);
                account = account.Substring(0,split);
            }
            if (!Regex.IsMatch(account,@"^[A-Za-z0-9_.-]{1,80}$") || !Regex.IsMatch(carrier,@"^(?:|@[A-Za-z0-9_.-]{1,20})$"))
                return "账号或运营商配置无法验证，未提交";
            string configQuery = EncodeQuery("program_index","","wlan_vlan_id","0","wlan_user_ip",Convert.ToBase64String(Encoding.UTF8.GetBytes(a.Ip)),
                "wlan_user_ipv6","","wlan_user_ssid","","wlan_user_areaid","","wlan_ac_ip",Convert.ToBase64String(Encoding.UTF8.GetBytes(controller)),
                "wlan_ap_mac","","gw_id","","callback","campus_cb");
            var response = BrowserJson(Http(baseUrl+"portal/page/loadConfig?"+configQuery,"GET",null,a.Ip,5000,false,landing));
            object d;
            if(response == null || !response.TryGetValue("data",out d)) return "无法读取认证配置，请用浏览器";
            var data = d as Dictionary<string,object>;
            string program = RecordValue(data,"program_index"), index = RecordValue(data,"page_index");
            if (RecordValue(data,"login_method") != "1" || RecordValue(data,"en_md5") != "0" || RecordValue(data,"password_cut") != "0" ||
                !Regex.IsMatch(program,@"^[A-Za-z0-9_-]{1,40}$") || !Regex.IsMatch(index,@"^[A-Za-z0-9_-]{1,40}$"))
                return "认证方式需要浏览器确认，未提交";
            var template = Http(baseUrl+"extern/"+program+"/"+index+"/pc.js","GET",null,a.Ip,5000,false,landing);
            if (!template.Ok || template.Code != 200 || !AllowsAutomaticTemplate(template.Body,carrier))
                return "认证页含额外验证或选项不匹配，请用浏览器";
            if (!submit) return "已验证网页配置和表单，未提交";
            if (!AllowedCampusAdapter(cfg,a) || CampusRedirect(host,a) == null) return "网络状态已变，未提交";
            string password = DecryptPassword(cfg);
            if (String.IsNullOrEmpty(password)) return "未保存本机密码，请用浏览器";
            string qs=EncodeQuery("login_method","1","user_account",account+carrier,"user_password",password,
                "wlan_user_ip",a.Ip,"wlan_user_ipv6","","wlan_user_mac",mac,"wlan_ac_ip",controller,
                "wlan_ac_name",acName,"jsVersion","4.2","terminal_type","1","lang","zh-cn","callback","campus_cb");
            var reply = BrowserJson(Http(baseUrl+"portal/login?"+qs,"GET",null,a.Ip,10000,false,landing));
            string accepted = RecordValue(reply,"result");
            if (accepted != "1" && accepted != "ok")
            {
                string code = RecordValue(reply,"code");
                return Regex.IsMatch(code,@"^[0-9]{1,5}$") ? "门户未确认登录（代码 "+code+"），请用浏览器" : "门户未确认登录，请用浏览器";
            }
            System.Threading.Thread.Sleep(1200);
            verified = CampusRedirect(host,a) == null && CheckPublic(a);
            return verified ? "新版登录成功，校园网外网已验证" : "门户返回成功，但该网卡的外网未通过验证";
        }


        public static bool CanAutoAttempt(PortalState st, bool alreadyAttempted)
        {
            return !alreadyAttempted && st.State == "offline" && st.Detail.Contains("送回校园网认证页");
        }

        public static PortalState GetState(Cfg cfg, Adapter a)
        {
            string host = cfg.Get("portal.host", "10.1.1.10");
            int port = cfg.GetInt("portal.port", 80);
            if (host == "10.1.1.10" && CampusRedirect(host, a) != null)
                return new PortalState { State = "offline", Marker = "0", Detail = "公网请求被送回校园网认证页，尚未放行" };
            var r = Http("http://" + host + ":" + port + "/", "GET", null, a.Ip, 8000, true, null);
            string marker = r.Ok ? Marker(r.Body) : null;
            return ClassifyState(r, marker != "0" && marker != "2" && CheckPublic(a));
        }


        static string FormValue(string s)
        {
            if (s == null) return "";
            if (s.IndexOfAny(new char[] { '&', '=', '+', '%', '#' }) >= 0) return Uri.EscapeDataString(s);
            return s;
        }

        public static string Login(Cfg cfg, Adapter a, out bool ok)
        {
            ok = false;
            string host = cfg.Get("portal.host", "10.1.1.10");
            int port = cfg.GetInt("portal.port", 80);
            string path = cfg.Get("portal.loginPath", "/eportal/?c=ACSetting&a=Login");
            string acIp = cfg.Get("portal.acIp", "");
            string acName = cfg.Get("portal.acName", "");

            string account = cfg.Get("account", "");
            if (account.Length == 0) return "未配置账号";
            string pwd = DecryptPassword(cfg);
            if (string.IsNullOrEmpty(pwd)) return "未配置密码";
            if (account.IndexOf('@') < 0) account += cfg.Get("carrier", "");

            string query = string.Format(
                "protocol=http:&hostname={0}&iTermType=1&wlanuserip={1}&wlanacip={2}&wlanacname={3}&mac={4}&enAdvert=0&queryACIP=0&loginMethod=1",
                host, a.Ip, acIp, acName, a.Mac);
            string url = string.Format("http://{0}:{1}{2}&{3}", host, port, path, query);
            string bodyText = string.Format("DDDDD={0}&upass={1}&R1=0&R2=&R3=0&R6=0&para=00&0MKKey=123456",
                FormValue(account), FormValue(pwd));
            byte[] body = Gbk.GetBytes(bodyText);

            // 不跟随跳转：成功页（marker 3）就在 200 响应里，加 -L 会被二次跳转吞掉
            var r = Http(url, "POST", body, a.Ip, 12000, false, "http://" + host + "/a79.htm");
            if (!r.Ok) return "请求失败：" + r.Error;

            string mk = Marker(r.Body);
            string msga = "";
            var m = Regex.Match(r.Body, "msga='([^']*)'");
            if (m.Success) msga = m.Groups[1].Value;

            if (mk == "3" || mk == "1")
            {
                ok = true;
                return mk == "3" ? "登录成功（门户确认）" : "已在线（会话已存在）";
            }
            if (mk == "2") return "登录失败：" + (msga.Length > 0 ? msga : "门户拒绝");
            return string.Format("未知响应 HTTP={0} marker='{1}'", r.Code, mk == null ? "" : mk);
        }

        public static string Logout(Cfg cfg, Adapter a)
        {
            return "首版未提供已验证的注销功能，请使用学校门户。";
        }

        // 密码：GUI 写 passwordEncC(Base64)，命令行写 passwordEnc(十六进制)，两种都认
        public static string DecryptPassword(Cfg cfg)
        {
            string c = cfg.Get("passwordEncC", "");
            if (c.Length > 0)
            {
                try
                {
                    byte[] raw = Convert.FromBase64String(c);
                    byte[] plain = ProtectedData.Unprotect(raw, null, DataProtectionScope.CurrentUser);
                    return Encoding.Unicode.GetString(plain);
                }
                catch { return ""; }
            }

            string ps = cfg.Get("passwordEnc", "");
            if (ps.Length > 0)
            {
                try
                {
                    byte[] bytes = HexToBytes(ps);
                    byte[] plain;
                    try
                    {
                        // PowerShell 的十六进制整块就是合法 DPAPI blob，直接解；剥前缀反而报 data is invalid
                        plain = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
                    }
                    catch
                    {
                        if (bytes.Length <= 20) throw;
                        byte[] t = new byte[bytes.Length - 20];
                        Array.Copy(bytes, 20, t, 0, t.Length);
                        plain = ProtectedData.Unprotect(t, null, DataProtectionScope.CurrentUser);
                    }
                    return Encoding.Unicode.GetString(plain);
                }
                catch { return ""; }
            }
            return cfg.Get("password", "");
        }

        public static bool EncryptPassword(Cfg cfg, string pwd)
        {
            try
            {
                byte[] b = ProtectedData.Protect(Encoding.Unicode.GetBytes(pwd), null, DataProtectionScope.CurrentUser);
                cfg.Set("passwordEncC", Convert.ToBase64String(b));
                cfg.Set("passwordEnc", "");
                cfg.Set("password", "");
                cfg.Save();
                return true;
            }
            catch { return false; }
        }

        static byte[] HexToBytes(string hex)
        {
            hex = Regex.Replace(hex, "[^0-9a-fA-F]", "");
            int n = hex.Length / 2;
            byte[] b = new byte[n];
            for (int i = 0; i < n; i++) b[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber);
            return b;
        }
    }

    // ---------------------------------------------------------------- 界面

    class ToolResult
    {
        public int Exit;
        public string Output = "";
    }

    class MainForm : Form
    {
        public static bool SuppressAuto = false;

        Cfg cfg;
        List<Adapter> adapters = new List<Adapter>();
        Timer tmrAuto = new Timer();
        Timer tmrSched = new Timer();
        bool busy;
        bool loading;
        string lastFireKey = "";
        string logPath = "";

        ComboBox cmbAdapter = new ComboBox();
        Label lblStatus = new Label();
        Label lblDetail = new Label();
        Button btnRefresh = new Button();
        Button btnLogin = new Button();
        Button btnLogout = new Button();
        Button btnTest = new Button();

        TextBox txtHost = new TextBox();
        TextBox txtAc = new TextBox();
        TextBox txtAccount = new TextBox();
        TextBox txtCarrier = new TextBox();
        TextBox txtPassword = new TextBox();
        Button btnSave = new Button();

        GroupBox gbSched = new GroupBox();
        CheckBox chkSched = new CheckBox();
        CheckBox chkForce = new CheckBox();
        ListBox lstTimes = new ListBox();
        TextBox txtTime = new TextBox();
        Button btnAddTime = new Button();
        Button btnDelTime = new Button();

        CheckBox chkAuto = new CheckBox();
        NumericUpDown numInterval = new NumericUpDown();
        CheckBox chkStartup = new CheckBox();
        CheckBox chkHotspot = new CheckBox();

        TextBox txtLog = new TextBox();

        public MainForm()
        {
            Text = "校园网自动认证  ·  Dr.COM eportal";
            ClientSize = new Size(620, 720);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            try { Font = new Font("Microsoft YaHei UI", 9F); } catch { }

            logPath = Path.Combine(Application.StartupPath, "campus-auth.log");
            cfg = Cfg.Load(Path.Combine(Application.StartupPath, "config.json"));

            BuildUi();
            LoadConfigToUi();
            if (!SuppressAuto)
            {
                RefreshAdapters();
                RefreshStatus();
                if (chkHotspot.Checked) EnsureHotspot();
            }
        }

        void BuildUi()
        {
            int y = 12;

            var l1 = new Label();
            l1.Text = "网卡"; l1.Location = new Point(14, y + 3); l1.AutoSize = true;
            Controls.Add(l1);

            cmbAdapter.Location = new Point(56, y);
            cmbAdapter.Width = 400;
            cmbAdapter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbAdapter.SelectedIndexChanged += delegate { RefreshStatus(); };
            Controls.Add(cmbAdapter);

            btnRefresh.Text = "刷新";
            btnRefresh.Location = new Point(466, y - 1);
            btnRefresh.Width = 66;
            btnRefresh.Click += delegate { RefreshAdapters(); RefreshStatus(); };
            Controls.Add(btnRefresh);

            y += 38;

            lblStatus.Text = "…";
            lblStatus.Location = new Point(14, y);
            lblStatus.Width = 580;
            lblStatus.Height = 30;
            lblStatus.Font = new Font(Font.FontFamily, 15F, FontStyle.Bold);
            lblStatus.ForeColor = Color.Gray;
            Controls.Add(lblStatus);

            y += 32;
            lblDetail.Text = "";
            lblDetail.Location = new Point(14, y);
            lblDetail.Width = 580;
            lblDetail.Height = 20;
            lblDetail.ForeColor = Color.DimGray;
            Controls.Add(lblDetail);

            y += 28;
            btnLogin.Text = "打开认证页";
            btnLogin.Location = new Point(14, y);
            btnLogin.Width = 110;
            btnLogin.Height = 32;
            btnLogin.Click += delegate { OpenPortalInBrowser(); };
            Controls.Add(btnLogin);

            btnLogout.Text = "注销未支持";
            btnLogout.Location = new Point(132, y);
            btnLogout.Width = 90;
            btnLogout.Height = 32;
            btnLogout.Click += delegate { DoLogout(); };
            btnLogout.Enabled = false;
            Controls.Add(btnLogout);

            btnTest.Text = "测试连接";
            btnTest.Location = new Point(230, y);
            btnTest.Width = 100;
            btnTest.Height = 32;
            btnTest.Click += delegate { RefreshStatus(); };
            Controls.Add(btnTest);

            y += 44;

            var gb = new GroupBox();
            gb.Text = "配置";
            gb.Location = new Point(14, y);
            gb.Size = new Size(580, 150);
            Controls.Add(gb);

            AddField(gb, "门户", txtHost, 12, 26, 190);
            AddField(gb, "AC", txtAc, 300, 26, 190);
            AddField(gb, "账号", txtAccount, 12, 66, 190);
            AddField(gb, "后缀", txtCarrier, 300, 66, 190);

            var lp = new Label();
            lp.Text = "密码"; lp.Location = new Point(12, 106); lp.AutoSize = true;
            gb.Controls.Add(lp);

            txtPassword.Location = new Point(56, 103);
            txtPassword.Width = 300;
            txtPassword.UseSystemPasswordChar = true;
            gb.Controls.Add(txtPassword);

            btnSave.Text = "保存";
            btnSave.Location = new Point(378, 101);
            btnSave.Width = 90;
            btnSave.Click += delegate { SaveConfigUi(); };
            gb.Controls.Add(btnSave);

            y += 160;

            // ---- 定时连接 ----
            gbSched.Text = "定时连接（到点执行，每天一次）";
            gbSched.Location = new Point(14, y);
            gbSched.Size = new Size(580, 140);
            Controls.Add(gbSched);

            chkSched.Text = "启用定时连接";
            chkSched.Location = new Point(12, 20);
            chkSched.AutoSize = true;
            chkSched.CheckedChanged += delegate { if (!loading) ApplySchedule(true); };
            gbSched.Controls.Add(chkSched);

            lstTimes.Location = new Point(12, 46);
            lstTimes.Size = new Size(300, 64);
            gbSched.Controls.Add(lstTimes);

            txtTime.Location = new Point(330, 46);
            txtTime.Width = 70;
            txtTime.Text = "07:00";
            gbSched.Controls.Add(txtTime);

            btnAddTime.Text = "添加";
            btnAddTime.Location = new Point(408, 45);
            btnAddTime.Width = 72;
            btnAddTime.Click += delegate { AddTime(); };
            gbSched.Controls.Add(btnAddTime);

            btnDelTime.Text = "删除";
            btnDelTime.Location = new Point(486, 45);
            btnDelTime.Width = 72;
            btnDelTime.Click += delegate { DelTime(); };
            gbSched.Controls.Add(btnDelTime);

            chkForce.Text = "到点强制重连（在线也先注销再登）";
            chkForce.Location = new Point(330, 78);
            chkForce.AutoSize = true;
            chkForce.ForeColor = Color.Firebrick;
            chkForce.CheckedChanged += delegate { if (!loading) ApplySchedule(true); };
            gbSched.Controls.Add(chkForce);

            var lHint = new Label();
            lHint.Text = "格式 HH:mm，例如 07:00 或 23:30；到点只执行一次";
            lHint.Location = new Point(12, 116);
            lHint.AutoSize = true;
            lHint.ForeColor = Color.DimGray;
            gbSched.Controls.Add(lHint);

            y += 148;

            chkAuto.Text = "自动保活";
            chkAuto.Location = new Point(14, y);
            chkAuto.AutoSize = true;
            chkAuto.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("auto.enabled", chkAuto.Checked);
                if (chkAuto.Checked) cfg.Set("auto.manualHold", false);
                cfg.Save();
                ApplyAutoMode(false);
            };
            Controls.Add(chkAuto);

            numInterval.Location = new Point(96, y - 2);
            numInterval.Width = 60;
            numInterval.Minimum = 1;
            numInterval.Maximum = 1440;
            numInterval.Value = 5;
            numInterval.ValueChanged += delegate { if (!loading) ApplyAutoMode(false); };
            Controls.Add(numInterval);

            var lmin = new Label();
            lmin.Text = "分钟检查一次"; lmin.Location = new Point(162, y + 2); lmin.AutoSize = true;
            Controls.Add(lmin);

            chkStartup.Text = "开机自启";
            chkStartup.Location = new Point(330, y);
            chkStartup.AutoSize = true;
            chkStartup.CheckedChanged += delegate { if (!loading) ApplyStartup(chkStartup.Checked); };
            Controls.Add(chkStartup);

            chkHotspot.Text = "自动开启热点";
            chkHotspot.Location = new Point(430, y);
            chkHotspot.AutoSize = true;
            chkHotspot.CheckedChanged += delegate
            {
                if (loading) return;
                cfg.Set("hotspot.auto", chkHotspot.Checked);
                cfg.Save();
                if (chkHotspot.Checked) EnsureHotspot();
            };
            Controls.Add(chkHotspot);

            y += 32;

            txtLog.Location = new Point(14, y);
            txtLog.Size = new Size(580, 720 - y - 16);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = Color.White;
            txtLog.Font = new Font("Consolas", 9F);
            Controls.Add(txtLog);

            tmrAuto.Tick += delegate { AutoTick(); };
            tmrSched.Tick += delegate { ScheduleTick(); };
        }

        void AddField(Control parent, string label, TextBox box, int x, int yy, int w)
        {
            var l = new Label();
            l.Text = label; l.Location = new Point(x, yy + 3); l.AutoSize = true;
            parent.Controls.Add(l);
            box.Location = new Point(x + 46, yy);
            box.Width = w;
            parent.Controls.Add(box);
        }

        // ---------- 日志 ----------

        void Log(string msg)
        {
            // 后台线程也会调用（登录、热点），必须切回 UI 线程
            if (IsHandleCreated && InvokeRequired)
            {
                BeginInvoke(new Action<string>(Log), msg);
                return;
            }
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            if (txtLog.TextLength > 20000) txtLog.Clear();
            txtLog.AppendText(line + Environment.NewLine);
            try
            {
                var fi = new FileInfo(logPath);
                if (fi.Exists && fi.Length > 512 * 1024) File.Delete(logPath);
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        void SetBusy(bool b, string what)
        {
            busy = b;
            btnLogin.Enabled = !b;
            btnLogout.Enabled = false;
            btnRefresh.Enabled = !b;
            btnTest.Enabled = !b;
            if (what != null) Log(what);
        }

        // ---------- 配置 ----------

        void LoadConfigToUi()
        {
            loading = true;

            txtHost.Text = cfg.Get("portal.host", "10.1.1.10");
            txtAc.Text = cfg.Get("portal.acIp", "");
            txtAccount.Text = cfg.Get("account", "");
            txtCarrier.Text = cfg.Get("carrier", "");
            string pwd = Portal.DecryptPassword(cfg);
            if (pwd.Length > 0) txtPassword.Text = pwd;
            numInterval.Value = Math.Max(1, Math.Min(1440, cfg.GetInt("watch.intervalSec", 300) / 60));
            chkAuto.Checked = cfg.GetBool("auto.enabled", false);
            chkStartup.Checked = StartupExists();
            chkHotspot.Checked = cfg.GetBool("hotspot.auto", false);

            lstTimes.Items.Clear();
            foreach (string t in cfg.GetList("schedule.times"))
                if (!lstTimes.Items.Contains(t)) lstTimes.Items.Add(t);
            chkSched.Checked = cfg.GetBool("schedule.enabled", false);
            chkForce.Checked = cfg.GetBool("schedule.force", false);

            loading = false;

            ApplyAutoMode(true);
            ApplySchedule(false);
        }

        void SaveConfigUi()
        {
            cfg.Set("portal.host", txtHost.Text.Trim());
            cfg.Set("portal.acIp", txtAc.Text.Trim());
            cfg.Set("account", txtAccount.Text.Trim());
            cfg.Set("carrier", txtCarrier.Text.Trim());
            if (txtPassword.TextLength > 0) Portal.EncryptPassword(cfg, txtPassword.Text);
            var selected = SelectedAdapter();
            if (selected != null) cfg.Set("interface", selected.Name);
            cfg.Set("watch.intervalSec", (int)numInterval.Value * 60);
            cfg.Set("auto.enabled", chkAuto.Checked);
            cfg.Set("auto.startWithWindows", chkStartup.Checked);
            cfg.Set("hotspot.auto", chkHotspot.Checked);
            cfg.SetList("schedule.times", TimesList());
            cfg.Set("schedule.enabled", chkSched.Checked);
            cfg.Set("schedule.force", chkForce.Checked);
            cfg.Save();
            Log("配置已保存（密码已用 DPAPI 加密）");
        }

        // ---------- 自动保活 ----------

        void ApplyAutoMode(bool quiet)
        {
            if (chkAuto.Checked)
            {
                if ((int)numInterval.Value < 1) numInterval.Value = 1;
                tmrAuto.Interval = (int)numInterval.Value * 60 * 1000;
                tmrAuto.Start();
                if (!quiet) Log("已开启自动保活，每 " + numInterval.Value + " 分钟检查一次");
            }
            else
            {
                tmrAuto.Stop();
                if (!quiet) Log("已关闭自动保活");
            }
        }

        readonly HashSet<string> modernOutages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void ModernAutoTick(Adapter a)
        {
            if (busy) return;
            if (cfg.GetBool("auto.manualHold",false)) { RefreshStatus(); return; }
            SetBusy(true, null);
            Task.Factory.StartNew(delegate
            {
                var st = Portal.GetState(cfg,a);
                string sourceId = a.Id ?? a.Name;
                if (st.State == "online" || st.State == "internet_only") modernOutages.Remove(sourceId);
                string note = null;
                if (Portal.CanAutoAttempt(st,modernOutages.Contains(sourceId)) && Portal.AllowedCampusAdapter(cfg,a))
                {
                    modernOutages.Add(sourceId);
                    bool ready;
                    note = Portal.ModernLogin(cfg,a,out ready,true);
                    if (ready) modernOutages.Remove(sourceId);
                    st = Portal.GetState(cfg,a);
                }
                if (!IsDisposed) BeginInvoke(new Action(delegate
                {
                    if (note != null) Log("校园网自动保活：" + note);
                    ApplyState(st,a);
                    SetBusy(false,null);
                    if (st.State == "online" || st.State == "internet_only") UpdateHotspot(a,chkHotspot.Checked);
                }));
            });
        }

        void AutoTick()
        {
            if (busy) return;
            Adapter a = SelectedAdapter();
            if (a == null) return;
            if (cfg.Get("portal.host", "10.1.1.10") == "10.1.1.10") { ModernAutoTick(a); return; }

            Task.Factory.StartNew(delegate
            {
                var st = Portal.GetState(cfg, a);
                if (st.State != "offline") { BeginInvoke(new Action(delegate { ApplyState(st, a); })); return; }
                bool ok;
                string res = Portal.Login(cfg, a, out ok);
                if (ok && chkHotspot.Checked) EnsureHotspot();
                BeginInvoke(new Action(delegate
                {
                    Log("自动保活：" + res);
                    RefreshStatus();
                }));
            });
        }

        // ---------- 定时连接 ----------

        List<string> TimesList()
        {
            var l = new List<string>();
            foreach (object o in lstTimes.Items) l.Add(Convert.ToString(o));
            return l;
        }

        void AddTime()
        {
            string t = txtTime.Text.Trim();
            if (!Regex.IsMatch(t, @"^([01]\d|2[0-3]):[0-5]\d$"))
            {
                Log("时间格式不对，应为 HH:mm，例如 07:00");
                return;
            }
            if (!lstTimes.Items.Contains(t))
            {
                lstTimes.Items.Add(t);
                lstTimes.Items[lstTimes.Items.Count - 1] = t;
            }
            ApplySchedule(true);
            Log("已添加定时连接：" + t);
        }

        void DelTime()
        {
            if (lstTimes.SelectedIndex < 0) { Log("先在列表里选中要删除的时间点"); return; }
            string t = Convert.ToString(lstTimes.SelectedItem);
            lstTimes.Items.RemoveAt(lstTimes.SelectedIndex);
            ApplySchedule(true);
            Log("已删除定时连接：" + t);
        }

        void ApplySchedule(bool save)
        {
            tmrSched.Interval = 20000;
            if (chkSched.Checked) tmrSched.Start(); else tmrSched.Stop();

            if (!save) return;
            cfg.SetList("schedule.times", TimesList());
            cfg.Set("schedule.enabled", chkSched.Checked);
            cfg.Set("schedule.force", chkForce.Checked);
            cfg.Save();
        }

        void ScheduleTick()
        {
            if (!chkSched.Checked) return;

            DateTime now = DateTime.Now;
            string hm = now.ToString("HH:mm");
            string key = now.ToString("yyyy-MM-dd") + " " + hm;
            if (key == lastFireKey) return;

            foreach (string t in TimesList())
            {
                if (t == hm && lstTimes.Items.Contains(t))
                {
                    lastFireKey = key;
                    FireScheduled();
                    return;
                }
            }
        }

        void FireScheduled()
        {
            Adapter a = SelectedAdapter();
            if (a == null) { Log("定时连接：没有可用网卡"); return; }

            if (cfg.Get("portal.host", "10.1.1.10") == "10.1.1.10")
            {
                Log("定时检查：仅在有线网未放行且无需额外验证时自动认证");
                ModernAutoTick(a);
                return;
            }
            bool force = chkForce.Checked;
            Log("定时连接触发 " + DateTime.Now.ToString("HH:mm") + (force ? "（强制重连）" : "（未在线才登）"));

            Task.Factory.StartNew(delegate
            {
                bool ok = false;
                string msg;
                var st = Portal.GetState(cfg, a);

                if (Portal.PortalAuthenticated(st) && !force)
                {
                    msg = "定时连接：门户已认证，跳过重复登录";
                }
                else if (Portal.PortalAuthenticated(st) && force)
                {
                    msg = Portal.Logout(cfg, a) + " → ";
                    System.Threading.Thread.Sleep(1500);
                    msg += Portal.Login(cfg, a, out ok);
                }
                else
                {
                    msg = Portal.Login(cfg, a, out ok);
                }

                if (ok && chkHotspot.Checked) EnsureHotspot();

                BeginInvoke(new Action(delegate
                {
                    Log(msg);
                    RefreshStatus();
                }));
            });
        }

        // ---------- 开机自启 ----------

        string StartupLink()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "CampusAuth.lnk");
        }

        bool StartupExists()
        {
            try { return File.Exists(StartupLink()); } catch { return false; }
        }

        void ApplyStartup(bool on)
        {
            try
            {
                string link = StartupLink();
                if (on)
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    if (t == null) { Log("无法创建快捷方式：WScript.Shell 不可用"); chkStartup.Checked = false; return; }
                    object sh = Activator.CreateInstance(t);
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod,
                        null, sh, new object[] { link });
                    Type sct = sc.GetType();
                    sct.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { Application.ExecutablePath });
                    sct.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { Application.StartupPath });
                    sct.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc,
                        new object[] { "校园网自动认证" });
                    sct.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                    Log("已加入开机自启");
                }
                else
                {
                    if (File.Exists(link)) File.Delete(link);
                    Log("已取消开机自启");
                }
                cfg.Set("auto.startWithWindows", on);
                cfg.Save();
            }
            catch (Exception ex)
            {
                Log("开机自启设置失败：" + ex.Message);
            }
        }

        // ---------- 移动热点 ----------

        string lastHotspotState = "";
        bool hotspotBusy;

        void EnsureHotspot()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(EnsureHotspot)); return; }
            UpdateHotspot(SelectedAdapter(),true);
        }

        void UpdateHotspot(Adapter a, bool start)
        {
            if (a == null || hotspotBusy || cfg.Get("portal.host","") != "10.1.1.10") return;
            string script = Path.Combine(Application.StartupPath,"hotspot.ps1");
            if(!File.Exists(script)) return;
            hotspotBusy = true;
            Task.Factory.StartNew(delegate
            {
                string state = "", result = "";
                try
                {
                    if(Portal.AllowedCampusAdapter(cfg,a))
                    {
                        string ps = Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
                        var r = RunTool(ps,"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                            "\" -Action " + (start ? "on" : "status") + " -InterfaceIndex " + a.Index.ToString(CultureInfo.InvariantCulture));
                        var m=Regex.Match(r.Output ?? "",@"(?m)^STATE=([A-Za-z]+) RESULT=([A-Za-z_]+)\s*$");
                        state=m.Success?m.Groups[1].Value:"Unknown";
                        result=m.Success?m.Groups[2].Value:"UNAVAILABLE";
                    }
                }
                catch(Exception) {state="Unknown";result="UNAVAILABLE";}
                if(!IsDisposed) BeginInvoke(new Action(delegate
                {
                    hotspotBusy=false;
                    if(state.Length==0) return;
                    if(state=="On" && (lastHotspotState!="On" || result=="STARTED")) Log("Windows 移动热点：已开启");
                    else if(state=="Off" && lastHotspotState!="Off") Log("Windows 移动热点：未开启");
                    else if(state=="Unknown" && lastHotspotState!="Unknown") Log("无法读取 Windows 热点状态，请查看移动热点设置");
                    if(start && state!="On" && result!="READ_ONLY") Log("Windows 尚未确认热点开启：" + result);
                    lastHotspotState=state;
                }));
            });
        }


        static string QuoteIfNeeded(string s)
        {
            return s.IndexOf(' ') >= 0 ? "\"" + s + "\"" : s;
        }

        static string Trim(string s)
        {
            if (s == null) return "";
            s = s.Trim().Replace("\r", " ").Replace("\n", " | ");
            return s.Length > 200 ? s.Substring(0, 200) : s;
        }

        static ToolResult RunTool(string exe, string arguments)
        {
            var psi = new System.Diagnostics.ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            using (var p = System.Diagnostics.Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                string e = p.StandardError.ReadToEnd();
                p.WaitForExit(20000);
                return new ToolResult { Exit = p.ExitCode, Output = o + " " + e };
            }
        }

        // ---------- 网卡 / 状态 ----------

        public void RefreshAdapters()
        {
            string preferred = SelectedAdapter() == null ? cfg.Get("interface", "auto") : SelectedAdapter().Name;
            adapters = Portal.GetAdapters();
            cmbAdapter.Items.Clear();
            foreach (var a in adapters) cmbAdapter.Items.Add(a);
            cmbAdapter.SelectedIndex = Portal.PreferredIndex(adapters, preferred);
        }

        Adapter SelectedAdapter()
        {
            return cmbAdapter.SelectedItem as Adapter;
        }

        public void RefreshStatus()
        {
            if (busy) return;
            Adapter a = SelectedAdapter();
            if (a == null)
            {
                lblStatus.Text = "未找到网卡";
                lblStatus.ForeColor = Color.Gray;
                lblDetail.Text = "请确认已连接校园网";
                return;
            }

            SetBusy(true, null);
            lblStatus.Text = "检测中…";
            lblStatus.ForeColor = Color.Gray;

            Task.Factory.StartNew(delegate
            {
                var st = Portal.GetState(cfg, a);
                BeginInvoke(new Action(delegate
                {
                    ApplyState(st, a);
                    SetBusy(false, null);
                    if (st.State == "online" || st.State == "internet_only") UpdateHotspot(a, false);
                }));
            });
        }

        void ApplyState(PortalState st, Adapter a)
        {
            switch (st.State)
            {
                case "online":
                    lblStatus.Text = "● 已认证，外网可用";
                    lblStatus.ForeColor = Color.SeaGreen;
                    break;
                case "limited":
                    lblStatus.Text = "● 已认证，外网探测未通过";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
                case "internet_only":
                    lblStatus.Text = "● 外网可用，校园认证未确认";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
                case "offline":
                    lblStatus.Text = "● 未认证";
                    lblStatus.ForeColor = Color.Firebrick;
                    break;
                default:
                    lblStatus.Text = "● 状态未知";
                    lblStatus.ForeColor = Color.DarkOrange;
                    break;
            }
            lblDetail.Text = a.Name + " · " + a.Ip + "  ·  " + st.Detail;
            Log("状态：" + st.State + "（" + st.Detail + "）");
        }

        // ---------- 动作 ----------

        void OpenPortalInBrowser()
        {
            Adapter a = SelectedAdapter();
            if (a == null) { Log("没有可用网卡"); return; }
            string host = cfg.Get("portal.host", "10.1.1.10");
            if (host != "10.1.1.10") { DoLogin(false); return; }
            SetBusy(true, "正在找当前网卡的校园网认证页…");
            Task.Factory.StartNew(delegate
            {
                string landing = Portal.CampusRedirect(host, a);
                BeginInvoke(new Action(delegate
                {
                    SetBusy(false, null);
                    if (String.IsNullOrEmpty(landing))
                    {
                        Log("未发现该网卡的认证跳转；没有提交账号或密码");
                        RefreshStatus();
                        return;
                    }
                    try
                    {
                        var info = new System.Diagnostics.ProcessStartInfo(landing);
                        info.UseShellExecute = true;
                        System.Diagnostics.Process.Start(info);
                        Log("已打开学校认证页，完成网页登录后可点「测试连接」");
                    }
                    catch (Exception) { Log("未能打开系统浏览器"); }
                }));
            });
        }

        void DoLogin(bool force)
        {
            Adapter a = SelectedAdapter();
            if (a == null) { Log("没有可用网卡"); return; }
            if (txtPassword.TextLength == 0) { Log("请先填写密码"); return; }

            cfg.Set("portal.host", txtHost.Text.Trim());
            cfg.Set("portal.acIp", txtAc.Text.Trim());
            cfg.Set("account", txtAccount.Text.Trim());
            cfg.Set("carrier", txtCarrier.Text.Trim());
            Portal.EncryptPassword(cfg, txtPassword.Text);

            SetBusy(true, "开始登录…");
            Task.Factory.StartNew(delegate
            {
                var st = Portal.GetState(cfg, a);
                if (Portal.PortalAuthenticated(st) && !force)
                {
                    BeginInvoke(new Action(delegate
                    {
                        Log("门户已认证，跳过重复登录；请查看外网检测结果");
                        ApplyState(st, a);
                        SetBusy(false, null);
                    }));
                    return;
                }

                bool ok;
                string res = Portal.Login(cfg, a, out ok);
                if (ok && chkHotspot.Checked) EnsureHotspot();
                BeginInvoke(new Action(delegate
                {
                    Log(res);
                    SetBusy(false, null);
                    RefreshStatus();
                }));
            });
        }

        void DoLogout()
        {
            Adapter a = SelectedAdapter();
            if (a == null) { Log("没有可用网卡"); return; }
            if (MessageBox.Show("确定注销当前校园网有线会话？注销会断开有线，并暂停自动保活；重新勾选自动保活即可恢复。", "确认",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;

            if (cfg.Get("portal.host","") == "10.1.1.10")
            {
                if (a.Name != cfg.Get("interface","")) { Log("未选中校园有线网卡，未注销"); return; }
                cfg.Set("auto.manualHold",true);
                if (chkAuto.Checked) chkAuto.Checked = false; else cfg.Save();
            }
            SetBusy(true, "正在注销…");
            Task.Factory.StartNew(delegate
            {
                string res = Portal.Logout(cfg, a);
                BeginInvoke(new Action(delegate
                {
                    Log(res);
                    SetBusy(false, null);
                    RefreshStatus();
                }));
            });
        }
    }

    // ---------------------------------------------------------------- 入口

    static class Program
    {
        static string CrashPath
        {
            get { return Path.Combine(Application.StartupPath, "crash.log"); }
        }

        static void LogCrash(object ex)
        {
            try
            {
                File.AppendAllText(CrashPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + (ex == null ? "UnknownError" : ex.GetType().Name) + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool gui = args.Length == 0;
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
                {
                    LogCrash(e.Exception);
                    MessageBox.Show("程序出错：" + e.Exception.GetType().Name + "\r\n\r\n详情见本目录下的 crash.log",
                        "校园网自动认证", MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    LogCrash(e.ExceptionObject);
                };
                Run(args);
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                if (gui)
                {
                    MessageBox.Show("启动失败：" + ex.GetType().Name + "\r\n\r\n详情见本目录下的 crash.log",
                        "校园网自动认证", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static void Run(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
