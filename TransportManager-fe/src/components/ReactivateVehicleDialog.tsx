import { useQueryClient } from "@tanstack/react-query";
import { CircleCheck } from "lucide-react";
import { useState } from "react";
import { reactivateVehicle, vehicleQueryKeys, type Vehicle } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceVehicleRows } from "../utils/vehicleCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { vehicleStatusLabels } from "../utils/vehicleDisplay";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Vozilo nije ponovo aktivirano. Pokušajte ponovo.";

/**
 * Confirms the reactivation of an inactive vehicle. There is no input and no version: the server
 * checks the vehicle's current state itself. The vehicle returns as `Slobodno` without a driver;
 * its earlier status and driver are never restored, and no driver changes, so only the vehicle
 * queries can become stale.
 */
export function ReactivateVehicleDialog({ vehicle, onClose }: { vehicle: Vehicle; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "vehicle", staleQueryKeys: [vehicleQueryKeys.all] });
  const [submitting, setSubmitting] = useState(false);
  const [formMessages, setFormMessages] = useState<string[]>([]);

  const confirm = async () => {
    setFormMessages([]);
    setSubmitting(true);
    try {
      const reactivated = await reactivateVehicle(Number(vehicle.id));
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceVehicleRows(queryClient, reactivated);
      onClose();
      popUps.show(`Vozilo ${reactivated.plate} je ponovo aktivirano.`);
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      setSubmitting(false);
      // A confirmed session loss is handled centrally.
      if (failure.kind === "unauthorized") {
        return;
      }
      const form = failure.kind === "rejection"
        ? [failure.message]
        : failure.kind === "validation" || failure.kind === "other"
          ? [genericFailureMessage]
          : [];
      setFormMessages([...new Set([...form, ...messages])]);
    }
  };

  const close = submitting ? undefined : onClose;

  return (
    <Dialog title="Ponovna aktivacija vozila" icon={CircleCheck} tone="success" onEscape={close}>
      <p>
        Vozilo <strong>{vehicle.plate}</strong> biće ponovo aktivirano sa statusom {vehicleStatusLabels.AVAILABLE}, bez vozača.
      </p>

      {formMessages.length > 0 && (
        <div className="alert" role="alert">
          {formMessages.map((message) => <p key={message}>{message}</p>)}
        </div>
      )}

      <div className="dialog-actions">
        <button type="button" className="secondary" disabled={submitting} onClick={onClose}>
          Otkaži
        </button>
        <button type="button" disabled={submitting} onClick={() => void confirm()}>
          <ButtonLabel label="Aktiviraj" alternative="Aktivacija…" showAlternative={submitting} />
        </button>
      </div>
    </Dialog>
  );
}
