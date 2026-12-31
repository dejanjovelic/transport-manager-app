import type { FieldErrors, UseFormRegister } from "react-hook-form";
import type { Country } from "../api/countries";
import {
  cityCountryMessage,
  cityNameMaxLength,
  cityNameMessage,
  isValidPostalCode,
  postalCodeMessage,
  type CityForm,
} from "../utils/cityForm";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";

/** The three city fields, in the order of the list columns, with their labels, checks, and field errors. */
export function CityFormFields({
  idPrefix,
  countries,
  register,
  errors,
}: {
  idPrefix: string;
  /** Undefined until the country list is loaded; the select is disabled until then. */
  countries: Country[] | undefined;
  register: UseFormRegister<CityForm>;
  errors: FieldErrors<CityForm>;
}) {
  return (
    <>
      <label htmlFor={`${idPrefix}-name`}>Naziv</label>
      <input
        id={`${idPrefix}-name`}
        autoComplete="off"
        aria-invalid={Boolean(errors.name)}
        {...register("name", {
          validate: {
            required: notBlank(cityNameMessage),
            length: atMost(cityNameMaxLength, normalizeWhitespace, cityNameMessage),
          },
        })}
      />
      {errors.name && <p className="field-error">{errors.name.message}</p>}

      <label htmlFor={`${idPrefix}-postal-code`}>Poštanski broj</label>
      <input
        id={`${idPrefix}-postal-code`}
        autoComplete="off"
        aria-invalid={Boolean(errors.postalCode)}
        {...register("postalCode", { validate: (value) => isValidPostalCode(value) || postalCodeMessage })}
      />
      {errors.postalCode && <p className="field-error">{errors.postalCode.message}</p>}

      <label htmlFor={`${idPrefix}-country`}>Država</label>
      <select
        id={`${idPrefix}-country`}
        aria-invalid={Boolean(errors.countryId)}
        disabled={countries === undefined}
        {...register("countryId", { validate: (value) => value !== "" || cityCountryMessage })}
      >
        {/* What the select shows while no country is chosen; it cannot be chosen itself. */}
        <option value="" hidden />
        {countries?.map((country) => (
          <option key={country.id} value={String(country.id)}>{country.name}</option>
        ))}
      </select>
      {errors.countryId && <p className="field-error">{errors.countryId.message}</p>}
    </>
  );
}
