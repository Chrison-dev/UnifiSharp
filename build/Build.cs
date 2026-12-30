using System;
using System.IO;
using System.Linq;
using Fallout.Common;
using Fallout.Common.CI.GitHubActions;
using Fallout.Common.IO;
using Fallout.Common.Tooling;
using Fallout.Common.Tools.GitVersion;
using NuGet.Versioning;
using Serilog;

// UnifiSharp build pipeline — Fallout build (NUKE successor), per ADR-0001.
//
// Wraps the native `dotnet` toolchain (build regenerates UnifiSharp.Api from the
// committed OpenAPI spec via Kiota, then compiles). Targets:
//   Compile  → dotnet build the solution (-c Release)
//   Test     → dotnet test (--no-build)
//   Pack     → dotnet pack the packable projects into artifacts/
//   Publish  → dotnet nuget push artifacts/*.nupkg to --nuget-source
//
//   ./build.sh            # default: Test
//   ./build.sh Pack       # versions come from GitVersion (branch and tags)
//
// .github/workflows/ci.yml is GENERATED from the attribute below: edit it here and
// run ./build.sh. publish.yml and publish-preview.yml are hand-written.
// Branching and release flow: docs/branching-and-release.md.
[GitHubActions(
    "ci",
    GitHubActionsImage.UbuntuLatest,
    FetchDepth = 0,
    ConcurrencyGroup = "${{ github.workflow }}-${{ github.ref }}",
    ConcurrencyCancelInProgress = true,
    OnPullRequestBranches = new[] { "develop", "main", "release/*" },
    InvokedTargets = new[] { nameof(Test), nameof(Pack) },
    ReadPermissions = new[] { GitHubActionsPermissions.Contents },
    PublishArtifacts = false)]
class Build : FalloutBuild
{
    public static int Main() => Execute<Build>(x => x.Test);

    const string Configuration = "Release";

    [Parameter("The release tag (e.g. '0.6.0' or '0.6.0-rc.1'). Empty → GitVersion decides.")]
    readonly string ReleaseTag;

    [GitVersion(Framework = "net10.0", NoFetch = true, NoCache = true)]
    readonly GitVersion GitVersion;

    [Parameter("Push source.")]
    readonly string NuGetSource = "https://api.nuget.org/v3/index.json";

    [Parameter("API key for the push.")]
    [Secret]
    readonly string NuGetApiKey;

    AbsolutePath Solution => RootDirectory / "UnifiSharp.slnx";
    AbsolutePath ArtifactsDirectory => RootDirectory / "artifacts";

    // Build the command into a plain string first: passing an interpolated string
    // *directly* to StartProcess binds Fallout's ArgumentStringHandler, which
    // auto-quotes each interpolation hole — collapsing a multi-token argument list
    // into one quoted arg. A pre-built string takes the plain overload.
    void Dotnet(string arguments)
    {
        string command = arguments;
        ProcessTasks.StartProcess("dotnet", command, workingDirectory: RootDirectory).AssertZeroExitCode();
    }

    Target Clean => _ => _
        .Executes(() =>
        {
            if (Directory.Exists(ArtifactsDirectory))
                Directory.Delete(ArtifactsDirectory, recursive: true);
        });

    // `dotnet build` triggers UnifiSharp.Api's GenerateUnifiClient target, which runs
    // `dotnet tool restore` (Kiota, pinned in .config/dotnet-tools.json) and regenerates
    // Generated/ (gitignored) from the committed OpenAPI spec before compiling.
    Target Compile => _ => _
        .Executes(() => Dotnet($"build {Solution} -c {Configuration} --nologo"));

    // Live integration tests skip automatically without a secrets.env.
    Target Test => _ => _
        .DependsOn(Compile)
        .Executes(() => Dotnet($"test {Solution} -c {Configuration} --no-build --nologo"));

    // Packs the packable projects (UnifiSharp, .Api, .Cli — Tests are IsPackable=false).
    // UnifiSharp and .Cli take the version from the tag or GitVersion. .Api keeps the
    // UniFi Network API version from its csproj and only gets a prerelease suffix,
    // which carries the library version so that two prereleases never share a number.
    Target Pack => _ => _
        .DependsOn(Clean, Test)
        .Executes(() =>
        {
            string text = string.IsNullOrWhiteSpace(ReleaseTag) ? GitVersion?.SemVer : ReleaseTag;
            if (!SemanticVersion.TryParse(text ?? "", out var version))
                throw new Exception($"'{text}' is not a version like 0.6.0 or 0.6.0-rc.1.");

            string suffix = "";
            if (version.IsPrerelease)
            {
                var labels = version.ReleaseLabels.ToList();
                labels.Insert(1, $"{version.Major}.{version.Minor}.{version.Patch}");
                suffix = $" --version-suffix {string.Join('.', labels)}";
            }

            Dotnet($"pack {Solution} -c {Configuration} -o {ArtifactsDirectory} -p:UnifiSharpVersion={version.ToNormalizedString()}{suffix}");
        });

    // Pushes every .nupkg in artifacts/ to NuGetSource. --skip-duplicate makes re-runs
    // idempotent; --no-symbols because symbols are embedded (DebugType=embedded).
    Target Publish => _ => _
        .DependsOn(Pack)
        .Executes(() =>
        {
            if (string.IsNullOrWhiteSpace(NuGetApiKey))
                throw new Exception("Missing --nuget-api-key.");
            Log.Information("Pushing packages from {Artifacts} to {Source}", ArtifactsDirectory, NuGetSource);
            AbsolutePath glob = ArtifactsDirectory / "*.nupkg";
            Dotnet($"nuget push {glob} --source {NuGetSource} --api-key {NuGetApiKey} --skip-duplicate --no-symbols");
        });
}
