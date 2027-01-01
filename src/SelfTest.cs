// PlayNowStream selftest: 창 · 네트워크 없이 확인할 수 있는 것
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    static class SelfTest
    {
        static int _ok, _bad;
        static void Is(string name, bool ok) { if (ok) _ok++; else { _bad++; Console.WriteLine("FAIL " + name); } }

        /// <summary>selftest net: 중계 서버마다 바로 전달 · 보관(retain) 이 되는지</summary>
        public static int Net()
        {
            foreach (var b in P2p.Mqtt.Brokers)
            {
                var topic = "namu/pn/test-" + Guid.NewGuid().ToString("N"); var ct = CancellationToken.None; string live = null, kept = null; var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    using (var a = P2p.Mqtt.ConnectTo(b, ct).Result) using (var c = P2p.Mqtt.ConnectTo(b, ct).Result)
                    {
                        c.Message += (t, m) => { if (m.Length > 0) live = m; }; c.Subscribe(topic, ct).Wait(); Thread.Sleep(600);
                        a.Publish(topic, "x1", ct, true).Wait(); Thread.Sleep(1200);
                        using (var d = P2p.Mqtt.ConnectTo(b, ct).Result) { d.Message += (t, m) => { if (m.Length > 0) kept = m; }; d.Subscribe(topic, ct).Wait(); Thread.Sleep(1500); }
                        a.Publish(topic, "", ct, true).Wait(); Thread.Sleep(200);
                    }
                    Console.WriteLine(b + "  live=" + (live == "x1") + " retained=" + (kept == "x1") + "  " + sw.ElapsedMilliseconds + " ms");
                }
                catch (Exception ex) { Console.WriteLine(b + "  " + ex.GetBaseException().Message); }
            }
            return 0;
        }

        public static int Run()
        {
            Is("addr", Pcs.ParseAddress("192.168.0.5", out var h, out int p) && h == "192.168.0.5" && p == 47989);
            Is("addr:port", Pcs.ParseAddress("pc.local:48989", out h, out p) && h == "pc.local" && p == 48989);
            Is("[v6]:port", Pcs.ParseAddress("[2001:db8::1]:47989", out h, out p) && h == "2001:db8::1" && p == 47989);
            Is("v6", Pcs.ParseAddress("2001:db8::1", out h, out p) && h == "2001:db8::1");
            foreach (var bad in new[] { "", "a b", "x:99999", "x:1", ":47989", "http://x/" }) Is("bad addr " + bad, !Pcs.ParseAddress(bad, out _, out _));
            Is("bitrate 720p60", StreamOptions.AutoKbps(1280, 720, 60) == 10000);
            Is("bitrate 1080p60", StreamOptions.AutoKbps(1920, 1080, 60) == 20000);
            Is("bitrate 4K60", StreamOptions.AutoKbps(3840, 2160, 60) == 80000);
            Is("bitrate grows", StreamOptions.AutoKbps(1920, 1080, 144) > 20000 && StreamOptions.AutoKbps(1920, 1080, 144) < 48000 && StreamOptions.AutoKbps(5120, 2880, 60) > 80000);
            Is("pin", Enumerable.Range(0, 50).All(_ => Pcs.NewPin().Length == 4));
            var args = StreamOptions.Args(true); Is("args tunnel", args.Contains("--packet-size 1024") && args.Contains("--resolution ") && !StreamOptions.Args(false).Contains("packet-size"));

            // mDNS 응답 (이름 압축 포함)
            var b = new List<byte> { 0, 0, 0x84, 0, 0, 0, 0, 1, 0, 0, 0, 2 };
            void N(string s) { foreach (var x in s.Split('.')) { b.Add((byte)Encoding.UTF8.GetByteCount(x)); b.AddRange(Encoding.UTF8.GetBytes(x)); } }
            void S(int v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
            int svc = b.Count; N("_nvstream._tcp.local"); b.Add(0); S(12); S(1); S(0); S(120); S(10); int inst = b.Count; b.Add(7); b.AddRange(Encoding.UTF8.GetBytes("거실A")); S(0xC000 | svc);
            S(0xC000 | inst); S(33); S(1); S(0); S(120); S(6 + 11); S(0); S(0); S(57989); int host = b.Count; b.Add(2); b.AddRange(Encoding.ASCII.GetBytes("pc")); b.Add(5); b.AddRange(Encoding.ASCII.GetBytes("local")); b.Add(0); b.Add(0);
            var raw = b.ToArray(); raw[raw.Length - 1] = 0;
            S(0); // 자리 채움
            var f = Discovery.Parse(raw, raw.Length, IPAddress.Parse("192.168.0.9"));
            Is("mdns", f.Count == 1 && f[0].Name == "거실A" && f[0].Port == 57989 && f[0].Address == "192.168.0.9");
            Is("mdns junk", Discovery.Parse(Enumerable.Repeat((byte)0xC0, 300).ToArray(), 300, IPAddress.Loopback).Count == 0);

            if (Kit.Portable) NewTests.Run(Is);   // 설정을 잠깐 바꿔 보므로 설치본에서는 건너뜀
            Tunnel();
            Console.WriteLine($"{_ok} OK, {_bad} FAIL");
            return _bad == 0 ? 0 : 1;
        }

        /// <summary>P2P 터널 양쪽을 이 PC 안에서: TCP 왕복 8 MB × 4 · UDP 왕복 · 막은 포트</summary>
        static void Tunnel()
        {
            var key = P2p.Code.Rand(32); int bp = 41989; var loop = IPAddress.Parse("127.80.1.251");
            var ports = new HashSet<int> { bp - 5, bp, bp + 21 }; var udp = new HashSet<int> { bp + 9, bp + 10, bp + 11 };
            var listeners = ports.Select(x => { var l = new TcpListener(IPAddress.Loopback, x); l.Start(); new Thread(() => { try { while (true) { var c = l.AcceptTcpClient(); new Thread(() => { try { using (c) { var s = c.GetStream(); var q = new byte[65536]; int n; while ((n = s.Read(q, 0, q.Length)) > 0) s.Write(q, 0, n); } } catch { } }) { IsBackground = true }.Start(); } } catch { } }) { IsBackground = true }.Start(); return l; }).ToList();
            var echo = new UdpClient(new IPEndPoint(IPAddress.Loopback, bp + 9)); new Thread(() => { try { while (true) { IPEndPoint r = null; var d = echo.Receive(ref r); echo.Send(d, d.Length, r); } } catch { } }) { IsBackground = true }.Start();
            using (var host = new P2p.Tunnel("h", ports.Contains, udp.Contains)) using (var cl = new P2p.Tunnel("c"))
            {
                host.Start(key, new[] { "127.0.0.1:" + cl.LocalPort }); cl.Start(key, new[] { "127.0.0.1:" + host.LocalPort });
                for (int i = 0; i < 200 && (cl.Path == null || host.Path == null); i++) Thread.Sleep(20);
                Is("tunnel path", cl.Path != null && host.Path != null);
                cl.OpenLocal(loop, bp);
                int good = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
                var th = Enumerable.Range(0, 4).Select(i => new Thread(() =>
                {
                    try
                    {
                        var data = new byte[8 << 20]; new Random(i).NextBytes(data); var back = new byte[data.Length];
                        using (var c = new TcpClient()) { c.Connect(loop, i % 2 == 0 ? bp : bp + 21); var s = c.GetStream(); var w = new Thread(() => { s.Write(data, 0, data.Length); c.Client.Shutdown(SocketShutdown.Send); }); w.Start(); int o = 0, n; while (o < back.Length && (n = s.Read(back, o, back.Length - o)) > 0) o += n; if (o == data.Length && data.SequenceEqual(back) && s.Read(back, 0, 1) == 0) Interlocked.Increment(ref good); }
                    }
                    catch (Exception ex) { Console.WriteLine(ex.Message); }
                })).ToList();
                th.ForEach(t => t.Start()); th.ForEach(t => t.Join(40000));
                Is("tunnel tcp " + good, good == 4); Console.WriteLine("tunnel tcp: " + Math.Round(64.0 / sw.Elapsed.TotalSeconds) + " MB/s");
                using (var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                {
                    u.Client.ReceiveTimeout = 800; int got = 0;
                    for (int i = 0; i < 200; i++) { var d = new byte[1100]; d[0] = (byte)i; u.Send(d, d.Length, new IPEndPoint(loop, bp + 9)); try { IPEndPoint r = null; var x = u.Receive(ref r); if (x.Length == 1100 && x[0] == (byte)i && r.Port == bp + 9) got++; } catch { } }
                    Is("tunnel udp " + got, got >= 198);
                }
                bool refused = false; try { using (var c = new TcpClient()) c.Connect(loop, bp + 1); } catch { refused = true; } Is("tunnel other port closed", refused);
            }
            listeners.ForEach(l => l.Stop()); echo.Close();
        }
    }
}
