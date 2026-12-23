using System;
using System.Collections.Generic;

namespace MyProject.Entities
{
    public class Pack
    {
        public int PackId { get; set; }
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; }
        public bool IsPublic { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }
        // G89: zaman çizgisinden kaydedilen kombonun içeriği (JSON; docs\PAKET_BICIMI.md "content"). null = eski tür: içerik Items'ta (PackItems)
        public string ContentJson { get; set; }

        // Ekran için salt-veri alanlar (DAL doldurur, tabloda yok)
        public int ItemCount { get; set; }
        public List<PackItem> Items { get; set; } = new List<PackItem>();

        public override string ToString() => Name;
    }
}
