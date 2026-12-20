// NCWU 校园网自动认证
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CampusAuth
{
    class Cfg
    {
        public Dictionary<string, object> Root = new Dictionary<string, object>();
        public string FilePath = "";
        public bool CanSave = true;
        public string LoadError = "";

        const int MaxConfigBytes = 256 * 1024;
        internal const int MaxConfigBytesForTest = MaxConfigBytes;

        static JavaScriptSerializer Ser()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = MaxConfigBytes;
            s.RecursionLimit = 32;
            return s;
        }

        static Dictionary<string, object> Section(Dictionary<string, object> root, string name)
        {
            object value;
            if (!root.TryGetValue(name, out value)) return null;
            var section = value as Dictionary<string, object>;
            if (section == null) throw new InvalidDataException("Invalid configuration section: " + name);
            return section;
        }

        static void ValidateString(Dictionary<string, object> section, string name)
        {
            object value;
            if (section != null && section.TryGetValue(name, out value) && !(value is string))
                throw new InvalidDataException("Invalid string field: " + name);
        }

        static void ValidateBoolean(Dictionary<string, object> section, string name)
        {
            object value;
            if (section != null && section.TryGetValue(name, out value) && !(value is bool))
                throw new InvalidDataException("Invalid boolean field: " + name);
        }

        static void ValidateInteger(Dictionary<string, object> section, string name, long min, long max)
        {
            object value;
            if (section == null || !section.TryGetValue(name, out value)) return;
            if (!(value is int) && !(value is long) && !(value is short) && !(value is byte))
                throw new InvalidDataException("Invalid integer field: " + name);
            long number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            if (number < min || number > max)
                throw new InvalidDataException("Out-of-range field: " + name);
        }

        static void ValidateRoot(Dictionary<string, object> root)
        {
            if (root == null) throw new InvalidDataException("Configuration root must be an object.");
            foreach (string name in new[] { "account", "carrier", "interface", "passwordEncC", "passwordEnc", "password" })
                ValidateString(root, name);

            var portal = Section(root, "portal");
            ValidateString(portal, "host");
            ValidateString(portal, "acIp");
            ValidateString(portal, "acName");
            ValidateInteger(portal, "port", 1, 65535);
            ValidateBoolean(portal, "allowInsecureHttp");

            var watch = Section(root, "watch");
            ValidateInteger(watch, "intervalSec", 30, 86400);

            var auto = Section(root, "auto");
            ValidateBoolean(auto, "enabled");
            ValidateBoolean(auto, "preferWireless");
            ValidateBoolean(auto, "startWithWindows");
            ValidateBoolean(auto, "manualHold");

            var schedule = Section(root, "schedule");
            ValidateBoolean(schedule, "enabled");
            foreach (string field in new[]{"lastRun","pending"})
            {
                object value;
                DateTime parsed;
                if (schedule!=null && schedule.TryGetValue(field,out value) &&
                    !DateTime.TryParseExact(value as string,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))
                    throw new InvalidDataException("Invalid schedule timestamp");
            }
            object times;
            if (schedule != null && schedule.TryGetValue("times", out times))
            {
                var list = times as System.Collections.IList;
                if (list == null) throw new InvalidDataException("schedule.times must be an array.");
                foreach (object item in list)
                    if (!(item is string) || !Regex.IsMatch((string)item, @"^([01]\d|2[0-3]):[0-5]\d$"))
                        throw new InvalidDataException("Invalid schedule time.");
            }

            var wireless = Section(root, "wireless");
            ValidateString(wireless, "ssid");
            ValidateString(wireless, "acIp");

            var hotspot = Section(root, "hotspot");
            ValidateBoolean(hotspot, "auto");
        }

        static string ReadBoundedConfig(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxConfigBytes)
                    throw new InvalidDataException("ConfigurationTooLarge");
                using (var buffer = new MemoryStream())
                {
                    var chunk = new byte[8192];
                    int total = 0, count;
                    while ((count = stream.Read(chunk, 0, Math.Min(chunk.Length, MaxConfigBytes + 1 - total))) > 0)
                    {
                        total += count;
                        if (total > MaxConfigBytes) throw new InvalidDataException("ConfigurationTooLarge");
                        buffer.Write(chunk, 0, count);
                    }
                    string text = new UTF8Encoding(false, true).GetString(buffer.ToArray());
                    return text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;
                }
            }
        }

        public static Cfg Load(string path)
        {
            var c = new Cfg();
            c.FilePath = path;
            if (File.Exists(path))
            {
                try
                {
                    string txt = ReadBoundedConfig(path);
                    var d = Ser().Deserialize<Dictionary<string, object>>(txt);
                    ValidateRoot(d);
                    c.Root = d;
                }
                catch (Exception ex)
                {
                    c.CanSave = false;
                    c.LoadError = ex.GetType().Name;
                }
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
            var raw = GetRaw(dotted); var arr = raw is string ? null : raw as System.Collections.IEnumerable;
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

        public void Remove(string dotted)
        {
            string[] parts = dotted.Split('.');
            Dictionary<string, object> cur = Root;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                object next;
                if (!cur.TryGetValue(parts[i], out next)) return;
                cur = next as Dictionary<string, object>;
                if (cur == null) return;
            }
            cur.Remove(parts[parts.Length - 1]);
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

        public Cfg Snapshot()
        {
            return new Cfg
            {
                FilePath = FilePath,
                Root = Ser().Deserialize<Dictionary<string,object>>(Ser().Serialize(Root)),
                CanSave = CanSave,
                LoadError = LoadError
            };
        }

        public bool Save()
        {
            if (!CanSave) return false;
            string temp = null;
            try
            {
                ValidateRoot(Root);
                string destination = Path.GetFullPath(FilePath);
                string dir = Path.GetDirectoryName(destination);
                Directory.CreateDirectory(dir);
                temp = Path.Combine(dir,".ncwu-"+Guid.NewGuid().ToString("N")+".tmp");
                File.WriteAllText(temp,Ser().Serialize(Root),new UTF8Encoding(false));
                if(File.Exists(destination)) File.Replace(temp,destination,null);
                else File.Move(temp,destination);
                return true;
            }
            catch(Exception) { return false; }
            finally { if(temp!=null && File.Exists(temp)) try {File.Delete(temp);}catch(Exception){} }
        }

    }

    // ---------------------------------------------------------------- 网卡 / 门户
}
