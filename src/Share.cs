// '이 PC 공유' 페이지: PlayNow Host 설치 · 기기 연결 (PIN) · 권한 · 밖에서 연결 · 소리 · 업데이트
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using NowKit;
using NowKit.UI;
using Timer = System.Windows.Forms.Timer;

namespace PlayNowStream
{
    public sealed partial class MainForm
    {
        void BuildShare(FlowLayoutPanel f)
        {
            Header(f, "이 PC 공유", "이 PC 의 게임과 화면을 휴대폰 · 태블릿 · 다른 PC 에서 씁니다. CouchOn Stream · CouchOn · Moonlight · Artemis 앱으로 접속할 수 있습니다.");
            var h = _demo ? (dir: "x", running: true, state: "connected") : Remote.HostInfo();
            var t = T.Cur; bool has = h.dir.Length > 0, shared = !_demo && HostSetup.Shared;

            var c = new TCard("공유 상태");
            if (!has)
            {
                Full(c, L.Text("아직 이 PC 는 공유하지 않습니다.")); var go = new TButton("이 PC 공유 시작", BtnKind.Primary, "\uE72D"); go.Click += (s, e) => InstallHost(); Full(c, go);
                Full(c, Sub("공유 프로그램(StreamOn)을 이 앱 폴더에 설치합니다. PC 를 켜면 로그인 전에도 접속할 수 있고, 연결은 PIN 으로 허락한 기기만 됩니다."));
                f.Controls.Add(c); return;
            }
            string st = !h.running ? I18n.T("꺼져 있음") : h.state == "streaming" ? I18n.T("다른 기기가 이 PC 를 쓰는 중") : h.state == "connected" ? I18n.T("기기가 연결됨") : I18n.T("켜짐 · 연결을 기다리는 중");
            var sl = L.Color_(st, h.running ? t.Good : t.Warn, true); var pin = new TButton("기기 연결 (PIN)", BtnKind.Primary, "\uE8D7") { Enabled = h.running }; pin.Click += (s, e) => { if (!_demo) AskPin(); };
            var re = new TButton(h.running ? "다시 시작" : "켜기", h.running ? BtnKind.Normal : BtnKind.Primary, "\uE777"); re.Click += (s, e) => { if (!_demo) HostLink.Restart(); };
            Full(c, sl); Full(c, L.Row(pin, re));
            Full(c, Sub("접속할 기기에서 이 PC 를 고르면 숫자 4자리가 나옵니다. 그때 이 PC 에 PIN 창이 저절로 뜹니다."));
            Row(c, "이 PC 의 이름", L.Text(_demo ? "MY-PC" : P2p.P2pHost.HostName())); Row(c, "주소", L.Text(_demo ? "192.168.0.10" : string.Join(" · ", P2p.Tunnel.LocalAddresses().Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Take(4)), true));
            if (shared) Full(c, Sub("CouchOn 과 함께 설치된 StreamOn 을 같이 씁니다. 삭제는 CouchOn 에서 하세요."));
            f.Controls.Add(c);

            // 기기
            var dev = new TCard("연결된 기기", "이 PC 에 접속할 수 있게 허락한 기기와 할 수 있는 일");
            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Color.Transparent };
            Full(dev, box); f.Controls.Add(dev); FillDevices(box, h.running);

            // 밖에서 연결
            var p2 = new TCard("밖에서 연결", "집 밖에서도 공유기 설정 없이 이 PC 에 직접 연결 (P2P, 암호화)");
            var on = new TCheck("밖에서 연결 켜기") { Checked = _demo || P2p.P2pHost.On };
            on.CheckedChanged += (s, e) =>
            {
                if (_demo || on.Checked == P2p.P2pHost.On) return;
                if (on.Checked && !Dialogs.Confirm(this, P2p.P2pHost.Warning, "켜기", "취소", false, I18n.T("밖에서 연결"))) { on.Checked = false; return; }
                P2p.P2pHost.Set(on.Checked); SyncTray(); RefreshPage();
            };
            Full(p2, on);
            if (on.Checked)
            {
                string code = _demo ? "ABCD-EFGH-JKLM-NPQR-STUV-WXYZ" : P2p.P2pHost.CodeText;
                var cl = L.Text(code); cl.Font = t.CardTitle; Row(p2, "연결 코드", cl);
                var copy = new TButton("복사", BtnKind.Normal, "\uE8C8"); copy.Click += (s, e) => { try { Clipboard.SetText(code); copy.Text = I18n.T("복사했습니다"); } catch { } };
                var qr = new TButton("QR 보기", BtnKind.Normal, "\uED14"); qr.Click += (s, e) => ShowQr(_demo ? "playnow://p2p?c=DEMO" : P2p.P2pHost.Link);
                var nw = new TButton("새 코드", BtnKind.Ghost); nw.Click += (s, e) => { if (!_demo && Dialogs.Confirm(this, "새 코드를 만들면 예전 코드를 가진 기기는 밖에서 연결할 수 없습니다.", "새 코드")) { P2p.P2pHost.NewCode(); RefreshPage(); } };
                Full(p2, L.Row(copy, qr, nw)); Row(p2, "상태", L.Text(_demo ? I18n.T("기다리는 중") : P2p.P2pHost.StatusText(), true));
                foreach (var tn in _demo ? new List<P2p.Tunnel>() : P2p.P2pHost.Tunnels) Full(p2, Sub(P2p.P2pHost.Describe(tn)));
                Full(p2, Sub("CouchOn Stream 이 켜져 있는 동안(알림 영역 포함) 동작합니다. 코드는 내 기기에만 넣으세요."));
                if (!_demo && !AutoRun) { var ar = new TButton("Windows 를 켜면 자동으로 기다리기", BtnKind.Normal); ar.Click += (s, e) => { AutoRun = true; RefreshPage(); }; Full(p2, ar); }
            }
            f.Controls.Add(p2);

            // 화면 · 소리
            var av = new TCard("접속했을 때");
            if (!shared) { var ma = new TCheck("이 PC 의 해상도를 접속한 기기에 맞추고, 끝나면 되돌리기") { Checked = Kit.GetBool("host.match", true) }; ma.CheckedChanged += (s, e) => Kit.Set("host.match", ma.Checked); Full(av, ma); }
            var au = new TCombo(260, HostLink.AudioModes.Where(m => m != "pcdevice").Select(m => (object)AudioName(m)).ToArray()); var ids = HostLink.AudioModes.Where(m => m != "pcdevice").ToArray(); bool ready = false;
            au.Enabled = false; if (_demo) { au.SelectedIndex = 0; au.Enabled = true; }
            au.SelectedIndexChanged += (s, e) => { if (ready && HostLink.SetAudio(ids[au.SelectedIndex], "") == null) Dialogs.Error(this, "공유 프로그램에 적용하지 못했습니다"); };
            Row(av, "소리가 나는 곳", au); f.Controls.Add(av);
            if (!_demo && h.running) Task.Run(() => HostLink.GetAudio()).ContinueWith(r => Ui(() => { if (au.IsDisposed || r.Result == null) return; au.SelectedIndex = Math.Max(0, Array.IndexOf(ids, r.Result.Mode)); au.Enabled = true; ready = true; }));

            // 고급
            var ad = new TCard("공유 프로그램 (StreamOn)"); var ver = L.Text(_demo ? "v0.1.8" : HostUpdate.Installed().Length > 0 ? "v" + HostUpdate.Installed() : "-", true);
            var up = new TButton("업데이트 확인", BtnKind.Normal, "\uE895"); up.Click += async (s, e) => { if (!_demo) await UpdateHost(up, ver); };
            Row(ad, "버전", L.Row(ver, up));
            if (!_demo && HostUpdate.Found != null) { up.Text = I18n.F("v{0} 설치", HostUpdate.Found.Version); up.Fit(); }
            var web = new TButton("고급 설정 (인코더 · 화면 · 앱 목록)", BtnKind.Normal, "\uE713") { Enabled = h.running }; web.Click += (s, e) => { if (!_demo) HostLink.OpenSettings(this); };
            var pw = new TButton("웹 설정 비밀번호", BtnKind.Normal, "\uE72E"); pw.Click += (s, e) => { WebLock.Show(this, _demo); if (!_demo) RefreshPage(); };
            var rm = new TButton("공유 끝내고 지우기", BtnKind.Danger, "\uE74D"); rm.Click += (s, e) => { if (!_demo) RemoveHost(); };
            var wl = L.Text(" ", false, 560); WebLock.Bind(wl, _demo); Row(ad, "설정 페이지", wl);
            Full(ad, shared ? L.Row(web, pw) : L.Row(web, pw, rm)); f.Controls.Add(ad);
        }
        static string AudioName(string m) => I18n.T(m == "phone" ? "접속한 기기에서만" : m == "pc" ? "이 PC 에서만" : "이 PC 와 접속한 기기 둘 다");
        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        void FillDevices(FlowLayoutPanel box, bool running)
        {
            void Show(HostLink.ClientState st)
            {
                if (box.IsDisposed) return; box.SuspendLayout(); foreach (Control x in box.Controls.Cast<Control>().ToList()) { box.Controls.Remove(x); x.Dispose(); }
                if (st == null) box.Controls.Add(L.Text(running ? "기기 목록을 읽지 못했습니다" : "공유가 꺼져 있습니다", true));
                else
                {
                    if (st.Clients.Count == 0) box.Controls.Add(L.Text("아직 연결한 기기가 없습니다", true));
                    foreach (var c in st.Clients)
                    {
                        var cl = c; bool full = (cl.Perm & st.All) == st.All; const uint view = HostLink.PermDefault;
                        var lv = new TCombo(230, I18n.T("모두 허용"), I18n.T("보기만"), I18n.T("직접 고르기…")) { SelectedIndex = full ? 0 : cl.Perm == view ? 1 : 2 };
                        lv.SelectedIndexChanged += (s, e) => { if (_demo) return; if (lv.SelectedIndex == 2) Perms(cl); else { cl.Perm = lv.SelectedIndex == 0 ? st.All : view; if (HostLink.SetPerm(cl.Uuid, cl.Perm) == null) Dialogs.Error(this, "공유 프로그램에 적용하지 못했습니다"); } };
                        var un = new TButton("해제", BtnKind.Ghost); un.Click += (s, e) => { if (!_demo && Dialogs.Confirm(this, I18n.F("{0} 의 연결을 지웁니다. 다시 쓰려면 PIN 으로 연결해야 합니다.", cl.Name), "해제", "취소", true)) { Show(HostLink.Unpair(cl.Uuid)); } };
                        var nm = new Label { Text = cl.Name, AutoSize = false, Size = new Size(T.Dpi(210), T.Fh(24)), AutoEllipsis = true, UseMnemonic = false, ForeColor = T.Cur.Text, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, T.Dpi(6), T.Dpi(8), 0) };
                        var seat = _demo ? null : Guests.Of(cl.Uuid); var gs = new TButton(seat == null ? "친구 자리" : "친구 자리 끝내기", BtnKind.Ghost); gs.Click += (s, e) => { if (!_demo) GuestSeat(cl); };
                        box.Controls.Add(L.Row(nm, lv, gs, un)); if (seat != null) { lv.Enabled = false; box.Controls.Add(Sub(I18n.T("친구 자리") + " · " + Guests.Left(seat))); }
                    }
                    var nf = new TCheck("새로 연결하는 기기에 모두 허용 (마우스 · 키보드 · 앱 실행까지)") { Checked = st.NewFull }; nf.CheckedChanged += (s, e) => { if (!_demo) HostLink.SetNewFull(nf.Checked); };
                    box.Controls.Add(nf); if (!st.NewFull) box.Controls.Add(Sub("꺼 두면 새 기기는 보기만 됩니다. 처음 연결한 기기는 여기서 '모두 허용' 으로 바꿔 주세요."));
                }
                box.ResumeLayout(true);
            }
            if (_demo) { Show(new HostLink.ClientState { NewFull = true, Clients = { new HostLink.Client { Uuid = "1", Name = "Galaxy S24", Perm = 0x071F1F00 }, new HostLink.Client { Uuid = "2", Name = I18n.T("거실 TV"), Perm = HostLink.PermDefault } } }); return; }
            box.Controls.Add(L.Text("읽는 중…", true));
            Task.Run(() => running ? HostLink.Clients() : null).ContinueWith(r => Ui(() => Show(r.Result)));
        }
        /// <summary>정한 시간 동안만 컨트롤러 + 보기</summary>
        void GuestSeat(HostLink.Client cl)
        {
            bool ok;
            if (Guests.Of(cl.Uuid) != null) ok = Guests.End(cl.Uuid);
            else
            {
                int k = Dialogs.Pick(this, I18n.F("{0} 을(를) 정한 시간 동안 컨트롤러와 화면 보기만 되게 합니다. 끝나면 지금 권한으로 돌아갑니다 (이 앱이 켜져 있을 때).", cl.Name), Guests.Minutes.Select(Minutes).ToList(), 1, I18n.T("친구 자리"));
                if (k < 0) return; ok = Guests.Give(cl, Guests.Minutes[k]) != null;
            }
            if (!ok) Dialogs.Error(this, "공유 프로그램에 적용하지 못했습니다"); RefreshPage();
        }
        static string Minutes(int m) => m >= 60 ? I18n.F("{0}시간", m / 60) : I18n.F("{0}분", m);
        void Perms(HostLink.Client cl)
        {
            var cs = new List<(uint bit, TCheck c)>();
            int r = Dialogs.Custom(this, cl.Name, I18n.T("이 기기가 할 수 있는 일"), new[] { "저장", "취소" }, b => { foreach (var (bit, ko) in HostLink.PermBits) { var c = new TCheck(ko) { Checked = (cl.Perm & bit) != 0, Margin = new Padding(0, T.Dpi(2), 0, T.Dpi(2)) }; cs.Add((bit, c)); b.Body.Controls.Add(c); } }, 460);
            if (r != 0) { RefreshPage(); return; }
            foreach (var (bit, c) in cs) cl.Perm = c.Checked ? cl.Perm | bit : cl.Perm & ~bit;
            HostLink.SetPerm(cl.Uuid, cl.Perm); RefreshPage();
        }
        void ShowQr(string link)
        {
            using (var g = new QRCoder.QRCodeGenerator()) using (var d = g.CreateQrCode(link, QRCoder.QRCodeGenerator.ECCLevel.M)) using (var q = new QRCoder.QRCode(d))
            {
                var img = q.GetGraphic(Math.Max(4, T.Dpi(6)));
                Dialogs.Custom(this, I18n.T("QR 코드"), I18n.T("휴대폰의 카메라 앱으로 이 코드를 비추고 링크를 열면 CouchOn Stream 에 이 PC 가 추가됩니다. 이 코드를 가진 사람은 이 PC 에 연결을 시도할 수 있으니 다른 사람에게 보여 주지 마세요."), new[] { "닫기" }, b => b.Body.Controls.Add(new PictureBox { Image = img, SizeMode = PictureBoxSizeMode.AutoSize }), 460);
            }
        }

        /// <summary>기기가 PIN 을 기다릴 때 (저절로) · 단추</summary>
        bool _pinOpen;
        public void AskPin()
        {
            if (_pinOpen) return; _pinOpen = true;
            try
            {
                var err = ""; string pin = "";
                while (err != null)
                {
                    TInput inp = null; TCheck full = null;
                    int r = Dialogs.Custom(Visible ? this : null, I18n.T("기기 연결"), (err.Length > 0 ? err + "\n\n" : "") + I18n.T("접속하려는 기기에 보이는 숫자 4자리를 넣으세요. 내가 연결하려는 기기가 아니면 취소하세요."), new[] { "연결하기", "취소" }, b =>
                    {
                        inp = new TInput(200) { Text = pin, Margin = new Padding(0, T.Dpi(4), 0, T.Dpi(8)) }; inp.Box.MaxLength = 4;
                        inp.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; b.Result = 0; b.Close(); } };
                        full = new TCheck("마우스 · 키보드 · 앱 실행까지 모두 허용 (끄면 보기만)") { Checked = true };
                        b.Body.Controls.Add(inp); b.Body.Controls.Add(full); b.Shown += (s, e) => { inp.Box.Focus(); inp.Box.SelectAll(); };
                    }, 480);
                    pin = inp.Text.Trim(); if (r != 0) return;
                    err = SendPin(pin, full.Checked);
                }
                if (Visible) { Dialogs.Info(this, I18n.T("기기를 연결했습니다")); if (Page == "share") RefreshPage(); } else _tray?.ShowBalloonTip(4000, "CouchOn Stream", I18n.T("기기를 연결했습니다"), ToolTipIcon.Info);
            }
            finally { _pinOpen = false; }
        }

        /// <summary>PIN 을 보내면서 이 기기에 줄 권한을 정함: 짝짓기가 끝나는 순간의 '새 기기' 설정을 따르므로 잠깐 바꿨다가 되돌림</summary>
        static string SendPin(string pin, bool full)
        {
            var before = HostLink.Clients(); if (before != null && before.NewFull != full) HostLink.SetNewFull(full);
            var err = HostLink.SendPin(pin, "");
            if (before != null && before.NewFull != full)
                Task.Run(() =>
                {
                    var had = new HashSet<string>(before.Clients.Select(c => c.Uuid));
                    for (int i = 0; i < 25 && err == null; i++) { System.Threading.Thread.Sleep(200); var now = HostLink.Clients(); if (now != null && now.Clients.Any(c => !had.Contains(c.Uuid))) break; }
                    HostLink.SetNewFull(before.NewFull);
                });
            return err;
        }

        void InstallHost()
        {
            if (_demo) return;
            var other = System.Diagnostics.Process.GetProcesses().Any(p => { using (p) return new[] { "sunshine", "apollo" }.Contains(p.ProcessName.ToLowerInvariant()); });
            if (!Dialogs.Confirm(this, I18n.F("공유 프로그램 StreamOn 을 받아 {0} 에 설치합니다. 자동 시작 서비스, 방화벽 허용, 가상 게임패드 드라이버(ViGEmBus)까지 함께 설치하며 관리자 권한을 한 번 묻습니다.", HostSetup.HomeDir) + (other ? "\n\n" + I18n.T("Sunshine · Apollo 가 켜져 있습니다. 같은 포트를 쓰기 때문에 그 서비스는 멈추고 '수동' 으로 바뀝니다 (지우지 않습니다).") : ""), "설치")) return;
            HostSetup.Result("", ""); bool done = false;
            Dialogs.Progress(this, I18n.T("이 PC 공유 준비"), async (rep, ct) =>
            {
                var job = Task.Run(() => Kit.RelaunchElevated("--install-host" + WebLock.SeedArg(), true));
                while (!job.IsCompleted)
                {
                    var r = HostSetup.LastResult(); double k = r.state == "downloading" ? 0.3 : r.state == "installing" ? 0.7 : 0.05;
                    rep(k, r.state == "downloading" ? I18n.T("받는 중…") : r.state == "installing" ? I18n.T("설치하는 중…") : I18n.T("관리자 확인을 기다리는 중…")); await Task.Delay(400);
                }
                done = true;
            }, false);
            var last = HostSetup.LastResult(); HostSetup.Refresh();
            if (!done || last.state != "done") Dialogs.Error(this, last.state == "failed" ? I18n.F("설치하지 못했습니다: {0}", last.message) : I18n.T("관리자 확인을 하지 않아 설치하지 않았습니다"));
            SyncTray(); if (Page == "share") RefreshPage();
        }
        async Task UpdateHost(TButton b, Label ver)
        {
            var inst = HostUpdate.Installed(); b.Enabled = false; string err = null;
            if (HostUpdate.Found == null)
            {
                ver.Text = I18n.T("확인하는 중…"); var rel = await Task.Run(() => HostUpdate.Latest(out err)); if (b.IsDisposed) return; b.Enabled = true;
                if (rel == null) { ver.Text = "v" + inst; Dialogs.Error(this, I18n.F("확인하지 못했습니다: {0}", err)); return; }
                if (HostUpdate.Cmp(rel.Version, inst) <= 0) { ver.Text = "v" + inst + " · " + I18n.T("최신"); return; }
                HostUpdate.Found = rel; ver.Text = "v" + inst + " → v" + rel.Version; b.Text = I18n.F("v{0} 설치", rel.Version); return;
            }
            bool busy = Remote.HostInfo().state == "streaming";
            if (busy && !Dialogs.Confirm(this, "지금 접속한 기기의 연결이 끊깁니다. 업데이트할까요?", "업데이트", "취소", true)) { b.Enabled = true; return; }
            string res = null;
            Dialogs.Progress(this, I18n.T("공유 프로그램 업데이트"), async (rep, ct) =>
            {
                rep(-1, I18n.T("받아서 바꾸는 중… 접속이 잠깐 끊깁니다."));
                if (HostUpdate.HostCanSelfUpdate)
                {
                    HostUpdate.HostStart("install", busy);
                    for (int i = 0; i < 180; i++) { await Task.Delay(1000); var l = HostUpdate.LastResult(); if (HostUpdate.Installed() != inst && Remote.HostInfo().running) return; if (i > 4 && l.state == "failed") { res = l.message; return; } }
                    res = "timeout";
                }
                else if (!await Task.Run(() => Kit.RelaunchElevated("--update-host" + (busy ? " --force" : ""), true))) res = HostUpdate.LastResult().message;
            }, false);
            if (res != null) Dialogs.Error(this, I18n.F("업데이트하지 못했습니다: {0}", res)); else HostUpdate.Found = null;
            RefreshPage();
        }
        void RemoveHost()
        {
            if (!Dialogs.Confirm(this, "공유 프로그램과 그 설정(연결한 기기 · 앱 목록)을 모두 지웁니다. 다시 공유하려면 기기를 처음부터 연결해야 합니다.", "지우기", "취소", true)) return;
            if (P2p.P2pHost.On) P2p.P2pHost.Set(false);
            bool ok = Kit.RelaunchElevated("--uninstall-host", true); HostSetup.Refresh();
            if (!ok || HostSetup.Find(true).Length > 0) Dialogs.Error(this, "지우지 못했습니다. 관리자 확인을 했는지 보고 다시 해 보세요.");
            RefreshPage();
        }
    }
}
