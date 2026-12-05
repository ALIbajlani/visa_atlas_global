namespace VisaAtlas.Services;

public static class AppServices
{
    public static DatabaseService Database { get; } = new();
    public static VisaFilterService Filter { get; } = new(Database);
    public static SavedSearchService Saved { get; } = new(Database);
    public static PersonService People { get; } = new(Database);
    public static ApplicationService Applications { get; } = new(Database, People);
    public static ComplianceService Compliance { get; } = new();
    public static NotificationService Notifications { get; } = new(People, Compliance, Database);
    public static UpdateService Updates { get; } = new(Database, Filter);
    public static MobilityIndex Mobility { get; } = new(Filter);
    public static CountryBriefing Briefings { get; } = new(Filter, Mobility);
    public static GeminiService Gemini { get; } = new();

    static AppServices()
    {
        // Wire a Windows toast for every stage transition. Subscribers that need
        // richer behavior (audit logs, email, etc.) can hook the same event.
        Applications.OnStageChanged += (_, e) =>
        {
            Notifications.TryShowToast(
                $"{e.Tracker.DestinationCountry} {e.Tracker.VisaCategory}: {e.OldStage} → {e.NewStage}",
                string.IsNullOrWhiteSpace(e.Note) ? $"Updated by {e.ChangedBy}" : e.Note);
        };
    }
}
