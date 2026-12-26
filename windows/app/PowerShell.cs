// powershell.exe for the sandbox around native commands: Windows' own PowerShell, started with the help it needs there (see Shims.cs).
using System;
using System.Net;
using System.Reflection;

static class PowerShell {
    [STAThread]
    static int Main(string[] a) {
        const string Version = ", Version=3.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
        Shims.OwnUser(); Shims.PowerShell(Assembly.Load("System.Management.Automation" + Version));
        string proxy = Environment.GetEnvironmentVariable("HTTPS_PROXY"); if (!string.IsNullOrEmpty(proxy)) WebRequest.DefaultWebProxy = new WebProxy(proxy, true, new[] { @"^https?://(localhost|127\.0\.0\.1|\[::1\])(:|/|$)" });      // other programs look at that by themselves
        object entry = Activator.CreateInstance(Assembly.Load("Microsoft.PowerShell.ConsoleHost" + Version).GetType("Microsoft.PowerShell.UnmanagedPSEntry", true));
        MethodInfo start = entry.GetType().GetMethod("Start");
        try { return (int)start.Invoke(entry, start.GetParameters().Length == 2 ? new object[] { "", a } : new object[] { "", a, a.Length }); }
        catch (TargetInvocationException e) { Console.Error.WriteLine(e.InnerException.Message); return 1; }
    }
}
