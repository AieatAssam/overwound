// Overwound iOS platform layer. Compiles with and without ARC.
// Frameworks (UnityFramework target): Foundation, UIKit, AVFoundation, CoreHaptics, MediaAccessibility.

#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <AVFoundation/AVFoundation.h>
#import <CoreHaptics/CoreHaptics.h>
#import <MediaAccessibility/MediaAccessibility.h>
#include <math.h>
#include <time.h>

// Autolink, because Unity's export does not list these two.
__asm__(".linker_option \"-framework\", \"CoreHaptics\"");
__asm__(".linker_option \"-framework\", \"MediaAccessibility\"");

#if __has_feature(objc_arc)
#define ELS_AUTORELEASE(x) (x)
#else
#define ELS_AUTORELEASE(x) [(x) autorelease]
#endif

// Order matches the C# HapticKind enum.
enum { kTick, kThump, kSwell, kGrand, kDetent, kPress, kKindCount };
static const int kLevels = 4; // intensity steps, prebuilt so Play allocates nothing of ours

static CHHapticEvent *ElsTransient(double time, float intensity, float sharpness)
{
    NSArray *params = @[
        ELS_AUTORELEASE([[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:intensity]),
        ELS_AUTORELEASE([[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:sharpness])
    ];
    return ELS_AUTORELEASE([[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticTransient parameters:params relativeTime:time]);
}

static CHHapticEvent *ElsBuzz(double time, double duration, float intensity, float sharpness)
{
    NSArray *params = @[
        ELS_AUTORELEASE([[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticIntensity value:intensity]),
        ELS_AUTORELEASE([[CHHapticEventParameter alloc] initWithParameterID:CHHapticEventParameterIDHapticSharpness value:sharpness])
    ];
    return ELS_AUTORELEASE([[CHHapticEvent alloc] initWithEventType:CHHapticEventTypeHapticContinuous parameters:params relativeTime:time duration:duration]);
}

// Decays are stepped events: predictable, and each step scales with the level.
static NSArray<CHHapticEvent *> *ElsEvents(int kind, float k)
{
    switch (kind) {
        case kTick:  return @[ ElsTransient(0, 0.35f * k, 0.6f) ];
        case kThump: return @[ ElsTransient(0, 0.65f * k, 0.35f) ];
        case kSwell: return @[
            ElsTransient(0, 0.8f * k, 0.5f),
            ElsBuzz(0.02, 0.07, 0.50f * k, 0.25f),
            ElsBuzz(0.09, 0.07, 0.32f * k, 0.20f),
            ElsBuzz(0.16, 0.07, 0.16f * k, 0.15f) ];
        case kGrand: return @[
            ElsTransient(0, 1.0f * k, 0.4f),
            ElsBuzz(0.02, 0.20, 0.55f * k, 0.15f),
            ElsTransient(0.14, 0.60f * k, 0.7f),
            ElsTransient(0.26, 0.75f * k, 0.7f),
            ElsBuzz(0.22, 0.20, 0.40f * k, 0.30f),
            ElsTransient(0.44, 0.95f * k, 0.5f),
            ElsBuzz(0.46, 0.14, 0.60f * k, 0.25f),
            ElsBuzz(0.60, 0.14, 0.38f * k, 0.20f),
            ElsBuzz(0.74, 0.14, 0.18f * k, 0.15f) ];
        case kDetent: return @[ ElsTransient(0, 0.5f * k, 1.0f) ];
        default:      return @[ ElsTransient(0, 0.6f * k, 0.7f) ];
    }
}

// Main thread only.
@interface ElsHaptics : NSObject
@property (nonatomic, strong) CHHapticEngine *engine;
@property (nonatomic, strong) NSMutableArray *slots; // [kind * kLevels + level] -> voices
@property (nonatomic) BOOL running;
@property (nonatomic) BOOL starting;
@property (nonatomic) NSTimeInterval failedAt;
@property (nonatomic) NSTimeInterval restartedAt;
@end

@implementation ElsHaptics {
    unsigned _next[kKindCount * 4];
}

+ (ElsHaptics *)shared
{
    static ElsHaptics *instance;
    static dispatch_once_t once;
    dispatch_once(&once, ^{
        instance = [[ElsHaptics alloc] init]; // lives for the whole process
        [instance observe];
    });
    return instance;
}

+ (BOOL)supported
{
    return [CHHapticEngine capabilitiesForHardware].supportsHaptics;
}

- (void)observe
{
    NSNotificationCenter *center = [NSNotificationCenter defaultCenter];
    NSOperationQueue *main = [NSOperationQueue mainQueue];
    [center addObserverForName:UIApplicationDidEnterBackgroundNotification object:nil queue:main
                    usingBlock:^(NSNotification *n) { self.running = NO; self.starting = NO; }];
    [center addObserverForName:UIApplicationDidBecomeActiveNotification object:nil queue:main
                    usingBlock:^(NSNotification *n) {
                        self.failedAt = 0;
                        if (self.engine) [self start];
                    }];
    // This one can be posted off the main thread.
    [center addObserverForName:AVAudioSessionMediaServicesWereResetNotification object:nil queue:nil
                    usingBlock:^(NSNotification *n) {
                        dispatch_async(dispatch_get_main_queue(), ^{ if (self.engine) [self reset]; });
                    }];
}

- (void)create
{
    if (self.engine || ![ElsHaptics supported]) return;
    NSError *error = nil;
    CHHapticEngine *engine = ELS_AUTORELEASE([[CHHapticEngine alloc] initAndReturnError:&error]);
    if (!engine) {
        NSLog(@"[Overwound] haptic engine: %@", error);
        return;
    }
    engine.playsHapticsOnly = YES; // stay out of the game audio
    engine.resetHandler = ^{
        dispatch_async(dispatch_get_main_queue(), ^{ [self reset]; });
    };
    engine.stoppedHandler = ^(CHHapticEngineStoppedReason reason) {
        dispatch_async(dispatch_get_main_queue(), ^{ [self stopped:reason]; });
    };
    self.engine = engine;
    [self buildPlayers];
}

- (void)buildPlayers
{
    NSMutableArray *slots = [NSMutableArray arrayWithCapacity:kKindCount * kLevels];
    for (int kind = 0; kind < kKindCount; kind++) {
        // Long patterns get two voices so a retrigger does not cut the first.
        int voices = (kind == kSwell || kind == kGrand) ? 2 : 1;
        for (int level = 0; level < kLevels; level++) {
            NSMutableArray *list = [NSMutableArray arrayWithCapacity:voices];
            NSError *error = nil;
            CHHapticPattern *pattern = ELS_AUTORELEASE([[CHHapticPattern alloc]
                initWithEvents:ElsEvents(kind, (level + 1) / (float)kLevels) parameters:@[] error:&error]);
            for (int v = 0; pattern && v < voices; v++) {
                id<CHHapticPatternPlayer> player = [self.engine createPlayerWithPattern:pattern error:&error];
                if (player) [list addObject:player];
            }
            if (!list.count) NSLog(@"[Overwound] haptic pattern %d: %@", kind, error);
            [slots addObject:list];
        }
    }
    self.slots = slots;
}

- (void)start
{
    if (!self.engine || self.running || self.starting) return;
    if ([UIApplication sharedApplication].applicationState == UIApplicationStateBackground) return;
    if (self.failedAt > 0 && [NSProcessInfo processInfo].systemUptime - self.failedAt < 0.5) return;
    self.starting = YES;
    [self.engine startWithCompletionHandler:^(NSError *error) {
        dispatch_async(dispatch_get_main_queue(), ^{
            self.starting = NO;
            self.running = error == nil;
            self.failedAt = error ? [NSProcessInfo processInfo].systemUptime : 0;
        });
    }];
}

- (void)reset
{
    self.running = NO;
    self.starting = NO;
    self.slots = nil;
    [self buildPlayers];
    [self start];
}

- (void)stopped:(CHHapticEngineStoppedReason)reason
{
    self.running = NO;
    self.starting = NO; // a pending completion may never arrive
    if (reason == CHHapticEngineStoppedReasonEngineDestroyed) {
        self.slots = nil;
        self.engine = nil; // recreated on the next Play
        return;
    }
    if (reason == CHHapticEngineStoppedReasonApplicationSuspended) return; // didBecomeActive restarts
    NSTimeInterval now = [NSProcessInfo processInfo].systemUptime;
    if (now - self.restartedAt < 1.0) return; // no restart loop; the next Play retries
    self.restartedAt = now;
    [self start];
}

- (void)play:(int)kind intensity:(float)intensity
{
    if (kind < 0 || kind >= kKindCount || !(intensity > 0.01f)) return;
    [self create];
    if (!self.engine) return;
    if (!self.running) {
        [self start];
        return; // dropped: a late hit is worse than none in a rhythm game
    }
    int level = (int)lroundf(fminf(intensity, 1.0f) * kLevels) - 1;
    if (level < 0) level = 0;
    int slot = kind * kLevels + level;
    NSArray *list = self.slots[slot];
    if (!list.count) return;
    id<CHHapticPatternPlayer> player = list[_next[slot]++ % list.count];
    NSError *error = nil;
    if (![player startAtTime:CHHapticTimeImmediate error:&error]) self.running = NO;
}
@end

// ---- Audio session ----

static int s_audioMode = -1; // untouched until C# chooses

static void ElsApplyAudioMode(void)
{
    if (s_audioMode < 0) return;
    AVAudioSession *session = [AVAudioSession sharedInstance];
    AVAudioSessionCategory wanted = s_audioMode == 1 ? AVAudioSessionCategorySoloAmbient : AVAudioSessionCategoryAmbient;
    if ([session.category isEqualToString:wanted]) return;
    NSError *error = nil;
    if (![session setCategory:wanted error:&error]) NSLog(@"[Overwound] audio category: %@", error);
}

static void ElsReapplyOn(NSNotificationName name, BOOL (^accept)(NSNotification *))
{
    [[NSNotificationCenter defaultCenter] addObserverForName:name object:nil queue:nil usingBlock:^(NSNotification *note) {
        if (accept && !accept(note)) return;
        // Async so that Unity's own handlers run first.
        dispatch_async(dispatch_get_main_queue(), ^{ ElsApplyAudioMode(); });
    }];
}

static void ElsObserveAudio(void)
{
    ElsReapplyOn(AVAudioSessionInterruptionNotification, ^BOOL(NSNotification *note) {
        return [note.userInfo[AVAudioSessionInterruptionTypeKey] unsignedIntegerValue] == AVAudioSessionInterruptionTypeEnded;
    });
    ElsReapplyOn(AVAudioSessionRouteChangeNotification, ^BOOL(NSNotification *note) {
        // Our own setCategory posts CategoryChange.
        return [note.userInfo[AVAudioSessionRouteChangeReasonKey] unsignedIntegerValue] != AVAudioSessionRouteChangeReasonCategoryChange;
    });
    ElsReapplyOn(AVAudioSessionMediaServicesWereResetNotification, nil);
    // An interruption does not always post "ended".
    ElsReapplyOn(UIApplicationDidBecomeActiveNotification, nil);
}

// ---- C interface ----

extern "C" {

float Overwound_ScreenScale(void) { return (float)UIScreen.mainScreen.nativeScale; }

double Overwound_MonotonicSeconds(void)
{
    return clock_gettime_nsec_np(CLOCK_MONOTONIC_RAW) * 1e-9; // includes sleep
}

double Overwound_OutputLatencySeconds(void)
{
    AVAudioSession *session = [AVAudioSession sharedInstance];
    return session.outputLatency + session.IOBufferDuration;
}

void Overwound_SetAudioMode(int mode)
{
    static dispatch_once_t once;
    dispatch_once(&once, ^{ ElsObserveAudio(); });
    s_audioMode = mode;
    ElsApplyAudioMode();
}

int Overwound_ReduceMotion(void)
{
    return UIAccessibilityIsReduceMotionEnabled() ? 1 : 0;
}

int Overwound_DimFlashingLights(void)
{
    if (@available(iOS 16.4, *)) return MADimFlashingLightsEnabled() ? 1 : 0;
    return 0;
}

int Overwound_LowPowerMode(void)
{
    return [NSProcessInfo processInfo].lowPowerModeEnabled ? 1 : 0;
}

int Overwound_SupportsHaptics(void)
{
    return [ElsHaptics supported] ? 1 : 0;
}

void Overwound_PrepareHaptics(void)
{
    ElsHaptics *haptics = [ElsHaptics shared];
    [haptics create];
    [haptics start];
}

void Overwound_PlayHaptic(int kind, float intensity)
{
    [[ElsHaptics shared] play:kind intensity:intensity];
}

}
