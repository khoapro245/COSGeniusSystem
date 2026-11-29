using COSGeniusSystem.Data;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Exceptions;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

public class AuditService : IAuditService
{
    private readonly ApplicationDbContext _context;

    public AuditService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<InventoryAuditDto>> GetAuditsAsync(CancellationToken ct = default)
    {
        await EnsureSeedAuditsAsync(ct);

        var list = await _context.InventoryAudits
            .AsNoTracking()
            .Include(a => a.Warehouse)
            .Include(a => a.AuditedByNavigation)
                .ThenInclude(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
            .Include(a => a.AuditDetails)
                .ThenInclude(d => d.Batch)
                    .ThenInclude(b => b.Herb)
            .OrderByDescending(a => a.AuditId)
            .ThenByDescending(a => a.AuditDate)
            .ToListAsync(ct);

        return list.Select(MapToDto).ToList();
    }

    public async Task<InventoryAuditDto?> GetAuditByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
    {
        await EnsureSeedAuditsAsync(ct);

        var query = _context.InventoryAudits
            .Include(a => a.Warehouse)
            .Include(a => a.AuditedByNavigation)
                .ThenInclude(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
            .Include(a => a.AuditDetails)
                .ThenInclude(d => d.Batch)
                    .ThenInclude(b => b.Herb)
            .AsQueryable();

        InventoryAudit? audit;
        if (int.TryParse(idOrCode, out int auditId))
        {
            audit = await query.FirstOrDefaultAsync(a => a.AuditId == auditId, ct);
        }
        else
        {
            audit = await query.FirstOrDefaultAsync(a => a.AuditCode.ToLower() == idOrCode.ToLower(), ct);
        }

        return audit == null ? null : MapToDto(audit);
    }

    private async Task<int> ResolveAuditorIdAsync(CreateAuditRequest request, int currentUserId, CancellationToken ct)
    {
        int auditorId = 0;

        if (request.InitialStatus == "Đề xuất" && currentUserId > 0)
        {
            auditorId = currentUserId;
        }

        if (auditorId == 0 && request.AuditedBy.HasValue && request.AuditedBy.Value > 0)
        {
            if (await _context.Users.AnyAsync(u => u.UserId == request.AuditedBy.Value, ct))
            {
                auditorId = request.AuditedBy.Value;
            }
        }

        if (auditorId == 0 && !string.IsNullOrWhiteSpace(request.AuditorName))
        {
            var cleanName = request.AuditorName.Trim().ToLower();
            var matchedUser = await _context.Users
                .FirstOrDefaultAsync(u => u.FullName.ToLower() == cleanName || u.Username.ToLower() == cleanName, ct);
            if (matchedUser != null)
            {
                auditorId = matchedUser.UserId;
            }
        }

        if (auditorId == 0 && currentUserId > 0)
        {
            auditorId = currentUserId;
        }

        if (auditorId == 0)
        {
            var staffUser = await _context.Users
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.UserRoles.Any(r => r.Role.RoleName == "INVENTORY_STAFF"), ct);
            if (staffUser != null) auditorId = staffUser.UserId;
        }

        if (auditorId == 0)
        {
            var fallbackUser = await _context.Users.FirstOrDefaultAsync(ct);
            if (fallbackUser != null) auditorId = fallbackUser.UserId;
        }

        return auditorId;
    }

    private async Task ValidateAuditScopeConflictAsync(int warehouseId, string scopeStr, List<int>? batchIds, int? excludeAuditId, CancellationToken ct)
    {
        var activeAudits = await _context.InventoryAudits
            .Include(a => a.AuditDetails)
                .ThenInclude(d => d.Batch)
                    .ThenInclude(b => b.Herb)
            .Where(a => a.WarehouseId == warehouseId &&
                        (!excludeAuditId.HasValue || a.AuditId != excludeAuditId.Value) &&
                        a.Status != "Đã duyệt" && a.Status != "Đã duyệt điều chỉnh" && a.Status != "Đã hủy" && a.Status != "Hủy")
            .ToListAsync(ct);

        bool isFullScope = scopeStr.Equals("Toàn kho", StringComparison.OrdinalIgnoreCase) ||
                           scopeStr.Equals("Toàn bộ", StringComparison.OrdinalIgnoreCase);

        if (isFullScope && activeAudits.Count > 0)
        {
            var firstActive = activeAudits[0];
            throw new BadRequestException($"Hiện đang có đợt kiểm kê {firstActive.AuditCode} chưa hoàn tất ({firstActive.Status}), không thể bắt đầu đợt kiểm kê toàn kho mới.");
        }

        if (!isFullScope)
        {
            var activeFullScreenAudit = activeAudits.FirstOrDefault(a =>
                (a.Note != null && (a.Note.Contains("[Phạm vi: Toàn kho]") || a.Note.Contains("[Phạm vi: Toàn bộ]"))) ||
                a.AuditDetails.Count >= 10);
            if (activeFullScreenAudit != null)
            {
                throw new BadRequestException($"Hiện đang có đợt kiểm kê toàn kho {activeFullScreenAudit.AuditCode} chưa hoàn tất, không thể bắt đầu đợt kiểm kê theo vị mới.");
            }

            if (batchIds != null && batchIds.Count > 0)
            {
                var requestedBatches = await _context.Batches
                    .Include(b => b.Herb)
                    .Where(b => batchIds.Contains(b.BatchId))
                    .ToListAsync(ct);
                var requestedHerbIds = requestedBatches.Select(b => b.HerbId).Distinct().ToHashSet();

                foreach (var activeAudit in activeAudits)
                {
                    var conflictDetail = activeAudit.AuditDetails.FirstOrDefault(d =>
                        (d.Batch != null && requestedHerbIds.Contains(d.Batch.HerbId)) ||
                        batchIds.Contains(d.BatchId));
                    if (conflictDetail != null)
                    {
                        var conflictHerbName = conflictDetail.Batch?.Herb?.CommonName ?? "Dược liệu";
                        throw new BadRequestException($"Vị thuốc {conflictHerbName} đang nằm trong đợt kiểm kê {activeAudit.AuditCode} chưa hoàn tất.");
                    }
                }
            }
        }
    }

    private async Task AddAuditDetailsAsync(int auditId, int warehouseId, List<int>? batchIds, CancellationToken ct)
    {
        var batchesQuery = _context.Batches
            .Include(b => b.Herb)
            .Where(b => b.WarehouseId == warehouseId);

        if (batchIds != null && batchIds.Count > 0)
        {
            batchesQuery = batchesQuery.Where(b => batchIds.Contains(b.BatchId));
        }

        var batches = await batchesQuery.ToListAsync(ct);

        if (batches.Count == 0 && (batchIds == null || batchIds.Count == 0))
        {
            batches = await _context.Batches
                .Include(b => b.Herb)
                .ToListAsync(ct);
        }

        foreach (var batch in batches)
        {
            _context.AuditDetails.Add(new AuditDetail
            {
                AuditId = auditId,
                BatchId = batch.BatchId,
                SystemQuantity = batch.CurrentQuantity,
                ActualQuantity = batch.CurrentQuantity,
                Reason = null
            });
        }
    }

    public async Task<InventoryAuditDto> CreateAuditAsync(CreateAuditRequest request, int currentUserId = 0, CancellationToken ct = default)
    {
        await EnsureSeedAuditsAsync(ct);

        int auditorId = await ResolveAuditorIdAsync(request, currentUserId, ct);

        int warehouseId = request.WarehouseId;
        var warehouse = await _context.Warehouses.FirstOrDefaultAsync(w => w.WarehouseId == warehouseId, ct)
            ?? await _context.Warehouses.FirstOrDefaultAsync(ct);
        if (warehouse == null)
        {
            throw new BadRequestException("Herbal warehouse was not found.");
        }

        var existingCodes = await _context.InventoryAudits
            .Select(a => a.AuditCode)
            .ToListAsync(ct);

        int maxNum = 8;
        foreach (var code in existingCodes)
        {
            var numStr = System.Text.RegularExpressions.Regex.Match(code, @"\d+").Value;
            if (int.TryParse(numStr, out int n) && n > maxNum)
            {
                maxNum = n;
            }
        }
        string nextCode = $"KK{maxNum + 1:D5}";

        DateTime auditDate = DateTime.UtcNow;
        if (request.ScheduledDate.HasValue)
        {
            var dt = request.ScheduledDate.Value;
            auditDate = dt.TimeOfDay == TimeSpan.Zero ? dt.Date.Add(DateTime.UtcNow.TimeOfDay) : dt;
        }

        string initialStatus = !string.IsNullOrWhiteSpace(request.InitialStatus)
            ? request.InitialStatus
            : "Chờ kiểm kê";

        string scopeStr = string.IsNullOrWhiteSpace(request.Scope) ? "Toàn kho" : request.Scope.Trim();
        string baseNote = request.Note ?? (initialStatus == "Đề xuất" ? "Đề xuất kiểm kê do Nhân viên kho tạo" : "Lịch kiểm kê do Quản lý khởi tạo");
        string finalNote = baseNote.Contains("[Phạm vi:") ? baseNote : $"[Phạm vi: {scopeStr}] {baseNote}".Trim();

        await ValidateAuditScopeConflictAsync(warehouse.WarehouseId, scopeStr, request.BatchIds, null, ct);

        var audit = new InventoryAudit
        {
            AuditCode = nextCode,
            WarehouseId = warehouse.WarehouseId,
            AuditedBy = auditorId,
            AuditDate = auditDate,
            Status = initialStatus,
            Note = finalNote
        };

        _context.InventoryAudits.Add(audit);
        await _context.SaveChangesAsync(ct);

        await AddAuditDetailsAsync(audit.AuditId, warehouse.WarehouseId, request.BatchIds, ct);
        await _context.SaveChangesAsync(ct);

        return (await GetAuditByIdOrCodeAsync(audit.AuditCode, ct))!;
    }

    public async Task<InventoryAuditDto> UpdateAuditAsync(string idOrCode, CreateAuditRequest request, int currentUserId = 0, CancellationToken ct = default)
    {
        var audit = await FindAuditEntityAsync(idOrCode, ct);
        if (audit == null)
            throw new NotFoundException($"Inventory audit {idOrCode} was not found.");

        if (audit.Status != "Chờ kiểm kê" && audit.Status != "Đề xuất")
            throw new BadRequestException($"Chỉ có thể chỉnh sửa phiếu kiểm kê ở trạng thái Chờ kiểm kê hoặc Đề xuất (hiện tại: {audit.Status}).");

        var warehouse = await _context.Warehouses.FirstOrDefaultAsync(w => w.WarehouseId == request.WarehouseId, ct)
            ?? await _context.Warehouses.FirstOrDefaultAsync(w => w.WarehouseId == audit.WarehouseId, ct);
        if (warehouse == null)
            throw new BadRequestException("Herbal warehouse was not found.");

        int auditorId = await ResolveAuditorIdAsync(request, currentUserId, ct);
        string scopeStr = string.IsNullOrWhiteSpace(request.Scope) ? "Toàn kho" : request.Scope.Trim();

        await ValidateAuditScopeConflictAsync(warehouse.WarehouseId, scopeStr, request.BatchIds, audit.AuditId, ct);

        if (request.ScheduledDate.HasValue)
        {
            var dt = request.ScheduledDate.Value;
            audit.AuditDate = dt.TimeOfDay == TimeSpan.Zero ? dt.Date.Add(audit.AuditDate.TimeOfDay) : dt;
        }

        string baseNote = request.Note ?? "Lịch kiểm kê do Quản lý khởi tạo";
        audit.WarehouseId = warehouse.WarehouseId;
        audit.AuditedBy = auditorId;
        audit.Note = baseNote.Contains("[Phạm vi:") ? baseNote : $"[Phạm vi: {scopeStr}] {baseNote}".Trim();

        if (audit.AuditDetails.Count > 0)
        {
            _context.AuditDetails.RemoveRange(audit.AuditDetails);
        }

        await AddAuditDetailsAsync(audit.AuditId, warehouse.WarehouseId, request.BatchIds, ct);
        await _context.SaveChangesAsync(ct);

        return (await GetAuditByIdOrCodeAsync(audit.AuditCode, ct))!;
    }

    public async Task DeleteAuditAsync(string idOrCode, CancellationToken ct = default)
    {
        var audit = await FindAuditEntityAsync(idOrCode, ct);
        if (audit == null)
            throw new NotFoundException($"Inventory audit {idOrCode} was not found.");

        if (audit.Status != "Chờ kiểm kê" && audit.Status != "Đề xuất" && audit.Status != "Đã hủy" && audit.Status != "Hủy")
            throw new BadRequestException($"Chỉ có thể xóa phiếu kiểm kê ở trạng thái Chờ kiểm kê, Đề xuất hoặc Đã hủy (hiện tại: {audit.Status}).");

        if (audit.AuditDetails.Count > 0)
        {
            _context.AuditDetails.RemoveRange(audit.AuditDetails);
        }

        _context.InventoryAudits.Remove(audit);
        await _context.SaveChangesAsync(ct);
    }

    public async Task<InventoryAuditDto> UpdateAuditStatusAsync(string idOrCode, string newStatus, string? note = null, CancellationToken ct = default)
    {
        var audit = await FindAuditEntityAsync(idOrCode, ct);
        if (audit == null)
            throw new NotFoundException($"Inventory audit {idOrCode} was not found.");

        if (audit.Status == "Đã duyệt" && (newStatus == "Đã hủy" || newStatus == "Hủy"))
            throw new BadRequestException("An inventory audit with approved stock adjustments cannot be cancelled.");

        audit.Status = newStatus;
        if (!string.IsNullOrWhiteSpace(note))
        {
            audit.Note = string.IsNullOrWhiteSpace(audit.Note) ? note : $"{audit.Note} | {note}";
        }

        await _context.SaveChangesAsync(ct);
        return MapToDto(audit);
    }

    public async Task<InventoryAuditDto> UpdateAuditCountAsync(string idOrCode, UpdateAuditCountRequest request, int tokenUserId = 0, bool isManagerOrAdmin = false, CancellationToken ct = default)
    {
        var audit = await FindAuditEntityAsync(idOrCode, ct);
        if (audit == null)
            throw new NotFoundException($"Inventory audit {idOrCode} was not found.");

        if (tokenUserId > 0 && !isManagerOrAdmin && audit.AuditedBy != 0 && audit.AuditedBy != tokenUserId)
        {
            throw new ForbiddenException($"Phiếu kiểm kê {audit.AuditCode} được giao cho nhân viên khác thực hiện (User #{audit.AuditedBy}). Bạn không có quyền kiểm đếm phiếu này.");
        }

        if (audit.Status == "Đã duyệt")
            throw new BadRequestException("The inventory audit has been approved; quantities cannot be edited.");

        if (audit.Status == "Đã hủy")
            throw new BadRequestException("The inventory audit has been cancelled; quantities cannot be edited.");

        foreach (var item in request.Items)
        {
            var detail = audit.AuditDetails.FirstOrDefault(d => d.BatchId == item.BatchId);
            if (detail != null)
            {
                detail.ActualQuantity = item.ActualQuantity;
                if (!string.IsNullOrWhiteSpace(item.Reason))
                {
                    detail.Reason = item.Reason;
                }
            }
        }

        if (request.IsComplete)
        {
            audit.Status = "Chờ duyệt";
        }
        else
        {
            audit.Status = "Đang kiểm kê";
        }

        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            audit.Note = request.Note;
        }

        await _context.SaveChangesAsync(ct);
        return MapToDto(audit);
    }

    public async Task<InventoryAuditDto> ApproveAuditAdjustmentAsync(string idOrCode, ApproveAuditRequest request, CancellationToken ct = default)
    {
        var audit = await FindAuditEntityAsync(idOrCode, ct);
        if (audit == null)
            throw new NotFoundException($"Inventory audit {idOrCode} was not found.");

        if (audit.Status == "Đã hủy")
            throw new BadRequestException("The inventory audit has been cancelled; stock adjustments cannot be approved.");

        if (audit.Status == "Đã duyệt")
        {
            return MapToDto(audit);
        }

        // Subtract any already-completed disposals linked to this audit so we don't overwrite the disposal deduction
        var completedDisposalByBatch = await _context.DisposalDetails
            .Include(dd => dd.Disposal)
            .Where(dd => (dd.Disposal.Status == "Hoàn thành" || dd.Disposal.Status == "Đã tiêu hủy") &&
                         dd.Disposal.Reason != null &&
                         dd.Disposal.Reason.Contains(audit.AuditCode))
            .GroupBy(dd => dd.BatchId)
            .Select(g => new { BatchId = g.Key, Qty = g.Sum(x => x.DisposalQuantity) })
            .ToDictionaryAsync(x => x.BatchId, x => x.Qty, ct);

        // Synchronize physical stock with Batch.CurrentQuantity
        foreach (var detail in audit.AuditDetails)
        {
            var batch = await _context.Batches.FirstOrDefaultAsync(b => b.BatchId == detail.BatchId, ct);
            if (batch != null)
            {
                var disposedQty = completedDisposalByBatch.TryGetValue(detail.BatchId, out var dq) ? dq : 0m;
                batch.CurrentQuantity = Math.Max(0m, detail.ActualQuantity - disposedQty);
            }
        }

        audit.Status = "Đã duyệt";
        if (!string.IsNullOrWhiteSpace(request.ManagerOpinion))
        {
            audit.Note = string.IsNullOrWhiteSpace(audit.Note)
                ? $"[Quản lý duyệt]: {request.ManagerOpinion}"
                : $"{audit.Note} | [Quản lý duyệt]: {request.ManagerOpinion}";
        }

        await _context.SaveChangesAsync(ct);
        return MapToDto(audit);
    }

    private async Task<InventoryAudit?> FindAuditEntityAsync(string idOrCode, CancellationToken ct)
    {
        var query = _context.InventoryAudits
            .Include(a => a.Warehouse)
            .Include(a => a.AuditedByNavigation)
                .ThenInclude(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
            .Include(a => a.AuditDetails)
                .ThenInclude(d => d.Batch)
                    .ThenInclude(b => b.Herb);

        if (int.TryParse(idOrCode, out int id))
        {
            return await query.FirstOrDefaultAsync(a => a.AuditId == id, ct);
        }
        return await query.FirstOrDefaultAsync(a => a.AuditCode.ToLower() == idOrCode.ToLower(), ct);
    }

    private static InventoryAuditDto MapToDto(InventoryAudit a)
    {
        var details = a.AuditDetails.Select(d =>
        {
            decimal usable = d.ActualQuantity;
            if (!string.IsNullOrWhiteSpace(d.Reason) && d.Reason.Contains("[Tiêu hủy:"))
            {
                var match = System.Text.RegularExpressions.Regex.Match(d.Reason, @"\[Tiêu hủy:\s*([\d\.]+)\s*(?:kg|g)?\]");
                if (match.Success && decimal.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out decimal destroyVal))
                {
                    usable = Math.Max(0, d.ActualQuantity - destroyVal);
                }
            }
            var disc = usable - d.SystemQuantity;
            string resolution = disc == 0 ? "Khớp" : (disc < 0 ? "Điều chỉnh giảm" : "Điều chỉnh tăng");

            return new AuditDetailDto
            {
                AuditDetailId = d.AuditDetailId,
                AuditId = d.AuditId,
                BatchId = d.BatchId,
                BatchNumber = d.Batch?.BatchNumber ?? $"LO-{d.BatchId}",
                HerbId = d.Batch?.HerbId ?? 0,
                HerbCode = d.Batch?.Herb?.HerbCode ?? "VT000",
                HerbName = d.Batch?.Herb?.CommonName ?? "Vị thuốc",
                Unit = d.Batch?.Herb?.Unit ?? "kg",
                Location = a.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm",
                SystemQuantity = d.SystemQuantity,
                ActualQuantity = d.ActualQuantity,
                Discrepancy = disc,
                Reason = d.Reason,
                ResolutionStatus = resolution
            };
        }).ToList();

        int discrepancyCount = details.Count(d => d.Discrepancy != 0);

        var rawRole = a.AuditedByNavigation?.UserRoles?.Select(ur => ur.Role.RoleName).FirstOrDefault() ?? "INVENTORY_STAFF";
        var roleLabel = rawRole switch
        {
            "ADMIN" => "Quản trị viên",
            "MANAGER" => "Quản lý phòng khám",
            "INVENTORY_STAFF" => "Nhân viên kho",
            "DOCTOR" => "Bác sĩ",
            "HERBALIST" => "Dược sĩ / Bốc thuốc",
            "CASHIER" => "Thu ngân",
            "RECEPTION_STAFF" => "Tiếp tân",
            _ => rawRole
        };

        string scope = "Toàn kho";
        if (!string.IsNullOrEmpty(a.Note) && a.Note.Contains("[Phạm vi:"))
        {
            var match = System.Text.RegularExpressions.Regex.Match(a.Note, @"\[Phạm vi:\s*([^\]]+)\]");
            if (match.Success)
            {
                scope = match.Groups[1].Value.Trim();
            }
        }

        return new InventoryAuditDto
        {
            AuditId = a.AuditId,
            AuditCode = a.AuditCode,
            WarehouseId = a.WarehouseId,
            WarehouseName = a.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm",
            AuditedBy = a.AuditedBy,
            AuditorName = a.AuditedByNavigation?.FullName ?? $"User #{a.AuditedBy}",
            AuditorRole = roleLabel,
            AuditDate = a.AuditDate,
            Status = a.Status,
            Note = a.Note,
            Scope = scope,
            TotalItems = details.Count,
            DiscrepancyItems = discrepancyCount,
            Details = details
        };
    }

    private async Task EnsureSeedAuditsAsync(CancellationToken ct)
    {
        if (await _context.InventoryAudits.AnyAsync(ct))
            return;

        var warehouse = await _context.Warehouses.FirstOrDefaultAsync(ct);
        if (warehouse == null) return;

        var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == 1006, ct)
            ?? await _context.Users.FirstOrDefaultAsync(ct);
        if (user == null) return;

        var batches = await _context.Batches.Include(b => b.Herb).Take(4).ToListAsync(ct);
        if (batches.Count == 0) return;

        // Seed KK00008 (Chờ duyệt / Đang đếm)
        var audit8 = new InventoryAudit
        {
            AuditCode = "KK00008",
            WarehouseId = warehouse.WarehouseId,
            AuditedBy = user.UserId,
            AuditDate = new DateTime(2026, 10, 21, 8, 0, 0, DateTimeKind.Utc),
            Status = "Chờ duyệt",
            Note = "Thông tin đối chiếu thực tế"
        };
        _context.InventoryAudits.Add(audit8);
        await _context.SaveChangesAsync(ct);

        for (int i = 0; i < batches.Count; i++)
        {
            var b = batches[i];
            decimal actual = b.CurrentQuantity;
            if (i == 0) actual = Math.Max(0, b.CurrentQuantity - 0.05m); // diff -0.05
            if (i == 2) actual = b.CurrentQuantity + 0.01m; // diff +0.01

            _context.AuditDetails.Add(new AuditDetail
            {
                AuditId = audit8.AuditId,
                BatchId = b.BatchId,
                SystemQuantity = b.CurrentQuantity,
                ActualQuantity = actual,
                Reason = i == 0 ? "Hao hụt bay hơi tự nhiên" : null
            });
        }

        // Seed KK00007 (Đã duyệt)
        var audit7 = new InventoryAudit
        {
            AuditCode = "KK00007",
            WarehouseId = warehouse.WarehouseId,
            AuditedBy = user.UserId,
            AuditDate = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc),
            Status = "Đã duyệt",
            Note = "Kiểm kê định kỳ đầu tháng 10/2026 | [Quản lý duyệt]: Đã đối soát khớp đúng thực tế"
        };
        _context.InventoryAudits.Add(audit7);
        await _context.SaveChangesAsync(ct);

        foreach (var b in batches)
        {
            _context.AuditDetails.Add(new AuditDetail
            {
                AuditId = audit7.AuditId,
                BatchId = b.BatchId,
                SystemQuantity = b.CurrentQuantity,
                ActualQuantity = b.CurrentQuantity,
                Reason = null
            });
        }

        await _context.SaveChangesAsync(ct);
    }
}

