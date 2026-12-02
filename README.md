# Discord RAT Reborn

A remote administration tool for Windows written in C#, controlled through a private Discord server. It ships a dark WinForms builder that writes your bot token and server ID into a .NET Framework payload, which then opens one `session-N` channel per target and takes commands as chat messages.

This is the maintained fork of [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0). The original has not been updated since 2022; Reborn ships a fixed gateway with `RESUME` and fatal close code handling, vendored plugins pinned by SHA256, owner-only access control, rate-limit safety, and 74 commands including the port scanner and screen streaming that upstream never had.

This repository is private and source-only. No compiled binaries are distributed from this repository. Build from source with Visual Studio 2019 or `msbuild`; see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).

## Features

- Remote shell with a 120 second ceiling, plus direct URL execution
- Screen capture as JPEG with the long edge capped at 1920, and 1 fps live streaming with reused frame buffers
- Webcam enumeration and single-frame capture
- File upload, download, browsing, deletion and zip backup
- Keylogger with a message pump, 30 second / 500 character buffer, start / dump / stop
- Discord token and browser credential harvesting with DPAPI and AES-GCM decryption
- Process listing, killing, service enumeration, and a concurrent TCP port scanner (bounded to 32 probes, 6x faster than sequential)
- System info: host, user, IP, CPU, RAM, disk, admin status and PID
- Persistence through the startup registry key and folder, plus a UAC bypass
- Defender, firewall and Task Manager control, critical-process flag
- Audio playback, TTS, clipboard (STA-safe), wallpaper, volume, and input blocking
- One `session-N` channel per target, owner-only command acceptance, and rate-limit handling on 429

## Setup

1. Create an application and bot at the [Discord Developer Portal](https://discord.com/developers/applications). Reset the token and enable the **Message Content** intent.

   Enable MESSAGE_CONTENT under Bot → Privileged Gateway Intents. Without it the bot connects and appears online, and every command is a no-op with no error, because content arrives empty.
2. Create a private server, clear `@everyone` permissions, and give your own account a role with **Administrator**.
3. Invite the bot with View Channels, Send Messages, Attach Files, Read Message History, Embed Links and Manage Channels, then turn **Public Bot** off so nobody else can invite it.
4. Build from source, in this order: `msbuild "Discord rat\Discord rat.csproj" /p:Configuration=Release /p:Platform=AnyCPU /warnaserror`, then `msbuild builder\builder.csproj /p:Configuration=Release /warnaserror`. Full prerequisites and output paths are in [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).
5. Run `builder.exe`, paste the bot token and the server ID (right-click the server, Copy Server ID), then click **Build**. A save dialog asks where to put the payload; nothing is written if you cancel.
6. Run that payload on the target machine.
7. A `session-N` channel appears in the server. Type `!help` there.

## Commands

| Command | Description |
|---|---|
| `!activewin` | Title of the foreground window |
| `!admincheck` | Report whether the payload runs as administrator |
| `!audio` | Play an audio file attached to the message |
| `!backup <path>` | Zip a file or folder and upload it, 200 MB cap |
| `!battery` | Battery percentage and AC state |
| `!block` | Block keyboard and mouse input |
| `!bluescreen` | Trigger a bug check through `NtRaiseHardError` |
| `!cd <path>` | Change the working directory |
| `!cleantemp` | Delete files directly inside the temp folder |
| `!clipboard` | Read the clipboard |
| `!critproc` | Mark the payload process critical, terminating it bug checks the host |
| `!currentdir` | Print the working directory |
| `!datetime` | Date and time on the host |
| `!dbcheck <path>` | Run `PRAGMA integrity_check` on a SQLite file |
| `!delete <path>` | Delete a file |
| `!dir` | List entries in the working directory |
| `!disabledefender` | Clear Defender exclusions, turn real-time monitoring off, read the state |
| `!disablefirewall` | Turn every firewall profile off through `netsh` |
| `!disabletaskmgr` | Set the Task Manager policy value |
| `!disks` | Capacity and free space per drive |
| `!docker` | `docker ps -a` |
| `!download <path>` | Upload a file from the host |
| `!enabletaskmgr` | Remove the Task Manager policy value |
| `!env` | Dump environment variables |
| `!exec <url>` | Download an executable into the temp folder and start it |
| `!exit` | Remove persistence and exit |
| `!frblo start\|stop` | Rotate the primary display a quarter turn every two seconds |
| `!geolocate` | Geolocate the public IP and link a map |
| `!getcams` | List camera indices |
| `!ghost start\|stop` | Stream one JPEG frame per second until stopped |
| `!grabtokens` | Scan leveldb stores for Discord tokens |
| `!help` | List every command |
| `!idletime` | Idle time in seconds |
| `!imgread <path>` | Upload an image file |
| `!ipconfig` | `ipconfig /all` |
| `!keylog_dump` | Post the keylog buffer and clear it |
| `!keylog_start` | Start the low-level keyboard hook |
| `!keylog_stop` | Unhook and flush the remainder |
| `!kill <session-N\|all>` | Delete one session channel or all of them |
| `!listprocess` | List running processes |
| `!lock` | Lock the workstation |
| `!logoff` | Log the current user off |
| `!message <text>` | Show a message box on the host |
| `!netstat` | Established TCP connections with owning process IDs |
| `!password` | Run the password stealer |
| `!ping <host>` | Four ICMP echoes |
| `!png` | Zip PNG files found under Pictures and Desktop |
| `!ports <host> [ports]` | TCP connect scan, 32 concurrent probes, 500 ms per port, comma separated list |
| `!prockill <name\|pid>` | Kill by exact process name or PID |
| `!restart` | Restart the host |
| `!rootkit` | Load and start the rootkit DLL |
| `!screenshot` | Capture the desktop as JPEG, long edge capped at 1920 |
| `!selectcam <index>` | Select the webcam index |
| `!services` | Service state through `sc query` |
| `!shell <command>` | Run a shell command, 120 second ceiling |
| `!shutdown` | Shut the host down |
| `!startup` | Add the payload to startup |
| `!sysinfo` | Host, user, IP, CPU, RAM, disk, admin flag, PID |
| `!tail <path> [lines]` | Last lines of a file |
| `!txtread <path>` | Upload a text file, 200 KB cap |
| `!uncritproc` | Clear the critical-process flag |
| `!unblock` | Release blocked input |
| `!unrootkit` | Stop and unload the rootkit |
| `!upload <path>` | Write the message attachment to a path on the host |
| `!uploadlink <url> <path>` | Download a URL to a path on the host |
| `!uptime` | Time since boot |
| `!uacbypass` | Attempt a UAC bypass through SilentCleanup |
| `!voice <text>` | Speak text through the default audio device |
| `!volume <0-100>` | Set the default playback volume |
| `!wallpaper` | Set the desktop wallpaper from the message attachment |
| `!webcampic` | Capture a frame from the selected camera |
| `!website <url>` | Open a URL on the host |
| `!wifi` | Saved wireless profiles |
| `!write <text>` | Type text into the focused window |

## Requirements

- Windows 10 or 11 (x64)
- .NET Framework 4.6.1 or later
- A Discord account and a server you control

## Disclaimer

This software is provided for educational and research purposes only. Do not use it to harm
anyone, to access systems you do not own, or for any illegal activity. The author is not
responsible for how this software is used, and accepts no liability for any damage, legal
consequence, or misuse that results from it. If you do not agree with these terms, do not
download or use this software.

## Credits

- Rootkit component: [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit)
- Original project: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0)

## License and upstream

This repository is MIT licensed. See [LICENSE](LICENSE).

Upstream: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0) at commit
`d06ec89c57c7512989ef7d2080d6c5c5638fb470`. That project carries no license, so all rights
remain with its author. The MIT license here covers only the original contributions in this
fork: the dark WinForms builder, the gateway reconnect and close-code handling, the owner-only
command guard, the vendored plugin set with SHA256 pinning, the concurrent port scanner, the
allocation-reduced screen streaming, and the command surface added on top of upstream.

No license is asserted over the upstream code, and none is claimed over the rootkit component,
which keeps its own terms at [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit).
