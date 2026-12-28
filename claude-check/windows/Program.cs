// Claude Check for Windows: what an ordinary app like Claude can find out on this PC without asking.
//   "Claude Check.exe"                    the window
//   ... --text [--full]                   the report, in a terminal; with --full nothing is left out
//   ... --test                            judges made-up PCs
//   ... --demo [--page=NAME] [--dark]     the window with a made-up PC
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

[assembly: AssemblyTitle("Claude Check"), AssemblyProduct("Claude Check"), AssemblyVersion("1.0.0.0"), AssemblyFileVersion("1.0.0.0"), AssemblyCopyright("Not made by Anthropic. The idea is that of Loupe by Mysk.")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

static class Program {
    /// "x" of --name=x, and "" of --name
    public static string Option(string name) { return Environment.GetCommandLineArgs().Skip(1).Where(a => a == name || a.StartsWith(name + "=", StringComparison.Ordinal)).Select(a => a.Length > name.Length ? a.Substring(name.Length + 1) : "").FirstOrDefault(); }
    public static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    [STAThread] static int Main() {
        bool test = Option("--test") != null, text = Option("--text") != null; if (!test && !text) return Window();
        if (Path.DirectorySeparatorChar == '\\') Terminal(); if (test) return Tests.Run() ? 0 : 1;
        Console.Out.WriteLine(Report.Text(Judge.All(Option("--demo") != null ? Tests.Demo() : Gather.All(null)), Option("--full") != null)); Console.Out.Flush(); return 0;
    }
    /// A program with a window has no terminal of its own, so it borrows that of whoever started it
    [MethodImpl(MethodImplOptions.NoInlining)] static void Terminal() {
        if (GetStdHandle(-11) == IntPtr.Zero || GetFileType(GetStdHandle(-11)) == 0) AttachConsole(-1); Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Window() {
        bool first; using (var one = new Mutex(true, "ClaudeCheck.Window", out first)) {
            if (!first && Option("--demo") == null) { var other = System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero); if (other != null) { ShowWindow(other.MainWindowHandle, 9); SetForegroundWindow(other.MainWindowHandle); return 0; } }
            var app = new System.Windows.Application(); app.DispatcherUnhandledException += (s, e) => { System.Windows.MessageBox.Show("Something went wrong: " + e.Exception.Message, "Claude Check"); e.Handled = true; }; Look.Load(); return app.Run(new MainWindow());
        }
    }
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int id);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
}
