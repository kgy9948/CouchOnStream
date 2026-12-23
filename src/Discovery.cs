// 같은 망에서 스트리밍 PC 찾기 (mDNS _nvstream._tcp.local: PlayNow Host · Sunshine · Apollo · GeForce Experience)
// 임시 포트로 물어보면 상대가 그 포트로 바로 답함 (5353 을 쓰지 않아 Windows · 다른 프로그램과 부딪히지 않음)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PlayNowStream
{
    public static class Discovery
    {
        public sealed class Found { public string Name, Address; public int Port; }
        const string Service = "_nvstream._tcp.local";

        public static async Task<List<Found>> Find(int ms = 2500)
        {
            var socks = new List<Socket>(); var result = new Dictionary<string, Found>(); var gate = new object();
            foreach (var ip in Addresses())
            {
                try
                {
                    var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    try { s.IOControl(-1744830452, new byte[4], null); } catch { }
                    s.Bind(new IPEndPoint(ip, 0));
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ip.GetAddressBytes());
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                    socks.Add(s);
                }
                catch { }
            }
            bool stop = false;
            var threads = socks.Select(s => Task.Run(() =>
            {
                var buf = new byte[9000];
                while (!Volatile.Read(ref stop))
                {
                    try
                    {
                        if (!s.Poll(100000, SelectMode.SelectRead)) continue;
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n = s.ReceiveFrom(buf, ref from);
                        foreach (var f in Parse(buf, n, ((IPEndPoint)from).Address)) lock (gate) result[f.Address + ":" + f.Port] = f;
                    }
                    catch { if (Volatile.Read(ref stop)) break; }
                }
            })).ToArray();
            var q = Query();
            for (int t = 0; t < ms; t += 500)
            {
                if (t < 1600) foreach (var s in socks) try { s.SendTo(q, new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353)); } catch { }
                await Task.Delay(500);
            }
            Volatile.Write(ref stop, true);
            await Task.WhenAll(threads);
            foreach (var s in socks) s.Dispose();
            lock (gate) return result.Values.ToList();
        }

        public static IEnumerable<IPAddress> Addresses()
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || !ni.SupportsMulticast || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var u in ni.GetIPProperties().UnicastAddresses)
                    if (u.Address.AddressFamily == AddressFamily.InterNetwork && !u.Address.ToString().StartsWith("169.254.")) yield return u.Address;
            }
        }

        static byte[] Query()
        {
            var b = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (var p in Service.Split('.')) { b.Add((byte)p.Length); b.AddRange(Encoding.ASCII.GetBytes(p)); }
            b.Add(0); b.AddRange(new byte[] { 0, 12, 0x80, 1 });   // PTR, 바로 답해 달라(QU)
            return b.ToArray();
        }

        /// <summary>응답에서 SRV(포트 · 이름) + A(주소) 를 짝지음. A 가 없으면 보낸 곳의 주소</summary>
        public static List<Found> Parse(byte[] b, int n, IPAddress from)
        {
            var srv = new List<(string inst, string host, int port)>(); var a = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var list = new List<Found>();
            try
            {
                if (n < 12 || (b[2] & 0x80) == 0) return list;
                int o = 12, qd = U(b, 4), rr = U(b, 6) + U(b, 8) + U(b, 10);
                for (int i = 0; i < qd; i++) { Name(b, n, ref o); o += 4; }
                for (int i = 0; i < rr && o < n; i++)
                {
                    var name = Name(b, n, ref o); int type = U(b, o), len = U(b, o + 8); o += 10; int d = o;
                    if (o + len > n) break;
                    if (type == 33 && name.EndsWith(Service, StringComparison.OrdinalIgnoreCase)) { int t = d + 6; srv.Add((name.Substring(0, Math.Max(0, name.Length - Service.Length - 1)), Name(b, n, ref t), U(b, d + 4))); }
                    if (type == 1 && len == 4) { if (!a.TryGetValue(name, out var l)) a[name] = l = new List<string>(); l.Add(new IPAddress(new[] { b[d], b[d + 1], b[d + 2], b[d + 3] }).ToString()); }
                    o += len;
                }
                foreach (var s in srv)
                {
                    // 여러 주소 중 답이 온 곳을 먼저 (VPN · 가상 어댑터 주소가 섞여 와도 닿는 주소로)
                    var src = from.ToString(); var addr = a.TryGetValue(s.host, out var l) && !l.Contains(src) && from.Equals(IPAddress.Any) ? l[0] : src;
                    if (s.port > 0) list.Add(new Found { Name = s.inst, Address = addr, Port = s.port });
                }
            }
            catch { }
            return list;
        }
        static int U(byte[] b, int o) => (b[o] << 8) | b[o + 1];
        static string Name(byte[] b, int n, ref int o)
        {
            var sb = new StringBuilder(); int p = o, jumps = 0; bool jumped = false;
            while (p < n && b[p] != 0)
            {
                if ((b[p] & 0xC0) == 0xC0) { if (!jumped) o = p + 2; jumped = true; p = ((b[p] & 0x3F) << 8) | b[p + 1]; if (++jumps > 20) throw new FormatException(); continue; }
                int len = b[p]; if (sb.Length > 0) sb.Append('.'); sb.Append(Encoding.UTF8.GetString(b, p + 1, len)); p += len + 1;
            }
            if (!jumped) o = p + 1;
            return sb.ToString();
        }
    }
}
