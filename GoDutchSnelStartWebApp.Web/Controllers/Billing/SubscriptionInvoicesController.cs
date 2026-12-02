using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers.Billing;

[ApiController]
[Route("api/subscription-invoices")]
public class SubscriptionInvoicesController : ControllerBase
{
    private readonly ISubscriptionBillingService _service;

    public SubscriptionInvoicesController(ISubscriptionBillingService service)
    {
        _service = service;
    }

    [HttpGet("verkoopordersjablonen")]
    public async Task<IActionResult> GetVerkoopOrderSjablonen(CancellationToken ct)
    {
        var result = await _service.GetVerkoopOrderSjablonenAsync(ct);
        return Ok(result);
    }

    [HttpPost("link-debtor/{tenantId:guid}")]
    public async Task<IActionResult> LinkTenantAsDebtor(Guid tenantId, CancellationToken ct)
    {
        var relatieId = await _service.LinkTenantAsDebtorAsync(tenantId, ct);
        return Ok(new { snelStartRelatieId = relatieId });
    }

    [HttpGet("by-tenant/{tenantId:guid}")]
    public async Task<IActionResult> GetByTenantId(Guid tenantId, CancellationToken ct)
    {
        var result = await _service.GetInvoiceHistoryAsync(tenantId, ct);
        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSubscriptionInvoiceRequest request, CancellationToken ct)
    {
        var result = await _service.CreateInvoiceAsync(request, ct);
        return Ok(result);
    }
}
