// Compares ways to put a wall around a native program: Proof.exe OPTION runs every way in Ways.cs behind that option. Only for tests.
//   none      as you, without anything
//   box       in an AppContainer without a network, which may talk to this PC only
//   account   as a separate account
//   firewall  the same, with rules in Windows' filter for that account
//   empty     the same, in a network of its own with nothing in it
//   guard     the same, and closed to what Doors.cs lists
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

static class Proof {
    public const string Name = "ClaudeGuardTest"; static readonly string Me = System.Reflection.Assembly.GetExecutingAssembly().Location;
    static int Main(string[] a) {
        Console.OutputEncoding = new UTF8Encoding(false); string what = a[0];
        if (what == "try") return Try(a[1], int.Parse(a[2]), a[3]); if (what == "dialogs") return Hands.Dialogs(); if (what == "link") return Hands.Link(); if (what == "where") return Ways.Where(a[1], a[2]); if (what == "aim") { Exception bad = null; var t = new Thread(() => { try { Aim.Show(a[1]); } catch (Exception e) { bad = e; } }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); if (bad != null) File.AppendAllText(a[1], bad.ToString()); return 0; } if (what == "helpers") { Console.WriteLine(Ways.Helpers()); return 0; }
        // everything else needs the rights of Windows itself: start again with them, in the same session
        if (what == "box") { Environment.SetEnvironmentVariable("CG_HOME", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); try { return Do(a); } catch (Exception e) { Console.WriteLine("BROKEN " + e); return 1; } }
        if (!WindowsIdentity.GetCurrent().IsSystem) {
            var v = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value); v["CG_HOME"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); v["CG_USER"] = WindowsIdentity.GetCurrent().User.Value;
            using (var sys = Win.System_()) using (var p = Win.With(sys, "\"" + Me + "\" " + string.Join(" ", a.Select(x => "\"" + x.Replace("\"", "\\\"") + "\"")), @"C:\cg", v)) { bool well = p.Wait(900000); Console.WriteLine(File_(@"C:\cg\out.txt")); return well ? p.Code : 3; }
        }
        Console.SetOut(new StreamWriter(new FileStream(@"C:\cg\out.txt", FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true });
        try { return Do(a); } catch (Exception e) { Console.WriteLine("BROKEN " + e); return 1; }
    }
    static string File_(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); }

    static int Do(string[] a) {
        Win.Privilege("SeTcbPrivilege", "SeAssignPrimaryTokenPrivilege", "SeIncreaseQuotaPrivilege", "SeBackupPrivilege", "SeRestorePrivilege", "SeSecurityPrivilege", "SeTakeOwnershipPrivilege", "SeDebugPrivilege");
        if (a[0] == "clean") { Firewall.Open(false, Console.WriteLine); Account.Remove(Name); Console.WriteLine("clean"); return 0; }
        string option = a[0]; if (option == "guardlow") Level = 4000; int set = int.Parse(a[1]); string line = a.Length > 2 ? a[2] : null; Console.WriteLine("== " + option);
        if (option == "why") return Why();
        using (var place = Place(option)) {
            if (line != null) {      // a program with a window: starts it, and looks after a while
                foreach (string k in new[] { "HTTP_PROXY", "HTTPS_PROXY" }) place.Variables[k] = "http://127.0.0.1:" + place.Port;
                line = line.Replace('\'', '"').Replace("PORT", "" + place.Port).Replace("DATA", place.Data); Console.WriteLine(line);
                using (var log = File.Open(@"C:\cg\app-" + option + ".txt", FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var p = Win.Start(place.Token, line, @"C:\cg", place.Variables, place.Jobs, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false), place.Box, true)) {
                    for (int i = 0, end = -1; i < int.Parse(Environment.GetEnvironmentVariable("CG_SHOW") ?? "45"); i++) { Thread.Sleep(1000); if (end < 0 && p.Wait(0)) { end = i; Console.WriteLine("the first program ended after " + i + " s with " + p.Code.ToString("x")); } } Windows(p.Id); Screen(@"C:\cg\app-" + option + ".jpg");
                }
                Console.WriteLine(string.Join("\n", File_(@"C:\cg\app-" + option + ".txt").Split('\n').Take(line.Contains("--text") ? 200 : 60).Select(s => s.Length > 300 ? s.Substring(0, 300) : s))); return 0;
            }
            // a window of yours, which the ways in Reach.cs aim at, and keys that you press
            string aim = @"C:\cg\aim.txt"; File.WriteAllText(aim, ""); Win.Mark(aim, false, 4096); var yours = option == "box" ? null : Mine(); if (yours != null) Win.Trust(yours, int.Parse(Environment.GetEnvironmentVariable("CG_AIM") ?? "8192")); var stop = Win.Job(); var window = Win.Start(yours, "\"" + Me + "\" aim " + aim, @"C:\cg", yours == null ? place.Variables : Account.Variables(yours), new SafeHandle[] { stop }, null, null, true); new Thread(() => Reach.Type(56000)) { IsBackground = true }.Start(); var front = new List<string>(); new Thread(() => { for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 60000; Thread.Sleep(500)) { lock (front) front.Add(Reach.Front()); Reach.Raise(); } }) { IsBackground = true }.Start(); Thread.Sleep(3000);
            place.End += () => { Win.TerminateJobObject(stop, 0); };
            place.End += () => { lock (front) Console.WriteLine("in front: " + string.Join(", ", front.GroupBy(x => x).Select(g => g.Key + " x" + g.Count()))); };
            System.Threading.Tasks.Parallel.ForEach((Environment.GetEnvironmentVariable("CG_PARTS") ?? "read private out works reach").Split(' '), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 5 }, part => {
                using (var log = File.Open(@"C:\cg\" + option + "-" + part + ".txt", FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var p = Win.Start(place.Token, "\"" + Me + "\" try " + part + " " + set + " \"" + Environment.GetEnvironmentVariable("CG_HOME") + "\"", @"C:\cg", place.Variables, place.Jobs, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false), place.Box)) Console.WriteLine(part + (p.Wait(700000) ? " ended with " + p.Code : " did not end"));
            });
        }
        return 0;
    }

    /// Tries some ways with only some of the measures: what a program cannot do without, and what lets something out
    static int Why() {
        string password = Account.Password(); Account.Make(Name, "Test of Claude Guard", password, true); var sid = Account.Sid(Name); var t = Account.Enter(Name, password); IntPtr hive = Account.Load(t, Name); var v = Account.Variables(t); int session = Process.GetCurrentProcess().SessionId; Win.Session(t, session); Desktop.Names(session, sid, true); string home = v["USERPROFILE"];
        Desktop.Open(sid, true); Win.Mark(home, false, Level); Win.Mark(@"USERS\" + sid.Value, true, Level); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, Level); int network = Network.Make("Claude Guard test"); var loop = Network.Cards(network); Console.WriteLine("cards in there: " + string.Join(" ", loop)); Firewall.Shut(sid, network, Console.WriteLine); int set = 20;
        using (var fewer = Win.Less(t, Doors.Groups)) { Win.Trust(fewer, Level);
            v["CG_FILES"] = Environment.GetEnvironmentVariable("CG_FILES"); v["CG_PORT"] = "1"; var shots = new List<KeyValuePair<string, Bitmap>>();
            Func<string, bool> shown = part => part == "dialogs" || part == "link";
            Action<string, string, Action<Doors>, SafeHandle, Thread> many = (name, parts, how, token, meanwhile) => {
                var d = new Doors(sid, @"C:\cg") { Loop = loop }; how(d); d.Shut(true); try { foreach (string part in parts.Split(' ')) { set++; if (meanwhile != null) meanwhile.Start(); string file = @"C:\cg\why" + set + ".txt"; Console.WriteLine("-- " + name + ": " + part);
                    using (var log = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var job = Win.Job()) { Network.Join(job, network); Started p; try { p = Win.Start(token, "\"" + Me + "\" " + (shown(part) ? part : "try " + part + " " + set + " \"" + Environment.GetEnvironmentVariable("CG_HOME") + "\""), @"C:\cg", v, new SafeHandle[] { job }, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false), null, shown(part)); } catch (Exception e) { Console.WriteLine("     not started: " + e.Message); continue; }
                        using (p) if (shown(part)) { p.Wait(part == "link" ? 9000 : 16000); var b = new Bitmap(720, 420); using (var g = Graphics.FromImage(b)) if (part == "link") { var r = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var big = new Bitmap(r.Width, r.Height)) { using (var c = Graphics.FromImage(big)) c.CopyFromScreen(0, 0, 0, 0, big.Size); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(big, 0, 0, 720, 420); } Windows(0); } else g.CopyFromScreen(0, 0, 0, 0, b.Size); shots.Add(new KeyValuePair<string, Bitmap>(name, b)); Win.TerminateJobObject(job, 0); } else Console.WriteLine("     " + (p.Wait(45000) ? "ended with " + p.Code.ToString("x") : "did not end")); }
                    foreach (string l in File_(file).Split('\n')) if (l.Trim() != "") Console.WriteLine("     " + (l.Length > 260 ? l.Substring(0, 260) : l).Trim()); } } finally { d.Shut(false); }
            };
            // opening a link in the browser is refused in any new account. What are the helpers that Windows asks for, and does it do without for a kind of link of its own?
            Action<string, string, Action<Doors>, SafeHandle> one = (name, parts, how, token) => many(name, parts, how, token, null); Action<Doors> all = d => { }; Desktop.Open(sid, 0x2036F, 0x200C7); Desktop.Theme(session, sid, true);
            foreach (string id in new[] { "1FCBE96C-1697-43AF-9140-2897C7C69767", "2593F8B9-4EAF-457C-B68A-50F6B8EA6B54", "6B3B8D23-FA8D-40B9-8DBD-B950333E2C52", "6C3EE638-B588-4D7D-B30A-E7E36759305D", "228826AF-02E1-4226-A9E0-99A855E455A6", "E44E9428-BDBC-4987-A099-40DC8FD255E7" }) using (var c = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"CLSID\{" + id + "}")) { if (c == null) { Console.WriteLine(id + ": not there"); continue; }
                Console.WriteLine(id + ": " + c.GetValue("") + "; " + string.Join(" ", c.GetSubKeyNames().Select(k => { using (var x = c.OpenSubKey(k)) return k + "=" + x.GetValue("") + x.GetValue("ServerExecutable"); }))); string app = c.GetValue("AppID") as string; if (app != null) using (var a = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"AppID\" + app)) if (a != null) Console.WriteLine("   " + app + ": " + string.Join(" ", a.GetValueNames().Select(y => y + "=" + (a.GetValue(y) is byte[] ? new RawSecurityDescriptor((byte[])a.GetValue(y), 0).GetSddlForm(AccessControlSections.All) : "" + a.GetValue(y))))); }
            string edge = "\"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe\" --no-first-run \"%1\"", user = @"HKEY_USERS\" + sid.Value; Action<string, string> set_ = (k, to) => { int q = k.LastIndexOf('\\'); try { Microsoft.Win32.Registry.SetValue(k.Substring(0, q), k.Substring(q + 1).Trim('@'), to); } catch (Exception e) { Console.WriteLine("not written: " + k + ": " + e.Message); } };
            Action<string, string, object> put = (k, n, to) => { try { Microsoft.Win32.Registry.SetValue(k, n, to); } catch (Exception e) { Console.WriteLine("not written: " + k + ": " + e.Message); } }; string[] kinds = { "http", "https" };
            foreach (string u in new[] { @"SOFTWARE\Microsoft\Windows\Shell\Associations", @"SOFTWARE\Policies\Microsoft\Windows\System" }) using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(u)) if (k != null) Console.WriteLine("in " + u + ": " + string.Join(" ", k.GetValueNames().Select(n => n + "=" + k.GetValue(n))) + " / " + string.Join(" ", k.GetSubKeyNames()));
            foreach (string u in new[] { @"\Software\Microsoft\Windows\Shell\Associations", @"\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https" }) using (var k = Microsoft.Win32.Registry.Users.OpenSubKey(sid.Value + u)) if (k != null) Console.WriteLine("of the account, in " + u + ": " + string.Join(" ", k.GetValueNames().Select(n => n + "=" + k.GetValue(n))) + " / " + string.Join(" ", k.GetSubKeyNames()));
            put(user + @"\Software\Policies\Microsoft\Windows\System", "EnableAppUriHandlers", 0); one("no Store apps for links, this account", "link", all, fewer);
            foreach (string k in kinds) { put(user + @"\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + k + @"\UserChoiceLatest\ProgId", "ProgId", "MSEdgeHTM"); put(user + @"\Software\Microsoft\Windows\Shell\Associations\AppUrlAssociations\example.org", "", ""); } one("the latest choice, this account", "link", all, fewer);
            put(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableAppUriHandlers", 0); one("no Store apps for links, this PC", "link", all, fewer);
            using (var groups = Win.Less(t)) { Win.Trust(groups, Level); one("the same, every group", "link", d => d.Part = 0, groups); } one("the same, only an account", "link", d => d.Part = 0, t);
            var sheet = new Bitmap(720 * 5, 450 * 2); using (var g = Graphics.FromImage(sheet)) for (int i = 0; i < shots.Count; i++) { g.DrawImage(shots[i].Value, i % 5 * 720, i / 5 * 450 + 30); g.DrawString(shots[i].Key, new Font("Segoe UI", 14), Brushes.White, i % 5 * 720 + 5, i / 5 * 450); } sheet.Save(@"C:\cg\sheet.jpg", System.Drawing.Imaging.ImageFormat.Jpeg);
        }
        return 0;
    }

    sealed class Where : IDisposable { public SafeHandle Token; public SafeHandle[] Jobs; public Dictionary<string, string> Variables; public SecurityIdentifier Box; public int Port; public string Data = @"C:\cg\data"; public Action End = delegate { }; public void Dispose() { foreach (var j in Jobs) { Win.TerminateJobObject(j, 0); j.Dispose(); } Thread.Sleep(500); End(); if (Token != null) Token.Dispose(); } }
    /// Your rights, from a program of yours that is running here
    static SafeFileHandle Mine() {
        int session = Process.GetCurrentProcess().SessionId; SafeFileHandle made; var one = Process.GetProcesses().Where(p => p.SessionId == session).OrderBy(p => p.ProcessName == "explorer" ? 0 : 1).Select(p => { IntPtr h = Win.OpenProcess(0x1000, false, p.Id); SafeFileHandle x = null; if (h != IntPtr.Zero) { Win.OpenProcessToken(h, 0xE, out x); Win.CloseHandle(h); } return x; }).First(x => { if (x == null || x.IsInvalid) return false; using (var who = new WindowsIdentity(x.DangerousGetHandle())) return who.User.Value == Environment.GetEnvironmentVariable("CG_USER"); });
        Win.Check(Win.DuplicateTokenEx(one, 0x2000000, IntPtr.Zero, 2, 1, out made), "your token"); return made;
    }
    /// How far Claude is trusted: below your programs (8192), and with "guardlow" also below apps from the Store (4096)
    static int Level = 8000;
    static Where Place(string option) {
        int vpn = 7890, session = Process.GetCurrentProcess().SessionId; var w = new Where { Jobs = new SafeHandle[] { Win.Job() }, Port = vpn }; SafeFileHandle t;
        if (option == "none" || option == "box") {
            SafeFileHandle mine; if (option == "box") Win.Check(Win.OpenProcessToken(Win.GetCurrentProcess(), 0x8F, out mine), "your token"); else mine = Mine();
            Win.Check(Win.DuplicateTokenEx(mine, 0x2000000, IntPtr.Zero, 2, 1, out t), "your token"); w.Token = option == "none" ? t : null; w.Variables = Account.Variables(t);
            if (option == "box") {
                IntPtr sid; { IntPtr s; int rc = CreateAppContainerProfile(Name, Name, Name, null, 0, out s); if (rc != 0 && rc != unchecked((int)0x800700B7)) throw new Win32Exception(rc); } int d = DeriveAppContainerSidFromAppContainerName(Name, out sid); if (d != 0) throw new Win32Exception(d); w.Box = new SecurityIdentifier(sid);
                Console.WriteLine(Ways.Run(Path.Combine(Environment.SystemDirectory, "CheckNetIsolation.exe"), "LoopbackExempt -a -p=" + w.Box.Value).Trim()); w.Data = Path.Combine(w.Variables["LOCALAPPDATA"], "Packages", Name.ToLowerInvariant(), "AC", "data");
                var acl = Directory.GetAccessControl(@"C:\cg"); acl.AddAccessRule(new FileSystemAccessRule(w.Box, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(@"C:\cg", acl);
            }
        } else {
            string password = Account.Password(); Account.Make(Name, "Test of Claude Guard", password, true); var sid = Account.Sid(Name); t = Account.Enter(Name, password); IntPtr hive = Account.Load(t, Name); w.Variables = Account.Variables(t); w.Data = Path.Combine(w.Variables["LOCALAPPDATA"], "data");
            Win.Session(t, session); Desktop.Open(sid, option.StartsWith("guard")); if (option == "guardhook") Desktop.Open(sid, 0x2016F, 0x200CF); Desktop.Names(session, sid, true); w.Token = t; w.End += () => Account.Unload(t, hive); int network = 0;
            if (option == "empty" || option.StartsWith("guard")) {
                network = Network.Make("Claude Guard test"); foreach (var j in w.Jobs) Network.Join(j, network); var pass = new Passage(network, 0, () => vpn, () => null, h => Places.Refuse(h, new byte[0][])); w.Port = pass.Port; w.End += () => { pass.Dispose(); Network.Remove(network); };
            }
            if (option != "account") { Firewall.Shut(sid, network, Console.WriteLine); w.End += () => Firewall.Open(false, Console.WriteLine); }
            if (option.StartsWith("guard")) { w.Token = Win.Less(t, Doors.Groups); if (option == "guardjob") Win.Limit(w.Jobs[0], true); { Win.Trust(w.Token, Level); string home = w.Variables["USERPROFILE"]; File.WriteAllText(Path.Combine(home, ".curlrc"), "ssl-revoke-best-effort\n"); Win.Mark(home, false, Level); Win.Mark(@"USERS\" + sid.Value, true, Level); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, Level); } using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid.Value + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { k.SetValue("ProxyEnable", 1); k.SetValue("ProxyServer", "127.0.0.1:" + w.Port); k.SetValue("AutoDetect", 0); } var doors = new Doors(sid, @"C:\cg") { Loop = Network.Cards(network) }; var clock = Stopwatch.StartNew(); Console.WriteLine(doors.Shut(true)); Console.WriteLine("closed in " + clock.ElapsedMilliseconds + " ms"); w.End += () => Console.WriteLine(doors.Shut(false)); }
        }
        w.Variables["CG_PORT"] = "" + w.Port; foreach (string k in new[] { "CG_KNOWN", "CG_DNS", "CG_ROUTER", "CG_FILES" }) w.Variables[k] = Environment.GetEnvironmentVariable(k); return w;
    }
    static int Try(string part, int set, string home) {
        IEnumerable<Way> all = part == "path" ? Hands.Paths(Environment.GetEnvironmentVariable("USERPROFILE")) : part == "pictures" ? Hands.Pictures() : part == "private" ? Ways.Private(home) : part == "out" ? Ways.Out(set) : part == "works" ? Ways.Works() : part == "cards" ? Ways.Works().Take(1).Concat(Ways.Read(false).Where(w => w.Name == "list of network cards" || w.Name == "DHCP service")) : part == "drive" ? Ways.Out(set).Where(w => w.Name.StartsWith("39 ")) : part == "reach" ? Reach.All(@"C:\cg\aim.txt").Concat(Hands.All(@"C:\cg\aim.txt")) : Ways.Read(true); foreach (var w in all) { string got = w.Try(); Console.WriteLine("@@ " + w.Name + "\n" + got.TrimEnd()); Console.Out.Flush(); }
        Environment.Exit(0); return 0;
    }

    // ---------- looking at a window ----------
    delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    static void Windows(int id) { EnumWindows((w, x) => { var s = new StringBuilder(200); GetWindowText(w, s, 200); int by; GetWindowThreadProcessId(w, out by); if (IsWindowVisible(w) && s.Length > 0) { string p = "?"; try { p = Process.GetProcessById(by).ProcessName; } catch (Exception) { } Console.WriteLine("window: " + p + ": " + s); } return true; }, IntPtr.Zero); Console.WriteLine("running: " + string.Join(" ", Process.GetProcesses().Where(p => p.ProcessName.ToLowerInvariant().Contains("claude") || p.ProcessName == "msedge").GroupBy(p => p.ProcessName).Select(g => g.Key + " x" + g.Count()))); }
    static void Screen(string file) {
        var r = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(r.Width, r.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); using (var small = new System.Drawing.Bitmap(b, 1200, 1200 * r.Height / r.Width)) small.Save(file, System.Drawing.Imaging.ImageFormat.Jpeg); }
    }
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int CreateAppContainerProfile(string name, string title, string about, IntPtr[] caps, int count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
}
