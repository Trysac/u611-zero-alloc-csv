# Stack

## Used

| Tool | Why |
|---|---|
| .NET 10 + C# 14 | `net10.0`, nullable reference types; the SDK version is pinned in `global.json`. |
| dotnet CLI + MSBuild | The standard build; one solution `Library.sln`. |
| dotnet format | Whitespace and code style from `.editorconfig`. |
| .NET analyzers (`latest-recommended`) | Quality, reliability and security rules in the build, warnings as errors. |
| xUnit + FsCheck | Example-based and property-based tests. |
| coverlet | Line coverage of the library. |
| NuGet lock files | `packages.lock.json` per project, restored in locked mode. |
| Semgrep CE + OSV-Scanner | Rules and advisories over the lock files. |
| gitleaks | Secret scanning locally and in CI. |
| GitHub Actions + Dependabot | CI wrapper over the local gates; dependency updates. |

## Discarded

| Tool | Why not |
|---|---|
| `AnalysisMode` All | Many style-only rules; `latest-recommended` keeps the rules that find bugs. |
| StyleCop.Analyzers | `dotnet format` and `.editorconfig` cover layout. |
| Central package management | One library and one test project. |
| Shell scripts for gates | Not portable to Windows; the gates are a C# program in `scripts/Check/`. |
