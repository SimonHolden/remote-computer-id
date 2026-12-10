#!/bin/bash
# Installs Remote Computer ID on macOS and makes it open at login.
#
#   ./mac/install.sh                  current user (~/Applications)
#   sudo ./mac/install.sh --all-users every user (/Applications)
#   ./mac/install.sh --uninstall      remove it (add sudo + --all-users for the machine-wide copy)
#
# With --all-users, a settings.ini next to this script (or in the repo root)
# becomes the machine-wide default in /Library/Application Support/RemoteComputerID/.
set -euo pipefail

LABEL="com.sintech.remotecomputerid"
APP_NAME="Remote Computer ID.app"
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/.." && pwd)"

ALL=0
UNINSTALL=0
for arg in "$@"; do
    case "$arg" in
        --all-users) ALL=1 ;;
        --uninstall) UNINSTALL=1 ;;
        -h|--help) sed -n '2,10p' "$0"; exit 0 ;;
        *) echo "Unknown option: $arg" >&2; exit 1 ;;
    esac
done

if [ "$ALL" = 1 ]; then
    [ "$(id -u)" = 0 ] || { echo "--all-users needs sudo." >&2; exit 1; }
    DEST="/Applications"
    AGENT="/Library/LaunchAgents/$LABEL.plist"
    DATA="/Library/Application Support/RemoteComputerID"
else
    [ "$(id -u)" != 0 ] || { echo "Run without sudo for the current user, or add --all-users." >&2; exit 1; }
    DEST="$HOME/Applications"
    AGENT="$HOME/Library/LaunchAgents/$LABEL.plist"
    DATA=""
fi

if [ "$UNINSTALL" = 1 ]; then
    pkill -x RemoteComputerID 2>/dev/null || true
    rm -f "$AGENT"
    rm -rf "$DEST/$APP_NAME"
    [ -n "$DATA" ] && rm -rf "$DATA"
    echo "Removed Remote Computer ID from $DEST."
    exit 0
fi

# Find the app: next to this script (release zip), or built into bin/.
SRC=""
for c in "$HERE/$APP_NAME" "$ROOT/$APP_NAME" "$ROOT/bin/$APP_NAME"; do
    [ -d "$c" ] && { SRC="$c"; break; }
done
if [ -z "$SRC" ]; then
    [ "$ALL" = 1 ] && { echo "Build it first: ./mac/build.sh" >&2; exit 1; }
    "$HERE/build.sh"
    SRC="$ROOT/bin/$APP_NAME"
fi

pkill -x RemoteComputerID 2>/dev/null || true
mkdir -p "$DEST"
rm -rf "$DEST/$APP_NAME"
ditto "$SRC" "$DEST/$APP_NAME"
xattr -dr com.apple.quarantine "$DEST/$APP_NAME" 2>/dev/null || true

EXE="$DEST/$APP_NAME/Contents/MacOS/RemoteComputerID"
mkdir -p "$(dirname "$AGENT")"
cat > "$AGENT" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>Label</key>
	<string>$LABEL</string>
	<key>ProgramArguments</key>
	<array>
		<string>$EXE</string>
	</array>
	<key>RunAtLoad</key>
	<true/>
	<key>ProcessType</key>
	<string>Interactive</string>
	<key>LimitLoadToSessionType</key>
	<string>Aqua</string>
</dict>
</plist>
EOF

if [ "$ALL" = 1 ]; then
    chown root:wheel "$AGENT"
    chmod 644 "$AGENT"
    for ini in "$HERE/settings.ini" "$ROOT/settings.ini"; do
        if [ -f "$ini" ]; then
            mkdir -p "$DATA"
            cp "$ini" "$DATA/settings.ini"
            chmod 644 "$DATA/settings.ini"
            echo "Machine-wide default settings: $DATA/settings.ini"
            break
        fi
    done
    echo "Installed to $DEST. It opens for each user at their next login."
else
    open "$DEST/$APP_NAME"
    echo "Installed to $DEST and started. It opens at login."
fi
