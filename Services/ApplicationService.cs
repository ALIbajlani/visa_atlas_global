using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class StageChangedEventArgs : EventArgs
{
    public ApplicationTracker Tracker { get; }
    public ApplicationStage OldStage { get; }
    public ApplicationStage NewStage { get; }
    public string ChangedBy { get; }
    public string Note { get; }

    public StageChangedEventArgs(ApplicationTracker tracker, ApplicationStage oldStage,
                                 ApplicationStage newStage, string changedBy, string note)
    {
        Tracker = tracker;
        OldStage = oldStage;
        NewStage = newStage;
        ChangedBy = changedBy;
        Note = note;
    }
}

public class IllegalTransitionException : InvalidOperationException
{
    public ApplicationStage From { get; }
    public ApplicationStage To { get; }
    public IllegalTransitionException(ApplicationStage from, ApplicationStage to)
        : base($"Illegal stage transition: {from} -> {to}.")
    {
        From = from;
        To = to;
    }
}

public class ComplianceBlockException : InvalidOperationException
{
    public List<string> Missing { get; }
    public ComplianceBlockException(List<string> missing)
        : base("Compliance gate blocked the transition: " + string.Join("; ", missing))
    {
        Missing = missing;
    }
}

/// <summary>
/// Single entry point for mutating ApplicationTracker rows. Wraps
/// PersonService persistence with:
///   * A stage-transition state machine that rejects illegal moves.
///   * A compliance gate that blocks moves to Submitted when required
///     supporting docs are missing.
///   * Append-only ApplicationHistory writes for every stage change.
///   * An OnStageChanged event so notification / audit / UI subscribers
///     can react without coupling to the persistence layer.
/// </summary>
public class ApplicationService
{
    private readonly DatabaseService _db;
    private readonly PersonService _people;

    public event EventHandler<StageChangedEventArgs>? OnStageChanged;

    public ApplicationService(DatabaseService db, PersonService people)
    {
        _db = db;
        _people = people;
    }

    // ----- State machine: valid forward transitions per stage. -----
    // Rejected / Cancelled / Closed are always reachable from any non-terminal stage.
    private static readonly Dictionary<ApplicationStage, HashSet<ApplicationStage>> AllowedNext = new()
    {
        [ApplicationStage.Planning] = new()
        {
            ApplicationStage.DocumentGathering, ApplicationStage.ApprovalLetterRequested,
            ApplicationStage.Submitted
        },
        [ApplicationStage.DocumentGathering] = new()
        {
            ApplicationStage.ApprovalLetterRequested, ApplicationStage.Submitted
        },
        [ApplicationStage.ApprovalLetterRequested] = new()
        {
            ApplicationStage.ApprovalLetterReceived, ApplicationStage.Submitted
        },
        [ApplicationStage.ApprovalLetterReceived] = new()
        {
            ApplicationStage.Submitted
        },
        [ApplicationStage.Submitted] = new()
        {
            ApplicationStage.Biometrics, ApplicationStage.InterviewScheduled,
            ApplicationStage.AwaitingDecision, ApplicationStage.Approved,
            ApplicationStage.Rejected
        },
        [ApplicationStage.Biometrics] = new()
        {
            ApplicationStage.InterviewScheduled, ApplicationStage.AwaitingDecision,
            ApplicationStage.Approved, ApplicationStage.Rejected
        },
        [ApplicationStage.InterviewScheduled] = new()
        {
            ApplicationStage.AwaitingDecision, ApplicationStage.Approved, ApplicationStage.Rejected
        },
        [ApplicationStage.AwaitingDecision] = new()
        {
            ApplicationStage.Approved, ApplicationStage.Rejected
        },
        [ApplicationStage.Approved] = new()
        {
            ApplicationStage.Issued
        },
        [ApplicationStage.Issued] = new()
        {
            ApplicationStage.PostArrivalRegistration, ApplicationStage.Closed
        },
        [ApplicationStage.PostArrivalRegistration] = new()
        {
            ApplicationStage.Closed
        },
        [ApplicationStage.Rejected] = new(),
        [ApplicationStage.Cancelled] = new(),
        [ApplicationStage.Closed] = new()
    };

    private static readonly HashSet<ApplicationStage> AlwaysReachable = new()
    {
        ApplicationStage.Cancelled
    };

    public bool CanTransition(ApplicationStage from, ApplicationStage to)
    {
        if (from == to) return true;                       // no-op save is fine
        if (AlwaysReachable.Contains(to)) return true;     // user can cancel from anywhere
        return AllowedNext.TryGetValue(from, out var nexts) && nexts.Contains(to);
    }

    /// <summary>
    /// Route-aware variant — applies Iraq route-specific constraints on top of
    /// the base state machine. VOA routes A/B/C don't need a pre-approval
    /// letter; routes D (e-Ordinary) and E (Work) require ApprovalLetterReceived
    /// to be reached before Submitted.
    /// </summary>
    public bool CanTransition(ApplicationTracker t, ApplicationStage to)
    {
        if (!CanTransition(t.Stage, to)) return false;
        var route = (t.RouteLetter ?? string.Empty).Trim().ToUpperInvariant();
        var voaRoute = route is "A" or "B" or "C";
        var sponsoredRoute = route is "D" or "E";
        // VOA routes: approval-letter stages are not part of their flow.
        if (voaRoute && (to == ApplicationStage.ApprovalLetterRequested
                       || to == ApplicationStage.ApprovalLetterReceived))
            return false;
        // Sponsored routes: cannot Submit until the letter is in hand (unless coming back to a fix-up state).
        if (sponsoredRoute
            && to == ApplicationStage.Submitted
            && t.Stage != ApplicationStage.ApprovalLetterReceived
            && t.Stage != ApplicationStage.Submitted
            && t.Stage != ApplicationStage.Biometrics
            && t.Stage != ApplicationStage.InterviewScheduled
            && t.Stage != ApplicationStage.AwaitingDecision)
            return false;
        return true;
    }

    public List<ApplicationStage> AllowedNextStages(ApplicationStage from)
    {
        var list = new List<ApplicationStage> { from };
        if (AllowedNext.TryGetValue(from, out var nexts))
            list.AddRange(nexts);
        foreach (var s in AlwaysReachable)
            if (!list.Contains(s)) list.Add(s);
        return list;
    }

    /// <summary>Route-aware variant — drops stages forbidden by the tracker's Iraq route.</summary>
    public List<ApplicationStage> AllowedNextStages(ApplicationTracker t)
    {
        return AllowedNextStages(t.Stage)
            .Where(s => s == t.Stage || CanTransition(t, s))
            .ToList();
    }

    // ----- Compliance gates: certain transitions require supporting docs. -----
    // Returns the list of MISSING items, or empty if the gate passes.
    public List<string> ComplianceCheck(ApplicationTracker t, ApplicationStage targetStage)
    {
        var missing = new List<string>();
        if (targetStage == ApplicationStage.Submitted)
        {
            if (!t.PhotoProvided) missing.Add("Passport photo (white background)");
            if (string.IsNullOrWhiteSpace(t.SponsorOnApplication))
                missing.Add("Sponsor on application");
            // Work / HighSkilled routes typically require medical + police clearance
            if (t.VisaCategory == VisaCategory.Work || t.VisaCategory == VisaCategory.HighSkilled)
            {
                if (!t.MedicalClearanceProvided) missing.Add("Medical clearance (Work/HighSkilled)");
                if (!t.PoliceClearanceProvided) missing.Add("Police clearance (Work/HighSkilled)");
            }
        }
        if (targetStage == ApplicationStage.Approved)
        {
            // Approved stage demands the matching outcome + granted-detail fields.
            if (!string.Equals(t.DecisionOutcome, "Approved", StringComparison.OrdinalIgnoreCase))
                missing.Add("Decision outcome = Approved");
            if (string.IsNullOrWhiteSpace(t.EntriesGranted))
                missing.Add("Entries granted (Single / Multiple)");
            if (!t.StayDaysGranted.HasValue || t.StayDaysGranted.Value <= 0)
                missing.Add("Stay days granted (> 0)");
        }
        if (targetStage == ApplicationStage.Rejected)
        {
            // Rejected stage demands the matching outcome + a refusal reason.
            if (!string.Equals(t.DecisionOutcome, "Rejected", StringComparison.OrdinalIgnoreCase))
                missing.Add("Decision outcome = Rejected");
            if (string.IsNullOrWhiteSpace(t.RefusalReason))
                missing.Add("Refusal reason");
        }
        if (targetStage == ApplicationStage.Issued)
        {
            if (string.IsNullOrWhiteSpace(t.VisaStickerNumber))
                missing.Add("Visa sticker / stamp number");
            // Issued implies Approved was reached — re-enforce the approved fields.
            if (string.IsNullOrWhiteSpace(t.EntriesGranted))
                missing.Add("Entries granted (carry from Approved)");
        }
        return missing;
    }

    // ----- Save / TransitionTo -----

    /// <summary>
    /// Persist all field changes AND apply a stage transition in one call.
    /// `desiredStage` is the value the UI is asking to set; this method validates
    /// it against the state machine + compliance gate. If `force` is true the
    /// compliance gate is bypassed (the caller has accepted the risk).
    /// </summary>
    public async Task SaveAsync(ApplicationTracker incoming, ApplicationStage desiredStage,
                                 bool isNew, string changedBy, string note = "",
                                 bool force = false, bool allowSkip = false)
    {
        if (isNew)
        {
            incoming.Stage = ApplicationStage.Planning;
            var id = await _people.AddApplicationAsync(incoming);
            incoming.Id = id;
            await WriteHistoryAsync(id, ApplicationStage.Planning, ApplicationStage.Planning, changedBy, "Created");
            return;
        }

        // Load the persisted row to determine the OLD stage.
        var current = (await _people.ListApplicationsAsync(incoming.PersonId))
            .FirstOrDefault(a => a.Id == incoming.Id);
        var oldStage = current?.Stage ?? incoming.Stage;

        List<string>? bypassedMissing = null;
        bool didSkip = false;
        bool offRoute = false;
        if (oldStage != desiredStage)
        {
            // The state machine is route-aware:
            //   * VOA routes A/B/C shouldn't enter letter stages (visa rule).
            //   * Sponsored routes D/E shouldn't Submit before letter received.
            // When the user explicitly clicks a timeline circle (allowSkip=true)
            // we honor the click intent — even a route-mismatched jump succeeds
            // and is recorded with an "[Off-route]" audit note so the deviation
            // is visible in the stage history.
            if (!CanTransition(incoming, desiredStage))
            {
                if (!allowSkip) throw new IllegalTransitionException(oldStage, desiredStage);
                didSkip = true;
                // Detect whether the route would normally forbid this stage so
                // we can annotate the audit trail.
                var route = (incoming.RouteLetter ?? string.Empty).Trim().ToUpperInvariant();
                var voaRoute = route is "A" or "B" or "C";
                if (voaRoute && (desiredStage == ApplicationStage.ApprovalLetterRequested
                              || desiredStage == ApplicationStage.ApprovalLetterReceived))
                    offRoute = true;
            }
            var missing = ComplianceCheck(incoming, desiredStage);
            if (missing.Count > 0)
            {
                if (!force) throw new ComplianceBlockException(missing);
                bypassedMissing = missing;
            }
        }

        incoming.Stage = desiredStage;

        // Transaction-commit guarantee:
        //   UpdateApplicationAsync runs a single UPDATE statement which SQLite
        //   auto-commits before this await returns. If the write fails (disk
        //   full, locked file, etc.) it throws and we never reach the history
        //   write or the OnStageChanged event. So a subscriber that fires a
        //   toast cannot announce a state change that didn't persist.
        await _people.UpdateApplicationAsync(incoming);

        if (oldStage != desiredStage)
        {
            // If the caller forced past compliance, prepend the missing items
            // to the audit note so the paper trail records the bypass clearly.
            var noteParts = new List<string>();
            if (didSkip) noteParts.Add($"[Direct jump] Skipped intermediate stages from {oldStage}");
            if (offRoute) noteParts.Add($"[Off-route] Letter stage on route '{incoming.RouteLetter}' (VOA routes normally skip the letter).");
            if (bypassedMissing is { Count: > 0 })
                noteParts.Add($"[Bypassed Compliance] Missing: {string.Join(", ", bypassedMissing)}.");
            if (!string.IsNullOrWhiteSpace(note)) noteParts.Add(note);
            var effectiveNote = string.Join("  ", noteParts);

            await WriteHistoryAsync(incoming.Id, oldStage, desiredStage, changedBy, effectiveNote);
            OnStageChanged?.Invoke(this,
                new StageChangedEventArgs(incoming, oldStage, desiredStage, changedBy, effectiveNote));
        }
    }

    // ----- Velocity / time-in-stage metrics -----

    /// <summary>
    /// Returns (time spent in the current stage so far, average historical
    /// time spent in this stage on this application). Either value can be null
    /// if there isn't enough history. The "current" duration is measured from
    /// the most recent entry into the stage to UtcNow.
    /// </summary>
    public async Task<(TimeSpan? InCurrentStage, TimeSpan? AverageForStage)>
        StageVelocityAsync(ApplicationTracker app)
    {
        var history = await ListHistoryAsync(app.Id);
        if (history.Count == 0) return (null, null);

        // Last time we entered the current stage (ToStage == app.Stage).
        var lastEnter = history.Where(h => h.ToStage == app.Stage)
                               .OrderByDescending(h => h.ChangedAt)
                               .FirstOrDefault();
        TimeSpan? inCurrent = lastEnter != null
            ? DateTime.UtcNow - lastEnter.ChangedAt
            : (TimeSpan?)null;

        // Average dwell time historically: for each entry into this stage that was
        // followed by a different ToStage, dwell = next.ChangedAt - this.ChangedAt.
        var entries = history.Where(h => h.ToStage == app.Stage).ToList();
        var dwells = new List<TimeSpan>();
        foreach (var e in entries)
        {
            var next = history
                .Where(h => h.ChangedAt > e.ChangedAt && h.ToStage != app.Stage)
                .OrderBy(h => h.ChangedAt)
                .FirstOrDefault();
            if (next != null) dwells.Add(next.ChangedAt - e.ChangedAt);
        }
        TimeSpan? avg = dwells.Count > 0
            ? TimeSpan.FromTicks((long)dwells.Average(d => d.Ticks))
            : (TimeSpan?)null;

        return (inCurrent, avg);
    }

    // ----- Auto-expire sweep -----

    /// <summary>
    /// Moves any application that has been sitting in Planning for &gt; staleAfterDays
    /// (default 180) to Cancelled. Writes an audit history row with note
    /// "[Auto-expire] Sat in Planning > N days." Idempotent; safe to call on
    /// every app start.
    /// Returns the number of applications expired.
    /// </summary>
    public async Task<int> AutoExpireStalePlanningAsync(int staleAfterDays = 180)
    {
        var apps = await _people.ListApplicationsAsync();
        int expired = 0;
        foreach (var a in apps)
        {
            if (a.Stage != ApplicationStage.Planning) continue;
            var sinceCreate = (DateTime.UtcNow - a.CreatedAt).TotalDays;
            if (sinceCreate <= staleAfterDays) continue;
            // Force-bypass compliance (we're expiring stale rows, not approving them)
            try
            {
                await SaveAsync(a, ApplicationStage.Cancelled, isNew: false,
                                changedBy: "system",
                                note: $"[Auto-expire] Sat in Planning > {staleAfterDays} days.",
                                force: true);
                expired++;
            }
            catch
            {
                // best-effort; one bad row shouldn't kill the sweep
            }
        }
        return expired;
    }

    // ----- History persistence -----

    public async Task WriteHistoryAsync(int applicationId, ApplicationStage from,
                                         ApplicationStage to, string changedBy, string note)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ApplicationHistory (ApplicationId, FromStage, ToStage, ChangedAt, ChangedBy, Note)
            VALUES ($id, $from, $to, $at, $by, $note);
        """;
        cmd.Parameters.AddWithValue("$id", applicationId);
        cmd.Parameters.AddWithValue("$from", (int)from);
        cmd.Parameters.AddWithValue("$to", (int)to);
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$by", changedBy ?? string.Empty);
        cmd.Parameters.AddWithValue("$note", note ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<ApplicationHistory>> ListHistoryAsync(int applicationId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, ApplicationId, FromStage, ToStage, ChangedAt, ChangedBy, Note
            FROM ApplicationHistory WHERE ApplicationId = $id ORDER BY ChangedAt ASC;
        """;
        cmd.Parameters.AddWithValue("$id", applicationId);
        var list = new List<ApplicationHistory>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            // Parse the stored ISO 8601 with AssumeUniversal + AdjustToUniversal
            // so the resulting DateTime is in UTC. Otherwise the default parse
            // converts "...Z" to local time but with Kind=Local, which breaks
            // subtractions against DateTime.UtcNow (you get a negative span).
            DateTime changedAt = DateTime.UtcNow;
            if (!r.IsDBNull(4))
            {
                var s = r.GetString(4);
                if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal
                            | System.Globalization.DateTimeStyles.AdjustToUniversal,
                        out var dt))
                    changedAt = dt;
            }
            list.Add(new ApplicationHistory
            {
                Id = r.GetInt32(0),
                ApplicationId = r.GetInt32(1),
                FromStage = (ApplicationStage)r.GetInt32(2),
                ToStage = (ApplicationStage)r.GetInt32(3),
                ChangedAt = changedAt,
                ChangedBy = r.IsDBNull(5) ? string.Empty : r.GetString(5),
                Note = r.IsDBNull(6) ? string.Empty : r.GetString(6),
            });
        }
        return list;
    }
}
