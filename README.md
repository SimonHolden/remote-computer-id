# Remote Computer ID

![Latest release](https://img.shields.io/github/v/release/SimonHolden/remote-computer-id?include_prereleases)

A tiny Windows and macOS app that puts an always-on-top label on screen saying which computer you're looking at, so you can tell machines apart at a glance over Remote Desktop or Screen Sharing.

## Why this exists

When you're remoted into a handful of near-identical machines, every desktop looks the same. It's far too easy to restart, edit or shut down the wrong one. Remote Computer ID puts the computer's name (and anything else you want) in a small label that stays on top of everything, so you always know where you are.

## What it does

- Shows a small, always-on-top label with the computer name, user, IP address or any text you like.
- Click-through by default, so the label never gets in the way of the mouse.
- Keeps itself on top, and repositions when you connect over Remote Desktop or change resolution.
- Optional: only show the label during Remote Desktop sessions, or show it on every monitor.
- Lives in the system tray for settings: text, position, font, colours, opacity, and the character(s) in the tray icon.
- Starts at logon, one instance per logged-in user.
- Updates itself from this repo's GitHub releases (see [Updates](#updates)).
- Single 30 KB exe, no installer framework, no runtime to install (uses the .NET Framework built into Windows).

### Text tokens

| Token | Shows |
| --- | --- |
| `{COMPUTERNAME}` | Computer name |
| `{USERNAME}` | Logged-in user |
| `{DOMAIN}` | User's domain or workgroup |
| `{IP}` | IPv4 address(es) |
| `{TAILSCALE}` | Tailscale IPv4 address, or nothing when Tailscale isn't connected |
| `{OS}` | Windows edition and version |
| `{SESSION}` | `Remote` or `Console` |
| `{SCREEN}` | This monitor's Windows display number |
| `{SCREENS}` | How many monitors are connected |
| `%ANY_ENV_VAR%` | Any environment variable |

If `{TAILSCALE}` is on a line of its own, that line is left out while Tailscale is off.

Default text is `{COMPUTERNAME}` on one line and `{USERNAME} | {IP}` on the next. When the label shows on all monitors and more than one is connected, a `Screen N` line is added automatically, unless your text already uses `{SCREEN}`.

## Installing on Windows

Grab `RemoteComputerID.exe` from the [Releases page](https://github.com/SimonHolden/remote-computer-id/releases) and run it. To have it start at logon, right-click the tray icon and tick **Start with Windows**.

Or clone the repo and use the install script, which copies the exe into place and registers it to start at logon:

```powershell
.\install.ps1              # current user
.\install.ps1 -AllUsers    # every user on the machine (run as admin)
.\install.ps1 -Uninstall   # remove it again
```

Windows 11 hides new tray icons, so look under the **^** arrow next to the clock for a small coloured square with the first letter of the computer name. Drag it onto the taskbar to keep it visible.

## Installing on macOS

Download [`RemoteComputerID.dmg`](https://github.com/SimonHolden/remote-computer-id/releases/latest/download/RemoteComputerID.dmg), open it and drag **Remote Computer ID** onto the Applications shortcut. It's not notarised, so the first time, right-click it and choose **Open** (or allow it under **System Settings > Privacy & Security**). Then click its menu bar icon and tick **Open at Login**.

Or clone the repo and use the install script:

```bash
./mac/install.sh                    # current user (~/Applications)
sudo ./mac/install.sh --all-users   # every user on the Mac (/Applications)
./mac/install.sh --uninstall        # remove it again
```

It lives in the menu bar as a small coloured square with the first letter of the computer name. Click it for the menu; open the app again from Finder or Spotlight to get straight to Settings.

### How the Mac version differs

- `{SESSION}` is `Remote` while someone is connected with Screen Sharing or Apple Remote Desktop, and **Only show during Screen Sharing sessions** uses the same check. Third-party tools (TeamViewer, AnyDesk, RustDesk and so on) aren't detected.
- `{COMPUTERNAME}` is the Mac's friendly name from **System Settings > General > Sharing**. `{HOSTNAME}` gives the local hostname instead.
- `{DOMAIN}` is the network's DNS domain, as Macs don't have a Windows-style logon domain.
- `{SCREEN}` numbers displays from 1, starting with the main display (the one with the menu bar).
- Only a few environment variables (`%USER%`, `%HOME%`, `%SHELL%`) exist for apps that open at login.
- The label shows on every Space, including full-screen apps, and stays clear of the menu bar. In the bottom corners it sits beside the Dock, centred on its icons; bottom centre sits above it. Use **Margin** to nudge it if a very full Dock reaches the corner.

## Settings

On Windows, double-click the tray icon, or right-click it and choose **Settings...**. On a Mac, choose **Settings…** from the menu bar icon. With click-through turned off you can also double-click the label itself, or right-click it for the menu.

Settings are saved per user to `%APPDATA%\RemoteComputerID\settings.ini` on Windows and `~/Library/Application Support/RemoteComputerID/settings.ini` on a Mac. It's the same format on both, so one file can be copied between them (a Windows font the Mac doesn't have falls back to the system font).

To roll out the same look to every user on a machine, set it up once, copy that `settings.ini` next to `install.ps1`, and run `.\install.ps1 -AllUsers`. It becomes the machine-wide default in `%ProgramData%\RemoteComputerID\`, and any user can still override it. On a Mac, put `settings.ini` in the repo root and run `sudo ./mac/install.sh --all-users`; it goes to `/Library/Application Support/RemoteComputerID/`.

### Tray and menu bar icon

The icon is a small square in your label colours with the first letter of the computer name. To show something else, such as a number or initials that tell similar machines apart, type up to three characters in **Tray icon** (Windows) or **Menu bar icon** (Mac) in Settings, or set `IconText=` in `settings.ini`. Leave it blank for the first letter. Two or three characters are drawn smaller so they fit. An emoji shows in colour on a Mac, but as a plain outline in the text colour on Windows.

## Updates

Choose **Check for updates...** from the tray menu (Windows) or **Check for Updates…** from the menu bar icon (Mac). If a newer release is out, it offers to install it, then restarts itself with your settings kept.

It also checks by itself a minute after starting and then once a day. When it finds an update, Windows shows a notification you can click, and on a Mac the menu bar icon gets a small blue dot. Turn this off with **Check for updates automatically** in Settings (`AutoUpdate=False` in `settings.ini`).

- Updates only ever come from this repo's [releases](https://github.com/SimonHolden/remote-computer-id/releases), and a download is installed only if it matches the SHA-256 checksum in that release's `SHA256SUMS.txt`.
- If it was installed for all users (Program Files on Windows, `/Applications` via `sudo ./mac/install.sh --all-users` on a Mac), updating asks for administrator permission.
- Versions before 1.1.1 don't have the updater, so update those once by hand.

## Building from source

```powershell
.\build.ps1
```

Uses the C# compiler that ships with Windows, so there's nothing to install. Output goes to `bin\RemoteComputerID.exe`.

On a Mac:

```bash
./mac/build.sh
```

Needs only the Xcode Command Line Tools (`xcode-select --install`). It builds a universal app (Apple silicon and Intel, macOS 12 or later) to `bin/Remote Computer ID.app`, plus `bin/RemoteComputerID.dmg` and `bin/RemoteComputerID-mac.zip` (used by the updater) for releases.

Releases are built by GitHub Actions: pushing a tag such as `v1.2.3` builds both apps, writes `SHA256SUMS.txt` and attaches it with the exe, the Mac disk image and the Mac zip to that release. Bump the version in `src/RemoteComputerID.cs` and `mac/Info.plist` first, since the updater compares those with the tag.

## Limitations

- It's a logon app rather than a true Windows service: services can't draw on a user's desktop.
- On a Mac, the label doesn't show on the login window or lock screen.
- Exclusive full-screen games and video players can still cover the label.

Use it at your own risk: there's no warranty, so test it on your own setup first.

## Questions or bugs?

Open an [issue on GitHub](https://github.com/SimonHolden/remote-computer-id/issues) and I'll take a look.

## Support

Remote Computer ID is free to use. If it's saved you from rebooting the wrong machine, why not consider supporting it by buying me a cup of joe.

[![Buy Me A Coffee](https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png)](https://buymeacoffee.com/sintech)

---

Built by Simon, Sinclair Technology. Queenstown / Wanaka, New Zealand.
