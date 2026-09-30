# TransportManager Context

This document contains the project's stable terminology. Material decisions and behavioral rules are defined in `docs/DESIGN.md`.

## System and Environment

- **TransportManager** — an internal web application for tracking transport operations, vehicles, completed trips, and expenses.
- **SQLite database** — the confirmed production database for the first LAN edition; the database is local to the backend process, and clients do not access it directly.
- **HTML prototype** — the existing standalone HTML file under `docs/prototype/`; it serves only as a functional and visual reference and is neither a source of production data nor the target architecture.
- **LAN edition** — the first version of the application, available to known computers within the same company's local network, with no more than six active user accounts.
- **`https://transport-manager`** — the stable LAN address of the first version; local DNS resolves it to the active server computer.
- **Windows Service host** — the production process for the first LAN edition that automatically starts the ASP.NET Core application on the central Windows computer.
- **Kestrel** — the ASP.NET Core web server that directly serves the React files and API in production, without IIS.
- **Internal certificate authority (CA)** — the company's private authority that signs the LAN server certificate; its root certificate is installed only on approved user computers.
- **Standalone edition** — a future edition of the same web application installed for use on a single computer; it is not a native desktop application.
- **VPN access** — a future network capability for accessing the LAN edition from a remote computer; it is not part of the first version.
- **Secondary backup** — an additional daily copy on a different physical device, primarily in a network directory on another computer or on a NAS.
- **Test restore** — an automated check that opens a copy of the database in an isolated directory and verifies that the expected schema and key tables can be read, without modifying the production database.
- **Admin bootstrap** — a one-time local interactive command on the server that creates the first administrator without a hard-coded password or a password stored in a file.
- **Admin recovery** — a local elevated server command that resets access for an existing administrator, revokes the administrator's sessions, and requires the temporary password to be changed at the next login.
- **Service identity** — the Windows account under which the background process runs; it is not a TransportManager user and does not log in through the application UI.

## Users and Access

- **Restricted session** — the state after a successful login with a temporary password in which the user's identity is confirmed, but the user can only change the password or log out and has no access to business data.
- **Session inactivity period** — a sliding period of 30 minutes that is renewed by actual authenticated user activity, but not merely by an open tab or passive background refresh.
- **Absolute session lifetime** — a non-renewable period of no more than 8 hours from login, after which a new login is required regardless of activity.
- **Administrator** — a user who manages accounts, roles, system settings, and all business data.
- **Operator** — a user who enters and modifies business data but does not manage user accounts.
- **Viewer** — a user who views, filters, prints, and exports data without modification rights.

## Business Terms

- **Vehicle** — a truck or other transport vehicle whose operational and financial data is tracked.
- **Vehicle operational status** — the manually selected current state of the vehicle, represented internally by the stable codes `AVAILABLE`, `IN_SERVICE`, or `ON_TRIP` and displayed in the Serbian UI as `Slobodno`, `Na servisu`, or `Na turi`; it is separate from the `Active`/`Inactive` lifecycle, displayed in the Serbian UI as `Aktivan`/`Neaktivan`.
- **Driver** — a separate business entity; a driver may currently be assigned to a vehicle, while each trip retains the driver who completed it.
- **Trip** — exclusively a completed transport trip; it has no active/inactive operational status, and planning and cancellation are not part of the first version.
- **Trip Expense** — an expense directly associated with one completed trip.
- **Vehicle Expense** — an expense associated with a vehicle, but not with one specific trip.
- **General Expense** — a company expense that is not associated with a specific vehicle or trip; the model supports it even though regular use is not initially expected.
- **Estimated Mileage** — the vehicle's initial mileage plus the sum of the mileage of its trips that have not been soft-deleted; it is not guaranteed to represent the actual odometer reading.
- **Average Consumption** — informational data expressed in liters per 100 km; in the first version, it does not determine fuel expense or the operating result.
- **Vehicle Operating Result** — the revenue from the vehicle's completed trips excluding VAT, less its trip expenses, vehicle expenses, per diems, and overnight stays in the selected period; it is not accounting profit.
- **Company Operating Result** — the sum of vehicle operating results less general expenses in the selected period; it is not accounting profit.
- **Reporting Period** — an inclusive calendar range from `DateFrom` to `DateTo`, displayed in the Serbian UI as `Datum od` and `Datum do`; trips use the completion date, while expenses use the business date of the expense or invoice.
- **VAT Rate** — a reference entity representing the tax treatment `Bez PDV-a`, `10%`, or `20%`.
- **Expense Category** — an administrator-managed reference entity that classifies an expense and remains associated with historical records even when deactivated.
- **City** — a reference entity with a country, name, postal code, and abbreviation.
- **Country** — a reference entity with a name and ISO code.

## Data Integrity

- **Soft Delete** — a business record is marked as deleted and removed from regular views and calculations, but physically remains in the database and can be restored by an administrator.
- **Deactivation** — a vehicle, driver, or reference datum remains visible in history but can no longer be used for new business records until an administrator reactivates it.
- **Audit Trail** — an immutable business record of who created, modified, deleted, or restored a business record, when, and how; it is separate from technical Serilog logs.
- **Optimistic Concurrency** — protection against silently overwriting another user's changes by checking the record version and returning a conflict when the record is stale.

