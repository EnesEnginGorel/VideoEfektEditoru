using System;
using System.Collections.Generic;
using MyProject.BLL;
using MyProject.Effects;
using MyProject.Engine;

namespace MyProject.UI.Editor
{
    /// <summary>
    /// Editörün efekt kaynağı: uygulamayla gelen efektler + oturumdaki kullanıcının kendi efektleri ("user/&lt;kod&gt;").
    /// Kullanıcı efektleri BLL'den gelir; ayrıştırılamayan atlanır (editör bozuk bir efekt yüzünden açılmaz olmasın).
    /// </summary>
    public static class EditorEffectSource
    {
        public static IEffectSource Create()
        {
            var user = new List<EffectDescriptor>();
            try
            {
                foreach (var row in new EffectLibraryService().GetEffects())
                {
                    if (row.UserId == null) continue; // yerleşikler zaten BuiltInEffectSource'tan
                    DescriptorResult parsed = EffectDescriptor.Parse(row.SkslCode);
                    if (parsed.Success) user.Add(parsed.Descriptor);
                }
            }
            catch (Exception)
            {
                // Oturum/veritabanı yoksa yalnız yerleşik efektlerle devam
            }
            return new CompositeEffectSource(new BuiltInEffectSource(), new UserEffectSource(user));
        }
    }
}
