using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace GlassReader
{
    /// <summary>
    /// 右下角托盘图标，以及“不在任务栏显示”。
    /// 任务栏上没有按钮之后，窗口不能再“最小化”（那样它会缩成桌面左下角的一小条），
    /// 所以隐藏窗口 = 整个收起来，只留托盘图标；点托盘图标再显示。
    /// </summary>
    public partial class MainWindow
    {
        WinForms.NotifyIcon tray;
        WinForms.MenuItem trayToggle;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);

        /// <summary>创建托盘图标。失败了（极少见）就返回 false，程序照旧显示在任务栏上。</summary>
        bool CreateTray()
        {
            try
            {
                tray = new WinForms.NotifyIcon();
                tray.Icon = LoadSmallIcon();
                tray.Text = AppName;

                WinForms.ContextMenu menu = new WinForms.ContextMenu();
                trayToggle = new WinForms.MenuItem("隐藏窗口", delegate { ToggleWindow(); });
                trayToggle.DefaultItem = true;
                menu.MenuItems.Add(trayToggle);
                menu.MenuItems.Add(new WinForms.MenuItem("打开文件…", delegate { ShowWindow(); OpenDialog(); }));
                menu.MenuItems.Add("-");
                menu.MenuItems.Add(new WinForms.MenuItem("退出", delegate { Close(); }));
                menu.Popup += delegate { trayToggle.Text = WindowShown ? "隐藏窗口" : "显示窗口"; };
                tray.ContextMenu = menu;

                tray.MouseClick += delegate(object s, WinForms.MouseEventArgs e)
                {
                    if (e.Button == WinForms.MouseButtons.Left) ToggleWindow();
                };
                tray.Visible = true;
                return true;
            }
            catch
            {
                RemoveTray();
                return false;
            }
        }

        void RemoveTray()
        {
            WinForms.NotifyIcon t = tray;
            tray = null;
            GC.KeepAlive(instanceMutex);                           // “只运行一份”的标记要一直留到程序退出
            if (t == null) return;
            try { t.Visible = false; t.Dispose(); } catch { }      // 不收掉的话，退出后托盘里会留一个“幽灵”图标
        }

        /// <summary>从 exe 自己身上取小图标（托盘用的是 16×16 那一档，按屏幕缩放会更大）。</summary>
        static System.Drawing.Icon LoadSmallIcon()
        {
            try
            {
                string exe = System.Reflection.Assembly.GetEntryAssembly().Location;
                IntPtr[] small = new IntPtr[1];
                if (ExtractIconEx(exe, 0, null, small, 1) > 0 && small[0] != IntPtr.Zero)
                    return System.Drawing.Icon.FromHandle(small[0]);
                return System.Drawing.Icon.ExtractAssociatedIcon(exe);
            }
            catch { }
            return System.Drawing.SystemIcons.Application;
        }

        bool WindowShown { get { return IsVisible && WindowState != WindowState.Minimized; } }

        /// <summary>任务栏上有没有按钮。没有托盘图标时必须有，否则窗口藏起来就找不回来了。</summary>
        void ApplyTaskbarButton()
        {
            bool show = st.ShowInTaskbar || tray == null;
            if (ShowInTaskbar != show) ShowInTaskbar = show;
            if (btnMin != null) Ui.Tip(btnMin, show ? "最小化  Esc" : "隐藏到右下角的托盘图标里  Esc");
        }

        /// <summary>把窗口收起来：任务栏上有按钮时是普通的最小化，没有时整个藏进托盘。</summary>
        void HideWindow()
        {
            ClosePopups();
            if (ShowInTaskbar || tray == null)
            {
                WindowState = WindowState.Minimized;
            }
            else
            {
                CaptureBounds();
                RememberPosition();
                Hide();
            }
            UpdateHook();
        }

        void ShowWindow()
        {
            if (!IsVisible) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            try { Activate(); } catch { }
            UpdateHook();
        }

        void ToggleWindow()
        {
            if (WindowShown) HideWindow(); else ShowWindow();
        }

        /// <summary>
        /// 被别的途径最小化了（比如 Win+D 显示桌面、Win+M）：任务栏上没有按钮时，
        /// 最小化的窗口会变成桌面角落里的一小条，所以改成藏进托盘。
        /// </summary>
        void OnStateChanged()
        {
            if (WindowState == WindowState.Minimized && IsVisible && !ShowInTaskbar && tray != null)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (WindowState != WindowState.Minimized) return;
                    ClosePopups();
                    Hide();
                    WindowState = WindowState.Normal;
                    UpdateHook();
                }));
            }
            UpdateHook();
        }

        // =====================================================================
        //  只运行一份
        // =====================================================================
        //
        // 窗口藏进托盘后，很自然会再双击一次 exe 想把它叫出来。这时不该再开第二份
        //（两份会互相覆盖设置和阅读进度），而是让已经在运行的那一份把窗口显示出来。
        // 第二次启动时如果带了文件（拖到 exe 上、“打开方式”），就交给第一份去打开。

        const string WakeName = "GlassReader.Wake";
        const string MutexName = "GlassReader.SingleInstance";
        static Mutex instanceMutex;

        static string HandoverPath { get { return Path.Combine(Settings.DataDir, "open-request.txt"); } }

        /// <summary>
        /// 程序一启动就调用。已经有一份在运行时：把要打开的文件告诉它、叫它显示窗口，然后返回 false（本次启动直接退出）。
        /// </summary>
        public static bool ClaimSingleInstance(string fileToOpen)
        {
            try
            {
                bool first;
                instanceMutex = new Mutex(true, MutexName, out first);
                if (first) return true;

                try
                {
                    if (!string.IsNullOrEmpty(fileToOpen)) File.WriteAllText(HandoverPath, Path.GetFullPath(fileToOpen), System.Text.Encoding.UTF8);
                    else if (File.Exists(HandoverPath)) File.Delete(HandoverPath);
                }
                catch { }
                using (EventWaitHandle wake = EventWaitHandle.OpenExisting(WakeName)) wake.Set();
                return false;
            }
            catch
            {
                return true;        // 拿不准的时候宁可照常启动，也不要让程序打不开
            }
        }

        /// <summary>等着被“第二次启动”叫醒。</summary>
        void ListenForWake()
        {
            try
            {
                EventWaitHandle wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
                Thread t = new Thread(delegate()
                {
                    while (true)
                    {
                        try { wake.WaitOne(); } catch { return; }
                        try { Dispatcher.BeginInvoke(new Action(OnWake)); } catch { return; }
                    }
                });
                t.Name = "GlassReader wake";
                t.IsBackground = true;
                t.Start();
            }
            catch { }
        }

        void OnWake()
        {
            string file = null;
            try
            {
                if (File.Exists(HandoverPath))
                {
                    file = File.ReadAllText(HandoverPath, System.Text.Encoding.UTF8).Trim();
                    File.Delete(HandoverPath);
                }
            }
            catch { }
            ShowWindow();
            if (!string.IsNullOrEmpty(file) && modalDepth == 0) OpenFile(file, true);
        }
    }
}
