using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers.Billing;

[ApiController]
[Route("api/tenant-subscriptions")]
public class TenantSubscriptionsController : ControllerBase
{
    private readonly ITenantSubscriptionService _service;

    public TenantSubscriptionsController(ITenantSubscriptionService service)
    {
        _service = service;
    }

    [HttpGet("by-tenant/{tenantId:guid}")]
    public async Task<IActionResult> GetByTenantId(Guid tenantId, CancellationToken ct)
    {
        var result = await _service.GetByTenantIdAsync(tenantId, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Assign([FromBody] AssignTenantSubscriptionRequest request, CancellationToken ct)
    {
        var id = await _service.AssignAsync(request, ct);
        return Ok(new { id });
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTenantSubscriptionRequest request, CancellationToken ct)
    {
        if (id != request.Id)
        {
            return BadRequest("Route id and body id must match.");
        }

        await _service.UpdateAsync(request, ct);
        return NoContent();
    }
}
