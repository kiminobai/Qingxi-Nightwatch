#import <AppKit/AppKit.h>
#import <ImageIO/ImageIO.h>
#import <math.h>

typedef int (*GameEvent)(int, int, int, int, int, void *);
static GameEvent dispatch;
static NSView *gameView;
static int cursorType;

static int modifiers(NSEvent *e) {
    NSEventModifierFlags flags = e.modifierFlags;
    return ((flags & NSEventModifierFlagShift) ? 0x10000 : 0)
        | ((flags & NSEventModifierFlagCommand) ? 0x20000 : 0)
        | ((flags & NSEventModifierFlagControl) ? 0x20000 : 0)
        | ((flags & NSEventModifierFlagOption) ? 0x40000 : 0);
}

static int gameKey(NSEvent *e) {
    // Hardware key codes keep shortcuts usable with an IME or Option held.
    static const int keys[128] = {
        [0]='A',[1]='S',[2]='D',[3]='F',[4]='H',[5]='G',[6]='Z',[7]='X',
        [8]='C',[9]='V',[11]='B',[12]='Q',[13]='W',[14]='E',[15]='R',
        [16]='Y',[17]='T',[18]='1',[19]='2',[20]='3',[21]='4',[22]='6',
        [23]='5',[25]='9',[26]='7',[28]='8',[29]='0',[31]='O',[32]='U',
        [34]='I',[35]='P',[36]=13,[37]='L',[38]='J',[40]='K',[45]='N',
        [46]='M',[49]=32,[53]=27,[76]=13,[82]=96,[83]=97,[84]=98,[85]=99,
        [86]=100,[87]=101,[88]=102,[89]=103,[91]=104,[92]=105,
        [96]=116,[99]=114,[101]=120,[115]=36,[116]=33,[119]=35,
        [120]=113,[121]=34,[122]=112,[123]=37,[124]=39,[125]=40,[126]=38
    };
    return e.keyCode < 128 ? keys[e.keyCode] : 0;
}

static NSCursor *gameCursor(void) {
    switch (cursorType) {
        case 1: return NSCursor.crosshairCursor;
        case 2: return NSCursor.pointingHandCursor;
        case 3: return NSCursor.closedHandCursor;
        default: return NSCursor.arrowCursor;
    }
}

@interface GameView : NSView
@property BOOL commandClick;
@end

@implementation GameView
- (BOOL)isFlipped { return YES; }
- (BOOL)isOpaque { return YES; }
- (BOOL)acceptsFirstResponder { return YES; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)drawRect:(NSRect)dirty {
    dispatch(1, (int)self.bounds.size.width, (int)self.bounds.size.height, 0, 0,
             NSGraphicsContext.currentContext.CGContext);
}
- (void)updateTrackingAreas {
    for (NSTrackingArea *area in self.trackingAreas) [self removeTrackingArea:area];
    [self addTrackingArea:[[NSTrackingArea alloc] initWithRect:NSZeroRect
        options:NSTrackingMouseEnteredAndExited | NSTrackingMouseMoved |
            NSTrackingCursorUpdate | NSTrackingActiveInKeyWindow | NSTrackingInVisibleRect
        owner:self userInfo:nil]];
    [super updateTrackingAreas];
}
- (void)cursorUpdate:(NSEvent *)event { [gameCursor() set]; }
- (void)keyDown:(NSEvent *)e { dispatch(6, gameKey(e), modifiers(e), e.isARepeat, 0, NULL); }
- (void)keyUp:(NSEvent *)e { dispatch(7, gameKey(e), modifiers(e), 0, 0, NULL); }
- (void)mouseEvent:(NSEvent *)e kind:(int)kind button:(int)button {
    NSPoint p = [self convertPoint:e.locationInWindow fromView:nil];
    int clicks = kind == 2 ? 0 : (int)MIN(e.clickCount, 255);
    dispatch(kind, (int)floor(p.x), (int)floor(p.y), button, modifiers(e) | clicks, NULL);
}
- (void)mouseMoved:(NSEvent *)e { [self mouseEvent:e kind:2 button:0]; }
- (void)mouseDragged:(NSEvent *)e { [self mouseEvent:e kind:2 button:self.commandClick ? 2 : 1]; }
- (void)rightMouseDragged:(NSEvent *)e { [self mouseEvent:e kind:2 button:2]; }
- (void)otherMouseDragged:(NSEvent *)e { [self mouseEvent:e kind:2 button:3]; }
- (void)mouseDown:(NSEvent *)e {
    self.commandClick = (e.modifierFlags & (NSEventModifierFlagControl | NSEventModifierFlagCommand)) != 0;
    [self mouseEvent:e kind:3 button:self.commandClick ? 2 : 1];
}
- (void)mouseUp:(NSEvent *)e {
    [self mouseEvent:e kind:4 button:self.commandClick ? 2 : 1];
    self.commandClick = NO;
}
- (void)rightMouseDown:(NSEvent *)e { [self mouseEvent:e kind:3 button:2]; }
- (void)rightMouseUp:(NSEvent *)e { [self mouseEvent:e kind:4 button:2]; }
- (void)otherMouseDown:(NSEvent *)e { if (e.buttonNumber == 2) [self mouseEvent:e kind:3 button:3]; }
- (void)otherMouseUp:(NSEvent *)e { if (e.buttonNumber == 2) [self mouseEvent:e kind:4 button:3]; }
- (void)scrollWheel:(NSEvent *)e {
    if (e.momentumPhase != NSEventPhaseNone) return;
    NSPoint p = [self convertPoint:e.locationInWindow fromView:nil];
    if (!e.hasPreciseScrollingDeltas || (e.modifierFlags & NSEventModifierFlagControl)) {
        CGFloat steps = e.scrollingDeltaY / (e.hasPreciseScrollingDeltas ? 24 : 1);
        dispatch(13, (int)floor(p.x), (int)floor(p.y), (int)lrint(steps * 256), 0, NULL);
        return;
    }
    // Keep sub-point trackpad motion across the integer event bridge.
    dispatch(12, (int)floor(p.x), (int)floor(p.y),
        (int)lrint(e.scrollingDeltaX * 256), (int)lrint(e.scrollingDeltaY * 256), NULL);
}
- (void)mouseExited:(NSEvent *)e { dispatch(5, 0, 0, 0, 0, NULL); }
@end

@interface GameWindowDelegate : NSObject <NSWindowDelegate, NSApplicationDelegate>
@end
@implementation GameWindowDelegate
- (void)windowDidResignKey:(NSNotification *)note { dispatch(8, 0, 0, 0, 0, NULL); }
- (BOOL)windowShouldClose:(NSWindow *)window {
    if (!dispatch(10, 0, 0, 0, 0, NULL)) [NSApp stop:nil];
    return NO;
}
- (NSApplicationTerminateReply)applicationShouldTerminate:(NSApplication *)app {
    [self windowShouldClose:NSApp.mainWindow];
    return NSTerminateCancel;
}
@end

void q_screen(int *width, int *height) {
    NSRect area = NSScreen.mainScreen.visibleFrame;
    *width = (int)area.size.width;
    *height = (int)area.size.height;
}

void q_run(const char *title, int width, int height, int minWidth, int minHeight, int interval, GameEvent callback) {
    @autoreleasepool {
        dispatch = callback;
        NSApplication *app = NSApplication.sharedApplication;
        [app setActivationPolicy:NSApplicationActivationPolicyRegular];
        GameWindowDelegate *delegate = [GameWindowDelegate new];
        app.delegate = delegate;
        NSString *name = @(title);
        NSMenu *menu = [NSMenu new];
        NSMenuItem *root = [NSMenuItem new];
        [menu addItem:root];
        root.submenu = [NSMenu new];
        [root.submenu addItemWithTitle:[@"退出 " stringByAppendingString:name] action:@selector(terminate:) keyEquivalent:@"q"];
        app.mainMenu = menu;
        NSRect rect = NSMakeRect(0, 0, width, height);
        NSWindow *window = [[NSWindow alloc] initWithContentRect:rect
            styleMask:NSWindowStyleMaskTitled | NSWindowStyleMaskClosable | NSWindowStyleMaskMiniaturizable | NSWindowStyleMaskResizable
            backing:NSBackingStoreBuffered defer:NO];
        window.delegate = delegate;
        window.title = name;
        window.contentMinSize = NSMakeSize(minWidth, minHeight);
        gameView = [[GameView alloc] initWithFrame:rect];
        window.contentView = gameView;
        window.acceptsMouseMovedEvents = YES;
        [window center];
        [window makeFirstResponder:gameView];
        [window makeKeyAndOrderFront:nil];
        [app activateIgnoringOtherApps:YES];
        dispatch(11, width, height, 0, 0, NULL);
        NSTimer *timer = [NSTimer timerWithTimeInterval:interval / 1000.0 repeats:YES block:^(NSTimer *tick) {
            (void)tick;
            dispatch(9, 0, 0, 0, 0, NULL);
        }];
        [NSRunLoop.mainRunLoop addTimer:timer forMode:NSRunLoopCommonModes];
        [app run];
        [timer invalidate];
        window.delegate = nil;
        app.delegate = nil;
        [window orderOut:nil];
        gameView = nil;
    }
}

void q_invalidate(void) { gameView.needsDisplay = YES; }
int q_minimized(void) { return gameView.window.isMiniaturized; }
void q_cursor(int value) {
    if (cursorType == value) return;
    cursorType = value;
    [gameCursor() set];
}
int q_confirm(const char *body, const char *title) {
    NSAlert *alert = [NSAlert new];
    alert.messageText = @(title);
    alert.informativeText = @(body);
    alert.alertStyle = NSAlertStyleWarning;
    [alert addButtonWithTitle:@"退出"].keyEquivalent = @"";
    [alert addButtonWithTitle:@"继续游戏"].keyEquivalent = @"\r";
    return [alert runModal] == NSAlertFirstButtonReturn;
}

void *q_sound(const void *data, int length) {
    NSSound *sound = [[NSSound alloc] initWithData:[NSData dataWithBytes:data length:length]];
    return (__bridge_retained void *)sound;
}
void q_play(void *handle) {
    NSSound *sound = (__bridge NSSound *)handle;
    [sound stop];
    [sound play];
}
void q_sound_release(void *handle) {
    NSSound *sound = (__bridge_transfer NSSound *)handle;
    [sound stop];
}

typedef struct {
    CGContextRef context;
    CGImageRef image;
    size_t width, height;
} Raster;

void *q_bitmap(int width, int height) {
    Raster *r = calloc(1, sizeof(*r));
    r->width = width;
    r->height = height;
    CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    r->context = CGBitmapContextCreate(NULL, width, height, 8, 0, space, (CGBitmapInfo)kCGImageAlphaPremultipliedLast);
    CGColorSpaceRelease(space);
    if (!r->context) { free(r); return NULL; }
    CGContextTranslateCTM(r->context, 0, height);
    CGContextScaleCTM(r->context, 1, -1);
    return r;
}

void *q_bitmap_context(void *bitmap) {
    Raster *r = bitmap;
    if (r->image) { CGImageRelease(r->image); r->image = NULL; }
    return r->context;
}

void q_bitmap_release(void *bitmap) {
    Raster *r = bitmap;
    if (r->image) CGImageRelease(r->image);
    CGContextRelease(r->context);
    free(r);
}

static void drawImage(CGContextRef c, CGImageRef image, CGRect rect) {
    CGContextSaveGState(c);
    CGContextTranslateCTM(c, rect.origin.x, rect.origin.y + rect.size.height);
    CGContextScaleCTM(c, 1, -1);
    CGContextDrawImage(c, CGRectMake(0, 0, rect.size.width, rect.size.height), image);
    CGContextRestoreGState(c);
}

void *q_bitmap_decode(const void *bytes, int length, int *width, int *height) {
    @autoreleasepool {
        NSData *data = [NSData dataWithBytes:bytes length:length];
        CGImageSourceRef source = CGImageSourceCreateWithData((__bridge CFDataRef)data, NULL);
        if (!source) return NULL;
        CGImageRef image = CGImageSourceCreateImageAtIndex(source, 0, NULL);
        CFRelease(source);
        if (!image) return NULL;
        *width = (int)CGImageGetWidth(image);
        *height = (int)CGImageGetHeight(image);
        Raster *r = q_bitmap(*width, *height);
        if (r) drawImage(r->context, image, CGRectMake(0, 0, *width, *height));
        CGImageRelease(image);
        return r;
    }
}

static CGImageRef snapshot(Raster *r) {
    if (!r->image) r->image = CGBitmapContextCreateImage(r->context);
    return r->image;
}

void q_blit(CGContextRef c, Raster *r, float x, float y, float w, float h,
            float sx, float sy, float sw, float sh) {
    if (w <= 0 || h <= 0 || sw <= 0 || sh <= 0) return;
    CGImageRef image = snapshot(r);
    if (sx == 0 && sy == 0 && sw == r->width && sh == r->height) {
        drawImage(c, image, CGRectMake(x, y, w, h));
        return;
    }
    CGContextSaveGState(c);
    CGContextClipToRect(c, CGRectMake(x, y, w, h));
    drawImage(c, image, CGRectMake(x - sx * w / sw, y - sy * h / sh,
        r->width * w / sw, r->height * h / sh));
    CGContextRestoreGState(c);
}

int q_png(Raster *r, const char *path) {
    @autoreleasepool {
        NSURL *url = [NSURL fileURLWithPath:@(path)];
        CGImageDestinationRef target = CGImageDestinationCreateWithURL((__bridge CFURLRef)url, CFSTR("public.png"), 1, NULL);
        if (!target) return 0;
        CGImageDestinationAddImage(target, snapshot(r), NULL);
        BOOL result = CGImageDestinationFinalize(target);
        CFRelease(target);
        return result;
    }
}

static CGFloat component(uint32_t argb, int shift) { return ((argb >> shift) & 255) / 255.0; }

static void useFill(CGContextRef c, uint32_t color) {
    CGContextSetRGBFillColor(c, component(color, 16), component(color, 8), component(color, 0), component(color, 24));
}
void q_rect(CGContextRef c, uint32_t color, float x, float y, float w, float h, int clear) {
    CGContextSaveGState(c);
    if (clear) CGContextSetBlendMode(c, kCGBlendModeCopy);
    useFill(c, color);
    CGContextFillRect(c, CGRectMake(x, y, w, h));
    CGContextRestoreGState(c);
}
void q_ellipse(CGContextRef c, uint32_t color, float x, float y, float w, float h) {
    useFill(c, color);
    CGContextFillEllipseInRect(c, CGRectMake(x, y, w, h));
}
void q_gradient(CGContextRef c, uint32_t a, uint32_t b, float x, float y, float w, float h, float angle) {
    const CGFloat colors[] = {
        component(a, 16), component(a, 8), component(a, 0), component(a, 24),
        component(b, 16), component(b, 8), component(b, 0), component(b, 24)
    };
    CGColorSpaceRef space = CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    CGGradientRef gradient = CGGradientCreateWithColorComponents(space, colors, NULL, 2);
    CGFloat radians = angle * M_PI / 180;
    CGFloat dx = cos(radians), dy = sin(radians);
    CGFloat halfSpan = (fabs(dx) * w + fabs(dy) * h) / 2;
    CGFloat cx = x + w / 2, cy = y + h / 2;
    CGContextSaveGState(c);
    CGContextClipToRect(c, CGRectMake(x, y, w, h));
    CGContextDrawLinearGradient(c, gradient, CGPointMake(cx - dx * halfSpan, cy - dy * halfSpan),
        CGPointMake(cx + dx * halfSpan, cy + dy * halfSpan), 0);
    CGContextRestoreGState(c);
    CGGradientRelease(gradient);
    CGColorSpaceRelease(space);
}
void q_pen(CGContextRef c, uint32_t color, float width, int round, const float *dash, int count) {
    CGContextSetRGBStrokeColor(c, component(color, 16), component(color, 8), component(color, 0), component(color, 24));
    CGContextSetLineWidth(c, width);
    CGContextSetLineCap(c, round ? kCGLineCapRound : kCGLineCapButt);
    CGFloat pattern[8];
    count = MIN(count, 8);
    for (int i = 0; i < count; i++) pattern[i] = dash[i] * width;
    CGContextSetLineDash(c, 0, pattern, count);
}
void q_path(CGContextRef c, const float *xy, int count, int closed, int fill, uint32_t color, float tension) {
    if (count < 2) return;
    CGContextBeginPath(c);
    CGContextMoveToPoint(c, xy[0], xy[1]);
    for (int i = 1; i < count; i++) {
        int end = i * 2;
        int start = end - 2;
        if (tension == 0) {
            CGContextAddLineToPoint(c, xy[end], xy[end + 1]);
        } else {
            int before = MAX(0, start - 2), after = MIN((count - 1) * 2, end + 2);
            CGFloat k = tension / 3;
            CGContextAddCurveToPoint(c,
                xy[start] + (xy[end] - xy[before]) * k,
                xy[start + 1] + (xy[end + 1] - xy[before + 1]) * k,
                xy[end] - (xy[after] - xy[start]) * k,
                xy[end + 1] - (xy[after + 1] - xy[start + 1]) * k,
                xy[end], xy[end + 1]);
        }
    }
    if (closed) CGContextClosePath(c);
    if (fill) {
        useFill(c, color);
        CGContextEOFillPath(c);
    } else CGContextStrokePath(c);
}
void q_arc(CGContextRef c, float x, float y, float w, float h, float start, float sweep) {
    CGAffineTransform t = CGAffineTransformMake(w / 2, 0, 0, h / 2, x + w / 2, y + h / 2);
    CGMutablePathRef path = CGPathCreateMutable();
    CGPathAddArc(path, &t, 0, 0, 1, start * M_PI / 180, (start + sweep) * M_PI / 180, sweep < 0);
    CGContextBeginPath(c);
    CGContextAddPath(c, path);
    CGContextStrokePath(c);
    CGPathRelease(path);
}

void *q_font(float size, int bold, int serif) {
    @autoreleasepool {
        NSString *name = serif ? @"Songti SC" : @"PingFang SC";
        NSFont *font = [NSFont fontWithName:name size:size];
        if (font && bold) font = [NSFontManager.sharedFontManager convertFont:font toHaveTrait:NSBoldFontMask];
        if (!font) font = bold ? [NSFont boldSystemFontOfSize:size] : [NSFont systemFontOfSize:size];
        return (__bridge_retained void *)font;
    }
}
void q_font_release(void *font) { CFRelease(font); }
float q_text(CGContextRef c, const char *text, void *handle, uint32_t color, float x, float y, float w, float h, int mode) {
    @autoreleasepool {
        NSString *string = @(text);
        NSFont *font = (__bridge NSFont *)handle;
        if (mode == 0) return [string sizeWithAttributes:@{NSFontAttributeName:font}].width;
        NSColor *ink = [NSColor colorWithSRGBRed:component(color, 16) green:component(color, 8)
            blue:component(color, 0) alpha:component(color, 24)];
        NSDictionary *attributes = @{NSFontAttributeName:font, NSForegroundColorAttributeName:ink};
        [NSGraphicsContext saveGraphicsState];
        NSGraphicsContext.currentContext = [NSGraphicsContext graphicsContextWithCGContext:c flipped:YES];
        if (mode == 1) [string drawAtPoint:NSMakePoint(x, y) withAttributes:attributes];
        else [string drawWithRect:NSMakeRect(x, y, w, h)
            options:NSStringDrawingUsesLineFragmentOrigin | NSStringDrawingUsesFontLeading attributes:attributes];
        [NSGraphicsContext restoreGraphicsState];
        return 0;
    }
}
