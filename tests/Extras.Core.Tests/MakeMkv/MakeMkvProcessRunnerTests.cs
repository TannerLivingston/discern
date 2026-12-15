using System.Diagnostics;
using Extras.Core.MakeMkv;

namespace Extras.Core.Tests.MakeMkv;

/// <summary>Runs real programs in place of makemkvcon (Unix only: /bin/sh and sleep).</summary>
public class MakeMkvProcessRunnerTests
{
    [Fact]
    public async Task Stopping_everything_ends_a_running_makemkvcon_and_what_it_started()
    {
        if (OperatingSystem.IsWindows())
            return;

        var runner = new MakeMkvProcessRunner("/bin/sh");
        var lines = new List<string>();
        var run = runner.RunAsync(["-c", "sleep 60 & echo started $!; wait"], line => { lock (lines) lines.Add(line); }, CancellationToken.None);
        await WaitUntil(() => { lock (lines) return lines.Count > 0; });
        var child = int.Parse(lines[0].Split(' ')[1]);

        MakeMkvProcessRunner.StopAll();

        Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
        await WaitUntil(() => !IsRunning(child));
    }

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var waited = 0; !condition(); waited += 50)
        {
            Assert.True(waited < 10_000, "Timed out");
            await Task.Delay(50);
        }
    }
}
