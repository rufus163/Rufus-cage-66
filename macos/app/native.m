// Claude Cage Native: only Claude, in a Mac window. The Linux desktop still runs underneath, because that is what keeps
// Claude from seeing your Mac, but none of it shows: Claude fills the window, and dialogs, notifications, downloads and your
// folders are the Mac's own. See desktop/root/usr/local/lib/cage/bridge for the other end, and sync.c for the folders.
#import "cage.h"
#import <CoreServices/CoreServices.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#import <UserNotifications/UserNotifications.h>

static NSToolbarItemIdentifier const kState = @"state";
static NSString *const kMac = @"My Mac";              // the page for your files, as files.c calls it

// ---------- one of your folders ----------
@interface Folder : NSView <NSTableViewDataSource, NSTableViewDelegate>
@property (copy) void (^act)(NSString *, NSString *);      // what, with which file or change
- (void)show:(NSDictionary *)p changes:(NSArray *)c; - (void)kept;
@property (strong) NSMutableDictionary<NSString *, NSMutableOrderedSet *> *named;      // files Claude has that say where your home folder is, by project
@end
@implementation Folder { NSTextField *name, *path, *state, *empty; NSButton *leave; BOOL direct; NSSegmentedControl *which; NSTableView *table; NSButton *undoAll, *yes, *no; NSStackView *question; NSDictionary *project; NSArray *changes, *rows; }
- (NSButton *)button:(NSString *)t act:(NSString *)a { NSButton *b = [NSButton buttonWithTitle:t target:self action:@selector(pressed:)]; b.identifier = a; return b; }
- (instancetype)initWithFrame:(NSRect)f {
  if (!(self = [super initWithFrame:f])) return nil;
  name = label(@"", [NSFont systemFontOfSize:22 weight:NSFontWeightBold], NSColor.labelColor); path = label(@"", [NSFont systemFontOfSize:12], NSColor.secondaryLabelColor); path.selectable = YES; state = label(@"", [NSFont systemFontOfSize:13], NSColor.labelColor);
  NSStackView *bar = [NSStackView stackViewWithViews:@[ [self button:@"Open in Claude Code" act:@"code"], [self button:@"Show in Finder" act:@"finder"], leave = [self button:@"Disconnect\u2026" act:@"remove"] ]]; bar.spacing = 8;
  yes = [self button:@"Delete Them Here Too" act:@"delete-yes"]; no = [self button:@"Keep Mine" act:@"delete-no"]; no.keyEquivalent = @"\r"; question = [NSStackView stackViewWithViews:@[ no, yes ]]; question.spacing = 8;
  which = [NSSegmentedControl segmentedControlWithLabels:@[ @"What Claude Changed", @"Kept From Claude" ] trackingMode:NSSegmentSwitchTrackingSelectOne target:self action:@selector(reload)]; which.selectedSegment = 0;
  undoAll = [self button:@"Undo\u2026" act:@"undo-menu"]; NSView *space = [NSView new]; [space setContentHuggingPriority:1 forOrientation:NSLayoutConstraintOrientationHorizontal]; NSStackView *middle = [NSStackView stackViewWithViews:@[ which, space, undoAll ]];
  table = [NSTableView new]; table.style = NSTableViewStyleInset; table.rowHeight = 40; table.usesAlternatingRowBackgroundColors = NO; table.headerView = nil; table.selectionHighlightStyle = NSTableViewSelectionHighlightStyleNone; table.dataSource = self; table.delegate = self; NSTableColumn *c = [[NSTableColumn alloc] initWithIdentifier:@"c"]; c.resizingMask = NSTableColumnAutoresizingMask; [table addTableColumn:c]; table.columnAutoresizingStyle = NSTableViewUniformColumnAutoresizingStyle;
  NSScrollView *s = [NSScrollView new]; s.documentView = table; s.hasVerticalScroller = YES; s.scrollerStyle = NSScrollerStyleOverlay; s.borderType = NSNoBorder; s.wantsLayer = YES; s.layer.cornerRadius = 10; s.layer.masksToBounds = YES; [s setContentHuggingPriority:1 forOrientation:NSLayoutConstraintOrientationVertical]; empty = label(@"", [NSFont systemFontOfSize:13], NSColor.tertiaryLabelColor); empty.alignment = NSTextAlignmentCenter; empty.translatesAutoresizingMaskIntoConstraints = NO;
  NSStackView *all = [NSStackView stackViewWithViews:@[ name, path, state, question, bar, middle, s ]]; all.orientation = NSUserInterfaceLayoutOrientationVertical; all.alignment = NSLayoutAttributeLeading; all.spacing = 10; all.translatesAutoresizingMaskIntoConstraints = NO; [all setCustomSpacing:2 afterView:name]; [all setCustomSpacing:16 afterView:bar]; [self addSubview:all]; [self addSubview:empty];
  [NSLayoutConstraint activateConstraints:@[ [all.topAnchor constraintEqualToAnchor:self.topAnchor constant:20], [all.leadingAnchor constraintEqualToAnchor:self.leadingAnchor constant:24], [all.trailingAnchor constraintEqualToAnchor:self.trailingAnchor constant:-24], [all.bottomAnchor constraintEqualToAnchor:self.bottomAnchor constant:-20], [s.widthAnchor constraintEqualToAnchor:all.widthAnchor], [middle.widthAnchor constraintEqualToAnchor:all.widthAnchor], [empty.centerXAnchor constraintEqualToAnchor:s.centerXAnchor], [empty.centerYAnchor constraintEqualToAnchor:s.centerYAnchor], [empty.widthAnchor constraintLessThanOrEqualToConstant:420] ]];
  return self;
}
- (void)show:(NSDictionary *)p changes:(NSArray *)c {
  project = p; changes = c ?: @[]; NSString *t = text(p[@"trouble"]); name.stringValue = text(p[@"project"]); path.stringValue = [text(p[@"path"]) stringByAbbreviatingWithTildeInPath]; NSUInteger held = list(p[@"held"]).count; question.hidden = YES; state.textColor = NSColor.labelColor; direct = [p[@"direct"] isEqual:@YES]; leave.hidden = direct; if (direct) path.stringValue = @"Your home folder, without what macOS and your apps keep about you";
  if ([t hasPrefix:@"delete"]) { state.stringValue = [NSString stringWithFormat:@"Claude deleted %@ of these files. Delete them in your folder too? Until you say so, yours stay.", [t componentsSeparatedByString:@"\t"].lastObject]; question.hidden = NO; yes.title = @"Delete Them Here Too"; yes.identifier = @"delete-yes"; no.title = @"Keep Mine"; no.identifier = @"delete-no"; state.textColor = NSColor.systemOrangeColor; }
  else if ([t isEqual:@"missing"]) { state.stringValue = @"Your folder is not where it was. If it is on another disk, connect it. Nothing is changed until it is back."; state.textColor = NSColor.systemOrangeColor; }
  else if ([t isEqual:@"away"]) { state.stringValue = @"Connecting\u2026 If this stays, Cage > Show Log says why. Until then Claude gets copies of the files you choose."; state.textColor = NSColor.systemOrangeColor; }
  else if ([t isEqual:@"copy"]) { state.stringValue = @"Claude\u2019s copy is gone. Your own folder was not touched."; question.hidden = NO; yes.title = @"Disconnect\u2026"; yes.identifier = @"remove"; no.title = @"Give Claude a New Copy"; no.identifier = @"copy-again"; state.textColor = NSColor.systemOrangeColor; }
  else if (direct) state.stringValue = [NSString stringWithFormat:@"Claude works in your real files, on this Mac and in iCloud Drive. What it changes or deletes can be undone for 30 days.%@", held ? @"\nSome files Claude looked for were kept from it, because they may hold passwords or keys." : @""];
  else state.stringValue = [NSString stringWithFormat:@"Up to date. Claude has a copy of %@ files%@", [NSNumberFormatter localizedStringFromNumber:p[@"files"] ?: @0 numberStyle:NSNumberFormatterDecimalStyle], held ? [NSString stringWithFormat:@"; %lu stay with you.", (unsigned long)held] : @"."];
  NSArray *n = self.named[text(p[@"project"])].array; if (n.count && question.hidden) state.stringValue = [state.stringValue stringByAppendingFormat:@"\nYour account name is written in %@%@.", [[n subarrayWithRange:NSMakeRange(0, MIN(n.count, 3u))] componentsJoinedByString:@", "], n.count > 3 ? [NSString stringWithFormat:@" and %lu more", (unsigned long)n.count - 3] : @""];
  [which setLabel:held ? [NSString stringWithFormat:@"Kept From Claude (%lu)", (unsigned long)held] : @"Kept From Claude" forSegment:1]; [self reload];
}
- (void)kept { which.selectedSegment = 1; [self reload]; }
- (void)reload {
  if (which.selectedSegment == 0) rows = changes;
  else { NSMutableArray *a = [list(project[@"held"]) mutableCopy]; for (NSString *f in list(project[@"shared"])) [a addObject:@{ @"file" : text(f), @"shared" : @YES }]; rows = a; }
  undoAll.hidden = which.selectedSegment != 0 || !changes.count; empty.hidden = rows.count > 0; empty.stringValue = which.selectedSegment ? @"Nothing had to be kept from Claude here." : @"Nothing yet. What Claude changes shows up here, and can be undone."; [table reloadData];
}
- (NSInteger)numberOfRowsInTableView:(NSTableView *)t { return rows.count; }
- (NSView *)tableView:(NSTableView *)t viewForTableColumn:(NSTableColumn *)c row:(NSInteger)i {
  NSDictionary *r = rows[i]; BOOL log = which.selectedSegment == 0; NSString *what = text(r[@"what"]), *file = text(r[@"file"]), *sub, *sym; NSColor *tint = NSColor.secondaryLabelColor; NSMutableArray *b = [NSMutableArray array];
  if (log) {
    sym = @{ @"changed" : @"pencil.circle", @"created" : @"plus.circle", @"deleted" : @"minus.circle", @"moved" : @"arrow.right.circle" }[what] ?: @"circle"; tint = [what isEqual:@"deleted"] ? NSColor.systemRedColor : [what isEqual:@"created"] ? NSColor.systemGreenColor : NSColor.systemBlueColor; static NSRelativeDateTimeFormatter *ago; if (!ago) ago = [NSRelativeDateTimeFormatter new];
    NSDate *when = [NSDate dateWithTimeIntervalSince1970:[r[@"id"] doubleValue] / 1000]; sub = [NSString stringWithFormat:@"%@%@ %@", what.capitalizedString, text(r[@"from"]).length ? [@" from " stringByAppendingString:text(r[@"from"])] : @"", -when.timeIntervalSinceNow < 10 ? @"just now" : [ago localizedStringForDate:when relativeToDate:NSDate.date]]; if ([r[@"undo"] isEqual:@YES]) [b addObject:@[ @"Undo", @"undo" ]];
  } else if (r[@"shared"]) { sym = @"lock.open"; tint = NSColor.systemOrangeColor; sub = @"Shared with Claude, because you said so"; [b addObject:@[ @"Stop Sharing", @"unshare" ]]; }
  else { sym = @"lock.fill"; sub = text(r[@"why"]); if (sub.length) sub = [[sub substringToIndex:1].uppercaseString stringByAppendingString:[sub substringFromIndex:1]]; if ([r[@"claude"] isEqual:@YES]) [b addObject:@[ @"Use Claude\u2019s Version", @"apply" ]]; if (direct || (![file isEqual:@".git"] && ![file hasSuffix:@"/.git"])) [b addObject:@[ @"Share Anyway", @"share" ]]; }
  NSImageView *im = [NSImageView imageViewWithImage:symbol(sym, 15, NSFontWeightRegular)]; im.contentTintColor = tint; NSTextField *a = [NSTextField labelWithString:file], *d = [NSTextField labelWithString:sub]; a.lineBreakMode = NSLineBreakByTruncatingMiddle; a.font = [NSFont systemFontOfSize:13]; d.font = [NSFont systemFontOfSize:11]; d.textColor = NSColor.secondaryLabelColor; d.lineBreakMode = NSLineBreakByTruncatingTail; a.toolTip = file;
  NSStackView *words = [NSStackView stackViewWithViews:@[ a, d ]]; words.orientation = NSUserInterfaceLayoutOrientationVertical; words.alignment = NSLayoutAttributeLeading; words.spacing = 1; for (NSView *v in @[ a, d, words ]) [v setContentCompressionResistancePriority:200 forOrientation:NSLayoutConstraintOrientationHorizontal]; [words setHuggingPriority:100 forOrientation:NSLayoutConstraintOrientationHorizontal];
  NSStackView *s = [NSStackView stackViewWithViews:@[ im, words ]]; s.spacing = 10; [im.widthAnchor constraintEqualToConstant:22].active = YES;
  for (NSArray *x in b) { NSButton *n = [NSButton buttonWithTitle:x[0] target:self action:@selector(row:)]; n.identifier = x[1]; n.tag = i; n.controlSize = NSControlSizeSmall; n.font = [NSFont systemFontOfSize:11]; [s addArrangedSubview:n]; } return s;
}
- (void)row:(NSButton *)b { if ((NSUInteger)b.tag < rows.count) { NSDictionary *r = rows[b.tag]; self.act(b.identifier, [b.identifier isEqual:@"undo"] ? [r[@"id"] stringValue] : text(r[@"file"])); } }
- (void)pressed:(NSButton *)b {
  if (![b.identifier isEqual:@"undo-menu"]) { self.act(b.identifier, nil); return; }
  NSMenu *m = [NSMenu new]; double now = NSDate.date.timeIntervalSince1970; NSDate *today = [NSCalendar.currentCalendar startOfDayForDate:NSDate.date];
  for (NSArray *x in @[ @[ @"Everything From the Last 10 Minutes", @(now - 600) ], @[ @"Everything From the Last Hour", @(now - 3600) ], @[ @"Everything From Today", @(today.timeIntervalSince1970) ] ]) { NSMenuItem *i = [m addItemWithTitle:x[0] action:@selector(since:) keyEquivalent:@""]; i.target = self; i.representedObject = [NSString stringWithFormat:@"%lld", (long long)([x[1] doubleValue] * 1000)]; }
  [m popUpMenuPositioningItem:nil atLocation:NSMakePoint(0, b.bounds.size.height + 4) inView:b];
}
- (void)since:(NSMenuItem *)i { self.act(@"undo-since", i.representedObject); }
@end

// ---------- the window ----------
@interface Native () <UNUserNotificationCenterDelegate>
@property (strong) NSTableView *side;
@property (strong) NSArray<NSDictionary *> *items;
@property (strong) NSArray<NSDictionary *> *windows;
@property (strong) NSMutableDictionary<NSString *, NSDictionary *> *projects;
@property (strong) NSMutableDictionary<NSString *, NSArray *> *changes;
@property (strong) Folder *folderPage;
@property (strong) NSView *body;
@property (copy) NSString *key;                       // the page shown: home, claude, or p:NAME
@property (copy) void (^added)(NSString *, NSString *);
@property (strong) NSMutableSet<NSString *> *known;
@property (strong) dispatch_source_t downloads;
@property (strong) NSToolbarItem *status;
@property (strong) NSView *tip;                       // a line at the bottom, for a moment
@property (copy) void (^tipped)(void);
@property double heldAt;                              // when you were last told that something was kept from Claude
@property BOOL setting, opening;                      // Claude or the browser was asked for, and has no window yet
@end

@implementation Native
- (void)build {
  self.key = @"home"; self.projects = [NSMutableDictionary dictionary]; self.changes = [NSMutableDictionary dictionary]; self.windows = @[];
  self.home.tiles = @[ @[ @"claude", @"Claude", @"sparkle" ], @[ @"code", @"Claude Code", @"terminal" ], @[ @"browser", @"Browser", @"globe" ], @[ @"add", @"Open Folder\u2026", @"folder.badge.plus" ] ];
  // the sidebar
  self.side = [NSTableView new]; self.side.style = NSTableViewStyleSourceList; self.side.headerView = nil; self.side.dataSource = self; self.side.delegate = self; self.side.target = self; self.side.action = @selector(clicked:); self.side.floatsGroupRows = NO; NSTableColumn *c = [[NSTableColumn alloc] initWithIdentifier:@"c"]; [self.side addTableColumn:c]; self.side.columnAutoresizingStyle = NSTableViewUniformColumnAutoresizingStyle;
  NSScrollView *s = [NSScrollView new]; s.documentView = self.side; s.drawsBackground = NO; s.hasVerticalScroller = YES; s.autohidesScrollers = YES;
  NSViewController *left = [NSViewController new], *right = [NSViewController new]; left.view = s; self.body = [[NSView alloc] initWithFrame:NSMakeRect(0, 0, 1000, 760)]; right.view = self.body;
  self.stage = [NSView new]; self.folderPage = [Folder new]; self.folderPage.hidden = YES; __weak Native *me = self; self.folderPage.act = ^(NSString *w, NSString *x) { [me folder:w with:x]; };
  for (NSView *v in @[ self.stage, self.folderPage ]) { v.translatesAutoresizingMaskIntoConstraints = NO; [self.body addSubview:v]; NSLayoutGuide *g = self.body.safeAreaLayoutGuide; [NSLayoutConstraint activateConstraints:@[ [v.topAnchor constraintEqualToAnchor:g.topAnchor], [v.leadingAnchor constraintEqualToAnchor:self.body.leadingAnchor], [v.trailingAnchor constraintEqualToAnchor:self.body.trailingAnchor], [v.bottomAnchor constraintEqualToAnchor:self.body.bottomAnchor] ]]; }
  NSSplitViewController *split = [NSSplitViewController new]; NSSplitViewItem *l = [NSSplitViewItem sidebarWithViewController:left], *r = [NSSplitViewItem splitViewItemWithViewController:right]; l.minimumThickness = 190; l.maximumThickness = 320; r.minimumThickness = 620; split.splitViewItems = @[ l, r ];
  NSRect screen = NSScreen.mainScreen.visibleFrame; self.window = [[NSWindow alloc] initWithContentRect:NSMakeRect(0, 0, MIN(1320, screen.size.width), MIN(860, screen.size.height)) styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskResizable | NSWindowStyleMaskFullSizeContentView backing:NSBackingStoreBuffered defer:NO];
  self.window.contentViewController = split; [self.window setContentSize:NSMakeSize(MIN(1320, screen.size.width), MIN(860, screen.size.height - 60))]; self.window.title = @"Claude Cage"; self.window.minSize = NSMakeSize(860, 560);
  NSToolbar *t = [[NSToolbar alloc] initWithIdentifier:@"native"]; t.delegate = self; t.displayMode = NSToolbarDisplayModeIconOnly; self.window.toolbar = t; self.window.toolbarStyle = NSWindowToolbarStyleUnifiedCompact; self.window.titlebarSeparatorStyle = NSTitlebarSeparatorStyleAutomatic;
  [self.window center]; split.splitView.autosaveName = @"native-split"; [self.window setFrameAutosaveName:[@"native-" stringByAppendingString:self.profile]];
  self.sync = [[Talk alloc] initWithProfile:self.profile args:@[ @"sync", @"serve" ]]; self.sync.heard = ^(NSDictionary *d) { [me synced:d]; };
  self.wanted = NO; [self list];
}
- (NSArray *)toolbarDefaultItemIdentifiers:(NSToolbar *)t { return @[ NSToolbarFlexibleSpaceItemIdentifier, NSToolbarToggleSidebarItemIdentifier, NSToolbarSidebarTrackingSeparatorItemIdentifier, NSToolbarFlexibleSpaceItemIdentifier, kState ]; }
- (NSArray *)toolbarAllowedItemIdentifiers:(NSToolbar *)t { return [self toolbarDefaultItemIdentifiers:t]; }
- (NSToolbarItem *)toolbar:(NSToolbar *)t itemForItemIdentifier:(NSToolbarItemIdentifier)i willBeInsertedIntoToolbar:(BOOL)f { if (![i isEqual:kState]) return nil; self.status = [[NSToolbarItem alloc] initWithItemIdentifier:i]; self.status.label = @"Safety"; self.status.target = self; self.status.action = @selector(shield:); self.status.bordered = YES; [self state]; return self.status; }
- (void)state { NSImage *i = [symbol(self.unlocked ? @"checkmark.shield.fill" : @"lock.shield.fill", 14, NSFontWeightMedium) imageWithSymbolConfiguration:[NSImageSymbolConfiguration configurationWithPaletteColors:@[ NSColor.whiteColor, self.unlocked ? NSColor.systemGreenColor : NSColor.systemOrangeColor ]]]; self.status.image = i; self.status.toolTip = self.unlocked ? @"Every check passed. Click for details." : @"Locked. Claude is offline."; }

- (void)list {
  NSMutableArray *a = [NSMutableArray arrayWithArray:@[ @{ @"key" : @"home", @"title" : @"Home", @"symbol" : @"house" }, @{ @"key" : @"claude", @"title" : @"Claude", @"symbol" : @"sparkle" }, @{ @"key" : @"!code", @"title" : @"Claude Code", @"symbol" : @"terminal" }, @{ @"key" : @"!browser", @"title" : @"Browser", @"symbol" : @"globe" }, @{ @"group" : @YES, @"title" : @"Files" } ]]; if (self.projects[kMac]) [a addObject:@{ @"key" : [@"p:" stringByAppendingString:kMac], @"title" : kMac, @"symbol" : @"laptopcomputer" }];
  for (NSString *n in [self.projects.allKeys sortedArrayUsingSelector:@selector(localizedStandardCompare:)]) { if ([n isEqual:kMac]) continue; NSDictionary *p = self.projects[n]; [a addObject:@{ @"key" : [@"p:" stringByAppendingString:n], @"title" : n, @"symbol" : text(p[@"trouble"]).length ? @"exclamationmark.triangle" : @"folder" }]; }
  if (![self.info[@"files"] isEqual:@"on"]) [a addObject:@{ @"key" : @"!add", @"title" : @"Open Folder\u2026", @"symbol" : @"plus" }];
  NSMutableArray *w = [NSMutableArray array]; for (NSDictionary *x in self.windows) if (![text(x[@"app"]).lowercaseString containsString:@"anthropic.claude"] && text(x[@"title"]).length) { NSString *t = [text(x[@"title"]) stringByReplacingOccurrencesOfString:@" - Google Chrome" withString:@""]; [w addObject:@{ @"key" : [@"!w:" stringByAppendingFormat:@"%@", x[@"id"]], @"title" : t, @"symbol" : [text(x[@"app"]).lowercaseString containsString:@"chrom"] ? @"globe" : @"macwindow", @"close" : x[@"id"] }]; }
  if (w.count) { [a addObject:@{ @"group" : @YES, @"title" : @"Open" }]; [a addObjectsFromArray:w]; }
  if (![a isEqual:self.items]) { self.items = a; [self.side reloadData]; } [self mark];
}
- (NSDictionary *)frontWindow { for (NSDictionary *w in self.windows) if ([w[@"front"] isEqual:@YES]) return w; return nil; }
- (void)mark {      // the page shown, or the browser's row while that is in front
  NSString *k = self.key; NSDictionary *f = self.frontWindow; if ([k isEqual:@"claude"] && f && ![text(f[@"app"]).lowercaseString containsString:@"anthropic.claude"]) { NSString *w = [@"!w:" stringByAppendingFormat:@"%@", f[@"id"]]; for (NSDictionary *d in self.items) if ([d[@"key"] isEqual:w]) { k = w; self.window.title = d[@"title"]; } } else if ([k isEqual:@"claude"]) self.window.title = @"Claude";
  NSUInteger i = [self.items indexOfObjectPassingTest:^BOOL(NSDictionary *d, NSUInteger x, BOOL *stop) { return [d[@"key"] isEqual:k]; }]; self.setting = YES; if (i == NSNotFound) [self.side deselectAll:nil]; else [self.side selectRowIndexes:[NSIndexSet indexSetWithIndex:i] byExtendingSelection:NO]; self.setting = NO; }
- (NSInteger)numberOfRowsInTableView:(NSTableView *)t { return self.items.count; }
- (BOOL)tableView:(NSTableView *)t isGroupRow:(NSInteger)i { return self.items[i][@"group"] != nil; }
- (BOOL)tableView:(NSTableView *)t shouldSelectRow:(NSInteger)i { NSDictionary *d = self.items[i]; return !d[@"group"] && ![d[@"key"] hasPrefix:@"!"]; }
- (NSView *)tableView:(NSTableView *)t viewForTableColumn:(NSTableColumn *)c row:(NSInteger)i {
  NSDictionary *d = self.items[i]; NSTableCellView *v = [NSTableCellView new]; NSTextField *f = [NSTextField labelWithString:d[@"title"]]; f.lineBreakMode = NSLineBreakByTruncatingTail; f.translatesAutoresizingMaskIntoConstraints = NO; [v addSubview:f]; v.textField = f; [f setContentCompressionResistancePriority:200 forOrientation:NSLayoutConstraintOrientationHorizontal];
  [f.centerYAnchor constraintEqualToAnchor:v.centerYAnchor].active = YES; NSButton *x = nil;
  if (d[@"close"]) { x = [NSButton buttonWithImage:symbol(@"xmark", 9, NSFontWeightSemibold) target:self action:@selector(closeWindow:)]; x.bordered = NO; x.tag = [d[@"close"] unsignedIntegerValue]; x.contentTintColor = NSColor.tertiaryLabelColor; x.translatesAutoresizingMaskIntoConstraints = NO; x.toolTip = @"Close"; [v addSubview:x]; [x.trailingAnchor constraintEqualToAnchor:v.trailingAnchor constant:-4].active = YES; [x.centerYAnchor constraintEqualToAnchor:v.centerYAnchor].active = YES; }
  [f.trailingAnchor constraintLessThanOrEqualToAnchor:x ? x.leadingAnchor : v.trailingAnchor constant:-4].active = YES;
  if (d[@"group"]) { [f.leadingAnchor constraintEqualToAnchor:v.leadingAnchor constant:2].active = YES; return v; }
  NSImageView *im = [NSImageView imageViewWithImage:symbol(d[@"symbol"], 13, NSFontWeightRegular)]; im.translatesAutoresizingMaskIntoConstraints = NO; [v addSubview:im]; v.imageView = im;
  [NSLayoutConstraint activateConstraints:@[ [im.leadingAnchor constraintEqualToAnchor:v.leadingAnchor constant:2], [im.widthAnchor constraintEqualToConstant:20], [im.centerYAnchor constraintEqualToAnchor:v.centerYAnchor], [f.leadingAnchor constraintEqualToAnchor:im.trailingAnchor constant:6] ]]; return v;
}
- (void)tableViewSelectionDidChange:(NSNotification *)n { if (self.setting) return; NSInteger i = self.side.selectedRow; if (i < 0) return; NSString *k = self.items[i][@"key"]; if ([k isEqual:@"claude"]) [self act:k]; else [self go:k]; }
- (void)clicked:(id)s {
  NSInteger i = self.side.clickedRow; if (i < 0) return; NSString *k = self.items[i][@"key"]; if (![k hasPrefix:@"!"]) return;
  if ([k isEqual:@"!add"]) [self addFolder:nil]; else if (!self.unlocked) [self go:@"home"]; else if ([k isEqual:@"!code"]) [self terminal:nil]; else if ([k isEqual:@"!browser"]) [self act:@"browser"];
  else { [self.bridge json:@{ @"activate" : @([[k substringFromIndex:3] longLongValue]) }]; [self go:@"claude"]; }
}
- (void)closeWindow:(NSButton *)b { [self.bridge json:@{ @"close" : @(b.tag) }]; }
- (void)terminal:(id)s { [self terminalIn:nil]; }

- (void)go:(NSString *)key {
  self.key = key; BOOL p = [key hasPrefix:@"p:"]; self.folderPage.hidden = !p; self.stage.hidden = p; self.wanted = [key isEqual:@"claude"];
  if (p) { NSString *n = [key substringFromIndex:2]; [self.folderPage show:[self page:n] changes:self.changes[n]]; [self askLog:n]; }
  else { if (!self.wanted && self.unlocked && !self.aside && !self.home.ready) [self.home open:self.last ?: @{}]; [self reveal:self.wanted]; if (self.wanted && self.unlocked && !self.web) [self load]; }
  self.window.title = p ? [key substringFromIndex:2] : self.wanted ? @"Claude" : @"Claude Cage"; [self mark];
}
- (void)shield:(id)s { [self go:@"home"]; }
- (void)claude:(id)s { [self act:@"claude"]; }
- (void)browser:(id)s { [self act:@"browser"]; }
- (void)act:(NSString *)what {
  if ([what isEqual:@"add"]) { [self addFolder:nil]; return; }
  if ([what isEqual:@"claude"] || [what isEqual:@"browser"]) { if (!self.unlocked) { [self go:@"home"]; return; } if (self.aside) [self take]; if (!self.windows.count) { self.opening = YES; dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 25 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ if (self.opening) { self.opening = NO; [self reveal:self.wanted]; } }); } [self launch:@[ what ]]; [self go:@"claude"]; return; }
  [super act:what];
}
- (void)reveal:(BOOL)on {      // nothing to see until the first window is there
  if (on && self.unlocked && self.opening && !self.windows.count) { [super reveal:NO]; [self.home working:@"Opening\u2026"]; } else [super reveal:on];
}
- (void)opened { [super opened]; [self state]; [self.sync start]; [self watchDownloads]; __weak Native *me = self; self.bridge.began = ^{ me.windows = @[]; [me list]; }; if (self.wanted && !self.windows.count) [self act:@"claude"]; }
- (void)closed { [self state]; }      // your folders go on being looked after: that has nothing to do with the internet

// ---------- your folders ----------
- (void)synced:(NSDictionary *)d {
  NSString *n = text(d[@"project"]);
  if (d[@"files"]) { self.projects[n] = d; [self list]; if ([self.key isEqual:[@"p:" stringByAppendingString:n]]) [self.folderPage show:[self page:n] changes:self.changes[n]]; }
  else if (d[@"log"]) { n = text(d[@"log"]); self.changes[n] = list(d[@"changes"]); if ([self.key isEqual:[@"p:" stringByAppendingString:n]]) [self.folderPage show:[self page:n] changes:self.changes[n]]; }
  else if (d[@"mentions"]) { if (!self.folderPage.named) self.folderPage.named = [NSMutableDictionary dictionary]; NSMutableOrderedSet *s = self.folderPage.named[n]; if (!s) s = self.folderPage.named[n] = [NSMutableOrderedSet orderedSet]; if (s.count < 5000) [s addObject:text(d[@"mentions"])]; }
  else if (d[@"change"]) { if ([self.key isEqual:[@"p:" stringByAppendingString:n]]) { [NSObject cancelPreviousPerformRequestsWithTarget:self selector:@selector(askLog:) object:n]; [self performSelector:@selector(askLog:) withObject:n afterDelay:0.3]; } }
  else if (d[@"added"]) { void (^a)(NSString *, NSString *) = self.added; self.added = nil; if (a) a(text(d[@"added"]), nil); }
  else if (d[@"removed"]) { [self.projects removeObjectForKey:text(d[@"removed"])]; [self list]; if ([self.key isEqual:[@"p:" stringByAppendingString:text(d[@"removed"])]]) [self go:@"home"]; }
  else if (d[@"error"]) { void (^a)(NSString *, NSString *) = self.added; self.added = nil; if (a) a(nil, text(d[@"error"])); else alert(self.window, @"That did not work", text(d[@"error"])); }
}
- (NSDictionary *)page:(NSString *)n { NSDictionary *p = self.projects[n] ?: @{}; if (![n isEqual:kMac] || self.direct) return p; NSMutableDictionary *m = [p mutableCopy]; m[@"trouble"] = @"away"; return m; }
- (Talk *)keeper:(NSString *)n { return [self.projects[n][@"direct"] isEqual:@YES] ? self.files : self.sync; }
- (void)filed:(NSDictionary *)d {
  if (d[@"switched"] && ![self.info[@"files"] isEqual:@"on"]) { [self.projects removeObjectForKey:kMac]; if ([self.key isEqual:[@"p:" stringByAppendingString:kMac]]) [self go:@"home"]; }
  if (d[@"switched"]) { [self list]; return; }
  if (d[@"files"]) { NSArray *was = list(self.projects[kMac][@"held"]), *now = list(d[@"held"]); if (self.projects[kMac] && now.count > was.count) [self keptBack:now.lastObject more:now.count - was.count - 1]; }
  if (d[@"files"] || d[@"log"] || d[@"change"] || d[@"error"]) { [self synced:d]; return; }
  [super filed:d]; if (d[@"mounted"] && [self.key isEqual:[@"p:" stringByAppendingString:kMac]]) [self.folderPage show:[self page:kMac] changes:self.changes[kMac]];
  NSString *p = text(d[@"saved"]); if (p.length && self.shown) [self tip:[NSString stringWithFormat:@"\u201c%@\u201d is in your Downloads folder", p.lastPathComponent] button:@"Show in Finder" then:^{ [NSWorkspace.sharedWorkspace activateFileViewerSelectingURLs:@[ [NSURL fileURLWithPath:p] ]]; }];
}
- (void)keptBack:(NSDictionary *)h more:(NSUInteger)n {      // once in a while at most: a search looks into many files
  double t = NSDate.date.timeIntervalSince1970; if (![h isKindOfClass:NSDictionary.class] || t - self.heldAt < 60) return; self.heldAt = t; BOOL its = [h[@"claude"] isEqual:@YES]; NSString *f = [NSString stringWithFormat:@"\u201c%@\u201d", text(h[@"file"]).lastPathComponent];
  NSString *s = [NSString stringWithFormat:its ? @"Claude\u2019s %@ waits for your OK" : @"%@ was kept from Claude", n ? [f stringByAppendingFormat:@" and %lu more", (unsigned long)n] : f];
  if (NSApp.active && self.window.keyWindow) { [self tip:s button:@"Decide\u2026" then:^{ [self go:[@"p:" stringByAppendingString:kMac]]; [self.folderPage kept]; }]; return; }
  [self post:@"held" title:s text:its ? @"Your Mac or your editor could run what is in it without asking." : @"It may hold passwords or keys. Click to decide."];
}
- (void)tip:(NSString *)s button:(NSString *)b then:(void (^)(void))then {
  [self.tip removeFromSuperview]; self.tipped = then; NSTextField *t = [NSTextField labelWithString:s]; t.font = [NSFont systemFontOfSize:13]; t.lineBreakMode = NSLineBreakByTruncatingMiddle; [t setContentCompressionResistancePriority:200 forOrientation:NSLayoutConstraintOrientationHorizontal];
  NSButton *k = [NSButton buttonWithTitle:b target:self action:@selector(tipPressed:)]; k.controlSize = NSControlSizeSmall; NSStackView *r = [NSStackView stackViewWithViews:@[ t, k ]]; r.spacing = 12; r.edgeInsets = NSEdgeInsetsMake(8, 16, 8, 10);
  NSVisualEffectView *v = [NSVisualEffectView new]; v.material = NSVisualEffectMaterialPopover; v.blendingMode = NSVisualEffectBlendingModeWithinWindow; v.state = NSVisualEffectStateActive; v.wantsLayer = YES; v.layer.cornerRadius = 10; v.layer.borderWidth = 0.5; v.layer.borderColor = [NSColor.labelColor colorWithAlphaComponent:0.2].CGColor; v.translatesAutoresizingMaskIntoConstraints = r.translatesAutoresizingMaskIntoConstraints = NO; [v addSubview:r]; [self.body addSubview:v];
  [NSLayoutConstraint activateConstraints:@[ [r.topAnchor constraintEqualToAnchor:v.topAnchor], [r.bottomAnchor constraintEqualToAnchor:v.bottomAnchor], [r.leadingAnchor constraintEqualToAnchor:v.leadingAnchor], [r.trailingAnchor constraintEqualToAnchor:v.trailingAnchor], [v.centerXAnchor constraintEqualToAnchor:self.body.centerXAnchor], [v.bottomAnchor constraintEqualToAnchor:self.body.bottomAnchor constant:-20], [v.widthAnchor constraintLessThanOrEqualToConstant:560] ]];
  self.tip = v; __weak Native *me = self; dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 6 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{ if (me.tip == v) { [v removeFromSuperview]; me.tip = nil; me.tipped = nil; } });
}
- (void)tipPressed:(id)s { void (^t)(void) = self.tipped; [self.tip removeFromSuperview]; self.tip = nil; self.tipped = nil; if (t) t(); }
- (void)askLog:(NSString *)n { [[self keeper:n] say:[@"log\t" stringByAppendingString:n]]; }
static NSString *word(NSString *s) { return [[[s stringByReplacingOccurrencesOfString:@"%" withString:@"%25"] stringByReplacingOccurrencesOfString:@"\t" withString:@"%09"] stringByReplacingOccurrencesOfString:@"\n" withString:@"%0A"]; }
- (NSString *)projectAt:(NSString *)path { for (NSString *n in self.projects) { NSString *p = text(self.projects[n][@"path"]); if ([path isEqual:p] || [path hasPrefix:[p stringByAppendingString:@"/"]]) return n; } return nil; }
- (void)connect:(NSURL *)u then:(void (^)(NSString *))then {      // gives the folder's place in the cage
  NSString *path = u.URLByResolvingSymlinksInPath.path, *n = [self projectAt:path], *shared = self.shared; if ([path hasPrefix:@"/private/"] && [shared hasPrefix:@"/tmp"]) shared = [@"/private" stringByAppendingString:shared];
  if (n) { then([[@"/workspace/Projects/" stringByAppendingString:n] stringByAppendingString:[path substringFromIndex:text(self.projects[n][@"path"]).length]]); return; }
  if (shared && [path hasPrefix:[shared stringByAppendingString:@"/"]]) { then([@"/workspace" stringByAppendingString:[path substringFromIndex:shared.length]]); return; }
  NSAlert *a = [NSAlert new]; a.messageText = [NSString stringWithFormat:@"Let Claude work in \u201c%@\u201d?", u.lastPathComponent];
  a.informativeText = @"Claude gets its own copy of this folder. What it changes there appears in yours within a second, and you can undo it.\n\nPasswords, keys and Git\u2019s own files stay on your Mac. Claude never learns where the folder is, or your account name.";
  [a addButtonWithTitle:@"Connect"]; [a addButtonWithTitle:@"Cancel"];
  [a beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) {
    if (r != NSAlertFirstButtonReturn) { then(nil); return; }
    __weak Native *me = self; self.added = ^(NSString *name, NSString *why) { if (why) dispatch_async(dispatch_get_main_queue(), ^{ alert(me.window, @"That folder cannot be connected", why); }); then(name ? [@"/workspace/Projects/" stringByAppendingString:name] : nil); };
    [self.sync start]; [self.sync say:[@"add\t" stringByAppendingString:word(path)]];
  }];
}
- (void)give:(NSURL *)u then:(void (^)(NSString *))then {      // a folder: where it is, and one that is not among your files, such as on another disk, as a copy
  [self where:@[ u ] then:^(NSArray *at) { if (at[0] != NSNull.null) then(at[0]); else [self connect:u then:then]; }];
}
- (void)addFolder:(id)s {
  NSOpenPanel *o = [NSOpenPanel openPanel]; o.canChooseFiles = NO; o.canChooseDirectories = YES; o.canCreateDirectories = YES; o.message = self.direct ? @"Choose the folder to open in Claude Code." : @"Choose the folder Claude should work in."; o.prompt = self.direct ? @"Open" : @"Choose";
  [o beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r == NSModalResponseOK && o.URL) dispatch_async(dispatch_get_main_queue(), ^{ [self give:o.URL then:^(NSString *in) { if ([in hasPrefix:@"/home/me"]) [self terminalIn:in]; else if ([in hasPrefix:@"/workspace/Projects/"]) [self go:[@"p:" stringByAppendingString:[in substringFromIndex:20].pathComponents.firstObject]]; }]; }); }];
}
- (void)folder:(NSString *)what with:(NSString *)x {
  NSString *n = [self.key hasPrefix:@"p:"] ? [self.key substringFromIndex:2] : nil; if (!n) return; void (^say)(NSString *, NSString *) = ^(NSString *c, NSString *y) { [[self keeper:n] say:y ? [NSString stringWithFormat:@"%@\t%@\t%@", c, word(n), word(y)] : [NSString stringWithFormat:@"%@\t%@", c, word(n)]]; };
  if ([what isEqual:@"finder"]) [NSWorkspace.sharedWorkspace activateFileViewerSelectingURLs:@[ [NSURL fileURLWithPath:text(self.projects[n][@"path"]) isDirectory:YES] ]];
  else if ([what isEqual:@"code"]) { if (self.unlocked) [self terminalIn:[n isEqual:kMac] ? @"/home/me" : [@"/workspace/Projects/" stringByAppendingString:n]]; else [self go:@"home"]; }
  else if ([what isEqual:@"delete-yes"]) say(@"delete", @"yes"); else if ([what isEqual:@"delete-no"]) say(@"delete", @"no"); else if ([what isEqual:@"copy-again"]) say(what, nil);
  else if ([what isEqual:@"remove"]) { [self sure:[NSString stringWithFormat:@"Disconnect \u201c%@\u201d?", n] info:@"Your folder stays exactly as it is. Claude\u2019s copy is set aside in the shared folder, under Disconnected Projects." yes:@"Disconnect" then:^{ say(@"remove", nil); }]; }
  else if ([what isEqual:@"share"]) [self sure:[NSString stringWithFormat:@"Give Claude \u201c%@\u201d?", x.lastPathComponent] info:@"It was kept back because it may hold passwords or keys. Whatever is in it can end up in a conversation, and so leave your Mac." yes:@"Share" then:^{ say(what, x); }];
  else if ([what isEqual:@"apply"]) [self sure:[NSString stringWithFormat:@"Use Claude\u2019s version of \u201c%@\u201d?", x.lastPathComponent] info:@"Your Mac or your editor may run what is in this file without asking. Look at it first if you are not sure. Your version is kept for undo." yes:@"Use It" then:^{ say(what, x); }];
  else if ([what isEqual:@"undo-since"]) [self sure:@"Undo all of that?" info:@"Every file goes back to how it was then. What is there now is kept, so this can be undone as well." yes:@"Undo" then:^{ say(what, x); }];
  else say(what, x);
}
- (void)sure:(NSString *)t info:(NSString *)i yes:(NSString *)y then:(void (^)(void))then { NSAlert *a = [NSAlert new]; a.messageText = t; a.informativeText = i; [a addButtonWithTitle:y]; [a addButtonWithTitle:@"Cancel"]; [a beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r == NSAlertFirstButtonReturn) then(); }]; }

// ---------- from inside the cage ----------
- (void)heard:(NSDictionary *)d {
  [super heard:d];
  if (d[@"windows"]) { NSMutableArray *a = [NSMutableArray array]; for (id w in list(d[@"windows"])) if ([w isKindOfClass:NSDictionary.class] && [w[@"id"] isKindOfClass:NSNumber.class] && a.count < 30) [a addObject:w]; BOOL had = self.windows.count > 0; self.windows = a; [self list];
    if (a.count && self.opening) { self.opening = NO; dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 400 * NSEC_PER_MSEC), dispatch_get_main_queue(), ^{ [self reveal:self.wanted]; }); }      // it has drawn itself by then
    else if (had && !a.count && [self.key isEqual:@"claude"] && self.unlocked) [self go:@"home"]; }      // the last one was closed
  else if ([d[@"dialog"] isKindOfClass:NSNumber.class]) [self dialog:d];
  else if ([d[@"notify"] isKindOfClass:NSNumber.class]) [self notify:d];
  else if ([d[@"unnotify"] isKindOfClass:NSNumber.class]) [UNUserNotificationCenter.currentNotificationCenter removeDeliveredNotificationsWithIdentifiers:@[ [d[@"unnotify"] stringValue] ]];
  else if (d[@"reveal"]) { NSMutableArray *u = [NSMutableArray array]; for (NSString *p in list(d[@"reveal"])) { NSString *m = [self onMac:text(p)]; if (m) [u addObject:[NSURL fileURLWithPath:m]]; } if (u.count) [NSWorkspace.sharedWorkspace activateFileViewerSelectingURLs:u]; }
}
- (NSString *)onMac:(NSString *)p {      // /workspace/... or /home/me/... as the Mac calls it; for a connected folder, your own one
  if ([p containsString:@"/../"] || [p hasSuffix:@"/.."]) return nil;
  if ([p hasPrefix:@"/home/me/"]) { NSString *in = [p substringFromIndex:9], *c = @"iCloud Drive"; return [NSHomeDirectory() stringByAppendingPathComponent:[in isEqual:c] || [in hasPrefix:[c stringByAppendingString:@"/"]] ? [@"Library/Mobile Documents/com~apple~CloudDocs" stringByAppendingString:[in substringFromIndex:c.length]] : in]; }
  if (![p hasPrefix:@"/workspace/"]) return nil; NSString *in = [p substringFromIndex:11];
  if ([in hasPrefix:@"Projects/"]) { NSArray *c = [in componentsSeparatedByString:@"/"]; NSDictionary *q = c.count > 1 ? self.projects[c[1]] : nil; if (q) return [[@[ text(q[@"path"]) ] arrayByAddingObjectsFromArray:[c subarrayWithRange:NSMakeRange(2, c.count - 2)]] componentsJoinedByString:@"/"]; }
  return [self.shared stringByAppendingPathComponent:in];
}
- (void)dialog:(NSDictionary *)d {      // a file dialog of Claude or the browser, as the Mac's own
  NSNumber *n = d[@"dialog"]; NSString *kind = text(d[@"kind"]); BOOL folder = [d[@"folder"] isEqual:@YES]; void (^answer)(NSArray *) = ^(NSArray *p) { [self.bridge json:@{ @"dialog" : n, @"paths" : p ?: NSNull.null }]; };
  if (!self.shown || self.window.attachedSheet) { answer(nil); return; }      // only while you are looking at it
  if ([kind isEqual:@"open"]) {
    NSOpenPanel *o = [NSOpenPanel openPanel]; o.canChooseFiles = !folder; o.canChooseDirectories = folder; o.canCreateDirectories = folder; o.allowsMultipleSelection = [d[@"many"] isEqual:@YES]; o.message = folder ? @"Choose the folder Claude should work in." : self.direct ? @"" : @"Claude gets a copy of what you choose."; o.prompt = folder ? @"Choose" : @"Open";
    NSMutableSet *types = [NSMutableSet set]; BOOL any = NO;
    for (NSDictionary *k in list(d[@"kinds"])) if ([k isKindOfClass:NSDictionary.class]) for (NSString *m in list(k[@"match"])) {      // *.[pP][nN][gG]
      NSString *e = [text(m) stringByReplacingOccurrencesOfString:@"\\[(.)[^\\]]*\\]" withString:@"$1" options:NSRegularExpressionSearch range:NSMakeRange(0, text(m).length)].lowercaseString; UTType *t = [e hasPrefix:@"*."] ? [UTType typeWithFilenameExtension:[e substringFromIndex:2]] : [e containsString:@"/"] ? [UTType typeWithMIMEType:e] : nil; if (t) [types addObject:t]; else any = YES; }
    if (types.count && !any && !folder) o.allowedContentTypes = types.allObjects;
    [o beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) {
      if (r != NSModalResponseOK || !o.URLs.count) { answer(nil); return; }
      dispatch_async(dispatch_get_main_queue(), ^{ if (folder) [self give:o.URLs.firstObject then:^(NSString *in) { answer(in ? @[ in ] : nil); }]; else [self where:o.URLs then:^(NSArray *at) { NSMutableArray *seen = [NSMutableArray array], *rest = [NSMutableArray array]; for (NSUInteger i = 0; i < at.count; i++) if (at[i] == NSNull.null) [rest addObject:o.URLs[i]]; else [seen addObject:at[i]]; if (rest.count) [self hand:rest with:seen then:answer]; else answer(seen); }]; });
    }]; return;
  }
  NSArray *names = list(d[@"names"]); NSString *box = [@"Outbox/" stringByAppendingString:[NSUUID.UUID.UUIDString substringToIndex:8]];
  void (^into)(NSURL *, NSArray *, BOOL) = ^(NSURL *dir, NSArray *files, BOOL replace) {      // the program writes to the place itself where it can; elsewhere it writes into the shared folder, and the file is fetched from there
    [self where:@[ dir ] then:^(NSArray *at) { NSMutableArray *in = [NSMutableArray array]; for (NSString *f in files) if (at[0] != NSNull.null) [in addObject:[at[0] stringByAppendingPathComponent:f]]; else { [in addObject:[NSString stringWithFormat:@"/workspace/%@/%@", box, f]]; [self fetch:[box stringByAppendingPathComponent:f] to:[dir URLByAppendingPathComponent:f] replace:replace tries:1200 size:-1]; } answer(in); }];
  };
  NSURL *downloads = [NSFileManager.defaultManager URLsForDirectory:NSDownloadsDirectory inDomains:NSUserDomainMask].firstObject; NSMutableArray *plain = [NSMutableArray array]; for (NSString *x in names) { NSString *f = [text(x).lastPathComponent stringByReplacingOccurrencesOfString:@"/" withString:@"-"]; if (f.length) [plain addObject:f]; }
  if (self.direct && plain.count && [self.front containsString:@"anthropic.claude"] && ![NSUserDefaults.standardUserDefaults boolForKey:@"AskWhere"]) {      // what you download in Claude goes to Downloads, like everywhere else
    NSMutableArray *as = [NSMutableArray array]; for (NSString *f in plain) { NSString *t = f; for (int i = 1; [NSFileManager.defaultManager fileExistsAtPath:[downloads.path stringByAppendingPathComponent:t]] || [as containsObject:t]; i++) { t = [NSString stringWithFormat:@"%@ (%d)", f.stringByDeletingPathExtension, i]; if (f.pathExtension.length) t = [t stringByAppendingPathExtension:f.pathExtension]; } [as addObject:t]; }
    into(downloads, as, NO); return;
  }
  if ([kind isEqual:@"save-all"]) {
    NSOpenPanel *o = [NSOpenPanel openPanel]; o.canChooseFiles = NO; o.canChooseDirectories = YES; o.canCreateDirectories = YES; o.prompt = @"Save";
    [o beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r == NSModalResponseOK) into(o.URL, plain, NO); else answer(nil); }]; return;
  }
  NSSavePanel *s = [NSSavePanel savePanel]; s.nameFieldStringValue = plain.firstObject ?: @""; s.canCreateDirectories = YES; s.directoryURL = downloads;
  [s beginSheetModalForWindow:self.window completionHandler:^(NSModalResponse r) { if (r == NSModalResponseOK && s.URL) into(s.URL.URLByDeletingLastPathComponent, @[ s.URL.lastPathComponent ], YES); else answer(nil); }];
}
- (void)hand:(NSArray<NSURL *> *)files with:(NSArray *)more then:(void (^)(NSArray *))then {      // what Claude can see already is used where it is, everything else as a copy
  NSMutableArray *in = [more mutableCopy], *copy = [NSMutableArray array]; NSString *shared = self.shared;
  for (NSURL *u in files) { NSString *p = u.URLByResolvingSymlinksInPath.path, *n = [self projectAt:p], *c = n ? [NSString stringWithFormat:@"%@/Projects/%@%@", shared, n, [p substringFromIndex:text(self.projects[n][@"path"]).length]] : nil; if (c && [NSFileManager.defaultManager fileExistsAtPath:c]) [in addObject:[@"/workspace" stringByAppendingString:[c substringFromIndex:shared.length]]]; else if (shared && [p hasPrefix:[shared stringByAppendingString:@"/"]]) [in addObject:[@"/workspace" stringByAppendingString:[p substringFromIndex:shared.length]]]; else [copy addObject:u]; }
  if (!copy.count) { then(in); return; }
  NSArray *clean = withoutPlaces(copy); if (clean.count < copy.count) alert(self.window, @"A photo was left out", @"It says where it was taken, and that could not be removed."); if (!clean.count) { then(in.count ? in : nil); return; }
  [self run:[@[ @"sync", @"put" ] arrayByAddingObjectsFromArray:[clean valueForKey:@"path"]] text:nil done:^(int st, NSString *out) { for (NSString *l in [out componentsSeparatedByString:@"\n"]) if ([l hasPrefix:@"/workspace/"]) [in addObject:l]; then(in.count ? in : nil); }];
}
- (void)fetch:(NSString *)rel to:(NSURL *)to replace:(BOOL)replace tries:(int)n size:(long long)was {      // once the program in there has finished writing
  if (n <= 0) return;
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 700 * NSEC_PER_MSEC), dispatch_get_main_queue(), ^{
    NSString *p = [self.shared stringByAppendingPathComponent:rel]; NSDictionary *a = [NSFileManager.defaultManager attributesOfItemAtPath:p error:nil]; long long size = a && [a.fileType isEqual:NSFileTypeRegular] ? (long long)a.fileSize : -1; BOOL busy = [NSFileManager.defaultManager fileExistsAtPath:[p stringByAppendingString:@".crdownload"]];
    if (size < 0 || size != was || busy || -a.fileModificationDate.timeIntervalSinceNow < 0.6) { [self fetch:rel to:to replace:replace tries:n - 1 size:size]; return; }
    NSFileManager *m = NSFileManager.defaultManager; NSURL *dir = [m URLForDirectory:NSItemReplacementDirectory inDomain:NSUserDomainMask appropriateForURL:to create:YES error:nil]; if (!dir) return;
    [self run:@[ @"sync", @"take", rel, dir.path ] text:nil done:^(int st, NSString *out) {
      if (st || !placed(out)) { alert(self.window, @"The file could not be saved", out); return; } NSURL *f = [NSURL fileURLWithPath:placed(out)]; [self tag:f]; NSError *e = nil;
      if (replace && [to checkResourceIsReachableAndReturnError:nil]) [m trashItemAtURL:to resultingItemURL:nil error:nil];
      if (![m moveItemAtURL:f toURL:to error:&e]) alert(self.window, @"The file could not be saved", e.localizedDescription);
    }];
  });
}
- (void)tag:(NSURL *)f { [f setResourceValue:@{ (__bridge NSString *)kLSQuarantineTypeKey : (__bridge NSString *)kLSQuarantineTypeOtherDownload, (__bridge NSString *)kLSQuarantineAgentNameKey : @"Claude Cage Native" } forKey:NSURLQuarantinePropertiesKey error:nil]; }

// ---------- downloads: a copy goes to your own Downloads folder, as with any Mac app ----------
- (NSArray *)inDownloads { NSMutableArray *a = [NSMutableArray array]; for (NSString *f in [NSFileManager.defaultManager contentsOfDirectoryAtPath:[self.shared stringByAppendingPathComponent:@"Downloads"] error:nil]) if (![f hasPrefix:@"."] && ![@[ @"crdownload", @"part", @"tmp", @"download" ] containsObject:f.pathExtension.lowercaseString]) [a addObject:f]; return a; }
- (void)watchDownloads {
  if (self.downloads || !self.shared) return; NSString *p = [self.shared stringByAppendingPathComponent:@"Downloads"]; int fd = open(p.fileSystemRepresentation, O_EVTONLY | O_NOFOLLOW); if (fd < 0) return; self.known = [NSMutableSet setWithArray:[self inDownloads]];
  self.downloads = dispatch_source_create(DISPATCH_SOURCE_TYPE_VNODE, fd, DISPATCH_VNODE_WRITE | DISPATCH_VNODE_DELETE | DISPATCH_VNODE_RENAME, dispatch_get_main_queue()); __weak Native *me = self;
  dispatch_source_set_event_handler(self.downloads, ^{ Native *s = me; if (!s) return; if (dispatch_source_get_data(s.downloads) & (DISPATCH_VNODE_DELETE | DISPATCH_VNODE_RENAME)) { dispatch_source_cancel(s.downloads); s.downloads = nil; return; } NSArray *now = [s inDownloads]; [s.known intersectSet:[NSSet setWithArray:now]]; for (NSString *f in now) if (![s.known containsObject:f]) { [s.known addObject:f]; [s arrived:f size:-1 tries:900]; } });
  dispatch_source_set_cancel_handler(self.downloads, ^{ close(fd); }); dispatch_resume(self.downloads);
}
- (void)arrived:(NSString *)f size:(long long)was tries:(int)n {
  if (n <= 0) return;
  dispatch_after(dispatch_time(DISPATCH_TIME_NOW, NSEC_PER_SEC), dispatch_get_main_queue(), ^{
    NSString *p = [[self.shared stringByAppendingPathComponent:@"Downloads"] stringByAppendingPathComponent:f]; NSDictionary *a = [NSFileManager.defaultManager attributesOfItemAtPath:p error:nil]; if (!a) { [self.known removeObject:f]; return; } if (![a.fileType isEqual:NSFileTypeRegular]) return;
    if ((long long)a.fileSize != was || !a.fileSize) { [self arrived:f size:a.fileSize tries:n - 1]; return; }
    NSString *to = [NSFileManager.defaultManager URLsForDirectory:NSDownloadsDirectory inDomains:NSUserDomainMask].firstObject.path;
    [self run:@[ @"sync", @"take", [@"Downloads/" stringByAppendingString:f], to ] text:nil done:^(int st, NSString *out) { NSString *p = st ? nil : placed(out); if (!p) return; [self tag:[NSURL fileURLWithPath:p]]; [NSDistributedNotificationCenter.defaultCenter postNotificationName:@"com.apple.DownloadFileFinished" object:p]; }];      // the Downloads folder in the Dock bounces
  });
}

// ---------- notifications ----------
- (void)notify:(NSDictionary *)d {
  if (NSApp.active && self.shown && self.window.keyWindow) return;      // you are looking at it
  [self post:[d[@"notify"] stringValue] title:text(d[@"title"]).length ? text(d[@"title"]) : @"Claude" text:text(d[@"text"])];
}
- (void)post:(NSString *)n title:(NSString *)t text:(NSString *)b {
  UNUserNotificationCenter *c = UNUserNotificationCenter.currentNotificationCenter; c.delegate = self; UNMutableNotificationContent *m = [UNMutableNotificationContent new]; m.title = t; m.body = b; if (![n isEqual:@"held"]) m.sound = UNNotificationSound.defaultSound;
  [c requestAuthorizationWithOptions:UNAuthorizationOptionAlert | UNAuthorizationOptionSound completionHandler:^(BOOL ok, NSError *e) { if (ok) [c addNotificationRequest:[UNNotificationRequest requestWithIdentifier:n content:m trigger:nil] withCompletionHandler:nil]; }];
}
- (void)userNotificationCenter:(UNUserNotificationCenter *)c didReceiveNotificationResponse:(UNNotificationResponse *)r withCompletionHandler:(void (^)(void))done { NSString *i = r.notification.request.identifier; NSInteger n = i.integerValue; dispatch_async(dispatch_get_main_queue(), ^{ [self.window makeKeyAndOrderFront:nil]; [NSApp activateIgnoringOtherApps:YES]; if ([i isEqual:@"held"]) { [self go:[@"p:" stringByAppendingString:kMac]]; [self.folderPage kept]; return; } if (self.unlocked) [self go:@"claude"]; [self.bridge json:@{ @"clicked" : @(n) }]; }); done(); }
@end
