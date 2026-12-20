using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DemonPet
{
    // 自动更新：
    //   api/update  -> {"version":"1.2.3"}，比本地 AppVersion 高就继续
    //   api/updata  -> 下载 update.zip，解压后覆盖 exe / assets（config.json 保留用户配置）
    // 覆盖方式：运行中的 exe 先改名 old_version.exe，再复制新 exe，启动新版，
    // 新版启动时 Updater.Cleanup() 删掉旧文件，全程不需要 bat 脚本。
    internal static class Updater
    {
        public const string AppVersion = "1.0.10";

        static string Decode(string s)
        {
            try
            {
                byte[] b = Convert.FromBase64String(s);
                for (int i = 0; i < b.Length; i++) b[i] ^= 0x3C;
                return Encoding.UTF8.GetString(b);
            }
            catch { return ""; }
        }
        // 内部文件名同样 XOR+Base64，二进制里不留明文
        const string OldExeEnc = "U1BYY0pZTk9VU1ISWURZ";
        const string PkgEnc = "SUxYXUhZY0xXWw==";
        static string OldExe { get { return Decode(OldExeEnc); } }
        static string PkgDir { get { return Decode(PkgEnc); } }

        public static int CompareVersion(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) a = "0";
            if (string.IsNullOrEmpty(b)) b = "0";
            var pa = a.Split('.');
            var pb = b.Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = 0, y = 0;
                int.TryParse((i < pa.Length ? pa[i] : "0").Trim(), out x);
                int.TryParse((i < pb.Length ? pb[i] : "0").Trim(), out y);
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        public static string ParseVersion(string json)
        {
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
                object v;
                if (root != null && root.TryGetValue("version", out v) && v != null)
                    return Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            }
            catch { }
            return "";
        }

        // 新版启动时清理上次更新留下的旧文件与解压目录，顺带清残留的临时下载包
        public static void Cleanup()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                string old = Path.Combine(dir, OldExe);
                if (File.Exists(old)) File.Delete(old);
                string pkg = Path.Combine(dir, PkgDir);
                if (Directory.Exists(pkg)) Directory.Delete(pkg, true);
                string tmp = Path.GetTempPath();
                foreach (var f in Directory.GetFiles(tmp, "demon_pet_update*.zip"))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        // 并发锁：一次只允许一个更新流程，防止连点导致并发下载撞临时文件
        static int applying = 0;
        public static bool TryBegin() { return Interlocked.Exchange(ref applying, 1) == 0; }
        public static void End() { Interlocked.Exchange(ref applying, 0); }

        // 下载进度回调（0~100，线程安全方由调用方自己 BeginInvoke）；total 未知时不回调
        public static Action<int> Progress;

        internal static void Log(string msg)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update.log"),
                    DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\r\n");
            }
            catch { }
        }

        // 后台线程调用：下载 + 解压 + 覆盖 + 启动新 exe
        // form 用来最后关闭自己；version 是远端版本号（成功后写进 config.updated_to）
        public static string Apply(PetForm form, Config cfg, string cfgPath, string remoteVersion)
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            // 唯一临时文件名：连点 / 多开也不会互相锁文件
            string zipPath = Path.Combine(Path.GetTempPath(), "demon_pet_update_" + Guid.NewGuid().ToString("N") + ".zip");
            string pkg = Path.Combine(dir, PkgDir);

            // 1. 下载 zip（走系统代理，如 Watt；失败自动重试 3 次，间隔 2 秒）
            Log("apply: version " + remoteVersion);
            Exception lastNet = null;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(CreditsSource.Updata);
                    req.Timeout = 60000;
                    req.ReadWriteTimeout = 60000;
                    req.UserAgent = "demon-pet/9.0";
                    using (var resp = req.GetResponse())
                    using (var net = resp.GetResponseStream())
                    using (var fs = File.Create(zipPath))
                    {
                        // 分块下载并回报进度（0~100），total 未知就不报
                        long total = resp.ContentLength, done = 0;
                        int lastPct = -1;
                        var buf = new byte[8192];
                        int r;
                        while ((r = net.Read(buf, 0, buf.Length)) > 0)
                        {
                            fs.Write(buf, 0, r);
                            done += r;
                            if (total > 0)
                            {
                                int pct = (int)(done * 100 / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    var h = Progress;
                                    if (h != null) { try { h(pct); } catch { } }
                                }
                            }
                        }
                    }
                    if (new FileInfo(zipPath).Length < 64)
                        throw new Exception("下载内容不是有效的更新包");
                    // 让 100% 的画面停留一下，肉眼能看见"下载完成"
                    Thread.Sleep(1200);
                    lastNet = null;
                    break;
                }
                catch (Exception e)
                {
                    lastNet = e;
                    try { File.Delete(zipPath); } catch { }
                    if (attempt < 3)
                    {
                        Log("apply download retry " + attempt + ": " + e.Message);
                        Thread.Sleep(2000);
                    }
                }
            }
            if (lastNet != null) throw lastNet;

            // 2. 解压
            if (Directory.Exists(pkg)) Directory.Delete(pkg, true);
            ZipFile.ExtractToDirectory(zipPath, pkg);
            File.Delete(zipPath);

            // 3. zip 里可能带一层目录，取包含 exe 的那一层
            string src = pkg;
            var exes = Directory.GetFiles(pkg, "*.exe", SearchOption.AllDirectories);
            if (exes.Length > 0)
            {
                string parent = Path.GetDirectoryName(exes[0]);
                if (parent != pkg) src = parent;
            }
            if (Directory.GetFiles(src, "*.exe", SearchOption.TopDirectoryOnly).Length == 0)
                throw new Exception("更新包里没有 exe");

            // 4. 旧 exe 改名（运行中的 exe 允许 rename），其余文件直接覆盖
            string oldExe = Path.Combine(dir, OldExe);
            if (File.Exists(oldExe)) File.Delete(oldExe);
            File.Move(exePath, oldExe);
            CopyOver(src, dir);

            // 5. 记录版本号，防止服务器版本不变时反复更新
            cfg.updated_to = remoteVersion;
            cfg.Save(cfgPath);

            // 6. 启动新版，关掉自己；新版启动时 Cleanup() 删 old_version.exe 和 update_pkg
            string newExe = Path.Combine(dir, Path.GetFileName(exePath));
            Process.Start(new ProcessStartInfo(newExe) { UseShellExecute = true });
            form.BeginInvoke(new Action(form.Close));
            return "OK";
        }

        static void CopyOver(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            foreach (var f in Directory.GetFiles(srcDir))
            {
                string name = Path.GetFileName(f);
                // 保留用户配置：更新包里的 config.json 不覆盖已存在的
                if (name.Equals("config.json", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(Path.Combine(dstDir, name))) continue;
                File.Copy(f, Path.Combine(dstDir, name), true);
            }
            foreach (var d in Directory.GetDirectories(srcDir))
                CopyOver(d, Path.Combine(dstDir, Path.GetFileName(d)));
        }
    }
}
