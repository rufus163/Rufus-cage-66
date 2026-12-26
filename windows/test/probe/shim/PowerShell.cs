// powershell.exe for the sandbox around native commands: Windows' own PowerShell, started with the help it needs there (see Shims.cs).
using System;
using System.Reflection;

static class PowerShell {
    [STAThread]
    static int Main(string[] a) {
        AppDomain.CurrentDomain.FirstChanceException += (o, e) => Console.Error.WriteLine("first chance: " + e.Exception.ToString().Substring(0, Math.Min(500, e.Exception.ToString().Length)));
        const string Version = ", Version=3.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
        Shims.OwnUser(); Shims.PowerShell(Assembly.Load("System.Management.Automation" + Version));
        object entry = Activator.CreateInstance(Assembly.Load("Microsoft.PowerShell.ConsoleHost" + Version).GetType("Microsoft.PowerShell.UnmanagedPSEntry", true));
        MethodInfo start = entry.GetType().GetMethod("Start");
        try { return (int)start.Invoke(entry, start.GetParameters().Length == 2 ? new object[] { "", a } : new object[] { "", a, a.Length }); }
        catch (TargetInvocationException e) { Console.Error.WriteLine(e.InnerException.Message); return 1; }
    }
}
