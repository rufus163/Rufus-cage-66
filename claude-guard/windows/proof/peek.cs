// Looks at the guard from outside, with the guard's own code: peek.exe "Claude Guard.exe" ports|open ACCOUNT. Made for the same kind of processor as the app. Part of watch.ps1
//   ports   how many ports of services Claude's account could talk to right now. Asking closes them as well, so each is only counted once
//   open    takes the rules out of Windows' filter, as some other program might
using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Security.Principal; using System.Text.RegularExpressions;
static class Peek {
    static int Main(string[] a) {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; var app = Assembly.LoadFile(a[0]);
        if (a[1] == "open") { app.GetType("Firewall").GetMethod("Open", any).Invoke(null, new object[] { true, (Action<string>)(s => { }) }); return 0; }
        var doors = app.GetType("Doors"); var basic = (HashSet<string>)doors.GetField("Basic", any).GetValue(null); var ids = new HashSet<int>(); var sid = new NTAccount(a[2]).Translate(typeof(SecurityIdentifier));
        foreach (var p in (Dictionary<int, List<string>>)doors.GetMethod("Running", any).Invoke(null, null)) if (!p.Value.Exists(s => basic.Contains(s) || basic.Contains(Regex.Replace(s, "_[0-9a-f]+$", "")))) ids.Add(p.Key);
        var t = System.Diagnostics.Stopwatch.StartNew(); int n = (int)app.GetType("Ports").GetMethod("Shut", any).Invoke(null, new object[] { ids, sid, true }); Console.WriteLine(n + " (looked for " + t.ElapsedMilliseconds + " ms)"); return n;
    }
}
