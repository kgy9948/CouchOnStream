// PlayNow Host 업데이트 · 버전 맞추기
//  - 최신 공식 릴리스(github.com/kgy9948/PlayNowHost)만: 이름 · 크기 · sha256 을 GitHub 릴리스 정보와 맞춰 봄
//  - Host 0.1.4 이상: Host 서비스가 스스로 업데이트 (관리자 확인 없음)
//  - 그보다 오래된 Host: 관리자 확인 한 번 → 이 프로그램(--update-host)이 같은 일을 함
//  - 바꿔 넣기는 새 버전에 든 scripts\playnow-update.ps1: 서비스 멈춤 → 파일 바꿈(config 는 그대로) → 다시 켬 → 안 켜지면 되돌림
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    public static class HostUpdate
    {
        /// <summary>이 PlayNow Stream 가 바라는 Host 기능 단계 (0.1.4 = 4)</summary>
        public const int NeedCompat = 4;
        /// <summary>이 PlayNow Stream 와 맞는 PlayNow for Android 기능 단계 (0.2.3 = 4)</summary>
        public const int PhoneCompat = 4;

        public sealed class Release { public string Version = "", Url = "", Name = "", Sha = ""; public long Size; }

        static string StatusJson()
        {
            try { var d = Remote.HostInfo().dir; var p = Path.Combine(d, "config", "playnow-status.json"); return d.Length > 0 && File.Exists(p) ? File.ReadAllText(p) : ""; } catch { return ""; }
        }
        static string Str(string json, string key) { var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; }
        static int Int(string json, string key) { var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(\\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; }

        public static string Installed() => Str(StatusJson(), "version");
        public static int InstalledCompat() => Int(StatusJson(), "compat");
        /// <summary>마지막으로 붙은 폰: (이름, 앱 버전, 기능 단계). 모르면 이름이 ""</summary>
        public static (string name, string version, int compat) Phone()
        {
            var j = StatusJson(); var m = Regex.Match(j, "\"phone\"\\s*:\\s*\\{([^}]*)\\}");
            if (!m.Success) return ("", "", 0);
            var p = "{" + m.Groups[1].Value + "}";
            return (Str(p, "name"), Str(p, "version"), Int(p, "compat"));
        }

        public static int Cmp(string a, string b)
        {
            int[] P(string v) { var x = Regex.Match(v ?? "", @"(\d+)\.(\d+)\.(\d+)"); return x.Success ? new[] { int.Parse(x.Groups[1].Value), int.Parse(x.Groups[2].Value), int.Parse(x.Groups[3].Value) } : new[] { 0, 0, 0 }; }
            var p = P(a); var q = P(b);
            for (int i = 0; i < 3; i++) if (p[i] != q[i]) return p[i].CompareTo(q[i]);
            return 0;
        }

        public static void Download(string url, string path)
        {
            using (var resp = Req(url).GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(path)) src.CopyTo(dst);
        }

        /// <summary>Host 의 저장소: 옛 이름(PlayNowHost)과 새 이름(StreamOn) 둘 다 받음. 요청은 옛 주소로 보냄 (저장소 이름이 바뀌기 전에도, 바뀐 뒤에도 GitHub 이 새 주소로 넘겨 줌)</summary>
        const string HostFiles = @"^https://github\.com/kgy9948/(?:StreamOn|PlayNowHost)/releases/download/";
        static HttpWebRequest Req(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "CouchOnStream/" + Kit.Version; r.Accept = "application/vnd.github+json"; r.Timeout = 15000; r.ReadWriteTimeout = 30000;
            r.AllowAutoRedirect = true;
            return r;
        }

        /// <summary>가장 새 공식 릴리스 (없거나 못 읽으면 null)</summary>
        public static Release Latest(out string err)
        {
            var r = LatestSite();   // 사이트 releases.json (3시간 이내) → API → 릴리스의 manifest
            if (r != null) { err = null; return r; }
            r = LatestApi(out err);
            if (r != null) return r;
            // GitHub API 한도(주소마다 시간당 60번)를 넘으면: 릴리스에 든 playnow-host-latest.json
            try
            {
                string body;
                using (var resp = Req("https://github.com/kgy9948/PlayNowHost/releases/latest/download/playnow-host-latest.json").GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = rd.ReadToEnd();
                string n = Str(body, "name"), u = Str(body, "url"), d = Str(body, "sha256");
                var nm = Regex.Match(n, @"^(?:StreamOn|PlayNowHost)-(\d+\.\d+\.\d+)(-preview)?(?:-win64)?\.zip$");
                var sm = Regex.Match(body, "\"size\"\\s*:\\s*(\\d+)");
                if (nm.Success && sm.Success && d.Length == 64 && Regex.IsMatch(u, HostFiles) && u.EndsWith("/" + n))
                { err = null; return new Release { Version = nm.Groups[1].Value, Url = u, Name = n, Sha = d.ToLowerInvariant(), Size = long.Parse(sm.Groups[1].Value) }; }
                err += "; bad release manifest";
            }
            catch (Exception ex) { err += "; " + ex.Message; }
            return null;
        }

        /// <summary>kgy9948.github.io/releases.json 의 가장 새 Host 릴리스 + 그 릴리스의 playnow-host-latest.json (해시). GitHub API 를 쓰지 않음</summary>
        static Release LatestSite()
        {
            try
            {
                string body;
                using (var resp = Req("https://kgy9948.github.io/releases.json").GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = rd.ReadToEnd();
                var g = Regex.Match(body, "\"generated\"\\s*:\\s*(\\d+)");
                long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - (g.Success ? long.Parse(g.Groups[1].Value) : 0);
                if (!g.Success || age < 0 || age > 3 * 3600) return null;
                int at = body.IndexOf("\"StreamOn\""); if (at < 0) at = body.IndexOf("\"PlayNowHost\"");
                if (at < 0) return null;
                // 그 저장소 목록 안에서 가장 새 zip 이 든 릴리스의 manifest 주소
                var zips = Regex.Matches(body.Substring(at), "https://github\\.com/kgy9948/(?:StreamOn|PlayNowHost)/releases/download/(v[^/\"]+)/(?:StreamOn|PlayNowHost)-(\\d+\\.\\d+\\.\\d+)(?:-preview)?(?:-win64)?\\.zip");
                string tag = null, ver = null;
                foreach (Match z in zips) if (ver == null || Cmp(z.Groups[2].Value, ver) > 0) { ver = z.Groups[2].Value; tag = z.Groups[1].Value; }
                if (tag == null) return null;
                string m;
                using (var resp = Req("https://github.com/kgy9948/PlayNowHost/releases/download/" + tag + "/playnow-host-latest.json").GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) m = rd.ReadToEnd();
                string n = Str(m, "name"), u = Str(m, "url"), d = Str(m, "sha256");
                var nm = Regex.Match(n, @"^(?:StreamOn|PlayNowHost)-(\d+\.\d+\.\d+)(-preview)?(?:-win64)?\.zip$");
                var sm = Regex.Match(m, "\"size\"\\s*:\\s*(\\d+)");
                if (!nm.Success || !sm.Success || d.Length != 64 || !Regex.IsMatch(u, HostFiles + Regex.Escape(tag) + "/") || !u.EndsWith("/" + n)) return null;
                return new Release { Version = nm.Groups[1].Value, Url = u, Name = n, Sha = d.ToLowerInvariant(), Size = long.Parse(sm.Groups[1].Value) };
            }
            catch { return null; }
        }

        static Release LatestApi(out string err)
        {
            err = null;
            try
            {
                string body;
                using (var resp = Req("https://api.github.com/repos/kgy9948/PlayNowHost/releases?per_page=15").GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) body = rd.ReadToEnd();
                Release best = null;
                // 자산 이름마다 뒤따르는 size · digest · browser_download_url (같은 자산 안: 다음 자산 이름 전까지)
                var names = Regex.Matches(body, "\"name\"\\s*:\\s*\"((?:StreamOn|PlayNowHost)-(\\d+\\.\\d+\\.\\d+)(?:-preview)?(?:-win64)?\\.zip)\"");
                foreach (Match nm in names)
                {
                    int end = body.IndexOf("\"browser_download_url\"", nm.Index);
                    if (end < 0) continue;
                    int stop = body.IndexOf('"', body.IndexOf(':', end) + 3);
                    string a = body.Substring(nm.Index, Math.Max(0, stop - nm.Index + 1));
                    if (a.Length > 4000) continue;
                    string u = Str(a, "browser_download_url"), d = Str(a, "digest");
                    var sm = Regex.Match(a, "\"size\"\\s*:\\s*(\\d+)");
                    if (!sm.Success || !Regex.IsMatch(u, HostFiles) || !u.EndsWith("/" + nm.Groups[1].Value) || !d.StartsWith("sha256:")) continue;
                    if (best == null || Cmp(nm.Groups[2].Value, best.Version) > 0)
                        best = new Release { Version = nm.Groups[2].Value, Url = u, Name = nm.Groups[1].Value, Sha = d.Substring(7).ToLowerInvariant(), Size = long.Parse(sm.Groups[1].Value) };
                }
                if (best == null) err = "no release";
                return best;
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }

        // ── Host 0.1.4+: Host 가 스스로 ──
        public static bool HostCanSelfUpdate => InstalledCompat() >= 4 && Remote.HostInfo().running;

        /// <summary>Host 의 업데이트 상태 JSON (state · message · progress · latest · last.state …)</summary>
        public static string HostState() { try { return HostLink.ApiCall("/api/playnow/update", null); } catch { return ""; } }
        public static string HostStart(string action, bool force)
        {
            try { return HostLink.ApiCall("/api/playnow/update", "{\"action\":\"" + action + "\",\"force\":" + (force ? "true" : "false") + "}"); } catch (Exception ex) { return "{\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}"; }
        }
        public static string State(string json) => Str(json, "state");
        public static string Message(string json) => Str(json, "message");
        public static int Progress(string json) => Int(json, "progress");

        public static bool AskPhoneUpdate(bool on)
        {
            try { HostLink.ApiCall("/api/playnow/phone-update", "{\"on\":" + (on ? "true" : "false") + "}"); return true; } catch { return false; }
        }

        // ── 오래된 Host: 관리자 권한으로 이 프로그램이 ──
        /// <summary>--update-host [--force] (관리자). 0 성공 · 1 실패 · 2 스트리밍 중 · 3 이미 최신</summary>
        public static int RunElevated(bool force)
        {
            var dir = Remote.HostInfo().dir;
            if (dir.Length == 0) { Kit.Log("Host 업데이트: Host 가 설치되어 있지 않습니다"); return 1; }
            var upd = Path.Combine(dir, "update");
            void Result(string st, string msg)
            {
                try { Directory.CreateDirectory(upd); File.WriteAllText(Path.Combine(upd, "result.json"), "{\"state\":\"" + st + "\",\"message\":\"" + msg.Replace("\\", "/").Replace("\"", "'") + "\",\"time\":\"" + DateTime.Now.ToString("o") + "\"}", new UTF8Encoding(false)); } catch { }
            }
            if (!force && Remote.HostInfo().state == "streaming") { Result("failed", "streaming"); return 2; }
            var rel = Latest(out var err);
            if (rel == null) { Result("failed", "check: " + err); return 1; }
            if (!force && Cmp(rel.Version, Installed()) <= 0) { Result("idle", "up to date"); return 3; }
            try
            {
                Directory.CreateDirectory(upd);
                var zip = Path.Combine(upd, rel.Name);
                Result("downloading", rel.Name);
                using (var resp = Req(rel.Url).GetResponse())
                using (var src = resp.GetResponseStream())
                using (var dst = File.Create(zip)) src.CopyTo(dst);
                string sha;
                using (var f = File.OpenRead(zip)) using (var h = SHA256.Create()) sha = string.Concat(h.ComputeHash(f).Select(b => b.ToString("x2")));
                if (new FileInfo(zip).Length != rel.Size || sha != rel.Sha) { File.Delete(zip); Result("failed", "the download does not match the release (size or sha256)"); return 1; }
                var nw = Path.Combine(upd, "new");
                if (Directory.Exists(nw)) Directory.Delete(nw, true);
                ZipFile.ExtractToDirectory(zip, nw);
                File.Delete(zip);
                var script = Path.Combine(nw, "scripts", "playnow-update.ps1");
                if (!File.Exists(Path.Combine(nw, "playnowhost.exe")) || !File.Exists(script)) { Result("failed", "the package is incomplete"); return 1; }
                WebLock.Harden(dir);   // 켜져 있는 동안은 앱이 직접 정함 (WebLock.Start)
                var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + Kit.Quote(script)) { UseShellExecute = false, CreateNoWindow = true });
                p.WaitForExit(240000);
                var r = File.Exists(Path.Combine(upd, "result.json")) ? File.ReadAllText(Path.Combine(upd, "result.json")) : "";
                return State(r) == "done" ? 0 : 1;
            }
            catch (Exception ex) { Result("failed", ex.Message); return 1; }
        }

        /// <summary>마지막 업데이트 결과 (result.json): (state, message)</summary>
        public static (string state, string message) LastResult()
        {
            try { var p = Path.Combine(Remote.HostInfo().dir, "update", "result.json"); if (File.Exists(p)) { var j = File.ReadAllText(p); return (State(j), Message(j)); } } catch { }
            return ("", "");
        }

        // ── 켤 때 · 하루 한 번 확인 ──
        static System.Threading.Timer _daily;
        public static Release Found;   // 새 버전이 있으면
        public static event Action<Release> NewVersion;

        public static void AutoCheck()
        {
            if (!Kit.GetBool("host.updatecheck", true)) return;
            _daily = new System.Threading.Timer(_ =>
            {
                try
                {
                    var inst = Installed();
                    if (inst.Length == 0) return;
                    var r = Latest(out string _e);
                    if (r != null && Cmp(r.Version, inst) > 0) { Found = r; NewVersion?.Invoke(r); }
                }
                catch { }
            }, null, 15000, 24 * 3600 * 1000);
        }
    }
}
