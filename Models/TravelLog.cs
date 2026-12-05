namespace VisaAtlas.Models;

public class TravelLog
{
    public int Id { get; set; }
    public int PersonId { get; set; }
    public string DestinationCountry { get; set; } = string.Empty;
    public DateTime EntryDate { get; set; }
    public DateTime? ExitDate { get; set; }
    public VisaCategory VisaType { get; set; } = VisaCategory.Tourist;
    public string VisaReference { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public int? ApplicationTrackerId { get; set; }
    public string EntryPort { get; set; } = string.Empty;
    public string ExitPort { get; set; } = string.Empty;

    public int DaysSpent =>
        ExitDate.HasValue
            ? Math.Max(0, (int)Math.Ceiling((ExitDate.Value.Date - EntryDate.Date).TotalDays))
            : Math.Max(0, (int)Math.Ceiling((DateTime.UtcNow.Date - EntryDate.Date).TotalDays));

    public bool IsOpen => !ExitDate.HasValue;

    public string Range => ExitDate.HasValue
        ? $"{EntryDate:yyyy-MM-dd} → {ExitDate:yyyy-MM-dd}"
        : $"{EntryDate:yyyy-MM-dd} → present";

    public string DestinationFlagPath => Services.CountryFlags.ImagePath(DestinationCountry);
    public string DestinationDisplay => DestinationCountry;

    public string PortDisplay =>
        (string.IsNullOrEmpty(EntryPort), string.IsNullOrEmpty(ExitPort)) switch
        {
            (true, true) => string.Empty,
            (false, true) => $"in: {EntryPort}",
            (true, false) => $"out: {ExitPort}",
            _ => $"in: {EntryPort} · out: {ExitPort}"
        };
}
