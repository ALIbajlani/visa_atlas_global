namespace VisaAtlas.Models;

public class ApplicationTracker
{
    public int Id { get; set; }
    public int PersonId { get; set; }
    public string DestinationCountry { get; set; } = string.Empty;
    public VisaCategory VisaCategory { get; set; }
    public ApplicationStage Stage { get; set; } = ApplicationStage.Planning;
    public DateTime? PlannedTravelDate { get; set; }
    public DateTime? AppointmentDate { get; set; }
    public DateTime? SubmittedDate { get; set; }
    public DateTime? DecisionDate { get; set; }
    public DateTime? IssuedDate { get; set; }
    public DateTime? VisaExpiryDate { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // -------- Iraq application-process fields --------

    // Route letter A/B/C/D/E (A=$202, B=$118, C=$156, D=$159 e-Ordinary, E=$242 Work).
    // Empty for non-Iraq destinations.
    public string RouteLetter { get; set; } = string.Empty;

    // e-Visa portal / Embassy / On-arrival / Sponsor-submitted / Other
    public string ApplicationChannel { get; set; } = string.Empty;
    public string ApplicationPortalUrl { get; set; } = string.Empty;

    // Sponsor as declared on the application (Employer / End Customer / Self / etc).
    // Should match the rule's SponsorType.
    public string SponsorOnApplication { get; set; } = string.Empty;

    // Iraq pre-approval letter — request side (when the application is lodged
    // with the sponsor / portal, before the letter arrives).
    public DateTime? ApprovalLetterRequestDate { get; set; }
    public string ApprovalLetterRequestRef { get; set; } = string.Empty;

    // Iraq pre-approval letter — received side (letter in hand; must be USED
    // within 60 days of issue per the visa rules).
    public string ApprovalLetterNumber { get; set; } = string.Empty;
    public DateTime? ApprovalLetterDate { get; set; }
    public DateTime? ApprovalLetterExpiry { get; set; }

    // Fees — government and service-provider, with paid flags.
    public decimal GovernmentFee { get; set; }
    public bool GovernmentFeePaid { get; set; }
    public decimal ServiceFee { get; set; }
    public bool ServiceFeePaid { get; set; }
    public string PaymentReference { get; set; } = string.Empty;

    // Decision outcome — recorded explicitly by the operator so it's separate
    // from the workflow Stage. The Approved/Rejected stages require this to
    // match (and require the relevant detail fields populated).
    // Values: "" / "Pending" / "Approved" / "Rejected".
    public string DecisionOutcome { get; set; } = string.Empty;

    // Issuance / decision fields (Approved => entries + stay; Rejected => reason).
    public string EntriesGranted { get; set; } = string.Empty;   // Single / Multiple / Unknown
    public int? StayDaysGranted { get; set; }                    // distinct from validity
    public string RefusalReason { get; set; } = string.Empty;

    // Appeal tracking for rejected applications.
    public bool AppealEligible { get; set; }
    public DateTime? AppealDeadline { get; set; }

    // Post-arrival / exit
    public string PortOfEntryUsed { get; set; } = string.Empty;
    public bool PostMobRegistrationDone { get; set; }
    public bool InCountryExtensionApplied { get; set; }
    public DateTime? ExtensionDate { get; set; }
    public bool ExitClearanceRequired { get; set; }

    // Free-text document checklist (one item per line).
    public string DocChecklistStatus { get; set; } = string.Empty;

    // Allowed activities per the Iraq visa rules — what the traveler will
    // actually be doing on this trip. Compliance audit relies on these.
    public bool ActivityHandsOnWork { get; set; }
    public bool ActivityClassroomTraining { get; set; }
    public bool ActivityOJT { get; set; }
    public bool ActivityProvideTraining { get; set; }
    public bool ActivityBusinessMeetings { get; set; }
    public bool ActivityTechnicalAdvice { get; set; }

    // Visa sticker number — distinct from the pre-approval letter number;
    // captured after the visa is issued / stamped in the passport.
    public string VisaStickerNumber { get; set; } = string.Empty;

    // Supporting-document flags. These are common Iraq application
    // requirements that frequently cause re-submission when missing.
    public bool PhotoProvided { get; set; }
    public bool PoliceClearanceProvided { get; set; }
    public bool MedicalClearanceProvided { get; set; }
    public bool InsuranceProvided { get; set; }
    public bool ReturnTicketProvided { get; set; }
    public bool AccommodationProofProvided { get; set; }
    public bool FinancialProofProvided { get; set; }
    public bool YellowFeverCertProvided { get; set; }

    public bool ApprovalLetterValid =>
        ApprovalLetterExpiry.HasValue
        && ApprovalLetterExpiry.Value.Date >= DateTime.UtcNow.Date;

    public int? ApprovalLetterDaysRemaining =>
        ApprovalLetterExpiry.HasValue
            ? (int)Math.Floor((ApprovalLetterExpiry.Value.Date - DateTime.UtcNow.Date).TotalDays)
            : (int?)null;

    public string StageDisplay => Stage switch
    {
        ApplicationStage.Planning => "Planning",
        ApplicationStage.DocumentGathering => "Gathering documents",
        ApplicationStage.ApprovalLetterRequested => "Approval letter requested",
        ApplicationStage.ApprovalLetterReceived => "Approval letter received",
        ApplicationStage.Submitted => "Submitted",
        ApplicationStage.Biometrics => "Biometrics",
        ApplicationStage.InterviewScheduled => "Interview scheduled",
        ApplicationStage.AwaitingDecision => "Awaiting decision",
        ApplicationStage.Approved => "Approved",
        ApplicationStage.Rejected => "Rejected",
        ApplicationStage.Cancelled => "Cancelled",
        ApplicationStage.Issued => "Issued",
        ApplicationStage.PostArrivalRegistration => "Post-arrival registration",
        ApplicationStage.Closed => "Closed",
        _ => Stage.ToString()
    };

    public int ProgressPercent => Stage switch
    {
        ApplicationStage.Planning => 5,
        ApplicationStage.DocumentGathering => 15,
        ApplicationStage.ApprovalLetterRequested => 25,
        ApplicationStage.ApprovalLetterReceived => 35,
        ApplicationStage.Submitted => 50,
        ApplicationStage.Biometrics => 60,
        ApplicationStage.InterviewScheduled => 70,
        ApplicationStage.AwaitingDecision => 80,
        ApplicationStage.Approved => 90,
        ApplicationStage.Issued => 100,
        ApplicationStage.PostArrivalRegistration => 100,
        ApplicationStage.Closed => 100,
        ApplicationStage.Rejected => 100,
        ApplicationStage.Cancelled => 100,
        _ => 0
    };

    public bool IsActive =>
        Stage != ApplicationStage.Issued
        && Stage != ApplicationStage.Rejected
        && Stage != ApplicationStage.Cancelled
        && Stage != ApplicationStage.Closed;

    public string DestinationFlagPath => Services.CountryFlags.ImagePath(DestinationCountry);
    public string DestinationDisplay => DestinationCountry;
}
