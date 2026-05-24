using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ApexPingOptimizer.Services;

/// <summary>
/// DPAPI-encrypted JSON store, scoped to the current Windows user. A tampered or
/// truncated file fails to decrypt and raises — it is NOT silently treated as empty,
/// because the backup file is security-relevant (controls what Revert writes).
///
/// Entropy is a fixed app-specific string. This prevents the file from being decryptable
/// by other DPAPI-using apps under the same user account.
/// </summary>
public static class SecureStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ApexPingOptimizer/v1/tweak-backup");

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.SerializeToUtf8Bytes(value, new JsonSerializerOptions { WriteIndented = false });
        var encrypted = ProtectedData.Protect(json, Entropy, DataProtectionScope.CurrentUser);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, encrypted);
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
    }

    public static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        var encrypted = File.ReadAllBytes(path);
        byte[] json;
        try
        {
            json = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException(
                "Backup file failed to decrypt — it may be tampered, corrupted, or written by a different user.", ex);
        }
        return JsonSerializer.Deserialize<T>(json);
    }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
