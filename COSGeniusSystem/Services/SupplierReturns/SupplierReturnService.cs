using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using COSGeniusSystem.Data;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Exceptions;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

public class SupplierReturnService : ISupplierReturnService
{
    private readonly ApplicationDbContext _context;

    public SupplierReturnService(ApplicationDbContext context)
    {
        _context = context;
    }

    private static readonly HashSet<string> AllowedReasonCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Nhà sản xuất / NCC thu hồi (Recall)",
        "Đổi trả hàng cận date theo hợp đồng nguyên tắc",
        "Khác"
    };

    public async Task<List<SupplierReturnDto>> GetSupplierReturnsAsync(CancellationToken ct = default)
    {
        var list = await _context.SupplierReturns
            .AsNoTracking()
            .Include(r => r.SupplierReturnDetails)
            .OrderByDescending(r => r.ReturnId)
            .ToListAsync(ct);

        var unitMap = await GetReturnDetailUnitMapAsync(list, ct);
        return list.Select(r => MapToDto(r, unitMap)).ToList();
    }

    public async Task<SupplierReturnDto?> GetSupplierReturnByIdOrCodeAsync(string idOrCode, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.SupplierReturns
            .Include(r => r.SupplierReturnDetails)
            .FirstOrDefaultAsync(r => (isNumeric && r.ReturnId == id) || r.ReturnCode == idOrCode, ct);

        if (item == null) return null;
        var unitMap = await GetReturnDetailUnitMapAsync(new[] { item }, ct);
        return MapToDto(item, unitMap);
    }

    public async Task<SupplierReturnDto> CreateSupplierReturnAsync(int userId, CreateSupplierReturnRequest request, CancellationToken ct = default)
    {
        if (request.Items == null || request.Items.Count == 0)
        {
            throw new BadRequestException("Phiếu đề nghị trả nhà cung cấp phải có ít nhất 1 vị thuốc.");
        }

        // Validate reason category strictly to the 3 allowed values
        var matchedCategory = AllowedReasonCategories.FirstOrDefault(c => c.Equals(request.ReasonCategory, StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(matchedCategory))
        {
            throw new BadRequestException("Lý do trả chỉ được chọn trong 3 mục: 'Nhà sản xuất / NCC thu hồi (Recall)', 'Đổi trả hàng cận date theo hợp đồng nguyên tắc', 'Khác'.");
        }

        // Generate next ReturnCode PTxxxxx
        var existingCodes = await _context.SupplierReturns
            .Select(r => r.ReturnCode)
            .ToListAsync(ct);

        int maxNum = 3;
        foreach (var c in existingCodes)
        {
            var match = Regex.Match(c, @"\d+");
            if (match.Success && int.TryParse(match.Value, out int num))
            {
                if (num > maxNum) maxNum = num;
            }
        }
        string returnCode = request.ReturnCode?.Trim() ?? $"PT{maxNum + 1:D5}";

        decimal totalVal = request.Items.Sum(i => i.ReturnQuantity * i.UnitPrice);

        int warehouseId = await ResolveWarehouseIdAsync(request.WarehouseId, ct);
        int createdBy = await ResolveRequiredUserIdAsync(userId, 1, ct);
        int? receiptId = await ResolveReceiptIdAsync(request.ReceiptId, ct);

        var newReturn = new SupplierReturn
        {
            ReturnCode = returnCode,
            SupplierName = request.SupplierName,
            ReceiptId = receiptId,
            ReceiptCode = request.ReceiptCode,
            BatchCode = request.BatchCode,
            WarehouseId = warehouseId,
            CreatedBy = createdBy,
            CreatedByName = request.CreatedByName ?? "Trần Văn Bình (Thủ kho)",
            CreatedDate = DateTime.Now,
            TotalReturnQuantity = 0m,
            TotalReturnValue = totalVal,
            ReasonCategory = matchedCategory,
            ReasonNote = request.ReasonNote ?? matchedCategory,
            VehicleNumber = request.VehicleNumber,
            ReceiverName = request.ReceiverName,
            Status = "Đề nghị trả",
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
        };

        foreach (var it in request.Items)
        {
            DateOnly? exp = null;
            if (!string.IsNullOrWhiteSpace(it.ExpiryDate))
            {
                if (DateOnly.TryParse(it.ExpiryDate, out var d)) exp = d;
                else if (DateTime.TryParse(it.ExpiryDate, out var dt)) exp = DateOnly.FromDateTime(dt);
            }

            int? herbId = it.HerbId is > 0 ? it.HerbId : null;
            string? herbCode = it.HerbCode;
            int? batchId = it.BatchId is > 0 ? it.BatchId : null;

            if (herbId.HasValue && !await _context.Herbs.AnyAsync(h => h.HerbId == herbId.Value, ct))
            {
                herbId = null;
            }

            if (batchId.HasValue && !await _context.Batches.AnyAsync(b => b.BatchId == batchId.Value, ct))
            {
                batchId = null;
            }

            // 1. Resolve Herb
            if ((!herbId.HasValue || string.IsNullOrWhiteSpace(herbCode)) && !string.IsNullOrWhiteSpace(it.HerbName))
            {
                var matchedHerb = await _context.Herbs.FirstOrDefaultAsync(h => h.CommonName == it.HerbName || h.HerbCode == it.HerbCode, ct);
                if (matchedHerb != null)
                {
                    herbId ??= matchedHerb.HerbId;
                    herbCode ??= matchedHerb.HerbCode;
                }
            }

            // 2. Resolve Batch
            if (!batchId.HasValue && herbId.HasValue)
            {
                if (!string.IsNullOrWhiteSpace(it.SupplierBatchCode))
                {
                    var matchedBatch = await _context.Batches.FirstOrDefaultAsync(b => b.HerbId == herbId.Value && b.SupplierBatchCode == it.SupplierBatchCode, ct);
                    if (matchedBatch != null)
                    {
                        batchId = matchedBatch.BatchId;
                    }
                }

                if (!batchId.HasValue)
                {
                    var matchedBatch = await _context.Batches
                        .Where(b => b.HerbId == herbId.Value && b.CurrentQuantity >= it.ReturnQuantity)
                        .OrderBy(b => b.ExpiryDate)
                        .FirstOrDefaultAsync(ct);
                    if (matchedBatch != null)
                    {
                        batchId = matchedBatch.BatchId;
                    }
                }
            }

            newReturn.SupplierReturnDetails.Add(new SupplierReturnDetail
            {
                BatchId = batchId,
                HerbId = herbId,
                HerbCode = herbCode,
                HerbName = it.HerbName,
                SupplierBatchCode = it.SupplierBatchCode,
                ExpiryDate = exp,
                AvailableQuantity = it.AvailableQuantity,
                ReturnQuantity = it.ReturnQuantity,
                UnitPrice = it.UnitPrice,
                LineTotal = it.ReturnQuantity * it.UnitPrice,
                Reason = it.Reason ?? matchedCategory,
                OriginalReceiptCode = it.OriginalReceiptCode ?? request.ReceiptCode,
            });
        }

        var returnBatchIds = newReturn.SupplierReturnDetails.Where(d => d.BatchId.HasValue).Select(d => d.BatchId!.Value).Distinct().ToArray();
        var returnHerbIds = newReturn.SupplierReturnDetails.Where(d => d.HerbId.HasValue).Select(d => d.HerbId!.Value).Distinct().ToArray();
        var returnBatchUnits = await _context.Batches.AsNoTracking().Where(b => returnBatchIds.Contains(b.BatchId))
            .Select(b => new { b.BatchId, b.Herb.Unit }).ToDictionaryAsync(x => x.BatchId, x => x.Unit, ct);
        var returnHerbUnits = await _context.Herbs.AsNoTracking().Where(h => returnHerbIds.Contains(h.HerbId))
            .Select(h => new { h.HerbId, h.Unit }).ToDictionaryAsync(x => x.HerbId, x => x.Unit, ct);
        newReturn.TotalReturnQuantity = newReturn.SupplierReturnDetails.Sum(d => ToGrams(
            d.ReturnQuantity,
            d.BatchId.HasValue && returnBatchUnits.TryGetValue(d.BatchId.Value, out var batchUnit) ? batchUnit :
            d.HerbId.HasValue && returnHerbUnits.TryGetValue(d.HerbId.Value, out var herbUnit) ? herbUnit : "g"));

        _context.SupplierReturns.Add(newReturn);
        await _context.SaveChangesAsync(ct);

        return (await GetSupplierReturnByIdOrCodeAsync(newReturn.ReturnCode, ct))!;
    }

    public async Task<SupplierReturnDto> ApproveSupplierReturnAsync(int userId, string idOrCode, ApproveSupplierReturnRequest request, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.SupplierReturns
            .Include(r => r.SupplierReturnDetails)
            .FirstOrDefaultAsync(r => (isNumeric && r.ReturnId == id) || r.ReturnCode == idOrCode, ct);

        if (item == null)
        {
            throw new NotFoundException($"Không tìm thấy phiếu trả nhà cung cấp '{idOrCode}'.");
        }

        item.Status = "Đủ điều kiện bàn giao";
        item.ApprovedBy = await ResolveOptionalUserIdAsync(userId, 12, ct);
        item.ApprovedByName = request.ApproverName ?? "Quản Lý Phòng Khám";
        item.ApprovedDate = DateTime.Now;
        item.ApprovalNote = request.ApprovalNote ?? "Đã kiểm tra và phê duyệt xuất trả nhà cung cấp.";
        if (!string.IsNullOrWhiteSpace(request.VehicleNumber)) item.VehicleNumber = request.VehicleNumber.Trim();
        if (!string.IsNullOrWhiteSpace(request.ReceiverName)) item.ReceiverName = request.ReceiverName.Trim();
        item.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync(ct);
        return (await GetSupplierReturnByIdOrCodeAsync(item.ReturnCode, ct))!;
    }

    public async Task<SupplierReturnDto> RejectSupplierReturnAsync(int userId, string idOrCode, RejectSupplierReturnRequest request, CancellationToken ct = default)
    {
        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.SupplierReturns
            .Include(r => r.SupplierReturnDetails)
            .FirstOrDefaultAsync(r => (isNumeric && r.ReturnId == id) || r.ReturnCode == idOrCode, ct);

        if (item == null)
        {
            throw new NotFoundException($"Không tìm thấy phiếu trả nhà cung cấp '{idOrCode}'.");
        }

        item.Status = "Từ chối";
        item.RejectionReason = request.Reason;
        item.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync(ct);
        return (await GetSupplierReturnByIdOrCodeAsync(item.ReturnCode, ct))!;
    }

    public async Task<SupplierReturnDto> HandoverSupplierReturnAsync(int userId, string idOrCode, HandoverSupplierReturnRequest request, CancellationToken ct = default)
    {
        using var transaction = await _context.Database.BeginTransactionAsync(ct);

        var isNumeric = int.TryParse(idOrCode, out int id);
        var item = await _context.SupplierReturns
            .Include(r => r.SupplierReturnDetails)
            .FirstOrDefaultAsync(r => (isNumeric && r.ReturnId == id) || r.ReturnCode == idOrCode, ct);

        if (item == null)
        {
            throw new NotFoundException($"Không tìm thấy phiếu trả nhà cung cấp '{idOrCode}'.");
        }

        if (item.Status == "Đã xuất trả")
        {
            throw new BadRequestException($"Phiếu trả '{idOrCode}' đã được xuất trả trước đó.");
        }

        if (item.Status == "Từ chối")
        {
            throw new BadRequestException($"Phiếu trả '{idOrCode}' đã bị từ chối, không thể xuất trả.");
        }

        item.Status = "Đã xuất trả";
        item.HandedOverBy = await ResolveOptionalUserIdAsync(userId, 1, ct);
        item.HandedOverByName = request.HandedOverByName ?? "Trần Văn Bình (Thủ kho)";
        item.HandedOverDate = DateTime.Now;
        item.HandoverNote = request.HandoverNote ?? "Đã bàn giao thực tế đúng số lượng cho đại diện nhà cung cấp.";
        item.UpdatedAt = DateTime.Now;

        // Trừ tồn kho thực tế của các lô thuốc tương ứng trong CSDL
        foreach (var d in item.SupplierReturnDetails)
        {
            if (d.BatchId is <= 0) d.BatchId = null;
            if (d.HerbId is <= 0) d.HerbId = null;

            Batch? batch = null;
            if (d.BatchId.HasValue)
            {
                batch = await _context.Batches.FindAsync(new object[] { d.BatchId.Value }, ct);
                if (batch == null) d.BatchId = null;
            }

            if (batch == null)
            {
                var herbId = d.HerbId;
                if (!herbId.HasValue && !string.IsNullOrWhiteSpace(d.HerbName))
                {
                    var herb = await _context.Herbs.FirstOrDefaultAsync(h => h.CommonName == d.HerbName || h.HerbCode == d.HerbCode, ct);
                    if (herb != null)
                    {
                        herbId = herb.HerbId;
                        d.HerbId = herb.HerbId;
                        d.HerbCode = herb.HerbCode;
                    }
                }

                if (herbId.HasValue && !string.IsNullOrWhiteSpace(d.SupplierBatchCode))
                {
                    batch = await _context.Batches.FirstOrDefaultAsync(b => b.HerbId == herbId.Value && b.SupplierBatchCode == d.SupplierBatchCode, ct);
                }

                if (batch == null && herbId.HasValue)
                {
                    batch = await _context.Batches
                        .Where(b => b.HerbId == herbId.Value && b.CurrentQuantity >= d.ReturnQuantity)
                        .OrderBy(b => b.ExpiryDate)
                        .FirstOrDefaultAsync(ct);
                }

                if (batch == null && !string.IsNullOrWhiteSpace(d.SupplierBatchCode))
                {
                    batch = await _context.Batches.FirstOrDefaultAsync(b => b.SupplierBatchCode == d.SupplierBatchCode, ct);
                }
            }

            if (batch != null)
            {
                await AuditInventoryLock.EnsureHerbsAvailableAsync(_context, new[] { batch.HerbId }, ct);
                d.BatchId = batch.BatchId;
                batch.CurrentQuantity = Math.Max(0, batch.CurrentQuantity - d.ReturnQuantity);
            }
        }

        await _context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return (await GetSupplierReturnByIdOrCodeAsync(item.ReturnCode, ct))!;
    }

    private async Task<int> ResolveWarehouseIdAsync(int requestedWarehouseId, CancellationToken ct)
    {
        if (requestedWarehouseId > 0)
        {
            if (await _context.Warehouses.AnyAsync(w => w.WarehouseId == requestedWarehouseId, ct))
                return requestedWarehouseId;

            throw new BadRequestException($"Kho có ID '{requestedWarehouseId}' không tồn tại trong hệ thống.");
        }

        var defaultWarehouseId = await _context.Warehouses
            .OrderBy(w => w.WarehouseId == 1 ? 0 : 1)
            .ThenBy(w => w.WarehouseId)
            .Select(w => (int?)w.WarehouseId)
            .FirstOrDefaultAsync(ct);

        if (!defaultWarehouseId.HasValue)
            throw new BadRequestException("Hệ thống chưa có kho hợp lệ để tạo phiếu trả nhà cung cấp.");

        return defaultWarehouseId.Value;
    }

    private async Task<int?> ResolveReceiptIdAsync(int? requestedReceiptId, CancellationToken ct)
    {
        if (requestedReceiptId is not > 0)
            return null;

        if (await _context.GoodsReceipts.AnyAsync(g => g.ReceiptId == requestedReceiptId.Value, ct))
            return requestedReceiptId.Value;

        throw new BadRequestException($"Phiếu nhập kho có ID '{requestedReceiptId.Value}' không tồn tại trong hệ thống.");
    }

    private async Task<int> ResolveRequiredUserIdAsync(int userId, int fallbackUserId, CancellationToken ct)
    {
        var resolved = await ResolveOptionalUserIdAsync(userId, fallbackUserId, ct);
        if (!resolved.HasValue)
            throw new BadRequestException("Không tìm thấy người dùng hợp lệ trong hệ thống.");

        return resolved.Value;
    }

    private async Task<int?> ResolveOptionalUserIdAsync(int userId, int fallbackUserId, CancellationToken ct)
    {
        if (userId > 0 && await _context.Users.AnyAsync(u => u.UserId == userId, ct))
            return userId;

        if (fallbackUserId > 0 && await _context.Users.AnyAsync(u => u.UserId == fallbackUserId, ct))
            return fallbackUserId;

        return await _context.Users
            .OrderBy(u => u.UserId)
            .Select(u => (int?)u.UserId)
            .FirstOrDefaultAsync(ct);
    }

    private async Task<Dictionary<int, string>> GetReturnDetailUnitMapAsync(IEnumerable<SupplierReturn> returns, CancellationToken ct)
    {
        var batchIds = returns.SelectMany(r => r.SupplierReturnDetails).Where(d => d.BatchId.HasValue)
            .Select(d => d.BatchId!.Value).Distinct().ToArray();
        var herbIds = returns.SelectMany(r => r.SupplierReturnDetails).Where(d => d.HerbId.HasValue)
            .Select(d => d.HerbId!.Value).Distinct().ToArray();
        var byBatch = await _context.Batches.AsNoTracking().Where(b => batchIds.Contains(b.BatchId))
            .Select(b => new { b.BatchId, b.Herb.Unit }).ToDictionaryAsync(x => x.BatchId, x => x.Unit, ct);
        var byHerb = await _context.Herbs.AsNoTracking().Where(h => herbIds.Contains(h.HerbId))
            .Select(h => new { h.HerbId, h.Unit }).ToDictionaryAsync(x => x.HerbId, x => x.Unit, ct);
        return returns.SelectMany(r => r.SupplierReturnDetails).ToDictionary(d => d.ReturnDetailId, d =>
            d.BatchId.HasValue && byBatch.TryGetValue(d.BatchId.Value, out var batchUnit) ? batchUnit :
            d.HerbId.HasValue && byHerb.TryGetValue(d.HerbId.Value, out var herbUnit) ? herbUnit : "g");
    }

    private static SupplierReturnDto MapToDto(SupplierReturn r, IReadOnlyDictionary<int, string> unitMap)
    {
        return new SupplierReturnDto
        {
            ReturnId = r.ReturnId,
            ReturnCode = r.ReturnCode,
            SupplierName = r.SupplierName,
            ReceiptId = r.ReceiptId,
            ReceiptCode = r.ReceiptCode,
            BatchCode = r.BatchCode,
            WarehouseId = r.WarehouseId,
            CreatedBy = r.CreatedBy,
            CreatedByName = r.CreatedByName,
            CreatedDate = r.CreatedDate.ToString("dd/MM/yyyy"),
            TotalReturnQuantity = r.SupplierReturnDetails.Sum(d => ToGrams(
                d.ReturnQuantity, unitMap.GetValueOrDefault(d.ReturnDetailId, "g"))),
            TotalReturnValue = r.TotalReturnValue,
            ReasonCategory = r.ReasonCategory,
            ReasonNote = r.ReasonNote,
            Status = r.Status,
            ApprovedBy = r.ApprovedBy,
            ApprovedByName = r.ApprovedByName,
            ApprovedDate = r.ApprovedDate?.ToString("dd/MM/yyyy"),
            ApprovalNote = r.ApprovalNote,
            VehicleNumber = r.VehicleNumber,
            ReceiverName = r.ReceiverName,
            HandedOverBy = r.HandedOverBy,
            HandedOverByName = r.HandedOverByName,
            HandedOverDate = r.HandedOverDate?.ToString("dd/MM/yyyy"),
            HandoverNote = r.HandoverNote,
            RejectionReason = r.RejectionReason,
            Details = r.SupplierReturnDetails.Select(d => new SupplierReturnDetailDto
            {
                ReturnDetailId = d.ReturnDetailId,
                ReturnId = d.ReturnId,
                BatchId = d.BatchId,
                HerbId = d.HerbId,
                HerbCode = d.HerbCode,
                HerbName = d.HerbName,
                Unit = unitMap.GetValueOrDefault(d.ReturnDetailId, "g"),
                SupplierBatchCode = d.SupplierBatchCode,
                ExpiryDate = d.ExpiryDate?.ToString("dd/MM/yyyy"),
                AvailableQuantity = d.AvailableQuantity,
                ReturnQuantity = d.ReturnQuantity,
                UnitPrice = d.UnitPrice,
                LineTotal = d.LineTotal,
                Reason = d.Reason,
                OriginalReceiptCode = d.OriginalReceiptCode,
            }).ToList()
        };
    }

    private static decimal ToGrams(decimal quantity, string unit) =>
        string.Equals(unit, "kg", StringComparison.OrdinalIgnoreCase) ? quantity * 1000m : quantity;
}

