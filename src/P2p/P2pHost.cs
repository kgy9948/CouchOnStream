// 자체 VPN (P2P) — PC 쪽 관리: 설정 · 신호(MQTT) 듣기 · '내 PC 찾기' 알림 · 연결 목록 · 명령줄.
//
//  켜면 (기본 꺼짐 · 켤 때 경고) PlayNow Stream 이 켜져 있는 동안:
//   1) 공개 중계(MQTT)의 내 방 주제를 듣다가 폰의 연결 요청(offer)이 오면 UDP 소켓 하나를 열고 후보를 답(answer)으로 보냄 → Tunnel 이 구멍을 뚫음
//   2) '내 PC 찾기': 방 주제/pc 에 이 PC 의 이름 · Host uuid · 같은 망 IP · Tailscale IP · (UPnP 가 켜져 있으면) 바깥 IP 를 봉해서 남겨 둠 (retain)
//  상대 기기는 Host 와 이미 짝지은 상태여야 한다 (터널 너머에서도 PIN 짝짓기 · 기기 권한은 그대로).
//  중계 서버(TURN)가 없어서 양쪽이 모두 대칭 NAT 이면 연결되지 않는다 → Tailscale 을 권함.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream.P2p
{
    public static class P2pHost
    {
        static string T(string s) => I18n.T(s);
        public static void Log(string s) { try { Kit.Log(s); } catch { } }

        public const string Warning = "켜면 이 PC 가 공개 중계 서버(MQTT)를 통해 연결 코드를 가진 기기의 접속 요청을 받고, 암호화된 P2P 터널로 StreamOn 의 스트리밍 포트(짝짓기 · 정보 · RTSP · 영상 · 소리 · 조작)를 인터넷 너머로 이어 줍니다. 공유기 포트는 열지 않지만, 연결 코드가 새면 누구나 Host 에 접속을 시도할 수 있게 됩니다 (짝짓기 PIN · 짝지은 기기만 들어오는 것은 그대로). 코드는 짝지은 내 기기에만 주고, 샜다면 '새 코드' 로 바꾸세요. 중계 서버는 봉한(암호화한) 신호만 전달하고 화면 · 입력은 보지 못합니다.";
        public const string Limits = "중계(TURN) 서버가 없어 양쪽 모두 대칭 NAT(일부 LTE · 회사 · 학교망)이면 연결되지 않습니다. 그럴 땐 Tailscale 을 쓰세요.";

        public static bool On => Kit.GetBool("p2p.on", false);
        public static string CodeText { get { var c = Kit.Get("p2p.code", ""); return Code.Parse(c) == null ? "" : c; } }

        /// <summary>켜기 · 끄기 (코드가 없으면 새로 만듦)</summary>
        public static void Set(bool on)
        {
            if (on && CodeText.Length == 0) Kit.Set("p2p.code", Code.New());
            Kit.Set("p2p.on", on);
            if (on) Start(); else { ClearPresence(); Stop(); }
        }
        /// <summary>새 코드 (예전 코드를 가진 기기는 더 이상 연결 못 함)</summary>
        public static void NewCode()
        {
            ClearPresence();
            Kit.Set("p2p.code", Code.New());
            if (On) Start();
        }
        public static string Link => "playnow://p2p?c=" + CodeText.Replace("-", "");

        // ── Host 정보 ──
        public static int BasePort
        {
            get
            {
                try
                {
                    var d = HostSetup.Find(); if (d.Length == 0) return 47989;
                    var c = Path.Combine(d, "config", "sunshine.conf");
                    var m = File.Exists(c) ? Regex.Match(File.ReadAllText(c), @"(?m)^\s*port\s*=\s*(\d+)") : Match.Empty;
                    return m.Success ? int.Parse(m.Groups[1].Value) : 47989;
                }
                catch { return 47989; }
            }
        }
        public static string HostUuid()
        {
            try
            {
                var d = HostSetup.Find(); if (d.Length == 0) return "";
                var f = Path.Combine(d, "config", "sunshine_state.json");
                var m = File.Exists(f) ? Regex.Match(File.ReadAllText(f), "\"uniqueid\"\\s*:\\s*\"([^\"]+)\"") : Match.Empty;
                return m.Success ? m.Groups[1].Value : "";
            }
            catch { return ""; }
        }
        public static string HostName()
        {
            try
            {
                var d = HostSetup.Find();
                var c = d.Length == 0 ? null : Path.Combine(d, "config", "sunshine.conf");
                var m = c != null && File.Exists(c) ? Regex.Match(File.ReadAllText(c), @"(?m)^\s*sunshine_name\s*=\s*(.+?)\s*$") : Match.Empty;
                if (m.Success && m.Groups[1].Value.Length > 0) return m.Groups[1].Value;
            }
            catch { }
            return Environment.MachineName;
        }

        // ── 상태 ──
        public static string State = "";
        public static string Nat = "";            // open · cone · symmetric · unknown
        public static string PublicIp = "";
        public static string Broker = "";
        static readonly List<Tunnel> _tunnels = new List<Tunnel>();
        public static List<Tunnel> Tunnels { get { lock (_tunnels) return _tunnels.Where(t => !t.Dead).ToList(); } }
        public static event Action Changed;
        static void Fire() { try { Hub.Post(() => { try { Changed?.Invoke(); } catch { } }); } catch { } }

        public static string StatusText()
        {
            if (!On) return T("꺼짐");
            var n = Tunnels.Count(t => t.Path != null);
            var s = State.Length > 0 ? State : T("시작하는 중…");
            if (n > 0) s = I18n.F("기기 {0}대 연결됨", n);
            if (Nat == "symmetric") s += " · " + T("대칭 NAT (연결이 어려울 수 있음)");
            return s;
        }

        // ── 시작 · 멈춤 ──
        static CancellationTokenSource _cts;
        static Mutex _single;
        public static void Start()
        {
            Stop();
            if (!On || CodeText.Length == 0) return;
            // 한 PC 에서 하나만 (앱 · 명령줄 'p2p run' 이 함께 켜져도 답은 하나만)
            try
            {
                if (_single == null)
                {
                    var m = new Mutex(false, "Global\\NAMU.LABS.PlayNow.P2p");
                    bool got; try { got = m.WaitOne(0); } catch (AbandonedMutexException) { got = true; }
                    if (!got) { m.Dispose(); State = T("CouchOn 이 이미 P2P 를 맡고 있음 (CouchOn 의 코드를 쓰세요)"); Fire(); return; }
                    _single = m;
                }
            }
            catch { }
            var cts = _cts = new CancellationTokenSource();
            State = T("중계에 연결하는 중…");
            Task.Run(() => Listen(cts.Token));
            Fire();
        }
        public static void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            _cts = null;
            foreach (var t in Tunnels) t.Dispose();
            State = "";
            Fire();
        }

        // 중계 두 곳에 모두 연결해 둠: 한쪽이 막히거나 양쪽 기기가 서로 다른 중계를 골라도 만날 수 있게
        static readonly Dictionary<string, Mqtt> _mqs = new Dictionary<string, Mqtt>();
        static List<Mqtt> Live { get { lock (_mqs) return _mqs.Values.Where(m => !m.Closed).ToList(); } }
        static readonly Dictionary<string, DateTime> _seen = new Dictionary<string, DateTime>();

        static async Task Listen(CancellationToken ct)
        {
            await Task.Run(() => ProbeNat());
            await Task.WhenAll(Mqtt.Brokers.Select(b => Listen(b, ct)));
        }
        static async Task Listen(string broker, CancellationToken ct)
        {
            var secret = Code.Parse(CodeText); var topic = Code.Topic(secret); var key = Code.SealKey(secret);
            bool first = broker == Mqtt.Brokers[0];
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using (var mq = await Mqtt.ConnectTo(broker, ct))
                    {
                        // 봉투는 이 줄에서 바로 열어 봄 (열쇠가 다른 글이 쏟아져도 일이 쌓이지 않음). 열린 것만 몇 개까지 함께 처리
                        mq.Message += (tp, msg) =>
                        {
                            if (tp != topic || msg.Length > 16384) return;
                            var text = Code.Open(key, msg); if (text == null || !_work.Wait(0)) return;
                            Task.Run(async () => { try { await OnOffer(mq, key, topic, text, ct); } catch (Exception ex) { Log("P2P 요청: " + ex.Message); } finally { _work.Release(); } });
                        };
                        await mq.Subscribe(topic, ct);
                        lock (_mqs) _mqs[broker] = mq;
                        Broker = string.Join(" · ", Live.Select(m => new Uri(m.Broker).Host));
                        State = T("기다리는 중"); Fire();
                        Log("P2P: 중계 " + mq.Broker + " · NAT " + Nat);
                        await Publish(mq, key, topic, ct);
                        long last = Environment.TickCount;
                        while (!ct.IsCancellationRequested && !mq.Closed)
                        {
                            await Task.Delay(1000, ct);
                            if (Environment.TickCount - last > 300000) { last = Environment.TickCount; if (first) await Task.Run(() => ProbeNat()); await Publish(mq, key, topic, ct); }
                        }
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { if (Live.Count == 0) { State = T("중계에 연결하지 못함: ") + ex.Message; Fire(); } Log("P2P 중계 " + new Uri(broker).Host + ": " + ex.Message); }
                lock (_mqs) _mqs.Remove(broker);
                try { await Task.Delay(5000, ct); } catch { break; }
            }
            lock (_mqs) _mqs.Remove(broker);
        }

        /// <summary>NAT 종류 · 바깥 IP (STUN 두 곳)</summary>
        static void ProbeNat()
        {
            try
            {
                using (var t = new Tunnel("probe", p => false, p => false))
                {
                    t.Gather(1500);
                    Nat = t.NatKind;
                    PublicIp = t.StunMapped.Where(m => m.AddressFamily == AddressFamily.InterNetwork).Select(m => m.Address.ToString()).FirstOrDefault() ?? "";
                }
            }
            catch (Exception ex) { Nat = "unknown"; Log("P2P NAT 확인 실패: " + ex.Message); }
        }

        public static string TailscaleIp()
        {
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    foreach (var u in ni.GetIPProperties().UnicastAddresses)
                    {
                        var b = u.Address.GetAddressBytes();
                        if (u.Address.AddressFamily == AddressFamily.InterNetwork && b[0] == 100 && (b[1] & 0xC0) == 64) return u.Address.ToString();
                    }
                }
            }
            catch { }
            return "";
        }
        static bool IsPublic(string ip)
        {
            if (!IPAddress.TryParse(ip, out var a) || a.AddressFamily != AddressFamily.InterNetwork) return false;
            var b = a.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 127 || b[0] == 0 || (b[0] == 172 && (b[1] & 0xF0) == 16) || (b[0] == 192 && b[1] == 168) || (b[0] == 100 && (b[1] & 0xC0) == 64) || (b[0] == 169 && b[1] == 254) || b[0] >= 224);
        }

        /// <summary>UPnP 경로 판단: 켜져 있고 공유기 바깥 IP 가 공인 IP 일 때만 쓸 수 있음 (CGNAT · 이중 NAT 이면 안 됨)</summary>
        public static string UpnpNote()
        {
            if (Upnp.On != true) return T("UPnP 꺼짐");
            var st = Upnp.Last; if (st == null) return T("공유기 확인 전");
            if (!st.Supported) return T("공유기가 UPnP 에 답하지 않음");
            if (st.ExternalIp.Length > 0 && !IsPublic(st.ExternalIp)) return I18n.F("공유기 바깥 IP {0} 가 사설 주소 (CGNAT · 이중 NAT) → 밖에서 직접 연결 불가", st.ExternalIp);
            if (st.Ports.Count == 0) return T("열린 Host 포트 없음");
            return I18n.F("바깥 {0} 로 직접 연결 가능", st.ExternalIp);
        }

        /// <summary>이 PC 알림: 중계에 남겨 두고 (보관하지 않는 중계도 있음), 'who' 로 물으면 바로 답함</summary>
        static async Task Publish(Mqtt mq, byte[] key, string topic, CancellationToken ct, string replyId = null)
        {
            try
            {
                if (replyId == null && Upnp.On == true && (Upnp.Last == null || (DateTime.Now - Upnp.Last.At).TotalMinutes > 4)) { Upnp.Refresh(); await Task.Delay(4000, ct); }
                var st = Upnp.Last;
                string ext = Upnp.On == true && st != null && st.Supported && st.Ports.Count > 0 && IsPublic(st.ExternalIp) ? st.ExternalIp : "";
                var lan = Tunnel.LocalAddresses().Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IsPublic(a.ToString()) && !a.ToString().StartsWith("100.")).Select(a => (object)a.ToString()).ToList();
                var o = MiniJson.O("t", "pc", "name", HostName(), "uuid", HostUuid(), "v", Kit.Version, "port", BasePort, "lan", lan, "ts", TailscaleIp(),
                    "ext", ext, "upnp", Upnp.On == true, "cgnat", st != null && st.ExternalIp.Length > 0 && !IsPublic(st.ExternalIp), "nat", Nat, "pub", PublicIp, "at", Unix());
                await mq.Publish(topic + "/" + (replyId ?? "pc"), Code.Seal(key, MiniJson.Write(o)), ct, replyId == null);
            }
            catch (Exception ex) { Log("P2P 알림 실패: " + ex.Message); }
        }
        /// <summary>끌 때 중계에 남겨 둔 '내 PC 찾기' 지우기</summary>
        static void ClearPresence()
        {
            try
            {
                var secret = Code.Parse(CodeText); if (secret == null) return;
                var topic = Code.Topic(secret) + "/pc";
                var live = Live;
                if (live.Count > 0) { Task.WaitAll(live.Select(m => m.Publish(topic, "", CancellationToken.None, true)).ToArray(), 3000); return; }
                using (var cts = new CancellationTokenSource(8000))
                    Task.WaitAll(Mqtt.Brokers.Select(b => Task.Run(async () => { try { using (var mq = await Mqtt.ConnectTo(b, cts.Token)) await mq.Publish(topic, "", cts.Token, true); } catch { } })).ToArray(), 8000);
            }
            catch { }
        }
        static long Unix() => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

        static readonly SemaphoreSlim _work = new SemaphoreSlim(6, 6);
        static string Clean(string s) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > 60 ? s.Substring(0, 60) : s; }

        static async Task OnOffer(Mqtt mq, byte[] key, string topic, string text, CancellationToken ct)
        {
            object o; try { o = MiniJson.Parse(text); } catch { return; }
            var kind = MiniJson.Str(o, "t"); if (kind != "offer" && kind != "who") return;
            var id = MiniJson.Str(o, "id"); if (string.IsNullOrEmpty(id) || id.Length > 40 || !Regex.IsMatch(id, "^[A-Za-z0-9_-]+$")) return;
            long at = (long)MiniJson.Num(o, 0, "at");
            if (Math.Abs(Unix() - at) > 120) return;   // 오래된 요청 (다시 보내기 공격) 무시
            lock (_seen)
            {
                foreach (var k in _seen.Where(x => (DateTime.Now - x.Value).TotalMinutes > 5).Select(x => x.Key).ToList()) _seen.Remove(k);
                if (kind == "who" ? _seen.ContainsKey(id + mq.Broker) : _seen.ContainsKey(id)) return;
                if (kind == "who") _seen[id + mq.Broker] = DateTime.Now;
                _seen[id] = DateTime.Now;
            }
            if (kind == "who") { await Publish(mq, key, topic, ct, id); return; }
            byte[] offerNonce; try { offerNonce = Code.UnB64(MiniJson.Str(o, "n") ?? ""); } catch { return; }
            if (offerNonce.Length != 16) return;
            var cands = (MiniJson.Arr(MiniJson.Get(o, "c")) ?? new List<object>()).OfType<string>().Where(x => x.Length <= 64).Take(16).ToList();
            var who = Clean(MiniJson.Str(o, "name"));
            Log("P2P: 연결 요청 " + id + " (" + who + ") 후보 " + string.Join(" ", cands));
            int bp = BasePort;
            var tcp = new HashSet<int> { bp - 5, bp, bp + 21 };
            var udp = new HashSet<int> { bp + 9, bp + 10, bp + 11 };
            var t = new Tunnel(id, tcp.Contains, udp.Contains) { PeerName = who };
            try
            {
                var mine = t.Gather(1200);
                var answerNonce = Code.Rand(16);
                var reply = MiniJson.O("t", "answer", "n", Code.B64(answerNonce), "c", mine.Cast<object>().ToList(), "port", bp, "name", HostName(), "uuid", HostUuid(), "nat", t.NatKind, "v", Kit.Version, "at", Unix());
                lock (_tunnels)
                {
                    _tunnels.RemoveAll(x => x.Dead);
                    while (_tunnels.Count >= 4) { var old = _tunnels.FirstOrDefault(x => x.Path == null) ?? _tunnels[0]; _tunnels.Remove(old); old.Dispose(); }   // 길을 못 찾은 것부터
                    _tunnels.Add(t);
                }
                t.Closed += x => { Log("P2P " + x.Id + ": 닫힘 (받음 " + Kit.Size(x.BytesIn) + " · 보냄 " + Kit.Size(x.BytesOut) + ")"); Fire(); };
                t.Start(Code.SessionKey(key, offerNonce, answerNonce), cands);
                // 요청이 두 중계로 왔어도 처리는 한 번 (_seen) → 답은 모든 중계로
                foreach (var m in Live.Concat(new[] { mq }).Distinct().ToList()) try { await m.Publish(topic + "/" + id, Code.Seal(key, MiniJson.Write(reply)), ct); } catch { }
                Log("P2P: 답 보냄 " + id + " 후보 " + string.Join(" ", mine));
                Fire();
            }
            catch (Exception ex) { Log("P2P 답 실패: " + ex.Message); t.Dispose(); }
        }

        /// <summary>터널 길의 종류 (같은 망 · IPv6 · 인터넷)</summary>
        public static string PathKind(IPEndPoint p)
        {
            if (p == null) return T("길 찾는 중");
            if (p.AddressFamily == AddressFamily.InterNetworkV6) return "IPv6";
            return IsPublic(p.Address.ToString()) ? T("인터넷 (P2P)") : T("같은 망");
        }
        public static string Describe(Tunnel t) =>
            (t.PeerName.Length > 0 ? t.PeerName : t.Id) + " · " + PathKind(t.Path) + (t.Srtt >= 0 ? " · " + Math.Round(t.Srtt) + " ms" : "") + " · ↓" + Kit.Size(t.BytesIn) + " ↑" + Kit.Size(t.BytesOut) + (t.FastResends + t.TimeoutResends > 0 ? " · " + I18n.F("다시 보냄 {0}", t.FastResends + t.TimeoutResends) : "");

        // ── 명령줄: PlayNowStream p2p [on|off|code|new|run|status] ──
        public static int Cli(List<string> a)
        {
            var sub = a.Count > 0 ? a[0].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "on": Set(true); NowKit.Cli.Out(T("P2P 켬") + " · " + CodeText); return 0;
                case "off": Set(false); NowKit.Cli.Out(T("P2P 끔")); return 0;
                case "code": NowKit.Cli.Out(CodeText.Length > 0 ? CodeText + "\n" + Link : T("코드 없음 (먼저 켜기)")); return 0;
                case "new": NewCode(); NowKit.Cli.Out(CodeText); return 0;
                case "run":
                {
                    // 창 없이 터널만 (시험 · 서비스용). Ctrl+C 로 끝
                    if (!On) { NowKit.Cli.Err(T("P2P 가 꺼져 있습니다 (CouchOnStream p2p on)")); return 1; }
                    Start();
                    var quit = new ManualResetEvent(false);
                    Console.CancelKeyPress += (s, e) => { e.Cancel = true; quit.Set(); };
                    string last = "";
                    while (!quit.WaitOne(2000))
                    {
                        var line = StatusText() + (Tunnels.Count > 0 ? " | " + string.Join(" | ", Tunnels.Select(Describe)) : "");
                        if (line != last) { NowKit.Cli.Out(DateTime.Now.ToString("HH:mm:ss ") + line); last = line; }
                    }
                    Stop(); return 0;
                }
                default:
                    NowKit.Cli.Out(T("P2P") + ": " + (On ? T("켜짐") : T("꺼짐")) + (CodeText.Length > 0 ? " · " + CodeText : ""));
                    NowKit.Cli.Out("CouchOnStream p2p on | off | code | new | run");
                    return 0;
            }
        }
    }
}
