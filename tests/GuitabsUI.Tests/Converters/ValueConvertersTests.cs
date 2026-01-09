#nullable enable
using System.Globalization;
using System.Windows;
using FluentAssertions;
using GuitabsUI.Converters;
using Xunit;

namespace GuitabsUI.Tests.Converters;

public class InvertBoolConverterTests
{
    private readonly InvertBoolConverter _converter = new();

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Convert_InvertsBool(bool input, bool expected)
    {
        var result = _converter.Convert(input, typeof(bool), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ConvertBack_InvertsBool(bool input, bool expected)
    {
        var result = _converter.ConvertBack(input, typeof(bool), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }

    [Fact]
    public void Convert_NonBool_ReturnsInput()
    {
        var result = _converter.Convert("string", typeof(bool), null!, CultureInfo.InvariantCulture);

        result.Should().Be("string");
    }
}

public class BoolToVisibilityConverterTests
{
    private readonly BoolToVisibilityConverter _converter = new();

    [Theory]
    [InlineData(true, Visibility.Visible)]
    [InlineData(false, Visibility.Collapsed)]
    public void Convert_ReturnsCorrectVisibility(bool input, Visibility expected)
    {
        var result = _converter.Convert(input, typeof(Visibility), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }

    [Theory]
    [InlineData(Visibility.Visible, true)]
    [InlineData(Visibility.Collapsed, false)]
    [InlineData(Visibility.Hidden, false)]
    public void ConvertBack_ReturnsCorrectBool(Visibility input, bool expected)
    {
        var result = _converter.ConvertBack(input, typeof(bool), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }
}

public class InvertBoolToVisibilityConverterTests
{
    private readonly InvertBoolToVisibilityConverter _converter = new();

    [Theory]
    [InlineData(true, Visibility.Collapsed)]
    [InlineData(false, Visibility.Visible)]
    public void Convert_ReturnsInvertedVisibility(bool input, Visibility expected)
    {
        var result = _converter.Convert(input, typeof(Visibility), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }
}

public class BoolToAvailabilityConverterTests
{
    private readonly BoolToAvailabilityConverter _converter = new();

    [Theory]
    [InlineData(true, "Available")]
    [InlineData(false, "Not Available")]
    public void Convert_ReturnsCorrectString(bool input, string expected)
    {
        var result = _converter.Convert(input, typeof(string), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }
}

public class RecordingTooltipConverterTests
{
    private readonly RecordingTooltipConverter _converter = new();

    [Theory]
    [InlineData(true, "Click to stop recording")]
    [InlineData(false, "Click to start recording")]
    public void Convert_ReturnsCorrectTooltip(bool input, string expected)
    {
        var result = _converter.Convert(input, typeof(string), null!, CultureInfo.InvariantCulture);

        result.Should().Be(expected);
    }
}
