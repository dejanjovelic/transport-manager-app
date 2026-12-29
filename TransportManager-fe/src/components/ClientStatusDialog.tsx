import { useQueryClient } from "@tanstack/react-query";
import { CircleCheck, CircleMinus } from "lucide-react";
import { useState } from "react";
import { clientQueryKeys, deactivateClient, reactivateClient, type Client } from "../api/clients";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceClientRows } from "../utils/clientCache";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

/** What differs between the two actions; the texts are in docs/DESIGN.md, "Client and city pages". */
const deactivation = {
  title: "Deaktivacija klijenta",
  icon: CircleMinus,
  tone: "warn",
  save: deactivateClient,
  confirmClass: "danger",
  confirmLabel: "Deaktiviraj",
  waitingLabel: "Deaktivacija…",
  success: (name: string) => `Klijent ${name} je deaktiviran.`,
  genericFailure: "Klijent nije deaktiviran. Pokušajte ponovo.",
} as const;

const reactivation = {
  title: "Ponovna aktivacija klijenta",
  icon: CircleCheck,
  tone: "success",
  save: reactivateClient,
  confirmClass: undefined,
  confirmLabel: "Aktiviraj",
  waitingLabel: "Aktivacija…",
  success: (name: string) => `Klijent ${name} je ponovo aktiviran.`,
  genericFailure: "Klijent nije ponovo aktiviran. Pokušajte ponovo.",
} as const;

/**
 * Confirms the deactivation of an active client or the reactivation of an inactive one. There is
 * no reason and no version: the server checks the client's current state itself.
 */
export function ClientStatusDialog({ client, onClose }: { client: Client; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "client", staleQueryKeys: [clientQueryKeys.all] });
  const [submitting, setSubmitting] = useState(false);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const action = client.isActive ? deactivation : reactivation;

  const confirm = async () => {
    setFormMessages([]);
    setSubmitting(true);
    try {
      const changed = await action.save(Number(client.id));
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceClientRows(queryClient, changed);
      onClose();
      popUps.show(action.success(changed.name));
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
          ? [action.genericFailure]
          : [];
      setFormMessages([...new Set([...form, ...messages])]);
    }
  };

  const close = submitting ? undefined : onClose;

  return (
    <Dialog title={action.title} icon={action.icon} tone={action.tone} onEscape={close}>
      {client.isActive ? (
        <>
          <p>
            Da li želite da deaktivirate klijenta <strong>{client.name}</strong>?
          </p>
          <p className="field-hint">Klijent ostaje sačuvan i prikazuje se među neaktivnim klijentima.</p>
        </>
      ) : (
        <p>
          Klijent <strong>{client.name}</strong> biće ponovo aktiviran.
        </p>
      )}

      {formMessages.length > 0 && (
        <div className="alert" role="alert">
          {formMessages.map((message) => <p key={message}>{message}</p>)}
        </div>
      )}

      <div className="dialog-actions">
        <button type="button" className="secondary" disabled={submitting} onClick={onClose}>
          Otkaži
        </button>
        <button type="button" className={action.confirmClass} disabled={submitting} onClick={() => void confirm()}>
          <ButtonLabel label={action.confirmLabel} alternative={action.waitingLabel} showAlternative={submitting} />
        </button>
      </div>
    </Dialog>
  );
}
