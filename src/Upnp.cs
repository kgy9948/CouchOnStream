// UPnP 로 공유기 포트 자동 열기 (PlayNow Host = Sunshine 의 upnp 설정). 기본 꺼짐
//  켜기 · 끄기: <Host>\config\sunshine.conf 의 upnp 값을 바꾸고 Host 서비스를 다시 시작 (관리자 확인 창 한 번: PlayNowStream.exe --host-upnp on|off)
//  상태: 공유기에 열린 포트 · 바깥 IP 를 HNetCfg.NATUPnP 로 읽기만 (몇 초 걸릴 수 있어 뒤에서)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    public static class Upnp
    {
        static string T(string s) => I18n.T(s);
        static string Conf { get { var d = HostSetup.Find(); return d.Length == 0 ? null : Path.Combine(d, "config", "sunshine.conf"); } }

        /// <summary>Host 설정의 upnp (Host 가 없으면 null)</summary>
        static bool? _on; static int _onAt;
        public static bool? On
        {
            get
            {
                if (_onAt != 0 && Environment.TickCount - _onAt < 2000) return _on;
                _onAt = Environment.TickCount; return _on = ReadOn();
            }
        }
        static bool? ReadOn()
        {
            {
                var c = Conf; if (c == null) return null;
                try
                {
                    if (!File.Exists(c)) return false;
                    var m = Regex.Match(File.ReadAllText(c), @"(?m)^\s*upnp\s*=\s*(\S+)");
                    return m.Success && Regex.IsMatch(m.Groups[1].Value, "^(true|yes|enable|enabled|on|1)$", RegexOptions.IgnoreCase);
                }
                catch { return false; }
            }
        }

        public const string Warning = "켜면 StreamOn 의 스트리밍 포트(47984 · 47989 · 47998~48000 · 48010)가 인터넷 쪽에 열립니다. 밖에서도 연결할 수 있지만, 누구나 이 PC 에 접속을 시도할 수 있게 됩니다. 연결하려면 여전히 PIN 으로 짝지어야 하고, 짝지은 기기만 들어올 수 있습니다. 설정을 바꾸면 StreamOn 이 다시 시작되어 지금 스트리밍이 끊깁니다.";

        /// <summary>켜기 · 끄기 (관리자 확인 창 한 번). 오류 문자열 또는 null</summary>
        public static string Set(bool on)
        {
            if (Conf == null) return T("StreamOn 이 설치되어 있지 않습니다");
            _onAt = 0; if (On == on) return null;
            if (!Kit.IsAdmin)
            {
                if (!Kit.RelaunchElevated("--host-upnp " + (on ? "on" : "off"), true)) return T("관리자 권한을 허용해야 바꿀 수 있습니다");
                _st = null; _onAt = 0;
                return On == on ? null : T("바꾸지 못했습니다. 로그를 확인하세요");
            }
            return Apply(on);
        }
        /// <summary>관리자 프로세스: PlayNowStream.exe --host-upnp on|off</summary>
        public static int Elevated(bool on) => Apply(on) == null ? 0 : 1;

        static string Apply(bool on)
        {
            try
            {
                var c = Conf; if (c == null) return T("StreamOn 이 설치되어 있지 않습니다");
                var text = File.Exists(c) ? File.ReadAllText(c) : "";
                var line = "upnp = " + (on ? "enabled" : "disabled");
                text = Regex.IsMatch(text, @"(?m)^\s*upnp\s*=") ? Regex.Replace(text, @"(?m)^\s*upnp\s*=.*$", line) : text.TrimEnd('\r', '\n') + (text.Length > 0 ? "\n" : "") + line + "\n";
                File.WriteAllText(c, text, new UTF8Encoding(false));
                // 설정은 Host 가 시작할 때 읽음 → 켜져 있으면 다시 시작 (끄면 Host 가 닫히며 열어 둔 포트를 지움)
                Kit.Run("sc.exe", "stop " + HostSetup.Service, 20000);
                for (int i = 0; i < 40 && Running(); i++) Thread.Sleep(250);
                Kit.Run("sc.exe", "start " + HostSetup.Service, 20000);
                Kit.Log("StreamOn UPnP → " + (on ? "켬" : "끔"));
                _st = null; _onAt = 0;
                return null;
            }
            catch (Exception ex) { Kit.Log("UPnP 바꾸기 실패: " + ex.Message); return ex.Message; }
        }
        static bool Running() { try { using (var s = new System.ServiceProcess.ServiceController(HostSetup.Service)) return s.Status != System.ServiceProcess.ServiceControllerStatus.Stopped; } catch { return false; } }

        // ── 공유기 상태 (읽기만) ──
        public sealed class State
        {
            public bool Supported;                     // 공유기가 UPnP 에 답함
            public string ExternalIp = "";
            public List<string> Ports = new List<string>();   // "47989/TCP → 192.168.0.5 (Sunshine - Client HTTP)"
            public DateTime At;
        }
        static State _st; static int _busy;
        /// <summary>마지막으로 읽은 상태 (없으면 null). 뒤에서 다시 읽기: Refresh</summary>
        public static State Last => _st;
        public static event Action Changed;
        public static void Refresh()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            var t = new Thread(() =>
            {
                try { _st = Read(); Hub.Post(() => Changed?.Invoke()); }
                catch { }
                finally { Interlocked.Exchange(ref _busy, 0); }
            }) { IsBackground = true, Name = "upnp" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
        public static bool Busy => _busy == 1;

        static readonly int[] HostPorts = { 47984, 47989, 47990, 47998, 47999, 48000, 48010 };
        static State Read()
        {
            var st = new State { At = DateTime.Now };
            var type = Type.GetTypeFromProgID("HNetCfg.NATUPnP");
            if (type == null) return st;
            object nat = null;
            try
            {
                nat = Activator.CreateInstance(type);
                dynamic col = ((dynamic)nat).StaticPortMappingCollection;   // 공유기가 없거나 UPnP 가 꺼져 있으면 null
                if (col == null) return st;
                st.Supported = true;
                foreach (dynamic m in col)
                {
                    try
                    {
                        int ext = m.ExternalPort; string proto = m.Protocol, desc = m.Description ?? "", client = m.InternalClient ?? "";
                        if (st.ExternalIp.Length == 0) st.ExternalIp = m.ExternalIPAddress ?? "";
                        if (desc.IndexOf("Sunshine", StringComparison.OrdinalIgnoreCase) < 0 && desc.IndexOf("PlayNow", StringComparison.OrdinalIgnoreCase) < 0 && desc.IndexOf("StreamOn", StringComparison.OrdinalIgnoreCase) < 0 && Array.IndexOf(HostPorts, ext) < 0) continue;
                        st.Ports.Add(ext + "/" + proto + " → " + client + (desc.Length > 0 ? " (" + desc + ")" : ""));
                    }
                    catch { }
                }
                st.Ports.Sort(StringComparer.Ordinal);
            }
            catch { }
            finally { if (nat != null) try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(nat); } catch { } }
            return st;
        }

        public static string StatusText(State s)
        {
            if (s == null) return Busy ? T("공유기 확인 중…") : T("확인 안 함");
            if (!s.Supported) return T("공유기가 UPnP 를 지원하지 않거나 꺼져 있음");
            var ip = s.ExternalIp.Length > 0 ? I18n.F("바깥 IP {0}", s.ExternalIp) : T("바깥 IP 모름");
            return ip + " · " + (s.Ports.Count == 0 ? T("열린 Host 포트 없음") : I18n.F("열린 Host 포트 {0}개", s.Ports.Count));
        }
    }
}
