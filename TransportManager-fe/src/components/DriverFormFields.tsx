import type { FieldErrors, UseFormRegister } from "react-hook-form";
import type { DriverForm } from "../utils/driverForm";
import { firstNameMessage, lastNameMessage, notBlank } from "../utils/userForm";

// The server's messages and limits (docs/DESIGN.md, "Vehicle and driver field limits" and
// "Vehicle and driver field error messages"); the server stays the authority.
const phoneNumberMessage = "Broj telefona može imati najviše 32 karaktera.";
const noteMessage = "Napomena može imati najviše 1000 karaktera.";
const nameMaxLength = 100;
const phoneNumberMaxLength = 32;
const noteMaxLength = 1000;

/** The server's whitespace normalization: trimmed, with every inner run of whitespace one space. */
const normalizeWhitespace = (value: string) => value.trim().split(/\s+/).join(" ");

/** A React Hook Form rule: at most `maximum` characters once `normalize` has run. */
const atMost = (maximum: number, normalize: (value: string) => string, message: string) => (value: string) =>
  normalize(value).length <= maximum || message;

/**
 * The four driver fields with their labels, checks, and field errors. `idPrefix` keeps the ids of
 * the create and the edit form apart.
 */
export function DriverFormFields({
  idPrefix,
  register,
  errors,
}: {
  idPrefix: string;
  register: UseFormRegister<DriverForm>;
  errors: FieldErrors<DriverForm>;
}) {
  return (
    <>
      <label htmlFor={`${idPrefix}-first-name`}>Ime</label>
      <input
        id={`${idPrefix}-first-name`}
        autoComplete="off"
        aria-invalid={Boolean(errors.firstName)}
        {...register("firstName", {
          validate: {
            required: notBlank(firstNameMessage),
            length: atMost(nameMaxLength, normalizeWhitespace, firstNameMessage),
          },
        })}
      />
      {errors.firstName && <p className="field-error">{errors.firstName.message}</p>}

      <label htmlFor={`${idPrefix}-last-name`}>Prezime</label>
      <input
        id={`${idPrefix}-last-name`}
        autoComplete="off"
        aria-invalid={Boolean(errors.lastName)}
        {...register("lastName", {
          validate: {
            required: notBlank(lastNameMessage),
            length: atMost(nameMaxLength, normalizeWhitespace, lastNameMessage),
          },
        })}
      />
      {errors.lastName && <p className="field-error">{errors.lastName.message}</p>}

      <label htmlFor={`${idPrefix}-phone`}>Broj telefona</label>
      <input
        id={`${idPrefix}-phone`}
        type="tel"
        autoComplete="off"
        aria-invalid={Boolean(errors.phoneNumber)}
        {...register("phoneNumber", {
          validate: atMost(phoneNumberMaxLength, normalizeWhitespace, phoneNumberMessage),
        })}
      />
      {errors.phoneNumber && <p className="field-error">{errors.phoneNumber.message}</p>}

      <label htmlFor={`${idPrefix}-note`}>Napomena</label>
      <textarea
        id={`${idPrefix}-note`}
        rows={4}
        aria-invalid={Boolean(errors.note)}
        {...register("note", { validate: atMost(noteMaxLength, (value) => value.trim(), noteMessage) })}
      />
      {errors.note && <p className="field-error">{errors.note.message}</p>}
    </>
  );
}
