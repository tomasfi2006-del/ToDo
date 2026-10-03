using System.Security.Cryptography;
using System.Text;
using Teta.Persistence;

namespace Teta.Services;

/// <summary>
/// The Gemini key in settings.json is encrypted for the Windows account (DPAPI): another user, or
/// a copy of the file on another machine, can't read it. A key typed into the file by hand is
/// taken up and written back encrypted.
/// </summary>
public static class AssistantKey
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Teta.Assistant");

    /// <summary>The key, or null if there is none (or it can't be read by this account).</summary>
    public static string? Read(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.AssistantKey))
            return settings.AssistantKey.Trim();
        if (string.IsNullOrEmpty(settings.AssistantKeyProtected))
            return null;
        try
        {
            var plain = ProtectedData.Unprotect(Convert.FromBase64String(settings.AssistantKeyProtected), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is CryptographicException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Keeps <paramref name="key"/> encrypted (empty: forgets it) and clears any key typed in the clear. Saves the file.</summary>
    public static bool Store(AppSettings settings, string path, string? key)
    {
        key = key?.Trim();
        settings.AssistantKey = null;
        settings.AssistantKeyProtected = string.IsNullOrEmpty(key)
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Entropy, DataProtectionScope.CurrentUser));
        return settings.Save(path);
    }

    /// <summary>Takes a key typed into the file and writes it back encrypted.</summary>
    public static void Migrate(AppSettings settings, string path)
    {
        if (!string.IsNullOrWhiteSpace(settings.AssistantKey))
            Store(settings, path, settings.AssistantKey);
    }
}
