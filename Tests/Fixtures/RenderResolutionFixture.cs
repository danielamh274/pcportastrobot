using System;
using System.Collections.Generic;
using System.IO;

namespace AstroHybrid.Tests
{
    internal static class RenderResolutionFixture
    {
        internal static (byte[] Original, byte[] Patched) Create(int widthTableCount = 3,
            int patchedWidth = 1920, int patchedHeight = 1080)
        {
            const string widthTable = "800700008009000080090000000D0000000F0000";
            const string heightTable = "3804000058050000580500005007000070080000";
            const string ret = "C70780070000C70638040000C3C707000D0000C70650070000C3C707000F0000C70670080000C3";
            const string jump = "C70780070000C70638040000EB1AC707000D0000C70650070000EB0CC707000F0000C70670080000";
            const string sharedRet = "486304814801C8FFE0C70780090000C70658050000C3";
            const string sharedJump = "486304814801C8FFE0C70780090000C70658050000EB5D";
            const string temporalOutput = "B9000F0000BA80090000BE70080000BF580500004C8DB3301600000F44D10F44FE";
            var widths = new List<int>();
            var heights = new List<int>();
            using var image = new MemoryStream();
            image.SetLength(256 * 1024 - 3); // Match a signature split across scanner blocks.
            image.Position = image.Length;

            void Add(string bytes, int[] widthSlots, int[] heightSlots)
            {
                int start = (int)image.Position;
                foreach (int slot in widthSlots) widths.Add(start + slot);
                foreach (int slot in heightSlots) heights.Add(start + slot);
                for (int i = 0; i < bytes.Length; i += 2)
                    image.WriteByte(Convert.ToByte(bytes.Substring(i, 2), 16));
                image.WriteByte(0xcc);
            }

            for (int i = 0; i < 2; i++)
            {
                Add(ret, new[] { 2, 15, 28 }, new[] { 8, 21, 34 });
                Add(sharedRet, new[] { 11 }, new[] { 17 });
            }
            Add(jump, new[] { 2, 16, 30 }, new[] { 8, 22, 36 });
            Add(sharedJump, new[] { 11 }, new[] { 17 });
            for (int i = 0; i < widthTableCount; i++)
                Add(widthTable, new[] { 0, 4, 8, 12, 16 }, Array.Empty<int>());
            for (int i = 0; i < 3; i++)
                Add(heightTable, Array.Empty<int>(), new[] { 0, 4, 8, 12, 16 });
            Add(temporalOutput, Array.Empty<int>(), Array.Empty<int>());

            byte[] original = image.ToArray();
            var patched = (byte[])original.Clone();
            foreach (int offset in widths)
                Buffer.BlockCopy(BitConverter.GetBytes(patchedWidth), 0, patched, offset, sizeof(int));
            foreach (int offset in heights)
                Buffer.BlockCopy(BitConverter.GetBytes(patchedHeight), 0, patched, offset, sizeof(int));
            return (original, patched);
        }
    }
}
