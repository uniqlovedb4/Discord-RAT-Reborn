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

## Quick start

1. Create a Discord application and bot in the [Developer Portal](https://discord.com/developers/applications); reset the token and enable **Message Content Intent**.
2. Create a private Discord server, clear all `@everyone` permissions, and give yourself a role with **Administrator**.
3. Invite the bot with **Administrator** permission and assign it a role on the server.
4. Download `builder.exe` and `Discord.rat.exe` (the payload stub) from [Releases](https://github.com/uniqlovedb4/Discord-RAT-by-uniq/releases/latest).
5. Put both files in the same folder; run `builder.exe`.
6. Paste the bot token and the guild (server) ID; click **Build**.
7. Run `Client-built.exe` on the target machine.
8. A `session-N` channel appears in the server. Type `!help` there.

## 1. Create the private Discord bot

### 1.1 Open the Developer Portal

Go to https://discord.com/developers/applications and sign in with the Discord account
that will own the bot.

### 1.2 Create the application

1. Click **New Application** (top right).
2. Enter a name. This is the application name, not the bot username — you can change the
   bot username separately in step 1.4.
3. Tick the Developer Terms of Service box.
4. Click **Create**.

You land on the **General Information** page. Copy the **Application ID** — this is the
`CLIENT_ID` you need for the invite link in section 3. It is an 18-20 digit number.

### 1.3 Add the bot user

1. Click **Bot** in the left sidebar.
2. Click **Add Bot** → **Yes, do it!**

This is irreversible — an application cannot lose its bot user once added. If you make a
mistake, delete the whole application and start over.

### 1.4 Set the bot username and avatar

On the **Bot** page:

1. Set **Username** to whatever you want the bot to appear as in the server. 2-32
   characters, cannot contain `discord`, `clyde`, `everyone`, or `here`.
2. Upload an avatar if you want one. Optional — the application icon is used if you skip
   this.

### 1.5 Get the bot token

1. Still on the **Bot** page, find the **Token** section.
2. Click **Reset Token** → confirm.
3. Click **Copy** immediately. The token is shown exactly once.

The token looks like `MTExxxxxxxxxxxxxxxxxxx.Xxxxxx.xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx`.

Store it in a password manager or a `.env` file. Do not paste it into a chat, a screenshot,
or a commit. If it leaks, anyone can control the bot — reset it immediately from the same
button.

### 1.6 Disable Public Bot (timing matters)

Still on the **Bot** page, find the **Public Bot** toggle.

- **Leave it ON for now.** Discord will not generate a default install link for a private
  application. If you turn it OFF before the bot is in the server, the **Installation**
  tab throws `Private application cannot have a default authorization link` and you have
  to build the invite URL by hand from the OAuth2 URL Generator.
- **Turn it OFF after section 3**, once the bot is already in the server. This prevents
  anyone else from inviting the bot to their own server.

### 1.7 Enable the Message Content intent

1. On the **Bot** page, scroll to **Privileged Gateway Intents**.
2. Toggle **MESSAGE CONTENT INTENT** to ON.
3. Leave **Presence Intent** and **Server Members Intent** OFF — this tool does not use
   them.
4. Click **Save Changes**.

Without Message Content, the bot connects, appears online, creates `session-N`, and then
ignores every command because the message body arrives empty. There is no error — the
commands just do nothing. This is the single most common setup failure.

## 2. Create the private C2 server

### 2.1 Create the server

1. In the Discord client, click the **+** at the bottom of the server list.
2. Choose **Create My Own** → **For me and my friends**.
3. Name the server. The name is visible only to members — this server is never listed
   publicly.
4. Click **Create**.

### 2.2 Clear every permission from @everyone

1. Right-click the server name → **Server Settings** → **Roles**.
2. Select the default **@everyone** role.
3. Scroll to the bottom of the permissions list.
4. Click **Clear Role Permissions**. Every checkbox turns off.
5. Click **Save Changes**.

This is the step that makes the server private. Any account that joins later has zero
permissions until you give it a role — and you will not invite anyone.

> On the mobile client there is no **Clear Role Permissions** button. Uncheck every box
> manually and save.

### 2.3 Create the owner role

1. Still in **Server Settings** → **Roles**, click the **+** at the top of the role list.
2. Name it `owner`.
3. Toggle **Administrator** ON. Everything else stays off.
4. Set the role colour to whatever you want — cosmetic only.
5. Click **Save Changes**.

### 2.4 Create the bot role

1. Click the **+** again.
2. Name it `bot`.
3. Toggle these permissions ON:
   - **View Channels**
   - **Send Messages**
   - **Attach Files**
   - **Read Message History**
   - **Embed Links**
   - **Manage Channels** — required, the bot creates and deletes `session-N` channels
4. Leave **Administrator** OFF unless you want the bot to have it. The six permissions above
   are sufficient for every command in the tool. Administrator is only needed if you intend
   to run commands that modify system policy through the bot's own account — they do not,
   the payload runs the commands, not the bot.
5. Click **Save Changes**.

Role order matters. Drag `bot` **below** `owner` in the role list. A bot cannot manage a
role that sits at or above its own highest role.

### 2.5 Assign the roles

1. **Server Settings** → **Members**.
2. Find your account. Click **+** → assign `owner`.
3. The bot does not join until section 3. Assign the `bot` role to it after it joins.

### 2.6 Remove the public invite

1. **Server Settings** → **Invites**.
2. Delete every invite in the list.
3. Go to the default channel → right-click → **Edit Channel** → **Permissions** →
   remove the `@everyone` entry if one exists.

There is now no way into the server except an invite you create and hand out. You will not
create one.

## 3. Invite the bot to the server

### 3.1 Generate the invite URL

1. Developer Portal → your application → **OAuth2** → **URL Generator**.
2. Under **Scopes**, tick `bot`.
3. Under **Bot Permissions**, tick:
   - View Channels
   - Send Messages
   - Attach Files
   - Read Message History
   - Embed Links
   - Manage Channels
4. Scroll down. The generated URL looks like:
   `https://discord.com/oauth2/authorize?client_id=YOUR_APP_ID&permissions=...&scope=bot`

### 3.2 Authorize the bot

1. Paste the URL into your browser.
2. Select the server from section 2.
3. Click **Authorize**.
4. Complete the captcha if Discord asks.

The bot appears in the member list, offline.

### 3.3 Assign the bot role

1. **Server Settings** → **Members**.
2. Find the bot → **+** → assign `bot`.
3. Confirm the `bot` role sits below `owner` in **Roles**.

### 3.4 Turn off Public Bot

Now that the bot is in the server, go back to Developer Portal → **Bot** → **Public Bot** →
OFF → **Save Changes**.

Nobody else can invite the bot. You already have it. If you ever need to re-invite it, turn
Public Bot back ON, use the OAuth2 link, then OFF again.

## 4. Verify the server is locked down

Before building the payload, confirm three things:

1. **Member list** — right-click the server → **Members**. Only your account and the bot
   should be present. If anyone else is there, remove them.
2. **@everyone has zero permissions** — **Server Settings** → **Roles** → `@everyone`. Every
   checkbox is off, including **View Channels**.
3. **No active invites** — **Server Settings** → **Invites**. Empty list.

If all three pass, the server is a private C2 channel. Anyone who is not you and does not
have the bot token cannot see it, join it, or read a single message.

## 5. Build the payload

### 5.1 Download the release

Download `builder.exe` and the payload stub `Discord.rat.exe` from the release linked in
step 4 of the Quick start.

Put both files in the same folder.

### 5.2 Run the builder

Double-click `builder.exe`. The window has two fields and a **Build** button.

### 5.3 Paste the token

Paste the bot token from section 1.5 into the **Bot token** field.

### 5.4 Paste the guild ID

In Discord, enable **Developer Mode** if it is not already on:
**User Settings** → **Advanced** → **Developer Mode** → ON.

Right-click the server icon → **Copy Server ID**. Paste it into the **Guild id** field.

The guild ID is an 18-20 digit number. The builder validates the length and refuses to
build if it is wrong.

### 5.5 Build

Click **Build**. The builder reads the stub, rewrites the two settings literals, and writes
`Client-built.exe` beside `builder.exe`.

## 6. Deploy and use

1. Move `Client-built.exe` to the target machine and run it.
2. The payload connects to Discord, creates a `session-N` channel in the server, and posts
   the session number there.
3. Open that channel and type `!help`. The command list comes back.
4. Type `!sysinfo` to confirm the round trip.
5. Every command runs on that machine. Commands typed in any other channel are ignored.

If the channel never appears, the most likely cause is **Message Content Intent** is off
(section 1.7). The bot will be online and silent. Turn the intent on, save, restart the
payload.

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

## Credits

- Rootkit component: [bytecode77/r77-rootkit](https://github.com/bytecode77/r77-rootkit)
- Original project: [moom825/Discord-RAT-2.0](https://github.com/moom825/Discord-RAT-2.0)
