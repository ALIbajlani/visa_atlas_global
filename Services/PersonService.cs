using Microsoft.Data.Sqlite;
using VisaAtlas.Models;

namespace VisaAtlas.Services;

public class PersonService
{
    private readonly DatabaseService _db;

    public PersonService(DatabaseService db) { _db = db; }

    // ---------- Persons ----------

    public async Task<int> AddPersonAsync(Person p)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Persons
                (FullName, PassportNumber, Nationality, PassportIssued, PassportExpiry,
                 DateOfBirth, Notes, DocumentVaultPath, CreatedAt,
                 Sex, PlaceOfBirth, MaritalStatus,
                 PassportIssuePlace, PassportBlankPages,
                 EmailAddress, PhoneNumber, HomeAddress, CityOfResidence, CountryOfResidence,
                 Profession, EmployerName, SponsorInIraq, IntendedVisaCategory, PurposeOfVisit,
                 DestinationSite,
                 PlannedTravelStart, PlannedDurationDays,
                 HasIsraeliStamp, TravelingToKurdistan, PriorIraqVisa,
                 FatherName, MotherName, Religion, OtherNationalities,
                 AddressInIraq, InviterName, InviterPhone, ArrivalPortOfEntry,
                 EmergencyContactName, EmergencyContactPhone,
                 PreviousIraqVisitDates, MeansOfSupport)
            VALUES ($name, $pn, $nat, $iss, $exp, $dob, $notes, $vault, $created,
                    $sex, $pob, $marital,
                    $passIssPlace, $blankPages,
                    $email, $phone, $home, $city, $resCountry,
                    $prof, $employer, $sponsor, $intendedCat, $purpose,
                    $destSite,
                    $travelStart, $durDays,
                    $isr, $krg, $prior,
                    $father, $mother, $religion, $otherNats,
                    $addrIq, $invName, $invPhone, $port,
                    $emergName, $emergPhone,
                    $prevVisits, $support);
            SELECT last_insert_rowid();
        """;
        BindPerson(cmd, p);
        cmd.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task UpdatePersonAsync(Person p)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Persons SET
                FullName = $name,
                PassportNumber = $pn,
                Nationality = $nat,
                PassportIssued = $iss,
                PassportExpiry = $exp,
                DateOfBirth = $dob,
                Notes = $notes,
                DocumentVaultPath = $vault,
                Sex = $sex,
                PlaceOfBirth = $pob,
                MaritalStatus = $marital,
                PassportIssuePlace = $passIssPlace,
                PassportBlankPages = $blankPages,
                EmailAddress = $email,
                PhoneNumber = $phone,
                HomeAddress = $home,
                CityOfResidence = $city,
                CountryOfResidence = $resCountry,
                Profession = $prof,
                EmployerName = $employer,
                SponsorInIraq = $sponsor,
                IntendedVisaCategory = $intendedCat,
                PurposeOfVisit = $purpose,
                DestinationSite = $destSite,
                PlannedTravelStart = $travelStart,
                PlannedDurationDays = $durDays,
                HasIsraeliStamp = $isr,
                TravelingToKurdistan = $krg,
                PriorIraqVisa = $prior,
                FatherName = $father,
                MotherName = $mother,
                Religion = $religion,
                OtherNationalities = $otherNats,
                AddressInIraq = $addrIq,
                InviterName = $invName,
                InviterPhone = $invPhone,
                ArrivalPortOfEntry = $port,
                EmergencyContactName = $emergName,
                EmergencyContactPhone = $emergPhone,
                PreviousIraqVisitDates = $prevVisits,
                MeansOfSupport = $support
            WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", p.Id);
        BindPerson(cmd, p);
        await cmd.ExecuteNonQueryAsync();
    }

    private static void BindPerson(SqliteCommand cmd, Person p)
    {
        cmd.Parameters.AddWithValue("$name", p.FullName);
        cmd.Parameters.AddWithValue("$pn", p.PassportNumber);
        cmd.Parameters.AddWithValue("$nat", p.Nationality);
        cmd.Parameters.AddWithValue("$iss", DateOrNull(p.PassportIssued));
        cmd.Parameters.AddWithValue("$exp", DateOrNull(p.PassportExpiry));
        cmd.Parameters.AddWithValue("$dob", DateOrNull(p.DateOfBirth));
        cmd.Parameters.AddWithValue("$notes", p.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$vault", p.DocumentVaultPath ?? string.Empty);
        cmd.Parameters.AddWithValue("$sex", p.Sex ?? string.Empty);
        cmd.Parameters.AddWithValue("$pob", p.PlaceOfBirth ?? string.Empty);
        cmd.Parameters.AddWithValue("$marital", p.MaritalStatus ?? string.Empty);
        cmd.Parameters.AddWithValue("$passIssPlace", p.PassportIssuePlace ?? string.Empty);
        cmd.Parameters.AddWithValue("$blankPages", (object?)p.PassportBlankPages ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$email", p.EmailAddress ?? string.Empty);
        cmd.Parameters.AddWithValue("$phone", p.PhoneNumber ?? string.Empty);
        cmd.Parameters.AddWithValue("$home", p.HomeAddress ?? string.Empty);
        cmd.Parameters.AddWithValue("$city", p.CityOfResidence ?? string.Empty);
        cmd.Parameters.AddWithValue("$resCountry", p.CountryOfResidence ?? string.Empty);
        cmd.Parameters.AddWithValue("$prof", p.Profession ?? string.Empty);
        cmd.Parameters.AddWithValue("$employer", p.EmployerName ?? string.Empty);
        cmd.Parameters.AddWithValue("$sponsor", p.SponsorInIraq ?? string.Empty);
        cmd.Parameters.AddWithValue("$intendedCat",
            p.IntendedVisaCategory.HasValue ? (object)(int)p.IntendedVisaCategory.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$purpose", p.PurposeOfVisit ?? string.Empty);
        cmd.Parameters.AddWithValue("$destSite", p.DestinationSite ?? string.Empty);
        cmd.Parameters.AddWithValue("$travelStart", DateOrNull(p.PlannedTravelStart));
        cmd.Parameters.AddWithValue("$durDays", (object?)p.PlannedDurationDays ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$isr", p.HasIsraeliStamp ? 1 : 0);
        cmd.Parameters.AddWithValue("$krg", p.TravelingToKurdistan ? 1 : 0);
        cmd.Parameters.AddWithValue("$prior", p.PriorIraqVisa ? 1 : 0);
        cmd.Parameters.AddWithValue("$father", p.FatherName ?? string.Empty);
        cmd.Parameters.AddWithValue("$mother", p.MotherName ?? string.Empty);
        cmd.Parameters.AddWithValue("$religion", p.Religion ?? string.Empty);
        cmd.Parameters.AddWithValue("$otherNats", p.OtherNationalities ?? string.Empty);
        cmd.Parameters.AddWithValue("$addrIq", p.AddressInIraq ?? string.Empty);
        cmd.Parameters.AddWithValue("$invName", p.InviterName ?? string.Empty);
        cmd.Parameters.AddWithValue("$invPhone", p.InviterPhone ?? string.Empty);
        cmd.Parameters.AddWithValue("$port", p.ArrivalPortOfEntry ?? string.Empty);
        cmd.Parameters.AddWithValue("$emergName", p.EmergencyContactName ?? string.Empty);
        cmd.Parameters.AddWithValue("$emergPhone", p.EmergencyContactPhone ?? string.Empty);
        cmd.Parameters.AddWithValue("$prevVisits", p.PreviousIraqVisitDates ?? string.Empty);
        cmd.Parameters.AddWithValue("$support", p.MeansOfSupport ?? string.Empty);
    }

    public async Task DeletePersonAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM TravelLogs WHERE PersonId = $id;
            DELETE FROM ApplicationTrackers WHERE PersonId = $id;
            DELETE FROM Persons WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Person>> ListPersonsAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, PassportNumber, Nationality,
                   PassportIssued, PassportExpiry, DateOfBirth,
                   Notes, DocumentVaultPath, CreatedAt,
                   Sex, PlaceOfBirth, MaritalStatus,
                   PassportIssuePlace, PassportBlankPages,
                   EmailAddress, PhoneNumber, HomeAddress, CityOfResidence, CountryOfResidence,
                   Profession, EmployerName, SponsorInIraq, IntendedVisaCategory, PurposeOfVisit,
                   DestinationSite,
                   PlannedTravelStart, PlannedDurationDays,
                   HasIsraeliStamp, TravelingToKurdistan, PriorIraqVisa,
                   FatherName, MotherName, Religion, OtherNationalities,
                   AddressInIraq, InviterName, InviterPhone, ArrivalPortOfEntry,
                   EmergencyContactName, EmergencyContactPhone,
                   PreviousIraqVisitDates, MeansOfSupport
            FROM Persons ORDER BY FullName
        """;
        var list = new List<Person>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new Person
            {
                Id = r.GetInt32(0),
                FullName = r.GetString(1),
                PassportNumber = r.GetString(2),
                Nationality = r.GetString(3),
                PassportIssued = ParseNullableDate(r, 4),
                PassportExpiry = ParseNullableDate(r, 5),
                DateOfBirth = ParseNullableDate(r, 6),
                Notes = r.GetString(7),
                DocumentVaultPath = r.GetString(8),
                CreatedAt = DateTime.TryParse(r.GetString(9), out var dt) ? dt : DateTime.UtcNow,
                Sex = r.IsDBNull(10) ? string.Empty : r.GetString(10),
                PlaceOfBirth = r.IsDBNull(11) ? string.Empty : r.GetString(11),
                MaritalStatus = r.IsDBNull(12) ? string.Empty : r.GetString(12),
                PassportIssuePlace = r.IsDBNull(13) ? string.Empty : r.GetString(13),
                PassportBlankPages = r.IsDBNull(14) ? (int?)null : r.GetInt32(14),
                EmailAddress = r.IsDBNull(15) ? string.Empty : r.GetString(15),
                PhoneNumber = r.IsDBNull(16) ? string.Empty : r.GetString(16),
                HomeAddress = r.IsDBNull(17) ? string.Empty : r.GetString(17),
                CityOfResidence = r.IsDBNull(18) ? string.Empty : r.GetString(18),
                CountryOfResidence = r.IsDBNull(19) ? string.Empty : r.GetString(19),
                Profession = r.IsDBNull(20) ? string.Empty : r.GetString(20),
                EmployerName = r.IsDBNull(21) ? string.Empty : r.GetString(21),
                SponsorInIraq = r.IsDBNull(22) ? string.Empty : r.GetString(22),
                IntendedVisaCategory = r.IsDBNull(23) ? (VisaCategory?)null : (VisaCategory)r.GetInt32(23),
                PurposeOfVisit = r.IsDBNull(24) ? string.Empty : r.GetString(24),
                DestinationSite = r.IsDBNull(25) ? string.Empty : r.GetString(25),
                PlannedTravelStart = ParseNullableDate(r, 26),
                PlannedDurationDays = r.IsDBNull(27) ? (int?)null : r.GetInt32(27),
                HasIsraeliStamp = !r.IsDBNull(28) && r.GetInt32(28) == 1,
                TravelingToKurdistan = !r.IsDBNull(29) && r.GetInt32(29) == 1,
                PriorIraqVisa = !r.IsDBNull(30) && r.GetInt32(30) == 1,
                FatherName = r.IsDBNull(31) ? string.Empty : r.GetString(31),
                MotherName = r.IsDBNull(32) ? string.Empty : r.GetString(32),
                Religion = r.IsDBNull(33) ? string.Empty : r.GetString(33),
                OtherNationalities = r.IsDBNull(34) ? string.Empty : r.GetString(34),
                AddressInIraq = r.IsDBNull(35) ? string.Empty : r.GetString(35),
                InviterName = r.IsDBNull(36) ? string.Empty : r.GetString(36),
                InviterPhone = r.IsDBNull(37) ? string.Empty : r.GetString(37),
                ArrivalPortOfEntry = r.IsDBNull(38) ? string.Empty : r.GetString(38),
                EmergencyContactName = r.IsDBNull(39) ? string.Empty : r.GetString(39),
                EmergencyContactPhone = r.IsDBNull(40) ? string.Empty : r.GetString(40),
                PreviousIraqVisitDates = r.IsDBNull(41) ? string.Empty : r.GetString(41),
                MeansOfSupport = r.IsDBNull(42) ? string.Empty : r.GetString(42)
            });
        }
        return list;
    }

    // ---------- Travel logs ----------

    public async Task<int> AddTravelLogAsync(TravelLog t)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO TravelLogs (PersonId, DestinationCountry, EntryDate, ExitDate,
                                    VisaType, VisaReference, Notes,
                                    ApplicationTrackerId, EntryPort, ExitPort)
            VALUES ($pid, $dest, $entry, $exit, $vt, $vref, $notes,
                    $atid, $eport, $xport);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$pid", t.PersonId);
        cmd.Parameters.AddWithValue("$dest", t.DestinationCountry);
        cmd.Parameters.AddWithValue("$entry", t.EntryDate.ToString("o"));
        cmd.Parameters.AddWithValue("$exit", DateOrNull(t.ExitDate));
        cmd.Parameters.AddWithValue("$vt", (int)t.VisaType);
        cmd.Parameters.AddWithValue("$vref", t.VisaReference);
        cmd.Parameters.AddWithValue("$notes", t.Notes);
        cmd.Parameters.AddWithValue("$atid", (object?)t.ApplicationTrackerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$eport", t.EntryPort ?? string.Empty);
        cmd.Parameters.AddWithValue("$xport", t.ExitPort ?? string.Empty);
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task UpdateTravelLogAsync(TravelLog t)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE TravelLogs SET
                DestinationCountry = $dest,
                EntryDate = $entry,
                ExitDate = $exit,
                VisaType = $vt,
                VisaReference = $vref,
                Notes = $notes,
                ApplicationTrackerId = $atid,
                EntryPort = $eport,
                ExitPort = $xport
            WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", t.Id);
        cmd.Parameters.AddWithValue("$dest", t.DestinationCountry);
        cmd.Parameters.AddWithValue("$entry", t.EntryDate.ToString("o"));
        cmd.Parameters.AddWithValue("$exit", DateOrNull(t.ExitDate));
        cmd.Parameters.AddWithValue("$vt", (int)t.VisaType);
        cmd.Parameters.AddWithValue("$vref", t.VisaReference);
        cmd.Parameters.AddWithValue("$notes", t.Notes);
        cmd.Parameters.AddWithValue("$atid", (object?)t.ApplicationTrackerId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$eport", t.EntryPort ?? string.Empty);
        cmd.Parameters.AddWithValue("$xport", t.ExitPort ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteTravelLogAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM TravelLogs WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<TravelLog>> ListTravelLogsAsync(int personId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PersonId, DestinationCountry, EntryDate, ExitDate,
                   VisaType, VisaReference, Notes,
                   ApplicationTrackerId, EntryPort, ExitPort
            FROM TravelLogs WHERE PersonId = $pid ORDER BY EntryDate DESC
        """;
        cmd.Parameters.AddWithValue("$pid", personId);
        return await ReadTravelLogsAsync(cmd);
    }

    public async Task<List<TravelLog>> ListAllTravelLogsAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PersonId, DestinationCountry, EntryDate, ExitDate,
                   VisaType, VisaReference, Notes,
                   ApplicationTrackerId, EntryPort, ExitPort
            FROM TravelLogs ORDER BY EntryDate DESC
        """;
        return await ReadTravelLogsAsync(cmd);
    }

    private static async Task<List<TravelLog>> ReadTravelLogsAsync(SqliteCommand cmd)
    {
        var list = new List<TravelLog>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new TravelLog
            {
                Id = r.GetInt32(0),
                PersonId = r.GetInt32(1),
                DestinationCountry = r.GetString(2),
                EntryDate = DateTime.Parse(r.GetString(3)),
                ExitDate = ParseNullableDate(r, 4),
                VisaType = (VisaCategory)r.GetInt32(5),
                VisaReference = r.GetString(6),
                Notes = r.GetString(7),
                ApplicationTrackerId = r.IsDBNull(8) ? null : r.GetInt32(8),
                EntryPort = r.IsDBNull(9) ? string.Empty : r.GetString(9),
                ExitPort = r.IsDBNull(10) ? string.Empty : r.GetString(10),
            });
        }
        return list;
    }

    // ---------- Application trackers ----------

    public async Task<int> AddApplicationAsync(ApplicationTracker t)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ApplicationTrackers
                (PersonId, DestinationCountry, VisaCategory, Stage,
                 PlannedTravelDate, AppointmentDate, SubmittedDate, DecisionDate,
                 IssuedDate, VisaExpiryDate, ReferenceNumber, Notes,
                 CreatedAt, UpdatedAt,
                 RouteLetter, ApplicationChannel, ApplicationPortalUrl, SponsorOnApplication,
                 ApprovalLetterNumber, ApprovalLetterDate, ApprovalLetterExpiry,
                 ApprovalLetterRequestDate, ApprovalLetterRequestRef,
                 DecisionOutcome, AppealEligible, AppealDeadline,
                 GovernmentFee, GovernmentFeePaid, ServiceFee, ServiceFeePaid, PaymentReference,
                 EntriesGranted, StayDaysGranted, RefusalReason,
                 PortOfEntryUsed, PostMobRegistrationDone,
                 InCountryExtensionApplied, ExtensionDate, ExitClearanceRequired,
                 DocChecklistStatus,
                 ActivityHandsOnWork, ActivityClassroomTraining, ActivityOJT,
                 ActivityProvideTraining, ActivityBusinessMeetings, ActivityTechnicalAdvice,
                 VisaStickerNumber,
                 PhotoProvided, PoliceClearanceProvided, MedicalClearanceProvided,
                 InsuranceProvided, ReturnTicketProvided, AccommodationProofProvided,
                 FinancialProofProvided, YellowFeverCertProvided)
            VALUES ($pid, $dest, $cat, $st,
                    $plan, $appt, $sub, $dec,
                    $iss, $exp, $ref, $notes,
                    $cr, $up,
                    $route, $channel, $portal, $sponsorApp,
                    $alNumber, $alDate, $alExpiry,
                    $alReqDate, $alReqRef,
                    $decOutcome, $appealOk, $appealDue,
                    $govFee, $govPaid, $svcFee, $svcPaid, $payRef,
                    $entries, $stayDays, $refusal,
                    $portUsed, $postMob,
                    $extApplied, $extDate, $exitClr,
                    $docStatus,
                    $aHands, $aClass, $aOjt,
                    $aProv, $aMeet, $aTech,
                    $stickerNo,
                    $photoOk, $policeOk, $medOk,
                    $insOk, $retTicket, $accomOk,
                    $finOk, $yellowOk);
            SELECT last_insert_rowid();
        """;
        BindApp(cmd, t);
        cmd.Parameters.AddWithValue("$cr", DateTime.UtcNow.ToString("o"));
        cmd.Parameters.AddWithValue("$up", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task UpdateApplicationAsync(ApplicationTracker t)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ApplicationTrackers SET
                DestinationCountry = $dest,
                VisaCategory = $cat,
                Stage = $st,
                PlannedTravelDate = $plan,
                AppointmentDate = $appt,
                SubmittedDate = $sub,
                DecisionDate = $dec,
                IssuedDate = $iss,
                VisaExpiryDate = $exp,
                ReferenceNumber = $ref,
                Notes = $notes,
                UpdatedAt = $up,
                RouteLetter = $route,
                ApplicationChannel = $channel,
                ApplicationPortalUrl = $portal,
                SponsorOnApplication = $sponsorApp,
                ApprovalLetterNumber = $alNumber,
                ApprovalLetterDate = $alDate,
                ApprovalLetterExpiry = $alExpiry,
                ApprovalLetterRequestDate = $alReqDate,
                ApprovalLetterRequestRef = $alReqRef,
                DecisionOutcome = $decOutcome,
                AppealEligible = $appealOk,
                AppealDeadline = $appealDue,
                GovernmentFee = $govFee,
                GovernmentFeePaid = $govPaid,
                ServiceFee = $svcFee,
                ServiceFeePaid = $svcPaid,
                PaymentReference = $payRef,
                EntriesGranted = $entries,
                StayDaysGranted = $stayDays,
                RefusalReason = $refusal,
                PortOfEntryUsed = $portUsed,
                PostMobRegistrationDone = $postMob,
                InCountryExtensionApplied = $extApplied,
                ExtensionDate = $extDate,
                ExitClearanceRequired = $exitClr,
                DocChecklistStatus = $docStatus,
                ActivityHandsOnWork = $aHands,
                ActivityClassroomTraining = $aClass,
                ActivityOJT = $aOjt,
                ActivityProvideTraining = $aProv,
                ActivityBusinessMeetings = $aMeet,
                ActivityTechnicalAdvice = $aTech,
                VisaStickerNumber = $stickerNo,
                PhotoProvided = $photoOk,
                PoliceClearanceProvided = $policeOk,
                MedicalClearanceProvided = $medOk,
                InsuranceProvided = $insOk,
                ReturnTicketProvided = $retTicket,
                AccommodationProofProvided = $accomOk,
                FinancialProofProvided = $finOk,
                YellowFeverCertProvided = $yellowOk
            WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", t.Id);
        BindApp(cmd, t);
        cmd.Parameters.AddWithValue("$up", DateTime.UtcNow.ToString("o"));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteApplicationAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            DELETE FROM ApplicationDocuments WHERE ApplicationId = $id;
            DELETE FROM ApplicationTrackers WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    // ---------- Application documents ----------

    public async Task<int> AddDocumentAsync(ApplicationDocument doc)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ApplicationDocuments
                (ApplicationId, FileName, FilePath, DocumentType, Notes, AddedAt)
            VALUES ($pid, $fn, $fp, $dt, $notes, $at);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$pid", doc.ApplicationId);
        cmd.Parameters.AddWithValue("$fn", doc.FileName);
        cmd.Parameters.AddWithValue("$fp", doc.FilePath);
        cmd.Parameters.AddWithValue("$dt", doc.DocumentType ?? string.Empty);
        cmd.Parameters.AddWithValue("$notes", doc.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task DeleteDocumentAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM ApplicationDocuments WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<ApplicationDocument>> ListDocumentsAsync(int applicationId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, ApplicationId, FileName, FilePath, DocumentType, Notes, AddedAt
            FROM ApplicationDocuments WHERE ApplicationId = $pid ORDER BY AddedAt DESC
        """;
        cmd.Parameters.AddWithValue("$pid", applicationId);
        var list = new List<ApplicationDocument>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new ApplicationDocument
            {
                Id = r.GetInt32(0),
                ApplicationId = r.GetInt32(1),
                FileName = r.GetString(2),
                FilePath = r.GetString(3),
                DocumentType = r.GetString(4),
                Notes = r.GetString(5),
                AddedAt = DateTime.TryParse(r.GetString(6), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    public async Task<int> CountDocumentsAsync(int applicationId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM ApplicationDocuments WHERE ApplicationId = $pid";
        cmd.Parameters.AddWithValue("$pid", applicationId);
        return (int)(long)(await cmd.ExecuteScalarAsync() ?? 0L);
    }

    public async Task<List<ApplicationTracker>> ListApplicationsAsync(int? personId = null)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        const string baseCols = """
                Id, PersonId, DestinationCountry, VisaCategory, Stage,
                PlannedTravelDate, AppointmentDate, SubmittedDate, DecisionDate,
                IssuedDate, VisaExpiryDate, ReferenceNumber, Notes, CreatedAt, UpdatedAt,
                RouteLetter, ApplicationChannel, ApplicationPortalUrl, SponsorOnApplication,
                ApprovalLetterNumber, ApprovalLetterDate, ApprovalLetterExpiry,
                GovernmentFee, GovernmentFeePaid, ServiceFee, ServiceFeePaid, PaymentReference,
                EntriesGranted, StayDaysGranted, RefusalReason,
                PortOfEntryUsed, PostMobRegistrationDone,
                InCountryExtensionApplied, ExtensionDate, ExitClearanceRequired,
                DocChecklistStatus,
                ActivityHandsOnWork, ActivityClassroomTraining, ActivityOJT,
                ActivityProvideTraining, ActivityBusinessMeetings, ActivityTechnicalAdvice,
                VisaStickerNumber,
                PhotoProvided, PoliceClearanceProvided, MedicalClearanceProvided,
                InsuranceProvided, ReturnTicketProvided, AccommodationProofProvided,
                FinancialProofProvided, YellowFeverCertProvided,
                ApprovalLetterRequestDate, ApprovalLetterRequestRef,
                DecisionOutcome, AppealEligible, AppealDeadline
            """;
        cmd.CommandText = personId.HasValue
            ? $"SELECT {baseCols} FROM ApplicationTrackers WHERE PersonId = $pid ORDER BY UpdatedAt DESC"
            : $"SELECT {baseCols} FROM ApplicationTrackers ORDER BY UpdatedAt DESC";
        if (personId.HasValue) cmd.Parameters.AddWithValue("$pid", personId.Value);
        var list = new List<ApplicationTracker>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new ApplicationTracker
            {
                Id = r.GetInt32(0),
                PersonId = r.GetInt32(1),
                DestinationCountry = r.GetString(2),
                VisaCategory = (VisaCategory)r.GetInt32(3),
                Stage = (ApplicationStage)r.GetInt32(4),
                PlannedTravelDate = ParseNullableDate(r, 5),
                AppointmentDate = ParseNullableDate(r, 6),
                SubmittedDate = ParseNullableDate(r, 7),
                DecisionDate = ParseNullableDate(r, 8),
                IssuedDate = ParseNullableDate(r, 9),
                VisaExpiryDate = ParseNullableDate(r, 10),
                ReferenceNumber = r.GetString(11),
                Notes = r.GetString(12),
                CreatedAt = DateTime.TryParse(r.GetString(13), out var c) ? c : DateTime.UtcNow,
                UpdatedAt = DateTime.TryParse(r.GetString(14), out var u) ? u : DateTime.UtcNow,
                RouteLetter = r.IsDBNull(15) ? string.Empty : r.GetString(15),
                ApplicationChannel = r.IsDBNull(16) ? string.Empty : r.GetString(16),
                ApplicationPortalUrl = r.IsDBNull(17) ? string.Empty : r.GetString(17),
                SponsorOnApplication = r.IsDBNull(18) ? string.Empty : r.GetString(18),
                ApprovalLetterNumber = r.IsDBNull(19) ? string.Empty : r.GetString(19),
                ApprovalLetterDate = ParseNullableDate(r, 20),
                ApprovalLetterExpiry = ParseNullableDate(r, 21),
                GovernmentFee = r.IsDBNull(22) ? 0m : (decimal)r.GetDouble(22),
                GovernmentFeePaid = !r.IsDBNull(23) && r.GetInt32(23) == 1,
                ServiceFee = r.IsDBNull(24) ? 0m : (decimal)r.GetDouble(24),
                ServiceFeePaid = !r.IsDBNull(25) && r.GetInt32(25) == 1,
                PaymentReference = r.IsDBNull(26) ? string.Empty : r.GetString(26),
                EntriesGranted = r.IsDBNull(27) ? string.Empty : r.GetString(27),
                StayDaysGranted = r.IsDBNull(28) ? (int?)null : r.GetInt32(28),
                RefusalReason = r.IsDBNull(29) ? string.Empty : r.GetString(29),
                PortOfEntryUsed = r.IsDBNull(30) ? string.Empty : r.GetString(30),
                PostMobRegistrationDone = !r.IsDBNull(31) && r.GetInt32(31) == 1,
                InCountryExtensionApplied = !r.IsDBNull(32) && r.GetInt32(32) == 1,
                ExtensionDate = ParseNullableDate(r, 33),
                ExitClearanceRequired = !r.IsDBNull(34) && r.GetInt32(34) == 1,
                DocChecklistStatus = r.IsDBNull(35) ? string.Empty : r.GetString(35),
                ActivityHandsOnWork = !r.IsDBNull(36) && r.GetInt32(36) == 1,
                ActivityClassroomTraining = !r.IsDBNull(37) && r.GetInt32(37) == 1,
                ActivityOJT = !r.IsDBNull(38) && r.GetInt32(38) == 1,
                ActivityProvideTraining = !r.IsDBNull(39) && r.GetInt32(39) == 1,
                ActivityBusinessMeetings = !r.IsDBNull(40) && r.GetInt32(40) == 1,
                ActivityTechnicalAdvice = !r.IsDBNull(41) && r.GetInt32(41) == 1,
                VisaStickerNumber = r.IsDBNull(42) ? string.Empty : r.GetString(42),
                PhotoProvided = !r.IsDBNull(43) && r.GetInt32(43) == 1,
                PoliceClearanceProvided = !r.IsDBNull(44) && r.GetInt32(44) == 1,
                MedicalClearanceProvided = !r.IsDBNull(45) && r.GetInt32(45) == 1,
                InsuranceProvided = !r.IsDBNull(46) && r.GetInt32(46) == 1,
                ReturnTicketProvided = !r.IsDBNull(47) && r.GetInt32(47) == 1,
                AccommodationProofProvided = !r.IsDBNull(48) && r.GetInt32(48) == 1,
                FinancialProofProvided = !r.IsDBNull(49) && r.GetInt32(49) == 1,
                YellowFeverCertProvided = !r.IsDBNull(50) && r.GetInt32(50) == 1,
                ApprovalLetterRequestDate = ParseNullableDate(r, 51),
                ApprovalLetterRequestRef = r.IsDBNull(52) ? string.Empty : r.GetString(52),
                DecisionOutcome = r.IsDBNull(53) ? string.Empty : r.GetString(53),
                AppealEligible = !r.IsDBNull(54) && r.GetInt32(54) == 1,
                AppealDeadline = ParseNullableDate(r, 55)
            });
        }
        return list;
    }

    private static void BindApp(SqliteCommand cmd, ApplicationTracker t)
    {
        cmd.Parameters.AddWithValue("$pid", t.PersonId);
        cmd.Parameters.AddWithValue("$dest", t.DestinationCountry);
        cmd.Parameters.AddWithValue("$cat", (int)t.VisaCategory);
        cmd.Parameters.AddWithValue("$st", (int)t.Stage);
        cmd.Parameters.AddWithValue("$plan", DateOrNull(t.PlannedTravelDate));
        cmd.Parameters.AddWithValue("$appt", DateOrNull(t.AppointmentDate));
        cmd.Parameters.AddWithValue("$sub", DateOrNull(t.SubmittedDate));
        cmd.Parameters.AddWithValue("$dec", DateOrNull(t.DecisionDate));
        cmd.Parameters.AddWithValue("$iss", DateOrNull(t.IssuedDate));
        cmd.Parameters.AddWithValue("$exp", DateOrNull(t.VisaExpiryDate));
        cmd.Parameters.AddWithValue("$ref", t.ReferenceNumber);
        cmd.Parameters.AddWithValue("$notes", t.Notes);
        cmd.Parameters.AddWithValue("$route", t.RouteLetter ?? string.Empty);
        cmd.Parameters.AddWithValue("$channel", t.ApplicationChannel ?? string.Empty);
        cmd.Parameters.AddWithValue("$portal", t.ApplicationPortalUrl ?? string.Empty);
        cmd.Parameters.AddWithValue("$sponsorApp", t.SponsorOnApplication ?? string.Empty);
        cmd.Parameters.AddWithValue("$alNumber", t.ApprovalLetterNumber ?? string.Empty);
        cmd.Parameters.AddWithValue("$alDate", DateOrNull(t.ApprovalLetterDate));
        cmd.Parameters.AddWithValue("$alExpiry", DateOrNull(t.ApprovalLetterExpiry));
        cmd.Parameters.AddWithValue("$alReqDate", DateOrNull(t.ApprovalLetterRequestDate));
        cmd.Parameters.AddWithValue("$alReqRef", t.ApprovalLetterRequestRef ?? string.Empty);
        cmd.Parameters.AddWithValue("$decOutcome", t.DecisionOutcome ?? string.Empty);
        cmd.Parameters.AddWithValue("$appealOk", t.AppealEligible ? 1 : 0);
        cmd.Parameters.AddWithValue("$appealDue", DateOrNull(t.AppealDeadline));
        cmd.Parameters.AddWithValue("$govFee", (double)t.GovernmentFee);
        cmd.Parameters.AddWithValue("$govPaid", t.GovernmentFeePaid ? 1 : 0);
        cmd.Parameters.AddWithValue("$svcFee", (double)t.ServiceFee);
        cmd.Parameters.AddWithValue("$svcPaid", t.ServiceFeePaid ? 1 : 0);
        cmd.Parameters.AddWithValue("$payRef", t.PaymentReference ?? string.Empty);
        cmd.Parameters.AddWithValue("$entries", t.EntriesGranted ?? string.Empty);
        cmd.Parameters.AddWithValue("$stayDays", (object?)t.StayDaysGranted ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$refusal", t.RefusalReason ?? string.Empty);
        cmd.Parameters.AddWithValue("$portUsed", t.PortOfEntryUsed ?? string.Empty);
        cmd.Parameters.AddWithValue("$postMob", t.PostMobRegistrationDone ? 1 : 0);
        cmd.Parameters.AddWithValue("$extApplied", t.InCountryExtensionApplied ? 1 : 0);
        cmd.Parameters.AddWithValue("$extDate", DateOrNull(t.ExtensionDate));
        cmd.Parameters.AddWithValue("$exitClr", t.ExitClearanceRequired ? 1 : 0);
        cmd.Parameters.AddWithValue("$docStatus", t.DocChecklistStatus ?? string.Empty);
        cmd.Parameters.AddWithValue("$aHands", t.ActivityHandsOnWork ? 1 : 0);
        cmd.Parameters.AddWithValue("$aClass", t.ActivityClassroomTraining ? 1 : 0);
        cmd.Parameters.AddWithValue("$aOjt", t.ActivityOJT ? 1 : 0);
        cmd.Parameters.AddWithValue("$aProv", t.ActivityProvideTraining ? 1 : 0);
        cmd.Parameters.AddWithValue("$aMeet", t.ActivityBusinessMeetings ? 1 : 0);
        cmd.Parameters.AddWithValue("$aTech", t.ActivityTechnicalAdvice ? 1 : 0);
        cmd.Parameters.AddWithValue("$stickerNo", t.VisaStickerNumber ?? string.Empty);
        cmd.Parameters.AddWithValue("$photoOk", t.PhotoProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$policeOk", t.PoliceClearanceProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$medOk", t.MedicalClearanceProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$insOk", t.InsuranceProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$retTicket", t.ReturnTicketProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$accomOk", t.AccommodationProofProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$finOk", t.FinancialProofProvided ? 1 : 0);
        cmd.Parameters.AddWithValue("$yellowOk", t.YellowFeverCertProvided ? 1 : 0);
    }

    // ---------- Passports (multi-passport support per person) ----------

    public async Task<int> AddPassportAsync(Passport p)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Passports (PersonId, Country, Number, Issued, Expiry,
                                   IsPrimary, Notes, CreatedAt)
            VALUES ($pid, $c, $n, $iss, $exp, $primary, $notes, $created);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$pid", p.PersonId);
        cmd.Parameters.AddWithValue("$c", p.Country ?? string.Empty);
        cmd.Parameters.AddWithValue("$n", p.Number ?? string.Empty);
        cmd.Parameters.AddWithValue("$iss", DateOrNull(p.Issued));
        cmd.Parameters.AddWithValue("$exp", DateOrNull(p.Expiry));
        cmd.Parameters.AddWithValue("$primary", p.IsPrimary ? 1 : 0);
        cmd.Parameters.AddWithValue("$notes", p.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task UpdatePassportAsync(Passport p)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Passports SET
                Country = $c, Number = $n, Issued = $iss, Expiry = $exp,
                IsPrimary = $primary, Notes = $notes
            WHERE Id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", p.Id);
        cmd.Parameters.AddWithValue("$c", p.Country ?? string.Empty);
        cmd.Parameters.AddWithValue("$n", p.Number ?? string.Empty);
        cmd.Parameters.AddWithValue("$iss", DateOrNull(p.Issued));
        cmd.Parameters.AddWithValue("$exp", DateOrNull(p.Expiry));
        cmd.Parameters.AddWithValue("$primary", p.IsPrimary ? 1 : 0);
        cmd.Parameters.AddWithValue("$notes", p.Notes ?? string.Empty);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeletePassportAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Passports WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Passport>> ListPassportsAsync(int personId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PersonId, Country, Number, Issued, Expiry, IsPrimary, Notes, CreatedAt
            FROM Passports WHERE PersonId = $pid ORDER BY IsPrimary DESC, Country
        """;
        cmd.Parameters.AddWithValue("$pid", personId);
        var list = new List<Passport>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new Passport
            {
                Id = r.GetInt32(0),
                PersonId = r.GetInt32(1),
                Country = r.GetString(2),
                Number = r.GetString(3),
                Issued = ParseNullableDate(r, 4),
                Expiry = ParseNullableDate(r, 5),
                IsPrimary = r.GetInt32(6) == 1,
                Notes = r.GetString(7),
                CreatedAt = DateTime.TryParse(r.GetString(8), out var c) ? c : DateTime.UtcNow
            });
        }
        return list;
    }

    // ---------- Person documents (evergreen, reusable across applications) ----------

    public async Task<int> AddPersonDocumentAsync(PersonDocument doc)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO PersonDocuments (PersonId, FileName, FilePath, DocumentType,
                                          Notes, IsEncrypted, AddedAt)
            VALUES ($pid, $fn, $fp, $dt, $notes, $enc, $at);
            SELECT last_insert_rowid();
        """;
        cmd.Parameters.AddWithValue("$pid", doc.PersonId);
        cmd.Parameters.AddWithValue("$fn", doc.FileName);
        cmd.Parameters.AddWithValue("$fp", doc.FilePath);
        cmd.Parameters.AddWithValue("$dt", doc.DocumentType ?? string.Empty);
        cmd.Parameters.AddWithValue("$notes", doc.Notes ?? string.Empty);
        cmd.Parameters.AddWithValue("$enc", doc.IsEncrypted ? 1 : 0);
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
        var id = (long)(await cmd.ExecuteScalarAsync() ?? 0L);
        return (int)id;
    }

    public async Task DeletePersonDocumentAsync(int id)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM PersonDocuments WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<PersonDocument>> ListPersonDocumentsAsync(int personId)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, PersonId, FileName, FilePath, DocumentType, Notes, IsEncrypted, AddedAt
            FROM PersonDocuments WHERE PersonId = $pid ORDER BY AddedAt DESC
        """;
        cmd.Parameters.AddWithValue("$pid", personId);
        var list = new List<PersonDocument>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new PersonDocument
            {
                Id = r.GetInt32(0),
                PersonId = r.GetInt32(1),
                FileName = r.GetString(2),
                FilePath = r.GetString(3),
                DocumentType = r.GetString(4),
                Notes = r.GetString(5),
                IsEncrypted = r.GetInt32(6) == 1,
                AddedAt = DateTime.TryParse(r.GetString(7), out var dt) ? dt : DateTime.UtcNow
            });
        }
        return list;
    }

    // ---------- Muted alerts ----------

    public async Task MuteAlertAsync(string alertKey, DateTime? until = null)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO MutedAlerts (AlertKey, MutedUntil, MutedAt)
            VALUES ($k, $u, $at)
            ON CONFLICT(AlertKey) DO UPDATE SET MutedUntil=$u, MutedAt=$at;
        """;
        cmd.Parameters.AddWithValue("$k", alertKey);
        cmd.Parameters.AddWithValue("$u", DateOrNull(until));
        cmd.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("o"));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task UnmuteAlertAsync(string alertKey)
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM MutedAlerts WHERE AlertKey = $k";
        cmd.Parameters.AddWithValue("$k", alertKey);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<HashSet<string>> ListActiveMutedAlertsAsync()
    {
        using var conn = new SqliteConnection(_db.ConnectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT AlertKey, MutedUntil FROM MutedAlerts";
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var nowUtc = DateTime.UtcNow;
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var key = r.GetString(0);
            var muted = ParseNullableDate(r, 1);
            if (!muted.HasValue || muted.Value > nowUtc) keys.Add(key);
        }
        return keys;
    }

    private static object DateOrNull(DateTime? dt) =>
        dt.HasValue ? (object)dt.Value.ToString("o") : DBNull.Value;

    private static DateTime? ParseNullableDate(SqliteDataReader r, int idx)
    {
        if (r.IsDBNull(idx)) return null;
        var s = r.GetString(idx);
        if (string.IsNullOrWhiteSpace(s)) return null;
        return DateTime.TryParse(s, out var dt) ? dt : null;
    }
}
