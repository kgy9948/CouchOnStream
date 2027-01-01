// PlayNow Host 를 PlayNow 안에서 다루기 (트레이 아이콘 · 웹 설정 없이 한 프로그램처럼)
//   - 상태: <Host>\config\playnow-status.json (state · pairing)
//   - 기기 연결(페어링): 폰이 PIN 을 기다리면 PlayNow 가 바로 PIN 입력 창을 띄우고
//     https://127.0.0.1:<포트+1>/api/playnow/pin 으로 보냄 (이 PC 에서만, <Host>\config\playnow-local.token 필요)
//   - 서비스 다시 시작 · Host 설정(웹) 열기
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using NowKit;

namespace PlayNowStream
{
    public static class HostLink
    {
        public const string Service = "PlayNowHostService";
        static Timer _watch;
        static bool _asked;

        static string Dir => Remote.HostInfo().dir;

        static string Status()
        {
            try { var d = Dir; if (d.Length == 0) return ""; var p = Path.Combine(d, "config", "playnow-status.json"); return File.Exists(p) ? File.ReadAllText(p) : ""; }
            catch { return ""; }
        }

        /// <summary>폰이 페어링 PIN 을 기다리는 중</summary>
        public static bool PairingWaiting => Regex.IsMatch(Status(), "\"pairing\"\\s*:\\s*true");

        static int WebPort()
        {
            int port = 47989;
            try
            {
                var conf = Path.Combine(Dir, "config", "sunshine.conf");
                if (File.Exists(conf)) { var m = Regex.Match(File.ReadAllText(conf), @"(?m)^\s*port\s*=\s*(\d+)"); if (m.Success) port = int.Parse(m.Groups[1].Value); }
            }
            catch { }
            return port + 1;
        }

        /// <summary>PIN 보내기. 성공이면 null, 아니면 이유</summary>
        public static string SendPin(string pin, string name)
        {
            pin = (pin ?? "").Trim();
            if (!Regex.IsMatch(pin, @"^\d{4}$")) return I18n.T("PIN 은 숫자 4자리입니다");
            string token;
            try { token = File.ReadAllText(Path.Combine(Dir, "config", "playnow-local.token")).Trim(); }
            catch { return I18n.T("StreamOn 이 꺼져 있거나 오래된 버전입니다"); }
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create("https://127.0.0.1:" + WebPort() + "/api/playnow/pin");
                req.Method = "POST"; req.ContentType = "application/json"; req.Timeout = 8000;
                req.Headers["X-PlayNow-Token"] = token;
                // 이 PC 의 Host 자체 서명 인증서 (127.0.0.1 요청에만)
                req.ServerCertificateValidationCallback = (s, c, ch, e) => true;
                var body = Encoding.UTF8.GetBytes("{\"pin\":\"" + pin + "\",\"name\":\"" + (name ?? "").Replace("\\", "").Replace("\"", "") + "\"}");
                using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream()))
                    return Regex.IsMatch(rd.ReadToEnd(), "\"status\"\\s*:\\s*true") ? null : I18n.T("PIN 이 맞지 않거나 연결 요청이 끝났습니다");
            }
            catch (Exception ex) { return ex.GetBaseException().Message; }
        }

        // ── 스트리밍 소리: 폰에서만 · PC 기본 출력 장치 · PC 의 다른 출력 장치 · 둘 다 (Host 0.1.3+) ──
        public static readonly string[] AudioModes = { "phone", "pc", "pcdevice", "both" };
        public static string AudioModeName(string m) => m == "pc" ? I18n.T("PC 기본 출력 장치") : m == "pcdevice" ? I18n.T("PC 의 다른 출력 장치") : m == "both" ? I18n.T("PC 와 폰 둘 다") : I18n.T("폰에서만");

        public class AudioState
        {
            public string Mode = "phone", Device = "";
            public bool Virtual, Streaming;
            public List<(string id, string name, bool def)> Devices = new List<(string, string, bool)>();
            public string NameOf(string id) { foreach (var d in Devices) if (d.id == id) return d.name; return ""; }
        }

        public static string ApiCall(string path, string body) => Api(path, body);

        // ── 설정 페이지의 비밀번호 (WebLock) ──
        /// <summary>설정 페이지 포트에서 듣고 있는지 (이 PC)</summary>
        public static bool Listening() { try { using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)) { var r = s.BeginConnect(IPAddress.Loopback, WebPort(), null, null); bool ok = r.AsyncWaitHandle.WaitOne(700) && s.Connected; return ok; } } catch { return false; } }
        /// <summary>그 포트의 프로그램이 이 StreamOn 인지: 이 PC 의 열쇠 파일을 알아봄 (Sunshine 등 다른 프로그램의 비밀번호를 건드리지 않게)</summary>
        public static bool Ours() { try { return Listening() && Api("/api/playnow/clients", null).Contains("\"clients\""); } catch { return false; } }
        /// <summary>아직 비밀번호가 없을 때만 됨 (있으면 Host 가 거절)</summary>
        public static bool SetWebPassword(string user, string pass)
        {
            var j = MiniJson.Write(MiniJson.O("newUsername", user, "newPassword", pass, "confirmNewPassword", pass));
            return Regex.IsMatch(Api("/api/password", j), "\"status\"\\s*:\\s*true");
        }

        static string Api(string path, string body)
        {
            string token = File.ReadAllText(Path.Combine(Dir, "config", "playnow-local.token")).Trim();
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var req = (HttpWebRequest)WebRequest.Create("https://127.0.0.1:" + WebPort() + path);
            req.Method = body == null ? "GET" : "POST"; req.Timeout = 3000; req.ReadWriteTimeout = 3000;
            req.Headers["X-PlayNow-Token"] = token;
            req.ServerCertificateValidationCallback = (s, c, ch, e) => true;   // 이 PC 의 Host 자체 서명 인증서
            if (body != null)
            {
                req.ContentType = "application/json";
                var b = Encoding.UTF8.GetBytes(body);
                using (var st = req.GetRequestStream()) st.Write(b, 0, b.Length);
            }
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return rd.ReadToEnd();
        }

        static string JStr(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        static AudioState ParseAudio(string j)
        {
            var a = new AudioState { Mode = JStr(j, "mode"), Device = JStr(j, "device") };
            if (a.Mode.Length == 0) a.Mode = "phone";
            a.Virtual = Regex.IsMatch(j, "\"virtual\"\\s*:\\s*true");
            a.Streaming = Regex.IsMatch(j, "\"streaming\"\\s*:\\s*true");
            foreach (Match m in Regex.Matches(j, "\\{\"default\":(true|false),\"id\":\"((?:[^\"\\\\]|\\\\.)*)\",\"name\":\"((?:[^\"\\\\]|\\\\.)*)\"\\}"))
                a.Devices.Add((Regex.Unescape(m.Groups[2].Value), Regex.Unescape(m.Groups[3].Value), m.Groups[1].Value == "true"));
            return a;
        }

        /// <summary>지금 설정 (Host 가 꺼져 있거나 오래된 버전이면 null)</summary>
        public static AudioState GetAudio()
        {
            try { return Dir.Length == 0 ? null : ParseAudio(Api("/api/playnow/audio", null)); } catch { return null; }
        }

        /// <summary>바꾸기 (스트리밍 중이면 바로 적용). 성공하면 새 상태</summary>
        public static AudioState SetAudio(string mode, string device)
        {
            try
            {
                string esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
                return ParseAudio(Api("/api/playnow/audio", "{\"mode\":\"" + esc(mode) + "\",\"device\":\"" + esc(device) + "\"}"));
            }
            catch { return null; }
        }

        /// <summary>페어링 요청을 지켜보다 PIN 창을 띄움 (UI 스레드에서 한 번)</summary>
        public static void StartWatch()
        {
            if (_watch != null) return;
            WebLock.Start();
            _watch = new Timer { Interval = 1500 };
            _watch.Tick += (s, e) =>
            {
                if (!Kit.GetBool("host.pinprompt", true) || Dir.Length == 0) return;
                bool w = PairingWaiting;
                if (!w) { _asked = false; return; }
                if (_asked) return;
                _asked = true;
                AskPin();
            };
            _watch.Start();
        }

        /// <summary>짝짓기 요청이 왔을 때 (UI 스레드). 앱이 PIN 창을 띄움</summary>
        public static event Action PinWanted;
        public static void AskPin() => PinWanted?.Invoke();

        /// <summary>Host 서비스 다시 시작 (관리자 확인 창)</summary>
        public static void Restart()
        {
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c sc stop " + Service + " & timeout /t 2 >nul & sc start " + Service)
                { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch { }
        }

        /// <summary>Host 의 자세한 설정 (인코더 · 화면 · 오디오 · 네트워크) — 웹 화면</summary>
        public static void OpenSettings(IWin32Window owner = null) { if (WebLock.Login() != null) WebLock.Show(owner); else OpenPage(); }
        public static void OpenPage() => Kit.Open("https://localhost:" + WebPort() + "/");

        // ── 기기 권한 (Host 0.1.5+): 웹 대신 PlayNow 에서 ──
        public class Client { public string Uuid, Name; public uint Perm; }
        public class ClientState { public List<Client> Clients = new List<Client>(); public bool NewFull; public uint All = 0x071F1F00; }
        public static readonly (uint bit, string ko)[] PermBits =
        {
            (0x100, "컨트롤러"), (0x200, "터치"), (0x400, "펜"), (0x800, "마우스"), (0x1000, "키보드"),
            (0x10000, "클립보드 보내기 (폰 → PC)"), (0x20000, "클립보드 받기 (PC → 폰)"), (0x40000, "파일 올리기"), (0x80000, "파일 받기"), (0x100000, "PC 명령 실행"),
            (0x1000000, "앱 목록 보기"), (0x2000000, "화면 보기"), (0x4000000, "앱 실행 · 끝내기"),
        };
        public const uint PermDefault = 0x1000000 | 0x2000000;

        static ClientState ParseClients(string json)
        {
            var o = MiniJson.Parse(json);
            var st = new ClientState { NewFull = MiniJson.Get(o, "new_device_full") is bool b && b, All = (uint)MiniJson.Num(o, 0x071F1F00, "all") };
            foreach (var c in MiniJson.Arr(MiniJson.Get(o, "clients")) ?? new List<object>())
                st.Clients.Add(new Client { Uuid = MiniJson.Str(c, "uuid") ?? "", Name = MiniJson.Str(c, "name") ?? "?", Perm = (uint)MiniJson.Num(c, 0, "perm") });
            return st;
        }
        /// <summary>짝지은 기기와 권한. Host 가 꺼져 있거나 오래된 버전이면 null</summary>
        public static ClientState Clients() { try { return ParseClients(Api("/api/playnow/clients", null)); } catch { return null; } }
        public static ClientState SetPerm(string uuid, uint perm) { try { return ParseClients(Api("/api/playnow/clients", "{\"uuid\":\"" + uuid + "\",\"perm\":" + perm + "}")); } catch { return null; } }
        public static ClientState SetNewFull(bool on) { try { return ParseClients(Api("/api/playnow/clients", "{\"new_device_full\":" + (on ? "true" : "false") + "}")); } catch { return null; } }
        public static ClientState Unpair(string uuid) { try { return ParseClients(Api("/api/playnow/clients", "{\"unpair\":\"" + uuid + "\"}")); } catch { return null; } }
    }
}
