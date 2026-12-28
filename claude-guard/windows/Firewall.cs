// The second wall: rules in Windows' own filter (WFP) for one account. Whatever that account runs gets no connection, unless it is
// inside this PC and in the empty network. It would hold even if a program found a way out of that network.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

static class Firewall {
    static readonly Guid Ours = new Guid("6f2c8b0e-5d0b-4f0a-9d7e-2b1a7c61c0de"), Layer = new Guid("6f2c8b0e-5d0b-4f0a-9d7e-2b1a7c61c0df");
    static readonly Guid User = new Guid("af043a0a-b34d-4f86-979c-c90371af6e66"), Flags = new Guid("632ce23b-5167-435c-86d7-e903684aa80c"), Compartment = new Guid("35a791ab-04ac-4ff2-a6bb-da6cfac71806");
    static readonly Guid[] Places = {      // connecting, being called and using a port at all; each for IPv4 and IPv6
        new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82"), new Guid("4a72393b-319f-44bc-84c3-ba54dcb3b6b4"), new Guid("e1cd9fe7-f4b5-4273-96c0-592e487b8650"), new Guid("a3b42c97-9f04-4672-b87e-cee9c483257f"), new Guid("1247d66d-0b60-4a15-8d44-7155d0f53a0c"), new Guid("55a650e1-5f0a-4eca-a653-88f53b26aa8c") };
    /// network 0: only refuse, whatever network it is in, except inside this PC
    public static void Shut(SecurityIdentifier account, int network, Action<string> say) {
        IntPtr e = Engine(); var keep = new List<IntPtr>(); Func<int, IntPtr> room = n => { IntPtr p = Marshal.AllocHGlobal(n); keep.Add(p); for (int i = 0; i < n; i += 4) Marshal.WriteInt32(p, i, 0); return p; }; Func<string, IntPtr> text = s => { IntPtr p = Marshal.StringToHGlobalUni(s); keep.Add(p); return p; };
        Func<Guid, IntPtr> id = g => { IntPtr p = room(16); Marshal.StructureToPtr(g, p, false); return p; };
        try {
            IntPtr s = room(72); Marshal.StructureToPtr(Layer, s, false); Marshal.WriteIntPtr(s, 16, text("Claude Guard")); Marshal.WriteInt32(s, 32, 1); Marshal.WriteInt16(s, 64, unchecked((short)0xFFFF)); int rc = FwpmSubLayerAdd0(e, s, IntPtr.Zero); if (rc != unchecked((int)0x80320009)) Win.Zero(rc, "place for the rules");
            // the old ones go and the new ones come in one step: there is no moment without any
            var old = List(e); var ids = new List<long>(); Win.Zero(FwpmTransactionBegin0(e, 0), "rules"); foreach (long o in old) FwpmFilterDeleteById0(e, o);
            var sd = new RawSecurityDescriptor("O:LSD:(A;;CC;;;" + account.Value + ")"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); IntPtr bytes = room(b.Length + 4), blob = room(16); Marshal.Copy(b, 0, bytes, b.Length); Marshal.WriteInt32(blob, b.Length); Marshal.WriteIntPtr(blob, 8, bytes);
            Action<IntPtr, int, Guid, int, int, IntPtr> when = (at, i, field, match, type, value) => { IntPtr c = IntPtr.Add(at, i * 40); Marshal.StructureToPtr(field, c, false); Marshal.WriteInt32(c, 16, match); Marshal.WriteInt32(c, 24, type); Marshal.WriteIntPtr(c, 32, value); };
            for (int i = 0; i < Places.Length; i++) foreach (bool allow in new[] { true, false }) {
                IntPtr c = room(120); int n = 1; when(c, 0, User, 0, 14, blob);
                if (allow) { if (i < 4) when(c, n++, Flags, 6, 3, (IntPtr)1); if (network > 0) when(c, n++, Compartment, 0, 3, (IntPtr)network); }
                IntPtr f = room(200), who = room(16); Marshal.StructureToPtr(Ours, who, false); Marshal.StructureToPtr(Guid.NewGuid(), f, false); Marshal.WriteIntPtr(f, 16, text("Claude Guard: " + (allow ? "inside this PC" : "nothing else"))); Marshal.WriteInt32(f, 32, 1);
                Marshal.StructureToPtr(Places[i], IntPtr.Add(f, 64), false); Marshal.StructureToPtr(Layer, IntPtr.Add(f, 80), false); Marshal.WriteInt32(f, 96, 1); Marshal.WriteByte(f, 104, (byte)(allow ? 10 : 5)); Marshal.WriteInt32(f, 112, n); Marshal.WriteIntPtr(f, 120, c); Marshal.WriteInt32(f, 128, allow ? 0x1002 : 0x1001);
                long made; Win.Zero(FwpmFilterAdd0(e, f, IntPtr.Zero, out made), "rule " + i + (allow ? " +" : " -")); ids.Add(made);
            }
            Win.Zero(FwpmTransactionCommit0(e), "rules"); mine = ids.ToArray();
        } finally { FwpmEngineClose0(e); foreach (var k in keep) Marshal.FreeHGlobal(k); }
    }
    /// The numbers that Windows gave to ours
    static volatile long[] mine = { };
    /// Whether all of them are still there
    public static bool Whole() { IntPtr e = Engine(); try { var all = mine; if (all.Length == 0) return false; foreach (long id in all) { IntPtr f; if (FwpmFilterGetById0(e, id, out f) != 0) return false; bool ours = (Guid)Marshal.PtrToStructure(IntPtr.Add(f, 80), typeof(Guid)) == Layer; FwpmFreeMemory0(ref f); if (!ours) return false; } return true; } finally { FwpmEngineClose0(e); } }
    static List<long> List(IntPtr e) {
        IntPtr list; Win.Zero(FwpmFilterCreateEnumHandle0(e, IntPtr.Zero, out list), "list of rules"); IntPtr all; int n; Win.Zero(FwpmFilterEnum0(e, list, 100000, out all, out n), "list of rules"); var ours = new List<long>();
        for (int i = 0; i < n; i++) { IntPtr f = Marshal.ReadIntPtr(all, i * 8); if ((Guid)Marshal.PtrToStructure(IntPtr.Add(f, 80), typeof(Guid)) == Layer) ours.Add(Marshal.ReadInt64(f, 176)); }
        FwpmFreeMemory0(ref all); FwpmFilterDestroyEnumHandle0(e, list); return ours;
    }
    /// Takes all of ours out again
    public static void Open(bool quiet, Action<string> say) {
        IntPtr e = Engine(); try { int gone = 0; foreach (long o in List(e)) if (FwpmFilterDeleteById0(e, o) == 0) gone++; var l = Layer; FwpmSubLayerDeleteByKey0(e, ref l); if (!quiet) say("rules taken out: " + gone);
        } finally { FwpmEngineClose0(e); }
    }
    static IntPtr Engine() { IntPtr e; Win.Zero(FwpmEngineOpen0(null, 10, IntPtr.Zero, IntPtr.Zero, out e), "Windows' filter"); return e; }
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern int FwpmEngineOpen0(string server, int kind, IntPtr who, IntPtr session, out IntPtr e);
    [DllImport("fwpuclnt.dll")] static extern int FwpmEngineClose0(IntPtr e);
    [DllImport("fwpuclnt.dll")] static extern int FwpmTransactionBegin0(IntPtr e, int flags);
    [DllImport("fwpuclnt.dll")] static extern int FwpmTransactionCommit0(IntPtr e);
    [DllImport("fwpuclnt.dll")] static extern int FwpmSubLayerAdd0(IntPtr e, IntPtr layer, IntPtr sd);
    [DllImport("fwpuclnt.dll")] static extern int FwpmSubLayerDeleteByKey0(IntPtr e, ref Guid key);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterAdd0(IntPtr e, IntPtr filter, IntPtr sd, out long id);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterGetById0(IntPtr e, long id, out IntPtr filter);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterDeleteById0(IntPtr e, long id);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterCreateEnumHandle0(IntPtr e, IntPtr what, out IntPtr list);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterEnum0(IntPtr e, IntPtr list, int want, out IntPtr all, out int n);
    [DllImport("fwpuclnt.dll")] static extern int FwpmFilterDestroyEnumHandle0(IntPtr e, IntPtr list);
    [DllImport("fwpuclnt.dll")] static extern void FwpmFreeMemory0(ref IntPtr p);
}
