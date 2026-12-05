using System.Security.Cryptography;
using System.Text;

namespace VisaAtlas.Services;

/// <summary>
/// Handles document-vault storage logic:
/// - Stores file paths RELATIVE to the configured DocumentVaultRoot, prefixed
///   with a "vault:" scheme. Files outside the vault are stored as-is (absolute).
/// - Optionally encrypts the file contents with AES-256-CBC; the AES key is
///   wrapped with DPAPI (Windows ProtectedData) and stored next to the vault.
/// - Provides Resolve(stored) to materialise a usable absolute path for opening
///   (decrypts to a temp file when needed).
/// </summary>
public static class VaultStorage
{
    private const string VaultPrefix = "vault:";
    private const string KeyFileName = ".vaultkey";

    public static string? VaultRoot
    {
        get
        {
            var v = AppSettings.Get("DocumentVaultRoot");
            return string.IsNullOrEmpty(v) ? null : v;
        }
    }

    public static bool EncryptionEnabled =>
        AppSettings.Get("VaultEncryption") == "true";

    /// <summary>
    /// Copies the source file into Vault/{subFolder}/{fileName}, encrypts if enabled,
    /// and returns the value to store in DB (vault:relative/path or absolute path
    /// if no vault is configured / source is outside).
    /// </summary>
    public static string Store(string sourcePath, string subFolder, string fileName)
    {
        var vault = VaultRoot;
        if (string.IsNullOrEmpty(vault) || !Directory.Exists(vault))
        {
            // No vault configured — keep absolute reference to source
            return sourcePath;
        }
        try
        {
            var subDir = Path.Combine(vault, subFolder);
            Directory.CreateDirectory(subDir);
            var rel = Path.Combine(subFolder, fileName);
            var dst = Path.Combine(vault, rel);
            if (!File.Exists(dst))
            {
                if (EncryptionEnabled)
                    EncryptFileTo(sourcePath, dst);
                else
                    File.Copy(sourcePath, dst, overwrite: false);
            }
            return VaultPrefix + rel.Replace('\\', '/');
        }
        catch
        {
            // Fall back to original path if anything went wrong
            return sourcePath;
        }
    }

    /// <summary>
    /// Resolves a stored path (vault: or absolute) to an absolute on-disk path
    /// that can be opened. If the file is encrypted, decrypts to a temp file
    /// and returns that path.
    /// </summary>
    /// <summary>
    /// Returns an absolute on-disk path for a stored value, WITHOUT decrypting.
    /// Use for existence checks and file-size lookup.
    /// </summary>
    public static string ResolvePath(string storedPath)
    {
        if (string.IsNullOrEmpty(storedPath)) return storedPath;
        if (!storedPath.StartsWith(VaultPrefix, StringComparison.Ordinal))
            return storedPath;
        var rel = storedPath.Substring(VaultPrefix.Length).Replace('/', Path.DirectorySeparatorChar);
        var vault = VaultRoot;
        if (string.IsNullOrEmpty(vault)) return rel;
        return Path.Combine(vault, rel);
    }

    /// <summary>
    /// Returns an absolute path that can be opened in default app or rendered as
    /// an image. If the stored file is encrypted, decrypts to a temp file and
    /// returns that path (caller should not delete; OS temp will clean up).
    /// </summary>
    public static string ResolveForOpen(string storedPath, out bool isTempDecrypted)
    {
        isTempDecrypted = false;
        var abs = ResolvePath(storedPath);
        if (!File.Exists(abs)) return abs;
        if (EncryptionEnabled && IsEncrypted(abs))
        {
            try
            {
                var temp = Path.Combine(Path.GetTempPath(), $"vatx-{Guid.NewGuid():N}-{Path.GetFileName(abs)}");
                DecryptFileTo(abs, temp);
                isTempDecrypted = true;
                return temp;
            }
            catch { return abs; }
        }
        return abs;
    }

    public static bool IsVaultPath(string storedPath) =>
        !string.IsNullOrEmpty(storedPath) && storedPath.StartsWith(VaultPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Returns the human-readable display name. Strips the vault: prefix.
    /// </summary>
    public static string DisplayPath(string storedPath)
    {
        if (string.IsNullOrEmpty(storedPath)) return storedPath;
        if (storedPath.StartsWith(VaultPrefix, StringComparison.Ordinal))
            return "vault:/" + storedPath.Substring(VaultPrefix.Length);
        return storedPath;
    }

    // ---------- Encryption (AES-256-CBC + DPAPI-wrapped key) ----------

    // File header: [4-byte magic "VATX"] [16-byte IV] [ciphertext...]
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("VATX");

    private static byte[] GetOrCreateAesKey()
    {
        var vault = VaultRoot ?? throw new InvalidOperationException("Vault root not configured");
        var keyFile = Path.Combine(vault, KeyFileName);
        if (File.Exists(keyFile))
        {
            try
            {
                var protectedKey = File.ReadAllBytes(keyFile);
                return ProtectedData.Unprotect(protectedKey, null, DataProtectionScope.CurrentUser);
            }
            catch
            {
                // Key file unreadable / DPAPI failed (e.g. different user) — regenerate.
            }
        }
        var key = RandomNumberGenerator.GetBytes(32); // 256-bit
        var wrapped = ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(keyFile, wrapped);
        // Hide the key file
        try { File.SetAttributes(keyFile, File.GetAttributes(keyFile) | FileAttributes.Hidden); } catch { }
        return key;
    }

    public static void EncryptFileTo(string srcPath, string dstPath)
    {
        var key = GetOrCreateAesKey();
        using var aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();
        var iv = aes.IV;
        using var src = File.OpenRead(srcPath);
        using var dst = File.Create(dstPath);
        dst.Write(Magic, 0, Magic.Length);
        dst.Write(iv, 0, iv.Length);
        using var enc = aes.CreateEncryptor();
        using var cs = new CryptoStream(dst, enc, CryptoStreamMode.Write);
        src.CopyTo(cs);
    }

    public static void DecryptFileTo(string srcPath, string dstPath)
    {
        var key = GetOrCreateAesKey();
        using var src = File.OpenRead(srcPath);
        var hdr = new byte[Magic.Length];
        if (src.Read(hdr, 0, hdr.Length) != hdr.Length || !hdr.AsSpan().SequenceEqual(Magic))
            throw new InvalidDataException("Not a VATX-encrypted file");
        var iv = new byte[16];
        if (src.Read(iv, 0, iv.Length) != iv.Length)
            throw new InvalidDataException("Truncated IV");
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        using var dec = aes.CreateDecryptor();
        using var dst = File.Create(dstPath);
        using var cs = new CryptoStream(src, dec, CryptoStreamMode.Read);
        cs.CopyTo(dst);
    }

    public static bool IsEncrypted(string filePath)
    {
        try
        {
            using var s = File.OpenRead(filePath);
            var hdr = new byte[Magic.Length];
            return s.Read(hdr, 0, hdr.Length) == hdr.Length && hdr.AsSpan().SequenceEqual(Magic);
        }
        catch { return false; }
    }
}
