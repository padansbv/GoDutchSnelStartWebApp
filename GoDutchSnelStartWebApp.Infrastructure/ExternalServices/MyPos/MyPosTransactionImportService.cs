using GoDutchSnelStartWebApp.Application.Abstractions.Repositories.MyPos;
using GoDutchSnelStartWebApp.Application.Abstractions.Security;
using GoDutchSnelStartWebApp.Application.ConnectivityTests.Dtos;
using GoDutchSnelStartWebApp.Application.MyPos.Dtos;
using GoDutchSnelStartWebApp.Application.MyPos.Interfaces;
using GoDutchSnelStartWebApp.Domain.Entities.MyPos;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.IO;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoDutchSnelStartWebApp.Infrastructure.ExternalServices.MyPos;

public sealed class MyPosTransactionImportService : IMyPosTransactionImportService
{
    private readonly HttpClient _httpClient;
    private readonly ITenantMyPosConnectionRepository _connectionRepository;
    private readonly IMyPosRawTransactionRepository _rawTransactionRepository;
    private readonly ISecretEncryptionService _secretEncryptionService;
    private readonly ILogger<MyPosTransactionImportService> _logger;

    public MyPosTransactionImportService(
        HttpClient httpClient,
        ITenantMyPosConnectionRepository connectionRepository,
        IMyPosRawTransactionRepository rawTransactionRepository,
        ISecretEncryptionService secretEncryptionService,
        ILogger<MyPosTransactionImportService> logger)
    {
        _httpClient = httpClient;
        _connectionRepository = connectionRepository;
        _rawTransactionRepository = rawTransactionRepository;
        _secretEncryptionService = secretEncryptionService;
        _logger = logger;
    }

    private async Task<IReadOnlyList<JsonElement>> FetchTransactionsAsync(
    string baseUrl,
    string accessToken,
    string apiKey,
    string requestId,
    DateTime fromUtc,
    DateTime toUtc,
    CancellationToken cancellationToken)
    {
        const int limit = 100;
        const int maxPageAttempts = 4;
        const int maxPagesSafetyCap = 1000; // ~100.000 transacties; voorkomt een oneindige lus

        var transactions = new List<JsonElement>();

        // myPOS' "pagination.total" blijkt niet betrouwbaar: bij brede periodes komt dit
        // veld soms te laag terug (mogelijk eventual-consistency aan myPOS-zijde), waardoor
        // een vooraf op basis daarvan berekend aantal paginas te vroeg stopt en data mist
        // -- zonder dat er ook maar een fout optreedt. Daarom NIET vertrouwen op een totaal,
        // maar simpelweg doorpaginerern tot een pagina minder dan "limit" items teruggeeft
        // (myPOS negeert de limit-parameter en geeft altijd volle paginas van 100, dus een
        // kortere pagina betekent onmiskenbaar: dit was de laatste).
        for (var page = 1; page <= maxPagesSafetyCap; page++)
        {
            var url = BuildTransactionsEndpoint(
                baseUrl,
                fromUtc,
                toUtc,
                page,
                limit);

            IReadOnlyList<JsonElement>? pageTransactions = null;

            for (var attempt = 1; attempt <= maxPageAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                _logger.LogInformation(
                    "myPOS transacties ophalen. Page: {Page}, Limit: {Limit}, Attempt: {Attempt}/{MaxAttempts}.",
                    page,
                    limit,
                    attempt,
                    maxPageAttempts);

                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, url);
                    AddMyPosHeaders(request, accessToken, apiKey, requestId);

                    using var response = await _httpClient.SendAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken);

                    var json = await response.Content.ReadAsStringAsync(cancellationToken);

                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogWarning(
                            "myPOS transacties ophalen mislukt. Page: {Page}, StatusCode: {StatusCode}, ResponsePreview: {ResponsePreview}.",
                            page,
                            (int)response.StatusCode,
                            Truncate(json));

                        if (IsTransientStatusCode(response.StatusCode) && attempt < maxPageAttempts)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken);
                            continue;
                        }

                        response.EnsureSuccessStatusCode();
                    }

                    pageTransactions = ParseTransactionItems(json);
                    break;
                }
                catch (Exception ex) when (
                    (ex is TaskCanceledException or IOException or HttpRequestException) &&
                    !cancellationToken.IsCancellationRequested &&
                    attempt < maxPageAttempts)
                {
                    // Een timeout/verbindingsfout op één pagina mag niet de hele (mogelijk
                    // al minutenlange) meerdere-paginas-fetch laten mislukken.
                    _logger.LogWarning(
                        ex,
                        "myPOS pagina ophalen tijdelijk mislukt (netwerk/timeout). Page: {Page}, Attempt: {Attempt}/{MaxAttempts}.",
                        page,
                        attempt,
                        maxPageAttempts);

                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2), cancellationToken);
                }
            }

            if (pageTransactions is null)
            {
                // Alle pogingen voor deze pagina zijn mislukt: hard falen i.p.v. stilzwijgend
                // data missen -- de aanroeper (import/saldo-overzicht) moet dit kunnen zien.
                throw new HttpRequestException(
                    $"myPOS transacties ophalen mislukt voor pagina {page} na {maxPageAttempts} pogingen.");
            }

            transactions.AddRange(pageTransactions);

            _logger.LogInformation(
                "myPOS pagina verwerkt. Page: {Page}, PageCount: {PageCount}, TotaalOpgehaald: {Processed}.",
                page,
                pageTransactions.Count,
                transactions.Count);

            if (pageTransactions.Count < limit)
            {
                break;
            }
        }

        _logger.LogInformation(
            "myPOS transacties ophalen afgerond. Fetched: {FetchedCount}.",
            transactions.Count);

        return transactions;
    }

    public async Task<MyPosTransactionImportResultDto> FetchAndStoreAsync(
        Guid tenantId,
        Guid tenantMyPosConnectionId,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new InvalidOperationException("TenantId is required.");
        if (tenantMyPosConnectionId == Guid.Empty) throw new InvalidOperationException("TenantMyPosConnectionId is required.");
        if (toUtc <= fromUtc) throw new InvalidOperationException("ToUtc must be greater than FromUtc.");

        var connection = await _connectionRepository.GetByIdAsync(tenantMyPosConnectionId, cancellationToken);
        if (connection is null || connection.TenantId != tenantId) throw new KeyNotFoundException("myPOS connection not found.");
        if (!connection.IsActive) throw new InvalidOperationException("myPOS connection is not active.");

        var clientSecret = _secretEncryptionService.Decrypt(connection.ClientSecretEncrypted);

        if (string.IsNullOrWhiteSpace(clientSecret)) throw new InvalidOperationException("myPOS client secret is missing.");
        if (string.IsNullOrWhiteSpace(connection.ClientId)) throw new InvalidOperationException("myPOS Klantnummer ontbreekt.");

        var accessToken = await GetAccessTokenAsync(connection.AuthUrl, connection.ClientId, clientSecret, cancellationToken);

        // De myPOS transactions-API verwacht het Klantnummer (Client ID) in de API-Key-header,
        // niet het Klantgeheim. Er is geen aparte API-sleutel.
        var apiKey = connection.ClientId.Trim();
        var requestId = Guid.NewGuid().ToString("N");
        var importedUtc = DateTime.UtcNow;

        var rawItems = await FetchTransactionsAsync(
            connection.TransactionsApiBaseUrl,
            accessToken,
            apiKey,
            requestId,
            fromUtc,
            toUtc,
            cancellationToken);

        var transactions = rawItems
            .Select(item => TryMapTransaction(tenantId, connection.Id, requestId, item, importedUtc))
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        var duplicateKeys = transactions
    .GroupBy(x => new
    {
        x.TenantId,
        x.TenantMyPosConnectionId,
        x.MyPosTransactionId
    })
    .Where(x => x.Count() > 1)
    .Select(x => x.Key)
    .ToHashSet();

        if (duplicateKeys.Count > 0)
        {
            var originalCount = transactions.Count;

            _logger.LogWarning(
                "myPOS import bevat dubbele transacties binnen dezelfde download. TenantId: {TenantId}, ConnectionId: {ConnectionId}, DuplicateGroups: {DuplicateGroups}.",
                tenantId,
                connection.Id,
                duplicateKeys.Count);

            transactions = transactions
                .GroupBy(x => new
                {
                    x.TenantId,
                    x.TenantMyPosConnectionId,
                    x.MyPosTransactionId
                })
                .Select(x => x.OrderByDescending(t => t.ImportedUtc).First())
                .ToList();

            _logger.LogWarning(
                "myPOS dubbele transacties uit importset verwijderd. TenantId: {TenantId}, ConnectionId: {ConnectionId}, OriginalCount: {OriginalCount}, DeduplicatedCount: {DeduplicatedCount}, RemovedCount: {RemovedCount}.",
                tenantId,
                connection.Id,
                originalCount,
                transactions.Count,
                originalCount - transactions.Count);
        }

          var upsertResult = transactions.Count == 0
             ? new MyPosRawTransactionUpsertResultDto()
             : await _rawTransactionRepository.UpsertRangeAsync(transactions, cancellationToken);

        _logger.LogInformation(
            "myPOS import afgerond. TenantId: {TenantId}, ConnectionId: {ConnectionId}, Fetched: {Fetched}, Mapped: {Mapped}, Inserted: {Inserted}, Updated: {Updated}, Skipped: {Skipped}, DuplicateInImport: {DuplicateInImport}.",
            tenantId,
            connection.Id,
            rawItems.Count,
            transactions.Count,
            upsertResult.InsertedCount,
            upsertResult.UpdatedCount,
            upsertResult.SkippedCount,
            upsertResult.DuplicateInImportCount);

        return new MyPosTransactionImportResultDto
        {
            TenantId = tenantId,
            TenantMyPosConnectionId = connection.Id,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            FetchedCount = rawItems.Count,
            InsertedOrUpdatedCount = upsertResult.DatabaseOperationCount,
            InsertedCount = upsertResult.InsertedCount,
            UpdatedCount = upsertResult.UpdatedCount,
            SkippedCount = upsertResult.SkippedCount,
            DuplicateInImportCount = upsertResult.DuplicateInImportCount,
            Message = rawItems.Count == 0
         ? "myPOS download geslaagd, geen transacties gevonden."
         : "myPOS download geslaagd en raw transacties verwerkt."
        };
    }

    public async Task<IReadOnlyList<MyPosRawTransactionDto>> GetRawTransactionsAsync(
        Guid tenantId,
        DateTime fromUtc,
        DateTime toUtc,
        bool includeExported = false,
        CancellationToken cancellationToken = default)
    {
        var transactions = await _rawTransactionRepository.GetByTenantAsync(tenantId, fromUtc, toUtc, cancellationToken);

        if (!includeExported)
        {
            transactions = transactions.Where(t => !t.IsExported).ToList();
        }

        return transactions.Select(MapToDto).ToList();
    }

    public async Task<ConnectionTestResultDto> TestConnectionAsync(
        Guid tenantId,
        Guid tenantMyPosConnectionId,
        CancellationToken cancellationToken = default)
    {
        var connection = await _connectionRepository.GetByIdAsync(tenantMyPosConnectionId, cancellationToken);
        if (connection is null || connection.TenantId != tenantId)
        {
            return new ConnectionTestResultDto { Success = false, Provider = "myPOS", Message = "myPOS-koppeling niet gevonden." };
        }

        var clientSecret = _secretEncryptionService.Decrypt(connection.ClientSecretEncrypted);

        if (string.IsNullOrWhiteSpace(connection.ClientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return new ConnectionTestResultDto
            {
                Success = false,
                Provider = "myPOS",
                Message = "myPOS Klantnummer of Klantgeheim ontbreekt."
            };
        }

        try
        {
            var token = await GetAccessTokenAsync(connection.AuthUrl, connection.ClientId, clientSecret, cancellationToken);

            if (string.IsNullOrWhiteSpace(token))
            {
                return new ConnectionTestResultDto
                {
                    Success = false,
                    Provider = "myPOS",
                    Message = "myPOS gaf een leeg access_token terug.",
                    TestedUrl = connection.AuthUrl
                };
            }

            // Ook de transactions-API zelf aanspreken (OAuth alleen zegt niks over de API-toegang).
            await FetchTransactionTotalCountAsync(
                connection.TransactionsApiBaseUrl,
                token,
                connection.ClientId.Trim(),
                Guid.NewGuid().ToString("N"),
                DateTime.UtcNow.AddDays(-1),
                DateTime.UtcNow,
                cancellationToken);

            return new ConnectionTestResultDto
            {
                Success = true,
                Provider = "myPOS",
                Message = "myPOS-authenticatie en transactie-API geslaagd.",
                TestedUrl = connection.TransactionsApiBaseUrl
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "myPOS verbindingstest mislukt. TenantId: {TenantId}.", tenantId);

            return new ConnectionTestResultDto
            {
                Success = false,
                Provider = "myPOS",
                Message = ex.Message,
                TestedUrl = connection.AuthUrl
            };
        }
    }

    public async Task<MyPosBalanceOverviewResultDto> GetBalanceOverviewAsync(
        Guid tenantId,
        MyPosBalanceOverviewRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new InvalidOperationException("TenantId is required.");
        if (request.TenantMyPosConnectionId == Guid.Empty) throw new InvalidOperationException("TenantMyPosConnectionId is required.");
        if (request.ToUtc <= request.FromUtc) throw new InvalidOperationException("ToUtc must be greater than FromUtc.");

        var connection = await _connectionRepository.GetByIdAsync(request.TenantMyPosConnectionId, cancellationToken);
        if (connection is null || connection.TenantId != tenantId) throw new KeyNotFoundException("myPOS connection not found.");
        if (!connection.IsActive) throw new InvalidOperationException("myPOS connection is not active.");

        var clientSecret = _secretEncryptionService.Decrypt(connection.ClientSecretEncrypted);

        if (string.IsNullOrWhiteSpace(clientSecret)) throw new InvalidOperationException("myPOS client secret is missing.");
        if (string.IsNullOrWhiteSpace(connection.ClientId)) throw new InvalidOperationException("myPOS Klantnummer ontbreekt.");

        var referenceUtc = DateTime.SpecifyKind(request.ReferenceUtc, DateTimeKind.Utc);
        var fromUtc = DateTime.SpecifyKind(request.FromUtc, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(request.ToUtc, DateTimeKind.Utc);

        // De transacties moeten opgehaald worden over het volledige bereik tussen de
        // gevraagde periode EN het referentietijdstip (dat buiten de gevraagde periode kan liggen).
        var fetchFromUtc = referenceUtc < fromUtc ? referenceUtc : fromUtc;
        var fetchToUtc = referenceUtc > toUtc ? referenceUtc : toUtc;

        var accessToken = await GetAccessTokenAsync(connection.AuthUrl, connection.ClientId, clientSecret, cancellationToken);
        var apiKey = connection.ClientId.Trim();
        var requestId = Guid.NewGuid().ToString("N");

        var rawItems = await FetchTransactionsAsync(
            connection.TransactionsApiBaseUrl,
            accessToken,
            apiKey,
            requestId,
            fetchFromUtc,
            fetchToUtc,
            cancellationToken);

        var sortedTransactions = rawItems
            .Select(item => (
                DateUtc: TryGetDateTime(item, "date") ?? TryGetDateTime(item, "transaction_date") ?? TryGetDateTime(item, "created_at"),
                Amount: TryGetDecimal(item, "transaction_amount") ?? TryGetDecimal(item, "transactionAmount") ?? TryGetDecimal(item, "amount") ?? 0m))
            .Where(x => x.DateUtc is not null)
            .Select(x => (DateUtc: DateTime.SpecifyKind(x.DateUtc!.Value, DateTimeKind.Utc), x.Amount))
            .OrderBy(x => x.DateUtc)
            .ToList();

        // Cumulatieve som van alle transacties met datum < x (halfopen interval-conventie).
        decimal CumBefore(DateTime x) => sortedTransactions.Where(t => t.DateUtc < x).Sum(t => t.Amount);

        var cumAtReference = CumBefore(referenceUtc);

        decimal BalanceAt(DateTime x) => request.ReferenceBalance + (CumBefore(x) - cumAtReference);

        var periods = BuildPeriodBoundaries(fromUtc, toUtc, request.Granularity);
        var periodDtos = new List<MyPosBalancePeriodDto>(periods.Count);

        foreach (var (periodFromUtc, periodToUtc, label) in periods)
        {
            var beginBalance = Math.Round(BalanceAt(periodFromUtc), 2, MidpointRounding.AwayFromZero);
            var endBalance = Math.Round(BalanceAt(periodToUtc), 2, MidpointRounding.AwayFromZero);
            var transactionCount = sortedTransactions.Count(t => t.DateUtc >= periodFromUtc && t.DateUtc < periodToUtc);

            periodDtos.Add(new MyPosBalancePeriodDto
            {
                Label = label,
                FromUtc = periodFromUtc,
                ToUtc = periodToUtc,
                BeginBalance = beginBalance,
                EndBalance = endBalance,
                Mutation = Math.Round(endBalance - beginBalance, 2, MidpointRounding.AwayFromZero),
                TransactionCount = transactionCount
            });
        }

        var totalTransactionCount = sortedTransactions.Count(t => t.DateUtc >= fromUtc && t.DateUtc < toUtc);

        _logger.LogInformation(
            "myPOS saldo-overzicht berekend. TenantId: {TenantId}, ConnectionId: {ConnectionId}, ReferenceUtc: {ReferenceUtc}, ReferenceBalance: {ReferenceBalance}, FromUtc: {FromUtc}, ToUtc: {ToUtc}, Granularity: {Granularity}, Periods: {PeriodCount}, TotalTransactionCount: {TotalTransactionCount}.",
            tenantId,
            connection.Id,
            referenceUtc,
            request.ReferenceBalance,
            fromUtc,
            toUtc,
            request.Granularity,
            periodDtos.Count,
            totalTransactionCount);

        return new MyPosBalanceOverviewResultDto
        {
            TenantId = tenantId,
            TenantMyPosConnectionId = connection.Id,
            ReferenceBalance = request.ReferenceBalance,
            ReferenceUtc = referenceUtc,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            Granularity = request.Granularity,
            TotalTransactionCount = totalTransactionCount,
            Periods = periodDtos
        };
    }

    private static TimeZoneInfo GetNlTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");
        }
    }

    /// <summary>
    /// Verdeelt [fromUtc, toUtc) in sub-periodes (maand/kwartaal/jaar), uitgelijnd op NL-kalendergrenzen.
    /// De eerste en laatste sub-periode worden geclipt aan fromUtc/toUtc.
    /// </summary>
    private static List<(DateTime FromUtc, DateTime ToUtc, string Label)> BuildPeriodBoundaries(
        DateTime fromUtc,
        DateTime toUtc,
        string granularity)
    {
        var result = new List<(DateTime FromUtc, DateTime ToUtc, string Label)>();

        if (string.Equals(granularity, "None", StringComparison.OrdinalIgnoreCase))
        {
            result.Add((fromUtc, toUtc, "Periode"));
            return result;
        }

        var nlTz = GetNlTimeZone();
        var fromLocal = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, nlTz);
        var toLocal = TimeZoneInfo.ConvertTimeFromUtc(toUtc, nlTz);
        var nlCulture = CultureInfo.GetCultureInfo("nl-NL");

        DateTime cursor;

        if (string.Equals(granularity, "Year", StringComparison.OrdinalIgnoreCase))
        {
            cursor = new DateTime(fromLocal.Year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        }
        else if (string.Equals(granularity, "Quarter", StringComparison.OrdinalIgnoreCase))
        {
            var quarterStartMonth = ((fromLocal.Month - 1) / 3 * 3) + 1;
            cursor = new DateTime(fromLocal.Year, quarterStartMonth, 1, 0, 0, 0, DateTimeKind.Unspecified);
        }
        else
        {
            cursor = new DateTime(fromLocal.Year, fromLocal.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        }

        while (cursor < toLocal)
        {
            var next = string.Equals(granularity, "Year", StringComparison.OrdinalIgnoreCase)
                ? cursor.AddYears(1)
                : string.Equals(granularity, "Quarter", StringComparison.OrdinalIgnoreCase)
                    ? cursor.AddMonths(3)
                    : cursor.AddMonths(1);

            var periodStartLocal = cursor < fromLocal ? fromLocal : cursor;
            var periodEndLocal = next > toLocal ? toLocal : next;

            var label = string.Equals(granularity, "Year", StringComparison.OrdinalIgnoreCase)
                ? cursor.Year.ToString(CultureInfo.InvariantCulture)
                : string.Equals(granularity, "Quarter", StringComparison.OrdinalIgnoreCase)
                    ? $"Q{(((cursor.Month - 1) / 3) + 1)} {cursor.Year}"
                    : cursor.ToString("MMMM yyyy", nlCulture);

            var periodStartUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(periodStartLocal, DateTimeKind.Unspecified), nlTz);
            var periodEndUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(periodEndLocal, DateTimeKind.Unspecified), nlTz);

            result.Add((periodStartUtc, periodEndUtc, label));

            cursor = next;
        }

        return result;
    }

    private async Task<string> GetAccessTokenAsync(
     string authUrl,
     string clientId,
     string clientSecret,
     CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(authUrl))
        {
            throw new InvalidOperationException("myPOS AuthUrl is missing.");
        }

        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException("myPOS ClientId is missing.");
        }

        if (string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new InvalidOperationException("myPOS ClientSecret is missing.");
        }

        _logger.LogDebug(
            "myPOS access token ophalen gestart. AuthUrl: {AuthUrl}, ClientIdLength: {ClientIdLength}, ClientSecretLength: {ClientSecretLength}.",
            authUrl,
            clientId.Trim().Length,
            clientSecret.Trim().Length);

        var credentials = Convert.ToBase64String(
            Encoding.ASCII.GetBytes($"{clientId.Trim()}:{clientSecret.Trim()}"));

        using var request = new HttpRequestMessage(HttpMethod.Post, authUrl)
        {
            Content = new StringContent(
                "grant_type=client_credentials",
                Encoding.UTF8,
                "application/x-www-form-urlencoded")
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "myPOS token ophalen mislukt. StatusCode: {StatusCode}, ResponseLength: {ResponseLength}, ResponsePreview: {ResponsePreview}.",
                (int)response.StatusCode,
                body.Length,
                Truncate(body));

            throw new InvalidOperationException(
                $"myPOS token ophalen mislukt met HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(body);

        if (!doc.RootElement.TryGetProperty("access_token", out var accessTokenElement))
        {
            _logger.LogWarning(
                "myPOS token response bevat geen access_token. ResponseLength: {ResponseLength}, ResponsePreview: {ResponsePreview}.",
                body.Length,
                Truncate(body));

            throw new InvalidOperationException("myPOS token response does not contain an access_token.");
        }

        var accessToken = accessTokenElement.GetString();

        if (string.IsNullOrWhiteSpace(accessToken))
        {
            throw new InvalidOperationException("myPOS returned an empty access_token.");
        }

        _logger.LogDebug("myPOS access token succesvol opgehaald.");

        return accessToken;
    }

    private async Task<int> FetchTransactionTotalCountAsync(
     string baseUrl,
     string accessToken,
     string apiKey,
     string requestId,
     DateTime fromUtc,
     DateTime toUtc,
     CancellationToken cancellationToken)
    {
        const int maxAttempts = 4;

        // limit=100 (i.p.v. 1): myPOS negeert de limit-parameter toch (pagina's zijn altijd
        // 100 groot), en met dezelfde limit als de echte paginering blijft het gedrag identiek
        // aan de daadwerkelijke fetch-calls.
        var url = BuildTransactionsEndpoint(
            baseUrl,
            fromUtc,
            toUtc,
            page: 1,
            limit: 100);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            AddMyPosHeaders(request, accessToken, apiKey, requestId);

            _logger.LogInformation(
                "myPOS totaal aantal transacties ophalen via limit=1. Attempt: {Attempt}/{MaxAttempts}, FromUtc: {FromUtc}, ToUtc: {ToUtc}.",
                attempt,
                maxAttempts,
                fromUtc,
                toUtc);

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            var json = await response.Content.ReadAsStringAsync(cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var totalRecords = ReadTotalCountFromMyPosResponse(json);

                _logger.LogInformation(
                    "myPOS totaal aantal transacties opgehaald. TotalRecords: {TotalRecords}, FromUtc: {FromUtc}, ToUtc: {ToUtc}.",
                    totalRecords,
                    fromUtc,
                    toUtc);

                return totalRecords;
            }

            if (IsTransientStatusCode(response.StatusCode) && attempt < maxAttempts)
            {
                var delay = TimeSpan.FromSeconds(attempt * 2);

                _logger.LogWarning(
                    "myPOS totaal ophalen tijdelijk mislukt. Attempt: {Attempt}/{MaxAttempts}, StatusCode: {StatusCode}, Wacht: {DelaySeconds}s, CloudflareDiagnostics: {CloudflareDiagnostics}, ResponsePreview: {ResponsePreview}.",
                    attempt,
                    maxAttempts,
                    (int)response.StatusCode,
                    delay.TotalSeconds,
                    DescribeCloudflareDiagnostics(response),
                    Truncate(json));

                await Task.Delay(delay, cancellationToken);
                continue;
            }

            _logger.LogWarning(
                "myPOS totaal ophalen mislukt. StatusCode: {StatusCode}, CloudflareDiagnostics: {CloudflareDiagnostics}, ResponsePreview: {ResponsePreview}.",
                (int)response.StatusCode,
                DescribeCloudflareDiagnostics(response),
                Truncate(json));

            throw new HttpRequestException(
                $"myPOS total retrieval failed with HTTP {(int)response.StatusCode}: {Truncate(json)}");
        }

        throw new HttpRequestException("myPOS total retrieval failed after multiple attempts.");
    }
    private static int ReadTotalCountFromMyPosResponse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return 0;
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var candidateRoots = new List<JsonElement> { root };

        // myPOS nest het totaal onder "pagination": {"page_size":100,"page":N,"total":T}.
        // Zonder deze check valt de methode terug op de array-lengte van de huidige pagina,
        // wat bij limit=1-probes en bredere periodes tot een veel te laag (en dus afgekapt) totaal leidt.
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("pagination", out var paginationElement) &&
            paginationElement.ValueKind == JsonValueKind.Object)
        {
            candidateRoots.Insert(0, paginationElement);
        }

        foreach (var candidateRoot in candidateRoots)
        {
            foreach (var propertyName in new[]
                     {
                     "total",
                     "total_count",
                     "totalCount",
                     "total_records",
                     "totalRecords",
                     "records_total",
                     "recordsTotal",
                     "count"
                 })
            {
                if (candidateRoot.ValueKind == JsonValueKind.Object &&
                    candidateRoot.TryGetProperty(propertyName, out var totalElement) &&
                    totalElement.ValueKind == JsonValueKind.Number &&
                    totalElement.TryGetInt32(out var total))
                {
                    return total;
                }
            }
        }

        var itemsArray = GetItemsArray(root);

        if (itemsArray is not null &&
            itemsArray.Value.ValueKind == JsonValueKind.Array)
        {
            return itemsArray.Value.GetArrayLength();
        }

        return 0;
    }

    private static string BuildTransactionsEndpoint(
     string baseUrl,
     DateTime fromUtc,
     DateTime toUtc,
     int page,
     int limit)
    {
        var from = DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc)
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        var to = DateTime.SpecifyKind(toUtc, DateTimeKind.Utc)
            .ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        return $"{baseUrl}/transactions" +
               $"?from_date={Uri.EscapeDataString(from)}" +
               $"&to_date={Uri.EscapeDataString(to)}" +
               $"&limit={limit}" +
               $"&page={page}";
    }

    private static JsonElement? GetItemsArray(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array) return root;
        foreach (var propertyName in new[] { "data", "items", "transactions", "value", "result" })
        {
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.Array)
            {
                return property;
            }
        }
        return null;
    }

    private static MyPosRawTransaction? TryMapTransaction(Guid tenantId, Guid connectionId, string requestId, JsonElement item, DateTime importedUtc)
    {
        var myPosTransactionId = TryGetLong(item, "id");
        if (myPosTransactionId is null || myPosTransactionId.Value <= 0) return null;

        var transactionType = TryGetString(item, "transaction_type") ?? TryGetString(item, "transactionType");
        if (string.IsNullOrWhiteSpace(transactionType)) return null;

        var amount = TryGetDecimal(item, "transaction_amount") ?? TryGetDecimal(item, "transactionAmount") ?? TryGetDecimal(item, "amount") ?? 0m;
        var transactionUtc = TryGetDateTime(item, "date") ?? TryGetDateTime(item, "transaction_date") ?? TryGetDateTime(item, "created_at") ?? importedUtc;

        return new MyPosRawTransaction
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            TenantMyPosConnectionId = connectionId,
            MyPosTransactionId = myPosTransactionId.Value,
            AccountNumber = TryGetString(item, "account_number"),
            Ruid = TryGetString(item, "ruid"),
            ReferenceNumberType = TryGetInt(item, "reference_number_type"),
            BillingDescriptor = TryGetString(item, "billing_descriptor"),
            PanMasked = TryGetString(item, "pan_masked"),
            Description = TryGetString(item, "description"),
            PaymentReference = TryGetString(item, "payment_reference"),
            TransactionType = transactionType.Trim(),
            TransactionCurrency = TryGetString(item, "transaction_currency") ?? TryGetString(item, "currency"),
            TransactionAmount = amount,
            OriginalCurrency = TryGetString(item, "original_currency"),
            OriginalAmount = TryGetDecimal(item, "original_amount"),
            TransactionUtc = DateTime.SpecifyKind(transactionUtc, DateTimeKind.Utc),
            Sign = TryGetString(item, "sign"),
            ReferenceNumber = TryGetString(item, "reference_number"),
            TerminalId = TryGetString(item, "terminal_id"),
            SerialNumber = TryGetString(item, "serial_number"),
            RequestId = requestId,
            RawJson = item.GetRawText(),
            ImportedUtc = importedUtc,
            IsExported = false,
            ExportBatchId = null
        };
    }

    private static MyPosRawTransactionDto MapToDto(MyPosRawTransaction transaction) => new()
    {
        Id = transaction.Id,
        TenantId = transaction.TenantId,
        TenantMyPosConnectionId = transaction.TenantMyPosConnectionId,
        MyPosTransactionId = transaction.MyPosTransactionId,
        AccountNumber = transaction.AccountNumber,
        Ruid = transaction.Ruid,
        BillingDescriptor = transaction.BillingDescriptor,
        PanMasked = transaction.PanMasked,
        Description = transaction.Description,
        PaymentReference = transaction.PaymentReference,
        TransactionType = transaction.TransactionType,
        TransactionCurrency = transaction.TransactionCurrency,
        TransactionAmount = transaction.TransactionAmount,
        OriginalCurrency = transaction.OriginalCurrency,
        OriginalAmount = transaction.OriginalAmount,
        TransactionUtc = transaction.TransactionUtc,
        Sign = transaction.Sign,
        ReferenceNumber = transaction.ReferenceNumber,
        TerminalId = transaction.TerminalId,
        SerialNumber = transaction.SerialNumber,
        RequestId = transaction.RequestId,
        ImportedUtc = transaction.ImportedUtc,
        IsExported = transaction.IsExported,
        ExportBatchId = transaction.ExportBatchId
    };

    private static string? TryGetString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property)) return null;
        return property.ValueKind switch
        {
            JsonValueKind.String => property.GetString(),
            JsonValueKind.Number => property.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    private static long? TryGetLong(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);
        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static int? TryGetInt(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static decimal? TryGetDecimal(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static DateTime? TryGetDateTime(JsonElement element, string propertyName)
    {
        var raw = TryGetString(element, propertyName);
        return DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto) ? dto.UtcDateTime : null;
    }

    private static string Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return value.Length <= 500 ? value : value[..500] + "...";
    }


    private static void AddMyPosHeaders(
    HttpRequestMessage request,
    string accessToken,
    string apiKey,
    string requestId)
    {
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");
        request.Headers.TryAddWithoutValidation("API-Key", apiKey);
        request.Headers.TryAddWithoutValidation("X-Request-ID", requestId);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
    }

    // Diagnostisch: welke Cloudflare-regel een request blokkeerde (cf-mitigated/cf-ray),
    // zonder gevoelige data (token/geheim) te loggen. Nooit zelf doorgestuurd naar de gebruiker.
    private static string DescribeCloudflareDiagnostics(HttpResponseMessage response)
    {
        static string? GetHeader(HttpResponseMessage response, string name) =>
            response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;

        var server = GetHeader(response, "Server");
        var cfRay = GetHeader(response, "cf-ray");
        var cfMitigated = GetHeader(response, "cf-mitigated");
        var protocolVersion = response.Version.ToString();

        return $"Server={server ?? "-"}, cf-ray={cfRay ?? "-"}, cf-mitigated={cfMitigated ?? "-"}, HttpVersion={protocolVersion}";
    }

    private static IReadOnlyList<JsonElement> ParseTransactionItems(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var itemsArray = GetItemsArray(root);

        if (itemsArray is null || itemsArray.Value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<JsonElement>();

        foreach (var item in itemsArray.Value.EnumerateArray())
        {
            result.Add(item.Clone());
        }

        return result;
    }

    private static bool IsTransientStatusCode(System.Net.HttpStatusCode statusCode)
    {
        return statusCode == System.Net.HttpStatusCode.TooManyRequests ||
               statusCode == System.Net.HttpStatusCode.BadGateway ||
               statusCode == System.Net.HttpStatusCode.ServiceUnavailable ||
               statusCode == System.Net.HttpStatusCode.GatewayTimeout;
    }

    private static string CreatePreview(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        const int maxLength = 500;

        return value.Length <= maxLength
            ? value
            : value[..maxLength];
    }
}
