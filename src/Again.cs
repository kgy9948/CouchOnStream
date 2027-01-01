// 알아서 다시 잇기: 접속 중에 네트워크가 끊겨 창이 닫히면 같은 PC · 같은 앱으로 다시 이음
//   - 사용자가 끝낸 것, 처음부터 접속이 안 된 것은 다시 잇지 않음
//   - 5분 안에 두 번 넘게 끊기면 비트레이트를 한 단계씩 낮춤 (60% → 35%). 직접 다시 접속하면 원래대로
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    public static class Again
    {
        public static bool On { get => Kit.GetBool("s.again", true); set => Kit.Set("s.again", value); }
        public static readonly int[] Waits = { 2, 4, 8, 15, 30 };   // 초
        static readonly double[] Steps = { 1, 0.6, 0.35 };

        public sealed class State { public int Try, Quick; public CancellationTokenSource Stop; public List<DateTime> Drops = new List<DateTime>(); public int Step; }
        static readonly Dictionary<Pc, State> _s = new Dictionary<Pc, State>();
        static State Of(Pc p) { lock (_s) { if (!_s.TryGetValue(p, out var s)) _s[p] = s = new State(); return s; } }
        /// <summary>다시 잇는 중이면 몇 번째인지, 아니면 0</summary>
        public static int Trying(Pc p) { lock (_s) return _s.TryGetValue(p, out var s) && s.Stop != null ? s.Try : 0; }
        public static double Factor(Pc p) { lock (_s) return _s.TryGetValue(p, out var s) ? Steps[s.Step] : 1; }
        public static event Action<Pc, string> Notice;

        // 시험에서 바꿔 끼움
        public static Func<Pc, CancellationToken, Task<bool>> Reach = async (p, ct) =>
        {
            await Pcs.Check(p);
            if (p.State == PcState.Outside) { await P2p.P2pClient.Ensure(p.Code, Engine.DeviceName, ct); await Pcs.Check(p); }
            return p.State == PcState.Online && p.Paired;
        };
        public static Action<Pc, PcApp> Open = (p, a) => Engine.Start(p, a, p.Active, p.ActivePort, p.ViaTunnel);
        public static Func<DateTime> Clock = () => DateTime.Now;
        public static Func<int, CancellationToken, Task> Sleep = (s, ct) => Task.Delay(s * 1000, ct);

        /// <summary>사용자가 직접 접속 · 끊기를 눌렀을 때</summary>
        public static void Forget(Pc p) { lock (_s) { if (!_s.TryGetValue(p, out var s)) return; s.Stop?.Cancel(); _s.Remove(p); } }

        /// <summary>lived = 접속이 버틴 시간 (초). 잇자마자 끊기는 일이 세 번 이어지면 그만둠 (그 PC 의 문제일 때 끝없이 되풀이하지 않게)</summary>
        public static async Task Dropped(Pc p, PcApp app, double lived = 60)
        {
            if (!On) return;
            var s = Of(p); CancellationToken ct;
            lock (_s)
            {
                if (s.Stop != null) return; 
                s.Quick = lived < 20 ? s.Quick + 1 : 0;
                if (s.Quick >= 3) { s.Quick = 0; Say(p, I18n.T("잇자마자 계속 끊겨 그만둡니다. 그 PC 의 상태를 확인하세요")); return; }
                s.Stop = new CancellationTokenSource(); ct = s.Stop.Token; s.Try = 1;
                var now = Clock(); s.Drops.RemoveAll(x => (now - x).TotalMinutes > 5); s.Drops.Add(now);
                if (s.Drops.Count > 2 && s.Step < Steps.Length - 1) { s.Step++; s.Drops.Clear(); s.Drops.Add(now); }
            }
            Kit.Log("다시 잇기: " + p.Name + " · " + app.Name + (s.Step > 0 ? " · 비트레이트 " + Steps[s.Step] * 100 + "%" : ""));
            Say(p, I18n.T(s.Step > 0 ? "연결이 자주 끊겨 화질을 낮춰 다시 잇습니다" : "연결이 끊겨 다시 잇습니다"));
            bool ok = false;
            try
            {
                for (int i = 0; i < Waits.Length && !ok; i++)
                {
                    lock (_s) s.Try = i + 1; Pcs.Fire();
                    await Sleep(Waits[i], ct); ct.ThrowIfCancellationRequested();
                    try { ok = await Reach(p, ct); } catch (OperationCanceledException) { throw; } catch (Exception ex) { Kit.Log("다시 잇기 " + (i + 1) + ": " + ex.GetBaseException().Message); }
                    ct.ThrowIfCancellationRequested();
                    if (ok) Open(p, app);
                }
                if (!ok) Say(p, I18n.T("다시 잇지 못했습니다. 그 PC 와 네트워크를 확인하세요"));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Kit.Log("다시 잇기: " + ex.Message); }
            finally { lock (_s) { s.Stop?.Dispose(); s.Stop = null; s.Try = 0; } Pcs.Fire(); }
        }
        static void Say(Pc p, string t) => Hub.Post(() => Notice?.Invoke(p, t));
    }
}
