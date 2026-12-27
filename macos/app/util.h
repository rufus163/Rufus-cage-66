// What cage-sync and cage-files both need.
#include <errno.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

static void *must(void *p) { if (!p) { fputs("out of memory\n", stderr); exit(3); } return p; }
static char *fmt(const char *f, ...) { va_list a; char *s = 0; va_start(a, f); if (vasprintf(&s, f, a) < 0) s = 0; va_end(a); return must(s); }
static bool write_all(int fd, const void *d, size_t n) { const char *p = d; while (n) { ssize_t w = write(fd, p, n); if (w < 0) { if (errno == EINTR) continue; return false; } p += w; n -= w; } return true; }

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
