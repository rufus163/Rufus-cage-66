// What the two layers (Direct.cs, Sync.cs) treat differently from an ordinary file. The same rules as ../../macos/app/rules.h, plus what is
// special about Windows. Names are compared without regard to capitals.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

enum Rule {
    Plain,
    Litter,     // of no use to the other side: never copied, never mentioned
    Apart,      // made by tools and different on Linux and Windows: each side keeps its own
    Secret,     // stays with you unless you say otherwise
    Runs,       // your PC or your editor acts on it without asking: what Claude writes there waits for your yes
    Stays       // never goes across, whatever you say: showing it is enough to make Windows connect somewhere, or it names this PC
}

static class Rules {
    static HashSet<string> Set(string words) { return new HashSet<string>(words.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase); }
    static readonly HashSet<string>
        litter = Set(".DS_Store .localized .Spotlight-V100 .Trashes .fseventsd .TemporaryItems Thumbs.db ehthumbs.db desktop.ini autorun.inf $RECYCLE.BIN"),
        apart = Set("node_modules bower_components .venv venv virtualenv __pycache__ .pytest_cache .mypy_cache .ruff_cache .tox .nox .ipynb_checkpoints .next .nuxt .svelte-kit .turbo .parcel-cache " +
            ".cache .gradle .terraform DerivedData Pods .build .dart_tool .expo .angular .pnpm-store .eggs .vs"),
        sample = Set(".env.example .env.sample .env.template .env.dist .env.defaults .env.schema"),
        keys = Set(".netrc _netrc .npmrc .yarnrc.yml .pypirc .git-credentials .htpasswd .pgpass pgpass.conf .my.cnf .dockercfg .dockerconfigjson .vault-token .boto .s3cfg credentials credentials.json credentials.yml credentials.yaml " +
            "credentials.toml client_secret.json service-account.json serviceaccount.json secrets.json secrets.yml secrets.yaml secrets.toml secrets.env secret.json master.key local.settings.json kubeconfig terraform.tfvars auth.json"),
        keyDirs = Set(".ssh .aws .gnupg .kube .azure .gcloud .docker .password-store"),
        past = Set(".bash_history .zsh_history .python_history .node_repl_history .psql_history .mysql_history .sqlite_history .lesshst .viminfo ConsoleHost_history.txt"),
        git = Set(".git .hg .svn .gitconfig .jj"),
        runs = Set(".envrc .mcp.json"),
        devices = Set("CON PRN AUX NUL CONIN$ CONOUT$ COM0 COM1 COM2 COM3 COM4 COM5 COM6 COM7 COM8 COM9 LPT0 LPT1 LPT2 LPT3 LPT4 LPT5 LPT6 LPT7 LPT8 LPT9");
    static readonly string[]
        keyEnds = ".pem .key .p12 .pfx .jks .keystore .kdbx .kdb .ppk .p8 .mobileprovision .provisionprofile .keychain .keychain-db .tfstate .tfstate.backup .tfvars .ovpn .agekey .gpg .rdp .publishsettings".Split(' '),
        mail = ".pst .ost .nst .olm".Split(' '),
        idStarts = "id_rsa id_dsa id_ecdsa id_ed25519".Split(' '),
        runDirs = ".vscode/ .idea/ .husky/ .githooks/ .claude/hooks/ .claude/settings".Split(' '), runEnds = ".code-workspace .suo".Split(' '),
        // Explorer looks up the icon or the target of these as soon as it shows the folder, on another computer if they say so
        stays = ".lnk .url .scf .pif .library-ms .searchconnector-ms .search-ms .theme .themepack .deskthemepack .website .appref-ms".Split(' '),
        programs = (".exe .com .scr .msi .msp .msix .appx .appinstaller .bat .cmd .vbs .vbe .js .jse .wsf .wsh .hta .jar .reg .cpl .msc .application .chm .dll .ocx .xll .iso .img .vhd .vhdx " +
            ".docm .dotm .xlsm .xltm .xlam .pptm .potm .ppam .ppsm .settingcontent-ms .diagcab").Split(' ');

    static bool Starts(string s, string p) { return s.StartsWith(p, StringComparison.OrdinalIgnoreCase); }
    static bool Ends(string s, string e) { return s.Length > e.Length && s.EndsWith(e, StringComparison.OrdinalIgnoreCase); }

    /// Windows, or a person, should have a second look at these before they run.
    public static bool Program(string name) { return programs.Any(e => Ends(name, e)); }
    public static bool Leaks(string name) { return stays.Any(e => Ends(name, e)) || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.Equals("autorun.inf", StringComparison.OrdinalIgnoreCase); }

    public static Rule For(string rel, string name, bool dir) { string why; return For(rel, name, dir, out why); }
    public const string Tmp = ".cage-tmp-";      // what a file is called until it is whole
    public static Rule For(string rel, string n, bool dir, out string why) {
        why = null;
        if (litter.Contains(n) || n == "Icon\r" || Starts(n, "._") || Starts(n, "~$") || Starts(n, ".#") || Starts(n, Tmp)) return Rule.Litter;
        if (dir && apart.Contains(n)) return Rule.Apart;
        if (git.Contains(n)) { why = "Git’s own files hold your name, your address and the project’s whole past"; return Rule.Secret; }
        if (!dir && stays.Any(e => Ends(n, e))) { why = Ends(n, ".lnk") ? "shortcuts hold this PC’s name, and Windows connects to where they lead just by showing them" : "Windows connects to the address in it just by showing it"; return Rule.Stays; }
        if (sample.Contains(n)) return Rule.Plain;
        if (n.Equals(".env", StringComparison.OrdinalIgnoreCase) || Starts(n, ".env.") || Ends(n, ".env")) { why = "settings with passwords and keys"; return Rule.Secret; }
        if (dir ? keyDirs.Contains(n) : keys.Contains(n) || idStarts.Any(x => Starts(n, x))) { why = "usually holds passwords or keys"; return Rule.Secret; }
        if (!dir && keyEnds.Any(e => Ends(n, e))) { why = "a key, certificate or password file"; return Rule.Secret; }
        if (!dir && mail.Any(e => Ends(n, e))) { why = "Outlook’s mail, calendar and contacts"; return Rule.Secret; }
        if (past.Contains(n)) { why = "a history of commands you typed"; return Rule.Secret; }
        if (!dir && (runs.Contains(n) || runEnds.Any(e => Ends(n, e)) || runDirs.Any(d => Starts(rel, d) || rel.IndexOf("/" + d, StringComparison.OrdinalIgnoreCase) >= 0))) { why = "your PC or your editor could run this by itself"; return Rule.Runs; }
        return Rule.Plain;
    }
    static readonly string[] startDirs = "WindowsPowerShell PowerShell AutoHotkey".Split(' '), startFiles = ".Rprofile .Renviron AutoHotkey.ahk MATLAB/startup.m".Split(' '), beside = ".dll .ocx .cpl .manifest .exe.config .local .pth".Split(' ');
    /// The same, in the folders Windows gives you. REL starts there: Documents/PowerShell/profile.ps1
    public static bool Starts(string rel, bool dir, out string why) {
        why = null; int i = rel.IndexOf('/'); string top = i < 0 ? rel : rel.Substring(0, i), rest = i < 0 ? "" : rel.Substring(i + 1);
        if (rest == "" || dir) return false; if (top.Equals("Documents", StringComparison.OrdinalIgnoreCase)) {
            if (startDirs.Any(d => Starts(rest, d + "/")) || startFiles.Any(f => rest.Equals(f, StringComparison.OrdinalIgnoreCase)) || Starts(rest, "Visual Studio ") && rest.IndexOf("/Visualizers", StringComparison.OrdinalIgnoreCase) > 0) { why = "a program on your PC runs this by itself when it starts"; return true; }
        } else if ((top.Equals("Downloads", StringComparison.OrdinalIgnoreCase) || top.Equals("Desktop", StringComparison.OrdinalIgnoreCase)) && beside.Any(e => Ends(rest, e))) { why = "a program you start from the same folder could load this"; return true; }
        return false;
    }
    /// A change somewhere below a folder that is not looked at anyway.
    public static bool OnPath(string rel) { return rel.Split('\\', '/').Any(x => apart.Contains(x) || x.Equals(".git", StringComparison.OrdinalIgnoreCase)); }

    /// Linux allows names that Windows cannot open. WSL writes : ? * and so on as characters from U+F000 up.
    public static bool NameFits(string n) {
        if (n.EndsWith(".") || n.EndsWith(" ") || n.Any(c => c < 32 || "<>:\"/\\|?*".IndexOf(c) >= 0 || c >= 0xF001 && c <= 0xF07F)) return false;
        int dot = n.IndexOf('.'); return !devices.Contains((dot < 0 ? n : n.Substring(0, dot)).TrimEnd(' '));
    }

    // ---------- secrets inside a file ----------
    public const int Overlap = 4096;        // how far a match may reach
    class Mark { public byte[] Start; public int Least; public string Extra, What; }
    static readonly Mark[] marks; static readonly bool[] first = new bool[256];
    static Rules() {
        Func<string, int, string, string, Mark> m = (s, n, extra, what) => new Mark { Start = Encoding.ASCII.GetBytes(s), Least = n, Extra = extra, What = what };
        marks = new[] {
            m("AKIA", 16, "", "an Amazon key"), m("ASIA", 16, "", "an Amazon key"), m("ghp_", 36, "", "a GitHub key"), m("gho_", 36, "", "a GitHub key"), m("ghu_", 36, "", "a GitHub key"), m("ghs_", 36, "", "a GitHub key"), m("ghr_", 36, "", "a GitHub key"),
            m("github_pat_", 50, "_", "a GitHub key"), m("glpat-", 20, "_-", "a GitLab key"), m("xoxb-", 20, "-", "a Slack key"), m("xoxp-", 20, "-", "a Slack key"), m("xoxa-", 20, "-", "a Slack key"), m("xoxr-", 20, "-", "a Slack key"), m("xoxs-", 20, "-", "a Slack key"), m("xapp-", 20, "-", "a Slack key"),
            m("sk-ant-", 30, "_-", "an Anthropic key"), m("sk-proj-", 30, "_-", "an OpenAI key"), m("sk-svcacct-", 30, "_-", "an OpenAI key"), m("sk-", 40, "", "an API key"), m("sk_live_", 20, "", "a Stripe key"), m("rk_live_", 20, "", "a Stripe key"), m("whsec_", 24, "", "a Stripe key"),
            m("AIza", 35, "_-", "a Google key"), m("ya29.", 30, "_-.", "a Google key"), m("GOCSPX-", 20, "_-", "a Google key"), m("npm_", 36, "", "an npm key"), m("pypi-AgE", 40, "_-", "a PyPI key"), m("hf_", 30, "", "a Hugging Face key"), m("dop_v1_", 60, "", "a DigitalOcean key"),
            m("SG.", 50, "_-.", "a SendGrid key"), m("shpat_", 32, "", "a Shopify key"), m("AGE-SECRET-KEY-1", 50, "", "a private key"), m("hooks.slack.com/services/T", 30, "/", "a Slack address that takes messages") };
        foreach (var x in marks) first[x.Start[0]] = true;
        first['-'] = first[':'] = first['='] = true;
    }
    static bool Letter(int c) { return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z'; }
    static bool Digit(int c) { return c >= '0' && c <= '9'; }
    static bool Alnum(int c) { return Letter(c) || Digit(c); }
    static bool Space(int c) { return c == ' ' || c >= 9 && c <= 13; }
    static int Lower(int c) { return c >= 'A' && c <= 'Z' ? c + 32 : c; }
    static bool At(byte[] b, int i, int end, byte[] what) { if (end - i < what.Length) return false; for (int j = 0; j < what.Length; j++) if (b[i + j] != what[j]) return false; return true; }
    static bool Word(byte[] b, int i, int end, string lower) { if (i < 0 || end - i < lower.Length) return false; for (int j = 0; j < lower.Length; j++) if (Lower(b[i + j]) != lower[j]) return false; return true; }
    static bool Holds(byte[] b, int from, int end, string lower) { for (int i = from; i + lower.Length <= end; i++) if (Word(b, i, end, lower)) return true; return false; }
    static int RunOf(byte[] b, int i, int end, string extra) { int s = i; while (i < end && (Alnum(b[i]) || extra.IndexOf((char)b[i]) >= 0)) i++; return i - s; }
    static bool Mixed(byte[] b, int s, int n) {
        bool up = false, low = false, digit = false; var seen = new bool[256]; int kinds = 0;
        for (int i = s; i < s + n; i++) { int c = b[i]; up |= c >= 'A' && c <= 'Z'; low |= c >= 'a' && c <= 'z'; digit |= Digit(c); if (!seen[c]) { seen[c] = true; kinds++; } }
        return digit && (up || low) && kinds >= 10 && (up && low || n >= 32);
    }
    static readonly string[] dummies = "password passwd pass secret example changeme change_me postgres root admin user username test guest mysql redis mongo token xxxx your dummy placeholder redacted".Split(' ');
    static bool Dummy(byte[] b, int s, int n) {      // "your-password", "changeme", "xxxx", "$DB_PASS", "{{password}}"
        if (n < 6 || "$<{%*[".IndexOf((char)b[s]) >= 0) return true;
        foreach (string x in dummies) if (n >= x.Length && Word(b, s, s + n, x) && (n < x.Length + 5 || x == "your" || x == "xxxx" || x == "example")) return true;
        for (int i = s; i + 1 < s + n; i++) if (b[i] == '$' && b[i + 1] == '{') return true;
        return false;
    }
    static readonly byte[] begin = Encoding.ASCII.GetBytes("-----BEGIN "), priv = Encoding.ASCII.GetBytes("PRIVATE KEY-----"), pgp = Encoding.ASCII.GetBytes("-----BEGIN PGP PRIVATE KEY BLOCK");
    static readonly string[] named = "api_key apikey api-key secret token passwd password access_key accesskey private_key auth_key".Split(' ');
    const string InSecret = "+/_-=.~";

    /// What kind of secret is in there, or null. `certain`: only what is a key beyond doubt, not what looks like one.
    public static string Secret(byte[] b, int end, bool certain = false) {
        for (int s = 0; s < end; s++) {
            int c = b[s]; if (!first[c] || certain && (c == ':' || c == '=')) continue;
            int left = end - s;
            if (c == '-') {
                if (!At(b, s, end, begin)) continue;
                for (int e = s + 11, i = 0; i < 30 && e < end && b[e] != '\n'; i++, e++) if (At(b, e, end, priv)) return "a private key";
                if (left > 60 && At(b, s, end, pgp)) return "a private key";
                continue;
            }
            if (c == ':' || c == '=') {
                if (c == ':' && left > 12 && b[s + 1] == '/' && b[s + 2] == '/' && s > 0 && Letter(b[s - 1])) {      // scheme://name:password@host
                    int u = s + 3, x = u; while (x < end && x - u < 200 && !Space(b[x]) && ":/@\"'`<>".IndexOf((char)b[x]) < 0) x++;
                    if (x < end && b[x] == ':') { int w = x + 1, e = w; while (e < end && e - w < 200 && !Space(b[e]) && "/@\"'`".IndexOf((char)b[e]) < 0) e++; if (e < end && b[e] == '@' && !Dummy(b, w, e - w)) return "an address with a password in it"; }
                }
                int q = s - 1; while (q > 0 && " \t\"'".IndexOf((char)b[q]) >= 0) q--;      // api_key = "..."   "token": "..."
                int k = q; while (k > 0 && (Alnum(b[k - 1]) || b[k - 1] == '_' || b[k - 1] == '-')) k--;
                int kl = q + 1 - k; if (kl < 3 || kl > 60) continue;
                if (c == '=' && (Word(b, k, q + 1, "password") && kl == 8 || Word(b, k, q + 1, "pwd") && kl == 3)) {      // Server=...;User Id=...;Password=...;
                    int w = s + 1, e = w; while (e < end && e - w < 200 && ";\"'<\r\n".IndexOf((char)b[e]) < 0) e++;
                    int back = Math.Max(0, k - 300); if (e < end && !Dummy(b, w, e - w) && (Holds(b, back, k, "server=") || Holds(b, back, k, "data source=") || Holds(b, back, k, "host=") || Holds(b, back, k, "uid=") || Holds(b, back, k, "user id="))) return "an address with a password in it";
                }
                if (!named.Any(x => Holds(b, k, q + 1, x))) continue;
                int v = s + 1; while (v < end && v - s < 5 && (b[v] == ' ' || b[v] == '\t' || b[v] == '=' || b[v] == '>')) v++;
                if (v >= end || (b[v] != '"' && b[v] != '\'' && b[v] != '`')) continue;
                int quote = b[v++], l = RunOf(b, v, end, InSecret); if (l < 20 || l > 400 || v + l >= end || b[v + l] != quote) continue;
                if (Mixed(b, v, l) && !Dummy(b, v, l)) return "something that looks like a password or key";
                continue;
            }
            if (s > 0 && (Alnum(b[s - 1]) || b[s - 1] == '_')) continue;
            foreach (var x in marks) {
                int l = x.Start.Length; if (left <= l || !At(b, s, end, x.Start)) continue;
                int r = RunOf(b, s + l, end, x.Extra); if (r < x.Least || x.Least == 16 && (r != 16 || Word(b, s + 13, end, "example"))) continue;
                bool same = true; for (int j = 1; j < r && same; j++) same = b[s + l + j] == b[s + l] || "xX.*0".IndexOf((char)b[s + l + j]) >= 0;
                if (!same) return x.What;
            }
        }
        return null;
    }
    static readonly byte[] me = Encoding.UTF8.GetBytes((Environment.UserName ?? "").ToLowerInvariant());
    /// Your account's name, as part of a path like C:\Users\name\.
    public static bool Mentions(byte[] b, int end) {
        if (me.Length < 2) return false;
        for (int i = 5; i < end; i++) {
            if ((b[i] != '\\' && b[i] != '/') || !Word(b, i - 5, i, "users")) continue;
            int s = i; while (s < end && s < i + 4 && (b[s] == '\\' || b[s] == '/')) s++;
            if (end - s <= me.Length) continue;
            int j = 0; while (j < me.Length && Lower(b[s + j]) == me[j]) j++;
            if (j == me.Length && !Alnum(b[s + j])) return true;
        }
        return false;
    }
}
