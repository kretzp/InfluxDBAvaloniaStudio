# Native review host

Development-only launcher for the actual product windows with synthetic loopback HTTP fixtures. It inherits the production App resources and uses production view models and views; it does not use Avalonia Headless. It starts with unique temporary profile/preference paths, so the user's saved profiles and keyring are not accessed.

Build from the repository root:

```powershell
dotnet restore tools/NativeReview --locked-mode
dotnet publish tools/NativeReview -c Release -r win-x64 --self-contained false -o artifacts/native-review/win-x64
dotnet publish tools/NativeReview -c Release -r linux-x64 --self-contained true -o artifacts/native-review/linux-x64
```

Launch one Windows window:

```powershell
./artifacts/native-review/win-x64/NativeReview.exe --scene admin --generation 1 --language de --theme Dark
```

Launch one native Linux window on an existing X11 display (WSLg works):

```bash
./artifacts/native-review/linux-x64/NativeReview --scene input --generation 3 --language en --theme Light
```

Valid scenes are `main`, `query`, `admin`, `input`, `confirm`, `connection`, `profiles` and `user`. Generation is `1`, `2` or `3`; `user` is a 1.x scene. `--minimum true` starts a window at its declared minimum dimensions. `query` initially creates an editor tab; enter `SELECT * FROM weather` and run it to inspect a small typed result. The host supports synthetic resource mutations only, with the same review/confirmation flow as the product; it takes no external server URL.

The matrix helper `tools/start-native-review.ps1` starts German/English × Light/Dark on Windows and Ubuntu/WSLg together. It assumes the checkout is `C:/repos/InfluxDBAvaloniaStudio` and a WSL distribution named `Ubuntu` is already available. It closes earlier review-host processes from this checkout before each group. Do not use it to manage normal application instances.

Screenshots are reviewed manually through native capture. Detailed Ubuntu interaction checks can use `xdotool` and ImageMagick `import -window` with a uniquely identified X11 review window; X11 client coordinates differ from the Windows/WSLg decoration frame. Always re-identify and activate the intended window before input. Only use synthetic data.

The host is not included in the solution's product publish output. Its linked `AdminServer.cs` comes from the repository's administration fixtures. For results and acceptance scope, see [native verification](../../docs/verification-native-ui.md).
