// Folders of yours that you give to Claude. Without one it can only use its own, as your files are closed to its account.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

static class Shared {
    const FileSystemRights Use = FileSystemRights.Modify | FileSystemRights.Synchronize, Pass = FileSystemRights.Traverse | FileSystemRights.Synchronize;
    static string Clean(string folder) { return Path.GetFullPath(folder).TrimEnd('\\'); }
    /// Null, or why a folder cannot be given away. `home`: your own folder
    public static string Wrong(string folder, string home) {
        string f; try { f = Clean(folder); } catch (Exception) { return "This is not a folder."; } if (folder.StartsWith(@"\\")) return "This folder is on another computer. Claude has no way there."; if (f.Length < 4) return "Give Claude a folder, not a whole drive."; if (!Directory.Exists(f)) return "This folder does not exist.";
        if (new DriveInfo(f.Substring(0, 2)).DriveFormat != "NTFS" && new DriveInfo(f.Substring(0, 2)).DriveFormat != "ReFS") return "This drive has no permissions for each folder (" + new DriveInfo(f.Substring(0, 2)).DriveFormat + "), so Claude would get all of it. Choose a folder on another drive.";
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); Func<string, string, bool> inside = (a, b) => (a + "\\").StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        foreach (string d in new[] { windows, data, Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) }) if (!string.IsNullOrEmpty(d) && (inside(f, d) || inside(d, f))) return "This folder belongs to Windows or its programs.";
        if (inside(home, f)) return "Your whole user folder would include your keys, logins and browsers. Choose a folder in it.";
        foreach (string x in new[] { "AppData", ".ssh", ".aws", ".gnupg", ".kube", ".docker", ".azure", ".config" }) if (inside(f, Path.Combine(home, x)) || inside(Path.Combine(home, x), f)) return "This folder has keys, logins or browser data in it.";
        return null;
    }
    /// Lets Claude's account use a folder with all that is in it, or no longer. On the way there it may only pass through, not look around
    public static void Folder(string folder, SecurityIdentifier claude, bool on) {
        string f = Clean(folder); if (!Directory.Exists(f)) return; var both = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var acl = Directory.GetAccessControl(f, AccessControlSections.Access); acl.PurgeAccessRules(claude); if (on) acl.AddAccessRule(new FileSystemAccessRule(claude, Use, both, PropagationFlags.None, AccessControlType.Allow)); Directory.SetAccessControl(f, acl); Win.Mark(f, false, on ? Wall.Trust : 0);
        for (string d = Path.GetDirectoryName(f); d != null; d = Path.GetDirectoryName(d)) Way(d, claude, on || Kept.List("folders").Any(o => !Same(o, f) && (Clean(o) + "\\").StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)));
    }
    static void Way(string d, SecurityIdentifier claude, bool on) {
        // only when it is not so already, and only this one rule: what else is there stays as it is
        var acl = Directory.GetAccessControl(d, AccessControlSections.Access); var mine = acl.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Where(r => r.IdentityReference.Equals(claude) && r.AccessControlType == AccessControlType.Allow && r.InheritanceFlags == InheritanceFlags.None).ToList();
        if (on == mine.Count > 0) return; if (on) acl.AddAccessRule(new FileSystemAccessRule(claude, Pass, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow)); else foreach (var r in mine) acl.RemoveAccessRuleSpecific(r); Directory.SetAccessControl(d, acl);
    }
    public static bool Same(string a, string b) { return string.Equals(Clean(a), Clean(b), StringComparison.OrdinalIgnoreCase); }
}
