namespace VisaAtlas.Models;

/// <summary>
/// A user-muted alert key. The NotificationService skips alerts whose deterministic
/// key is in the muted set (and whose MutedUntil is null or in the future).
/// </summary>
public class MutedAlert
{
    public int Id { get; set; }
    public string AlertKey { get; set; } = string.Empty;
    public DateTime? MutedUntil { get; set; }
    public DateTime MutedAt { get; set; } = DateTime.UtcNow;

    public bool IsActive(DateTime? now = null)
    {
        if (!MutedUntil.HasValue) return true; // muted indefinitely
        return MutedUntil.Value > (now ?? DateTime.UtcNow);
    }
}
