// The empty network. Windows can keep several networks apart on one PC, and calls each a compartment. The one made here has no
// network card in it, only 127.0.0.1: nothing to read and nowhere to go. Its one way out is the passage (Passage.cs), which leads
// to your VPN app's port and nowhere else. (Making one, and a job that belongs to it: from Claude Cage.)
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class Network {
    /// Lasts until Windows restarts, or Remove
    public static int Make(string about) { var b = new byte[540]; Guid.NewGuid().ToByteArray().CopyTo(b, 0); Encoding.Unicode.GetBytes(about).CopyTo(b, 20); Win.Zero(CreateCompartment(b), "network of its own"); return BitConverter.ToInt32(b, 16); }
    public static void Remove(int number) { DeleteCompartment(number); }
    /// Whatever is started in this job is in that network, and cannot leave it
    public static void Join(SafeHandle job, int number) { Win.Zero(SetJobCompartmentId(job, number), "job in the network of its own"); }
    /// Does something from within that network, in a thread of its own
    public static T Inside<T>(int number, Func<T> what) {
        T made = default(T); Exception bad = null; var t = new Thread(() => { try { Win.Zero(SetCurrentThreadCompartmentId(number), "entering the network of its own"); made = what(); } catch (Exception e) { bad = e; } }); t.Start(); t.Join(); if (bad != null) throw bad; return made;
    }
    /// The names under which Windows keeps settings of the cards in a network: "{...}"
    public static string[] Cards(int number) { return Inside(number, () => { IntPtr p; Win.Zero(GetIfTable2(out p), "cards"); var all = new string[Marshal.ReadInt32(p)]; for (int i = 0; i < all.Length; i++) all[i] = ((Guid)Marshal.PtrToStructure(IntPtr.Add(p, 8 + i * 1352 + 12), typeof(Guid))).ToString("B"); FreeMibTable(p); return all; }); }
    [DllImport("iphlpapi.dll")] static extern int GetIfTable2(out IntPtr p);
    [DllImport("iphlpapi.dll")] static extern void FreeMibTable(IntPtr p);
    public static int Here { get { return GetCurrentThreadCompartmentId(); } }
    [DllImport("iphlpapi.dll")] static extern int CreateCompartment(byte[] about);
    [DllImport("iphlpapi.dll")] static extern int DeleteCompartment(int number);
    [DllImport("iphlpapi.dll")] static extern int SetJobCompartmentId(SafeHandle job, int number);
    [DllImport("iphlpapi.dll")] public static extern int SetCurrentThreadCompartmentId(int number);
    [DllImport("iphlpapi.dll")] static extern int GetCurrentThreadCompartmentId();
}
