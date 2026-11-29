using COSGeniusSystem.Data;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services.Herbs;

public sealed record HerbStockInfo(decimal PhysicalStock, decimal ReservedStock, decimal AvailableStock);

public static class HerbStockHelper
{
    public static async Task<Dictionary<int, HerbStockInfo>> GetStockMapAsync(
        ApplicationDbContext db,
        IEnumerable<int> herbIds,
        int? excludePrescriptionId = null,
        CancellationToken ct = default)
    {
        var ids = herbIds.Where(id => id > 0).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, HerbStockInfo>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

        // 1. Tồn kho thực tế (Physical Stock):
        // Các lô đạt chuẩn, còn hạn dùng và CurrentQuantity > 0
        var physicalStock = await db.Batches.AsNoTracking()
            .Where(b => ids.Contains(b.HerbId)
                     && b.CurrentQuantity > 0
                     && (b.Herb.Unit == "kg" || b.Herb.Unit == "g")
                     && (b.Status == "Đạt chuẩn" || b.Status == "Active" || b.Status == "ACTIVE" || string.IsNullOrEmpty(b.Status))
                     && (b.ExpiryDate >= today || b.ExpiryDate == default))
            .GroupBy(b => b.HerbId)
            .Select(g => new { HerbId = g.Key, Total = g.Sum(b => b.Herb.Unit == "kg" ? b.CurrentQuantity * 1000m : b.CurrentQuantity) })
            .ToDictionaryAsync(x => x.HerbId, x => x.Total, ct);

        // Trừ lượng trên mọi lô thuộc phiếu đã duyệt và đang chờ hủy.
        var pendingDisposal = await db.DisposalDetails.AsNoTracking()
            .Where(d => ids.Contains(d.Batch.HerbId)
                     && d.Disposal.Status == "Đã duyệt / Chờ hủy")
            .GroupBy(d => d.Batch.HerbId)
            .Select(g => new { HerbId = g.Key, Total = g.Sum(d => d.Batch.Herb.Unit == "kg" ? d.DisposalQuantity * 1000m : d.DisposalQuantity) })
            .ToDictionaryAsync(x => x.HerbId, x => x.Total, ct);

        // 2. Lượng giữ chỗ (Reserved Stock):
        // Tổng lượng thuốc trong các đơn ở trạng thái SENT hoặc PENDING.
        var reservedStock = await db.HerbalPrescriptionDetails.AsNoTracking()
            .Where(d => ids.Contains(d.HerbId)
                     && (d.Prescription.Status == "SENT" || d.Prescription.Status == "PENDING")
                     && (excludePrescriptionId == null || d.PrescriptionId != excludePrescriptionId.Value)
                     && d.DosagePerDose > 0
                     && d.Prescription.TotalDoses > 0)
            .GroupBy(d => d.HerbId)
            .Select(g => new { HerbId = g.Key, Total = g.Sum(d => d.DosagePerDose * d.Prescription.TotalDoses) })
            .ToDictionaryAsync(x => x.HerbId, x => x.Total, ct);

        var result = new Dictionary<int, HerbStockInfo>();
        foreach (var id in ids)
        {
            var phys = physicalStock.GetValueOrDefault(id, 0m);
            var res = reservedStock.GetValueOrDefault(id, 0m);
            var avail = Math.Max(0m, phys - res - pendingDisposal.GetValueOrDefault(id, 0m));
            result[id] = new HerbStockInfo(phys, res, avail);
        }
        return result;
    }
}
