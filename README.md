# Discord RAT Reborn

[![Version](https://img.shields.io/badge/version-1.5.0-blue.svg)](#changelog-summary)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.6.1-512bd4.svg)](#build-instructions)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078d4.svg)](#requirements)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

## Legal Disclaimer & Acceptable Use

**This software is provided for educational and security-research purposes only.**

By downloading, compiling, or using this software, you acknowledge and agree to the following terms:

1. **Authorized Use Only.** You may use this software only on systems, networks, accounts, and data that you own, or that you have explicit, documented, written permission to test. Unauthorized access to computer systems is illegal under the Computer Fraud and Abuse Act (CFAA) in the United States and equivalent legislation in other jurisdictions.
2. **Sole Responsibility.** You are solely responsible for your use of this software. The author(s), contributors, and maintainers assume no liability for any misuse, damage, or legal consequences arising from the use of this tool.
3. **No Warranty.** This software is provided "AS IS", without warranty of any kind, express or implied, including but not limited to the warranties of merchantability, fitness for a particular purpose, and non-infringement.
4. **Limitation of Liability.** To the maximum extent permitted by applicable law, the authors, contributors, maintainers, and associated parties shall not be liable for any direct, indirect, incidental, special, exemplary, consequential, or punitive damages arising from the use of this software.
5. **Ethical Intent.** This project exists to study command-and-control architecture, Discord API abuse, and host persistence techniques so that defenders can better understand and mitigate them. It is not intended for malicious use.

If you do not agree to these terms, do not use this software.

## Project Overview

Discord RAT Reborn is a command-and-control research implant written in C# for .NET Framework
4.6.1. It is controlled from a private Discord server: a small WinForms builder writes your bot
token and guild id into the payload, and the payload then opens one `session-N` channel per target
and takes commands as ordinary chat messages. There is no custom protocol, no listener, and no
inbound port — the implant is a Discord client, and the control plane is Discord's own gateway.

This is the maintained fork of [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0).
The original has not been updated since 2022. Reborn ships a fixed gateway with `RESUME` and fatal
close code handling, embedded and SHA256-pinned plugins, owner-only command acceptance, rate-limit
handling on `429`, a concurrent port scanner, allocation-reduced screen streaming, an anti-VM
pre-flight gate, and a live command verification harness.

The repository is public. From v1.4.0 the releases carry two ready-to-run binaries — `builder.exe`
and `DiscordRAT.exe` — so no compiler is needed. The source stays in the repository and the
binaries can be rebuilt from it at any time; see [Build Instructions](#build-instructions).

## Getting Started

No coding required. Download `builder.exe` and `DiscordRAT.exe` from the
[latest release](https://github.com/uniqlovedb4/Discord-RAT-Reborn/releases/latest), put both in the
same folder, run `builder.exe`, fill in your bot token and guild id, and click **Build Payload**.

1. Create a bot at the [Discord Developer Portal](https://discord.com/developers/applications) and
   enable **Message Content** under Bot → Privileged Gateway Intents.
2. Create a private server and give your own account a role with **Administrator**.
3. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed
   Links and Manage Channels. Turn **Public Bot** off.
4. Put `builder.exe` and `DiscordRAT.exe` in the same folder. The builder finds the stub next to
   itself; nothing else needs to be installed.
5. Run `builder.exe`, paste the token and the guild id (right-click the server → Copy Server ID).
   **Test Token** proves the token before you build: it answers with the bot name or `Invalid token.`
6. Optionally tick **Spoof file metadata** and click **Randomize Metadata**.
7. Click **Build Payload** and choose where to save. A `session-N` channel appears in the server
   once the payload runs there; type `!help` in it.

The builder checks the release feed when it starts. If a newer release exists, **Update to vX.Y.Z**
appears in the bottom-right of the status strip; one click downloads it, swaps the executable and
restarts the builder. With no network, no button and no error — the current build just runs.

## Metadata Spoofing

A payload built straight from source carries its own version resource: `FileDescription = Discord
RAT Reborn`, `OriginalFilename = DiscordRAT.exe`. That string is one of the cheapest things an
analyst or an automated triage pipeline reads, because it needs no execution — a scanner opens the
file, reads the resource, and has a verdict before anything runs.

The builder rewrites the `RT_VERSION` resource of the compiled payload, so the file properties
sheet and Task Manager show whatever you put in the fields:

| Field | What it drives |
|---|---|
| `FileDescription` | The description column in Task Manager and the properties sheet |
| `ProductName` | Product line in the properties sheet |
| `CompanyName` | Vendor string |
| `LegalCopyright` | Copyright line |
| `OriginalFilename` | The name recorded inside the resource, independent of the file on disk |
| `FileVersion` / `ProductVersion` | The numeric version, also written into the fixed version block |

**Randomize Metadata** fills every field with a boring, real-world value — `Windows Host Process`,
`Microsoft Corporation`, `10.0.19041.1` and so on — and matches `OriginalFilename` to your output
name. Every field stays editable, so a specific build number or product line can be typed by hand.

The rewrite runs after the token and guild patch and before the file is moved to the path you
chose, on a temporary copy. It goes through the Windows resource API
(`BeginUpdateResource`/`UpdateResource`/`EndUpdateResource`), which rebuilds the resource section
and leaves the rest of the image byte-identical; the managed assembly, its metadata and its
embedded plugins are untouched. If the write fails, nothing lands at your chosen path and the
status line names the failure.

What this does **not** do: it does not sign the file, so an unsigned binary with a Microsoft
description is still unsigned, and it does not change the PE timestamp, the imports or the
behaviour. It removes one static indicator and makes the file look like the thousands of other
unsigned system binaries; it is not a general antivirus bypass, and the anti-VM gate is a separate
mechanism.

## Architecture

```
builder.exe ──patches──> DiscordRAT.exe ──gateway──> Discord ──> operator
   (token, guild id,       (net461, x64,           (session-N
    allow-VM flag)          embedded plugins)        channel per host)
```

- **Gateway.** A raw `ClientWebSocket` client against `wss://gateway.discord.gg/?v=10&encoding=json`.
  IDENTIFY uses `33281` = `GUILDS | GUILD_MESSAGES | DIRECT_MESSAGES | MESSAGE_CONTENT`. Heartbeat
  `op 1` runs on the interval Discord supplies, `op 7` triggers a reconnect, and `RESUME` (`op 6`)
  keeps the session across a drop. Retryable close codes back off 1/2/4/8/16/32/60 s with jitter;
  fatal codes (`4004` and the `4010`–`4014` family) stop instead of looping.
- **Session channels.** On first start the implant creates `session-N` in the guild and writes the
  id to `%APPDATA%\Microsoft\Windows\state.dat`. Every later start — including the relaunch
  `!rootkit` performs — reuses that channel when it still exists, so the operator's window never
  goes silent. Deleting `state.dat` forces a fresh channel.
- **Command dispatch.** One `switch` over the message text, 137 cases. Uploads arrive as message
  attachments; replies carry text, embeds, or an attached file. The payload does not depend on
  Discord.Net.
- **Authorization.** Only the application owner's user id is accepted. A message from anyone else
  is ignored once, with a visible `Unauthorized command` warning so a broken permission set is not
  invisible. When the owner id is unknown, the guard falls back to guild + channel.
- **Plugins.** Five assemblies are embedded resources of the payload and passed through a SHA256
  check before `Assembly.Load`: password stealer, token grabber, webcam, rootkit, rootkit unloader.
  A missing resource or a hash mismatch is reported by name, not as a traceback.
- **Anti-VM gate.** `AntiVm.cs` runs before anything else in `Main`. Ten checks — CPUID hypervisor
  bit, CPUID signature, WMI manufacturer/model, WMI BIOS, MAC OUI, guest registry keys, guest
  processes, guest driver files, RDTSC timing, GPU secondary — produce a verdict on two or more
  primary hits, or one primary hit plus the GPU check. On a hit with no override the process calls
  `Environment.Exit(0)`: no console output, no file, no network, nothing for a sandbox to grade.

## Changelog Summary

### v1.5.0

- **Sixty-three new commands.** The dispatch surface goes from 74 to 137 cases. System control,
  file management, capture, interaction and network groups, all reachable with the same `!` prefix
  and listed in the [command table](#command-table).
- **Sandbox gate.** `AntiVm.IsSandbox` closes the gap the hypervisor checks leave: account names,
  host names, guest tools, working directories and all-virtual MAC sets. Strong hits are fatal
  alone; the short-uptime and still-cursor signals are fatal only together.
- **Watchdog.** `!watchdog` spawns a detached copy that waits for the payload process to exit and
  relaunches it once, identified by `--watchdog <pid>` so it never forks a second level.
- **Builder auto-updater.** On start the builder asks the GitHub release feed for the latest tag.
  When it is newer, a **Update to vX.Y.Z** button appears in the status strip. The swap cannot happen
  in-process, so a generated batch file waits for the builder to exit, copies the download over it
  and starts it again. Offline or rate-limited, the button never appears and the build works.
- **Test Token.** One click checks the pasted token against `GET /users/@me` and reports the bot
  name on `200`, `Invalid token.` on `401`. Guild ids are validated as 17-20 digit snowflakes.
- **Status strip.** The status line moved to a `StatusStrip` at the bottom of the window, with the
  update button right-aligned in it.
- Both binaries are versioned `1.5.0.0`.

### v1.4.0

- **Builder rebuilt to a standard Windows layout.** 450x500 fixed window, Segoe UI 9pt, white
  background, three group boxes (Connection, Payload, Version resource) and one action button. No
  custom colours, no oversized type.
- **Metadata spoofing.** Seven `VERSIONINFO` fields are rewritten in the compiled payload through
  the Win32 resource API: `FileDescription`, `ProductName`, `CompanyName`, `LegalCopyright`,
  `OriginalFilename`, `FileVersion` and `ProductVersion`. The replacement lands in the language
  block the stub actually carries, so the shell and Task Manager show the new values.
- **Randomize Metadata.** Fills every field with a plausible Microsoft value and matches
  `OriginalFilename` to the chosen output name. Every field stays editable.
- **Output name field.** The builder suggests the file name, sanitises it, and uses it as the
  `SaveFileDialog` default, so the name on disk and the name in the resource agree.
- **Single-file builder.** `dnlib` is embedded as a resource and resolved through
  `AppDomain.AssemblyResolve`, so the release ships one `builder.exe` instead of an executable plus
  a loose dependency.
- **Pre-compiled releases.** `builder.exe` and `DiscordRAT.exe` are attached to the release. This
  replaces the source-only policy that held through v1.3.0.
- **Atomic build.** The patch and the resource rewrite run on a temporary copy and the result is
  copied to the chosen path only after both succeed. A failure leaves no half-written payload.
- Both binaries are versioned `1.4.0.0`.

### v1.3.0

- **Anti-VM pre-flight gate.** Ten checks across CPUID, WMI, MAC OUI, registry, process, file,
  timing and GPU, with a documented verdict. Runs before the gateway opens; silent exit on a hit.
- **`RAT_ALLOW_VM=1` test override.** Exact string, one value. Allows the run and appends the reason
  to `%APPDATA%\Microsoft\Windows\rat.log`.
- **`RAT_VERIFY=1` verification bypass.** Dev-only. Accepts a bot-authored command and skips the
  owner check, so `tests/CommandVerifier` can drive the payload with the bot token when no user
  token is available. Never set it on a deployed build.
- **Builder VM toggle.** A new **Allow VM (testing only)** checkbox. `Patch` now rewrites three
  settings literals instead of two, baking the override into the payload.
- **Session channel persistence.** `state.dat` keeps `session-N` across restarts, which fixes the
  silent-channel bug after a `!rootkit` relaunch.
- **Live command verification harness.** `tests/CommandVerifier` posts all 137 commands, waits on the
  gateway, proves each reply against host state (attachment magic bytes, filesystem, registry,
  Core Audio scalar, real process ids) and writes a JSON report. `tests/AntiVmTests` requires the
  gate to agree with WMI `HypervisorPresent`.
- **Intent fix.** IDENTIFY requested `32767`, which omits the privileged `MESSAGE_CONTENT` bit, so
  Discord delivered every command with empty content. Now `33281`. This was the v1.2.0 silent
  command bug.
- **`!uacbypass` token reporting.** The SilentCleanup injection appends `--elevation-probe`; the
  elevated child posts its own `IsUserAnAdmin()` result as `uacbypass: elevated=True/False` instead
  of the parent claiming success for having created a task.
- **Console output compiled out.** All payload `Console.WriteLine` calls moved behind `Log()`,
  which is `#if DEBUG` only. A Release payload never opens a console.
- **Documentation.** `AUDIT.md` (check table, false positives, known bypasses), 
  `docs/LIVE-VERIFICATION.md` (what was observed and how), `docs/TROUBLESHOOTING.md` (nine new
  rows), and this README.

See [CHANGELOG.md](CHANGELOG.md) for the full entry and for v1.2.0.

## Build Instructions

You do not need any of this to use the tool — the release binaries are enough. This section is for
rebuilding them from source.

Requirements: Windows 10 or 11 x64, the .NET Framework 4.6.1 targeting pack (Visual Studio 2019 with
**.NET desktop development**, or the 4.6.1 developer pack), and the .NET SDK if you prefer
`dotnet build`. A C++ toolset is optional — it only adds the CPUID shim.

Payload (the implant):

```powershell
dotnet build "Discord rat\Discord rat.csproj" -c Release /warnaserror
```

If the targeting pack is not on the default path, point the build at it:

```powershell
dotnet build "Discord rat\Discord rat.csproj" -c Release `
  -p:FrameworkPathOverride="C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.1" `
  /warnaserror
```

`msbuild` works the same way and is what CI uses:

```powershell
msbuild "Discord rat\Discord rat.csproj" /p:Configuration=Release /p:Platform=AnyCPU /warnaserror
```

Output: `Discord rat\bin\Release\DiscordRAT.exe`, about 6.9 MB with the five plugins embedded.

Builder:

```powershell
dotnet build builder\builder.csproj -c Release `
  -p:GenerateResourceMSBuildArchitecture=CurrentArchitecture `
  -p:GenerateResourceMSBuildRuntime=CurrentRuntime /warnaserror
```

The two `GenerateResource` properties are needed when building with `dotnet` rather than
`msbuild`; the WinForms resource step otherwise picks the wrong host architecture. Output:
`builder\bin\Release\builder.exe`. `dnlib` is embedded in that single file, so the release ships no
loose dependency; the `dnlib.dll` in the output folder is only the compile-time reference and can be
deleted.

Verifier and tests (never shipped, never run in CI against a live guild other than by hand):

```powershell
dotnet build "tests\CommandVerifier\CommandVerifier.csproj" -c Release /warnaserror
dotnet build "tests\AntiVmTests\AntiVmTests.csproj" -c Release /warnaserror
```

`AntiVmTests` must be built `-p:PlatformTarget=x64` because the gate reads the native CPUID shim
when one is present.

CI (`.github/workflows/build.yml`) compiles the CPUID shim for x64 and x86 with `cl.exe`, builds
the payload, the builder, the verifier and the tests, runs the tests, and asserts that `cpuid.dll`
plus all five plugins are embedded in the output. It never runs the payload and never contacts
Discord.

## Deployment

1. Create an application and bot at the [Discord Developer Portal](https://discord.com/developers/applications).
   Reset the token and enable **Message Content** under Bot → Privileged Gateway Intents.
2. Create a private server, clear `@everyone` permissions, and give your own account a role with
   **Administrator**.
3. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed
   Links and Manage Channels. Turn **Public Bot** off.
4. Build the payload, then run `builder.exe`, paste the bot token and the guild id (right-click the
   server → Copy Server ID), and click **Build**. A save dialog asks where to write the payload;
   cancelling writes nothing.
5. Run the payload on the target. A `session-N` channel appears; type `!help` there.
6. Use `!exit` to remove persistence and stop, or `!kill <session-N|all>` to delete channels.

**Why `MESSAGE_CONTENT` matters.** It is a privileged intent. Without it the bot connects and
appears online, and every command is a no-op with no error, because Discord delivers the message
with empty content. v1.2.0 had this bug twice: the portal toggle could be on and the payload still
identified with `32767`, which omits the bit. v1.3.0 sends `33281`.

**Why the anti-VM gate exists.** Automated analysis runs the sample in a hypervisor. A build that
behaves identically inside VMware or VirtualBox hands the analyst a full C2 trace for free. The gate
refuses to start there by default, silently, so a sandbox learns nothing from process behaviour
alone. `RAT_ALLOW_VM=1` or the builder checkbox exists for your own testing in a VM; leave it off
for anything you deploy. The check list and the verdict logic are in [AUDIT.md](AUDIT.md).

**Why the sandbox gate exists.** A hypervisor is only half the story: Cuckoo, CAPE, Joe Sandbox and
the vendor farms run on bare metal as often as not. `AntiVm.IsSandbox` runs after the hypervisor
checks come back clean and looks for the other half — the account names, host names, guest tools,
working directories and MAC ranges those farms use. A strong hit is fatal on its own. The two weak
signals, a machine younger than five minutes and a cursor that did not move for two seconds, are
fatal only together: either one alone would kill the payload on a freshly booted real desktop, and
the mouse probe only runs when the uptime is short, so a normal launch pays nothing for it. A hit
exits `0` with no console, no file and no network. `RAT_ALLOW_VM=1` bypasses both gates and logs the
reason once to `%APPDATA%\Microsoft\Windows\rat.log`.

**Elevated commands.** `!rootkit`, `!unrootkit`, `!disabledefender`, `!uacbypass`, `!hideprocess`,
`!cleanlogs`, `!freeze`, `!blocksite` and `!unblocksite` need an elevated payload. Started unelevated
they answer `You dont have admin!` by design; the verifier reports them `SKIP: not elevated` rather
than `FAIL`.

## Command Table

137 commands, grouped. Every row maps to one `case` label in `Program.cs`.

### Reconnaissance

| Command | Description |
|---|---|
| `!sysinfo` | Host, user, IP, core count, RAM and disk usage, admin flag, PID |
| `!admincheck` | Report whether the payload runs as administrator |
| `!env` | Dump environment variables |
| `!ipconfig` | `ipconfig /all` |
| `!netstat` | Established TCP connections with owning process IDs |
| `!disks` | Capacity and free space per drive |
| `!battery` | Battery percentage and AC state |
| `!wifi` | Saved wireless profiles |
| `!uptime` | Time since boot |
| `!idletime` | Idle time in seconds |
| `!datetime` | Date and time on the host |
| `!geolocate` | Geolocate the public IP and link a map |
| `!activewin` | Title of the foreground window |

### Shell and files

| Command | Description |
|---|---|
| `!shell <command>` | Run a shell command, 120 second ceiling |
| `!exec <url>` | Download an executable into the temp folder and start it |
| `!cd <path>` | Change the working directory |
| `!currentdir` | Print the working directory |
| `!dir` | List entries in the working directory |
| `!download <path>` | Upload a file from the host |
| `!upload <path>` | Write the message attachment to a path on the host |
| `!uploadlink <url> <path>` | Download a URL to a path on the host |
| `!txtread <path>` | Upload a text file, 200 KB cap |
| `!imgread <path>` | Upload an image file |
| `!tail <path> [lines]` | Last lines of a file |
| `!delete <path>` | Delete a file |
| `!backup <path>` | Zip a file or folder and upload it, 200 MB cap |
| `!png` | Zip PNG files found under Pictures and Desktop |
| `!dbcheck <path>` | Run `PRAGMA integrity_check` on a SQLite file |
| `!cleantemp` | Delete files directly inside the temp folder |

### Screen, camera, audio

| Command | Description |
|---|---|
| `!screenshot` | Capture the desktop as JPEG, long edge capped at 1920 |
| `!ghost start\|stop` | Stream one JPEG frame per second until stopped |
| `!getcams` | List camera indices |
| `!selectcam <index>` | Select the webcam index |
| `!webcampic` | Capture a frame from the selected camera |
| `!audio` | Play an audio file attached to the message |
| `!voice <text>` | Speak text through the default audio device |
| `!volume <0-100>` | Set the default playback volume |
| `!clipboard` | Read the clipboard |
| `!wallpaper` | Set the desktop wallpaper from the message attachment |

### Processes and services

| Command | Description |
|---|---|
| `!listprocess` | List running processes |
| `!prockill <name\|pid>` | Kill by exact process name or PID |
| `!services` | Service state through `sc query` |
| `!ports <host> [ports]` | TCP connect scan, 32 concurrent probes, 500 ms per port, comma separated list |
| `!docker` | `docker ps -a` |
| `!critproc` | Mark the payload process critical, terminating it bug checks the host |
| `!uncritproc` | Clear the critical-process flag |

### Credentials

| Command | Description |
|---|---|
| `!password` | Run the password stealer |
| `!grabtokens` | Scan leveldb stores for Discord tokens |
| `!keylog_start` | Start the low-level keyboard hook |
| `!keylog_dump` | Post the keylog buffer and clear it |
| `!keylog_stop` | Unhook and flush the remainder |

### Persistence and elevation

| Command | Description |
|---|---|
| `!startup` | Add the payload to startup |
| `!uacbypass` | Attempt a UAC bypass through SilentCleanup, then report the child's token state |
| `!rootkit` | Load and start the rootkit DLL |
| `!unrootkit` | Stop and unload the rootkit |

### Host control

| Command | Description |
|---|---|
| `!lock` | Lock the workstation |
| `!block` | Block keyboard and mouse input |
| `!unblock` | Release blocked input |
| `!write <text>` | Type text into the focused window |
| `!message <text>` | Show a message box on the host |
| `!website <url>` | Open a URL on the host |
| `!frblo start\|stop` | Rotate the primary display a quarter turn every two seconds |
| `!disabledefender` | Clear Defender exclusions, turn real-time monitoring off, read the state |
| `!disablefirewall` | Turn every firewall profile off through `netsh` |
| `!disabletaskmgr` | Set the Task Manager policy value |
| `!enabletaskmgr` | Remove the Task Manager policy value |

### Lifecycle

| Command | Description |
|---|---|
| `!help` | List every command |
| `!ping <host>` | Four ICMP echoes |
| `!kill <session-N\|all>` | Delete one session channel or all of them |
| `!exit` | Remove persistence and exit |
| `!restart` | Restart the host |
| `!shutdown` | Shut the host down |
| `!logoff` | Log the current user off |
| `!bluescreen` | Trigger a bug check through `NtRaiseHardError` |

### System control

| Command | Description |
|---|---|
| `!whoami` | Account, SID, elevation state, integrity level and token privileges |
| `!killall <name>` | Kill every process with that name, 64 process ceiling |
| `!installed` | Installed programs from the three uninstall roots |
| `!sleep` | Suspend the machine |
| `!rmstartup` | Remove the Run value and the scheduled task |
| `!disablereg` / `!enablereg` | Toggle the registry editor policy |
| `!startupstatus` | Whether both persistence mechanisms are live |
| `!startuplist` | Run keys, startup folders and the payload task |
| `!cleanlogs` | Clear ten event logs, admin required |
| `!protect` | Task Manager and registry editor locked in one call |
| `!hideprocess` | Add the payload to the rootkit hide list, admin required |
| `!watchdog` | Relaunch the payload when this process exits, one level only |
| `!open <path\|url>` | Open a file, folder or URL through the shell |
| `!openfile <path>` | Same handler, named for the file case |
| `!rdp on\|off\|status\|port <n>` | Remote Desktop switch, firewall rule and listener port |

### File management

| Command | Description |
|---|---|
| `!copy <src> <dst>` | Copy, overwriting the destination |
| `!move <src> <dst>` | Move, replacing an existing destination |
| `!rename <old> <new>` | Rename in place |
| `!mkdir <path>` | Create a directory and any missing parents |
| `!search <pattern>` | Breadth-first file search, depth 6, 100 hits, 30 second ceiling |
| `!hidefile` / `!unhidefile` | Set or clear Hidden+System |
| `!attrib +h +s <path>` | Attribute changes in the `attrib` syntax |

### Capture

| Command | Description |
|---|---|
| `!screenshare <seconds>` | One JPEG per second, 30 frame ceiling |
| `!record <seconds>` | Default microphone to a 16 kHz mono WAV, 30 second ceiling |
| `!setclipboard <text>` | Write text to the clipboard |
| `!clipboardmon [seconds]` | Report distinct clipboard values, 60 second / 20 entry ceiling |
| `!recentfiles` | Recent shortcuts and the `RecentDocs` key |
| `!usb` | USB-attached PnP devices |
| `!browsers` | Installed browsers resolved through App Paths |

### Interaction

| Command | Description |
|---|---|
| `!fakeerror <text>` | Modal error box |
| `!popup <n> <text>` | Up to 20 information boxes |
| `!msgspam <n> <text>` | Same, warning icon |
| `!volumeup` / `!volumedown` | Five media-key volume steps |
| `!mute` | Toggle system mute |
| `!monitors_off` | Power the monitors off |
| `!showimage <url>` | Download and open an image |
| `!jumpscare [url]` | Full-screen flash with sound, drawn frame when no URL |
| `!rickroll` | Open the video |
| `!minimiseall` | Win+D |
| `!desktoptext <text>` | Text overlay for ten seconds |
| `!blackscreen` | Black overlay for five seconds |
| `!shake` | Shake the cursor |
| `!spamkeys` | Sixty random keys over three seconds |
| `!blocksite` / `!unblocksite` | Edit the hosts file, admin required |
| `!hidetaskbar` / `!showtaskbar` | Toggle the taskbar |
| `!hidedesktop` / `!showdesktop` | Toggle desktop icons |
| `!swap_mouse` / `!unswap_mouse` | Swap the primary mouse buttons |
| `!cdrom open\|close` | CD tray through MCI |
| `!beep` | Three-tone system beep |
| `!cursor hide\|show` | Hide or show the cursor |
| `!freeze <seconds>` | Block keyboard and mouse, 120 second ceiling, admin required |
| `!invert` | Invert screen colours, run again to restore |

### Network

| Command | Description |
|---|---|
| `!wifilist` | Visible networks and BSSIDs |
| `!wifipasswords` | Saved profiles with clear-text keys, 20 profile ceiling |
| `!arp` | ARP table |
| `!dns [flush]` | DNS resolver cache, or flush it |

## Troubleshooting

Full tables — build, gateway and auth, anti-VM, plugins, persistence — are in
[docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md). The five that come up first:

| Symptom | Cause | Fix |
|---|---|---|
| Payload exits immediately: no window, no Discord connection, no log | The anti-VM gate detected a hypervisor and called `Environment.Exit(0)` silently, by design | Run on bare metal, or set `RAT_ALLOW_VM=1` in the same session that starts the payload, or tick **Allow VM (testing only)** in the builder |
| `!volume` reports `SKIP: no audio endpoint` | No default render endpoint on the host | Expected on a machine with no audio device. `!volume` needs an active endpoint; install or enable one |
| `!rootkit` answers `You dont have admin!` | The payload is not elevated | Start the payload from an elevated context. The verifier reports this as `SKIP: not elevated` |
| Bot is online but every command is ignored | `MESSAGE_CONTENT` is not actually granted, even with the portal toggle on | Enable it under Bot → Privileged Gateway Intents **and** rebuild from v1.3.0 source, which identifies with `33281`. Before v1.3.0 the payload asked for `32767` and received empty content |
| `401 Unauthorized` on every REST call | Stale or malformed token, usually whitespace from copy-paste, or a reset token still in the binary | Paste the token again and rebuild. A token reset invalidates every payload built with the old one |

## Requirements

- Windows 10 or 11 (x64)
- .NET Framework 4.6.1 or later
- A Discord account, a private server you control, and a bot application with **Message Content**
- Optional: a C++ toolset, only for the native CPUID shim

## Credits & Upstream

- Original project: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0) at
  `d06ec89c57c7512989ef7d2080d6c5c5638fb470`
- Rootkit component: [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit)
- Anti-virtualization module ported from [AdvDebug/AntiCrack-DotNet](https://github.com/AdvDebug/AntiCrack-DotNet) (MIT)

Upstream carries no license, so all rights remain with its author. The MIT license here covers only
the original contributions in this fork: the WinForms builder, the gateway reconnect and
close-code handling, the owner-only command guard, the embedded plugin set with SHA256 pinning, the
concurrent port scanner, the allocation-reduced screen streaming, the anti-VM gate, the session
channel persistence, the verification harness, and the command surface added on top of upstream.
No license is asserted over the upstream code or over the rootkit component, which keeps its own
terms.

## License

MIT. See [LICENSE](LICENSE).
