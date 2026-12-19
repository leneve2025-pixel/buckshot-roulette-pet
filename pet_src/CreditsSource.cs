using System;
using System.IO;
using System.Text;

namespace DemonPet
{
    // 名单 / 更新服务器的 base 地址（不含接口路径），程序里再拼：
    //   api/devpepo  制作人员      api/thank  鸣谢
    //   api/update   版本号        api/updata 下载更新 zip
    // 地址不写进 config.json、不出现在设置界面，避免暴露域名。
    //
    // 换服务器地址不用重新编译 exe：
    //   把「设置名单地址.html」生成的 source.dat（填 base 地址）放到 exe 同目录，重启桌宠即可。
    // source.dat 与内置地址一样是 XOR+Base64，不是明文，域名依旧不落地。
    // 若要改默认值：把新 base 的 UTF8 字节逐字节 XOR 0x3C 后 Base64，替换 Enc。
    internal static class CreditsSource
    {
        const string Enc = "VEhITE8GExNEVV1TVF1VWFlKEllYW1lTUlkSWFlK";
        const string OverrideFile = "source.dat";

        // 接口路径同样 XOR+Base64 内置，二进制里不留明文路径
        const string EpDevpepo = "E11MVRNYWUpMWUxT";
        const string EpThank = "E11MVRNIVF1SVw==";
        const string EpUpdate = "E11MVRNJTFhdSFk=";
        const string EpUpdata = "E11MVRNJTFhdSF0=";

        public static string Url { get { return Resolve(); } }
        public static string Devpepo { get { return Api(EpDevpepo); } }
        public static string Thank { get { return Api(EpThank); } }
        public static string Update { get { return Api(EpUpdate); } }
        public static string Updata { get { return Api(EpUpdata); } }

        // base + 接口路径（path 为编码后的接口串）
        static string Api(string enc) { return Resolve().TrimEnd('/') + Decode(enc); }

        static string Resolve()
        {
            // 优先读同目录的覆盖文件，方便换域名 / 换成自己的 Node 服务
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, OverrideFile);
                if (File.Exists(p))
                {
                    string u = Decode(File.ReadAllText(p, Encoding.UTF8).Trim());
                    if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        return u;
                }
            }
            catch { }
            return Decode(Enc);
        }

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
    }
}
