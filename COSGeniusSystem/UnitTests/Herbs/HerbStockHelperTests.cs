using COSGeniusSystem.Data;
using COSGeniusSystem.Models;
using COSGeniusSystem.Services.Herbs;
using Microsoft.EntityFrameworkCore;

public class HerbStockHelperTests
{
    [Fact]
    public async Task AvailableStock_SubtractsSentPrescriptionAndApprovedDisposal()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var herb = new Herb { HerbId = 1, HerbCode = "H1", CommonName = "Hoàng Kỳ", Unit = "g" };
        var batch = new Batch { BatchId = 1, BatchNumber = "B1", Herb = herb, CurrentQuantity = 9800m, Status = "Active", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)) };
        db.Batches.Add(batch);
        db.DisposalDetails.Add(new DisposalDetail { Batch = batch, Disposal = new Disposal { Reason = "Test", DisposalCode = "D1", Status = "Đã duyệt / Chờ hủy" }, DisposalQuantity = 100m });
        db.HerbalPrescriptionDetails.Add(new HerbalPrescriptionDetail { Herb = herb, HerbNameSnapshot = herb.CommonName, DosagePerDose = 50m, Prescription = new HerbalPrescription { Status = "SENT", TotalDoses = 2 } });
        await db.SaveChangesAsync();

        var stock = (await HerbStockHelper.GetStockMapAsync(db, new[] { 1 }))[1];

        Assert.Equal(9800m, stock.PhysicalStock);
        Assert.Equal(100m, stock.ReservedStock);
        Assert.Equal(9600m, stock.AvailableStock);
    }

    [Fact]
    public async Task AvailableStock_SubtractsApprovedPendingDisposalsAcrossAllBatches()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        var herb = new Herb { HerbId = 1, HerbCode = "H1", CommonName = "Test", Unit = "kg" };
        var active = new Batch { BatchId = 1, BatchNumber = "B1", Herb = herb, CurrentQuantity = 10m, Status = "Active", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)) };
        var expired = new Batch { BatchId = 2, BatchNumber = "B2", Herb = herb, CurrentQuantity = 5m, Status = "Inactive", ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow.AddYears(-1)) };
        db.Batches.AddRange(active, expired);
        db.DisposalDetails.AddRange(
            new DisposalDetail { Batch = active, Disposal = new Disposal { Reason = "Test", DisposalCode = "D1", Status = "Đã duyệt / Chờ hủy" }, DisposalQuantity = 2m },
            new DisposalDetail { Batch = expired, Disposal = new Disposal { Reason = "Test", DisposalCode = "D2", Status = "Đã duyệt / Chờ hủy" }, DisposalQuantity = 1m },
            new DisposalDetail { Batch = active, Disposal = new Disposal { Reason = "Test", DisposalCode = "D3", Status = "Chờ quản lý duyệt" }, DisposalQuantity = 4m },
            new DisposalDetail { Batch = active, Disposal = new Disposal { Reason = "Test", DisposalCode = "D4", Status = "Hoàn thành" }, DisposalQuantity = 4m });
        await db.SaveChangesAsync();

        var stock = (await HerbStockHelper.GetStockMapAsync(db, new[] { 1 }))[1];

        Assert.Equal(10000m, stock.PhysicalStock);
        Assert.Equal(7000m, stock.AvailableStock);
    }
}
