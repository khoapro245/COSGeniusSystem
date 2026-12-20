using System.Data;
using COSGeniusSystem.Data;
using COSGeniusSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services.Herbalist;

public enum HerbalistStorageOutcome { Success, Created, Invalid, NotFound, Conflict }
public record HerbalistStorageResult(HerbalistStorageOutcome Outcome, string Message, object? Data = null);

public interface IHerbalistStorageService
{
    Task<HerbalistStorageResult> ListAsync(int warehouseId, CancellationToken ct);
    Task<HerbalistStorageResult> CreateAsync(int warehouseId, string code, decimal maxCapacityGrams, string storageType, bool isActive, CancellationToken ct);
    Task<HerbalistStorageResult> UpdateAsync(int id, int warehouseId, string code, decimal maxCapacityGrams, string storageType, bool isActive, CancellationToken ct);
    Task<HerbalistStorageResult> DeleteAsync(int id, CancellationToken ct);
    Task<HerbalistStorageResult> AssignAsync(int batchId, int storageLocationId, CancellationToken ct);
}

public sealed class HerbalistStorageService(ApplicationDbContext db) : IHerbalistStorageService
{
    public async Task<HerbalistStorageResult> ListAsync(int warehouseId, CancellationToken ct) =>
        new(HerbalistStorageOutcome.Success, "Thành công.", await db.WarehouseStorageLocations.AsNoTracking().Where(x => x.WarehouseId == warehouseId).OrderBy(x => x.Code).ToListAsync(ct));

    public async Task<HerbalistStorageResult> CreateAsync(int warehouseId, string code, decimal maxCapacityGrams, string storageType, bool isActive, CancellationToken ct)
    {
        var normalizedType = string.IsNullOrWhiteSpace(storageType) ? "STANDARD" : storageType.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || maxCapacityGrams <= 0 || (normalizedType != "STANDARD" && normalizedType != "COLD") || !await db.Warehouses.AnyAsync(x => x.WarehouseId == warehouseId && x.IsActive, ct))
            return new(HerbalistStorageOutcome.Invalid, "Thông tin kho, mã kệ, sức chứa hoặc loại bảo quản không hợp lệ.");
        var location = new WarehouseStorageLocation
        {
            WarehouseId = warehouseId,
            Code = code.Trim(),
            MaxCapacityGrams = maxCapacityGrams,
            StorageType = normalizedType,
            IsActive = isActive
        };
        db.WarehouseStorageLocations.Add(location);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) { return new(HerbalistStorageOutcome.Conflict, $"Không thể lưu kệ: {ex.GetBaseException().Message}"); }
        catch (Exception ex) { return new(HerbalistStorageOutcome.Invalid, $"Lỗi hệ thống: {ex.GetBaseException().Message}"); }
        return new(HerbalistStorageOutcome.Created, "Đã tạo vị trí kệ.", location);
    }

    public async Task<HerbalistStorageResult> UpdateAsync(int id, int warehouseId, string code, decimal maxCapacityGrams, string storageType, bool isActive, CancellationToken ct)
    {
        var location = await db.WarehouseStorageLocations.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (location == null) return new(HerbalistStorageOutcome.NotFound, "Không tìm thấy vị trí kệ.");

        var normalizedType = string.IsNullOrWhiteSpace(storageType) ? "STANDARD" : storageType.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || maxCapacityGrams <= 0 || (normalizedType != "STANDARD" && normalizedType != "COLD") || !await db.Warehouses.AnyAsync(x => x.WarehouseId == warehouseId && x.IsActive, ct))
            return new(HerbalistStorageOutcome.Invalid, "Thông tin kho, mã kệ, sức chứa hoặc loại bảo quản không hợp lệ.");

        location.WarehouseId = warehouseId;
        location.Code = code.Trim();
        location.MaxCapacityGrams = maxCapacityGrams;
        location.StorageType = normalizedType;
        location.IsActive = isActive;

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) { return new(HerbalistStorageOutcome.Conflict, $"Không thể lưu kệ: {ex.GetBaseException().Message}"); }
        catch (Exception ex) { return new(HerbalistStorageOutcome.Invalid, $"Lỗi hệ thống: {ex.GetBaseException().Message}"); }
        return new(HerbalistStorageOutcome.Success, "Đã cập nhật vị trí kệ.", location);
    }

    public async Task<HerbalistStorageResult> DeleteAsync(int id, CancellationToken ct)
    {
        var location = await db.WarehouseStorageLocations.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (location == null) return new(HerbalistStorageOutcome.NotFound, "Không tìm thấy vị trí kệ.");

        bool hasBatches = await db.Batches.AnyAsync(b => b.StorageLocationId == id, ct);
        if (hasBatches)
        {
            location.IsActive = false;
            await db.SaveChangesAsync(ct);
            return new(HerbalistStorageOutcome.Success, "Kệ đã có lô hàng liên kết nên được chuyển sang trạng thái Ngừng hoạt động.", location);
        }

        db.WarehouseStorageLocations.Remove(location);
        await db.SaveChangesAsync(ct);
        return new(HerbalistStorageOutcome.Success, "Đã xóa vị trí kệ.", new { id });
    }

    public async Task<HerbalistStorageResult> AssignAsync(int batchId, int storageLocationId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var batch = await db.Batches.SingleOrDefaultAsync(x => x.BatchId == batchId, ct);
        if (batch == null) return new(HerbalistStorageOutcome.NotFound, "Batch was not found.");
        if (!await db.WarehouseStorageLocations.AnyAsync(x => x.Id == storageLocationId && x.WarehouseId == batch.WarehouseId && x.IsActive, ct))
            return new(HerbalistStorageOutcome.Invalid, "The location must be active and belong to the same warehouse.");
        batch.StorageLocationId = storageLocationId;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(HerbalistStorageOutcome.Success, "Đã gán một vị trí cho lô.", new { batch.BatchId, batch.StorageLocationId });
    }
}
