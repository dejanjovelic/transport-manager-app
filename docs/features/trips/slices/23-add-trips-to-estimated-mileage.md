# Slice 23 — Add trips to a vehicle's estimated mileage

## Goal

The vehicle list shows the starting mileage increased by the kilometers of the vehicle's trips.

## What to build

The estimated mileage is calculated, not stored: the starting mileage plus the exact distances of all trips of the vehicle that are not deleted. Only the result is rounded to whole kilometers, away from zero. It applies wherever the API returns a vehicle and to the mileage sort.

Every existing trip change marks the vehicle list as out of date. Changes added by later slices do the same.

Because the number of trips keeps growing, the implementation preview says how the sums are read without loading all trip data.

## Acceptance criteria

- A vehicle with a starting mileage of 125.000 and trips of 200,3 and 270,2 km shows `125.471 km`.
- A vehicle without trips shows its starting mileage.
- Deleted trips do not count.
- Moving a trip to another vehicle, or changing its distance, changes the mileage of each affected vehicle.
- Changing the starting mileage still changes the result at once.
- Sorting by mileage uses the new values.
- The replies of vehicle create, edit, status change, driver assignment, deactivation, and reactivation carry the same mileage as the list.
- The value is still labelled as an estimate.
- A trip change does not change the vehicle's version and writes no vehicle audit entry.

## Affected boundaries

- Persistence (sums of distances)
- Application services and API (vehicle shape)
- Frontend (refresh of the vehicle list)

This is not an implementation checklist.

## Blocked by

- Slice 11 — Add a trip with one loading and one unloading

## Out of scope

- Service reminders (deferred)
- Kilometers from other sources

## Verification

- Integration tests for the sum, rounding at the half, deleted and moved trips, the sort, and every vehicle reply.
- Frontend test that a trip change makes the vehicle list read again.
- Run `npm run generate:api`, the backend and frontend builds, the backend and frontend tests, `dotnet format --verify-no-changes`, and `npm run lint`.

## Source decisions

- `docs/DESIGN.md` — "Vehicles, drivers, and mileage" (estimated mileage and rounding)
- `CONTEXT.md` — **Estimated Mileage**
