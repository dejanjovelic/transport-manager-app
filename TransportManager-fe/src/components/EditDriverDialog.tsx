import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { driverQueryKeys, getDriver, updateDriver, type Driver } from "../api/drivers";
import { vehicleQueryKeys } from "../api/vehicles";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceDriverRows } from "../utils/driverCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { driverFieldNames, type DriverForm } from "../utils/driverForm";
import { DriverFormFields } from "./DriverFormFields";

const genericFailureMessage = "Podaci vozača nisu sačuvani. Pokušajte ponovo.";
const loadFailureMessage = "Podaci vozača trenutno nisu dostupni.";

function toForm(driver: Driver): DriverForm {
  return {
    firstName: driver.firstName,
    lastName: driver.lastName,
    phoneNumber: driver.phoneNumber ?? "",
    note: driver.note ?? "",
  };
}

/**
 * Edits a driver's names, phone, and note. The form starts from the list row, including its
 * version; a save against a newer version is refused with `409`, and the form then shows the
 * driver as the server has it now.
 */
export function EditDriverDialog({ driver, onClose }: { driver: Driver; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "driver", staleQueryKeys: [driverQueryKeys.all] });
  // The driver the form was last filled from: its version is the one the save sends.
  const [loaded, setLoaded] = useState(driver);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<DriverForm>({ defaultValues: toForm(driver) });

  const onSubmit = async (values: DriverForm) => {
    setFormMessages([]);
    try {
      const updated = await updateDriver(Number(loaded.id), { ...values, version: loaded.version });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceDriverRows(queryClient, updated);
      // The vehicle list shows the driver's name; it is read again the next time it is shown.
      void queryClient.invalidateQueries({ queryKey: vehicleQueryKeys.all, refetchType: "none" });
      onClose();
      // Also after a save that changed nothing: the data is saved as shown.
      popUps.show(`Podaci vozača ${updated.lastName} ${updated.firstName} su sačuvani.`);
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
      if (failure.kind === "rejection" && failure.code === "DRIVER_VERSION_CONFLICT") {
        // The form shows the newer state with its version; the user enters the change again.
        try {
          const current = await getDriver(Number(loaded.id));
          setLoaded(current);
          reset(toForm(current));
          replaceDriverRows(queryClient, current);
        } catch (reloadError: unknown) {
          if (!isUnauthorized(reloadError)) {
            setFormMessages((shown) => [...new Set([...shown, loadFailureMessage])]);
          }
        }
      }
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog
      title={`Izmena podataka vozača ${loaded.lastName} ${loaded.firstName}`}
      variant="panel"
      onEscape={close}
    >
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <DriverFormFields idPrefix="edit-driver" register={register} errors={errors} />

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
