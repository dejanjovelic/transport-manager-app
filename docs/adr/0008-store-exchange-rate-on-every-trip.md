# ADR-0008: Store the exchange rate on every trip

- Status: Accepted
- Date: 2026-12-25

## Context

A trip price is agreed in EUR or in RSD. Prices are usually agreed in EUR, but clients mostly pay in RSD, so users need to see every trip and every total in both currencies. The earlier design stored an exchange rate only on EUR trips, so an RSD trip had no EUR amount and a EUR total was not possible without choosing one rate for all trips.

## Decision

- Every trip stores its own EUR/RSD exchange rate, also when its price is in RSD.
- The rate is the middle rate of the National Bank of Serbia for the trip's completion date, typed in by the user.
- The agreed amount is kept as entered, and the other amount is calculated with the trip's own rate.
- Totals add the trips' own amounts in each currency. No single rate is applied to a total.

## Alternatives

- A rate only on EUR trips, with the total in RSD and the original amounts next to it: exact, but shows no EUR amount for an RSD trip.
- One rate for converting the whole total: gives an approximate total that matches no document and changes with the chosen rate.
- Downloading the rate automatically: not part of this feature, and the application must work on a LAN without internet access. It may be added later.

## Consequences

- Users must enter a rate also for RSD trips. The form fills it in from another trip with the same completion date.
- A mistyped rate can be repeated on other trips of that date, and each trip must then be corrected separately. The form warns when a typed rate differs by more than 5% from the most recently saved rate.
- A later return to optional rates would leave trips without an amount in one of the currencies.
