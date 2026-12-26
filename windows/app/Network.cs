// Programs in the sandbox around native commands may use 127.0.0.1 among themselves: that is where the way to the proxy is, and where
// servers under development listen. Windows allows that only together with the home network, which they must not reach. So these rules
// of Windows' network filter refuse everything else, for one sandbox (its SID) only, before any other rule is asked. They outlast
// restarts, and inside.exe refuses to run without them (see `Walled` there). Needs an administrator.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

static class Network {
    static readonly Guid Group = new Guid("0e6f2b43-7c1e-4b52-9a5d-1b7a3f0c9d21"), Package = new Guid("71bc78fa-f17c-4997-a602-6abb261f351c"), Remote = new Guid("b235ae9a-1d64-49b8-a44c-5ff3d9095045");
    /// Where Windows asks: may it connect or send, accept or receive? For IPv4, then IPv6.
    static readonly string[] Four = { "c38d57d1-05a7-4c33-904f-7fbceee60e82", "e1cd9fe7-f4b5-4273-96c0-592e487b8650" }, Six = { "4a72393b-319f-44bc-84c3-ba54dcb3b6b4", "a3b42c97-9f04-4672-b87e-cee9c483257f" };

    public static void Close(SecurityIdentifier sid, bool on) {
        IntPtr e; Check(FwpmEngineOpen0(null, 10, IntPtr.Zero, IntPtr.Zero, out e));
        try {
            Check(FwpmTransactionBegin0(e, 0));       // all of them or none
            foreach (var layers in new[] { Four, Six }) foreach (string where in layers) {
                var key = new Guid(MD5.Create().ComputeHash(Encoding.ASCII.GetBytes(sid.Value + where))); uint rc = FwpmFilterDeleteByKey0(e, ref key); if (rc != 0x80320003) Check(rc);
                if (on) Add(e, sid, key, new Guid(where), layers == Six);
            }
            Check(FwpmTransactionCommit0(e));
        } finally { FwpmEngineClose0(e); }
    }
    static void Add(IntPtr e, SecurityIdentifier sid, Guid key, Guid layer, bool six) {
        var made = new List<IntPtr>(); Func<int, IntPtr> room = n => { var p = Marshal.AllocHGlobal(n); made.Add(p); for (int i = 0; i < n; i++) Marshal.WriteByte(p, i, 0); return p; };
        Action<IntPtr, int, Guid> guid = (p, at, g) => Marshal.Copy(g.ToByteArray(), 0, IntPtr.Add(p, at), 16);
        try {
            IntPtr text = Marshal.StringToHGlobalUni("Claude Cage: native commands may not reach any network"); made.Add(text);
            IntPtr group = room(72); guid(group, 0, Group); Marshal.WriteIntPtr(group, 16, text); Marshal.WriteInt32(group, 32, 1); Marshal.WriteInt16(group, 64, -1);      // persistent, asked first
            uint rc = FwpmSubLayerAdd0(e, group, IntPtr.Zero); if (rc != 0x80320009) Check(rc);
            IntPtr conditions = room(80); Action<int, Guid, int, int, IntPtr> condition = (n, field, match, type, value) => { guid(conditions, n * 40, field); Marshal.WriteInt32(conditions, n * 40 + 16, match); Marshal.WriteInt32(conditions, n * 40 + 24, type); Marshal.WriteIntPtr(conditions, n * 40 + 32, value); };
            var b = new byte[sid.BinaryLength]; sid.GetBinaryForm(b, 0); IntPtr who = room(b.Length); Marshal.Copy(b, 0, who, b.Length); condition(0, Package, 0, 13, who);
            if (six) { IntPtr one = room(16); Marshal.WriteByte(one, 15, 1); condition(1, Remote, 10, 11, one); } else condition(1, Remote, 10, 3, (IntPtr)0x7F000001);       // other than ::1, other than 127.0.0.1
            IntPtr f = room(200); guid(f, 0, key); Marshal.WriteIntPtr(f, 16, text); Marshal.WriteInt32(f, 32, 1 | 8); guid(f, 64, layer); guid(f, 80, Group); Marshal.WriteInt32(f, 112, 2); Marshal.WriteIntPtr(f, 120, conditions); Marshal.WriteInt32(f, 128, 0x1001);      // persistent, final; block
            ulong id; Check(FwpmFilterAdd0(e, f, IntPtr.Zero, out id));
        } finally { foreach (var p in made) Marshal.FreeHGlobal(p); }
    }
    static void Check(uint rc) { if (rc != 0) throw new Win32Exception(unchecked((int)rc), "Windows' network filter answered " + rc.ToString("x")); }
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern uint FwpmEngineOpen0(string server, uint authentication, IntPtr identity, IntPtr session, out IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmEngineClose0(IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmTransactionBegin0(IntPtr engine, uint flags);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmTransactionCommit0(IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmSubLayerAdd0(IntPtr engine, IntPtr sublayer, IntPtr sd);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterAdd0(IntPtr engine, IntPtr filter, IntPtr sd, out ulong id);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterDeleteByKey0(IntPtr engine, ref Guid key);
}
