using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MyProject.Video
{
    /// <summary>
    /// G83: bulunan PNG dizisi (kare_0001.png, kare_0002.png …). Yalnız ilk numaradan başlayan ARDIŞIK dosyaları içerir.
    /// Blender/After Effects kare kare dışa aktarınca bu biçimde dosyalar üretir.
    /// </summary>
    public sealed class PngSequenceInfo
    {
        internal PngSequenceInfo() { }

        public string Directory { get; internal set; }

        /// <summary>Numaradan önceki ad parçası: "kare_0001.png" için "kare_" (boş olabilir).</summary>
        public string Prefix { get; internal set; }

        /// <summary>Numaranın basamak sayısı: "0001" için 4. Dizideki her dosyada aynıdır.</summary>
        public int Digits { get; internal set; }

        /// <summary>Dizinin ilk numarası (0, 1, 1001 … olabilir).</summary>
        public long FirstNumber { get; internal set; }

        /// <summary>Ardışık dosyalar, numara sırasıyla (tam yol).</summary>
        public IReadOnlyList<string> Files { get; internal set; }

        public int Count { get { return Files.Count; } }

        /// <summary>Numaralarda delik varsa ilk eksik numara (ondan sonraki dosyalar diziye alınmaz); yoksa null.</summary>
        public long? MissingNumber { get; internal set; }

        /// <summary>Kullanıcıya söylenecek sorun (delik, farklı basamaklı komşu dosyalar); yoksa null.</summary>
        public string Warning { get; internal set; }

        /// <summary>"kare_0001–kare_0120".</summary>
        public string RangeText
        {
            get { return Name(FirstNumber) + "–" + Name(FirstNumber + Count - 1); }
        }

        /// <summary>Verilen numaralı karenin uzantısız adı.</summary>
        public string Name(long number)
        {
            return Prefix + number.ToString(CultureInfo.InvariantCulture).PadLeft(Digits, '0');
        }

        /// <summary>
        /// ffmpeg'in dizi kalıbı: "…\kare_%04d.png". ffmpeg yolun TAMAMINI printf biçimi gibi okur, bu yüzden
        /// klasör ya da önekteki '%' işareti "%%" yapılır.
        /// </summary>
        internal string Pattern
        {
            get
            {
                return Path.Combine(Directory, Prefix).Replace("%", "%%")
                    + "%0" + Digits.ToString(CultureInfo.InvariantCulture) + "d" + Path.GetExtension(Files[0]);
            }
        }

        /// <summary>
        /// Bütün karelerin PNG başlığındaki boyut ilk kareyle aynı mı? Değilse hangi dosyanın hangi boyutta olduğunu
        /// yazan InvalidDataException. Dosyaların yalnız ilk 33 baytı okunur.
        /// </summary>
        public PngHeader CheckSameSize()
        {
            PngHeader first = PngSequence.ReadHeader(Files[0]);
            for (int i = 1; i < Files.Count; i++)
            {
                PngHeader h = PngSequence.ReadHeader(Files[i]);
                if (h.Width != first.Width || h.Height != first.Height)
                    throw new InvalidDataException("PNG dizisinde boyutlar aynı değil: '" + Path.GetFileName(Files[i]) + "' " + h.Width + "x" + h.Height
                        + ", beklenen " + first.Width + "x" + first.Height + " (ilk kare '" + Path.GetFileName(Files[0])
                        + "'). Bütün kareleri aynı boyutta yeniden dışa aktarın.");
            }
            return first;
        }
    }

    /// <summary>PNG dosyasının başlığından okunan boyut.</summary>
    public struct PngHeader
    {
        public int Width { get; internal set; }
        public int Height { get; internal set; }
    }

    /// <summary>G83: dosya adından PNG dizisi tanıma. ffmpeg çalıştırmaz.</summary>
    public static class PngSequence
    {
        // Ad = önek + SONDAKİ rakam dizisi ("kare_0007" → "kare_" + "0007"). [0-9]: yalnız ASCII rakam.
        private static readonly Regex NameParts = new Regex("^(.*?)([0-9]{1,15})$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Verilen PNG bir dizinin parçasıysa diziyi döner, değilse null. Kural: ad "önek + sabit uzunlukta sayı + .png"
        /// ve aynı klasörde aynı önek + aynı basamak sayısıyla en az 2 dosya. Dizi en küçük numaradan başlar ve ilk
        /// delikte durur.
        /// </summary>
        public static PngSequenceInfo Detect(string anyFramePath)
        {
            if (string.IsNullOrWhiteSpace(anyFramePath)) return null;
            string full = Path.GetFullPath(anyFramePath);
            if (!IsPng(full) || !File.Exists(full)) return null;

            Match own = NameParts.Match(Path.GetFileNameWithoutExtension(full));
            if (!own.Success) return null;
            string prefix = own.Groups[1].Value;
            int digits = own.Groups[2].Value.Length;
            string directory = Path.GetDirectoryName(full);

            var numbered = new SortedDictionary<long, string>();
            string otherWidth = null;   // aynı önek, farklı basamak sayısı (ör. sıfırsız numaralama)
            foreach (string file in System.IO.Directory.GetFiles(directory, "*.png"))
            {
                if (!IsPng(file)) continue;   // Windows "*.png" kalıbı ".pngx" gibi uzantıları da döndürebilir
                Match m = NameParts.Match(Path.GetFileNameWithoutExtension(file));
                if (!m.Success || !string.Equals(m.Groups[1].Value, prefix, StringComparison.OrdinalIgnoreCase)) continue;
                if (m.Groups[2].Value.Length != digits) { otherWidth = Path.GetFileName(file); continue; }
                numbered[long.Parse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture)] = file;
            }
            if (numbered.Count < 2) return null;

            long first = numbered.Keys.First();
            var files = new List<string>();
            string path;
            while (numbered.TryGetValue(first + files.Count, out path)) files.Add(path);

            var info = new PngSequenceInfo { Directory = directory, Prefix = prefix, Digits = digits, FirstNumber = first, Files = files };
            var warnings = new List<string>();
            if (files.Count < numbered.Count)
            {
                info.MissingNumber = first + files.Count;
                warnings.Add("Dizide delik var: " + info.RangeText + " alındı; " + info.Name(info.MissingNumber.Value) + " eksik (sonrası alınmadı).");
            }
            if (otherWidth != null)
                warnings.Add("Farklı basamak sayılı dosyalar (ör. " + otherWidth + ") diziye alınmadı; hepsini sabit uzunlukta numaralandırın (kare_0001, kare_0002 …).");
            if (warnings.Count > 0) info.Warning = string.Join(" ", warnings.ToArray());
            return info;
        }

        /// <summary>PNG imzası + IHDR parçasından genişlik ve yükseklik. PNG değilse InvalidDataException.</summary>
        public static PngHeader ReadHeader(string path)
        {
            var b = new byte[33];
            int read = 0;
            using (FileStream fs = File.OpenRead(path))
            {
                int n;
                while (read < b.Length && (n = fs.Read(b, read, b.Length - read)) > 0) read += n;
            }
            // 89 'P' 'N' 'G' … ve 12. bayttan itibaren "IHDR"
            if (read < b.Length || b[0] != 0x89 || b[1] != 0x50 || b[2] != 0x4E || b[3] != 0x47
                || b[12] != (byte)'I' || b[13] != (byte)'H' || b[14] != (byte)'D' || b[15] != (byte)'R')
                throw new InvalidDataException("'" + Path.GetFileName(path) + "' geçerli bir PNG dosyası değil (bozuk ya da yarım kopyalanmış).");

            // PNG sayıları büyük uçlu (ilk bayt en anlamlı)
            int w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
            int h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
            if (w < 1 || h < 1) throw new InvalidDataException("'" + Path.GetFileName(path) + "' PNG boyutu geçersiz: " + w + "x" + h + ".");
            return new PngHeader { Width = w, Height = h };
        }

        private static bool IsPng(string path)
        {
            return string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase);
        }
    }
}
