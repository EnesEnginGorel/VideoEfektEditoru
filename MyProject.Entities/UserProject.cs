using System;

namespace MyProject.Entities
{
    /// <summary>
    /// "Projelerim" listesindeki bir satır: kullanıcının bir video düzenleme projesi. Projenin kendisi (.vfxproj) diskte durur,
    /// burada yalnız liste bilgisi (kimin, nerede, küçük resim, süre, tuval) tutulur.
    /// </summary>
    public class UserProject
    {
        public int ProjectId { get; set; }
        public int UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string ThumbnailPath { get; set; }
        public int? DurationMs { get; set; }
        public int? CanvasWidth { get; set; }
        public int? CanvasHeight { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        /// <summary>Son kaydedilme.</summary>
        public DateTime? UpdatedAt { get; set; }
        /// <summary>Son açılma.</summary>
        public DateTime? LastOpenedAt { get; set; }

        public override string ToString() => Name;
    }
}
