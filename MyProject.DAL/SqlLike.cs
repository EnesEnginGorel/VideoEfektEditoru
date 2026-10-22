namespace MyProject.DAL
{
    /// <summary>LIKE aramalarında kullanıcı metnini güvenli desene çevirir.</summary>
    public static class SqlLike
    {
        /// <summary>
        /// Kullanıcının yazdığı %, _ ve [ karakterleri LIKE'ta özel anlam taşır; "[%]" gibi köşeli parantezle
        /// kaçırılınca düz harf olarak aranır ("100%" gerçekten "100%" demek olur). Sonuç parametreyle verilir.
        /// Önce "[" kaçırılmalı: sonraki değiştirmelerin eklediği "[" tekrar kaçırılmasın.
        /// </summary>
        public static string Contains(string userText)
        {
            string s = (userText ?? string.Empty).Trim();
            s = s.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
            return "%" + s + "%";
        }
    }
}
