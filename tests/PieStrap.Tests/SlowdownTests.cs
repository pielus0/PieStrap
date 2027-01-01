using System.Diagnostics;
using PieStrap.Services;
using Xunit;

namespace PieStrap.Tests;

public class SlowdownTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Fact]
    public void GameIsLeftAloneWhileLoadingRightAfterSwitchingOrUnmeasured()
    {
        Assert.True(BackgroundSlowdown.ShouldSlow(20, Minute, Minute));
        Assert.False(BackgroundSlowdown.ShouldSlow(20, TimeSpan.FromSeconds(2), Minute));
        Assert.False(BackgroundSlowdown.ShouldSlow(20, Minute, TimeSpan.FromSeconds(10)));
        Assert.False(BackgroundSlowdown.ShouldSlow(20, Minute, TimeSpan.Zero)); // oyunda değil
        Assert.False(BackgroundSlowdown.ShouldSlow(null, Minute, Minute));
    }

    [Theory]
    [InlineData(26.4, 26.0, 200, 15)] // gerçek denemeden: 26,4 yüklenirken ölçülmüş, oyun önde ~200 FPS
    [InlineData(26.4, 26.0, 200, 30)]
    [InlineData(60, 12, 60, 15)]      // alışılmış pay çok yüksek ölçülmüş
    [InlineData(3, 12, 60, 30)]       // çok düşük ölçülmüş
    public void ShareSettlesNearTheTarget(double measuredUsual, double realUse, double fullFps, int target)
    {
        // FPS payla doğru orantılı sayılır; oyun tam hızda realUse kadar işlemci ister.
        double Fps(double share) => Math.Min(fullFps, fullFps * share / realUse);
        var share = BackgroundSlowdown.FirstShare(measuredUsual, null, target);
        for (var i = 0; i < 12; i++) share = BackgroundSlowdown.NextShare(share, Fps(share), target);
        Assert.InRange(Fps(share), target * 0.75, target * 1.25);
    }

    [Fact]
    public void ShareNeverFallsBelowTheSafeMinimum()
    {
        var share = 5.0;
        for (var i = 0; i < 20; i++) share = BackgroundSlowdown.NextShare(share, 400, 5);
        Assert.Equal(BackgroundSlowdown.SmallestShare, share);
        Assert.True(BackgroundSlowdown.NextShare(share, 0, 5) > share); // oyun durduysa biraz gevşer
    }

    [Fact]
    public async Task LimitSlowsAProcessAndRecoveryGivesItBack()
    {
        // Bir çekirdeği sürekli kullanan işlem.
        using var busy = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c for /l %i in () do @rem") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            // Bilgisayar meşgulken tek ölçüm yanıltır; beklenen hız görülene kadar birkaç kez bakılır.
            async Task Reaches(Func<double, bool> expected, string what)
            {
                var seen = new List<string>();
                for (var i = 0; i < 12; i++)
                {
                    busy.Refresh();
                    var before = busy.TotalProcessorTime;
                    var watch = Stopwatch.StartNew();
                    await Task.Delay(1500);
                    busy.Refresh();
                    var cores = (busy.TotalProcessorTime - before).TotalSeconds / watch.Elapsed.TotalSeconds;
                    if (expected(cores)) return;
                    seen.Add(cores.ToString("0.00"));
                }
                Assert.Fail($"{what}: {string.Join(", ", seen)}");
            }
            await Reaches(c => c > 0.35, "sınırsız");
            ProcessSlowdown.Attach(busy.Id).Limit(10.0 / Environment.ProcessorCount); // bir çekirdeğin onda biri; bilerek kapatılmaz
            await Reaches(c => c < 0.25, "sınırlı");
            ProcessSlowdown.Recover(busy.Id);
            await Reaches(c => c > 0.35, "kurtarılmış");
            ProcessSlowdown.Attach(busy.Id).Dispose(); // aynı işleme yeniden bağlanılabilir
        }
        finally { busy.Kill(); }
    }

    [Fact]
    public void RecoveringAnUntouchedProcessDoesNothing() => ProcessSlowdown.Recover(Environment.ProcessId);
}
