# `.meta` files and native plugins

- **Every new file needs its `.meta`** with a fresh GUID, committed with it. Without one Unity silently ignores the file
  in the game that installs the package. Folders that start with a dot or end with `~` are the exception.
- **Native plugins ship with `enabled: 0` for every platform** in the package's `.meta`: `.java`, `.mm`, `.aar`, `.so`,
  `.framework`, anything under `Plugins/{Android,iOS}/`. `Editor/PlayScopeNativePluginInstaller.cs` copies them into the
  game's `Assets/Plugins/` and sets their platform and CPU there. It is the only place that enables them.
- **For the `.so` the source of truth is `.github/workflows/gen_so_meta.py`**, not the committed `.meta`. CI writes the
  files again on every native rebuild, so fix the generator, never only its output.

## Why

With `enabled: 1` Unity registers both the package's file and the installer's copy, and an Android build stops with
"Found plugins with same names and architectures". That shipped in v0.6.0. Correcting the three `.meta` files by hand
did not last: the next native rebuild wrote them wrong again, and v0.6.9 and v0.6.10 broke builds the same way. The
generator was fixed in v0.6.11.

## Before merging a change under `Plugins/{Android,iOS}/`

1. Open every new or changed `.meta` there.
2. `Any`, `Editor` and every platform block say `enabled: 0`.
3. For a `.so`, `gen_so_meta.py` itself writes `enabled: 0`.
