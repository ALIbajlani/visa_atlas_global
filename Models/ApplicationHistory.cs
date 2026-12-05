namespace VisaAtlas.Models;

/// <summary>
/// One row per stage transition on an ApplicationTracker. Append-only audit
/// trail — the UI uses it to render a timeline ("submitted on 2026-04-12,
/// approved on 2026-04-19"), and notification logic uses it to spot stuck
/// stages.
/// </summary>
public class ApplicationHistory
{
    public int Id { get; set; }
    public int ApplicationId { get; set; }
    public ApplicationStage FromStage { get; set; }
    public ApplicationStage ToStage { get; set; }
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    public string ChangedBy { get; set; } = string.Empty;   // free text — Windows username, "system", etc.
    public string Note { get; set; } = string.Empty;        // optional context for the transition
}
