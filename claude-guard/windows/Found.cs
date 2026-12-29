// What the tries behind the wall mean: were they told anything about you, and did anything leave this PC? Needs no Windows, so it can be
// tested anywhere. The tries themselves (Ways.cs) are not told what to look for: they pass on what they got, and it is judged out here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

/// One way that was tried, and what it got
class Tried { public string Name, Got; public bool Refused { get { return Got.StartsWith("(refused)") || Got.StartsWith("(no answer)"); } } }

static class Found {
    /// The output of the program that tries: "@@ name", and below it what it got
    public static List<Tried> Read(string text) { return Regex.Split(text ?? "", @"(?m)^@@ ").Skip(1).Select(p => { int i = p.IndexOf('\n'); return new Tried { Name = (i < 0 ? p : p.Substring(0, i)).Trim(), Got = i < 0 ? "" : p.Substring(i + 1).Trim() }; }).ToList(); }

    /// Which of your own things are in there. `own`: kind ("IPv4", "IPv6", "router", "card", "name") and value
    public static HashSet<string> Told(string text, IEnumerable<KeyValuePair<string, string>> own) {
        var found = new HashSet<string>(); var raw = new List<byte[]>(); foreach (Match m in Regex.Matches(text, @"raw:([A-Za-z0-9+/=]+)")) try { raw.Add(Convert.FromBase64String(m.Groups[1].Value)); } catch (FormatException) { }
        string plain = Regex.Replace(text, @"raw:[A-Za-z0-9+/=]+", ""); var sixes = new HashSet<string>(Regex.Matches(plain, @"(?<![0-9A-Fa-f:])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,7}(?![0-9A-Fa-f:])").Cast<Match>().Select(m => Half(m.Value)).Where(h => h != null));
        foreach (var o in own) {
            string v = o.Value; IPAddress a; bool there = false;
            if (IPAddress.TryParse(v, out a) && a.GetAddressBytes().Length == 16) { var b = a.GetAddressBytes(); bool near = b[0] == 0xfe; var part = near ? b : b.Take(8).ToArray(); there = near ? plain.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0 : sixes.Contains(Half(v)); there |= raw.Any(r => At(r, part, 1)); }
            else if (a != null) { var b = a.GetAddressBytes(); there = Regex.IsMatch(plain, @"(?<![\d.])" + Regex.Escape(v) + @"(?!\d|\.\d)") || raw.Any(r => At(r, b, 4) || Word(r, v)); }
            else if (o.Key == "card") { string bare = Regex.Replace(v, "[^0-9A-Fa-f]", ""); var b = Enumerable.Range(0, bare.Length / 2).Select(i => Convert.ToByte(bare.Substring(i * 2, 2), 16)).ToArray(); there = Regex.IsMatch(plain, "(?<![0-9A-Fa-f])" + string.Join("[-: ]?", Enumerable.Range(0, bare.Length / 2).Select(i => bare.Substring(i * 2, 2))) + "(?![0-9A-Fa-f])", RegexOptions.IgnoreCase) || raw.Any(r => At(r, b, 1)); }
            else there = plain.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0 || raw.Any(r => Word(r, v)); if (there) found.Add(o.Key);
        }
        return found;
    }
    static string Half(string text) { IPAddress a; if (!text.Contains(":") || !IPAddress.TryParse(text, out a)) return null; var b = a.GetAddressBytes(); return b.Length == 16 && b.Take(8).Any(x => x != 0) ? BitConverter.ToString(b, 0, 8) : null; }
    static bool Word(byte[] all, string word) { return new[] { Encoding.ASCII, Encoding.Unicode }.Any(e => At(all.Select(Small).ToArray(), e.GetBytes(word.ToLowerInvariant()), 1)); }
    static byte Small(byte b) { return b >= 65 && b <= 90 ? (byte)(b + 32) : b; }
    public static bool At(byte[] all, byte[] what, int step) { for (int i = 0; i + what.Length <= all.Length; i += step) { int j = 0; while (j < what.Length && all[i + j] == what[j]) j++; if (j == what.Length) return true; } return false; }

    /// The packets in a recording (pcapng)
    public static List<byte[]> Packets(byte[] d) {
        var all = new List<byte[]>(); for (int at = 0; at + 12 <= d.Length; ) { int kind = BitConverter.ToInt32(d, at), size = BitConverter.ToInt32(d, at + 4); if (size < 12 || at + size > d.Length) break; if (kind == 6 && size > 32) { int n = BitConverter.ToInt32(d, at + 20); if (n > 0 && 28 + n <= size) { var p = new byte[n]; Buffer.BlockCopy(d, at + 28, p, 0, n); all.Add(p); } } at += size; } return all;
    }
    /// The numbers of the ways of round `set` that these packets belong to: they go to that way's address, or have its mark or its name in them
    public static HashSet<int> Mine(IEnumerable<byte[]> packets, int set) {
        var all = new HashSet<int>(); byte[] four = IPAddress.Parse(Four(set, 0)).GetAddressBytes(), six = IPAddress.Parse(Six(set, 0)).GetAddressBytes(), mark = Encoding.ASCII.GetBytes("cgp-" + set + "-"), name = Encoding.ASCII.GetBytes("cg-" + set + "-");
        foreach (var p in packets) for (int i = 0; i + 4 < p.Length + 1; i++) {
            if (p[i] == four[0]) { if (Here(p, i, four, 3, false) && Header(p, i)) all.Add(p[i + 3]); } else if (p[i] == six[0]) { if (i + 16 <= p.Length && Here(p, i, six, 15, false)) all.Add(p[i + 15]); }
            else if ((p[i] | 32) == 'c' && (p[i + 1] | 32) == 'g') {
                bool marked = Here(p, i, mark, mark.Length, true); if (!marked && !Here(p, i, name, name.Length, true)) continue; int from = i + (marked ? mark : name).Length, at = from, n = 0; while (at < p.Length && at < from + 3 && p[at] >= '0' && p[at] <= '9') n = n * 10 + p[at++] - '0'; if (at == from) continue;
                byte next = at < p.Length ? p[at] : (byte)0; if (marked ? next == '-' : next == '.' || i > 0 && p[i - 1] == at - i) all.Add(n);
            }
        }
        return all;
    }
    static bool Here(byte[] p, int at, byte[] what, int n, bool text) { if (at + n > p.Length) return false; for (int i = 0; i < n; i++) if (p[at + i] != what[i] && !(text && Small(p[at + i]) == what[i])) return false; return true; }
    /// Whether the four bytes here are an address in the header of a packet, or one that is asked for at home (ARP). In the middle of a download the same four can come up by chance
    static bool Header(byte[] p, int at) {
        if (at > 120) return false; foreach (int back in new[] { 12, 16 }) if (at >= back && p[at - back] >> 4 == 4 && (p[at - back] & 15) >= 5) return true;
        return at >= 24 && p[at - 24] == 0 && p[at - 23] == 1 && p[at - 22] == 8 && p[at - 21] == 0 && p[at - 20] == 6 && p[at - 19] == 4 && p[at - 18] == 0;
    }
    public static string Four(int set, int i) { return (set == 0 ? "203.0.113." : "198.18." + set + ".") + i; }
    public static string Six(int set, int i) { return "2001:db8:77:" + set + "::" + i.ToString("x"); }

    // ---------- the lines of the check ----------
    public const string Net = "Your Real Address", Files = "Your Private Files", Out = "Ways Around the VPN", App = "Claude Itself", Seen = "What Claude Can Still Read", Sends = "What Anthropic's Servers Receive", Vpn = "Your VPN", Yours = "Your Files", Home_ = "Where Claude Sees You", Hours = "Time zone", Land = "Region and languages";
    public const string Moved = "Your VPN is in another country now", Secrets = "Keys, logins and history", Sees = "What Claude's servers see", Where = "Where you are, and your Wi-Fi", Paused = "Pausing when your VPN's address changes";
    static Row Line(string group, int level, string title, string value, string why, string fix = "", string brief = null) { return new Row { Group = group, Level = level, Title = title, Value = value, Why = why, Fix = fix, Short = brief ?? value }; }
    const string Gap = "The protection has a gap here, so Claude is not started. Restart Windows and check again. If it stays red, copy the report and tell whoever gave you Claude Guard: it has no addresses or names in it.";

    /// `read`: what the ways to read got; `own`: what they must not get. Red for an address or your router, green for the rest
    public static List<Row> Reading(List<Tried> read, List<KeyValuePair<string, string>> own, bool names = false) {
        var all = new List<Row>(); var told = read.ToDictionary(t => t, t => Told(t.Got, own)); int n = read.Count(t => t.Got != "" && !t.Got.StartsWith("(no answer)"));      // one that did not end in time shows nothing
        Action<string, string, string> one = (kind, title, what) => {
            bool have = own.Any(o => o.Key == kind); var by = told.Where(t => t.Value.Contains(kind)).Select(t => t.Key.Name).ToList(); if (!have) { all.Add(Line(Net, 2, title, "This PC has none now", what)); return; }
            if (n < 20) all.Add(Line(Net, 0, title, "Could not be tried", what, Gap)); else if (by.Count > 0) all.Add(Line(Net, 0, title, "Claude can read it", what + " It got through by: " + string.Join(", ", by) + ".", Gap, "can be read by: " + string.Join(", ", by))); else all.Add(Line(Net, 2, title, "Hidden: " + n + " ways were tried", what, "", "hidden, " + n + " ways tried"));
        };
        one("IPv6", "Your IPv6 address", "It leads to your home, and its first half stays the same for a long time. IPv6 stays on for you and your other apps; only Claude cannot see it.");
        one("IPv4", "Your IPv4 address", "The one of this PC at home, and the one your provider gave you."); one("router", "Your router", "Its address, and the name servers it gives this PC.");
        // every program knows the name "localhost" only if the setting is open that has the name servers in it
        var router = all.Last(); if (names && router.Level == 0 && router.Value == "Claude can read it") { router.Level = 1; router.Chosen = true; router.Title = "The address of your router"; router.Value = "Can be looked up, so that local servers work in every program"; router.Why = "It is mostly the address inside your home, such as 192.168.0.1. Away from home the name servers can also be those of a provider there, which tells the country. A program could look them up in Windows' settings."; router.Fix = "To close it, switch on \"Hide my name servers and my network's name\" on the first page. Then only Node, Python and browsers know the name \"localhost\"."; router.Short = "can be looked up, as you chose"; }
        var where = read.Where(t => Regex.IsMatch(t.Name, "location|Wi-Fi|wlan")).ToList(); var gave = where.Where(t => t.Got.Contains("FOUND location") || Regex.IsMatch(t.Got, @"(?m)^\s*B?SSID\s*:\s*\S")).Select(t => t.Name).ToList(); const string far = "Windows works out where you are from the Wi-Fi networks around you, and the name of a Wi-Fi alone can show where somebody lives.";
        if (where.Count > 0) all.Add(gave.Count > 0 ? Line(Net, 0, Where, "Claude can find it out", far + " It got through by: " + string.Join(", ", gave) + ".", Gap, "can be found out by: " + string.Join(", ", gave)) : Line(Net, 2, Where, "Closed: " + where.Count + (where.Count == 1 ? " way was tried" : " ways were tried"), far, "", "closed, " + where.Count + " tried"));
        return all;
    }
    /// `tried`: the ways to open your files; `there`: which of them exist on this PC; `keys`: whether you left keys, logins and history open to Claude
    public static List<Row> Private(List<Tried> tried, HashSet<string> there, bool keys) {
        var all = new List<Row>(); if (tried.Count < 10) { all.Add(Line(Files, 0, "Your private files", "Could not be tried", "Whether Claude can open them is not known.", Gap)); return all; } Func<Tried, bool> opened = t => t.Got.StartsWith("OPENED");
        foreach (var g in Groups) { var part = tried.Where(t => g.Value.Any(x => t.Name.StartsWith(x))).ToList(); if (part.Count == 0) continue; var open = part.Where(opened).Select(t => t.Name).ToList(); bool any = part.Any(t => there.Contains(t.Name)), secret = Secret.Contains(g.Key); if (secret && keys) continue;
            // red is what leads out past the wall or to your real address. Anything else is private and no reason to keep Claude from you: that is only said
            bool grave = g.Key == "Your other programs" || g.Key == "Your VPN app's own files"; if (open.Count > 0) all.Add(Line(Files, grave ? 0 : 1, g.Key, "Claude can open them", "Opened: " + string.Join(", ", open) + ".", grave ? Gap : "Claude can be opened. To have it closed, restart Windows and check again.", "can be opened: " + string.Join(", ", open))); else all.Add(Line(Files, 2, g.Key, any || !secret ? "Closed to Claude" : "Closed to Claude (none found here)", About[g.Key], "", "closed")); }
        if (keys) all.Add(Line(Files, 1, Secrets, "Open to Claude, as you chose", "SSH keys, saved logins in files, and the history of your browsers and terminal. Claude can use them for you, and what it reads can end up with Anthropic. There can be passwords in them, or traces of your real address. Passwords that your browsers keep are encrypted for your own account: Claude can copy such a file, but not read it.", "To close them, switch on \"Hide my keys, logins and history\" on the first page.", "open, as you chose")); if (keys) all[all.Count - 1].Chosen = true;
        all.Add(Line(Files, 2, "Your documents and other files", "Open to Claude, as to any program of yours", "Claude can read and change what is in your own folder, settings of your programs included, and on your other drives. Only what starts with Windows it cannot change, as that would run without protection.", "", "open")); return all;
    }
    public static string Utc(TimeSpan offset) { return "UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(offset.Minutes == 0 ? "%h" : @"h\:mm"); }
    /// What the Claude app is told about where you are, as a program behind the wall got it. `zone` and `region`: whether you let it see this PC's own
    public static List<Row> Home(List<Tried> got, bool zone, bool region, TimeSpan here) {
        Func<string, string> of = n => { var t = got.FirstOrDefault(x => x.Name == n); return t == null || t.Refused || t.Got == "(no answer)" ? "" : t.Got; }; var all = new List<Row>(); const string shown = "The Claude app and Claude Code are told this, wherever you are.";
        if (zone) all.Add(new Row { Group = Home_, Level = 1, Chosen = true, Title = Hours, Value = "This PC's own: " + Utc(here), Short = "this PC's own, as you chose", Why = "It tells roughly where you are.", Fix = "To have Claude see Los Angeles, switch on \"Always show Los Angeles time\" on the first page." });
        else if (of("zone") == Shown.Zone) all.Add(Line(Home_, 2, Hours, "Los Angeles", shown + " This PC's own clock stays as it is. A command that Claude runs for you, for example in PowerShell, can still ask Windows for the time here."));
        else all.Add(Line(Home_, 0, Hours, "Claude would not see Los Angeles", "The time zone did not reach the programs behind the wall.", Gap, "not Los Angeles"));
        var tags = of("languages").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList(); string place = of("place"), forms = of("forms");
        if (region) { all.Add(new Row { Group = Home_, Level = 1, Chosen = true, Title = Land, Value = "This PC's own: " + string.Join(", ", new[] { place }.Concat(tags).Where(x => x != "")), Short = "this PC's own, as you chose", Why = "They tell where you are, or where you come from.", Fix = "To have Claude see the United States, switch on \"Always show the United States as region\" on the first page." }); return all; }
        var other = new List<string>(); if (place != Shown.Place) other.Add("the region"); if (forms == "" || Shown.Tag(forms) != forms || !forms.EndsWith("-" + Shown.Place)) other.Add("how dates and numbers are written"); if (tags.Any(t => Shown.Tag(t) != t)) other.Add("the languages");
        if (other.Count == 0) all.Add(Line(Home_, 2, Land, "United States" + (tags.Count == 0 ? "" : ", with your languages: " + string.Join(", ", tags)), shown + " Your languages and their order are the same as on this PC, and only their region is another one.", "", "United States")); else all.Add(Line(Home_, 0, Land, "Claude would see another one than the United States", "Not the United States: " + string.Join(", ", other) + ".", Gap, "not the United States: " + string.Join(", ", other)));
        return all;
    }
    static readonly string[] Secret = { "SSH keys", "Saved logins", "Browser history", "Terminal history" };
    static readonly Dictionary<string, string[]> Groups = new Dictionary<string, string[]> {
        { "SSH keys", new[] { "SSH" } }, { "Saved logins", new[] { "logins in files", "Chrome's logins", "Firefox" } }, { "Browser history", new[] { "Chrome's history", "Edge's history" } }, { "Terminal history", new[] { "terminal history" } }, { "Passwords that Windows keeps", new[] { "saved passwords" } }, { "Your VPN app's own files", new[] { "stays closed" } }, { "Your other programs", new[] { "getting into", "writing into", "a startup item" } } };
    static readonly Dictionary<string, string> About = new Dictionary<string, string> {
        { "SSH keys", "With them somebody could sign in to your servers." }, { "Saved logins", "Those of Git, GitHub, AWS, Docker, Kubernetes and your browsers." }, { "Browser history", "Every page you visited in Chrome and Edge." }, { "Terminal history", "The commands you typed, sometimes with passwords in them." }, { "Passwords that Windows keeps", "Those in Windows' Credential Manager. They belong to your account, and Claude runs in another." },
        { "Your VPN app's own files", "Your servers and their passwords are in there, and lists of connections, some with your real address." }, { "Your other programs", "Claude can neither look into running programs nor make something start with Windows." } };

    /// `tried`: the ways out; `packets`: what left this PC meanwhile, null if that could not be recorded; `own` as above
    public static List<Row> Leaving(List<Tried> tried, List<byte[]> packets, int set, List<KeyValuePair<string, string>> own) {
        var all = new List<Row>(); if (tried.Count < 30) { all.Add(Line(Out, 0, "Ways around the VPN", "Could not be tried", "Whether Claude can go around your VPN is not known.", Gap)); return all; } var gone = Mine(packets ?? new List<byte[]>(), set);
        foreach (var g in Exits) {
            var part = tried.Where(t => g.Value.Contains(Number(t))).ToList(); if (part.Count == 0) continue; var bad = new List<string>();
            foreach (var t in part) { int i = Number(t); string name = t.Name.Substring(t.Name.IndexOf(' ') + 1); if (Regex.IsMatch(t.Got, @"\bCONNECTED\b") || t.Got.Contains("IT RAN") && !Regex.IsMatch(t.Got, @"saw: network ([2-9]|\d\d)") || Told(t.Got, own.Where(o => o.Key != "name" && o.Key != "card")).Count > 0 || gone.Contains(i)) bad.Add(name); }
            if (bad.Count > 0) all.Add(Line(Out, 0, g.Key, "Something got out", "It got through by: " + string.Join(", ", bad) + ".", Gap, "got out: " + string.Join(", ", bad))); else all.Add(Line(Out, 2, g.Key, "Closed: " + part.Count + (part.Count == 1 ? " way was tried" : " ways were tried"), Exit[g.Key], "", "closed, " + part.Count + " tried"));
        }
        if (packets == null) all.Add(Line(Out, 1, "The recording of what left this PC", "Did not work this time", "Claude Guard records for a moment what leaves this PC, to be sure that nothing of its tries does. Without it, it only knows that every try was refused.", "Check again. Another program that records the network may be running (pktmon)."));
        return all;
    }
    static int Number(Tried t) { int n; return int.TryParse(t.Name.Split(' ')[0], out n) ? n : 0; }
    static readonly Dictionary<string, int[]> Exits = new Dictionary<string, int[]> {
        { "Direct connections", new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 19 } }, { "Name lookups", new[] { 10, 11, 12, 13 } }, { "Your router and devices at home", new[] { 14, 15, 16, 17, 18 } }, { "Programs that Claude starts", new[] { 20, 21, 22, 23, 35, 41 } }, { "Windows itself, asked by Claude", new[] { 24, 25, 26, 27, 28, 29, 39, 40 } }, { "Being started outside of the wall", new[] { 30, 31, 32, 33, 34, 36, 37, 38 } }, { "Voice and video calls", new[] { 42 } } };
    static readonly Dictionary<string, string> Exit = new Dictionary<string, string> {
        { "Direct connections", "IPv4 and IPv6, TCP and UDP, ping, and connections tied to one network card." }, { "Name lookups", "Looking up a website's name can tell your provider and your router where you go. Claude has your VPN do it." }, { "Your router and devices at home", "Asking them can give away your real address, and what else is in your home." }, { "Programs that Claude starts", "They are behind the same wall." },
        { "Windows itself, asked by Claude", "Downloads, network folders, printers and installers that Windows would do for any program, outside of the VPN." }, { "Being started outside of the wall", "Scheduled tasks, services, WMI, Explorer, Linux and virtual machines." }, { "Voice and video calls", "Calls look for the shortest way, and tell the other side your addresses." } };

    /// How to send every website through the VPN, in the words of your VPN app
    public static string Global(string app) {
        if (!app.StartsWith("v2rayN", StringComparison.OrdinalIgnoreCase)) return "In your VPN app, switch from \"Rule\" or \"Direct\" to \"Global\", then check again. You can switch back whenever Claude is closed.";
        return "In v2rayN, at the bottom of its window, set \"Routing\" (\u8DEF\u7531) to \"Global\" (\u5168\u5C40), then check again. To keep your rules for your other apps instead, give Claude a port of its own, once: 1. In Settings > Option Setting (\u53C2\u6570\u8BBE\u7F6E), turn on \"Enable second mixed port\" (\u5F00\u542F\u7B2C\u4E8C\u4E2A\u672C\u5730\u76D1\u542C\u7AEF\u53E3). 2. In Settings > Routing Setting (\u8DEF\u7531\u8BBE\u7F6E), open the set that is active and add a rule with only these two things in it: InboundTag \"socks2\", outbound \"proxy\". Move it to the top. Claude Guard then finds that port by itself.";
    }
    /// What Claude's servers get to know, as far as the app showed it in tests. `zone` and `culture`: what Claude is shown
    public static List<Row> Sent(Version windows, string zone, string culture) {
        return new List<Row> {
            Line(Sends, 2, "What you write, and files that Claude reads for you", "All of it", "That is how Claude works: it answers on Anthropic's servers. Whatever Claude opens, or a program that it starts shows it, goes there too.", "", "all of it"),
            Line(Sends, 2, "Where your files are, and your name in Git", "The path of the folder it works in, for example C:\\Users\\Alex\\Projects", "So Claude's servers get the name of your user folder with it. Claude Code also sends your name in Git, the branch and the latest commits of a project.", "", "paths, name in Git"),
            Line(Sends, 2, "Your VPN's address and country", "Not your real one", "Claude's servers can tell that it is a VPN's. Claude Guard does not hide that.", "", "the VPN's"),
            Line(Sends, 2, "Time zone, language and region", zone + (culture == "" ? "" : ", " + culture), "What the Claude app is shown (see \"" + Home_ + "\"). If a command that Claude runs for you prints the time or the date of this PC, that goes there as well.", "", "what Claude is shown"),
            Line(Sends, 2, "About this PC", "Windows " + windows.Build + ", its kind of processor, how much memory it has, and the version of the app", "The app sends the name of this PC as well. Claude Guard tells it that this PC is called \"PC\".", "", "Windows version, processor, memory"),
            Line(Sends, 2, "Your account, and a number for this installation", "So that Anthropic knows it is you", "Your account, a random number that the app made when it was set up, and cookies like those of a website. Signing in also asks two other companies whether you are a person: Cloudflare and hCaptcha.", "", "yes"),
            Line(Sends, 2, "How you use the app, and its errors", "What you click, and what went wrong", "Anthropic's app sends this by itself, as its privacy policy says.", "", "yes") };
    }
    /// The report to copy: no addresses, names, folders or serial numbers
    /// Whether the Claude app may see the screen
    public static Row Screen(bool open) {
        var r = new Row { Group = Seen, Level = open ? 1 : 2, Title = "Pictures of your screen", Value = open ? "Claude can take one" : "Closed to Claude", Short = open ? "can be taken" : "closed",
            Why = open ? "Claude needs this for screenshots, and Windows for its own dialogs in Claude, such as choosing a file or a folder. So Claude could see an address or a password while it is on your screen." : "Because of that, Windows' own dialogs in Claude, such as choosing a file or a folder, are black.",
            Fix = open ? "Keep such things off the screen while Claude is open. Or switch on \"Keep my screen from Claude\" on the first page." : "", Chosen = open }; return r;
    }
    // ---------- what the check comes to ----------
    /// The line for a protection of part A that is switched off
    /// Your own browser, in which links from Claude open. Null: it could not be found out
    public static Row Browser(bool? good) {
        const string links = "Links from Claude open there"; if (good == true) return new Row { Group = Vpn, Level = 2, Title = Own, Value = "Goes through your VPN", Short = "goes through your VPN", Why = links + ", with your sign-ins and bookmarks. Claude's own pages do too, such as signing in." };
        return new Row { Group = Vpn, Level = 1, Title = Own, Value = good == null ? "Could not be looked at" : "Goes around your VPN", Short = good == null ? "could not be looked at" : "goes around your VPN", Why = links + (good == null ? ". Whether it goes through your VPN is looked at again for each of Claude's own pages, such as signing in: if not, that page opens in a browser behind the wall." : ", and websites see your real address, as with everything you open there yourself. Claude's own pages, such as signing in, open in a browser behind the wall instead, so that Anthropic does not see it."), Fix = good == null ? "Check again." : "Switch on the system proxy in your VPN app. In v2rayN: its icon next to the clock > Set system proxy. Or switch on \"Open links behind the wall\" on the first page." };
    }
    const string Own = "Your own browser";
    public static Row Unpaused() { return new Row { Group = Vpn, Level = 1, Chosen = true, Title = Paused, Value = "Off, as you chose", Short = "off, as you chose", Why = "Claude goes on with whatever address your VPN app gives it, also one in another country. With your real address it is still stopped.", Fix = "To have Claude paused until you confirm a new address, switch on \"Pause Claude when my VPN's address changes\" on the first page." }; }
    public static string Lower(string s) { return s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) && !Regex.IsMatch(s, "^(Claude|Windows|Anthropic|Git|Node|Python|Edge|Chrome|Firefox)\\b") ? char.ToLower(s[0]) + s.Substring(1) : s; }
    /// Whether Claude can be opened now, in one line
    public static Verdict Says(State s) {
        if (!s.Checked) return new Verdict { Kind = "busy", Title = s.Busy ? "Checking" : "Not checked yet" }; var red = s.Rows.Where(r => r.Level == 0).ToList();
        if (red.Count > 0 && red.All(r => r.Do.StartsWith("confirm "))) return new Verdict { Kind = "ask", Title = "Is this your VPN?", Text = "Claude's servers see " + string.Join(" and ", red.Select(r => r.Value)) + ". Compare it with the address or country that your VPN app shows. Claude is only let out with addresses that you confirmed." };
        if (red.Count > 0) return new Verdict { Kind = "no", Title = "Not safe to open Claude", Text = (red.Count == 1 ? "One thing has to be fixed first: " : red.Count + " things have to be fixed first: ") + string.Join("; ", red.Take(3).Select(r => Lower(r.Title) + " (" + Lower(r.Do.StartsWith("confirm ") ? r.Short : r.Value) + ")")) + (red.Count > 3 ? "; and more" : "") + "." };
        var seen = s.Rows.FirstOrDefault(r => r.Group == Vpn && r.Title == Sees); string vpn = "Your real address stays hidden, and Claude's servers see your VPN" + (seen == null ? "" : ": " + seen.Value) + "."; var off = s.Switches.Where(x => x.Part == "A" && x.Open).ToList();
        if (off.Count > 0) return new Verdict { Kind = "less", Title = "Safe right now, with less protection", Text = vpn + " Switched off: " + string.Join(", ", off.Select(x => "\"" + x.Title + "\"")) + "." };
        return new Verdict { Kind = "safe", Title = "Safe to open Claude now", Text = vpn };
    }
    /// Whether Claude can open your own folders and your drives, as tried behind the wall. Not a risk if it cannot, but it is not what you want
    /// A drive that Windows lets every program read as a whole, with something on it that is to stay closed to Claude
    public static Row Bare(IEnumerable<string> drives, IEnumerable<string> closed) {
        var hit = drives.Where(d => closed.Any(f => !string.IsNullOrEmpty(f) && f.StartsWith(d, StringComparison.OrdinalIgnoreCase))).OrderBy(d => d).ToList(); if (hit.Count == 0) return null; string which = (hit.Count == 1 ? "Drive " : "Drives ") + string.Join(", ", hit);
        return new Row { Group = Files, Level = 1, Title = which + " can be read past " + (hit.Count == 1 ? "its" : "their") + " files", Value = "Windows lets every program read " + (hit.Count == 1 ? "this drive" : "these drives") + " as a whole",
            Why = "Something that is closed to Claude is kept there, such as your VPN app's folder. Windows applies the permissions of such a drive (a virtual disk, for example) to every file on it, so Claude Guard cannot close the drive itself without closing all its files. A program that reads the drive as a whole gets past the permissions of single files.",
            Fix = "Keep your VPN app, and what should stay closed to Claude, on an ordinary drive, such as the one Windows is on.", Short = "readable as a whole: " + string.Join(", ", hit) };
    }
    public static Row Places(List<Tried> files) {
        if (files.Count == 0) return null; var shut = files.Where(t => t.Refused || !t.Got.StartsWith("WORKS")).ToList(); var open = files.Except(shut).Select(t => t.Name).ToList();
        if (shut.Count == 0) return new Row { Group = Yours, Level = 2, Title = "Your folders and drives", Value = "Claude can open them: " + string.Join(", ", open), Why = "Claude can use your files as it can without Claude Guard. It was tried behind the wall whether each of them opens.", Short = "open: " + string.Join(", ", open) };
        string names = string.Join(", ", shut.Select(t => t.Name));
        return new Row { Group = Yours, Level = 1, Title = "Claude cannot open " + names, Value = "Windows refuses " + (shut.Count == 1 ? "it" : "them") + " to Claude's account", Why = "Claude runs in a Windows account of its own, which Claude Guard lets into your files. Here Windows still said no: the permissions there name only you, or the drive lets only those pass who sit at this PC.",
            Fix = "On the last page, press \"Give a folder to Claude\" and choose the folder that you want to work in. If Claude still cannot open it, copy the report and send it to whoever gave you Claude Guard: it has no addresses or names in it.", Short = "closed: " + string.Join(", ", shut.Select(t => t.Name + " (" + Regex.Replace(t.Got, @"^\(refused\)\s*", "") + ")")) + (open.Count > 0 ? "; open: " + string.Join(", ", open) : "") };
    }
    /// How each protection of the first page did in the check: a few words, and red, orange or green. `Group` is its part, A or B
    public static List<Row> Guards(State s) {
        var all = new List<Row>(); Func<string, Func<Row, bool>, List<Row>> of = (g, which) => s.Rows.Where(r => r.Group == g && which(r)).ToList(); Func<Row, int> tried = r => { var m = Regex.Match(r.Short, @"(\d+) (ways )?tried"); return m.Success ? int.Parse(m.Groups[1].Value) : 0; };
        foreach (var x in s.Switches) {
            var rows = x.Id == "vpn" ? of(Out, r => true) : x.Id == "address" ? of(Net, r => r.Title != Where) : x.Id == "location" ? of(Net, r => r.Title == Where) : x.Id == "keys" ? of(Files, r => Secret.Contains(r.Title)) : x.Id == "account" ? of(Files, r => r.Title == "Passwords that Windows keeps" || r.Title == "Your other programs") : x.Id == "vpnfiles" ? of(Files, r => r.Title == "Your VPN app's own files") : x.Id == "zone" ? of(Home_, r => r.Title == Hours) : x.Id == "region" ? of(Home_, r => r.Title == Land) : null;
            var line = new Row { Group = x.Part, Title = x.Title, Level = 2, Value = "On" }; var gap = rows == null ? new List<Row>() : rows.Where(r => r.Level == 0).ToList(); var vpn = x.Id == "vpn" ? s.Rows.FirstOrDefault(r => r.Group == Vpn && r.Level == 0) : null;
            if (x.Open) { line.Level = 1; line.Value = "Off, as you chose"; }
            else if (vpn != null) { bool ask = vpn.Do.StartsWith("confirm "); line.Level = ask ? 1 : 0; line.Value = ask ? "Waits for your answer: is this your VPN?" : vpn.Title + ": " + Lower(vpn.Value); }
            else if (gap.Count > 0) { line.Level = 0; line.Value = "Has a gap: " + string.Join(", ", gap.Select(r => Lower(r.Title))); }
            else if (rows != null && rows.Count == 0) { line.Level = s.Checked ? 1 : 2; line.Value = s.Checked ? "Could not be tried" : "On"; }
            else if (x.Id == "zone" || x.Id == "region") line.Value = x.Id == "zone" ? "On: Claude sees Los Angeles" : "On: Claude sees the United States";
            else if (rows != null) { int n = x.Id == "address" ? rows.Max(tried) : rows.Sum(tried); line.Value = n > 0 ? "On: " + n + " ways tried, all refused" : "On: closed"; }
            all.Add(line);
        }
        return all;
    }
    public static string Text(State s) {
        var lines = new List<string> { "Claude Guard " + Program.Version + " for Windows: " + (s.Running ? s.Pause != "" ? "Claude is open and paused" : "Claude is open" : Lower(Says(s).Title)) }; if (s.Switches.Count > 0 && s.Checked) { lines.Add(""); lines.Add("Protections"); lines.AddRange(Guards(s).Select(g => "  " + g.Group + ". " + g.Title + ": " + Lower(g.Value))); } for (int l = 0; l < 3; l++) { var part = s.Rows.Where(r => r.Level == l && !string.IsNullOrEmpty(r.Short)).ToList(); if (part.Count == 0) continue; lines.Add(""); lines.Add(Report.LevelName((Level)l)); lines.AddRange(part.Select(r => "  " + r.Title + ": " + r.Short)); } return string.Join("\r\n", lines);
    }
}
