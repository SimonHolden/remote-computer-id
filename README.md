# Remote Computer ID

![Latest release](https://img.shields.io/github/v/release/SimonHolden/remote-computer-id?include_prereleases)

A tiny Windows tray app that puts an always-on-top label on screen saying which computer you're looking at, so you can tell machines apart at a glance over Remote Desktop.

## Why this exists

When you're remoted into a handful of near-identical machines, every desktop looks the same. It's far too easy to restart, edit or shut down the wrong one. Remote Computer ID puts the computer's name (and anything else you want) in a small label that stays on top of everything, so you always know where you are.

## What it does

- Shows a small, always-on-top label with the computer name, user, IP address or any text you like.
- Click-through by default, so the label never gets in the way of the mouse.
- Keeps itself on top, and repositions when you connect over Remote Desktop or change resolution.
- Optional: only show the label during Remote Desktop sessions, or show it on every monitor.
- Lives in the system tray for settings: text, position, font, colours, opacity.
- Starts at logon, one instance per logged-in user.
- Single 30 KB exe, no installer framework, no runtime to install (uses the .NET Framework built into Windows).

### Text tokens

| Token | Shows |
| --- | --- |
| `{COMPUTERNAME}` | Computer name |
| `{USERNAME}` | Logged-in user |
| `{DOMAIN}` | User's domain or workgroup |
| `{IP}` | IPv4 address(es) |
| `{OS}` | Windows edition and version |
| `{SESSION}` | `Remote` or `Console` |
| `{SCREEN}` | This monitor's Windows display number |
| `{SCREENS}` | How many monitors are connected |
| `%ANY_ENV_VAR%` | Any environment variable |

Default text is `{COMPUTERNAME}` on one line and `{USERNAME} | {IP}` on the next. When the label shows on all monitors and more than one is connected, a `Screen N` line is added automatically, unless your text already uses `{SCREEN}`.

## Installing

Grab `RemoteComputerID.exe` from the [Releases page](https://github.com/SimonHolden/remote-computer-id/releases) and run it. To have it start at logon, right-click the tray icon and tick **Start with Windows**.

Or clone the repo and use the install script, which copies the exe into place and registers it to start at logon:

```powershell
.\install.ps1              # current user
.\install.ps1 -AllUsers    # every user on the machine (run as admin)
.\install.ps1 -Uninstall   # remove it again
```

Windows 11 hides new tray icons, so look under the **^** arrow next to the clock for a small coloured square with the first letter of the computer name. Drag it onto the taskbar to keep it visible.

## Settings

Double-click the tray icon, or right-click it and choose **Settings...**. Settings are saved per user to `%APPDATA%\RemoteComputerID\settings.ini`.

To roll out the same look to every user on a machine, set it up once, copy that `settings.ini` next to `install.ps1`, and run `.\install.ps1 -AllUsers`. It becomes the machine-wide default in `%ProgramData%\RemoteComputerID\`, and any user can still override it.

## Building from source

```powershell
.\build.ps1
```

Uses the C# compiler that ships with Windows, so there's nothing to install. Output goes to `bin\RemoteComputerID.exe`.

## Limitations

- It's a logon app rather than a true Windows service: services can't draw on a user's desktop.
- Exclusive full-screen games and video players can still cover the label.

Use it at your own risk: there's no warranty, so test it on your own setup first.

## Questions or bugs?

Open an [issue on GitHub](https://github.com/SimonHolden/remote-computer-id/issues) and I'll take a look.

## Support

Remote Computer ID is free to use. If it's saved you from rebooting the wrong machine, why not consider supporting it by buying me a cup of joe.

[![Buy Me A Coffee](https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png)](https://buymeacoffee.com/sintech)

---

Built by Simon, Sinclair Technology. Queenstown / Wanaka, New Zealand.
