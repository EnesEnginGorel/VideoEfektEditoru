using MyProject.Video;

namespace MyProject.Engine
{
    /// <summary>
    /// Milisaniye ↔ kare numarası. fps HER ZAMAN kesirdir: 29.97 aslında 30000/1001'dir ve double'da her karede küçük hata birikir.
    /// </summary>
    public static class TimeMap
    {
        /// <summary>
        /// En yakın kare: ⌊ms·Num/(1000·Den) + 0.5⌋. Paydaları eşitleyip tamsayı bölmeyle hesaplanır:
        /// (2·ms·Num + 1000·Den) / (2000·Den). Yarım karede yukarı yuvarlar (33 ms @30fps → kare 1).
        /// </summary>
        public static long FrameAtMs(FrameRate fps, long ms)
        {
            long numerator = 2 * ms * fps.Num + 1000L * fps.Den;
            long denominator = 2000L * fps.Den;
            return FloorDiv(numerator, denominator);
        }

        /// <summary>Kare numarasının başladığı an (ms): frame·1000·Den/Num.</summary>
        public static double MsOfFrame(FrameRate fps, long frame)
        {
            return (double)(frame * 1000L * fps.Den) / fps.Num;
        }

        public static double SecondsOfMs(long ms)
        {
            return ms / 1000.0;
        }

        // C# tamsayı bölmesi sıfıra yuvarlar; negatif zamanda aşağı (floor) yuvarlamak için
        private static long FloorDiv(long a, long b)
        {
            long q = a / b;
            if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
            return q;
        }
    }
}
