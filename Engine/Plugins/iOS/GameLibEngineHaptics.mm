#import <UIKit/UIKit.h>

// Haptics for game-lib-engine (Engine.Utility.Haptics). Generators are kept alive and
// re-prepared after each use so the Taptic Engine is warm for the next event.

static UIImpactFeedbackGenerator *gLight = nil;
static UIImpactFeedbackGenerator *gMedium = nil;
static UIImpactFeedbackGenerator *gHeavy = nil;
static UINotificationFeedbackGenerator *gNotification = nil;
static UISelectionFeedbackGenerator *gSelection = nil;

static void GameLibEngineHapticsEnsure(void) {
    if (gLight != nil) {
        return;
    }
    gLight = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleLight];
    gMedium = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleMedium];
    gHeavy = [[UIImpactFeedbackGenerator alloc] initWithStyle:UIImpactFeedbackStyleHeavy];
    gNotification = [[UINotificationFeedbackGenerator alloc] init];
    gSelection = [[UISelectionFeedbackGenerator alloc] init];
    [gLight prepare];
    [gMedium prepare];
    [gHeavy prepare];
    [gNotification prepare];
    [gSelection prepare];
}

extern "C" {

    // Returns 1 when the device can play haptics (the generators exist on iOS 10+).
    int GameLibEngineHapticsSupported(void) {
        return 1;
    }

    void GameLibEngineHapticsSelection(void) {
        GameLibEngineHapticsEnsure();
        [gSelection selectionChanged];
        [gSelection prepare];
    }

    void GameLibEngineHapticsImpact(int style) {
        GameLibEngineHapticsEnsure();
        UIImpactFeedbackGenerator *g = (style <= 0) ? gLight : (style == 1 ? gMedium : gHeavy);
        [g impactOccurred];
        [g prepare];
    }

    // type: 0 success, 1 warning, 2 error
    void GameLibEngineHapticsNotification(int type) {
        GameLibEngineHapticsEnsure();
        UINotificationFeedbackType t = UINotificationFeedbackTypeSuccess;
        if (type == 1) {
            t = UINotificationFeedbackTypeWarning;
        } else if (type >= 2) {
            t = UINotificationFeedbackTypeError;
        }
        [gNotification notificationOccurred:t];
        [gNotification prepare];
    }
}
