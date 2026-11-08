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
# Terimler bütün formlarda aynı: hazır ayar (preset), sıfırlama kodu (token), denetim günlüğü (audit log),
# otomatik test programı (…Sandbox). Uygulanmayan maddeler "bilinçli tasarım kararı" olarak gerekçesiyle yazılır.
TEST_SEC = "SecuritySandbox otomatik güvenlik testi"

def f01():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F01.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    c = lambda r: unique_cells(t[0].rows[r])[1]
    set_cell(c(1), GP); set_cell(c(2), PROJE); set_cell(c(3), SUBE)
    set_cell(c(4), f"{NO} – {AD}"); set_cell(c(5), "— (bireysel proje)")
    tick(c(6)); set_cell(c(7), TARIH)

    answer_after(d, "2.1.",
        "Videolarına efekt eklemek isteyen içerik üreticileri ve öğrenciler, CapCut veya Premiere gibi hazır editörlerde efektleri "
        "“kapalı kutu” olarak kullanır. Efektin görüntüyü nasıl değiştirdiği görülemez, ayarlanabilen değerler sınırlıdır ve kendi efektini "
        "oluşturmak isteyen kullanıcı ayrı programlama araçlarına yönelmek zorunda kalır. Ayrıca beğenilen bir efekt ayarını saklamak, başka "
        "bir projede yeniden kullanmak ya da başkasıyla paylaşmak zahmetlidir.")
    answer_after(d, "2.2.",
        "Bu projede efektler matematiksel formüllerle (SkSL shader) üretilir; bu sayede hem şeffaf hem de tekrarlanabilirdir: aynı video ve "
        "aynı ayarlar her seferinde birebir aynı sonucu verir. Kullanıcı, formülün görüntüde neyi değiştirdiğini anlık önizlemede görerek "
        "öğrenir. Efekt ayarları hazır ayar (preset) ve paket olarak saklanıp yeniden kullanılabilir ve paylaşılabilir. Editörün tüm "
        "işlemleri bir komut katmanından geçtiği için ileride komut satırı ve yapay zekâ araçlarıyla da yönetilebilir. Rol tabanlı giriş "
        "ve denetim günlüğü sayesinde hesaplar ve kullanıcı verileri güvenli biçimde yönetilir.")
    answer_after(d, "3.1.",
        "Matematikle üretilen efektleri (SkSL shader) videolara uygulayan, efekt ayarlarını hazır ayar ve paket olarak saklayan, rol tabanlı "
        "güvenli giriş sistemine sahip ve katmanlı mimariyle geliştirilmiş bir Windows Forms video efekt editörü oluşturmak.")
    answer_after(d, "3.2.",
        "Admin (yönetici): kullanıcı ve rol yönetimi, sistem denetim günlüğünün izlenmesi; editörü de kullanabilir.\n"
        "User (içerik üreticisi / öğrenci): video düzenleme ve dışa aktarma; yalnızca kendi projelerine, efektlerine, hazır ayarlarına ve "
        "paketlerine erişir.\n"
        "Kullanım ortamı: Windows 10/11 masaüstü bilgisayar, yerel SQL Server ve ffmpeg.")
    answer_after(d, "4.1.",
        "• Kimlik doğrulama: giriş, kayıt, parola değiştirme ve e-posta ile parola sıfırlama\n"
        "• Yönetim (Admin): kullanıcı oluşturma, rol atama, pasife alma ve sistem denetim günlüğü\n"
        "• Video editörü: çok izli zaman çizgisi; video, görsel ve ses ekleme; bölme, silme, kırpma, taşıma; anahtar kare (keyframe) "
        "animasyonu; önizlemede tutup sürükleme; katman denetçisi; her işlem için geri al / yinele\n"
        "• Efekt kütüphanesi: yerleşik efektler ve kullanıcının kendi yazdığı SkSL efektleri (kaydetmeden önce derleme denetimi)\n"
        "• Hazır ayarlar (preset) ve paketler: kaydetme, uygulama, güncelleme, silme, içe ve dışa aktarma (CRUD)\n"
        "• Yazı ve altyazı: stil, giriş/çıkış animasyonu, kelime kelime altyazı ve SRT içe aktarma; ses karıştırıcı\n"
        "• Projeler: kaydetme, açma, silme ve videoyu mp4 olarak dışa aktarma\n"
        "• Otomasyon: komut satırı aracı (vfxcli) ve yapay zekâ araçları için MCP sunucusu (editörle aynı komut katmanı)")
    answer_after(d, "4.2.",
        "• Yapay zekâ ile otomatik altyazı çıkarma: büyük bir konuşma tanıma modelinin indirilmesini gerektirir; sonraki sürüme bırakıldı.\n"
        "• Aynı projede birden çok kişinin eş zamanlı çalışması, ekip rolleri ve proje kilidi: ayrı bir mimari çalışma gerektirir.\n"
        "• Bulut depolama ve mobil sürüm: ders kapsamı masaüstü uygulamadır.\n"
        "• 15 dakika hareketsizlikte oturumun kapanması: bilinçli tasarım kararıyla uygulanmadı. Video düzenleme ve dışa aktarma saatler "
        "sürebilir; oturumun kendiliğinden kapanması yapılan işi keser (gerekçe F02 SEC-10; ders sorumlusunun onayına sunulmuştur).")

    fill_table(t[1], [
        ["1080p bir karede efekt çizimi işlemci (CPU) ile en fazla 100 ms sürer (çok örnekli ağır efektlerde en fazla 250 ms)",
         "EffectsSandbox hız testi; boş makinede VFX_PERF_STRICT=1 ile ölçülür"],
        ["Tekrarlanabilirlik: aynı video, ayar ve zaman her seferinde bayt bayt aynı kareyi üretir",
         "RenderSandbox: üretilen kareler önceden onaylanmış referans karelerle karşılaştırılır"],
        ["Yönergedeki zorunlu güvenlik maddeleri (SEC-01…09 ve SEC-11) uygulanır ve otomatik olarak test edilir",
         f"{TEST_SEC}: 77 kontrolün tamamı geçti (veritabanı üzerinde; 18'i hatalı girdiyle sağlama)"],
        ["Uçtan uca iş akışı çalışır: video aç → efekt ve hazır ayar uygula → projeyi kaydet → mp4 olarak dışa aktar",
         "ExportUiSandbox testi ve jüri önünde canlı gösterim; tüm testler tek komutla çalışır (check.ps1, 14 test programı)"],
    ], cols=[1, 2])

    fill_table(t[2], [
        [None, "Başlangıçta 1 hesap (admin@vfx.local); rastgele geçici parola, ilk girişte değiştirilir",
         "Kullanıcı oluşturma, rol atama, pasife alma ve denetim günlüğü; kendi rolünü değiştiremez; son etkin yönetici korunur; editörü de kullanabilir"],
        [None, "Başlangıçta 1 hesap (user@vfx.local); ayrıca Kayıt ekranından yeni hesap açılabilir",
         "Video editörü; yalnızca kendi projeleri, efektleri, hazır ayarları ve paketleri (sahiplik iş katmanında denetlenir)"],
        ["Ek rol (varsa)", "Yok", "—"],
    ])

    fill_table(t[3], [
        ["Katmanlar: UI → BLL → DAL → Entities / Helpers; arayüz yalnızca iş katmanını (BLL) çağırır. Video işleme ayrı katmanlardadır: "
         "Engine (proje belgesi ve komutlar), Effects (SkSL efekt motoru), Video (ffmpeg)."],
        ["Veritabanında yönetici yoksa ilk açılışta tek işlemde admin@vfx.local ve user@vfx.local oluşturulur (SetupService). Geçici "
         "parolalar kriptografik rastgele üreteçle en az 12 karakter üretilir, ekranda yalnızca bir kez gösterilir ve hiçbir yere yazılmaz."],
        ["İlk girişte parola değişimi zorunludur (MustChangePassword). Parola politikası: en az 6 karakter; büyük harf, küçük harf, rakam "
         "ve özel karakter; ad, soyad, kullanıcı adı, doğum yılı ve ardışık diziler yasak. Son 3 parola yeniden kullanılamaz."],
        ["PBKDF2-HMAC-SHA256, 600.000 tekrar (iterasyon), her kullanıcıya 16 baytlık rastgele tuz (salt), sabit zamanlı karşılaştırma. "
         "Eski kayıtlar doğru parolayla girişte otomatik olarak güçlendirilir."],
        ["Sıfırlama kodu (token) veritabanında yalnızca SHA-256 özeti olarak tutulur; 15 dakika geçerlidir ve tek kullanımlıktır. Talep "
         "sınırı: 60 saniyede 1, 15 dakikada 3, günde 10. Yanıtlar hesabın var olup olmadığını belli etmez. Eksik: e-postada HTTPS "
         "bağlantısı yerine kodun kendisi gönderilmektedir (geliştirme planında)."],
        ["Bilinçli tasarım kararıyla uygulanmadı: video düzenleme ve dışa aktarma saatler sürebilir; hareketsizlik nedeniyle oturumun "
         "kapanması yapılan işi keser. Ders sorumlusunun onayına sunulmuştur."],
        ["Tüm SQL sorguları parametrelidir (DbConnectionFactory + SqlParameter; metin birleştirme yok). Rol yetkisi (EnsureAdmin / "
         "EnsureAuthenticated) ve kayıt sahipliği iş katmanında denetlenir; yetkisiz girişimler denetim günlüğüne yazılır."],
    ], cols=[1])

    fill_table(t[4], [
        [None, "Kullanıcının bilgisayarında Windows 10/11, yerel SQL Server (Windows kimlik doğrulaması) ve ffmpeg kuruludur.",
         "Kurulum yönergesi ve SQL betikleri hazırlanır; ffmpeg bulunamazsa kullanıcıya anlaşılır bir Türkçe hata gösterilir."],
        [None, ".NET Framework 4.8 ve C# 7.3 kullanılır; 1080p efekt çizimi işlemcide (CPU) maliyetlidir.",
         "Her efekt için hız sınırı (kare başına en fazla 100 ms), önizlemede isteğe bağlı ekran kartı (GPU) desteği, ağır efektler ayrıca işaretlenir."],
        [None, "Parola, sıfırlama kodu veya kişisel verinin sızması.",
         "Parolalar tuzlu PBKDF2 özetiyle, sıfırlama kodları SHA-256 özetiyle saklanır; günlüklere parola ve kod yazılmaz; testlerde yalnızca kurgusal veri kullanılır; parola listeleri ve e-posta klasörü depoya eklenmez."],
        [None, "Kapsam geniş, teslim Ocak 2027.",
         "Aşamalı yol haritası izlenir (önce zorunlu maddeler); her iş otomatik testle tamamlanır; gerekirse ek özellikler kapsam dışına alınır."],
    ])

    for p in d.paragraphs:
        if p.text.strip().startswith("☐ Çalışır") or p.text.strip().startswith("☐ Veritabanı") or p.text.strip().startswith("☐ Proje dosyası"):
            tick(p, p.text.count("☐"))

    fill_table(t[5], [[None, AD, FORM_TARIH, ""]])
    out = os.path.join(DST, f"{GP}_F01_Proje_Tanimlama_ve_Kapsam.docx"); d.save(out); return out

# ---------------- F02 ----------------
def f02():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F02_Proje_Gereksinim_Analizi_Formu.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    fill_table(t[0], [[GP, PROJE, f"{SUBE} / {NO} – {AD} (bireysel)"]])
    fill_table(t[1], [
        ["Admin (yönetici)", "Kullanıcı hesaplarını ve rolleri yönetmek; sistem olaylarını denetim günlüğünden izlemek", "Y"],
        ["User (içerik üreticisi)", "Videoya efekt, yazı ve ses ekleyip mp4 olarak dışa aktarmak; efekt ayarlarını hazır ayar ve paket olarak saklamak", "Y"],
        ["User (efekt geliştiren)", "Kendi SkSL efektini yazmak, hatalarını görmek, kütüphanesine eklemek ve paylaşmak", "O"],
        ["Ders sorumlusu / jüri", "Katmanlı mimariyi, güvenliği ve testleri kanıtlarıyla incelemek", "O"],
    ])
    fill_table(t[2], [
        ["FR-01", "Admin, User / Giriş", "E-posta ve parolayla giriş yapılır. Hatalı denemede hesabın varlığını belli etmeyen tek tip mesaj gösterilir; art arda 5 hatada hesap 15 dakika kilitlenir.", "Y"],
        ["FR-02", "User / Kayıt", "Kayıt ekranında parola politikasına uyan parolayla hesap açılır ve User rolü atanır; aynı e-posta ikinci kez kaydedilemez.", "Y"],
        ["FR-03", "Admin / Kullanıcı yönetimi", "Kullanıcı oluşturma (geçici parolayla), rol atama ve pasife alma yapılır; her işlem denetim günlüğüne yazılır.", "Y"],
        ["FR-04", "User / Zaman çizgisi", "Video, görsel ve ses eklenir; birden çok izde bölme, silme, kırpma, taşıma ve kopyala-yapıştır yapılır; her işlem tek Ctrl+Z ile geri alınır.", "Y"],
        ["FR-05", "User / Efekt", "Efekt eklenir; parametreleri ve anahtar kareleri (keyframe) değiştirilir; önizleme anında güncellenir.", "Y"],
        ["FR-06", "User / Hazır ayar (CRUD)", "Hazır ayar kaydedilir, listelenir, uygulanır, güncellenir ve silinir; yalnızca sahibi görür.", "Y"],
        ["FR-07", "User / Kendi efekti", "Kullanıcı SkSL efekti ekler; derleme hatası satır numarasıyla gösterilir ve hatalı efekt kaydedilmez.", "O"],
        ["FR-08", "User / Projeler (CRUD)", "Proje kaydedilir, açılır, yeniden adlandırılır ve silinir; veritabanında sahibine bağlıdır.", "Y"],
        ["FR-09", "User / Dışa aktarma", "Proje mp4 olarak dışa aktarılır; ilerleme gösterilir ve işlem iptal edilebilir; yarım kalan dosya bırakılmaz.", "Y"],
        ["FR-10", "User / Yazı ve ses", "Yazı ve kelime kelime altyazı eklenir, SRT dosyası içe aktarılır; ses izleri karıştırılır.", "O"],
        ["FR-11", "User / Paketler", "Efektler ve hazır ayarlar paket olarak dışa ve içe aktarılır.", "O"],
        ["FR-12", "Admin / Denetim günlüğü", "Giriş, hesap kilidi, kullanıcı işlemleri ve yetkisiz girişim olayları listelenir.", "O"],
    ])
    sec = [
        ["Veritabanında yönetici yoksa ilk açılışta tek işlemde admin@vfx.local ve user@vfx.local oluşturulur (SetupService); geçici parolalar rastgele üretilir, MustChangePassword = 1 olur ve parolalar yalnızca bir kez gösterilir.",
         f"{TEST_SEC}: iki hesap oluşur, ilk girişte parola değişimi işaretlidir, 600.000 tekrarla saklanır — GEÇTİ"],
        ["UserService.UpdateUserRole: oturumdaki yönetici kendi rolünü değiştiremez; son etkin yönetici başka role düşürülemez ve pasife alınamaz (iş katmanında).",
         f"{TEST_SEC}: kendi rolünü değiştirme reddedilir ve rol değişmez; son yönetici kuralı — GEÇTİ"],
        ["TemporaryPasswordGenerator: kriptografik rastgele üreteç (RandomNumberGenerator), en az 12 karakter, parola politikasına uygun.",
         f"{TEST_SEC}: üretilen 200 geçici parolanın tamamı en az 12 karakter ve politikaya uygun — GEÇTİ"],
        ["MustChangePassword = 1 olan hesap girişte parola değiştirme ekranına yönlendirilir; pencere kapatılırsa oturum sonlandırılır.",
         f"{TEST_SEC}: geçici parolayla giriş zorunluluk işaretini taşır, parola değişince işaret kalkar — GEÇTİ"],
        ["PasswordPolicyValidator: uzunluk ve karakter türü kuralları; ad, soyad, kullanıcı adı, doğum yılı ve ardışık sayı yasakları.",
         f"{TEST_SEC}: kurala uymayan kısa parola reddedilir — GEÇTİ"],
        ["PasswordHistoryRepository: yeni parola son 3 parolanın özetleriyle, her kaydın kendi tuz ve tekrar sayısıyla karşılaştırılır.",
         f"{TEST_SEC}: son 3 parola reddedilir, yeni parola kabul edilir — GEÇTİ"],
        ["PasswordHasher: PBKDF2-HMAC-SHA256, 600.000 tekrar, 16 baytlık tuz, sabit zamanlı karşılaştırma; eski kayıtlar girişte otomatik güçlendirilir.",
         f"{TEST_SEC}: doğrulama ve otomatik güçlendirme — GEÇTİ"],
        ["Sıfırlama kodu SHA-256 özetiyle saklanır, 15 dakika geçerli ve tek kullanımlıktır; parola değişince diğer kodlar geçersiz olur ve bilgilendirme e-postası gönderilir. Kısmen: e-postada HTTPS bağlantısı yerine kodun kendisi gönderilmektedir.",
         f"{TEST_SEC}: süresi dolmuş ve kullanılmış kod reddedilir — GEÇTİ; HTTPS bağlantısı henüz yok"],
        ["Hesap bazında 60 saniyede 1, 15 dakikada 3, 24 saatte 10 talep; sınır aşılınca kod üretilmez, e-posta gönderilmez ve aynı genel mesaj gösterilir. IP bazlı sınır uygulanmadı: masaüstü uygulamada tüm talepler aynı bilgisayardan gelir.",
         f"{TEST_SEC}: üç zaman penceresinin her biri — GEÇTİ"],
        ["Bilinçli tasarım kararıyla uygulanmadı: video düzenleme ve dışa aktarma saatler sürebilir; hareketsizlik nedeniyle oturumun kapanması yapılan işi keser. Ders sorumlusunun onayına sunulmuştur.",
         "— (uygulanmadığı için test yok)"],
        ["Tüm sorgular DbConnectionFactory ve SqlParameter ile (metin birleştirme yok); rol yetkisi (AuthorizationService) ve kayıt sahipliği iş katmanında denetlenir; yetkisiz girişim denetim günlüğüne UNAUTHORIZED_ATTEMPT olarak yazılır.",
         f"{TEST_SEC}: yetkisiz çağrı reddedilir, günlüğe yazılır ve veri değişmez — GEÇTİ; LibrarySandbox kayıt sahipliği testleri"],
    ]
    fill_table(t[3], sec, cols=[1, 2])
    fill_table(t[4], [
        ["NFR-01", "Performans", "1080p bir karede işlemciyle efekt çizimi en fazla 100 ms (ağır efektlerde 250 ms) — EffectsSandbox, VFX_PERF_STRICT=1"],
        ["NFR-02", "Tekrarlanabilirlik / veri bütünlüğü", "Aynı girdi, ayar ve zaman her seferinde bayt bayt aynı kareyi üretir — RenderSandbox referans kareleri"],
        ["NFR-03", "Kullanılabilirlik", "Her düzenleme tek Ctrl+Z ile geri alınır; koyu ve açık tema; düğmeler yazılıdır; kısayollar kullanıcı tarafından değiştirilebilir — EditorUiSandbox"],
        ["NFR-04", "Hata yönetimi", "Hata mesajları Türkçedir: neyin yanlış olduğu, geçerli değer aralığı ve öneri verilir; bozuk video dosyası denetlenir, yarım dosya bırakılmaz — EngineSandbox, VideoSandbox"],
        ["NFR-05", "Sürdürülebilirlik / yedekleme", "SQL betikleri tekrar çalıştırılabilir (ikinci çalıştırmada hata vermez); tüm testler tek komutla doğrulanır (check.ps1, 14 test programı, çıkış kodu 0)"],
    ])
    fill_table(t[5], [
        ["Users.Email", "Evet", "Admin ve hesap sahibi görür; günlüklere yazılmaz (kullanıcı oluşturma kaydı hariç)", "Giriş kimliği ve parola sıfırlama"],
        ["Users.FirstName / LastName / BirthDate", "Evet", "Admin ve hesap sahibi görür", "Parola politikası (ad, soyad ve doğum yılı içeren parolaların engellenmesi)"],
        ["Users.PasswordHash / PasswordSalt", "Hayır (türetilmiş veri)", "PBKDF2 özeti; parolanın kendisi hiç saklanmaz ve geri elde edilemez", "Parola doğrulama"],
        ["PasswordResetTokens.TokenHash", "Hayır", "SHA-256 özeti; 15 dakika geçerli; tek kullanımlık", "Parola sıfırlama"],
        ["AuditLogs", "Kısmen (kullanıcı kimliği)", "Yalnızca Admin görür; parola, sıfırlama kodu ve kayıtlı olmayan e-posta adresleri yazılmaz", "Güvenlik izleme"],
        ["Projects / EffectPresets / Packs", "Hayır", "Yalnızca kaydın sahibi (UserId) erişir", "Kullanıcı içeriği"],
    ])
    fill_table(t[6], [
        ["UI (MyProject.UI)", "Formlar ve kontroller; yalnızca BLL'yi ve Engine'i çağırır, iş mantığı içermez", "LoginForm, UserManagementForm, EditorForm"],
        ["BLL (MyProject.BLL)", "Yetki, kayıt sahipliği, doğrulama ve denetim günlüğü", "AuthService, UserService, ProjectService, EffectPresetService"],
        ["DAL (MyProject.DAL)", "SQL Server erişimi; yalnızca parametreli sorgular", "DbConnectionFactory, UserRepository, PasswordHistoryRepository"],
        ["Entities", "Veri sınıfları", "User, Role, PasswordHistory, PasswordResetToken"],
        ["Helpers", "Parola özeti, parola politikası, e-posta ve güvenlik eşikleri", "PasswordHasher, PasswordPolicyValidator, SecurityPolicy, EmailService"],
        ["Engine / Effects / Video", "Proje belgesi ve komutlar; SkSL efekt motoru; ffmpeg ile kare okuma ve yazma", "EditorSession, EffectChain, FrameReader"],
        ["Veritabanı (SQL Server)", "Roles, Users, PasswordHistories, PasswordResetTokens, AuditLogs, EffectDefinitions, EffectPresets, Packs, PackItems, Projects tabloları", "Database\\*.sql (tekrar çalıştırılabilir betikler)"],
    ])
    fill_table(t[7], [
        ["T-01", "FR-01, SEC-07", "Doğru e-posta ve parolayla giriş yapılır.", "Ana menü açılır; eski yöntemle saklanmış parola 600.000 tekrara güçlendirilir."],
        ["T-02", "FR-01", "Art arda 5 kez hatalı parola, ardından doğru parola girilir.", "Hesap 15 dakika kilitlenir; mesaj her durumda aynıdır; kilitliyken doğru parola da reddedilir."],
        ["T-03", "SEC-02", "Admin kendi rolünü User yapmaya çalışır.", "“Kendi yönetici rolünüzü değiştiremezsiniz.” mesajı; rol değişmez."],
        ["T-04", "SEC-08, SEC-09", "60 saniye içinde ikinci sıfırlama talebi; kullanılmış veya süresi dolmuş kodla sıfırlama denemesi.", "Yeni kod üretilmez ve aynı genel mesaj gösterilir; geçersiz kod reddedilir."],
        ["T-05", "FR-06, SEC-11", "User, başka bir kullanıcının hazır ayarını veya projesini kimlik numarasıyla açmayı dener.", "“Bulunamadı” mesajı; veri değişmez."],
        ["T-06", "FR-09, NFR-02", "Video aç → efekt ve hazır ayar uygula → kaydet → mp4 olarak dışa aktar (iki kez).", "Oynatılabilir mp4 oluşur; aynı ayarlarla kareler bayt bayt aynıdır."],
    ])
    fill_table(t[8], [
        ["ffmpeg bağımlılığı", "Video açılamaz veya dışa aktarılamaz", "Kurulum yönergesinde ffmpeg adımı; yoksa anlaşılır hata; çıktı önce geçici dosyaya yazılıp doğrulanır"],
        ["SQL Server kurulumu", "Giriş ve kayıt çalışmaz", "Tekrar çalıştırılabilir SQL betikleri ve .bak yedeği; kurulum adımları README dosyasında"],
        ["Zayıf donanımda yavaşlık", "Önizleme takılır", "Hız sınırları zayıf donanıma göre belirlenir; önizlemede ekran kartı seçeneği; ağır efektler işaretlenir"],
        ["Takvim (teslim Ocak 2027)", "Bazı özellikler yetişmez", "Önce zorunlu maddeler; aşamalı yol haritası; gerekirse ek özellikler kapsam dışına alınır"],
    ])
    fill_table(t[9], [[f"{AD} ({NO})", FORM_TARIH, ""], ["— (bireysel proje)", "", ""]])
    out = os.path.join(DST, f"{GP}_F02_Gereksinim_Analizi.docx"); d.save(out); return out

# ---------------- F03 ----------------
def f03():
    d = docx.Document(os.path.join(SRC, "BLG2109_Gorsel_Programlama_II_F03_Kullanici_Rolleri_ve_Yetki_Matrisi_Formu.docx"))
    set_term(d); header_footer(d)
    t = d.tables
    fill_table(t[0], [[None, f"{GP} / {PROJE}"], [None, f"{SUBE} / {NO} – {AD}"], [None, "— (bireysel proje)"],
                      [None, f"{REPO} (özel depo; kaynak kod ayrıca USB ile teslim edilir)"], [None, f"1.0 / {FORM_TARIH}"]])
    fill_table(t[1], [
        [None, "Kullanıcı ve rol yönetimi, denetim günlüğü; video editörünü ve kendi kayıtlarını da kullanabilir",
         "1 adet – admin@vfx.local (ilk kurulumda otomatik; geçici parolayla)"],
        [None, "Video editörü; yalnızca kendi projeleri, efektleri, hazır ayarları ve paketleri",
         "1 adet – user@vfx.local (ilk kurulumda otomatik); Kayıt ekranından yeni hesap açılabilir"],
    ])
    fill_table(t[2], [
        ["M01", "Giriş, Kayıt, Parola Değiştir, Parolamı Unuttum, Parola Sıfırla", "Kimlik doğrulama ve parola yönetimi", "Admin, User"],
        ["M02", "Kullanıcı Yönetimi, Kullanıcı Oluştur", "Hesap oluşturma, rol atama, pasife alma", "Admin"],
        ["M03", "Sistem Denetim Günlüğü", "Güvenlik ve kullanıcı olaylarını izleme", "Admin"],
        ["M04", "Video Editörü", "Zaman çizgisi, efekt, yazı, ses, önizleme ve dışa aktarma", "Admin, User"],
        ["M05", "Efektlerim", "Kendi SkSL efektlerini ekleme, denetleme ve silme", "Admin, User (yalnızca kendi kaydı)"],
        ["M06", "Presetlerim (hazır ayarlar)", "Efekt ayarlarını kaydetme, uygulama ve silme", "Admin, User (yalnızca kendi kaydı)"],
        ["M07", "Paketlerim", "Efekt ve hazır ayarları paketleyip içe ve dışa aktarma", "Admin, User (yalnızca kendi kaydı)"],
        ["M08", "Projelerim", "Projeleri listeleme, açma ve silme", "Admin, User (yalnızca kendi kaydı)"],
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
    set_cell(cs[0], "Başka bir kullanıcının proje, hazır ayar veya efekt kaydına erişim"); set_cell(cs[1], "Y"); set_cell(cs[2], "Y"); set_cell(cs[3], "BLL")

    fill_table(t[4], [
        ["Kullanıcıyı pasife alma / rol düşürme", "Yalnızca Admin yapabilir; işlem sonunda etkin yönetici kalmayacaksa reddedilir; Admin kendi rolünü değiştiremez.",
         "“Sistemde en az bir etkin yönetici kalmalıdır.” veya “Kendi yönetici rolünüzü değiştiremezsiniz.” mesajı; veri değişmez."],
        ["Proje, hazır ayar, efekt ve paket ekleme / güncelleme / silme", "Yalnızca kendi kaydı: iş katmanı sahipliği oturumdaki kullanıcıyla (CurrentSession.UserId) denetler; SQL sorgusunda da ayrıca WHERE UserId = @UserId koşulu vardır.",
         "“Bulunamadı” mesajı (kaydın varlığı belli edilmez); veri değişmez."],
        ["Yönetici işlemleri (User oturumunda)", "Her yönetici işleminin başında AuthorizationService.EnsureAdmin denetimi yapılır.",
         "İşlem reddedilir ve denetim günlüğüne UNAUTHORIZED_ATTEMPT olarak yazılır."],
    ])
    for key in ["6.1", "6.2", "6.3", "6.4", "6.5"]:
        tick_par(d, key)
    tick_par(d, "Token veri tabanında açık metin yerine hash")
    tick_par(d, "Ardışık talepler sınırlandırılır")
    p = tick_par(d, "Parola değişikliği sonrası önceki sıfırlama")
    note = deepcopy(p._p); p._p.addnext(note)
    from docx.text.paragraph import Paragraph
    np_ = Paragraph(note, p._parent)
    set_par_text(np_, "Not: İşaretlenmeyen iki madde uygulamada yoktur. HTTPS bağlantısı geliştirme planındadır; şu an e-postada sıfırlama "
                      "kodunun kendisi gönderilmektedir. 15 dakikalık hareketsizlik zaman aşımı bilinçli tasarım kararıyla uygulanmamıştır "
                      "(video düzenleme ve dışa aktarma saatler sürebilir); ders sorumlusunun onayına sunulmuştur.")

    fill_table(t[5], [
        [None, None, "User oturumunda yönetici işlemi reddedilir ve denetim günlüğüne yazılır; User ana menüsünde yönetici düğmeleri bulunmaz (SecuritySandbox; Şekil 3, Şekil 4, Şekil 8).", "☒G ☐K"],
        [None, None, "“Kendi yönetici rolünüzü değiştiremezsiniz.” mesajı alınır, rol Admin olarak kalır; başka bir yöneticinin rolü değiştirilebilir (SecuritySandbox; Şekil 5).", "☒G ☐K"],
        [None, None, "Geçici parolayla girişte parola değiştirme penceresi açılır; pencere kapatılırsa oturum sonlanır; parola değişince zorunluluk kalkar (SecuritySandbox ve LoginForm; Şekil 6).", "☒G ☐K"],
        [None, None, "Süresi dolmuş kod “süresi dolmuş” mesajıyla reddedilir ve parola değişmez; kullanılmış kod ikinci kez kullanılamaz (SecuritySandbox, LibrarySandbox; Şekil 7).", "☒G ☐K"],
        [None, None, "60 saniye, 15 dakika ve 24 saat sınırlarında yeni kod üretilmez; aynı genel mesaj gösterilir (SecuritySandbox; Şekil 8).", "☒G ☐K"],
        [None, None, "Uygulanmadı — bilinçli tasarım kararı (gerekçe F02 SEC-10).", "—"],
        [None, None, "Reddedilen yetkisiz işlemler veritabanında hiçbir değişiklik yapmadı (SecuritySandbox; Şekil 8).", "☒G ☐K"],
    ])
    fill_table(t[6], [
        [None, "BLL\\SetupService.cs, BLL\\AuthorizationService.cs, UI\\UserMainForm.cs, UI\\AdminMainForm.cs", "Şekil 3, Şekil 4; SecuritySandbox test çıktısı (Şekil 8, SecuritySandbox_cikti.txt)"],
        [None, "BLL\\UserService.cs (UpdateUserRole, SetUserActive)", "Şekil 5; SecuritySandbox rol ve son yönetici testleri (Şekil 8)"],
        [None, "Helpers\\TemporaryPasswordGenerator.cs, UI\\ChangePasswordForm.cs, UI\\LoginForm.cs", "Şekil 6; SecuritySandbox geçici parola ve ilk giriş testleri (Şekil 8)"],
        [None, "BLL\\PasswordResetService.cs, DAL\\PasswordResetTokenRepository.cs, UI\\ResetPasswordForm.cs", "Şekil 7; SecuritySandbox ve LibrarySandbox sıfırlama kodu testleri (Şekil 8)"],
        ["FR-01 / Giriş ve hesap kilidi (F02 T-02)", "BLL\\AuthService.cs (Login), DAL\\UserRepository.cs (RegisterFailedLogin), UI\\LoginForm.cs", "Şekil 1, Şekil 2"],
        ["SEC-09 / AUTH-05, SEC-11 / AUTH-07", "BLL\\PasswordResetService.cs, BLL\\AuthorizationService.cs", "Şekil 8; SecuritySandbox_cikti.txt (06_Test_Kanitlari)"],
    ])
    fill_table(t[7], [[f"{AD} ({NO})", "", FORM_TARIH], ["— (bireysel proje)", "", ""]])
    add_figures(d)
    out = os.path.join(DST, f"{GP}_F03_Kullanici_Rolleri_ve_Yetki_Matrisi.docx"); d.save(out); return out


# ---------------- F03 eki: ekran görüntüleri ----------------
# Görüntüler _PLANLAMA\FORMLAR\KanitCekim programıyla gerçek formlardan ve gerçek veritabanıyla, kurgusal hesaplarla çekilir.
KANIT = os.path.join(DST, "06_Test_Kanitlari")
FIGS = [
    ("Sekil1_Giris_Ekrani.png", "Giriş ekranı (LoginForm), kurgusal test hesabıyla (kanit_user@vfx.test)."),
    ("Sekil2_Kilit_Dogru_Parola_Reddedildi.png", "Hesap kilidi (F02 T-02): art arda 5 hatalı paroladan sonra 6. denemede DOĞRU parola girildi. "
     "Hesap 15 dakika kilitli olduğu için yine aynı genel mesaj gösterildi; mesaj hesabın var olup olmadığını belli etmez."),
    ("Sekil3_User_Ana_Menu.png", "AUTH-01: User rolüyle açılan ana ekran. Kullanıcı Yönetimi ve Sistem Denetim Günlüğü düğmeleri yoktur; "
     "yetki ayrıca iş katmanında (AuthorizationService) denetlenir."),
    ("Sekil4_Admin_Ana_Menu.png", "Karşılaştırma için Admin rolüyle açılan Yönetici Ana Paneli: yönetici düğmeleri yalnızca burada bulunur."),
    ("Sekil5_AUTH02_Kendi_Rolunu_Degistiremez.png", "AUTH-02: Admin kendi rolünü User yapmaya çalıştı (UserService.UpdateUserRole). "
     "İşlem reddedildi ve rol Admin olarak kaldı."),
    ("Sekil6_AUTH03_Ilk_Giris_Parola_Degistir.png", "AUTH-03: Geçici parolayla ilk girişte açılan zorunlu parola değiştirme penceresi. "
     "“Vazgeç (Çıkış)” seçilirse oturum kapanır ve sisteme girilmez."),
    ("Sekil7_AUTH04_Suresi_Dolmus_Kod.png", "AUTH-04: Süresi dolmuş sıfırlama koduyla parola sıfırlama denendi. "
     "“Bağlantının süresi dolmuş veya bağlantı geçersiz.” mesajı gösterildi ve parola değişmedi."),
    ("Sekil8_SecuritySandbox_77_77.png", "SecuritySandbox otomatik güvenlik testi çıktısının son bölümü: 77 kontrolün tamamı geçti "
     "(tam çıktı: 06_Test_Kanitlari\\SecuritySandbox_cikti.txt)."),
]

def add_figures(d):
    from docx.shared import Cm, Pt
    from docx.enum.text import WD_ALIGN_PARAGRAPH, WD_BREAK
    for f, _ in FIGS:
        if not os.path.exists(os.path.join(KANIT, f)):
            raise SystemExit("ekran görüntüsü yok: " + f + " (önce KanitCekim programını çalıştırın)")
    d.add_paragraph().add_run().add_break(WD_BREAK.PAGE)
    d.add_paragraph("Ek – Ekran Görüntüleri", style="Heading 1")
    d.add_paragraph("Görüntüler 08.11.2026 tarihinde uygulamanın gerçek formlarından ve gerçek veritabanından alınmıştır. Yalnızca "
                    "kurgusal test hesapları (…@vfx.test) kullanılmış, bu hesaplar çekimden sonra veritabanından silinmiştir. "
                    "Dosyalar 06_Test_Kanitlari klasöründedir; Şekil numaraları 8. ve 9. bölümlerdeki kanıt sütunlarıyla eşleşir.")
    from PIL import Image
    for n, (f, cap) in enumerate(FIGS, 1):
        path = os.path.join(KANIT, f)
        w, h = Image.open(path).size
        width = min(14.0, 10.0 * w / h)          # en çok 14 cm genişlik, 10 cm yükseklik (sayfaya iki görüntü sığsın)
        p = d.add_paragraph(); p.alignment = WD_ALIGN_PARAGRAPH.CENTER
        p.paragraph_format.keep_with_next = True
        p.paragraph_format.space_before = Pt(10)
        p.add_run().add_picture(path, width=Cm(width))
        c = d.add_paragraph(); c.alignment = WD_ALIGN_PARAGRAPH.CENTER
        r = c.add_run(f"Şekil {n} – "); r.bold = True; r.font.size = Pt(9)
        r2 = c.add_run(cap); r2.font.size = Pt(9)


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
