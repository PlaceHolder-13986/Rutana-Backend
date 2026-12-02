# Rutana API configuration

## Email verification

Public sign-up returns `202 Accepted` and does not permit sign-in until the account
email is verified. Configure an SMTP relay and the externally reachable API base
URL before enabling public registration:

| Setting | Purpose |
|---|---|
| `Email:PublicBaseUrl` | Public API origin, for example `https://api.example.com` |
| `Email:Smtp:Host` | SMTP relay hostname |
| `Email:Smtp:Port` | SMTP port (defaults to `587`) |
| `Email:Smtp:Username` | Optional SMTP username |
| `Email:Smtp:Password` | Optional SMTP password |
| `Email:Smtp:FromAddress` | Verified sender address |
| `Email:Smtp:EnableSsl` | Whether SMTP TLS is enabled (defaults to `true`) |

Supply credentials through the deployment secret store or environment variables,
such as `Email__Smtp__Password`; do not commit real credentials. Verification
links expire after 24 hours. `POST /api/v1/authentication/resend-verification`
can issue another link without revealing whether an email is registered.

Invitations may target an email without an account. When that address signs up
with the invited organization's RUC, the invited non-administrator role is
assigned and the invitation is accepted. Email verification is required before
the new account can authenticate.

## Planning lifecycle

Published routes support load confirmation, dispatch, start, recording a
delivery result, and completion through the `Routes` endpoints. Only organization
planners can confirm loading or dispatch; route drivers can execute only routes
assigned to them. Partial or failed deliveries require a reason, and route
completion requires a resolution when any planned quantity remains undelivered.

The API currently initializes schemas with `EnsureCreated`; it does not migrate
an existing database. No migration script is included yet. Before deployment,
generate and apply a migration for the new IAM, CRM, Fleet, and Planning fields
and tables, including backfilling invitation email addresses from existing user
records.
