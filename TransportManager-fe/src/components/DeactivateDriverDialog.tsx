import { useQueryClient } from "@tanstack/react-query";
import { UserMinus } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { deactivateDriver, driverQueryKeys, type Driver } from "../api/drivers";
import { vehicleQueryKeys } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceDriverRows } from "../utils/driverCache";
import { atMost, normalizeWhitespace, notBlank } from "../utils/userForm";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type ReasonForm = { reason: string };

/** The field message of the reason (docs/DESIGN.md, "Vehicle and driver field error messages"). */
const deactivationReasonMessage = "Razlog deaktivacije je obavezan i može imati najviše 500 karaktera.";
const deactivationReasonMaxLength = 500;

const genericFailureMessage = "Vozač nije deaktiviran. Pokušajte ponovo.";

/**
 * Deactivates a driver with a required reason. There is no version: the server checks the
 * driver's current state itself, so an edit made by someone else since the list was read does not
 * block it. The server also takes the driver off their vehicle. The reason is one line, because the
 * server turns line breaks into spaces.
 */
export function DeactivateDriverDialog({ driver, onClose }: { driver: Driver; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  // The deactivation may have taken the driver off a vehicle, so an unknown outcome makes the vehicle list stale too.
  const outcome = useVehicleDriverWriteOutcome({
    record: "driver",
    staleQueryKeys: [driverQueryKeys.all, vehicleQueryKeys.all],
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
      const deactivated = await deactivateDriver(Number(driver.id), { reason });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceDriverRows(queryClient, deactivated);
      // Marked stale only, after every deactivation (docs/DESIGN.md, "Vehicle and driver planning
      // decisions"): the vehicle list and the driver pickers are read again on their next use.
      void queryClient.invalidateQueries({ queryKey: vehicleQueryKeys.all, refetchType: "none" });
      void queryClient.invalidateQueries({ queryKey: driverQueryKeys.pickers, refetchType: "none" });
      onClose();
      popUps.show(`Vozač ${deactivated.lastName} ${deactivated.firstName} je deaktiviran.`);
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
  const vehicle = driver.currentVehicle;

  return (
    <Dialog title="Deaktivacija vozača" icon={UserMinus} tone="warn" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <p>
          Da li želite da deaktivirate vozača <strong>{driver.lastName} {driver.firstName}</strong>?
        </p>
        <p className="field-hint">
          {vehicle && <>Vozač će biti uklonjen sa vozila {vehicle.plate}. </>}
          Vozač ostaje sačuvan i prikazuje se među neaktivnim vozačima.
        </p>

        <label htmlFor="deactivate-driver-reason">Razlog deaktivacije</label>
        <input
          id="deactivate-driver-reason"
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
