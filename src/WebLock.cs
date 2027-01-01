// StreamOn 설정 페이지(웹)의 비밀번호: 아무도 정하지 않았으면 앱이 임의의 긴 비밀번호를 정해 둠
//   - 이미 정해진 비밀번호는 바꾸지 않음. 앱이 모르는 비밀번호면 알려 주고, 사용자가 고를 때만 지움 (관리자 확인)
//   - 보관: 이 Windows 사용자만 풀 수 있게 (DPAPI). 기록 · 명령줄 · 버그 신고에는 넣지 않음
//   - CouchOn 과 CouchOn Stream 이 같은 StreamOn 을 쓰므로 둘이 같은 파일을 봄
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    public static class WebLock
    {
        /// <summary>NoHost 설치 안 됨 · Open 아직 비밀번호 없음 · Ours 앱이 정함 · Other 앱이 모르는 비밀번호 · Unknown 확인 못 함</summary>
        public enum St { NoHost, Open, Ours, Other, Unknown }
        public static St State { get; private set; } = St.Unknown;
        public static event Action<string> Notice;   // 알림에 보일 글 (UI 스레드)
        public static event Action Changed;

        static string Folder => Kit.Portable ? Kit.DataDir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NAMU.LABS", "StreamOn");
        static string Saved => Path.Combine(Folder, "web.dat");
        static string Next => Path.Combine(Folder, "web.next");
        static readonly byte[] Mix = Encoding.UTF8.GetBytes("NAMU.LABS StreamOn web");

        static string ConfPath(string dir) => Path.Combine(dir, "config", "sunshine.conf");
        static string CredsPath(string dir)
        {
            var f = "sunshine_state.json";
            try { var m = Regex.Match(File.ReadAllText(ConfPath(dir)), @"(?m)^\s*credentials_file\s*=\s*(.+?)\s*$"); if (m.Success) f = m.Groups[1].Value; } catch { }
            return Path.Combine(dir, "config", f);   // 절대 경로면 그대로
        }

        static (string user, string pass) Load(string file)
        {
            try
            {
                var o = MiniJson.Parse(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file), Mix, DataProtectionScope.CurrentUser)));
                return (MiniJson.Str(o, "u") ?? "", MiniJson.Str(o, "p") ?? "");
            }
            catch { return ("", ""); }
        }
        static string NewPass()
        {
            const string a = "abcdefghjkmnpqrstuvwxyz23456789"; var s = new StringBuilder(); var b = new byte[1];
            using (var g = RandomNumberGenerator.Create()) while (s.Length < 24) { g.GetBytes(b); if (b[0] < 248) s.Append(a[b[0] % 31]); }
            return s.ToString();
        }

        /// <summary>Host 가 저장한 (이름, 소금, 해시). 아직 없으면 이름이 "", 못 읽으면 null</summary>
        static (string user, string salt, string hash)? Creds(string dir)
        {
            try
            {
                var f = CredsPath(dir); if (!File.Exists(f)) return ("", "", "");
                string text; using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(fs, Encoding.UTF8)) text = r.ReadToEnd();
                var o = MiniJson.Parse(text); if (MiniJson.Obj(o) == null) return null;
                return (MiniJson.Str(o, "username") ?? "", MiniJson.Str(o, "salt") ?? "", MiniJson.Str(o, "password") ?? "");
            }
            catch { return null; }
        }
        static bool Match((string user, string salt, string hash) c, (string user, string pass) s)
        {
            if (s.pass.Length == 0 || !string.Equals(c.user, s.user, StringComparison.OrdinalIgnoreCase)) return false;
            byte[] h; using (var sha = SHA256.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes(s.pass + c.salt));
            string Hex(IEnumerable<byte> b) => string.Concat(b.Select(x => x.ToString("x2")));
            return string.Equals(Hex(h), c.hash, StringComparison.OrdinalIgnoreCase) || string.Equals(Hex(h.Reverse()), c.hash, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>지금 상태 (파일만 봄)</summary>
        static St Look(string dir)
        {
            if (dir.Length == 0) return St.NoHost;
            var c = Creds(dir); if (c == null) return St.Unknown;
            if (c.Value.user.Length == 0) return St.Open;
            if (Match(c.Value, Load(Saved))) return St.Ours;
            if (Match(c.Value, Load(Next))) { try { File.Copy(Next, Saved, true); File.Delete(Next); } catch { } return St.Ours; }
            return St.Other;
        }
        /// <summary>앱이 정한 이름 · 비밀번호 (Ours 일 때만). 화면에 보여 줄 때만 씀</summary>
        public static (string user, string pass)? Login() { var d = HostSetup.Find(); return Look(d) == St.Ours ? Load(Saved) : ((string, string)?)null; }

        /// <summary>비밀번호가 없으면 정함. 끝난 뒤의 상태</summary>
        static St Ensure()
        {
            var dir = HostSetup.Find(); var st = Look(dir);
            if (st != St.Open && st != St.Unknown) return st;
            if (!HostLink.Ours()) return st;   // 꺼져 있거나 다른 프로그램이 그 포트를 씀
            using (var mx = new Mutex(false, @"Local\NAMU.LABS.StreamOn.Web"))
            {
                bool got; try { got = mx.WaitOne(8000); } catch (AbandonedMutexException) { got = true; }
                if (!got) return st;
                try
                {
                    st = Look(dir); if (st != St.Open && st != St.Unknown) return st;
                    var p = NewPass(); Directory.CreateDirectory(Folder);
                    // 먼저 보관해 둠: 정한 직후 앱이 꺼져도 잃어버리지 않게
                    File.WriteAllBytes(Next, ProtectedData.Protect(Encoding.UTF8.GetBytes(MiniJson.Write(MiniJson.O("u", "couchon", "p", p))), Mix, DataProtectionScope.CurrentUser));
                    bool ok = false; try { ok = HostLink.SetWebPassword("couchon", p); } catch { }
                    st = Look(dir);
                    Kit.Log("StreamOn 설정 페이지 비밀번호: " + (st == St.Ours ? "정함" : ok ? "확인 못 함" : "정하지 못함 (" + st + ")"));
                    return st;
                }
                finally { mx.ReleaseMutex(); }
            }
        }

        static System.Threading.Timer _t; static int _busy, _fails;
        /// <summary>앱이 켜져 있는 동안: 정해질 때까지 몇 초마다, 그 뒤에는 가끔 (Host 를 새로 깔았거나 초기화했을 때)</summary>
        public static void Start() { if (_t == null) _t = new System.Threading.Timer(_ => Tick(), null, 300, Timeout.Infinite); }
        /// <summary>곧바로 다시 확인 (설치 · 업데이트 · 초기화 뒤)</summary>
        public static void Again() { _fails = 0; _t?.Change(300, Timeout.Infinite); }
        static void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            int next = 60000;
            try
            {
                var st = Ensure(); bool open = st == St.Open || st == St.Unknown;
                next = st == St.NoHost ? 30000 : !open ? 300000 : ++_fails < 40 ? 3000 : 15000;
                if (st != State) { State = st; Hub.Post(() => Changed?.Invoke()); }
                if (st == St.Other) Once("other", OtherText);
                else if (open && _fails == 20) Say(OpenText);   // 1분쯤 지나도 안 됨
            }
            catch (Exception ex) { Kit.Log("StreamOn 설정 페이지 확인: " + ex.GetType().Name); }
            finally { Interlocked.Exchange(ref _busy, 0); _t?.Change(next, Timeout.Infinite); }
        }
        /// <summary>같은 비밀번호에 대해서는 한 번만 알림</summary>
        static void Once(string what, string text)
        {
            var c = Creds(HostSetup.Find()); string mark = what + ":" + (c?.salt ?? "");
            if (Kit.Get("host.web.told", "") == mark) return;
            Kit.Set("host.web.told", mark); Say(text);
        }
        static void Say(string s) => Hub.Post(() => Notice?.Invoke(I18n.T(s)));

        public const string OpenText = "StreamOn 설정 페이지에 아직 비밀번호가 없습니다. 같은 네트워크의 다른 사람이 열 수 있으니 StreamOn 을 켜 두세요. 켜지면 앱이 비밀번호를 정합니다.";
        public const string OtherText = "StreamOn 설정 페이지에 이 앱이 정하지 않은 비밀번호가 있습니다. 직접 정한 것이 아니라면 초기화하세요.";
        public static string Text(St s) => I18n.T(s == St.Ours ? "비밀번호로 잠겨 있음" : s == St.Other ? OtherText : s == St.NoHost ? "StreamOn 없음" : OpenText);

        /// <summary>상태 글 (바뀌면 따라 바뀜)</summary>
        public static void Bind(System.Windows.Forms.Label l, bool demo)
        {
            void Put() { var st = demo ? St.Ours : State; bool wait = st == St.Unknown && _fails == 0; l.Text = wait ? I18n.T("확인하는 중…") : Text(st); l.ForeColor = st == St.Ours || wait ? NowKit.UI.T.Cur.SubText : NowKit.UI.T.Cur.Warn; }
            Put(); if (demo) return;
            Action up = null; up = () => { if (l.IsDisposed) { Changed -= up; return; } Put(); };
            Changed += up; l.Disposed += (s, e) => Changed -= up;
        }

        // ── 관리자 프로세스 ──
        /// <summary>Host 를 켜기 전에: 아직 비밀번호가 없으면 설정 페이지를 이 PC 에서만 열리게 (직접 고른 값이 있으면 그대로)</summary>
        public static void Harden(string dir, bool force = false)
        {
            try
            {
                var c = Creds(dir); if (!force && c != null && c.Value.user.Length > 0) return;
                var f = ConfPath(dir); Directory.CreateDirectory(Path.GetDirectoryName(f));
                var t = File.Exists(f) ? File.ReadAllText(f) : ""; const string rx = @"(?m)^[ \t]*origin_web_ui_allowed[ \t]*=.*$";
                if (Regex.IsMatch(t, rx)) { if (!force) return; t = Regex.Replace(t, rx, "origin_web_ui_allowed = pc"); }
                else t = t.TrimEnd('\r', '\n') + (t.Length > 0 ? "\n" : "") + "origin_web_ui_allowed = pc\n";
                File.WriteAllText(f, t, new UTF8Encoding(false));
            }
            catch (Exception ex) { Kit.Log("StreamOn 설정 페이지 제한: " + ex.Message); }
        }
        // 켜기 전에 미리 정해 두기: 사용자 쪽 앱이 비밀번호를 만들어 보관하고, 관리자 프로세스에는 (이름 · 소금 · 해시) 만 파일로 건넴
        static string SeedFile => Path.Combine(Folder, "web.seed");
        /// <summary>관리자 프로세스에 붙일 인자 (이미 비밀번호가 있으면 ""). fresh = 지금 것을 지우고 새로</summary>
        public static string SeedArg(bool fresh = false)
        {
            try
            {
                var st = Look(HostSetup.Find(true)); if (!fresh && (st == St.Ours || st == St.Other)) return "";
                string p = NewPass(), salt = NewPass().Substring(0, 16); Directory.CreateDirectory(Folder);
                File.WriteAllBytes(Next, ProtectedData.Protect(Encoding.UTF8.GetBytes(MiniJson.Write(MiniJson.O("u", "couchon", "p", p))), Mix, DataProtectionScope.CurrentUser));
                byte[] h; using (var sha = SHA256.Create()) h = sha.ComputeHash(Encoding.UTF8.GetBytes(p + salt));
                File.WriteAllText(SeedFile, MiniJson.Write(MiniJson.O("username", "couchon", "salt", salt, "password", string.Concat(h.Reverse().Select(x => x.ToString("X2"))))), new UTF8Encoding(false));
                return " --web-seed " + Kit.Quote(SeedFile);
            }
            catch (Exception ex) { Kit.Log("StreamOn 설정 페이지 준비: " + ex.GetType().Name); return ""; }
        }
        static string _seed;
        /// <summary>--web-seed 파일을 떼어 냄 (나머지 인자는 그대로)</summary>
        public static string[] TakeSeed(string[] args)
        {
            int i = Array.IndexOf(args, "--web-seed"); if (i < 0 || i + 1 >= args.Length) return args;
            _seed = args[i + 1]; return args.Where((a, n) => n != i && n != i + 1).ToArray();
        }
        /// <summary>Host 가 멈춰 있을 때: 비밀번호가 없으면 건네받은 것으로 정하고, 없으면 설정 페이지를 이 PC 로 제한</summary>
        public static void Prepare(string dir)
        {
            Harden(dir);
            try
            {
                if (_seed == null || !File.Exists(_seed)) return;
                var o = MiniJson.Parse(File.ReadAllText(_seed)); try { File.Delete(_seed); } catch { }
                string u = MiniJson.Str(o, "username") ?? "", s = MiniJson.Str(o, "salt") ?? "", h = MiniJson.Str(o, "password") ?? "";
                if (u.Length == 0 || s.Length < 8 || !Regex.IsMatch(h, "^[0-9A-F]{64}$")) return;
                var c = Creds(dir); if (c == null || c.Value.user.Length > 0) return;   // 이미 정해진 것은 그대로
                var f = CredsPath(dir); var d = File.Exists(f) ? MiniJson.Obj(MiniJson.Parse(File.ReadAllText(f))) : new Dictionary<string, object>(); if (d == null) return;
                d["username"] = u; d["salt"] = s; d["password"] = h; Put(f, d);
            }
            catch (Exception ex) { Kit.Log("StreamOn 설정 페이지 준비: " + ex.Message); }
        }
        static bool Put(string f, Dictionary<string, object> d)
        {
            var tmp = f + ".tmp"; File.WriteAllText(tmp, MiniJson.Write(d), new UTF8Encoding(false));
            if (MiniJson.Obj(MiniJson.Parse(File.ReadAllText(tmp))) == null) { File.Delete(tmp); return false; }
            File.Copy(tmp, f, true); File.Delete(tmp); return true;   // 권한(ACL)을 그대로 두려고 덮어씀
        }
        /// <summary>--host-web-reset (관리자): 설정 페이지의 비밀번호만 지우고 다시 켬. 짝지은 기기 · 앱 목록은 그대로. 새 비밀번호는 앱이 정함</summary>
        public static int ResetElevated()
        {
            if (!Kit.IsAdmin) return 1;
            var dir = HostSetup.Find(true); if (dir.Length == 0) return 1;
            try
            {
                Kit.Run("sc.exe", "stop " + HostSetup.Service, 20000);
                for (int i = 0; i < 60 && HostLink.Listening(); i++) Thread.Sleep(250);
                int rc = Reset(dir) ? 0 : 1;
                Kit.Run("sc.exe", "start " + HostSetup.Service, 20000);
                return rc;
            }
            catch (Exception ex) { Kit.Log("StreamOn 비밀번호 초기화: " + ex.Message); return 1; }
        }
        public static bool Reset(string dir)
        {
            var f = CredsPath(dir); if (!File.Exists(f)) { Harden(dir, true); Prepare(dir); return true; }
            var d = MiniJson.Obj(MiniJson.Parse(File.ReadAllText(f))); if (d == null) return false;
            foreach (var k in new[] { "username", "password", "salt" }) d.Remove(k);
            Harden(dir, true); if (!Put(f, d)) return false;
            Prepare(dir); return true;
        }

        // ── 화면 ──
        /// <summary>'웹 설정 비밀번호' 창</summary>
        public static void Show(System.Windows.Forms.IWin32Window owner, bool demo = false)
        {
            var st = demo ? St.Ours : Look(HostSetup.Find()); var title = I18n.T("웹 설정 비밀번호");
            if (st == St.Ours)
            {
                var l = demo ? ("couchon", "sample-sample-sample") : Load(Saved);
                int r = Dialogs.Custom(owner, title, I18n.T("StreamOn 설정 페이지에 로그인할 때 씁니다. 앱이 임의로 정했고, 이 Windows 사용자만 볼 수 있게 보관합니다."),
                    new[] { "비밀번호 복사하고 열기", "비밀번호 복사", "닫기" }, b =>
                    {
                        b.Body.Controls.Add(Line(I18n.T("사용자 이름"), l.Item1)); b.Body.Controls.Add(Line(I18n.T("비밀번호"), l.Item2));
                    });
                if ((r == 0 || r == 1) && !demo) { try { System.Windows.Forms.Clipboard.SetText(l.Item2); } catch { } if (r == 0) HostLink.OpenPage(); }
            }
            else if (st == St.Other)
            {
                if (Dialogs.Confirm(owner, I18n.T("이 앱이 정하지 않은 비밀번호입니다. 직접 정했다면 그대로 두세요.") + "\n\n" + I18n.T("정한 기억이 없으면 초기화하세요. 지금 스트리밍이 끊기고 StreamOn 이 다시 켜지며, 앱이 새 비밀번호를 정합니다. 연결한 기기는 그대로입니다. 초기화한 뒤 '웹에서 설정'의 앱 목록에 모르는 항목이 없는지, 연결된 기기에 모르는 기기가 없는지 확인하세요."), "초기화", "그대로 두기", true, title))
                {
                    if (!Kit.RelaunchElevated("--host-web-reset" + SeedArg(true), true)) Dialogs.Error(owner, I18n.T("관리자 권한을 허용해야 바꿀 수 있습니다"));
                    HostSetup.Refresh(); Again();
                }
            }
            else Dialogs.Info(owner, Text(st), title);
        }
        static System.Windows.Forms.Control Line(string k, string v)
        {
            var t = NowKit.UI.T.Cur; int D(int x) => NowKit.UI.T.Dpi(x);
            var p = new System.Windows.Forms.FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = System.Drawing.Color.Transparent, Margin = new System.Windows.Forms.Padding(0, D(4), 0, D(4)) };
            p.Controls.Add(new System.Windows.Forms.Label { Text = k, AutoSize = false, Width = D(120), Height = D(26), TextAlign = System.Drawing.ContentAlignment.MiddleLeft, ForeColor = t.SubText, Font = t.Font, BackColor = System.Drawing.Color.Transparent });
            p.Controls.Add(new System.Windows.Forms.TextBox { Text = v, ReadOnly = true, BorderStyle = System.Windows.Forms.BorderStyle.None, Width = D(330), Font = new System.Drawing.Font("Consolas", t.Font.Size + 1), ForeColor = t.Text, BackColor = t.Window, Margin = new System.Windows.Forms.Padding(0, D(5), 0, 0) });
            return p;
        }
    }
}
