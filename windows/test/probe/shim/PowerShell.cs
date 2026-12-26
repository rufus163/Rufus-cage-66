// powershell.exe for the sandbox around native commands: Windows' own PowerShell, started with the help it needs there (see Shims.cs).
using System;
using System.Reflection;

static class PowerShell {
    [ThreadStatic] static bool busy; static readonly System.Collections.Generic.HashSet<string> seen = new System.Collections.Generic.HashSet<string>();
    [STAThread]
    static int Main(string[] a) {
        AppDomain.CurrentDomain.FirstChanceException += (o, e) => { if (busy) return; busy = true; try { var at = new System.Diagnostics.StackTrace(1).ToString().Split('\n'); string t = e.Exception.GetType().Name + " " + e.Exception.Message.Replace("\r\n", " "); if (seen.Add(t + at[Math.Min(3, at.Length - 1)])) { Console.Error.WriteLine("FC " + t); for (int i = 0; i < Math.Min(9, at.Length); i++) Console.Error.WriteLine("  " + at[i].Trim()); } } catch { } busy = false; };
        AppDomain.CurrentDomain.UnhandledException += (o, e) => Console.Error.WriteLine("UNHANDLED " + e.ExceptionObject);
        const string Version = ", Version=3.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
        Shims.OwnUser(); Shims.PowerShell(Assembly.Load("System.Management.Automation" + Version));
        object entry = Activator.CreateInstance(Assembly.Load("Microsoft.PowerShell.ConsoleHost" + Version).GetType("Microsoft.PowerShell.UnmanagedPSEntry", true));
        MethodInfo start = entry.GetType().GetMethod("Start");
        try { return (int)start.Invoke(entry, start.GetParameters().Length == 2 ? new object[] { "", a } : new object[] { "", a, a.Length }); }
        catch (TargetInvocationException e) { Console.Error.WriteLine(e.InnerException.Message); return 1; }
    }
}
