using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace GlassReader
{
    /// <summary>
    /// 鼠标不在阅读窗口上时也能收到滚轮。
    /// Windows 默认把滚轮交给鼠标底下的那个窗口，所以这里装一个只看滚轮的“低级鼠标钩子”：
    /// 由 <see cref="Wheel"/> 决定这一下滚轮归不归阅读器——归的话就拦下来，别的程序不会跟着滚。
    ///
    /// 钩子跑在自己的一条后台线程上：系统处理每一次鼠标移动都要等钩子返回，
    /// 放在界面线程的话，界面一忙（比如正在打开大文件）整个系统的鼠标都会跟着发卡。
    /// 钩子只在需要时安装（见 MainWindow.UpdateHook），用不到的时候不装。
    /// </summary>
    sealed class WheelHook
    {
        delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT
        {
            public Native.POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);

        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string name);

        const int WH_MOUSE_LL = 14;
        const int WM_MOUSEWHEEL = 0x020A;

        readonly HookProc proc;          // 必须一直引用着，否则会被垃圾回收，钩子就失效了
        IntPtr handle = IntPtr.Zero;     // 只在钩子线程上读写
        Thread thread;
        Dispatcher pump;                 // 钩子线程的消息循环

        /// <summary>
        /// 参数：鼠标位置（屏幕像素）、滚动量（一格 = ±120）。返回 true 表示阅读器收下了，不再传给别的窗口。
        /// 注意：它在钩子线程上被调用，不能直接碰界面，而且要尽快返回。
        /// </summary>
        public Func<Native.POINT, int, bool> Wheel;

        public WheelHook() { proc = Callback; }

        public void Install() { Post(DoInstall); }

        public void Uninstall()
        {
            if (pump != null) Post(DoUninstall);
        }

        /// <summary>卸载再装：系统偶尔会把超时的钩子悄悄摘掉，重装一次就恢复了。</summary>
        public void Reinstall()
        {
            Post(delegate { DoUninstall(); DoInstall(); });
        }

        /// <summary>退出程序时调用。</summary>
        public void Shutdown()
        {
            Dispatcher d = pump;
            if (d == null) return;
            try
            {
                d.BeginInvoke(new Action(DoUninstall));
                d.BeginInvokeShutdown(DispatcherPriority.Normal);
            }
            catch { }
        }

        void Post(Action action)
        {
            try
            {
                EnsureThread();
                pump.BeginInvoke(action);
            }
            catch { }
        }

        void EnsureThread()
        {
            if (thread != null) return;
            ManualResetEvent ready = new ManualResetEvent(false);
            Thread t = new Thread(delegate()
            {
                pump = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            });
            t.Name = "GlassReader wheel hook";
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            ready.WaitOne();
            thread = t;
        }

        void DoInstall()
        {
            if (handle != IntPtr.Zero) return;
            try { handle = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0); }
            catch { handle = IntPtr.Zero; }
        }

        void DoUninstall()
        {
            if (handle == IntPtr.Zero) return;
            try { UnhookWindowsHookEx(handle); } catch { }
            handle = IntPtr.Zero;
        }

        IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
        {
            // 这里必须尽快返回：鼠标的每一次移动都会经过它
            if (code >= 0 && wParam.ToInt64() == WM_MOUSEWHEEL)
            {
                try
                {
                    MSLLHOOKSTRUCT d = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                    int delta = (short)((d.mouseData >> 16) & 0xFFFF);
                    Func<Native.POINT, int, bool> h = Wheel;
                    if (delta != 0 && h != null && h(d.pt, delta)) return new IntPtr(1);
                }
                catch { }
            }
            return CallNextHookEx(handle, code, wParam, lParam);
        }
    }
}
