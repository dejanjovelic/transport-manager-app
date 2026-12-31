/** The record a vehicle, driver, client, or city dialog writes; it chooses the wording of the messages. */
export type VehicleDriverRecord = "vehicle" | "driver" | "client" | "city";

/** The unknown-outcome text of each record (docs/DESIGN.md, "Vehicle and driver planning decisions"). */
export const vehicleDriverUnknownOutcomeMessages: Record<VehicleDriverRecord, string> = {
  vehicle:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozila u listi pre ponovnog pokušaja.",
  driver:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje vozača u listi pre ponovnog pokušaja.",
  client:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje klijenta u listi pre ponovnog pokušaja.",
  city:
    "Veza sa serverom je prekinuta. Nije poznato da li je izmena sačuvana. Proverite stanje grada u listi pre ponovnog pokušaja.",
};

/** Added to a rejection that an earlier attempt with an unknown outcome may have caused. */
export const vehicleDriverRememberedOutcomeHints: Record<VehicleDriverRecord, string> = {
  vehicle: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozila u listi.",
  driver: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje vozača u listi.",
  client: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje klijenta u listi.",
  city: "Moguće je da je prethodni pokušaj ipak sačuvan. Proverite stanje grada u listi.",
};

/** Rejections that a repeated save gets when an earlier attempt with an unknown outcome was saved. */
const rememberedOutcomeCodes = new Set([
  "VEHICLE_PLATE_TAKEN",
  "VEHICLE_VERSION_CONFLICT",
  "DRIVER_VERSION_CONFLICT",
  "CLIENT_VERSION_CONFLICT",
  "VEHICLE_ALREADY_INACTIVE",
  "VEHICLE_ALREADY_ACTIVE",
  "DRIVER_ALREADY_INACTIVE",
  "DRIVER_ALREADY_ACTIVE",
  "CLIENT_ALREADY_INACTIVE",
  "CLIENT_ALREADY_ACTIVE",
  "CLIENT_NAME_TAKEN",
  "CLIENT_TAX_NUMBER_TAKEN",
  "CITY_TAKEN",
]);

/**
 * The hint added to a rejection; empty when the dialog remembers no unknown outcome or the code
 * says nothing about an earlier attempt.
 */
export function vehicleDriverRememberedOutcomeHint(
  record: VehicleDriverRecord,
  code: string,
  rememberedUnknownOutcome: boolean,
): string[] {
  return rememberedUnknownOutcome && rememberedOutcomeCodes.has(code)
    ? [vehicleDriverRememberedOutcomeHints[record]]
    : [];
}
