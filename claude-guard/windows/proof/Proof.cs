// Compares ways to put a wall around a native program: Proof.exe OPTION runs every way in Ways.cs behind that option. Only for tests.
//   none      as you, without anything
//   box       in an AppContainer without a network, which may talk to this PC only
//   account   as a separate account
//   firewall  the same, with rules in Windows' filter for that account
//   empty     the same, in a network of its own with nothing in it
//   guard     the same, and closed to what Doors.cs lists
//   guardpass the same, but network folders keep their name: what closing it does
//   guardless as up to version 4.1: it may not pass through closed folders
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
        if (what == "try") return Try(a[1], int.Parse(a[2]), a[3]); if (what == "dialogs") return Hands.Dialogs(); if (what == "dlls") return Libraries.Run(a); if (what == "link") return Hands.Link(); if (what == "where") return Ways.Where(a[1], a[2]); if (what == "aim") { Exception bad = null; var t = new Thread(() => { try { Aim.Show(a[1]); } catch (Exception e) { bad = e; } }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); if (bad != null) File.AppendAllText(a[1], bad.ToString()); return 0; } if (what == "helpers") { Console.WriteLine(Ways.Helpers()); return 0; }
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
        string option = a[0]; if (option == "guardlow") Level = 4000; if (option == "guardeven") Level = 8192; int set = int.Parse(a[1]); string line = a.Length > 2 ? a[2] : null; Console.WriteLine("== " + option);
        if (option == "why") return Why(); if (option == "feel") return Feel(); if (option == "place") return Elsewhere();
        using (var place = Place(option)) {
            if (line != null) {      // a program with a window: starts it, and looks after a while
                foreach (string k in new[] { "HTTP_PROXY", "HTTPS_PROXY" }) place.Variables[k] = "http://127.0.0.1:" + place.Port;
                line = line.Replace('\'', '"').Replace("PORT", "" + place.Port).Replace("DATA", place.Data); Console.WriteLine(line);
                using (var log = File.Open(@"C:\cg\app-" + option + ".txt", FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var p = Win.Start(place.Token, line, @"C:\cg", place.Variables, place.Jobs, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false), place.Box, true)) {
                    for (int i = 0, end = -1; i < int.Parse(Environment.GetEnvironmentVariable("CG_SHOW") ?? "45"); i++) { Thread.Sleep(1000); if (end < 0 && p.Wait(0)) { end = i; Console.WriteLine("the first program ended after " + i + " s with " + p.Code.ToString("x")); } } Windows(p.Id); Screen(@"C:\cg\app-" + option + ".jpg");
                }
                Console.WriteLine(string.Join("\n", File_(@"C:\cg\app-" + option + ".txt").Split('\n').Take(line.Contains("dlls") ? 900 : line.Contains("--text") ? 200 : 60).Select(s => s.Length > 300 ? s.Substring(0, 300) : s))); return 0;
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
    [DllImport("kernel32.dll")] static extern int SetErrorMode(int how);
    static int Why() {
        SetErrorMode(3);     // a program that cannot start ends, and shows no message that waits for somebody
        string password = Account.Password(); Account.Make(Name, "Test of Claude Guard", password, true); var sid = Account.Sid(Name); var t = Account.Enter(Name, password); IntPtr hive = Account.Load(t, Name); var v = Account.Variables(t); int session = Process.GetCurrentProcess().SessionId; Win.Session(t, session); Desktop.Names(session, sid, true); string home = v["USERPROFILE"];
        Desktop.Open(sid, true); Win.Mark(home, false, Level); Win.Mark(@"USERS\" + sid.Value, true, Level); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, Level); int network = Network.Make("Claude Guard test"); var loop = Network.Cards(network); Console.WriteLine("cards in there: " + string.Join(" ", loop)); Firewall.Shut(sid, network, Console.WriteLine); int set = 20;
        using (var fewer = Win.Less(t, Doors.Groups)) { Win.Trust(fewer, Level);
            v["CG_FILES"] = Environment.GetEnvironmentVariable("CG_FILES"); v["CG_PORT"] = "1"; var shots = new List<KeyValuePair<string, Bitmap>>();
            Func<string, bool> shown = part => part == "dialogs" || part == "link";
            var ours = Self.Own(); Console.WriteLine("this PC has: " + string.Join(", ", ours.GroupBy(o => o.Key).Select(g => g.Count() + " " + g.Key))); foreach (string k in new[] { "CG_HOME", "CG_USER" }) v[k] = Environment.GetEnvironmentVariable(k);
            Action<string, string, Action<Doors>, SafeHandle, Thread> many = (name, parts, how, token, meanwhile) => {
                var d = new Doors(sid) { Loop = loop }; how(d); d.Shut(true); try { foreach (string part in parts.Split(' ')) { set++; if (meanwhile != null) meanwhile.Start(); string file = @"C:\cg\why" + set + ".txt"; Console.WriteLine("-- " + name + ": " + part);
                    using (var log = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var job = Win.Job()) { Network.Join(job, network); Started p; try { p = Win.Start(token, "\"" + Me + "\" " + (shown(part) ? part : "try " + part + " " + set + " \"" + Environment.GetEnvironmentVariable("CG_HOME") + "\""), @"C:\cg", v, new SafeHandle[] { job }, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false), null, shown(part)); } catch (Exception e) { Console.WriteLine("     not started: " + e.Message); continue; }
                        using (p) if (shown(part)) { p.Wait(part == "link" ? 9000 : 16000); var b = new Bitmap(720, 420); using (var g = Graphics.FromImage(b)) if (part == "link") { var r = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var big = new Bitmap(r.Width, r.Height)) { using (var c = Graphics.FromImage(big)) c.CopyFromScreen(0, 0, 0, 0, big.Size); g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(big, 0, 0, 720, 420); } Windows(0); } else g.CopyFromScreen(0, 0, 0, 0, b.Size); shots.Add(new KeyValuePair<string, Bitmap>(name, b)); Win.TerminateJobObject(job, 0); } else Console.WriteLine("     " + (p.Wait(part == "works" ? 170000 : 100000) ? "ended with " + p.Code.ToString("x") : "did not end")); }
                    if (part == "self") { foreach (string x in System.Text.RegularExpressions.Regex.Split(File_(file), @"(?m)^@@ ").Skip(1)) { int q = x.IndexOf('\n'); var told = Self.Told(x.Substring(q), ours); string s = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(x.Substring(q), "raw:[A-Za-z0-9+/=]+", "raw"), @"\s+", " "); Console.WriteLine("     " + (told.Count > 0 ? "TOLD    " : "nothing ") + x.Substring(0, q).Trim().PadRight(52) + string.Join(",", told).PadRight(14) + s.Substring(0, Math.Min(90, s.Length))); } continue; }
                    foreach (string l in File_(file).Split('\n')) if (l.Trim() != "") Console.WriteLine("     " + (l.Length > 260 ? l.Substring(0, 260) : l).Trim()); } } finally { d.Shut(false); }
            };
            Action<string, string, Action<Doors>, SafeHandle> one = (name, parts, how, token) => many(name, parts, how, token, null); Action<Doors> all = d => { }; Win.Privilege("SeTcbPrivilege");
            // what does the dialog for a file wait for, and what does a microphone need?
            using (var free = Win.Less(t, Doors.Groups)) using (var every = Win.Less(t)) using (var pass = Win.Less(t, Doors.Groups)) {
                foreach (var x in new[] { free, every, pass }) { Win.Trust(x, Level); Win.Policy(x, 0); } Desktop.See(sid); string cdb = Environment.GetEnvironmentVariable("CG_CDB"); int me = Process.GetCurrentProcess().Id, round = 0;
                // writes down where the program stands, some seconds after its start
                Func<Thread> watch = () => { int r = round++; return new Thread(() => { var known = Process.GetProcessesByName("Proof").Select(x => x.Id).ToList(); var clock = Stopwatch.StartNew(); int id = 0; while (id == 0 && clock.ElapsedMilliseconds < 5000) { id = Process.GetProcessesByName("Proof").Select(x => x.Id).FirstOrDefault(x => !known.Contains(x)); Thread.Sleep(50); } clock.Restart(); foreach (int at in new[] { 1500, 3000, 5000, 8000, 11000 }) { while (clock.ElapsedMilliseconds < at) Thread.Sleep(50); if (id != 0 && !string.IsNullOrEmpty(cdb)) Ways.Run(cdb, "-pv -p " + id + " -c \".dump /o /m C:\\cg\\d" + r + "-" + at.ToString("00000") + ".dmp; q\"", 20); } }) { IsBackground = true }; };
                Action<string, string, Action<Doors>, SafeHandle> dump = (name, parts, how, token) => many(name, parts, how, token, watch());
                foreach (string x in new[] { "_CLUSTER_NETWORK_NAME_", "_CLUSTER_NETWORK_HOSTNAME_", "_CLUSTER_NETWORK_FQDN_", "COMPUTERNAME", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE" }) v[x] = "PC"; v.Remove("LOGONSERVER");
                string log = Path.Combine(home, "engine.log"); int dumps = 0;
                Action<string, string, bool, Action<Doors>, SafeHandle> engine = (name, flags, see, how, token) => {
                    if (see) Desktop.See(sid); else Desktop.Open(sid, true); var d = new Doors(sid) { Loop = loop }; how(d); d.Shut(true); File.Delete(log); Console.WriteLine("-- " + name + (see ? "" : ", without the screen") + (flags == "" ? "" : ", " + flags)); string got = "";
                    try { using (var job = Win.Job()) { Network.Join(job, network); using (Win.Start(token, "\"C:\\cg\\electron\\electron.exe\" --proxy-server=http://127.0.0.1:7171 " + flags + " C:\\cg\\engine", @"C:\cg", v, new SafeHandle[] { job }, null, null, true)) {
                        Action read = () => { try { got = File_(log); } catch (IOException) { } }; var clock = Stopwatch.StartNew(); while (clock.ElapsedMilliseconds < 40000 && !got.Contains("ask first")) { Thread.Sleep(50); read(); } Console.WriteLine("     " + got.Split('\n')[0].Trim() + " (after " + clock.ElapsedMilliseconds / 1000 + " s)");
                        foreach (string which in new[] { "first", "second" }) { while (clock.ElapsedMilliseconds < 80000 && !got.Contains("ask " + which)) { Thread.Sleep(20); read(); } if (!got.Contains("ask " + which)) break; clock.Restart(); int by = 0; IntPtr top = IntPtr.Zero; long frame = 0; bool there = false; var at = new Queue<int>(new[] { 3000, 7000 });
                            while (clock.ElapsedMilliseconds < 60000 && !there) { EnumWindows((w, x) => { if (Hands.Class(w) == "#32770" && IsWindowVisible(w)) { int id; GetWindowThreadProcessId(w, out id); string n = "?"; try { n = Process.GetProcessById(id).ProcessName; } catch (ArgumentException) { } if (n == "electron") { top = w; by = id; } } return true; }, IntPtr.Zero); if (top != IntPtr.Zero) { if (frame == 0) frame = clock.ElapsedMilliseconds; there = Hands.Line(top); }
                                if (!there && at.Count > 0 && clock.ElapsedMilliseconds > at.Peek() && dumps < 6) { int s = at.Dequeue(); if (by == 0) by = Process.GetProcessesByName("electron").OrderBy(x => x.StartTime).Select(x => x.Id).First(); Ways.Run(cdb, "-pv -p " + by + " -c \".dump /o /m C:\\cg\\d" + dumps++ + ".dmp; q\"", 20); Console.WriteLine("     written down at " + s + " ms as d" + (dumps - 1)); } Thread.Sleep(30); }
                            Console.WriteLine("     the " + which + " time: frame after " + frame + " ms, " + (there ? "ready after " + clock.ElapsedMilliseconds + " ms" : "NOT READY")); Thread.Sleep(1000); Hands.Close(top); clock.Restart(); }
                        Win.TerminateJobObject(job, 0); } } } finally { d.Shut(false); Desktop.Open(sid, true); }
                };
                Action<string> allow = s => { foreach (string x in new[] { "microphone", @"microphone\NonPackaged" }) using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid.Value + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + x)) k.SetValue("Value", s); };
                allow("Allow"); engine("as in the app", "", true, all, free); engine("nothing closed, every group", "", true, d => d.Part = 0, every); engine("every group", "", true, all, every);
                foreach (string g in Doors.Groups) { string back = g; using (var some = Win.Less(t, Doors.Groups.Where(x => x != back).ToArray())) { Win.Trust(some, Level); Win.Policy(some, 0); engine("nothing closed, with the group " + back, "", true, d => d.Part = 0, some); engine("with the group " + back, "", true, all, some); one("with the group " + back, "sound", all, some); } }
                one("as in the app", "sound", all, free);
                foreach (string f in new[] { "--disable-features=AudioServiceOutOfProcess", "--disable-features=EnforceSystemEchoCancellation", "--disable-features=AppCapabilityAccess" }) engine("as in the app", f, true, all, free);
                using (var few = Win.Less(t, Doors.Groups)) { Win.Trust(few, Level); engine("rights over files as usual", "", true, all, few); } Desktop.Open(sid, true);
            }
            var sheet = new Bitmap(720 * 5, 450 * 2); using (var g = Graphics.FromImage(sheet)) for (int i = 0; i < shots.Count; i++) { g.DrawImage(shots[i].Value, i % 5 * 720, i / 5 * 450 + 30); g.DrawString(shots[i].Key, new Font("Segoe UI", 14), Brushes.White, i % 5 * 720 + 5, i / 5 * 450); } sheet.Save(@"C:\cg\sheet.jpg", System.Drawing.Imaging.ImageFormat.Jpeg);
        }
        return 0;
    }

    /// Notifications and folder windows in a second account: refused by Windows as such, or by one of the measures? From nothing but the account to all of them
    static int Feel() {
        SetErrorMode(3); string password = Account.Password(); Account.Make(Name, "Test of Claude Guard", password, true); var sid = Account.Sid(Name); var t = Account.Enter(Name, password); IntPtr hive = Account.Load(t, Name); var v = Account.Variables(t); int session = Process.GetCurrentProcess().SessionId; Win.Session(t, session); Desktop.Names(session, sid, true); string home = v["USERPROFILE"];
        Desktop.Open(sid, false); int network = Network.Make("Claude Guard test"); var loop = Network.Cards(network); v["CG_HERE"] = Environment.GetEnvironmentVariable("CG_HERE"); int n = 0, mask = 0x1F; var doing = new[] { "dialog", "verb" };
        Action<string, SafeHandle, int, bool> one = (name, token, doors, apart) => {
            var d = new Doors(sid) { Loop = loop, Part = doors, Mask = mask }; if (doors != 0) d.Shut(true); try { foreach (string what in doing) { string file = @"C:\cg\feel" + n++ + ".txt"; Console.WriteLine("-- " + name + ": " + what);
                using (var log = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var job = Win.Job()) { if (apart) Network.Join(job, network); try { using (var p = Win.Start(token, "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" + v["CG_HERE"] + "\\feel.ps1\" " + what, @"C:\cg", v, new SafeHandle[] { job }, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false))) { Console.WriteLine("     " + (p.Wait(what == "reach" || what == "verb" ? 90000 : 25000) ? "ended with " + p.Code.ToString("x") : "did not end")); Folders(); if (what == "toast") Screen(@"C:\cg\feel" + n + ".jpg"); } } catch (Exception e) { Console.WriteLine("     not started: " + e.Message); } }
                foreach (string l in File_(file).Split('\n')) if (l.Trim() != "") Console.WriteLine("     " + (l.Length > 1500 ? l.Substring(0, 1500) : l).Trim()); } } finally { if (doors != 0) d.Shut(false); }
        };
        foreach (string x in new[] { "_CLUSTER_NETWORK_NAME_", "_CLUSTER_NETWORK_HOSTNAME_", "_CLUSTER_NETWORK_FQDN_", "COMPUTERNAME", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE" }) v[x] = "PC"; v.Remove("LOGONSERVER"); Desktop.See(sid);
        // with the counters of Windows' windows, which the dialogs need to be fast (without them 0.4 to 1.8 s instead of 0.1), and nothing else of your sign-in's shared memory: more of it changed nothing
        Desktop.Counters(session, sid, true);
        using (var app = Win.Less(t, Doors.Groups)) {
            Win.Policy(app, 0); Win.Trust(app, 8000); Win.Mark(home, false, 8000); Win.Mark(@"USERS\" + sid.Value, true, 8000); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, 8000); one("only another account", t, 0, false); one("everything, with less trust", app, 31, true);
        } Desktop.Close(sid); return 0;
    }
    /// The account's folders on another drive: by the variables that its programs get, and by its settings as well
    static int Elsewhere() {
        SetErrorMode(3); string password = Account.Password(); Account.Make(Name, "Test of Claude Guard", password, true); var sid = Account.Sid(Name); int session = Process.GetCurrentProcess().SessionId, network = Network.Make("Claude Guard test"), n = 0; var loop = Network.Cards(network);
        bool other = Directory.Exists(@"D:\") && new DriveInfo("D").DriveFormat == "NTFS"; string to = (other ? @"D:\cg place" : @"C:\cg place") + @"\Account"; Directory.CreateDirectory(to); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); foreach (var s in new[] { new SecurityIdentifier("S-1-5-18"), new SecurityIdentifier("S-1-5-32-544"), sid }) acl.AddAccessRule(new FileSystemAccessRule(s, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(to, acl); Win.Mark(to, false, 8000); Console.WriteLine("the other place: " + to);
        const string shell = @"\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"; Func<string, string> size = d => { long all = 0; int files = 0; var most = new List<KeyValuePair<long, string>>(); try { foreach (string f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)) try { long l = new FileInfo(f).Length; all += l; files++; most.Add(new KeyValuePair<long, string>(l, f.Substring(d.Length))); } catch (IOException) { } } catch (Exception e) { return "? " + e.Message; } return files + " files, " + all / 1024 + " KB: " + string.Join("; ", most.OrderByDescending(m => m.Key).Take(6).Select(m => m.Value + " " + m.Key / 1024)); };
        foreach (string how in new[] { "as usual", "by variables", "by variables and settings", "by variables, once more" }) {
            Console.WriteLine("-- " + how); var t = Account.Enter(Name, password); IntPtr hive = Account.Load(t, Name); var v = Account.Variables(t); string home = v["USERPROFILE"]; Win.Session(t, session); Desktop.Names(session, sid, true); Desktop.See(sid);
            using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid.Value + shell)) foreach (var x in new[] { new[] { "AppData", @"AppData\Roaming" }, new[] { "Local AppData", @"AppData\Local" } }) k.SetValue(x[0], (how.EndsWith("settings") ? to : "%USERPROFILE%") + "\\" + x[1], Microsoft.Win32.RegistryValueKind.ExpandString);
            // once more, as a sign-in reads these settings when it begins
            if (how.EndsWith("settings")) { Account.Unload(t, hive); t.Dispose(); Thread.Sleep(1500); t = Account.Enter(Name, password); hive = Account.Load(t, Name); v = Account.Variables(t); Win.Session(t, session); }
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\hivelist")) foreach (string name in k.GetValueNames().Where(x => x.Contains(sid.Value))) Console.WriteLine("     settings are in " + k.GetValue(name)); foreach (string x in new[] { "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TEMP" }) Console.WriteLine("     Windows gives " + x + " = " + v[x]);
            if (how != "as usual") { v["USERPROFILE"] = to; v["HOMEDRIVE"] = to.Substring(0, 2); v["HOMEPATH"] = to.Substring(2); v["APPDATA"] = to + @"\AppData\Roaming"; v["LOCALAPPDATA"] = to + @"\AppData\Local"; v["TEMP"] = v["TMP"] = to + @"\AppData\Local\Temp"; foreach (string d in new[] { v["APPDATA"], v["TEMP"] }) Directory.CreateDirectory(d); }
            v["CG_TO"] = to; Win.Mark(home, false, 8000); Win.Mark(@"USERS\" + sid.Value, true, 8000); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, 8000); var doors = new Doors(sid) { Loop = loop }; doors.Shut(true); doors.Nowhere(t); string file = @"C:\cg\elsewhere" + n++ + ".txt";
            using (var app = Win.Less(t, Doors.Groups)) { Win.Trust(app, 8000); Win.Policy(app, 0); using (var log = File.Open(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) using (var job = Win.Job()) { Network.Join(job, network); using (var p = Win.Start(app, "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" + Environment.GetEnvironmentVariable("CG_HERE") + "\\place.ps1\"", @"C:\cg", v, new SafeHandle[] { job }, new SafeFileHandle(log.SafeFileHandle.DangerousGetHandle(), false))) Console.WriteLine("     " + (p.Wait(150000) ? "ended with " + p.Code : "did not end")); } }
            foreach (string l in File_(file).Split('\n')) if (l.Trim() != "") Console.WriteLine("     " + l.Trim()); doors.Shut(false); Account.Unload(t, hive); t.Dispose(); Thread.Sleep(1500); Console.WriteLine("     usual place: " + size(home)); Console.WriteLine("     other place: " + size(to));
        } return 0;
    }
    /// Folder windows, and whose they are
    static void Folders() { EnumWindows((w, x) => { if (IsWindowVisible(w) && (Hands.Class(w) == "CabinetWClass" || Hands.Class(w) == "#32770" || Hands.Class(w).StartsWith("Chrome_WidgetWin") || Hands.Class(w) == "Windows.UI.Core.CoreWindow")) { var s = new StringBuilder(200); GetWindowText(w, s, 200); int id; GetWindowThreadProcessId(w, out id); string who = "?"; try { SafeFileHandle k; IntPtr h = Win.OpenProcess(0x1000, false, id); Win.OpenProcessToken(h, 8, out k); using (k) using (var i = new WindowsIdentity(k.DangerousGetHandle())) who = i.Name.Split('\\').Last() == Name ? "the second account" : "yours"; Win.CloseHandle(h); } catch (Exception) { } string p = "?"; try { p = Process.GetProcessById(id).ProcessName; } catch (Exception) { } Console.WriteLine("     window of " + who + ", " + p + ": " + s); if (Hands.Class(w) == "CabinetWClass" || who == "the second account") Hands.Close(w); } return true; }, IntPtr.Zero); }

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
                network = Network.Make("Claude Guard test"); foreach (var j in w.Jobs) Network.Join(j, network); var pass = new Passage(network, 0, () => vpn, () => null, () => null, h => Places.Refuse(h, new byte[0][])); w.Port = pass.Port; w.End += () => { pass.Dispose(); Network.Remove(network); };
            }
            if (option != "account") { Firewall.Shut(sid, network, Console.WriteLine); w.End += () => Firewall.Open(false, Console.WriteLine); }
            if (option.StartsWith("guard")) { w.Token = Win.Less(t, Doors.Groups.Where(g => option != "guardmic" || g != Doors.Here).ToArray()); if (option == "guardless") w.Token = Win.Kept(w.Token); if (option == "guardmic") foreach (string x in new[] { "microphone", @"microphone\NonPackaged" }) using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid.Value + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + x)) k.SetValue("Value", "Allow"); if (option == "guardjob") Win.Limit(w.Jobs[0], true); { Win.Trust(w.Token, Level); Win.Policy(w.Token, 0); string home = w.Variables["USERPROFILE"]; File.WriteAllText(Path.Combine(home, ".curlrc"), "ssl-revoke-best-effort\n"); Win.Mark(home, false, Level); Win.Mark(@"USERS\" + sid.Value, true, Level); Win.Mark(@"USERS\" + sid.Value + "_Classes", true, Level); } using (var k = Microsoft.Win32.Registry.Users.CreateSubKey(sid.Value + @"\Software\Microsoft\Windows\CurrentVersion\Internet Settings")) { k.SetValue("ProxyEnable", 1); k.SetValue("ProxyServer", "127.0.0.1:" + w.Port); k.SetValue("AutoDetect", 0); } var doors = new Doors(sid) { Loop = Network.Cards(network) };
                foreach (string v in new[] { "_CLUSTER_NETWORK_NAME_", "_CLUSTER_NETWORK_HOSTNAME_", "_CLUSTER_NETWORK_FQDN_", "COMPUTERNAME", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE" }) w.Variables[v] = "PC"; w.Variables.Remove("LOGONSERVER"); w.Variables["NODE_OPTIONS"] = "--require \"C:/cg/localhost/localhost.js\""; w.Variables["PYTHONPATH"] = @"C:\cg\localhost";
                // as in the app, with the switch for keys, logins and history closed. What another user of this PC could open anyway is not the question
                string yours = Environment.GetEnvironmentVariable("CG_HOME"); var time = Stopwatch.StartNew(); int all = 0; var open = new Yours(sid, yours) { Say = Console.WriteLine, Far = n => all = n }; var shut = open.Open(Environment.GetEnvironmentVariable("CG_KEYS") == "open", Doors.Programs().Concat(new[] { Path.Combine(yours, "v2rayN"), @"C:\Tools\v2rayN" }), new string[0]); Console.WriteLine("files opened: " + all + " in " + time.ElapsedMilliseconds + " ms; closed: " + string.Join(", ", shut)); time.Restart(); all = 0; open.Open(false, shut.Where(s => s[0] != '!'), shut); Console.WriteLine("again: " + all + " in " + time.ElapsedMilliseconds + " ms"); w.End += () => { time.Restart(); open.Close(shut); Console.WriteLine("files closed again in " + time.ElapsedMilliseconds + " ms"); };
                 var clock = Stopwatch.StartNew(); Console.WriteLine(doors.Shut(true)); if (option != "guardpass") Console.WriteLine("network folders lead to " + doors.Nowhere(t)); foreach (string f in (Environment.GetEnvironmentVariable("CG_SHUT") ?? "").Split('|').Where(x => File.Exists(x) || Directory.Exists(x))) Console.WriteLine("permissions of " + f + ": " + new FileInfo(f).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access)); Console.WriteLine("closed in " + clock.ElapsedMilliseconds + " ms"); w.End += () => Console.WriteLine(doors.Shut(false)); }
        }
        w.Variables["CG_PORT"] = "" + w.Port; foreach (string k in new[] { "CG_KNOWN", "CG_DNS", "CG_ROUTER", "CG_SHUT", "CG_HOME" }) w.Variables[k] = Environment.GetEnvironmentVariable(k); File.WriteAllText(@"C:\cg\own.txt", w.Variables["CG_OWN"] = string.Join("|", Self.Own().Select(o => o.Key + "=" + o.Value))); return w;
    }
    static int Try(string part, int set, string home) {
        IEnumerable<Way> all = part == "path" ? Hands.Paths(Environment.GetEnvironmentVariable("CG_HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE")) : part == "shares" ? Shares.All(set) : part == "sound" ? Hands.Sound() : part == "choose" ? Hands.Choose() : part == "pictures" ? Hands.Pictures() : part == "edge" ? Hands.Edge() : part == "self" ? Self.All() : part == "search" ? new[] { new Way { Name = "everything that can be read", Patience = 420, Do = () => Self.Search(Environment.GetEnvironmentVariable("CG_OWN").Split('|').Select(x => x.Split(new[] { '=' }, 2)).Select(x => new KeyValuePair<string, string>(x[0], x[1])).Concat(new[] { new KeyValuePair<string, string>("IPv4", Environment.GetEnvironmentVariable("CG_KNOWN").Split(' ')[0]), new KeyValuePair<string, string>("IPv6", "2001:db8:10:20"), new KeyValuePair<string, string>("router", Environment.GetEnvironmentVariable("CG_ROUTER")) }).ToList(), 330) } } : part == "local" ? Hands.Local() : part == "yours" ? Hands.Yours(home) : part == "private" ? Ways.Private(home) : part == "out" ? Ways.Out(set) : part == "works" ? Ways.Works() : part == "cards" ? Ways.Works().Take(1).Concat(Ways.Read(false).Where(w => w.Name == "list of network cards" || w.Name == "DHCP service")) : part == "drive" ? Ways.Out(set).Where(w => w.Name.StartsWith("39 ")) : part == "reach" ? Reach.All(@"C:\cg\aim.txt").Concat(Hands.All(@"C:\cg\aim.txt")) : Ways.Read(true); if (part == "shares") { var list = all.ToList(); var each = new string[list.Count]; System.Threading.Tasks.Parallel.For(0, list.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 10 }, i => each[i] = list[i].Try()); for (int i = 0; i < each.Length; i++) Console.WriteLine("@@ " + list[i].Name + "\n" + each[i].TrimEnd()); Console.Out.Flush(); Environment.Exit(0); }
        foreach (var w in all) { string got = w.Try(); Console.WriteLine("@@ " + w.Name + "\n" + got.TrimEnd()); Console.Out.Flush(); }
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
