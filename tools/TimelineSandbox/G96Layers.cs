using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using MyProject.Engine;
using MyProject.UI.Editor;
using Newtonsoft.Json.Linq;

namespace TimelineSandbox
{
    // G96: katman hesapları (saf işlevler) ve efekt izinin satır düzeni.
    internal static partial class Program
    {
        private static void RunG96Tests()
        {
            TestSubRows();
            TestOldProjectRows();
            TestDropRules();
            TestFreeStart();
            TestReach();
            TestDragSpeed();
        }

        private static string Rows(params long[][] spans) { return string.Join(",", TimelineLayers.SubRows(spans)); }
        private static long[] Span(long from, long to) { return new[] { from, to }; }

        /// <summary>Belgenin diske yazılan hâli (karşılaştırma için).</summary>
        private static string SavedText(ProjectDocument doc)
        {
            string file = System.IO.Path.Combine(_dir, "eski.vfx.json");
            ProjectFile.Save(file, doc);
            return System.IO.File.ReadAllText(file);
        }

        private static void TestSubRows()
        {
            Section("G96-A) Alt satır hesabı (0 = en alt)");
            Check("boş iz: 1 satır", TimelineLayers.CountOf(TimelineLayers.SubRows(new List<long[]>())) == 1);
            Check("binmeyen iki efekt aynı satırda", Rows(Span(0, 100), Span(200, 300)) == "0,0");
            Check("uç uca değen binmiş sayılmaz", Rows(Span(0, 100), Span(100, 200)) == "0,0");
            Check("binen iki efektte sonra gelen üstte", Rows(Span(0, 100), Span(50, 200)) == "0,1");
            Check("sıra zamandan bağımsız: listede sonra gelen erken başlasa da üstte", Rows(Span(50, 200), Span(0, 100)) == "0,1");
            Check("yalnız bindiklerinin üstünde: A-B biner, C boşta → C alta iner", Rows(Span(0, 100), Span(50, 150), Span(200, 300)) == "0,1,0");
            Check("zincir: C yalnız B'ye biner ama B'nin üstünde kalır", Rows(Span(0, 100), Span(50, 150), Span(120, 200)) == "0,1,2");
            Check("altı efekt aynı anda → 6 satır", TimelineLayers.CountOf(TimelineLayers.SubRows(Enumerable.Range(0, 6).Select(i => Span(0, 100)).ToList())) == 6);
            Check("on iki binmeyen efekt → 1 satır", TimelineLayers.CountOf(TimelineLayers.SubRows(Enumerable.Range(0, 12).Select(i => Span(i * 100, i * 100 + 100)).ToList())) == 1);
            Check("süresi 0 olan efekt başkasının üstüne çizilmez", Rows(Span(0, 100), Span(50, 50)) == "0,1");
        }

        private static void TestOldProjectRows()
        {
            Section("G96-A) Eski proje: bir izde 6 binen efekt; aç-kaydet belgeyi değiştirmez");
            using (var w = new World())
            {
                for (int i = 0; i < 6; i++) Must(w.Session.Execute("addEffect", Fx("shake", 1000 + i * 100, 100, 700, 200)));
                string before = SavedText(w.Session.Document);
                w.Timeline.RefreshFromDocument();
                Check("6 alt satır (bulunan " + w.Timeline.LaneCount + ")", w.Timeline.LaneCount == 6);
                Rectangle[] r = Enumerable.Range(1, 6).Select(i => w.Timeline.GetItemBounds("fx_" + i)).ToArray();
                Check("zincirde sonra gelen hep bir üst satırda", Enumerable.Range(0, 5).All(i => r[i + 1].Bottom <= r[i].Top));
                string file = System.IO.Path.Combine(_dir, "eski.vfx.json");
                Check("aç-kaydet: belge aynı", SavedText(ProjectFile.Load(file).Document) == before && SavedText(w.Session.Document) == before);

                // her çubuk kendi yerinden tıklanıp seçilebiliyor
                bool all = true;
                for (int i = 0; i < 6; i++)
                {
                    w.Timeline.Down(r[i].X + 12, r[i].Y + r[i].Height / 2);
                    w.Timeline.Up(r[i].X + 12, r[i].Y + r[i].Height / 2);
                    all &= w.Timeline.SelectedItemId == "fx_" + (i + 1);
                }
                Check("altı efektin altısı da tıklanıp seçildi", all);
            }
            using (var w = new World())
            {
                for (int i = 0; i < 12; i++) Must(w.Session.Execute("addEffect", Fx("flash", i * 900, 50, 0, 450)));
                Check("12 binmeyen efekt tek satır (bulunan " + w.Timeline.LaneCount + ")", w.Timeline.LaneCount == 1);
            }
        }
    }
}
