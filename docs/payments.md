# Supporting Riffover (website)

Riffover is free to download, and the download is the whole game. The download page's card asks **$10** as optional support, right at the button: **Support & download · $10** goes through Stripe Checkout and lands on the thank-you page with the download, and **Download free** beside it is the file itself, straight away. Lower down, the **Support Riffover** section (the card's "Another amount" link) takes any amount: quick picks ($5, $10, $20), a slider and a number field for more. Signed in, **Settings → Support and badges** has the same form. A tip unlocks nothing in the game: it keeps development going and earns the **SUPPORTER** badge on the player's profile.

Support is optional for the site too. With no Stripe key, the card is the free download alone (FREE, one button), the page never mentions support, and anything that reaches the checkout route is sent back to the download page with a plain message.

## How it works

| Piece | Where |
| --- | --- |
| Amounts (suggested, picks, slider range, limits) | `web/lib/support.ts` |
| The download card: $10 at the button, Download free beside it, the visitor's system picked | `web/components/sections/DownloadCard.tsx`, `web/lib/downloads.ts` |
| The amount picker and form | `web/components/sections/SupportAmount.tsx`, `SupportForm.tsx` |
| Checkout route: a plain form POST, so it works without JavaScript | `web/app/download/checkout/route.ts` |
| Stripe calls (create a Checkout Session, read one back) | `web/lib/server/payments.ts` |
| The webhook, recording donations and linking them to accounts | `web/app/download/webhook/route.ts`, `web/lib/server/donations.ts` |
| Badges (catalogue, awarding) | `web/lib/badges.ts`, `web/lib/server/badges.ts` |
| Thank-you page: thanks, the badge line and the download again | `web/app/download/thanks/page.tsx` |
| The player's own history and badges | `web/app/settings/support/page.tsx` |
| Configuration | `web/lib/server/env.ts` (`env.payments`), documented in `web/.env.example` |
| Tests (Stripe stubbed, or test-signed webhook events) | `web/tests/payments.test.ts`, `web/tests/donations.test.ts` |

1. The player presses **Support & download · $10** on the card, or picks an amount in the Support Riffover section and presses **Chip in $N**. Both are the same form POST.
2. The route checks the request is from our own site, the amount (whole dollars, $1 to $5,000) and a rate limit (20 an hour per address). Signed in, it fills in the account's email (`customer_email`) and attaches the account's id (`client_reference_id`, and `metadata.user_id`). Then it creates a Stripe Checkout Session (`metadata.game = "riffover"`, `metadata.kind = "support"`) and redirects to Stripe's page. Card details only ever go to Stripe.
3. Stripe sends the player to `/download/thanks?session_id=…`, which reads the session back for the thank-you line, records the donation if the webhook hasn't yet, and shows the download again. If the session can't be read (an old link, Stripe down, no key), the page still says thanks and still has the download. Cancelling on Stripe's page returns to `/download#get`, the download card, where Download free still is.
4. Stripe sends `checkout.session.completed` to the webhook, which records the donation. Stripe emails the receipt.

Every failure ends at the free download: no key, a malformed key, Stripe errors or timeouts, a bad amount, too many tries.

## Donations and the SUPPORTER badge

Every paid support checkout becomes one row in `donation`: the Checkout Session id (unique), the amount in cents before tax, the currency, the email Stripe collected (lowercased), when, and the account it's linked to, if any. The Stripe account is all of Flagon's, and the webhook hears about every checkout on it, so only sessions tagged `game = "riffover"` and `kind = "support"` count: another game's donation is answered and ignored. The payment carries the same tags, for filtering in Stripe. The webhook is the source of truth; the thank-you page records the same session when it gets there first, and the unique session id means it's recorded once whichever arrives first or however often Stripe retries.

A donation links to an account, and the account gets SUPPORTER, in exactly two ways:

- **Signed in at checkout:** the account's id comes back on the session (`client_reference_id`), so it links on completion, whatever email was typed.
- **A verified email match:** the email Stripe collected equals an account's email, and that account has **verified** it (followed the link we emailed). This is checked when the donation is recorded, and again whenever an account is made with, verifies, or changes to a verified address (`databaseHooks` in `web/lib/server/auth.ts`), so support given signed out, before an account existed, links later.

An unverified address never links: anyone can type any email at sign-up. Without an email provider (`EMAIL_DRIVER=none`), addresses stay unverified, so only the signed-in path links.

Emails and amounts are never public. The profile and the API show the badge (with the month it was earned); only the player sees their own history, in Settings → Support and badges. Deleting an account removes its badges; its donations stay as payment records with the account link cleared.

## Setting it up

In the Stripe dashboard (live mode once you're ready; test mode first):

1. **Account details:** finish activation, and set the public business name and the card statement descriptor. Ours are Flagon, Inc.'s, so `web/components/sections/PaidTo.tsx` tells players that name wherever a tip can be started. Change it if yours differ.
2. **Receipts:** turn on customer emails for successful payments (Settings → Customer emails).
3. **Product (optional, but wanted on an account other products share):** a product whose id (`prod_…`) goes in `STRIPE_PRODUCT_ID`, so payments group in reports. Without one, each payment carries the name "Support Riffover" and a description inline.
4. **Tax (before taking payments abroad):** set up Stripe Tax (origin address and registrations), then set `STRIPE_AUTOMATIC_TAX=1`. Until then, checkout charges the amount as is.
5. **Key:** create a **restricted key** with **Checkout Sessions: Write** and nothing else (Developers → API keys → Create restricted key). It can't read customers, refund or move money, so a leak is contained. The thank-you page also reads sessions back with it, which that permission covers.
6. **Webhook:** Developers → Webhooks → **Add endpoint**:
   - Endpoint URL: `https://www.riffover.com/download/webhook`
   - Events: `checkout.session.completed` and `checkout.session.async_payment_succeeded`
   - After saving, reveal the endpoint's **Signing secret** (`whsec_…`).
7. **Vercel:** set `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET` (and the optional two) in the project's environment variables, then redeploy. The download page is prerendered, so it only shows the support section after a deploy with the key set. Without `STRIPE_WEBHOOK_SECRET` the webhook answers 503 to everything and records nothing; donations are then only recorded when the payer reaches the thank-you page.

To try it end to end, put a test-mode key (`rk_test_…`) and a test-mode endpoint's secret in the Preview environment and pay with Stripe's test card `4242 4242 4242 4242`. Locally, `stripe listen --forward-to localhost:3000/download/webhook` prints a signing secret to use.

## What the site says, and doesn't

- The download is free and it's the whole game. Support is a tip that keeps development going; it unlocks nothing in the game. $10 is what we ask, shown big at the download button as **suggested support**, never as a price.
- The free download is always one obvious click: **Download free** sits right beside the $10 button and is the file itself. It never goes through checkout, a form, an email or the install window (which opens only after a download has started). Tests check this (`web/tests/download-card.test.ts`).
- Without Stripe the card is the free download alone, with no $10 and no dead button.
- Never "pay what you want", a price, a cost, a sale, a discount or a coupon. Support, tip, chip in.
- Never names other stores, release dates or future prices.
