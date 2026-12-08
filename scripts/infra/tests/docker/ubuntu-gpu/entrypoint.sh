#!/bin/sh
# Start a virtual X server for the GL and GTK4 tests, then run the requested command.
set -e
Xvfb "$DISPLAY" -screen 0 1280x1024x24 > /tmp/xvfb.log 2>&1 &
socket="/tmp/.X11-unix/X${DISPLAY#:}"
attempt=0
while [ "$attempt" -lt 30 ] && [ ! -e "$socket" ]; do
    sleep 0.5
    attempt=$((attempt + 1))
done
if [ ! -e "$socket" ]; then
    cat /tmp/xvfb.log >&2
    echo "Xvfb failed to start on $DISPLAY" >&2
    exit 1
fi
echo "Started Xvfb on $DISPLAY"
exec "$@"
