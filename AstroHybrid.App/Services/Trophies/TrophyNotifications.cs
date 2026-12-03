using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AstroHybrid.App.Services.Trophies
{
    public enum TrophyNoticePhase { Enter, Hold, Exit, Done }

    public struct TrophyNoticeFrame
    {
        public TrophyNoticePhase Phase;
        public double Visibility;
        public double Glow;
    }

    public static class TrophyNoticeTimeline
    {
        public const int EnterMs = 420;
        public const int ExitMs = 420;
        public const int GlowMs = 1100;

        public static int TotalMs(int durationSeconds) =>
            Math.Max(TrophyNotificationOptions.MinDuration, Math.Min(TrophyNotificationOptions.MaxDuration, durationSeconds)) * 1000;

        public static TrophyNoticeFrame At(long elapsedMs, long totalMs)
        {
            var frame = new TrophyNoticeFrame { Phase = TrophyNoticePhase.Done };
            elapsedMs = Math.Max(0, elapsedMs);
            long exitStart = Math.Max(EnterMs, totalMs - ExitMs);
            if (elapsedMs < EnterMs)
            {
                frame.Phase = TrophyNoticePhase.Enter;
                frame.Visibility = EaseOut(elapsedMs / (double)EnterMs);
            }
            else if (elapsedMs < exitStart)
            {
                frame.Phase = TrophyNoticePhase.Hold;
                frame.Visibility = 1.0;
            }
            else if (elapsedMs < exitStart + ExitMs)
            {
                frame.Phase = TrophyNoticePhase.Exit;
                double t = (elapsedMs - exitStart) / (double)ExitMs;
                frame.Visibility = 1.0 - t * t * t;
            }
            if (frame.Phase != TrophyNoticePhase.Exit && frame.Phase != TrophyNoticePhase.Done && elapsedMs < GlowMs)
                frame.Glow = elapsedMs < EnterMs ? EaseOut(elapsedMs / (double)EnterMs) : 1.0 - EaseOut((elapsedMs - EnterMs) / (double)(GlowMs - EnterMs));
            return frame;
        }

        private static double EaseOut(double t)
        {
            double u = 1.0 - Math.Max(0.0, Math.Min(1.0, t));
            return 1.0 - u * u * u;
        }
    }

    public sealed class TrophyPreviewCard
    {
        public TrophyGrade Grade { get; set; }
        public string Name { get; set; } = "";
        public byte[]? Icon { get; set; }
    }

    public static class TrophyPreview
    {
        private static readonly TrophyGrade[] Order = { TrophyGrade.Bronze, TrophyGrade.Silver, TrophyGrade.Gold, TrophyGrade.Platinum };

        public static List<TrophyPreviewCard> Cards(int choice, TrophyPackage? package, Random random)
        {
            var grades = choice >= 0 && choice < 4 ? new[] { Order[choice] }
                : choice == 4 ? new[] { Order[random.Next(Order.Length)] }
                : Order;
            return grades.Select(grade => new TrophyPreviewCard
            {
                Grade = grade,
                Name = TrophyCatalog.GradeLabel(grade) + " Trophy (Preview)",
                Icon = SampleIcon(package, grade, random),
            }).ToList();
        }

        private static byte[]? SampleIcon(TrophyPackage? package, TrophyGrade grade, Random random)
        {
            if (package == null) return null;
            var matching = package.Trophies.Where(t => t.Grade == grade).ToList();
            return matching.Count == 0 ? null : package.IconBytes(matching[random.Next(matching.Count)].Id);
        }
    }

    // Same chime as the game (astroTrophyNotice.h), adapted from Dragon's Crown Pro PC (GPL-2.0): an original synthesis, no PlayStation sound.
    public static class TrophyChime
    {
        public const int Rate = 48000;

        public static float[] Synthesize()
        {
            float[] notes = { 783.99f, 987.77f, 1174.66f, 1567.98f };
            const float step = 0.085f, length = 1.35f;
            int count = (int)(Rate * (step * 3.0f + length));
            var samples = new float[count];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(Rate * step * n);
                float level = n + 1 == notes.Length ? 0.30f : 0.22f;
                for (int i = 0; start + i < count; i++)
                {
                    float t = i / (float)Rate;
                    float attack = Math.Min(t / 0.004f, 1.0f);
                    float decay = (float)Math.Exp(-t * 3.2f);
                    float f = notes[n];
                    double tone = Math.Sin(2 * Math.PI * f * t) + 0.32 * Math.Sin(2 * Math.PI * f * 2.0 * t) * Math.Exp(-t * 4.0) +
                                  0.12 * Math.Sin(2 * Math.PI * f * 3.01 * t) * Math.Exp(-t * 7.0);
                    samples[start + i] += (float)(level * attack * decay * tone);
                }
            }
            int fade = (int)(Rate * 0.05f);
            for (int i = 0; i < fade && i < count; i++) samples[count - 1 - i] *= i / (float)fade;
            for (int i = 0; i < count; i++) samples[i] = Math.Max(-1f, Math.Min(1f, samples[i]));
            return samples;
        }

        public static byte[] Wav(int volumePercent)
        {
            float gain = Math.Max(0, Math.Min(100, volumePercent)) / 100f;
            var samples = Synthesize();
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream))
            {
                int data = samples.Length * 2;
                writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                writer.Write(36 + data);
                writer.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Rate);
                writer.Write(Rate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                writer.Write(data);
                foreach (var sample in samples) writer.Write((short)Math.Round(sample * gain * 32767f));
            }
            return stream.ToArray();
        }
    }
}
