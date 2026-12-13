using COSGeniusSystem.Data;
using COSGeniusSystem.Services;
using Microsoft.EntityFrameworkCore;

public class DisposalServiceTests : IDisposable
{
    private readonly ApplicationDbContext _context;
    private readonly DisposalService _service;

    public DisposalServiceTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _context = new ApplicationDbContext(options);
        _service = new DisposalService(_context);
    }

    [Fact]
    public async Task GetDisposalsAsync_EmptyDatabase_ReturnsEmptyWithoutCreatingDisposals()
    {
        Assert.Empty(await _service.GetDisposalsAsync());
        Assert.Empty(await _context.Disposals.ToListAsync());
    }

    [Fact]
    public async Task GetDisposalByIdOrCodeAsync_MissingDisposal_ReturnsNullWithoutCreatingDisposals()
    {
        Assert.Null(await _service.GetDisposalByIdOrCodeAsync("TH99999"));
        Assert.Empty(await _context.Disposals.ToListAsync());
    }

    public void Dispose() => _context.Dispose();
}
