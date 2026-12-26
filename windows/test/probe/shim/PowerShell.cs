// powershell.exe for the sandbox around native commands. The real one looks at start whether this is Windows IoT, in a part of the
// registry that also holds Windows' product ID and is closed there, and gives up. This starts the same PowerShell with that answered.
using System;
using System.Reflection;

static class PowerShell {
    [STAThread]
    static int Main(string[] a) {
        const string Version = ", Version=3.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35";
        PowerShellAnswers.Give(Assembly.Load("System.Management.Automation" + Version));
        object entry = Activator.CreateInstance(Assembly.Load("Microsoft.PowerShell.ConsoleHost" + Version).GetType("Microsoft.PowerShell.UnmanagedPSEntry", true));
        try { return (int)entry.GetType().GetMethod("Start").Invoke(entry, new object[] { "", a, a.Length }); }
        catch (TargetInvocationException e) { Console.Error.WriteLine(e.InnerException.Message); return 1; }
    }
}
