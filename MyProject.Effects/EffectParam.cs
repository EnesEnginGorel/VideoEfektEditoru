namespace MyProject.Effects
{
    /// <summary>Efektin kullanıcı parametresi (uniform satırındaki // @ işaretlerinden okunur).</summary>
    public sealed class EffectParam
    {
        public string Name { get; set; }
        public string Label { get; set; }
        /// <summary>"float" | "color"</summary>
        public string Type { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public double Default { get; set; }
        /// <summary>Yalnız color için "#RRGGBB".</summary>
        public string DefaultColor { get; set; }
        /// <summary>"px" (1080p pikseli; motor kare yüksekliği/1080 ile çarpar) ya da null.</summary>
        public string Unit { get; set; }
        public string Description { get; set; }

        // ---- G57-A: efekt biçimi v3 ----

        /// <summary>
        /// @choice "A|B|C": seçenek adları (değer = 0'dan başlayan sıra). Null = seçim parametresi değil.
        /// Seçimde Min = 0, Max = seçenek sayısı − 1 kendiliğinden atanır.
        /// </summary>
        public string[] Choices { get; set; }

        /// <summary>@int: değer tamsayıdır (adet gibi). Shader yine float uniform görür; motor aşağı yuvarlayarak verir.</summary>
        public bool IsInt { get; set; }

        /// <summary>@group advanced → "advanced" (denetçide "Gelişmiş ▸" altında); null = ana ayar.</summary>
        public string Group { get; set; }

        /// <summary>@dice min max: 🎲 Zar'ın bu parametre için kullanacağı "güzel aralık". Yoksa HasDice = false (zar bu parametreye dokunmaz).</summary>
        public bool HasDice { get; set; }
        public double DiceMin { get; set; }
        public double DiceMax { get; set; }

        /// <summary>G80: "@showIf" metni (yoksa null) ve çözülmüş koşulu. Yalnız arayüz ve komut uyarısı kullanır; render bilmez.</summary>
        public string ShowIfText { get; set; }
        public ShowIfCondition ShowIf { get; set; }

        /// <summary>Seçim ya da tamsayı: değerler ara değer almaz (keyframe'de aşağı yuvarlanır).</summary>
        public bool IsDiscrete { get { return IsInt || Choices != null; } }

        /// <summary>
        /// Shader'a verilecek değeri ayrıklaştırır: seçim/tamsayı ise aşağı yuvarlar (keyframe ara değerleri için),
        /// değilse olduğu gibi bırakır. 1e-4 payı: 2,99999 gibi kayan nokta sapması 2'ye düşmesin diye.
        /// </summary>
        public double Quantize(double v)
        {
            return IsDiscrete ? System.Math.Floor(v + 1e-4) : v;
        }
    }
}
