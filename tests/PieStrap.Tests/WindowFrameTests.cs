using PieStrap.Models;
using Xunit;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace PieStrap.Tests;

public class WindowFrameTests
{
    private static readonly Size Window = new(1000, 700);

    [Theory]
    [InlineData(2, 300, 10)]    // sol
    [InlineData(998, 300, 11)]  // sağ
    [InlineData(500, 2, 12)]    // üst
    [InlineData(500, 698, 15)]  // alt
    [InlineData(500, 300, 0)]
    [InlineData(20, 300, 0)]
    public void SidesCanBeDragged(double x, double y, int expected)
    {
        foreach (var radius in new[] { 0, 8, 20, 36 }) Assert.Equal(expected, WindowFrame.Edge(new Point(x, y), Window, radius));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(36)]
    public void CornersFollowTheCurve(double radius)
    {
        // 45 derecede kavisin üstündeki nokta her zaman tutulabilir, bunun 10 piksel içi tutulmaz.
        var onCurve = radius * (1 - Math.Sqrt(0.5)) + 1;
        Assert.Equal(13, WindowFrame.Edge(new Point(onCurve, onCurve), Window, radius));
        Assert.Equal(14, WindowFrame.Edge(new Point(1000 - onCurve, onCurve), Window, radius));
        Assert.Equal(16, WindowFrame.Edge(new Point(onCurve, 700 - onCurve), Window, radius));
        Assert.Equal(17, WindowFrame.Edge(new Point(1000 - onCurve, 700 - onCurve), Window, radius));
        Assert.Equal(0, WindowFrame.Edge(new Point(onCurve + 10, onCurve + 10), Window, radius));
    }

    [Fact]
    public void WindowsFrameStaysUntilTheUserChangesIt() => Assert.False(new AppSettings().OwnWindowFrame);
}
