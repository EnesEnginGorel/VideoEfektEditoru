using System;
using System.Runtime.CompilerServices;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 12'ye göre:
    /// Rol bazlı yetkilendirmeyi servis katmanında zorunlu kılar.
    /// Yalnızca UI'da buton gizlemek yeterli değildir.
    /// G55 (yönerge §4.5): reddedilen her girişim, istisna fırlatılmadan hemen önce UNAUTHORIZED_ATTEMPT olarak loglanır
    /// (kullanıcı kimliği + çağıran metot adı; kişisel veri yok).
    /// </summary>
    public class AuthorizationService
    {
        private readonly AuditService _audit;

        public AuthorizationService() : this(new AuditService()) { }

        public AuthorizationService(AuditService audit)
        {
            _audit = audit;
        }

        public void EnsureAdmin([CallerMemberName] string operation = "")
        {
            if (!CurrentSession.IsAuthenticated || CurrentSession.RoleName != "Admin")
            {
                LogDenied("Admin", operation);
                throw new UnauthorizedAccessException("Bu işlem için Admin yetkisi gerekir.");
            }
        }

        public void EnsureAuthenticated([CallerMemberName] string operation = "")
        {
            if (!CurrentSession.IsAuthenticated)
            {
                LogDenied("Oturum", operation);
                throw new UnauthorizedAccessException("Lütfen önce sisteme giriş yapınız.");
            }
        }

        private void LogDenied(string required, string operation)
        {
            int? userId = CurrentSession.UserId;
            _audit.Log(userId, "UNAUTHORIZED_ATTEMPT", $"Yetkisiz işlem reddedildi: {operation} (gereken: {required}).");
        }
    }
}
