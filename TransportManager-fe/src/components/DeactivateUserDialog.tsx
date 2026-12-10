import { UserMinus } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { deactivateUser, userQueryKeys, type UserListItem } from "../api/users";
import { usePopUps } from "../context/PopUpContextDefinition";
import { applyDeactivation } from "../utils/userCache";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Nalog nije deaktiviran. Pokušajte ponovo.";

/**
 * Confirms the deactivation of an account. There is no reason field and no version: the server
 * checks the account's current state itself.
 */
export function DeactivateUserDialog({ user, onClose }: { user: UserListItem; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useUserWriteOutcome({
    issuesTemporaryPassword: false,
    staleQueryKeys: [userQueryKeys.list, userQueryKeys.detail(user.id)],
  });
  const [submitting, setSubmitting] = useState(false);
  const [formMessages, setFormMessages] = useState<string[]>([]);

  const confirm = async () => {
    setFormMessages([]);
    setSubmitting(true);
    try {
      const deactivated = await deactivateUser(user.id);
      outcome.succeeded();
      queryClient.setQueryData(userQueryKeys.detail(user.id), deactivated);
      applyDeactivation(queryClient, deactivated);
      onClose();
      popUps.show(`Nalog ${deactivated.username} je deaktiviran.`);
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
    <Dialog title="Deaktivacija korisnika" icon={UserMinus} tone="warn" onEscape={close} className="user-dialog">
      <p>
        Da li želite da deaktivirate nalog <strong>{user.username}</strong> ({user.firstName} {user.lastName})?
      </p>
      <p className="field-hint">
        Korisnik se više neće moći prijaviti, a sve njegove sesije biće odmah završene. Nalog ostaje
        sačuvan i prikazuje se među neaktivnim nalozima.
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
        <button type="button" className="danger" disabled={submitting} onClick={() => void confirm()}>
          <ButtonLabel label="Deaktiviraj" alternative="Deaktivacija…" showAlternative={submitting} />
        </button>
      </div>
    </Dialog>
  );
}
