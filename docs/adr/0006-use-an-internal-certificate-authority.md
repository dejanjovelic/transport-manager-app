# ADR-0006: Use an Internal Certificate Authority for LAN HTTPS

- Status: Accepted
- Date: 2026-09-28

## Context

The first version is available only to a small number of known computers within the same company's network. Cookie authentication requires production HTTPS, while the ASP.NET Core development certificate is not a production solution. An internal CA and a publicly trusted certificate tied to a public domain were considered.

The trust model affects the server certificate, every client computer, certificate renewal, and the installation procedure. A later change requires a coordinated trust change on all clients, the decision is not evident from the application code, and it represents a trade-off between internal control and the convenience of a public CA.

## Decision

- The company uses an internal certificate authority for the LAN edition.
- The internal CA signs the TransportManager host's server certificate.
- The server certificate contains `transport-manager` as a DNS name in the Subject Alternative Name field, and the user-facing address is `https://transport-manager`.
- The internal CA's root certificate is installed as trusted only on approved user computers.
- The first version does not require purchasing a domain or a publicly trusted certificate.
- The ASP.NET Core development certificate is not used in production.
- The internal root CA certificate is valid for 10 years, and its private key is stored outside the application server.
- The server certificate is valid for one year; the system warns the administrator at least 30 days before expiration.
- Server certificate renewal is a controlled administrator operation and does not change the distributed root certificate while the same CA remains valid.

## Consequences

- Deployment must securely store the CA private key separately from the server and make the server private key available only to the service identity.
- Adding a new client computer requires controlled installation of the root certificate.
- Local DNS must reliably direct `transport-manager` to the active server computer.
- Deployment and operational documentation must include the procedure for renewal and for restarting the Windows Service after replacing the server certificate.
- Future public internet access requires a new decision on public DNS and the certificate.

