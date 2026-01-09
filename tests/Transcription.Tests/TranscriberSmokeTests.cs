#nullable enable
using System;
using System.Collections.Generic;   // ✅ needed for IReadOnlyList<>
using FluentAssertions;
using Transcription;
using AudioDSP;
using TabEngine;
using Xunit;

public class TranscriberSmokeTests
{
    private sealed class FakePitch : IMonophonicPitchDetector
    {
        public IReadOnlyList<(int? midi, float confidence)> Detect(float[] monoSamples, int sampleRate)
            => new (int?, float)[] { (60, 0.9f), (null, 0.0f), (62, 0.8f) };
    }

    [Fact]
    public void Transcribes_sequence_to_wireformat()
    {
        var t = new Transcriber(new FakePitch());
        var txt = t.TranscribeMonophonic(Array.Empty<float>(), 44100, Tuning.Standard);
        txt.Should().Be("4:1 x 4:3");
    }
}
