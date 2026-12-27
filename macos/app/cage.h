// What the parts of the app know of each other. main.m: the window onto the cage. home.m: the page with the shield.
// native.m: Claude Cage Native, the same without a Linux desktop.
#import <Cocoa/Cocoa.h>
#import <WebKit/WebKit.h>

static inline NSString *command(void) { return [NSBundle.mainBundle objectForInfoDictionaryKey:@"GoldCageCommand"]; }
static inline BOOL native(void) { return [[NSBundle.mainBundle objectForInfoDictionaryKey:@"GoldCageStyle"] isEqual:@"native"]; }
static inline NSString *text(id v) { return [v isKindOfClass:NSString.class] ? v : @""; }      // what comes out of the cage can be anything
static inline NSArray *list(id v) { return [v isKindOfClass:NSArray.class] ? v : @[]; }
static inline NSImage *symbol(NSString *name, CGFloat size, NSFontWeight w) { return [[NSImage imageWithSystemSymbolName:name accessibilityDescription:nil] imageWithSymbolConfiguration:[NSImageSymbolConfiguration configurationWithPointSize:size weight:w]]; }
static inline NSTextField *label(NSString *s, NSFont *f, NSColor *c) { NSTextField *t = [NSTextField wrappingLabelWithString:s]; t.font = f; t.textColor = c; t.selectable = NO; return t; }
static inline NSString *placed(NSString *out) { NSString *p = nil; for (NSString *l in [out componentsSeparatedByString:@"\n"]) if ([l hasPrefix:@"/"]) p = l; return p; }      // the last line, where `sync take` says where the file is
void alert(NSWindow *w, NSString *title, NSString *info);

// A command that keeps running and talks in lines; started again when it stops by itself.
@interface Talk : NSObject
@property (copy) void (^heard)(NSDictionary *);      // a line of JSON, or { line: ... }
@property (copy) void (^began)(void);
- (instancetype)initWithProfile:(NSString *)p args:(NSArray<NSString *> *)a;
- (void)start; - (void)stop; - (void)leave; - (void)say:(NSString *)line;      // leave: this app ends, the command is to go on for as long as the cage does
  - (void)json:(NSDictionary *)d;
@end

// The page with the shield: starting, checking, a question, locked, or ready.
@interface Home : NSView
@property (copy) void (^act)(NSString *);            // start, check, yes, no, or a tile's name
@property (strong) NSArray<NSArray<NSString *> *> *tiles;     // name, title, symbol
@property (readonly) BOOL ready;
- (void)working:(NSString *)s;
- (void)say:(NSString *)title info:(NSString *)info button:(NSString *)b act:(NSString *)a;
- (void)checking; - (void)add:(NSDictionary *)row; - (void)note:(NSString *)s;
- (void)open:(NSDictionary *)d; - (void)ask:(NSDictionary *)d; - (void)locked:(NSDictionary *)d; - (void)paused:(NSString *)why;
@end

@interface Web : WKWebView                           // takes files dropped on it for itself, where `drop` is set
@property (copy) void (^drop)(NSArray<NSURL *> *);
@end

@interface Cage : NSObject <NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate, WKScriptMessageHandlerWithReply>
@property (copy) NSString *profile;
@property (strong) NSWindow *window;
@property (strong) NSView *stage;                    // where the web view and the home page are shown
@property (strong) Web *web;
@property (strong) Home *home;
@property (strong) NSPanel *output;
@property (strong) NSTextView *outputText;
@property (strong) NSDictionary<NSString *, NSString *> *info;
@property (strong) NSTimer *watch;
@property (strong) NSMapTable<WKDownload *, NSURL *> *saving;
@property (strong) Talk *lock, *bridge, *files, *sync;      // what the gateway says; what the cage says; the filter for your files; the layer for connected folders
@property (copy) NSString *front;                    // the program in front in the cage
@property (strong) NSDictionary *last;               // what the last check that passed found
@property BOOL live, busy, declined, checking, unlocked, shown, wanted, aside;      // aside: the other app shows this cage now
@property int misses;
- (instancetype)initWithProfile:(NSString *)profile;
- (void)build; - (void)open; - (void)start:(id)s; - (void)check:(id)s; - (void)load; - (void)drop; - (void)opened; - (void)closed; - (void)take; - (void)reveal:(BOOL)on;
- (void)run:(NSArray<NSString *> *)args text:(void (^)(NSString *))text done:(void (^)(int, NSString *))done;
- (void)readInfo:(void (^)(BOOL))then;
- (void)showOutput:(NSString *)title args:(NSArray *)args then:(void (^)(int))then; - (void)lookNow;
- (void)act:(NSString *)what; - (void)heard:(NSDictionary *)d; - (void)launch:(NSArray *)what; - (void)sendFiles:(NSArray<NSURL *> *)files; - (void)terminalIn:(NSString *)folder;
- (NSString *)shared;                                // the shared folder on this Mac
@property BOOL direct;                               // your files are in the cage right now, by way of files.c
- (void)filed:(NSDictionary *)d;                     // what files.c says
- (void)where:(NSArray<NSURL *> *)files then:(void (^)(NSArray *))then;      // what the cage calls them; NSNull for one it does not get to see
@end

@interface Native : Cage <NSToolbarDelegate, NSTableViewDataSource, NSTableViewDelegate>
- (void)addFolder:(id)s; - (void)go:(NSString *)key;
@end

NSArray<NSURL *> *withoutPlaces(NSArray<NSURL *> *files);      // photos: a copy that does not say where they were taken
NSArray<NSURL *> *filesOn(NSPasteboard *p);
