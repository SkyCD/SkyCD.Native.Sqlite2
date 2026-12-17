[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Native.Sqlite2?style=flat-square&label=license&color=blue&logo=opensourceinitiative&logoColor=white)](https://github.com/SkyCD/SkyCD.Native.Sqlite2/blob/main/LICENSE)
[![Release](https://img.shields.io/github/v/tag/SkyCD/SkyCD.Native.Sqlite2?style=flat-square&sort=semver&logo=github&logoColor=white&label=release&color=brightgreen)](https://github.com/SkyCD/SkyCD.Native.Sqlite2/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Native.Sqlite2/ci.yml?style=flat-square&branch=main&logo=github&logoColor=white&label=build)](https://github.com/SkyCD/SkyCD.Native.Sqlite2/actions/workflows/ci.yml?branch=main)
[![NuGet downloads](https://img.shields.io/nuget/dt/SkyCD.Native.Sqlite2?style=flat-square&logo=nuget&logoColor=white&label=NuGet%20downloads)](https://www.nuget.org/packages/SkyCD.Native.Sqlite2)
[![Bundled SQLite](https://img.shields.io/static/v1?label=Bundled%20SQLite&message=2.8.17&color=blue&style=flat-square)](https://github.com/SkyCD/SkyCD.Native.Sqlite2/blob/main/native-source.json)
[![.NET](https://img.shields.io/static/v1?label=.NET&message=8.0%20%7C%209.0%20%7C%2010.0%20%7C%2011.0&color=512BD4&style=flat-square&logo=dotnet&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/core/versions/)

# SkyCD.Native.Sqlite2

Some people still have catalog files made by CDCollect, a discontinued Windows cataloging program. Those files store their data in an old database format, [SQLite 2](https://www.sqlite.org/index.html), that modern tools refuse to open, so the lists inside them look impossible to recover. This library opens those files and reads the tables inside them, so the data can be brought forward into a catalog that today's software can use. Its code contains no CDCollect schema or domain logic. Nothing is written back, so the library is a migration path for files that already exist. New data should use SQLite 3.

## Why this library?

SQLite 2 and SQLite 3 use incompatible file formats, and the newer engine will not open a file written by the older one. Every .NET SQLite package in common use wraps the newer engine, and a version number on one of them is the release of that wrapper rather than of the engine inside it, so none of them can read such a catalog. The conversion route [documented by SQLite](https://www.sqlite.org/version3.html) runs the old version 2 command-line shell and pipes its dump into version 3. This package builds the original SQLite 2 engine from the pinned upstream source and drives it through a thin wrapper, so a program reads the file in process, without a converter executable and without a parser for the old b-tree layout.

- **Nothing extra to install.** The native engine for all five runtime identifiers travels inside the package, so the program that reads the catalog does not have to carry the old command-line shell with it.
- **The catalog cannot be changed while it is read.** The engine opens a private copy in a temporary directory rather than the original file, and a native authorizer on that connection permits only row reads, selects and the integrity check, so a damaged or hostile file stays as it was.

## Installation

### From NuGet.org

The package includes the wrapper and the native runtimes, and the library declares no other package, so restore pulls nothing beside it. You do not need the SQLite command-line tool or a compiler. [SkyCD.Native.Sqlite2](https://www.nuget.org/packages/SkyCD.Native.Sqlite2) is on the public gallery, so no source or credential configuration is needed:

```powershell
dotnet add package SkyCD.Native.Sqlite2
```

The gallery carries the numbered releases. It does not carry the `0.1.0-next` preview, because a published gallery version is immutable and a later build cannot replace it.

### From the SkyCD NuGet feed

The same numbered releases, together with the `0.1.0-next` preview of the latest tested development build, are on the [SkyCD organization registry](https://github.com/orgs/SkyCD/packages/nuget/package/SkyCD.Native.Sqlite2). Add it as a NuGet source named `skycd`, then install:

```powershell
dotnet nuget add source https://nuget.pkg.github.com/SkyCD/index.json --name skycd
dotnet add package SkyCD.Native.Sqlite2 --version 0.1.0-next
```

GitHub Packages requires authentication even for public packages. Supply a classic personal access token with `read:packages` through the NuGet credential provider or an environment variable, and never commit it:

```powershell
$env:NuGetPackageSourceCredentials_skycd = "Username=YOUR_GITHUB_USERNAME;Password=$env:GITHUB_PACKAGES_TOKEN;ValidAuthenticationTypes=Basic"
```

Use a numbered release for a fixed version, or `0.1.0-next` for the latest tested development build. The preview is replaced after code changes merge into `main`; clear your local NuGet cache to download an updated copy of the same preview version. Numbered releases are published manually or by the scheduled release check when there are unreleased commits, and every CI build also uploads the `.nupkg` as an Actions artifact.

Use NuGet package source mapping so only `SkyCD.Native.Sqlite2*` goes to `skycd`, while other packages use nuget.org. In GitHub Actions, grant the consuming repository read access under the package's **Manage Actions access**, set `permissions: packages: read`, and use its `GITHUB_TOKEN` as the feed credential. Only the library is published; the build tool is not.

### From source

Building from source also builds the native engines, so it needs the .NET SDK that `global.json` pins, [Zig 0.15.2](https://ziglang.org/download/0.15.2/) (`native-source.json` records it and the build tool stops on a version mismatch), and the upstream SQLite submodule:

```sh
git clone https://github.com/SkyCD/SkyCD.Native.Sqlite2 && cd SkyCD.Native.Sqlite2
git submodule update --init --recursive
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- native-build --zig /path/to/zig
dotnet restore SkyCD.Native.Sqlite2.slnx
dotnet build SkyCD.Native.Sqlite2.slnx -c Release --no-restore -warnaserror
dotnet pack src/SkyCD.Native.Sqlite2 -c Release --no-build -o artifacts
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- verify-package --package artifacts/SkyCD.Native.Sqlite2.0.1.0-local.nupkg
dotnet nuget add source artifacts --name sqlite2-local
```

## Usage

The whole normal path is one constructor and one method. The public surface is that constructor, `ReadTable`, `Dispose`, and the static `EngineVersion` and `Signature`, so no member takes an SQL statement and a table identifier is checked character by character. A migration tool also distinguishes the two failures:

```csharp
using SkyCD.Native.Sqlite2;
using var cancellation = new CancellationTokenSource();
try
{
    using var input = File.OpenRead("legacy-catalog.db");
    using var database = new Sqlite2Database(input, cancellation.Token);
    Console.WriteLine($"Native engine: {Sqlite2Database.EngineVersion}");
    foreach (var row in database.ReadTable("cds")) Console.WriteLine($"Row {row.RowId}: {string.Join(", ", row.Values)}");
    foreach (var row in database.ReadTable("sqlite_master")) Console.WriteLine(string.Join(", ", row.Values));
}
catch (Sqlite2UnsupportedFormatException ex) { Console.Error.WriteLine($"Storage format {ex.Format} is unsupported."); }
catch (Sqlite2Exception ex) { Console.Error.WriteLine($"Not a readable SQLite 2 catalog: {ex.Message}"); }
```

`ReadTable` returns rows with their integer row ID and nullable string values in declared column order. SQLite 2 stores values as text; interpret dates and numbers according to the source application's schema, and note that each row ID is parsed as an invariant-culture integer. INTEGER PRIMARY KEY values are resolved by the native engine. Corruption, a limit breach, a rejected statement or an unreadable identifier raise `Sqlite2Exception`; a missing native library raises `Sqlite2RuntimeUnavailableException`.

Pass a `CancellationToken` to the constructor to cancel copying and subsequent native queries. Always dispose the database; it deletes its snapshot directory, and later queries throw `ObjectDisposedException`. The input stream may be nonseekable; a seekable input is read from its beginning, its position advances, and the caller remains responsible for disposing it. Instances hold native state and no locking, so serialize access to one database.

### Platforms and limits

The wrapper supports the .NET versions in the badge above and bundles:

| Runtime | Native library | Minimum platform |
| --- | --- | --- |
| win-x64 | skycd_sqlite2.dll | Windows x64 |
| win-arm64 | skycd_sqlite2.dll | Windows ARM64 |
| linux-x64 | libskycd_sqlite2.so | glibc 2.17 |
| osx-x64 | libskycd_sqlite2.dylib | macOS 10.13 |
| osx-arm64 | libskycd_sqlite2.dylib | macOS 11 |

The runtime identifier is chosen at run time from the operating system and process architecture. NuGet deploys the matching native asset during restore or publish, and the resolver also supports source-build `runtimes` directories. The unique native name lets SQLite 2 coexist with SQLite 3 in one process. Both little- and big-endian SQLite 2 files are covered by tests. The original file is never opened for writing. The engine's integrity check runs before any read. Safety limits are 256 MiB input, 16 MiB decoded records, 128 table columns, one million rows per query, 64 b-tree levels, UTF-8 text, and a native VM operation budget. Only SQLite 2 storage formats 2 through 4 are accepted; encrypted databases and SQLite 3 files are not supported. Stored executable-plugin configuration is ordinary data, not executed commands, and imported application-specific behavior remains the caller's responsibility.

## Testing & Quality

```sh
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- classify-changes --base "$BASE_SHA" --head "$HEAD_SHA" --output "$GITHUB_OUTPUT"
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- release-matrix --output "$GITHUB_OUTPUT" --event "$PUBLICATION_EVENT"
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- release-version --output "$GITHUB_OUTPUT" --event "$PUBLICATION_EVENT"
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release -- generate-readme --version "$PACKAGE_VERSION" --frameworks "$LIBRARY_FRAMEWORKS"
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release --no-build -- native-build --zig zig
dotnet restore SkyCD.Native.Sqlite2.slnx
dotnet format SkyCD.Native.Sqlite2.slnx --verify-no-changes --verbosity minimal
dotnet build SkyCD.Native.Sqlite2.slnx -c Release --no-restore -warnaserror
dotnet pack src/SkyCD.Native.Sqlite2 -c Release --no-build -p:PackageVersion="$PACKAGE_VERSION" -o artifacts/nuget
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release --no-build -- verify-package --package "$package"
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release --no-build -- check-licenses --sbom native-sbom.json --policy dependency-license-policy.json --report artifacts/native-license-report.json
dotnet test SkyCD.Native.Sqlite2.slnx -c Release --blame-hang-timeout 60s
dotnet run --project tools/SkyCD.Native.Sqlite2.Build -c Release --no-build -- smoke-package --version "$PACKAGE_VERSION" --rid "$TEST_RID" --framework "$TEST_FRAMEWORK" --feed artifacts/nuget
```

The build job runs on ubuntu-latest with `actions/setup-dotnet@v6` installing the .NET SDK version the workflow pins plus the newest discovered channel, plus Zig 0.15.2 downloaded and checked against a pinned SHA-256. `global.json` selects that SDK with `rollForward: latestMajor`. Tests then run on a matrix of ubuntu-latest, windows-latest, windows-11-arm, macos-15 and macos-15-intel for every stable .NET release in the supported range, two runners at a time, with `fail-fast` off. A separate workflow retries runs that fail for runner-allocation reasons only. A pull request that changes only `README.md`, `README.template.md`, `LICENSE` or `docs/*.md` is classified as documentation and runs just the README generation step instead of the matrix. `tests/SkyCD.Native.Sqlite2.Tests` is an xUnit project (xunit 2.9.3, Microsoft.NET.Test.Sdk 18.12.0) with 19 test attributes: engine and fixture reads in both byte orders, authorizer denials, identifier validation, cancellation, disposal, hash matching of the bundled libraries, and the build tool's license, README, versioning, publication, classifier and runner-retry logic. `tests/PackageSmoke` is not an xUnit project; CI restores the packed `.nupkg` from the local feed, publishes it for the target RID and framework, and runs it against `cds.db`, so the shipped package is proven on each platform before publication. `verify-package` checks the nuspec version against the release being published, that no source ZIP, `.cs` or `sqlite-source` entry is packed, and that all five RID folders, the transitive targets file and the license notices are present, and the pipeline fails on tracked `*.zip` or `*.ps1` files. `check-licenses` rejects blocked identifiers (GPL/LGPL/AGPL families, SSPL-1.0, CC-BY-NC) and unknown licenses alike, because the policy sets `failOnUnknownLicense`. The library builds one assembly per supported .NET release, the default list is in `src/SkyCD.Native.Sqlite2/SkyCD.Native.Sqlite2.csproj`, and CI widens it through `LibraryTargetFrameworks` as new stable releases appear.

## Contributing

- Report a bug at [issues/new](https://github.com/SkyCD/SkyCD.Native.Sqlite2/issues/new) with the package version, the operating system and architecture, and a minimal repro. For app-level symptoms, file it in [SkyCD/SkyCD](https://github.com/SkyCD/SkyCD) instead.
- Fix something: open an issue first if none covers it, then branch from `main` as `<issue>-<short-slug>`, one issue per branch.
- Commit messages begin with `[<issue-number>]`, for example `[42] Reject truncated master pages earlier`.
- Pull requests target `main`, start with `Fixes #<issue-number>: <issue title>`, and list the commands you ran from Testing & Quality. Before committing, run `dotnet format SkyCD.Native.Sqlite2.slnx --verify-no-changes`.
- Some files are owned by automation. This `README.md` is generated: edit `README.template.md`, and CI opens a bot pull request when the committed copy differs from the generated one, and tags each published numbered version `v<version>` with a GitHub release from the publish job. Versions come from `ReleaseVersion` and the scheduled release check, with `ChangeClassifier` deciding whether a pull request needs the full matrix, so do not hand-write package version numbers.
- Native and dependency changes must keep `native-source.json`, `native-sbom.json` and the notice file under `src/SkyCD.Native.Sqlite2/native/` truthful, and re-audit [docs/windows-runtime-license-audit.md](docs/windows-runtime-license-audit.md) whenever the compiler or native link configuration changes. New NuGet dependencies must pass the SkyCD license gate: [dependency policy](https://github.com/SkyCD/SkyCD/blob/main/docs/legal/dependency-policy.md).

The MIT license covers the managed code only.

## Third-party licenses

| Component | Role here | License | Upstream |
| --- | --- | --- | --- |
| [SQLite](https://www.sqlite.org/index.html) | the SQLite 2 engine compiled into the native library for every runtime identifier | Public Domain | [sqlite/sqlite](https://github.com/sqlite/sqlite) |
| [MinGW-w64](https://github.com/mingw-w64/mingw-w64) runtime units | linked into the Windows native build | Public Domain, declared per unit | [mingw-w64/mingw-w64](https://github.com/mingw-w64/mingw-w64) |
| [Zig](https://ziglang.org/) compiler runtime | linked as Zig's bundled compiler-rt | MIT | [ziglang/zig](https://github.com/ziglang/zig) |

`native-source.json` pins the exact SQLite tag and commit, and `native-sbom.json` records the component versions and
license ids that `check-licenses` screens against `dependency-license-policy.json`. The package carries the bundled
notices as `licenses/NOTICE.txt`, an entry `tools/SkyCD.Native.Sqlite2.Build/PackageVerifier.cs` requires, and the packaged smoke program stops if the deployed copy is missing. The [Zig](https://ziglang.org/) toolchain only builds those libraries
and ships in nothing; [docs/windows-runtime-license-audit.md](docs/windows-runtime-license-audit.md) lists the linked
MinGW units and records that the two lacking an explicit public-domain declaration are excluded, replaced by this
project's own MIT `WindowsCrtCompat.c`. Test fixtures are synthetic and relicensed to MIT with the owner's authorization.
