import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { createDriver, driverQueryKeys } from "../api/drivers";
import { usePopUps } from "../context/PopUpContextDefinition";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { firstNameMessage, lastNameMessage, notBlank } from "../utils/userForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type CreateDriverForm = {
  firstName: string;
  lastName: string;
  phoneNumber: string;
  note: string;
};

const fieldNames: FieldPath<CreateDriverForm>[] = ["firstName", "lastName", "phoneNumber", "note"];

// The server's messages and limits (docs/DESIGN.md, "Vehicle and driver field limits" and
// "Vehicle and driver field error messages"); the server stays the authority.
const phoneNumberMessage = "Broj telefona može imati najviše 32 karaktera.";
const noteMessage = "Napomena može imati najviše 1000 karaktera.";
const nameMaxLength = 100;
const phoneNumberMaxLength = 32;
const noteMaxLength = 1000;

const genericFailureMessage = "Vozač nije sačuvan. Pokušajte ponovo.";

/** The server's whitespace normalization: trimmed, with every inner run of whitespace one space. */
const normalizeWhitespace = (value: string) => value.trim().split(/\s+/).join(" ");

/** A React Hook Form rule: at most `maximum` characters once `normalize` has run. */
const atMost = (maximum: number, normalize: (value: string) => string, message: string) => (value: string) =>
  normalize(value).length <= maximum || message;

export function CreateDriverDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "driver", staleQueryKeys: [driverQueryKeys.all] });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CreateDriverForm>({
    defaultValues: { firstName: "", lastName: "", phoneNumber: "", note: "" },
  });

  const onSubmit = async (values: CreateDriverForm) => {
    setFormMessages([]);
    try {
      const created = await createDriver(values);
      outcome.succeeded();
      // The list is read again, so the new driver appears in its sorted position.
      void queryClient.invalidateQueries({ queryKey: driverQueryKeys.list });
      popUps.show(`Vozač ${created.lastName} ${created.firstName} je dodat.`);
      onClose();
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((fieldNames as string[]).includes(key)) {
              setError(key as FieldPath<CreateDriverForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          form.push(failure.message);
          break;
        case "unauthorized":
          // A confirmed session loss: the session is cleared centrally.
          return;
        case "other":
          form.push(genericFailureMessage);
          break;
        default:
          break;
      }
      setFormMessages([...new Set([...form, ...messages])]);
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Novi vozač" variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <label htmlFor="create-driver-first-name">Ime</label>
        <input
          id="create-driver-first-name"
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

        <label htmlFor="create-driver-last-name">Prezime</label>
        <input
          id="create-driver-last-name"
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

        <label htmlFor="create-driver-phone">Broj telefona</label>
        <input
          id="create-driver-phone"
          type="tel"
          autoComplete="off"
          aria-invalid={Boolean(errors.phoneNumber)}
          {...register("phoneNumber", {
            validate: atMost(phoneNumberMaxLength, normalizeWhitespace, phoneNumberMessage),
          })}
        />
        {errors.phoneNumber && <p className="field-error">{errors.phoneNumber.message}</p>}

        <label htmlFor="create-driver-note">Napomena</label>
        <textarea
          id="create-driver-note"
          rows={4}
          aria-invalid={Boolean(errors.note)}
          {...register("note", { validate: atMost(noteMaxLength, (value) => value.trim(), noteMessage) })}
        />
        {errors.note && <p className="field-error">{errors.note.message}</p>}

        {formMessages.length > 0 && (
          <div className="alert" role="alert">
            {formMessages.map((message) => <p key={message}>{message}</p>)}
          </div>
        )}

        <div className="dialog-actions">
          <button type="button" className="secondary" disabled={isSubmitting} onClick={onClose}>
            Otkaži
          </button>
          <button type="submit" disabled={isSubmitting}>
            <ButtonLabel label="Sačuvaj" alternative="Čuvanje…" showAlternative={isSubmitting} />
          </button>
        </div>
      </form>
    </Dialog>
  );
}
