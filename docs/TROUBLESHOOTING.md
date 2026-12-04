# Troubleshooting

Symptom → cause → fix. Four categories: build, gateway and auth, plugins, persistence.

## Build

| Symptom | Cause | Fix |
|---|---|---|
| `The reference assemblies for .NETFramework,Version=v4.6.1 were not found` | Targeting pack missing | Install Visual Studio 2019 with .NET desktop development, or the 4.6.1 developer pack. On Server, add the .NET Framework 4.6.1 feature. |
| `MSB1003: Specify a project or solution file` | Wrong working directory | Pass the csproj path explicitly: `msbuild "Discord rat\Discord rat.csproj"` |
| `MSB3021: Unable to copy file ... access denied` | Previous process still running | Kill it: `taskkill /f /im DiscordRAT.exe`, then rebuild |
| `Could not load file or assembly 'dnlib'` | `dnlib.dll` not beside `builder.exe` | Copy `dnlib.dll` from `builder\bin\Release\` next to the executable |
| `Payload stub not found` | Payload not built, or built to a different folder | Build `Discord rat\Discord rat.csproj` first; the builder searches `Discord rat\bin\Release` automatically |
| `error CS0234: The type or namespace name 'Speech' does not exist` | System.Speech reference missing | The csproj already references it; a stripped-down install needs the full 4.6.1 reference assemblies |
| `error MSB3644` on a fresh clone | No targeting pack, only the runtime | Runtime is not enough. Install the developer pack. |
| `warning MSB3270: mismatch between the processor architecture` | Mixing x86 and x64 references | Rebuild everything as AnyCPU; the payload project pins `PlatformTarget` to x64 in Debug and Release |
| `msbuild` not recognised | Not on `PATH` | Use the full path under `Microsoft Visual Studio\2019\...\MSBuild\Current\Bin\` |
| Builder UI opens but Build does nothing | Token shorter than 20 chars or guild not 18–20 digits | Validation runs first; read the status line under the form |
| Build succeeds but the EXE is 143 KB | Stub built before plugins were embedded | Rebuild the payload project; the embedded build is about 6.9 MB |

## Gateway and auth

| Symptom | Cause | Fix |
|---|---|---|
| Bot never appears online | Invalid token | The gateway closes with `4004`, the payload logs `fatal close code 4004: fatal auth, exiting` and stops. Reset the token in the portal and rebuild. |
| `fatal close code 4010` / `4011` / `4012` / `4013` / `4014` | Shard or intent configuration rejected | Enable the intents the bot asks for; these codes do not retry by design |
| Bot online, every command silent | `MESSAGE_CONTENT` disabled | Enable it under Bot → Privileged Gateway Intents. The bot receives empty content with no error. |
| Session channel never appears | Bot lacks Manage Channels | Re-invite with Manage Channels in the permission list |
| Session channel appears, commands from a second account ignored | Owner-only guard | Expected. Only the application owner's account is accepted; the other author is warned once. |
| `⚠️ Unauthorized command from <name> — ignored.` | Someone else typed in the channel | Remove them from the channel, or accept that the guard is working |
| Payload reconnects every few seconds | Gateway drop, retryable code | Expected: backoff is 1/2/4/8/16/32/60 s with jitter |
| Payload stops reconnecting after a restart | Fatal close code reached | Check `4004`. A rejected token never retries. |
| Commands work, replies missing | Bot lacks Send Messages in the channel | Check channel-level overrides, not just the role |
| `401 Unauthorized` in logs | Token whitespace from copy-paste | Paste the token again; the builder trims, but an embedded newline in the middle is not trimmed |
| Bot connects, `MESSAGE_CONTENT` is enabled in the portal, every command is still silent | Before v1.3.0 the payload identified with `intents = 32767`, which omits the privileged `MESSAGE_CONTENT` bit, so Discord delivered empty content | Rebuild from v1.3.0 source (`intent = 33281`). The A/B evidence is in `AUDIT.md` under Live verification |

## Anti-VM

| Symptom | Cause | Fix |
|---|---|---|
| Payload exits immediately, no window, no Discord connection, no log | The gate detected a hypervisor: `Environment.Exit(0)` with no output by design | Run on bare metal, or set `RAT_ALLOW_VM=1` for a test build, or tick **Allow VM (testing only)** in the builder |
| Running in a VM and it still exits with `RAT_ALLOW_VM=1` | The variable was set for a different process or user | Set it in the same session that starts the payload: `set RAT_ALLOW_VM=1` before launching it |
| Need to know why the gate fired | The reason is only written when the override allows the run | Check `%APPDATA%\Microsoft\Windows\rat.log`; the line names every check that hit |
| Physical machine flagged as a VM | A VM tool's host components are installed (VMware Workstation host-only adapters, `vmci.sys`) | Fixed in v1.3.0 for the known cases. Report the exact string from `rat.log`; the check list is in `AUDIT.md` |
| `!volume` rejected or no effect | No default render endpoint | Expected: the handler needs an active audio device. `tests/CommandVerifier` reports it as `SKIP: no audio endpoint` |
| `!rootkit` / `!disabledefender` / `!uacbypass` answers "You dont have admin!" | Payload is not elevated | Start the payload from an elevated context; the verifier reports these as `SKIP: not elevated` |
| `!rootkit` leaves the operator's channel silent | Before v1.3.0 every start created a new `session-N` | v1.3.0 stores the channel in `%APPDATA%\Microsoft\Windows\state.dat` and reuses it; delete that file to force a fresh channel |

## Plugins

| Symptom | Cause | Fix |
|---|---|---|
| `plugin \`x\` is not embedded in this build` | Payload built without the resource | Rebuild the payload project; check `Discord rat\Resources\` holds all five DLLs |
| `refused plugin \`x\`: hash mismatch` | DLL replaced without updating the table | Run `python scripts/update_hashes.py`, paste the printed entries into `dll_hash_holder`, rebuild |
| `refused plugin \`x\`: no hash pinned` | Key missing from `dll_hash_holder` | Add the entry; keys are `password`, `rootkit`, `unrootkit`, `webcam`, `token` |
| `unknown plugin \`x\`` | Dispatch name does not match `dll_resource_holder` | Compare the case label with the dictionary key |
| Plugin loads, command still throws | Plugin's own dependency missing | The token grabber carries BouncyCastle internally; a plugin built for a different framework version will throw `FileLoadException` |
| `!password` returns nothing | No browser profiles on the target | Expected on a clean machine |
| `!getcams` lists nothing | No camera, or camera in use | Close other apps holding the device |
| `!webcampic` fails after `!getcams` works | No index selected | Run `!selectcam 0` first |
| `!rootkit` reports loaded but nothing changes | Needs administrator | Run the payload elevated |

## Persistence

| Symptom | Cause | Fix |
|---|---|---|
| Nothing in `Run` after reboot | `!startup` never ran | Run `!startup`; it writes the current executable path |
| Startup value points at a deleted file | Payload moved after `!startup` | Run `!startup` again from the new location |
| EXE disappears after a few minutes | Defender quarantined it | Add an exclusion first, or use `!disabledefender` from an elevated session |
| Payload runs but no `session-N` channel | Old channel deleted, new one not created | Check the bot has Manage Channels; the payload creates one per session |
| `!startup` succeeds but the process never starts | Path contains a space and was quoted badly | Re-run `!startup`; it quotes the path itself |
| Two session channels after a restart | Old session not cleaned | Use `!kill session-N` for the stale one |
| Payload exits immediately after start | Application shutdown or antivirus | Check the Windows event log for `Application Error` |
| `!exit` leaves a startup entry | By design, `!exit` removes persistence first | If it did not run to completion, delete the `Run` value manually |
