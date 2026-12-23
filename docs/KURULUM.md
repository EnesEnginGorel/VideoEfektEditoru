# Kurulum paketi ve veritabanı kurulumu (G108)

Kullanıcıya verilen adımlar: `tools\paket\OKU.txt` (paketin içine girer). Bu belge geliştirici içindir.

## Paketi üretmek
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\paket\paketle.ps1
```
- Release derler; `dist\VideoEfektEditoru\` klasörünü ve `dist\VideoEfektEditoru.zip` dosyasını üretir (`-NoZip`: yalnız klasör). `dist\` git'e girmez.
- İndirme yapmaz: `ffmpeg.exe` ve `ffprobe.exe` bu bilgisayarın PATH'indekinden, lisansları aynı derlemenin klasöründen kopyalanır.
- Sonunda paketin içini listeler. Yasaklı ad (parola listesi, `SentEmails`, `_PLANLAMA`, `testdata`, `.pdb`, `.vfxproj`), beklenmeyen dosya türü,
  eksik dosya ya da `C:\Users\<siz>` yolu bulursa hata verip durur.

## ffmpeg nereden bulunur
`FfmpegLocator` sırası: `<exe klasörü>\ffmpeg\` → exe klasörü → PATH.

## Açılışta veritabanı
`Program.Main` → `StartupDatabase.Ensure()`; her şey hazırsa pencere görünmez.

1. **Sunucu.** Önce `MyProject.UI.exe.config` içindeki `DbConn` sunucusu denenir. Açılıyorsa hep o kullanılır. Açılmıyorsa sırayla `localhost`,
   `.\SQLEXPRESS`, `(localdb)\MSSQLLocalDB` denenir; veritabanı hazır olan, yoksa kurulabilecek ilk sunucu seçilir.
2. **Hatırlama.** Çalışan sunucu `%LOCALAPPDATA%\VideoEfektEditoru\settings.json` → `dbServer` içinde durur ve sonraki açılışta ilk denenir.
   Config'deki sunucu değişirse kayıt yok sayılır. Hatırlanan sunucu kapalıysa sessizce başkasına geçilmez (boş veritabanı "her şey silinmiş" gibi
   görünürdü); pencere durumu söyler, "Başka sunucu ara" kullanıcının seçimidir.
3. **Kurulum.** Veritabanı, tablo ya da sütun eksikse pencere "Kur" sunar. Script'ler `MyProject.DAL.dll` içine gömülüdür (kaynak: `Database\*.sql`),
   `GO` satırlarından bölünür ve tek transaction'da çalışır; hata olursa hiçbiri kalmaz. `USE` ve `CREATE DATABASE` satırları kullanılmaz:
   hedef veritabanını yalnız bağlantı dizesi belirler.
4. Ardından bilinen ilk açılış: yerleşik efektler eşitlenir, `SetupService` ilk hesapları açar.

### LocalDB'ye geçmek (kod değişmez)
`MyProject.UI.exe.config` içinde `Server=(localdb)\MSSQLLocalDB` yazın. İlk açılışta veritabanını uygulama kurar. Eski sunucudaki kayıtlar taşınmaz.

### Yeni tablo ya da sütun eklerken
1. Script'i `Database\` klasörüne idempotent yaz (veritabanı adı yalnız `USE` satırında geçsin).
2. Adını `DatabaseSetupRepository.ScriptNames` sonuna, tabloyu ya da `Tablo.Sütun` adını `Required` listesine ekle. Eklenmezse eski kurulumlarda eksik fark edilmez.

## Denemek
```powershell
dotnet run --project tools\SecuritySandbox -- --deneme-db
```
Bütün güvenlik ve kurulum testleri geçici bir `G108_Deneme_…` veritabanında koşar; asıl veritabanına bağlanmaz ve geçici olanı siler.
