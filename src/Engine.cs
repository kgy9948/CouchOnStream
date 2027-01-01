// 화면 받기 프로그램 (viewer\PlayNowStreamView.exe, Moonlight 기반) 다루기
//   bridge : 짝짓기 · 앱 목록 · 그림 · 끝내기 (JSON 한 줄씩 stdin / stdout, 창 없음)
//   stream : 접속 창 하나 = 프로세스 하나 (접속 정보는 --spec 파일로)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NowKit;

namespace PlayNowStream
{
    public static class Engine
    {
        public static string Exe => Path.Combine(Kit.ExeDir, "viewer", "PlayNowStreamView.exe");
        public static bool Present => File.Exists(Exe);
        /// <summary>이 PC 의 접속 신분(인증서) · 기록이 있는 폴더</summary>
        public static string Data { get { var d = Path.Combine(Kit.DataDir, "viewer"); Directory.CreateDirectory(d); return d; } }

        static ProcessStartInfo Info(string args)
        {
            var si = new ProcessStartInfo(Exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Exe), RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
            si.EnvironmentVariables["PNS_DATA"] = Data;
            si.EnvironmentVariables["PNS_LANG"] = I18n.En ? "en" : "ko";
            si.EnvironmentVariables["PNS_DEVICE"] = DeviceName;
            return si;
        }
        /// <summary>상대 PC 의 기기 목록에 보일 이름</summary>
        public static string DeviceName { get { var n = Kit.Get("device.name", ""); return n.Length > 0 ? n : Environment.MachineName; } }

        // ── bridge ──
        public sealed class Reply
        {
            public bool Ok; public int Code; public string Error = ""; public object Json;
            public string S(string k) => MiniJson.Str(Json, k) ?? "";
            public int N(string k) => (int)MiniJson.Num(Json, 0, k);
            public bool B(string k) => MiniJson.Bool(Json, false, k);
        }
        static Process _p; static readonly object _lock = new object(); static int _id;
        static readonly ConcurrentDictionary<int, TaskCompletionSource<Reply>> _wait = new ConcurrentDictionary<int, TaskCompletionSource<Reply>>();

        static Process Bridge()
        {
            if (_p != null && !_p.HasExited) return _p;
            var si = Info("bridge"); si.RedirectStandardInput = true;
            var p = new Process { StartInfo = si, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data) || e.Data[0] != '{') return;
                try
                {
                    var j = MiniJson.Parse(e.Data);
                    if (_wait.TryRemove((int)MiniJson.Num(j, 0, "id"), out var t))
                        t.TrySetResult(new Reply { Ok = MiniJson.Bool(j, false, "ok"), Code = (int)MiniJson.Num(j, 0, "code"), Error = MiniJson.Str(j, "error") ?? "", Json = j });
                }
                catch (Exception ex) { Kit.Log("bridge: " + ex.Message); }
            };
            p.Exited += (s, e) => { foreach (var k in _wait.Keys.ToList()) if (_wait.TryRemove(k, out var t)) t.TrySetResult(new Reply { Code = -1, Error = "bridge closed" }); };
            p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
            return _p = p;
        }

        public static Task<Reply> Call(string cmd, params object[] kv) => Call(cmd, 20000, kv);
        public static async Task<Reply> Call(string cmd, int timeout, params object[] kv)
        {
            if (!Present) return new Reply { Code = -2, Error = I18n.T("화면 받기 프로그램(viewer 폴더)이 없습니다. CouchOn Stream 을 다시 설치하세요.") };
            var o = MiniJson.O(kv); int id = Interlocked.Increment(ref _id); o["id"] = (double)id; o["cmd"] = cmd;
            var t = new TaskCompletionSource<Reply>(TaskCreationOptions.RunContinuationsAsynchronously); _wait[id] = t;
            try
            {
                var line = Encoding.UTF8.GetBytes(MiniJson.Write(o).Replace("\r", "").Replace("\n", "\\n") + "\n");
                lock (_lock) { var s = Bridge().StandardInput.BaseStream; s.Write(line, 0, line.Length); s.Flush(); }
            }
            catch (Exception ex) { _wait.TryRemove(id, out _); return new Reply { Code = -1, Error = ex.Message }; }
            if (await Task.WhenAny(t.Task, Task.Delay(timeout)) == t.Task) return await t.Task;
            _wait.TryRemove(id, out _);
            return new Reply { Code = -4, Error = I18n.T("응답이 없습니다") };
        }
        /// <summary>기다리는 짝짓기까지 그만두기 · 앱을 끝낼 때</summary>
        public static void StopBridge()
        {
            lock (_lock) { try { if (_p != null && !_p.HasExited) _p.Kill(); } catch { } _p = null; }
        }

        // ── 접속 창 ──
        public sealed class Session
        {
            public Pc Pc; public string App; public DateTime Since = DateTime.Now; public bool Connected, ByUser; public string Error = ""; public Process P;
            /// <summary>접속된 때 (끊겼을 때 얼마나 버텼는지)</summary>
            public DateTime Up;
            /// <summary>네트워크가 끊겨 오류 창만 남은 접속을 닫음 (닫힌 뒤 Again 이 다시 이음)</summary>
            public void Drop()
            {
                var p = P; Task.Run(() => { try { Thread.Sleep(1200); if (p.HasExited) return; var b = Encoding.ASCII.GetBytes("close\n"); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); if (!p.WaitForExit(4000)) p.Kill(); } catch { } });
            }
            /// <summary>사용자가 끊는 것과 같게 끝내라고 알리고, 6초 안에 안 끝나면 강제로</summary>
            public void Close()
            {
                var p = P; ByUser = true;
                try { var b = Encoding.ASCII.GetBytes("close\n"); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.BaseStream.Flush(); } catch (Exception ex) { Kit.Log("끊기: " + ex.Message); }
                Task.Run(() => { try { if (!p.WaitForExit(6000)) p.Kill(); } catch { } });
            }
        }
        static readonly List<Session> _sessions = new List<Session>();
        public static List<Session> Sessions { get { lock (_sessions) return _sessions.ToList(); } }
        public static event Action Changed;
        static void Fire() => Hub.Post(() => Changed?.Invoke());

        public static Session Start(Pc pc, PcApp app, string address, int port, bool tunnel)
        {
            var spec = Path.Combine(Data, "session-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json");
            var running = pc.Game != 0 ? pc.Apps.FirstOrDefault(a => a.Id == pc.Game)?.Name ?? "?" : "";
            var o = MiniJson.O("address", address, "port", (double)port, "httpsPort", 0.0, "cert", pc.Cert, "name", pc.Name, "appId", (double)app.Id, "appName", app.Name, "runningName", running,
                "theme", T_Dark ? "dark" : "light", "clipboard", StreamOptions.Clipboard, "virtualDisplay", pc.VirtualDisplay && pc.CanVirtualDisplay, "scale", (double)pc.Scale, "denied", I18n.T("이 기기에는 보기만 허용되어 있습니다. 그 PC 의 CouchOn Stream › 이 PC 공유 › 연결된 기기에서 이 기기를 '모두 허용' 으로 바꿔 주세요."), "hdr", app.Hdr);
            File.WriteAllText(spec, MiniJson.Write(o), new UTF8Encoding(false));
            var si = Info("stream pc app --spec " + Kit.Quote(spec) + " " + StreamOptions.Args(tunnel, pc.Preset, Again.Factor(pc)));
            si.RedirectStandardInput = true;
            var ses = new Session { Pc = pc, App = app.Name };
            var p = new Process { StartInfo = si, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data) || !e.Data.StartsWith("{\"")) return;
                try
                {
                    var j = MiniJson.Parse(e.Data); var ev = MiniJson.Str(j, "event");
                    if (ev == "connected") { ses.Connected = true; ses.Up = DateTime.Now; try { File.Delete(spec); } catch { } Fire(); }
                    if (ev == "error") { ses.Error = MiniJson.Str(j, "detail") ?? ""; Kit.Log("접속 " + pc.Name + ": " + ses.Error); if (ses.Connected && !ses.ByUser && Again.On) ses.Drop(); }
                }
                catch { }
            };
            // 자세한 기록 (문제를 알릴 때): 마지막 접속 하나만 둠
            var log = new StringBuilder(); p.ErrorDataReceived += (s, e) => { if (e.Data != null && log.Length < 400000) lock (log) log.AppendLine(e.Data); };
            p.Exited += (s, e) =>
            {
                try { File.Delete(spec); } catch { }
                try { lock (log) File.WriteAllText(Path.Combine(Data, "last-session.log"), log.ToString()); } catch { }
                lock (_sessions) _sessions.Remove(ses);
                if (ses.Connected && !ses.ByUser && ses.Error.Length > 0) { var __ = Again.Dropped(pc, app, (DateTime.Now - ses.Up).TotalSeconds); }   // 접속 중에 끊김
                Fire();
                Task.Delay(700).ContinueWith(_ => Pcs.Check(pc));   // 그 PC 에서 게임이 계속 도는지 (이어서 · 접속)
            };
            ses.P = p;
            p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
            lock (_sessions) _sessions.Add(ses);
            Kit.Log("접속 시작: " + pc.Name + " · " + app.Name + " · " + (tunnel ? "P2P" : "직접"));
            Fire();
            return ses;
        }
        static bool T_Dark => NowKit.UI.T.Cur.Dark;
    }
}
