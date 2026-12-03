using System;
using System.Collections.Generic;
using System.IO;
using AstroHybrid.App.Services;
using Xunit;

namespace AstroHybrid.App.Tests
{
    public sealed class KeyboardPromptsTests
    {
        [Fact]
        public void TilingRoundTrips()
        {
            var tiled = new byte[0x10000];
            new Random(7).NextBytes(tiled);
            Assert.Equal(tiled, KeyboardPrompts.Swizzle(KeyboardPrompts.Deswizzle(tiled)));
        }

        [Fact]
        public void Mode6BlockDecodesCloseToItsPixels()
        {
            // A gradient between two colours (one line in RGBA space, what mode 6 stores): a badge's
            // anti-aliased edge between its face colour and the white symbol is this kind of block.
            var pixels = new byte[64];
            for (int i = 0; i < 16; i++)
            {
                double t = i / 15.0;
                pixels[i * 4] = (byte)(20 + t * 230);
                pixels[i * 4 + 1] = (byte)(60 + t * 190);
                pixels[i * 4 + 2] = (byte)(140 + t * 110);
                pixels[i * 4 + 3] = (byte)(255 - t * 120);
            }
            var block = new byte[16];
            Bc7.EncodeBlockMode6(pixels, block, 0);
            Assert.Equal(1 << 6, block[0] & 0x7F); // mode 6 marker
            var decoded = new byte[64];
            Bc7.DecodeBlock(block, 0, decoded);
            for (int i = 0; i < 64; i++) Assert.InRange(Math.Abs(decoded[i] - pixels[i]), 0, 6);
        }

        [Theory]
        [InlineData("Space", "Space")]
        [InlineData("E", "E")]
        [InlineData("Left Ctrl", "Ctrl")]
        [InlineData("Escape", "Esc")]
        [InlineData("Return", "Enter")]
        [InlineData("Mouse:Left", "mouse:left")]
        [InlineData("Keypad 4", "Num4")]
        public void LabelsAreShortForTheBadge(string key, string label) => Assert.Equal(label, KeyboardPrompts.Label(key));

        [Fact]
        public void NoTableWithoutTheGameTextures()
        {
            var folder = Path.Combine(Path.GetTempPath(), "astrohybrid-prompts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var bindings = new Dictionary<string, string?[]> { ["Cross"] = new string?[] { "Space", null } };
                Assert.Equal(0, KeyboardPrompts.WriteTable(folder, _ => null, bindings));
                Assert.False(File.Exists(Path.Combine(folder, KeyboardPrompts.FileName)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
