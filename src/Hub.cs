// 뒤에서 도는 일이 화면 스레드로 넘어올 때
using System;
using System.Threading;

namespace PlayNowStream
{
    public static class Hub
    {
        public static SynchronizationContext Ui;
        public static void Post(Action a) { var u = Ui; if (u == null) { a(); return; } u.Post(_ => { try { a(); } catch (Exception ex) { NowKit.Kit.Log("Hub: " + ex); } }, null); }
    }
}
