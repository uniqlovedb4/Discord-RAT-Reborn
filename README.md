# Discord RAT Reborn

## Release History

v1.0.0 is the first stable release. All previous versions (v1.8.0 and below) have been
reclassified as beta releases and retagged to v0.x.x.

[![Version](https://img.shields.io/badge/version-1.0.0-blue.svg)](#changelog-summary)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.6.1-512bd4.svg)](#build-instructions)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078d4.svg)](#requirements)
[![License](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

## Disclaimer

This repository is provided for educational and security-research purposes only.
It demonstrates Discord-C2 architecture, WebSocket gateway handling, and Windows persistence
techniques for the purpose of understanding and defending against them.
The author does not condone, encourage, or take responsibility for any unauthorized or unlawful
use. Running this code against systems you do not own or have explicit written permission to test
is illegal in most jurisdictions.

If you do not agree to these terms, do not use this software.

## Terms of Service

This project uses Discord as a control channel. Discord's Terms of Service prohibit spam, abuse,
automation that harasses users, and any attempt to evade their rate limits or enforcement. Using
this tool for any of those things will get the bot token revoked and the owning account terminated.
That outcome is not a bug in this repository and cannot be appealed through it.

Rate limiting is enforced client side (see [Rate Limits](#rate-limits)) so an accidental burst does
not become abuse. That is a safety margin, not a licence to run a flood.

## Project Overview

Discord RAT Reborn is a command-and-control research implant written in C# for .NET Framework
4.6.1. You control it from a private Discord server. A small WinForms builder writes your bot token
and guild id into the payload, and the payload opens one session channel per target and takes
commands as ordinary chat messages. There is no custom protocol, no inbound listener and no open
port. The implant is a Discord client, and the control plane is Discord's own gateway.

This is the maintained fork of [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0).
The original has not been updated since 2022. Reborn ships a gateway with resume and fatal close
code handling, embedded and SHA256 pinned plugins, owner only command acceptance, rate limit
handling, a concurrent port scanner, an anti-VM gate, a bare metal sandbox gate and a live command
verification harness.

The repository is public. Releases carry two ready to run binaries, `builder.exe` and
`DiscordRAT.exe`, so no compiler is needed. The source stays in the repository and the binaries can
be rebuilt from it at any time. See [Build Instructions](#build-instructions).

## Getting Started

No coding required.

1. Create a bot at the [Discord Developer Portal](https://discord.com/developers/applications) and
   enable Message Content under Bot, Privileged Gateway Intents.
2. Create a private server and give your own account a role with Administrator.
3. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed Links
   and Manage Channels. Turn Public Bot off.
4. Put `builder.exe` and `DiscordRAT.exe` in the same folder. The builder finds the stub next to
   itself; nothing else needs to be installed.
5. Run `builder.exe`, paste the token and the guild id (right click the server, Copy Server ID).
   Test Token proves the token before you build: it answers with the bot name or Invalid token.
6. Optionally tick Spoof file metadata and click Randomize Metadata.
7. Click Build Payload and choose where to save. A session channel appears in the server once the
   payload runs there. Type `!help` in it.

The builder checks the release feed when it starts. If a newer release exists, an update button
appears in the bottom right of the status strip. One click downloads it, swaps the executable and
restarts the builder. With no network there is no button and no error; the current build just runs.

## Session Channels

Each host gets one channel named after its state and identity:

```
🟢session-1-JohnDoe     payload is running on a machine that looks real
🟡session-1-JohnDoe     payload is running, but the host looks like a fresh analysis machine
⭕session-1-JohnDoe     payload called !exit, !shutdown, !restart or !logoff
```

The name is the account name with anything Discord rejects stripped out. If that cleans down to
nothing, the computer name is used instead. The whole name is capped at 100 characters, which is
Discord's limit, and the suffix is trimmed before the tag is.

A yellow tag is set at creation when the host has been up for less than five minutes and the cursor
did not move during a two second probe. That is the profile of a sample that was just dropped into a
fresh VM, so the operator gets a hint instead of a false alarm: the session still works normally. A
payload that survives thirty minutes promotes itself to green without any input, and a payload that
starts on a host that has since been up longer than five minutes promotes on the spot.

When the channel is created the payload posts one notification:

```
@everyone ⛓️ New session opened session-1 | User: JohnDoe | IP: 192.168.1.24 | Admin: True | Use !startup to add to startup
```

The IP is the local IPv4 address of the host, taken from the first adapter that is up. It is not the
public address and nothing leaves the machine to build the message. If no adapter is up the field
reads `0.0.0.0` and the notification still posts.

The green tag means the payload is running and talking to Discord. It turns to the hollow tag when
the payload is shutting down on purpose: `!exit`, `!shutdown`, `!restart` and `!logoff` all rename the
channel first, wait one second for Discord to publish the change, and only then stop the process. A
machine that loses power, crashes or drops off the network cannot rename anything, because there is
no process left to send the request; in that case the channel keeps whatever tag it had and the
silence is the signal.

The channel id and its tag are written to `%APPDATA%\Microsoft\Windows\state.dat` and reused on the
next start. That keeps a relaunched copy, for example after `!rootkit`, on the same channel instead
of opening a second one. See [Channel State Tracking](#channel-state-tracking) for the file format
and the reboot rules. If the saved channel is still tagged offline from an earlier exit, the
starting payload renames it back to green before anything else happens, so a recovered host does
not sit in the channel list looking dead. If the tagged name is refused by the guild, creation falls back to the
plain `session-N` name.

## Channel State Tracking

Every session channel carries one of three tags, and the tag is mirrored in `state.dat`:

| Tag | State | Meaning |
|---|---|---|
| 🟢 | `Active` | payload is running normally |
| 🟡 | `Suspicious` | payload is running, host looks like a fresh analysis machine |
| ⭕ | `Inactive` | payload stopped on purpose: `!exit`, `!shutdown`, `!restart` or `!logoff` |

`state.dat` holds `channelId|State` and is written whenever the channel is created or its tag
changes. On the next start the payload compares the file with the channel name:

- A saved `Inactive` state, or a channel whose name starts with `⭕`, is renamed to `🟢` immediately.
  That is what makes `!startup` recovery and a `!rootkit` relaunch land back on the same live
  channel instead of opening a second one.
- A saved `Active` state leaves a `🟢` channel alone. A sudden power loss cannot run the shutdown
  rename, so the file still says `Active` and the next launch keeps the green tag exactly as it
  was. The channel is never demoted to yellow on restart.
- A `🟡` channel stays yellow while the host still looks suspicious. It is promoted after thirty
  minutes in the same process, or immediately on a later launch once the machine has been up for
  more than five minutes.

Renames are throttled to Discord's two-per-ten-minutes channel budget. A rename that would exceed
the budget, or a `429` whose `retry_after` is longer than the shutdown window, is logged and skipped;
the next launch retries it because the channel name is the source of truth. `state.dat` is written
to a temporary file and swapped into place, so a power loss during the write keeps the previous
state instead of a half written line.

## Metadata Spoofing

A payload built straight from source carries its own version resource: `FileDescription = Discord
RAT Reborn`, `OriginalFilename = DiscordRAT.exe`. That string is one of the cheapest things an
analyst or an automated triage pipeline reads, because it needs no execution. A scanner opens the
file, reads the resource and has a verdict before anything runs.

The builder rewrites the `RT_VERSION` resource of the compiled payload, so the file properties sheet
and Task Manager show whatever you put in the fields:

| Field | What it drives |
|---|---|
| FileDescription | The description column in Task Manager and the properties sheet |
| ProductName | Product line in the properties sheet |
| CompanyName | Vendor string |
| LegalCopyright | Copyright line |
| OriginalFilename | The name recorded inside the resource, independent of the file on disk |
| FileVersion / ProductVersion | The numeric version, also written into the fixed version block |

Randomize Metadata fills every field with a boring, real-world value such as `Windows Host Process`,
`Microsoft Corporation`, `10.0.19041.1`, and matches OriginalFilename to your output name. Every field
stays editable, so a specific build number or product line can be typed by hand.

The rewrite runs after the token and guild patch, on a temporary copy. It goes
through the Windows resource API, which rebuilds the resource section and leaves the rest of the
image byte identical. If the write fails, nothing lands at your chosen path and the status line
names the failure.

This does not sign the file. An unsigned binary with a Microsoft description is still unsigned. It
removes one static indicator that has nothing to do with behaviour.

## Architecture

```
builder.exe --patches--> DiscordRAT.exe --gateway--> Discord --> operator
  (token, guild id,        (net461, x64,            (session channel
   allow-VM flag)           embedded plugins)        per host)
```

- Gateway. A raw `ClientWebSocket` client against `wss://gateway.discord.gg/?v=10&encoding=json`.
  Identify uses `33281` for GUILDS, GUILD_MESSAGES, DIRECT_MESSAGES and MESSAGE_CONTENT. Heartbeat
  op 1 runs on the interval Discord supplies, op 7 triggers a reconnect, and op 6 resumes the
  session instead of starting a new one.
- Command dispatch. One `switch` over the message text, 74 cases. Uploads arrive as message
  attachments and are handled by the command that asked for them.
- Plugins. The password stealer, rootkit, unrootkit, webcam and token grabber are embedded in the
  payload, pinned by SHA256 and loaded through `Assembly.Load` on first use. Nothing is fetched at
  run time.
- State. The session channel id lives in `%APPDATA%\Microsoft\Windows\state.dat`. The anti-VM
  override reason is logged to `rat.log` in the same folder.

## Rate Limits

Discord publishes three headers on every REST response: `X-RateLimit-Remaining`,
`X-RateLimit-Reset-After` and `X-RateLimit-Bucket`. The payload reads all three. When a bucket is
empty, or a request comes back `429`, every later request is held until the reset plus a 500 ms
buffer, so the next call lands after Discord has refilled the bucket instead of bouncing off it.

On top of the per-bucket signal there is a token-wide ceiling of 50 requests per rolling second.
The limiter keeps a timestamp queue and blocks any request that would exceed it. That is what keeps
a burst of screen frames, a `!ghost` stream or a folder upload from turning into a temporary ban.

The connection notice is sent with `allowed_mentions: {"parse": []}`, so the `@everyone` in the text
renders as text and notifies nobody. Mentioning everyone once per host is noise; the channel itself
is the notification.

## Changelog Summary

### v1.0.0

- First stable release. Same codebase as the final beta (v0.8.0), with the version reset to
  `1.0.0.0` and the release history renumbered.
- Power-state tracking: `state.dat` stores the channel id and tag, writes through a temporary file,
  restores an `Inactive` channel to green on the next start, and keeps a green channel green across
  a sudden power loss.
- Username-based channel naming and a sanitised connection notice.
- Silent `@everyone` through `allowed_mentions`.
- Global rate limiter plus the per-channel rename throttle and `retry_after` handling.
- 74 commands, unchanged.

### v0.8.0

- `state.dat` now stores the channel id and its tag (`Active`, `Suspicious`, `Inactive`) and writes
  through a temporary file, so a power loss cannot leave a half written line.
- A saved `Inactive` channel is renamed back to `🟢` on the next start, including a `!rootkit`
  relaunch and a host that boots back from `!startup`.
- A green channel is never demoted to yellow on restart. A sudden power loss leaves `Active` in the
  file and the green tag stays.
- The connection notice uses the sanitised account name.
- Renames respect Discord's two-per-ten-minutes channel budget and read `retry_after` from a `429`
  body. Throttled renames are logged and skipped instead of blocking shutdown.
- Both binaries are versioned `1.8.0.0`.

### v0.7.0

- Session channels are named after the account instead of the machine: `🟢session-1-JohnDoe`.
  The machine name is still the fallback when the account name cleans down to nothing.
- New yellow state for a host that looks like a fresh analysis machine. It is set at creation when
  the uptime is under five minutes and the cursor sat still for two seconds, and it is promoted to
  green automatically after thirty minutes, or on the next launch once the host has been up longer.
- The connection notice no longer pings everyone. The text still shows `@everyone`, the
  `allowed_mentions` object suppresses the notification.
- Rate limit handling now reads `X-RateLimit-Remaining`, `X-RateLimit-Reset-After` and
  `X-RateLimit-Bucket` on every response and enforces a token-wide ceiling of 50 requests per
  rolling second. `429` waits use the documented `retry_after` plus a 500 ms buffer.
- README carries a dual-use disclaimer, a Terms of Service warning and a link to the new
  `SECURITY.md`.
- Both binaries are versioned `1.7.0.0`.

### v0.6.2

- Removed the broken payload encryption feature: `builder/Crypter.cs`, the Encrypt checkbox, the
  status-strip note and the README section are gone. Payloads are always written as plain patched
  assemblies.
- State file reads validate the saved channel id. A corrupted `state.dat` is deleted and the next
  start opens a fresh session channel.
- `!kill session-N` resolves through `session-(\d+)`, so tagged channel names still match.
- The builder update check reports "Update available, but no builder asset found" when a release
  lacks `builder.exe`, instead of going silent.
- The channel-offline rename is bounded: a failed Discord call cannot block shutdown.
- The anti-VM MAC check requires every live adapter to carry a virtual OUI, and WMI-backed checks
  return false on failure instead of throwing.
- Both binaries are versioned `1.6.2.0`.

### v0.6.0

- Session channels carry state and identity: `🟢session-1-NAME` while running,
  `⭕session-1-NAME` after `!exit`. The name is the computer name with invalid characters
  stripped, falling back to the account name, and capped at 100 characters.
- The connection notification now reports the local IPv4 address instead of the public one, states
  elevation as True or False, and points at `!startup`.
- New Encrypt payload option in the builder (removed in v1.6.2). AES-256-CBC wrapper with a
  generated loader and a per-build key.
- Fixes: response disposal on channel delete, process handles in `!listprocess` are released,
  `getip` returns `unknown` instead of throwing when the network is down, and the unauthorized
  command warning is plain text again.
- Both binaries are versioned `1.6.0.0`.

### v0.5.1

- Command expansion reverted. The switch is back to the stable 74 commands from v1.4.0.
- Sandbox gate kept. `AntiVm.IsSandbox` and the combined VM and sandbox verdict in `Main` are
  unchanged from v1.5.0.
- Builder kept. Auto updater, Test Token, status strip and the 450x500 layout are unchanged.
- Both binaries are versioned `1.5.1.0`.

> Note on v1.5.0. v1.5.1 reverts the 137-command expansion from v1.5.0 to ensure maximum stability.
> The v1.5.0 command expansion is available in the git history but is not recommended for
> production.

### v0.4.0

- Builder rebuilt to a standard Windows layout: 450x500 fixed window, Segoe UI 9pt, white
  background, three group boxes and one action button.
- Metadata spoofing through the Win32 resource API, with seven editable fields.
- Randomize Metadata fills every field with a plausible value.
- Output name field drives the save dialog default and the OriginalFilename value.
- dnlib embedded in `builder.exe`, so the release ships one file with no loose dependency.
- Atomic build: patch and rewrite happen on a temporary copy.
- Both binaries are versioned `1.4.0.0`.

## Build Instructions

You do not need any of this to use the tool. The release binaries are enough. This section is for
rebuilding them from source.

Requirements: Windows 10 or 11 x64, the .NET Framework 4.6.1 targeting pack (Visual Studio 2019 with
.NET desktop development, or the 4.6.1 developer pack), and the .NET SDK if you prefer
`dotnet build`. A C++ toolset is optional and only adds the CPUID shim.

Payload:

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

The two GenerateResource properties are needed when building with `dotnet` rather than `msbuild`.
The WinForms resource step otherwise picks the wrong host architecture. Output:
`builder\bin\Release\builder.exe`. dnlib is embedded in that single file, so the release ships no
loose dependency. The `dnlib.dll` next to it is only the compile time reference and can be deleted.

Verifier and tests:

```powershell
dotnet build "tests\CommandVerifier\CommandVerifier.csproj" -c Release /warnaserror
dotnet build "tests\AntiVmTests\AntiVmTests.csproj" -c Release /warnaserror
```

`AntiVmTests` must be built with `-p:PlatformTarget=x64` because the gate reads the native CPUID shim
when one is present.

CI compiles the CPUID shim for x64 and x86, builds the payload, the builder, the verifier and the
tests, runs the tests and asserts that `cpuid.dll` plus all five plugins are embedded in the output.
It never runs the payload and never contacts Discord.

## Deployment

1. Create an application and bot at the Discord Developer Portal. Reset the token and enable Message
   Content under Bot, Privileged Gateway Intents.
2. Create a private server, clear `@everyone` permissions, and give your own account a role with
   Administrator.
3. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed Links
   and Manage Channels. Turn Public Bot off.
4. Build the payload, then run `builder.exe`, paste the bot token and the guild id (right click the
   server, Copy Server ID), and click Build. A save dialog asks where to write the payload.
   Cancelling writes nothing.
5. Run the payload on the target. A session channel appears; type `!help` there.
6. Use `!exit` to mark the channel inactive and stop, or `!kill <session-N|all>` to delete channels.

**Why MESSAGE_CONTENT matters.** It is a privileged intent. Without it the bot connects and appears
online, and every command is a no-op with no error, because Discord delivers the message with empty
content. v1.2.0 had this bug twice: the portal toggle could be on and the payload still identified
with `32767`, which omits the bit. v1.3.0 sends `33281`.

**Why the anti-VM gate exists.** Automated analysis runs the sample in a hypervisor. A build that
behaves identically inside VMware or VirtualBox hands the analyst a full C2 trace for free. The gate
refuses to start there by default, silently, so a sandbox learns nothing from process behaviour
alone. `RAT_ALLOW_VM=1` or the builder checkbox exists for your own testing in a VM. Leave it off for
anything you deploy. The check list and the verdict logic are in [AUDIT.md](AUDIT.md).

**Why the sandbox gate exists.** A hypervisor is only half the story. Cuckoo, CAPE, Joe Sandbox and
the vendor farms run on bare metal as often as not. `AntiVm.IsSandbox` runs after the hypervisor
checks come back clean and looks for the other half: the account names, host names, guest tools,
working directories and MAC ranges those farms use. A strong hit is fatal on its own. The two weak
signals, a machine younger than five minutes and a cursor that did not move for two seconds, are
fatal only together. Either one alone would kill the payload on a freshly booted real desktop, and
the mouse probe only runs when the uptime is short, so a normal launch pays nothing for it. A hit
exits 0 with no console, no file and no network. `RAT_ALLOW_VM=1` bypasses both gates and logs the
reason once to `%APPDATA%\Microsoft\Windows\rat.log`.

**Elevated commands.** `!rootkit`, `!unrootkit`, `!disabledefender` and `!uacbypass` need an elevated
payload. Started unelevated they answer `You dont have admin!` by design. The verifier reports them
`SKIP: not elevated` rather than `FAIL`.

## Command Table

74 commands, grouped. Every row maps to one `case` label in `Program.cs`.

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
| `!ports <host> [ports]` | TCP connect scan, 32 concurrent probes, 500 ms per port |
| `!docker` | `docker ps -a` |
| `!critproc` | Mark the payload process critical; terminating it bug checks the host |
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
| `!uacbypass` | Attempt a UAC bypass through SilentCleanup, then report the child token state |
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
| `!exit` | Mark the channel inactive, remove persistence and exit |
| `!restart` | Restart the host |
| `!shutdown` | Shut the host down |
| `!logoff` | Log the current user off |
| `!bluescreen` | Trigger a bug check through `NtRaiseHardError` |

## Troubleshooting

Full tables for build, gateway and auth, anti-VM, plugins and persistence are in
[docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md). The five that come up first:

| Symptom | Cause | Fix |
|---|---|---|
| Payload exits immediately: no window, no Discord connection, no log | The anti-VM or sandbox gate hit and called `Environment.Exit(0)` silently, by design | Run on bare metal, or set `RAT_ALLOW_VM=1` in the same session that starts the payload, or tick Allow VM in the builder |
| `!volume` reports `SKIP: no audio endpoint` | No default render endpoint on the host | Expected on a machine with no audio device. Install or enable one |
| `!rootkit` answers `You dont have admin!` | The payload is not elevated | Start the payload from an elevated context. The verifier reports this as `SKIP: not elevated` |
| Bot is online but every command is ignored | MESSAGE_CONTENT is not actually granted, even with the portal toggle on | Enable it under Bot, Privileged Gateway Intents, and rebuild from v1.3.0 or later, which identifies with `33281` |
| 401 Unauthorized on every REST call | Stale or malformed token, usually whitespace from copy and paste, or a reset token still in the binary | Paste the token again and rebuild. A token reset invalidates every payload built with the old one |

## Requirements

- Windows 10 or 11 x64
- .NET Framework 4.6.1 or later
- A Discord account, a private server you control, and a bot application with Message Content
- Optional: a C++ toolset, only for the native CPUID shim

## Credits and Upstream

- Original project: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0) at
  `d06ec89c57c7512989ef7d2080d6c5c5638fb470`
- Rootkit component: [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit)
- Anti-virtualization module ported from
  [AdvDebug/AntiCrack-DotNet](https://github.com/AdvDebug/AntiCrack-DotNet) (MIT)

Upstream carries no license, so all rights remain with its author. The MIT license here covers only
the original contributions in this fork: the WinForms builder, the gateway reconnect and close code
handling, the owner-only command guard, the embedded plugin set with SHA256 pinning, the concurrent
port scanner, the allocation-reduced screen streaming, the anti-VM and sandbox gates, the session
channel persistence and naming, the payload wrapper, the verification harness, and the command
surface added on top of upstream. No license is asserted over the upstream code or over the rootkit
component, which keeps its own terms.

## License

MIT for the original contributions. See [LICENSE](LICENSE).
