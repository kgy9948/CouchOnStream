using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using NowKit;
using NowKit.UI;
using Timer = System.Windows.Forms.Timer;

namespace PlayNowStream
{
    /// <summary>둥근 판 (카드 바탕)</summary>
    class Tile : Panel
    {
        public bool Hot, Sel;
        public Tile() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = T.Cur.Surface; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; g.Clear(Parent?.BackColor ?? t.Window); Theme.HQ(g);
            using (var p = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), T.Dpi(12)))
            {
                using (var b = new SolidBrush(t.Surface)) g.FillPath(b, p);
                using (var pen = new Pen(Sel ? t.Accent : Hot ? Kit.Mix(t.Border, t.Accent, 0.5) : t.Border, Sel ? T.Dpi(2) : 1)) g.DrawPath(pen, p);
            }
        }
    }

    /// <summary>PC 한 대: 이름 · 상태 · 접속 단추. 상태가 바뀌면 글자만 바꿈 (다시 만들지 않음)</summary>
    sealed class PcTile : Tile
    {
        public readonly Pc Pc; public readonly TButton Go, Apps, More; string _state = "", _route = ""; Color _dot;
        public PcTile(Pc pc)
        {
            Pc = pc; Size = new Size(T.Dpi(I18n.En ? 352 : 318), T.Dpi(148)); Margin = new Padding(0, 0, T.Dpi(14), T.Dpi(14));
            Go = new TButton("접속", BtnKind.Primary, "\uE768"); Apps = new TButton("앱 · 게임", BtnKind.Normal, "\uE7FC"); More = new TButton("", BtnKind.Ghost, "\uE712") { AccessibleName = "더 보기" };
            Controls.Add(Go); Controls.Add(Apps); Controls.Add(More);
            foreach (Control c in Controls) { c.GotFocus += (s, e) => { Sel = true; Invalidate(); }; c.LostFocus += (s, e) => { Sel = false; Invalidate(); }; }
            Sync();
        }
        public void Sync()
        {
            var t = T.Cur; var p = Pc;
            string st = PcText.State(p), rt = p.Game != 0 && p.RunningApp.Length > 0 ? I18n.F("실행 중: {0}", p.RunningApp) : PcText.Route(p);
            var ses = Engine.Sessions.FirstOrDefault(s => s.Pc == p); if (ses != null) rt = ses.Connected ? I18n.F("접속 중: {0}", ses.App) : I18n.T("접속하는 중…");
            int again = ses == null ? Again.Trying(p) : 0; if (again > 0) rt = I18n.F("다시 잇는 중… {0}/{1}", again, Again.Waits.Length);
            var dot = p.State == PcState.Online ? t.Good : p.State == PcState.Outside ? t.Accent : p.State == PcState.Unknown ? t.SubText : t.Border;
            Go.Text = I18n.T(again > 0 ? "그만" : ses != null ? "끊기" : p.State == PcState.Offline ? "PC 켜기" : p.State == PcState.Online && !p.Paired ? "PIN 연결" : p.Game != 0 ? "이어서" : "접속");
            Go.Enabled = again > 0 || p.State != PcState.Offline || p.Mac.Length > 0;
            Apps.Enabled = p.Paired && p.State != PcState.Offline && ses == null;
            if (st != _state || rt != _route || dot != _dot) { _state = st; _route = rt; _dot = dot; Invalidate(); }
            PerformLayout();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (Go == null) return;
            int y = Height - T.Dpi(16) - Go.Height, x = T.Dpi(18);
            Go.Location = new Point(x, y); Apps.Location = new Point(Go.Right + T.Dpi(8), y); More.Location = new Point(Width - T.Dpi(12) - More.Width, y);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); int x = T.Dpi(18), y = T.Dpi(18);
            using (var f = new Font("Segoe MDL2 Assets", T.Pt(20))) TextRenderer.DrawText(g, "\uE7F4", f, new Point(x - T.Dpi(2), y), Pc.State == PcState.Offline ? t.SubText : t.Accent, TextFormatFlags.NoPadding);
            int tx = x + T.Dpi(42); var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Pc.Name.Length > 0 ? Pc.Name : Pc.Address, t.CardTitle, new Rectangle(tx, y - T.Dpi(2), Width - tx - T.Dpi(14), T.Fh(24)), t.Text, flags);
            int sy = y + T.Fh(25);
            using (var b = new SolidBrush(_dot)) g.FillEllipse(b, tx, sy + T.Fh(5), T.Dpi(9), T.Dpi(9));
            TextRenderer.DrawText(g, _state, t.Font, new Rectangle(tx + T.Dpi(15), sy, Width - tx - T.Dpi(29), T.Fh(20)), t.SubText, flags);
            TextRenderer.DrawText(g, _route, t.Small, new Rectangle(tx, sy + T.Fh(22), Width - tx - T.Dpi(14), T.Fh(18)), t.SubText, flags);
        }
    }

    /// <summary>앱 · 게임 한 개 (그림 + 이름)</summary>
    sealed class AppTile : Tile
    {
        public readonly PcApp App; Image _img; readonly bool _running;
        public AppTile(PcApp a, bool running)
        {
            App = a; _running = running; Size = new Size(T.Dpi(132), T.Dpi(214)); Margin = new Padding(0, 0, T.Dpi(12), T.Dpi(12)); Cursor = Cursors.Hand; TabStop = true; SetStyle(ControlStyles.Selectable, true); AccessibleName = a.Name; AccessibleRole = AccessibleRole.PushButton;
        }
        public void Art(string file) { try { using (var fs = File.OpenRead(file)) using (var i = Image.FromStream(fs)) { var old = _img; _img = new Bitmap(i); old?.Dispose(); } Invalidate(); } catch { } }
        protected override void OnMouseEnter(EventArgs e) { Hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Sel = true; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Sel = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Enter || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = e.SuppressKeyPress = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var t = T.Cur; var g = e.Graphics; Theme.HQ(g); int m = T.Dpi(8); var r = new Rectangle(m, m, Width - 2 * m, (Width - 2 * m) * 4 / 3);
            using (var p = Theme.RoundRect(r, T.Dpi(8)))
            {
                using (var b = new SolidBrush(t.Surface2)) g.FillPath(b, p);
                if (_img != null) { g.SetClip(p); double k = Math.Max(r.Width / (double)_img.Width, r.Height / (double)_img.Height); int w = (int)Math.Ceiling(_img.Width * k), h = (int)Math.Ceiling(_img.Height * k); g.DrawImage(_img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h); g.ResetClip(); }
                else using (var f = new Font("Segoe MDL2 Assets", T.Pt(24))) TextRenderer.DrawText(g, "\uE7FC", f, r, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var tr = new Rectangle(m, r.Bottom + T.Dpi(6), Width - 2 * m, Height - r.Bottom - T.Dpi(8));
            TextRenderer.DrawText(g, (_running ? "▶ " : "") + App.Name, t.Small, tr, _running ? t.Accent : t.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        protected override void Dispose(bool d) { if (d) _img?.Dispose(); base.Dispose(d); }
    }

    public sealed partial class MainForm : KitForm
    {
        static NotifyIcon _tray; static bool _exit, _demo;
        static Timer _tick;
        public static void Demo()
        {
            _demo = true;
            Pc P(string n, PcState s, bool paired, string addr) => new Pc { Name = n, State = s, Paired = paired, Cert = paired ? "x" : "", Address = addr, Active = s == PcState.Online ? addr : "", Uuid = n, Mac = "02:00:00:00:00:01" };
            _demoPcs = new List<Pc> { P(I18n.T("거실 게임 PC"), PcState.Online, true, "192.168.0.10"), P(I18n.T("작업실 PC"), PcState.Online, false, "192.168.0.21"), P(I18n.T("회사 PC"), PcState.Outside, true, ""), P(I18n.T("노트북"), PcState.Offline, true, "192.168.0.34") };
            _demoPcs[0].Apps = new[] { "Desktop", "Steam Big Picture", "Forest Quest", "Sky Racer", "Pixel Farm" }.Select((x, i) => new PcApp { Id = i + 1, Name = x }).ToList();
            _demoPcs[0].Game = 3;
        }
        static List<Pc> _demoPcs = new List<Pc>();
        static List<Pc> List => _demo ? _demoPcs : Pcs.All;

        public MainForm() : base(1080, 740)
        {
            Hub.Ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            AddPage("connect", "접속", "\uE7F4", BuildConnect);
            AddPage("share", "이 PC 공유", "\uE72D", BuildShare);
            AddPage("quality", "화질 · 소리", "\uE7F8", BuildQuality);
            AddPage("input", "조작", "\uE7FC", BuildInput);
            ExtraSettings = BuildMore;
            AddSettingsPage();
            Pcs.Changed += SyncTiles; Engine.Changed += SyncTiles; P2p.P2pHost.Changed += OnP2p;
            FormClosed += (s, e) => { Pcs.Changed -= SyncTiles; Engine.Changed -= SyncTiles; P2p.P2pHost.Changed -= OnP2p; _pad?.Dispose(); };
            if (DevShot.On) return;
            SetupTray();
            if (Program.StartHidden) { Program.StartHidden = false; NoFlicker.HideAtStart(this); }
            else if (!Kit.GetBool("firstrun.done", false)) Shown += (s, e) => BeginInvoke(new Action(() => { if (!IsDisposed && !Kit.GetBool("firstrun.done", false)) FirstRun(); }));
            _pad = new PadNav(this);
            Once();
        }
        readonly PadNav _pad;

        // ── 앱에 하나만: 상태 확인 · PIN 요청 지켜보기 · P2P ──
        static bool _once;
        static void Once()
        {
            if (_once) return; _once = true;
            HostLink.PinWanted += () => Main?.AskPin();
            WebLock.Notice += s => _tray?.ShowBalloonTip(6000, "CouchOn Stream", s, ToolTipIcon.Warning);
            Again.Notice += (p, s) => _tray?.ShowBalloonTip(3000, p.Name, s, ToolTipIcon.None); Guests.Start();
            HostLink.StartWatch(); HostUpdate.AutoCheck();
            if (P2p.P2pHost.On) P2p.P2pHost.Start();
            int n = 0;
            _tick = new Timer { Interval = 1000 };
            _tick.Tick += (s, e) =>
            {
                var m = Main; bool see = m != null && m.Visible && m.WindowState != FormWindowState.Minimized;
                if (see && m.Page == "connect" && n % 5 == 0) { var _ = Pcs.CheckAll(); }
                if (see && m.Page == "connect" && n % 60 == 0 && Kit.GetBool("find.auto", true)) { var _ = Pcs.Discover(); }
                if (n % 2 == 0) HostTick(see ? m : null);
                n++;
            };
            _tick.Start();
        }
        static string _hostSig = "";
        /// <summary>이 PC 를 보는 기기가 끊기면 해상도를 되돌리고, 다시 이으면 다시 맞춤 · 공유 페이지 갱신</summary>
        static void HostTick(MainForm m)
        {
            var h = Remote.HostInfo();
            if (h.dir.Length > 0 && h.running && !HostSetup.Shared)
            {
                if (h.state != "streaming" && Display.Changed) Display.Restore();
                else if (h.state == "streaming" && Display.StreamMode is string sm && sm.Length > 0 && !Display.Changed && Kit.GetBool("host.match", true) && Display.Parse(sm, out int w, out int hh, out int hz)) { var b = Display.Best(w, hh, hz); if (b != null && !b.Value.Equals(Display.Current)) Display.Set(b.Value); }
            }
            var sig = h.dir + h.running + h.state + HostLink.PairingWaiting;
            if (sig == _hostSig) return; _hostSig = sig;
            SyncTray();
            if (m != null && m.Page == "share") m.RefreshSoon();
        }
        void OnP2p() { if (Page == "share") RefreshSoon(); }

        static MainForm Main => Application.OpenForms.OfType<MainForm>().FirstOrDefault(f => !f.IsDisposed);
        public static void ShowMain() { var f = Main; if (f == null) return; f.Show(); if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal; f.Activate(); }

        // ── 알림 영역 ──
        static bool KeepTray => Kit.GetBool("tray", true) && (Remote.HostInfo().dir.Length > 0 || P2p.P2pHost.On || Engine.Sessions.Count > 0);
        static void SyncTray() { if (_tray != null) _tray.Visible = KeepTray || Main?.Visible == false; }
        void SetupTray()
        {
            if (_tray != null) { SyncTray(); return; }
            _tray = new NotifyIcon { Icon = Icon, Text = "CouchOn Stream", Visible = false };
            NoFlicker.KeepTrayIcon(_tray);
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
            m.Opening += (s, e) =>
            {
                m.Items.Clear(); m.Items.Add(I18n.T("열기"), null, (a, b) => ShowMain());
                foreach (var p in List.Where(x => x.Known).Take(6)) { var pc = p; m.Items.Add(I18n.F("{0} 에 접속", p.Name), null, (a, b) => { ShowMain(); Main?.Connect(pc, null); }); }
                if (Remote.HostInfo().running) m.Items.Add(I18n.T("기기 연결 (PIN)"), null, (a, b) => Main?.AskPin());
                m.Items.Add(new ToolStripSeparator());
                m.Items.Add(I18n.T("끝내기"), null, (a, b) => Quit()); e.Cancel = false;
            };
            m.Items.Add("-");
            _tray.ContextMenuStrip = m; _tray.DoubleClick += (s, e) => ShowMain(); _tray.BalloonTipClicked += (s, e) => ShowMain();
            SyncTray();
        }
        static void Quit() { _exit = true; if (_tray != null) _tray.Visible = false; foreach (Form f in Application.OpenForms.Cast<Form>().ToList()) f.Close(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exit && !Rebuilding && !DevShot.On && e.CloseReason == CloseReason.UserClosing && KeepTray)
            {
                e.Cancel = true; Hide(); _tray.Visible = true;
                if (!Kit.GetBool("tray.told", false)) { Kit.Set("tray.told", true); _tray.ShowBalloonTip(4000, "CouchOn Stream", I18n.T("알림 영역에서 계속 기다립니다. 기기가 연결을 요청하면 PIN 창을 띄웁니다."), ToolTipIcon.Info); }
            }
            base.OnFormClosing(e);
        }
        public override string UpdateBlock => Engine.Sessions.Count > 0 ? I18n.T("다른 PC 에 접속해 있습니다. 끝낸 뒤 업데이트하세요.") : null;

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool AutoRun
        {
            get { try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue("CouchOnStream") != null; } catch { return false; } }
            set { try { using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) { if (value) k.SetValue("CouchOnStream", "\"" + Kit.ExePath + "\" --tray"); else k.DeleteValue("CouchOnStream", false); } } catch (Exception ex) { Kit.Log("자동 실행 설정 실패: " + ex.Message); } }
        }

        // ── 접속 ──
        FlowLayoutPanel _grid; Label _hint;
        void BuildConnect(FlowLayoutPanel f)
        {
            Header(f, "접속", "다른 PC 의 게임과 화면을 여기서 씁니다. 그 PC 에 CouchOn Stream(또는 StreamOn · Sunshine · Apollo)이 있으면 됩니다.");
            var add = new TButton("PC 추가", BtnKind.Primary, "\uE710"); add.Click += async (s, e) => await AddPc();
            var find = new TButton("다시 찾기", BtnKind.Normal, "\uE721"); find.Click += async (s, e) => { find.Enabled = false; _hint.Text = I18n.T("같은 네트워크에서 찾는 중…"); int n = _demo ? 0 : await Pcs.Discover(); await Pcs.CheckAll(); if (IsDisposed || find.IsDisposed) return; find.Enabled = true; _hint.Text = n > 0 ? I18n.F("PC {0}대를 새로 찾았습니다", n) : I18n.T("새로 찾은 PC 가 없습니다"); };
            _hint = L.Text("", true); var row = L.Row(add, find, _hint); row.Margin = new Padding(0, 0, 0, T.Dpi(14)); f.Controls.Add(row);
            _grid = new FlowLayoutPanel { Tag = "full", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, BackColor = T.Cur.Window, Margin = Padding.Empty };
            f.Controls.Add(_grid); FillGrid();
        }
        void FillGrid()
        {
            var g = _grid; if (g == null || g.IsDisposed) return;
            g.SuspendLayout();
            foreach (Control c in g.Controls.Cast<Control>().ToList()) { g.Controls.Remove(c); c.Dispose(); }
            foreach (var p in List) g.Controls.Add(MakeTile(p));
            if (List.Count == 0) g.Controls.Add(Empty());
            g.ResumeLayout(true);
        }
        Control Empty()
        {
            var c = new TCard("아직 PC 가 없습니다", null) { Margin = Padding.Empty }; c.SetWidth(T.Dpi(640));
            Full(c, L.Text("1. 게임이 있는 PC 에 CouchOn Stream 을 설치하고 '이 PC 공유' 를 켜세요.", false, 580));
            Full(c, L.Text("2. 같은 네트워크면 여기에 저절로 나타납니다. 처음 한 번만 PIN 으로 연결합니다.", false, 580));
            Full(c, L.Text("3. 밖에 있는 PC 는 'PC 추가' 에 그 PC 의 연결 코드를 넣으세요.", false, 580));
            return c;
        }
        PcTile MakeTile(Pc p)
        {
            var t = new PcTile(p);
            t.Go.Click += (s, e) => { var ses = Engine.Sessions.FirstOrDefault(x => x.Pc == p); bool again = Again.Trying(p) > 0; if (!_demo) Again.Forget(p); if (ses != null) ses.Close(); else if (again) Pcs.Fire(); else if (!_demo) Connect(p, null); };
            t.Apps.Click += (s, e) => PickApp(p);
            t.More.Click += (s, e) => PcMenu(p).Show(t.More, new Point(0, t.More.Height));
            return t;
        }
        /// <summary>목록이 그대로면 글자만, PC 가 늘거나 줄었으면 칸을 다시 놓음</summary>
        void SyncTiles()
        {
            if (IsDisposed) return; SyncTray();
            if (Page != "connect" || _grid == null || _grid.IsDisposed) return;
            var tiles = _grid.Controls.OfType<PcTile>().ToList(); var now = List;
            if (tiles.Count == now.Count && tiles.Count > 0 && tiles.Zip(now, (a, b) => a.Pc == b).All(x => x)) foreach (var t in tiles) t.Sync();
            else if (tiles.Count > 0 || now.Count > 0) NoFlicker.Freeze(Content, FillGrid, this);
        }

        async Task AddPc()
        {
            var s = Dialogs.Input(this, I18n.T("PC 의 주소(예: 192.168.0.10)나 연결 코드를 넣으세요.\n\n연결 코드는 그 PC 의 CouchOn Stream › 이 PC 공유 › 밖에서 연결 에 있습니다."), "", I18n.T("PC 추가"));
            if (string.IsNullOrWhiteSpace(s) || _demo) return;
            _hint.Text = I18n.T("찾는 중…");
            try { var p = await PcText.FromInput(s); if (!_hint.IsDisposed) _hint.Text = I18n.F("추가했습니다: {0}", p.Name); }
            catch (Exception ex) { if (!_hint.IsDisposed) _hint.Text = ""; Dialogs.Error(this, ex.GetBaseException().Message); }
        }

        ContextMenuStrip PcMenu(Pc p)
        {
            var m = new ContextMenuStrip { Renderer = new TMenuRenderer() };
            ToolStripMenuItem I(string text, Action a, bool on = true, bool check = false) { var i = new ToolStripMenuItem(I18n.T(text)) { Enabled = on, Checked = check }; i.Click += (s, e) => { if (!_demo) a(); }; m.Items.Add(i); return i; }
            I("앱 · 게임 고르기", () => PickApp(p), p.Paired);
            I("실행 중인 앱 끝내기", async () => { if (!Dialogs.Confirm(this, I18n.F("{0} 에서 실행 중인 {1} 을(를) 끝냅니다. 저장하지 않은 내용은 사라집니다.", p.Name, p.RunningApp.Length > 0 ? p.RunningApp : I18n.T("앱")), "끝내기", "취소", true)) return; var err = await Pcs.Quit(p); if (err != null) Dialogs.Error(this, err); }, p.State == PcState.Online && p.Game != 0);
            I("켜기 (Wake-on-LAN)", () => Wake(p), p.State != PcState.Online && p.Mac.Length > 0);
            m.Items.Add(new ToolStripSeparator());
            I("가상 화면으로 접속", () => { p.VirtualDisplay = !p.VirtualDisplay; Pcs.Save(); }, p.CanVirtualDisplay || p.VirtualDisplay, p.VirtualDisplay).ToolTipText = I18n.T("그 PC 의 모니터 대신 이 화면에 맞춘 가상 모니터를 만들어 씁니다 (StreamOn · Apollo)");
            var sc = new ToolStripMenuItem(I18n.T("그 PC 의 글자 크기")) { Enabled = p.VirtualDisplay }; foreach (var v in new[] { 100, 125, 150, 175, 200 }) { int k = v; var i = new ToolStripMenuItem(v + "%") { Checked = p.Scale == v }; i.Click += (s, e) => { p.Scale = k; Pcs.Save(); }; sc.DropDownItems.Add(i); }
            m.Items.Add(sc);
            var ql = new ToolStripMenuItem(I18n.T("이 PC 의 화질"));
            foreach (var x in new[] { (id: "", ko: "공통 설정") }.Concat(StreamOptions.Presets)) { var y = x; var i = new ToolStripMenuItem(I18n.T(x.ko)) { Checked = p.Preset == x.id }; i.Click += (s, e) => { if (!_demo) { p.Preset = y.id; Pcs.Save(); } }; ql.DropDownItems.Add(i); }
            m.Items.Add(ql);
            I("길 재 보기", () => Measure(p), p.State == PcState.Online);
            I("밖에서 연결할 코드…", () => EditCode(p));
            m.Items.Add(new ToolStripSeparator());
            I("이름 바꾸기", () => { var n = Dialogs.Input(this, I18n.T("이 PC 를 부를 이름"), p.Name); if (!string.IsNullOrWhiteSpace(n)) { p.Name = n.Trim(); Pcs.Save(); Pcs.Fire(); _grid?.Controls.OfType<PcTile>().FirstOrDefault(t => t.Pc == p)?.Invalidate(); } });
            I("다시 PIN 연결", async () => { if (await Reach(p)) DoPair(p); }, p.State != PcState.Offline);
            I("자세히", () => Details(p));
            I("목록에서 지우기", () => { if (Dialogs.Confirm(this, I18n.F("{0} 을(를) 목록에서 지웁니다. 다시 쓰려면 PC 추가로 넣고 PIN 으로 연결하세요.", p.Name), "지우기", "취소", true)) { Pcs.Hide(p.Uuid, true); Pcs.Remove(p); } });
            m.Closed += (s, e) => BeginInvoke(new Action(m.Dispose));
            return m;
        }
        void EditCode(Pc p)
        {
            var s = Dialogs.Input(this, I18n.T("집 밖에서도 이 PC 에 접속하려면 그 PC 의 연결 코드를 넣으세요 (이 PC 공유 › 밖에서 연결). 비우면 지웁니다."), p.Code, I18n.T("밖에서 연결할 코드"));
            if (s == null) return; var c = s.Trim().Length == 0 ? "" : P2p.Code.Normalize(s);
            if (c == null) { Dialogs.Error(this, I18n.T("연결 코드가 맞지 않습니다")); return; }
            if (p.Code.Length > 0) P2p.P2pClient.Close(p.Code);
            p.Code = c; p.PresenceAt = DateTime.MinValue; Pcs.Save(); var _ = Pcs.Check(p);
        }
        /// <summary>왕복 시간 · 흔들림을 재고 어울리는 빠른 설정을 권함</summary>
        void Measure(Pc p)
        {
            PathCheck.Result r = null;
            Dialogs.Progress(this, I18n.F("{0} 까지 재는 중", p.Name), async (rep, ct) => { try { r = await PathCheck.Run(p, x => rep(x, I18n.T("신호를 30번 주고받습니다")), ct); } catch (OperationCanceledException) { } });
            if (r == null) return; if (!r.Ok) { Dialogs.Error(this, PathCheck.Text(r)); return; }
            var name = I18n.T(StreamOptions.Presets.First(x => x.id == r.Preset).ko);
            if (Dialogs.Confirm(this, PathCheck.Text(r) + "\n\n" + I18n.F("이 길에는 '{0}' 이(가) 어울립니다. 이 PC 에 접속할 때만 쓸까요? 속도는 재지 않았으니 화면이 끊기면 '데이터 절약' 으로 바꾸세요.", name), I18n.F("'{0}' 쓰기", name), "그대로 두기", false, p.Name)) { p.Preset = r.Preset; Pcs.Save(); }
        }
        void Details(Pc p)
        {
            var kind = p.Kind == "playnow" ? "StreamOn" : p.Kind == "nvidia" ? "NVIDIA GeForce Experience" : p.Kind.Length > 0 ? "Sunshine · Apollo" : "-";
            Dialogs.Info(this, string.Join("\n", I18n.F("상태: {0}", PcText.State(p)), I18n.F("연결: {0}", PcText.Route(p).Length > 0 ? PcText.Route(p) : "-"), I18n.F("주소: {0}", p.Address.Length > 0 ? p.Address + ":" + p.Port : "-"), I18n.F("서버: {0}", kind),
                I18n.F("가상 화면: {0}", I18n.T(p.CanVirtualDisplay ? "쓸 수 있음" : "없음")), I18n.F("MAC: {0}", p.Mac.Length > 0 ? p.Mac : "-")), p.Name);
        }

        // ── 접속하기: 켜기 → 길 찾기 → PIN → 앱 → 화면 ──
        /// <summary>그 PC 에 닿게 함 (밖이면 터널, 꺼져 있으면 깨우기). 닿으면 true</summary>
        async Task<bool> Reach(Pc p)
        {
            await Pcs.Check(p);
            if (p.State == PcState.Outside)
            {
                string err = null;
                Dialogs.Progress(this, I18n.F("{0} 에 연결", p.Name), async (rep, ct) =>
                {
                    rep(-1, I18n.T("인터넷 너머의 PC 로 가는 길을 찾는 중…"));
                    try { await P2p.P2pClient.Ensure(p.Code, Engine.DeviceName, ct); rep(0.8, I18n.T("확인하는 중…")); await Pcs.Check(p); } catch (OperationCanceledException) { err = ""; } catch (Exception ex) { err = ex.GetBaseException().Message; }
                });
                if (p.State != PcState.Online) { if (err != "") Dialogs.Error(this, err ?? I18n.T("그 PC 에 연결할 수 없습니다")); return false; }
            }
            if (p.State == PcState.Offline) return p.Mac.Length > 0 && Wake(p);
            return p.State == PcState.Online;
        }
        /// <summary>깨우고 최대 90초 기다림</summary>
        bool Wake(Pc p)
        {
            if (!Pcs.Wake(p)) { Dialogs.Error(this, I18n.T("이 PC 의 MAC 주소를 아직 모릅니다. 켜져 있을 때 한 번 접속하면 기억합니다.")); return false; }
            Dialogs.Progress(this, I18n.F("{0} 켜는 중", p.Name), async (rep, ct) =>
            {
                for (int i = 0; i < 45 && p.State != PcState.Online && !ct.IsCancellationRequested; i++)
                { rep(i / 45.0, I18n.T("깨우는 신호를 보내고 켜지기를 기다립니다. 그 PC 의 BIOS 와 네트워크 카드에서 Wake-on-LAN 이 켜져 있어야 합니다.")); if (i % 5 == 0) Pcs.Wake(p); await Task.Delay(2000, ct).ContinueWith(_ => { }); await Pcs.Check(p); }
            });
            return p.State == PcState.Online;
        }
        bool DoPair(Pc p)
        {
            var pin = Pcs.NewPin(); string err = null; bool done = false;
            Dialogs.Custom(this, I18n.F("{0} 와(과) 처음 연결", p.Name), I18n.T("그 PC 에 이 숫자를 넣으세요. CouchOn Stream 이면 PIN 창이 저절로 뜨고, Sunshine · Apollo 는 웹 설정의 PIN 에 넣습니다."), new[] { "취소" }, b =>
            {
                b.Body.Controls.Add(new Label { Text = string.Join(" ", pin.ToCharArray()), AutoSize = true, Font = new Font(T.Cur.Huge.FontFamily, T.Cur.Huge.Size * 1.5f, FontStyle.Bold), ForeColor = T.Cur.Accent, BackColor = Color.Transparent, Margin = new Padding(0, T.Dpi(10), 0, T.Dpi(10)) });
                b.Body.Controls.Add(L.Text("그 PC 에서 넣기를 기다리는 중…", true));
                b.Shown += async (s, e) => { err = await Pcs.Pair(p, pin); done = true; if (!b.IsDisposed) b.Close(); };
            }, 520);
            if (!done) { Engine.StopBridge(); return false; }
            if (err != null) { Dialogs.Error(this, err); return false; }
            return true;
        }
        bool _connecting;
        async void Connect(Pc p, PcApp app)
        {
            if (_connecting || Engine.Sessions.Any(s => s.Pc == p)) return; _connecting = true;
            try
            {
                if (!await Reach(p)) return;
                if (!p.Paired && !DoPair(p)) return;
                if (p.Apps.Count == 0) { var err = await Pcs.LoadApps(p); if (err != null) { Dialogs.Error(this, I18n.F("앱 목록을 받지 못했습니다: {0}", err)); return; } }
                app = app ?? (p.Game != 0 ? p.Apps.FirstOrDefault(a => a.Id == p.Game) : null) ?? Pcs.DesktopApp(p);
                if (app == null) { Dialogs.Error(this, I18n.T("그 PC 의 앱 목록이 비어 있거나, 이 기기에 볼 권한이 없습니다. 그 PC 의 기기 권한을 확인하세요.")); return; }
                p.LastApp = app.Name; Pcs.Save(); Again.Forget(p);
                Engine.Start(p, app, p.Active, p.ActivePort, p.ViaTunnel);
            }
            catch (Exception ex) { Kit.Log("접속 실패: " + ex); Dialogs.Error(this, ex.GetBaseException().Message); }
            finally { _connecting = false; }
        }

        async void PickApp(Pc p)
        {
            if (!_demo) { if (!await Reach(p)) return; if (!p.Paired && !DoPair(p)) return; var e1 = await Pcs.LoadApps(p); if (e1 != null && p.Apps.Count == 0) { Dialogs.Error(this, e1); return; } }
            PcApp pick = null;
            Dialogs.Custom(this, p.Name, I18n.T("무엇을 열까요?"), new[] { "닫기" }, b =>
            {
                var g = new FlowLayoutPanel { Width = T.Dpi(740), Height = T.Dpi(p.Apps.Count > 5 ? 462 : 236), AutoScroll = true, BackColor = T.Cur.Window, Margin = Padding.Empty, WrapContents = true };
                foreach (var a in p.Apps)
                {
                    var t = new AppTile(a, a.Id == p.Game); var x = a; t.Click += (s, e) => { pick = x; b.Close(); }; g.Controls.Add(t);
                    if (!_demo) { var _ = Load(p, x, t); }
                }
                b.Body.Controls.Add(g); b.Shown += (s, e) => g.Controls.OfType<AppTile>().FirstOrDefault()?.Focus();
            }, 800);
            if (pick != null && !_demo) Connect(p, pick);
        }
        static async Task Load(Pc p, PcApp a, AppTile t) { var f = await Pcs.Art(p, a); if (f != null && !t.IsDisposed) t.Art(f); }

        public override IEnumerable<KeyValuePair<string, Action>> DevDialogs(string page)
        {
            if (page == "connect") yield return new KeyValuePair<string, Action>("apps", () => PickApp(_demoPcs[0]));
            if (page == "connect") yield return new KeyValuePair<string, Action>("first", FirstRun);
            foreach (var d in base.DevDialogs(page)) yield return d;
        }

        // ── 처음 설정 ──
        void FirstRun()
        {
            if (!DevShot.On) Kit.Set("firstrun.done", true);
            TCheck play = null, share = null, outside = null, boot = null, auto = null; TCombo th = null, lg = null, q = null; var themes = Kit.ThemeChoices; var langs = new[] { "auto", "ko", "en" };
            string th0 = Kit.Get("theme", "auto"), lg0 = Kit.Get("lang", "auto");
            int r = Dialogs.Custom(this, I18n.T("처음 설정"), I18n.T("이 PC 에서 CouchOn Stream 을 어떻게 쓸까요? 나중에 언제든 바꿀 수 있습니다."), new[] { "시작하기", "건너뛰기" }, b =>
            {
                void Add(Control c) { c.Margin = new Padding(0, T.Dpi(3), 0, T.Dpi(3)); b.Body.Controls.Add(c); }
                Add(play = new TCheck("다른 PC 의 게임을 여기서 플레이") { Checked = true });
                Add(share = new TCheck("이 PC 의 게임을 다른 기기에서 플레이 (공유 프로그램을 설치합니다)"));
                Add(outside = new TCheck("집 밖에서도 이 PC 에 연결 (P2P 연결 코드)") { Margin = new Padding(T.Dpi(24), 0, 0, 0), Enabled = false });
                share.CheckedChanged += (s, e) => { outside.Enabled = share.Checked; if (!share.Checked) outside.Checked = false; };
                Add(auto = new TCheck("Windows 를 켜면 알림 영역에서 기다리기"));
                Add(boot = new TCheck("앱을 켤 때 부팅 애니메이션 보기") { Checked = NowBoot.Wanted });
                Add(L.Row(L.Text("화질"), q = new TCombo(170, StreamOptions.Presets.Select(x => (object)I18n.T(x.ko)).ToArray()) { SelectedIndex = 0 }));
                Add(L.Row(L.Text("테마"), th = new TCombo(210, themes.Select(Kit.ThemeLabel).Cast<object>().ToArray()) { SelectedIndex = Math.Max(0, Array.IndexOf(themes, th0)) }, L.Text("언어"), lg = new TCombo(170, "자동 (Windows 언어)", "한국어", "English") { SelectedIndex = Math.Max(0, Array.IndexOf(langs, lg0)) }));
            }, 640);
            if (r != 0 || DevShot.On) return;
            StreamOptions.Preset(StreamOptions.Presets[q.SelectedIndex].id); NowBoot.Wanted = boot.Checked; if (auto.Checked) AutoRun = true;
            string t2 = themes[th.SelectedIndex], l2 = langs[lg.SelectedIndex]; Kit.Set("theme", t2); Kit.Set("lang", l2);
            if (share.Checked && Remote.HostInfo().dir.Length == 0) InstallHost();
            if (outside.Checked && Remote.HostInfo().dir.Length > 0 && Dialogs.Confirm(this, P2p.P2pHost.Warning, "켜기", "취소", false, I18n.T("밖에서 연결"))) P2p.P2pHost.Set(true);
            if (share.Checked && !play.Checked) ShowPage("share");
            if (t2 != th0 || l2 != lg0) { MarkRebuilding(); Kit.RequestRebuild(); } else RefreshPage();
        }

        // ── 설정에 더하는 것 ──
        void BuildMore(FlowLayoutPanel f)
        {
            var c = new TCard("시작 · 알림 영역");
            var a = new TCheck("Windows 를 켜면 알림 영역에서 기다리기 (PIN 요청 · 밖에서 연결)") { Checked = !_demo && AutoRun }; a.CheckedChanged += (s, e) => { if (!_demo) AutoRun = a.Checked; };
            var t = new TCheck("창을 닫아도 알림 영역에서 계속 (이 PC 를 공유할 때)") { Checked = Kit.GetBool("tray", true) }; t.CheckedChanged += (s, e) => { Kit.Set("tray", t.Checked); SyncTray(); };
            var d = new TCheck("같은 네트워크의 PC 를 저절로 찾기") { Checked = Kit.GetBool("find.auto", true) }; d.CheckedChanged += (s, e) => Kit.Set("find.auto", d.Checked);
            Full(c, a); Full(c, t); Full(c, d);
            var n = new TInput(260) { Text = Engine.DeviceName }; if (_demo) n.Text = "MY-PC"; n.Box.Leave += (s, e) => { if (!_demo) Kit.Set("device.name", n.Text.Trim() == Environment.MachineName ? "" : n.Text.Trim()); };
            Row(c, "이 기기의 이름", n); Full(c, Sub("상대 PC 의 기기 목록에 이 이름으로 보입니다 (다음에 PIN 으로 연결할 때부터)."));
            var again = new TButton("처음 설정 다시", BtnKind.Normal, "\uE777"); again.Click += (s, e) => { if (!_demo) FirstRun(); }; Full(c, again);
            f.Controls.Add(c);
            var lic = new TCard("오픈 소스", "CouchOn Stream 은 GPL-3.0 입니다");
            Full(lic, Sub("화면 받기는 Moonlight, 이 PC 공유는 Sunshine · Apollo 를 바탕으로 만들었습니다. 만든 분들께 감사드립니다."));
            var l1 = new TButton("화면 받기 소스", BtnKind.Normal); l1.Click += (s, e) => Kit.Open("https://github.com/kgy9948/PlayNowStreamEngine"); var l3 = new TButton("StreamOn 소스", BtnKind.Normal); l3.Click += (s, e) => Kit.Open("https://github.com/kgy9948/StreamOn");
            var log = new TButton("마지막 접속 기록", BtnKind.Normal); log.Click += (s, e) => { var p = Path.Combine(Engine.Data, "last-session.log"); if (File.Exists(p)) Kit.Open(p); else Dialogs.Info(this, I18n.T("아직 접속한 기록이 없습니다")); };
            Full(lic, L.Row(l1, l3, log)); f.Controls.Add(lic);
        }
    }
}
