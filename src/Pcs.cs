// 접속할 PC 목록 (pcs.json) · 켜져 있는지 확인 · 짝짓기 · 켜기(Wake-on-LAN)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    public sealed class PcApp { public int Id; public string Name = ""; public bool Hdr = true; }
    public enum PcState { Unknown, Online, Offline, Outside }   // Outside: 직접은 안 닿지만 연결 코드로 이어 볼 수 있음

    public sealed class Pc
    {
        public string Uuid = "", Name = "", Address = "", Mac = "", Cert = "", Code = "", Kind = "", LastApp = "", Preset = "";   // Preset: 이 PC 에만 쓰는 빠른 설정 ("" = 공통 설정)
        public int Port = 47989, HttpsPort, Scale = 100;
        public bool VirtualDisplay;
        public List<PcApp> Apps = new List<PcApp>();
        // 지금 상태
        public PcState State; public bool Paired; public int Game; public bool CanVirtualDisplay; public string Problem = "";
        public string Active = ""; public int ActivePort;
        public string PresenceTs = ""; public DateTime PresenceAt;
        public bool Known => Cert.Length > 0;
        public string RunningApp => Game == 0 ? "" : Apps.FirstOrDefault(a => a.Id == Game)?.Name ?? "";
        public bool ViaTunnel => Active.StartsWith("127.80.1.");
    }

    public static class Pcs
    {
        static string FilePath => Path.Combine(Kit.DataDir, "pcs.json");
        static readonly object Gate = new object();
        static List<Pc> _all;
        public static List<Pc> All { get { lock (Gate) { if (_all == null) _all = Load(); return _all.ToList(); } } }
        public static event Action Changed;
        public static void Fire() => Hub.Post(() => Changed?.Invoke());

        static List<Pc> Load()
        {
            var l = new List<Pc>();
            try
            {
                if (!File.Exists(FilePath)) return l;
                foreach (var o in MiniJson.Arr(MiniJson.Get(MiniJson.Parse(File.ReadAllText(FilePath)), "pcs")) ?? new List<object>())
                {
                    string S(string k) => MiniJson.Str(o, k) ?? "";
                    var p = new Pc { Uuid = S("uuid"), Name = S("name"), Address = S("address"), Mac = S("mac"), Cert = S("cert"), Code = S("code"), Kind = S("kind"), LastApp = S("lastApp"), Preset = S("preset"), Port = (int)MiniJson.Num(o, 47989, "port"), HttpsPort = (int)MiniJson.Num(o, 0, "httpsPort"), Scale = (int)MiniJson.Num(o, 100, "scale"), VirtualDisplay = MiniJson.Bool(o, false, "vdisplay") };
                    foreach (var a in MiniJson.Arr(MiniJson.Get(o, "apps")) ?? new List<object>()) p.Apps.Add(new PcApp { Id = (int)MiniJson.Num(a, 0, "id"), Name = MiniJson.Str(a, "name") ?? "", Hdr = MiniJson.Bool(a, true, "hdr") });
                    p.Paired = p.Known;
                    l.Add(p);
                }
            }
            catch (Exception ex) { Kit.Log("pcs.json: " + ex.Message); try { File.Copy(FilePath, FilePath + ".bad", true); } catch { } }
            return l;
        }
        public static void Save()
        {
            lock (Gate)
            {
                var o = MiniJson.O("v", 1.0, "pcs", All.Select(p => (object)MiniJson.O("uuid", p.Uuid, "name", p.Name, "address", p.Address, "port", (double)p.Port, "httpsPort", (double)p.HttpsPort, "mac", p.Mac, "cert", p.Cert, "code", p.Code, "kind", p.Kind,
                    "lastApp", p.LastApp, "preset", p.Preset, "vdisplay", p.VirtualDisplay, "scale", (double)p.Scale, "apps", p.Apps.Select(a => (object)MiniJson.O("id", (double)a.Id, "name", a.Name, "hdr", a.Hdr)).ToList())).ToList());
                try { File.WriteAllText(FilePath + ".tmp", MiniJson.Write(o), new UTF8Encoding(false)); if (File.Exists(FilePath)) File.Replace(FilePath + ".tmp", FilePath, null); else File.Move(FilePath + ".tmp", FilePath); }
                catch (Exception ex) { Kit.Log("pcs.json 저장 실패: " + ex.Message); }
            }
        }
        public static Pc Add(Pc p)
        {
            lock (Gate)
            {
                _ = All;
                var old = _all.FirstOrDefault(x => p.Uuid.Length > 0 && x.Uuid == p.Uuid);
                if (old != null) { if (p.Address.Length > 0) { old.Address = p.Address; old.Port = p.Port; } if (p.Code.Length > 0) old.Code = p.Code; if (old.Name.Length == 0) old.Name = p.Name; p = old; }
                else _all.Add(p);
            }
            Save(); Fire(); return p;
        }
        public static void Remove(Pc p)
        {
            lock (Gate) { _ = All; _all.Remove(p); }
            if (p.Code.Length > 0) P2p.P2pClient.Close(p.Code);
            try { var d = ArtDir(p); if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
            Save(); Fire();
        }
        public static Pc Find(string s) => All.FirstOrDefault(p => p.Uuid == s) ?? All.FirstOrDefault(p => string.Equals(p.Name, s, StringComparison.OrdinalIgnoreCase)) ?? All.FirstOrDefault(p => p.Address == s || p.Address + ":" + p.Port == s);

        /// <summary>"주소", "주소:포트", "[IPv6]:포트"</summary>
        public static bool ParseAddress(string s, out string host, out int port)
        {
            host = ""; port = 47989; s = (s ?? "").Trim(); if (s.Length == 0 || s.Length > 255) return false;
            if (IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 && !s.StartsWith("[")) { host = s; return true; }
            int c = s.LastIndexOf(':');
            if (c > 0 && !s.EndsWith("]")) { if (!int.TryParse(s.Substring(c + 1), out port) || port < 1024 || port > 65514) return false; s = s.Substring(0, c); }
            host = s.Trim('[', ']');
            return Uri.CheckHostName(host) != UriHostNameType.Unknown;
        }

        // ── 상태 확인 ──
        static void Apply(Pc p, Engine.Reply r, string addr, int port)
        {
            p.Active = addr; p.ActivePort = port; p.State = PcState.Online; p.Problem = "";
            if (p.Uuid.Length == 0) p.Uuid = r.S("uuid");
            if (p.Name.Length == 0) p.Name = r.S("name");
            p.Kind = r.S("host"); p.HttpsPort = r.N("httpsPort"); p.Game = r.N("game"); p.Paired = r.B("paired"); p.CanVirtualDisplay = r.B("virtualDisplay");
            var mac = r.S("mac"); if (mac.Length == 17 && mac != "00:00:00:00:00:00") p.Mac = mac;
        }
        static async Task<Engine.Reply> Info(Pc p, string addr, int port) => await Engine.Call("info", 6000, "address", addr, "port", (double)port, "httpsPort", 0.0, "cert", p.Cert);

        public static async Task Check(Pc p)
        {
            string before = Sig(p);
            var r = p.Address.Length > 0 ? await Info(p, p.Address, p.Port) : new Engine.Reply();
            if (r.Ok && p.Uuid.Length > 0 && r.S("uuid") != p.Uuid) r = new Engine.Reply { Error = "other pc" };   // 주소가 다른 PC 로 바뀜
            if (r.Ok) Apply(p, r, p.Address, p.Port);
            else if (p.Code.Length > 0)
            {
                var live = P2p.P2pClient.Live(p.Code);
                if (live != null && (r = await Info(p, live.Loop.ToString(), live.Port)).Ok) Apply(p, r, live.Loop.ToString(), live.Port);
                else
                {
                    if ((DateTime.Now - p.PresenceAt).TotalSeconds > 90)
                    {
                        p.PresenceAt = DateTime.Now; p.PresenceTs = "";
                        try
                        {
                            using (var cts = new CancellationTokenSource(9000))
                            {
                                var o = await P2p.P2pClient.Presence(p.Code, 4000, cts.Token);
                                if (o != null) { p.PresenceTs = Environment.GetEnvironmentVariable("PNS_TEST_TUNNEL") == null ? MiniJson.Str(o, "ts") ?? "" : ""; if (p.Uuid.Length == 0) p.Uuid = MiniJson.Str(o, "uuid") ?? ""; if (p.Name.Length == 0) p.Name = MiniJson.Str(o, "name") ?? ""; }
                            }
                        }
                        catch { }
                    }
                    if (p.PresenceTs.Length > 0 && (r = await Info(p, p.PresenceTs, p.Port)).Ok) Apply(p, r, p.PresenceTs, p.Port);
                    else { p.State = PcState.Outside; p.Active = ""; p.Game = 0; }
                }
            }
            else { p.State = PcState.Offline; p.Active = ""; p.Game = 0; }
            if (Sig(p) != before) { Save(); Fire(); }
        }
        static string Sig(Pc p) => string.Join("|", p.State, p.Paired, p.Game, p.Name, p.Uuid, p.Active, p.Mac, p.Kind, p.CanVirtualDisplay, p.HttpsPort);

        static int _busy;
        public static async Task CheckAll()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try { await Task.WhenAll(All.Select(Check)); } catch (Exception ex) { Kit.Log("확인: " + ex.Message); }
            finally { Interlocked.Exchange(ref _busy, 0); }
        }

        /// <summary>같은 망에서 찾아 목록에 넣음 (주소가 바뀐 PC 는 주소만 고침). 새로 찾은 수</summary>
        public static async Task<int> Discover()
        {
            var found = await Discovery.Find(); int added = 0;
            var results = await Task.WhenAll(found.Select(async f => (f, r: await Engine.Call("info", 6000, "address", f.Address, "port", (double)f.Port, "httpsPort", 0.0, "cert", ""))));
            foreach (var (f, r) in results)
            {
                if (!r.Ok || r.S("uuid").Length == 0) continue;
                if (r.S("uuid") == OwnUuid()) continue;   // 이 PC 자신
                var old = All.FirstOrDefault(p => p.Uuid == r.S("uuid"));
                if (old == null) { if (Hidden(r.S("uuid"))) continue; added++; }
                else if (old.State == PcState.Online && !old.ViaTunnel && old.Address != f.Address) continue;   // 이미 되는 주소가 있으면 그대로
                var n = Add(new Pc { Uuid = r.S("uuid"), Name = r.S("name"), Address = f.Address, Port = f.Port });
                await Check(n);
            }
            return added;
        }
        static string OwnUuid() => Environment.GetEnvironmentVariable("PNS_TEST_SELF") == null && Remote.HostInfo().running ? P2p.P2pHost.HostUuid() : "";
        // 목록에서 지운 PC 는 같은 망에 있어도 저절로 다시 나타나지 않게 (직접 추가하면 다시 나옴)
        public static bool Hidden(string uuid) => Kit.Get("pcs.hidden", "").Split(',').Contains(uuid);
        public static void Hide(string uuid, bool on)
        {
            var l = Kit.Get("pcs.hidden", "").Split(',').Where(x => x.Length > 0 && x != uuid).ToList(); if (on && uuid.Length > 0) l.Add(uuid);
            Kit.Set("pcs.hidden", string.Join(",", l));
        }

        // ── 짝짓기 · 앱 ──
        public static string NewPin() { var b = new byte[4]; using (var g = System.Security.Cryptography.RandomNumberGenerator.Create()) g.GetBytes(b); return (BitConverter.ToUInt32(b, 0) % 10000).ToString("0000"); }
        public static async Task<string> Pair(Pc p, string pin)
        {
            var r = await Engine.Call("pair", 180000, "address", p.Active, "port", (double)p.ActivePort, "pin", pin);
            if (r.Ok) { p.Cert = r.S("cert"); Apply(p, r, p.Active, p.ActivePort); Save(); await LoadApps(p); Fire(); return null; }
            return r.Code == 1001 ? I18n.T("PIN 이 맞지 않습니다. 다시 해 보세요.") : r.Code == 1002 ? I18n.T("그 PC 가 다른 기기와 연결하는 중입니다. 잠시 뒤 다시 해 보세요.") : r.Code == 1003 ? I18n.T("연결하지 못했습니다. PIN 을 확인하고 다시 해 보세요.") : r.Error;
        }
        public static async Task<string> LoadApps(Pc p)
        {
            var r = await Engine.Call("apps", 15000, "address", p.Active, "port", (double)p.ActivePort, "httpsPort", (double)p.HttpsPort, "cert", p.Cert);
            if (!r.Ok) return r.Error;
            p.Apps = (MiniJson.Arr(MiniJson.Get(r.Json, "apps")) ?? new List<object>()).Select(a => new PcApp { Id = (int)MiniJson.Num(a, 0, "id"), Name = Clean(MiniJson.Str(a, "name")), Hdr = MiniJson.Bool(a, true, "hdr") }).Where(a => a.Id != 0 && a.Id != 114514 && a.Name != "Terminate").ToList();   // 끝내기는 PC 메뉴에 있음
            Save(); return null;
        }
        /// <summary>Apollo · PlayNow Host 는 순서를 맞추려고 이름 앞에 안 보이는 글자를 붙임</summary>
        static string Clean(string s) => new string((s ?? "").Where(c => !(c >= 0x200B && c <= 0x200F) && !(c >= 0x2060 && c <= 0x2064) && c != 0xFEFF).ToArray()).Trim();
        public static string ArtDir(Pc p) => Path.Combine(Kit.DataDir, "art", string.Concat((p.Uuid.Length > 0 ? p.Uuid : "x").Where(c => char.IsLetterOrDigit(c) || c == '-')));
        public static async Task<string> Art(Pc p, PcApp a)
        {
            var f = Path.Combine(ArtDir(p), a.Id + ".png"); if (File.Exists(f)) return f;
            if (p.State != PcState.Online || !p.Paired) return null;
            Directory.CreateDirectory(ArtDir(p));
            var r = await Engine.Call("art", 15000, "address", p.Active, "port", (double)p.ActivePort, "httpsPort", (double)p.HttpsPort, "cert", p.Cert, "app", (double)a.Id, "path", f);
            return r.Ok ? f : null;
        }
        public static async Task<string> Quit(Pc p)
        {
            var r = await Engine.Call("quit", 35000, "address", p.Active, "port", (double)p.ActivePort, "httpsPort", (double)p.HttpsPort, "cert", p.Cert);
            if (r.Ok) { p.Game = 0; Fire(); return null; }
            return r.Error;
        }
        /// <summary>바탕 화면 앱 (이름은 서버마다 다름)</summary>
        public static PcApp DesktopApp(Pc p) => p.Apps.FirstOrDefault(a => a.Name.Equals("Desktop", StringComparison.OrdinalIgnoreCase) || a.Name == "바탕 화면" || a.Name == "데스크톱") ?? p.Apps.FirstOrDefault(a => a.Name.IndexOf("desktop", StringComparison.OrdinalIgnoreCase) >= 0) ?? p.Apps.FirstOrDefault();

        /// <summary>꺼져 있는 PC 깨우기 (Wake-on-LAN): 같은 망 전체 + 마지막 주소로</summary>
        public static bool Wake(Pc p)
        {
            var m = p.Mac.Split(':'); if (m.Length != 6) return false;
            byte[] mac; try { mac = m.Select(x => Convert.ToByte(x, 16)).ToArray(); } catch { return false; }
            var pkt = Enumerable.Repeat((byte)255, 6).Concat(Enumerable.Repeat(mac, 16).SelectMany(x => x)).ToArray();
            int sent = 0;
            var to = new List<IPAddress> { IPAddress.Broadcast }; if (IPAddress.TryParse(p.Address, out var last) && last.AddressFamily == AddressFamily.InterNetwork) to.Add(last);
            foreach (var ip in Discovery.Addresses().Concat(new[] { IPAddress.Any }))
                try
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true })
                    { s.Bind(new IPEndPoint(ip, 0)); foreach (var t in to) foreach (var port in new[] { 9, 47009 }) try { s.SendTo(pkt, new IPEndPoint(t, port)); sent++; } catch { } }
                }
                catch { }
            return sent > 0;
        }
    }
}
