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

## Nog op te vragen

- Request-body van `PATCH /managers/update`; mogelijke `status`-waarden van een onboarding.
- Recipe "Set up managers" en "Managed integration" (volgorde manager ↔ onboarding).
- Accounts-endpoints (lijst rekeningen, transacties, paginering, datumfilters).
- Webhooks: events en signatuurverificatie.
