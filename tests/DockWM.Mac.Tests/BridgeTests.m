#include "../../src/DockWM.Mac/Bridge.h"

void checkBridge(Tick tick, TabAction action, MouseUp mouseUp) {
    mouseUp(1,-42,80);
    tick(1,1,-42,80,(Box){-1200,25,1200,800});
    action(3,110.5,120.25);
}

int checkPicker(PickCallback callback) {
    Box b = {0};
    NSInteger id = callback(PickRelease,-42,80,&b);
    return id == 17 && b.x == -1200 && b.y == 25 && b.w == 1200 && b.h == 800;
}
