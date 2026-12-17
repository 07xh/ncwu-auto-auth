// NCWU 校园网自动认证
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CampusAuth
{
    class Cfg
    {
        public Dictionary<string, object> Root = new Dictionary<string, object>();
        public string FilePath = "";
        public bool CanSave = true;
        public string LoadError = "";

        static JavaScriptSerializer Ser()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = 4 * 1024 * 1024;
            return s;
        }

        static void ValidateRoot(Dictionary<string, object> root)
        {
            foreach (string section in new[] { "portal", "watch", "auto", "schedule", "wireless", "hotspot" })
            {
                object value;
                if (root.TryGetValue(section, out value) && !(value is Dictionary<string, object>))
                    throw new InvalidDataException("Invalid configuration section: " + section);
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
                    string txt = File.ReadAllText(path, Encoding.UTF8);
                    var d = Ser().Deserialize<Dictionary<string, object>>(txt);
                    if (d == null) throw new InvalidDataException("Configuration root must be a JSON object.");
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
