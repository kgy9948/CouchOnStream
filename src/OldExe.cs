// 옛 이름의 exe (PlayNowStream.exe): 이미 설치된 Host(0.1.x)는 이 이름의 파일을 찾아 부름 (접속 때 해상도 맞추기 · 홈 열기). 그래서 지금 exe 의 사본을 옆에 둠.
//   사본은 켜지자마자 새 이름의 exe 로 넘겨준다 (Renamed.Handover). StreamOn(새 Host)만 쓰게 되면 이 파일은 없애도 됨.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace PlayNowStream
{
    static class OldExe
    {
        public const string Old = "PlayNowStream";
        public static string Path_ => Path.Combine(Kit.ExeDir, Old + ".exe");

        /// <summary>켜진 뒤 뒤에서: 아직 부르는 곳이 있으면 사본을 새 버전으로, 없으면 그대로 둠</summary>
        public static void KeepLater() { new Thread(() => { Thread.Sleep(4000); Keep(); }) { IsBackground = true, Name = "old exe" }.Start(); }

        public static void Keep()
        {
            try
            {
                string f = Path_; if (string.Equals(f, Kit.ExePath, StringComparison.OrdinalIgnoreCase)) return;
                if (!File.Exists(f) && !(HostSetup.Find().Length > 0)) return;
                if (File.Exists(f) && new FileInfo(f).Length == new FileInfo(Kit.ExePath).Length && FileVersionInfo.GetVersionInfo(f).FileVersion == FileVersionInfo.GetVersionInfo(Kit.ExePath).FileVersion) return;
                File.Copy(Kit.ExePath, f, true);
                string com = Path.Combine(Kit.ExeDir, Kit.Meta.Name + ".com"); if (File.Exists(com)) File.Copy(com, Path.ChangeExtension(f, ".com"), true);   // 터미널에서 옛 명령을 쳐도 출력이 보이게
                Kit.Log("옛 이름의 exe 를 새 버전으로: " + f);
            }
            catch (Exception ex) { Kit.Log("옛 이름의 exe: " + ex.Message); }   // 모든 사용자용 설치면 설치 프로그램 · Host 설치(관리자)가 함
        }
    }
}
