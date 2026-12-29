// The Claude app itself: Anthropic's own package, fetched from Anthropic through your VPN, checked and unpacked next to Claude Guard, or on another drive (see Store.cs).
// The one that you may have installed yourself is not touched. Runs in the service.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

static class Claude {
    internal static string Kind { get { return Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") == "ARM64" || Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") == "ARM64" || System.Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER", EnvironmentVariableTarget.Machine) != null && Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER", EnvironmentVariableTarget.Machine).StartsWith("ARM") ? "arm64" : "x64"; } }
    static string Place { get { return Path.Combine(Store.Programs, "Claude"); } }
    static Version Number(string s) { Version v; return Version.TryParse(s ?? "", out v) ? v : new Version(0, 0); }
    /// The newest one here, or null
    public static string Version_ { get { try { return Directory.GetDirectories(Place).Select(Path.GetFileName).Where(d => Number(d) > new Version(0, 0) && File.Exists(Path.Combine(Place, d, @"app\claude.exe"))).OrderByDescending(Number).FirstOrDefault(); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } } }
    public static string Exe { get { string v = Version_; return v == null ? null : Path.Combine(Place, v, @"app\claude.exe"); } }

    internal static HttpWebRequest Ask(string url, int port) { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(url); r.Proxy = new WebProxy("127.0.0.1", port); r.UserAgent = "Mozilla/5.0"; r.Timeout = 30000; r.ReadWriteTimeout = 60000; return r; }
    /// The newest version at Anthropic, and where it is
    public static string Latest(int port, out string from) {
        var r = Ask("https://claude.ai/api/desktop/win32/" + Kind + "/msix/latest/redirect", port); r.AllowAutoRedirect = false; using (var a = (HttpWebResponse)r.GetResponse()) from = a.Headers["Location"];
        Uri u; if (from == null || !Uri.TryCreate(from, UriKind.Absolute, out u) || u.Scheme != "https" || !Regex.IsMatch(u.Host, @"(^|\.)(claude\.ai|claude\.com|anthropic\.com)$")) throw new InvalidDataException("Anthropic's website named no place to fetch Claude from."); var m = Regex.Match(u.AbsolutePath, @"/(\d+(?:\.\d+){1,3})/"); return m.Success ? m.Groups[1].Value : null;
    }
    /// A long download can break off, above all through a VPN: it is carried on from there, up to five times. `wait`: in ms, longer each time
    internal static void Load(string from, int port, string file, Action<int> far, int wait) {
        long all = -1, have = 0; var b = new byte[1 << 17];
        using (var f = File.Create(file)) for (int i = 1; ; i++) try {
            var r = Ask(from, port); r.AllowAutoRedirect = false; if (have > 0) r.AddRange(have);
            using (var a = (HttpWebResponse)r.GetResponse()) using (var s = a.GetResponseStream()) {
                if (have > 0 && a.StatusCode != HttpStatusCode.PartialContent) { f.SetLength(0); have = 0; }
                all = a.ContentLength > 0 ? have + a.ContentLength : -1; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, n); have += n; if (all > 0) far((int)(have * 100 / all)); }
            }
            if (all > 0 && have != all) throw new IOException("The download ended too early."); return;
        } catch (Exception e) { if (i > 5 || !(e is WebException || e is IOException)) throw; System.Threading.Thread.Sleep(wait * i); }
    }
    /// Fetches, checks and unpacks it. `far`: how far it is, in percent
    public static string Fetch(int port, Action<string, int> far) {
        string from, version = Latest(port, out from); if (version != null && version == Version_) return version; Directory.CreateDirectory(Place); string file = Path.Combine(Place, "new.msix"), to = Path.Combine(Place, "new");
        try {
            Load(from, port, file, n => far("Downloading Claude from Anthropic", n), 2000);
            far("Checking that it is Anthropic's own", 0); string by = Signer(file); if (by != Anthropic) throw new InvalidDataException("The download is not signed by Anthropic, so it was thrown away."); if (Directory.Exists(to)) Directory.Delete(to, true);
            using (var z = ZipFile.OpenRead(file)) {
                // names of files are written as in web addresses there
                int i = 0; string inside = Path.GetFullPath(to) + "\\"; foreach (var e in z.Entries) { far("Unpacking Claude", ++i * 100 / z.Entries.Count); string at = Path.GetFullPath(Path.Combine(to, Uri.UnescapeDataString(e.FullName).Replace('/', '\\'))); if (!at.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download has a file for somewhere else in it."); if (e.FullName.EndsWith("/")) continue; Directory.CreateDirectory(Path.GetDirectoryName(at)); e.ExtractToFile(at, true); }
            }
            if (version == null) version = Regex.Match(File.ReadAllText(Path.Combine(to, "AppxManifest.xml")), @"<Identity[^>]* Version=""([\d.]+)""").Groups[1].Value; if (!File.Exists(Path.Combine(to, @"app\claude.exe"))) throw new InvalidDataException("There is no Claude in the download."); string whole = Path.Combine(Place, version); if (Directory.Exists(whole)) Directory.Delete(whole, true); Directory.Move(to, whole);
            return version;
        } finally { try { File.Delete(file); if (Directory.Exists(to)) Directory.Delete(to, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
    /// Older ones, once Claude no longer runs from them
    public static void Tidy() { string v = Version_; if (v == null) return; foreach (string d in Directory.GetDirectories(Place)) if (Path.GetFileName(d) != v) try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    public const string Anthropic = "Anthropic, PBC";
    /// Who signed a package, if nobody has changed it since. Null: not whole, or not signed
    static string Signer(string file) {
        string by; if (!ClaudeHere.Whole(file, out by, false)) return null;
        using (var z = ZipFile.OpenRead(file)) using (var s = z.GetEntry("AppxSignature.p7x").Open()) using (var m = new MemoryStream()) { s.CopyTo(m); var all = m.ToArray(); if (all.Length < 5 || BitConverter.ToInt32(all, 0) != 0x58434B50) return null; var c = new SignedCms(); c.Decode(all.Skip(4).ToArray()); return Organization(c.SignerInfos[0].Certificate); }
    }
    static string Organization(X509Certificate2 c) { var m = Regex.Match(c.Subject, "(?:^|, )O=(?:\"([^\"]+)\"|([^,]+))"); return m.Success ? m.Groups[1].Value + m.Groups[2].Value : null; }
    /// Whether the unpacked program is still Anthropic's own
    public static bool Genuine { get { string by, exe = Exe; return exe != null && ClaudeHere.Whole(exe, out by) && by == Anthropic; } }
}

/// Claude Code, for the terminal: Anthropic's own program, fetched from Anthropic through your VPN the first time that you open the terminal
static class Code {
    const string From = "https://downloads.claude.ai/claude-code-releases/"; public static string Folder { get { return Path.Combine(Store.Programs, "Claude Code"); } } public static string Exe { get { return Path.Combine(Folder, "claude.exe"); } } static string Number { get { return Path.Combine(Folder, "version.txt"); } }
    public static string Version_ { get { try { return File.Exists(Exe) ? File.ReadAllText(Number).Trim() : null; } catch (IOException) { return null; } } }
    static string Text(string url, int port) { var r = Claude.Ask(url, port); r.AllowAutoRedirect = false; using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream())) return s.ReadToEnd(); }
    /// What the list of a version says about the program for this kind of PC: what it must be like, letter for letter
    public static string Sum(string manifest, string kind) { var m = Regex.Match(manifest, "\"win32-" + kind + "\"\\s*:\\s*\\{[^{}]*?\"checksum\"\\s*:\\s*\"([0-9a-f]{64})\""); return m.Success ? m.Groups[1].Value : null; }
    /// Fetches it if it is not here, or not the newest. `far`: how far it is, in percent
    public static void Fetch(int port, Action<string, int> far) {
        string have = Version_, version; try { version = Text(From + "latest", port).Trim(); } catch (WebException) { if (have != null) return; throw; } if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+$")) { if (have != null) return; throw new InvalidDataException("Anthropic's website named no version of Claude Code."); } if (version == have) return;
        string sum = Sum(Text(From + version + "/manifest.json", port), Claude.Kind); if (sum == null) throw new InvalidDataException("There is no Claude Code for this kind of PC."); Directory.CreateDirectory(Folder); string made = Path.Combine(Folder, "new.exe"); try {
            var r = Claude.Ask(From + version + "/win32-" + Claude.Kind + "/claude.exe", port); r.AllowAutoRedirect = false; using (var h = System.Security.Cryptography.SHA256.Create()) {
                using (var a = (HttpWebResponse)r.GetResponse()) using (var s = a.GetResponseStream()) using (var f = File.Create(made)) { long all = a.ContentLength, had = 0; var b = new byte[1 << 17]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, n); h.TransformBlock(b, 0, n, null, 0); had += n; if (all > 0) far("Downloading Claude Code from Anthropic", (int)(had * 100 / all)); } h.TransformFinalBlock(b, 0, 0); }
                if (BitConverter.ToString(h.Hash).Replace("-", "").ToLowerInvariant() != sum) throw new InvalidDataException("The download of Claude Code is not what Anthropic published, so it was thrown away."); }
            far("Checking that it is Anthropic's own", 100); string by; if (!ClaudeHere.Whole(made, out by) || by != Claude.Anthropic) throw new InvalidDataException("The download of Claude Code is not signed by Anthropic, so it was thrown away.");
            // one that still runs can be put aside, but not replaced
            foreach (string o in Directory.GetFiles(Folder, "old-*.exe")) try { File.Delete(o); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (File.Exists(Exe)) File.Move(Exe, Path.Combine(Folder, "old-" + DateTime.UtcNow.Ticks + ".exe")); File.Move(made, Exe); File.WriteAllText(Number, version); foreach (string o in Directory.GetFiles(Folder, "old-*.exe")) try { File.Delete(o); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        } finally { try { File.Delete(made); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
