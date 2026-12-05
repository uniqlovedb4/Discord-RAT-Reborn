# Changelog

All notable changes to this fork are recorded here. Version numbers follow the payload, not the
builder; both projects are versioned together.

## v1.0.0

First stable release. This is the final beta codebase with the version reset to `1.0.0.0` and the
release history renumbered. All entries below are the beta history and now carry `v0.x.x` labels.

- Power-state tracking: `state.dat` stores `channelId|State` with an atomic write, restores an
  `Inactive` channel to green on startup, and keeps a green channel green after a sudden power
  loss.
- Username-based channel naming with `Environment.MachineName` as the fallback, and a sanitised
  connection notice.
- Silent `@everyone` via `allowed_mentions: {"parse": []}`.
- Global rate limiter, per-channel rename throttle, and `retry_after` handling for `429`.
- 74 commands, unchanged.
- Payload and builder versioned `1.0.0.0`.

## v0.8.0

### Power-state tracking

- `state.dat` now stores `channelId|State` instead of a bare id. The three states match the
  channel tags: `Active`, `Suspicious` and `Inactive`.
- The write goes to a temporary file and is swapped into place, so a power loss during the write
  leaves the previous state intact instead of a truncated line.
- Files written by v1.7.0 and earlier hold a bare id and are read as `Active`, which is what those
  versions meant. A file with an unknown state name is discarded and rebuilt on the next start.

### Startup persistence

- The startup path loads the saved state alongside the channel id. A saved `Inactive` state, or a
  channel whose name starts with `⭕`, is renamed to `🟢` immediately, even on a host that still
  looks suspicious.
- A green channel is never demoted to yellow on restart. A sudden power loss cannot run the
  shutdown rename, so the file keeps `Active` and the next launch leaves the green tag alone.
- A yellow channel is kept while the host still looks suspicious and is promoted when the machine
  has been up for more than five minutes, matching the thirty minute in-process promotion.

### Rename rate limits

- New `ChannelRenameThrottle` enforces Discord's two renames per ten minutes per channel budget.
- `RenameSessionChannel` reads `X-RateLimit-Remaining` and `X-RateLimit-Reset-After`, adds a one
  second buffer for the rename bucket, and reads `retry_after` from a `429` body.
- Renames are bounded by a budget. Shutdown uses five seconds so `!exit`, `!shutdown`, `!restart`
  and `!logoff` are never held for the full ten minute window; a throttled rename is logged and
  skipped, and the next launch retries because the channel name is the source of truth.

### Naming and mentions

- The connection notice now shows the sanitised account name, matching the channel tag.
- The notice still sends `allowed_mentions: {"parse": []}`, so the text renders without a ping.

### Documentation

- README gains a `Channel State Tracking` section covering the three tags, the state file format and
  the reboot rules.
- `SECURITY.md` remains the contact point for abuse and vulnerability reports.

### Verification

- Payload, builder and verifier build with `/warnaserror`: 0 warnings, 0 errors.
- Dispatch switch: 74 `case "!` labels, unchanged.
- No payload, verifier or builder was executed for this release.

## v0.7.0

### Presence tracking

- Channel names are built from `Environment.UserName` first, sanitised to alphanumerics, with
  `Environment.MachineName` as the fallback when the account name cleans down to nothing.
  Example: `🟢session-1-JohnDoe`.
- Three states instead of two. Green is a normal live session, yellow is a live session on a host
  that looks like a fresh analysis machine, hollow is a deliberate shutdown.
- Yellow is chosen at creation by `AntiVm.IsSuspiciousEnvironment()`: uptime under five minutes and
  a cursor that did not move across a two second `GetCursorPos` probe. A host that has been up
  longer is never yellow.
- Promotion is automatic. A background task waits thirty minutes and, if the channel is still
  yellow and the session is still the same one, renames it to green. A restart that finds the host
  has been up longer promotes immediately instead of waiting.
- The rename path is shared with the existing offline marker, so a failed PATCH is logged and never
  blocks the session.

### Mentions

- `Send_message` takes an `allowMentions` flag. The connection notice passes false, which adds
  `allowed_mentions: {"parse": []}` to the v9 payload: the text renders, nobody is notified.

### Rate limits

- New `DiscordLimiter` reads `X-RateLimit-Remaining`, `X-RateLimit-Reset-After` and
  `X-RateLimit-Bucket` from every response, parks later requests until the bucket resets, and adds
  a 500 ms buffer so the next call lands after the refill.
- A token-wide ceiling of 50 requests per rolling second is enforced with a timestamp queue. Every
  message, upload, channel create, rename and delete goes through it.
- `429` handling still honours the documented `retry_after` and now adds the same 500 ms buffer.
- Attachment uploads dispose their multipart body; the previous code left the form to the finalizer.

### Legal

- README carries the dual-use disclaimer and a Terms of Service warning, plus a `Rate Limits`
  section that explains the client-side throttling.
- New `SECURITY.md` with an abuse and vulnerability contact: open an issue.

### Verification

- Payload and builder build with `/warnaserror`: 0 warnings, 0 errors.
- Dispatch switch: 74 `case "!` labels, unchanged.
- No payload, verifier or builder was executed for this release.

## v0.6.2


### Removed

- **Payload encryption is gone.** `builder/Crypter.cs` is deleted, its `<Compile Include>` entry is
  out of `builder/builder.csproj`, the Encrypt checkbox and every reference to it are out of
  `builder/Form1.cs` and `builder/Form1.Designer.cs`, the status-strip encryption note is gone, and
  the README section is removed. Payloads are always written as plain patched assemblies.
- The update prompt no longer advertises a wrapper that no longer exists.

### Fixes

- **State file corruption.** `LoadSessionChannel` validates that `state.dat` holds a Discord
  snowflake (digits only). A truncated or hand-edited file is deleted and the next start opens a
  fresh session channel instead of reusing garbage. Read failures take the same path.
- **`!kill session-N` parsing.** The command now extracts the number with `session-(\d+)`, so a
  channel whose name carries the status tag, the machine name or both still resolves.
- **Missing builder asset.** When the latest GitHub release has no `builder.exe` asset, the builder
  shows "Update available, but no builder asset found" in the status strip and keeps running.
- **Bounded shutdown.** `MarkSessionInactive` runs the rename inside a `try/finally` and the
  one-second publish wait inside the `try`; a failed Discord call cannot block `!exit`,
  `!shutdown`, `!restart` or `!logoff`.
- **Anti-VM MAC OUI.** The check only triggers when every live adapter carries a virtual OUI. An
  adapter without a usable MAC breaks the all-virtual rule instead of being skipped. WMI-backed
  checks catch their own exceptions and report no-hit, so a locked-down WMI provider cannot crash
  the gate.
- **`--watchdog` and `!search`.** Neither exists in this fork: `--watchdog` was removed in v1.5.1
  and no `!search` command was carried. Re-verified against `Main` and the dispatch switch; no
  code change was needed.

### Verification

- Payload and builder build with `/warnaserror`: 0 warnings, 0 errors.
- No payload, builder or test binary was executed for this release.

## v0.6.1

### Encoding

- Removed every mojibake sequence from the files this fork owns: README, CHANGELOG, AUDIT, the docs
  folder, the payload, the builder and the verifier. The patterns `a-circumflex + euro + quote` and
  `a-circumflex + dagger` were rewritten as a plain hyphen and an arrow, and the stray replacement
  characters in the verifier output were replaced with a hyphen.
- README and CHANGELOG are saved as UTF-8 without a BOM, and the session channel code block carries
  the real circle characters again instead of their mangled forms.
- Release titles and bodies for v1.5.0, v1.5.1 and v1.6.0 were corrected on GitHub.

### Channel status

- The rename now waits one second after the PATCH succeeds, so Discord has published the new name
  before the process goes away. Before this change the request was sent and the process exited
  immediately, which could beat the gateway.
- `!shutdown`, `!restart` and `!logoff` mark the channel offline before they call `shutdown`. They
  joined `!exit`, which already did.
- A payload that starts and finds its saved channel still tagged offline renames it back to green
  before returning the channel id. That is the recovery path for a host that was brought back up
  after an earlier exit. No new command was added: the dispatch switch is still exactly 74 cases.
- Rename failures are logged and never block the shutdown path.

### Verification

- Payload and builder build with `/warnaserror`: 0 warnings, 0 errors.
- The dispatch switch counts 74 `case "!` labels.
- A repository sweep over every markdown, C# and project file reports zero mojibake sequences and
  zero BOMs in the files this fork owns.
- No payload, verifier or builder was executed for this release.

## v0.6.0


### Session channels

- Channel names carry state and identity: green circle and `session-N-NAME` while the payload runs,
  hollow circle and the same name after `!exit`. Discord caps names at 100 characters, so the
  suffix is trimmed and the tag is kept.
- NAME is `Environment.MachineName` with every character Discord rejects stripped out. A machine
  name under five characters, or one that cleans down to nothing, falls back to
  `Environment.UserName`.
- Existing channels are recognised by the `session-` marker within the first two characters, so a
  reconnect or a relaunch after `!rootkit` finds its own channel and does not open a second one.
- `!kill session-N` resolves by session number when the exact channel name does not match, because
  the name carries a tag and the machine name.
- If the guild refuses the tagged name, creation retries with the plain `session-N` before giving
  up, and a failed creation is reported instead of crashing the gateway loop.

### Connection notification

- One message, posted immediately after the channel is created:
  `@everyone [chain] New session opened session-N | User: <user> | IP: <ip> | Admin: <True/False> | Use !startup to add to startup`.
- The IP is the local IPv4 address from the first adapter that is up, never the public address, so
  the notification needs no external request. With no adapter up the field reads `0.0.0.0`.
- Elevation is read once through `WindowsIdentity` and released with `using`.

### Payload encryption

- New **Encrypt payload (anti-analysis)** checkbox in the builder. The patched assembly is wrapped
  in an AES-256-CBC container with a key generated per build.
- `builder/Crypter.cs` compiles a small loader at build time with the framework's own C# compiler,
  then appends the encrypted assembly, its IV, its length and a magic value to the loader as a
  trailer. Nothing is downloaded and no binary stub is checked in.
- The loader reads its own file, validates the magic, decrypts into memory and calls
  `Assembly.Load` on the result. Nothing is written to disk and the payload never exists as a file.
- Order is fixed: token and guild patching plus metadata spoofing run on the plain assembly, then
  encryption wraps the result. The patch literals are unreachable once the assembly is encrypted.
- If the loader cannot be compiled, the build does not fail. The payload is saved unencrypted and
  the status strip says why.

### Polish

- Channel delete disposes its response instead of dropping it, so the connection returns to the
  pool without waiting for a finalizer.
- `!listprocess` disposes every `Process` object it enumerates; the handles no longer accumulate on
  a payload that runs for days.
- `getip` returns `unknown` on a network failure instead of throwing, and disposes its response.
- The unauthorized command warning is plain text; the previous build emitted a mangled emoji.
- Both binaries are versioned `1.6.0.0`.

### Verification

- Payload, builder and verifier build with `/warnaserror`: 0 warnings, 0 errors.
- The dispatch switch counts 74 `case "!` labels.
- The wrapper was exercised directly: `Crypter.Apply` produced a valid PE whose trailer carries the
  magic and length, whose stub loads as an assembly named `stub` with entry point `Stub.Main`, and
  whose body contains no readable payload strings.
- No payload, verifier or builder was executed for this release.

## v0.5.1


Stability revert. The v1.5.0 command expansion is out; the sandbox gate and the builder upgrades
stay.

### Reverted

- **The 63 new commands are gone.** `Discord rat/CommandsExtra.cs` is deleted, its
  `<Compile Include>` entry is removed from `Discord rat.csproj`, and the 63 `case "!..."`
  labels are out of the dispatch switch in `Program.cs`. The switch is back to the 74 commands
  that shipped in v1.4.0.
- **`--watchdog` is out of `Main`.** The branch and the relaunch it drove were part of the same
  change set.
- **`helpmenu` is back to the 74-command text.**
- **The verifier is back to 74 specs.** `tests/CommandVerifier/Commands.cs` no longer carries the
  63 additions, and the fixture files and `{imageurl}` placeholder those specs needed are gone from
  `tests/CommandVerifier/Program.cs`.
- The v1.5.0 command set is preserved in the `v1.5.0` tag and in the commit history. It is not part
  of this release and is not recommended for production.

### Retained

- **Sandbox evasion.** `AntiVm.IsSandbox` and every check behind it are unchanged: sandbox account
  and host names, guest tools, the working directories Cuckoo and friends mount, an all-virtual MAC
  set, and the short-uptime plus still-cursor pair. The combined VM/sandbox verdict in `Main` still
  runs before the gateway opens and still exits `0` silently on a hit.
- **Builder auto-updater.** `builder/Updater.cs` is unchanged: GitHub latest-release check,
  four-component version comparison, download to temp and a generated batch swap after the builder
  exits. The **Update to vX.Y.Z** button, **Test Token**, the status strip and the 450x500 layout are
  all unchanged from v1.5.0.
- Both binaries are versioned `1.5.1.0`.

### Verification

- Payload, builder and verifier all build with `/warnaserror`: 0 warnings, 0 errors.
- The dispatch switch counts 74 `case "!` labels.
- `Main` still calls `AntiVm.IsVirtualized` and `AntiVm.IsSandbox`.
- No payload, verifier or builder was executed for this release; it is a source and documentation
  change only.

## v0.5.0

> **Superseded by v1.5.1.** The command expansion described below was reverted. The sandbox gate
> and the builder upgrades were kept.

### Commands

Sixty-three new handlers, taking the dispatch surface from 74 to 137 cases. They live in
`Discord rat/CommandsExtra.cs` as a second half of the `Program` partial class, so the dispatch
switch in `Program.cs` stays readable and every handler reaches the same `Send_message`,
`SendText` and `IsAdmin` helpers the original commands use.

- **System control.** `!whoami` (account, SID, elevation, integrity level, token privileges through
  `whoami /priv`), `!killall`, `!installed`, `!sleep`, `!rmstartup`, `!disablereg` / `!enablereg`,
  `!startupstatus`, `!startuplist`, `!cleanlogs`, `!protect`, `!hideprocess`, `!watchdog`,
  `!open` / `!openfile`, `!rdp`.
- **File management.** `!copy`, `!move`, `!rename`, `!mkdir`, `!search`, `!hidefile` /
  `!unhidefile`, `!attrib`.
- **Capture.** `!screenshare`, `!record`, `!setclipboard`, `!clipboardmon`, `!recentfiles`, `!usb`,
  `!browsers`.
- **Interaction.** `!fakeerror`, `!popup`, `!msgspam`, `!volumeup` / `!volumedown`, `!mute`,
  `!monitors_off`, `!showimage`, `!jumpscare`, `!rickroll`, `!minimiseall`, `!desktoptext`,
  `!blackscreen`, `!shake`, `!spamkeys`, `!blocksite` / `!unblocksite`, `!hidetaskbar` /
  `!showtaskbar`, `!hidedesktop` / `!showdesktop`, `!swap_mouse` / `!unswap_mouse`, `!cdrom`,
  `!beep`, `!cursor`, `!freeze`, `!invert`.
- **Network.** `!wifilist`, `!wifipasswords`, `!arp`, `!dns`.

Every loop over outside data is bounded: `!killall` 64 processes, `!search` depth 6 / 100 hits /
30 seconds, `!screenshare` 30 frames, `!record` 30 seconds, `!clipboardmon` 60 seconds and 20
entries, `!popup` and `!msgspam` 20 boxes, `!wifipasswords` 20 profiles, `!cleanlogs` ten logs,
`!installed` 300 entries. The caps protect the channel from the upload bucket and the host from a
command that never returns.

### Sandbox gate

- `AntiVm.IsSandbox` runs after the hypervisor checks and covers the bare-metal farms: sandbox
  account names, sandbox host names, guest tools and supervisors (`vmtoolsd`, `vboxservice`,
  `qemu-ga`, `xenservice`, `prl_tools`, `sandboxie`), the working directories Cuckoo and friends
  mount (`C:\agent\`, `C:\sandbox\`, `C:\cuckoo\`, `C:\analysis\`) and a machine whose live
  adapters all carry a virtual OUI.
- Strong hits are fatal alone. The two weak signals — uptime under five minutes and a cursor that
  did not move for two seconds — are fatal only together, because either one alone kills the
  payload on a freshly booted real desktop. The mouse probe runs only when the uptime is short.
- Every check is exception-safe: a locked-down WMI or input API counts as no-hit, never as a
  crash. A hit exits `0` with no console, no file and no network. `RAT_ALLOW_VM=1` and the builder
  checkbox bypass both gates and log the reason once to `%APPDATA%\Microsoft\Windows\rat.log`.
- The MAC check was tightened after a false positive: VMware Workstation installs host-only
  adapters on physical desktops, so a single virtual adapter proves nothing. The rule is now
  every live adapter virtual, which is what an analysis VM actually looks like. The
  `C:\Program Files\VMware\` path check was removed for the same reason.

### Watchdog

- `!watchdog` spawns a detached copy of the payload with `--watchdog <pid>`. `Main` handles that
  argument before the elevation probe, waits on the watched process handle, then relaunches once.
  One level only: a crash loop is the operator's call, not an infinite fork.

### Builder

- **Auto-updater.** `builder/Updater.cs` reads the latest release from the GitHub API, parses it
  with `JavaScriptSerializer`, compares tags with both sides padded to four components so `1.5.0`
  and `1.5.0.0` compare equal, and returns only when the remote is strictly newer. A newer release
  shows **Update to vX.Y.Z** in the status strip. Windows holds a share lock on a running image, so
  `Apply` downloads to the temp folder and hands the swap to a generated batch file that waits for
  the pid (30 tries, one second apart), copies over the executable, restarts it and deletes itself.
  Every failure path returns null or false: a builder that refuses to start because GitHub is
  unreachable is worse than one that starts a version behind.
- **Test Token.** `btnTestToken` calls `GET /users/@me` with the pasted token and reports the bot
  name on `200`, `Invalid token.` on `401`, and the status code otherwise. The button is disabled
  while a build runs.
- **Guild validation.** 17-20 digit snowflakes, checked by `IsSnowflake` rather than by length
  alone.
- **Status strip.** `lblStatus` is now a `ToolStripStatusLabel` inside a `StatusStrip`, with
  `btnUpdate` right-aligned and hidden until a newer release is found. The window stays 450x500.
- Both binaries are versioned `1.5.0.0`.

### Verification

- `tests/CommandVerifier/Commands.cs` carries a spec for all 137 cases. The read-only additions run
  in the main pass; everything that changes state or drives the desktop is marked `Interactive` and
  runs one at a time through `--only`, so a full pass cannot fight itself.
- `Updater.IsNewer` was checked directly by reflection: `v1.5.0`, `1.5.0` and `v1.5.0.0` compare
  equal to `1.5.0.0`; `v1.5.1`, `v1.6` and `v2.0.0` are newer; `v1.4.9`, `junk`, `v` and the empty
  string are not.
- `AntiVm.IsSandbox` was checked by reflection on the build host and reports no hits, so the gate
  does not fire on an ordinary desktop.

## v0.4.0

### Builder UI

- Rebuilt to a standard Windows layout: fixed 450x500 window, Segoe UI 9pt, white background,
  default group box borders, one action button. The previous dark theme with a red action button is
  gone; nothing is custom-drawn.
- Three groups: **Connection** (bot token, show token, guild id), **Payload** (output name, spoof
  checkbox, randomize button, VM bypass) and **Version resource** (the seven metadata fields).
- The metadata group is disabled until **Spoof file metadata** is ticked, so an ignored field is
  visible as ignored rather than silently discarded.
- The output name field drives the `SaveFileDialog` default and the `OriginalFilename` value. The
  name is sanitised: directory parts and invalid characters are stripped, `.exe` is appended when
  missing.

### Metadata spoofing

- New `builder/VersionInfo.cs` replaces the payload's `RT_VERSION` resource with a
  `VS_VERSIONINFO` tree built from the seven form fields: `FileDescription`, `ProductName`,
  `CompanyName`, `LegalCopyright`, `OriginalFilename`, `FileVersion`, `ProductVersion`.
- The rewrite goes through `BeginUpdateResource` / `UpdateResource` / `EndUpdateResource`, so the
  resource section is rebuilt by Windows and the rest of the image is untouched. No PE header
  parser, no NuGet dependency.
- The replacement targets the language block the stub actually carries, discovered with
  `EnumResourceLanguages` on a data-only load. A managed build emits one language-neutral block;
  writing a fresh en-US block instead would leave the original in front of it, and every reader
  would keep showing the old strings.
- The numeric versions are also written into the `VS_FIXEDFILEINFO` block, so the properties sheet
  and the resource agree.
- **Randomize Metadata** fills the fields from small pools of real Microsoft values and matches
  `OriginalFilename` to the output name. Every field stays editable.

### Build pipeline

- The patch and the resource rewrite run on a temporary copy, and the result is copied to the
  chosen path only after both succeed. A failed build leaves nothing at the destination and deletes
  the temporary file.
- `dnlib` is embedded in `builder.exe` and resolved through `AppDomain.AssemblyResolve`, so the
  release is one executable with no loose dependency.
- Both binaries report version `1.4.0.0`.

### Releases

- `builder.exe` and `DiscordRAT.exe` are attached to the v1.4.0 release. The source-only policy
  that held through v1.3.0 is replaced: pre-compiled binaries are published again.
- Neither binary carries a token or a guild id; `settings.cs` stays empty in source and the
  released stub is the unpatched build.

### Known limits

- The version rewrite is a static-indicator removal, not a signature. The file stays unsigned, and
  the metadata does not affect behaviour, imports or the anti-VM gate.
- Metadata spoofing was verified by reading the fields back with `FileVersionInfo` after a build;
  the shell properties sheet was not opened by hand for every field combination.

## v0.3.0

### Gateway

- IDENTIFY used `intents = 32767`, which is every non-privileged bit and no `MESSAGE_CONTENT`.
  Discord therefore delivered every command event with empty content, so no command could run on
  a guild the bot had not been granted message access on. The A/B evidence is in `AUDIT.md`:
  the same marker arrived empty with 32767 and complete (41 characters) with 33281. The intent is
  now `33281` (`GUILDS | GUILD_MESSAGES | DIRECT_MESSAGES | MESSAGE_CONTENT`).
- `CreateHostingChannel` created a fresh `session-N` on every start, so the copy `!rootkit`
  relaunches came up on a different channel and the operator's channel went silent. The channel
  id is now written to `%APPDATA%\Microsoft\Windows\state.dat` and reused when it still exists in
  the guild.

### Anti-VM gate

- New `Discord rat/AntiVm.cs`, ported from the anti-virtualization module of
  `AdvDebug/AntiCrack-DotNet` (MIT). Ten checks: CPUID hypervisor bit, CPUID signature, WMI
  manufacturer/model, WMI BIOS, MAC OUI, guest registry keys, guest processes, guest driver files,
  RDTSC timing (present but never a trigger) and a GPU secondary.
- Verdict: two or more primary hits, or one primary hit plus the GPU check.
- `Program.Main` runs the gate before anything else. On a hit with no override the process calls
  `Environment.Exit(0)`: no console output, no file, no network.
- `RAT_ALLOW_VM=1` (exact string, one value) or the builder's **Allow VM (testing only)** box
  allows the run and appends the reason to `%APPDATA%\Microsoft\Windows\rat.log`.
- CPUID needs a native shim because net461 has no managed CPUID. `native/cpuid_x64.c` and
  `native/cpuid_x86.c` export `NativeCpuid` over `__cpuidex`; CI compiles them with `cl.exe`, the
  csproj embeds the result as `cpuid.dll`, and the gate extracts it to `%TEMP%` on first call.
  Without a local C++ toolset the `CPUID_NATIVE` constant is undefined and the gate runs the
  remaining eight checks — the documented Option B fallback.

### Builder

- New **Allow VM (testing only)** checkbox. `Patch` now rewrites three `settings` literals instead
  of two; the third bakes `AllowVm` as `"1"` or empty.

### Debug output

- All 13 `Console.WriteLine` calls in the payload moved behind `Program.Log()`, which is compiled
  out of Release. A payload that prints its gateway traffic to a console window is visible to the
  host.

### Elevation probe

- `!uacbypass` reported only "Command executed!" from the parent, which proves a task was created,
  not that the child was elevated. The `windir` injection now appends
  `--elevation-probe <channel>`; the elevated child posts its own `IsUserAnAdmin()` result
  (`uacbypass: elevated=True/False`).

### Live verification harness

- New `tests/CommandVerifier`: .NET Framework 4.6.1 console app using the same transport as the
  payload (raw `ClientWebSocket` for the gateway, `HttpClient` for REST, no Discord.Net). It finds
  the bot's `session-N` channel, posts each of the 74 commands as the owner account, waits for the
  bot's reply on the gateway stream, and writes a JSON report.
- Per-command proof, not just a non-empty reply: attachment magic bytes for PNG/JPEG/WAV/ZIP,
  `!cd` cross-checked against `!currentdir`, `!startup` cross-checked against the `HKCU` Run key,
  `!volume` cross-checked against the Core Audio scalar, `!sysinfo` cross-checked against the local
  machine name, CPU and RAM, `!prockill` against a real notepad pid, `!delete` and `!upload`
  against the filesystem, `!ghost` and `!frblo` against frame counts and a stop.
- Stub detector: `done`, `ok`, `success`, `command executed`, `not implemented` and `TODO` mark a
  command `STUB` rather than `PASS`.
- `RAT_VERIFY=1` lets the verifier drive a payload with the bot token alone: the payload accepts a
  bot-authored command and skips the owner check. The verifier injects the variable into the child
  process environment through `--launch`, prints `RAT_VERIFY(child)=1 RAT_VERIFY(parent)=1`, and
  ignores its own posts by consuming the created message id. Dev-only; never set it on a deployed
  build, because any bot-authored message in the session channel would then be accepted.
- `--only <command>` runs one command, `--list` prints the plan. Terminal commands (`!kill`,
  `!exit`, `!shutdown`, `!restart`, `!logoff`, `!bluescreen`) and the interactive locks (`!lock`,
  `!block`, `!unblock`) are excluded from the main pass by set, not by name.
- New `tests/AntiVmTests`: reads `HypervisorPresent` from WMI and requires the gate to agree with
  it, so a bare-metal runner fails if the gate flags it and a hypervisor runner fails if it does
  not.

### CI

- The workflow compiles the CPUID shim for x64 and x86 with `cl.exe` before the payload build,
  builds the command verifier and the anti-VM tests, runs the tests, and asserts that `cpuid.dll`
  is embedded next to the five plugins.

### Documentation

- `AUDIT.md`: full anti-VM check table, verdict logic, the three false positives found on a
  physical box and how they were narrowed, the timing-check removal, the Option B fallback and the
  known bypasses. Live verification section records the two payload bugs this pass found.
- `docs/LIVE-VERIFICATION.md`: what ran, what did not, the evidence for each, and the exact steps
  to finish the pass.
- `docs/TROUBLESHOOTING.md`: nine new rows for the intent fix, the anti-VM gate, `state.dat` and
  the elevated-only commands.

### Known limits

- The 74-command live pass did not complete: `!sysinfo` passed in bot-token mode
  (`RAT_VERIFY=1`), and the operator aborted the remaining 73 commands to protect the bare-metal
  host. The elevated pass and the anti-VM VM cases were not run either. No `PASS` is claimed for
  any command that was not observed; `docs/LIVE-VERIFICATION.md` lists them and records the seven
  destructive commands skipped on purpose.
- The two CPUID checks were not exercised locally: no C++ toolset on the build box, so the local
  build ran Option B.

## v0.2.0

### Plugin host

- The five plugin assemblies are now embedded resources of the payload. `PluginBaseUrl`,
  `dll_url_holder` and the GitHub raw fetch are gone, so renaming, privatising or deleting the
  repository no longer breaks `!password`, `!grabtokens`, `!getcams`, `!selectcam`, `!webcampic`,
  `!rootkit` and `!unrootkit`.
- `EnsurePlugin` reads each plugin from `Assembly.GetManifestResourceStream` and passes it through
  `VerifyPlugin` before `Assembly.Load`. A missing resource reports
  `plugin \`x\` is not embedded in this build` instead of a 404 traceback.
- A hash mismatch now reports the full expected and actual digests, not a 16-character prefix.
- Payload size goes from 143 KB to 6.9 MB. The smaller figure was only possible because the
  plugins were remote.

### Builder

- `button1_Click` opens a `SaveFileDialog` instead of writing `Client-built.exe` beside the
  builder. Cancel writes nothing; OK writes only the chosen path. The builder no longer launches
  the payload after building.
- A new `outputLabel` under the status line shows the path that was written, so the operator can
  see where the file went without reading the status text.

### Plugin integrity

- `AUDIT.md` carries a table of all five plugin SHA256 digests, sizes and embedded resource
  names, plus the re-vendor procedure.
- `scripts/update_hashes.py` regenerates the `dll_hash_holder` body and prints it for pasting. It
  never edits `Program.cs`, so a wrong file cannot silently rewrite the guard.

### Commands

- Command parity is now measured, not claimed: 74 `case` labels in the dispatch switch against 74
  rows in the README table, set difference empty in both directions.
- `!uacbypass` help text said `slui` and named `windir`; the handler uses the SilentCleanup
  scheduled task. Text corrected.
- `!prockill` help text said `!kill process`; the syntax is `!prockill <name|pid>`. Text corrected.
- `!unrootkit`'s catch block appended `Command executed!` after `Error removing rootkit!`, so a
  failed removal reported success. The success line is gone from the failure path.
- Stub verdicts for `!prockill`, `!kill`, `!volume`, `!uacbypass`, `!disabledefender`, `!rootkit`,
  `!unrootkit` and `!audio` are recorded in `AUDIT.md` with the evidence for each. None of them is
  a stub.

### Documentation

- `docs/DEPLOYMENT.md`: prerequisites, payload build, builder build, deployment to a target, and
  the Discord setup including the `MESSAGE_CONTENT` requirement.
- `docs/TROUBLESHOOTING.md`: 38 rows across build, gateway and auth, plugins, and persistence.
- `SECURITY.md`: source-only statement and the abuse contact route.
- `README.md` gained the `MESSAGE_CONTENT` line in the setup steps, a source-only policy
  paragraph, and a "License and upstream" section.
- `LICENSE`: MIT for the original contributions in this fork, with the upstream
  `moom825/Discord-RAT-2.0` at commit `d06ec89c57c7512989ef7d2080d6c5c5638fb470` explicitly left
  unlicensed.

### Repository

- Repository is private and source-only. Every release asset was deleted from `v1.0`, `v1.0.1`,
  `v1.0.2` and `v1.1`; tags and source tarballs remain.
- `.gitignore` covers `bin/`, `obj/`, `dist/`, `build/`, `*.pdb`, `*.zip`, `*.exe` and `*.dll`,
  with negations for the vendored plugins under `Discord rat/Resources/` and the dnlib reference
  under `Discord rat/packages/`.
- `.github/workflows/build.yml` builds both projects on `windows-latest` with `/warnaserror`,
  asserts that all five plugins are embedded in the output, and uploads the pair as workflow
  artifacts. It does not run the payload and does not contact Discord.

### Known limits

- `!volume 50` and the `!rootkit` masquerade were not observed end to end: the first needs an
  audio endpoint on a test box, the second needs an elevated session outside a VM snapshot.
- `!prockill` with a name that matches no process was verified by reading the exact-match path,
  not by running it against a live target.
