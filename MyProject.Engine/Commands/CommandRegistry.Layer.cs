using Newtonsoft.Json.Linq;

namespace MyProject.Engine
{
    // G57-B katman komutları (kayıt). Uygulama: LayerCommands.cs. CommandRegistry'nin statik kurucusu AddLayerCommands()'ı çağırır.
    public static partial class CommandRegistry
    {
        private static void AddLayerCommands()
        {
            Add("fitClip",
                "Klibi tuvale SIĞDIRIR (mode fit: scale 1, hiçbir yer kesilmez) ya da tuvali DOLDURUR (mode fill: tuvali tamamen kaplayacak ölçek, taşan kısım kesilir). " +
                "Klibi ortalar (x, y = 0,5) ve dönmeyi sıfırlar. Kırpma değişmez. x/y/scale/rotation keyframe'liyse hata verir (önce clearKeyframes). Tek geri al adımı.",
                S.Obj(LayerCommands.FitProps(), new[] { "id", "mode" }, null),
                LayerCommands.FitClip, null);

            Add("applyAnimation",
                "Klibe ya da yazıya hazır giriş/çıkış animasyonu ekler. SİHİR YOK: sıradan keyframe üretir (sonradan setKeyframe ile düzenlenir). " +
                "preset: fade, slideLeft/slideRight/slideUp/slideDown, zoomIn, zoomOut, spin, bounce, kenBurns. kind: in (klibin başından durationMs) | out (klibin sonuna doğru durationMs); " +
                "kenBurns tüm klip boyunca mevcut ölçekten ×amount'a (varsayılan 1,15; 1,0–2,0) + hafif kayma üretir (kind verilmez; direction in|out). zoomIn/zoomOut MEVCUT ölçeğin 0,5 katı ↔ mevcut ölçek arasında gider. O aralıkta aynı alanda keyframe varsa anlaşılır hata verir. Tek geri al adımı.",
                S.Obj(LayerCommands.AnimationProps(), new[] { "id", "preset" }, null),
                LayerCommands.ApplyAnimation, null);
        }
    }
}
