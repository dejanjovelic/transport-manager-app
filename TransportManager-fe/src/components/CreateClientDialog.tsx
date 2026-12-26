import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { clientQueryKeys, createClient } from "../api/clients";
import { usePopUps } from "../context/PopUpContextDefinition";
import { clientFieldNames, emptyClientForm, type ClientForm } from "../utils/clientForm";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { ButtonLabel } from "./ButtonLabel";
import { ClientFormFields } from "./ClientFormFields";
import { Dialog } from "./Dialog";

const genericFailureMessage = "Klijent nije sačuvan. Pokušajte ponovo.";

export function CreateClientDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "client", staleQueryKeys: [clientQueryKeys.all] });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ClientForm>({ defaultValues: emptyClientForm });

  const onSubmit = async (values: ClientForm) => {
    setFormMessages([]);
    try {
      const created = await createClient(values);
      outcome.succeeded();
      // The list is read again, so the new client appears in its sorted position.
      void queryClient.invalidateQueries({ queryKey: clientQueryKeys.list });
      popUps.show(`Klijent ${created.name} je dodat.`);
      onClose();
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
    }
  };

  const close = isSubmitting ? undefined : onClose;

  return (
    <Dialog title="Novi klijent" variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <ClientFormFields idPrefix="create-client" register={register} errors={errors} />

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
