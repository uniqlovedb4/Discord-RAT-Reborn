# Changelog

All notable changes to this fork are recorded here. Version numbers follow the payload, not the
builder; both projects are versioned together.

## v1.2.0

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
