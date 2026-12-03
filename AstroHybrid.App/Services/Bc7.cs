using System;

namespace AstroHybrid.App.Services
{
    // BC7 for the button prompt textures (KeyboardPrompts): a decoder for all eight modes (BC7 format
    // specification) and a mode 6 encoder (one subset, RGBA 7.7.7.7 + p-bits, 4-bit indices), ported
    // from the encoder in PR imnotsharingmyname/pcportastrobot#422 (saulob). Pixels are RGBA bytes.
    internal static class Bc7
    {
        private static readonly ushort[] Partition2 =
        {
            0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80, 0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
            0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE, 0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
            0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A, 0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660,
            0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C, 0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22,
        };

        private static readonly string[] Partition3 =
        {
            "0011001102210222", "0001001122112221", "0000200122112211", "0222002200110111", "0000000011221122", "0011001100220022",
            "0022002211111111", "0011001122112211", "0000000011112222", "0000111111112222", "0000111122222222", "0012001200120012",
            "0112011201120112", "0122012201220122", "0011011211221222", "0011200122002220", "0001001101120112", "0111001120012200",
            "0000112211221122", "0222002200220111", "0001000100112222", "0000000100110112", "0000110011221122", "0112012201220112",
            "0000110011221122", "0012001101120222", "0110122112210110", "0000011012211221", "0022110211020022", "0110011020022222",
            "0011012201220011", "0000200022112221", "0000000221222111", "0222002200120011", "0011001200220222", "0120012001200120",
            "0000111122220000", "0120120120120120", "0120201212010120", "0011220011220011", "0011112222000011", "0101010122222222",
            "0000000021212121", "0022112200221122", "0022001100220011", "0220122102201221", "0101222222220101", "0000212121212121",
            "0101010101012222", "0222011102220111", "0002111200021112", "0000211221122112", "0222011101110222", "0002111211121112",
            "0110011001100110", "0000000021122112", "0110011022222222", "0022001100110022", "0022112211220022", "0000000000002112",
            "0002000100020001", "0222122202221222", "0101222222222222", "0111201122012220",
        };

        private static readonly byte[] Anchor2 =
        {
            15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 2, 8, 2, 2, 8, 8, 15, 2, 8, 2, 2, 8, 8, 2, 2,
            15, 15, 6, 8, 2, 8, 15, 15, 2, 8, 2, 2, 2, 15, 15, 6, 6, 2, 6, 8, 15, 15, 2, 2, 15, 15, 15, 15, 15, 2, 2, 15,
        };

        private static readonly byte[] Anchor3A =
        {
            3, 3, 15, 15, 8, 3, 15, 15, 8, 8, 6, 6, 6, 5, 3, 3, 3, 3, 8, 15, 3, 3, 6, 10, 5, 8, 8, 6, 8, 5, 15, 15,
            8, 15, 3, 5, 6, 10, 8, 15, 15, 3, 15, 5, 15, 15, 15, 15, 3, 15, 5, 5, 5, 8, 5, 10, 5, 10, 8, 13, 15, 12, 3, 3,
        };

        private static readonly byte[] Anchor3B =
        {
            15, 8, 8, 3, 15, 15, 3, 8, 15, 15, 15, 15, 15, 15, 15, 8, 15, 8, 15, 3, 15, 8, 15, 8, 3, 15, 6, 10, 15, 15, 10, 8,
            15, 3, 15, 10, 10, 8, 9, 10, 6, 15, 8, 15, 3, 6, 6, 8, 15, 3, 15, 15, 15, 15, 15, 15, 15, 15, 15, 15, 3, 15, 15, 8,
        };

        private static readonly int[] Weights2 = { 0, 21, 43, 64 };
        private static readonly int[] Weights3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
        private static readonly int[] Weights4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

        // Per mode: subsets, partition bits, rotation bits, index-selection bit, colour bits, alpha bits,
        // per-endpoint p-bit, shared p-bit, index bits, second index bits.
        private static readonly int[,] Modes =
        {
            { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 }, { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 }, { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 }, { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
            { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 }, { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 }, { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 }, { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
        };

        private static int[] WeightsFor(int bits) => bits == 2 ? Weights2 : bits == 3 ? Weights3 : Weights4;

        private struct BitReader
        {
            private readonly byte[] _data;
            private readonly int _offset;
            private int _position;

            public BitReader(byte[] data, int offset)
            {
                _data = data;
                _offset = offset;
                _position = 0;
            }

            public int Take(int count)
            {
                int value = 0;
                for (int i = 0; i < count; i++, _position++)
                {
                    value |= ((_data[_offset + (_position >> 3)] >> (_position & 7)) & 1) << i;
                }
                return value;
            }
        }

        /// Decodes the 16-byte block at data[offset] into 16 RGBA pixels (row by row) at pixels[0..63].
        public static void DecodeBlock(byte[] data, int offset, byte[] pixels)
        {
            var bits = new BitReader(data, offset);
            int mode = 0;
            while (mode < 8 && bits.Take(1) == 0) mode++;
            if (mode == 8)
            {
                Array.Clear(pixels, 0, 64);
                return;
            }
            int subsets = Modes[mode, 0], partBits = Modes[mode, 1], rotBits = Modes[mode, 2], selBits = Modes[mode, 3];
            int colorBits = Modes[mode, 4], alphaBits = Modes[mode, 5], endpointP = Modes[mode, 6], sharedP = Modes[mode, 7];
            int indexBits = Modes[mode, 8], index2Bits = Modes[mode, 9];
            int partition = bits.Take(partBits);
            int rotation = bits.Take(rotBits);
            int selection = bits.Take(selBits);
            int endpoints = subsets * 2;
            var ep = new int[endpoints, 4];
            for (int c = 0; c < 3; c++)
                for (int e = 0; e < endpoints; e++) ep[e, c] = bits.Take(colorBits);
            for (int e = 0; e < endpoints; e++) ep[e, 3] = alphaBits != 0 ? bits.Take(alphaBits) : 255;
            int cBits = colorBits, aBits = alphaBits;
            if (endpointP != 0)
            {
                for (int e = 0; e < endpoints; e++)
                {
                    int p = bits.Take(1);
                    for (int c = 0; c < 3; c++) ep[e, c] = (ep[e, c] << 1) | p;
                    if (alphaBits != 0) ep[e, 3] = (ep[e, 3] << 1) | p;
                }
                cBits++;
                if (alphaBits != 0) aBits++;
            }
            if (sharedP != 0)
            {
                for (int s = 0; s < subsets; s++)
                {
                    int p = bits.Take(1);
                    for (int e = 2 * s; e <= 2 * s + 1; e++)
                        for (int c = 0; c < 3; c++) ep[e, c] = (ep[e, c] << 1) | p;
                }
                cBits++;
            }
            for (int e = 0; e < endpoints; e++)
            {
                for (int c = 0; c < 3; c++) ep[e, c] = (ep[e, c] << (8 - cBits)) | (ep[e, c] >> (2 * cBits - 8));
                if (alphaBits != 0) ep[e, 3] = (ep[e, 3] << (8 - aBits)) | (ep[e, 3] >> (2 * aBits - 8));
            }
            var index = new int[16];
            var index2 = new int[16];
            for (int i = 0; i < 16; i++) index[i] = bits.Take(IsAnchor(subsets, partition, i) ? indexBits - 1 : indexBits);
            if (index2Bits != 0)
                for (int i = 0; i < 16; i++) index2[i] = bits.Take(i == 0 ? index2Bits - 1 : index2Bits);
            for (int i = 0; i < 16; i++)
            {
                int s = Subset(subsets, partition, i);
                int wc, wa;
                if (index2Bits == 0) wc = wa = WeightsFor(indexBits)[index[i]];
                else if (selection != 0) { wc = WeightsFor(index2Bits)[index2[i]]; wa = WeightsFor(indexBits)[index[i]]; }
                else { wc = WeightsFor(indexBits)[index[i]]; wa = WeightsFor(index2Bits)[index2[i]]; }
                var px = new int[4];
                for (int c = 0; c < 3; c++) px[c] = ((64 - wc) * ep[2 * s, c] + wc * ep[2 * s + 1, c] + 32) >> 6;
                px[3] = ((64 - wa) * ep[2 * s, 3] + wa * ep[2 * s + 1, 3] + 32) >> 6;
                if (rotation != 0)
                {
                    int t = px[3];
                    px[3] = px[rotation - 1];
                    px[rotation - 1] = t;
                }
                for (int c = 0; c < 4; c++) pixels[i * 4 + c] = (byte)px[c];
            }
        }

        private static int Subset(int subsets, int partition, int i) =>
            subsets == 1 ? 0 : subsets == 2 ? (Partition2[partition] >> i) & 1 : Partition3[partition][i] - '0';

        private static bool IsAnchor(int subsets, int partition, int i) =>
            i == 0 || (subsets == 2 && i == Anchor2[partition]) ||
            (subsets == 3 && (i == Anchor3A[partition] || i == Anchor3B[partition]));

        /// Encodes 16 RGBA pixels (row by row) as one mode 6 block at output[offset..offset+15].
        public static void EncodeBlockMode6(byte[] pixels, byte[] output, int offset)
        {
            var px = new double[16, 4];
            for (int i = 0; i < 16; i++)
                for (int c = 0; c < 4; c++) px[i, c] = pixels[i * 4 + c];
            Endpoints(px, out var e0, out var e1);
            double bestError = double.PositiveInfinity;
            int[] bestQ0 = new int[4], bestQ1 = new int[4], bestIndex = new int[16];
            int bestP0 = 0, bestP1 = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int p0 = 0; p0 < 2; p0++)
                {
                    for (int p1 = 0; p1 < 2; p1++)
                    {
                        var q0 = Quantize(e0, p0);
                        var q1 = Quantize(e1, p1);
                        var c0 = new int[4];
                        var c1 = new int[4];
                        for (int c = 0; c < 4; c++)
                        {
                            c0[c] = (q0[c] << 1) | p0;
                            c1[c] = (q1[c] << 1) | p1;
                        }
                        var index = new int[16];
                        double error = Indices(px, c0, c1, index);
                        if (error < bestError)
                        {
                            bestError = error;
                            bestQ0 = q0;
                            bestQ1 = q1;
                            bestP0 = p0;
                            bestP1 = p1;
                            bestIndex = index;
                        }
                    }
                }
                Refine(px, bestIndex, out e0, out e1);
            }
            // The anchor index has an implied 0 top bit: swap the endpoints when it would be set.
            if (bestIndex[0] >= 8)
            {
                (bestQ0, bestQ1) = (bestQ1, bestQ0);
                (bestP0, bestP1) = (bestP1, bestP0);
                for (int i = 0; i < 16; i++) bestIndex[i] = 15 - bestIndex[i];
            }
            Array.Clear(output, offset, 16);
            int position = 0;
            void Put(int value, int count)
            {
                for (int i = 0; i < count; i++, position++)
                {
                    if (((value >> i) & 1) != 0) output[offset + (position >> 3)] |= (byte)(1 << (position & 7));
                }
            }
            Put(1 << 6, 7);
            for (int c = 0; c < 4; c++)
            {
                Put(bestQ0[c], 7);
                Put(bestQ1[c], 7);
            }
            Put(bestP0, 1);
            Put(bestP1, 1);
            Put(bestIndex[0], 3);
            for (int i = 1; i < 16; i++) Put(bestIndex[i], 4);
        }

        private static void Endpoints(double[,] px, out double[] e0, out double[] e1)
        {
            var mean = new double[4];
            for (int i = 0; i < 16; i++)
                for (int c = 0; c < 4; c++) mean[c] += px[i, c] / 16.0;
            var cov = new double[4, 4];
            for (int i = 0; i < 16; i++)
                for (int a = 0; a < 4; a++)
                    for (int b = 0; b < 4; b++) cov[a, b] += (px[i, a] - mean[a]) * (px[i, b] - mean[b]) / 16.0;
            var v = new[] { 1.01, 1.0, 1.0, 1.0 };
            for (int it = 0; it < 8; it++)
            {
                var next = new double[4];
                for (int a = 0; a < 4; a++)
                    for (int b = 0; b < 4; b++) next[a] += cov[a, b] * v[b];
                double norm = Math.Sqrt(next[0] * next[0] + next[1] * next[1] + next[2] * next[2] + next[3] * next[3]);
                v = norm > 1e-9 ? new[] { next[0] / norm, next[1] / norm, next[2] / norm, next[3] / norm } : new[] { 1.0, 0.0, 0.0, 0.0 };
            }
            double tMin = double.PositiveInfinity, tMax = double.NegativeInfinity;
            for (int i = 0; i < 16; i++)
            {
                double t = 0;
                for (int c = 0; c < 4; c++) t += (px[i, c] - mean[c]) * v[c];
                tMin = Math.Min(tMin, t);
                tMax = Math.Max(tMax, t);
            }
            e0 = new double[4];
            e1 = new double[4];
            for (int c = 0; c < 4; c++)
            {
                e0[c] = mean[c] + v[c] * tMin;
                e1[c] = mean[c] + v[c] * tMax;
            }
        }

        private static int[] Quantize(double[] e, int p)
        {
            var q = new int[4];
            for (int c = 0; c < 4; c++) q[c] = (int)Math.Max(0, Math.Min(127, Math.Round((e[c] - p) / 2.0)));
            return q;
        }

        private static double Indices(double[,] px, int[] c0, int[] c1, int[] index)
        {
            var palette = new int[16, 4];
            for (int k = 0; k < 16; k++)
                for (int c = 0; c < 4; c++) palette[k, c] = ((64 - Weights4[k]) * c0[c] + Weights4[k] * c1[c] + 32) >> 6;
            double total = 0;
            for (int i = 0; i < 16; i++)
            {
                double best = double.PositiveInfinity;
                for (int k = 0; k < 16; k++)
                {
                    double err = 0;
                    for (int c = 0; c < 4; c++)
                    {
                        double d = px[i, c] - palette[k, c];
                        err += d * d;
                    }
                    if (err < best)
                    {
                        best = err;
                        index[i] = k;
                    }
                }
                total += best;
            }
            return total;
        }

        // Least-squares endpoints for the chosen indices (falls back to the mean when they are degenerate).
        private static void Refine(double[,] px, int[] index, out double[] e0, out double[] e1)
        {
            double aa = 0, ab = 0, bb = 0;
            var ax = new double[4];
            var bx = new double[4];
            var mean = new double[4];
            for (int i = 0; i < 16; i++)
            {
                double w = Weights4[index[i]] / 64.0, a = 1.0 - w;
                aa += a * a;
                ab += a * w;
                bb += w * w;
                for (int c = 0; c < 4; c++)
                {
                    ax[c] += a * px[i, c];
                    bx[c] += w * px[i, c];
                    mean[c] += px[i, c] / 16.0;
                }
            }
            double det = aa * bb - ab * ab;
            e0 = new double[4];
            e1 = new double[4];
            for (int c = 0; c < 4; c++)
            {
                if (Math.Abs(det) > 1e-6)
                {
                    e0[c] = Math.Max(0, Math.Min(255, (bb * ax[c] - ab * bx[c]) / det));
                    e1[c] = Math.Max(0, Math.Min(255, (aa * bx[c] - ab * ax[c]) / det));
                }
                else
                {
                    e0[c] = e1[c] = mean[c];
                }
            }
        }
    }
}
