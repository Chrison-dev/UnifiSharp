using System.Diagnostics;

namespace UnifiSharp.Tests;

public class UnifiCliHelpTests
{
    [Fact]
    public async Task Help_documents_the_base_url_without_a_version_segment()
    {
        // UnifiClientOptions.BaseUrl: the generated client appends /v1 itself.
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "UnifiSharp.Cli.dll"));
        start.ArgumentList.Add("--help");

        using var cli = Process.Start(start)!;
        var help = await cli.StandardOutput.ReadToEndAsync();
        await cli.WaitForExitAsync();

        Assert.Equal(0, cli.ExitCode);
        Assert.Contains("/proxy/network/integration", help);
        Assert.DoesNotContain("integration/v1", help);
    }
}
