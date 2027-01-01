// 친구 자리: 짝지은 기기 하나를 정한 시간 동안만 '컨트롤러 + 보기' 로 낮추거나 올려 두고, 끝나면 원래 권한으로
//   - 시간은 앱이 셈. 앱이 꺼져 있었으면 다음에 켤 때 바로 정리
//   - 그 사이 사용자가 권한을 직접 바꿨으면 건드리지 않음
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    public static class Guests
    {
        /// <summary>컨트롤러 · 앱 목록 보기 · 화면 보기 (키보드 · 마우스 · 클립보드 · 파일 · 앱 실행 없음)</summary>
        public const uint Perm = 0x100 | 0x1000000 | 0x2000000;
        public static readonly int[] Minutes = { 30, 60, 120, 240 };

        public sealed class Seat { public string Uuid, Name; public uint Old; public DateTime Until; }

        public static List<Seat> Parse(string s)
        {
            var l = new List<Seat>();
            foreach (var line in (s ?? "").Split('\n'))
            {
                var p = line.Split('\t');
                if (p.Length == 4 && uint.TryParse(p[1], out var old) && long.TryParse(p[2], out var t) && t > 0 && t < DateTime.MaxValue.Ticks) l.Add(new Seat { Uuid = p[0], Old = old, Until = new DateTime(t, DateTimeKind.Utc), Name = p[3] });
            }
            return l;
        }
        public static string Write(IEnumerable<Seat> l) => string.Join("\n", l.Select(x => x.Uuid + "\t" + x.Old + "\t" + x.Until.Ticks + "\t" + (x.Name ?? "").Replace("\t", " ").Replace("\n", " ")));

        static readonly object Gate = new object();
        static List<Seat> _all;
        static List<Seat> Load() => _all ?? (_all = Parse(Kit.Get("guests", "")));
        static void Save() => Kit.Set("guests", _all.Count == 0 ? null : Write(_all));
        public static void Reload() { lock (Gate) _all = null; }
        public static Seat Of(string uuid) { lock (Gate) return Load().FirstOrDefault(x => x.Uuid == uuid); }
        public static bool Any { get { lock (Gate) return Load().Count > 0; } }
        public static event Action Changed;

        // 시험에서 바꿔 끼움
        public static Func<HostLink.ClientState> Read = HostLink.Clients;
        public static Func<string, uint, HostLink.ClientState> Put = HostLink.SetPerm;

        /// <summary>자리 주기 (이미 있으면 시간만 새로). 바뀐 목록, 실패하면 null</summary>
        public static HostLink.ClientState Give(HostLink.Client c, int minutes)
        {
            var until = DateTime.UtcNow.AddMinutes(Math.Max(1, Math.Min(1440, minutes)));
            lock (Gate) { var s = Load().FirstOrDefault(x => x.Uuid == c.Uuid); if (s != null) { s.Until = until; Save(); Start(); return Read(); } }
            // 되돌릴 값을 먼저 적어 둠: 바꾼 직후 앱이 꺼져도 잊지 않게
            lock (Gate) { Load().Add(new Seat { Uuid = c.Uuid, Name = c.Name, Old = c.Perm, Until = until }); Save(); }
            var r = Put(c.Uuid, Perm);
            if (r == null) { lock (Gate) { Load().RemoveAll(x => x.Uuid == c.Uuid); Save(); } return null; }
            Kit.Log("친구 자리: " + c.Name + " · " + minutes + "분"); Start(); Fire(); return r;
        }
        /// <summary>끝내기. 됐으면(또는 되돌릴 것이 없으면) true</summary>
        public static bool End(string uuid)
        {
            var s = Of(uuid); if (s == null) return true;
            var st = Read(); if (st == null) return false;   // StreamOn 이 꺼져 있음: 나중에 다시
            var c = st.Clients.FirstOrDefault(x => x.Uuid == uuid);
            if (c != null && c.Perm == Perm && Put(uuid, s.Old) == null) return false;
            lock (Gate) { Load().Remove(s); Save(); }
            Kit.Log("친구 자리 끝: " + s.Name + (c == null ? " (기기 없음)" : c.Perm != Perm ? " (직접 바꾼 권한 그대로)" : "")); Fire(); return true;
        }
        public static void Tick()
        {
            List<Seat> due; lock (Gate) due = Load().Where(x => x.Until <= DateTime.UtcNow).ToList();
            foreach (var s in due) End(s.Uuid);
            if (!Any) lock (Gate) { _t?.Dispose(); _t = null; }
        }
        static Timer _t;
        /// <summary>자리가 있을 때만 시계가 돎</summary>
        public static void Start() { lock (Gate) if (_t == null && Load().Count > 0) _t = new Timer(_ => { try { Tick(); } catch (Exception ex) { Kit.Log("친구 자리: " + ex.Message); } }, null, 2000, 15000); }
        static void Fire() => Hub.Post(() => Changed?.Invoke());

        public static string Left(Seat s) { var m = Math.Max(0, (int)Math.Ceiling((s.Until - DateTime.UtcNow).TotalMinutes)); return m >= 60 ? I18n.F("{0}시간 {1}분 남음", m / 60, m % 60) : I18n.F("{0}분 남음", m); }
    }
}
