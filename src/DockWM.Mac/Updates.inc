#import <ServiceManagement/ServiceManagement.h>

static NSMenuItem *updateItem;
static int updateRequest;
@interface AppSettings : NSObject
@end

@implementation AppSettings
- (void)update:(NSMenuItem *)item {
    if (item.tag == 1) {
        NSAlert *prompt = [NSAlert new];
        prompt.messageText = @"Install the downloaded update and restart DockWM?";
        prompt.informativeText = @"Current layouts and any presentation will close. This preview uses a local signature without Apple notarization.";
        [prompt addButtonWithTitle:@"Install and restart"];
        [prompt addButtonWithTitle:@"Cancel"];
        if ([prompt runModal] != NSAlertFirstButtonReturn) return;
        updateRequest = 2;
    } else updateRequest = 1;
}
- (void)login:(NSMenuItem *)item {
    SMAppService *service = SMAppService.mainAppService;
    NSError *error = nil;
    if (service.status == SMAppServiceStatusEnabled) [service unregisterAndReturnError:&error];
    else [service registerAndReturnError:&error];
    if (error) [[NSAlert alertWithError:error] runModal];
    if (service.status == SMAppServiceStatusRequiresApproval)
        [SMAppService openSystemSettingsLoginItems];
    item.state = service.status == SMAppServiceStatusEnabled ? NSControlStateValueOn : NSControlStateValueOff;
}
@end

static AppSettings *settings;
static void installSettings(NSMenu *menu) {
    settings = [AppSettings new];
    NSMenuItem *login = [menu addItemWithTitle:@"Open at login" action:@selector(login:) keyEquivalent:@""];
    login.target = settings;
    login.state = SMAppService.mainAppService.status == SMAppServiceStatusEnabled ?
        NSControlStateValueOn : NSControlStateValueOff;
    updateItem = [menu addItemWithTitle:@"Check for updates" action:@selector(update:) keyEquivalent:@""];
    updateItem.target = settings;
    [menu addItem:[NSMenuItem separatorItem]];
}

int updateCommand(void) {
    int command = updateRequest;
    updateRequest = 0;
    return command;
}
void updateStatus(const char *text, int available) {
    updateItem.title = [NSString stringWithUTF8String:text];
    updateItem.enabled = available >= 0;
    updateItem.tag = available;
}
int replaceBundle(const char *path) {
    NSURL *app = NSBundle.mainBundle.bundleURL;
    NSURL *incoming = [NSURL fileURLWithPath:[NSString stringWithUTF8String:path]];
    NSBundle *candidate = [NSBundle bundleWithURL:incoming];
    if (![app.pathExtension isEqual:@"app"] ||
        ![candidate.bundleIdentifier isEqual:@"com.dargos.dockwm"] ||
        ![candidate.bundleIdentifier isEqual:NSBundle.mainBundle.bundleIdentifier]) return 0;
    NSError *error = nil;
    NSFileManager *fm = NSFileManager.defaultManager;
    NSString *backup = [NSString stringWithFormat:@"DockWM-backup-%@.app",NSUUID.UUID.UUIDString];
    if (![fm replaceItemAtURL:app withItemAtURL:incoming backupItemName:backup
            options:NSFileManagerItemReplacementWithoutDeletingBackupItem resultingItemURL:NULL error:&error]) {
        if (error) [[NSAlert alertWithError:error] runModal];
        return 0;
    }
    updateItem.enabled = NO;
    NSWorkspaceOpenConfiguration *config = [NSWorkspaceOpenConfiguration configuration];
    config.createsNewApplicationInstance = YES;
    NSURL *old = [app.URLByDeletingLastPathComponent URLByAppendingPathComponent:backup];
    [NSWorkspace.sharedWorkspace openApplicationAtURL:app configuration:config
        completionHandler:^(NSRunningApplication *launched,NSError *failure) {
            dispatch_async(dispatch_get_main_queue(), ^{
                if (launched) {
                    [fm removeItemAtURL:old error:NULL];
                    [NSApp terminate:nil];
                } else {
                    [fm replaceItemAtURL:app withItemAtURL:old backupItemName:nil
                        options:0 resultingItemURL:NULL error:NULL];
                    if (failure) [[NSAlert alertWithError:failure] runModal];
                    updateStatus("Update failed · Check again",0);
                }
            });
        }];
    return 1;
}
