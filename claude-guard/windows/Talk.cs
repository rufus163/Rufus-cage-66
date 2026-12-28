// How the window talks to the service: one line there, one line back, over a pipe that you can use and Claude's account cannot.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

/// One line of the check, as the window shows it
class Row { public string Group, Title, Value = "", Why = "", Fix = "", Short = ""; public int Level; public bool Chosen; public List<string> Tags = new List<string>(); public string Do = "", DoName = ""; }
/// One of the protections. `Part`: "A" for what Claude's servers see of your connection, "B" for what Claude can read on this PC. `Open`: switched off.
/// `Off`: what that means. `Lock`: why it cannot be switched off
class Switch { public string Id, Title, Text, Part = "B", Off = "", Lock = ""; public bool Open; }
/// What the check comes to, in one line. `Kind`: "busy", "ask", "no", "less" or "safe"
class Verdict { public string Kind = "", Title = "", Text = ""; }
/// What the service knows, for the window
class State {
    public string Phase = "", Problem = "", Version = "", Latest = "", Pause = "", Pausing = ""; public int Percent, Port, Passed, Refused; public bool Busy, Checked, Good, Running, Unguarded; public string When = "";
    /// Something that the window says besides: a warning, and how far the download of Claude Code is. `Opened`: "claude", "terminal"
    public string Warn = "", Code = "", Home = ""; public List<string> Opened = new List<string>(); public List<Switch> Switches = new List<Switch>();
    public List<Row> Rows = new List<Row>(); public List<string> Confirmed = new List<string>(), Folders = new List<string>(), New = new List<string>(), Drives = new List<string>();
    /// The Claude app ended and started itself anew. It may see the screen only if Claude Guard started it, so Windows' own dialogs stay empty in it
    public bool Restarted;
    /// Another Claude, without protection, was opened while the one in here is open
    public bool Loose;
}

static class Talk {
    const string Name = "Claude Guard"; public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 64 << 20 };
    /// In the service. `claude`: the account that may not, or null. `answer`: gets the line, the caller's session, who it is, and whether they can use a folder themselves
    public static void Listen(Func<SecurityIdentifier> claude, Func<string, int, SecurityIdentifier, Func<string, bool>, string> answer) {
        for (int i = 0; i < 4; i++) new Thread(() => { for (;;) try { One(claude(), answer); } catch (Exception) { Thread.Sleep(200); } }) { IsBackground = true }.Start();
    }
    static void One(SecurityIdentifier claude, Func<string, int, SecurityIdentifier, Func<string, bool>, string> answer) {
        var who = new PipeSecurity(); if (claude != null) who.AddAccessRule(new PipeAccessRule(claude, PipeAccessRights.FullControl, AccessControlType.Deny)); who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier("S-1-5-2"), PipeAccessRights.FullControl, AccessControlType.Deny));
        who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier("S-1-5-18"), PipeAccessRights.FullControl, AccessControlType.Allow)); foreach (string s in new[] { "S-1-5-4", "S-1-5-32-544" }) who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(s), PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        using (var p = new NamedPipeServerStream(Name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, who)) {
            p.WaitForConnection(); int session; GetNamedPipeClientSessionId(p.SafePipeHandle, out session); string line = Read(p, 1 << 16); if (line == null) return; SecurityIdentifier sid = null; p.RunAsClient(() => { using (var i = WindowsIdentity.GetCurrent(TokenAccessLevels.Query)) sid = i.User; });
            if (claude != null && sid == claude) return; string said; try { said = answer(line, session, sid, folder => { bool may = false; p.RunAsClient(() => { using (var h = Win.CreateFile(folder, Opening.Mine, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero)) may = !h.IsInvalid; }); return may; }); } catch (Exception e) { said = Json.Serialize(new Dictionary<string, object> { { "error", e.Message } }); } var b = Encoding.UTF8.GetBytes(said + "\n"); p.Write(b, 0, b.Length); p.Flush(); p.WaitForPipeDrain();
        }
    }
    /// In the window, which has the rights of an ordinary program. Null: the service is not there, and `Why` says how that showed
    public static string Say(object what, int wait = 3000) {
        try {
            using (var p = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Impersonation)) {
                p.Connect(wait); int id; if (!GetNamedPipeServerProcessId(p.SafePipeHandle, out id)) { Why = "Windows does not say who answers"; return null; }
                // another program could have made a pipe of this name first: only the service itself will do
                int real = Setup.Runs(); if (real != id) { Why = real == 0 ? "it does not run" : "another program answers in its place"; return null; }
                var b = Encoding.UTF8.GetBytes(Json.Serialize(what) + "\n"); p.Write(b, 0, b.Length); string said = Read(p, 64 << 20); if (said == null) Why = "it stopped in the middle"; return said; }
        } catch (TimeoutException) { Why = Setup.Runs() == 0 ? "it does not run" : "it is busy, or stuck"; return null; } catch (IOException e) { Why = e.Message.TrimEnd('.'); return null; } catch (UnauthorizedAccessException) { Why = "Windows does not let this window talk to it"; return null; }
    }
    public static string Why = "";
    static string Read(Stream s, int most) { var all = new MemoryStream(); var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { all.Write(b, 0, n); if (b[n - 1] == 10) return Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length - 1); if (all.Length > most) return null; } return null; }
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientSessionId(Microsoft.Win32.SafeHandles.SafePipeHandle p, out int session);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle p, out int id);
}
