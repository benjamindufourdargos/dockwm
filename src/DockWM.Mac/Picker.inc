// AppKit sends the selection click to these panels, never to the app underneath.
enum { PickBegin, PickHover, PickPress, PickRelease, PickCancel };
typedef NSInteger (*PickCallback)(int,int,int,Box *);
static PickCallback pickAt;
static NSMutableArray<NSPanel *> *shields;
static NSPanel *highlight;
static void beginPicking(void);
static void standby(BOOL empty);

static NSInteger pick(int phase, NSPoint p) {
    Box b = {0};
    NSInteger result = pickAt(phase,floor(p.x),floor(top()-p.y),&b);
    if (phase == PickHover || phase == PickPress) {
        if (b.w) {
            NSRect frame = cocoa(b);
            if (!NSEqualRects(highlight.frame,frame)) [highlight setFrame:frame display:YES];
            if (!highlight.visible) [highlight orderFrontRegardless];
        } else [highlight orderOut:nil];
    }
    return result;
}

static void endPicking(BOOL cancel) {
    if (!shields) return;
    if (cancel) pick(PickCancel,NSZeroPoint);
    for (NSPanel *shield in shields) [shield orderOut:nil];
    shields = nil;
    [highlight orderOut:nil];
    if (cancel) standby(NO);
}

@interface SelectionPanel : NSPanel
@end
@implementation SelectionPanel
- (BOOL)canBecomeKeyWindow { return NO; }
- (BOOL)canBecomeMainWindow { return NO; }
@end

@interface SelectionView : NSView
@end
@implementation SelectionView
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)mouseDown:(NSEvent *)event {
    if (shields) pick(PickPress,[event.window convertPointToScreen:event.locationInWindow]);
}
- (void)mouseUp:(NSEvent *)event {
    if (!shields) return;
    NSInteger key = pick(PickRelease,[event.window convertPointToScreen:event.locationInWindow]);
    endPicking(NO);
    if (key) choosePane(key);
    else standby(NO);
}
- (void)rightMouseDown:(NSEvent *)event { endPicking(YES); }
@end

static void beginPicking(void) {
    if (!pickAt || shields || sharing.source || !sharing.output.keyWindow) return;
    if (!AXIsProcessTrusted()) {
        sharing.message.stringValue = @"Allow Accessibility access for DockWM";
        return;
    }
    if (!pick(PickBegin,NSZeroPoint)) {
        standby(YES);
        return;
    }
    sharing.message.stringValue = @"Click a highlighted pane to present it";
    [strip orderOut:nil];
    [overlay orderOut:nil];
    shields = [NSMutableArray new];
    for (NSScreen *screen in NSScreen.screens) {
        NSPanel *shield = [[SelectionPanel alloc] initWithContentRect:screen.visibleFrame
            styleMask:NSWindowStyleMaskBorderless|NSWindowStyleMaskNonactivatingPanel
            backing:NSBackingStoreBuffered defer:NO];
        shield.opaque = NO;
        shield.hidesOnDeactivate = NO;
        shield.hasShadow = NO;
        shield.level = NSModalPanelWindowLevel;
        shield.backgroundColor = [NSColor colorWithWhite:0 alpha:0.02];
        shield.contentView = [[SelectionView alloc] initWithFrame:shield.contentView.bounds];
        [shields addObject:shield];
        [shield orderFrontRegardless];
    }
    if (!highlight) {
        highlight = panel();
        highlight.ignoresMouseEvents = YES;
        highlight.hasShadow = NO;
        highlight.level = NSModalPanelWindowLevel + 1;
        highlight.backgroundColor = [NSColor colorWithRed:1 green:0.64 blue:0 alpha:0.34];
    }
    pick(PickHover,NSEvent.mouseLocation);
}
