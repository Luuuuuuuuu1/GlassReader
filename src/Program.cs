using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;

[assembly: AssemblyTitle("GlassReader")]
[assembly: AssemblyDescription("透明悬浮文本阅读器")]
[assembly: AssemblyProduct("GlassReader")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
// 声明按 .NET Framework 4.8 的行为运行（Win10/11 自带），这样 WPF 才会启用“每显示器 DPI”支持
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace GlassReader
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("shcore.dll")]
        static extern int SetProcessDpiAwareness(int value);

        /// <summary>
        /// 让窗口在每块显示器上都按该显示器的缩放比例清晰渲染
        /// （笔记本屏 200% + 外接屏 100% 混用时，文字不会发虚）。
        /// 必须在加载任何 WPF 类型之前调用，所以 Main 里不直接碰 WPF。
        /// </summary>
        static void EnablePerMonitorDpi()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }   // PER_MONITOR_AWARE_V2，Win10 1703+
            catch { }
            try { SetProcessDpiAwareness(2); }                                   // PER_MONITOR_AWARE，Win8.1+
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            EnablePerMonitorDpi();
            Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run(string[] args)
        {
            string file = args.Length > 0 ? args[0] : null;   // 支持把文件拖到 exe 图标上，或“打开方式”

            // 已经有一份在运行（多半藏在托盘里）：让它把窗口显示出来，这一份直接退出
            if (!MainWindow.ClaimSingleInstance(file)) return;

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                // 出错时给出提示而不是直接闪退
                MessageBox.Show("出了点问题：\n\n" + e.Exception.Message + "\n\n" + e.Exception.StackTrace, "GlassReader");
                e.Handled = true;
            };

            MainWindow window = new MainWindow(file);
            app.MainWindow = window;
            app.Run(window);
        }
    }
}
