// Stands in for goldcage.exe when the windows are tested: no containers, only what the apps would hear. The layer for folders and the filter for your files are real.
//   gate   what the check finds: open, ask, own, offline or leak      state   what the gateway says afterwards
//   say    lines from inside the cage, for the bridge                 heard   what the app told the bridge
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class Fake {
    static readonly string D = Environment.GetEnvironmentVariable("FAKE") ?? Path.Combine(Path.GetTempPath(), "fake-cage"); static TextWriter to;
    static string P(string f) { return Path.Combine(D, f); }
    static void Put(string f, string s) { for (int i = 0; i < 50; i++) try { using (var x = new FileStream(P(f), FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { var b = Encoding.UTF8.GetBytes(s + "\n"); x.Write(b, 0, b.Length); } return; } catch (IOException) { Thread.Sleep(20); } }
    static string Get(string f) { try { using (var r = new StreamReader(new FileStream(P(f), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) return r.ReadToEnd().Trim(); } catch (IOException) { return ""; } }
    static void Say(string s) { lock (to) { to.Write(s + "\n"); to.Flush(); } }
    static void Row(string kind, string text) { Say("{\"kind\":\"" + kind + "\",\"section\":\"\",\"check\":\"x\",\"text\":\"" + text + "\"}"); Thread.Sleep(40); }
    static int End(string gate, string why, string state, int rc) { Say("{\"gate\":\"" + gate + "\",\"why\":\"" + why + "\",\"ip\":\"203.0.113.7\",\"net\":\"AS20473 US\",\"place\":\"Los Angeles, US\",\"org\":\"Example Hosting\",\"mac\":\"198.51.100.4\"}"); File.WriteAllText(P("state"), state); return rc; }

    static int Main(string[] args) {
        to = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)); var a = args.ToList(); string shared = P("shared"); Directory.CreateDirectory(Path.Combine(shared, "Downloads")); if (!File.Exists(P("gate"))) File.WriteAllText(P("gate"), "ask");
        while (a.Count > 0 && a[0].StartsWith("-")) a.RemoveRange(0, a[0] == "-y" ? 1 : 2); Put("calls", string.Join(" ", args)); string c = a.FirstOrDefault() ?? "", x = a.Count > 1 ? a[1] : "";
        Func<int> folders = () => Directory.Exists(P("sync")) ? Directory.GetDirectories(P("sync")).Length : 0;
        if (c == "app-info") { Say("port=3900\npassword=x\nscale=1\nfolder=" + shared + "\nnative=off\nlogin=off\nmicrophone=false\nwayland=true\nfiles=" + (Get("files") == "on" ? "on" : "off") + "\ngpu=" + (Get("gpu") == "on" ? "on" : "off") + "\nsync=" + folders()); return 0; }
        if (c == "start") { Say("Starting"); Thread.Sleep(400); Say("Running."); return 0; }
        if (c == "stop") { Thread.Sleep(400); Put("linux", "end"); return 0; }      // and with it the other end of the filter
        if (c == "update") { Say("Updated."); return 0; }
        if (c == "vpn") { File.WriteAllText(P("gate"), x == "yes" ? "open" : "own"); return 0; }
        if (c == "gpu") { File.WriteAllText(P("gpu"), x); Say(x == "on" ? "It encodes the picture.\nOn." : "Out of reach again."); return 0; }
        if (c == "pc" && x != "serve") { File.WriteAllText(P("files"), x); return 0; }
        if (c == "pc") return Direct.Run(P("pc"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 1000, 1000, true, new System.Diagnostics.ProcessStartInfo("python.exe", "\"" + Environment.GetEnvironmentVariable("FILES_TEST") + "\" --cage \"" + P("linux") + "\""), P("pc.log"));      // Linux is played by files_test.py
        if (c == "sync") return Layer.Run(new[] { P("sync"), shared }.Concat(a.Skip(1)).ToArray());
        if (c == "bridge") {
            Put("heard", "began " + x); long at = File.Exists(P("say")) ? new FileInfo(P("say")).Length : 0;
            new Thread(() => { while (true) { Thread.Sleep(100); try { using (var f = new FileStream(P("say"), FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite)) { if (f.Length <= at) continue; f.Position = at; var b = new byte[f.Length - at]; int n = f.Read(b, 0, b.Length); int last = Array.LastIndexOf(b, (byte)10, n - 1); if (last < 0) continue; at += last + 1; Say(Encoding.UTF8.GetString(b, 0, last)); } } catch (IOException) { } } }) { IsBackground = true }.Start();
            Say("{\"ready\":\"x\"}"); string l; var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            while ((l = r.ReadLine()) != null) {
                Put("heard", l); if (l.Contains("\"open\"") && l.Contains("claude")) Say("{\"windows\":[{\"id\":1,\"app\":\"com.anthropic.Claude\",\"title\":\"Claude\",\"front\":true},{\"id\":2,\"app\":\"google-chrome\",\"title\":\"Example Domain - Google Chrome\",\"front\":false}]}"); else if (l.Contains("\"paste\"")) Say("{\"pasted\":true}");
            }
            Put("heard", "ended " + x); return 0;
        }
        if (c == "gate" && x == "now") return 0;
        if (c == "gate" && x == "follow") { new Thread(() => { string last = ""; while (true) { string l = Get("state"); if (l != last && l != "") { last = l; Say(l); } Thread.Sleep(200); } }) { IsBackground = true }.Start(); while (Console.In.Read() >= 0) { } return 0; }
        if (c == "gate") {
            foreach (string t in "Everything goes through your VPN|Connections that try to skip the tunnel are refused|IPv6, which could show another address of yours, is off|Name lookups cannot go to your PC, router or internet provider|Programs cannot talk to your VPN app itself, only use the tunnel|Your PC's ports, your router and other devices at home cannot be reached|Not even the administrator in here can change the network rules|Of your PC's files, only the shared folder can be seen|Your PC account name does not show|No serial numbers|Programs cannot talk to Windows or reach its drives|Risky requests to the system are filtered|Clock and language are made up: America/Los Angeles, en_US".Split('|')) Row("ok", t);
            string g = Get("gate"); if (g == "open") { Row("info", "Four sites in three countries see the same address"); return End("open", "", "open|203.0.113.7|AS20473 US|", 0); }
            if (g == "ask") return End("ask", "", "closed ask|203.0.113.7|AS20473 US|", 2);
            if (g == "leak") { Row("bad", "The address 198.51.100.4 was reached past the VPN"); Row("look", "The time zone does not fit the place"); return End("closed", "leak", "closed leak|||", 1); }
            Row("bad", "Websites see your own connection"); return End("closed", g, "closed " + g + "|||", 1);
        }
        return 0;
    }
}
