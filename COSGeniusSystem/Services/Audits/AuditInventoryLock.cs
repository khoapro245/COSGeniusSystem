using COSGeniusSystem.Data;
using COSGeniusSystem.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

internal static class AuditInventoryLock
{
    private static readonly string[] TerminalStatuses = ["Đã duyệt", "Đã duyệt điều chỉnh", "Đã hủy", "Hủy"];

    public static async Task EnsureHerbsAvailableAsync(
        ApplicationDbContext context,
        IEnumerable<int> herbIds,
        CancellationToken ct = default)
    {
        var requestedHerbIds = herbIds.Where(id => id > 0).Distinct().ToList();
        if (requestedHerbIds.Count == 0)
            return;

        var lockedHerbs = await context.AuditDetails
            .Where(detail => requestedHerbIds.Contains(detail.Batch.HerbId) &&
                !TerminalStatuses.Contains(detail.Audit.Status))
            .Select(detail => new
            {
                HerbId = detail.Batch.HerbId,
                HerbName = detail.Batch.Herb.CommonName,
                detail.Audit.AuditCode,
                detail.Audit.Status
            })
            .FirstOrDefaultAsync(ct);

        if (lockedHerbs != null)
        {
            throw new ConflictException(
                $"Vị thuốc {lockedHerbs.HerbName} đang được kiểm kê trong phiếu {lockedHerbs.AuditCode} ({lockedHerbs.Status}); không thể nhập hoặc xuất cho đến khi kiểm kê hoàn tất.");
        }
    }
}
