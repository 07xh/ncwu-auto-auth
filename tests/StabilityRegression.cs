using System;
using System.IO;
using System.Text;

namespace CampusAuth
{
    class StabilityRegression
    {
        static int Main()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ncwu-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "test.json");
                var cfg = Cfg.Load(path);
                if (!cfg.CanSave) throw new Exception("new configuration should be writable");
                cfg.Set("wireless.ssid", "Ncwu");
                var copy = cfg.Snapshot();
                cfg.Set("wireless.ssid", "changed");
                if (copy.Get("wireless.ssid", "") != "Ncwu" || !cfg.Save()) throw new Exception("snapshot or initial save failed");
                cfg.Set("wireless.ssid", "second");
                if (!cfg.Save() || Cfg.Load(path).Get("wireless.ssid", "") != "second") throw new Exception("atomic save failed");
                if (Cfg.Load(dir).Save()) throw new Exception("directory path unexpectedly saved");

                string brokenPath = Path.Combine(dir, "broken.json");
                File.WriteAllText(brokenPath, "{", new UTF8Encoding(false));
                string original = File.ReadAllText(brokenPath);
                var broken = Cfg.Load(brokenPath);
                if (broken.CanSave || String.IsNullOrEmpty(broken.LoadError)) throw new Exception("corrupt config was not marked invalid");
                if (broken.Save() || File.ReadAllText(brokenPath) != original) throw new Exception("corrupt config was overwritten");
                var brokenCopy = broken.Snapshot();
                if (brokenCopy.CanSave || brokenCopy.Save()) throw new Exception("invalid state was lost in snapshot");

                string shapePath = Path.Combine(dir, "wrong-shape.json");
                string wrongShape = "{\"portal\":[]}";
                File.WriteAllText(shapePath, wrongShape, new UTF8Encoding(false));
                var malformed = Cfg.Load(shapePath);
                if (malformed.CanSave || malformed.Save() || File.ReadAllText(shapePath) != wrongShape)
                    throw new Exception("valid JSON with malformed section shape was accepted");

                string oversizedPath = Path.Combine(dir, "oversized.json");
                File.WriteAllText(oversizedPath, new string(' ', Cfg.MaxConfigBytesForTest + 1), new UTF8Encoding(false));
                var oversized = Cfg.Load(oversizedPath);
                if (oversized.CanSave || oversized.Save()) throw new Exception("oversized config was not rejected");

                string wrongTypePath = Path.Combine(dir, "wrong-type.json");
                File.WriteAllText(wrongTypePath, "{\"portal\":{\"port\":\"80\"}}", new UTF8Encoding(false));
                if (Cfg.Load(wrongTypePath).CanSave) throw new Exception("wrong config field type was accepted");

                var legacy = new Cfg();
                legacy.Set("password", "plaintext-must-not-be-used");
                if (Portal.DecryptPassword(legacy) != "" || !Portal.HasLegacyPlaintextPassword(legacy))
                    throw new Exception("legacy plaintext password was still readable");

                var fields = "<input name=\"DDDDD\" type=\"text\"><input name=\"upass\" type=\"PASSWORD\"><input name=\"captcha\" type=\"hidden\">";
                if (!Portal.AllowsAutomaticTemplate(fields + "<select name=\"ISP_select\"><option value=\"@cmcc\">X</option></select>", "@cmcc") ||
                    Portal.AllowsAutomaticTemplate(fields + "<select name=\"ISP_select\"><option value=\"@unicom\">X</option></select><select name=\"Other\"><option value=\"@cmcc\">Y</option></select>", "@cmcc"))
                    throw new Exception("ISP field validation failed");

                Console.WriteLine("PASS atomic save, corrupt-config preservation, snapshots and ISP validation");
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.Message); return 1; }
            finally
            {
                try { foreach (var file in Directory.GetFiles(dir)) File.Delete(file); Directory.Delete(dir); } catch { }
            }
        }
    }
}