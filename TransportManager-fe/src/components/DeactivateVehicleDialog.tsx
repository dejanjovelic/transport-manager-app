import { useQueryClient } from "@tanstack/react-query";
import { CircleMinus } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { driverQueryKeys } from "../api/drivers";
import { deactivateVehicle, vehicleQueryKeys, type Vehicle } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";
import { replaceVehicleRows } from "../utils/vehicleCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type ReasonForm = { reason: string };

/** The field message of the reason (docs/DESIGN.md, "Vehicle and driver field error messages"). */
const deactivationReasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
const deactivationReasonMaxLength = 500;

const genericFailureMessage = "Vozilo nije deaktivirano. Pokušajte ponovo.";

/**
 * Deactivates a vehicle with a required reason. There is no version: the server checks the
 * vehicle's current state itself, so a change made by someone else since the list was read does
 * not block it. The reason is one line, because the server turns line breaks into spaces.
 */
export function DeactivateVehicleDialog({ vehicle, onClose }: { vehicle: Vehicle; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  // The deactivation may have removed a driver, so an unknown outcome makes the driver list stale too.
  const outcome = useVehicleDriverWriteOutcome({
    record: "vehicle",
    staleQueryKeys: [vehicleQueryKeys.all, driverQueryKeys.all],
  });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ReasonForm>({ defaultValues: { reason: "" } });

  const onSubmit = async ({ reason }: ReasonForm) => {
    setFormMessages([]);
    try {
      const deactivated = await deactivateVehicle(Number(vehicle.id), { reason });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceVehicleRows(queryClient, deactivated);
      // Marked stale only, after every deactivation: the row may not show a driver assigned in the
      // meantime, and a stale mark sends no request.
      void queryClient.invalidateQueries({ queryKey: driverQueryKeys.all, refetchType: "none" });
      onClose();
      popUps.show(`Vozilo ${deactivated.plate} je deaktivirano.`);
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if (key === "reason") {
              setError("reason", { type: "server", message: fieldErrors.join(" ") });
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
  const driver = vehicle.currentDriver;

  return (
    <Dialog title="Deaktivacija vozila" icon={CircleMinus} tone="warn" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <p>
          Da li želite da deaktivirate vozilo <strong>{vehicle.plate}</strong> ({vehicle.make} {vehicle.model})?
        </p>
        <p className="field-hint">
          {driver && <>Vozač {driver.lastName} {driver.firstName} biće uklonjen sa vozila. </>}
          Vozilo ostaje sačuvano i prikazuje se među neaktivnim vozilima.
        </p>

        <label htmlFor="deactivate-vehicle-reason">Razlog deaktivacije</label>
        <input
          id="deactivate-vehicle-reason"
          autoComplete="off"
          aria-invalid={Boolean(errors.reason)}
          {...register("reason", {
            validate: {
              required: notBlank(deactivationReasonMessage),
              length: atMost(deactivationReasonMaxLength, normalizeWhitespace, deactivationReasonMessage),
            },
          })}
        />
        {errors.reason && <p className="field-error">{errors.reason.message}</p>}

        {formMessages.length > 0 && (
          <div className="alert" role="alert">
            {formMessages.map((message) => <p key={message}>{message}</p>)}
          </div>
        )}

        <div className="dialog-actions">
          <button type="button" className="secondary" disabled={isSubmitting} onClick={onClose}>
            Otkaži
          </button>
          <button type="submit" className="danger" disabled={isSubmitting}>
            <ButtonLabel label="Deaktiviraj" alternative="Deaktivacija…" showAlternative={isSubmitting} />
          </button>
        </div>
      </form>
    </Dialog>
  );
}
