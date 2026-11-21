namespace MyProject.Engine
{
    // G60 modülatör komutları (kayıt). Uygulama: ModulatorCommands.cs. CommandRegistry'nin statik kurucusu AddModulatorCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddModulatorCommands()
        {
            Add("setModulator",
                "Bir sayıyı MÜZİĞE (ya da salınıma/gürültüye) bağlar: değer = taban + amount · sinyal(t), sonuç hedefin aralığına kıstırılır. " +
                "source: beat (her vuruşta tepe yapıp decayMs içinde sönen zarf, 0–1) · level (ses düzeyi zarfı, band full|bass|mid|high, 0–1) · lfo (sine|triangle|square|saw, hz 0,05–20, −1..1) · noise (tohumlu yumuşak gürültü, hz 0,1–30, −1..1). " +
                "Hedef başına bir modülatör: aynı hedefe yenisi eskisini DEĞİŞTİRİR. Örn. her vuruşta sarsıntı: {\"id\":\"fx_1\",\"target\":\"params.amplitude\",\"source\":\"beat\",\"amount\":18,\"beat\":{\"decayMs\":180}}. " +
                "Beat/level sesin analizini ister (vfxcli analyze); analiz yoksa render uyarı verir ve sinyal 0 olur. Tek geri al adımı.",
                S.Obj(ModulatorCommands.SetProps(), new[] { "id", "target", "source", "amount" }, null),
                ModulatorCommands.SetModulator,
                a => a["id"] != null && a["target"] != null ? "setModulator|" + (string)a["id"] + "|" + (string)a["target"] : null);

            Add("removeModulator",
                "Bir sayının modülatör bağlantısını kaldırır; sayı taban değerine (ya da keyframe'lerine) döner.",
                S.Obj(ModulatorCommands.RemoveProps(), new[] { "id", "target" }, null),
                ModulatorCommands.RemoveModulator, null);

            Add("clearModulators",
                "Öğedeki bütün modülatör bağlantılarını kaldırır.",
                S.Obj(ModulatorCommands.ClearProps(), new[] { "id" }, null),
                ModulatorCommands.ClearModulators, null);
        }
    }
}
