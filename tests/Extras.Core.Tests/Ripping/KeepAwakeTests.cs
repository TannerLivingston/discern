using System.Diagnostics;
using Extras.Core.Ripping;

namespace Extras.Core.Tests.Ripping;

public class KeepAwakeTests
{
    [Fact]
    public void Holding_and_letting_go_never_fails()
    {
        // On Windows (GitHub's runner included) this calls SetThreadExecutionState for real.
        using (var awake = KeepAwake.Start())
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
                Assert.True(awake.Active);
        }

        using var again = KeepAwake.Start();
    }

    [Fact]
    public void On_a_Mac_caffeinate_holds_sleep_off_until_it_is_let_go()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var awake = KeepAwake.Start();
        Assert.Contains($"-w {Environment.ProcessId}", Caffeinates());

        awake.Dispose();
        for (var i = 0; i < 20 && Caffeinates().Contains($"-w {Environment.ProcessId}"); i++)
            Thread.Sleep(50);
        Assert.DoesNotContain($"-w {Environment.ProcessId}", Caffeinates());
    }

    private static string Caffeinates()
    {
        using var ps = Process.Start(new ProcessStartInfo("/bin/ps", "-axo command") { RedirectStandardOutput = true })!;
        var output = ps.StandardOutput.ReadToEnd();
        ps.WaitForExit();
        return string.Join('\n', output.Split('\n').Where(l => l.StartsWith("/usr/bin/caffeinate", StringComparison.Ordinal)));
    }
}
