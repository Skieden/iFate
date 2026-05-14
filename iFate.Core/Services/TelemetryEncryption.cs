using System;
using System.Security.Cryptography;
using System.Text;

namespace iFate.Services
{
    public static class TelemetryEncryption
    {
        public static string? EncryptLine(string json)
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            try
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(protectedBytes);
            }
            catch
            {
                return null;
            }
        }

        public static bool TryDecryptLine(string line, out string? json)
        {
            json = null;
            if (string.IsNullOrWhiteSpace(line)) return false;
            if (!OperatingSystem.IsWindows()) return false;

            try
            {
                var bytes = Convert.FromBase64String(line);
                var unprotected = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
                json = Encoding.UTF8.GetString(unprotected);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
