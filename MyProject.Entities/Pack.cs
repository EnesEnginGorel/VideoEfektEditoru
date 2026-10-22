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

        // Ekran için salt-veri alanlar (DAL doldurur, tabloda yok)
        public int ItemCount { get; set; }
        public List<PackItem> Items { get; set; } = new List<PackItem>();

        public override string ToString() => Name;
    }
}
