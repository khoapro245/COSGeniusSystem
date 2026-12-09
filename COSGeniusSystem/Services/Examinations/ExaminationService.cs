using COSGeniusSystem.Services;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Security.Claims;
using COSGeniusSystem.Commons;
using COSGeniusSystem.Data;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Exceptions;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

public sealed partial class ExaminationService(ApplicationDbContext db, IPatientService? patients = null) : IExaminationService
{
    private static int UserId(ClaimsPrincipal actor) =>
        int.TryParse(actor.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id > 0
            ? id : throw new UnauthorizedException();

    private static void Reception(ClaimsPrincipal actor)
    {
        if (!actor.IsInRole(RoleConstants.ReceptionStaff)) throw new ForbiddenException();
        _ = UserId(actor);
    }

    private async Task<int> DoctorIdAsync(ClaimsPrincipal actor, CancellationToken ct)
    {
        if (!actor.IsInRole(RoleConstants.Doctor)) throw new ForbiddenException();
        var userId = UserId(actor);
        var doctorId = await db.Doctors.Where(d => d.UserId == userId && d.IsActive && (d.User == null || d.User.IsActive))
            .Select(d => (int?)d.DoctorId).FirstOrDefaultAsync(ct);

        if (doctorId.HasValue) return doctorId.Value;

        // Tự động kiểm tra và đồng bộ hoặc tạo bản ghi Doctor cho user có role Doctor
        var user = await db.Users.FirstOrDefaultAsync(u => u.UserId == userId && u.IsActive, ct);
        if (user != null)
        {
            var existingDoctor = await db.Doctors.FirstOrDefaultAsync(d => d.UserId == null && d.FullName == user.FullName, ct);
            if (existingDoctor != null)
            {
                existingDoctor.UserId = user.UserId;
                existingDoctor.IsActive = true;
                await db.SaveChangesAsync(ct);
                return existingDoctor.DoctorId;
            }

            var newDoctor = new Doctor
            {
                UserId = user.UserId,
                FullName = string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName,
                Specialization = "Bác sĩ Y học cổ truyền",
                LicenseNumber = "CCHN-" + user.UserId.ToString("D4"),
                Phone = user.Phone,
                IsActive = true
            };
            db.Doctors.Add(newDoctor);
            await db.SaveChangesAsync(ct);
            return newDoctor.DoctorId;
        }

        throw new ForbiddenException("The user has no active doctor account.");
    }

    private async Task AccessAsync(ClaimsPrincipal actor, ExaminationRegistration registration, bool clinical, CancellationToken ct)
    {
        if (!clinical && actor.IsInRole(RoleConstants.ReceptionStaff)) return;
        if (registration.DoctorId != await DoctorIdAsync(actor, ct))
            throw new ForbiddenException("This examination is assigned to another doctor.");
    }

    private static void Validate(object request)
    {
        if (request is null) throw new BadRequestException("The request and list elements must not be null.");
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, true))
            throw new BadRequestException(string.Join(" ", errors.Select(e => e.ErrorMessage)));
    }

    private static void Version(byte[] actual, byte[] expected)
    {
        if (expected is null || expected.Length != 8) throw new BadRequestException("An 8-byte row version is required.");
        if (!actual.SequenceEqual(expected)) throw new ConflictException("The data has changed. Please reload the examination before trying again.");
    }

    // Every write to an examination, including its child drafts, takes this same lock.
    // This serializes completion against creating/editing/sending either parallel branch.
    private async Task<T> WriteAsync<T>(ClaimsPrincipal actor, int registrationId, bool clinical,
        Func<ExaminationRegistration, Task<T>> action, CancellationToken ct, bool starting = false)
    {
        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        if (starting) await DoctorAvailability.LockAsync(db, await DoctorIdAsync(actor, ct), ct);
        if (starting)
        {
            var patientId = await db.ExaminationRegistrations.Where(r => r.RegistrationId == registrationId).Select(r => r.PatientId).SingleAsync(ct);
            await PatientWorkAvailability.LockAsync(db, patientId, ct);
        }
        var registration = db.Database.IsRelational()
            ? await db.ExaminationRegistrations
                .FromSqlInterpolated($"SELECT * FROM dbo.ExaminationRegistration WITH (UPDLOCK, HOLDLOCK) WHERE RegistrationID = {registrationId}")
                .SingleOrDefaultAsync(ct)
            : await db.ExaminationRegistrations.SingleOrDefaultAsync(r => r.RegistrationId == registrationId, ct);
        if (registration == null) throw new NotFoundException("Examination registration was not found.");
        await AccessAsync(actor, registration, clinical, ct);
        var result = await action(registration);
        await db.SaveChangesAsync(ct);
        if (tx != null) await tx.CommitAsync(ct);
        return result;
    }

    private async Task<MedicalRecord> RecordAsync(ExaminationRegistration registration, bool editable, CancellationToken ct)
    {
        var record = await db.MedicalRecords.SingleOrDefaultAsync(r => r.RegistrationId == registration.RegistrationId, ct)
            ?? throw new ConflictException("Please start the examination first.");
        if (record.PatientId != registration.PatientId || record.DoctorId != registration.DoctorId)
            throw new ConflictException("The registration and examination record are inconsistent.");
        if (editable && (registration.Status != "IN_PROGRESS" || record.Status != "IN_PROGRESS"))
            throw new ConflictException("Content can only be edited while the examination is in progress.");
        return record;
    }

    private async Task ValidateAssignmentAsync(int patientId, RegistrationInput request, CancellationToken ct)
    {
        if (!await db.Patients.AnyAsync(p => p.PatientId == patientId, ct)) throw new NotFoundException("Patient was not found.");
        if (!await db.Doctors.AnyAsync(d => d.DoctorId == request.DoctorId && d.IsActive && d.User != null && d.User.IsActive
            && d.User.UserRoles.Any(r => r.Role.RoleCode == RoleConstants.Doctor), ct))
            throw new BadRequestException("The assigned doctor must have an active linked account.");
        if (request.ContactId.HasValue && !await db.PatientContacts.AnyAsync(c => c.ContactId == request.ContactId && c.PatientId == patientId, ct))
            throw new BadRequestException("The contact does not belong to this patient.");
    }

    public async Task<RegistrationResponse> CreateAsync(ClaimsPrincipal actor, CreateRegistrationRequest request, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        Reception(actor);
        Validate(request);
        await ValidateAssignmentAsync(request.PatientId, request, ct);
        var now = DateTime.UtcNow;
        var businessDate = request.BusinessDate ?? DateOnly.FromDateTime(now.AddHours(7));
        ValidateBusinessDate(businessDate);
        var patient = await db.Patients.SingleOrDefaultAsync(p => p.PatientId == request.PatientId, ct)
            ?? throw new NotFoundException("Patient was not found.");
        if (patient.DateOfBirth is null) throw new BadRequestException(ExaminationMessages.BirthDateRequiredForRegistration);
        if (Examinations.VitalSignsRules.AgeOn(patient.DateOfBirth, businessDate) is not >= 3)
            throw new BadRequestException(ExaminationMessages.MinimumRegistrationAge);
        var session = string.IsNullOrWhiteSpace(request.Session)
            ? (now.AddHours(7).Hour < 12 ? "MORNING" : "AFTERNOON")
            : request.Session.Trim().ToUpperInvariant();
        if (session is not ("MORNING" or "AFTERNOON"))
            session = now.AddHours(7).Hour < 12 ? "MORNING" : "AFTERNOON";
        AppointmentTime.ValidateMorning(businessDate, session);
        var symptoms = request.Symptoms ?? request.DoctorAdvice;

        await using var tx = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        await PatientRequestGuard.EnsureAvailableAsync(db, request.PatientId, ct);
        // HOLDLOCK protects the missing-key range on the first registration of the day.
        var counter = db.Database.IsRelational()
            ? await db.ExaminationQueueCounters
                .FromSqlInterpolated($"SELECT * FROM dbo.ExaminationQueueCounter WITH (UPDLOCK, HOLDLOCK) WHERE BusinessDate = {businessDate}")
                .SingleOrDefaultAsync(ct)
            : await db.ExaminationQueueCounters.SingleOrDefaultAsync(c => c.BusinessDate == businessDate, ct);
        if (counter is null)
        {
            counter = new ExaminationQueueCounter { BusinessDate = businessDate };
            db.ExaminationQueueCounters.Add(counter);
        }
        counter.LastNumber = checked(counter.LastNumber + 1);
        var registration = new ExaminationRegistration
        {
            PatientId = request.PatientId, DoctorId = request.DoctorId, ContactId = request.ContactId,
            RegisteredBy = UserId(actor), RegisteredAt = now, BusinessDate = businessDate,
            QueueNumber = counter.LastNumber, Session = session, IsPriority = request.IsPriority,
            Symptoms = symptoms, Note = request.Note, Status = "WAITING"
        };
        db.ExaminationRegistrations.Add(registration);
        await db.SaveChangesAsync(ct);
        if (tx != null) await tx.CommitAsync(ct);
        return await RegistrationResponseAsync(registration.RegistrationId, ct);
    }

    public async Task<RegistrationResponse> UpdateAsync(ClaimsPrincipal actor, int registrationId, UpdateRegistrationRequest request, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        Reception(actor);
        Validate(request);
        await WriteAsync(actor, registrationId, false, async registration =>
        {
            if (registration.Status != "WAITING" || registration.BusinessDate < DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7))) throw new ConflictException("Only a pending registration can be updated.");
            Version(registration.RowVersion, request.RowVersion);
            await ValidateAssignmentAsync(registration.PatientId, request, ct);
            var date = request.BusinessDate ?? registration.BusinessDate;
            ValidateBusinessDate(date);
            if (date != registration.BusinessDate)
            {
                var counter = await db.ExaminationQueueCounters
                    .FromSqlInterpolated($"SELECT * FROM dbo.ExaminationQueueCounter WITH (UPDLOCK, HOLDLOCK) WHERE BusinessDate = {date}")
                    .SingleOrDefaultAsync(ct);
                if (counter is null)
                {
                    counter = new ExaminationQueueCounter { BusinessDate = date };
                    db.ExaminationQueueCounters.Add(counter);
                }
                registration.QueueNumber = counter.LastNumber = checked(counter.LastNumber + 1);
                registration.BusinessDate = date;
            }
            var session = string.IsNullOrWhiteSpace(request.Session)
                ? registration.Session
                : request.Session.Trim().ToUpperInvariant();
            if (session is not ("MORNING" or "AFTERNOON"))
                session = registration.Session;
            AppointmentTime.ValidateMorning(date, session);
            registration.Session = session;
            registration.DoctorId = request.DoctorId;
            registration.ContactId = request.ContactId;
            registration.Symptoms = request.Symptoms ?? request.DoctorAdvice ?? registration.Symptoms;
            registration.Note = request.Note;
            registration.IsPriority = request.IsPriority;
            registration.UpdatedAt = DateTime.UtcNow;
            return true;
        }, ct);
        return await RegistrationResponseAsync(registrationId, ct);
    }

    public async Task<RegistrationResponse> CancelAsync(ClaimsPrincipal actor, int registrationId, CancelTreatment request, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        Reception(actor);
        Validate(request);
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new BadRequestException("A cancellation reason is required.");
        await WriteAsync(actor, registrationId, false, async registration =>
        {
            Version(registration.RowVersion, request.RowVersion);
            if (registration.Status != "WAITING" || registration.BusinessDate < DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)) || registration.StartedAt != null || registration.CompletedAt != null
                || await db.MedicalRecords.AnyAsync(r => r.RegistrationId == registrationId, ct))
                throw new ConflictException("Only a pending registration whose examination has not started can be cancelled.");
            var now = DateTime.UtcNow;
            registration.Status = "CANCELLED";
            registration.CancelledAt = now;
            registration.UpdatedAt = now;
            registration.Note = $"{registration.Note}\n[Cancelled {now:O}, user {UserId(actor)}] {request.Reason.Trim()}".Trim();
            return true;
        }, ct);
        return await RegistrationResponseAsync(registrationId, ct);
    }

    public async Task<PagedResult<RegistrationResponse>> ListAsync(ClaimsPrincipal actor, RegistrationQuery query, bool mine, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        Validate(query);
        if (query.FromDate > query.ToDate) throw new BadRequestException("The start date must be on or before the end date.");
        var q = db.ExaminationRegistrations.AsNoTracking();
        if (mine || !actor.IsInRole(RoleConstants.ReceptionStaff))
        {
            var doctorId = await DoctorIdAsync(actor, ct);
            q = q.Where(r => r.DoctorId == doctorId);
        }
        if (query.DoctorId.HasValue) q = q.Where(r => r.DoctorId == query.DoctorId);
        if (query.PatientId.HasValue) q = q.Where(r => r.PatientId == query.PatientId.Value);
        if (query.FromDate.HasValue) q = q.Where(r => r.BusinessDate >= query.FromDate);
        if (query.ToDate.HasValue) q = q.Where(r => r.BusinessDate <= query.ToDate);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var normalizedStatus = NormalizeStatus(query.Status);
        if (!string.IsNullOrWhiteSpace(normalizedStatus))
        {
            if (normalizedStatus == "EXPIRED") q = q.Where(r => r.Status == "WAITING" && r.BusinessDate < today && r.StartedAt == null && r.CompletedAt == null && r.MedicalRecord == null); else if (normalizedStatus == "WAITING") q = q.Where(r => r.Status == "WAITING" && !(r.BusinessDate < today && r.StartedAt == null && r.CompletedAt == null && r.MedicalRecord == null)); else q = q.Where(r => r.Status == normalizedStatus);
        }

        if (!string.IsNullOrWhiteSpace(query.Session))
        {
            var s = query.Session.Trim().ToUpperInvariant();
            if (s is "MORNING" or "AFTERNOON")
                q = q.Where(r => r.Session == s);
        }

        var searchTerms = new List<string>();
        if (!string.IsNullOrWhiteSpace(query.Search)) searchTerms.Add(query.Search.Trim());
        if (!string.IsNullOrWhiteSpace(query.Keyword) && !searchTerms.Contains(query.Keyword.Trim())) searchTerms.Add(query.Keyword.Trim());

        foreach (var term in searchTerms)
        {
            q = q.Where(r => r.Patient.FullName.Contains(term)
                || (r.Patient.Phone != null && r.Patient.Phone.Contains(term))
                || (r.Patient.PatientCode != null && r.Patient.PatientCode.Contains(term))
                || (r.RegistrationCode != null && r.RegistrationCode.Contains(term)));
        }

        if (!string.IsNullOrWhiteSpace(query.Phone))
        {
            var p = query.Phone.Trim();
            q = q.Where(r => r.Patient.Phone != null && r.Patient.Phone.Contains(p));
        }

        if (!string.IsNullOrWhiteSpace(query.Code))
        {
            var c = query.Code.Trim();
            q = q.Where(r => (r.RegistrationCode != null && r.RegistrationCode.Contains(c))
                || (r.Patient.PatientCode != null && r.Patient.PatientCode.Contains(c)));
        }

        if (!string.IsNullOrWhiteSpace(query.PatientName))
        {
            var name = query.PatientName.Trim();
            q = q.Where(r => r.Patient.FullName.Contains(name));
        }

        if (!string.IsNullOrWhiteSpace(query.PatientCode))
        {
            var pc = query.PatientCode.Trim();
            q = q.Where(r => r.Patient.PatientCode != null && r.Patient.PatientCode.Contains(pc));
        }

        if (!string.IsNullOrWhiteSpace(query.RegistrationCode))
        {
            var rc = query.RegistrationCode.Trim();
            q = q.Where(r => r.RegistrationCode != null && r.RegistrationCode.Contains(rc));
        }

        var visitCode = query.VisitCode;
        if (!string.IsNullOrWhiteSpace(visitCode))
        {
            var vc = visitCode.Trim();
            q = q.Where(r => (r.RegistrationCode != null && r.RegistrationCode.Contains(vc))
                || (r.Patient.PatientCode != null && r.Patient.PatientCode.Contains(vc)));
        }

        if (!string.IsNullOrWhiteSpace(query.PatientKeyword))
        {
            var pk = query.PatientKeyword.Trim();
            q = q.Where(r => r.Patient.FullName.Contains(pk)
                || (r.Patient.PatientCode != null && r.Patient.PatientCode.Contains(pk)));
        }

        var total = await q.CountAsync(ct);
        var dbItems = await q.OrderByDescending(r => r.BusinessDate)
            .ThenByDescending(r => r.RegisteredAt)
            .ThenByDescending(r => r.RegistrationId)
            .Skip((query.PageNumber - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(RegistrationProjection(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7))))
            .ToListAsync(ct);

        return new(dbItems, query.PageNumber, query.PageSize, total);
    }

    private static string? NormalizeStatus(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        var upper = trimmed.ToUpperInvariant();
        if (upper is "EXPIRED" or "QUÁ HẠN" or "QUA HAN") return "EXPIRED";
        if (upper is "ALL" or "TẤT CẢ" or "TAT CA") return null;

        if (upper is "WAITING" or "CHỜ KHÁM" or "CHO KHAM" or "CHO_KHAM" or "CHỜ ĐIỀU TRỊ" or "CHO DIEU TRI")
            return "WAITING";
        if (upper is "IN_PROGRESS" or "INPROGRESS" or "ĐANG KHÁM" or "DANG KHAM" or "DANG_KHAM" or "ĐANG ĐIỀU TRỊ" or "DANG DIEU TRI")
            return "IN_PROGRESS";
        if (upper is "COMPLETED" or "HOÀN THÀNH" or "HOAN THANH" or "HOÀN TẤT" or "HOAN TAT" or "ĐÃ HOÀN TẤT" or "DA HOAN TAT")
            return "COMPLETED";
        if (upper is "CANCELLED" or "CANCELED" or "HỦY" or "HUY" or "ĐÃ HỦY" or "DA HUY")
            return "CANCELLED";

        return upper;
    }

    public async Task<ExaminationResponse> GetAsync(ClaimsPrincipal actor, int registrationId, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        var registration = await db.ExaminationRegistrations.AsNoTracking().SingleOrDefaultAsync(r => r.RegistrationId == registrationId, ct)
            ?? throw new NotFoundException("Examination registration was not found.");
        await AccessAsync(actor, registration, false, ct);
        var record = await db.MedicalRecords.AsNoTracking().Where(r => r.RegistrationId == registrationId).Select(RecordProjection).SingleOrDefaultAsync(ct);
        // Patient API mapping and validation remain the single source of patient information.
        var patient = await patients.GetByIdAsync(registration.PatientId, ct);
        IReadOnlyList<PrescriptionResponse> prescriptions = record == null ? [] : await PrescriptionsForRecordAsync(record.RecordId, ct);
        IReadOnlyList<TreatmentPlanResponse> plans = record == null ? [] : await PlansQuery(record.RecordId).ToListAsync(ct);
        return new(await RegistrationResponseAsync(registrationId, ct), patient, record, prescriptions, plans);
    }

    public async Task<PagedResult<MedicalRecordResponse>> HistoryAsync(ClaimsPrincipal actor, int registrationId, PageQuery query, CancellationToken ct)
    {
        Validate(query);
        var registration = await db.ExaminationRegistrations.AsNoTracking().SingleOrDefaultAsync(r => r.RegistrationId == registrationId, ct)
            ?? throw new NotFoundException("Examination registration was not found.");
        await AccessAsync(actor, registration, true, ct);
        var q = db.MedicalRecords.AsNoTracking().Where(r => r.PatientId == registration.PatientId);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(r => r.ExamDate).ThenByDescending(r => r.RecordId)
            .Skip((query.PageNumber - 1) * query.PageSize).Take(query.PageSize).Select(RecordProjection).ToListAsync(ct);
        return new(items, query.PageNumber, query.PageSize, total);
    }

    public async Task<MedicalRecordResponse> StartAsync(ClaimsPrincipal actor, int registrationId, CancellationToken ct)
    {
        await AppointmentExpiry.RefreshAsync(db, ct);
        await WriteAsync(actor, registrationId, true, async registration =>
        {
            var existing = await db.MedicalRecords.SingleOrDefaultAsync(r => r.RegistrationId == registrationId, ct);
            if (existing != null)
            {
                if (registration.Status is not ("IN_PROGRESS" or "COMPLETED") || existing.Status != registration.Status
                    || existing.PatientId != registration.PatientId || existing.DoctorId != registration.DoctorId)
                    throw new ConflictException("The registration and examination record are inconsistent.");
                return true;
            }
            if (registration.Status != "WAITING" || registration.BusinessDate < DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)))
                throw new ConflictException("Only a pending registration that has not expired can be started.");
            await DoctorAvailability.EnsureAvailableAsync(db, registration.DoctorId, ct);
            await PatientWorkAvailability.EnsureAvailableAsync(db, registration.PatientId, ct);
            var now = DateTime.UtcNow;
            var allergy = await db.Patients.Where(p => p.PatientId == registration.PatientId).Select(p => p.AllergyNote).SingleAsync(ct);
            registration.Status = "IN_PROGRESS";
            registration.StartedAt = now;
            registration.UpdatedAt = now;
            // Save parent status before inserting the child for database consistency triggers.
            await db.SaveChangesAsync(ct);
            db.MedicalRecords.Add(new MedicalRecord
            {
                RegistrationId = registrationId, PatientId = registration.PatientId, DoctorId = registration.DoctorId,
                ExamDate = now, Status = "IN_PROGRESS", Symptoms = registration.Symptoms, AllergyNoteSnapshot = allergy
            });
            return true;
        }, ct, starting: true);
        return await RecordResponseAsync(registrationId, ct);
    }

    public async Task<ExaminationResponse> HistoryDetailAsync(ClaimsPrincipal actor, int registrationId, int recordId, CancellationToken ct)
    {
        var current = await db.ExaminationRegistrations.AsNoTracking().SingleOrDefaultAsync(r => r.RegistrationId == registrationId, ct)
            ?? throw new NotFoundException("Examination registration was not found.");
        await AccessAsync(actor, current, true, ct);
        var record = await db.MedicalRecords.AsNoTracking().Where(r => r.RecordId == recordId && r.PatientId == current.PatientId)
            .Select(RecordProjection).SingleOrDefaultAsync(ct)
            ?? throw new NotFoundException("The historical record does not belong to this patient.");
        return new(await RegistrationResponseAsync(record.RegistrationId, ct), await patients.GetByIdAsync(current.PatientId, ct),
            record, await PrescriptionsForRecordAsync(record.RecordId, ct), await PlansQuery(record.RecordId).ToListAsync(ct));
    }

    public async Task<MedicalRecordResponse> SaveAsync(ClaimsPrincipal actor, int registrationId, SaveMedicalRecordRequest request, CancellationToken ct)
    {
        Validate(request);
        await WriteAsync(actor, registrationId, true, async registration =>
        {
            var record = await RecordAsync(registration, true, ct);
            Version(record.RowVersion, request.RowVersion);
            ValidateVitalData(request);
            var patient = await db.Patients.SingleAsync(p => p.PatientId == registration.PatientId, ct);
            var assessment = Examinations.VitalSignsRules.Assess(patient, registration.BusinessDate, request);
            if (assessment.Alerts.Count > 0 && !request.ConfirmAbnormalVitals)
                throw new BadRequestException(ExaminationMessages.VitalAlertsPrefix + string.Join("; ", assessment.Alerts.Select(a => $"{a.Field}: {a.Reason}")) + " Kiểm tra lại và xác nhận kết quả đo trước khi lưu.");
            ApplyClinical(request, record);
            record.UpdatedAt = DateTime.UtcNow;
            return true;
        }, ct);
        return await RecordResponseAsync(registrationId, ct);
    }

    public async Task<MedicalRecordResponse> CompleteAsync(ClaimsPrincipal actor, int registrationId, VersionRequest request, CancellationToken ct)
    {
        Validate(request);
        await WriteAsync(actor, registrationId, true, async registration =>
        {
            var record = await RecordAsync(registration, false, ct);
            if (record.Status == "COMPLETED" && registration.Status == "COMPLETED") return true;
            if (record.Status != "IN_PROGRESS" || registration.Status != "IN_PROGRESS") throw new ConflictException("The examination is not currently in progress.");
            Version(record.RowVersion, request.RowVersion);
            if (string.IsNullOrWhiteSpace(record.Symptoms) || string.IsNullOrWhiteSpace(record.FinalDiagnosis))
                throw new BadRequestException("Symptoms and a final diagnosis are required to complete the examination.");
            // Publish saved drafts atomically with completion.
            var prescriptions = await db.HerbalPrescriptions.Include(p => p.HerbalPrescriptionDetails)
                .Where(p => p.RecordId == record.RecordId && (p.Status == "DRAFT" || p.Status == "SENT")).ToListAsync(ct);
            var plans = await db.TreatmentPlans.Include(p => p.TreatmentPlanDetails)
                .Where(p => p.RecordId == record.RecordId && (p.Status == "DRAFT" || p.Status == "CONFIRMED")).ToListAsync(ct);
            foreach (var prescription in prescriptions) await SendPrescriptionContentAsync(prescription, ct);
            foreach (var plan in plans) await ConfirmPlanContentAsync(plan, ct);
            var now = DateTime.UtcNow;
            record.Status = "COMPLETED";
            record.CompletedAt = now;
            record.UpdatedAt = now;
            registration.Status = "COMPLETED";
            registration.CompletedAt = now;
            registration.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            await InvoiceAccrual.GenerateAsync(db, record.RecordId, ct);
            return true;
        }, ct);
        return await RecordResponseAsync(registrationId, ct);
    }

    private Task<RegistrationResponse> RegistrationResponseAsync(int id, CancellationToken ct) =>
        db.ExaminationRegistrations.AsNoTracking().Where(r => r.RegistrationId == id).Select(RegistrationProjection(DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)))).SingleAsync(ct);

    private Task<MedicalRecordResponse> RecordResponseAsync(int registrationId, CancellationToken ct) =>
        db.MedicalRecords.AsNoTracking().Where(r => r.RegistrationId == registrationId).Select(RecordProjection).SingleAsync(ct);

    private static Expression<Func<ExaminationRegistration, RegistrationResponse>> RegistrationProjection(DateOnly today) => r =>
        new(r.RegistrationId, r.RegistrationCode, r.PatientId,
            r.Patient != null ? r.Patient.PatientCode : null,
            r.Patient != null ? r.Patient.FullName : "Không xác định",
            r.Patient != null ? r.Patient.Phone : null,
            r.DoctorId,
            r.Doctor != null ? r.Doctor.FullName : "Chưa phân công",
            r.RegisteredBy, r.RegisteredAt, r.BusinessDate, r.QueueNumber, r.IsPriority,
            r.ContactId, r.Contact == null ? null : r.Contact.FullName, r.Symptoms, r.Note, r.Status == "WAITING" && r.BusinessDate < today && r.StartedAt == null && r.CompletedAt == null && r.MedicalRecord == null ? "EXPIRED" : r.Status,
            r.StartedAt, r.CompletedAt, r.MedicalRecord == null ? null : r.MedicalRecord.RecordId, r.RowVersion, r.Session);

    private static readonly Expression<Func<MedicalRecord, MedicalRecordResponse>> RecordProjection = r => new()
    {
        RecordId = r.RecordId, RegistrationId = r.RegistrationId, PatientId = r.PatientId, DoctorId = r.DoctorId,
        ExamDate = r.ExamDate, Status = r.Status, CompletedAt = r.CompletedAt, RowVersion = r.RowVersion,
        AllergyNoteSnapshot = r.AllergyNoteSnapshot,
        Symptoms = r.Symptoms, PreliminaryDiagnosis = r.PreliminaryDiagnosis, FinalDiagnosis = r.FinalDiagnosis,
        DoctorAdvice = r.DoctorAdvice, PulseRate = r.PulseRate, Temperature = r.Temperature,
        RespiratoryRate = r.RespiratoryRate, HeightCm = r.HeightCm, WeightKg = r.WeightKg, SpO2 = r.SpO2,
        Inspection = r.Inspection, ListeningSmelling = r.ListeningSmelling, Inquiry = r.Inquiry, Palpation = r.Palpation,
        FourExaminationSummary = r.FourExaminationSummary, SyndromeDifferentiation = r.SyndromeDifferentiation,
        TraditionalDiagnosis = r.TraditionalDiagnosis, Icdcode = r.Icdcode, Icddescription = r.Icddescription
    };

    private static void ApplyClinical(MedicalRecordData source, MedicalRecord target)
    {
        target.Symptoms = source.Symptoms;
        target.PreliminaryDiagnosis = source.PreliminaryDiagnosis;
        target.FinalDiagnosis = source.FinalDiagnosis;
        target.DoctorAdvice = source.DoctorAdvice;
        target.PulseRate = source.PulseRate;
        target.Temperature = source.Temperature;
        target.RespiratoryRate = source.RespiratoryRate;
        target.HeightCm = source.HeightCm;
        target.WeightKg = source.WeightKg;
        target.SpO2 = source.SpO2;
        target.Inspection = source.Inspection;
        target.ListeningSmelling = source.ListeningSmelling;
        target.Inquiry = source.Inquiry;
        target.Palpation = source.Palpation;
        target.FourExaminationSummary = source.FourExaminationSummary;
        target.SyndromeDifferentiation = source.SyndromeDifferentiation;
        target.TraditionalDiagnosis = source.TraditionalDiagnosis;
        target.Icdcode = source.Icdcode;
        target.Icddescription = source.Icddescription;
    }

    private static void ValidateVitalData(MedicalRecordData data)
    {
        static bool Fraction(decimal? value, int digits) => !value.HasValue || decimal.Round(value.Value, digits) == value.Value;
        if (data.PulseRate is < 1 or > 300) throw new BadRequestException("Mạch phải nằm trong khoảng thực tế 1–300 lần/phút.");
        if (data.RespiratoryRate is < 1 or > 100) throw new BadRequestException("Nhịp thở phải nằm trong khoảng thực tế 1–100 lần/phút.");
        if (data.Temperature is < 0 or > 999.9m || !Fraction(data.Temperature, 1)) throw new BadRequestException("Nhiệt độ phải có tối đa một chữ số thập phân và nằm trong khả năng lưu của hệ thống.");
        if (data.Temperature is < 30m or > 45m) throw new BadRequestException("Nhiệt độ phải nằm trong phạm vi thực tế (30–45 °C).");
        if (data.HeightCm is <= 0 or > 9999.99m || !Fraction(data.HeightCm, 1)) throw new BadRequestException("Chiều cao phải lớn hơn 0 cm, có tối đa một chữ số thập phân và nằm trong khả năng lưu.");
        if (data.HeightCm is <= 80m or > 250m) throw new BadRequestException("Chiều cao phải nằm trong phạm vi thực tế (trên 80–250 cm).");
        if (data.WeightKg is <= 0 or > 9999.99m || !Fraction(data.WeightKg, 2)) throw new BadRequestException("Cân nặng phải lớn hơn 0 kg, có tối đa hai chữ số thập phân và nằm trong khả năng lưu.");
        if (data.WeightKg is <= 8m or > 500m) throw new BadRequestException("Cân nặng phải nằm trong phạm vi thực tế (trên 8–500 kg).");
        if (data.SpO2 is < 0 or > 100 || data.SpO2.HasValue && data.SpO2.Value != decimal.Truncate(data.SpO2.Value)) throw new BadRequestException("SpO₂ phải là số nguyên từ 0 đến 100%.");
        if (data.SpO2 is 0) throw new BadRequestException("SpO₂ phải nằm trong khoảng thực tế 1–100%.");
    }
}
