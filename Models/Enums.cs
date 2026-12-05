namespace VisaAtlas.Models;

public enum VisaCategory
{
    Tourist,
    Business,
    Student,
    Residency,
    Transit,
    Work,
    DigitalNomad,
    Investor,
    Ancestry,
    Family,
    HighSkilled,
    Medical,
    Pilgrimage,
    Diplomatic,
    Refugee
}

public enum Requirement
{
    Exempt,
    OnArrival,
    EVisa,
    Required,
    Prohibited
}

public enum EntryType
{
    Single,
    Double,
    Multiple
}

public enum SponsorType
{
    Self,
    Employer,
    Government,
    Family,
    None
}

public enum ApplicationStage
{
    Planning,
    DocumentGathering,
    ApprovalLetterRequested,    // Iraq: e-Visa / sponsor request lodged
    ApprovalLetterReceived,     // Iraq: pre-approval letter in hand, valid <= 60 days
    Submitted,
    Biometrics,
    InterviewScheduled,
    AwaitingDecision,
    Approved,
    Rejected,
    Cancelled,
    Issued,
    PostArrivalRegistration,    // Iraq: post-arrival registration with the sponsor
    Closed                       // visa expired or cancelled after use
}

public enum AlertSeverity
{
    Info,
    Warning,
    Critical
}

public enum AlertKind
{
    PassportExpiry,
    VisaExpiry,
    StayLimit,
    ApplicationDeadline,
    StaleData,
    TransitWarning
}
