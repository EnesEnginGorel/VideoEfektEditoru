namespace MyProject.UI.Theme
{
    /// <summary>
    /// "Rengimi kendim bilirim" işareti. UiTheme.Apply bu arabirimi taşıyan kontrolü BOYAMAZ ve çocuklarına İNMEZ;
    /// yalnız ApplyTheme()'i çağırır (tema değişti: önbelleğini/çocuklarını güncelle, yeniden çiz).
    /// Kit kontrolleri ve kendi çizen kontroller bunu uygular.
    /// </summary>
    public interface IThemeAware
    {
        /// <summary>Tema uygulanırken ya da değişince çağrılır.</summary>
        void ApplyTheme();
    }

    /// <summary>
    /// Hem kendini boyayan hem de içine başka kontrol konulan kit kontrolü (ör. CardPanel).
    /// Apply önce ApplyTheme()'i çağırır, sonra çocuklarını da gezip boyar.
    /// </summary>
    public interface IThemeContainer : IThemeAware
    {
    }

    /// <summary>
    /// Zemini Surface olan kapsayıcı (G98 kabuk kartları). Açık temada Surface ile SurfaceRaised aynı beyazdır; bu işaret olmazsa
    /// çocukların rolü "kalkık" sayılır ve koyu temaya dönünce içleri kartın kendisinden açık renkte kalır.
    /// </summary>
    public interface IThemeSurface : IThemeContainer
    {
    }
}
