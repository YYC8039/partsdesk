# PartsDesk Windows executable icon

The storage drawers symbol in [`PartsDesk-icon.svg`](PartsDesk-icon.svg)
was drawn from rounded rectangles specifically for PartsDesk. It contains
no third-party logo, image, font or raster source. The project makes its
original icon artwork and generator available under GPL-3.0-only; see
[COPYRIGHT](../COPYRIGHT) and [LICENSE](../LICENSE).

From the repository root on Windows, regenerate the committed external
EXE icon with:

    .\tools\build-icon.ps1

This writes `src\PartsDesk.ico` as seven sizes of PNG frames in a Windows
ICO file. `build.ps1` embeds this resource in the executable. This is the
Windows executable icon, not the icons or layout drawn inside the app.
The old EXE icon is not used in the GPL release package; its historic
provenance was not independently verified and prior builds are unchanged.
