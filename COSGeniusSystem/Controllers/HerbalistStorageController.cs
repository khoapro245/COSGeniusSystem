using System.ComponentModel.DataAnnotations;
using COSGeniusSystem.Commons;
using COSGeniusSystem.Services.Herbalist;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace COSGeniusSystem.Controllers;

[HerbalistConflict]
[ApiController]
[Route("api/v1/warehouse/storage-locations")]
[Authorize(Roles = RoleConstants.Manager)]
public class HerbalistStorageController(IHerbalistStorageService service) : ControllerBase
{
    public class CreateLocation
    {
        [Range(1, int.MaxValue)]
        public int WarehouseId { get; set; } = 1;
        [Required, StringLength(100, MinimumLength = 1)]
        public string Code { get; set; } = string.Empty;
        public decimal MaxCapacityGrams { get; set; } = 100000;
        public string StorageType { get; set; } = "STANDARD";
        public bool IsActive { get; set; } = true;
    }

    public class UpdateLocation
    {
        [Range(1, int.MaxValue)]
        public int WarehouseId { get; set; } = 1;
        [Required, StringLength(100, MinimumLength = 1)]
        public string Code { get; set; } = string.Empty;
        public decimal MaxCapacityGrams { get; set; } = 100000;
        public string StorageType { get; set; } = "STANDARD";
        public bool IsActive { get; set; } = true;
    }

    public class AssignLocation
    {
        [Range(1, int.MaxValue)]
        public int StorageLocationId { get; set; }
    }
    private IActionResult Result(HerbalistStorageResult result)
    {
        var status = result.Outcome switch { HerbalistStorageOutcome.Success => 200, HerbalistStorageOutcome.Created => 201, HerbalistStorageOutcome.Invalid => 400, HerbalistStorageOutcome.NotFound => 404, HerbalistStorageOutcome.Conflict => 409, _ => throw new InvalidOperationException("Unknown storage outcome.") };
        return StatusCode(status, new ApiResponseModel<object>(status, result.Message, status < 300, result.Data));
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery, Range(1, int.MaxValue)] int warehouseId = 1, CancellationToken ct = default) => Result(await service.ListAsync(warehouseId, ct));

    [HttpPost]
    public async Task<IActionResult> Create(CreateLocation input, CancellationToken ct) => Result(await service.CreateAsync(input.WarehouseId, input.Code, input.MaxCapacityGrams, input.StorageType, input.IsActive, ct));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateLocation input, CancellationToken ct) => Result(await service.UpdateAsync(id, input.WarehouseId, input.Code, input.MaxCapacityGrams, input.StorageType, input.IsActive, ct));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) => Result(await service.DeleteAsync(id, ct));

    [HttpPut("batches/{batchId:int}")]
    public async Task<IActionResult> Assign(int batchId, AssignLocation input, CancellationToken ct) => Result(await service.AssignAsync(batchId, input.StorageLocationId, ct));
}
