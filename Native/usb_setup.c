// USB session setup for interface 1. Packet bytes follow claustra01/pro2steam4mac.
#include "usb_setup.h"
#include <IOKit/IOCFPlugIn.h>
#include <IOKit/usb/IOUSBLib.h>
#include <IOKit/usb/IOUSBHostFamilyDefinitions.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <time.h>
#include <unistd.h>

// Use the transmitted length from the original handshake, including its short packets.
static const struct {
    uint8_t length;
    uint8_t bytes[28];
} commands[] = {
    {16, {0x03, 0x91, 0x00, 0x0D, 0x00, 0x08, 0x00, 0x00, 0x01, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF}},
    {8, {0x07, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00}},
    {8, {0x16, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00}},
    {22, {0x15, 0x91, 0x00, 0x01, 0x00, 0x0E, 0x00, 0x00, 0x00, 0x02, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF}},
    {25, {0x15, 0x91, 0x00, 0x02, 0x00, 0x11, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF}},
    {9, {0x15, 0x91, 0x00, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00}},
    {16, {0x09, 0x91, 0x00, 0x07, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00}},
    {12, {0x0C, 0x91, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x27, 0x00, 0x00, 0x00}},
    {8, {0x11, 0x91, 0x00, 0x03, 0x00, 0x00, 0x00, 0x00}},
    {28, {0x0A, 0x91, 0x00, 0x08, 0x00, 0x14, 0x00, 0x00, 0x01, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x35, 0x00, 0x46, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00}},
    {12, {0x0C, 0x91, 0x00, 0x04, 0x00, 0x04, 0x00, 0x00, 0x27, 0x00, 0x00, 0x00}},
    {12, {0x03, 0x91, 0x00, 0x0A, 0x00, 0x04, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00}},
    {8, {0x10, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00}},
    {8, {0x01, 0x91, 0x00, 0x0C, 0x00, 0x00, 0x00, 0x00}},
    {7, {0x03, 0x91, 0x00, 0x01, 0x00, 0x00, 0x00}},
    {11, {0x0A, 0x91, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x03, 0x00, 0x00}},
    {16, {0x09, 0x91, 0x00, 0x07, 0x00, 0x08, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00}},
};

static IONotificationPortRef notifications;
static io_iterator_t matches;
static io_service_t pending, in_flight;
static pthread_t worker;
static atomic_bool stopping, finished;
static IOReturn worker_result, last_error;
static uint64_t retry_after;

static IOReturn send_commands(IOUSBInterfaceInterface300 **usb) {
    UInt8 count = 0, input = 0, output = 0;
    IOReturn result = (*usb)->GetNumEndpoints(usb, &count);
    if (result != kIOReturnSuccess) return result;
    for (unsigned pipe = 1; pipe <= count; pipe++) {
        UInt8 direction, number, type, interval;
        UInt16 size;
        result = (*usb)->GetPipeProperties(usb, pipe, &direction, &number, &type, &size, &interval);
        if (result != kIOReturnSuccess) return result;
        if (type != kUSBBulk) continue;
        if (direction == kUSBIn) input = pipe;
        if (direction == kUSBOut) output = pipe;
    }
    if (!output) return kIOReturnNotFound;

    for (size_t i = 0; i < sizeof(commands) / sizeof(commands[0]); i++) {
        if (atomic_load(&stopping)) return kIOReturnAborted;
        result = (*usb)->WritePipeTO(usb, output, (void *)commands[i].bytes, commands[i].length, 1000, 1000);
        if (result != kIOReturnSuccess) return result;
        if (input) {
            uint8_t reply[64];
            UInt32 size = sizeof(reply);
            result = (*usb)->ReadPipeTO(usb, input, reply, &size, 100, 100);
            if (result != kIOReturnSuccess && result != kIOUSBTransactionTimeout &&
                result != kIOReturnTimeout) return result;
        }
        usleep(50000);
    }
    return kIOReturnSuccess;
}

static void *initialize(void *ctx) {
    io_service_t service = (io_service_t)(uintptr_t)ctx;
    IOCFPlugInInterface **plugin = NULL;
    IOUSBInterfaceInterface300 **usb = NULL;
    SInt32 score;
    IOReturn result = IOCreatePlugInInterfaceForService(service, kIOUSBInterfaceUserClientTypeID,
                                                        kIOCFPlugInInterfaceID, &plugin, &score);
    if (result == kIOReturnSuccess) {
        HRESULT hr = (*plugin)->QueryInterface(plugin, CFUUIDGetUUIDBytes(kIOUSBInterfaceInterfaceID300),
                                               (LPVOID *)&usb);
        IODestroyPlugInInterface(plugin);
        result = hr == S_OK && usb ? kIOReturnSuccess : kIOReturnUnsupported;
    }
    if (usb) {
        result = (*usb)->USBInterfaceOpen(usb);
        if (result == kIOReturnSuccess) {
            result = send_commands(usb);
            (*usb)->USBInterfaceClose(usb);
        }
        (*usb)->Release(usb);
    }
    worker_result = result;
    atomic_store(&finished, true);
    return NULL;
}

static void attached(void *ctx, io_iterator_t devices) {
    io_service_t service;
    while ((service = IOIteratorNext(devices))) {
        if (pending) IOObjectRelease(pending);
        pending = service;
        retry_after = 0;
        last_error = kIOReturnSuccess;
    }
}

bool usb_setup_start(CFStringRef mode) {
    atomic_store(&stopping, false);
    notifications = IONotificationPortCreate(kIOMasterPortDefault);
    if (!notifications) return false;
    CFRunLoopAddSource(CFRunLoopGetCurrent(), IONotificationPortGetRunLoopSource(notifications), mode);
    CFMutableDictionaryRef filter = IOServiceMatching(kIOUSBHostInterfaceClassName);
    if (!filter) return false;
    CFMutableDictionaryRef properties = CFDictionaryCreateMutable(NULL, 0, &kCFTypeDictionaryKeyCallBacks,
                                                                   &kCFTypeDictionaryValueCallBacks);
    SInt32 numbers[] = {0x057e, 0x2069, 1};
    const CFStringRef keys[] = {CFSTR(kUSBHostMatchingPropertyVendorID),
                                CFSTR(kUSBHostMatchingPropertyProductID),
                                CFSTR(kUSBHostMatchingPropertyInterfaceNumber)};
    for (size_t i = 0; i < 3; i++) {
        CFNumberRef value = CFNumberCreate(NULL, kCFNumberSInt32Type, &numbers[i]);
        CFDictionarySetValue(properties, keys[i], value);
        CFRelease(value);
    }
    CFDictionarySetValue(filter, CFSTR(kIOPropertyMatchKey), properties);
    CFRelease(properties);
    IOReturn result = IOServiceAddMatchingNotification(notifications, kIOFirstMatchNotification, filter,
                                                       attached, NULL, &matches);
    if (result != kIOReturnSuccess) return false;
    attached(NULL, matches); // Drain existing matches and arm notifications for subsequent connections.
    return true;
}

// Called only from the HID run loop. Blocking transfers are confined to the worker.
int32_t usb_setup_poll(void) {
    int32_t event = 0;
    uint64_t now = clock_gettime_nsec_np(CLOCK_UPTIME_RAW);
    if (in_flight) {
        if (!atomic_load(&finished)) return 0;
        pthread_join(worker, NULL);
        if (pending && IOObjectIsEqualTo(pending, in_flight)) {
            if (worker_result == kIOReturnSuccess) {
                IOObjectRelease(pending);
                pending = IO_OBJECT_NULL;
                event = 1;
            } else {
                if (worker_result != last_error) event = worker_result;
                last_error = worker_result;
                retry_after = now + 2000000000ULL;
            }
        }
        IOObjectRelease(in_flight);
        in_flight = IO_OBJECT_NULL;
    }

    if (pending && now >= retry_after) {
        if (!IORegistryEntryInPlane(pending, kIOServicePlane)) {
            IOObjectRelease(pending);
            pending = IO_OBJECT_NULL;
            return event;
        }
        atomic_store(&finished, false);
        if (pthread_create(&worker, NULL, initialize, (void *)(uintptr_t)pending) == 0) {
            in_flight = pending;
            IOObjectRetain(in_flight);
        } else {
            retry_after = now + 2000000000ULL;
            if (last_error != kIOReturnNoResources) event = kIOReturnNoResources;
            last_error = kIOReturnNoResources;
        }
    }
    return event;
}

void usb_setup_stop(CFStringRef mode) {
    atomic_store(&stopping, true);
    if (notifications) {
        CFRunLoopRemoveSource(CFRunLoopGetCurrent(), IONotificationPortGetRunLoopSource(notifications), mode);
        IONotificationPortDestroy(notifications);
        notifications = NULL;
    }
    if (matches) IOObjectRelease(matches);
    if (in_flight) {
        pthread_join(worker, NULL);
        IOObjectRelease(in_flight);
    }
    if (pending) IOObjectRelease(pending);
    pending = in_flight = matches = IO_OBJECT_NULL;
}
