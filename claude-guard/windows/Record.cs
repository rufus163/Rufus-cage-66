// Records for a moment what leaves this PC, with the recorder that is part of Windows (pktmon), to see whether any try got out. The
// recording has the first bytes of your other apps' packets in it as well: only the service can read it, and it is deleted right after.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

class Record : IDisposable {
    readonly string folder = Path.Combine(Program.Data, "record"); bool on; static string Tool { get { return Path.Combine(Environment.SystemDirectory, "pktmon.exe"); } }
    public Record() {
        if (Directory.Exists(folder)) Directory.Delete(folder, true); Directory.CreateDirectory(folder); if (!File.Exists(Tool)) return;
        on = Ways.Run(Tool, "start --capture --pkt-size 200 --file-name \"" + Path.Combine(folder, "x.etl") + "\" --file-size 128", 15).StartsWith("code 0");
    }
    /// A packet of our own to an address that belongs to nobody. If even that is not in the recording, the recording proves nothing
    public static void Own(IEnumerable<Card> cards) { foreach (var c in cards.Where(c => c.Own)) foreach (var a in c.Addresses.Where(a => !Answers.IsSix(a.Text)).Take(1)) try { using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) { s.Bind(new IPEndPoint(IPAddress.Parse(a.Text), 0)); s.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31, IPAddress.HostToNetworkOrder(c.Index)); s.SendTo(Encoding.ASCII.GetBytes("CGP-0-250-"), new IPEndPoint(IPAddress.Parse(Found.Four(0, 250)), 443)); } } catch (SocketException) { } }
    /// Ends it. Null: nothing was recorded, or not even our own packet
    public List<byte[]> End() {
        if (!on) return null; Thread.Sleep(700); on = false; Ways.Run(Tool, "stop", 30); string to = Path.Combine(folder, "x.pcapng"); Ways.Run(Tool, "etl2pcap \"" + Path.Combine(folder, "x.etl") + "\" --out \"" + to + "\"", 40); if (!File.Exists(to)) return null;
        var all = Found.Packets(File.ReadAllBytes(to)); return all.Any(p => Found.Left(p, 0, 250)) ? all : null;
    }
    public void Dispose() { if (on) { on = false; Ways.Run(Tool, "stop", 30); } try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}
