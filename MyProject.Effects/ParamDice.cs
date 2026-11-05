using System;
using System.Collections.Generic;

namespace MyProject.Effects
{
    /// <summary>
    /// 🎲 Zar: yeni bir tohumdan, efektin @dice işaretli parametreleri için "güzel aralık" içinde değerler üretir.
    /// System.Random YOK: değer = tohum + parametre adından türeyen sabit bir karıştırma (hash). Aynı tohum → aynı değerler (belirlenimli);
    /// çıkan değerler belgeye yazılır, render yine belirlenimlidir.
    /// </summary>
    public static class ParamDice
    {
        /// <summary>Tamsayı karıştırıcı (32 bit, "lowbias32"): küçük girdi farkı tüm bitleri değiştirir.</summary>
        private static uint Mix(uint x)
        {
            unchecked
            {
                x ^= x >> 16; x *= 0x7feb352dU;
                x ^= x >> 15; x *= 0x846ca68bU;
                x ^= x >> 16;
                return x;
            }
        }

        /// <summary>Parametre adı → sabit 32 bit sayı (FNV-1a). Parametre sırası değişse de aynı parametre aynı sayıyı alır.</summary>
        private static uint NameHash(string name)
        {
            unchecked
            {
                uint h = 2166136261U;
                foreach (char ch in name) { h ^= ch; h *= 16777619U; }
                return h;
            }
        }

        /// <summary>[0,1) aralığında belirlenimli sayı: (tohum, ad) çiftinden.</summary>
        public static double Unit(int seed, string name)
        {
            unchecked
            {
                uint h = Mix((uint)seed * 0x9E3779B1U + NameHash(name));
                h = Mix(h ^ 0x68E31DA4U);
                return h / 4294967296.0;
            }
        }

        /// <summary>Zarın efekt örneğine (uSeed) vereceği tohum: 1..16777215 (setItem.seed ile aynı aralık).</summary>
        public static int SeedFor(int diceSeed)
        {
            unchecked { return 1 + (int)(Mix((uint)diceSeed ^ 0x5BD1E995U) % 16777215U); }
        }

        /// <summary>
        /// @dice'lı her parametre için değer üretir (yalnız onlar döner). Ondalık parametre 3 haneye yuvarlanır;
        /// tamsayı/seçim en yakın tamsayıya. Sonuç her zaman parametrenin @dice aralığında ve Min..Max içindedir.
        /// </summary>
        public static Dictionary<string, double> Roll(EffectDescriptor d, int diceSeed)
        {
            var result = new Dictionary<string, double>();
            foreach (EffectParam p in d.Params)
            {
                if (!p.HasDice || p.Type == "color") continue;
                double lo = Math.Max(p.Min, p.DiceMin), hi = Math.Min(p.Max, p.DiceMax);
                double v = lo + Unit(diceSeed, p.Name) * (hi - lo);
                if (p.IsDiscrete)
                {
                    v = Math.Round(v, MidpointRounding.AwayFromZero);
                    v = Math.Max(Math.Ceiling(lo - 1e-9), Math.Min(Math.Floor(hi + 1e-9), v));
                }
                else v = Math.Max(lo, Math.Min(hi, Math.Round(v, 3)));
                result[p.Name] = v;
            }
            return result;
        }
    }
}
