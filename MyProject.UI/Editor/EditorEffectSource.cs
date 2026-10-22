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
        // Create ile kurulan kullanıcı kaynakları (zayıf başvuru: kapanan editör bellekte tutulmaz). Kullanıcı efekti
        // kaydedilince/silinince hepsi yeniden okunur: önizleme iş parçacığı Replace sırasında kilitsiz çalışmaya devam eder.
        private static readonly List<WeakReference> Sources = new List<WeakReference>();
        private static readonly object Gate = new object();

        public static IEffectSource Create()
        {
            var userSource = new UserEffectSource(LoadUserEffects());
            lock (Gate)
            {
                Sources.RemoveAll(w => !w.IsAlive);
                Sources.Add(new WeakReference(userSource));
            }
            return new CompositeEffectSource(new BuiltInEffectSource(), userSource);
        }

        /// <summary>Kullanıcı efektlerini BLL'den yeniden okuyup, Create ile kurulmuş TÜM editör kaynaklarına yansıtır.</summary>
        public static void ReloadUserEffects()
        {
            List<EffectDescriptor> fresh = LoadUserEffects();
            lock (Gate)
            {
                foreach (WeakReference w in Sources)
                {
                    var source = w.Target as UserEffectSource;
                    if (source != null) source.Replace(fresh);
                }
            }
        }

        private static List<EffectDescriptor> LoadUserEffects()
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
            return user;
        }
    }
}
