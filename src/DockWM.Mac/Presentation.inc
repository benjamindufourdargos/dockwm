// Included by DockMac.m to share the AX window registry and coordinate conversion.
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <AVFoundation/AVFoundation.h>

static void (*choosePane)(NSInteger);
static EndPresentation endPresentation;
static void finishPresentation(int reason);


@interface OutputWindow : NSWindow
@end
@implementation OutputWindow
- (void)miniaturize:(id)sender { [self orderBack:sender]; }
@end

@interface Presenter : NSObject <SCStreamOutput, SCStreamDelegate, NSWindowDelegate>
@property(nonatomic,strong) OutputWindow *output;
@property(nonatomic,strong) AVSampleBufferDisplayLayer *video;
@property(nonatomic,strong) SCStream *stream;
@property(nonatomic,strong) NSTextField *message;
@property(nonatomic,strong) NSMenuItem *selectItem;
@property(nonatomic,strong) NSMenuItem *stopItem;
@property(nonatomic) NSInteger source;
@property(nonatomic) NSUInteger generation;
@property(nonatomic) BOOL replacing;
@property(nonatomic) Box area;
@end
static Presenter *sharing;

#include "Picker.inc"

void configureSharing(void (*callback)(NSInteger), PickCallback pick, EndPresentation end) {
    choosePane = callback;
    pickAt = pick;
    endPresentation = end;
}

static void requestPicking(NSWindow *window) {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (window == sharing.output) beginPicking();
    });
}

static BOOL sameFrame(CGRect r, Box b) {
    return fabs(r.origin.x-b.x)<=1 && fabs(r.origin.y-b.y)<=1 &&
        fabs(r.size.width-b.w)<=1 && fabs(r.size.height-b.h)<=1;
}

// Do not guess by z-order. Identical frames are common within a stack.
static SCWindow *matchWindow(NSArray<SCWindow *> *candidates, NSInteger key, Box area) {
    AXUIElementRef e = element(key);
    pid_t pid;
    Box actual;
    if (!e || AXUIElementGetPid(e,&pid) || readFrame(key,&actual)!=1 ||
        !sameFrame(CGRectMake(actual.x,actual.y,actual.w,actual.h),area)) return nil;
    NSString *title = attribute(e,kAXTitleAttribute);
    if (!title.length) return nil;
    SCWindow *match = nil;
    for (SCWindow *w in candidates) {
        if (w.owningApplication.processID != pid || w.windowLayer != 0 ||
            ![w.title isEqual:title] || !sameFrame(w.frame,actual)) continue;
        if (match) return nil;
        match = w;
    }
    return match;
}

@implementation Presenter
- (SCWindow *)sourceIn:(NSArray<SCWindow *> *)windows {
    return matchWindow(windows,self.source,self.area);
}
- (void)clear {
    self.generation++;
    SCStream *old = self.stream;
    self.stream = nil;
    [old stopCaptureWithCompletionHandler:^(NSError *error) {}];
    [self.video flushAndRemoveImage];
    [self.video removeFromSuperlayer];
    self.video = nil;
}
- (void)fail:(NSString *)message {
    [self clear];
    self.output.title = [@"DockWM – " stringByAppendingString:message];
}
- (void)stream:(SCStream *)stream didStopWithError:(NSError *)error {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (stream == self.stream) [self fail:@"Capture stopped"];
    });
}
- (void)stream:(SCStream *)stream didOutputSampleBuffer:(CMSampleBufferRef)sample
        ofType:(SCStreamOutputType)type {
    if (stream != self.stream || type != SCStreamOutputTypeScreen ||
        !CMSampleBufferIsValid(sample) || !CMSampleBufferGetImageBuffer(sample)) return;
    if (self.video.status == AVQueuedSampleBufferRenderingStatusFailed)
        [self.video flushAndRemoveImage];
    if (!self.video.readyForMoreMediaData) return;
    CFArrayRef attachments = CMSampleBufferGetSampleAttachmentsArray(sample,true);
    if (!attachments || !CFArrayGetCount(attachments)) return;
    CFMutableDictionaryRef info = (CFMutableDictionaryRef)CFArrayGetValueAtIndex(attachments,0);
    NSNumber *status = [(__bridge NSDictionary *)info objectForKey:SCStreamFrameInfoStatus];
    if (!status || status.integerValue != SCFrameStatusComplete) return;
    CFDictionarySetValue(info,kCMSampleAttachmentKey_DisplayImmediately,kCFBooleanTrue);
    [self.video enqueueSampleBuffer:sample];
}
- (void)start:(SCWindow *)window {
    SCContentFilter *filter = [[SCContentFilter alloc] initWithDesktopIndependentWindow:window];
    SCStreamConfiguration *config = [SCStreamConfiguration new];
    config.width = MAX(1,round(window.frame.size.width*filter.pointPixelScale));
    config.height = MAX(1,round(window.frame.size.height*filter.pointPixelScale));
    config.ignoreShadowsSingleWindow = YES;
    config.showsCursor = YES;
    config.capturesAudio = NO;
    config.minimumFrameInterval = CMTimeMake(1,30);
    self.video = [AVSampleBufferDisplayLayer layer];
    self.video.videoGravity = AVLayerVideoGravityResizeAspect;
    self.video.frame = self.output.contentView.bounds;
    [self.output.contentView.layer addSublayer:self.video];
    SCStream *stream = [[SCStream alloc] initWithFilter:filter configuration:config delegate:self];
    self.stream = stream;
    NSError *error = nil;
    if (![stream addStreamOutput:self type:SCStreamOutputTypeScreen
             sampleHandlerQueue:dispatch_get_main_queue() error:&error]) {
        [self fail:@"Video unavailable"];
        return;
    }
    [stream startCaptureWithCompletionHandler:^(NSError *failure) {
        dispatch_async(dispatch_get_main_queue(), ^{
            if (stream != self.stream) {
                [stream stopCaptureWithCompletionHandler:^(NSError *ignored) {}];
            } else if (failure) [self fail:@"Check Screen Recording access"];
        });
    }];
}
- (void)refresh {
    [self clear];
    if (!self.source) return;
    NSUInteger request = self.generation;
    // Coalesce live resizes and discard late results from previous tabs.
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,150*NSEC_PER_MSEC),dispatch_get_main_queue(), ^{
        if (request != self.generation) return;
        [SCShareableContent getShareableContentExcludingDesktopWindows:YES onScreenWindowsOnly:NO
            completionHandler:^(SCShareableContent *content, NSError *error) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    if (request != self.generation) return;
                    if (error || !content) { [self fail:@"Check Screen Recording access"]; return; }
                    SCWindow *window = [self sourceIn:content.windows];
                    if (!window) { [self fail:@"Cannot identify source"]; return; }
                    [self start:window];
                });
            }];
    });
}
- (void)selectPane:(id)sender {
    if (self.replacing) return;
    [NSApp activate];
    [self.output makeKeyAndOrderFront:nil];
    beginPicking();
}
- (void)windowDidBecomeKey:(NSNotification *)note {
    if (self.source || !choosePane || self.replacing) return;
    requestPicking(note.object);
}
- (void)windowDidResignKey:(NSNotification *)note {
    if (note.object == self.output) endPicking(YES);
}
- (void)cancelSelection:(NSNotification *)note { endPicking(YES); }
- (void)stop:(id)sender { finishPresentation(StopPresenting); }
- (BOOL)windowShouldClose:(NSWindow *)sender {
    if (sender != self.output || !endPresentation) return YES;
    finishPresentation(CloseOutput);
    return NO;
}
@end

// Switching tabs and stopping from the menu preserve the capture target.
static void createOutput(Box b) {
    if (sharing.output) return;
    sharing.output = [[OutputWindow alloc] initWithContentRect:cocoa(b)
        styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable|NSWindowStyleMaskMiniaturizable|NSWindowStyleMaskFullSizeContentView
        backing:NSBackingStoreBuffered defer:NO];
    sharing.output.releasedWhenClosed = NO;
    sharing.output.titlebarAppearsTransparent = YES;
    sharing.output.animationBehavior = NSWindowAnimationBehaviorNone;
    sharing.output.backgroundColor = NSColor.blackColor;
    sharing.output.contentView.wantsLayer = YES;
    sharing.output.delegate = sharing;
    NSTextField *message = [NSTextField labelWithString:@""];
    message.textColor = NSColor.whiteColor;
    message.font = [NSFont systemFontOfSize:18 weight:NSFontWeightMedium];
    message.alignment = NSTextAlignmentCenter;
    message.autoresizingMask = NSViewWidthSizable | NSViewMinYMargin | NSViewMaxYMargin;
    message.frame = NSMakeRect(0,(b.h-32)/2,b.w,32);
    [sharing.output.contentView addSubview:message];
    sharing.message = message;
}

static void standby(BOOL empty) {
    createOutput((Box){0,0,480,270});
    sharing.output.title = @"DockWM – Presentation";
    sharing.message.hidden = NO;
    sharing.message.stringValue = empty ? @"No docked panes available" : @"Ready to present a pane";
    [sharing.output setContentSize:NSMakeSize(480,270)];
    if (empty) {
        [sharing.output center];
        [sharing.output orderFront:nil];
    } else {
        NSRect work = NSScreen.screens.firstObject.visibleFrame;
        [sharing.output setFrameOrigin:NSMakePoint(NSMidX(work)-240,NSMinY(work))];
        if (sharing.output.keyWindow && choosePane) [NSApp deactivate];
        [sharing.output orderBack:nil];
    }
}

static BOOL presentationEscape(NSWindow *focused) {
    if (shields) { endPicking(YES); return YES; }
    if (!sharing.source || focused != sharing.output || sharing.replacing) return NO;
    [focused performClose:nil];
    return YES;
}

static void installSharing(NSMenu *menu) {
    sharing = [Presenter new];
    menu.autoenablesItems = NO;
    sharing.selectItem = [menu addItemWithTitle:@"Select a pane…" action:@selector(selectPane:) keyEquivalent:@""];
    sharing.selectItem.target = sharing;
    sharing.stopItem = [menu addItemWithTitle:@"Stop presenting" action:@selector(stop:) keyEquivalent:@""];
    sharing.stopItem.target = sharing;
    sharing.stopItem.enabled = NO;
    [menu addItem:[NSMenuItem separatorItem]];
    for (NSString *name in @[NSApplicationDidResignActiveNotification,NSApplicationDidChangeScreenParametersNotification])
        [NSNotificationCenter.defaultCenter addObserver:sharing selector:@selector(cancelSelection:) name:name object:nil];
    [NSEvent addLocalMonitorForEventsMatchingMask:NSEventMaskKeyDown|NSEventMaskLeftMouseDown
        handler:^NSEvent *(NSEvent *event) {
            if (event.type == NSEventTypeKeyDown) {
                if (event.keyCode == 53 && presentationEscape(NSApp.keyWindow)) return nil;
            } else if (event.window == sharing.output && !sharing.source &&
                       event.locationInWindow.y < sharing.output.frame.size.height-30) {
                requestPicking(event.window);
            }
            return event;
        }];
    standby(NO);
}

void present(NSInteger key, Box b) {
    BOOL opening = !sharing.source;
    sharing.source = key;
    sharing.area = b;
    sharing.selectItem.title = key ? @"Show presentation" : @"Select a pane…";
    sharing.stopItem.enabled = key != 0;
    if (!key) {
        [sharing clear];
        if (!sharing.replacing) standby(NO);
        return;
    }
    createOutput(b);
    sharing.output.title = @"DockWM – Presentation";
    sharing.message.hidden = YES;
    [sharing.output setContentSize:NSMakeSize(b.w,b.h)];
    if (opening) {
        [sharing.output setFrameOrigin:cocoa(b).origin];
        [sharing.output orderBack:nil];
    }
    [sharing refresh];
}

static void finishPresentation(int reason) {
    if (sharing.replacing || !endPresentation) return;
    sharing.replacing = endPresentation(reason) != 0;
    endPicking(NO);
    present(0,(Box){0});
    if (!sharing.replacing) return;

    // Close outside windowShouldClose: and mouse callbacks. No old delegate
    // may start a selection on the replacement window.
    OutputWindow *old = sharing.output;
    old.delegate = nil;
    dispatch_async(dispatch_get_main_queue(), ^{
        [old close];
        sharing.output = nil;
        sharing.replacing = NO;
        standby(NO);
    });
}
