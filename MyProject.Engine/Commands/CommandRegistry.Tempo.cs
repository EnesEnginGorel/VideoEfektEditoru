namespace MyProject.Engine
{
    // G99 elle tempo komutu (kayıt). Uygulama: TempoCommands.cs. CommandRegistry'nin statik kurucusu AddTempoCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddTempoCommands()
        {
            Add("setTempo",
                "Müziğin temposunu ELLE verir (otomatik bulunan yanlışsa: vuruşlar sese oturmuyor, tempo 2/3, yarım ya da çift çıkmış). Bundan sonra vuruş okuyan her şey " +
                "(placeOnBeats, snapCutsToBeats, alignToBeats, placeSfxOnCuts, placeTransitionsOnBeats, \"beat:8\", modülatörler, beats raporu) eşit aralıklı bu ızgarayı kullanır. " +
                "firstBeatMs verilmezse başlangıcı motor bulur; sonuçta \"tempos\" (bpm, firstBeatMs, alternativeFirstBeatMs) döner. Projede saklanır, yeniden analiz silmez. " +
                "clear:true otomatik tempoya döner. Konmuş efektler yerinden oynamaz: eski tempoya göre duran vuruş grupları staleGroups'ta yazar, placeOnBeats replaceGroup ile yeniden dizilir. " +
                "Medya analiz edilmiş olmalı. Tek geri al adımı.",
                S.Obj(TempoCommands.Props(), new[] { "media" }, null),
                TempoCommands.SetTempo, null);
        }
    }
}
