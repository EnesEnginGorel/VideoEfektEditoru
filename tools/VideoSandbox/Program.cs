using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MyProject.Video;

namespace VideoSandbox
{
    /// <summary>
    /// MyProject.Video için konsol testi. Argümansız çalışır, her kontrol için GEÇTİ/KALDI yazar,
    /// sonda "TÜM KONTROLLER GEÇTİ" (çıkış kodu 0) ya da kalanları listeler (çıkış kodu 1).
    /// </summary>
    internal static partial class Program
    {
        private static string _work;
        private static int _passed;
        private static int _sabotageChecks;   // G39: adı "bilerek-boz:" ile başlayan kontroller
        private static readonly System.Collections.Generic.List<string> Failed = new System.Collections.Generic.List<string>();

        // Adımlar arası paylaşılan veri
        private static string _input;
        private static VideoInfo _inputInfo;
        private static FrameSize _preview;

        private static int Main()
        {
            MyProject.Video.PowerThrottling.DisableForCurrentProcess(); // Windows güç kısmasından çık (B-006)
            try { Console.OutputEncoding = new UTF8Encoding(false); }
            catch (IOException) { }

            var total = Stopwatch.StartNew();
            _work = Path.Combine(Path.GetTempPath(), "VideoSandbox");
            if (Directory.Exists(_work)) Directory.Delete(_work, true);
            Directory.CreateDirectory(_work);
            Console.WriteLine("Çalışma klasörü: " + _work);
            Console.WriteLine("ffmpeg: " + FfmpegLocator.FfmpegPath);
            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G108")   // yalnız ffmpeg arama sırası
            {
                Step("G108. ffmpeg arama sırası (exe yanı, sonra PATH)", StepG108);
                return Failed.Count == 0 ? 0 : 1;
            }
            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G77")   // yalnız G77 yapı adımı (geliştirme kolaylığı)
            {
                Step("G77. Müzik yapısı (bölümler + drop'lar)", StepG77);
                return Failed.Count == 0 ? 0 : 1;
            }
            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G99")   // yalnız tempo: G73 puanı + G99 gerçek müzik (geliştirme kolaylığı)
            {
                Step("G73. Sentetik müzik + vuruş bulma puanı", StepG73);
                Step("G99. Gerçek müzikte 2/3 tempo hatası", StepG99);
                return Failed.Count == 0 ? 0 : 1;
            }
            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G83")   // yalnız G83 alfa adımı (geliştirme kolaylığı)
            {
                Step("G83. Şeffaf video + PNG dizisi", StepG83);
                return Failed.Count == 0 ? 0 : 1;
            }
            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G45")   // yalnız G45 analiz adımı (geliştirme kolaylığı)
            {
                Step("G45. Analiz katmanı (FFT, onset, tempo, sessizlik, ses yüksekliği)", StepG45);
                return Failed.Count == 0 ? 0 : 1;
            }

            if (Environment.GetEnvironmentVariable("VFX_ONLY") == "G32CANCEL")   // G67-b: iptal testini tek başına N kez (VFX_REPEAT, vars. 10) koş
            {
                int repeat;
                if (!int.TryParse(Environment.GetEnvironmentVariable("VFX_REPEAT"), out repeat) || repeat < 1) repeat = 10;
                string hdOnly = Path.Combine(_work, "g32_60s_1080p.mp4");
                Ffmpeg("-y -f lavfi -i testsrc2=size=1920x1080:rate=30 -t 60 -c:v libx264 -g 15 -pix_fmt yuv420p " + Q(hdOnly));
                for (int i = 1; i <= repeat; i++)
                {
                    Console.WriteLine("-- tekrar " + i + "/" + repeat);
                    StepG32Cancel(hdOnly);
                }
                Console.WriteLine(Failed.Count == 0 ? "İPTAL TESTİ " + repeat + "/" + repeat + " GEÇTİ" : "İPTAL TESTİ KALDI: " + Failed.Count + " kontrol");
                return Failed.Count == 0 ? 0 : 1;
            }

            Step("0. FrameRate matematiği ve hata mesajları", StepBasics);
            Step("G108. ffmpeg arama sırası (exe yanı, sonra PATH)", StepG108);
            Step("1. Test videosu üret (1280x720, 30 fps, 5 sn, ses)", Step1Generate);
            Step("2. Probe: boyut, fps, süre, kare sayısı, ses", Step2Probe);
            Step("3. FitWithin(854,480)", Step3Fit);
            Step("4. Oku -> ters çevir -> yaz (ses kopyalanır)", Step4Pipeline);
            Step("5. output.mp4 doğrulaması", Step5Output);
            Step("6. startSeconds=2.0 ile okuma", Step6Seek);
            Step("7. Renk testi (BT.709, turuncu 255,128,0)", Step7Color);
            Step("8. VFR testi", Step8Vfr);
            Step("9. İptal testi (yarım dosya silinir)", Step9Cancel);
            Step("10. Rotasyon testi (dikey telefon videosu)", Step10Rotation);
            Step("11. SAR testi", Step11Sar);
            Step("12. FPS testi (30000/1001 korunur)", Step12Fps);
            Step("13. HDR algı testi", Step13Hdr);
            Step("14. Türkçe yol testi", Step14TurkishPath);
            Step("15. Job Object testi", Step15Job);
            Step("16. A/V senkron testi", Step16Sync);
            Step("17. Plan (saf karar)", Step17Plan);
            Step("18. Import + doğrulama + anahtar kareler", Step18Import);
            Step("19. Önbellek", Step19Cache);
            Step("20. İptal", Step20Cancel);
            Step("21. İlerleme", Step21Progress);
            Step("22. İçe aktarma sonrası A/V senkron", Step22Sync);
            Step("23. HDR görsel (yalnız bilgi)", Step23HdrPng);
            Step("24. BOM yedeği", Step24Bom);
            Step("25. FrameReader yeni ctor (ffprobe'suz)", Step25ReaderCtor);
            Step("26. Gerçek klipler (testdata)", Step26Real);
            Step("27. Güç kısmasından çıkma (EcoQoS)", Step27PowerThrottling);
            Step("G34. Zaman çizgisi şeritleri (küçük resim + dalga formu)", Step28MediaStrips);
            Step("G32. Sahne kesmesi + GIF", StepG32ScenesGif);
            Step("G39. ffmpeg okuma hatası denetimi (bilerek-boz)", StepG39);
            Step("G45. Analiz katmanı (FFT, onset, tempo, sessizlik, ses yüksekliği)", StepG45);
            Step("G68. Ters çalışma kopyası (parça parça ters kodlama)", StepG68);
            Step("G73. Sentetik müzik + vuruş bulma puanı", StepG73);
            Step("G99. Gerçek müzikte 2/3 tempo hatası", StepG99);
            Step("G75. Saf C# sessizlik + LUFS (ffmpeg referansıyla)", StepG75);
            Step("G77. Müzik yapısı (bölümler + drop'lar)", StepG77);
            Step("G83. Şeffaf video + PNG dizisi", StepG83);
            total.Stop();

            Console.WriteLine();
            Console.WriteLine("Toplam süre: " + total.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + " sn, geçen kontrol: " + _passed);
            Console.WriteLine("bilerek-boz kontrolü: " + _sabotageChecks + " koştu");
            if (Failed.Count == 0)
            {
                Console.WriteLine("TÜM KONTROLLER GEÇTİ");
                return 0;
            }
            Console.WriteLine("KALAN KONTROLLER:");
            foreach (string f in Failed) Console.WriteLine("  - " + f);
            return 1;
        }

        // ---------- Adımlar ----------

        private static void StepBasics()
        {
            FrameRate ntsc = FrameRate.Parse("30000/1001");
            Check("Parse(\"30000/1001\") Num/Den", ntsc.Num == 30000 && ntsc.Den == 1001, ntsc.ToString());
            Check("Parse(\"30\") = 30/1", FrameRate.Parse("30").ToString() == "30/1");
            Check("NearestStandard(29.87) = 30/1", FrameRate.NearestStandard(29.87).ToString() == "30/1", FrameRate.NearestStandard(29.87).ToString());
            Check("NearestStandard(23.98) = 24000/1001", FrameRate.NearestStandard(23.98).ToString() == "24000/1001", FrameRate.NearestStandard(23.98).ToString());
            Check("NearestStandard(29.97) = 30000/1001", FrameRate.NearestStandard(29.97).ToString() == "30000/1001");
            Check("FrameIndexAt(1.0) @30000/1001 = 30", ntsc.FrameIndexAt(1.0) == 30, ntsc.FrameIndexAt(1.0).ToString());
            Check("TimeOfFrame(30000) @30000/1001 = 1001 sn", Math.Abs(ntsc.TimeOfFrame(30000) - 1001.0) < 1e-9, ntsc.TimeOfFrame(30000).ToString(CultureInfo.InvariantCulture));
            Check("Geçersiz fps metni FormatException", Throws<FormatException>(() => FrameRate.Parse("abc")));

            Check("Olmayan dosya Probe -> FileNotFoundException", Throws<FileNotFoundException>(() => VideoInfo.Probe(Path.Combine(_work, "yok.mp4"))));
            string e = Path.Combine(_work, "tek.mp4");
            Check("Tek sayılı boyut FrameWriter -> ArgumentException", Throws<ArgumentException>(() => new FrameWriter(e, 853, 480, new FrameRate(30, 1))));
            Check("Geçersiz crf -> ArgumentOutOfRangeException", Throws<ArgumentOutOfRangeException>(() => new FrameWriter(e, 640, 480, new FrameRate(30, 1), null, 99)));
        }

        private static void Step1Generate()
        {
            _input = Path.Combine(_work, "input.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=1280x720:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 5 -c:v libx264 -pix_fmt yuv420p -c:a aac " + Q(_input));
            Check("input.mp4 oluştu", File.Exists(_input));
        }

        private static void Step2Probe()
        {
            _inputInfo = VideoInfo.Probe(_input);
            Console.WriteLine("    Probe: " + _inputInfo.Width + "x" + _inputInfo.Height + ", fps=" + _inputInfo.Fps + " (" + _inputInfo.Fps.Value.ToString("F3", CultureInfo.InvariantCulture)
                + "), süre=" + _inputInfo.Duration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture) + " sn, kare=" + _inputInfo.FrameCount + ", ses=" + _inputInfo.HasAudio + " (" + _inputInfo.AudioCodec + ")");
            Check("Boyut 1280x720", _inputInfo.Width == 1280 && _inputInfo.Height == 720);
            Check("Fps 30/1", _inputInfo.Fps.Num == 30 && _inputInfo.Fps.Den == 1, _inputInfo.Fps.ToString());
            Check("Süre ~5 sn", Math.Abs(_inputInfo.Duration.TotalSeconds - 5.0) <= 0.1);
            Check("Kare sayısı 150", _inputInfo.FrameCount == 150, _inputInfo.FrameCount.ToString());
            Check("Ses var, aac", _inputInfo.HasAudio && _inputInfo.AudioCodec == "aac");
            Check("VFR değil", !_inputInfo.IsVariableFrameRate);
            Check("Rotasyon 0, SAR 1:1, görünen 1280x720", _inputInfo.Rotation == 0 && _inputInfo.SampleAspectRatio == "1:1" && _inputInfo.DisplayWidth == 1280 && _inputInfo.DisplayHeight == 720,
                _inputInfo.Rotation + " " + _inputInfo.SampleAspectRatio + " " + _inputInfo.DisplayWidth + "x" + _inputInfo.DisplayHeight);
            Check("HDR değil, pix_fmt yuv420p", !_inputInfo.IsHdr && _inputInfo.PixelFormat == "yuv420p", _inputInfo.PixelFormat);
        }

        private static void Step3Fit()
        {
            _preview = _inputInfo.FitWithin(854, 480);
            Console.WriteLine("    FitWithin(854,480) = " + _preview);
            Check("1280x720 -> 854x480", _preview.Width == 854 && _preview.Height == 480, _preview.ToString());
            Check("Büyütmez: FitWithin(4000,3000) = 1280x720", _inputInfo.FitWithin(4000, 3000).ToString() == "1280x720");
            FrameSize odd = _inputInfo.FitWithin(853, 479);
            Check("Sonuç hep çift ve kutuya sığar", odd.Width % 2 == 0 && odd.Height % 2 == 0 && odd.Width <= 853 && odd.Height <= 479, odd.ToString());
        }

        private static void Step4Pipeline()
        {
            string output = Path.Combine(_work, "output.mp4");
            var buffer = new byte[_preview.Width * _preview.Height * 4]; // tek tampon, tüm karelerde yeniden kullanılır
            var sw = Stopwatch.StartNew();
            int frames = 0;
            using (var reader = new FrameReader(_input, _preview.Width, _preview.Height, _inputInfo.Fps))
            using (var writer = new FrameWriter(output, _preview.Width, _preview.Height, _inputInfo.Fps, _input))
            {
                Check("FrameSizeBytes = w*h*4", reader.FrameSizeBytes == _preview.Width * _preview.Height * 4 && writer.FrameSizeBytes == reader.FrameSizeBytes);
                while (reader.ReadFrame(buffer))
                {
                    Invert(buffer);
                    writer.WriteFrame(buffer);
                    frames++;
                }
                Check("Okuma sırasında ffmpeg hatası yok", reader.LastError.Trim().Length == 0, reader.LastError.Trim());
                writer.Finish();
                Check("FramesRead = FramesWritten", reader.FramesRead == writer.FramesWritten && writer.FramesWritten == frames);
            }
            sw.Stop();
            double fps = frames / sw.Elapsed.TotalSeconds;
            Console.WriteLine("    İşleme hızı (854x480, oku+ters çevir+yaz): " + frames + " kare, " + sw.Elapsed.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture)
                + " sn = " + fps.ToString("F1", CultureInfo.InvariantCulture) + " kare/sn" + (fps > 30 ? "" : "  (UYARI: hedef > 30 kare/sn)"));
            Check("150 kare işlendi (±1)", Math.Abs(frames - 150) <= 1, frames.ToString());
        }

        private static void Step5Output()
        {
            string output = Path.Combine(_work, "output.mp4");
            VideoInfo o = VideoInfo.Probe(output);
            Console.WriteLine("    output.mp4: " + o.Width + "x" + o.Height + ", fps=" + o.Fps + ", süre=" + o.Duration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)
                + ", kare=" + o.FrameCount + ", ses=" + o.HasAudio + " (" + o.AudioCodec + "), pix_fmt=" + o.PixelFormat + ", renk=" + o.ColorSpace + "/" + o.ColorPrimaries + "/" + o.ColorTransfer);
            Check("Boyut 854x480", o.Width == 854 && o.Height == 480);
            Check("Kare sayısı girdiyle aynı (±1)", Math.Abs(o.FrameCount.GetValueOrDefault() - _inputInfo.FrameCount.GetValueOrDefault()) <= 1, o.FrameCount.ToString());
            Check("Süre ±0.1 sn", Math.Abs(o.Duration.TotalSeconds - _inputInfo.Duration.TotalSeconds) <= 0.1);
            Check("Ses var (aac, kopya)", o.HasAudio && o.AudioCodec == "aac");
            Check("BT.709 etiketli, yuv420p", o.ColorSpace == "bt709" && o.ColorPrimaries == "bt709" && o.ColorTransfer == "bt709" && o.PixelFormat == "yuv420p");

            // Gözle bakmak için bir kare PNG olarak çıkar (renkler ters olmalı)
            Ffmpeg("-y -ss 1 -i " + Q(Path.Combine(_work, "output.mp4")) + " -frames:v 1 " + Q(Path.Combine(_work, "kare.png")));
            Check("kare.png çıkarıldı", File.Exists(Path.Combine(_work, "kare.png")));
        }

        private static void Step6Seek()
        {
            var buffer = new byte[_preview.Width * _preview.Height * 4];
            var sw = Stopwatch.StartNew();
            long count = 0;
            long firstFrameMs = -1;
            using (var reader = new FrameReader(_input, _preview.Width, _preview.Height, _inputInfo.Fps, 2.0))
            {
                while (reader.ReadFrame(buffer))
                {
                    if (count == 0) firstFrameMs = sw.ElapsedMilliseconds;
                    count++;
                }
                Console.WriteLine("    startSeconds=2.0: ilk kare " + firstFrameMs + " ms'de geldi, toplam " + count + " kare = "
                    + (count / _inputInfo.Fps.Value).ToString("F2", CultureInfo.InvariantCulture) + " sn");
            }
            Check("Yaklaşık 3 sn'lik kare (90 ±2)", Math.Abs(count - 90) <= 2, count.ToString());
        }

        private static void Step7Color()
        {
            string color = Path.Combine(_work, "color.mp4");
            Ffmpeg("-y -f lavfi -i color=c=0xFF8000:size=640x360:rate=30 -t 1 -c:v libx264 -pix_fmt yuv420p -colorspace bt709 -color_primaries bt709 -color_trc bt709 " + Q(color));

            var buffer = new byte[640 * 360 * 4];
            int[] before = ReadCenterPixel(color, 640, 360, buffer);
            Console.WriteLine("    Giriş okuma (R,G,B) = " + before[0] + "," + before[1] + "," + before[2] + "  (beklenen 255,128,0)");
            CheckNear("Giriş okuma R", before[0], 255, 6);
            CheckNear("Giriş okuma G", before[1], 128, 6);
            CheckNear("Giriş okuma B", before[2], 0, 6);

            // Aynı kareyi DEĞİŞTİRMEDEN yaz, tekrar oku
            string rewritten = Path.Combine(_work, "color_out.mp4");
            using (var reader = new FrameReader(color, 640, 360, new FrameRate(30, 1)))
            using (var writer = new FrameWriter(rewritten, 640, 360, new FrameRate(30, 1)))
            {
                while (reader.ReadFrame(buffer)) writer.WriteFrame(buffer);
                writer.Finish();
            }
            int[] after = ReadCenterPixel(rewritten, 640, 360, buffer);
            Console.WriteLine("    Yaz+oku (R,G,B) = " + after[0] + "," + after[1] + "," + after[2]);
            CheckNear("Yaz+oku R", after[0], 255, 6);
            CheckNear("Yaz+oku G", after[1], 128, 6);
            CheckNear("Yaz+oku B", after[2], 0, 6);

            // Etiketsiz kaynak da BT.709 varsayılmalı (FrameReader in_color_matrix=bt709)
            // Ham .h264 akışı: mp4'ün colr kutusu olmadığı için etiketi yalnız SPS belirler, onu da "bilinmiyor" (2) yapıyoruz
            string untagged = Path.Combine(_work, "color_untagged.h264");
            Ffmpeg("-y -i " + Q(rewritten) + " -c:v copy -an -bsf:v h264_mp4toannexb,h264_metadata=matrix_coefficients=2:colour_primaries=2:transfer_characteristics=2 -f h264 " + Q(untagged));
            Check("Etiketsiz kaynak (color_space bilinmiyor)", VideoInfo.Probe(untagged).ColorSpace == null, VideoInfo.Probe(untagged).ColorSpace);
            int[] un = ReadCenterPixel(untagged, 640, 360, buffer);
            Console.WriteLine("    Etiketsiz kaynak okuma (R,G,B) = " + un[0] + "," + un[1] + "," + un[2]);
            CheckNear("Etiketsiz R", un[0], 255, 6);
            CheckNear("Etiketsiz G", un[1], 128, 6);
            CheckNear("Etiketsiz B", un[2], 0, 6);
        }

        private static void Step8Vfr()
        {
            string vfr = Path.Combine(_work, "vfr.mp4");
            // İlk 30 kare 1/30 sn aralıkla, sonrası her karede 0.02 sn ek gecikmeyle: kare aralıkları eşit değil
            Ffmpeg("-y -f lavfi -i testsrc2=size=320x180:rate=30 -frames:v 90 -vf \"setpts='N/30/TB+if(gt(N,30),0.02*(N-30)/TB,0)'\" -fps_mode vfr -c:v libx264 -pix_fmt yuv420p " + Q(vfr));
            VideoInfo info = VideoInfo.Probe(vfr);
            double seconds = info.Duration.TotalSeconds;
            Console.WriteLine("    VFR: fps(avg)=" + info.Fps + " (" + info.Fps.Value.ToString("F2", CultureInfo.InvariantCulture) + "), süre=" + seconds.ToString("F3", CultureInfo.InvariantCulture)
                + ", kare=" + info.FrameCount + ", IsVariableFrameRate=" + info.IsVariableFrameRate);
            Check("IsVariableFrameRate = true", info.IsVariableFrameRate);

            var buffer = new byte[320 * 180 * 4];
            long count = 0;
            using (var reader = new FrameReader(vfr, 320, 180, new FrameRate(30, 1)))
                while (reader.ReadFrame(buffer)) count++;
            double expected = seconds * 30;
            Console.WriteLine("    fps=30 ile okunan kare: " + count + " (beklenen ~" + expected.ToString("F1", CultureInfo.InvariantCulture) + ")");
            Check("Sabit fps okumada kare sayısı = süre x 30 (±2)", Math.Abs(count - expected) <= 2, count + " vs " + expected.ToString("F1", CultureInfo.InvariantCulture));
        }

        private static void Step9Cancel()
        {
            string cancel = Path.Combine(_work, "iptal.mp4");
            var buffer = new byte[640 * 360 * 4];
            var writer = new FrameWriter(cancel, 640, 360, new FrameRate(30, 1));
            for (int i = 0; i < 10; i++) writer.WriteFrame(buffer);
            writer.Dispose(); // Finish ÇAĞRILMADAN
            Check("Yarım çıktı dosyası diskte yok", !File.Exists(cancel));
            writer.Dispose();
            Check("İkinci Dispose güvenli", true);

            var reader = new FrameReader(_input, 640, 360, new FrameRate(30, 1));
            reader.ReadFrame(buffer);
            reader.Dispose();
            reader.Dispose();
            Check("FrameReader iki kez Dispose güvenli", true);
        }

        private static void Step10Rotation()
        {
            string rot = Path.Combine(_work, "rot.mp4");
            Ffmpeg("-y -display_rotation 90 -i " + Q(_input) + " -c copy " + Q(rot));
            VideoInfo info = VideoInfo.Probe(rot);
            Console.WriteLine("    rot.mp4: kodlanmış " + info.Width + "x" + info.Height + ", Rotation=" + info.Rotation + ", görünen " + info.DisplayWidth + "x" + info.DisplayHeight);
            Check("Kodlanmış boyut 1280x720", info.Width == 1280 && info.Height == 720);
            Check("Rotation = 90", info.Rotation == 90, info.Rotation.ToString());
            Check("Görünen boyut 720x1280", info.DisplayWidth == 720 && info.DisplayHeight == 1280);
            FrameSize fit = info.FitWithin(854, 480);
            Check("FitWithin(854,480) = 270x480", fit.Width == 270 && fit.Height == 480, fit.ToString());

            var buffer = new byte[fit.Width * fit.Height * 4];
            long count = 0;
            using (var reader = new FrameReader(rot, fit.Width, fit.Height, info.Fps))
            {
                Check("Kare bayt sayısı 270*480*4", reader.FrameSizeBytes == 270 * 480 * 4);
                while (reader.ReadFrame(buffer)) count++;
            }
            Check("Kare sayısı 150 (±1)", Math.Abs(count - 150) <= 1, count.ToString());

            // Ezilmediğinin kanıtı: dönmüş karenin üst sol köşesi, orijinalin sol alt/sağ üst köşesi gibi bir içerik taşır;
            // burada yalnız karenin gerçekten dolu geldiğini (hepsi sıfır değil) doğruluyoruz.
            using (var reader = new FrameReader(rot, fit.Width, fit.Height, info.Fps))
            {
                reader.ReadFrame(buffer);
                long sum = 0;
                for (int i = 0; i < buffer.Length; i += 97) sum += buffer[i];
                Check("İlk kare boş değil", sum > 0);
            }
        }

        private static void Step11Sar()
        {
            string sar = Path.Combine(_work, "sar.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=720x480:rate=30 -t 1 -vf setsar=32/27 -c:v libx264 -pix_fmt yuv420p " + Q(sar));
            VideoInfo info = VideoInfo.Probe(sar);
            Console.WriteLine("    sar.mp4: SAR=" + info.SampleAspectRatio + ", kodlanmış " + info.Width + "x" + info.Height + ", görünen " + info.DisplayWidth + "x" + info.DisplayHeight);
            Check("SAR \"32:27\"", info.SampleAspectRatio == "32:27", info.SampleAspectRatio);
            Check("Görünen 854x480", info.DisplayWidth == 854 && info.DisplayHeight == 480);
            FrameSize fit = info.FitWithin(854, 480);
            Check("FitWithin(854,480) = 854x480", fit.Width == 854 && fit.Height == 480, fit.ToString());
        }

        private static void Step12Fps()
        {
            string ntscPath = Path.Combine(_work, "ntsc.mp4");
            var rate = FrameRate.Parse("30000/1001");
            var buffer = new byte[320 * 180 * 4];
            using (var writer = new FrameWriter(ntscPath, 320, 180, rate))
            {
                for (int i = 0; i < 60; i++)
                {
                    buffer[0] = (byte)i; // her karede küçük fark
                    writer.WriteFrame(buffer);
                }
                writer.Finish();
            }
            VideoInfo info = VideoInfo.Probe(ntscPath);
            Console.WriteLine("    ntsc.mp4: fps=" + info.Fps + ", kare=" + info.FrameCount);
            Check("Probe fps tam 30000/1001", info.Fps.Num == 30000 && info.Fps.Den == 1001, info.Fps.ToString());
            Check("60 kare", info.FrameCount == 60, info.FrameCount.ToString());
            Check("r_frame_rate gerçekten 30000/1001 (ffprobe ham)", RawFrameRate(ntscPath) == "30000/1001", RawFrameRate(ntscPath));
        }

        private static void Step13Hdr()
        {
            string hdr = Path.Combine(_work, "hdr.mp4");
            Ffmpeg("-y -f lavfi -i color=c=0xFF8000:size=640x360:rate=30 -t 1 -vf format=yuv420p10le -c:v libx265 "
                + "-x265-params log-level=error:colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc "
                + "-color_primaries bt2020 -color_trc arib-std-b67 -colorspace bt2020nc " + Q(hdr));
            VideoInfo info = VideoInfo.Probe(hdr);
            Console.WriteLine("    hdr.mp4: transfer=" + info.ColorTransfer + ", pix_fmt=" + info.PixelFormat + ", IsHdr=" + info.IsHdr);
            Check("IsHdr = true", info.IsHdr);
            Check("ColorTransfer = arib-std-b67", info.ColorTransfer == "arib-std-b67", info.ColorTransfer);
            Check("PixelFormat = yuv420p10le", info.PixelFormat == "yuv420p10le", info.PixelFormat);
            Check("input.mp4 HDR değil", !_inputInfo.IsHdr);
        }

        private static void Step14TurkishPath()
        {
            string tr = Path.Combine(_work, "çekim_ğüşİ.mp4");
            File.Copy(_input, tr, true);
            VideoInfo info = VideoInfo.Probe(tr);
            Check("Probe başarılı, Path aynen geri okunuyor", info.Path == tr && info.Width == 1280, info.Path);
            var buffer = new byte[320 * 180 * 4];
            using (var reader = new FrameReader(tr, 320, 180, info.Fps))
                Check("FrameReader Türkçe yoldan ilk kareyi okudu", reader.ReadFrame(buffer), reader.LastError.Trim());

            // Türkçe çıktı yolu ve ses kaynağı da çalışmalı
            string trOut = Path.Combine(_work, "çıktı_İıŞş.mp4");
            using (var reader = new FrameReader(tr, 320, 180, info.Fps))
            using (var writer = new FrameWriter(trOut, 320, 180, info.Fps, tr))
            {
                while (reader.ReadFrame(buffer)) writer.WriteFrame(buffer);
                writer.Finish();
            }
            Check("Türkçe adlı çıktı + ses kaynağı yazıldı", File.Exists(trOut) && VideoInfo.Probe(trOut).HasAudio);
        }

        private static void Step27PowerThrottling()
        {
            Check("DisableForCurrentProcess true (Win11)", PowerThrottling.DisableForCurrentProcess(), PowerThrottling.LastError);
            using (var reader = new FrameReader(_input, 320, 180, _inputInfo.Fps))
            {
                // FfmpegProcess.Start zaten çağırdı; ayrıca elle de çağrılabilir olmalı
                Process child = Process.GetProcessById(reader.ProcessId);
                Check("ffmpeg çocuğu için DisableFor true", PowerThrottling.DisableFor(child), PowerThrottling.LastError);
            }
        }

        private static void Step15Job()
        {
            var buffer = new byte[320 * 180 * 4];
            using (var reader = new FrameReader(_input, 320, 180, _inputInfo.Fps))
            {
                reader.ReadFrame(buffer);
                bool inJob = ChildProcessJob.IsAssigned(reader.ProcessId);
                Check("FrameReader'ın ffmpeg süreci Job Object içinde", inJob, "pid=" + reader.ProcessId + " LastError=" + ChildProcessJob.LastError);
            }
            using (var writer = new FrameWriter(Path.Combine(_work, "job.mp4"), 320, 180, _inputInfo.Fps))
            {
                // writer'ın sürecine dışarıdan erişim yok; en azından ChildProcessJob hata bildirmemiş olmalı
                Check("Job Object hatası yok", ChildProcessJob.LastError == null, ChildProcessJob.LastError);
            }
        }

        private static void Step16Sync()
        {
            string syncIn = Path.Combine(_work, "sync_in.mp4");
            string syncOut = Path.Combine(_work, "sync_out.mp4");
            Ffmpeg("-y -f lavfi -i \"color=c=black:size=640x360:rate=30,drawbox=c=white:t=fill:enable='between(t,1,1.03)'\" "
                + "-f lavfi -i \"sine=frequency=1000:sample_rate=48000,volume=volume=0:enable='lt(t,1)'\" -t 3 -c:v libx264 -pix_fmt yuv420p -c:a aac " + Q(syncIn));

            var rate = VideoInfo.Probe(syncIn).Fps;
            var buffer = new byte[640 * 360 * 4];
            using (var reader = new FrameReader(syncIn, 640, 360, rate))
            using (var writer = new FrameWriter(syncOut, 640, 360, rate, syncIn))
            {
                while (reader.ReadFrame(buffer)) writer.WriteFrame(buffer);
                writer.Finish();
            }

            double videoTime = -1;
            using (var reader = new FrameReader(syncOut, 640, 360, rate))
            {
                long index = 0;
                while (reader.ReadFrame(buffer))
                {
                    if (MeanBrightness(buffer) > 128) { videoTime = reader.TimeOfFrame(index); break; }
                    index++;
                }
            }

            string silence = FfmpegText("-nostats -i " + Q(syncOut) + " -af silencedetect=n=-40dB:d=0.2 -f null -");
            Match m = Regex.Match(silence, @"silence_end:\s*(-?\d+(\.\d+)?)");
            double audioTime = m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            double diff = Math.Abs(audioTime - videoTime);
            Console.WriteLine("    İlk beyaz kare = " + videoTime.ToString("F4", CultureInfo.InvariantCulture) + " sn, ses başlangıcı = "
                + audioTime.ToString("F4", CultureInfo.InvariantCulture) + " sn, fark = " + diff.ToString("F4", CultureInfo.InvariantCulture) + " sn");
            Check("Beyaz kare bulundu", videoTime >= 0);
            Check("Ses başlangıcı bulundu", audioTime >= 0);
            Check("|ses - görüntü| <= 0.034 sn", videoTime >= 0 && audioTime >= 0 && diff <= 0.034, diff.ToString("F4", CultureInfo.InvariantCulture));
        }

        // ---------- G32: sahne kesmesi + GIF ----------

        private static void StepG32ScenesGif()
        {
            // 3 parça × 1 sn, farklı içerik: hareketli desen / renk çubukları / düz kırmızı → kesmeler 1000 ve 2000 ms'de
            string three = Path.Combine(_work, "g32_uc_sahne.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=640x360:rate=30:duration=1 -f lavfi -i smptebars=size=640x360:rate=30:duration=1"
                + " -f lavfi -i color=c=red:size=640x360:rate=30:duration=1 -filter_complex \"[0:v][1:v][2:v]concat=n=3:v=1[v]\" -map \"[v]\""
                + " -c:v libx264 -pix_fmt yuv420p " + Q(three));
            SceneDetectResult r = SceneDetector.Detect(three);
            string list = string.Join(", ", r.Cuts.ConvertAll(c => c.AtMs + " ms (puan " + c.Score.ToString("0.000", CultureInfo.InvariantCulture) + ")"));
            Console.WriteLine("    Kesmeler: " + list + "; süre " + (long)r.Elapsed.TotalMilliseconds + " ms");
            Check("3 parçalı videoda 2 kesme", r.Cuts.Count == 2, list);
            if (r.Cuts.Count == 2)
            {
                Check("1. kesme 1000 ± 40 ms", Math.Abs(r.Cuts[0].AtMs - 1000) <= 40, r.Cuts[0].AtMs.ToString(CultureInfo.InvariantCulture));
                Check("2. kesme 2000 ± 40 ms", Math.Abs(r.Cuts[1].AtMs - 2000) <= 40, r.Cuts[1].AtMs.ToString(CultureInfo.InvariantCulture));
                Check("puanlar okundu (eşik 0.4 üstü)", r.Cuts.TrueForAll(c => c.Score > 0.4 && c.Score <= 1.0));
            }

            string flat = Path.Combine(_work, "g32_tek_sahne.mp4");
            Ffmpeg("-y -f lavfi -i color=c=blue:size=640x360:rate=30:duration=3 -c:v libx264 -pix_fmt yuv420p " + Q(flat));
            Check("düz tek sahne videoda 0 kesme", SceneDetector.Detect(flat).Cuts.Count == 0);

            string message = null;
            try { SceneDetector.Detect(three, 1.2); }
            catch (ArgumentException ex) { message = ex.Message; }
            Check("eşik 1.2 → ArgumentException, mesajda geçerli aralık", message != null && message.Contains("0.05") && message.Contains("0.95"), message);

            var merged = SceneDetector.Merge(new[]
            {
                new SceneCut { AtMs = 1200 }, new SceneCut { AtMs = 0 }, new SceneCut { AtMs = 1000 }, new SceneCut { AtMs = 1600 }
            });
            Check("birleştirme: 0, 1000, 1200, 1600 → 0, 1000, 1600 (< 300 ms ise ilki kalır)",
                string.Join(",", merged.ConvertAll(c => c.AtMs.ToString(CultureInfo.InvariantCulture))) == "0,1000,1600");

            // 60 sn 1080p: hız ölçümü + iptal testi aynı videoda
            string hd = Path.Combine(_work, "g32_60s_1080p.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=1920x1080:rate=30 -t 60 -c:v libx264 -g 15 -pix_fmt yuv420p " + Q(hd));
            SceneDetectResult hr = SceneDetector.Detect(hd);
            double sec = hr.Elapsed.TotalSeconds;
            Console.WriteLine("    60 sn 1080p Detect: " + sec.ToString("F2", CultureInfo.InvariantCulture) + " sn (hedef ≤ 6), " + hr.Cuts.Count + " kesme");
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            if (sec > 6 && !strict) Console.WriteLine("    UYARI (yavaş, makine yüklü olabilir): " + sec.ToString("F2", CultureInfo.InvariantCulture) + " sn > 6");
            Check("60 sn 1080p Detect süresi (sınır 6 sn; yalnız VFX_PERF_STRICT=1 iken kapı)", !strict || sec <= 6);

            StepG32Cancel(hd);
            StepG32Gif(three);
        }

        /// <summary>
        /// G67-b: kararlı iptal testi. Eskiden "ilk ilerleme olayı"nı bekliyordu; ama kesme bulunmayan videoda ffmpeg ilerlemeyi yalnız EN SONDA
        /// ("progress=end") yazar (out_time_us=N/A): olay geldiğinde süreç çoktan bitmişti ve "iptal öncesi ffmpeg çalışıyor" bazen KALIYORDU.
        /// Şimdi (1) kaynak ~10 dk'lık (60 sn'lik dosya -c copy ile 10 kez art arda): ffmpeg onlarca sn sürer, (2) iptal, ffmpeg SÜRECİ
        /// başlar başlamaz (SceneDetector.LastProcessId değişince) verilir. Sabit bekleme (Sleep sabiti) yok; yalnız "oldu mu?" yoklaması.
        /// </summary>
        private static void StepG32Cancel(string video)
        {
            string longVideo = Path.Combine(_work, "g67b_long_cancel.mp4");
            if (!File.Exists(longVideo)) Ffmpeg("-y -stream_loop 9 -i " + Q(video) + " -c copy " + Q(longVideo));
            int before = SceneDetector.LastProcessId;
            bool cancelled = false;
            using (var cts = new System.Threading.CancellationTokenSource())
            {
                var worker = new System.Threading.Thread(() =>
                {
                    try { SceneDetector.Detect(longVideo, 0.4, null, cts.Token); }
                    catch (OperationCanceledException) { cancelled = true; }
                    catch (Exception ex) { Console.WriteLine("    Detect beklenmeyen istisna: " + ex.Message); }
                });
                worker.Start();
                var wait = Stopwatch.StartNew();
                while (SceneDetector.LastProcessId == before && worker.IsAlive && wait.ElapsedMilliseconds < 20000) System.Threading.Thread.Sleep(1);

                int pid = SceneDetector.LastProcessId;
                Process ff = null;
                try { ff = Process.GetProcessById(pid); } catch (ArgumentException) { }
                bool running = pid != before && ff != null && !ff.HasExited;
                Check("iptal öncesi ffmpeg çalışıyor (pid " + pid + ")", running);

                var sw = Stopwatch.StartNew();
                cts.Cancel();
                while (ff != null && !ff.HasExited && sw.ElapsedMilliseconds < 2000) System.Threading.Thread.Sleep(1);
                long killMs = sw.ElapsedMilliseconds;
                worker.Join(5000);
                Console.WriteLine("    İptal → ffmpeg'in ölmesi: " + killMs + " ms");
                Check("iptal 100 ms içinde ffmpeg'i öldürdü (" + killMs + " ms)", running && ff.HasExited && killMs <= 100);
                Check("Detect OperationCanceledException fırlattı", cancelled);
                if (ff != null) ff.Dispose();
            }
        }

        private static void StepG32Gif(string threeSec)
        {
            // 2 sn'lik kaynak → 15 fps GIF ≈ 30 kare
            string two = Path.Combine(_work, "g32_iki_sn.mp4");
            Ffmpeg("-y -f lavfi -i testsrc2=size=1280x720:rate=30:duration=2 -c:v libx264 -pix_fmt yuv420p " + Q(two));
            string gif = Path.Combine(_work, "g32.gif");
            TimeSpan t = GifEncoder.Encode(two, gif);
            Check("GIF oluştu (" + (long)t.TotalMilliseconds + " ms)", File.Exists(gif) && !File.Exists(gif + ".part"));
            string probe = G32Ffprobe("-v error -count_frames -select_streams v:0 -show_entries stream=width,nb_read_frames -of csv=p=0 " + Q(gif));
            string[] parts = probe.Trim().Split(',');
            int w = 0, frames = 0;
            bool parsed = parts.Length >= 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out w)
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out frames);
            Check("GIF genişliği 480", parsed && w == 480, probe);
            Check("GIF kare sayısı 30 ± 2 (" + frames + ")", parsed && Math.Abs(frames - 30) <= 2, probe);

            Check("GIF fps 40 → ArgumentOutOfRangeException", Throws<ArgumentOutOfRangeException>(() => GifEncoder.Encode(two, gif, 40)));
            Check("GIF genişlik 2000 → ArgumentOutOfRangeException", Throws<ArgumentOutOfRangeException>(() => GifEncoder.Encode(two, gif, 15, 2000)));

            // İptal edilmiş belirteç: yarım dosya kalmaz
            string cancelled = Path.Combine(_work, "g32_iptal.gif");
            using (var cts = new System.Threading.CancellationTokenSource())
            {
                cts.Cancel();
                Check("iptal edilmiş GIF → OperationCanceledException", Throws<OperationCanceledException>(() => GifEncoder.Encode(threeSec, cancelled, 15, 480, null, cts.Token)));
            }
            Check("iptalde GIF ve .part yok", !File.Exists(cancelled) && !File.Exists(cancelled + ".part"));
        }

        private static string G32Ffprobe(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfprobePath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = new UTF8Encoding(false)
            };
            using (var p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                return text;
            }
        }

        private sealed class G32Progress : IProgress<double>
        {
            private readonly Action<double> _on;
            public G32Progress(Action<double> on) { _on = on; }
            public void Report(double value) { _on(value); }
        }

        // ---------- Yardımcılar ----------

        private static void Step(string title, Action body)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title + " ==");
            try
            {
                body();
            }
            catch (Exception ex)
            {
                Fail(title + " -> beklenmeyen hata", ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static void Check(string name, bool ok, string detail = null)
        {
            if (name.StartsWith("bilerek-boz:", StringComparison.Ordinal)) _sabotageChecks++;
            if (ok)
            {
                _passed++;
                Console.WriteLine("  GEÇTİ  " + name);
            }
            else
            {
                Fail(name, detail);
            }
        }

        private static void Fail(string name, string detail)
        {
            Failed.Add(name + (string.IsNullOrEmpty(detail) ? "" : " [" + detail + "]"));
            Console.WriteLine("  KALDI  " + name + (string.IsNullOrEmpty(detail) ? "" : "  -> " + detail));
        }

        private static void CheckNear(string name, int actual, int expected, int tolerance)
        {
            Check(name + " " + expected + " ±" + tolerance, Math.Abs(actual - expected) <= tolerance, "okunan " + actual);
        }

        private static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return true; }
            catch (Exception) { return false; }
            return false;
        }

        private static string Q(string path)
        {
            return "\"" + path + "\"";
        }

        /// <summary>Test videosu üretmek için ffmpeg çalıştırır; hata verirse istisna fırlatır.</summary>
        private static void Ffmpeg(string args)
        {
            ProcessOutputText o = RunFfmpeg("-nostdin -v error " + args);
            if (o.ExitCode != 0) throw new InvalidOperationException("ffmpeg başarısız (" + o.ExitCode + "): " + o.Text.Trim() + "\n  argümanlar: " + args);
        }

        private static string FfmpegText(string args)
        {
            return RunFfmpeg("-nostdin " + args).Text;
        }

        private static ProcessOutputText RunFfmpeg(string args)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfmpegPath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                StandardErrorEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false)
            };
            var err = new StringBuilder();
            using (var p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.Start();
                p.BeginErrorReadLine();
                p.StandardOutput.ReadToEnd();
                p.WaitForExit();
                lock (err) return new ProcessOutputText { ExitCode = p.ExitCode, Text = err.ToString() };
            }
        }

        private sealed class ProcessOutputText
        {
            public int ExitCode;
            public string Text;
        }

        private static string RawFrameRate(string path)
        {
            var psi = new ProcessStartInfo(FfmpegLocator.FfprobePath,
                "-v error -select_streams v:0 -show_entries stream=r_frame_rate -of csv=p=0 " + Q(path))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                return text;
            }
        }

        /// <summary>Alfa hariç tüm renk kanallarını ters çevirir (255 - değer). B,G,R,A sırası: her 4. bayt alfa.</summary>
        private static void Invert(byte[] bgra)
        {
            for (int i = 0; i < bgra.Length; i += 4)
            {
                bgra[i] = (byte)(255 - bgra[i]);
                bgra[i + 1] = (byte)(255 - bgra[i + 1]);
                bgra[i + 2] = (byte)(255 - bgra[i + 2]);
            }
        }

        /// <summary>Videonun ilk karesinin orta pikselini (R, G, B) döndürür.</summary>
        private static int[] ReadCenterPixel(string path, int w, int h, byte[] buffer)
        {
            using (var reader = new FrameReader(path, w, h, new FrameRate(30, 1)))
            {
                if (!reader.ReadFrame(buffer)) throw new InvalidOperationException("Kare okunamadı: " + reader.LastError.Trim());
            }
            int o = ((h / 2) * w + (w / 2)) * 4;
            return new[] { (int)buffer[o + 2], buffer[o + 1], buffer[o] };
        }

        private static double MeanBrightness(byte[] bgra)
        {
            long sum = 0;
            long n = 0;
            for (int i = 0; i < bgra.Length; i += 4 * 37)
            {
                sum += bgra[i] + bgra[i + 1] + bgra[i + 2];
                n += 3;
            }
            return (double)sum / n;
        }
    }
}
