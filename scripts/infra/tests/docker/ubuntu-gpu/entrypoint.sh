#!/bin/sh
# Start a virtual X server for the GL and GTK4 tests, then run the requested command.
set -e
Xvfb "$DISPLAY" -screen 0 1280x1024x24 > /tmp/xvfb.log 2>&1 &
for i in $(seq 1 30); do
    [ -e "/tmp/.X11-unix/X${DISPLAY#:}" ] && break
    sleep 0.5
done
if [ ! -e "/tmp/.X11-unix/X${DISPLAY#:}" ]; then
    cat /tmp/xvfb.log >&2
    echo "Xvfb failed to start on $DISPLAY" >&2
    exit 1
fi
echo "Started Xvfb on $DISPLAY"
exec "$@"
