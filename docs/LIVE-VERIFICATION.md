# Live verification - v1.8.0

Status: **static verification only. No payload, verifier or builder was executed.**

v1.8.0 changes the state file format and the rename path, so the command surface is unchanged but
startup and shutdown behave differently. There is no live pass to record:

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Builder builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Verifier builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Dispatch surface | pass | 74 `case "!` labels in `Program.cs` |
| Verifier spec coverage | pass | 74 `CommandSpec` entries in `Commands.cs` |
| State file format | pass | `state.dat` written as `id` plus `State`; a legacy bare id reads as `Active` |
| Atomic state write | pass | temp file then `File.Replace` or `File.Move` |
| Inactive recovery | pass | a saved `Inactive` state or a `⭕` name is renamed to `🟢` on startup |
| Green stability | pass | a green name maps to `Active` before the suspicious check, so it is not demoted |
| Rename throttle | pass | `ChannelRenameThrottle` allows two renames per ten minutes per channel |
| Rename 429 | pass | `RenameSessionChannel` reads `retry_after`, adds one second, logs and retries |
| Shutdown budget | pass | `MarkSessionInactive` caps the rename wait at five seconds |
| Notice naming | pass | the connection message formats `SessionDisplayName()` |
| Mention suppression | pass | `Send_message(..., false)` still adds `allowed_mentions: {"parse": []}` |
| Live command pass | **not run** | no valid bot token; the token in the tree answers `401 Unauthorized` |

The next live pass needs a fresh token. Run `CommandVerifier --launch <payload>` with
`RAT_VERIFY=1` on a test host, then record the output below this entry.

---
# Live verification - v1.7.0


Status: **static verification only. No payload, verifier or builder was executed.**

v1.7.0 changes channel naming, adds a suspicious state and a rate limiter, so the command surface
is untouched but the startup path changed. There is no live pass to record:

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Builder builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Verifier builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Dispatch surface | pass | 74 `case "!` labels in `Program.cs` |
| Verifier spec coverage | pass | 74 `CommandSpec` entries in `Commands.cs` |
| Username naming | pass | `SessionDisplayName` reads `Environment.UserName` first, falls back to `Environment.MachineName` |
| Suspicious environment | pass | `AntiVm.IsSuspiciousEnvironment` requires uptime under five minutes and a still cursor |
| Yellow state | pass | `SessionState.Suspicious` selects the yellow tag at creation and on a reuse |
| Auto promotion | pass | `PromoteSuspiciousSession` waits 30 minutes and renames only while the state is still Suspicious |
| Mention suppression | pass | `Send_message(..., false)` adds `allowed_mentions: {"parse": []}` |
| Rate limiter | pass | `DiscordLimiter` wraps every Discord REST call in `Program.cs` |
| Live command pass | **not run** | no valid bot token; the token in the tree answers `401 Unauthorized` |

The next live pass needs a fresh token. Run `CommandVerifier --launch <payload>` with
`RAT_VERIFY=1` on a test host, then record the output below this entry.

---
# Live verification - v1.5.1


Status: **static verification only. No payload, verifier or builder was executed.**

v1.5.1 is a source and documentation revert, so there is no command pass to record:

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Builder builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Verifier builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Dispatch surface | pass | 74 `case "!` labels in `Program.cs` |
| Verifier spec coverage | pass | 74 `CommandSpec` entries in `Commands.cs` |
| Sandbox gate retained | pass | `Main` still calls `AntiVm.IsVirtualized` and `AntiVm.IsSandbox` |
| Builder updater retained | pass | `builder/Updater.cs` present, compiled into `builder.exe` |
| `CommandsExtra.cs` | removed | file deleted, `<Compile Include>` entry gone |
| `--watchdog` | removed | no reference left in `Program.cs` |

The last live command pass on a real bot and a real machine was recorded for v1.3.0 further down.
Nothing in this release changes a handler that pass exercised.

---
# Live verification - v1.5.0

Status: **static verification only. No live pass was run for this version.**

The v1.5.0 build was verified by compilation and by reflection, not by a live command pass:

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Builder builds | pass | `dotnet build ... /warnaserror` -> 0 warnings, 0 errors |
| Dispatch surface | pass | 137 `case "!` labels in `Program.cs` |
| Verifier spec coverage | pass | `CommandVerifier --list` prints 137 specs, 6 of them terminal |
| `Updater.IsNewer` | pass | `v1.5.0` / `1.5.0` / `v1.5.0.0` not newer than `1.5.0.0`; `v1.5.1` / `v1.6` / `v2.0.0` newer; `v1.4.9` / `junk` / `v` / empty not |
| `AntiVm.IsSandbox` | pass | reflection on the build host: `SandboxHits` empty, `IsSandbox=False` |
| `AntiVm.IsVirtualized` | pass | reflection on the build host: `False` |
| Builder UI | pass | screenshot: Test Token at 306,21; status strip shows `Ready`; window 450x500 |
| Live command pass | **not run** | the bot token in use was reset before the pass; Discord answered `401 Unauthorized` on `/users/@me` |

The live pass needs a working bot token. Run `CommandVerifier --launch <payload>` with
`DISCORD_TOKEN` and `GUILD_ID` set once one is available; the read-only additions run in the
main pass and every state-changing addition is marked `Interactive`, so a full pass needs
`--only` per command for those.

---
# Live verification — v1.3.0

Status: **1 command passed (bot-token mode), 73 commands skipped (operator aborted to protect
bare-metal host).**

This file records exactly what was observed on a real bot and a real machine, and what was not. No
row is marked PASS unless the bot produced the response that the `proof` column describes.

## Environment

| Item | Value |
|---|---|
| Machine | HP EliteBook 840 G6, Intel i5-8365U |
| Hypervisor present | `False` (bare metal, the correct box for the anti-VM gate) |
| Elevated | No for the pass that ran |
| Payload build | .NET Framework 4.6.1, Release, `/warnaserror`, 8 of 10 VM checks (no local `cl.exe`, so `CPUID_NATIVE` was not defined) |
| Bot | `Kyomi` (id `<bot application id>`) |
| Guild | the private test guild |
| Commands in dispatch | 74 |
| Verifier mode | bot token, `RAT_VERIFY=1` injected into the child by `--launch` |

## What was actually run

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` → 0 warnings, 0 errors |
| Payload connects to the gateway | pass | `READY` for `Kyomi`, then `GUILD_CREATE` for `Kyomi's Home` with two channels |
| Payload creates its session channel | pass | `CHANNEL_CREATE` for `session-1`, id `session-1` channel id |
| Payload resolves the application owner | pass | log line `owner <owner id>` |
| Payload posts its session header | pass | `MESSAGE_CREATE` with `@here New session opened session-1 ... User: <operator> ... IP: <public ip> ... Admin: False` |
| Intent A/B probe | pass | IDENTIFY `32767` → `MESSAGE_CREATE` delivered with empty content; IDENTIFY `33281` → the same marker delivered with all 41 characters |
| Anti-VM gate on bare metal | pass | `IsVirtualized=False`, `PrimaryHits` empty, `tests/AntiVmTests` exit 0 |
| Builder patch path | pass | `Patch` invoked through reflection twice (override on and off), both wrote a 6,861,312-byte payload |
| Verifier builds | pass | `dotnet build tests\CommandVerifier\CommandVerifier.csproj` → 0 warnings, 0 errors |
| `RAT_VERIFY` child injection | pass | `launched payload pid=<pid> RAT_VERIFY(child)=1 RAT_VERIFY(parent)=1` |
| `!sysinfo` (bot-token mode) | pass | reply `**System** / host `DESKTOP-QJB8GCP` user `Yucef` / cpu `8 cores` ram `62%` disk `62%` / admin `False` pid `<pid>``, and the pid in the reply equals the launched payload pid |
| Verifier ignores its own posts | pass | the bot echo is consumed by message id, so the captured reply is the payload's output, not the command |

## Command tally

| Commands | Count | Result |
|---|---|---|
| `!sysinfo` | 1 | PASS, bot-token mode, pid cross-matched to the launched payload |
| Everything else | 73 | SKIP — the operator aborted the pass |

The abort was deliberate. The host is the operator's bare-metal laptop, and the remaining plan
included commands that end the machine session, delete files, weaken the security posture, or load
a kernel component. Running them would have cost more than the verification was worth, so the pass
was stopped after the first proven command.

## Destructive commands skipped for safety

These were skipped on purpose, not because of a defect:

| Command | Consequence on a bare-metal host | Why skipped |
|---|---|---|
| `!bluescreen` | Bug check through `NtRaiseHardError`; unsaved work in every application is lost | Could destroy in-flight work on the operator's own laptop |
| `!shutdown` | Powers the host off immediately | Ends the session and the test environment |
| `!restart` | Reboots the host immediately | Same, plus the payload is not started again automatically |
| `!logoff` | Ends the operator's Windows session | Kills every open application without saving |
| `!disabledefender` | Clears Defender exclusions, turns real-time monitoring off, reads the state | Left the operator's machine less protected than before the test |
| `!rootkit` | Loads and starts the kernel rootkit DLL; the masquerade survives a rebuild | Kernel component on a machine that is not a throwaway VM |
| `!cleantemp` | Deletes every file directly inside `%TEMP%` | Other running applications keep live files there |

The full terminal and interactive sets — `!kill`, `!exit`, `!shutdown`, `!restart`, `!logoff`,
`!bluescreen`, `!lock`, `!block`, `!unblock` — are excluded from the main pass by set in
`Commands.cs`, not by name, so an aborted run cannot silently drift into them.

## What was not run, and why

| Step | Reason |
|---|---|
| Remaining 73 commands | Operator aborted to protect the bare-metal host; the destructive set above was the deciding factor |
| Elevated pass (`!rootkit`, `!disabledefender`, `!uacbypass`) | The session was not elevated, and the commands change or weaken the host |
| Anti-VM cases 1, 2, 4, 5 (VMware, VirtualBox, override) | No virtual machine is available on this box. VMware Workstation is installed but no guest image exists |
| `netstat` evidence for the silent-exit path | Same reason: the gate cannot be made to fire on this hardware |

## How to finish the pass

1. Use a disposable VM or a machine you are willing to reboot; set `RAT_ALLOW_VM=1` in that
   guest, or build with the builder's **Allow VM (testing only)** box.
2. Export the values in the same shell:

   ```
   set DISCORD_TOKEN=<bot token>
   set GUILD_ID=<guild id>
   set RAT_VERIFY=1
   ```

3. Start the payload through the verifier so the environment is inherited:

   ```
   CommandVerifier.exe --launch <payload.exe> --out unelevated.json
   ```

4. Re-run from an administrator shell into `elevated.json` for `!rootkit`, `!unrootkit`,
   `!disabledefender` and `!uacbypass`.
5. Terminal commands, each in its own run, never in the main pass, and only on the throwaway
   target:

   ```
   CommandVerifier.exe --only "!kill session" --out kill.json
   CommandVerifier.exe --only "!exit" --out exit.json
   ```

   `!shutdown`, `!restart`, `!logoff` and `!bluescreen` end the machine or the session and are
   listed in `Commands.Terminal`; run them only when a reboot is acceptable.
6. Run the anti-VM cases in `AUDIT.md` § Anti-VM tests and keep the `netstat` output.

`.gitignore` does not exclude `*.json`, so write the reports outside the repository or delete them
before committing. They contain no token, but they do contain the machine name.
