// Claude Cage.app: the window onto the desktop, plus menus for the claudecage command. Built on your Mac by install.sh.
//
// The page shown here comes from inside the cage, so it is not trusted. It can only talk to the cage: every other
// address is blocked, WebRTC is off, and the Mac's clipboard is handed over only when you press Cmd-V. Files go in or
// out only through a macOS dialog, so the page never picks one by itself.
#import <Cocoa/Cocoa.h>
#import <WebKit/WebKit.h>
#import <AVFoundation/AVFoundation.h>
#import <CoreServices/CoreServices.h>
#import <arpa/inet.h>
#import <sys/socket.h>
#import <sys/time.h>

static NSString *command(void) { return [NSBundle.mainBundle objectForInfoDictionaryKey:@"GoldCageCommand"]; }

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

@interface Cage : NSObject <NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate, WKScriptMessageHandlerWithReply>
@property (copy) NSString *profile;
@property (strong) NSWindow *window;
@property (strong) WKWebView *web;
@property (strong) NSView *cover;
@property (strong) NSTextField *message;
@property (strong) NSProgressIndicator *spinner;
@property (strong) NSButton *button;
@property (strong) NSPanel *output;
@property (strong) NSTextView *outputText;
@property (strong) NSDictionary<NSString *, NSString *> *info;
@property (strong) NSTimer *watch;
@property (strong) NSMapTable<WKDownload *, NSURL *> *saving;
@property BOOL live, busy, declined;
@property int misses;
@end

@implementation Cage

- (instancetype)initWithProfile:(NSString *)profile {
  if (!(self = [super init])) return nil;
  self.profile = profile; self.saving = [NSMapTable strongToStrongObjectsMapTable];
  NSRect screen = NSScreen.mainScreen.visibleFrame;
  NSRect r = NSMakeRect(0, 0, MIN(1440, screen.size.width), MIN(900, screen.size.height));
  self.window = [[NSWindow alloc] initWithContentRect:r styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskResizable backing:NSBackingStoreBuffered defer:NO];
  self.window.title = [profile isEqual:@"default"] ? @"Claude Cage" : [@"Claude Cage: " stringByAppendingString:profile];
  self.window.releasedWhenClosed = NO; self.window.delegate = self; self.window.minSize = NSMakeSize(640, 400);
  self.window.collectionBehavior = NSWindowCollectionBehaviorFullScreenPrimary; self.window.backgroundColor = NSColor.blackColor;
  [self.window center]; [self.window setFrameAutosaveName:[@"cage-" stringByAppendingString:profile]];

  self.cover = [[NSView alloc] initWithFrame:self.window.contentView.bounds]; self.cover.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
  self.message = [NSTextField wrappingLabelWithString:@""]; self.message.alignment = NSTextAlignmentCenter; self.message.textColor = NSColor.whiteColor; self.message.selectable = YES;
  self.spinner = [NSProgressIndicator new]; self.spinner.style = NSProgressIndicatorStyleSpinning; self.spinner.displayedWhenStopped = NO;
  self.spinner.appearance = [NSAppearance appearanceNamed:NSAppearanceNameDarkAqua];
  self.button = [NSButton buttonWithTitle:@"Start" target:self action:@selector(start:)];
  NSStackView *stack = [NSStackView stackViewWithViews:@[ self.spinner, self.message, self.button ]];
  stack.orientation = NSUserInterfaceLayoutOrientationVertical; stack.spacing = 16; stack.translatesAutoresizingMaskIntoConstraints = NO;
  [self.cover addSubview:stack]; [self.window.contentView addSubview:self.cover];
  [NSLayoutConstraint activateConstraints:@[ [stack.centerXAnchor constraintEqualToAnchor:self.cover.centerXAnchor], [stack.centerYAnchor constraintEqualToAnchor:self.cover.centerYAnchor], [self.message.widthAnchor constraintLessThanOrEqualToConstant:560] ]];
  return self;
}

// ---------- the claudecage command ----------
- (void)run:(NSArray<NSString *> *)args text:(void (^)(NSString *))text done:(void (^)(int, NSString *))done {
  NSTask *task = [NSTask new]; NSPipe *pipe = [NSPipe pipe];
  task.executableURL = [NSURL fileURLWithPath:@"/bin/bash"];
  task.arguments = [@[ command() ?: @"", @"-p", self.profile ] arrayByAddingObjectsFromArray:args];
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
    if (status == 0) self.info = d; else [self show:out busy:NO button:@"Try Again"];
    then(status == 0);
  }];
}

// ---------- opening, watching, closing ----------
- (void)show:(NSString *)text busy:(BOOL)busy button:(NSString *)title {
  self.live = NO; self.web.hidden = YES; self.cover.hidden = NO; self.message.stringValue = text;
  if (busy) [self.spinner startAnimation:nil]; else [self.spinner stopAnimation:nil];
  self.button.hidden = !title; if (title) self.button.title = title;
}
- (void)open {
  [self.window makeKeyAndOrderFront:nil]; [NSApp activateIgnoringOtherApps:YES];
  if (!self.live && !self.busy) [self start:nil];
}
- (void)start:(id)sender {
  if (self.busy) return;
  self.busy = YES; [self show:@"Starting…" busy:YES button:nil];
  [self readInfo:^(BOOL ok) {
    if (!ok) { self.busy = NO; return; }
    int port = self.info[@"port"].intValue;
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
      BOOL up = answering(port);
      dispatch_async(dispatch_get_main_queue(), ^{
        if (up) { self.busy = NO; [self load]; return; }
        [self run:@[ @"start" ] text:^(NSString *s) { NSString *l = [s componentsSeparatedByString:@"\n"].firstObject; if (l.length) self.message.stringValue = l; } done:^(int status, NSString *out) {
          self.busy = NO;
          if (status == 0) [self load]; else [self show:out.length > 1500 ? [out substringFromIndex:out.length - 1500] : out busy:NO button:@"Try Again"];
        }];
      });
    });
  }];
}
- (void)load {
  NSString *host = [NSString stringWithFormat:@"127\\\\.0\\\\.0\\\\.1:%@/", self.info[@"port"]];
  NSMutableArray *rules = [NSMutableArray arrayWithObject:@"{\"trigger\":{\"url-filter\":\".*\"},\"action\":{\"type\":\"block\"}}"];
  for (NSString *ok in @[ [@"^http://" stringByAppendingString:host], [@"^ws://" stringByAppendingString:host], @"^blob:" ])
    [rules addObject:[NSString stringWithFormat:@"{\"trigger\":{\"url-filter\":\"%@\"},\"action\":{\"type\":\"ignore-previous-rules\"}}", ok]];
  NSString *json = [NSString stringWithFormat:@"[%@]", [rules componentsJoinedByString:@","]];
  [WKContentRuleListStore.defaultStore compileContentRuleListForIdentifier:[@"cage-" stringByAppendingString:self.profile] encodedContentRuleList:json completionHandler:^(WKContentRuleList *list, NSError *error) {
    if (!list) { [self show:[NSString stringWithFormat:@"The window could not be locked down, so it was not opened.\n%@", error.localizedDescription] busy:NO button:@"Try Again"]; return; }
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
  if (js) [c.userContentController addUserScript:[[WKUserScript alloc] initWithSource:js injectionTime:WKUserScriptInjectionTimeAtDocumentStart forMainFrameOnly:NO]];
  self.web = [[WKWebView alloc] initWithFrame:self.window.contentView.bounds configuration:c];
  self.web.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable; self.web.navigationDelegate = self; self.web.UIDelegate = self; self.web.hidden = YES;
  [self.window.contentView addSubview:self.web positioned:NSWindowBelow relativeTo:self.cover];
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
      if (up) { if (self.misses > 1) [self load]; self.misses = 0; return; }
      self.misses++;
      if (self.misses == 2) [self show:@"Waiting for the desktop to come back…" busy:YES button:nil];
      if (self.misses == 10) [self show:@"The desktop is not running." busy:NO button:@"Start"];
    });
  });
}
- (void)windowWillClose:(NSNotification *)n { if (!self.busy) { [self drop]; [self show:@"" busy:NO button:nil]; } }  // no viewer, no video to encode; apps keep running

// ---------- web view ----------
- (void)webView:(WKWebView *)w didFinishNavigation:(WKNavigation *)n {
  if (w != self.web) return;
  self.live = YES; self.cover.hidden = YES; w.hidden = NO; [self.spinner stopAnimation:nil]; [self.window makeFirstResponder:w];
  [self.watch invalidate]; __weak Cage *me = self;
  self.watch = [NSTimer scheduledTimerWithTimeInterval:3 repeats:YES block:^(NSTimer *t) { if (me.window.occlusionState & NSWindowOcclusionStateVisible) [me look]; }]; self.watch.tolerance = 1;
}
- (void)webView:(WKWebView *)w didFailProvisionalNavigation:(WKNavigation *)n withError:(NSError *)e { if (w == self.web) [self show:e.localizedDescription busy:NO button:@"Try Again"]; }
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
  [o beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { done(r == NSModalResponseOK ? o.URLs : nil); }];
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
  a.informativeText = @"You pressed the microphone button, or a program in the cage wants to listen. Desktop > Microphone turns it off again.";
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
    NSAlert *a = [NSAlert new]; a.messageText = @"macOS is keeping the microphone from Claude Cage";
    a.informativeText = @"Turn on Claude Cage under System Settings > Privacy & Security > Microphone, then choose Desktop > Microphone.";
    [a addButtonWithTitle:@"Open System Settings"]; [a addButtonWithTitle:@"Cancel"];
    if ([a runModal] == NSAlertFirstButtonReturn) [NSWorkspace.sharedWorkspace openURL:[NSURL URLWithString:@"x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone"]];
  }); }];
}
- (void)setMicrophone:(BOOL)on {
  [self run:@[ @"config", @"MICROPHONE", on ? @"true" : @"false" ] text:nil done:^(int status, NSString *out) { [self readInfo:^(BOOL ok) { if (ok && self.live && !on) [self load]; }]; }];     // reloading stops what is listening now
}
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
- (void)showOutput:(NSString *)title args:(NSArray *)args then:(void (^)(int))then {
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
  [self run:args text:add done:^(int status, NSString *out) { add(status == 0 ? @"\nDone.\n" : @"\nThat did not work; see above.\n"); [self readInfo:^(BOOL ok) { if (then) then(status); }]; }];
}
- (void)restart:(id)s { [self change:@[ @"restart" ] text:@"Restarting…" title:@"Restart"]; }
- (void)change:(NSArray *)args text:(NSString *)text title:(NSString *)title {
  if (self.busy) return;
  self.busy = YES; [self drop]; [self show:text busy:YES button:nil];
  [self run:args text:nil done:^(int status, NSString *out) {
    self.busy = NO;
    if (status) [self show:out busy:NO button:@"Try Again"]; else if ([args.firstObject isEqual:@"stop"]) [self show:@"Stopped." busy:NO button:@"Start"]; else [self start:nil];
  }];
}
- (void)stop:(id)s { [self change:@[ @"stop" ] text:@"Stopping…" title:@"Stop"]; }
- (void)reload:(id)s { if (!self.busy) { [self show:@"Reloading…" busy:YES button:nil]; [self start:nil]; } }
- (void)check:(id)s { [self showOutput:@"Safety Check" args:@[ @"check" ] then:nil]; }
- (void)updateApps:(id)s { [self showOutput:@"Updating Claude and Chrome" args:@[ @"update" ] then:nil]; }
- (void)logs:(id)s { [self showOutput:@"Log" args:@[ @"logs" ] then:nil]; }
- (void)folder:(id)s { if (self.info[@"folder"]) [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:self.info[@"folder"] isDirectory:YES]]; }
- (void)terminal:(id)s {
  NSString *f = [NSTemporaryDirectory() stringByAppendingPathComponent:[NSString stringWithFormat:@"claudecage-%@.command", self.profile]];
  NSString *body = [NSString stringWithFormat:@"#!/bin/bash\nclear; exec '%@' -p %@ claude\n", [command() stringByReplacingOccurrencesOfString:@"'" withString:@"'\\''"], self.profile];
  if ([body writeToFile:f atomically:YES encoding:NSUTF8StringEncoding error:nil] && [NSFileManager.defaultManager setAttributes:@{ NSFilePosixPermissions : @0700 } ofItemAtPath:f error:nil]) [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:f]];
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
  if (i.action == @selector(native:)) i.state = [self.info[@"native"] isEqual:@"on"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(microphone:)) i.state = [self.info[@"microphone"] isEqual:@"true"] ? NSControlStateValueOn : NSControlStateValueOff;
  if (i.action == @selector(login:)) i.state = [self.info[@"login"] isEqual:@"on"] ? NSControlStateValueOn : NSControlStateValueOff;
  return self.info != nil && !self.busy;
}
@end

@interface App : NSObject <NSApplicationDelegate>
@property (strong) NSMutableDictionary<NSString *, Cage *> *cages;
@end

@implementation App
- (Cage *)front {
  for (Cage *c in self.cages.allValues) if (c.window == NSApp.mainWindow || c.window == NSApp.keyWindow || (c.output && c.output == NSApp.keyWindow)) return c;
  return self.cages[@"default"] ?: self.cages.allValues.firstObject;
}
- (void)openProfile:(NSString *)name {
  NSCharacterSet *allowed = [NSCharacterSet characterSetWithCharactersInString:@"abcdefghijklmnopqrstuvwxyz0123456789-"];
  if (!name.length || [name rangeOfCharacterFromSet:allowed.invertedSet].location != NSNotFound) return;
  if (!self.cages[name]) self.cages[name] = [[Cage alloc] initWithProfile:name];
  [self.cages[name] open];
}
- (void)application:(NSApplication *)a openURLs:(NSArray<NSURL *> *)urls { for (NSURL *u in urls) if ([u.scheme isEqual:@"goldcage"]) [self openProfile:u.host]; }
- (void)applicationWillFinishLaunching:(NSNotification *)n { self.cages = [NSMutableDictionary dictionary]; [self buildMenu]; }
- (void)applicationDidFinishLaunching:(NSNotification *)n {
  dispatch_async(dispatch_get_main_queue(), ^{ if (!self.cages.count) [self openProfile:@"default"]; });
  // The page would otherwise take these for the desktop. Everything else, Cmd-W and Cmd-T included, goes to the cage.
  [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskKeyDown handler:^NSEvent *(NSEvent *e) {
    NSEventModifierFlags m = e.modifierFlags & (NSEventModifierFlagCommand | NSEventModifierFlagOption | NSEventModifierFlagControl | NSEventModifierFlagShift);
    NSString *k = e.charactersIgnoringModifiers.lowercaseString; if (!k.length || !(m & NSEventModifierFlagCommand)) return e;
    BOOL mac = (m == NSEventModifierFlagCommand && [@"qhm`" containsString:k]) || (m == (NSEventModifierFlagCommand | NSEventModifierFlagOption) && [@"qh" containsString:k]) || (m == (NSEventModifierFlagCommand | NSEventModifierFlagControl) && [k isEqual:@"f"]);
    return mac && [NSApp.mainMenu performKeyEquivalent:e] ? nil : e;
  }];
}
- (BOOL)applicationShouldHandleReopen:(NSApplication *)a hasVisibleWindows:(BOOL)v { if (!v) { Cage *c = [self front]; if (c) [c open]; else [self openProfile:@"default"]; } return YES; }
- (BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication *)a { return NO; }
- (BOOL)applicationSupportsSecureRestorableState:(NSApplication *)a { return YES; }
- (void)stopAndQuit:(id)s {
  Cage *c = [self front]; if (!c) { [NSApp terminate:nil]; return; }
  if (c.busy) return; c.busy = YES; [c drop]; [c show:@"Stopping…" busy:YES button:nil];
  [c run:@[ @"stop" ] text:nil done:^(int status, NSString *out) { [NSApp terminate:nil]; }];
}
- (NSMenu *)applicationDockMenu:(NSApplication *)a {
  NSMenu *m = [NSMenu new]; NSMenuItem *i = [m addItemWithTitle:@"Show My Files in Finder" action:@selector(forward:) keyEquivalent:@""];
  i.target = self; i.representedObject = @"folder:"; return m;
}
- (void)forward:(NSMenuItem *)i { Cage *c = [self front]; SEL a = NSSelectorFromString(i.representedObject); if (c) [NSApp sendAction:a to:c from:i]; }
- (BOOL)validateMenuItem:(NSMenuItem *)i {
  if (i.action != @selector(forward:)) return YES;
  Cage *c = [self front]; NSMenuItem *probe = [[NSMenuItem alloc] initWithTitle:@"" action:NSSelectorFromString(i.representedObject) keyEquivalent:@""];
  BOOL ok = c && [c validateMenuItem:probe]; i.state = probe.state; return ok;
}
- (void)buildMenu {
  NSMenu *bar = [NSMenu new];
  NSMenu *(^menu)(NSString *) = ^(NSString *t) { NSMenuItem *i = [NSMenuItem new]; NSMenu *m = [[NSMenu alloc] initWithTitle:t]; i.submenu = m; [bar addItem:i]; return m; };
  void (^cage)(NSMenu *, NSString *, NSString *) = ^(NSMenu *m, NSString *t, NSString *sel) { NSMenuItem *i = [m addItemWithTitle:t action:@selector(forward:) keyEquivalent:@""]; i.target = self; i.representedObject = sel; };
  NSMenu *m = menu(@"Claude Cage");
  [m addItemWithTitle:@"About Claude Cage" action:@selector(orderFrontStandardAboutPanel:) keyEquivalent:@""]; [m addItem:NSMenuItem.separatorItem];
  cage(m, @"Start When I Log In", @"login:"); [m addItem:NSMenuItem.separatorItem];
  [m addItemWithTitle:@"Hide Claude Cage" action:@selector(hide:) keyEquivalent:@"h"];
  [m addItemWithTitle:@"Hide Others" action:@selector(hideOtherApplications:) keyEquivalent:@"h"].keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagOption;
  [m addItemWithTitle:@"Show All" action:@selector(unhideAllApplications:) keyEquivalent:@""]; [m addItem:NSMenuItem.separatorItem];
  [m addItemWithTitle:@"Quit (Desktop Keeps Running)" action:@selector(terminate:) keyEquivalent:@"q"];
  NSMenuItem *q = [m addItemWithTitle:@"Stop Desktop and Quit" action:@selector(stopAndQuit:) keyEquivalent:@"q"]; q.keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagOption; q.target = self;
  m = menu(@"Edit");
  [m addItemWithTitle:@"Cut" action:@selector(cut:) keyEquivalent:@"x"]; [m addItemWithTitle:@"Copy" action:@selector(copy:) keyEquivalent:@"c"];
  [m addItemWithTitle:@"Paste" action:@selector(paste:) keyEquivalent:@"v"]; [m addItemWithTitle:@"Select All" action:@selector(selectAll:) keyEquivalent:@"a"];
  m = menu(@"Desktop");
  cage(m, @"Claude Code in Terminal", @"terminal:"); cage(m, @"Show My Files in Finder", @"folder:"); [m addItem:NSMenuItem.separatorItem];
  cage(m, @"Safety Check", @"check:"); cage(m, @"Microphone", @"microphone:"); cage(m, @"Native Mac Commands", @"native:"); [m addItem:NSMenuItem.separatorItem];
  cage(m, @"Update Claude and Chrome", @"updateApps:"); cage(m, @"Reload Window", @"reload:"); cage(m, @"Restart Desktop", @"restart:"); cage(m, @"Stop Desktop", @"stop:"); [m addItem:NSMenuItem.separatorItem];
  cage(m, @"Show Log", @"logs:");
  m = menu(@"Window");
  [m addItemWithTitle:@"Minimize" action:@selector(performMiniaturize:) keyEquivalent:@"m"]; [m addItemWithTitle:@"Zoom" action:@selector(performZoom:) keyEquivalent:@""];
  [m addItemWithTitle:@"Close" action:@selector(performClose:) keyEquivalent:@""];
  [m addItemWithTitle:@"Enter Full Screen" action:@selector(toggleFullScreen:) keyEquivalent:@"f"].keyEquivalentModifierMask = NSEventModifierFlagCommand | NSEventModifierFlagControl;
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
