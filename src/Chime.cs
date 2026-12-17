using System;
using System.IO;
using System.Media;

namespace Ignite
{
    /// <summary>A short, soft three-note chime, synthesized in memory once (no sound files shipped).</summary>
    static class Chime
    {
        static byte[] wave;
        static SoundPlayer player; // kept alive while it plays

        public static void Play()
        {
            try
            {
                if (wave == null) wave = Wave();
                player?.Dispose();
                player = new SoundPlayer(new MemoryStream(wave, false));
                player.Play();
            }
            catch { }
        }

        static byte[] Wave()
        {
            const int rate = 44100;
            const double seconds = 1.25;
            int n = (int)(rate * seconds);
            var notes = new[] { (f: 783.99, at: 0.00, v: 0.9), (f: 1174.66, at: 0.10, v: 0.75), (f: 1567.98, at: 0.20, v: 0.6) };

            using (var ms = new MemoryStream(44 + n * 2))
            using (var w = new BinaryWriter(ms))
            {
                int bytes = n * 2;
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(36 + bytes);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(bytes);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate, s = 0;
                    foreach (var note in notes)
                    {
                        if (t < note.at) continue;
                        double d = t - note.at;
                        double env = (1 - Math.Exp(-d * 260)) * Math.Exp(-d * 4.0) * note.v;
                        s += env * (Math.Sin(2 * Math.PI * note.f * d) + 0.18 * Math.Sin(2 * Math.PI * note.f * 2 * d));
                    }
                    double fade = Math.Min(1, (seconds - t) / 0.08);
                    w.Write((short)Math.Max(short.MinValue, Math.Min(short.MaxValue, s * 0.13 * fade * short.MaxValue)));
                }
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
