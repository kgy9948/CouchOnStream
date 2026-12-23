// 화면 해상도: 원격 기기 화면에 맞추기 · 원래대로 (Windows 설정에 저장하지 않고 바로 바꿈 → 원래대로 = 저장된 해상도)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using NowKit;

namespace PlayNowStream
{
    public static class Display
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string dev, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);

        public struct Mode : IEquatable<Mode>
        {
            public int W, H, Hz;
            public override string ToString() => $"{W}×{H} · {Hz}Hz";
            public bool Equals(Mode o) => W == o.W && H == o.H && Hz == o.Hz;
            public override bool Equals(object o) => o is Mode m && Equals(m);
            public override int GetHashCode() => (W * 397) ^ (H * 31) ^ Hz;
        }

        static string Primary => System.Windows.Forms.Screen.PrimaryScreen.DeviceName;
        static DEVMODE New() => new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

        public static Mode Current
        {
            get { var d = New(); EnumDisplaySettings(Primary, -1, ref d); return new Mode { W = d.dmPelsWidth, H = d.dmPelsHeight, Hz = d.dmDisplayFrequency }; }
        }

        /// <summary>모니터가 지원하는 해상도 (큰 것부터, 32비트 색만)</summary>
        public static List<Mode> Modes()
        {
            var set = new HashSet<Mode>(); var d = New();
            for (int i = 0; EnumDisplaySettings(Primary, i, ref d); i++)
                if (d.dmBitsPerPel >= 32 && d.dmPelsWidth >= 640 && d.dmPelsHeight >= 480 && d.dmDisplayFlags == 0) set.Add(new Mode { W = d.dmPelsWidth, H = d.dmPelsHeight, Hz = d.dmDisplayFrequency });
            return set.OrderByDescending(m => m.W * m.H).ThenByDescending(m => m.Hz).ToList();
        }

        /// <summary>휴대용 기기 화면 (예시 기기)</summary>
        public static readonly (int w, int h, string ko, string en)[] Handhelds =
        {
            (1920, 1080, "AYN Odin 2 · Retroid Pocket 5 · 1080p 기기", "AYN Odin 2 · Retroid Pocket 5 · 1080p devices"),
            (1280, 800, "Steam Deck · 16:10 기기", "Steam Deck · 16:10 devices"),
            (1280, 720, "AYN Odin 2 Mini · 720p 기기", "AYN Odin 2 Mini · 720p devices"),
            (640, 480, "Anbernic RG35XX · RG405M · 4:3 기기", "Anbernic RG35XX · RG405M · 4:3 devices"),
        };
        public static string DeviceHint(int w, int h)
        {
            var x = Handhelds.FirstOrDefault(d => d.w == w && d.h == h);
            return x.ko == null ? "" : I18n.En ? x.en : x.ko;
        }

        public static bool Changed { get => Kit.GetBool("display.changed", false); private set => Kit.Set("display.changed", value); }
        public static bool RestoreAfterRemote { get => Kit.GetBool("display.restore", true); set => Kit.Set("display.restore", value); }
        /// <summary>스트리밍이 맞춘 해상도 (게임이 끝나면 지움). 연결이 끊겨 원래대로 돌렸다가 다시 연결하면 다시 맞춤</summary>
        public static string StreamMode { get => Kit.Get("display.stream", ""); set => Kit.Set("display.stream", value); }

        /// <summary>가장 가까운 지원 해상도를 고름: 같은 크기 → 같은 비율에서 가까운 크기. 주사율은 요청에 가장 가까운 것</summary>
        public static Mode? Best(int w, int h, int hz)
        {
            var all = Modes(); if (all.Count == 0) return null;
            var same = all.Where(m => m.W == w && m.H == h).ToList();
            if (same.Count == 0)
            {
                double ar = (double)w / h;
                var cand = all.Where(m => Math.Abs((double)m.W / m.H - ar) < 0.02).ToList();
                if (cand.Count == 0) cand = all;
                var size = cand.OrderBy(m => Math.Abs(m.W * m.H - w * h)).First();
                same = all.Where(m => m.W == size.W && m.H == size.H).ToList();
            }
            int want = hz > 0 ? hz : Current.Hz;
            return same.OrderBy(m => Math.Abs(m.Hz - want)).ThenByDescending(m => m.Hz).First();
        }

        /// <summary>바꾸기. 오류 문자열 또는 null</summary>
        public static string Set(Mode m)
        {
            var d = New(); EnumDisplaySettings(Primary, -1, ref d);
            d.dmPelsWidth = m.W; d.dmPelsHeight = m.H; d.dmDisplayFrequency = m.Hz;
            d.dmFields = 0x80000 | 0x100000 | 0x400000;   // 폭 · 높이 · 주사율
            int r = ChangeDisplaySettingsEx(Primary, ref d, IntPtr.Zero, 0, IntPtr.Zero);   // 0 = 저장 안 함 (다시 켜면 원래대로)
            if (r != 0) return I18n.F("해상도를 바꾸지 못했습니다 (코드 {0})", r);
            Changed = true; Kit.Log("해상도 → " + m);
            return null;
        }

        public static void Restore()
        {
            ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero);
            Changed = false; Kit.Log("해상도 원래대로");
        }

        /// <summary>"1920x1080", "1920x1080@60", "restore" 해석</summary>
        public static bool Parse(string s, out int w, out int h, out int hz)
        {
            w = h = hz = 0; s = (s ?? "").Trim().ToLowerInvariant().Replace('×', 'x');
            var at = s.Split('@'); var wh = at[0].Split('x');
            if (wh.Length != 2 || !int.TryParse(wh[0], out w) || !int.TryParse(wh[1], out h) || w < 320 || h < 240) return false;
            if (at.Length > 1)   // "60" or "59.940" (Apollo reports fps with decimals)
                hz = double.TryParse(at[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double f) ? (int)Math.Round(f) : 0;
            return true;
        }

        /// <summary>지금 해상도에서 고를 수 있는 주사율 (큰 것부터)</summary>
        public static List<int> Rates()
        {
            var c = Current;
            return Modes().Where(m => m.W == c.W && m.H == c.H).Select(m => m.Hz).Distinct().OrderByDescending(x => x).ToList();
        }
    }
}
