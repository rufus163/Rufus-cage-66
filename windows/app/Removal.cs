// Removes everything Claude Cage has put on this PC, whichever version it was: both apps, the engine with everything in it, the
// command, start-up items, settings and what native commands needed. Lists it first, and asks once. ../remove.cmd starts it from a
// download, `claudecage uninstall` from here. Your own files stay as they are; the folder it shared with the PC goes to the Recycle Bin.
// ../../macos/remove.sh is its twin.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

static partial class Goldcage {
    static int Uninstall() {
        string home = Place.Home.TrimEnd('\\'), here = Assembly.GetExecutingAssembly().Location, me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (Files.Within(local, home) || Files.Within(me, home) || Files.Within(Environment.GetFolderPath(Environment.SpecialFolder.Windows), home) || Path.GetPathRoot(home).Length >= home.Length) throw new Problem("GOLDCAGE_HOME is " + home + ", which cannot be Claude Cage's own folder.");
        if (Directory.Exists(home) && Directory.EnumerateFileSystemEntries(home).Any() && !new[] { @"profiles", @"app\goldcage.exe", @"src\app", "engine.log", "removed-" }.Any(x => x == "removed-" ? Directory.GetDirectories(home, "removed-*").Length > 0 : File.Exists(Path.Combine(home, x)) || Directory.Exists(Path.Combine(home, x))))
            throw new Problem(home + " is there, but does not look like Claude Cage's folder, so nothing was done.");
        if (Files.Within(here, home)) return FromOutside(home, here);      // it cannot delete itself where it is

        // ---------- what is there ----------
        var all = Profile.All().ToList(); var links = new[] { Place.Window, Place.Alone }.Select(Shortcut).Where(File.Exists).ToList(); bool engine = Engine.Installed, sandbox = all.Any(x => x["NATIVE_KEY"] != "");
        string pub = Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public"; var bin = new List<string>(); var stay = new List<string>();
        foreach (string w in all.Select(x => x["WORKSPACE"]).Concat(Old(home)).Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase)) if (Directory.Exists(w)) {
            string name = Path.GetFileName(w.TrimEnd('\\')); bool ours = pub.TrimEnd('\\').Equals(Path.GetDirectoryName(w.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase) && (name.Equals("cage", StringComparison.OrdinalIgnoreCase) || name.StartsWith("cage-", StringComparison.OrdinalIgnoreCase));
            if (ours) bin.Add(w); else stay.Add(w + ": the folder you chose for sharing files with it");
        }
        foreach (string f in Directory.GetFiles(me, "claudecage-*.tar.gz")) stay.Add(f + ": a backup you made; it has your logins in it");
        int kept = all.Sum(x => Kept(Path.Combine(x.Dir, @"pc\kept")) + (Directory.Exists(Path.Combine(x.Dir, "sync")) ? Directory.GetDirectories(Path.Combine(x.Dir, "sync")).Sum(y => Kept(Path.Combine(y, "old"))) : 0));
        if (!Directory.Exists(home) && !engine && links.Count == 0) { OnPath(false); Ui.Say("There is nothing of Claude Cage on this PC."); return 0; }

        Ui.Say(); Ui.Say("This will be deleted for good:"); if (links.Count > 0) Ui.Say("  - " + string.Join(" and ", links.Select(Path.GetFileNameWithoutExtension)) + ", in the Start menu");
        if (engine || Directory.Exists(home)) Ui.Say("  - " + home + " (" + Size(home) + "): the engine, Claude and Chrome in it, and with them your login, chats of Claude Code, bookmarks, and apps you added");
        if (kept > 0) Ui.Say("  - the older versions of your files, kept for undo (" + kept + "). Need one? Say no now, and get it back in the app first, under My PC > What Claude Changed");
        Ui.Say("  - its command, start-up items and settings" + (sandbox ? ", and what native commands needed. Windows asks for your permission for that" : ""));
        if (bin.Count > 0) { Ui.Say(); Ui.Say("This goes to the Recycle Bin, so you can still get things out of it:"); foreach (string w in bin) Ui.Say("  - " + w + " (" + Size(w) + "): the folder it shared with your PC, with what was saved in the cage's own Desktop, Documents and Downloads"); }
        Ui.Say(); Ui.Say("This stays:"); Ui.Say("  - your own files, as they are now, also where Claude worked in them"); foreach (string s in stay) Ui.Say("  - " + s);
        Ui.Say("  - WSL, Windows' own support for Linux" + (File.Exists(WslConfig) ? ", and the memory it may use (" + WslConfig + ")" : "") + ", as other programs may need it"); Ui.Say();
        if (!Ui.Ask("If Claude is still at work, let it finish first. Delete all of this?")) { Ui.Say("Nothing was changed."); return 1; }

        // ---------- end it ----------
        Ui.Say(); Ui.Step("Stopping it..."); CloseWindows(false);
        foreach (var x in all) { p = x; Login("off"); if (p["NATIVE_KEY"] != "") try { NativeOff(false); } catch (Problem e) { Ui.Warn(e.Message); } }
        Engine.Remove(); int parent; int.TryParse(Environment.GetEnvironmentVariable("CLAUDECAGE_PARENT"), out parent);
        for (int i = 0; i < 20; i++) { var left = Programs(home, parent); if (left.Count == 0) break; if (i > 2) foreach (var x in left) try { x.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } Thread.Sleep(300); }

        // ---------- delete it ----------
        Ui.Step("Deleting it..."); OnPath(false); foreach (string f in links) File.Delete(f);
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce")) k.DeleteValue("ClaudeCage", false);
        string aside = Path.GetDirectoryName(here); if (!Path.GetFileName(aside).StartsWith(Aside, StringComparison.OrdinalIgnoreCase)) aside = null;      // where a program that still runs can be moved, to go with the copy
        for (int i = 0; i < 10 && Directory.Exists(home); i++) { Wipe(home, aside); if (Directory.Exists(home)) Thread.Sleep(500); }      // a scanner may still look at one of them
        foreach (string w in bin) { if (!Directory.EnumerateFiles(w, "*", SearchOption.AllDirectories).Any(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))) Wipe(w, null); else Recycle(w); }

        var bad = links.Concat(bin).Concat(new[] { home }).Where(x => File.Exists(x) || Directory.Exists(x)).ToList();
        if (bad.Count > 0) { Ui.Say(); Ui.Warn("Almost everything is gone. Windows did not let this go, perhaps because a program still has it open. Delete it in Explorer:"); foreach (string f in bad) Ui.Warn("  - " + f); return 1; }
        Ui.Say(); Ui.Step("Claude Cage is gone from this PC."); Ui.Say((bin.Count > 0 ? "The shared folder is in the Recycle Bin; look there before you empty it. " : "") + "If you pinned one of the apps to the taskbar, unpin it."); return 0;
    }
    const string Aside = "ClaudeCage-removing-";
    /// A copy of this program does it, and goes too when it is done.
    static int FromOutside(string home, string here) {
        string dir = Path.Combine(Path.GetDirectoryName(home), Aside + Files.Random(4)), copy = Path.Combine(dir, "claudecage.exe"); Directory.CreateDirectory(dir); File.Copy(here, copy);
        var i = Run.Info(copy, Ui.Yes ? new[] { "-y", "uninstall" } : new[] { "uninstall" }); i.WorkingDirectory = dir; i.EnvironmentVariables["GOLDCAGE_HOME"] = home; using (var me = Process.GetCurrentProcess()) i.EnvironmentVariables["CLAUDECAGE_PARENT"] = me.Id.ToString();
        try { Environment.CurrentDirectory = dir; } catch (IOException) { }
        int rc = Run.Here(i); Environment.CurrentDirectory = Path.GetPathRoot(dir);
        Process.Start(new ProcessStartInfo(Run.System32("cmd.exe"), "/d /c for /l %i in (1,1,30) do @(ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\" 2>nul & if not exist \"" + dir + "\" exit)") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetPathRoot(dir) }); return rc;
    }
    static IEnumerable<string> Old(string home) {      // shared folders of profiles that were removed before
        return !Directory.Exists(home) ? new string[0] : Directory.GetDirectories(home, "removed-*").Select(d => Path.Combine(d, "config")).Where(File.Exists).SelectMany(File.ReadAllLines).Where(l => l.StartsWith("WORKSPACE=")).Select(l => l.Substring(10));
    }
    static int Kept(string dir) { return Directory.Exists(dir) ? Directory.EnumerateFileSystemEntries(dir).Count() : 0; }
    static string Size(string dir) {
        long n = 0; var todo = new Stack<string>(new[] { dir });
        while (todo.Count > 0) try { foreach (var x in new DirectoryInfo(todo.Pop()).EnumerateFileSystemInfos()) { if ((x.Attributes & FileAttributes.ReparsePoint) != 0) continue; var f = x as FileInfo; if (f == null) todo.Push(x.FullName); else n += f.Length; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return n > 1 << 30 ? (n / (double)(1 << 30)).ToString("0.0") + " GB" : Math.Max(1, n >> 20) + " MB";
    }
    static List<Process> Programs(string home, int but) {
        var all = new List<Process>(); int me; using (var x = Process.GetCurrentProcess()) me = x.Id;
        foreach (var x in Process.GetProcesses()) try { if (x.Id != me && x.Id != but && x.Id > 4 && Files.Within(x.MainModule.FileName, home)) all.Add(x); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }      // not ours, or gone
        return all;
    }
    /// Deletes a folder, but never what a link in it leads to. What Windows holds on to is moved to ASIDE, if there is such a place.
    static void Wipe(string dir, string aside) {
        try {
            foreach (var x in new DirectoryInfo(dir).GetFileSystemInfos()) {
                bool folder = (x.Attributes & FileAttributes.Directory) != 0;
                if (folder && (x.Attributes & FileAttributes.ReparsePoint) == 0) { Wipe(x.FullName, aside); continue; }
                try { x.Attributes = FileAttributes.Normal; x.Delete(); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; if (aside != null && !folder) try { File.Move(x.FullName, Path.Combine(aside, Files.Random(6))); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
            new DirectoryInfo(dir).Attributes = FileAttributes.Directory; Directory.Delete(dir);
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileOperation { public IntPtr Window; public uint Do; [MarshalAs(UnmanagedType.LPWStr)] public string From; [MarshalAs(UnmanagedType.LPWStr)] public string To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public IntPtr Names; [MarshalAs(UnmanagedType.LPWStr)] public string Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation(ref FileOperation o);
    static void Recycle(string path) { var o = new FileOperation { Do = 3, From = path + "\0", Flags = 0x40 | 0x10 | 0x4 | 0x4000 }; SHFileOperation(ref o); }      // allow undo, no question, no window; but do ask if it does not fit in the bin
}
