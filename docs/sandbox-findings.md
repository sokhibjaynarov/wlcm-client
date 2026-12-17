# Sandbox topilmalari

`tools/probe.cs` natijasi, sandbox (`https://apidev.wlcm.uz`), 2026-12-17. Kalitlar sandbox panelidagi onboarding orqali olingan. Bu yerda sir, IP, partner ID'si va nomi yo'q.

Imzo tekshiruvidan o'tganini status ko'rsatadi: `401 invalid_signature` — imzo rad etildi; boshqa har qanday javob (200, 400, 404 biznes xabari bilan, 409) — imzo qabul qilingan.

## Qarorlar

| Savol | Sinalgan variantlar | Natija | Tanlov |
|---|---|---|---|
| Imzo ajratgichi | LF (`"\n"`, bitta belgi) va ikki belgili `\n` (backslash + n), `GET /api/v1/partners/me` | LF → 200; `\\n` → 401 `invalid_signature` | **LF**. `WlcmSignature.Separator = "\n"` |
| Identity endpoint | `/api/v1/integrations/me`, `/api/v1/partners/me`, `/partners/me` | faqat `/api/v1/partners/me` → 200; qolganlari 404 (ikkala ajratgich bilan) | **`/api/v1/partners/me`**. `/api/v1/integrations/me` mavjud emas |
| Yo'l prefiksi | har guruh `/api/v1` bilan va usiz: fiscalization, payments split, orders, generate/link, checkout | `/api/v1` bilan javob beradi; prefikssiz hammasi 404 `not_found` | **Hamma yo'l `/api/v1/...`** |
| Query canonicalization | `GET /api/v1/fiscalization?payment_id=1&external_id=probe`: (a) kalit bo'yicha tartiblangan query imzolandi, (b) yuborilgandek | (a) → 404 "Fiscal receipt not found for this payment" (imzo o'tdi); (b) → 401 | **Kalit bo'yicha tartiblangan.** Maxsus belgilar (bo'shliq, `+`, unicode) sandbox'da sinalmadi: kodlash Python `urlencode` qoidasi bo'yicha (spec 3-bo'lim) |
| Sana formati | `partners/me` `created_at` | `2026-12-16T11:29:46.184430Z` | ISO 8601, `Z` (UTC), 6 kasr raqam. Pending orderda `created_at`, `updated_at`, `performed_at` `null` — hammasi nullable |
| Order status `amount` birligi | order 50000 tiyin bilan yaratildi, keyin status | yaratish javobi `"amount": 50000`; status javobi `"amount": 500.0` | **Status `amount` so'm, JSON raqam (kasrli).** `SomNumberConverter`; `[Experimental]` kerak emas |
| Takror `external_id` (spec 9-jadval #12) | bekor qilingan order'ning `external_id`si bilan qayta `POST /api/v1/integrations/orders` | 409 `{"detail":"Order already exists with this external_id","code":"conflict"}` | `external_id` partner ichida unikal, bekor qilingandan keyin ham. Mavjud order qaytarilmaydi, `external_id` bo'yicha qidirish yo'q. Checkout'dagi takror sinalmadi |

## Javob shakllari (sandbox)

- **Xato body'si:** `{"detail": "<matn>", "code": "<kod>"}` — 400, 401, 404, 409'da bir xil. Ko'rilgan kodlar: `not_found`, `invalid_signature`, `bad_request`, `conflict`.
- **`GET /api/v1/partners/me`:** `id`, `name`, `company_name`, `receipt_item_name`, `email` (sandbox'da email bo'lmagan matn — tekshirilmaydigan satr), `phone`, `partner_type` (bo'sh satr), `status` (satr, `"1"`), `is_active`, `created_at`, `short_id`, `sub_partners` (massiv), `cancel_payment_enabled`, `show_phone_number`. `uuid` va `api_keys` yo'q.
- **`POST /api/v1/integrations/orders`:** `order_id` (raqam), `order_uuid` (GUID satr), `external_id`, `amount` (tiyin, so'rovdagidek), `status: "created"` — hujjatdagi `pending|paid|cancelled` ro'yxatida yo'q qiymat.
- **`GET /api/v1/integrations/orders/{id}/status`:** `order_id`, `external_order_id` (yaratishdagi `external_id` shu nom bilan), `payment_id`, `amount` (so'm), `status` (yaratilgandan keyin darhol `"pending"`), `state` (1), `gateway`, `transaction_id`, `is_paid`, `is_pending`, `is_cancelled`, `is_completed`, `error_code`, `error_message`, `created_at`, `updated_at`, `performed_at`, `fiscal_url`.
- **`POST /api/v1/integrations/generate/link`:** `order_id`, `external_id`, `checkout_url` (sandbox'da `https://sandbox.wlcm.uz/pay/click/{order_id}?return_url=…`).
- **`POST /api/v1/integrations/orders/{id}/cancel`:** `{"order_id": …, "canceled": true}` (`canceled` — bitta `l`).
- **`POST /api/v1/integrations/checkout`** (`click`): `order_id`, `external_id`, `state` (1), `payment_session`, `checkout_url`, `message`, `transaction_id`, `otp_sent_phone`, `cid`. Checkout order yaratadi; uni `orders/{id}/cancel` bekor qiladi.
- **`GET /api/v1/payments/{id}/split`:** begona yoki order'siz to'lovga 400 `bad_request` "Payment has no associated order".

## Onboarding

Sandbox panelidagi POST formasi body'da faqat `name` so'raydi (panelning umumiy kartasidagi "username, password" matni eskirgan). `WlcmOnboardingClient` `{name}` yuboradi — to'g'ri. `tools/onboard.cs` API'ga qarshi ishga tushirilmadi.

## Kutubxonaning sandbox testlari (2026-12-17)

`dotnet test --project tests/Wlcm.Client.SandboxTests`, kutubxonaning o'z imzo va modellari bilan: 8 tadan 7 tasi o'tdi.

- O'tdi: `partners/me`; order yaratish, status, Click va Payme link, bekor qilish; status `amount` 50000 tiyin bo'lib o'qiladi; takror `external_id` → 409 `conflict`; Click checkout (summa tiyinda yuboriladi, status 500 so'm qaytaradi); webhook yaratish, ro'yxat, o'chirib qo'yish (`is_active: false`), deliveries, o'chirish; obuna yaratish, olish, bekor qilish.
- `GET /api/v1/integrations/partners/{id}/payment-providers`: imzo qabul qilindi, javob o'qildi, lekin `providers` bo'sh massiv (`[]`). Kalit bo'lmaganida `null` kelib, test boshqa xato bilan yiqilardi. Shu run'da Click va Payme link hamda Click checkout ishladi, demak ro'yxat to'lovga ruxsat bermaydi: u hamkorning provayder sozlamalari (label, ikonka, foiz), sandbox hamkorida sozlanmagan. Test endi ro'yxat tarkibini emas, shaklini tekshiradi (`partner_id` o'z ID'miz, har provayderda `label` bor); u qayta ishga tushirilishi kerak.

## Sinalmaganlar

Obunani faollashtirish, yechish, refund va fiskal chek (WLCM'da bog'langan karta kerak), `fiscalization/register`, split va fiskal summalarining birligi, query'dagi maxsus belgilar, webhook'ning haqiqiy yetkazilishi, onboarding API.

## Karta (R6)

WLCM qoidasi: karta ma'lumoti partner tomonida yig'ilmaydi (back-to-back emas), karta faqat WLCM web view'da kiritiladi. Paketda karta raqami, muddati yoki OTP qabul qiladigan metod yo'q. Web view oqimi WLCM hujjatlagach qo'shiladi.
