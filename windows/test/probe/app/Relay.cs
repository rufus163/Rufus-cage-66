// The Windows half of the pipe to the engine (the Linux half is engine/engine). The engine has no network card. When something
// in it connects to one of its ports, the connection arrives here as a stream, and `Where` says what it really leads to.
// Anything without an answer there is refused. The other way round, the desktop's window is served on 127.0.0.1 only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

class Relay {
    enum Kind : byte { Config = 1, Open, Data, End, Reset, Credit, Log, Ready, Stop }
    const int Window = 1 << 20, Chunk = 1 << 15, Limit = 1 << 22;

    readonly Stream to, from;
    readonly SemaphoreSlim writing = new SemaphoreSlim(1);
    readonly Dictionary<uint, Link> links = new Dictionary<uint, Link>();
    readonly Dictionary<int, TcpListener> windows = new Dictionary<int, TcpListener>();
    uint next;

    public Func<int, IPEndPoint> Where = delegate { return null; };
    public Func<int, Action<TcpClient>> Here = delegate { return null; };      // or handled by this program itself
    public Action<string> Log = delegate { };
    public Action Ready = delegate { };

    /// `second`: this is the far end of another goldcage.exe's pipe rather than the engine's (see Inside.cs).
    public Relay(Stream toLinux, Stream fromLinux, bool second = false) { to = toLinux; from = fromLinux; next = second ? 2u : 1u; }

    // ---------- frames: type, stream, length, then that many bytes ----------
    async Task Send(Kind kind, uint stream, byte[] data, int count) {
        var frame = new byte[9 + count];
        frame[0] = (byte)kind; Put(frame, 1, stream); Put(frame, 5, (uint)count);
        if (count > 0) Buffer.BlockCopy(data, 0, frame, 9, count);
        await writing.WaitAsync().ConfigureAwait(false);
        try { await to.WriteAsync(frame, 0, frame.Length).ConfigureAwait(false); await to.FlushAsync().ConfigureAwait(false); } finally { writing.Release(); }
    }
    static void Put(byte[] b, int at, uint v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }
    static uint Get(byte[] b, int at) { return (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]); }
    async Task<byte[]> Read(int count) {
        var b = new byte[count]; int have = 0;
        while (have < count) {
            int n = await from.ReadAsync(b, have, count - have).ConfigureAwait(false);
            if (n == 0) throw new EndOfStreamException();
            have += n;
        }
        return b;
    }

    public Task Configure(string json) { var b = Encoding.UTF8.GetBytes(json); return Send(Kind.Config, 0, b, b.Length); }
    public Task Stop() { return Send(Kind.Stop, 0, null, 0); }
    public Task SayReady() { return Send(Kind.Ready, 0, null, 0); }
    public Task SayLog(string text) { var b = Encoding.UTF8.GetBytes(text); return Send(Kind.Log, 0, b, b.Length); }

    /// Runs until the engine is gone.
    public async Task Run() {
        try {
            while (true) {
                byte[] head = await Read(9).ConfigureAwait(false);
                uint stream = Get(head, 1), size = Get(head, 5);
                if (size > Limit) throw new InvalidDataException("The engine sent something that makes no sense.");
                byte[] data = await Read((int)size).ConfigureAwait(false);
                Link link; lock (links) links.TryGetValue(stream, out link);
                switch ((Kind)head[0]) {
                    case Kind.Log: Log(Encoding.UTF8.GetString(data)); break;
                    case Kind.Ready: Ready(); break;
                    case Kind.Open: if (size == 2) FromLinux(new Link(this, stream), data[0] << 8 | data[1]); break;
                    case Kind.Data: if (link != null) link.Arrived(data); break;
                    case Kind.End: if (link != null) link.Arrived(new byte[0]); break;
                    case Kind.Credit: if (link != null && size == 4) link.Credit((int)Get(data, 0)); break;
                    case Kind.Reset: if (link != null) link.Gone(); break;
                }
            }
        } catch (EndOfStreamException) { } catch (IOException) { } catch (ObjectDisposedException) { }
        lock (windows) { foreach (var w in windows.Values) w.Stop(); windows.Clear(); }
        lock (links) foreach (var l in new List<Link>(links.Values)) l.Gone();
    }

    // ---------- from the desktop to the proxy ----------
    async void FromLinux(Link link, int port) {
        TcpClient tcp = null;
        try {
            var here = Here(port);
            if (here != null) { TcpClient other; tcp = Pair(out other); here(other); await link.Carry(tcp).ConfigureAwait(false); return; }
            IPEndPoint there = Where(port);
            if (there == null) { await link.Refuse().ConfigureAwait(false); return; }
            tcp = new TcpClient(there.AddressFamily);
            await tcp.ConnectAsync(there.Address, there.Port).ConfigureAwait(false);
        } catch (Exception) { if (tcp != null) tcp.Close(); Quietly(link.Refuse()); return; }
        await link.Carry(tcp).ConfigureAwait(false);
    }
    /// Two ends of a connection inside this program.
    public static TcpClient Pair(out TcpClient other) {
        var l = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true }; l.Start(1);
        try {
            var one = new TcpClient(AddressFamily.InterNetwork); one.Connect(IPAddress.Loopback, ((IPEndPoint)l.LocalEndpoint).Port);
            while (true) { other = l.AcceptTcpClient(); if (other.Client.RemoteEndPoint.Equals(one.Client.LocalEndPoint)) return one; other.Close(); }      // someone else was faster
        } finally { l.Stop(); }
    }
    static async void Quietly(Task t) { try { await t.ConfigureAwait(false); } catch (Exception) { } }

    // ---------- from the window to the desktop ----------
    /// Serve these ports on 127.0.0.1. Returns those that another program already has.
    public List<int> Serve(ICollection<int> ports) {
        var taken = new List<int>();
        lock (windows) {
            foreach (int p in new List<int>(windows.Keys)) if (!ports.Contains(p)) { windows[p].Stop(); windows.Remove(p); }
            foreach (int p in ports) {
                if (windows.ContainsKey(p)) continue;
                var l = new TcpListener(IPAddress.Loopback, p) { ExclusiveAddressUse = true };
                try { l.Start(); } catch (SocketException) { taken.Add(p); continue; }
                windows[p] = l; Accept(l, p);
            }
        }
        return taken;
    }
    async void Accept(TcpListener l, int port) {
        while (true) {
            TcpClient tcp;
            try { tcp = await l.AcceptTcpClientAsync().ConfigureAwait(false); } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; } catch (SocketException) { continue; }
            Connect(tcp, port);
        }
    }
    /// Carry this connection to that port on the other side.
    public async void Connect(TcpClient tcp, int port) {
        Link link; lock (links) { link = new Link(this, next); next += 2; }
        try { await Send(Kind.Open, link.Number, new[] { (byte)(port >> 8), (byte)port }, 2).ConfigureAwait(false); } catch (Exception) { link.Gone(); tcp.Close(); return; }
        await link.Carry(tcp).ConfigureAwait(false);
    }

    /// One connection. Each side may have Window unread bytes under way, so a slow download never holds up the picture.
    class Link {
        public readonly uint Number;
        readonly Relay relay;
        readonly Queue<byte[]> inbox = new Queue<byte[]>();
        readonly SemaphoreSlim arrived = new SemaphoreSlim(0), more = new SemaphoreSlim(0);
        int credit = Window; bool gone; TcpClient tcp;

        public Link(Relay r, uint number) { relay = r; Number = number; lock (r.links) r.links[number] = this; }
        public void Arrived(byte[] data) { lock (inbox) inbox.Enqueue(data); arrived.Release(); }
        public void Credit(int n) { lock (inbox) credit += n; more.Release(); }
        public void Gone() { lock (inbox) { gone = true; if (tcp != null) tcp.Close(); } arrived.Release(); more.Release(); Forget(); }
        void Forget() { lock (relay.links) relay.links.Remove(Number); }
        public Task Refuse() { Forget(); return relay.Send(Kind.Reset, Number, null, 0); }

        public async Task Carry(TcpClient c) {
            lock (inbox) { tcp = c; if (gone) { c.Close(); return; } }
            try {
                c.NoDelay = true;
                NetworkStream s = c.GetStream();
                Task outward = Outward(s), inward = Inward(s);
                Task first = await Task.WhenAny(outward, inward).ConfigureAwait(false);
                await first.ConfigureAwait(false);             // one side ending is normal; one side failing ends both
                await Task.WhenAll(outward, inward).ConfigureAwait(false);
                c.Close(); Forget();                           // both ways finished, and the other side knows it too
            } catch (Exception) {
                bool tell; lock (inbox) tell = !gone;
                if (tell) Quietly(relay.Send(Kind.Reset, Number, null, 0));
                Gone();
            }
        }
        async Task Outward(NetworkStream s) {
            var b = new byte[Chunk]; int n;
            while ((n = await s.ReadAsync(b, 0, b.Length).ConfigureAwait(false)) > 0) {
                while (true) { lock (inbox) { if (gone) return; if (credit > 0) { credit -= n; break; } } await more.WaitAsync().ConfigureAwait(false); }
                await relay.Send(Kind.Data, Number, b, n).ConfigureAwait(false);
            }
            await relay.Send(Kind.End, Number, null, 0).ConfigureAwait(false);
        }
        async Task Inward(NetworkStream s) {
            int used = 0;
            while (true) {
                await arrived.WaitAsync().ConfigureAwait(false);
                byte[] data; lock (inbox) { if (gone) throw new IOException(); data = inbox.Dequeue(); }
                if (data.Length == 0) { tcp.Client.Shutdown(SocketShutdown.Send); return; }
                await s.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
                used += data.Length;
                if (used >= Window / 4) { var b = new byte[4]; Put(b, 0, (uint)used); used = 0; await relay.Send(Kind.Credit, Number, b, 4).ConfigureAwait(false); }
            }
        }
    }
}
