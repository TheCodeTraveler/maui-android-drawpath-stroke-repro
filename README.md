# [Android] Graphics `DrawPath` strokes with an earlier gradient fill instead of `StrokeColor`

On Android, after a gradient fill (`SetFillPaint` with a gradient, then `FillRectangle` or another fill), `ICanvas.DrawPath` ignores `StrokeColor` and keeps stroking with that gradient until the next `SetFillPaint`, `RestoreState` or `ResetState`. iOS uses the gradient for one fill or stroke only, so `DrawPath` after the fill strokes with `StrokeColor`. `DrawLine` on the same Android canvas, and `DrawPath` on Windows and Skia, always use `StrokeColor`. Typical victim: a `GraphicsView` drawable that fills a gradient area and then strokes a line with `DrawPath`.

Regression in Microsoft.Maui.Graphics 10.0.70 (dotnet/maui#22208). Present in 11.0.10 and on `main`: dotnet/maui#40902 (2026-11-30) moved the code, and the defect remains.

## Reproduce locally

Android needs an x86_64 google_apis emulator (API 36 and 28 tested in CI), booted and visible to `adb`. iOS runs on a simulator in CI (`ci/run-ios.sh`).

```bash
dotnet workload install maui-android && dotnet build DrawPathRepro.csproj -c Release -p:TargetFrameworks=net11.0-android && bash ci/run-app.sh 36 && python3 ci/assert-results.py --platform android --api 36 --dir artifacts/api-36
```

The emulator must be an API 36 x86_64 image: the csproj pins `android-x64` and the assert checks the API level.

The app draws offscreen on a `PlatformBitmapExportContext(200, 100)`, reads pixels back and logs `RESULT key=value` lines and a `DONE` marker.

## Observed vs expected

Each case uses a fresh 200x100 canvas. The gradient is white to yellow, bounded by `(0, 0, 200, 100)`, and `FillRectangle(0, 50, 200, 50)` fills only the bottom half. Then `StrokeColor = Red`, `StrokeSize = 10`, and one stroke at `y = 30` (`DrawPath` or `DrawLine`) over pixels the fill never touched. The app logs the pixel at `(100, 30)` before the stroke (expected `#00000000`) and after it, and the fill pixel at `(100, 95)`.

| Platform: `DrawPath` after the gradient fill | Observed | Expected |
| --- | --- | --- |
| Android | opaque, equals the fill pixel at `(100, 95)`, not red | red |
| iOS | red (the gradient is used once) | red |

`DrawLine` after the same fill is red on both platforms.

## Versions

- .NET SDK 11.0.100 or a later patch (`global.json`), `net11.0-android`, Release, `SupportedOSPlatformVersion` 24
- Microsoft.Maui.Controls 11.0.10 (asserted by `assert-results.py`)
- iOS: `net11.0-ios`, `SupportedOSPlatformVersion` 15.0, Xcode 27.2; the simulator runtime is the newest available one and is recorded in `artifacts/ios/versions.txt`
- Each run records `dotnet --version`, `dotnet workload list`, the resolved Controls version and the emulator fingerprint in `artifacts/api-N/versions.txt`, shown in the job summary

## What CI runs

One app. Android runs on one emulator per API level (36, 28); iOS runs on a simulator and is the control platform. `ci/assert-results.py` checks the logged rows and writes `results.json` and a job-summary table (expected vs observed). A job fails if the app did not reach `DONE`, the platform, API level or Controls version differs, or any row is missing.

| Kind | What it does | Expected |
| --- | --- | --- |
| bug (Android) | gradient `FillRectangle` on the bottom half, then `DrawPath` at `y = 30` | before: transparent. After: opaque, matches the fill pixel, not red |
| control (iOS) | the same case on iOS | red |
| control | the same fill, then `DrawLine` at `y = 30` | red |
| control | no earlier fill, then `DrawPath` | red |
| fix | `SaveState` / `RestoreState` around the fill, then `DrawPath` | red |
| fix | `SetFillPaint(solid)` after the fill, then `DrawPath` | red |

Every case also requires the stroke row to be transparent before the stroke and opaque after it, so a `DrawPath` that draws nothing cannot pass the bug row. The workflow is green only when Android shows the bug, every Android control and fix row is clean on both API levels, and every iOS row is red-stroked. The iOS job shows on a simulator that iOS strokes with `StrokeColor` in the same case.

CI: [run 47291439917](https://github.com/TheCodeTraveler/maui-android-drawpath-stroke-repro/actions/runs/47291439917)

Upstream issue: [dotnet/maui#41295](https://github.com/dotnet/maui/issues/41295)

## Root cause

`src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs`. The file changed on `main` (dotnet/maui#40902, 2026-11-30), and the defect remains:

- 11.0.10: [`PlatformDrawPath`, lines 547-563](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs#L547-L563).
- `main` at [d79798c](https://github.com/dotnet/maui/blob/d79798c9b186813e3fa2bd14796b929c2a327301/src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs#L573-L592): the same branch now lives in `DrawPlatformPath` (lines 578-592), reached from `PlatformDrawPath` (573-576).

Both stroke with `GetFillPath` plus `FillPaintWithAlpha` for as long as `_shader != null`:

- `_shader` is cleared only by `SetFillPaint`, `ResetState` and `RestoreState` (11.0.10 lines [207-216](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs#L207-L216), [669-674](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs#L669-L674), [679-682](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs#L679-L682); on `main` lines 238-242, 754-755 and 760-761). Fill operations such as `FillRectangle` never clear it, and neither does `SaveState`, so the gradient stays "current".
- iOS ([`MaciOS/PlatformCanvas.cs`](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/MaciOS/PlatformCanvas.cs#L583-L616)) `DrawGradient` disposes and clears `_gradient` (and `_paint`) after every gradient fill, so the gradient is used once; `PlatformDrawPath` ([893-910](https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Graphics/src/Graphics/Platforms/MaciOS/PlatformCanvas.cs#L893-L910)) checks `_gradient`. The iOS job in this repo runs that case on a simulator and the stroke is red. Windows and Skia always stroke with the stroke paint.
- MAUI's own `ShapeDrawable` wraps its fill and stroke in `SaveState`/`RestoreState`, so MAUI's tests don't hit it. Only user `IDrawable`s do.

## Recommended fix

Make the shader one-shot like iOS: set a flag when `SetFillPaint` creates a shader, clear it in every `Fill*` operation and in `PlatformDrawPath` after use, and stroke with the shader only while it is set. That keeps `ShapeDrawable.DrawStrokePath` (`SetFillPaint(stroke)` right before `DrawPath`) working. Longer term, give stroking its own paint so `DrawPath` never reads the fill paint. Add a Graphics test: gradient `FillRectangle`, then `DrawPath` with `StrokeColor`.

User-code workarounds (the fix rows): wrap the fill in `SaveState`/`RestoreState`, or call `SetFillPaint` with a solid paint after the fill.
