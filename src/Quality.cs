// '화질 · 소리' · '조작' 페이지 · 게임패드로 앱 다루기
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using Timer = System.Windows.Forms.Timer;

namespace PlayNowStream
{
    public sealed partial class MainForm
    {
        static TCheck Chk(string text, Func<bool> get, Action<bool> set) { var c = new TCheck(text) { Checked = get() }; c.CheckedChanged += (s, e) => { if (!_demo) set(c.Checked); }; return c; }
        static TCombo Cmb(int w, string[] ids, string[] ko, string cur, Action<string> set) { var c = new TCombo(w, ko.Select(x => (object)I18n.T(x)).ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(ids, cur)) }; c.SelectedIndexChanged += (s, e) => { if (!_demo && c.SelectedIndex >= 0) set(ids[c.SelectedIndex]); }; return c; }

        void BuildQuality(FlowLayoutPanel f)
        {
            Header(f, "화질 · 소리", "다른 PC 에 접속할 때 쓰는 설정입니다. 다음 접속부터 바뀝니다.");
            var sum = L.Text("", true); void Sum() { var s = StreamOptions.Size(); sum.Text = _demo ? "2560 × 1440 · 60 fps · 40 Mbps" : $"{s.w} × {s.h} · {StreamOptions.Rate()} fps · {StreamOptions.Kbps() / 1000.0:0.#} Mbps"; }
            var pc = new TCard("빠른 설정"); var btns = StreamOptions.Presets.Select(p => { var b = new TButton(p.ko, Kit.Get("v.preset", "balanced") == p.id ? BtnKind.Primary : BtnKind.Normal); b.Click += (s, e) => { if (!_demo) { StreamOptions.Preset(p.id); RefreshPage(); } }; return (Control)b; }).ToArray();
            Full(pc, L.Row(btns)); Full(pc, sum); Sum(); f.Controls.Add(pc);

            var v = new TCard("영상");
            var res = new List<string> { "auto", "1280x720", "1920x1080", "2560x1440", "3840x2160" }; if (!res.Contains(StreamOptions.Res)) res.Add(StreamOptions.Res); res.Add("custom");
            TCombo rc = null; rc = Cmb(260, res.ToArray(), res.Select(x => x == "auto" ? "이 화면에 맞춤" : x == "custom" ? "직접 입력…" : x.Replace("x", " × ")).ToArray(), StreamOptions.Res, x =>
            {
                if (x == "custom") { var s = Dialogs.Input(this, "해상도 (예: 1600x900)", "1600x900"); if (s != null && Display.Parse(s, out int w, out int h, out _) && w <= 7680 && h <= 4320) StreamOptions.Res = (w & ~1) + "x" + (h & ~1); RefreshPage(); return; }
                StreamOptions.Res = x; Sum();
            }); Row(v, "해상도", rc);
            var fps = new[] { "0", "30", "60", "90", "120", "144", "165", "240" }; Row(v, "프레임", Cmb(260, fps, fps.Select(x => x == "0" ? "이 화면의 주사율" : x + " fps").ToArray(), StreamOptions.Fps.ToString(), x => { StreamOptions.Fps = int.Parse(x); Sum(); }));
            var auto = Chk("해상도와 프레임에 맞춰 자동", () => StreamOptions.Mbps <= 0, on => { }); var sl = new TSlider(1, 150, 300) { Format = x => x + " Mbps", Value = StreamOptions.Mbps > 0 ? (int)StreamOptions.Mbps : Math.Min(150, StreamOptions.Kbps() / 1000), Enabled = StreamOptions.Mbps > 0 };
            auto.CheckedChanged += (s, e) => { if (_demo) return; sl.Enabled = !auto.Checked; StreamOptions.Mbps = auto.Checked ? 0 : sl.Value; Sum(); }; sl.ValueChanged += (s, e) => { if (!_demo && sl.Enabled) { StreamOptions.Mbps = sl.Value; Sum(); } };
            Row(v, "비트레이트", auto); Row(v, "", sl);
            Row(v, "창", Cmb(260, new[] { "borderless", "fullscreen", "windowed" }, new[] { "전체 화면 (테두리 없음)", "전체 화면 (독점)", "창" }, StreamOptions.Window, x => StreamOptions.Window = x));
            Full(v, Chk("화면 찢어짐 막기 (V-Sync)", () => StreamOptions.VSync, x => StreamOptions.VSync = x)); Full(v, Chk("프레임을 고르게 (움직임이 부드럽지만 조금 늦어짐)", () => StreamOptions.Pacing, x => StreamOptions.Pacing = x));
            Full(v, Chk("HDR (두 화면이 모두 HDR 일 때)", () => StreamOptions.Hdr, x => StreamOptions.Hdr = x)); Full(v, Chk("접속 중 속도 · 지연 표시", () => StreamOptions.Stats, x => StreamOptions.Stats = x));
            Full(v, Chk("그 PC 의 해상도를 이 화면에 맞추기", () => StreamOptions.MatchHost, x => StreamOptions.MatchHost = x)); f.Controls.Add(v);

            var a = new TCard("소리");
            Row(a, "채널", Cmb(260, new[] { "stereo", "5.1-surround", "7.1-surround" }, new[] { "스테레오", "5.1 채널", "7.1 채널" }, StreamOptions.Audio, x => StreamOptions.Audio = x));
            Full(a, Chk("그 PC 에서도 소리 내기", () => StreamOptions.AudioOnHost, x => StreamOptions.AudioOnHost = x)); Full(a, Chk("다른 창을 쓰는 동안 소리 끄기", () => StreamOptions.MuteUnfocused, x => StreamOptions.MuteUnfocused = x)); f.Controls.Add(a);

            var h = new TCard("고급", "문제가 있을 때만 바꾸세요");
            Row(h, "코덱", Cmb(260, new[] { "auto", "H.264", "HEVC", "AV1" }, new[] { "자동", "H.264", "HEVC (H.265)", "AV1" }, StreamOptions.Codec, x => StreamOptions.Codec = x)); Row(h, "디코더", Cmb(260, new[] { "auto", "hardware", "software" }, new[] { "자동", "그래픽 카드", "CPU" }, StreamOptions.Decoder, x => StreamOptions.Decoder = x));
            Full(h, Chk("색을 줄이지 않기 (YUV 4:4:4 · 글자가 또렷해짐 · 지원하는 PC 만)", () => StreamOptions.Yuv444, x => StreamOptions.Yuv444 = x)); f.Controls.Add(h);
        }

        void BuildInput(FlowLayoutPanel f)
        {
            Header(f, "조작", "마우스 · 키보드 · 게임패드가 그 PC 에서 어떻게 움직일지 정합니다.");
            var m = new TCard("마우스 · 키보드");
            Row(m, "마우스", Cmb(330, new[] { "game", "desktop" }, new[] { "게임용 (화면 안에 가둠)", "작업용 (자유롭게 드나듦)" }, StreamOptions.DesktopMouse ? "desktop" : "game", x => StreamOptions.DesktopMouse = x == "desktop"));
            Row(m, "Windows 키 · Alt+Tab", Cmb(330, new[] { "fullscreen", "always", "never" }, new[] { "전체 화면일 때 그 PC 로 보내기", "늘 그 PC 로 보내기", "이 PC 에서 쓰기" }, StreamOptions.SysKeys, x => StreamOptions.SysKeys = x));
            Full(m, Chk("휠 방향 뒤집기", () => StreamOptions.ReverseScroll, x => StreamOptions.ReverseScroll = x)); Full(m, Chk("터치 화면을 트랙패드처럼 쓰기", () => StreamOptions.TouchTrackpad, x => StreamOptions.TouchTrackpad = x));
            Full(m, Chk("복사한 글을 두 PC 에서 함께 쓰기", () => StreamOptions.Clipboard, x => StreamOptions.Clipboard = x)); Full(m, Sub("접속 창으로 들어갈 때 이 PC 의 글을 보내고, 나올 때 그 PC 의 글을 가져옵니다. 암호 관리자가 표시한 글은 보내지 않습니다. StreamOn · Apollo 에서, 클립보드를 허락한 기기만 됩니다.")); f.Controls.Add(m);
            var g = new TCard("게임패드");
            Full(g, Chk("게임패드 여러 개 쓰기", () => StreamOptions.MultiPad, x => StreamOptions.MultiPad = x)); Full(g, Chk("A/B · X/Y 바꾸기 (닌텐도 배치)", () => StreamOptions.SwapAB, x => StreamOptions.SwapAB = x)); Full(g, Chk("다른 창을 쓰는 동안에도 게임패드 보내기", () => StreamOptions.PadBackground, x => StreamOptions.PadBackground = x));
            Full(g, Chk("게임패드로 이 앱도 다루기 (방향 = 이동 · A = 누르기 · LB/RB = 메뉴)", () => Kit.GetBool("pad.nav", true), x => Kit.Set("pad.nav", x))); f.Controls.Add(g);
            var q = new TCard("끊겼을 때 · 끝낼 때"); Full(q, Chk("접속 중에 끊기면 알아서 다시 잇기 (자주 끊기면 화질을 한 단계씩 낮춤)", () => Again.On, x => Again.On = x)); Full(q, Chk("접속을 끝내면 그 PC 의 게임도 끝내기", () => StreamOptions.QuitAfter, x => StreamOptions.QuitAfter = x)); f.Controls.Add(q);
            var k = new TCard("접속 중 단축키");
            foreach (var (key, d) in new[] { ("Ctrl + Alt + Shift + Q", "접속 끝내기 (게임패드: Start + Select + LB + RB)"), ("Ctrl + Alt + Shift + Z", "마우스 · 키보드 잠깐 놓아주기"), ("Ctrl + Alt + Shift + X", "전체 화면 ↔ 창"), ("Ctrl + Alt + Shift + D", "최소화"), ("Ctrl + Alt + Shift + S", "속도 · 지연 표시 (게임패드: Select + LB + RB + X)"), ("Ctrl + Alt + Shift + M", "게임용 ↔ 작업용 마우스"), ("Ctrl + Alt + Shift + V", "이 PC 에 복사한 글을 그 PC 에 입력") }) Row(k, key, L.Text(d, true));
            f.Controls.Add(k);
        }
    }

    /// <summary>게임패드로 앱 다루기: 방향 = 포커스 이동 · A = 누르기 · B = 닫기 · LB/RB = 메뉴 (접속 중이거나 창이 앞에 없으면 쉼)</summary>
    sealed class PadNav : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct Pad { public ushort Buttons; public byte Lt, Rt; public short Lx, Ly, Rx, Ry; }
        [StructLayout(LayoutKind.Sequential)] struct State { public uint Packet; public Pad P; }
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")] static extern int Get(int i, out State s);
        readonly MainForm _f; readonly Timer _t = new Timer { Interval = 60 }; ushort _last; int _hold, _idle;
        public PadNav(MainForm f) { _f = f; _t.Tick += (s, e) => { try { Tick(); } catch (DllNotFoundException) { _t.Stop(); } }; _t.Start(); }
        public void Dispose() => _t.Dispose();
        void Tick()
        {
            var a = Form.ActiveForm; if (a == null || Engine.Sessions.Count > 0 || !Kit.GetBool("pad.nav", true)) { _last = 0xFFFF; return; }
            if (_idle > 0) { _idle--; return; }
            ushort b = 0; bool any = false;
            for (int i = 0; i < 4; i++) if (Get(i, out var s) == 0) { any = true; b |= s.P.Buttons; if (s.P.Ly > 18000) b |= 1; if (s.P.Ly < -18000) b |= 2; if (s.P.Lx < -18000) b |= 4; if (s.P.Lx > 18000) b |= 8; }
            if (!any) { _idle = 40; _last = 0xFFFF; return; }   // 패드가 없으면 2.4초마다만 봄
            ushort now = (ushort)(b & ~_last); if ((b & 15) != 0 && b == _last) { if (++_hold > 7) { now = (ushort)(b & 15); _hold = 5; } } else _hold = 0; _last = b;
            if (now == 0) return;
            if ((now & 0x100) != 0) Page(-1); else if ((now & 0x200) != 0) Page(1);
            else if ((now & 0x1000) != 0) Press(a); else if ((now & 0x2000) != 0 && a != _f) a.Close();
            else if ((now & 1) != 0) Move(a, 0, -1); else if ((now & 2) != 0) Move(a, 0, 1); else if ((now & 4) != 0) Move(a, -1, 0); else if ((now & 8) != 0) Move(a, 1, 0);
        }
        void Page(int d) { var k = _f.NavKeys(); int i = k.IndexOf(_f.Page); _f.ShowPage(k[(i + d + k.Count) % k.Count]); }
        static Control Leaf(Control c) { while (c is ContainerControl cc && cc.ActiveControl != null) c = cc.ActiveControl; return c; }
        static void Press(Form a) { var c = Leaf(a); if (c == null) return; if (c is IButtonControl bc) bc.PerformClick(); else SendKeys.Send(c is TCheck ? " " : "{ENTER}"); }
        /// <summary>그 방향으로 가장 가까운 단추 · 칸</summary>
        static void Move(Form a, int dx, int dy)
        {
            var all = new List<Control>(); void Walk(Control p) { foreach (Control c in p.Controls) { if (!c.Visible || !c.Enabled) continue; if (c is TButton || c is TCheck || c is TCombo || c is TSlider || c is TInput || c is AppTile) all.Add(c); else Walk(c); } }
            Walk(a); if (all.Count == 0) return; var cur = Leaf(a); if (cur?.Parent is TInput ti) cur = ti;
            Rectangle R(Control c) => c.RectangleToScreen(c.ClientRectangle); if (cur == null || !all.Contains(cur)) { Go(all[0]); return; }
            var r = R(cur); var o = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); Control best = null; double bd = double.MaxValue;
            foreach (var c in all) { if (c == cur) continue; var q = R(c); int x = q.X + q.Width / 2 - o.X, y = q.Y + q.Height / 2 - o.Y; int along = dx != 0 ? x * dx : y * dy; if (along <= 4) continue; double d = along + 2.2 * Math.Abs(dx != 0 ? y : x); if (d < bd) { bd = d; best = c; } }
            if (best != null) Go(best);
        }
        static void Go(Control c) { if (c is TInput t) t.Box.Focus(); else c.Focus(); for (var p = c.Parent; p != null; p = p.Parent) if (p is ScrollableControl s && s.AutoScroll) { s.ScrollControlIntoView(c); break; } }
    }
}
