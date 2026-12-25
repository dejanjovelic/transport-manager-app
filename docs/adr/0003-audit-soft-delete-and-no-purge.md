# ADR-0003: Audit Trail, Soft Delete, and No Physical Deletion

- Status: Accepted
- Date: 2026-09-27

## Context

Multiple users modify shared transport and financial data. Permanent deletion would make it more difficult to determine who changed data, restore a record deleted by mistake, and reproduce historical reports. The alternative is hard delete with technical logs or a time-limited audit trail.

The decision changes the schema and all queries, is difficult to introduce later without losing earlier history, is not evident from the prototype that physically deletes records, and represents a trade-off between traceability and database growth.

## Decision

- All changes to business data have a separate audit trail.
- Trips and expenses use soft delete and administrator restoration.
- Vehicles, drivers, used reference data, and user accounts are deactivated instead of being physically deleted.
- An operator can soft-delete trips and expenses with confirmation and a mandatory reason. Only an administrator can deactivate vehicles and drivers, also with confirmation and a mandatory reason, and only an administrator can restore or reactivate a record. (Corrected on 2026-12-25; the rule for vehicles and drivers changed on 2026-11-18.)
- The first version has no function for physically deleting business or audit data.
- Audit and soft-deleted data are retained without a time limit.

## Consequences

- Regular queries and calculations must consistently exclude soft-deleted records and prevent inactive entities from being selected for new business records. Exception (2026-12-25): an inactive driver or vehicle can be selected for a trip completed on or before the date of its deactivation; see "Trips" in `docs/DESIGN.md`.
- Restoring a record must reestablish its derived effects, including estimated mileage.
- The audit store grows over time, but the expected volume is small.
- A future archiving or purge policy requires a new explicit material decision and verification of mandatory retention periods.

