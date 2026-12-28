// The empty network. Windows can keep several networks apart on one PC, and calls each a compartment. The one made here has no
// network card in it, only 127.0.0.1: nothing to read and nowhere to go. Its one way out is the passage below, which leads to
// your VPN app's port and nowhere else. (Making one, and a job that belongs to it: from Claude Cage.)
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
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
    public static int Here { get { return GetCurrentThreadCompartmentId(); } }
    [DllImport("iphlpapi.dll")] static extern int CreateCompartment(byte[] about);
    [DllImport("iphlpapi.dll")] static extern int DeleteCompartment(int number);
    [DllImport("iphlpapi.dll")] static extern int SetJobCompartmentId(SafeHandle job, int number);
    [DllImport("iphlpapi.dll")] public static extern int SetCurrentThreadCompartmentId(int number);
    [DllImport("iphlpapi.dll")] static extern int GetCurrentThreadCompartmentId();
}

/// The passage: listens in the empty network and hands every connection on to one port of this PC
class Passage : IDisposable {
    readonly TcpListener door; readonly int to; public readonly int Port;
    public Passage(int network, int to) { this.to = to; door = Network.Inside(network, () => { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(200); return l; }); Port = ((IPEndPoint)door.LocalEndpoint).Port; new Thread(Keep) { IsBackground = true }.Start(); }
    void Keep() { for (; ; ) { Socket c; try { c = door.AcceptSocket(); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } new Thread(() => One(c)) { IsBackground = true }.Start(); } }
    void One(Socket c) {
        using (c) using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)) try { s.Connect(IPAddress.Loopback, to); var t = new Thread(() => Pour(s, c)) { IsBackground = true }; t.Start(); Pour(c, s); t.Join(); } catch (SocketException) { } catch (ObjectDisposedException) { }
    }
    static void Pour(Socket a, Socket b) { var room = new byte[65536]; int n; try { while ((n = a.Receive(room)) > 0) for (int at = 0; at < n; ) at += b.Send(room, at, n - at, SocketFlags.None); b.Shutdown(SocketShutdown.Send); } catch (SocketException) { try { b.Close(); } catch (SocketException) { } } catch (ObjectDisposedException) { } }
    public void Dispose() { door.Stop(); }
}
