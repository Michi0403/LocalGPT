#import <AppKit/AppKit.h>

@interface ProductLauncher : NSObject <NSApplicationDelegate, NSWindowDelegate>
@property(nonatomic, strong) NSTask *serverLauncher;
@property(nonatomic, strong) NSWindow *consoleWindow;
@property(nonatomic, strong) NSTextView *consoleText;
@property(nonatomic, strong) NSTimer *logTimer;
@property(nonatomic, strong) NSURL *logURL;
@property(nonatomic) unsigned long long logLength;
@property(nonatomic) BOOL quitting;
@end

@implementation ProductLauncher

- (void)refreshConsole:(NSTimer *)timer {
    (void)timer;
    if (!self.consoleText) { return; }
    NSFileHandle *log = [NSFileHandle fileHandleForReadingFromURL:self.logURL error:NULL];
    unsigned long long length = 0;
    if (!log || ![log seekToEndReturningOffset:&length error:NULL] || length == self.logLength) {
        return;
    }

    const NSUInteger displayLimit = 64 * 1024;
    if (![log seekToOffset:(length > displayLimit ? length - displayLimit : 0) error:NULL]) {
        return;
    }
    NSData *data = [log readDataUpToLength:displayLimit error:NULL];
    if (!data.length) {
        return;
    }

    // A bounded read can start in a UTF-8 character. Skip its leading continuation bytes.
    const unsigned char *bytes = data.bytes;
    NSUInteger start = 0;
    while (start < data.length && (bytes[start] & 0xc0) == 0x80) {
        start++;
    }
    NSString *latest = [[NSString alloc] initWithBytes:bytes + start length:data.length - start
                                             encoding:NSUTF8StringEncoding];
    if (latest) {
        self.logLength = length;
        self.consoleText.string = latest;
        [self.consoleText scrollRangeToVisible:NSMakeRange(latest.length, 0)];
    }
}

- (void)openConsole:(NSString *)product {
    NSRect frame = NSMakeRect(0, 0, 820, 420);
    NSWindow *window = [[NSWindow alloc] initWithContentRect:frame
                                                  styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable |
                                                            NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskResizable
                                                    backing:NSBackingStoreBuffered defer:NO];
    window.title = [product stringByAppendingString:@" Console"];
    window.releasedWhenClosed = NO;
    window.delegate = self;
    NSScrollView *scroll = [[NSScrollView alloc] initWithFrame:frame];
    scroll.hasVerticalScroller = YES;
    scroll.autoresizingMask = NSViewWidthSizable | NSViewHeightSizable;
    NSTextView *text = [[NSTextView alloc] initWithFrame:frame];
    text.editable = NO;
    text.verticallyResizable = YES;
    text.autoresizingMask = NSViewWidthSizable;
    text.font = [NSFont monospacedSystemFontOfSize:12 weight:NSFontWeightRegular];
    text.string = @"Starting…";
    scroll.documentView = text;
    window.contentView = scroll;
    self.consoleWindow = window;
    self.consoleText = text;
    [window center];
    [window makeKeyAndOrderFront:nil];
    self.logTimer = [NSTimer scheduledTimerWithTimeInterval:0.5 target:self
                                                  selector:@selector(refreshConsole:) userInfo:nil repeats:YES];
    [self refreshConsole:nil];
}

- (void)applicationDidFinishLaunching:(NSNotification *)notification {
    (void)notification;
    NSBundle *bundle = NSBundle.mainBundle;
    NSString *product = [bundle objectForInfoDictionaryKey:@"CFBundleName"];
    NSMenu *menu = [NSMenu new];
    NSMenuItem *appItem = [menu addItemWithTitle:product action:NULL keyEquivalent:@""];
    appItem.submenu = [[NSMenu alloc] initWithTitle:product];
    [appItem.submenu addItemWithTitle:[@"Quit " stringByAppendingString:product]
                             action:@selector(terminate:) keyEquivalent:@"q"];
    NSApp.mainMenu = menu;

    NSString *showConsoleKey = [product.uppercaseString stringByAppendingString:@"_SHOW_CONSOLE"];
    NSMutableDictionary *environment = [NSProcessInfo.processInfo.environment mutableCopy];
    NSString *setting = [environment[showConsoleKey] lowercaseString];
    self.logURL = [NSURL fileURLWithPath:[NSHomeDirectory() stringByAppendingPathComponent:
                       [NSString stringWithFormat:@"Library/Logs/%@/launcher.log", product]]];
    if (![@[@"0", @"false", @"no", @"off"] containsObject:setting ?: @""]) {
        [self openConsole:product];
    }

    // The visible console belongs to the app. A separate Terminal tail can hold up logout.
    environment[showConsoleKey] = @"0";
    environment[@"MAC_APP_CONSOLE"] = @"1";
    NSTask *task = [NSTask new];
    task.executableURL = [bundle.resourceURL URLByAppendingPathComponent:@"run-server.sh"];
    task.environment = environment;
    __weak ProductLauncher *owner = self;
    task.terminationHandler = ^(NSTask *finished) {
        // AppKit runs a modal event loop while a Quit request is deferred.
        [owner performSelectorOnMainThread:@selector(launcherFinished:)
                                withObject:@(finished.terminationStatus)
                             waitUntilDone:NO
                                     modes:@[NSRunLoopCommonModes, NSModalPanelRunLoopMode]];
    };
    NSError *error;
    self.serverLauncher = task;
    if (![task launchAndReturnError:&error]) {
        self.serverLauncher = nil;
        NSAlert *alert = [NSAlert alertWithError:error];
        [alert runModal];
        [NSApp terminate:nil];
    }
}

- (void)launcherFinished:(NSNumber *)status {
    self.serverLauncher = nil;
    [self refreshConsole:nil];
    [self.logTimer invalidate];
    self.logTimer = nil;
    if (self.quitting) {
        [NSApp replyToApplicationShouldTerminate:YES];
    } else if (status.intValue == 0) {
        [NSApp terminate:nil];
    } else {
        NSAlert *alert = [NSAlert new];
        alert.messageText = @"Local web host exited";
        alert.informativeText = [NSString stringWithFormat:@"Exit status: %d. See the startup log for details.", status.intValue];
        [alert addButtonWithTitle:@"Close"];
        [alert addButtonWithTitle:@"Open Log"];
        if ([alert runModal] == NSAlertSecondButtonReturn) {
            [NSWorkspace.sharedWorkspace openURL:self.logURL];
        }
        [NSApp terminate:nil];
    }
}

- (NSApplicationTerminateReply)applicationShouldTerminate:(NSApplication *)sender {
    (void)sender;
    if (!self.serverLauncher.running) {
        return NSTerminateNow;
    }
    if (!self.quitting) {
        self.quitting = YES;
        [self.serverLauncher terminate];
    }
    return NSTerminateLater;
}

- (void)windowWillClose:(NSNotification *)notification {
    (void)notification;
    // Finish dismissing the window before AppKit waits for the server to stop.
    dispatch_async(dispatch_get_main_queue(), ^{
        [NSApp terminate:nil];
    });
}

@end

int main(void) {
    @autoreleasepool {
        NSApplication *app = NSApplication.sharedApplication;
        [app setActivationPolicy:NSApplicationActivationPolicyRegular];
        __attribute__((objc_precise_lifetime)) ProductLauncher *launcher = [ProductLauncher new];
        app.delegate = launcher;
        [app run];
    }
    return 0;
}
