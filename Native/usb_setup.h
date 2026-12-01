#pragma once
#include <CoreFoundation/CoreFoundation.h>
#include <stdbool.h>
#include <stdint.h>

bool usb_setup_start(CFStringRef mode);
int32_t usb_setup_poll(void);
void usb_setup_stop(CFStringRef mode);
