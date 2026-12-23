// PlayNow Host 의 상태 (설치 폴더 · 실행 중 · idle / connected / streaming)
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using NowKit;

namespace PlayNowStream
{
    public static class Remote
    {
        static bool Running(params string[] names) => names.Any(n => { try { var p = Process.GetProcessesByName(n); bool r = p.Length > 0; foreach (var x in p) x.Dispose(); return r; } catch { return false; } });

        /// <summary>로그 끝부분 (큰 로그도 빠르게)</summary>
        static string Tail(string path, int bytes = 262144)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, fs.Length - bytes);
                    fs.Seek(start, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - start];
                    int n = fs.Read(buf, 0, buf.Length);
                    return Encoding.UTF8.GetString(buf, 0, n);
                }
            }
            catch { return ""; }
        }

        /// <summary>PlayNow Host: (설치 폴더 · 실행 중 · 상태). 설치 안 됐으면 폴더가 ""</summary>
        public static (string dir, bool running, string state) HostInfo()
        {
            var h = (name: "PlayNow Host", dir: HostSetup.Find());
            if (h.dir.Length == 0) return ("", false, "");
            bool run = Running("playnowhost"); string state = "";
            try
            {
                var st = Path.Combine(h.dir, "config", "playnow-status.json");
                if (run && File.Exists(st)) { var m = System.Text.RegularExpressions.Regex.Match(Tail(st, 8192), "\"state\"\\s*:\\s*\"(\\w+)\""); if (m.Success) state = m.Groups[1].Value; }
            }
            catch { }
            return (h.dir, run, state);
        }
    }
}
