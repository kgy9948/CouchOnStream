// 화질 · 조작 설정 → 화면 받기 프로그램의 명령줄 옵션
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using NowKit;

namespace PlayNowStream
{
    public static class StreamOptions
    {
        // 해상도: auto = 이 화면 크기
        public static string Res { get => Kit.Get("v.res", "auto"); set => Kit.Set("v.res", value); }
        /// <summary>0 = 이 화면의 주사율</summary>
        public static int Fps { get => (int)Kit.GetNum("v.fps", 60); set => Kit.Set("v.fps", value); }
        /// <summary>Mbps, 0 = 해상도 · 프레임에 맞춰 자동</summary>
        public static double Mbps { get => Kit.GetNum("v.mbps", 0); set => Kit.Set("v.mbps", value); }
        public static string Window { get => Kit.Get("v.window", "borderless"); set => Kit.Set("v.window", value); }
        public static string Codec { get => Kit.Get("v.codec", "auto"); set => Kit.Set("v.codec", value); }
        public static string Decoder { get => Kit.Get("v.decoder", "auto"); set => Kit.Set("v.decoder", value); }
        public static bool Hdr { get => Kit.GetBool("v.hdr", false); set => Kit.Set("v.hdr", value); }
        public static bool Yuv444 { get => Kit.GetBool("v.yuv444", false); set => Kit.Set("v.yuv444", value); }
        public static bool VSync { get => Kit.GetBool("v.vsync", true); set => Kit.Set("v.vsync", value); }
        public static bool Pacing { get => Kit.GetBool("v.pacing", false); set => Kit.Set("v.pacing", value); }
        public static bool Stats { get => Kit.GetBool("v.stats", false); set => Kit.Set("v.stats", value); }
        public static bool MatchHost { get => Kit.GetBool("v.match", true); set => Kit.Set("v.match", value); }
        public static string Audio { get => Kit.Get("a.config", "stereo"); set => Kit.Set("a.config", value); }
        public static bool AudioOnHost { get => Kit.GetBool("a.host", false); set => Kit.Set("a.host", value); }
        public static bool MuteUnfocused { get => Kit.GetBool("a.mute", false); set => Kit.Set("a.mute", value); }
        /// <summary>game = 게임(마우스를 가둠) · desktop = 원격 작업(마우스가 자유롭게 드나듦)</summary>
        public static bool DesktopMouse { get => Kit.GetBool("i.desktop", false); set => Kit.Set("i.desktop", value); }
        public static string SysKeys { get => Kit.Get("i.syskeys", "fullscreen"); set => Kit.Set("i.syskeys", value); }
        public static bool MultiPad { get => Kit.GetBool("i.multi", true); set => Kit.Set("i.multi", value); }
        public static bool SwapAB { get => Kit.GetBool("i.swapab", false); set => Kit.Set("i.swapab", value); }
        public static bool PadBackground { get => Kit.GetBool("i.padbg", false); set => Kit.Set("i.padbg", value); }
        public static bool ReverseScroll { get => Kit.GetBool("i.revscroll", false); set => Kit.Set("i.revscroll", value); }
        public static bool TouchTrackpad { get => Kit.GetBool("i.trackpad", false); set => Kit.Set("i.trackpad", value); }
        public static bool Clipboard { get => Kit.GetBool("i.clipboard", true); set => Kit.Set("i.clipboard", value); }
        public static bool QuitAfter { get => Kit.GetBool("s.quit", false); set => Kit.Set("s.quit", value); }

        public static (int w, int h) Size()
        {
            if (Res != "auto" && Display.Parse(Res, out int w, out int h, out _)) return (w, h);
            var c = Display.Current; return c.W > 0 ? (c.W & ~1, c.H & ~1) : (1920, 1080);
        }
        public static int Rate() { if (Fps > 0) return Math.Min(500, Math.Max(10, Fps)); int hz = Display.Current.Hz; return hz >= 10 ? hz : 60; }

        /// <summary>자동 비트레이트 (kbps): 720p60 10 · 1080p60 20 · 1440p60 40 · 4K60 80 Mbps, 60fps 를 넘으면 완만하게</summary>
        public static int AutoKbps(int w, int h, int fps)
        {
            double px = w * (double)h;
            double[] p = { 640 * 360, 1280 * 720, 1920 * 1080, 2560 * 1440, 3840 * 2160 }, m = { 2, 10, 20, 40, 80 };
            double v = m[m.Length - 1] * px / p[p.Length - 1];
            if (px <= p[0]) v = m[0];
            else for (int i = 1; i < p.Length; i++) if (px <= p[i]) { v = m[i - 1] + (m[i] - m[i - 1]) * (px - p[i - 1]) / (p[i] - p[i - 1]); break; }
            double f = fps <= 60 ? Math.Max(0.5, fps / 60.0) : Math.Sqrt(fps / 60.0);
            return (int)Math.Round(v * f * 1000);
        }
        public static int Kbps() { var s = Size(); return Mbps > 0 ? (int)(Mbps * 1000) : AutoKbps(s.w, s.h, Rate()); }

        /// <summary>빠른 설정: 저지연 · 균형 · 고화질 · 데이터 절약</summary>
        public static readonly (string id, string ko)[] Presets = { ("balanced", "균형"), ("latency", "저지연"), ("quality", "고화질"), ("saver", "데이터 절약") };
        public static void Preset(string id)
        {
            Codec = "auto"; Decoder = "auto"; Yuv444 = false; Mbps = 0; Res = "auto"; Pacing = false; VSync = true; Fps = 60;
            if (id == "latency") { VSync = false; Fps = 0; }
            if (id == "quality") { Fps = 0; Pacing = true; var s = Size(); Mbps = Math.Min(150, Math.Round(AutoKbps(s.w, s.h, Rate()) * 1.6 / 1000)); }
            if (id == "saver") { Res = "1280x720"; Mbps = 5; }
            Kit.Set("v.preset", id);
        }

        public static string Args(bool tunnel)
        {
            var s = Size(); var a = new List<string>();
            void V(string n, string v) { a.Add("--" + n); a.Add(v); }
            void F(string n, bool on) => a.Add((on ? "--" : "--no-") + n);
            V("resolution", s.w + "x" + s.h); V("fps", Rate().ToString(CultureInfo.InvariantCulture)); V("bitrate", Kbps().ToString(CultureInfo.InvariantCulture));
            V("display-mode", Window); V("video-codec", Codec); V("video-decoder", Decoder); V("audio-config", Audio); V("capture-system-keys", SysKeys);
            F("hdr", Hdr); F("yuv444", Yuv444); F("vsync", VSync); F("frame-pacing", Pacing && VSync); F("performance-overlay", Stats); F("game-optimization", MatchHost);
            F("audio-on-host", AudioOnHost); F("mute-on-focus-loss", MuteUnfocused); F("absolute-mouse", DesktopMouse); F("multi-controller", MultiPad);
            F("swap-gamepad-buttons", SwapAB); F("background-gamepad", PadBackground); F("reverse-scroll-direction", ReverseScroll); F("touchscreen-trackpad", TouchTrackpad);
            F("quit-after", QuitAfter); F("keep-awake", true);
            if (tunnel) V("packet-size", "1024");   // 터널 틀이 붙어도 한 패킷이 쪼개지지 않게
            return string.Join(" ", a);
        }
    }
}
