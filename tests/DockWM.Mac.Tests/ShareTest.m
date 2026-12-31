#include <string.h>
#include "../../src/DockWM.Mac/DockMac.m"

static NSArray<NSWindow *> *testSources;

@interface SamplePresenter : Presenter
@end

@implementation SamplePresenter
- (SCWindow *)sourceIn:(NSArray<SCWindow *> *)candidates {
    NSWindow *source = testSources[self.source-1];
    for (SCWindow *w in candidates)
        if (w.windowID == source.windowNumber && w.owningApplication.processID ==
            NSProcessInfo.processInfo.processIdentifier) return w;
    return nil;
}
@end

// Interactive double capture. Only windows created in this process are eligible.
static NSWindow *cover;
static NSInteger standbyNumber;

static NSWindow *sampleWindow(NSString *title, NSColor *color, NSRect r) {
    NSWindow *w = [[NSWindow alloc] initWithContentRect:r styleMask:NSWindowStyleMaskBorderless
        backing:NSBackingStoreBuffered defer:NO];
    w.title = title;
    w.backgroundColor = color;
    [w orderFrontRegardless];
    return w;
}

static void testFailure(const char *reason) {
    fprintf(stderr,"DockWM capture test: %s\n",reason);
    exit(1);
}

static void testStep(int step) {
    if (step == 4) {
        present(0,(Box){0});
        if (!sharing.output.visible || sharing.output.windowNumber != standbyNumber ||
            sharing.stream || sharing.source || sharing.message.hidden) testFailure("Standby not restored");
        puts("Double capture, occlusion, source change, resize and stop OK");
        exit(0);
    }
    NSInteger key = step == 0 ? 1 : 2;
    int width = step == 2 ? 320 : 480;
    Box area = {100,100,width,260};
    [testSources[key-1] setFrame:cocoa(area) display:YES];
    present(key,area);
    if (sharing.output.windowNumber != standbyNumber) testFailure("Output window replaced");
    [sharing.output miniaturize:nil];
    [cover orderFrontRegardless];
    if (sharing.output.miniaturized || !NSContainsRect(cover.frame,sharing.output.frame))
        testFailure("Output not fully covered or minimized");
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,2*NSEC_PER_SEC),dispatch_get_main_queue(), ^{
        [SCShareableContent getShareableContentExcludingDesktopWindows:YES onScreenWindowsOnly:NO
            completionHandler:^(SCShareableContent *content, NSError *error) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    SCWindow *output = nil;
                    for (SCWindow *w in content.windows)
                        if (w.windowID == sharing.output.windowNumber &&
                            w.owningApplication.processID == NSProcessInfo.processInfo.processIdentifier)
                            output = w;
                    if (!output) testFailure("Output unavailable. Check Screen Recording permission.");
                    if (round(output.frame.size.width)!=width || round(output.frame.size.height)!=area.h)
                        testFailure("Unexpected output dimensions");
                    SCContentFilter *filter = [[SCContentFilter alloc] initWithDesktopIndependentWindow:output];
                    SCStreamConfiguration *config = [SCStreamConfiguration new];
                    config.width = round(width*filter.pointPixelScale);
                    config.height = round(area.h*filter.pointPixelScale);
                    config.ignoreShadowsSingleWindow = YES;
                    config.showsCursor = NO;
                    [SCScreenshotManager captureImageWithFilter:filter configuration:config
                        completionHandler:^(CGImageRef image, NSError *failure) {
                            if (!image || CGImageGetWidth(image)!=config.width ||
                                CGImageGetHeight(image)!=config.height) testFailure("Invalid captured image");
                            NSBitmapImageRep *bitmap = [[NSBitmapImageRep alloc] initWithCGImage:image];
                            NSColor *pixel = [[bitmap colorAtX:bitmap.pixelsWide/2 y:bitmap.pixelsHigh/3]
                                colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
                            if (!pixel || pixel.greenComponent>0.2 ||
                                fabs(pixel.redComponent-(step==0 ? 1 : 0))>0.2 ||
                                fabs(pixel.blueComponent-(step!=0 ? 1 : 0))>0.2)
                                testFailure("Unexpected captured color");
                            dispatch_async(dispatch_get_main_queue(), ^{ testStep(step+1); });
                        }];
                });
            }];
    });
}

static int lastReason = -1;
static NSInteger onPick(int phase, int x, int y, Box *box) {
    if (phase != PickCancel) testFailure("Unexpected pane selection after close");
    return 0;
}

static int onEnd(int reason) {
    lastReason = reason;
    return reason != StopPresenting;
}

// No screen recording or Accessibility access. Stop before the deferred
// ScreenCaptureKit lookup and exercise AppKit's actual close delegate.
static void checkLifecycle(void) {
    configureSharing(NULL,onPick,onEnd);
    OutputWindow *first = sharing.output;
    present(1,(Box){100,100,480,260});
    [sharing stop:nil];
    if (lastReason != StopPresenting || sharing.output != first || sharing.source)
        testFailure("Menu stop replaced the output");
    present(1,(Box){100,100,480,260});
    if (presentationEscape(nil) || !sharing.source) testFailure("Unfocused Escape stopped capture");
    if (!presentationEscape(first)) testFailure("Focused Escape was ignored");
    requestPicking(first);
    dispatch_async(dispatch_get_main_queue(), ^{
        OutputWindow *second = sharing.output;
        if (lastReason != CloseOutput || second == first || first.visible || !second.visible ||
            second.keyWindow || sharing.source || sharing.stream || shields)
            testFailure("Close did not replace the target in standby");
        shields = [NSMutableArray new];
        if (!presentationEscape(second)) testFailure("Escape did not cancel selection");
        dispatch_async(dispatch_get_main_queue(), ^{
            if (lastReason != CancelSelection || second.visible || sharing.output == second ||
                !sharing.output.visible || sharing.output.keyWindow || shields)
                testFailure("Cancelled selection did not release its target");
            exit(0);
        });
    });
}

int main(int argc, const char *argv[]) {
    @autoreleasepool {
        [NSApplication sharedApplication];
        [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
        sharing = [SamplePresenter new];
        if (argc == 2 && !strcmp(argv[1],"--lifecycle")) {
            standby(NO);
            dispatch_async(dispatch_get_main_queue(), ^{ checkLifecycle(); });
            [NSApp run];
            return 1;
        }
        NSRect r = cocoa((Box){100,100,480,260});
        testSources = @[sampleWindow(@"Red",NSColor.redColor,r),sampleWindow(@"Blue",NSColor.blueColor,r)];
        cover = sampleWindow(@"Cover",NSColor.greenColor,NSInsetRect(r,-60,-60));
        standby(NO);
        standbyNumber = sharing.output.windowNumber;
        if (sharing.stream || sharing.source || !sharing.output.visible) testFailure("Invalid standby");
        dispatch_async(dispatch_get_main_queue(), ^{ testStep(0); });
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW,45*NSEC_PER_SEC),dispatch_get_main_queue(), ^{
            testFailure("Timeout");
        });
        [NSApp run];
        return 1;
    }
}
