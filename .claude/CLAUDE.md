# PlayScope SDK

A Unity package, `com.playscope.sdk`: it records a game's session (events, state, metrics, errors, crashes), keeps it on
the device and uploads it to PlayScope. It runs inside other people's games.

**This repository is public**, its branches and pull requests too. No customer's or game's name, no server address, no key
and no internal plan goes into code, documents, commits or pull requests.

## Layout

The root of the repository is the root of the package.

| Path | What |
|---|---|
| `Runtime/PlayScope.cs` | the public API |
| `Runtime/Internal/` | the pipeline: queue, writer, uploader, recovery, sampler, lifecycle, watchdog, masks, native bridges |
| `Runtime/Core/`, `Runtime/Storage/` | session identity and files; the folders on disk |
| `Editor/` | the plugin installer, the symbol uploader, the settings menu, the version check |
| `Plugins/Android/`, `Plugins/iOS/` | Java, Objective-C++ and the C++ crash handler with its built `.so` |
| `Tests/Editor/` | EditMode tests |
| `Documentation/` | what a developer reads; `changelog.md` gets a line for whatever a game notices |
| `Samples~/`, `.github/`, `.claude/` | Unity ignores them, so they need no `.meta` |

A new file that a game should not import goes under a folder that starts with a dot or ends with `~`.

## Branches and releases

- `main` is the default branch. **Every merge into it releases a new version**: CI rebuilds the libraries when their source
  changed, raises the patch version, tags and publishes. Pull first: CI pushes to `main` after every merge.
- `package.json` and `SdkVersion` in `PlayScopeRuntime.cs` are changed by CI only. A minor or major version is set by the
  `Release SDK` workflow with its `version` input.
- The backend, the dashboard and the ingest contract live in the platform's repository. A change of the wire format needs
  a change there first: the backend must accept what a new SDK sends, and keep accepting what the old ones send.

## Commands

```
python .claude/tools/check.py                  # .meta pairing, native plugins, secrets; git only
python .claude/tools/unity.py preflight        # which Unity 6000.3 was found; starts nothing
python .claude/tools/unity.py compile          # imports and compiles the package
python .claude/tools/unity.py test             # EditMode tests; --filter <Class> runs one class
```

`unity.py` finds the editor in Unity Hub's folders, or takes it from `--unity <path>` or `PLAYSCOPE_UNITY`; `--repo <path>`
runs a step on another checkout. The first run in a checkout needs the network and takes minutes, so make it a `compile`
in a call of its own. The host project it writes, `.unity-host/`, is hidden from git and may be deleted.

## What holds always

- The minimum Unity version is 6.3 LTS (6000.3). Runtime code depends on UniTask and on no optional Unity package.
- The SDK never throws into the game and never blocks its main thread.
- Personal data is masked on the device before anything is sent.
- A session ends after 5 minutes in the background. The SDK does not know the customer's plan.
- **iOS is not built or checked for now.** Work that needs it is a card of its own.

Rules: `.claude/rules/coding_rules.md` for C#, `.claude/rules/native_plugins.md` for `.meta` files and native plugins.
Cards of the TaktCrew board follow `.claude/taktcrew/protocol.md` and the `tc-*` skills.
