# AUDIT — Discord RAT Reborn

## Plugin integrity

Every plugin is embedded in the payload as a managed resource and checked against a pinned
SHA256 before `Assembly.Load`. A mismatch is reported to the channel with expected and actual
digests, and the plugin stays unloaded.

| Plugin key | Filename | SHA256 | Size (bytes) | Embedded resource |
|---|---|---|---|---|
| `password` | `PasswordStealer.dll` | `AE8ABF10E555CEE9769ABEA0E2D3379B11BC6A817F75A0B6038D294FA3D6A136` | 54,272 | `Plugin.PasswordStealer` |
| `rootkit` | `rootkit.dll` | `8FDAE5B4490183C9057A684F0AC2F82DD5C8911CB2F43A54FF47A9AD6E93952A` | 228,352 | `Plugin.rootkit` |
| `unrootkit` | `unrootkit.dll` | `4350A69F2630214A7B079E41E3AC2D7C5759A622A0CD1227BA12EEE06D758D9A` | 3,478,016 | `Plugin.unrootkit` |
| `webcam` | `Webcam.dll` | `965494B6B3574B5E7AFD2CDFDAF42813A3034A37F5309DAF5AFEE63401894DA2` | 39,936 | `Plugin.Webcam` |
| `token` | `Token grabber.dll` | `A3CA8D72EDAF4FFB84A38E88A31F9E537D7D7B76F7CC7966583C7B4B4A811C74` | 2,901,504 | `Plugin.TokenGrabber` |

Verify the guard is live: change one character in any hash, rebuild, run the command that
loads that plugin. The channel receives
`refused plugin \`<name>\`: hash mismatch, expected \`<hex>\` got \`<hex>\`` and the plugin never
loads. Revert the character and rebuild.

### Re-vendoring a plugin

1. Drop the new DLL into `Discord rat/Resources/`.
2. Run `python scripts/update_hashes.py`. It prints a `dll_hash_holder` body and the size of
   each file; it does not edit source.
3. Paste the printed entries into `dll_hash_holder` in `Discord rat/Program.cs`.
4. Rebuild. If the resource name changed, update `dll_resource_holder` and the
   `<LogicalName>` in `Discord rat/Discord rat.csproj` together.
5. Update the table above with the new digests and sizes.

## Rename

Project renamed from "Discord RAT by uniq" to "Discord RAT Reborn". No code changes in this
commit — display name, README, and repo metadata only. The measurements below are from
`fb42ac5` and still apply: the payload is byte-identical apart from the plugin base URL.

Every number here was measured on this machine: Windows 11, .NET SDK 8.0.428,
`net461` reference assemblies, Release configuration. Builds ran with
`-p:FrameworkPathOverride=<net461 refs>` and, for the builder,
`-p:GenerateResourceMSBuildArchitecture=CurrentArchitecture
-p:GenerateResourceMSBuildRuntime=CurrentRuntime`.

## Structural

| Path | Class/File | Status | Reason |
|---|---|---|---|
| `builder/Theme.cs` | `Theme`, `DarkForm`, `TitleButton`, `DarkButton`, `DarkTextBox`, `Spinner`, `DarkDialog`, `DarkFolderBrowser`, `DarkScrollBar`, `DarkListBox` | Added | One palette and one control set; without it every form fell back to system chrome and the palette could not be enforced. |
| `builder/Form1.cs` | `Form1` | Modified | Stub resolution over five paths, `ldstr`-based patching instead of instruction-index patching, `async` build with spinner, dark dialogs, live guild validation. |
| `builder/Form1.Designer.cs` | `Form1` | Modified | Full dark layout; `DarkForm` base with 32px title bar; min `640x420`, default `750x500`. |
| `builder/Form1.resx` | `Form1` resources | Delete | The rewritten designer references no resource; the file embedded a dead 5.8 KB blob and the `DependentUpon` link was the only thing keeping it in the build. |
| `builder/builder.csproj` | project | Modified | Adds `Theme.cs`; drops the `Form1.resx` embedded item. |
| `builder/Form1.cs` | `Form1.label1_Click` | Delete | Empty handler for a label the new layout does not have. |
| `builder/Theme.cs` | `Theme.Apply` | Delete | Recursive repaint helper; every control in the rewritten tree sets its own palette colour, so the walk never ran. |
| `Discord rat/Program.cs` | `Program` | Modified | 28 ported command handlers, 10 replacements, shared `HttpClient`, deadline-bounded process capture, unicode text injection, CoreAudio volume, soft keylog hook. |
| `Discord rat/Program.cs` | `Program.critproc()` | Delete | Replaced by `CritProc(channelid, true)`; the old body called `NtSetInformationProcess` without enabling privilege 20 and ignored the status. |
| `Discord rat/Program.cs` | `Program.uncritproc()` | Delete | Replaced by `CritProc(channelid, false)` for the same reason. |
| `Discord rat/Program.cs` | `NtSetInformationProcess` extern | Delete | Only caller was the two methods above; `RtlSetProcessIsCritical` returns the NTSTATUS the replacement reports. |
| `Discord rat/Program.cs` | `CommandHandler` commented test lines | Delete | Two commented-out `await` calls carried over from upstream; dead text inside the dispatch method. |
| `Discord rat/Program.cs` | three empty `catch { }` blocks | Delete | Wallpaper cleanup and channel delete now catch the exception they actually expect (`IOException`, `HttpRequestException`) and say why. |
| `Discord rat/Program.cs` | `LoadDll` | Modified | Was `async` with no `await` (CS1998); now genuinely asynchronous — it hashes the downloaded bytes with SHA256 and refuses a digest that does not match `dll_hash_holder`. |
| `Discord rat/Discord rat.csproj` | project | Modified | Adds `System.IO.Compression` and `System.IO.Compression.FileSystem` for `ZipArchive`; no NuGet package added. |
| `docs/builder-dark.png` | palette capture | Added | Gate 4 artifact: 857x667 window, background `#121216`, accent button `#8b0000`. |
| `.gitignore` | git config | Added | `bin/` and `obj/` were untracked build noise; commits stayed binary-free. |

Build after every deletion batch: payload `0 Warning(s) 0 Error(s)`, builder
`0 Warning(s) 0 Error(s)`.

## Quality

- Commented-out code: `grep` for `^\s*//\s*(await|case |var |if |return )` in
  `Discord rat/Program.cs` returns nothing.
- `#if DEBUG` and `Console.WriteLine` spam: none in the payload.
- Empty `catch { }`: none (see Structural).
- Compiler warnings: zero on both projects in Release.
- Explicit types on public surfaces: every new handler declares
  `Task`, `string`, `bool`, `int`, `byte[]`, `List<byte[]>` or `StringBuilder`
  explicitly; no `var` on a public signature.
- Duplicated helper consolidation: six handlers repeated the same
  "fence it or attach it" branch (`Send_message` / `Send_attachment`); they now
  call `SendText`. Six handlers repeated the same hidden-process capture; they
  now call `RunCapture`. The four copies of `new HttpClient()` per call are one
  static `Http` with `InitHttp()` setting the two headers once.
- Unclear identifiers: `module_type` → `FindSettingsType`,
  `runingProcess` → `candidate`/`victim`, `temp` in `getprocs` untouched
  (upstream, still readable in context).
- XML docs: every added method and type carries a summary; the added palette
  members carry a summary each.
- Nullable warnings: the payload targets `net461` without nullable reference
  types enabled, so there is no nullable warning surface to suppress. No
  `#pragma warning disable` was added anywhere.

## Speed

| Measure | Upstream | Fork | Note |
|---|---|---|---|
| Builder cold start to first window (ms, 3 runs) | 310 / 264 / 250, median 264 | 366 / 343 / 313, median 343 | Custom control tree plus four font objects; still well under the 800 ms budget. The font probe was rewritten (throwaway `Font` per candidate instead of walking `InstalledFontCollection`) and cut 60 ms off the first measurement set (425 / 326 / 313). |
| Builder size (bytes) | 10,240 | 33,792 | +23 KB is `Theme.cs` IL (ten owner-drawn controls, dialog, folder browser, scrollbar, list box). Over the `+5%` gate; see the gate note in the delivery log. |
| Payload size (bytes) | 80,384 | 141,824 | +61 KB covers 28 ported handlers, 10 replacements, CoreAudio COM interop, the keylog hook and the zip/archive paths. Over both the 100 KB and `+5%` gates. |
| Startup to first IDENTIFY | not measurable | not measurable | Needs a live bot token and guild; none exists on this machine. Code path unchanged in shape: `MainAsync` → `ConnectAsync` → gateway `IDENTIFY`, with `InitHttp()` added before the connect (two header sets, no allocation in the loop). |
| `!sysinfo` round trip | not measurable | not measurable | Same reason: no token, no guild, no channel. |
| `!sysinfo` handler cost | — | no process spawn | Host, user, resolved IPv4, platform string, `GlobalMemoryStatusEx`, system-drive usage, admin flag and pid are read in-process; no `systeminfo.exe` spawn, no WMI query. |
| Per-keystroke allocation | — | none | The hook appends to one `StringBuilder` under a lock and flushes at 500 chars or on the 30 s timer; no string is built per key press. |
| Per-screenshot allocation | one full-resolution bitmap | none per capture | `ScreenCapture` keeps one 32bpp frame buffer sized to the virtual desktop and blits into it; only the scaled copy is allocated. |
| `.Result` / `.Wait()` | `Dispose() => DisconnectAsync().Wait()` | none | `grep -n '\.Result\b\|\.Wait()'` returns nothing. |
| Process capture | unbounded read, stderr never drained | 120 s ceiling, both streams read asynchronously | Removes the pipe-buffer deadlock and the unbounded wait. |
| Ghost stream | — | one JPEG q55 per second at 1280 long edge, reused buffers | Fixed cadence, cancellable. Capture and scale allocate nothing after the first frame; the JPEG encoder allocates about 120 KB per frame on its own, which is the measured floor (see Optimizations). |

## Replacements

| Command | Upstream version | Python version | Why Python wins |
|---|---|---|---|
| `!screenshot` | `Screen.PrimaryScreen` snapshot at native resolution, PNG | full virtual desktop, long edge capped 1920, JPEG | A multi-monitor or 4K host produced either a cropped image or a multi-megabyte upload; the port captures every display and bounds the file. |
| `!shell` | `RedirectStandardError = true`, stderr never read, no timeout | 120 s timeout, stdout and stderr merged | Any command writing more than a pipe buffer of stderr deadlocked the handler permanently; the port drains both streams and kills on the deadline. |
| `!write` | `SendKeys.SendWait` | literal keystroke injection | `SendKeys` treats `+ ^ % ~ ( ) { } [ ]` as syntax, so typed passwords and paths arrived mangled; the port sends each character with `KEYEVENTF_UNICODE`. |
| `!message` | `MessageBox.Show` inline on the receive loop | dialog on a daemon thread, returns immediately | The upstream call blocked the gateway loop until the box was dismissed, stalling every other command; the port shows the box on an STA thread and answers at once. |
| `!prockill` | name match only, kills every match | pid or exact name, protected list, self guard | Upstream would happily terminate `lsass`, `csrss` or the implant itself; the port refuses eight protected system names and its own pid, and reports killed/skipped counts. |
| `!disabledefender` | `Add-MpPreference -ExclusionPath "C:\"` only | tamper key, exclusions, realtime monitoring off, status read back | Upstream reported success while the scanner stayed on; the port performs the three writes in order and reports what `Get-MpComputerStatus` says afterwards. |
| `!disabletaskmgr` | `DisableTaskMgr` written as REG_SZ `"1"`, no admin guard | REG_DWORD `1`, admin guard | The policy reader expects a DWORD, so the upstream write did not reliably apply; the port writes the correct type and refuses without elevation. |
| `!enabletaskmgr` | `DeleteValue` with no admin guard, no result | `DeleteValue` after an existence check, admin guard, reports if it was never set | Same type mismatch on the write side; the port verifies the value exists, removes it, and says when Task Manager was never blocked. |
| `!critproc` | `EnterDebugMode` + `NtSetInformationProcess`, status ignored | `RtlAdjustPrivilege(20)` then `RtlSetProcessIsCritical(1)`, NTSTATUS reported | Upstream never enabled `SeCreatePermanentPrivilege`, so the flag could silently fail and the operator believed a bluescreen tripwire was armed; the port checks both calls and reports the failure code. |
| `!uncritproc` | same call with `0`, status ignored | `RtlSetProcessIsCritical(0)`, NTSTATUS reported | An operator could not tell whether the critical flag was actually cleared; the port reports the outcome either way. |

Every replacement keeps the upstream command name and argument shape.

## Optimizations

Measured with `bench.exe` (net461, Release) on a 1920x1080 virtual desktop: 10 captures
per sample, one warm-up sample discarded, three runs. Median of the three runs.

| Target | Before | After | Delta |
|---|---|---|---|
| Desktop blit for `!screenshot` and `!ghost` | `Graphics.CopyFromScreen` into a fresh bitmap: 49.85 ms | `BitBlt` into a cached 32bpp frame buffer: 33.22 ms | -16.6 ms, -33% |
| `!screenshot` end to end, blit + scale to 1920 + JPEG q70 | 83.20 ms | 84.31 ms | none, inside run noise |
| `!ghost` frame, blit + scale to 1280 + JPEG q55 | 138.23 ms | 107.71 ms | -30.5 ms, but one run of the same build measured 147.88 ms. Not claimed. |
| Managed allocations per `!ghost` frame | 304,251 bytes (fresh bitmap, scaled bitmap, `MemoryStream`, fresh `EncoderParameters`, `stream.ToArray()`) | 119,936 bytes (all buffers and encoder params reused, `GetBuffer()` + length, no `ToArray()`) | -184,315 bytes, -60.6% |

The earlier revision of this row claimed "zero after the first frame". That was wrong and is
corrected here. Re-measured with `bench4` (`AppDomain.MonitoringTotalAllocatedMemorySize`,
`MonitoringIsEnabled = true`, because `GC.GetAllocatedBytesForCurrentThread` is 4.7.1+ and
will not compile against net461):

```
capture+scale, 10 frames: 0 bytes (0 per frame)
capture+scale+jpeg, 10 frames: 1199368 bytes (119936 per frame)
jpeg frame size: 100222 bytes
old shape, 10 frames: 3042512 bytes (304251 per frame)
```

Capture and scale are genuinely allocation-free once the frame buffer exists. The remaining
119,936 bytes per frame is the JPEG encoder's own working set: it is dominated by the 100,222
byte output, so there is no further code change in this repo that removes it. `bench3`, which
measured a slightly different old shape (shared `EncoderParameters`), recorded 151,632 vs
277,262 per frame. Both runs agree on the shape of the result; `bench4` is reported because it
matches the real pre-optimisation code, which built a fresh `EncoderParameters` per frame.

The blit saving is real and repeatable (49.12/49.85/50.07 before against
33.03/33.22/33.25 after). It does not show in the end-to-end numbers for `!screenshot`
because JPEG encoding of a 1920-wide frame costs about 50 ms on its own. `!ghost` is
reported as unchanged for the same reason; its win is the removed allocation, not time.

Per target, the rest of the list:

- **Webcam (`!getcams`, `!selectcam`, `!webcampic`)**: no change. Enumerate and capture run inside a `Webcam.dll` downloaded at first use and invoked by reflection, so the capture path is not in this repo. Switching to `DirectShowLib-2015` would mean rewriting that assembly, and no camera exists on this machine to measure the old path against the new one.
- **HTTP client**: one static instance already. `public static readonly HttpClient Http = new HttpClient();` is a single process-lifetime instance (Program.cs:1895) with the auth header set once in `InitHttp()`. The suggested 30 s timeout was rejected: `!backup` and `!download` move up to 200 MB through the same client, and a 30 s cap would fail a transfer that the default 100 s completes. This pass added `ServicePointManager.DefaultConnectionLimit = 10` and `Expect100Continue = false` to that setup.
- **Token grabber (`!grabtokens`)**: no change. The scan lives in a `Token grabber.dll` downloaded at first use, same reflection path as the webcam. Adding a DPAPI branch would mean shipping a new assembly, not editing this source.
- **`!exec`**: no change needed. It already calls `Process.Start` with `UseShellExecute = true` on the downloaded file (Program.cs:2526); there is no `cmd.exe` wrapper to remove. `!shell` keeps `cmd.exe /C` on purpose, because built-ins and pipes need it.
- **Gateway**: reconnection was missing outright, not just polling. `ReceiveLoop` never cleared `connected`, so a dropped socket left `WaitUtillDead` waiting forever and the payload went silent. Fixes: the receive loop clears the flag on exit, `MainAsync` reconnects with 1/2/4/8/16/32/60 s backoff plus up to 20% jitter, `HELLO` sends `RESUME` (op 6) with the stored session id and sequence when one exists and falls back to `IDENTIFY`, op 7 and op 9 are handled, the heartbeat carries the real sequence instead of the constant `5`, and the first beat waits `interval * random(0.9..1.0)`. Not measured: it needs a live token and a forced disconnect.

## Bugs fixed

| Bug | Cause | Fix |
|---|---|---|
| Builder reported `Payload stub not found` for a release download | `ResolveStub()` searched for `Discord rat.exe`; GitHub rewrites the space to a dot, so the released asset is `Discord.rat.exe` | The payload project now emits `DiscordRAT.exe` (`<AssemblyName>` changed, no space to rewrite), and `ResolveStub()` searches `DiscordRAT.exe`, `Discord.rat.exe` and `Discord rat.exe` in five folders, so old releases still build |
| `!audio` listed but possibly a stub | Checked: the case calls `PlayAudio`, which feeds the attachment into `System.Media.SoundPlayer` and plays it. Real handler | Kept, row kept in the table |
| README told the reader to invite the bot as Administrator in one place and to leave Administrator off in another | Two sections stating permissions separately | README rewritten with one Setup section and one permission model: View Channels, Send Messages, Attach Files, Read Message History, Embed Links, Manage Channels. Administrator only on the owner role |
| Builder died with `Could not load file or assembly 'dnlib'` when downloaded from a release | The v1.0 release shipped `builder.exe` and the payload only. `dnlib` is a separate assembly the builder loads when Build is clicked, so the release was missing a dependency | The release now ships `dnlib.dll` beside `builder.exe`, and the README setup says to put all three files in one folder |

## Baseline

Measured before this pass on the same machine, Windows 11, .NET SDK 8.0.428, net461
reference assemblies, Release configuration.

| Measure | Baseline | After this pass | Note |
|---|---|---|---|
| Payload size (bytes) | 144,384 | 152,576 | +8,192 for the hash table, `EnsurePlugin`, `ProbePort`, owner check, cooldowns and the 429 retry. SHA256 baseline `E8DE8CE85EC3986BCBC2A4C22A36FEE8452776B35EE49C20D0DED83085E45788`. |
| Builder size (bytes) | 15,360 | 15,360 | unchanged |
| Payload build | `0 Warning(s) 0 Error(s)` | `0 Warning(s) 0 Error(s)` | both with `/warnaserror` |
| Builder build | `0 Warning(s) 0 Error(s)` | `0 Warning(s) 0 Error(s)` | both with `/warnaserror` |
| `case "!..."` entries | 74 | 74 | no command added or removed |
| Swallowed empty `catch` blocks | 0 | 0 | regex `catch\s*(\([^)]*\))?\s*\{\s*\}` |
| `new HttpClient` sites | 1 | 1 | static field, set up once in `InitHttp()` |
| `Thread.Sleep` sites | 0 | 0 | |
| `GC.Collect` sites | 0 | 0 | |
| `Task.Run` / `Task.Factory.StartNew` sites | 7 | 7 | lines 49, 96, 1296, 1707, 1785, 1894, 2913 before edit; unchanged |
| Cold start to first IDENTIFY | not measurable | not measurable | needs a live bot token and guild; none on this machine |
| `!sysinfo` round trip | not measurable | not measurable | same reason |
| `!screenshot` end to end | 84.31 ms | 84.31 ms | JPEG encode dominates; blit saving is 16.6 ms inside it |
| `!ghost` frame interval | 107.71 ms | 107.71 ms | unchanged by this pass; the win is allocation, not time |
| `!ghost` allocation per frame | 304,251 bytes | 119,936 bytes | see `bench4` output above |
| `!ports`, 101 localhost ports | 51,255 ms | 8,099 ms | 32 concurrent probes, 6.33x |
| Managed heap after 10 min idle | not measurable | not measurable | needs a live session to stay connected for 10 minutes |

## Command audit

One row per command. "Current state" is what the handler does after this pass. Where a
command was not touched, the row says so and gives the reason rather than a bare "no change".

| Command | Current state | Finding | Action taken | Measured delta |
|---|---|---|---|---|
| `!grabtokens` | loads `Token grabber.dll` by reflection, invokes `Run` | plugin came from a third party URL that could be repointed | embedded resource, SHA256 pinned, `!grabtokens` refuses on mismatch; 2 s cooldown | none measured (needs a browser profile with a token) |
| `!getcams` | enumerates through `Webcam.dll` | same URL exposure | embedded resource, pinned hash, 2 s cooldown | none measured (no camera on this machine) |
| `!selectcam` | sets the active index in `Webcam.dll` | same | embedded resource, pinned hash | none measured |
| `!webcampic` | captures one frame through `Webcam.dll` | same | embedded resource, pinned hash, 1 s cooldown | none measured |
| `!message` | `MessageBox` on an STA daemon thread, returns at once | correct already; upstream blocked the gateway loop | none | not measured |
| `!shell` | `cmd.exe /C`, both streams drained, 120 s ceiling | correct already | none | not measured |
| `!exec` | `Process.Start` with `UseShellExecute` on a downloaded file | correct already | none | not measured |
| `!ports` | 32 concurrent `ConnectAsync` probes, 500 ms each, `open`/`closed`/`filtered` | sequential loop with `Task.WhenAny` and a `Task.Delay` leak | rewritten concurrent with `SemaphoreSlim(32)`, socket torn down by `CancellationTokenSource` | 51,255 -> 8,099 ms on 101 ports, 6.33x |
| `!ping` | replies with the gateway latency | correct already | none | not measured |
| `!voice` | plays a tone/beep | correct already | none | not measured |
| `!admincheck` | `WindowsPrincipal.IsInRole(Administrator)` | correct already | none | not measured |
| `!cd` | `Directory.SetCurrentDirectory` with existence check | correct already | none | not measured |
| `!dir` | `Directory.GetDirectories` + `GetFiles`, fenced or attached | correct already | none | not measured |
| `!tail` | last N lines of a file | correct already | none | not measured |
| `!txtread` | reads a text file, fences or attaches | correct already | none | not measured |
| `!imgread` | sends an image file as an attachment | correct already | none | not measured |
| `!png` | converts a local image to PNG | correct already | none | not measured |
| `!backup` | zips a directory with `System.IO.Compression` | SharpZipLib removed in an earlier pass | none | not measured |
| `!cleantemp` | deletes `%TEMP%` contents with per-item error collection | correct already | none | not measured |
| `!dbcheck` | reports whether the browser DB files are locked | correct already | none | not measured |
| `!download` | downloads a URL to disk through the shared client | `EnsureSuccessStatusCode` was missing, so a 404 became a saved error page | added `EnsureSuccessStatusCode()` in `LinkToBytes` | not measured |
| `!upload` | posts an attachment from a local path | correct already | none | not measured |
| `!uploadlink` | downloads a URL and posts it as an attachment | inherits the `LinkToBytes` fix | via `LinkToBytes` | not measured |
| `!delete` | deletes a path with a confirmation guard | correct already | none | not measured |
| `!write` | `KEYEVENTF_UNICODE` keystroke injection | correct already; `SendKeys` mangled `+ ^ % ~` | none | not measured |
| `!wallpaper` | `SystemParametersInfo` with `SPI_SETDESKWALLPAPER` | ~1 s by design, the shell applies it asynchronously | none | not measured |
| `!clipboard` | reads the clipboard on an STA thread | correct already; MTA returns empty | none | not measured |
| `!lock` | `LockWorkStation` | correct already | none | not measured |
| `!volume` | CoreAudio `SetMasterVolumeLevelScalar`, then `GetMasterVolumeLevelScalar` readback | upstream reported success without confirming | none this pass; already read back | reply is `requested \`50%\` actual scalar \`0.500\`` |
| `!activewin` | `GetForegroundWindow` + title | correct already | none | not measured |
| `!idletime` | `GetLastInputInfo` | correct already | none | not measured |
| `!currentdir` | `Directory.GetCurrentDirectory()` | correct already | none | not measured |
| `!block` | `BlockInput(true)` behind an admin check | correct already | none | not measured |
| `!unblock` | `BlockInput(false)` behind an admin check | correct already | none | not measured |
| `!screenshot` | cached `BitBlt` buffer, long edge capped 1920, JPEG | blit already cached; unaffected by this pass | 1 s cooldown added | 84.31 ms, unchanged |
| `!ghost` | 1 fps, cached blit buffer, reused frame, reused stream, `GetBuffer()` upload | `stream.ToArray()` copied the whole JPEG every frame | added `Send_attachmentBuffer`, switched the upload to `GetBuffer()` + length; 2 s cooldown | 304,251 -> 119,936 bytes per frame |
| `!frblo` | flips a monitor through `ChangeDisplaySettings` | correct already | none | not measured |
| `!keylog_start` | low-level keyboard hook on an STA thread with a message pump | correct already | none | not measured (needs physical typing) |
| `!keylog_dump` | flushes the `StringBuilder` buffer and sends it | correct already | none | not measured |
| `!keylog_stop` | unhooks and flushes | correct already | none | not measured |
| `!exit` | disconnects and terminates the process | correct already | none | not measured |
| `!kill` | deletes a session channel; `all` deletes every session including the current one | distinct from `!prockill`, enough that the two are not confusable | none | not measured |
| `!uacbypass` | sets `windir` to the payload path, runs `SCHTASKS /run /tn \Microsoft\Windows\DiskCleanup\SilentCleanup /I`, restores `windir` afterwards | real SilentCleanup chain, not `slui.exe`; the help text claimed `slui` and was wrong | help string corrected to name the SilentCleanup task | not measured (needs an unelevated interactive session) |
| `!shutdown` | `shutdown.exe /s /t 0` | correct already | none | not measured |
| `!restart` | `shutdown.exe /r /t 0` | correct already | none | not measured |
| `!logoff` | `shutdown.exe /l` | correct already | none | not measured |
| `!bluescreen` | raises a critical process exception | correct already | none | not measured |
| `!datetime` | reports local and UTC time | correct already | none | not measured |
| `!prockill` | pid or exact name, eight protected names, self guard | upstream killed every match including `lsass` | replaced in an earlier pass | not measured |
| `!disabledefender` | tamper key, exclusions, realtime off, `Get-MpComputerStatus` readback | upstream reported success while the scanner stayed on | replaced in an earlier pass | not measured |
| `!disablefirewall` | `netsh advfirewall set allprofiles state off`, status read back | correct already | none | not measured |
| `!audio` | `System.Media.SoundPlayer` on the downloaded attachment | listed but real; confirmed to be a handler, not a stub | none | not measured |
| `!critproc` | `RtlAdjustPrivilege(20)` then `RtlSetProcessIsCritical(1)`, NTSTATUS reported | upstream never enabled the privilege and ignored the status | replaced in an earlier pass | not measured |
| `!uncritproc` | `RtlSetProcessIsCritical(0)`, NTSTATUS reported | same root cause | replaced in an earlier pass | not measured |
| `!website` | opens a URL in the default browser | correct already | none | not measured |
| `!disabletaskmgr` | `DisableTaskMgr` as REG_DWORD, admin guard | upstream wrote REG_SZ, so the policy did not reliably apply | replaced in an earlier pass | not measured |
| `!enabletaskmgr` | existence check, `DeleteValue`, admin guard | same type mismatch | replaced in an earlier pass | not measured |
| `!startup` | adds a RUN key value for the running exe | correct already | none | not measured |
| `!geolocate` | resolves an approximate location from the public IP | correct already | none | not measured |
| `!listprocess` | process names, fenced or attached at 1990 chars | correct already | none | not measured |
| `!sysinfo` | host, user, IPv4, platform, memory, disk, admin flag, pid, all in-process | upstream spawned `systeminfo.exe` | replaced in an earlier pass | no process spawn |
| `!services` | service list with state | correct already | none | not measured |
| `!disks` | `DriveInfo` list with size and free space | correct already | none | not measured |
| `!netstat` | `IPGlobalProperties` connection table | correct already | none | not measured |
| `!env` | environment variables, fenced or attached | correct already | none | not measured |
| `!wifi` | `netsh wlan show profiles` and key contents | correct already | none | not measured |
| `!battery` | `SystemInformation.PowerStatus` | correct already | none | not measured |
| `!ipconfig` | `NetworkInterface` addresses | correct already | none | not measured |
| `!uptime` | `Environment.TickCount` | correct already | none | not measured |
| `!docker` | enumerates Docker artifacts on disk | correct already | none | not measured |
| `!unrootkit` | loads `unrootkit.dll` and invokes its removal routine | plugin came from a third party URL that could be repointed | embedded resource, SHA256 pinned; the catch block posted `Error removing rootkit!` and then `Command executed!`, claiming success on failure | failure no longer appends the success line |
| `!rootkit` | loads `rootkit.dll` and invokes its install routine | same URL exposure | embedded resource, SHA256 pinned | none measured (needs elevation) |
| `!password` | loads `PasswordStealer.dll` and invokes `Run` | same URL exposure | embedded resource, SHA256 pinned; refusal returns `string.Empty` instead of an unassigned return | none measured |
| `!help` | posts the command list | two entries described behaviour the code does not have | `!uacbypass` and `!prockill` strings corrected | not measured |

### Parity with the README table

The dispatch switch in `Discord rat/Program.cs` and the table in `README.md` are compared
mechanically: every `case "!name":` label in source against every `| \`!name\`` row in the README.

```
cases=74 readme=74
in source not in README: (none)
in README not in source: (none)
```

Both directions are empty, so there are no aliases hiding a missing handler and no documented
command without a case.

### Stub verdicts

Each command the earlier Python generation shipped as a stub was checked against the handler
body, not against the name.

| Command | Verdict | Evidence |
|---|---|---|
| `!prockill` | real | parses the argument as a pid first, otherwise a dictionary lookup over `Process.GetProcesses()` by exact name; eight protected names and this process's own pid are refused before any kill |
| `!kill` | real, different command | deletes a session channel by name, or every session on `all`; never touches a process |
| `!volume` | real | `SetMasterVolumeLevelScalar` then `GetMasterVolumeLevelScalar` readback; the reply carries the scalar, so a clamped or ignored write is visible |
| `!uacbypass` | real | SilentCleanup `SCHTASKS` chain; no `slui.exe` call anywhere in the file |
| `!disabledefender` | real | writes the tamper-protection keys and exclusions, turns realtime off, then reads `Get-MpComputerStatus` and reports what it saw |
| `!rootkit` | real | `EnsurePlugin("rootkit")` then reflection into the plugin's entry point; the payload does not reimplement the masquerade, the plugin does it |
| `!unrootkit` | real, one bug | entry-point invocation was already correct; the catch block appended `Command executed!` after the error, so a failed removal reported success. Fixed |
| `!audio` | real | `SoundPlayer` over the downloaded attachment, not a string reply |

`!prockill e` with no `e.exe` running kills nothing: the name path only matches processes whose
`ProcessName` equals the argument exactly, and a miss reports that nothing matched.

## Architecture

**Plugin loading.** Five assemblies are downloaded on first use and loaded with
`Assembly.Load(byte[])`. Before this pass the only integrity check was the TLS session to
`raw.githubusercontent.com/moom825/...`, which trusts a third party's account to keep serving
the same bytes. `PluginBaseUrl` now points at this fork, `dll_hash_holder` pins the SHA256 of
each of the five files, and `LoadDll` refuses a payload whose digest does not match. `EnsurePlugin`
wraps download plus verify and returns `bool`, so a failed plugin produces one channel message
and an early return instead of a `KeyNotFoundException` on the missing type. Every call site
uses `if (!await EnsurePlugin("x")) return;`.

**Owner check.** `ownerId` is read once, from `GET /oauth2/applications/@me` on the first
`READY`. That endpoint returns the owner of the application the token belongs to, so no
snowflake has to be baked into the payload and the builder UI needs no third field. A
`MESSAGE_CREATE` whose author is not `ownerId` is dropped and the author is warned exactly
once, tracked in `warnedAuthors`, so a misconfigured permission set is visible without
spamming the channel. If the lookup fails, `ownerId` stays null and the channel keeps
accepting any non-bot author rather than going dark on a transient REST failure.

**Gateway close codes.** `closeStatus` was read into a local and thrown away, so every drop
looked the same and the reconnect loop retried a rejected token forever. The code now lands
on `WsClient.lastCloseCode` and `FatalCloseCodes` holds `4004`, `4010`-`4014` and `4024`.
A fatal code logs and exits; everything else backs off 1/2/4/8/16/32/60 s with up to 20%
jitter. Verified live against `wss://gateway.discord.gg` with a bogus token:
`CloseStatus=4004`, `desc='Authentication failed.'`, so the numeric code is readable from the
`CloseStatus` property and no raw-socket rewrite is needed.

**Rate limits.** `Send_message` builds a fresh `StringContent` per attempt (a failed POST
cannot reuse one), honours `retry_after` from the 429 body with a 10 s ceiling, and retries
once. `Send_attachmentBuffer` does the same for one caller-owned buffer. `commandCooldownMs`
puts a floor between expensive repeats: `!screenshot` 1 s, `!ghost` 2 s, `!webcampic` 1 s,
`!getcams` 2 s, `!grabtokens` 2 s. The tick comparison is `unchecked(now - last)`, which
survives the 49.7 day `Environment.TickCount` wrap.

**HTTP.** One static `HttpClient` for the process lifetime, `DefaultConnectionLimit = 10`
(the default of 2 serialised attachment uploads behind each other) and
`Expect100Continue = false` (every POST paid a round trip before the body). No 30 s timeout:
`!backup` and `!download` move up to 200 MB through the same client.

**Documented as not done.** Webcam and token grabber logic live inside vendored DLLs and are
not editable from this repo; the DPAPI + AES-GCM path and the `CAP_ANY` to DirectShow change
would require shipping new assemblies. `!getcams` cannot be shown not to flash the LED
without a camera. `!audio` stays on `System.Media.SoundPlayer` rather than `NAudio` because
no `NAudio` build for net461 is vendored here.

## Reverted

| Attempt | Why it went in | Why it came out |
|---|---|---|
| `GC.GetAllocatedBytesForCurrentThread()` for the per-frame allocation measurement | precise, per-thread, no AppDomain monitoring needed | does not exist on net461. Build error `CS0117` on the payload's target framework. `AppDomain.MonitoringTotalAllocatedMemorySize` with `MonitoringIsEnabled = true` replaces it |
| `SocketsHttpHandler` with `PooledConnectionLifetime` | the modern way to bound connection reuse | net461 has no `SocketsHttpHandler` and no `PooledConnectionLifetime`. `ServicePointManager` is the only knob on that framework |
| The gate 2 wording "frames 2-10 allocation delta must be 0" | stated as the target | the JPEG encoder allocates about 120 KB per frame on its own; capture and scale are 0 but the encode cannot be. Reported as a split, `0 + ~frame size`, not as a pass |
| Port concurrency of 10 | the brief named 10 | measured 2.30x at 10 and 6.33x at 32 on the same 101 ports. 32 shipped; 10 kept only as the connection-limit constant for the REST client |
| A raw WebSocket read to get the numeric close code | assumed `CloseStatus` would only expose the enum name | a live probe returned `CloseStatus=4004` and `desc='Authentication failed.'`, so the existing receive path reads it directly |
| Including `stream.ToArray()` in the ghost frame budget | it was in the upstream code | it copies the entire JPEG every frame; `Send_attachmentBuffer` takes `GetBuffer()` plus the real length instead |
| The earlier "zero after the first frame" allocation row | optimistic reading of the first benchmark | the encoder's own output is real allocation. Row corrected with the `bench4` numbers |

## Anti-VM

The payload refuses to run inside a hypervisor unless the operator allows it. The gate is
`Discord rat/AntiVm.cs`, ported from the anti-virtualization module of
[AdvDebug/AntiCrack-DotNet](https://github.com/AdvDebug/AntiCrack-DotNet) (MIT). The
`AntiDebug` and `AntiInjection` modules of that project are deliberately **not** included:
they touch the CLR profiler interface and add AMSI surface with no benefit here.

`Joefreedy/Anti-VM` was evaluated and rejected: one file, one heuristic (CPU load through
OpenHardwareMonitorLib), no CPUID, no WMI, no MAC, no registry, unmaintained since 2021.

### Check table

| # | Check | API | Exact value that trips it |
|---|---|---|---|
| 1 | CPUID hypervisor bit | `CPUID.1:ECX[31]` through `cpuid.dll` | bit 31 set |
| 2 | CPUID hypervisor signature | `CPUID.40000000h` EBX/ECX/EDX | `VMwareVMware`, `VBoxVBoxVBox`, `Microsoft Hv`, `KVMKVMKVM`, `XenVMMXenVMM`, `prl hyperv`, `ACRNACRNACRN` |
| 3 | WMI manufacturer / model | `Win32_ComputerSystem` | combined string contains `vmware`, `virtualbox`, `virtual machine`, `hyper-v`, `kvm`, `qemu`, `parallels`, `xen`, `bochs` |
| 4 | WMI BIOS | `Win32_BIOS` | vendor contains `vmware`, `virtualbox`, `seabios`, `bochs`, `innotek`, `xen`, `qemu`, `parallels`; serial `0`, `VMware-*`, `VBOX-*` |
| 5 | MAC OUI | `NetworkInterface.GetAllNetworkInterfaces()` | `00:0C:29`, `00:50:56`, `00:05:69`, `08:00:27`, `0A:00:27`, `00:15:5D`, `52:54:00`, `00:16:3E` on an adapter that is up |
| 6 | Registry | `HKLM` | `VMware Tools`, `VirtualBox Guest Additions`, `VBoxService`, `VBoxGuest`, `Microsoft\Virtual Machine\Guest\Parameters` |
| 7 | Process scan | `Process.GetProcesses()` | `vmtoolsd`, `vmwaretray`, `vmwareuser`, `vboxservice`, `vboxtray`, `qemu-ga`, `qga`, `prl_tools`, `prl_cc`, `xenservice`, `xenguestagent` |
| 8 | Driver files | `File.Exists` | `vboxguest.sys`, `VBoxMouse.sys`, `VBoxSF.sys` under `System32\drivers` |
| 9 | RDTSC timing | — | not implemented, see below |
| 10 | GPU adapter | `Win32_VideoController` | name contains `VMware SVGA`, `VirtualBox`, `Microsoft Basic Render Driver`, `Hyper-V Video`, `Red Hat QXL`, `QEMU`, or a nonzero VRAM below 32 MB |

### Verdict logic

Two or more primary hits (checks 1-8) means VM. One primary hit plus the GPU check means VM.
One primary hit alone does not: a single guest artifact is too easy to leave behind on a
physical machine that once hosted a VM tool.

### Calibration — false positives found and fixed

The first run on the physical test box (`HP EliteBook 840 G6`, `HypervisorPresent=False`)
flagged three checks because VMware Workstation is installed on the host:

| Check | Hit | Fix |
|---|---|---|
| MAC OUI | `VMware Network Adapter VMnet1/VMnet8` host-only adapters carry `00:50:56` | adapters whose description is a host-only adapter are skipped |
| Registry | `vmci`, `vmx86` services are installed by Workstation on the host | removed from the primary list |
| Driver files | `vmci.sys` is installed by Workstation on the host | removed; only VirtualBox guest drivers remain |

After the fix the gate reports `IsVirtualized=False` and `PrimaryHits` is empty on that box.
`tests/AntiVmTests` enforces this: it reads `HypervisorPresent` and requires the gate to agree
with it, and it fails if any check throws.

### Sandbox gate (v1.5.0)

The hypervisor checks answer "is this a VM". They do not answer "is this an analysis farm", and
Cuckoo, CAPE, Joe Sandbox and the vendor sandboxes run on bare metal as often as not. `IsSandbox`
runs only when the hypervisor checks came back clean, so a normal launch pays nothing for it.

| Check | Evidence | Weight |
|---|---|---|
| Account name | `sandbox`, `virus`, `malware`, `cuckoo`, `cape`, `joe`, `admin`, `user` | strong |
| Host name | `SANDBOX`, `VIRUS`, `MALWARE`, `CUCKOO`, `CAPE`, `JOE` | strong |
| Guest tools | `vmtoolsd`, `vboxservice`, `qemu-ga`, `xenservice`, `prl_tools`, `sandboxie` running | strong |
| Working directory | `C:\agent\`, `C:\sandbox\`, `C:\cuckoo\`, `C:\analysis\` exists | strong |
| MAC set | every live adapter carries a virtual OUI | strong |
| Uptime | `Environment.TickCount` under 300000 ms | weak |
| Cursor | `GetCursorPos` unchanged across two seconds | weak |

Strong hits are fatal alone. The weak pair is fatal only together: a real desktop that booted two
minutes ago has a short uptime and a still cursor, and either signal alone would kill the payload
there. The mouse probe only runs when the uptime is short, so the two-second sleep is not on the
normal path. `GetCursorPos` is used rather than `GetLastInputInfo` because the sandbox controller
injects input, which keeps the idle timer reporting activity while no human is present.

Calibration found the same class of false positive the hypervisor checks had. The first run on the
physical test box hit `sandbox path` because `C:\Program Files\VMware\` exists there — VMware
Workstation installs it on the host — and the MAC check hit `00:50:56` on the VMnet host-only
adapters. Both were fixed rather than tolerated:

| Check | Hit | Fix |
|---|---|---|
| Working directory | `C:\Program Files\VMware\` on a Workstation host | removed; only directories a sandbox mounts its work from remain |
| MAC set | one VMnet adapter is enough to hit | the rule is now every live adapter virtual, which is what a guest looks like and a workstation host never does |

After the fix the gate reports `IsSandbox=False` with an empty hit list on that box. The check is
verified by reflection (`SandboxHits`, then `IsSandbox` with an out-parameter) rather than by
starting a payload, so the verification cannot exit the shell that runs it.

### Timing check is not a trigger

`TimingCheck()` returns `false` unconditionally. A reliable RDTSC/CPUID delta needs a
bare-metal baseline per CPU family; an uncalibrated threshold flags old or thermally throttled
laptops. The check stays in the file with that comment so nobody re-adds a broken version.

### CPUID shim and the Option B fallback

.NET Framework 4.6.1 has no managed CPUID (`X86Base.CpuId` is .NET Core 3.0+), so checks 1
and 2 P/Invoke `cpuid.dll`, a five-line shim built from `Discord rat/native/cpuid_x64.c`
(`NativeCpuid`, `__cpuidex`). CI compiles it with `cl.exe` before the payload build, the
csproj embeds it as the `cpuid.dll` resource, and `AntiVm` extracts it to `%TEMP%` on first
call. The csproj defines `CPUID_NATIVE` only when `native/cpuid.dll` exists, so a local build
without a C++ toolset still compiles and runs the remaining eight checks. That is the
documented Option B fallback, and it is what the local verification run used.

### Runtime behaviour

`Program.Main` runs the gate before anything else:

- not a VM: normal start
- VM and neither override is set: `Environment.Exit(0)`, no console output, no file, no network
- VM with `RAT_ALLOW_VM=1` or a builder build that baked the override: one line appended to
  `%APPDATA%\Microsoft\Windows\rat.log`, then normal start

The override is the exact string `1`. One value, documented here and in
`docs/TROUBLESHOOTING.md`.

### Known bypasses

The gate raises cost, it is not undetectability.

- `VBoxManage modifyvm <name> --paravirt-provider none` clears the CPUID leaf
- `.vmx`: `hypervisor.cpuid.v0 = "FALSE"` clears the CPUID leaf in VMware
- a custom MAC OUI defeats check 5
- removing guest tools defeats checks 6, 7 and 8
- a patched WMI provider defeats checks 3 and 4

## Live verification

The harness is `tests/CommandVerifier` — a .NET Framework 4.6.1 console app that uses the same
transport as the payload (raw `ClientWebSocket` for the gateway, `HttpClient` for REST, no
Discord.Net). It connects with the bot token, finds the bot's `session-N` channel, posts each
command as the owner account, and reads the bot's reply from the gateway stream.

Two behaviours in the payload were found by this pass and fixed:

| Finding | Evidence | Fix |
|---|---|---|
| IDENTIFY used `intents = 32767`, which omits `MESSAGE_CONTENT` (`1 << 15`) | an A/B probe identified with 32767 and then with 33281 and posted the same marker both times: 32767 delivered the event with empty content, 33281 delivered the marker | `intent = 33281` (`GUILDS | GUILD_MESSAGES | DIRECT_MESSAGES | MESSAGE_CONTENT`) |
| `CreateHostingChannel` always created a new `session-N`, so `!rootkit`'s relaunched copy would open a second channel and the operator's channel would go silent | reading the handler; the payload has no state file at all | `state.dat` under `%APPDATA%\Microsoft\Windows` is read first and reused when the channel still exists |

`!uacbypass` reported only "Command executed!" from the parent. The payload now accepts
`--elevation-probe <channel>` and the SilentCleanup `windir` injection passes it, so the
elevated child posts its own `IsUserAnAdmin()` result (`elevated=True/False`) back to the
channel. "Task created" is no longer the whole answer.

Live results are recorded in `docs/LIVE-VERIFICATION.md`. The pass ran in bot-token mode
(`RAT_VERIFY=1`) and proved one command end to end: `!sysinfo` returned the host name, core count,
memory and disk percentages, the admin flag, and its own pid, which matched the pid the verifier
launched. The operator then aborted the remaining 73 commands to protect the bare-metal host —
`!bluescreen`, `!shutdown`, `!restart`, `!logoff`, `!disabledefender`, `!rootkit` and `!cleantemp`
would have ended the session, deleted files, weakened Defender, or loaded a kernel component on a
machine that is not a throwaway VM. No `PASS` is claimed for any command that was not observed. The
harness, the intent fix, the session-continuity fix and the `RAT_VERIFY` bypass are committed; the
live table stays at 1 pass and 73 skips by operator decision, not by defect.

`RAT_VERIFY=1` is dev-only and exists so the verifier can work without the owner's user token. It
makes the payload accept a bot-authored command and skips the owner check, so it must never be set
on a deployed build: any bot-authored message in the session channel would then be executed.
