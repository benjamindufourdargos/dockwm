#import <Cocoa/Cocoa.h>
#import <ApplicationServices/ApplicationServices.h>

#include "Bridge.h"
static NSMutableDictionary<NSNumber *,id> *windows;
static NSMutableDictionary<NSNumber *,NSString *> *labels;
static NSInteger serial;
static BOOL traceDrops;
static NSPanel *overlay, *strip;
static TabAction onTab;

// AX has its origin at the top left of the primary screen. AppKit uses bottom left.
static CGFloat top(void) { return NSMaxY(NSScreen.screens.firstObject.frame); }
static NSRect cocoa(Box b) { return NSMakeRect(b.x, top()-b.y-b.h, b.w, b.h); }

static AXUIElementRef element(NSInteger key) {
    return (__bridge AXUIElementRef)windows[@(key)];
}
static id attribute(AXUIElementRef e, CFStringRef name) {
    CFTypeRef value = NULL;
    if (!e || AXUIElementCopyAttributeValue(e,name,&value) != kAXErrorSuccess) return nil;
    return CFBridgingRelease(value);
}

static NSInteger remember(id win) {
    AXUIElementRef e = (__bridge AXUIElementRef)win;
    pid_t pid;
    Boolean movable = false, sizable = false;
    if (!e || AXUIElementGetPid(e,&pid) || pid == NSProcessInfo.processInfo.processIdentifier ||
        ![attribute(e,kAXSubroleAttribute) isEqual:@"AXStandardWindow"] ||
        [attribute(e,CFSTR("AXFullScreen")) boolValue] ||
        [attribute(e,kAXMinimizedAttribute) boolValue]) return 0;
    AXUIElementIsAttributeSettable(e,kAXPositionAttribute,&movable);
    AXUIElementIsAttributeSettable(e,kAXSizeAttribute,&sizable);
    if (!movable || !sizable) return 0;
    for (NSNumber *key in windows)
        if (CFEqual(e,element(key.integerValue))) return key.integerValue;
    windows[@(++serial)] = win;
    return serial;
}

NSInteger hit(int x, int y) {
    AXUIElementRef system = AXUIElementCreateSystemWide(), found = NULL;
    AXUIElementCopyElementAtPosition(system,x,y,&found);
    CFRelease(system);
    if (!found) return 0;
    id child = CFBridgingRelease(found);
    return remember([attribute((__bridge AXUIElementRef)child,kAXRoleAttribute) isEqual:@"AXWindow"]
        ? child : attribute((__bridge AXUIElementRef)child,kAXWindowAttribute));
}

int releaseWindow(NSInteger key) {
    if (labels[@(key)] && element(key)) {
        CFTypeRef role = NULL;
        AXError status = AXUIElementCopyAttributeValue(element(key),kAXRoleAttribute,&role);
        if (role) CFRelease(role);
        if (status != kAXErrorInvalidUIElement) return 0;
        [labels removeObjectForKey:@(key)];
    }
    [windows removeObjectForKey:@(key)];
    return 1;
}

// Distinguish destroyed windows from temporary AX timeouts.
int readFrame(NSInteger key, Box *box) {
    AXUIElementRef e = element(key);
    if (!e) return -1;
    CFTypeRef position = NULL;
    AXError err = AXUIElementCopyAttributeValue(e,kAXPositionAttribute,&position);
    if (err != kAXErrorSuccess) return err == kAXErrorInvalidUIElement ? -1 : 0;
    CGPoint p;
    CGSize s;
    BOOL ok = AXValueGetValue((AXValueRef)position,kAXValueTypeCGPoint,&p);
    CFRelease(position);
    id size = attribute(e,kAXSizeAttribute);
    if (!ok || !size || !AXValueGetValue((__bridge AXValueRef)size,kAXValueTypeCGSize,&s)) return 0;
    *box = (Box){round(p.x),round(p.y),round(s.width),round(s.height)};
    return 1;
}

void scanScreens(void (*found)(uint32_t,Box,uint32_t)) {
    for (NSScreen *screen in NSScreen.screens) {
        NSRect r = screen.visibleFrame;
        NSNumber *number = screen.deviceDescription[@"NSScreenNumber"];
        if (number && !NSIsEmptyRect(r))
            found(number.unsignedIntValue,(Box){NSMinX(r),top()-NSMaxY(r),NSWidth(r),NSHeight(r)},
                  round(96*screen.backingScaleFactor));
    }
}

void scanWindows(void (*found)(NSInteger,Box)) {
    NSWorkspace *workspace = NSWorkspace.sharedWorkspace;
    NSMutableArray *apps = [workspace.runningApplications mutableCopy];
    if (workspace.frontmostApplication) {
        [apps removeObject:workspace.frontmostApplication];
        [apps insertObject:workspace.frontmostApplication atIndex:0];
    }
    for (NSRunningApplication *app in apps) {
        if (app.hidden || app.activationPolicy != NSApplicationActivationPolicyRegular ||
            app.processIdentifier == NSProcessInfo.processInfo.processIdentifier) continue;
        AXUIElementRef process = AXUIElementCreateApplication(app.processIdentifier);
        AXUIElementSetMessagingTimeout(process,0.25);
        NSArray *items = attribute(process,kAXWindowsAttribute);
        CFRelease(process);
        for (id win in items) {
            NSInteger key = remember(win);
            Box frame;
            if (!key) continue;
            if (readFrame(key,&frame)==1) found(key,frame);
            else if (!labels[@(key)]) found(key,(Box){0});
        }
    }
}

int writeFrame(NSInteger key, Box b) {
    AXUIElementRef e = element(key);
    if (!e || b.w <= 0 || b.h <= 0) return 0;
    CGPoint p = CGPointMake(b.x,b.y);
    CGSize s = CGSizeMake(b.w,b.h);
    AXValueRef pos = AXValueCreate(kAXValueTypeCGPoint,&p);
    AXValueRef size = AXValueCreate(kAXValueTypeCGSize,&s);
    AXError first = AXUIElementSetAttributeValue(e,kAXSizeAttribute,size);
    AXError move = AXUIElementSetAttributeValue(e,kAXPositionAttribute,pos);
    AXError resize = AXUIElementSetAttributeValue(e,kAXSizeAttribute,size);
    if (traceDrops && (first || move || resize))
        fprintf(stderr,"AX window=%ld size=%d position=%d finalSize=%d\n",(long)key,first,move,resize);
    CFRelease(pos);
    CFRelease(size);
    // An AX timeout can still be followed by a successful placement.
    // The managed caller verifies the actual frame, including enforced sizes.
    return 1;
}

static NSRunningApplication *owner(NSInteger key) {
    pid_t pid;
    AXUIElementRef e = element(key);
    if (!e || AXUIElementGetPid(e,&pid)) return nil;
    return [NSRunningApplication runningApplicationWithProcessIdentifier:pid];
}
int isMinimized(NSInteger key) {
    return [attribute(element(key),kAXMinimizedAttribute) boolValue];
}
void restoreWindow(NSInteger key) {
    AXUIElementRef e = element(key);
    if (e) AXUIElementSetAttributeValue(e,kAXMinimizedAttribute,kCFBooleanFalse);
}
void raiseWindow(NSInteger key) {
    AXUIElementRef e = element(key);
    if (!e) return;
    [owner(key) activateWithOptions:0];
    AXUIElementPerformAction(e,kAXRaiseAction);
}

static NSPanel *panel(void) {
    NSPanel *p = [[NSPanel alloc] initWithContentRect:NSZeroRect
        styleMask:NSWindowStyleMaskBorderless|NSWindowStyleMaskNonactivatingPanel
        backing:NSBackingStoreBuffered defer:NO];
    p.hidesOnDeactivate = NO;
    p.opaque = NO;
    p.level = NSFloatingWindowLevel;
    p.backgroundColor = NSColor.clearColor;
    return p;
}
void preview(Box b) {
    if (!b.w) { [overlay orderOut:nil]; return; }
    [overlay setFrame:cocoa(b) display:YES];
    [overlay orderFrontRegardless];
}

static NSString *tabTitle(NSInteger key) {
    return labels[@(key)] ?: owner(key).localizedName ?: @"App";
}

static void (*onStack)(NSInteger,int,int,int);
void configureStack(void (*callback)(NSInteger,int,int,int)) { onStack = callback; }
static BOOL movingStack;
static NSInteger stackKey;
static void trackStack(int phase) {
    if (!movingStack) return;
    NSPoint p = NSEvent.mouseLocation;
    if (!(NSEvent.modifierFlags & NSEventModifierFlagShift)) phase = 3;
    if (phase >= 2) movingStack = NO;
    onStack(stackKey,floor(p.x),floor(top()-p.y),phase);
    if (!movingStack) stackKey = 0;
}

@interface StackGrip : NSButton
@end
@implementation StackGrip
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)mouseDown:(NSEvent *)event {
    stackKey = (event.modifierFlags & NSEventModifierFlagShift) ? self.tag : 0;
}
- (void)mouseDragged:(NSEvent *)event {
    if (!stackKey) return;
    if (!movingStack) {
        movingStack = YES;
        trackStack(0);
    } else trackStack(1);
}
- (void)mouseUp:(NSEvent *)event { trackStack(2); stackKey = 0; }
@end

@interface DockTab : NSButton
@property CGFloat offset;
@property NSPoint start;
@property NSRect original;
@property BOOL dragged;
@property BOOL editing;
@end
@implementation DockTab
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)mouseDown:(NSEvent *)event {
    self.editing = event.clickCount == 2;
    if (self.editing) {
        NSInteger key = self.tag;
        NSAlert *alert = [NSAlert new];
        alert.messageText = @"Rename tab";
        alert.informativeText = @"Clear the label to restore the app name.";
        NSTextField *field = [[NSTextField alloc] initWithFrame:NSMakeRect(0,0,320,24)];
        field.stringValue = labels[@(key)] ?: self.toolTip ?: self.title;
        alert.accessoryView = field;
        alert.window.initialFirstResponder = field;
        [alert addButtonWithTitle:@"Save"];
        [alert addButtonWithTitle:@"Cancel"];
        [NSApp activateIgnoringOtherApps:YES];
        if ([alert runModal] == NSAlertFirstButtonReturn) {
            NSString *name = [field.stringValue stringByTrimmingCharactersInSet:
                NSCharacterSet.whitespaceAndNewlineCharacterSet];
            labels[@(key)] = name.length ? name : nil;
            self.title = tabTitle(key);
        }
        return;
    }
    self.start = event.locationInWindow;
    self.original = self.frame;
    self.dragged = NO;
}
- (void)mouseDragged:(NSEvent *)event {
    if (self.editing) return;
    CGFloat dx = event.locationInWindow.x - self.start.x;
    if (fabs(dx)<3 && !self.dragged) return;
    self.dragged = YES;
    if (self.superview.subviews.lastObject != self)
        [self.superview addSubview:self positioned:NSWindowAbove relativeTo:nil];
    self.frame = NSOffsetRect(self.original,dx,0);
}
- (void)mouseUp:(NSEvent *)event {
    if (self.editing) return;
    self.frame = self.original;
    NSPoint p = event.locationInWindow;
    if (p.x >= self.offset && NSPointInRect(p,strip.contentView.bounds))
        onTab(self.tag,self.original.origin.x-self.offset+p.x-self.start.x,
              self.dragged ? self.original.size.width : 0);
}
@end

void tabs(Box b, const NSInteger *keys, int count, NSInteger active) {
    [strip orderOut:nil];
    strip.contentView.subviews = @[];
    if (count < 2) return;
    b.h = 30;
    int offset = (NSEvent.modifierFlags & NSEventModifierFlagShift) && b.w > 54 ? 26 : 0;
    b.w = MIN(b.w,150*count+offset);
    [strip setFrame:cocoa(b) display:NO];
    if (offset) {
        StackGrip *grip = [[StackGrip alloc] initWithFrame:NSMakeRect(0,0,offset,b.h)];
        grip.title = @"⠿";
        grip.toolTip = @"Shift-drag to move all tabs";
        grip.tag = active;
        [strip.contentView addSubview:grip];
    }
    CGFloat width = (CGFloat)(b.w-offset)/count;
    for (int i=0; i<count; i++) {
        NSInteger key = keys[i];
        DockTab *button = [[DockTab alloc] initWithFrame:NSMakeRect(offset+width*i,0,width,b.h)];
        button.offset = offset;
        button.tag = key;
        button.title = tabTitle(key);
        button.toolTip = attribute(element(key),kAXTitleAttribute);
        button.bezelStyle = NSBezelStyleRegularSquare;
        button.bezelColor = key == active ? NSColor.controlAccentColor : nil;
        [strip.contentView addSubview:button];
    }
    [strip orderFrontRegardless];
}

#include "Updates.inc"
#include "Presentation.inc"

void runDock(Tick tick, TabAction action, MouseUp mouseUp, int diagnostics) {
    traceDrops = diagnostics;
    @autoreleasepool {
        [NSApplication sharedApplication];
        [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
        windows = [NSMutableDictionary new];
        labels = [NSMutableDictionary new];
        onTab = action;
        overlay = panel();
        overlay.ignoresMouseEvents = YES;
        overlay.backgroundColor = [NSColor.systemBlueColor colorWithAlphaComponent:0.28];
        strip = panel();
        NSStatusItem *item = [NSStatusBar.systemStatusBar statusItemWithLength:NSVariableStatusItemLength];
        item.button.title = @"DockWM";
        item.menu = [[NSMenu alloc] initWithTitle:@"DockWM"];
        installSharing(item.menu);
        installSettings(item.menu);
        [item.menu addItemWithTitle:@"Quit DockWM" action:@selector(terminate:) keyEquivalent:@"q"];
        AXIsProcessTrustedWithOptions((__bridge CFDictionaryRef)@{
            (__bridge NSString *)kAXTrustedCheckOptionPrompt:@YES });
        [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskKeyDown|NSEventMaskFlagsChanged
            handler:^NSEvent *(NSEvent *event) {
                if (movingStack && event.type == NSEventTypeKeyDown && event.keyCode == 53) {
                    trackStack(3);
                    return nil;
                }
                if (movingStack && !(event.modifierFlags & NSEventModifierFlagShift)) trackStack(3);
                return event;
            }];
        // Global monitors receive events delivered to other applications on the main thread.
        __block double downSince = 0;
        __block BOOL wasDown = NO;
        id monitor = [NSEvent addGlobalMonitorForEventsMatchingMask:NSEventMaskLeftMouseUp
            handler:^(NSEvent *event) {
                if (event.timestamp < downSince || !event.CGEvent) return;
                CGPoint point = CGEventGetLocation(event.CGEvent);
                mouseUp((event.modifierFlags & NSEventModifierFlagShift)!=0,
                        floor(point.x),floor(point.y));
            }];
        [NSTimer scheduledTimerWithTimeInterval:1.0/60 repeats:YES block:^(NSTimer *timer) {
            if (!AXIsProcessTrusted()) {
                endPicking(YES);
                if (sharing.source) finishPresentation(StopPresenting);
                item.button.title = @"DockWM ⚠";
                return;
            }
            if (item.button.title.length != 6) item.button.title = @"DockWM";
            NSPoint p = NSEvent.mouseLocation;
            if (shields) {
                if (!NSApp.active || !sharing.output.keyWindow) endPicking(YES);
                else pick(PickHover,p);
                return;
            }
            Box work = {0};
            for (NSScreen *screen in NSScreen.screens) {
                if (!NSPointInRect(p,screen.frame)) continue;
                NSRect r = screen.visibleFrame;
                work = (Box){NSMinX(r),top()-NSMaxY(r),NSWidth(r),NSHeight(r)};
                break;
            }
            BOOL down = (NSEvent.pressedMouseButtons & 1)!=0;
            if (down && !wasDown) downSince = [NSProcessInfo processInfo].systemUptime;
            wasDown = down;
            tick(down,
                 (NSEvent.modifierFlags & NSEventModifierFlagShift)!=0,
                 floor(p.x),floor(top()-p.y),work);
        }];
        [NSApp run];
        if (monitor) [NSEvent removeMonitor:monitor];
    }
}
