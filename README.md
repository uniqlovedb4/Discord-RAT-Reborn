# Discord RAT by uniq

Discord Remote Administration Tool fully written in C#. Fork of
[moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0) with a dark builder,
cleaned-up source, and additional post-exploitation modules. Output payload size ~140 KB.

## Disclaimer

This software is provided for educational and research purposes only. Do not use it to harm
anyone, to access systems you do not own, or for any illegal activity. The author is not
responsible for how this software is used, and accepts no liability for any damage, legal
consequence, or misuse that results from it. If you do not agree with these terms, do not
download or use this software.

## Credits

- Rootkit component: [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit)
- Original project: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0)

## Setup

1. Download the latest release from
   [Releases](https://github.com/uniqlovedb4/Discord-RAT-by-uniq/releases/latest).
2. Register a bot in the [Discord Developer Portal](https://discord.com/developers/applications).
   Enable the **Message Content** privileged intent.
3. Invite the bot to a server you control. The bot needs **Administrator** permission.
4. Run `builder.exe`.
5. Paste the bot token into the **Bot Token** field.
6. Paste the server (guild) ID into the **Guild ID** field.
7. Click **Build**. `Client-built.exe` is written beside `builder.exe`.
8. Run `Client-built.exe` on the target machine. It creates a `session-N` channel in your
   server and posts the session number there.
9. Type commands in that channel.

## Requirements

- Windows 10 or 11 (x64)
- .NET Framework 4.6.1 or later
- A Discord account and a server you control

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
| `!ports <host> [ports]` | TCP connect scan, 0.5 s per port, comma separated list |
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
