// selftest: 다시 잇기 · 길 재 보기 · PC 마다 화질 · 친구 자리 (네트워크를 건드리지 않음)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    static class NewTests
    {
        public static void Run(Action<string, bool> Is)
        {
            // 길 재 보기
            Is("path lan", PathCheck.Judge(Enumerable.Repeat(1.0, 30).ToList()).Preset == "quality");
            Is("path wifi", PathCheck.Judge(Enumerable.Range(0, 30).Select(i => 8 + i % 2 * 3.0).ToList()).Preset == "latency");
            Is("path far", PathCheck.Judge(Enumerable.Repeat(25.0, 30).ToList()).Preset == "balanced");
            Is("path bad", PathCheck.Judge(Enumerable.Range(0, 30).Select(i => i % 10 == 0 ? -1 : 20.0).ToList()).Preset == "saver");
            Is("path none", !PathCheck.Judge(Enumerable.Repeat(-1.0, 5).ToList()).Ok && !PathCheck.Judge(new List<double>()).Ok);
            // PC 마다 화질
            var keep = new[] { "v.res", "v.fps", "v.mbps", "v.vsync", "v.pacing", "s.again", "guests" }.ToDictionary(k => k, k => Kit.Get(k, (string)null));
            string A(string p, double f = 1) => StreamOptions.Args(false, p, f);
            Is("look common", A("") == StreamOptions.Args(false) && A("이상한 값") == A(""));
            Is("look saver", A("saver").Contains("--resolution 1280x720 --fps 60 --bitrate 5000") && A("latency").Contains("--no-vsync"));
            Is("look step", A("saver", 0.6).Contains("--bitrate 3000 ") && A("saver", 0.1).Contains("--bitrate 2000 "));
            // 다시 잇기
            var reach = Again.Reach; var open = Again.Open; var clock = Again.Clock; var sleep = Again.Sleep; bool on = Again.On;
            try
            {
                Again.On = true; var now = new DateTime(2027, 1, 1); var pc = new Pc { Name = "t", Uuid = "test" }; var app = new PcApp { Id = 1, Name = "g" }; int opened = 0, asked = 0, okAt = 3; var waits = new List<int>();
                Again.Clock = () => now; Again.Sleep = (s, ct) => { waits.Add(s); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }; Again.Reach = (p, ct) => { if (++asked < okAt) throw new Exception("down"); return Task.FromResult(true); }; Again.Open = (p, a) => opened++;
                Again.Dropped(pc, app).Wait(); Is("again third try", opened == 1 && asked == 3 && string.Join(",", waits) == "2,4,8" && Again.Trying(pc) == 0 && Again.Factor(pc) == 1);
                okAt = 0; Again.Dropped(pc, app).Wait(); Is("again second drop", Again.Factor(pc) == 1); Again.Dropped(pc, app).Wait(); Is("again lighter", Again.Factor(pc) == 0.6);
                now = now.AddMinutes(20); Again.Dropped(pc, app).Wait(); Is("again calm keeps step", Again.Factor(pc) == 0.6); for (int i = 0; i < 9; i++) Again.Dropped(pc, app).Wait(); Is("again lowest", Again.Factor(pc) == 0.35);
                Again.Forget(pc); Is("again reset by user", Again.Factor(pc) == 1);
                opened = 0; waits.Clear(); okAt = 999; Again.Dropped(pc, app).Wait(); Is("again gives up", opened == 0 && waits.Count == Again.Waits.Length);
                okAt = 0; opened = 0; for (int i = 0; i < 4; i++) { Again.Dropped(pc, app, 3).Wait(); if (i == 1) Again.Dropped(pc, app, 90).Wait(); } Is("again quick drops " + opened, opened == 5); opened = 0; for (int i = 0; i < 3; i++) Again.Dropped(pc, app, 3).Wait(); Is("again stops when it never holds " + opened, opened == 1 || opened == 2); opened = 0; Again.Forget(pc);
                okAt = 0; Again.Sleep = (s, ct) => { Is("again shows try", Again.Trying(pc) == 1); Again.Forget(pc); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }; Again.Dropped(pc, app).Wait(); Is("again stopped by user", opened == 0);
                Again.On = false; Again.Dropped(pc, app).Wait(); Is("again off", opened == 0);
            }
            finally { Again.Reach = reach; Again.Open = open; Again.Clock = clock; Again.Sleep = sleep; Again.On = on; }
            // 친구 자리
            var read = Guests.Read; var put = Guests.Put;
            try
            {
                Kit.Set("guests", (string)null); Guests.Reload(); var st = new HostLink.ClientState(); st.Clients.Add(new HostLink.Client { Uuid = "u", Name = "n", Perm = 0x071F1F00 }); var c = st.Clients[0];
                Guests.Read = () => st; Guests.Put = (u, p) => { c.Perm = p; return st; };
                Guests.Give(c, 30); Is("guest", c.Perm == Guests.Perm); Guests.Of("u").Until = DateTime.UtcNow.AddSeconds(-1); Guests.Tick(); Is("guest ends", c.Perm == 0x071F1F00 && !Guests.Any);
            }
            finally { Guests.Read = read; Guests.Put = put; foreach (var k in keep) if (k.Key == "guests") Kit.Set(k.Key, k.Value); Guests.Reload(); }
        }
    }
}
