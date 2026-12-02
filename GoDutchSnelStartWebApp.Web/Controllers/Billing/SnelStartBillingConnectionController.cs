using GoDutchSnelStartWebApp.Application.Billing.Dtos;
using GoDutchSnelStartWebApp.Application.Billing.Interfaces;
using GoDutchSnelStartWebApp.Application.ConnectivityTests.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers.Billing;

[ApiController]
[Route("api/snelstart-billing-connection")]
public class SnelStartBillingConnectionController : ControllerBase
{
    private readonly ISnelStartBillingConnectionService _service;
    private readonly IConnectionTestService _connectionTestService;

    public SnelStartBillingConnectionController(
        ISnelStartBillingConnectionService service,
        IConnectionTestService connectionTestService)
    {
        _service = service;
        _connectionTestService = connectionTestService;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await _service.GetAsync(ct);
        return Ok(result);
    }

    [HttpPut]
    public async Task<IActionResult> Update(
        [FromBody] UpdateSnelStartBillingConnectionRequest request,
        CancellationToken ct)
    {
        await _service.UpdateAsync(request, ct);
        return NoContent();
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test(CancellationToken ct)
    {
        var result = await _connectionTestService.TestSnelStartBillingConnectionAsync(ct);
        return Ok(result);
    }
}
