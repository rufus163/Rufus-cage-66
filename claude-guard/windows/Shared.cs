// Folders outside of your own one that you give to Claude. Those in it, and on drives without permissions of their own, are open to it already.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

static class Shared {
    const FileSystemRights Pass = FileSystemRights.Traverse | FileSystemRights.Synchronize;
    static string Clean(string folder) { return Path.GetFullPath(folder).TrimEnd('\\'); }
    /// Null, or why a folder cannot be given away. `home`: your own folder
    public static string Wrong(string folder, string home) {
        string f; try { f = Clean(folder); } catch (Exception) { return "This is not a folder."; } if (folder.StartsWith(@"\\")) return "This folder is on another computer. Claude has no way there."; if (f.Length < 4) return "Give Claude a folder, not a whole drive."; if (!Directory.Exists(f)) return "This folder does not exist.";
        if (new DriveInfo(f.Substring(0, 2)).DriveFormat != "NTFS" && new DriveInfo(f.Substring(0, 2)).DriveFormat != "ReFS") return "This drive has no permissions for each folder (" + new DriveInfo(f.Substring(0, 2)).DriveFormat + "), so Claude can use all of it already.";
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); Func<string, string, bool> inside = (a, b) => (a + "\\").StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        foreach (string d in new[] { windows, data, Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }) if (!string.IsNullOrEmpty(d) && (inside(f, d) || inside(d, f))) return "This folder belongs to Windows or its programs.";
        string own = Store.Place; if (own != null && (inside(f, own) || inside(own, f))) return "Claude itself is in this folder."; if (inside(f, home)) return "Claude can use this one already: your own folder is open to it."; if (inside(f, Path.Combine(Path.GetPathRoot(windows), "Users"))) return "This folder belongs to somebody else.";
        return null;
    }
    /// Takes back what version 1.0 did to a folder that was given to Claude: a line in its permissions, its mark, and the way to it
    public static void Old(string folder, SecurityIdentifier claude) {
        string f = Clean(folder); if (!Directory.Exists(f)) return; var acl = Directory.GetAccessControl(f, AccessControlSections.Access); acl.PurgeAccessRules(claude); Directory.SetAccessControl(f, acl); Win.Mark(f, false, 0); for (string d = Path.GetDirectoryName(f); d != null; d = Path.GetDirectoryName(d)) Way(d, claude, false);
    }
    static void Way(string d, SecurityIdentifier claude, bool on) {
        // only this one rule, and only for this one folder. (Set the usual way, Windows would go through everything below it: minutes, for your whole user folder)
        using (var h = Win.CreateFile(d, 0x60000, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) { var was = h.IsInvalid ? null : Win.Security(h); var b = was == null ? null : Win.Allow(was, claude, on ? (int)Pass : 0); if (b != null && !Win.Security(h, b) && on) throw new System.ComponentModel.Win32Exception(); }
    }
    public static bool Same(string a, string b) { return string.Equals(Clean(a), Clean(b), StringComparison.OrdinalIgnoreCase); }
}
