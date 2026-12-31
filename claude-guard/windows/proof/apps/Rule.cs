// A trial: some programs may use nothing but this PC itself and the tunnel of a VPN app, by rules in Windows' own filter. Everything else is refused, also
// while there is no tunnel. "apps A;B" for these programs, "user A;B" for everything that this account runs except these programs. Ends when C:\apps\end is there
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

static class Rule {
    static readonly Guid Layer = new Guid("6f2c8b0e-5d0b-4f0a-9d7e-2b1a7c61c0ee"), User = new Guid("af043a0a-b34d-4f86-979c-c90371af6e66"), Flags = new Guid("632ce23b-5167-435c-86d7-e903684aa80c"), App = new Guid("d78e1e87-8644-4ea5-9437-d809ecefc971"), Card = new Guid("4cd62a49-59c3-4969-b7f3-bda5d32890a4");
    static readonly Guid[] Places = { new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82"), new Guid("4a72393b-319f-44bc-84c3-ba54dcb3b6b4"), new Guid("e1cd9fe7-f4b5-4273-96c0-592e487b8650"), new Guid("a3b42c97-9f04-4672-b87e-cee9c483257f") };
    static IntPtr e; static List<long> now = new List<long>();
    static void Zero(int rc, string what) { if (rc != 0) throw new Exception(what + ": 0x" + rc.ToString("X8")); }
    static IntPtr Room(int n) { IntPtr p = Marshal.AllocHGlobal(n); for (int i = 0; i < n; i++) Marshal.WriteByte(p, i, 0); return p; }
    static void When(IntPtr at, int i, Guid field, int match, int type, IntPtr value) { IntPtr c = IntPtr.Add(at, i * 40); Marshal.StructureToPtr(field, c, false); Marshal.WriteInt32(c, 16, match); Marshal.WriteInt32(c, 24, type); Marshal.WriteIntPtr(c, 32, value); }
    static void Add(List<long> to, Guid place, bool allow, byte weight, Guid whoField, int whoType, IntPtr who, Action<IntPtr, int[]> more) {
        IntPtr c = Room(120), f = Room(200); var n = new[] { 1 }; When(c, 0, whoField, 0, whoType, who); if (more != null) more(c, n);
        Marshal.StructureToPtr(Guid.NewGuid(), f, false); Marshal.WriteIntPtr(f, 16, Marshal.StringToHGlobalUni("trial")); Marshal.StructureToPtr(place, IntPtr.Add(f, 64), false); Marshal.StructureToPtr(Layer, IntPtr.Add(f, 80), false); Marshal.WriteInt32(f, 96, 1); Marshal.WriteByte(f, 104, weight); Marshal.WriteInt32(f, 112, n[0]); Marshal.WriteIntPtr(f, 120, c); Marshal.WriteInt32(f, 128, allow ? 0x1002 : 0x1001);
        long made; Zero(FwpmFilterAdd0(e, f, IntPtr.Zero, out made), "rule"); to.Add(made);
    }
    static void Say(string t) { string l = DateTime.Now.ToString("HH:mm:ss.f") + "  " + t; Console.WriteLine(l); Console.Out.Flush(); }
    static int Main(string[] a) {
        // a session that ends with this program, so that nothing stays behind on the test PC
        IntPtr s = Room(72); Marshal.WriteInt32(s, 32, 1); Zero(FwpmEngineOpen0(null, 10, IntPtr.Zero, s, out e), "filter"); IntPtr l = Room(72); Marshal.StructureToPtr(Layer, l, false); Marshal.WriteIntPtr(l, 16, Marshal.StringToHGlobalUni("trial")); Marshal.WriteInt16(l, 64, unchecked((short)0xFFFF)); Zero(FwpmSubLayerAdd0(e, l, IntPtr.Zero), "place");
        var apps = new List<IntPtr>(); foreach (string p in a[1].Split(';')) if (File.Exists(p)) { IntPtr id; Zero(FwpmGetAppIdFromFileName0(p, out id), p); apps.Add(id); } bool user = a[0] == "user"; IntPtr me = IntPtr.Zero;
        if (user) { var sd = new RawSecurityDescriptor("O:LSD:(A;;CC;;;" + WindowsIdentity.GetCurrent().User.Value + ")"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); IntPtr bytes = Room(b.Length); Marshal.Copy(b, 0, bytes, b.Length); me = Room(16); Marshal.WriteInt32(me, b.Length); Marshal.WriteIntPtr(me, 8, bytes); }
        ulong was = 1; Say((user ? "everything of this account except " : "") + apps.Count + " programs");
        while (!File.Exists(@"C:\apps\end")) {
            ulong tun = 0; foreach (string name in new[] { "singbox_tun", "xray_tun" }) { ulong x; if (ConvertInterfaceAliasToLuid(name, out x) == 0) { tun = x; break; } }
            if (tun != was) {
                var made = new List<long>(); Zero(FwpmTransactionBegin0(e, 0), "rules"); foreach (long o in now) FwpmFilterDeleteById0(e, o); IntPtr card = Room(8); Marshal.WriteInt64(card, (long)tun);
                foreach (var place in Places) {
                    if (user) foreach (var x in apps) Add(made, place, true, 12, App, 12, x, null);
                    foreach (var x in user ? new List<IntPtr> { me } : apps) { Guid field = user ? User : App; int type = user ? 14 : 12; Add(made, place, true, 10, field, type, x, (c, n) => When(c, n[0]++, Flags, 6, 3, (IntPtr)1)); if (tun != 0) Add(made, place, true, 9, field, type, x, (c, n) => When(c, n[0]++, Card, 0, 4, card)); Add(made, place, false, 5, field, type, x, null); }
                }
                Zero(FwpmTransactionCommit0(e), "rules"); now = made; was = tun; Say(tun == 0 ? "no tunnel: only this PC itself" : "a tunnel: this PC itself and " + tun.ToString("X"));
            }
            Thread.Sleep(20);
        }
        return 0;
    }
    [DllImport("iphlpapi.dll", CharSet = CharSet.Unicode)] static extern int ConvertInterfaceAliasToLuid(string alias, out ulong luid);
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern int FwpmEngineOpen0(string server, int kind, IntPtr who, IntPtr session, out IntPtr e);
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern int FwpmGetAppIdFromFileName0(string file, out IntPtr id);
    [DllImport("fwpuclnt.dll")] static extern int FwpmTransactionBegin0(IntPtr e, int flags);
    [DllImport("fwpuclnt.dll")] static extern int FwpmTransactionCommit0(IntPtr e);
    [DllImport("fwpuclnt.dll")] static extern int FwpmSubLayerAdd0(IntPtr e, IntPtr layer, IntPtr sd);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterAdd0(IntPtr e, IntPtr filter, IntPtr sd, out long id);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterDeleteById0(IntPtr e, long id);
}
