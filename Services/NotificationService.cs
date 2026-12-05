using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class NotificationService
{
    private readonly PersonService _persons;
    private readonly ComplianceService _compliance;
    private readonly DatabaseService _db;

    public NotificationService(PersonService persons, ComplianceService compliance, DatabaseService db)
    {
        _persons = persons;
        _compliance = compliance;
        _db = db;
    }

    /// <summary>
    /// Build the list of in-app alerts based on persons, applications, and travel logs.
    /// </summary>
    /// <summary>
    /// Deterministic key for an alert so it can be muted by the user.
    /// </summary>
    public static string KeyFor(Alert a)
    {
        var due = a.DueDate?.ToString("yyyyMMdd") ?? "noduedate";
        return $"{a.Kind}:{a.PersonName}:{a.Title}:{due}";
    }

    public async Task<List<Alert>> BuildAlertsAsync()
    {
        var alerts = new List<Alert>();
        var people = await _persons.ListPersonsAsync();
        var apps = await _persons.ListApplicationsAsync();
        var muted = await _persons.ListActiveMutedAlertsAsync();

        foreach (var p in people)
        {
            // Passport expiry
            if (p.PassportExpiry is DateTime exp)
            {
                var d = (int)Math.Floor((exp.Date - DateTime.UtcNow.Date).TotalDays);
                if (d < 0)
                {
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.PassportExpiry,
                        Severity = AlertSeverity.Critical,
                        PersonName = p.FullName,
                        Title = $"{p.FullName}'s passport EXPIRED",
                        Message = $"Expired on {exp:yyyy-MM-dd}. Many destinations require 6+ months validity.",
                        DueDate = exp
                    });
                }
                else if (d <= 30)
                {
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.PassportExpiry,
                        Severity = AlertSeverity.Critical,
                        PersonName = p.FullName,
                        Title = $"{p.FullName}'s passport expires in {d} day(s)",
                        Message = "Renew immediately — most countries require 3-6 months validity at entry.",
                        DueDate = exp
                    });
                }
                else if (d <= 180)
                {
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.PassportExpiry,
                        Severity = AlertSeverity.Warning,
                        PersonName = p.FullName,
                        Title = $"{p.FullName}'s passport expires in {d} days",
                        Message = "Below the 6-month rule for many destinations. Plan renewal.",
                        DueDate = exp
                    });
                }
            }

            // Schengen overstay risk for this person
            var logs = await _persons.ListTravelLogsAsync(p.Id);
            var schengen = _compliance.SchengenReport(logs);
            if (schengen.DaysUsed > 0)
            {
                if (schengen.IsBreach)
                {
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.StayLimit,
                        Severity = AlertSeverity.Critical,
                        PersonName = p.FullName,
                        Title = $"Schengen overstay — {p.FullName}",
                        Message = schengen.Verdict
                    });
                }
                else if (schengen.DaysRemaining < 14)
                {
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.StayLimit,
                        Severity = AlertSeverity.Warning,
                        PersonName = p.FullName,
                        Title = $"Schengen 90/180 — {schengen.DaysRemaining} day(s) left",
                        Message = schengen.MustExitBy.HasValue
                            ? $"Must exit by {schengen.MustExitBy:yyyy-MM-dd}."
                            : schengen.Verdict
                    });
                }
            }
        }

        // Application deadlines
        foreach (var a in apps.Where(x => x.IsActive))
        {
            if (a.AppointmentDate is DateTime appt)
            {
                var d = (int)Math.Floor((appt.Date - DateTime.UtcNow.Date).TotalDays);
                if (d >= 0 && d <= 14)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = d <= 3 ? AlertSeverity.Critical : AlertSeverity.Warning,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Appointment in {d} day(s) — {a.DestinationCountry} {a.VisaCategory}",
                        Message = $"Reference: {a.ReferenceNumber}. {a.Notes}",
                        DueDate = appt
                    });
                }
            }
            if (a.PlannedTravelDate is DateTime travel
                && a.Stage is ApplicationStage.Planning or ApplicationStage.DocumentGathering)
            {
                var d = (int)Math.Floor((travel.Date - DateTime.UtcNow.Date).TotalDays);
                if (d >= 0 && d < 30)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = AlertSeverity.Warning,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Travel in {d} day(s) — application still in '{a.StageDisplay}'",
                        Message = $"{a.DestinationCountry} ({a.VisaCategory}) — apply ASAP.",
                        DueDate = travel
                    });
                }
            }
            if (a.VisaExpiryDate is DateTime ve)
            {
                var d = (int)Math.Floor((ve.Date - DateTime.UtcNow.Date).TotalDays);
                if (d >= 0 && d <= 60)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.VisaExpiry,
                        Severity = d <= 14 ? AlertSeverity.Critical : AlertSeverity.Warning,
                        PersonName = p?.FullName ?? "—",
                        Title = $"{a.DestinationCountry} {a.VisaCategory} visa expires in {d} day(s)",
                        Message = $"Plan exit or extension. Ref {a.ReferenceNumber}",
                        DueDate = ve
                    });
                }
            }

            // Iraq approval-letter window watcher (must be used within ~60 days)
            if (a.ApprovalLetterExpiry is DateTime alExp)
            {
                var d = (int)Math.Floor((alExp.Date - DateTime.UtcNow.Date).TotalDays);
                if (d < 0)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = AlertSeverity.Critical,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Approval letter EXPIRED — {p?.FullName}",
                        Message = $"Iraq pre-approval letter {a.ApprovalLetterNumber} for {a.DestinationCountry} {a.VisaCategory} expired on {alExp:yyyy-MM-dd}. A new letter is required.",
                        DueDate = alExp
                    });
                }
                else if (d <= 7)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = AlertSeverity.Critical,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Approval letter expires in {d} day(s) — {p?.FullName}",
                        Message = $"Iraq pre-approval letter {a.ApprovalLetterNumber} must be used to enter Iraq by {alExp:yyyy-MM-dd} or it lapses.",
                        DueDate = alExp
                    });
                }
            }

            // Post-arrival registration watcher: only fires once the traveler
            // has actually entered the country (PortOfEntryUsed set) and the
            // registration box is still unchecked 3+ days later. Without the
            // port-of-entry guard we'd nag people who haven't traveled yet.
            if (a.Stage == ApplicationStage.Issued
                && !string.IsNullOrWhiteSpace(a.PortOfEntryUsed)
                && a.IssuedDate is DateTime issuedOn
                && !a.PostMobRegistrationDone)
            {
                var arrivalProxy = a.PlannedTravelDate ?? issuedOn;
                var sinceArrival = (int)Math.Floor((DateTime.UtcNow.Date - arrivalProxy.Date).TotalDays);
                if (sinceArrival >= 3)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = sinceArrival >= 10 ? AlertSeverity.Critical : AlertSeverity.Warning,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Post-arrival registration overdue — {p?.FullName}",
                        Message = $"{sinceArrival} day(s) since arrival; sponsor registration with Iraq Immigration is still pending for {a.DestinationCountry} {a.VisaCategory}.",
                        DueDate = arrivalProxy.AddDays(3)
                    });
                }
            }

            // Compliance risk: Submitted but core supporting docs missing.
            if (a.Stage == ApplicationStage.Submitted)
            {
                var missing = new List<string>();
                if (!a.PhotoProvided) missing.Add("photo");
                if (!a.InsuranceProvided) missing.Add("insurance");
                if ((a.VisaCategory == VisaCategory.Work || a.VisaCategory == VisaCategory.HighSkilled)
                    && !a.MedicalClearanceProvided)
                    missing.Add("medical clearance");
                // Free-text checklist scan: catches items the operator marked
                // as "Missing", "TBD", or "Pending" even if every boolean is ticked.
                if (!string.IsNullOrWhiteSpace(a.DocChecklistStatus))
                {
                    foreach (var line in a.DocChecklistStatus.Split('\n', '\r'))
                    {
                        var lower = line.ToLowerInvariant();
                        if (lower.Contains("missing") || lower.Contains("tbd")
                            || lower.Contains("pending") || lower.Contains("not received"))
                        {
                            missing.Add(line.Trim());
                            break; // one summary line is enough; don't spam
                        }
                    }
                }
                if (missing.Count > 0)
                {
                    var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                    alerts.Add(new Alert
                    {
                        Kind = AlertKind.ApplicationDeadline,
                        Severity = AlertSeverity.Warning,
                        PersonName = p?.FullName ?? "—",
                        Title = $"Compliance risk — {a.DestinationCountry} {a.VisaCategory}",
                        Message = $"Submitted without: {string.Join(", ", missing)}. Likely to come back as RFE / refusal.",
                    });
                }
            }

            // Partial approval: Work / HighSkilled visa issued as Single-entry —
            // these routes typically need Multiple, so flag for review.
            if (a.Stage is ApplicationStage.Approved or ApplicationStage.Issued
                && string.Equals(a.EntriesGranted, "Single", StringComparison.OrdinalIgnoreCase)
                && (a.VisaCategory == VisaCategory.Work
                    || a.VisaCategory == VisaCategory.HighSkilled
                    || a.VisaCategory == VisaCategory.Residency))
            {
                var p = people.FirstOrDefault(x => x.Id == a.PersonId);
                alerts.Add(new Alert
                {
                    Kind = AlertKind.ApplicationDeadline,
                    Severity = AlertSeverity.Warning,
                    PersonName = p?.FullName ?? "—",
                    Title = $"Review decision — Single entry on {a.VisaCategory}",
                    Message = $"{a.DestinationCountry} {a.VisaCategory} was issued as Single-entry. {a.VisaCategory} routes usually need Multiple — confirm this matches the application or request a correction."
                });
            }
        }

        // Drop muted alerts before sort.
        if (muted.Count > 0)
            alerts = alerts.Where(a => !muted.Contains(KeyFor(a))).ToList();

        // Sort: critical → warning → info, then by due date
        return alerts
            .OrderByDescending(a => a.Severity)
            .ThenBy(a => a.DueDate ?? DateTime.MaxValue)
            .ToList();
    }

    /// <summary>
    /// Best-effort Windows toast notification. Silently swallows errors so we don't
    /// crash on machines where unpackaged notifications aren't registered.
    /// </summary>
    public void TryShowToast(string title, string body)
    {
        if (AppSettings.Get("NotificationsEnabled") == "false") return;
        try
        {
            var mgr = Microsoft.Windows.AppNotifications.AppNotificationManager.Default;
            var xml = $"""
                <toast><visual><binding template="ToastGeneric">
                    <text>{System.Security.SecurityElement.Escape(title)}</text>
                    <text>{System.Security.SecurityElement.Escape(body)}</text>
                </binding></visual></toast>
                """;
            var notif = new Microsoft.Windows.AppNotifications.AppNotification(xml);
            mgr.Show(notif);
        }
        catch
        {
            // unregistered or unsupported — fail silently
        }
    }

    public void RegisterIfNeeded()
    {
        try
        {
            Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Register();
        }
        catch { /* best effort */ }
    }
}
