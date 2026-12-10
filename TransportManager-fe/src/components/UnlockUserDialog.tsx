import { LockOpen } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { unlockUser, userQueryKeys, type UserListItem } from "../api/users";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceUserRows } from "../utils/userCache";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Nalog nije otključan. Pokušajte ponovo.";

/**
 * Confirms ending the lockout of another active account. There is no input and no version: the
 * server checks the account's current state itself, and the password and sessions stay unchanged.
 */
export function UnlockUserDialog({ user, onClose }: { user: UserListItem; onClose: () => void }) {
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
      const unlocked = await unlockUser(user.id);
      outcome.succeeded();
      queryClient.setQueryData(userQueryKeys.detail(user.id), unlocked);
      replaceUserRows(queryClient, unlocked);
      onClose();
      popUps.show(`Nalog ${unlocked.username} je otključan.`);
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
    <Dialog title="Otključavanje korisnika" icon={LockOpen} tone="info" onEscape={close} className="user-dialog">
      <p>
        Da li želite da otključate nalog <strong>{user.username}</strong> ({user.firstName} {user.lastName})?
      </p>
      <p className="field-hint">
        Korisnik će moći odmah da se prijavi postojećom lozinkom. Lozinka i sesije se ne menjaju.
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
          <ButtonLabel label="Otključaj" alternative="Otključavanje…" showAlternative={submitting} />
        </button>
      </div>
    </Dialog>
  );
}
