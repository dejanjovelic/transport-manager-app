# ADR-0005: Host the LAN Edition as a Windows Service with Kestrel and Without IIS

- Status: Accepted
- Date: 2026-09-28

## Context

The first version is a central LAN web application that initially runs on an existing Windows computer and is later intended to move to a dedicated computer. The hosting alternatives considered were direct ASP.NET Core hosting as a Windows Service, IIS hosting, and an additional container layer.

The hosting model affects startup, process monitoring, HTTPS, publishing, updates, and operational maintenance. Changing it after installation and update procedures have been created would be costly, the choice is not evident from the code alone, and it represents a trade-off between a simpler process and the administrative capabilities of IIS.

## Decision

- The ASP.NET Core application for the first LAN version runs as a Windows Service.
- Kestrel directly serves the React production files and the API.
- IIS and container hosting are not part of the first LAN version.
- The service starts automatically with Windows.
- The same application is first installed on the existing computer and is later moved to a dedicated computer without changing the business logic.

## Consequences

- Deployment must register, start, stop, and monitor the Windows Service.
- The project must provide a production Kestrel endpoint, network/firewall configuration, and a reliable HTTPS certificate.
- Application publish files must be separate from persistent data so that an upgrade does not overwrite the SQLite database, keys, logs, or backups.
- IIS-specific configuration and administration are not introduced.
- A future change to the hosting model requires a new material decision.

