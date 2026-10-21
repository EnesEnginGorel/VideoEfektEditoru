using System;
using MyProject.Helpers;

namespace MyProject.BLL
{
    /// <summary>
    /// Kılavuz Madde 12'ye göre:
    /// Rol bazlı yetkilendirmeyi servis katmanında zorunlu kılar.
    /// Yalnızca UI'da buton gizlemek yeterli değildir.
    /// </summary>
    public class AuthorizationService
    {
        public void EnsureAdmin()
        {
            if (!CurrentSession.IsAuthenticated || CurrentSession.RoleName != "Admin")
            {
                throw new UnauthorizedAccessException("Bu işlem için Admin yetkisi gerekir.");
            }
        }

        public void EnsureAuthenticated()
        {
            if (!CurrentSession.IsAuthenticated)
            {
                throw new UnauthorizedAccessException("Lütfen önce sisteme giriş yapınız.");
            }
        }
    }
}
