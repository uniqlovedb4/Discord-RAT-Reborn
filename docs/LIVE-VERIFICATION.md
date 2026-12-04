# Live verification — v1.3.0

Status: **incomplete**. This file records exactly what was observed on a real bot and a real
machine, and what was not. No row is marked PASS unless the bot produced the response that the
`proof` column describes.

## Environment

| Item | Value |
|---|---|
| Machine | HP EliteBook 840 G6, BIOS serial `5CG0111MZG`, Intel i5-8365U |
| Hypervisor present | `False` (bare metal, the correct box for the anti-VM gate) |
| Elevated | No for the pass that ran |
| Payload build | .NET Framework 4.6.1, Release, `/warnaserror`, 8 of 10 VM checks (no local `cl.exe`, so `CPUID_NATIVE` was not defined) |
| Bot | `Kyomi` (id `1577403754750419037`) |
| Guild | `Kyomi's Home` (`1577404391718260898`) |
| Commands in dispatch | 74 |

## What was actually run

| Step | Result | Evidence |
|---|---|---|
| Payload builds | pass | `dotnet build ... /warnaserror` → 0 warnings, 0 errors |
| Payload connects to the gateway | pass | `READY` for `Kyomi`, then `GUILD_CREATE` for `Kyomi's Home` with two channels |
| Payload creates its session channel | pass | `CHANNEL_CREATE` for `session-1`, id `1578365457021403221` |
| Payload resolves the application owner | pass | log line `owner 1505278797380059226` |
| Payload posts its session header | pass | `MESSAGE_CREATE` with `@here New session opened session-1 ... User: Yucef ... IP: 160.179.93.165 ... Admin: False` |
| Intent A/B probe | pass | IDENTIFY `32767` → `MESSAGE_CREATE` delivered with empty content; IDENTIFY `33281` → the same marker delivered with all 41 characters |
| Anti-VM gate on bare metal | pass | `IsVirtualized=False`, `PrimaryHits` empty, `tests/AntiVmTests` exit 0 |
| Builder patch path | pass | `Patch` invoked through reflection twice (override on and off), both wrote a 6,861,312-byte payload |
| Verifier builds | pass | `dotnet build tests\CommandVerifier\CommandVerifier.csproj` → 0 warnings, 0 errors |

## What was not run, and why

| Step | Reason |
|---|---|
| 74-command live pass | The owner user token returned `401: Unauthorized` on every call after the first probe (`/users/@me` had worked minutes earlier with the same value). The payload accepts commands only from the application owner's account, so with no valid user token the verifier cannot post a single command. Posting with the bot token is dropped by design: the gate rejects any bot author. |
| Elevated pass (`!rootkit`, `!disabledefender`, `!uacbypass`) | Depends on the same live pass, and the session was not elevated |
| Anti-VM cases 1, 2, 4, 5 (VMware, VirtualBox, override) | No virtual machine is available on this box. VMware Workstation is installed but no guest image exists. |
| `netstat` evidence for the silent-exit path | Same reason: the gate cannot be made to fire on this hardware |

## How to finish the pass

1. Obtain a fresh owner user token (Discord revokes a token when the account session ends).
2. Export three values in the same shell:

   ```
   set DISCORD_TOKEN=<bot token>
   set DISCORD_USER_TOKEN=<owner user token>
   set GUILD_ID=1577404391718260898
   ```

3. Start the payload, then run:

   ```
   tests\CommandVerifier\bin\Release\CommandVerifier.exe --out unelevated.json
   ```

4. Re-run elevated from an administrator shell into `elevated.json`.
5. Terminal commands, each in its own run, never in the main pass:

   ```
   CommandVerifier.exe --only "!kill session" --out kill.json
   CommandVerifier.exe --only "!exit" --out exit.json
   ```

   `!shutdown`, `!restart`, `!logoff` and `!bluescreen` end the machine or the session and are
   listed in `Commands.Terminal`; run them only when a reboot is acceptable.

6. Run the anti-VM cases in `AUDIT.md` § Anti-VM tests and keep the `netstat` output.

`.gitignore` does not exclude `*.json`, so write the reports outside the repository or delete
them before committing. They contain no token, but they do contain the machine name.
