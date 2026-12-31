#pragma once
#import <Cocoa/Cocoa.h>

typedef struct { int x,y,w,h; } Box;
typedef void (*Tick)(int,int,int,int,Box);
// Width is zero for a click. A drag reports the released tab geometry in points.
typedef void (*TabAction)(NSInteger,double left,double width);
typedef void (*MouseUp)(int,int,int);

enum { PickBegin, PickHover, PickPress, PickRelease, PickCancel };
typedef NSInteger (*PickCallback)(int,int,int,Box *);

enum { StopPresenting = 0, CancelSelection = 1, CloseOutput = 2 };
typedef int (*EndPresentation)(int reason);
