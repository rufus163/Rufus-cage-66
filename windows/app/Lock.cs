// The lock. The gateway starts locked: nothing leaves, not even through your VPN. `claudecage check` runs every test and
// unlocks it only when all of them have passed. What it cannot find out counts as not passed. The gateway keeps watching, and
// locks by itself (see ../../macos/gateway/gate). The same as cmd_gate in ../../macos/claudecage.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

static partial class Goldcage {
    static string Gateway { get { return Engine.IsUp ? Engine.Docker("ps", "-q", "--filter", "label=com.docker.compose.project=" + p.Project, "--filter", "label=com.docker.compose.service=gateway", "--filter", "label=com.docker.compose.oneoff=False").Text.Split('\n')[0].Trim() : ""; } }
    static Output Gate(params string[] a) { string g = Gateway; return g == "" ? new Output { Code = 1 } : Engine.Docker(new[] { "exec", g, "gate" }.Concat(a).ToArray()); }
    static bool Unlocked { get { return Gate("status").Text.StartsWith("open"); } }
    static readonly string[] must = "tunnel direct ipv6 dns proxy lan rules closed folders serial card radio settings native windows powers engine kernel sandbox clock browser".Split(' ');

    static bool Known(string list, string net) { return p[list].Split(';').Contains(net); }      // Known("VPN_NETS", "AS20473 US")
    static string Checker { get { return Path.Combine(Place.Src, "payload", "desktop", "root", "usr", "local", "bin", "safety-check"); } }

    /// One go at all the tests.
    class Round {
        public bool Lines, Wrong; public string Why = "", Zone = "", Ip = "", Net = "", At = "", AskIp = "", AskNet = "", AskAt = ""; readonly object one = new object();
        /// Kinds: ok, info, look and bad. The last two keep it locked.
        public void Line(string kind, string section, string text) {
            if (kind == "look" || kind == "bad") Wrong = true;
            if (Lines) Raw("{\"section\":\"" + section + "\",\"kind\":\"" + kind + "\",\"text\":" + Layer.Json(text) + "}"); else lock (one) Mark(kind, text);
        }
        public void Raw(string line) { lock (one) Ui.Say(line); }
        static void Mark(string kind, string text) {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = kind == "ok" ? ConsoleColor.Green : kind == "look" ? ConsoleColor.Yellow : kind == "bad" ? ConsoleColor.Red : Console.ForegroundColor;
            Console.Write(kind == "ok" ? "  ok    " : kind == "look" ? "  LOOK  " : kind == "bad" ? "  FAIL  " : "        "); if (!Console.IsOutputRedirected) Console.ResetColor(); Console.WriteLine(text);
        }
        public void Answer(string gate, string why, string ip, string net, string at, string mine) {      // the last line for the app: gate, why, and what to ask
            var f = At3(at); if (Lines) Raw("{\"gate\":\"" + gate + "\",\"why\":\"" + why + "\",\"ip\":" + Layer.Json(ip) + ",\"net\":" + Layer.Json(net) + ",\"place\":" + Layer.Json(net == "" ? "" : string.Join(", ", f.Take(2).Where(x => x != ""))) + ",\"org\":" + Layer.Json(f[2]) + ",\"mac\":" + Layer.Json(mine) + "}");
        }
    }
    /// CITY|COUNTRY|COMPANY|TIME ZONE
    static string[] At3(string at) { return (at + "||||").Split('|'); }
    static string Where(string[] f) { return string.Join(", ", new[] { f[0], f[1], f[2] }.Where(x => x != "")); }

    /// What websites see, against the VPN you confirmed.
    static void CheckAddress(Round r) {
        var sites = Gate("sites").Text.Split('\n').Select(l => l.Trim().Split(new[] { '|' }, 3)).Where(x => x.Length == 3).ToList();
        var seen = sites.Where(x => x[0] == "site" && x[2] != "").ToList(); var about = new Dictionary<string, string[]>();      // address: network, CITY|COUNTRY|COMPANY|TIME ZONE
        foreach (var x in sites.Where(x => x[0] == "about" && x[2] != "")) about[x[1]] = (x[2] + "|").Split(new[] { '|' }, 2);
        Func<string, string> net = a => about.ContainsKey(a) ? about[a][0] : "", at = a => about.ContainsKey(a) ? about[a][1] : "";
        if (seen.Count < 3) { r.Line("bad", "address", seen.Count == 0 ? "No website answers through your VPN. Is it connected?" : "Only " + seen.Count + " of 5 websites answered, too few to be sure. Check your VPN, then try again"); r.Why = "offline"; return; }
        string main = seen.GroupBy(x => x[2]).OrderByDescending(g => g.Count()).First().Key, words = "Websites see " + main + ": " + Where(At3(at(main)));
        if (net(main) == "") { r.Line("bad", "address", "Websites see " + main + ", but whose address that is could not be looked up"); r.Why = "offline"; return; }
        r.Ip = main; r.Net = net(main); r.At = at(main);
        if (Known("OWN_NETS", r.Net)) { r.Line("bad", "address", words + ". You said that is your own connection, so your VPN is not hiding you"); r.Why = "own"; return; }
        if (!Known("VPN_NETS", r.Net)) { r.Line("look", "address", words); r.AskIp = main; r.AskNet = r.Net; r.AskAt = r.At; return; }
        r.Line("ok", "address", words + ". That is your VPN");
        bool other = false;
        foreach (var g in seen.GroupBy(x => x[2]).Where(g => g.Key != main)) {
            string a = g.Key, who = string.Join(" and ", g.Select(x => x[1] == "China" ? "A site in China" : x[1]));
            if (net(a) != "" && Known("VPN_NETS", net(a))) { r.Line("ok", "address", who + " saw another address of your VPN, " + a); continue; }
            other = true;
            if (net(a) != "" && Known("OWN_NETS", net(a))) { r.Line("bad", "address", who + " saw your own connection, " + a + ". Your VPN app sends some sites around the VPN: switch it from Rule or Bypass to Global mode"); continue; }
            r.Line("look", "address", who + " saw a different address: " + a + (net(a) == "" ? "" : " (" + Where(At3(at(a))) + ")")); if (net(a) != "") { r.AskIp = a; r.AskNet = net(a); r.AskAt = at(a); }
        }
        if (other) { r.Why = "around"; return; }
        r.Line("ok", "address", seen.Count + " websites in different countries all see your VPN");
        string zone = At3(r.At)[3]; if (!Regex.IsMatch(zone, @"^[A-Za-z0-9_+-]+(/[A-Za-z0-9_+-]+)*$")) return;
        var two = Engine.Docker("exec", Box, "sh", "-c", "for z; do [ -e /usr/share/zoneinfo/$z ] && TZ=$z date +%z || echo none; done", "-", zone, p["CAGE_TZ"]).Text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (two.Length != 2 || two[0] == "none" || two[0] == two[1]) return;
        if (p["CLOCK"] == "fixed") { r.Line("look", "address", "The clock in here says " + p["CAGE_TZ"] + ", but your address is in " + zone + ". Websites can notice. To let it follow your VPN: " + p.Prefix + " config CAGE_TZ auto"); r.Why = "clock"; return; }
        r.Zone = zone;
    }
    /// From out here, where nothing inside can pretend.
    static void CheckOutside(Round r) {
        string g = Gateway, i = Engine.Docker("inspect", "--format", "{{.HostConfig.NetworkMode}} {{.HostConfig.Privileged}} {{.HostConfig.PidMode}}. {{.HostConfig.CapAdd}} {{.HostConfig.CapDrop}} {{len .HostConfig.Devices}}{{range .HostConfig.Devices}}{{.PathOnHost}}{{end}} {{range .HostConfig.SecurityOpt}}{{printf \"%.12s\" .}} {{end}}{{range .Mounts}}[{{.Destination}}]{{end}}", Box).Line;
        if (g != "" && Regex.IsMatch(i, "^container:" + g + @"\w* false \. \[\] \[[^\]]*NET_RAW[^\]]*\] (0" + (p.Card ? "|1/dev/dxg" : "") + ") seccomp")) r.Line("ok", "outside", i.Contains(" 1/dev/dxg ") ? "Seen from Windows: no network or powers of its own, and no device but your graphics card" : "Seen from Windows: no network, devices or powers of its own"); else r.Line("bad", "outside", "The cage was started with other rights than it should have");
        if (string.Join("", Regex.Matches(i, @"\[/[^\]]*\]").Cast<Match>().Select(m => m.Value).Where(m => !p.Card || m != "[/usr/lib/wsl/lib]" && m != "[/usr/lib/wsl/drivers]").OrderBy(x => x)) == "[/config][/workspace]") r.Line("ok", "outside", p.Files ? "It has no drive of your PC: the filter for your files runs out here" : "It was given the shared folder and its own data, nothing else of your PC"); else r.Line("bad", "outside", "It was given more folders than the shared one");
        if (Gate("rules").Ok) r.Line("ok", "outside", "The firewall refuses everything that is not explicitly allowed"); else r.Line("bad", "outside", "The firewall is not the one that belongs here");
    }
    /// The cage's own tests, sent in fresh each time rather than using the copy in there. Returns the names of those that ran.
    static List<string> CheckInside(Round r, params string[] how) {
        byte[] program = Encoding.UTF8.GetBytes(File.ReadAllText(Checker).Replace("\r\n", "\n")); var ran = new List<string>(); string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Engine.Get(s => s.Write(program, 0, program.Length), s => {
            string l; using (var t = new StreamReader(s, new UTF8Encoding(false))) while ((l = t.ReadLine()) != null) {
                var m = Regex.Match(l, "^{\"id\": \"[^\"]*\", \"check\": \"(\\w+)\", \"section\": \"\\w+\", \"kind\": \"(ok|look|bad|info)\", \"text\": \"((?:[^\"\\\\]|\\\\.)*)\""); if (!m.Success) continue;
                if (m.Groups[2].Value != "ok" && m.Groups[2].Value != "info") r.Wrong = true;
                ran.Add(m.Groups[1].Value + ":" + m.Groups[2].Value);
                if (r.Lines) r.Raw(l); else r.Line(m.Groups[2].Value, "", Regex.Replace(m.Groups[3].Value, @"\\u([0-9a-f]{4})|\\(.)", x => x.Groups[1].Success ? ((char)Convert.ToInt32(x.Groups[1].Value, 16)).ToString() : x.Groups[2].Value));
            }
        }, new[] { "docker", "exec", "-i", "-e", "CAGE_PORTS=" + p["HOST_PORTS"], "-e", "CAGE_FOLDER=" + (Files.Within(p["WORKSPACE"], home) ? "1" : "0"), "-e", "CAGE_FILES=" + (p.Files ? "1" : ""), "-e", "CAGE_CARD=" + (p.Card ? "1" : ""), "-e", "CAGE_OPEN=" + (Unlocked ? "1" : ""), "-e", "CAGE_WANT=" + p["CAGE_TZ"] + " " + p["CAGE_LANG"], Box, "/usr/bin/python3", "-I", "-", "--lines" }.Concat(how).ToArray());
        return ran;
    }

    /// 0: open. 1: locked. 2: locked until you say whether this is your VPN.
    static int CheckGate(bool lines) {
        NeedSetup(); if (!Running) throw new Problem("Not running. Run: " + p.Prefix + " start");
        bool again = false; Round r; string mine = "";
        while (true) {
            if (!Unlocked) Gate("close", "check", "Checking");
            r = new Round { Lines = lines }; if (!lines) Ui.Step("Checking before anything goes online...");
            var address = Task.Run(() => CheckAddress(r));
            CheckOutside(r); var ran = CheckInside(r, "--gate");
            foreach (string name in must.Where(n => !ran.Any(x => x.StartsWith(n + ":")))) r.Line("bad", "walls", "A test did not run (" + name + ")");
            try { address.Wait(); } catch (AggregateException e) { r.Line("bad", "address", "Your address could not be checked: " + e.InnerException.Message); }
            if (r.Zone != "" && !again) {      // VPN in another time zone: the clock follows it, then everything again
                again = true; p["CAGE_TZ"] = r.Zone; Gate("close", "check", "Matching the clock to your VPN"); string note = "Setting the clock to " + r.Zone + ", where your VPN is";
                if (lines) r.Raw("{\"note\":" + Layer.Json(note) + "}"); else Ui.Say(note + ".");
                QuitApps(); PushEnvironment(); BringUp(); for (int n = 0; n < 100 && !WindowAnswers(); n++) System.Threading.Thread.Sleep(300); continue;
            }
            if (r.AskNet == "") break;
            mine = Curl(6, "--noproxy", "*", "https://ipinfo.io/ip").Line; if (!Regex.IsMatch(mine, @"^[0-9.]{7,15}$")) mine = "";
            if (!lines && Ui.Interactive && !Ui.Yes && !Console.IsOutputRedirected) {
                if (mine != "") Ui.Say(mine == r.AskIp ? "Your PC has this address too. That is right if your VPN covers the whole PC." : "Your PC's own address is another one, " + mine + ".");
                string a = Ui.Read("Is " + r.AskIp + " (" + Where(At3(r.AskAt)) + ") your VPN? [y/n] ").ToLowerInvariant();
                if (a == "y" || a == "yes") { Vpn("yes", r.AskNet); continue; } if (a == "n" || a == "no") { Vpn("no", r.AskNet); continue; }
            }
            Gate("close", "ask", "Is this your VPN?"); r.Answer("ask", "", r.AskIp, r.AskNet, r.AskAt, mine);
            if (!lines) Ui.Warn("LOCKED: nothing goes online until you have said whether that is your VPN. In Terminal: " + p.Prefix + " vpn yes \"" + r.AskNet + "\"   or open Claude Cage.");
            return 2;
        }
        if (!r.Wrong && r.Net != "") {
            byte[] nets = Encoding.UTF8.GetBytes(p["VPN_NETS"]); Engine.Get(s => s.Write(nets, 0, nets.Length), null, "docker", "exec", "-i", Box, "sh", "-c", "cat > /run/cage-vpn");
            if (Gate("open", r.Net, r.Ip).Ok) {
                var ran = CheckInside(r, "--after", r.Ip);
                if (!r.Wrong && ran.Count(x => x.EndsWith(":ok")) >= 3) { r.Answer("open", "", r.Ip, r.Net, r.At, ""); if (!lines) Ui.Step("All good. Everything goes out as " + r.Ip + "."); return 0; }
            }
            Gate("close", "leak", "A test failed after unlocking"); r.Answer("closed", "leak", r.Ip, r.Net, "", ""); if (!lines) Ui.Warn("LOCKED again: see above."); return 1;
        }
        string why = r.Why == "" ? "check" : r.Why; bool own = why == "own";      // with the address, in case that answer was a mistake
        Gate("close", why, why == "offline" ? "Your VPN does not answer" : "A check did not pass"); r.Answer("closed", why, own ? r.Ip : "", own ? r.Net : "", own ? r.At : "", "");
        if (!lines) Ui.Warn("LOCKED: nothing goes online until every line is ok."); return 1;
    }
    static void NeedOpen() { if (!Unlocked && CheckGate(false) != 0) throw new Problem("Not started, because nothing in here may go online yet."); }

    static void Vpn(params string[] a) {      // vpn yes|no|forget "AS20473 US"
        if (a.Length == 0) { Ui.Say("Your VPN: " + (p["VPN_NETS"] == "" ? "not confirmed yet" : p["VPN_NETS"])); if (p["OWN_NETS"] != "") Ui.Say("Your own connection: " + p["OWN_NETS"]); return; }
        if (a.Length != 2 || !new[] { "yes", "no", "forget" }.Contains(a[0]) || !Regex.IsMatch(a[1], "^AS[0-9]+ [A-Z][A-Z]$")) throw new Problem("Usage: " + p.Prefix + " vpn [yes|no|forget \"AS20473 US\"]");
        foreach (string k in new[] { "VPN_NETS", "OWN_NETS" }) p[k] = string.Join(";", p[k].Split(';').Where(x => x != "" && x != a[1]).Concat((a[0] == "yes" ? "VPN_NETS" : a[0] == "no" ? "OWN_NETS" : "") == k ? new[] { a[1] } : new string[0]));
    }
    static int GateCommand(string[] a) {
        string what = a.FirstOrDefault() ?? "";
        if (what == "" || what == "--lines") return CheckGate(what != "");
        if (what != "follow" && what != "now" && what != "status") throw new Problem("Usage: " + p.Prefix + " gate [--lines]");
        string g = Gateway; return g == "" ? 1 : Engine.Here("docker", "exec", "-i", g, "gate", what);
    }
}
