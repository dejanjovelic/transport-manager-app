import type { FieldErrors, UseFormRegister } from "react-hook-form";
import {
  clientCityMaxLength,
  clientCityMessage,
  clientNameMaxLength,
  clientNameMessage,
  isValidTaxNumber,
  taxNumberMessage,
  type ClientForm,
} from "../utils/clientForm";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";

/** The three client fields, in the order of the list columns, with their labels, checks, and field errors. */
export function ClientFormFields({
  idPrefix,
  register,
  errors,
}: {
  idPrefix: string;
  register: UseFormRegister<ClientForm>;
  errors: FieldErrors<ClientForm>;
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
            required: notBlank(clientNameMessage),
            length: atMost(clientNameMaxLength, normalizeWhitespace, clientNameMessage),
          },
        })}
      />
      {errors.name && <p className="field-error">{errors.name.message}</p>}

      <label htmlFor={`${idPrefix}-city`}>Grad</label>
      <input
        id={`${idPrefix}-city`}
        autoComplete="off"
        aria-invalid={Boolean(errors.city)}
        {...register("city", {
          validate: {
            required: notBlank(clientCityMessage),
            length: atMost(clientCityMaxLength, normalizeWhitespace, clientCityMessage),
          },
        })}
      />
      {errors.city && <p className="field-error">{errors.city.message}</p>}

      <label htmlFor={`${idPrefix}-tax-number`}>PIB</label>
      <input
        id={`${idPrefix}-tax-number`}
        autoComplete="off"
        aria-invalid={Boolean(errors.taxNumber)}
        {...register("taxNumber", { validate: (value) => isValidTaxNumber(value) || taxNumberMessage })}
      />
      {errors.taxNumber && <p className="field-error">{errors.taxNumber.message}</p>}
    </>
  );
}
