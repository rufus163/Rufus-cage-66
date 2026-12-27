// cage-files: Claude works in your real files, through this. Runs on the Mac, never in the cage.
//
// The cage has a folder, /home/me. Whenever something in there looks, reads or writes, the cage's Linux asks the program that
// stands behind that folder (FUSE), over a pipe, and that program is this one. So there is no copy, the cage never holds your
// disk, and every single request can be answered with less than the truth or not at all:
//
//   never there    macOS's own folders (Library, Applications), settings (names with a dot in your home folder), photo and music
//                  libraries, Finder's leftovers: they say who you are, where your account is from and which Mac this is
//   locked         passwords, keys, files with this Mac's serial number in them: the name shows, what is inside does not, until you say so
//   blanked        the place a photo was taken; labels macOS puts on files; your account name in links
//   Claude's own   what differs between Linux and macOS (node_modules, .venv, ...), and what your Mac or your editor would run without
//                  asking: Claude has its own version of those, out of the way, and yours stays as it is
//
// Before a file of yours is changed or deleted, the version you had is kept (a clone, which takes no room at first), so
// everything can be undone. The cage can ask for anything at all, so no request is trusted: a path is put together here from
// names that were checked, and is never followed through a link.
//
//   cage-files STATE UID GID COMMAND...      COMMAND is the other end of the pipe (see desktop/macfiles/mac-files.c)
//   on stdin, one line each, words separated by tabs: log | undo ID | undo-since ID | share FILE | unshare FILE | apply FILE |
//   where N PATH | stay. News as JSON on stdout. Ends with its stdin; after `stay` it goes on until the cage stops or the next one comes.
#define _GNU_SOURCE
#define _DARWIN_C_SOURCE
#include <dirent.h>
#include <fcntl.h>
#include <limits.h>
#include <pthread.h>
#include <signal.h>
#include <spawn.h>
#include <stdint.h>
#include <sys/file.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <sys/time.h>
#include <sys/uio.h>
#include <sys/wait.h>
#include <time.h>
#ifdef __APPLE__
#include <CoreFoundation/CoreFoundation.h>
#include <IOKit/IOKitLib.h>
#include <sys/clonefile.h>
#include <sys/xattr.h>
#define ATIME st_atimespec
#define MTIME st_mtimespec
#define CTIME st_ctimespec
#else
#include <sys/syscall.h>
#define ATIME st_atim
#define MTIME st_mtim
#define CTIME st_ctim
#endif
#include "rules.h"
#include "util.h"

extern char **environ;
#define HERE "/home/me"                  // your home folder, as the cage calls it
#define CLOUD "iCloud Drive"
#define CLOUD_IS "Library/Mobile Documents/com~apple~CloudDocs"
#define KEEP_DAYS 30
#define KEEP_BYTES (20LL << 30)
#define AGAIN 600                        // seconds in which changes to one file count as one
#define SAY_MAX (1 << 20)                // the most that is read or written in one go
#define LOOK_MAX (32 << 20)              // files up to this size are looked into

static int home_fd, side_fd, kept_fd, state_fd; static char *home; static uid_t me; static gid_t mine;
static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER, voice = PTHREAD_MUTEX_INITIALIZER;      // everything kept in memory; stdout
static pid_t other;                      // the command at the other end of the pipe
static void over(void) { if (other > 0) kill(other, SIGTERM); _exit(0); }      // exit() would wait for whoever is reading stdin
static bool news;                        // the page in the app is out of date
static int64_t now_ms(void) { struct timeval t; gettimeofday(&t, 0); return (int64_t)t.tv_sec * 1000 + t.tv_usec / 1000; }
#define SAY(...) do { pthread_mutex_lock(&voice); __VA_ARGS__; putchar('\n'); fflush(stdout); pthread_mutex_unlock(&voice); } while (0)

// ---------- opening things without ever following a link ----------
static int open_at(int base, const char *rel, int flags, mode_t mode) {
  if (!*rel) rel = ".";
#ifdef __APPLE__
  return openat(base, rel, flags | O_NOFOLLOW_ANY | O_CLOEXEC, mode);
#else
  struct { uint64_t flags, mode, resolve; } how = { flags | O_CLOEXEC, flags & O_CREAT ? mode : 0, 0x04 | 0x08 }; return syscall(437, base, rel, &how, sizeof how);
#endif
}
#define BEYOND(n) (!*(n) || !strcmp(n, ".") || !strcmp(n, "..") || strchr(n, '/') || strlen(n) > 255)
typedef struct { int fd; const char *name; } At;
static At at(int base, const char *rel) {      // the folder it is in, opened, and its name. fd -1: errno says why
  const char *sl = strrchr(rel, '/'); char up[PATH_MAX]; if (!sl) return (At){ open_at(base, "", O_RDONLY | O_DIRECTORY, 0), rel };
  if ((size_t)(sl - rel) >= sizeof up) { errno = ENAMETOOLONG; return (At){ -1, 0 }; }
  memcpy(up, rel, sl - rel); up[sl - rel] = 0; return (At){ open_at(base, up, O_RDONLY | O_DIRECTORY, 0), sl + 1 };
}
static void done(int fd) { int e = errno; if (fd >= 0) close(fd); errno = e; }
static int look_at(int base, const char *rel, struct stat *st) { if (!*rel) return fstat(base, st); At a = at(base, rel); if (a.fd < 0) return -1; int r = fstatat(a.fd, a.name, st, AT_SYMLINK_NOFOLLOW); done(a.fd); return r; }
static bool make_dirs(int base, const char *rel) {      // the folders above REL
  char c[PATH_MAX]; snprintf(c, sizeof c, "%s", rel);
  for (char *p = c; (p = strchr(p, '/')); p++) { *p = 0; At a = at(base, c); if (a.fd < 0) return false; int r = mkdirat(a.fd, a.name, 0700); done(a.fd); if (r && errno != EEXIST) return false; *p = '/'; }
  return true;
}

// ---------- what may be seen ----------
enum { FREE, LOCKED, WAITS, OWN };       // yours; the name only; yours to read, and Claude's own when it is changed; only Claude's own
typedef struct { char *rel; const char *why; uint64_t ino; bool claude; } Word;      // a list of files
typedef struct { Word *w; int n, room; const char *file; } List;
static List held = { .file = "held" }, shared = { .file = "shared" }, own = { .file = "own" };      // held back; you said yes; written by Claude itself
static bool under(const char *rel, const char *top) { size_t n = strlen(top); return !strncasecmp(rel, top, n) && (!rel[n] || rel[n] == '/'); }
static Word *in_list(List *l, const char *rel) { for (int i = 0; i < l->n; i++) if (!strcasecmp(l->w[i].rel, rel)) return &l->w[i]; return 0; }
static void save(List *l) {
  char tmp[32]; snprintf(tmp, sizeof tmp, "%s.new", l->file); int fd = openat(state_fd, tmp, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0600); FILE *f = fd < 0 ? 0 : fdopen(fd, "w"); if (!f) return;
  for (int i = 0; i < l->n; i++) { char *r = enc(l->w[i].rel); fprintf(f, "%s\t%llu\t%d\t%s\n", r, (unsigned long long)l->w[i].ino, l->w[i].claude, l->w[i].why ? l->w[i].why : ""); free(r); }
  if (!fclose(f)) renameat(state_fd, tmp, state_fd, l->file);
}
static Word *add(List *l, const char *rel) { if (l->n == l->room) l->w = must(realloc(l->w, (l->room = l->room * 2 + 16) * sizeof *l->w)); l->w[l->n] = (Word){ .rel = must(strdup(rel)) }; return &l->w[l->n++]; }
static bool cut(List *l, const char *rel) { Word *w = in_list(l, rel); if (!w) return false; free(w->rel); *w = l->w[--l->n]; return true; }
static void load(List *l) {
  int fd = openat(state_fd, l->file, O_RDONLY | O_CLOEXEC); FILE *f = fd < 0 ? 0 : fdopen(fd, "r"); if (!f) return; char *line = 0; size_t room = 0;
  while (getline(&line, &room, f) > 0) { char *s = line, *w[4]; int n = 0; while (n < 4 && (w[n] = strsep(&s, "\t\n"))) n++; if (n < 4 || !*w[0]) continue; Word *x = add(l, dec(w[0])); x->ino = strtoull(w[1], 0, 10); x->claude = *w[2] == '1'; x->why = *w[3] ? must(strdup(w[3])) : 0; }
  free(line); fclose(f);
}
static void hold(const char *rel, const char *why, bool claude) {      // goes on the page, once
  pthread_mutex_lock(&lock); Word *w = in_list(&held, rel);
  if (!w || (claude && !w->claude)) { if (!w) { if (held.n > 2000) goto out; w = add(&held, rel); } w->why = why; w->claude = claude; save(&held); news = true; }
out: pthread_mutex_unlock(&lock);
}
static bool said_yes(const char *rel, bool itself) { bool y = false; pthread_mutex_lock(&lock); for (int i = 0; i < shared.n && !y; i++) y = itself ? !strcasecmp(rel, shared.w[i].rel) : under(rel, shared.w[i].rel); pthread_mutex_unlock(&lock); return y; }
static uint64_t as_left(const struct stat *s) { return (uint64_t)s->st_ino * 1099511628211ull ^ (uint64_t)s->MTIME.tv_sec * 1000003 ^ (uint64_t)s->MTIME.tv_nsec; }      // the same file, not changed since
static bool by_claude(const char *rel, uint64_t ino) { pthread_mutex_lock(&lock); Word *w = in_list(&own, rel); bool y = w && w->ino == ino; pthread_mutex_unlock(&lock); return y; }
static void mark_own(const char *rel, uint64_t ino) { pthread_mutex_lock(&lock); Word *w = in_list(&own, rel); if (!w || w->ino != ino) { if (!w) w = add(&own, rel); w->ino = ino; save(&own); } pthread_mutex_unlock(&lock); }

static void plain(const char *s, char *o, size_t room) {      // macOS takes .\u017f\u017fh for .ssh: the way it compares names, for the letters that matter here
  static const struct { const char *is, *as; } same[] = { { "\xc5\xbf", "s" }, { "\xe2\x84\xaa", "k" }, { "\xc3\x9f", "ss" }, { "\xe1\xba\x9e", "ss" }, { "\xef\xac\x80", "ff" }, { "\xef\xac\x81", "fi" }, { "\xef\xac\x82", "fl" }, { "\xef\xac\x83", "ffi" }, { "\xef\xac\x84", "ffl" }, { "\xef\xac\x85", "st" }, { "\xef\xac\x86", "st" },
    { "\xe2\x80\x8b", "" }, { "\xe2\x80\x8c", "" }, { "\xe2\x80\x8d", "" }, { "\xe2\x80\x8e", "" }, { "\xe2\x80\x8f", "" }, { "\xe2\x80\xaa", "" }, { "\xe2\x80\xab", "" }, { "\xe2\x80\xac", "" }, { "\xe2\x80\xad", "" }, { "\xe2\x80\xae", "" }, { "\xe2\x81\xa0", "" }, { "\xe2\x81\xaa", "" }, { "\xe2\x81\xab", "" }, { "\xe2\x81\xac", "" }, { "\xe2\x81\xad", "" }, { "\xe2\x81\xae", "" }, { "\xe2\x81\xaf", "" }, { "\xef\xbb\xbf", "" }, { 0, 0 } };
  size_t n = 0; while (*s && n + 4 < room) { int i = -1; if ((unsigned char)*s >= 0x80) for (i = 0; same[i].is && strncmp(s, same[i].is, strlen(same[i].is)); i++) {} if (i < 0 || !same[i].is) { o[n++] = *s++; continue; } for (const char *p = same[i].as; *p; ) o[n++] = *p++; s += strlen(same[i].is); }
  o[n] = 0;
}
// What a path is, for a file or for a folder of that name. UPTO: how much of it that is about, when it is about a folder above.
static int judge(const char *given, bool dir, const char **why, size_t *upto) {
  static const char *const libraries[] = { ".photoslibrary", ".migratedphotolibrary", ".aplibrary", ".photolibrary", ".musiclibrary", ".tvlibrary", ".imovielibrary", 0 };
  char rel[PATH_MAX * 2]; plain(given, rel, sizeof rel); bool git = false, hooks = false; const char *x; if (!why) why = &x; *why = 0; size_t g = 0, whole; if (!upto) upto = &whole;
  for (char *n = rel; n && *n; ) {
    char *e = strchr(n, '/'), keep = 0; bool d = e || dir; if (e) { keep = *e; *e = 0; } int r = FREE; size_t len = strcspn(given + g, "/"); *upto = g + len;
    bool top = n == rel || (n == rel + sizeof CLOUD && !strncasecmp(rel, CLOUD "/", sizeof CLOUD));
    if (top && *n == '.') r = OWN;
    else if (n == rel && (!strcasecmp(n, "Library") || !strcasecmp(n, "Applications"))) r = OWN;
    else if (d && (!strcasecmp(rel, "Music/Music") || !strcasecmp(rel, "Music/iTunes") || !strcasecmp(rel, "Movies/TV") || !strcasecmp(n, "Photo Booth Library"))) r = OWN;
    else if (git) { if (!d && (hooks || !strcasecmp(n, "config") || !strcasecmp(n, "config.worktree"))) { r = WAITS; *why = "your Mac could run what is in this by itself"; } }
    else switch (rule_why(rel, n, d, why)) { case LITTER: case APART: r = OWN; break; case SECRET: r = LOCKED; break; case RUNS: r = WAITS; break; }
    for (const char *const *l = libraries; !r && *l; l++) if (ends(n, *l)) r = OWN;
    if (!strcasecmp(n, ".git")) git = true; if (git && !strcasecmp(n, "hooks")) hooks = true;
    if (r == LOCKED || r == WAITS) { char part[PATH_MAX]; snprintf(part, sizeof part, "%.*s", (int)*upto, given); if (said_yes(part, r == WAITS)) r = FREE; }
    if (r) return r;
    if (e) *e = keep; n = e ? e + 1 : 0; g += len + 1;
  }
  return FREE;
}
static const char *real(const char *rel, char *b) {      // iCloud Drive is somewhere else
  if (!under(rel, CLOUD)) return rel;
  if (snprintf(b, PATH_MAX, "%s%s", CLOUD_IS, rel + sizeof CLOUD - 1) >= PATH_MAX) strcpy(b, "\1/\1"); return b;      // too long: there is no such thing
}

enum { YOURS, SIDE };                    // your home folder, and Claude's own versions: STATE/side
typedef struct { int side, rule; const char *why; struct stat st; } Spot;
static int base(int side) { return side == SIDE ? side_fd : home_fd; }
static int find(const char *rel, Spot *s) {      // 0, or why not. Something locked is found, so that its name shows
  char b[PATH_MAX]; *s = (Spot){ 0 }; if (!*rel) return fstat(home_fd, &s->st) ? errno : 0;
  const char *wf, *wd; size_t uf, ud, len = strlen(rel); int f = judge(rel, false, &wf, &uf), d = judge(rel, true, &wd, &ud);
  if (f || d) {
    if (!look_at(side_fd, rel, &s->st) && (s->rule = S_ISDIR(s->st.st_mode) ? d : f)) { s->side = SIDE; return 0; }
    if (f && f == d && uf < len) {       // below a folder of that kind
      if (f == OWN) return ENOENT;
      char top[PATH_MAX]; struct stat t; snprintf(top, sizeof top, "%.*s", (int)uf, rel); if (!look_at(side_fd, top, &t)) return ENOENT;
      if (look_at(home_fd, real(top, b), &t)) return errno;
      hold(top, wf, false); return EACCES;
    }
  }
  if (look_at(home_fd, real(rel, b), &s->st)) return errno;
  bool dir = S_ISDIR(s->st.st_mode); if (!dir && !S_ISREG(s->st.st_mode) && !S_ISLNK(s->st.st_mode)) return ENOENT;
  s->rule = dir ? d : f; s->why = dir ? wd : wf; s->side = YOURS; if (s->rule == OWN) return ENOENT;
  if (s->rule == LOCKED && !dir && by_claude(rel, as_left(&s->st))) s->rule = FREE;
  return 0;
}
static int refuse(const char *rel, Spot *s) { if (s->rule != LOCKED || s->side == SIDE) return 0; hold(rel, s->why, false); return EACCES; }
static int goes_to(const char *rel, bool dir) {      // where something new belongs
  const char *why; size_t upto; int r = judge(rel, dir, &why, &upto); bool above = upto < strlen(rel); if (r == FREE || (r == LOCKED && !dir && !above)) return YOURS;
  if (r != OWN) { char top[PATH_MAX]; snprintf(top, sizeof top, "%.*s", (int)upto, rel); hold(top, dir || above ? "Claude made this, and your Mac could run what is in it by itself" : why, true); }
  return SIDE;
}
static bool ready(int side, const char *rel) { return side == YOURS || make_dirs(side_fd, rel); }
static At where(int side, const char *rel) { static __thread char b[PATH_MAX]; return at(base(side), side == YOURS ? real(rel, b) : rel); }

// ---------- what is in a file ----------
typedef struct { uint32_t off, len; enum { ZERO, DIGITS, SUM } how; uint32_t sum; } Blank;      // by zeros; only the digits; a checksum that fits again
typedef struct Seen { uint64_t ino; int64_t mtime, size; const char *secret; Blank *b; int n; struct Seen *next; } Seen;
#define SEEN 4096
static Seen *seen[SEEN]; static int nseen;
static char *serials[3];                 // this Mac's, as they would stand in a file
static uint32_t num(const unsigned char *p, int n, bool big) { uint32_t v = 0; for (int i = 0; i < n; i++) v |= (uint32_t)p[big ? i : n - 1 - i] << (8 * (n - 1 - i)); return v; }
static void blank(Seen *s, size_t off, size_t len, int how, uint32_t sum) { if (!len || off > UINT32_MAX || s->n > 4000) return; s->b = must(realloc(s->b, (s->n + 1) * sizeof *s->b)); s->b[s->n++] = (Blank){ off, len, how, sum }; }
static void place_in(Seen *s, const unsigned char *b, size_t n, size_t t) {      // photo details start at T: blank the list with the place in it
  if (t + 8 > n) return; bool big = b[t] == 'M'; if (memcmp(b + t, big ? "MM\0*" : "II*\0", 4)) return;
  size_t d = t + (size_t)num(b + t + 4, 4, big); if (d + 2 > n) return; int c = num(b + d, 2, big);
  for (int i = 0; i < c && d + 2 + (size_t)(i + 1) * 12 <= n; i++) {
    const unsigned char *e = b + d + 2 + i * 12; if (num(e, 2, big) != 0x8825) continue;
    size_t g = t + (size_t)num(e + 8, 4, big); if (g + 2 > n) return; int m = num(b + g, 2, big); if (m > 64) return;
    static const int size[] = { 0, 1, 1, 2, 4, 8, 1, 1, 2, 4, 8, 4, 8 };
    for (int j = 0; j < m && g + 2 + (size_t)(j + 1) * 12 <= n; j++) { const unsigned char *x = b + g + 2 + j * 12; uint32_t type = num(x + 2, 2, big); uint64_t l = (uint64_t)num(x + 4, 4, big) * (type < 13 ? size[type] : 1), o = t + (uint64_t)num(x + 8, 4, big); if (l > 4 && o < n && l <= n - o) blank(s, o, l, ZERO, 0); }
    size_t l = 2 + (size_t)m * 12; if (g + l > n) l = n - g; blank(s, g, l, ZERO, 0);      // a list with nothing in it
  }
}
static void apply_blanks(const Seen *s, char *b, uint64_t off, size_t n) {
  for (int i = 0; i < s->n; i++) { uint64_t a = s->b[i].off, e = a + s->b[i].len; if (e <= off || a >= off + n) continue; if (a < off) a = off; if (e > off + n) e = off + n; for (uint64_t k = a - off; k < e - off; k++) if (s->b[i].how == ZERO) b[k] = 0; else if (s->b[i].how == SUM) b[k] = s->b[i].sum >> 8 * (3 - (k + off - s->b[i].off)); else if (isdigit((unsigned char)b[k])) b[k] = '0'; }
}
static void png_sums(Seen *s, const unsigned char *b, size_t n) {      // each part of a PNG has its checksum
  int had = s->n; for (size_t o = 8; o + 12 <= n; ) {
    size_t l = num(b + o, 4, true); if (l > n - o - 12) return; bool hit = false; for (int i = 0; i < had; i++) hit |= s->b[i].off < o + 8 + l && s->b[i].off + s->b[i].len > o + 8;
    if (hit) { char *c = must(malloc(l + 4)); memcpy(c, b + o + 4, l + 4); apply_blanks(s, c, o + 4, l + 4); uint32_t v = ~0u; for (size_t i = 0; i < l + 4; i++) { v ^= (unsigned char)c[i]; for (int k = 0; k < 8; k++) v = v >> 1 ^ (v & 1 ? 0xedb88320u : 0); } free(c); blank(s, o + 8 + l, 4, SUM, ~v); }
    o += l + 12;
  }
}
static void look_into(Seen *s, const char *name, const unsigned char *b, size_t n) {
  static const char *const photos[] = { ".jpg", ".jpeg", ".heic", ".heif", ".hif", ".tif", ".tiff", ".dng", ".webp", ".avif", ".png", ".jpe", 0 }; bool photo = false;
  for (const char *const *p = photos; *p && !photo; p++) photo = ends(name, *p);
  if (n > 12 && ((b[0] == 0xff && b[1] == 0xd8 && b[2] == 0xff) || !memcmp(b + 4, "ftyp", 4) || !memcmp(b, "\x89PNG", 4) || !memcmp(b, "II*\0", 4) || !memcmp(b, "MM\0*", 4) || !memcmp(b + 8, "WEBP", 4))) photo = true;
  if (photo) {
    place_in(s, b, n, 0); for (const unsigned char *p = b; n - (p - b) > 14 && (p = memmem(p, n - (p - b), "Exif\0\0", 6)); p += 6) place_in(s, b, n, p - b + 6);
    for (const unsigned char *p = b; (size_t)(p - b) + 13 < n && (p = memmem(p, n - (p - b) - 12, "eXIf", 4)); p += 4) place_in(s, b, n, p - b + 4); for (const unsigned char *p = b; (size_t)(p - b) + 13 < n && (p = memmem(p, n - (p - b) - 12, "EXIF", 4)); p += 4) place_in(s, b, n, p - b + 8);
    for (const unsigned char *p = b, *e = b + n; (p = memmem(p, e - p, "exif:GPS", 8)); ) { p += 8; while (p < e && isalnum(*p)) p++; const unsigned char *q = p; while (q < e && q - p < 200 && *q != '<' && !(*q == '"' && q - p > 1) && !(*q == '\'' && q - p > 1)) q++; blank(s, p - b, q - p, DIGITS, 0); }
    if (s->n && !memcmp(b, "\x89PNG", 4)) png_sums(s, b, n);
    return;
  }
  for (int i = 0; i < 3; i++) if (serials[i] && memmem(b, n, serials[i], strlen(serials[i]))) { s->secret = "This Mac\xe2\x80\x99s serial number is in it"; return; }
  if (memchr(b, 0, n < 8192 ? n : 8192)) return;      // not text
  s->secret = secret_in((const char *)b, n);
}
static bool see(int fd, const char *name, const struct stat *st, Seen *out) {      // remembered, until the file changes
  *out = (Seen){ 0 }; int64_t t = (int64_t)st->MTIME.tv_sec * 1000000000 + st->MTIME.tv_nsec; if (st->st_size < 16 || st->st_size > LOOK_MAX) return true;
  unsigned h = (st->st_ino * 2654435761u >> 7) % SEEN; pthread_mutex_lock(&lock);
  for (Seen *s = seen[h]; s; s = s->next) if (s->ino == st->st_ino && s->mtime == t && s->size == st->st_size) { *out = *s; pthread_mutex_unlock(&lock); return true; }
  pthread_mutex_unlock(&lock);
  size_t n = 0; ssize_t r; unsigned char *b = malloc(st->st_size + 1); if (!b) return false;
  while (n < (size_t)st->st_size && (r = pread(fd, b + n, st->st_size - n, n)) != 0) if (r > 0) n += r; else if (errno != EINTR) { free(b); return false; }
  b[n] = 0; Seen *s = must(calloc(1, sizeof *s)); s->ino = st->st_ino; s->mtime = t; s->size = st->st_size; look_into(s, name, b, n); free(b);
  pthread_mutex_lock(&lock); *out = *s; s->next = seen[h]; seen[h] = s;
  if (++nseen > 60000) for (int i = 0; i < SEEN; i++) for (Seen **p = &seen[i]; *p; ) { if ((*p)->n || *p == s) p = &(*p)->next; else { Seen *x = *p; *p = x->next; free(x); nseen--; } }      // a list of blanks stays: something may be reading with it
  pthread_mutex_unlock(&lock); return true;
}

// ---------- what was changed, and the versions kept for undo ----------
typedef struct { int64_t id; char what; char *rel, *from; } Entry;      // c changed, n new, d deleted, m moved
static Entry *entries; static int nentries, eroom;
typedef struct Touch { char *rel; int64_t when; uint64_t left; bool fresh, wait; struct Touch *next; } Touch;      // fresh: made by Claude just now; wait: not in the log yet; left: how Claude left it, so that a change of yours in between shows
static Touch *touches; static int64_t last_id;
static int64_t new_id(void) { pthread_mutex_lock(&lock); int64_t t = now_ms(); last_id = t > last_id ? t : last_id + 1; t = last_id; pthread_mutex_unlock(&lock); return t; }
static void write_down(int64_t id, char what, const char *rel, const char *from) {
  pthread_mutex_lock(&lock); if (nentries == eroom) entries = must(realloc(entries, (eroom = eroom * 2 + 64) * sizeof *entries));
  entries[nentries++] = (Entry){ id, what, must(strdup(rel)), from ? must(strdup(from)) : 0 }; char *r = enc(rel), *f = enc(from ? from : ""), *l = fmt("%lld\t%c\t%s\t%s\n", (long long)id, what, r, f);
  int fd = openat(state_fd, "log", O_WRONLY | O_CREAT | O_APPEND | O_CLOEXEC, 0600); if (fd >= 0) { if (!write_all(fd, l, strlen(l))) {} close(fd); } free(r); free(f); free(l); pthread_mutex_unlock(&lock);
  SAY(printf("{\"project\":\"My Mac\",\"change\":%lld}", (long long)id));
}
static bool quiet(const char *rel) { return under(rel, ".git") || strcasestr(rel, "/.git/") != 0; }      // Git keeps its own past
static Touch *touched(const char *rel) { for (Touch *t = touches; t; t = t->next) if (!strcmp(t->rel, rel)) return t; return 0; }
static void touch(const char *rel, bool fresh, bool wait) { Touch *t = touched(rel); if (!t) { t = must(calloc(1, sizeof *t)); t->rel = must(strdup(rel)); t->next = touches; touches = t; } t->when = now_ms(); t->fresh = fresh; t->wait = wait; }
static void left_as(const char *rel, const struct stat *st) { pthread_mutex_lock(&lock); Touch *t = touched(rel); if (t) t->left = as_left(st); pthread_mutex_unlock(&lock); }
static void untouch(const char *rel) { for (Touch **p = &touches; *p; ) if (under((*p)->rel, rel)) { Touch *t = *p; *p = t->next; free(t->rel); free(t); } else p = &(*p)->next; }
static bool copy_fd(int from, int to) { static __thread char b[65536]; off_t o = 0; ssize_t r; while ((r = pread(from, b, sizeof b, o)) != 0) { if (r < 0) { if (errno == EINTR) continue; return false; } if (!write_all(to, b, r)) return false; o += r; } return true; }
static bool dup_file(int dir, const char *name, int to, const char *as) {
  int in = openat(dir, name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC); if (in < 0) return false; struct stat st; bool ok = false;
#ifdef __APPLE__
  if (!fclonefileat(in, to, as, 0)) { close(in); return true; }
#endif
  int out = openat(to, as, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0600); if (out >= 0) { ok = copy_fd(in, out) && !fstat(in, &st); if (ok) { fchmod(out, st.st_mode & 0777); struct timespec t[2] = { st.ATIME, st.MTIME }; futimens(out, t); } close(out); if (!ok) unlinkat(to, as, 0); } close(in); return ok;
}
static bool keep(const char *rel, int dir, const char *name, bool gone) {      // before a file of yours is changed (or goes). false: then it is not touched at all
  if (quiet(rel) && !gone) return true;
  struct stat st; if (fstatat(dir, name, &st, AT_SYMLINK_NOFOLLOW)) return false;
  pthread_mutex_lock(&lock); Touch *t = touched(rel); if (t && t->left && t->left != as_left(&st)) { untouch(rel); t = 0; } bool fresh = t && t->fresh, again = t && now_ms() - t->when < AGAIN * 1000; if (t && !gone) t->when = now_ms(); if (gone && (fresh || again)) untouch(rel); pthread_mutex_unlock(&lock);
  if (gone && fresh) return !unlinkat(dir, name, 0);
  if (!gone && (fresh || again)) return true;
  int64_t id = new_id(); char nm[32]; snprintf(nm, sizeof nm, "%lld", (long long)id);
  if (gone) { if (renameat(dir, name, kept_fd, nm)) { if (errno != EXDEV || (S_ISREG(st.st_mode) && !dup_file(dir, name, kept_fd, nm)) || unlinkat(dir, name, 0)) return false; } }
  else if (S_ISREG(st.st_mode) && st.st_size && !dup_file(dir, name, kept_fd, nm)) return false;
  if (!gone) { pthread_mutex_lock(&lock); touch(rel, false, false); pthread_mutex_unlock(&lock); }
  write_down(id, gone ? 'd' : 'c', rel, 0); return true;
}
static void made(const char *rel) { pthread_mutex_lock(&lock); touch(rel, true, !quiet(rel)); pthread_mutex_unlock(&lock); }
static void moved(const char *from, const char *to, bool dir) {
  pthread_mutex_lock(&lock); Touch *t = touched(from); bool fresh = t && t->fresh, wait = t && t->wait; uint64_t left = t ? t->left : 0; Touch *o = touched(to); bool over = o && !o->fresh; size_t n = strlen(from);
  if (dir) for (Touch *x = touches; x; x = x->next) if (under(x->rel, from)) { char *r = fmt("%s%s", to, x->rel + n); free(x->rel); x->rel = r; }
  if (!dir) { untouch(from); if (fresh) touch(to, !over, !over && wait && !quiet(to)); if ((t = touched(to))) t->left = left; }
  for (int l = 0; l < 3; l++) { List *w = l == 0 ? &held : l == 1 ? &shared : &own; bool any = false; for (int i = 0; i < w->n; i++) if (under(w->w[i].rel, from)) { char *r = fmt("%s%s", to, w->w[i].rel + n); free(w->w[i].rel); w->w[i].rel = r; any = true; } if (any) { save(w); news = true; } }
  pthread_mutex_unlock(&lock); if (!fresh && !(quiet(from) && quiet(to))) write_down(new_id(), 'm', to, from);
}
static bool undo(Entry e) {
  At a = where(YOURS, e.rel); char nm[32], b[PATH_MAX]; snprintf(nm, sizeof nm, "%lld", (long long)e.id); struct stat now, old; bool ok = false, there = a.fd >= 0 && !fstatat(a.fd, a.name, &now, AT_SYMLINK_NOFOLLOW), have = !fstatat(kept_fd, nm, &old, AT_SYMLINK_NOFOLLOW);
  if (e.what == 'm') {      // back to its old name, where that is free
    struct stat x; if (!there || !look_at(home_fd, real(e.from, b), &x) || !make_dirs(home_fd, real(e.from, b))) goto out;
    At f = where(YOURS, e.from); ok = f.fd >= 0 && !renameat(a.fd, a.name, f.fd, f.name); done(f.fd); if (ok) write_down(new_id(), 'm', e.from, e.rel); goto out;
  }
  if (e.what == 'd' && !have) goto out;
  if (e.what == 'd' && S_ISDIR(old.st_mode)) { if (there || !make_dirs(home_fd, real(e.rel, b))) goto out; done(a.fd); a = where(YOURS, e.rel); ok = a.fd >= 0 && !renameat(kept_fd, nm, a.fd, a.name); goto out; }
  if (there && S_ISDIR(now.st_mode)) goto out;
  pthread_mutex_lock(&lock); untouch(e.rel); pthread_mutex_unlock(&lock);
  if (e.what == 'n') { ok = there && keep(e.rel, a.fd, a.name, true); goto out; }
  if (a.fd < 0) { if (!make_dirs(home_fd, real(e.rel, b))) goto out; a = where(YOURS, e.rel); if (a.fd < 0) goto out; }
  char tmp[64]; snprintf(tmp, sizeof tmp, ".cage-tmp-%s", nm);
  if (have && S_ISLNK(old.st_mode)) { char l[PATH_MAX]; ssize_t n = readlinkat(kept_fd, nm, l, sizeof l - 1); if (n < 0) goto out; l[n] = 0; if (symlinkat(l, a.fd, tmp)) goto out; }
  else if (have) { if (!dup_file(kept_fd, nm, a.fd, tmp)) goto out; } else { int z = openat(a.fd, tmp, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0644); if (z < 0) goto out; close(z); }      // it was empty
  if (there && !keep(e.rel, a.fd, a.name, false)) { unlinkat(a.fd, tmp, 0); goto out; }
  ok = !renameat(a.fd, tmp, a.fd, a.name); if (ok && !there) write_down(new_id(), 'n', e.rel, 0);
out: done(a.fd); return ok;
}
static void show_log(void) {
  pthread_mutex_lock(&lock); pthread_mutex_lock(&voice); printf("{\"log\":\"My Mac\",\"changes\":["); bool first = true;
  for (int i = nentries - 1, c = 0; i >= 0 && c < 300; i--, c++) {
    Entry *e = &entries[i]; printf("%s{\"id\":%lld,\"what\":\"%s\",\"file\":", first ? "" : ",", (long long)e->id, e->what == 'c' ? "changed" : e->what == 'n' ? "created" : e->what == 'd' ? "deleted" : "moved"); first = false;
    json(stdout, e->rel); if (e->from) { printf(",\"from\":"); json(stdout, e->from); } printf(",\"undo\":true}");
  }
  puts("]}"); fflush(stdout); pthread_mutex_unlock(&voice); pthread_mutex_unlock(&lock);
}
static void show(void) {
  pthread_mutex_lock(&lock); pthread_mutex_lock(&voice); printf("{\"project\":\"My Mac\",\"direct\":true,\"files\":0,\"path\":"); json(stdout, home); printf(",\"held\":[");
  for (int i = 0; i < held.n; i++) { printf("%s{\"file\":", i ? "," : ""); json(stdout, held.w[i].rel); printf(",\"why\":"); json(stdout, held.w[i].why ? held.w[i].why : ""); printf(",\"claude\":%s}", held.w[i].claude ? "true" : "false"); }
  printf("],\"shared\":["); for (int i = 0; i < shared.n; i++) { if (i) putchar(','); json(stdout, shared.w[i].rel); } puts("]}"); fflush(stdout); news = false; pthread_mutex_unlock(&voice); pthread_mutex_unlock(&lock);
}
static void remove_all(int at_, const char *name) {
  if (!unlinkat(at_, name, 0)) return; int d = openat(at_, name, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC); DIR *l = d < 0 ? 0 : fdopendir(d); struct dirent *e;
  while (l && (e = readdir(l))) if (strcmp(e->d_name, ".") && strcmp(e->d_name, "..")) remove_all(d, e->d_name);
  if (l) closedir(l); unlinkat(at_, name, AT_REMOVEDIR);
}
static int64_t total(int64_t *oldest) {      // how much is kept, leaving the last three days out of it
  int64_t sum = 0; *oldest = 0; int d = openat(kept_fd, ".", O_RDONLY | O_DIRECTORY | O_CLOEXEC); DIR *l = d < 0 ? 0 : fdopendir(d); struct dirent *e; struct stat st;
  while (l && (e = readdir(l))) { int64_t id = atoll(e->d_name); if (id <= 0 || fstatat(kept_fd, e->d_name, &st, AT_SYMLINK_NOFOLLOW)) continue; if (id < now_ms() - KEEP_DAYS * 86400000LL) { remove_all(kept_fd, e->d_name); continue; } sum += st.st_size; if (id < now_ms() - 3 * 86400000LL && (!*oldest || id < *oldest)) *oldest = id; }
  if (l) closedir(l); return sum;
}
static void tidy(void) {      // when starting: read the log, and let go of what is old
  int fd = openat(state_fd, "log", O_RDONLY | O_CLOEXEC); FILE *f = fd < 0 ? 0 : fdopen(fd, "r"); char *line = 0; size_t room = 0;
  while (f && getline(&line, &room, f) > 0) { char *s = line, *w[4]; int n = 0; while (n < 4 && (w[n] = strsep(&s, "\t\n"))) n++; if (n < 4) continue; int64_t id = atoll(w[0]); if (id < now_ms() - KEEP_DAYS * 86400000LL) continue; if (nentries == eroom) entries = must(realloc(entries, (eroom = eroom * 2 + 64) * sizeof *entries)); entries[nentries++] = (Entry){ id, *w[1], must(strdup(dec(w[2]))), *w[3] ? must(strdup(dec(w[3]))) : 0 }; if (id > last_id) last_id = id; }
  free(line); if (f) fclose(f); int64_t old, was = 0; while (total(&old) > KEEP_BYTES && old && old != was) { was = old; char nm[32]; snprintf(nm, sizeof nm, "%lld", (long long)old); remove_all(kept_fd, nm); }
}

// ---------- names the cage's Linux has asked about ----------
typedef struct Node { struct Node *up, *next; char *name; uint64_t id, refs; int kids; bool gone; } Node;
static Node **ids, **names; static uint64_t nids, idroom, idfree; static unsigned nnames, nroom;      // ids[0] unused, ids[1] is the folder itself
static unsigned hash(const Node *up, const char *s) { uint64_t h = 1469598103934665603ull ^ up->id; for (; *s; s++) h = (h ^ (unsigned char)*s) * 1099511628211ull; return h ^ h >> 32; }
static Node *node(uint64_t id) { return id && id < nids ? ids[id] : 0; }
static void put_in(Node *n) { unsigned h = hash(n->up, n->name) & (nroom - 1); n->next = names[h]; names[h] = n; nnames++; }
static void take_out(Node *n) { for (Node **p = &names[hash(n->up, n->name) & (nroom - 1)]; *p; p = &(*p)->next) if (*p == n) { *p = n->next; nnames--; return; } }
static Node *child(Node *up, const char *name) { for (Node *n = names[hash(up, name) & (nroom - 1)]; n; n = n->next) if (n->up == up && !strcmp(n->name, name)) return n; return 0; }
static Node *enter(Node *up, const char *name) {      // one more reference to it
  Node *n = child(up, name); if (n) { n->refs++; return n; }
  if (nnames >= nroom) { Node **old = names; unsigned was = nroom; names = must(calloc(nroom = was * 2, sizeof *names)); nnames = 0; for (unsigned i = 0; i < was; i++) for (Node *x = old[i], *y; x; x = y) { y = x->next; put_in(x); } free(old); }
  uint64_t id = 0; if (idfree) { id = idfree; idfree = (uint64_t)(uintptr_t)ids[id] >> 1; } else { if (nids == idroom) ids = must(realloc(ids, (idroom *= 2) * sizeof *ids)); id = nids++; }
  n = must(calloc(1, sizeof *n)); n->id = id; n->refs = 1; n->up = up; n->name = must(strdup(name)); up->kids++; ids[id] = n; put_in(n); return n;
}
static bool used(uint64_t id) { return id && id < nids && ids[id] && !((uintptr_t)ids[id] & 1); }
static void leave(Node *n, uint64_t refs) {
  n->refs = refs > n->refs ? 0 : n->refs - refs;
  while (n->id != 1 && !n->refs && !n->kids) { Node *up = n->up; if (!n->gone) take_out(n); up->kids--; ids[n->id] = (Node *)(uintptr_t)(idfree << 1 | 1); idfree = n->id; free(n->name); free(n); n = up; }
}
static int path(uint64_t id, const char *name, char *out) {      // "" is the home folder. 0, or why not
  char *w = out + PATH_MAX - 1; *w = 0; int e = 0; pthread_mutex_lock(&lock); Node *n = used(id) ? node(id) : 0;
  if (!n) e = ESTALE; else if (name && BEYOND(name)) e = EINVAL;
  const char *s = name; while (!e) {
    if (s) { size_t l = strlen(s); if ((size_t)(w - out) < l + 2) { e = ENAMETOOLONG; break; } if (*w) *--w = '/'; w -= l; memcpy(w, s, l); }
    if (n->id == 1) break; if (n->gone) { e = ENOENT; break; } s = n->name; n = n->up;
  }
  pthread_mutex_unlock(&lock); if (!e) memmove(out, w, strlen(w) + 1); return e;
}

// ---------- open files and folders ----------
typedef struct { char *name; struct stat st; } Item;
typedef struct { int fd, uses; bool dir, writes, side; _Atomic bool kept, wrote; char *rel; Seen seen; Item *item; int n; } Open;      // uses: requests busy with it, and one while it is open
static Open **opens; static uint64_t nopens;
static uint64_t open_new(Open o) { Open *p = must(malloc(sizeof *p)); *p = o; p->uses = 1; pthread_mutex_lock(&lock); uint64_t i = 1; while (i < nopens && opens[i]) i++; if (i >= nopens) { uint64_t was = nopens; opens = must(realloc(opens, (nopens = nopens * 2 + 64) * sizeof *opens)); memset(opens + was, 0, (nopens - was) * sizeof *opens); if (!was) i = 1; } opens[i] = p; pthread_mutex_unlock(&lock); return i; }
static __thread Open *using;             // by the request this thread is busy with
static Open *opened(uint64_t h, bool dir) { pthread_mutex_lock(&lock); Open *o = h && h < nopens ? opens[h] : 0; if (o && o->dir == dir && !using) { o->uses++; using = o; } else o = 0; pthread_mutex_unlock(&lock); return o; }
static void label(int fd, const char *rel, const char *name) {      // macOS looks at downloads and programs before they run for the first time
#ifdef __APPLE__
  unsigned char m[4] = { 0 }; bool prog = pread(fd, m, 4, 0) == 4 && program(name, m); if (!prog && !under(rel, "Downloads")) return;
  char q[64]; snprintf(q, sizeof q, "0081;%08lx;Claude Cage;", (long)time(0)); fsetxattr(fd, "com.apple.quarantine", q, strlen(q), 0, 0);
#else
  (void)fd; (void)rel; (void)name;
#endif
}
static void arrived(const char *rel, const struct stat *st) {      // something new in Downloads: the Dock should know
  const char *n = strrchr(rel, '/'); if (!n || !st->st_size || !under(rel, "Downloads") || strchr(rel, '/') != n || n[1] == '.' || ends(n, ".crdownload") || ends(n, ".part") || ends(n, ".tmp") || !strncmp(n + 1, "Unconfirmed ", 12)) return;
  SAY(printf("{\"saved\":"); char *p = fmt("%s/%s", home, rel); json(stdout, p); free(p); putchar('}'));
}

// ---------- the language of the pipe (linux/fuse.h, version 7.31) ----------
typedef struct { uint32_t len, op; uint64_t unique, node; uint32_t uid, gid, pid, pad; } In;
typedef struct { uint32_t len; int32_t error; uint64_t unique; } Out;
typedef struct { uint64_t ino, size, blocks, atime, mtime, ctime; uint32_t atimensec, mtimensec, ctimensec, mode, nlink, uid, gid, rdev, blksize, flags; } Attr;
typedef struct { uint64_t node, generation, entry_valid, attr_valid; uint32_t entry_nsec, attr_nsec; Attr attr; } EntryOut;
typedef struct { uint64_t valid; uint32_t nsec, pad; Attr attr; } AttrOut;
typedef struct { uint32_t valid, pad; uint64_t fh, size, owner, atime, mtime, ctime; uint32_t atimensec, mtimensec, ctimensec, mode, u4, uid, gid, u5; } SetIn;
typedef struct { uint64_t fh, offset; uint32_t size, rflags; uint64_t owner; uint32_t flags, pad; } RwIn;
enum { LOOKUP = 1, FORGET, GETATTR, SETATTR, READLINK, SYMLINK, MKNOD = 8, MKDIR, UNLINK, RMDIR, RENAME, LINK, OPEN, READ, WRITE, STATFS, RELEASE, FSYNC = 20, FLUSH = 25, INIT, OPENDIR, READDIR, RELEASEDIR, CREATE = 35, INTERRUPT, DESTROY = 38, BATCH_FORGET = 42, READDIRPLUS = 44, RENAME2 };
static int pipe_in, pipe_out; static pthread_mutex_t ears = PTHREAD_MUTEX_INITIALIZER, mouth = PTHREAD_MUTEX_INITIALIZER; static _Atomic bool minor_ok;
static int linux_errno(int e) {
#ifdef __APPLE__
  switch (e) { case EAGAIN: return 11; case EDEADLK: return 35; case ENAMETOOLONG: return 36; case ENOTEMPTY: return 39; case ELOOP: return 40; case ENOSYS: return 38; case EDQUOT: return 122; case ENOTSUP: case EOPNOTSUPP: return 95; case ESTALE: return 116; case ETIMEDOUT: return 110; case EOVERFLOW: return 75; case EILSEQ: return 84; }
  return e > 34 ? 5 : e;
#else
  return e;
#endif
}
static void answer(uint64_t unique, int e, const void *d, size_t n) {
  Out o = { sizeof o + (e ? 0 : n), e < 0 ? e : -linux_errno(e), unique }; struct iovec v[2] = { { &o, sizeof o }, { (void *)d, e ? 0 : n } }; pthread_mutex_lock(&mouth); int c = v[1].iov_len ? 2 : 1, i = 0;
  while (i < c) { ssize_t w = writev(pipe_out, v + i, c - i); if (w < 0) { if (errno == EINTR) continue; over(); } while (i < c && (size_t)w >= v[i].iov_len) w -= v[i++].iov_len; if (i < c) { v[i].iov_base = (char *)v[i].iov_base + w; v[i].iov_len -= w; } }
  pthread_mutex_unlock(&mouth);
}
static bool hear(void *to, size_t n) {
  static char b[65536]; static size_t from, have; char *p = to;
  while (n) {
    if (!have) { if (n >= sizeof b) { ssize_t r = read(pipe_in, p, n); if (r < 0 && errno == EINTR) continue; if (r <= 0) return false; p += r; n -= r; continue; } ssize_t r = read(pipe_in, b, sizeof b); if (r < 0 && errno == EINTR) continue; if (r <= 0) return false; from = 0; have = r; }
    size_t t = have < n ? have : n; memcpy(p, b + from, t); from += t; have -= t; p += t; n -= t;
  }
  return true;
}
static Attr attr_of(const struct stat *s) {
  Attr a = { .ino = s->st_ino, .size = s->st_size, .blocks = s->st_blocks, .atime = s->ATIME.tv_sec, .mtime = s->MTIME.tv_sec, .ctime = s->CTIME.tv_sec, .atimensec = s->ATIME.tv_nsec, .mtimensec = s->MTIME.tv_nsec, .ctimensec = s->CTIME.tv_nsec, .nlink = 1, .uid = me, .gid = mine, .blksize = 4096 };
  a.mode = (s->st_mode & 0777) | (S_ISDIR(s->st_mode) ? 0040000 : S_ISLNK(s->st_mode) ? 0120000 : 0100000); if (S_ISLNK(s->st_mode)) a.mode |= 0777; return a;
}
static int target(const char *rel, const Spot *s, char *out) {      // what a link says, without your account name in it
  At a = where(s->side, rel); if (a.fd < 0) return errno; char l[PATH_MAX]; ssize_t n = readlinkat(a.fd, a.name, l, sizeof l - 1); done(a.fd); if (n < 0) return errno; l[n] = 0;
  if (s->side == YOURS && under(l, home)) snprintf(out, PATH_MAX, HERE "%s", l + strlen(home)); else memcpy(out, l, n + 1); return 0;
}
static int may_point(const char *rel, const char *to, char *out) {      // a new link in your files: only to other files of yours that Claude sees too
  char full[PATH_MAX * 2], part[PATH_MAX], *save = 0; size_t n = 0; if (*to == '/') { if (strncmp(to, HERE, sizeof HERE - 1) || (to[sizeof HERE - 1] && to[sizeof HERE - 1] != '/')) return EPERM; snprintf(full, sizeof full, "%s", to + sizeof HERE - 1); if ((size_t)snprintf(out, PATH_MAX, "%s%s", home, full) >= PATH_MAX) return ENAMETOOLONG; }
  else { const char *sl = strrchr(rel, '/'); if ((size_t)snprintf(full, sizeof full, "%.*s/%s", sl ? (int)(sl - rel) : 0, rel, to) >= sizeof full) return ENAMETOOLONG; snprintf(out, PATH_MAX, "%s", to); }
  part[0] = 0; for (char *w = strtok_r(full, "/", &save); w; w = strtok_r(0, "/", &save)) { if (!strcmp(w, ".")) continue; if (!strcmp(w, "..")) { if (!n) return EPERM; while (n && part[n - 1] != '/') n--; if (n) n--; part[n] = 0; continue; } int l = snprintf(part + n, sizeof part - n, "%s%s", n ? "/" : "", w); if (l < 0 || (n += l) >= sizeof part) return ENAMETOOLONG; }
  return *part && (judge(part, true, 0, 0) || judge(part, false, 0, 0)) ? EPERM : 0;
}
static int good_for(const struct stat *st) {      // seconds Linux need not ask again. A file with two names, or that had them, can change by the other one
  static _Atomic uint64_t twins[4096]; _Atomic uint64_t *t = &twins[st->st_ino * 2654435761u % 4096]; if (!S_ISREG(st->st_mode)) return 1; if (st->st_nlink > 1) *t = st->st_ino; return *t != st->st_ino;
}
static void reply_entry(const In *q, const char *name, const struct stat *st, uint64_t fh, bool create) {
  struct { EntryOut e; uint64_t fh; uint32_t flags, pad; } r; memset(&r, 0, sizeof r); pthread_mutex_lock(&lock); Node *up = used(q->node) ? node(q->node) : 0; if (up) r.e.node = enter(up, name)->id; pthread_mutex_unlock(&lock); if (!up) { answer(q->unique, ESTALE, 0, 0); return; }
  r.e.entry_valid = 1; r.e.attr_valid = good_for(st); r.e.attr = attr_of(st); r.fh = fh; answer(q->unique, 0, &r, create ? sizeof r : sizeof r.e);
}
static bool change(const char *rel, int side) { if (side == SIDE) return true; At a = where(YOURS, rel); if (a.fd < 0) return false; bool ok = keep(rel, a.fd, a.name, false); done(a.fd); if (!ok && !errno) errno = EIO; return ok; }
static int copy_up(const char *rel, Spot *s) {      // your Mac runs what is in this by itself: from here on Claude has its own version
  if (!ready(SIDE, rel)) return errno; At f = where(YOURS, rel), t = where(SIDE, rel); bool ok = f.fd >= 0 && t.fd >= 0 && dup_file(f.fd, f.name, t.fd, t.name); int e = errno; done(f.fd); done(t.fd); if (!ok) return e ? e : EIO; hold(rel, s->why, true); s->side = SIDE; return 0;
}
static int open_file(const char *rel, Spot *s, uint32_t flags, Open *o) {      // Linux's flags
  int acc = flags & 3; bool write = acc != 0, trunc = flags & 01000, look = acc != 1; if (!S_ISREG(s->st.st_mode)) return S_ISDIR(s->st.st_mode) ? EISDIR : ELOOP; int e = refuse(rel, s); if (e) return e;
  if ((write || trunc) && s->rule == WAITS && s->side == YOURS && (e = copy_up(rel, s))) return e;
  if (trunc && s->side == YOURS && !change(rel, YOURS)) return errno;
  char b[PATH_MAX]; const char *r = s->side == YOURS ? real(rel, b) : rel; int fd = open_at(base(s->side), r, (acc == 0 ? O_RDONLY : O_RDWR) | O_NONBLOCK, 0); if (fd < 0 && acc == 1 && errno == EACCES) fd = open_at(base(s->side), r, O_WRONLY | O_NONBLOCK, 0); if (fd < 0) return errno;
  if (fstat(fd, &s->st) || !S_ISREG(s->st.st_mode)) { close(fd); return EACCES; }
  if (trunc && ftruncate(fd, 0)) { e = errno; close(fd); return e; }
  *o = (Open){ .fd = fd, .writes = write, .kept = trunc, .wrote = trunc, .side = s->side == SIDE, .rel = must(strdup(rel)) };
  if (look && !trunc && s->side == YOURS && !quiet(rel)) {
    if (!see(fd, rel, &s->st, &o->seen)) { close(fd); free(o->rel); return EIO; }
    if (o->seen.secret && !said_yes(rel, false) && !by_claude(rel, as_left(&s->st))) { hold(rel, o->seen.secret, false); close(fd); free(o->rel); return EACCES; }
  }
  return 0;
}
static void close_file(Open *o) {
  struct stat st; if (o->wrote && !o->side && !fstat(o->fd, &st)) {
    const char *n = strrchr(o->rel, '/'); label(o->fd, o->rel, n ? n + 1 : o->rel); const char *why; Seen s = { 0 }; if (!quiet(o->rel)) see(o->fd, o->rel, &st, &s);
    left_as(o->rel, &st); if (s.secret || judge(o->rel, false, &why, 0) == LOCKED) mark_own(o->rel, as_left(&st));      // Claude wrote it, so it may read it again
    arrived(o->rel, &st);
  }
  close(o->fd); free(o->rel);
}
static void let_go(Open *o) {
  pthread_mutex_lock(&lock); bool last = !--o->uses; pthread_mutex_unlock(&lock); if (!last) return;
  if (o->dir) { for (int i = 0; i < o->n; i++) free(o->item[i].name); free(o->item); } else close_file(o); free(o);
}
static int list_into(const char *rel, int side, Open *o) {      // names and what they are, as the cage may see them
  char b[PATH_MAX], p[PATH_MAX]; int fd = open_at(base(side), side == YOURS ? real(rel, b) : rel, O_RDONLY | O_DIRECTORY, 0); if (fd < 0) return errno; DIR *d = fdopendir(fd); if (!d) { close(fd); return errno; } struct dirent *e;
  while (errno = 0, (e = readdir(d))) {
    if (BEYOND(e->d_name)) continue; struct stat st; if (fstatat(fd, e->d_name, &st, AT_SYMLINK_NOFOLLOW)) continue; bool dir = S_ISDIR(st.st_mode); if (!dir && !S_ISREG(st.st_mode) && !S_ISLNK(st.st_mode)) continue;
    if (snprintf(p, sizeof p, "%s%s%s", rel, *rel ? "/" : "", e->d_name) >= PATH_MAX) continue; int r = judge(p, dir, 0, 0); if (side == YOURS ? r == OWN : r == FREE) continue;
    if (side == SIDE) { int i = 0; while (i < o->n && strcmp(o->item[i].name, e->d_name)) i++; if (i < o->n) { o->item[i].st = st; continue; } }
    if (!(o->n & 63)) o->item = must(realloc(o->item, (o->n + 64) * sizeof *o->item)); o->item[o->n++] = (Item){ must(strdup(e->d_name)), st };
  }
  int err = errno; closedir(d); return err;
}
static int remove_dir(const char *rel, const Spot *s) {
  Open left = { 0 }; int e = 0; if (s->side == YOURS) { struct stat st; if (!look_at(side_fd, rel, &st) && S_ISDIR(st.st_mode)) e = list_into(rel, SIDE, &left); if (!e && left.n) e = ENOTEMPTY; for (int i = 0; i < left.n; i++) free(left.item[i].name); free(left.item); if (e) return e; }
  At a = where(s->side, rel); if (a.fd < 0) return errno; pthread_mutex_lock(&lock); Touch *t = touched(rel); bool fresh = t && t->fresh; pthread_mutex_unlock(&lock);
  if (s->side == SIDE || fresh) e = unlinkat(a.fd, a.name, AT_REMOVEDIR) ? errno : 0;
  if (s->side == YOURS && (!fresh || e == ENOTEMPTY || e == EEXIST)) {      // it is kept, with what Claude does not see and would miss, such as Finder's leftovers
    int d = openat(a.fd, a.name, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC); DIR *l = d < 0 ? 0 : fdopendir(d); struct dirent *x; bool only = l != 0; e = l ? ENOTEMPTY : errno;
    while (only && (x = readdir(l))) { struct stat st; if (!strcmp(x->d_name, ".") || !strcmp(x->d_name, "..")) continue; char q[PATH_MAX]; only = snprintf(q, sizeof q, "%s/%s", rel, x->d_name) < PATH_MAX && !fstatat(d, x->d_name, &st, AT_SYMLINK_NOFOLLOW) && judge(q, S_ISDIR(st.st_mode), 0, 0) == OWN; }
    if (only) { int64_t id = new_id(); char nm[32]; snprintf(nm, sizeof nm, "%lld", (long long)id); e = renameat(a.fd, a.name, kept_fd, nm) ? errno : 0; if (!e) write_down(id, 'd', rel, 0); else if (e == EXDEV) e = unlinkat(a.fd, a.name, AT_REMOVEDIR) ? errno : 0; } if (l) closedir(l);
  }
  done(a.fd); if (!e) { if (s->side == YOURS) { At w = where(SIDE, rel); if (w.fd >= 0) { unlinkat(w.fd, w.name, AT_REMOVEDIR); done(w.fd); } } pthread_mutex_lock(&lock); untouch(rel); pthread_mutex_unlock(&lock); } return e;
}
static bool runs_below(const char *rel) { static const char *const x[] = { "x", "settings", "hooks/x", "config", 0 }; char p[PATH_MAX + 16]; for (const char *const *n = x; *n; n++) { if (snprintf(p, sizeof p, "%s/%s", rel, *n) >= PATH_MAX) return true; if (judge(p, false, 0, 0)) return true; } return false; }
static int rename_it(const char *from, const char *to, uint32_t flags) {
  Spot a, b; int e = find(from, &a); if (e || (e = refuse(from, &a))) return e; bool dir = S_ISDIR(a.st.st_mode), there = !(e = find(to, &b)); if (e && e != ENOENT) return e; if (flags & ~1u) return EINVAL; if (there && (flags & 1)) return EEXIST; if (there && (e = refuse(to, &b))) return e;
  int side = there && b.side == SIDE ? SIDE : goes_to(to, dir); if (dir && (side != a.side || (side == YOURS && runs_below(to) && !runs_below(from)))) return EXDEV;      // then it is copied file by file, and each is looked at
  if (!ready(side, to)) return errno; At f = where(a.side, from), t = where(side, to); e = f.fd < 0 || t.fd < 0 ? errno : 0;
  bool same = there && a.st.st_ino == b.st.st_ino && a.st.st_dev == b.st.st_dev;
  if (!e && there && !same && b.side == YOURS && side == YOURS && !S_ISDIR(b.st.st_mode) && !keep(to, t.fd, t.name, false)) e = errno ? errno : EIO;
  if (!e && a.side == YOURS && side == SIDE && !keep(from, f.fd, f.name, false)) e = errno ? errno : EIO;
  if (!e && renameat(f.fd, f.name, t.fd, t.name)) e = errno;
  if (!e && side == YOURS && !dir) { int x = openat(t.fd, t.name, O_RDONLY | O_NOFOLLOW | O_NONBLOCK | O_CLOEXEC); if (x >= 0) { if (!same) label(x, to, t.name); close(x); } if (judge(to, false, 0, 0) == LOCKED || by_claude(from, as_left(&a.st))) mark_own(to, as_left(&a.st)); }
  done(f.fd); done(t.fd); if (e) return e;
  if (dir && side == YOURS) { struct stat st; if (!look_at(side_fd, from, &st) && ready(SIDE, to)) { At x = where(SIDE, from); At y = where(SIDE, to); if (x.fd >= 0 && y.fd >= 0) renameat(x.fd, x.name, y.fd, y.name); done(x.fd); done(y.fd); } }
  if (a.side == YOURS && side == YOURS) moved(from, to, dir); else if (side == YOURS) made(to); if (side == YOURS && !dir) arrived(to, &a.st); return 0;
}
static size_t pack(char *b, size_t room, size_t n, bool plus, uint64_t dir, uint64_t off, const char *name, const struct stat *st) {      // one line of a listing
  size_t l = strlen(name), need = (24 + l + 7) / 8 * 8 + (plus ? sizeof(EntryOut) : 0); if (n + need > room) return 0; memset(b + n, 0, need); char *p = b + n;
  if (plus) { EntryOut *e = (EntryOut *)p; if (strcmp(name, ".") && strcmp(name, "..")) { pthread_mutex_lock(&lock); Node *up = used(dir) ? node(dir) : 0; if (up) e->node = enter(up, name)->id; pthread_mutex_unlock(&lock); e->entry_valid = 1; e->attr_valid = good_for(st); e->attr = attr_of(st); } p += sizeof *e; }
  uint32_t kind = S_ISDIR(st->st_mode) ? 4 : S_ISLNK(st->st_mode) ? 10 : 8, nl = l; uint64_t ino = st->st_ino; memcpy(p, &ino, 8); memcpy(p + 8, &off, 8); memcpy(p + 16, &nl, 4); memcpy(p + 20, &kind, 4); memcpy(p + 24, name, l); return need;
}

static void serve_one(const In *q, char *d, size_t n, char *out) {      // D: what follows the header, N bytes, with a zero after it
  static __thread char p[PATH_MAX], p2[PATH_MAX], b[PATH_MAX]; Spot s; int e = 0; const uint32_t *w = (const uint32_t *)d; const uint64_t *w8 = (const uint64_t *)d;
#define NEED(x) if (n < (x)) { answer(q->unique, EINVAL, 0, 0); return; }
#define FAIL(x) do { answer(q->unique, (x), 0, 0); return; } while (0)
#define PATH(id, name, to) if ((e = path(id, name, to))) FAIL(e)
  switch (q->op) {
  case INIT: {
    NEED(16); struct { uint32_t major, minor, ahead, flags; uint16_t bg, jam; uint32_t max_write, gran; uint16_t pages, align; uint32_t rest[8]; } r = { 7, 31, w[2], 0, 64, 48, SAY_MAX, 1, 256, 0, { 0 } };
    r.flags = w[3] & (1u << 0 | 1u << 3 | 1u << 5 | 1u << 12 | 1u << 13 | 1u << 14 | 1u << 18 | 1u << 22); if (w[0] != 7 || w[1] < 31) { fputs("The cage's Linux is too old for this\n", stderr); FAIL(EPROTO); }
    minor_ok = true; answer(q->unique, 0, &r, 64); SAY(printf("{\"mounted\":\"" HERE "\"}")); return;
  }
  case FORGET: if (n >= 8) { pthread_mutex_lock(&lock); if (used(q->node)) leave(node(q->node), w8[0]); pthread_mutex_unlock(&lock); } return;
  case BATCH_FORGET: pthread_mutex_lock(&lock); for (uint32_t i = 0; n >= 8 && i < w[0] && 8 + (size_t)(i + 1) * 16 <= n; i++) if (used(w8[1 + i * 2])) leave(node(w8[1 + i * 2]), w8[2 + i * 2]); pthread_mutex_unlock(&lock); return;
  case INTERRUPT: return;
  case DESTROY: answer(q->unique, 0, 0, 0); over(); return;
  case LOOKUP:
    PATH(q->node, d, p); if ((e = find(p, &s))) { if (e == ENOENT || e == ENOTDIR) { EntryOut none = { .entry_valid = 1 }; answer(q->unique, 0, &none, sizeof none); return; } FAIL(e); }
    reply_entry(q, d, &s.st, 0, false); return;
  case GETATTR: {
    NEED(16); AttrOut r = { 0 }; Open *o = w[0] & 1 ? opened(w8[1], false) : 0; if (o) { if (fstat(o->fd, &s.st)) FAIL(errno); } else { PATH(q->node, 0, p); if ((e = find(p, &s))) FAIL(e); } r.valid = good_for(&s.st); r.attr = attr_of(&s.st); answer(q->unique, 0, &r, sizeof r); return;
  }
  case SETATTR: {
    NEED(sizeof(SetIn)); SetIn in; memcpy(&in, d, sizeof in); if ((in.valid & 2 && in.uid != me) || (in.valid & 4 && in.gid != mine)) FAIL(EPERM);
    Open *o = in.valid & 64 ? opened(in.fh, false) : 0; struct timespec t[2] = { { 0, UTIME_OMIT }, { 0, UTIME_OMIT } }; if (in.valid & 16) t[0] = in.valid & 128 ? (struct timespec){ 0, UTIME_NOW } : (struct timespec){ in.atime, in.atimensec % 1000000000 }; if (in.valid & 32) t[1] = in.valid & 256 ? (struct timespec){ 0, UTIME_NOW } : (struct timespec){ in.mtime, in.mtimensec % 1000000000 };
    if (o) {
      if (in.valid & 8) { if (!o->writes) FAIL(EINVAL); if (!o->kept && !change(o->rel, o->side)) FAIL(errno); o->kept = o->wrote = true; if (ftruncate(o->fd, in.size)) FAIL(errno); }
      if ((in.valid & 1 && fchmod(o->fd, in.mode & 0777)) || (in.valid & 48 && futimens(o->fd, t)) || fstat(o->fd, &s.st)) FAIL(errno); if (in.valid & 48 && !o->side) left_as(o->rel, &s.st);
    } else {
      PATH(q->node, 0, p); if ((e = find(p, &s))) FAIL(e); if (s.side == YOURS && !*p) FAIL(EPERM); if (in.valid & 0x1ff && (e = refuse(p, &s))) FAIL(e); if (in.valid & (1 | 8) && s.rule == WAITS && s.side == YOURS && S_ISREG(s.st.st_mode) && (e = copy_up(p, &s))) FAIL(e);
      if (in.valid & 8) { if (!S_ISREG(s.st.st_mode)) FAIL(EISDIR); if (!change(p, s.side)) FAIL(errno); int fd = open_at(base(s.side), s.side == YOURS ? real(p, b) : p, O_WRONLY | O_NONBLOCK, 0); if (fd < 0) FAIL(errno); e = ftruncate(fd, in.size) ? errno : 0; close(fd); if (e) FAIL(e); }
      bool his = s.side == YOURS && by_claude(p, as_left(&s.st)); At a = where(s.side, p); if (a.fd < 0) FAIL(errno); if ((in.valid & 1 && !S_ISLNK(s.st.st_mode) && fchmodat(a.fd, a.name, in.mode & 0777, AT_SYMLINK_NOFOLLOW)) || (in.valid & 48 && utimensat(a.fd, a.name, t, AT_SYMLINK_NOFOLLOW)) || fstatat(a.fd, a.name, &s.st, AT_SYMLINK_NOFOLLOW)) e = errno; done(a.fd); if (e) FAIL(e); if (s.side == YOURS && in.valid & 56) left_as(p, &s.st); if (his) mark_own(p, as_left(&s.st));
    }
    AttrOut r = { .valid = good_for(&s.st), .attr = attr_of(&s.st) }; answer(q->unique, 0, &r, sizeof r); return;
  }
  case READLINK: PATH(q->node, 0, p); if ((e = find(p, &s))) FAIL(e); if ((e = refuse(p, &s)) || (e = target(p, &s, p2))) FAIL(e); answer(q->unique, 0, p2, strlen(p2)); return;
  case SYMLINK: {
    size_t l = strlen(d) + 1; NEED(l + 1); const char *to = d + l; PATH(q->node, d, p); if (!find(p, &s)) FAIL(EEXIST); int side = goes_to(p, false); if (side == YOURS) { if ((e = may_point(p, to, p2))) FAIL(e); } else snprintf(p2, sizeof p2, "%s", to);
    if (!ready(side, p)) FAIL(errno); At a = where(side, p); if (a.fd < 0) FAIL(errno); e = symlinkat(p2, a.fd, a.name) || fstatat(a.fd, a.name, &s.st, AT_SYMLINK_NOFOLLOW) ? errno : 0; done(a.fd); if (e) FAIL(e); if (side == YOURS) made(p); reply_entry(q, d, &s.st, 0, false); return;
  }
  case MKDIR: {
    NEED(9); PATH(q->node, d + 8, p); e = find(p, &s); if (!e) FAIL(EEXIST); if (e != ENOENT) FAIL(e); int side = goes_to(p, true); if (!ready(side, p)) FAIL(errno); At a = where(side, p); if (a.fd < 0) FAIL(errno);
    e = mkdirat(a.fd, a.name, (w[0] & 0755) | 0700) || fstatat(a.fd, a.name, &s.st, AT_SYMLINK_NOFOLLOW) ? errno : 0; done(a.fd); if (e) FAIL(e); if (side == YOURS) { pthread_mutex_lock(&lock); touch(p, true, false); pthread_mutex_unlock(&lock); } reply_entry(q, d + 8, &s.st, 0, false); return;
  }
  case MKNOD: case CREATE: {
    NEED(17); bool create = q->op == CREATE; uint32_t mode = (create ? w[1] : w[0]) & ~022u, flags = create ? w[0] : 0200; if ((mode & 0170000) && (mode & 0170000) != 0100000) FAIL(EPERM); PATH(q->node, d + 16, p); Open o = { 0 }; e = find(p, &s); if (e && e != ENOENT) FAIL(e);
    if (!e) { if (flags & 0200) FAIL(EEXIST); if ((e = open_file(p, &s, flags, &o))) FAIL(e); }
    else {
      int side = goes_to(p, false); if (!ready(side, p)) FAIL(errno); int fd = open_at(base(side), side == YOURS ? real(p, b) : p, O_RDWR | O_CREAT | O_EXCL, (mode & 0777) | 0600); if (fd < 0) FAIL(errno);
      if (mode & 0111 || (mode & 0777) != 0644) fchmod(fd, mode & 0777); if (fstat(fd, &s.st)) { e = errno; close(fd); FAIL(e); } if (side == YOURS) made(p); o = (Open){ .fd = fd, .writes = true, .kept = true, .wrote = true, .side = side == SIDE, .rel = must(strdup(p)) };
    }
    if (!create) close_file(&o); reply_entry(q, d + 16, &s.st, create ? open_new(o) : 0, create); return;
  }
  case UNLINK: {
    PATH(q->node, d, p); if ((e = find(p, &s)) || (e = refuse(p, &s))) FAIL(e); if (S_ISDIR(s.st.st_mode)) FAIL(EISDIR); At a = where(s.side, p); if (a.fd < 0) FAIL(errno); errno = 0; bool ok = s.side == SIDE ? !unlinkat(a.fd, a.name, 0) : keep(p, a.fd, a.name, true); e = ok ? 0 : errno ? errno : EIO; done(a.fd); if (e) FAIL(e);
    pthread_mutex_lock(&lock); if (s.side == SIDE && cut(&held, p)) { save(&held); news = true; } if (cut(&own, p)) save(&own); goto left;
  }
  case RMDIR: PATH(q->node, d, p); if ((e = find(p, &s)) || (e = refuse(p, &s))) FAIL(e); if (!S_ISDIR(s.st.st_mode)) FAIL(ENOTDIR); if ((e = remove_dir(p, &s))) FAIL(e); pthread_mutex_lock(&lock); if (s.side == SIDE && cut(&held, p)) { save(&held); news = true; }
  left: { Node *up = used(q->node) ? node(q->node) : 0, *x = up ? child(up, d) : 0; if (x) { take_out(x); x->gone = true; } pthread_mutex_unlock(&lock); answer(q->unique, 0, 0, 0); return; }
  case RENAME: case RENAME2: {
    size_t h = q->op == RENAME ? 8 : 16; NEED(h + 4); char *from = d + h, *to = from + strlen(from) + 1; if (to >= d + n) FAIL(EINVAL); PATH(q->node, from, p); PATH(w8[0], to, p2); if ((e = rename_it(p, p2, h == 16 ? w[2] : 0))) FAIL(e);
    pthread_mutex_lock(&lock); Node *u1 = used(q->node) ? node(q->node) : 0, *u2 = used(w8[0]) ? node(w8[0]) : 0, *x = u1 ? child(u1, from) : 0, *y = u2 ? child(u2, to) : 0;
    if (x && u2 && x != y) { bool loop = false; for (Node *z = u2; z->id != 1; z = z->up) loop |= z == x; if (!loop) { if (y) { take_out(y); y->gone = true; } take_out(x); free(x->name); x->name = must(strdup(to)); u2->kids++; Node *was = x->up; x->up = u2; put_in(x); was->kids--; leave(was, 0); } } pthread_mutex_unlock(&lock);
    answer(q->unique, 0, 0, 0); return;
  }
  case LINK: FAIL(EPERM);                // a second name for a file: Linux could not know when it changes by the other one. Programs copy it then
  case OPEN: {
    NEED(8); Open o; PATH(q->node, 0, p); if ((e = find(p, &s)) || (e = open_file(p, &s, w[0], &o))) FAIL(e); struct { uint64_t fh; uint32_t flags, pad; } r = { open_new(o), good_for(&s.st) ? 2 : 0, 0 }; answer(q->unique, 0, &r, sizeof r); return;      // 2: what was read before is still good
  }
  case READ: {
    NEED(sizeof(RwIn)); RwIn in; memcpy(&in, d, sizeof in); Open *o = opened(in.fh, false); if (!o) FAIL(EBADF); size_t want = in.size > SAY_MAX ? SAY_MAX : in.size, got = 0; ssize_t r;
    while (got < want && (r = pread(o->fd, out + got, want - got, in.offset + got)) != 0) if (r > 0) got += r; else if (errno != EINTR) FAIL(errno);
    if (o->seen.n) apply_blanks(&o->seen, out, in.offset, got); answer(q->unique, 0, out, got); return;
  }
  case WRITE: {
    NEED(sizeof(RwIn)); RwIn in; memcpy(&in, d, sizeof in); if (in.size > n - sizeof in) FAIL(EINVAL); Open *o = opened(in.fh, false); if (!o || !o->writes) FAIL(EBADF); if (!o->kept && !change(o->rel, o->side)) FAIL(errno); o->kept = o->wrote = true;
    size_t put = 0; ssize_t r; while (put < in.size) if ((r = pwrite(o->fd, d + sizeof in + put, in.size - put, in.offset + put)) >= 0) put += r; else if (errno != EINTR) { if (put) break; FAIL(errno); } uint32_t a[2] = { put, 0 }; answer(q->unique, 0, a, 8); return;
  }
  case STATFS: {      // how much room there is, not how big your disk is
    struct statvfs v; if (fstatvfs(home_fd, &v)) FAIL(errno); struct { uint64_t blocks, bfree, bavail, files, ffree; uint32_t bsize, namelen, frsize, pad, spare[6]; } r = { .bsize = 4096, .frsize = 4096, .namelen = 255, .files = 1 << 30, .ffree = 1 << 29 };
    r.bfree = r.bavail = (uint64_t)v.f_bavail * v.f_frsize / 4096 >> 18 << 18; r.blocks = 1ull << 28; while (r.blocks < r.bfree * 2) r.blocks *= 2; answer(q->unique, 0, &r, sizeof r); return;
  }
  case RELEASE: case RELEASEDIR: {
    NEED(8); Open *o = opened(w8[0], q->op == RELEASEDIR); if (!o) FAIL(EBADF); pthread_mutex_lock(&lock); bool mine_ = opens[w8[0]] == o; if (mine_) { opens[w8[0]] = 0; o->uses--; } pthread_mutex_unlock(&lock); using = 0; let_go(o); answer(q->unique, 0, 0, 0); return;
  }
  case FSYNC: { NEED(8); Open *o = opened(w8[0], false); if (!o) FAIL(EBADF); answer(q->unique, fsync(o->fd) ? errno : 0, 0, 0); return; }
  case OPENDIR: {
    PATH(q->node, 0, p); if ((e = find(p, &s)) || (e = refuse(p, &s))) FAIL(e); if (!S_ISDIR(s.st.st_mode)) FAIL(ENOTDIR); Open o = { .fd = -1, .dir = true }; if (s.side == YOURS && (e = list_into(p, YOURS, &o))) FAIL(e); e = list_into(p, SIDE, &o); if (e && s.side == SIDE) FAIL(e);
    struct stat st; if (!*p && !look_at(home_fd, CLOUD_IS, &st)) { if (!(o.n & 63)) o.item = must(realloc(o.item, (o.n + 64) * sizeof *o.item)); o.item[o.n++] = (Item){ must(strdup(CLOUD)), st }; }
    struct { uint64_t fh; uint32_t flags, pad; } r = { open_new(o), 0, 0 }; answer(q->unique, 0, &r, sizeof r); return;
  }
  case READDIR: case READDIRPLUS: {
    NEED(sizeof(RwIn)); RwIn in; memcpy(&in, d, sizeof in); Open *o = opened(in.fh, true); if (!o) FAIL(EBADF); size_t room = in.size > SAY_MAX ? SAY_MAX : in.size, have = 0, more; struct stat dot = { .st_mode = S_IFDIR, .st_ino = 1 };
    for (uint64_t i = in.offset; i < (uint64_t)o->n + 2; i++) { more = pack(out, room, have, q->op == READDIRPLUS, q->node, i + 1, i == 0 ? "." : i == 1 ? ".." : o->item[i - 2].name, i < 2 ? &dot : &o->item[i - 2].st); if (!more) break; have += more; }
    answer(q->unique, 0, out, have); return;
  }
  default: answer(q->unique, -38, 0, 0);      // there is no such thing here, and Linux does not ask again
  }
}
static void *worker(void *x) {
  (void)x; size_t room = SAY_MAX + 65536; char *d = must(malloc(room + 8)), *out = must(malloc(SAY_MAX + 64)); In q;
  for (;;) {
    pthread_mutex_lock(&ears); bool ok = hear(&q, sizeof q) && q.len >= sizeof q && q.len - sizeof q <= room && hear(d, q.len - sizeof q); pthread_mutex_unlock(&ears); if (!ok) over();
    if (!minor_ok && q.op != INIT) continue;
    size_t n = q.len - sizeof q; memset(d + n, 0, 8); serve_one(&q, d, n, out); if (using) { let_go(using); using = 0; }
  }
  return 0;
}

// ---------- the app ----------
static void *housekeeper(void *x) {      // what is new goes into the log once it has stayed for a moment
  (void)x; for (;;) {
    usleep(700000); char *out[64]; int n = 0; pthread_mutex_lock(&lock); int64_t now = now_ms(); bool tell = news;
    for (Touch **p = &touches; *p; ) {
      Touch *t = *p; bool busy = false; for (uint64_t i = 0; i < nopens && !busy; i++) busy = opens[i] && opens[i]->writes && !opens[i]->side && !strcmp(opens[i]->rel, t->rel);
      if (t->wait && !busy && now - t->when > 2000 && n < 64) { t->wait = false; out[n++] = must(strdup(t->rel)); } if (busy) t->when = now;
      if (!t->wait && now - t->when > AGAIN * 1000) { *p = t->next; free(t->rel); free(t); } else p = &t->next;
    }
    pthread_mutex_unlock(&lock); for (int i = 0; i < n; i++) { write_down(new_id(), 'n', out[i], 0); free(out[i]); } if (tell) show();
  }
  return 0;
}
static void *knock(void *x) {      // macOS asks you about these the first time: better now than in the middle of something
  (void)x; static const char *const at_[] = { "Desktop", "Documents", "Downloads", CLOUD_IS, 0 }; char no[256] = ""; for (const char *const *f = at_; *f; f++) { int fd = open_at(home_fd, *f, O_RDONLY | O_DIRECTORY, 0); int e = errno; if (fd >= 0) { DIR *d = fdopendir(fd); errno = 0; if (d && !readdir(d)) e = errno; else e = 0; if (d) closedir(d); } if (e == EPERM || e == EACCES) snprintf(no + strlen(no), sizeof no - strlen(no), "%s\"%s\"", *no ? "," : "", *f == at_[3] ? CLOUD : *f); }
  SAY(printf("{\"blocked\":[%s]}", no)); return 0;
}
static bool apply(const char *rel) {      // Claude's version of something your Mac may run by itself, because you said so
  struct stat st, old; char b[PATH_MAX]; if (look_at(side_fd, rel, &st)) return false; bool dir = S_ISDIR(st.st_mode), there = !look_at(home_fd, real(rel, b), &old); if (there && (dir || S_ISDIR(old.st_mode))) return false;
  if (!make_dirs(home_fd, real(rel, b))) return false; At f = where(SIDE, rel), t = where(YOURS, rel); bool ok = f.fd >= 0 && t.fd >= 0 && (!there || keep(rel, t.fd, t.name, false)) && !renameat(f.fd, f.name, t.fd, t.name); done(f.fd); done(t.fd);
  if (ok) { pthread_mutex_lock(&lock); cut(&held, rel); save(&held); if (dir && !in_list(&shared, rel)) { add(&shared, rel); save(&shared); } news = true; pthread_mutex_unlock(&lock); if (!there && !dir) made(rel); } return ok;
}
static void fail(const char *s) { SAY(printf("{\"error\":"); json(stdout, s); putchar('}')); }
static int only; static bool staying;    // the file that is locked while one of these is at work
static void obey(char *line) {
  char *w[3] = { "", "", "" }, *s = line; for (int i = 0; i < 3 && s; i++) w[i] = strsep(&s, "\t"); for (int i = 0; i < 3; i++) if (*w[i]) dec(w[i]); const char *c = w[0], *x = !strcmp(w[1], "My Mac") ? w[2] : w[1];
  if (!strcmp(c, "log")) show_log(); else if (!strcmp(c, "list")) show();
  else if (!strcmp(c, "undo") || !strcmp(c, "undo-since")) {
    int64_t id = atoll(x); int ok = 0, bad = 0; pthread_mutex_lock(&lock); int n = nentries; Entry *all = must(malloc((n + 1) * sizeof *all)); memcpy(all, entries, n * sizeof *all); pthread_mutex_unlock(&lock);
    for (int i = n - 1; i >= 0; i--) if (c[4] ? all[i].id >= id : all[i].id == id) { if (undo(all[i])) ok++; else bad++; } free(all); if (bad || !ok) fail(ok ? "Not everything could be undone: some old versions are gone, or something is in the way" : "The version you had is not there any more, or something is in the way"); show_log();
  }
  else if (!strcmp(c, "share")) { pthread_mutex_lock(&lock); Word *h = in_list(&held, x); if (h && !h->claude) cut(&held, x); if (!in_list(&shared, x)) add(&shared, x); save(&held); save(&shared); pthread_mutex_unlock(&lock); show(); }
  else if (!strcmp(c, "unshare")) { pthread_mutex_lock(&lock); if (cut(&shared, x)) save(&shared); pthread_mutex_unlock(&lock); show(); }
  else if (!strcmp(c, "apply")) { if (!apply(x)) fail("Claude\xe2\x80\x99s version cannot be put there: it is gone, or there is a folder of yours with that name"); show(); }
  else if (!strcmp(c, "where")) {      // a file you chose: where the cage has it, or null, when it is not to be seen from there
    char *r = realpath(w[2], 0), p[PATH_MAX]; const char *in = r && under(r, home) ? r + strlen(home) : 0; Spot sp; bool ok = false; if (in && *in == '/') { in++; size_t k = sizeof CLOUD_IS - 1; if (under(in, CLOUD_IS)) snprintf(p, sizeof p, CLOUD "%s", in + k); else snprintf(p, sizeof p, "%s", in); ok = !find(p, &sp) && sp.side == YOURS && sp.rule != LOCKED; } else if (in && !*in) { *p = 0; ok = true; }
    if (ok && S_ISREG(sp.st.st_mode) && *p) { Open o; if (open_file(p, &sp, 0, &o)) ok = false; else { close(o.fd); free(o.rel); } }
    SAY(printf("{\"where\":%d,\"path\":", atoi(w[1])); if (ok) { char *f = fmt(HERE "%s%s", *p ? "/" : "", p); json(stdout, f); free(f); } else fputs("null", stdout); putchar('}')); free(r);
  }
  else if (!strcmp(c, "stay")) { char pid[16]; int l = snprintf(pid, sizeof pid, "%d", (int)getpid()); staying = pwrite(only, pid, l, 0) == l; }
  else fail("Unknown command");
}
static void who_is_this(void) {
#ifdef __APPLE__
  io_service_t s = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching("IOPlatformExpertDevice")); CFStringRef k[2] = { CFSTR("IOPlatformSerialNumber"), CFSTR("IOPlatformUUID") };
  for (int i = 0; s && i < 2; i++) { CFTypeRef v = IORegistryEntryCreateCFProperty(s, k[i], 0, 0); char b[128]; if (v && CFGetTypeID(v) == CFStringGetTypeID() && CFStringGetCString(v, b, sizeof b, kCFStringEncodingUTF8) && strlen(b) >= 8) serials[i] = must(strdup(b)); if (v) CFRelease(v); } if (s) IOObjectRelease(s);
#else
  if (getenv("TEST_SERIAL")) serials[0] = must(strdup(getenv("TEST_SERIAL")));
#endif
}
static int state_dir(const char *n) { mkdirat(state_fd, n, 0700); return openat(state_fd, n, O_RDONLY | O_DIRECTORY | O_NOFOLLOW | O_CLOEXEC); }
static void on_signal(int s) { (void)s; over(); }

int main(int n, char **a) {
  if (n < 5) { fputs("cage-files STATE UID GID COMMAND...\n", stderr); return 2; }
  signal(SIGPIPE, SIG_IGN); umask(022); certain = true; home = getenv("HOME") ? realpath(getenv("HOME"), 0) : 0; if (!home) { fputs("No home folder\n", stderr); return 1; } me = atoi(a[2]); mine = atoi(a[3]); mkdir(a[1], 0700);
  state_fd = open(a[1], O_RDONLY | O_DIRECTORY | O_CLOEXEC); home_fd = open(home, O_RDONLY | O_DIRECTORY | O_CLOEXEC); if (state_fd < 0 || home_fd < 0) { perror(a[1]); return 1; }
  only = openat(state_fd, ".lock", O_RDWR | O_CREAT | O_CLOEXEC, 0600); bool mine_ = only >= 0 && !flock(only, LOCK_EX | LOCK_NB);
  if (!mine_ && only >= 0) { char pid[16] = ""; if (pread(only, pid, sizeof pid - 1, 0) > 0 && atoi(pid) > 1) { kill(atoi(pid), SIGTERM); for (int i = 0; i < 40 && !mine_; i++) { usleep(50000); mine_ = !flock(only, LOCK_EX | LOCK_NB); } } }      // one that only stayed for the cage makes room
  if (!mine_) { fputs("Another window looks after your files already\n", stderr); return 1; } if (ftruncate(only, 0)) {}
  side_fd = state_dir("side"); kept_fd = state_dir("kept"); if (side_fd < 0 || kept_fd < 0) { perror("state"); return 1; } load(&held); load(&shared); load(&own); tidy(); who_is_this();
  ids = must(calloc(idroom = 1024, sizeof *ids)); names = must(calloc(nroom = 4096, sizeof *names)); Node *root = must(calloc(1, sizeof *root)); root->id = 1; root->refs = 1; root->name = must(strdup("")); root->up = root; ids[1] = root; nids = 2;
  int in[2], from[2]; if (pipe(in) || pipe(from)) { perror("pipe"); return 1; } for (int i = 0; i < 2; i++) { fcntl(in[i], F_SETFD, FD_CLOEXEC); fcntl(from[i], F_SETFD, FD_CLOEXEC); }
  posix_spawn_file_actions_t f; posix_spawn_file_actions_init(&f); posix_spawn_file_actions_adddup2(&f, in[0], 0); posix_spawn_file_actions_adddup2(&f, from[1], 1); posix_spawnattr_t at_; posix_spawnattr_init(&at_); sigset_t def; sigemptyset(&def); sigaddset(&def, SIGPIPE); posix_spawnattr_setsigdefault(&at_, &def); posix_spawnattr_setflags(&at_, POSIX_SPAWN_SETSIGDEF);
  int e = posix_spawnp(&other, a[4], &f, &at_, a + 4, environ); if (e) { fprintf(stderr, "%s: %s\n", a[4], strerror(e)); return 1; } close(in[0]); close(from[1]); pipe_out = in[1]; pipe_in = from[0]; signal(SIGTERM, on_signal); signal(SIGINT, on_signal); signal(SIGHUP, on_signal);
  pthread_t t; show(); for (int i = 0; i < 16; i++) if (pthread_create(&t, 0, worker, 0)) return 1; pthread_create(&t, 0, housekeeper, 0); if (!pthread_create(&t, 0, knock, 0)) pthread_detach(t);
  char *line = 0; size_t room = 0; ssize_t l; while ((l = getline(&line, &room, stdin)) > 0) { if (line[l - 1] == '\n') line[l - 1] = 0; if (*line) obey(line); }
  while (staying) pause();
  over(); return 0;
}
