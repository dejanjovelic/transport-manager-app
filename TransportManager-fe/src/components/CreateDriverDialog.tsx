import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { createDriver, driverQueryKeys } from "../api/drivers";
import { usePopUps } from "../context/PopUpContextDefinition";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { driverFieldNames, emptyDriverForm, type DriverForm } from "../utils/driverForm";
import { DriverFormFields } from "./DriverFormFields";

const genericFailureMessage = "Vozač nije sačuvan. Pokušajte ponovo.";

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
  } = useForm<DriverForm>({ defaultValues: emptyDriverForm });

  const onSubmit = async (values: DriverForm) => {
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
            if ((driverFieldNames as string[]).includes(key)) {
              setError(key as FieldPath<DriverForm>, { type: "server", message: fieldErrors.join(" ") });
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
        <DriverFormFields idPrefix="create-driver" register={register} errors={errors} />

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
