import { KeyRound } from "lucide-react";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { resetUserPassword, userQueryKeys, type UserListItem } from "../api/users";
import { useTemporaryPassword } from "../context/TemporaryPasswordContextDefinition";
import { replaceUserRows } from "../utils/userCache";
import { useUserWriteOutcome } from "../utils/useUserWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Lozinka nije resetovana. Pokušajte ponovo.";

/**
 * Confirms the password reset of another active account. There is no input and no version: the
 * server checks the account's current state itself, and issues a new temporary password that
 * only the one-time dialog receives.
 */
export function ResetUserPasswordDialog({ user, onClose }: { user: UserListItem; onClose: () => void }) {
  const queryClient = useQueryClient();
  const { show: showTemporaryPassword } = useTemporaryPassword();
  const outcome = useUserWriteOutcome({
    issuesTemporaryPassword: true,
    staleQueryKeys: [userQueryKeys.list, userQueryKeys.detail(user.id)],
  });
  const [submitting, setSubmitting] = useState(false);
  const [formMessages, setFormMessages] = useState<string[]>([]);

  const confirm = async () => {
    setFormMessages([]);
    setSubmitting(true);
    try {
      const reset = await resetUserPassword(user.id);
      outcome.succeeded();
      // Only the account is cached; the password goes to the one-time dialog alone.
      queryClient.setQueryData(userQueryKeys.detail(user.id), reset.user);
      replaceUserRows(queryClient, reset.user);
      showTemporaryPassword({
        username: reset.user.username,
        temporaryPassword: reset.temporaryPassword,
      });
      onClose();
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

  // Closing while the request is in flight could lose the only copy of the temporary password.
  const close = submitting ? undefined : onClose;

  return (
    <Dialog title="Resetovanje lozinke" icon={KeyRound} tone="warn" onEscape={close} className="user-dialog">
      <p>
        Da li želite da resetujete lozinku naloga <strong>{user.username}</strong> ({user.firstName} {user.lastName})?
      </p>
      <p className="field-hint">
        Korisnik dobija novu privremenu lozinku, koju mora da promeni pri sledećoj prijavi. Prethodna
        lozinka više ne važi, a korisnik će odmah biti odjavljen sa svih uređaja.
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
          <ButtonLabel label="Resetuj lozinku" alternative="Resetovanje…" showAlternative={submitting} />
        </button>
      </div>
    </Dialog>
  );
}
