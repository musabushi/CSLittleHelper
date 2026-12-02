using System.Drawing;

namespace CSLittleHelper.Tests;

public class ThemeTests
{
    [Fact]
    public void SetMode_Dark_ChangesSurfaceAndTextTokens()
    {
        Theme.SetMode(ThemeMode.Light);
        try
        {
            var lightPage = Theme.Page;
            var lightText = Theme.Text;

            Theme.SetMode(ThemeMode.Dark);

            Theme.Mode.Should().Be(ThemeMode.Dark);
            Theme.Page.Should().NotBe(lightPage);
            Theme.Text.Should().NotBe(lightText);
            Theme.Page.R.Should().BeLessThan(Theme.Text.R);
        }
        finally
        {
            Theme.SetMode(ThemeMode.Light);
        }
    }

    [Fact]
    public void SetMode_RoundTrip_RestoresLightPalette()
    {
        Theme.SetMode(ThemeMode.Light);
        var page = Theme.Page;
        var surface = Theme.Surface;
        var text = Theme.Text;
        var accent = Theme.Accent;

        Theme.SetMode(ThemeMode.Dark);
        Theme.SetMode(ThemeMode.Light);

        Theme.Mode.Should().Be(ThemeMode.Light);
        Theme.Page.Should().Be(page);
        Theme.Surface.Should().Be(surface);
        Theme.Text.Should().Be(text);
        Theme.Accent.Should().Be(accent);
    }

    [Fact]
    public void SetMode_SameModeTwice_IsIdempotent()
    {
        Theme.SetMode(ThemeMode.Dark);
        var page = Theme.Page;

        Theme.SetMode(ThemeMode.Dark);

        Theme.Page.Should().Be(page);
    }

    [Fact]
    public void TranslateBack_MapsCapturedLightColour()
    {
        Theme.SetMode(ThemeMode.Light);
        var lightSurface = Theme.Surface;
        var lightText = Theme.Text;
        try
        {
            Theme.SetMode(ThemeMode.Dark);

            Theme.TranslateBack(lightSurface).Should().Be(Theme.Surface);
            Theme.TranslateFore(lightText).Should().Be(Theme.Text);
        }
        finally
        {
            Theme.SetMode(ThemeMode.Light);
        }
    }
}
