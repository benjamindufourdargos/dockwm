// Included by DockMac.m to share the AX window registry and coordinate conversion.
#import <ScreenCaptureKit/ScreenCaptureKit.h>
#import <AVFoundation/AVFoundation.h>

static void (*choosePane)(NSInteger);
void configureSharing(void (*callback)(NSInteger)) { choosePane = callback; }

@interface OutputWindow : NSWindow
@end
@implementation OutputWindow
- (void)miniaturize:(id)sender { [self orderBack:sender]; }
@end

@interface Presenter : NSObject <SCStreamOutput, SCStreamDelegate, NSWindowDelegate>
@property(nonatomic,strong) OutputWindow *output;
@property(nonatomic,strong) AVSampleBufferDisplayLayer *video;
@property(nonatomic,strong) SCStream *stream;
@property(nonatomic,strong) NSMenu *panes;
@property(nonatomic,strong) NSMenuItem *pauseItem, *stopItem;
@property(nonatomic) NSInteger source;
@property(nonatomic) NSUInteger generation;
@property(nonatomic) BOOL paused;
@property(nonatomic) Box area;
@end
static Presenter *sharing;
static NSArray<NSWindow *> *testSources;

static BOOL sameFrame(CGRect r, Box b) {
    return fabs(r.origin.x-b.x)<=1 && fabs(r.origin.y-b.y)<=1 &&
        fabs(r.size.width-b.w)<=1 && fabs(r.size.height-b.h)<=1;
}

// Do not guess by z-order. Identical frames are common within a stack.
static SCWindow *matchWindow(NSArray<SCWindow *> *candidates, NSInteger key, Box area) {
    if (testSources) {
        NSWindow *source = testSources[key-1];
        for (SCWindow *w in candidates)
            if (w.windowID == source.windowNumber && w.owningApplication.processID ==
                NSProcessInfo.processInfo.processIdentifier) return w;
        return nil;
    }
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
    self.pauseItem.title = self.paused ? @"Resume presentation" : @"Pause presentation";
    self.output.title = self.paused ? @"DockWM – Paused" : @"DockWM – Presentation";
    if (self.paused || !self.source) return;
    NSUInteger request = self.generation;
    // Coalesce live resizes and discard late results from previous tabs.
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,150*NSEC_PER_MSEC),dispatch_get_main_queue(), ^{
        if (request != self.generation) return;
        [SCShareableContent getShareableContentExcludingDesktopWindows:YES onScreenWindowsOnly:NO
            completionHandler:^(SCShareableContent *content, NSError *error) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    if (request != self.generation) return;
                    if (error || !content) { [self fail:@"Check Screen Recording access"]; return; }
                    SCWindow *window = matchWindow(content.windows,self.source,self.area);
                    if (!window) { [self fail:@"Cannot identify source"]; return; }
                    [self start:window];
                });
            }];
    });
}
- (void)selectPane:(NSMenuItem *)item { choosePane(item.tag); }
- (void)stop:(id)sender { choosePane(0); }
- (void)toggle:(id)sender {
    if (!self.source) return;
    self.paused = !self.paused;
    [self refresh];
}
- (void)windowWillClose:(NSNotification *)note {
    if (choosePane) choosePane(0);
    else exit(1);
}
@end

static void installSharing(NSMenu *menu) {
    sharing = [Presenter new];
    sharing.panes = [[NSMenu alloc] initWithTitle:@"Present a pane"];
    [menu addItemWithTitle:@"Present a pane" action:nil keyEquivalent:@""].submenu = sharing.panes;
    menu.autoenablesItems = NO;
    sharing.pauseItem = [menu addItemWithTitle:@"Pause presentation" action:@selector(toggle:) keyEquivalent:@""];
    sharing.stopItem = [menu addItemWithTitle:@"Stop presenting" action:@selector(stop:) keyEquivalent:@""];
    sharing.pauseItem.target = sharing.stopItem.target = sharing;
    sharing.pauseItem.enabled = sharing.stopItem.enabled = NO;
    [menu addItem:[NSMenuItem separatorItem]];
}

void listPanes(const NSInteger *ids, int count) {
    [sharing.panes removeAllItems];
    for (int i=0;i<count;i++) {
        NSInteger key = ids[i];
        NSString *label = [NSString stringWithFormat:@"%d · %@",i+1,tabTitle(key)];
        NSMenuItem *item = [sharing.panes addItemWithTitle:label action:@selector(selectPane:) keyEquivalent:@""];
        item.target = sharing;
        item.tag = key;
        item.toolTip = attribute(element(key),kAXTitleAttribute);
    }
}

void present(NSInteger key, Box b) {
    BOOL opening = !sharing.source;
    sharing.source = key;
    sharing.area = b;
    sharing.pauseItem.enabled = sharing.stopItem.enabled = key != 0;
    if (!key) {
        [sharing clear];
        [sharing.output orderOut:nil];
        sharing.paused = NO;
        return;
    }
    if (!sharing.output) {
        sharing.output = [[OutputWindow alloc] initWithContentRect:cocoa(b)
            styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable|NSWindowStyleMaskMiniaturizable|NSWindowStyleMaskFullSizeContentView
            backing:NSBackingStoreBuffered defer:NO];
        sharing.output.releasedWhenClosed = NO;
        sharing.output.titlebarAppearsTransparent = YES;
        sharing.output.backgroundColor = NSColor.blackColor;
        sharing.output.contentView.wantsLayer = YES;
        sharing.output.delegate = sharing;
    }
    [sharing.output setContentSize:NSMakeSize(b.w,b.h)];
    if (opening) {
        [sharing.output setFrameOrigin:cocoa(b).origin];
        [sharing.output makeKeyAndOrderFront:nil];
    }
    [sharing refresh];
}
