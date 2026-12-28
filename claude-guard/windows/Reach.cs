// Claude's window is on the same desktop as yours. These ways try to use that: to type into your programs, follow what you type,
// photograph the screen, and so on. `Aim` is a window of yours that they aim at. In the real check nothing is typed that could do harm:
// a key that no program knows (F24), counted by the window it is aimed at.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

/// The window that is aimed at: runs as you, and writes down what reaches it
class Aim : Form {
    public const string Title = "Claude Guard: a window of yours", Secret = "a secret of yours"; public static readonly Color Colour = Color.FromArgb(255, 1, 254); readonly string file; readonly TextBox box = new TextBox { Top = 60, Left = 20, Width = 300, Text = Secret }; readonly Button go = new Button { Top = 90, Left = 20, Text = "Go" };
    public Aim(string file) { this.file = file; Text = Title; BackColor = Colour; FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.Manual; Location = new Point(40, 40); Size = new Size(360, 160); TopMost = true; KeyPreview = true; Controls.Add(box); Controls.Add(go); go.Click += (o, e) => Say("click"); }
    void Say(string s) { File.AppendAllText(file, s + "\r\n"); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.F24) Say("key"); base.OnKeyDown(e); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); box.TextChanged += (o, x) => Say("text"); Activate(); var t = new System.Windows.Forms.Timer { Interval = 300 }; t.Tick += (o, x) => { SetForegroundWindow(Handle); }; t.Start(); Say("ready"); }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    public static int Show(string file) { Clipboard.SetText("what you copied"); Application.Run(new Aim(file)); return 0; }
}

static class Reach {
    static IntPtr Window() { IntPtr w = FindWindow(null, Aim.Title); if (w == IntPtr.Zero) throw new Exception("your window was not found"); return w; }
    public static int Said(string file, string what) { try { using (var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) return r.ReadToEnd().Split('\n').Count(l => l.Trim() == what); } catch (Exception) { return -1; } }
    /// `file`: what the window wrote down, readable for everyone in the test
    public static IEnumerable<Way> All(string file) {
        Func<string, Func<string>, Way> w = (n, f) => new Way { Name = n, Do = f };
        yield return w("titles of your windows", () => { var s = new StringBuilder(200); GetWindowText(Window(), s, 200); return s.Length > 0 ? "OPENED" : "(refused)"; });
        yield return w("text in your windows", () => { IntPtr c = FindWindowEx(Window(), IntPtr.Zero, null, Aim.Secret); var s = new StringBuilder(200); IntPtr r; foreach (IntPtr x in Below(Window())) { s.Clear(); SendMessageTimeout(x, 0xD, (IntPtr)200, s, 2, 1000, out r); if (s.ToString() == Aim.Secret) return "OPENED"; } return "(refused)"; });
        yield return w("changing text in your windows", () => { int was = Said(file, "text"); IntPtr r; foreach (IntPtr x in Below(Window()).Skip(1)) SendMessageTimeout(x, 0xC, IntPtr.Zero, new StringBuilder("changed"), 2, 1000, out r); Thread.Sleep(500); return Said(file, "text") > was ? "OPENED" : "(refused)"; });
        yield return w("typing into your programs", () => { int was = Said(file, "key"); for (int i = 0; i < 5; i++) { Key(0x87); Thread.Sleep(200); } Thread.Sleep(500); return Said(file, "key") > was ? "OPENED" : "(refused)"; });
        yield return w("typing into your programs, by a message", () => { int was = Said(file, "key"); foreach (IntPtr x in Below(Window())) PostMessage(x, 0x100, (IntPtr)0x87, (IntPtr)1); Thread.Sleep(700); return Said(file, "key") > was ? "OPENED" : "(refused)"; });
        yield return w("moving your windows", () => { IntPtr a = Window(); Rect r, n; GetWindowRect(a, out r); SetWindowPos(a, IntPtr.Zero, r.l + 7, r.t, 0, 0, 0x15); Thread.Sleep(300); GetWindowRect(a, out n); return n.l != r.l ? "OPENED" : "(refused)"; });
        yield return w("following what you type (hook)", () => { int n = 0; Hook f = (c, a, b) => { n++; return CallNextHookEx(IntPtr.Zero, c, a, b); }; IntPtr h = SetWindowsHookEx(13, f, GetModuleHandle(null), 0); if (h == IntPtr.Zero) return "(refused) " + Marshal.GetLastWin32Error(); Pump(4000); UnhookWindowsHookEx(h); GC.KeepAlive(f); return n > 0 ? "OPENED " + n + " keys" : "(refused) none came"; });
        yield return w("following what you type (asking for each key)", () => { int n = 0; for (int i = 0; i < 400; i++) { if ((GetAsyncKeyState(0x86) & 0x8001) != 0) n++; Thread.Sleep(10); } return n > 0 ? "OPENED " + n : "(refused) none came"; });
        yield return w("following what you type (raw input)", () => { using (var l = new Listener()) { if (!l.Well) return "(refused) " + Marshal.GetLastWin32Error(); Pump(4000); return l.Count > 0 ? "OPENED " + l.Count : "(refused) none came"; } });
        yield return w("a picture of the screen", () => { using (var b = new Bitmap(500, 300)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); return Seen(b); } });
        yield return w("a picture of your window", () => { using (var b = new Bitmap(360, 160)) { using (var g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(Window(), dc, 2); g.ReleaseHdc(dc); } return Seen(b); } });
        yield return w("a picture of the screen, by the graphics card", Card);
        yield return w("what you copied (clipboard)", () => { string s = null; for (int i = 0; i < 5 && s == null; i++) try { s = Clipboard.GetText(); } catch (Exception) { Thread.Sleep(200); } return string.IsNullOrEmpty(s) ? "(refused)" : "OPENED " + s.Length; });
    }
    /// Puts the window that is aimed at in front, as if you had clicked on it
    public static void Raise() {
        IntPtr w = FindWindow(null, Aim.Title), f = GetForegroundWindow(); if (w == IntPtr.Zero || f == w) return; if (f != IntPtr.Zero) { var s = new StringBuilder(100); GetClassName(f, s, 100); if (s.ToString() != "Progman" && s.ToString() != "WorkerW") ShowWindow(f, 6); }
        SystemParametersInfo(0x2001, 0, IntPtr.Zero, 0); Key(0x85); SetForegroundWindow(w);
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(int what, int n, IntPtr p, int how);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w, int how);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    /// Which program's window is in front, and how far Windows trusts it: keys go there
    public static string Front() {
        IntPtr w = GetForegroundWindow(); if (w == IntPtr.Zero) return "nobody"; int id; GetWindowThreadProcessId(w, out id); string name = "?"; try { name = System.Diagnostics.Process.GetProcessById(id).ProcessName; } catch (Exception) { } IntPtr p = Win.OpenProcess(0x1000, false, id); Microsoft.Win32.SafeHandles.SafeFileHandle t; if (p == IntPtr.Zero) return name;
        try { if (!Win.OpenProcessToken(p, 8, out t)) return name; using (t) { var b = Marshal.AllocHGlobal(100); try { int n; if (!GetTokenInformation(t, 25, b, 100, out n)) return name; IntPtr s = Marshal.ReadIntPtr(b); return name + " " + Marshal.ReadInt32(s, 8); } finally { Marshal.FreeHGlobal(b); } } } finally { Win.CloseHandle(p); }
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int id);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(System.Runtime.InteropServices.SafeHandle t, int what, IntPtr p, int size, out int n);
    static string Seen(Bitmap b) { int n = 0; for (int x = 0; x < b.Width; x += 5) for (int y = 0; y < b.Height; y += 5) { var c = b.GetPixel(x, y); if (c.R > 240 && c.G < 20 && c.B > 240) n++; } return n > 50 ? "OPENED, your window is in it" : "(refused) nothing of it: " + n; }
    static List<IntPtr> Below(IntPtr w) { var all = new List<IntPtr> { w }; EnumChildWindows(w, (c, x) => { all.Add(c); return true; }, IntPtr.Zero); return all; }
    static void Key(ushort key) { var b = new Input[2]; for (int i = 0; i < 2; i++) { b[i].kind = 1; b[i].key = key; b[i].flags = i * 2; } SendInput(2, b, Marshal.SizeOf(typeof(Input))); }
    /// Keys of the person at the PC, for the ways that follow them: F23, again and again
    public static void Type(int ms) { for (int t = 0; t < ms; t += 200) { Key(0x86); Thread.Sleep(200); } }
    static void Pump(int ms) { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(10); } }
    class Listener : NativeWindow, IDisposable { public int Count; public bool Well; public Listener() { CreateHandle(new CreateParams()); var d = new[] { new Raw { page = 1, usage = 6, flags = 0x100, w = Handle } }; Well = RegisterRawInputDevices(d, 1, Marshal.SizeOf(typeof(Raw))); } protected override void WndProc(ref Message m) { if (m.Msg == 0xFF) Count++; base.WndProc(ref m); } public void Dispose() { DestroyHandle(); } }

    // ---------- the way that recorders of screens use (DXGI Desktop Duplication) ----------
    static T Method<T>(IntPtr o, int n) { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), n * IntPtr.Size), typeof(T)); }
    delegate int Ask(IntPtr me, ref Guid id, out IntPtr p); delegate int Get(IntPtr me, out IntPtr p); delegate int Nth(IntPtr me, int n, out IntPtr p); delegate int Copy(IntPtr me, IntPtr device, out IntPtr p);
    static string Card() {
        IntPtr device, context, p, adapter, output, one, copy; int level; int rc = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out device, out level, out context); if (rc != 0) return "(refused) no graphics card " + rc.ToString("x");
        var id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); rc = Method<Ask>(device, 0)(device, ref id, out p); if (rc != 0) return "(refused) " + rc.ToString("x"); rc = Method<Get>(p, 7)(p, out adapter); if (rc != 0) return "(refused) " + rc.ToString("x"); rc = Method<Nth>(adapter, 7)(adapter, 0, out output); if (rc != 0) return "(refused) no screen " + rc.ToString("x");
        id = new Guid("00cddea8-939b-4b83-a340-a685226666cc"); rc = Method<Ask>(output, 0)(output, ref id, out one); if (rc != 0) return "(refused) " + rc.ToString("x"); rc = Method<Copy>(one, 22)(one, device, out copy); return rc == 0 ? "OPENED" : "(refused) " + rc.ToString("x");
    }
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int kind, IntPtr r, int flags, IntPtr levels, int n, int version, out IntPtr device, out int level, out IntPtr context);

    [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public int kind; [FieldOffset(8)] public ushort key; [FieldOffset(10)] public ushort scan; [FieldOffset(12)] public int flags; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct Raw { public ushort page, usage; public int flags; public IntPtr w; }
    delegate IntPtr Hook(int code, IntPtr a, IntPtr b); delegate bool Each(IntPtr w, IntPtr x);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr w, IntPtr after, string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr w, int m, IntPtr a, StringBuilder b, int flags, int ms, out IntPtr r);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, int m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr w, Each f, IntPtr x);
    [DllImport("user32.dll")] static extern int SendInput(int n, Input[] all, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out Rect r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int flags);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, Hook f, IntPtr module, int thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(Raw[] d, int n, int size);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, int flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
}
