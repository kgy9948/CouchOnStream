// 길 재 보기: 그 PC 까지 왕복 시간 · 흔들림 · 놓친 것을 재고 어울리는 화질을 권함 (영상은 보내지 않음, 속도는 재지 않음)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    public static class PathCheck
    {
        public sealed class Result { public double Ms, Jitter; public int Lost, Count; public string Preset = "balanced"; public bool Ok => Count > Lost; }

        /// <summary>잰 값들(못 받은 것은 음수) → 결과</summary>
        public static Result Judge(IList<double> ms)
        {
            var r = new Result { Count = ms.Count, Lost = ms.Count(x => x < 0) }; var ok = ms.Where(x => x >= 0).ToList(); if (ok.Count == 0) return r;
            var o = ok.OrderBy(x => x).ToList(); r.Ms = o[o.Count / 2];
            double j = 0; for (int i = 1; i < ok.Count; i++) j += Math.Abs(ok[i] - ok[i - 1]); r.Jitter = ok.Count > 1 ? j / (ok.Count - 1) : 0;
            r.Preset = r.Lost * 20 > r.Count || r.Jitter > 15 || r.Ms > 60 ? "saver" : r.Ms <= 5 && r.Jitter <= 2 && r.Lost == 0 ? "quality" : r.Jitter > 5 || r.Ms > 15 ? "balanced" : "latency";
            return r;
        }
        public static string Text(Result r) => !r.Ok ? I18n.T("그 PC 까지 닿지 않았습니다") : I18n.F("왕복 {0} ms · 흔들림 {1} ms · 놓친 것 {2}/{3}", r.Ms.ToString("0.0"), r.Jitter.ToString("0.0"), r.Lost, r.Count);

        public static async Task<Result> Run(Pc p, Action<double> progress, CancellationToken ct, int count = 30)
        {
            var l = new List<double>(); var live = p.ViaTunnel ? P2p.P2pClient.Live(p.Code) : null;
            for (int i = 0; i < count && !ct.IsCancellationRequested; i++)
            {
                // 터널은 이 PC 안에서 바로 이어지므로 터널이 스스로 잰 왕복 시간을 씀
                if (live != null) { l.Add(live.T.Dead ? -1 : live.T.Srtt); await Task.Delay(200, ct); }
                else { l.Add(await Once(p.Active, p.ActivePort, ct)); await Task.Delay(100, ct); }
                progress?.Invoke((i + 1.0) / count);
            }
            return Judge(l);
        }
        /// <summary>TCP 연결 한 번에 걸린 시간 (ms), 1초 안에 안 되면 -1</summary>
        static async Task<double> Once(string host, int port, CancellationToken ct)
        {
            using (var c = new TcpClient())
            {
                var sw = Stopwatch.StartNew(); var t = c.ConnectAsync(host, port); var x = t.ContinueWith(_ => { var __ = _.Exception; });
                return await Task.WhenAny(t, Task.Delay(1000, ct)) == t && t.Status == TaskStatus.RanToCompletion ? sw.Elapsed.TotalMilliseconds : -1;
            }
        }
    }
}
