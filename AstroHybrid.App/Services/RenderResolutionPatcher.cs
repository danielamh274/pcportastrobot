using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AstroHybrid.App.Services
{
    internal static class RenderResolutionPatcher
    {
        // PR #231 identified the tier-0 switches and tables. Cover the shared case
        // for tiers 1 and 2 as well as tiers 3 and 4, while leaving the temporal
        // output and its history arrays under the game's control.
        private static readonly Site[] Fixed1080pSites = InternalSizeSites(1920, 1080);

        private static Site[] InternalSizeSites(int width, int height) => new[]
        {
            new Site("return switch cases 0, 3 and 4",
                "C70780070000C70638040000C3C707000D0000C70650070000C3C707000F0000C70670080000C3",
                2, width, height, new[] { 2, 15, 28 }, new[] { 8, 21, 34 }),
            new Site("jump switch cases 0, 3 and 4",
                "C70780070000C70638040000EB1AC707000D0000C70650070000EB0CC707000F0000C70670080000",
                1, width, height, new[] { 2, 16, 30 }, new[] { 8, 22, 36 }),
            new Site("return switch cases 1 and 2",
                "486304814801C8FFE0C70780090000C70658050000C3", 2, width, height, new[] { 11 }, new[] { 17 }),
            new Site("jump switch cases 1 and 2",
                "486304814801C8FFE0C70780090000C70658050000EB5D", 1, width, height, new[] { 11 }, new[] { 17 }),
            new Site("tier width tables", "800700008009000080090000000D0000000F0000",
                3, width, height, new[] { 0, 4, 8, 12, 16 }, Array.Empty<int>()),
            new Site("tier height tables", "3804000058050000580500005007000070080000",
                3, width, height, Array.Empty<int>(), new[] { 0, 4, 8, 12, 16 })
        };

        // Select tier 4 where the game publishes the active render tier. This keeps
        // the 4K allocations for both TAA history images and selects the 4K output.
        private static readonly Site[] Fixed4KSites =
        {
            new Site("render tier selection",
                "80B8D58A30000074108B80B093300039C80F846FFDFFFFEB0E8B83F023000039C8",
                "80B8D58A300000EB108B80B093300039C80F846FFDFFFFEB0EB8040000009039C8")
        };

        internal static string CreateFixed1080pVariant(string sourcePath) =>
            CreateVariant(sourcePath, "Fixed1080p", "Fixed 1080p", Fixed1080pSites);

        internal static string CreateFixed4KVariant(string sourcePath) =>
            CreateVariant(sourcePath, "Fixed4K", "Fixed 4K", Fixed4KSites);

        internal static (int Width, int Height) Scaled4KRenderSize(int percent)
        {
            if (percent < 50 || percent > 100)
                throw new InvalidDataException("Set the 4K render scale to a value from 50% to 100%.");

            // 128 × 72 is the smallest 16:9 block aligned to the game's 64 × 8 requirements.
            const int blocksAt4K = 30;
            int blocks = (percent * blocksAt4K + 50) / 100;
            return (128 * blocks, 72 * blocks);
        }

        internal static string CreateScaled4KVariant(string sourcePath, int percent)
        {
            if (percent == 100)
                return CreateFixed4KVariant(sourcePath);
            var size = Scaled4KRenderSize(percent);
            var sites = Fixed4KSites.Concat(InternalSizeSites(size.Width, size.Height)).ToArray();
            return CreateVariant(sourcePath, "Fixed4K", "Fixed 4K output", sites);
        }

        private static string CreateVariant(string sourcePath, string suffix, string mode, Site[] sites)
        {
            var sourceFile = new FileInfo(sourcePath);
            string name = Path.GetFileNameWithoutExtension(sourceFile.Name) + "-" + suffix + sourceFile.Extension;
            string destination = Path.Combine(sourceFile.DirectoryName!, name);

            using var source = sourceFile.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
            var found = FindSites(source, mode, sites);
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                source.Position = 0;
                using (var variant = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(variant);
                    foreach (var pair in found)
                    {
                        foreach (long match in pair.Value)
                        {
                            variant.Position = match;
                            variant.Write(pair.Key.Replacement, 0, pair.Key.Replacement.Length);
                        }
                    }
                    variant.Flush(flushToDisk: true);
                }
#if NET8_0_OR_GREATER
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(temporary, File.GetUnixFileMode(sourceFile.FullName));
#endif
                // Shader preparation keys the executable by name, length and modification time.
                File.SetLastWriteTimeUtc(temporary, sourceFile.LastWriteTimeUtc);
                if (File.Exists(destination))
                    File.Replace(temporary, destination, null);
                else
                    File.Move(temporary, destination);

                return name;
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        private static Dictionary<Site, List<long>> FindSites(FileStream source, string mode, Site[] sites)
        {
            var offsets = sites.ToDictionary(site => site, site => new List<long>(site.Count));
            int overlap = sites.Max(site => site.Signature.Length) - 1;
            const int blockSize = 256 * 1024;
            var buffer = new byte[blockSize + overlap];
            long baseOffset = 0;

            while (baseOffset < source.Length)
            {
                int length = 0;
                while (length < buffer.Length)
                {
                    int count = source.Read(buffer, length, buffer.Length - length);
                    if (count == 0) break;
                    length += count;
                }
                foreach (var site in sites)
                {
                    int limit = Math.Min(blockSize, length - site.Signature.Length + 1);
                    int next = 0;
                    while (next < limit)
                    {
                        int match = Array.IndexOf(buffer, site.Signature[0], next, limit - next);
                        if (match < 0) break;
                        next = match + 1;
                        if (!site.Matches(buffer, match)) continue;
                        offsets[site].Add(baseOffset + match);
                        if (offsets[site].Count > site.Count)
                            throw Unsupported(mode, site, "more");
                    }
                }
                baseOffset += blockSize;
                source.Position = baseOffset;
            }
            foreach (var site in sites)
            {
                if (offsets[site].Count != site.Count)
                    throw Unsupported(mode, site, offsets[site].Count.ToString(CultureInfo.InvariantCulture));
            }
            return offsets;
        }

        private static InvalidDataException Unsupported(string mode, Site site, string found) =>
            new InvalidDataException($"This executable does not support {mode} internal resolution. Expected {site.Count} {site.Name} match(es), found {found}. Select Dynamic (game) to use the game's dynamic resolution.");

        private sealed class Site
        {
            internal readonly string Name;
            internal readonly byte[] Signature;
            internal readonly byte[] Replacement;
            internal readonly int Count;

            internal Site(string name, string hex, int count, int width, int height,
                int[] widths, int[] heights)
            {
                Name = name;
                Count = count;
                Signature = Parse(hex);
                Replacement = (byte[])Signature.Clone();
                using var writer = new BinaryWriter(new MemoryStream(Replacement));
                WriteDimensions(writer, widths, width);
                WriteDimensions(writer, heights, height);
            }

            internal Site(string name, string hex, string replacement)
            {
                Name = name;
                Count = 1;
                Signature = Parse(hex);
                Replacement = Parse(replacement);
                if (Signature.Length != Replacement.Length)
                    throw new ArgumentException("A game patch needs equal-length signatures and replacements.");
            }

            private static byte[] Parse(string hex)
            {
                var bytes = new byte[hex.Length / 2];
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                return bytes;
            }

            private static void WriteDimensions(BinaryWriter writer, int[] slots, int size)
            {
                foreach (int slot in slots)
                {
                    writer.BaseStream.Position = slot;
                    writer.Write(size);
                }
            }

            internal bool Matches(byte[] buffer, int match)
            {
                for (int i = 1; i < Signature.Length; i++)
                {
                    if (buffer[match + i] != Signature[i]) return false;
                }
                return true;
            }
        }
    }
}
