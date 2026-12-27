// Small things everything else uses: messages, running programs, settings files, tar files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

/// Something to tell the user, not a bug.
class Problem : Exception { public Problem(string message) : base(message) { } }

static class Ui {
    public static bool Yes;
    static void In(ConsoleColor c, TextWriter w, string s) {
        if (w == Console.Error ? Console.IsErrorRedirected : Console.IsOutputRedirected) { w.WriteLine(s); return; }
        var was = Console.ForegroundColor; Console.ForegroundColor = c;
        try { w.WriteLine(s); } finally { Console.ForegroundColor = was; }
    }
    public static void Say(string s = "") { Console.WriteLine(s); }
    public static void Step(string s) { In(ConsoleColor.White, Console.Out, s); }
    public static void Warn(string s) { In(ConsoleColor.Yellow, Console.Error, s); }
    public static void Fail(string s) { In(ConsoleColor.Red, Console.Error, s); }
    public static bool Interactive { get { return !Console.IsInputRedirected; } }
    public static string Read(string prompt) { if (!Interactive) return ""; Console.Write(prompt); return (Console.ReadLine() ?? "").Trim(); }
    public static bool Ask(string question) {
        if (Yes) return true;
        string a = Read(question + " [y/N] ").ToLowerInvariant(); return a == "y" || a == "yes";
    }
}

class Output {
    public int Code; public string Text = "", Errors = "";
    public bool Ok { get { return Code == 0; } }
    public string Line { get { return Text.Trim(); } }
}

static class Run {
    /// The way Windows programs take their command line apart again.
    public static string Quote(IEnumerable<string> args) {
        return string.Join(" ", args.Select(a => {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return a;
            return "\"" + Regex.Replace(Regex.Replace(a, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1") + "\"";
        }));
    }
    public static ProcessStartInfo Info(string exe, params string[] args) {
        var i = new ProcessStartInfo(exe, Quote(args)) { UseShellExecute = false };
        i.EnvironmentVariables["WSL_UTF8"] = "1";
        return i;
    }
    /// In this console, with its input and output.
    public static int Here(ProcessStartInfo i) { using (var p = Process.Start(i)) { p.WaitForExit(); return p.ExitCode; } }

    /// Something that stays when this program ends. Windows' shell starts it, so that it does not hold on to our output:
    /// whoever reads that, such as the window, would otherwise wait for its end.
    public static Process Apart(string exe, bool hidden, params string[] args) {
        return Process.Start(new ProcessStartInfo(exe, Quote(args)) { UseShellExecute = true, WindowStyle = hidden ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal, WorkingDirectory = Path.GetDirectoryName(exe) });
    }

    /// In a console set to UTF-8, .NET puts an invisible mark in front of what it feeds to a program, which spoils files and the pipe.
    public static void NoMark() { if (Console.InputEncoding.GetPreamble().Length > 0) Console.InputEncoding = new UTF8Encoding(false); }

    /// Without a window; returns what it printed.
    public static Output Get(ProcessStartInfo i, Action<Stream> input = null, Action<Stream> output = null) {
        i.CreateNoWindow = true; i.RedirectStandardInput = i.RedirectStandardOutput = i.RedirectStandardError = true;
        i.StandardErrorEncoding = Encoding.UTF8; i.StandardOutputEncoding = Encoding.UTF8;
        var r = new Output(); NoMark();
        using (var p = Process.Start(i)) {
            var errors = new StringBuilder();
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (errors) errors.AppendLine(e.Data); };
            p.BeginErrorReadLine();
            System.Threading.Tasks.Task feeding = System.Threading.Tasks.Task.Run(() => {
                try { if (input != null) input(p.StandardInput.BaseStream); p.StandardInput.Close(); } catch (IOException) { }
            });
            if (output != null) output(p.StandardOutput.BaseStream); else r.Text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(); feeding.Wait();
            r.Code = p.ExitCode; lock (errors) r.Errors = errors.ToString();
        }
        return r;
    }
    public static string System32(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name); }
}

/// NAME=VALUE lines, as in the macOS version.
class Settings {
    readonly string file;
    public Settings(string file) { this.file = file; }
    public bool Exists { get { return File.Exists(file); } }
    string[] Lines() { return Exists ? File.ReadAllLines(file) : new string[0]; }
    public string this[string name] {
        get {
            string v = ""; foreach (string l in Lines()) if (l.StartsWith(name + "=", StringComparison.Ordinal)) v = l.Substring(name.Length + 1);
            return v;
        }
        set {
            var lines = Lines().ToList(); int i = lines.FindIndex(l => l.StartsWith(name + "=", StringComparison.Ordinal));
            if (i < 0) lines.Add(name + "=" + value); else lines[i] = name + "=" + value;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file + ".new", string.Join("\n", lines) + "\n", new UTF8Encoding(false));
            if (Exists) File.Replace(file + ".new", file, null); else File.Move(file + ".new", file);
        }
    }
    public IEnumerable<string> Show() { return Lines().Where(l => !Regex.IsMatch(l, "^(WINDOW_PASSWORD|NATIVE_KEY)=")); }
}

static class Files {
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    public static string Sum(string file) {
        using (var h = SHA256.Create()) using (var f = File.OpenRead(file)) return Hex(h.ComputeHash(f));
    }
    public static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    public static string Random(int bytes) { var b = new byte[bytes]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return Hex(b); }

    public static void CopyTree(string from, string to) {
        Directory.CreateDirectory(to);
        foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (string d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// Whether the folder X is Y or somewhere in it.
    public static bool Within(string x, string y) { return (x.TrimEnd('\\') + "\\").StartsWith(y.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

    // ---------- tar ----------
    public static void Entry(Stream tar, string name, byte[] data, int mode, char type = '0') {
        var h = new byte[512]; string prefix = "";
        if (Utf8.GetByteCount(name) > 100) { int cut = name.LastIndexOf('/', Math.Min(name.Length - 2, 154)); prefix = name.Substring(0, cut); name = name.Substring(cut + 1); }
        if (Utf8.GetByteCount(name) > 100) throw new Problem("The file name is too long: " + name);
        Action<int, string> put = (at, s) => { var b = Utf8.GetBytes(s); Buffer.BlockCopy(b, 0, h, at, b.Length); };
        Func<long, int, string> octal = (v, n) => Convert.ToString(v, 8).PadLeft(n, '0');
        put(0, name); put(100, octal(mode, 7)); put(108, octal(0, 7)); put(116, octal(0, 7)); put(124, octal(data.Length, 11)); put(136, octal(0, 11));
        put(148, "        "); h[156] = (byte)type; put(257, "ustar"); put(263, "00"); put(345, prefix);
        put(148, octal(h.Sum(b => (long)b), 6)); h[154] = 0;
        tar.Write(h, 0, 512); tar.Write(data, 0, data.Length);
        int rest = data.Length % 512; if (rest > 0) tar.Write(new byte[512 - rest], 0, 512 - rest);
    }
    public static void End(Stream tar) { tar.Write(new byte[1024], 0, 1024); }

    /// A folder as Linux needs it: scripts can be started, and have no carriage returns whatever happened on the way here.
    public static void Pack(Stream tar, string folder, string prefix = "") {
        foreach (string d in Directory.GetDirectories(folder).OrderBy(x => x, StringComparer.Ordinal)) {
            string name = prefix + Path.GetFileName(d) + "/"; Entry(tar, name, new byte[0], 493, '5'); Pack(tar, d, name);
        }
        foreach (string f in Directory.GetFiles(folder).OrderBy(x => x, StringComparer.Ordinal)) {
            byte[] b = File.ReadAllBytes(f);
            if (Array.IndexOf(b, (byte)0) < 0) b = b.Where((x, i) => !(x == 13 && i + 1 < b.Length && b[i + 1] == 10)).ToArray();
            Entry(tar, prefix + Path.GetFileName(f), b, b.Length > 1 && b[0] == '#' && b[1] == '!' ? 493 : 420);
        }
    }

    /// Copies a tar file without its end mark, so that more can be added.
    public static void CopyOpenEnded(Stream from, Stream to) {
        var h = new byte[512];
        while (Fill(from, h, 512) && h.Any(b => b != 0)) {
            to.Write(h, 0, 512);
            long size = Convert.ToInt64(Encoding.ASCII.GetString(h, 124, 11).Trim('\0', ' '), 8), left = (size + 511) / 512 * 512;
            var b2 = new byte[65536];
            while (left > 0) { int n = (int)Math.Min(left, b2.Length); if (!Fill(from, b2, n)) throw new Problem("The Linux system file is incomplete."); to.Write(b2, 0, n); left -= n; }
        }
    }
    static bool Fill(Stream s, byte[] b, int count) {
        int have = 0; while (have < count) { int n = s.Read(b, have, count - have); if (n == 0) return false; have += n; } return true;
    }
}
