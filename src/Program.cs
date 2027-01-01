using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    static class Program
    {
        public static bool StartHidden;
        static readonly string PipeName = "NAMU.LABS.PlayNowStream." + System.Diagnostics.Process.GetCurrentProcess().SessionId;

        [STAThread]
        static int Main(string[] args)
        {
            Kit.Meta = new AppMeta
            {
                Name = "CouchOnStream", OldNames = new[] { "PlayNowStream" }, Title = "CouchOn Stream", License = "GPL-3.0", Repo = "kgy9948/CouchOnStream", Brand = Color.FromArgb(0xB6, 0x27, 0x79), BrandDark = Color.FromArgb(0xE0, 0x6D, 0xAF),
                DescKo = "게임 스트리밍만 하는 CouchOn — 이 PC 를 다른 기기로 보내고, 다른 PC 의 게임을 여기서 플레이", DescEn = "CouchOn for game streaming only: stream this PC to other devices, or play another PC's games here",
                UpdateKo = "다른 PC 에 접속해 플레이 중이라면 끝낸 뒤 업데이트하세요. 이 PC 를 보고 있는 기기의 연결은 끊기지 않습니다 (밖에서 연결 중이면 잠깐 끊김).",
                UpdateEn = "If you are playing on another PC, finish first. Devices streaming from this PC stay connected (connections from outside drop for a moment).",
                NeedsAdmin = false, ExtraThemes = false, Cli = true, TrayArg = "--tray",
            };
            if (Updater.HandleApplyUpdate(args)) return 0;
            // 옛 이름(PlayNowStream.exe)으로 불렸으면 새 exe 로 (이미 설치된 Host 가 부름)
            if (Renamed.Handover(args, Kit.Meta.Name, Kit.Meta.OldNames, out int rc0, args.Length > 0 && args[0] != "--tray")) return rc0;
            args = WebLock.TakeSeed(args);
            if (args.Length >= 2 && args[0] == "--shot") { DevShot.Run(args, () => { MainForm.Demo(); return new MainForm(); }); return 0; }
            if (args.Length >= 1 && args[0] == "--install-host") return HostSetup.RunElevated(args.Skip(1).FirstOrDefault());
            if (args.Length >= 1 && args[0] == "--uninstall-host") return HostSetup.UninstallElevated();
            if (args.Length >= 1 && args[0] == "--update-host") return HostUpdate.RunElevated(args.Contains("--force"));
            if (args.Length >= 1 && args[0] == "--host-web-reset") return WebLock.ResetElevated();
            if (args.Length >= 2 && args[0] == "--host-upnp") return Upnp.Elevated(args[1] == "on");
            if (args.Contains("--home")) return 0;   // PlayNow 콘솔 홈은 이 앱에 없음
            if (args.Length > 0 && !args[0].StartsWith("--")) return CliMain(args);
            if (args.Length > 0 && (args[0] == "--help" || args[0] == "/?")) return CliMain(new[] { "help" });
            StartHidden = args.Contains("--tray");
            if (!First()) { if (!StartHidden) Send("show"); return 0; }
            OldExe.KeepLater();
            new Thread(PipeLoop) { IsBackground = true, Name = "pipe" }.Start();
            Kit.RunGui(() => new MainForm());
            P2p.P2pClient.CloseAll(); P2p.P2pHost.Stop(); Engine.StopBridge();
            return 0;
        }

        static Mutex _single;
        static bool First() { _single = new Mutex(true, @"Local\NAMU.LABS.PlayNowStream", out bool first); return first; }
        static bool Send(string cmd)
        {
            try
            {
                using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                { c.Connect(1500); var b = Encoding.UTF8.GetBytes(cmd + "\n"); c.Write(b, 0, b.Length); c.Flush(); return true; }
            }
            catch { return false; }
        }
        static void PipeLoop()
        {
            while (true)
            {
                try
                {
                    using (var s = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None))
                    {
                        s.WaitForConnection();
                        using (var r = new StreamReader(s, Encoding.UTF8))
                            if ((r.ReadLine() ?? "").Trim() == "show") Hub.Post(MainForm.ShowMain);
                    }
                }
                catch (Exception ex) { Kit.Log("파이프 오류: " + ex.Message); Thread.Sleep(1000); }
            }
        }

        // ── 명령줄 ──
        static int CliMain(string[] argv)
        {
            Cli.Begin();
            var a = Cli.Parse(argv); if (a.Count == 0) { Help(); return 2; }
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            try
            {
                int rc = Run(cmd, a).GetAwaiter().GetResult();
                return rc;
            }
            catch (Exception ex) { Cli.Err(ex.GetBaseException().Message); return 1; }
            finally { P2p.P2pClient.CloseAll(); Engine.StopBridge(); }
        }

        static async Task<Pc> Need(List<string> a)
        {
            if (a.Count == 0) throw new Exception(I18n.T("PC 이름이나 주소를 주세요 (목록: CouchOnStream list)"));
            var p = Pcs.Find(a[0]) ?? throw new Exception(I18n.F("목록에 없는 PC 입니다: {0}", a[0])); a.RemoveAt(0);
            await Pcs.Check(p); return p;
        }

        static async Task<int> Run(string cmd, List<string> a)
        {
            switch (cmd)
            {
                case "list":
                {
                    if (Cli.Flag(a, "--find")) await Pcs.Discover();
                    await Pcs.CheckAll();
                    if (Cli.Json) { Cli.JsonOut(Pcs.All.Select(p => (object)MiniJson.O("name", p.Name, "uuid", p.Uuid, "address", p.Address, "port", (double)p.Port, "state", p.State.ToString().ToLowerInvariant(), "paired", p.Paired, "running", p.RunningApp)).ToList()); return 0; }
                    if (Pcs.All.Count == 0) { Cli.Out("저장한 PC 가 없습니다. CouchOnStream add <주소> 또는 list --find"); return 0; }
                    Cli.Table(new[] { I18n.T("이름"), I18n.T("주소"), I18n.T("상태"), I18n.T("연결") }, Pcs.All.Select(p => (IList<string>)new[] { p.Name, p.Address, PcText.State(p), I18n.T(p.Paired ? "연결됨" : "PIN 필요") }));
                    return 0;
                }
                case "add":
                {
                    if (a.Count == 0) { Cli.Err("CouchOnStream add <주소[:포트] | 연결 코드>"); return 2; }
                    var p = await PcText.FromInput(a[0]); Cli.Out(I18n.F("추가했습니다: {0}", p.Name)); return 0;
                }
                case "remove": { var p = Pcs.Find(a.FirstOrDefault() ?? "") ?? throw new Exception(I18n.T("목록에 없는 PC 입니다")); Pcs.Remove(p); return 0; }
                case "pair":
                {
                    var p = await Need(a); if (p.State == PcState.Outside) { var l = await P2p.P2pClient.Ensure(p.Code, Engine.DeviceName, CancellationToken.None); await Pcs.Check(p); }
                    if (p.State != PcState.Online) { Cli.Err("그 PC 에 연결할 수 없습니다"); return 1; }
                    if (p.Paired) { Cli.Out("이미 연결된 PC 입니다"); return 0; }
                    var pin = Cli.Opt(a, "--pin") ?? Pcs.NewPin(); Cli.Out(I18n.F("그 PC 에 이 PIN 을 넣으세요: {0}", pin));
                    var err = await Pcs.Pair(p, pin); if (err != null) { Cli.Err(err); return 1; }
                    Cli.Out("연결했습니다"); return 0;
                }
                case "apps":
                {
                    var p = await Need(a); var err = await Pcs.LoadApps(p); if (err != null) { Cli.Err(err); return 1; }
                    foreach (var x in p.Apps) Cli.Out((x.Id == p.Game ? "▶ " : "  ") + x.Name); return 0;
                }
                case "connect":
                {
                    var p = await Need(a);
                    if (p.State == PcState.Outside) { await P2p.P2pClient.Ensure(p.Code, Engine.DeviceName, CancellationToken.None); await Pcs.Check(p); }
                    if (p.State != PcState.Online) { Cli.Err("그 PC 에 연결할 수 없습니다"); return 1; }
                    if (!p.Paired) { Cli.Err("먼저 PIN 으로 연결하세요: CouchOnStream pair <PC>"); return 1; }
                    if (p.Apps.Count == 0) await Pcs.LoadApps(p);
                    var app = a.Count > 0 ? p.Apps.FirstOrDefault(x => x.Name.Equals(a[0], StringComparison.OrdinalIgnoreCase)) : Pcs.DesktopApp(p);
                    if (app == null) { Cli.Err("그 이름의 앱이 없습니다 (CouchOnStream apps <PC>)"); return 1; }
                    var s = Engine.Start(p, app, p.Active, p.ActivePort, p.ViaTunnel);
                    while (!s.P.HasExited) await Task.Delay(200);
                    await Task.Delay(200);
                    if (s.Error.Length > 0) { Cli.Err(s.Error); return 1; }
                    return 0;
                }
                case "quit": { var p = await Need(a); var err = await Pcs.Quit(p); if (err != null) { Cli.Err(err); return 1; } return 0; }
                case "wake": { var p = Pcs.Find(a.FirstOrDefault() ?? "") ?? throw new Exception(I18n.T("목록에 없는 PC 입니다")); if (!Pcs.Wake(p)) { Cli.Err("이 PC 의 MAC 주소를 아직 모릅니다. 켜져 있을 때 한 번 접속하면 기억합니다"); return 1; } Cli.Out("깨우는 신호를 보냈습니다"); return 0; }
                case "res": return Res(a);
                case "p2p": return P2p.P2pHost.Cli(a);
                case "host":
                {
                    var h = Remote.HostInfo();
                    if (Cli.Json) { Cli.JsonOut(MiniJson.O("installed", h.dir.Length > 0, "running", h.running, "state", h.state, "version", HostUpdate.Installed(), "shared", HostSetup.Shared)); return 0; }
                    Cli.Out(h.dir.Length == 0 ? I18n.T("이 PC 는 아직 공유하지 않습니다 (StreamOn 없음)") : "StreamOn " + HostUpdate.Installed() + " · " + (h.running ? I18n.T("켜짐") + " · " + h.state : I18n.T("꺼짐"))); return 0;
                }
                case "pin": { if (a.Count == 0) { Cli.Err("CouchOnStream pin <4자리>"); return 2; } var err = HostLink.SendPin(a[0], ""); if (err != null) { Cli.Err(err); return 1; } Cli.Out("기기를 연결했습니다"); return 0; }
                case "selftest": return a.Count > 0 && a[0] == "net" ? SelfTest.Net() : SelfTest.Run();
                case "update": return Updater.Command(a);
                case "version": Cli.Out("CouchOn Stream " + Kit.Version); return 0;
                case "help": case "-h": Help(); return 0;
                default: Cli.Err(I18n.F("알 수 없는 명령: {0}", cmd)); Help(); return 2;
            }
        }

        /// <summary>PlayNow Host 가 접속 때 부름: res 1280x800@60 → 원격 기기 화면에 맞춤, res restore → 원래대로. 스트리밍 시작을 막지 않게 늘 0</summary>
        static int Res(List<string> a)
        {
            if (a.Count == 0) { Cli.Out(Display.Current.ToString()); return 0; }
            if (a[0] == "restore") { Display.StreamMode = null; if (Display.Changed) Display.Restore(); return 0; }
            if (!Kit.GetBool("host.match", true) || !Display.Parse(a[0], out int w, out int h, out int hz)) return 0;
            var best = Display.Best(w, h, hz); if (best == null) return 0;
            Display.StreamMode = best.Value.W + "x" + best.Value.H + "@" + best.Value.Hz;
            if (best.Value.Equals(Display.Current)) return 0;
            var err = Display.Set(best.Value); if (err != null) Cli.Err(err); else Cli.Out(best.Value.ToString());
            return 0;
        }

        static void Help()
        {
            Cli.Out("CouchOn Stream " + Kit.Version + " — " + I18n.T(Kit.Meta.DescKo)); Cli.Out("");
            foreach (var (u, d) in new[] {
                ("list [--find] [--json]", "저장한 PC 와 상태 (--find: 같은 망에서 새로 찾기)"),
                ("add <주소[:포트] | 연결 코드>", "PC 추가 (밖에 있는 PC 는 연결 코드로)"),
                ("pair <PC> [--pin 1234]", "처음 한 번 PIN 으로 연결"),
                ("connect <PC> [앱 이름]", "접속 (앱을 안 쓰면 바탕 화면)"),
                ("apps <PC> · quit <PC> · wake <PC> · remove <PC>", "앱 목록 · 실행 중인 앱 끝내기 · 켜기(Wake-on-LAN) · 목록에서 지우기"),
                ("host [--json]", "이 PC 공유 상태"),
                ("pin <4자리>", "이 PC 에 연결하려는 기기의 PIN 넣기"),
                ("p2p on|off|code|new|run", "밖에서 연결 (연결 코드)"),
                ("res <W>x<H>@<Hz> | restore", "해상도 (StreamOn 이 접속 때 씀)") })
            { Cli.Out("  CouchOnStream " + u); Cli.Out("      " + I18n.T(d)); }
        }
    }

    public static class PcText
    {
        public static string State(Pc p) => p.State == PcState.Online ? I18n.T(p.Paired ? "켜짐" : "켜짐 · PIN 연결 필요") : p.State == PcState.Offline ? I18n.T("꺼져 있거나 닿지 않음") : p.State == PcState.Outside ? I18n.T("밖에서 연결") : I18n.T("확인 중…");
        public static string Route(Pc p)
        {
            if (p.State != PcState.Online) return "";
            if (p.ViaTunnel) { var l = P2p.P2pClient.Live(p.Code); return l == null ? "P2P" : "P2P · " + P2p.P2pHost.PathKind(l.T.Path) + (l.T.Srtt >= 0 ? " · " + Math.Round(l.T.Srtt) + " ms" : ""); }
            if (p.Active.StartsWith("100.") && p.Active == p.PresenceTs) return "Tailscale";
            return p.Active;
        }
        /// <summary>주소나 연결 코드(링크)로 PC 추가</summary>
        public static async Task<Pc> FromInput(string s)
        {
            s = (s ?? "").Trim();
            var m = System.Text.RegularExpressions.Regex.Match(s, @"^playnow://p2p\?c=([A-Za-z0-9-]+)"); if (m.Success) s = m.Groups[1].Value;
            var code = P2p.Code.Normalize(s);
            if (code != null)
            {
                object o; using (var cts = new CancellationTokenSource(12000)) o = await P2p.P2pClient.Presence(code, 6000, cts.Token);
                if (o == null) throw new Exception(I18n.T("이 코드의 PC 를 찾지 못했습니다. 그 PC 에서 '밖에서 연결'이 켜져 있는지, 코드가 맞는지 확인하세요."));
                var lan = (MiniJson.Arr(MiniJson.Get(o, "lan")) ?? new List<object>()).OfType<string>().ToList();
                var p = new Pc { Uuid = MiniJson.Str(o, "uuid") ?? "", Name = MiniJson.Str(o, "name") ?? "PC", Port = (int)MiniJson.Num(o, 47989, "port"), Code = code };
                // 같은 망이면 그 주소로 바로
                foreach (var ip in lan.Take(4)) { var r = await Engine.Call("info", 3500, "address", ip, "port", (double)p.Port, "httpsPort", 0.0, "cert", ""); if (r.Ok && r.S("uuid") == p.Uuid) { p.Address = ip; break; } }
                Pcs.Hide(p.Uuid, false); p = Pcs.Add(p); await Pcs.Check(p); return p;
            }
            if (!Pcs.ParseAddress(s, out var host, out int port)) throw new Exception(I18n.T("주소나 연결 코드가 맞지 않습니다"));
            var i = await Engine.Call("info", 7000, "address", host, "port", (double)port, "httpsPort", 0.0, "cert", "");
            if (!i.Ok) throw new Exception(I18n.F("{0} 에서 CouchOn Stream · Sunshine · Apollo 를 찾지 못했습니다. 그 PC 가 켜져 있고 공유가 켜져 있는지 확인하세요.", s));
            Pcs.Hide(i.S("uuid"), false);
            var n = Pcs.Add(new Pc { Uuid = i.S("uuid"), Name = i.S("name"), Address = host, Port = port }); await Pcs.Check(n); return n;
        }
    }
}
