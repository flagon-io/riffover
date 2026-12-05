# Pay what you want (website)

The download page lets players pay what they want for Riffover: a slider that starts at the suggested price ($10) and goes down to $0, quick picks ($0, $5, $10, $20), and a number field for more. Riffover is open source, so the price changes nothing in the game: paying supports development and unlocks nothing. At $0 the button is the plain download.

Paying is optional for the site too. With no Stripe key, the page shows the free download only and never mentions a price, and anything that reaches the checkout route is sent back to the download page with a plain message.

## How it works

| Piece | Where |
| --- | --- |
| Amounts (suggested, picks, slider range, limits) | `web/lib/support.ts` |
| The price picker | `web/components/sections/PayWhatYouWant.tsx`, inside `DownloadPicker.tsx` |
| Checkout route: a plain form POST, so it works without JavaScript | `web/app/download/checkout/route.ts` |
| Stripe calls (create a Checkout Session, read one back) | `web/lib/server/payments.ts` |
| Thank-you page: the download, and the amount when the session reads back | `web/app/download/thanks/page.tsx` |
| Configuration | `web/lib/server/env.ts` (`env.payments`), documented in `web/.env.example` |
| Tests (Stripe stubbed) | `web/tests/payments.test.ts` |

1. The player picks an amount and presses **Pay $N and download**.
2. The route checks the request is from our own site, the amount (whole dollars, $1 to $250) and a rate limit (20 an hour per address). Then it creates a Stripe Checkout Session and redirects to Stripe's page. Card details only ever go to Stripe.
3. Stripe sends the player to `/download/thanks?session_id=…`, which reads the session back for the thank-you line and shows the downloads. If the session can't be read (an old link, Stripe down, no key), the page still says thanks and still has the downloads.
4. Stripe emails the receipt.

No webhook is needed: nothing is unlocked, so there's nothing to fulfil. A webhook comes in when payments link to something, such as a supporter badge on an account.

Every failure ends at the free download: no key, a malformed key, Stripe errors or timeouts, a bad amount, too many tries.

## Setting it up

In the Stripe dashboard (live mode once you're ready; test mode first):

1. **Account details:** finish activation, and set the public business name and the card statement descriptor (for example `RIFFOVER`), so charges are recognizable.
2. **Receipts:** turn on customer emails for successful payments (Settings → Customer emails).
3. **Product (recommended):** create a product named "Riffover" with the tax code for downloaded video games. Its id (`prod_…`) goes in `STRIPE_PRODUCT_ID`. Without one, each payment carries the name and description inline.
4. **Tax (recommended before taking payments abroad):** set up Stripe Tax (origin address and registrations), then set `STRIPE_AUTOMATIC_TAX=1`. Until then, checkout charges the amount as is.
5. **Key:** create a **restricted key** with **Checkout Sessions: Write** and nothing else (Developers → API keys → Create restricted key). It can't read customers, refund or move money, so a leak is contained.
6. **Vercel:** set `STRIPE_SECRET_KEY` (and the optional two) in the project's environment variables, then redeploy. The download page is prerendered, so it only shows the picker after a deploy with the key set.

To try it end to end, put a test-mode key (`rk_test_…`) in the Preview environment and pay with Stripe's test card `4242 4242 4242 4242`.

## What the page says, and doesn't

- It says the price is up to you, $0 included, because the game is open source, and that paying supports development.
- It never compares where to buy Riffover, never calls our download cheaper than anywhere else, and never mentions other stores. If Riffover is ever sold elsewhere, the suggested price here matches that price.
