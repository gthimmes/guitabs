#nullable enable
using System.Windows;
using System.Windows.Controls;
using AlphaTab;
using AlphaTab.Importer;
using AlphaTab.Model;

namespace GuitabsUI.Controls;

/// <summary>
/// WPF control that wraps AlphaTab for rendering guitar tablature.
/// </summary>
public class AlphaTabControl : ContentControl
{
    private AlphaTab.Wpf.AlphaTab? _alphaTabElement;

    public static readonly DependencyProperty AlphaTexProperty =
        DependencyProperty.Register(
            nameof(AlphaTex),
            typeof(string),
            typeof(AlphaTabControl),
            new PropertyMetadata(null, OnAlphaTexChanged));

    public string? AlphaTex
    {
        get => (string?)GetValue(AlphaTexProperty);
        set => SetValue(AlphaTexProperty, value);
    }

    public AlphaTabControl()
    {
        InitializeAlphaTab();
    }

    private void InitializeAlphaTab()
    {
        _alphaTabElement = new AlphaTab.Wpf.AlphaTab();

        // Configure settings for guitar tab display
        var settings = new Settings();
        settings.Core.Engine = "skia";
        settings.Core.EnableLazyLoading = true;
        settings.Core.UseWorkers = true;

        // Display settings
        settings.Display.Scale = 1.0;
        settings.Display.StretchForce = 0.8;
        settings.Display.LayoutMode = LayoutMode.Page;
        settings.Display.StaveProfile = StaveProfile.Tab;

        // Notation settings - show tab, hide standard notation
        settings.Notation.Elements.Set(NotationElement.ScoreMusic, false);
        settings.Notation.Elements.Set(NotationElement.GuitarTuning, true);

        // Set colors for dark theme
        settings.Display.Resources.MainGlyphColor = new AlphaTab.Model.Color(255, 255, 255, 255);
        settings.Display.Resources.SecondaryGlyphColor = new AlphaTab.Model.Color(200, 200, 200, 255);
        settings.Display.Resources.BarSeparatorColor = new AlphaTab.Model.Color(180, 180, 180, 255);
        settings.Display.Resources.StaffLineColor = new AlphaTab.Model.Color(160, 160, 160, 255);

        _alphaTabElement.Settings = settings;
        Content = _alphaTabElement;
    }

    private static void OnAlphaTexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AlphaTabControl control && e.NewValue is string alphaTex)
        {
            control.LoadAlphaTex(alphaTex);
        }
    }

    private void LoadAlphaTex(string alphaTex)
    {
        if (_alphaTabElement == null || string.IsNullOrWhiteSpace(alphaTex))
            return;

        try
        {
            // Use ScoreLoader.LoadAlphaTex which takes a string directly
            var score = ScoreLoader.LoadAlphaTex(alphaTex, _alphaTabElement.Settings ?? new Settings());

            if (score != null && score.Tracks.Count > 0)
            {
                _alphaTabElement.Tracks = new[] { score.Tracks[0] };
            }
        }
        catch
        {
            // If AlphaTex parsing fails, keep the display as-is
        }
    }

    /// <summary>
    /// Renders a score from AlphaTex markup.
    /// </summary>
    public void RenderScore(string alphaTex)
    {
        AlphaTex = alphaTex;
    }

    /// <summary>
    /// Clears the currently rendered score.
    /// </summary>
    public void Clear()
    {
        AlphaTex = null;
    }
}
