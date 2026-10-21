using System.Text.RegularExpressions;

namespace MyProject.Helpers
{
    public static class EmailValidator
    {
        private static readonly Regex EmailRegex = new Regex(
            @"^[^@\s]+@[^@\s]+\.[^@\s]+$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsValid(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            if (email.Contains(" ")) return false;
            return EmailRegex.IsMatch(email.Trim());
        }
    }
}
