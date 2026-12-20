using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DemonPet
{
    public class PetForm : Form
    {
        // 基础设计尺寸（scale = 1 时的逻辑像素）
        const int BASE_W = 300, BASE_H = 400, BASE_FRAME_H = 240, BASE_FACE = 200;
        const int BASE_FACE_X = 50, BASE_FACE_Y = 10, BASE_INFO_Y = 245;

        static readonly double[] ScalePresets = { 0.7, 1.0, 1.3, 1.6 };
        static readonly string[] ScaleNames = { "小", "中", "大", "特大" };

        string baseDir, cfgPath, cfgPtr;
        Config cfg;

        // 素材（ARGB 源图）
        Bitmap srcFace, srcHurt, srcCig, srcSmoke, srcEgg, srcMagWood, srcMagMetal, srcGunMetal, srcZippo;
        // 游戏解包音效（WAV）
        SoundPlayer sfxBang, sfxClick, sfxRack, sfxSmoke, sfxMag;

        // 缩放后的渲染结果（keyed：透明处为洋红）
        double dpi = 1.0;
        double scale = 1.0;
        int W, H;
        Bitmap bmpIdle, bmpHurt, bmpFlash, bmpDead, bmpInfo, bmpEgg;
        Bitmap faceCache;   // 缩放好的脸图缓存（idle 帧余额变了要重建，避免重复缩放）
        readonly List<Bitmap> smokeFrames = new List<Bitmap>();
        readonly List<Bitmap> updateFrames = new List<Bitmap>();
        readonly List<Bitmap> shootFrames = new List<Bitmap>();   // 开枪举枪动画帧
        string pendingShot;   // "click" 空弹 / "bang" 中弹，举枪 0.3s 后结算
        Bitmap curFrame;
        int curDx, curDy;

        // 运行状态
        string state = "idle";
        DateTime stateT0 = DateTime.Now;
        DateTime shakeUntil = DateTime.MinValue;
        DateTime birth = DateTime.Now;
        bool dragging, dragMoved;
        Point dragStartCursor, dragStartLoc;
        readonly Random rnd = new Random();

        // 余额/电量
        double? bal = null;
        double? lastBal = null;
        bool hasLast = false;
        string sym = "¥";
        string modelName = "";
        int cells = 0;
        bool updProg = false; int updPct = -1;

        class FloatItem { public Bitmap bmp; public DateTime t0; public float y0; }
        readonly List<FloatItem> floats = new List<FloatItem>();

        // 彩蛋：设置里的制作人员名单中，点 QQ 号累计 10 下才出制作人员画面
        int eggTaps = 0;
        const int EggTaps = 10;
        const int TestTaps = 15;   // 点满 15 次开发人员 → 打开测试面板
        const double EggDuration = 3.2;
        public int CreditTaps { get { return eggTaps; } }
        bool testProgRun;

        // 制作人员 / 鸣谢名单（来源：互联网 JSON；断网时保留一份离线保底）
        volatile string creditsRaw = null;
        volatile bool creditsOnline = false;
        volatile string creditsError = "";
        public bool CreditsOnline { get { return creditsOnline; } }
        public string CreditsError { get { return creditsError; } }

        readonly Timer tickTimer = new Timer();
        readonly Timer pollTimer = new Timer();
        volatile bool fetching = false;
        double spent = 0;   // 本次运行累计被扣的金额（每次检测到余额下降就累加）

        public PetForm()
        {
            baseDir = AppDomain.CurrentDomain.BaseDirectory;
            cfgPath = Path.Combine(baseDir, "config.json");
            cfg = Config.Load(cfgPath);
            // 首次运行（没有 config.json，别人的机器）→ 自动生成默认配置
            if (!File.Exists(cfgPath)) cfg.Save(cfgPath);
            cfgPtr = cfgPath;

            try { using (var g0 = Graphics.FromHwnd(IntPtr.Zero)) { dpi = g0.DpiX / 96.0; } } catch { dpi = 1.0; }
            if (dpi < 1.0) dpi = 1.0;

            LoadAssets();

            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            StartPosition = FormStartPosition.Manual;

            ApplyScale(cfg.scale);
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - W - Sc(40), wa.Bottom - H - Sc(70));

            tickTimer.Interval = 30;
            tickTimer.Tick += delegate { OnTick(); };
            tickTimer.Start();

            InitBalance();
            // 每秒刷新一次余额（每次响应和上次对比 → 检测被扣了多少钱）
            pollTimer.Interval = 1000;
            pollTimer.Tick += delegate { RefreshBalance(); };
            pollTimer.Start();

            // 后台拉一次互联网上的制作人员 / 鸣谢名单 JSON
            Task.Run(delegate { FetchCredits(); });

            // 启动后静默检查一次更新（api/update 比版本，高就自动下载 zip 重启）
            // 用 Task.Delay 而非 System.Threading.Timer：后者无引用时会被 GC 回收导致回调丢失
            Updater.Progress = delegate (int pct) { ShowUpdateProgress(pct); };
            Task.Run(async delegate
            {
                await Task.Delay(4000);
                CheckUpdate(true);
            });
            Updater.Log("ctor: update check scheduled (4s)");
        }

        // ---------------- 基础工具 ----------------
        int Sc(double v) { return (int)Math.Round(v * scale); }

        void LoadAssets()
        {
            string dir = Path.Combine(baseDir, "assets");
            try
            {
                srcFace = ToARGB(new Bitmap(Path.Combine(dir, "demon_face.png")));
                srcHurt = ToARGB(new Bitmap(Path.Combine(dir, "demon_hurt.png")));
                srcCig = ToARGB(new Bitmap(Path.Combine(dir, "demon_cig.png")));
                srcSmoke = BoostAlpha(ToARGB(new Bitmap(Path.Combine(dir, "demon_smoke.png"))), 6);
                try { srcEgg = ToARGB(new Bitmap(Path.Combine(dir, "easter_bugjang.png"))); }
                catch { srcEgg = null; }   // 彩蛋素材可选，缺了就只是没有彩蛋
                // 游戏解包的放大镜材质（木头手柄 + 金属圈），更新动画用；缺了自动退化成纯色画
                try { srcMagWood = ToARGB(new Bitmap(Path.Combine(dir, "magnifier_wood.png"))); }
                catch { srcMagWood = null; }
                try { srcMagMetal = ToARGB(new Bitmap(Path.Combine(dir, "magnifier_metal.png"))); }
                catch { srcMagMetal = null; }
                // 游戏解包：散弹枪金属 / zippo 外壳；缺了退化纯色
                try { srcGunMetal = ToARGB(new Bitmap(Path.Combine(dir, "shotgun_metal.png"))); }
                catch { srcGunMetal = null; }
                try { srcZippo = ToARGB(new Bitmap(Path.Combine(dir, "zippo_body.png"))); }
                catch { srcZippo = null; }
                // 游戏解包音效（缺失时静默跳过）
                string sfxDir = Path.Combine(dir, "sfx");
                sfxBang = LoadSfx(sfxDir, "shot_bang.wav");
                sfxClick = LoadSfx(sfxDir, "shot_click.wav");
                sfxRack = LoadSfx(sfxDir, "shot_rack.wav");
                sfxSmoke = LoadSfx(sfxDir, "smoke.wav");
                sfxMag = LoadSfx(sfxDir, "magnifier.wav");
            }
            catch (Exception ex)
            {
                MessageBox.Show("缺少素材文件（assets 文件夹）：\n" + ex.Message, "恶魔轮盘赌桌宠");
                Environment.Exit(1);
            }
        }

        static SoundPlayer LoadSfx(string sfxDir, string file)
        {
            try
            {
                string p = Path.Combine(sfxDir, file);
                if (!File.Exists(p)) return null;
                var sp = new SoundPlayer(p);
                sp.LoadAsync();
                return sp;
            }
            catch { return null; }
        }

        void PlaySfx(SoundPlayer sp)
        {
            if (cfg == null || !cfg.sound || sp == null) return;
            try { sp.Play(); }
            catch { }
        }

        static Bitmap ToARGB(Bitmap src)
        {
            var b = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, 0, 0, src.Width, src.Height);
            }
            src.Dispose();
            return b;
        }

        static Bitmap BoostAlpha(Bitmap src, int times)
        {
            int w = src.Width, h = src.Height;
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, w, h);
            var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int sb = sd.Stride, db = dd.Stride;
                var s = new byte[sb * h];
                var d = new byte[db * h];
                Marshal.Copy(sd.Scan0, s, 0, s.Length);
                for (int y = 0; y < h; y++)
                {
                    int so = y * sb, dO = y * db;
                    for (int x = 0; x < w; x++)
                    {
                        int i = so + x * 4, j = dO + x * 4;
                        d[j] = s[i]; d[j + 1] = s[i + 1]; d[j + 2] = s[i + 2];
                        int a = s[i + 3] * times;
                        if (a > 255) a = 255;
                        d[j + 3] = (byte)a;
                    }
                }
                Marshal.Copy(d, 0, dd.Scan0, d.Length);
            }
            finally { src.UnlockBits(sd); dst.UnlockBits(dd); }
            src.Dispose();
            return dst;
        }

        static Bitmap Brighten(Bitmap src, int add)
        {
            int w = src.Width, h = src.Height;
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, w, h);
            var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int sb = sd.Stride, db = dd.Stride;
                var s = new byte[sb * h];
                var d = new byte[db * h];
                Marshal.Copy(sd.Scan0, s, 0, s.Length);
                for (int y = 0; y < h; y++)
                {
                    int so = y * sb, dO = y * db;
                    for (int x = 0; x < w; x++)
                    {
                        int i = so + x * 4, j = dO + x * 4;
                        for (int k = 0; k < 3; k++) { int v = s[i + k] + add; d[j + k] = (byte)(v > 255 ? 255 : v); }
                        d[j + 3] = s[i + 3];
                    }
                }
                Marshal.Copy(d, 0, dd.Scan0, d.Length);
            }
            finally { src.UnlockBits(sd); dst.UnlockBits(dd); }
            return dst;
        }

        static Bitmap Grayscale(Bitmap src, double k)
        {
            int w = src.Width, h = src.Height;
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var rect = new Rectangle(0, 0, w, h);
            var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int sb = sd.Stride, db = dd.Stride;
                var s = new byte[sb * h];
                var d = new byte[db * h];
                Marshal.Copy(sd.Scan0, s, 0, s.Length);
                for (int y = 0; y < h; y++)
                {
                    int so = y * sb, dO = y * db;
                    for (int x = 0; x < w; x++)
                    {
                        int i = so + x * 4, j = dO + x * 4;
                        double v = (0.299 * s[i + 2] + 0.587 * s[i + 1] + 0.114 * s[i]) * k;
                        if (v > 255) v = 255;
                        d[j] = (byte)v; d[j + 1] = (byte)v; d[j + 2] = (byte)v; d[j + 3] = s[i + 3];
                    }
                }
                Marshal.Copy(d, 0, dd.Scan0, d.Length);
            }
            finally { src.UnlockBits(sd); dst.UnlockBits(dd); }
            return dst;
        }

        // 把 ARGB 画布按 alpha>=128 阈值合成到洋红色键（返回 32bppRgb）
        static Bitmap KeyBitmap(Bitmap argb)
        {
            int w = argb.Width, h = argb.Height;
            var outBmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            var rect = new Rectangle(0, 0, w, h);
            var sd = argb.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dd = outBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                int sb = sd.Stride, db = dd.Stride;
                var s = new byte[sb * h];
                var d = new byte[db * h];
                Marshal.Copy(sd.Scan0, s, 0, s.Length);
                for (int y = 0; y < h; y++)
                {
                    int so = y * sb, dO = y * db;
                    for (int x = 0; x < w; x++)
                    {
                        int i = so + x * 4, j = dO + x * 4;
                        if (s[i + 3] >= 128) { d[j] = s[i]; d[j + 1] = s[i + 1]; d[j + 2] = s[i + 2]; }
                        else { d[j] = 255; d[j + 1] = 0; d[j + 2] = 255; }
                    }
                }
                Marshal.Copy(d, 0, dd.Scan0, d.Length);
            }
            finally { argb.UnlockBits(sd); outBmp.UnlockBits(dd); }
            return outBmp;
        }

        static Bitmap ScaleImg(Bitmap src, int w, int h)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            }
            return bmp;
        }

        static void DrawImageAlpha(Graphics g, Bitmap img, Rectangle dest, float k)
        {
            using (var attr = new ImageAttributes())
            {
                var cm = new ColorMatrix();
                cm.Matrix33 = k;
                attr.SetColorMatrix(cm, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(img, dest, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, attr);
            }
        }

        // ---------------- 画面生成 ----------------
        void DisposeFrames()
        {
            curFrame = null;
            if (bmpIdle != null) { bmpIdle.Dispose(); bmpIdle = null; }
            if (bmpHurt != null) { bmpHurt.Dispose(); bmpHurt = null; }
            if (bmpFlash != null) { bmpFlash.Dispose(); bmpFlash = null; }
            if (bmpDead != null) { bmpDead.Dispose(); bmpDead = null; }
            if (bmpEgg != null) { bmpEgg.Dispose(); bmpEgg = null; }
            foreach (var b in smokeFrames) b.Dispose();
            smokeFrames.Clear();
            foreach (var b in updateFrames) b.Dispose();
            updateFrames.Clear();
            foreach (var b in shootFrames) b.Dispose();
            shootFrames.Clear();
            if (faceCache != null) { faceCache.Dispose(); faceCache = null; }
            if (bmpInfo != null) { bmpInfo.Dispose(); bmpInfo = null; }
        }

        void BuildFrames()
        {
            DisposeFrames();
            int facePx = Sc(BASE_FACE);
            Bitmap face = ScaleImg(srcFace, facePx, facePx);
            int hurtH = (int)Math.Round((double)srcHurt.Height / srcHurt.Width * facePx);
            Bitmap hurt = ScaleImg(srcHurt, facePx, hurtH);
            int fx = Sc(BASE_FACE_X), fy = Sc(BASE_FACE_Y);

            bmpIdle = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g)
            {
                DrawIdleScene(g, face);
            });
            bmpHurt = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g)
            {
                g.DrawImage(hurt, fx, fy + (facePx - hurtH) / 2, hurt.Width, hurt.Height);
            });
            Bitmap white = Brighten(hurt, 150);
            bmpFlash = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g)
            {
                g.DrawImage(white, fx, fy + (facePx - hurtH) / 2, white.Width, white.Height);
            });
            white.Dispose();
            Bitmap gray = Grayscale(face, 0.7);
            bmpDead = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g)
            {
                g.DrawImage(gray, fx, fy, gray.Width, gray.Height);
            });
            gray.Dispose();

            for (int i = 0; i < 14; i++)
            {
                double t = i / 14.0;
                var bmp = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g) { DrawSmokeScene(g, face, t); });
                smokeFrames.Add(bmp);
            }

            // 更新动画：举放大镜 → 砸下去 → 镜片碎裂（循环），直接画在帧画布上（游戏解包材质）
            int uf = 16;
            for (int i = 0; i < uf; i++)
            {
                double t = i / (double)uf;
                var bmp = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g) { DrawMagScene(g, face, t); });
                updateFrames.Add(bmp);
            }
            // 开枪举枪动画：枪从持握位抬起到对准自己脑袋（8 帧）
            int sf = 8;
            for (int i = 0; i < sf; i++)
            {
                double t = i / (double)sf;
                var bmp = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g) { DrawShootScene(g, face, t); });
                shootFrames.Add(bmp);
            }
            bmpEgg = BuildEgg();
            hurt.Dispose();
            faceCache = face;   // 缓存脸图，余额变化重建 idle 帧时复用
            curFrame = bmpIdle;
        }

        // 彩蛋画面：整窗铺成 Bug Jang Studios 开场红底 logo（只有触发时才绘制）
        Bitmap BuildEgg()
        {
            return ComposeCanvas(W, H, delegate(Graphics g)
            {
                g.Clear(Color.FromArgb(238, 43, 59));
                if (srcEgg != null)
                {
                    // 等比放大到铺满窗口（居中裁切，logo 文字始终在正中）
                    double k = Math.Max((double)W / srcEgg.Width, (double)H / srcEgg.Height);
                    int dw = (int)Math.Ceiling(srcEgg.Width * k);
                    int dh = (int)Math.Ceiling(srcEgg.Height * k);
                    g.DrawImage(srcEgg, new Rectangle((W - dw) / 2, (H - dh) / 2, dw, dh),
                        0, 0, srcEgg.Width, srcEgg.Height, GraphicsUnit.Pixel);
                }
                DrawCentered(g, "制 作 人 员", 13f, false,
                    Color.FromArgb(235, 255, 255, 255), (float)(W / 2.0), (float)(H - 22 * scale));
            });
        }

        // 待机场景：正脸 + 大哥手上拿散弹枪（游戏解包金属材质），余额写在枪身上
        void DrawIdleScene(Graphics g, Bitmap face)
        {
            g.DrawImage(face, Sc(BASE_FACE_X), Sc(BASE_FACE_Y), face.Width, face.Height);
            DrawShotgun(g, Sc(254), Sc(88), 10f, BalShort());
        }

        // 余额短表达式（写在枪身上，窄，不带"余额"字样）
        string BalShort()
        {
            if (bal.HasValue)
                return string.Format(CultureInfo.InvariantCulture, "{0}{1:F2}", sym, bal.Value);
            return sym + "--";
        }

        // 散弹枪：竖持、可整体旋转（角度为顺时针度数，pivot 为握把位置），余额文字横排在枪托下
        // 枪身金属材质来自游戏解包 shotgun_metal.png，缺失时退化深钢色
        void DrawShotgun(Graphics g, float px, float py, float ang, string balText)
        {
            var st = g.Save();
            g.TranslateTransform(px, py);
            g.RotateTransform(ang);
            using (var pen = new Pen(Color.FromArgb(38, 38, 44), Math.Max(1f, Sc(1.4))))
            {
                // 枪管
                var barrel = RoundRect(new RectangleF(Sc(-4.5f), Sc(-88f), Sc(9), Sc(96)), Sc(3));
                FillTex(g, barrel, srcGunMetal, Color.FromArgb(96, 104, 112));
                g.DrawPath(pen, barrel);
                // 机匣（中段，稍宽）
                var recv = RoundRect(new RectangleF(Sc(-6), Sc(4), Sc(12), Sc(30)), Sc(3));
                FillTex(g, recv, srcGunMetal, Color.FromArgb(74, 78, 86));
                g.DrawPath(pen, recv);
                // 护木（木纹材质）
                var pump = RoundRect(new RectangleF(Sc(-7.5f), Sc(-62f), Sc(15), Sc(26)), Sc(6));
                FillTex(g, pump, srcMagWood ?? srcGunMetal, Color.FromArgb(92, 58, 38));
                g.DrawPath(pen, pump);
                // 枪托（木纹材质）
                var stock = RoundRect(new RectangleF(Sc(-7), Sc(30), Sc(14), Sc(72)), Sc(6));
                FillTex(g, stock, srcMagWood ?? srcGunMetal, Color.FromArgb(84, 52, 34));
                g.DrawPath(pen, stock);
                // 枪口
                using (var mb = new SolidBrush(Color.FromArgb(30, 30, 34)))
                    g.FillEllipse(mb, Sc(-3), Sc(-92f), Sc(6), Sc(6));
            }
            g.Restore(st);
            // 余额文字：横排在枪托下方（带描边保证可读）
            if (!string.IsNullOrEmpty(balText))
            {
                float ty = py + Sc(116);
                float tx = Math.Min(px, Sc(BASE_W) - Sc(34));
                DrawCentered(g, balText, 14f, true, Color.FromArgb(28, 28, 32), tx + Sc(1), ty + Sc(1));
                DrawCentered(g, balText, 14f, true, Color.FromArgb(244, 240, 232), tx, ty);
            }
        }

        // 开枪场景：枪从持握位抬起对准自己脑袋（t: 0→1 举枪过程）
        void DrawShootScene(Graphics g, Bitmap face, double t)
        {
            g.DrawImage(face, Sc(BASE_FACE_X), Sc(BASE_FACE_Y), face.Width, face.Height);
            double p = t < 0.7 ? t / 0.7 : 1.0;   // 前 70% 举到位，剩下保持
            p = p * p * (3 - 2 * p);              // smoothstep
            float px = Sc(254) + (Sc(226) - Sc(254)) * (float)p;
            float py = Sc(88) + (Sc(102) - Sc(88)) * (float)p;
            float ang = 10f - 65f * (float)p;
            DrawShotgun(g, px, py, ang, BalShort());
        }

        // 余额变了只重建 idle 帧（枪身上的数字），不动其余帧
        void RebuildIdle()
        {
            if (srcFace == null) return;
            int facePx = Sc(BASE_FACE);
            if (faceCache == null || faceCache.Width != facePx)
            {
                if (faceCache != null) faceCache.Dispose();
                faceCache = ScaleImg(srcFace, facePx, facePx);
            }
            var old = bmpIdle;
            bmpIdle = ComposeCanvas(Sc(BASE_W), Sc(BASE_FRAME_H), delegate(Graphics g) { DrawIdleScene(g, faceCache); });
            // 关键：先解除 curFrame 对旧图的引用再释放。
            // DoBang/DoSmoke 刚把 state 切走（curFrame 仍指着旧 idle 帧）时，
            // 若直接 dispose 旧帧，下一次 OnPaint 画的就是已释放位图 → ArgumentException 崩溃
            if (!ReferenceEquals(old, bmpIdle))
            {
                if (ReferenceEquals(curFrame, old)) curFrame = bmpIdle;
                old.Dispose();
            }
            Invalidate();
        }

        // 抽烟场景：正脸 + 真香烟 + 烟头火星 + 真烟雾
        void DrawSmokeScene(Graphics g, Bitmap face, double t)
        {
            g.DrawImage(face, Sc(BASE_FACE_X), Sc(BASE_FACE_Y), face.Width, face.Height);
            int cw = Sc(100);
            int ch = (int)Math.Round((double)cw * srcCig.Height / srcCig.Width);
            int x0 = Sc(190), y1 = Sc(148);
            g.DrawImage(srcCig, new Rectangle(x0, y1 - ch, cw, ch), 0, 0, srcCig.Width, srcCig.Height, GraphicsUnit.Pixel);

            float tipx = x0 + cw - (float)(14 * scale);
            float tipy = y1 - ch + (float)(9 * scale);
            // 打火机（游戏解包 zippo 外壳）+ 喷焰点烟，替代原来的烟头小红点
            float zx = tipx + Sc(4), zy = tipy + Sc(34);
            double fl = 0.8 + 0.2 * Math.Sin(t * Math.PI * 6);   // 火焰呼吸
            // 外焰（橙黄，泪滴形，火苗够到烟头）
            using (var fb = new SolidBrush(Color.FromArgb(235, 255, 160, 50)))
                g.FillEllipse(fb, zx - Sc(7), zy - Sc(30) * (float)fl, Sc(14), Sc(30) * (float)fl);
            // 内焰（亮黄）
            using (var fb = new SolidBrush(Color.FromArgb(235, 255, 220, 120)))
                g.FillEllipse(fb, zx - Sc(4), zy - Sc(22) * (float)fl, Sc(8), Sc(22) * (float)fl);
            // 焰心（喷灯蓝焰）
            using (var fb = new SolidBrush(Color.FromArgb(235, 110, 170, 255)))
                g.FillEllipse(fb, zx - Sc(3), zy - Sc(9), Sc(6), Sc(12));
            // 壳身（zippo 材质）
            using (var p = new GraphicsPath())
            {
                p.AddRectangle(new RectangleF(zx - Sc(12), zy - Sc(3), Sc(24), Sc(32)));
                FillTex(g, p, srcZippo, Color.FromArgb(66, 66, 70));
                using (var pen = new Pen(Color.FromArgb(24, 24, 26), Math.Max(1f, Sc(1.2))))
                    g.DrawRectangle(pen, zx - Sc(12), zy - Sc(3), Sc(24), Sc(32));
            }
            // 翻开的盖
            var gst = g.Save();
            g.TranslateTransform(zx - Sc(12), zy - Sc(3));
            g.RotateTransform(-28f);
            using (var p = new GraphicsPath())
            {
                p.AddRectangle(new RectangleF(-Sc(24), -Sc(14), Sc(24), Sc(14)));
                FillTex(g, p, srcZippo, Color.FromArgb(56, 56, 60));
                using (var pen = new Pen(Color.FromArgb(24, 24, 26), Math.Max(1f, Sc(1.2))))
                    g.DrawRectangle(pen, -Sc(24), -Sc(14), Sc(24), Sc(14));
            }
            g.Restore(gst);

            int fw = Sc(BASE_W), fh = Sc(BASE_FRAME_H);
            for (int i = 0; i < 5; i++)
            {
                double tt = (t + i / 5.0) % 1.0;
                int sz = (int)Math.Round((22 + tt * 60) * scale);
                if (sz < 2) sz = 2;
                float k = (float)((1 - tt) * 0.85);
                float px = (float)(tipx + (10 + Math.Sin(tt * 6 + i * 1.3) * 12 - tt * 6) * scale - sz / 2.0);
                float py = (float)(tipy - (12 + tt * 96) * scale - sz / 2.0);
                if (px < 0) px = 0;
                if (py < 0) py = 0;
                if (px > fw - sz) px = fw - sz;
                if (py > fh - sz) py = fh - sz;
                DrawImageAlpha(g, srcSmoke, new Rectangle((int)px, (int)py, sz, sz), k);
            }
        }

        // 放大镜：原点=圆环中心、把手朝正下，直接画在帧画布上（透明不走二次色键，材质来自游戏解包）
        void DrawMagnifier(Graphics g, bool broken)
        {
            float ro = Sc(40), ri = Sc(30), hw = Sc(15), hl = Sc(72);
            // 手柄（木头材质）
            using (var path = RoundRect(new RectangleF(-hw / 2, ro - Sc(8), hw, hl), hw / 2f))
                FillTex(g, path, srcMagWood, Color.FromArgb(122, 84, 48));
            // 金属圈（金属材质）
            using (var ring = new GraphicsPath())
            {
                ring.AddEllipse(-ro, -ro, ro * 2, ro * 2);
                ring.AddEllipse(-ri, -ri, ri * 2, ri * 2);
                FillTex(g, ring, srcMagMetal, Color.FromArgb(146, 118, 90));
                using (var pen = new Pen(Color.FromArgb(70, 26, 16), Math.Max(1f, Sc(1.6))))
                    g.DrawPath(pen, ring);
            }
            // 镜片
            using (var lb = new SolidBrush(broken ? Color.FromArgb(60, 190, 215, 225) : Color.FromArgb(120, 205, 230, 240)))
                g.FillEllipse(lb, -ri, -ri, ri * 2, ri * 2);
            if (broken)
            {
                // 裂纹：从撞击点放射 + 碎洞（固定种子，帧间一致）
                var rnd = new Random(7);
                using (var pen = new Pen(Color.FromArgb(210, 22, 22, 26), Math.Max(1f, Sc(1.4))))
                {
                    for (int i = 0; i < 7; i++)
                    {
                        double a = rnd.NextDouble() * Math.PI * 2;
                        float rr = ri * (0.45f + 0.5f * (float)rnd.NextDouble());
                        g.DrawLine(pen, 0, 0, (float)Math.Cos(a) * rr, (float)Math.Sin(a) * rr);
                    }
                    g.FillEllipse(pen.Brush, -Sc(7), -Sc(7), Sc(14), Sc(14));
                }
                // 圈上崩口（暗色缺口）
                using (var br = new SolidBrush(Color.FromArgb(160, 25, 20, 18)))
                    g.FillPolygon(br, new PointF[] {
                        new PointF(ro * 0.35f, -ro * 0.92f),
                        new PointF(ro * 1.02f, -ro * 0.25f),
                        new PointF(ro * 0.18f, -ro * 0.18f) });
            }
            else
            {
                using (var sb = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
                    g.FillPie(sb, -ri + Sc(3), -ri + Sc(3), ri * 1.25f, ri * 1.25f, 205, 65);
            }
        }

        // 用贴图填充路径；贴图缺失退化为纯色
        void FillTex(Graphics g, GraphicsPath path, Bitmap tex, Color fallback)
        {
            if (tex != null)
            {
                using (var tb = new TextureBrush(tex, WrapMode.Tile))
                using (var m = new System.Drawing.Drawing2D.Matrix())
                {
                    float s = Math.Max(0.4f, Sc(64) / (float)tex.Width);
                    m.Scale(s, s);
                    tb.Transform = m;
                    g.FillPath(tb, path);
                }
            }
            else
            {
                using (var fb = new SolidBrush(fallback))
                    g.FillPath(fb, path);
            }
        }

        // 更新场景：举放大镜 → 空中翻转砸下 → 镜片碎裂 + 玻璃碴飞溅，循环
        void DrawMagScene(Graphics g, Bitmap face, double t)
        {
            g.DrawImage(face, Sc(BASE_FACE_X), Sc(BASE_FACE_Y), face.Width, face.Height);
            float gx = Sc(228), ground = Sc(212);
            float ry, ang;
            bool broken = false;
            if (t < 0.30)          // 举起（小幅晃动）
            {
                ry = -Sc(130) - Sc(5) * (float)Math.Sin(t / 0.30 * Math.PI * 2);
                ang = -20f;
            }
            else if (t < 0.44)     // 砸落：边落边翻转让镜面朝下
            {
                double p = (t - 0.30) / 0.14;
                p *= p;
                ry = -Sc(130) + Sc(90) * (float)p;
                ang = -20f - 160f * (float)p;
            }
            else                   // 砸碎躺在地上（环底贴地、柄朝上）
            {
                broken = true;
                ry = -Sc(40);
                ang = -168f;
            }
            var st = g.Save();
            g.TranslateTransform(gx, ground + ry);
            g.RotateTransform(ang);
            DrawMagnifier(g, broken);
            g.Restore(st);
            if (broken)
            {
                double it = (t - 0.44) / 0.56;
                // 撞击白闪
                if (it < 0.12)
                {
                    using (var fb = new SolidBrush(Color.FromArgb((int)(140 * (1 - it / 0.12)), 255, 255, 255)))
                        g.FillEllipse(fb, gx - Sc(46), ground - Sc(60), Sc(92), Sc(92));
                }
                // 玻璃碴抛物线飞溅（固定种子，帧间连贯）
                var rnd = new Random(11);
                using (var sb = new SolidBrush(Color.FromArgb(215, 208, 230, 238)))
                using (var sb2 = new SolidBrush(Color.FromArgb(215, 146, 118, 90)))
                {
                    for (int i = 0; i < 9; i++)
                    {
                        double a = -Math.PI / 2 + (rnd.NextDouble() - 0.5) * 2.4;
                        double v = 0.7 + rnd.NextDouble() * 0.8;
                        double px = Math.Cos(a) * v * it * Sc(64);
                        double py = Math.Sin(a) * v * it * Sc(70) + 1.6 * it * it * Sc(58);
                        int sz = Sc(3 + rnd.Next(4));
                        g.FillPolygon(i % 2 == 0 ? sb : sb2, new PointF[] {
                            new PointF((float)(gx + px), (float)(ground + py)),
                            new PointF((float)(gx + px + sz), (float)(ground + py + sz * 0.45f)),
                            new PointF((float)(gx + px + sz * 0.4f), (float)(ground + py + sz)) });
                    }
                }
            }
        }

        Bitmap ComposeCanvas(int w, int h, Action<Graphics> draw)
        {
            using (var canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(canvas))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    draw(g);
                }
                return KeyBitmap(canvas);
            }
        }

        // ---------------- 信息面板（电量/余额/模型/徽章） ----------------
        Bitmap BuildInfo()
        {
            int iw = W, ih = H - Sc(BASE_INFO_Y);
            if (ih < 1) ih = 1;
            return ComposeCanvas(iw, ih, delegate(Graphics g)
            {
                // 电量：绿色闪电（没有上限，按总余额综合算出几格就画几格；多了自动排紧凑）
                // 更新下载期间：固定 10 格当进度条用，亮 = 已下载，第一行文字显示百分比
                int n = updProg ? 10 : cells;
                if (n > 0)
                {
                    float avail = W - (float)(16 * scale);
                    float spacing;
                    if (n <= 1) spacing = (float)(22 * scale);
                    else spacing = Math.Min((float)(22 * scale), avail / (n - 1));
                    float bw = Math.Min((float)(13 * scale), spacing * 0.62f);
                    if (n <= 1) bw = (float)(13 * scale);
                    float bh = bw * 20f / 13f;
                    float cy = (float)(22 * scale);
                    int filled = updProg ? (updPct < 0 ? 0 : (int)Math.Floor(updPct / 10.0 + 0.0001)) : n;
                    using (var br = new SolidBrush(Color.FromArgb(34, 197, 94)))
                    using (var brDim = new SolidBrush(Color.FromArgb(190, 205, 196)))
                    using (var pen = new Pen(Color.FromArgb(21, 128, 61), Math.Max(1f, (float)scale)))
                    {
                        for (int i = 0; i < n; i++)
                        {
                            float cx = (float)(W / 2.0 + (i - (n - 1) / 2.0) * spacing);
                            PointF[] pts = BoltPoly(cx, cy, bw, bh);
                            g.FillPolygon(i < filled ? br : brDim, pts);
                            g.DrawPolygon(pen, pts);
                        }
                    }
                }
                // 文本：余额已挪到大哥手上散弹枪枪身，这里只留更新进度与累计扣款
                if (updProg)
                {
                    string l1 = updPct >= 0
                        ? string.Format(CultureInfo.InvariantCulture, "正在更新 {0}%", updPct)
                        : "正在更新…";
                    DrawCentered(g, l1, 15f, true, Color.FromArgb(34, 34, 34), (float)(W / 2.0), (float)(54 * scale));
                }
                if (spent > 0.0001)
                    DrawCentered(g, string.Format(CultureInfo.InvariantCulture, "累计已扣 ¥{0:F2}", spent), 12f, false,
                        Color.FromArgb(74, 74, 74), (float)(W / 2.0), (float)(80 * scale));
            });
        }

        void DrawCentered(Graphics g, string text, float fontSize, bool bold, Color c, float cx, float cy)
        {
            float px = (float)(fontSize * scale);
            if (px < 5f) px = 5f;
            using (var f = new Font("Microsoft YaHei", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var br = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(text, f, br, new PointF(cx, cy), sf);
        }

        string BalText()
        {
            if (bal.HasValue)
                return string.Format(CultureInfo.InvariantCulture, "余额 {0}{1:F2}", sym, bal.Value);
            return "余额 --（未配置 Key / 获取失败）";
        }

        static PointF[] BoltPoly(float cx, float cy, float w, float h)
        {
            double[,] pts = { { 0.58, 0.02 }, { 0.08, 0.56 }, { 0.42, 0.56 }, { 0.26, 0.98 }, { 0.92, 0.40 }, { 0.56, 0.40 }, { 0.80, 0.02 } };
            var res = new PointF[pts.GetLength(0)];
            for (int i = 0; i < res.Length; i++)
                res[i] = new PointF(cx - w / 2 + (float)pts[i, 0] * w, cy - h / 2 + (float)pts[i, 1] * h);
            return res;
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            if (rad > r.Width / 2) rad = r.Width / 2;
            if (rad > r.Height / 2) rad = r.Height / 2;
            if (rad < 0.5f) rad = 0.5f;
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        void RebuildInfo()
        {
            var old = bmpInfo;
            bmpInfo = BuildInfo();
            if (old != null && !ReferenceEquals(old, bmpInfo)) old.Dispose();
            RebuildIdle();   // 枪身上的余额文字同步刷新
            Invalidate();
        }

        // ---------------- 缩放 / 尺寸 ----------------
        void ApplyScale(double logical)
        {
            scale = logical * dpi;
            W = Sc(BASE_W);
            H = Sc(BASE_H);
            BuildFrames();
            bmpInfo = BuildInfo();
            ClientSize = new Size(W, H);
            Invalidate();
        }

        void SetScale(double logical)
        {
            if (logical < 0.5) logical = 0.5;
            if (logical > 2.2) logical = 2.2;
            cfg.scale = logical;
            cfg.Save(cfgPath);
            Point oldLoc = Location;
            Size oldSize = Size;
            ApplyScale(logical);
            Location = new Point(oldLoc.X + oldSize.Width - W, oldLoc.Y + oldSize.Height - H);
            var wa = Screen.PrimaryScreen.WorkingArea;
            if (Location.X < wa.Left) Location = new Point(wa.Left, Location.Y);
            if (Location.Y < wa.Top) Location = new Point(Location.X, wa.Top);
        }

        void StepScale(int dir)
        {
            double cur = cfg.scale;
            int idx = 0;
            double best = double.MaxValue;
            for (int i = 0; i < ScalePresets.Length; i++)
            {
                double d = Math.Abs(ScalePresets[i] - cur);
                if (d < best) { best = d; idx = i; }
            }
            idx += dir;
            if (idx < 0) idx = 0;
            if (idx >= ScalePresets.Length) idx = ScalePresets.Length - 1;
            SetScale(ScalePresets[idx]);
        }

        // ---------------- 绘制 ----------------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            // 桌宠绝不能弹崩溃框：任何一帧画不出来就跳过本帧，下一 tick 会拿到新帧
            try
            {
                if (state == "egg" && bmpEgg != null)
                {
                    g.DrawImage(bmpEgg, curDx, curDy);
                    return;
                }
                if (curFrame == null) curFrame = bmpIdle;
                if (curFrame != null) g.DrawImage(curFrame, curDx, Sc(5) + curDy);
                if (bmpInfo != null) g.DrawImage(bmpInfo, 0, Sc(BASE_INFO_Y));
                var now = DateTime.Now;
                foreach (var ft in floats)
                {
                    double age = (now - ft.t0).TotalSeconds;
                    if (age < 0) age = 0;
                    float y = ft.y0 - (float)(age * 38 * scale);
                    g.DrawImage(ft.bmp, (float)(W / 2.0 - ft.bmp.Width / 2.0), y - ft.bmp.Height / 2f);
                }
            }
            catch (Exception ex) { Updater.Log("paint skipped: " + ex.Message); }
        }

        // ---------------- 动画循环 ----------------
        void OnTick()
        {
            var now = DateTime.Now;
            double elapsed = (now - stateT0).TotalSeconds;
            if (state == "hurt" && elapsed > 0.85) state = updProg ? "update" : "idle";
            if (state == "smoke" && elapsed > 3.6) state = updProg ? "update" : "idle";
            if (state == "egg" && elapsed > EggDuration) state = updProg ? "update" : "idle";
            elapsed = (now - stateT0).TotalSeconds;

            Bitmap f;
            if (state == "egg") f = bmpEgg;
            else if (state == "hurt") f = elapsed < 0.12 ? bmpFlash : bmpHurt;
            else if (state == "smoke")
            {
                int idx = ((int)(elapsed * 14)) % smokeFrames.Count;
                f = smokeFrames[idx];
            }
            else if (state == "update" && updateFrames.Count > 0)   // 更新中：砸放大镜（游戏解包素材）
            {
                int idx = ((int)(elapsed * 13)) % updateFrames.Count;
                f = updateFrames[idx];
            }
            else if (state == "shoot" && shootFrames.Count > 0)     // 开枪：举枪对准自己，0.3s 后结算
            {
                if (elapsed < 0.30)
                {
                    int idx = (int)(elapsed / 0.30 * shootFrames.Count);
                    if (idx >= shootFrames.Count) idx = shootFrames.Count - 1;
                    f = shootFrames[idx];
                }
                else if (pendingShot == "bang")
                {
                    pendingShot = null;
                    PlaySfx(sfxBang);
                    state = "hurt"; stateT0 = now;
                    shakeUntil = now.AddSeconds(0.42);
                    ShowFloat("砰！", Color.FromArgb(225, 29, 72));
                    f = bmpFlash;
                }
                else
                {
                    if (pendingShot == "click")
                    {
                        PlaySfx(sfxClick);
                        ShowFloat("咔哒…空弹", Color.FromArgb(138, 138, 138));
                        pendingShot = null;
                    }
                    if (elapsed < 0.55) f = shootFrames[shootFrames.Count - 1];
                    else { state = "idle"; stateT0 = now; f = bmpIdle; }
                }
            }
            else if (bal.HasValue && cells <= 0) f = bmpDead;
            else f = bmpIdle;

            int dx = 0, dy = 0;
            if (now < shakeUntil)
            {
                dx = (int)Math.Round(Pick(-7, -4, 4, 7) * scale);
                dy = (int)Math.Round(Pick(-3, -2, 2, 3) * scale);
            }
            else if (state == "idle")
            {
                dy = (int)Math.Round(Math.Sin((now - birth).TotalSeconds * 2.0) * 2 * scale);
            }
            if (state == "egg") { dx = 0; dy = 0; }
            curFrame = f; curDx = dx; curDy = dy;

            for (int i = floats.Count - 1; i >= 0; i--)
            {
                if ((now - floats[i].t0).TotalSeconds > 1.2)
                {
                    floats[i].bmp.Dispose();
                    floats.RemoveAt(i);
                }
            }
            Invalidate();
        }

        int Pick(params int[] a) { return a[rnd.Next(a.Length)]; }

        // ---------------- 鼠标 ----------------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                dragStartCursor = Cursor.Position;
                dragStartLoc = Location;
                dragMoved = false;
                dragging = true;
                Capture = true;
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowMenu();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                Point p = Cursor.Position;
                int mv = Math.Abs(p.X - dragStartCursor.X) + Math.Abs(p.Y - dragStartCursor.Y);
                if (mv > 6)
                {
                    dragMoved = true;
                    Location = new Point(dragStartLoc.X + p.X - dragStartCursor.X, dragStartLoc.Y + p.Y - dragStartCursor.Y);
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                dragging = false;
                Capture = false;
                if (!dragMoved)
                {
                    double bx = e.X / scale, by = e.Y / scale;
                    double ddx = bx - 150, ddy = by - 115;
                    if (ddx * ddx + ddy * ddy <= 110 * 110) ManualShoot();
                }
            }
            base.OnMouseUp(e);
        }

        // 制作人员名单里点 QQ 号，累计 10 下 → 出制作人员画面；累计 15 下 → 打开测试面板
        public bool TapCredit()
        {
            if (srcEgg == null) return false;
            eggTaps++;
            bool fired = false;
            if (eggTaps == EggTaps) { TriggerEgg(); fired = true; }
            if (eggTaps >= TestTaps) { eggTaps = 0; OpenTestPanel(); fired = true; }
            return fired;
        }

        // ---------------- 开发者测试面板 ----------------
        void OpenTestPanel()
        {
            var f = new Form
            {
                Text = "DEV TEST · 状态模拟",
                TopMost = true,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(276, 446),
                BackColor = Color.FromArgb(253, 246, 236),
                Font = new Font("Microsoft YaHei UI", 9.2f)
            };

            // 模拟余额区块（面板打开期间暂停后台轮询，避免 1s 后被真实余额覆盖）
            pollTimer.Stop();
            f.FormClosed += delegate { pollTimer.Start(); };

            var lblTitle = new Label
            {
                Text = "💰 模拟当前余额（已暂停自动轮询）",
                Location = new Point(14, 12),
                Size = new Size(248, 20),
                ForeColor = Color.FromArgb(90, 72, 56)
            };
            f.Controls.Add(lblTitle);

            var txtBal = new TextBox
            {
                Text = (bal ?? 50.0).ToString("0.##", CultureInfo.InvariantCulture),
                Location = new Point(14, 36),
                Size = new Size(164, 26)
            };
            var btnSetBal = new Button
            {
                Text = "设置余额",
                Location = new Point(184, 34),
                Size = new Size(78, 27)
            };
            Action<double, bool> applySimBal = delegate (double val, bool withAnim)
            {
                if (val < 0) val = 0;
                if (withAnim && hasLast && lastBal.HasValue)
                {
                    double d = val - lastBal.Value;
                    if (d > 0.004) DoSmoke(d);
                    else if (d < -0.004) { spent += -d; DoBang(-d); }
                }
                else
                {
                    FloatOk(string.Format(CultureInfo.InvariantCulture, "模拟余额 {0}{1:F2}", sym, val));
                }
                lastBal = val;
                hasLast = true;
                bal = val;
                cells = CalcCells(val);
                txtBal.Text = val.ToString("0.##", CultureInfo.InvariantCulture);
                RebuildInfo();
            };
            Action applyInput = delegate
            {
                double v;
                if (!double.TryParse(txtBal.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                {
                    FloatFail("请输入有效数字");
                    return;
                }
                applySimBal(v, false);
            };
            btnSetBal.Click += delegate { applyInput(); };
            txtBal.KeyDown += delegate (object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Enter) { ke.SuppressKeyPress = true; applyInput(); }
            };
            f.Controls.Add(txtBal);
            f.Controls.Add(btnSetBal);

            // 快捷金额按钮
            Action<string, int, int, int, Action> addMini = delegate (string text, int x, int y, int w, Action act)
            {
                var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 28) };
                b.Click += delegate { try { act(); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
                f.Controls.Add(b);
            };
            addMini("¥0 没电", 14, 68, 60, delegate { applySimBal(0, false); });
            addMini("¥10", 78, 68, 56, delegate { applySimBal(10, false); });
            addMini("¥50", 138, 68, 56, delegate { applySimBal(50, false); });
            addMini("¥100", 198, 68, 64, delegate { applySimBal(100, false); });

            addMini("扣 ¥5（触发挨枪）", 14, 102, 121, delegate { applySimBal((bal ?? 50.0) - 5.0, true); });
            addMini("充 ¥20（触发抽烟）", 141, 102, 121, delegate { applySimBal((bal ?? 50.0) + 20.0, true); });

            var sep = new Label
            {
                BorderStyle = BorderStyle.Fixed3D,
                Location = new Point(14, 140),
                Size = new Size(248, 2)
            };
            f.Controls.Add(sep);

            Action<string, Action, int> add = delegate (string text, Action act, int row)
            {
                var b = new Button { Text = text, Location = new Point(14, 152 + row * 40), Size = new Size(248, 32) };
                b.Click += delegate { try { act(); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
                f.Controls.Add(b);
            };
            add("▶  模拟更新进度（慢速）", RunTestProgress, 0);
            add("⏹  停止进度模拟", delegate { testProgRun = false; }, 1);
            add("🔫  手动开一枪（1/6）", ManualShoot, 2);
            add("💥  挨枪（红闪 hurt）", delegate { DoBang(null); }, 3);
            add("💨  冒烟（smoke）", delegate { DoSmoke(0.5); }, 4);
            add("🎬  制作人员彩蛋", TriggerEgg, 5);
            add("💬  飘字 OK / FAIL", delegate { FloatOk("模拟成功"); FloatFail("模拟失败"); }, 6);
            f.Show(this);
            FloatOk("测试模式已开启");
        }

        // 慢速进度模拟：电力条 0 → 100%，看得清每一步
        void RunTestProgress()
        {
            testProgRun = true;
            Task.Run(async delegate
            {
                for (int p = 0; p <= 100 && testProgRun; p += 2)
                {
                    ShowUpdateProgress(p);
                    await Task.Delay(120);
                }
                if (testProgRun) { ShowUpdateProgress(100); await Task.Delay(900); }
                HideUpdateProgress();
                testProgRun = false;
            });
        }

        // ---------------- 制作人员 / 鸣谢名单数据 ----------------
        // 离线保底名单（格式与互联网 JSON 完全一致，只用于连不上网时保证名单可用）
        internal const string DefaultCreditsJson =
            "{\"credits\":[{\"name\":\"小海不想写作业\",\"qq\":\"3941635877\"}]," +
            "\"thanks\":[\"感谢 Buckshot Roulette 原作者提供游戏素材\"," +
            "\"感谢所有帮忙测试、反馈和捉虫的朋友\"," +
            "\"本桌宠仅作娱乐交流，素材版权归原作者所有\"]}";

        internal CreditsData GetCredits()
        {
            var d = CreditsData.Parse(creditsRaw);
            if (d.IsEmpty) d = CreditsData.Parse(DefaultCreditsJson);
            return d;
        }

        // 互联网名单：api/devpepo 拉制作人员，api/thank 拉鸣谢，两个都成功才算同步
        // 返回是否成功，失败原因写进 CreditsError，供「更新」给出可见反馈
        public bool FetchCredits()
        {
            if (CreditsSource.Url.Length == 0) return false;
            string err = "";
            var people = new List<CreditPerson>();
            var thanks = new List<string>();

            try
            {
                string js = HttpGet(CreditsSource.Devpepo);
                people.AddRange(CreditsData.Parse(js).people);
            }
            catch (WebException we) { err = StatusOf(we, "devpepo"); }
            catch { err = "devpepo 读取失败"; }

            string thankErr = "";
            try
            {
                string js = HttpGet(CreditsSource.Thank);
                thanks.AddRange(CreditsData.Parse(js).thanks);
            }
            catch (WebException we) { thankErr = StatusOf(we, "thank"); }
            catch { thankErr = "thank 读取失败"; }

            if (err.Length == 0) err = thankErr;
            if (err.Length > 0)
            {
                creditsError = err;
                creditsOnline = false;
                return false;
            }
            if (people.Count == 0 && thanks.Count == 0)
            {
                creditsError = "名单为空";
                creditsOnline = false;
                return false;
            }

            creditsRaw = MergeJson(people, thanks);
            creditsOnline = true;
            creditsError = "";
            return true;
        }

        internal static string HttpGet(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.Accept = "application/json";
            req.UserAgent = "demon-pet/9.0";
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static string StatusOf(WebException we, string tag)
        {
            var r = we.Response as HttpWebResponse;
            if (r == null) return tag + " 网络不通";
            int code = (int)r.StatusCode;
            r.Close();
            // 401 基本都是平台默认域名的预览鉴权，给出可操作的提示
            if (code == 401) return tag + " HTTP 401 · 预览鉴权";
            return tag + " HTTP " + code;
        }

        static string MergeJson(List<CreditPerson> people, List<string> thanks)
        {
            var js = new JavaScriptSerializer();
            var root = new Dictionary<string, object>();
            var arr = new List<object>();
            foreach (var p in people)
            {
                var m = new Dictionary<string, object>();
                m["name"] = p.name;
                m["qq"] = p.qq;
                arr.Add(m);
            }
            var ts = new List<object>();
            foreach (var t in thanks) ts.Add(t);
            root["credits"] = arr;
            root["thanks"] = ts;
            return js.Serialize(root);
        }

        // 菜单「更新名单」：去域名重新拉一次，并飘字告知结果
        void UpdateCredits()
        {
            Task.Run(delegate
            {
                bool ok = FetchCredits();
                string msg = ok ? "名单已更新"
                    : (creditsError.Contains("HTTP 401") ? "401 预览鉴权 · 用设置名单地址.html 换地址"
                                                         : "更新失败 · " + creditsError);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        ShowFloat(msg, ok ? Color.FromArgb(46, 157, 91) : Color.FromArgb(225, 29, 72));
                    }));
                }
                catch { }
            });
        }

        void TriggerEgg()
        {
            state = "egg";
            stateT0 = DateTime.Now;
            shakeUntil = DateTime.MinValue;
            foreach (var ft in floats) ft.bmp.Dispose();
            floats.Clear();
            Invalidate();
        }

        // ---------------- 自动更新 ----------------
        // api/update 拿版本号，比本地高就去 api/updata 下载 zip 解压重启
        void CheckUpdate(bool silent)
        {
            Task.Run(delegate
            {
                Updater.Log("check: silent=" + silent + " local=v" + Updater.AppVersion);
                string remote;
                try { remote = Updater.ParseVersion(HttpGet(CreditsSource.Update)); }
                catch (WebException we)
                {
                    if (!silent) FloatFail(StatusOf(we, "update"));
                    return;
                }
                catch { if (!silent) FloatFail("update 网络不通"); return; }

                if (remote.Length == 0)
                {
                    if (!silent) FloatFail("服务器没给版本号");
                    return;
                }
                if (remote == cfg.updated_to || Updater.CompareVersion(remote, Updater.AppVersion) <= 0)
                {
                    if (!silent) FloatOk("已是最新版本 v" + Updater.AppVersion);
                    return;
                }

                if (!Updater.TryBegin()) { if (!silent) FloatFail("上一次更新还在路上，别连点"); return; }
                ShowUpdateProgress(-1);
                FloatOk("发现新版本 v" + remote + "，正在更新…");
                try
                {
                    Updater.Apply(this, cfg, cfgPath, remote);
                }
                catch (WebException we)
                {
                    Updater.Log("apply webex: " + StatusOf(we, "updata"));
                    FloatFail("更新失败 · " + StatusOf(we, "updata"));
                }
                catch (Exception ex)
                {
                    Updater.Log("apply ex: " + ex.Message);
                    FloatFail("更新失败 · " + ex.Message);
                }
                finally { Updater.End(); HideUpdateProgress(); }
            });
        }

        // 更新下载期间：电力条改当进度条（10 格，亮 = 已下载），第一行显示百分比
        // 同时大哥切到"砸放大镜"画面（更新等不及，暴躁砸镜），下载结束恢复
        void ShowUpdateProgress(int pct)
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    bool first = !updProg;
                    updProg = true; updPct = pct;
                    if (state != "hurt" && state != "smoke")
                    {
                        state = "update"; stateT0 = DateTime.Now;
                        if (first) PlaySfx(sfxMag);
                    }
                    RebuildInfo();
                }));
            }
            catch { }
        }
        void HideUpdateProgress()
        {
            try
            {
                BeginInvoke(new Action(delegate
                {
                    updProg = false; updPct = -1;
                    if (state == "update") { state = "idle"; stateT0 = DateTime.Now; }
                    RebuildInfo();
                }));
            }
            catch { }
        }

        void FloatOk(string text) { SafeFloat(text, Color.FromArgb(46, 157, 91)); }
        void FloatFail(string text) { SafeFloat(text, Color.FromArgb(225, 29, 72)); }
        void SafeFloat(string text, Color c)
        {
            try { BeginInvoke(new Action(delegate { ShowFloat(text, c); })); }
            catch { }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                StepScale(e.Delta > 0 ? 1 : -1);
            }
            else base.OnMouseWheel(e);
        }

        // ---------------- 菜单 ----------------
        void ShowMenu()
        {
            var m = new ContextMenuStrip();
            m.Font = new Font("Microsoft YaHei UI", 10.5f);
            m.ShowImageMargin = false;
            m.ShowCheckMargin = true;

            var head = new ToolStripMenuItem(HeaderText());
            head.Enabled = false;
            m.Items.Add(head);
            m.Items.Add(new ToolStripSeparator());

            m.Items.Add(MakeItem("🔫  自己开一枪（1/6）", delegate { ManualShoot(); }));
            m.Items.Add(MakeItem("🔄  刷新余额", delegate { RefreshBalance(); }));
            m.Items.Add(MakeItem("⬆  更新名单", delegate { UpdateCredits(); }));
            m.Items.Add(MakeItem("🚀  检查更新", delegate { CheckUpdate(false); }));

            var sizeMenu = new ToolStripMenuItem("📐  大小（Ctrl+滚轮）");
            for (int i = 0; i < ScalePresets.Length; i++)
            {
                double v = ScalePresets[i];
                var it = new ToolStripMenuItem(ScaleNames[i] + "  (" + (int)Math.Round(v * 100) + "%)");
                it.Checked = Math.Abs(cfg.scale - v) < 0.01;
                it.Click += delegate { SetScale(v); };
                sizeMenu.DropDownItems.Add(it);
            }
            m.Items.Add(sizeMenu);

            var sfxIt = new ToolStripMenuItem("🔊  游戏原声音效");
            sfxIt.Checked = cfg.sound;
            sfxIt.Click += delegate { cfg.sound = !cfg.sound; cfg.Save(cfgPath); };
            m.Items.Add(sfxIt);

            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MakeItem("♻  初始化（恢复默认）", delegate { ResetAll(); }));
            m.Items.Add(MakeItem("⚙  设置", delegate { OpenSettings(); }));
            m.Items.Add(MakeItem("退出", delegate { Close(); }));
            m.Show(Control.MousePosition);
        }

        ToolStripMenuItem MakeItem(string text, EventHandler h)
        {
            var it = new ToolStripMenuItem(text);
            it.Click += h;
            return it;
        }

        string HeaderText()
        {
            string md = string.IsNullOrEmpty(modelName) ? "未设置" : modelName;
            string spt = spent > 0.0001 ? string.Format(CultureInfo.InvariantCulture, "  ·  已扣 ¥{0:F2}", spent) : "";
            if (bal.HasValue)
                return string.Format(CultureInfo.InvariantCulture, "余额 {0}{1:F2}{2}  ·  模型 {3}", sym, bal.Value, spt, md);
            return "余额 --" + spt + "  ·  模型 " + md;
        }

        // ---------------- 动作 ----------------
        void ManualShoot()
        {
            if (state == "hurt" || state == "shoot") return;
            // 先举枪对准自己（0.3s 动画），再结算 1/6 概率
            PlaySfx(sfxRack);
            pendingShot = rnd.NextDouble() < 1.0 / 6.0 ? "bang" : "click";
            state = "shoot";
            stateT0 = DateTime.Now;
            Invalidate();
        }

        void DoBang(double? delta)
        {
            PlaySfx(sfxBang);
            state = "hurt";
            stateT0 = DateTime.Now;
            shakeUntil = DateTime.Now.AddSeconds(0.42);
            if (delta.HasValue)
                ShowFloat(string.Format(CultureInfo.InvariantCulture, "扣了 ¥{0:F2}", delta.Value), Color.FromArgb(225, 29, 72));
            else
                ShowFloat("砰！", Color.FromArgb(225, 29, 72));
            Invalidate();
        }

        void DoSmoke(double delta)
        {
            PlaySfx(sfxSmoke);
            state = "smoke";
            stateT0 = DateTime.Now;
            ShowFloat(string.Format(CultureInfo.InvariantCulture, "充值 +{0:F2} 抽烟回电", delta), Color.FromArgb(46, 157, 91));
            Invalidate();
        }

        void ShowFloat(string text, Color c)
        {
            // 同时只保留一条飘字：新消息直接替换旧的，避免两条文字叠在一起
            foreach (var old in floats) old.bmp.Dispose();
            floats.Clear();
            Bitmap bmp = BuildTextBitmap(text, c);
            // 飘字基线放在脸下方、电量行上方（228 基础像素），不压脸也不盖电量
            floats.Add(new FloatItem { bmp = bmp, t0 = DateTime.Now, y0 = (float)(228 * scale) });
            Invalidate();
        }

        Bitmap BuildTextBitmap(string text, Color c)
        {
            float px = (float)(15 * scale);
            if (px < 6f) px = 6f;
            var f = new Font("Microsoft YaHei", px, FontStyle.Bold, GraphicsUnit.Pixel);
            SizeF sz;
            using (var g0 = CreateGraphics()) sz = g0.MeasureString(text, f);
            int w = (int)Math.Ceiling(sz.Width) + 10;
            int h = (int)Math.Ceiling(sz.Height) + 6;
            // 文字超宽（小尺寸/长文案）时自动缩小字号，保证不出窗
            if (W > 40 && w > W - 6)
            {
                float k = (W - 6) / (float)w;
                f.Dispose();
                px = Math.Max(6f, px * k);
                f = new Font("Microsoft YaHei", px, FontStyle.Bold, GraphicsUnit.Pixel);
                using (var g0 = CreateGraphics()) sz = g0.MeasureString(text, f);
                w = Math.Min(W - 6, (int)Math.Ceiling(sz.Width) + 10);
                h = (int)Math.Ceiling(sz.Height) + 6;
            }
            if (w < 4) w = 4;
            if (h < 4) h = 4;
            using (f)
                return ComposeCanvas(w, h, delegate(Graphics g)
                {
                    using (var br = new SolidBrush(c)) g.DrawString(text, f, br, 5, 3);
                });
        }

        // ---------------- 余额 / 电量 ----------------
        int CalcCells(double? b)
        {
            if (!b.HasValue) return 0;
            // 综合计算：不再有上限，余额能换出几格电就几格
            double v = Math.Floor(b.Value / cfg.yuan_per_cell + 1e-9);
            if (v < 0) v = 0;
            if (v > 100000) v = 100000;
            return (int)v;
        }

        void InitBalance()
        {
            hasLast = false; lastBal = null; bal = null; cells = 0; sym = "¥"; spent = 0;
            modelName = cfg.model ?? "";
            RebuildInfo();
            if (!string.IsNullOrWhiteSpace(cfg.api_key)) RefreshBalance();
        }

        static string GuessBalanceUrl(string baseUrl)
        {
            if (!string.IsNullOrEmpty(baseUrl) && baseUrl.ToLowerInvariant().Contains("api.deepseek.com"))
                return "https://api.deepseek.com/user/balance";
            return "";
        }

        void RefreshBalance()
        {
            if (string.IsNullOrWhiteSpace(cfg.api_key)) { RebuildInfo(); return; }
            if (fetching) return;   // 上一次请求还没回，别堆请求
            fetching = true;
            string key = cfg.api_key.Trim();
            string baseUrl = (cfg.base_url ?? "").Trim().TrimEnd('/');
            string burl = (cfg.balance_url ?? "").Trim();
            if (burl.Length == 0) burl = GuessBalanceUrl(baseUrl);
            string confModel = (cfg.model ?? "").Trim();

            Task.Run(delegate
            {
                try
                {
                    double? b = null;
                    string s2 = null;
                    if (burl.Length > 0)
                    {
                        string js = HttpGet(burl, key);
                        object o = new JavaScriptSerializer().DeserializeObject(js);
                        b = WalkBalance(o, ref s2);
                    }
                    string model = confModel;
                    if (model.Length == 0 && baseUrl.Length > 0)
                    {
                        try
                        {
                            string js2 = HttpGet(baseUrl + "/models", key);
                            var o2 = new JavaScriptSerializer().DeserializeObject(js2) as Dictionary<string, object>;
                            if (o2 != null)
                            {
                                object data;
                                if (o2.TryGetValue("data", out data))
                                {
                                    var arr = data as object[];
                                    if (arr != null && arr.Length > 0)
                                    {
                                        var d0 = arr[0] as Dictionary<string, object>;
                                        if (d0 != null) { object idv; if (d0.TryGetValue("id", out idv) && idv != null) model = Convert.ToString(idv, CultureInfo.InvariantCulture); }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    try { BeginInvoke(new Action(delegate { OnBalance(b, s2, model); })); } catch { }
                }
                catch { }
                finally { fetching = false; }
            });
        }

        static string HttpGet(string url, string key)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.Headers["Authorization"] = "Bearer " + key;
            req.Accept = "application/json";
            req.UserAgent = "demon-pet/5.0";
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static double? WalkBalance(object o, ref string sym)
        {
            var d = o as Dictionary<string, object>;
            if (d != null)
            {
                object cur;
                if (d.TryGetValue("currency", out cur) && cur is string)
                {
                    string c = ((string)cur).ToUpperInvariant();
                    if (c == "CNY" || c == "RMB") sym = "¥";
                    else if (c == "USD" || c == "USDT") sym = "$";
                    else sym = c;
                }
                string[] keys = { "total_balance", "balance", "remaining", "amount", "credit", "available" };
                foreach (var k in keys)
                {
                    if (d.TryGetValue(k, out cur))
                    {
                        double v;
                        if (TryNum(cur, out v)) return v;
                    }
                }
                foreach (var kv in d)
                {
                    var r = WalkBalance(kv.Value, ref sym);
                    if (r.HasValue) return r;
                }
                return null;
            }
            var arr = o as object[];
            if (arr != null)
            {
                foreach (var v in arr)
                {
                    var r = WalkBalance(v, ref sym);
                    if (r.HasValue) return r;
                }
            }
            return null;
        }

        static bool TryNum(object o, out double v)
        {
            v = 0;
            if (o == null) return false;
            if (o is string) return double.TryParse((string)o, NumberStyles.Any, CultureInfo.InvariantCulture, out v);
            try { v = Convert.ToDouble(o, CultureInfo.InvariantCulture); return true; } catch { return false; }
        }

        void OnBalance(double? b, string s, string model)
        {
            if (b.HasValue)
            {
                if (hasLast && lastBal.HasValue)
                {
                    double d = b.Value - lastBal.Value;
                    if (d > 0.004) { if (state != "egg") DoSmoke(d); }
                    else if (d < -0.004) { spent += -d; if (state != "egg") DoBang(-d); }
                }
                lastBal = b;
                hasLast = true;
                bal = b;
                if (!string.IsNullOrEmpty(s)) sym = s;
                cells = CalcCells(b);
            }
            if (!string.IsNullOrEmpty(model)) modelName = model;
            RebuildInfo();
        }

        // ---------------- 初始化（恢复默认） ----------------
        void ResetAll()
        {
            if (MessageBox.Show(this, "恢复初始状态？\nAPI 设置清空、窗口大小回到 100%", "初始化",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            cfg = new Config();
            cfg.Save(cfgPath);
            foreach (var ft in floats) ft.bmp.Dispose();
            floats.Clear();
            state = "idle";
            stateT0 = DateTime.Now;
            ApplyScale(cfg.scale);
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - W - Sc(40), wa.Bottom - H - Sc(70));
            InitBalance();
            ShowFloat("已初始化", Color.FromArgb(46, 157, 91));
        }

        // ---------------- 设置 ----------------
        void OpenSettings()
        {
            using (var dlg = new Form())
            {
                dlg.Text = "设置";
                dlg.TopMost = true;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterScreen;
                dlg.ClientSize = new Size(450, 330);
                dlg.BackColor = Color.FromArgb(253, 246, 236);
                dlg.Font = new Font("Microsoft YaHei UI", 9.5f);

                string[] keys = { "base_url", "api_key", "model", "balance_url", "yuan_per_cell" };
                string[] labels = { "Base URL", "API Key", "模型（留空自动取）", "余额接口 URL（可选）", "几元 = 1 格电" };
                string[] vals = { cfg.base_url, cfg.api_key, cfg.model, cfg.balance_url,
                    cfg.yuan_per_cell.ToString("0.###", CultureInfo.InvariantCulture) };
                var boxes = new TextBox[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    var lbl = new Label();
                    lbl.Text = labels[i];
                    lbl.AutoSize = true;
                    lbl.Location = new Point(16, 18 + i * 36);
                    lbl.BackColor = Color.Transparent;
                    var tb = new TextBox();
                    tb.Location = new Point(165, 14 + i * 36);
                    tb.Width = 260;
                    tb.Text = vals[i] ?? "";
                    if (keys[i] == "api_key") tb.UseSystemPasswordChar = true;
                    dlg.Controls.Add(lbl);
                    dlg.Controls.Add(tb);
                    boxes[i] = tb;
                }
                var ok = new Button();
                ok.Text = "保存";
                ok.Location = new Point(235, 280);
                ok.Size = new Size(90, 30);
                var cancel = new Button();
                cancel.Text = "取消";
                cancel.Location = new Point(335, 280);
                cancel.Size = new Size(90, 30);
                cancel.DialogResult = DialogResult.Cancel;
                ok.Click += delegate
                {
                    cfg.base_url = boxes[0].Text.Trim();
                    cfg.api_key = boxes[1].Text.Trim();
                    cfg.model = boxes[2].Text.Trim();
                    cfg.balance_url = boxes[3].Text.Trim();
                    double d;
                    if (double.TryParse(boxes[4].Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out d) && d >= 0.01) cfg.yuan_per_cell = d;
                    cfg.Save(cfgPath);
                    InitBalance();
                    Task.Run(delegate { FetchCredits(); });
                    dlg.Close();
                };
                var listBtn = new Button();
                listBtn.Text = "制作人员 / 鸣谢";
                listBtn.Location = new Point(16, 280);
                listBtn.Size = new Size(190, 30);
                listBtn.Click += delegate
                {
                    using (var cf = new CreditsForm(this, dlg)) cf.ShowDialog(dlg);
                };
                dlg.Controls.Add(listBtn);
                dlg.Controls.Add(ok);
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                dlg.ShowDialog(this);
            }
        }
    }
}
