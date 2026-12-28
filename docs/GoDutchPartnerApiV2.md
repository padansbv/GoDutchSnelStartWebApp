# GoDutch Partner-API v2 — wat we weten

Bron: partner.docs.godutch.com (achter login; screenshots/tekst aangeleverd op 2026-12-10).
Onbekend = nog niet gezien in de docs; niet op gokken zonder verificatie.

## Omgevingen

| Omgeving | Basis-URL |
|---|---|
| Productie | `https://backend.godutch.com` |
| Acceptance (sandbox) | `https://backend.acceptance.godutch.com` |

Configuratie: `GoDutchGlobal:ApiBaseUrl` / `ClientId` / `ClientSecret` (alleen `appsettings.Production.json`).

## Authenticatie

`POST /api/v2/oauth/token/` (form-encoded): `grant_type=client_credentials`, `client_id`, `client_secret`,
optioneel `manager_key`. Antwoord: `access_token`, `token_type: Bearer`, `expires_in` (3600), `scope`.

- **Partnertoken** (zonder `manager_key`): partnerprofiel, onboardings, partnerbrede webhooks, managers.
- **Manager-scoped token** (met `manager_key`): alles van partner + bank-/incasso-endpoints.
  Onboardings aangemaakt met een managertoken worden aan die manager toegeschreven → toegang tot het
  resulterende account blijft behouden (= managed integration).
- Bank-endpoints met partnertoken → `403 This endpoint requires a manager token.`

Rate limit standaard 40 req/s; Swan-backed endpoints (onboardings) daarnaast 4 req/s.

## Endpoints (prefix `/api/v2/partners`)

| Methode | Pad | Opmerkingen |
|---|---|---|
| GET | `/me` | `{ name, type: "INTEGRATION", capabilities: ["onboarding", …] }` |
| GET | `/managers` | lijst — responsvorm/paginering onbekend |
| POST | `/managers` | aanmaken — body `{ name, email, external_id }` (bevestigd 2026-12-10) |
| PATCH | `/managers/update` | body **onbekend** |
| POST | `/managers/refresh` | header `X-Manager-Key: <huidige key>`; nieuwe key alleen binnen `MANAGER_KEY_REFRESH_WINDOW_DAYS` vóór verloop. 400 = nog niet in venster, 404 = ongeldig/verlopen |
| POST | `/onboardings` | zie hieronder |
| GET | `/onboardings` | lijst |
| GET | `/onboardings/converted` | afgeronde onboardings |
| GET/PATCH | `/onboardings/{public_id}` | |
| POST | `/onboardings/{public_id}/send-invitation` | |

Manager-object: `manager_key`, `name`, `email`, `external_id`, `is_active`, `created_at`.
Verloopdatum van de key staat **niet** in het object.

### POST /onboardings (v3 data-contract)

Body: `type` (`company`|`individual`), `external_reference` (≤255), `data` (object, `data.email` verplicht —
onboarding wordt aan dat e-mailadres gebonden), `send_invitation` (bool, write-only), `campaign_consent_at`.

201-antwoord: `id`, `external_reference`, `type`, `status`, `onboarding_url` (link voor de aanvrager, zonder
credentials), `errors`, `account_holder_status`, `kvk_data`, `kvk_number`, `phone_number`, `data`,
`campaign_consent_at`, `document_collection`, `created_at`, `updated_at`.

## Accounts en transacties (banking-capability, manager-scoped token)

Bron: officiële partner.docs.godutch.com-export aangeleverd door de klant op 2026-12-17.

| Methode | Pad | Opmerkingen |
|---|---|---|
| GET | `/accounts` | Kale JSON-array (geen `results`-envelope). Velden: `id`, `name`, `status`, `iban`, `bic`, `subscription_plan`, `country`, `language`, `currency`, `balances.booked.{currency,value}`, `balances.updated_at`, `holder.{name,...}`, `account_holder_id`, `activated_at`, `created_at`, `updated_at`. |
| GET | `/accounts/{account_id}` | Zelfde velden als hierboven, één account. |
| GET | `/accounts/{id}/transactions` | Volgens GoDutch's eigen v1→v2-migratiegids "dezelfde parameters en velden" als v1's `GET /api/accounts/{id}/transactions` (dat een `{"results":[...]}`-envelope gebruikt), plus een `card`-veld; `previous` is altijd `null`. **Niet 1-op-1 bevestigd met een eigen voorbeeldrespons** — `GoDutchPartnerClient.GetAccountTransactionsAsync` vangt daarom zowel een kale array als een `results`-envelope op. |
| GET | `/account-holders` | Kale array. Velden: `id`, `name`, `type` (`Company`/`Individual`), `status`, `verification_status`, `address_line_1`, `city`, `postal_code`, `country`, `legal_form`, `created_at`, `updated_at`. |
| GET | `/account-holders/{id}` | Eén account holder. |

Welke accounts je ziet: de accounts die je zelf via onboardings hebt geopend; met de `impersonation`-capability ook de accounts die de manager's gekoppelde bankidentiteit kan zien (dat laatste repliceert v1's gedeelde-identiteit-gedrag).

Account-status: `Opened`, `Suspended`, `Closing`, `Closed`.

## Migratie v1 → v2 (uit dezelfde export)

- v1 (`/api/...`) is bevroren en wordt uitgefaseerd; GoDutch kondigt data aan via `Deprecation`/`Sunset`-headers.
- `GET /api/accounts(/{id})` → `GET /api/v2/partners/accounts(/{id})`, nu met extra velden (zie boven).
- `GET /api/accounts/{id}/transactions` → `GET /api/v2/partners/accounts/{id}/transactions`, zelfde contract + `card`.
- Polling vervangen door webhooks: `account.updated`, `transaction.updated` (payload bevat alleen ID's; haal de echte data op via de bijbehorende GET).
- Aanbevolen aanpak: v1- en v2-accountlijsten/transacties eerst naast elkaar vergelijken voor een paar accounts, dan pas overschakelen.

## Nog op te vragen

- Request-body van `PATCH /managers/update`; mogelijke `status`-waarden van een onboarding.
- Paginering/datumfilters op `/accounts/{id}/transactions` (als die al bestaan in v1, gelden ze "hetzelfde" in v2 — maar dat is niet met een voorbeeld bevestigd).
- Webhooks: exacte signatuurverificatie-implementatie (events zijn wel bekend, zie hieronder).

## Webhook-events (ter info, nog niet geïmplementeerd)

`onboarding.created`, `onboarding.updated`, `account_holder.verification_status_changed`,
`account.created`, `account.updated`, `transaction.updated`, `account_statement.generated`,
`merchant.created`. Partner-wide (`scope: "partner"`) vs. manager-scoped (`scope: "manager"`) webhooks:
zie `recipes/managers.md#what-managers-share`.
