// The same for PowerShell 7 (pwsh), which reads this file by itself: .NET runs what DOTNET_STARTUP_HOOKS names before a program starts.
using System;
using System.Reflection;

static class PowerShellAnswers {
    public static void Give(Assembly powershell) {
        Type platform = powershell == null ? null : powershell.GetType("System.Management.Automation.Platform"); if (platform == null) return;
        foreach (string name in new[] { "_isIoT", "_isNanoServer" }) { FieldInfo f = platform.GetField(name, BindingFlags.NonPublic | BindingFlags.Static); if (f != null) f.SetValue(null, false); }
    }
}

class StartupHook {
    public static void Initialize() {
        try { Type t = Type.GetType("System.Management.Automation.Platform, System.Management.Automation", false); if (t != null) PowerShellAnswers.Give(t.Assembly); } catch (Exception) { }
    }
}
