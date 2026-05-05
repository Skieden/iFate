using System.Security.Cryptography;
using System.Text;

namespace iFate.Services;

public sealed class SecureConfigurationService
{
    public string Protect(string plainText)
        => this.TryProtect(plainText, out var encryptedText) ? encryptedText : string.Empty;

    public bool TryProtect(string plainText, out string encryptedText)
    {
        encryptedText = string.Empty;
        if (string.IsNullOrEmpty(plainText)) return true;
        try
        {
            var data = Encoding.UTF8.GetBytes(plainText);
            var encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
            encryptedText = Convert.ToBase64String(encrypted);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public string Unprotect(string encryptedText)
        => this.TryUnprotect(encryptedText, out var plainText) ? plainText : string.Empty;

    public bool TryUnprotect(string encryptedText, out string plainText)
    {
        plainText = string.Empty;
        if (string.IsNullOrEmpty(encryptedText)) return true;
        try
        {
            var data = Convert.FromBase64String(encryptedText);
            var decrypted = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
            plainText = Encoding.UTF8.GetString(decrypted);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
