using TableNTaskWidget.Core.Services;
using Xunit;

namespace TableNTaskWidget.Tests;

public class TimeInputParserTests
{
    [Fact]
    public void EmptyInput_ReturnsNullAndIsValid()
    {
        Assert.True(TimeInputParser.TryParseFlexibleTime("", out var result, out var formatted));
        Assert.Null(result);
        Assert.Equal(string.Empty, formatted);

        Assert.True(TimeInputParser.TryParseFlexibleTime("   ", out var result2, out _));
        Assert.Null(result2);
    }

    [Theory]
    [InlineData("1430", 14, 30, "14:30")]
    [InlineData("0930", 9, 30, "09:30")]
    [InlineData("930", 9, 30, "09:30")]
    [InlineData("0005", 0, 5, "00:05")]
    [InlineData("2359", 23, 59, "23:59")]
    [InlineData("9", 9, 0, "09:00")]
    [InlineData("14", 14, 0, "14:00")]
    [InlineData("14:30", 14, 30, "14:30")]
    [InlineData("9:5", 9, 5, "09:05")]
    [InlineData("14.30", 14, 30, "14:30")]
    public void ValidFlexibleInputs_AutoFormatToHHmm(string input, int expectedH, int expectedM, string expectedFormatted)
    {
        var ok = TimeInputParser.TryParseFlexibleTime(input, out var result, out var formatted);

        Assert.True(ok);
        Assert.Equal(new TimeOnly(expectedH, expectedM), result);
        Assert.Equal(expectedFormatted, formatted);
    }

    [Theory]
    [InlineData("2599")]
    [InlineData("1460")]
    [InlineData("2400")]
    [InlineData("abc")]
    [InlineData("12345")]
    [InlineData("12:34:56")]
    public void InvalidInputs_ReturnFalse(string input)
    {
        Assert.False(TimeInputParser.TryParseFlexibleTime(input, out var result, out _));
        Assert.Null(result);
    }
}
