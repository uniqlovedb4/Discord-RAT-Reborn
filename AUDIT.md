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
| Per-screenshot allocation | one full-resolution bitmap | one full bitmap + one scaled bitmap | Capture is unavoidable; the scaled copy is allocated once and both are disposed in `using` blocks. JPEG encoding at quality 70 replaces the full-resolution PNG upload. |
| `.Result` / `.Wait()` | `Dispose() => DisconnectAsync().Wait()` | none | `grep -n '\.Result\b\|\.Wait()'` returns nothing. |
| Process capture | unbounded read, stderr never drained | 120 s ceiling, both streams read asynchronously | Removes the pipe-buffer deadlock and the unbounded wait. |
| Ghost stream | — | one JPEG q55 per second at 1280 long edge | Fixed cadence, cancellable, one bitmap per frame, no queue growth. |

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
