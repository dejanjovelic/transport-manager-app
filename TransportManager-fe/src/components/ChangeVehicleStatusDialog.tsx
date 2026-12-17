import { useQueryClient } from "@tanstack/react-query";
import { ArrowRightLeft } from "lucide-react";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { changeVehicleStatus, getVehicle, vehicleQueryKeys, type Vehicle } from "../api/vehicles";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { notBlank } from "../utils/userForm";
import { replaceVehicleRows } from "../utils/vehicleCache";
import { vehicleStatusLabels } from "../utils/vehicleDisplay";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { EmptyValue } from "./ExpiryDate";

type StatusForm = { status: string };

/** The field message of the status (docs/DESIGN.md, "Vehicle and driver field error messages"). */
const vehicleStatusMessage = "Izabrani status nije ispravan.";

const genericFailureMessage = "Status vozila nije sačuvan. Pokušajte ponovo.";
const loadFailureMessage = "Podaci vozila trenutno nisu dostupni.";

/** The vehicle's status as the choice, or none to choose for a code the frontend does not know. */
function toForm(vehicle: Vehicle): StatusForm {
  return { status: Object.hasOwn(vehicleStatusLabels, vehicle.status) ? vehicle.status : "" };
}

/**
 * Sets a vehicle's operational status. The dialog opens directly from the list row, with its
 * version; a save against a newer version is refused with `409`, and the dialog then shows the
 * vehicle as the server has it now.
 */
export function ChangeVehicleStatusDialog({ vehicle, onClose }: { vehicle: Vehicle; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "vehicle", staleQueryKeys: [vehicleQueryKeys.all] });
  // The vehicle the choice was last set from: its version is the one the save sends.
  const [loaded, setLoaded] = useState(vehicle);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    setFocus,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<StatusForm>({ defaultValues: toForm(vehicle) });

  useEffect(() => {
    setFocus("status");
  }, [setFocus]);

  const onSubmit = async ({ status }: StatusForm) => {
    setFormMessages([]);
    try {
      const updated = await changeVehicleStatus(Number(loaded.id), { status, version: loaded.version });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceVehicleRows(queryClient, updated);
      onClose();
      // Choosing the current status is a no-op that keeps the version; saying the status was
      // changed would be untrue (docs/DESIGN.md, "Success pop-ups").
      if (Number(updated.version) !== Number(loaded.version)) {
        popUps.show(`Status vozila ${updated.plate} je promenjen.`);
      }
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if (key === "status") {
              setError("status", { type: "server", message: fieldErrors.join(" ") });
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
      if (failure.kind === "rejection" && failure.code === "VEHICLE_VERSION_CONFLICT") {
        // The dialog shows the newer status with its version; the user chooses again.
        try {
          const current = await getVehicle(Number(loaded.id));
          setLoaded(current);
          reset(toForm(current));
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
  const knownStatus = Object.hasOwn(vehicleStatusLabels, loaded.status);

  return (
    <Dialog title="Promena statusa vozila" icon={ArrowRightLeft} tone="info" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <p className="field-hint">Registarska oznaka: <strong>{loaded.plate}</strong></p>
        <p className="field-hint">
          Trenutni status:{" "}
          {knownStatus ? <strong>{vehicleStatusLabels[loaded.status]}</strong> : <EmptyValue text="nepoznat" />}
        </p>

        <label htmlFor="change-vehicle-status">Status</label>
        <select
          id="change-vehicle-status"
          aria-invalid={Boolean(errors.status)}
          {...register("status", { validate: notBlank(vehicleStatusMessage) })}
        >
          {!knownStatus && <option value="">Izaberite status</option>}
          {Object.entries(vehicleStatusLabels).map(([code, label]) => (
            <option key={code} value={code}>{label}</option>
          ))}
        </select>
        {errors.status && <p className="field-error">{errors.status.message}</p>}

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
