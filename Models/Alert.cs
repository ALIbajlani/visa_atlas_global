namespace VisaAtlas.Models;

public class Alert
{
    public AlertKind Kind { get; set; }
    public AlertSeverity Severity { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string PersonName { get; set; } = string.Empty;
    public DateTime? DueDate { get; set; }

    public string DueDisplay => DueDate.HasValue ? DueDate.Value.ToString("yyyy-MM-dd") : string.Empty;

    public string SeverityChip => Severity switch
    {
        AlertSeverity.Critical => "CRITICAL",
        AlertSeverity.Warning => "WARNING",
        _ => "INFO"
    };
}
