import { useQueryClient } from "@tanstack/react-query";
import { UserCheck } from "lucide-react";
import { useState } from "react";
import { driverQueryKeys, reactivateDriver, type Driver } from "../api/drivers";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceDriverRows } from "../utils/driverCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Vozač nije ponovo aktiviran. Pokušajte ponovo.";

/**
 * Confirms the reactivation of an inactive driver. There is no input and no version: the server
 * checks the driver's current state itself. The driver returns without a vehicle; the earlier
 * assignment is never restored, and no vehicle changes, so only the driver queries can become stale.
 */
export function ReactivateDriverDialog({ driver, onClose }: { driver: Driver; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "driver", staleQueryKeys: [driverQueryKeys.all] });
  const [submitting, setSubmitting] = useState(false);
  const [formMessages, setFormMessages] = useState<string[]>([]);

  const confirm = async () => {
    setFormMessages([]);
    setSubmitting(true);
    try {
      const reactivated = await reactivateDriver(Number(driver.id));
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceDriverRows(queryClient, reactivated);
      // Marked stale only: the driver can be chosen again, so the driver pickers are read again on their next use.
      void queryClient.invalidateQueries({ queryKey: driverQueryKeys.pickers, refetchType: "none" });
      onClose();
      popUps.show(`Vozač ${reactivated.lastName} ${reactivated.firstName} je ponovo aktiviran.`);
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
    <Dialog title="Ponovna aktivacija vozača" icon={UserCheck} tone="success" onEscape={close}>
      <p>
        Vozač <strong>{driver.lastName} {driver.firstName}</strong> biće ponovo aktiviran, bez vozila.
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
