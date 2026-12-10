import { KeyRound } from "lucide-react";
import { useState } from "react";
import type { IssuedTemporaryPassword } from "../context/TemporaryPasswordContextDefinition";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";

type CopyState = "idle" | "copied" | "failed";

/**
 * Shows a temporary password exactly once. It closes only through its explicit button: not
 * on Escape, not on a click outside, and not on navigation.
 */
export function TemporaryPasswordDialog({
  issued,
  onClose,
}: {
  issued: IssuedTemporaryPassword;
  onClose: () => void;
}) {
  const [copyState, setCopyState] = useState<CopyState>("idle");

  async function copy() {
    try {
      await navigator.clipboard.writeText(issued.temporaryPassword);
      setCopyState("copied");
    } catch {
      setCopyState("failed");
    }
  }

  return (
    <Dialog title="Privremena lozinka" icon={KeyRound} tone="success" className="temporary-password-dialog">
      <p>
        Lozinka se prikazuje samo jednom. Predajte je korisniku zajedno sa korisničkim imenom;
        pri prvoj prijavi mora je promeniti.
      </p>
      <dl className="temporary-password">
        <dt>Korisničko ime</dt>
        <dd>{issued.username}</dd>
        <dt>Privremena lozinka</dt>
        <dd>
          <code>{issued.temporaryPassword}</code>
        </dd>
      </dl>
      <div className="dialog-actions">
        <button type="button" className="secondary" onClick={() => void copy()}>
          <ButtonLabel label="Kopiraj" alternative="Kopirano" showAlternative={copyState === "copied"} />
        </button>
        <button type="button" onClick={onClose}>
          Lozinka je kopirana, zatvori
        </button>
      </div>
      {copyState === "failed" && (
        <p className="alert" role="alert">Kopiranje nije uspelo. Prepišite lozinku ručno.</p>
      )}
    </Dialog>
  );
}
