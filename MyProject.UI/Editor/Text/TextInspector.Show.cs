using System;
using MyProject.Engine;
using MyProject.Engine.Gizmo;
using MyProject.UI.Controls;
using Newtonsoft.Json.Linq;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// G81: yazı denetçisinin "Göster" (▷) düğmeleri. Hedef, kaydırıcının göndereceği komutun AYNISIDIR (PropertyEdit / setTextStyle);
    /// yalnız değer süpürmeden gelir ve komut belgenin kopyasında çalışır (<see cref="SweepTarget.Commands"/>).
    /// </summary>
    public partial class TextInspector
    {
        private readonly SliderSweeps _sweeps = new SliderSweeps();
        private IEffectSource _sweepEffects;

        /// <summary>"Göster" süpürmesi (EditorForm verir; denetçiler tek örneği paylaşır). Efekt kaynağı geçici oturum içindir.</summary>
        public void AttachSweep(ParamSweep sweep, IEffectSource effects)
        {
            _sweepEffects = effects;
            _sweeps.Attach(sweep);
        }

        /// <summary>Kaydırıcının "Göster" düğmesi (yoksa null). Test için.</summary>
        public IconButton SweepButton(ScrubSlider slider) { return _sweeps.ButtonFor(slider); }

        private IconButton ShowKey(ScrubSlider s, string path, double scale, double min, double max)
        {
            return _sweeps.Add(s, () => TextTarget(path, min, max,
                (doc, id, v, head) => PropertyEdit.Build(doc, null, id, path, v / scale, head, false), null));
        }

        /// <summary>Stil kaydırıcısı: patch(v) = kaydırıcı v'ye çekilince gönderilecek setTextStyle yaması.</summary>
        private IconButton ShowStyle(ScrubSlider s, double min, double max, Func<double, JObject> patch,
            Func<bool> canShow = null, Func<ProjectDocument, string, long, long?> moveTo = null)
        {
            return _sweeps.Add(s, () => TextTarget("style:" + s.Label, min, max,
                (doc, id, v, head) => new JArray
                {
                    new JObject { ["command"] = "setTextStyle", ["args"] = new JObject { ["id"] = id, ["style"] = patch(Math.Round(v, s.Decimals)) } }
                }, moveTo), canShow);
        }

        private SweepTarget TextTarget(string name, double min, double max,
            Func<ProjectDocument, string, double, long, JArray> build, Func<ProjectDocument, string, long, long?> moveTo)
        {
            string id = _itemId;
            if (id == null || _sweepEffects == null) return null;
            Func<ProjectDocument, string, long, long?> move = moveTo ?? SweepTarget.MoveIntoItem;
            return SweepTarget.Commands(_sweepEffects, id, name, min, max,
                (doc, v, head) => build(doc, id, v, head), (doc, now) => move(doc, id, now));
        }

        private bool HasWords { get { TextItem t = Current; return t != null && t.Words != null && t.Words.Count > 0; } }

        // Giriş / çıkış animasyonunun süresi yalnız animasyonun oynadığı pencerede görünür: şimdiki sürenin ortasına git
        private long? MoveIntoEntry(ProjectDocument doc, string id, long now)
        {
            TextItem t = doc.FindText(id);
            return t == null ? (long?)null : SweepTarget.OutsideRange(now, t.StartMs, t.StartMs + Math.Min(t.DurationMs, (long)_inMs.Value));
        }

        private long? MoveIntoExit(ProjectDocument doc, string id, long now)
        {
            TextItem t = doc.FindText(id);
            return t == null ? (long?)null : SweepTarget.OutsideRange(now, t.StartMs + Math.Max(0, t.DurationMs - (long)_outMs.Value), t.StartMs + t.DurationMs);
        }

        private static JObject Anim(string which, int kindIndex, double ms)
        {
            return new JObject { [which] = new JObject { ["kind"] = AnimKinds[Math.Max(1, kindIndex)], ["ms"] = (long)Math.Round(ms) } };
        }
    }
}
