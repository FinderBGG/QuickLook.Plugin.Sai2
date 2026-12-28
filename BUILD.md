# Build and test

For installation and everyday use, see [简体中文](README.md) or [English](README.en.md).

## Requirements

- Windows x64, PowerShell 7 and Visual Studio 2022 Build Tools with Roslyn and the .NET Framework 4.8 targeting pack.
- A desktop installation of QuickLook. Development and testing used QuickLook 4.5.0.
- Python 3.10 or newer for tests. The fixture generators use only the standard library.

## Build the plugin

Run these commands in PowerShell from the repository root.

```powershell
.\Build.ps1 -Pack
```

The default QuickLook directory is `$env:LOCALAPPDATA\Programs\QuickLook`. To use a different installation, pass `-QuickLookDir` with the directory containing `QuickLook.exe` and `QuickLook.Common.dll`. The build script also accepts `-Compiler` for a custom Roslyn path.

The package is written to `release\QuickLook.Plugin.Sai2-1.2.0.qlplugin`. It contains the viewer DLL, plugin metadata, the x64 SaiThumbs provider and [third-party notices](THIRD-PARTY-NOTICES.txt). QuickLook supplies its own copy of QuickLook.Common.

## Publish through GitHub Actions

The [release workflow](.github/workflows/release.yml) compiles the tagged source on Windows, runs the generated test suite against the official QuickLook 4.5.0 portable runtime, and verifies the package. A second job downloads that exact artifact, validates its SHA-256, creates a GitHub Release and checks the downloaded asset again.

For a new version, update the assembly, metadata, build script, tests and download links. Add bilingual notes at `.github/releases/vX.Y.Z.md` before pushing the matching `vX.Y.Z` tag. For an existing unpublished tag, choose **Actions → Build and publish plugin → Run workflow** on `main` and enter the tag. Manual runs also compile the tagged source. Release notes come from the revision containing the workflow.

## Run the tests

```powershell
.\Test.ps1
```

The default suite generates its own SAI2 image data and uses synthetic SAI layer entries. It exercises zoom, DPI, switching languages, file locks, alpha, native-size PNG output, repeated previews and the QuickLook installer. Tests require a desktop session. The script uses a fresh portable test directory under `fixture` and prints the log location. It leaves your installed plugin in place.

To check an upgrade from v1.1.0, add `-PreviousPackage` and the full path to that version's original `.qlplugin` file. To include a v1.0.0 upgrade, pass `-LegacyFolder` with the original v1.0.0 plugin folder.

The optional reference suite accepts `-Samples` and `-ReferenceManifest` together. The CSV columns are `Name,Length,SHA256,BGRA`. Use names A01.sai2 through A04.sai2, byte counts, uppercase SHA-256 file hashes and uppercase SHA-256 hashes of decoded BGRA32 pixels. These checks expect four 512 × 512 files with thumbnails. A01 must contain a 2 × 2 grid of 256-pixel DPCM tiles and an opaque composite. Adding `-LegacyFolder` runs a paired benchmark. The suite copies matched files into the test directory. Do not commit reference drawings, manifests or test outputs.

## Source and dependencies

The managed viewer was rebuilt from the installed 1.0.0 plugin and developed further for large canvases and bilingual previews. The unmodified native x64 provider is included in `vendor`. The build verifies its SHA-256 before packaging. See [SaiThumbs](https://github.com/Wunkolo/SaiThumbs) for the upstream project and [third-party notices](THIRD-PARTY-NOTICES.txt) for the dependency licenses.
