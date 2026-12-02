using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers.Billing;

[ApiController]
[Route("api/subscription-plans")]
public class SubscriptionPlansController : ControllerBase
{
    private readonly ISubscriptionPlanService _service;

    public SubscriptionPlansController(ISubscriptionPlanService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var result = await _service.GetAllAsync(ct);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var result = await _service.GetByIdAsync(id, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("artikelomzetgroepen")]
    public async Task<IActionResult> GetArtikelOmzetgroepen(CancellationToken ct)
    {
        var result = await _service.GetArtikelOmzetgroepenAsync(ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSubscriptionPlanRequest request, CancellationToken ct)
    {
        var id = await _service.CreateAsync(request, ct);
        return Ok(new { id });
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateSubscriptionPlanRequest request, CancellationToken ct)
    {
        if (id != request.Id)
        {
            return BadRequest("Route id and body id must match.");
        }

        await _service.UpdateAsync(request, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/push-to-snelstart")]
    public async Task<IActionResult> PushToSnelStart(Guid id, CancellationToken ct)
    {
        var result = await _service.PushToSnelStartAsync(id, ct);
        return Ok(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _service.DeleteAsync(id, ct);
        return NoContent();
    }
}
