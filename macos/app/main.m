// Claude Cage.app and Claude Cage Native.app: the window onto the cage, plus menus for the claudecage command. Built on your
// Mac by install.sh. Nothing in the cage can be used before the lock on its internet is open; see gateway/gate.
//
// The page shown here comes from inside the cage, so it is not trusted. It can only talk to the cage: every other
// address is blocked, WebRTC is off, and the Mac's clipboard is handed over only when you press Cmd-V. Files go in or
// out only through a macOS dialog, so the page never picks one by itself.
#import "cage.h"
#import <AVFoundation/AVFoundation.h>
#import <CoreServices/CoreServices.h>
#import <Network/Network.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#import <arpa/inet.h>
#import <sys/socket.h>
#import <sys/time.h>

// Is the desktop answering? A plain socket, so no proxy setting or cache can get in the way.
static BOOL answering(int port) {
  int s = socket(AF_INET, SOCK_STREAM, 0); if (s < 0) return NO;
  struct timeval t = { 2, 0 }; setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, &t, sizeof t); setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, &t, sizeof t);
#ifdef SO_NOSIGPIPE
  int on = 1; setsockopt(s, SOL_SOCKET, SO_NOSIGPIPE, &on, sizeof on);
#endif
  struct sockaddr_in a = { 0 }; a.sin_family = AF_INET; a.sin_port = htons(port); a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
  char b[13] = { 0 }; const char *q = "GET / HTTP/1.0\r\nHost: 127.0.0.1\r\n\r\n";
  BOOL ok = connect(s, (struct sockaddr *)&a, sizeof a) == 0 && send(s, q, strlen(q), 0) > 0 && recv(s, b, 12, MSG_WAITALL) == 12 && !strncmp(b, "HTTP/1.", 7) && (!strncmp(b + 9, "401", 3) || !strncmp(b + 9, "200", 3));
  close(s); return ok;
}

static NSNotificationName const kShowing = @"local.goldcage.showing";

@interface Cage ()
@property (copy) NSString *asked;                    // the network waiting for your answer
@property (strong) NSMutableDictionary<NSNumber *, void (^)(NSString *)> *asking;      // files whose place in the cage was asked for
@property BOOL offline, resting, leaving;            // no VPN at the start; no VPN for a moment; closing for an update
@end

@implementation Cage

- (instancetype)initWithProfile:(NSString *)profile {
  if (!(self = [super init])) return nil;
  self.profile = profile; self.saving = [NSMapTable strongToStrongObjectsMapTable];
  self.home = [[Home alloc] initWithFrame:NSMakeRect(0, 0, 900, 600)]; __weak Cage *me = self; self.home.act = ^(NSString *a) { [me act:a]; };
  [self build]; self.window.releasedWhenClosed = NO; self.window.delegate = self; self.window.collectionBehavior = NSWindowCollectionBehaviorFullScreenPrimary;
  self.home.frame = self.stage.bounds; self.home.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable; [self.stage addSubview:self.home];
  self.lock = [[Talk alloc] initWithProfile:profile args:@[ @"gate", @"follow" ]]; self.lock.heard = ^(NSDictionary *d) { [me locked:text(d[@"line"])]; };
  self.bridge = [[Talk alloc] initWithProfile:profile args:@[ @"bridge", native() ? @"app" : @"desktop" ]]; self.bridge.heard = ^(NSDictionary *d) { [me heard:d]; };
  self.files = [[Talk alloc] initWithProfile:profile args:@[ @"mac", @"serve" ]]; self.files.began = ^{ me.direct = NO; [me place:nil]; }; self.files.heard = ^(NSDictionary *d) { [me filed:d]; };
  NSNotificationCenter *n = NSWorkspace.sharedWorkspace.notificationCenter; [n addObserver:self selector:@selector(lookNow) name:NSWorkspaceDidWakeNotification object:nil];
  [NSDistributedNotificationCenter.defaultCenter addObserver:self selector:@selector(elsewhere:) name:kShowing object:nil suspensionBehavior:NSNotificationSuspensionBehaviorDeliverImmediately];
  if (!native()) for (NSNotificationName w in @[ NSWorkspaceDidLaunchApplicationNotification, NSWorkspaceDidTerminateApplicationNotification ]) [n addObserver:self selector:@selector(other:) name:w object:nil];
  return self;
}
- (void)build {
  NSRect screen = NSScreen.mainScreen.visibleFrame, r = NSMakeRect(0, 0, MIN(1440, screen.size.width), MIN(900, screen.size.height));
  self.window = [[NSWindow alloc] initWithContentRect:r styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskResizable backing:NSBackingStoreBuffered defer:NO];
  self.window.title = [self.profile isEqual:@"default"] ? @"Claude Cage" : [@"Claude Cage: " stringByAppendingString:self.profile]; self.window.minSize = NSMakeSize(720, 560);
  [self.window center]; [self.window setFrameAutosaveName:[@"cage-" stringByAppendingString:self.profile]]; self.stage = self.window.contentView;
  self.home.tiles = @[ @[ @"desktop", @"Open Desktop", @"macwindow" ], @[ @"claude", @"Claude", @"sparkle" ], @[ @"code", @"Claude Code", @"terminal" ], @[ @"browser", @"Chrome", @"globe" ], @[ @"files", @"Shared Folder", @"folder" ] ];
}
- (NSString *)shared { return self.info[@"folder"]; }

// ---------- the claudecage command ----------
- (void)run:(NSArray<NSString *> *)args text:(void (^)(NSString *))text done:(void (^)(int, NSString *))done { [self bash:[@[ command() ?: @"", @"-p", self.profile ] arrayByAddingObjectsFromArray:args] text:text done:done]; }
- (void)bash:(NSArray<NSString *> *)args text:(void (^)(NSString *))text done:(void (^)(int, NSString *))done { [self bash:args with:nil text:text done:done]; }
- (void)bash:(NSArray<NSString *> *)args with:(NSDictionary *)env text:(void (^)(NSString *))text done:(void (^)(int, NSString *))done {
  NSTask *task = [NSTask new]; NSPipe *pipe = [NSPipe pipe];
  task.executableURL = [NSURL fileURLWithPath:@"/bin/bash"];
  task.arguments = args; if (env) { NSMutableDictionary *e = [NSProcessInfo.processInfo.environment mutableCopy]; [e addEntriesFromDictionary:env]; task.environment = e; }
  task.standardOutput = pipe; task.standardError = pipe; task.standardInput = NSFileHandle.fileHandleWithNullDevice;
  NSError *error = nil;
  if (![task launchAndReturnError:&error]) { done(127, error.localizedDescription); return; }
  dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
    NSMutableString *all = [NSMutableString string]; NSMutableData *rest = [NSMutableData data]; NSData *chunk;
    while ((chunk = pipe.fileHandleForReading.availableData).length) {
      [rest appendData:chunk];
      NSString *s = [[NSString alloc] initWithData:rest encoding:NSUTF8StringEncoding]; if (!s) continue;  // a character cut in half
      rest.length = 0;
      s = [s stringByReplacingOccurrencesOfString:@"\x1b\\[[0-9;]*[A-Za-z]" withString:@"" options:NSRegularExpressionSearch range:NSMakeRange(0, s.length)];
      [all appendString:s];
      if (text) dispatch_async(dispatch_get_main_queue(), ^{ text(s); });
    }
    [task waitUntilExit]; int status = task.terminationStatus;
    dispatch_async(dispatch_get_main_queue(), ^{ done(status, [all stringByTrimmingCharactersInSet:NSCharacterSet.whitespaceAndNewlineCharacterSet]); });
  });
}
- (void)readInfo:(void (^)(BOOL))then {
  [self run:@[ @"app-info" ] text:nil done:^(int status, NSString *out) {
    NSMutableDictionary *d = [NSMutableDictionary dictionary];
    for (NSString *line in [out componentsSeparatedByString:@"\n"]) { NSRange e = [line rangeOfString:@"="]; if (e.location != NSNotFound) d[[line substringToIndex:e.location]] = [line substringFromIndex:NSMaxRange(e)]; }
    if (status == 0) self.info = d; else [self.home say:@"Something is not right" info:out button:@"Try Again" act:@"start"];
    then(status == 0);
  }];
}

// ---------- opening, watching, closing ----------
- (void)reveal:(BOOL)on {      // the cage itself, or the page with the shield
  on = on && self.unlocked && self.live; self.shown = on; self.web.hidden = !on; self.home.hidden = on;
  if (on) [self.window makeFirstResponder:self.web];
}
- (void)tell:(NSString *)title info:(NSString *)info { [self reveal:NO]; [self.home say:title info:info.length > 1500 ? [info substringFromIndex:info.length - 1500] : info button:@"Try Again" act:@"start"]; }
- (void)open {
  [self.window makeKeyAndOrderFront:nil]; [NSApp activateIgnoringOtherApps:YES];
  if (!self.busy && !self.checking && !self.unlocked) [self start:nil]; else if (self.unlocked && !self.web) [self load];
}
- (void)start:(id)sender {
  if (self.busy) return;
  self.busy = YES; [self reveal:NO]; [self.home working:@"Starting\u2026"];
  [self readInfo:^(BOOL ok) {
    if (!ok) { self.busy = NO; return; }
    int port = self.info[@"port"].intValue;
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
      BOOL up = answering(port);
      dispatch_async(dispatch_get_main_queue(), ^{
        if (up) { self.busy = NO; [self check:nil]; return; }
        [self run:@[ @"start", @"--locked" ] text:^(NSString *s) { NSString *l = [s componentsSeparatedByString:@"\n"].firstObject; if (l.length && l.length < 90) [self.home working:l]; } done:^(int status, NSString *out) {
          self.busy = NO;
          if (status == 0) [self readInfo:^(BOOL ok2) { if (ok2) [self check:nil]; }]; else [self tell:@"It did not start" info:out];
        }];
      });
    });
  }];
}

// ---------- the lock ----------
- (void)check:(id)sender {
  if (self.checking || self.busy) return;
  self.checking = YES; if (!self.unlocked || sender) { [self reveal:NO]; [self.home checking]; }
  __block NSDictionary *end = nil; NSMutableString *part = [NSMutableString string];
  [self run:@[ @"gate", @"--lines" ] text:^(NSString *s) {
    [part appendString:s]; NSRange r;
    while ((r = [part rangeOfString:@"\n"]).location != NSNotFound) {
      NSString *l = [part substringToIndex:r.location]; [part deleteCharactersInRange:NSMakeRange(0, NSMaxRange(r))]; NSDictionary *d = [NSJSONSerialization JSONObjectWithData:[l dataUsingEncoding:NSUTF8StringEncoding] options:0 error:nil]; if (![d isKindOfClass:NSDictionary.class]) continue;
      if (d[@"gate"]) end = d; else if (d[@"note"]) { [self.home checking]; [self.home note:text(d[@"note"])]; } else [self.home add:d];
    }
  } done:^(int status, NSString *out) {
    self.checking = NO; NSString *g = text(end[@"gate"]); BOOL was = self.unlocked; self.unlocked = status == 0 && [g isEqual:@"open"]; self.asked = !self.unlocked && text(end[@"net"]).length ? text(end[@"net"]) : nil;
    if (self.unlocked) { self.last = end; self.offline = self.resting = NO; [self.home open:end]; [self.lock start]; [self take]; if (!self.web) [self load]; [self opened]; [self reveal:self.wanted]; return; }
    [self reveal:NO]; if (was) [self closed];
    if ([g isEqual:@"ask"]) [self.home ask:end]; else if (end) { [self.home locked:end]; self.offline = [text(end[@"why"]) isEqual:@"offline"]; if (self.offline) [self again]; } else [self tell:@"The check could not run" info:out];
  }];
}
- (void)again {      // your VPN did not answer: look now and then whether it is back, as long as the window is there
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 6 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ if (self.offline && !self.unlocked && !self.checking && self.window.visible) { self.offline = NO; [self check:nil]; } });
}
- (void)locked:(NSString *)line {      // from the gateway, whenever something changes: open|ADDRESS|NETWORK|   closed WHY|ADDRESS|NETWORK|TEXT
  if (self.checking || self.busy) return;
  BOOL now = [line hasPrefix:@"open|"]; if (now == self.unlocked) return;
  if (self.aside) { self.unlocked = now; return; }      // the other app sees to it
  if (now) { if (self.resting) { self.resting = NO; self.unlocked = YES; [self opened]; [self.home open:self.last ?: @{}]; [self reveal:self.wanted]; } return; }
  self.unlocked = NO; [self reveal:NO]; [self closed];
  if ([line hasPrefix:@"closed offline"]) { self.resting = YES; [self.home paused:@"Your VPN does not answer. Nothing leaves until it is back, and then this goes on by itself."]; }
  else { [self.home working:@"Your VPN changed"]; [self check:nil]; }      // to another place, or it is off: everything is checked again
}
// Both apps show the same cage, each in its own way, so one at a time. The one opened last has it.
- (void)take {
  self.aside = NO; [self.bridge start];
  [NSDistributedNotificationCenter.defaultCenter postNotificationName:kShowing object:[NSString stringWithFormat:@"%@ %@", native() ? @"native" : @"desktop", self.profile] userInfo:nil deliverImmediately:YES];
}
- (void)elsewhere:(NSNotification *)n {
  if (self.aside || !self.info || ![text(n.object) isEqual:[NSString stringWithFormat:@"%@ %@", native() ? @"desktop" : @"native", self.profile]]) return;
  self.aside = YES; self.wanted = self.offline = self.resting = NO; [self drop]; [self.bridge stop]; [self reveal:NO];
  [self.home say:native() ? @"Open in Claude Cage" : @"Open in Claude Cage Native" info:@"Only one of the two apps can show the cage at a time." button:@"Show It Here" act:@"here"];
}
- (void)lookNow { if (self.aside) return; if (self.unlocked || self.resting) [self run:@[ @"gate", @"now" ] text:nil done:^(int s, NSString *o) {}]; else if (self.window.visible && !self.checking && !self.busy && self.offline) { self.offline = NO; [self check:nil]; } }
- (void)opened { [self folders]; }
- (void)other:(NSNotification *)n { if ([[n.userInfo[NSWorkspaceApplicationKey] bundleIdentifier] isEqual:@"local.goldcage.native"] && self.info) [self performSelector:@selector(folders) withObject:nil afterDelay:0.2]; }
- (void)closed {}
- (void)folders {      // your files are brought in by Claude Cage Native, or by this app while only this one is open; so are connected folders
  BOOL other = [NSRunningApplication runningApplicationsWithBundleIdentifier:@"local.goldcage.native"].count > 0;
  if ([self.info[@"files"] isEqual:@"on"] && (native() || !other)) [self.files start]; else { [self.files stop]; self.direct = NO; }
  if (native()) return;
  if (other || !self.info[@"sync"].intValue) { [self.sync stop]; self.sync = nil; return; }
  if (!self.sync) { self.sync = [[Talk alloc] initWithProfile:self.profile args:@[ @"sync", @"serve" ]]; [self.sync start]; }
}
- (void)act:(NSString *)what {
  if ([what isEqual:@"start"]) [self start:nil];
  else if ([what isEqual:@"here"]) { if (self.unlocked) { [self take]; [self.home open:self.last ?: @{}]; [self load]; } else [self check:self]; }
  else if ([what isEqual:@"check"]) { self.resting = NO; [self check:self]; }
  else if ([what isEqual:@"yes"] || [what isEqual:@"no"]) { if (self.asked) [self run:@[ @"vpn", what, self.asked ] text:nil done:^(int s, NSString *o) { [self check:self]; }]; }
  else if ([what isEqual:@"code"]) [self terminal:nil];
  else if ([what isEqual:@"files"]) [self folder:nil];
  else { if (![what isEqual:@"desktop"]) [self launch:@[ what ]]; self.wanted = YES; if (self.live) [self reveal:YES]; else if (!self.web) [self load]; }
}
- (void)launch:(NSArray *)what { [self launch:what tries:25]; }
- (void)launch:(NSArray *)what tries:(int)n {      // your files first, so that a program finds what it had open last time
  if ([self.info[@"files"] isEqual:@"on"] && !self.direct && n > 0) { dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 100 * NSEC_PER_MSEC), dispatch_get_main_queue(), ^{ [self launch:what tries:n - 1]; }); return; }
  [self.bridge json:@{ @"open" : what }];
}
- (void)heard:(NSDictionary *)d {      // from inside the cage
  if (d[@"windows"]) {
    NSString *f = @""; for (NSDictionary *w in list(d[@"windows"])) if ([w isKindOfClass:NSDictionary.class] && [w[@"front"] isEqual:@YES]) f = text(w[@"app"]).lowercaseString;
    self.front = f; [self terminalInFront];
  }
  if (d[@"pasted"]) [self.web evaluateJavaScript:@"window.cagePress?.(65507, 118)" completionHandler:nil];
}
- (void)terminalInFront { BOOL t = [self.front containsString:@"terminal"]; [self.web evaluateJavaScript:t ? @"window.cageTerminal = true" : @"window.cageTerminal = false" completionHandler:nil]; }
// ---------- your files ----------
- (void)filed:(NSDictionary *)d {
  if (d[@"mounted"]) self.direct = YES;
  else if ([d[@"where"] isKindOfClass:NSNumber.class]) [self place:d];
  else if (d[@"saved"]) [NSDistributedNotificationCenter.defaultCenter postNotificationName:@"com.apple.DownloadFileFinished" object:text(d[@"saved"])];      // the Downloads folder in the Dock bounces
  else if (d[@"blocked"] && ![([NSUserDefaults.standardUserDefaults arrayForKey:@"Blocked"] ?: @[]) isEqual:list(d[@"blocked"])]) {      // said once, not at every start
    [NSUserDefaults.standardUserDefaults setObject:list(d[@"blocked"]) forKey:@"Blocked"]; if (!list(d[@"blocked"]).count) return;
    NSAlert *a = [NSAlert new]; a.messageText = [NSString stringWithFormat:@"macOS keeps %@ from Claude", [NSListFormatter localizedStringByJoiningStrings:list(d[@"blocked"])]];
    a.informativeText = @"Turn it on for this app in System Settings, under Privacy & Security > Files & Folders. Everything else works."; [a addButtonWithTitle:@"Open System Settings"]; [a addButtonWithTitle:@"Not Now"];
    [a beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r == NSAlertFirstButtonReturn) [NSWorkspace.sharedWorkspace openURL:[NSURL URLWithString:@"x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders"]]; }];
  }
}
- (void)where:(NSArray<NSURL *> *)files then:(void (^)(NSArray *))then {
  NSMutableArray *out = [NSMutableArray array]; for (NSUInteger i = 0; i < files.count; i++) [out addObject:NSNull.null]; if (!self.direct || !files.count) { then(out); return; }
  if (!self.asking) self.asking = [NSMutableDictionary dictionary]; static int n; __block NSUInteger left = files.count; __block BOOL over = NO;
  void (^end)(void) = ^{ if (!over) { over = YES; then(out); } };
  [files enumerateObjectsUsingBlock:^(NSURL *u, NSUInteger i, BOOL *stop) {
    self.asking[@(++n)] = ^(NSString *p) { if (p.length) out[i] = p; if (!--left) end(); };
    [self.files say:[NSString stringWithFormat:@"where\t%d\t%@", n, [[[u.path stringByReplacingOccurrencesOfString:@"%" withString:@"%25"] stringByReplacingOccurrencesOfString:@"\t" withString:@"%09"] stringByReplacingOccurrencesOfString:@"\n" withString:@"%0A"]]];
  }];
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 20 * NSEC_PER_SEC), dispatch_get_main_queue(), end);      // macOS may be asking you first
}
- (void)place:(NSDictionary *)d { NSArray *k = d ? @[ d[@"where"] ] : self.asking.allKeys; for (NSNumber *n in k) { void (^t)(NSString *) = self.asking[n]; [self.asking removeObjectForKey:n]; if (t) t(text(d[@"path"])); } }
// Files copied in Finder, or dropped on the window: those Claude can see anyway from where they are, others as a copy
- (void)sendFiles:(NSArray<NSURL *> *)files {
  if (!self.direct) { [self sendCopies:files with:@[]]; return; }
  [self where:files then:^(NSArray *at) { NSMutableArray *copy = [NSMutableArray array], *in = [NSMutableArray array]; [files enumerateObjectsUsingBlock:^(NSURL *u, NSUInteger i, BOOL *stop) { if (at[i] == NSNull.null) [copy addObject:u]; else [in addObject:at[i]]; }];
    if (copy.count) [self sendCopies:copy with:in]; else [self.bridge json:@{ @"paste" : in }]; }];
}
- (void)sendCopies:(NSArray<NSURL *> *)files with:(NSArray *)more {
  NSMutableArray *paths = [NSMutableArray array]; NSArray *clean = withoutPlaces(files); for (NSURL *f in clean) { NSNumber *dir = nil; [f getResourceValue:&dir forKey:NSURLIsDirectoryKey error:nil]; if (!dir.boolValue) [paths addObject:f.path]; }
  if (clean.count < files.count) alert(self.window, @"A photo was left out", @"It says where it was taken, and that could not be removed.");
  if (!paths.count) { if (clean.count) alert(self.window, @"Folders cannot be pasted", native() ? @"To let Claude work in a folder, use File > Open Folder." : @"Put the folder into the shared folder instead."); return; }
  [self run:[@[ @"sync", @"put" ] arrayByAddingObjectsFromArray:paths] text:nil done:^(int status, NSString *out) {
    NSMutableArray *in = [more mutableCopy]; for (NSString *l in [out componentsSeparatedByString:@"\n"]) if ([l hasPrefix:@"/workspace/"]) [in addObject:l];
    if (in.count) [self.bridge json:@{ @"paste" : in }]; else alert(self.window, @"That could not be copied into the cage", out);
  }];
}
- (void)load {
  if (self.aside) [self take];
  NSString *host = [NSString stringWithFormat:@"127\\\\.0\\\\.0\\\\.1:%@/", self.info[@"port"]];
  NSMutableArray *rules = [NSMutableArray arrayWithObject:@"{\"trigger\":{\"url-filter\":\".*\"},\"action\":{\"type\":\"block\"}}"];
  for (NSString *ok in @[ [@"^http://" stringByAppendingString:host], [@"^ws://" stringByAppendingString:host], @"^blob:" ])
    [rules addObject:[NSString stringWithFormat:@"{\"trigger\":{\"url-filter\":\"%@\"},\"action\":{\"type\":\"ignore-previous-rules\"}}", ok]];
  NSString *json = [NSString stringWithFormat:@"[%@]", [rules componentsJoinedByString:@","]];
  [WKContentRuleListStore.defaultStore compileContentRuleListForIdentifier:[@"cage-" stringByAppendingString:self.profile] encodedContentRuleList:json completionHandler:^(WKContentRuleList *list, NSError *error) {
    if (!list) { [self tell:@"The window could not be locked down, so it was not opened" info:error.localizedDescription]; return; }
    [self loadWith:list];
  }];
}
- (void)loadWith:(WKContentRuleList *)list {
  [self drop]; self.declined = NO;
  WKWebViewConfiguration *c = [WKWebViewConfiguration new];
  c.mediaTypesRequiringUserActionForPlayback = WKAudiovisualMediaTypeNone;
  [self unlock:c.preferences];
  if ([c.preferences respondsToSelector:NSSelectorFromString(@"_setPeerConnectionEnabled:")]) [c.preferences setValue:@NO forKey:@"peerConnectionEnabled"];
  [c.userContentController addContentRuleList:list];
  [c.userContentController addScriptMessageHandlerWithReply:self contentWorld:WKContentWorld.pageWorld name:@"clipboard"];
  NSString *js = [NSString stringWithContentsOfURL:[NSBundle.mainBundle URLForResource:@"page" withExtension:@"js"] encoding:NSUTF8StringEncoding error:nil];
  js = [js stringByReplacingOccurrencesOfString:@"SCALE" withString:[self.info[@"scale"] isEqual:@"1"] ? @"1" : @"2"];
  js = [js stringByReplacingOccurrencesOfString:@"WAYLAND" withString:[self.info[@"wayland"] isEqual:@"false"] ? @"false" : @"true"];
  js = [js stringByReplacingOccurrencesOfString:@"ALONE" withString:native() ? @"true" : @"false"];
  if (js) [c.userContentController addUserScript:[[WKUserScript alloc] initWithSource:js injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:NO]];
  self.web = [[Web alloc] initWithFrame:self.stage.bounds configuration:c];
  self.web.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable; self.web.navigationDelegate = self; self.web.UIDelegate = self; self.web.hidden = YES;
  [self.stage addSubview:self.web positioned:NSWindowBelow relativeTo:self.home];
  [self.web loadRequest:[NSURLRequest requestWithURL:[NSURL URLWithString:[NSString stringWithFormat:@"http://127.0.0.1:%@/", self.info[@"port"]]] cachePolicy:NSURLRequestReloadIgnoringLocalCacheData timeoutInterval:20]];
}
// WebKit draws pages at about 60 pictures a second even on a 120 Hz screen, unless this preference is off. It has no public
// name, so look it up, and carry on without it where it is missing.
- (void)unlock:(WKPreferences *)p {
  SEL list = NSSelectorFromString(@"_features"), set = NSSelectorFromString(@"_setEnabled:forFeature:");
  if (![WKPreferences respondsToSelector:list] || ![p respondsToSelector:set]) return;
  NSArray *all = ((NSArray *(*)(id, SEL))[WKPreferences methodForSelector:list])(WKPreferences.class, list);
  for (id f in all) if ([f respondsToSelector:@selector(key)] && [[f valueForKey:@"key"] isEqual:@"PreferPageRenderingUpdatesNear60FPSEnabled"])
    ((void (*)(id, SEL, BOOL, id))[p methodForSelector:set])(p, set, NO, f);
}
- (void)drop {
  [self.watch invalidate]; self.watch = nil; self.live = NO; self.misses = 0;
  [self.web.configuration.userContentController removeScriptMessageHandlerForName:@"clipboard" contentWorld:WKContentWorld.pageWorld];
  [self.web stopLoading]; [self.web removeFromSuperview]; self.web = nil;
}
- (void)look {  // every few seconds while the window is open
  int port = self.info[@"port"].intValue; WKWebView *now = self.web;
  dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY, 0), ^{
    BOOL up = answering(port);
    dispatch_async(dispatch_get_main_queue(), ^{
      if (now != self.web || self.busy) return;
      if (up) { if (self.misses > 1) { self.misses = 0; [self start:nil]; } self.misses = 0; return; }      // it started again, and so it is locked again
      self.misses++;
      if (self.misses == 2) { self.unlocked = NO; [self reveal:NO]; [self closed]; [self.home working:@"Waiting for the cage to come back\u2026"]; }
      if (self.misses == 10) [self.home say:@"The cage is not running" info:nil button:@"Start" act:@"start"];
    });
  });
}
- (void)windowWillClose:(NSNotification *)n { if (!self.busy) { [self drop]; [self reveal:NO]; } }  // no viewer, no video to encode; apps keep running

// ---------- web view ----------
- (void)webView:(WKWebView *)w didFinishNavigation:(WKNavigation *)n {
  if (w != self.web) return;
  self.live = YES; [self terminalInFront]; [self reveal:self.wanted]; [self listen];
  [self.watch invalidate]; __weak Cage *me = self;
  self.watch = [NSTimer scheduledTimerWithTimeInterval:3 repeats:YES block:^(NSTimer *t) { if (me.window.occlusionState & NSWindowOcclusionStateVisible) [me look]; }]; self.watch.tolerance = 1;
}
- (void)webView:(WKWebView *)w didFailProvisionalNavigation:(WKNavigation *)n withError:(NSError *)e { if (w == self.web) [self tell:@"The window could not open" info:e.localizedDescription]; }
- (void)webViewWebContentProcessDidTerminate:(WKWebView *)w { if (w == self.web) [self load]; }
- (void)webView:(WKWebView *)w didReceiveAuthenticationChallenge:(NSURLAuthenticationChallenge *)c completionHandler:(void (^)(NSURLSessionAuthChallengeDisposition, NSURLCredential *))done { [self signIn:c then:done]; }
- (void)download:(WKDownload *)d didReceiveAuthenticationChallenge:(NSURLAuthenticationChallenge *)c completionHandler:(void (^)(NSURLSessionAuthChallengeDisposition, NSURLCredential *))done { [self signIn:c then:done]; }
- (void)signIn:(NSURLAuthenticationChallenge *)c then:(void (^)(NSURLSessionAuthChallengeDisposition, NSURLCredential *))done {
  NSURLProtectionSpace *s = c.protectionSpace;
  BOOL ours = [s.host isEqual:@"127.0.0.1"] && s.port == self.info[@"port"].integerValue && c.previousFailureCount == 0 && [s.authenticationMethod isEqual:NSURLAuthenticationMethodHTTPBasic];
  if (ours) done(NSURLSessionAuthChallengeUseCredential, [NSURLCredential credentialWithUser:@"desktop" password:self.info[@"password"] persistence:NSURLCredentialPersistenceForSession]);
  else done(NSURLSessionAuthChallengeCancelAuthenticationChallenge, nil);
}
- (void)webView:(WKWebView *)w decidePolicyForNavigationAction:(WKNavigationAction *)a decisionHandler:(void (^)(WKNavigationActionPolicy))done {
  NSURL *u = a.request.URL;
  BOOL ok = [u.scheme isEqual:@"about"] || [u.scheme isEqual:@"blob"] || ([u.scheme isEqual:@"http"] && [u.host isEqual:@"127.0.0.1"] && u.port.intValue == self.info[@"port"].intValue);
  done(!ok ? WKNavigationActionPolicyCancel : a.shouldPerformDownload ? WKNavigationActionPolicyDownload : WKNavigationActionPolicyAllow);
}
- (void)webView:(WKWebView *)w decidePolicyForNavigationResponse:(WKNavigationResponse *)r decisionHandler:(void (^)(WKNavigationResponsePolicy))done {
  done(r.canShowMIMEType ? WKNavigationResponsePolicyAllow : WKNavigationResponsePolicyDownload);
}

// ---------- files: Upload Image, Upload Files and Download Files in the panel at the side ----------
- (void)webView:(WKWebView *)w runOpenPanelWithParameters:(WKOpenPanelParameters *)p initiatedByFrame:(WKFrameInfo *)f completionHandler:(void (^)(NSArray<NSURL *> *))done {
  NSOpenPanel *o = [NSOpenPanel openPanel]; o.canChooseFiles = YES; o.canChooseDirectories = p.allowsDirectories; o.allowsMultipleSelection = p.allowsMultipleSelection;
  o.message = @"Choose what to send into the cage."; o.prompt = @"Send";
  [o beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { done(r == NSModalResponseOK ? withoutPlaces(o.URLs) : nil); }];
}
- (void)webView:(WKWebView *)w navigationAction:(WKNavigationAction *)a didBecomeDownload:(WKDownload *)d { d.delegate = self; }
- (void)webView:(WKWebView *)w navigationResponse:(WKNavigationResponse *)r didBecomeDownload:(WKDownload *)d { d.delegate = self; }
- (void)download:(WKDownload *)d decideDestinationUsingResponse:(NSURLResponse *)r suggestedFilename:(NSString *)name completionHandler:(void (^)(NSURL *))done {
  NSSavePanel *s = [NSSavePanel savePanel]; s.nameFieldStringValue = name; s.message = @"Save this file from the cage on your Mac."; s.canCreateDirectories = YES;
  s.directoryURL = [NSFileManager.defaultManager URLsForDirectory:NSDownloadsDirectory inDomains:NSUserDomainMask].firstObject;
  [s beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse ok) {
    NSURL *to = s.URL; if (ok != NSModalResponseOK || !to) { done(nil); return; }
    if ([to checkResourceIsReachableAndReturnError:nil]) [NSFileManager.defaultManager trashItemAtURL:to resultingItemURL:nil error:nil];     // you chose Replace; the old one is in the Trash
    [self.saving setObject:to forKey:d]; done(to);
  }];
}
- (void)downloadDidFinish:(WKDownload *)d {
  NSURL *f = [self.saving objectForKey:d]; [self.saving removeObjectForKey:d]; if (!f) return;
  // macOS checks a program from the cage before it opens, as it does with one from the web
  [f setResourceValue:@{ (__bridge NSString *)kLSQuarantineTypeKey : (__bridge NSString *)kLSQuarantineTypeOtherDownload, (__bridge NSString *)kLSQuarantineAgentNameKey : @"Claude Cage" } forKey:NSURLQuarantinePropertiesKey error:nil];
  [NSDistributedNotificationCenter.defaultCenter postNotificationName:@"com.apple.DownloadFileFinished" object:f.path];     // the Downloads folder in the Dock bounces
}
- (void)download:(WKDownload *)d didFailWithError:(NSError *)e resumeData:(NSData *)data {
  [self.saving removeObjectForKey:d]; if (e.code == NSURLErrorCancelled) return;
  NSAlert *a = [NSAlert new]; a.messageText = @"The file could not be saved"; a.informativeText = e.localizedDescription ?: @""; [a beginSheetModalForWindow:self.window completionHandler:nil];
}
- (void)webView:(WKWebView *)w requestMediaCapturePermissionForOrigin:(WKSecurityOrigin *)o initiatedByFrame:(WKFrameInfo *)f type:(WKMediaCaptureType)t decisionHandler:(void (^)(WKPermissionDecision))done {
  if (t != WKMediaCaptureTypeMicrophone || self.declined) { done(WKPermissionDecisionDeny); return; }
  void (^hear)(BOOL) = ^(BOOL remember) { [self hear:^(BOOL ok) { done(ok ? WKPermissionDecisionGrant : WKPermissionDecisionDeny); if (ok && remember) [self setMicrophone:YES]; }]; };
  if ([self.info[@"microphone"] isEqual:@"true"]) { hear(NO); return; }
  NSAlert *a = [NSAlert new]; a.messageText = @"Let the cage use your microphone?";
  a.informativeText = @"You pressed the microphone button, or a program in the cage wants to listen. The Microphone menu turns it off again.";
  [a addButtonWithTitle:@"Allow"]; [a addButtonWithTitle:@"Don\u2019t Allow"];
  [a beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) {
    if (r == NSAlertFirstButtonReturn) hear(YES); else { self.declined = YES; done(WKPermissionDecisionDeny); }     // not again until the window is reopened
  }];
}
// macOS asks once by itself; after a no there, only System Settings can change it
- (void)hear:(void (^)(BOOL))then {
  [AVCaptureDevice requestAccessForMediaType:AVMediaTypeAudio completionHandler:^(BOOL granted) { dispatch_async(dispatch_get_main_queue(), ^{
    then(granted); if (granted) return;
    self.declined = YES;
    NSAlert *a = [NSAlert new]; a.messageText = @"macOS is keeping the microphone from this app";
    a.informativeText = [NSString stringWithFormat:@"Turn on %@ under System Settings > Privacy & Security > Microphone, then choose Microphone in the menu again.", native() ? @"Claude Cage Native" : @"Claude Cage"];
    [a addButtonWithTitle:@"Open System Settings"]; [a addButtonWithTitle:@"Cancel"];
    if ([a runModal] == NSAlertFirstButtonReturn) [NSWorkspace.sharedWorkspace openURL:[NSURL URLWithString:@"x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone"]];
  }); }];
}
- (void)setMicrophone:(BOOL)on {
  [self run:@[ @"config", @"MICROPHONE", on ? @"true" : @"false" ] text:nil done:^(int status, NSString *out) { [self readInfo:^(BOOL ok) {
    if (!ok || !self.live) return;
    if (!on) [self load]; else if (native()) [self listen];     // reloading stops what is listening now
  }]; }];
}
- (void)listen { if (native() && [self.info[@"microphone"] isEqual:@"true"]) dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 2 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ [self.web evaluateJavaScript:@"window.cageMicrophone?.(true)" completionHandler:nil]; }); }
// Something was copied in the cage, or its full screen shortcut pressed. Only accepted while you are looking at it.
- (void)userContentController:(WKUserContentController *)u didReceiveScriptMessage:(WKScriptMessage *)m replyHandler:(void (^)(id, NSString *))reply {
  NSDictionary *d = [m.body isKindOfClass:NSDictionary.class] ? m.body : nil;
  if (!NSApp.active || !self.window.keyWindow || !d) { reply(nil, @"not in front"); return; }
  if (d[@"fullscreen"]) { [self.window toggleFullScreen:nil]; reply(@YES, nil); return; }
  NSString *text = [d[@"text"] isKindOfClass:NSString.class] ? d[@"text"] : nil, *b64 = [d[@"png"] isKindOfClass:NSString.class] ? d[@"png"] : nil;
  NSData *png = b64 ? [[NSData alloc] initWithBase64EncodedString:b64 options:0] : nil;
  if (!text && !png) { reply(nil, @"nothing to copy"); return; }
  NSPasteboard *p = NSPasteboard.generalPasteboard; [p clearContents];
  if (text) [p setString:text forType:NSPasteboardTypeString];
  if (png) [p setData:png forType:NSPasteboardTypePNG];
  reply(@YES, nil);
}

// ---------- menu actions ----------
- (void)showOutput:(NSString *)title args:(NSArray *)args then:(void (^)(int))then { [self showOutput:title running:[@[ command() ?: @"", @"-p", self.profile ] arrayByAddingObjectsFromArray:args] with:nil then:then]; }
- (void)showOutput:(NSString *)title running:(NSArray *)args with:(NSDictionary *)env then:(void (^)(int))then {
  if (!self.output) {
    self.output = [[NSPanel alloc] initWithContentRect:NSMakeRect(0, 0, 720, 460) styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskResizable backing:NSBackingStoreBuffered defer:NO];
    NSScrollView *s = [[NSScrollView alloc] initWithFrame:self.output.contentView.bounds]; s.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable; s.hasVerticalScroller = YES;
    self.outputText = [[NSTextView alloc] initWithFrame:s.bounds]; self.outputText.editable = NO; self.outputText.autoresizingMask = NSViewWidthSizable; self.outputText.textContainerInset = NSMakeSize(12, 12);
    s.documentView = self.outputText; [self.output.contentView addSubview:s]; self.output.releasedWhenClosed = NO; [self.output center];
  }
  self.output.title = title; self.outputText.string = @""; [self.output makeKeyAndOrderFront:nil];
  void (^add)(NSString *) = ^(NSString *s) {
    [self.outputText.textStorage appendAttributedString:[[NSAttributedString alloc] initWithString:s attributes:@{ NSFontAttributeName : [NSFont monospacedSystemFontOfSize:12 weight:NSFontWeightRegular], NSForegroundColorAttributeName : NSColor.textColor }]];
    [self.outputText scrollRangeToVisible:NSMakeRange(self.outputText.string.length, 0)];
  };
  [self bash:args with:env text:add done:^(int status, NSString *out) { add(status == 0 ? @"\nDone.\n" : @"\nThat did not work; see above.\n"); [self readInfo:^(BOOL ok) { if (then) then(status); }]; }];
}
- (void)restart:(id)s { [self change:@[ @"restart" ] text:@"Restarting\u2026"]; }
- (void)change:(NSArray *)args text:(NSString *)text {
  if (self.busy) return;
  self.busy = YES; self.unlocked = self.resting = NO; [self drop]; [self.lock stop]; [self.bridge stop]; [self reveal:NO]; [self closed]; [self.home working:text];
  [self run:[args.firstObject isEqual:@"restart"] ? @[ @"stop" ] : args text:nil done:^(int status, NSString *out) {
    self.busy = NO;
    if (status) [self tell:@"That did not work" info:out]; else if ([args.firstObject isEqual:@"stop"]) [self.home say:@"Stopped" info:@"Your files and logins are kept." button:@"Start" act:@"start"]; else [self start:nil];
  }];
}
- (void)stop:(id)s { [self change:@[ @"stop" ] text:@"Stopping\u2026"]; }
- (void)reload:(id)s { if (!self.busy && self.unlocked) [self load]; }
- (void)shield:(id)s { self.wanted = NO; [self reveal:NO]; if (self.unlocked && !self.aside && !self.home.ready) [self.home open:self.last ?: @{}]; }
- (void)recheck:(id)s { [self check:self]; }
- (void)updateApps:(id)s { [self showOutput:@"Updating Claude and Chrome" args:@[ @"update" ] then:nil]; }
// A newer Claude Cage, from the zip file. Its installer runs on the Mac itself, so where the file came from matters.
- (void)update:(id)s {
  NSOpenPanel *o = [NSOpenPanel openPanel]; o.message = @"Choose the claude-cage zip file of the newer version."; o.prompt = @"Install"; o.allowedContentTypes = @[ UTTypeZIP ]; o.directoryURL = [NSFileManager.defaultManager URLsForDirectory:NSDownloadsDirectory inDomains:NSUserDomainMask].firstObject;
  if ([o runModal] != NSModalResponseOK || !o.URL) return;
  NSURL *zip = o.URL, *dir = [NSFileManager.defaultManager URLForDirectory:NSItemReplacementDirectory inDomain:NSUserDomainMask appropriateForURL:[NSURL fileURLWithPath:NSHomeDirectory()] create:YES error:nil]; NSTask *t = [NSTask new]; t.executableURL = [NSURL fileURLWithPath:@"/usr/bin/ditto"]; t.arguments = @[ @"-xk", zip.path, dir.path ];
  if (!dir || ![t launchAndReturnError:nil]) return; [t waitUntilExit];
  NSURL *root = nil; for (NSURL *u in [NSFileManager.defaultManager contentsOfDirectoryAtURL:dir includingPropertiesForKeys:nil options:NSDirectoryEnumerationSkipsHiddenFiles error:nil]) if ([[u URLByAppendingPathComponent:@"install.sh"] checkResourceIsReachableAndReturnError:nil] && [[u URLByAppendingPathComponent:@"claudecage"] checkResourceIsReachableAndReturnError:nil]) root = u;
  NSString *version = root ? [NSDictionary dictionaryWithContentsOfURL:[root URLByAppendingPathComponent:@"app/Info.plist"]][@"CFBundleShortVersionString"] : nil; if (!version) { alert(self.window, @"That is not a Claude Cage zip file", nil); return; }
  NSDictionary *q = nil; [zip getResourceValue:&q forKey:NSURLQuarantinePropertiesKey error:nil]; NSString *by = [q isKindOfClass:NSDictionary.class] ? [text(q[(__bridge NSString *)kLSQuarantineAgentNameKey]) stringByReplacingOccurrencesOfString:@"\\x20" withString:@" "] : @"";
  BOOL inside = [by hasPrefix:@"Claude Cage"] || (self.shared && [zip.URLByResolvingSymlinksInPath.path hasPrefix:[self.shared stringByAppendingString:@"/"]]);
  NSAlert *a = [NSAlert new]; a.messageText = [NSString stringWithFormat:@"Install Claude Cage %@?", version]; a.alertStyle = inside ? NSAlertStyleCritical : NSAlertStyleInformational;
  a.informativeText = inside ? @"This file came out of the cage, so any program in there could have changed it, and its installer runs on your Mac with full access. Install it only if you downloaded it yourself, just now, from someone you trust." : @"Keep your VPN connected. The app closes when it is done and opens again. Your files and logins stay.";
  [a addButtonWithTitle:inside ? @"Cancel" : @"Install"]; [a addButtonWithTitle:inside ? @"Install Anyway" : @"Cancel"]; if ([a runModal] != (inside ? NSAlertSecondButtonReturn : NSAlertFirstButtonReturn)) return;
  [self showOutput:[@"Installing " stringByAppendingString:version] running:@[ [root.path stringByAppendingPathComponent:@"install.sh"] ] with:@{ @"CAGE_APP_PID" : [NSString stringWithFormat:@"%d", getpid()] } then:^(int status) {
    if (status) return; NSURL *me = NSBundle.mainBundle.bundleURL; NSTask *n = [NSTask new]; n.executableURL = [NSURL fileURLWithPath:@"/bin/sh"]; n.arguments = @[ @"-c", @"sleep 1.5; exec /usr/bin/open \"$0\"", me.path ]; if ([n launchAndReturnError:nil]) { self.leaving = YES; [NSApp terminate:nil]; }
  }];
}
- (void)logs:(id)s { [self showOutput:@"Log" args:@[ @"logs" ] then:nil]; }
- (void)folder:(id)s { if (self.info[@"folder"]) [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:self.info[@"folder"] isDirectory:YES]]; }
- (void)terminal:(id)s { [self terminalIn:nil]; }
- (void)terminalIn:(NSString *)folder {
  NSString *f = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"claudecage-%@%lx.command", self.profile, (unsigned long)folder.hash]];
  NSString *body = [NSString stringWithFormat:@"#!/bin/bash\nclear; exec '%@' -p %@ %@claude\n", [command() stringByReplacingOccurrencesOfString:@"'" withString:@"'\\''"], self.profile, folder ? [NSString stringWithFormat:@"-d '%@' ", [folder stringByReplacingOccurrencesOfString:@"'" withString:@"'\\''"]] : @""];
  if ([body writeToFile:f atomically:YES encoding:NSUTF8StringEncoding error:nil] && [NSFileManager.defaultManager setAttributes:@{ NSFilePosixPermissions : @0700 } ofItemAtPath:f error:nil]) [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:f]];
}
- (void)addFolder:(id)s {}
- (void)askWhere:(id)s { NSUserDefaults *u = NSUserDefaults.standardUserDefaults; [u setBool:![u boolForKey:@"AskWhere"] forKey:@"AskWhere"]; }
- (void)allFiles:(id)s {
  BOOL on = [self.info[@"files"] isEqual:@"on"]; NSAlert *a = [NSAlert new]; a.messageText = on ? @"Take your files out of Claude\u2019s reach?" : @"Let Claude work in all your files?";
  a.informativeText = on ? @"Claude then only sees the shared folder, and copies of folders you connect." : @"Claude reads and changes your files where they are. It does not get to see what macOS and your apps keep about you, or files with passwords and keys. What it changes or deletes can be undone for 30 days.";
  [a addButtonWithTitle:on ? @"Take Out" : @"Let Claude"]; [a addButtonWithTitle:@"Cancel"];
  [a beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r != NSAlertFirstButtonReturn) return; if (on) { [self.files stop]; self.direct = NO; } [self run:@[ @"mac", on ? @"off" : @"on" ] text:nil done:^(int st, NSString *o) { [self readInfo:^(BOOL ok) { if (self.unlocked) [self folders]; [self filed:@{ @"switched" : @YES }]; }]; }]; }];
}
- (void)microphone:(id)s {
  if ([self.info[@"microphone"] isEqual:@"true"]) { [self setMicrophone:NO]; return; }
  self.declined = NO; [self hear:^(BOOL ok) { if (ok) [self setMicrophone:YES]; }];
}
- (void)login:(id)s { [self run:@[ @"login", [self.info[@"login"] isEqual:@"on"] ? @"off" : @"on" ] text:nil done:^(int status, NSString *out) { [self readInfo:^(BOOL ok) {}]; }]; }
- (void)native:(id)s {
  if ([self.info[@"native"] isEqual:@"on"]) { [self showOutput:@"Native Mac Commands" args:@[ @"native", @"off" ] then:nil]; return; }
  NSAlert *a = [NSAlert new]; a.messageText = @"Let Claude run commands on the Mac itself?";
  a.informativeText = @"They run at full speed inside a macOS sandbox, with only the shared folder and your proxy.\n\nThey can see this Mac's name, your account name and full name, and the macOS version. They cannot read your other files, serial numbers, network addresses, keychain or clipboard, or control apps.\n\nClaude Cage first tries to break out of that sandbox, and leaves this off if anything gets through. The desktop restarts.";
  [a addButtonWithTitle:@"Turn On"]; [a addButtonWithTitle:@"Cancel"];
  if ([a runModal] == NSAlertFirstButtonReturn) [self showOutput:@"Native Mac Commands" args:@[ @"-y", @"native", @"on" ] then:nil];
}
- (BOOL)validateMenuItem:(NSMenuItem *)i {
  if (i.action == @selector(addFolder:)) i.title = [self.info[@"files"] isEqual:@"on"] ? @"Open Folder in Claude Code\u2026" : @"Open Folder\u2026";
  if (i.action == @selector(allFiles:)) i.state = [self.info[@"files"] isEqual:@"on"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(askWhere:)) i.state = [NSUserDefaults.standardUserDefaults boolForKey:@"AskWhere"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(native:)) i.state = [self.info[@"native"] isEqual:@"on"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(microphone:)) i.state = [self.info[@"microphone"] isEqual:@"true"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(login:)) i.state = [self.info[@"login"] isEqual:@"on"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(folder:)) return self.info != nil;
  if (i.action == @selector(reload:) || i.action == @selector(updateApps:) || i.action == @selector(terminal:) || i.action == @selector(addFolder:)) return self.unlocked && !self.busy;
  return self.info != nil && !self.busy;
}
@end

static BOOL codeInTerminal(void) {
  NSTask *t = [NSTask new]; t.executableURL = [NSURL fileURLWithPath:@"/usr/bin/pgrep"]; t.arguments = @[ @"-f", @"claudecage( -[pd] [^ ]+)* claude( |$)" ]; t.standardOutput = NSFileHandle.fileHandleWithNullDevice;
  if (![t launchAndReturnError:nil]) return NO; [t waitUntilExit]; return t.terminationStatus == 0;
}

@interface App : NSObject <NSApplicationDelegate>
@property (strong) NSMutableDictionary<NSString *, Cage *> *cages;
@property (strong) nw_path_monitor_t net;
@property BOOL keep;
@end

@implementation App
- (Cage *)front {
  for (Cage *c in self.cages.allValues) if (c.window == NSApp.mainWindow || c.window == NSApp.keyWindow || (c.output && c.output == NSApp.keyWindow)) return c;
  return self.cages[@"default"] ?: self.cages.allValues.firstObject;
}
- (void)openProfile:(NSString *)name {
  NSCharacterSet *allowed = [NSCharacterSet characterSetWithCharactersInString:@"abcdefghijklmnopqrstuvwxyz0123456789-"];
  if (!name.length || [name rangeOfCharacterFromSet:allowed.invertedSet].location != NSNotFound) return;
  if (!self.cages[name]) self.cages[name] = [[(native() ? Native.class : Cage.class) alloc] initWithProfile:name];
  [self.cages[name] open];
}
- (void)application:(NSApplication *)a openURLs:(NSArray<NSURL *> *)urls { for (NSURL *u in urls) if ([u.scheme isEqual:native() ? @"goldcage-native" : @"goldcage"]) [self openProfile:u.host]; }
- (void)applicationWillFinishLaunching:(NSNotification *)n { self.cages = [NSMutableDictionary dictionary]; [self buildMenu]; }
- (void)applicationDidFinishLaunching:(NSNotification *)n {
  dispatch_async(dispatch_get_main_queue(), ^{ if (!self.cages.count) [self openProfile:@"default"]; });
  // The page would otherwise take these for the desktop. Everything else, Cmd-W and Cmd-T included, goes to the cage.
  [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskKeyDown handler:^NSEvent *(NSEvent *e) {
    NSEventModifierFlags m = e.modifierFlags & (NSEventModifierFlagCommand | NSEventModifierFlagOption | NSEventModifierFlagControl | NSEventModifierFlagShift);
    NSString *k = e.charactersIgnoringModifiers.lowercaseString; if (!k.length || !(m & NSEventModifierFlagCommand)) return e;
    Cage *c = [self front]; BOOL inside = c.shown && c.window.keyWindow && [c.window.firstResponder isKindOfClass:NSView.class] && [(NSView *)c.window.firstResponder isDescendantOf:c.web];
    if (inside && m == NSEventModifierFlagCommand && [k isEqual:@"v"]) { NSArray *f = filesOn(NSPasteboard.generalPasteboard); if (f.count) { if (!e.isARepeat) [c sendFiles:f]; return nil; } }
    if (native() && (m == (NSEventModifierFlagCommand | NSEventModifierFlagShift) && [k isEqual:@"o"])) return [NSApp.mainMenu performKeyEquivalent:e] ? nil : e;
    if (native() && (m == (NSEventModifierFlagCommand | NSEventModifierFlagOption) && [@"123" containsString:k])) return [NSApp.mainMenu performKeyEquivalent:e] ? nil : e;
    if (native() && inside && m == NSEventModifierFlagCommand && [k isEqual:@"w"] && ![c.front containsString:@"chrom"] && ![c.front containsString:@"terminal"]) { [c.window performClose:nil]; return nil; }      // Claude's own window is this one
    BOOL mac = (m == NSEventModifierFlagCommand && [@"qhm`" containsString:k]) || (m == (NSEventModifierFlagCommand | NSEventModifierFlagOption) && [@"qh" containsString:k]) || (m == (NSEventModifierFlagCommand | NSEventModifierFlagControl) && [k isEqual:@"f"]);
    return mac && [NSApp.mainMenu performKeyEquivalent:e] ? nil : e;
  }];
  // Another Wi-Fi, a cable, a VPN going on or off: have the gateway look at once instead of within half a minute
  self.net = nw_path_monitor_create(); nw_path_monitor_set_queue(self.net, dispatch_get_main_queue()); __block BOOL first = YES; __weak App *me = self;
  nw_path_monitor_set_update_handler(self.net, ^(nw_path_t p) { if (first) { first = NO; return; } [NSObject cancelPreviousPerformRequestsWithTarget:me selector:@selector(netChanged) object:nil]; [me performSelector:@selector(netChanged) withObject:nil afterDelay:0.4]; });
  nw_path_monitor_start(self.net);
}
- (void)netChanged { for (Cage *c in self.cages.allValues) [c lookNow]; }
// Quitting Claude Cage Native also stops the cage, unless something else still shows it
- (NSApplicationTerminateReply)applicationShouldTerminate:(NSApplication *)a {
  Cage *c = [self front]; if (!native() || self.keep || !c || c.leaving || !c.info || [NSRunningApplication runningApplicationsWithBundleIdentifier:@"local.goldcage.app"].count) return NSTerminateNow;
  if (codeInTerminal()) {
    NSAlert *q = [NSAlert new]; q.messageText = @"Claude Code is still running in Terminal"; q.informativeText = @"Quitting stops the cage, and with it what Claude Code is doing there.";
    [q addButtonWithTitle:@"Quit and Keep It Running"]; [q addButtonWithTitle:@"Stop Everything"]; [q addButtonWithTitle:@"Cancel"]; NSModalResponse r = [q runModal];
    if (r == NSAlertFirstButtonReturn) return NSTerminateNow; if (r != NSAlertSecondButtonReturn) return NSTerminateCancel;
  }
  self.keep = YES; [c.window makeKeyAndOrderFront:nil]; c.busy = YES; [c drop]; [c.lock stop]; [c.bridge stop]; [c reveal:NO]; [c closed]; [c.home working:@"Stopping\u2026"];
  [c run:@[ @"stop" ] text:nil done:^(int status, NSString *out) { [c.files stop]; [NSApp replyToApplicationShouldTerminate:YES]; }]; return NSTerminateLater;
}
- (void)applicationWillTerminate:(NSNotification *)n { for (Cage *c in self.cages.allValues) if (!c.leaving) [c.files leave]; }      // programs in the cage may be at work in your files
- (void)quitKeeping:(id)s { self.keep = YES; [NSApp terminate:nil]; }
- (BOOL)applicationShouldHandleReopen:(NSApplication *)a hasVisibleWindows:(BOOL)v { if (!v) { Cage *c = [self front]; if (c) [c open]; else [self openProfile:@"default"]; } return YES; }
- (BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication *)a { return NO; }
- (BOOL)applicationSupportsSecureRestorableState:(NSApplication *)a { return YES; }
- (void)stopAndQuit:(id)s {
  Cage *c = [self front]; if (!c) { [NSApp terminate:nil]; return; }
  if (c.busy) return; c.busy = YES; [c drop]; [c reveal:NO]; [c.home working:@"Stopping\u2026"];
  [c run:@[ @"stop" ] text:nil done:^(int status, NSString *out) { [c.files stop]; [NSApp terminate:nil]; }];
}
- (NSMenu *)applicationDockMenu:(NSApplication *)a {
  NSMenu *m = [NSMenu new]; NSMenuItem *i = [m addItemWithTitle:@"Show Shared Folder in Finder" action:@selector(forward:) keyEquivalent:@""];
  i.target = self; i.representedObject = @"folder:"; return m;
}
- (void)forward:(NSMenuItem *)i { Cage *c = [self front]; SEL a = NSSelectorFromString(i.representedObject); if (c) [NSApp sendAction:a to:c from:i]; }
- (BOOL)validateMenuItem:(NSMenuItem *)i {
  if (i.action != @selector(forward:)) return YES;
  Cage *c = [self front]; NSMenuItem *probe = [[NSMenuItem alloc] initWithTitle:@"" action:NSSelectorFromString(i.representedObject) keyEquivalent:@""];
  BOOL ok = c && [c validateMenuItem:probe]; i.state = probe.state; return ok;
}
- (void)buildMenu {
  NSMenu *bar = [NSMenu new]; NSString *me = native() ? @"Claude Cage Native" : @"Claude Cage"; NSEventModifierFlags cmd = NSEventModifierFlagCommand, opt = NSEventModifierFlagOption;
  NSMenu *(^menu)(NSString *) = ^(NSString *t) { NSMenuItem *i = [NSMenuItem new]; NSMenu *m = [[NSMenu alloc] initWithTitle:t]; i.submenu = m; [bar addItem:i]; return m; };
  NSMenuItem *(^cage)(NSMenu *, NSString *, NSString *) = ^(NSMenu *m, NSString *t, NSString *sel) { NSMenuItem *i = [m addItemWithTitle:t action:@selector(forward:) keyEquivalent:@""]; i.target = self; i.representedObject = sel; return i; };
  void (^key)(NSMenuItem *, NSString *, NSEventModifierFlags) = ^(NSMenuItem *i, NSString *k, NSEventModifierFlags f) { i.keyEquivalent = k; i.keyEquivalentModifierMask = f; };
  void (^gap)(NSMenu *) = ^(NSMenu *m) { [m addItem:NSMenuItem.separatorItem]; };
  NSMenu *m = menu(me);
  [m addItemWithTitle:[@"About " stringByAppendingString:me] action:@selector(orderFrontStandardAboutPanel:) keyEquivalent:@""]; cage(m, @"Install Update\u2026", @"update:"); gap(m);
  cage(m, @"Start When I Log In", @"login:"); gap(m);
  [m addItemWithTitle:[@"Hide " stringByAppendingString:me] action:@selector(hide:) keyEquivalent:@"h"];
  key([m addItemWithTitle:@"Hide Others" action:@selector(hideOtherApplications:) keyEquivalent:@""], @"h", cmd | opt);
  [m addItemWithTitle:@"Show All" action:@selector(unhideAllApplications:) keyEquivalent:@""]; gap(m);
  if (native()) { [m addItemWithTitle:@"Quit" action:@selector(terminate:) keyEquivalent:@"q"]; NSMenuItem *q = [m addItemWithTitle:@"Quit and Keep Claude Running" action:@selector(quitKeeping:) keyEquivalent:@""]; key(q, @"q", cmd | opt); q.target = self; }
  else { [m addItemWithTitle:@"Quit (Desktop Keeps Running)" action:@selector(terminate:) keyEquivalent:@"q"]; NSMenuItem *q = [m addItemWithTitle:@"Stop Desktop and Quit" action:@selector(stopAndQuit:) keyEquivalent:@""]; key(q, @"q", cmd | opt); q.target = self; }
  if (native()) { m = menu(@"File"); key(cage(m, @"Open Folder\u2026", @"addFolder:"), @"o", cmd | NSEventModifierFlagShift); gap(m); cage(m, @"Claude Works in All My Files", @"allFiles:"); cage(m, @"Ask Where to Save", @"askWhere:"); gap(m); cage(m, @"Show Shared Folder in Finder", @"folder:"); }
  m = menu(@"Edit");
  [m addItemWithTitle:@"Cut" action:@selector(cut:) keyEquivalent:@"x"]; [m addItemWithTitle:@"Copy" action:@selector(copy:) keyEquivalent:@"c"];
  [m addItemWithTitle:@"Paste" action:@selector(paste:) keyEquivalent:@"v"]; [m addItemWithTitle:@"Select All" action:@selector(selectAll:) keyEquivalent:@"a"];
  if (native()) {
    m = menu(@"View"); key(cage(m, @"Home", @"shield:"), @"1", cmd | opt); key(cage(m, @"Claude", @"claude:"), @"2", cmd | opt); key(cage(m, @"Browser", @"browser:"), @"3", cmd | opt); gap(m);
    key([m addItemWithTitle:@"Show or Hide Sidebar" action:@selector(toggleSidebar:) keyEquivalent:@""], @"s", cmd | NSEventModifierFlagControl);
    m = menu(@"Cage"); cage(m, @"Claude Code in Terminal", @"terminal:"); gap(m); cage(m, @"Check Again", @"recheck:"); cage(m, @"Microphone", @"microphone:"); gap(m);
    cage(m, @"Update Claude and Chrome", @"updateApps:"); cage(m, @"Reload Window", @"reload:"); cage(m, @"Restart", @"restart:"); cage(m, @"Stop", @"stop:"); gap(m); cage(m, @"Show Log", @"logs:");
  } else {
    m = menu(@"Desktop");
    cage(m, @"Claude Code in Terminal", @"terminal:"); cage(m, @"Claude Works in All My Files", @"allFiles:"); cage(m, @"Show Shared Folder in Finder", @"folder:"); gap(m);
    cage(m, @"Safety Page", @"shield:"); cage(m, @"Check Again", @"recheck:"); cage(m, @"Microphone", @"microphone:"); cage(m, @"Native Mac Commands", @"native:"); gap(m);
    cage(m, @"Update Claude and Chrome", @"updateApps:"); cage(m, @"Reload Window", @"reload:"); cage(m, @"Restart Desktop", @"restart:"); cage(m, @"Stop Desktop", @"stop:"); gap(m);
    cage(m, @"Show Log", @"logs:");
  }
  m = menu(@"Window");
  [m addItemWithTitle:@"Minimize" action:@selector(performMiniaturize:) keyEquivalent:@"m"]; [m addItemWithTitle:@"Zoom" action:@selector(performZoom:) keyEquivalent:@""];
  [m addItemWithTitle:@"Close" action:@selector(performClose:) keyEquivalent:@""];
  key([m addItemWithTitle:@"Enter Full Screen" action:@selector(toggleFullScreen:) keyEquivalent:@""], @"f", cmd | NSEventModifierFlagControl);
  NSApp.mainMenu = bar; NSApp.windowsMenu = m;
}
@end

int main(void) {
  @autoreleasepool {
    // Holding a key down repeats it, as on a PC, instead of offering accents (hold Option for those)
    [NSUserDefaults.standardUserDefaults registerDefaults:@{ @"ApplePressAndHoldEnabled" : @NO }];
    static App *app; app = [App new];
    [NSApplication sharedApplication].delegate = app; [NSApp setActivationPolicy:NSApplicationActivationPolicyRegular]; [NSApp run];
  }
  return 0;
}
