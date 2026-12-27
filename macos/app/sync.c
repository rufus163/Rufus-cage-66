// cage-sync: the layer between a folder of yours and the cage. Runs on the Mac, never in the cage.
//
// Claude does not get your folder. It gets a copy in the shared folder, SHARED/Projects/NAME, and this keeps the two alike:
//   yours -> copy   everything but what looks secret (see rules.h), without the labels macOS puts on files
//   copy -> yours   what Claude changed, after keeping the version you had, so that everything can be undone
//
// The cage can put anything at all into its copy, so nothing there is trusted: every folder on the way is opened by itself and
// never through a link, links that lead out of the project are left out, and what decides is what was really copied, not what
// was there a moment before.
//
//   cage-sync STATE SHARED serve                    commands on stdin, one line each, words separated by tabs; news as JSON
//   cage-sync STATE SHARED add PATH | remove NAME | list | sync [NAME] | log NAME | undo NAME ID | undo-since NAME ID |
//                          share NAME FILE | unshare NAME FILE | apply NAME FILE | delete NAME yes|no
//   cage-sync STATE SHARED put FILE...              single files you chose for the cage: prints where they are in there
//   cage-sync STATE SHARED take FILE FOLDER         one file out of the cage: prints where it went
#define _GNU_SOURCE
#define _DARWIN_C_SOURCE
#include <ctype.h>
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <poll.h>
#include <signal.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <strings.h>
#include <sys/file.h>
#include <sys/stat.h>
#include <sys/time.h>
#include <time.h>
#include <unistd.h>
#ifdef __APPLE__
#include <CoreServices/CoreServices.h>
#include <copyfile.h>
#include <sys/clonefile.h>
#include <sys/xattr.h>
#define MTIME st_mtimespec
#define CTIME st_ctimespec
#else
#define MTIME st_mtim
#define CTIME st_ctim
#endif
#include "rules.h"

enum { YOURS, COPY };
#define TMP ".cage-tmp-"
#define KEEP_DAYS 30
#define KEEP_BYTES (4LL << 30)

static int state_fd, shared_fd;             // the folders STATE and SHARED
static char *shared_path, *home, *me_path;  // "/Users/name/", as it would stand in a file
static bool serving, quiet;
static volatile sig_atomic_t stop;

static void *must(void *p) { if (!p) { fputs("out of memory\n", stderr); exit(3); } return p; }
static char *fmt(const char *f, ...) { va_list a; char *s = 0; va_start(a, f); if (vasprintf(&s, f, a) < 0) s = 0; va_end(a); return must(s); }
static int64_t ns(struct timespec t) { return (int64_t)t.tv_sec * 1000000000 + t.tv_nsec; }

// ---------- SHA-256 ----------
typedef struct { uint32_t h[8]; uint64_t n; unsigned char b[64]; } Sha;
static void sha_block(Sha *s, const unsigned char *p) {
  static const uint32_t k[64] = {
    0x428a2f98,0x71374491,0xb5c0fbcf,0xe9b5dba5,0x3956c25b,0x59f111f1,0x923f82a4,0xab1c5ed5,0xd807aa98,0x12835b01,0x243185be,0x550c7dc3,0x72be5d74,0x80deb1fe,0x9bdc06a7,0xc19bf174,
    0xe49b69c1,0xefbe4786,0x0fc19dc6,0x240ca1cc,0x2de92c6f,0x4a7484aa,0x5cb0a9dc,0x76f988da,0x983e5152,0xa831c66d,0xb00327c8,0xbf597fc7,0xc6e00bf3,0xd5a79147,0x06ca6351,0x14292967,
    0x27b70a85,0x2e1b2138,0x4d2c6dfc,0x53380d13,0x650a7354,0x766a0abb,0x81c2c92e,0x92722c85,0xa2bfe8a1,0xa81a664b,0xc24b8b70,0xc76c51a3,0xd192e819,0xd6990624,0xf40e3585,0x106aa070,
    0x19a4c116,0x1e376c08,0x2748774c,0x34b0bcb5,0x391c0cb3,0x4ed8aa4a,0x5b9cca4f,0x682e6ff3,0x748f82ee,0x78a5636f,0x84c87814,0x8cc70208,0x90befffa,0xa4506ceb,0xbef9a3f7,0xc67178f2 };
  uint32_t w[64], v[8];
#define ROR(x, n) ((x) >> (n) | (x) << (32 - (n)))
  for (int i = 0; i < 16; i++) w[i] = (uint32_t)p[i * 4] << 24 | (uint32_t)p[i * 4 + 1] << 16 | (uint32_t)p[i * 4 + 2] << 8 | p[i * 4 + 3];
  for (int i = 16; i < 64; i++) w[i] = w[i - 16] + (ROR(w[i - 15], 7) ^ ROR(w[i - 15], 18) ^ w[i - 15] >> 3) + w[i - 7] + (ROR(w[i - 2], 17) ^ ROR(w[i - 2], 19) ^ w[i - 2] >> 10);
  memcpy(v, s->h, sizeof v);
  for (int i = 0; i < 64; i++) {
    uint32_t t1 = v[7] + (ROR(v[4], 6) ^ ROR(v[4], 11) ^ ROR(v[4], 25)) + ((v[4] & v[5]) ^ (~v[4] & v[6])) + k[i] + w[i], t2 = (ROR(v[0], 2) ^ ROR(v[0], 13) ^ ROR(v[0], 22)) + ((v[0] & v[1]) ^ (v[0] & v[2]) ^ (v[1] & v[2]));
    memmove(v + 1, v, 28); v[4] += t1; v[0] = t1 + t2;
  }
  for (int i = 0; i < 8; i++) s->h[i] += v[i];
}
static void sha_init(Sha *s) { static const uint32_t h[8] = { 0x6a09e667,0xbb67ae85,0x3c6ef372,0xa54ff53a,0x510e527f,0x9b05688c,0x1f83d9ab,0x5be0cd19 }; memcpy(s->h, h, 32); s->n = 0; }
static void sha_add(Sha *s, const void *d, size_t n) {
  const unsigned char *p = d; size_t have = s->n % 64; s->n += n;
  if (have) { size_t t = 64 - have < n ? 64 - have : n; memcpy(s->b + have, p, t); p += t; n -= t; if (have + t < 64) return; sha_block(s, s->b); }
  for (; n >= 64; p += 64, n -= 64) sha_block(s, p);
  if (n) memcpy(s->b, p, n);
}
static void sha_end(Sha *s, unsigned char out[32]) {
  uint64_t bits = s->n * 8; unsigned char pad[72] = { 0x80 }; size_t n = (s->n % 64 < 56 ? 56 : 120) - s->n % 64;
  for (int i = 0; i < 8; i++) pad[n + i] = bits >> (56 - 8 * i);
  sha_add(s, pad, n + 8); for (int i = 0; i < 32; i++) out[i] = s->h[i / 4] >> (24 - 8 * (i % 4));
}

// ---------- what is known about a project ----------
typedef struct { int64_t size, mtime, ctime; uint64_t ino; unsigned mode; } Sig;         // all zero: not there
typedef struct Node { char *name; struct Node *up, **kid; int kids, room; char kind; bool allowed; unsigned char hash[32]; Sig sig[2];
                      const char *held; Sig held_sig[2]; } Node;     // kind: 'f' file, 'l' link, 'd' folder, 0 nothing copied yet
typedef struct { char *rel; bool dir; } Gone;
typedef struct { char *name, *path; uint64_t dev, ino; int dir; Node *root; bool dirty, told; char *trouble; Gone *gone; int ngone, room, files; int64_t last_id; bool sure; } Project;
static Project **projects; static int nprojects;

static Sig sig_of(const struct stat *s) { return (Sig){ s->st_size, ns(s->MTIME), ns(s->CTIME), s->st_ino, s->st_mode }; }
static bool same(Sig a, Sig b) { return a.size == b.size && a.mtime == b.mtime && a.ctime == b.ctime && a.ino == b.ino && a.mode == b.mode; }
static bool as_it_was(Sig a, Sig b) { return a.size == b.size && a.mtime == b.mtime && a.ino == b.ino && a.mode == b.mode; }      // keeping the old version touches ctime
static bool there(Sig a) { return a.mode != 0; }
static Node *find(Node *n, const char *name) { int lo = 0, hi = n->kids; while (lo < hi) { int m = (lo + hi) / 2, c = strcmp(n->kid[m]->name, name); if (!c) return n->kid[m]; if (c < 0) lo = m + 1; else hi = m; } return 0; }
static Node *child(Node *n, const char *name) {
  Node *k = find(n, name); if (k) return k;
  if (n->kids == n->room) n->kid = must(realloc(n->kid, (n->room = n->room * 2 + 8) * sizeof *n->kid));
  int i = n->kids++; while (i && strcmp(n->kid[i - 1]->name, name) > 0) { n->kid[i] = n->kid[i - 1]; i--; }
  k = must(calloc(1, sizeof *k)); k->name = must(strdup(name)); k->up = n; return n->kid[i] = k;
}
static void drop_kids(Node *n) { for (int i = 0; i < n->kids; i++) { drop_kids(n->kid[i]); free(n->kid[i]->name); free(n->kid[i]); } free(n->kid); n->kid = 0; n->kids = n->room = 0; }
static void drop(Node *k) { Node *n = k->up; int i = 0; while (n->kid[i] != k) i++; memmove(n->kid + i, n->kid + i + 1, (--n->kids - i) * sizeof *n->kid); drop_kids(k); free(k->name); free(k); }
static char *rel_of(Node *n) { if (!n->up) return must(strdup("")); char *a = rel_of(n->up), *r = *a ? fmt("%s/%s", a, n->name) : must(strdup(n->name)); free(a); return r; }
static Node *walk(Node *n, const char *rel, bool make) {
  char *c = must(strdup(rel)), *save = 0; for (char *w = strtok_r(c, "/", &save); w && n; w = strtok_r(0, "/", &save)) n = make ? child(n, w) : find(n, w); free(c); return n;
}
static int count(Node *n) { int c = n->kind == 'f' || n->kind == 'l'; for (int i = 0; i < n->kids; i++) c += count(n->kid[i]); return c; }

// ---------- words in our own files: tab, newline and % are written as %XX ----------
static char *enc(const char *s) { char *o = must(malloc(strlen(s) * 3 + 1)), *p = o; for (; *s; s++) if (*s == '%' || (unsigned char)*s < 32) p += sprintf(p, "%%%02X", (unsigned char)*s); else *p++ = *s; *p = 0; return o; }
static char *dec(char *s) { char *o = s, *p = s; for (; *s; s++) { unsigned v; if (*s == '%' && s[1] && sscanf(s + 1, "%2X", &v) == 1) { *p++ = v; s += 2; } else *p++ = *s; } *p = 0; return o; }
static void json(FILE *f, const char *s) {
  fputc('"', f);
  for (const unsigned char *p = (const unsigned char *)s; *p; ) {
    int n = *p < 0x80 ? 1 : *p >= 0xf0 && *p < 0xf5 ? 4 : *p >= 0xe0 ? 3 : *p >= 0xc2 ? 2 : 0; for (int i = 1; i < n; i++) if ((p[i] & 0xc0) != 0x80) n = 0;
    if (*p == '"' || *p == '\\') fprintf(f, "\\%c", *p); else if (*p < 32) fprintf(f, "\\u%04x", *p); else if (!n) fputs("\\ufffd", f); else fwrite(p, 1, n, f);
    p += n ? n : 1;
  }
  fputc('"', f);
}

// ---------- opening things without ever following a link ----------
static int open_dir(int at, const char *name) { return openat(at, name, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC); }
static int walk_dir(int at, const char *rel, bool make) {       // -1 when a part is missing or is a link
  int fd = dup(at); char *c = must(strdup(rel)), *save = 0;
  for (char *w = strtok_r(c, "/", &save); w && fd >= 0; w = strtok_r(0, "/", &save)) {
    if (!strcmp(w, "..") || !strcmp(w, ".")) { close(fd); fd = -1; errno = EINVAL; break; }
    int next = open_dir(fd, w); if (next < 0 && make && errno == ENOENT && !mkdirat(fd, w, 0700)) next = open_dir(fd, w);
    int e = errno; close(fd); fd = next; errno = e;
  }
  free(c); return fd;
}
static int root_of(Project *p, int side) {
  if (side == COPY) { char *r = fmt("Projects/%s", p->name); int fd = walk_dir(shared_fd, r, false); free(r); return fd; }
  int fd = open(p->path, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC); struct stat s;
  if (fd >= 0 && (fstat(fd, &s) || s.st_ino != p->ino)) { close(fd); fd = -1; errno = ENOENT; }      // another folder with the same name, or an empty mount point
  return fd;
}
static Sig look(int dir, const char *name) { struct stat s; if (dir < 0 || fstatat(dir, name, &s, AT_SYMLINK_NOFOLLOW)) return (Sig){ 0 }; return sig_of(&s); }
static char *read_all(int dir, const char *name, size_t *len) {
  int fd = openat(dir, name, O_RDONLY | O_NOFOLLOW | O_CLOEXEC); if (fd < 0) return 0;
  size_t n = 0, room = 65536; char *b = must(malloc(room + 1)); ssize_t r;
  while ((r = read(fd, b + n, room - n)) > 0) if ((n += r) == room) b = must(realloc(b, (room *= 2) + 1));
  close(fd); b[n] = 0; if (len) *len = n; return b;
}
static bool write_all(int fd, const void *d, size_t n) { const char *p = d; while (n) { ssize_t w = write(fd, p, n); if (w < 0) { if (errno == EINTR) continue; return false; } p += w; n -= w; } return true; }

// ---------- copying one file ----------
enum { DONE, RETRY, HELD, FAILED };
#define CHUNK (1 << 20)
static bool hash_fd(int fd, unsigned char out[32], const char **secret, bool *mentions) {     // reads it once: what it is, and whether something in it is secret
  static unsigned char *buf; if (!buf) buf = must(malloc(CHUNK + OVERLAP + 1));
  Sha s; sha_init(&s); size_t keep = 0; ssize_t r; if (secret) *secret = 0;
  if (lseek(fd, 0, SEEK_SET)) return false;
  while ((r = read(fd, buf + keep, CHUNK)) != 0) {
    if (r < 0) { if (errno == EINTR) continue; return false; }
    sha_add(&s, buf + keep, r); size_t n = keep + r; buf[n] = 0;
    if (secret && !*secret) *secret = secret_in((char *)buf, n);
    if (mentions && me_path && !*mentions) *mentions = memmem(buf, n, me_path, strlen(me_path)) != 0;
    keep = n < OVERLAP ? n : OVERLAP; memmove(buf, buf + n - keep, keep);
  }
  sha_end(&s, out); return true;
}
static int tmp_n;
static int copy_into(int from, const char *name, Sig want, int to, char tmp[64], unsigned char hash[32], const char **secret, bool *mentions, int side) {
  // Copies NAME in the folder FROM to a hidden temporary file in TO. `hash` and `secret` describe the copy itself.
  int src = openat(from, name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC), dst = -1; struct stat s; if (src < 0) return errno == ENOENT ? RETRY : FAILED;
  if (fstat(src, &s) || !S_ISREG(s.st_mode) || (there(want) && !same(sig_of(&s), want))) { close(src); return RETRY; }
  snprintf(tmp, 64, TMP "%d-%d", (int)getpid(), ++tmp_n);
#ifdef __APPLE__
  if (!(s.st_flags & (UF_IMMUTABLE | SF_IMMUTABLE | UF_APPEND | SF_APPEND)) && !fclonefileat(src, to, tmp, CLONE_NOFOLLOW | CLONE_NOOWNERCOPY)) {      // on the same disk: at once, and without taking space
    dst = openat(to, tmp, O_RDWR | O_NOFOLLOW | O_CLOEXEC); if (dst < 0 && !fchmodat(to, tmp, 0600, 0)) dst = openat(to, tmp, O_RDWR | O_NOFOLLOW | O_CLOEXEC);
    if (dst >= 0) { char list[8192]; ssize_t n = flistxattr(dst, list, sizeof list, 0); for (ssize_t i = 0; i < n; i += strlen(list + i) + 1) fremovexattr(dst, list + i, 0); fchflags(dst, 0); }      // where it was downloaded from, tags...
    if (dst < 0) unlinkat(to, tmp, 0);
  }
#endif
  if (dst < 0) {
    dst = openat(to, tmp, O_RDWR | O_CREAT | O_EXCL | O_NOFOLLOW | O_CLOEXEC, 0600); if (dst < 0) { close(src); return FAILED; }
    static char *b; if (!b) b = must(malloc(CHUNK)); ssize_t r;
    while ((r = read(src, b, CHUNK)) != 0) if ((r < 0 && errno != EINTR) || (r > 0 && !write_all(dst, b, r))) { close(src); close(dst); unlinkat(to, tmp, 0); return FAILED; }
  }
  struct stat after; bool ok = !fstat(src, &after) && same(sig_of(&after), sig_of(&s)); close(src);
  if (ok && !hash_fd(dst, hash, secret, mentions)) { close(dst); unlinkat(to, tmp, 0); return FAILED; }
  if (!ok || (secret && *secret)) { close(dst); unlinkat(to, tmp, 0); return ok ? HELD : RETRY; }
  fchmod(dst, side == COPY ? (s.st_mode & 0111 ? 0755 : 0644) : (0600 | (s.st_mode & 0100 ? 0100 : 0)));
  struct timespec t[2] = { s.MTIME, s.MTIME }; futimens(dst, t);
  if (side == YOURS) fsync(dst);
  close(dst); return DONE;
}

// ---------- the log, and the versions kept for undo ----------
static void news(Project *p, int64_t id, const char *what, const char *rel) {
  if (!serving) return;
  printf("{\"change\":%lld,\"project\":", (long long)id); json(stdout, p->name); printf(",\"what\":\"%s\",\"file\":", what); json(stdout, rel); printf(",\"time\":%lld}\n", (long long)time(0)); fflush(stdout);
}
static int64_t new_id(Project *p) { struct timeval t; gettimeofday(&t, 0); int64_t id = (int64_t)t.tv_sec * 1000 + t.tv_usec / 1000; return p->last_id = id > p->last_id ? id : p->last_id + 1; }
static bool log_it(Project *p, int64_t id, const char *what, const char *rel) {
  int fd = openat(p->dir, "log", O_WRONLY | O_CREAT | O_APPEND | O_NOFOLLOW | O_CLOEXEC, 0600); if (fd < 0) return false;
  char *e = enc(rel), *l = fmt("%lld\t%s\t%s\n", (long long)id, what, e); bool ok = write_all(fd, l, strlen(l)); close(fd); free(e); free(l); news(p, id, what, rel); return ok;
}
static bool keep_old(Project *p, int64_t id, int dir, const char *name) {      // your version, before Claude's takes its place. No copy kept: nothing is changed
  int old = walk_dir(p->dir, "old", true); if (old < 0) return false;
  char n[32]; snprintf(n, sizeof n, "%lld", (long long)id); bool ok = !linkat(dir, name, old, n, 0);
  if (!ok) { char tmp[64]; unsigned char h[32]; ok = copy_into(dir, name, (Sig){ 0 }, old, tmp, h, 0, 0, YOURS) == DONE && !renameat(old, tmp, old, n); }     // on another disk
  close(old); return ok;
}

// ---------- making a change ----------
static bool put_file(Project *p, Node *k, int side, int from, int to, Sig want, Sig target) {      // k->name goes from the other side to `side`
  char tmp[64]; unsigned char hash[32]; const char *secret = 0; bool mentions = false; char *rel = rel_of(k); int r = copy_into(from, k->name, want, to, tmp, hash, side == COPY && !k->allowed ? &secret : 0, side == COPY ? &mentions : 0, side);
  if (r == HELD) { k->held = secret; k->held_sig[YOURS] = want; k->held_sig[COPY] = look(to, k->name); p->dirty = true; free(rel); return false; }
  if (r != DONE) { free(rel); if (r == FAILED && !quiet) fprintf(stderr, "%s: %s\n", k->name, strerror(errno)); return false; }
  int64_t id = 0; bool ok = same(look(to, k->name), target);     // did it change in the meantime? Then look again later
  if (ok && side == YOURS) {
    id = new_id(p); ok = !S_ISREG(target.mode) || keep_old(p, id, to, k->name);
#ifdef __APPLE__
    int n = openat(to, tmp, O_RDWR | O_NOFOLLOW), o = there(target) ? openat(to, k->name, O_RDONLY | O_NOFOLLOW) : -1;
    if (n >= 0 && o >= 0) { struct stat s; fcopyfile(o, n, 0, COPYFILE_XATTR | COPYFILE_ACL); if (!fstat(o, &s)) fchmod(n, (s.st_mode & 0666) | (want.mode & 0100 ? 0100 | (s.st_mode & 0044) >> 2 : 0)); }      // your tags and rights stay
    else if (n >= 0) fchmod(n, want.mode & 0100 ? 0755 : 0644);
    if (n >= 0) { unsigned char m[4] = { 0 }; if (pread(n, m, 4, 0) == 4 && program(k->name, m)) { const char *q = "0081;00000000;Claude Cage;"; fsetxattr(n, "com.apple.quarantine", q, strlen(q), 0, 0); } struct timespec t[2] = { { want.mtime / 1000000000, want.mtime % 1000000000 }, { want.mtime / 1000000000, want.mtime % 1000000000 } }; futimens(n, t); close(n); }
    if (o >= 0) close(o);
#else
    fchmodat(to, tmp, want.mode & 0100 ? 0755 : 0644, 0);
#endif
    ok = ok && as_it_was(look(to, k->name), target);
  }
  if (!ok || renameat(to, tmp, to, k->name)) { unlinkat(to, tmp, 0); free(rel); return false; }
  k->kind = 'f'; memcpy(k->hash, hash, 32); k->sig[side] = look(to, k->name); k->sig[!side] = want; k->held = 0; p->dirty = true;
  if (side == YOURS) log_it(p, id, there(target) ? "changed" : "created", rel);
  if (mentions && serving) { printf("{\"mentions\":"); json(stdout, rel); printf(",\"project\":"); json(stdout, p->name); puts("}"); fflush(stdout); }
  free(rel); return true;
}
static bool inside_project(const char *rel, const char *to) {      // a link that stays in the project, wherever it leads from
  if (*to == '/' || !*to) return false;
  int depth = 0; for (const char *c = rel; *c; c++) depth += *c == '/';
  char *t = must(strdup(to)), *save = 0; bool ok = true;
  for (char *w = strtok_r(t, "/", &save); w; w = strtok_r(0, "/", &save)) { if (!strcmp(w, "..")) { if (--depth < 0) ok = false; } else if (strcmp(w, ".")) depth++; }
  free(t); return ok;
}
static char *link_at(int dir, const char *name) { char b[PATH_MAX]; ssize_t n = readlinkat(dir, name, b, sizeof b - 1); if (n < 0) return 0; b[n] = 0; return must(strdup(b)); }
static void link_hash(const char *t, unsigned char h[32]) { Sha s; sha_init(&s); sha_add(&s, "link:", 5); sha_add(&s, t, strlen(t)); sha_end(&s, h); }
static bool put_link(Project *p, Node *k, int side, int from, int to, Sig want, Sig target) {
  char *t = link_at(from, k->name), *rel = rel_of(k), tmp[64]; bool ok = false; if (!t) { free(rel); return false; }
  if (!inside_project(rel, t)) { k->held = "a link that leads out of the project"; k->held_sig[!side] = want; k->held_sig[side] = target; p->dirty = true; free(t); free(rel); return false; }
  snprintf(tmp, sizeof tmp, TMP "%d-%d", (int)getpid(), ++tmp_n); int64_t id = 0;
  if (!symlinkat(t, to, tmp) && same(look(to, k->name), target)) {
    ok = true; if (side == YOURS) { id = new_id(p); if (there(target) && S_ISREG(target.mode)) ok = keep_old(p, id, to, k->name); }
    ok = ok && !renameat(to, tmp, to, k->name);
  }
  if (!ok) unlinkat(to, tmp, 0);
  else { k->kind = 'l'; link_hash(t, k->hash); k->sig[side] = look(to, k->name); k->sig[!side] = want; k->held = 0; p->dirty = true; if (side == YOURS) log_it(p, id, there(target) ? "changed" : "created", rel); }
  free(t); free(rel); return ok;
}
static bool put(Project *p, Node *k, int side, int from, int to, Sig want, Sig target) { return S_ISLNK(want.mode) ? put_link(p, k, side, from, to, want, target) : put_file(p, k, side, from, to, want, target); }
static bool content(int dir, const char *name, Sig s, unsigned char h[32]) {
  if (S_ISLNK(s.mode)) { char *t = link_at(dir, name); if (!t) return false; link_hash(t, h); free(t); return true; }
  int fd = openat(dir, name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC); struct stat st; if (fd < 0) return false;
  bool ok = !fstat(fd, &st) && same(sig_of(&st), s) && hash_fd(fd, h, 0, 0) && !fstat(fd, &st) && same(sig_of(&st), s); close(fd); return ok;
}
static char *beside(int a, int b, const char *name) {      // "report (Claude's version).txt", or with a number
  const char *dot = strrchr(name, '.'); if (dot == name || !dot) dot = name + strlen(name);
  for (int i = 1;; i++) { char *n = i == 1 ? fmt("%.*s (Claude\xe2\x80\x99s version)%s", (int)(dot - name), name, dot) : fmt("%.*s (Claude\xe2\x80\x99s version %d)%s", (int)(dot - name), name, i, dot); if (!there(look(a, n)) && !there(look(b, n))) return n; free(n); }
}

// ---------- comparing one folder ----------
typedef struct { char *name; Sig sig[2]; } Seen;
static int by_name(const void *a, const void *b) { return strcmp(((const Seen *)a)->name, ((const Seen *)b)->name); }
static bool list_dir(int fd, int side, Seen **seen, int *n, int *room) {
  if (fd < 0) return true;
  int d = openat(fd, ".", O_RDONLY | O_DIRECTORY | O_CLOEXEC); DIR *dir = d < 0 ? 0 : fdopendir(d); if (!dir) { if (d >= 0) close(d); return false; }
  int before = *n; struct dirent *e; errno = 0;
  while ((e = readdir(dir))) {
    if (!strcmp(e->d_name, ".") || !strcmp(e->d_name, "..")) continue;
    Seen key = { e->d_name, { { 0 } } }, *old = side ? bsearch(&key, *seen, before, sizeof key, by_name) : 0; Sig s = look(fd, e->d_name); if (!there(s)) continue;
    if (old) { old->sig[side] = s; continue; }
    if (*n == *room) *seen = must(realloc(*seen, (*room = *room * 2 + 32) * sizeof **seen));
    (*seen)[*n] = (Seen){ must(strdup(e->d_name)), { { 0 } } }; (*seen)[(*n)++].sig[side] = s;
  }
  bool ok = !errno; closedir(dir); qsort(*seen, *n, sizeof **seen, by_name); return ok;
}
static void gone(Project *p, Node *k, bool dir) { if (p->ngone == p->room) p->gone = must(realloc(p->gone, (p->room = p->room * 2 + 16) * sizeof *p->gone)); p->gone[p->ngone++] = (Gone){ rel_of(k), dir }; }
static bool take_away(Project *p, Node *k, int side, int dir) {      // the other side deleted it, and it is still what both had
  Sig s = look(dir, k->name); if (!same(s, k->sig[side])) { unsigned char h[32]; if (!there(s) || !content(dir, k->name, s, h) || memcmp(h, k->hash, 32)) return false; }
  if (side == YOURS) { char *rel = rel_of(k); int64_t id = new_id(p); bool ok = S_ISREG(s.mode) ? keep_old(p, id, dir, k->name) : true; if (ok) ok = as_it_was(look(dir, k->name), s) && !unlinkat(dir, k->name, 0); if (ok) log_it(p, id, "deleted", rel); free(rel); return ok; }
  return !unlinkat(dir, k->name, 0);
}
static void rm_tree(int at, const char *name) {      // only for what is made again by itself, and only in the copy
  int d = open_dir(at, name); if (d >= 0) { DIR *dir = fdopendir(dup(d)); struct dirent *e; if (dir) { while ((e = readdir(dir))) if (strcmp(e->d_name, ".") && strcmp(e->d_name, "..") && unlinkat(d, e->d_name, 0)) rm_tree(d, e->d_name); closedir(dir); } close(d); }
  unlinkat(at, name, AT_REMOVEDIR);
}
static void rmdir_kept(int side, int at, const char *name) {      // a folder the other side deleted: goes too, unless something is left in it
  int d = open_dir(at, name); if (d < 0) return;
  DIR *dir = fdopendir(dup(d)); struct dirent *e; bool keep = false;
  if (dir) { while ((e = readdir(dir))) if (strcmp(e->d_name, ".") && strcmp(e->d_name, "..") && rule_for(e->d_name, e->d_name, true) != APART && rule_for(e->d_name, e->d_name, false) != LITTER) keep = true;
    if (!keep) { rewinddir(dir); while ((e = readdir(dir))) { if (!strcmp(e->d_name, ".") || !strcmp(e->d_name, "..")) continue; if (rule_for(e->d_name, e->d_name, false) == LITTER) unlinkat(d, e->d_name, 0); else if (side == COPY) rm_tree(d, e->d_name); } }
    closedir(dir); }
  close(d); unlinkat(at, name, AT_REMOVEDIR);
}
static void hold(Project *p, Node *k, const char *why, Seen *s) { if (k->held != why || !same(k->held_sig[0], s->sig[0]) || !same(k->held_sig[1], s->sig[1])) { k->held = why; k->held_sig[0] = s->sig[0]; k->held_sig[1] = s->sig[1]; p->dirty = true; } }

static void compare(Project *p, Node *n, int fd[2], bool deep) {
  int ns_ = 0, room = 32; Seen *seen = must(malloc(room * sizeof *seen));
  if (!list_dir(fd[0], 0, &seen, &ns_, &room) || !list_dir(fd[1], 1, &seen, &ns_, &room)) goto out;      // could not read all of it: change nothing on half an answer
  for (int i = 0; i < n->kids; i++) { Seen key = { n->kid[i]->name, { { 0 } } }; if (!bsearch(&key, seen, ns_, sizeof key, by_name)) { Node *k = n->kid[i]; if (k->kind == 'd' && fd[0] >= 0 && fd[1] >= 0) drop_kids(k); if (k->allowed) { bool a = k->allowed; k->kind = 0; k->held = 0; k->allowed = a; memset(k->sig, 0, sizeof k->sig); } else { drop(k); i--; } p->dirty = true; } }
  for (int i = 0; i < ns_ && !stop; i++) {
    Seen *s = seen + i; Sig a = s->sig[0], b = s->sig[1]; bool dir = S_ISDIR(a.mode) || S_ISDIR(b.mode); Node *k = find(n, s->name);
    char *up = rel_of(n), *rel = *up ? fmt("%s/%s", up, s->name) : must(strdup(s->name)); const char *why = 0; int rule = rule_why(rel, s->name, dir, &why); free(up); free(rel);
    if (rule == LITTER && !strncmp(s->name, TMP, strlen(TMP)) && atoi(s->name + strlen(TMP)) != getpid()) for (int x = 0; x < 2; x++) if (S_ISREG(s->sig[x].mode)) unlinkat(fd[x], s->name, 0);      // cut off in the middle once
    if (rule == PLAIN && dir) for (int x = 0; x < 2 && rule == PLAIN; x++) { int d = there(s->sig[x]) ? open_dir(fd[x], s->name) : -1; if (d >= 0) { if (S_ISREG(look(d, "CACHEDIR.TAG").mode)) rule = APART; close(d); } }      // how tools mark what they can make again
    if (rule == LITTER || rule == APART) { if (k && !k->allowed) { drop(k); p->dirty = true; } continue; }
    if (!k) k = child(n, s->name);
    if (rule == SECRET && !k->allowed) { hold(p, k, there(a) ? why : "made by Claude, and named like something secret", s); continue; }
    if ((there(a) && !S_ISDIR(a.mode) && !S_ISREG(a.mode) && !S_ISLNK(a.mode)) || (there(b) && !S_ISDIR(b.mode) && !S_ISREG(b.mode) && !S_ISLNK(b.mode))) { if (!k->kind) drop(k); continue; }     // sockets and such

    if (S_ISDIR(a.mode) || S_ISDIR(b.mode)) {
      if ((there(a) && !S_ISDIR(a.mode)) || (there(b) && !S_ISDIR(b.mode))) { hold(p, k, "a file on one side and a folder on the other", s); continue; }
      int f[2] = { there(a) ? open_dir(fd[0], s->name) : -1, there(b) ? open_dir(fd[1], s->name) : -1 }; bool was = k->kind == 'd', fresh = !was; if ((there(a) && f[0] < 0) || (there(b) && f[1] < 0)) goto next;
      if (!there(a) || !there(b)) {
        int miss = there(a) ? COPY : YOURS;
        if (was) { compare(p, k, f, true); gone(p, k, true); goto next; }       // deleted on the other side: its files one by one, then the folder if nothing is left
        if (fd[miss] < 0) goto next;
        if (mkdirat(fd[miss], s->name, miss == COPY ? 0755 : 0755) || (f[miss] = open_dir(fd[miss], s->name)) < 0) goto next;
        fresh = true;
      }
      if (!was) { k->kind = 'd'; k->held = 0; p->dirty = true; }
      if (deep || fresh) compare(p, k, f, true);
next: if (f[0] >= 0) close(f[0]);
      if (f[1] >= 0) close(f[1]);
      if (!k->kind && !k->held && !k->kids) drop(k);
      continue;
    }

    if (k->kind == 'd') { drop_kids(k); k->kind = 0; memset(k->sig, 0, sizeof k->sig); }       // was a folder, is a file now
    if (k->held && same(k->held_sig[0], a) && same(k->held_sig[1], b)) continue;               // nothing new about what is held back
    bool had = k->kind != 0, da = there(a) && !(had && same(a, k->sig[0])), db = there(b) && !(had && same(b, k->sig[1]));
    unsigned char ha[32], hb[32];
    if (da && had && content(fd[0], s->name, a, ha) && !memcmp(ha, k->hash, 32) && (a.mode & 0100) == (k->sig[0].mode & 0100)) { k->sig[0] = a; p->dirty = true; da = false; }     // only touched
    if (db && had && content(fd[1], s->name, b, hb) && !memcmp(hb, k->hash, 32) && (b.mode & 0100) == (k->sig[1].mode & 0100)) { k->sig[1] = b; p->dirty = true; db = false; }
    if (there(a) && there(b)) {
      if (!da && !db) { if (k->held) { k->held = 0; p->dirty = true; } continue; }
      if (da && !db) { put(p, k, COPY, fd[0], fd[1], a, b); continue; }
      if (db && !da) { if (rule == RUNS && !k->allowed) { hold(p, k, why, s); continue; } put(p, k, YOURS, fd[1], fd[0], b, a); continue; }
      if (!content(fd[0], s->name, a, ha) || !content(fd[1], s->name, b, hb)) continue;
      if (!memcmp(ha, hb, 32)) { k->kind = S_ISLNK(a.mode) ? 'l' : 'f'; memcpy(k->hash, ha, 32); k->sig[0] = a; k->sig[1] = b; k->held = 0; p->dirty = true; continue; }
      if (rule == RUNS && !k->allowed) { hold(p, k, why, s); continue; }
      char *n2 = beside(fd[0], fd[1], s->name);                   // both changed it: yours stays, Claude's version goes next to it
      if (!renameat(fd[1], s->name, fd[1], n2)) { Node *c = child(n, n2); put(p, c, YOURS, fd[1], fd[0], look(fd[1], n2), (Sig){ 0 }); k = find(n, s->name); put(p, k, COPY, fd[0], fd[1], a, (Sig){ 0 }); }
      free(n2); continue;
    }
    if (there(a)) { if (had && !da) { gone(p, k, false); continue; } if (fd[1] >= 0) put(p, k, COPY, fd[0], fd[1], a, b); else { k->kind = 0; } }
    else { if (had && !db) { gone(p, k, false); continue; } if (rule == RUNS && !k->allowed) { hold(p, k, why, s); continue; } if (fd[0] >= 0) put(p, k, YOURS, fd[1], fd[0], b, a); else { k->kind = 0; } }
    if (!k->kind && !k->held && !k->allowed) drop(k);
  }
out:
  for (int i = 0; i < ns_; i++) free(seen[i].name);
  free(seen);
}

static bool take_all(Project *p, int root[2]) {      // what one side deleted goes on the other, once it is clear that it was meant
  int total = count(p->root), away = 0; bool did = false;
  if (p->ngone > 20 && !p->sure) {      // that many of your files at once: ask first
    for (int i = 0; i < p->ngone; i++) { if (p->gone[i].dir) continue; char *c = must(strdup(p->gone[i].rel)), *sl = strrchr(c, '/'); if (sl) *sl = 0; int d = sl ? walk_dir(root[0], c, false) : dup(root[0]); if (d >= 0) { away += there(look(d, sl ? sl + 1 : c)); close(d); } free(c); }
    if (away > 20 && away * 4 > total) { free(p->trouble); p->trouble = fmt("delete\t%d", away); goto done; }
  }
  for (int pass = 0; pass < 2; pass++) for (int i = 0; i < p->ngone; i++) {      // files, then folders: they were noted from the inside out
    if (p->gone[i].dir != pass) continue;
    Node *k = walk(p->root, p->gone[i].rel, false); if (!k) continue;
    char *c = must(strdup(p->gone[i].rel)), *sl = strrchr(c, '/'); if (sl) *sl = 0; int d[2]; for (int s = 0; s < 2; s++) d[s] = sl ? walk_dir(root[s], c, false) : dup(root[s]);
    Sig s0 = look(d[0], k->name), s1 = look(d[1], k->name); int side = there(s0) ? YOURS : COPY;
    if (there(s0) != there(s1)) {
      if (pass) rmdir_kept(side, d[side], k->name); else take_away(p, k, side, d[side]);
      if (!there(look(d[side], k->name)) || pass) { drop(k); p->dirty = true; }       // a folder that stays, with something held back in it, is new again
    }
    for (int s = 0; s < 2; s++) if (d[s] >= 0) close(d[s]);
    free(c);
  }
  did = p->ngone > 0; p->sure = false; if (p->trouble && !strncmp(p->trouble, "delete", 6)) { free(p->trouble); p->trouble = 0; }
done:
  for (int i = 0; i < p->ngone; i++) free(p->gone[i].rel);
  p->ngone = 0; return did;
}

static void held_json(FILE *f, Node *n, bool *first) {
  if (n->held) { char *r = rel_of(n); fprintf(f, "%s{\"file\":", *first ? "" : ","); json(f, r); fprintf(f, ",\"why\":"); json(f, n->held); fprintf(f, ",\"claude\":%s}", there(n->held_sig[COPY]) && !same(n->held_sig[COPY], n->sig[COPY]) ? "true" : "false"); free(r); *first = false; }
  for (int i = 0; i < n->kids; i++) held_json(f, n->kid[i], first);
}
static void allowed_json(FILE *f, Node *n, bool *first) { if (n->allowed) { char *r = rel_of(n); fputs(*first ? "" : ",", f); json(f, r); free(r); *first = false; } for (int i = 0; i < n->kids; i++) allowed_json(f, n->kid[i], first); }
static void show(Project *p) {
  bool first = true; printf("{\"project\":"); json(stdout, p->name); printf(",\"path\":"); json(stdout, p->path); printf(",\"files\":%d,\"trouble\":", count(p->root)); json(stdout, p->trouble ? p->trouble : ""); printf(",\"held\":["); held_json(stdout, p->root, &first);
  first = true; printf("],\"shared\":["); allowed_json(stdout, p->root, &first); puts("]}"); fflush(stdout); p->told = true;
}

// ---------- remembering ----------
static void put_sig(FILE *f, Sig s) { fprintf(f, "\t%lld %lld %lld %llu %o", (long long)s.size, (long long)s.mtime, (long long)s.ctime, (unsigned long long)s.ino, s.mode); }
static void write_node(FILE *f, Node *n) {
  if (n->up && (n->kind || n->allowed)) { char *r = rel_of(n), *e = enc(r); fprintf(f, "%c%c\t", n->kind ? n->kind : '-', n->allowed ? '+' : '.'); for (int i = 0; i < 32; i++) fprintf(f, "%02x", n->hash[i]); put_sig(f, n->sig[0]); put_sig(f, n->sig[1]); fprintf(f, "\t%s\n", e); free(r); free(e); }
  for (int i = 0; i < n->kids; i++) write_node(f, n->kid[i]);
}
static void save(Project *p) {
  if (!p->dirty) return;
  int fd = openat(p->dir, "base.new", O_WRONLY | O_CREAT | O_TRUNC | O_NOFOLLOW | O_CLOEXEC, 0600); FILE *f = fd < 0 ? 0 : fdopen(fd, "w"); if (!f) return;
  write_node(f, p->root); bool ok = !fflush(f) && !fsync(fd); if (fclose(f)) ok = false; if (ok && !renameat(p->dir, "base.new", p->dir, "base")) p->dirty = false;
}
static void load_base(Project *p) {
  char *all = read_all(p->dir, "base", 0), *save_ = 0; if (!all) return;
  for (char *l = strtok_r(all, "\n", &save_); l; l = strtok_r(0, "\n", &save_)) {
    char *f[5] = { l }; int n = 1; for (char *c = l; *c && n < 5; c++) if (*c == '\t') { *c = 0; f[n++] = c + 1; }
    if (n < 5 || strlen(f[0]) != 2 || strlen(f[1]) != 64) continue;
    Node *k = walk(p->root, dec(f[4]), true); if (!k->up) continue;
    k->kind = f[0][0] == '-' ? 0 : f[0][0]; k->allowed = f[0][1] == '+'; for (int i = 0; i < 32; i++) { unsigned v; sscanf(f[1] + 2 * i, "%2x", &v); k->hash[i] = v; }
    for (int s = 0; s < 2; s++) { long long a, b, c; unsigned long long i; unsigned m; if (sscanf(f[2 + s], "%lld %lld %lld %llu %o", &a, &b, &c, &i, &m) == 5) k->sig[s] = (Sig){ a, b, c, i, m }; }
  }
  free(all);
}
static void prune(Project *p) {      // old versions: 30 days, 4 GB
  int d = walk_dir(p->dir, "old", false); DIR *dir = d < 0 ? 0 : fdopendir(d); if (!dir) return;
  struct dirent *e; int64_t *id = 0, *size = 0, total = 0; int n = 0, room = 0; struct stat s; int64_t limit = ((int64_t)time(0) - KEEP_DAYS * 86400LL) * 1000;
  while ((e = readdir(dir))) { if (!isdigit((unsigned char)*e->d_name) || fstatat(d, e->d_name, &s, AT_SYMLINK_NOFOLLOW)) continue; if (n == room) { room = room * 2 + 64; id = must(realloc(id, room * 8)); size = must(realloc(size, room * 8)); } id[n] = atoll(e->d_name); size[n] = s.st_size; total += s.st_size; n++; }
  while (n) { int o = 0; for (int i = 1; i < n; i++) if (id[i] < id[o]) o = i; if (id[o] >= limit && total <= KEEP_BYTES) break; char nm[32]; snprintf(nm, sizeof nm, "%lld", (long long)id[o]); unlinkat(d, nm, 0); total -= size[o]; id[o] = id[--n]; size[o] = size[n]; }
  free(id); free(size); closedir(dir);
}

// ---------- projects ----------
static Project *named(const char *n) { for (int i = 0; i < nprojects; i++) if (!strcmp(projects[i]->name, n)) return projects[i]; return 0; }
static void open_project(const char *name) {
  int d = walk_dir(state_fd, name, false); char *c = d < 0 ? 0 : read_all(d, "config", 0); if (!c) { if (d >= 0) close(d); return; }
  char *f[3] = { c }; int n = 1; for (char *q = c; *q && n < 3; q++) if (*q == '\t') { *q = 0; f[n++] = q + 1; } if (n < 3) { free(c); close(d); return; } f[2][strcspn(f[2], "\n")] = 0;
  Project *p = must(calloc(1, sizeof *p)); p->name = must(strdup(name)); p->path = must(strdup(dec(f[2]))); p->dev = strtoull(f[0], 0, 10); p->ino = strtoull(f[1], 0, 10); p->dir = d; p->root = must(calloc(1, sizeof *p->root)); p->root->kind = 'd'; p->root->name = "";
  load_base(p); prune(p); projects = must(realloc(projects, (nprojects + 1) * sizeof *projects)); projects[nprojects++] = p; free(c);
}
static void open_projects(void) { int d = dup(state_fd); DIR *dir = fdopendir(d); struct dirent *e; if (!dir) return; rewinddir(dir); while ((e = readdir(dir))) if (*e->d_name != '.') open_project(e->d_name); closedir(dir); }

static bool within(const char *in, const char *out) { size_t n = strlen(out); while (n > 1 && out[n - 1] == '/') n--; return !strncasecmp(in, out, n) && (in[n] == '/' || !in[n] || n == 1); }
static const char *refuse(const char *path) {      // folders that would hand over far more than one project
  if (within(home, path)) return "That holds your whole home folder. Pick the folder of one project";
  static const char *broad[] = { "Desktop", "Documents", "Downloads", "Pictures", "Movies", "Music", "Applications", "Library", "Library/Mobile Documents", "Library/Mobile Documents/com~apple~CloudDocs", "Library/CloudStorage", "Public", 0 };
  for (int i = 0; broad[i]; i++) { char *b = fmt("%s/%s", home, broad[i]); bool hit = !strcasecmp(b, path); free(b); if (hit) return "That is one of your main folders. Pick, or make, a folder for one project inside it"; }
  char *lib = fmt("%s/Library", home), *cloud = fmt("%s/Library/Mobile Documents", home), *cloud2 = fmt("%s/Library/CloudStorage", home); bool in = within(path, lib) && !within(path, cloud) && !within(path, cloud2); free(lib); free(cloud); free(cloud2); if (in) return "That belongs to your apps and macOS";
  if (within(path, home) && path[strlen(home)] == '/' && path[strlen(home) + 1] == '.') return "Hidden folders in your home folder hold settings and keys";
  static const char *sys[] = { "/System", "/Library", "/bin", "/sbin", "/usr", "/etc", "/private/etc", "/private/var/db", "/dev", "/cores", "/Applications", "/opt", 0 };
  for (int i = 0; sys[i]; i++) if (within(path, sys[i])) return "That belongs to macOS";
  if (!strcmp(path, "/Users/Shared") || !strcmp(path, "/Volumes") || (within(path, "/Volumes") && !strchr(path + 9, '/'))) return "That is a whole disk or shared area. Pick the folder of one project";
  if (within(path, shared_path) || within(shared_path, path)) return "That is the cage's own shared folder. Claude can use it already";
  for (const char *c = path; *c; c++) if (*c == '/' && (!strncmp(c, "/.git", 5) && (c[5] == '/' || !c[5]))) return "That is the inside of a Git repository. Pick the folder it is in";
  for (int i = 0; i < nprojects; i++) if (within(path, projects[i]->path) || within(projects[i]->path, path)) return !strcasecmp(path, projects[i]->path) ? "That folder is connected already" : "That overlaps a folder that is connected already";
  return 0;
}
static Project *add(const char *given, const char **why) {
  char *path = realpath(given, 0); struct stat s; if (!path || stat(path, &s) || !S_ISDIR(s.st_mode)) { *why = "That folder is not there"; free(path); return 0; }
  if ((*why = refuse(path))) { free(path); return 0; }
  char *base = must(strdup(strrchr(path, '/') + 1)), *q = base; for (char *c = base; *c; c++) if ((unsigned char)*c >= 32 && !strchr("/\\:*?\"<>|", *c)) *q++ = *c; *q = 0; while (*base == '.' || *base == ' ') memmove(base, base + 1, strlen(base)); if (!*base) { free(base); base = must(strdup("Project")); }
  char *name = must(strdup(base)); int all = walk_dir(shared_fd, "Projects", true); if (all < 0) { *why = "The shared folder cannot be written to"; free(path); free(base); free(name); return 0; }
  for (int i = 2; named(name) || there(look(all, name)) || there(look(state_fd, name)); i++) { free(name); name = fmt("%s %d", base, i); }
  char *e = enc(path), *c = fmt("%llu\t%llu\t%s\n", (unsigned long long)s.st_dev, (unsigned long long)s.st_ino, e); int d = walk_dir(state_fd, name, true), fd = d < 0 ? -1 : openat(d, "config", O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0600);
  bool ok = fd >= 0 && write_all(fd, c, strlen(c)) && !mkdirat(all, name, 0755); if (fd >= 0) close(fd); if (d >= 0) close(d); close(all); free(c); free(e); free(base); free(path);
  if (ok) open_project(name); Project *p = ok ? named(name) : 0; if (!p) *why = "The shared folder cannot be written to"; free(name); return p;
}
static void close_project(Project *p) { int i = 0; while (projects[i] != p) i++; projects[i] = projects[--nprojects]; drop_kids(p->root); free(p->root); close(p->dir); free(p->name); free(p->path); free(p->trouble); free(p->gone); free(p); }
static bool forget(Project *p) {      // Claude's copy is set aside, never deleted, and your folder is not touched
  save(p); time_t t = time(0); struct tm tm; char when[32]; localtime_r(&t, &tm); strftime(when, sizeof when, "%Y-%m-%d %H.%M.%S", &tm);
  int all = walk_dir(shared_fd, "Projects", false), rest = walk_dir(shared_fd, "Disconnected Projects", true), old = walk_dir(state_fd, ".removed", true); char *to = fmt("%s %s", p->name, when);
  bool ok = all < 0 || !there(look(all, p->name)) || (rest >= 0 && !renameat(all, p->name, rest, to)); if (ok) ok = old >= 0 && !renameat(state_fd, p->name, old, to);
  if (all >= 0) close(all); if (rest >= 0) close(rest); if (old >= 0) close(old); free(to); if (ok) close_project(p); return ok;
}

static void trouble(Project *p, const char *t) { if (!p->trouble || strcmp(p->trouble, t)) { free(p->trouble); p->trouble = must(strdup(t)); p->told = false; } }
static void sync_dir(Project *p, const char *rel, bool deep) {
  int root[2] = { root_of(p, YOURS), root_of(p, COPY) };
  if (root[YOURS] < 0) { trouble(p, "missing"); goto out; }
  if (root[COPY] < 0) {      // Claude removed the whole copy, or it is a link now. Your folder stays as it is
    trouble(p, "copy"); goto out;
  }
  if (p->trouble && (!strcmp(p->trouble, "missing") || !strcmp(p->trouble, "copy"))) { free(p->trouble); p->trouble = 0; p->told = false; }
  if (p->trouble) { rel = ""; deep = true; }         // waiting for an answer about deleted files: look at everything, it may be over
  for (int round = 0; round < 3; round++) {          // again after deleting: a name may have been waiting for its place
  char *r = must(strdup(rel));
  for (;;) {                                         // the closest folder that both sides have and that is known
    int fd[2] = { walk_dir(root[0], r, false), walk_dir(root[1], r, false) }; Node *n = walk(p->root, r, false);
    if (fd[0] >= 0 && fd[1] >= 0 && n && n->kind == 'd') { compare(p, n, fd, deep); close(fd[0]); close(fd[1]); break; }
    if (fd[0] >= 0) close(fd[0]);
    if (fd[1] >= 0) close(fd[1]);
    if (!*r) break;
    char *sl = strrchr(r, '/'); if (sl) *sl = 0; else *r = 0;
  }
  free(r); if (!take_all(p, root)) break;
  }
out:
  if (root[0] >= 0) close(root[0]);
  if (root[1] >= 0) close(root[1]);
}
static void sync_all(Project *p) { sync_dir(p, "", true); save(p); }

// ---------- undo ----------
static bool undo(Project *p, int64_t id, const char *what, char *rel) {
  char *c = must(strdup(rel)), *sl = strrchr(c, '/'), *name = sl ? sl + 1 : c, n[32]; if (sl) *sl = 0; snprintf(n, sizeof n, "%lld", (long long)id);
  int root = root_of(p, YOURS), dir = root < 0 ? -1 : sl ? walk_dir(root, c, true) : dup(root), old = walk_dir(p->dir, "old", true); bool ok = false; char tmp[64]; unsigned char h[32];
  if (dir >= 0 && old >= 0) {
    Sig now = look(dir, name); int64_t mine = new_id(p); const char *did = there(now) ? "changed" : "created"; ok = !there(now) || (S_ISREG(now.mode) && keep_old(p, mine, dir, name));      // so that undo can be undone
    if (ok && !strcmp(what, "created")) { ok = !there(now) || !unlinkat(dir, name, 0); did = "deleted"; }
    else if (ok) { ok = copy_into(old, n, (Sig){ 0 }, dir, tmp, h, 0, 0, YOURS) == DONE; if (ok) { struct stat s; if (!fstatat(old, n, &s, 0)) fchmodat(dir, tmp, s.st_mode & 0777, 0); ok = !renameat(dir, tmp, dir, name); if (!ok) unlinkat(dir, tmp, 0); } }
    if (ok) log_it(p, mine, did, rel);
  }
  if (root >= 0) close(root); if (dir >= 0) close(dir); if (old >= 0) close(old); free(c); return ok;
}
typedef struct { int64_t id; char *what, *rel; } Entry;
static int read_log(Project *p, Entry **out, char **all) {
  int n = 0, room = 0; *out = 0; *all = read_all(p->dir, "log", 0); if (!*all) return 0; char *save_ = 0;
  for (char *l = strtok_r(*all, "\n", &save_); l; l = strtok_r(0, "\n", &save_)) { char *a = strchr(l, '\t'), *b = a ? strchr(a + 1, '\t') : 0; if (!b) continue; *a = *b = 0; if (n == room) *out = must(realloc(*out, (room = room * 2 + 64) * sizeof **out)); (*out)[n++] = (Entry){ atoll(l), a + 1, dec(b + 1) }; }
  return n;
}
static int undo_from(Project *p, int64_t id, bool since) {
  Entry *e; char *all; int n = read_log(p, &e, &all), did = 0, bad = 0; for (int i = n - 1; i >= 0; i--) if (since ? e[i].id >= id : e[i].id == id) { if (undo(p, e[i].id, e[i].what, e[i].rel)) did++; else bad++; }
  free(e); free(all); sync_all(p); return bad ? -bad : did;
}
static void show_log(Project *p) {      // the newest 300, newest first
  Entry *e; char *all; int n = read_log(p, &e, &all), old = walk_dir(p->dir, "old", false); printf("{\"log\":"); json(stdout, p->name); printf(",\"changes\":[");
  for (int i = n - 1, c = 0; i >= 0 && c < 300; i--, c++) { char nm[32]; snprintf(nm, sizeof nm, "%lld", (long long)e[i].id); bool can = !strcmp(e[i].what, "created") || (old >= 0 && there(look(old, nm))); printf("%s{\"id\":%lld,\"what\":\"%s\",\"file\":", c ? "," : "", (long long)e[i].id, e[i].what); json(stdout, e[i].rel); printf(",\"undo\":%s}", can ? "true" : "false"); }
  puts("]}"); fflush(stdout); if (old >= 0) close(old); free(e); free(all);
}
static Node *held_at(Project *p, const char *rel) { return walk(p->root, rel, false); }
static bool share(Project *p, const char *rel, bool yes) {
  Node *k = held_at(p, rel); if (!k) return false; k->allowed = yes; if (yes) { k->held = 0; memset(k->held_sig, 0, sizeof k->held_sig); } p->dirty = true;
  if (!yes) { char *r = fmt("Projects/%s", p->name); int root = walk_dir(shared_fd, r, false); char *c = must(strdup(rel)), *sl = strrchr(c, '/'); if (sl) *sl = 0; int d = root < 0 ? -1 : sl ? walk_dir(root, c, false) : dup(root); if (d >= 0) { unlinkat(d, sl ? sl + 1 : c, 0); close(d); } if (root >= 0) close(root); k->kind = 0; free(c); free(r); }      // taken back out of the copy
  sync_all(p); return true;
}
static bool apply(Project *p, const char *rel) {      // Claude's version of something held back, because you said so
  Node *k = held_at(p, rel); if (!k || !k->held || !there(k->held_sig[COPY])) return false;
  char *c = must(strdup(rel)), *sl = strrchr(c, '/'); if (sl) *sl = 0; int r[2], d[2]; for (int s = 0; s < 2; s++) { r[s] = root_of(p, s); d[s] = r[s] < 0 ? -1 : sl ? walk_dir(r[s], c, s == YOURS) : dup(r[s]); }
  bool ok = d[0] >= 0 && d[1] >= 0 && put(p, k, YOURS, d[1], d[0], look(d[1], k->name), look(d[0], k->name)); for (int s = 0; s < 2; s++) { if (r[s] >= 0) close(r[s]); if (d[s] >= 0) close(d[s]); } free(c); sync_all(p); return ok;
}
static void answer_delete(Project *p, bool yes) {
  if (!p->trouble || strncmp(p->trouble, "delete", 6)) return;
  free(p->trouble); p->trouble = 0; p->told = false;
  if (yes) { p->sure = true; sync_all(p); return; }
  drop_kids(p->root); p->dirty = true; sync_all(p);      // as if new: what is missing in the copy is copied there again
}

// ---------- single files ----------
static char *place(int to, const char *tmp, const char *name) {      // under its own name, or "name 2" where there is one already; never over it
  const char *dot = strrchr(name, '.'); if (!dot || dot == name) dot = name + strlen(name); char *n = must(strdup(name));
  for (int i = 2; linkat(to, tmp, to, n, 0); i++) { if (errno != EEXIST || i > 9999) { unlinkat(to, tmp, 0); free(n); return 0; } free(n); n = fmt("%.*s %d%s", (int)(dot - name), name, i, dot); }
  unlinkat(to, tmp, 0); return n;
}
static int put_single(char **files, int n) {
  char tmp[64]; unsigned char h[32]; int rc = 0; char where[64]; unsigned r[2]; int u = open("/dev/urandom", O_RDONLY); if (u < 0 || read(u, r, sizeof r) != sizeof r) return 1; close(u); snprintf(where, sizeof where, "Uploads/%08x%08x", r[0], r[1]);
  int to = walk_dir(shared_fd, where, true); if (to < 0) { fputs("The shared folder cannot be written to\n", stderr); return 1; }
  for (int i = 0; i < n; i++) {
    char *real = realpath(files[i], 0), *sl = real ? strrchr(real, '/') : 0; if (!sl) { rc = 1; free(real); continue; } *sl = 0; int d = open(*real ? real : "/", O_RDONLY | O_DIRECTORY | O_CLOEXEC); const char *shown = strrchr(files[i], '/') ? strrchr(files[i], '/') + 1 : files[i];
    char *as = d >= 0 && copy_into(d, sl + 1, (Sig){ 0 }, to, tmp, h, 0, 0, COPY) == DONE ? place(to, tmp, shown) : 0;
    if (as) printf("/workspace/%s/%s\n", where, as); else { fprintf(stderr, "%s could not be copied\n", files[i]); rc = 1; }
    if (d >= 0) close(d); free(as); free(real);
  }
  close(to); return rc;
}
static int take_single(const char *rel, const char *folder) {      // REL is in the shared folder, and nothing on the way may be a link
  char *c = must(strdup(rel)), *sl = strrchr(c, '/'), tmp[64]; unsigned char h[32]; if (sl) *sl = 0; const char *name = sl ? sl + 1 : c; int from = sl ? walk_dir(shared_fd, c, false) : dup(shared_fd), to = open(folder, O_RDONLY | O_DIRECTORY | O_CLOEXEC);
  if (from < 0 || to < 0 || copy_into(from, name, (Sig){ 0 }, to, tmp, h, 0, 0, YOURS) != DONE) { fprintf(stderr, "%s could not be copied\n", name); return 1; }
  char *n = place(to, tmp, name); if (!n) { fprintf(stderr, "%s could not be saved\n", name); return 1; }
  fchmodat(to, n, 0644, 0); printf("%s/%s\n", folder, n); free(n); free(c); return 0;
}

// ---------- serving ----------
static int bell[2];
static void on_signal(int s) { (void)s; stop = 1; if (write(bell[1], "\n", 1)) {} }
#ifdef __APPLE__
static FSEventStreamRef stream; static dispatch_queue_t queue;
static void on_change(ConstFSEventStreamRef s, void *x, size_t n, void *paths, const FSEventStreamEventFlags *flags, const FSEventStreamEventId *ids) {
  (void)s; (void)x; (void)ids; char **p = paths;
  for (size_t i = 0; i < n; i++) { if (rule_on_path(p[i])) continue; char *l = fmt("%c%s\n", flags[i] & (kFSEventStreamEventFlagMustScanSubDirs | kFSEventStreamEventFlagRootChanged) ? '*' : ' ', p[i]); write_all(bell[1], l, strlen(l)); free(l); }
}
static void watch(void) {
  if (stream) { FSEventStreamStop(stream); FSEventStreamInvalidate(stream); FSEventStreamRelease(stream); stream = 0; }
  CFMutableArrayRef a = CFArrayCreateMutable(0, 0, &kCFTypeArrayCallBacks); char *all = fmt("%s/Projects", shared_path); CFStringRef c = CFStringCreateWithFileSystemRepresentation(0, all); CFArrayAppendValue(a, c); CFRelease(c); free(all);
  for (int i = 0; i < nprojects; i++) { c = CFStringCreateWithFileSystemRepresentation(0, projects[i]->path); CFArrayAppendValue(a, c); CFRelease(c); }
  if (!queue) queue = dispatch_queue_create("watch", 0);
  stream = FSEventStreamCreate(0, on_change, 0, a, kFSEventStreamEventIdSinceNow, 0.1, kFSEventStreamCreateFlagNoDefer | kFSEventStreamCreateFlagWatchRoot); CFRelease(a);
  if (stream) { FSEventStreamSetDispatchQueue(stream, queue); FSEventStreamStart(stream); }
}
#define EVERY 30000       // everything is compared again now and then, should macOS ever leave something out
#else
static void watch(void) {}
#define EVERY 200        // no FSEvents here: this is for the tests
#endif
static void changed(char *l) {
  bool deep = *l == '*'; char *path = l + 1; size_t n = strlen(path); while (n > 1 && path[n - 1] == '/') path[--n] = 0;
  for (int i = 0; i < nprojects; i++) { Project *p = projects[i]; char *copy = fmt("%s/Projects/%s", shared_path, p->name); const char *in = within(path, p->path) ? path + strlen(p->path) : within(path, copy) ? path + strlen(copy) : 0; if (in) sync_dir(p, *in == '/' ? in + 1 : in, deep); free(copy); }
}
static int command(int n, char **w);
static int serve(void) {
  if (pipe(bell)) return 1;
  serving = true; signal(SIGPIPE, SIG_IGN); signal(SIGTERM, on_signal); signal(SIGINT, on_signal); int alls = walk_dir(shared_fd, "Projects", true); if (alls >= 0) close(alls); watch();
  for (int i = 0; i < nprojects; i++) { sync_all(projects[i]); show(projects[i]); } puts("{\"ready\":true}"); fflush(stdout);
  char *buf[2] = { 0 }; size_t have[2] = { 0 }; struct pollfd f[2] = { { 0, POLLIN, 0 }, { bell[0], POLLIN, 0 } }; struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); int64_t next = ns(t) / 1000000 + EVERY;
  while (!stop) {
    clock_gettime(CLOCK_MONOTONIC, &t); int64_t now = ns(t) / 1000000; bool dirty = false; for (int i = 0; i < nprojects; i++) dirty |= projects[i]->dirty; int wait = next > now ? next - now : 0; if (dirty && wait > 1500) wait = 1500;
    int r = poll(f, 2, wait); if (r < 0 && errno != EINTR) break;
    if (r == 0) { clock_gettime(CLOCK_MONOTONIC, &t); if (ns(t) / 1000000 >= next) { int64_t from = ns(t) / 1000000; for (int i = 0; i < nprojects; i++) sync_dir(projects[i], "", true); clock_gettime(CLOCK_MONOTONIC, &t); now = ns(t) / 1000000; next = now + (EVERY > 1000 && (now - from) * 300 > EVERY ? (now - from) * 300 : EVERY); } for (int i = 0; i < nprojects; i++) save(projects[i]); }
    for (int s = 0; r > 0 && s < 2; s++) {
      if (!(f[s].revents & (POLLIN | POLLHUP))) continue;
      char b[65536]; ssize_t got = read(f[s].fd, b, sizeof b); if (got <= 0) { if (s == 0) stop = 1; continue; }
      buf[s] = must(realloc(buf[s], have[s] + got + 1)); memcpy(buf[s] + have[s], b, got); have[s] += got; buf[s][have[s]] = 0; char *l = buf[s], *e;
      for (; (e = memchr(l, '\n', have[s] - (l - buf[s]))); l = e + 1) { *e = 0; if (s == 1) { if (l[0] && l[1] == '/') changed(l); continue; }
        char *w[8]; int n = 0; for (char *q = l; q && n < 8;) { w[n++] = q; q = strchr(q, '\t'); if (q) *q++ = 0; } for (int i = 0; i < n; i++) dec(w[i]); command(n, w); }
      have[s] -= l - buf[s]; memmove(buf[s], l, have[s]);
    }
    static char *last[256]; static int nlast;      // tell only what is new
    for (int i = 0; i < nprojects && i < 256; i++) { char *m = 0; size_t z; FILE *o = open_memstream(&m, &z); bool first = true; fprintf(o, "%s %d %s ", projects[i]->name, count(projects[i]->root), projects[i]->trouble ? projects[i]->trouble : ""); held_json(o, projects[i]->root, &first); allowed_json(o, projects[i]->root, &first); fclose(o); if (i >= nlast) { last[nlast++] = 0; } if (!projects[i]->told || !last[i] || strcmp(last[i], m)) show(projects[i]); free(last[i]); last[i] = m; }
  }
  for (int i = 0; i < nprojects; i++) save(projects[i]);
  return 0;
}
static int fail(const char *why) { if (serving) { printf("{\"error\":"); json(stdout, why); puts("}"); fflush(stdout); } else fprintf(stderr, "%s\n", why); return 1; }
static int command(int n, char **w) {
  const char *c = w[0], *why = 0; Project *p = 0;
  if (!strcmp(c, "add") && n > 1) { p = add(w[1], &why); if (!p) return fail(why); watch(); sync_all(p); show(p); if (serving) { printf("{\"added\":"); json(stdout, p->name); puts("}"); fflush(stdout); } return 0; }
  if (!strcmp(c, "list")) { for (int i = 0; i < nprojects; i++) { sync_all(projects[i]); show(projects[i]); } return 0; }
  if (!strcmp(c, "sync")) { for (int i = 0; i < nprojects; i++) if (n < 2 || !strcmp(w[1], projects[i]->name)) sync_all(projects[i]); return 0; }
  if (n < 2 || !(p = named(w[1]))) return fail("There is no such project");
  if (!strcmp(c, "remove")) { char *nm = must(strdup(p->name)); bool ok = forget(p); watch(); if (ok && serving) { printf("{\"removed\":"); json(stdout, nm); puts("}"); fflush(stdout); } free(nm); return ok ? 0 : fail("It could not be disconnected"); }
  if (!strcmp(c, "log")) { show_log(p); return 0; }
  if (!strcmp(c, "copy-again")) { int all = walk_dir(shared_fd, "Projects", true); if (all >= 0) { mkdirat(all, p->name, 0755); close(all); } drop_kids(p->root); p->dirty = true; sync_all(p); show(p); return 0; }
  if (n < 3) return fail("Something is missing after that");
  sync_all(p);      // what is held back, or waits for an answer, is found out anew each time
  if (!strcmp(c, "undo") || !strcmp(c, "undo-since")) { int r = undo_from(p, atoll(w[2]), c[4] != 0); if (r > 0) { show_log(p); return 0; } return fail(r ? "Not everything could be undone: some old versions are gone, or a folder is in the way" : "There is nothing to undo there"); }
  if (!strcmp(c, "share") || !strcmp(c, "unshare")) return share(p, w[2], *c == 's') ? 0 : fail("There is no such file");
  if (!strcmp(c, "apply")) return apply(p, w[2]) ? 0 : fail("Claude\xe2\x80\x99s version is not there any more");
  if (!strcmp(c, "delete")) { answer_delete(p, !strcmp(w[2], "yes")); show(p); return 0; }
  return fail("Unknown command");
}

int main(int n, char **a) {
  if (n < 4) { fputs("cage-sync STATE SHARED COMMAND ...\n", stderr); return 2; }
  umask(022); home = getenv("HOME") ? realpath(getenv("HOME"), 0) : 0; if (!home) home = must(strdup("/nonexistent")); me_path = strcmp(home, "/nonexistent") ? fmt("%s/", home) : 0; mkdir(a[1], 0700);
  state_fd = open(a[1], O_RDONLY | O_DIRECTORY | O_CLOEXEC); shared_path = realpath(a[2], 0); shared_fd = shared_path ? open(shared_path, O_RDONLY | O_DIRECTORY | O_CLOEXEC) : -1; if (state_fd < 0 || shared_fd < 0) { fprintf(stderr, "Cannot open %s\n", state_fd < 0 ? a[1] : a[2]); return 1; }
  if (!strcmp(a[3], "put")) return put_single(a + 4, n - 4);
  if (!strcmp(a[3], "take") && n == 6) return take_single(a[4], a[5]);
  int lock = openat(state_fd, ".lock", O_RDWR | O_CREAT | O_CLOEXEC, 0600); if (lock < 0 || flock(lock, LOCK_EX | LOCK_NB)) { fputs("A Claude Cage app is looking after your folders right now. Use the window of Claude Cage Native, or quit the app first.\n", stderr); return 4; }
  open_projects(); if (!strcmp(a[3], "serve")) return serve();
  int rc = command(n - 3, a + 3); for (int i = 0; i < nprojects; i++) save(projects[i]); return rc;
}
