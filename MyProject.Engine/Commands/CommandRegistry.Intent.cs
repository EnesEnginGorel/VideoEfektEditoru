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
                "Tek komutta en çok 400 öğe (aşarsa hata + öneri). Aynı efektin zaten olduğu vuruş atlanır (uyarı). Atomik, TEK geri al adımı; yeni efekt kimlikleri createdIds'te. " +
                "layer:\"free\" (önerilir): hepsi tek grup ve tek katman olur; sonradan {\"replaceGroup\":\"gr_3\",\"every\":4} ile yeniden dizilir. dryRun:true koymadan önce yerleri gösterir (sonuçta beatPlans).",
                S.Obj(IntentCommands.PlaceProps(), null, null),
                IntentCommands.PlaceOnBeats, null);

            Add("alignToBeats",
                "NİYET KOMUTU: klip/yazı/efekt öğelerinin başını (edge start) ya da sonunu (edge end) en yakın vuruşa KAYDIRIR (uzunluk değişmez). " +
                "ids ile öğeler ya da track ile bir izin hepsi. En yakın vuruş maxShiftMs'den (varsayılan 150) uzaksa öğe yerinde kalır ve uyarı yazılır. Üst üste binecek taşımalar uyarıyla atlanır. Tek geri al adımı.",
                S.Obj(IntentCommands.AlignProps(), null, null),
                IntentCommands.AlignToBeats, null);

            Add("snapCutsToBeats",
                "NİYET KOMUTU (müzikli kurgu): video izindeki KESMELERİ (bitişik iki klibin sınırı) en yakın vuruşa oturtur: iki klibin arasındaki dikiş vuruş çizgisine yapışır. " +
                "Soldaki klip dikişe kadar uzar/kısalır, sağdaki klip aynı kadar kısalır/uzar (hız varsa kaynak payı = süre × hız): izde boşluk ya da bindirme olmaz, toplam süre aynı kalır. " +
                "track = tek iz, ids = yalnız bu GİREN klipleri başlatan kesmeler, ikisi de yoksa kilitsiz tüm video izleri. maxShiftMs (varsayılan 120) kadar yakın vuruş yoksa kesme yerinde kalır + uyarı; " +
                "kaynakta tutamak (kullanılmamış malzeme) yoksa ya da hız anahtarlıysa o kesme taşınmaz + uyarı. Kesmedeki geçiş kesmeyle birlikte kayar. Vuruşlar analiz önbelleğinden okunur (yoksa hata: önce analiz). Tek geri al adımı.",
                S.Obj(IntentCommands.SnapCutProps(), null, null),
                IntentCommands.SnapCutsToBeats, null);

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

            Add("hitFrame",
                "NİYET KOMUTU (AMV \"darbe karesi\"): \"3,2 sn'de darbe karesi\" = {\"atMs\":3200}. O anda video freezeMs (400) boyunca DONAR (freezeFrame: sağdaki klipler o kadar sağa kayar), " +
                "donan parçaya çizgi roman görünümü (look: posterize ya da halftone) + zoompunch + radialburst + flash konur ve üstüne \"POW!\" yazısı (style \"comic\" = Çizgi roman) gelir. " +
                "clip verilmezse atMs'teki en üstteki video klibi. freeze:false = dondurmadan, efektler klibin o anına konur (zaman çizgisi kaymaz). text \"\" = yazısız. " +
                "Tek geri al adımı; createdIds: [donmuş parça, sağ parça, …efektler, yazı].",
                S.Obj(IntentCommands.HitProps(), new[] { "atMs" }, null),
                IntentCommands.HitFrame, null);

            Add("placeTransitionsOnBeats",
                "NİYET KOMUTU: müziğin vuruşlarında video izindeki klipleri BÖLER ve kesimlere geçiş koyar: \"her 4 vuruşta kaydırma geçişi\" = {\"transition\":\"push\",\"every\":4}. " +
                "every 1|2|4|8 (4 = ölçü başları, varsayılan). Vuruşlar analiz önbelleğinden okunur (yoksa hata: önce analiz). Vuruşa 100 ms'den yakın hazır bir kesme varsa bölmeden ona geçiş konur; " +
                "geçişi olan kesmeye dokunulmaz. Süre verilmezse geçişin varsayılanı, kısa parçalarda parçanın %80'ine kısaltılır. En çok 200 kesim. " +
                "Not: aynı klibin iki parçası arasında 'fade' gözle görünmez; push, whip, zoomin ya da dipwhite seçin. Tek geri al adımı; createdIds: yeni klip ve geçişler.",
                S.Obj(IntentCommands.BeatCutProps(), new[] { "transition" }, null),
                IntentCommands.PlaceTransitionsOnBeats, null);
        }
    }
}
