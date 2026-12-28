# ps-18 — SDK tests run from the command line

## Context

- `Tests/Editor/` holds 9 classes with 69 `[Test]`/`[TestCase]` lines; `Tests/Runtime/` holds an asmdef and no script. No
  workflow compiles C# or starts a test (`.github/workflows/build-native.yml`, `release.yml`).
- `.claude/tools/` holds `check.py` only: standard library, `--repo` defaulting to `parents[2]`, exit codes in the
  docstring. The macOS machine's `python3` is 3.9.6.
- `package.json` names UniTask by a git address without a version, so a game gets UniTask's newest state. The newest tag of
  UniTask on 2026-12-28 is `2.5.12`.
- 6000.3.9f1 ships `com.unity.test-framework` 1.6.0 as a built-in package.
- `DeviceIdentityTests` writes, and deletes, the real `device.json` under `Application.persistentDataPath`
  (`Tests/Editor/DeviceIdentityTests.cs:18-39`): two runs on one machine would share that folder.
- `PlayScopeVersionChecker` starts on every editor load (`Editor/PlayScopeVersionChecker.cs:34-37`), stores its answers in the
  user's `EditorPrefs`, and its dialog's answer 0 calls `Client.Add` with the released version (line 135). What that dialog
  answers in batch mode was not verified; if 0, a run would replace the package under test. D7 closes this.
- `PlayScopeNativePluginInstaller` copies `Plugins/` into the opened project's `Assets/Plugins` (`:46`, `:81`), so the host
  project gets files written into it. `PlayScopeBuildInfoGenerator` writes only during a player build.
- The clock is read in 16 files of `Runtime/` (`DateTime.UtcNow`, `DateTimeOffset.UtcNow`, `Stopwatch.GetTimestamp`); HTTP is
  sent in one place, `UploaderWorker.SendRequestAsync` (`:383`); the data folder is built in two,
  `PlayScopeDirectory.BuildRoot` (`:15`) and `PlayScopeCrashCollector.PreInit` (`:54`).
- Not run by the preparation: nothing here was compiled. No earlier test run exists.

## Acceptance criteria

- AC1. The steps are `preflight` (which Unity 6000.3 was found), `compile` and `test [--filter <Class>]`; `--repo <path>`
  runs them on another checkout.
- AC2. A small host project references the package by path, adds UniTask at a fixed version and lists the package under
  `testables`. It asks for Unity 6.3 LTS (6000.3), the package's minimum. A game that installs the package never sees it:
  its folder starts with a dot or ends with `~`, so Unity ignores it.
- AC3. `test` runs the EditMode tests in batch mode, prints the failed ones with their messages and ends with a code other
  than 0 when one fails, when the code does not compile, or when no test ran.
- AC4. The same command works on Windows and on macOS and finds the editor by itself: Unity Hub's folder or a path given to
  it. Without a 6000.3 it says so and stops.
- AC5. It runs beside an open Unity editor and beside a second copy of the repository.
- AC6. The storage folder, the clock and the HTTP sender can be replaced in a test, with no change for a game.
- AC7. How to run it is written down in `.claude/CLAUDE.md`, and the lines there and in the protocol that say the command
  does not exist yet are gone.

## Design

**The tool**

- D1 — `.claude/tools/unity.py`, one file, standard library, Python 3.9 syntax, same shape as `check.py` — the sibling
  tool, and the `python3` found here is 3.9. Exit codes: `0` ok; `1` compile errors, failed tests or no test ran; `2` no
  usable editor, or `--repo` is not a checkout (its `package.json` does not name `com.playscope.sdk`); `3` Unity stopped for
  another reason (licence, project locked, packages not resolved, time limit).
- D2 — The script **writes the host project itself**, into `<repo>/.unity-host/`, on every `compile` and `test`; nothing of it
  is committed — the project is two small files, Unity and the plugin installer write into it, and with `--repo` a checkout
  that has no template still works. The files, rewritten only when their content differs:
  - `Packages/manifest.json`: `com.playscope.sdk` = `file:../..`; `com.cysharp.unitask` =
    `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask#2.5.12` (a direct dependency of the
    project wins over the package's own); `com.unity.test-framework` = `1.6.0`; the modules a new project has, each `1.0.0`:
    `com.unity.modules.` + accessibility, ai, androidjni, animation, assetbundle, audio, cloth, director, imageconversion,
    imgui, jsonserialize, particlesystem, physics, physics2d, screencapture, terrain, terrainphysics, tilemap, ui,
    uielements, umbra, unityanalytics, unitywebrequest, unitywebrequestassetbundle, unitywebrequestaudio,
    unitywebrequesttexture, unitywebrequestwww, vehicles, video, vr, wind, xr; and `"testables": ["com.playscope.sdk"]`.
    A module that is not listed is off in the project, hence the list. No other package: the runtime depends on no optional
    one (`CLAUDE.md`). If the editor still turns on the new input system and the compile misses `UnityEngine.InputSystem`
    (`PlayScopeMonoBehaviour.cs:3`), add `com.unity.inputsystem` at the version the editor recommends and say so in the result.
  - `ProjectSettings/ProjectVersion.txt`: `m_EditorVersion:` with the 6000.3 version that was found.
  - an empty `Assets/`, and a `.gitignore` holding `*`: the folder hides itself from git in any checkout, also one whose own
    `.gitignore` does not know it.
- D3 — Finding the editor: `--unity <path>` first (the executable, or on macOS the `Unity.app`), then the environment
  variable `PLAYSCOPE_UNITY`, then Unity Hub's folders: `/Applications/Unity/Hub/Editor` or
  `%ProgramFiles%\Unity\Hub\Editor`, and the folder named in Hub's `secondaryInstallPath.json`
  (`~/Library/Application Support/UnityHub/`, `%APPDATA%\UnityHub\`; its content is one JSON string, empty when unset). In
  each: `<version>/Unity.app/Contents/MacOS/Unity` or `<version>\Editor\Unity.exe`. The highest `6000.3.*` wins, compared as
  numbers. The version of a given path is read from the path's folder name, otherwise from `<executable> -version`. A given
  path that is missing or not 6000.3 stops with `2` and never falls back to another editor. Nothing found: prints that no
  Unity 6000.3 was found, the folders it looked in, the versions that are there, and `--unity`.
- D4 — `preflight` prints the version and the path and starts no project. `compile` starts Unity with
  `-batchmode -nographics -quit -projectPath <host> -logFile <log>`. `test` starts it with
  `-batchmode -nographics -runTests -testPlatform EditMode -testResults <xml> -projectPath <host> -logFile <log>`, plus
  `-testFilter <Class>` when asked, and **without `-quit`** (known on the card). Logs and results go to
  `.unity-host/Logs/`; the old result file is deleted before the start, so a stale one is never read.
- D5 — What is printed. Compile errors: each distinct `file(line,col): error CSxxxx: message` line of the log once; they
  decide `1` whatever Unity's own code is. Tests: read from the NUnit XML; each failed case with its full name and
  message, then one line `passed / failed / skipped / total`. No result file and no compile error → `3`; `0` tests ran →
  `1` with "no test ran" and the filter. Known stops are named in words: the project is already open, no licence, packages not
  resolved. Any other: the last 30 lines of the log. Every failure prints the path of the log.
- D6 — One Unity start may take 540 s, then the script ends its own process and exits `3`, telling to run again (the import
  continues from the `Library` that is there): a caller's limit is 600 s (protocol §The tools), and a killed caller would
  leave an editor behind that locks the project. The same clean-up runs on Ctrl-C and on SIGTERM. The limit is per start, so
  the first run in a checkout, which fetches the packages and imports, is a `compile` in a call of its own; `CLAUDE.md` says
  so, and once the `Library` is there `compile && test` fit one call. It never touches another Unity process.
- D7 — `PlayScopeVersionChecker`'s static constructor returns at once when `Application.isBatchMode` — see *Context*; a
  batch run has nobody to answer. The menu items stay. A game's build server notices it: a line in the changelog.

**The three seams**

- D8 — **Folder.** `PlayScopeDirectory` gets `internal static void UseRoot(string root)`: sets the existing `_root` (`null` =
  the game's own folder again, built on the next read) and drops the cached size of `StorageQuotaManager` through its
  existing `InvalidateSizeCache()` (`StorageQuotaManager.cs:48`). No new static field. `PlayScopeCrashCollector.PreInit` takes
  `Path.Combine(PlayScopeDirectory.Root, "crash")` and returns early only while its directory is still that one; in a game
  the root never changes, so the path and the single creation stay as they are.
- D9 — **Clock.** New `Runtime/Internal/ISdkClock.cs`: `DateTime UtcNow { get; }` and `long Timestamp { get; }` (ticks of
  `Stopwatch`, converted with `Stopwatch.Frequency` as today), and `SystemClock.cs`, sealed, returning `DateTime.UtcNow` and
  `Stopwatch.GetTimestamp()`. `PlayScopeRuntime` holds the one of the process: `internal static ISdkClock Clock { get; set; }
  = new SystemClock();` — the rule names `PlayScopeRuntime` as the place for what a process has one of. Every
  `DateTime.UtcNow`, `DateTimeOffset.UtcNow` and `Stopwatch.GetTimestamp()` of `Runtime/` reads it at the moment of the call,
  arithmetic and formats unchanged. Not a constructor parameter: static classes (`SessionFiles`, `SessionRecovery`,
  `UlidGenerator`) have none, and the two coalescers live as long as the process and would keep the old clock.
  Two clocks stay: wall time for stamps, monotonic for durations.
- D10 — **Sender.** New `Runtime/Internal/IUploadSender.cs`: `UniTask<(int Status, string Body)> SendAsync(string url, byte[]
  gzipBody, string sdkKey, CancellationToken token)`, and `UnityWebRequestSender.cs`, sealed, with the body of today's
  `SendRequestAsync` unchanged: headers, 30 s limit, a connection error thrown for the uploader to catch.
  `UploaderWorker` takes it as its last constructor parameter; `PlayScopeRuntime` passes its `internal static IUploadSender
  Sender { get; set; } = new UnityWebRequestSender();`, so a test that starts the whole runtime stays off the network too.
- D11 — `UploaderWorker.ProcessQueueAsync` becomes `internal`: a test runs one pass itself instead of waiting for the loop.
  With a sender that answers at once the pass completes synchronously and needs no player loop.
- D12 — `Tests/Editor/SdkTestEnvironment.cs`, `IDisposable`: a folder of its own under `Path.GetTempPath()`, a clock moved by
  hand and a sender that records its calls and answers a set status; `Dispose` puts folder, clock and sender back and deletes
  the folder. The test asmdef adds the reference `UniTask`.

## Units

- U1 — the tool: `.claude/tools/unity.py`, and the batch-mode return in `Editor/PlayScopeVersionChecker.cs` with its line in
  `Documentation/changelog.md`. First run of the 69; a red one is explained here: a fault of the test is fixed in the test, a
  fault of the SDK in the SDK, as a commit of its own with a changelog line. No test is left red, switched off or weakened: a
  fault whose repair changes what a game gets beyond this card stops the build with `request_input` — AC1–AC5.
- U2 — the folder: `PlayScopeDirectory.cs`, `PlayScopeCrashCollector.cs`; `SdkTestEnvironment.cs` with the folder only;
  `DeviceIdentityTests` moves onto it, its saving and restoring of the real file goes — AC5, AC6.
- U3 — the clock: `ISdkClock.cs`, `SystemClock.cs`, the reads of `Runtime/` (`PlayScope.cs`, `Core/Session/` three files,
  `Internal/`), the clock of `SdkTestEnvironment` — AC6.
- U4 — the sender: `IUploadSender.cs`, `UnityWebRequestSender.cs`, `UploaderWorker.cs`, `PlayScopeRuntime.cs`, the sender of
  `SdkTestEnvironment`, the test asmdef, `Tests/Editor/UploaderWorkerTests.cs` — AC6.
- U5 — the words: `.claude/CLAUDE.md` §Commands (the remark "made by the card PS-18; not there yet" goes; `preflight`,
  `--filter`, `--repo`, `--unity`, the first run needs the network and takes minutes, `.unity-host/` may be deleted);
  `.claude/taktcrew/protocol.md` §The tools of this repository (the whole point "`unity.py` is made by the card …" goes) and
  §A red that is not the card's (the sentence "The base has no `unity.py` yet …" goes: every card's base is `main` or cut from it later, with the file); `.claude/skills/tc-build/SKILL.md`
  Step 1 (the half-sentence about the card that makes `unity.py`) — AC7.

New `.cs` files are committed with the `.meta` Unity writes on `compile`.

## Unchanged

- Where a game's data lies, and every file name and format in it, so that an updated game finds its old session.
- What is sent: address, headers, body, 30 s limit, and which statuses retry or go to `dead_letter`.
- Durations come from the monotonic clock, stamps from the wall clock (`PlayScopeRuntime.cs:33-39`, `WriterWorker.cs:22-25`).
- The public API, and the 24-hour update check and its menu items in an editor a person opened.
- The package's `.meta` files and native plugins: a run leaves `git status --short` empty.
- `Editor/PlayScopeSessionCacheMenu.cs` builds the game's folder by itself and stays so.

## Verification

- AC1 — observed: `preflight`, `compile`, `test`, `test --filter UploadStateTests` (fewer tests than the whole run), and
  `compile --repo <path>` run from a copy of the script outside the repository.
- AC2 — observed: `compile` ends `0`; `Packages/packages-lock.json` in the host names the package as `local` and UniTask with
  the hash of `2.5.12`; `git status --short` is empty afterwards.
- AC3 — observed, each undone at once: an assertion broken → its name and message, not 0; a syntax error → its line, not 0;
  `--filter NoSuchClass` → "no test ran", not 0; the untouched code → 0.
- AC4 — observed on macOS: found without a path; found through `--unity`; `--unity` with an editor of another version → `2`
  and a sentence. Windows is under *Left for a person*.
- AC5 — observed: `test` in this checkout while a second one runs at the same time through `--repo` on a copy of the
  tracked files in `BOARD_ATTEMPT_TEMP`; both end `0`. Beside an open editor: *Left for a person*.
- AC6 — `UploaderWorkerTests` (new), which passes only when folder, clock and sender are all replaced:
  - `ServerBusy_ChunkIsKept_AndSentAgainOnlyAfterTheWait`: `503`, a second pass at once sends nothing, a pass 7 s later sends
    again. Without it players' phones would hammer a server in trouble, or lose the recording, and nobody would see it.
  - `ChunkFailingForSevenDays_GoesToDeadLetter_AndIsNotSent`: the clock moved by 7 days. Without it a chunk nobody accepts
    would be sent for ever from the player's phone. `RetryTtlTests` repeats that condition inside the test and cannot see it.
  - `DeviceIdentityTests` (existing) on the replaced folder. After the units, a search of `Runtime/` finds
    `DateTime.UtcNow`, `DateTimeOffset.UtcNow` and `Stopwatch.GetTimestamp` in `SystemClock.cs` only (comments apart).
- AC7 — observed: a search of `.claude/` for `PS-18`, `not there yet`, `no test command`, `` no `unity.py` yet `` and `` makes `unity.py` `` finds
  nothing, and `.claude/CLAUDE.md` names the three steps.
- Unchanged — file formats: `DeviceIdentityTests`, `UploadStateTests`, `SessionRecoveryTimestampTests`; retry and dead letter:
  `UploaderWorkerTests`; masks: `PiiValueScannerTests`; the gate and rotation lock: `RotationGateResetTests`. The body of the
  request and the two kinds of clock are proven by reading the diff: moved lines, no changed arithmetic.

## Left for a person

- Windows: `preflight`, `compile` and `test` on a machine with 6000.3.
- A run while a Unity editor with another project is open.
- A game on an Android phone after the update: the session is recorded, uploaded, and a native crash still arrives.
- iOS is not built or checked; the crash folder's path is shared code, its value there is the same. The rule that iOS waits,
  asked for in the card's comment, already stands in `.claude/CLAUDE.md` §What holds always and in the protocol.

## Out of scope

- CI that runs the tests: it needs a Unity licence there; the card asks for a command.
- Code under `UNITY_ANDROID && !UNITY_EDITOR`, Java and C++: the editor compiles none of it.
- Unity's own `Time.*` (`MetricsSampler`, `SceneLoadProgressTracker`) and the waits of the worker loops: a test drives a pass
  directly instead.
- Replacing `RetryTtlTests` and `UploadStateTests.DeadLetterCodes_MatchSpec`, which test a copy of the code: possible once the
  seams exist, not asked by the card.
