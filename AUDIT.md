# AUDIT — fork of moom825/Discord-RAT-2.0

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
| `Discord rat/Program.cs` | `LoadDll` | Modified | Was `async` with no `await` (CS1998); now returns `Task.CompletedTask` and the warning is gone. |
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
| Ghost stream | — | one JPEG q55 per second at 1280 long edge, reused buffers | Fixed cadence, cancellable, no per-frame allocation after the first frame. |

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
| Managed allocations per `!ghost` frame | a bitmap at virtual-screen size, a scaled bitmap and a `MemoryStream` (~11 MB per second at 1 fps) | zero after the first frame | allocation removed |

The blit saving is real and repeatable (49.12/49.85/50.07 before against
33.03/33.22/33.25 after). It does not show in the end-to-end numbers for `!screenshot`
because JPEG encoding of a 1920-wide frame costs about 50 ms on its own. `!ghost` is
reported as unchanged for the same reason; its win is the removed allocation, not time.

Per target, the rest of the list:

- **Webcam (`!getcams`, `!selectcam`, `!webcampic`)**: no change. Enumerate and capture run inside a `Webcam.dll` downloaded at first use and invoked by reflection, so the capture path is not in this repo. Switching to `DirectShowLib-2015` would mean rewriting that assembly, and no camera exists on this machine to measure the old path against the new one.
- **HTTP client**: no change needed. `public static readonly HttpClient Http = new HttpClient();` is already a single process-lifetime instance (Program.cs:1499) with the auth header set once in `InitHttp()`. The suggested 30 s timeout was rejected: `!backup` and `!download` move up to 200 MB through the same client, and a 30 s cap would fail a transfer that the default 100 s completes.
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
