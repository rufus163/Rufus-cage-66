// The cage's end of the pipe to your files. The program behind /home/me runs on the Mac (see app/files.c) and decides what is
// there; this only carries its questions and answers, and knows nothing. Started from the Mac, beside the cage and not in it:
//
//   docker run -i --privileged --pid=host --network none --log-driver none --entrypoint /usr/local/lib/cage/mac-files IMAGE PID
//
// One half steps into the cage whose first process is PID, puts the folder there, and takes it away again at the end. The other
// half carries, and has given up every right by then.
#define _GNU_SOURCE
#include <errno.h>
#include <fcntl.h>
#include <grp.h>
#include <poll.h>
#include <pthread.h>
#include <sched.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mount.h>
#include <sys/prctl.h>
#include <sys/stat.h>
#include <sys/syscall.h>
#include <sys/wait.h>
#include <unistd.h>

#define HERE "/home/me"
#define PANEL "/home/desk"        // the Desktop as the panel at the side of the window knows it: the shared folder's, with yours on top while it is here
#define ROOM ((1 << 20) + (1 << 16))
static int fuse, press; static pid_t child;

static void folders(const char *to, const char *of, int coming) {      // Desktop, Documents, ... of the cage's home are links; they lead to yours while these are here
  static const char *const f[] = { "Desktop", "Documents", "Downloads", "Pictures", "Movies", "Music" }; char p[64], want[128], is[128]; struct stat home, s; if (stat("/config", &home)) return;
  for (int i = 0; i < 6; i++) {
    snprintf(p, sizeof p, "/config/%s", f[i]); snprintf(want, sizeof want, "%s/%s", of, f[i]); ssize_t n = readlink(p, is, sizeof is - 1); if (n > 0) is[n] = 0;
    int ours = n > 0 && !strcmp(is, want); if (!ours && (!coming || !lstat(p, &s))) continue;
    if (ours && unlink(p)) continue;
    if (!coming && i > 3) continue;
    snprintf(want, sizeof want, "%s/%s", to, f[i]); if (!symlink(want, p) && lchown(p, home.st_uid, home.st_gid)) {}
  }
}
static int ours(FILE *f) {      // is a Desktop of yours still lying there from an earlier one? The cage's own mount below it stays
  char l[4096]; int yes = 0; rewind(f); while (fgets(l, sizeof l, f)) if (strstr(l, " " PANEL " ")) yes = strstr(l, " - fuse home ") != 0; return yes;
}
static int inside(const char *pid, int go, int tell) {
  char p[64], o[160]; snprintf(p, sizeof p, "/proc/%s/ns/mnt", pid); int ns = open(p, O_RDONLY | O_CLOEXEC); snprintf(p, sizeof p, "/proc/%s/root", pid); int root = open(p, O_RDONLY | O_CLOEXEC); unsigned char e = 0;
  snprintf(p, sizeof p, "/proc/%s/mountinfo", pid); FILE *f = fopen(p, "re");
  if (ns < 0 || root < 0 || !f || setns(ns, CLONE_NEWNS) || fchdir(root) || chroot(".") || chdir("/")) e = errno;
  if (!e) {
    for (int i = 0; i < 4 && ours(f); i++) umount2(PANEL, MNT_DETACH | UMOUNT_NOFOLLOW);
    for (int i = 0; i < 4; i++) umount2(HERE, MNT_DETACH | UMOUNT_NOFOLLOW);      // what an earlier one left
    if ((mkdir("/home", 0755) && errno != EEXIST) || (mkdir(HERE, 0755) && errno != EEXIST)) e = errno;
    snprintf(o, sizeof o, "fd=%d,rootmode=40000,user_id=0,group_id=0,allow_other,default_permissions,max_read=1048576", fuse);
    if (!e && mount("home", HERE, "fuse", MS_NOSUID | MS_NODEV | MS_NOATIME, o)) e = errno;
  }
  close(fuse); if (write(tell, &e, 1) != 1 || e) return 1; close(tell);
  char c; if (read(go, &c, 1) == 1) {      // it answers
    folders(HERE, "/workspace", 1); int put = !lstat(PANEL, &(struct stat){ 0 }) && !mount(HERE "/Desktop", PANEL, 0, MS_BIND, 0);
    while (read(go, &c, 1) > 0) {}      // it ends
    if (put) umount2(PANEL, MNT_DETACH | UMOUNT_NOFOLLOW); folders("/workspace", HERE, 0);
  }
  umount2(HERE, MNT_DETACH | UMOUNT_NOFOLLOW); return 0;
}
static void bye(void) { static pthread_mutex_t once = PTHREAD_MUTEX_INITIALIZER; pthread_mutex_lock(&once); close(press); waitpid(child, 0, 0); _exit(0); }
static int all_out(const char *p, size_t n) { while (n) { ssize_t w = write(1, p, n); if (w < 0) { if (errno == EINTR) continue; return 0; } p += w; n -= w; } return 1; }
static int all_in(char *p, size_t n) { while (n) { ssize_t r = read(0, p, n); if (r < 0 && errno == EINTR) continue; if (r <= 0) return 0; p += r; n -= r; } return 1; }
static void *questions(void *x) {
  char *b = malloc(ROOM); (void)x; if (!b) bye();
  for (;;) { ssize_t n = read(fuse, b, ROOM); if (n < 0) { if (errno == EINTR || errno == ENOENT || errno == EAGAIN) continue; break; } if (!all_out(b, n)) break; }
  bye(); return 0;
}
static void *watch(void *x) { struct pollfd p = { (int)(intptr_t)x, POLLIN, 0 }; while (poll(&p, 1, -1) < 0) {} bye(); return 0; }      // the cage stopped: its folders would stay for as long as somebody is in there, and that is us
int main(int n, char **a) {
  if (n != 2 || strspn(a[1], "0123456789") != strlen(a[1])) { fputs("mac-files PID\n", stderr); return 2; }
  signal(SIGTERM, SIG_IGN); signal(SIGPIPE, SIG_IGN); fuse = open("/dev/fuse", O_RDWR | O_CLOEXEC); int go[2], tell[2]; if (fuse < 0 || pipe2(go, O_CLOEXEC) || pipe2(tell, O_CLOEXEC)) { perror("/dev/fuse"); return 1; }      // the end is when the pipe ends
  int cage = syscall(SYS_pidfd_open, atoi(a[1]), 0); if (cage < 0) { perror("the cage"); return 1; }
  child = fork(); if (!child) { close(go[1]); close(tell[0]); close(0); close(1); _exit(inside(a[1], go[0], tell[1])); }
  close(go[0]); close(tell[1]); press = go[1]; unsigned char e = 255; if (read(tell[0], &e, 1) != 1 || e) { fprintf(stderr, "The folder could not be put into the cage: %s\n", e == 255 ? "it is not running" : strerror(e)); return 1; }
  if (prctl(PR_SET_NO_NEW_PRIVS, 1, 0, 0, 0) || setgroups(0, 0) || setresgid(65534, 65534, 65534) || setresuid(65534, 65534, 65534)) { perror("rights"); bye(); }
  pthread_t t; char *b = malloc(ROOM); if (!b || pthread_create(&t, 0, questions, 0) || pthread_create(&t, 0, watch, (void *)(intptr_t)cage)) bye();
  for (int first = 1; all_in(b, 4);) {
    uint32_t len; memcpy(&len, b, 4); if (len < 16 || len > ROOM || !all_in(b + 4, len - 4)) break;
    if (write(fuse, b, len) < 0 && errno == ENODEV) break;      // the folder is gone; any other answer that does not fit is its own business
    if (first && write(press, "1", 1) == 1) first = 0;
  }
  bye();
}
