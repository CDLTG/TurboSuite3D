using TurboSuite.Shared.Helpers;
using Xunit;

namespace TurboSuite.Tests
{
    /// <summary>
    /// Oracle for the Manufacturer match key (<see cref="ManufacturerText.MatchKey"/>). Pinned against the
    /// Counts Rep Lists normalizer (<c>NormalizeMfr</c>) before it moved here, so Rep Lists output stays
    /// byte-identical — the expectations are that behavior verbatim, including its quirks (a "/" is dropped,
    /// not split: Counts expands aliases before taking the key).
    /// </summary>
    public class ManufacturerTextTests
    {
        private static string Key(string? raw) => ManufacturerText.MatchKey(raw);

        [Theory]
        [InlineData("Pure Edge Lighting", "pure edge")]
        [InlineData("Pure Edge", "pure edge")]
        [InlineData("PURE EDGE LIGHTING, INC.", "pure edge")]
        [InlineData("WAC Lighting Co.", "wac")]
        [InlineData("Lumenpulse Group USA", "lumenpulse")]
        [InlineData("USAI Lighting", "usai")]
        [InlineData("Bruck & Co", "bruck")]
        [InlineData("Acme Ltg LLC", "acme")]
        [InlineData("Acme Lights Corporation", "acme")]
        public void TrailingSuffixNoise_IsStripped(string raw, string key)
            => Assert.Equal(key, Key(raw));

        [Theory]
        [InlineData("B-K Lighting", "b k")]                 // hyphen → space
        [InlineData("O'Neil Lighting", "o neil")]            // apostrophe → space
        [InlineData("Tech (Visual Comfort)", "tech visual comfort")]   // other punctuation dropped
        [InlineData("Element/Tech", "elementtech")]          // "/" dropped (aliases split upstream)
        [InlineData("  Acuity   Brands  ", "acuity brands")]  // whitespace collapsed
        public void Punctuation_AndWhitespace(string raw, string key)
            => Assert.Equal(key, Key(raw));

        [Theory]
        [InlineData("Extant Architectural Lighting", "extant")]
        [InlineData("extant  architectural", "extant")]
        [InlineData("Architectural Lighting Works", "architectural lighting works")]  // only the Extant phrase collapses
        public void ExtantArchitectural_SpecialCase(string raw, string key)
            => Assert.Equal(key, Key(raw));

        [Theory]
        [InlineData("Lighting", "lighting")]
        [InlineData("Lighting Inc", "lighting")]
        [InlineData("Lights Inc", "lights")]
        public void NeverStripsBelowOneToken(string raw, string key)
            => Assert.Equal(key, Key(raw));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Blank_IsEmpty(string? raw)
            => Assert.Equal("", Key(raw));
    }
}
