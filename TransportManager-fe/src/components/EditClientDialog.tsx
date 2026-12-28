import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { clientQueryKeys, getClient, updateClient, type Client } from "../api/clients";
import { isUnauthorized } from "../api/requestFailure";
import { usePopUps } from "../context/PopUpContextDefinition";
import { replaceClientRows } from "../utils/clientCache";
import { clientFieldNames, type ClientForm } from "../utils/clientForm";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { ClientFormFields } from "./ClientFormFields";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Podaci klijenta nisu sačuvani. Pokušajte ponovo.";
const loadFailureMessage = "Podaci klijenta trenutno nisu dostupni.";

function toForm(client: Client): ClientForm {
  return { name: client.name, city: client.city, taxNumber: client.taxNumber };
}

/**
 * Edits a client's name, city, and tax number. The form starts from the list row, including its
 * version; a save against a newer version is refused with `409`, and the form then shows the
 * client as the server has it now.
 */
export function EditClientDialog({ client, onClose }: { client: Client; onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "client", staleQueryKeys: [clientQueryKeys.all] });
  // The client the form was last filled from: its version is the one the save sends.
  const [loaded, setLoaded] = useState(client);
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ClientForm>({ defaultValues: toForm(client) });

  const onSubmit = async (values: ClientForm) => {
    setFormMessages([]);
    try {
      const updated = await updateClient(Number(loaded.id), { ...values, version: loaded.version });
      outcome.succeeded();
      // Updated in place from the reply: the row stays in the current view until the list is read again.
      replaceClientRows(queryClient, updated);
      onClose();
      // Also after a save that changed nothing: the data is saved as shown.
      popUps.show(`Podaci klijenta ${updated.name} su sačuvani.`);
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((clientFieldNames as string[]).includes(key)) {
              setError(key as FieldPath<ClientForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          if (failure.code === "CLIENT_NAME_TAKEN") {
            setError("name", { type: "server", message: failure.message });
          } else if (failure.code === "CLIENT_TAX_NUMBER_TAKEN") {
            setError("taxNumber", { type: "server", message: failure.message });
          } else {
            form.push(failure.message);
          }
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
      if (failure.kind === "rejection" && failure.code === "CLIENT_VERSION_CONFLICT") {
        // The form shows the newer state with its version; the user enters the change again.
        try {
          const current = await getClient(Number(loaded.id));
          setLoaded(current);
          reset(toForm(current));
          replaceClientRows(queryClient, current);
        } catch (reloadError: unknown) {
          if (!isUnauthorized(reloadError)) {
            setFormMessages((shown) => [...new Set([...shown, loadFailureMessage])]);
          }
        }
      }
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title={`Izmena podataka klijenta ${loaded.name}`} variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <ClientFormFields idPrefix="edit-client" register={register} errors={errors} />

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
