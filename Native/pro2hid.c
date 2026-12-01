// USB input for the Nintendo Switch 2 Pro Controller. All calls use the game thread.
#include <IOKit/hid/IOHIDManager.h>
#include <stdint.h>
#include "usb_setup.h"
#include <mach/mach_time.h>

typedef struct {
    uint32_t buttons;
    int32_t axes[4];
} PadState;

static IOHIDManagerRef manager;
static IOHIDDeviceRef active;
static uint8_t report_buffer[512];
static PadState state;
static uint64_t last_report, max_age;
#define MODE CFSTR("org.terraria.switch2.input")

static void report(void *ctx, IOReturn result, void *sender, IOHIDReportType type,
                   uint32_t id, uint8_t *bytes, CFIndex length) {
    if (result != kIOReturnSuccess || sender != active || id != 9 || length < 12 || bytes[0] != 9) return;
    const uint8_t *p = bytes + 1;
    state.buttons = p[2] | (p[3] << 8) | ((p[4] & 0x1f) << 16);
    for (int stick = 0; stick < 2; stick++) {
        const uint8_t *axis = p + 5 + 3 * stick;
        state.axes[stick * 2] = axis[0] | ((axis[1] & 15) << 8);
        state.axes[stick * 2 + 1] = (axis[1] >> 4) | (axis[2] << 4);
    }
    last_report = mach_absolute_time();
}

static void added(void *ctx, IOReturn result, void *sender, IOHIDDeviceRef device) {
    if (active || result != kIOReturnSuccess) return;
    active = device;
    IOHIDDeviceRegisterInputReportCallback(device, report_buffer, sizeof(report_buffer), report, NULL);
}

static void removed(void *ctx, IOReturn result, void *sender, IOHIDDeviceRef device) {
    if (active == device) { active = NULL; last_report = 0; }
}

int pad_start(void) {
    manager = IOHIDManagerCreate(NULL, 0);
    if (!manager) return 0;
    int vid = 0x057e, pid = 0x2069;
    CFNumberRef v = CFNumberCreate(NULL, kCFNumberIntType, &vid);
    CFNumberRef p = CFNumberCreate(NULL, kCFNumberIntType, &pid);
    const void *keys[] = {CFSTR(kIOHIDVendorIDKey), CFSTR(kIOHIDProductIDKey), CFSTR(kIOHIDTransportKey)};
    const void *values[] = {v, p, CFSTR("USB")};
    CFDictionaryRef filter = CFDictionaryCreate(NULL, keys, values, 3, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    IOHIDManagerSetDeviceMatching(manager, filter);
    CFRelease(filter); CFRelease(v); CFRelease(p);
    mach_timebase_info_data_t timebase;
    mach_timebase_info(&timebase);
    max_age = 1000000000ULL * timebase.denom / timebase.numer;
    IOHIDManagerRegisterDeviceMatchingCallback(manager, added, NULL);
    IOHIDManagerRegisterDeviceRemovalCallback(manager, removed, NULL);
    IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetCurrent(), MODE);
    return IOHIDManagerOpen(manager, 0) == kIOReturnSuccess && usb_setup_start(MODE);
}

int pad_read(PadState *out, int32_t *setup_event) {
    for (int n=0; n<32 && CFRunLoopRunInMode(MODE, 0, true)==kCFRunLoopRunHandledSource; ++n) {}
    *setup_event = usb_setup_poll();
    if (!active || !last_report || mach_absolute_time() - last_report > max_age) return 0;
    *out = state;
    return 1;
}

void pad_stop(void) {
    if (!manager) return;
    usb_setup_stop(MODE);
    IOHIDManagerUnscheduleFromRunLoop(manager, CFRunLoopGetCurrent(), MODE);
    IOHIDManagerClose(manager, 0);
    CFRelease(manager);
    manager = NULL; active = NULL; last_report = 0;
}
