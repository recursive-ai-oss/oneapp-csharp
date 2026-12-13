using OnePlatform.Printing;
using Xunit;

namespace OneApp.Tests;

public sealed class PrintCountTests
{
    [Fact]
    public void PagesCountedFromTheRangesThePersonChose()
    {
        Assert.Equal(5, SystemPrintTarget.PagesIn(null, 5));
        Assert.Equal(5, SystemPrintTarget.PagesIn([], 5));
        Assert.Equal(3, SystemPrintTarget.PagesIn([new PageRange(2, 4)], 5));
        Assert.Equal(2, SystemPrintTarget.PagesIn([new PageRange(4, 9)], 5));
        Assert.Equal(4, SystemPrintTarget.PagesIn([new PageRange(1, 3), new PageRange(2, 4)], 9));
        Assert.Equal(0, SystemPrintTarget.PagesIn([new PageRange(7, 9)], 5));
    }
}
