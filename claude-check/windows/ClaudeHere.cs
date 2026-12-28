// Looks for the Claude app and Claude Code on this PC: are they Anthropic's own, what may they do, and where does their traffic go?
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

static class ClaudeHere {
    public static ClaudeFacts Look() {
        var c = new ClaudeFacts(); TheApp(c); Code(c); if (!c.App && !c.Code) return null;
        var running = Process.GetProcesses().Where(p => p.ProcessName.Equals("claude", StringComparison.OrdinalIgnoreCase)).ToList(); c.Running = running.Count > 0; c.Links = Pc.Try(() => Net.Links(new HashSet<int>(running.Select(p => p.Id))), new List<Link>());
        foreach (var b in new[] { new[] { "Chrome", @"Google\Chrome" }, new[] { "Edge", @"Microsoft\Edge" }, new[] { "Brave", @"BraveSoftware\Brave-Browser" }, new[] { "Chromium", "Chromium" }, new[] { "Arc", @"ArcBrowser\Arc" }, new[] { "Vivaldi", "Vivaldi" }, new[] { "Opera", @"Opera Software\Opera Stable" } })
            if (Pc.Keys(@"HKCU\Software\" + b[1] + @"\NativeMessagingHosts").Any(k => k.StartsWith("com.anthropic.", StringComparison.OrdinalIgnoreCase))) c.Browsers.Add(b[0]);
        return c;
    }

    // ---------- the app ----------
    const string packages = @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
    static void TheApp(ClaudeFacts c) {
        // as a package, the usual way; Claude_1.2.3.0_x64__pzs8sxrjxfjjc, or AnthropicPBC.Claude_... from Microsoft's Store
        foreach (string k in Pc.Keys(packages).Where(k => Regex.IsMatch(k, @"^(AnthropicPBC\.)?Claude_\d")).OrderByDescending(k => Number(k.Split('_')[1]))) {
            string root = Pc.Words(packages + @"\" + k, "PackageRootFolder"), exe = root == null ? null : Path.Combine(root, @"app\claude.exe"); if (exe == null || !File.Exists(exe)) continue; var part = k.Split('_');
            c.App = c.Store = true; c.Version = part[1]; c.Folder = part[0] + "_" + part.Last(); c.Exes.Add(exe); string about = Pc.Read(Path.Combine(root, "AppxManifest.xml")) ?? ""; c.Boxed = about.Contains("TrustLevel=\"appContainer\"") && !about.Contains("runFullTrust");
            if (Equals(Pc.Value(@"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\" + c.Folder + @"\ClaudeStartup", "State"), 2)) c.Autostart.Add("Claude"); break;
        }
        // or as an ordinary program in your own folder, the older way
        if (!c.App) foreach (string root in new[] { "AnthropicClaude", "Claude" }) {
            string exe = Pc.Folders(Path.Combine(Pc.Local, root), "app-*").OrderByDescending(d => Number(Path.GetFileName(d).Substring(4))).Select(d => Path.Combine(d, "claude.exe")).FirstOrDefault(File.Exists); if (exe == null) continue;
            c.App = true; c.Version = Path.GetFileName(Path.GetDirectoryName(exe)).Substring(4); c.Exes.Add(exe); break;
        }
        // or a program that only calls itself Claude
        if (!c.App) { string exe = Process.GetProcesses().Where(p => Regex.IsMatch(p.ProcessName, "^claude ?(desktop)?$", RegexOptions.IgnoreCase)).Select(p => Pc.Try(() => p.MainModule.FileName)).FirstOrDefault(p => p != null && !IsCode(p)); if (exe != null) { c.App = true; c.Version = Pc.Try(() => FileVersionInfo.GetVersionInfo(exe).FileVersion) ?? ""; c.Exes.Add(exe); } }
        if (c.App) { string by; c.Genuine = Whole(c.Exes[0], out by) && by == Anthropic; c.Signer = by; }
        foreach (string n in Pc.Names(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run").Where(n => n.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0 && n != "Claude Check")) c.Autostart.Add(n);
        if (Pc.Words(@"HKLM\SYSTEM\CurrentControlSet\Services\CoworkVMService", "ImagePath") != null) c.Services.Add("CoworkVMService");
        foreach (string hive in new[] { "HKLM", "HKCU" }) foreach (string app in new[] { "Claude", "ClaudeCode" }) foreach (string name in Pc.Names(hive + @"\SOFTWARE\Policies\" + app)) {
            c.Policies.Add(name); string to = Pc.Words(hive + @"\SOFTWARE\Policies\" + app, name); if (Regex.IsMatch(name, @"^(inferenceGatewayBaseUrl|egressProxyUrl|egressProxyPacUrl|otlpEndpoint|bootstrapUrl)$", RegexOptions.IgnoreCase) && !string.IsNullOrEmpty(to)) c.Elsewhere.Add(name + " = " + Host(to));
        }
        string programs = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); c.Policies.AddRange(Pc.Files(Path.Combine(programs, "ClaudeCode"), "managed-*.json").Concat(Pc.Files(Path.Combine(programs, @"ClaudeCode\managed-settings.d"), "*.json")).Select(Path.GetFileName)); c.Policies = c.Policies.Distinct().ToList();
        // its data has moved more than once, and several places can be there together
        string moved = Path.Combine(Pc.Local, "Claude-Data"); var data = new[] { c.Folder == null ? null : Path.Combine(moved, c.Folder.ToLowerInvariant()), moved, Path.Combine(Pc.Roaming, "Claude"), c.Folder == null ? null : Path.Combine(Pc.Local, "Packages", c.Folder, @"LocalCache\Roaming\Claude") }.Where(d => d != null && Directory.Exists(d)).ToList();
        foreach (string d in data) {
            var set = Pc.Json(Pc.Read(Path.Combine(d, "claude_desktop_config.json"))); Tools(c, Pc.Dig(set, "mcpServers"));
            foreach (string x in Pc.Folders(Path.Combine(d, "Claude Extensions"))) c.Tools.Add(Pc.Dig(Pc.Json(Pc.Read(Path.Combine(x, "manifest.json"))), "display_name") as string ?? Pc.Dig(Pc.Json(Pc.Read(Path.Combine(x, "manifest.json"))), "name") as string ?? Path.GetFileName(x));
            var p = Pc.Dig(set, "preferences"); Func<string, bool> on = n => Equals(Pc.Dig(p, n), true);
            if (on("bypassPermissionsModeEnabled")) c.Powers.Add("a mode that never asks"); if (on("allowAllBrowserActions")) c.Powers.Add("everything in the browser"); if (on("chicagoEnabled")) c.Powers.Add("your mouse, keyboard and screen"); if (on("remoteControlStayReachable")) c.Powers.Add("being controlled from your other devices"); if (Equals(Pc.Dig(p, "dispatchCodeTasksPermissionMode"), "bypassPermissions")) c.Powers.Add("tasks that never ask");
            foreach (object f in Pc.Dig(p, "localAgentModeTrustedFolders") as object[] ?? new object[0]) if (Wide(f as string)) c.Powers.Add("all of " + f);
        }
        c.Powers = c.Powers.Distinct().ToList(); c.Tools = c.Tools.Distinct().OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList(); c.ToolsWithKeys = c.ToolsWithKeys.Distinct().ToList();
    }
    static Version Number(string s) { Version v; return Version.TryParse(Regex.Match(s ?? "", @"^\d+(\.\d+){1,3}").Value, out v) ? v : new Version(0, 0); }
    static string Host(string url) { Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Host != "" ? u.Host : "set"; }      // an address may have a password in it
    /// A whole drive, or your whole user folder
    static bool Wide(string folder) { if (string.IsNullOrEmpty(folder)) return false; string f = folder.Replace('/', '\\').TrimEnd('\\'); return Regex.IsMatch(f, @"^[A-Za-z]:$") || f.Equals(Pc.Home.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || f.Equals(Path.GetDirectoryName(Pc.Home), StringComparison.OrdinalIgnoreCase); }
    static void Tools(ClaudeFacts c, object servers) {
        foreach (var s in Pc.Map(servers)) {
            c.Tools.Add(s.Key); var env = Pc.Map(Pc.Dig(s.Value, "env")).Concat(Pc.Map(Pc.Dig(s.Value, "headers")));
            if (env.Any(e => (Answers.IsKeyName(e.Key) || e.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase)) && ((e.Value as string) ?? "").Length > 5 && !((string)e.Value).Contains("${")) || (Pc.Dig(s.Value, "args") as object[] ?? new object[0]).Any(a => Answers.LooksSecret(a as string))) c.ToolsWithKeys.Add(s.Key);
        }
    }

    // ---------- Claude Code ----------
    static bool IsCode(string exe) { return Regex.IsMatch(exe, @"\\(\.local\\(bin|share)|node_modules|claude-code|WinGet)\\", RegexOptions.IgnoreCase); }
    static void Code(ClaudeFacts c) {
        string home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"); bool moved = !string.IsNullOrEmpty(home); if (!moved) home = Path.Combine(Pc.Home, ".claude"); string main = Pc.Read(moved ? Path.Combine(home, ".claude.json") : Path.Combine(Pc.Home, ".claude.json"), 64 << 20);
        var exes = new[] { Path.Combine(Pc.Home, @".local\bin\claude.exe"), Path.Combine(Pc.Roaming, @"npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe") }.Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Select(d => Pc.Try(() => Path.Combine(d.Trim(), "claude.exe")))).Where(p => p != null && File.Exists(p) && !p.Contains(@"\WindowsApps\")).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (exes.Count > 0) { string by; c.CodeGenuine = Whole(exes[0], out by) && by == Anthropic; c.CodeVersion = Regex.Match(Pc.Try(() => FileVersionInfo.GetVersionInfo(exes[0]).ProductVersion) ?? "", @"^\d+\.\d+\.\d+").Value; c.Exes.Add(exes[0]); }
        c.Code = exes.Count > 0 || main != null || File.Exists(Path.Combine(home, "settings.json")); if (!c.Code) return;
        var about = Pc.Json(main); Tools(c, Pc.Dig(about, "mcpServers")); foreach (var p in Pc.Map(Pc.Dig(about, "projects"))) { Tools(c, Pc.Dig(p.Value, "mcpServers")); if (Equals(Pc.Dig(p.Value, "hasTrustDialogAccepted"), true) && Wide(p.Key)) c.Trusted.Add(p.Key); }
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var t in new[] { EnvironmentVariableTarget.Machine, EnvironmentVariableTarget.User }) Pc.Try(() => { foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables(t)) env[(string)e.Key] = (string)e.Value; return 0; });
        foreach (string file in new[] { "settings.json", "settings.local.json" }) {
            var set = Pc.Json(Pc.Read(Path.Combine(home, file))); foreach (var e in Pc.Map(Pc.Dig(set, "env"))) env[e.Key] = Convert.ToString(e.Value);
            c.Mode = Pc.Dig(set, "permissions", "defaultMode") as string ?? c.Mode; c.SkipsWarning |= Equals(Pc.Dig(set, "skipDangerousModePermissionPrompt"), true); c.ProjectTools |= Equals(Pc.Dig(set, "enableAllProjectMcpServers"), true); object keep = Pc.Dig(set, "cleanupPeriodDays"); if (keep is int) c.KeepDays = (int)keep;
            c.Free.AddRange((Pc.Dig(set, "permissions", "allow") as object[] ?? new object[0]).OfType<string>().Where(IsFree)); foreach (object f in Pc.Dig(set, "permissions", "additionalDirectories") as object[] ?? new object[0]) if (Wide(f as string)) c.Trusted.Add((string)f);
            foreach (var h in Pc.Map(Pc.Dig(set, "hooks"))) foreach (object group in h.Value as object[] ?? new object[0]) foreach (object one in Pc.Dig(group, "hooks") as object[] ?? new object[0]) c.Hooks.Add(h.Key + ": " + (Pc.Dig(one, "command") as string ?? Pc.Dig(one, "url") as string ?? "?"));
            string helper = Pc.Dig(set, "apiKeyHelper") as string; if (helper != null) c.Hooks.Add("apiKeyHelper: " + helper);
        }
        c.Free = c.Free.Distinct().ToList(); c.Trusted = c.Trusted.Distinct().ToList(); Func<string, string> of = n => env.ContainsKey(n) && !string.IsNullOrWhiteSpace(env[n]) ? env[n] : null; c.Proxy = of("HTTPS_PROXY") ?? of("HTTP_PROXY");
        foreach (string n in new[] { "ANTHROPIC_BASE_URL", "ANTHROPIC_BEDROCK_BASE_URL", "ANTHROPIC_VERTEX_BASE_URL", "ANTHROPIC_FOUNDRY_BASE_URL" }) if (of(n) != null && !Regex.IsMatch(Host(of(n)), @"(^|\.)anthropic\.com$")) c.Elsewhere.Add(n + " = " + Host(of(n)));
        if (of("OTEL_EXPORTER_OTLP_ENDPOINT") != null && of("OTEL_LOG_USER_PROMPTS") == "1") c.Elsewhere.Add("OTEL_EXPORTER_OTLP_ENDPOINT = " + Host(of("OTEL_EXPORTER_OTLP_ENDPOINT"))); if (of("NODE_TLS_REJECT_UNAUTHORIZED") == "0") c.Unsafe.Add("NODE_TLS_REJECT_UNAUTHORIZED = 0");
        var chats = Pc.Try(() => new DirectoryInfo(Path.Combine(home, "projects")).EnumerateFiles("*.jsonl", SearchOption.AllDirectories).Take(100000).Select(f => f.CreationTime).ToList(), new List<DateTime>()); c.Chats = chats.Count; if (chats.Count > 0) c.OldestChat = chats.Min();
    }
    /// A rule that allows a whole kind of thing
    public static bool IsFree(string rule) { return Regex.IsMatch(rule.Trim(), @"^((Bash|PowerShell)(\((\*|:\*)\))?|(Read|Edit|Write)(\((\*|\*\*|/\*\*|//\*\*|~/\*\*)\))?|WebFetch(\((\*|domain:\*)\))?)$"); }

    // ---------- signatures ----------
    const string Anthropic = "Anthropic, PBC";
    /// Whether nobody has changed the program since it was signed, and whose signature that is
    public static bool Whole(string file, out string by, bool program = true) {
        by = !program ? "" : Pc.Try(() => { var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file)); var m = Regex.Match(c.Subject, "(?:^|, )O=(?:\"([^\"]+)\"|([^,]+))"); return m.Success ? m.Groups[1].Value + m.Groups[2].Value : c.GetNameInfo(X509NameType.SimpleName, false); }); if (by == null) return false;
        var f = new FileInfo_ { Size = Marshal.SizeOf(typeof(FileInfo_)), Path = file }; IntPtr p = Marshal.AllocHGlobal(f.Size); Marshal.StructureToPtr(f, p, false); var how = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        try { var d = new Trust { Size = Marshal.SizeOf(typeof(Trust)), Ui = 2, What = 1, File = p, Do = 1, Flags = 0x1000 }; int rc = WinVerifyTrust(new IntPtr(-1), ref how, ref d); d.Do = 2; WinVerifyTrust(new IntPtr(-1), ref how, ref d); return rc == 0; } finally { Marshal.DestroyStructure(p, typeof(FileInfo_)); Marshal.FreeHGlobal(p); }
    }
    [StructLayout(LayoutKind.Sequential)] struct FileInfo_ { public int Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr File, Known; }
    [StructLayout(LayoutKind.Sequential)] struct Trust { public int Size; public IntPtr Policy, Client; public int Ui, Revoked, What; public IntPtr File; public int Do; public IntPtr State, Url; public int Flags, Context; public IntPtr Settings; }
    [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr window, ref Guid how, ref Trust data);
}
