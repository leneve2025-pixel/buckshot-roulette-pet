using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DemonPet
{
    public class Config
    {
        public string base_url = "https://api.deepseek.com/v1";
        public string api_key = "";
        public string model = "";
        public string balance_url = "";
        public double yuan_per_cell = 10.0;   // 10 元 = 1 格电
        public double scale = 1.0;
        // 已应用过的更新版本号，防止服务器版本号没变时反复下载
        public string updated_to = "";
        public bool sound = true;   // 游戏原声音效开关
        // 名单地址不放在配置文件里，见 CreditsSource.cs（来源：互联网）

        public static Config Load(string path)
        {
            var c = new Config();
            try
            {
                if (!File.Exists(path)) return c;
                string text = File.ReadAllText(path, Encoding.UTF8);
                var d = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
                if (d == null) return c;
                c.base_url = GetStr(d, "base_url", c.base_url);
                c.api_key = GetStr(d, "api_key", c.api_key);
                c.model = GetStr(d, "model", c.model);
                c.balance_url = GetStr(d, "balance_url", c.balance_url);
                c.yuan_per_cell = GetNum(d, "yuan_per_cell", c.yuan_per_cell);
                c.scale = GetNum(d, "scale", c.scale);
                c.updated_to = GetStr(d, "updated_to", c.updated_to);
                c.sound = GetBool(d, "sound", c.sound);
            }
            catch { }
            if (c.yuan_per_cell < 0.01) c.yuan_per_cell = 0.01;
            if (c.scale < 0.5) c.scale = 0.5;
            if (c.scale > 2.2) c.scale = 2.2;
            return c;
        }

        public void Save(string path)
        {
            try
            {
                var js = new JavaScriptSerializer();
                var sb = new StringBuilder();
                sb.Append("{\n");
                sb.AppendFormat("  \"base_url\": {0},\n", js.Serialize(base_url ?? ""));
                sb.AppendFormat("  \"api_key\": {0},\n", js.Serialize(api_key ?? ""));
                sb.AppendFormat("  \"model\": {0},\n", js.Serialize(model ?? ""));
                sb.AppendFormat("  \"balance_url\": {0},\n", js.Serialize(balance_url ?? ""));
                sb.AppendFormat("  \"yuan_per_cell\": {0},\n", Num(yuan_per_cell));
                sb.AppendFormat("  \"scale\": {0},\n", Num(scale));
                sb.AppendFormat("  \"updated_to\": {0},\n", js.Serialize(updated_to ?? ""));
                sb.AppendFormat("  \"sound\": {0}\n", sound ? "true" : "false");
                sb.Append("}");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string Num(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

        static string GetStr(Dictionary<string, object> d, string k, string def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null) return Convert.ToString(v, CultureInfo.InvariantCulture);
            return def;
        }

        static double GetNum(Dictionary<string, object> d, string k, double def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
                catch { }
            }
            return def;
        }

        static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v;
            if (d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToBoolean(v, CultureInfo.InvariantCulture); }
                catch { }
            }
            return def;
        }
    }
}
