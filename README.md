# [Android] Graphics `DrawPath` strokes with an earlier gradient fill instead of `StrokeColor`

On Android, `ICanvas.DrawPath` ignores `StrokeColor` and strokes with the gradient from an earlier `SetFillPaint` until the canvas state is saved, restored or reset. `DrawLine` on the same canvas, and `DrawPath` on iOS, Windows and Skia, still use `StrokeColor`. Typical victim: a `GraphicsView` drawable that fills a gradient area and then strokes a line with `DrawPath`.

Regression in Microsoft.Maui.Graphics 10.0.70 (dotnet/maui#22208). Present in 11.0.10 and `main`.

## Reproduce locally

Needs an x86_64 google_apis emulator (API 36 and 28 tested in CI), booted and visible to `adb`.

```bash
dotnet build DrawPathRepro.csproj -c Release -f net11.0-android
bash ci/run-app.sh 36 && python3 ci/assert-results.py --api 36 --dir artifacts/api-36
```

The app draws offscreen on a `PlatformBitmapExportContext(200, 100)`, reads pixels back and logs `RESULT key=value` lines and a `DONE` marker.

## Observed vs expected

The canvas has a horizontal white-to-yellow gradient from `FillRectangle`, then `StrokeColor = Red`, `StrokeSize = 10`, then a stroke at `y = 30` (`DrawPath`) or `y = 70` (`DrawLine`). Pixel sampled at `x = 100`:

| | Observed | Expected |
| --- | --- | --- |
| `DrawPath` after the gradient fill | the gradient colour at `x = 100` (no red) | red |
| `DrawLine` after the same fill | red | red |

## Versions

- .NET SDK 11.0.100 or a later patch (`global.json`), `net11.0-android`, Release, `SupportedOSPlatformVersion` 24
- Microsoft.Maui.Controls 11.0.10 (asserted by `assert-results.py`)
- Each run records `dotnet --version`, `dotnet workload list`, the resolved Controls version and the emulator fingerprint in `artifacts/api-N/versions.txt`, shown in the job summary

## Legs

One app, one emulator per API level (36, 28). `ci/assert-results.py` checks the logged rows and writes `results.json` and a job-summary table (expected vs observed). A leg fails if the app did not reach `DONE`, the API level or Controls version differs, or any row is missing.

| Kind | What it does | Expected |
| --- | --- | --- |
| bug | gradient `FillRectangle`, then `DrawPath` | stroke pixel is not red and matches the fill gradient |
| control | the same fill, then `DrawLine` | red |
| control | no earlier fill, then `DrawPath` | red |
| fix | `SaveState` / `RestoreState` around the fill, then `DrawPath` | red |
| fix | `SetFillPaint(solid)` after the fill, then `DrawPath` | red |

The workflow is green only when the bug rows show the bug and every control and fix row is clean, on both API levels. The control rows also prove the bitmap, the stroke and the pixel read work, so "not red" in the bug row is not vacuous.

CI: (run link added after the first run)

Upstream issue: (to be filed)

## Root cause

`src/Graphics/src/Graphics/Platforms/Android/PlatformCanvas.cs` (11.0.10, identical on `main`):

- `PlatformDrawPath` (lines 547-563) strokes with `GetFillPath` plus `FillPaintWithAlpha` for as long as `_shader != null`.
- `_shader` is cleared only by `SetFillPaint`, `ResetState` and `RestoreState`. Fill operations such as `FillRectangle` never clear it, so the gradient stays "current".
- iOS (`MaciOS/PlatformCanvas.cs`, `DrawGradient`) disposes the gradient after every gradient fill, so it is used once. Windows and Skia always stroke with the stroke paint.
- MAUI's own `ShapeDrawable` wraps its fill and stroke in `SaveState`/`RestoreState`, so MAUI's tests don't hit it. Only user `IDrawable`s do.

## Recommended fix

Make the shader one-shot like iOS: set a flag when `SetFillPaint` creates a shader, clear it in every `Fill*` operation and in `PlatformDrawPath` after use, and stroke with the shader only while it is set. That keeps `ShapeDrawable.DrawStrokePath` (`SetFillPaint(stroke)` right before `DrawPath`) working. Longer term, give stroking its own paint so `DrawPath` never reads the fill paint. Add a Graphics test: gradient `FillRectangle`, then `DrawPath` with `StrokeColor`.

User-code workarounds (the fix rows): wrap the fill in `SaveState`/`RestoreState`, or call `SetFillPaint` with a solid paint after the fill.
