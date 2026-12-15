import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm, type FieldPath } from "react-hook-form";
import { createVehicle, vehicleQueryKeys } from "../api/vehicles";
import { usePopUps } from "../context/PopUpContextDefinition";
import { useVehicleDriverWriteOutcome } from "../utils/useVehicleDriverWriteOutcome";
import { emptyVehicleForm, toCreateVehicleRequest, vehicleFieldNames, type VehicleForm } from "../utils/vehicleForm";
import { ButtonLabel } from "./ButtonLabel";
import { Dialog } from "./Dialog";
import { VehicleFormFields } from "./VehicleFormFields";

const genericFailureMessage = "Vozilo nije sačuvano. Pokušajte ponovo.";

export function CreateVehicleDialog({ onClose }: { onClose: () => void }) {
  const queryClient = useQueryClient();
  const popUps = usePopUps();
  const outcome = useVehicleDriverWriteOutcome({ record: "vehicle", staleQueryKeys: [vehicleQueryKeys.all] });
  const [formMessages, setFormMessages] = useState<string[]>([]);
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<VehicleForm>({ defaultValues: emptyVehicleForm });

  const onSubmit = async (values: VehicleForm) => {
    setFormMessages([]);
    try {
      const created = await createVehicle(toCreateVehicleRequest(values));
      outcome.succeeded();
      // The list is read again, so the new vehicle appears in its sorted position.
      void queryClient.invalidateQueries({ queryKey: vehicleQueryKeys.list });
      popUps.show(`Vozilo ${created.plate} je dodato.`);
      onClose();
    } catch (error: unknown) {
      const { failure, formMessages: messages } = outcome.failed(error);
      const form: string[] = [];
      switch (failure.kind) {
        case "validation":
          for (const [key, fieldErrors] of Object.entries(failure.errors)) {
            if ((vehicleFieldNames as string[]).includes(key)) {
              setError(key as FieldPath<VehicleForm>, { type: "server", message: fieldErrors.join(" ") });
            } else {
              form.push(genericFailureMessage);
            }
          }
          break;
        case "rejection":
          if (failure.code === "VEHICLE_PLATE_TAKEN") {
            setError("plate", { type: "server", message: failure.message });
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
    <Dialog title="Novo vozilo" variant="panel" onEscape={close}>
      <form onSubmit={handleSubmit(onSubmit)} noValidate>
        <VehicleFormFields idPrefix="create-vehicle" register={register} errors={errors} />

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
