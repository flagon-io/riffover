---
title: Go-live checklist
description: "The dashboard steps (Stripe, Vercel, email, Sentry) still to do before the website's features work in production, and the switches to flip when pre-alpha ends."
section: Developers
order: 4
---

# Go-live checklist

Things to finish in outside dashboards (Stripe, Vercel, email) before the website's features work in production, plus the switches to flip when pre-alpha ends. Tick each box as it's done. Code changes that need one of these steps add it here.

The details live in the linked docs; this page is the list.

## Support payments and the SUPPORTER badge

The support section is live on the download page and opens Stripe's checkout. Everything is set up and has taken a real payment. The full setup is in [Supporting Riffover](payments.md#setting-it-up).

- [x] **Stripe account:** Flagon, Inc.'s, shared with Flagon's other products. Receipt emails are on.
- [x] **Card statements:** they say `FLAGON, INC.`, the account's own name, and stay that way. The page says so wherever a tip can be started: Riffover is a product of Flagon, Inc.
- [x] **Restricted key:** "Riffover website", with **Checkout Sessions: Write** only. The live site has used it since 2026-12-31.
- [x] **Webhook:** added 2026-12-31, as "Riffover website". It also hears about Flagon's other checkouts, which the site ignores: it records only its own (`metadata.game = "riffover"` and `metadata.kind = "support"`).
  - Endpoint URL: `https://www.riffover.com/download/webhook`
  - Events: `checkout.session.completed` and `checkout.session.async_payment_succeeded`
- [x] **Vercel env, the key:** `STRIPE_SECRET_KEY` (Production).
- [x] **Vercel env, the webhook:** `STRIPE_WEBHOOK_SECRET` (Production). The webhook refuses unsigned and forged events with a 400; before the secret was set it answered 503.
- [x] **Pay one for real:** $1 on 2026-12-31, signed in. Stripe's event was answered with a 200, and the SUPPORTER badge and the tip appeared in Settings → Support and badges.
- [x] **Product for reports:** "Support Riffover", set as `STRIPE_PRODUCT_ID` on Vercel (Production), so tips are booked apart from Flagon's other products.
- [ ] **Before taking payments abroad:** set up Stripe Tax, then `STRIPE_AUTOMATIC_TAX=1`.

Stripe's checkout button stays **Pay** (`submit_type: "pay"` in `web/app/download/checkout/route.ts`), not "Donate": that can read as a tax-deductible gift, and Flagon isn't a charity.

The database tables for donations and badges (migration `0009_badges_donations`) need nothing by hand: `npm run db:migrate` runs before every build.

## Email

Email is on, so sign-up asks for a verified address and passwords can be reset by email. Without a provider, both are off, and a tip paid while signed out can't link to an account. See [`web/.env.example`](../web/.env.example).

- [x] **Email provider:** Resend, on Flagon's account.
  - [x] `riffover.com` added there, with its DNS records on Cloudflare.
  - [x] `EMAIL_FROM` on Vercel (Production): `Riffover <no-reply@riffover.com>`.
  - [x] `RESEND_API_KEY` on Vercel (Production). Accounts without a verified address are now sent a link the next time they sign in.
- [x] **Verification email:** arrives (checked 2026-12-31).
- [ ] **Password reset email:** ask for one at `/forgot-password` and check that it arrives and the link works.
- [ ] **Mail to riffover.com:** the domain only sends. Takedown requests go to `hey@flagon.io` until riffover.com can receive mail; then `contentEmail` in [`web/lib/site.ts`](../web/lib/site.ts) can have an address of its own.

## Crash reports (Sentry)

The game reports to `flagon-io/riffover-game` and the website to `flagon-io/riffover-web`, both under the organization's **Riffover** team (see [Architecture](architecture.md#crash-reports-gamesrcplatformcrashreportscs-crashscrubcs)). Both work today; what's left are follow-ups.

- [x] **Source maps:** `SENTRY_AUTH_TOKEN` is set on Vercel (Production), and each production build uploads them, so website stack traces read as the source.
- [ ] **GitHub Issues:** connect Sentry's GitHub integration to `flagon-io/riffover`, so a vetted crash or "Report a bug" report becomes an issue with one click and issues link back to Sentry. Adding the `flagon-io` GitHub organization needs Sentry's Business plan, so this waits. Until then, copy a vetted report into a new issue by hand (the bug report template), leaving out anything personal: the repository is public. Never file reports to GitHub automatically.
- [ ] **Readable engine crashes:** C# frames already read as source. Frames inside the Godot engine need export templates built with debug symbols and those symbols uploaded to Sentry from the dev build (Sentry's [Readable Stack Traces](https://docs.sentry.io/platforms/godot/configuration/stack-traces/) guide). A CI job of its own; worth it once engine crashes show up.

## Usage counts

- [x] **Deploy the counter:** live at `counts.riffover.com` since 2026-12-31. A push to `main` that changes `services/usage` deploys it, once its tests pass ([Deploy usage counts](../.github/workflows/deploy-usage.yml)).
- [x] **A token to read them:** a Cloudflare API token with Account Analytics: Read, for `npm run counts` ([how](../services/usage/README.md#read-the-counts)).

## Before early access

- [ ] **Database plan:** Neon's free plan gives 100 CU-hours a month, about 13 hours awake a day at the smallest size, and December 2026 used it all (idle games kept the database awake until build #46). Players in several time zones would use it up again, so move to the paid plan first (Vercel → Neon → Change Plan). When it runs out, sign-in, scores, friends and new online rooms stop until midnight UTC on the 1st, and deploys fail.
- [x] **Privacy and Terms:** Flagon's [Privacy Policy](https://www.flagon.io/privacy) and [Terms](https://www.flagon.io/terms) cover all its products, with a section for Riffover in each. When Riffover starts keeping something new, or stops, update that section (`content/legal` in `flagon-io/flagon`). `/privacy` and `/terms` here redirect to them.

## When pre-alpha ends

- [ ] **PRE-ALPHA PLAYER badge:** set `PRE_ALPHA_UNTIL` in [`web/lib/badges.ts`](../web/lib/badges.ts) to the end date. Accounts made before it keep the badge.
- [ ] **Install window:** set `showInstallGuide` in [`web/lib/install-guide.ts`](../web/lib/install-guide.ts) to `false` once the installer no longer needs SmartScreen's "More info → Run anyway" steps (a signed installer).
