
#nullable enable
namespace TabEngine;

/// <summary>
/// Represents a guitar tuning. OpenStringMidi is low->high string order.
/// </summary>
public readonly record struct Tuning(string Name, int[] OpenStringMidi)
{
    public static readonly Tuning Standard = new("EADGBE", new[] { 40, 45, 50, 55, 59, 64 });
}
