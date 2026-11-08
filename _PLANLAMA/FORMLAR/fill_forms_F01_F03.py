# -*- coding: utf-8 -*-
# F01–F03 şablonlarını doldurur (python-docx). Şablon biçimi korunur; yalnız metin yazılır.
import re, sys, os
from copy import deepcopy
import docx
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

SRC = r"C:\Users\Gly\Desktop\projelazım"
DST = r"C:\Users\Gly\Desktop\Teslim"

NO = "2507016070"
AD = "Enes Engin Görel"
AD_UST = "ENES ENGİN GÖREL"
GP = "GP49"
PROJE = "Video Efekt Editörü"
SUBE = "2. Şube"
DONEM = "Güz"
TARIH = "14 Eylül 2026 – 01 Ocak 2027"
REPO = "https://github.com/EnesEnginGorel/VideoEfektEditoru"
FORM_TARIH = "08.11.2026"

DOTS = re.compile(r"^\.{8,}$")

# ---------------- yardımcılar ----------------
def clear_color(run):
    try:
        run.font.color.rgb = None
    except Exception:
        pass
    run.italic = None

def set_par_text(p, text, keep_bold=False):
    runs = p.runs
    if runs:
        r0 = runs[0]
        for r in runs[1:]:
            r._element.getparent().remove(r._element)
    else:
        r0 = p.add_run()
    if not keep_bold:
        r0.bold = None
    clear_color(r0)
    r0.text = ""
    for i, line in enumerate(text.split("\n")):
        if i:
            r0.add_break()
        r0.add_text(line)

def set_cell(cell, text):
    ps = cell.paragraphs
    for p in ps[1:]:
        p._element.getparent().remove(p._element)
    set_par_text(ps[0], text)

def ensure_rows(table, n):
    """Tabloda başlık hariç en az n veri satırı olsun (son satırı kopyalar)."""
    while len(table.rows) - 1 < n:
        table._tbl.append(deepcopy(table.rows[-1]._tr))

def fill_table(table, rows, start=1, cols=None):
    ensure_rows(table, start - 1 + len(rows))
    for i, vals in enumerate(rows):
        r = table.rows[start + i]
        cells = unique_cells(r)
        idx = cols or list(range(len(vals)))
        for c, v in zip(idx, vals):
            if v is None:
                continue
            set_cell(cells[c], v)

def unique_cells(row):
    out, seen = [], set()
    for c in row.cells:
        if id(c._tc) in seen:
            continue
        seen.add(id(c._tc)); out.append(c)
    return out

def answer_after(doc, key, text):
    ps = doc.paragraphs
    for i, p in enumerate(ps):
        if p.text.strip().startswith(key):
            dots = []
            j = i + 1
            while j < len(ps) and DOTS.match(ps[j].text.strip()):
                dots.append(ps[j]); j += 1
            if not dots:
                raise SystemExit("noktalı satır yok: " + key)
            set_par_text(dots[0], text)
            for d in dots[1:]:
                d._element.getparent().remove(d._element)
            return
    raise SystemExit("başlık bulunamadı: " + key)

def tick(paragraph_or_cell, n=1):
    """İlk n adet ☐ işaretini ☒ yapar."""
    pars = paragraph_or_cell.paragraphs if hasattr(paragraph_or_cell, "paragraphs") else [paragraph_or_cell]
    left = n
    for p in pars:
        for r in p.runs:
            while left and "☐" in r.text:
                r.text = r.text.replace("☐", "☒", 1); left -= 1
    return left == 0

def tick_par(doc, contains):
    for p in doc.paragraphs:
        if contains in p.text:
            if not tick(p):
                raise SystemExit("kutu yok: " + contains)
            return p
    raise SystemExit("paragraf yok: " + contains)

def set_term(doc):
    for p in doc.paragraphs:
        if "Güz/Bahar:" in p.text:
            for r in p.runs:
                if re.search(r"\.{5,}", r.text):
                    r.text = re.sub(r"\.{5,}", DONEM, r.text, count=1)
                    return
            raise SystemExit("dönem noktaları ayrı koşularda")
    raise SystemExit("dönem satırı yok")

def add_field(p, instr, rpr):
    fld = OxmlElement("w:fldSimple"); fld.set(qn("w:instr"), instr)
    r = OxmlElement("w:r")
    if rpr is not None: r.append(deepcopy(rpr))
    t = OxmlElement("w:t"); t.text = "1"; r.append(t); fld.append(r)
    p._p.append(fld)

def add_run(p, text, rpr):
    r = OxmlElement("w:r")
    if rpr is not None: r.append(deepcopy(rpr))
    if text == "\t":
        r.append(OxmlElement("w:tab"))
    else:
        t = OxmlElement("w:t"); t.set(qn("xml:space"), "preserve"); t.text = text; r.append(t)
    p._p.append(r)

def header_footer(doc):
    for s in doc.sections:
        hdrs = [s.header] + ([s.first_page_header] if s.different_first_page_header_footer else [])
        ftrs = [s.footer] + ([s.first_page_footer] if s.different_first_page_header_footer else [])
        for h in hdrs:
            h.is_linked_to_previous = False
            p = h.paragraphs[0]
            set_par_text(p, f"{NO} – {AD_UST}")
        for f in ftrs:
            f.is_linked_to_previous = False
            p = f.paragraphs[0]
            old = p.text
            ntabs = max(1, old.count("\t"))
            rpr = None
            first = p._p.find(qn("w:r"))
            if first is not None and first.find(qn("w:rPr")) is not None:
                rpr = first.find(qn("w:rPr"))
            for ch in list(p._p):
                if ch.tag != qn("w:pPr"):
                    p._p.remove(ch)
            add_run(p, f"{GP} : {PROJE}", rpr)
            for _ in range(ntabs): add_run(p, "\t", rpr)
            add_run(p, "Sayfa ", rpr); add_field(p, "PAGE", rpr)
            add_run(p, " / ", rpr); add_field(p, "NUMPAGES", rpr)

# ---------------- F01 ----------------
def f01():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F01.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    c = lambda r: unique_cells(t[0].rows[r])[1]
    set_cell(c(1), GP); set_cell(c(2), PROJE); set_cell(c(3), SUBE)
    set_cell(c(4), f"{NO} – {AD}"); set_cell(c(5), "— (bireysel proje)")
    tick(c(6)); set_cell(c(7), TARIH)

    answer_after(d, "2.1.", "Videolarına efekt eklemek isteyen içerik üreticileri ve öğrenciler hazır editörlerde (CapCut, Premiere vb.) efektleri "
        "kapalı kutu olarak kullanır: efektin nasıl çalıştığı görünmez, ayarları sınırlıdır ve kendi efektini yazmak için ayrı programlama "
        "araçları gerekir. Beğenilen bir efekt ayarını saklayıp başka projede yeniden kullanmak, başkasıyla paylaşmak da zordur.")
    answer_after(d, "2.2.", "Formülle (SkSL shader) üretilen efektler şeffaf ve belirlenimlidir: aynı video + aynı ayar her seferinde aynı sonucu verir, "
        "kullanıcı formülün görüntüde ne yaptığını görerek öğrenir. Preset ve paketlerle efektler saklanır ve paylaşılır; komut katmanı "
        "(vfxcli, MCP) sayesinde editör ileride yapay zekâ araçlarıyla da kullanılabilir. Rol tabanlı giriş ve denetim günlüğü sayesinde "
        "kullanıcı verileri ve hesaplar güvenli yönetilir.")
    answer_after(d, "3.1.", "Matematikle üretilen SkSL shader efektlerini videolara uygulayan, efektleri preset/paket olarak kaydettiren ve rol "
        "tabanlı güvenli giriş sistemine sahip, katmanlı mimaride bir Windows Forms video efekt editörü geliştirmek.")
    answer_after(d, "3.2.", "Admin: kullanıcı ve rol yönetimi, sistem denetim günlüğü. User (içerik üreticisi / öğrenci): video editörü, kendi "
        "projeleri, efektleri, presetleri ve paketleri. Kullanım ortamı: Windows 10/11 masaüstü, yerel SQL Server, ffmpeg.")
    answer_after(d, "4.1.", "• Giriş, kayıt, parola değiştirme ve e-posta token ile parola sıfırlama\n"
        "• Kullanıcı yönetimi (oluşturma, rol atama, pasife alma) ve sistem denetim günlüğü (Admin)\n"
        "• Video editörü: çok izli zaman çizgisi, medya ekleme, böl/sil/kırp/taşı, keyframe, önizlemede tutup sürükleme, katman denetçisi, geri al/yinele\n"
        "• Efekt kütüphanesi: yerleşik efektler + kullanıcının kendi SkSL efekti (derleme doğrulaması)\n"
        "• Presetler ve paketler: kaydet, uygula, sil, içe/dışa aktar (CRUD)\n"
        "• Yazı ve altyazı (kelime kelime, SRT içe aktarma), ses karıştırıcı\n"
        "• Projelerim: proje kaydet/aç/sil; video olarak dışa aktarma (mp4, ffmpeg)\n"
        "• Komut satırı aracı (vfxcli) ve MCP sunucusu (aynı komut katmanı)")
    answer_after(d, "4.2.", "• Yapay zekâ ile otomatik altyazı dökümü (model indirmesi gerektirir; sonraki sürüm)\n"
        "• Çok kullanıcılı eş zamanlı proje düzenleme, ekip rolleri ve proje kilidi (ayrı bir mimari iş)\n"
        "• Bulut depolama ve mobil sürüm (ders kapsamı masaüstü uygulama)\n"
        "• 15 dakika hareketsizlikte oturumun kapanması: video düzenleme ve dışa aktarma uzun sürer, oturum düşmesi yapılan işi keser "
        "(gerekçe F02 SEC-10; ders sorumlusu onayına sunulur)")

    fill_table(t[1], [
        ["1080p karede CPU ile efekt çizimi ≤ 100 ms (ağır, çok örnekli efektler ≤ 250 ms)",
         "EffectsSandbox hız kontrolü (VFX_PERF_STRICT=1, boş makinede)"],
        ["Belirlenimlilik: aynı video + ayar + zaman = bayt bayt aynı kare",
         "RenderSandbox altın kare karşılaştırması (check.ps1)"],
        ["Zorunlu güvenlik maddeleri (SEC-01…09, SEC-11) uygulanır ve otomatik test edilir",
         "SecuritySandbox: 77 kontrol GEÇTİ (veritabanlı, 18 bilerek-boz kontrolü dahil)"],
        ["Uçtan uca iş akışı: video aç → efekt/preset uygula → projeyi kaydet → mp4 dışa aktar",
         "ExportUiSandbox + jüri önünde canlı deneme; tüm testler tek komutla (check.ps1, 14 test programı)"],
    ], cols=[1, 2])

    fill_table(t[2], [
        [None, "Başlangıçta 1 hesap (admin@vfx.local); rastgele geçici parola, ilk girişte değişir",
         "Kullanıcı oluşturma, rol atama, pasife alma, denetim günlüğü; kendi rolünü değiştiremez; son etkin yönetici korunur; editörü de kullanır"],
        [None, "Başlangıçta 1 hesap (user@vfx.local); ayrıca Kayıt ekranından hesap açılabilir",
         "Video editörü; yalnız kendi projeleri, efektleri, presetleri ve paketleri (sahiplik BLL'de denetlenir)"],
        ["Ek rol (varsa)", "Yok", "—"],
    ])

    fill_table(t[3], [
        ["MyProject.UI → BLL → DAL → Entities/Helpers; UI yalnız BLL'yi çağırır. Video işleme ayrı katmanlarda: Engine (proje belgesi, komutlar), Effects (SkSL), Video (ffmpeg)."],
        ["SetupService: veritabanında yönetici yoksa tek işlemde admin@vfx.local ve user@vfx.local oluşur; RandomNumberGenerator ile en az 12 karakter geçici parola, ekranda bir kez gösterilir, hiçbir yere yazılmaz."],
        ["MustChangePassword = 1 ile ilk girişte parola değişimi zorunlu; politika: en az 6 karakter, büyük/küçük harf, rakam, özel karakter; ad, soyad, kullanıcı adı, doğum yılı ve ardışık dizi yasak; son 3 parola tekrar kullanılamaz."],
        ["PBKDF2-HMAC-SHA256, 600.000 iterasyon, 16 bayt rastgele tuz, sabit zamanlı karşılaştırma (Windows CNG); eski kayıtlar girişte sessizce yükseltilir."],
        ["Token SHA-256 hash olarak saklanır, 15 dk geçerli, tek kullanım; talep sınırı 60 sn'de 1, 15 dk'da 3, günde 10; yanıt hesabın varlığını ele vermez. Eksik: e-postada HTTPS bağlantı yerine token metni gönderiliyor (geliştirme planında)."],
        ["Uygulanmadı (öğrenci kararı): video düzenleme ve dışa aktarma saatler sürebilir; hareketsizlikle oturumun kapanması işi keser. Ders sorumlusu onayına sunulmuştur."],
        ["Tüm SQL sorguları DbConnectionFactory + SqlParameter ile; EnsureAdmin / EnsureAuthenticated ve kayıt sahipliği (CurrentSession.UserId) BLL'de; yetkisiz girişim denetim günlüğüne yazılır."],
    ], cols=[1])

    fill_table(t[4], [
        [None, "Kullanıcının bilgisayarında Windows 10/11, yerel SQL Server (Windows kimlik doğrulaması) ve ffmpeg bulunur.",
         "Kurulum yönergesi ve SQL script'leri; ffmpeg bulunamazsa anlaşılır Türkçe hata."],
        [None, ".NET Framework 4.8 / C# 7.3; 1080p efektler CPU'da pahalı.",
         "Her efekt için hız kapısı (≤ 100 ms/kare), önizlemede isteğe bağlı GPU, ağır efektler ayrı listede."],
        [None, "Parola, token veya kişisel verinin sızması.",
         "PBKDF2 + tuz, token hash, logda parola/token yok, sentetik test verisi; şifre listesi ve e-posta klasörü depoya girmez."],
        [None, "Kapsam büyük, teslim Ocak 2027.",
         "Aşamalı yol haritası (önce zorunlu maddeler), her iş otomatik testle kapanır; ek özellikler kapsam dışına alınabilir."],
    ])

    for p in d.paragraphs:
        if p.text.strip().startswith("☐ Çalışır") or p.text.strip().startswith("☐ Veritabanı") or p.text.strip().startswith("☐ Proje dosyası"):
            tick(p, p.text.count("☐"))

    fill_table(t[5], [[None, AD, "", ""]])
    out = os.path.join(DST, f"{GP}_F01_Proje_Tanimlama_ve_Kapsam.docx"); d.save(out); return out

# ---------------- F02 ----------------
def f02():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F02_Proje_Gereksinim_Analizi_Formu.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    fill_table(t[0], [[GP, PROJE, f"{SUBE} / {NO} – {AD} (bireysel)"]])
    fill_table(t[1], [
        ["Admin", "Kullanıcı hesaplarını ve rolleri yönetmek; sistem olaylarını denetim günlüğünden izlemek", "Y"],
        ["User (içerik üreticisi)", "Videoya efekt, yazı ve ses ekleyip mp4 olarak dışa aktarmak; efekt ayarlarını preset/paket olarak saklamak", "Y"],
        ["User (efekt yazan)", "Kendi SkSL efektini yazmak, hatasını görmek, kütüphanesine eklemek ve paylaşmak", "O"],
        ["Ders sorumlusu / jüri", "Katmanlı mimariyi, güvenliği ve testleri kanıtlarıyla incelemek", "O"],
    ])
    fill_table(t[2], [
        ["FR-01", "Admin, User / Giriş", "E-posta + parola ile giriş; hatalı denemede hesabın varlığını ele vermeyen tek tip mesaj; 5 hatada 15 dk kilit", "Y"],
        ["FR-02", "User / Kayıt", "Kayıt ekranında politika uyumlu parola ile hesap açılır, rol User atanır; aynı e-posta ikinci kez kaydedilemez", "Y"],
        ["FR-03", "Admin / Kullanıcı yönetimi", "Kullanıcı oluşturma (geçici parola), rol atama, pasife alma; her işlem denetim günlüğüne yazılır", "Y"],
        ["FR-04", "User / Zaman çizgisi", "Video, görsel ve ses eklenir; çok izde böl, sil, kırp, taşı, kopyala-yapıştır; her işlem tek Ctrl+Z ile geri alınır", "Y"],
        ["FR-05", "User / Efekt", "Efekt eklenir, parametreleri ve keyframe'leri değiştirilir; önizleme anında güncellenir", "Y"],
        ["FR-06", "User / Preset (CRUD)", "Preset kaydedilir, listelenir, uygulanır, güncellenir, silinir; yalnız sahibi görür", "Y"],
        ["FR-07", "User / Kendi efekti", "Kullanıcı SkSL efekti ekler; derleme hatası satır numarasıyla gösterilir, hatalı efekt kaydedilmez", "O"],
        ["FR-08", "User / Projelerim (CRUD)", "Proje kaydedilir, açılır, yeniden adlandırılır, silinir; veritabanında sahibine bağlı", "Y"],
        ["FR-09", "User / Dışa aktarma", "Proje mp4 olarak dışa aktarılır; ilerleme gösterilir, iptal edilebilir; yarım dosya bırakılmaz", "Y"],
        ["FR-10", "User / Yazı ve ses", "Yazı ve kelime kelime altyazı eklenir, SRT içe aktarılır; ses izleri karıştırılır", "O"],
        ["FR-11", "User / Paketler", "Efekt ve presetler paket olarak dışa/içe aktarılır", "O"],
        ["FR-12", "Admin / Denetim günlüğü", "Giriş, kilit, kullanıcı ve yetkisiz girişim olayları listelenir", "O"],
    ])
    sec = [
        ["SetupService: yönetici yoksa tek transaction'da admin@vfx.local + user@vfx.local, rastgele geçici parola, MustChangePassword = 1; parola bir kez gösterilir",
         "SecuritySandbox: Admin + User oluşur, MustChangePassword = 1, 600.000 iterasyon — GEÇTİ"],
        ["UserService.UpdateUserRole: oturumdaki Admin kendi rolünü değiştiremez; son etkin Admin rolü düşürülemez / pasife alınamaz (BLL)",
         "SecuritySandbox: kendi rolünü değiştirme reddedilir, rol değişmez; son Admin kuralı + bilerek-boz — GEÇTİ"],
        ["TemporaryPasswordGenerator: RandomNumberGenerator, en az 12 karakter, politikaya uygun",
         "SecuritySandbox: 200 geçici parola ≥ 12 ve politikadan geçer — GEÇTİ"],
        ["MustChangePassword = 1 olan hesap girişte parola değiştirme ekranına yönlendirilir",
         "SecuritySandbox: geçici parolayla giriş bayrağı taşır, değişimden sonra kalkar — GEÇTİ; ekran: LoginForm iptalde oturumu kapatır"],
        ["PasswordPolicyValidator: uzunluk, karakter sınıfları, ad/soyad/kullanıcı adı/doğum yılı/ardışık sayı yasakları",
         "SecuritySandbox: kısa parola reddedilir (bilerek-boz) — GEÇTİ"],
        ["PasswordHistoryRepository: son 3 parola özeti ile karşılaştırma (eski iterasyonlu kayıtlar dahil)",
         "SecuritySandbox: son 3 parola reddedilir, yeni parola kabul edilir — GEÇTİ"],
        ["PasswordHasher: PBKDF2-HMAC-SHA256, 600.000 iterasyon, 16 bayt tuz, sabit zamanlı karşılaştırma; eski kayıtlar girişte yükseltilir",
         "SecuritySandbox: doğrulama, yükseltme ve bilerek-boz kontrolleri — GEÇTİ"],
        ["Token SHA-256 hash, 15 dk, tek kullanım; parola değişince diğer tokenlar geçersiz + bilgilendirme e-postası. KISMEN: e-postada HTTPS bağlantı yerine token metni",
         "SecuritySandbox + LibrarySandbox: süresi dolmuş ve kullanılmış token reddedilir — GEÇTİ; HTTPS bağlantı yok"],
        ["Hesap bazında 60 sn/1, 15 dk/3, 24 sa/10; aşılınca token ve e-posta yok, aynı genel mesaj. IP bazlı sınır uygulanmadı (masaüstünde tüm istekler aynı makineden)",
         "SecuritySandbox: üç pencere + bilerek-boz — GEÇTİ"],
        ["UYGULANMADI (öğrenci kararı): video düzenleme ve dışa aktarma uzun sürer; hareketsizlikle oturumun kapanması yapılan işi keser. Ders sorumlusu onayına sunulmuştur",
         "— (uygulanmadığı için test yok)"],
        ["DbConnectionFactory + SqlParameter (string birleştirme yok); AuthorizationService.EnsureAdmin/EnsureAuthenticated ve sahiplik (UserId) BLL'de; yetkisiz girişim UNAUTHORIZED_ATTEMPT",
         "SecuritySandbox: yetkisiz çağrı istisna + audit, veri değişmez — GEÇTİ; LibrarySandbox sahiplik testleri"],
    ]
    fill_table(t[3], sec, cols=[1, 2])
    fill_table(t[4], [
        ["NFR-01", "Performans", "1080p karede CPU efekt çizimi ≤ 100 ms (ağır efektler ≤ 250 ms) — EffectsSandbox, VFX_PERF_STRICT=1"],
        ["NFR-02", "Belirlenimlilik / veri bütünlüğü", "Aynı girdi + ayar + zaman = bayt bayt aynı kare — RenderSandbox altın kareler"],
        ["NFR-03", "Kullanılabilirlik", "Her düzenleme tek Ctrl+Z ile geri alınır; koyu/açık tema; düğmeler yazılı; kısayollar değiştirilebilir — EditorUiSandbox"],
        ["NFR-04", "Hata yönetimi", "Hatalar Türkçe: ne yanlış + geçerli aralık + öneri; bozuk video dosyası doğrulanır, yarım dosya bırakılmaz — EngineSandbox, VideoSandbox"],
        ["NFR-05", "Sürdürülebilirlik / yedekleme", "SQL script'leri idempotent (iki kez çalışır, hata vermez); tek kalite kapısı check.ps1 (14 test programı) çıkış 0"],
    ])
    fill_table(t[5], [
        ["Users.Email", "Evet", "Admin ve hesap sahibi; logda yazılmaz (kullanıcı oluşturma kaydı hariç)", "Giriş kimliği ve parola sıfırlama"],
        ["Users.FirstName / LastName / BirthDate", "Evet", "Admin ve hesap sahibi", "Parola politikası (ad, soyad, doğum yılı yasağı)"],
        ["Users.PasswordHash / PasswordSalt", "Hayır (türetilmiş)", "PBKDF2; düz parola hiç tutulmaz, geri okunamaz", "Parola doğrulama"],
        ["PasswordResetTokens.TokenHash", "Hayır", "SHA-256 hash; 15 dk; tek kullanım", "Parola sıfırlama"],
        ["AuditLogs", "Kısmen (kullanıcı kimliği)", "Yalnız Admin görür; parola, token ve tanımsız e-posta yazılmaz", "Güvenlik izleme"],
        ["Projects / EffectPresets / Packs", "Hayır", "Yalnız sahibi (UserId) erişir", "Kullanıcı içeriği"],
    ])
    fill_table(t[6], [
        ["UI (MyProject.UI)", "Formlar ve kontroller; yalnız BLL'yi ve Engine'i çağırır, iş mantığı içermez", "LoginForm, UserManagementForm, EditorForm"],
        ["BLL (MyProject.BLL)", "Yetki, sahiplik, doğrulama, denetim günlüğü", "AuthService, UserService, ProjectService, EffectPresetService"],
        ["DAL (MyProject.DAL)", "SQL Server erişimi, yalnız parametreli sorgu", "DbConnectionFactory, UserRepository, PasswordHistoryRepository"],
        ["Entities", "Veri sınıfları", "User, Role, PasswordHistory, PasswordResetToken"],
        ["Helpers", "Parola özeti, politika, e-posta, güvenlik eşikleri", "PasswordHasher, PasswordPolicyValidator, SecurityPolicy, EmailService"],
        ["Engine / Effects / Video", "Proje belgesi ve komutlar; SkSL efekt motoru; ffmpeg ile kare okuma/yazma", "EditorSession, EffectChain, FrameReader"],
        ["Veritabanı (SQL Server)", "Roles, Users, PasswordHistories, PasswordResetTokens, AuditLogs, EffectDefinitions, EffectPresets, Packs, PackItems, Projects", "Database\\*.sql (idempotent)"],
    ])
    fill_table(t[7], [
        ["T-01", "FR-01, SEC-07", "Doğru e-posta + parola ile giriş", "Ana menü açılır; eski özetli hesap 600.000 iterasyona yükselir"],
        ["T-02", "FR-01", "5 kez hatalı parola, sonra doğru parola", "Hesap 15 dk kilitlenir; mesaj tek tip; doğru parola da reddedilir"],
        ["T-03", "SEC-02", "Admin kendi rolünü User yapmaya çalışır", "\"Kendi yönetici rolünüzü değiştiremezsiniz.\" — rol değişmez"],
        ["T-04", "SEC-08, SEC-09", "60 sn içinde ikinci sıfırlama talebi; kullanılmış token ile tekrar sıfırlama", "Yeni token üretilmez, aynı genel mesaj; kullanılmış token reddedilir"],
        ["T-05", "FR-06, SEC-11", "User, başka kullanıcının preset/projesini kimliğiyle açmayı dener", "\"Bulunamadı\" — veri değişmez"],
        ["T-06", "FR-09, NFR-02", "Video aç → efekt + preset uygula → kaydet → mp4 dışa aktar (iki kez)", "Oynatılabilir mp4; aynı ayarla kareler bayt bayt aynı"],
    ])
    fill_table(t[8], [
        ["ffmpeg bağımlılığı", "Video açılamaz / dışa aktarılamaz", "Kurulum yönergesine ffmpeg; yoksa anlaşılır hata; çıktı önce .part dosyasına yazılıp doğrulanır"],
        ["SQL Server kurulumu", "Giriş ve kayıt çalışmaz", "Idempotent script'ler + .bak yedeği; kurulum adımları README'de"],
        ["Zayıf donanımda yavaşlık", "Önizleme takılır", "Hız kapısı zayıf donanıma göre; önizlemede GPU seçeneği; ağır efektler işaretli"],
        ["Takvim (teslim Ocak 2027)", "Özellikler yetişmez", "Önce zorunlu maddeler; aşamalı yol haritası; ek özellikler kapsam dışına alınabilir"],
    ])
    fill_table(t[9], [[f"{AD} ({NO})", "", ""], ["— (bireysel)", "", ""]])
    out = os.path.join(DST, f"{GP}_F02_Gereksinim_Analizi.docx"); d.save(out); return out

# ---------------- F03 ----------------
def f03():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F03_Kullanici_Rolleri_ve_Yetki_Matrisi_Formu.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    fill_table(t[0], [[None, f"{GP} / {PROJE}"], [None, f"{SUBE} / {NO} – {AD}"], [None, "— (bireysel proje)"],
                      [None, f"{REPO} (özel depo; teslimde kaynak kod USB'de)"], [None, f"1.0 / {FORM_TARIH}"]])
    fill_table(t[1], [
        [None, "Kullanıcı ve rol yönetimi, denetim günlüğü; video editörünü ve kendi kayıtlarını da kullanır",
         "1 adet – admin@vfx.local (ilk kurulumda otomatik, geçici parola)"],
        [None, "Video editörü; yalnız kendi projeleri, efektleri, presetleri ve paketleri",
         "1 adet – user@vfx.local (ilk kurulumda otomatik); Kayıt ekranından yeni hesap açılabilir"],
    ])
    fill_table(t[2], [
        ["M01", "Giriş, Kayıt, Parola Değiştir, Parolamı Unuttum, Parola Sıfırla", "Kimlik doğrulama ve parola yönetimi", "Admin, User"],
        ["M02", "Kullanıcı Yönetimi, Kullanıcı Oluştur", "Hesap oluşturma, rol atama, pasife alma", "Admin"],
        ["M03", "Sistem Denetim Günlüğü", "Güvenlik ve kullanıcı olaylarını izleme", "Admin"],
        ["M04", "Video Editörü", "Zaman çizgisi, efekt, yazı, ses, önizleme, dışa aktarma", "Admin, User"],
        ["M05", "Efektlerim", "Kendi SkSL efektlerini ekleme, doğrulama, silme", "Admin, User (kendi kaydı)"],
        ["M06", "Presetlerim", "Efekt ayarlarını kaydetme, uygulama, silme", "Admin, User (kendi kaydı)"],
        ["M07", "Paketlerim", "Efekt ve presetleri paketleyip içe/dışa aktarma", "Admin, User (kendi kaydı)"],
        ["M08", "Projelerim", "Projeleri listeleme, açma, silme", "Admin, User (kendi kaydı)"],
        ["M09", "İlk Hesaplar", "İlk kurulumda geçici parolaları bir kez gösterme", "Sistem (ilk kurulum)"],
    ])
    m = t[3]
    def mrow(i, a, u):
        cs = unique_cells(m.rows[i])
        if len(cs) == 4:
            set_cell(cs[1], a); set_cell(cs[2], u)
        else:   # Admin ve User sütunu şablonda birleşik
            set_cell(cs[1], f"Admin: {a}   User: {u}")
    mrow(8, "K", "K"); mrow(9, "K", "K"); mrow(10, "K", "K"); mrow(11, "İ", "Y")
    set_cell(unique_cells(m.rows[11])[0], "Rapor görüntüleme (Sistem Denetim Günlüğü)")
    ensure_rows(m, 12)
    cs = unique_cells(m.rows[12])
    set_cell(cs[0], "Başka kullanıcının proje / preset / efekt kaydına erişim"); set_cell(cs[1], "Y"); set_cell(cs[2], "Y"); set_cell(cs[3], "BLL")

    fill_table(t[4], [
        ["Kullanıcıyı pasife alma / rol düşürme", "Admin yapar; işlem sonunda etkin yönetici kalmayacaksa reddedilir; Admin kendi rolünü değiştiremez",
         "\"Sistemde en az bir etkin yönetici kalmalıdır.\" / \"Kendi yönetici rolünüzü değiştiremezsiniz.\" — veri değişmez"],
        ["Proje / preset / efekt / paket ekleme, güncelleme, silme", "Yalnız kendi kaydı: servis CurrentSession.UserId ile sahipliği denetler, SQL'de ayrıca WHERE UserId = @UserId",
         "\"Bulunamadı\" (kaydın varlığı ele verilmez), veri değişmez"],
        ["Yönetici işlemleri (User oturumunda)", "AuthorizationService.EnsureAdmin her yönetici işleminin başında",
         "İşlem reddedilir, UNAUTHORIZED_ATTEMPT denetim günlüğüne yazılır"],
    ])
    for key in ["6.1", "6.2", "6.3", "6.4", "6.5"]:
        tick_par(d, key)
    tick_par(d, "Token veri tabanında açık metin yerine hash")
    tick_par(d, "Ardışık talepler sınırlandırılır")
    p = tick_par(d, "Parola değişikliği sonrası önceki sıfırlama")
    note = deepcopy(p._p); p._p.addnext(note)
    from docx.text.paragraph import Paragraph
    np_ = Paragraph(note, p._parent)
    set_par_text(np_, "Not: HTTPS bağlantı henüz yok (e-posta token metni içeriyor; geliştirme planında). 15 dakika hareketsizlik zaman aşımı "
                      "öğrenci kararıyla uygulanmadı (video düzenleme ve dışa aktarma uzun sürer); ders sorumlusu onayına sunulmuştur.")

    fill_table(t[5], [
        [None, None, "User oturumunda yönetici işlemi istisna ile reddedilir, UNAUTHORIZED_ATTEMPT yazılır; User ana menüsünde yönetici düğmeleri yok (SecuritySandbox)", "☒G ☐K"],
        [None, None, "\"Kendi yönetici rolünüzü değiştiremezsiniz.\" mesajı, rol Admin kalır; başka yöneticinin rolü değiştirilebilir (SecuritySandbox)", "☒G ☐K"],
        [None, None, "Geçici parolayla giriş MustChangePassword bayrağı taşır, parola değiştirme penceresi açılır, iptalde oturum kapanır; değişimden sonra bayrak kalkar (SecuritySandbox + LoginForm)", "☒G ☐K"],
        [None, None, "Süresi dolmuş token \"süresi dolmuş\" mesajıyla reddedilir, parola değişmez; kullanılmış token ikinci kez reddedilir (SecuritySandbox, LibrarySandbox)", "☒G ☐K"],
        [None, None, "60 sn / 15 dk / 24 sa sınırlarında yeni token üretilmez, aynı genel mesaj (SecuritySandbox)", "☒G ☐K"],
        [None, None, "Uygulanmadı (öğrenci kararı, gerekçe F02 SEC-10)", "—"],
        [None, None, "Reddedilen yetkisiz işlemler veriyi değiştirmedi (SecuritySandbox)", "☒G ☐K"],
    ])
    fill_table(t[6], [
        [None, "BLL\\SetupService.cs, BLL\\AuthorizationService.cs, UI\\InitialAccountsForm.cs", "tools\\SecuritySandbox çıktısı (check.ps1), İlk Hesaplar ekran görüntüsü"],
        [None, "BLL\\UserService.cs (UpdateUserRole, SetUserActive)", "SecuritySandbox son-Admin kontrolleri; elle deneme ekran görüntüsü"],
        [None, "Helpers\\TemporaryPasswordGenerator.cs, UI\\ChangePasswordForm.cs", "SecuritySandbox geçici parola kontrolleri; ilk giriş ekran görüntüsü"],
        [None, "BLL\\PasswordResetService.cs, DAL\\PasswordResetTokenRepository.cs", "SecuritySandbox + LibrarySandbox token kontrolleri"],
    ])
    fill_table(t[7], [[f"{AD} ({NO})", "", ""], ["— (bireysel)", "", ""]])
    out = os.path.join(DST, f"{GP}_F03_Kullanici_Rolleri_ve_Yetki_Matrisi.docx"); d.save(out); return out


# ---------------- Kapak ----------------
def kapak():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_Proje_Dosyasi_Kapak.docx"))
    t = d.tables[0]
    vals = {"Proje Numarası": GP, "Proje Adı": PROJE, "Şube": SUBE, "Öğrenci 1 – Numara": NO, "Öğrenci 1 – Ad Soyad": AD_UST,
            "Öğrenci 2 – Numara (varsa)": "—", "Öğrenci 2 – Ad Soyad (varsa)": "—", "Ders Sorumlusu": "Hüseyin TAŞ"}
    for r in t.rows:
        cs = unique_cells(r); k = cs[0].text.strip()
        if k in vals: set_cell(cs[1], vals[k])
    out = os.path.join(DST, f"{GP}_00_Kapak.docx"); d.save(out); return out

if __name__ == "__main__":
    os.makedirs(DST, exist_ok=True)
    for fn in (kapak, f01, f02, f03):
        try:
            print("yazıldı:", fn())
        except PermissionError as e:
            print("AÇIK OLDUĞU İÇİN YAZILAMADI (kapatıp yeniden çalıştırın):", e.filename)
