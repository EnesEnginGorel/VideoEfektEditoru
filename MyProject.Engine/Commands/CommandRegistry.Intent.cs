using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G46 niyet komutları (kayıt). Uygulama: IntentCommands.cs. CommandRegistry'nin statik kurucusu AddIntentCommands()'ı çağırır.
    // Niyet komutu = temel komutlardan oluşan TEK atomik Batch gibidir (tek geri al). LLM önce bunları seçsin: tek tek addEffect göndermekten çok daha kısa ve güvenli.
    public static partial class CommandRegistry
    {
        private static void AddIntentCommands()
        {
            Add("placeOnBeats",
                "NİYET KOMUTU (önce bunu seçin): müziğin vuruşlarına efekt/paket koyar: \"her 2 vuruşa flaş\" = {\"effect\":\"flash\",\"every\":2}. " +
                "Vuruşlar analiz önbelleğinden okunur (yoksa hata: önce analiz). Efekt vuruştan offsetMs (varsayılan -40) kadar önce başlar, böylece darbenin tepesi vuruşa denk gelir. " +
                "every 1|2|4 (4 = yalnız ölçü başları), accentsOnly, minStrength ile seçilir; fromMs/toMs aralık; intensityByStrength güçlü vuruşa daha şiddetli. " +
                "Tek komutta en çok 400 öğe (aşarsa hata + öneri). Aynı efektin zaten olduğu vuruş atlanır (uyarı). Atomik, TEK geri al adımı; yeni efekt kimlikleri createdIds'te.",
                S.Obj(IntentCommands.PlaceProps(), null, null),
                IntentCommands.PlaceOnBeats, null);

            Add("alignToBeats",
                "NİYET KOMUTU: klip/yazı/efekt öğelerinin başını (edge start) ya da sonunu (edge end) en yakın vuruşa KAYDIRIR (uzunluk değişmez). " +
                "ids ile öğeler ya da track ile bir izin hepsi. En yakın vuruş maxShiftMs'den (varsayılan 150) uzaksa öğe yerinde kalır ve uyarı yazılır. Üst üste binecek taşımalar uyarıyla atlanır. Tek geri al adımı.",
                S.Obj(IntentCommands.AlignProps(), null, null),
                IntentCommands.AlignToBeats, null);

            Add("cutSilences",
                "NİYET KOMUTU: sessiz yerleri keser (konuşma videolarında nefes/boşluk temizleme). Sessizlik analizi önbellekten gelir (thresholdDb -35, minMs 400 varsayılanları; başka değer ffmpeg'le yeniden taranır). " +
                "Her sessizliğin iki ucunda paddingMs (120) kalır; ortası splitAt + removeItem ile atılır; ripple (varsayılan true) ise aynı izde sonraki klipler sola kayıp boşluk kapanır. " +
                "dryRun:true hiçbir şey değiştirmez, kesilecek aralıkları uyarı olarak listeler. Tek geri al adımı.",
                S.Obj(IntentCommands.CutProps(), null, null),
                IntentCommands.CutSilences, null);

            Add("setPlatform",
                "NİYET KOMUTU: projeyi bir yayın platformuna hazırlar: tuval boyutu (reels/tiktok/shorts 1080x1920, youtube 1920x1080, square 1080x1080, portrait45 1080x1350) + projeye 'platform' alanı (güvenli alan için). " +
                "fit: fill = klipleri tuvali dolduracak şekilde oturt (taşan kısım kesilir), fit = sığdır, none (varsayılan) = klip dönüşümlerine dokunma. " +
                "Güvenli alan (metni/yüzü bunun İÇİNDE tutun; kaynak ve gerekçe docs/PROJE_BICIMI.md §7): reels/tiktok/shorts alt %20 + sağ %12 + üst %8 arayüzle örtülür; youtube her kenardan %5; square/portrait45 tüm tuval. Tek geri al adımı.",
                S.Obj(IntentCommands.PlatformProps(), new[] { "preset" }, null),
                IntentCommands.SetPlatform, null);
        }
    }
}
