namespace VisaAtlas.Models;

public class VisaFilter
{
    public string? OriginCountry { get; set; }
    public string? DestCountry { get; set; }
    public VisaCategory? Category { get; set; }
    public Requirement? Requirement { get; set; }
    public int? MinDuration { get; set; }
    public int? MaxDuration { get; set; }
    public SponsorType? Sponsor { get; set; }
    public bool? PayAtAirport { get; set; }
    public bool IncludeProhibited { get; set; } = true;
    public string? GlobalQuery { get; set; }
}
