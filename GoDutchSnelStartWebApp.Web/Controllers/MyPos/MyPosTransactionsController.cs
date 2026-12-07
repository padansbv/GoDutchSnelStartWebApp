using GoDutchSnelStartWebApp.Application.ConnectivityTests.Dtos;
using GoDutchSnelStartWebApp.Application.MyPos.Dtos;
using GoDutchSnelStartWebApp.Application.MyPos.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GoDutchSnelStartWebApp.Web.Controllers.MyPos;

[ApiController]
[Route("api/tenants/{tenantId:guid}/mypos/transactions")]
public sealed class MyPosTransactionsController : ControllerBase
{
    private readonly IMyPosTransactionImportService _importService;
    private readonly ILogger<MyPosTransactionsController> _logger;

    public MyPosTransactionsController(
        IMyPosTransactionImportService importService,
        ILogger<MyPosTransactionsController> logger)
    {
        _importService = importService;
        _logger = logger;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MyPosRawTransactionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MyPosRawTransactionDto>>> GetRawTransactionsAsync(
        Guid tenantId,
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        [FromQuery] bool includeExported,
        CancellationToken cancellationToken)
    {
        if (fromUtc == default || toUtc == default || toUtc <= fromUtc)
        {
            return BadRequest("Gebruik geldige fromUtc en toUtc query parameters.");
        }

        var result = await _importService.GetRawTransactionsAsync(
            tenantId,
            DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(toUtc, DateTimeKind.Utc),
            includeExported,
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("import")]
    [ProducesResponseType(typeof(MyPosTransactionImportResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MyPosTransactionImportResultDto>> ImportAsync(
        Guid tenantId,
        [FromQuery] Guid tenantMyPosConnectionId,
        [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc,
        CancellationToken cancellationToken)
    {
        if (tenantMyPosConnectionId == Guid.Empty)
        {
            return BadRequest("tenantMyPosConnectionId is verplicht.");
        }

        if (fromUtc == default || toUtc == default || toUtc <= fromUtc)
        {
            return BadRequest("Gebruik geldige fromUtc en toUtc query parameters.");
        }

        _logger.LogInformation(
            "myPOS import gestart via API. TenantId: {TenantId}, ConnectionId: {ConnectionId}, FromUtc: {FromUtc}, ToUtc: {ToUtc}.",
            tenantId,
            tenantMyPosConnectionId,
            fromUtc,
            toUtc);

        var result = await _importService.FetchAndStoreAsync(
            tenantId,
            tenantMyPosConnectionId,
            DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(toUtc, DateTimeKind.Utc),
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("balance-overview")]
    [ProducesResponseType(typeof(MyPosBalanceOverviewResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MyPosBalanceOverviewResultDto>> GetBalanceOverviewAsync(
        Guid tenantId,
        [FromBody] MyPosBalanceOverviewRequestDto request,
        CancellationToken cancellationToken)
    {
        if (request.TenantMyPosConnectionId == Guid.Empty)
        {
            return BadRequest("TenantMyPosConnectionId is verplicht.");
        }

        if (request.FromUtc == default || request.ToUtc == default || request.ToUtc <= request.FromUtc)
        {
            return BadRequest("Gebruik geldige FromUtc en ToUtc.");
        }

        if (request.ReferenceUtc == default)
        {
            return BadRequest("ReferenceUtc is verplicht.");
        }

        var result = await _importService.GetBalanceOverviewAsync(tenantId, request, cancellationToken);

        return Ok(result);
    }

    [HttpPost("test-connection")]
    [ProducesResponseType(typeof(ConnectionTestResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ConnectionTestResultDto>> TestConnectionAsync(
        Guid tenantId,
        [FromQuery] Guid tenantMyPosConnectionId,
        CancellationToken cancellationToken)
    {
        if (tenantMyPosConnectionId == Guid.Empty)
        {
            return BadRequest("tenantMyPosConnectionId is verplicht.");
        }

        var result = await _importService.TestConnectionAsync(
            tenantId,
            tenantMyPosConnectionId,
            cancellationToken);

        return Ok(result);
    }
}
