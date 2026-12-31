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

Until these are done, the download page offers the free download only (no `STRIPE_SECRET_KEY`), or tips work but are recorded only when the payer reaches the thank-you page (no `STRIPE_WEBHOOK_SECRET`). The full setup is in [Supporting Riffover](payments.md#setting-it-up).

- [ ] **Stripe account:** finish activation, set the public business name and the statement descriptor (`RIFFOVER`), and turn on receipt emails.
- [ ] **Restricted key:** Developers → API keys → Create restricted key, with **Checkout Sessions: Write** only.
- [ ] **Webhook:** Developers → Webhooks → Add endpoint.
  - Endpoint URL: `https://www.riffover.com/download/webhook`
  - Events: `checkout.session.completed` and `checkout.session.async_payment_succeeded`
  - Reveal the endpoint's signing secret (`whsec_…`).
- [ ] **Vercel env:** set `STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET` (Production), then **redeploy**. The download page is prerendered, so the support section only appears after a deploy with the key set.
- [ ] **Try it in test mode first:** a test-mode key (`rk_test_…`) and a test-mode endpoint's secret in the Preview environment, then pay with Stripe's test card `4242 4242 4242 4242` and check that the SUPPORTER badge appears in Settings → Support and badges.
- [ ] **Optional:** a Stripe product for reports (`STRIPE_PRODUCT_ID`).
- [ ] **Before taking payments abroad:** set up Stripe Tax, then `STRIPE_AUTOMATIC_TAX=1`.

Stripe's checkout button stays **Pay** (`submit_type: "pay"` in `web/app/download/checkout/route.ts`), not "Donate": that can read as a tax-deductible gift, and Flagon isn't a charity.

The database tables for donations and badges (migration `0009_badges_donations`) need nothing by hand: `npm run db:migrate` runs before every build.

## Email

Without an email provider, sign-up skips verification and password reset by email shows "not available yet". It also means a tip paid while signed out links to an account only once that account has verified the same email, so until email is on, only tips paid while signed in earn the badge. See [`web/.env.example`](../web/.env.example).

- [ ] **Email provider:** set `RESEND_API_KEY` and `EMAIL_FROM` (e.g. `Riffover <no-reply@riffover.com>`) on Vercel, with the sending domain verified at the provider, then redeploy.
- [ ] **Check it:** sign up with a fresh address, confirm the verification email arrives, and that password reset sends.

## Crash reports (Sentry)

The game reports to `flagon-io/riffover-game` and the website to `flagon-io/riffover-web`, both under the organization's **Riffover** team (see [Architecture](architecture.md#crash-reports-gamesrcplatformcrashreportscs-crashscrubcs)). Both work today; these are follow-ups.

- [ ] **Source maps:** a `flagon-io` organization auth token as `SENTRY_AUTH_TOKEN` on Vercel (Production and Preview), so website stack traces read as the source. The first deploy after it should show "Uploaded … source maps" in the build log.
- [ ] **GitHub Issues:** connect Sentry's GitHub integration to `flagon-io/riffover`, so a vetted crash or "Report a bug" report becomes an issue with one click and issues link back to Sentry. Adding the `flagon-io` GitHub organization needs Sentry's Business plan, so this waits. Until then, copy a vetted report into a new issue by hand (the bug report template), leaving out anything personal: the repository is public. Never file reports to GitHub automatically.
- [ ] **Readable engine crashes:** C# frames already read as source. Frames inside the Godot engine need export templates built with debug symbols and those symbols uploaded to Sentry from the dev build (Sentry's [Readable Stack Traces](https://docs.sentry.io/platforms/godot/configuration/stack-traces/) guide). A CI job of its own; worth it once engine crashes show up.

## Usage counts

- [x] **Deploy the counter:** live at `counts.riffover.com` since 2026-12-31. A push to `main` that changes `services/usage` deploys it, once its tests pass ([Deploy usage counts](../.github/workflows/deploy-usage.yml)).
- [x] **A token to read them:** a Cloudflare API token with Account Analytics: Read, for `npm run counts` ([how](../services/usage/README.md#read-the-counts)).

## When pre-alpha ends

- [ ] **PRE-ALPHA PLAYER badge:** set `PRE_ALPHA_UNTIL` in [`web/lib/badges.ts`](../web/lib/badges.ts) to the end date. Accounts made before it keep the badge.
- [ ] **Install window:** set `showInstallGuide` in [`web/lib/install-guide.ts`](../web/lib/install-guide.ts) to `false` once the installer no longer needs SmartScreen's "More info → Run anyway" steps (a signed installer).
