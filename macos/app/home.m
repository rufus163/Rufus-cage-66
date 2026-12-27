// The page with the shield, and small things both apps use.
#import "cage.h"
#import <ImageIO/ImageIO.h>

void alert(NSWindow *w, NSString *title, NSString *info) { NSAlert *a = [NSAlert new]; a.messageText = title; a.informativeText = info ?: @""; if (w.visible) [a beginSheetModalForWindow:w completionHandler:nil]; else [a runModal]; }

NSArray<NSURL *> *filesOn(NSPasteboard *p) { return [p readObjectsForClasses:@[ NSURL.class ] options:@{ NSPasteboardURLReadingFileURLsOnlyKey : @YES }] ?: @[]; }

NSArray<NSURL *> *withoutPlaces(NSArray<NSURL *> *files) {
  NSMutableArray *out = [NSMutableArray array]; NSURL *dir = nil;
  for (NSURL *f in files) {
    CGImageSourceRef s = CGImageSourceCreateWithURL((__bridge CFURLRef)f, NULL); BOOL done = NO, place = NO;
    if (s && CGImageSourceGetCount(s) == 1) {
      NSDictionary *all = CFBridgingRelease(CGImageSourceCopyPropertiesAtIndex(s, 0, NULL)); place = all[(__bridge NSString *)kCGImagePropertyGPSDictionary] != nil;
      if (place) {
        if (!dir) dir = [NSFileManager.defaultManager URLForDirectory:NSItemReplacementDirectory inDomain:NSUserDomainMask appropriateForURL:[NSURL fileURLWithPath:NSHomeDirectory()] create:YES error:nil];
        NSURL *folder = [dir URLByAppendingPathComponent:NSUUID.UUID.UUIDString], *to = [folder URLByAppendingPathComponent:f.lastPathComponent]; [NSFileManager.defaultManager createDirectoryAtURL:folder withIntermediateDirectories:YES attributes:nil error:nil];
        CGImageDestinationRef d = CGImageDestinationCreateWithURL((__bridge CFURLRef)to, CGImageSourceGetType(s), 1, NULL);
        if (d) { done = CGImageDestinationCopyImageSource(d, s, (__bridge CFDictionaryRef)@{ (__bridge NSString *)kCGImageMetadataShouldExcludeGPS : @YES }, NULL); CFRelease(d); }      // the picture itself is not touched
        if (!done) { d = CGImageDestinationCreateWithURL((__bridge CFURLRef)to, CGImageSourceGetType(s), 1, NULL); if (d) { CGImageDestinationAddImageFromSource(d, s, 0, (__bridge CFDictionaryRef)@{ (__bridge NSString *)kCGImagePropertyGPSDictionary : NSNull.null, (__bridge NSString *)kCGImageDestinationLossyCompressionQuality : @0.95 }); done = CGImageDestinationFinalize(d); CFRelease(d); } }
        if (done) [out addObject:to];
      }
    }
    if (s) CFRelease(s);
    if (!place) [out addObject:f];      // one whose place cannot be taken out is left out
  }
  return out;
}

@implementation Web
- (BOOL)ours:(id<NSDraggingInfo>)i { return self.drop && filesOn(i.draggingPasteboard).count; }
- (NSDragOperation)draggingEntered:(id<NSDraggingInfo>)i { return [self ours:i] ? NSDragOperationCopy : [super draggingEntered:i]; }
- (NSDragOperation)draggingUpdated:(id<NSDraggingInfo>)i { return [self ours:i] ? NSDragOperationCopy : [super draggingUpdated:i]; }
- (BOOL)prepareForDragOperation:(id<NSDraggingInfo>)i { return [self ours:i] ? YES : [super prepareForDragOperation:i]; }
- (BOOL)performDragOperation:(id<NSDraggingInfo>)i { if (![self ours:i]) return [super performDragOperation:i]; NSArray *f = filesOn(i.draggingPasteboard); dispatch_async(dispatch_get_main_queue(), ^{ self.drop(f); }); return YES; }
@end

// ---------- a command that keeps running ----------
@implementation Talk { NSString *profile; NSArray *args; NSTask *task; NSFileHandle *to; BOOL off; int again; }
- (instancetype)initWithProfile:(NSString *)p args:(NSArray<NSString *> *)a { if ((self = [super init])) { profile = p; args = a; off = YES; } return self; }
- (void)start {
  off = NO; if (task) return;
  NSTask *t = [NSTask new]; NSPipe *in = [NSPipe pipe], *out = [NSPipe pipe]; t.executableURL = [NSURL fileURLWithPath:@"/bin/bash"]; t.arguments = [@[ command() ?: @"", @"-p", profile ] arrayByAddingObjectsFromArray:args];
  t.standardInput = in; t.standardOutput = out; t.standardError = NSFileHandle.fileHandleWithNullDevice;
  if (![t launchAndReturnError:nil]) return;
  task = t; to = in.fileHandleForWriting; __weak Talk *me = self; NSDate *since = NSDate.date; if (self.began) self.began();
  dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
    NSMutableData *rest = [NSMutableData data]; NSData *chunk, *nl = [NSData dataWithBytes:"\n" length:1];
    while ((chunk = out.fileHandleForReading.availableData).length) {
      [rest appendData:chunk]; NSRange r; NSMutableArray *got = [NSMutableArray array];
      while ((r = [rest rangeOfData:nl options:0 range:NSMakeRange(0, rest.length)]).location != NSNotFound) {
        NSData *l = [rest subdataWithRange:NSMakeRange(0, r.location)]; [rest replaceBytesInRange:NSMakeRange(0, NSMaxRange(r)) withBytes:NULL length:0]; if (!l.length) continue;
        id j = [NSJSONSerialization JSONObjectWithData:l options:0 error:nil]; NSString *s = j ? nil : [[NSString alloc] initWithData:l encoding:NSUTF8StringEncoding];
        if ([j isKindOfClass:NSDictionary.class]) [got addObject:j]; else if (s) [got addObject:@{ @"line" : s }];
      }
      if (rest.length > 1 << 22) rest.length = 0;
      if (got.count) dispatch_async(dispatch_get_main_queue(), ^{ Talk *m = me; if (m && m->task == t && m.heard) for (NSDictionary *d in got) m.heard(d); });
    }
    [t waitUntilExit];
    dispatch_async(dispatch_get_main_queue(), ^{ Talk *m = me; if (!m || m->task != t) return; m->task = nil; m->to = nil; if (m->off) return;
      m->again = -since.timeIntervalSinceNow > 30 ? 1 : MIN(m->again * 2 + 1, 15); dispatch_after(dispatch_time(DISPATCH_TIME_NOW, m->again * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ Talk *n = me; if (n && !n->off) [n start]; }); });
  });
}
- (void)stop { off = YES; [to closeAndReturnError:nil]; NSTask *t = task; task = nil; to = nil; if (t) dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 2 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ if (t.running) [t terminate]; }); }
- (void)leave { off = YES; if (to && task.running) [to writeData:[@"stay\n" dataUsingEncoding:NSUTF8StringEncoding] error:nil]; }
- (void)say:(NSString *)line { NSFileHandle *h = to; NSData *d = [[line stringByAppendingString:@"\n"] dataUsingEncoding:NSUTF8StringEncoding]; if (h) dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{ [h writeData:d error:nil]; }); }
- (void)json:(NSDictionary *)d { NSData *j = [NSJSONSerialization dataWithJSONObject:d options:0 error:nil]; if (j) [self say:[[NSString alloc] initWithData:j encoding:NSUTF8StringEncoding]]; }
- (void)dealloc { [to closeAndReturnError:nil]; }
@end

// ---------- a large button with a symbol ----------
@interface Tile : NSButton
@property (copy) NSString *name;
@end
@implementation Tile { NSTrackingArea *area; BOOL over; }
- (instancetype)initWith:(NSArray<NSString *> *)t main:(BOOL)main {
  if (!(self = [super initWithFrame:NSZeroRect])) return nil;
  self.name = t[0]; self.title = @""; self.bordered = NO; self.wantsLayer = YES; self.tag = main; if (main) self.keyEquivalent = @"\r"; self.accessibilityTitle = t[1];
  NSColor *c = main ? NSColor.whiteColor : NSColor.labelColor; NSImageView *i = [NSImageView imageViewWithImage:symbol(t[2], 26, NSFontWeightRegular)]; i.contentTintColor = c; NSTextField *l = [NSTextField labelWithString:t[1]]; l.font = [NSFont systemFontOfSize:13 weight:NSFontWeightMedium]; l.textColor = c; i.accessibilityElement = l.accessibilityElement = NO;
  [i.heightAnchor constraintEqualToConstant:32].active = YES; NSStackView *s = [NSStackView stackViewWithViews:@[ i, l ]]; s.orientation = NSUserInterfaceLayoutOrientationVertical; s.spacing = 7; s.translatesAutoresizingMaskIntoConstraints = NO; [self addSubview:s];
  [NSLayoutConstraint activateConstraints:@[ [self.widthAnchor constraintEqualToConstant:118], [self.heightAnchor constraintEqualToConstant:96], [s.centerXAnchor constraintEqualToAnchor:self.centerXAnchor], [s.centerYAnchor constraintEqualToAnchor:self.centerYAnchor] ]]; return self;
}
- (NSView *)hitTest:(NSPoint)p { return [super hitTest:p] ? self : nil; }      // the picture and the words are part of the button
- (BOOL)wantsUpdateLayer { return YES; }
- (void)updateLayer {
  BOOL lit = over || self.highlighted; NSColor *c = self.tag ? NSColor.controlAccentColor : [NSColor.labelColor colorWithAlphaComponent:lit ? 0.12 : 0.07]; if (self.tag && lit) c = [c blendedColorWithFraction:0.15 ofColor:NSColor.blackColor] ?: c;
  self.layer.backgroundColor = c.CGColor; self.layer.cornerRadius = 14; self.layer.cornerCurve = kCACornerCurveContinuous;
}
- (void)updateTrackingAreas { [super updateTrackingAreas]; if (area) [self removeTrackingArea:area]; area = [[NSTrackingArea alloc] initWithRect:NSZeroRect options:NSTrackingMouseEnteredAndExited | NSTrackingActiveInKeyWindow | NSTrackingInVisibleRect owner:self userInfo:nil]; [self addTrackingArea:area]; }
- (void)mouseEntered:(NSEvent *)e { over = YES; self.needsDisplay = YES; }
- (void)mouseExited:(NSEvent *)e { over = NO; self.needsDisplay = YES; }
@end

// ---------- the page ----------
@interface Flipped : NSView
@end
@implementation Flipped
- (BOOL)isFlipped { return YES; }
@end

@implementation Home { NSStackView *column, *grid, *buttons, *rows; NSImageView *shield; NSTextField *title, *info, *count; NSButton *first, *second, *more; NSScrollView *scroll; NSProgressIndicator *spin; NSString *actFirst, *actSecond; NSMutableArray<NSDictionary *> *all; BOOL ready, open; }
- (BOOL)ready { return ready; }
- (instancetype)initWithFrame:(NSRect)f {
  if (!(self = [super initWithFrame:f])) return nil;
  self.wantsLayer = YES; all = [NSMutableArray array];
  shield = [NSImageView new]; title = label(@"", [NSFont systemFontOfSize:26 weight:NSFontWeightBold], NSColor.labelColor); info = label(@"", [NSFont systemFontOfSize:13], NSColor.secondaryLabelColor); info.selectable = YES;
  title.alignment = info.alignment = NSTextAlignmentCenter; spin = [NSProgressIndicator new]; spin.style = NSProgressIndicatorStyleSpinning; spin.controlSize = NSControlSizeSmall; spin.displayedWhenStopped = NO;
  first = [NSButton buttonWithTitle:@"" target:self action:@selector(pressed:)]; second = [NSButton buttonWithTitle:@"" target:self action:@selector(pressed:)]; first.controlSize = second.controlSize = NSControlSizeLarge; first.keyEquivalent = @"\r";
  buttons = [NSStackView stackViewWithViews:@[ second, first ]]; buttons.spacing = 10; grid = [NSStackView stackViewWithViews:@[]]; grid.spacing = 12;
  more = [NSButton buttonWithTitle:@"" target:self action:@selector(toggle:)]; more.bordered = NO; more.contentTintColor = NSColor.secondaryLabelColor; more.imagePosition = NSImageTrailing; more.font = [NSFont systemFontOfSize:12];
  rows = [NSStackView stackViewWithViews:@[]]; rows.orientation = NSUserInterfaceLayoutOrientationVertical; rows.alignment = NSLayoutAttributeLeading; rows.spacing = 7; rows.translatesAutoresizingMaskIntoConstraints = NO;
  Flipped *paper = [Flipped new]; paper.translatesAutoresizingMaskIntoConstraints = NO; [paper addSubview:rows]; scroll = [NSScrollView new]; scroll.documentView = paper; scroll.drawsBackground = NO; scroll.hasVerticalScroller = YES; scroll.autohidesScrollers = YES; scroll.scrollerStyle = NSScrollerStyleOverlay;
  column = [NSStackView stackViewWithViews:@[ shield, title, info, spin, buttons, grid, more, scroll ]]; column.orientation = NSUserInterfaceLayoutOrientationVertical; column.spacing = 12; column.detachesHiddenViews = YES; column.translatesAutoresizingMaskIntoConstraints = NO;
  [column setCustomSpacing:6 afterView:title]; [column setCustomSpacing:22 afterView:info]; [column setCustomSpacing:24 afterView:grid]; [column setCustomSpacing:18 afterView:buttons]; [self addSubview:column];
  NSLayoutConstraint *tall = [scroll.heightAnchor constraintEqualToConstant:250]; tall.priority = NSLayoutPriorityDefaultHigh;
  [NSLayoutConstraint activateConstraints:@[ [column.centerXAnchor constraintEqualToAnchor:self.centerXAnchor], [column.centerYAnchor constraintEqualToAnchor:self.centerYAnchor], [column.widthAnchor constraintLessThanOrEqualToAnchor:self.widthAnchor constant:-48], [column.topAnchor constraintGreaterThanOrEqualToAnchor:self.topAnchor constant:16],
    [title.widthAnchor constraintLessThanOrEqualToConstant:560], [info.widthAnchor constraintLessThanOrEqualToConstant:520], [scroll.widthAnchor constraintEqualToConstant:560], tall, [scroll.heightAnchor constraintLessThanOrEqualToConstant:250],
    [paper.widthAnchor constraintEqualToAnchor:scroll.contentView.widthAnchor], [rows.topAnchor constraintEqualToAnchor:paper.topAnchor constant:4], [rows.leadingAnchor constraintEqualToAnchor:paper.leadingAnchor constant:8], [rows.trailingAnchor constraintEqualToAnchor:paper.trailingAnchor constant:-8], [rows.bottomAnchor constraintEqualToAnchor:paper.bottomAnchor constant:-4] ]];
  [self working:@""]; return self;
}
- (BOOL)wantsUpdateLayer { return YES; }
- (void)updateLayer { self.layer.backgroundColor = NSColor.windowBackgroundColor.CGColor; }
- (void)set:(NSString *)sym color:(NSColor *)c title:(NSString *)t info:(NSString *)i {
  ready = NO; shield.image = symbol(sym, 64, NSFontWeightRegular); shield.contentTintColor = c; title.stringValue = t ?: @""; info.stringValue = i ?: @""; info.hidden = !i.length;
  buttons.hidden = grid.hidden = more.hidden = scroll.hidden = YES; [spin stopAnimation:nil]; spin.hidden = YES;
}
- (void)button:(NSString *)a act:(NSString *)x other:(NSString *)b act:(NSString *)y { first.title = a; actFirst = x; second.hidden = !b; if (b) second.title = b; actSecond = y; buttons.hidden = NO; }
- (void)pressed:(NSButton *)b { NSString *a = b == first ? actFirst : actSecond; if (a && self.act) self.act(a); }
- (void)tile:(Tile *)t { if (self.act) self.act(t.name); }
- (void)toggle:(id)s { open = !open; [self list]; }
- (void)list {
  scroll.hidden = !open || !all.count; more.hidden = !all.count; more.title = open ? @"Hide the checks" : [NSString stringWithFormat:@"Show all %lu checks", (unsigned long)all.count];
  more.image = symbol(open ? @"chevron.up" : @"chevron.down", 9, NSFontWeightSemibold);
}
- (void)working:(NSString *)s { [self set:@"shield" color:NSColor.tertiaryLabelColor title:s info:nil]; spin.hidden = NO; [spin startAnimation:nil]; }
- (void)say:(NSString *)t info:(NSString *)i button:(NSString *)b act:(NSString *)a { [self set:@"shield.slash" color:NSColor.tertiaryLabelColor title:t info:i]; if (b) [self button:b act:a other:nil act:nil]; }
- (void)checking {
  [self set:@"lock.shield" color:NSColor.secondaryLabelColor title:@"Checking" info:@"Claude cannot go online until every check has passed."]; spin.hidden = NO; [spin startAnimation:nil];
  [all removeAllObjects]; for (NSView *v in rows.arrangedSubviews.copy) [v removeFromSuperview]; scroll.hidden = NO;
}
- (void)add:(NSDictionary *)row {
  NSString *kind = text(row[@"kind"]), *s = text(row[@"text"]); if (!s.length || rows.arrangedSubviews.count > 120) return; [all addObject:row];
  NSDictionary *look = @{ @"ok" : @[ @"checkmark.circle.fill", NSColor.systemGreenColor ], @"look" : @[ @"exclamationmark.triangle.fill", NSColor.systemOrangeColor ], @"bad" : @[ @"xmark.octagon.fill", NSColor.systemRedColor ], @"info" : @[ @"info.circle", NSColor.tertiaryLabelColor ] };
  NSArray *l = look[kind] ?: look[@"info"]; NSImageView *i = [NSImageView imageViewWithImage:symbol(l[0], 12, NSFontWeightMedium)]; i.contentTintColor = l[1]; BOOL wrong = [kind isEqual:@"look"] || [kind isEqual:@"bad"];
  NSTextField *t = label(s, [NSFont systemFontOfSize:12 weight:wrong ? NSFontWeightSemibold : NSFontWeightRegular], wrong ? NSColor.labelColor : NSColor.secondaryLabelColor); [t setContentCompressionResistancePriority:NSLayoutPriorityDefaultLow forOrientation:NSLayoutConstraintOrientationHorizontal];
  NSStackView *r = [NSStackView stackViewWithViews:@[ i, t ]]; r.alignment = NSLayoutAttributeFirstBaseline; r.spacing = 8; [i.widthAnchor constraintEqualToConstant:18].active = YES;
  if (wrong) [rows insertArrangedSubview:r atIndex:0]; else [rows addArrangedSubview:r];
  [r.widthAnchor constraintLessThanOrEqualToAnchor:rows.widthAnchor].active = YES;
}
- (void)note:(NSString *)s { info.stringValue = s; info.hidden = NO; }
- (NSString *)where:(NSDictionary *)d { NSMutableArray *a = [NSMutableArray array]; for (NSString *k in @[ @"place", @"org", @"ip" ]) if (text(d[k]).length) [a addObject:text(d[k])]; return [a componentsJoinedByString:@"  ·  "]; }
- (void)open:(NSDictionary *)d {
  [self set:@"checkmark.shield.fill" color:NSColor.systemGreenColor title:@"Claude Cage is ready" info:[NSString stringWithFormat:@"Every check passed. Claude sees the internet from here:\n%@", [self where:d]]]; ready = YES;
  for (NSView *v in grid.arrangedSubviews.copy) [v removeFromSuperview];
  for (NSArray *t in self.tiles) { Tile *b = [[Tile alloc] initWith:t main:t == self.tiles.firstObject]; b.target = self; b.action = @selector(tile:); [grid addArrangedSubview:b]; }
  grid.hidden = NO; open = NO; [self list];
}
- (void)ask:(NSDictionary *)d {
  NSString *mac = text(d[@"mac"]), *same = !mac.length ? @"" : [mac isEqual:text(d[@"ip"])] ? @"\n\nYour Mac has this address too. That is right if your VPN covers the whole Mac; if your VPN is off, it is your own." : [NSString stringWithFormat:@"\n\nYour Mac itself has another address, %@.", mac];
  [self set:@"questionmark.circle.fill" color:NSColor.systemOrangeColor title:@"Is this your VPN?" info:[NSString stringWithFormat:@"Websites would see Claude here:\n%@%@\n\nYou are asked once for each VPN server\u2019s network.", [self where:d], same]]; [self button:@"Yes, That Is My VPN" act:@"yes" other:@"No" act:@"no"]; open = NO; [self list];
}
- (void)locked:(NSDictionary *)d {
  NSString *why = text(d[@"why"]); NSDictionary *say = @{ @"offline" : @"Your VPN does not answer. Connect it, and this goes on by itself.", @"own" : @"Websites would see your own connection. Turn your VPN on, then check again.", @"around" : @"Your VPN app sends some websites around the VPN. Switch it from Rule or Bypass to Global mode, then check again.", @"leak" : @"Something got out that should not have, so it was locked again at once." };
  [self set:@"lock.shield.fill" color:NSColor.systemRedColor title:@"Locked" info:say[why] ?: @"Claude stays offline until every check passes. What did not pass is at the top."]; BOOL own = [why isEqual:@"own"] && text(d[@"net"]).length;
  [self button:@"Check Again" act:@"check" other:own ? @"But That Is My VPN" : nil act:@"yes"]; open = YES; [self list];
}
- (void)paused:(NSString *)why { [self set:@"lock.shield.fill" color:NSColor.systemOrangeColor title:@"Paused" info:why]; spin.hidden = NO; [spin startAnimation:nil]; [self button:@"Check Now" act:@"check" other:nil act:nil]; }
@end
