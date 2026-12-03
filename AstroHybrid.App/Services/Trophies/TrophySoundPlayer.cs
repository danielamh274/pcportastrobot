using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace AstroHybrid.App.Services.Trophies
{
    // Never throws: without an audio device or player the preview stays silent.
    public static class TrophySoundPlayer
    {
        private const uint SndAsync = 0x0001;
        private const uint SndNoDefault = 0x0002;
        private const uint SndMemory = 0x0004;
        private static byte[]? _playing;

        [DllImport("winmm.dll", SetLastError = false)]
        private static extern bool PlaySound(byte[] sound, IntPtr module, uint flags);

        public static void Play(int volumePercent)
        {
            if (volumePercent <= 0) return;
            try
            {
                var wav = TrophyChime.Wav(volumePercent);
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    // SND_ASYNC reads the buffer while it plays: keep it referenced until the next one.
                    _playing = wav;
                    PlaySound(wav, IntPtr.Zero, SndAsync | SndMemory | SndNoDefault);
                    return;
                }
                var file = Path.Combine(Path.GetTempPath(), "astrohybrid-trophy-preview.wav");
                File.WriteAllBytes(file, wav);
                foreach (var player in new[] { "pw-play", "paplay", "aplay" })
                {
                    try
                    {
                        var info = new ProcessStartInfo(player, player == "aplay" ? "-q \"" + file + "\"" : "\"" + file + "\"")
                        {
                            UseShellExecute = false,
                            CreateNoWindow = true,
                        };
                        using var process = Process.Start(info);
                        if (process != null) return;
                    }
                    catch (System.ComponentModel.Win32Exception)
                    {
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is EntryPointNotFoundException || ex is DllNotFoundException)
            {
            }
        }
    }
}
