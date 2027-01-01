using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using NowKit;

namespace PlayNowStream
{
    /// <summary>
    /// PlayNow Host 설치 · 찾기 · 삭제. Host 는 언제나 PlayNow Stream 과 같은 폴더 (&lt;PlayNow Stream&gt;\Host) 에 둠.
    /// 받기 → 압축 풀기 → 설치 (서비스 · 방화벽 · 가상 패드 드라이버) 를 관리자 확인 한 번으로.
    /// </summary>
    public static class HostSetup
    {
        public const string Service = "PlayNowHostService";
        public static string AppDir => Kit.ExeDir;
        /// <summary>Host 가 있어야 할 곳</summary>
        public static string HomeDir => Path.Combine(AppDir, "Host");
        public static bool Valid(string d) => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "playnowhost.exe"));
        public static bool InPlace(string d) => !string.IsNullOrEmpty(d) && string.Equals(Path.GetFullPath(d).TrimEnd('\\'), Path.GetFullPath(HomeDir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>찾은 Host 가 PlayNow (콘솔 홈) 것: 함께 쓰되 옮기거나 지우지 않음</summary>
        public static bool Shared { get { var d = Find(); return Valid(d) && !InPlace(d); } }

        static string _found; static DateTime _at = DateTime.MinValue;

        /// <summary>설치된 Host 폴더 (없으면 ""). 순서: PlayNow Stream 폴더 → 직접 지정 → 서비스 · 실행 중인 프로그램 → 예전 자리</summary>
        public static string Find(bool fresh = false)
        {
            if (!fresh && (DateTime.Now - _at).TotalSeconds < 5 && _found != null) return _found;
            _found = Locate(); _at = DateTime.Now;
            return _found;
        }
        public static void Refresh() { _at = DateTime.MinValue; WebLock.Again(); }

        static string Locate()
        {
            if (Valid(HomeDir)) return HomeDir;
            var manual = Kit.Get("host.dir", "");
            if (Valid(manual)) return manual;
            try   // 서비스가 가리키는 곳 (tools\sunshinesvc.exe → 한 단계 위)
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Service))
                {
                    var img = (k?.GetValue("ImagePath") as string ?? "").Trim().Trim('"');
                    int q = img.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    if (q > 0) { var d = Path.GetDirectoryName(Path.GetDirectoryName(img.Substring(0, q + 4).Trim('"'))); if (Valid(d)) return d; }
                }
            }
            catch { }
            try
            {
                foreach (var p in Process.GetProcessesByName("playnowhost"))
                    using (p) { try { var d = Path.GetDirectoryName(p.MainModule.FileName); if (Valid(d)) return d; } catch { } }
            }
            catch { }
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }.Where(x => x.Length > 0))
            {
                var d = Path.Combine(root, "PlayNow Host");
                if (Valid(d)) return d;
            }
            return "";
        }

        /// <summary>디스크를 뒤져 playnowhost.exe 찾기 (Program Files · 사용자 폴더 · 각 드라이브 위쪽 몇 단계)</summary>
        public static List<string> Scan()
        {
            var found = new List<string>();
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            };
            foreach (var dr in DriveInfo.GetDrives()) { try { if (dr.DriveType == DriveType.Fixed && dr.IsReady) roots.Add(dr.RootDirectory.FullName); } catch { } }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Walk(string d, int depth)
            {
                if (depth < 0 || !seen.Add(d) || found.Count > 20) return;
                try
                {
                    if (File.Exists(Path.Combine(d, "playnowhost.exe"))) { found.Add(d); return; }
                    foreach (var s in Directory.GetDirectories(d))
                    {
                        var n = Path.GetFileName(s);
                        if (n.StartsWith("$") || n.Equals("Windows", StringComparison.OrdinalIgnoreCase) || n.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || n.StartsWith(".")) continue;
                        Walk(s, depth - 1);
                    }
                }
                catch { }
            }
            foreach (var r in roots.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                Walk(r, r.Length <= 3 ? 3 : 4);
            return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>직접 고른 폴더 기억 (Host 폴더나 그 안의 playnowhost.exe)</summary>
        public static bool SetManual(string path)
        {
            if (File.Exists(path)) path = Path.GetDirectoryName(path);
            if (!Valid(path)) return false;
            Kit.Set("host.dir", path); Refresh(); OldExe.Keep();
            return true;
        }

        // ── 설치 (관리자 권한으로: PlayNowStream.exe --install-host) ──
        static string ResultFile => Path.Combine(Path.GetTempPath(), "PlayNowHost-install.json");
        public static void Result(string state, string msg)
        {
            try { File.WriteAllText(ResultFile, "{\"state\":\"" + state + "\",\"message\":\"" + (msg ?? "").Replace("\\", "/").Replace("\"", "'") + "\",\"time\":\"" + DateTime.Now.ToString("o") + "\"}", new UTF8Encoding(false)); } catch { }
        }
        public static (string state, string message) LastResult()
        {
            try { var j = File.ReadAllText(ResultFile); return (HostUpdate.State(j), HostUpdate.Message(j)); } catch { return ("", ""); }
        }

        /// <summary>관리자 권한 프로세스에서: 받기 → 확인 (크기 · sha256) → 압축 풀기 → &lt;PlayNow Stream&gt;\Host 로 복사 → 서비스 · 방화벽 · 패드 드라이버 → 시작</summary>
        public static int RunElevated(string zipPath = null)
        {
            // 명령 줄에서 바로 불렸으면 (설치 프로그램 · 스크립트) 한 번 올려서 다시 — 안 그러면 서비스 · 방화벽이 조용히 실패
            if (!IsAdmin())
                return Kit.RelaunchElevated("--install-host" + (string.IsNullOrEmpty(zipPath) ? "" : " " + Kit.Quote(zipPath)) + WebLock.SeedArg(), true) && Run("sc.exe", "query " + Service, 10000) == 0 ? 0 : 1;
            var tmp = Path.Combine(Path.GetTempPath(), "PlayNowHost-setup");
            try
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                Directory.CreateDirectory(tmp);
                string zip = zipPath;
                if (string.IsNullOrEmpty(zip))
                {
                    Result("downloading", "checking the latest release");
                    var rel = HostUpdate.Latest(out var err);
                    if (rel == null) { Result("failed", "check: " + err); return 1; }
                    zip = Path.Combine(tmp, rel.Name);
                    Result("downloading", rel.Name);
                    HostUpdate.Download(rel.Url, zip);
                    string sha;
                    using (var f = File.OpenRead(zip)) using (var h = SHA256.Create()) sha = string.Concat(h.ComputeHash(f).Select(b => b.ToString("x2")));
                    if (new FileInfo(zip).Length != rel.Size || rel.Sha.Length != 64 || sha != rel.Sha) { Result("failed", "the download does not match the release (size or sha256)"); return 1; }
                }
                Result("installing", "unpacking");
                var src = Path.Combine(tmp, "pkg");
                ZipFile.ExtractToDirectory(zip, src);
                // 압축 안에 폴더가 하나 더 있으면 그 안으로
                if (!File.Exists(Path.Combine(src, "playnowhost.exe")))
                {
                    var inner = Directory.GetDirectories(src).FirstOrDefault(d => File.Exists(Path.Combine(d, "playnowhost.exe")));
                    if (inner == null) { Result("failed", "the package is incomplete"); return 1; }
                    src = inner;
                }
                // PlayNow 의 Host 가 이미 있으면 그대로 둠 (업데이트는 HostUpdate 가 그 자리에서)
                if (Shared) { Result("failed", "CouchOn already has its StreamOn"); return 1; }
                var dst = HomeDir;
                Result("installing", "stopping the old StreamOn");
                Run("sc.exe", "stop " + Service, 15000);
                foreach (var p in Process.GetProcessesByName("playnowhost")) using (p) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
                Directory.CreateDirectory(dst);
                Result("installing", "copying files");
                int rc = Run("robocopy.exe", Kit.Quote(src) + " " + Kit.Quote(dst) + " /E /R:2 /W:1 /XD config update /NFL /NDL /NJH /NJS /NP", 120000);
                if (rc >= 8) { Result("failed", "copy failed (" + rc + ")"); return 1; }
                Directory.CreateDirectory(Path.Combine(dst, "config"));
                FirstConfig(Path.Combine(dst, "config", "sunshine.conf"));
                var sc = Path.Combine(dst, "scripts");
                Result("installing", "firewall");
                Run("cmd.exe", "/c " + Kit.Quote(Path.Combine(sc, "add-firewall-rule.bat")), 60000);
                Result("installing", "virtual gamepad driver");
                Run("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + Kit.Quote(Path.Combine(sc, "install-gamepad.ps1")), 180000);
                Result("installing", "service");
                Run("cmd.exe", "/c " + Kit.Quote(Path.Combine(sc, "install-service.bat")), 60000);
                WebLock.Prepare(dst);   // 켜기 전에 설정 페이지를 잠가 둠
                Run("sc.exe", "start " + Service, 15000);
                if (Run("sc.exe", "query " + Service, 10000) != 0) { Result("failed", "the StreamOn service could not be installed"); return 1; }
                Kit.Set("host.dir", (string)null); Refresh();
                OldExe.Keep();
                Result("done", dst);
                return 0;
            }
            catch (Exception ex) { Result("failed", ex.Message); return 1; }
            finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>처음 설치: 접속해도 PlayNow 콘솔 홈을 열지 않음 (스트리밍만)</summary>
        static void FirstConfig(string conf)
        {
            try
            {
                var t = File.Exists(conf) ? File.ReadAllText(conf) : "";
                if (!System.Text.RegularExpressions.Regex.IsMatch(t, @"(?m)^\s*playnow_home_mode\s*="))
                    File.WriteAllText(conf, t + (t.Length > 0 && !t.EndsWith("\n") ? "\n" : "") + "playnow_home_mode = never\n", new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>Host 와 데이터 (설정 · 짝지은 기기 · 로그) 를 모두 지움. PlayNow Stream 삭제 때 · 설정에서. 관리자 권한 필요</summary>
        public static int UninstallElevated()
        {
            if (Shared) return 0;   // PlayNow 가 쓰는 Host 는 건드리지 않음
            if (!Directory.Exists(HomeDir)) return 0;
            // PlayNow Stream 제거 (설치 프로그램 · LauncherNow) 에서 관리자 권한 없이 불렸으면 한 번 올려서 다시
            if (!IsAdmin())
            {
                return Kit.RelaunchElevated("--uninstall-host", true) ? 0 : 1;
            }
            var dir = Find(true);
            if (!Valid(dir) && Directory.Exists(HomeDir)) dir = HomeDir;
            Run("sc.exe", "stop " + Service, 15000);
            foreach (var p in Process.GetProcessesByName("playnowhost")) using (p) { try { p.Kill(); p.WaitForExit(5000); } catch { } }
            if (Directory.Exists(dir))
            {
                var sc = Path.Combine(dir, "scripts");
                if (File.Exists(Path.Combine(sc, "uninstall-service.bat"))) Run("cmd.exe", "/c " + Kit.Quote(Path.Combine(sc, "uninstall-service.bat")), 60000);
                if (File.Exists(Path.Combine(sc, "delete-firewall-rule.bat"))) Run("cmd.exe", "/c " + Kit.Quote(Path.Combine(sc, "delete-firewall-rule.bat")), 60000);
            }
            Run("sc.exe", "delete " + Service, 15000);
            Run("netsh.exe", "advfirewall firewall delete rule name=\"PlayNow Host\"", 30000);   // also when the Host folder is gone
            Run("schtasks.exe", "/delete /tn PlayNowHostUpdate /f", 15000);
            Run("schtasks.exe", "/delete /tn PlayNowHostWatch /f", 15000);
            foreach (var d in new[] { dir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NAMU.LABS", "PlayNow Host") })
                if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) { try { Directory.Delete(d, true); } catch { } }
            Kit.Set("host.dir", (string)null); Refresh();
            return 0;
        }

        static bool IsAdmin() => new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);

        /// <summary>Host 폴더는 없어도 데이터 · 서비스 · 방화벽 규칙이 남았는지</summary>
        static bool Leftovers()
        {
            if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NAMU.LABS", "PlayNow Host"))) return true;
            if (Run("sc.exe", "query " + Service, 10000) == 0) return true;
            return Run("netsh.exe", "advfirewall firewall show rule name=\"PlayNow Host\"", 15000) == 0;
        }

        static int Run(string exe, string args, int ms)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() }))
                { if (!p.WaitForExit(ms)) { try { p.Kill(); } catch { } return -1; } return p.ExitCode; }
            }
            catch { return -1; }
        }
    }
}
