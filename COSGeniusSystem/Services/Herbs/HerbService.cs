using COSGeniusSystem.Data;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace COSGeniusSystem.Services;

public class HerbService : IHerbService
{
    private readonly ApplicationDbContext _context;

    public HerbService(ApplicationDbContext context)
    {
        _context = context;
    }

    // ─── API-TU-01 ────────────────────────────────────────────────────────────
    public async Task<List<HerbResponseDto>> GetHerbsAsync(HerbFilterQuery query, CancellationToken ct = default)
    {
        var q = _context.Herbs.AsNoTracking();

        // Lọc IsActive (mặc định true nếu client không truyền)
        if (query.IsActive.HasValue)
            q = q.Where(h => h.IsActive == query.IsActive.Value);

        // Lọc theo TasteProperties (tính chất / quy kinh)
        if (!string.IsNullOrWhiteSpace(query.TasteProperties))
            q = q.Where(h => h.TasteProperties != null
                && h.TasteProperties.ToLower().Contains(query.TasteProperties.ToLower()));

        // Tìm kiếm tương đối theo CommonName hoặc HerbCode
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.ToLower();
            q = q.Where(h =>
                h.CommonName.ToLower().Contains(keyword) ||
                h.HerbCode.ToLower().Contains(keyword));
        }

        // Phân trang
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize < 1 ? 10 : query.PageSize;

        var herbs = await q
            .OrderBy(h => h.CommonName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(h => new HerbResponseDto
            {
                HerbId = h.HerbId,
                HerbCode = h.HerbCode,
                CommonName = h.CommonName,
                ScientificName = h.ScientificName,
                Unit = h.Unit,
                TasteProperties = h.TasteProperties,
                StandardPrice = h.StandardPrice,
                // [hieppm] Start: Mapping LastImportPrice & CurrentStock
                LastImportPrice = h.LastImportPrice,
                CurrentStock = h.Batches.Where(b => b.Status == "Đạt chuẩn" || b.CurrentQuantity > 0).Sum(b => (decimal?)b.CurrentQuantity) ?? 0,
                // [hieppm] End
                IsActive = h.IsActive
            })
            .ToListAsync(ct);

        if (herbs.Count > 0)
        {
            var herbIds = herbs.Select(h => h.HerbId).ToList();
            var stockMap = await COSGeniusSystem.Services.Herbs.HerbStockHelper.GetStockMapAsync(_context, herbIds, null, ct);
            foreach (var h in herbs)
            {
                if (stockMap.TryGetValue(h.HerbId, out var info))
                {
                    h.AvailableStock = info.AvailableStock;
                    if (info.PhysicalStock > 0) h.CurrentStock = info.PhysicalStock;
                }
            }
        }

        return herbs;
    }

    // ─── API-TU-02 ────────────────────────────────────────────────────────────
    public async Task<HerbDetailDto?> GetHerbByIdAsync(int id)
    {
        var herb = await _context.Herbs
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.HerbId == id);

        if (herb is null)
            return null;

        var stockMap = await COSGeniusSystem.Services.Herbs.HerbStockHelper.GetStockMapAsync(_context, new[] { id }, null);
        var stockInfo = stockMap.GetValueOrDefault(id);

        return new HerbDetailDto
        {
            HerbId = herb.HerbId,
            HerbCode = herb.HerbCode,
            CommonName = herb.CommonName,
            ScientificName = herb.ScientificName,
            Unit = herb.Unit,
            TasteProperties = herb.TasteProperties,
            StandardPrice = herb.StandardPrice,
            // [hieppm] Start: Mapping LastImportPrice
            LastImportPrice = herb.LastImportPrice,
            // [hieppm] End
            CurrentStock = stockInfo?.PhysicalStock ?? 0m,
            AvailableStock = stockInfo?.AvailableStock ?? 0m,
            MinThreshold = herb.MinThreshold,
            IsActive = herb.IsActive,
            HasUnitTransactions = await HasUnitTransactionsAsync(id)
        };
    }

    // ─── API-TU-03 ────────────────────────────────────────────────────────────
    public async Task<(HerbResponseDto? Dto, string? ErrorMessage)> CreateHerbAsync(
        CreateHerbRequest request)
    {
        if (request.Unit is not ("g" or "kg"))
            return (null, "Unit must be g or kg.");

        // Validation: StandardPrice phải > 0
        if (request.StandardPrice <= 0)
            return (null, "Standard price must be greater than 0.");

        // Kiểm tra trùng HerbCode hoặc CommonName
        var isDuplicate = await _context.Herbs.AnyAsync(h =>
            h.HerbCode == request.HerbCode ||
            h.CommonName == request.CommonName);

        if (isDuplicate)
            return (null, "The herb code or name already exists.");

        var entity = new Herb
        {
            HerbCode = request.HerbCode,
            CommonName = request.CommonName,
            ScientificName = request.ScientificName,
            Unit = request.Unit,
            TasteProperties = request.TasteProperties,
            StandardPrice = request.StandardPrice,
            MinThreshold = request.MinThreshold,
            IsActive = true
        };

        _context.Herbs.Add(entity);
        await _context.SaveChangesAsync();

        return (ToResponseDto(entity), null);
    }

    // ─── API-TU-04 ────────────────────────────────────────────────────────────
    public async Task<(HerbResponseDto? Dto, string? ErrorMessage)> UpdateHerbAsync(
        int id, UpdateHerbRequest request)
    {
        if (request.Unit is not ("g" or "kg"))
            return (null, "Unit must be g or kg.");

        await using var transaction = _context.Database.IsRelational()
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var entity = await _context.Herbs
            .Include(h => h.Batches)
            .Include(h => h.Podetails)
            .Include(h => h.ImportRequestDetails)
            .Include(h => h.DispenseDetails)
            .Include(h => h.HerbalPrescriptionDetails)
            .FirstOrDefaultAsync(h => h.HerbId == id);
        if (entity is null)
            return (null, null); // null Dto → 404 ở Controller

        // Existing quantities and prices have no independent unit field. Once a
        // stock, order, request, dispensing or prescription record exists, changing
        // Herb.Unit would reinterpret historical values and is therefore unsafe.
        var hasTransactions = entity.Batches.Count > 0 ||
            entity.Podetails.Count > 0 ||
            entity.ImportRequestDetails.Count > 0 ||
            entity.DispenseDetails.Count > 0 ||
            entity.HerbalPrescriptionDetails.Count > 0 ||
            await _context.HerbalFormulaDetails.AnyAsync(x => x.HerbId == id) ||
            await _context.AuditDetails.AnyAsync(x => x.Batch.HerbId == id) ||
            await _context.DisposalDetails.AnyAsync(x => x.Batch.HerbId == id) ||
            await _context.ReceiptDetails.AnyAsync(x => x.Batch.HerbId == id) ||
            await _context.ReceiptHistories.AnyAsync(x => x.Batch.HerbId == id) ||
            await _context.SupplierReturnDetails.AnyAsync(x => x.HerbId == id) ||
            await _context.SupplierReturnDetails.AnyAsync(x => x.BatchId.HasValue && _context.Batches.Any(b => b.BatchId == x.BatchId.Value && b.HerbId == id));
        if (!string.Equals(entity.Unit, request.Unit, StringComparison.Ordinal) && hasTransactions)
            return (null, "Không thể đổi đơn vị quy chuẩn vì vị thuốc đã phát sinh giao dịch. Bạn vẫn có thể chọn g hoặc kg khi nhập chứng từ.");

        // Validation: StandardPrice phải > 0
        if (request.StandardPrice <= 0)
            return (null, "Standard price must be greater than 0.");

        // Kiểm tra trùng CommonName với vị thuốc khác (khác id hiện tại)
        var isDuplicateName = await _context.Herbs.AnyAsync(h =>
            h.CommonName == request.CommonName &&
            h.HerbId != id);

        if (isDuplicateName)
            return (null, $"Name '{request.CommonName}' is already used by another herb.");

        entity.CommonName = request.CommonName;
        entity.ScientificName = request.ScientificName;
        entity.TasteProperties = request.TasteProperties;
        entity.Unit = request.Unit;
        entity.StandardPrice = request.StandardPrice;
        entity.MinThreshold = request.MinThreshold;
        entity.IsActive = request.IsActive;

        await _context.SaveChangesAsync();
        if (transaction is not null)
            await transaction.CommitAsync();

        return (ToResponseDto(entity), null);
    }

    private async Task<bool> HasUnitTransactionsAsync(int id) =>
        await _context.Batches.AnyAsync(x => x.HerbId == id) ||
        await _context.Podetails.AnyAsync(x => x.HerbId == id) ||
        await _context.ImportRequestDetails.AnyAsync(x => x.HerbId == id) ||
        await _context.DispenseDetails.AnyAsync(x => x.HerbId == id) ||
        await _context.HerbalPrescriptionDetails.AnyAsync(x => x.HerbId == id) ||
        await _context.HerbalFormulaDetails.AnyAsync(x => x.HerbId == id) ||
        await _context.AuditDetails.AnyAsync(x => x.Batch.HerbId == id) ||
        await _context.DisposalDetails.AnyAsync(x => x.Batch.HerbId == id) ||
        await _context.ReceiptDetails.AnyAsync(x => x.Batch.HerbId == id) ||
        await _context.ReceiptHistories.AnyAsync(x => x.Batch.HerbId == id) ||
        await _context.SupplierReturnDetails.AnyAsync(x => x.HerbId == id) ||
        await _context.SupplierReturnDetails.AnyAsync(x => x.BatchId.HasValue && _context.Batches.Any(b => b.BatchId == x.BatchId.Value && b.HerbId == id));

    private sealed record BatchInventoryTracking(
        Dictionary<int, (decimal ActualQuantity, string Status, string? Reason)> LatestAuditMap,
        Dictionary<int, decimal> CompletedDisposals,
        Dictionary<int, decimal> PendingDisposals
    );

    private async Task<BatchInventoryTracking> BuildBatchInventoryTrackingAsync(int? herbId, CancellationToken ct)
    {
        var completedCountStatuses = new[]
        {
            "Chờ duyệt",
            "Chờ quản lý duyệt",
            "Chờ điều chỉnh tồn",
            "Đã xác nhận kết quả đếm",
            "Đã duyệt"
        };

        var auditQuery = _context.AuditDetails
            .AsNoTracking()
            .Include(ad => ad.Audit)
            .Where(ad => completedCountStatuses.Contains(ad.Audit.Status));

        if (herbId.HasValue)
        {
            auditQuery = auditQuery.Where(ad => ad.Batch.HerbId == herbId.Value);
        }

        var auditedBatches = await auditQuery
            .GroupBy(ad => ad.BatchId)
            .Select(g => new
            {
                BatchId = g.Key,
                LatestAuditCode = g.OrderByDescending(x => x.AuditId).First().Audit.AuditCode,
                LatestAuditDate = g.OrderByDescending(x => x.AuditId).First().Audit.AuditDate,
                LatestStatus = g.OrderByDescending(x => x.AuditId).First().Audit.Status,
                ActualQuantity = g.OrderByDescending(x => x.AuditId).First().ActualQuantity,
                LatestReason = g.OrderByDescending(x => x.AuditId).First().Reason
            })
            .ToListAsync(ct);

        var auditDateMap = auditedBatches.ToDictionary(x => x.BatchId, x => x.LatestAuditDate);
        var auditCodeMap = auditedBatches.ToDictionary(x => x.BatchId, x => x.LatestAuditCode);
        var latestAuditMap = auditedBatches.ToDictionary(
            x => x.BatchId,
            x => (x.ActualQuantity, x.LatestStatus, x.LatestReason)
        );

        var completedDisposalsList = await _context.DisposalDetails
            .Include(dd => dd.Disposal)
            .Where(dd => dd.Disposal.Status == "Hoàn thành" || dd.Disposal.Status == "Đã tiêu hủy")
            .Select(dd => new { dd.BatchId, dd.DisposalQuantity, dd.Disposal.DisposalDate, dd.Disposal.Reason })
            .ToListAsync(ct);

        var completedDisposals = completedDisposalsList
            .Where(dd =>
            {
                if (!auditDateMap.TryGetValue(dd.BatchId, out var aDate))
                    return true;

                if (auditCodeMap.TryGetValue(dd.BatchId, out var aCode) && !string.IsNullOrEmpty(aCode) && dd.Reason != null)
                {
                    if (dd.Reason.Contains(aCode, StringComparison.OrdinalIgnoreCase))
                        return true;

                    // Disposal belongs to a different audit code -> do not subtract from the latest audit
                    if (System.Text.RegularExpressions.Regex.IsMatch(dd.Reason, @"KK\d+", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        return false;
                }

                var localAuditDate = aDate.Kind == DateTimeKind.Utc ? aDate.ToLocalTime() : aDate;
                return dd.DisposalDate >= localAuditDate.AddMinutes(-5);
            })
            .GroupBy(dd => dd.BatchId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.DisposalQuantity));

        var pendingQuery = _context.DisposalDetails
            .Include(dd => dd.Disposal)
            .Where(dd => dd.Disposal.Status == "Chờ quản lý duyệt" || dd.Disposal.Status == "Đã duyệt / Chờ hủy" || dd.Disposal.Status == "Đã duyệt");

        if (herbId.HasValue)
        {
            pendingQuery = pendingQuery.Where(dd => dd.Batch.HerbId == herbId.Value);
        }

        var pendingDisposals = await pendingQuery
            .GroupBy(dd => dd.BatchId)
            .Select(g => new { BatchId = g.Key, Quantity = g.Sum(x => x.DisposalQuantity) })
            .ToDictionaryAsync(g => g.BatchId, g => g.Quantity, ct);

        return new BatchInventoryTracking(latestAuditMap, completedDisposals, pendingDisposals);
    }

    private static (decimal ActualQty, decimal UsableQty, decimal DestroyQty) ComputeBatchQuantities(
        int batchId,
        decimal batchCurrentQuantity,
        BatchInventoryTracking tracking)
    {
        var compQty = tracking.CompletedDisposals.TryGetValue(batchId, out var cQty) ? cQty : 0m;
        var directPendingDestr = tracking.PendingDisposals.TryGetValue(batchId, out var pQty) ? pQty : 0m;

        decimal rawDestrQty = 0m;
        decimal actualQty = batchCurrentQuantity;

        if (tracking.LatestAuditMap.TryGetValue(batchId, out var auditInfo))
        {
            if (!string.IsNullOrEmpty(auditInfo.Reason))
            {
                var match = System.Text.RegularExpressions.Regex.Match(auditInfo.Reason, @"\[Tiêu hủy:\s*([\d\.]+)\s*(?:kg|g)?\]");
                if (match.Success && decimal.TryParse(match.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsedQty))
                {
                    rawDestrQty = parsedQty;
                }
            }

            if (auditInfo.Status != "Đã duyệt")
            {
                actualQty = Math.Max(0m, auditInfo.ActualQuantity - compQty);
            }
        }

        var auditPendingDestr = Math.Max(0m, rawDestrQty - compQty);
        var destrQty = Math.Max(auditPendingDestr, directPendingDestr);
        var usableQty = Math.Max(0m, actualQty - destrQty);
        return (actualQty, usableQty, destrQty);
    }

    // ─── API-TU-05 ────────────────────────────────────────────────────────────
    public async Task<HerbBatchesResponseDto?> GetHerbBatchesAsync(int herbId)
    {
        var herb = await _context.Herbs
            .AsNoTracking()
            .FirstOrDefaultAsync(h => h.HerbId == herbId);

        if (herb is null)
            return null;

        // Lấy các lô kèm thông tin kho, sắp xếp theo FEFO (ExpiryDate tăng dần)
        var batchEntities = await _context.Batches
            .AsNoTracking()
            .Include(b => b.Warehouse)
            .Where(b => b.HerbId == herbId)
            .OrderBy(b => b.ExpiryDate)   // FEFO
            .ThenBy(b => b.ImportDate)    // FIFO trong cùng ngày hết hạn
            .ToListAsync();

        var tracking = await BuildBatchInventoryTrackingAsync(herbId, CancellationToken.None);

        var batches = batchEntities.Select(b =>
        {
            var (actualQty, usableQty, destrQty) = ComputeBatchQuantities(b.BatchId, b.CurrentQuantity, tracking);
            return new BatchResponseDto
            {
                BatchId = b.BatchId,
                BatchNumber = b.BatchNumber,
                WarehouseId = b.WarehouseId,
                WarehouseName = b.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm",
                ImportDate = b.ImportDate,
                ExpiryDate = b.ExpiryDate,
                OriginalQuantity = b.OriginalQuantity,
                CurrentQuantity = actualQty,
                SystemQuantity = b.CurrentQuantity,
                UsableQuantity = usableQty,
                DestroyQuantity = destrQty,
                UnitCost = b.UnitCost,
                Status = b.Status
            };
        }).ToList();

        return new HerbBatchesResponseDto
        {
            HerbId = herb.HerbId,
            HerbCode = herb.HerbCode,
            CommonName = herb.CommonName,
            Unit = herb.Unit,
            TotalSystemQuantity = batches.Sum(b => b.SystemQuantity),
            TotalCurrentQuantity = batches.Sum(b => b.CurrentQuantity),
            Batches = batches
        };
    }

    // ─── Delete ───────────────────────────────────────────────────────────────
    public async Task<(bool Success, string? ErrorMessage)> DeleteHerbAsync(int id, CancellationToken ct = default)
    {
        var entity = await _context.Herbs
            .Include(h => h.Batches)
            .Include(h => h.HerbalPrescriptionDetails)
            .Include(h => h.Podetails)
            .Include(h => h.HerbalFormulaDetails)
            .FirstOrDefaultAsync(h => h.HerbId == id, ct);

        if (entity is null)
            return (false, null);

        // Nếu đã có lô hàng hoặc được tham chiếu trong đơn thuốc / PO / công thức -> ngưng hoạt động (soft delete)
        if (entity.Batches.Any() || entity.HerbalPrescriptionDetails.Any() || entity.Podetails.Any() || entity.HerbalFormulaDetails.Any())
        {
            entity.IsActive = false;
        }
        else
        {
            _context.Herbs.Remove(entity);
        }

        await _context.SaveChangesAsync(ct);
        return (true, null);
    }

    // ─── API-TU-06: Inventory Summary ──────────────────────────────────────────
    public async Task<List<HerbInventoryItemDto>> GetHerbInventorySummaryAsync(CancellationToken ct = default)
    {
        var herbs = await _context.Herbs
            .AsNoTracking()
            .Include(h => h.Batches)
                .ThenInclude(b => b.Warehouse)
            .OrderBy(h => h.CommonName)
            .ToListAsync(ct);

        var tracking = await BuildBatchInventoryTrackingAsync(null, ct);

        return herbs.Select(h =>
        {
            var activeBatches = h.Batches
                .OrderBy(b => b.ExpiryDate)
                .ThenBy(b => b.ImportDate)
                .Select(b =>
                {
                    var (actualQty, usableQty, destrQty) = ComputeBatchQuantities(b.BatchId, b.CurrentQuantity, tracking);
                    return new BatchResponseDto
                    {
                        BatchId = b.BatchId,
                        BatchNumber = b.BatchNumber,
                        WarehouseId = b.WarehouseId,
                        WarehouseName = b.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm",
                        ImportDate = b.ImportDate,
                        ExpiryDate = b.ExpiryDate,
                        OriginalQuantity = b.OriginalQuantity,
                        CurrentQuantity = actualQty,
                        SystemQuantity = b.CurrentQuantity,
                        UsableQuantity = usableQty,
                        DestroyQuantity = destrQty,
                        UnitCost = b.UnitCost,
                        Status = b.Status,
                        // [hieppm] Start: Bổ sung Location và SupplierBatchCode theo Lô hàng nhập
                        Location = !string.IsNullOrWhiteSpace(b.Location) ? b.Location : (b.Warehouse?.WarehouseName ?? "Kho Dược liệu trung tâm"),
                        SupplierBatchCode = b.SupplierBatchCode
                        // [hieppm] End
                    };
                })
                .ToList();

            // Tồn kho tổng: giữ nguyên theo hệ thống / sổ sách ban đầu
            var totalSystemStock = activeBatches.Sum(b => b.SystemQuantity);

            // Tồn kho thực tế: được cập nhật theo số thực đếm sau khi kiểm kê
            var actualStock = activeBatches.Sum(b => b.CurrentQuantity);

            // Tiêu hủy và có thể dùng
            var totalDestroyStock = activeBatches.Sum(b => b.DestroyQuantity);
            var totalUsableStock = Math.Max(0m, actualStock - totalDestroyStock);

            var earliestBatch = activeBatches.FirstOrDefault(b => b.CurrentQuantity > 0);
            var nearestExpiryStr = earliestBatch != null
                ? earliestBatch.ExpiryDate.ToString("dd/MM/yyyy")
                : "—";

            // [hieppm] Start: Vị trí kệ kho ưu tiên lấy theo vị trí lô hàng thực tế đã phân kệ
            var firstWithLocation = activeBatches.FirstOrDefault(b => !string.IsNullOrWhiteSpace(b.Location) && b.CurrentQuantity > 0);
            var defaultLocation = firstWithLocation?.Location 
                ?? activeBatches.FirstOrDefault()?.WarehouseName 
                ?? "Kho Dược liệu trung tâm";
            // [hieppm] End

            return new HerbInventoryItemDto
            {
                HerbId = h.HerbId,
                HerbCode = h.HerbCode,
                CommonName = h.CommonName,
                ScientificName = h.ScientificName,
                Unit = h.Unit,
                TasteProperties = h.TasteProperties,
                StandardPrice = h.StandardPrice,
                MinThreshold = h.MinThreshold,
                IsActive = h.IsActive,
                TotalStock = totalSystemStock,
                ActualStock = actualStock,
                UsableStock = totalUsableStock,
                DestroyStock = totalDestroyStock,
                NearestExpiry = nearestExpiryStr,
                Location = defaultLocation,
                Batches = activeBatches
            };
        }).ToList();
    }

    // ─── Helper ───────────────────────────────────────────────────────────────
    private static HerbResponseDto ToResponseDto(Herb h) => new()
    {
        HerbId = h.HerbId,
        HerbCode = h.HerbCode,
        CommonName = h.CommonName,
        ScientificName = h.ScientificName,
        Unit = h.Unit,
        TasteProperties = h.TasteProperties,
        StandardPrice = h.StandardPrice,
        // [hieppm] Start: Mapping LastImportPrice
        LastImportPrice = h.LastImportPrice,
        // [hieppm] End
        IsActive = h.IsActive
    };
}
