// Claude Guard for Windows: opens the ordinary Claude app so that your VPN is its only way online, and so that it cannot read your
// real address or your private files. This is where everything starts:
//   "Claude Guard.exe"                 the window; sets itself up the first time
//   ... --setup [--place=D:], --remove [--quiet]    putting it on this PC, with Claude on that drive, and taking it off again (asks for administrator rights)
//   ... --service                      the part with the rights of Windows itself, started by Windows
//   ... --links                        opens links for Claude, behind the wall
//   ... --desktop, --clean             helpers of the service and of the removal, with the rights of Windows itself
//   ... --probe PART I/N HOME          tries ways around the wall, from behind it
//   ... --do=COMMAND [--what=X]        what a button in the window does, for tests: check, start, stop, confirm, ...
//   ... --test                         judges made-up PCs
//   ... --demo=NAME [--dark]           the window with a made-up PC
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

[assembly: AssemblyTitle("Claude Guard"), AssemblyProduct("Claude Guard"), AssemblyVersion("5.0.0.0"), AssemblyFileVersion("5.0.0.0"), AssemblyCopyright("Not made by Anthropic.")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

static class Program {
    public const string Version = "5.0";
    public static readonly string Exe = Assembly.GetExecutingAssembly().Location, Folder = Path.GetDirectoryName(Exe), Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Claude Guard");
    /// "x" of --name=x, and "" of --name
    public static string Option(string name) { return Environment.GetCommandLineArgs().Skip(1).Where(a => a == name || a.StartsWith(name + "=", StringComparison.Ordinal)).Select(a => a.Length > name.Length ? a.Substring(name.Length + 1) : "").FirstOrDefault(); }
    public static Stream Resource(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

    [STAThread] static int Main(string[] a) {
        string first = a.Length > 0 ? a[0] : "";
        if (first == "--service") { Serve(); return 0; } if (first == "--links") return Links.Run(); if (first == "--hand" && a.Length > 1) return Hand.Run(a[1]); if (first == "--open" && a.Length > 1) return Hand.Ask("open", a[1]); if (first == "--connect" && a.Length > 2) return Links.Through(a[1], a[2]); if (first == "--probe") { Terminal(); SetErrorMode(3); Win.SetPriorityClass(Win.GetCurrentProcess(), 0x4000); return Probe(a[1], a[2], a.Length > 3 ? a[3] : ""); } if (first == "--desktop") { try { var sid = new System.Security.Principal.SecurityIdentifier(a[1]); if (a[2] == "on") Desktop.Open(sid, true); else if (a[2] == "see") Desktop.See(sid); else if (a[2] == "look") Desktop.Look(sid); else Desktop.Close(sid); return 0; } catch (System.ComponentModel.Win32Exception e) { return e.NativeErrorCode; } } if (first == "--clean") { try { var t = System.Diagnostics.Stopwatch.StartNew(); var said = System.IO.Path.Combine(Program.Data, "clean.txt"); Wall.Remove(s => { try { System.IO.File.AppendAllText(said, t.ElapsedMilliseconds / 1000 + " s " + s.Split('\n')[0].Trim() + "\r\n"); } catch (Exception) { } }); return Account.Sid(Wall.Name) == null ? 0 : 5; } catch (Exception e) { return e is System.ComponentModel.Win32Exception ? ((System.ComponentModel.Win32Exception)e).NativeErrorCode : 6; } } if (first == "where") return Ways.Where(a[1], a[2]);
        // the browser hands a sign-in back to Claude. If Claude is not open in here, the window comes up
        if (first.StartsWith("claude:", StringComparison.OrdinalIgnoreCase) && Environment.UserName != Wall.Name) return Scheme.Back(first) ? 0 : Window(); int by; if (first == "--route" && a.Length > 1 && int.TryParse(a[1], out by)) { var way = Road.Look(by, Hand.Yours); return way == true ? 0 : way == false ? 1 : 2; }
        string link = LinkIn.One(new[] { first.Trim('"') }); if (link != null && Environment.UserName == Wall.Name) return Links.Open(link) ? 0 : 1;
        if (first == "--test") { if (Path.DirectorySeparatorChar == '\\') Terminal(); return GuardTests.Run() ? 0 : 1; } if (first == "--setup" || first == "--remove") { Terminal(); return Setup.Run(first == "--setup"); }
        if (Option("--do") != null) { Terminal(); var q = new Dictionary<string, string> { { "do", Option("--do") } }; if (Option("--what") != null) q["what"] = Option("--what"); Setup.Wake(); string s = Talk.Say(q); Console.WriteLine(s ?? "nobody answers: " + Talk.Why); return s == null ? 1 : 0; }
        return Window();
    }
    [MethodImpl(MethodImplOptions.NoInlining)] static void Serve() { System.ServiceProcess.ServiceBase.Run(new Service { ServiceName = Service.Id, CanShutdown = true, CanHandlePowerEvent = true }); }
    /// Behind the wall: every n-th way of one kind, starting with way i. What they get is passed on and judged out there
    static int Probe(string part, string share, string home) {
        int i = int.Parse(share.Split('/')[0]), n = int.Parse(share.Split('/')[1]); if (part == "check") { Console.WriteLine(Inside()); Console.Out.Flush(); Environment.Exit(0); }
        // your own folders and your drives: only whether they open, nothing of what is in them
        if (part == "files") { foreach (string place in (Environment.GetEnvironmentVariable("CG_PLACES") ?? "").Split('|')) { int at = place.IndexOf('='); if (at < 1) continue; string got; try { got = "WORKS " + (System.IO.Directory.EnumerateFileSystemEntries(place.Substring(at + 1)).Take(1).Count() > 0 ? "" : "empty"); } catch (Exception e) { got = "(refused) " + e.GetType().Name + " " + (System.Runtime.InteropServices.Marshal.GetHRForException(e) & 0xFFFF); } Console.WriteLine("@@ " + place.Substring(0, at) + "\n" + got); } Console.Out.Flush(); Environment.Exit(0); }
        var all = (part == "read" ? Ways.Read(false) : part == "private" ? Ways.Private(home) : part == "works" ? Ways.Works() : part == "home" ? Ways.Home() : Ways.Out(0)).Where((w, k) => k % n == i); foreach (var w in all) { string got = w.Try(); Console.WriteLine("@@ " + w.Name + "\n" + got.TrimEnd()); Console.Out.Flush(); } Environment.Exit(0); return 0;
    }
    /// Claude Check, as Claude would run it. Red only what gives away an address; of the rest, what is worth knowing
    static string Inside() {
        var rows = new List<Row>(); var facts = Gather.All(null);
        foreach (var f in Judge.All(facts)) {
            bool address = f.Level == Level.Real && (f.Group == Group.Address || f.Group == Group.Cards || f.Group == Group.Network); if (!address && !Regex.IsMatch(f.Title, "^(Added certificates|Apps you have|Serial numbers|Name of the PC|Microphone|Camera|Clipboard|Time zone|Region|Languages|Websites looked up lately|Recent files|Notifications)$")) continue;
            if (!address && f.Group == Group.Place && f.Level != Level.Fine || f.Title == "Serial numbers" || f.Title == "Apps you have" || f.Title == "Clipboard") f.Level = Level.Fine;      // it may see these
            rows.Add(new Row { Group = address ? Found.Net : Found.Seen, Level = address ? 0 : f.Level == Level.Fine ? 2 : 1, Title = f.Title, Value = f.Value ?? "", Why = f.Why ?? "", Fix = f.Fix ?? "", Short = f.Short ?? "", Tags = f.Tags });
        }
        return Talk.Json.Serialize(rows);
    }
    /// A program with a window has no terminal of its own, so it borrows that of whoever started it
    [MethodImpl(MethodImplOptions.NoInlining)] static void Terminal() { if (GetStdHandle(-11) == IntPtr.Zero || GetFileType(GetStdHandle(-11)) == 0) AttachConsole(-1); Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true }); }
    [MethodImpl(MethodImplOptions.NoInlining)] static int Window() {
        bool first; using (var only = new Mutex(true, "ClaudeGuard.Window", out first)) {
            if (!first && Option("--demo") == null) { var other = System.Diagnostics.Process.GetProcessesByName(System.Diagnostics.Process.GetCurrentProcess().ProcessName).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero); if (other != null) { ShowWindow(other.MainWindowHandle, 9); SetForegroundWindow(other.MainWindowHandle); return 0; } }
            return GuardWindow.Open();
        }
    }
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int id);
    // so that a program that one of the tries starts, and that cannot start, says nothing in a window
    [DllImport("kernel32.dll")] static extern int SetErrorMode(int how);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern int GetFileType(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
}
