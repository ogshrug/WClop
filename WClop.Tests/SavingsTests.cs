using WClop.Core;
using WClop.Core.Media;
using WClop.Core.Optimisation;
using WClop.Core.Processes;
using WClop.Core.Settings;
using WClop.Core.Storage;

namespace WClop.Tests;

/// <summary>The running total of space saved, and how size changes read.</summary>
public sealed class SavingsTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FileOptimisationService _service;

    public SavingsTests()
    {
        var paths = new AppPaths(_dir.File("cache"));
        paths.EnsureCreated();
        _service = NewService(paths);
    }

    public void Dispose() => _dir.Dispose();

    private FileOptimisationService NewService(AppPaths paths) =>
        new(new AppSettings(), paths, ToolLocator.CreateDefault(), new OptimisationDatabase(_dir.File("db.sqlite")));

    private static FileOptimisationResult Result(string backup, long oldSize, long newSize) =>
        new("in.png", "out.png", backup, FileFormat.Png, FileFormat.Png, oldSize, newSize, false);

    [Fact]
    public void StartsAtNothing() => Assert.Equal(new SavingsTotal(0, 0), _service.TotalSavings());

    [Fact]
    public void AddsUpDifferentFilesAndSurvivesARestart()
    {
        _service.RecordSaving(Result("a-1.png", 1000, 400));
        _service.RecordSaving(Result("b-2.png", 500, 300));

        Assert.Equal(new SavingsTotal(2, 800), _service.TotalSavings());
        Assert.Equal(new SavingsTotal(2, 800), NewService(new AppPaths(_dir.File("cache"))).TotalSavings());
    }

    [Fact]
    public void RedoingAResultReplacesWhatItCountedFor()
    {
        _service.RecordSaving(Result("a-1.png", 1000, 400));
        _service.RecordSaving(Result("a-1.png", 1000, 250));

        Assert.Equal(new SavingsTotal(1, 750), _service.TotalSavings());
    }

    [Fact]
    public void RestoringTakesItOff()
    {
        _service.RecordSaving(Result("a-1.png", 1000, 400));
        _service.ForgetSaving(Result("a-1.png", 1000, 400));

        Assert.Equal(new SavingsTotal(0, 0), _service.TotalSavings());
    }

    [Fact]
    public void AConversionThatGrewTheFileIsNotCounted()
    {
        _service.RecordSaving(Result("a-1.png", 1000, 400));
        _service.RecordSaving(Result("b-2.png", 100, 900));

        Assert.Equal(new SavingsTotal(1, 600), _service.TotalSavings());
    }

    [Theory]
    [InlineData(100, 60, "−40%")]
    [InlineData(100, 120, "+20%")]
    [InlineData(100, 100, "same size")]
    [InlineData(100_000, 99_999, "same size")]
    [InlineData(100, 0, "−100%")]
    [InlineData(0, 10, "")]
    public void ChangesReadTheRightWayRound(long oldSize, long newSize, string expected) =>
        Assert.Equal(expected, OptimisationJob.FormatChange(oldSize, newSize));

    [Fact]
    public void BigTotalsAreInGigabytes()
    {
        Assert.Equal((1.5).ToString("0.##") + " GB", OptimisationJob.FormatBytes(3L << 29));
        Assert.Equal("1023 MB", OptimisationJob.FormatBytes(1023L << 20));
    }
}
