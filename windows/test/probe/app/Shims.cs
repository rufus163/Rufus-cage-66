// Some programs give up when Windows refuses them a setting, instead of doing without. In the sandbox around native commands two
// such settings are refused for good reason: your own environment variables, and the part of the registry that says which Windows
// this is, as its product ID is in there too. This helps out programs made with .NET, which run what DOTNET_STARTUP_HOOKS names
// before they start; powershell.exe (see PowerShell.cs) uses it as well. It runs in the sandbox, with no more rights than those programs.
using System;
using System.Reflection;
using System.Runtime.InteropServices;

static class Shims {
    /// "Current user" in the registry becomes a place of the sandbox's own: empty at first, and it may write there.
    public static void OwnUser() {
        IntPtr user = new IntPtr(unchecked((int)0x80000001)), key; string name = Environment.GetEnvironmentVariable("CLAUDE_CAGE_USER");
        if (string.IsNullOrEmpty(name) || RegOpenKeyEx(user, name, 0, 0x2001F, out key) != 0) return;
        RegOverridePredefKey(user, key); RegCloseKey(key);
    }
    /// PowerShell asks whether this is one of the two small editions of Windows that it runs on too. It is not.
    public static void PowerShell(Assembly powershell) {
        Type platform = powershell == null ? null : powershell.GetType("System.Management.Automation.Platform"); if (platform == null) return;
        foreach (string name in new[] { "_isIoT", "_isNanoServer" }) { FieldInfo f = platform.GetField(name, BindingFlags.NonPublic | BindingFlags.Static); if (f != null) f.SetValue(null, false); }
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyEx(IntPtr root, string name, int options, int access, out IntPtr key);
    [DllImport("advapi32.dll")] static extern int RegOverridePredefKey(IntPtr predefined, IntPtr key);
    [DllImport("advapi32.dll")] static extern int RegCloseKey(IntPtr key);
}

class StartupHook {
    public static void Initialize() {
        try { Shims.OwnUser(); } catch (Exception) { }
        try { Type t = Type.GetType("System.Management.Automation.Platform, System.Management.Automation", false); if (t != null) Shims.PowerShell(t.Assembly); } catch (Exception) { }
    }
}
