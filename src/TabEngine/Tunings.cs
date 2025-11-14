
#nullable enable
namespace TabEngine;

/// <summary>
/// Represents a guitar tuning. OpenStringMidi is low->high string order.
/// </summary>
public readonly record struct Tuning(string Name, int[] OpenStringMidi)
{
    /// <summary>Standard tuning (EADGBE) - E2, A2, D3, G3, B3, E4</summary>
    public static readonly Tuning Standard = new("EADGBE", new[] { 40, 45, 50, 55, 59, 64 });

    /// <summary>Drop D tuning (DADGBE) - D2, A2, D3, G3, B3, E4</summary>
    public static readonly Tuning DropD = new("DADGBE", new[] { 38, 45, 50, 55, 59, 64 });

    /// <summary>Drop C tuning (CGCFAD) - C2, G2, C3, F3, A3, D4</summary>
    public static readonly Tuning DropC = new("CGCFAD", new[] { 36, 43, 48, 53, 57, 62 });

    /// <summary>Open G tuning (DGDGBD) - D2, G2, D3, G3, B3, D4</summary>
    public static readonly Tuning OpenG = new("DGDGBD", new[] { 38, 43, 50, 55, 59, 62 });

    /// <summary>DADGAD tuning - D2, A2, D3, G3, A3, D4</summary>
    public static readonly Tuning DADGAD = new("DADGAD", new[] { 38, 45, 50, 55, 57, 62 });

    /// <summary>Half step down (Eb standard) - Eb2, Ab2, Db3, Gb3, Bb3, Eb4</summary>
    public static readonly Tuning HalfStepDown = new("EbAbDbGbBbEb", new[] { 39, 44, 49, 54, 58, 63 });

    /// <summary>Whole step down (D standard) - D2, G2, C3, F3, A3, D4</summary>
    public static readonly Tuning WholeStepDown = new("DGCFAD", new[] { 38, 43, 48, 53, 57, 62 });

    /// <summary>Drop B tuning (BADGBE) - B1, A2, D3, G3, B3, E4</summary>
    public static readonly Tuning DropB = new("BADGBE", new[] { 35, 45, 50, 55, 59, 64 });

    /// <summary>All known tunings for detection</summary>
    public static readonly Tuning[] AllTunings = new[]
    {
        Standard,
        DropD,
        DropC,
        OpenG,
        DADGAD,
        HalfStepDown,
        WholeStepDown,
        DropB
    };
}
