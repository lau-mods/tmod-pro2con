#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
clang -O2 -Wall -Werror -dynamiclib -arch arm64 -arch x86_64 -mmacosx-version-min=11.0 Native/pro2hid.c Native/usb_setup.c -framework IOKit -framework CoreFoundation -o Content/pro2hid.bin
