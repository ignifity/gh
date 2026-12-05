# Stacks: a public library card as a verifiable credential

Working name Stacks (library stacks). Owner Qussai Khader, CloudAgile Inc. Started 17 October 2026. Revised 1 November 2026: .NET 10, GitHub for code, AI-500, and Stacks moved to version 2 of Gatehouse, which is named Forebay since 25 November 2026. Written from public standards and public Microsoft documentation only; every technical statement below has a public source in section 9.

## 1. What it is

A patron of a public library gets a library card into Microsoft Authenticator as a W3C verifiable credential. The card is issued by the library, held by the patron, and presented to anyone the library trusts: the self checkout, the website, a partner museum, the municipal recreation centre. The library can revoke it in one click. No central lookup at presentation time, no shared database between the library and its partners, and the patron shows the card only when they choose to.

One sentence for a client: "The same digital credential technology Microsoft ships for workplace and government identity, applied to a library card, running in your own tenant."

## 2. Why a library card

It is the simplest credential people already understand, it has every lifecycle event a serious credential has (issue, renew, expire, revoke, replace a lost phone), it is low risk, and it is bilingual by nature in Canada. A library card demo proves the whole pattern for any public sector credential without touching any client's data or domain. The fictional library is the Tamarack Public Library. Everything in the demo is invented.

## 3. The actors

| Actor | Role | What they use |
|---|---|---|
| Tamarack Public Library | Issuer and primary verifier | Entra Verified ID in its own tenant, the Stacks portal |
| Patron | Holder | Microsoft Authenticator on their phone |
| Partner (museum, recreation centre) | Verifier | Its own verifier page that trusts the library's DID |
| Library staff | Administrator | Revoke, reissue, search by card number |

## 4. The credential

Type LibraryCard, issued by the library's DID (did:web on the library's domain).

| Claim | Example | Notes |
|---|---|---|
| cardNumber | 2026 0004 1177 | The indexed claim: salted and hashed by the service, the only way to find a card for revocation, so it must be unique per card |
| displayName | A. Patron | Shown on the card |
| branch | Tamarack Main | |
| membershipTier | Adult, Youth, Senior | A partner can grant a discount on this |
| expiresOn | 2027 10 17 | Also enforced by validityInterval |
| photo | optional | 1 MB limit in the service |

Validity one year through validityInterval. Display definition in two locales, en CA and fr CA, so the card renders bilingual in Authenticator. Revocation through the W3C status list the service maintains: each credential carries a credentialStatus pointing at a bit in the issuer's list; a revoked card fails verification as REVOKED unless the verifier chose to allow revoked credentials.

## 5. The three flows

Issuance. The patron signs in to the Stacks portal with their patron account (Entra External ID). The portal calls the Request Service API to create an issuance request with the idTokenHint attestation and the claims above, and shows a QR code or deep link. Authenticator fetches the card. The service calls the portal's callback with issuance_successful and the portal records the card number and the date.

Presentation. The self checkout page calls the Request Service API to create a presentation request for type LibraryCard from the library's issuer DID, and shows a QR code. The patron scans it with Authenticator and approves. The service verifies the signature, the issuer, the expiry and the status list, then calls the verifier's callback with presentation_verified and the claims. The page then checks out the book. A partner's page does the same with its own tenant and simply names the library's DID as a trusted issuer.

Revocation and reissue. Staff open the Verified ID pane in the Azure portal, select LibraryCard, search by the exact card number, and revoke. The next presentation anywhere returns REVOKED. Renewal and a lost phone are both reissue: revoke the old card, issue a new one from the portal.

## 6. Architecture on Azure

| Component | Service | Notes |
|---|---|---|
| Credential service | Microsoft Entra Verified ID | Tenant setup with Key Vault for the signing keys, did:web on the library domain, the LibraryCard custom credential with rules and display JSON kept in the repo |
| Trust anchor | Static files on the library domain: .well-known/did.json and .well-known/did-configuration.json | Hosted on Azure Static Web Apps or the portal itself |
| Patron identity | Entra External ID | Sign in to the portal; the ID token claims feed the idTokenHint issuance |
| Stacks portal | ASP.NET Core and Blazor, .NET 10, on Container Apps from ACR | Issue a card, renew, see my cards; the self checkout page; the staff page |
| Callbacks | Azure Functions, isolated worker | The Request Service calls back over the public internet with an API key header; the Function validates it and writes the result |
| Records | Cosmos DB, containers cards and events | Card number, patron id, issue and expiry dates, issuance and presentation events for the audit view |
| Secrets | Key Vault | Callback API key, the client secret of the app registration that calls the Request Service API until a managed identity is possible |
| Settings | App Configuration | Credential type, authority DID, manifest URL, feature flags |
| Observability | Application Insights with OpenTelemetry | One trace per issuance and per presentation |
| Code and infrastructure | GitHub repository cloudagile-inc/stacks; Bicep; Azure Pipelines building from GitHub | One command up, one script down |

Everything above overlaps the Gatehouse foundation (Container Apps and ACR, Cosmos, Functions, Key Vault, App Configuration, OpenTelemetry and KQL), which is how Stacks earns its place as a lab for the same identity and release patterns.

## 7. Scope for version 1 and what stays out

In: issuance with idTokenHint, presentation at one library page and one partner page, bilingual display, revocation and reissue, the audit view, the ten minute demo.

Out, on purpose: Face Check (a paid add on, for high assurance later), ISO 18013 part 5 mobile documents and any ICAO related format (not offered by Entra Verified ID as of the documentation read on 17 October 2026, and not needed for a library card), other wallets, account recovery, selective disclosure beyond choosing a minimal claim set (the credential is presented whole).

## 8. Plan and how it fits Gatehouse

Stacks is the sample application of Forebay, called version 2 of Gatehouse before (decision of 1 November 2026): nothing is built on it before the SSC challenge closes on 22 December 2026. When it starts, three lab weekends, in this order: tenant setup, domain linking and the custom credential with the Microsoft sample app; the portal with issuance and the self checkout with presentation, callbacks into Cosmos; the partner page, bilingual display, revocation, the audit view and the demo recording.

Then Stacks becomes the sample application that Gatehouse's requirement object drives. The first Gatehouse requirement about Stacks: "Patrons receive a reminder in the portal thirty days before the card expires, with a one click renewal." One demo, two stories: a real public sector credential, built and evolved through a gated AI delivery pipeline. The coding agent in slice 3 opens its pull requests on this repository.

## 9. Public sources (read 17 October 2026)

Entra Verified ID overview and standards implemented (W3C DID, W3C VC Data Model, DIF Sidetree, Well Known DID Configuration, DID SIOP, Presentation Exchange; did:web is the supported trust system; Authenticator is the wallet): https://learn.microsoft.com/en-us/entra/verified-id/decentralized-identifier-overview

Verified ID FAQ (no special licensing to issue; did:ion preview ended December 2023; size limits; linked domains; callbacks come from Azure in the tenant region; openid-vc scheme and Authenticator): https://learn.microsoft.com/en-us/entra/verified-id/verifiable-credentials-faq

Custom credential types, rules and display definitions, idTokenHint attestation, validityInterval, indexed claims, locales: https://learn.microsoft.com/en-us/entra/verified-id/how-to-use-quickstart and https://learn.microsoft.com/en-us/entra/verified-id/rules-and-display-definitions-model

Revocation, indexed claim, StatusList2021, REVOKED in the presentation callback: https://learn.microsoft.com/en-us/entra/verified-id/how-to-issuer-revoke

Request Service REST API, issuance and presentation requests, callbacks: https://learn.microsoft.com/en-us/entra/verified-id/get-started-request-api

Verified ID network (verifying another organization's credentials): https://learn.microsoft.com/en-us/entra/verified-id/how-use-vcnetwork

What's new (FIPS signing keys, Face Check as a premium add on, GCC support): https://learn.microsoft.com/en-us/entra/verified-id/whats-new

W3C Verifiable Credentials Data Model: https://www.w3.org/TR/vc-data-model/ and W3C Decentralized Identifiers: https://www.w3.org/TR/did-core/

OpenID for Verifiable Credential Issuance, for the wider landscape: https://openid.net/specs/openid-4-verifiable-credential-issuance-1_0.html

## 10. Rules

1. Clean room. Nothing from any client project enters Stacks: no documents, code, configuration, data models, security material, decisions or names. The only thing that crosses from past work is a pattern catalogue written from public sources, reviewed before it crosses.
2. Tamarack Public Library and every patron are invented. The domain is a CloudAgile subdomain.
3. No secrets outside Key Vault and pipeline secure variables.
4. Every change by pull request.
5. Teardown after every lab weekend; budget alert at 50 dollars.
6. Plain writing, no dashes in prose.
