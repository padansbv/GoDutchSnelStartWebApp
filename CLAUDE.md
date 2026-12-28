# GoDutchSnelStartWebApp — Projectdocumentatie

## Wat doet deze applicatie?

Een ASP.NET Core 10 web-API die banktransacties uit **GoDutch** (betaalplatform) automatisch importeert in **SnelStart** (boekhoudpakket). Daarnaast ondersteunt de app **MyPos**-transacties en biedt het een multi-tenant architectuur.

## Solution-structuur

| Project | Laag | Rol |
|---|---|---|
| `GoDutchSnelStartWebApp.Domain` | Domain | Entiteiten, enums, value objects, geen externe dependencies |
| `GoDutchSnelStartWebApp.Application` | Application | Services, interfaces, DTO's, use cases, DI-registratie (`AddApplicationServices`) |
| `GoDutchSnelStartWebApp.Infrastructure` | Infrastructure | Repositories (ADO.NET/stored procs), externe HTTP-clients, achtergrondworkers |
| `GoDutchSnelStartWebApp.Web` | Presentation | REST API controllers, middleware, Swagger |
| `GoDutchSnelStartWebApp.Portal` | Presentation | Blazor-portal (heeft ProjectReference naar Application) |
| `GoDutchSnelStartWebApp.Tests` | Tests | xUnit-tests, Moq |

## Afhankelijkheidsrichting (Clean Architecture)

```
Web → Application → Domain
          ↑
   Infrastructure
```

- DI: `AddApplicationServices()` (Application-laag) registreert alle Application-services; `AddInfrastructureServices()` (Infrastructure-laag) registreert alleen repositories, HTTP-clients, generators, encryptie en achtergrondworkers.
- Infrastructure verwijst zowel naar Application als (transitief overbodig) direct naar Domain.

## Technologie

- .NET 10 / ASP.NET Core 10
- ADO.NET met stored procedures (geen ORM)
- SQL Server via `ISqlConnectionFactory` / `SqlConnectionFactory`
- Serilog (structured logging)
- DPAPI voor wachtwoordencryptie (`DpapiSecretEncryptionService`) — Windows-only
- xUnit + Moq voor tests

## Domeinentiteiten

- `Tenant` — klant/organisatie
- `BankAccount` — bankrekening per tenant
- `BankAccountSetting` — SnelStart-instellingen per bankrekening
- `TenantGoDutchConnection` — GoDutch API-koppeling per tenant
- `TenantSnelStartConnection` — SnelStart API-koppeling per tenant
- `TenantGoDutchManagedIntegration` — GoDutch v2 managed integration per tenant (manager-key DPAPI-versleuteld, onboarding-status, `UseV2ForSync`); aparte tabel naast de v1-`TenantGoDutchConnection`
- `SnelStartAdministration` — SnelStart-administratie per tenant
- `BankAccountSnelStartLink` — koppeling tussen bankrekening en SnelStart-administratie (incl. auto-sync planning)
- `GoDutchImportRun` — logboek per sync-run (private ctor + `Start()` / `Reconstitute()` / `MarkSucceeded/Skipped/Failed()`)
- `MyPosRawTransaction` / `TenantMyPosConnection` / `MyPosTransactionTypeMapping` / `MyPosExportBatch` — MyPos-module

### Enums (Domain/Enums)

`TenantStatus`, `ImportRunStatus`, `ImportRunTriggerSource`, `SnelStartConnectionType`, `SnelStartExportFormat`, `MyPosExportBatchStatus`, `MyPosExportTarget`, `AppModule`. Repositories parsen met `Enum.Parse(..., ignoreCase: true)`.

### Value Objects (Domain)

`SnelStartGrootboekRef(Guid Id, string Nummer, string Naam)` en `SnelStartDagboekRef(Guid Id, string Code, string Naam)` — toegepast op `BankAccount`, `TenantMyPosConnection`, `MyPosExportBatch`, `MyPosTransactionTypeMapping`, `MyPosExportBatchLine`.

## SnelStart-authenticatie

Elke SnelStart B2B-call gebruikt twee sleutels:

- **Maatwerksleutel** (client key) — per tenant, versleuteld opgeslagen (`TenantSnelStartConnection.ClientKeyEncrypted`, of `BankAccountSetting.SnelStartClientKey`). Wordt ingewisseld voor een bearer-token.
- **Subscription key** (`Ocp-Apim-Subscription-Key`) — **app-breed**, één waarde voor alle tenants. **Enige bron: configuratie** `SnelStartGlobal:SubscriptionKey` (in `appsettings.Production.json` op de server, niet in source control). Wordt nooit per tenant of per bankrekening opgeslagen.

Alle SnelStart-verbruikers (`ConnectionTestService`, `SnelStartLookupService`, `SnelStartBankStatementImporter`, `SnelStartLatestBookingDateService`, `MyPosExportBatchExportService`) lezen de subscription key via `SnelStartGlobalOptions.RequireSubscriptionKey()`. De DB-kolommen `TenantSnelStartConnection.SubscriptionKeyEncrypted` en `BankAccountSetting.SnelStartSubscriptionKeyEncrypted` zijn dood (leeggemaakt in migratie `20260831_SnelStart_SubscriptionKey_ConfigOnly.sql`) en wachten op een latere drop-migratie; de DTO-velden `SubscriptionKey` / `SnelStartSubscriptionKey` worden server-side genegeerd.

## GoDutch-authenticatie (v1 → v2 in overgang)

- **v1 (huidig in productie):** Basic Auth per tenant via `TenantGoDutchConnection` (Username + DPAPI-versleuteld wachtwoord). Verbindingstest: `POST /api/tenants/{id}/godutch/connection/test` (`IGoDutchAccountLookupService.TestConnectionAsync`). Die doet read-only `GET api/accounts` met de opgeslagen gegevens, werkt ook bij een inactieve koppeling en geeft het resultaat terug in plaats van een exceptie te gooien. In de Portal is dit de knop "Test verbinding" bij de GoDutch-credentials op Bankaccounts.
- **v2 (in opbouw):** OAuth2 client_credentials tegen `POST {ApiBaseUrl}/api/v2/oauth/token/`. Eén Padans-partneraccount; `GoDutchGlobal:ClientId` / `ClientSecret` / `ApiBaseUrl` (standaard `https://backend.godutch.com`, acceptance `https://backend.acceptance.godutch.com`) **alleen** in `appsettings.Production.json`. `GoDutchAccessTokenProvider` (singleton) cachet tokens per partner/manager_key. Partnertoken = onboardings/webhooks/managers; bank-endpoints vereisen een manager-scoped token (`manager_key` per tenant, opgeslagen in `TenantGoDutchManagedIntegration`).
  - Verbindingstest: `GET /api/godutch-partner/connection-test` (beheerder-only, read-only). In de Portal is dit de knop "Test v2-partnerverbinding" op de v2-kaart.
  - Koppel-flow per tenant: `api/tenants/{id}/godutch-v2` (status, `POST manager`, `POST onboarding`, `POST onboarding/refresh-status`, `POST use-v2-for-sync`; beheerder-only). In de Portal: kaart "GoDutch v2-koppeling" op de Bankaccounts-pagina (alleen Beheerder), met twee aparte paden:
    - **Bestaande v1-klant** (heeft al een GoDutch-rekening): `POST .../manager` (`CreateManagerOnlyAsync`) maakt alléén een manager aan, geen onboarding — no-op als er al een actieve manager is. Geeft `manager_signup_url` terug (de manager koppelt daarmee zijn eigen GoDutch-bankidentiteit). Daarna moet de klant die manager **zelf, handmatig in de GoDutch-app**, uitnodigen als lid van zijn rekening met betaalrechten — niet via onze API.
    - **Nieuwe klant** (nog geen rekening): `POST .../onboarding` (`StartOnboardingAsync`) maakt zo nodig een manager aan én start meteen een onboarding met het managertoken (managed integration, onomkeerbaar — een onboarding met een partnertoken kan nooit meer managed worden).
    - Beide bewaren de manager-key direct na aanmaak (vóór een eventuele onboarding-call), zodat een mislukte onboarding de manager niet laat verdwijnen.
  - `GoDutchManagerKeyRefreshBackgroundWorker` probeert dagelijks alle actieve keys te vernieuwen (400 = nog niet aan de beurt, 404 = verlopen → status Expired).
  - `GoDutchApiException` / `GoDutchAuthenticationException` worden door `ApiExceptionMiddleware` als 502 teruggegeven.
  - **v2-sync-pad (2026-12-18):** `IGoDutchAccountLookupService` en `IGoDutchTransactionService` zijn nu routers (`GoDutchAccountLookupRouter`, `GoDutchTransactionRouter`, Infrastructure): per tenant kiezen ze v1 (Basic Auth, ongewijzigd) of v2 (`GoDutchAccountLookupServiceV2`/`GoDutchTransactionServiceV2`, via `IGoDutchPartnerClient` met een manager-scoped token), op basis van `TenantGoDutchManagedIntegration.UseV2ForSync` + een actieve manager-key. `IGoDutchPartnerClient.GetAccountsAsync`/`GetAccountTransactionsAsync` roepen `GET /api/v2/partners/accounts` resp. `GET /api/v2/partners/accounts/{id}/transactions` aan. Transactie-mapping (bedrag-sign, saldo-anker, periodefilter) en de cross-tenant IBAN/naam-veiligheidsfilter zijn gedeelde Infrastructure-helpers (`GoDutchTransactionMapper`, `GoDutchCrossTenantAccountFilter`) die v1 én v2 identiek gebruiken. `UseV2ForSync` zet je per tenant via `POST .../godutch-v2/use-v2-for-sync` (of de knop op de v2-kaart); vereist een actieve manager, uitzetten kan altijd.
  - **Onbevestigd:** de v2-documentatie noemt voor `GET /accounts/{id}/transactions` "dezelfde velden als v1" (dat een `{"results":[...]}`-envelope gebruikt), maar v2-accounts komen als kale array terug. `GoDutchPartnerClient.GetAccountTransactionsAsync` vangt beide vormen op i.p.v. te gokken; nog niet live getest tegen een echte v2-onboarding (die bestaat nog niet). Test dit eerst op acceptance zodra er een manager + geaccepteerde onboarding is, vóór `UseV2ForSync` ergens op productie aan te zetten.
  - **Let op:** een `POST .../godutch-v2/onboarding` maakt echte managers/onboardings bij GoDutch aan. Doe dat niet op productie om te testen; gebruik acceptance.
  - API-kennis: `docs/GoDutchPartnerApiV2.md`.

## Bouwen, testen en database

- Bouwen/testen via de solution `GoDutchSnelStartWebApp.slnx` (geef die expliciet op; naast de `.slnx` staat een `.slnLaunch.user` in de root): `dotnet build GoDutchSnelStartWebApp.slnx`, `dotnet test GoDutchSnelStartWebApp.slnx`. Het testproject verwijst ook naar Infrastructure (voor tests van de GoDutch-clients).
- Stored procedures staan alleen in de database; versiebeheer loopt via de scripts in `Database/Migrations/*.sql` (naam `yyyyMMdd_Omschrijving.sql`). Draai migraties met `sqlcmd ... -b -I` (QUOTED_IDENTIFIER ON is nodig vanwege een filtered index). Migratie eerst, dan deploy; geef nieuwe proc-parameters een `= NULL`-default.

---

## Clean Architecture-analyse (2026-06-25) — afgehandeld

Een eerdere analyse legde 7 laagschendingen/anti-patterns (FOUT 1–7) en 4 kwaliteitspunten (VERBETERING 8–11) vast. **Alles is geïmplementeerd in commit `b5a4c0d` "Clean Architecture verbeteringen: FOUT 1-7, VERBETERING 8-11" (2026-06-28)**, aangevuld in `5cf216a`. Zie de commit-message voor de details per punt.

Nog openstaande, bewust uitgestelde punten:

- **VERBETERING 9** — Infrastructure verwijst nog direct naar Domain (transitief al via Application). Acceptabel; niet gewijzigd.
- **VERBETERING 10** — NL/EN door elkaar: code Engels, functionele log-berichten Nederlands. Geen volledige opschoning gedaan.
- **VERBETERING 11** — Geen IBAN-validatie als value object in Domain.
