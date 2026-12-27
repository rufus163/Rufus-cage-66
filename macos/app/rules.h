// What cage-sync treats differently from an ordinary file. Names are compared without regard to capitals.
#include <ctype.h>
#include <stdbool.h>
#include <string.h>
#include <strings.h>

enum { PLAIN, LITTER, APART, SECRET, RUNS };
// LITTER  of no use to the other side: never copied, never mentioned
// APART   made by tools and different on Linux and macOS: each side keeps its own
// SECRET  stays with you unless you say otherwise
// RUNS    your Mac or your editor acts on it without asking: what Claude writes there waits for your yes

static bool ends(const char *s, const char *e) { size_t a = strlen(s), b = strlen(e); return a > b && !strcasecmp(s + a - b, e); }
static bool starts(const char *s, const char *p) { return !strncasecmp(s, p, strlen(p)); }
static bool one_of(const char *s, const char *const *l) { for (; *l; l++) if (!strcasecmp(s, *l)) return true; return false; }

static int rule_why(const char *rel, const char *n, bool dir, const char **why) {
  static const char *const litter[] = { ".DS_Store", ".localized", "Icon\r", ".Spotlight-V100", ".Trashes", ".fseventsd", ".TemporaryItems", ".DocumentRevisions-V100", "Thumbs.db", 0 };
  static const char *const apart[] = { "node_modules", "bower_components", ".venv", "venv", "virtualenv", "__pycache__", ".pytest_cache", ".mypy_cache", ".ruff_cache", ".tox", ".nox", ".ipynb_checkpoints", ".next", ".nuxt", ".svelte-kit", ".turbo", ".parcel-cache",
    ".cache", ".gradle", ".terraform", "DerivedData", "Pods", ".build", ".dart_tool", ".expo", ".angular", ".pnpm-store", ".eggs", 0 };
  static const char *const sample[] = { ".env.example", ".env.sample", ".env.template", ".env.dist", ".env.defaults", ".env.schema", 0 };
  static const char *const keys[] = { ".netrc", "_netrc", ".npmrc", ".yarnrc.yml", ".pypirc", ".git-credentials", ".htpasswd", ".pgpass", ".my.cnf", ".dockercfg", ".dockerconfigjson", ".vault-token", ".boto", ".s3cfg", "credentials", "credentials.json", "credentials.yml", "credentials.yaml",
    "credentials.toml", "client_secret.json", "service-account.json", "serviceaccount.json", "secrets.json", "secrets.yml", "secrets.yaml", "secrets.toml", "secrets.env", "secret.json", "master.key", "local.settings.json", "kubeconfig", "terraform.tfvars", "auth.json", 0 };
  static const char *const key_dirs[] = { ".ssh", ".aws", ".gnupg", ".kube", ".azure", ".gcloud", ".docker", ".password-store", 0 };
  static const char *const key_ends[] = { ".pem", ".key", ".p12", ".pfx", ".jks", ".keystore", ".kdbx", ".kdb", ".ppk", ".p8", ".mobileprovision", ".provisionprofile", ".keychain", ".keychain-db", ".tfstate", ".tfstate.backup", ".tfvars", ".ovpn", ".agekey", ".gpg", 0 };
  static const char *const past[] = { ".bash_history", ".zsh_history", ".python_history", ".node_repl_history", ".psql_history", ".mysql_history", ".sqlite_history", ".lesshst", ".viminfo", 0 };
  static const char *const git[] = { ".git", ".hg", ".svn", ".gitconfig", ".jj", 0 };
  static const char *const runs[] = { ".envrc", ".mcp.json", 0 };
  static const char *const run_dirs[] = { ".vscode/", ".idea/", ".husky/", ".githooks/", ".claude/hooks/", ".claude/settings", 0 };
  const char *x; if (!why) why = &x;
  if (one_of(n, litter) || starts(n, "._") || starts(n, "~$") || starts(n, ".#") || starts(n, ".cage-tmp-")) return LITTER;
  if (dir && one_of(n, apart)) return APART;
  if (one_of(n, git)) { *why = "Git\xe2\x80\x99s own files hold your name, your address and the project\xe2\x80\x99s whole past"; return SECRET; }
  if (one_of(n, sample)) return PLAIN;
  if (!strcasecmp(n, ".env") || starts(n, ".env.") || ends(n, ".env")) { *why = "settings with passwords and keys"; return SECRET; }
  if ((dir && one_of(n, key_dirs)) || (!dir && one_of(n, keys)) || starts(n, "id_rsa") || starts(n, "id_dsa") || starts(n, "id_ecdsa") || starts(n, "id_ed25519")) { *why = "usually holds passwords or keys"; return SECRET; }
  if (!dir) for (const char *const *e = key_ends; *e; e++) if (ends(n, *e)) { *why = "a key, certificate or password file"; return SECRET; }
  if (one_of(n, past)) { *why = "a history of commands you typed"; return SECRET; }
  if (!dir) {
    *why = "your Mac or your editor could run this by itself"; if (one_of(n, runs) || ends(n, ".code-workspace")) return RUNS;
    for (const char *const *d = run_dirs; *d; d++) for (const char *c = rel; c; c = strchr(c, '/') ? strchr(c, '/') + 1 : 0) if (starts(c, *d)) return RUNS;
  }
  *why = 0; return PLAIN;
}
static int rule_for(const char *rel, const char *n, bool dir) { return rule_why(rel, n, dir, 0); }
__attribute__((unused)) static bool rule_on_path(const char *path) {      // a change somewhere below a folder that is not looked at anyway
  char part[256]; for (const char *c = path; *c; ) { while (*c == '/') c++; size_t n = strcspn(c, "/"); if (n && n < sizeof part) { memcpy(part, c, n); part[n] = 0; int r = rule_for(part, part, true); if (r == APART || (r == SECRET && !strcasecmp(part, ".git"))) return true; } c += n; }
  return false;
}
__attribute__((unused)) static bool program(const char *n, const unsigned char m[4]) {      // macOS should have a look at these before they run
  static const char *const e[] = { ".command", ".tool", ".terminal", ".pkg", ".mpkg", ".dmg", ".scpt", ".applescript", ".workflow", ".mobileconfig", ".jar", ".webloc", ".inetloc", ".fileloc", 0 };
  unsigned v = (unsigned)m[0] << 24 | m[1] << 16 | m[2] << 8 | m[3]; if (v == 0xcffaedfe || v == 0xcefaedfe || v == 0xcafebabe || v == 0xbebafeca) return true;
  for (const char *const *x = e; *x; x++) if (ends(n, *x)) return true;
  return false;
}

// ---------- secrets inside a file ----------
#define OVERLAP 4096        // how far a match may reach
static bool word(int c) { return isalnum(c) || c == '_' || c == '-'; }
static size_t run_of(const char *s, const char *end, const char *extra) { const char *p = s; while (p < end && (isalnum((unsigned char)*p) || (*p && strchr(extra, *p)))) p++; return p - s; }
static bool mixed(const char *s, size_t n) { int up = 0, low = 0, digit = 0; char seen[256] = { 0 }; int kinds = 0; for (size_t i = 0; i < n; i++) { unsigned char c = s[i]; up |= isupper(c) != 0; low |= islower(c) != 0; digit |= isdigit(c) != 0; if (!seen[c]) { seen[c] = 1; kinds++; } } return digit && (up || low) && kinds >= 10 && (up + low + digit == 3 || n >= 32); }
static bool dummy(const char *s, size_t n) {      // "your-password", "changeme", "xxxx", "$DB_PASS", "{{password}}"
  static const char *const d[] = { "password", "passwd", "pass", "secret", "example", "changeme", "change_me", "postgres", "root", "admin", "user", "username", "test", "guest", "mysql", "redis", "mongo", "token", "xxxx", "your", "dummy", "placeholder", "redacted", 0 };
  if (n < 6 || strchr("$<{%*[", *s)) return true;
  for (const char *const *x = d; *x; x++) { size_t l = strlen(*x); if (n >= l && !strncasecmp(s, *x, l) && (n == l || n < l + 5 || !strcmp(*x, "your") || !strcmp(*x, "xxxx") || !strcmp(*x, "example"))) return true; }
  for (size_t i = 0; i + 1 < n; i++) if (s[i] == '$' && s[i + 1] == '{') return true;
  return false;
}
__attribute__((unused)) static bool certain;        // only what is a key beyond doubt, not what looks like one
static const char *secret_in(const char *b, size_t n) {
  static const struct { const char *p; unsigned least; const char *extra, *what; } t[] = {
    { "AKIA", 16, "", "an Amazon key" }, { "ASIA", 16, "", "an Amazon key" }, { "ghp_", 36, "", "a GitHub key" }, { "gho_", 36, "", "a GitHub key" }, { "ghu_", 36, "", "a GitHub key" }, { "ghs_", 36, "", "a GitHub key" }, { "ghr_", 36, "", "a GitHub key" },
    { "github_pat_", 50, "_", "a GitHub key" }, { "glpat-", 20, "_-", "a GitLab key" }, { "xoxb-", 20, "-", "a Slack key" }, { "xoxp-", 20, "-", "a Slack key" }, { "xoxa-", 20, "-", "a Slack key" }, { "xoxr-", 20, "-", "a Slack key" }, { "xoxs-", 20, "-", "a Slack key" }, { "xapp-", 20, "-", "a Slack key" },
    { "sk-ant-", 30, "_-", "an Anthropic key" }, { "sk-proj-", 30, "_-", "an OpenAI key" }, { "sk-svcacct-", 30, "_-", "an OpenAI key" }, { "sk-", 40, "", "an API key" }, { "sk_live_", 20, "", "a Stripe key" }, { "rk_live_", 20, "", "a Stripe key" }, { "whsec_", 24, "", "a Stripe key" },
    { "AIza", 35, "_-", "a Google key" }, { "ya29.", 30, "_-.", "a Google key" }, { "GOCSPX-", 20, "_-", "a Google key" }, { "npm_", 36, "", "an npm key" }, { "pypi-AgE", 40, "_-", "a PyPI key" }, { "hf_", 30, "", "a Hugging Face key" }, { "dop_v1_", 60, "", "a DigitalOcean key" },
    { "SG.", 50, "_-.", "a SendGrid key" }, { "shpat_", 32, "", "a Shopify key" }, { "AGE-SECRET-KEY-1", 50, "", "a private key" }, { "hooks.slack.com/services/T", 30, "/", "a Slack address that takes messages" }, { 0 } };
  static bool first[256], ready; if (!ready) { for (int i = 0; t[i].p; i++) first[(unsigned char)*t[i].p] = true; first['-'] = first[':'] = first['='] = true; ready = true; }
  const char *end = b + n;
  for (const char *s = b; s < end; s++) {
    if (!first[(unsigned char)*s]) continue;
    size_t left = end - s;
    if (*s == '-') { if (left >= 27 && !memcmp(s, "-----BEGIN ", 11)) { const char *e = s + 11; for (int i = 0; i < 30 && e < end && *e != '\n'; i++, e++) if (left - (e - s) >= 16 && !memcmp(e, "PRIVATE KEY-----", 16) ) return "a private key"; if (left > 60 && !memcmp(s, "-----BEGIN PGP PRIVATE KEY BLOCK", 32)) return "a private key"; } continue; }
    if (*s == ':' || *s == '=') {
      if (certain) continue;
      if (*s == ':' && left > 12 && s[1] == '/' && s[2] == '/' && s > b && isalpha((unsigned char)s[-1])) {      // scheme://name:password@host
        const char *u = s + 3, *c = u; while (c < end && c - u < 200 && !isspace((unsigned char)*c) && !strchr(":/@\"'`<>", *c)) c++;
        if (c < end && *c == ':') { const char *w = c + 1, *e = w; while (e < end && e - w < 200 && !isspace((unsigned char)*e) && !strchr("/@\"'`", *e)) e++; if (e < end && *e == '@' && !dummy(w, e - w)) return "an address with a password in it"; }
      }
      const char *q = s - 1; while (q > b && strchr(" \t\"'", *q)) q--;      // api_key = "..."   "token": "..."
      const char *k = q; while (k > b && word((unsigned char)k[-1])) k--;
      size_t kl = q + 1 - k; if (kl < 3 || kl > 60) continue;
      static const char *const names[] = { "api_key", "apikey", "api-key", "secret", "token", "passwd", "password", "access_key", "accesskey", "private_key", "auth_key", 0 }; bool named = false;
      for (const char *const *x = names; *x && !named; x++) { size_t l = strlen(*x); for (size_t i = 0; i + l <= kl && !named; i++) named = !strncasecmp(k + i, *x, l); } if (!named) continue;
      const char *v = s + 1; while (v < end && v - s < 5 && (*v == ' ' || *v == '\t' || *v == '=' || *v == '>')) v++; if (v >= end) continue;
      char quote = *v == '"' || *v == '\'' || *v == '`' ? *v++ : 0; size_t l = run_of(v, end, "+/_-=.~"); if (!quote || l < 20 || l > 400 || v + l >= end || v[l] != quote) continue;
      if (mixed(v, l) && !dummy(v, l) && !memchr(v, ' ', l)) return "something that looks like a password or key";
      continue;
    }
    if (s > b && (isalnum((unsigned char)s[-1]) || s[-1] == '_')) continue;
    for (int i = 0; t[i].p; i++) { size_t l = strlen(t[i].p); if (left <= l || memcmp(s, t[i].p, l)) continue; size_t r = run_of(s + l, end, t[i].extra); if (r >= t[i].least && (t[i].least != 16 || (r == 16 && memcmp(s + 13, "EXAMPLE", 7)))) { bool same_ = true; for (size_t j = 1; j < r && same_; j++) same_ = s[l + j] == s[l] || strchr("xX.*0", s[l + j]); if (!same_) return t[i].what; } }
  }
  return 0;
}
