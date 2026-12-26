// Programs in the sandbox around native commands may not use any network, this PC's own 127.0.0.1 included. But that is where the way
// to the proxy is, and where servers under development listen. These rules allow it, for one sandbox (its SID) only. Everything
// else stays forbidden by Windows itself, so losing them closes the door rather than opening it. Needs an administrator.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

static class Loopback {
    static readonly Guid Group = new Guid("0e6f2b43-7c1e-4b52-9a5d-1b7a3f0c9d21"), Package = new Guid("71bc78fa-f17c-4997-a602-6abb261f351c"), Remote = new Guid("b235ae9a-1d64-49b8-a44c-5ff3d9095045"), Port = new Guid("c35a604d-d22b-4e1a-91b4-68f674ee674b");
    /// Where Windows asks: may it bind, listen, accept, connect? For IPv4 and IPv6.
    static readonly string[] Bind = { "1247d66d-0b60-4a15-8d44-7155d0f53a0c", "55a650e1-5f0a-4eca-a653-88f53b26aa8c" }, Listen = { "88bb5dad-76d7-4227-9c71-df0a3ed7be7e", "7ac9de24-17dd-4814-b4bd-a9fbc95a321b" },
        Accept = { "e1cd9fe7-f4b5-4273-96c0-592e487b8650", "a3b42c97-9f04-4672-b87e-cee9c483257f" }, Connect = { "c38d57d1-05a7-4c33-904f-7fbceee60e82", "4a72393b-319f-44bc-84c3-ba54dcb3b6b4" };

    public static void Set(SecurityIdentifier sid, bool open) {
        IntPtr e; Check(FwpmEngineOpen0(null, 10, IntPtr.Zero, IntPtr.Zero, out e));
        try {
            for (int v = 0; v < 2; v++) foreach (var where in new[] { Bind[v], Listen[v], Accept[v], Connect[v] }) {
                var key = new Guid(MD5.Create().ComputeHash(Encoding.ASCII.GetBytes(sid.Value + where))); FwpmFilterDeleteByKey0(e, ref key);
                if (open) Add(e, sid, key, new Guid(where), v == 1, where == Accept[v] || where == Connect[v], where == Connect[v]);
            }
        } finally { FwpmEngineClose0(e); }
    }
    static void Add(IntPtr e, SecurityIdentifier sid, Guid key, Guid layer, bool six, bool address, bool port) {
        var made = new List<IntPtr>(); Func<int, IntPtr> room = n => { var p = Marshal.AllocHGlobal(n); made.Add(p); for (int i = 0; i < n; i++) Marshal.WriteByte(p, i, 0); return p; };
        Action<IntPtr, int, Guid> guid = (p, at, g) => Marshal.Copy(g.ToByteArray(), 0, IntPtr.Add(p, at), 16);
        try {
            IntPtr text = Marshal.StringToHGlobalUni("Claude Cage: native commands may use this PC's own 127.0.0.1"); made.Add(text);
            IntPtr group = room(72); guid(group, 0, Group); Marshal.WriteIntPtr(group, 16, text); Marshal.WriteInt32(group, 32, 1); Marshal.WriteInt16(group, 64, -1);      // persistent, asked first
            uint rc = FwpmSubLayerAdd0(e, group, IntPtr.Zero); if (rc != 0x80320009) Check(rc);
            int count = 1 + (address ? 1 : 0) + (port ? 1 : 0), n = 0; IntPtr conditions = room(40 * count);
            Action<Guid, int, int, IntPtr> condition = (field, match, type, value) => { guid(conditions, n * 40, field); Marshal.WriteInt32(conditions, n * 40 + 16, match); Marshal.WriteInt32(conditions, n * 40 + 24, type); Marshal.WriteIntPtr(conditions, n * 40 + 32, value); n++; };
            var b = new byte[sid.BinaryLength]; sid.GetBinaryForm(b, 0); IntPtr who = room(b.Length); Marshal.Copy(b, 0, who, b.Length); condition(Package, 0, 13, who);
            if (address && six) { IntPtr a = room(16); Marshal.WriteByte(a, 15, 1); condition(Remote, 0, 11, a); }                                                    // ::1
            if (address && !six) { IntPtr a = room(8); Marshal.WriteInt32(a, 0x7F000000); Marshal.WriteInt32(a, 4, unchecked((int)0xFF000000)); condition(Remote, 0, 0x100, a); }      // 127.*.*.*
            if (port) { IntPtr r = room(32); Marshal.WriteInt32(r, 0, 2); Marshal.WriteInt16(r, 8, 1024); Marshal.WriteInt32(r, 16, 2); Marshal.WriteInt16(r, 24, -1); condition(Port, 5, 0x102, r); }      // not Windows' own servers
            IntPtr f = room(200); guid(f, 0, key); Marshal.WriteIntPtr(f, 16, text); Marshal.WriteInt32(f, 32, 1 | 8); guid(f, 64, layer); guid(f, 80, Group); Marshal.WriteInt32(f, 112, count); Marshal.WriteIntPtr(f, 120, conditions); Marshal.WriteInt32(f, 128, 0x1002);
            ulong id; Check(FwpmFilterAdd0(e, f, IntPtr.Zero, out id));
        } finally { foreach (var p in made) Marshal.FreeHGlobal(p); }
    }
    static void Check(uint rc) { if (rc != 0) throw new Win32Exception(unchecked((int)rc), "Windows' network filter answered " + rc.ToString("x")); }
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern uint FwpmEngineOpen0(string server, uint authentication, IntPtr identity, IntPtr session, out IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmEngineClose0(IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmSubLayerAdd0(IntPtr engine, IntPtr sublayer, IntPtr sd);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterAdd0(IntPtr engine, IntPtr filter, IntPtr sd, out ulong id);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterDeleteByKey0(IntPtr engine, ref Guid key);
}
