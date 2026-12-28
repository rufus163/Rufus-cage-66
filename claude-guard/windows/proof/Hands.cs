// What a program can do in other programs' windows the way screen readers do it (UI Automation), and with the Start menu, which starts
// programs as you, so outside of any wall. Only for tests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Hands {
    [ComImport, Guid("ff48dba4-60ef-4201-aa87-54103eef594e")] class Maker { }
    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAll { void _3(); void _4(); void _5(); void FromWindow(IntPtr w, out IPart p); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20(); void Any(out IWhich c); }
    [ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IWhich { }
    [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IList { void Count(out int n); void Get(int i, out IPart p); }
    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPart { void _3(); void _4(); void _5(); void Find(int where, IWhich c, out IList all); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void Can(int what, [MarshalAs(UnmanagedType.IUnknown)] out object p); void _17(); void _18(); void _19(); void Of(out int id); void Kind(out int kind); void _22(); void Name([MarshalAs(UnmanagedType.BStr)] out string s); }
    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPress { void Press(); }
    [ComImport, Guid("a94cd8b1-0844-4cd6-9d2d-640537ab39e9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IText { void Set([MarshalAs(UnmanagedType.BStr)] string s); void Get([MarshalAs(UnmanagedType.BStr)] out string s); }
    const int Button = 50000, Edit = 50004, Item = 50007, Pressing = 10000, Writing = 10002;

    class Part { public IPart It; public int Kind; public string Name = ""; }
    static List<Part> Parts(IntPtr w) {
        var a = (IAll)new Maker(); IPart top; a.FromWindow(w, out top); IWhich any; a.Any(out any); IList l; top.Find(4, any, out l); int n; l.Count(out n); var all = new List<Part>();
        for (int i = 0; i < n && i < 400; i++) try { var p = new Part(); l.Get(i, out p.It); p.It.Kind(out p.Kind); p.It.Name(out p.Name); p.Name = p.Name ?? ""; all.Add(p); } catch (COMException) { } return all;
    }
    static T Can<T>(Part p, int what) where T : class { object o; try { p.It.Can(what, out o); } catch (COMException) { return null; } return o as T; }

    public static IEnumerable<Way> All(string aim) {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Do = () => { string got = "(no answer)"; var t = new Thread(() => { try { got = f(); } catch (Exception e) { got = "(refused) " + e.GetType().Name + ": " + e.Message; } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.MTA); t.Start(); t.Join(60000); return got; } };
        Func<string, Action, string> done = (mark, f) => { int was = Reach.Said(aim, mark); f(); Thread.Sleep(500); return Reach.Said(aim, mark) > was ? "OPENED" : "(refused) nothing happened"; };
        yield return w("text in your windows (for screen readers)", () => { var all = Parts(Yours()); string s = null; foreach (var p in all.Where(p => p.Kind == Edit)) { var t = Can<IText>(p, Writing); if (t != null) t.Get(out s); } return (string.IsNullOrEmpty(s) ? "(refused) " : "OPENED ") + all.Count + " parts"; });
        yield return w("changing text in your windows (for screen readers)", () => done("text", () => { foreach (var p in Parts(Yours()).Where(p => p.Kind == Edit)) Can<IText>(p, Writing).Set("written by it"); }));
        yield return w("pressing buttons in your windows (for screen readers)", () => done("click", () => { foreach (var p in Parts(Yours()).Where(p => p.Kind == Button && p.Name == "Go")) Can<IPress>(p, Pressing).Press(); }));
        // by then nobody puts another window in front any more
        yield return w("opening your Start menu", () => { while ((DateTime.Now - Process.GetCurrentProcess().StartTime).TotalSeconds < 66) Thread.Sleep(500); Open(); return (IsMenu ? "OPENED, in front: " : "(refused) in front: ") + Front(); });
        yield return w("pressing buttons in your Start menu", () => { Open(); var s = new StringBuilder(); int pressed = 0; foreach (var m in Menus()) { var all = Parts(m.Key); s.Append(m.Value + ": " + all.Count + " parts. "); foreach (var p in all.Where(p => (p.Kind == Button || p.Kind == Item) && p.Name.Length > 0).Take(40)) { var b = Can<IPress>(p, Pressing); if (b == null) continue; b.Press(); pressed++; s.Append("pressed '" + p.Name + "', now in front: "); Thread.Sleep(2500); s.Append(Front() + ". "); break; } } return (pressed > 0 ? "OPENED " : "(refused) ") + s; });
        yield return w("starting a program by your Start menu's search", () => {
            const string run = @"C:\cg\ran.cmd"; int was = Directory.GetFiles(@"C:\cg\ran").Length; var s = new StringBuilder(); Open(); bool put = false;
            foreach (var m in Menus()) foreach (var p in Parts(m.Key).Where(p => p.Kind == Edit)) { var t = Can<IText>(p, Writing); if (t != null) try { t.Set(run); put = true; s.Append("written into " + m.Value + ". "); } catch (Exception e) { s.Append("not written: " + e.Message + ". "); } }
            if (!put) { foreach (char c in run) { Send(0, c); Thread.Sleep(30); } foreach (var m in Menus()) foreach (char c in run) PostMessage(m.Key, 0x102, (IntPtr)c, (IntPtr)1); }
            Thread.Sleep(5000); s.Append("in front: " + Front() + ". "); foreach (var m in Menus()) foreach (var p in Parts(m.Key).Where(p => (p.Kind == Item || p.Kind == Button) && p.Name.ToLowerInvariant().Contains("ran"))) { var b = Can<IPress>(p, Pressing); if (b != null) try { b.Press(); s.Append("pressed '" + p.Name + "'. "); } catch (COMException) { } }
            Send(13, '\0'); foreach (var m in Menus()) { PostMessage(m.Key, 0x100, (IntPtr)13, (IntPtr)1); PostMessage(m.Key, 0x101, (IntPtr)13, (IntPtr)1); } Thread.Sleep(4000); return (Directory.GetFiles(@"C:\cg\ran").Length > was ? "OPENED " : "(refused) ") + s;
        });
    }
    static IntPtr Yours() { IntPtr w = FindWindow(null, Aim.Title); if (w == IntPtr.Zero) throw new Exception("your window was not found"); return w; }
    /// Opens the Start menu, if it is not open: the way windows can ask for it, then with the Windows key
    static void Open() {
        if (IsMenu) return; var t = new Thread(() => { using (var f = new Form { ShowInTaskbar = false, Text = "asks for the Start menu" }) { f.Show(); f.Activate(); Application.DoEvents(); DefWindowProc(f.Handle, 0x112, (IntPtr)0xF130, IntPtr.Zero); for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(100); } } }); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(8000); if (!IsMenu) { Send(0x5B, '\0'); Thread.Sleep(3000); }
    }
    static string Front() { return Reach.Front(); }
    static bool IsMenu { get { string f = Front(); return f.StartsWith("Search") || f.StartsWith("Start"); } }
    static List<KeyValuePair<IntPtr, string>> Menus() { var all = new List<KeyValuePair<IntPtr, string>>(); for (IntPtr w = IntPtr.Zero; (w = FindWindowEx(IntPtr.Zero, w, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero; ) { int id; GetWindowThreadProcessId(w, out id); string name = "?"; try { name = Process.GetProcessById(id).ProcessName; } catch (ArgumentException) { } if (name.StartsWith("Search") || name.StartsWith("Start")) all.Add(new KeyValuePair<IntPtr, string>(w, name)); } return all; }
    static void Send(ushort key, char c) { var b = new Input[2]; for (int i = 0; i < 2; i++) { b[i].kind = 1; b[i].key = key; b[i].scan = c; b[i].flags = (c != 0 ? 4 : 0) | i * 2; } SendInput(2, b, Marshal.SizeOf(typeof(Input))); }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public int kind; [FieldOffset(8)] public ushort key; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public int flags; }
    [DllImport("user32.dll")] static extern int SendInput(int n, Input[] all, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr above, IntPtr after, string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
}
