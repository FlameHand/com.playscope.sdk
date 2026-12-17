# PlayScope SDK for Unity

Session recording and diagnostics SDK for Unity games: event pipeline, local
storage and upload to PlayScope.

This repository is a Unity project with the SDK embedded as a UPM package.
The package is what ships; the project around it is the development host.

## Layout

```
Packages/com.playscope.sdk/   the UPM package (Runtime, Editor, Tests, Plugins, Documentation, Samples~)
Packages/manifest.json        host project dependencies
ProjectSettings/              host project settings (Unity 2021.3)
Assets/                       host-only scratch space, nothing here ships
.github/workflows/            release and native-library build pipelines
```

## Install

Add the package by git URL (**Window → Package Manager → ＋ → Add package from
git URL…**) or in `Packages/manifest.json`:

```json
"com.playscope.sdk": "https://github.com/FlameHand/com.playscope.sdk.git?path=/Packages/com.playscope.sdk#vX.Y.Z"
```

`?path=` must come before `#tag`. Pick the tag from
[Releases](https://github.com/FlameHand/com.playscope.sdk/releases). Releases
up to `v0.6.40` kept the package at the repository root and are installed
without `?path=`.

Integration steps are in
[Documentation/integration-guide.md](Packages/com.playscope.sdk/Documentation/integration-guide.md).

## Development

Open the repository root in Unity 2021.3. The package is picked up as an
embedded package, so edits under `Packages/com.playscope.sdk/` compile in
place and its tests show up in the Test Runner.

## Releases

Every push to `main` that changes `Packages/com.playscope.sdk/` bumps the
PATCH version, rebuilds the Android native library when its source changed,
and tags `vX.Y.Z`. Changes to the host project alone do not cut a release.
