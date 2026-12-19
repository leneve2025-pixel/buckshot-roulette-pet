using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DemonPet
{
    // 制作人员：网名 + QQ
    internal class CreditPerson
    {
        public string name = "";
        public string qq = "";
    }

    // 名单 JSON 结构：
    // {
    //   "credits": [ { "name": "网名", "qq": "QQ号" }, ... ],
    //   "thanks":  [ "自定义鸣谢内容", { "text": "自定义内容" }, ... ]
    // }
    internal class CreditsData
    {
        public readonly List<CreditPerson> people = new List<CreditPerson>();
        public readonly List<string> thanks = new List<string>();
        public bool IsEmpty { get { return people.Count == 0 && thanks.Count == 0; } }

        // 服务器返回的是 HTML 页面时，取出内嵌的名单 JSON；返回纯 JSON 时原样使用
        public static string ExtractJson(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = text.TrimStart();
            if (t.StartsWith("{", StringComparison.Ordinal)) return t;
            var m = Regex.Match(text,
                "<script[^>]*id\\s*=\\s*[\"']credits-data[\"'][^>]*>([\\s\\S]*?)</script>",
                RegexOptions.IgnoreCase);
            if (!m.Success)
                m = Regex.Match(text,
                    "<script[^>]*type\\s*=\\s*[\"']application/json[\"'][^>]*>([\\s\\S]*?)</script>",
                    RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        public static CreditsData Parse(string json)
        {
            var d = new CreditsData();
            if (string.IsNullOrEmpty(json)) return d;
            try
            {
                var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return d;
                object v;

                if (root.TryGetValue("credits", out v))
                {
                    var arr = v as object[];
                    if (arr != null)
                    {
                        foreach (var it in arr)
                        {
                            var m = it as Dictionary<string, object>;
                            if (m == null) continue;
                            var p = new CreditPerson();
                            p.name = Str(m, "name", "网名", "nick", "网名/昵称");
                            p.qq = Str(m, "qq", "QQ", "QQ号");
                            if (p.name.Length > 0 || p.qq.Length > 0) d.people.Add(p);
                        }
                    }
                }

                if (root.TryGetValue("thanks", out v))
                {
                    var arr = v as object[];
                    if (arr != null)
                    {
                        foreach (var it in arr)
                        {
                            var s = it as string;
                            if (s != null) { if (s.Trim().Length > 0) d.thanks.Add(s.Trim()); continue; }
                            var m = it as Dictionary<string, object>;
                            if (m == null) continue;
                            string t = Str(m, "text", "name", "title", "label", "content", "鸣谢");
                            if (t.Length > 0) d.thanks.Add(t);
                        }
                    }
                    else
                    {
                        string s = Convert.ToString(v, CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(s) && s.Trim().Length > 0) d.thanks.Add(s.Trim());
                    }
                }
            }
            catch { }
            return d;
        }

        static string Str(Dictionary<string, object> d, params string[] keys)
        {
            foreach (var k in keys)
            {
                object v;
                if (d.TryGetValue(k, out v) && v != null)
                    return Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            }
            return "";
        }
    }

    // 从「设置」进入的制作人员 / 鸣谢名单窗口
    internal class CreditsForm : Form
    {
        readonly PetForm owner;
        readonly Form settings;
        readonly Panel content;
        readonly Label status;

        public CreditsForm(PetForm owner, Form settings)
        {
            this.owner = owner;
            this.settings = settings;

            Text = "设置 · 制作人员 / 鸣谢";
            TopMost = true;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(430, 470);
            BackColor = Color.FromArgb(253, 246, 236);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            ShowInTaskbar = false;

            var title = new Label();
            title.Text = "制作人员 / 鸣谢名单";
            title.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(16, 12);
            title.BackColor = Color.Transparent;
            Controls.Add(title);

            content = new Panel();
            content.Location = new Point(12, 46);
            content.Size = new Size(406, 356);
            content.AutoScroll = true;
            content.BackColor = Color.FromArgb(255, 252, 246);
            content.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(content);

            status = new Label();
            status.Location = new Point(16, 422);
            status.Size = new Size(210, 22);
            status.AutoSize = false;
            status.Font = new Font("Microsoft YaHei UI", 8.5f);
            status.BackColor = Color.Transparent;
            status.ForeColor = Color.FromArgb(122, 122, 122);
            Controls.Add(status);

            var refresh = new Button();
            refresh.Text = "更新";
            refresh.Location = new Point(236, 416);
            refresh.Size = new Size(80, 30);
            refresh.Click += delegate { RefreshRemote(); };
            Controls.Add(refresh);

            var close = new Button();
            close.Text = "关闭";
            close.Location = new Point(330, 416);
            close.Size = new Size(86, 30);
            close.DialogResult = DialogResult.Cancel;
            Controls.Add(close);
            CancelButton = close;

            Reload();
            RefreshRemote();
        }

        void ClearContent()
        {
            for (int i = content.Controls.Count - 1; i >= 0; i--)
            {
                var c = content.Controls[i];
                content.Controls.RemoveAt(i);
                c.Dispose();
            }
        }

        void Reload()
        {
            ClearContent();
            var d = owner.GetCredits();
            int y = 10;
            y = AddHeader(content, "制 作 人 员", y);
            foreach (var p in d.people)
            {
                var name = new Label();
                name.Text = p.name;
                name.AutoSize = true;
                name.Location = new Point(14, y + 2);
                name.BackColor = Color.Transparent;
                content.Controls.Add(name);

                if (!string.IsNullOrEmpty(p.qq))
                {
                    var qq = new LinkLabel();
                    qq.Text = p.qq;
                    qq.AutoSize = false;
                    qq.Location = new Point(205, y);
                    qq.Size = new Size(180, 24);
                    qq.LinkColor = Color.FromArgb(90, 90, 90);
                    qq.BackColor = Color.Transparent;
                    qq.Click += delegate { TapQQ(qq); };   // 整块可点，不必精准点在数字上
                    content.Controls.Add(qq);
                }
                y += 28;
            }
            if (d.people.Count == 0) y = AddLine(content, "（暂无）", y, Color.FromArgb(150, 150, 150));
            y += 8;
            y = AddHeader(content, "鸣 谢", y);
            if (d.thanks.Count == 0) y = AddLine(content, "（暂无）", y, Color.FromArgb(150, 150, 150));
            else foreach (var t in d.thanks) y = AddLine(content, "·  " + t, y, Color.FromArgb(70, 70, 70));

            status.Text = owner.CreditsOnline ? "来源：互联网 · 已同步"
                : "来源：互联网 · " + (string.IsNullOrEmpty(owner.CreditsError) ? "未连接" : owner.CreditsError);
        }

        static int AddHeader(Panel p, string text, int y)
        {
            var l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            l.AutoSize = true;
            l.Location = new Point(12, y);
            l.BackColor = Color.Transparent;
            l.ForeColor = Color.FromArgb(40, 40, 40);
            p.Controls.Add(l);
            var line = new Label();
            line.Text = "";
            line.BorderStyle = BorderStyle.Fixed3D;
            line.Location = new Point(12, y + 24);
            line.Size = new Size(372, 2);
            p.Controls.Add(line);
            return y + 34;
        }

        static int AddLine(Panel p, string text, int y, Color c)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Location = new Point(16, y);
            l.Size = new Size(368, 24);
            l.BackColor = Color.Transparent;
            l.ForeColor = c;
            p.Controls.Add(l);
            // 长鸣谢内容折行显示，避免单行被裁掉
            int h = 24;
            try
            {
                var sz = TextRenderer.MeasureText(l.Text, l.Font, new Size(368, 1000), TextFormatFlags.WordBreak);
                h = Math.Max(24, sz.Height + 6);
                l.Size = new Size(368, h);
            }
            catch { }
            return y + h;
        }

        void TapQQ(LinkLabel qq)
        {
            bool fired = owner.TapCredit();
            if (fired)
            {
                // 让出画面，别挡住主窗口的制作人员彩蛋
                this.Close();
                if (settings != null && !settings.IsDisposed) settings.Close();
                return;
            }
            // 轻微反馈，不明示次数
            int t = owner.CreditTaps;
            qq.LinkColor = Color.FromArgb(Math.Max(40, 90 - t * 5), Math.Max(40, 90 - t * 3), Math.Min(190, 90 + t * 10));
        }

        void RefreshRemote()
        {
            status.Text = "来源：互联网 · 更新中";
            Task.Run(delegate
            {
                owner.FetchCredits();
                try { BeginInvoke(new Action(delegate { Reload(); })); }
                catch { }
            });
        }
    }
}
