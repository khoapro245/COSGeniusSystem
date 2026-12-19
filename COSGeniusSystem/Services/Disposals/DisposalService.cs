using System.Text.RegularExpressions;
using COSGeniusSystem.Data;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Exceptions;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

public class DisposalService : IDisposalService
{
    private readonly ApplicationDbContext _context;

    public DisposalService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<DisposalDto>> GetDisposalsAsync(CancellationToken ct = default)
    {
        var list = await _context.Disposals
            .AsNoTracking()
            .Include(d => d.Warehouse)
            .Include(d => d.CreatedByNavigation)
            .Include(d => d.DisposalDetails)
                .ThenInclude(dd => dd.Batch)
                    .ThenInclude(b => b.Herb)
            .OrderByDescending(d => d.DisposalId)
            .ToListAsync(ct);

        return list.Select(MapToDto).ToList();
    }

    public async Task<DisposalDto?> GetDisposalByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .Include(d => d.Warehouse)
            .Include(d => d.CreatedByNavigation)
            .Include(d => d.DisposalDetails)
                .ThenInclude(dd => dd.Batch)
                    .ThenInclude(b => b.Herb)
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct);

        return item == null ? null : MapToDto(item);
    }

    public async Task<DisposalDto> CreateDisposalAsync(CreateDisposalRequest request, CancellationToken ct = default)
    {
        var auditMatch = !string.IsNullOrWhiteSpace(request.Reason)
            ? Regex.Match(request.Reason, @"KK\d+", RegexOptions.IgnoreCase)
            : Match.Empty;
        if (auditMatch.Success)
        {
            var auditCode = auditMatch.Value.ToUpperInvariant();
            var existingDisposal = await _context.Disposals
                .AsNoTracking()
                .Where(d => d.Status != "Từ chối" && d.Status != "Đã hủy" && d.Reason != null && d.Reason.Contains(auditCode))
                .Select(d => new { d.DisposalCode, d.Status })
                .FirstOrDefaultAsync(ct);
            if (existingDisposal != null)
            {
                throw new ConflictException($"Đợt kiểm kê {auditCode} đã có phiếu tiêu hủy ({existingDisposal.DisposalCode} - {existingDisposal.Status}), không thể tạo trùng.");
            }
        }

        var existingCodes = await _context.Disposals
            .Select(d => d.DisposalCode)
            .ToListAsync(ct);

        int maxNum = 10;
        foreach (var c in existingCodes)
        {
            var match = Regex.Match(c, @"TH(\d+)");
            if (match.Success && int.TryParse(match.Groups[1].Value, out int num))
            {
                if (num > maxNum) maxNum = num;
            }
        }

        string nextCode = !string.IsNullOrWhiteSpace(request.DisposalCode)
            ? request.DisposalCode
            : $"TH{maxNum + 1:D5}";

        var creatorId = request.CreatedBy ?? 15;
        var entity = new Disposal
        {
            DisposalCode = nextCode,
            WarehouseId = request.WarehouseId > 0 ? request.WarehouseId : 1,
            CreatedBy = creatorId,
            DisposalDate = DateTime.Now,
            Reason = request.Reason ?? "Đề xuất tiêu hủy dược liệu",
            Status = string.IsNullOrWhiteSpace(request.Status) ? "Chờ tiêu hủy" : request.Status
        };

        if (request.Items != null && request.Items.Count > 0)
        {
            foreach (var it in request.Items)
            {
                entity.DisposalDetails.Add(new DisposalDetail
                {
                    BatchId = it.BatchId,
                    DisposalQuantity = it.DisposalQuantity,
                    Notes = it.Notes
                });
            }
        }

        _context.Disposals.Add(entity);
        await _context.SaveChangesAsync(ct);

        return await GetDisposalByIdOrCodeAsync(entity.DisposalCode, ct)
            ?? throw new InvalidOperationException("The newly created disposal could not be loaded.");
    }

    public async Task<DisposalDto> ApproveDisposalAsync(string idOrCode, ApproveDisposalRequest request, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .Include(d => d.DisposalDetails)
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct)
            ?? throw new NotFoundException($"Disposal '{idOrCode}' was not found.");

        item.Status = "Đã duyệt / Chờ hủy";
        var nowStr = DateTime.Now.ToString("dd/MM/yyyy · HH:mm");
        var approver = !string.IsNullOrWhiteSpace(request.ApproverName) ? request.ApproverName : "Quản lý phòng khám";
        var note = !string.IsNullOrWhiteSpace(request.ApprovalNote) ? request.ApprovalNote : "Đồng ý tiêu hủy theo số lượng kiểm kê.";

        // Append approval tag
        item.Reason = $"{StripTags(item.Reason)} [Duyệt bởi: {approver} | {nowStr} | {note}]";

        await _context.SaveChangesAsync(ct);
        return (await GetDisposalByIdOrCodeAsync(item.DisposalCode, ct))!;
    }

    public async Task<DisposalDto> RejectDisposalAsync(string idOrCode, string? reason, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct)
            ?? throw new NotFoundException($"Disposal '{idOrCode}' was not found.");

        item.Status = "Từ chối";
        if (!string.IsNullOrWhiteSpace(reason))
        {
            item.Reason = $"{StripTags(item.Reason)} [Từ chối: {reason}]";
        }

        await _context.SaveChangesAsync(ct);
        return (await GetDisposalByIdOrCodeAsync(item.DisposalCode, ct))!;
    }

    public async Task<DisposalDto> ExecuteDisposalAsync(string idOrCode, ExecuteDisposalRequest request, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .Include(d => d.DisposalDetails)
                .ThenInclude(dd => dd.Batch)
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct)
            ?? throw new NotFoundException($"Disposal '{idOrCode}' was not found.");

        await AuditInventoryLock.EnsureHerbsAvailableAsync(
            _context,
            item.DisposalDetails.Where(detail => detail.Batch != null).Select(detail => detail.Batch.HerbId),
            ct);

        item.Status = "Hoàn thành";
        var nowStr = DateTime.Now.ToString("dd/MM/yyyy · HH:mm");
        var executor = !string.IsNullOrWhiteSpace(request.ExecutorName) ? request.ExecutorName : "Nhân viên kho";
        var note = !string.IsNullOrWhiteSpace(request.ExecutionNote) ? request.ExecutionNote : "Đã hoàn thành tiêu hủy thực tế.";

        item.Reason = $"{StripTags(item.Reason)} [Đã tiêu hủy bởi: {executor} | {nowStr} | {note}]";

        // Deduct actual quantity from Batch
        foreach (var detail in item.DisposalDetails)
        {
            if (detail.Batch != null)
            {
                detail.Batch.CurrentQuantity = Math.Max(0m, detail.Batch.CurrentQuantity - detail.DisposalQuantity);
            }
        }

        await _context.SaveChangesAsync(ct);
        return (await GetDisposalByIdOrCodeAsync(item.DisposalCode, ct))!;
    }

    public async Task<DisposalDto> StartDisposalAsync(string idOrCode, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct)
            ?? throw new NotFoundException($"Disposal '{idOrCode}' was not found.");

        if (item.Status != "Chờ tiêu hủy" && item.Status != "Đã duyệt / Chờ hủy")
        {
            throw new ConflictException($"Không thể tiến hành tiêu hủy phiếu đang ở trạng thái '{item.Status}'.");
        }

        item.Status = "Đang tiêu hủy";
        await _context.SaveChangesAsync(ct);
        return (await GetDisposalByIdOrCodeAsync(item.DisposalCode, ct))!;
    }

    public async Task DeleteDisposalAsync(string idOrCode, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.Disposals
            .Include(d => d.DisposalDetails)
            .FirstOrDefaultAsync(d => (isNumeric && d.DisposalId == id) || d.DisposalCode == idOrCode, ct)
            ?? throw new NotFoundException($"Disposal '{idOrCode}' was not found.");

        // Chỉ cho phép xóa phiếu ở trạng thái Chờ tiêu hủy; không cho xóa khi Đang tiêu hủy hoặc Hoàn thành
        if (item.Status == "Đang tiêu hủy" || item.Status == "Hoàn thành" || item.Status == "Đã tiêu hủy" ||
            (item.Status != "Chờ tiêu hủy" && item.Status != "Đã duyệt / Chờ hủy"))
        {
            throw new ConflictException($"Không thể xóa phiếu tiêu hủy đang ở trạng thái '{item.Status}'. Chỉ được xóa phiếu ở trạng thái Chờ tiêu hủy.");
        }

        if (item.DisposalDetails.Count > 0)
        {
            _context.DisposalDetails.RemoveRange(item.DisposalDetails);
        }
        _context.Disposals.Remove(item);
        await _context.SaveChangesAsync(ct);
    }

    private static string StripTags(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        return Regex.Replace(text, @"\[.*?\]", "").Trim();
    }

    private static DisposalDto MapToDto(Disposal entity)
    {
        string? approverName = null;
        string? approvedDate = null;
        string? approvalNote = null;
        string? executorName = null;
        string? executedDate = null;
        string? executionNote = null;

        var text = entity.Reason ?? string.Empty;
        var approveMatch = Regex.Match(text, @"\[Duyệt bởi:\s*([^\|]+)\s*\|\s*([^\|]+)\s*\|\s*([^\]]+)\]");
        if (approveMatch.Success)
        {
            approverName = approveMatch.Groups[1].Value.Trim();
            approvedDate = approveMatch.Groups[2].Value.Trim();
            approvalNote = approveMatch.Groups[3].Value.Trim();
        }

        var executeMatch = Regex.Match(text, @"\[Đã tiêu hủy bởi:\s*([^\|]+)\s*\|\s*([^\|]+)\s*\|\s*([^\]]+)\]");
        if (executeMatch.Success)
        {
            executorName = executeMatch.Groups[1].Value.Trim();
            executedDate = executeMatch.Groups[2].Value.Trim();
            executionNote = executeMatch.Groups[3].Value.Trim();
        }

        return new DisposalDto
        {
            DisposalId = entity.DisposalId,
            DisposalCode = entity.DisposalCode,
            WarehouseId = entity.WarehouseId,
            WarehouseName = entity.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm",
            CreatedBy = entity.CreatedBy,
            CreatorName = entity.CreatedByNavigation?.FullName ?? "Nhan Vien Kho",
            DisposalDate = entity.DisposalDate,
            Reason = StripTags(entity.Reason),
            Status = entity.Status,
            ApproverName = approverName,
            ApprovedDate = approvedDate,
            ApprovalNote = approvalNote,
            ExecutorName = executorName,
            ExecutedDate = executedDate,
            ExecutionNote = executionNote,
            Details = (entity.DisposalDetails ?? new List<DisposalDetail>()).Select(d => new DisposalDetailDto
            {
                DisposalDetailId = d.DisposalDetailId,
                DisposalId = d.DisposalId,
                BatchId = d.BatchId,
                BatchNumber = d.Batch?.BatchNumber ?? $"Lô {d.BatchId}",
                HerbId = d.Batch?.HerbId ?? 0,
                HerbCode = d.Batch?.Herb?.HerbCode ?? string.Empty,
                HerbName = d.Batch?.Herb?.CommonName ?? "Dược liệu",
                Unit = d.Batch?.Herb?.Unit ?? "g",
                Location = d.Batch?.Location ?? d.Batch?.Warehouse?.WarehouseName ?? "Kho Dược liệu",
                CurrentStock = d.Batch?.CurrentQuantity ?? 0m,
                DisposalQuantity = d.DisposalQuantity,
                ExpiryDate = d.Batch?.ExpiryDate.ToString("dd/MM/yyyy"),
                Notes = d.Notes
            }).ToList()
        };
    }
}

