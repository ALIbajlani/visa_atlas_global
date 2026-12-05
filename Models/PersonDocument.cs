namespace VisaAtlas.Models;

/// <summary>
/// Evergreen, per-person documents — passport scans, birth certificates, vaccination
/// records, marriage certificates, etc. Reusable across multiple visa applications
/// without re-uploading. Distinct from ApplicationDocument which is tied to a single
/// ApplicationTracker.
/// </summary>
public class PersonDocument
{
    public int Id { get; set; }
    public int PersonId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string DocumentType { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public bool IsEncrypted { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;

    public string Extension =>
        string.IsNullOrEmpty(FileName)
            ? (string.IsNullOrEmpty(FilePath) ? string.Empty : Path.GetExtension(FilePath).ToLowerInvariant())
            : Path.GetExtension(FileName).ToLowerInvariant();

    public bool IsImage => Extension is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";
    public bool IsPdf => Extension == ".pdf";

    public bool FileExists
    {
        get
        {
            if (string.IsNullOrEmpty(FilePath)) return false;
            var abs = Services.VaultStorage.ResolvePath(FilePath);
            return File.Exists(abs);
        }
    }

    public string SizeDisplay
    {
        get
        {
            if (!FileExists) return "missing";
            try
            {
                var abs = Services.VaultStorage.ResolvePath(FilePath);
                var len = new FileInfo(abs).Length;
                if (len < 1024) return $"{len} B";
                if (len < 1024 * 1024) return $"{len / 1024} KB";
                return $"{len / 1024 / 1024:0.#} MB";
            }
            catch { return "-"; }
        }
    }
}
