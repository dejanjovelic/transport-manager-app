import type { FieldPath } from "react-hook-form";
import type { CreateVehicleRequest, Vehicle } from "../api/vehicles";
import { dateTextToIso, isoToDateText } from "./dateText";
import { normalizeWhitespace } from "./userForm";
import { formatConsumptionNorm, formatMileage } from "./vehicleDisplay";

/** The vehicle form's fields as typed; the numbers and dates are converted on save. */
export type VehicleForm = {
  plate: string;
  make: string;
  model: string;
  startingMileage: string;
  consumptionNorm: string;
  registrationExpiresOn: string;
  nextInspectionOn: string;
  /**
   * Only in the create form: the chosen driver's identifier, empty for no driver. The create panel
   * sends it itself; `toCreateVehicleRequest` serves the edit form too and leaves it out.
   */
  driverId?: string;
};

/**
 * The fields that show a server field error beside them. The dates have no server message of
 * their own: the date field checks its text before sending, so a malformed date comes only from a
 * broken request and is a general form error (docs/DESIGN.md).
 */
export const vehicleFieldNames: FieldPath<VehicleForm>[] = [
  "plate",
  "make",
  "model",
  "startingMileage",
  "consumptionNorm",
];

export const emptyVehicleForm: VehicleForm = {
  plate: "",
  make: "",
  model: "",
  startingMileage: "",
  consumptionNorm: "",
  registrationExpiresOn: "",
  nextInspectionOn: "",
};

// The server's messages and limits (docs/DESIGN.md, "Vehicle and driver field limits" and
// "Vehicle and driver field error messages"); the server stays the authority.
export const plateMessage =
  "Registarska oznaka je obavezna, mora imati od 2 do 15 karaktera i može sadržati samo latinična slova (uključujući Č, Ć, Đ, Š, Ž), cifre, razmake i crtice.";
export const makeMessage = "Marka je obavezna i može imati najviše 50 karaktera.";
export const modelMessage = "Model je obavezan i može imati najviše 50 karaktera.";
export const startingMileageMessage = "Početna kilometraža je obavezna i mora biti ceo broj od 0 do 9.999.999.";
export const consumptionNormMessage =
  "Normativ potrošnje mora biti veći od 0 i najviše 100 l/100 km, sa najviše jednom decimalom.";
export const makeModelMaxLength = 50;

const startingMileageMax = 9_999_999;
const consumptionNormMax = 100;

/** The server's plate normalization: whitespace normalized and uppercased with Serbian rules. */
export const normalizePlate = (value: string) => normalizeWhitespace(value).toLocaleUpperCase("sr-Latn-RS");

/**
 * The server's plate rule, on the normalized value: 2 to 15 characters, only `A`–`Z`, `Č`, `Ć`,
 * `Đ`, `Š`, `Ž`, the digits 0–9, spaces, and hyphens, with at least one letter or digit.
 */
export function isValidPlate(value: string): boolean {
  const plate = normalizePlate(value);
  return plate.length >= 2 && plate.length <= 15 && /^[A-ZČĆĐŠŽ0-9 -]+$/.test(plate) && /[A-ZČĆĐŠŽ0-9]/.test(plate);
}

/**
 * Whole kilometers from 0 to 9.999.999: digits only (`125000`), or with dots between groups of
 * exactly three digits (`125.000`, `9.999.999`) as the list shows them. Anything else, such as
 * `12.5` or `1.25`, is null rather than being read as another number.
 */
export function parseStartingMileage(value: string): number | null {
  const text = value.trim();
  if (!/^\d+$/.test(text) && !/^[1-9]\d{0,2}(\.\d{3})+$/.test(text)) {
    return null;
  }

  const kilometers = Number(text.replaceAll(".", ""));
  return kilometers <= startingMileageMax ? kilometers : null;
}

/**
 * The consumption norm in l/100 km with a decimal comma or point (`32,5`, `32.5`): `null` when
 * blank (the norm is optional), `undefined` when it is not greater than 0 and at most 100 with no
 * more than one decimal place.
 */
export function parseConsumptionNorm(value: string): number | null | undefined {
  const text = value.trim();
  if (text === "") {
    return null;
  }

  if (!/^\d+([.,]\d+)?$/.test(text)) {
    return undefined;
  }

  const norm = Number(text.replace(",", "."));
  const hasAtMostOneDecimal = Math.round(norm * 10) / 10 === norm;
  return norm > 0 && norm <= consumptionNormMax && hasAtMostOneDecimal ? norm : undefined;
}

/** The request for a validated form; the server normalizes the texts again. */
export function toCreateVehicleRequest(form: VehicleForm): CreateVehicleRequest {
  return {
    plate: form.plate,
    make: form.make,
    model: form.model,
    startingMileage: parseStartingMileage(form.startingMileage),
    registrationExpiresOn: dateTextToIso(form.registrationExpiresOn),
    nextInspectionOn: dateTextToIso(form.nextInspectionOn),
    consumptionNorm: parseConsumptionNorm(form.consumptionNorm) ?? null,
  };
}

/**
 * The edit form filled from a vehicle: the numbers as the list shows them (`125.000`, `32,5`),
 * which the form reads back as the same values, and the dates as `20.12.2026.`.
 */
export function toVehicleForm(vehicle: Vehicle): VehicleForm {
  return {
    plate: vehicle.plate,
    make: vehicle.make,
    model: vehicle.model,
    startingMileage: formatMileage(vehicle.startingMileage),
    consumptionNorm: vehicle.consumptionNorm === null ? "" : formatConsumptionNorm(vehicle.consumptionNorm),
    registrationExpiresOn: isoToDateText(vehicle.registrationExpiresOn),
    nextInspectionOn: isoToDateText(vehicle.nextInspectionOn),
  };
}
