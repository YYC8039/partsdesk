# Dependency and asset notices

This file identifies what the project distributes. The project license does
not authorize relicensing any third-party software, fonts, artwork or trademarks.

| Component or asset | Use and distribution |
|---|---|
| .NET Framework / WPF and Windows API | Windows system components referenced by the source or at runtime; no runtime DLLs are redistributed in the application package. Microsoft and other rights holders retain their rights. |
| SQLite | The application calls Windows' built-in `winsqlite3.dll`; no copy is packaged. [Upstream SQLite copyright](https://www.sqlite.org/copyright.html) does not grant rights to redistribute Microsoft's Windows component. |
| Segoe UI and Microsoft YaHei UI | Installed system font families named in WPF; no font files or embedded fonts are supplied. [Microsoft font redistribution FAQ](https://learn.microsoft.com/typography/fonts/font-faq). |
| Build/CI tools | Windows C# compiler, PowerShell and GitHub Actions are tools used to build/test; their binaries and hosted actions are not included in the package. [GitHub Actions checkout notice](https://github.com/actions/checkout/blob/main/LICENSE). |
| `src/PartsDesk.ico` | Existing Windows icon retained without visual changes. The repository does not record its original generator, attribution or a separate grant. This file is not newly licensed here; verify the icon's provenance or permission before redistributing it or any build that embeds a copy. |
| Project data and documentation | Sample stock and BOM files are synthetic. Screenshots are of the running application. The project does not distribute anyone's private inventory, reference artwork or system fonts with the application. |

For a public distribution of a binary, provide the complete corresponding
source for **that exact build** (including relevant build and packaging scripts
and resource sources), with clear free-download directions alongside the binary.
Do not use an unrelated branch or a link to a nonpublic version as its source.
See [GPLv3 sections 1 and 6](https://www.gnu.org/licenses/gpl-3.0.html).
