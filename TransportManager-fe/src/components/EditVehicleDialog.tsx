import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { getVehicle, updateVehicle, vehicleQueryKeys, type Vehicle } from "../api/vehicles";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceVehicleRows } from "../utils/vehicleCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { toCreateVehicleRequest, toVehicleForm, vehicleFieldNames, type VehicleForm } from "../utils/vehicleForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { VehicleFormFields } from "./VehicleFormFields";

const genericFailureMessage = "Podaci vozila nisu sačuvani. Pokušajte ponovo.";
const loadFailureMessage = "Podaci vozila trenutno nisu dostupni.";

/**
 * Edits a vehicle's plate, make, model, starting mileage, dates, and consumption norm. The form
 * starts from the list row, including its version; a save against a newer version is refused with
 * `409`, and the form then shows the vehicle as the server has it now.
 */
export function EditVehicleDialog({ vehicle, onClose }: { vehicle: Vehicle; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "vehicle", staleQueryKeys: [vehicleQueryKeys.all] });
  // The vehicle the form was last filled from: its version is the one the save sends.
  const [loaded, setLoaded] = useState(vehicle);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    control,
    handleSubmit,
    setError,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<VehicleForm>({ defaultValues: toVehicleForm(vehicle) });

  const onSubmit = async (values: VehicleForm) => {
    setFormMessages([]);
    try {
      const updated = await updateVehicle(Number(loaded.id), {
        ...toCreateVehicleRequest(values),
        version: loaded.version,
      });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceVehicleRows(queryClient, updated);
      onClose();
      // Also after a save that changed nothing: the data is saved as shown.
      popUps.show(`Podaci vozila ${updated.plate} su sačuvani.`);
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((vehicleFieldNames as string[]).includes(key)) {
              setError(key as FieldPath<VehicleForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          if (failure.code === "VEHICLE_PLATE_TAKEN") {
            setError("plate", { type: "server", message: failure.message });
          } else {
            form.push(failure.message);
          }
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
      if (failure.kind === "rejection" && failure.code === "VEHICLE_VERSION_CONFLICT") {
        // The form shows the newer state with its version; the user enters the change again.
        try {
          const current = await getVehicle(Number(loaded.id));
          setLoaded(current);
          reset(toVehicleForm(current));
          replaceVehicleRows(queryClient, current);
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
    <Dialog title={`Izmena podataka vozila ${loaded.plate}`} variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <VehicleFormFields idPrefix="edit-vehicle" register={register} control={control} errors={errors} />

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
