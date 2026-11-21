using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using MyProject.BLL;
using MyProject.DAL;
using MyProject.Entities;
using MyProject.Helpers;
using MyProject.UI;
using MyProject.UI.Effects;
using MyProject.UI.Library;

namespace LibrarySandbox
{
    /// <summary>
    /// G47: Kütüphanem penceresinin açılış ve sekme geçiş hızı (100 kullanıcı efekti + 50 ayar + 20 kombo, gerçek veritabanı) ve verinin
    /// değişmediği (tablo adı Packs aynı; yalnız ekran metni "Kombo"). Hız kapısı yalnız VFX_PERF_STRICT=1 iken (paralel yükte ölçülen
    /// değerler bilgi olarak yazılır). Pencere kendi STA iş parçacığında, gerçek bir mesaj döngüsünde çalışır.
    /// </summary>
    internal static class G47Tests
    {
        private const int EffectCount = 100, PresetCount = 50, ComboCount = 20;
        private const int OpenBudgetMs = 500, SwitchBudgetMs = 100;

        public static void Run(int userId, string email, CheckFn check)
        {
            bool strict = Environment.GetEnvironmentVariable("VFX_PERF_STRICT") == "1";
            CurrentSession.Start(userId, email, "Library", "Sandbox", "User");
            try
            {
                // Önceki testlerin bıraktığı kayıtlar sayıma girer: beklenen = başlangıç + eklenen
                int[] baseline = { CountOf("EffectDefinitions", userId), CountOf("EffectPresets", userId), CountOf("Packs", userId) };
                Seed(userId, check);
                Exception error = null;
                var thread = new Thread(() =>
                {
                    using (var host = new Form { Opacity = 0, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) })
                    {
                        host.Shown += (s, e) => host.BeginInvoke(new Action(() =>
                        {
                            try { Measure(strict, check, baseline); }
                            catch (Exception ex) { error = ex; }
                            host.Close();
                        }));
                        Application.Run(host);
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                thread.Join();
                if (error != null) check("G47 Kütüphanem ölçümü beklenmeyen hata verdi", false, error.ToString());
            }
            finally
            {
                CurrentSession.Clear();
            }
        }

        private static int CountOf(string table, int userId)
        {
            // Tablo adı sabit listeden (kullanıcı girdisi değil); kullanıcı kimliği parametre
            return Convert.ToInt32(DbConnectionFactory.ExecuteScalar("SELECT COUNT(*) FROM " + table + " WHERE UserId = @U;",
                new[] { new System.Data.SqlClient.SqlParameter("@U", userId) }));
        }

        private static void Seed(int userId, CheckFn check)
        {
            var effectSvc = new EffectLibraryService();
            var codes = new List<string>();
            int okEffects = 0;
            for (int i = 0; i < EffectCount; i++)
            {
                var r = effectSvc.SaveUserEffect(null, EffectTemplates.NewEffectText(codes));
                if (!r.Success) { check("G47 hazırlık: efekt " + (i + 1) + " kaydedilemedi", false, r.Message); break; }
                codes.Add(r.Data.Code);
                okEffects++;
            }
            int shakeId = effectSvc.GetEffects().First(e => e.UserId == null && e.Code == "shake").EffectDefinitionId;
            var presetSvc = new EffectPresetService();
            var presetIds = new List<int>();
            for (int i = 0; i < PresetCount; i++)
            {
                var r = presetSvc.SavePreset(new EffectPreset { Name = "G47 Ayar " + (i + 1), EffectDefinitionId = shakeId, ParamValuesJson = "{\"schemaVersion\":1}" });
                if (r.Success) presetIds.Add(r.Data.EffectPresetId);
            }
            var packSvc = new PackService();
            int okPacks = 0;
            for (int i = 0; i < ComboCount; i++)
            {
                var r = packSvc.SavePack(new Pack { Name = "G47 Kombo " + (i + 1) }, new List<PackItem>
                {
                    new PackItem { EffectPresetId = presetIds[i % presetIds.Count], OffsetMs = 0 },
                    new PackItem { EffectPresetId = presetIds[(i + 1) % presetIds.Count], OffsetMs = 200 }
                });
                if (r.Success) okPacks++;
            }
            check("G47 hazırlık: " + okEffects + " efekt, " + presetIds.Count + " ayar, " + okPacks + " kombo kaydedildi",
                okEffects == EffectCount && presetIds.Count == PresetCount && okPacks == ComboCount);
            int rows = CountOf("Packs", userId);
            check("G47 veri değişmedi: kombolar hâlâ 'Packs' tablosunda (" + rows + " satır) — yalnız ekran metni Kombo", rows >= ComboCount);
            MyProject.UI.Editor.EditorEffectSource.ReloadUserEffects();
        }

        private static bool Pump(Func<bool> cond, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Application.DoEvents();
                if (cond()) return true;
                Thread.Sleep(2);
            }
            Application.DoEvents();
            return cond();
        }

        private static void Measure(bool strict, CheckFn check, int[] baseline)
        {
            string how = strict ? "kapı (VFX_PERF_STRICT=1)" : "bilgi; paralel yükte, kapı yalnız VFX_PERF_STRICT=1";

            // ---- Açılış: kurucu + Show + ilk sekmenin listesi dolu
            var sw = Stopwatch.StartNew();
            var kut = new KutuphanemForm { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000) };
            kut.Show();
            int expectEffects = baseline[0] + EffectCount, expectPresets = baseline[1] + PresetCount, expectCombos = baseline[2] + ComboCount;
            Pump(() => kut.EffectsView.RowCount >= expectEffects, 10000);
            long openMs = sw.ElapsedMilliseconds;
            check("G47 Kütüphanem açılışı " + openMs + " ms (hedef ≤ " + OpenBudgetMs + " ms; " + how + "): Efektler sekmesinde " + kut.EffectsView.RowCount + " efekt",
                kut.EffectsView.RowCount == expectEffects && (!strict || openMs <= OpenBudgetMs));

            // Öteki sekmeler pencere göründükten sonra boşta hazırlanır
            Pump(() => false, 400);

            long maxSwitch = 0;
            var rows = new Dictionary<string, int>();
            foreach (string key in new[] { "ayarlar", "kombolar", "gecisler", "efektler" })
            {
                sw.Restart();
                kut.SelectTab(key);
                Application.DoEvents();
                long ms = sw.ElapsedMilliseconds;
                if (ms > maxSwitch) maxSwitch = ms;
                Pump(() => false, 150);   // arka plandaki küçük resimler gelsin; sıradaki ölçüm temiz olsun
                if (key == "ayarlar") rows[key] = kut.PresetsView.RowCount;
                if (key == "kombolar") rows[key] = kut.CombosView.RowCount;
            }
            check("G47 sekme geçişi en çok " + maxSwitch + " ms (hedef ≤ " + SwitchBudgetMs + " ms; " + how + ")", !strict || maxSwitch <= SwitchBudgetMs);
            check("G47 sekmeler tam dolu: Ayarlar " + rows["ayarlar"] + " (beklenen " + expectPresets + "), Kombolar " + rows["kombolar"] + " (beklenen " + expectCombos + ")",
                rows["ayarlar"] == expectPresets && rows["kombolar"] == expectCombos);

            // bilerek-boz: bilinen KÖTÜ arama listeyi boşaltır, bilinen İYİ tam ad tek kayıt bulur
            kut.SelectTab("kombolar");
            kut.SetSearch("yok-boyle-bir-kombo-g47");
            check("bilerek-boz: G47 eşleşmeyen arama Kombolar'ı boşaltır (0 satır)", kut.CombosView.RowCount == 0);
            kut.SetSearch("G47 Kombo 7");
            check("G47 arama 'G47 Kombo 7' → 1 kombo", kut.CombosView.RowCount == 1);
            kut.SetSearch("");

            kut.Close();
            kut.Dispose();
        }
    }
}
