// 밖에서 연결 (P2P) — 접속하는 쪽. PlayNow 안드로이드 앱과 같은 규칙:
//   연결 코드 → 중계(MQTT)에 봉한 요청(offer) → 답(answer) → 서로 구멍 뚫기 → 127.80.1.x 에 Host 포트를 열어 둠
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream.P2p
{
    public static class P2pClient
    {
        public sealed class Link { public Tunnel T; public IPAddress Loop; public int Port; public string Name = "", Uuid = "", Nat = ""; }
        static readonly Dictionary<string, Link> _links = new Dictionary<string, Link>();
        static readonly SemaphoreSlim _one = new SemaphoreSlim(1, 1);
        static int _slot;
        static Timer _reaper;

        public static Link Live(string code) { lock (_links) return _links.TryGetValue(code, out var l) && !l.T.Dead ? l : null; }
        public static void Close(string code) { Link l; lock (_links) { _links.TryGetValue(code, out l); _links.Remove(code); } l?.T.Dispose(); }
        public static void CloseAll() { foreach (var c in Keys()) Close(c); }
        static List<string> Keys() { lock (_links) return _links.Keys.ToList(); }

        /// <summary>중계 두 곳에 함께 묻고, 먼저 온 봉한 답을 돌려줌 (시간이 지나면 null, 두 곳 다 연결이 안 되면 예외)</summary>
        static async Task<string> Ask(string topic, byte[] key, string[] listen, object ask, int ms, CancellationToken ct)
        {
            var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously); Exception last = null; int failed = 0;
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                var jobs = Mqtt.Brokers.Select(b => Task.Run(async () =>
                {
                    try
                    {
                        using (var mq = await Mqtt.ConnectTo(b, stop.Token))
                        {
                            mq.Message += (tp, msg) => { if (msg.Length > 0 && listen.Contains(tp)) { var x = Code.Open(key, msg); if (x != null) got.TrySetResult(x); } };
                            foreach (var l in listen) await mq.Subscribe(l, stop.Token);
                            await Task.Delay(150, stop.Token);   // 구독이 먼저 닿아야 답을 받음
                            await mq.Publish(topic, Code.Seal(key, MiniJson.Write(ask)), stop.Token);
                            await Task.WhenAny(got.Task, Task.Delay(ms, stop.Token));
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { last = ex; Interlocked.Increment(ref failed); }
                })).ToArray();
                await Task.WhenAny(got.Task, Task.WhenAll(jobs));
                stop.Cancel(); ct.ThrowIfCancellationRequested();
                if (got.Task.IsCompleted) return got.Task.Result;
                if (failed == jobs.Length) throw new Exception(I18n.F("연결을 도와주는 중계 서버에 닿지 못했습니다: {0}", last?.GetBaseException().Message));
                return null;
            }
        }
        static double Unix() => (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

        /// <summary>상대 PC 의 알림 (이름 · 같은 망 주소 · Tailscale 주소 …). 없으면 null</summary>
        public static async Task<object> Presence(string code, int ms, CancellationToken ct)
        {
            var secret = Code.Parse(code); if (secret == null) return null;
            string topic = Code.Topic(secret), id = Code.B64(Code.Rand(9));
            var r = await Ask(topic, Code.SealKey(secret), new[] { topic + "/" + id, topic + "/pc" }, MiniJson.O("t", "who", "id", id, "at", Unix()), ms, ct);
            return r == null ? null : MiniJson.Parse(r);
        }

        /// <summary>터널 열기 (이미 있으면 그대로). 실패하면 알아볼 수 있는 이유로 예외</summary>
        public static async Task<Link> Ensure(string code, string myName, CancellationToken ct)
        {
            code = Code.Normalize(code) ?? throw new Exception(I18n.T("연결 코드가 맞지 않습니다"));
            await _one.WaitAsync(ct);
            try
            {
                var live = Live(code); if (live != null) return live;
                var secret = Code.Parse(code); string topic = Code.Topic(secret); var key = Code.SealKey(secret);
                var id = Code.B64(Code.Rand(9)); var nonce = Code.Rand(16); string reply = topic + "/" + id;
                var t = new Tunnel(id);
                try
                {
                    var mine = await Task.Run(() => t.Gather(1200), ct);
                    var ans = await Ask(topic, key, new[] { reply }, MiniJson.O("t", "offer", "id", id, "at", Unix(), "n", Code.B64(nonce), "c", mine.Cast<object>().ToList(), "name", myName), 9000, ct);
                    if (ans == null) throw new Exception(I18n.T("상대 PC 가 답하지 않습니다. 그 PC 가 켜져 있고 '밖에서 연결'이 켜져 있는지 확인하세요."));
                    ct.ThrowIfCancellationRequested();
                    var a = MiniJson.Parse(ans);
                    if (MiniJson.Str(a, "t") != "answer") throw new Exception(I18n.T("상대 PC 가 연결을 거절했습니다"));
                    var link = new Link { T = t, Port = (int)MiniJson.Num(a, 47989, "port"), Name = MiniJson.Str(a, "name") ?? "", Uuid = MiniJson.Str(a, "uuid") ?? "", Nat = MiniJson.Str(a, "nat") ?? "" };
                    t.Start(Code.SessionKey(key, nonce, Code.UnB64(MiniJson.Str(a, "n") ?? "")), (MiniJson.Arr(MiniJson.Get(a, "c")) ?? new List<object>()).OfType<string>());
                    for (int i = 0; i < 600 && t.Path == null && !t.Dead; i++) await Task.Delay(20, ct);
                    if (t.Path == null) throw new Exception(t.NatKind == "symmetric" && link.Nat == "symmetric"
                        ? I18n.T("양쪽 인터넷이 모두 직접 연결을 막는 방식(대칭 NAT)이라 연결할 수 없습니다. 이때는 Tailscale 을 쓰세요.")
                        : I18n.T("상대 PC 까지 가는 길을 찾지 못했습니다. 잠시 뒤 다시 해 보세요."));
                    for (int i = 0; i < 50 && t.Srtt < 0; i++) await Task.Delay(10, ct);
                    // 이 PC 의 Host 와 겹치지 않게 연결마다 다른 루프백 주소 (다른 프로그램이 쓰고 있으면 다음 주소)
                    for (int tries = 0; ; tries++)
                    {
                        link.Loop = new IPAddress(new byte[] { 127, 80, 1, (byte)(Interlocked.Increment(ref _slot) % 250 + 1) });
                        try { t.OpenLocal(link.Loop, link.Port); break; }
                        catch (SocketException ex) { if (tries >= 3) throw new Exception(I18n.F("이 PC 에서 연결 통로를 열지 못했습니다 ({0})", ex.SocketErrorCode)); }
                    }
                    lock (_links) _links[code] = link;
                    if (_reaper == null) _reaper = new Timer(_ => { foreach (var c in Keys()) { var l = Live(c); if (l == null || l.T.IdleMs > 180000) Close(c); } }, null, 20000, 20000);
                    return link;
                }
                catch { t.Dispose(); throw; }
            }
            finally { _one.Release(); }
        }
    }
}
